// SPDX-License-Identifier: GPL-3.0-or-later

using Tessella.App.Drag;
using Tessella.App.Magnet;
using Tessella.App.Targeting;
using Tessella.Core.Geometry;
using Tessella.Core.Windowing;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Tessella.Tests;

/// <summary>대상 창 고르기(CFG-01·02), 붙을 후보(MAG-01), 끌기 종류 판단.</summary>
public class RulesAndInferenceTests
{
    private static readonly ExcludedApps None = new([]);

    private static WindowFacts Normal(string exe = "notepad.exe") => new()
    {
        ClassName = "Notepad",
        Style = WINDOW_STYLE.WS_OVERLAPPEDWINDOW | WINDOW_STYLE.WS_VISIBLE,
        IsTopLevel = true,
        Visible = true,
        Frame = RectI.FromXywh(100, 100, 800, 600),
        ExeName = exe,
    };

    [Fact]
    public void Normal_window_is_move_zone_and_snap_target()
    {
        var f = Normal();
        Assert.Equal(TargetVerdict.Target, WindowRules.CheckMoveTarget(f, None));
        Assert.True(WindowRules.IsZoneTarget(f, None));
        Assert.Equal(TargetVerdict.Target, WindowRules.CheckSnapCandidate(f, None));
    }

    [Fact]
    public void KoEnVue_like_tool_window_is_neither_moved_nor_snapped_to()
    {
        // KoEnVue 표시기: WS_POPUP + WS_EX_LAYERED|TOPMOST|TOOLWINDOW|NOACTIVATE, 제목 없음, Windows 기본 끌기(HTCAPTION)로 옮긴다.
        var f = Normal("KoEnVue.exe") with
        {
            Style = WINDOW_STYLE.WS_POPUP | WINDOW_STYLE.WS_VISIBLE,
            ExStyle = WINDOW_EX_STYLE.WS_EX_LAYERED | WINDOW_EX_STYLE.WS_EX_TOPMOST | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW | WINDOW_EX_STYLE.WS_EX_NOACTIVATE,
            Frame = RectI.FromXywh(500, 500, 120, 40),
        };
        Assert.Equal(TargetVerdict.ToolWindow, WindowRules.CheckMoveTarget(f, None));
        Assert.Equal(TargetVerdict.ToolWindow, WindowRules.CheckSnapCandidate(f, None));
    }

    [Fact]
    public void Custom_frame_popup_app_is_a_target()
    {
        // Chrome·Electron 처럼 WS_POPUP + 직접 그린 제목 표시줄 — 끌기 신호가 오면 대상(CFG-02 [T]).
        var f = Normal("chrome.exe") with { Style = WINDOW_STYLE.WS_POPUP | WINDOW_STYLE.WS_THICKFRAME | WINDOW_STYLE.WS_VISIBLE, ClassName = "Chrome_WidgetWin_1" };
        Assert.Equal(TargetVerdict.Target, WindowRules.CheckMoveTarget(f, None));
        Assert.True(WindowRules.IsZoneTarget(f, None));
    }

    [Fact]
    public void Dialog_and_fixed_size_windows_move_but_are_not_zone_targets()
    {
        var dialog = Normal() with { ClassName = "#32770", Style = WINDOW_STYLE.WS_POPUP | WINDOW_STYLE.WS_CAPTION | WINDOW_STYLE.WS_SYSMENU };
        Assert.Equal(TargetVerdict.Target, WindowRules.CheckMoveTarget(dialog, None));
        Assert.False(WindowRules.IsZoneTarget(dialog, None));
        Assert.Equal(TargetVerdict.Target, WindowRules.CheckSnapCandidate(dialog, None));

        var fixedSize = Normal() with { Style = WINDOW_STYLE.WS_CAPTION | WINDOW_STYLE.WS_SYSMENU };
        Assert.False(WindowRules.IsZoneTarget(fixedSize, None));
    }

    [Fact]
    public void Elevated_window_is_not_moved_but_others_still_snap_to_it()
    {
        var admin = Normal("regedit.exe") with { Controllable = false };
        Assert.Equal(TargetVerdict.NotControllable, WindowRules.CheckMoveTarget(admin, None));
        Assert.Equal(TargetVerdict.Target, WindowRules.CheckSnapCandidate(admin, None));
    }

