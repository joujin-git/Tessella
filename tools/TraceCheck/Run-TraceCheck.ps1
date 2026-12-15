# SPDX-License-Identifier: GPL-3.0-or-later
#
# Tessella trace check - runs INSIDE Windows Sandbox (Windows PowerShell 5.1). ASCII only: PowerShell 5.1 reads
# BOM-less UTF-8 as the ANSI code page. Started by Invoke-TraceCheck.ps1 on the host (see tools/TraceCheck/README.md).
#
# Shares (set up by the host script):
#   C:\T\app     Tessella.exe            read-only  (also used for the read-only-folder run)
#   C:\T\e2e     Tessella.E2E.exe        read-only
#   C:\T\scripts this script             read-only
#   C:\T\out     results                 writable   -> report.txt, e2e*.txt, etw-*.txt, DONE
#
# Two methods (docs/portable-design.md section 12):
#   1. before/after snapshot: HKCU, HKLM\SOFTWARE, AppData (Roaming/Local/LocalLow), ProgramData, task folder, test folders
#   2. per-process record (ETW, built-in logman + tracerpt): registry and file writes made by Tessella.exe processes

param([int]$Settle = 150)

$ErrorActionPreference = 'Continue'
$out = 'C:\T\out'
$log = Join-Path $out 'report.txt'
function Log([string]$s) { Add-Content -LiteralPath $log -Value $s -Encoding UTF8 }

Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class W {
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] public static extern bool SystemParametersInfo(uint a, uint p, ref int v, uint f);
  public static int Spi(uint a) { int v = -1; SystemParametersInfo(a, 0, ref v, 0); return v; }
  public static List<IntPtr> Find(uint pid, string cls) {
    var r = new List<IntPtr>();
    EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p == pid) { var sb = new StringBuilder(256); GetClassName(h, sb, 256); if (sb.ToString() == cls) r.Add(h); } return true; }, IntPtr.Zero);
    return r;
  }
}
'@

function Send-Cmd([int]$processId, [int]$cmd) {
    foreach ($h in [W]::Find([uint32]$processId, 'Tessella.Main')) { [void][W]::PostMessage($h, 0x8032, [IntPtr]$cmd, [IntPtr]::Zero) }
    Start-Sleep -Milliseconds 1200
}
function Close-Tessella([System.Diagnostics.Process]$p) {
    foreach ($h in [W]::Find([uint32]$p.Id, 'Tessella.Main')) { [void][W]::PostMessage($h, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) }
    if (-not $p.WaitForExit(8000)) { Log "  !! Tessella pid $($p.Id) did not exit; killing"; $p.Kill() } else { Log "  exit code $($p.ExitCode)" }
}

# ---------------------------------------------------------------- snapshot (method 1)

