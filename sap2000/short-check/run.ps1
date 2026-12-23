# SAP2000 24 short check (#802): the field test's real-model step only, on one of CSI's own examples, with the code of
# one commit. Windows PowerShell 5.1 or PowerShell 7, no administrator rights. Needs the .NET 8 SDK (it builds).
# It works on copies in %LOCALAPPDATA%\CsiProMax\short-check; SAP2000's plug-in list is kept by the app's own code.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$commit = 'a509cec2c58ccb88325bfcb7e90e22a2050c1723'
$raw = 'https://raw.githubusercontent.com/ahisham92/etabs-promax/c2918c0fca495193c51e117688af27cea87774b4/sap2000/short-check/runner'
# AA 2015 Ex008 passed with this commit on 2026-12-23. This one lost its results the same way in report 1738.
$examples = @('AISC LRFD-93 SFD Ex002.sdb')

& {
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    if (Get-Process -Name SAP2000 -ErrorAction SilentlyContinue) { throw 'SAP2000 is open. Save and close it, then run this again. Nothing was started.' }
    $sdks = & dotnet --list-sdks
    if (-not ($sdks | Where-Object { [int]($_.Split('.')[0]) -ge 8 })) { throw 'The .NET 8 SDK was not found (dotnet --list-sdks). Nothing was started.' }
    $program = Join-Path $env:ProgramFiles 'Computers and Structures\SAP2000 24\Verification'
    $models = @($examples | ForEach-Object { $name = $_; $found = Get-ChildItem -LiteralPath $program -Recurse -File -Filter $name -ErrorAction SilentlyContinue | Select-Object -First 1; if ($found) { $found.FullName } else { Join-Path $program $name } })
    $missing = @($models | Where-Object { -not (Test-Path -LiteralPath $_) })
    if ($missing.Count) { throw "Not found: $($missing -join '; '). Nothing was started." }

    $root = Join-Path $env:LOCALAPPDATA 'CsiProMax\short-check'
    $code = Join-Path $root "etabs-promax-$commit"
    $runner = Join-Path $root 'runner'
    New-Item -ItemType Directory -Force $runner | Out-Null
    if (-not (Test-Path -LiteralPath (Join-Path $code 'CsiProMax.sln'))) {
        $zip = Join-Path $root 'code.zip'
        Invoke-WebRequest -UseBasicParsing "https://codeload.github.com/ahisham92/etabs-promax/zip/$commit" -OutFile $zip
        Expand-Archive -LiteralPath $zip -DestinationPath $root -Force
        Remove-Item -LiteralPath $zip
    }
    foreach ($f in 'ShortCheck.csproj', 'Program.cs') { Invoke-WebRequest -UseBasicParsing "$raw/$f" -OutFile (Join-Path $runner $f) }

    $built = Join-Path $root 'built'
    & dotnet build (Join-Path $runner 'ShortCheck.csproj') -c Release "-p:CsiRepo=$code" -o $built -v quiet -nologo
    if ($LASTEXITCODE -ne 0) { throw 'The build failed (see above). SAP2000 was not started.' }
    # The app starts a program only with its plug-ins beside it, and nothing of them is referenced (Ehab's first run stopped here, 2026-12-23).
    foreach ($plugin in 'CsiProMax.Plugin', 'CsiProMax.Plugin.Safe', 'CsiProMax.Plugin.Sap') {
        $out = Join-Path $root "plugin\$plugin"
        & dotnet build (Join-Path $code "src/$plugin/$plugin.csproj") -c Release -o $out -v quiet -nologo
        if ($LASTEXITCODE -ne 0) { throw "The build of $plugin failed (see above). SAP2000 was not started." }
        Get-ChildItem -LiteralPath $out -Filter 'CsiProMax*Plugin*.dll' | Copy-Item -Destination $built -Force
    }

    $results = Join-Path $root (Get-Date -Format 'MMdd-HHmm')
    & dotnet (Join-Path $built 'ShortCheck.dll') $results @models
    "Report: $(Join-Path $results 'report.md')"
}
