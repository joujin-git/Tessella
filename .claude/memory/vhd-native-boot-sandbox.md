---
name: vhd-native-boot-sandbox
description: "이 PC 는 3단계 .vhdx 네이티브 부팅(D:\\@VHDx, 2026-12-13~14 .vhd 에서 전환)이고, 그 뒤 Windows Sandbox 가 정상 동작한다(12-14 사용자 확인, 12-15 wsb 로 재확인). .vhd 시절 12-11 에는 Sandbox 켜기 → 무한 재부팅. 부팅 경로에 닿는 변경은 여전히 이 환경부터 고려"
metadata:
  node_type: memory
  type: project
  originSessionId: 63c7767f-18cc-4699-92cc-5b1ec83dbd2e
  modified: 2026-12-15T06:08:53.245Z
---

**지금 (2026-12-15 확인)**: C: 는 `D:\@VHDx\G_P_C.vhdx` 에서 네이티브 부팅한다. 차등 디스크 3단계 `G.vhdx`(바탕) → `G_P.vhdx`(병합이 쌓이는 곳) → `G_P_C.vhdx`(지금의 C:). 관리 도구는 Tessella 밖 별도 프로젝트 `D:\@SCR\VHDxMgr`(간단설명서·작업노트). 「교체」 = C: 변경을 버리고 마지막 병합 상태로, 「병합」 = C: 변경을 G_P 에 저장. 옛 `D:\@VHD`·`D:\@SCR\VHDmgr` 는 없어졌다(옛 판 설명서는 `D:\@SCR\_old\VHDmgr`).

Windows Sandbox(`Containers-DisposableClientVM`)는 12-14 에 켜졌고(`WindowsSandbox.exe` 12-14 17:17), 사용자가 「vhd > vhdx 변환 완료, 샌드박스 설치 완료 … 정상적으로 시작」 을 확인했다(VHDxMgr 작업노트). 12-15 14:50 부팅 뒤 InstallState=1, G_P 에 병합돼 있어 「교체」 해도 남는다. Sandbox 앱 `MicrosoftWindows.WindowsSandbox` 0.8.114.0 과 명령줄 도구 `wsb` 가 있다. 사용자가 만든 `E:\Sandbox.wsb`·`E:\Sandbox` 는 사용자 개인용(Tessella 와 무관, 건드리지 않음). Tessella 흔적 검사에서 Sandbox 를 쓰는 방법은 `docs/portable-design.md` 12절.

**옛 사건 (2026-12-11, .vhd 시절)**: `Enable-WindowsOptionalFeature … Containers-DisposableClientVM` 뒤 재부팅 → 「기능을 사용자 지정 중」 100% 뒤 재시작 무한 반복. 사용자가 USB PE 로 C: 를 초기화해 복구했고 로그도 사라져 원인은 확정하지 못했다. 이후 .vhd → .vhdx 전환과 Windows 저장소 복구를 함께 한 뒤 켜기에 성공했으므로 둘 중 무엇이 원인이었는지는 가릴 수 없다(Microsoft 문서상 네이티브 부팅은 .vhdx 요구 — VHD 쪽 가능성이 더 큼).

**Why:** 처음에 「가상화 OK·WSL2 공존 OK」 만 보고 Sandbox 를 켜도 된다고 판단했는데, VHD 네이티브 부팅이라는 조건을 빠뜨렸다. 그 대가로 사용자가 무한 재부팅과 PE 복구를 겪었다.

**How to apply:**
- Windows 기능 켜기, 하이퍼바이저나 부팅 설정 변경, 드라이버 설치처럼 부팅 경로에 닿는 일을 권하기 전에 이 환경(3단계 .vhdx 네이티브 부팅)부터 고려하고 판단 근거를 먼저 밝힌다. 그런 일은 Tessella 가 아니라 VHDxMgr 쪽 작업이다.
- Sandbox 가 「켜져 있다」 는 기록을 믿지 말고 세션 시작 때 `Win32_OptionalFeature` InstallState 로 다시 본다([[c-drive-resets]]). 꺼져 있으면 흔적 검사는 12절의 대체 방법(실제 데스크톱 전후 비교 + ETW)으로 돌아간다.
- `D:\1.bat` 은 이제 `Shortcut_Fix.bat`(바로가기 복구)로 바뀌어 Tessella 와 관계없다. 전역 git·Claude 신뢰 항목·Tessella 환경은 G_P 에 들어 있다.
- [[c-drive-resets]], [[os-dependent-accept]]
