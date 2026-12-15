// SPDX-License-Identifier: GPL-3.0-or-later

namespace Tessella.App.Config;

/// <summary>
/// 처음 실행·기본값 복원 때 쓰는 설정 파일 내용. 사람이 메모장으로 고치는 파일이라 설명 주석을 단다(화면 언어로).
/// 값은 <see cref="AppConfig"/> 의 기본값과 같아야 한다 — 단위 테스트가 확인한다.
/// </summary>
internal static class DefaultConfigText
{
    public static string Build(bool korean) => korean ? Korean : English;

    private const string Korean = """
{
  // Tessella 설정 파일. 저장하면 바로 반영됩니다. // 로 시작하는 줄은 설명입니다.
  // 문법이 틀리면 알린 뒤 이전 설정으로 계속합니다. 처음 상태로 돌리려면 트레이 메뉴 「기본값 복원」.
  // 시스템 옵션(Windows 스냅 끄기·자동 실행·관리자 권한)은 여기 없고 트레이 메뉴에서만 켜고 끕니다.

  // 화면 언어: "auto"(Windows 언어를 따름), "ko", "en"
  "language": "auto",

  // 흡착 거리(px, 배율 100% 기준 — 모니터 배율에 맞춰 늘어남). 0 이면 붙지 않음. 0~100
  "snapDistance": 10,

  // 끄는 동안 붙을 자리를 보여 주는 테두리. 색은 "#RRGGBB" 또는 "#AARRGGBB", 두께는 px(배율 100% 기준)
  "preview": {
    "color": "#3B82F6",
    "thickness": 3,
    "opacity": 0.9
  },

  // 구역 표시(창을 끄는 중 오른쪽 버튼). 불투명도는 0~1
  "zoneStyle": {
    "color": "#3B82F6",
    "opacity": 0.18,
    "highlightOpacity": 0.45,
    "borderColor": "#FFFFFF",
    "borderOpacity": 0.85,
    "borderThickness": 2
  },

  // 제외 앱: 흡착·구역·구역 기억이 동작하지 않고 다른 창도 붙지 않습니다.
  // 이름 일부(예: "chrome")는 부분 일치, ".exe" 까지 쓰면(예: "chrome.exe") 정확히 일치. 스토어 앱은 앱 ID 도 됩니다.
  "excludedApps": [],

  // 구역 레이아웃. 창을 끄는 중 오른쪽 버튼을 누를 때마다 1 → 2 → … → 끔 순서로 바뀝니다.
  // - "columns"·"rows": 비율 숫자. [2, 1] 이면 2:1. 둘 다 쓰면 격자.
  // - "zones": 작업 영역에 대한 비율 [왼쪽, 위, 오른쪽, 아래] 목록(0~1). 한 레이아웃 안의 구역은 겹치면 안 됩니다.
  // 이름은 겹치면 안 됩니다(앱별 구역 기억이 이름으로 찾습니다).
  "layouts": [
    { "name": "2 columns", "columns": [1, 1] },
    { "name": "3 columns", "columns": [1, 1, 1] },
    { "name": "2x2", "columns": [1, 1], "rows": [1, 1] },
    { "name": "main + 2", "zones": [[0, 0, 0.6, 1], [0.6, 0, 1, 0.5], [0.6, 0.5, 1, 1]] },
    { "name": "2 rows", "rows": [1, 1] },
    { "name": "3 rows", "rows": [1, 1, 1] },

    // 울트라와이드(3440×1440)용
    // 가운데를 넓게: 왼쪽 1/4 | 가운데 1/2 | 오른쪽 1/4
    { "name": "center big", "columns": [1, 2, 1] },
    // 가운데를 넓게 + 양옆을 위아래로 둘씩(5칸)
    { "name": "center + 4", "zones": [[0, 0, 0.25, 0.5], [0, 0.5, 0.25, 1], [0.25, 0, 0.75, 1], [0.75, 0, 1, 0.5], [0.75, 0.5, 1, 1]] },

    // 노트북 화면(2560×1600, 배율 150%)용 — 3등분은 칸이 좁아 2:1 로 나눔
    // 왼쪽 2/3 | 오른쪽 1/3
    { "name": "wide left", "columns": [2, 1] },
    // 왼쪽 1/3 | 오른쪽 2/3
    { "name": "wide right", "columns": [1, 2] }
  ],

  // 모니터별 레이아웃 목록. "monitor" 는 모니터 식별자(로그 파일 첫머리에 적힘), "primary"(주 모니터),
  // "landscape"(가로), "portrait"(세로), "default" 중 하나. 「식별자 → 주 모니터 → 가로·세로 → default」 순서로 찾습니다.
  // 식별자는 8글자 이상이면 일부만 써도 됩니다(예: 모델 부분 "DISPLAY#IPS3400" — 다른 단자에 꽂아도 맞음).
  // 앞의 두 줄은 특정 모니터용 예시입니다. 그 모니터가 없으면 건너뛰고 아래 "landscape"·"portrait" 를 씁니다.
  "monitors": [
    // 울트라와이드 모니터(IPS3400)
    { "monitor": "DISPLAY#IPS3400", "layouts": ["center big", "3 columns", "center + 4", "2 columns", "main + 2"] },
    // 노트북 화면(AUO75AC)
    { "monitor": "DISPLAY#AUO75AC", "layouts": ["2 columns", "wide left", "wide right", "2x2"] },
    { "monitor": "landscape", "layouts": ["2 columns", "3 columns", "2x2", "main + 2"] },
    { "monitor": "portrait", "layouts": ["2 rows", "3 rows"] }
  ],

  // 시작할 때 GitHub 에서 새 버전을 한 번 확인합니다. false 면 인터넷에 접속하지 않습니다.
  // 켜면 Windows 가 HTTPS 인증서 확인 기록(AppData\LocalLow\Microsoft\CryptnetFlushCache)을 남길 수 있습니다.
  "updateCheckEnabled": false,

  // 로그 수준: "debug", "info", "warn", "error" (로그: exe 옆 Tessella_log.txt — 창 제목은 적지 않음)
  "logLevel": "info"
}

""";

