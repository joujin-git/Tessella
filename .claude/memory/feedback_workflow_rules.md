---
name: feedback-workflow-rules
description: "Tessella 의 두 워크플로우 규칙 — 빌드는 debug + release publish 항상 둘 다, 커밋은 push 까지 항상 같이. KoEnVue 에서 정한 사용자 규칙을 그대로 가져옴."
metadata:
  node_type: memory
  type: feedback
---

사용자가 KoEnVue 에서 정한 워크플로우 규칙 2건을 Tessella 에도 그대로 적용한다 (2026-12-11 Tessella 하네스 구성 때 KoEnVue 를 참고해 달라는 요청으로 가져옴).

## 규칙 1 — 빌드는 항상 둘 다

`dotnet build` (debug) + `dotnet publish -c Release -r win-x64` (NativeAOT) 항상 둘 다 실행. 한쪽만 하면 release exe 가 낡은 상태로 남는다.

**Why**: 사용자 명시(KoEnVue) — "빌드할 때 릴리즈 빌드도 항상 같이 해야 해". Tessella 도 NativeAOT 단일 exe 라 같은 위험이 있다.

**How to apply**:
- 코드 변경 후 `dotnet build` 를 돌렸다면 `dotnet publish` 도 실행 — `/verify` 스킬이 테스트까지 함께 돌린다
- "debug 만 통과했어요" 라고 보고하지 말 것 — release publish 까지 마쳐야 검증 완료
- 아직 csproj 가 없으면 해당없음

## 규칙 2 — 커밋은 푸시 항상 같이

`git commit` 후 즉시 `git push`. 턴이 끝나면 Stop hook(`stop.ps1`)이 미푸시 커밋을 자동 push, SessionEnd hook 도 fallback 으로 push.

**Why**: 사용자 명시(KoEnVue) — "커밋, 푸시 항상 같이 해야 해". 다른 장비에서 즉시 받을 수 있게.

**How to apply**:
- `git commit` 하면 턴 끝에 자동 push — 별도 호출 불필요 (즉시 필요하면 직접 `git push`)
- 사용자가 직접 commit 한 경우엔 자동 push 안 일어남 — SessionStart 의 "push 안 한 commit" 알림으로 확인
- push 실패 시 (원격 거부) 충돌 해결 후 수동 push
- Tessella 저장소는 **공개(Public)** — 커밋·세션 기록·메모리가 모두 공개된다는 점을 의식

## 관련 메모리
- [[feedback-harness-design]]
