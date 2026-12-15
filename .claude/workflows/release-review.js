export const meta = {
  name: 'release-review',
  description: '릴리즈 전 멀티관점 코드 리뷰 — correctness·보안·포터블 규칙·동시성을 병렬 검토 후 발견을 적대적 교차검증해 확정 결함만 종합',
  phases: [
    { title: 'Review', detail: '4개 차원 병렬 리뷰' },
    { title: 'Verify', detail: '발견을 적대적 교차검증' },
    { title: 'Build', detail: 'verifier 빌드·publish·테스트 게이트' },
    { title: 'Synthesize', detail: '확정 결함 + 빌드 종합' },
  ],
}

// 호출: Workflow({ name: 'release-review', args: { scope: 'PR-XX 변경' } })
const SCOPE = (args && args.scope) ? String(args.scope) : 'HEAD~1..HEAD 의 변경 (직전 커밋 — main 직커밋 정책이라 main..HEAD 는 보통 빔). 변경이 비면 결과 최상단에 "scope 비어있음 — 리뷰 미수행" 을 명시'

// 한 차원이 환각성으로 finding 을 과다 생성해도 verify fan-out 폭주를 막는 절대 상한 (동시 16 cap 과 별개)
const MAX_VERIFY = 25

const FINDINGS_SCHEMA = {
  type: 'object',
  properties: {
    findings: {
      type: 'array',
      items: {
        type: 'object',
        properties: {
          title: { type: 'string' },
          file: { type: 'string' },
          line: { type: 'string' },
          severity: { type: 'string', enum: ['critical', 'high', 'medium', 'low'] },
          description: { type: 'string' },
        },
        required: ['title', 'file', 'severity', 'description'],
      },
    },
  },
  required: ['findings'],
}

const VERDICT_SCHEMA = {
  type: 'object',
  properties: {
    real: { type: 'boolean' },
    reason: { type: 'string' },
  },
  required: ['real', 'reason'],
}

const BUILD_SCHEMA = {
  type: 'object',
  properties: {
    passed: { type: 'boolean' },
    debug: { type: 'string' },
    publish: { type: 'string' },
    test: { type: 'string' },
    issues: { type: 'array', items: { type: 'string' } },
  },
  required: ['passed'],
}

const DIMENSIONS = [
  {
    key: 'correctness',
    prompt: `Tessella (Windows 창 관리 앱 — 자석 흡착·구역 맞추기, C#/.NET 10 NativeAOT 단일 exe, 완전 포터블) 의 다음 범위를 correctness 관점에서 리뷰하라: ${SCOPE}.
로직 버그, off-by-one, null/빈값 처리 누락, 잘못된 분기, 리소스 누수(핸들/GDI/Direct2D/메모리), 예외 경로의 상태 일관성을 본다. 창 좌표는 DWMWA_EXTENDED_FRAME_BOUNDS 기준인지, Per-Monitor V2 DPI·멀티 모니터·음수 좌표에서 틈/겹침이 생기지 않는지도 본다.
각 발견에 file:line 과 근거를 명시. 추측이면 severity 를 낮게, 확실한 것만 critical/high.`,
  },
  {
    key: 'security',
    prompt: `Tessella 의 다음 범위를 보안 관점에서 리뷰하라: ${SCOPE}.
중점: Win32 P/Invoke 시그니처의 marshalling 안전성, app.manifest(uiAccess 금지·asInvoker), 「관리자 권한으로 실행」(CFG-11 — runas 자기 재실행·작업 스케줄러 가장 높은 권한·재실행 때 이전 프로세스 종료 대기) 경로, 다른 프로세스 창을 다루는 신뢰 경계(UIPI — 관리자 창은 감지해 건너뛰기), 설정 JSON·CLI 인자·단일 인스턴스 인자 전달의 입력 검증, DLL 인젝션·in-context 훅 금지(포터블 규칙 5).
각 발견에 file:line 과 근거. 확실한 것만 high 이상.`,
  },
  {
    key: 'invariant',
    agentType: 'reviewer',
    prompt: `Tessella 의 포터블 절대 규칙 1~6 과 구현 원칙(CLAUDE.md 가 정본)을 전수 점검하라. 위반을 finding 으로 보고(없으면 빈 배열).
범위: ${SCOPE}. 너의 §0 대로 CLAUDE.md 를 새로 Read 하고 §1 점검표의 grep 을 전수 실행한 뒤, 매치마다 맥락을 읽어 위반 여부를 판정하라(매치 = 위반 아님 — 사용자가 켠 옵션의 예외 등은 규칙 4 가 허용). 각 위반에 grep 명령과 매치 위치를 file:line 으로.
추가 — 릴리즈 리스크 2건을 명시 점검: (1) 버전 일관성 — csproj 버전·최신 git 태그·CHANGELOG(있으면) 최상단이 일치하는지, (2) 원복 — Windows 스냅 끄기(CFG-07)처럼 시스템 설정을 바꾸는 호출 앞에 Tessella_state.json 이전 값 기록(PC·사용자별)이 있고 정상 종료·강제 종료 뒤 재실행 시 원복 경로가 있는지, 시스템 옵션(CFG-07·08·11)이 켠 PC·사용자에서만 적용되는지(규칙 4), 다른 프로세스 창 상태를 바꾸는 호출(SetWindowPos 의 topmost, SetLayeredWindowAttributes, SetParent, ShowWindow 숨기기 등)이 새로 생겼다면 그 앞에 Tessella_journal.json 기록이 있는지(규칙 6).`,
  },
  {
    key: 'concurrency',
    prompt: `Tessella 의 다음 범위를 동시성/레이스 관점에서 리뷰하라: ${SCOPE}.
Tessella 는 LL 마우스 훅 콜백(끄는 동안에만 걸고 푸는 경로 포함) → 큐 → 처리 스레드, WinEvent 콜백, UI 메시지 루프(오버레이·트레이)로 이루어진다. LL 훅 콜백 안의 무거운 처리(즉시 반환 원칙 위반), 큐 경합, 공유 상태 접근(lock/volatile 누락), 설정 핫 리로드와 사용 사이의 경합, WndProc 재진입, 타임아웃 없는 SendMessage 로 응답 없는 창에 막히는 경로, Tessella_state.json 쓰기 경합을 본다.
각 발견에 file:line 과 재현 시나리오. 확실한 것만 high 이상.`,
  },
]

