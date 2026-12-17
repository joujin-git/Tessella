---
name: fancyzones-windows-snap-combo
description: 사용자가 고른 「Windows 스냅 + FancyZones」 조합(AquaSnap 은 안 씀) — 2026-12-17 인터뷰 답과 아직 안 정한 항목
metadata:
  node_type: memory
  type: project
  originSessionId: d47d0a04-a93a-4de4-ad59-487cbef940e9
  modified: 2026-12-17T07:51:19.115Z
---

2026-12-17 인터뷰 답(사용자 노트북, Tessella 와 무관한 일상 사용 설정):
- 마우스: 끌 때마다 FancyZones 구역 표시(`shiftDrag` 끔) + 끄는 중 오른쪽 버튼으로 구역 켜고 끄기(`mouseSwitch` 켬). 여러 구역 걸치기는 Ctrl 만(가운데 버튼 끔)
- 키보드: Win+←/→ 만 FancyZones(구역 번호 기준, `overrideSnapHotkeys` 켬·`moveWindowsBasedOnPosition` 끔), 끝 구역에서 다음 모니터로(`moveWindowAcrossMonitors` 켬). Win+↑/↓·Win+Z·Win+Shift+화살표는 Windows
- 레이아웃: 모니터마다 여러 개. 처음엔 휠+단축키였으나 12-17 사용자 「마우스 왼쪽 클릭 상태에서 가운데 클릭 또는 휠 조작은 너무 불편해」 → 잠깐 휠을 껐다가, 곧이어 「마우스 왼쪽 클릭 상태에서 휠 조작 활성화해. 왼쪽 클릭 상태에서 오른쪽 클릭도 활성화」 → **최종: 휠(`mouseWheelLayoutSwitch`) 켬, 오른쪽 버튼 토글(`mouseSwitch`) 켬, 가운데 버튼 끔**. 레이아웃은 휠 + Win+Ctrl+Alt+숫자. 사용자는 질문 창 대신 채팅 메시지로 답하는 일이 잦다 — 창이 닫혀 「답 없음」이면 같은 질문을 다시 띄우지 말고 메시지를 답으로 본다. 시험 사실: 휠·단축키는 번호가 붙은 레이아웃만 번호 순서로 돈다(모니터별 구분 없음), 번호 없는 레이아웃은 편집기에서만 적용. 울트라와이드 = Center big 1:2:1, 3칸 균등, Center + 4, 2칸. 노트북 = 2칸, 왼쪽 넓게 2:1, 오른쪽 넓게 1:2, 2×2
- 새 창: 마지막 구역으로(`appLastZone_moveWindows` 켬), 기록 없으면 지금 모니터(`openWindowOnActiveMonitor` 켬)
- AquaSnap: 「지금 종료만, 나중에 정하기」 → 12-17 13:4x 관리자 taskkill 로 종료, DockMoving·SnapSizing 실제 값을 1 로 되돌림(레지스트리는 원래 1). HKCU Run 에는 그대로 있어 다음 로그인 때 다시 켜진다([[aquasnap-kill-dockmoving]])

- 구역 간격 0(12-17 사용자 지시): 사용자 레이아웃·적용 레이아웃·새 모니터 기본 레이아웃·템플릿 모두 `show-spacing` false, `spacing` 0 — 시험 설치와 D: 기준본에 반영(기준본에 default-layouts·layout-templates 추가)

