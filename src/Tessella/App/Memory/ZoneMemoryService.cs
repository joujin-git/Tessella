// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using Tessella.App.Config;
using Tessella.App.State;
using Tessella.App.Targeting;
using Tessella.App.Zones;
using Tessella.Core.Displays;
using Tessella.Core.Geometry;
using Tessella.Core.Hooks;
using Tessella.Core.Logging;
using Tessella.Core.Windowing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Tessella.App.Memory;

/// <summary>
/// 앱별 구역 기억(MEM-01). 창을 구역에 맞추면 그 앱의 마지막 구역을 기억하고, 그 앱의 새 창이 처음 보일 때 그 구역에 놓는다.
/// <list type="bullet">
/// <item>「새 창」은 Tessella 가 떠 있는 동안 만들어져 처음 보이는 창이다 [T] — 트레이로 숨었다 다시 보이는 창은 아니다.</item>
/// <item>마우스 버튼을 누른 채 끄는 동안 생긴 창(탭을 끌어내 만든 창)은 건너뛴다. 최대화로 열린 창도 그대로 둔다.</item>
/// <item>앱이 자기 위치를 되살려도 구역이 이긴다 — 창이 보인 뒤 잠깐 기다렸다가 옮기고, 한 번 더 확인한다.</item>
/// <item>기억은 창을 마우스로 끌어 구역 밖에 놓았을 때만 지운다.</item>
/// </list>
/// </summary>
internal sealed unsafe class ZoneMemoryService
{
    public const nuint TimerPending = 201;
    private const uint PendingTickMs = 50;
    private const double PlaceDelayMs = 150;
    private const double CreatedTtlMs = 60_000;
    private const double CloakedWaitMs = 3000;

    private readonly StateStore _state;
    private readonly Func<Settings> _settings;
    private readonly Func<bool> _paused;
    private readonly Func<bool> _dragging;
    private readonly Action<nuint, uint> _startTimer;
    private readonly Action<nuint> _stopTimer;
    private readonly Action<HWND, RectI> _place;

    /// <summary>만들어졌지만 아직 보이지 않은 창 → (만든 시각, 그때 마우스 버튼이 눌려 있었나).</summary>
    private readonly Dictionary<nint, (long Created, bool ButtonDown)> _created = [];
    private readonly List<(HWND Hwnd, long ShownAt)> _pending = [];

    public ZoneMemoryService(StateStore state, Func<Settings> settings, Func<bool> paused, Func<bool> dragging,
        Action<nuint, uint> startTimer, Action<nuint> stopTimer, Action<HWND, RectI> place)
    {
        _state = state;
        _settings = settings;
        _paused = paused;
        _dragging = dragging;
        _startTimer = startTimer;
        _stopTimer = stopTimer;
        _place = place;
    }

    private Dictionary<string, ZoneMemoryEntry> Memory => _state.State.ZoneMemory;

    public void Remember(WindowFacts window, MonitorInfo monitor, string layout, int zone)
    {
        if (_paused()) return;
        string key = window.AppKey;
        if (key.Length == 0) return;
        if (Memory.TryGetValue(key, out var e) && e.Monitor == monitor.DeviceId && e.Layout == layout && e.Zone == zone) return;
        Memory[key] = new ZoneMemoryEntry { Monitor = monitor.DeviceId, Layout = layout, Zone = zone };
        _state.Save();
        Log.Info($"zone memory: {key} → {monitor.DeviceName} \"{layout}\" #{zone}");
    }

    public void Forget(WindowFacts window)
    {
        if (_paused()) return;
        string key = window.AppKey;
        if (key.Length == 0 || !Memory.Remove(key)) return;
        _state.Save();
        Log.Info($"zone memory: forgot {key}");
    }

    public void OnWindowCreated(HWND hwnd)
    {
        if (Memory.Count == 0) return;
        // 최상위 창만. 자식 창 생성 신호는 아주 많으니 가볍게 거른다.
        if ((Win32Window.GetStyle(hwnd) & WINDOW_STYLE.WS_CHILD) != 0) return;
        bool buttonDown = Buttons.IsPrimaryDown() || _dragging();
        _created[(nint)hwnd.Value] = (Stopwatch.GetTimestamp(), buttonDown);
        if (_created.Count > 2048) Purge();
    }

