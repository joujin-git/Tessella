---
name: aquasnap-kill-dockmoving
description: AquaSnap 을 강제 종료하면 Windows 화면 끝 스냅(DockMoving)·크기 조절 스냅이 로그아웃까지 꺼진 채 남는다 — 테스트 전 확인·복구 방법
metadata:
  node_type: memory
  type: project
  originSessionId: fc6dbde9-8633-495f-a034-bccfea2d298b
  modified: 2026-12-17T05:17:41.219Z
---

이 PC 에는 AquaSnap(`C:\Program Files (x86)\AquaSnap`, 관리자 권한으로 실행됨 — 일반 권한으로는 경로를 못 읽고 못 끈다)이 돈다. AquaSnap 은 실행 중 `SPI_SETDOCKMOVING`·`SPI_SETSNAPSIZING` 을 저장하지 않는 방식으로 0 으로 둔다. 2026-12-15 에 `taskkill /F`(관리자 권한)로 끄자 레지스트리(`HKCU\Control Panel\Desktop` DockMoving·SnapSizing = 1)와 실제 값(0)이 달라졌고, Windows 화면 끝 스냅이 동작하지 않아 E2E 대조군이 실패했다.

2026-12-17: 사용자가 AquaSnap 을 안 쓰기로 하고 지금 C: 에서 제거했다(`winget remove NurgoSoftware.AquaSnap`, [[fancyzones-windows-snap-combo]]). G_P 에는 아직 설치돼 있어 VHDX 교체 뒤에는 다시 돌아오고 로그인 때 자동 실행된다 — E2E 전에 실행 여부부터 본다. 없으면 아래 「다시 켠다」 단계는 하지 않는다.

**Why:** 실제 화면 테스트(tests/Tessella.E2E)에서 「Windows 스냅 존중」·CFG-07 실험의 대조군이 이 값에 기댄다. 모르면 측정이 틀린 것을 Tessella 결함으로 오인한다 [[negative-result-verify-instrument]].

**How to apply:**
- E2E 전에 AquaSnap 을 끈다(사용자가 2026-12-15 「테스트할 때 필요하면 AquaSnap 종료해도 돼」 허락). 관리자 권한 taskkill: `Start-Process taskkill.exe -ArgumentList '/IM','AquaSnap.Daemon.exe','/IM','AquaSnap.Daemon.x64.exe','/IM','AquaSnap.DpiAwareAgent.exe','/F' -Verb RunAs`
- 끈 뒤 `SPI_GETDOCKMOVING`(0x90)·`SPI_GETSNAPSIZING`(0x8E)을 읽어 0 이면 레지스트리 값(1)으로 되돌린다: `SystemParametersInfo(0x91/0x8F, 1, NULL, SPIF_SENDCHANGE)`(레지스트리는 안 씀)
- 작업이 끝나면 AquaSnap 을 다시 켠다: `Start-Process 'C:\Program Files (x86)\AquaSnap\AquaSnap.Daemon.exe' -WorkingDirectory 'C:\Program Files (x86)\AquaSnap'`(2026-12-15 확인 — 스스로 관리자 권한으로 올라가 프로세스 3개가 원래처럼 뜬다. `-Verb RunAs` 는 「지원되지 않는 요청」으로 실패). 다시 켜면 AquaSnap 이 DockMoving·SnapSizing 을 다시 0 으로 둔다(정상)
