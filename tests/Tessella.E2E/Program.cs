// SPDX-License-Identifier: GPL-3.0-or-later
//
// Tessella 실제 화면 끌기 테스트(E2E). 사용법: tests/Tessella.E2E/README.md
//   Tessella.E2E --tessella <Tessella.exe 경로> [--work <작업 폴더>] [--only 이름,이름] [--list]
// 실제 마우스를 움직이므로 실행하는 동안 마우스·키보드를 건드리지 않는다.

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Tessella.E2E;

internal sealed record Monitor(Rect Bounds, Rect Work, uint Dpi, bool Primary)
{
    public double Scale => Dpi / 96.0;
}

internal static unsafe class Program
{
    private static string _work = "";
    private static string _log = "";
    private static Process? _tessella;
    private static TestUi _ui = null!;
    private static readonly List<(string Name, bool Pass, string Detail)> Results = [];
    private static List<Monitor> _monitors = [];

    private static int Main(string[] args)
    {
        string? exe = Arg(args, "--tessella");
        string? only = Arg(args, "--only");
        _work = Arg(args, "--work") ?? Path.Combine(Path.GetTempPath(), "TessellaE2E");
        bool experiments = args.Contains("--experiments");
        string? attach = Arg(args, "--attach");
        var scenarios = experiments ? Experiments.All() : args.Contains("--admin") ? Scenarios.Admin() : args.Contains("--realapps") ? RealApps.All() : Scenarios.All();
        if (attach is not null)
        {
            // 이미 떠 있는 Tessella(그 작업 폴더)에 붙는다 — 권한이 다른 프로세스끼리 시험할 때.
            _work = Path.GetFullPath(attach);
            _log = Path.Combine(_work, "Tessella_log.txt");
            _tessella = Process.GetProcessesByName("Tessella").FirstOrDefault(p => { try { return p.MainModule?.FileName?.StartsWith(_work, StringComparison.OrdinalIgnoreCase) == true; } catch { return false; } });
            experiments = true; // 시작·종료·로그 점검은 하지 않는다
        }
        if (args.Contains("--list"))
        {
            foreach (var s in scenarios) Console.WriteLine(s.Name);
            return 0;
        }
        if (!experiments && attach is null && (exe is null || !File.Exists(exe)))
        {
            Console.WriteLine("usage: Tessella.E2E --tessella <path to Tessella.exe> [--work <folder>] [--only a,b] [--list]");
            return 2;
        }
        if (only is not null)
        {
            var names = only.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            scenarios = scenarios.Where(s => names.Any(n => s.Name.Contains(n, StringComparison.OrdinalIgnoreCase))).ToList();
        }

        bool arrangingAtStart = Experiments.GetArranging();
        bool swap = args.Contains("--swap");
        if (swap)
        {
            // 왼손잡이 설정 시험(ZONE-01 보완 규칙). 저장하지 않는 변경이고 끝나면 되돌린다 — Sandbox 에서만 쓴다.
            PInvoke.SwapMouseButton(true);
            Input.Swapped = true;
            Console.WriteLine("mouse buttons swapped");
        }
        _monitors = ReadMonitors();
        foreach (var m in _monitors) Console.WriteLine($"monitor bounds={m.Bounds} work={m.Work} dpi={m.Dpi}{(m.Primary ? " primary" : "")}");
        if (!experiments) PrepareWork(exe!);
        _ui = new TestUi();
        var backdrops = new List<HWND>();
        int repeat = int.TryParse(Arg(args, "--repeat"), out int rp) && rp > 1 ? rp : 1;
        Res startRes = default;
        try
        {
            // 사용자 창이 붙을 후보로 끼어들지 않게 모든 모니터에 최대화 창을 깐다(최대화 창은 후보가 아니고, 아래 창을 가린다).
            foreach (var m in _monitors)
            {
                var b = _ui.Create(Rect.Xywh(m.Work.Left + 50, m.Work.Top + 50, 400, 300), TestWindowKind.Backdrop, "E2E backdrop");
                backdrops.Add(b);
            }
            Thread.Sleep(300);
            if (!experiments) StartTessella();
            if (Arg(args, "--showcase") is { } showDir)
            {
                // 화면 모양 확인 — 시나리오 대신 미리보기·구역 표시를 캡처한다.
                var sc = new Ctx(_ui, _monitors, _work);
                Showcase.Run(sc, showDir);
                sc.Cleanup();
                scenarios = [];
            }

            if (repeat > 1) scenarios = Enumerable.Repeat(scenarios, repeat).SelectMany(x => x).ToList();
            startRes = Resources();
            if (_tessella is not null) Console.WriteLine($"tessella resources at start: {startRes}");
            foreach (var s in scenarios)
            {
                Console.Write($"- {s.Name} ... ");
                string detail;
                bool pass;
                try
                {
                    var ctx = new Ctx(_ui, _monitors, _work);
                    (pass, detail) = s.Run(ctx);
                    ctx.Cleanup();
                }
                catch (Exception ex)
                {
                    pass = false;
                    detail = ex.GetType().Name + ": " + ex.Message;
                }
                Results.Add((s.Name, pass, detail));
                if (repeat > 1 && Results.Count % (scenarios.Count / repeat) == 0) Console.WriteLine($"  round {Results.Count / (scenarios.Count / repeat)}: {Resources()}");
                Console.WriteLine(pass ? $"PASS {detail}" : $"FAIL {detail}");
                if (_tessella is { HasExited: true })
                {
                    Results.Add(("tessella-alive", false, $"Tessella exited with {_tessella.ExitCode}"));
                    break;
                }
            }
        }
        finally
        {
            if (_tessella is { HasExited: false })
            {
                // 오래 써도 새는 것이 없는지 — 끝날 때 GDI·USER 객체와 메모리를 시작 때와 비교한다(반복 실행 --repeat 와 함께 본다).
                var endRes = Resources();
                Console.WriteLine($"tessella resources at end:   {endRes}");
                if (repeat > 1)
                    Results.Add(("resources-stable", endRes.Gdi - startRes.Gdi < 50 && endRes.User - startRes.User < 50,
                        $"gdi {startRes.Gdi}->{endRes.Gdi}, user {startRes.User}->{endRes.User}, private MB {startRes.PrivateMb}->{endRes.PrivateMb}"));
            }
            if (!experiments) StopTessella();
            if (swap) PInvoke.SwapMouseButton(false);
            // 테스트가 중간에 멈춰도 Windows 스냅 설정은 시작할 때 값으로 돌려 둔다.
            if (Experiments.GetArranging() != arrangingAtStart) Experiments.SetArranging(arrangingAtStart, persist: false);
            foreach (var b in backdrops) _ui.Destroy(b);
            _ui.Dispose();
        }

        // 로그 점검: 오류 줄, 훅 걸기·풀기 짝.
        if (!experiments) CheckLog();
        return Finish();
    }

