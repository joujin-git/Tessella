# Claude Code 하네스 — Tessella

Tessella 작업을 위한 Claude Code 하네스 구성 레퍼런스다. **KoEnVue 하네스(`E:\dev\KoEnVue`)를 가져와 Tessella 에 맞췄다** — 각 결정의 경위와 실측 기록은 KoEnVue 의 `docs/harness.md` 에 있고, 이 문서는 Tessella 에서 지금 동작하는 방식만 적는다. CLAUDE.md 는 프로젝트 규칙만 담고, 하네스 운영 규칙은 여기에 둔다.

## 0. 첫 사용 가이드

**이게 뭐예요?** "하네스"는 Claude Code 가 Tessella 에서 일관되게 동작하도록 잡아 주는 설정 묶음이다 — 모델·작업 깊이, 코드를 바꾸면 문서 동기화 안내, 큰 작업만 여러 AI 가 나눠 교차검증(워크플로우), 매 턴 세션 기록과 자동 push, 세션이 끝날 때 자동 저장 등.

**처음 써보기**:
1. **Claude Code 실행** — 데스크탑 앱에서 이 폴더를 열거나 터미널에서 `claude`. 세션 시작 컨텍스트에 `[harness] Tessella 하네스 활성화` 문구가 들어오면 켜진 것이다(SessionStart hook 산출물). 터미널에서는 아래 statusLine 에 `[opus · xhigh] | git:main | Tessella 하네스` 도 보이지만, 데스크탑 앱은 커스텀 statusLine 을 표시하지 않는다
2. **`/harness-status`** → 모델/effort, 서브에이전트 6명, 오늘 세션 파일, dirty tree, hook 에러를 한눈에 확인
3. **자연어로 작업 요청** — 필요하면 서브에이전트(explorer, planner 등)에 위임된다. 리뷰·감사·릴리즈·설계비교·버그헌트 같은 큰 작업은 `/release-review` 처럼 워크플로우를 직접 호출
4. **마무리할 때 `/wrap-up`** → 문서 동기화 + 세션 요약을 `docs/sessions/YYYY-MM-DD.md` 에 기록
5. **다른 장비로 옮기기** → `git pull` → Claude Code 실행 → SessionStart 가 최근 세션 요약을 자동 주입

용어:
- **서브에이전트**: 메인 대화를 깔끔하게 유지하려고 특정 작업을 맡기는 보조 Claude. 예: 코드 검색은 explorer
- **hook**: 세션 시작·턴 종료 같은 사건 때 자동 실행되는 PowerShell 스크립트
- **슬래시 커맨드**: `/이름` 으로 실행하는 미리 정의된 작업 (스킬 또는 워크플로우)

## 1. 디자인 원칙

