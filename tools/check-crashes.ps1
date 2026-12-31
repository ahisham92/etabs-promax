# Makes the CSI ProMax Engine fail on purpose, once in each way, and checks what it does and what it leaves for the user
# (Ahmed 2026-12-31: "crash backup"). Windows PowerShell 5.1 or PowerShell 7, no administrator rights. About a minute.
#   powershell -NoProfile -ExecutionPolicy Bypass -File check-crashes.ps1 -Folder "<the folder with CsiProMax.dll>"
#   ... -Only hang,native      only these
#   ... -DamagedSettings       also starts it with every settings file empty and cut off. Only on a machine that is thrown
#                              away afterwards (the CI): it writes over the settings of the person signed in.
# Every start works in a folder of its own, so the user's recovery copies, crash reports and open Engine are left alone.
# Only the windows started here are ended. The idea of checking an app this way is from Cobalt, by Joey (cubicrootofi).
param([string]$Folder, [string[]]$Only, [switch]$DamagedSettings, [string]$Work)
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { Write-Host 'Windows only: skipped.'; exit 0 }
if (-not $Folder) { $Folder = $PSScriptRoot }
$dll = Join-Path (Resolve-Path -LiteralPath $Folder).Path 'CsiProMax.dll'
if (-not (Test-Path -LiteralPath $dll)) { Write-Host "FAIL $dll is not there." -ForegroundColor Red; exit 1 }
if (-not $Work) { $Work = Join-Path ([IO.Path]::GetTempPath()) ('csipromax-crashes-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
$Only = @($Only | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
$script:failed = 0
$started = New-Object System.Collections.ArrayList

function Check([bool]$ok, [string]$what) {
    if ($ok) { Write-Host "ok   $what" } else { Write-Host "FAIL $what" -ForegroundColor Red; $script:failed++ }
}
function Start-Engine([string]$kind, [string]$data) {
    New-Item -ItemType Directory -Force -Path $data | Out-Null
    $env:CPM_CRASH_TEST_FOLDER = $data
    try { $p = Start-Process -FilePath 'dotnet' -ArgumentList @(('"' + $dll + '"'), '--modeler', '--this-version', '--no-update', '--no-ai', '--crash-test', $kind) -PassThru -WindowStyle Hidden }
    finally { $env:CPM_CRASH_TEST_FOLDER = $null }
    $null = $p.Handle # kept open, so its number is given to no other program while this runs
    $null = $started.Add($p)
    return $p
}
# A file the Engine may be writing at this moment.
function Read-Text([string]$file) {
    for ($i = 0; $i -lt 10; $i++) {
        try {
            if (-not (Test-Path -LiteralPath $file)) { return '' }
            $s = New-Object IO.FileStream($file, 'Open', 'Read', 'ReadWrite, Delete')
            try { return (New-Object IO.StreamReader($s)).ReadToEnd() } finally { $s.Dispose() }
        } catch { Start-Sleep -Milliseconds 100 }
    }
    return ''
}
function Said([string]$data) { Read-Text (Join-Path $data 'crash-test.txt') }
function Wait-For([int]$seconds, [scriptblock]$until) {
    $end = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $end) { if (& $until) { return $true }; Start-Sleep -Milliseconds 250 }
    return [bool](& $until)
}
function Copies([string]$data) { @(Get-ChildItem -LiteralPath $data -Filter 'modeler*.cpm' -ErrorAction SilentlyContinue) }
function Has-Change([string]$data) {
    foreach ($f in (Copies $data)) {
        if ((Read-Text $f.FullName) -like '*Changed before the crash test*') { return $true }
    }
    return $false
}
function End-Ours($p) { if (-not $p.HasExited) { try { $p.Kill() } catch { }; $null = $p.WaitForExit(10000) } }

# The start after a crash: it says what happened, offers the copy, and opens it.
function Check-Next([string]$kind, [string]$data, [string]$says) {
    Remove-Item -LiteralPath (Join-Path $data 'crash-test.txt') -Force -ErrorAction SilentlyContinue
    $p = Start-Engine 'offer' $data
    Check (Wait-For 60 { $p.HasExited }) "[$kind] the next start opens and closes"
    $said = Said $data
    Check ($said -like "*$says*") "[$kind] the next start says what happened: $(($said -split "`n")[0])"
    Check ($said -like '*model: Changed before the crash test (unsaved)*') "[$kind] the copy with the unsaved change is offered and opens"
    $reports = @(Get-ChildItem -LiteralPath (Join-Path $data 'Crash reports') -Filter 'Crash *.txt' -ErrorAction SilentlyContinue)
    Check ($reports.Count -eq 1) "[$kind] one crash report is written ($($reports.Count))"
    End-Ours $p
}

$runs = @(
    @{ Kind = 'none'; Do = { param($p, $d)
        Check (Wait-For 60 { $p.HasExited }) '[none] the window opens and closes'
        Check (@(Get-ChildItem -LiteralPath $d -Filter 'open-*.json' -ErrorAction SilentlyContinue).Count -eq 0) '[none] a normal end leaves no note of a crash' } }
    @{ Kind = 'freeze'; Do = { param($p, $d)
        Check (Wait-For 60 { (Copies $d | Where-Object { $_.Name -eq 'modeler-rescue.cpm' }).Count -gt 0 -or $p.HasExited }) '[freeze] the watch looks while the window is frozen'
        Check ((Has-Change $d) -and -not ((Said $d) -like '*answers again*')) '[freeze] the unsaved change is copied before the window answers again'
        Check (Wait-For 30 { $p.HasExited }) '[freeze] the window goes on and closes as it should'
        Check ((Said $d) -like '*answers again*') '[freeze] the window answers again'
        Check (@(Get-ChildItem -LiteralPath $d -Filter 'open-*.json' -ErrorAction SilentlyContinue).Count -eq 0) '[freeze] it is not told as a crash afterwards' } }
    @{ Kind = 'page'; Do = { param($p, $d)
        Check (Wait-For 100 { $p.HasExited }) '[page] the window stays and closes as it should'
        Check ((Said $d) -like '*page loaded again*') "[page] the view alone is loaded again: $((Said $d) -replace "`n", '; ')" } }
    @{ Kind = 'hang'; Do = { param($p, $d)
        Check (Wait-For 60 { (Has-Change $d) -and (Read-Text (Join-Path $d "open-$($p.Id).json")) -match '"FrozenAt":"' -and (Read-Text (Join-Path $d "open-$($p.Id).json")) -match '"Copy":"[^"]' }) '[hang] the unsaved change is copied while the window is frozen'
        End-Ours $p
        Check-Next 'hang' $d 'stopped answering' } }
    @{ Kind = 'error'; Do = { param($p, $d)
        Check (Wait-For 60 { $p.HasExited }) '[error] the window closes on the error'
        Check (Has-Change $d) '[error] the unsaved change is copied before it closes'
        Check-Next 'error' $d 'closed by itself' } }
    @{ Kind = 'window'; Do = { param($p, $d)
        Check (Wait-For 60 { $p.HasExited }) '[window] the window closes on the error'
        Check ((Said $d) -like '*has to close*') '[window] it says that it has to close, and why'
        Check (Has-Change $d) '[window] the unsaved change is copied before it closes'
        Check-Next 'window' $d 'closed by itself' } }
    @{ Kind = 'native'; Do = { param($p, $d)
        Check (Wait-For 60 { $p.HasExited }) '[native] the process ends at once'
        Check (Has-Change $d) '[native] the autosaved copy is there'
        Check-Next 'native' $d 'Changed before the crash test' } }
)
if ($Only.Count) { $runs = @($runs | Where-Object { $Only -contains $_.Kind }) }

