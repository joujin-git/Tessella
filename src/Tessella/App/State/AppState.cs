// SPDX-License-Identifier: GPL-3.0-or-later

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Tessella.Core.Files;
using Tessella.Core.Logging;

namespace Tessella.App.State;

/// <summary>
/// <c>Tessella_state.json</c> — 앱이 쓰는 상태(docs/portable-design.md 1절). 사람이 고치는 파일이 아니다.
/// </summary>
internal sealed class AppState
{
    /// <summary>PC·사용자별 시스템 옵션 기록(CFG-07·08·11). 켠 PC·사용자에서만 적용한다(docs/features.md 3절).</summary>
    public List<MachineRecord> Machines { get; set; } = [];

    /// <summary>앱별 마지막 구역(MEM-01). 열쇠는 앱 구분 열쇠(exe 이름 소문자 또는 스토어 앱 ID).</summary>
    public Dictionary<string, ZoneMemoryEntry> ZoneMemory { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>PC·사용자 하나의 기록. <see cref="Id"/> 는 PC 식별자와 사용자 SID 를 해시한 값이다(원래 값은 적지 않는다).</summary>
internal sealed class MachineRecord
{
    public string Id { get; set; } = "";

    /// <summary>이 PC 에서 「Windows 기본 스냅 끄기」(CFG-07)를 켰는가.</summary>
    public bool DisableWindowSnap { get; set; }

    /// <summary>Tessella 가 Windows 창 맞춤 설정을 바꿔 둔 상태인가 — 강제 종료 뒤 다시 실행할 때 되돌릴지 정한다(CFG-07).</summary>
    public bool SnapChanged { get; set; }

    /// <summary>바꾸기 전 Windows 창 맞춤 값(1 켬, 0 끔).</summary>
    public int? SnapPrevious { get; set; }

    /// <summary>
    /// 바꿀 때의 로그온 세션 식별자(토큰의 AuthenticationId). 다시 실행했을 때 꺼 둔 스냅이 켜져 있으면, 같은 로그온이면 사용자가 켠 것이고
    /// 다른 로그온이면 저장하지 않는 변경이 로그아웃으로 저절로 돌아간 것이다(2026-12-15 리뷰). 로그온마다 바뀌는 수라 사람·PC 를 가리키지 않는다.
    /// </summary>
    public string? SnapLogon { get; set; }

    /// <summary>바꿀 때 영구 저장(레지스트리)까지 했는가. 저장하지 않는 변경이면 로그아웃하면 저절로 돌아간다.</summary>
    public bool SnapPersisted { get; set; }

    /// <summary>이 PC 에서 「시작 시 자동 실행」(CFG-08)을 켰는가.</summary>
    public bool Autostart { get; set; }

    /// <summary>이 PC 에서 「관리자 권한으로 실행」(CFG-11)을 켰는가.</summary>
    public bool RunAsAdmin { get; set; }

    [JsonIgnore]
    public bool IsEmpty => !DisableWindowSnap && !SnapChanged && !Autostart && !RunAsAdmin;
}

/// <summary>앱의 마지막 구역 — 모니터 식별자, 레이아웃 이름, 구역 번호(MEM-01, ZONE-06 「이름으로 찾는다」).</summary>
internal sealed class ZoneMemoryEntry
{
    public string Monitor { get; set; } = "";
    public string Layout { get; set; } = "";
    public int Zone { get; set; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AppState))]
internal sealed partial class StateJsonContext : JsonSerializerContext;

/// <summary>상태 파일 읽기·쓰기. exe 폴더가 읽기 전용이면 메모리에만 둔다(MEM-01 「실행 중에만」).</summary>
internal sealed class StateStore
{
    private readonly AppFiles _files;

    public StateStore(AppFiles files, string machineId)
    {
        _files = files;
        MachineId = machineId;
        State = Load();
    }

    public AppState State { get; private set; }

    /// <summary>지금 PC·사용자의 식별자(해시).</summary>
    public string MachineId { get; }

