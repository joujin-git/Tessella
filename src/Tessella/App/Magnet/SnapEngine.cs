// SPDX-License-Identifier: GPL-3.0-or-later

using Tessella.Core.Geometry;

namespace Tessella.App.Magnet;

[Flags]
internal enum Edges
{
    None = 0,
    Left = 1,
    Top = 2,
    Right = 4,
    Bottom = 8,
    All = Left | Top | Right | Bottom,
}

/// <summary>
/// 붙을 후보 창 하나 — 프레임 사각형과 화면에 보이는 조각들(다른 창에 가려지지 않은 부분).
/// 안 보이는 모서리에는 붙지 않는다(MAG-01 「붙을 후보」).
/// </summary>
internal sealed class SnapWindow
{
    public SnapWindow(RectI frame, IReadOnlyList<RectI> visibleParts)
    {
        Frame = frame;
        VisibleParts = visibleParts;
        LeftEdge = EdgeIntervals(visibleParts, p => p.Left == frame.Left, p => (p.Top, p.Bottom));
        RightEdge = EdgeIntervals(visibleParts, p => p.Right == frame.Right, p => (p.Top, p.Bottom));
        TopEdge = EdgeIntervals(visibleParts, p => p.Top == frame.Top, p => (p.Left, p.Right));
        BottomEdge = EdgeIntervals(visibleParts, p => p.Bottom == frame.Bottom, p => (p.Left, p.Right));
    }

    public RectI Frame { get; }
    public IReadOnlyList<RectI> VisibleParts { get; }

    /// <summary>왼쪽 변에서 보이는 구간들(세로 방향 [시작, 끝)).</summary>
    public (int Start, int End)[] LeftEdge { get; }
    public (int Start, int End)[] RightEdge { get; }

    /// <summary>위쪽 변에서 보이는 구간들(가로 방향).</summary>
    public (int Start, int End)[] TopEdge { get; }
    public (int Start, int End)[] BottomEdge { get; }

    public static SnapWindow FullyVisible(RectI frame) => new(frame, [frame]);

    private static (int, int)[] EdgeIntervals(IReadOnlyList<RectI> parts, Func<RectI, bool> onEdge, Func<RectI, (int, int)> span)
    {
        var list = new List<(int, int)>();
        foreach (var p in parts)
            if (!p.IsEmpty && onEdge(p)) list.Add(span(p));
        return [.. list];
    }
}

/// <summary>흡착 계산 결과.</summary>
internal readonly record struct SnapResult(RectI Rect, Edges Snapped)
{
    public bool HasSnap => Snapped != Edges.None;
}

/// <summary>
/// 자석 흡착 계산(MAG-01 이동 흡착, MAG-02 줄 맞춤, MAG-03 크기 조절 흡착). 순수 함수 — 단위 테스트 대상.
/// <list type="bullet">
/// <item>붙는 곳: 모니터 작업 영역의 안쪽 가장자리(작업 표시줄 경계·모니터 경계 포함), 다른 창의 바깥 모서리.</item>
/// <item>다른 창의 변에는 맞닿는 방향과 직각으로 겹치거나 맞닿을 때만, 그리고 그 변의 보이는 부분에만 붙는다.</item>
/// <item>같은 축에 붙을 곳이 여럿이면 가장 가까운 곳. 거리가 같으면 다른 창 모서리(화면 가장자리보다 우선).</item>
/// <item>줄 맞춤: 어떤 창 옆에 붙었으면, 맞닿지 않은 방향의 변도 그 창의 같은 변에 가까우면 맞춘다.</item>
/// </list>
/// </summary>
internal static class SnapEngine
{
    private enum Source
    {
        WorkArea = 0,
        Alignment = 1,
        Window = 2,
    }

    private readonly record struct Candidate(int Delta, Source Source);

