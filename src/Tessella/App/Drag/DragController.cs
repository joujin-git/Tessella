// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using Tessella.App.Config;
using Tessella.App.Magnet;
using Tessella.App.Overlay;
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

namespace Tessella.App.Drag;

/// <summary>끌기 처리기가 앱에 바라는 것.</summary>
internal interface IDragHost
{
    Settings Settings { get; }
    bool Paused { get; }
    void StartTimer(nuint id, uint milliseconds);
    void StopTimer(nuint id);

    /// <summary>관리자 권한 창이라 건너뛰었음을 트레이로 알린다(docs/portable-design.md 4절).</summary>
    void NotifyUncontrollable();

    /// <summary>창을 구역에 놓았다(MEM-01 기억).</summary>
    void OnPlacedInZone(WindowFacts window, MonitorInfo monitor, string layoutName, int zone);

    /// <summary>창을 마우스로 끌어 구역 밖에 놓았다(MEM-01 기억 지우기).</summary>
    void OnDroppedOutsideZone(WindowFacts window);
}

/// <summary>
/// 창 끌기 한 번을 처리한다 — 자석 흡착(MAG-01·02·03)과 구역(ZONE-01, VIS-02).
/// <list type="number">
/// <item>시작 신호: 마우스로 끄는가(주 버튼이 눌려 있는가 — 키보드 이동은 관여하지 않음), 대상 창인가(CFG-01·02), 이동인지 크기 조절인지 본다.
/// 대상이면 붙을 후보와 모니터를 한 번 모아 두고, 마우스 훅을 건다.</item>
/// <item>끄는 동안(16ms 타이머): 붙을 자리를 테두리로 미리 보이거나, 구역 표시 중이면 구역을 그린다.</item>
/// <item>끝 신호: 잠깐 기다렸다가(Windows 스냅·창 내용 표시 끔 처리가 끝나게) 붙이거나 구역에 맞춘다.</item>
/// </list>
/// 모두 메인 스레드에서 돈다.
/// </summary>
internal sealed class DragController : IDisposable
{
    public const nuint TimerTick = 101;
    public const nuint TimerDrop = 102;
    public const nuint TimerReadjust = 103;
    public const nuint TimerIndicator = 104;

    private const uint TickMs = 16;
    private const uint DropDelayMs = 60;
    private const uint ReadjustDelayMs = 250;
    private const uint IndicatorMs = 1200;
    private const int HitTestTimeoutMs = 50;
    private const long MissedEndGraceMs = 600;

    private readonly IDragHost _host;
    private readonly MouseHookThread _hook;
    private readonly PreviewOverlay _preview = new();
    private readonly ZoneOverlay _zones = new();

    private Session? _session;
    private Drop? _drop;
    private Readjust? _readjust;

    public DragController(IDragHost host, MouseHookThread hook)
    {
        _host = host;
        _hook = hook;
    }

    /// <summary>끌기 처리 중인가(설정 다시 읽기를 미룬다).</summary>
    public bool IsBusy => _session is not null || _drop is not null;

    private sealed class Session
    {
        public required HWND Hwnd;
        public required WindowFacts Facts;
        public required Settings Settings;
        public required bool ZoneEligible;
        public required (DragKind Kind, Edges Edges) Guess;
        public (DragKind Kind, Edges Edges) Current;
        public required RectI StartFrame;
        public required int StartCursorX;
        public required int StartCursorY;
        public required bool StartedMaximized;
        public required bool FullDrag;
        public required IReadOnlyList<MonitorInfo> Monitors;
        public required List<SnapWindow> Candidates;
        public required IReadOnlyList<RectI> WorkAreas;
        public required long StartedAt;
        public long PrimaryUpSince;
        public RectI LastFrame;

        // 구역 상태 (ZONE-01)
        public bool ZonesOn;
        public int LayoutIndex;
        public MonitorInfo? ZoneMonitor;
        public IReadOnlyList<CompiledLayout> ZoneLayouts = [];
        public RectI[] ZoneRects = [];
        public int Highlight = -1;
        public bool IndicatorVisible;
    }

