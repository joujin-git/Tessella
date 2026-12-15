// SPDX-License-Identifier: GPL-3.0-or-later

using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Tessella.E2E;

internal sealed record Scenario(string Name, Func<Ctx, (bool Pass, string Detail)> Run);

/// <summary>시나리오 하나의 도우미 — 만든 창은 끝나면 지운다.</summary>
internal sealed class Ctx
{
    private readonly List<HWND> _windows = [];

    public Ctx(TestUi ui, List<Monitor> monitors, string work)
    {
        Ui = ui;
        Monitors = monitors;
        Work = work;
    }

    public TestUi Ui { get; }
    public List<Monitor> Monitors { get; }
    public string Work { get; }
    public Monitor Primary => Monitors[0];
    public Rect Wa => Primary.Work;

    /// <summary>놓은 뒤 Tessella 가 처리할 때까지(끝 신호 뒤 60ms + 한 번 더 맞추기 250ms + 여유).</summary>
    public const int SettleMs = 750;

    public HWND Window(Rect frame, TestWindowKind kind = TestWindowKind.Normal)
    {
        HWND h = Ui.Create(frame, kind);
        _windows.Add(h);
        Thread.Sleep(250);
        return h;
    }

    public Rect F(HWND h) => TestUi.Frame(h);

    /// <summary>제목 표시줄 한 점(가운데, 위에서 16px·배율).</summary>
    public (int X, int Y) Caption(HWND h, double scale = 1)
    {
        Rect f = F(h);
        return (f.Left + f.Width / 2, f.Top + (int)Math.Round(16 * scale));
    }

    /// <summary>창을 제목 표시줄로 (dx, dy) 만큼 끌어 놓는다.</summary>
    public void DragBy(HWND h, int dx, int dy, Action? atEnd = null, double scale = 1)
    {
        Ui.Activate(h);
        Thread.Sleep(80);
        var (x, y) = Caption(h, scale);
        Input.Drag(x, y, x + dx, y + dy, atEnd: atEnd);
        Thread.Sleep(SettleMs);
    }

    /// <summary>창을 잡아 커서를 (toX, toY) 로 옮긴 뒤 <paramref name="atEnd"/> 를 하고 놓는다.</summary>
    public void DragTo(HWND h, int toX, int toY, Action? atEnd = null, double scale = 1)
    {
        Ui.Activate(h);
        Thread.Sleep(80);
        var (x, y) = Caption(h, scale);
        Input.Drag(x, y, toX, toY, atEnd: atEnd);
        Thread.Sleep(SettleMs);
    }

    public void Cleanup()
    {
        foreach (var h in _windows) Ui.Destroy(h);
        _windows.Clear();
        Thread.Sleep(150);
    }

    public static (bool, string) Expect(Rect actual, Rect expected, string what = "") =>
        actual == expected ? (true, $"{what}{actual}") : (false, $"{what}expected {expected} got {actual}");

    public static (bool, string) All(params (bool Pass, string Detail)[] checks) =>
        (checks.All(c => c.Pass), string.Join("; ", checks.Select(c => c.Detail)));

    /// <summary>구역 비율 → 픽셀(Tessella 와 같은 반올림).</summary>
    public static int Px(double ratio, int origin, int size) => origin + (int)Math.Round(ratio * size, MidpointRounding.AwayFromZero);

    public static Rect Zone(Rect wa, double l, double t, double r, double b) =>
        new(Px(l, wa.Left, wa.Width), Px(t, wa.Top, wa.Height), Px(r, wa.Left, wa.Width), Px(b, wa.Top, wa.Height));

    public int LogCount(string what)
    {
        string log = Program.ReadLog();
        int n = 0, i = 0;
        while ((i = log.IndexOf(what, i, StringComparison.Ordinal)) >= 0) { n++; i += what.Length; }
        return n;
    }

    /// <summary>앱별 구역 기억을 지운다 — 구역 밖으로 한 번 끈다(MEM-01).</summary>
    public void Forget(HWND h) => DragBy(h, 37, 23);
}

