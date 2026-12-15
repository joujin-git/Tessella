// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using Tessella.App.Config;
using Tessella.App.Drag;
using Tessella.App.Localization;
using Tessella.App.Memory;
using Tessella.App.State;
using Tessella.App.SystemOptions;
using Tessella.App.Tray;
using Tessella.Core.Displays;
using Tessella.Core.Files;
using Tessella.Core.Geometry;
using Tessella.Core.Hooks;
using Tessella.Core.Logging;
using Tessella.Core.Processes;
using Tessella.Core.Windowing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Tessella.App;

/// <summary>
/// Tessella 본체 — 숨은 메인 창의 메시지 루프에서 트레이(CFG-05), 설정 파일(CFG-01·05), 끌기(MAG·ZONE), 앱별 구역 기억(MEM-01),
/// 시스템 옵션(CFG-07·08·10·11)을 묶는다.
/// </summary>
internal sealed unsafe class TessellaApp : IWinEventSink, IDragHost, IDisposable
{
    private const string MainClass = "Tessella.Main";
    public const uint WmMouseHook = PInvoke.WM_APP + 2;
    public const uint WmUpdateResult = PInvoke.WM_APP + 3;

    /// <summary>테스트 도구 전용 — 트레이 메뉴 명령을 실행한다(wParam = 명령 번호). 테스트 실행(--instance-tag)에서만 받는다.</summary>
    public const uint WmTestCommand = PInvoke.WM_APP + 50;
    private const nuint TimerConfigPoll = 1;

    private readonly AppFiles _files;
    private readonly ConfigManager _config;
    private readonly StateStore _state;
    private readonly HWND _main;
    private readonly uint _taskbarCreated;
    private readonly MouseHookThread _hook;
    private readonly DragController _drag;
    private readonly ZoneMemoryService _memory;
    private readonly TrayController _tray;
    private readonly SystemOptionsController _options;
    private readonly bool _testMode;
    private bool _paused;
    private bool _exiting;

    public TessellaApp(AppFiles files, ConfigManager config, StateStore state, StartupNotices notices, bool testMode = false)
    {
        _files = files;
        _config = config;
        _state = state;
        _testMode = testMode;

        _main = WindowHost.Create(MainClass, WINDOW_EX_STYLE.WS_EX_TOOLWINDOW, WINDOW_STYLE.WS_POPUP, OnMessage);
        _taskbarCreated = PInvoke.RegisterWindowMessage("TaskbarCreated");
        // 관리자 권한일 때도 탐색기(일반 권한)가 보내는 TaskbarCreated 를 받게 한다(UIPI 메시지 필터).
        unsafe { PInvoke.ChangeWindowMessageFilterEx(_main, _taskbarCreated, WINDOW_MESSAGE_FILTER_ACTION.MSGFLT_ALLOW, null); }

        _hook = new MouseHookThread(_main, WmMouseHook);
        _drag = new DragController(this, _hook);
        _memory = new ZoneMemoryService(state, () => _config.Current, () => _paused, () => _drag.IsBusy,
            StartTimer, StopTimer, (hwnd, rect) => _drag.PlaceWithReadjust(hwnd, rect));
        _options = new SystemOptionsController(files, state, () => _paused, _main);
        _tray = new TrayController(_main, files, config, _options, notices)
        {
            PausedProvider = () => _paused,
        };
        _tray.PauseToggled += TogglePause;
        _tray.ExitRequested += Exit;
        _options.NoticeRaised += _tray.SetNotice;

        _config.Changed += OnSettingsChanged;
        _config.Error += msg =>
        {
            _tray.Refresh();
            MessageBoxes.ShowAsync(msg, MessageBoxes.Kind.Warning);
        };
        // 처음 시작할 때 설정 파일이 깨져 있었으면 여기서 알린다(그때는 받는 쪽이 아직 없었다 — CFG-05).
        if (_config.InitialErrorMessage is { } initialError) MessageBoxes.ShowAsync(initialError, MessageBoxes.Kind.Warning);
    }

    public Settings Settings => _config.Current;
    public bool Paused => _paused;

    public int Run()
    {
        LogEnvironment();
        _options.OnStartup();
        _tray.Add();
        if (!WinEventHub.Start(this)) Log.Error("window event hooks could not be installed — snapping will not work");
        StartTimer(TimerConfigPoll, 1000);
        _tray.StartUpdateCheck(Settings.UpdateCheckEnabled);
        Log.Info("running");

        while (PInvoke.GetMessage(out MSG msg, HWND.Null, 0, 0) > 0)
        {
            PInvoke.TranslateMessage(in msg);
            PInvoke.DispatchMessage(in msg);
        }
        return 0;
    }

    private void LogEnvironment()
    {
        Log.Info($"Tessella {AppVersion.Current} pid={Environment.ProcessId} elevated={ProcessInfo.IsSelfElevated} folder={_files.Directory} writable={_files.IsWritable}");
        Log.Info($"windows snap(arranging)={SystemSnap.IsArrangingEnabled()} edgeSnap={SystemSnap.IsEdgeSnapActive()} dragFullWindows={SystemSnap.IsDragFullWindows()} swappedButtons={Buttons.Swapped}");
        // 모니터 이름과 식별자 — 설정 파일의 monitors 에 쓸 수 있다(MON-01).
        foreach (var m in MonitorReader.ReadAll()) Log.Info($"monitor {m.Describe()}");
    }

