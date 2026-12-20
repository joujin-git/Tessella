# hook 공통 함수
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false   # git 실패는 $LASTEXITCODE 로 직접 본다
$OutputEncoding = [Console]::OutputEncoding = [Console]::InputEncoding = [System.Text.UTF8Encoding]::new($false)
$env:GIT_TERMINAL_PROMPT = '0'                      # 로그인 창을 띄우고 기다리지 않는다
$env:GCM_INTERACTIVE = 'never'

$Root = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
$StateDir = Join-Path $Root '.claude\state'         # git 추적 안 함 — 이 PC 에만 남는다
[void][System.IO.Directory]::CreateDirectory($StateDir)

function Add-StateLine([string]$File, [string]$Text, [int]$Keep) {
    $path = Join-Path $StateDir $File
    $line = "[$(Get-Date -Format 'yyyy-MM-dd HH:mm')] $(($Text -replace '\s+', ' ').Trim())"
    @(@(Get-Content $path -Encoding utf8 -ErrorAction SilentlyContinue) + $line | Select-Object -Last $Keep) | Set-Content $path -Encoding utf8
}

function Write-HookError([string]$Hook, [string]$Message) { Add-StateLine 'hook-errors.log' "$Hook :: $Message" 50 }

# hook 본문을 실행한다. 실패해도 Claude 작업은 막지 않고 hook-errors.log 에 남긴다(다음 세션 시작 때 보인다).
function Invoke-Hook([string]$Name, [scriptblock]$Body) {
    try { & $Body ([Console]::In.ReadToEnd() | ConvertFrom-Json) }
    catch { Write-HookError $Name "$($_.Exception.Message) (줄 $($_.InvocationInfo.ScriptLineNumber))" }
    exit 0
}

function Write-HookContext([string]$EventName, [string]$Text) {
    @{ hookSpecificOutput = @{ hookEventName = $EventName; additionalContext = $Text } } | ConvertTo-Json -Compress
}

# 병합·리베이스 도중이거나 충돌이 남았거나 브랜치 밖이면 그 상태의 이름을, 아니면 아무것도 돌려주지 않는다.
# 이때 커밋·푸시하면 충돌 표시(<<<<<<<)가 든 파일이 GitHub 에 올라가거나, 작업이 어느 브랜치에도 남지 않는다.
function Get-UnfinishedGitWork {
    $gitDir = git -C $Root rev-parse --absolute-git-dir
    foreach ($m in 'MERGE_HEAD', 'rebase-merge', 'rebase-apply', 'CHERRY_PICK_HEAD', 'REVERT_HEAD') {
        if (Test-Path -LiteralPath (Join-Path $gitDir $m)) { return $m }
    }
    if (git -C $Root ls-files --unmerged) { return '풀지 않은 충돌' }   # stash pop 충돌은 위 파일을 남기지 않는다
    git -C $Root symbolic-ref --quiet HEAD *> $null
    if ($LASTEXITCODE -ne 0) { return 'detached HEAD' }
}

# 올리지 않은 커밋을 GitHub 에 올린다. 실패하면 이유를, 올릴 것이 없거나 성공하면 아무것도 돌려주지 않는다.
function Push-Commits {
    if (Get-UnfinishedGitWork) { return }
    $count = git -C $Root rev-list --count '@{u}..HEAD' 2>$null
    if ($LASTEXITCODE -ne 0) { $count = git -C $Root rev-list --count HEAD --not --remotes 2>$null }   # 연결된 GitHub 브랜치가 없을 때
    if (-not [int]$count) { return }
    $out = git -C $Root push 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) { "커밋 $count 개를 GitHub 에 올리지 못했다 — $($out.Trim())" }
}
