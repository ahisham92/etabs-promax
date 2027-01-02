# CSI ProMax Engine alone, without the AI chat: one-line install for Windows. No .exe of ours and no administrator rights.
#
#   irm https://raw.githubusercontent.com/ahisham92/etabs-promax/main/install-no-ai.ps1 | iex
#
# The same files as install.ps1, as the Engine only: no chat, no Claude Code used or installed, and nothing in the Tools
# menu of ETABS, SAFE or SAP2000 (an entry an earlier install made is taken out). The full install line with -WithAI
# adds the chat and the assistant in the Tools menus. Models, settings and updates are the same for both.
#
# This file is plain ASCII on purpose, and works in Windows PowerShell 5.1 and PowerShell 7.

& {
    $ProgressPreference = 'SilentlyContinue'
    $text = $null
    foreach ($address in @(
            'https://raw.githubusercontent.com/ahisham92/etabs-promax/main/install.ps1',
            'https://github.com/ahisham92/etabs-promax/releases/latest/download/install.ps1')) {
        try {
            $content = (Invoke-WebRequest -UseBasicParsing -Uri $address).Content
            if ($content -is [byte[]]) { $content = [Text.Encoding]::UTF8.GetString($content) }
            $text = ([string]$content).TrimStart([char]0xFEFF)
            if ($text -match 'function Install-CsiProMax') { break }
            $text = $null
        }
        catch { $text = $null }
    }
    if (-not $text) {
        Write-Host ''
        Write-Host 'CSI ProMax was not installed: the install script could not be downloaded from GitHub.' -ForegroundColor Red
        Write-Host ''
        return
    }
    & ([scriptblock]::Create($text)) -NoAI @args
} @args
