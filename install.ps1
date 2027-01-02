# CSI ProMax: one-line install for Windows. No .exe of ours and no administrator rights.
#
#   irm https://raw.githubusercontent.com/ahisham92/etabs-promax/main/install.ps1 | iex
#
# What it does, in this order:
#   1. Downloads the newest published CSI ProMax (a zip of DLLs) from this repository's releases.
#   2. Puts it in Documents\CSI ProMax. Files are added or replaced; nothing is deleted. A file that is in use stops
#      the install before anything is changed.
#   3. Looks for Microsoft's .NET 8 Desktop Runtime, which the CSI ProMax window needs. ETABS 23 and SAP2000 26 bring
#      it. When the PC has none, Microsoft's own install script puts it in your user folder (no administrator rights).
#   4. Adds "CSI ProMax" to the Tools menu of each ETABS, SAFE and SAP2000 found for this Windows user, when that
#      program is closed and has no other plug-in. A copy of the program's settings file is kept beside it first.
#      With -NoAI nothing is added there, and what an earlier install added is taken out.
#   5. Keeps it there: a small hidden task at every sign-in (keep-plugins.ps1) adds it back when a program has emptied
#      its plug-in list. To remove CSI ProMax: irm https://raw.githubusercontent.com/ahisham92/etabs-promax/main/uninstall.ps1 | iex
#   Also: the Modeler's model files (.cpme for ETABS, .cpms for SAP2000, .cpmf for SAFE, and the older .cpm) open in
#   CSI ProMax Engine with a double-click, registered for this Windows user only.
# It never starts, closes, licenses or changes a CSI program or a model. Running it again is safe.
#
# With options (all optional):
#   & ([scriptblock]::Create((irm https://raw.githubusercontent.com/ahisham92/etabs-promax/main/install.ps1))) -Tag v0.4.0
#     -Tag v0.4.0     that version instead of the newest
#     -Folder <path>  another folder than Documents\CSI ProMax
#     -NoPlugins      leave the programs' Tools menus alone
#     -NoKeeper       add CSI ProMax to the Tools menus once, but do not keep it there (no sign-in task, keep-plugins.ps1)
#     -NoRuntime      do not look for or install the .NET 8 Desktop Runtime
#     -Preview        say what would be added to the Tools menus, and change none of them
#     -Zip <file>     a CsiProMax-<version>.zip you already have, instead of downloading
#     -From <address> with -Tag: where that release's files are, instead of this repository's releases (for tests)
#     -NoAI           CSI ProMax Engine alone: no AI chat, no Claude Code used or installed, and nothing in the Tools
#                     menu of ETABS, SAFE or SAP2000. The Engine is the same one. The same as this line:
#                       irm https://raw.githubusercontent.com/ahisham92/etabs-promax/main/install-no-ai.ps1 | iex
#     -WithAI         the Engine with the AI chat, and the assistant in the Tools menus (the default for a first
#                     install). Models, settings and updates stay when a PC goes from one to the other.
#     -Packs          keep the review pack beside each model up to date by itself after every analysis and design
#                     (off by default: it reads every result table after each run, which keeps a large model busy;
#                     puts packs-on.txt in %LOCALAPPDATA%\CsiProMax). -NoPacks turns it off again.
#   Without -NoAI or -WithAI, a PC keeps the choice it has. It can also be switched in the CSI ProMax window
#   (CSI ProMax menu, Turn the AI chat on/off), without closing ETABS, SAFE or SAP2000.
#
# This file is plain ASCII on purpose, and works in Windows PowerShell 5.1 and PowerShell 7.

