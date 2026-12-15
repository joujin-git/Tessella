// SPDX-License-Identifier: GPL-3.0-or-later

using System.ComponentModel;
using System.Diagnostics;
using System.Security;
using System.Text;
using Tessella.Core.Logging;
using Tessella.Core.Processes;

namespace Tessella.App.SystemOptions;

/// <summary>등록된 자동 실행 작업의 상태.</summary>
internal sealed record TaskInfo(string Command, bool Enabled, string RunLevel);

/// <summary>
/// 시작 시 자동 실행(CFG-08) — 작업 스케줄러 로그온 작업. KoEnVue 와 같은 방식(schtasks.exe + 작업 XML)이다.
/// <list type="bullet">
/// <item>Tessella 가 exe 폴더 밖에 만드는 유일한 것이다(포터블 규칙 2 예외). 끌 때와 흔적 제거 때만 지운다(규칙 4 예외).</item>
/// <item>작업 XML 은 exe 옆 <c>Tessella_task.xml.tmp</c> 에 잠깐 쓰고 바로 지운다(%TEMP% 에 쓰지 않는다 — 규칙 2).</item>
/// <item>트리거는 이 사용자의 로그온만(LogonTrigger.UserId 를 비우면 모든 사용자 로그온이 되어 관리자 권한이 필요하다 — KoEnVue 교훈).</item>
/// <item>관리자 권한으로 실행(CFG-11)이 켜져 있으면 「가장 높은 권한」으로 등록한다. 등록·삭제에 관리자 권한이 필요하면 UAC 를 한 번 띄운다.</item>
/// </list>
/// </summary>
internal static class AutostartTask
{
    private const int QueryTimeoutMs = 4000;
    private const int CommandTimeoutMs = 8000;
    public const string RunLevelLeast = "LeastPrivilege";
    public const string RunLevelHighest = "HighestAvailable";

    /// <summary>작업 이름 — 같은 PC 의 다른 사용자 작업과 겹치지 않게 사용자 이름을 붙인다.</summary>
    public static string TaskName => $"Tessella ({Environment.UserName})";

    /// <summary>작업 XML. 순수 함수 — 단위 테스트 대상.</summary>
    public static string BuildXml(string exePath, bool highest, string userId)
    {
        string user = SecurityElement.Escape(userId) ?? "";
        string command = SecurityElement.Escape($"\"{exePath}\"") ?? "";
        string runLevel = highest ? RunLevelHighest : RunLevelLeast;
        return $"""
<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <RegistrationInfo>
    <Description>Tessella — start at sign-in (CFG-08). Remove from the Tessella tray menu.</Description>
  </RegistrationInfo>
  <Triggers>
    <LogonTrigger>
      <Enabled>true</Enabled>
      <Delay>PT5S</Delay>
      <UserId>{user}</UserId>
    </LogonTrigger>
  </Triggers>
  <Principals>
    <Principal id="Author">
      <LogonType>InteractiveToken</LogonType>
      <RunLevel>{runLevel}</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
    <Enabled>true</Enabled>
  </Settings>
  <Actions Context="Author">
    <Exec>
      <Command>{command}</Command>
    </Exec>
  </Actions>
</Task>
""";
    }

    public static string CurrentUserId() => $"{Environment.UserDomainName}\\{Environment.UserName}";

    /// <summary>등록된 작업. 없거나 조회하지 못하면 null.</summary>
    public static TaskInfo? Query()
    {
        var r = Run($"/query /tn \"{TaskName}\" /xml ONE", QueryTimeoutMs);
        if (!r.Completed || r.ExitCode != 0) return null;
        return Parse(r.Stdout);
    }

    /// <summary>schtasks /query /xml 출력에서 필요한 값만 꺼낸다. 순수 함수 — 단위 테스트 대상.</summary>
    public static TaskInfo? Parse(string xml)
    {
        string? command = Tag(xml, "Command");
        if (command is null) return null;
        command = System.Net.WebUtility.HtmlDecode(command).Trim().Trim('"');
        // <Settings> 안의 <Enabled> 가 작업 전체의 켜짐이다(트리거 안의 <Enabled> 와 구분).
        bool enabled = true;
        int settings = xml.IndexOf("<Settings>", StringComparison.Ordinal);
        if (settings >= 0)
        {
            string? e = Tag(xml[settings..], "Enabled");
            if (e is not null) enabled = !e.Trim().Equals("false", StringComparison.OrdinalIgnoreCase);
        }
        string runLevel = Tag(xml, "RunLevel")?.Trim() ?? RunLevelLeast;
        return new TaskInfo(command, enabled, runLevel);
    }