internal static class Scenarios
{
    public static List<Scenario> All() =>
    [
        new("MAG-01 work-area left edge", c =>
        {
            var a = c.Window(Rect.Xywh(c.Wa.Left + 40, c.Wa.Top + 200, 600, 400));
            c.DragBy(a, -33, 0);
            return Ctx.Expect(c.F(a), Rect.Xywh(c.Wa.Left, c.Wa.Top + 200, 600, 400));
        }),
        new("MAG-01 work-area bottom edge (taskbar)", c =>
        {
            var a = c.Window(Rect.Xywh(c.Wa.Left + 300, c.Wa.Bottom - 400 - 40, 600, 400));
            c.DragBy(a, 0, 33);
            return Ctx.Expect(c.F(a), Rect.Xywh(c.Wa.Left + 300, c.Wa.Bottom - 400, 600, 400));
        }),
        new("MAG-01 beyond snap distance", c =>
        {
            var a = c.Window(Rect.Xywh(c.Wa.Left + 40, c.Wa.Top + 200, 600, 400));
            c.DragBy(a, -25, 0); // 15px 남음 > 10px
            return Ctx.Expect(c.F(a), Rect.Xywh(c.Wa.Left + 15, c.Wa.Top + 200, 600, 400));
        }),
        new("MAG-01+02 other window edge and alignment", c =>
        {
            var b = c.Window(Rect.Xywh(c.Wa.Left + 700, c.Wa.Top + 300, 500, 400));
            var a = c.Window(Rect.Xywh(c.Wa.Left + 1300, c.Wa.Top + 340, 600, 400));
            var fb = c.F(b);
            // A 의 왼쪽을 B 의 오른쪽 +6, 윗변을 B 윗변 +5 에 놓는다.
            c.DragBy(a, fb.Right + 6 - c.F(a).Left, fb.Top + 5 - c.F(a).Top);
            return Ctx.Expect(c.F(a), Rect.Xywh(fb.Right, fb.Top, 600, 400));
        }),
        new("MAG-01 diagonal neighbour is not a candidate", c =>
        {
            var b = c.Window(Rect.Xywh(c.Wa.Left + 700, c.Wa.Top + 150, 500, 300));
            var fb = c.F(b);
            var a = c.Window(Rect.Xywh(fb.Right + 60, fb.Bottom + 60, 500, 300));
            c.DragBy(a, -55, -40); // 왼쪽 = B 오른쪽+5, 위 = B 아래+20 → 세로로 겹치지 않음
            return Ctx.Expect(c.F(a), Rect.Xywh(fb.Right + 5, fb.Bottom + 20, 500, 300));
        }),
        new("MAG-01 hidden edge is not a candidate", c =>
        {
            var b = c.Window(Rect.Xywh(c.Wa.Left + 700, c.Wa.Top + 150, 500, 400));
            var fb = c.F(b);
            // B 의 오른쪽 변을 가리는 창(C)을 B 위에 둔다.
            var cover = c.Window(Rect.Xywh(fb.Right - 100, fb.Top - 50, 300, 500));
            var fc = c.F(cover);
            var a = c.Window(Rect.Xywh(fc.Right + 300, fb.Top + 100, 400, 200));
            // A 왼쪽을 B 오른쪽 +5 에 — B 의 그 변은 C 에 가려 안 보인다. 대신 C 의 오른쪽 변이 가깝지 않게 둔다.
            c.DragBy(a, fb.Right + 5 - c.F(a).Left, 0);
            var fa = c.F(a);
            return fa.Left == fb.Right + 5 ? (true, $"{fa}") : (false, $"snapped to hidden edge: {fa} (B.right={fb.Right})");
        }),
        new("MAG-01 click without moving", c =>
        {
            var a = c.Window(Rect.Xywh(c.Wa.Left + 5, c.Wa.Top + 200, 600, 400));
            c.Ui.Activate(a);
            var (x, y) = c.Caption(a);
            Input.MoveTo(x, y);
            Thread.Sleep(60);
            Input.LeftDown();
            Thread.Sleep(150);
            Input.LeftUp();
            Thread.Sleep(Ctx.SettleMs);
            return Ctx.Expect(c.F(a), Rect.Xywh(c.Wa.Left + 5, c.Wa.Top + 200, 600, 400));
        }),
        new("MAG-01 Esc cancels", c =>
        {
            var a = c.Window(Rect.Xywh(c.Wa.Left + 40, c.Wa.Top + 200, 600, 400));
            c.Ui.Activate(a);
            var (x, y) = c.Caption(a);
            Input.Drag(x, y, x - 33, y, release: false);
            Input.Press(0x1B); // Esc
            Thread.Sleep(80);
            Input.LeftUp();
            Thread.Sleep(Ctx.SettleMs);
            return Ctx.Expect(c.F(a), Rect.Xywh(c.Wa.Left + 40, c.Wa.Top + 200, 600, 400));
        }),
        new("MAG-03 resize right edge", c =>
        {
            var a = c.Window(Rect.Xywh(c.Wa.Left + 300, c.Wa.Top + 200, 600, 400));
            var fa = c.F(a);
            var b = c.Window(Rect.Xywh(fa.Right + 50, fa.Top + 50, 400, 300));
            var fb = c.F(b);
            c.Ui.Activate(a);
            Thread.Sleep(80);
            // 오른쪽 변(보이지 않는 리사이즈 테두리 안)을 잡아 B 왼쪽 -6 까지.
            int gx = fa.Right + 2, gy = fa.Top + 200;
            Input.Drag(gx, gy, gx + (fb.Left - 6 - fa.Right), gy);
            Thread.Sleep(Ctx.SettleMs);
            return Ctx.Expect(c.F(a), new Rect(fa.Left, fa.Top, fb.Left, fa.Bottom));
        }),
        new("ZONE-01 right-click once → 2 columns, no leak to app", c =>
        {
            var a = c.Window(Rect.Xywh(c.Wa.Left + 900, c.Wa.Top + 300, 600, 400));
            var counts = TestUi.CountsOf(a);
            counts.Reset();
            int tx = c.Wa.Left + c.Wa.Width / 4, ty = c.Wa.Top + c.Wa.Height / 2;
            c.DragTo(a, tx, ty, atEnd: () => { Input.RightClick(); Thread.Sleep(120); });
            Thread.Sleep(300);
            var r = Ctx.All(Ctx.Expect(c.F(a), Ctx.Zone(c.Wa, 0, 0, 0.5, 1), "zone "),
                (counts.RButtonDown == 0 && counts.RButtonUp == 0 && counts.ContextMenu == 0, $"app got {counts}"));
            c.Forget(a);
            return r;
        }),
        new("ZONE-01 right-click twice → 3 columns middle", c =>
        {
            var a = c.Window(Rect.Xywh(c.Wa.Left + 900, c.Wa.Top + 300, 600, 400));
            int tx = c.Wa.Left + c.Wa.Width / 2, ty = c.Wa.Top + c.Wa.Height / 2;
            c.DragTo(a, tx, ty, atEnd: () => { Input.RightClick(); Thread.Sleep(80); Input.RightClick(); Thread.Sleep(120); });
            var r = Ctx.Expect(c.F(a), Ctx.Zone(c.Wa, 1.0 / 3, 0, 2.0 / 3, 1), "zone ");
            c.Forget(a);
            return r;
        }),
        new("ZONE-01 cycle to off → magnet", c =>
        {
            var a = c.Window(Rect.Xywh(c.Wa.Left + 900, c.Wa.Top + 300, 600, 400));
            var start = c.F(a);
            c.DragBy(a, -150, -50, atEnd: () =>
            {
                for (int i = 0; i < 5; i++) { Input.RightClick(); Thread.Sleep(60); } // 레이아웃 4개 + 끔
                Thread.Sleep(100);
            });
            return Ctx.Expect(c.F(a), start.Offset(-150, -50));
        }),
        new("ZONE-01 left button released first, right still held", c =>
        {
            var a = c.Window(Rect.Xywh(c.Wa.Left + 900, c.Wa.Top + 300, 600, 400));
            var counts = TestUi.CountsOf(a);
            counts.Reset();
            c.Ui.Activate(a);
            var (x, y) = c.Caption(a);
            int tx = c.Wa.Left + c.Wa.Width / 4, ty = c.Wa.Top + c.Wa.Height / 2;
            Input.Drag(x, y, tx, ty, release: false);
            Input.RightDown();
            Thread.Sleep(100);
            Input.LeftUp();     // 끌기가 먼저 끝난다
            Thread.Sleep(300);
            Input.RightUp();    // 이 뗌도 삼켜야 한다
            Thread.Sleep(Ctx.SettleMs);
            var r = Ctx.All(Ctx.Expect(c.F(a), Ctx.Zone(c.Wa, 0, 0, 0.5, 1), "zone "),
                (counts.RButtonDown == 0 && counts.RButtonUp == 0 && counts.ContextMenu == 0, $"app got {counts}"));
            c.Forget(a);
            return r;
        }),
        new("ZONE-01 safety net: release missed, next right-click reaches the app", c =>
        {
            // 실패 상태 만들기: 삼킨 오른쪽 누름의 뗌을 보내지 않은 채 끌기를 끝낸다(화면 잠금 등으로 뗌을 놓친 것과 같다).
            var a = c.Window(Rect.Xywh(c.Wa.Left + 900, c.Wa.Top + 300, 600, 400));
            c.Ui.Activate(a);
            var (x, y) = c.Caption(a);
            Input.Drag(x, y, x - 200, y + 50, release: false);
            Input.RightDown();          // 삼켜진다(구역 켬)
            Thread.Sleep(120);
            Input.LeftUp();             // 끌기 끝 — 오른쪽 뗌은 보내지 않는다
            Thread.Sleep(Ctx.SettleMs);
            var counts = TestUi.CountsOf(a);
            counts.Reset();
            var f = c.F(a);
            Input.MoveTo(f.Left + f.Width / 2, f.Top + f.Height / 2);
            Thread.Sleep(80);
            Input.RightDown();          // 새 누름 — 놓친 뗌으로 보고 앱에 그대로 보내야 한다
            Thread.Sleep(60);
            Input.RightUp();
            Thread.Sleep(500);
            Input.Press(0x1B);          // 앱 메뉴가 떴으면 닫기
            bool hookGone = c.LogCount("mouse hook installed") == c.LogCount("mouse hook removed");
            c.Forget(a);
            return (counts.RButtonDown > 0 && counts.RButtonUp > 0 && hookGone, $"app got {counts} hookRemoved={hookGone}");
        }),
        new("ZONE-01 safety net: release never arrives, hook gives up after 30 s", c =>
        {
            var a = c.Window(Rect.Xywh(c.Wa.Left + 900, c.Wa.Top + 300, 600, 400));
            c.Ui.Activate(a);
            var (x, y) = c.Caption(a);
            int before = c.LogCount("secondary release did not arrive");
            Input.Drag(x, y, x - 200, y + 50, release: false);
            Input.RightDown();
            Thread.Sleep(120);
            Input.LeftUp();
            Thread.Sleep(31_500);       // 30초 포기 + 감시 주기
            int after = c.LogCount("secondary release did not arrive");
            bool hookGone = c.LogCount("mouse hook installed") == c.LogCount("mouse hook removed");
            Input.RightUp();            // 물리 상태 정리
            Thread.Sleep(300);
            Input.Press(0x1B);
            c.Forget(a);
            return (after > before && hookGone, $"gaveUp={after - before} hookRemoved={hookGone}");
        }),        new("ZONE-01 fixed-size window is not a zone target", c =>
        {
            var a = c.Window(Rect.Xywh(c.Wa.Left + 900, c.Wa.Top + 300, 500, 300), TestWindowKind.Fixed);
            var start = c.F(a);
            int before = c.LogCount("zones: layout");
            c.DragBy(a, -200, 40, atEnd: () => { Input.RightClick(); Thread.Sleep(120); });
            int after = c.LogCount("zones: layout");
            var f = c.F(a);
            return (after == before && f.Width == start.Width && f.Height == start.Height, $"zones shown={after - before} frame={f}");
        }),
        new("CFG-02 tool window (KoEnVue-like) is ignored", c =>
        {
            var b = c.Window(Rect.Xywh(c.Wa.Left + 700, c.Wa.Top + 300, 500, 400));
            var fb = c.F(b);
            var t = c.Window(Rect.Xywh(fb.Right + 80, fb.Top + 100, 160, 60), TestWindowKind.Tool);
            var ft = c.F(t);
            c.Ui.Activate(t);
            int gx = ft.Left + 80, gy = ft.Top + 30;
            Input.Drag(gx, gy, gx - 75, gy); // 왼쪽 = B 오른쪽 +5
            Thread.Sleep(Ctx.SettleMs);
            var f = c.F(t);
            return f.Left == ft.Left - 75 ? (true, $"{f}") : (false, $"tool window moved by Tessella: {f} (expected left {ft.Left - 75})");
        }),
        new("MAG-01 keyboard move is ignored", c =>
        {
            var b = c.Window(Rect.Xywh(c.Wa.Left + 700, c.Wa.Top + 300, 500, 400));
            var fb = c.F(b);
            var a = c.Window(Rect.Xywh(fb.Right + 40, fb.Top + 20, 500, 300));
            c.Ui.Activate(a);
            Thread.Sleep(100);
            int before = c.LogCount("keyboard move/size");
            PInvoke.PostMessage(a, PInvoke.WM_SYSCOMMAND, (nuint)0xF010 /* SC_MOVE */, 0);
            Thread.Sleep(200);
            for (int i = 0; i < 4; i++) Input.Press(0x25); // ←
            Input.Press(0x0D); // Enter
            Thread.Sleep(Ctx.SettleMs);
            var f = c.F(a);
            int after = c.LogCount("keyboard move/size");
            return (after > before && f.Left != fb.Right, $"ignored={after - before} left={f.Left} B.right={fb.Right}");
        }),
        new("MEM-01 new window opens in remembered zone, forgotten after drag out", c =>
        {
            var a = c.Window(Rect.Xywh(c.Wa.Left + 900, c.Wa.Top + 300, 600, 400));
            int tx = c.Wa.Right - c.Wa.Width / 4, ty = c.Wa.Top + c.Wa.Height / 2;
            c.DragTo(a, tx, ty, atEnd: () => { Input.RightClick(); Thread.Sleep(120); });
            Rect zone = Ctx.Zone(c.Wa, 0.5, 0, 1, 1);
            var r1 = Ctx.Expect(c.F(a), zone, "placed ");
            var n = c.Window(Rect.Xywh(c.Wa.Left + 200, c.Wa.Top + 150, 500, 300));
            Thread.Sleep(900);
            var r2 = Ctx.Expect(c.F(n), zone, "new window ");
            c.Forget(n); // 구역 밖으로 끌어 기억 지우기
            var m = c.Window(Rect.Xywh(c.Wa.Left + 200, c.Wa.Top + 150, 500, 300));
            Thread.Sleep(900);
            var r3 = Ctx.Expect(c.F(m), Rect.Xywh(c.Wa.Left + 200, c.Wa.Top + 150, 500, 300), "after forget ");
            return Ctx.All(r1, r2, r3);
        }),
        new("CFG-01 excluded app is ignored (hot reload)", c =>
        {
            Program.WriteConfig("""{ "logLevel": "debug", "updateCheckEnabled": false, "excludedApps": ["tessella.e2e.exe"] }""");
            Thread.Sleep(2500);
            var a = c.Window(Rect.Xywh(c.Wa.Left + 40, c.Wa.Top + 200, 600, 400));
            c.DragBy(a, -33, 0);
            var r = Ctx.Expect(c.F(a), Rect.Xywh(c.Wa.Left + 7, c.Wa.Top + 200, 600, 400));
            Program.WriteConfig("""{ "logLevel": "debug", "updateCheckEnabled": false }""");
            Thread.Sleep(2500);
            return r;
        }),
        new("CFG-05 settings reload: snapDistance 30", c =>
        {
            Program.WriteConfig("""{ "logLevel": "debug", "updateCheckEnabled": false, "snapDistance": 30 }""");
            Thread.Sleep(2500);
            var a = c.Window(Rect.Xywh(c.Wa.Left + 60, c.Wa.Top + 200, 600, 400));
            c.DragBy(a, -35, 0); // 25px 남음 — 30 안
            var r = Ctx.Expect(c.F(a), Rect.Xywh(c.Wa.Left, c.Wa.Top + 200, 600, 400));
            Program.WriteConfig("""{ "logLevel": "debug", "updateCheckEnabled": false }""");
            Thread.Sleep(2500);
            return r;
        }),
        new("CFG-05 broken settings keep previous", c =>
        {
            int before = c.LogCount("settings file has errors");
            Program.WriteConfig("""{ "logLevel": "debug", "snapDistance": 500, """);
            Thread.Sleep(2500);
            int after = c.LogCount("settings file has errors");
            var a = c.Window(Rect.Xywh(c.Wa.Left + 40, c.Wa.Top + 200, 600, 400));
            c.DragBy(a, -33, 0);
            var r = Ctx.All((after > before, $"error reported={after - before}"),
                Ctx.Expect(c.F(a), Rect.Xywh(c.Wa.Left, c.Wa.Top + 200, 600, 400), "still snaps "));
            Program.WriteConfig("""{ "logLevel": "debug", "updateCheckEnabled": false }""");
            Thread.Sleep(2500);
            return r;
        }),
        new("MAG-01 second monitor (mixed DPI) edge", c =>
        {
            if (c.Monitors.Count < 2) return (true, "skipped — one monitor");
            var m2 = c.Monitors[1];
            double s = m2.Scale;
            int dist = (int)Math.Round(10 * s);
            int w = (int)(500 * s), h = (int)(300 * s);
            var a = c.Window(Rect.Xywh(m2.Work.Left + 200, m2.Work.Top + 200, w, h));
            Thread.Sleep(300);
            var fa = c.F(a);
            int want = m2.Work.Left + dist - 3; // 거리 안(배율 반영)
            c.DragBy(a, want - fa.Left, 0, scale: s);
            var f = c.F(a);
            return f.Left == m2.Work.Left ? (true, $"{f} dist={dist}") : (false, $"expected left {m2.Work.Left} got {f} (dist {dist})");
        }),
        new("ZONE-01 zone on second monitor (mixed DPI) from primary", c =>
        {
            if (c.Monitors.Count < 2) return (true, "skipped — one monitor");
            var m2 = c.Monitors[1];
            var a = c.Window(Rect.Xywh(c.Wa.Left + 300, c.Wa.Top + 300, 600, 400));
            int tx = m2.Work.Left + m2.Work.Width / 4, ty = m2.Work.Top + m2.Work.Height / 2;
            // 다른 모니터로 넘어간 뒤 오른쪽 버튼 → 그 모니터의 1번 레이아웃
            c.DragTo(a, tx, ty, atEnd: () => { Input.RightClick(); Thread.Sleep(150); });
            Thread.Sleep(500);
            var zone = m2.Work.Width >= m2.Work.Height ? Ctx.Zone(m2.Work, 0, 0, 0.5, 1) : Ctx.Zone(m2.Work, 0, 0, 1, 0.5);
            var r = Ctx.Expect(c.F(a), zone, "zone ");
            c.Forget(a);
            return r;
        }),
        new("MAG-01 Windows Snap at screen edge is left to Windows", c =>
        {
            if (!SnapOn()) return (true, "skipped — Windows edge snap is off on this PC");
            var a = c.Window(Rect.Xywh(c.Wa.Right - 900, c.Wa.Top + 300, 600, 400));
            int before = c.LogCount("Windows Snap arranged");
            DragToEdgeAndDwell(c, a, c.Primary.Bounds.Right - 1);
            bool arranged = PInvoke.IsWindowArranged(a);
            var f = c.F(a);
            Input.Press(0x1B); // Snap Assist 닫기
            int after = c.LogCount("Windows Snap arranged");
            return (arranged && after > before, $"arranged={arranged} tessellaStepsBack={after - before} frame={f}");
        }),
        new("ZONE-01 zones win over Windows Snap", c =>
        {
            if (!SnapOn()) return (true, "skipped — Windows edge snap is off on this PC");
            var a = c.Window(Rect.Xywh(c.Wa.Right - 900, c.Wa.Top + 300, 600, 400));
            DragToEdgeAndDwell(c, a, c.Primary.Bounds.Right - 1, beforeEdge: () => { Input.RightClick(); Thread.Sleep(80); Input.RightClick(); Thread.Sleep(120); });
            Thread.Sleep(400);
            Input.Press(0x1B);
            var r = Ctx.Expect(c.F(a), Ctx.Zone(c.Wa, 2.0 / 3, 0, 1, 1), "zone ");
            c.Forget(a);
            return r;
        }),
        new("ZONE-01 zones win over Windows maximize at the top edge", c =>
        {
            if (!SnapOn()) return (true, "skipped — Windows edge snap is off on this PC");
            var a = c.Window(Rect.Xywh(c.Wa.Left + 900, c.Wa.Top + 300, 600, 400));
            c.Ui.Activate(a);
            Thread.Sleep(80);
            var (x, y) = c.Caption(a);
            int tx = c.Wa.Left + c.Wa.Width / 4;
            Input.Drag(x, y, tx, c.Primary.Bounds.Top + 200, steps: 20, release: false);
            Input.RightClick(); // 구역 켬(2 columns)
            Thread.Sleep(120);
            for (int i = 0; i <= 10; i++) { Input.MoveTo(tx, c.Primary.Bounds.Top + 200 - i * 20); Thread.Sleep(10); }
            for (int i = 0; i < 10; i++) { Input.MoveTo(tx, c.Primary.Bounds.Top + (i % 2)); Thread.Sleep(80); }
            Input.LeftUp();
            Thread.Sleep(1300);
            Input.Press(0x1B);
            bool zoomed = PInvoke.IsZoomed(a);
            var r = Ctx.All((!zoomed, $"maximized={zoomed}"), Ctx.Expect(c.F(a), Ctx.Zone(c.Wa, 0, 0, 0.5, 1), "zone "));
            c.Forget(a);
            return r;
        }),
        new("CFG-05 broken settings at start are reported", c =>
        {
            Program.StopQuiet();
            Program.WriteConfig("""{ "logLevel": "debug", "updateCheckEnabled": false, "snapDistance": """);
            int before = c.LogCount("message box shown (Warning)");
            Program.StartTessella();
            Thread.Sleep(500);
            int after = c.LogCount("message box shown (Warning)");
            bool errorLogged = Program.ReadLog().Contains("settings file has errors; keeping defaults");
            Program.StopQuiet();
            Program.WriteConfig("""{ "logLevel": "debug", "updateCheckEnabled": false }""");
            Program.StartTessella();
            return (after > before && errorLogged, $"messageBox={after - before} errorLogged={errorLogged}");
        }),        new("MAG-01 maximized window dragged down is handled on drop", c =>
        {
            var a = c.Window(Rect.Xywh(c.Wa.Left + 800, c.Wa.Top + 300, 600, 400));
            c.Ui.Invoke(() => PInvoke.ShowWindow(a, SHOW_WINDOW_CMD.SW_MAXIMIZE));
            Thread.Sleep(500);
            int before = c.LogCount("drop:");
            var (x, y) = (c.Wa.Left + 1000, c.Wa.Top + 12);
            c.Ui.Activate(a);
            Input.Drag(x, y, x + 50, y + 300);
            Thread.Sleep(Ctx.SettleMs);
            int after = c.LogCount("drop:");
            bool zoomed = PInvoke.IsZoomed(a);
            return (!zoomed && after > before, $"restored={!zoomed} dropHandled={after - before} frame={c.F(a)}");
        }),
        new("CFG-05 pause stops snapping, resume restarts", c =>
        {
            Program.Command(2); // 일시 정지
            var a = c.Window(Rect.Xywh(c.Wa.Left + 40, c.Wa.Top + 200, 600, 400));
            c.DragBy(a, -33, 0);
            var paused = Ctx.Expect(c.F(a), Rect.Xywh(c.Wa.Left + 7, c.Wa.Top + 200, 600, 400), "paused ");
            Program.Command(2); // 다시 시작
            // Windows 는 4px 보다 짧은 움직임을 끌기로 보지 않는다 — 멀리 갔다가 돌아와 3px 만 옮긴다.
            c.Ui.Activate(a);
            var (px, py) = c.Caption(a);
            Input.Drag(px, py, px + 60, py, release: false);
            for (int i = 1; i <= 10; i++) { Input.MoveTo(px + 60 - i * 7 + 3 * i / 10 * 0, py); Thread.Sleep(10); }
            Input.MoveTo(px - 3, py);
            Thread.Sleep(80);
            Input.LeftUp();
            Thread.Sleep(Ctx.SettleMs);
            var resumed = Ctx.Expect(c.F(a), Rect.Xywh(c.Wa.Left, c.Wa.Top + 200, 600, 400), "resumed ");
            return Ctx.All(paused, resumed);
        }),
        new("CFG-07 toggle turns Windows Snap off and back on", c =>
        {
            Program.Command(10);
            bool offNow = !Experiments.GetArranging();
            bool recorded = Program.ReadState().Contains("\"disableWindowSnap\": true");
            Program.Command(10);
            bool onAgain = Experiments.GetArranging();
            bool cleared = !Program.ReadState().Contains("\"disableWindowSnap\": true");
            return (offNow && recorded && onAgain && cleared, $"off={offNow} recorded={recorded} restored={onAgain} recordCleared={cleared}");
        }),
        new("CFG-07 restored on exit, applied again on next start", c =>
        {
            Program.Command(10);
            bool off1 = !Experiments.GetArranging();
            Program.StopQuiet();
            bool restoredOnExit = Experiments.GetArranging();
            Program.StartTessella();
            Thread.Sleep(300);
            bool offAgain = !Experiments.GetArranging();
            Program.Command(10);
            bool on = Experiments.GetArranging();
            return (off1 && restoredOnExit && offAgain && on, $"off={off1} restoredOnExit={restoredOnExit} offAfterRestart={offAgain} onAfterToggle={on}");
        }),
        new("CFG-07 force-kill then restart keeps the original value recoverable", c =>
        {
            Program.Command(10);
            Program.Restart(kill: true);
            Thread.Sleep(300);
            bool stillOff = !Experiments.GetArranging();
            bool recorded = Program.ReadState().Contains("\"snapPrevious\": 1");
            Program.Command(10); // 끄면 원래 값(켬)으로
            bool restored = Experiments.GetArranging();
            return (stillOff && recorded && restored, $"offAfterRestart={stillOff} previousRecorded={recorded} restoredAfterToggle={restored}");
        }),
        new("CFG-07 user turning Snap back on in Windows is respected", c =>
        {
            Program.Command(10);
            bool off = !Experiments.GetArranging();
            Experiments.SetArranging(true, persist: false); // Windows 설정에서 사용자가 다시 켬
            Thread.Sleep(1800);
            bool optionCleared = !Program.ReadState().Contains("\"disableWindowSnap\": true");
            Program.StopQuiet();
            bool stillOn = Experiments.GetArranging();
            Program.StartTessella();
            Thread.Sleep(300);
            bool notReapplied = Experiments.GetArranging();
            return (off && optionCleared && stillOn && notReapplied, $"off={off} optionCleared={optionCleared} onAfterExit={stillOn} notReappliedOnStart={notReapplied}");
        }),
        new("CFG-07 another PC's record does not change this PC", c =>
        {
            Program.StopQuiet();
            File.WriteAllText(Program.StatePath, """{ "machines": [ { "id": "0000000000000000", "disableWindowSnap": true, "snapChanged": true, "snapPrevious": 1, "autostart": true, "runAsAdmin": true } ], "zoneMemory": {} }""");
            Program.StartTessella();
            Thread.Sleep(500);
            bool on = Experiments.GetArranging();
            string log = Program.ReadLog();
            bool notElevated = !log.Contains("relaunched as administrator");
            Program.StopQuiet();
            bool kept = Program.ReadState().Contains("0000000000000000");
            File.Delete(Program.StatePath);
            Program.StartTessella();
            return (on && notElevated && kept, $"snapUnchanged={on} notElevated={notElevated} otherRecordKept={kept}");
        }),
        new("CFG-10 cleanup restores Snap and clears this PC's records", c =>
        {
            Program.Command(10);
            bool off = !Experiments.GetArranging();
            int doneBefore = c.LogCount("CFG-10: cleanup done");
            Program.Command(21);
            // 흔적 제거는 schtasks 를 두 번까지 부른다(작업 조회) — 끝났다는 로그를 기다린다.
            for (int i = 0; i < 50 && c.LogCount("CFG-10: cleanup done") == doneBefore; i++) Thread.Sleep(100);
            bool on = Experiments.GetArranging();
            bool cleared = !Program.ReadState().Contains("\"disableWindowSnap\": true");
            return (off && on && cleared, $"off={off} restored={on} recordCleared={cleared}");
        }),
    ];

