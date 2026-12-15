// SPDX-License-Identifier: GPL-3.0-or-later
//
// Tessella 아이콘 생성기. 2026-12-15 사용자 확정 디자인을 크기마다 픽셀에 맞춰 다시 그린다.
//   - 직소 퍼즐 4조각, 바깥 모서리만 둥글게, 배경 없음
//   - 대각선 대비 색 배치: 왼쪽 위 호박 · 오른쪽 위 하늘 · 왼쪽 아래 보라 · 오른쪽 아래 산호
//   - 그러데이션은 아이콘 한가운데가 연하고 바깥이 진한 방사형(네 조각이 같은 중심을 쓴다)
//   - 조각 사이 틈은 실제로 투명하다(밝은·어두운 작업 표시줄 모두에서 틈이 배경색으로 보인다)
//
// 작은 크기(16~40px)는 틈이 픽셀 한 줄에 딱 맞도록 바깥 정사각형 폭을 홀짝에 맞춘다(픽셀 맞춤).
// 사용: dotnet run --project tools/IconGen -- <출력.ico> [--preview <미리보기.png>]
//       dotnet run --project tools/IconGen -- --compare16 <비교.png>   (16px 픽셀 맞춤 후보 비교)

using System.IO.Compression;

namespace Tessella.IconGen;

internal readonly record struct Vec(double X, double Y);

/// <summary>64 단위 설계 좌표로 적은 디자인. 바깥 정사각형은 (4,4)–(60,60), 칸 하나는 28.</summary>
internal static class Design
{
    // 틈·돌기는 2026-12-15 사용자 요청으로 두 번 키웠다: 1.8·1.0 → 2.3·1.12 → 2.8·1.22(지금). Versions 참고.
    public const double Outer0 = 4, OuterSize = 56, CornerRadius = 9, SeamUnits = 2.8, KnobBase = 1.22;
    public const double GradCenter = 32, GradRadius = 39;

    // 조각 순서: 왼쪽 위, 오른쪽 위, 왼쪽 아래, 오른쪽 아래.
    // 변 순서: 위, 오른쪽, 아래, 왼쪽. 1 = 돌기(바깥으로), -1 = 홈(안으로), 0 = 평평. 이웃 조각끼리 서로 맞물린다.
    public static readonly int[][] Edges = [[0, 1, -1, 0], [0, 0, 1, -1], [1, -1, 0, 0], [-1, 0, 0, 1]];

    // 둥글게 할 바깥 모서리(0 = 왼쪽 위, 1 = 오른쪽 위, 2 = 오른쪽 아래, 3 = 왼쪽 아래 꼭짓점).
    public static readonly int[] RoundCorner = [0, 1, 3, 2];

    // 그러데이션 정지점(가운데 0 → 바깥 1). 「은은하게」와 「중간」의 사이 단계(2026-12-15 확정).
    public static readonly (double Offset, uint Rgb)[][] Stops =
    [
        [(0, 0xFEECA8), (0.45, 0xFAC23A), (1, 0xF07B0C)], // 호박
        [(0, 0xCDECFE), (0.45, 0x58B4F6), (1, 0x2158E1)], // 하늘
        [(0, 0xF2DEFF), (0.45, 0xC188F9), (1, 0x802EE1)], // 보라
        [(0, 0xFFD8DC), (0.45, 0xFB7F92), (1, 0xD9284D)], // 산호
    ];

    // 직소 돌기 한 개의 모양. 변을 따라가는 위치 t(0~1)와 바깥쪽 높이 n(변 길이 비율)의 3차 베지어 네 개.
    // 목이 잘록하고(0.38~0.62) 머리가 둥근(0.32~0.68, 높이 0.28) 버섯 모양이며, t=0.5 를 기준으로 좌우 대칭이라
    // 이웃 조각이 같은 변을 반대 방향으로 그려도 똑같이 맞물린다.
    public static readonly (double T, double N)[] KnobStart = [(0.34, 0)];
    public static readonly (double T, double N)[][] KnobCubics =
    [
        [(0.40, 0), (0.42, 0.06), (0.38, 0.10)],
        [(0.32, 0.18), (0.40, 0.28), (0.50, 0.28)],
        [(0.60, 0.28), (0.68, 0.18), (0.62, 0.10)],
        [(0.58, 0.06), (0.60, 0), (0.66, 0)],
    ];
}

