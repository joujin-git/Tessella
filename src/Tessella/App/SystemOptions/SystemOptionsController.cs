// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text;
using Tessella.App.Localization;
using Tessella.App.State;
using Tessella.App.Tray;
using Tessella.Core.Files;
using Tessella.Core.Logging;
using Tessella.Core.Processes;
using Windows.Win32.Foundation;

namespace Tessella.App.SystemOptions;

/// <summary>
/// 시스템 옵션 세 가지(CFG-07 Windows 기본 스냅 끄기, CFG-08 시작 시 자동 실행, CFG-11 관리자 권한으로 실행)와 흔적 제거(CFG-10).
/// 공통 규칙(docs/features.md 3절): 트레이에서만 켜고 끄며, 켠 PC·사용자에서만 적용한다(<c>Tessella_state.json</c> 의 PC 기록).
/// 사용자가 Windows 쪽에서 직접 되돌리면 존중한다. exe 폴더가 읽기 전용이면 켜지 않는다.
/// </summary>
internal sealed class SystemOptionsController
{
    private readonly AppFiles _files;
    private readonly StateStore _state;
    private readonly Func<bool> _paused;
    private readonly HWND _owner;

    public SystemOptionsController(AppFiles files, StateStore state, Func<bool> paused, HWND owner)
    {
        _files = files;
        _state = state;
        _paused = paused;
        _owner = owner;
    }

    /// <summary>트레이로 알릴 것.</summary>
    public event Action<Func<string>>? NoticeRaised;

    private MachineRecord? Here => _state.FindThisMachine();

    public bool SnapDisabledHere => Here?.DisableWindowSnap == true;
    public bool AutostartHere => Here?.Autostart == true;
    public bool RunAsAdminHere => Here?.RunAsAdmin == true;

    // ---------------------------------------------------------------- 시작·종료

    public void OnStartup()
    {
        MachineRecord? rec = Here;
        if (rec is null) return;

        // CFG-07: 강제 종료 뒤 다시 실행 — 바꿔 둔 기록이 있으면 먼저 정리한다.
        if (rec.SnapChanged)
        {
            bool nowEnabled = WindowSnapSetting.IsEnabled();
            if (!rec.DisableWindowSnap)
            {
                RestoreSnap(rec, "startup: option is off but a change was recorded");
            }
            else if (nowEnabled)
            {
                if (rec.SnapPersisted)
                {
                    // 저장한 변경인데 지금 켜져 있다 — Tessella 가 꺼진 동안 사용자가 Windows 설정에서 다시 켰다. 존중한다.
                    rec.DisableWindowSnap = false;
                    rec.SnapChanged = false;
                    rec.SnapPrevious = null;
                    Log.Info("CFG-07: windows snap was turned back on while Tessella was off — option turned off");
                    NoticeRaised?.Invoke(() => Strings.SnapRestoredByUser);
                }
                else
                {
                    // 저장하지 않는 변경은 로그아웃·재부팅하면 저절로 돌아간다 — 그 경우다. 다시 끈다(이전 값 기록은 그대로).
                    rec.SnapChanged = false;
                }
            }
            _state.Save();
        }
        if (rec.DisableWindowSnap && !_paused()) ApplySnapOff(rec);

        // CFG-08: 작업 경로 맞추기·사용자가 지운 작업은 다시 만들지 않기.
        if (rec.Autostart) SyncAutostart(rec);
    }

    public void OnShutdown()
    {
        MachineRecord? rec = Here;
        if (rec is null) return;
        if (rec.SnapChanged) RestoreSnap(rec, "shutdown");
        _state.Save();
    }

    public void OnPauseChanged(bool paused)
    {
        // 일시 정지 동안에는 CFG-07 로 바꾼 Windows 설정도 원래대로 둔다(CFG-05).
        MachineRecord? rec = Here;
        if (rec is null || !rec.DisableWindowSnap) return;
        if (paused) RestoreSnap(rec, "pause");
        else ApplySnapOff(rec);
        _state.Save();
    }

