# Tessella.E2E — 실제 화면 끌기 테스트

사람 대신 마우스로 창을 끌어 Tessella 가 제대로 붙이는지 확인하는 도구다(개발 전용 — Tessella.exe 에 들어가지 않는다). 테스트 창을 띄우고, `SendInput` 으로 실제 끌기·오른쪽 버튼·키보드를 보낸 뒤 창 위치를 잰다.

```powershell
dotnet build tests/Tessella.E2E/Tessella.E2E.csproj
tests/Tessella.E2E/bin/Debug/net10.0-windows/Tessella.E2E.exe --tessella <Tessella.exe> [--work <작업 폴더>] [--only 이름,이름] [--list]
```

- **실행하는 동안 마우스·키보드를 건드리지 않는다.** 실제 커서가 움직인다
- `--tessella` 로 준 exe 가 있는 폴더의 파일을 작업 폴더로 복사해 `--instance-tag e2e` 로 띄운다(사용자가 쓰는 Tessella 와 단일 실행 잠금이 겹치지 않게). 설정은 `logLevel: debug`, 업데이트 확인 끔
- 모든 모니터에 최대화한 「배경」 창을 깔아 사용자의 다른 창이 붙을 후보로 끼어들지 않게 한다
- 결과는 화면과 `<작업 폴더>\e2e-result.txt`. 종료 코드 = 실패 수
- 다른 창 관리 도구(AquaSnap 등)가 켜져 있으면 결과가 섞인다 — 끄고 돌린다. AquaSnap 을 강제 종료하면 Windows 의 화면 끝 스냅이 로그아웃까지 꺼진 채로 남을 수 있다(`docs/plans/2026-12-15-p1-p4-implementation.md` 4절)

## 그 밖의 모드

| 옵션 | 하는 일 |
|---|---|
| `--experiments` | Tessella 없이 Windows 동작만 잰다(저장하지 않는 「창 맞춤 끄기」가 스냅을 멈추는지, Win+방향키 부작용) |
| `--attach <작업 폴더> --admin` | 이미 떠 있는 Tessella 에 붙어 관리자 권한 창 시나리오를 돈다. E2E 를 관리자 권한으로 돌려야 관리자 창을 끌 수 있다(SendInput 은 더 높은 권한 창에 막힌다) |
| `--swap` | 마우스 버튼을 바꾼(왼손잡이) 상태로 돈다. 저장하지 않는 변경이고 끝나면 되돌리지만 **Sandbox 에서만 쓴다** |

## 시나리오 (2026-12-15 기준 32개 + 실험 4개 + 관리자 1개)

자석 흡착(화면 가장자리·작업 표시줄·흡착 거리 밖·다른 창 모서리와 줄 맞춤·대각선·가려진 변·클릭만·Esc·크기 조절·배율 다른 모니터), 구역(오른쪽 버튼 1·2번·끔까지 순환·왼쪽 먼저 놓기·크기 고정 창·배율 다른 모니터·Windows 스냅을 이김), 대상 창(KoEnVue 같은 도구 창·키보드 이동·제외 앱), 설정 파일(즉시 반영·잘못된 파일), 앱별 구역 기억, 일시 정지, Windows 스냅 존중, 최대화 창 끌어 내리기, CFG-07(켜기·끄기·종료 복원·재실행·강제 종료·사용자가 다시 켬·다른 PC 기록), CFG-10. 목록은 `--list`.