    /// <summary>관리자 권한 창(UIPI) — E2E 를 관리자 권한으로 돌려야 관리자 창을 끌 수 있다(SendInput 은 더 높은 권한 창에 막힌다).</summary>
    public static List<Scenario> Admin() =>
    [
        new("UIPI admin window vs Tessella privilege (CFG-11)", c =>
        {
            string log = Program.ReadLog();
            int i = log.LastIndexOf("] Tessella ", StringComparison.Ordinal);
            bool tessellaElevated = i >= 0 && log.IndexOf("elevated=True", i, StringComparison.Ordinal) is int j && j >= 0 && j < log.IndexOf('\n', i);
            var a = c.Window(Rect.Xywh(c.Wa.Left + 40, c.Wa.Top + 200, 600, 400));
            int before = c.LogCount("not a target (NotControllable)");
            c.DragBy(a, -33, 0);
            var f = c.F(a);
            int after = c.LogCount("not a target (NotControllable)");
            if (tessellaElevated)
                return Ctx.Expect(f, Rect.Xywh(c.Wa.Left, c.Wa.Top + 200, 600, 400), "elevated Tessella snaps admin window ");
            bool skipped = f.Left == c.Wa.Left + 7 && after > before;
            return (skipped, $"normal Tessella skips admin window: frame={f} skippedLogged={after - before}");
        }),
    ];

    private static bool SnapOn() => Experiments.GetArranging() && GetDockMoving();

    private static unsafe bool GetDockMoving()
    {
        int v = 1;
        PInvoke.SystemParametersInfo(SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETDOCKMOVING, 0, &v, 0);
        return v != 0;
    }

    private static void DragToEdgeAndDwell(Ctx c, HWND a, int edgeX, Action? beforeEdge = null)
    {
        c.Ui.Activate(a);
        Thread.Sleep(80);
        var (x, y) = c.Caption(a);
        Input.Drag(x, y, edgeX - 300, y, steps: 20, release: false);
        beforeEdge?.Invoke();
        for (int i = 0; i <= 10; i++) { Input.MoveTo(edgeX - 300 + i * 30, y); Thread.Sleep(10); }
        for (int i = 0; i < 10; i++) { Input.MoveTo(edgeX, y + (i % 2)); Thread.Sleep(80); }
        Input.LeftUp();
        Thread.Sleep(1300);
    }
}