    private sealed class Drop
    {
        public required Session Session;
        public required RectI FrameAtEnd;
        public required int CursorX;
        public required int CursorY;
    }

    private sealed class Readjust
    {
        public required HWND Hwnd;
        public required RectI Target;
        public required int AttemptsLeft;
    }

    // ---------------------------------------------------------------- 시작

    /// <param name="eventTime">WinEvent 시각(GetTickCount 밀리초) — 신호부터 훅이 걸릴 때까지의 틈을 잰다.</param>
    public void OnMoveSizeStart(HWND hwnd, uint eventTime)
    {
        if (_session is not null) EndSession("new drag started", apply: false);
        if (_host.Paused) return;

        Settings s = _host.Settings;
        WindowFacts facts = WindowFactsReader.Read(hwnd);
        TargetVerdict verdict = WindowRules.CheckMoveTarget(facts, s.Excluded);
        if (verdict != TargetVerdict.Target)
        {
            // 관리자 권한 창을 먼저 본다 — 그 창이 앞에 있으면 Windows 가 일반 권한 프로그램에 마우스 버튼 상태를 숨겨서(UIPI)
            // 아래 버튼 확인이 늘 「키보드 이동」으로 나온다(2026-12-15 실험). 건너뛴 사실은 트레이로 알린다(docs/portable-design.md 4절).
            Log.Debug($"drag start {facts.Describe()}: not a target ({verdict})");
            if (verdict == TargetVerdict.NotControllable) _host.NotifyUncontrollable();
            return;
        }

        // 키보드 이동(Alt+Space)에는 관여하지 않는다 — 끌기가 시작될 때 주 버튼이 눌려 있는지로 구분한다(MAG-01 「마우스로 끌 때만」).
        if (!Buttons.IsPrimaryDown())
        {
            Log.Debug($"drag start {Win32Window.FormatHandle(hwnd)}: primary button is up (keyboard move/size) — ignored");
            return;
        }

        long started = Stopwatch.GetTimestamp();
        PInvoke.GetCursorPos(out System.Drawing.Point cursor);
        IReadOnlyList<MonitorInfo> monitors = MonitorReader.ReadAll();
        MonitorInfo? mon = MonitorAt(monitors, cursor.X, cursor.Y);
        double scale = mon?.Scale ?? 1.0;

        // 마우스 훅은 끄는 동안에만, 그것도 오른쪽 버튼을 삼킬 일이 있을 때만 건다(docs/portable-design.md 3절 — 전역 훅이 걸린 시간을 줄인다).
        // 삼킬 일: 구역 대상 창을 옮기고, 레이아웃이 있는 모니터가 있을 때(ZONE-01). 놓치는 틈을 줄이려고 다른 준비보다 먼저 건다.
        bool zoneEligible = WindowRules.IsZoneTarget(facts, s.Excluded);
        RectI[] areas = [.. monitors.Where(m => s.LayoutsFor(m).Count > 0).Select(m => m.Bounds)];
        bool hooked = zoneEligible && areas.Length > 0;
        if (hooked) _hook.Install(true, areas, eventTime);

        try
        {
            var guess = HitTest(hwnd, cursor.X, cursor.Y);
            if (guess.Kind == DragKind.Unknown)
                guess = DragInference.FromGeometry(facts.Frame, cursor.X, cursor.Y, scale, facts.IsResizable);
            bool swallow = hooked && guess.Kind != DragKind.Resize;
            if (hooked && !swallow) MouseHookThread.SetSwallow(false); // 크기 조절 중 오른쪽 버튼은 그대로 전달(ZONE-01)

            long collectStarted = Stopwatch.GetTimestamp();
            List<SnapWindow> candidates = CollectCandidates(hwnd, s);
            double collectMs = Stopwatch.GetElapsedTime(collectStarted).TotalMilliseconds;

            var session = new Session
            {
                Hwnd = hwnd,
                Facts = facts,
                Settings = s,
                ZoneEligible = hooked,
                Guess = guess,
                Current = guess,
                StartFrame = facts.Frame,
                StartCursorX = cursor.X,
                StartCursorY = cursor.Y,
                StartedMaximized = facts.Maximized,
                FullDrag = SystemSnap.IsDragFullWindows(),
                Monitors = monitors,
                Candidates = candidates,
                WorkAreas = [.. monitors.Select(m => m.WorkArea)],
                StartedAt = started,
                LastFrame = facts.Frame,
            };
            _session = session;
            _host.StartTimer(TimerTick, TickMs);

            Log.Info($"drag start {facts.Describe()} kind={guess.Kind} edges={guess.Edges} zones={(swallow ? "yes" : "no")} maximized={facts.Maximized} candidates={candidates.Count} ({collectMs:F1} ms)");
        }
        catch (Exception ex)
        {
            // 훅을 건 채 세션 없이 끝나면 레이아웃 모니터 전체에서 오른쪽 클릭이 사라진다 — 반드시 푼다.
            if (hooked) _hook.RequestUninstall();
            _session = null;
            Log.Error($"drag start failed: {ex}");
        }
    }
    private static (DragKind Kind, Edges Edges) HitTest(HWND hwnd, int x, int y)
    {
        // 적중 판정은 Per-Monitor 인식 창에만 묻는다 — 그 밖의 창은 좌표가 가상화되어 결과를 믿기 어렵다.
        var ctx = PInvoke.GetWindowDpiAwarenessContext(hwnd);
        if (PInvoke.GetAwarenessFromDpiAwarenessContext(ctx) != Windows.Win32.UI.HiDpi.DPI_AWARENESS.DPI_AWARENESS_PER_MONITOR_AWARE)
            return (DragKind.Unknown, Edges.None);
        nint lParam = (nint)(((y & 0xFFFF) << 16) | (x & 0xFFFF));
        nuint result;
        LRESULT ok;
        unsafe
        {
            ok = PInvoke.SendMessageTimeout(hwnd, PInvoke.WM_NCHITTEST, 0, lParam,
                SEND_MESSAGE_TIMEOUT_FLAGS.SMTO_ABORTIFHUNG | SEND_MESSAGE_TIMEOUT_FLAGS.SMTO_BLOCK, HitTestTimeoutMs, &result);
        }
        if (ok == 0) return (DragKind.Unknown, Edges.None);
        return DragInference.FromHitTest((int)(nint)result);
    }