    private static void CheckLog()
    {
        string log = File.Exists(_log) ? File.ReadAllText(_log) : "";
        int errors = log.Split('\n').Count(l => l.Contains("[ERR]"));
        Results.Add(("log-no-errors", errors == 0, $"{errors} error lines"));
        int installs = Count(log, "mouse hook installed"), removes = Count(log, "mouse hook removed");
        Results.Add(("hook-installed-only-while-dragging", installs == removes, $"installed={installs} removed={removes}"));
        // 감시 타이머는 훅을 걸 때마다 하나 만들고 풀 때 지운다(창 없는 타이머의 번호를 돌려받아 써야 한다 — 2026-12-15 리뷰).
        int killed = Count(log, " killed"), killFailed = Count(log, "kill failed");
        Results.Add(("watchdog-timer-killed-each-time", killed == installs && killFailed == 0, $"killed={killed} failed={killFailed} installs={installs}"));
    }

    private static int Finish()
    {
        Directory.CreateDirectory(_work);

        int failed = Results.Count(r => !r.Pass);
        Console.WriteLine();
        Console.WriteLine($"E2E: {Results.Count - failed} passed, {failed} failed");
        foreach (var r in Results.Where(r => !r.Pass)) Console.WriteLine($"  FAIL {r.Name}: {r.Detail}");
        File.WriteAllText(Path.Combine(_work, "e2e-result.txt"),
            string.Join(Environment.NewLine, Results.Select(r => $"{(r.Pass ? "PASS" : "FAIL")} {r.Name} {r.Detail}")) + Environment.NewLine);
        return failed;
    }