    private const string English = """
{
  // Tessella settings file. Changes apply as soon as you save. Lines starting with // are comments.
  // If the file has a mistake, Tessella tells you and keeps the previous settings. Tray menu "Restore default settings" starts over.
  // System options (Windows Snap, start at sign-in, administrator) are not here — use the tray menu.

  // Display language: "auto" (follow Windows), "ko", "en"
  "language": "auto",

  // Snap distance in px at 100% scale (grows with the monitor scale). 0 turns snapping off. 0-100
  "snapDistance": 10,

  // Outline that shows where the window will snap. Colors are "#RRGGBB" or "#AARRGGBB"; thickness in px at 100% scale
  "preview": {
    "color": "#3B82F6",
    "thickness": 3,
    "opacity": 0.9
  },

  // Zones (right-click while dragging a window). Opacity is 0-1
  "zoneStyle": {
    "color": "#3B82F6",
    "opacity": 0.18,
    "highlightOpacity": 0.45,
    "borderColor": "#FFFFFF",
    "borderOpacity": 0.85,
    "borderThickness": 2
  },

  // Excluded apps: no snapping, zones or remembered zones, and other windows don't snap to them.
  // Part of a name (e.g. "chrome") matches partially; with ".exe" (e.g. "chrome.exe") it must match exactly. Store apps can use their app ID.
  "excludedApps": [],

  // Zone layouts. Each right-click while dragging switches 1 -> 2 -> ... -> off.
  // - "columns", "rows": proportions. [2, 1] means 2:1. Both together make a grid.
  // - "zones": list of [left, top, right, bottom] as fractions (0-1) of the work area. Zones in one layout must not overlap.
  // Names must be unique (remembered zones find layouts by name).
  "layouts": [
    { "name": "2 columns", "columns": [1, 1] },
    { "name": "3 columns", "columns": [1, 1, 1] },
    { "name": "2x2", "columns": [1, 1], "rows": [1, 1] },
    { "name": "main + 2", "zones": [[0, 0, 0.6, 1], [0.6, 0, 1, 0.5], [0.6, 0.5, 1, 1]] },
    { "name": "2 rows", "rows": [1, 1] },
    { "name": "3 rows", "rows": [1, 1, 1] },

    // For ultrawide monitors (3440x1440)
    // Wide center: left 1/4 | center 1/2 | right 1/4
    { "name": "center big", "columns": [1, 2, 1] },
    // Wide center + two stacked zones on each side (5 zones)
    { "name": "center + 4", "zones": [[0, 0, 0.25, 0.5], [0, 0.5, 0.25, 1], [0.25, 0, 0.75, 1], [0.75, 0, 1, 0.5], [0.75, 0.5, 1, 1]] },

    // For laptop screens (2560x1600 at 150%) — thirds are too narrow, so split 2:1
    // Left 2/3 | right 1/3
    { "name": "wide left", "columns": [2, 1] },
    // Left 1/3 | right 2/3
    { "name": "wide right", "columns": [1, 2] }
  ],

  // Layouts per monitor. "monitor" is a monitor ID (listed at the top of the log file), "primary", "landscape",
  // "portrait" or "default". Tessella looks for: ID -> primary -> landscape/portrait -> default.
  // An ID of 8 or more characters may be just part of the full ID (e.g. the model part "DISPLAY#IPS3400" — matches on any port).
  // The first two lines are examples for specific monitors. Without those monitors they are skipped and "landscape"/"portrait" apply.
  "monitors": [
    // Ultrawide monitor (IPS3400)
    { "monitor": "DISPLAY#IPS3400", "layouts": ["center big", "3 columns", "center + 4", "2 columns", "main + 2"] },
    // Laptop screen (AUO75AC)
    { "monitor": "DISPLAY#AUO75AC", "layouts": ["2 columns", "wide left", "wide right", "2x2"] },
    { "monitor": "landscape", "layouts": ["2 columns", "3 columns", "2x2", "main + 2"] },
    { "monitor": "portrait", "layouts": ["2 rows", "3 rows"] }
  ],

  // Check GitHub once at startup for a new version. false means Tessella never goes online.
  // When on, Windows may keep an HTTPS certificate cache (AppData\LocalLow\Microsoft\CryptnetFlushCache).
  "updateCheckEnabled": false,

  // Log level: "debug", "info", "warn", "error" (log: Tessella_log.txt next to the exe — window titles are never written)
  "logLevel": "info"
}

""";
}
