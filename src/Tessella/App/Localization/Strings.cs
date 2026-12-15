// SPDX-License-Identifier: GPL-3.0-or-later

namespace Tessella.App.Localization;

/// <summary>
/// 화면 문구 표 — 한국어·영어 문구를 모두 이 파일에 모은다(docs/portable-design.md 11절). 로그와 설정 키는 영어다.
/// 언어는 설정 <c>language</c>(auto·ko·en, CFG-05)로 고르고, auto 면 Windows 화면 언어가 한국어일 때 한국어다.
/// </summary>
internal static class Strings
{
    private static volatile bool _korean = DetectKorean();

    [ThreadStatic] private static bool _forceEnglish;

    /// <summary>이 스레드에서 잠깐 영어 문구로 만든다 — 같은 오류를 로그(영어)에도 남길 때.</summary>
    public static T InEnglish<T>(Func<T> make)
    {
        bool old = _forceEnglish;
        _forceEnglish = true;
        try { return make(); }
        finally { _forceEnglish = old; }
    }

    public static bool IsKorean => _korean;

    /// <summary>설정 값으로 언어를 정한다. 알 수 없는 값은 auto 로 본다.</summary>
    public static void Apply(string language)
    {
        _korean = language switch
        {
            "ko" => true,
            "en" => false,
            _ => DetectKorean(),
        };
    }

    private static bool DetectKorean()
    {
        ushort lang = Windows.Win32.PInvoke.GetUserDefaultUILanguage();
        return (lang & 0x3FF) == 0x12; // LANG_KOREAN
    }

    private static string T(string ko, string en) => _korean && !_forceEnglish ? ko : en;

    // --- 트레이 메뉴 (CFG-05) ---
    public static string MenuVersion(string version) => $"Tessella v{version} — GitHub";
    public static string MenuUpdate(string current, string latest) => T($"Tessella v{current} → v{latest} — 다운로드", $"Tessella v{current} → v{latest} — Download");
    public static string MenuPause => T("일시 정지", "Pause");
    public static string MenuOpenConfig => T("설정 파일 열기", "Open settings file");
    public static string MenuDisableSnap => T("Windows 기본 스냅 끄기", "Turn off Windows Snap");
    public static string MenuAutostart => T("시작 시 자동 실행", "Start at sign-in");
    public static string MenuRunAsAdmin => T("관리자 권한으로 실행", "Run as administrator");
    public static string MenuResetConfig => T("기본값 복원", "Restore default settings");
    public static string MenuCleanup => T("흔적 제거", "Remove traces from this PC");
    public static string MenuExit => T("종료", "Exit");

    // --- 트레이 툴팁 ---
    public static string TipRunning => "Tessella";
    public static string TipPaused => T("Tessella — 일시 정지됨", "Tessella — paused");
    public static string TipReadOnly => T("읽기 전용 폴더 — 설정·기억을 저장하지 않음", "Read-only folder — nothing is saved");
    public static string TipAdminWindow => T("관리자 권한 창은 옮길 수 없음 — 「관리자 권한으로 실행」을 켜세요", "Can't move administrator windows — turn on \"Run as administrator\"");
    public static string TipConfigError => T("설정 파일 오류 — 이전 설정으로 동작 중", "Settings file error — using previous settings");
    public static string TipTaskUacDeclined => T("관리자 권한 확인이 취소되어 자동 실행 작업을 바꾸지 못함", "Administrator approval was declined — the sign-in task was not changed");
    public static string TipUacDeclined => T("관리자 권한 실행이 취소됨 — 일반 권한으로 동작 중", "Elevation was declined — running without administrator rights");
    public static string TipNotice(string notice) => $"Tessella\n{notice}";

