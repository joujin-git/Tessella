// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Tessella.Core.Logging;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Accessibility;

namespace Tessella.Core.Hooks;

/// <summary>WinEvent 를 받는 쪽(App). 모두 메인 스레드에서 불린다.</summary>
internal interface IWinEventSink
{
    /// <param name="eventTime">이벤트가 생긴 시각(GetTickCount 밀리초).</param>
    void OnMoveSizeStart(HWND hwnd, uint eventTime);
    void OnMoveSizeEnd(HWND hwnd);
    void OnWindowCreated(HWND hwnd);
    void OnWindowShown(HWND hwnd);
    void OnWindowDestroyed(HWND hwnd);
}

/// <summary>
/// out-of-context WinEvent 훅(CLAUDE.md 포터블 규칙 5 — DLL 인젝션 없음). 훅을 건 스레드(메인)의 메시지 루프로 이벤트가 온다.
/// 창 끌기 시작·끝(MAG·ZONE)과 창 생성·표시·소멸(MEM-01)만 받는다. 끄는 중 위치는 타이머로 읽는다(LOCATIONCHANGE 는 안 건다).
/// </summary>
internal static unsafe class WinEventHub
{
    private const uint EventSystemMoveSizeStart = 0x000A;
    private const uint EventSystemMoveSizeEnd = 0x000B;
    private const uint EventObjectCreate = 0x8000;
    private const uint EventObjectShow = 0x8002;
    private const uint EventObjectDestroy = 0x8001;
    private const uint WineventOutOfContext = 0x0000;
    private const uint WineventSkipOwnProcess = 0x0002;
    private const int ObjIdWindow = 0;
    private const int ChildIdSelf = 0;

    private static IWinEventSink? _sink;
    private static readonly List<HWINEVENTHOOK> Hooks = [];

    public static bool Start(IWinEventSink sink)
    {
        _sink = sink;
        bool ok = Add(EventSystemMoveSizeStart, EventSystemMoveSizeEnd);
        ok &= Add(EventObjectCreate, EventObjectShow);
        return ok;
    }

    private static bool Add(uint min, uint max)
    {
        HWINEVENTHOOK hook = PInvoke.SetWinEventHook(min, max, default(Windows.Win32.Foundation.HMODULE), &Callback, 0, 0, WineventOutOfContext | WineventSkipOwnProcess);
        if (hook.IsNull)
        {
            Log.Error($"SetWinEventHook 0x{min:X}-0x{max:X} failed");
            return false;
        }
        Hooks.Add(hook);
        return true;
    }

    public static void Stop()
    {
        foreach (var h in Hooks) PInvoke.UnhookWinEvent(h);
        Hooks.Clear();
        _sink = null;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void Callback(HWINEVENTHOOK hook, uint evt, HWND hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (hwnd.IsNull || idObject != ObjIdWindow || idChild != ChildIdSelf) return;
        IWinEventSink? sink = _sink;
        if (sink is null) return;
        try
        {
            switch (evt)
            {
                case EventSystemMoveSizeStart: sink.OnMoveSizeStart(hwnd, time); break;
                case EventSystemMoveSizeEnd: sink.OnMoveSizeEnd(hwnd); break;
                case EventObjectCreate: sink.OnWindowCreated(hwnd); break;
                case EventObjectShow: sink.OnWindowShown(hwnd); break;
                case EventObjectDestroy: sink.OnWindowDestroyed(hwnd); break;
            }
        }
        catch (Exception ex)
        {
            // 네이티브 콜백 경계 — 예외가 넘어가면 프로세스가 끝난다.
            Log.Error($"WinEvent 0x{evt:X} handler failed: {ex}");
        }
    }
}