| 결정 | 내용 | 이유 |
|------|------|------|
| 모델 | `opus` alias + `fastMode: false` | 품질 우선. 키를 지우지 않고 `false` 로 명시(검토 후 끈 것과 검토한 적 없는 것을 구분) |
| Effort | `effortLevel: xhigh` | 사용자 결정 "항상 xhigh". 데스크탑 앱도 `xhigh` 로 돈다. `max` 는 세션 전용이라 파일로 영속 불가 |
| Thinking | `alwaysThinkingEnabled: true` | 세션 effort 에 맞춘 적응형 — 단순 작업은 가볍게, 복잡한 작업은 깊게 |
| 워크플로우 | 큰 작업만 수동 호출 | 매 작업 여러 에이전트 fan-out 은 1인 프로젝트에 과잉. 일상은 단일 세션 + 필요 시 서브에이전트 |
| 서브에이전트 모델 | explorer=haiku, verifier=sonnet, 나머지 inherit(opus) | 탐색·빌드 판독은 경량 모델로 충분 |
| 병렬 | 단일 세션 + 서브에이전트 + Workflow 도구. Agent Team 은 안 씀 | Agent Team 은 토큰 3–5배·resume 미지원 |
| 권한 | `permissions.deny` 로 **되돌릴 수 없는 git 명령만** 차단 — `push --force`/`-f`·`reset --hard`·`filter-branch` (Bash·PowerShell 양쪽). `--force-with-lease` 는 허용 | lease 는 원격이 예상 상태일 때만 덮으므로 다른 장비의 커밋을 모르고 지우지 않는다 |
| 권한 모드 | **settings.json 에 `defaultMode` 를 두지 않는다** | KoEnVue 는 `bypassPermissions` 를 settings 에 두지만, Claude 는 자기 권한 모드를 낮추는 설정을 직접 쓰지 않는다. 원하면 사용자가 앱에서 고르거나 `"permissions": { "defaultMode": "bypassPermissions" }` 를 직접 추가한다. `bypassPermissions` 에서는 `permissions.ask` 가 무시되므로 실효 있는 차단은 `deny` 뿐이다 |
| PR | main 직커밋, PR 없음 | 1인 프로젝트 흐름 |
| 빌드 | debug build + release publish 항상 둘 다 | 한쪽만 하면 release exe 가 낡는다 — verifier 가 강제 |
| 커밋 | `git commit` 후 자동 `git push` | Stop hook(턴 끝)·SessionEnd 에서. 다른 장비에서 바로 받기 |
| attribution | `includeCoAuthoredBy: false` | 커밋·PR 에 Co-Authored-By 줄을 넣지 않는다 |
| 언어 | 대화·문서 한국어 | 사용자 선호 |
| 히스토리 | `docs/sessions/YYYY-MM-DD.md` | 다른 장비에서 사람·Claude 모두 읽기 쉬움 |
| .claude/ git | settings·agents·skills·workflows·hooks·memory 추적 | 장비 간 하네스 공유 |
| CLAUDE.md | ≤60 줄 | InstructionsLoaded hook 이 경고. 값은 `_common.ps1` 의 `$ClaudeMdLineLimit` (KoEnVue 는 30 — Tessella 는 포터블 규칙·구현 원칙을 CLAUDE.md 에 직접 둬서 넉넉히) |

**용어 구분**: KoEnVue 의 P1–P6 은 규칙이지만, **Tessella 의 P1~P4 는 개발 단계**(docs/roadmap.md)다. Tessella 의 규칙은 **포터블 절대 규칙 1~6**(CLAUDE.md)이고, hook·에이전트·워크플로우 문구는 모두 이 구분을 따른다.

## 2. 파일 구조

```
.claude/
├── settings.json              ✅ 추적
├── settings.local.json        ❌ 무시 (개인 override)
├── agents/                    ✅ 추적
│   ├── explorer.md            탐색/검색 (haiku)
│   ├── planner.md             설계 — docs/plans/ 초안
│   ├── reviewer.md            포터블 규칙 점검표 + 빌드 + 품질
│   ├── docs-keeper.md         docs/ 동기화
│   ├── historian.md           세션 요약
│   └── verifier.md            build/publish/test (sonnet)
├── skills/                    ✅ 추적 (슬래시 커맨드)
│   ├── plan/                  /plan
│   ├── sync-docs/             /sync-docs
│   ├── resume-session/        /resume-session
│   ├── wrap-up/               /wrap-up
│   ├── harness-status/        /harness-status
│   └── cleanup-worktrees/     /cleanup-worktrees
├── workflows/                 ✅ 추적 (멀티에이전트 워크플로우)
│   ├── release-review.js      릴리즈 전 멀티관점 리뷰 + 빌드 게이트
│   ├── bug-hunt.js            버그/레이스 헌트 (loop-until-dry)
│   ├── codebase-audit.js      전체 코드 감사
│   ├── design-compare.js      기능 설계 비교 (judge panel)
│   └── harness-optimize.js    하네스 자체 점검
├── hooks/                     ✅ 추적
│   ├── lib/_common.ps1        공통 함수 + 공유 상수 (Hide-Secrets, Invoke-HookSafely, Add-SessionBlock, Invoke-Push, Invoke-WipCommit, Sync-Memory, Get-DocSyncReminders, Test-WorkflowPhaseDrift, Test-WorkflowSyntax 등)
│   ├── lib/check-workflow-syntax.cjs  워크플로우 .js 문법 정적검사 (node 필요 — 없으면 건너뜀)
│   ├── session-start.ps1      SessionStart
│   ├── pre-compact.ps1        PreCompact
│   ├── stop-record.ps1        Stop (턴 끝 1회)
│   ├── session-end.ps1        SessionEnd
│   ├── claude-md-size-check.ps1  InstructionsLoaded
│   └── statusline.ps1         statusLine (터미널에서만 보임)
├── memory/                    ✅ 추적 (자동 메모리 — §12)
├── state/                     ❌ 무시 (런타임 상태, hook-errors.log 등)
└── worktrees/                 ❌ 무시

docs/
├── harness.md                 ← 이 파일
└── sessions/
    ├── README.md              세션 로그 규칙
    └── YYYY-MM-DD.md          하루 1개, append-only
```

