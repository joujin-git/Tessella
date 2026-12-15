# SPDX-License-Identifier: GPL-3.0-or-later
#
# Spike (2026-12-15): can a before/after trace check run inside Windows Sandbox on this PC?
# Runs INSIDE the Sandbox (Windows PowerShell 5.1). Kept ASCII-only because PowerShell 5.1 reads
# BOM-less UTF-8 as the ANSI code page. Host-side steps (wsb start/share/connect/exec/stop) and
# results: spikes/README.md "SandboxTrace". Expects C:\T\app (exe, read-only share),
# C:\T\out (writable share). Writes only C:\T\out\report.txt and C:\T\out\DONE.

$ErrorActionPreference = 'Continue'
$out = 'C:\T\out'
$log = Join-Path $out 'report.txt'
function Log([string]$s) { Add-Content -LiteralPath $log -Value $s -Encoding UTF8 }

$fileRoots = @(
    $env:APPDATA,
    $env:LOCALAPPDATA,
    (Join-Path (Split-Path $env:LOCALAPPDATA -Parent) 'LocalLow'),
    $env:ProgramData,
    'C:\Windows\System32\Tasks',
    'C:\T\app'
)

function Walk-Key([Microsoft.Win32.RegistryKey]$k, $h) {
    $h["R`t$($k.Name)\"] = '(key)'
    foreach ($n in $k.GetValueNames()) {
        try {
            $v = $k.GetValue($n, $null, 'DoNotExpandEnvironmentNames')
            if ($v -is [byte[]]) { $v = [BitConverter]::ToString($v) } elseif ($v -is [array]) { $v = $v -join '|' }
            $h["R`t$($k.Name)\$n"] = [string]$v
        } catch { }
    }
    foreach ($s in $k.GetSubKeyNames()) {
        $c = $null
        try { $c = $k.OpenSubKey($s, $false) } catch { }
        if ($c) { Walk-Key $c $h; $c.Close() }
    }
}

function Get-Snap {
    $h = @{}
    Walk-Key ([Microsoft.Win32.Registry]::CurrentUser) $h
    $sw = [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey('SOFTWARE', $false)
    Walk-Key $sw $h; $sw.Close()
    foreach ($r in $fileRoots) {
        if (-not (Test-Path -LiteralPath $r)) { continue }
        foreach ($f in Get-ChildItem -LiteralPath $r -Recurse -Force -ErrorAction SilentlyContinue) {
            if ($f.PSIsContainer) { $h["D`t$($f.FullName)"] = '(dir)' }
            else { $h["F`t$($f.FullName)"] = "$($f.Length)|$($f.LastWriteTimeUtc.Ticks)" }
        }
    }
    return $h
}

function Compare-Snap($a, $b, [string]$title) {
    $add = New-Object System.Collections.Generic.List[string]
    $chg = New-Object System.Collections.Generic.List[string]
    $del = New-Object System.Collections.Generic.List[string]
    foreach ($k in $b.Keys) {
        if (-not $a.ContainsKey($k)) { $add.Add($k) }
        elseif ($a[$k] -ne $b[$k]) { $chg.Add($k) }
    }
    foreach ($k in $a.Keys) { if (-not $b.ContainsKey($k)) { $del.Add($k) } }
    Log "== $title : new $($add.Count), changed $($chg.Count), removed $($del.Count)"
    foreach ($x in ($add | Sort-Object | Select-Object -First 80)) { Log "  + $x" }
    foreach ($x in ($chg | Sort-Object | Select-Object -First 80)) { Log "  ~ $x" }
    foreach ($x in ($del | Sort-Object | Select-Object -First 40)) { Log "  - $x" }
}

Log "start: $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')"
Log "user: $(whoami)"
$p = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
Log "admin token: $($p.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator))"
Log "os: $((Get-CimInstance Win32_OperatingSystem).Caption) $((Get-CimInstance Win32_OperatingSystem).BuildNumber)"
Log "screens: $((Get-CimInstance Win32_VideoController | ForEach-Object { $_.Name + ' ' + $_.CurrentHorizontalResolution + 'x' + $_.CurrentVerticalResolution }) -join ' / ')"

$t = Measure-Command { $A = Get-Snap }
Log "snapshot size: $($A.Count) entries, $([int]$t.TotalSeconds)s"

Start-Sleep -Seconds 20
$B = Get-Snap
Compare-Snap $A $B 'noise control (idle 20s)'

# Tessella.exe is WinExe (GUI subsystem): '&' neither waits nor sets $LASTEXITCODE, so wait explicitly.
$proc = Start-Process -FilePath 'C:\T\app\Tessella.exe' -Wait -PassThru
Log "Tessella.exe exit code: $($proc.ExitCode)"
Start-Sleep -Seconds 5
$C = Get-Snap
Compare-Snap $B $C 'Tessella.exe (skeleton, exits at once)'

# Positive control: 5 known writes must all show up.
New-Item -Path 'HKCU:\Software\TessellaProbe' -Force | Out-Null
Set-ItemProperty -Path 'HKCU:\Software\TessellaProbe' -Name 'Probe' -Value 1
New-Item -ItemType Directory -Force -Path "$env:APPDATA\TessellaProbe" | Out-Null
Set-Content -LiteralPath "$env:APPDATA\TessellaProbe\probe.txt" -Value 'x'
Set-Content -LiteralPath "$env:LOCALAPPDATA\TessellaProbe.txt" -Value 'x'
try { Set-Content -LiteralPath 'C:\T\app\Tessella_probe.txt' -Value 'x' -ErrorAction Stop; Log 'exe folder write: SUCCEEDED (read-only share expected to block)' }
catch { Log "exe folder write: blocked ($($_.Exception.GetType().Name))" }
$D = Get-Snap
Compare-Snap $C $D 'positive control (expect: HKCU key+value, APPDATA dir+file, LOCALAPPDATA file)'

Log '== ETW availability'
(& wpr -status 2>&1) | Select-Object -First 6 | ForEach-Object { Log "  wpr: $_" }
(& logman query -ets 2>&1) | Select-Object -First 4 | ForEach-Object { Log "  logman: $_" }

Log "end: $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')"
Set-Content -LiteralPath (Join-Path $out 'DONE') -Value 'ok'