    /// <summary>WM_SETTINGCHANGE — 사용자가 Windows 설정에서 창 맞춤을 다시 켰는지 본다.</summary>
    public void OnSettingChange(uint action)
    {
        const uint SpiSetWinArranging = 0x0083;
        if (action == SpiSetWinArranging) CheckUserRestoredSnap();
    }

    public void Poll() => CheckUserRestoredSnap();

    private void CheckUserRestoredSnap()
    {
        MachineRecord? rec = Here;
        if (rec is null || !rec.DisableWindowSnap || !rec.SnapChanged) return;
        if (!WindowSnapSetting.IsEnabled()) return;
        // Tessella 가 꺼 둔 것을 사용자가 다시 켰다 — 되돌리지 않고 이 PC 에서 옵션을 끈 것으로 기록한다(CFG-07 12-15 결정).
        rec.DisableWindowSnap = false;
        rec.SnapChanged = false;
        rec.SnapPrevious = null;
        rec.SnapPersisted = false;
        _state.Save();
        Log.Info("CFG-07: user turned windows snap back on — option turned off for this PC");
        NoticeRaised?.Invoke(() => Strings.SnapRestoredByUser);
    }

    // ---------------------------------------------------------------- CFG-07

    public void ToggleDisableSnap()
    {
        MachineRecord rec = _state.ThisMachine;
        if (rec.DisableWindowSnap)
        {
            rec.DisableWindowSnap = false;
            if (rec.SnapChanged) RestoreSnap(rec, "option turned off");
        }
        else
        {
            if (!_files.IsWritable) return;
            rec.DisableWindowSnap = true;
            if (!_paused()) ApplySnapOff(rec);
        }
        _state.Save();
    }

    private void ApplySnapOff(MachineRecord rec)
    {
        if (!_files.IsWritable) return;
        bool enabled = WindowSnapSetting.IsEnabled();
        if (!enabled)
        {
            // 이미 꺼져 있다 — Tessella 가 바꾼 것이 아니면 되돌릴 것도 없다.
            if (!rec.SnapChanged) rec.SnapPrevious ??= 0;
            return;
        }
        // 바꾸기 전 값을 먼저 적는다(강제 종료 대비 — 포터블 규칙 4·6 의 순서).
        rec.SnapPrevious = 1;
        rec.SnapChanged = true;
        rec.SnapPersisted = WindowSnapSetting.Persist;
        if (!_state.Save())
        {
            rec.SnapChanged = false;
            return;
        }
        if (!WindowSnapSetting.Set(false, WindowSnapSetting.Persist))
        {
            rec.SnapChanged = false;
            _state.Save();
        }
    }

    private void RestoreSnap(MachineRecord rec, string reason)
    {
        if (!rec.SnapChanged) return;
        if (rec.SnapPrevious == 1 && !WindowSnapSetting.IsEnabled())
            WindowSnapSetting.Set(true, rec.SnapPersisted);
        Log.Info($"CFG-07: windows snap restored ({reason})");
        rec.SnapChanged = false;
        rec.SnapPersisted = false;
        rec.SnapPrevious = null;
    }

    // ---------------------------------------------------------------- CFG-08

    public void ToggleAutostart()
    {
        MachineRecord rec = _state.ThisMachine;
        string exe = Environment.ProcessPath ?? "";
        if (rec.Autostart)
        {
            string? err = AutostartTask.Delete(out _);
            if (err is not null)
            {
                Log.Warn($"CFG-08: autostart task delete failed: {err}");
                MessageBoxes.ShowAsync(Strings.AutostartFailed(err), MessageBoxes.Kind.Error);
                return;
            }
            rec.Autostart = false;
        }
        else
        {
            if (!_files.IsWritable || exe.Length == 0) return;
            string? err = AutostartTask.Register(_files.Directory, exe, rec.RunAsAdmin);
            if (err is not null)
            {
                Log.Warn($"CFG-08: autostart task register failed: {err}");
                MessageBoxes.ShowAsync(Strings.AutostartFailed(err), MessageBoxes.Kind.Error);
                return;
            }
            rec.Autostart = true;
        }
        _state.Save();
    }

