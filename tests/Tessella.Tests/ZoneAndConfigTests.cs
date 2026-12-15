// SPDX-License-Identifier: GPL-3.0-or-later

using Tessella.App.Config;
using Tessella.App.Zones;
using Tessella.Core.Geometry;

namespace Tessella.Tests;

/// <summary>구역 픽셀 계산(ZONE-06), 설정 파일 검사(CFG-05), 모니터 고르기(MON-01).</summary>
public class ZoneAndConfigTests
{
    private static CompiledLayout Layout(string json)
    {
        var s = SettingsCompiler.Parse($$"""{ "layouts": [ {{json}} ], "monitors": [] }""", out var errors);
        Assert.True(errors.Count == 0, string.Join("\n", errors));
        return Assert.Single(s!.AllLayouts);
    }

    [Fact]
    public void Neighbouring_zones_share_rounded_boundaries()
    {
        var l = Layout("""{ "name": "3", "columns": [1, 1, 1] }""");
        foreach (int width in new[] { 1000, 1001, 1919, 3440, 2559 })
        {
            var z = ZoneGeometry.ToPixels(l, new RectI(-7, 3, -7 + width, 803));
            Assert.Equal(-7, z[0].Left);
            Assert.Equal(z[0].Right, z[1].Left);
            Assert.Equal(z[1].Right, z[2].Left);
            Assert.Equal(-7 + width, z[2].Right);
        }
    }

    [Fact]
    public void Custom_zones_with_same_ratio_share_boundaries()
    {
        var l = Layout("""{ "name": "m", "zones": [[0, 0, 0.6, 1], [0.6, 0, 1, 0.5], [0.6, 0.5, 1, 1]] }""");
        var z = ZoneGeometry.ToPixels(l, new RectI(0, 0, 1001, 777));
        Assert.Equal(z[0].Right, z[1].Left);
        Assert.Equal(z[1].Bottom, z[2].Top);
        Assert.Equal(777, z[2].Bottom);
    }

    [Fact]
    public void Grid_order_is_row_major()
    {
        var l = Layout("""{ "name": "g", "columns": [1, 1], "rows": [1, 1] }""");
        var z = ZoneGeometry.ToPixels(l, new RectI(0, 0, 100, 100));
        Assert.Equal(new RectI(0, 0, 50, 50), z[0]);
        Assert.Equal(new RectI(50, 0, 100, 50), z[1]);
        Assert.Equal(new RectI(0, 50, 50, 100), z[2]);
        Assert.Equal(2, ZoneGeometry.ZoneAt(z, 10, 90));
        Assert.Equal(-1, ZoneGeometry.ZoneAt(z, 100, 10));
    }

    [Fact]
    public void Weights_set_proportions()
    {
        var l = Layout("""{ "name": "w", "columns": [2, 1] }""");
        var z = ZoneGeometry.ToPixels(l, new RectI(0, 0, 300, 100));
        Assert.Equal(200, z[0].Right);
    }

    [Theory]
    [InlineData("""{ "name": "x", "columns": [1], "zones": [[0,0,1,1]] }""")]
    [InlineData("""{ "name": "x" }""")]
    [InlineData("""{ "name": "x", "columns": [0, 1] }""")]
    [InlineData("""{ "name": "x", "zones": [[0, 0, 0.6, 1], [0.5, 0, 1, 1]] }""")]
    [InlineData("""{ "name": "x", "zones": [[0, 0, 1.2, 1]] }""")]
    [InlineData("""{ "name": "x", "zones": [[0.5, 0, 0.4, 1]] }""")]
    [InlineData("""{ "name": "x", "zones": [[0, 0, 1]] }""")]
    [InlineData("""{ "name": "", "columns": [1] }""")]
    public void Bad_layouts_are_rejected(string layoutJson)
    {
        var s = SettingsCompiler.Parse($$"""{ "layouts": [ {{layoutJson}} ], "monitors": [] }""", out var errors);
        Assert.Null(s);
        Assert.NotEmpty(errors);
    }

    [Fact]
    public void Duplicate_layout_names_are_rejected()
    {
        var s = SettingsCompiler.Parse("""{ "layouts": [ { "name": "a", "columns": [1] }, { "name": "A", "rows": [1] } ], "monitors": [] }""", out var errors);
        Assert.Null(s);
        Assert.Single(errors);
    }

    [Fact]
    public void Monitor_rule_must_reference_existing_layout()
    {
        var s = SettingsCompiler.Parse("""{ "monitors": [ { "monitor": "primary", "layouts": ["nope"] } ] }""", out var errors);
        Assert.Null(s);
        Assert.Single(errors);
    }