    /// <summary>창을 옮긴 뒤(이동) 붙을 자리.</summary>
    public static SnapResult SnapMove(RectI rect, IReadOnlyList<RectI> workAreas, IReadOnlyList<SnapWindow> windows, int distance)
    {
        if (distance <= 0) return new SnapResult(rect, Edges.None);

        var xs = new List<Candidate>();
        var ys = new List<Candidate>();
        AddWorkAreaX(xs, rect, workAreas, Edges.Left | Edges.Right);
        AddWorkAreaY(ys, rect, workAreas, Edges.Top | Edges.Bottom);
        AddWindowX(xs, rect, windows, Edges.Left | Edges.Right);
        AddWindowY(ys, rect, windows, Edges.Top | Edges.Bottom);

        Candidate? bx = Best(xs, distance);
        Candidate? by = Best(ys, distance);

        // 줄 맞춤(MAG-02): 옆(가로)에 붙은 창이 있으면 세로 줄을, 위아래에 붙은 창이 있으면 가로 줄을 그 창에 맞춘다.
        RectI afterX = rect.Offset(bx?.Delta ?? 0, 0);
        RectI afterY = rect.Offset(0, by?.Delta ?? 0);
        foreach (var w in windows)
        {
            if (TouchesHorizontally(afterX, w))
            {
                ys.Add(new Candidate(w.Frame.Top - rect.Top, Source.Alignment));
                ys.Add(new Candidate(w.Frame.Bottom - rect.Bottom, Source.Alignment));
            }
            if (TouchesVertically(afterY, w))
            {
                xs.Add(new Candidate(w.Frame.Left - rect.Left, Source.Alignment));
                xs.Add(new Candidate(w.Frame.Right - rect.Right, Source.Alignment));
            }
        }
        bx = Best(xs, distance);
        by = Best(ys, distance);

        Edges snapped = Edges.None;
        int dx = bx?.Delta ?? 0;
        int dy = by?.Delta ?? 0;
        if (bx is not null) snapped |= Edges.Left | Edges.Right;
        if (by is not null) snapped |= Edges.Top | Edges.Bottom;
        return new SnapResult(rect.Offset(dx, dy), snapped);
    }

    /// <summary>창 크기를 바꾼 뒤(끈 변 <paramref name="dragged"/>만) 붙을 자리(MAG-03).</summary>
    public static SnapResult SnapResize(RectI rect, Edges dragged, IReadOnlyList<RectI> workAreas, IReadOnlyList<SnapWindow> windows, int distance, int minSize = 32)
    {
        if (distance <= 0 || dragged == Edges.None) return new SnapResult(rect, Edges.None);

        int left = rect.Left, top = rect.Top, right = rect.Right, bottom = rect.Bottom;
        Edges snapped = Edges.None;

        foreach (Edges edge in new[] { Edges.Left, Edges.Right, Edges.Top, Edges.Bottom })
        {
            if ((dragged & edge) == 0) continue;
            var list = new List<Candidate>();
            bool horizontal = edge is Edges.Left or Edges.Right;
            if (horizontal)
            {
                AddWorkAreaX(list, rect, workAreas, edge);
                AddWindowX(list, rect, windows, edge);
                // 줄 맞춤: 위아래로 맞닿은 창의 같은 변.
                foreach (var w in windows)
                    if (TouchesVertically(rect, w))
                        list.Add(new Candidate((edge == Edges.Left ? w.Frame.Left - rect.Left : w.Frame.Right - rect.Right), Source.Alignment));
            }
            else
            {
                AddWorkAreaY(list, rect, workAreas, edge);
                AddWindowY(list, rect, windows, edge);
                foreach (var w in windows)
                    if (TouchesHorizontally(rect, w))
                        list.Add(new Candidate((edge == Edges.Top ? w.Frame.Top - rect.Top : w.Frame.Bottom - rect.Bottom), Source.Alignment));
            }
            Candidate? best = Best(list, distance);
            if (best is null) continue;
            switch (edge)
            {
                case Edges.Left: left += best.Value.Delta; break;
                case Edges.Right: right += best.Value.Delta; break;
                case Edges.Top: top += best.Value.Delta; break;
                case Edges.Bottom: bottom += best.Value.Delta; break;
            }
            snapped |= edge;
        }

        // 붙인 결과가 너무 작아지면(변이 뒤집히는 등) 붙이지 않는다.
        if (right - left < minSize || bottom - top < minSize) return new SnapResult(rect, Edges.None);
        return new SnapResult(new RectI(left, top, right, bottom), snapped);
    }

    private static void AddWorkAreaX(List<Candidate> list, RectI rect, IReadOnlyList<RectI> workAreas, Edges edges)
    {
        foreach (var wa in workAreas)
        {
            if (!(rect.Top < wa.Bottom && wa.Top < rect.Bottom)) continue; // 세로로 겹치는 모니터만
            if ((edges & Edges.Left) != 0) list.Add(new Candidate(wa.Left - rect.Left, Source.WorkArea));
            if ((edges & Edges.Right) != 0) list.Add(new Candidate(wa.Right - rect.Right, Source.WorkArea));
        }
    }

    private static void AddWorkAreaY(List<Candidate> list, RectI rect, IReadOnlyList<RectI> workAreas, Edges edges)
    {
        foreach (var wa in workAreas)
        {
            if (!(rect.Left < wa.Right && wa.Left < rect.Right)) continue;
            if ((edges & Edges.Top) != 0) list.Add(new Candidate(wa.Top - rect.Top, Source.WorkArea));
            if ((edges & Edges.Bottom) != 0) list.Add(new Candidate(wa.Bottom - rect.Bottom, Source.WorkArea));
        }
    }