    /// <summary>붙을 후보 모으기 — z-순서대로 보며 보이는 부분을 계산한다(MAG-01 「보이는 창만」).</summary>
    private static List<SnapWindow> CollectCandidates(HWND moving, Settings s)
    {
        var list = new List<(RectI, bool, bool)>();
        foreach (HWND h in WindowEnumerator.TopLevelZOrder())
        {
            if (h == moving) continue;
            if (!PInvoke.IsWindowVisible(h)) continue;
            WindowFacts f = WindowFactsReader.Read(h);
            bool candidate = WindowRules.CheckSnapCandidate(f, s.Excluded) == TargetVerdict.Target;
            bool occluder = WindowRules.IsOccluder(f);
            if (candidate || occluder) list.Add((f.Frame, candidate, occluder));
        }
        return SnapEngine.BuildCandidates(list);
    }

    // ---------------------------------------------------------------- 끄는 동안

    public void OnTick()
    {
        Session? s = _session;
        if (s is null)
        {
            _host.StopTimer(TimerTick);
            return;
        }
        if (!PInvoke.IsWindow(s.Hwnd))
        {
            EndSession("window gone", apply: false);
            return;
        }
        // 끌기 끝 신호를 못 받는 경우(끄는 중 화면 잠금·UAC 화면 등) — 주 버튼이 떼어진 채 한동안 지나면 정리한다(3절).
        if (!Buttons.IsPrimaryDown())
        {
            if (s.PrimaryUpSince == 0) s.PrimaryUpSince = Stopwatch.GetTimestamp();
            else if (Stopwatch.GetElapsedTime(s.PrimaryUpSince).TotalMilliseconds > MissedEndGraceMs)
            {
                EndSession("drag end signal missed", apply: false);
                return;
            }
        }
        else s.PrimaryUpSince = 0;

        PInvoke.GetCursorPos(out System.Drawing.Point c);
        RectI frame = s.FullDrag
            ? Win32Window.GetFrameBounds(s.Hwnd)
            : DragInference.Project(s.StartFrame, s.Current.Kind == DragKind.Unknown ? DragKind.Move : s.Current.Kind, s.Current.Edges, c.X - s.StartCursorX, c.Y - s.StartCursorY);
        if (s.FullDrag) s.Current = DragInference.Refine(s.Guess, s.StartFrame, frame, s.StartedMaximized);
        // 크기 조절로 판명되면 그 뒤 오른쪽 버튼은 앱에 그대로 보낸다(ZONE-01 「옮길 때만」).
        if (s.ZoneEligible && s.Current.Kind == DragKind.Resize) MouseHookThread.SetSwallow(false);
        s.LastFrame = frame;

        MonitorInfo? mon = MonitorAt(s.Monitors, c.X, c.Y);
        if (s.ZonesOn)
        {
            UpdateZones(s, mon, c.X, c.Y);
            _preview.Hide();
            return;
        }

        UpdatePreview(s, frame, mon, c.X, c.Y);
    }

