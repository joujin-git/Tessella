---
name: uac-silent-elevation
description: "사용자 노트북은 UAC 확인 창이 꺼져 있다(EnableLUA=1, ConsentPromptBehaviorAdmin=0) — 관리자 승격이 창 없이 바로 된다"
metadata:
  node_type: memory
  type: project
  originSessionId: 22ead1c3-4331-4f4f-908b-21cf5dc3654c
  modified: 2026-12-17T03:44:38.024Z
---

2026-12-17 확인: `HKLM\...\Policies\System` EnableLUA=1, ConsentPromptBehaviorAdmin=0. 사용자 말로 「내 노트북은 uac 꺼져 있어」. 일반 권한 프로세스와 관리자 프로세스는 따로 있고(Claude 셸은 일반 권한), 승격 요청은 확인 창 없이 바로 통과한다.

**Why:** 「UAC 창에서 예를 눌러 주세요」 같은 안내가 필요 없고, 승격을 사용자가 막아 줄 기회도 없다. Tessella 「관리자 권한으로 실행」(CFG-11) 시험에서 UAC 거부 시나리오는 이 PC 에서 그대로 재현되지 않는다.

**How to apply:** 승격이 필요한 작업은 확인 창 없이 실행된다는 점을 알리고 진행한다. UAC 관련 시나리오를 시험할 때는 이 설정부터 다시 확인한다([[c-drive-resets]] — C: 상태는 바뀔 수 있음).