    /// <summary>
    /// 다른 창의 바깥 모서리(가로 방향): 끄는 창의 왼쪽 변 → 그 창의 오른쪽 변, 오른쪽 변 → 그 창의 왼쪽 변.
    /// 그 창의 변 중 보이는 구간이 끄는 창의 세로 범위와 겹치거나 맞닿아야 한다.
    /// </summary>
    private static void AddWindowX(List<Candidate> list, RectI rect, IReadOnlyList<SnapWindow> windows, Edges edges)
    {
        foreach (var w in windows)
        {
            if ((edges & Edges.Left) != 0 && Overlaps(w.RightEdge, rect.Top, rect.Bottom))
                list.Add(new Candidate(w.Frame.Right - rect.Left, Source.Window));
            if ((edges & Edges.Right) != 0 && Overlaps(w.LeftEdge, rect.Top, rect.Bottom))
                list.Add(new Candidate(w.Frame.Left - rect.Right, Source.Window));
        }
    }

    private static void AddWindowY(List<Candidate> list, RectI rect, IReadOnlyList<SnapWindow> windows, Edges edges)
    {
        foreach (var w in windows)
        {
            if ((edges & Edges.Top) != 0 && Overlaps(w.BottomEdge, rect.Left, rect.Right))
                list.Add(new Candidate(w.Frame.Bottom - rect.Top, Source.Window));
            if ((edges & Edges.Bottom) != 0 && Overlaps(w.TopEdge, rect.Left, rect.Right))
                list.Add(new Candidate(w.Frame.Top - rect.Bottom, Source.Window));
        }
    }

    /// <summary>보이는 구간 중 하나라도 [start, end] 와 겹치거나 맞닿는가.</summary>
    private static bool Overlaps((int Start, int End)[] intervals, int start, int end)
    {
        foreach (var (s, e) in intervals)
            if (s <= end && start <= e) return true;
        return false;
    }

    /// <summary>두 창이 가로로 나란히 맞닿아 있는가(세로 범위가 겹치거나 맞닿음).</summary>
    private static bool TouchesHorizontally(RectI rect, SnapWindow w) =>
        (rect.Left == w.Frame.Right || rect.Right == w.Frame.Left)
        && rect.Top <= w.Frame.Bottom && w.Frame.Top <= rect.Bottom;

    /// <summary>두 창이 세로로 위아래 맞닿아 있는가(가로 범위가 겹치거나 맞닿음).</summary>
    private static bool TouchesVertically(RectI rect, SnapWindow w) =>
        (rect.Top == w.Frame.Bottom || rect.Bottom == w.Frame.Top)
        && rect.Left <= w.Frame.Right && w.Frame.Left <= rect.Right;

    /// <summary>흡착 거리 안에서 가장 가까운 후보. 거리가 같으면 다른 창 모서리 → 줄 맞춤 → 화면 가장자리 순.</summary>
    private static Candidate? Best(List<Candidate> list, int distance)
    {
        Candidate? best = null;
        foreach (var c in list)
        {
            int d = Math.Abs(c.Delta);
            if (d > distance) continue;
            if (best is null)
            {
                best = c;
                continue;
            }
            int bd = Math.Abs(best.Value.Delta);
            if (d < bd || (d == bd && c.Source > best.Value.Source)) best = c;
        }
        return best;
    }

    /// <summary>
    /// 창들의 보이는 부분 계산. <paramref name="zOrdered"/> 는 위(앞)에서 아래(뒤) 순서이고, 각 항목은 그 창이 붙을 후보인지와
    /// 다른 창을 가리는지를 함께 준다. 끄는 창 자신은 넣지 않는다.
    /// </summary>
    public static List<SnapWindow> BuildCandidates(IReadOnlyList<(RectI Frame, bool IsCandidate, bool IsOccluder)> zOrdered, int maxParts = 256)
    {
        var result = new List<SnapWindow>();
        var occluders = new List<RectI>();
        var scratch = new List<RectI>();
        foreach (var (frame, isCandidate, isOccluder) in zOrdered)
        {
            if (isCandidate && !frame.IsEmpty)
            {
                var parts = new List<RectI> { frame };
                foreach (var o in occluders)
                {
                    scratch.Clear();
                    foreach (var p in parts) p.Subtract(o, scratch);
                    parts.Clear();
                    parts.AddRange(scratch);
                    if (parts.Count == 0 || parts.Count > maxParts) break;
                }
                if (parts.Count > 0) result.Add(new SnapWindow(frame, parts));
            }
            if (isOccluder && !frame.IsEmpty) occluders.Add(frame);
        }
        return result;
    }
}
