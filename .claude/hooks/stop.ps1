# Stop(턴이 끝날 때) — 커밋을 GitHub 에 올리고, 이 PC 에만 남는 턴 기록을 한 줄 쓴다.
. "$PSScriptRoot\lib\_common.ps1"

Invoke-Hook 'Stop' {
    param($payload)

    # 턴 기록은 /wrap-up 없이 끝난 세션을 /pickup 이 이어받을 때 쓴다. C: 의 대화 기록은 초기화로 사라질 수 있다.
    # docs/sessions 에 쓰지 않는다 — 저장소가 공개이고, 추적 파일이 늘 미커밋이면 GitHub 에서 받을 때 겹친다.
    $text = [string]$payload.last_assistant_message
    if ($text) { Add-StateLine 'turns.log' $text.Substring(0, [Math]::Min(300, $text.Length)) 200 }

    # 실패는 같은 커밋에 대해 한 번만 알린다 — Stop 의 additionalContext 는 Claude 를 다시 깨운다.
    $mark = Join-Path $StateDir 'push-failed'
    $failure = Push-Commits
    if (-not $failure) { Remove-Item $mark -ErrorAction SilentlyContinue; return }
    $head = git -C $Root rev-parse HEAD
    if ($payload.stop_hook_active -or (Get-Content $mark -ErrorAction SilentlyContinue) -eq $head) { return }
    Set-Content $mark $head
    Write-HookContext 'Stop' "$failure`nGitHub 에 새 커밋이 있어 거부된 것인지는 .claude/skills/pickup/scripts/sync.ps1 로 확인할 수 있다."
}
