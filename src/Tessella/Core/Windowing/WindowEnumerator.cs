// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Tessella.Core.Windowing;

/// <summary>최상위 창 목록(위에서 아래 — EnumWindows 순서가 z-순서다).</summary>
internal static unsafe class WindowEnumerator
{
    [ThreadStatic] private static List<HWND>? _collecting;

    public static List<HWND> TopLevelZOrder()
    {
        var list = new List<HWND>(256);
        _collecting = list;
        try
        {
            PInvoke.EnumWindows(&OnWindow, 0);
        }
        finally
        {
            _collecting = null;
        }
        return list;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static BOOL OnWindow(HWND hwnd, LPARAM data)
    {
        _collecting?.Add(hwnd);
        return true;
    }
}
