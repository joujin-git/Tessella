---
name: c-drive-resets
description: "C: 는 수시로 이전 시점으로 복원된다 — 전역 git 설정·Windows 기능 등 C: 상태는 세션 시작 때 다시 확인"
metadata:
  node_type: memory
  type: project
  originSessionId: 63c7767f-18cc-4699-92cc-5b1ec83dbd2e
  modified: 2026-12-15T06:09:15.544Z
---

사용자 PC 의 C: 는 예고 없이 이전 시점으로 돌아간다(보안 정책의 정기 복원, VHDX 「교체」 = 마지막 「병합」 시점으로). E: (저장소 등) 는 그대로 남는다. 2026-12-15 시작 때도 C: 의 Claude 대화 기록·메모리 사본이 비어 있었다(전역 git 은 G_P 에 병합돼 남아 있었음). 메모리는 `autoMemoryDirectory` 로 E: 저장소에 직접 쓰므로(`docs/harness.md`) 안전하다. 여기서는 메모리 밖의 C: 상태만 적는다.

2026-12-11 사례: `D:\1.bat` 을 19:57 에 실행해 E: 쪽(폴더 이름 변경, E:\Sandbox) 은 남았지만, C: 쪽 결과(Windows Sandbox 켜기, `~/.claude/projects` 이름 변경, `~/.claude.json` 신뢰 항목 옮기기)와 전역 git 설정(`~/.gitconfig` 자체가 없음)이 모두 사라져 있었다. 커밋이 "Author identity unknown" 으로 실패하는 상태였다. 원인은 정기 복원이 아니라 Sandbox 켜기 뒤 무한 재부팅을 사용자가 PE 의 C_a 초기화로 복구한 것([[vhd-native-boot-sandbox]]).

**Why:** 커밋과 SessionEnd hook 의 자동 wip 커밋이 전역 git 작성자 정보에 기댄다. 설정이 사라진 걸 모르면 커밋이 조용히 실패한다.

**How to apply:**
- 세션 시작·재부팅 뒤에는 `git var GIT_AUTHOR_IDENT` 로 커밋 가능 여부부터 본다. 비어 있으면 이전 커밋 작성자(`git log -1 --format='%an <%ae>'`)와 같은 값으로, 사용자 확인 뒤 다시 설정한다(이메일은 GitHub noreply — 공개 저장소).
- Windows Sandbox(`Containers-DisposableClientVM`) 같은 C: 쪽 시스템 상태는 "켰다" 는 기록을 믿지 말고 `Win32_OptionalFeature` InstallState 로 다시 확인한다(1=켜짐, 2=꺼짐).
- Claude 의 C: 대화 기록도 사라질 수 있다. 정본은 저장소의 `docs/sessions/`·`.claude/memory` 이고, `/wrap-up` 없이 끝난 세션은 `.claude/state/turns.log`(E:)에 흔적이 남는다. [[verify-with-runtime-artifacts]]