    [Fact]
    public void Topmost_window_is_a_snap_candidate()
    {
        var f = Normal() with { ExStyle = WINDOW_EX_STYLE.WS_EX_TOPMOST };
        Assert.Equal(TargetVerdict.Target, WindowRules.CheckSnapCandidate(f, None));
    }

    [Theory]
    [InlineData("min")]
    [InlineData("max")]
    [InlineData("cloaked")]
    [InlineData("shell")]
    [InlineData("own")]
    [InlineData("invisible")]
    [InlineData("transparent")]
    [InlineData("tiny")]
    [InlineData("child")]
    public void Windows_that_are_not_snap_candidates(string kind)
    {
        var f = kind switch
        {
            "min" => Normal() with { Minimized = true },
            "max" => Normal() with { Maximized = true },
            "cloaked" => Normal() with { Cloaked = true },
            "shell" => Normal() with { IsShell = true },
            "own" => Normal() with { IsOwnProcess = true },
            "invisible" => Normal() with { Visible = false },
            "transparent" => Normal() with { InvisibleLayered = true },
            "tiny" => Normal() with { Frame = RectI.FromXywh(0, 0, 8, 300) },
            _ => Normal() with { Style = WINDOW_STYLE.WS_CHILD | WINDOW_STYLE.WS_VISIBLE, IsTopLevel = false },
        };
        Assert.NotEqual(TargetVerdict.Target, WindowRules.CheckSnapCandidate(f, None));
    }

    [Fact]
    public void Maximized_window_still_occludes()
    {
        Assert.True(WindowRules.IsOccluder(Normal() with { Maximized = true }));
        Assert.False(WindowRules.IsOccluder(Normal() with { InvisibleLayered = true }));
        Assert.False(WindowRules.IsOccluder(Normal() with { IsOwnProcess = true }));
    }

    [Theory]
    [InlineData("chrome", "chrome.exe", "", true)]
    [InlineData("chrome", "googlechromeportable.exe", "", true)]
    [InlineData("chrome.exe", "chrome.exe", "", true)]
    [InlineData("chrome.exe", "googlechromeportable.exe", "", false)]
    [InlineData("CHROME.EXE", "chrome.exe", "", true)]
    [InlineData("WindowsCalculator", "CalculatorApp.exe", "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", true)]
    [InlineData("notepad", "chrome.exe", "", false)]
    public void Excluded_apps_matching(string pattern, string exe, string aumid, bool match)
    {
        Assert.Equal(match, new ExcludedApps([pattern]).Matches(exe, aumid));
    }

    [Fact]
    public void Excluded_app_is_neither_moved_nor_snapped_to()
    {
        var ex = new ExcludedApps(["notepad"]);
        Assert.Equal(TargetVerdict.ExcludedApp, WindowRules.CheckMoveTarget(Normal(), ex));
        Assert.Equal(TargetVerdict.ExcludedApp, WindowRules.CheckSnapCandidate(Normal(), ex));
    }

    [Fact]
    public void App_key_prefers_store_app_id()
    {
        Assert.Equal("notepad.exe", (Normal() with { ExeName = "Notepad.EXE" }).AppKey);
        Assert.Equal("Microsoft.App!X", (Normal() with { AppUserModelId = "Microsoft.App!X" }).AppKey);
    }

    // --- 끌기 종류 ---

    [Theory]
    [InlineData(2, (int)DragKind.Move, (int)Edges.None)]
    [InlineData(1, (int)DragKind.Move, (int)Edges.None)]
    [InlineData(10, (int)DragKind.Resize, (int)Edges.Left)]
    [InlineData(17, (int)DragKind.Resize, (int)(Edges.Bottom | Edges.Right))]
    [InlineData(0, (int)DragKind.Unknown, (int)Edges.None)]
    public void Hit_test_mapping(int hit, int kind, int edges)
    {
        Assert.Equal(((DragKind)kind, (Edges)edges), DragInference.FromHitTest(hit));
    }

    [Fact]
    public void Geometry_guess()
    {
        var frame = new RectI(100, 100, 900, 700);
        Assert.Equal((DragKind.Move, Edges.None), DragInference.FromGeometry(frame, 500, 115, 1.0, true));
        Assert.Equal((DragKind.Resize, Edges.Right), DragInference.FromGeometry(frame, 903, 400, 1.0, true));   // 보이지 않는 테두리
        Assert.Equal((DragKind.Resize, Edges.Left | Edges.Top), DragInference.FromGeometry(frame, 98, 98, 1.0, true));
        Assert.Equal((DragKind.Move, Edges.None), DragInference.FromGeometry(frame, 903, 400, 1.0, false)); // 크기 고정 창
    }

