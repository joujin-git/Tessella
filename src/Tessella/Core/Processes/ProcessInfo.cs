// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Concurrent;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security;
using Windows.Win32.System.Threading;

namespace Tessella.Core.Processes;

/// <summary>프로세스 하나의 조회 결과. 조회하지 못한 값은 비어 있다.</summary>
internal sealed record ProcessFacts(uint ProcessId, string ExeName, string ExePath, int IntegrityLevel, bool IntegrityKnown);

/// <summary>
/// 창을 가진 프로세스의 exe 이름과 권한 수준(무결성 수준)을 알아낸다. 관리자 권한 창은 일반 권한으로 옮길 수 없으므로
/// (UIPI — docs/portable-design.md 4절) 무결성 수준을 비교해 제어할 수 있는지 판단한다.
/// 같은 프로세스를 자주 묻기 때문에 PID 로 잠시 캐시한다(PID 재사용에 대비해 짧게).
/// </summary>
internal static unsafe class ProcessInfo
{
    /// <summary>무결성 수준 RID(SECURITY_MANDATORY_*_RID).</summary>
    public const int IntegrityMedium = 0x2000;
    public const int IntegrityHigh = 0x3000;
    public const int IntegritySystem = 0x4000;

    private static readonly ConcurrentDictionary<uint, (ProcessFacts Facts, long Tick)> Cache = new();
    private const long CacheMilliseconds = 5000;

    private static int? _selfIntegrity;
    private static bool? _selfElevated;

    public static ProcessFacts Get(uint pid)
    {
        long now = Environment.TickCount64;
        if (Cache.TryGetValue(pid, out var cached) && now - cached.Tick < CacheMilliseconds)
            return cached.Facts;

        ProcessFacts facts = Query(pid);
        Cache[pid] = (facts, now);
        if (Cache.Count > 512)
        {
            foreach (var kv in Cache)
                if (now - kv.Value.Tick >= CacheMilliseconds) Cache.TryRemove(kv.Key, out _);
        }
        return facts;
    }

    private static ProcessFacts Query(uint pid)
    {
        string path = "";
        int integrity = 0;
        bool integrityKnown = false;
        HANDLE process = PInvoke.OpenProcess(PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (!process.IsNull)
        {
            try
            {
                char* buf = stackalloc char[1024];
                uint size = 1024;
                if (PInvoke.QueryFullProcessImageName(process, PROCESS_NAME_FORMAT.PROCESS_NAME_WIN32, buf, &size))
                    path = new string(buf, 0, (int)size);
                integrityKnown = TryGetIntegrity(process, out integrity);
            }
            finally
            {
                PInvoke.CloseHandle(process);
            }
        }
        string exe = path.Length > 0 ? Path.GetFileName(path) : "";
        return new ProcessFacts(pid, exe, path, integrity, integrityKnown);
    }

    private static bool TryGetIntegrity(HANDLE process, out int integrity)
    {
        integrity = 0;
        HANDLE token;
        if (!PInvoke.OpenProcessToken(process, TOKEN_ACCESS_MASK.TOKEN_QUERY, &token)) return false;
        try
        {
            byte* buffer = stackalloc byte[256];
            uint needed;
            if (!PInvoke.GetTokenInformation(token, TOKEN_INFORMATION_CLASS.TokenIntegrityLevel, buffer, 256, &needed))
                return false;
            var label = (TOKEN_MANDATORY_LABEL*)buffer;
            PSID sid = label->Label.Sid;
            byte count = *PInvoke.GetSidSubAuthorityCount(sid);
            if (count == 0) return false;
            integrity = (int)*PInvoke.GetSidSubAuthority(sid, (uint)(count - 1));
            return true;
        }
        finally
        {
            PInvoke.CloseHandle(token);
        }
    }

    /// <summary>Tessella 자신의 무결성 수준.</summary>
    public static int SelfIntegrity
    {
        get
        {
            if (_selfIntegrity is int v) return v;
            int level = IntegrityMedium;
            if (TryGetIntegrity(PInvoke.GetCurrentProcess(), out int got)) level = got;
            _selfIntegrity = level;
            return level;
        }
    }

    /// <summary>지금 로그온 세션의 식별자(토큰 AuthenticationId). 로그아웃하면 바뀐다(CFG-07 — 로그아웃으로 돌아간 변경 구분).</summary>
    public static string CurrentLogonId()
    {
        HANDLE token;
        if (!PInvoke.OpenProcessToken(PInvoke.GetCurrentProcess(), TOKEN_ACCESS_MASK.TOKEN_QUERY, &token)) return "";
        try
        {
            TOKEN_STATISTICS stats;
            uint needed;
            if (!PInvoke.GetTokenInformation(token, TOKEN_INFORMATION_CLASS.TokenStatistics, &stats, (uint)sizeof(TOKEN_STATISTICS), &needed)) return "";
            return $"{stats.AuthenticationId.HighPart:X}-{stats.AuthenticationId.LowPart:X}";
        }
        finally
        {
            PInvoke.CloseHandle(token);
        }
    }

    /// <summary>Tessella 가 관리자 권한(승격된 토큰)으로 도는가.</summary>
    public static bool IsSelfElevated
    {
        get
        {
            if (_selfElevated is bool v) return v;
            bool elevated = false;
            HANDLE token;
            if (PInvoke.OpenProcessToken(PInvoke.GetCurrentProcess(), TOKEN_ACCESS_MASK.TOKEN_QUERY, &token))
            {
                TOKEN_ELEVATION elevation;
                uint needed;
                if (PInvoke.GetTokenInformation(token, TOKEN_INFORMATION_CLASS.TokenElevation, &elevation, (uint)sizeof(TOKEN_ELEVATION), &needed))
                    elevated = elevation.TokenIsElevated != 0;
                PInvoke.CloseHandle(token);
            }
            _selfElevated = elevated;
            return elevated;
        }
    }

    /// <summary>
    /// Tessella 가 이 프로세스의 창을 옮기고 그 창 위의 마우스 입력을 받을 수 있는가(UIPI).
    /// 상대 무결성 수준이 Tessella 이하이면 된다. 알아내지 못하면(보통 관리자 프로세스의 토큰은 일반 권한으로 열 수 없다)
    /// Tessella 가 관리자 권한일 때만 된다고 본다.
    /// </summary>
    public static bool CanControl(ProcessFacts facts)
    {
        if (facts.IntegrityKnown) return facts.IntegrityLevel <= SelfIntegrity;
        return SelfIntegrity >= IntegrityHigh;
    }

    /// <summary>테스트용 — 캐시를 비운다.</summary>
    internal static void ClearCache() => Cache.Clear();
}
