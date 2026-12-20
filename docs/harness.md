# Claude Code 하네스 — Tessella

Claude Code 가 이 저장소에서 일하는 방식을 잡아 주는 설정 묶음이다. 2026-12-20 에 공식 문서(code.claude.com/docs) 기준으로 크게 줄였다. 그 전 구성은 git 이력(`ec8df95` 이전)에 있다.

## 쓰는 법

| 언제 | 무엇을 |
|---|---|
| 새 세션을 시작할 때 | `/pickup` — GitHub 와 비교해 로컬을 최신으로 맞추고, 지난 작업과 다음 할 일을 정리한다 |
| 코드를 바꾼 뒤 | `/verify` — debug 빌드 + Release AOT publish + 단위 테스트. Claude 가 코드 커밋 전에 스스로 부른다 |
| 세션을 마칠 때 | `/wrap-up` — 문서 점검, `docs/sessions/` 기록, 커밋, 푸시 |

나머지는 Claude Code 내장 기능을 쓴다: 설계 `/plan`, 버그 리뷰 `/code-review`(깊게는 `high`·`max`), 보안 `/security-review`, 정리 `/simplify`, 설정 점검 `/doctor`, 지침 점검 `/doctor prompt-audit`, 사용량 `/usage`. 여러 에이전트의 교차검증이 필요한 큰 작업은 "워크플로우로 해 줘"라고 말하면 Claude 가 그 작업에 맞는 스크립트를 그때 만든다.

## 구성

```
CLAUDE.md                     프로젝트 규칙 — 매 세션 읽힌다
.claude/
├── settings.json             모델·권한·hook 연결
├── rules/doc-sync.md         코드나 .claude/ 를 건드릴 때만 읽히는 규칙 — 바꾼 곳 → 같이 고칠 문서
├── skills/                   pickup · verify · wrap-up
├── agents/
│   ├── reviewer.md           포터블 규칙 점검표(읽기만)
│   └── docs-keeper.md        코드와 문서가 맞는지 점검
├── hooks/                    session-start · stop · session-end (공통 함수는 lib/_common.ps1)
├── memory/                   자동 메모리 — git 으로 추적
└── state/                    이 PC 에만 남는 상태 — git 추적 안 함
docs/sessions/                세션 정리 기록
```

## /pickup 의 동기화

`.claude/skills/pickup/scripts/sync.ps1` 이 스킬이 열리는 순간 실행된다. 자동으로 하는 일은 **fast-forward 하나**(로컬이 뒤처지기만 했을 때 GitHub 커밋을 그대로 받는 것)이고, 판단이 필요한 상태는 바꾸지 않고 알린다.

| 상황 | 결과 |
|---|---|
| 로컬이 뒤처짐 | 받아서 최신으로 맞춘다. 겹치지 않는 미커밋 변경은 그대로 둔다 |
| 뒤처졌는데 미커밋 변경과 같은 파일 | 받지 않고 겹치는 파일을 보여 준다 |
| 양쪽에 서로 다른 커밋 | 바꾸지 않고 예상 충돌을 알린 뒤 묻는다 |
| GitHub 에 연결 못 함 | 「확인하지 못했다」고 밝힌다 — 최신이라고 하지 않는다 |

스크립트에는 프로젝트 이름·경로가 없다. KoEnVue·QuantPilot 도 같은 스크립트를 복사해 쓴다 — 자동으로 맞춰지지 않으므로 한쪽을 고치면 나머지에도 복사한다.

## hook

| hook | 하는 일 |
|---|---|
| SessionStart | 마지막 세션 정리의 위치, 올리지 않은 커밋, 저장소 밖에 쌓인 메모, 최근 3일 hook 오류(마지막 3건)를 알린다. 해당하는 것만 |
| Stop (턴 끝) | 커밋을 GitHub 에 올린다(「커밋 = 푸시」). 실패하면 같은 커밋에 대해 한 번만 알린다. 응답 앞부분을 `.claude/state/turns.log` 에 한 줄 남긴다 |
| SessionEnd | 커밋하지 않은 변경을 `wip:` 커밋으로 올린다. 같은 폴더에 다른 세션이 열려 있을 수 있으면 이 세션이 Edit/Write 로 고친 파일만 커밋하고 나머지는 남긴다. worktree 에서 일한 세션이 끝날 때는 본 폴더를 건드리지 않는다. 판정은 `.claude/state/session-end-last.json` |

병합·리베이스·stash 충돌을 풀던 중이거나 브랜치 밖이면 Stop 과 SessionEnd 모두 커밋·푸시하지 않고 `hook-errors.log` 에 남긴다. 2026-12-20 까지는 이때 충돌 표시(`<<<<<<<`)가 든 파일이 main 에 올라갈 수 있었다.

hook 이 실패해도 작업은 막지 않고 `.claude/state/hook-errors.log` 에 남긴다. PowerShell 7(`pwsh`)이 필요하다.

## 결정

| 결정 | 이유 |
|---|---|
| `model: opus`, `effortLevel: xhigh`, `fastMode: false` | 사용자 결정 — 품질 우선. 공식 기본값은 `medium` 이지만 낮추지 않는다 |
| `permissions.deny` 는 되돌릴 수 없는 git 명령만 | `push --force`·`reset --hard`·`filter-branch`. `--force-with-lease` 는 허용 |
| 권한 모드는 settings 에 두지 않는다 | 사용자가 앱에서 고른다 |
| main 에 직접 커밋, PR 없음, Co-Authored-By 없음 | 1인 프로젝트 |
| 턴 기록은 저장소에 올리지 않는다 | 저장소가 공개이고, 추적 파일이 늘 미커밋이면 GitHub 에서 받을 때 겹친다. 2026-12-20 이전 `docs/sessions/` 파일에는 턴 기록이 섞여 있다 |
| 메모리는 `E:/dev/Tessella/.claude/memory` 하나 | C: 는 수시로 이전 시점으로 돌아간다([c-drive-resets](../.claude/memory/c-drive-resets.md)). C: 사본은 만들지 않는다 |

**저장소는 공개다.** 세션 기록·메모리·wip 커밋이 모두 GitHub 에 올라간다. 비밀값과 개인정보를 적지 않는다.

## 고칠 때

- 스킬의 `` !`명령` `` 은 `!` 가 **줄 맨 앞이나 공백 바로 뒤**에 있어야 실행된다. 명령이 실패하면(exit ≠ 0) 스킬 전체가 중단된다
- hook 은 이벤트마다 받아 주는 출력이 다르다. `InstructionsLoaded` 의 출력은 버려지고 `PreCompact` 는 `additionalContext` 를 받지 않는다 — 넣기 전에 공식 문서의 표를 본다
- 늘리기 전에 묻는다: Claude 가 저장소를 읽으면 아는 것인가, 내장 기능에 있는가. 그렇다면 넣지 않는다. 예외가 없어야 하는 규칙만 hook 이나 deny 로 만든다
- hook·동기화 스크립트를 고치면 실패 상태(연결 끊김·충돌·다른 세션)를 가짜 원격 저장소로 만들어 돌려 본다