    [Theory]
    [InlineData("""{ "snapDistance": -1 }""")]
    [InlineData("""{ "snapDistance": 101 }""")]
    [InlineData("""{ "language": "fr" }""")]
    [InlineData("""{ "logLevel": "verbose" }""")]
    [InlineData("""{ "preview": { "color": "blue" } }""")]
    [InlineData("""{ "preview": { "thickness": 0 } }""")]
    [InlineData("""{ "zoneStyle": { "opacity": 2 } }""")]
    [InlineData("""{ "excludedApps": [""] }""")]
    [InlineData("""{ "snapDistance": "ten" }""")]
    [InlineData("""{ "snapDistance": 10, """)]
    [InlineData("""[]""")]
    public void Bad_values_are_rejected(string json)
    {
        Assert.Null(SettingsCompiler.Parse(json, out var errors));
        Assert.NotEmpty(errors);
    }

    [Fact]
    public void Comments_trailing_commas_and_unknown_keys_are_accepted()
    {
        var s = SettingsCompiler.Parse("""
            {
              // comment
              "snapDistance": 20, /* block */
              "futureKey": { "x": 1 },
              "excludedApps": ["chrome", "foo.exe",],
            }
            """, out var errors);
        Assert.Empty(errors);
        Assert.Equal(20, s!.SnapDistance);
        Assert.Equal(2, s.Excluded.Count);
    }

    [Theory] // ZONE-06·MON-01: 기본값의 모니터 전용 줄은 그 모니터에만, 나머지는 가로·세로 줄로
    [InlineData(@"\\?\DISPLAY#IPS3400#5&58d731d&0&UID4354#{e6f07b5f-ee97-4a90-b076-33f57bf4eaa7}", true, false, "center big,3 columns,center + 4,2 columns,main + 2")]
    [InlineData(@"\\?\DISPLAY#IPS3400#5&1111111&0&UID9999#{e6f07b5f-ee97-4a90-b076-33f57bf4eaa7}", false, false, "center big,3 columns,center + 4,2 columns,main + 2")]
    [InlineData(@"\\?\DISPLAY#AUO75AC#5&3598922c&0&UID512#{e6f07b5f-ee97-4a90-b076-33f57bf4eaa7}", false, false, "2 columns,wide left,wide right,2x2")]
    [InlineData(@"\\?\DISPLAY#AUO75AC#5&3598922c&0&UID512#{e6f07b5f-ee97-4a90-b076-33f57bf4eaa7}", true, false, "2 columns,wide left,wide right,2x2")]
    [InlineData(@"\\?\DISPLAY#DEL4321#5&2222222&0&UID1#{e6f07b5f-ee97-4a90-b076-33f57bf4eaa7}", true, false, "2 columns,3 columns,2x2,main + 2")]
    [InlineData(@"\\?\DISPLAY#DEL4321#5&2222222&0&UID1#{e6f07b5f-ee97-4a90-b076-33f57bf4eaa7}", false, true, "2 rows,3 rows")]
    public void Default_monitor_rules_pick_the_right_list(string deviceId, bool primary, bool portrait, string expected)
    {
        var rule = MonitorSelector.Select(Settings.Defaults.MonitorRules, deviceId, primary, portrait);
        Assert.Equal(expected, string.Join(",", rule!.Layouts.Select(l => l.Name)));
    }

    [Fact]
    public void Default_file_matches_default_settings_in_both_languages()
    {
        Settings defaults = Settings.Defaults;
        foreach (bool korean in new[] { true, false })
        {
            var s = SettingsCompiler.Parse(DefaultConfigText.Build(korean), out var errors);
            Assert.True(errors.Count == 0, string.Join("\n", errors));
            Assert.Equal(defaults.SnapDistance, s!.SnapDistance);
            Assert.Equal(defaults.Language, s.Language);
            Assert.Equal(defaults.PreviewColor, s.PreviewColor);
            Assert.Equal(defaults.PreviewThickness, s.PreviewThickness);
            Assert.Equal(defaults.PreviewOpacity, s.PreviewOpacity);
            Assert.Equal(defaults.ZoneColor, s.ZoneColor);
            Assert.Equal(defaults.ZoneOpacity, s.ZoneOpacity);
            Assert.Equal(defaults.ZoneHighlightOpacity, s.ZoneHighlightOpacity);
            Assert.Equal(defaults.ZoneBorderColor, s.ZoneBorderColor);
            Assert.Equal(defaults.ZoneBorderOpacity, s.ZoneBorderOpacity);
            Assert.Equal(defaults.ZoneBorderThickness, s.ZoneBorderThickness);
            Assert.Equal(defaults.UpdateCheckEnabled, s.UpdateCheckEnabled);
            Assert.Equal(defaults.LogLevel, s.LogLevel);
            Assert.Equal(defaults.AllLayouts.Select(l => (l.Name, string.Join(";", l.Zones))), s.AllLayouts.Select(l => (l.Name, string.Join(";", l.Zones))));
            Assert.Equal(defaults.MonitorRules.Select(m => (m.Monitor, string.Join(",", m.Layouts.Select(l => l.Name)))),
                s.MonitorRules.Select(m => (m.Monitor, string.Join(",", m.Layouts.Select(l => l.Name)))));
        }
    }

