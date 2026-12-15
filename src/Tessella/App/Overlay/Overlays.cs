// SPDX-License-Identifier: GPL-3.0-or-later

using Tessella.App.Config;
using Tessella.Core.Geometry;
using Tessella.Core.Rendering;
using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.Direct2D.Common;

namespace Tessella.App.Overlay;

/// <summary>
/// 끄는 동안 붙을 자리를 보여 주는 테두리(MAG-01 「미리보기 테두리」). 붙을 곳이 있을 때만 보인다.
/// 창 프레임 자리에 둥근 모서리 테두리(Windows 11 창 모서리와 같은 8px)와 옅은 바탕을 그린다.
/// </summary>
internal sealed unsafe class PreviewOverlay : IDisposable
{
    private readonly LayeredOverlay _overlay = new();
    private RectI _drawnSize;
    private uint _drawnKey;

    public bool IsVisible => _overlay.IsVisible;

    public void Show(RectI frame, Settings s, double scale)
    {
        if (frame.IsEmpty) { Hide(); return; }
        uint key = s.PreviewColor ^ (uint)(s.PreviewThickness * 100) ^ (uint)(s.PreviewOpacity * 1000) ^ (uint)(scale * 100) << 16;
        if (_overlay.IsVisible && _drawnSize.Width == frame.Width && _drawnSize.Height == frame.Height && key == _drawnKey)
        {
            _overlay.MoveTo(frame.Left, frame.Top);
            return;
        }
        float thickness = (float)Math.Max(1, Math.Round(s.PreviewThickness * scale));
        float radius = (float)(8 * scale);
        _overlay.Show(frame, (target, w, h) =>
        {
            var fill = LayeredOverlay.Brush(target, LayeredOverlay.Color(s.PreviewColor, (float)s.PreviewOpacity * 0.15f));
            var stroke = LayeredOverlay.Brush(target, LayeredOverlay.Color(s.PreviewColor, (float)s.PreviewOpacity));
            float inset = thickness / 2f;
            var rr = new D2D1_ROUNDED_RECT
            {
                rect = LayeredOverlay.RectF(inset, inset, w - inset, h - inset),
                radiusX = radius,
                radiusY = radius,
            };
            target.FillRoundedRectangle(&rr, fill);
            target.DrawRoundedRectangle(&rr, stroke, thickness, null);
            ComRelease.Release(fill);
            ComRelease.Release(stroke);
        });
        _drawnSize = frame;
        _drawnKey = key;
    }

    public void Hide() => _overlay.Hide();

    /// <summary>끌기가 끝나면 그림판을 놓는다(메모리).</summary>
    public void Trim() => _overlay.Trim();

    public void Dispose() => _overlay.Dispose();
}

/// <summary>
/// 구역 표시(VIS-02). 끄는 동안 커서가 있는 모니터의 작업 영역에 지금 레이아웃의 구역을 반투명하게 그리고 커서가 있는 구역을 강조한다.
/// 레이아웃을 바꾸면 몇 번째 레이아웃인지 순번 점으로 잠깐 보여 준다(글자는 쓰지 않는다 — DirectWrite 흔적 미측정).
/// </summary>
internal sealed unsafe class ZoneOverlay : IDisposable
{
    private readonly LayeredOverlay _overlay = new();
    private (RectI Area, int Layout, int Highlight, bool Indicator, int Count) _drawn = (default, -2, -2, false, 0);

    public bool IsVisible => _overlay.IsVisible;