    private void UpdatePreview(Session s, RectI frame, MonitorInfo? mon, int cx, int cy)
    {
        if (s.Current.Kind == DragKind.Unknown || frame == s.StartFrame)
        {
            _preview.Hide();
            return;
        }
        // 커서가 Windows 스냅이 동작할 화면 끝에 닿은 동안에는 미리보기를 숨긴다(MAG-01).
        if (s.Current.Kind == DragKind.Move && SystemSnap.IsEdgeSnapActive() && SystemSnap.IsAtSnapEdge(cx, cy, s.Monitors))
        {
            _preview.Hide();
            return;
        }
        SnapResult r = ComputeSnap(s, frame, mon);
        if (r.HasSnap && r.Rect != frame) _preview.Show(r.Rect, s.Settings, ScaleFor(s.Monitors, r.Rect));
        else if (r.HasSnap) _preview.Show(r.Rect, s.Settings, ScaleFor(s.Monitors, r.Rect));
        else _preview.Hide();
    }

    private static SnapResult ComputeSnap(Session s, RectI frame, MonitorInfo? mon)
    {
        double scale = ScaleFor(s.Monitors, frame, mon);
        int distance = (int)Math.Round(s.Settings.SnapDistance * scale);
        return s.Current.Kind == DragKind.Resize
            ? SnapEngine.SnapResize(frame, s.Current.Edges, s.WorkAreas, s.Candidates, distance)
            : SnapEngine.SnapMove(frame, s.WorkAreas, s.Candidates, distance);
    }

    private void UpdateZones(Session s, MonitorInfo? mon, int cx, int cy)
    {
        if (mon is null)
        {
            _zones.Hide();
            return;
        }
        // 다른 모니터로 넘어가면 그 모니터의 1번 레이아웃을 보인다(ZONE-01 12-15 확인).
        if (s.ZoneMonitor is null || s.ZoneMonitor.Handle != mon.Handle)
        {
            s.ZoneMonitor = mon;
            s.ZoneLayouts = s.Settings.LayoutsFor(mon);
            s.LayoutIndex = 0;
            s.ZoneRects = s.ZoneLayouts.Count > 0 ? ZoneGeometry.ToPixels(s.ZoneLayouts[0], mon.WorkArea) : [];
        }
        if (s.ZoneLayouts.Count == 0)
        {
            _zones.Hide();
            return;
        }
        s.Highlight = ZoneGeometry.ZoneAt(s.ZoneRects, cx, cy);
        _zones.Show(mon.WorkArea, s.ZoneRects, s.Highlight, s.LayoutIndex, s.ZoneLayouts.Count, s.IndicatorVisible, s.Settings, mon.Scale);
    }