    /// <summary>이 PC·사용자의 기록. 없으면 만든다(저장은 <see cref="Save"/> 때).</summary>
    public MachineRecord ThisMachine
    {
        get
        {
            foreach (var m in State.Machines)
                if (m.Id == MachineId) return m;
            var record = new MachineRecord { Id = MachineId };
            State.Machines.Add(record);
            return record;
        }
    }

    /// <summary>이 PC 기록이 있으면 돌려준다(만들지 않는다).</summary>
    public MachineRecord? FindThisMachine()
    {
        foreach (var m in State.Machines)
            if (m.Id == MachineId) return m;
        return null;
    }

    private AppState Load()
    {
        AppState? s = ReadFile();
        if (s is null && File.Exists(_files.StatePath)) Log.Warn("state file unreadable, starting empty");
        return s ?? new AppState();
    }

    private AppState? ReadFile()
    {
        try
        {
            if (!File.Exists(_files.StatePath)) return null;
            string json = File.ReadAllText(_files.StatePath);
            AppState? s = JsonSerializer.Deserialize(json, StateJsonContext.Default.AppState);
            if (s is null) return null;
            s.Machines ??= [];
            s.ZoneMemory = new Dictionary<string, ZoneMemoryEntry>(s.ZoneMemory ?? [], StringComparer.OrdinalIgnoreCase);
            return s;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Debug($"state file read failed: {ex.GetType().Name}");
            return null;
        }
    }

    /// <summary>파일에 쓴다. 읽기 전용이면 쓰지 않는다. 실패하면 false.</summary>
    public bool Save()
    {
        if (!_files.IsWritable) return false;
        // 빈 PC 기록은 남기지 않는다(흔적 제거 뒤 그 PC 의 기록이 사라져야 한다 — CFG-10).
        State.Machines.RemoveAll(m => m.IsEmpty);
        try
        {
            // 같은 폴더를 같은 PC 의 다른 사용자가 동시에 쓰면(빠른 사용자 전환 — 단일 실행 잠금은 로그온 세션마다 따로다) 서로의 기록을
            // 덮어쓴다. 저장 직전에 파일을 다시 읽어 다른 PC·사용자 기록은 파일 쪽을 지킨다(2026-12-15 리뷰). 구역 기억은 이쪽 것을 쓴다.
            AppState? onDisk = ReadFile();
            if (onDisk is not null)
            {
                var mine = State.Machines.Where(m => m.Id == MachineId).ToList();
                State.Machines = [.. onDisk.Machines.Where(m => m.Id != MachineId && !m.IsEmpty), .. mine];
            }
            string json = JsonSerializer.Serialize(State, StateJsonContext.Default.AppState);
            AppFiles.WriteAtomic(_files.StatePath, json);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"state file write failed: {ex.GetType().Name}");
            return false;
        }
    }
}

/// <summary>
/// 지금 PC·사용자 식별자. Windows 설치마다 다른 MachineGuid(읽기만 한다)와 사용자 SID 를 합쳐 SHA-256 으로 해시하고 앞 16자만 쓴다.
/// 폴더를 USB 로 다른 PC 에 가져가면 값이 달라서 그 PC 에서는 시스템 옵션이 꺼진 것으로 보인다(docs/features.md 3절).
/// </summary>
internal static class MachineIdentity
{
    public static string Compute()
    {
        string guid = ReadMachineGuid();
        string sid = System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value ?? Environment.UserName;
        return Hash(guid, sid);
    }

    public static string Hash(string machineGuid, string userSid)
    {
        byte[] bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"Tessella|{machineGuid}|{userSid}"));
        return Convert.ToHexString(bytes, 0, 8).ToLowerInvariant();
    }

    public static string CurrentUserSid() => System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value ?? "";

    private static string ReadMachineGuid()
    {
        try
        {
            using var key = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64)
                .OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
            if (key?.GetValue("MachineGuid") is string g && g.Length > 0) return g;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            Log.Warn($"MachineGuid unreadable: {ex.Message}");
        }
        return Environment.MachineName;
    }
}
