// SPDX-License-Identifier: GPL-3.0-or-later

using Tessella.Core.Geometry;
using Tessella.Core.Processes;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Tessella.Core.Windowing;

/// <summary>
/// 창 하나에 대해 대상 창 고르기(CFG-01·02)와 붙을 후보 고르기(MAG-01)에 필요한 사실을 모은 것.
/// 판단은 App 쪽 순수 함수(WindowRules)가 한다 — 여기서는 Windows 에서 값을 읽어 오기만 한다(단위 테스트에서 직접 만든다).
/// </summary>
internal sealed record WindowFacts
{
    public HWND Handle { get; init; }
    public string ClassName { get; init; } = "";
    public WINDOW_STYLE Style { get; init; }
    public WINDOW_EX_STYLE ExStyle { get; init; }
    public bool IsTopLevel { get; init; }
    public bool HasOwner { get; init; }
    public bool Visible { get; init; }
    public bool Cloaked { get; init; }
    public bool Minimized { get; init; }
    public bool Maximized { get; init; }
    public bool InvisibleLayered { get; init; }
    public RectI Frame { get; init; }
    public uint ProcessId { get; init; }

    /// <summary>창을 가진 앱의 exe 이름(예: <c>notepad.exe</c>). 스토어 앱은 실제 앱 프로세스의 exe.</summary>
    public string ExeName { get; init; } = "";

    /// <summary>스토어 앱(패키지 앱)의 앱 ID(AppUserModelID). 일반 exe 면 빈 값.</summary>
    public string AppUserModelId { get; init; } = "";

    public bool IsOwnProcess { get; init; }

    /// <summary>바탕화면·작업 표시줄·시작 메뉴 같은 셸 창.</summary>
    public bool IsShell { get; init; }

    /// <summary>Tessella 가 이 창을 옮기고 그 위의 입력을 받을 수 있는가(UIPI — 관리자 권한 창이면 false).</summary>
    public bool Controllable { get; init; } = true;

    public bool IsToolWindow => (ExStyle & WINDOW_EX_STYLE.WS_EX_TOOLWINDOW) != 0;
    public bool IsChild => (Style & WINDOW_STYLE.WS_CHILD) != 0;
    public bool HasCaption => (Style & WINDOW_STYLE.WS_CAPTION) == WINDOW_STYLE.WS_CAPTION;
    public bool IsResizable => (Style & WINDOW_STYLE.WS_THICKFRAME) != 0;
    public bool IsTopmost => (ExStyle & WINDOW_EX_STYLE.WS_EX_TOPMOST) != 0;

    /// <summary>대화 상자(표준 대화 상자 클래스 또는 대화 상자 테두리).</summary>
    public bool IsDialog => ClassName == "#32770" || (ExStyle & WINDOW_EX_STYLE.WS_EX_DLGMODALFRAME) != 0;

    /// <summary>앱 구분 열쇠 — 스토어 앱은 앱 ID, 그 밖은 exe 이름(소문자). MEM-01·CFG-01 이 같은 기준을 쓴다.</summary>
    public string AppKey => AppUserModelId.Length > 0 ? AppUserModelId : ExeName.ToLowerInvariant();

    /// <summary>로그용 한 줄(창 제목은 적지 않는다 — docs/portable-design.md 1절).</summary>
    public string Describe() => $"{Win32Window.FormatHandle(Handle)} {ExeName} class={ClassName} {Frame}";
}

