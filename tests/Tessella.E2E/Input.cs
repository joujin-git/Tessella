// SPDX-License-Identifier: GPL-3.0-or-later

using Windows.Win32;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Tessella.E2E;

/// <summary>실제 입력 흉내(SendInput). 물리 버튼 기준 — 버튼 바꿈 설정이면 Windows 가 바꿔 해석한다.</summary>
internal static unsafe class Input
{
    public static int StepDelayMs { get; set; } = 8;

    /// <summary>왼손잡이 설정(버튼 바꿈) 시험 — 주 버튼이 물리 오른쪽, 보조 버튼이 물리 왼쪽이 된다.</summary>
    public static bool Swapped { get; set; }

    public static void MoveTo(int x, int y)
    {
        int vx = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_XVIRTUALSCREEN);
        int vy = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_YVIRTUALSCREEN);
        int vw = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXVIRTUALSCREEN);
        int vh = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CYVIRTUALSCREEN);
        var input = new INPUT { type = INPUT_TYPE.INPUT_MOUSE };
        input.Anonymous.mi.dx = (int)Math.Round((x - vx) * 65535.0 / (vw - 1));
        input.Anonymous.mi.dy = (int)Math.Round((y - vy) * 65535.0 / (vh - 1));
        input.Anonymous.mi.dwFlags = MOUSE_EVENT_FLAGS.MOUSEEVENTF_MOVE | MOUSE_EVENT_FLAGS.MOUSEEVENTF_ABSOLUTE | MOUSE_EVENT_FLAGS.MOUSEEVENTF_VIRTUALDESK;
        PInvoke.SendInput(1, &input, sizeof(INPUT));
        // 정규화 좌표의 반올림 오차를 바로잡는다.
        PInvoke.GetCursorPos(out var p);
        if (p.X != x || p.Y != y) PInvoke.SetCursorPos(x, y);
    }

    public static void Button(MOUSE_EVENT_FLAGS flag)
    {
        var input = new INPUT { type = INPUT_TYPE.INPUT_MOUSE };
        input.Anonymous.mi.dwFlags = flag;
        PInvoke.SendInput(1, &input, sizeof(INPUT));
    }

    // 이름은 「주 버튼(Left…)·보조 버튼(Right…)」 뜻이다. 버튼 바꿈이면 물리 버튼을 바꿔 보낸다.
    public static void LeftDown() => Button(Swapped ? MOUSE_EVENT_FLAGS.MOUSEEVENTF_RIGHTDOWN : MOUSE_EVENT_FLAGS.MOUSEEVENTF_LEFTDOWN);
    public static void LeftUp() => Button(Swapped ? MOUSE_EVENT_FLAGS.MOUSEEVENTF_RIGHTUP : MOUSE_EVENT_FLAGS.MOUSEEVENTF_LEFTUP);
    public static void RightDown() => Button(Swapped ? MOUSE_EVENT_FLAGS.MOUSEEVENTF_LEFTDOWN : MOUSE_EVENT_FLAGS.MOUSEEVENTF_RIGHTDOWN);
    public static void RightUp() => Button(Swapped ? MOUSE_EVENT_FLAGS.MOUSEEVENTF_LEFTUP : MOUSE_EVENT_FLAGS.MOUSEEVENTF_RIGHTUP);

    public static void RightClick()
    {
        RightDown();
        Thread.Sleep(40);
        RightUp();
        Thread.Sleep(60);
    }

    public static void Key(ushort vk, bool up)
    {
        var input = new INPUT { type = INPUT_TYPE.INPUT_KEYBOARD };
        input.Anonymous.ki.wVk = (VIRTUAL_KEY)vk;
        input.Anonymous.ki.dwFlags = up ? KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP : 0;
        PInvoke.SendInput(1, &input, sizeof(INPUT));
    }

    public static void Press(ushort vk)
    {
        Key(vk, false);
        Thread.Sleep(20);
        Key(vk, true);
        Thread.Sleep(40);
    }

    /// <summary>
    /// (fromX, fromY) 에서 눌러 (toX, toY) 까지 끈다. <paramref name="atEnd"/> 는 놓기 직전에 할 일(오른쪽 버튼 등).
    /// </summary>
    public static void Drag(int fromX, int fromY, int toX, int toY, int steps = 24, Action? atEnd = null, bool release = true)
    {
        MoveTo(fromX, fromY);
        Thread.Sleep(60);
        LeftDown();
        Thread.Sleep(80);
        for (int i = 1; i <= steps; i++)
        {
            int x = fromX + (int)Math.Round((toX - fromX) * (double)i / steps);
            int y = fromY + (int)Math.Round((toY - fromY) * (double)i / steps);
            MoveTo(x, y);
            Thread.Sleep(StepDelayMs);
        }
        MoveTo(toX, toY);
        Thread.Sleep(80);
        atEnd?.Invoke();
        if (release)
        {
            LeftUp();
        }
    }
}