/// <summary>조각 네 개의 윤곽을 꺾은선으로 만든다(설계 좌표).</summary>
internal static class Geometry
{
    private const int CurveSteps = 24;

    /// <param name="knobScale">돌기 크기 배율. 작은 아이콘에서 돌기의 목이 틈에 깎여 끊어지지 않도록 키운다.</param>
    public static List<Vec>[] BuildPieces(double knobScale = 1.0)
    {
        double o = Design.Outer0, c = Design.OuterSize / 2;
        (double X, double Y)[] origins = [(o, o), (o + c, o), (o, o + c), (o + c, o + c)];
        var pieces = new List<Vec>[4];
        for (int i = 0; i < 4; i++)
            pieces[i] = Piece(origins[i].X, origins[i].Y, c, Design.Edges[i], Design.RoundCorner[i], Design.CornerRadius, knobScale);
        return pieces;
    }

    private static List<Vec> Piece(double x, double y, double size, int[] edges, int roundCorner, double r, double ks)
    {
        Vec[] p = [new(x, y), new(x + size, y), new(x + size, y + size), new(x, y + size)];
        Vec Next(int i) => p[(i + 1) % 4];
        int k = roundCorner;
        Vec uOut = Unit(p[k], Next(k)), uIn = Unit(p[(k + 3) % 4], p[k]);
        var start = new Vec(p[k].X + uOut.X * r, p[k].Y + uOut.Y * r);
        var end = new Vec(p[k].X - uIn.X * r, p[k].Y - uIn.Y * r);

        var pts = new List<Vec> { start };
        for (int j = 0; j < 4; j++)
        {
            int i = (k + j) % 4;
            AddEdge(pts, p[i], Next(i), j == 3 ? end : Next(i), edges[i], ks);
        }
        // 둥근 바깥 모서리: 2차 베지어(조절점 = 원래 꼭짓점).
        for (int s = 1; s <= CurveSteps; s++)
        {
            double t = (double)s / CurveSteps, a = 1 - t;
            pts.Add(new(a * a * end.X + 2 * a * t * p[k].X + t * t * start.X,
                        a * a * end.Y + 2 * a * t * p[k].Y + t * t * start.Y));
        }
        return pts;
    }

    // a→b 변을 그린다. 평평한 변은 target 까지 직선(둥근 모서리 직전에서 멈출 수 있다).
    private static void AddEdge(List<Vec> pts, Vec a, Vec b, Vec target, int type, double ks)
    {
        if (type == 0) { pts.Add(target); return; }
        double len = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
        Vec u = Unit(a, b), v = new(u.Y, -u.X); // 시계 방향으로 돌 때 바깥쪽 법선
        // 돌기는 변의 가운데(t = 0.5)를 기준으로 ks 배 키운다. 대칭이 유지돼 이웃 조각과 계속 맞물린다.
        Vec At((double T, double N) q)
        {
            double t = 0.5 + (q.T - 0.5) * ks, n = q.N * ks;
            return new(a.X + u.X * t * len + v.X * n * len * type, a.Y + u.Y * t * len + v.Y * n * len * type);
        }
        var cur = At(Design.KnobStart[0]);
        pts.Add(cur);
        foreach (var cubic in Design.KnobCubics)
        {
            Vec c1 = At(cubic[0]), c2 = At(cubic[1]), e = At(cubic[2]);
            for (int s = 1; s <= CurveSteps; s++)
            {
                double t = (double)s / CurveSteps, m = 1 - t;
                pts.Add(new(m * m * m * cur.X + 3 * m * m * t * c1.X + 3 * m * t * t * c2.X + t * t * t * e.X,
                            m * m * m * cur.Y + 3 * m * m * t * c1.Y + 3 * m * t * t * c2.Y + t * t * t * e.Y));
            }
            cur = e;
        }
        pts.Add(target);
    }

    private static Vec Unit(Vec a, Vec b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y, l = Math.Sqrt(dx * dx + dy * dy);
        return new(dx / l, dy / l);
    }
}

