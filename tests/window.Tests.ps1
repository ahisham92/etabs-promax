# The window opens on Windows. Run on Windows, after publishing the assistant into a folder:
#   powershell -NoProfile -ExecutionPolicy Bypass -File tests/window.Tests.ps1 -Folder "publish/CSI ProMax" -Picture window.png
# It starts the assistant as a tester's PC does (dotnet CsiProMax.dll) on the demo model, with no CSI program, waits
# for its window, takes a picture of the screen, and closes it. A start that fails shows a message box and writes
# errors.txt instead of the window: both are told here. Nothing else checks the window on Windows before a release.
param([Parameter(Mandatory = $true)][string]$Folder, [string]$Picture)
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { Write-Host 'Windows only: skipped.'; exit 0 }
$dll = Join-Path (Resolve-Path -LiteralPath $Folder).Path 'CsiProMax.dll'
if (-not (Test-Path -LiteralPath $dll)) { Write-Host "FAIL $dll is not there." -ForegroundColor Red; exit 1 }
$notes = Join-Path $env:LOCALAPPDATA 'CsiProMax\errors.txt'
if (Test-Path -LiteralPath $notes) { Remove-Item -LiteralPath $notes -Force }
$failed = 0
function Check([bool]$ok, [string]$what) {
    if ($ok) { Write-Host "ok   $what" } else { Write-Host "FAIL $what" -ForegroundColor Red; $script:failed++ }
}
function Errors { if (Test-Path -LiteralPath $notes) { (Get-Content -LiteralPath $notes | Select-Object -First 60) -join "`n" } else { '' } }

# A larger screen than the runner's default, so the whole window is in the picture. Not every Windows has this command.
try { Set-DisplayResolution -Width 1920 -Height 1080 -Force | Out-Null } catch { }

# One start: with the AI chat (as most testers have it), then without it (install-no-ai.ps1, or Turn the AI chat off).
function Open-Window([string]$Label, [string[]]$Extra, [string]$Shot, [string]$Mode = '--demo', [switch]$Modeler) {
    if (Test-Path -LiteralPath $notes) { Remove-Item -LiteralPath $notes -Force }
    $process = Start-Process -FilePath 'dotnet' -ArgumentList (@(('"' + $dll + '"'), $Mode, '--this-version', '--no-update') + $Extra) -PassThru
    $title = ''
    try {
        $deadline = (Get-Date).AddSeconds(120)
        while ((Get-Date) -lt $deadline) {
            Start-Sleep -Milliseconds 500
            $process.Refresh()
            if ($process.HasExited) { break }
            if ($process.MainWindowHandle -ne [IntPtr]::Zero -and $process.MainWindowTitle) { $title = $process.MainWindowTitle; break }
        }
        Check (-not $process.HasExited) "$Label the assistant is running$(if ($process.HasExited) { ' (it ended with code ' + $process.ExitCode + ')' })"
        Check ($title -like 'CSI ProMax*') "$Label its window is open: '$title'"
        # Time to draw, and for anything that fails just after the window shows.
        Start-Sleep -Seconds 12
        $process.Refresh()
        Check (-not $process.HasExited) "$Label it is still running twelve seconds later"
        $said = Errors
        Check ($said.Length -eq 0) "$Label it wrote no error while starting and drawing $said"
        if ($Modeler) {
            # The Modeler is one window: its model view (WebView2) drawn inside it, noted by the window when the page loads.
            Check ($title -like 'CSI ProMax Engine*') "$Label the window is the Engine (the Modeler): '$title'"
            $shown = Join-Path $env:LOCALAPPDATA "CsiProMax\shown\$($process.Id).txt"
            $deadline = (Get-Date).AddSeconds(45)
            while ((Get-Date) -lt $deadline -and -not ((Test-Path -LiteralPath $shown) -and ((Get-Content -LiteralPath $shown -Raw) -match 'ModelerView'))) { Start-Sleep -Milliseconds 500 }
            Check ((Test-Path -LiteralPath $shown) -and ((Get-Content -LiteralPath $shown -Raw) -match 'ModelerView')) "$Label its model view is drawn inside its own window"
            Start-Sleep -Seconds 3
        }

        if ($Shot) {
            try {
                Add-Type -AssemblyName System.Windows.Forms
                Add-Type -AssemblyName System.Drawing
                $bounds = [System.Windows.Forms.SystemInformation]::VirtualScreen
                $bitmap = New-Object System.Drawing.Bitmap $bounds.Width, $bounds.Height
                $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
                $graphics.CopyFromScreen($bounds.Location, [System.Drawing.Point]::Empty, $bounds.Size)
                $bitmap.Save($Shot, [System.Drawing.Imaging.ImageFormat]::Png)
                $graphics.Dispose(); $bitmap.Dispose()
                Write-Host "     picture of the screen ($($bounds.Width) x $($bounds.Height)): $Shot"
            }
            catch { Write-Host "     no picture: $($_.Exception.Message)" }
        }
    }
    finally {
        if (-not $process.HasExited) {
            try { $null = $process.CloseMainWindow() } catch { }
            if (-not $process.WaitForExit(8000)) { try { $process.Kill() } catch { } }
        }
    }
}