    /// <summary>훅 스레드가 보낸 마우스 이벤트(보조 버튼 누름 등).</summary>
    public void OnMouseHookEvent(MouseHookEvent e)
    {
        Session? s = _session;
        if (e.Kind != MouseHookEventKind.SecondaryDown || s is null) return;
        // 오른쪽 버튼을 누르는 순간의 창 상태로 대상인지 본다(최대화 창을 끌어 내리는 중 — MAG-01 [T]).
        if (!s.ZoneEligible || s.Current.Kind == DragKind.Resize || PInvoke.IsZoomed(s.Hwnd))
        {
            Log.Debug("secondary button during drag: not a zone drag");
            return;
        }
        MonitorInfo? mon = MonitorAt(s.Monitors, e.X, e.Y);
        if (mon is null) return;
        if (s.ZoneMonitor is null || s.ZoneMonitor.Handle != mon.Handle)
        {
            s.ZoneMonitor = mon;
            s.ZoneLayouts = s.Settings.LayoutsFor(mon);
            s.LayoutIndex = -1;
        }
        if (s.ZoneLayouts.Count == 0) return;

        // 1 → 2 → … → 끔 순서(ZONE-01).
        if (!s.ZonesOn)
        {
            s.ZonesOn = true;
            s.LayoutIndex = 0;
        }
        else if (s.LayoutIndex + 1 < s.ZoneLayouts.Count)
        {
            s.LayoutIndex++;
        }
        else
        {
            s.ZonesOn = false;
            s.LayoutIndex = -1;
        }

        if (s.ZonesOn)
        {
            s.ZoneRects = ZoneGeometry.ToPixels(s.ZoneLayouts[s.LayoutIndex], mon.WorkArea);
            s.IndicatorVisible = true;
            _host.StartTimer(TimerIndicator, IndicatorMs);
            Log.Info($"zones: layout {s.LayoutIndex + 1}/{s.ZoneLayouts.Count} \"{s.ZoneLayouts[s.LayoutIndex].Name}\" on {mon.DeviceName}");
            _preview.Hide();
            UpdateZones(s, mon, e.X, e.Y);
        }
        else
        {
            Log.Info("zones: off (back to magnet)");
            _zones.Hide();
        }
    }

    public void OnIndicatorTimer()
    {
        _host.StopTimer(TimerIndicator);
        Session? s = _session;
        if (s is null || !s.IndicatorVisible) return;
        s.IndicatorVisible = false;
        if (s.ZonesOn && s.ZoneMonitor is not null && s.ZoneLayouts.Count > 0)
            _zones.Show(s.ZoneMonitor.WorkArea, s.ZoneRects, s.Highlight, s.LayoutIndex, s.ZoneLayouts.Count, false, s.Settings, s.ZoneMonitor.Scale);
    }

    // ---------------------------------------------------------------- 끝

    public void OnMoveSizeEnd(HWND hwnd)
    {
        Session? s = _session;
        if (s is null || s.Hwnd != hwnd) return;
        PInvoke.GetCursorPos(out System.Drawing.Point c);
        _drop = new Drop { Session = s, FrameAtEnd = Win32Window.GetFrameBounds(hwnd), CursorX = c.X, CursorY = c.Y };
        EndSession("drag end", apply: true);
        // Windows 스냅·창 내용 표시 끔의 마지막 이동이 끝나기를 잠깐 기다린다.
        _host.StartTimer(TimerDrop, DropDelayMs);
    }

    private void EndSession(string reason, bool apply)
    {
        Session? s = _session;
        _session = null;
        _host.StopTimer(TimerTick);
        _host.StopTimer(TimerIndicator);
        // 숨기고 그림판도 놓는다 — 모니터 크기 그림판(≈ 20MB)을 끌기 사이에 붙잡지 않는다.
        _preview.Trim();
        _zones.Trim();
        // 삼키던 보조 버튼이 아직 눌려 있으면 훅 스레드가 뗌까지 삼킨 뒤에 푼다(ZONE-01).
        _hook.RequestUninstall();
        if (s is not null)
        {
            double ms = Stopwatch.GetElapsedTime(s.StartedAt).TotalMilliseconds;
            // GDI 객체 수 — 오래 써도 새는 것이 없는지 보려고 적는다(2026-12-15 반복 시험).
            uint gdi = PInvoke.GetGuiResources(PInvoke.GetCurrentProcess(), Windows.Win32.System.Threading.GET_GUI_RESOURCES_FLAGS.GR_GDIOBJECTS);
            Log.Debug($"drag {reason} after {ms:F0} ms (gdi objects {gdi}, managed heap {GC.GetTotalMemory(false) / 1024} KB, gen0 collections {GC.CollectionCount(0)})");
        }
        if (!apply) _drop = null;
        // 끌기마다 작은 쓰레기(창 정보 문자열 등 약 50KB)가 생기는데 NativeAOT GC 는 처음 수거 기준이 커서 한참 수거하지 않는다 —
        // 상주 메모리가 그만큼 커진다(2026-12-15 반복 시험: 96회 동안 수거 0번). 끌기가 끝난 조용한 때 힙이 8MB 를 넘으면 수거한다(1~2ms).
        if (GC.GetTotalMemory(false) > 8L * 1024 * 1024) GC.Collect();
    }