## 3. 서브에이전트 + 워크플로우

메인 세션은 가능한 한 서브에이전트에 위임해 깔끔하게 유지한다. 서브에이전트의 깊이는 각 `.claude/agents/*.md` 본문 첫 단락과 frontmatter `model:` 로 정해진다.

| 에이전트 | 호출 시점 | 도구 |
|---------|----------|------|
| **explorer** | "X 가 어디?" 같은 read-only 조사가 3쿼리 이상이거나 여러 위치. 기능 ID 로도 찾는다 | Read, Glob, Grep, Bash |
| **planner** | 다중 파일 / 새 기능 / 포터블 규칙·구현 원칙 영향 변경 전 (구현 안 함) | Read, Glob, Grep, Bash |
| **reviewer** | 코드 변경 후 commit 직전 — 포터블 규칙 점검표 + 빌드 + 품질 | Read, Glob, Grep, Bash |
| **docs-keeper** | 코드/설정 변경 후 docs/ 동기화 — Stop hook 의 doc-sync 리마인더나 `/sync-docs` 가 신호 | Read, Edit, Write, Glob, Grep, Bash |
| **historian** | 세션 정리 — `/wrap-up` | Read, Write, Edit, Glob, Bash |
| **verifier** | release 전 / 큰 변경 후 — `dotnet build`/`publish`/`test` | Bash, Read, Glob, Grep |

**reviewer 점검표**: 아직 코드가 거의 없어 grep 점검표를 [reviewer.md §1](../.claude/agents/reviewer.md) 안에 둔다(정본 규칙은 CLAUDE.md). 코드가 쌓여 invariant 가 늘어나면 KoEnVue 처럼 `docs/conventions.md` 로 옮기고 reviewer 가 매번 그 파일을 읽게 바꾼다 — 사본이 여러 곳에 있으면 한쪽만 바뀌는 drift 가 생긴다.

### 워크플로우 — 큰 작업만 수동

워크플로우는 한 작업을 여러 에이전트로 나눠 병렬·교차검증하는 오케스트레이션이다. `.claude/workflows/*.js` 를 저장하면 바로 `/<name>` 슬래시로 노출되고, 메인 세션은 `Workflow({ name })` 로 호출한다.

| 워크플로우 | 무엇을 | 패턴 |
|-----------|--------|------|
| `release-review` | correctness·보안·포터블 규칙·동시성 4차원 병렬 리뷰 → 적대적 검증 → **빌드 게이트**(verifier). 포터블 차원은 버전 일관성과 원복 경로(시스템 설정 이전 값 — 규칙 4, 저널 — 규칙 6)도 점검. SCOPE 기본값은 직전 커밋 | pipeline + adversarial verify + build gate |
| `bug-hunt` | LL 훅 콜백·큐·처리 스레드·WinEvent·UI 루프의 동시성·수명·상태 파일 경합을 안 나올 때까지 반복 탐색 | loop-until-dry + 다관점 렌즈 |
| `codebase-audit` | .cs 모듈 전수 병렬 점검(tests/·spikes/·tools/ 제외) → 포터블 규칙 게이트 → AUDIT 종합 (`docs/audits/` 에 박제 권장) | scope→audit→gate |
| `design-compare` | 기능 설계 3안 제안 → judge panel 점수화 → 합성 (`args.feature` 필수) | judge panel |
| `harness-optimize` | 하네스 구성요소 점검 → completeness critic | inspect + critic |

