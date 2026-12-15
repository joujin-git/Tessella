# Core

Windows 기반 기능을 둔다 — Win32 호출 도우미, 창 열거·필터, LL 훅·WinEvent 구조, DPI·프레임 보정, exe 옆 `Tessella_*.*` 파일 경로, 로그, 트레이 아이콘, Direct2D 반투명 창(소프트웨어 그리기)처럼 Tessella 기능이 공통으로 기대는 부분이다. 설정 파일 감시는 `App/Config` 에 있다.

- **Core 는 App 을 모른다.** `Tessella.App` 네임스페이스를 참조하지 않는다 (reviewer 가 점검).
- 포터블 절대 규칙(CLAUDE.md 1~6)과 구현 원칙의 대부분이 여기서 지켜진다. 특히 파일 위치(규칙 2)와 훅 콜백 즉시 반환. 저널(규칙 6)은 2026-12-12 범위에 대상 기능이 없어 아직 만들지 않는다.
- 네임스페이스는 `Tessella.Core.<하위 폴더>`.
