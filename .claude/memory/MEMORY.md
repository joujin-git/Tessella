- [User role — 비개발자 + 바이브 코딩](user_role.md) — 1인 개발자, 용어 풀이 곁들이기, 결정 효과 구체적으로.
- [Harness design](feedback_harness_design.md) — 12-20 공식 지침 기준으로 대폭 축소: /pickup·/verify·/wrap-up, hook 3개, 에이전트 2개. opus·xhigh·fastMode false·main 직커밋·Co-Authored-By 없음은 사용자 확정. P1~P4=개발 단계(규칙은 포터블 규칙 1~6).
- [인터뷰 적극 사용](feedback-interview-actively.md) — 결정이 조금이라도 필요하면 AskUserQuestion 으로 묻기. 선택지마다 결과·권장안, 근거는 먼저 확인.
- [C: 수시 초기화](c-drive-resets.md) — 정기 복원·VHDX 교체로 병합 안 된 C: 변경(전역 git 설정·Windows 기능 등)이 사라짐. 세션 시작 때 `git var GIT_AUTHOR_IDENT`·InstallState 재확인.
- [폴더 이름 변경 시 Claude 흔적 2곳](claude-rename-traces.md) — ~/.claude.json(신뢰, 밖에서 고침) + 앱 「환경」(json 은 앱이 Local Storage 사본으로 되돌림 → 앱 화면에서만). 12-12 두 번째 교체에서 확정: 1.bat [3/3] 이 [완료] 를 찍어도 앱이 켜지면 되돌아감(json 은 `fileMirrored` 사본).
- [VHDX 부팅 + Sandbox](vhd-native-boot-sandbox.md) — C: = 3단계 .vhdx 네이티브 부팅(`D:\@VHDx`, 관리 = `D:\@SCR\VHDxMgr`). 12-14 .vhdx 전환 뒤 Sandbox 정상(.vhd 시절 12-11 은 무한 재부팅). 부팅에 닿는 변경은 이 환경부터 고려.
- [Workflow rules](feedback_workflow_rules.md) — 빌드 = debug + release publish 항상 둘 다, 커밋 전 `/verify`, 커밋 = `git push` 까지 (Stop hook 이 턴 끝 자동 push). 저장소는 공개.
- [실사용 폴더 D:\_portable\Tessella](deploy-portable-folder.md) — 최종 Release exe 를 여기 복사. Tessella_*.* 는 건드리지 않음, 떠 있으면 잠김.
- [자율 진행 지시 → 결정 기록](autonomy-grant-record-decisions.md) — 「알아서 결정·계속」 지시 땐 인터뷰 대신 정하고 docs/plans 에 모아 검토받기. 범위 확장은 여전히 금지.
- [AquaSnap 강제 종료 = 화면 끝 스냅 꺼짐](aquasnap-kill-dockmoving.md) — E2E 전 AquaSnap 종료 후 DockMoving·SnapSizing 을 레지스트리 값으로 복구, 끝나면 AquaSnap 재시작.
- [PowerToys 설정 기준본](powertoys-settings-baseline.md) — FancyZones + 파일 탐색기 추가 기능(사용자가 켜 두기로)·로그인 때 관리자 자동 시작. 기준본 D:\_download\powertoys_settings → 병합 때 G_P(G 병합은 그대로). 자동 시작 작업은 병합 전에 만들어 둘 것.
- [Windows 스냅 + FancyZones 조합](fancyzones-windows-snap-combo.md) — 12-17 16:1x 기준: 끌기·새 창 = Windows 기본, FancyZones 는 Shift/끄는 중 오른쪽 버튼, Win+←/→ 만 FancyZones. AquaSnap 은 제거. 안 정한 항목은 Sandbox 결과 보여 주고 묻기.
- [PowerToys.DSC 일부 값 = 나머지 기본값](powertoys-dsc-partial-reset.md) — set 에 전체 설정을 넘길 것, 떠 있는 PowerToys 는 다시 켜야 반영.
- [노트북 UAC 확인 창 꺼짐](uac-silent-elevation.md) — ConsentPromptBehaviorAdmin=0, 승격이 창 없이 바로 됨.
- [PowerShell 일괄 치환 함정](ps-edit-helper-pitfalls.md) — 쌍 하나짜리 배열이 풀려 조용히 안 바뀜(`(,@(a,b))` 로), 큰따옴표 안 백틱이 따옴표 이스케이프 → 마크다운은 Edit 도구.

아래는 KoEnVue 에서 얻은 작업 교훈 — 사례는 KoEnVue 것이지만 Tessella 에도 그대로 적용한다.

- [OS 의존 버그 감수](os-dependent-accept.md) — 제어 불가 OS(Win32/셸) 동작에 의존하는 버그는 무리한 수정보다 감수 선호.
- [도구 제약 — 감수 전 실험](tool-limit-verify-first.md) — 제어 가능한 제약(도구/SDK/설정)은 "못 한다" 단정 전 저비용 실험으로 재확인.
- [안전망은 실패 상태에서 검증](safety-net-verify-in-failure-state.md) — hook·복구 로직은 발동 조건(실패 상태)을 만들어 end-to-end 확인. 건수 말고 위치도 확인. Tessella 저널 원복에도 해당.
- [근거가 되는 정량 주장은 직접 재현](verify-load-bearing-claims.md) — 서브에이전트 실측·코드 주석이 권고를 떠받치면 메인이 조건 바꿔 재측정.
- [설정 검증은 런타임 부산물로](verify-with-runtime-artifacts.md) — 내가 만든 산출물은 증거가 아니다(순환논법). 런타임이 남긴 필드·타임스탬프 + 대조군.
- [규범 문서의 일괄 서술 = 반례 의심 + 사본 전수 grep](normative-doc-blanket-claims.md) — "전부 0" 류는 자기 예외와 모순되기 쉽고 hook·에이전트 사본으로 전파.
- [부정적 관측은 계측기부터 의심](negative-result-verify-instrument.md) — "로그에 없다/값이 같다/한 번 해보니 안 된다" 는 측정 쪽 결함일 수 있다. 양성 대조군.
- [수정→검증 반복은 신뢰도 신호](fix-verify-loop-signal.md) — 같은 자리 수정의 결함이 검증마다 또 나오면 그 패턴을 먼저 보고.
- [검증한 것만 검증했다고 적기](record-only-what-was-verified.md) — 「완료」 지시가 검증 완료인지 추적 종료인지 확인.
- [시계열로 재고 앱과 같은 기준을 본다](measure-over-time-same-reference.md) — 열림·전환이 끼는 화면 동작은 안정 뒤 1회 측정이 과도 구간 결함을 놓친다. 창 위치 측정에 해당.
- [PowerShell 창 찾기 — FindWindowW($null) 금지](ps-findwindow-null-string.md) — `$null` 이 빈 문자열로 넘어가 0 반환. 창 찾기·닫기는 `EnumWindows`+PID+클래스만.
