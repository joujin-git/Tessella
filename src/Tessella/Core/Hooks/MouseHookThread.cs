// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Tessella.Core.Geometry;
using Tessella.Core.Logging;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Tessella.Core.Hooks;

internal enum MouseHookEventKind
{
    SecondaryDown,
    SecondaryUp,
    PrimaryUp,
}

internal readonly record struct MouseHookEvent(MouseHookEventKind Kind, int X, int Y, long Timestamp);

/// <summary>
/// 끄는 동안에만 거는 저수준 마우스 훅(WH_MOUSE_LL, docs/portable-design.md 3절).
/// <list type="bullet">
/// <item>전용 스레드에서 건다. 콜백은 판단 몇 개와 큐 넣기만 하고 바로 반환한다 — 콜백이 늦으면 Windows 가 훅을 건너뛰거나 뺀다(CLAUDE.md 구현 원칙).</item>
/// <item>보조 버튼 누름·뗌을 삼킬지 정한다(ZONE-01). 훅 메시지는 논리 버튼이라 왼손잡이 설정에서도 보조 버튼 = WM_RBUTTON* 이다. 삼킨 누름의 뗌은 끌기가 끝난 뒤에 와도 삼킨다 — 뗌만 새면 앱에 오른쪽 클릭 메뉴가 뜬다.</item>
/// <item>훅을 푸는 때는 「끌기가 끝났고 삼키던 보조 버튼도 떼어졌을 때」다.</item>
/// </list>
/// </summary>
internal sealed unsafe class MouseHookThread : IDisposable
{
    private const uint WmInstall = PInvoke.WM_APP + 1;
    private const uint WmUninstall = PInvoke.WM_APP + 2;
    private const uint WmQuit = PInvoke.WM_APP + 3;
    private const nuint WatchdogTimerId = 1;

    // 콜백은 정적이어야 한다(UnmanagedCallersOnly) — 이 앱은 훅 스레드를 하나만 쓴다.
    private static readonly ConcurrentQueue<MouseHookEvent> Queue = new();
    private static volatile int _swallowEnabled;
    private static volatile int _swallowing;
    private static volatile RectI[] _swallowAreas = [];
    private static volatile int _uninstallRequested;
    private static HHOOK _hook;
    private static uint _hookThreadId;
    private static HWND _notifyWindow;
    private static uint _notifyMessage;

    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new();
    private long _installRequestedAt;

    /// <summary>훅이 지금 걸려 있는가.</summary>
    public static bool IsInstalled => !_hook.IsNull;

    /// <summary>보조 버튼 누름을 삼키고 있어 뗌을 기다리는가.</summary>
    public static bool IsSwallowing => _swallowing != 0;

    /// <param name="notifyWindow">큐에 이벤트를 넣은 뒤 알릴 창(메인 창).</param>
    /// <param name="notifyMessage">알림 메시지 번호.</param>
    public MouseHookThread(HWND notifyWindow, uint notifyMessage)
    {
        _notifyWindow = notifyWindow;
        _notifyMessage = notifyMessage;
        _thread = new Thread(Run) { IsBackground = true, Name = "Tessella.MouseHook" };
        _thread.Start();
        _ready.Wait();
    }

    public static bool TryDequeue(out MouseHookEvent e) => Queue.TryDequeue(out e);

    /// <summary>
    /// 훅을 건다(이미 걸려 있으면 설정만 바꾼다).
    /// </summary>
    /// <param name="swallowSecondary">보조 버튼을 삼킬 수 있는 끌기인가(구역 대상 창을 옮기는 중 — ZONE-01).</param>
    /// <param name="swallowAreas">보조 버튼을 삼킬 화면 영역(레이아웃이 있는 모니터). 그 밖에서는 그대로 전달한다.</param>
    public void Install(bool swallowSecondary, RectI[] swallowAreas)
    {
        _swallowAreas = swallowAreas;
        _swallowEnabled = swallowSecondary ? 1 : 0;
        _uninstallRequested = 0;
        _installRequestedAt = Stopwatch.GetTimestamp();
        PInvoke.PostThreadMessage(_hookThreadId, WmInstall, 0, 0);
    }

    /// <summary>훅을 풀어 달라고 한다. 삼키던 보조 버튼이 아직 눌려 있으면 뗌을 삼킨 뒤에 푼다.</summary>
    public void RequestUninstall()
    {
        _swallowEnabled = 0;
        _uninstallRequested = 1;
        PInvoke.PostThreadMessage(_hookThreadId, WmUninstall, 0, 0);
    }

    public void Dispose()
    {
        PInvoke.PostThreadMessage(_hookThreadId, WmQuit, 0, 0);
        _thread.Join(2000);
    }

    private void Run()
    {
        _hookThreadId = PInvoke.GetCurrentThreadId();
        // 스레드 메시지 큐를 만든다 — PostThreadMessage 가 실패하지 않게.
        PInvoke.PeekMessage(out _, HWND.Null, 0, 0, PEEK_MESSAGE_REMOVE_TYPE.PM_NOREMOVE);
        _ready.Set();

        while (PInvoke.GetMessage(out MSG msg, HWND.Null, 0, 0) > 0)
        {
            switch (msg.message)
            {
                case WmInstall:
                    InstallCore();
                    break;
                case WmUninstall:
                    TryUninstallCore();
                    break;
                case PInvoke.WM_TIMER when msg.wParam == WatchdogTimerId:
                    Watchdog();
                    break;
                case WmQuit:
                    UninstallCore();
                    return;
            }
        }
        UninstallCore();
    }

