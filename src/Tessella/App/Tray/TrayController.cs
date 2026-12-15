// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using Tessella.App.Config;
using Tessella.App.Localization;
using Tessella.App.SystemOptions;
using Tessella.App.Update;
using Tessella.Core.Files;
using Tessella.Core.Logging;
using Tessella.Core.Processes;
using Tessella.Core.Tray;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Tessella.App.Tray;

/// <summary>
/// 트레이 아이콘과 메뉴(CFG-05). 메뉴 맨 위 줄은 버전(새 버전이 있으면 그 줄이 바뀜 — CFG-09).
/// 알릴 것(관리자 권한 창 건너뜀, 설정 오류 등)은 아이콘의 호박색 점과 툴팁 둘째 줄로 보인다 — 메뉴를 열면 점이 사라진다.
/// </summary>
internal sealed unsafe class TrayController : IDisposable
{
    public const uint WmTray = PInvoke.WM_APP + 1;
    private const nuint TimerTrayRetry = 301;
    private const uint TrayIconId = 1;
    private const int MaxAddRetries = 30;

    private const uint NinSelect = 0x400, NinKeySelect = 0x401;
    private const uint TpmRightButton = 0x2, TpmBottomAlign = 0x20, TpmNoNotify = 0x80, TpmReturnCmd = 0x100;

    private const uint CmdVersion = 1;
    private const uint CmdPause = 2;
    private const uint CmdOpenConfig = 3;
    private const uint CmdDisableSnap = 10;
    private const uint CmdAutostart = 11;
    private const uint CmdRunAsAdmin = 12;
    private const uint CmdResetConfig = 20;
    private const uint CmdCleanup = 21;
    private const uint CmdExit = 30;

    private readonly HWND _owner;
    private readonly AppFiles _files;
    private readonly ConfigManager _config;
    private readonly SystemOptionsController _options;
    private readonly StartupNotices _notices;
    private readonly NotifyIcon _icon;
    private readonly TrayIconImages _images = new();
    private readonly UpdateChecker _update = new();
    private Func<string>? _notice;
    private bool _busy;
    private bool _badge;
    private int _addRetries;

    public TrayController(HWND owner, AppFiles files, ConfigManager config, SystemOptionsController options, StartupNotices notices)
    {
        _owner = owner;
        _files = files;
        _config = config;
        _options = options;
        _notices = notices;
        _icon = new NotifyIcon(owner, WmTray, TrayIconId);
        if (notices.Notice is { } n) SetNotice(n);
    }

    public Func<bool> PausedProvider { get; set; } = () => false;
    public event Action? PauseToggled;
    public event Action? ExitRequested;

    public void Add()
    {
        if (_icon.Add(CurrentIcon(), Tooltip())) return;
        // 로그인 직후 자동 실행이면 탐색기 트레이가 아직 준비되지 않았을 수 있다 — 잠시 뒤 다시 한다.
        PInvoke.SetTimer(_owner, TimerTrayRetry, 2000, null);
    }

    public void Remove() => _icon.Remove();

    public void OnTaskbarCreated()
    {
        _icon.ForgetRegistration();
        _images.Reload();
        Add();
    }

    public void OnDisplayChanged()
    {
        _images.Reload();
        Refresh();
    }

    public void OnTimer(nuint id)
    {
        if (id != TimerTrayRetry) return;
        if (_icon.IsAdded || ++_addRetries > MaxAddRetries || _icon.Add(CurrentIcon(), Tooltip()))
            PInvoke.KillTimer(_owner, TimerTrayRetry);
    }

    /// <summary>툴팁 둘째 줄과 점으로 알린다(풍선 알림 대신). 문구는 화면 언어가 바뀌어도 따라가게 함수로 받는다.</summary>
    public void SetNotice(Func<string> notice)
    {
        string english = Strings.InEnglish(notice);
        if (_notice is not null && _badge && Strings.InEnglish(_notice) == english) return;
        _notice = notice;
        _badge = true;
        Log.Info($"tray notice: {english}");
        Refresh();
    }

