# Tessella

창을 다른 창이나 화면 가장자리에 자석처럼 붙이고, 미리 정해 둔 구역에 맞추는 Windows 11용 창 관리 앱입니다(AquaSnap의 AquaMagnet, PowerToys의 FancyZones와 비슷한 기능). 설치 없이 exe 하나로 동작하고, 시스템에 흔적을 남기지 않는 **완전 포터블**을 목표로 합니다.

## 쓰는 법

1. `Tessella.exe` 를 쓰기 가능한 아무 폴더(예: `D:\_portable\Tessella`)에 두고 실행합니다. 설치는 없습니다
2. 작업 표시줄 오른쪽 아이콘 영역에 직소 퍼즐 아이콘이 생깁니다. 처음 실행하면 exe 옆에 `Tessella_config.json`(설정)이 생깁니다
3. 끝입니다. 창을 끌어 보세요

### 자석 흡착

- 창을 끌어 다른 창이나 화면 가장자리(작업 표시줄 경계·모니터 경계 포함) 근처에 놓으면 딱 붙습니다. 끄는 동안 붙을 자리가 파란 테두리로 보입니다
- 다른 창 옆에 붙이면 윗변·아랫변도 가까우면 한 줄로 맞춥니다
- 창 테두리를 끌어 크기를 바꿀 때도 끈 변이 붙습니다
- 키보드로 옮긴 창(Alt+Space → 이동)에는 관여하지 않습니다. 화면 끝으로 끌어 반쪽·최대화하는 Windows 스냅은 그대로 Windows가 합니다

### 구역

- 창을 끄는 중에 **오른쪽 버튼**을 누를 때마다 구역 레이아웃이 1 → 2 → … → 끔 순서로 바뀝니다. 커서가 있는 구역에서 놓으면 창이 그 구역을 꽉 채웁니다
- 레이아웃이 바뀔 때 화면 위쪽에 점으로 몇 번째인지 잠깐 보입니다
- 기본 레이아웃: 가로 모니터는 2칸·3칸·2×2·큰 칸+작은 칸 둘, 세로 모니터는 위아래 2칸·3칸. 설정 파일에서 바꿉니다
  - 울트라와이드용(가운데 넓게 1/4·1/2·1/4, 가운데 + 양옆 위아래 4칸)과 노트북 화면용(2/3·1/3, 1/3·2/3) 레이아웃도 들어 있습니다. 기본 설정에는 특정 모니터 두 대(IPS3400·AUO75AC)에 이 레이아웃을 쓰는 예시 줄이 있고, 그 모니터가 아니면 건너뜁니다. 내 모니터에 쓰려면 로그 첫머리의 식별자로 그 줄을 고치세요
- 앱의 창을 구역에 넣으면 그 앱의 새 창이 다음부터 그 구역에 열립니다. 그 앱의 창을 끌어 구역 밖에 놓으면 잊습니다

### 트레이 메뉴

| 항목 | 하는 일 |
|---|---|
| Tessella v… — GitHub | 저장소 페이지. 새 버전이 있으면 이 줄이 「→ v… — 다운로드」로 바뀝니다 |
| 일시 정지 | 잠시 모든 동작을 멈춥니다(아이콘이 회색). 다시 실행하면 늘 켜진 상태로 시작합니다 |
| 설정 파일 열기 | `Tessella_config.json` 을 메모장으로 엽니다. 저장하면 바로 반영됩니다 |
| Windows 기본 스냅 끄기 | 이 PC에서 Windows 「창 맞춤」을 끕니다(Win+방향키 스냅도 함께 꺼짐). Tessella를 끄면 원래대로 돌아옵니다. 레지스트리에 저장하지 않습니다 |
| 시작 시 자동 실행 | 이 PC에서 로그인할 때 Tessella를 시작합니다(작업 스케줄러 작업 — Tessella가 exe 폴더 밖에 만드는 유일한 것) |
| 관리자 권한으로 실행 | 관리자 권한 창(관리자 터미널 등)도 붙이려면 켭니다. 켜고 끄면 Tessella가 종료되니 다시 실행하세요 |
| 기본값 복원 | 설정 파일을 처음 상태로(지금 파일은 `Tessella_config.bak.json` 으로 보관) |
| 흔적 제거 | 이 PC에서 Tessella가 바꾼 것(자동 실행 작업, Windows 스냅 설정)을 모두 되돌립니다 |

- 시스템 옵션 세 가지(스냅 끄기·자동 실행·관리자 권한)는 **켠 PC·사용자에서만** 적용됩니다. 폴더를 USB로 다른 PC에 가져가 실행하면 거기서는 꺼진 상태로 시작합니다
- 알릴 것이 있으면(예: 관리자 권한 창이라 옮길 수 없음) 아이콘 오른쪽 아래에 호박색 점이 찍히고 툴팁에 내용이 보입니다. 풍선 알림은 쓰지 않습니다