- **라우팅**: 단일 관점이면 충분한 작업은 스킬(저비용) — 설계 한 건은 `/plan`, 문서 동기화는 `/sync-docs`. 여러 관점의 교차검증이 실익일 때만 워크플로우(토큰 수 배~수십 배, §8)
- **결과 확인**: `args` 가 스크립트에 도달하지 않고 기본값으로 돌아간 사례가 KoEnVue 에서 있었다. 결과의 `scope`/`target` 필드가 의도한 값인지 반드시 확인하고, 어긋나면 반환된 스크립트 파일의 상수를 고쳐 `Workflow({ scriptPath })` 로 재실행
- **결과는 받는 즉시 파일로 박제**: 고비용 결과가 컴팩션으로 휘발되지 않게 git 추적 파일로 남긴다 — hook 안전망이 없다
- **프롬프트 편집 시 백틱 금지**: `prompt:` 는 템플릿 리터럴이라 안쪽 백틱이 문자열을 끊는다. 강조는 `**볼드**` 나 따옴표로
- **leaf vs 오케스트레이터**: 서브에이전트는 위임 도구가 없는 leaf. 워크플로우 노드로 쓰는 것은 explorer·planner·reviewer·verifier 뿐이고, docs-keeper·historian 은 파일을 고치므로 메인 세션 위임 전용
- **정합 가드**: `Test-WorkflowPhaseDrift`(meta.phases ↔ 본문 `phase()`)와 `Test-WorkflowSyntax`(문법)를 Stop hook 과 `/harness-status` 가 실행한다

## 4. Hook 라이프사이클

hook 이벤트 5개 + statusLine = pwsh 스크립트 6개. 모든 hook 은 `Invoke-HookSafely` 로 감싸져 에러가 transcript 에 새지 않고 `.claude/state/hook-errors.log` 에 기록된다(100줄 초과 시 마지막 50줄만 유지).

### `SessionStart` → `session-start.ps1`
- 가장 최근 `docs/sessions/` 파일의 `## [HH:MM] 세션 정리` 블록을 주입(없으면 마지막 블록 헤더 3개)
- 최근 3일 wip 커밋, dirty tree(30건 클램프), 최근 hook 에러 3건 알림
- `Sync-Memory` 로 C:↔E: 메모리 동기화 (§12)
- 포터블 규칙·서브에이전트 활용·빌드·커밋 규칙 reminder
- 실패 시에도 최소 fallback 컨텍스트 1줄 주입

### `PreCompact` → `pre-compact.ps1`
- 대화 압축 직전: 오늘 세션 파일에 `## [HH:MM] compaction (trigger=…)` 블록 append
- git 스냅샷(미커밋 변경 + 최근 커밋 5개)을 컨텍스트로 주입해 압축 뒤 연속성 유지

### `Stop` → `stop-record.ps1` (턴 끝 1회)
1. transcript 끝에서 마지막 assistant 응답 400자 발췌 (`Hide-Secrets` 마스킹, §9)
2. `git status --porcelain` 1회로 변경 파일 목록
3. **doc-sync 리마인더** — 변경 파일을 `Get-DocSyncReminders` 에 넣어 동기화 대상 문서 산출 (§5)
4. 워크플로우 `.js` 가 바뀌었으면 phase drift + 문법 검사
5. **auto-push** — 미푸시 커밋이 있으면 `git push`
6. `docs/sessions/YYYY-MM-DD.md` 끝에 `## [HH:MM] turn` 블록 append (named mutex `Tessella-session-md` 로 직렬화)
7. 리마인더·경고·push 실패를 `additionalContext` 로 내보내되, `stop_hook_active` 이거나 직전과 같은 내용이면 보내지 않는다 — Stop 의 additionalContext 는 모델을 그 자리에서 다시 깨우므로, 같은 문구를 반복하면 빈 턴이 이어진다(KoEnVue 실측). 판정은 `.claude/state/stop-last.json`

### `SessionEnd` → `session-end.ps1`
- dirty tree 면 오늘 세션 파일에 `session-end` 블록을 쓰고 `wip: session …` 커밋 → push
- **같은 프로젝트에 다른 세션이 살아 있으면 wip 커밋 생략**(다른 세션의 반쯤 된 변경을 커밋하지 않게), 쉬는 중일 수 있는 다른 세션이 있으면 **이 세션이 편집한 파일만** 커밋. 판정은 `.claude/state/session-end-last.json`
- dirty tree 가 없으면 아무것도 안 함