    [Theory]
    [InlineData("#3B82F6", 0xFF3B82F6u)]
    [InlineData("#803B82F6", 0x803B82F6u)]
    [InlineData(" #ffffff ", 0xFFFFFFFFu)]
    public void Colors_parse(string s, uint argb)
    {
        Assert.True(SettingsCompiler.TryParseColor(s, out uint v));
        Assert.Equal(argb, v);
    }

    [Theory]
    [InlineData("3B82F6")]
    [InlineData("#3B82F")]
    [InlineData("#GGGGGG")]
    [InlineData(null)]
    public void Bad_colors_fail(string? s) => Assert.False(SettingsCompiler.TryParseColor(s, out _));

    private static readonly IReadOnlyList<MonitorRule> Rules =
    [
        new("default", []), new("landscape", []), new("portrait", []), new("primary", []), new("DEL40A3#5&1234", []),
    ];

    [Theory]
    [InlineData(@"\\?\DISPLAY#DEL40A3#5&1234&0&UID1", false, false, "DEL40A3#5&1234")] // 식별자 먼저
    [InlineData(@"\\?\DISPLAY#AUO75AC#5", true, false, "primary")]                     // 주 모니터
    [InlineData(@"\\?\DISPLAY#AUO75AC#5", false, true, "portrait")]                    // 방향
    [InlineData(@"\\?\DISPLAY#AUO75AC#5", false, false, "landscape")]
    public void Monitor_rule_order(string id, bool primary, bool portrait, string expected)
    {
        Assert.Equal(expected, MonitorSelector.Select(Rules, id, primary, portrait)!.Monitor);
    }

    [Fact]
    public void Default_rule_is_last_resort_and_missing_rule_gives_null()
    {
        Assert.Equal("default", MonitorSelector.Select([new("default", []), new("portrait", [])], "x", false, false)!.Monitor);
        Assert.Null(MonitorSelector.Select([new("portrait", [])], "x", false, false));
    }

    [Fact]
    public void Short_id_fragments_and_keywords_are_not_id_matches()
    {
        Assert.False(MonitorSelector.IsIdMatch("DEL", @"\\?\DISPLAY#DEL40A3"));
        Assert.False(MonitorSelector.IsIdMatch("primary", "primary"));
        Assert.True(MonitorSelector.IsIdMatch(@"\\?\DISPLAY#DEL40A3", @"\\?\display#del40a3"));
    }
}

/// <summary>앱별 구역 기억 — 기억한 구역을 지금 화면에서 찾기(MEM-01).</summary>
public class ZoneMemoryResolveTests
{
    private static readonly Tessella.Core.Displays.MonitorInfo Main =
        new(1, new RectI(0, 0, 1920, 1080), new RectI(0, 0, 1920, 1040), 96, true, @"\\.\DISPLAY1", @"\\?\DISPLAY#AAA0001#1", "A");

    private static Tessella.App.State.ZoneMemoryEntry Entry(string monitor, string layout, int zone) => new() { Monitor = monitor, Layout = layout, Zone = zone };

    [Fact]
    public void Finds_zone_by_monitor_id_and_layout_name()
    {
        var r = Tessella.App.Memory.ZoneMemoryService.Resolve(Entry(@"\\?\display#aaa0001#1", "2 COLUMNS", 1), Settings.Defaults, [Main]);
        Assert.Equal(new RectI(960, 0, 1920, 1040), r);
    }

    [Theory]
    [InlineData(@"\\?\DISPLAY#BBB0002#1", "2 columns", 0)] // 그 모니터가 없음(다른 PC 로 가져감)
    [InlineData(@"\\?\DISPLAY#AAA0001#1", "renamed", 0)]   // 레이아웃 이름이 바뀜
    [InlineData(@"\\?\DISPLAY#AAA0001#1", "2 rows", 0)]    // 이 모니터(가로)의 목록에 없는 레이아웃
    [InlineData(@"\\?\DISPLAY#AAA0001#1", "2 columns", 5)] // 구역 번호가 없음
    public void Missing_target_is_skipped(string monitor, string layout, int zone)
    {
        Assert.Null(Tessella.App.Memory.ZoneMemoryService.Resolve(Entry(monitor, layout, zone), Settings.Defaults, [Main]));
    }
}
