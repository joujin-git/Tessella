---
name: ps-edit-helper-pitfalls
description: "PowerShell 로 파일 일괄 치환할 때의 함정 두 가지 — 쌍이 하나인 배열이 풀려 조용히 아무것도 안 바뀜, 큰따옴표 안 백틱이 따옴표를 이스케이프"
metadata:
  node_type: memory
  type: feedback
  originSessionId: fc6dbde9-8633-495f-a034-bccfea2d298b
  modified: 2026-12-15T10:52:14.182Z
---

2026-12-15 Tessella 구현 중 PowerShell `Edit-File $path @( @(old,new) )` 식 도우미로 여러 파일을 고치다 세 번 같은 함정에 빠졌다.

1. **쌍이 하나면 배열이 풀린다**: `@( @('a','b') )` 는 `@('a','b')` 가 되어 foreach 가 문자열 'a','b' 를 돈다 → `$p[0]` 이 첫 글자가 되어 공백을 공백으로 바꾸는 식으로 **오류 없이 아무것도 안 바뀐다**(MessageBoxes·AppConfig 수정이 그렇게 빠졌고 테스트·로그로 뒤늦게 발견). 쌍이 하나면 `(,@('a','b'))` 로 넘긴다. 도우미 안에 `if ($p -isnot [array]) { throw }` 를 넣어 두면 바로 잡힌다(넣은 뒤 실제로 잡아냄).
2. **큰따옴표 문자열 안 백틱**: 마크다운 코드 표시 `` `path` `` 를 `"…"` 안에 쓰면 백틱이 다음 글자를 이스케이프한다 — `` `" `` 가 되면 문자열이 안 닫혀 스크립트 전체가 파싱 실패(다행히 아무것도 안 바뀜). 백틱이 든 문서 편집은 Edit 도구나 작은따옴표 here-string(`@'…'@`)으로 한다.

**Why:** 조용히 실패하는 편집은 「고쳤다」고 보고하게 만든다 — [[record-only-what-was-verified]] 위반으로 이어진다.

**How to apply:** 한두 군데 고칠 때는 Edit 도구. 여러 파일을 스크립트로 고칠 때는 찾는 문자열이 없으면 throw 하는 도우미 + 배열 검사 + 끝에 Select-String 으로 결과 확인. 마크다운(백틱 포함)은 Edit 도구로.
