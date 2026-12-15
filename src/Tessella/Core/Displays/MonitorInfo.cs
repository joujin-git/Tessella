// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Tessella.Core.Geometry;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;

namespace Tessella.Core.Displays;

/// <summary>
/// 모니터 하나. <see cref="DeviceId"/> 는 연결 순서와 관계없는 고유 식별자(모니터 장치 경로)다 — 레이아웃·앱별 구역 기억이
/// 이 값으로 모니터를 찾는다(MON-01, docs/portable-design.md 7절).
/// </summary>
internal sealed record MonitorInfo(
    nint Handle,
    RectI Bounds,
    RectI WorkArea,
    uint Dpi,
    bool IsPrimary,
    string DeviceName,
    string DeviceId,
    string FriendlyName)
{
    public bool IsPortrait => Bounds.Height > Bounds.Width;
    public double Scale => Dpi / 96.0;

    public string Describe() =>
        $"{DeviceName} \"{FriendlyName}\" id={DeviceId} bounds={Bounds} work={WorkArea} dpi={Dpi}{(IsPrimary ? " primary" : "")}";
}

/// <summary>연결된 모니터 목록을 읽는다.</summary>
internal static unsafe class MonitorReader
{
    [ThreadStatic] private static List<MonitorInfo>? _collecting;

    public static IReadOnlyList<MonitorInfo> ReadAll()
    {
        var list = new List<MonitorInfo>();
        _collecting = list;
        try
        {
            PInvoke.EnumDisplayMonitors(HDC.Null, (RECT*)null, &OnMonitor, 0);
        }
        finally
        {
            _collecting = null;
        }
        return list;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static BOOL OnMonitor(HMONITOR monitor, HDC dc, RECT* clip, LPARAM data)
    {
        try
        {
            MonitorInfo? info = Read(monitor);
            if (info is not null) _collecting?.Add(info);
        }
        catch (Exception)
        {
            // 콜백에서 예외가 네이티브 경계를 넘으면 프로세스가 죽는다 — 이 모니터만 건너뛴다.
        }
        return true;
    }

    public static MonitorInfo? Read(HMONITOR monitor)
    {
        var mi = new MONITORINFOEXW();
        mi.monitorInfo.cbSize = (uint)sizeof(MONITORINFOEXW);
        if (!PInvoke.GetMonitorInfo(monitor, (MONITORINFO*)&mi)) return null;

        uint dpiX = 96, dpiY = 96;
        if (PInvoke.GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, &dpiX, &dpiY).Failed) dpiX = 96;

        string deviceName = mi.szDevice.ToString();
        string deviceId = deviceName;
        string friendly = "";
        var dd = new DISPLAY_DEVICEW { cb = (uint)sizeof(DISPLAY_DEVICEW) };
        // 어댑터 출력(\\.\DISPLAY1)의 첫 모니터 장치 — EDD_GET_DEVICE_INTERFACE_NAME 이면 DeviceID 가 모니터 장치 경로다.
        if (PInvoke.EnumDisplayDevices(deviceName, 0, ref dd, PInvoke.EDD_GET_DEVICE_INTERFACE_NAME))
        {
            string id = dd.DeviceID.ToString();
            if (id.Length > 0) deviceId = id;
            friendly = dd.DeviceString.ToString();
        }

        return new MonitorInfo(
            (nint)monitor.Value,
            RectI.From(mi.monitorInfo.rcMonitor),
            RectI.From(mi.monitorInfo.rcWork),
            dpiX,
            (mi.monitorInfo.dwFlags & 1u) != 0 /* MONITORINFOF_PRIMARY */,
            deviceName,
            deviceId,
            friendly);
    }
}
