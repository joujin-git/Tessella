// SPDX-License-Identifier: GPL-3.0-or-later

using Tessella.App.Config;
using Tessella.Core.Geometry;

namespace Tessella.App.Zones;

/// <summary>
/// 구역 비율 → 화면 픽셀(ZONE-06). 구역 경계마다 한 번만 반올림해서 이웃한 두 구역이 같은 경계를 쓴다 [T] —
/// 따로 반올림하면 1px 틈이나 겹침이 생기고, 그 창들에 자석으로 붙일 때도 어긋난다.
/// </summary>
internal static class ZoneGeometry
{
    public static RectI[] ToPixels(CompiledLayout layout, RectI workArea)
    {
        var xCache = new Dictionary<long, int>();
        var yCache = new Dictionary<long, int>();
        var result = new RectI[layout.Zones.Count];
        for (int i = 0; i < result.Length; i++)
        {
            ZoneRatio z = layout.Zones[i];
            result[i] = new RectI(
                Px(z.Left, workArea.Left, workArea.Width, xCache),
                Px(z.Top, workArea.Top, workArea.Height, yCache),
                Px(z.Right, workArea.Left, workArea.Width, xCache),
                Px(z.Bottom, workArea.Top, workArea.Height, yCache));
        }
        return result;
    }

    private static int Px(double ratio, int origin, int size, Dictionary<long, int> cache)
    {
        // 같은 경계(부동소수 잡음까지 같은 값)는 한 번만 계산한다.
        long key = (long)Math.Round(ratio * 1_000_000_000d);
        if (!cache.TryGetValue(key, out int px))
        {
            px = origin + (int)Math.Round(ratio * size, MidpointRounding.AwayFromZero);
            cache[key] = px;
        }
        return px;
    }

    /// <summary>점이 들어 있는 구역 번호. 없으면 -1.</summary>
    public static int ZoneAt(IReadOnlyList<RectI> zones, int x, int y)
    {
        for (int i = 0; i < zones.Count; i++)
            if (zones[i].Contains(x, y)) return i;
        return -1;
    }
}
