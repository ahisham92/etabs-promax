# Tests for keep-plugins.ps1 (CSI ProMax kept in the Tools menus) and uninstall.ps1.
# Run: pwsh -NoProfile -File tests/keep-plugins.Tests.ps1 (also Windows PowerShell 5.1). Made-up settings files only:
# no CSI program, no scheduled task, no download.
#
# The bug these hold (2026-11-26): on a tester's PC CSI ProMax was gone from the Tools menu of the CSI programs. A
# program started through its API writes its settings back with NumberPlugIns=0, and CSI ProMax put itself back only
# once it was opened, which, with the menu entry gone, it no longer could be.
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$repo = Split-Path -Parent $here
$keeperFile = Join-Path $repo 'keep-plugins.ps1'
$keeper = [scriptblock]::Create((Get-Content -Raw -LiteralPath $keeperFile))
$uninstall = [scriptblock]::Create((Get-Content -Raw -LiteralPath (Join-Path $repo 'uninstall.ps1')))
$failed = 0
function Check([bool]$ok, [string]$what) {
    if ($ok) { Write-Host "ok   $what" } else { Write-Host "FAIL $what" -ForegroundColor Red; $script:failed++ }
}
function Text([string]$file) { [Text.Encoding]::GetEncoding(28591).GetString([IO.File]::ReadAllBytes($file)) }
function Settings([string]$folder, [string]$name, [string]$text) {
    $directory = New-Item -ItemType Directory -Force -Path (Join-Path $settings $folder)
    $file = Join-Path $directory.FullName $name
    [IO.File]::WriteAllBytes($file, [Text.Encoding]::GetEncoding(28591).GetBytes($text))
    $file
}

