---
name: verify
description: Tessella 빌드·테스트 검증 — debug 빌드, Release(NativeAOT) publish, 단위 테스트를 모두 돌린다. .cs·.csproj·app.manifest 를 바꾼 뒤 커밋하기 전에 쓴다.
allowed-tools: Bash(dotnet *), Bash(ls *), Read, Glob, Grep
---

셋 다 돌린다. 하나만 하면 release exe 가 낡은 채로 남는다.

```bash
dotnet build Tessella.slnx -v q -nologo
dotnet publish src/Tessella/Tessella.csproj -c Release -r win-x64 -v q -nologo   # 1~3분
dotnet test tests/Tessella.Tests/Tessella.Tests.csproj -v q -nologo              # csproj 경로를 빼면 엉뚱한 프로젝트를 잡는다
ls -l src/Tessella/bin/Release/net10.0-windows/win-x64/publish
```

통과 기준:
- 오류·경고 0건. AOT·트리밍 경고(IL2xxx·IL3xxx)도 실패로 본다
- 테스트가 1개 이상 실제로 돌아 모두 통과
- publish 폴더에 `Tessella.exe` 와 `.pdb` 말고 실행에 필요한 파일이 없다(단일 exe)

`spikes/`·`tools/` 는 솔루션 밖이다 — 거기를 바꿨을 때만 그 csproj 를 따로 빌드한다.

`Tessella.exe` 는 실행하지 않는다. 전역 마우스 훅을 걸고 트레이에 상주해 사용자의 입력을 방해한다. 실제 동작은 다음으로 확인하고, 이번 변경이 영향을 주는 것만 보고에 적는다:
- 끌기·구역·강제 종료 후 원복 → `tests/Tessella.E2E`(실제 커서를 움직이므로 사용자에게 먼저 알린다)
- 포터블 흔적 → `tools/TraceCheck`(Windows Sandbox, 15~25분)
- 터치·펜, UAC 거부, 미리보기 모양, 멀티 모니터·혼합 DPI → 사람