### 설정 파일 (`Tessella_config.json`)

메모장으로 고치고 저장하면 바로 반영됩니다. 문법이 틀리면 알려 주고 이전 설정으로 계속합니다. 파일 안에 설명 주석이 있습니다.

| 키 | 기본값 | 뜻 |
|---|---|---|
| `language` | `"auto"` | 화면 언어 — `auto`·`ko`·`en` |
| `snapDistance` | `10` | 흡착 거리(px, 배율 100% 기준 — 모니터 배율에 맞춰 늘어남). 0이면 붙지 않음 |
| `preview` | 파랑, 3px | 붙을 자리 테두리의 `color`·`thickness`·`opacity` |
| `zoneStyle` | 파랑 반투명 | 구역 표시의 색·불투명도·테두리 |
| `excludedApps` | `[]` | 무시할 앱. `"chrome"` 은 이름 일부, `"chrome.exe"` 는 정확히. 스토어 앱은 앱 ID |
| `layouts` | 10개 | 레이아웃. `"columns": [2, 1]`(2:1 두 칸), `"rows"`, 둘 다 쓰면 격자, 또는 `"zones": [[왼쪽, 위, 오른쪽, 아래], …]`(0~1 비율) |
| `monitors` | 특정 모니터 2대(예시)·가로·세로 | 모니터별 레이아웃 목록. `"monitor"` 는 모니터 식별자(로그 파일 첫머리 — 8글자 이상이면 일부만, 예: `"DISPLAY#IPS3400"`) 또는 `primary`·`landscape`·`portrait`·`default` |
| `updateCheckEnabled` | `false` | `true` 면 시작할 때 GitHub에서 새 버전을 한 번 확인합니다. 켜면 Windows가 HTTPS 인증서 확인 기록(`AppData\LocalLow\Microsoft\CryptnetFlushCache`)을 남길 수 있어 기본은 꺼 두었습니다 |
| `logLevel` | `"info"` | 로그(`Tessella_log.txt`) 자세한 정도. 창 제목은 적지 않습니다 |

### 다른 창 관리 도구와 함께 쓰기

창을 끌어 놓는 동작 하나는 한 앱만 맡는 것이 좋습니다. **AquaSnap** 은 끄거나 자석·도킹·Glue를 끄고, **PowerToys FancyZones** 는 함께 쓰지 않습니다. Windows 스냅은 켜 두되 「창을 끌 때 화면 가장자리까지 끌지 않고 스냅」은 끄길 권합니다. 자세한 것은 [기능 명세](docs/features.md) 4절.

### 포터블

- Tessella가 만드는 파일은 모두 exe 옆의 `Tessella_*.*` 입니다(설정·상태·로그). 하위 폴더도, `%APPDATA%`·레지스트리 쓰기도 없습니다
- 폴더에 쓸 수 없으면(예: Program Files) 알리고 읽기 전용으로 동작합니다(설정 저장·구역 기억 저장·시스템 옵션 없음)
- 지우려면 트레이 메뉴의 「흔적 제거」를 먼저 실행하고 Tessella를 종료한 뒤 폴더를 지우면 됩니다. Windows가 모든 프로그램에 남기는 기록(트레이 아이콘 목록·실행 기록 등)은 예외입니다([포터블 설계](docs/portable-design.md) 2절)

### 알려진 한계

[기능 명세](docs/features.md) 5절에 있습니다. 예: 놓은 뒤 창이 한 번 옮겨지는 것이 보임, 관리자 권한 창은 「관리자 권한으로 실행」을 켜야 옮김, 터치·펜으로는 구역을 부를 수 없음.

## 개발

- 빌드: `dotnet build Tessella.slnx`, 배포용: `dotnet publish src/Tessella/Tessella.csproj -c Release -r win-x64`(NativeAOT 단일 exe)
- 테스트: `dotnet test tests/Tessella.Tests/Tessella.Tests.csproj`(단위), [실제 화면 끌기 테스트](tests/Tessella.E2E/README.md), [흔적 검사](tools/TraceCheck/README.md)
- 문서: [기능 명세](docs/features.md) · [포터블 설계와 구현 원칙](docs/portable-design.md) · [개발 단계](docs/roadmap.md) · [P1~P4 설계와 결정 기록](docs/plans/2026-12-15-p1-p4-implementation.md)

## 라이선스

Copyright (C) 2026 joujin-git

이 프로그램은 자유 소프트웨어입니다. GNU General Public License 버전 3 또는 (선택에 따라) 그 이후 버전의 조건에 따라 재배포하거나 수정할 수 있습니다(`GPL-3.0-or-later`). 전문은 [LICENSE](LICENSE)를 보세요.
