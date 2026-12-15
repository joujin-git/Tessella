// SPDX-License-Identifier: GPL-3.0-or-later

using Tessella.Core.Logging;
using Tessella.Core.Windowing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Controls;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Tessella.Core.Tray;

/// <summary>
/// 트레이 아이콘 그림(CFG-05). exe 아이콘(<c>Tessella.ico</c> — 크기별로 픽셀을 맞춘 이미지)에서 트레이 크기에 맞는 것을 고른다
/// (2026-12-15 P1 설계: ICO 크기별 이미지를 쓴다 — 실행 중에 다시 그리지 않는다).
/// 일시 정지는 회색으로, 알릴 것(관리자 권한 창 건너뜀 등)이 있으면 오른쪽 아래에 호박색 점을 찍는다 — 풍선 알림을 쓰지 않기 때문이다.
/// </summary>
internal sealed unsafe class TrayIconImages : IDisposable
{
    /// <summary>C# 컴파일러가 exe 아이콘을 넣는 아이콘 그룹 리소스 번호.</summary>
    private const int AppIconResourceId = 32512;

    private HICON _normal;
    private HICON _paused;
    private HICON _normalAlert;
    private HICON _pausedAlert;

    public TrayIconImages() => Reload();

    public HICON Get(bool paused, bool alert) => (paused, alert) switch
    {
        (false, false) => _normal,
        (true, false) => _paused,
        (false, true) => _normalAlert,
        _ => _pausedAlert,
    };

    /// <summary>배율이 바뀌면 다시 읽는다(트레이 아이콘 크기가 바뀐다).</summary>
    public void Reload()
    {
        Release();
        HICON icon;
        HRESULT hr = PInvoke.LoadIconMetric(WindowHost.Instance, (char*)AppIconResourceId, _LI_METRIC.LIM_SMALL, &icon);
        if (hr.Failed || icon.IsNull)
        {
            Log.Warn($"LoadIconMetric(app icon) failed 0x{hr.Value:X8}; using the default icon");
            PInvoke.LoadIconMetric(HINSTANCE.Null, (char*)32512 /* IDI_APPLICATION */, _LI_METRIC.LIM_SMALL, &icon);
        }
        _normal = icon;
        _paused = Variant(icon, gray: true, badge: false);
        _normalAlert = Variant(icon, gray: false, badge: true);
        _pausedAlert = Variant(icon, gray: true, badge: true);
    }

    /// <summary>회색·점 찍은 아이콘을 만든다. 실패하면 원래 아이콘을 쓴다.</summary>
    private static HICON Variant(HICON source, bool gray, bool badge)
    {
        ICONINFO info;
        if (!PInvoke.GetIconInfo(source, &info)) return source;
        HBITMAP color = info.hbmColor, mask = info.hbmMask;
        try
        {
            if (color.IsNull) return source;
            BITMAP bm;
            if (PInvoke.GetObject((HGDIOBJ)color.Value, sizeof(BITMAP), &bm) == 0) return source;
            int w = bm.bmWidth, h = bm.bmHeight;
            var pixels = new uint[w * h];
            var bmi = new BITMAPINFO();
            bmi.bmiHeader.biSize = (uint)sizeof(BITMAPINFOHEADER);
            bmi.bmiHeader.biWidth = w;
            bmi.bmiHeader.biHeight = -h;
            bmi.bmiHeader.biPlanes = 1;
            bmi.bmiHeader.biBitCount = 32;
            HDC dc = PInvoke.GetDC(HWND.Null);
            int lines;
            fixed (uint* p = pixels) lines = PInvoke.GetDIBits(dc, color, 0, (uint)h, p, &bmi, DIB_USAGE.DIB_RGB_COLORS);
            PInvoke.ReleaseDC(HWND.Null, dc);
            if (lines == 0) return source;

            IconPixels.Transform(pixels, w, h, gray, badge);

            void* bits;
            HBITMAP newColor = PInvoke.CreateDIBSection(HDC.Null, &bmi, DIB_USAGE.DIB_RGB_COLORS, &bits, HANDLE.Null, 0);
            if (newColor.IsNull) return source;
            fixed (uint* p = pixels) Buffer.MemoryCopy(p, bits, (long)w * h * 4, (long)w * h * 4);
            // 마스크는 0 으로 채운다(null 을 넘기면 내용이 정해지지 않는다 — 2026-12-15 리뷰). 32비트 알파가 있으면 마스크는 거의 쓰이지 않는다.
            int maskStride = ((w + 15) / 16) * 2;
            var maskBits = new byte[maskStride * h];
            HBITMAP newMask;
            fixed (byte* mb = maskBits) newMask = PInvoke.CreateBitmap(w, h, 1, 1, mb);
            var ii = new ICONINFO { fIcon = true, hbmColor = newColor, hbmMask = newMask };
            HICON result = PInvoke.CreateIconIndirect(&ii);
            PInvoke.DeleteObject((HGDIOBJ)newColor.Value);
            PInvoke.DeleteObject((HGDIOBJ)newMask.Value);
            return result.IsNull ? source : result;
        }
        finally
        {
            if (!color.IsNull) PInvoke.DeleteObject((HGDIOBJ)color.Value);
            if (!mask.IsNull) PInvoke.DeleteObject((HGDIOBJ)mask.Value);
        }
    }

    private void Release()
    {
        foreach (HICON h in new[] { _paused, _normalAlert, _pausedAlert })
            if (!h.IsNull && h != _normal) PInvoke.DestroyIcon(h);
        if (!_normal.IsNull) PInvoke.DestroyIcon(_normal);
        _normal = _paused = _normalAlert = _pausedAlert = default;
    }

    public void Dispose() => Release();
}

/// <summary>아이콘 픽셀 변환(32비트 BGRA, 알파 곱하지 않음). 순수 함수 — 단위 테스트 대상.</summary>
internal static class IconPixels
{
    public static void Transform(uint[] pixels, int w, int h, bool gray, bool badge)
    {
        if (gray)
        {
            for (int i = 0; i < pixels.Length; i++)
            {
                uint p = pixels[i];
                uint a = p >> 24, r = (p >> 16) & 0xFF, g = (p >> 8) & 0xFF, b = p & 0xFF;
                uint y = (r * 77 + g * 151 + b * 28) >> 8;
                y = (y + 0x50) * 3 / 4; // 조금 밝고 흐리게
                if (y > 255) y = 255;
                a = a * 3 / 4;
                pixels[i] = (a << 24) | (y << 16) | (y << 8) | y;
            }
        }
        if (badge)
        {
            // 오른쪽 아래 지름 = 크기의 45% 호박색 점, 테두리 1px 어둡게.
            double d = Math.Max(5, w * 0.45);
            double cx = w - d / 2 - 0.5, cy = h - d / 2 - 0.5, r = d / 2;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    double dist = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                    if (dist <= r - 1) pixels[y * w + x] = 0xFFF59E0Bu; // 호박색
                    else if (dist <= r) pixels[y * w + x] = 0xFF7C2D12u;
                }
        }
    }
}
