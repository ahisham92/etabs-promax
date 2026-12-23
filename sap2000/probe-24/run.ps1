# SAP2000 24.0.0: Ahmed's API probe (#802). Windows PowerShell 5.1. Works on copies, keeps SAP2000's plug-in list. (Ehab 2026-12-23)
param([switch]$CompileOnly)
$here = 'F:\TCC\CSI ProMax tests\sap24-probe2'; $dir = 'C:\Program Files\Computers and Structures\SAP2000 24'
Add-Type -Path "$dir\SAP2000v1.dll"
Add-Type -ReferencedAssemblies "$dir\SAP2000v1.dll", 'System.Core' -TypeDefinition (Get-Content "$here\Probe.cs" -Raw) -ErrorAction Stop
'compiled'
if ($CompileOnly) { return }
$v = "$dir\Verification\Design Examples"
$src = @{ A = "$v\Steel Frame\AISC LRFD-93 SFD Ex002.sdb"; B = "$v\Concrete Frame\TS 500-2000(R2018) CFD Ex001.sdb"; C = "$v\Aluminum Frame\AA 2015 AFD Ex008.sdb" }
$f = @{}
foreach ($k in 'A', 'B', 'C') { $d = "$here\$k"; if (Test-Path $d) { Remove-Item $d -Recurse -Force }; New-Item -ItemType Directory $d | Out-Null; Copy-Item $src[$k] $d; $f[$k] = Join-Path $d (Split-Path $src[$k] -Leaf); (Get-Item $f[$k]).IsReadOnly = $false }
$ini = Get-ChildItem "$env:LOCALAPPDATA\Computers and Structures\SAP2000 24" -Filter *.ini | Select-Object -First 1
Copy-Item $ini.FullName "$here\sap24.ini.backup" -Force
function Sec($x) { if ($x -match '(?s)\[PlugIn\].*?(?=\r?\n\[|$)') { $Matches[0] } else { '' } }
try { [Probe]::Main2($dir, $here, $f.A, $f.B, $f.C) } finally {
  $now = Get-Content $ini.FullName -Raw; $was = Get-Content "$here\sap24.ini.backup" -Raw
  if ((Sec $now) -ne (Sec $was)) { $now.Replace((Sec $now), (Sec $was)) | Set-Content $ini.FullName -NoNewline -Encoding Default; 'plug-in list put back' } else { 'plug-in list unchanged' }
}
'done'
