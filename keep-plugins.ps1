# CSI ProMax: keeps "CSI ProMax" in the Tools menu of every ETABS, SAFE and SAP2000 of this Windows user.
#
# Why: a CSI program empties its own plug-in list now and then. ETABS 23 and SAP2000 26 started through their API (a
# test, a script, another tool) write their settings back with "NumberPlugIns=0" when they close, and a program closed
# by force or reset by its own update can do the same. CSI ProMax could put itself back only once it was opened, and
# with the Tools menu entry gone a tester had no way left to open it (2026-11-26). So this small script runs on its
# own, hidden, from the moment the Windows user signs in: once a minute, and as soon as a program closes, it looks at each program's settings file and,
# when CSI ProMax is missing, adds it back under the install line's rule (no other plug-in in the list, a copy of the
# settings file kept beside it first). A program that is open does not hold this up: it reads its lists when it starts
# and writes them only when it closes the normal way, so one that is left open for days, or is closed by force, would
# keep CSI ProMax out of every window opened after it (Ahmed's PC, 2027-01-01). It never starts, closes or licenses a
# program and never touches a model. ETABS 23 and SAP2000 26 keep a second list in <Program>v<number>.settings. In ETABS
# our entry is taken out of it, as one marked hidden there kept CSI ProMax out of the menu (2026-12-31), so ETABS takes it
# from the .ini afresh. SAP2000 26 takes no file from the .ini, so there our entry is kept in that list, with its file,
# and out of the .ini (2027-01-01). Every other plug-in stays. ETABS 23.2 also stops reading its .ini at a
# recent model that is gone, and then leaves out every plug-in the user added: such a model is taken out of the list of
# recent files (2027-01-01), and one on a drive that is not connected comes back with its drive. What it does goes in %LOCALAPPDATA%\CsiProMax\keep-plugins.log.
#
#   keep-plugins.ps1                 one look now, and say what was found
#   keep-plugins.ps1 -Watch          keep looking, once a minute (what the sign-in task runs; one copy at a time)
#   keep-plugins.ps1 -Register       start doing that at every sign-in, from now on (install.ps1 and CSI ProMax do this)
#   keep-plugins.ps1 -Unregister     stop it
#   keep-plugins.ps1 -Remove         stop it and take CSI ProMax out of every Tools menu (uninstall.ps1 does this)
#   -Folder <path>                   the CSI ProMax folder whose plug-in files the menus name (default Documents\CSI ProMax)
# The task and the Startup shortcut start the watcher through keep-plugins.vbs (beside this file), which runs PowerShell
# with no window at all: started directly, Windows PowerShell 5.1 draws its console before -WindowStyle Hidden takes
# effect, and every start flashed a window on screen, once an hour for every user (Ahmed 2026-12-01).
# To keep the menus as they are without uninstalling: put a file named keep-plugins-off.txt in %LOCALAPPDATA%\CsiProMax.
#
# This file is plain ASCII on purpose, and works in Windows PowerShell 5.1 and PowerShell 7.
param(
    [string]$Folder,
    [switch]$Watch,
    [switch]$Register,
    [switch]$Unregister,
    [switch]$Remove,
    [switch]$PassThru,      # with -Remove: what was found per program comes back as objects (install.ps1 says it)
    [switch]$Quiet,
    [int]$Every = 60,
    # For tests: folders that stand in for %LOCALAPPDATA%\Computers and Structures and %LOCALAPPDATA%\CsiProMax.
    [string]$SettingsRoot,
    [string]$StateRoot,
    [switch]$NoProcessCheck,
    # For tests: write keep-plugins.vbs and say how the watcher is started (-ScriptHost yes|no stands in for this PC's
    # Windows Script Host), and -NoTask registers the Startup shortcut as a PC that allows no scheduled task would.
    [switch]$Launcher,
    [ValidateSet('', 'yes', 'no')][string]$ScriptHost = '',
    [switch]$NoTask
)

