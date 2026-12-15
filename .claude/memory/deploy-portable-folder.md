---
name: deploy-portable-folder
description: 사용자가 Tessella 를 실제로 쓰는 폴더는 D:\_portable\Tessella — 최종 Release 빌드 exe 를 여기에 복사한다
metadata:
  node_type: memory
  type: project
  originSessionId: fc6dbde9-8633-495f-a034-bccfea2d298b
  modified: 2026-12-15T09:29:44.947Z
---

사용자는 `D:\_portable\Tessella` 폴더에서 Tessella 를 실제로 쓴다(2026-12-15 요청: 「최종 릴리즈 빌드 실행 파일 복사해줘. 이 폴더에서 내가 실제로 이 앱 사용할거야」). KoEnVue 도 같은 방식(`D:\_portable\KoEnVue`).

**Why:** 개발 폴더의 bin 이 아니라 이 폴더의 exe 가 사용자가 쓰는 것이다. 그 옆에 사용자의 `Tessella_config.json`·`Tessella_state.json`(시스템 옵션·구역 기억)이 쌓인다.

**How to apply:**
- 새 Release(publish) exe 를 이 폴더에 복사할 때 `Tessella_*.*` 파일은 건드리지 않는다(사용자 설정·상태)
- 거기서 Tessella 가 떠 있으면 exe 가 잠겨 복사가 실패한다 — 트레이 「종료」(또는 WM_CLOSE) 후 복사하고 다시 띄울지는 사용자에게 맞춘다
- 테스트는 이 폴더가 아니라 임시 폴더 + `--instance-tag` 로 돌린다(단일 실행 잠금이 겹치지 않게) [[feedback_workflow_rules]]