    public void Refresh() => _icon.Update(CurrentIcon(), Tooltip());

    private HICON CurrentIcon() => _images.Get(PausedProvider(), _badge);

    private string Tooltip()
    {
        string head = PausedProvider() ? Strings.TipPaused : Strings.TipRunning;
        string? line = _notice?.Invoke();
        if (line is null && _config.HasError) line = Strings.TipConfigError;
        if (line is null && _notices.ReadOnly) line = Strings.TipReadOnly;
        return line is null ? head : $"{head}\n{line}";
    }

    // ---------------------------------------------------------------- 메뉴

    public void OnTrayMessage(WPARAM wParam, LPARAM lParam)
    {
        // NOTIFYICON_VERSION_4: lParam 아래 16비트가 이벤트, wParam 이 커서 위치.
        uint evt = (uint)(lParam.Value & 0xFFFF);
        // VERSION_4 에서 왼쪽 클릭은 WM_LBUTTONUP 뒤에 NIN_SELECT 도 보낸다 — 둘 다 받으면 메뉴가 두 번(겹쳐) 열린다(2026-12-15 리뷰).
        if (_busy) return; // 메뉴·확인 상자가 떠 있는 동안 다시 열지 않는다(모달 중 재진입 — KoEnVue 교훈)
        if (evt is PInvoke.WM_CONTEXTMENU or NinSelect or NinKeySelect)
        {
            int x = (short)(wParam.Value & 0xFFFF);
            int y = (short)((wParam.Value >> 16) & 0xFFFF);
            ShowMenu(x, y);
        }
    }

    private unsafe void ShowMenu(int x, int y)
    {
        if (_badge)
        {
            _badge = false; // 메뉴를 열면 본 것으로 친다.
            Refresh();
        }
        HMENU menu = PInvoke.CreatePopupMenu();
        try
        {
            string version = AppVersion.Current;
            string top = _update.Latest is { } latest ? Strings.MenuUpdate(version, latest.Version) : Strings.MenuVersion(version);
            Append(menu, CmdVersion, top, false, true);
            AppendSeparator(menu);
            Append(menu, CmdPause, Strings.MenuPause, PausedProvider(), true);
            Append(menu, CmdOpenConfig, Strings.MenuOpenConfig, false, true);
            AppendSeparator(menu);
            // 시스템 옵션 — 이 PC 에서 켜져 있는지 체크 표시. 읽기 전용 폴더면 흐리게(docs/features.md 3절).
            bool canEnable = _files.IsWritable;
            Append(menu, CmdDisableSnap, Strings.MenuDisableSnap, _options.SnapDisabledHere, canEnable || _options.SnapDisabledHere);
            Append(menu, CmdAutostart, Strings.MenuAutostart, _options.AutostartHere, canEnable || _options.AutostartHere);
            Append(menu, CmdRunAsAdmin, Strings.MenuRunAsAdmin, _options.RunAsAdminHere, canEnable || _options.RunAsAdminHere);
            AppendSeparator(menu);
            Append(menu, CmdResetConfig, Strings.MenuResetConfig, false, _files.IsWritable);
            Append(menu, CmdCleanup, Strings.MenuCleanup, false, true);
            AppendSeparator(menu);
            Append(menu, CmdExit, Strings.MenuExit, false, true);

            // 트레이 메뉴 관례: 메뉴 밖을 누르면 닫히게 먼저 전경으로, 끝나면 빈 메시지.
            PInvoke.SetForegroundWindow(_owner);
            uint cmd;
            _busy = true; // 메뉴가 떠 있는 동안 트레이를 다시 눌러도 메뉴를 겹쳐 열지 않는다
            try
            {
                cmd = (uint)PInvoke.TrackPopupMenuEx(menu,
                    TpmReturnCmd | TpmNoNotify | TpmRightButton | TpmBottomAlign,
                    x, y, _owner, null).Value;
            }
            finally
            {
                _busy = false;
            }
            PInvoke.PostMessage(_owner, PInvoke.WM_NULL, 0, 0);
            PInvoke.DestroyMenu(menu);
            menu = default;
            if (cmd != 0) Execute(cmd);
        }
        finally
        {
            if (!menu.IsNull) PInvoke.DestroyMenu(menu);
        }
    }

