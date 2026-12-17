---
name: powertoys-settings-baseline
description: "노트북에 PowerToys(FancyZones + 파일 탐색기 추가 기능, 로그인 때 관리자 권한 자동 시작)를 쓰고, 설정 기준본을 D:\\_download\\powertoys_settings 에 두어 VHDX 병합 때 G_P 에 넣기로 함 (G 병합은 목록 반영 안 하는 기존 방식 유지). 2026-12-17 시험 설치 중"
metadata:
  node_type: memory
  type: project
  originSessionId: 22ead1c3-4331-4f4f-908b-21cf5dc3654c
  modified: 2026-12-17T08:12:46.455Z
---

2026-12-17 사용자 결정: PowerToys 설정 기준본을 `D:\_download\powertoys_settings`(PowerToys 설정 폴더와 같은 모양)에 두고, VHDxMgr `VHDx_files.txt` 의 `COPY | merge | D:\_download\powertoys_settings | C:\Users\joujin\AppData\Local\Microsoft\PowerToys` 한 줄로 병합 때 G_P 에 넣는다. G 병합(VHDx_MergeG)은 고치지 않는다 — 「병합 → G 병합」 순서로 G 에 들어감. 실제 순서는 교체 → winget 설치 → 설정 → 병합.

시험 설치(12-17, 현재 C: — 다음 교체 때 사라짐): v0.102.3290 per-user, 설치 위치 `C:\Users\joujin\AppData\Local\PowerToys`. 설정 = `...\Microsoft\PowerToys\settings.json`(enabled = FancyZones 만, startup·run_elevated true, 경고 표시는 사용자가 끔) + `FancyZones\settings.json`·`custom-layouts.json`(울트라와이드 Center big 1:2:1)·`applied-layouts.json`(IPS3400 = Center big, AUO75AC = columns 2). 기준본에 뺄 것: Logs, CLI, UpdateState·last_version_run·oobe 등.

12-17 진행: 기준본 4개 파일 복사(위 settings.json + FancyZones 3개), `VHDx_files.txt` 에 설명 주석과 COPY 한 줄 추가(백업 `D:\@SCR\VHDxMgr\_dev\backup\VHDx_files.txt.before_powertoys`, UTF-8 BOM·CRLF 유지), `VHDx_Mgr.ps1 -DryRun /auto merge` 에서 「G_P로 복사」 목록에 5 KB 로 나옴·오류 없음. 실제 병합은 아직 안 함.

12-17 사용자: 「아쿠아스냅은 안 쓰고, 윈도우 스냅 기능과 팬시존스 함께」 쓰는 조합을 찾는 중. 그때 AquaSnap 은 아직 HKCU Run 에 있고 실행 중이었다(DockMoving·SnapSizing 실제 값 0, 레지스트리 1). 나머지 취향 질문(Win+화살표, 레이아웃 수, 새 창 위치)은 「선호 없음」 → 권장안으로 제안.

**Why:** C: 는 교체·정기 복원으로 사라진다([[c-drive-resets]], [[vhd-native-boot-sandbox]]). VHDxMgr 쪽 파일(VHDx_files.txt 등)은 사용자 프로젝트라 고치기 전에 허락받는다 — 12-17 에 「파일 수정은 아직 하지마」 뒤 허락받고 고쳤다.

**How to apply:**
- 로그인 자동 시작은 설정 폴더 밖의 작업 스케줄러 작업 `\PowerToys\Autorun for joujin`(RunLevel Highest)이다. 관리자로 뜬 PowerToys 가 startup·run_elevated 를 읽고 만든다. 실제 진행 때는 병합 **전에** 설정을 C: 에 넣고 PowerToys 를 한 번 다시 켜서 작업이 생긴 뒤 병합해야 G_P 에 함께 들어간다.
- **「enabled = FancyZones 만」은 틀렸다(12-17 15:37 확인)**: `enabled` 의 `File Explorer`(= 파일 탐색기 추가 기능 모듈, `File Explorer Preview` 는 옛 키)가 true 라 runner 로그에 「Enabling powertoy File Explorer」가 찍히고, HKCU\Software\Classes 에 PowerToys 미리 보기 처리기(Monaco 가 .txt·.json·.ps1·.bat 등 약 200개, Markdown·SVG·Gcode·Bgcode·Qoi)와 썸네일(svg·stl·gcode·bgcode·qoi)이 등록돼 있다. D: 기준본도 같은 값. 병합하면 이 등록도 G_P 에 들어간다. **12-17 사용자 결정: 「이건 켜놔도 돼」 → 파일 탐색기 추가 기능은 켠 채로 둔다**(C:·D: 모두 그대로). 다시 「FancyZones 만」이라 적지 말 것.
- FancyZones 는 Shift 나 끄는 중 오른쪽 버튼으로 켜진다([[fancyzones-windows-snap-combo]], 12-17 16:1x 기준). 오른쪽 버튼은 Tessella 의 끄는 중 오른쪽 버튼과 겹친다. E2E 전에는 AquaSnap 처럼 PowerToys 를 끄고, Windows 「창 끌기」가 켜져 있는지 확인한다([[aquasnap-kill-dockmoving]]). 관리자로 떠 있어 일반 권한 WM_CLOSE 는 UIPI 에 막힌다 → 트레이 「끝내기」.
- 설정 도구 함정은 [[powertoys-dsc-partial-reset]].
- 12-17 사용자 계획 「교체 → 재부팅 후 D:\runme.bat → 병합 → 재부팅되면 병합 한 번 더」 점검: runme 는 AquaSnap 제거 5줄 + `winget install Microsoft.PowerToys -s winget` + claude update + winget update --all 뿐. 빠진 것 = ① 설치 직후 PowerToys 끄고 기준본을 C: 에 robocopy → PowerToys 다시 켜서 자동 시작 작업을 병합 전에 만들기 ② Windows 스냅 하위 5개 reg add ③ 교체 전에 C: 레이아웃을 D: 로(layout-hotkeys.json 은 기준본에 아직 없음). 병합은 PE 에서 C: 를 G_P 에 합친 뒤 목록을 적용(`PEx_mgr.cmd:384`→`:405`, 원본은 VHDx_Mgr 실행 순간 stage 로 모음). `taskkill /im` 의 `*` 는 /fi 와 함께일 때만 받음 → `taskkill /f /fi "imagename eq PowerToys*"`. 사용자 「수정안 넣어줘」 → 12-17 runme.bat 의 설치 줄을 11줄(--scope user 설치, 끄기, 기준본 robocopy, 다시 켜기, reg add 5개)로 바꿈(45 → 55줄, ASCII·CRLF 유지, rem 줄 그대로, 원본 scratchpad `runme.bat.before_powertoys_block`). ③ 레이아웃 복사는 사용자가 레이아웃을 만든 뒤 남은 일 — 사용자: 「레이아웃은 다른 세션에서 만들거야」(12-17, 이 세션은 보관). 그 세션에서 간격 0·단축키 번호 확인 뒤 custom-layouts·applied-layouts·layout-hotkeys 를 기준본에 복사, 교체 전에.
- 사용자용 작업노트 = `D:\@SCR\FancyZones\FancyZones_작업노트.txt`(설정 표·설치 순서·주의·Sandbox 결과·남은 일, UTF-8 BOM·CRLF. 12-17 세션 뒤 사용자가 `_README.txt` 에서 이름을 바꿈). 처음엔 기준본 폴더에 썼다가 사용자 지시로 옮김 — 기준본 폴더에는 설정 파일만 둘 것(병합·runme 가 통째로 PowerToys 설정 폴더로 복사하므로).