    public void OnWindowShown(HWND hwnd)
    {
        if (!_created.Remove((nint)hwnd.Value, out var info)) return; // 처음 보이는 것만(트레이에서 다시 보이는 창 제외)
        if (_paused()) return;
        if (info.ButtonDown || Buttons.IsPrimaryDown() || _dragging())
        {
            Log.Debug($"new window {Win32Window.FormatHandle(hwnd)} appeared during a drag — left where it is");
            return;
        }
        _pending.Add((hwnd, Stopwatch.GetTimestamp()));
        _startTimer(TimerPending, PendingTickMs);
    }

    public void OnWindowDestroyed(HWND hwnd)
    {
        _created.Remove((nint)hwnd.Value);
        _pending.RemoveAll(p => p.Hwnd == hwnd);
    }

    public void OnPendingTimer()
    {
        for (int i = _pending.Count - 1; i >= 0; i--)
        {
            var (hwnd, shownAt) = _pending[i];
            if (Stopwatch.GetElapsedTime(shownAt).TotalMilliseconds < PlaceDelayMs) continue;
            _pending.RemoveAt(i);
            // 스토어 앱 창은 보인 뒤 한동안 가려져(cloaked) 있다가 드러난다 — 드러날 때까지 잠깐 더 기다린다(2026-12-15 리뷰).
            if (TryPlace(hwnd) == PlaceResult.Retry && Stopwatch.GetElapsedTime(shownAt).TotalMilliseconds < CloakedWaitMs)
                _pending.Add((hwnd, shownAt));
        }
        if (_pending.Count == 0) _stopTimer(TimerPending);
    }

    private enum PlaceResult
    {
        Done,
        Retry,
    }

    private PlaceResult TryPlace(HWND hwnd)
    {
        if (!PInvoke.IsWindow(hwnd) || _paused()) return PlaceResult.Done;
        Settings s = _settings();
        WindowFacts f = WindowFactsReader.Read(hwnd);
        if (f.Cloaked && f.Visible) return PlaceResult.Retry;
        if (!f.Visible || f.Minimized || f.Maximized) return PlaceResult.Done; // 최대화로 열린 창은 그대로(MEM-01 12-15 결정)
        // 다른 창에 딸린 창(속성 창·보조 창)은 앱의 새 창이 아니다 — 끌기와 달리 「Windows 끌기 신호」라는 근거가 없어 더 좁게 본다 [T].
        if (f.HasOwner) return PlaceResult.Done;
        if (!WindowRules.IsZoneTarget(f, s.Excluded)) return PlaceResult.Done;
        if (!Memory.TryGetValue(f.AppKey, out var entry)) return PlaceResult.Done;

        RectI? target = Resolve(entry, s, MonitorReader.ReadAll());
        if (target is null)
        {
            Log.Debug($"zone memory: {f.AppKey} remembered zone is not available now — skipped");
            return PlaceResult.Done;
        }
        Log.Info($"zone memory: new {f.Describe()} → {target}");
        _place(hwnd, target.Value);
        return PlaceResult.Done;
    }

    /// <summary>기억한 모니터·레이아웃·구역이 지금 있으면 그 구역 사각형. 없으면 null(앱이 정한 위치 그대로 — MEM-01 보완 규칙). 순수 함수 — 단위 테스트 대상.</summary>
    internal static RectI? Resolve(ZoneMemoryEntry entry, Settings s, IReadOnlyList<MonitorInfo> monitors)
    {
        foreach (var m in monitors)
        {
            if (!string.Equals(m.DeviceId, entry.Monitor, StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var layout in s.LayoutsFor(m))
            {
                if (!string.Equals(layout.Name, entry.Layout, StringComparison.OrdinalIgnoreCase)) continue;
                if (entry.Zone < 0 || entry.Zone >= layout.Zones.Count) return null;
                return ZoneGeometry.ToPixels(layout, m.WorkArea)[entry.Zone];
            }
            return null;
        }
        return null;
    }

    private void Purge()
    {
        long now = Stopwatch.GetTimestamp();
        foreach (var kv in _created.ToArray())
            if (Stopwatch.GetElapsedTime(kv.Value.Created, now).TotalMilliseconds > CreatedTtlMs) _created.Remove(kv.Key);
    }
}
