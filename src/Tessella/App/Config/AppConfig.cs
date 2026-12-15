// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json.Serialization;

namespace Tessella.App.Config;

/// <summary>
/// <c>Tessella_config.json</c> 의 모양(docs/features.md 3절). 키는 영어 camelCase 다.
/// 시스템 옵션(CFG-07·08·11)은 여기 없다 — 트레이에서만 켜고 끄며 <c>Tessella_state.json</c> 에 PC·사용자별로 적는다.
/// 파일에 없는 키는 아래 기본값을 쓴다.
/// </summary>
internal sealed class AppConfig
{
    /// <summary>화면 언어 — auto·ko·en (CFG-05).</summary>
    public string Language { get; set; } = "auto";

    /// <summary>흡착 거리(px, 배율 100% 기준 — 모니터 배율에 맞춰 늘린다, MAG-01).</summary>
    public int SnapDistance { get; set; } = 10;

    /// <summary>미리보기 테두리 모양(MAG-01).</summary>
    public PreviewStyle Preview { get; set; } = new();

    /// <summary>구역 표시 모양(VIS-02).</summary>
    public ZoneStyle ZoneStyle { get; set; } = new();

    /// <summary>제외 앱(CFG-01) — exe 이름 부분 일치, <c>.exe</c> 까지 쓰면 정확히 일치, 스토어 앱은 앱 ID.</summary>
    public List<string> ExcludedApps { get; set; } = [];

    /// <summary>구역 레이아웃 정의(ZONE-06).</summary>
    public List<LayoutConfig> Layouts { get; set; } = DefaultLayouts();

    /// <summary>모니터별 레이아웃 목록(MON-01).</summary>
    public List<MonitorLayoutsConfig> Monitors { get; set; } = DefaultMonitors();

    /// <summary>
    /// 시작할 때 GitHub 에서 새 버전을 한 번 확인한다(CFG-09). 기본 끔 — 2026-12-15 흔적 검사에서 HTTPS 인증서 확인이
    /// %USERPROFILE%\AppData\LocalLow\Microsoft\CryptnetFlushCache 를 남겨서 사용자가 끈 채로 두기로 정했다(같은 날 사용자 결정).
    /// 필요한 사용자는 설정 파일에서 켠다.
    /// </summary>
    public bool UpdateCheckEnabled { get; set; }

    /// <summary>로그 수준 — debug·info·warn·error.</summary>
    public string LogLevel { get; set; } = "info";

    public static List<LayoutConfig> DefaultLayouts() =>
    [
        new() { Name = "2 columns", Columns = [1, 1] },
        new() { Name = "3 columns", Columns = [1, 1, 1] },
        new() { Name = "2x2", Columns = [1, 1], Rows = [1, 1] },
        new() { Name = "main + 2", Zones = [[0, 0, 0.6, 1], [0.6, 0, 1, 0.5], [0.6, 0.5, 1, 1]] },
        new() { Name = "2 rows", Rows = [1, 1] },
        new() { Name = "3 rows", Rows = [1, 1, 1] },
        // 울트라와이드·노트북 화면용 (ZONE-06, 2026-12-15 사용자 요청 — 실사용 설정을 기본값으로)
        new() { Name = "center big", Columns = [1, 2, 1] },
        new() { Name = "center + 4", Zones = [[0, 0, 0.25, 0.5], [0, 0.5, 0.25, 1], [0.25, 0, 0.75, 1], [0.75, 0, 1, 0.5], [0.75, 0.5, 1, 1]] },
        new() { Name = "wide left", Columns = [2, 1] },
        new() { Name = "wide right", Columns = [1, 2] },
    ];

    /// <summary>
    /// 모니터별 기본 목록. 앞의 두 줄은 개발자 PC 의 울트라와이드(IPS3400)·노트북 화면(AUO75AC)용이다(2026-12-15 사용자 결정 —
    /// 기본값 복원 뒤에도 같게). 다른 PC 에서는 맞는 모니터가 없어 건너뛰고 가로·세로 줄을 쓴다(MON-01, ZONE-06).
    /// </summary>
    public static List<MonitorLayoutsConfig> DefaultMonitors() =>
    [
        new() { Monitor = "DISPLAY#IPS3400", Layouts = ["center big", "3 columns", "center + 4", "2 columns", "main + 2"] },
        new() { Monitor = "DISPLAY#AUO75AC", Layouts = ["2 columns", "wide left", "wide right", "2x2"] },
        new() { Monitor = "landscape", Layouts = ["2 columns", "3 columns", "2x2", "main + 2"] },
        new() { Monitor = "portrait", Layouts = ["2 rows", "3 rows"] },
    ];
}

internal sealed class PreviewStyle
{
    public string Color { get; set; } = "#3B82F6";

    /// <summary>테두리 두께(px, 배율 100% 기준).</summary>
    public double Thickness { get; set; } = 3;

    public double Opacity { get; set; } = 0.9;
}

internal sealed class ZoneStyle
{
    public string Color { get; set; } = "#3B82F6";

    /// <summary>구역 바탕의 불투명도.</summary>
    public double Opacity { get; set; } = 0.18;

    /// <summary>커서가 있는 구역의 불투명도.</summary>
    public double HighlightOpacity { get; set; } = 0.45;

    public string BorderColor { get; set; } = "#FFFFFF";

    public double BorderOpacity { get; set; } = 0.85;

    /// <summary>구역 테두리 두께(px, 배율 100% 기준).</summary>
    public double BorderThickness { get; set; } = 2;
}

/// <summary>
/// 레이아웃 하나(ZONE-06). 기본 모양은 <see cref="Columns"/>·<see cref="Rows"/>(비율 숫자 — 예: [2, 1] 이면 2:1)로,
/// 그 밖의 모양은 <see cref="Zones"/>(작업 영역에 대한 비율 [왼쪽, 위, 오른쪽, 아래])로 적는다.
/// </summary>
internal sealed class LayoutConfig
{
    public string Name { get; set; } = "";
    public List<double>? Columns { get; set; }
    public List<double>? Rows { get; set; }
    public List<List<double>>? Zones { get; set; }
}

/// <summary>
/// 모니터 하나 또는 모니터 종류에 줄 레이아웃 목록(MON-01). <see cref="Monitor"/> 는 모니터 식별자(로그 첫머리에 적힘),
/// <c>primary</c>, <c>landscape</c>, <c>portrait</c>, <c>default</c> 중 하나다.
/// 고르는 순서는 「정확한 식별자 → 주 모니터 → 가로·세로 방향 → 기본」이다.
/// </summary>
internal sealed class MonitorLayoutsConfig
{
    public string Monitor { get; set; } = "";
    public List<string> Layouts { get; set; } = [];
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    ReadCommentHandling = System.Text.Json.JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    WriteIndented = true)]
[JsonSerializable(typeof(AppConfig))]
internal sealed partial class ConfigJsonContext : JsonSerializerContext;