phase('Review')
const results = await pipeline(
  DIMENSIONS,
  (d) => agent(d.prompt, { label: `review:${d.key}`, phase: 'Review', agentType: d.agentType, schema: FINDINGS_SCHEMA }),
  (review, d) => {
    phase('Verify')
    // review null(차원 에이전트 실패)과 findings:[](정상 0건) 구분 — null 흡수하면 그 차원이
    // '발견 0'으로 묻혀 커버리지 구멍이 로그에도 안 남는다(거짓 클린).
    if (!review) { log(`⚠ ${d.key} 차원 실패 (리뷰 에이전트 null) — 이 차원 커버리지 누락`); return [{ dimension: d.key, degraded: true }] }
    return parallel((review.findings || []).slice(0, MAX_VERIFY).map((f) => () =>
      agent(
        `다음 코드 리뷰 발견이 실재하는 결함인지 적대적으로 검증하라. 반증을 적극 시도하고, 불확실하면 real=false.
차원: ${d.key}
발견: ${JSON.stringify(f)}
해당 파일을 직접 읽어 확인하라.`,
        { label: `verify:${d.key}`, phase: 'Verify', schema: VERDICT_SCHEMA }
      ).then((v) => ({ ...f, dimension: d.key, verdict: v }))
    ))
  }
)

phase('Build')
// 릴리즈 게이트 — 코드 리뷰만으론 '실제로 빌드·publish 되는가'를 못 봄. verifier 노드로 빌드 검증 포함.
const build = await agent(
  `Tessella 릴리즈 빌드 게이트. 순서대로 실행하고 결과 보고:
1. dotnet build (debug) — 경고/에러 수
2. dotnet publish -c Release -r win-x64 (NativeAOT) — 경고/에러, 산출물 크기, publish 폴더에 exe 하나만 있는지
3. tests/ 아래 *.Tests.csproj 가 있으면 그 경로를 명시해 dotnet test — 통과/실패 수 (bare dotnet test 금지). 없으면 test 는 해당없음
셋 다 성공+경고0 이면 passed=true. 하나라도 실패/경고면 passed=false 와 issues 에 사유.`,
  { label: 'build-gate', phase: 'Build', agentType: 'verifier', schema: BUILD_SCHEMA }
)

phase('Synthesize')
const all = results.flat().filter(Boolean)
const degradedDimensions = all.filter((f) => f.degraded).map((f) => f.dimension)
const realFindings = all.filter((f) => !f.degraded)
const confirmed = realFindings.filter((f) => f.verdict && f.verdict.real)
const sevRank = { critical: 0, high: 1, medium: 2, low: 3 }
confirmed.sort((a, b) => (sevRank[a.severity] ?? 9) - (sevRank[b.severity] ?? 9))
log(`리뷰 ${realFindings.length}건 발견 → 적대적 검증 후 ${confirmed.length}건 확정. 빌드 게이트: ${build && build.passed ? 'PASS' : 'FAIL'}${degradedDimensions.length ? ` ⚠ 실패 차원: ${degradedDimensions.join(',')}` : ''}`)
return {
  scope: SCOPE,
  build,
  degradedDimensions,
  confirmedCount: confirmed.length,
  totalFindings: realFindings.length,
  confirmed,
  dismissed: realFindings
    .filter((f) => !(f.verdict && f.verdict.real))
    .map((f) => ({ title: f.title, dimension: f.dimension, reason: f.verdict && f.verdict.reason })),
}
