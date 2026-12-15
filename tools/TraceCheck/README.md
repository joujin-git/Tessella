# TraceCheck — 흔적 검사 (Windows Sandbox)

포터블 규칙(CLAUDE.md 1~6) 검증 도구. 방법과 판정 기준은 `docs/portable-design.md` 12절이 정본이고, 이 문서는 사용법만 적는다.

## 실행

```powershell
dotnet publish src/Tessella/Tessella.csproj -c Release -r win-x64
dotnet publish tests/Tessella.E2E/Tessella.E2E.csproj -c Release -r win-x64
pwsh tools/TraceCheck/Invoke-TraceCheck.ps1 `
  -Tessella src/Tessella/bin/Release/net10.0-windows/win-x64/publish/Tessella.exe `
  -E2E tests/Tessella.E2E/bin/Release/net10.0-windows/win-x64/publish/Tessella.E2E.exe `
  -Out <결과 폴더>
```

- 약 15~25분 걸린다. 그동안 Sandbox 창이 열려 있고 그 안에서 실제 마우스 끌기 테스트가 돈다 — **Sandbox 창을 최소화하거나 호스트에서 마우스를 쓰는 테스트를 같이 돌리지 않는다**
- Windows Sandbox 기능이 꺼져 있으면(`Containers-DisposableClientVM` InstallState ≠ 1) 멈춘다. 그때는 실제 데스크톱에서 같은 방법으로 한다(12절 「대체 방법」)
- `-Settle <초>`(기본 150): 첫 로그인 직후 Windows 가 하는 정리 작업이 끝나기를 기다리는 시간(12절 「Sandbox 잡음」)

## 하는 일 (Sandbox 안 `Run-TraceCheck.ps1`)

1. 기다림(Settle) → 기준 기록 → 30초 잡음 대조군
2. 프로세스별 기록(ETW) 시작 — Windows 내장 `logman` 으로 커널 레지스트리(값 쓰기·지우기, 키 만들기·지우기, 보안)와 커널 파일(만들기·쓰기·지우기·이름 바꾸기) 기록
3. 실행 1: 기본 설정으로 실행(기본 설정 파일·트레이 아이콘) → 자동 실행 켜기(작업 생성) → Windows 스냅 끄기 → 일시 정지·재개 → 설정 파일 열기(메모장) → 기본값 복원 → 흔적 제거 → 종료
4. 실행 2: 실제 화면 끌기 테스트 전체(`tests/Tessella.E2E`)
5. 실행 3: 마우스 버튼을 바꾼(왼손잡이) 상태로 구역·흡착 테스트 일부
6. 실행 4: 읽기 전용 폴더(공유 폴더)에서 직접 실행 — 파일이 생기지 않고 Windows 스냅 끄기가 켜지지 않아야 한다
7. 실행 5: 업데이트 확인을 켜고(`updateCheckEnabled: true` — 기본은 끔) 실행
8. 기록을 멈추고 전후 비교, 양성 대조군(일부러 남긴 레지스트리 키·파일이 잡히는지), ETW 를 `tracerpt` 로 풀어 Tessella 프로세스의 쓰기만 골라 적는다

## 결과 (`<결과 폴더>\result\`)

| 파일 | 내용 |
|---|---|
| `report.txt` | 요약 — 단계별 결과, 전후 비교 처음 60줄, ETW 판정 |
| `snap-noise.txt` / `snap-tessella.txt` / `snap-positive.txt` | 전후 비교 전체 목록(잡음 대조군 / Tessella 실행 구간 / 양성 대조군) |
| `etw-registry.txt` / `etw-file.txt` | Tessella 프로세스가 직접 쓴 레지스트리·파일 전체(횟수와 함께) |
| `e2e.txt` / `e2e-swap.txt` | 끌기 테스트 결과 |
| `tessella-log-update.txt` | 실행 5(업데이트 확인 켬)의 Tessella 로그 |

## 판정

- **ETW**: Tessella 프로세스의 파일 쓰기가 모두 exe 옆 `Tessella_*.*` 여야 한다. 레지스트리 쓰기는 없어야 한다(CFG-07 은 저장하지 않는 변경이라 레지스트리를 쓰지 않는다). `Tessella_log.txt` 쓰기가 보여야 측정이 동작한 것이다(양성 대조군)
- **전후 비교**: Tessella 구간에서 새로 생긴 항목을 잡음 대조군과 맞춰 본다. `docs/portable-design.md` 2절 예외 목록(트레이 아이콘 기록 등)과 자동 실행 작업(흔적 제거 뒤에는 없어야 함) 밖의 것이 있으면 결함이다. 다른 프로세스(탐색기·작업 스케줄러)가 Tessella 때문에 쓴 것은 ETW 에 안 보이므로 여기서 본다
- 판정 결과는 세션 기록(`docs/sessions/`)과 `docs/portable-design.md` 12절에 남긴다
