// SPDX-License-Identifier: GPL-3.0-or-later

using Tessella.Core.Windowing;

namespace Tessella.App.Targeting;

/// <summary>
/// 제외 앱 목록(CFG-01). 앱 이름은 부분 일치로 찾고, <c>.exe</c> 까지 쓰면 정확히 일치하는 것만 찾는다.
/// 스토어 앱은 앱 ID(AppUserModelID)로도 적을 수 있다. 대소문자는 가리지 않는다.
/// </summary>
internal sealed class ExcludedApps
{
    private readonly string[] _patterns;

    public ExcludedApps(IReadOnlyList<string> patterns) => _patterns = [.. patterns];

    public int Count => _patterns.Length;

    public bool Matches(string exeName, string appUserModelId)
    {
        foreach (string p in _patterns)
        {
            if (p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                if (exeName.Equals(p, StringComparison.OrdinalIgnoreCase)) return true;
                continue;
            }
            if (exeName.Length > 0 && exeName.Contains(p, StringComparison.OrdinalIgnoreCase)) return true;
            if (appUserModelId.Length > 0 && appUserModelId.Contains(p, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    public bool Matches(WindowFacts f) => Matches(f.ExeName, f.AppUserModelId);
}

/// <summary>창이 왜 대상이 아닌가(로그용).</summary>
internal enum TargetVerdict
{
    Target,
    NotTopLevel,
    ChildWindow,
    ToolWindow,
    Invisible,
    Cloaked,
    Minimized,
    Maximized,
    Shell,
    OwnWindow,
    ExcludedApp,
    NotControllable,
    TooSmall,
}

/// <summary>
/// 대상 창 고르기(CFG-02)와 붙을 후보 고르기(MAG-01 「붙는 대상이 되는 창」). 순수 함수 — 단위 테스트 대상.
/// </summary>
internal static class WindowRules
{
    /// <summary>이보다 작은 창은 붙을 후보로 보지 않는다(보이지 않는 작은 도우미 창).</summary>
    public const int MinCandidateSize = 16;

    /// <summary>
    /// 끄는 창을 옮길(흡착) 대상인가. Windows 끌기 신호가 온 창이면 창 스타일로 「팝업」 여부를 따지지 않는다 —
    /// 제목 표시줄을 직접 그리는 앱(Chrome·VS Code)도 대상이다(CFG-02 [T]).
    /// 최대화 여부는 여기서 보지 않는다(끌어 내리는 최대화 창은 놓는 순간 다시 본다 — MAG-01 [T]).
    /// </summary>
    public static TargetVerdict CheckMoveTarget(WindowFacts f, ExcludedApps excluded)
    {
        if (f.IsOwnProcess) return TargetVerdict.OwnWindow;
        if (f.IsChild) return TargetVerdict.ChildWindow;
        if (!f.IsTopLevel) return TargetVerdict.NotTopLevel;
        if (f.IsShell) return TargetVerdict.Shell;
        // 도구 창(떠 있는 팔레트, KoEnVue 표시기처럼 끌어 옮기는 작은 상태 창)은 옮기지 않는다.
        if (f.IsToolWindow) return TargetVerdict.ToolWindow;
        if (!f.Visible) return TargetVerdict.Invisible;
        if (f.Cloaked) return TargetVerdict.Cloaked;
        if (f.Minimized) return TargetVerdict.Minimized;
        if (excluded.Matches(f)) return TargetVerdict.ExcludedApp;
        if (!f.Controllable) return TargetVerdict.NotControllable;
        return TargetVerdict.Target;
    }

    /// <summary>구역(ZONE-01)과 앱별 구역 기억(MEM-01)의 대상인가 — 옮길 대상 중 크기를 바꿀 수 있고 대화 상자가 아닌 창.</summary>
    public static bool IsZoneTarget(WindowFacts f, ExcludedApps excluded) =>
        CheckMoveTarget(f, excluded) == TargetVerdict.Target && f.IsResizable && !f.IsDialog;

    /// <summary>
    /// 다른 창이 붙을 수 있는 창인가(MAG-01). 옮기는 대상보다 넓다 — 관리자 권한 창, 대화 상자·크기 고정 창, 항상 위 창도 된다.
    /// 제외 앱, 최소화·최대화, 다른 가상 데스크톱, 셸, Tessella 자신, 보이지 않는 창은 안 된다.
    /// </summary>
    public static TargetVerdict CheckSnapCandidate(WindowFacts f, ExcludedApps excluded)
    {
        if (f.IsOwnProcess) return TargetVerdict.OwnWindow;
        if (f.IsChild || !f.IsTopLevel) return TargetVerdict.ChildWindow;
        if (f.IsShell) return TargetVerdict.Shell;
        if (!f.Visible || f.InvisibleLayered) return TargetVerdict.Invisible;
        if (f.Cloaked) return TargetVerdict.Cloaked;
        if (f.Minimized) return TargetVerdict.Minimized;
        if (f.Maximized) return TargetVerdict.Maximized;
        // 제목 표시줄 없는 도구 창(떠 있는 상태 표시기·알림 조각)에는 붙지 않는다. 제목이 있는 도구 팔레트에는 붙는다.
        if (f.IsToolWindow && !f.HasCaption) return TargetVerdict.ToolWindow;
        if (f.Frame.Width < MinCandidateSize || f.Frame.Height < MinCandidateSize) return TargetVerdict.TooSmall;
        if (excluded.Matches(f)) return TargetVerdict.ExcludedApp;
        return TargetVerdict.Target;
    }

    /// <summary>
    /// 다른 창을 가리는 창인가(보이는 부분 계산용). 화면에 보이는 최상위 창은 붙을 후보가 아니어도 가린다
    /// (단, 클릭이 통과하는 투명 덮개와 Tessella 자신의 창은 가리지 않는 것으로 본다).
    /// </summary>
    public static bool IsOccluder(WindowFacts f) =>
        !f.IsOwnProcess && f.IsTopLevel && !f.IsChild && f.Visible && !f.Cloaked && !f.Minimized && !f.InvisibleLayered
        && !f.Frame.IsEmpty;
}