$fileRoots = @(
    $env:APPDATA,
    $env:LOCALAPPDATA,
    (Join-Path (Split-Path $env:LOCALAPPDATA -Parent) 'LocalLow'),
    $env:ProgramData,
    'C:\Windows\System32\Tasks',
    'C:\Tessella',
    'C:\Tessella5',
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

function Compare-Snap($a, $b, [string]$title, [string]$file) {
    $add = New-Object System.Collections.Generic.List[string]
    $chg = New-Object System.Collections.Generic.List[string]
    $del = New-Object System.Collections.Generic.List[string]
    foreach ($k in $b.Keys) {
        if (-not $a.ContainsKey($k)) { $add.Add($k) }
        elseif ($a[$k] -ne $b[$k]) { $chg.Add($k) }
    }
    foreach ($k in $a.Keys) { if (-not $b.ContainsKey($k)) { $del.Add($k) } }
    Log "== $title : new $($add.Count), changed $($chg.Count), removed $($del.Count)  (full list: $file)"
    $lines = New-Object System.Collections.Generic.List[string]
    foreach ($x in ($add | Sort-Object)) { $lines.Add("+ $x") }
    foreach ($x in ($chg | Sort-Object)) { $lines.Add("~ $x") }
    foreach ($x in ($del | Sort-Object)) { $lines.Add("- $x") }
    $lines | Set-Content -LiteralPath (Join-Path $out $file) -Encoding UTF8
    foreach ($x in ($lines | Select-Object -First 60)) { Log "  $x" }
}

# ---------------------------------------------------------------- ETW (method 2)

$etwDir = 'C:\TT'
New-Item -ItemType Directory -Force -Path $etwDir | Out-Null
function Start-Etw {
    # Registry: SetValueKey 0x100, DeleteValueKey 0x200, CreateKey 0x1000, OpenKey 0x2000 (key names), DeleteKey 0x4000, SetInformationKey 0x40, SetSecurityKey 0x4
    & logman start TessellaReg -p Microsoft-Windows-Kernel-Registry 0x7344 0x4 -o "$etwDir\reg.etl" -ets -bs 1024 -nb 64 512 | Out-Null
    # File: FILENAME 0x10, CREATE 0x80, WRITE 0x200, DELETE_PATH 0x400, RENAME_SETLINK_PATH 0x800, CREATE_NEW_FILE 0x1000
    & logman start TessellaFile -p Microsoft-Windows-Kernel-File 0x1E90 0x4 -o "$etwDir\file.etl" -ets -bs 1024 -nb 64 512 | Out-Null
    Log "etw sessions: $((& logman query -ets 2>&1 | Select-String 'Tessella') -join ' ; ')"
}
function Stop-Etw {
    & logman stop TessellaReg -ets | Out-Null
    & logman stop TessellaFile -ets | Out-Null
}

# Streaming parse of tracerpt XML: yields events whose process id is in $pids.
function Read-Events([string]$xmlPath, $pids) {
    $settings = New-Object System.Xml.XmlReaderSettings
    $settings.IgnoreWhitespace = $true
    $r = [System.Xml.XmlReader]::Create($xmlPath, $settings)
    $list = New-Object System.Collections.Generic.List[object]
    $total = 0
    $evt = $null; $dataName = $null
    # ReadElementContentAsString leaves the reader ON the next node - do not Read() again then, or every other
    # sibling (Data field) is skipped (first version of this script lost KeyName/FileObject that way).
    $moved = $false
    while ($moved -or $r.Read()) {
        $moved = $false
        if ($r.NodeType -eq 'Element') {
            switch ($r.LocalName) {
                'Event' { $evt = @{ Id = 0; Pid = 0; Data = @{} }; $total++ }
                'EventID' { if ($evt) { $evt.Id = [int]$r.ReadElementContentAsString(); $moved = $true } }
                'Execution' { if ($evt) { $evt.Pid = [int]$r.GetAttribute('ProcessID') } }
                'Data' { $dataName = $r.GetAttribute('Name'); if ($evt -and $dataName) { $evt.Data[$dataName] = $r.ReadElementContentAsString(); $moved = $true } }
            }
        }
        elseif ($r.NodeType -eq 'EndElement' -and $r.LocalName -eq 'Event') {
            if ($evt -and $pids.Contains($evt.Pid)) { $list.Add($evt) }
            $evt = $null
        }
    }
    $r.Close()
    return @{ Total = $total; Events = $list }
}

function Report-Etw($pids) {
    Log "== per-process record (ETW) for Tessella pids: $(($pids | Sort-Object) -join ', ')"
    & tracerpt "$etwDir\reg.etl" -o "$etwDir\reg.xml" -of XML -y -lr | Out-Null
    & tracerpt "$etwDir\file.etl" -o "$etwDir\file.xml" -of XML -y -lr | Out-Null

    $reg = Read-Events "$etwDir\reg.xml" $pids
    $regLines = New-Object System.Collections.Generic.List[string]
    # KeyObject -> name from CreateKey/OpenKey (write events often carry an empty KeyName)
    $keys = @{}
    foreach ($e in $reg.Events) {
        if ($e.Id -eq 1 -or $e.Id -eq 2) {
            $d = $e.Data
            $name = if ($d['BaseName']) { "$($d['BaseName'])\$($d['RelativeName'])" } else { $d['RelativeName'] }
            if ($d['KeyObject']) { $keys[$d['KeyObject']] = $name }
        }
    }
    foreach ($e in $reg.Events) {
        $d = $e.Data
        $kn = $d['KeyName']; if (-not $kn) { $kn = $keys[$d['KeyObject']] }; if (-not $kn) { $kn = "(key $($d['KeyObject']))" }
        $who = $pidLabel[$e.Pid]
        switch ($e.Id) {
            1 { if ($d['Disposition'] -eq '1' -or $d['Disposition'] -eq '0x1') { $regLines.Add("[$who] CreateKey(new) $($keys[$d['KeyObject']])") } }
            3 { $regLines.Add("[$who] DeleteKey $kn") }
            5 { $regLines.Add("[$who] SetValue $kn :: $($d['ValueName'])") }
            6 { $regLines.Add("[$who] DeleteValue $kn :: $($d['ValueName'])") }
            11 { $regLines.Add("[$who] SetInformationKey $kn (class $($d['InfoClass']))") }
            15 { $regLines.Add("[$who] SetSecurityKey $kn") }
        }
    }
    Log "  registry: $($reg.Total) events in trace, $($reg.Events.Count) from Tessella, $($regLines.Count) writes"
    $fields = @{}; foreach ($e in $reg.Events) { $fields["$($e.Id): $((@($e.Data.Keys) | Sort-Object) -join ",")"] = 1 }
    Log "  registry event fields: $((@($fields.Keys) | Sort-Object) -join " | ")"
    $regLines | Group-Object | Sort-Object Name | ForEach-Object { "{0,5} {1}" -f $_.Count, $_.Name } | Set-Content (Join-Path $out 'etw-registry.txt') -Encoding UTF8
    foreach ($x in ($regLines | Sort-Object -Unique | Select-Object -First 40)) { Log "    $x" }

    $file = Read-Events "$etwDir\file.xml" $pids
    $names = @{}
    $fileLines = New-Object System.Collections.Generic.List[string]
    foreach ($e in $file.Events) {
        $d = $e.Data
        switch ($e.Id) {
            12 { if ($d['FileObject']) { $names[$d['FileObject']] = $d['FileName'] } }
            30 { $fileLines.Add("[$($pidLabel[$e.Pid])] CreateNew $($d['FileName'])"); if ($d['FileObject']) { $names[$d['FileObject']] = $d['FileName'] } }
            10 { if ($d['FileKey']) { $names[$d['FileKey']] = $d['FileName'] } }
            16 { $n = $names[$d['FileObject']]; if (-not $n) { $n = $names[$d['FileKey']] }; if (-not $n) { $n = "(object $($d['FileObject']))" }; $fileLines.Add("[$($pidLabel[$e.Pid])] Write $n") }
            26 { $fileLines.Add("[$($pidLabel[$e.Pid])] Delete $($d['FilePath'])") }
            27 { $fileLines.Add("[$($pidLabel[$e.Pid])] Rename $($d['FilePath'])") }
            19 { $fileLines.Add("[$($pidLabel[$e.Pid])] Rename $($d['FileName'])") }
        }
    }
    Log "  file: $($file.Total) events in trace, $($file.Events.Count) from Tessella, $($fileLines.Count) writes"
    $fileLines | Group-Object | Sort-Object Name | ForEach-Object { "{0,5} {1}" -f $_.Count, $_.Name } | Set-Content (Join-Path $out 'etw-file.txt') -Encoding UTF8
    $distinct = $fileLines | Sort-Object -Unique
    foreach ($x in ($distinct | Select-Object -First 60)) { Log "    $x" }

    # Judgement: every write must be a Tessella_*.* file next to an exe (rule 2). Anything else is listed.
    $bad = @($distinct | Where-Object { $_ -notmatch '\\Tessella_[^\\]*$' -and $_ -notmatch '\(object ' -and $_ -notmatch '^\[update\] .*CryptnetFlushCache' })
    $cryptnet = @($distinct | Where-Object { $_ -match '^\[update\] .*CryptnetFlushCache' }).Count
    Log "  CFG-09 (update check, opt-in since 2026-12-15) certificate cache writes: $cryptnet"
    $unknownObjects = @($distinct | Where-Object { $_ -match '\(object ' }).Count
    Log "  file writes outside Tessella_*.*: $($bad.Count)  (unresolved file objects: $unknownObjects)"
    foreach ($x in $bad) { Log "    !! $x" }
    $positive = @($distinct | Where-Object { $_ -match 'Tessella_log\.txt$' }).Count
    Log "  positive control (Tessella_log.txt writes seen): $positive"
}

# ---------------------------------------------------------------- run

Log "start: $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')  user: $(whoami)"
Log "os: $((Get-CimInstance Win32_OperatingSystem).Caption) $((Get-CimInstance Win32_OperatingSystem).BuildNumber)"
Log "windows snap: arranging=$([W]::Spi(0x82)) dockMoving=$([W]::Spi(0x90))"
Log "settling $Settle s (first sign-in work in the Sandbox)"
Start-Sleep -Seconds $Settle

New-Item -ItemType Directory -Force -Path 'C:\Tessella' | Out-Null
Copy-Item 'C:\T\app\Tessella.exe' 'C:\Tessella\Tessella.exe'
Copy-Item 'C:\T\e2e\Tessella.E2E.exe' "$etwDir\Tessella.E2E.exe"

$A = Get-Snap
Start-Sleep -Seconds 30
$B = Get-Snap
Compare-Snap $A $B 'noise control (idle 30 s)' 'snap-noise.txt'

Start-Etw

# 1) default settings run: first-run file, tray icon, update check (on by default), system options, cleanup
Log '== run 1: default settings + tray commands'
$p = Start-Process 'C:\Tessella\Tessella.exe' -ArgumentList '--instance-tag', 'trace', '--no-dialogs' -PassThru
Start-Sleep -Seconds 10
Send-Cmd $p.Id 11   # CFG-08 on -> scheduled task
$taskName = "Tessella ($env:USERNAME)"
Log "  task after CFG-08 on: $((& schtasks /query /tn $taskName 2>&1 | Select-Object -Last 1) -join ' ')"
# restart: the startup check must find the task (present, same path) and leave it alone
Close-Tessella $p
$p = Start-Process 'C:\Tessella\Tessella.exe' -ArgumentList '--instance-tag', 'trace', '--no-dialogs' -PassThru
Start-Sleep -Seconds 6
Log "  after restart, CFG-08 log lines: $((Get-Content 'C:\Tessella\Tessella_log.txt' | Select-String 'CFG-08') -join ' / ')"
Log "  task still there: $((& schtasks /query /tn $taskName 2>&1 | Select-Object -Last 1) -join ' ')"
Send-Cmd $p.Id 10   # CFG-07 on
Log "  snap after CFG-07 on: arranging=$([W]::Spi(0x82))"
Send-Cmd $p.Id 2    # pause
Log "  snap while paused: arranging=$([W]::Spi(0x82))"
Send-Cmd $p.Id 2    # resume
Send-Cmd $p.Id 3    # open settings file (notepad)
Start-Sleep -Seconds 2
Get-Process notepad -ErrorAction SilentlyContinue | Stop-Process -Force
Send-Cmd $p.Id 20   # restore defaults (makes Tessella_config.bak.json)
Send-Cmd $p.Id 21   # CFG-10 cleanup
Log "  task after cleanup: $((& schtasks /query /tn $taskName 2>&1 | Select-Object -Last 1) -join ' ')"
Log "  snap after cleanup: arranging=$([W]::Spi(0x82))"
Close-Tessella $p
Log "  files: $((Get-ChildItem 'C:\Tessella' -Force | ForEach-Object Name) -join ', ')"

# 2) real drags (E2E)
Log '== run 2: E2E drags'
& "$etwDir\Tessella.E2E.exe" --tessella 'C:\Tessella\Tessella.exe' --work "$etwDir\e2e" *> (Join-Path $out 'e2e.txt')
Log "  $((Get-Content (Join-Path $out 'e2e.txt') | Select-String 'E2E:') -join ' ')"

# 3) left-handed buttons (swapped) - zones must still use the secondary button
Log '== run 3: E2E with swapped mouse buttons'
& "$etwDir\Tessella.E2E.exe" --tessella 'C:\Tessella\Tessella.exe' --work "$etwDir\e2eswap" --swap --only 'work-area left edge,right-click once,released first,cycle to off' *> (Join-Path $out 'e2e-swap.txt')
Log "  $((Get-Content (Join-Path $out 'e2e-swap.txt') | Select-String 'E2E:|swapped') -join ' ')"

# 4) read-only folder: run straight from the read-only share
Log '== run 4: read-only folder'
$p = Start-Process 'C:\T\app\Tessella.exe' -ArgumentList '--instance-tag', 'ro', '--no-dialogs' -PassThru
Start-Sleep -Seconds 6
Send-Cmd $p.Id 10   # CFG-07 must NOT turn on in a read-only folder
Log "  snap after CFG-07 attempt in read-only folder: arranging=$([W]::Spi(0x82))"
Close-Tessella $p
Log "  files in read-only folder: $((Get-ChildItem 'C:\T\app' -Force | ForEach-Object Name) -join ', ')"

# 5) update check turned on (CFG-09 is off by default since 2026-12-15 - this run shows what turning it on leaves)
Log '== run 5: update check on (opt-in)'
New-Item -ItemType Directory -Force -Path 'C:\Tessella5' | Out-Null
Copy-Item 'C:\T\app\Tessella.exe' 'C:\Tessella5\Tessella.exe'
Set-Content -LiteralPath 'C:\Tessella5\Tessella_config.json' -Value '{ "updateCheckEnabled": true }' -Encoding ASCII
$p5 = Start-Process 'C:\Tessella5\Tessella.exe' -ArgumentList '--instance-tag', 'upd', '--no-dialogs' -PassThru
Start-Sleep -Seconds 10
Close-Tessella $p5
Log "  update check log: $((Get-Content 'C:\Tessella5\Tessella_log.txt' | Select-String 'update check') -join ' / ')"
if (Test-Path 'C:\Tessella5\Tessella_log.txt') { Copy-Item 'C:\Tessella5\Tessella_log.txt' (Join-Path $out 'tessella-log-update.txt') }
Stop-Etw
Start-Sleep -Seconds 3
$C = Get-Snap
Compare-Snap $B $C 'after all Tessella runs (compare with noise control)' 'snap-tessella.txt'

# positive control for the snapshot
New-Item -Path 'HKCU:\Software\TessellaProbe' -Force | Out-Null
Set-Content -LiteralPath "$env:LOCALAPPDATA\TessellaProbe.txt" -Value 'x'
$D = Get-Snap
Compare-Snap $C $D 'snapshot positive control (expect HKCU key + LOCALAPPDATA file)' 'snap-positive.txt'

$pids = New-Object 'System.Collections.Generic.HashSet[int]'
$pidLabel = @{}
foreach ($pair in @(@('C:\Tessella\Tessella_log.txt', 'run1'), @("$etwDir\e2e\Tessella_log.txt", 'e2e'), @("$etwDir\e2eswap\Tessella_log.txt", 'swap'), @('C:\Tessella5\Tessella_log.txt', 'update'))) {
    if (Test-Path $pair[0]) { foreach ($m in (Select-String -Path $pair[0] -Pattern ' pid=(\d+) ')) { $id = [int]$m.Matches[0].Groups[1].Value; [void]$pids.Add($id); $pidLabel[$id] = $pair[1] } }
}
$pids.Add($p.Id) | Out-Null  # read-only run has no log file
$pidLabel[$p.Id] = 'readonly'
Report-Etw $pids

# Tessella logs (what Tessella decided - e.g. which launcher path it took)
foreach ($pair in @(@('C:\Tessella\Tessella_log.txt', 'tessella-log-run1.txt'), @("$etwDir\e2e\Tessella_log.txt", 'tessella-log-e2e.txt'), @("$etwDir\e2eswap\Tessella_log.txt", 'tessella-log-swap.txt'))) {
    if (Test-Path $pair[0]) { Copy-Item $pair[0] (Join-Path $out $pair[1]) }
}

Log "end: $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')"
Set-Content -LiteralPath (Join-Path $out 'DONE') -Value 'ok'
