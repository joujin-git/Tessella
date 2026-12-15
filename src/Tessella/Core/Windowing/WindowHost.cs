// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Tessella.Core.Logging;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Tessella.Core.Windowing;

/// <summary>창 메시지를 처리한다. 처리했으면 결과를, 기본 처리에 맡기려면 null 을 돌려준다.</summary>
internal delegate LRESULT? WindowMessageHandler(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam);

/// <summary>
/// Tessella 자신의 창(숨은 메인 창, 미리보기·구역 표시)을 만든다. 창 프로시저 하나가 창 핸들로 처리기를 찾는다.
/// 네이티브 콜백이라 예외를 밖으로 내보내지 않는다.
/// </summary>
internal static unsafe class WindowHost
{
    private static readonly Dictionary<nint, WindowMessageHandler> Handlers = [];
    private static readonly HashSet<string> Registered = new(StringComparer.Ordinal);

    public static HINSTANCE Instance => (HINSTANCE)PInvoke.GetModuleHandle((char*)null).Value;

    public static void RegisterClass(string className)
    {
        if (!Registered.Add(className)) return;
        fixed (char* name = className)
        {
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = &WndProc,
                hInstance = Instance,
                lpszClassName = name,
            };
            if (PInvoke.RegisterClassEx(&wc) == 0)
                Log.Error($"RegisterClassEx({className}) failed: {Marshal.GetLastPInvokeError()}");
        }
    }

    public static HWND Create(string className, WINDOW_EX_STYLE exStyle, WINDOW_STYLE style, WindowMessageHandler handler)
    {
        RegisterClass(className);
        HWND hwnd = PInvoke.CreateWindowEx(exStyle, className, "Tessella", style, 0, 0, 0, 0, HWND.Null, null, null, null);
        if (hwnd.IsNull)
        {
            Log.Error($"CreateWindowEx({className}) failed: {Marshal.GetLastPInvokeError()}");
            return hwnd;
        }
        Handlers[(nint)hwnd.Value] = handler;
        return hwnd;
    }

    public static void Destroy(HWND hwnd)
    {
        if (hwnd.IsNull) return;
        Handlers.Remove((nint)hwnd.Value);
        PInvoke.DestroyWindow(hwnd);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT WndProc(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam)
    {
        try
        {
            if (Handlers.TryGetValue((nint)hwnd.Value, out var handler))
            {
                LRESULT? result = handler(hwnd, msg, wParam, lParam);
                if (result is LRESULT r) return r;
            }
        }
        catch (Exception ex)
        {
            Log.Error($"window message 0x{msg:X} failed: {ex}");
        }
        return PInvoke.DefWindowProc(hwnd, msg, wParam, lParam);
    }
}
