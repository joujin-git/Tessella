# SessionEnd — 커밋하지 않고 끝난 작업을 wip 커밋으로 남겨 GitHub 에 올린다(다른 장비에서 이어받기).
. "$PSScriptRoot\lib\_common.ps1"

# 같은 폴더에서 열려 있을 수 있는 다른 세션. 앱이 닫은 세션은 <id>.desktop-released.json 이 남는다.
# 대화형은 사용자를 기다리며 쉴 수 있어 7일, 비대화형(claude -p)은 10분 안에 기록이 있으면 열려 있다고 본다.
# 잘못 봐도 커밋이 좁아질 뿐 변경은 디스크에 남는다 — 남의 작업을 올리는 것보다 안전하다.
function Get-OtherSessions([string]$TranscriptPath) {
    $own = [System.IO.Path]::GetFullPath($TranscriptPath)
    foreach ($f in Get-ChildItem (Split-Path $own) -Filter '*.jsonl' -File) {
        if ($f.FullName -eq $own) { continue }
        if (Test-Path (Join-Path $f.DirectoryName "$($f.BaseName).desktop-released.json")) { continue }
        $headless = (Get-Content $f.FullName -TotalCount 40 -Encoding utf8) -match '"entrypoint"\s*:\s*"sdk'
        $minutes = if ($headless) { 10 } else { 7 * 24 * 60 }
        if (((Get-Date) - $f.LastWriteTime).TotalMinutes -le $minutes) { $f.BaseName }
    }
}

# 이 세션과 그 서브에이전트가 Edit/Write 로 고친 파일(저장소 기준 경로). 셸로 고친 것은 기록으로 알 수 없어 빠진다.
function Get-EditedFiles([string]$TranscriptPath) {
    $subagents = Join-Path (Split-Path $TranscriptPath) ([System.IO.Path]::GetFileNameWithoutExtension($TranscriptPath))
    $logs = @($TranscriptPath) + @(Get-ChildItem $subagents -Filter '*.jsonl' -File -Recurse -ErrorAction SilentlyContinue | ForEach-Object FullName)
    $prefix = $Root.TrimEnd('\') + '\'
    foreach ($log in $logs) {
        foreach ($line in [System.IO.File]::ReadLines($log)) {
            if ($line -notmatch '"name"\s*:\s*"(Edit|Write|MultiEdit|NotebookEdit)"') { continue }
            try { $blocks = ($line | ConvertFrom-Json -Depth 64).message.content } catch { continue }
            foreach ($block in $blocks) {
                $path = if ($block.type -eq 'tool_use') { $block.input.file_path ?? $block.input.notebook_path }
                if (-not $path) { continue }
                $full = [System.IO.Path]::GetFullPath($path)
                if ($full.StartsWith($prefix, 'OrdinalIgnoreCase')) { $full.Substring($prefix.Length).Replace('\', '/') }
            }
        }
    }
}

# worktree 세션의 hook 도 본 폴더에서 돈다. 본 폴더의 변경은 그 세션 것이 아니다(worktree 의 작업은 그 폴더에 남는다).
function Test-WorktreeSession([string]$Cwd) {
    if (-not $Cwd) { return $false }
    $top, $common = git -C $Cwd rev-parse --path-format=absolute --show-toplevel --git-common-dir 2>$null
    if (-not $common) { return $false }
    return [System.IO.Path]::GetFullPath($top) -ne $Root -and [System.IO.Path]::GetFullPath($common) -eq (Join-Path $Root '.git')
}

Invoke-Hook 'SessionEnd' {
    param($payload)
    $decision = 'clean'; $others = @(); $left = @()
    $dirty = @(git -C $Root -c core.quotepath=false status --porcelain --untracked-files=all | ForEach-Object { ($_.Substring(3) -split ' -> ')[-1].Trim('"') })
    $unfinished = Get-UnfinishedGitWork
    if (Test-WorktreeSession $payload.cwd) { $decision = 'worktree-session' }
    elseif ($dirty -and $unfinished) {
        $decision = 'left-unfinished-git-work'; $left = $dirty
        Write-HookError 'SessionEnd' "끝나지 않은 git 작업($unfinished)이 있어 커밋하지 않았다. 변경은 디스크에 남아 있다."
    }
    elseif ($dirty) {
        $message = "wip: session $(Get-Date -Format 'yyyy-MM-dd HH:mm') — session end ($($payload.reason))"
        $others = @(Get-OtherSessions $payload.transcript_path)
        if (-not $others) {
            git -C $Root add -A *> $null
            git -C $Root commit -qm $message *> $null
            $decision = if ($LASTEXITCODE -eq 0) { 'committed-all' } else { 'commit-failed' }
        }
        else {
            $edited = @(Get-EditedFiles $payload.transcript_path)
            $own = @($dirty | Where-Object { $_ -in $edited })
            $left = @($dirty | Where-Object { $_ -notin $edited })
            $decision = 'left-for-other-session'
            if ($own) {
                git -C $Root add -- @own *> $null
                git -C $Root commit -qm "$message, own files only" -- @own *> $null
                $decision = if ($LASTEXITCODE -eq 0) { 'committed-own-only' } else { 'commit-failed' }
            }
        }
        if ($decision -eq 'commit-failed') { Write-HookError 'SessionEnd' 'wip 커밋 실패 — 변경은 디스크에 남아 있다. git var GIT_AUTHOR_IDENT 로 작성자 설정을 확인할 것.' }
    }
    $failure = Push-Commits
    if ($failure) { Write-HookError 'SessionEnd' $failure }

    # 「커밋 안 됨」이 다른 세션 보호 때문인지 hook 이 안 돈 것인지 가르는 흔적
    [ordered]@{ at = (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'); reason = $payload.reason; decision = $decision; others = $others; left = $left } |
        ConvertTo-Json -Compress | Set-Content (Join-Path $StateDir 'session-end-last.json') -Encoding utf8
}
