# The Tools menu keeper starts with no window at all, on a real Windows desktop (Windows PowerShell 5.1).
#   powershell -NoProfile -ExecutionPolicy Bypass -File tests/keep-plugins-window.Tests.ps1
#
# The bug this holds (Ahmed 2026-12-01): a PowerShell console window flashed on screen about once an hour on every PC
# with CSI ProMax. The sign-in task started powershell.exe directly, which draws its console before -WindowStyle Hidden
# takes effect; the hourly start found the watcher already running (its lock taken) and ended, after the flash.
#
# It registers the real sign-in task of this Windows user and the Startup shortcut, so it runs on CI (GITHUB_ACTIONS)
# or with -Force only. While each start runs, every visible console window on the desktop is looked for every few
# milliseconds. First a control: a task that starts powershell.exe directly, as before the fix, must be seen to flash,
# or this desktop cannot show a flash and the test says so instead of passing.
param([switch]$Force)
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { Write-Host 'Windows only: skipped.'; exit 0 }
if ($env:GITHUB_ACTIONS -ne 'true' -and -not $Force) { Write-Host 'This test registers the real sign-in task of this user: run it on CI, or with -Force.'; exit 0 }
Write-Host "Windows PowerShell $($PSVersionTable.PSVersion), $((Get-CimInstance Win32_OperatingSystem).Caption) $([Environment]::OSVersion.Version)"
$repo = Split-Path -Parent $PSScriptRoot
$keeperFile = Join-Path $repo 'keep-plugins.ps1'
$taskName = 'CSI ProMax keeps its Tools menu'
$state = Join-Path $env:LOCALAPPDATA 'CsiProMax'
$vbs = Join-Path $state 'keep-plugins.vbs'
$log = Join-Path $state 'keep-plugins.log'
$powershell = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
$failed = 0
function Check([bool]$ok, [string]$what) {
    if ($ok) { Write-Host "ok   $what" } else { Write-Host "FAIL $what" -ForegroundColor Red; $script:failed++ }
}

Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
public static class FlashWatch {
    delegate bool EnumProc(IntPtr window, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback, IntPtr data);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr window, StringBuilder text, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr window, StringBuilder text, int size);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
    static volatile bool running;
    static Thread thread;
    static HashSet<IntPtr> before;
    static HashSet<int> known;
    static readonly List<string> windows = new List<string>();
    static readonly List<string> started = new List<string>();
    static List<IntPtr> Consoles() {
        var found = new List<IntPtr>();
        EnumWindows((w, d) => {
            if (!IsWindowVisible(w)) return true;
            var name = new StringBuilder(256);
            GetClassName(w, name, 256);
            var c = name.ToString();
            if (c == "ConsoleWindowClass" || c == "CASCADIA_HOSTING_WINDOW_CLASS" || c == "PseudoConsoleWindow") found.Add(w);
            return true;
        }, IntPtr.Zero);
        return found;
    }
    static HashSet<int> Ids() {
        var ids = new HashSet<int>();
        foreach (var name in new[] { "powershell", "wscript", "conhost" })
            foreach (var p in Process.GetProcessesByName(name)) { ids.Add(p.Id); p.Dispose(); }
        return ids;
    }
    public static void Start() {
        lock (windows) { windows.Clear(); started.Clear(); }
        before = new HashSet<IntPtr>(Consoles());
        known = Ids();
        running = true;
        thread = new Thread(() => {
            var turn = 0;
            while (running) {
                foreach (var w in Consoles()) {
                    if (before.Contains(w)) continue;
                    before.Add(w);
                    var title = new StringBuilder(512); GetWindowText(w, title, 512);
                    var name = new StringBuilder(256); GetClassName(w, name, 256);
                    uint pid; GetWindowThreadProcessId(w, out pid);
                    lock (windows) windows.Add(name + " '" + title + "' pid " + pid);
                }
                if (++turn % 10 == 0)
                    foreach (var id in Ids())
                        if (known.Add(id))
                            try { using (var p = Process.GetProcessById(id)) lock (windows) started.Add(p.ProcessName + " " + id); }
                            catch (ArgumentException) { lock (windows) started.Add("(ended) " + id); }
                            // It can also end between being found and its name being read; on this thread that would end the whole test run with no
                            // FAIL line (PR 1083 and PR 1091, 2026-12-22, exit code 5).
                            catch (InvalidOperationException) { lock (windows) started.Add("(ended) " + id); }
                            catch (System.ComponentModel.Win32Exception) { lock (windows) started.Add("(ended) " + id); }
                Thread.Sleep(2);
            }
        });
        thread.IsBackground = true;
        thread.Start();
    }
    public static string[] Stop() { running = false; thread.Join(); lock (windows) return windows.ToArray(); }
    public static string[] Started() { lock (windows) return started.ToArray(); }
}
'@