/// <summary>Windows 에서 <see cref="WindowFacts"/> 를 읽어 온다.</summary>
internal static unsafe class WindowFactsReader
{
    private static readonly HashSet<string> ShellClasses = new(StringComparer.Ordinal)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "NotifyIconOverflowWindow",
        "TopLevelWindowForOverflowXamlIsland", "XamlExplorerHostIslandWindow", "Shell_InputSwitchTopLevelWindow",
        "ForegroundStaging", "MultitaskingViewFrame", "TaskListThumbnailWnd", "Windows.UI.Core.CoreWindow",
        "Xaml_WindowedPopupClass", "DV2ControlHost", "SysShadow", "Shell_Dialog", "tooltips_class32",
    };

    private static readonly HashSet<string> ShellProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "ShellExperienceHost.exe", "StartMenuExperienceHost.exe", "SearchHost.exe", "SearchApp.exe",
        "TextInputHost.exe", "LockApp.exe", "ShellHost.exe",
    };

    private static readonly uint SelfPid = PInvoke.GetCurrentProcessId();

    public static WindowFacts Read(HWND hwnd)
    {
        string cls = Win32Window.GetClassName(hwnd);
        WINDOW_STYLE style = Win32Window.GetStyle(hwnd);
        WINDOW_EX_STYLE ex = Win32Window.GetExStyle(hwnd);
        uint pid = Win32Window.GetProcessId(hwnd);
        ProcessFacts proc = ProcessInfo.Get(pid);
        string exe = proc.ExeName;
        string aumid = AppModel.GetAppUserModelId(pid);

        // 스토어 앱은 ApplicationFrameHost.exe 의 틀 창 안에 실제 앱 창(CoreWindow)이 들어 있다 — 앱은 안쪽 프로세스로 구분한다(MEM-01·CFG-01).
        if (cls == "ApplicationFrameWindow")
        {
            HWND core = PInvoke.FindWindowEx(hwnd, HWND.Null, "Windows.UI.Core.CoreWindow", null);
            if (!core.IsNull)
            {
                uint corePid = Win32Window.GetProcessId(core);
                if (corePid != 0 && corePid != pid)
                {
                    ProcessFacts coreProc = ProcessInfo.Get(corePid);
                    if (coreProc.ExeName.Length > 0) exe = coreProc.ExeName;
                    string coreAumid = AppModel.GetAppUserModelId(corePid);
                    if (coreAumid.Length > 0) aumid = coreAumid;
                }
            }
        }

        bool isShell = ShellClasses.Contains(cls) || ShellProcesses.Contains(proc.ExeName)
            || hwnd == PInvoke.GetShellWindow() || hwnd == PInvoke.GetDesktopWindow();

        return new WindowFacts
        {
            Handle = hwnd,
            ClassName = cls,
            Style = style,
            ExStyle = ex,
            IsTopLevel = PInvoke.GetAncestor(hwnd, GET_ANCESTOR_FLAGS.GA_ROOT) == hwnd,
            HasOwner = !Win32Window.GetOwner(hwnd).IsNull,
            Visible = PInvoke.IsWindowVisible(hwnd),
            Cloaked = Win32Window.IsCloaked(hwnd),
            Minimized = PInvoke.IsIconic(hwnd),
            Maximized = PInvoke.IsZoomed(hwnd),
            InvisibleLayered = Win32Window.IsInvisibleLayered(hwnd, ex),
            Frame = Win32Window.GetFrameBounds(hwnd),
            ProcessId = pid,
            ExeName = exe,
            AppUserModelId = aumid,
            IsOwnProcess = pid == SelfPid,
            IsShell = isShell,
            Controllable = ProcessInfo.CanControl(proc),
        };
    }
}

/// <summary>스토어 앱(패키지 앱)의 앱 ID 조회.</summary>
internal static unsafe class AppModel
{
    public static string GetAppUserModelId(uint pid)
    {
        if (pid == 0) return "";
        var process = PInvoke.OpenProcess(Windows.Win32.System.Threading.PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (process.IsNull) return "";
        try
        {
            uint length = 256;
            char* buf = stackalloc char[256];
            WIN32_ERROR err = PInvoke.GetApplicationUserModelId(process, &length, buf);
            if (err != WIN32_ERROR.ERROR_SUCCESS || length == 0) return "";
            return new string(buf, 0, (int)length - 1);
        }
        finally
        {
            PInvoke.CloseHandle(process);
        }
    }
}