    // ---------------------------------------------------------------- 메시지

    private LRESULT? OnMessage(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam)
    {
        if (msg == _taskbarCreated && _taskbarCreated != 0)
        {
            Log.Info("taskbar re-created; re-adding tray icon");
            _tray.OnTaskbarCreated();
            return (LRESULT)0;
        }
        switch (msg)
        {
            case TrayController.WmTray:
                _tray.OnTrayMessage(wParam, lParam);
                return (LRESULT)0;
            case WmMouseHook:
                while (MouseHookThread.TryDequeue(out MouseHookEvent e)) _drag.OnMouseHookEvent(e);
                return (LRESULT)0;
            case WmTestCommand when _testMode:
                Log.Info($"test command {wParam.Value}");
                _tray.ExecuteCommand((uint)wParam.Value);
                return (LRESULT)0;
            case WmUpdateResult:
                _tray.OnUpdateResult();
                return (LRESULT)0;
            case PInvoke.WM_TIMER:
                OnTimer((nuint)wParam.Value);
                return (LRESULT)0;
            case PInvoke.WM_SETTINGCHANGE:
                Buttons.Refresh();
                _options.OnSettingChange((uint)wParam.Value);
                return null;
            case PInvoke.WM_DISPLAYCHANGE:
            case PInvoke.WM_DPICHANGED:
                Log.Info("display configuration changed");
                foreach (var m in MonitorReader.ReadAll()) Log.Info($"monitor {m.Describe()}");
                _tray.OnDisplayChanged();
                return null;
            case PInvoke.WM_QUERYENDSESSION:
                return (LRESULT)1;
            case PInvoke.WM_ENDSESSION:
                if (wParam.Value != 0)
                {
                    Log.Info("windows session ending");
                    Shutdown();
                }
                return (LRESULT)0;
            case PInvoke.WM_CLOSE:
                Exit();
                return (LRESULT)0;
        }
        return null;
    }

    private void OnTimer(nuint id)
    {
        switch (id)
        {
            case TimerConfigPoll:
                // 끄는 중에 설정 파일이 바뀌면 끌기가 끝난 뒤 반영한다(CFG-05).
                if (!_drag.IsBusy) _config.Poll();
                _options.Poll();
                break;
            case DragController.TimerTick: _drag.OnTick(); break;
            case DragController.TimerDrop: _drag.OnDropTimer(); break;
            case DragController.TimerReadjust: _drag.OnReadjustTimer(); break;
            case DragController.TimerIndicator: _drag.OnIndicatorTimer(); break;
            case ZoneMemoryService.TimerPending: _memory.OnPendingTimer(); break;
            default: _tray.OnTimer(id); break;
        }
    }

    private void OnSettingsChanged(Settings s)
    {
        Strings.Apply(s.Language);
        Log.MinLevel = s.LogLevel;
        _tray.Refresh();
    }

    private void TogglePause()
    {
        _paused = !_paused;
        Log.Info(_paused ? "paused" : "resumed");
        if (_paused) _drag.Cancel();
        _options.OnPauseChanged(_paused);
        _tray.Refresh();
    }

    // ---------------------------------------------------------------- IWinEventSink

    public void OnMoveSizeStart(HWND hwnd, uint eventTime) => _drag.OnMoveSizeStart(hwnd, eventTime);
    public void OnMoveSizeEnd(HWND hwnd) => _drag.OnMoveSizeEnd(hwnd);
    public void OnWindowCreated(HWND hwnd) => _memory.OnWindowCreated(hwnd);
    public void OnWindowShown(HWND hwnd) => _memory.OnWindowShown(hwnd);
    public void OnWindowDestroyed(HWND hwnd) => _memory.OnWindowDestroyed(hwnd);

    // ---------------------------------------------------------------- IDragHost

    public void StartTimer(nuint id, uint milliseconds) => PInvoke.SetTimer(_main, id, milliseconds, null);
    public void StopTimer(nuint id) => PInvoke.KillTimer(_main, id);
    public void NotifyUncontrollable() => _tray.SetNotice(() => Strings.TipAdminWindow);
    public void OnPlacedInZone(WindowFacts window, MonitorInfo monitor, string layoutName, int zone) => _memory.Remember(window, monitor, layoutName, zone);
    public void OnDroppedOutsideZone(WindowFacts window) => _memory.Forget(window);

    // ---------------------------------------------------------------- 종료

    public void Exit()
    {
        if (_exiting) return;
        Log.Info("exit requested");
        Shutdown();
        PInvoke.PostQuitMessage(0);
    }

    private void Shutdown()
    {
        if (_exiting) return;
        _exiting = true;
        WinEventHub.Stop();
        _drag.Cancel();
        _options.OnShutdown();
        _tray.Remove();
    }

    public void Dispose()
    {
        Shutdown();
        _drag.Dispose();
        _hook.Dispose();
        _tray.Dispose();
        WindowHost.Destroy(_main);
    }
}

/// <summary>앱 버전(네 자리 — csproj Version).</summary>
internal static class AppVersion
{
    public static string Current { get; } =
        typeof(AppVersion).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}.{v.Revision}" : "0.0.0.0";
}

/// <summary>시작할 때 알게 된 것(읽기 전용, 관리자 권한 실행 취소 등) — 트레이 툴팁 줄로 보인다.</summary>
internal sealed class StartupNotices
{
    public bool ReadOnly { get; init; }
    public Func<string>? Notice { get; set; }
}