function Get-Watchers {
    @(Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" | Where-Object { $_.CommandLine -like '*keep-plugins.ps1*' -and $_.CommandLine -like '*-Watch*' })
}
function Wait-Watcher([int]$seconds = 30) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) { $w = @(Get-Watchers); if ($w.Count -gt 0) { return $w }; Start-Sleep -Milliseconds 250 }
    @()
}
# Runs $do while the desktop is watched; says what showed and what started.
function Watch-Flash([string]$label, [scriptblock]$do, [int]$settle = 8) {
    [FlashWatch]::Start()
    try { & $do } finally { Start-Sleep -Seconds $settle; $seen = @([FlashWatch]::Stop()) }
    $new = @([FlashWatch]::Started())
    Write-Host "     $label - started: $(if ($new.Count) { $new -join ', ' } else { 'nothing' }); console windows seen: $(if ($seen.Count) { $seen -join '; ' } else { 'none' })"
    [pscustomobject]@{ Seen = $seen; Started = $new }
}
function Keeper([string[]]$arguments) {
    & $powershell -NoProfile -ExecutionPolicy Bypass -File $keeperFile @arguments
    if ($LASTEXITCODE) { throw "keep-plugins.ps1 $arguments ended with $LASTEXITCODE" }
}

$root = Join-Path ([IO.Path]::GetTempPath()) ('cpm keep window ' + [Guid]::NewGuid().ToString('N').Substring(0, 6))
$folder = Join-Path $root 'Documents\CSI ProMax'
New-Item -ItemType Directory -Force -Path $folder | Out-Null
foreach ($name in 'CsiProMaxPlugin.dll', 'CsiProMaxSafePlugin.dll', 'CsiProMaxSapPlugin.dll') { Set-Content -LiteralPath (Join-Path $folder $name) -Value $name -NoNewline }
$user = [Security.Principal.WindowsIdentity]::GetCurrent().Name
$control = 'CSI ProMax test - window flash control'
$controlShown = $false
try {
    # 0. The control: powershell.exe started directly by a task, -WindowStyle Hidden, as the old sign-in task did.
    $principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Limited
    Register-ScheduledTask -TaskName $control -Action (New-ScheduledTaskAction -Execute $powershell -Argument '-NoProfile -NonInteractive -WindowStyle Hidden -Command "Start-Sleep -Milliseconds 400"') -Principal $principal -Force | Out-Null
    $r = Watch-Flash 'control (old way)' { Start-ScheduledTask -TaskName $control } 6
    $controlShown = $r.Seen.Count -gt 0
    Check (@($r.Started | Where-Object { $_ -like 'powershell*' -or $_ -like '(ended)*' }).Count -gt 0) 'control: the task started PowerShell on this desktop'
    if ($controlShown) { Write-Host 'ok   control: the old way flashes a console window here, so a flash would be seen below' }
    else { Write-Host 'NOTE control: no flash was seen from the old way: this desktop does not show it, so "no window" below proves less' -ForegroundColor Yellow }
    Unregister-ScheduledTask -TaskName $control -Confirm:$false

    # 1. -Register: the task runs wscript.exe on keep-plugins.vbs, and the watcher it starts shows no window.
    Keeper @('-Unregister', '-Quiet')
    $r = Watch-Flash 'register' { Keeper @('-Register', '-Quiet', '-Folder', $folder) }
    $task = Get-ScheduledTask -TaskName $taskName
    Check ((Split-Path -Leaf $task.Actions[0].Execute) -ieq 'wscript.exe' -and $task.Actions[0].Arguments -eq ('//B //Nologo "' + $vbs + '"')) "the task runs: $($task.Actions[0].Execute) $($task.Actions[0].Arguments)"
    Check (@($task.Triggers).Count -eq 2) 'the task keeps its sign-in and hourly starts (the hourly one now has no window)'
    Check (Test-Path -LiteralPath $vbs) 'keep-plugins.vbs is written'
    $watchers = @(Wait-Watcher)
    Check ($watchers.Count -eq 1) "the task started one watcher ($($watchers.Count))"
    Check ($r.Seen.Count -eq 0) 'no console window showed while registering and starting the watcher'
    $first = if ($watchers.Count) { $watchers[0].ProcessId } else { 0 }

    # 2. The hourly start, while the watcher is running: a second PowerShell starts, finds the lock taken, ends, unseen.
    $r = Watch-Flash 'task started again' { Start-ScheduledTask -TaskName $taskName }
    Check (@($r.Started | Where-Object { $_ -like 'wscript*' -or $_ -like 'powershell*' -or $_ -like '(ended)*' }).Count -gt 0) 'the task started again (wscript and PowerShell)'
    Check ($r.Seen.Count -eq 0) 'no console window showed when the task started while a watcher was running'
    $watchers = @(Get-Watchers)
    Check ($watchers.Count -eq 1 -and $watchers[0].ProcessId -eq $first) 'the watcher that was running is still the only one'

    # 3. A PC set up by an older CSI ProMax: its task starts powershell.exe directly. The watcher changes it in place
    # when it starts, and stays running.
    Keeper @('-Unregister', '-Quiet')
    $old = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$(Join-Path $state 'keep-plugins.ps1')`" -Watch -Folder `"$folder`""
    $triggers = @((New-ScheduledTaskTrigger -AtLogOn -User $user), (New-ScheduledTaskTrigger -Once -At ((Get-Date).AddMinutes(30)) -RepetitionInterval (New-TimeSpan -Hours 1)))
    $settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable -MultipleInstances IgnoreNew -ExecutionTimeLimit ([TimeSpan]::Zero) -Hidden
    Register-ScheduledTask -TaskName $taskName -Action (New-ScheduledTaskAction -Execute $powershell -Argument $old) -Trigger $triggers -Settings $settings -Principal $principal -Force | Out-Null
    [IO.File]::WriteAllText((Join-Path $state 'keep-plugins.txt'), "task|$folder")
    Copy-Item -LiteralPath $keeperFile -Destination (Join-Path $state 'keep-plugins.ps1') -Force
    $marker = if (Test-Path -LiteralPath $log) { @(Get-Content -LiteralPath $log).Count } else { 0 }
    # How an older watcher hands over to a newer script: PowerShell started hidden, running the new keep-plugins.ps1.
    Start-Process -FilePath $powershell -ArgumentList $old -WindowStyle Hidden
    $watchers = @(Wait-Watcher)
    $deadline = (Get-Date).AddSeconds(30)
    do { Start-Sleep -Milliseconds 500; $task = Get-ScheduledTask -TaskName $taskName } while ((Split-Path -Leaf $task.Actions[0].Execute) -ine 'wscript.exe' -and (Get-Date) -lt $deadline)
    Check ((Split-Path -Leaf $task.Actions[0].Execute) -ieq 'wscript.exe') "an older task is changed to start through keep-plugins.vbs: $($task.Actions[0].Execute) $($task.Actions[0].Arguments)"
    Check (@($task.Triggers).Count -eq 2) 'its sign-in and hourly starts are kept'
    $lines = @(Get-Content -LiteralPath $log | Select-Object -Skip $marker)
    Check (@($lines | Where-Object { $_ -like '*it starts it through keep-plugins.vbs now, with no window*' }).Count -eq 1) 'keep-plugins.log says the task was changed'
    $after = @(Get-Watchers)
    Check ($watchers.Count -eq 1 -and $after.Count -eq 1 -and $after[0].ProcessId -eq $watchers[0].ProcessId) 'the watcher that changed it was not stopped'
    $r = Watch-Flash 'changed task started' { Start-ScheduledTask -TaskName $taskName }
    Check ($r.Seen.Count -eq 0) 'the changed task starts with no window'

    # 4. The Startup shortcut, where a PC allows no scheduled task: it runs wscript.exe on keep-plugins.vbs too.
    Keeper @('-Unregister', '-Quiet')
    Check (-not (Test-Path -LiteralPath $vbs)) '-Unregister deletes keep-plugins.vbs'
    Check (-not (Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue) -and @(Get-Watchers).Count -eq 0) '-Unregister deletes the task and stops the watcher'
    $link = Join-Path ([Environment]::GetFolderPath('Startup')) 'CSI ProMax Tools menu.lnk'
    $r = Watch-Flash 'register (Startup shortcut)' { Keeper @('-Register', '-Quiet', '-NoTask', '-Folder', $folder) }
    Check ((Get-Content -Raw -LiteralPath (Join-Path $state 'keep-plugins.txt')).StartsWith('startup|')) 'with no task allowed, the Startup shortcut is made'
    $shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut($link)
    Check ((Split-Path -Leaf $shortcut.TargetPath) -ieq 'wscript.exe' -and $shortcut.Arguments -eq ('//B //Nologo "' + $vbs + '"')) "the shortcut runs: $($shortcut.TargetPath) $($shortcut.Arguments)"
    $watchers = @(Wait-Watcher)
    Check ($watchers.Count -eq 1) 'the shortcut way started one watcher'
    Check ($r.Seen.Count -eq 0) 'no console window showed while registering the shortcut'
    # Opened as Windows opens it at sign-in, while a watcher is running.
    $r = Watch-Flash 'Startup shortcut opened' { Start-Process -FilePath $link }
    Check (@($r.Started | Where-Object { $_ -like 'wscript*' -or $_ -like 'powershell*' -or $_ -like '(ended)*' }).Count -gt 0) 'the shortcut started wscript and PowerShell'
    Check ($r.Seen.Count -eq 0) 'no console window showed when the Startup shortcut was opened'

    # A shortcut made by an older CSI ProMax (powershell.exe, minimised) is changed by the watcher when it starts.
    Keeper @('-Unregister', '-Quiet')
    $shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut($link)
    $shortcut.TargetPath = $powershell; $shortcut.Arguments = $old; $shortcut.WindowStyle = 7; $shortcut.Save()
    [IO.File]::WriteAllText((Join-Path $state 'keep-plugins.txt'), "startup|$folder")
    Copy-Item -LiteralPath $keeperFile -Destination (Join-Path $state 'keep-plugins.ps1') -Force
    Start-Process -FilePath $powershell -ArgumentList $old -WindowStyle Hidden
    Wait-Watcher | Out-Null
    # The watcher rewrites the shortcut, so a read in between can find it empty (release PR 411, 2026-12-02): GetFileName takes that.
    $deadline = (Get-Date).AddSeconds(30)
    do { Start-Sleep -Milliseconds 500; $target = (New-Object -ComObject WScript.Shell).CreateShortcut($link).TargetPath } while ([IO.Path]::GetFileName([string]$target) -ine 'wscript.exe' -and (Get-Date) -lt $deadline)
    Check ([IO.Path]::GetFileName([string]$target) -ieq 'wscript.exe') 'an older Startup shortcut is changed to start through keep-plugins.vbs'

    # 5. -Remove (what uninstall.ps1 runs) deletes the launcher, the shortcut and stops the watcher.
    Keeper @('-Register', '-Quiet', '-Folder', $folder)
    Wait-Watcher | Out-Null
    Keeper @('-Remove', '-Quiet', '-Folder', $folder)
    Check (-not (Test-Path -LiteralPath $vbs)) '-Remove deletes keep-plugins.vbs'
    Check (-not (Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue) -and -not (Test-Path -LiteralPath $link)) '-Remove deletes the task and the shortcut'
    Start-Sleep -Seconds 1
    Check (@(Get-Watchers).Count -eq 0) '-Remove stops the watcher'
}
finally {
    try { Unregister-ScheduledTask -TaskName $control -Confirm:$false -ErrorAction SilentlyContinue } catch { }
    try { & $powershell -NoProfile -ExecutionPolicy Bypass -File $keeperFile -Unregister -Quiet } catch { }
    if (Test-Path -LiteralPath $log) { Write-Host '--- keep-plugins.log'; Get-Content -LiteralPath $log | Select-Object -Last 20 | ForEach-Object { Write-Host "    $_" } }
    if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue }
}
if (-not $controlShown) { Write-Host 'NOTE the control showed no flash on this desktop: what passed here says the starts ran with no window class drawn, not that a person saw nothing.' -ForegroundColor Yellow }
if ($failed -gt 0) { Write-Host "$failed failed" -ForegroundColor Red; exit 1 }
Write-Host 'keep-plugins window: all passed'