    private void SyncAutostart(MachineRecord rec)
    {
        TaskInfo? task = AutostartTask.Query();
        if (task is null || !task.Enabled)
        {
            // 사용자가 작업 스케줄러에서 지우거나 꺼 두었다 — 다시 등록하지 않고 이 PC 에서 끈 것으로 기록한다(CFG-08 12-15 결정).
            rec.Autostart = false;
            _state.Save();
            Log.Info($"CFG-08: autostart task {(task is null ? "missing" : "disabled")} — option turned off for this PC");
            return;
        }
        string exe = Environment.ProcessPath ?? "";
        string expectedLevel = rec.RunAsAdmin ? AutostartTask.RunLevelHighest : AutostartTask.RunLevelLeast;
        bool pathOk = string.Equals(Path.GetFullPath(task.Command), exe, StringComparison.OrdinalIgnoreCase);
        if (pathOk && task.RunLevel == expectedLevel) return;
        // exe 를 옮겼거나 드라이브 문자가 바뀌었다(docs/portable-design.md 8절), 또는 권한 수준이 다르다 — 다시 맞춘다.
        if (!rec.RunAsAdmin || ProcessInfo.IsSelfElevated)
        {
            Log.Info($"CFG-08: autostart task out of sync (path ok={pathOk}, runLevel={task.RunLevel}) — re-registering");
            string? err = AutostartTask.Register(_files.Directory, exe, rec.RunAsAdmin);
            if (err is not null) Log.Warn($"CFG-08: re-register failed: {err}");
        }
    }

    // ---------------------------------------------------------------- CFG-11

    /// <summary>관리자 권한으로 실행을 바꾼다. true 면 앱을 종료해야 한다(「다시 실행해 주세요」).</summary>
    public bool ToggleRunAsAdmin()
    {
        MachineRecord rec = _state.ThisMachine;
        if (!rec.RunAsAdmin && !_files.IsWritable) return false;
        rec.RunAsAdmin = !rec.RunAsAdmin;
        _state.Save();
        Log.Info($"CFG-11: run as administrator = {rec.RunAsAdmin}");
        if (rec.Autostart)
        {
            string? err = AutostartTask.Register(_files.Directory, Environment.ProcessPath ?? "", rec.RunAsAdmin);
            if (err is not null) Log.Warn($"CFG-11: autostart task re-register failed: {err}");
        }
        MessageBoxes.Show(Strings.RestartToApplyAdmin, MessageBoxes.Kind.Info);
        return true;
    }

    // ---------------------------------------------------------------- CFG-10

    /// <summary>
    /// 흔적 제거 — 이 PC 의 자동 실행 작업을 지우고, Windows 스냅 설정을 되돌리고, 이 PC 의 CFG-07·08 켜짐 기록을 지운다.
    /// 관리자 권한으로 실행(CFG-11)은 건드리지 않는다. 다른 PC 의 기록은 그대로다(CFG-10).
    /// </summary>
    public string Cleanup()
    {
        var sb = new StringBuilder();
        string? err = AutostartTask.Delete(out bool existed);
        if (err is not null) sb.AppendLine(Strings.CleanupTaskFailed(err));
        else sb.AppendLine(existed ? Strings.CleanupTaskRemoved : Strings.CleanupTaskNone);

        MachineRecord? rec = Here;
        if (rec is not null)
        {
            bool changed = rec.SnapChanged;
            if (changed) RestoreSnap(rec, "cleanup");
            sb.AppendLine(changed ? Strings.CleanupSnapRestored : Strings.CleanupSnapNone);
            rec.DisableWindowSnap = false;
            if (err is null) rec.Autostart = false;
            _state.Save();
        }
        else
        {
            sb.AppendLine(Strings.CleanupSnapNone);
        }
        sb.Append(Strings.CleanupRecordsCleared);
        Log.Info($"CFG-10: cleanup done (task: {(err is not null ? "delete failed: " + err : existed ? "deleted" : "none")}, records cleared)");
        return sb.ToString();
    }
}