### `InstructionsLoaded` → `claude-md-size-check.ps1`
- CLAUDE.md 가 `$ClaudeMdLineLimit`(60) 줄을 넘으면 경고 컨텍스트 주입

## 5. 매핑 — 코드 변경 → 동기화 문서

`_common.ps1` 의 `Get-DocSyncReminders` 규칙 (첫 매치 우선 — 구체적인 패턴이 먼저):

| 변경 | 동기화 문서 |
|------|------------|
| `app.manifest` | CLAUDE.md, docs/portable-design.md (권한 수준 변경이면 `/security-review`) |
| `*.csproj` | CLAUDE.md, docs/portable-design.md (NuGet 추가/제거면 `/security-review` 필수) |
| `Directory.Build.props/targets` | CLAUDE.md, docs/portable-design.md |
| `NuGet.config` | docs/portable-design.md (외부 피드 추가면 `/security-review` 필수) |
| `tests/` | docs/portable-design.md (§12 검증 체크리스트) |
| `spikes/` | spikes/README.md, docs/portable-design.md (§11 결정 근거) |
| `tools/` | tools/README.md (만든 결과물이 바뀌면 해당 기능 항목도 — 예: 아이콘은 features.md CFG-05) |
| `src/Tessella/Core/` | docs/portable-design.md, docs/features.md |
| `src/Tessella/App/` | docs/features.md (해당 기능 ID), docs/roadmap.md (단계 완료 기준) |
| 그 밖의 `*.cs` | docs/features.md, docs/roadmap.md |
| `.github/`, `.claude/` | docs/harness.md |

폴더별 규칙은 `*.cs` 규칙 **위에** 둔다(첫 매치 우선). 규칙을 바꾸면 docs-keeper 의 매핑 표도 같이 고친다. `CHANGELOG.md` 가 생기면 사용자 가시 변경을 `## [Unreleased]` 에 추가한다.

## 6. 슬래시 커맨드

**스킬 — 단일 위임 (저비용)**:

| 커맨드 | 무엇을 함 |
|--------|----------|
| `/plan <작업 설명>` | planner 로 설계 위임 (여러 안을 경쟁시키려면 `/design-compare`) |
| `/sync-docs` | docs-keeper 로 문서 동기화 |
| `/resume-session` | 다른 장비에서 이어 작업 — 최근 세션과 git 상태 정리 후 다음 작업 제안 |
| `/wrap-up` | 세션 마무리 — docs-keeper + historian, dirty tree 정리 |
| `/harness-status` | 하네스 상태 한눈에 |
| `/cleanup-worktrees` | `.claude/worktrees/` 의 일주일 넘은 디렉토리 정리 (빌드 산출물 누적 방지) |

**워크플로우 — 멀티에이전트 (고비용)**: `/release-review`, `/bug-hunt`, `/codebase-audit`, `/design-compare`, `/harness-optimize` (§3).

**Claude Code 기본 명령**: `/security-review`(P/Invoke·manifest·NuGet 변경 시), `/simplify`, `/run`(앱을 실행해 사람이 확인), `/status`(누적 토큰).

## 7. 장비 간 연속성

git 이 유일한 연결점이다.

1. 작업 중 종료 → SessionEnd hook 이 wip 커밋 + push (다른 세션이 살아 있으면 생략·축소 — §4)
2. Claude 의 모든 `git commit` 은 Stop hook 이 턴 끝에 push
3. 다른 장비에서 `git pull` → Claude Code 실행 → SessionStart 가 최근 세션 요약 + push 안 한 커밋 알림
4. (선택) `/resume-session`

자동 push 가 안 되는 경우: upstream 미설정(새 branch 첫 push — `git push -u origin <branch>`), 원격이 fast-forward 거부(충돌 해결 후 수동 push).

## 8. 비용

일상 작업은 단일 세션 + Opus + `xhigh` 로 돈다. **비용이 튀는 건 워크플로우를 호출할 때뿐**이다 — fan-out 으로 수 배~수십 배(워크플로우당 최대 16 동시). 워크플로우 노드는 `opts.effort` 를 생략하면 세션 effort(`xhigh`)를 상속한다. 누적 토큰은 `/status`, 하네스 상태는 `/harness-status`.

