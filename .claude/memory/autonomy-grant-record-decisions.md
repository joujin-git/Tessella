---
name: autonomy-grant-record-decisions
description: "사용자가 「알아서 결정하고 계속 진행」을 지시하면 인터뷰 대신 합리적으로 정하고, 정한 것을 docs/plans 결정 기록으로 모아 아침에 한 번에 검토받는다"
metadata:
  node_type: memory
  type: feedback
  originSessionId: fc6dbde9-8633-495f-a034-bccfea2d298b
  modified: 2026-12-15T09:29:51.365Z
---

2026-12-15 사용자 지시: 「P1~P4 전체 진행, 판단이 필요한 부분은 가장 합리적인 방향으로 자율적으로 결정, 새로 생기는 작업도 모두, 중간중간 철저히 테스트, 내일 오전까지 연속」. 평소 규칙([[feedback-interview-actively]] — 결정이 필요하면 AskUserQuestion)보다 이 지시가 우선한다(그 작업 동안).

**Why:** 사용자가 자리를 비운 채 긴 작업을 맡긴다. 묻고 기다리면 밤새 멈춘다.

**How to apply:**
- 그런 지시가 있을 때만 인터뷰를 건너뛴다. 지시가 없으면 [[feedback-interview-actively]] 대로 묻는다
- 기능 범위는 넓히지 않는다(CLAUDE.md 「기능을 더 넣으려면 먼저 묻는다」는 자율 지시로도 풀리지 않는다고 본다)
- 묻지 않고 정한 것은 모두 `docs/plans/<날짜>-*.md` 에 「바꾸기 쉬움/구조」 표시와 함께 모은다(2026-12-15: `docs/plans/2026-12-15-p1-p4-implementation.md`). 확인하지 못한 것도 따로 적는다 [[record-only-what-was-verified]]
- 시스템 설정을 바꾼 테스트(AquaSnap 종료 등)는 끝나면 되돌리고 무엇을 바꿨는지 보고한다 [[aquasnap-kill-dockmoving]]
