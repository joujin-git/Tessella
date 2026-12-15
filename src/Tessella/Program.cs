// SPDX-License-Identifier: GPL-3.0-or-later

using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using Tessella.App;
using Tessella.App.Config;
using Tessella.App.Localization;
using Tessella.App.State;
using Tessella.App.Tray;
using Tessella.Core.Files;
using Tessella.Core.Logging;
using Tessella.Core.Processes;

namespace Tessella;

/// <summary>
/// 진입점. 순서: 명령줄 → (관리자 권한 재실행이면 이전 프로세스 종료 대기) → 단일 실행 잠금 → 로그(여기서 exe 폴더 쓰기 가능 여부를 정함)
/// → 설정 → 상태 → 관리자 권한으로 실행(CFG-11) → 본체.
/// </summary>
internal static class Program
{
    /// <summary>앱 이름. 창 클래스 이름·로그·mutex 이름의 바탕이 된다.</summary>
    internal const string AppName = "Tessella";

    /// <summary>다시 실행된 관리자 권한 프로세스가 다른 계정으로 돌고 있어 바로 끝낼 때의 종료 코드(CFG-11).</summary>
    internal const int ExitWrongAccount = 3;

    [STAThread]
    private static int Main(string[] args)
    {
        var options = CommandLine.Parse(args);
        if (options.NoDialogs && options.InstanceSuffix.Length > 0) MessageBoxes.Suppressed = true;

        // CFG-11: 관리자 권한으로 다시 실행된 프로세스 — 다른 계정이면 바로 끝낸다(다른 계정 승격 미지원, 12-15 결정).
        if (options.ExpectUserSid is not null && !string.Equals(options.ExpectUserSid, MachineIdentity.CurrentUserSid(), StringComparison.OrdinalIgnoreCase))
            return ExitWrongAccount;
        // 이전 프로세스가 끝나기를 기다린 뒤 잠금을 잡는다(KoEnVue 재실행 경합 교훈).
        if (options.WaitPid is uint waitPid) SingleInstance.WaitForExit(waitPid, 10_000);

        using SingleInstance? instance = SingleInstance.TryAcquire(SingleInstance.DefaultName + options.InstanceSuffix);
        if (instance is null)
        {
            MessageBoxes.Show(Strings.AlreadyRunning, MessageBoxes.Kind.Info);
            return 0;
        }

        AppFiles files = AppFiles.ForExecutable();
        // 로그 파일을 열 수 있는지로 exe 폴더 쓰기 가능 여부를 정한다. 못 쓰면 경고하고 읽기 전용으로 동작한다(포터블 규칙 3 — 다른 곳으로 대체하지 않음).
        files.IsWritable = Log.Open(files.LogPath, files.LogOldPath);

        var config = new ConfigManager(files);
        config.LoadInitial();
        Strings.Apply(config.Current.Language);
        Log.MinLevel = config.Current.LogLevel;

        var state = new StateStore(files, MachineIdentity.Compute());
        var notices = new StartupNotices { ReadOnly = !files.IsWritable };

        // CFG-11: 이 PC 에서 켜 두었으면 관리자 권한으로 다시 실행한다(UAC 1회). 다른 PC 에서는 켜지지 않은 것으로 본다.
        if (state.FindThisMachine()?.RunAsAdmin == true && !ProcessInfo.IsSelfElevated && !options.Elevated && files.IsWritable)
        {
            switch (RelaunchElevated(options))
            {
                case RelaunchResult.ChildTookOver:
                    Log.Info("relaunched as administrator; this instance exits");
                    Log.Close();
                    return 0;
                case RelaunchResult.Declined:
                    notices.Notice = () => Strings.TipUacDeclined;
                    break;
                case RelaunchResult.WrongAccount:
                    MessageBoxes.ShowAsync(Strings.WrongAccount, MessageBoxes.Kind.Warning);
                    break;
            }
        }

        if (!files.IsWritable) Log.Warn($"exe folder is not writable — read-only mode ({files.Directory})");
        if (!files.IsWritable) MessageBoxes.ShowAsync(Strings.ReadOnlyFolder(files.Directory), MessageBoxes.Kind.Warning);

        int code;
        using (var app = new TessellaApp(files, config, state, notices, testMode: options.InstanceSuffix.Length > 0))
        {
            code = app.Run();
        }
        Log.Info("exited");
        Log.Close();
        return code;
    }