$root = Join-Path ([IO.Path]::GetTempPath()) ('cpm-keep-test-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$settings = Join-Path $root 'Computers and Structures'
$state = Join-Path $root 'CsiProMax'
$folder = Join-Path (Join-Path $root 'Documents') 'CSI ProMax'
New-Item -ItemType Directory -Force -Path $folder | Out-Null
foreach ($name in 'CsiProMax.dll', 'CsiProMaxPlugin.dll', 'CsiProMaxSafePlugin.dll', 'CsiProMaxSapPlugin.dll') { Set-Content -LiteralPath (Join-Path $folder $name) -Value $name -NoNewline }
New-Item -ItemType Directory -Force -Path (Join-Path $folder 'Made in chat') | Out-Null
Set-Content -LiteralPath (Join-Path (Join-Path $folder 'Made in chat') 'pack.epmx') -Value 'kept' -NoNewline
$common = @{ Folder = $folder; SettingsRoot = $settings; StateRoot = $state; NoProcessCheck = $true; Quiet = $true }

try {
    # What a program wrote after it was started through its API: the list emptied (the tester's case).
    $emptied = "[Units]`r`n Force=kN`r`n[PlugIn]`r`n NumberPlugIns=0`r`n`r`n[Graphics]`r`n Colour=1`r`n"
    $etabs = Settings 'ETABS 23' 'ETABS.ini' $emptied
    $safe = Settings 'SAFE 22' 'SAFE.ini' $emptied
    $sap = Settings 'SAP2000 26' 'SAP2000v26.ini' $emptied
    $other = "[PlugIn]`r`n NumberPlugIns=1`r`n PlugInName=Someone.Else`r`n PlugInMenuText=Else`r`n PlugInPath=C:\Else\Else.dll`r`n"
    $else = Settings 'ETABS 21' 'ETABS.ini' $other
    $old = Settings 'ETABS 17' 'ETABS.ini' $emptied

    & $keeper @common
    foreach ($pair in @(@($etabs, 'CsiProMaxPlugin'), @($safe, 'CsiProMaxSafePlugin'), @($sap, 'CsiProMaxSapPlugin'))) {
        $t = Text $pair[0]
        Check ($t -match 'NumberPlugIns=1' -and $t -match ('PlugInName=' + $pair[1] + "`r`n") -and $t.Contains('PlugInPath=' + (Join-Path $folder ($pair[1] + '.dll')))) "an emptied list gets CSI ProMax back: $(Split-Path -Leaf (Split-Path -Parent $pair[0]))"
        Check ($t.Contains("[Graphics]`r`n Colour=1") -and $t.StartsWith("[Units]`r`n Force=kN`r`n[PlugIn]`r`n")) 'the rest of the settings file is kept as it was'
        Check (Test-Path -LiteralPath ($pair[0] + '.before-csi-promax')) 'a copy of the settings file is kept first'
    }
    Check ((Text $else) -eq $other) "a list with another vendor's plug-in is never changed"
    Check ((Text $old) -eq $emptied) 'a program older than the plug-ins support is left alone'
    $log = Get-Content -Raw -LiteralPath (Join-Path $state 'keep-plugins.log')
    Check ($log -match 'ETABS 23: CSI ProMax was missing from the Tools menu \(the program last wrote its settings at ') 'the log says what was added back, and when the program had emptied it'

    # A second look changes nothing (no rewrite every minute).
    $before = (Get-Item -LiteralPath $etabs).LastWriteTimeUtc
    Start-Sleep -Milliseconds 1100
    & $keeper @common
    Check ((Get-Item -LiteralPath $etabs).LastWriteTimeUtc -eq $before) 'a list that has CSI ProMax is not written again'

    # Emptied again (the program was started through its API once more): put back again.
    [IO.File]::WriteAllBytes($sap, [Text.Encoding]::GetEncoding(28591).GetBytes($emptied))
    & $keeper @common
    Check ((Text $sap) -match 'PlugInName=CsiProMaxSapPlugin') 'emptied a second time, it is put back a second time'

    # An open program does not hold the repair up (Ahmed's PC, 2027-01-01: a spare ETABS stays open all day), only one
    # that wrote the file in the last seconds. None is open in the test, so a stand-in says so.
    $source = Get-Content -Raw -LiteralPath $keeperFile
    Check ($source -match "if \(Test-Busy \`$item \`$item.Ini\) \{ \`$status = 'open' \}") 'a file the open program wrote just now waits'
    & {
        . ([scriptblock]::Create([regex]::Match($source, '(?s)function Test-Busy.*?\r?\n\}').Value))
        $item = [pscustomobject]@{ Plugin = [pscustomobject]@{ Program = 'ETABS' }; Number = 23 }
        $script:openNow = $true
        function Test-Open { $script:openNow }
        (Get-Item -LiteralPath $etabs).LastWriteTimeUtc = (Get-Date).ToUniversalTime()
        Check (Test-Busy $item $etabs) 'written just now by an open program: it waits'
        $script:openNow = $false
        Check (-not (Test-Busy $item $etabs)) 'written just now and closed: it is put right at once'
        $script:openNow = $true
        (Get-Item -LiteralPath $etabs).LastWriteTimeUtc = (Get-Date).ToUniversalTime().AddMinutes(-1)
        Check (-not (Test-Busy $item $etabs)) 'open, and not written for a minute: it is put right while it is open'
    }

    # The off switch.
    [IO.File]::WriteAllBytes($etabs, [Text.Encoding]::GetEncoding(28591).GetBytes($emptied))
    Set-Content -LiteralPath (Join-Path $state 'keep-plugins-off.txt') -Value 'off'
    & $keeper @common
    Check ((Text $etabs) -eq $emptied) 'keep-plugins-off.txt leaves the menus as they are'
    Remove-Item -LiteralPath (Join-Path $state 'keep-plugins-off.txt')

    # No plug-in files in the folder (CSI ProMax deleted by hand): nothing is added that would name missing files.
    $gone = Join-Path $root 'Nowhere'
    & $keeper -Folder $gone -SettingsRoot $settings -StateRoot $state -NoProcessCheck -Quiet
    Check ((Text $etabs) -eq $emptied) 'with no plug-in files there, no Tools menu is changed'

    # A list naming an old copy elsewhere is made to name this folder, once.
    $moved = Settings 'ETABS 22' 'ETABS.ini' "[PlugIn]`r`n NumberPlugIns=1`r`n PlugInName=CsiProMaxPlugin`r`n PlugInMenuText=CSI ProMax`r`n PlugInPath=C:\Old place\CsiProMaxPlugin.dll`r`n"
    & $keeper @common
    $t = Text $moved
    Check ($t.Contains('PlugInPath=' + (Join-Path $folder 'CsiProMaxPlugin.dll')) -and -not $t.Contains('Old place')) 'an entry naming another copy names this install now'

    # ETABS 23 and SAP2000 26 keep a second list in a .settings file. On Ahmed's PC (2026-12-31) it held CSI ProMax with
    # m_Hide true, and the Tools menu left it out although the .ini named it. The text is as ETABS 23.2 wrote it.
    function Entry([string]$name, [string]$path, [string]$hide) {
        "  &lt;string&gt;" + [char]0xFEFF + "&amp;lt;?xml version=`"1.0`" encoding=`"utf-8`"?&amp;gt;&amp;lt;PlugIn&amp;gt;&amp;lt;ClassID&amp;gt;S_PlugIn&amp;lt;/ClassID&amp;gt;&amp;lt;ClassVersion&amp;gt;1&amp;lt;/ClassVersion&amp;gt;&amp;lt;m_name&amp;gt;$name&amp;lt;/m_name&amp;gt;&amp;lt;m_Path&amp;gt;$path&amp;lt;/m_Path&amp;gt;&amp;lt;m_Text&amp;gt;CSI ProMax&amp;lt;/m_Text&amp;gt;&amp;lt;m_found&amp;gt;false&amp;lt;/m_found&amp;gt;&amp;lt;m_Info /&amp;gt;&amp;lt;m_Hide&amp;gt;$hide&amp;lt;/m_Hide&amp;gt;&amp;lt;/PlugIn&amp;gt;&lt;/string&gt;`r`n"
    }
    $xmlHead = "<?xml version=`"1.0`" encoding=`"utf-8`"?>`r`n<Settings>`r`n  <Plugin1Name>`r`n  </Plugin1Name>`r`n  <PlugIn>&lt;?xml version=`"1.0`" encoding=`"utf-16`"?&gt;`r`n&lt;ArrayOfString xmlns:xsi=`"http://www.w3.org/2001/XMLSchema-instance`" xmlns:xsd=`"http://www.w3.org/2001/XMLSchema`""
    $xmlTail = "</PlugIn>`r`n  <trackAnalytics>True</trackAnalytics>`r`n</Settings>"
    $mark = New-Object Text.UTF8Encoding($true)
    $inUse = Join-Path $folder 'CsiProMaxPlugin.dll'
    $xml = Join-Path (Split-Path -Parent $etabs) 'ETABSv23.settings'
    $hidden = $xmlHead + "&gt;`r`n" + (Entry 'CsiProMaxPlugin' $inUse 'true') + '&lt;/ArrayOfString&gt;' + $xmlTail
    [IO.File]::WriteAllText($xml, $hidden, $mark)
    & $keeper @common
    Check ([IO.File]::ReadAllText($xml) -ceq ($xmlHead + ' /&gt;' + $xmlTail)) 'an entry of ours marked hidden is taken out of the .settings file, and the rest of it is kept'
    Check ([IO.File]::ReadAllBytes($xml)[0] -eq 0xEF) 'the .settings file keeps its encoding mark'
    Check ([IO.File]::ReadAllText($xml + '.before-csi-promax') -ceq $hidden) 'a copy of the .settings file is kept first'
    Check ((Text $etabs) -match 'PlugInName=CsiProMaxPlugin') 'and the .ini names CSI ProMax, for the program to take in again'
    Check ((Get-Content -Raw -LiteralPath (Join-Path $state 'keep-plugins.log')) -match "ETABS 23: the program's second list, in its .settings file, named CSI ProMax as well") 'the log says so'
    $theirs = Entry 'Else' 'C:\Else\Else.dll' 'true'
    $shownText = $xmlHead + "&gt;`r`n" + $theirs + (Entry 'CsiProMaxPlugin' $inUse 'false') + '&lt;/ArrayOfString&gt;' + $xmlTail
    [IO.File]::WriteAllText($xml, $shownText, $mark)
    & $keeper @common
    Check ([IO.File]::ReadAllText($xml) -ceq ($xmlHead + "&gt;`r`n" + $theirs + '&lt;/ArrayOfString&gt;' + $xmlTail)) "an entry of ours that is not hidden is taken out too, and another vendor's stays as it is"
    # SAP2000 26.3 takes only the name from our line in its .ini, not the file, and cannot open CSI ProMax then
    # (2027-01-01): from 26 on it is named, with its file, in .settings and not in the .ini.
    $sapXml = Join-Path (Split-Path -Parent $sap) 'SAP2000v26.settings'
    $noPath = (Entry 'CsiProMaxSapPlugin' 'x' 'false').Replace('&amp;lt;m_Path&amp;gt;x&amp;lt;/m_Path&amp;gt;', '&amp;lt;m_Path /&amp;gt;')
    $elseNoPath = $noPath.Replace('CsiProMaxSapPlugin', 'Else')
    $right = (Entry 'CsiProMaxSapPlugin' (Join-Path $folder 'CsiProMaxSapPlugin.dll') 'false').Replace('m_found&amp;gt;false', 'm_found&amp;gt;true').Replace('&amp;lt;m_Info /&amp;gt;', '&amp;lt;m_Info&amp;gt;' + [regex]::Match((Get-Content -Raw -LiteralPath $keeperFile), "info = '(.*?)'").Groups[1].Value + '&amp;lt;/m_Info&amp;gt;')
    $want = $xmlHead + "&gt;`r`n" + $elseNoPath + $right + '&lt;/ArrayOfString&gt;' + $xmlTail
    foreach ($start in @(@('with no path', ($elseNoPath + $noPath)), @('missing', $elseNoPath), @('twice', ($elseNoPath + $right + $right)))) {
        [IO.File]::WriteAllText($sapXml, ($xmlHead + "&gt;`r`n" + $start[1] + '&lt;/ArrayOfString&gt;' + $xmlTail), $mark)
        & $keeper @common
        Check (([IO.File]::ReadAllText($sapXml) -ceq $want) -and ((Text $sap) -ceq $emptied)) "SAP2000 26, ours $($start[0]) in the list: named once with its file there, out of the .ini, and another plug-in with no path stays"
    }
    # Its own ClassVersion is kept, and with no entry to go by one is made only for SAP2000 26.3: a wrong one makes it end.
    [IO.File]::WriteAllText($sapXml, ($xmlHead + "&gt;`r`n" + $noPath.Replace('ClassVersion&amp;gt;1', 'ClassVersion&amp;gt;2') + '&lt;/ArrayOfString&gt;' + $xmlTail), $mark)
    & $keeper @common
    Check ([IO.File]::ReadAllText($sapXml) -ceq ($xmlHead + "&gt;`r`n" + $right.Replace('ClassVersion&amp;gt;1', 'ClassVersion&amp;gt;2') + '&lt;/ArrayOfString&gt;' + $xmlTail)) 'SAP2000 26: the entry keeps the ClassVersion SAP2000 gave it'
    [IO.File]::WriteAllText($sapXml, ($xmlHead + ' /&gt;' + $xmlTail), $mark)
    & $keeper @common
    Check (([IO.File]::ReadAllText($sapXml) -ceq ($xmlHead + ' /&gt;' + $xmlTail)) -and ((Text $sap) -match 'PlugInName=CsiProMaxSapPlugin')) 'SAP2000 26: with no entry to go by none is made up, and the .ini names CSI ProMax'
    [IO.File]::WriteAllText($sapXml, $want, $mark)
    & $keeper @common
    Check (([IO.File]::ReadAllText($sapXml) -ceq $want) -and ((Text $sap) -ceq $emptied)) 'SAP2000 26: a second look changes neither file'
    $source = Get-Content -Raw -LiteralPath $keeperFile
    # A PC where CSI ProMax is new: SAP2000 26.3's empty list gets the whole entry, so the first click works.
    & {
        $tree = [Management.Automation.Language.Parser]::ParseInput($source, [ref]$null, [ref]$null)
        foreach ($f in $tree.FindAll({ $args[0] -is [Management.Automation.Language.FunctionDefinitionAst] -and $args[0].Name -in 'Edit-SettingsList', 'Get-EntryValue', 'ConvertTo-Xml', 'Edit-SettingsAdd', 'Leaf' }, $true)) { . ([scriptblock]::Create($f.Extent.Text)) }
        $menuText = 'CSI ProMax'
        $ours = @{ Program = 'SAP2000'; Name = 'CsiProMaxSapPlugin'; Dll = 'CsiProMaxSapPlugin.dll' }
        $at = $xmlTail.Replace('</Settings>', "  <DefaultFunctionPath>C:\CSI\SAP2000 26\</DefaultFunctionPath>`r`n</Settings>")
        $file = Join-Path $folder 'CsiProMaxSapPlugin.dll'
        function Get-Release([string]$program) { if ($program -eq 'C:\CSI\SAP2000 26\SAP2000.exe') { '26.3' } }
        Check ((Edit-SettingsAdd ($xmlHead + ' /&gt;' + $at) $ours $file) -ceq ($xmlHead + "&gt;`r`n" + $right.Replace('ClassVersion&amp;gt;1', 'ClassVersion&amp;gt;2') + '&lt;/ArrayOfString&gt;' + $at)) 'SAP2000 26.3, an empty list: the entry is the one it writes itself'
        function Get-Release([string]$program) { '26.1' }
        Check ($null -eq (Edit-SettingsAdd ($xmlHead + ' /&gt;' + $at) $ours $file)) 'another SAP2000 with an empty list: none is made up'
    }
    Check ($source -match 'elseif \(Test-Busy \$item \$file.FullName\) \{ return') 'the .settings file waits only while the open program may be writing it'

    # ETABS 23.2 stops reading its .ini at a recent model that is gone, before the plug-ins (Ahmed's PC, 2027-01-01).
    & {
        . ([scriptblock]::Create([regex]::Match($source, '(?s)function Edit-Recent.*?\n\}').Value))
        . ([scriptblock]::Create([regex]::Match($source, '(?s)function Add-Recent.*?\n\}').Value))
        function Test-Gone([string]$file) { $file -match 'gone' }
        function Test-Away([string]$file) { $file -match '^Q:' }
        $line = " InputFilePath{0}={1}`r`n"
        $was = "[System]`r`n" + ($line -f 1, 'C:\A\1.EDB') + ($line -f 2, 'C:\A\gone (CSI ProMax run).EDB') + ($line -f 3, 'C:\A\3.EDB') + ($line -f 4, '') + "`r`n[PlugIn]`r`n NumberPlugIns=0`r`n"
        $want = "[System]`r`n" + ($line -f 1, 'C:\A\1.EDB') + ($line -f 2, 'C:\A\3.EDB') + ($line -f 3, '') + ($line -f 4, '') + "`r`n[PlugIn]`r`n NumberPlugIns=0`r`n"
        Check ((Edit-Recent $was) -ceq $want) 'a recent model that is gone is taken out, and the ones that are there move up'
        Check ($null -eq (Edit-Recent $want)) 'a list with none gone is not written again'
        Check ((Edit-Recent ("[System]`r`n" + ($line -f 1, 'C:\gone'))) -ceq ("[System]`r`n" + ($line -f 1, ''))) 'the only one is taken out too'
        # One on a drive that is not connected is taken out, and put back at the end once the drive is there.
        $on = "[System]`r`n" + ($line -f 1, 'Q:\A\2.EDB') + ($line -f 2, 'C:\A\1.EDB')
        $off = "[System]`r`n" + ($line -f 1, 'C:\A\1.EDB') + ($line -f 2, '')
        Check ((Edit-Recent $on) -ceq $off) 'a recent model on a drive that is not connected is taken out'
        $again = "[System]`r`n" + ($line -f 1, 'C:\A\1.EDB') + ($line -f 2, 'Q:\A\2.EDB')
        Check ((Add-Recent $off @('Q:\A\2.EDB')) -ceq $again) 'it is put back in the first empty place'
        Check ((Add-Recent $again @('q:\a\2.edb', 'Q:\A\3.EDB')) -ceq $again) 'one that is listed, or finds no place, is passed over'
    }

    # UTF-16 settings keep their encoding.
    $utf16 = Join-Path (New-Item -ItemType Directory -Force -Path (Join-Path $settings 'SAFE 23')).FullName 'SAFE.ini'
    [IO.File]::WriteAllBytes($utf16, [byte[]](0xFF, 0xFE) + [Text.Encoding]::Unicode.GetBytes($emptied))
    & $keeper @common
    $bytes = [IO.File]::ReadAllBytes($utf16)
    Check ($bytes[0] -eq 0xFF -and $bytes[1] -eq 0xFE -and ([Text.Encoding]::Unicode.GetString($bytes, 2, $bytes.Length - 2) -match 'PlugInName=CsiProMaxSafePlugin')) 'a UTF-16 settings file keeps its encoding'

    # A program closed and opened again within the minute (Ahmed's ETABS, 2026-12-31): the wait ends as one closes.
    $watching = [scriptblock]::Create(([regex]::Match($source, '(?s)function Get-Running \{.*?\r?\n(?=function Invoke-Watch)').Value) + "`nWait-Look 30")
    & {
        $plugins = @([pscustomobject]@{ Program = 'ETABS' })
        $script:asked = 0
        function Get-Process { $script:asked++; if ($script:asked -le 2) { [pscustomobject]@{ Id = 11 }; [pscustomobject]@{ Id = 12 } } else { [pscustomobject]@{ Id = 12 } } }
        $clock = [Diagnostics.Stopwatch]::StartNew()
        & $watching
        Check ($script:asked -eq 3 -and $clock.Elapsed.TotalSeconds -lt 20) 'the next look comes as soon as a program has closed, not a minute later'
    }
    Check ($source.Contains('Wait-Look ([Math]::Max(5, $Every))')) 'the watcher waits that way'

    # The no-window launcher (Ahmed 2026-12-01: a PowerShell window flashed once an hour on every PC). The task and the
    # Startup shortcut run wscript.exe on keep-plugins.vbs, which starts PowerShell with window style 0; paths with
    # spaces are quoted as VBScript and PowerShell read them.
    $spaced = Join-Path $root 'My Documents\CSI ProMax'
    $launch = & $keeper -Launcher -ScriptHost yes -StateRoot $state -Folder $spaced
    $vbs = Join-Path $state 'keep-plugins.vbs'
    Check ($launch.Windowless -and (Split-Path -Leaf $launch.Execute) -ieq 'wscript.exe') 'the watcher is started by wscript.exe where this PC runs .vbs files'
    Check ($launch.Arguments -eq ('//B //Nologo "' + $vbs + '"')) 'wscript is given keep-plugins.vbs, quoted, with no message box of its own (//B)'
    Check (Test-Path -LiteralPath $vbs) 'keep-plugins.vbs is written beside keep-plugins.ps1'
    $vbsBytes = [IO.File]::ReadAllBytes($vbs)
    Check ($vbsBytes[0] -eq 0xFF -and $vbsBytes[1] -eq 0xFE) 'keep-plugins.vbs is UTF-16 with its mark (a folder named in any letters reads right)'
    $vbsText = [Text.Encoding]::Unicode.GetString($vbsBytes, 2, $vbsBytes.Length - 2)
    $run = [regex]::Match($vbsText, '(?m)^CreateObject\("WScript\.Shell"\)\.Run "((?:[^"]|"")*)", 0, False\r?$')
    Check $run.Success 'keep-plugins.vbs runs one command with window style 0 and does not wait (", 0, False")'
    $command = $run.Groups[1].Value.Replace('""', '"')
    $watchScript = Join-Path $state 'keep-plugins.ps1'
    Check ($command -match '^"[^"]*powershell\.exe" -NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -File "' -and $command.EndsWith('-File "' + $watchScript + '" -Watch -Folder "' + $spaced + '"')) "the command keeps -WindowStyle Hidden and quotes every path: $command"
    $before = (Get-Item -LiteralPath $vbs).LastWriteTimeUtc
    Start-Sleep -Milliseconds 1100
    & $keeper -Launcher -ScriptHost yes -StateRoot $state -Folder $spaced | Out-Null
    Check ((Get-Item -LiteralPath $vbs).LastWriteTimeUtc -eq $before) 'keep-plugins.vbs is not written again when it is right'
    Remove-Item -LiteralPath $vbs
    $direct = & $keeper -Launcher -ScriptHost no -StateRoot $state -Folder $spaced
    Check (-not $direct.Windowless -and (Split-Path -Leaf $direct.Execute) -ieq 'powershell.exe' -and -not (Test-Path -LiteralPath $vbs)) 'where Windows Script Host is off, PowerShell is started directly and no .vbs is written'
    $source = Get-Content -Raw -LiteralPath $keeperFile
    Check ($source.Contains('$triggers = Get-Triggers $launch.Windowless') -and $source.Contains('if ($hourly) {')) 'the hourly start is kept only where it starts with no window'
    Check ($source.Contains('New-ScheduledTaskAction -Execute $launch.Execute -Argument $launch.Arguments') -and $source.Contains('Set-StartupLink $link $launch')) 'the task and the Startup shortcut both start the watcher through the launcher'
    Check ($source -match '(?s)function Invoke-Watch \{.*?WaitOne\(0\).*?try \{ Repair-Start \} catch \{ \}') 'the watcher that holds the lock changes an older task or shortcut to the launcher when it starts'
    Check ($source -match "(?s)function Repair-Start \{.*?Set-ScheduledTask -TaskName \`$taskName -Action .*?Note 'The sign-in task started PowerShell directly") 'an older task gets the new action in place, and the log says so'
    Check (-not ($source -match 'Start-Process -FilePath \$dotnet')) 'the packs watcher and the update check start dotnet with no console window (CreateNoWindow)'

    # -Unregister deletes keep-plugins.vbs too.
    & $keeper -Launcher -ScriptHost yes -StateRoot $state -Folder $spaced | Out-Null
    & $keeper -Unregister -StateRoot $state -Folder $spaced -Quiet
    Check (-not (Test-Path -LiteralPath $vbs)) '-Unregister deletes keep-plugins.vbs'
    & $keeper -Launcher -ScriptHost yes -StateRoot $state -Folder $spaced | Out-Null

    # Uninstall: CSI ProMax taken out of every list that holds only it; other vendors' lists left alone; files kept.
    & $uninstall -Folder $folder -SettingsRoot $settings -StateRoot $state -KeeperFile $keeperFile -NoProcessCheck -NoShortcuts *> $null
    Check ([IO.File]::ReadAllText($xml) -ceq ($xmlHead + "&gt;`r`n" + $theirs + '&lt;/ArrayOfString&gt;' + $xmlTail)) "uninstall takes CSI ProMax out of the .settings file too, and leaves another vendor's entry"
    foreach ($file in $etabs, $safe, $sap, $moved, $utf16) {
        if ($file -eq $utf16) { $b = [IO.File]::ReadAllBytes($file); $t = [Text.Encoding]::Unicode.GetString($b, 2, $b.Length - 2) } else { $t = Text $file }
        Check ($t -match 'NumberPlugIns=0' -and $t -notmatch 'CsiProMax') "uninstall takes CSI ProMax out: $(Split-Path -Leaf (Split-Path -Parent $file))"
    }
    Check ((Text $etabs) -eq $emptied) 'uninstall leaves the settings file as the program had it before CSI ProMax'
    Check ((Text $else) -eq $other) "uninstall leaves another vendor's list alone"
    Check (Test-Path -LiteralPath (Join-Path $folder 'CsiProMaxPlugin.dll')) 'uninstall without -Files keeps the program files'
    Check (-not (Test-Path -LiteralPath (Join-Path $state 'keep-plugins.vbs'))) 'uninstall (keep-plugins.ps1 -Remove) deletes keep-plugins.vbs'

    # Uninstall with -Files: the program files go, Made in chat stays.
    & $uninstall -Folder $folder -SettingsRoot $settings -StateRoot $state -KeeperFile $keeperFile -NoProcessCheck -NoShortcuts -Files *> $null
    Check (-not (Test-Path -LiteralPath (Join-Path $folder 'CsiProMaxPlugin.dll'))) 'uninstall -Files deletes the program files'
    Check (Test-Path -LiteralPath (Join-Path (Join-Path $folder 'Made in chat') 'pack.epmx')) 'uninstall -Files never deletes Made in chat'

    # install.ps1 sets the keeper up, and the release ships both scripts.
    $install = Get-Content -Raw -LiteralPath (Join-Path $repo 'install.ps1')
    Check ($install.Contains('-File $keeper -Register -Folder $Folder')) 'install.ps1 registers the keeper'
    $release = Get-Content -Raw -LiteralPath (Join-Path (Join-Path (Join-Path $repo '.github') 'workflows') 'release.yml')
    Check ($release.Contains('cp check.ps1 keep-plugins.ps1 package/dist/') -and $release.Contains('uninstall.ps1)')) 'the release ships keep-plugins.ps1 in the package and uninstall.ps1 beside it'
    foreach ($name in 'keep-plugins.ps1', 'uninstall.ps1') {
        $b = [IO.File]::ReadAllBytes((Join-Path $repo $name))
        Check (-not ($b | Where-Object { $_ -gt 0x7E -or ($_ -lt 0x20 -and $_ -ne 9 -and $_ -ne 10 -and $_ -ne 13) })) "$name is plain ASCII (Windows PowerShell 5.1 reads it right)"
    }
}
finally {
    if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }
}
if ($failed -gt 0) { Write-Host "$failed failed" -ForegroundColor Red; exit 1 }
Write-Host 'keep-plugins: all passed'
