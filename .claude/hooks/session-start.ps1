# SessionStart — Claude 가 스스로 알 수 없는 것만 알린다. git 상태와 최근 커밋은 Claude Code 가 이미 넣어 준다.
. "$PSScriptRoot\lib\_common.ps1"

Invoke-Hook 'SessionStart' {
    param($payload)
    $lines = [System.Collections.Generic.List[string]]::new()

    foreach ($f in Get-ChildItem (Join-Path $Root 'docs\sessions') -Filter '20??-??-??.md' -File -ErrorAction SilentlyContinue | Sort-Object Name -Descending) {
        $last = Select-String -Path $f.FullName -Pattern '^## (\[[^\]]+\] 세션 정리.*)' -Encoding utf8 | Select-Object -Last 1
        if (-not $last) { continue }
        $lines.Add("마지막 세션 정리: docs/sessions/$($f.Name) 「$($last.Matches[0].Groups[1].Value)」. 사용자가 /pickup 을 부르면 GitHub 와 로컬을 맞춘 뒤 이 작업을 이어받는다.")
        break
    }

    $ahead = git -C $Root rev-list --count '@{u}..HEAD' 2>$null
    if ($LASTEXITCODE -eq 0 -and [int]$ahead) { $lines.Add("GitHub 에 올리지 않은 커밋이 $ahead 개 있다. 턴이 끝날 때 Stop hook 이 올린다.") }

    # 폴더를 신뢰하기 전에 열린 세션은 autoMemoryDirectory 가 무시돼 메모가 C: 기본 위치에 쌓인다. C: 는 수시로 초기화된다.
    if ($payload.transcript_path) {
        $stray = @(Get-ChildItem (Join-Path (Split-Path $payload.transcript_path) 'memory') -Filter '*.md' -File -ErrorAction SilentlyContinue | Where-Object {
                $tracked = Get-Item (Join-Path $Root ".claude\memory\$($_.Name)") -ErrorAction SilentlyContinue
                -not $tracked -or $_.LastWriteTimeUtc -gt $tracked.LastWriteTimeUtc
            })
        if ($stray) { $lines.Add("저장소 밖 메모리 폴더($($stray[0].DirectoryName))에 .claude/memory 에 없거나 더 새로운 메모가 있다: $($stray.Name -join ', '). C: 가 초기화되면 사라진다.") }
    }

    $since = (Get-Date).AddDays(-3).ToString('yyyy-MM-dd HH:mm')
    $errors = @(Get-Content (Join-Path $StateDir 'hook-errors.log') -Encoding utf8 -ErrorAction SilentlyContinue | Where-Object { $_.Length -gt 18 -and $_.Substring(1, 16) -gt $since })
    if ($errors) { $lines.Add("최근 3일 hook 오류(.claude/state/hook-errors.log):`n" + (($errors | Select-Object -Last 3) -join "`n")) }

    if ($lines.Count) { Write-HookContext 'SessionStart' ($lines -join "`n") }
}
