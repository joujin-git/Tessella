// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using Tessella.Core.Geometry;
using Tessella.Core.Logging;
using Tessella.Core.Windowing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.Direct2D.Common;
using Windows.Win32.Graphics.Dxgi.Common;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Tessella.Core.Rendering;

/// <summary>
/// 화면 위에 반투명하게 그리는 Tessella 자신의 창(미리보기 테두리 MAG-01, 구역 표시 VIS-02).
/// <list type="bullet">
/// <item>Direct2D **소프트웨어** 렌더 타깃으로 그린다(그래픽 카드를 쓰지 않는다). 2026-12-15 Sandbox 흔적 검사에서 그래픽 카드 그리기가 AMD 드라이버의
/// 셰이더 캐시(%LOCALAPPDATA%\AMD\DxCache)를 남겼다 — 포터블 규칙상 Tessella 흔적이다. 테두리·반투명 사각형뿐이라 CPU 로도 빠르다. DC 렌더 타깃으로 32비트 DIB 에 그리고
/// <c>UpdateLayeredWindow</c> 로 픽셀마다 투명도를 준다.</item>
/// <item>클릭이 통과하고(WS_EX_TRANSPARENT) 활성화되지 않으며(WS_EX_NOACTIVATE) 작업 표시줄·Alt+Tab 에 나오지 않는다(WS_EX_TOOLWINDOW).</item>
/// <item>그림은 내용이 바뀔 때만 다시 그린다. 같은 크기로 자리만 옮길 때는 <see cref="MoveTo"/> 로 위치만 바꾼다.</item>
/// </list>
/// </summary>
internal sealed unsafe class LayeredOverlay : IDisposable
{
    private const string ClassName = "Tessella.Overlay";

    private static ID2D1Factory? _factory;
    private static readonly HWND TopMost = new(-1); // HWND_TOPMOST

    private HWND _hwnd;
    private ID2D1DCRenderTarget? _target;
    private HDC _memDc;
    private HBITMAP _bitmap;
    private HGDIOBJ _oldBitmap;
    private int _width;        // 지금 그림 크기
    private int _height;
    private int _surfaceWidth; // 만들어 둔 그림판(DIB) 크기 — 이보다 작은 그림은 다시 만들지 않고 쓴다
    private int _surfaceHeight;
    private bool _visible;
    private RectI _bounds;

    public LayeredOverlay()
    {
        _hwnd = WindowHost.Create(ClassName,
            WINDOW_EX_STYLE.WS_EX_LAYERED | WINDOW_EX_STYLE.WS_EX_TRANSPARENT | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW
                | WINDOW_EX_STYLE.WS_EX_NOACTIVATE | WINDOW_EX_STYLE.WS_EX_TOPMOST,
            WINDOW_STYLE.WS_POPUP,
            static (_, msg, _, _) => msg == PInvoke.WM_NCHITTEST ? (LRESULT)(-1) /* HTTRANSPARENT */ : null);
    }

    public HWND Handle => _hwnd;
    public bool IsVisible => _visible;
    public RectI Bounds => _bounds;

    /// <summary>Direct2D 를 쓸 수 있는가(처음 그릴 때 정해진다).</summary>
    public static bool Available { get; private set; } = true;

    /// <summary>
    /// <paramref name="bounds"/>(화면 물리 픽셀) 자리에 <paramref name="draw"/> 로 그린 그림을 보인다.
    /// 그리기 좌표는 창 안쪽 픽셀이다(1 DIP = 1 px — 렌더 타깃 DPI 96).
    /// </summary>
    public void Show(RectI bounds, Action<ID2D1RenderTarget, int, int> draw)
    {
        if (_hwnd.IsNull || bounds.IsEmpty) return;
        if (!EnsureSurface(bounds.Width, bounds.Height)) return;
        try
        {
            var target = (ID2D1RenderTarget)_target!;
            // 그림판의 왼쪽 위 (_width × _height) 부분에만 그린다(크기 조절 중 매번 다시 만들지 않으려고 그림판은 넉넉하다).
            var rect = new RECT { left = 0, top = 0, right = _width, bottom = _height };
            _target!.BindDC(_memDc, in rect);
            target.BeginDraw();
            target.Clear(new D2D1_COLOR_F());
            draw(target, _width, _height);
            HRESULT hr = target.EndDraw();
            if (hr.Failed)
            {
                Log.Warn($"overlay EndDraw failed 0x{hr.Value:X8}; recreating target");
                ReleaseTarget();
                return;
            }
        }
        catch (COMException ex)
        {
            Log.Warn($"overlay draw failed 0x{ex.HResult:X8}; recreating target");
            ReleaseTarget();
            return;
        }
        Present(bounds);
    }

