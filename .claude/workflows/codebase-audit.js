export const meta = {
  name: 'codebase-audit',
  description: '전체 코드베이스 감사 — 모듈을 병렬 전수 점검 후 포터블 규칙 게이트로 교차검증하고 AUDIT 문서용으로 종합',
  phases: [
    { title: 'Scope', detail: '감사 대상 모듈 목록 수집' },
    { title: 'Audit', detail: '모듈별 병렬 점검' },
    { title: 'Gate', detail: '포터블 규칙 1~6 전수 게이트' },
    { title: 'Synthesize', detail: 'AUDIT 문서용 종합' },
  ],
}

const FILES_SCHEMA = {
  type: 'object',
  properties: { modules: { type: 'array', items: { type: 'string' } } },
  required: ['modules'],
}

const ISSUES_SCHEMA = {
  type: 'object',
  properties: {
    issues: {
      type: 'array',
      items: {
        type: 'object',
        properties: {
          title: { type: 'string' },
          file: { type: 'string' },
          line: { type: 'string' },
          category: { type: 'string', enum: ['bug', 'race', 'robustness', 'duplication', 'magic-number', 'naming', 'dead-code', 'perf', 'doc-drift'] },
          severity: { type: 'string', enum: ['high', 'medium', 'low'] },
          suggestion: { type: 'string' },
        },
        required: ['title', 'file', 'category', 'severity'],
      },
    },
  },
  required: ['issues'],
}

// LLM 출력이라 모듈 수가 무경계 — release-review MAX_VERIFY 와 동형의 절대 상한(런어웨이 방지).
const MAX_MODULES = 24

phase('Scope')
const scoped = await agent(
  `Tessella 코드베이스에서 감사 대상 모듈/파일 목록을 만들어라. 저장소의 .cs 파일(bin/·obj/·tests/·spikes/·tools/·.claude/ 제외 — spikes 는 결정용 실험 코드, tools 는 앱 빌드에 들어가지 않는 개발 도구)을 응집도 있는 단위(파일 또는 하위폴더)로 그룹화해 최대 ${MAX_MODULES}개 모듈 경로를 반환(초과 시 응집도 높은 단위로 병합). 엔트리포인트(Program*.cs)도 포함.`,
  { label: 'scope', phase: 'Scope', agentType: 'explorer', schema: FILES_SCHEMA }
)
// null(Scope 에이전트 실패/schema 위반)과 빈 결과(정상 0개)를 구분 — null 을 []로 흡수하면 'modules 0개'로
// 조용히 진행해 Audit/Gate 가 빈 입력으로 돌고 '이슈 0건'을 거짓 클린으로 반환한다.
if (!scoped || !scoped.modules) {
  log('Scope 실패 — 감사 미수행 (Scope 에이전트 null)')
  return { error: 'Scope 단계 실패 — 감사 대상 모듈을 못 얻음. 재시도 필요(거짓 클린 아님)', moduleCount: 0, totalIssues: 0, bySeverity: { high: [], medium: [], low: [] } }
}
const modules = scoped.modules.slice(0, MAX_MODULES)
log(`감사 대상 ${modules.length}개 모듈${scoped.modules.length > MAX_MODULES ? ` (${scoped.modules.length}개 중 상위 ${MAX_MODULES})` : ''}`)

phase('Audit')
const audited = await pipeline(
  modules,
  (m) => agent(
    `Tessella 의 다음 모듈을 정독 감사하라: ${m}.
버그·레이스·견고성·중복 구현·매직넘버·명명·죽은 코드·성능·문서 drift(docs/features.md 기능 ID 와 동작 일치) 를 본다. 각 issue 에 file:line·근거·수정 제안.
포터블 규칙(CLAUDE.md 1~6): exe 옆 Tessella_*.* 파일만 사용(하위 폴더 없음, 폴더 밖은 opt-in 자동 실행용 작업 스케줄러 작업뿐, 트레이 풍선 알림 금지), AppData·레지스트리·작업 스케줄러 쓰기 금지(사용자 opt-in 예외는 원복 경로 필수), 서비스·드라이버·DLL 인젝션 금지(out-of-context WinEvent·LL 훅만), 다른 프로세스 창 변경 전 journal 기록. 구현 원칙: LL 훅 콜백 즉시 반환, DPI·프레임 보정, WM_NCHITTEST 는 SendMessageTimeout, UIPI 창 건너뛰기, 가려진 창(다른 가상 데스크톱) 제외·비공개 가상 데스크톱 COM 미사용.`,
    { label: `audit:${m}`, phase: 'Audit', schema: ISSUES_SCHEMA }
  )
)

phase('Gate')
const gate = await agent(
  `Tessella 의 포터블 절대 규칙 1~6 과 구현 원칙을 전수 검증하라. CLAUDE.md 를 새로 Read 하고 너의 §1 점검표 grep 을 모두 실행한 뒤 매치마다 맥락으로 위반 여부를 판정해 issue 로 보고(없으면 빈 배열). 각 위반에 grep 명령·매치 위치를 file:line 으로.`,
  { label: 'gate:portable-rules', phase: 'Gate', agentType: 'reviewer', schema: ISSUES_SCHEMA }
)

phase('Synthesize')
// null(에이전트 실패)과 빈 결과(정상 0건)를 구분 — 실패 노드 수를 결과에 실어 '0건=깨끗 vs 실패해서 0건' 판별.
const okAudits = audited.filter(Boolean)
const auditsFailed = audited.length - okAudits.length
const gateFailed = gate ? 0 : 1
const allIssues = [
  ...okAudits.flatMap((r) => r.issues || []),
  ...((gate && gate.issues) || []),
]
const bySeverity = { high: [], medium: [], low: [] }
for (const i of allIssues) { (bySeverity[i.severity] || bySeverity.low).push(i) }
log(`총 ${allIssues.length}건 (high ${bySeverity.high.length} / medium ${bySeverity.medium.length} / low ${bySeverity.low.length})${auditsFailed || gateFailed ? ` ⚠ 실패 노드 audit ${auditsFailed}/gate ${gateFailed}` : ''}`)
return {
  moduleCount: modules.length,
  agentsFailed: auditsFailed + gateFailed,
  totalIssues: allIssues.length,
  bySeverity,
  note: 'docs/audits/AUDIT-<날짜>-codebase-review.md 형식으로 기록 권장 — 날짜 스탬프는 메인 세션이 처리. agentsFailed>0 이면 그만큼 커버리지 누락(0건이 깨끗을 보장 안 함).',
}
