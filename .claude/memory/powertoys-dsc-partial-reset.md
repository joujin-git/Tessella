---
name: powertoys-dsc-partial-reset
description: "PowerToys.DSC.exe set 에 일부 항목만 넘기면 나머지(enabled 목록 등)가 기본값으로 돌아간다 — 항상 전체 설정을 넘기고, 떠 있는 PowerToys 는 다시 켜야 반영된다"
metadata:
  node_type: memory
  type: reference
  originSessionId: 22ead1c3-4331-4f4f-908b-21cf5dc3654c
  modified: 2026-12-17T03:44:33.322Z
---

`C:\Users\joujin\AppData\Local\PowerToys\PowerToys.DSC.exe set --module App --resource settings --input '{"settings":{...}}'` 는 넘긴 값을 지금 설정에 합치지 않고, 빠진 항목을 기본값으로 채워 settings.json 전체를 다시 쓴다. 2026-12-17 `{"startup":true,"run_elevated":true}` 만 넘겼더니 꺼 둔 기능 13개가 다시 켜졌다. `get` 결과나 백업한 settings.json 전체를 고쳐서 넘긴다. 파일만 바뀌고 떠 있는 PowerToys 는 다시 읽지 않는다 — 다시 켜야 한다.

`FancyZonesCLI.exe` 는 `editor-parameters.json`·`layout-templates.json` 이 있어야 동작한다(편집기를 한 번 열어야 생김). FancyZones 는 `custom-layouts.json`·`applied-layouts.json` 이 바뀌면 바로 다시 읽는다(로그 「Initialize layout」).

PowerToys 정상 종료 = 트레이 창(클래스 `PToyTrayIconWindow`)에 WM_CLOSE. 종료할 때 settings.json 을 덮어쓰지 않았다. PowerToys 가 관리자로 떠 있으면 일반 권한에서 보낸 메시지는 UIPI 에 막힌다.

**Why:** 일부만 넘겨도 될 것 같은 도구인데 조용히 다른 설정을 되돌린다. 반영 여부를 프로세스 목록으로 확인해서 잡았다([[verify-with-runtime-artifacts]]).

**How to apply:** PowerToys 설정을 스크립트로 바꿀 때는 전체 객체를 넘기고, 바꾼 뒤 settings.json 과 실행 중인 PowerToys.* 프로세스를 함께 확인한다. [[powertoys-settings-baseline]]
