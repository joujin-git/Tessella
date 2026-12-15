// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Tessella.E2E;

internal readonly record struct Rect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
    public static Rect Xywh(int x, int y, int w, int h) => new(x, y, x + w, y + h);
    public Rect Offset(int dx, int dy) => new(Left + dx, Top + dy, Right + dx, Bottom + dy);
    public override string ToString() => $"[{Left},{Top} {Width}x{Height}]";
}

internal enum TestWindowKind
{
    /// <summary>보통 창(크기 조절 가능, 제목 표시줄).</summary>
    Normal,

    /// <summary>크기 고정 창(대화 상자 모양 — 구역 대상 아님).</summary>
    Fixed,

    /// <summary>KoEnVue 표시기처럼 끌어 옮기는 도구 창(WS_EX_TOOLWINDOW + HTCAPTION).</summary>
    Tool,

    /// <summary>뒤에 깔아 사용자 창을 가리는 최대화 창(붙을 후보 아님).</summary>
    Backdrop,
}

/// <summary>테스트 창 하나가 받은 메시지 수(끄는 중 오른쪽 버튼이 새는지 본다 — ZONE-01).</summary>
internal sealed class MessageCounts
{
    public int RButtonDown;
    public int RButtonUp;
    public int ContextMenu;
    public void Reset() => RButtonDown = RButtonUp = ContextMenu = 0;
    public override string ToString() => $"rdown={RButtonDown} rup={RButtonUp} ctx={ContextMenu}";
}

/// <summary>
/// 테스트 창을 가진 UI 스레드. 창은 이 스레드에서 만들고 메시지를 처리한다(Windows 끌기 루프가 이 스레드에서 돈다).
/// 테스트 본체(다른 스레드)는 <see cref="Invoke{T}"/> 로 일을 맡긴다.
/// </summary>
internal sealed unsafe class TestUi : IDisposable
{
    private const uint WmInvoke = PInvoke.WM_APP + 10;
    private const string ClassNormal = "TessellaE2E.Window";

    private static readonly ConcurrentDictionary<nint, MessageCounts> Counts = new();
    private static readonly ConcurrentDictionary<nint, TestWindowKind> Kinds = new();
    private readonly ConcurrentQueue<Action> _queue = new();
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new();
    private uint _threadId;