    public void OnDropTimer()
    {
        _host.StopTimer(TimerDrop);
        Drop? d = _drop;
        _drop = null;
        if (d is null) return;
        Session s = d.Session;
        HWND hwnd = s.Hwnd;
        if (!PInvoke.IsWindow(hwnd)) return;

        WindowFacts facts = s.Facts;

        // 구역 표시 중이면 Tessella 가 우선이다(ZONE-01) — Windows 스냅이 함께 일어나도 구역에 놓는다. 화면 위쪽 끝에 놓아 Windows 가
        // 최대화했어도 원래 크기로 되돌린 뒤 구역에 맞춘다(2026-12-15 리뷰 — 처음 코드는 최대화 검사가 먼저라 Windows 가 이겼다).
        if (s.ZonesOn && s.ZoneMonitor is not null && s.ZoneLayouts.Count > 0 && s.LayoutIndex >= 0 && !PInvoke.IsIconic(hwnd))
        {
            int zone = ZoneGeometry.ZoneAt(s.ZoneRects, d.CursorX, d.CursorY);
            if (zone >= 0)
            {
                RectI target = s.ZoneRects[zone];
                if (PInvoke.IsZoomed(hwnd)) PInvoke.ShowWindowAsync(hwnd, SHOW_WINDOW_CMD.SW_RESTORE);
                Log.Info($"drop: zone {zone} of \"{s.ZoneLayouts[s.LayoutIndex].Name}\" → {target}");
                Apply(hwnd, Win32Window.GetFrameBounds(hwnd), target, resize: true);
                _host.OnPlacedInZone(facts, s.ZoneMonitor, s.ZoneLayouts[s.LayoutIndex].Name, zone);
                return;
            }
            Log.Info("drop: zones on but cursor outside every zone — magnet");
        }

        // 놓는 순간의 창 상태로 다시 본다(최대화 창 끌기 — MAG-01 [T]).
        if (PInvoke.IsZoomed(hwnd) || PInvoke.IsIconic(hwnd))
        {
            Log.Info("drop: window is maximized/minimized — left as is");
            return;
        }
        RectI frame = Win32Window.GetFrameBounds(hwnd);

        // Windows 가 스냅한 창은 건드리지 않는다(MAG-01). 놓은 뒤 Windows 가 창을 옮겼거나(끝 신호 뒤 변화) 스냅 상태면 물러난다.
        bool arranged = PInvoke.IsWindowArranged(hwnd);
        if (arranged || (frame != d.FrameAtEnd && SystemSnap.IsArrangingEnabled()))
        {
            Log.Info($"drop: Windows Snap arranged the window (arranged={arranged}) — left as is");
            // 끌어서 Windows 스냅으로 놓은 것도 구역 밖에 놓은 것이다(MEM-01). 클릭만 한 스냅 창은 기억을 지우지 않는다.
            if (frame != s.StartFrame) _host.OnDroppedOutsideZone(facts);
            return;
        }

        var kind = DragInference.Refine(s.Guess, s.StartFrame, frame, s.StartedMaximized);
        bool moved = frame != s.StartFrame;
        if (!moved)
        {
            // 클릭만 했거나 Esc 로 취소해 제자리로 돌아갔다 — 붙이지 않는다(MAG-01 「실제로 움직였을 때만」).
            Log.Debug("drop: window did not move — nothing to do");
            return;
        }
        if (kind.Kind == DragKind.Move) _host.OnDroppedOutsideZone(facts);

        s.Current = kind;
        MonitorInfo? mon = MonitorAt(s.Monitors, d.CursorX, d.CursorY);
        SnapResult r = ComputeSnap(s, frame, mon);
        if (!r.HasSnap || r.Rect == frame)
        {
            Log.Debug($"drop: {kind.Kind} {frame} — no snap");
            return;
        }
        Log.Info($"drop: {kind.Kind} {frame} → snap {r.Rect} ({r.Snapped})");
        Apply(hwnd, frame, r.Rect, resize: kind.Kind == DragKind.Resize);
    }

