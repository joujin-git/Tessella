# Tessella

창을 다른 창·화면 가장자리에 자석처럼 붙이고(AquaSnap AquaMagnet 방식), 미리 정한 구역에 맞추는(PowerToys FancyZones 방식) Windows 창 관리 앱이다. 기능 범위는 2026-12-12 사용자 인터뷰로 줄였다 — 기능을 더 넣으려면 먼저 사용자에게 묻는다. **완전 포터블**(설치 없음, 시스템에 흔적 없음)이 최우선 요구사항이다.

## 문서

필요할 때 읽을 것:

- `docs/features.md` — 기능 명세 (기능 ID, 출처, 동작, 입력 정리, 뺀 기능)
- `docs/portable-design.md` — 포터블 요구사항과 Win32 구현 원칙 (자세한 내용)
- `docs/roadmap.md` — 개발 단계 (P1~P4)와 단계별 완료 기준
- `docs/harness.md` — Claude Code 하네스 (`/pickup`·`/verify`·`/wrap-up`, hook, 서브에이전트, 세션 기록 `docs/sessions/`)

기능을 구현하거나 바꿀 때는 해당 기능 ID(예: `MAG-01`)를 커밋 메시지와 관련 코드 주석에 남긴다.

## 기술 스택 (2026-12-11 확정 — 근거는 `docs/portable-design.md` 11절)

- C# / .NET 10, NativeAOT 단일 exe, `win-x64`만. 대상 OS는 Windows 11. 폴더는 `src/Tessella/`(앱)·`tests/Tessella.Tests/`(xUnit)·`tests/Tessella.E2E/`(실제 화면 끌기 테스트)
- Win32 API 선언은 CsWin32로 생성한다(AOT 모드). exe에 들어가는 외부 NuGet 패키지는 0개 — 빌드 전용 도구와 테스트 도구만 허용한다
- WinForms·WPF는 쓰지 않는다. 설정 창은 없고 설정 파일과 트레이 메뉴만 쓴다(시스템 옵션은 트레이에서 켠 PC에서만 — `docs/features.md` 3절). 미리보기 테두리·구역 표시는 Direct2D **소프트웨어** 렌더 타깃으로 그린다(그래픽 카드 그리기는 AMD 드라이버 셰이더 캐시를 남김 — 2026-12-15 Sandbox). 그리기를 바꾸면 `tools/TraceCheck`로 흔적을 다시 잰다
- 화면 문구는 한국어·영어(자동/선택), 로그와 설정 키는 영어. 버전은 네 자리(`0.1.0.0`). 라이선스는 GPL-3.0-or-later
- 빌드와 동작 테스트는 Windows에서만 한다. NativeAOT는 다른 OS용 크로스 컴파일을 지원하지 않고, 창 훅은 실제 데스크톱이 있어야 테스트할 수 있다

## 포터블 절대 규칙

1. 설치 과정이 없다. exe 하나와 exe 옆 파일만 쓴다.
2. Tessella가 만드는 파일(설정·상태·로그)은 모두 exe와 같은 폴더에 `Tessella_*.*` 이름으로 둔다(하위 폴더 없음, 예: `Tessella_config.json`). `%APPDATA%`, `%LOCALAPPDATA%`, `%ProgramData%`에 쓰지 않는다. 예외는 사용자가 켠 자동 실행용 작업 스케줄러 작업(규칙 4) 하나다.
3. exe 폴더에 쓰기 권한이 없으면 경고하고 읽기 전용으로 동작한다. 다른 위치로 조용히 대체하지 않는다.
4. 레지스트리·작업 스케줄러·시스템 설정은 기본적으로 건드리지 않는다. 사용자가 명시적으로 켠 옵션만 예외이며, 이때는 이전 값을 저장해 두고 옵션을 끌 때와 앱을 종료할 때 원래대로 돌린다. 단, 앱이 꺼진 동안에도 남아야 동작하는 것(자동 실행 작업)은 옵션을 끌 때와 흔적 제거 때만 지운다(2026-12-12 결정). 이런 변경은 모두 "흔적 제거" 메뉴로 한 번에 되돌릴 수 있어야 한다.
5. 서비스, 드라이버, 셸 확장, DLL 인젝션을 쓰지 않는다. 전역 감시는 out-of-context `SetWinEventHook`과 `WH_MOUSE_LL` / `WH_KEYBOARD_LL`만 쓴다.
6. 다른 프로세스의 창 상태를 바꾸는 기능(투명도, topmost, 부모 변경, 트레이로 숨기기 등)은 바꾸기 전에 원래 상태를 `Tessella_journal.json`에 기록한다. 정상 종료할 때, 그리고 비정상 종료 후 다시 실행할 때 저널을 보고 원래대로 돌린다. (2026-12-12 범위에는 이런 기능이 없어 저널을 만들지 않는다 — 넣을 때 만든다.)

