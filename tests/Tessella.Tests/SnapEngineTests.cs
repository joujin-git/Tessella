// SPDX-License-Identifier: GPL-3.0-or-later

using Tessella.App.Magnet;
using Tessella.Core.Geometry;

namespace Tessella.Tests;

/// <summary>자석 흡착 계산(MAG-01·02·03).</summary>
public class SnapEngineTests
{
    private static readonly RectI Work = new(0, 0, 1920, 1040); // 작업 표시줄 40px
    private static readonly RectI[] Works = [Work];
    private const int D = 10;

    private static RectI R(int x, int y, int w, int h) => RectI.FromXywh(x, y, w, h);

    [Fact]
    public void Snaps_to_work_area_left_edge_within_distance()
    {
        var r = SnapEngine.SnapMove(R(7, 200, 600, 400), Works, [], D);
        Assert.Equal(R(0, 200, 600, 400), r.Rect);
        Assert.True(r.HasSnap);
    }

    [Fact]
    public void Exactly_at_distance_snaps_one_more_does_not()
    {
        Assert.Equal(R(0, 200, 600, 400), SnapEngine.SnapMove(R(10, 200, 600, 400), Works, [], D).Rect);
        var r = SnapEngine.SnapMove(R(11, 200, 600, 400), Works, [], D);
        Assert.Equal(R(11, 200, 600, 400), r.Rect);
        Assert.False(r.HasSnap);
    }

    [Fact]
    public void Snaps_to_taskbar_boundary_not_monitor_bottom()
    {
        var r = SnapEngine.SnapMove(R(300, 1040 - 400 - 6, 600, 400), Works, [], D);
        Assert.Equal(1040, r.Rect.Bottom);
    }

    [Fact]
    public void Snaps_to_other_window_outer_edge()
    {
        var other = SnapWindow.FullyVisible(R(500, 300, 400, 300)); // 오른쪽 변 x=900
        var r = SnapEngine.SnapMove(R(906, 350, 300, 200), Works, [other], D);
        Assert.Equal(900, r.Rect.Left);
        Assert.Equal(350, r.Rect.Top);
    }

    [Fact]
    public void Aligns_top_with_neighbour_after_side_snap()
    {
        var other = SnapWindow.FullyVisible(R(500, 300, 400, 300));
        var r = SnapEngine.SnapMove(R(906, 305, 300, 200), Works, [other], D);
        Assert.Equal(R(900, 300, 300, 200), r.Rect);
    }

    [Fact]
    public void Aligns_bottom_with_neighbour()
    {
        var other = SnapWindow.FullyVisible(R(500, 300, 400, 300)); // 아래 600
        var r = SnapEngine.SnapMove(R(895, 396, 300, 200), Works, [other], D); // 아래 596
        Assert.Equal(R(900, 400, 300, 200), r.Rect);
    }

    [Fact]
    public void Diagonal_window_is_not_a_candidate()
    {
        var other = SnapWindow.FullyVisible(R(500, 300, 400, 300)); // 오른쪽 900, 아래 600
        var r = SnapEngine.SnapMove(R(905, 620, 300, 200), Works, [other], D);
        Assert.Equal(R(905, 620, 300, 200), r.Rect);
    }

    [Fact]
    public void Touching_corner_counts_as_adjacent()
    {
        var other = SnapWindow.FullyVisible(R(500, 300, 400, 300));
        // 윗변이 상대 아랫변과 정확히 맞닿음 → 세로 범위가 「맞닿은」 것으로 본다(겹치거나 맞닿은 창의 변).
        var r = SnapEngine.SnapMove(R(905, 600, 300, 200), Works, [other], D);
        Assert.Equal(900, r.Rect.Left);
    }

    [Fact]
    public void Nearest_candidate_wins()
    {
        var a = SnapWindow.FullyVisible(R(500, 300, 400, 300)); // 오른쪽 900
        var b = SnapWindow.FullyVisible(R(504, 600, 400, 300)); // 오른쪽 904
        var r = SnapEngine.SnapMove(R(905, 550, 300, 200), Works, [a, b], D);
        Assert.Equal(904, r.Rect.Left);
    }

    [Fact]
    public void Tie_prefers_window_edge_over_screen_edge()
    {
        // 화면 가장자리 0 과 다른 창 오른쪽 변 12 사이 6 지점 — 둘 다 거리 6.
        var w = SnapWindow.FullyVisible(R(-388, 100, 400, 800)); // 오른쪽 12
        var r = SnapEngine.SnapMove(R(6, 300, 300, 200), Works, [w], D);
        Assert.Equal(12, r.Rect.Left);
    }

    [Fact]
    public void Hidden_edge_is_not_a_candidate()
    {
        var b = R(500, 300, 400, 300); // 오른쪽 변 x=900
        var cover = R(850, 250, 200, 400); // B 오른쪽 변 전체를 가림
        var list = SnapEngine.BuildCandidates([(cover, true, true), (b, true, true)]);
        var r = SnapEngine.SnapMove(R(906, 350, 300, 200), Works, list, D);
        Assert.NotEqual(900, r.Rect.Left);
    }