function Install-CsiProMax {
    [CmdletBinding()]
    param(
        [string]$Tag,
        [string]$Folder,
        [string]$Zip,
        [string]$From,
        # For tests: a folder that stands in for %LOCALAPPDATA%\Computers and Structures. The files in it are copies,
        # so whether a program is open is not looked at.
        [string]$SettingsRoot,
        # For tests: where the AI choice is kept (normally %LOCALAPPDATA%\CsiProMax\ai.txt, which every version reads).
        [string]$AiFile,
        [switch]$NoAI,
        [switch]$WithAI,
        [switch]$NoPlugins,
        [switch]$NoKeeper,
        [switch]$NoRuntime,
        [switch]$Preview,
        [switch]$NoPacks,
        [switch]$Packs,
        # For tests: a registry key that stands in for HKCU:\Software\Classes, where the model file types are registered.
        [string]$ClassesRoot
    )

    $ErrorActionPreference = 'Stop'
    $ProgressPreference = 'SilentlyContinue'   # the progress bar makes downloads many times slower in PowerShell 5.1
    $repository = 'ahisham92/etabs-promax'
    $menuText = 'CSI ProMax'
    $onWindows = ($env:OS -eq 'Windows_NT')
    $plugins = @(
        @{ Program = 'ETABS';   Name = 'CsiProMaxPlugin';     Dll = 'CsiProMaxPlugin.dll';     Oldest = 18 },
        @{ Program = 'SAFE';    Name = 'CsiProMaxSafePlugin'; Dll = 'CsiProMaxSafePlugin.dll'; Oldest = 20 },
        @{ Program = 'SAP2000'; Name = 'CsiProMaxSapPlugin';  Dll = 'CsiProMaxSapPlugin.dll';  Oldest = 20 }
    )
    # The Modeler's own files, one type per program (Ahmed 2026-11-27), and the old .cpm that every program shared.
    $modelTypes = @(
        @{ Ext = '.cpme'; Id = 'CsiProMax.Model.Etabs';   Name = 'CSI ProMax model for ETABS' },
        @{ Ext = '.cpms'; Id = 'CsiProMax.Model.Sap2000'; Name = 'CSI ProMax model for SAP2000' },
        @{ Ext = '.cpmf'; Id = 'CsiProMax.Model.Safe';    Name = 'CSI ProMax model for SAFE' },
        @{ Ext = '.cpm';  Id = 'CsiProMax.Model';         Name = 'CSI ProMax model' }
    )

    # Whether a CSI program is really installed, not only its settings left behind after it was removed (Ahmed,
    # 2026-11-26: "if a computer have them it can be installed for them if not no need to mention that"): its program
    # file or API file in its usual folder, or its entry in Windows' list of installed programs.
    function Test-Installed([string]$program, [int]$number) {
        $api = @{ ETABS = 'ETABSv1.dll'; SAFE = 'SAFEv1.dll'; SAP2000 = 'SAP2000v1.dll' }[$program]
        foreach ($base in @($env:ProgramFiles, ${env:ProgramFiles(x86)}, $env:ProgramW6432)) {
            if (-not $base) { continue }
            $folder = Join-Path $base "Computers and Structures\$program $number"
            if ((Test-Path -LiteralPath (Join-Path $folder "$program.exe")) -or (Test-Path -LiteralPath (Join-Path $folder $api))) { return $true }
        }
        foreach ($key in @('HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*')) {
            try {
                foreach ($entry in (Get-ItemProperty -Path $key -ErrorAction SilentlyContinue)) {
                    if ([string]$entry.DisplayName -match "^$program\s*v?$number(\b|\.)") { return $true }
                }
            }
            catch { }
        }
        return $false
    }

    # A download that says how far it is (Ahmed, 2026-11-26, at "Downloading CSI ProMax 0.4.49..." with nothing moving:
    # "why is it taking so long ?"). PowerShell's own progress bar is off because it slows 5.1 down many times, so the
    # megabytes are written on one line, once a second. When this way fails, PowerShell's own download is used.
    function Get-File([string]$address, [string]$file, [string]$what) {
        try {
            $request = [Net.WebRequest]::Create($address)
            if ($request -is [Net.HttpWebRequest]) { $request.UserAgent = 'CsiProMax-install'; $request.ReadWriteTimeout = 120000 }
            $response = $request.GetResponse()
            try {
                $total = [long]$response.ContentLength
                $source = $response.GetResponseStream()
                $sink = [IO.File]::Create($file)
                try {
                    $buffer = New-Object byte[] 81920
                    $done = [long]0
                    $shown = [DateTime]::UtcNow
                    while ($true) {
                        $read = $source.Read($buffer, 0, $buffer.Length)
                        if ($read -le 0) { break }
                        $sink.Write($buffer, 0, $read)
                        $done += $read
                        if ($what -and (([DateTime]::UtcNow - $shown).TotalSeconds -ge 1)) {
                            $shown = [DateTime]::UtcNow
                            $line = if ($total -gt 0) { '{0}: {1:0.0} of {2:0.0} MB ({3:0}%)' -f $what, ($done / 1MB), ($total / 1MB), (100.0 * $done / $total) } else { '{0}: {1:0.0} MB' -f $what, ($done / 1MB) }
                            Write-Host -NoNewline ("`r  " + $line + '      ')
                        }
                    }
                }
                finally { $sink.Close(); $source.Close() }
                if ($total -gt 0 -and $done -ne $total) { throw "only $done of $total bytes arrived" }
                if ($what) { Write-Host ("`r  " + ('{0}: {1:0.0} MB, done.' -f $what, ($done / 1MB)) + '              ') }
            }
            finally { $response.Close() }
        }
        catch {
            if ($what) { Write-Host '' }
            Invoke-WebRequest -UseBasicParsing -Uri $address -OutFile $file
        }
    }

    # An install over a CSI ProMax that is already on the PC downloads only what changed: the release's file list
    # (files.json) says each file's SHA-256, the files this PC already has with that content are taken from where they
    # are, and the rest come from the release's small changed-<version>.zip. True when $unpacked\dist then holds the
    # whole package, every file checked against the list; false when the whole package has to be downloaded instead.
    function Get-ChangedOnly([string]$base, [string]$version, [string]$work, [string]$unpacked, [string[]]$have) {
        try {
            $listFile = Join-Path $work 'files.json'
            Get-File "$base/files.json" $listFile ''
            $list = Get-Content -Raw -LiteralPath $listFile | ConvertFrom-Json
            if ($list.format -ne 1 -or -not $list.files) { return $false }
            $plan = @()
            $fromZip = 0
            foreach ($entry in $list.files) {
                $path = [string]$entry.path
                if (-not $path -or $path -match '(^|[\\/])\.\.([\\/]|$)' -or $path -match '^[\\/]' -or $path -match ':') { return $false }
                $relative = $path -replace '[\\/]', [string][IO.Path]::DirectorySeparatorChar
                $found = $null
                foreach ($folder in $have) {
                    $candidate = Join-Path $folder $relative
                    if ((Test-Path -LiteralPath $candidate -PathType Leaf) -and ((Get-Item -LiteralPath $candidate).Length -eq [long]$entry.size) -and
                        ((Get-FileHash -LiteralPath $candidate -Algorithm SHA256).Hash -eq [string]$entry.sha256)) { $found = $candidate; break }
                }
                if (-not $found) {
                    if (-not $entry.changed) { return $false }
                    $fromZip++
                }
                $plan += [pscustomobject]@{ Relative = $relative; Found = $found; Sha = [string]$entry.sha256 }
            }
            if ($fromZip -eq $plan.Count) { return $false }
            $changed = Join-Path $work 'changed'
            if ($fromZip -gt 0) {
                Say "  This PC already has $($plan.Count - $fromZip) of its $($plan.Count) files. Downloading only the $fromZip that changed..."
                $changedZip = Join-Path $work "changed-$version.zip"
                Get-File "$base/changed-$version.zip" $changedZip 'Downloaded'
                Expand-Archive -LiteralPath $changedZip -DestinationPath $changed -Force
            }
            else { Say "  This PC already has every file of CSI ProMax $version. Nothing more to download." }
            $dist = Join-Path $unpacked 'dist'
            foreach ($item in $plan) {
                $from = if ($item.Found) { $item.Found } else { Join-Path (Join-Path $changed 'dist') $item.Relative }
                $to = Join-Path $dist $item.Relative
                $parent = Split-Path -Parent $to
                if (-not (Test-Path -LiteralPath $parent)) { New-Item -ItemType Directory -Path $parent -Force | Out-Null }
                Copy-Item -LiteralPath $from -Destination $to -Force
                if ((Get-FileHash -LiteralPath $to -Algorithm SHA256).Hash -ne $item.Sha) { throw "$($item.Relative) is not the published file" }
            }
            return $true
        }
        catch {
            if (Test-Path -LiteralPath $unpacked) { Remove-Item -LiteralPath $unpacked -Recurse -Force -ErrorAction SilentlyContinue }
            return $false
        }
    }

    function Say([string]$text, [string]$color) {
        if ($color) { Write-Host $text -ForegroundColor $color } else { Write-Host $text }
    }

    # The newest full release: github.com/<repository>/releases/latest redirects to its tag. GitHub's API is the
    # fallback only, because an office network shares its 60 anonymous requests an hour.
    function Get-LatestTag {
        $final = $null
        try {
            $response = Invoke-WebRequest -UseBasicParsing -Method Head -Uri "https://github.com/$repository/releases/latest"
            $base = $response.BaseResponse
            if ($base.ResponseUri) { $final = [string]$base.ResponseUri }
            elseif ($base.RequestMessage -and $base.RequestMessage.RequestUri) { $final = [string]$base.RequestMessage.RequestUri }
        } catch { $final = $null }
        if ($final -and $final -match '/releases/tag/([^/?#]+)') { return [uri]::UnescapeDataString($Matches[1]) }
        try {
            $latest = Invoke-RestMethod -UseBasicParsing -Uri "https://api.github.com/repos/$repository/releases/latest"
            if ($latest.tag_name) { return [string]$latest.tag_name }
        } catch { }
        return $null
    }

    # Where a .NET 8 Desktop Runtime is, looked for in the same places and order as the plug-in looks (Launcher.cs).
    function Find-DesktopRuntime {
        $roots = @()
        if ($env:DOTNET_ROOT) { $roots += $env:DOTNET_ROOT }
        foreach ($programFiles in @($env:ProgramW6432, $env:ProgramFiles)) { if ($programFiles) { $roots += (Join-Path $programFiles 'dotnet') } }
        if ($env:LOCALAPPDATA) { $roots += (Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet') }
        if ($env:USERPROFILE) { $roots += (Join-Path $env:USERPROFILE '.dotnet') }
        foreach ($root in $roots) {
            $shared = Join-Path $root 'shared\Microsoft.WindowsDesktop.App'
            if (-not (Test-Path -LiteralPath (Join-Path $root 'dotnet.exe'))) { continue }
            if (-not (Test-Path -LiteralPath $shared)) { continue }
            $version = Get-ChildItem -LiteralPath $shared -Directory -Filter '8.*' | Sort-Object Name | Select-Object -Last 1
            if ($version) { return [pscustomobject]@{ Root = $root; Version = $version.Name } }
        }
        return $null
    }

    # Microsoft's dotnet-install script, run in a job of its own so that nothing it does can end this window.
    # It unpacks Microsoft's zips into %LOCALAPPDATA%\Microsoft\dotnet: no installer, no administrator rights.
    function Install-DesktopRuntime {
        $target = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet'
        $content = (Invoke-WebRequest -UseBasicParsing -Uri 'https://dot.net/v1/dotnet-install.ps1').Content
        if ($content -is [byte[]]) { $content = [Text.Encoding]::UTF8.GetString($content) }
        $content = ([string]$content).TrimStart([char]0xFEFF)
        $job = Start-Job -ArgumentList $content, $target -ScriptBlock {
            param($text, $dir)
            $ProgressPreference = 'SilentlyContinue'
            $install = [scriptblock]::Create($text)
            & $install -Channel 8.0 -Runtime dotnet -InstallDir $dir -NoPath
            & $install -Channel 8.0 -Runtime windowsdesktop -InstallDir $dir -NoPath
        }
        try { $null = Wait-Job -Job $job -Timeout 900; $null = Receive-Job -Job $job -ErrorAction SilentlyContinue 2>&1 }
        finally { Remove-Job -Job $job -Force -ErrorAction SilentlyContinue }
    }

    # The [PlugIn] part of a CSI settings file, with CSI ProMax in it. Pure text in, text out.
    # A program with no plug-in has "[PlugIn]" and " NumberPlugIns=0". With one plug-in it has NumberPlugIns=1 and
    # the lines PlugInName, PlugInMenuText and PlugInPath. How several plug-ins are written is not known here, so a
    # list that holds another plug-in is never changed.
    # A list that holds only CSI ProMax, from another folder or more than once (a tester added it by hand a second
    # time), is put right as a whole: one entry, for this folder.
    # Status: added, already, moved (ours was listed from another folder, or twice), others, unknown.
    function Edit-PlugInSection([string]$text, [string]$name, [string]$path) {
        $newline = "`n"
        if ($text.Contains("`r`n")) { $newline = "`r`n" }
        $lines = New-Object System.Collections.Generic.List[string]
        $lines.AddRange([string[]][regex]::Split($text, "\r?\n"))

        $start = -1
        for ($i = 0; $i -lt $lines.Count; $i++) { if ($lines[$i] -match '^\s*\[PlugIn\]\s*$') { $start = $i; break } }
        if ($start -lt 0) { return @{ Status = 'unknown' } }
        $end = $lines.Count
        for ($i = $start + 1; $i -lt $lines.Count; $i++) { if ($lines[$i] -match '^\s*\[') { $end = $i; break } }

        $countAt = -1; $count = -1; $indent = ' '; $entries = @(); $oursAt = -1; $oursPath = ''; $paths = 0; $ours = 0
        for ($i = $start + 1; $i -lt $end; $i++) {
            if ($lines[$i] -match '^(\s*)NumberPlugIns\s*=\s*(\d+)\s*$') {
                if ($countAt -ge 0) { return @{ Status = 'unknown' } }
                $countAt = $i; $indent = $Matches[1]; $count = [int]$Matches[2]
            }
            elseif ($lines[$i] -match '^\s*PlugIn\w*\s*=') {
                $entries += $i
                if ($lines[$i] -match '^\s*PlugInPath\w*\s*=\s*(.*?)\s*$') {
                    $value = $Matches[1].Trim('"')
                    $paths++
                    if ((($value -split '[\\/]')[-1]) -ieq (($path -split '[\\/]')[-1])) { $oursAt = $i; $oursPath = $value; $ours++ }
                }
            }
        }
        if ($countAt -lt 0) { return @{ Status = 'unknown' } }

        $status = $null
        if ($oursAt -ge 0) {
            if ($ours -eq 1 -and $oursPath -ieq $path) { return @{ Status = 'already' } }
            if ($paths -eq $ours) { $status = 'moved' } else { return @{ Status = 'others' } }
        }
        elseif ($count -eq 0 -and $entries.Count -eq 0) { $status = 'added' }
        else { return @{ Status = 'others' } }

        $kept = @()
        for ($i = $start + 1; $i -lt $end; $i++) { if ($i -ne $countAt -and ($entries -notcontains $i)) { $kept += $lines[$i] } }
        $section = @($lines[$start], ($indent + 'NumberPlugIns=1'), ($indent + 'PlugInName=' + $name),
                     ($indent + 'PlugInMenuText=' + $menuText), ($indent + 'PlugInPath=' + $path)) + $kept
        $all = @()
        if ($start -gt 0) { $all += $lines.GetRange(0, $start) }
        $all += $section
        if ($end -lt $lines.Count) { $all += $lines.GetRange($end, $lines.Count - $end) }
        return @{ Status = $status; Text = ($all -join $newline) }
    }

    # Adds the plug-in to one settings file, keeping its encoding and line ends. Returns the status.
    function Register-PlugIn([string]$ini, [string]$name, [string]$path) {
        $bytes = [IO.File]::ReadAllBytes($ini)
        $skip = 0
        if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) { $encoding = New-Object Text.UTF8Encoding($false); $skip = 3 }
        elseif ($bytes.Length -ge 2 -and $bytes[0] -eq 0xFF -and $bytes[1] -eq 0xFE) { $encoding = New-Object Text.UnicodeEncoding($false, $false); $skip = 2 }
        else {
            # No mark: every byte is kept as it is (Latin-1 maps bytes one to one). A folder name with letters
            # outside plain ASCII cannot be written safely that way, so it is left to the person.
            $encoding = [Text.Encoding]::GetEncoding(28591)
            if ($path -match '[^\x20-\x7E]') { return 'unknown' }
        }
        $edit = Edit-PlugInSection ($encoding.GetString($bytes, $skip, $bytes.Length - $skip)) $name $path
        if (-not $edit.Text) { return $edit.Status }
        if ($Preview) { return 'preview' }

        $backup = $ini + '.before-csi-promax'
        if (-not (Test-Path -LiteralPath $backup)) { Copy-Item -LiteralPath $ini -Destination $backup }
        $body = $encoding.GetBytes([string]$edit.Text)
        $out = New-Object byte[] ($skip + $body.Length)
        [Array]::Copy($bytes, 0, $out, 0, $skip)
        [Array]::Copy($body, 0, $out, $skip, $body.Length)
        [IO.File]::WriteAllBytes($ini, $out)
        return $edit.Status
    }

    $work = $null
    try {
        if (-not $Folder) {
            if (-not $onWindows) { throw 'CSI ProMax installs on Windows.' }
            $Folder = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'CSI ProMax'
        }
        try {
            $protocol = [Net.ServicePointManager]::SecurityProtocol
            if ([int]$protocol -ne 0 -and (([int]$protocol -band [int][Net.SecurityProtocolType]::Tls12) -eq 0)) {
                [Net.ServicePointManager]::SecurityProtocol = $protocol -bor [Net.SecurityProtocolType]::Tls12
            }
        } catch { }

        Say ''
        Say 'CSI ProMax install' 'Cyan'
        if ($NoAI -and $WithAI) { throw 'Give -NoAI or -WithAI, not both.' }

        # 1. The package.
        $work = Join-Path ([IO.Path]::GetTempPath()) ('CsiProMax-install-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
        New-Item -ItemType Directory -Path $work -Force | Out-Null
        if ($Zip) {
            if (-not (Test-Path -LiteralPath $Zip -PathType Leaf)) { throw "There is no file $Zip." }
            $package = (Resolve-Path -LiteralPath $Zip).Path
            $versionText = ([IO.Path]::GetFileNameWithoutExtension($package)) -replace '^CsiProMax-', ''
        }
        else {
            if (-not $Tag) {
                Say '  Looking for the newest version...'
                $Tag = Get-LatestTag
                if (-not $Tag) { throw "No published version was found at https://github.com/$repository/releases (or GitHub could not be reached)." }
            }
            $versionText = $Tag -replace '^[vV]', ''
            $package = Join-Path $work "CsiProMax-$versionText.zip"
            $base = if ($From) { $From.TrimEnd('/') } else { "https://github.com/$repository/releases/download/$Tag" }
        }
        $unpacked = Join-Path $work 'unpacked'
        $assembled = $false
        if (-not $Zip) {
            # What this PC already has: the installed folder, and the versions the window has downloaded by itself.
            $have = @()
            if (Test-Path -LiteralPath $Folder -PathType Container) { $have += $Folder }
            if ($onWindows -and -not $From -and $env:LOCALAPPDATA) {
                $versions = Join-Path $env:LOCALAPPDATA 'CsiProMax\versions'
                if (Test-Path -LiteralPath $versions -PathType Container) {
                    $have += @(Get-ChildItem -LiteralPath $versions -Directory | Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName '.complete') } |
                               Sort-Object LastWriteTime -Descending | Select-Object -First 3 | ForEach-Object { $_.FullName })
                }
            }
            if ($have.Count -gt 0) { $assembled = [bool](Get-ChangedOnly $base $versionText $work $unpacked $have) }
            if (-not $assembled) {
                $address = "$base/CsiProMax-$versionText.zip"
                Say "  Downloading CSI ProMax $versionText..."
                try { Get-File $address $package 'Downloaded' }
                catch { throw "The download failed ($address): $($_.Exception.Message)" }
            }
        }
        if (-not $assembled) { Expand-Archive -LiteralPath $package -DestinationPath $unpacked -Force }
        $dist = Join-Path $unpacked 'dist'
        if (-not (Test-Path -LiteralPath (Join-Path $dist 'CsiProMax.dll'))) { throw 'The package is not a CSI ProMax package (dist\CsiProMax.dll is missing).' }

        # 2. Into the folder: only files that differ, and nothing at all when one of them is in use.
        $distRoot = (Resolve-Path -LiteralPath $dist).Path.TrimEnd('\', '/')
        $changes = @()
        foreach ($file in (Get-ChildItem -LiteralPath $distRoot -Recurse -File)) {
            $relative = $file.FullName.Substring($distRoot.Length).TrimStart('\', '/')
            $target = Join-Path $Folder $relative
            if (Test-Path -LiteralPath $target -PathType Leaf) {
                $same = ((Get-Item -LiteralPath $target).Length -eq $file.Length) -and
                        ((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -eq (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash)
                if ($same) { continue }
            }
            $changes += [pscustomobject]@{ Source = $file.FullName; Target = $target; Relative = $relative }
        }
        $inUse = @()
        foreach ($change in $changes) {
            if (-not (Test-Path -LiteralPath $change.Target -PathType Leaf)) { continue }
            try { $stream = [IO.File]::Open($change.Target, 'Open', 'ReadWrite', 'None'); $stream.Close() }
            catch { $inUse += $change.Relative }
        }
        if ($inUse.Count -gt 0) {
            throw ("CSI ProMax in $Folder is in use ($($inUse.Count) files, such as $($inUse[0])). Nothing was changed. " +
                   'Close the CSI ProMax window and the ETABS, SAFE or SAP2000 it was opened from, then run this line again.')
        }
        if (-not (Test-Path -LiteralPath $Folder)) { New-Item -ItemType Directory -Path $Folder -Force | Out-Null }
        $canUnblock = [bool](Get-Command Unblock-File -ErrorAction SilentlyContinue)
        foreach ($change in $changes) {
            $parent = Split-Path -Parent $change.Target
            if (-not (Test-Path -LiteralPath $parent)) { New-Item -ItemType Directory -Path $parent -Force | Out-Null }
            Copy-Item -LiteralPath $change.Source -Destination $change.Target -Force
            if ($canUnblock) { try { Unblock-File -LiteralPath $change.Target } catch { } }
        }
        $notes = Join-Path $unpacked 'INSTALL.txt'
        if (Test-Path -LiteralPath $notes) { try { Copy-Item -LiteralPath $notes -Destination (Join-Path $Folder 'INSTALL.txt') -Force } catch { } }
        $Folder = (Resolve-Path -LiteralPath $Folder).Path
        if ($changes.Count -gt 0) { Say "  CSI ProMax $versionText is in $Folder ($($changes.Count) files added or replaced)." 'Green' }
        else { Say "  CSI ProMax $versionText was already in $Folder. Nothing needed replacing." 'Green' }
        # The Tools-menu plug-ins' own versions, read from the files now in the folder (Ahmed, 2026-11-26: "does this mean
        # surely he updated well?"). A file in use stops the install above, so these are the files the programs will load.
        $pluginVersions = @()
        foreach ($plugin in $plugins) {
            $file = Join-Path $Folder $plugin.Dll
            if (-not (Test-Path -LiteralPath $file)) { continue }
            $v = ''
            try { $v = ([string](Get-Item -LiteralPath $file).VersionInfo.ProductVersion) -replace '\+.*$', '' } catch { }
            if ($v) { $pluginVersions += "$($plugin.Program) $v" }
        }
        if ($pluginVersions.Count -gt 0) { Say "  Tools-menu plug-ins now in the folder: $($pluginVersions -join ', ')." 'Green' }

        # 2a. Downloaded copies older than what was just installed are retired. A plug-in already loaded in an open ETABS,
        # SAP2000 or SAFE starts the newest copy in versions\ (Launcher.NewestApp, Newest.Hand) and never looks at what
        # this line put in the folder: on Ahmed's PC on 2026-11-27, v0.4.67-test1 was installed while ETABS was open, and
        # Tools > CSI ProMax still opened versions\0.4.65. A copy in use cannot be renamed and is left as it is.
        if ($onWindows -and $env:LOCALAPPDATA) {
            $versionsRoot = Join-Path $env:LOCALAPPDATA 'CsiProMax\versions'
            $installedVersion = $null
            try { $installedVersion = [Version](([string](Get-Item -LiteralPath (Join-Path $Folder 'CsiProMax.dll')).VersionInfo.ProductVersion -replace '[+-].*$', '')) } catch { }
            if ($installedVersion -and (Test-Path -LiteralPath $versionsRoot -PathType Container)) {
                $retired = @()
                foreach ($old in (Get-ChildItem -LiteralPath $versionsRoot -Directory)) {
                    $named = $null
                    if (-not [Version]::TryParse($old.Name, [ref]$named)) { continue }
                    if ([Version]::new($named.Major, $named.Minor, [Math]::Max($named.Build, 0)) -ge $installedVersion) { continue }
                    try { Rename-Item -LiteralPath $old.FullName -NewName ($old.Name + '.del') -ErrorAction Stop; $retired += $old.Name } catch { }
                }
                foreach ($gone in (Get-ChildItem -LiteralPath $versionsRoot -Directory -Filter '*.del')) { try { Remove-Item -LiteralPath $gone.FullName -Recurse -Force -ErrorAction Stop } catch { } }
                if ($retired.Count -gt 0) { Say "  Older downloaded copies retired ($($retired -join ', ')), so an open program's Tools menu opens $versionText." }
            }
        }

        # 2b. With the AI chat or without it: one word in a file every version of CSI ProMax reads (AiMode).
        if (-not $AiFile) {
            $local = $env:LOCALAPPDATA
            if (-not $local) { $local = [Environment]::GetFolderPath('LocalApplicationData') }
            if ($local) { $AiFile = Join-Path (Join-Path $local 'CsiProMax') 'ai.txt' }
        }
        $aiOn = $true
        if ($AiFile) {
            if ($NoAI -or $WithAI) {
                $aiFolder = Split-Path -Parent $AiFile
                if (-not (Test-Path -LiteralPath $aiFolder)) { New-Item -ItemType Directory -Path $aiFolder -Force | Out-Null }
                $word = 'on'
                if ($NoAI) { $word = 'off' }
                [IO.File]::WriteAllText($AiFile, $word)
            }
            if (Test-Path -LiteralPath $AiFile -PathType Leaf) {
                $said = ([IO.File]::ReadAllText($AiFile)).Trim().ToLowerInvariant()
                if (@('off', 'no', 'false', '0', 'no-ai', 'noai') -contains $said) { $aiOn = $false }
            }
        }
        elseif ($NoAI) { $aiOn = $false }
        if ($aiOn) { Say '  The AI chat is on. To install without it, use install-no-ai.ps1 (see INSTALL.txt).' }
        else { Say '  CSI ProMax Engine alone: no AI chat, no Claude Code used or installed, and nothing in the Tools menus.' 'Green' }
        # Ahmed 2027-01-02: two installations. Without the AI it is the Engine only, so the Tools menus are for the other one.
        $menus = $aiOn -and -not $NoPlugins

        # 3. The .NET 8 Desktop Runtime.
        if ($onWindows -and -not $NoRuntime) {
            $runtime = Find-DesktopRuntime
            if ($runtime) { Say "  .NET 8 Desktop Runtime $($runtime.Version) is on this PC ($($runtime.Root))." }
            else {
                Say '  This PC has no .NET 8 Desktop Runtime, which the CSI ProMax window needs.'
                Say '  Getting it from Microsoft into your user folder (no administrator rights). This can take a few minutes...'
                try { Install-DesktopRuntime } catch { Say "  Microsoft's script did not finish: $($_.Exception.Message)" 'Yellow' }
                $runtime = Find-DesktopRuntime
                if ($runtime) { Say "  .NET 8 Desktop Runtime $($runtime.Version) is now in $($runtime.Root)." 'Green' }
                else {
                    Say '  It could not be installed from here. Install ".NET Desktop Runtime 8" (Windows x64) once from' 'Yellow'
                    Say '  https://dotnet.microsoft.com/download/dotnet/8.0 and CSI ProMax will find it.' 'Yellow'
                }
            }
        }

        # 3a. The review pack beside each model, written again by itself after every analysis and design (dotnet
        # CsiProMax.dll --packs, started at sign-in by the Tools menu keeper and by the CSI ProMax window). Off unless
        # turned on with -Packs (packs-on.txt): after every run it reads all result tables through the program's API,
        # which kept large models busy for a long time on PCs where nobody used CSI ProMax. It only reads the programs:
        # it never saves, unlocks or changes a model. packs.txt says where it is; packs-off.txt stops it.
        if ($onWindows -and -not $SettingsRoot -and -not $Preview -and $env:LOCALAPPDATA) {
            try {
                $state = Join-Path $env:LOCALAPPDATA 'CsiProMax'
                if (-not (Test-Path -LiteralPath $state)) { New-Item -ItemType Directory -Path $state -Force | Out-Null }
                $offFile = Join-Path $state 'packs-off.txt'
                $chosenFile = Join-Path $state 'packs-on.txt'
                if ($NoPacks) {
                    [IO.File]::WriteAllText($offFile, 'off')
                    if (Test-Path -LiteralPath $chosenFile) { Remove-Item -LiteralPath $chosenFile -Force }
                }
                elseif ($Packs) {
                    [IO.File]::WriteAllText($chosenFile, 'on')
                    if (Test-Path -LiteralPath $offFile) { Remove-Item -LiteralPath $offFile -Force }
                }
                $packRuntime = Find-DesktopRuntime
                if ($packRuntime) { [IO.File]::WriteAllText((Join-Path $state 'packs.txt'), ('on|' + (Join-Path $packRuntime.Root 'dotnet.exe') + '|' + $Folder)) }
                if (-not $aiOn) { }
                elseif ((Test-Path -LiteralPath $offFile) -or -not (Test-Path -LiteralPath $chosenFile)) { Say '  Review packs are made when you ask for them (export pack in the chat), not after every run. To have them written after every run: run this line with -Packs.' }
                else { Say '  After every analysis and design, the review pack (.cpmx) beside the model is written again by itself.' 'Green' }
            }
            catch { Say "  (The review pack watcher could not be set up: $($_.Exception.Message))" 'Yellow' }
        }

        # 3b. The Modeler's shortcut, so a PC with no CSI program can start CSI ProMax at all. Only the first time:
        # CSI ProMax makes both shortcuts (Modeler and Viewer) at its first start and keeps them up to date, and one the
        # person deleted stays deleted. Not in the tests (they name a settings folder of their own).
        if ($onWindows -and -not $SettingsRoot -and $env:LOCALAPPDATA) {
            try {
                $mark = Join-Path $env:LOCALAPPDATA 'CsiProMax\shortcuts.txt'
                $dotnetRoot = Find-DesktopRuntime
                if (-not (Test-Path -LiteralPath $mark) -and $dotnetRoot) {
                    $shell = New-Object -ComObject WScript.Shell
                    $places = @([Environment]::GetFolderPath('Desktop'), (Join-Path ([Environment]::GetFolderPath('Programs')) 'CSI ProMax'))
                    foreach ($place in $places) {
                        if (-not $place) { continue }
                        if (-not (Test-Path -LiteralPath $place)) { New-Item -ItemType Directory -Path $place -Force | Out-Null }
                        $link = $shell.CreateShortcut((Join-Path $place 'CSI ProMax Engine.lnk'))
                        $link.TargetPath = Join-Path $dotnetRoot.Root 'dotnet.exe'
                        $link.Arguments = '"' + (Join-Path $Folder 'CsiProMax.dll') + '" --modeler'
                        $link.WorkingDirectory = $Folder
                        $link.WindowStyle = 7
                        $link.Description = 'CSI ProMax Engine: model, run and see results and design, for ETABS, SAP2000 and SAFE'
                        $link.Save()
                    }
                    Say '  The "CSI ProMax Engine" shortcut is on your desktop and in the Start menu: it needs no CSI program.'
                }
            }
            catch { Say "  (The Modeler shortcut could not be made: $($_.Exception.Message) Double-click 'Open the Modeler.cmd' in $Folder instead.)" }
        }

        # 3c. The Modeler's own files open in the Engine with a double-click, each with CSI ProMax's icon: .cpme (ETABS),
        # .cpms (SAP2000), .cpmf (SAFE) and the old .cpm. The Engine then works in the program the file is for and asks
        # nothing. Only for this Windows user (HKCU), so no administrator is needed. An extension another program already
        # opens is left to it, so nothing of someone else's is taken; CSI ProMax's own entries are pointed at this folder.
        $classes = $ClassesRoot
        if (-not $classes -and $onWindows -and -not $SettingsRoot) { $classes = 'HKCU:\Software\Classes' }
        if ($classes -and -not $Preview) {
            try {
                $runtimeRoot = Find-DesktopRuntime
                $dotnet = if ($runtimeRoot) { Join-Path $runtimeRoot.Root 'dotnet.exe' } else { 'dotnet.exe' }
                $icon = Join-Path $Folder 'csi-promax.ico'
                if (-not (Test-Path -LiteralPath $icon) -and $env:LOCALAPPDATA) { $icon = Join-Path $env:LOCALAPPDATA 'CsiProMax\csi-promax.ico' }
                $command = '"' + $dotnet + '" "' + (Join-Path $Folder 'CsiProMax.dll') + '" --modeler "%1"'
                # No console window on a double-click (Ahmed 2026-11-27): dotnet.exe is a console program, so Windows
                # would open a console for it. Windows' own console host started headless (Windows 10 1809 and later)
                # gives it one nobody sees. Older Windows keeps the plain command (the Engine lets its console go at once).
                $conhost = if ($env:SystemRoot) { Join-Path $env:SystemRoot 'System32\conhost.exe' } else { '' }
                $build = 0
                try { $build = [Environment]::OSVersion.Version.Build } catch { }
                if ($conhost -and (Test-Path -LiteralPath $conhost) -and $build -ge 17763) { $command = '"' + $conhost + '" --headless ' + $command }
                $left = @()
                foreach ($type in $modelTypes) {
                    $kind = Join-Path $classes $type.Id
                    foreach ($pair in @(@($kind, $type.Name), @((Join-Path $kind 'DefaultIcon'), ('"' + $icon + '",0')), @((Join-Path $kind 'shell\open\command'), $command))) {
                        if (-not (Test-Path -LiteralPath $pair[0])) { New-Item -Path $pair[0] -Force | Out-Null }
                        Set-ItemProperty -LiteralPath $pair[0] -Name '(default)' -Value $pair[1]
                    }
                    $extension = Join-Path $classes $type.Ext
                    if (-not (Test-Path -LiteralPath $extension)) { New-Item -Path $extension -Force | Out-Null }
                    $owner = [string](Get-ItemProperty -LiteralPath $extension -Name '(default)' -ErrorAction SilentlyContinue).'(default)'
                    if (-not $owner -or $owner -like 'CsiProMax.*') { Set-ItemProperty -LiteralPath $extension -Name '(default)' -Value $type.Id }
                    else { $left += $type.Ext }
                }
                # Explorer shows the new icons at once, not after the next sign-in.
                if (-not $ClassesRoot) {
                    try {
                        Add-Type -Namespace CsiProMaxInstall -Name Shell -MemberDefinition '[DllImport("shell32.dll")] public static extern void SHChangeNotify(int eventId, int flags, System.IntPtr item1, System.IntPtr item2);'
                        [CsiProMaxInstall.Shell]::SHChangeNotify(0x08000000, 0, [IntPtr]::Zero, [IntPtr]::Zero)
                    }
                    catch { }
                }
                Say '  Model files (.cpme for ETABS, .cpms for SAP2000, .cpmf for SAFE, and the older .cpm) open in CSI ProMax Engine with a double-click.'
                if ($left.Count -gt 0) { Say "  ($($left -join ', ') already open in another program, so that is left as it is.)" }
            }
            catch { Say "  (The model file types could not be registered: $($_.Exception.Message) Open them from File > Open in CSI ProMax Engine.)" }
        }

        # 4. The Tools menu of each program.
        $byHand = $false
        if ($menus) {
            $root = $SettingsRoot
            if (-not $root -and $env:LOCALAPPDATA) { $root = Join-Path $env:LOCALAPPDATA 'Computers and Structures' }
            $found = @()
            if ($root -and (Test-Path -LiteralPath $root)) {
                foreach ($directory in (Get-ChildItem -LiteralPath $root -Directory)) {
                    if ($directory.Name -notmatch '^(ETABS|SAFE|SAP2000) (\d+)$') { continue }
                    $programName = $Matches[1]
                    $number = [int]$Matches[2]
                    $plugin = $plugins | Where-Object { $_.Program -ieq $programName } | Select-Object -First 1
                    if ($number -lt $plugin.Oldest -or $number -gt 99) { continue }
                    # Settings left behind by a program that was removed: nothing to install into, and nothing to say.
                    if (-not $SettingsRoot -and -not (Test-Installed $programName $number)) { continue }
                    foreach ($ini in (Get-ChildItem -LiteralPath $directory.FullName -File -Filter "$($plugin.Program)*.ini")) {
                        $found += [pscustomobject]@{ Label = "$($plugin.Program) $number"; Plugin = $plugin; Number = $number; Ini = $ini.FullName }
                    }
                }
            }
            Say ''
            if ($found.Count -eq 0) {
                $byHand = $true
                Say '  No ETABS, SAFE or SAP2000 settings were found for this Windows user, so no Tools menu was changed.' 'Yellow'
                Say '  Open the program once, close it and run this line again, or add CSI ProMax by hand (below).' 'Yellow'
            }
            foreach ($item in ($found | Sort-Object { $_.Plugin.Program }, Number)) {
                $program = $item.Plugin.Program
                $status = 'unknown'
                # A process left behind with no titled window for more than ten minutes (the program hung on closing; SAP2000 keeps a hidden helper window) is not the program being open.
                if (-not $SettingsRoot -and (Get-Process -Name $program -ErrorAction SilentlyContinue | Where-Object { ($_.MainWindowHandle -ne 0 -and $_.MainWindowTitle) -or -not $_.StartTime -or ((Get-Date) - $_.StartTime).TotalMinutes -le 10 })) { $status = 'open' }
                else {
                    try { $status = Register-PlugIn $item.Ini $item.Plugin.Name (Join-Path $Folder $item.Plugin.Dll) }
                    catch { $status = 'unknown' }
                }
                $label = $item.Label.PadRight(12)
                switch ($status) {
                    'added'   { Say "  $label CSI ProMax is added to the Tools menu." 'Green' }
                    'moved'   { Say "  $label CSI ProMax in the Tools menu now points to this folder (once)." 'Green' }
                    'already' { Say "  $label CSI ProMax is already in the Tools menu." 'Green' }
                    'preview' { Say "  $label CSI ProMax would be added to the Tools menu (preview: nothing was changed)." }
                    'open'    { $byHand = $true; Say "  $label $program is open, so this line left its plug-in list alone. CSI ProMax adds itself within a few minutes, for the next window you open." 'Yellow' }
                    'others'  { $byHand = $true; Say "  $label has other plug-ins, so its list was left alone. Add CSI ProMax by hand (below)." 'Yellow' }
                    default   { $byHand = $true; Say "  $label Its settings file was not understood, so it was left alone. Add CSI ProMax by hand (below)." 'Yellow' }
                }
            }
        }

        # 4b. Kept there: a CSI program empties its own plug-in list now and then (started through its API by a test,
        # a script or another tool, closed by force, reset by its own update), and with Tools > CSI ProMax gone there
        # is no way left to open CSI ProMax so it can put itself back (a tester's PC, 2026-11-26). keep-plugins.ps1 runs
        # hidden from every sign-in and adds CSI ProMax back to each program whose list lost it.
        if ($onWindows -and $menus -and -not $NoKeeper -and -not $Preview -and -not $SettingsRoot) {
            try {
                $keeper = Join-Path $Folder 'keep-plugins.ps1'
                if (-not (Test-Path -LiteralPath $keeper)) {
                    $keeper = Join-Path $work 'keep-plugins.ps1'
                    Invoke-WebRequest -UseBasicParsing -Uri "https://raw.githubusercontent.com/$repository/main/keep-plugins.ps1" -OutFile $keeper
                }
                $powershell = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
                if (-not (Test-Path -LiteralPath $powershell)) { $powershell = 'powershell.exe' }
                & $powershell -NoProfile -NonInteractive -ExecutionPolicy Bypass -File $keeper -Register -Folder $Folder
            }
            catch { Say "  (CSI ProMax could not set itself to stay in the Tools menus: $($_.Exception.Message) Run this line again if Tools > CSI ProMax goes missing.)" 'Yellow' }
        }

        # 4c. Without the AI: what an earlier install put in the Tools menus is taken out, with its sign-in task. Only CSI
        # ProMax's own entry is touched. A program that is open now loses it when the Engine is next started after it closed.
        if (-not $aiOn -and -not $NoPlugins -and -not $Preview) {
            try {
                $keeper = Join-Path $Folder 'keep-plugins.ps1'
                if (Test-Path -LiteralPath $keeper) {
                    $remove = @{ Remove = $true; PassThru = $true; Quiet = $true; Folder = $Folder }
                    if ($SettingsRoot) { $remove.SettingsRoot = $SettingsRoot; $remove.NoProcessCheck = $true; if ($AiFile) { $remove.StateRoot = Split-Path -Parent $AiFile } }
                    & ([scriptblock]::Create((Get-Content -Raw -LiteralPath $keeper))) @remove | ForEach-Object {
                        if ($_.Status -eq 'others') { Say "  $($_.Label.PadRight(12)) has other plug-ins, so its list is left alone. To take CSI ProMax out: Tools > Add/Show Plugins in the program." 'Yellow' }
                        elseif ($_.Status -eq 'open') { Say "  $($_.Label.PadRight(12)) is open: CSI ProMax leaves its Tools menu when CSI ProMax Engine is next started after the program is closed." 'Yellow' }
                    }
                }
            }
            catch { Say "  (An entry of an earlier install could not be taken out of the Tools menus: $($_.Exception.Message) CSI ProMax Engine does it at its next start.)" 'Yellow' }
        }

        # The entry being there is not enough: the program must be able to create the plug-in when it is picked.
        # check.ps1 (installed with the rest) tries that as the program does it, for every program found.
        $checkFile = Join-Path $Folder 'check.ps1'
        if (-not $Preview -and $menus -and (Test-Path -LiteralPath $checkFile)) {
            try {
                $check = [scriptblock]::Create((Get-Content -Raw -LiteralPath $checkFile))
                if ($SettingsRoot) { $answer = & $check -PassThru -NoClipboard -SettingsRoot $SettingsRoot } else { $answer = & $check -PassThru -NoClipboard }
                $tried = @($answer.Programs)
                if ($tried.Count -gt 0) {
                    # Only real problems are shown (Ahmed, 2026-11-26): a program that cannot open CSI ProMax, or not yet.
                    # A self-test that could not run here, and programs that are not installed, say nothing.
                    $installed = @($found | ForEach-Object { $_.Label })
                    $problems = @($tried | Where-Object { @($_.Reasons).Count -gt 0 -and ($SettingsRoot -or $installed -contains [string]$_.Program) })
                    $cannot = $false
                    if ($problems.Count -gt 0) {
                        Say ''
                        Say 'Checked: can each program open CSI ProMax?' 'Cyan'
                    }
                    foreach ($one in $problems) {
                        $label = ([string]$one.Program).PadRight(12)
                        if ($one.Listed) { $cannot = $true; Say "  $label NO: $(@($one.Reasons) -join ' ')" 'Red' }
                        else { Say "  $label not yet: $(@($one.Reasons) -join ' ')" 'Yellow' }
                    }
                    if ($cannot) {
                        Say '  For the full findings, run this line and send its text to the person who gave you CSI ProMax:' 'Yellow'
                        Say '    irm https://raw.githubusercontent.com/ahisham92/etabs-promax/main/check.ps1 | iex' 'Yellow'
                    }
                }
            }
            catch { Say "  (The check after installing could not run: $($_.Exception.Message))" }
        }

        Say ''
        Say 'Next' 'Cyan'
        if ($aiOn) {
            Say '  1. Open ETABS, SAFE or SAP2000 and a model, then Tools > CSI ProMax. The window opens beside the program.'
            Say '  2. The chat runs on Claude Code on your own Claude plan. The window offers to install it or sign in.'
        }
        else {
            Say '  1. Start "CSI ProMax Engine" from the desktop or the Start menu, as many windows as you want. It needs no'
            Say '     CSI program and no licence of one; only Run (Analyze and Design) starts ETABS, SAP2000 or SAFE.'
            Say '  2. To have the AI chat as well: run the full install line with -WithAI (see INSTALL.txt). Your models and'
            Say '     settings stay.'
        }
        Say "  3. On a PC other than the owner's, the Licence window shows this PC's code (SPM-....). Send it to the owner"
        Say '     and paste the key you get back.'
        Say ''
        if (-not $aiOn) { return }
        if ($byHand -or $NoPlugins) { Say 'To add CSI ProMax by hand: Tools > Add/Show Plugins in the program, then' 'Cyan' }
        else { Say 'If Tools does not show CSI ProMax, add it by hand: Tools > Add/Show Plugins in the program, then' }
        foreach ($plugin in $plugins) {
            Say ("  {0,-8} plug-in name {1,-20} menu text {2}   file {3}" -f $plugin.Program, $plugin.Name, $menuText, (Join-Path $Folder $plugin.Dll))
        }
        Say ''
    }
    catch {
        Say ''
        Say "CSI ProMax was not installed: $($_.Exception.Message)" 'Red'
        Say ''
    }
    finally {
        # Only the working folder this run made in the temp folder, and nothing else.
        if ($work -and ($work -like '*CsiProMax-install-*') -and (Test-Path -LiteralPath $work)) {
            try { Remove-Item -LiteralPath $work -Recurse -Force } catch { }
        }
    }
}

Install-CsiProMax @args