    // --- 메시지 상자 ---
    public static string Caption => "Tessella";
    public static string AlreadyRunning => T("Tessella 가 이미 실행 중입니다. 작업 표시줄 오른쪽 아이콘 영역에서 찾을 수 있습니다.",
        "Tessella is already running. Look for its icon in the notification area.");
    public static string ReadOnlyFolder(string folder) => T(
        $"이 폴더에 쓸 수 없어서 읽기 전용으로 실행합니다.\n\n- 설정 파일을 만들거나 바꾸지 않습니다(있으면 읽기만 하고, 없으면 기본 설정으로 동작).\n- 앱별 구역 기억은 실행하는 동안에만 남습니다.\n- 시스템 옵션(스냅 끄기·자동 실행·관리자 권한)은 켤 수 없습니다.\n\n폴더: {folder}",
        $"This folder is not writable, so Tessella runs in read-only mode.\n\n- The settings file is not created or changed (an existing one is read; otherwise defaults are used).\n- Remembered zones last only while Tessella runs.\n- System options (Windows Snap, start at sign-in, administrator) can't be turned on.\n\nFolder: {folder}");
    public static string ConfigErrorKeepPrevious(string details, string path) => T(
        $"설정 파일에 문제가 있어 이전 설정으로 계속 동작합니다. 파일은 그대로 두었습니다.\n\n{details}\n\n파일: {path}",
        $"The settings file has a problem, so Tessella keeps using the previous settings. The file was not changed.\n\n{details}\n\nFile: {path}");
    public static string ConfigErrorUseDefaults(string details, string path) => T(
        $"설정 파일에 문제가 있어 기본 설정으로 동작합니다. 파일은 그대로 두었습니다.\n\n{details}\n\n파일: {path}",
        $"The settings file has a problem, so Tessella uses the default settings. The file was not changed.\n\n{details}\n\nFile: {path}");
    public static string ResetConfirm => T(
        "설정 파일을 기본값으로 되돌릴까요?\n지금 파일은 Tessella_config.bak.json 으로 보관합니다.\n시스템 옵션(스냅 끄기·자동 실행·관리자 권한)은 바뀌지 않습니다.",
        "Restore the settings file to defaults?\nThe current file is kept as Tessella_config.bak.json.\nSystem options (Windows Snap, start at sign-in, administrator) are not changed.");
    public static string ResetFailed(string error) => T($"기본값으로 되돌리지 못했습니다.\n\n{error}", $"Couldn't restore the defaults.\n\n{error}");
    public static string OpenConfigFailed(string error) => T($"설정 파일을 열지 못했습니다.\n\n{error}", $"Couldn't open the settings file.\n\n{error}");
    public static string CleanupConfirm => T(
        "이 PC 에서 Tessella 가 바꾼 것을 모두 원래대로 돌릴까요?\n\n- 시작 시 자동 실행 작업을 지웁니다.\n- Windows 스냅 설정을 원래 값으로 돌립니다.\n- 이 PC 의 두 옵션 켜짐 기록을 지웁니다.\n\n관리자 권한으로 실행은 그대로 둡니다. 다른 PC 의 기록은 건드리지 않습니다.",
        "Undo everything Tessella changed on this PC?\n\n- Delete the start-at-sign-in task.\n- Restore the Windows Snap setting.\n- Forget that these two options were on for this PC.\n\n\"Run as administrator\" is kept. Other PCs are not affected.");
    public static string CleanupDone(string details) => T($"흔적 제거를 마쳤습니다.\n\n{details}", $"Done.\n\n{details}");
    public static string RestartToApplyAdmin => T(
        "관리자 권한으로 실행 설정을 바꿨습니다. Tessella 를 종료합니다 — 다시 실행해 주세요.",
        "The \"Run as administrator\" setting was changed. Tessella will exit now — please start it again.");
    public static string WrongAccount => T(
        "관리자 권한으로 다시 실행했지만 다른 계정으로 실행되어 취소했습니다. 일반 권한으로 계속합니다.\n(로그인한 계정의 관리자 권한으로만 실행할 수 있습니다.)",
        "Tessella was elevated as a different account, so that instance was stopped. Continuing without administrator rights.\n(Only the signed-in account can be used.)");
    public static string SnapRestoredByUser => T(
        "Windows 설정에서 창 맞춤(스냅)을 다시 켜서 「Windows 기본 스냅 끄기」를 껐습니다.",
        "Snap windows was turned back on in Windows Settings, so \"Turn off Windows Snap\" was turned off.");

