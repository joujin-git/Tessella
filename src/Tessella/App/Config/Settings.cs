// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using System.Text.Json;
using Tessella.App.Localization;
using Tessella.App.Targeting;
using Tessella.Core.Displays;
using Tessella.Core.Logging;

namespace Tessella.App.Config;

/// <summary>구역 하나 — 작업 영역에 대한 비율 [왼쪽, 위, 오른쪽, 아래] (ZONE-06).</summary>
internal readonly record struct ZoneRatio(double Left, double Top, double Right, double Bottom);

/// <summary>검사를 마친 레이아웃(이름 + 구역 목록). 구역 번호는 목록 순서(0부터)다.</summary>
internal sealed record CompiledLayout(string Name, IReadOnlyList<ZoneRatio> Zones);

/// <summary>모니터 고르기 항목 — <c>monitor</c> 값과 그 모니터에 쓸 레이아웃들(MON-01).</summary>
internal sealed record MonitorRule(string Monitor, IReadOnlyList<CompiledLayout> Layouts);

/// <summary>
/// 검사를 마치고 앱이 바로 쓰는 설정. 설정 파일을 읽을 때마다 새로 만들고, 앱은 통째로 바꿔 끼운다(즉시 반영 — CFG-05).
/// </summary>
internal sealed class Settings
{
    public string Language { get; init; } = "auto";
    public int SnapDistance { get; init; } = 10;
    public uint PreviewColor { get; init; }
    public double PreviewThickness { get; init; }
    public double PreviewOpacity { get; init; }
    public uint ZoneColor { get; init; }
    public double ZoneOpacity { get; init; }
    public double ZoneHighlightOpacity { get; init; }
    public uint ZoneBorderColor { get; init; }
    public double ZoneBorderOpacity { get; init; }
    public double ZoneBorderThickness { get; init; }
    public ExcludedApps Excluded { get; init; } = new([]);
    public IReadOnlyList<CompiledLayout> AllLayouts { get; init; } = [];
    public IReadOnlyList<MonitorRule> MonitorRules { get; init; } = [];
    public bool UpdateCheckEnabled { get; init; } = true;
    public LogLevel LogLevel { get; init; } = LogLevel.Info;

    /// <summary>이 모니터의 레이아웃 목록. 「정확한 식별자 → 주 모니터 → 가로·세로 → 기본」 순서로 찾는다(MON-01 [T]). 없으면 빈 목록.</summary>
    public IReadOnlyList<CompiledLayout> LayoutsFor(MonitorInfo monitor) =>
        MonitorSelector.Select(MonitorRules, monitor.DeviceId, monitor.IsPrimary, monitor.IsPortrait)?.Layouts ?? [];

    public static Settings Defaults => SettingsCompiler.Compile(new AppConfig(), out _)!;
}

/// <summary>모니터에 맞는 레이아웃 규칙 고르기(MON-01). 순수 함수 — 단위 테스트 대상.</summary>
internal static class MonitorSelector
{
    public static MonitorRule? Select(IReadOnlyList<MonitorRule> rules, string deviceId, bool isPrimary, bool isPortrait)
    {
        foreach (var r in rules)
            if (IsIdMatch(r.Monitor, deviceId)) return r;
        if (isPrimary)
            foreach (var r in rules)
                if (r.Monitor.Equals("primary", StringComparison.OrdinalIgnoreCase)) return r;
        string orientation = isPortrait ? "portrait" : "landscape";
        foreach (var r in rules)
            if (r.Monitor.Equals(orientation, StringComparison.OrdinalIgnoreCase)) return r;
        foreach (var r in rules)
            if (r.Monitor.Equals("default", StringComparison.OrdinalIgnoreCase)) return r;
        return null;
    }

