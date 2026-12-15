// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using Tessella.Core.Geometry;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Tessella.Core.Windowing;

/// <summary>창 하나에 대한 Win32 조회 도우미. 다른 프로세스의 창에 메시지를 보내지 않는 조회만 둔다.</summary>
internal static unsafe class Win32Window
{
    public static string GetClassName(HWND hwnd)
    {
        Span<char> buf = stackalloc char[256];
        int len = PInvoke.GetClassName(hwnd, buf);
        return len > 0 ? new string(buf[..len]) : "";
    }

    public static WINDOW_STYLE GetStyle(HWND hwnd) => (WINDOW_STYLE)(uint)PInvoke.GetWindowLongPtr(hwnd, WINDOW_LONG_PTR_INDEX.GWL_STYLE);

    public static WINDOW_EX_STYLE GetExStyle(HWND hwnd) => (WINDOW_EX_STYLE)(uint)PInvoke.GetWindowLongPtr(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);

    public static HWND GetOwner(HWND hwnd) => PInvoke.GetWindow(hwnd, GET_WINDOW_CMD.GW_OWNER);

    public static uint GetProcessId(HWND hwnd)
    {
        uint pid = 0;
        PInvoke.GetWindowThreadProcessId(hwnd, &pid);
        return pid;
    }

    public static RectI GetWindowRect(HWND hwnd)
    {
        return PInvoke.GetWindowRect(hwnd, out RECT r) ? RectI.From(r) : default;
    }

    /// <summary>
    /// 창의 실제 보이는 영역(DWMWA_EXTENDED_FRAME_BOUNDS). Windows 10/11 의 보이지 않는 리사이즈 테두리를 뺀 값이다
    /// (CLAUDE.md 구현 원칙, docs/portable-design.md 6절). 실패하면 GetWindowRect 로 대신한다.
    /// </summary>
    public static RectI GetFrameBounds(HWND hwnd)
    {
        RECT r;
        if (PInvoke.DwmGetWindowAttribute(hwnd, DWMWINDOWATTRIBUTE.DWMWA_EXTENDED_FRAME_BOUNDS, &r, (uint)sizeof(RECT)).Succeeded)
        {
            var rect = RectI.From(r);
            if (!rect.IsEmpty) return rect;
        }
        return GetWindowRect(hwnd);
    }

    /// <summary>다른 가상 데스크톱에 있거나 시스템이 숨긴(cloaked) 창인가(docs/portable-design.md 9절).</summary>
    public static bool IsCloaked(HWND hwnd)
    {
        uint cloaked = 0;
        return PInvoke.DwmGetWindowAttribute(hwnd, DWMWINDOWATTRIBUTE.DWMWA_CLOAKED, &cloaked, sizeof(uint)).Succeeded && cloaked != 0;
    }

    /// <summary>
    /// 완전히 투명한 레이어드 창인가(MAG-01 「보이지 않는 창」). 알파 0 이거나, 클릭이 통과하는 레이어드 창
    /// (WS_EX_LAYERED + WS_EX_TRANSPARENT — 화면 덮개·오버레이)이면 붙을 후보에서 뺀다.
    /// </summary>
    public static bool IsInvisibleLayered(HWND hwnd, WINDOW_EX_STYLE exStyle)
    {
        if ((exStyle & WINDOW_EX_STYLE.WS_EX_LAYERED) == 0) return false;
        if ((exStyle & WINDOW_EX_STYLE.WS_EX_TRANSPARENT) != 0) return true;
        byte alpha = 255;
        LAYERED_WINDOW_ATTRIBUTES_FLAGS flags = 0;
        if (PInvoke.GetLayeredWindowAttributes(hwnd, null, &alpha, &flags))
        {
            return (flags & LAYERED_WINDOW_ATTRIBUTES_FLAGS.LWA_ALPHA) != 0 && alpha == 0;
        }
        return false;
    }

    /// <summary>창 rect 와 프레임 rect 의 차이(보이지 않는 테두리). SetWindowPos 좌표를 계산할 때 쓴다.</summary>
    public static (int Left, int Top, int Right, int Bottom) GetInvisibleBorder(HWND hwnd)
    {
        RectI window = GetWindowRect(hwnd);
        RectI frame = GetFrameBounds(hwnd);
        return (frame.Left - window.Left, frame.Top - window.Top, window.Right - frame.Right, window.Bottom - frame.Bottom);
    }

    public static string FormatHandle(HWND hwnd) => $"0x{(nint)hwnd.Value:X}";

    public static int LastError => Marshal.GetLastPInvokeError();
}
