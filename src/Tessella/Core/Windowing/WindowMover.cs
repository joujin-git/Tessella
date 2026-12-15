// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using Tessella.Core.Geometry;
using Tessella.Core.Logging;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Tessella.Core.Windowing;

/// <summary>
/// 다른 프로세스의 창을 옮긴다. <c>SWP_ASYNCWINDOWPOS</c> 로 응답 없는 창 때문에 Tessella 가 멈추지 않게 한다(docs/portable-design.md 3절).
/// 좌표는 프레임(보이는 영역) 기준으로 받고, 보이지 않는 리사이즈 테두리만큼 넓혀 SetWindowPos 에 넘긴다(6절).
/// 위치·크기만 바꾸므로 저널 대상이 아니다(포터블 규칙 6 — docs/portable-design.md 5절).
/// </summary>
internal static class WindowMover
{
    private const SET_WINDOW_POS_FLAGS Common =
        SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_NOOWNERZORDER | SET_WINDOW_POS_FLAGS.SWP_ASYNCWINDOWPOS;

    /// <summary>크기는 그대로 두고 (dx, dy) 만큼 옮긴다.</summary>
    public static bool MoveBy(HWND hwnd, int dx, int dy)
    {
        RectI w = Win32Window.GetWindowRect(hwnd);
        if (w.IsEmpty) return false;
        bool ok = PInvoke.SetWindowPos(hwnd, HWND.Null, w.Left + dx, w.Top + dy, 0, 0, Common | SET_WINDOW_POS_FLAGS.SWP_NOSIZE);
        if (!ok) Log.Warn($"SetWindowPos(move) {Win32Window.FormatHandle(hwnd)} failed: {Marshal.GetLastPInvokeError()}");
        return ok;
    }

    /// <summary>프레임이 <paramref name="frame"/> 이 되게 옮기고 크기를 바꾼다.</summary>
    public static bool SetFrame(HWND hwnd, RectI frame)
    {
        var (bl, bt, br, bb) = Win32Window.GetInvisibleBorder(hwnd);
        // 테두리 값이 이상하면(창이 아직 그려지지 않음 등) 0 으로 본다.
        if (bl is < 0 or > 64) bl = 0;
        if (bt is < 0 or > 64) bt = 0;
        if (br is < 0 or > 64) br = 0;
        if (bb is < 0 or > 64) bb = 0;
        int x = frame.Left - bl, y = frame.Top - bt;
        int w = frame.Width + bl + br, h = frame.Height + bt + bb;
        bool ok = PInvoke.SetWindowPos(hwnd, HWND.Null, x, y, w, h, Common);
        if (!ok) Log.Warn($"SetWindowPos(frame) {Win32Window.FormatHandle(hwnd)} failed: {Marshal.GetLastPInvokeError()}");
        return ok;
    }
}
