# spikes — 결정용 실험 프로그램

기술 결정을 내리기 전에 사실을 확인하려고 만든 작은 프로그램들이다. **앱 빌드에 들어가지 않는다**(솔루션 `Tessella.slnx` 에 없음). 다른 장비나 드라이버 업데이트 뒤에 같은 실험을 다시 돌릴 수 있도록 남겨 둔다. AOT·CsWin32 설정은 `src/Tessella/Tessella.csproj` 와 같게 맞춘다 — 그래야 결과가 앱에 그대로 적용된다.

## InteropCheck — CsWin32 선언이 NativeAOT exe 에서 동작하는가

```powershell
dotnet publish spikes/InteropCheck/InteropCheck.csproj -c Release -r win-x64
spikes/InteropCheck/bin/Release/net10.0-windows/win-x64/publish/InteropCheck.exe
```

CsWin32 AOT 모드(`CsWin32RunAsBuildTask` + `DisableRuntimeMarshalling`)로 만든 선언을 실제로 부른다. 일반 함수(`LibraryImport`)와 COM 인터페이스(`GeneratedComInterface`) 둘 다.

**결과 (2026-12-11, Windows 11 노트북)** — 전부 통과, exe 1.8MB
- 일반 함수: `FindWindow`, `GetForegroundWindow`, `GetWindowRect`, `DwmGetWindowAttribute(DWMWA_EXTENDED_FRAME_BOUNDS)`, `GetDpiForWindow` 정상
- 같은 창의 `GetWindowRect` 는 `(-7,0)-(1727,1399)`, DWM 실제 경계는 `(0,0)-(1720,1392)` — Windows 10/11 의 보이지 않는 리사이즈 테두리(7px)가 실제로 있음을 확인. CLAUDE.md 구현 원칙(좌표는 `DWMWA_EXTENDED_FRAME_BOUNDS` 기준)의 근거
- COM: `IVirtualDesktopManager` 생성, `IsWindowOnCurrentVirtualDesktop`, `GetWindowDesktopId` 정상
- 콘솔 프로그램의 주 스레드는 .NET 런타임이 이미 MTA 로 초기화해 두어 `CoInitializeEx(STA)` 가 `RPC_E_CHANGED_MODE` 를 돌려준다(정상). Tessella 앱은 `Main` 에 `[STAThread]` 가 있다

**함께 확인한 것 — Windows 버전 경고(CA1416)**: CsWin32 는 API 마다 최소 Windows 버전을 표시해 경고를 낸다. `net10.0-windows` 의 기본 최소 OS 가 Windows 7 이라서다.
- 소스에 `[assembly: SupportedOSPlatform("windows10.0.22000")]` 를 적어도 경고가 그대로였다
- `<SupportedOSPlatformVersion>10.0.22000.0</SupportedOSPlatformVersion>` 만 올리면 `NETSDK1135` 빌드 오류
- 대상 프레임워크를 `net10.0-windows10.0.22000.0` 로 바꾸면 경고는 사라지지만 Windows 런타임 연동 코드가 들어가 exe 가 1.8MB → 3.5MB
- → 경고만 끄기로 결정(`NoWarn CA1416`). 22000 보다 새 API 는 reviewer 가 생성 코드로 확인한다

## D2DTrace — Direct2D 가 흔적을 남기는가

```powershell
dotnet publish spikes/D2DTrace/D2DTrace.csproj -c Release -r win-x64
pwsh -NoProfile -File spikes/D2DTrace/Measure-Trace.ps1 -Exe spikes/D2DTrace/bin/Release/net10.0-windows/win-x64/publish/D2DTrace.exe
```

`D2DTrace.exe` 는 작은 창을 띄워 약 1.5초 동안 그리고 닫는다 — `hw`(기본 렌더 타깃, 그래픽 카드), `sw`(소프트웨어 렌더 타깃), `none`(대조군 — Direct2D 안 씀). `Measure-Trace.ps1` 은 모드마다 실행 전후를 비교한다(스크립트 자체는 아무것도 쓰지 않음).
1. 그래픽 캐시 폴더 — `%LOCALAPPDATA%\D3DSCache`, `AMD`, `NVIDIA`, `NVIDIA Corporation`, `Intel`, `%ProgramData%\NVIDIA Corporation\NV_Cache`, `%ProgramData%\AMD`
2. HKCU 레지스트리 — `Software\Microsoft\Direct3D`·`DirectX`·`Direct2D`, `Software\AMD`·`ATI`·`NVIDIA Corporation`·`Intel`
3. `%LOCALAPPDATA%`·`%APPDATA%`·`LocalLow` 전체에서 실행 중에 쓰인 파일 — 다른 프로그램이 늘 쓰는 곳은 접어서 개수만 보인다. 이 잡음이 매번 수십~수백 건 잡히는 것이 **측정이 실제로 쓰기를 잡는다는 양성 대조군**이다

**결과 (2026-12-11, Windows 11 노트북, GPU: NVIDIA GeForce RTX 4060 Laptop + AMD Radeon 610M)** — 두 번 측정, 둘 다 같은 결과

| 실행 | 그래픽 캐시 폴더 | HKCU 그래픽 키 | AppData 전체 (잡음 제외) |
|---|---|---|---|
| `none` (대조군) | 변화 없음 | 변화 없음 | 0건 (잡음 49건) |
| `hw` 1회차 — 하드웨어 지원 "예", 실패 프레임 0/90 | 변화 없음 | 변화 없음 | 0건 (잡음 214건) |
| `hw` 2회차 | 변화 없음 | 변화 없음 | 0건 (잡음 357건) |
| `sw` — 하드웨어 지원 "아니오" | 변화 없음 | 변화 없음 | 0건 (잡음 507건) |