## 9. 보안 — Hide-Secrets 1차 방어선

`stop-record.ps1` 은 마지막 응답을 `docs/sessions/` 에 기록하기 전 `Hide-Secrets` 로 일부 비밀 패턴을 마스킹한다.

- **잡힘**: GitHub 토큰(`gh[psouru]_*`), Anthropic/OpenAI 키(`sk-*`), AWS access key(`AKIA*`), Bearer 토큰, Slack 토큰, `api_key=`/`password=`/`secret=`/`token=` 형식(16자 이상)
- **안 잡힘**: 사람 이름·이메일 같은 개인정보, 16자 미만 토큰, 임의 base64, 형식 없는 비밀, `git add -A` 가 잡은 파일 내용

**Tessella 저장소는 공개(Public)다.** 세션 로그·메모리·wip 커밋이 모두 GitHub 에 공개되므로, 노출되면 안 되는 정보는 Claude Code 세션에 입력하지 않는다. `.gitignore` 의 비밀 파일 패턴(`*.env`, `secrets/`, `credentials*`, `*.pfx` 등)이 우발적 커밋을 막지만 위 한계는 같다.

## 10. 알려진 한계

- **Hooks 는 PowerShell 7+(`pwsh`) 필요** — Windows PowerShell 5.x 만으로는 전부 실패한다. 설치: `winget install --id Microsoft.PowerShell --source winget`
- 워크플로우 문법 검사는 `node` 가 있을 때만 돈다(없으면 조용히 건너뜀)
- 데스크탑 앱은 커스텀 statusLine 을 표시하지 않는다 — 활성 판별은 세션 시작 컨텍스트의 `[harness]` 문구로
- 데스크탑 앱은 `effortLevel` 설정을 무시하고 `xhigh` 로 돈 전례가 있다 — 실효 effort 는 `/harness-status` 의 transcript 실측으로 확인
- SessionEnd 의 wip 커밋은 의미 없는 메시지로 묶인다 — 가능하면 `/wrap-up` 후 종료. SessionEnd 의 push 실패는 다음 SessionStart 의 「최근 hook 에러」로만 보인다
- SessionEnd 의 「이 세션 파일만」 커밋은 Edit/Write 기록에 기댄다 — Bash/PowerShell 로 한 편집은 빠져 디스크에 남는다(안전한 쪽)
- historian 자동 호출은 hook 으로 불가능 — `/wrap-up` 이나 메인 세션이 위임
- **verifier 는 창 조작 동작을 검증하지 않는다** — 자석 흡착·구역 맞추기·끄는 중 오른쪽 버튼·강제 종료 후 원복은 실제 화면 끌기 테스트(`tests/Tessella.E2E` — 실제 커서를 움직임)로, 포터블 흔적 검사는 `tools/TraceCheck`(Windows Sandbox, 15~25분)로 메인 세션이 따로 돌린다(`docs/portable-design.md` 12절). 둘 다 다루지 못하는 것(터치·펜, 미리보기 모양, UAC 거부, 멀티 모니터·혼합 DPI·실제 그래픽 카드의 흔적 등)은 사람이 확인한다(`docs/roadmap.md` 진행 상태). Tessella.exe 는 전역 입력 훅을 걸므로 서브에이전트가 자동 실행하지 않는다
- 적대적 검증은 같은 모델이 같은 코드를 다시 읽는 방식이라 공통 오독은 못 거른다 — 빌드 게이트와 사람의 실행 확인이 보완
- transcript 발췌는 Claude Code 내부 transcript 형식에 의존 — 버전업으로 깨지면 turn 블록에 `(text 응답 없음 …)` 마커가 반복된다
- `.claude/state/` 는 git 추적 안 함 — 장비마다 따로 (의도된 동작)

## 11. PR 분리 시 충돌 회피 정책

Tessella 는 main 직커밋이지만, 여러 PR 이 동시에 열리는 경우를 위해 planner·docs-keeper 가 이 절을 참조한다.

