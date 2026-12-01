# CSI ProMax for the Claude desktop app: one line, no .exe of ours and no administrator rights.
#
#   irm https://raw.githubusercontent.com/ahisham92/etabs-promax/main/claude-desktop.ps1 | iex
#
# What it does:
#   Adds CSI ProMax's MCP server ("csi-promax") to the Claude desktop app's config (claude_desktop_config.json, for the
#   app from claude.ai and for the Store app). The app then starts it as
#       dotnet "%LOCALAPPDATA%\CsiProMax\desktop-mcp\<version>\CsiProMax.dll" --mcp
#   a copy of its own, so the install line and the hourly update never find a file in use. When a newer CSI ProMax
#   arrives (the install line or the hourly update), the app is moved to a copy of it, used from its next start.
#   Claude in the app can work with every ETABS, SAFE and SAP2000 window where CSI ProMax is open (Tools > CSI
#   ProMax in the program): read the model, model, load, run and check, with each call made in that program's window
#   and asked there as the chat's calls are. Only that one entry is written; the rest of the file is kept, and the
#   file as it was is saved once beside it (claude_desktop_config.json.before-csi-promax).
#   Quit the Claude app first (right-click its icon by the clock, Quit): it may write its own copy of the config back
#   when it quits. The line stops and says so while the app is open. Then open the app again.
#
# CSI ProMax must be installed first (install.ps1), in a version newer than 0.4.94.
#
# With options (all optional):
#   & ([scriptblock]::Create((irm https://raw.githubusercontent.com/ahisham92/etabs-promax/main/claude-desktop.ps1))) -Remove
#     -Remove         take CSI ProMax out of the app's config again, and delete its copies
#     -Folder <path>  CSI ProMax installed in another folder than Documents\CSI ProMax
#
# This file is plain ASCII on purpose, and works in Windows PowerShell 5.1 and PowerShell 7.

function Connect-CsiProMaxClaudeDesktop {
    [CmdletBinding()]
    param(
        [string]$Folder,
        [switch]$Remove
    )

    $ErrorActionPreference = 'Stop'
    function Say([string]$text, [string]$color = '') {
        if ($color) { Write-Host $text -ForegroundColor $color } else { Write-Host $text }
    }

    try {
        Say ''
        Say 'CSI ProMax for the Claude desktop app' 'Cyan'
        if ($env:OS -ne 'Windows_NT') { throw 'This is for Windows.' }
        if (-not $Folder) { $Folder = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'CSI ProMax' }
        $dll = Join-Path $Folder 'CsiProMax.dll'
        if (-not (Test-Path -LiteralPath $dll -PathType Leaf)) {
            throw "CSI ProMax is not in $Folder. Install it first: irm https://raw.githubusercontent.com/ahisham92/etabs-promax/main/install.ps1 | iex"
        }

        # The server came after 0.4.94: an older CsiProMax.dll would open its window instead.
        $version = $null
        try { $version = [Version](([string](Get-Item -LiteralPath $dll).VersionInfo.ProductVersion) -replace '[+-].*$', '') } catch { }
        if (-not $Remove -and $version -and $version -le [Version]'0.4.94') {
            throw ("CSI ProMax $version in $Folder is too old for the Claude desktop app (it needs a version newer than 0.4.94). " +
                   'Update it with the install line, then run this line again: irm https://raw.githubusercontent.com/ahisham92/etabs-promax/main/install.ps1 | iex')
        }

        # The dotnet that has the .NET 8 Desktop Runtime, which CsiProMax.dll needs (the install line put it there if missing).
        $dotnet = $null
        $places = @()
        if ($env:ProgramFiles) { $places += (Join-Path $env:ProgramFiles 'dotnet') }
        if ($env:LOCALAPPDATA) { $places += (Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet') }
        $found = Get-Command dotnet -ErrorAction SilentlyContinue
        if ($found) { $places += (Split-Path -Parent $found.Source) }
        foreach ($place in $places) {
            $exe = Join-Path $place 'dotnet.exe'
            $desktop = Join-Path $place 'shared\Microsoft.WindowsDesktop.App'
            if ((Test-Path -LiteralPath $exe) -and (Test-Path -LiteralPath $desktop) -and
                (Get-ChildItem -LiteralPath $desktop -Directory | Where-Object { $_.Name -like '8.*' })) { $dotnet = $exe; break }
        }
        if (-not $dotnet) {
            throw 'The .NET 8 Desktop Runtime was not found. Run the install line, which puts it in your user folder, then this line again.'
        }

        # The app keeps its config in memory and may write it back when it quits, which would undo this (a tester's PC,
        # 2026-12-01). So it is changed only while the app is closed.
        if (Get-Process -Name 'claude' -ErrorAction SilentlyContinue) {
            throw ('The Claude desktop app is open. Quit it first (right-click its icon by the clock, Quit, or run: ' +
                   "Get-Process claude | Stop-Process), then run this line again.")
        }

        # CsiProMax.dll writes the entry itself, as JSON, so a config file it can't read is left alone.
        $switches = @('--claude-desktop')
        if ($Remove) { $switches += '--remove' }
        # Its lines are kept to be shown indented; its errors, if any, show as they come (stderr is not redirected:
        # Windows PowerShell 5.1 would stop at the first error line with -ErrorAction Stop).
        $ErrorActionPreference = 'Continue'
        $output = & $dotnet $dll @switches
        $code = $LASTEXITCODE
        $ErrorActionPreference = 'Stop'
        foreach ($line in $output) { Say ('  ' + [string]$line) }
        if ($code -ne 0) { throw "Not every config file was changed (see above). Exit code $code." }

        Say ''
        if ($Remove) {
            Say '  CSI ProMax is out of the Claude desktop app. Quit the app (right-click its icon by the clock, Quit) and open it again.' 'Green'
        }
        else {
            Say '  Done. Now:' 'Green'
            Say '  1. Open the Claude desktop app.'
            Say '  2. Open ETABS, SAFE or SAP2000 and a model, then Tools > CSI ProMax in that program.'
            Say '  3. In the app, the tools button under the message box lists csi-promax. Ask Claude, for example:'
            Say '     "List the CSI models that are open" or "Check the story drifts of the open ETABS model".'
            Say '  CSI ProMax updates reach the app by themselves; it uses a new version from its next start.'
        }
        Say ''
    }
    catch {
        Say ''
        Say "CSI ProMax was not connected to the Claude desktop app: $($_.Exception.Message)" 'Red'
        Say ''
    }
}

Connect-CsiProMaxClaudeDesktop @args
