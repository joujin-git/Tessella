---
paths:
  - "src/**"
  - "tests/**"
  - "spikes/**"
  - "tools/**"
  - ".claude/**"
  - "**/*.csproj"
  - "Directory.Build.*"
  - "NuGet.config"
---

# 같은 커밋에서 함께 고칠 문서

| 바꾼 것 | 문서 |
|---|---|
| 기능 동작·설정 키 (`src/Tessella/App/`) | `docs/features.md` 의 해당 기능 ID, 단계 완료 기준이면 `docs/roadmap.md` |
| Windows 기반 — 훅·DPI·창 열거 (`src/Tessella/Core/`), 시스템 설정을 바꾸는 옵션 (`src/Tessella/App/SystemOptions/`) | `docs/portable-design.md` 해당 절, 동작이 바뀌면 `docs/features.md` |
| 마우스 조작 | `docs/features.md` 4절 |
| 사용자가 알아챌 변경 | `CHANGELOG.md` |
| `*.csproj`·`Directory.Build.*`·`NuGet.config` | `CLAUDE.md` 「기술 스택」「빌드」, `docs/portable-design.md` 11절. 패키지를 넣거나 빼면 `/security-review` |
| `app.manifest` | `docs/portable-design.md` 4절·6절. 권한 수준을 바꾸면 `/security-review` |
| `tests/` | `docs/portable-design.md` 12절 |
| `spikes/`·`tools/` | 그 폴더의 `README.md`. 결정이 바뀌면 `docs/portable-design.md` 11절 |
| `.claude/` | `docs/harness.md` |