Open-Window '[with the AI chat]' @() $Picture
$noAiPicture = if ($Picture) { [IO.Path]::ChangeExtension($Picture, $null).TrimEnd('.') + '-no-ai.png' } else { '' }
Open-Window '[without the AI chat]' @('--no-ai') $noAiPicture
# The Modeler, as its desktop shortcut starts it: one window with the model inside and the chat on its right.
$modelerPicture = if ($Picture) { [IO.Path]::ChangeExtension($Picture, $null).TrimEnd('.') + '-modeler.png' } else { '' }
Open-Window '[Modeler]' @() $modelerPicture '--modeler' -Modeler
$modelerNoAi = if ($Picture) { [IO.Path]::ChangeExtension($Picture, $null).TrimEnd('.') + '-modeler-no-ai.png' } else { '' }
Open-Window '[Modeler without the AI chat]' @('--no-ai') $modelerNoAi '--modeler' -Modeler

function Start-Engine([string[]]$Extra) { Start-Process -FilePath 'dotnet' -ArgumentList (@(('"' + $dll + '"'), '--modeler') + $Extra + @('--this-version', '--no-update', '--no-ai')) -PassThru }
function Wait-Title($process, [string]$like, [int]$seconds = 90) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) {
        $process.Refresh()
        if ($process.HasExited) { return '' }
        if ($process.MainWindowTitle -like $like) { return $process.MainWindowTitle }
        Start-Sleep -Milliseconds 500
    }
    $process.Refresh(); $process.MainWindowTitle
}

# The memory of our windows and of the browser they share (private bytes, in MB), and how many browsers that is.
function Measure-Engines($processes) {
    $web = @(Get-CimInstance Win32_Process -Filter "Name='msedgewebview2.exe'" | Where-Object { $_.CommandLine -like '*CsiProMax*WebView2*' })
    $ids = @($processes | ForEach-Object { $_.Id }) + @($web | ForEach-Object { $_.ProcessId })
    $own = (Get-Process -Id @($processes | ForEach-Object { $_.Id }) | Measure-Object PrivateMemorySize64 -Sum).Sum / 1MB
    $all = (Get-Process -Id $ids -ErrorAction SilentlyContinue | Measure-Object PrivateMemorySize64 -Sum).Sum / 1MB
    $working = (Get-CimInstance Win32_PerfRawData_PerfProc_Process | Where-Object { $ids -contains $_.IDProcess } | Measure-Object WorkingSetPrivate -Sum).Sum / 1MB
    [pscustomobject]@{ All = [Math]::Round($all); Own = [Math]::Round($own); Working = [Math]::Round($working); Browsers = @($web | Where-Object { $_.CommandLine -notlike '*--type=*' }); Parts = $web.Count }
}
function Shown($process) { $f = Join-Path $env:LOCALAPPDATA "CsiProMax\shown\$($process.Id).txt"; if (Test-Path -LiteralPath $f) { @(Get-Content -LiteralPath $f).Count } else { 0 } }
function Wait-Shown($processes, [int[]]$more) {
    $deadline = (Get-Date).AddSeconds(60)
    while ((Get-Date) -lt $deadline) {
        $there = $true
        for ($i = 0; $i -lt $processes.Count; $i++) { if ((Shown $processes[$i]) -le $more[$i]) { $there = $false } }
        if ($there) { return $true }
        Start-Sleep -Milliseconds 500
    }
    $false
}