    private void InstallCore()
    {
        if (_hook.IsNull)
        {
            _hook = PInvoke.SetWindowsHookEx(WINDOWS_HOOK_ID.WH_MOUSE_LL, &Callback, PInvoke.GetModuleHandle((char*)null), 0);
            if (_hook.IsNull)
            {
                Log.Error($"SetWindowsHookEx(WH_MOUSE_LL) failed: {Marshal.GetLastPInvokeError()}");
                return;
            }
            double ms = Stopwatch.GetElapsedTime(_installRequestedAt).TotalMilliseconds;
            Log.Debug($"mouse hook installed ({ms:F1} ms after request)");
            // 끌기 끝 신호를 못 받는 경우와 삼키던 버튼의 뗌을 놓친 경우에 대비한 감시(docs/portable-design.md 3절).
            PInvoke.SetTimer(HWND.Null, WatchdogTimerId, 100, null);
        }
    }

    private void TryUninstallCore()
    {
        if (_uninstallRequested == 0) return;
        if (_swallowing != 0) return; // 삼킨 보조 버튼의 뗌을 기다린다.
        UninstallCore();
    }

    private void UninstallCore()
    {
        if (_hook.IsNull) return;
        PInvoke.KillTimer(HWND.Null, WatchdogTimerId);
        PInvoke.UnhookWindowsHookEx(_hook);
        _hook = default;
        _swallowing = 0;
        Log.Debug("mouse hook removed");
    }

    private void Watchdog()
    {
        // 삼키고 있는데 보조 버튼이 실제로는 떼어져 있다 — 뗌을 놓쳤다(화면 잠금 등). 더 기다리지 않는다.
        if (_swallowing != 0 && !Buttons.IsSecondaryDown())
        {
            _swallowing = 0;
            Log.Debug("mouse hook: secondary release was missed; stop swallowing");
        }
        if (_uninstallRequested != 0) TryUninstallCore();
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT Callback(int code, WPARAM wParam, LPARAM lParam)
    {
        if (code >= 0)
        {
            uint msg = (uint)wParam.Value;
            var info = (MSLLHOOKSTRUCT*)lParam.Value;
            // 저수준 훅은 버튼 바꿈(왼손잡이)이 이미 적용된 「논리」 버튼으로 받는다 — 보조 버튼은 늘 WM_RBUTTON*.
            // (GetAsyncKeyState 는 반대로 물리 버튼 기준이다 — Buttons. 2026-12-15 Sandbox 버튼 바꿈 실험으로 확인)
            bool secondaryDown = msg == PInvoke.WM_RBUTTONDOWN;
            bool secondaryUp = msg == PInvoke.WM_RBUTTONUP;
            bool primaryUp = msg == PInvoke.WM_LBUTTONUP;

            if (secondaryDown && _swallowEnabled != 0 && InAreas(info->pt.X, info->pt.Y))
            {
                _swallowing = 1;
                Post(MouseHookEventKind.SecondaryDown, info->pt.X, info->pt.Y);
                return (LRESULT)1;
            }
            if (secondaryUp && _swallowing != 0)
            {
                _swallowing = 0;
                Post(MouseHookEventKind.SecondaryUp, info->pt.X, info->pt.Y);
                if (_uninstallRequested != 0) PInvoke.PostThreadMessage(_hookThreadId, WmUninstall, 0, 0);
                return (LRESULT)1;
            }
            if (primaryUp)
            {
                Post(MouseHookEventKind.PrimaryUp, info->pt.X, info->pt.Y);
            }
        }
        return PInvoke.CallNextHookEx(HHOOK.Null, code, wParam, lParam);
    }

    private static bool InAreas(int x, int y)
    {
        RectI[] areas = _swallowAreas;
        foreach (var a in areas)
            if (a.Contains(x, y)) return true;
        return false;
    }

    private static void Post(MouseHookEventKind kind, int x, int y)
    {
        Queue.Enqueue(new MouseHookEvent(kind, x, y, Stopwatch.GetTimestamp()));
        PInvoke.PostMessage(_notifyWindow, _notifyMessage, 0, 0);
    }
}

/// <summary>
/// 마우스 버튼 상태. 왼손잡이 설정(버튼 바꿈)에서는 주 버튼이 오른쪽, 보조 버튼이 왼쪽이다(ZONE-01 보완 규칙).
/// GetAsyncKeyState 는 물리 버튼 상태를 돌려준다(Microsoft 문서) — 그래서 바꿈 설정을 보고 고른다.
/// </summary>
internal static class Buttons
{
    private const int VkLButton = 0x01;
    private const int VkRButton = 0x02;
    private static volatile int _swapped = -1;

    /// <summary>버튼을 바꿔 쓰는가. 설정 변경(WM_SETTINGCHANGE) 때 <see cref="Refresh"/> 로 다시 읽는다.</summary>
    public static bool Swapped
    {
        get
        {
            int s = _swapped;
            if (s < 0) { Refresh(); s = _swapped; }
            return s != 0;
        }
    }

    public static void Refresh() => _swapped = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_SWAPBUTTON) != 0 ? 1 : 0;

    public static bool IsPrimaryDown() => IsDown(Swapped ? VkRButton : VkLButton);

    public static bool IsSecondaryDown() => IsDown(Swapped ? VkLButton : VkRButton);

    private static bool IsDown(int vk) => (PInvoke.GetAsyncKeyState(vk) & 0x8000) != 0;
}