    /// <summary>같은 그림을 다른 자리로 옮긴다(크기가 같을 때).</summary>
    public void MoveTo(int x, int y)
    {
        if (!_visible) return;
        if (_bounds.Left == x && _bounds.Top == y) return;
        _bounds = RectI.FromXywh(x, y, _width, _height);
        PInvoke.SetWindowPos(_hwnd, TopMost, x, y, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_NOOWNERZORDER);
    }

    public void Hide()
    {
        if (!_visible) return;
        PInvoke.ShowWindow(_hwnd, SHOW_WINDOW_CMD.SW_HIDE);
        _visible = false;
    }

    private void Present(RectI bounds)
    {
        HDC screen = PInvoke.GetDC(HWND.Null);
        var dst = new System.Drawing.Point(bounds.Left, bounds.Top);
        var src = new System.Drawing.Point(0, 0);
        var size = new SIZE { cx = _width, cy = _height };
        var blend = new BLENDFUNCTION { BlendOp = 0 /* AC_SRC_OVER */, SourceConstantAlpha = 255, AlphaFormat = 1 /* AC_SRC_ALPHA */ };
        bool ok = PInvoke.UpdateLayeredWindow(_hwnd, screen, &dst, &size, _memDc, &src, new COLORREF(0), &blend, UPDATE_LAYERED_WINDOW_FLAGS.ULW_ALPHA);
        PInvoke.ReleaseDC(HWND.Null, screen);
        if (!ok)
        {
            Log.Warn($"UpdateLayeredWindow failed: {Marshal.GetLastPInvokeError()}");
            return;
        }
        _bounds = bounds;
        // 끄는 창(전경)보다 위에 보이게 항상 맨 위로 올린다.
        PInvoke.SetWindowPos(_hwnd, TopMost, 0, 0, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE
                | SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW | SET_WINDOW_POS_FLAGS.SWP_NOOWNERZORDER);
        _visible = true;
    }

    /// <summary>
    /// Direct2D 렌더 타깃은 창마다 한 번만 만들어 계속 쓴다(그림판이 바뀌면 BindDC 로 다시 묶는다).
    /// 소프트웨어 DC 렌더 타깃은 안에서 GDI 객체 2개를 만들고, 렌더 타깃을 놓아도 그것이 풀리지 않았다 —
    /// 크기가 바뀔 때마다 다시 만들던 처음 코드는 GDI 객체가 계속 늘었다(2026-12-15 반복 시험 90회: 16→102).
    /// </summary>
    private bool EnsureTarget()
    {
        if (_target is not null) return true;
        if (_factory is null)
        {
            var iid = typeof(ID2D1Factory).GUID;
            HRESULT hr = PInvoke.D2D1CreateFactory(D2D1_FACTORY_TYPE.D2D1_FACTORY_TYPE_SINGLE_THREADED, &iid, null, out object factory);
            if (hr.Failed)
            {
                Log.Error($"D2D1CreateFactory failed 0x{hr.Value:X8}");
                Available = false;
                return false;
            }
            _factory = (ID2D1Factory)factory;
        }
        var props = new D2D1_RENDER_TARGET_PROPERTIES
        {
            type = D2D1_RENDER_TARGET_TYPE.D2D1_RENDER_TARGET_TYPE_SOFTWARE, // 그래픽 드라이버 캐시 흔적을 남기지 않게(위 설명)
            pixelFormat = new D2D1_PIXEL_FORMAT
            {
                format = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
                alphaMode = D2D1_ALPHA_MODE.D2D1_ALPHA_MODE_PREMULTIPLIED,
            },
            dpiX = 96,
            dpiY = 96,
        };
        try
        {
            _factory.CreateDCRenderTarget(in props, out ID2D1DCRenderTarget target);
            _target = target;
            return true;
        }
        catch (COMException ex)
        {
            Log.Error($"CreateDCRenderTarget failed 0x{ex.HResult:X8}");
            return false;
        }
    }

