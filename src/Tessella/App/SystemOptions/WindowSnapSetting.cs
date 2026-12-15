// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using Tessella.Core.Logging;
using Windows.Win32;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Tessella.App.SystemOptions;

/// <summary>
/// Windows 「창 맞춤」 설정(SPI_SETWINARRANGING) 바꾸기 — CFG-07.
/// 기본은 「저장하지 않는 변경」(SPIF_UPDATEINIFILE 없이)이다. 레지스트리에 쓰지 않고, 로그아웃하면 저절로 원래대로 돌아간다
/// (docs/features.md CFG-07, docs/portable-design.md 2절). 이 방식이 Windows 11 스냅에 실제로 먹히는지는 P2 실험으로 확인한다.
/// </summary>
internal static unsafe class WindowSnapSetting
{
    /// <summary>바꿀 때 레지스트리에도 저장할지. P2 실험에서 저장하지 않는 변경이 먹히지 않으면 true 로 바꾼다.</summary>
    public static bool Persist { get; set; }

    public static bool IsEnabled()
    {
        int value = 1;
        return !PInvoke.SystemParametersInfo(SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETWINARRANGING, 0, &value, 0) || value != 0;
    }

    /// <summary>값을 바꾼다. 다른 프로그램(탐색기)이 알도록 설정 변경을 알린다.</summary>
    public static bool Set(bool enabled, bool persist)
    {
        var flags = SYSTEM_PARAMETERS_INFO_UPDATE_FLAGS.SPIF_SENDCHANGE;
        if (persist) flags |= SYSTEM_PARAMETERS_INFO_UPDATE_FLAGS.SPIF_UPDATEINIFILE;
        bool ok = PInvoke.SystemParametersInfo(SYSTEM_PARAMETERS_INFO_ACTION.SPI_SETWINARRANGING, enabled ? 1u : 0u, null, flags);
        if (!ok) Log.Warn($"SPI_SETWINARRANGING({enabled}) failed: {Marshal.GetLastPInvokeError()}");
        else Log.Info($"windows snap set to {(enabled ? "on" : "off")} (persist={persist})");
        return ok;
    }
}
