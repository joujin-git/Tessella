// SPDX-License-Identifier: GPL-3.0-or-later

using Windows.Win32.Foundation;

namespace Tessella.Core.Geometry;

/// <summary>
/// 정수 사각형(화면 물리 픽셀). Right·Bottom 은 포함하지 않는 끝 좌표다(Win32 RECT 와 같음).
/// Tessella 는 Per-Monitor V2 DPI 인식이라 모든 창·모니터 좌표가 물리 픽셀이다(docs/portable-design.md 6절).
/// </summary>
internal readonly record struct RectI(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
    public bool IsEmpty => Right <= Left || Bottom <= Top;

    public static RectI FromXywh(int x, int y, int width, int height) => new(x, y, x + width, y + height);

    public static RectI From(in RECT r) => new(r.left, r.top, r.right, r.bottom);

    public RECT ToRECT() => new() { left = Left, top = Top, right = Right, bottom = Bottom };

    public RectI Offset(int dx, int dy) => new(Left + dx, Top + dy, Right + dx, Bottom + dy);

    public bool Contains(int x, int y) => x >= Left && x < Right && y >= Top && y < Bottom;

    /// <summary>넓이가 있는 겹침이 있는가(변만 맞닿은 것은 아니다).</summary>
    public bool Intersects(in RectI o) => Left < o.Right && o.Left < Right && Top < o.Bottom && o.Top < Bottom;

    public RectI Intersect(in RectI o)
    {
        var r = new RectI(Math.Max(Left, o.Left), Math.Max(Top, o.Top), Math.Min(Right, o.Right), Math.Min(Bottom, o.Bottom));
        return r.IsEmpty ? default : r;
    }

    public long Area => IsEmpty ? 0 : (long)Width * Height;

    /// <summary>
    /// 이 사각형에서 <paramref name="cut"/> 을 뺀 나머지를 최대 4조각으로 돌려준다(위·아래 띠, 가운데 왼쪽·오른쪽).
    /// 창이 다른 창에 가려지고 남은 보이는 부분을 계산할 때 쓴다(MAG-01 「보이는 창만 후보」).
    /// </summary>
    public void Subtract(in RectI cut, List<RectI> output)
    {
        if (!Intersects(cut))
        {
            output.Add(this);
            return;
        }
        if (cut.Top > Top) output.Add(new RectI(Left, Top, Right, cut.Top));
        if (cut.Bottom < Bottom) output.Add(new RectI(Left, cut.Bottom, Right, Bottom));
        int midTop = Math.Max(Top, cut.Top);
        int midBottom = Math.Min(Bottom, cut.Bottom);
        if (cut.Left > Left) output.Add(new RectI(Left, midTop, cut.Left, midBottom));
        if (cut.Right < Right) output.Add(new RectI(cut.Right, midTop, Right, midBottom));
    }

    public override string ToString() => $"[{Left},{Top} {Width}x{Height}]";
}
