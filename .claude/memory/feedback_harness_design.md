---
name: feedback-harness-design
description: Tessella 의 Claude Code 하네스 설계 결정 — 사용자가 확정한 것과 2026-12-20 공식 지침 기준 축소. 구성 자체는 docs/harness.md.
metadata:
  node_type: memory
  type: feedback
  originSessionId: effab671-f034-4e47-83e0-ca125e22969c
  modified: 2026-12-20T05:00:34.902Z
---

2026-12-11 KoEnVue 하네스를 가져와 시작했고, 2026-12-20 사용자 지시(「공식 클로드 코드 최신 사용 지침 참고해서 하네스 정비해줘. 불필요한 부분은 과감하게 정리해」)로 크게 줄였다. 지금 구성은 `docs/harness.md`.

## 사용자가 확정한 결정 (다시 묻지 않는다)

- 모델 `opus`, **`effortLevel: xhigh`**(「항상 xhigh」 — 낮추자는 제안 금지), `fastMode: false`(품질 우선, 키를 명시해 둔다)
- 되돌릴 수 없는 git 명령(강제 푸시, 강제 되돌리기, filter-branch)은 deny. `--force-with-lease` 는 허용
- main 직커밋, PR 없음, Co-Authored-By 없음. Agent Team 안 씀
- 권한 모드(`defaultMode`)는 settings 에 넣지 않는다 — 사용자가 직접 고른다
- 이어받기 명령은 GitHub 를 쓰는 모든 프로젝트에서 **`/pickup`** 으로 통일하고, GitHub 와 비교해 로컬을 최신으로 맞추는 과정을 포함한다(2026-12-20). 동기화 스크립트 `sync.ps1` 은 KoEnVue·QuantPilot 과 복사해 쓰는 공용 파일이라 한쪽이 고쳐지면 어긋난다(12-20 당일에도 한 번 어긋남) — 손댈 때 체크섬을 대조한다

## 2026-12-20 에 없앤 것과 이유

- 워크플로우 5개·`/harness-status`·`/cleanup-worktrees`·`/sync-docs`: Tessella 에서 실행한 적이 없거나 다른 것과 겹침
- `/plan` 스킬·planner·explorer: 내장 `/plan`·Plan·Explore 와 겹침(스킬이 내장 `/plan` 을 가리고 있었다)
- historian·verifier: 대화를 모르는 서브에이전트보다 `/wrap-up` 에서 직접 쓰는 쪽이 정확하고, 빌드는 `/verify` 스킬이면 코드 커밋 전에 Claude 가 스스로 부른다
- InstructionsLoaded·PreCompact hook: 출력이 Claude 에 전달되지 않는 이벤트였다
- 매 턴 `docs/sessions/` 자동 기록: 늘 미커밋 상태를 만들어 GitHub 에서 받을 때 겹치고, 공개 저장소에 대화 발췌가 올라갔다. 이 PC 전용 `.claude/state/turns.log` 로 옮김

**Why:** 효과가 없는 장치가 오래 남아 있었다 — 스킬의 자동 실행 표기 오류(`!` 앞의 백틱)를 「도구 한계」로 보고 주의문만 붙여 두었던 것이 대표 사례([[tool-limit-verify-first]]).

**How to apply:** 하네스에 넣기 전에 Claude 가 이미 아는 것인지, 내장 기능에 있는지, 그 이벤트가 출력을 받는지 공식 문서(code.claude.com/docs)로 확인한다. 설정 정합·버그 수정은 바로 진행하고, 위 확정 결정과 충돌하거나 권한을 느슨하게 하는 변경은 먼저 묻는다.

관련: [[user-role]] · [[feedback-workflow-rules]] · [[os-dependent-accept]]