**절차**: `gh pr list --state open --json number,title,headRefName,files` 로 열린 PR 의 파일 목록을 보고, 이번 변경 대상과 겹치면 `gh pr diff <N>` 로 변경 영역을 확인한다. 같은 섹션 끝/시작, 같은 목록 블록, 같은 파일 끝 append 는 **인접**이다.

**인접 영역이면 — 3안 중 선택 (사용자 결정)**:

| 안 | 설명 | 적합 케이스 |
|----|------|-------------|
| **(a) 한 PR 로 묶기** | 두 변경을 같은 branch 에서 합쳐 단일 PR 로 | 논리적으로 연관된 변경 |
| **(b) base 를 PR #N head 로 재기준** | `git rebase origin/<PR-N-branch>` 후 작업 | 독립적이나 PR #N 머지 전 의존 |
| **(c) 멀리 떨어진 다른 위치 선택** | 같은 파일이라도 인접하지 않은 영역으로 분리 | 완전 독립 + 빠른 분리 머지 우선 |

**비인접이면** 보고에 "PR #N 충돌 위험 없음" 명시 후 진행.

## 12. 메모리 — C:↔E: 동기화

이 컴퓨터의 C: 드라이브는 보안 정책으로 수시로 2주 전 시점으로 복원되고, C: 가 .vhdx 네이티브 부팅이라 VHDX 를 교체할 때도 마지막 병합 시점으로 돌아간다([c-drive-resets.md](../.claude/memory/c-drive-resets.md)). 기본 메모리 위치(`C:\Users\<user>\.claude\projects\E--dev-Tessella\memory\`)는 복원될 때마다 사라지므로, `autoMemoryDirectory` 를 **`E:/dev/Tessella/.claude/memory`**(절대경로)로 둬서 런타임이 git 추적 트리에 직접 읽고 쓰게 한다.

- **E: = 정본**: 새 메모리는 처음부터 `.claude/memory/` 에 저장된다. 남는 일은 커밋뿐(Stop hook 이 push)
- **C: = 보험 사본**: SessionStart 의 `Sync-Memory` 가 C: 의 더 새 파일만 E: 로 흡수(mtime 비교 — 복원된 옛 C: 가 최신 E: 를 덮지 못함)하고, E: → C: 로 미러한다. C: 디렉토리가 없으면 만든다
- 동기화 결과는 세션 시작 컨텍스트에 나온다 — `created`(C: 복원 감지) 경고가 뜨면 함께 표시되는 `C: 경로:` 가 `projects` 바로 아래 `E--dev-Tessella\memory` 인지 확인(건수만으로는 엉뚱한 위치 복사를 알아볼 수 없음)
- 실패하면 `❌ 동기화 실패` + `hook-errors.log` 기록
- `autoMemoryDirectory` 는 리포 절대경로라 **모든 장비에서 리포 경로가 `E:\dev\Tessella` 여야** C: 미러가 맞는다. 경로가 다른 장비에서는 메모리를 git pull 로만 받는다
- KoEnVue 에서 가져온 작업 교훈 11개가 들어 있다 — 사례는 KoEnVue 것이지만 Tessella 에도 그대로 적용 ([MEMORY.md](../.claude/memory/MEMORY.md))

**⚠️ 메모리는 git 추적 + 공개 저장소 push** — 비밀번호·API 키·토큰, 개인정보, 내부 URL 은 메모리에 저장하지 않는다. `Hide-Secrets` 는 메모리 본문을 마스킹하지 않는다.

## 13. 변경 절차

이 하네스를 고칠 때:
1. `.claude/settings.json` / `agents/` / `skills/` / `hooks/` / `workflows/` 변경
2. Stop hook 의 doc-sync 리마인더가 이 파일 갱신 신호 → 이 파일도 같이 업데이트
3. 결정이 바뀌면 [feedback_harness_design.md](../.claude/memory/feedback_harness_design.md) 메모리도 갱신 — 같은 결정이 hook 문구·에이전트·워크플로우 프롬프트에 사본으로 퍼져 있으니 전수 grep
4. 커밋 → 다른 장비에서 `git pull` 하면 자동 적용

KoEnVue 하네스가 개선되면 필요한 변경을 골라 이쪽에도 옮긴다 — 두 하네스는 자동으로 동기화되지 않는다.