    /// <summary>
    /// 식별자 일치 — 같거나, 식별자의 한 부분(8글자 이상, 예: 모니터 모델 코드와 일련 부분)이면 같은 모니터로 본다.
    /// 예약어(primary 등)는 식별자로 보지 않는다.
    /// </summary>
    public static bool IsIdMatch(string selector, string deviceId)
    {
        if (selector.Length == 0 || deviceId.Length == 0) return false;
        if (IsKeyword(selector)) return false;
        if (selector.Equals(deviceId, StringComparison.OrdinalIgnoreCase)) return true;
        return selector.Length >= 8 && deviceId.Contains(selector, StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsKeyword(string s) =>
        s.Equals("primary", StringComparison.OrdinalIgnoreCase) || s.Equals("landscape", StringComparison.OrdinalIgnoreCase)
        || s.Equals("portrait", StringComparison.OrdinalIgnoreCase) || s.Equals("default", StringComparison.OrdinalIgnoreCase);
}

/// <summary>설정 파일 문자열 → <see cref="Settings"/>. 문제가 있으면 오류 목록(화면 언어)을 돌려준다.</summary>
internal static class SettingsCompiler
{
    public const int MaxZonesPerLayout = 64;
    public const int MaxWeights = 20;

    public static Settings? Parse(string json, out List<string> errors)
    {
        errors = [];
        AppConfig? config;
        try
        {
            config = JsonSerializer.Deserialize(json, ConfigJsonContext.Default.AppConfig);
        }
        catch (JsonException ex)
        {
            errors.Add(Strings.ErrJson((ex.LineNumber ?? 0) + 1, (ex.BytePositionInLine ?? 0) + 1, FirstLine(ex.Message)));
            return null;
        }
        if (config is null)
        {
            errors.Add(Strings.ErrRoot);
            return null;
        }
        return Compile(config, out errors);
    }

    private static string FirstLine(string s)
    {
        int i = s.IndexOf('\n');
        return i < 0 ? s : s[..i].TrimEnd();
    }

    public static Settings? Compile(AppConfig c, out List<string> errors)
    {
        errors = [];
        string lang = (c.Language ?? "").Trim().ToLowerInvariant();
        if (lang is not ("auto" or "ko" or "en")) errors.Add(Strings.ErrChoice("language", "\"auto\", \"ko\", \"en\""));

        if (c.SnapDistance is < 0 or > 100) errors.Add(Strings.ErrRange("snapDistance", "0", "100"));

        c.Preview ??= new PreviewStyle();
        c.ZoneStyle ??= new ZoneStyle();
        uint previewColor = ColorOrError(c.Preview.Color, "preview.color", errors);
        CheckRange(c.Preview.Thickness, 1, 20, "preview.thickness", errors);
        CheckRange(c.Preview.Opacity, 0.05, 1, "preview.opacity", errors);
        uint zoneColor = ColorOrError(c.ZoneStyle.Color, "zoneStyle.color", errors);
        uint zoneBorder = ColorOrError(c.ZoneStyle.BorderColor, "zoneStyle.borderColor", errors);
        CheckRange(c.ZoneStyle.Opacity, 0, 1, "zoneStyle.opacity", errors);
        CheckRange(c.ZoneStyle.HighlightOpacity, 0, 1, "zoneStyle.highlightOpacity", errors);
        CheckRange(c.ZoneStyle.BorderOpacity, 0, 1, "zoneStyle.borderOpacity", errors);
        CheckRange(c.ZoneStyle.BorderThickness, 0, 20, "zoneStyle.borderThickness", errors);

        var excluded = new List<string>();
        for (int i = 0; i < (c.ExcludedApps?.Count ?? 0); i++)
        {
            string s = c.ExcludedApps![i]?.Trim() ?? "";
            if (s.Length == 0) errors.Add(Strings.ErrExcludedEmpty(i));
            else excluded.Add(s);
        }

        var layouts = new List<CompiledLayout>();
        var byName = new Dictionary<string, CompiledLayout>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < (c.Layouts?.Count ?? 0); i++)
        {
            LayoutConfig l = c.Layouts![i];
            string name = l?.Name?.Trim() ?? "";
            if (l is null || name.Length == 0 || byName.ContainsKey(name))
            {
                errors.Add(Strings.ErrLayoutName(i));
                continue;
            }
            CompiledLayout? compiled = CompileLayout(l, name, errors);
            if (compiled is null) continue;
            layouts.Add(compiled);
            byName[name] = compiled;
        }

        var rules = new List<MonitorRule>();
        for (int i = 0; i < (c.Monitors?.Count ?? 0); i++)
        {
            MonitorLayoutsConfig m = c.Monitors![i];
            string monitor = m?.Monitor?.Trim() ?? "";
            if (monitor.Length == 0)
            {
                errors.Add(Strings.ErrMonitorEmpty(i));
                continue;
            }
            var list = new List<CompiledLayout>();
            foreach (string? name in m!.Layouts ?? [])
            {
                string n = name?.Trim() ?? "";
                if (byName.TryGetValue(n, out var layout)) list.Add(layout);
                else errors.Add(Strings.ErrMonitorLayout(i, n));
            }
            rules.Add(new MonitorRule(monitor, list));
        }

        string level = (c.LogLevel ?? "").Trim().ToLowerInvariant();
        LogLevel? logLevel = level switch
        {
            "debug" => LogLevel.Debug,
            "info" => LogLevel.Info,
            "warn" => LogLevel.Warn,
            "error" => LogLevel.Error,
            _ => null,
        };
        if (logLevel is null) errors.Add(Strings.ErrChoice("logLevel", "\"debug\", \"info\", \"warn\", \"error\""));

        if (errors.Count > 0) return null;
        return new Settings
        {
            Language = lang,
            SnapDistance = c.SnapDistance,
            PreviewColor = previewColor,
            PreviewThickness = c.Preview.Thickness,
            PreviewOpacity = c.Preview.Opacity,
            ZoneColor = zoneColor,
            ZoneOpacity = c.ZoneStyle.Opacity,
            ZoneHighlightOpacity = c.ZoneStyle.HighlightOpacity,
            ZoneBorderColor = zoneBorder,
            ZoneBorderOpacity = c.ZoneStyle.BorderOpacity,
            ZoneBorderThickness = c.ZoneStyle.BorderThickness,
            Excluded = new ExcludedApps(excluded),
            AllLayouts = layouts,
            MonitorRules = rules,
            UpdateCheckEnabled = c.UpdateCheckEnabled,
            LogLevel = logLevel!.Value,
        };
    }

    private static CompiledLayout? CompileLayout(LayoutConfig l, string name, List<string> errors)
    {
        bool grid = l.Columns is not null || l.Rows is not null;
        bool custom = l.Zones is not null;
        if (grid == custom)
        {
            errors.Add(Strings.ErrLayoutShape(name));
            return null;
        }
        var zones = new List<ZoneRatio>();
        if (grid)
        {
            List<double> cols = l.Columns is { Count: > 0 } ? l.Columns : [1];
            List<double> rows = l.Rows is { Count: > 0 } ? l.Rows : [1];
            if (cols.Count > MaxWeights || rows.Count > MaxWeights || cols.Exists(v => !(v > 0) || double.IsInfinity(v)) || rows.Exists(v => !(v > 0) || double.IsInfinity(v)))
            {
                errors.Add(Strings.ErrLayoutWeights(name));
                return null;
            }
            double[] xs = Boundaries(cols);
            double[] ys = Boundaries(rows);
            for (int r = 0; r < rows.Count; r++)
                for (int col = 0; col < cols.Count; col++)
                    zones.Add(new ZoneRatio(xs[col], ys[r], xs[col + 1], ys[r + 1]));
        }
        else
        {
            if (l.Zones!.Count is 0 or > MaxZonesPerLayout)
            {
                errors.Add(Strings.ErrZoneCount(name));
                return null;
            }
            for (int i = 0; i < l.Zones.Count; i++)
            {
                List<double>? z = l.Zones[i];
                if (z is null || z.Count != 4 || z.Exists(v => double.IsNaN(v) || v < 0 || v > 1) || !(z[0] < z[2]) || !(z[1] < z[3]))
                {
                    errors.Add(Strings.ErrZoneRect(name, i));
                    return null;
                }
                zones.Add(new ZoneRatio(z[0], z[1], z[2], z[3]));
            }
            for (int a = 0; a < zones.Count; a++)
                for (int b = a + 1; b < zones.Count; b++)
                    if (Overlaps(zones[a], zones[b]))
                    {
                        errors.Add(Strings.ErrZoneOverlap(name, a, b));
                        return null;
                    }
        }
        if (zones.Count > MaxZonesPerLayout)
        {
            errors.Add(Strings.ErrZoneCount(name));
            return null;
        }
        return new CompiledLayout(name, zones);
    }

    /// <summary>비율 숫자 → 0~1 경계 목록. 마지막 경계는 정확히 1 이다.</summary>
    private static double[] Boundaries(List<double> weights)
    {
        double total = 0;
        foreach (double w in weights) total += w;
        var b = new double[weights.Count + 1];
        double acc = 0;
        for (int i = 0; i < weights.Count; i++)
        {
            b[i] = acc / total;
            acc += weights[i];
        }
        b[^1] = 1;
        return b;
    }

    /// <summary>넓이가 있는 겹침(경계를 나눠 쓰는 것은 겹침이 아니다). 반올림 오차는 무시한다.</summary>
    private static bool Overlaps(ZoneRatio a, ZoneRatio b)
    {
        const double eps = 1e-6;
        return a.Left < b.Right - eps && b.Left < a.Right - eps && a.Top < b.Bottom - eps && b.Top < a.Bottom - eps;
    }

    private static void CheckRange(double v, double min, double max, string key, List<string> errors)
    {
        if (double.IsNaN(v) || v < min || v > max)
            errors.Add(Strings.ErrRange(key, min.ToString(CultureInfo.InvariantCulture), max.ToString(CultureInfo.InvariantCulture)));
    }

    private static uint ColorOrError(string? s, string key, List<string> errors)
    {
        if (TryParseColor(s, out uint argb)) return argb;
        errors.Add(Strings.ErrColor(key));
        return 0;
    }

    /// <summary>"#RRGGBB"(불투명) 또는 "#AARRGGBB" → ARGB.</summary>
    public static bool TryParseColor(string? s, out uint argb)
    {
        argb = 0;
        if (s is null) return false;
        s = s.Trim();
        if (s.Length is not (7 or 9) || s[0] != '#') return false;
        if (!uint.TryParse(s.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v)) return false;
        argb = s.Length == 7 ? 0xFF000000u | v : v;
        return true;
    }
}