$ErrorActionPreference = 'Stop'
$menuText = 'CSI ProMax'
$taskName = 'CSI ProMax keeps its Tools menu'
$plugins = @(
    [pscustomobject]@{ Program = 'ETABS'; Name = 'CsiProMaxPlugin'; Dll = 'CsiProMaxPlugin.dll'; Oldest = 18 },
    [pscustomobject]@{ Program = 'SAFE'; Name = 'CsiProMaxSafePlugin'; Dll = 'CsiProMaxSafePlugin.dll'; Oldest = 20 },
    [pscustomobject]@{ Program = 'SAP2000'; Name = 'CsiProMaxSapPlugin'; Dll = 'CsiProMaxSapPlugin.dll'; Oldest = 20 }
)
$onWindows = ($PSVersionTable.PSEdition -eq 'Desktop') -or $IsWindows
$local = $env:LOCALAPPDATA
if (-not $local) { try { $local = [Environment]::GetFolderPath('LocalApplicationData') } catch { } }
if (-not $SettingsRoot -and $local) { $SettingsRoot = Join-Path $local 'Computers and Structures' }
if (-not $StateRoot -and $local) { $StateRoot = Join-Path $local 'CsiProMax' }
if (-not $Folder) { try { $Folder = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'CSI ProMax' } catch { } }
if ($Folder) { $Folder = $Folder.TrimEnd('\', '/') }
$logFile = if ($StateRoot) { Join-Path $StateRoot 'keep-plugins.log' } else { $null }

function Say([string]$text) { if (-not $Quiet -and -not $Watch) { Write-Host $text } }

function Note([string]$text) {
    if (-not $logFile) { return }
    try {
        if (-not (Test-Path -LiteralPath $StateRoot)) { New-Item -ItemType Directory -Path $StateRoot -Force | Out-Null }
        $line = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss') + '  ' + $text
        $kept = @()
        if (Test-Path -LiteralPath $logFile) { $kept = @(Get-Content -LiteralPath $logFile | Select-Object -Last 499) }
        [IO.File]::WriteAllLines($logFile, [string[]]($kept + $line))
    } catch { }
}

# The settings file as text, with how to write it back the same way (encoding mark, and bytes kept one to one).
function Read-Settings([string]$ini) {
    $bytes = [IO.File]::ReadAllBytes($ini)
    $skip = 0; $plain = $false
    if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) { $encoding = New-Object Text.UTF8Encoding($false); $skip = 3 }
    elseif ($bytes.Length -ge 2 -and $bytes[0] -eq 0xFF -and $bytes[1] -eq 0xFE) { $encoding = New-Object Text.UnicodeEncoding($false, $false); $skip = 2 }
    else { $encoding = [Text.Encoding]::GetEncoding(28591); $plain = $true }
    @{ Bytes = $bytes; Skip = $skip; Plain = $plain; Encoding = $encoding; Text = $encoding.GetString($bytes, $skip, $bytes.Length - $skip) }
}

function Write-Settings([string]$ini, $read, [string]$text) {
    $backup = $ini + '.before-csi-promax'
    if (-not (Test-Path -LiteralPath $backup)) { Copy-Item -LiteralPath $ini -Destination $backup }
    $body = $read.Encoding.GetBytes($text)
    $out = New-Object byte[] ($read.Skip + $body.Length)
    [Array]::Copy($read.Bytes, 0, $out, 0, $read.Skip)
    [Array]::Copy($body, 0, $out, $read.Skip, $body.Length)
    [IO.File]::WriteAllBytes($ini, $out)
}

# The [PlugIn] part of a settings file: where it starts and ends, the count line, and each PlugIn... line.
function Split-PlugIns([string]$text) {
    $newline = "`n"; if ($text.Contains("`r`n")) { $newline = "`r`n" }
    $lines = New-Object System.Collections.Generic.List[string]
    foreach ($line in ($text -split "`r?`n")) { $lines.Add($line) }
    $start = -1
    for ($i = 0; $i -lt $lines.Count; $i++) { if ($lines[$i] -match '^\s*\[PlugIn\]\s*$') { $start = $i; break } }
    if ($start -lt 0) { return $null }
    $end = $lines.Count
    for ($i = $start + 1; $i -lt $lines.Count; $i++) { if ($lines[$i] -match '^\s*\[') { $end = $i; break } }
    $countAt = -1; $count = -1; $indent = ' '; $entries = @(); $paths = @()
    for ($i = $start + 1; $i -lt $end; $i++) {
        if ($lines[$i] -match '^(\s*)NumberPlugIns\s*=\s*(\d+)\s*$') {
            if ($countAt -ge 0) { return $null }
            $countAt = $i; $indent = $Matches[1]; $count = [int]$Matches[2]
        }
        elseif ($lines[$i] -match '^\s*PlugIn\w*\s*=') {
            $entries += $i
            if ($lines[$i] -match '^\s*PlugInPath\w*\s*=\s*(.*?)\s*$') { $paths += $Matches[1].Trim('"') }
        }
    }
    if ($countAt -lt 0) { return $null }
    @{ Lines = $lines; Newline = $newline; Start = $start; End = $end; CountAt = $countAt; Count = $count; Indent = $indent; Entries = $entries; Paths = $paths }
}

function Join-PlugIns($split, [string[]]$section) {
    $lines = $split.Lines
    $kept = @()
    for ($i = $split.Start + 1; $i -lt $split.End; $i++) { if ($i -ne $split.CountAt -and ($split.Entries -notcontains $i)) { $kept += $lines[$i] } }
    $all = @()
    if ($split.Start -gt 0) { $all += $lines.GetRange(0, $split.Start) }
    $all += @($lines[$split.Start]) + $section + $kept
    if ($split.End -lt $lines.Count) { $all += $lines.GetRange($split.End, $lines.Count - $split.End) }
    $all -join $split.Newline
}

function Leaf([string]$path) { ($path -split '[\\/]')[-1] }

# CSI ProMax in the list, naming $path once. The same rule as install.ps1 and the Tools menu repair in CSI ProMax:
# a list with another vendor's plug-in in it is never changed, since how several are written is not known.
function Edit-Add([string]$text, [string]$name, [string]$path) {
    $split = Split-PlugIns $text
    if (-not $split) { return @{ Status = 'unknown' } }
    $ours = @($split.Paths | Where-Object { (Leaf $_) -ieq (Leaf $path) })
    if ($ours.Count -gt 0) {
        if ($ours.Count -eq 1 -and $ours[0] -ieq $path) { return @{ Status = 'already' } }
        if ($split.Paths.Count -ne $ours.Count) { return @{ Status = 'others' } }
        $status = 'moved'
    }
    elseif ($split.Count -eq 0 -and $split.Entries.Count -eq 0) { $status = 'added' }
    else { return @{ Status = 'others' } }
    $i = $split.Indent
    @{ Status = $status; Text = (Join-PlugIns $split @(($i + 'NumberPlugIns=1'), ($i + 'PlugInName=' + $name), ($i + 'PlugInMenuText=' + $menuText), ($i + 'PlugInPath=' + $path))) }
}

# CSI ProMax out of the list. Only a list that holds nothing but CSI ProMax is changed (back to NumberPlugIns=0).
function Edit-Remove([string]$text) {
    $split = Split-PlugIns $text
    if (-not $split) { return @{ Status = 'unknown' } }
    $names = @($plugins | ForEach-Object { $_.Dll })
    $ours = @($split.Paths | Where-Object { $names -contains (Leaf $_) })
    if ($ours.Count -eq 0) { return @{ Status = 'absent' } }
    if ($ours.Count -ne $split.Paths.Count) { return @{ Status = 'others' } }
    @{ Status = 'removed'; Text = (Join-PlugIns $split @(($split.Indent + 'NumberPlugIns=0'))) }
}

# The program's second list, the PlugIn element of its .settings file: strings that each hold a plug-in as XML, so
# escaped twice. Our entry is taken out, told by its file, or by its name when it has no path (SAP2000 26 wrote one so,
# 2027-01-01). Every other entry stays as it is. Nothing is returned when there is nothing to take out. The same rule
# as ToolsMenu.cs.
function Edit-SettingsList([string]$text, $plugin) {
    $list = [regex]::Match($text, '(?s)<PlugIn>.*?</PlugIn>')
    if (-not $list.Success) { return $null }
    $kept = $list.Value
    foreach ($m in @([regex]::Matches($list.Value, '(?s)\r?\n?[ \t]*&lt;string&gt;(.*?)&lt;/string&gt;'))) {
        $entry = $m.Groups[1].Value
        $path = [regex]::Match($entry, '(?s)&amp;lt;m_Path&amp;gt;(.*?)&amp;lt;/m_Path&amp;gt;')
        $file = $path.Groups[1].Value.Trim()
        $name = [regex]::Match($entry, '(?s)&amp;lt;m_name&amp;gt;(.*?)&amp;lt;/m_name&amp;gt;').Groups[1].Value.Trim()
        if ($file) { if ((Leaf $file) -ine $plugin.Dll) { continue } }
        elseif ($name -ine $plugin.Name) { continue }
        $kept = $kept.Replace($m.Value, '')
    }
    if ($kept -ceq $list.Value) { return $null }
    $kept = [regex]::Replace($kept, '(&lt;ArrayOfString[^&]*)&gt;\s*&lt;/ArrayOfString&gt;', '$1 /&gt;')
    $text.Substring(0, $list.Index) + $kept + $text.Substring($list.Index + $list.Length)
}

# True for a file on a fixed drive of this PC that is not there. A name with letters outside plain ASCII may be read
# wrong here, so it counts as there.
function Test-Gone([string]$file) {
    if ($file -notmatch '^[A-Za-z]:\\[ -~]*$') { return $false }
    try { $drive = New-Object IO.DriveInfo($file.Substring(0, 1)); ($drive.DriveType -eq 'Fixed') -and $drive.IsReady -and -not [IO.File]::Exists($file) } catch { $false }
}

# True for a file named by a drive letter that is not there now, as its drive (a stick, a network drive) is not connected.
# A drive that is not there is asked for once a look: a network drive can take seconds to say no. A file named by its
# server (\\server\...) is left, as asking for it could wait long. The same rule as ToolsMenu.cs.
function Test-Away([string]$file) {
    if (-not $onWindows -or $file -notmatch '^[A-Za-z]:\\[ -~]+$' -or (Test-Gone $file)) { return $false }
    $root = $file.Substring(0, 3)
    if (-not $script:drives.ContainsKey($root)) { $script:drives[$root] = [IO.Directory]::Exists($root) }
    -not ($script:drives[$root] -and [IO.File]::Exists($file))
}
$script:drives = @{}

# The .ini's text with these files in the first empty places of the recent list; one that is listed already, or finds no
# place, is passed over.
function Add-Recent([string]$text, [string[]]$files) {
    foreach ($file in $files) {
        $lines = @([regex]::Matches($text, '(?im)^([ \t]*InputFilePath\d+[ \t]*=)[ \t]*([^\r\n]*?)[ \t]*(?=\r?$)'))
        if (@($lines | Where-Object { $_.Groups[2].Value -eq $file }).Count) { continue }
        $empty = @($lines | Where-Object { $_.Groups[2].Length -eq 0 })
        if (-not $empty.Count) { continue }
        $text = $text.Substring(0, $empty[0].Index) + $empty[0].Groups[1].Value + $file + $text.Substring($empty[0].Index + $empty[0].Length)
    }
    $text
}

# The .ini without the recent models that are gone: the ones that are there move up and the rest is empty, as the
# program writes the list itself. Nothing is returned when none is gone. The same rule as ToolsMenu.cs.
function Edit-Recent([string]$text) {
    $lines = @([regex]::Matches($text, '(?im)^([ \t]*InputFilePath\d+[ \t]*=)[ \t]*([^\r\n]*?)[ \t]*(?=\r?$)'))
    $named = @($lines | ForEach-Object { $_.Groups[2].Value } | Where-Object { $_ })
    $kept = @($named | Where-Object { -not ((Test-Gone $_) -or (Test-Away $_)) })
    if ($kept.Count -eq $named.Count) { return $null }
    for ($i = $lines.Count - 1; $i -ge 0; $i--) {
        $value = ''; if ($i -lt $kept.Count) { $value = $kept[$i] }
        $text = $text.Substring(0, $lines[$i].Index) + $lines[$i].Groups[1].Value + $value + $text.Substring($lines[$i].Index + $lines[$i].Length)
    }
    $text
}

# One value of an entry of the .settings list, as text: the entry is XML inside XML inside XML.
function Get-EntryValue([string]$entry, [string]$word) {
    $raw = [regex]::Match($entry, "(?s)&amp;lt;$word&amp;gt;(.*?)&amp;lt;/$word&amp;gt;").Groups[1].Value
    foreach ($i in 1..3) { $raw = $raw.Replace('&lt;', '<').Replace('&gt;', '>').Replace('&quot;', '"').Replace('&apos;', "'").Replace('&amp;', '&') }
    $raw.Trim()
}

function ConvertTo-Xml([string]$text) { $text.Replace('&', '&amp;').Replace('<', '&lt;').Replace('>', '&gt;') }

# The version of a program file ("26.3"), or nothing when it cannot be read.
function Get-Release([string]$program) {
    try { $info = (Get-Item -LiteralPath $program -ErrorAction Stop).VersionInfo; "$($info.FileMajorPart).$($info.FileMinorPart)" } catch { '' }
}

# The .settings text with one entry of ours at the end of its list, shown and naming $path, written as SAP2000 26.3 writes
# one. Its ClassVersion is the one this program gave our entry or another in the list. An empty list, as on a PC where CSI
# ProMax is new, gets 2 when the program is SAP2000 26.3, the version seen to write 2 itself: with 1 it ends while
# starting (2027-01-01). For any other version nothing is returned then; it writes one itself, without the file, when it
# closes after a start with our line in the .ini, and the next look gives that one its file. The same rule as ToolsMenu.cs.
function Edit-SettingsAdd([string]$text, $plugin, [string]$path) {
    $version = $null
    foreach ($m in [regex]::Matches([regex]::Match($text, '(?s)<PlugIn>.*?</PlugIn>').Value, '(?s)&lt;string&gt;(.*?)&lt;/string&gt;')) {
        $entry = $m.Groups[1].Value
        $named = Get-EntryValue $entry 'm_Path'
        if ($named) { $ours = (Leaf $named) -ieq $plugin.Dll } else { $ours = (Get-EntryValue $entry 'm_name') -ieq $plugin.Name }
        if ($ours -or $null -eq $version) { $version = Get-EntryValue $entry 'ClassVersion' }
        if ($ours) { break }
    }
    if ($null -eq $version) {
        $installed = [regex]::Match($text, '<DefaultFunctionPath>\s*(.*?)\s*</DefaultFunctionPath>').Groups[1].Value.Replace('&amp;', '&')
        if ($installed -and (Get-Release ($installed.TrimEnd('\') + '\SAP2000.exe')) -eq '26.3') { $version = '2' }
    }
    if ($version -notmatch '^\d+$') { return $null }
    $info = 'CSI ProMax: an AI assistant beside SAP2000. Ask about the model, read results and design from SAP2000, and add or change joints, frames, areas, supports and loads. It runs on Claude Code on your own Claude plan.'
    $without = Edit-SettingsList $text $plugin
    if ($without) { $text = $without }
    $list = [regex]::Match($text, '(?s)<PlugIn>.*?</PlugIn>')
    if (-not $list.Success) { return $null }
    $inner = '<?xml version="1.0" encoding="utf-8"?><PlugIn><ClassID>S_PlugIn</ClassID><ClassVersion>' + $version + '</ClassVersion><m_name>' + $plugin.Name + '</m_name><m_Path>' + (ConvertTo-Xml $path) + '</m_Path><m_Text>' + $menuText + '</m_Text><m_found>true</m_found><m_Info>' + $info + '</m_Info><m_Hide>false</m_Hide></PlugIn>'
    $entry = '  ' + (ConvertTo-Xml ('<string>' + [char]0xFEFF + (ConvertTo-Xml $inner) + '</string>')) + "`r`n"
    $held = [regex]::Replace($list.Value, '(&lt;ArrayOfString[^&]*?)\s*/&gt;', "`$1&gt;`r`n&lt;/ArrayOfString&gt;")
    $at = $held.LastIndexOf('&lt;/ArrayOfString&gt;', [StringComparison]::Ordinal)
    if ($at -lt 0) { return $null }
    $text.Substring(0, $list.Index) + $held.Substring(0, $at) + $entry + $held.Substring($at) + $text.Substring($list.Index + $list.Length)
}

# A program that goes by the list in its .settings file: 'already', 'added', 'shown' (put right) or 'open' (must wait).
# SAP2000 26.3 takes only the name from a line of ours in its .ini, not the file, and then cannot open CSI ProMax
# (2027-01-01): from 26 on our entry, with its file, is kept there and out of the .ini. In an older SAP2000 whose own list
# shows CSI ProMax with its file it is left so; otherwise nothing is returned and the .ini names it, as in ETABS and SAFE.
function Set-ByItsList($item, [string]$path) {
    if ($item.Plugin.Program -ne 'SAP2000') { return $null }
    foreach ($file in @(Get-ChildItem -LiteralPath (Split-Path -Parent $item.Ini) -File -Filter "$($item.Plugin.Program)*.settings" -ErrorAction SilentlyContinue | Sort-Object Name)) {
        $read = Read-Settings $file.FullName
        $list = [regex]::Match($read.Text, '(?s)<PlugIn>.*?</PlugIn>')
        if (-not $list.Success) { continue }
        $ours = @(); $shown = $false
        foreach ($m in [regex]::Matches($list.Value, '(?s)&lt;string&gt;(.*?)&lt;/string&gt;')) {
            $named = Get-EntryValue $m.Groups[1].Value 'm_Path'
            if ($named) { if ((Leaf $named) -ine $item.Plugin.Dll) { continue } }
            elseif ((Get-EntryValue $m.Groups[1].Value 'm_name') -ine $item.Plugin.Name) { continue }
            $ours += $named
            $shown = ($named -ieq $path) -and ((Get-EntryValue $m.Groups[1].Value 'm_Hide') -ine 'true')
        }
        if ($ours.Count -ne 1) { $shown = $false }
        if (-not $shown -and ($item.Number -lt 26)) { return $null }
        $edited = $null
        if (-not $shown) {
            if ($read.Plain) { return $null }   # no encoding mark: our entry cannot be written safely
            $edited = Edit-SettingsAdd $read.Text $item.Plugin $path
            if (-not $edited) { return $null }
        }
        $iniRead = Read-Settings $item.Ini
        $removed = Edit-Remove $iniRead.Text
        if (-not $edited -and -not $removed.Text) { return 'already' }
        if ($edited -and (Test-Busy $item $file.FullName)) { return 'open' }
        if ($removed.Text -and (Test-Busy $item $item.Ini)) { return 'open' }
        if ($edited) { Write-Settings $file.FullName $read $edited }
        if ($removed.Text) { Write-Settings $item.Ini $iniRead $removed.Text }
        if ($edited -and $ours.Count -eq 0) { return 'added' }
        return 'shown'
    }
    $null
}

# One program's .settings files with our entry taken out: 'shown' when one was changed, 'open' when it must wait,
# nothing when there was nothing to do. -Removing: for an uninstall, which waits until the program is closed.
function Clear-SettingsList($item, [switch]$Removing) {
    $done = $null
    foreach ($file in @(Get-ChildItem -LiteralPath (Split-Path -Parent $item.Ini) -File -Filter "$($item.Plugin.Program)*.settings" -ErrorAction SilentlyContinue)) {
        $read = Read-Settings $file.FullName
        $edited = Edit-SettingsList $read.Text $item.Plugin
        if (-not $edited) { continue }
        if ($Removing) { if (Test-Open $item.Plugin.Program $item.Number) { return 'open' } }
        elseif (Test-Busy $item $file.FullName) { return 'open' }
        Write-Settings $file.FullName $read $edited
        $done = 'shown'
    }
    $done
}

# True when a settings file must wait: its program is open and wrote the file in the last seconds, so it may be writing
# still. Asked after the file was read, so a write in between is seen too, and what the program wrote is never lost.
function Test-Busy($item, [string]$file) {
    (((Get-Date).ToUniversalTime() - (Get-Item -LiteralPath $file).LastWriteTimeUtc).TotalSeconds -lt 20) -and (Test-Open $item.Plugin.Program $item.Number)
}

# True when this version of the program is open, or may be. A process with no titled window that started more than ten minutes ago was
# left behind by a program that hung on closing, and does not count.
function Test-Open([string]$program, [int]$number) {
    if ($NoProcessCheck) { return $false }
    foreach ($process in @(Get-Process -Name $program -ErrorAction SilentlyContinue)) {
        $window = $false; $old = $false
        try { $window = ($process.MainWindowHandle -ne 0) -and [bool]$process.MainWindowTitle } catch { $window = $true }
        try { $old = ((Get-Date) - $process.StartTime).TotalMinutes -gt 10 } catch { $old = $false }
        if (-not $window -and $old) { continue }
        $file = $null
        try { $file = $process.Path } catch { }
        if (-not $file) { return $true }
        if ($file -match ('[\\/]' + [regex]::Escape($program) + ' ?(\d+)[\\/]')) { if ([int]$Matches[1] -eq $number) { return $true } }
        else { return $true }
    }
    $false
}

# Every settings file of every ETABS, SAFE and SAP2000 of this user, with its plug-in and label ("ETABS 23").
function Find-Settings {
    $found = @()
    if (-not $SettingsRoot -or -not (Test-Path -LiteralPath $SettingsRoot)) { return $found }
    foreach ($directory in @(Get-ChildItem -LiteralPath $SettingsRoot -Directory -ErrorAction SilentlyContinue)) {
        if ($directory.Name -notmatch '^(ETABS|SAFE|SAP2000) (\d+)$') { continue }
        $programName = $Matches[1]; $number = [int]$Matches[2]
        $plugin = $plugins | Where-Object { $_.Program -ieq $programName } | Select-Object -First 1
        if ($number -lt $plugin.Oldest -or $number -gt 99) { continue }
        foreach ($ini in @(Get-ChildItem -LiteralPath $directory.FullName -File -Filter "$($plugin.Program)*.ini" -ErrorAction SilentlyContinue)) {
            $found += [pscustomobject]@{ Label = "$($plugin.Program) $number"; Plugin = $plugin; Number = $number; Ini = $ini.FullName }
        }
    }
    @($found | Sort-Object { $_.Plugin.Program }, Number)
}

function Test-Installed { if (-not $Folder) { return $false }; foreach ($p in $plugins) { if (-not (Test-Path -LiteralPath (Join-Path $Folder $p.Dll))) { return $false } }; $true }

# Remembered per settings file between looks, so the log says once that a program is open and the list waits for it.
$script:waiting = @{}

# True on a PC that has CSI ProMax without the AI chat (ai.txt says off): that is the Engine alone, with nothing in the
# Tools menu of any CSI program (Ahmed 2027-01-02: "the one without AI becomes just engine only").
function Test-EngineOnly {
    $file = if ($StateRoot) { Join-Path $StateRoot 'ai.txt' } else { $null }
    if (-not $file -or -not (Test-Path -LiteralPath $file)) { return $false }
    try { @('off', 'no', 'false', '0', 'no-ai', 'noai') -contains ([IO.File]::ReadAllText($file)).Trim().ToLowerInvariant() } catch { $false }
}

# One look at every program: CSI ProMax added back where it is missing.
function Invoke-Look {
    if (Test-EngineOnly) { Say 'This PC has CSI ProMax without the AI chat (the Engine alone), so nothing is added to the Tools menus.'; return @() }
    if ($StateRoot -and (Test-Path -LiteralPath (Join-Path $StateRoot 'keep-plugins-off.txt'))) { Say 'keep-plugins-off.txt is there, so the Tools menus are left as they are.'; return @() }
    if (-not (Test-Installed)) { Say "CSI ProMax's plug-in files are not in $Folder, so no Tools menu is changed."; return @() }
    $results = @()
    foreach ($item in (Find-Settings)) {
        $path = Join-Path $Folder $item.Plugin.Dll
        $status = 'unknown'
        try {
            $read = Read-Settings $item.Ini
            $listed = Set-ByItsList $item $path
            if ($listed) {
                $status = $listed
                if ($status -eq 'added') { Note "$($item.Label): CSI ProMax was missing from the Tools menu and is added back, in the list in its .settings file, which is the one this program goes by." }
                if ($status -eq 'shown') { Note "$($item.Label): its plug-in lists named CSI ProMax without its file, hidden or twice; it is named once now, in the .settings file, for the next start." }
            }
            elseif ($read.Plain -and $path -match '[^\x20-\x7E]') { $status = 'unknown' }
            else {
                $edit = Edit-Add $read.Text $item.Plugin.Name $path
                $status = $edit.Status
                if ($edit.Text) {
                    if (Test-Busy $item $item.Ini) { $status = 'open' }
                    else {
                        $emptied = (Get-Item -LiteralPath $item.Ini).LastWriteTime.ToString('yyyy-MM-dd HH:mm')
                        Write-Settings $item.Ini $read $edit.Text
                        if ($status -eq 'added') { Note "$($item.Label): CSI ProMax was missing from the Tools menu (the program last wrote its settings at $emptied) and is added back. $($item.Ini)" }
                        else { Note "$($item.Label): the Tools menu named another CSI ProMax file, or named it twice, and names $path now, once." }
                    }
                }
                if ($status -eq 'already' -or $status -eq 'added' -or $status -eq 'moved') {
                    $shown = Clear-SettingsList $item
                    if ($shown) { $status = $shown }
                    if ($shown -eq 'shown') { Note "$($item.Label): the program's second list, in its .settings file, named CSI ProMax as well, which can keep it out of the Tools menu; that entry is taken out, and the program takes CSI ProMax from $($item.Ini) at its next start." }
                }
            }
            $read = Read-Settings $item.Ini
            # A recent model on a drive that is not connected is taken out as well, its name is kept beside the .ini, and it
            # is put back once it is there again.
            $script:drives = @{}
            $awayFile = $item.Ini + '.recent-away'
            $keptAway = @(); if ([IO.File]::Exists($awayFile)) { $keptAway = @([IO.File]::ReadAllLines($awayFile) | Where-Object { $_ }) }
            $listed = @([regex]::Matches($read.Text, '(?im)^[ \t]*InputFilePath\d+[ \t]*=[ \t]*([^\r\n]+?)[ \t]*(?=\r?$)') | ForEach-Object { $_.Groups[1].Value })
            $nowAway = @($listed | Where-Object { Test-Away $_ })
            $back = @($keptAway | Where-Object { -not (Test-Gone $_) -and -not (Test-Away $_) })
            $stillAway = @(@($nowAway) + @($keptAway | Where-Object { Test-Away $_ }) | Select-Object -Unique | Select-Object -First 10)
            if ($back.Count -and $status -ne 'open' -and $status -ne 'unknown' -and -not (Test-Busy $item $item.Ini)) {
                $again = Add-Recent $read.Text $back
                if ($again -cne $read.Text) { Write-Settings $item.Ini $read $again; $read = Read-Settings $item.Ini }
                if ($stillAway.Count) { [IO.File]::WriteAllLines($awayFile, [string[]]$stillAway) } else { [IO.File]::Delete($awayFile) }
                Note "$($item.Label): a recent model on a drive that was not connected is there again and is back in its list of recent models: $($back -join '; ')"
            }
            $recent = Edit-Recent $read.Text
            if ($recent -and $status -ne 'open' -and $status -ne 'unknown') {
                if ($status -ne 'added' -and $status -ne 'moved' -and $status -ne 'shown' -and (Test-Busy $item $item.Ini)) { if ($status -eq 'already') { $status = 'open' } }
                else {
                    # The names first: a model is never out of both lists.
                    if ($nowAway.Count) { [IO.File]::WriteAllLines($awayFile, [string[]]$stillAway) }
                    Write-Settings $item.Ini $read $recent
                    if ($status -eq 'already') { $status = 'shown' }
                    Note "$($item.Label): its list of recent models named a file that is gone or on a drive that is not connected, which can keep CSI ProMax out of the Tools menu; that file is taken out of the list (one on a drive comes back with its drive): $(@($listed | Where-Object { (Test-Gone $_) -or (Test-Away $_) }) -join '; ')"
                }
            }
        } catch { $status = 'unknown' }
        if ($status -eq 'open' -and -not $script:waiting[$item.Ini]) { Note "$($item.Label): CSI ProMax is missing from the Tools menu; the program wrote its settings just now, so it is added at the next look." }
        $script:waiting[$item.Ini] = ($status -eq 'open')
        $results += [pscustomobject]@{ Label = $item.Label; Ini = $item.Ini; Status = $status }
    }
    $results
}

function Get-Watchers {
    if (-not $onWindows) { return @() }
    try {
        @(Get-CimInstance Win32_Process -Filter "Name='powershell.exe' OR Name='pwsh.exe'" -ErrorAction Stop |
          Where-Object { $_.ProcessId -ne $PID -and $_.CommandLine -and $_.CommandLine -like '*keep-plugins.ps1*' -and $_.CommandLine -like '*-Watch*' })
    } catch { @() }
}

function Get-StartupLink {
    try { $startup = [Environment]::GetFolderPath('Startup') } catch { return $null }
    if (-not $startup) { return $null }
    Join-Path $startup 'CSI ProMax Tools menu.lnk'
}

function Get-SystemFile([string]$relative, [string]$fallback) {
    if ($env:SystemRoot) { $file = Join-Path $env:SystemRoot $relative; if (Test-Path -LiteralPath $file) { return $file } }
    $fallback
}

# True when this PC runs .vbs files: wscript.exe and VBScript are there, and Windows Script Host is not turned off
# (a company policy can turn it off, and then wscript shows a message box instead of running anything).
function Test-ScriptHost {
    if ($ScriptHost) { return ($ScriptHost -eq 'yes') }
    if (-not $onWindows -or -not $env:SystemRoot) { return $false }
    if (-not (Test-Path -LiteralPath (Join-Path $env:SystemRoot 'System32\wscript.exe'))) { return $false }
    if (-not (Test-Path -LiteralPath (Join-Path $env:SystemRoot 'System32\vbscript.dll'))) { return $false }
    foreach ($hive in 'HKLM', 'HKCU') {
        try {
            $value = (Get-ItemProperty -LiteralPath "$($hive):\Software\Microsoft\Windows Script Host\Settings" -Name Enabled -ErrorAction Stop).Enabled
            if ([string]$value -eq '0') { return $false }
        } catch { }
    }
    $true
}

# How the task, the Startup shortcut and a newer copy of this script start the watcher. Where this PC runs .vbs files:
# wscript.exe (a program with no window of its own) runs keep-plugins.vbs, which starts PowerShell with window style 0,
# so no console window is ever drawn; -WindowStyle Hidden stays on as a second guard. Where it does not: PowerShell
# directly, as before, and then the task has no hourly start (each one would flash a window).
function Get-Launch {
    $target = Join-Path $StateRoot 'keep-plugins.ps1'
    $powershell = Get-SystemFile 'System32\WindowsPowerShell\v1.0\powershell.exe' 'powershell.exe'
    $arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$target`" -Watch -Folder `"$Folder`""
    if (-not (Test-ScriptHost)) { return [pscustomobject]@{ Windowless = $false; Execute = $powershell; Arguments = $arguments; Vbs = $null } }
    $vbs = Join-Path $StateRoot 'keep-plugins.vbs'
    $line = '"' + $powershell + '" ' + $arguments
    $text = "' CSI ProMax: starts keep-plugins.ps1 -Watch with no window (written by keep-plugins.ps1 -Register).`r`n" +
        "CreateObject(`"WScript.Shell`").Run `"" + $line.Replace('"', '""') + "`", 0, False`r`n"
    # UTF-16 with its mark, which wscript reads, so a folder with Arabic or other letters is named right.
    $old = $null
    if (Test-Path -LiteralPath $vbs) { try { $old = [IO.File]::ReadAllText($vbs) } catch { } }
    if ($old -ne $text) {
        if (-not (Test-Path -LiteralPath $StateRoot)) { New-Item -ItemType Directory -Path $StateRoot -Force | Out-Null }
        [IO.File]::WriteAllText($vbs, $text, [Text.Encoding]::Unicode)
    }
    $wscript = Get-SystemFile 'System32\wscript.exe' 'wscript.exe'
    # //B: no message box from wscript itself if anything goes wrong.
    [pscustomobject]@{ Windowless = $true; Execute = $wscript; Arguments = "//B //Nologo `"$vbs`""; Vbs = $vbs }
}

function Get-Triggers([bool]$hourly) {
    $user = [Security.Principal.WindowsIdentity]::GetCurrent().Name
    $triggers = @(New-ScheduledTaskTrigger -AtLogOn -User $user)
    # Every hour too, where it starts with no window: the watcher a newer script started in its place is no longer the
    # task's, so this is what brings it back if it was stopped. A start while one is watching ends at once.
    if ($hourly) { try { $triggers += New-ScheduledTaskTrigger -Once -At ((Get-Date).AddMinutes(1)) -RepetitionInterval (New-TimeSpan -Hours 1) } catch { } }
    $triggers
}

function Set-StartupLink([string]$link, $launch) {
    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut($link)
    $shortcut.TargetPath = $launch.Execute
    $shortcut.Arguments = $launch.Arguments
    $shortcut.WindowStyle = 7
    $shortcut.Description = 'CSI ProMax: keeps CSI ProMax in the Tools menu of ETABS, SAFE and SAP2000'
    $shortcut.Save()
}

function Remove-Launcher {
    if (-not $StateRoot) { return }
    $vbs = Join-Path $StateRoot 'keep-plugins.vbs'
    if (Test-Path -LiteralPath $vbs) { try { Remove-Item -LiteralPath $vbs -Force } catch { } }
}

# A PC set up by an older CSI ProMax: its task (or Startup shortcut) starts powershell.exe directly and flashes a
# window every hour. Called when the watcher starts: the task's action (and, with no window possible, its triggers)
# or the shortcut is changed in place. The watcher that is running is left running.
function Repair-Start {
    if (-not $onWindows -or -not $StateRoot) { return }
    $mark = Join-Path $StateRoot 'keep-plugins.txt'
    if (-not (Test-Path -LiteralPath $mark)) { return }
    $how = (([IO.File]::ReadAllText($mark)).Trim() -split '\|')[0]
    $launch = Get-Launch
    if ($how -eq 'task' -and (Get-Command Get-ScheduledTask -ErrorAction SilentlyContinue)) {
        $task = Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
        if (-not $task) { return }
        $runs = @($task.Actions | ForEach-Object { Leaf ([string]$_.Execute).Trim('"') })
        $direct = @($runs | Where-Object { $_ -ieq 'powershell.exe' -or $_ -ieq 'pwsh.exe' }).Count -gt 0
        $hourly = @($task.Triggers | Where-Object { $_.Repetition -and $_.Repetition.Interval }).Count -gt 0
        try {
            if ($launch.Windowless -and $direct) {
                Set-ScheduledTask -TaskName $taskName -Action (New-ScheduledTaskAction -Execute $launch.Execute -Argument $launch.Arguments) -ErrorAction Stop | Out-Null
                Note 'The sign-in task started PowerShell directly, which flashed a window on screen every hour; it starts it through keep-plugins.vbs now, with no window.'
            }
            elseif (-not $launch.Windowless -and $hourly) {
                Set-ScheduledTask -TaskName $taskName -Trigger (Get-Triggers $false) -ErrorAction Stop | Out-Null
                Note 'This PC runs no .vbs files, so the sign-in task starts PowerShell directly; its hourly start, which flashed a window, is taken off.'
            }
        } catch { Note "The sign-in task could not be changed to start with no window: $($_.Exception.Message)" }
    }
    elseif ($how -eq 'startup' -and $launch.Windowless) {
        $link = Get-StartupLink
        if (-not $link -or -not (Test-Path -LiteralPath $link)) { return }
        try {
            $target = (New-Object -ComObject WScript.Shell).CreateShortcut($link).TargetPath
            if ((Leaf $target) -ieq 'powershell.exe' -or (Leaf $target) -ieq 'pwsh.exe') {
                Set-StartupLink $link $launch
                Note 'The Startup shortcut started PowerShell directly, which flashed a window; it starts it through keep-plugins.vbs now, with no window.'
            }
        } catch { Note "The Startup shortcut could not be changed to start with no window: $($_.Exception.Message)" }
    }
}

function Invoke-Unregister {
    if (-not $onWindows) { Remove-Launcher; return }
    foreach ($watcher in (Get-Watchers)) { try { Stop-Process -Id $watcher.ProcessId -Force -ErrorAction Stop } catch { } }
    if (Get-Command Unregister-ScheduledTask -ErrorAction SilentlyContinue) {
        try { if (Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue) { Unregister-ScheduledTask -TaskName $taskName -Confirm:$false -ErrorAction Stop } } catch { }
    }
    $link = Get-StartupLink
    if ($link -and (Test-Path -LiteralPath $link)) { try { Remove-Item -LiteralPath $link -Force } catch { } }
    if ($StateRoot) { $mark = Join-Path $StateRoot 'keep-plugins.txt'; if (Test-Path -LiteralPath $mark) { try { Remove-Item -LiteralPath $mark -Force } catch { } } }
    Remove-Launcher
}

function Invoke-Register {
    if (-not $onWindows) { Say 'The sign-in task is for Windows.'; return }
    if (-not (Test-Path -LiteralPath $StateRoot)) { New-Item -ItemType Directory -Path $StateRoot -Force | Out-Null }
    # The task runs a copy kept in %LOCALAPPDATA%\CsiProMax, which every version of CSI ProMax keeps up to date.
    $target = Join-Path $StateRoot 'keep-plugins.ps1'
    if ($PSCommandPath -and ($PSCommandPath -ine $target)) { Copy-Item -LiteralPath $PSCommandPath -Destination $target -Force }
    if (-not (Test-Path -LiteralPath $target)) { throw "There is no $target to run." }
    $launch = Get-Launch
    foreach ($watcher in (Get-Watchers)) { try { Stop-Process -Id $watcher.ProcessId -Force -ErrorAction Stop } catch { } }
    $how = $null
    if (-not $NoTask -and (Get-Command Register-ScheduledTask -ErrorAction SilentlyContinue)) {
        try {
            $user = [Security.Principal.WindowsIdentity]::GetCurrent().Name
            $action = New-ScheduledTaskAction -Execute $launch.Execute -Argument $launch.Arguments
            # At sign-in, and every hour after when that starts with no window (Get-Triggers).
            $triggers = Get-Triggers $launch.Windowless
            $settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable -MultipleInstances IgnoreNew -ExecutionTimeLimit ([TimeSpan]::Zero) -Hidden
            $principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Limited
            Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $triggers -Settings $settings -Principal $principal `
                -Description 'Adds CSI ProMax back to the Tools menu of ETABS, SAFE and SAP2000 when a program has emptied its plug-in list. Never starts or changes a program or a model.' -Force -ErrorAction Stop | Out-Null
            Start-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
            $how = 'task'
            $link = Get-StartupLink
            if ($link -and (Test-Path -LiteralPath $link)) { try { Remove-Item -LiteralPath $link -Force } catch { } }
        } catch { $how = $null }
    }
    if (-not $how) {
        # A PC that does not let its users make scheduled tasks: a shortcut in the user's Startup folder instead, which
        # starts the watcher the same way, with no window.
        $link = Get-StartupLink
        if (-not $link) { throw 'Neither a scheduled task nor a Startup shortcut could be made.' }
        Set-StartupLink $link $launch
        Start-Process -FilePath $launch.Execute -ArgumentList $launch.Arguments -WindowStyle Hidden
        $how = 'startup'
    }
    [IO.File]::WriteAllText((Join-Path $StateRoot 'keep-plugins.txt'), "$how|$Folder")
    Note "Keeping the Tools menus from now on ($how), for $Folder."
    $how
}

# The review packs kept up to date after every analysis and design (CSI ProMax's watcher, dotnet CsiProMax.dll --packs):
# started from here at sign-in only when the engineer turned it on (packs-on.txt in %LOCALAPPDATA%\CsiProMax, made by
# install.ps1 -Packs; off by default since 2026-11-27, as its reads after every run kept ETABS busy for a long time),
# CSI ProMax said where it is (packs.txt: on|dotnet|folder), none runs yet (its mutex Local\CsiProMax.Packs), and
# packs-off.txt is not there. It only reads the programs.
# A program started with no console window at all (CreateNoWindow), not one drawn and then hidden.
function Start-Hidden([string]$file, [string]$arguments, [string]$directory) {
    $info = New-Object Diagnostics.ProcessStartInfo($file, $arguments)
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.WindowStyle = [Diagnostics.ProcessWindowStyle]::Hidden
    if ($directory) { $info.WorkingDirectory = $directory }
    $started = [Diagnostics.Process]::Start($info)
    if ($started) { $started.Dispose() }
}

function Invoke-Packs {
    if (-not $onWindows -or -not $StateRoot) { return }
    $on = Join-Path $StateRoot 'packs.txt'
    if (-not (Test-Path -LiteralPath $on) -or -not (Test-Path -LiteralPath (Join-Path $StateRoot 'packs-on.txt')) -or (Test-Path -LiteralPath (Join-Path $StateRoot 'packs-off.txt'))) { return }
    $parts = @(([IO.File]::ReadAllText($on)).Trim() -split '\|')
    if ($parts.Count -lt 3 -or $parts[0] -ne 'on') { return }
    $dotnet = $parts[1]; $folder = $parts[2]; $dll = Join-Path $folder 'CsiProMax.dll'
    if (-not (Test-Path -LiteralPath $dotnet) -or -not (Test-Path -LiteralPath $dll)) { return }
    $existing = $null
    try { if ([Threading.Mutex]::TryOpenExisting('Local\CsiProMax.Packs', [ref]$existing)) { $existing.Dispose(); return } } catch { return }
    try {
        Start-Hidden $dotnet ('"' + $dll + '" --packs') $folder
        Note 'The review pack watcher is started (packs beside each model after every run and design).'
    } catch { Note "The review pack watcher could not start: $($_.Exception.Message)" }
}

# An update check with no window, once an hour (dotnet CsiProMax.dll --check-update, hidden): with no CSI ProMax window
# or watcher open nothing looked for updates, and 0.4.68 never reached a PC where nobody opened CSI ProMax
# (2026-11-27). It only downloads into %LOCALAPPDATA%\CsiProMax\versions; nothing running is changed or closed.
# updates-off.txt in %LOCALAPPDATA%\CsiProMax stops it.
$script:nextUpdateCheck = (Get-Date).AddMinutes(2)
function Find-Dotnet {
    $packs = if ($StateRoot) { Join-Path $StateRoot 'packs.txt' } else { $null }
    if ($packs -and (Test-Path -LiteralPath $packs)) { $p = @(([IO.File]::ReadAllText($packs)).Trim() -split '\|'); if ($p.Count -ge 2 -and (Test-Path -LiteralPath $p[1])) { return $p[1] } }
    $roots = @()
    if ($env:DOTNET_ROOT) { $roots += $env:DOTNET_ROOT }
    foreach ($pair in @(@($env:ProgramW6432, 'dotnet'), @($env:ProgramFiles, 'dotnet'), @($local, 'Microsoft\dotnet'), @($env:USERPROFILE, '.dotnet'))) { if ($pair[0]) { $roots += (Join-Path $pair[0] $pair[1]) } }
    foreach ($root in $roots) { if (Test-Path -LiteralPath (Join-Path $root 'dotnet.exe')) { return (Join-Path $root 'dotnet.exe') } }
    $found = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($found) { return $found.Source }
    return $null
}
function Invoke-Updates {
    if (-not $onWindows -or -not $Folder -or -not $StateRoot) { return }
    if ((Get-Date) -lt $script:nextUpdateCheck) { return }
    $script:nextUpdateCheck = (Get-Date).AddHours(1)
    if (Test-Path -LiteralPath (Join-Path $StateRoot 'updates-off.txt')) { return }
    $dll = Join-Path $Folder 'CsiProMax.dll'
    $dotnet = Find-Dotnet
    if (-not $dotnet -or -not (Test-Path -LiteralPath $dll)) { return }
    try {
        Start-Hidden $dotnet ('"' + $dll + '" --check-update') $Folder
        Note 'The hourly update check is started.'
    } catch { Note "The update check could not start: $($_.Exception.Message)" }
}

# The CSI programs that run now, by process id.
function Get-Running { (@(Get-Process -Name @($plugins | ForEach-Object { $_.Program }) -ErrorAction SilentlyContinue | ForEach-Object { $_.Id } | Sort-Object)) -join ',' }

# The wait between two looks, cut short when a CSI program has ended: it empties its list as it closes, and one opened
# again 15 seconds later (Ahmed's ETABS, 2026-12-31 07:35:46 and 07:36:01) had read its list before the next look.
# Only the process names are asked for, every 3 seconds, so an idle PC has nothing to do.
function Wait-Look([int]$seconds) {
    $until = (Get-Date).AddSeconds($seconds)
    $before = Get-Running
    while ((Get-Date) -lt $until) {
        Start-Sleep -Seconds 3
        $now = Get-Running
        if (@($before -split ',' | Where-Object { $_ -and (($now -split ',') -notcontains $_) }).Count -gt 0) { return }
        $before = $now
    }
}

function Invoke-Watch {
    $mutex = $null
    if ($onWindows) {
        $mutex = New-Object Threading.Mutex($false, 'Local\CsiProMax.KeepPlugins')
        try { if (-not $mutex.WaitOne(0)) { return } } catch [Threading.AbandonedMutexException] { }
    }
    # Set up by an older CSI ProMax: its task starts PowerShell with a window flash. Changed here, once per start.
    try { Repair-Start } catch { }
    $me = $PSCommandPath
    $stamp = if ($me -and (Test-Path -LiteralPath $me)) { (Get-Item -LiteralPath $me).LastWriteTimeUtc } else { $null }
    try {
        while ($true) {
            try { Invoke-Packs } catch { }
            try { Invoke-Updates } catch { }
            try { Invoke-Look | Out-Null } catch { }
            Wait-Look ([Math]::Max(5, $Every))
            # A newer CSI ProMax replaced this script: the new one takes over.
            if ($stamp -and (Test-Path -LiteralPath $me) -and (Get-Item -LiteralPath $me).LastWriteTimeUtc -ne $stamp) {
                if ($mutex) { $mutex.ReleaseMutex(); $mutex.Dispose(); $mutex = $null }
                $launch = $null
                if ($StateRoot -and $me -ieq (Join-Path $StateRoot 'keep-plugins.ps1')) { try { $launch = Get-Launch } catch { } }
                if ($launch -and $launch.Windowless) { Start-Process -FilePath $launch.Execute -ArgumentList $launch.Arguments -WindowStyle Hidden }
                else {
                    $powershell = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
                    Start-Process -FilePath $powershell -ArgumentList "-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$me`" -Watch -Folder `"$Folder`"" -WindowStyle Hidden
                }
                return
            }
        }
    }
    finally { if ($mutex) { try { $mutex.ReleaseMutex() } catch { }; $mutex.Dispose() } }
}

function Invoke-Remove {
    Invoke-Unregister
    $results = @()
    foreach ($item in (Find-Settings)) {
        $status = 'unknown'
        try {
            $read = Read-Settings $item.Ini
            $edit = Edit-Remove $read.Text
            $status = $edit.Status
            if ($edit.Text) {
                if (Test-Open $item.Plugin.Program $item.Number) { $status = 'open' }
                else { Write-Settings $item.Ini $read $edit.Text; Note "$($item.Label): CSI ProMax is taken out of the Tools menu." }
            }
            if ($status -ne 'open' -and $status -ne 'others') {
                $cleared = Clear-SettingsList $item -Removing
                if ($cleared -eq 'open') { $status = 'open' } elseif ($cleared) { $status = 'removed' }
            }
        } catch { $status = 'unknown' }
        $results += [pscustomobject]@{ Label = $item.Label; Ini = $item.Ini; Status = $status }
    }
    $results
}

function Show($results, [bool]$removing) {
    foreach ($r in $results) {
        $label = $r.Label.PadRight(12)
        switch ($r.Status) {
            'added'   { Say "  $label CSI ProMax was missing from the Tools menu and is added back." }
            'moved'   { Say "  $label CSI ProMax in the Tools menu now names $Folder (once)." }
            'shown'   { Say "  $label Something in the program's own settings could keep CSI ProMax out (a second entry of it, or a recent model that is gone or on a drive that is not connected); it is put right, and it is in the Tools menu again at the next start." }
            'already' { Say "  $label CSI ProMax is in the Tools menu." }
            'removed' { Say "  $label CSI ProMax is taken out of the Tools menu." }
            'absent'  { Say "  $label CSI ProMax is not in the Tools menu." }
            'open'    { if ($removing) { Say "  $label is open: close it and run this again to take CSI ProMax out of its Tools menu." } else { Say "  $label wrote its settings just now: run this again in a minute to add CSI ProMax to its Tools menu." } }
            'others'  { Say "  $label has other plug-ins, so its list is left alone: Tools > Add/Show Plugins to change it by hand." }
            default   { Say "  $label Its settings file was not understood, so it is left alone." }
        }
    }
}

if ($Remove) { $r = @(Invoke-Remove); Show $r $true; if ($PassThru) { $r }; return }
if ($Unregister) { Invoke-Unregister; Say 'CSI ProMax no longer keeps the Tools menus.'; return }
if ($Register) {
    $how = Invoke-Register
    if ($how -eq 'task') { Say "  CSI ProMax keeps itself in the Tools menus from now on (Windows task '$taskName')." }
    elseif ($how) { Say '  CSI ProMax keeps itself in the Tools menus from now on (a shortcut in your Startup folder).' }
    return
}
if ($Watch) { Invoke-Watch; return }
if ($Launcher) { return (Get-Launch) }
$r = @(Invoke-Look); Show $r $false