12-17 Sandbox 시험 결과(모니터 1대, 위 설정, 간격 16 일 때): 단축키 1~7 모두 적용 / 화면 안쪽에 놓기 = FancyZones / **왼쪽 끝까지 끌기 = 구역 위에 Windows 스냅 미리보기가 겹치고 놓으면 Windows 반쪽 스냅이 이김**(끝에서 30px 안쪽은 FancyZones) / **위쪽 끝 = Windows 스냅 바, 놓으면 최대화** / 오른쪽 버튼 1번 = 구역 꺼짐, 2번 = 다시 켜짐 / Shift = 구역 꺼짐(이 방식에선 반대) / **휠 = 7개 전부를 단축키 번호 순서로 돎(모니터별로 안 나뉨)**, 이름 표시 / Win+→ = 구역 1→2→3→1(모니터 1대라 되돌아옴 — 두 모니터에서 다음 모니터로 가는지는 실제 PC 확인 필요) / Win+↑ 최대화·Win+↓ 원래 구역 / 새 창 = 마지막 구역 / 원래 크기 끔 = 구역 크기 유지, 켬 = 원래 크기 / 반투명 확인. 스크린샷은 scratchpad `sbx\show\`.

12-17 남은 항목 답(채팅): 「1. b, 2. 레이아웃 다시 만들 예정, 3. 모든 모니터, 원래 크기, 반투명」 → ① Windows 「창 끌기」(WindowArrangementActive) **끔** — 화면 끝에서도 FancyZones 만, Windows 스냅 바·최대화 단추 메뉴·Win+Z·스냅 도우미는 포기 ② 레이아웃·단축키 번호·순서는 사용자가 편집기로 직접 다시 만든다(내가 만들지 않음. 휠은 번호 붙은 레이아웃만 돎, 간격 0 은 레이아웃마다 확인) ③ `show_on_all_monitors`·`restoreSize`·`makeDraggedWindowTransparent` 켬, `zoneSetChange_moveWindows` 끔.

12-17 Sandbox 「창 끌기 끔」 시험(SPI_SETWINARRANGING 0, 위 최종 조합): Win+↑ 최대화·Win+↓ 복원 후 최소화·Win+←/→ FancyZones 그대로, Win+Z 메뉴 안 뜸, Windows 스냅 미리보기 없음. 간격 16 일 땐 맨 끝 픽셀이 구역 밖이라 놓은 자리에 남았고, **간격 0 이면 왼쪽 끝·오른쪽 끝·위쪽 끝·왼쪽 위 모서리 모두 해당 FancyZones 구역에 들어감**(최대화 없음). 주의: 이 PC 에서 창 끌기를 끄면 Tessella E2E 의 Windows 스냅 대조군이 실패한다 — E2E 전에 다시 켤 것.
사용자는 한국어로만 답하길 원한다(12-17 영어 섞인 답에 「한글로!!!」).

**12-17 15:37 이 PC 에 적용(사용자 「적용해 줘」)**: FancyZones\settings.json 을 위 최종 조합으로(Sandbox 시험 파일과 43개 값 동일, 원본 scratchpad `apply_backup\`) → 관리자 PowerToys 를 관리자 도우미의 WM_CLOSE 로 끄고 explorer 로 다시 켬(세 프로세스 TokenElevation=1, 파일 덮어쓰기 없음) → `SPI_SETWINARRANGING` 0 + flags 3 으로 「창 끌기」 끔(이전 WindowArrangementActive=1, DockMoving·SnapSizing 은 1 그대로) → D: 기준본 FancyZones\settings.json·applied-layouts.json 을 C: 와 같게(6개 파일 해시 일치). 실제 끌기·Win+→ 다음 모니터는 사용자 화면이라 직접 안 해 봄. (창 끌기 설정은 레지스트리라 D: 기준본에 안 들어간다.)

**12-17 16:1x 사용자가 바꿈 — 지금 기준(위 15:37 조합을 덮음)**: 「끌기할 때 기본은 윈도우 기본으로 하자」 → 인터뷰 답 「Shift + 오른쪽 버튼」·「Win+←/→ 는 FancyZones 그대로」 → `shiftDrag` 켬(오른쪽 버튼 `mouseSwitch` 켬 유지), Windows 「창 끌기」 다시 켬(WindowArrangementActive=1). 이어서 「새창 열 때도 윈도우 기본으로 해줘」 → `appLastZone_moveWindows`·`openWindowOnActiveMonitor` 끔. 나머지(휠·모든 모니터·원래 크기·반투명·간격 0·Win+←/→ 다음 모니터)는 그대로. 이 PC·D: 기준본·Sandbox cfg 모두 같은 파일. 이제 창 끌기는 켜진 상태라 실제 진행 때 따로 끌 필요 없다.
- **12-17 16:4x 사용자 재인터뷰(질문마다 지금 값 표시 요청)** — 바뀐 것: FancyZones `show_on_all_monitors` 끔(커서 있는 모니터만), `moveWindowAcrossMonitors` 끔(끝 구역 → 같은 모니터 첫 구역). Windows 「창 끌기」 하위: 끌 때 기능 4개 모두 끔(`EnableSnapBar`·`DITest`·`SnapAssist`·`JointResize`), `EnableTaskGroups` 끔, `EnableSnapAssistFlyout`(최대화 단추 스냅 레이아웃)만 켬. 그대로: 끌기 기본 Windows + Shift/오른쪽 버튼, 휠 켬, 가운데 버튼 끔, 원래 크기, 반투명, 이름 표시, Win+←/→ FancyZones 번호 순서, 레이아웃 단축키, 새 창 Windows 기본, 레이아웃 바꿔도 창 그대로, Win+PgUp/PgDn 켬, 모니터 간 회전(Alt+X) 끔, 해상도 변경 시 다시 맞춤 켬, 제외 앱 없음. FancyZones 두 가지는 16:45 적용·D: 반영. Windows 하위 옵션 5개는 16:5x 에 HKCU\...\Explorer\Advanced 에 DWORD 0 으로 씀(이전엔 값 없음 = 기본 켬, 되돌리려면 값 삭제). **Sandbox 확인: 레지스트리만·WM_SETTINGCHANGE 방송·SPI 재설정으로는 스냅 바·옆자리 제안·40px 미리보기가 그대로이고, 탐색기(explorer.exe) 재시작 뒤에야 꺼짐. 최대화 단추 스냅 레이아웃은 내내 유지.** 사용자 「지금 재시작」 → 16:51 탐색기 재시작(자동 재실행, 작업 표시줄·PowerToys 정상, 값 유지)으로 이 PC 반영 완료. 실제 화면 동작은 사용자 확인 몫. JointResize·EnableTaskGroups 는 실제 동작 미확인. 그림 scratchpad `sbx\show\winsnap_grid.png`.
- 켤 때 `SPI_SETWINARRANGING` 은 **uiParam=1** 로 넘겨야 한다. pvParam=1 은 TRUE 를 돌려주지만 값이 0 그대로다(끌 때는 둘 다 0 이라 차이가 안 보였음).
- 12-17 Sandbox(위 기준 설정): 그냥 끌기 = 구역 없음·왼쪽 끝 Windows 반쪽 / Shift·오른쪽 버튼 = FancyZones / **Shift 누른 채 왼쪽 끝 = 두 미리보기가 겹쳐 보이지만 놓으면 FancyZones 구역(3/3회, Shift 없으면 Windows 반쪽)** / Win+→ 구역 1→2→3 / 새 창 = 앱 기본 위치(마지막 구역 기록이 있어도 안 옮김).
- 겹치는 영역(캔버스 레이아웃만): `overlappingZonesAlgorithm` 0=가장 작은 1=가장 큰 2=겹친 곳 나눔 3=가운데 가까운. 시험(큰 1번 안에 작은 2번, 1번과 3번이 세로 띠로 겹침): 0 → 2번 안은 늘 2번, 띠는 작은 쪽 3번 / 1 → 늘 큰 1번(작은 2번은 마우스로 못 고름) / 2 → 겹친 부분을 긴 쪽 방향으로 등분(2번 안은 왼쪽 절반 1번·오른쪽 절반 2번, 세로 띠는 위 절반 1번·아래 절반 3번) / 3 → 영역 가운데가 커서에 가까운 쪽. 그림 scratchpad `sbx\show\overlap_*.png`. 12-17 사용자 「그대로 둬」 → 0(가장 작은 영역) 유지, 이 PC·D: 기준본 모두 0.
- FancyZones 는 자기 settings.json 이 바뀌면 곧바로 다시 읽는다(로그 `FancyZonesSettings::LoadSettings`, 쓰고 0.01초 뒤) — FancyZones 옵션만 바꿀 땐 PowerToys 재시작 불필요. 사용자가 편집기(PowerToys.FancyZonesEditor)를 쓰는 중에는 PowerToys 를 끄지 말 것.

(아래는 이 답 이전 목록) 아직 안 정함: 끌기 보조 기능(모든 모니터 구역 표시·구역에서 빼면 원래 크기·끄는 창 반투명·레이아웃 바꾸면 창 따라가기 — 사용자가 건너뜀), 단축키 숫자 배정(= 휠 순서), 휠이 7개를 다 도는 것을 받아들일지, 화면 끝에서 Windows 스냅이 이기는 것을 그대로 둘지(Windows 쪽 스냅 설정), 레이아웃 이름, AquaSnap: 12-17 사용자가 `winget remove NurgoSoftware.AquaSnap` 로 지금 C: 에서 제거(병합 전이라 교체하면 돌아옴). 제거가 지운 것 = 설치 폴더 파일·시작 메뉴·HKCU Run 값. 남은 것 = HKCU\Software\Nurgo-Software(설정 219개), %APPDATA%\AquaSnap(알림 2개), C:\ProgramData\AquaSnap\AquaSnap.cle, 빈 C:\Program Files (x86)\AquaSnap → 사용자 선택 「백업 없이 지우는 명령을 D:\runme.bat 에」. D:\runme.bat 은 사용자의 명령 기록 파일(옛 명령은 `rem`, 맨 아래가 실행할 것, ASCII·CRLF) — 직전 실행분 4줄을 `rem` 으로 바꾸고 삭제 명령 4줄을 붙였다(원본 사본 scratchpad `runme.bat.before`). 사용자가 실행 → 12-17 확인: 4개 모두 없음, winget·Run 값 없음, 스냅 값(WINARRANGING·DOCKMOVING·SNAPSIZING) 모두 1. 지금 C: 기준이라 교체하면 AquaSnap 이 돌아온다 — 실제 진행 때 같은 4줄을 병합 전에 다시 돌린다.

**Why:** 사용자 지시 「네가 마음대로 정하지 말고 애매한 부분은 나한테 인터뷰해. 테스트가 필요하면 샌드박스 써」([[feedback-interview-actively]]).

**How to apply:** 안 정한 항목은 Sandbox 시험 결과(스크린샷)를 보여 주고 묻는다. 시험 도구는 scratchpad `sbx\`(Run-Sandbox.ps1 → Setup-PT.ps1·Test-FZ.ps1, 스크립트는 ASCII). 정해지면 [[powertoys-settings-baseline]] 의 D: 기준본에 반영.