/// <summary>크기 하나를 어떻게 그릴지 — 바깥 정사각형의 왼쪽 위(px)와 폭(px), 틈 두께(px), 돌기 배율.</summary>
internal readonly record struct Layout(int Size, double Left, double Width, double SeamPx, double KnobScale, double GradStart)
{
    /// <summary>
    /// 기본 픽셀 맞춤: 틈 두께와 바깥 폭의 홀짝을 맞춰, 칸이 정수 픽셀이고 틈이 픽셀 줄에 딱 맞게 한다.
    /// 작은 크기는 돌기를 키우고(목이 틈에 깎여 돌기가 떨어져 보이지 않게), 그러데이션의 가장 연한 가운데를 건너뛴다
    /// (밝은 작업 표시줄에서 조각 안쪽이 배경과 섞이지 않게).
    /// </summary>
    public static Layout Hinted(int n, int? widthOverride = null, double? knobScale = null, double? gradStart = null,
                                double seamUnits = Design.SeamUnits)
    {
        int seam = Math.Max(1, (int)Math.Round(n * seamUnits / 64.0));
        double ideal = n * Design.OuterSize / 64.0;
        int w = widthOverride ?? (int)Math.Round(ideal);
        if (widthOverride is null && (w - seam) % 2 != 0)
            w = (ideal >= w) ? w + 1 : w - 1; // 가까운 쪽으로 홀짝을 맞춘다
        int left = (n - w) / 2;
        return new Layout(n, left, w, seam, knobScale ?? DefaultKnobScale(n), gradStart ?? DefaultGradStart(n));
    }

    private static double DefaultKnobScale(int n) => n switch { <= 16 => 1.45, <= 20 => 1.36, <= 24 => 1.28, _ => Design.KnobBase };

    // 그러데이션 시작점(0 = 가운데의 가장 연한 색부터, 0.3 = 30% 지점 색부터).
    private static double DefaultGradStart(int n) => n switch { <= 24 => 0.3, <= 32 => 0.15, _ => 0.0 };
}

internal static class Renderer
{
    /// <summary>RGBA(비곱셈 알파) 픽셀을 그린다. 한 픽셀을 ss×ss 점으로 나눠 평균해 가장자리를 부드럽게 한다.</summary>
    public static byte[] Render(Layout lay, int ss)
    {
        var pieces = Geometry.BuildPieces(lay.KnobScale);
        int n = lay.Size;
        var rgba = new byte[n * n * 4];
        double scale = Design.OuterSize / lay.Width;          // 픽셀 → 설계 단위
        double seamHalf = lay.SeamPx / 2 * scale;
        var boxes = pieces.Select(Bounds).ToArray();

        for (int py = 0; py < n; py++)
        for (int px = 0; px < n; px++)
        {
            double sr = 0, sg = 0, sb = 0; int hits = 0;
            for (int sy = 0; sy < ss; sy++)
            for (int sx = 0; sx < ss; sx++)
            {
                double ux = Design.Outer0 + (px + (sx + 0.5) / ss - lay.Left) * scale;
                double uy = Design.Outer0 + (py + (sy + 0.5) / ss - lay.Left) * scale;
                for (int i = 0; i < 4; i++)
                {
                    var b = boxes[i];
                    if (ux < b.MinX || ux > b.MaxX || uy < b.MinY || uy > b.MaxY) continue;
                    if (!Inside(pieces[i], ux, uy)) continue;
                    if (DistanceToOutline(pieces[i], ux, uy) < seamHalf) break; // 틈 — 투명
                    var (r, g, bl) = Gradient(Design.Stops[i], ux, uy, lay.GradStart);
                    sr += r; sg += g; sb += bl; hits++;
                    break;
                }
            }
            if (hits == 0) continue;
            int o = (py * n + px) * 4;
            rgba[o] = (byte)Math.Round(sr / hits);
            rgba[o + 1] = (byte)Math.Round(sg / hits);
            rgba[o + 2] = (byte)Math.Round(sb / hits);
            rgba[o + 3] = (byte)Math.Round(255.0 * hits / (ss * ss));
        }
        return rgba;
    }