    private static int Count(string s, string what)
    {
        int n = 0, i = 0;
        while ((i = s.IndexOf(what, i, StringComparison.Ordinal)) >= 0) { n++; i += what.Length; }
        return n;
    }

    private static string? Arg(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    private static void PrepareWork(string exe)
    {
        if (Directory.Exists(_work))
            foreach (var f in Directory.GetFiles(_work)) File.Delete(f);
        Directory.CreateDirectory(_work);
        string src = Path.GetDirectoryName(Path.GetFullPath(exe))!;
        foreach (var f in Directory.GetFiles(src))
        {
            string name = Path.GetFileName(f);
            if (name.StartsWith("Tessella_", StringComparison.OrdinalIgnoreCase)) continue;
            if (name.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase)) continue;
            File.Copy(f, Path.Combine(_work, name), overwrite: true);
        }
        _log = Path.Combine(_work, "Tessella_log.txt");
        WriteConfig(Config());
    }

    /// <summary>
    /// 테스트 설정. 모니터별 레이아웃 목록을 고정한다 — 기본값에는 개발자 PC 모니터 전용 줄(IPS3400 등)이 있어서
    /// 기본값을 그대로 쓰면 「오른쪽 버튼 1번 → 2 columns」 같은 시나리오가 그 PC 에서만 달라진다(ZONE-01, MON-01).
    /// </summary>
    public static string Config(string extra = "") =>
        """{ "logLevel": "debug", "updateCheckEnabled": false, "monitors": [ { "monitor": "landscape", "layouts": ["2 columns", "3 columns", "2x2", "main + 2"] }, { "monitor": "portrait", "layouts": ["2 rows", "3 rows"] } ]"""
        + extra + " }";

    public static void WriteConfig(string json) =>
        File.WriteAllText(Path.Combine(_work, "Tessella_config.json"), json, new UTF8Encoding(false));

    private readonly record struct Res(uint Gdi, uint User, long PrivateMb)
    {
        public override string ToString() => $"gdi={Gdi} user={User} privateMB={PrivateMb}";
    }

    private static Res Resources()
    {
        if (_tessella is null || _tessella.HasExited) return default;
        _tessella.Refresh();
        var h = new HANDLE(_tessella.Handle);
        return new Res(PInvoke.GetGuiResources(h, Windows.Win32.System.Threading.GET_GUI_RESOURCES_FLAGS.GR_GDIOBJECTS), PInvoke.GetGuiResources(h, Windows.Win32.System.Threading.GET_GUI_RESOURCES_FLAGS.GR_USEROBJECTS), _tessella.PrivateMemorySize64 / (1024 * 1024));
    }

    public static string StatePath => Path.Combine(_work, "Tessella_state.json");

    public static string ReadState() => File.Exists(StatePath) ? File.ReadAllText(StatePath) : "";

    /// <summary>트레이 메뉴 명령(테스트 실행 전용 통로 — TessellaApp.WmTestCommand).</summary>
    public static void Command(uint cmd)
    {
        foreach (HWND h in FindWindows((uint)_tessella!.Id, "Tessella.Main")) PInvoke.PostMessage(h, PInvoke.WM_APP + 50, cmd, 0);
        Thread.Sleep(600);
    }

