// SPDX-License-Identifier: GPL-3.0-or-later

using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Tessella.E2E;

/// <summary>
/// 결정용 실험(Tessella 없이 Windows 동작만 잰다). <c>--experiments</c> 로 돌린다.
/// 결과는 docs/features.md CFG-07 「P2 에서 실험」 항목의 근거가 된다.
/// </summary>
internal static unsafe class Experiments
{
    public static List<Scenario> All() =>
    [
        new("EXP snap control: drag to right screen edge with Windows Snap on", c =>
        {
            bool on = GetArranging();
            var (arranged, frame) = DragToRightEdge(c);
            return (on && arranged, $"arranging={on} arranged={arranged} frame={frame}");
        }),
        new("EXP CFG-07 non-persistent off stops edge snap", c =>
        {
            bool before = GetArranging();
            SetArranging(false, persist: false);
            Thread.Sleep(300);
            bool now = GetArranging();
            var (arranged, frame) = DragToRightEdge(c);
            SetArranging(before, persist: false);
            Thread.Sleep(300);
            return (!now ? !arranged : false, $"value-after-set={now} arranged={arranged} frame={frame} restored={GetArranging()}");
        }),
        new("EXP CFG-07 side effect: Win+Left while off", c =>
        {
            bool before = GetArranging();
            SetArranging(false, persist: false);
            Thread.Sleep(300);
            var a = c.Window(Rect.Xywh(c.Wa.Left + 800, c.Wa.Top + 200, 600, 400));
            c.Ui.Activate(a);
            Thread.Sleep(200);
            var start = c.F(a);
            Input.Key(0x5B, false); Thread.Sleep(30); Input.Press(0x25); Input.Key(0x5B, true); // Win+←
            Thread.Sleep(800);
            var f = c.F(a);
            bool arranged = PInvoke.IsWindowArranged(a);
            SetArranging(before, persist: false);
            Thread.Sleep(300);
            // 결과는 사실 기록용 — 통과/실패가 아니라 무엇이 일어났는지 본다.
            return (true, $"win+left with snap off: moved={(f != start)} arranged={arranged} frame={f}");
        }),
        new("EXP CFG-07 side effect: Win+Left while on (control)", c =>
        {
            var a = c.Window(Rect.Xywh(c.Wa.Left + 800, c.Wa.Top + 200, 600, 400));
            c.Ui.Activate(a);
            Thread.Sleep(200);
            var start = c.F(a);
            Input.Key(0x5B, false); Thread.Sleep(30); Input.Press(0x25); Input.Key(0x5B, true);
            Thread.Sleep(800);
            var f = c.F(a);
            return (true, $"win+left with snap on: moved={(f != start)} arranged={PInvoke.IsWindowArranged(a)} frame={f}");
        }),
    ];

    private static (bool Arranged, Rect Frame) DragToRightEdge(Ctx c)
    {
        var a = c.Window(Rect.Xywh(c.Wa.Right - 900, c.Wa.Top + 300, 600, 400));
        var (x, y) = c.Caption(a);
        c.Ui.Activate(a);
        Input.Drag(x, y, c.Primary.Bounds.Right - 1, y, steps: 30, release: false);
        // 화면 끝에 닿은 채 잠시 머문다 — Windows 는 끝에 닿고 조금 지나야 스냅 자리를 보인다.
        for (int i = 0; i < 10; i++) { Input.MoveTo(c.Primary.Bounds.Right - 1, y + (i % 2)); Thread.Sleep(80); }
        Input.LeftUp();
        Thread.Sleep(1200); // 스냅 애니메이션·도우미(Snap Assist)
        bool arranged = PInvoke.IsWindowArranged(a);
        var f = c.F(a);
        // Snap Assist 가 떴으면 닫는다.
        Input.Press(0x1B);
        Thread.Sleep(200);
        return (arranged, f);
    }

    public static bool GetArranging()
    {
        int v = 1;
        PInvoke.SystemParametersInfo(SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETWINARRANGING, 0, &v, 0);
        return v != 0;
    }

    public static void SetArranging(bool on, bool persist)
    {
        var flags = SYSTEM_PARAMETERS_INFO_UPDATE_FLAGS.SPIF_SENDCHANGE;
        if (persist) flags |= SYSTEM_PARAMETERS_INFO_UPDATE_FLAGS.SPIF_UPDATEINIFILE;
        PInvoke.SystemParametersInfo(SYSTEM_PARAMETERS_INFO_ACTION.SPI_SETWINARRANGING, on ? 1u : 0u, null, flags);
    }
}