- HWND 렌더 타깃이 쓴 기본 어댑터(DXGI 0번)는 **NVIDIA RTX 4060** 이었다
- → **Direct2D(그래픽 카드 사용)로 결정** (portable-design.md 11절). 2026-12-15 Sandbox 흔적 검사에서 AMD 셰이더 캐시가 나와 소프트웨어 그리기로 바꿨다(아래 AMD 항목)

**아직 확인하지 않은 것 — 해당 기능을 만들 때 이 스크립트로 다시 잰다**
- 글자 그리기(DirectWrite), Direct2D 효과(흐림 등), 비트맵 — 이번에는 사각형·타원만 그렸다
- AMD·Intel 그래픽이 기본 어댑터인 장비 — 이 노트북은 NVIDIA 가 0번이었다. → 2026-12-15 Sandbox(AMD 가 보임) 흔적 검사에서 그래픽 카드 그리기가 `%LOCALAPPDATA%\AMD\DxCache\*.parc` 를 남겼다(Tessella 프로세스, 프로세스별 기록) → 소프트웨어 그리기로 바꿨다. Intel 은 확인하지 않았다
- 앱 전체의 흔적 — portable-design.md 12절 방식으로 P1 에서 잰다(→ 2026-12-15 `tools/TraceCheck` 로 했다). 기본은 이 PC 의 Windows Sandbox(2026-12-15부터 — 아래 SandboxTrace)이고, 그래픽 카드 캐시는 Sandbox 안 그래픽이 가상화된 연결이라 실제 데스크톱에서 이 스크립트로 다시 잰다

## SandboxTrace — 이 PC 의 Windows Sandbox 에서 흔적 검사가 되는가

`Run-InSandbox.ps1` 은 Sandbox **안에서** 돌린다(Windows PowerShell 5.1 — 그래서 ASCII 로만 썼다). HKCU 전체·`HKLM\SOFTWARE`·AppData 셋·ProgramData·예약 작업 폴더·exe 폴더를 기록하고, 잡음 대조군(20초 대기) → Tessella.exe → 양성 대조군(일부러 남기는 흔적 5건) 순서로 전후를 비교해 `C:\T\out\report.txt` 에 적는다. 호스트 쪽은 아래처럼 손으로 했다(호스트 스크립트는 그 뒤 `tools/TraceCheck/Invoke-TraceCheck.ps1` 로 만들었다).

```powershell
wsb start --raw                                            # → {"Id": "..."}  창 없이 2초
wsb share --id <Id> -f <exe 폴더>    -s C:\T\app            # 읽기 전용
wsb share --id <Id> -f <스크립트 폴더> -s C:\T\scripts        # 읽기 전용
wsb share --id <Id> -f <결과 폴더>   -s C:\T\out -w         # 쓰기 허용
wsb connect --id <Id>                                      # Sandbox 창 → 사용자 로그온. 창이 닫힐 때까지 돌아오지 않음(백그라운드로)
wsb exec --id <Id> -r ExistingLogin -c "powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:\T\scripts\Run-InSandbox.ps1"
wsb stop --id <Id>
```

**결과 (2026-12-15, Windows 11 Enterprise 26100 Sandbox, 앱 0.8.114.0, 대상 = 뼈대 Tessella.exe)**
- 절차는 전부 동작했다. `wsb connect` 를 하기 전에는 `-r ExistingLogin` 이 「로그온 세션이 없습니다(0x80070520)」 로 실패하고 `-r System` 만 됐다
- Sandbox 사용자 `WDAGUtilityAccount` 는 관리자 권한이고 `wpr -status` 가 바로 돈다 → 프로세스별 기록(ETW)을 UAC 없이 Sandbox 안에서 쓸 수 있다(이 실험에서는 실제로 기록하지 않았다 — 뒤의 `tools/TraceCheck` 가 `logman` 으로 기록한다)
- Sandbox 안에도 그래픽 카드가 보인다(AMD Radeon 610M·NVIDIA RTX 4060 Laptop, 가상화된 연결). 화면은 원격 디스플레이 하나, 2560×1600
- 한 번 기록 = 614,587건, 42초
- 양성 대조군: HKCU 키·값, `%APPDATA%` 폴더·파일, `%LOCALAPPDATA%` 파일 — **5건 중 5건** 잡힘
- 읽기 전용 공유의 exe 옆에 쓰기 → `UnauthorizedAccessException`(규칙 3 시험에 쓸 수 있음)
- 잡음: 로그온 1~2분 뒤 20초 대기 123건(HKLM 계정 캐시·Edge WebView·예약 작업 캐시, HKCU 0건). 다음 구간엔 탐색기가 HKCU `Explorer\FileExts` 에 80건 이상. 로그온 약 4분 뒤 60초 대기는 새로 생긴 것 0건·바뀐 것 4건(HKLM)이었지만, 이어진 100초에 Windows 예약 작업(저장 공간 센스·원격 분석·BITS·오류 보고)이 HKCU 포함 60건 → 전후 비교 단독으로는 판정하지 않는다(portable-design.md 12절)
- 계측 실수 하나: Tessella.exe 는 창 프로그램(WinExe)이라 PowerShell `&` 로 실행하면 기다리지도 않고 `$LASTEXITCODE` 도 안 바뀐다. 1차에 찍힌 「종료 코드 0」 은 앞서 돈 `whoami` 의 값이었다 → `Start-Process -Wait -PassThru` 로 고쳤고 Sandbox 에서 `exit=0` 확인