    private void Apply(HWND hwnd, RectI current, RectI target, bool resize)
    {
        bool sameSize = current.Width == target.Width && current.Height == target.Height;
        if (!resize && sameSize) WindowMover.MoveBy(hwnd, target.Left - current.Left, target.Top - current.Top);
        else WindowMover.SetFrame(hwnd, target);
        // 배율이 다른 모니터로 옮기면 앱이 크기를 스스로 바꾼다 — 바꾼 뒤 한 번 더 맞춘다(docs/portable-design.md 6절).
        _readjust = new Readjust { Hwnd = hwnd, Target = target, AttemptsLeft = 1 };
        _host.StartTimer(TimerReadjust, ReadjustDelayMs);
    }

    public void OnReadjustTimer()
    {
        _host.StopTimer(TimerReadjust);
        Readjust? r = _readjust;
        _readjust = null;
        if (r is null || !PInvoke.IsWindow(r.Hwnd) || _session is not null) return;
        if (PInvoke.IsZoomed(r.Hwnd) || PInvoke.IsIconic(r.Hwnd)) return;
        RectI now = Win32Window.GetFrameBounds(r.Hwnd);
        if (Near(now, r.Target)) return;
        if (r.AttemptsLeft <= 0) return;
        Log.Info($"readjust: {now} → {r.Target}");
        WindowMover.SetFrame(r.Hwnd, r.Target);
        _readjust = new Readjust { Hwnd = r.Hwnd, Target = r.Target, AttemptsLeft = r.AttemptsLeft - 1 };
        _host.StartTimer(TimerReadjust, ReadjustDelayMs);
    }

    /// <summary>새 창을 구역에 놓을 때(MEM-01)도 같은 「한 번 더 맞추기」를 쓴다.</summary>
    public void PlaceWithReadjust(HWND hwnd, RectI target)
    {
        RectI now = Win32Window.GetFrameBounds(hwnd);
        Apply(hwnd, now, target, resize: true);
    }

    private static bool Near(RectI a, RectI b) =>
        Math.Abs(a.Left - b.Left) <= 1 && Math.Abs(a.Top - b.Top) <= 1 && Math.Abs(a.Right - b.Right) <= 1 && Math.Abs(a.Bottom - b.Bottom) <= 1;

    // ---------------------------------------------------------------- 도우미

    private static MonitorInfo? MonitorAt(IReadOnlyList<MonitorInfo> monitors, int x, int y)
    {
        foreach (var m in monitors)
            if (m.Bounds.Contains(x, y)) return m;
        return monitors.Count > 0 ? monitors[0] : null;
    }

    /// <summary>사각형 가운데가 있는 모니터의 배율(없으면 커서 모니터).</summary>
    private static double ScaleFor(IReadOnlyList<MonitorInfo> monitors, RectI rect, MonitorInfo? fallback = null)
    {
        int cx = rect.Left + rect.Width / 2, cy = rect.Top + rect.Height / 2;
        foreach (var m in monitors)
            if (m.Bounds.Contains(cx, cy)) return m.Scale;
        return fallback?.Scale ?? 1.0;
    }

    /// <summary>일시 정지·종료 때 진행 중인 끌기를 정리한다.</summary>
    public void Cancel()
    {
        if (_session is not null) EndSession("cancelled", apply: false);
        _drop = null;
        _readjust = null;
        _host.StopTimer(TimerDrop);
        _host.StopTimer(TimerReadjust);
    }

    public void Dispose()
    {
        Cancel();
        _preview.Dispose();
        _zones.Dispose();
    }
}