    public static void Restart(bool kill)
    {
        if (kill) { _tessella!.Kill(); _tessella.WaitForExit(5000); }
        else StopQuiet();
        StartTessella();
    }

    public static void StopQuiet()
    {
        if (_tessella is null || _tessella.HasExited) return;
        foreach (HWND h in FindWindows((uint)_tessella.Id, "Tessella.Main")) PInvoke.PostMessage(h, PInvoke.WM_CLOSE, 0, 0);
        _tessella.WaitForExit(5000);
    }

    public static void StartTessella()
    {
        int before = Count(ReadLogSafe(), "] running");
        var psi = new ProcessStartInfo(Path.Combine(_work, "Tessella.exe"), "--instance-tag e2e") { UseShellExecute = false, WorkingDirectory = _work };
        psi.Environment["TESSELLA_NO_DIALOGS"] = "1";
        _tessella = Process.Start(psi);
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 10_000)
        {
            if (File.Exists(_log) && Count(ReadLog(), "] running") > before) return;
            Thread.Sleep(100);
        }
        throw new InvalidOperationException("Tessella did not start");
    }

    private static string ReadLogSafe() => File.Exists(_log) ? ReadLog() : "";

    public static string ReadLog()
    {
        try
        {
            using var fs = new FileStream(_log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var r = new StreamReader(fs);
            return r.ReadToEnd();
        }
        catch (IOException) { return ""; }
    }

    private static void StopTessella()
    {
        if (_tessella is null || _tessella.HasExited) return;
        foreach (HWND h in FindWindows((uint)_tessella.Id, "Tessella.Main")) PInvoke.PostMessage(h, PInvoke.WM_CLOSE, 0, 0);
        if (!_tessella.WaitForExit(5000))
        {
            Results.Add(("tessella-exits-on-close", false, "did not exit within 5s"));
            _tessella.Kill();
        }
        else Results.Add(("tessella-exits-on-close", _tessella.ExitCode == 0, $"exit code {_tessella.ExitCode}"));
    }

    [ThreadStatic] private static List<HWND>? _found;
    [ThreadStatic] private static uint _findPid;

    private static List<HWND> FindWindows(uint pid, string cls)
    {
        _found = [];
        _findPid = pid;
        PInvoke.EnumWindows(&EnumCb, 0);
        var list = new List<HWND>();
        Span<char> buf = stackalloc char[256];
        foreach (var h in _found)
        {
            int n = PInvoke.GetClassName(h, buf);
            if (new string(buf[..n]) == cls) list.Add(h);
        }
        return list;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static BOOL EnumCb(HWND h, LPARAM l)
    {
        uint pid = 0;
        PInvoke.GetWindowThreadProcessId(h, &pid);
        if (pid == _findPid) _found!.Add(h);
        return true;
    }

    [ThreadStatic] private static List<Monitor>? _mons;

    private static List<Monitor> ReadMonitors()
    {
        _mons = [];
        PInvoke.EnumDisplayMonitors(HDC.Null, (RECT*)null, &MonCb, 0);
        return _mons.OrderByDescending(m => m.Primary).ToList();
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static BOOL MonCb(HMONITOR hm, HDC dc, RECT* r, LPARAM l)
    {
        var mi = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        PInvoke.GetMonitorInfo(hm, &mi);
        uint dx = 96, dy = 96;
        PInvoke.GetDpiForMonitor(hm, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, &dx, &dy);
        _mons!.Add(new Monitor(new Rect(mi.rcMonitor.left, mi.rcMonitor.top, mi.rcMonitor.right, mi.rcMonitor.bottom),
            new Rect(mi.rcWork.left, mi.rcWork.top, mi.rcWork.right, mi.rcWork.bottom), dx, (mi.dwFlags & 1) != 0));
        return true;
    }
}