## 구현 원칙

- LL 훅 콜백에서는 이벤트를 큐에 넣고 즉시 반환한다. 실제 처리는 별도 스레드에서 한다. 콜백이 오래 걸리면 Windows가 훅을 건너뛰거나 해제할 수 있다. LL 마우스 훅은 창을 끄는 동안에만 건다.
- 프로세스는 Per-Monitor V2 DPI 인식으로 선언한다. 창 좌표는 `DwmGetWindowAttribute(DWMWA_EXTENDED_FRAME_BOUNDS)` 기준으로 계산해 Windows 10/11의 보이지 않는 리사이즈 테두리를 보정한다.
- 다른 창에 메시지를 보낼 때(예: `WM_NCHITTEST`)는 `SendMessageTimeout`을 쓴다. 응답 없는 창에 막히지 않도록 반드시 타임아웃을 둔다.
- 관리자 권한 창(UIPI 대상)은 일반 권한으로 제어할 수 없다. 감지해서 건너뛰고 UI에 표시한다. `uiAccess=true`는 코드 서명과 보호 폴더 설치가 필요해 포터블과 양립할 수 없으므로 쓰지 않는다. 대신 KoEnVue처럼 「관리자 권한으로 실행」 옵션(CFG-11, 기본 꺼짐)을 둔다.
- 트레이 풍선 알림은 쓰지 않는다. Windows가 알림 설정 레지스트리 키를 만든다(`docs/portable-design.md` 2절).
- 다른 가상 데스크톱의 창(가려진 창)은 흡착·구역 대상에서 뺀다. Windows 빌드마다 바뀌는 비공개 가상 데스크톱 COM은 쓰지 않는다.
- 단일 인스턴스(named mutex)로 실행한다. 설정 파일이 바뀌면 다시 읽어 즉시 반영한다.
- 입력(창 끌기, 끄는 중 오른쪽 버튼, Windows 기본 스냅과의 겹침)은 `docs/features.md` 4절의 방침을 따른다. 전역 단축키는 없다.

## 검증

- 포터블 여부는 흔적 검사로 확인한다. 기본은 이 PC의 Windows Sandbox(2026-12-15부터, 명령줄 도구 `wsb`)에서 실행 전후 비교와 프로세스별 기록(Windows 내장 ETW)을 함께 쓰는 것이다. 멀티 모니터·혼합 DPI·실제 그래픽 카드 항목과 Sandbox를 못 쓸 때는 실제 데스크톱에서 같은 방법으로 본다. 각 단계 완료 때와 흔적 위험 기능을 넣을 때 한다 — 방법은 `docs/portable-design.md` 12절. Tessella가 쓰거나 Tessella 때문에 생긴 흔적(레지스트리·AppData·예약 작업·드라이버 캐시)이 없어야 한다. Windows가 모든 프로그램에 남기는 기록은 `docs/portable-design.md` 2절의 예외 목록만 허용한다.
- 시스템 설정을 바꾸는 옵션(Windows 스냅 끄기)과 창 상태를 바꾸는 기능은 앱을 강제 종료한 뒤 다시 실행했을 때 원래대로 돌아오는지 테스트한다.
- 멀티 모니터, 혼합 DPI, 관리자 권한 창을 테스트 시나리오에 포함한다.
- 자세한 체크리스트는 `docs/portable-design.md` 12절.

## 빌드

- `dotnet build Tessella.slnx` → `dotnet publish src/Tessella/Tessella.csproj -c Release -r win-x64` (exe: `src/Tessella/bin/Release/net10.0-windows/win-x64/publish/Tessella.exe`)
- 테스트는 csproj 경로를 적는다: `dotnet test tests/Tessella.Tests/Tessella.Tests.csproj`. 결정용 실험 프로그램은 `spikes/`, 개발 도구(아이콘 생성 `tools/IconGen`, 흔적 검사 `tools/TraceCheck` 등)는 `tools/`(둘 다 솔루션 밖)

## 작업 흐름

- 새 기능이나 규칙에 닿는 큰 변경은 구현 전에 `docs/plans/YYYY-MM-DD-<주제>.md`에 설계를 쓰고 사용자 승인을 받는다
- 빌드는 항상 둘 다 한다: `dotnet build`(debug)와 `dotnet publish`(Release AOT). 한쪽만 하면 release exe가 낡는다. 코드 커밋 전에 `/verify`로 테스트까지 함께 돌린다
- 커밋하면 푸시까지 한다. 턴 끝의 Stop hook이 미푸시 커밋을 자동으로 push한다