    private static (double R, double G, double B) Gradient((double Offset, uint Rgb)[] stops, double x, double y, double start)
    {
        double t = Math.Clamp(Math.Sqrt((x - Design.GradCenter) * (x - Design.GradCenter) +
                                        (y - Design.GradCenter) * (y - Design.GradCenter)) / Design.GradRadius, 0, 1);
        t = start + t * (1 - start);
        for (int i = 1; i < stops.Length; i++)
        {
            if (t > stops[i].Offset && i < stops.Length - 1) continue;
            var (o0, c0) = stops[i - 1];
            var (o1, c1) = stops[i];
            double f = o1 > o0 ? Math.Clamp((t - o0) / (o1 - o0), 0, 1) : 0;
            static double Ch(uint c, int sh) => (c >> sh) & 0xFF;
            return (Ch(c0, 16) + (Ch(c1, 16) - Ch(c0, 16)) * f,
                    Ch(c0, 8) + (Ch(c1, 8) - Ch(c0, 8)) * f,
                    Ch(c0, 0) + (Ch(c1, 0) - Ch(c0, 0)) * f);
        }
        throw new InvalidOperationException("그러데이션 정지점이 비어 있다");
    }

    private static bool Inside(List<Vec> poly, double x, double y)
    {
        bool inside = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
        {
            Vec a = poly[i], b = poly[j];
            if ((a.Y > y) != (b.Y > y) && x < (b.X - a.X) * (y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
        }
        return inside;
    }

    private static double DistanceToOutline(List<Vec> poly, double x, double y)
    {
        double best = double.MaxValue;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
        {
            Vec a = poly[j], b = poly[i];
            double dx = b.X - a.X, dy = b.Y - a.Y, l2 = dx * dx + dy * dy;
            double t = l2 > 0 ? Math.Clamp(((x - a.X) * dx + (y - a.Y) * dy) / l2, 0, 1) : 0;
            double ex = a.X + t * dx - x, ey = a.Y + t * dy - y;
            best = Math.Min(best, ex * ex + ey * ey);
        }
        return Math.Sqrt(best);
    }

    private static (double MinX, double MinY, double MaxX, double MaxY) Bounds(List<Vec> p) =>
        (p.Min(v => v.X), p.Min(v => v.Y), p.Max(v => v.X), p.Max(v => v.Y));
}

/// <summary>PNG·ICO 쓰기(.NET 기본 기능만).</summary>
internal static class Encoders
{
    public static byte[] Png(byte[] rgba, int w, int h)
    {
        var raw = new byte[(w * 4 + 1) * h];
        for (int y = 0; y < h; y++)
        {
            raw[y * (w * 4 + 1)] = 0; // 필터 없음
            Buffer.BlockCopy(rgba, y * w * 4, raw, y * (w * 4 + 1) + 1, w * 4);
        }
        using var z = new MemoryStream();
        using (var zs = new ZLibStream(z, CompressionLevel.SmallestSize, leaveOpen: true)) zs.Write(raw);

        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var ihdr = new byte[13];
        WriteBE(ihdr, 0, (uint)w); WriteBE(ihdr, 4, (uint)h);
        ihdr[8] = 8; ihdr[9] = 6; // 8비트, RGBA
        Chunk(png, "IHDR", ihdr);
        Chunk(png, "IDAT", z.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    /// <summary>크기별 PNG 를 담은 ICO. Windows Vista 이후 모든 크기의 PNG 항목을 읽는다(KoEnVue 와 같은 방식).</summary>
    public static byte[] Ico(IReadOnlyList<(int Size, byte[] Png)> images)
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        bw.Write((ushort)0); bw.Write((ushort)1); bw.Write((ushort)images.Count);
        int offset = 6 + 16 * images.Count;
        foreach (var (size, png) in images)
        {
            bw.Write((byte)(size >= 256 ? 0 : size)); bw.Write((byte)(size >= 256 ? 0 : size));
            bw.Write((byte)0); bw.Write((byte)0);
            bw.Write((ushort)1); bw.Write((ushort)32);
            bw.Write((uint)png.Length); bw.Write((uint)offset);
            offset += png.Length;
        }
        foreach (var (_, png) in images) bw.Write(png);
        return ms.ToArray();
    }

    private static void Chunk(Stream s, string type, byte[] data)
    {
        var len = new byte[4]; WriteBE(len, 0, (uint)data.Length); s.Write(len);
        var td = new byte[4 + data.Length];
        for (int i = 0; i < 4; i++) td[i] = (byte)type[i];
        Buffer.BlockCopy(data, 0, td, 4, data.Length);
        s.Write(td);
        var crc = new byte[4]; WriteBE(crc, 0, Crc32(td)); s.Write(crc);
    }

    private static void WriteBE(byte[] b, int o, uint v)
    {
        b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v;
    }

    private static uint Crc32(byte[] data)
    {
        uint c = 0xFFFFFFFF;
        foreach (byte d in data)
        {
            c ^= d;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
        }
        return ~c;
    }
}

/// <summary>미리보기 한 장 — 밝은(#F3F3F3)·어두운(#202020) 작업 표시줄 위의 실제 크기와 8배 확대(픽셀 그대로).</summary>
internal sealed class Sheet(int w, int h)
{
    public readonly int W = w, H = h;
    private readonly byte[] _px = new byte[w * h * 4];

    public void Fill(int x, int y, int w2, int h2, uint rgb)
    {
        for (int yy = y; yy < y + h2; yy++)
        for (int xx = x; xx < x + w2; xx++)
        {
            int o = (yy * W + xx) * 4;
            _px[o] = (byte)(rgb >> 16); _px[o + 1] = (byte)(rgb >> 8); _px[o + 2] = (byte)rgb; _px[o + 3] = 255;
        }
    }

    public void Blit(byte[] rgba, int size, int x, int y, int zoom)
    {
        for (int sy = 0; sy < size; sy++)
        for (int sx = 0; sx < size; sx++)
        {
            int si = (sy * size + sx) * 4;
            double a = rgba[si + 3] / 255.0;
            for (int zy = 0; zy < zoom; zy++)
            for (int zx = 0; zx < zoom; zx++)
            {
                int o = ((y + sy * zoom + zy) * W + x + sx * zoom + zx) * 4;
                for (int c = 0; c < 3; c++) _px[o + c] = (byte)Math.Round(rgba[si + c] * a + _px[o + c] * (1 - a));
            }
        }
    }

    public byte[] ToPng() => Encoders.Png(_px, W, H);
}

internal static class Program
{
    // ICO 에 넣는 크기: 작은 아이콘(배율 100/125/150/200% = 16/20/24/32), 큰 아이콘(32/40/48/64), 탐색기 큰 보기(256).
    private static readonly int[] IcoSizes = [16, 20, 24, 32, 40, 48, 64, 256];

    private static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--compare-before")
        {
            WriteCompareBefore(args[1]);
            return 0;
        }
        if (args.Length == 2 && args[0] == "--compare-small")
        {
            WriteCompareSmall(args[1]);
            return 0;
        }
        if (args.Length is not (1 or 3) || (args.Length == 3 && args[1] != "--preview"))
        {
            Console.Error.WriteLine("사용: IconGen <출력.ico> [--preview <미리보기.png>]  |  IconGen --compare-small <비교.png>");
            return 2;
        }

        var images = new List<(int Size, byte[] Rgba)>();
        foreach (int n in IcoSizes)
        {
            var lay = Layout.Hinted(n);
            images.Add((n, Renderer.Render(lay, n >= 128 ? 4 : 8)));
            Console.WriteLine($"{n,3}px  바깥 {lay.Width}px(왼쪽 {lay.Left}) 틈 {lay.SeamPx}px 돌기 ×{lay.KnobScale}");
        }
        var ico = Encoders.Ico(images.Select(i => (i.Size, Encoders.Png(i.Rgba, i.Size, i.Size))).ToList());
        File.WriteAllBytes(args[0], ico);
        Console.WriteLine($"ICO {ico.Length:N0} 바이트 → {args[0]}");

        if (args.Length == 3) WritePreview(images, args[2]);
        return 0;
    }

    private static void WritePreview(List<(int Size, byte[] Rgba)> images, string path)
    {
        const int pad = 16, zoom = 8;
        int[] zoomSizes = [16, 20, 24, 32];
        int zoomW = zoomSizes.Sum(s => s * zoom + pad) + pad;
        int realW = images.Where(i => i.Size <= 64).Sum(i => i.Size + pad) + pad;
        int w = Math.Max(zoomW, Math.Max(realW, 2 * (256 + 2 * pad))), rowH = 32 * zoom + 2 * pad;
        var sheet = new Sheet(w, 2 * rowH + 2 * (64 + 2 * pad) + 256 + 2 * pad);
        uint[] bgs = [0xF3F3F3, 0x202020];
        int y = 0;
        foreach (uint bg in bgs)
        {
            sheet.Fill(0, y, w, rowH, bg);
            int x = pad;
            foreach (int s in zoomSizes)
            {
                sheet.Blit(images.First(i => i.Size == s).Rgba, s, x, y + pad, zoom);
                x += s * zoom + pad;
            }
            y += rowH;
        }
        foreach (uint bg in bgs)
        {
            sheet.Fill(0, y, w, 64 + 2 * pad, bg);
            int x = pad;
            foreach (var (s, rgba) in images.Where(i => i.Size <= 64))
            {
                sheet.Blit(rgba, s, x, y + pad + (64 - s) / 2, 1);
                x += s + pad;
            }
            y += 64 + 2 * pad;
        }
        // 256px 는 맨 아래에 실제 크기로 — 밝은·어두운 배경에 하나씩.
        var big = images.First(i => i.Size == 256).Rgba;
        int half = w / 2;
        sheet.Fill(0, y, half, 256 + 2 * pad, bgs[0]);
        sheet.Fill(half, y, w - half, 256 + 2 * pad, bgs[1]);
        sheet.Blit(big, 256, (half - 256) / 2, y + pad, 1);
        sheet.Blit(big, 256, half + (w - half - 256) / 2, y + pad, 1);
        File.WriteAllBytes(path, sheet.ToPng());
        Console.WriteLine($"미리보기 → {path}");
    }

    // 작은 크기(16·20·24px) 돌기 배율 후보 비교. 행 = 크기, 열 = 돌기 배율. 12배 확대, 밝은·어두운 배경.
    private static void WriteCompareSmall(string path)
    {
        const int zoom = 12, pad = 16;
        int[] sizes = [16, 20, 24];
        double[] scales = [1.0, 1.2, 1.35, 1.5];
        int cellW = 24 * zoom + pad;
        int w = scales.Length * cellW + pad, rowH = 24 * zoom + 2 * pad;
        var sheet = new Sheet(w, sizes.Length * 2 * rowH);
        int y = 0;
        foreach (int n in sizes)
        foreach (uint bg in new uint[] { 0xF3F3F3, 0x202020 })
        {
            sheet.Fill(0, y, w, rowH, bg);
            int x = pad;
            foreach (double ks in scales)
            {
                sheet.Blit(Renderer.Render(Layout.Hinted(n, knobScale: ks), 8), n, x, y + pad, zoom);
                x += cellW;
            }
            y += rowH;
        }
        File.WriteAllBytes(path, sheet.ToPng());
        Console.WriteLine($"작은 크기 비교 → {path}");
    }

    // 돌기·틈 크기 변천(2026-12-15). 열 = 처음 / 1차 키움 / 지금. 돌기 배율은 16·20·24px·그 밖 순서.
    private static readonly (double Seam, double[] Knob)[] Versions =
    [
        (1.8, [1.35, 1.25, 1.15, 1.0]),
        (2.3, [1.4, 1.3, 1.2, 1.12]),
        (Design.SeamUnits, [1.45, 1.36, 1.28, Design.KnobBase]),
    ];

    // 행: 256px 밝음·어두움 / 32px 8배 밝음·어두움 / 16px 12배 밝음·어두움.
    private static void WriteCompareBefore(string path)
    {
        const int pad = 16, box = 256;
        static double Knob(double[] k, int n) => n switch { <= 16 => k[0], <= 20 => k[1], <= 24 => k[2], _ => k[3] };
        (int Size, int Zoom)[] rows = [(256, 1), (32, 8), (16, 12)];
        int w = Versions.Length * (box + 2 * pad), rowH = box + 2 * pad;
        var sheet = new Sheet(w, rows.Length * 2 * rowH);
        int y = 0;
        foreach (var (n, zoom) in rows)
        {
            var imgs = Versions.Select(v => Renderer.Render(Layout.Hinted(n, knobScale: Knob(v.Knob, n), seamUnits: v.Seam), n >= 128 ? 4 : 8)).ToArray();
            int off = (box - n * zoom) / 2;
            foreach (uint bg in new uint[] { 0xF3F3F3, 0x202020 })
            {
                sheet.Fill(0, y, w, rowH, bg);
                for (int i = 0; i < imgs.Length; i++)
                    sheet.Blit(imgs[i], n, i * (box + 2 * pad) + pad + off, y + pad + off, zoom);
                y += rowH;
            }
        }
        File.WriteAllBytes(path, sheet.ToPng());
        Console.WriteLine($"변천 비교 → {path}");
    }
}