    /// <param name="workArea">그릴 작업 영역(화면 좌표).</param>
    /// <param name="zones">구역들(화면 좌표).</param>
    /// <param name="highlight">강조할 구역 번호(-1 이면 없음).</param>
    /// <param name="layoutIndex">지금 레이아웃 번호(0부터).</param>
    /// <param name="layoutCount">이 모니터의 레이아웃 수.</param>
    /// <param name="showIndicator">순번 점을 보일지.</param>
    public void Show(RectI workArea, IReadOnlyList<RectI> zones, int highlight, int layoutIndex, int layoutCount, bool showIndicator, Settings s, double scale)
    {
        var key = (workArea, layoutIndex, highlight, showIndicator, layoutCount);
        if (_overlay.IsVisible && key == _drawn) return;
        _drawn = key;

        float border = (float)(s.ZoneBorderThickness * scale);
        float gap = (float)Math.Round(3 * scale);
        float radius = (float)(6 * scale);
        _overlay.Show(workArea, (target, w, h) =>
        {
            var fill = LayeredOverlay.Brush(target, LayeredOverlay.Color(s.ZoneColor, (float)s.ZoneOpacity));
            var hot = LayeredOverlay.Brush(target, LayeredOverlay.Color(s.ZoneColor, (float)s.ZoneHighlightOpacity));
            var stroke = LayeredOverlay.Brush(target, LayeredOverlay.Color(s.ZoneBorderColor, (float)s.ZoneBorderOpacity));
            for (int i = 0; i < zones.Count; i++)
            {
                RectI z = zones[i];
                float l = z.Left - workArea.Left + gap, t = z.Top - workArea.Top + gap;
                float r = z.Right - workArea.Left - gap, b = z.Bottom - workArea.Top - gap;
                if (r <= l || b <= t) continue;
                var rr = new D2D1_ROUNDED_RECT { rect = LayeredOverlay.RectF(l, t, r, b), radiusX = radius, radiusY = radius };
                target.FillRoundedRectangle(&rr, i == highlight ? hot : fill);
                if (border > 0) target.DrawRoundedRectangle(&rr, stroke, border, null);
            }
            if (showIndicator && layoutCount > 0) DrawIndicator(target, w, layoutIndex, layoutCount, scale, s);
            ComRelease.Release(fill);
            ComRelease.Release(hot);
            ComRelease.Release(stroke);
        });
    }

    /// <summary>순번 점 — 레이아웃 수만큼 점을 그리고 지금 레이아웃을 채운다(작업 영역 위쪽 가운데).</summary>
    private static void DrawIndicator(ID2D1RenderTarget target, int width, int index, int count, double scale, Settings s)
    {
        float r = (float)(6 * scale);
        float spacing = (float)(20 * scale);
        float pad = (float)(12 * scale);
        float totalW = (count - 1) * spacing + 2 * r + 2 * pad;
        float totalH = 2 * r + 2 * pad;
        float left = (width - totalW) / 2f;
        float top = (float)(24 * scale);
        var bg = LayeredOverlay.Brush(target, new D2D1_COLOR_F { r = 0.08f, g = 0.09f, b = 0.11f, a = 0.82f });
        var on = LayeredOverlay.Brush(target, LayeredOverlay.Color(s.ZoneColor | 0xFF000000u));
        var off = LayeredOverlay.Brush(target, new D2D1_COLOR_F { r = 1, g = 1, b = 1, a = 0.55f });
        var pill = new D2D1_ROUNDED_RECT { rect = LayeredOverlay.RectF(left, top, left + totalW, top + totalH), radiusX = totalH / 2, radiusY = totalH / 2 };
        target.FillRoundedRectangle(&pill, bg);
        for (int i = 0; i < count; i++)
        {
            var e = new D2D1_ELLIPSE { point = new() { x = left + pad + r + i * spacing, y = top + pad + r }, radiusX = r, radiusY = r };
            if (i == index) target.FillEllipse(&e, on);
            else target.DrawEllipse(&e, off, (float)Math.Max(1.5, 1.5 * scale), null);
        }
        ComRelease.Release(bg);
        ComRelease.Release(on);
        ComRelease.Release(off);
    }

    public void Hide()
    {
        _overlay.Hide();
        _drawn = (default, -2, -2, false, 0);
    }

    /// <summary>끌기가 끝나면 그림판을 놓는다(메모리).</summary>
    public void Trim()
    {
        _overlay.Trim();
        _drawn = (default, -2, -2, false, 0);
    }

    public void Dispose() => _overlay.Dispose();
}
