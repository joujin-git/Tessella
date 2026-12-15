// SPDX-License-Identifier: GPL-3.0-or-later

using Tessella.Core.Displays;
using Tessella.Core.Geometry;
using Windows.Win32;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Tessella.Core.Windowing;

/// <summary>
/// Windows 기본 스냅(「창 맞춤」) 상태 조회. Tessella 가 물러날지는 CFG-07 값이 아니라 지금 Windows 설정으로 판단한다(MAG-01 [T]).
/// </summary>
internal static unsafe class SystemSnap
{
    /// <summary>「창 맞춤」이 켜져 있는가(SPI_GETWINARRANGING).</summary>
    public static bool IsArrangingEnabled()
    {
        int value = 1;
        return !PInvoke.SystemParametersInfo(SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETWINARRANGING, 0, &value, 0) || value != 0;
    }

    /// <summary>
    /// 화면 끝으로 끌면 Windows 가 스냅하는가 — 「창 맞춤」(SPI_GETWINARRANGING)과 그 하위의 화면 끝 스냅(SPI_GETDOCKMOVING)이 둘 다 켜져야 한다.
    /// 다른 창 관리 앱(AquaSnap 등)은 실행 중에 화면 끝 스냅만 저장하지 않는 방식으로 꺼 두기도 한다(2026-12-15 실험).
    /// </summary>
    public static bool IsEdgeSnapActive()
    {
        if (!IsArrangingEnabled()) return false;
        int value = 1;
        return !PInvoke.SystemParametersInfo(SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETDOCKMOVING, 0, &value, 0) || value != 0;
    }

    /// <summary>끄는 동안 창 내용을 보이는가(SPI_GETDRAGFULLWINDOWS). 꺼져 있으면 테두리만 움직이고 창은 놓을 때 옮겨진다.</summary>
    public static bool IsDragFullWindows()
    {
        int value = 1;
        return !PInvoke.SystemParametersInfo(SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETDRAGFULLWINDOWS, 0, &value, 0) || value != 0;
    }

    /// <summary>
    /// 커서가 Windows 스냅이 동작하는 화면 끝(다른 모니터와 맞닿지 않은 왼쪽·오른쪽·위쪽 끝)에 닿았는가.
    /// 이때 Tessella 미리보기를 숨긴다(MAG-01 「Windows 기본 스냅과 함께」).
    /// </summary>
    public static bool IsAtSnapEdge(int x, int y, IReadOnlyList<MonitorInfo> monitors, int tolerance = 1)
    {
        foreach (var m in monitors)
        {
            RectI b = m.Bounds;
            if (!b.Contains(x, y)) continue;
            if (x <= b.Left + tolerance && !HasNeighbor(monitors, b.Left - 1, y)) return true;
            if (x >= b.Right - 1 - tolerance && !HasNeighbor(monitors, b.Right, y)) return true;
            if (y <= b.Top + tolerance && !HasNeighbor(monitors, x, b.Top - 1)) return true;
            return false;
        }
        return false;
    }

    private static bool HasNeighbor(IReadOnlyList<MonitorInfo> monitors, int x, int y)
    {
        foreach (var m in monitors)
            if (m.Bounds.Contains(x, y)) return true;
        return false;
    }
}
