# SPDX-License-Identifier: GPL-3.0-or-later
#
# 흔적 검사 — 호스트에서 실행한다(PowerShell 7). Windows Sandbox 를 켜고 Tessella 와 테스트 도구를 넣어
# Run-TraceCheck.ps1(Sandbox 안)을 돌린 뒤 결과를 가져온다. 방법과 판정은 docs/portable-design.md 12절, 사용법은 README.md.
#
#   pwsh tools/TraceCheck/Invoke-TraceCheck.ps1 -Tessella <publish 한 Tessella.exe> -E2E <publish 한 Tessella.E2E.exe> -Out <결과 폴더>
#
# Sandbox 창이 열려 있는 동안 실제 마우스 입력(테스트 도구)이 Sandbox 안에서 돈다 — 끝날 때까지 Sandbox 창을 최소화하지 않는다.

param(
    [Parameter(Mandatory)] [string]$Tessella,
    [Parameter(Mandatory)] [string]$E2E,
    [Parameter(Mandatory)] [string]$Out,
    [int]$Settle = 150,
    [int]$TimeoutMinutes = 40
)
$ErrorActionPreference = 'Stop'

$Out = [IO.Path]::GetFullPath($Out)
$stage = Join-Path $Out 'stage'
foreach ($d in @($Out, "$stage\app", "$stage\e2e", "$Out\result")) { New-Item -ItemType Directory -Force $d | Out-Null }
Get-ChildItem "$Out\result" -File -ErrorAction SilentlyContinue | Remove-Item -Force
Copy-Item $Tessella "$stage\app\Tessella.exe" -Force
Copy-Item $E2E "$stage\e2e\Tessella.E2E.exe" -Force

$state = (Get-CimInstance Win32_OptionalFeature -Filter "Name='Containers-DisposableClientVM'").InstallState
if ($state -ne 1) { throw "Windows Sandbox is not enabled (InstallState=$state) — use the real-desktop method (docs/portable-design.md section 12)" }

$id = ((wsb start --raw) | ConvertFrom-Json).Id
Write-Host "sandbox $id started"
try {
    wsb share --id $id -f "$stage\app" -s 'C:\T\app' | Out-Null
    wsb share --id $id -f "$stage\e2e" -s 'C:\T\e2e' | Out-Null
    wsb share --id $id -f $PSScriptRoot -s 'C:\T\scripts' | Out-Null
    wsb share --id $id -f "$Out\result" -s 'C:\T\out' -w | Out-Null
    # 창을 띄워야 사용자 로그온이 생긴다(없으면 ExistingLogin 이 0x80070520 으로 실패). 창이 열린 동안 돌아오지 않으므로 따로 띄운다.
    $connect = Start-Process wsb -ArgumentList 'connect', '--id', $id -PassThru
    $ok = $false
    for ($i = 0; $i -lt 30 -and -not $ok; $i++) {
        Start-Sleep -Seconds 5
        $r = wsb exec --id $id -r ExistingLogin -c 'cmd.exe /c exit 0' 2>&1
        $ok = ($LASTEXITCODE -eq 0)
    }
    if (-not $ok) { throw "no user session in the sandbox: $r" }
    Write-Host "user session ready; running the check (settle $Settle s)"
    wsb exec --id $id -r ExistingLogin -c "powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:\T\scripts\Run-TraceCheck.ps1 -Settle $Settle" | Out-Null

    $deadline = (Get-Date).AddMinutes($TimeoutMinutes)
    while (-not (Test-Path "$Out\result\DONE")) {
        if ((Get-Date) -gt $deadline) { throw "timed out waiting for the sandbox run" }
        Start-Sleep -Seconds 10
    }
    Write-Host "done — $Out\result\report.txt"
}
finally {
    wsb stop --id $id 2>&1 | Out-Null
    if ($connect -and -not $connect.HasExited) { $connect.Kill() }
}
Get-Content "$Out\result\report.txt"
