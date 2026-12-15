// SPDX-License-Identifier: GPL-3.0-or-later

using Tessella.App.Magnet;
using Tessella.Core.Geometry;

namespace Tessella.App.Drag;

internal enum DragKind
{
    /// <summary>아직 모른다(창이 움직이기 전).</summary>
    Unknown,
    Move,
    Resize,
}

/// <summary>
/// 끌기가 이동인지 크기 조절인지, 크기 조절이면 어느 변인지 판단한다(MAG-01·03, ZONE-01 「옮길 때만」). 순수 함수 — 단위 테스트 대상.
/// Windows 는 끌기 시작 신호에 이 정보를 주지 않는다. 그래서 ① 끌기 시작 때 커서 위치(창 테두리 근처인가)와 창의 적중 판정 결과로 짐작하고
/// ② 창이 실제로 바뀐 모양(크기가 같으면 이동)으로 고친다.
/// </summary>
internal static class DragInference
{
    // WM_NCHITTEST 결과값
    private const int HtClient = 1, HtCaption = 2, HtSysMenu = 3, HtMinButton = 8, HtMaxButton = 9;
    private const int HtLeft = 10, HtRight = 11, HtTop = 12, HtTopLeft = 13, HtTopRight = 14, HtBottom = 15, HtBottomLeft = 16, HtBottomRight = 17;

    /// <summary>적중 판정(WM_NCHITTEST) 결과 → 끌기 종류. 모르는 값이면 Unknown.</summary>
    public static (DragKind Kind, Edges Edges) FromHitTest(int hit) => hit switch
    {
        HtCaption or HtClient or HtSysMenu or HtMinButton or HtMaxButton => (DragKind.Move, Edges.None),
        HtLeft => (DragKind.Resize, Edges.Left),
        HtRight => (DragKind.Resize, Edges.Right),
        HtTop => (DragKind.Resize, Edges.Top),
        HtBottom => (DragKind.Resize, Edges.Bottom),
        HtTopLeft => (DragKind.Resize, Edges.Top | Edges.Left),
        HtTopRight => (DragKind.Resize, Edges.Top | Edges.Right),
        HtBottomLeft => (DragKind.Resize, Edges.Bottom | Edges.Left),
        HtBottomRight => (DragKind.Resize, Edges.Bottom | Edges.Right),
        _ => (DragKind.Unknown, Edges.None),
    };

    /// <summary>
    /// 커서가 창 프레임 밖(보이지 않는 리사이즈 테두리)이나 프레임 안쪽 가장자리 띠에 있으면 그 변의 크기 조절로 본다. 그 밖은 이동.
    /// </summary>
    public static (DragKind Kind, Edges Edges) FromGeometry(RectI frame, int cursorX, int cursorY, double scale, bool resizable)
    {
        if (!resizable) return (DragKind.Move, Edges.None);
        int band = Math.Max(3, (int)Math.Round(4 * scale));
        Edges e = Edges.None;
        if (cursorX < frame.Left + band) e |= Edges.Left;
        else if (cursorX >= frame.Right - band) e |= Edges.Right;
        if (cursorY < frame.Top + band) e |= Edges.Top;
        else if (cursorY >= frame.Bottom - band) e |= Edges.Bottom;
        return e == Edges.None ? (DragKind.Move, Edges.None) : (DragKind.Resize, e);
    }

    /// <summary>
    /// 시작 때와 지금의 프레임을 비교해 고친다. 크기가 같고 자리가 바뀌었으면 이동. 크기가 바뀌었으면(최대화 창을 끌어 내린 경우 제외)
    /// 바뀐 변으로 크기 조절. 양쪽 변이 함께 바뀌며 크기도 바뀌면(배율이 다른 모니터로 옮겨 앱이 크기를 바꾼 경우) 이동으로 둔다.
    /// </summary>
    public static (DragKind Kind, Edges Edges) Refine((DragKind Kind, Edges Edges) guess, RectI start, RectI now, bool startedMaximized)
    {
        if (start == now) return guess;
        if (startedMaximized) return (DragKind.Move, Edges.None);
        bool sameSize = start.Width == now.Width && start.Height == now.Height;
        if (sameSize) return (DragKind.Move, Edges.None);
        Edges changed = Edges.None;
        if (start.Left != now.Left) changed |= Edges.Left;
        if (start.Right != now.Right) changed |= Edges.Right;
        if (start.Top != now.Top) changed |= Edges.Top;
        if (start.Bottom != now.Bottom) changed |= Edges.Bottom;
        bool bothX = (changed & (Edges.Left | Edges.Right)) == (Edges.Left | Edges.Right);
        bool bothY = (changed & (Edges.Top | Edges.Bottom)) == (Edges.Top | Edges.Bottom);
        if (guess.Kind == DragKind.Resize)
        {
            // 적중 판정이 크기 조절이라고 했으면 그 변을 믿는다(변이 한쪽만 바뀌는 게 보통).
            return guess;
        }
        if (bothX || bothY) return (DragKind.Move, Edges.None);
        return (DragKind.Resize, changed);
    }

    /// <summary>창 내용 표시 끔(끄는 동안 테두리만 보임)일 때 — 시작 프레임과 커서 이동량으로 지금 자리를 계산한다(docs/portable-design.md 3절).</summary>
    public static RectI Project(RectI start, DragKind kind, Edges edges, int dx, int dy)
    {
        if (kind != DragKind.Resize) return start.Offset(dx, dy);
        int l = start.Left, t = start.Top, r = start.Right, b = start.Bottom;
        if ((edges & Edges.Left) != 0) l += dx;
        if ((edges & Edges.Right) != 0) r += dx;
        if ((edges & Edges.Top) != 0) t += dy;
        if ((edges & Edges.Bottom) != 0) b += dy;
        return new RectI(l, t, Math.Max(r, l + 1), Math.Max(b, t + 1));
    }
}