    [Fact]
    public void Partly_visible_edge_counts_where_visible()
    {
        var b = R(500, 300, 400, 300); // 오른쪽 변 y 300~600
        var cover = R(850, 250, 200, 200); // y 250~450 만 가림 → 450~600 보임
        var list = SnapEngine.BuildCandidates([(cover, true, true), (b, true, true)]);
        Assert.Equal(900, SnapEngine.SnapMove(R(906, 500, 300, 200), Works, list, D).Rect.Left);
        // 가려진 부분(y 300~440)에만 닿는 창은 B 에 붙지 않는다.
        Assert.NotEqual(900, SnapEngine.SnapMove(R(906, 200, 300, 120), Works, list, D).Rect.Left);
    }

    [Fact]
    public void Monitor_boundary_snaps_both_ways()
    {
        RectI left = new(0, 0, 1920, 1080), right = new(1920, 0, 3840, 1080);
        RectI[] works = [left, right];
        // 오른쪽 변이 경계 근처 → 왼쪽 모니터 안쪽으로
        Assert.Equal(1920, SnapEngine.SnapMove(R(1920 - 600 + 7, 200, 600, 400), works, [], D).Rect.Right);
        // 왼쪽 변이 경계 근처 → 오른쪽 모니터 안쪽으로
        Assert.Equal(1920, SnapEngine.SnapMove(R(1920 - 6, 200, 600, 400), works, [], D).Rect.Left);
    }

    [Fact]
    public void Work_area_of_other_monitor_without_vertical_overlap_is_ignored()
    {
        RectI top = new(0, 0, 1920, 1080), below = new(100, 1080, 2020, 2160);
        var r = SnapEngine.SnapMove(R(105, 100, 600, 400), [top, below], [], D); // 아래 모니터 왼쪽 100 은 세로로 안 겹침
        Assert.Equal(105, r.Rect.Left);
    }

    [Fact]
    public void Zero_distance_never_snaps()
    {
        var r = SnapEngine.SnapMove(R(1, 1, 600, 400), Works, [], 0);
        Assert.False(r.HasSnap);
        Assert.Equal(R(1, 1, 600, 400), r.Rect);
    }

    [Fact]
    public void Resize_snaps_only_dragged_edge()
    {
        var other = SnapWindow.FullyVisible(R(1000, 100, 400, 400)); // 왼쪽 1000
        // 오른쪽 변을 끌어 994, 왼쪽 변은 작업 영역 가장자리 근처(3)지만 끌지 않았으므로 그대로.
        var r = SnapEngine.SnapResize(new RectI(3, 150, 994, 450), Edges.Right, Works, [other], D);
        Assert.Equal(new RectI(3, 150, 1000, 450), r.Rect);
        Assert.Equal(Edges.Right, r.Snapped);
    }

    [Fact]
    public void Resize_aligns_bottom_with_attached_neighbour()
    {
        var other = SnapWindow.FullyVisible(R(600, 100, 400, 500)); // 왼쪽 600, 아래 600
        var r = SnapEngine.SnapResize(new RectI(200, 100, 600, 593), Edges.Bottom, Works, [other], D);
        Assert.Equal(600, r.Rect.Bottom);
    }

    [Fact]
    public void Resize_that_would_collapse_is_not_snapped()
    {
        var other = SnapWindow.FullyVisible(R(105, 0, 400, 1000)); // 왼쪽 105
        var start = new RectI(100, 100, 110, 400); // 폭 10, 오른쪽 변 110 → 105 로 붙으면 폭 5
        var r = SnapEngine.SnapResize(start, Edges.Right, Works, [other], D, minSize: 32);
        Assert.Equal(start, r.Rect);
    }

    [Fact]
    public void Corner_resize_snaps_both_edges()
    {
        var r = SnapEngine.SnapResize(new RectI(300, 300, 1914, 1035), Edges.Right | Edges.Bottom, Works, [], D);
        Assert.Equal(new RectI(300, 300, 1920, 1040), r.Rect);
    }

    [Fact]
    public void Visible_parts_subtract_all_occluders_above()
    {
        var a = R(0, 0, 100, 100);
        var list = SnapEngine.BuildCandidates([(R(0, 0, 50, 100), false, true), (R(50, 0, 50, 50), false, true), (a, true, true)]);
        var w = Assert.Single(list);
        long area = w.VisibleParts.Sum(p => p.Area);
        Assert.Equal(50 * 50, area);
    }

    [Fact]
    public void Fully_covered_window_is_dropped()
    {
        var list = SnapEngine.BuildCandidates([(R(0, 0, 200, 200), false, true), (R(10, 10, 100, 100), true, true)]);
        Assert.Empty(list);
    }

    [Fact]
    public void Non_occluder_does_not_hide()
    {
        var list = SnapEngine.BuildCandidates([(R(0, 0, 200, 200), false, false), (R(10, 10, 100, 100), true, true)]);
        Assert.Single(list);
    }
}