# Empty windows: three share one browser, and one that is ended, or the browser itself, takes no other window with it.
$empties = @()
try {
    $empties += Start-Engine @()
    $null = Wait-Shown $empties @(0); Start-Sleep -Seconds 8
    $one = Measure-Engines $empties
    $empties += Start-Engine @(); $empties += Start-Engine @()
    $drawn = Wait-Shown $empties @(0, 0, 0); Start-Sleep -Seconds 8
    $three = Measure-Engines $empties
    Write-Host "     memory, 1 empty window: $($one.All) MB private ($($one.Own) ours, working set $($one.Working)), $($one.Parts) browser parts"
    Write-Host "     memory, 3 empty windows: $($three.All) MB private ($($three.Own) ours, working set $($three.Working)), $($three.Parts) browser parts"
    Check ($drawn -and $three.Browsers.Count -eq 1) "[several Engines] three empty windows are drawn by one browser ($($three.Browsers.Count))"
    $empties[0].Kill(); $null = $empties[0].WaitForExit(10000); Start-Sleep -Seconds 3
    $left = @($empties[1], $empties[2]); foreach ($one in $left) { $one.Refresh() }
    Check (-not $left[0].HasExited -and -not $left[1].HasExited -and (Measure-Engines $left).Browsers.Count -eq 1) '[several Engines] the first window ended by force leaves the others and their browser open'
    $before = @((Shown $left[0]), (Shown $left[1]))
    (Measure-Engines $left).Browsers | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }
    $back = Wait-Shown $left $before; foreach ($one in $left) { $one.Refresh() }
    Check ($back -and -not $left[0].HasExited -and -not $left[1].HasExited) '[several Engines] the browser ended by force: both windows stay open and draw their model again'
}
finally { foreach ($one in $empties) { if (-not $one.HasExited) { try { $null = $one.CloseMainWindow() } catch { }; if (-not $one.WaitForExit(8000)) { try { $one.Kill() } catch { } } } } }

# Several Engine windows at once, each with its own model (Ahmed 2027-01-02: "even if I need to open 100 windows I can do
# so"); a model that is open already brings its window forward, and that start ends.
if (Test-Path -LiteralPath $notes) { Remove-Item -LiteralPath $notes -Force }
$models = Join-Path ([IO.Path]::GetTempPath()) ('cpm-windows-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Force -Path $models | Out-Null
foreach ($name in 'Tower.cpme', 'Podium.cpme') { [IO.File]::WriteAllText((Join-Path $models $name), '{"format":"csi-promax-model","version":1,"model":{"title":"Test"}}') }
$open = @()
try {
    $tower = Start-Engine @('"' + (Join-Path $models 'Tower.cpme') + '"'); $open += $tower
    $podium = Start-Engine @('"' + (Join-Path $models 'Podium.cpme') + '"'); $open += $podium
    $empty = Start-Engine @(); $open += $empty
    $t1 = Wait-Title $tower 'Tower*Engine*'; $t2 = Wait-Title $podium 'Podium*Engine*'; $t3 = Wait-Title $empty '*Engine*'
    Check ($t1 -like 'Tower*Engine*' -and $t2 -like 'Podium*Engine*' -and $t3 -like '*Engine*') "[several Engines] three are open, each with its own model: '$t1', '$t2', '$t3'"
    $again = Start-Engine @('"' + (Join-Path $models 'Tower.cpme') + '"'); $open += $again
    Check ($again.WaitForExit(60000)) '[several Engines] the model that is open already opens no second window'
    foreach ($one in $tower, $podium, $empty) { $one.Refresh() }
    Check (-not $tower.HasExited -and -not $podium.HasExited -and -not $empty.HasExited) '[several Engines] the others stay open'
    $said = Errors
    Check ($said.Length -eq 0) "[several Engines] no error is written $said"
}
finally {
    foreach ($one in $open) {
        if (-not $one.HasExited) { try { $null = $one.CloseMainWindow() } catch { }; if (-not $one.WaitForExit(8000)) { try { $one.Kill() } catch { } } }
    }
    try { Remove-Item -LiteralPath $models -Recurse -Force } catch { }
}

if ($failed -gt 0) { Write-Host "`n$failed failed." -ForegroundColor Red; exit 1 }
Write-Host "`nThe window opens, with the AI chat and without it."