try {
    # The starts at the same time, so they do not wait for each other; the looks one after the other. The frozen one is
    # looked at first, since it goes on by itself.
    $order = @($runs | Sort-Object { if ($_.Kind -eq 'freeze') { 0 } else { 1 } })
    for ($i = 0; $i -lt $order.Count; $i += 3) {
        $part = @($order[$i..([Math]::Min($i + 2, $order.Count - 1))])
        foreach ($r in $part) { $r.Data = Join-Path $Work $r.Kind; $r.Process = Start-Engine $r.Kind $r.Data }
        foreach ($r in $part) { & $r.Do $r.Process $r.Data }
    }
    if ($DamagedSettings) {
        if (-not $env:CI) { throw '-DamagedSettings writes over the settings of the person signed in: it runs on the CI only.' }
        $root = Join-Path $env:LOCALAPPDATA 'CsiProMax'
        $files = @(Get-ChildItem -LiteralPath $root -File -ErrorAction SilentlyContinue | Where-Object { $_.Extension -in '.txt', '.json' -and $_.Name -ne 'errors.txt' })
        Check ($files.Count -gt 0) "[settings] there are settings files to damage: $(($files | ForEach-Object { $_.Name }) -join ', ')"
        foreach ($text in '', '{ "') {
            foreach ($f in $files) { [IO.File]::WriteAllText($f.FullName, $text) }
            $what = if ($text) { 'cut off' } else { 'empty' }
            $d = Join-Path $Work ('settings ' + $what)
            $p = Start-Engine 'none' $d
            Check (Wait-For 60 { $p.HasExited }) "[settings] with every settings file $what the window opens and closes"
            Check ((Said $d) -like '*model: Changed before the crash test*') "[settings] with every settings file $what the model is there"
            End-Ours $p
        }
    }
}
finally { foreach ($p in $started) { End-Ours $p } }

if ($script:failed -gt 0) {
    $notes = Join-Path $env:LOCALAPPDATA 'CsiProMax\errors.txt'
    if (Test-Path -LiteralPath $notes) { Write-Host "`nThe end of errors.txt:"; Get-Content -LiteralPath $notes -Tail 40 }
    Write-Host "`n$($script:failed) failed. What each run left is in $Work" -ForegroundColor Red; exit 1
}
Remove-Item -LiteralPath $Work -Recurse -Force -ErrorAction SilentlyContinue
Write-Host "`nThe Engine kept the unsaved change and said what happened, in every way it was made to fail."