    private enum RelaunchResult
    {
        ChildTookOver,
        Declined,
        WrongAccount,
        Failed,
    }

    private static RelaunchResult RelaunchElevated(CommandLine options)
    {
        string? exe = Environment.ProcessPath;
        if (exe is null) return RelaunchResult.Failed;
        string args = $"--elevated --wait-pid {Environment.ProcessId.ToString(CultureInfo.InvariantCulture)} --expect-user {MachineIdentity.CurrentUserSid()}{options.PassThrough}";
        try
        {
            using Process? child = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true, Verb = "runas" });
            if (child is null) return RelaunchResult.Failed;
            // 다른 계정으로 승격되면 자식이 곧바로 끝난다 — 잠깐 지켜본다.
            if (child.WaitForExit(3000) && child.ExitCode == ExitWrongAccount)
            {
                Log.Warn("elevated instance runs as a different account; continuing without elevation");
                return RelaunchResult.WrongAccount;
            }
            return RelaunchResult.ChildTookOver;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            Log.Info("UAC declined; continuing without elevation");
            return RelaunchResult.Declined;
        }
        catch (Win32Exception ex)
        {
            Log.Warn($"relaunch as administrator failed: Win32 error {ex.NativeErrorCode}");
            return RelaunchResult.Declined;
        }
    }
}

/// <summary>
/// 명령줄. 사용자가 쓰는 옵션은 없다(전역 단축키·CLI 없음 — CFG-04 뺌). 아래는 Tessella 가 자기 자신을 다시 실행할 때와 테스트 도구가 쓴다.
/// </summary>
internal sealed record CommandLine
{
    public bool Elevated { get; init; }
    public uint? WaitPid { get; init; }
    public string? ExpectUserSid { get; init; }

    /// <summary>테스트 도구용 — 단일 실행 잠금 이름에 붙인다(사용자가 쓰는 Tessella 와 겹치지 않게).</summary>
    public string InstanceSuffix { get; init; } = "";

    /// <summary>테스트 도구 전용 — 메시지 상자를 띄우지 않는다(테스트 실행 --instance-tag 와 함께일 때만 받는다).</summary>
    public bool NoDialogs { get; init; }

    /// <summary>다시 실행할 때 그대로 넘길 옵션.</summary>
    public string PassThrough { get; init; } = "";

    public static CommandLine Parse(string[] args)
    {
        var c = new CommandLine();
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            string? next = i + 1 < args.Length ? args[i + 1] : null;
            switch (a)
            {
                case "--elevated":
                    c = c with { Elevated = true };
                    break;
                case "--wait-pid" when next is not null && uint.TryParse(next, NumberStyles.None, CultureInfo.InvariantCulture, out uint pid):
                    c = c with { WaitPid = pid };
                    i++;
                    break;
                case "--expect-user" when next is not null:
                    c = c with { ExpectUserSid = next };
                    i++;
                    break;
                case "--no-dialogs":
                    // 테스트 도구 전용 — 관리자 권한으로 다시 실행된 프로세스는 환경 변수를 물려받지 않아 명령줄로 넘긴다.
                    c = c with { NoDialogs = true, PassThrough = c.PassThrough + " --no-dialogs" };
                    break;
                case "--instance-tag" when next is not null && next.All(char.IsLetterOrDigit):
                    c = c with { InstanceSuffix = "." + next, PassThrough = c.PassThrough + $" --instance-tag {next}" };
                    i++;
                    break;
            }
        }
        return c;
    }
}