    public TestUi()
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "E2E.UI" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        _ready.Wait();
    }

    public T Invoke<T>(Func<T> f)
    {
        T result = default!;
        Exception? error = null;
        using var done = new ManualResetEventSlim();
        _queue.Enqueue(() =>
        {
            try { result = f(); }
            catch (Exception ex) { error = ex; }
            finally { done.Set(); }
        });
        PInvoke.PostThreadMessage(_threadId, WmInvoke, 0, 0);
        if (!done.Wait(10_000)) throw new TimeoutException("UI thread did not respond");
        if (error is not null) throw error;
        return result;
    }

    public void Invoke(Action a) => Invoke(() => { a(); return 0; });

    private void Run()
    {
        _threadId = PInvoke.GetCurrentThreadId();
        PInvoke.PeekMessage(out _, HWND.Null, 0, 0, PEEK_MESSAGE_REMOVE_TYPE.PM_NOREMOVE);
        fixed (char* name = ClassNormal)
        {
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = &WndProc,
                hInstance = (HINSTANCE)PInvoke.GetModuleHandle((char*)null).Value,
                lpszClassName = name,
                hbrBackground = new Windows.Win32.Graphics.Gdi.HBRUSH((nint)(5 + 1)), // COLOR_WINDOW+1
            };
            PInvoke.RegisterClassEx(&wc);
        }
        _ready.Set();
        while (PInvoke.GetMessage(out MSG msg, HWND.Null, 0, 0) > 0)
        {
            if (msg.message == WmInvoke && msg.hwnd.IsNull)
            {
                while (_queue.TryDequeue(out var a)) a();
                continue;
            }
            PInvoke.TranslateMessage(in msg);
            PInvoke.DispatchMessage(in msg);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT WndProc(HWND hwnd, uint msg, WPARAM w, LPARAM l)
    {
        nint key = (nint)hwnd.Value;
        if (Counts.TryGetValue(key, out var c))
        {
            switch (msg)
            {
                case PInvoke.WM_RBUTTONDOWN or PInvoke.WM_NCRBUTTONDOWN: Interlocked.Increment(ref c.RButtonDown); break;
                case PInvoke.WM_RBUTTONUP or PInvoke.WM_NCRBUTTONUP: Interlocked.Increment(ref c.RButtonUp); break;
                case PInvoke.WM_CONTEXTMENU: Interlocked.Increment(ref c.ContextMenu); return (LRESULT)0;
            }
        }
        if (msg == PInvoke.WM_NCHITTEST && Kinds.TryGetValue(key, out var kind) && kind == TestWindowKind.Tool)
            return (LRESULT)2; // HTCAPTION — 어디를 끌어도 창이 옮겨진다(KoEnVue 표시기와 같은 Windows 기본 끌기)
        return PInvoke.DefWindowProc(hwnd, msg, w, l);
    }

    /// <summary>프레임(보이는 영역)이 <paramref name="frame"/> 인 창을 만든다.</summary>
    public HWND Create(Rect frame, TestWindowKind kind, string title = "Tessella E2E")
    {
        return Invoke(() =>
        {
            WINDOW_STYLE style = kind switch
            {
                TestWindowKind.Fixed => WINDOW_STYLE.WS_CAPTION | WINDOW_STYLE.WS_SYSMENU | WINDOW_STYLE.WS_POPUP,
                TestWindowKind.Tool => WINDOW_STYLE.WS_POPUP | WINDOW_STYLE.WS_BORDER,
                _ => WINDOW_STYLE.WS_OVERLAPPEDWINDOW,
            };
            WINDOW_EX_STYLE ex = kind switch
            {
                TestWindowKind.Fixed => WINDOW_EX_STYLE.WS_EX_DLGMODALFRAME,
                TestWindowKind.Tool => WINDOW_EX_STYLE.WS_EX_TOOLWINDOW | WINDOW_EX_STYLE.WS_EX_TOPMOST,
                _ => 0,
            };
            HWND h = PInvoke.CreateWindowEx(ex, ClassNormal, title, style, frame.Left, frame.Top, frame.Width, frame.Height, HWND.Null, null, null, null);
            if (h.IsNull) throw new InvalidOperationException($"CreateWindowEx failed {Marshal.GetLastPInvokeError()}");
            Counts[(nint)h.Value] = new MessageCounts();
            Kinds[(nint)h.Value] = kind;
            if (kind == TestWindowKind.Backdrop)
            {
                PInvoke.ShowWindow(h, SHOW_WINDOW_CMD.SW_SHOWMAXIMIZED);
                return h;
            }
            PInvoke.ShowWindow(h, SHOW_WINDOW_CMD.SW_SHOWNORMAL);
            SetFrameCore(h, frame);
            PInvoke.SetForegroundWindow(h);
            return h;
        });
    }

    public void SetFrame(HWND h, Rect frame) => Invoke(() => SetFrameCore(h, frame));

    private static void SetFrameCore(HWND h, Rect frame)
    {
        PInvoke.GetWindowRect(h, out RECT wr);
        Rect f = Frame(h);
        int bl = f.Left - wr.left, bt = f.Top - wr.top, br = wr.right - f.Right, bb = wr.bottom - f.Bottom;
        PInvoke.SetWindowPos(h, HWND.Null, frame.Left - bl, frame.Top - bt, frame.Width + bl + br, frame.Height + bt + bb,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
    }

    public void Activate(HWND h) => Invoke(() =>
    {
        PInvoke.SetForegroundWindow(h);
        PInvoke.BringWindowToTop(h);
    });

    public void Destroy(HWND h) => Invoke(() =>
    {
        Counts.TryRemove((nint)h.Value, out _);
        Kinds.TryRemove((nint)h.Value, out _);
        PInvoke.DestroyWindow(h);
    });

    public static MessageCounts CountsOf(HWND h) => Counts.TryGetValue((nint)h.Value, out var c) ? c : new MessageCounts();

    public static Rect Frame(HWND h)
    {
        RECT r;
        if (PInvoke.DwmGetWindowAttribute(h, DWMWINDOWATTRIBUTE.DWMWA_EXTENDED_FRAME_BOUNDS, &r, (uint)sizeof(RECT)).Succeeded)
            return new Rect(r.left, r.top, r.right, r.bottom);
        PInvoke.GetWindowRect(h, out r);
        return new Rect(r.left, r.top, r.right, r.bottom);
    }

    public void Dispose()
    {
        PInvoke.PostThreadMessage(_threadId, PInvoke.WM_QUIT, 0, 0);
        _thread.Join(2000);
    }
}
