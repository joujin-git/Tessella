// SPDX-License-Identifier: GPL-3.0-or-later

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Tessella.Core.Logging;
using Tessella.Core.Processes;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security;
using Windows.Win32.System.Threading;

namespace Tessella.App.Tray;

/// <summary>
/// 메모장(「설정 파일 열기」)과 브라우저(GitHub·새 버전 줄)를 연다.
/// 관리자 권한 Tessella 가 띄운 자식은 관리자 권한을 물려받는다 — 그래서 관리자 권한일 때는 바탕화면 셸(탐색기)의 토큰으로
/// 일반 권한 프로세스를 만든다(CFG-11 12-15 결정, docs/portable-design.md 4절). 실패하면 탐색기 창에서 설정 파일을 보여 준다(KoEnVue 방식).
/// </summary>
internal static unsafe class Launcher
{
    public static string? OpenInNotepad(string path)
    {
        string? notepad = FindNotepad();
        if (notepad is null)
        {
            // 메모장은 Windows 11 에서 지울 수 있는 선택 기능이다(Windows Sandbox 에는 없다 — 2026-12-15). 탐색기 창에서 파일을 보여 준다.
            Log.Warn("notepad.exe not found — showing the settings file in Explorer instead");
            return ProcessInfo.IsSelfElevated && !ShellIsElevated() && TryStartAsShellUser(Explorer, $"\"{Explorer}\" /select,\"{path}\"")
                ? null
                : StartPlain(Explorer, $"/select,\"{path}\"");
        }
        if (ProcessInfo.IsSelfElevated && !ShellIsElevated())
        {
            if (TryStartAsShellUser(notepad, $"\"{notepad}\" \"{path}\"")) return null;
            Log.Warn("could not open notepad without elevation — showing the file in Explorer instead");
            return TryStartAsShellUser(Explorer, $"\"{Explorer}\" /select,\"{path}\"") ? null : StartPlain(Explorer, $"/select,\"{path}\"");
        }
        return StartPlain(notepad, $"\"{path}\"");
    }

    public static void OpenUrl(string url)
    {
        if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return;
        if (ProcessInfo.IsSelfElevated && !ShellIsElevated())
        {
            // 탐색기에 주소를 넘기면 기본 브라우저가 일반 권한으로 열린다.
            if (TryStartAsShellUser(Explorer, $"\"{Explorer}\" \"{url}\"")) return;
            Log.Warn("could not open the browser without elevation; skipped");
            return;
        }
        try
        {
            using var p = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Win32Exception ex)
        {
            Log.Warn($"open url failed: Win32 error {ex.NativeErrorCode}");
        }
    }

    /// <summary>
    /// 바탕화면 셸(탐색기)도 관리자 권한인가 — UAC 가 꺼진 관리자 계정이나 Windows Sandbox 처럼 모든 프로그램이 관리자 권한인 환경.
    /// 그때는 낮출 일반 권한이 따로 없으므로 그대로 연다(탐색기 창으로 보여 주는 예비 방법은 탐색기 보기 기록을 남긴다 — 2026-12-15 흔적 검사).
    /// </summary>
    private static bool ShellIsElevated()
    {
        HWND shell = PInvoke.GetShellWindow();
        if (shell.IsNull) return false;
        uint pid = 0;
        PInvoke.GetWindowThreadProcessId(shell, &pid);
        ProcessFacts f = ProcessInfo.Get(pid);
        return f.IntegrityKnown && f.IntegrityLevel >= ProcessInfo.IntegrityHigh;
    }

    /// <summary>메모장 위치 — Windows 폴더, System32 순서. 없으면 null.</summary>
    private static string? FindNotepad()
    {
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        foreach (string p in new[] { Path.Combine(windows, "notepad.exe"), Path.Combine(windows, "System32", "notepad.exe") })
            if (File.Exists(p)) return p;
        return null;
    }

    private static string Explorer => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");

    private static string? StartPlain(string exe, string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false });
            return null;
        }
        catch (Win32Exception ex)
        {
            Log.Warn($"start {Path.GetFileName(exe)} failed: Win32 error {ex.NativeErrorCode}");
            return ex.Message;
        }
    }

    /// <summary>
    /// 바탕화면 셸(GetShellWindow 의 프로세스 — 보통 일반 권한 탐색기)의 토큰을 복제해 그 권한으로 프로세스를 만든다.
    /// 관리자 권한 프로세스에서만 쓴다(CreateProcessWithTokenW 는 SeImpersonatePrivilege 가 필요하고 관리자에게 있다).
    /// </summary>
    private static bool TryStartAsShellUser(string exe, string commandLine)
    {
        HWND shell = PInvoke.GetShellWindow();
        if (shell.IsNull) return false;
        uint pid = 0;
        PInvoke.GetWindowThreadProcessId(shell, &pid);
        if (pid == 0) return false;
        HANDLE process = PInvoke.OpenProcess(PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_INFORMATION, false, pid);
        if (process.IsNull) return false;
        HANDLE token = default, dup = default;
        try
        {
            if (!PInvoke.OpenProcessToken(process, TOKEN_ACCESS_MASK.TOKEN_DUPLICATE, &token)) return false;
            var access = TOKEN_ACCESS_MASK.TOKEN_QUERY | TOKEN_ACCESS_MASK.TOKEN_ASSIGN_PRIMARY | TOKEN_ACCESS_MASK.TOKEN_DUPLICATE
                | TOKEN_ACCESS_MASK.TOKEN_ADJUST_DEFAULT | TOKEN_ACCESS_MASK.TOKEN_ADJUST_SESSIONID;
            if (!PInvoke.DuplicateTokenEx(token, access, null, SECURITY_IMPERSONATION_LEVEL.SecurityImpersonation, TOKEN_TYPE.TokenPrimary, &dup))
                return false;
            var si = new STARTUPINFOW { cb = (uint)sizeof(STARTUPINFOW) };
            var pi = new PROCESS_INFORMATION();
            char[] cmd = (commandLine + "\0").ToCharArray();
            bool ok;
            fixed (char* exePtr = exe)
            fixed (char* cmdPtr = cmd)
            {
                ok = PInvoke.CreateProcessWithToken(dup, 0, exePtr, cmdPtr, 0, null, null, &si, &pi);
            }
            if (!ok)
            {
                Log.Warn($"CreateProcessWithTokenW failed: {Marshal.GetLastPInvokeError()}");
                return false;
            }
            PInvoke.CloseHandle(pi.hThread);
            PInvoke.CloseHandle(pi.hProcess);
            Log.Info($"started {Path.GetFileName(exe)} as the desktop user (not elevated)");
            return true;
        }
        finally
        {
            if (!dup.IsNull) PInvoke.CloseHandle(dup);
            if (!token.IsNull) PInvoke.CloseHandle(token);
            PInvoke.CloseHandle(process);
        }
    }
}