    // --- 시스템 옵션 결과 (CFG-07·08·10·11) ---
    public static string AutostartFailed(string error) => T($"자동 실행 작업을 바꾸지 못했습니다.\n\n{error}", $"Couldn't change the sign-in task.\n\n{error}");
    public static string CleanupTaskRemoved => T("- 자동 실행 작업을 지웠습니다.", "- Deleted the sign-in task.");
    public static string CleanupTaskNone => T("- 자동 실행 작업이 없었습니다.", "- There was no sign-in task.");
    public static string CleanupTaskFailed(string error) => T($"- 자동 실행 작업을 지우지 못했습니다: {error}", $"- Couldn't delete the sign-in task: {error}");
    public static string CleanupSnapRestored => T("- Windows 스냅 설정을 원래대로 돌렸습니다.", "- Restored the Windows Snap setting.");
    public static string CleanupSnapNone => T("- 바꾼 Windows 스냅 설정이 없었습니다.", "- The Windows Snap setting was not changed.");
    public static string CleanupRecordsCleared => T("- 이 PC 의 켜짐 기록을 지웠습니다.", "- Cleared this PC's option records.");

    // --- 설정 파일 오류 설명 ---
    public static string ErrJson(long line, long column, string message) => T($"JSON 문법 오류 ({line}행 {column}열): {message}", $"JSON syntax error (line {line}, column {column}): {message}");
    public static string ErrRange(string key, string min, string max) => T($"{key}: {min}~{max} 사이 숫자여야 합니다", $"{key}: must be a number from {min} to {max}");
    public static string ErrColor(string key) => T($"{key}: 색은 \"#RRGGBB\" 또는 \"#AARRGGBB\" 형식이어야 합니다", $"{key}: colors must look like \"#RRGGBB\" or \"#AARRGGBB\"");
    public static string ErrChoice(string key, string choices) => T($"{key}: 다음 중 하나여야 합니다 — {choices}", $"{key}: must be one of {choices}");
    public static string ErrLayoutName(int index) => T($"layouts[{index}]: name 이 비었거나 다른 레이아웃과 겹칩니다", $"layouts[{index}]: name is empty or used twice");
    public static string ErrLayoutShape(string name) => T($"레이아웃 \"{name}\": columns·rows 와 zones 중 한 가지만 써야 합니다", $"layout \"{name}\": use either columns/rows or zones, not both (and not neither)");
    public static string ErrLayoutWeights(string name) => T($"레이아웃 \"{name}\": columns·rows 의 숫자는 0보다 커야 하고 각각 20개 이하여야 합니다", $"layout \"{name}\": columns/rows values must be above 0 (20 at most)");
    public static string ErrZoneRect(string name, int zone) => T($"레이아웃 \"{name}\": zones[{zone}] 는 0~1 사이의 [왼쪽, 위, 오른쪽, 아래] 네 숫자여야 합니다(왼쪽<오른쪽, 위<아래)", $"layout \"{name}\": zones[{zone}] must be four numbers from 0 to 1: [left, top, right, bottom] (left<right, top<bottom)");
    public static string ErrZoneOverlap(string name, int a, int b) => T($"레이아웃 \"{name}\": 구역 {a} 와 {b} 가 겹칩니다(한 레이아웃 안의 구역은 겹치면 안 됩니다)", $"layout \"{name}\": zones {a} and {b} overlap (zones in one layout must not overlap)");
    public static string ErrZoneCount(string name) => T($"레이아웃 \"{name}\": 구역은 1개 이상 64개 이하여야 합니다", $"layout \"{name}\": a layout needs 1 to 64 zones");
    public static string ErrMonitorEmpty(int index) => T($"monitors[{index}]: monitor 값이 비었습니다", $"monitors[{index}]: monitor is empty");
    public static string ErrMonitorLayout(int index, string layout) => T($"monitors[{index}]: 레이아웃 \"{layout}\" 이 layouts 에 없습니다", $"monitors[{index}]: layout \"{layout}\" is not in layouts");
    public static string ErrExcludedEmpty(int index) => T($"excludedApps[{index}]: 빈 이름입니다", $"excludedApps[{index}]: empty name");
    public static string ErrRoot => T("설정 파일 맨 바깥은 { } 객체여야 합니다", "The settings file must be a JSON object { }");
}
