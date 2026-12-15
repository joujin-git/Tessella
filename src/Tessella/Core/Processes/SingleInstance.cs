// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Threading;

namespace Tessella.Core.Processes;

/// <summary>
/// 단일 실행 잠금(named mutex, docs/portable-design.md 10절). 이름은 로그온 세션 안에서만 보인다(Local\).
/// 시스템에 남는 것이 아니라 프로세스가 끝나면 사라진다.
/// 관리자 권한 Tessella 가 만든 잠금을 일반 권한으로 열면 접근 거부가 날 수 있다 — 그것도 「이미 실행 중」이다(CFG-11 [T]).
/// </summary>
internal sealed unsafe class SingleInstance : IDisposable
{
    public const string DefaultName = @"Local\Tessella.SingleInstance";

    private HANDLE _handle;

    private SingleInstance(HANDLE handle) => _handle = handle;

    /// <summary>잠금을 잡는다. 이미 다른 Tessella 가 잡고 있으면 null.</summary>
    public static SingleInstance? TryAcquire(string name)
    {
        HANDLE h;
        fixed (char* n = name)
        {
            h = PInvoke.CreateMutex(null, false, n);
        }
        int err = Marshal.GetLastPInvokeError();
        if (h.IsNull)
        {
            // ERROR_ACCESS_DENIED — 더 높은 권한의 Tessella 가 만든 잠금.
            return null;
        }
        if (err == (int)WIN32_ERROR.ERROR_ALREADY_EXISTS)
        {
            PInvoke.CloseHandle(h);
            return null;
        }
        return new SingleInstance(h);
    }

    /// <summary>
    /// 다른 프로세스가 끝나기를 기다린다(CFG-11 다시 실행 — 이전 프로세스가 끝난 뒤 잠금을 잡는다. KoEnVue 재실행 경합 교훈).
    /// </summary>
    public static bool WaitForExit(uint pid, int timeoutMs)
    {
        HANDLE p = PInvoke.OpenProcess(PROCESS_ACCESS_RIGHTS.PROCESS_SYNCHRONIZE, false, pid);
        if (p.IsNull) return true; // 이미 끝났다.
        try
        {
            return PInvoke.WaitForSingleObject(p, (uint)timeoutMs) == WAIT_EVENT.WAIT_OBJECT_0;
        }
        finally
        {
            PInvoke.CloseHandle(p);
        }
    }

    public void Dispose()
    {
        if (!_handle.IsNull)
        {
            PInvoke.CloseHandle(_handle);
            _handle = default;
        }
    }
}
