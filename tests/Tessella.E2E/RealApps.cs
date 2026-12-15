// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Tessella.E2E;

/// <summary>
/// 실제 앱 창으로 흡착을 확인한다(<c>--realapps</c>) — 메모장(Windows 11, 탭이 있는 직접 그린 제목 표시줄), 탐색기(탭),
/// 계산기(스토어 앱 — ApplicationFrameHost, 여는 때마다 새 창). 연 창은 끝나면 닫는다. 제목 표시줄의 빈 곳(오른쪽 단추들 왼쪽)을 잡아 끈다.
/// </summary>
internal static unsafe class RealApps
{
    public static List<Scenario> All() =>
    [
        new Scenario("REAL notepad snaps to a neighbour", c => Run(c, "Notepad", () => Start("notepad.exe", ""))),
        new Scenario("REAL explorer snaps to a neighbour", c => Run(c, "CabinetWClass", () => Start("explorer.exe", @"/n,C:\Windows"))),
        new Scenario("REAL calculator (store app) snaps to a neighbour", c => Run(c, "ApplicationFrameWindow", () => Start("calc.exe", ""))),
    ];

    private static void Start(string exe, string args)
    {
        using var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true });
    }

    private static (bool, string) Run(Ctx c, string cls, Action launch)
    {
        var before = TopLevelSet(cls);
        launch();
        HWND app = default;
        for (int i = 0; i < 60 && app.IsNull; i++)
        {
            Thread.Sleep(250);
            foreach (var h in TopLevel(cls))
                if (!before.Contains((nint)h.Value) && PInvoke.IsWindowVisible(h)) { app = h; break; }
        }
        if (app.IsNull) return (false, $"no new {cls} window appeared");
        Thread.Sleep(1500); // 창이 다 그려질 때까지

        try
        {
            var b = c.Window(Rect.Xywh(c.Wa.Left + 600, c.Wa.Top + 200, 500, 600));
            var fb = c.F(b);
            // 앱 창을 B 오른쪽 멀리 두고, 제목 표시줄 빈 곳을 잡아 왼쪽 변이 B 오른쪽 +6 이 되게 끈다.
            PInvoke.ShowWindow(app, SHOW_WINDOW_CMD.SW_RESTORE);
            Thread.Sleep(300);
            PInvoke.SetWindowPos(app, HWND.Null, fb.Right + 300, fb.Top + 40, 900, 600, SET_WINDOW_POS_FLAGS.SWP_NOZORDER);
            Thread.Sleep(600);
            PInvoke.SetForegroundWindow(app);
            Thread.Sleep(300);
            var fa = TestUi.Frame(app);
            int gx = fa.Right - 220, gy = fa.Top + 12; // 최소화·최대화·닫기 단추(약 140px) 왼쪽의 빈 제목 줄
            Input.Drag(gx, gy, gx + (fb.Right + 6 - fa.Left), gy);
            Thread.Sleep(Ctx.SettleMs + 300);
            var f = TestUi.Frame(app);
            bool moved = f.Left != fa.Left;
            return (f.Left == fb.Right, $"moved={moved} left={f.Left} neighbourRight={fb.Right} frame={f}");
        }
        finally
        {
            PInvoke.PostMessage(app, PInvoke.WM_CLOSE, 0, 0);
            Thread.Sleep(800);
        }
    }

    [ThreadStatic] private static List<HWND>? _all;

    private static HashSet<nint> TopLevelSet(string cls) => [.. TopLevel(cls).Select(h => (nint)h.Value)];

    private static List<HWND> TopLevel(string cls)
    {
        _all = [];
        PInvoke.EnumWindows(&Cb, 0);
        var list = new List<HWND>();
        Span<char> buf = stackalloc char[256];
        foreach (var h in _all)
        {
            int n = PInvoke.GetClassName(h, buf);
            if (new string(buf[..n]) == cls) list.Add(h);
        }
        return list;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static BOOL Cb(HWND h, LPARAM l)
    {
        _all!.Add(h);
        return true;
    }
}
