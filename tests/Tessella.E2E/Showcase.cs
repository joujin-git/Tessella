// SPDX-License-Identifier: GPL-3.0-or-later

using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace Tessella.E2E;

/// <summary>
/// 화면 모양 확인용(<c>--showcase &lt;폴더&gt;</c>) — 끌기를 놓지 않은 채 미리보기 테두리·구역 표시를 화면 캡처(BMP)로 남긴다.
/// 반투명(레이어드) 창도 찍히게 CAPTUREBLT 로 복사한다. 통과·실패를 가리지 않는다(사람이 그림을 본다).
/// </summary>
internal static unsafe class Showcase
{
    public static void Run(Ctx c, string outDir)
    {
        Directory.CreateDirectory(outDir);
        var b = c.Window(Rect.Xywh(c.Wa.Left + 700, c.Wa.Top + 250, 600, 450));
        var a = c.Window(Rect.Xywh(c.Wa.Left + 1450, c.Wa.Top + 320, 600, 400));
        var fb = c.F(b);
        c.Ui.Activate(a);
        Thread.Sleep(200);
        var (x, y) = c.Caption(a);
        var fa = c.F(a);
        // A 의 왼쪽을 B 오른쪽 +7, 윗변을 B 윗변 +6 에 두고 놓지 않는다 → 미리보기 테두리(붙을 자리)가 보인다.
        int dx = fb.Right + 7 - fa.Left, dy = fb.Top + 6 - fa.Top;
        Input.Drag(x, y, x + dx, y + dy, release: false);
        Thread.Sleep(700);
        Capture(new Rect(fb.Left - 60, fb.Top - 60, fb.Right + 700, fb.Bottom + 120), Path.Combine(outDir, "1-preview.bmp"));

        Input.RightClick(); // 구역: 1번 레이아웃
        Thread.Sleep(450);  // 순번 점이 보이는 동안
        Capture(c.Wa, Path.Combine(outDir, "2-zones-layout1-indicator.bmp"));
        Input.RightClick(); // 2번 레이아웃
        Thread.Sleep(1600); // 순번 점이 사라진 뒤
        Input.MoveTo(c.Wa.Left + c.Wa.Width / 2, c.Wa.Top + c.Wa.Height / 2);
        Thread.Sleep(300);
        Capture(c.Wa, Path.Combine(outDir, "3-zones-layout2-highlight.bmp"));
        for (int i = 0; i < 3; i++) { Input.RightClick(); Thread.Sleep(80); } // 끔까지
        Input.LeftUp();
        Thread.Sleep(Ctx.SettleMs);
        c.Forget(a);
        Console.WriteLine($"showcase images in {outDir}");
    }

    /// <summary>화면 영역을 24비트 BMP 로 저장한다(외부 라이브러리 없이).</summary>
    private static void Capture(Rect r, string path)
    {
        int w = r.Width, h = r.Height;
        HDC screen = PInvoke.GetDC(HWND.Null);
        HDC mem = PInvoke.CreateCompatibleDC(screen);
        HBITMAP bmp = PInvoke.CreateCompatibleBitmap(screen, w, h);
        HGDIOBJ old = PInvoke.SelectObject(mem, (HGDIOBJ)bmp.Value);
        // CAPTUREBLT — 레이어드 창(Tessella 미리보기·구역)까지 찍는다.
        PInvoke.BitBlt(mem, 0, 0, w, h, screen, r.Left, r.Top, ROP_CODE.SRCCOPY | ROP_CODE.CAPTUREBLT);
        var bmi = new BITMAPINFO();
        bmi.bmiHeader.biSize = (uint)sizeof(BITMAPINFOHEADER);
        bmi.bmiHeader.biWidth = w;
        bmi.bmiHeader.biHeight = h; // 아래에서 위(BMP 기본)
        bmi.bmiHeader.biPlanes = 1;
        bmi.bmiHeader.biBitCount = 24;
        int stride = (w * 3 + 3) & ~3;
        var pixels = new byte[stride * h];
        fixed (byte* p = pixels) PInvoke.GetDIBits(mem, bmp, 0, (uint)h, p, &bmi, DIB_USAGE.DIB_RGB_COLORS);
        PInvoke.SelectObject(mem, old);
        PInvoke.DeleteObject((HGDIOBJ)bmp.Value);
        PInvoke.DeleteDC(mem);
        PInvoke.ReleaseDC(HWND.Null, screen);

        using var fs = File.Create(path);
        using var bw = new BinaryWriter(fs);
        bw.Write((byte)'B'); bw.Write((byte)'M');
        bw.Write(14 + 40 + pixels.Length); bw.Write(0); bw.Write(14 + 40);
        bw.Write(40); bw.Write(w); bw.Write(h); bw.Write((short)1); bw.Write((short)24); bw.Write(0); bw.Write(pixels.Length); bw.Write(2835); bw.Write(2835); bw.Write(0); bw.Write(0);
        bw.Write(pixels);
    }
}