    [Fact]
    public void Refine_by_observed_change()
    {
        var start = new RectI(100, 100, 900, 700);
        var unknown = (DragKind.Unknown, Edges.None);
        Assert.Equal((DragKind.Move, Edges.None), DragInference.Refine(unknown, start, start.Offset(30, 5), false));
        Assert.Equal((DragKind.Resize, Edges.Right), DragInference.Refine(unknown, start, new RectI(100, 100, 950, 700), false));
        // 최대화 창을 끌어 내리면 크기가 바뀌어도 이동이다.
        Assert.Equal((DragKind.Move, Edges.None), DragInference.Refine(unknown, start, new RectI(300, 50, 900, 450), true));
        // 배율 다른 모니터로 옮겨 앱이 크기를 바꾸면(양쪽 변이 함께 바뀜) 이동으로 둔다.
        Assert.Equal((DragKind.Move, Edges.None), DragInference.Refine(unknown, start, new RectI(-2000, 100, -800, 1000), false));
        // 적중 판정이 크기 조절이라고 했으면 그 변을 믿는다.
        Assert.Equal((DragKind.Resize, Edges.Top), DragInference.Refine((DragKind.Resize, Edges.Top), start, new RectI(100, 80, 900, 700), false));
    }

    [Fact]
    public void Projection_when_window_contents_are_not_shown_while_dragging()
    {
        var start = new RectI(100, 100, 900, 700);
        Assert.Equal(start.Offset(-20, 30), DragInference.Project(start, DragKind.Move, Edges.None, -20, 30));
        Assert.Equal(new RectI(100, 100, 880, 730), DragInference.Project(start, DragKind.Resize, Edges.Right | Edges.Bottom, -20, 30));
    }
}

/// <summary>화면 끝 판정 — Windows 스냅이 동작하는 바깥 끝에서만 미리보기를 숨긴다(MAG-01).</summary>
public class SnapEdgeTests
{
    private static Tessella.Core.Displays.MonitorInfo M(int l, int t, int r, int b, bool primary = false) =>
        new(l, new RectI(l, t, r, b), new RectI(l, t, r, b - 40), 96, primary, "", "", "");

    [Fact]
    public void Outer_edges_are_snap_edges_shared_edges_are_not()
    {
        // 왼쪽 모니터(-2560~0)와 주 모니터(0~3440)가 나란히.
        var mons = new[] { M(0, 0, 3440, 1440, true), M(-2560, -97, 0, 1503) };
        Assert.True(Tessella.Core.Windowing.SystemSnap.IsAtSnapEdge(3439, 500, mons));   // 주 모니터 오른쪽 끝
        Assert.True(Tessella.Core.Windowing.SystemSnap.IsAtSnapEdge(1000, 0, mons));     // 주 모니터 위쪽 끝
        Assert.True(Tessella.Core.Windowing.SystemSnap.IsAtSnapEdge(-2560, 500, mons));  // 왼쪽 모니터 왼쪽 끝
        Assert.False(Tessella.Core.Windowing.SystemSnap.IsAtSnapEdge(0, 500, mons));     // 맞닿은 경계(오른쪽 모니터 쪽)
        Assert.False(Tessella.Core.Windowing.SystemSnap.IsAtSnapEdge(-1, 500, mons));    // 맞닿은 경계(왼쪽 모니터 쪽)
        Assert.False(Tessella.Core.Windowing.SystemSnap.IsAtSnapEdge(1700, 700, mons));  // 가운데
        Assert.False(Tessella.Core.Windowing.SystemSnap.IsAtSnapEdge(1700, 1439, mons)); // 아래쪽 끝은 스냅 자리가 아니다
    }

    [Fact]
    public void Top_edge_with_monitor_above_is_not_a_snap_edge()
    {
        var mons = new[] { M(0, 0, 1920, 1080, true), M(0, -1080, 1920, 0) };
        Assert.False(Tessella.Core.Windowing.SystemSnap.IsAtSnapEdge(900, 0, mons));
        Assert.True(Tessella.Core.Windowing.SystemSnap.IsAtSnapEdge(900, -1080, mons));
    }
}