    private static void Append(HMENU menu, uint id, string text, bool check, bool enabled)
    {
        var flags = MENU_ITEM_FLAGS.MF_STRING;
        if (check) flags |= MENU_ITEM_FLAGS.MF_CHECKED;
        if (!enabled) flags |= MENU_ITEM_FLAGS.MF_GRAYED;
        fixed (char* p = text) PInvoke.AppendMenu(menu, flags, id, p);
    }

    private static void AppendSeparator(HMENU menu) => PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_SEPARATOR, 0, (char*)null);

    /// <summary>테스트 도구가 메뉴 명령을 직접 실행할 때(TessellaApp.WmTestCommand).</summary>
    public void ExecuteCommand(uint cmd) => Execute(cmd);

    private void Execute(uint cmd)
    {
        if (_busy) return;
        _busy = true;
        try { ExecuteCore(cmd); }
        finally { _busy = false; }
    }

    private void ExecuteCore(uint cmd)
    {
        Log.Info($"tray command {cmd}");
        switch (cmd)
        {
            case CmdVersion:
                Launcher.OpenUrl(_update.Latest?.Url ?? UpdateChecker.RepositoryUrl);
                break;
            case CmdPause:
                PauseToggled?.Invoke();
                break;
            case CmdOpenConfig:
                OpenConfig();
                break;
            case CmdDisableSnap:
                _options.ToggleDisableSnap();
                break;
            case CmdAutostart:
                _options.ToggleAutostart();
                break;
            case CmdRunAsAdmin:
                if (_options.ToggleRunAsAdmin()) ExitRequested?.Invoke();
                break;
            case CmdResetConfig:
                if (MessageBoxes.Confirm(Strings.ResetConfirm))
                {
                    string? err = _config.ResetToDefaults();
                    if (err is not null) MessageBoxes.ShowAsync(Strings.ResetFailed(err), MessageBoxes.Kind.Error);
                }
                break;
            case CmdCleanup:
                if (MessageBoxes.Confirm(Strings.CleanupConfirm))
                    MessageBoxes.ShowAsync(Strings.CleanupDone(_options.Cleanup()), MessageBoxes.Kind.Info);
                break;
            case CmdExit:
                ExitRequested?.Invoke();
                break;
        }
        Refresh();
    }

    private void OpenConfig()
    {
        // 메모장으로 직접 연다 — .json 연결 프로그램 선택 창과 그 기록을 피한다(docs/portable-design.md 2절).
        if (!File.Exists(_files.ConfigPath) && _files.IsWritable)
        {
            try { AppFiles.WriteAtomic(_files.ConfigPath, DefaultConfigText.Build(Strings.IsKorean)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Warn($"could not create settings file: {ex.Message}"); }
        }
        string? err = Launcher.OpenInNotepad(_files.ConfigPath);
        if (err is not null) MessageBoxes.ShowAsync(Strings.OpenConfigFailed(err), MessageBoxes.Kind.Error);
    }

    // ---------------------------------------------------------------- 업데이트 확인 (CFG-09)

    public void StartUpdateCheck(bool enabled)
    {
        if (!enabled)
        {
            Log.Info("update check disabled");
            return;
        }
        _update.StartAsync(AppVersion.Current, () => PInvoke.PostMessage(_owner, TessellaApp.WmUpdateResult, 0, 0));
    }

    public void OnUpdateResult()
    {
        if (_update.Latest is { } latest)
        {
            Log.Info($"new version available: {latest.Version}");
            Refresh();
        }
    }

    public void Dispose()
    {
        _icon.Remove();
        _images.Dispose();
    }
}