    /// <summary>그림판(32비트 DIB) — 필요한 크기보다 작을 때만 다시 만든다.</summary>
    private bool EnsureSurface(int width, int height)
    {
        if (!EnsureTarget()) return false;
        if (!_memDc.IsNull && width <= _surfaceWidth && height <= _surfaceHeight)
        {
            _width = width;
            _height = height;
            return true;
        }
        ReleaseSurface();
        // 조금 넉넉히 잡아 크기 조절 중 몇 px 씩 커질 때마다 다시 만들지 않게 한다.
        int surfaceWidth = (width + 255) / 256 * 256, surfaceHeight = (height + 255) / 256 * 256;

        var bmi = new BITMAPINFO();
        bmi.bmiHeader.biSize = (uint)sizeof(BITMAPINFOHEADER);
        bmi.bmiHeader.biWidth = surfaceWidth;
        bmi.bmiHeader.biHeight = -surfaceHeight; // 위에서 아래로
        bmi.bmiHeader.biPlanes = 1;
        bmi.bmiHeader.biBitCount = 32;
        bmi.bmiHeader.biCompression = 0; // BI_RGB
        void* bits;
        _memDc = PInvoke.CreateCompatibleDC(HDC.Null);
        _bitmap = PInvoke.CreateDIBSection(_memDc, &bmi, DIB_USAGE.DIB_RGB_COLORS, &bits, HANDLE.Null, 0);
        if (_bitmap.IsNull)
        {
            Log.Error($"CreateDIBSection {surfaceWidth}x{surfaceHeight} failed");
            ReleaseSurface();
            return false;
        }
        _oldBitmap = PInvoke.SelectObject(_memDc, (HGDIOBJ)_bitmap.Value);
        _width = width;
        _height = height;
        _surfaceWidth = surfaceWidth;
        _surfaceHeight = surfaceHeight;
        return true;
    }

    /// <summary>
    /// 그림판을 놓는다(렌더 타깃은 둔다). 끌기가 끝나면 부른다 — 큰 그림판(모니터 하나 크기 ≈ 20MB)을 상주하는 동안 붙잡지 않으려고.
    /// </summary>
    public void Trim()
    {
        Hide();
        ReleaseSurface();
    }
    private void ReleaseTarget()
    {
        if (_target is not null)
        {
            ComRelease.Release(_target);
            _target = null;
        }
    }

    private void ReleaseSurface()
    {
        if (!_memDc.IsNull)
        {
            if (!_oldBitmap.IsNull) PInvoke.SelectObject(_memDc, _oldBitmap);
            PInvoke.DeleteDC(_memDc);
            _memDc = default;
        }
        if (!_bitmap.IsNull)
        {
            PInvoke.DeleteObject((HGDIOBJ)_bitmap.Value);
            _bitmap = default;
        }
        _oldBitmap = default;
        _width = _height = _surfaceWidth = _surfaceHeight = 0;
    }

    public void Dispose()
    {
        Hide();
        ReleaseSurface();
        ReleaseTarget();
        WindowHost.Destroy(_hwnd);
        _hwnd = default;
    }

    // --- 그리기 도우미 ---

    public static D2D1_COLOR_F Color(uint argb, float opacityMultiplier = 1f)
    {
        float a = ((argb >> 24) & 0xFF) / 255f * opacityMultiplier;
        return new D2D1_COLOR_F
        {
            r = ((argb >> 16) & 0xFF) / 255f,
            g = ((argb >> 8) & 0xFF) / 255f,
            b = (argb & 0xFF) / 255f,
            a = Math.Clamp(a, 0f, 1f),
        };
    }

    public static ID2D1SolidColorBrush Brush(ID2D1RenderTarget target, D2D1_COLOR_F color)
    {
        target.CreateSolidColorBrush(in color, null, out ID2D1SolidColorBrush brush);
        return brush;
    }

    public static D2D_RECT_F RectF(float left, float top, float right, float bottom) =>
        new() { left = left, top = top, right = right, bottom = bottom };
}

/// <summary>Direct2D 등 COM 객체를 바로 놓는다(소스 생성 COM 은 Marshal.FinalReleaseComObject 대신 ComObject.FinalRelease).</summary>
internal static class ComRelease
{
    public static void Release(object? o)
    {
        if (o is System.Runtime.InteropServices.Marshalling.ComObject c) c.FinalRelease();
    }
}