    private static string? Tag(string xml, string name)
    {
        int s = xml.IndexOf($"<{name}>", StringComparison.Ordinal);
        if (s < 0) return null;
        s += name.Length + 2;
        int e = xml.IndexOf($"</{name}>", s, StringComparison.Ordinal);
        return e < 0 ? null : xml[s..e];
    }

    /// <summary>작업을 등록(같은 이름이면 덮어쓰기)한다. 실패하면 오류 설명.</summary>
    public static string? Register(string exeFolder, string exePath, bool highest)
    {
        string tmp = Path.Combine(exeFolder, "Tessella_task.xml.tmp");
        try
        {
            if (File.Exists(tmp)) File.Delete(tmp);
            // 새 파일로만 만든다 — 미리 놓인 링크를 따라가지 않게(KoEnVue B2 교훈). schtasks 는 UTF-16 을 기대한다.
            using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            using (var w = new StreamWriter(fs, Encoding.Unicode))
                w.Write(BuildXml(exePath, highest, CurrentUserId()));

            string args = $"/create /tn \"{TaskName}\" /xml \"{tmp}\" /f";
            // 「가장 높은 권한」 작업은 관리자 권한으로만 만들 수 있다 — 아니면 UAC 를 한 번 띄운다.
            bool elevate = highest && !ProcessInfo.IsSelfElevated;
            var r = elevate ? RunElevated(args, CommandTimeoutMs) : Run(args, CommandTimeoutMs);
            if (!r.Completed) return r.Error ?? "schtasks timed out";
            if (r.ExitCode != 0) return $"schtasks exit {r.ExitCode}: {r.Stderr.Trim()}";
            Log.Info($"autostart task registered (runLevel={(highest ? RunLevelHighest : RunLevelLeast)})");
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception or InvalidOperationException)
        {
            return ex.Message;
        }
        finally
        {
            try { File.Delete(tmp); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Warn($"temp task file not removed: {ex.Message}"); }
        }
    }

    /// <summary>작업을 지운다. 없으면 성공으로 본다. 일반 권한으로 못 지우면 UAC 를 한 번 띄운다.</summary>
    public static string? Delete(out bool existed)
    {
        existed = false;
        try
        {
            TaskInfo? info = Query();
            if (info is null) return null;
            existed = true;
            string args = $"/delete /tn \"{TaskName}\" /f";
            var r = Run(args, CommandTimeoutMs);
            if (r.Completed && r.ExitCode == 0)
            {
                Log.Info("autostart task deleted");
                return null;
            }
            if (!ProcessInfo.IsSelfElevated)
            {
                r = RunElevated(args, CommandTimeoutMs);
                if (r.Completed && r.ExitCode == 0)
                {
                    Log.Info("autostart task deleted (elevated)");
                    return null;
                }
            }
            return r.Error ?? $"schtasks exit {r.ExitCode}: {r.Stderr.Trim()}";
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            return ex.Message;
        }
    }

    private readonly record struct Result(bool Completed, int ExitCode, string Stdout, string Stderr, string? Error);

    private static Result Run(string args, int timeoutMs)
    {
        var psi = new ProcessStartInfo("schtasks.exe", args)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        try
        {
            using var p = Process.Start(psi);
            if (p is null) return new Result(false, -1, "", "", "schtasks did not start");
            using StreamReader so = p.StandardOutput, se = p.StandardError;
            Task<string> o = so.ReadToEndAsync(), e = se.ReadToEndAsync();
            if (!p.WaitForExit(timeoutMs))
            {
                try { p.Kill(); } catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { Log.Debug($"schtasks kill: {ex.Message}"); }
                return new Result(false, -1, "", "", "schtasks timed out");
            }
            Task.WaitAll([o, e], 1000);
            return new Result(true, p.ExitCode, o.IsCompletedSuccessfully ? o.Result : "", e.IsCompletedSuccessfully ? e.Result : "", null);
        }
        catch (Win32Exception ex)
        {
            return new Result(false, -1, "", "", ex.Message);
        }
    }

    /// <summary>schtasks 를 관리자 권한으로(UAC) 실행한다. 출력은 받을 수 없고 종료 코드만 본다. UAC 를 거부하면 오류.</summary>
    private static Result RunElevated(string args, int timeoutMs)
    {
        var psi = new ProcessStartInfo("schtasks.exe", args)
        {
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        try
        {
            using var p = Process.Start(psi);
            if (p is null) return new Result(false, -1, "", "", "schtasks did not start");
            if (!p.WaitForExit(timeoutMs)) return new Result(false, -1, "", "", "schtasks timed out");
            return new Result(true, p.ExitCode, "", "", null);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            Log.Info("UAC declined for schtasks");
            return new Result(false, -1, "", "", "UAC declined");
        }
        catch (Win32Exception ex)
        {
            return new Result(false, -1, "", "", ex.Message);
        }
    }
}
