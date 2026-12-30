# CSI ProMax: the one SAFE check for the results shown after a Run, analysis and design (Ahmed 2026-12-30: "build literally
# everything so that we check once"). For a colleague with SAFE 20, 21, 22 or 23; docs/SAFE-ONE-CHECK.md says what it is for.
#
# It builds small models with everything CSI ProMax has not seen SAFE's own numbers of (end releases, partial fixity, rigid
# end zones, point loads, line springs, drop, ribbed and waffle slabs), opens three small models we have from SAFE 20.1
# and two of the examples SAFE comes with (a flat slab and a post-tensioned one), analyses each, designs the two
# examples, and keeps beside each: the solver's files, SAFE's own answers with every digit, and every table as CSV.
# A model of about 28,000 elements is only timed. Then the rest that only SAFE can show: the .f2k and .FDB files CSI ProMax writes
# imported and opened, slab design settings, the options of SAFE's forms, changes one at a time (SAFE 20.3 or newer) and a
# response spectrum case. The .f2k files come first: a person may have to import them by hand, and can leave after that.
#
# It starts its OWN SAFE through the API (it takes one licence while it runs) and closes it through the API. It never
# touches a SAFE that is open, never ends a process, and answers no box: a licence box is yours to answer. SAFE started
# through its API can empty its Tools menu list when it closes, so that part of its settings file is kept and put back.
# Result: Downloads\CSI ProMax SAFE check.zip.
#
# Started from CSI ProMax: Help > "Run the results check for SAFE" (Ahmed 2026-12-30: "why should they paste this, not update as we do
# always"). Field/SafeCheck.cs puts this script and its files in one folder and says in CPM_SAFE_FOLDER which SAFE to use.
#
# It starts in Windows PowerShell 5.1. SAFE 21 and older can only be reached from there (their API is a .NET Framework library).
# SAFE 22 and newer run on .NET 8: for those it goes on in PowerShell 7 by itself, see "which PowerShell" below. No administrator rights.
#
# This file is plain ASCII on purpose. The API calls are those SAFE 23.1 lists (field test of 2026-11-27); it has not been run in SAFE yet.
$ErrorActionPreference = "Stop"

# ---- which SAFE: the one CSI ProMax names, else the newest of the PC (for another one: $safeVersion = "SAFE 21" first) ----
$want = if ($safeVersion) { "$safeVersion" } else { "SAFE 2*" }
if ($env:CPM_SAFE_FOLDER) { $want = $env:CPM_SAFE_FOLDER; $safeDir = Get-Item $env:CPM_SAFE_FOLDER -ErrorAction SilentlyContinue | Where-Object { Test-Path (Join-Path $_.FullName "SAFEv1.dll") } }
else {
  $safeDir = Get-ChildItem "C:\Program Files\Computers and Structures" -Directory -Filter $want -ErrorAction SilentlyContinue |
    Where-Object { Test-Path (Join-Path $_.FullName "SAFEv1.dll") } | Sort-Object Name -Descending | Select-Object -First 1
}
if (-not $safeDir) { Write-Host "No SAFE with its API file SAFEv1.dll was found ($want). Nothing was started."; return }
$apiFile = Join-Path $safeDir.FullName "SAFEv1.dll"

# ---- which PowerShell: the one whose .NET this SAFE's API file was made for ----
$core = $PSVersionTable.PSEdition -eq "Core"
$needs = @(if ($core) { [Reflection.Assembly]::LoadFrom($apiFile).GetReferencedAssemblies() } else { [Reflection.Assembly]::ReflectionOnlyLoadFrom($apiFile).GetReferencedAssemblies() }) | ForEach-Object { $_.Name }
# The same rule as CSI ProMax's own (EtabsApi.RunsOnFramework): SAFE 21 and older.
$framework = ($needs -contains "mscorlib") -and ($needs -notcontains "System.Runtime") -and ($needs -notcontains "netstandard")
if ($core -and $framework) { Write-Host "$($safeDir.Name) can only be reached from Windows PowerShell 5.1 (powershell.exe), not from PowerShell 7. Nothing was started."; return }
function PowerShell7 {
  $own = Join-Path $env:LOCALAPPDATA "CsiProMax\PowerShell 7\pwsh.exe"
  $places = @(Get-Command pwsh.exe -ErrorAction SilentlyContinue | ForEach-Object { $_.Source }) + (Join-Path $env:ProgramFiles "PowerShell\7\pwsh.exe") + $own
  foreach ($p in $places) {
    if (-not $p -or -not (Test-Path $p)) { continue }
    # 7.4 is the first on .NET 8
    try { $is = (& $p -NoProfile -Command '$PSVersionTable.PSVersion.ToString()') -replace "-.*$", ""; if ([version]$is -ge [version]"7.4") { return $p } } catch {}
  }
  return $null
}
# Microsoft's own zip of PowerShell 7, unpacked in CSI ProMax's folder: nothing is installed. Its SHA-256 is the one Microsoft lists with it.
function GetPowerShell7 {
  $url = "https://github.com/PowerShell/PowerShell/releases/download/v7.4.6/PowerShell-7.4.6-win-x64.zip"; $sum = "ED49CE5ADB2162CC4A835D740486BE729BA904627CCA71FCB6C2B95BE11B993D"
  $to = Join-Path $env:LOCALAPPDATA "CsiProMax\PowerShell 7"; $pack = "$to.zip"
  Write-Host "$($safeDir.Name) runs on .NET 8, which needs PowerShell 7, and this PC does not have it." -ForegroundColor Yellow
  Write-Host "It can be downloaded now from Microsoft's page on GitHub (about 105 MB) into $to. Nothing is installed, and you can delete the folder afterwards." -ForegroundColor Yellow
  if ((Read-Host "Type yes to download it, or press Enter to stop") -ne "yes") { return $null }
  try {
    New-Item -ItemType Directory (Split-Path $to -Parent) -Force | Out-Null
    [Net.ServicePointManager]::SecurityProtocol = "Tls12"; $ProgressPreference = "SilentlyContinue"
    Invoke-WebRequest $url -OutFile $pack -UseBasicParsing
    if ((Get-FileHash $pack -Algorithm SHA256).Hash -ne $sum) { Write-Host "The download is not the file Microsoft lists, so it is not used."; return $null }
    Expand-Archive $pack $to -Force
    return (PowerShell7)
  } catch { Write-Host "PowerShell 7 was not downloaded: $($_.Exception.Message)"; return $null }
  finally { if (Test-Path $pack) { Remove-Item $pack } }
}
if (-not $core -and -not $framework) {
  $seven = PowerShell7
  # An API file for .NET Standard can be used from here too; one for .NET 8 alone cannot.
  if (-not $seven -and ($needs -contains "System.Runtime")) {
    $seven = GetPowerShell7
    if (-not $seven) { Write-Host "$($safeDir.Name) cannot be checked without PowerShell 7. Nothing was started."; return }
  }
  if ($seven) {
    if (-not $PSCommandPath) { Write-Host "Please start this check from CSI ProMax: Help > Run the results check for SAFE. Nothing was started."; return }
    Write-Host "$($safeDir.Name) runs on .NET 8: going on in PowerShell 7 ($seven)"
    $env:CPM_SAFE_FOLDER = $safeDir.FullName
    & $seven -NoProfile -ExecutionPolicy Bypass -File $PSCommandPath
    return
  }
}

$inv = [Globalization.CultureInfo]::InvariantCulture
$root = Join-Path (Join-Path $env:USERPROFILE "Downloads") "CSI ProMax SAFE check"
# An earlier check is kept under its own time, never deleted.
if (Test-Path $root) { Rename-Item $root ((Split-Path $root -Leaf) + (Get-Item $root).LastWriteTime.ToString(" yyyy-MM-dd HHmmss", $inv)) }
New-Item -ItemType Directory $root | Out-Null
$logFile = Join-Path $root "check.log"
function Say($t) { $line = (Get-Date -Format "HH:mm:ss") + "  " + $t; Write-Host $line; Add-Content -Path $logFile -Value $line }
function N($x) { return ([double]$x).ToString("R", $inv) }
# One API call: say what it answered, keep going on a refusal so one bad call never loses the whole check.
# Its own names are long ones: the block sees them, so a short one would hide a $b or $r of the caller.
function Api($apiLabel, [scriptblock]$apiCall) {
  try { $apiAnswer = & $apiCall; if ($apiAnswer -is [array]) { $apiAnswer = $apiAnswer[0] }; if ("$apiAnswer" -ne "0") { Say "  $apiLabel answered $apiAnswer" }; return $apiAnswer }
  catch { Say "  $apiLabel FAILED: $($_.Exception.Message)"; return -1 }
}

Add-Type -Path $apiFile
Say "SAFE folder: $($safeDir.FullName), its API file needs $($needs -join ', '); PowerShell $($PSVersionTable.PSVersion)"

# Keep each SAFE settings file's [PlugIn] section, to put back after SAFE closes.
$settingsRoot = Join-Path $env:LOCALAPPDATA "Computers and Structures"
$kept = @{}
foreach ($ini in Get-ChildItem $settingsRoot -Directory -Filter "SAFE *" -ErrorAction SilentlyContinue | ForEach-Object { Get-ChildItem $_.FullName -Filter *.ini -File }) {
  $kept[$ini.FullName] = [IO.File]::ReadAllText($ini.FullName, [Text.Encoding]::GetEncoding(28591))
}
function PlugInSection([string]$text) {
  $m = [regex]::Match($text, "(?ims)^\[PlugIn\][^\[]*")
  if ($m.Success) { return $m.Value.TrimEnd() } else { return $null }
}
function PutBackPlugIns {
  foreach ($ini in $kept.Keys) {
    try {
      if (-not (Test-Path $ini)) { continue }
      $before = PlugInSection $kept[$ini]
      $text = [IO.File]::ReadAllText($ini, [Text.Encoding]::GetEncoding(28591))
      $now = PlugInSection $text
      if (-not $before -or -not $now -or $before -eq $now) { continue }
      $text = $text.Replace($now, $before)
      [IO.File]::WriteAllText($ini, $text, [Text.Encoding]::GetEncoding(28591))
      Say "Tools menu list put back in $ini"
    } catch { Say "could not put back the Tools menu list in ${ini}: $($_.Exception.Message)" }
  }
}

$helper = New-Object SAFEv1.Helper
Say "starting a SAFE of its own (answer its licence box if one appears)"
try {
  $app = $helper.CreateObject((Join-Path $safeDir.FullName "SAFE.exe"))
  if (-not $app) { throw "it gave no application object" }
  $started = $app.ApplicationStart(); if ($started -ne 0) { throw "it answered $started" }
  $m = $app.SapModel
  if (-not $m) { throw "it gave no model" }
} catch {
  Say "SAFE could not be started: $($_.Exception.Message)"
  Say "If a new empty SAFE is open, close it yourself. Please send this file: $logFile"
  if ($app) { try { $app.ApplicationExit($false) | Out-Null } catch {} }
  Start-Sleep -Seconds 5; PutBackPlugIns; return
}
$version = try { $v = ""; $d = 0.0; $m.GetVersion([ref]$v, [ref]$d) | Out-Null; $v } catch { "?" }
Say "SAFE version: $version"
$item = [SAFEv1.eItemType]::Objects

function Point([double]$x, [double]$y, [double]$z) {
  $name = ""; Api "point $x,$y,$z" { $m.PointObj.AddCartesian($x, $y, $z, [ref]$name, "", "Global", $false, 0) } | Out-Null; return $name
}
function Frame([double[]]$a, [double[]]$b, [string]$prop) {
  $name = ""; Api "frame" { $m.FrameObj.AddByCoord($a[0], $a[1], $a[2], $b[0], $b[1], $b[2], [ref]$name, $prop, "", "Global") } | Out-Null; return $name
}
function Fix([string]$p, [bool]$rot) {
  [bool[]]$r = @($true, $true, $true, $rot, $rot, $rot); Api "restraint $p" { $m.PointObj.SetRestraint($p, [ref]$r, [SAFEv1.eItemType]::Objects) } | Out-Null
}
function Load([string]$p, [string]$pat, [double[]]$v) {
  [double[]]$f = $v; Api "load $pat on $p" { $m.PointObj.SetLoadForce($p, $pat, [ref]$f, $true, "Global", [SAFEv1.eItemType]::Objects) } | Out-Null
}

function CaseNames { $n = 0; [string[]]$c = $null; $m.LoadCases.GetNameList([ref]$n, [ref]$c, [Enum]::ToObject([SAFEv1.eLoadCaseType], 0)) | Out-Null; return ,$c }
function ComboNames { $n = 0; [string[]]$c = $null; $m.RespCombo.GetNameList([ref]$n, [ref]$c) | Out-Null; return ,$c }

# ---- the models built here, in kN, m, C ----
function Basics {
  Api "new model" { $m.InitializeNewModel([SAFEv1.eUnits]::kN_m_C) } | Out-Null
  Api "grid-only model" { $m.File.NewGridOnly(1, 3, 3, 3, 3, 6, 6) } | Out-Null
  Api "units" { $m.SetPresentUnits([SAFEv1.eUnits]::kN_m_C) } | Out-Null
  Api "material" { $m.PropMaterial.SetMaterial("C30", [SAFEv1.eMatType]::Concrete, -1, "", "") } | Out-Null
  Api "material E" { $m.PropMaterial.SetMPIsotropic("C30", 30000000, 0.2, 0.00001, 0) } | Out-Null
  Api "material weight" { $m.PropMaterial.SetWeightAndMass("C30", 1, 25, 0) } | Out-Null
  Api "column section" { $m.PropFrame.SetRectangle("COL", "C30", 0.5, 0.4, -1, "", "") } | Out-Null
  Api "beam section" { $m.PropFrame.SetRectangle("BM", "C30", 0.6, 0.3, -1, "", "") } | Out-Null
  $had = CaseNames
  if ($had -notcontains "Live") { Api "pattern Live" { $m.LoadPatterns.Add("Live", [SAFEv1.eLoadPatternType]::Live, 0, $true) } | Out-Null }
}
function Pattern([string]$p) { Api "pattern $p" { $m.LoadPatterns.Add($p, [SAFEv1.eLoadPatternType]::Other, 0, $true) } | Out-Null }
function Column([double]$x, [double]$y) {
  $c = Frame @($x, $y, 0) @($x, $y, 3) "COL"
  $a = ""; $b = ""; Api "column ends" { $m.FrameObj.GetPoints($c, [ref]$a, [ref]$b) } | Out-Null; Fix $a $true
}
function Release([string]$beam, [int[]]$atI, [int[]]$atJ, [double]$spring) {
  # 0 to 5: along 1, 2, 3, about 1, 2, 3
  [bool[]]$ii = @($false) * 6; [bool[]]$jj = @($false) * 6; [double[]]$s = @(0.0) * 6; [double[]]$e = @(0.0) * 6
  foreach ($k in $atI) { $ii[$k] = $true; $s[$k] = $spring }; foreach ($k in $atJ) { $jj[$k] = $true; $e[$k] = $spring }
  Api "releases of $beam" { $m.FrameObj.SetReleases($beam, [ref]$ii, [ref]$jj, [ref]$s, [ref]$e, $item) } | Out-Null
}
function Slab([double]$x, [double]$y, [double]$w, [double]$h, [string]$prop) {
  [double[]]$xs = @($x, ($x + $w), ($x + $w), $x); [double[]]$ys = @($y, $y, ($y + $h), ($y + $h)); [double[]]$zs = @(3.0) * 4; $area = ""
  Api "slab $prop" { $m.AreaObj.AddByCoord(4, [ref]$xs, [ref]$ys, [ref]$zs, [ref]$area, $prop, "", "Global") } | Out-Null; return $area
}
function SlabProp([string]$p, $type, [double]$t) { Api "slab property $p" { $m.PropArea.SetSlab($p, $type, [SAFEv1.eShellType]::ShellThick, "C30", $t, -1, "", "") } | Out-Null }

function Build($name) {
  Basics
  switch ($name) {
    "ends" {
      # A row of portals, one for each kind of end. Each load is a load case of its own, so a difference says which.
      foreach ($p in @("Point", "Moment", "Trapezoid", "Side", "Temp")) { Pattern $p }
      $y = 0.0
      foreach ($kind in @("fixed", "M3 at I", "M2 and M3 at both", "T at I", "V2 at J", "M3 spring at both", "rigid 0.5", "rigid 1 and M3 at J", "offsets and M3 at I", "P at J")) {
        Column 0 $y; Column 5 $y
        $b = Frame @(0, $y, 3) @(5, $y, 3) "BM"
        Say "  beam $b : $kind"
        Api "offsets" { $m.FrameObj.SetEndLengthOffset($b, $false, 0, 0, 0, $item) } | Out-Null
        switch ($kind) {
          "M3 at I" { Release $b @(5) @() 0 }
          "M2 and M3 at both" { Release $b @(4, 5) @(4, 5) 0 }
          "T at I" { Release $b @(3) @() 0 }
          "V2 at J" { Release $b @() @(1) 0 }
          "P at J" { Release $b @() @(0) 0 }
          "M3 spring at both" { Release $b @(5) @(5) 8000 }
          "rigid 0.5" { Api "offsets" { $m.FrameObj.SetEndLengthOffset($b, $false, 0.25, 0.2, 0.5, $item) } | Out-Null }
          "rigid 1 and M3 at J" { Api "offsets" { $m.FrameObj.SetEndLengthOffset($b, $false, 0.25, 0.2, 1, $item) } | Out-Null; Release $b @() @(5) 0 }
          "offsets and M3 at I" { Api "offsets" { $m.FrameObj.SetEndLengthOffset($b, $false, 0.25, 0.2, 0, $item) } | Out-Null; Release $b @(5) @() 0 }
        }
        Api "line load" { $m.FrameObj.SetLoadDistributed($b, "Live", 1, 10, 0, 1, 12, 12, "Global", $true, $true, $item) } | Out-Null
        Api "point load" { $m.FrameObj.SetLoadPoint($b, "Point", 1, 10, 0.35, 20, "Global", $true, $true, $item) } | Out-Null
        Api "point load near the support" { $m.FrameObj.SetLoadPoint($b, "Point", 1, 10, 0.02, 7, "Global", $true, $false, $item) } | Out-Null
        Api "point moment" { $m.FrameObj.SetLoadPoint($b, "Moment", 2, 3, 0.6, 9, "Local", $true, $true, $item) } | Out-Null
        Api "trapezoid" { $m.FrameObj.SetLoadDistributed($b, "Trapezoid", 1, 10, 0.2, 0.8, 5, 15, "Global", $true, $true, $item) } | Out-Null
        Api "side load" { $m.FrameObj.SetLoadDistributed($b, "Side", 1, 3, 0, 1, 3, 3, "Local", $true, $true, $item) } | Out-Null
        Api "temperature" { $m.FrameObj.SetLoadTemperature($b, "Temp", 1, 20, "", $true, $item) } | Out-Null
        $y += 3
      }
    }
    "line-springs" {
      SlabProp "MAT" ([SAFEv1.eSlabType]::Mat) 0.5
      Api "line spring" { $m.PropLineSpring.SetLineSpringProp("LS", 0, 0, 20000, 0, 0, 0, -1, "", "") } | Out-Null
      $s = Slab 0 0 8 6 "MAT"
      foreach ($at in @(0.0, 6.0)) { $b = Frame @(0, $at, 3) @(8, $at, 3) "BM"; Api "spring of $b" { $m.FrameObj.SetSpringAssignment($b, "LS", $item) } | Out-Null }
      # held against sliding at two corners
      foreach ($c in @(@(0, 0), @(8, 0))) { $p = Point $c[0] $c[1] 3; [bool[]]$r = @($true, $true, $false, $false, $false, $false); Api "held" { $m.PointObj.SetRestraint($p, [ref]$r, $item) } | Out-Null }
      Api "live load" { $m.AreaObj.SetLoadUniform($s, "Live", 5, 10, $true, "Global", $item) } | Out-Null
      $p = Point 3 2 3; Load $p "Live" @(0, 0, -40, 0, 0, 0)
    }
    "slab-kinds" {
      SlabProp "FLAT" ([SAFEv1.eSlabType]::Slab) 0.2
      SlabProp "DROP" ([SAFEv1.eSlabType]::Drop) 0.4
      SlabProp "STIFF" ([SAFEv1.eSlabType]::Stiff) 0.2
      SlabProp "RIB" ([SAFEv1.eSlabType]::Ribbed) 0.4
      Api "ribs" { $m.PropArea.SetSlabRibbed("RIB", 0.4, 0.1, 0.15, 0.12, 0.75, 1) } | Out-Null
      SlabProp "WAFFLE" ([SAFEv1.eSlabType]::Waffle) 0.4
      Api "waffle" { $m.PropArea.SetSlabWaffle("WAFFLE", 0.4, 0.1, 0.15, 0.12, 0.75, 0.75) } | Out-Null
      Pattern "Temp"
      $x = 0.0
      foreach ($prop in @("FLAT", "RIB", "WAFFLE")) {
        foreach ($c in @(0.0, 6.0)) { Column $x $c; Column ($x + 6) $c }
        $s = Slab $x 0 6 6 $prop
        Api "live load" { $m.AreaObj.SetLoadUniform($s, "Live", 5, 10, $true, "Global", $item) } | Out-Null
        Api "temperature" { $m.AreaObj.SetLoadTemperature($s, "Temp", 1, 20, "", $true, $item) } | Out-Null
        $x += 8
      }
      Slab 4.5 4.5 1.5 1.5 "DROP" | Out-Null
      Slab 0 0 0.5 0.5 "STIFF" | Out-Null
    }
    "large" {
      SlabProp "FLAT" ([SAFEv1.eSlabType]::Slab) 0.3
      $s = Slab 0 0 200 200 "FLAT"
      for ($i = 0; $i -le 25; $i++) { for ($j = 0; $j -le 25; $j++) { Column (8 * $i) (8 * $j) } }
      Api "live load" { $m.AreaObj.SetLoadUniform($s, "Live", 5, 10, $true, "Global", $item) } | Out-Null
    }
  }
}

# The rows are written by a few lines of C#: PowerShell itself takes minutes for a hundred thousand of them.
Add-Type -TypeDefinition @"
public static class CpmRows {
  public static void Write(System.IO.TextWriter w, object[] columns, int rows) {
    var inv = System.Globalization.CultureInfo.InvariantCulture;
    for (int r = 0; r < rows; r++) {
      for (int c = 0; c < columns.Length; c++) {
        if (c > 0) w.Write('\t');
        var a = columns[c] as System.Array;
        if (a == null || r >= a.Length) continue;
        object x = a.GetValue(r);
        if (x is double) w.Write(((double)x).ToString("R", inv)); else w.Write(x);
      }
      w.WriteLine();
    }
  }
}
"@

# A call of a part of the API, its arguments built from the call's own parameter list, written with every digit: one line per
# result, the columns in the call's own order.
function Dump($w, $of, [Type]$type, [string]$call) {
  $method = $type.GetMethod($call)
  if (-not $method) { Say "  $call is not in this SAFE"; if ($w) { $w.WriteLine("== $call answer none rows 0  ()") }; return }
  $ps = $method.GetParameters(); $args2 = New-Object 'object[]' $ps.Length
  for ($i = 0; $i -lt $ps.Length; $i++) {
    $t = $ps[$i].ParameterType; if ($t.IsByRef) { $t = $t.GetElementType() }
    if ($i -eq 0 -and $t -eq [string]) { $args2[$i] = "All" }
    elseif ($t.IsEnum) { $args2[$i] = [Enum]::ToObject($t, 2) }
    elseif ($t -eq [string[]]) { $args2[$i] = [string[]]@() }
    elseif ($t -eq [double[]]) { $args2[$i] = [double[]]@() }
    elseif ($t -eq [int[]]) { $args2[$i] = [int[]]@() }
    elseif ($t.IsValueType) { $args2[$i] = [Activator]::CreateInstance($t) }
    else { $args2[$i] = $null }
  }
  $watch = [Diagnostics.Stopwatch]::StartNew()
  try { $ret = $method.Invoke($of, $args2) } catch { $ret = "$($_.Exception.InnerException.Message)" -replace "[()\s]+", "-" }
  Say ("  $call answered $ret in {0:N1} s" -f $watch.Elapsed.TotalSeconds)
  $rows = 0; $cols = @(); $names = @()
  for ($i = 0; $i -lt $ps.Length; $i++) {
    if ($ps[$i].Name -in @("NumberResults", "NumberItems")) { $rows = [int]$args2[$i] }
    elseif ($args2[$i] -is [array] -and ($i -gt 0 -or $ps[0].ParameterType.IsByRef)) { $cols += ,$args2[$i]; $names += $ps[$i].Name; if ($args2[$i].Length -gt $rows -and -not ($ps.Name -match "^Number(Results|Items)$")) { $rows = $args2[$i].Length } }
  }
  if ($null -eq $w) { Say "    $rows rows"; return }
  $w.WriteLine("== $call answer $ret rows $rows  (" + ($names -join " ") + ")")
  [CpmRows]::Write($w, [object[]]$cols, $rows)
}

$calls = @("JointDispl", "JointReact", "FrameForce", "FrameJointForce", "AreaForceShell", "AreaStressShell", "AreaStrainShell", "AreaJointForceShell")
function Numeric($folder, [bool]$timeOnly) {
  $cases = CaseNames
  $m.Results.Setup.DeselectAllCasesAndCombosForOutput() | Out-Null
  if ($timeOnly) { $cases = @($cases | Where-Object { $_ -eq "Live" }) }
  foreach ($c in $cases) { $m.Results.Setup.SetCaseSelectedForOutput($c, $true) | Out-Null }
  if ($timeOnly) { foreach ($call in $calls) { Dump $null $m.Results ([SAFEv1.cAnalysisResults]) $call }; return }
  $w = New-Object IO.StreamWriter((Join-Path $folder "numeric results.txt"), $false, [Text.Encoding]::ASCII)
  try {
    foreach ($call in $calls) { Dump $w $m.Results ([SAFEv1.cAnalysisResults]) $call }
    $w.WriteLine("== CaseLoads (Case Pattern Factor)")
    foreach ($c in $cases) {
      $n = 0; [string[]]$t = $null; [string[]]$p = $null; [double[]]$f = $null
      try { if ($m.LoadCases.StaticLinear.GetLoads($c, [ref]$n, [ref]$t, [ref]$p, [ref]$f) -eq 0) { for ($i = 0; $i -lt $n; $i++) { if ($t[$i] -eq "Load") { $w.WriteLine(($c, $p[$i], (N $f[$i])) -join "`t") } } } } catch {}
    }
    $w.WriteLine("== Releases (Name I1 I2 I3 I4 I5 I6 J1 J2 J3 J4 J5 J6 KI1 KI2 KI3 KI4 KI5 KI6 KJ1 KJ2 KJ3 KJ4 KJ5 KJ6)")
    $n = 0; [string[]]$names = $null; $m.FrameObj.GetNameList([ref]$n, [ref]$names) | Out-Null
    foreach ($q in $names) {
      [bool[]]$ii = $null; [bool[]]$jj = $null; [double[]]$s = $null; [double[]]$e = $null
      try { if ($m.FrameObj.GetReleases($q, [ref]$ii, [ref]$jj, [ref]$s, [ref]$e) -eq 0) { $w.WriteLine((@($q) + $ii + $jj + ($s | ForEach-Object { N $_ }) + ($e | ForEach-Object { N $_ })) -join "`t") } } catch {}
    }
  } finally { $w.Close() }
}

function Tables($folder, [string]$sub) {
  $dir = Join-Path $folder $sub; New-Item -ItemType Directory $dir | Out-Null
  [string[]]$cases = CaseNames; [string[]]$combos = ComboNames
  Api "cases for display" { $m.DatabaseTables.SetLoadCasesSelectedForDisplay([ref]$cases) } | Out-Null
  Api "combos for display" { $m.DatabaseTables.SetLoadCombinationsSelectedForDisplay([ref]$combos) } | Out-Null
  $c = 0; [string[]]$keys = $null; [string[]]$names = $null; [int[]]$imp = $null
  Api "table list" { $m.DatabaseTables.GetAvailableTables([ref]$c, [ref]$keys, [ref]$names, [ref]$imp) } | Out-Null
  $done = 0
  $fields = New-Object IO.StreamWriter((Join-Path $dir "column names.txt"), $false, [Text.Encoding]::UTF8)
  foreach ($key in $keys) {
    $file = Join-Path $dir (($key -replace '[^A-Za-z0-9 ._-]', '_') + ".csv")
    [string[]]$fl = $null; $v = 0
    try { if ($m.DatabaseTables.GetTableForDisplayCSVFile($key, [ref]$fl, "", [ref]$v, $file, ",") -eq 0) { $done++ } } catch {}
    # the names SAFE's API gives the table's columns, which its CSV does not have
    if ($fl) { $fields.WriteLine($key + "`t" + ($fl -join "|")) }
  }
  $fields.Close()
  Say "  $done of $c tables written"
}

# ---- slab design settings: one small model for each design code, every item of its form changed in the file by CSI ProMax ----
# Every slab design preference table of the open model, as SAFE reads it.
function Preferences($file) {
  $w = New-Object IO.StreamWriter($file, $false, [Text.Encoding]::UTF8)
  try {
    $c = 0; [string[]]$keys = $null; [string[]]$names = $null; [int[]]$imp = $null; [bool[]]$none = $null
    Api "every table" { $m.DatabaseTables.GetAllTables([ref]$c, [ref]$keys, [ref]$names, [ref]$imp, [ref]$none) } | Out-Null
    foreach ($key in @($keys | Where-Object { $_ -like "*Slab Design*Preferences*" -or $_ -like "*Slab*Design*Overwrites*" })) {
      $v = 0; $n = 0; [string[]]$fields = $null; [string[]]$data = $null
      $answer = try { $m.DatabaseTables.GetTableForEditingArray($key, "", [ref]$v, [ref]$fields, [ref]$n, [ref]$data) } catch { $_.Exception.Message }
      if ("$answer" -ne "0" -or -not $fields) { $w.WriteLine("$key | no answer | $answer"); continue }
      if (-not $data -or $data.Length -eq 0) { $w.WriteLine("$key | no rows | " + ($fields -join ",")); continue }
      for ($i = 0; $i -lt $data.Length; $i++) { $w.WriteLine("$key | " + $fields[$i % $fields.Length] + " | " + $data[$i]) }
    }
  } finally { $w.Close() }
}
# One field of the one row of a preference table, set through SAFE's own table and applied.
function SetPreference([string]$table, $values) {
  $v = 0; $n = 0; [string[]]$fields = $null; [string[]]$data = $null
  if ((Api "read $table" { $m.DatabaseTables.GetTableForEditingArray($table, "", [ref]$v, [ref]$fields, [ref]$n, [ref]$data) }) -ne 0 -or -not $fields -or -not $data) { Say "  $table has no row to change"; return }
  foreach ($field in $values.Keys) { $at = [Array]::IndexOf($fields, $field); if ($at -ge 0) { Say "  $field was $($data[$at]), sent $($values[$field])"; $data[$at] = $values[$field] } else { Say "  $table has no field $field" } }
  Api "set $table" { $m.DatabaseTables.SetTableForEditingArray($table, [ref]$v, [ref]$fields, $n, [ref]$data) } | Out-Null
  $fatal = 0; $errors = 0; $warnings = 0; $infos = 0; $log = ""
  Api "apply $table" { $m.DatabaseTables.ApplyEditedTables($true, [ref]$fatal, [ref]$errors, [ref]$warnings, [ref]$infos, [ref]$log) } | Out-Null
  Say "  applied: $fatal fatal, $errors errors, $warnings warnings. $log"
}
function DesignSettings {
  $folder = Join-Path $root "design-settings"; $files = Join-Path $folder "tables"; New-Item -ItemType Directory $files | Out-Null
  Say "design-settings : a small model for each slab design code, with every setting changed by CSI ProMax"
  if (-not (Files "safe-design-files.zip" $files)) { return }
  foreach ($one in Get-ChildItem $files -Filter "*.FDB" | Sort-Object Name) {
    Say "  $($one.BaseName)"
    if ((Api "open $($one.Name)" { $m.File.OpenFile($one.FullName) }) -ne 0) { continue }
    Preferences (Join-Path $files "$($one.BaseName) read by SAFE.txt")
    Api "save $($one.Name)" { $m.File.Save((Join-Path $files "$($one.BaseName) saved by SAFE.FDB")) } | Out-Null
    if ($one.BaseName -eq "Chinese 2010") {
      # The two settings no file shows a place for: set in SAFE, saved, and read again from the saved file.
      SetPreference "Concrete Slab Design Preferences - Chinese 2010" ([ordered]@{ MinNegRRatio = "0.31"; MinPosRRatio = "0.27" })
      Preferences (Join-Path $files "Chinese 2010 ratios set.txt")
      $set = Join-Path $files "Chinese 2010 ratios set.FDB"
      Api "save the ratios" { $m.File.Save($set) } | Out-Null
      if ((Api "open the ratios again" { $m.File.OpenFile($set) }) -eq 0) { Preferences (Join-Path $files "Chinese 2010 ratios opened again.txt") }
    }
  }
}

# ---- SAFE's forms and options (pull request 1253): our own files opened by SAFE, and the same options made by SAFE ----
# A table of the open model as SAFE lets it be edited, with the field names of its API; its name is looked up in SAFE's own list.
function EditTable([string]$like) {
  $c = 0; [string[]]$keys = $null; [string[]]$names = $null; [int[]]$imp = $null; [bool[]]$none = $null
  Api "every table" { $m.DatabaseTables.GetAllTables([ref]$c, [ref]$keys, [ref]$names, [ref]$imp, [ref]$none) } | Out-Null
  $key = $keys | Where-Object { $_ -like $like } | Select-Object -First 1
  if (-not $key) { Say "  SAFE lists no table like $like"; return $null }
  $v = 0; $n = 0; [string[]]$fields = $null; [string[]]$data = $null
  if ((Api "read $key" { $m.DatabaseTables.GetTableForEditingArray($key, "", [ref]$v, [ref]$fields, [ref]$n, [ref]$data) }) -ne 0 -or -not $fields) { return $null }
  Say "  ${key}: $n rows of $($fields -join ', ')"
  return @{ Key = $key; Version = $v; Fields = $fields; Rows = $n; Data = $data }
}
# Some fields of the first row a test finds, by patterns of their names without spaces and signs; refused alone, so the others still go in.
function EditRow([string]$like, [scriptblock]$which, $values) {
  $t = EditTable $like
  if (-not $t -or -not $t.Data -or $t.Data.Length -eq 0) { Say "  nothing to change in $like"; return }
  $wide = $t.Fields.Length; $row = -1
  for ($r = 0; $r -lt $t.Data.Length / $wide -and $row -lt 0; $r++) { $cells = $t.Data[($r * $wide)..($r * $wide + $wide - 1)]; if (& $which $cells) { $row = $r } }
  if ($row -lt 0) { Say "  no row to change in $like"; return }
  foreach ($pattern in $values.Keys) {
    $hit = $false
    for ($i = 0; $i -lt $wide; $i++) {
      if (($t.Fields[$i] -replace "[^A-Za-z0-9]", "") -like $pattern) { $hit = $true; $at = $row * $wide + $i; Say "  $($t.Fields[$i]) was '$($t.Data[$at])', sent '$($values[$pattern])'"; $t.Data[$at] = $values[$pattern] }
    }
    if (-not $hit) { Say "  no field like $pattern" }
  }
  $v = $t.Version; [string[]]$fields = $t.Fields; [string[]]$data = $t.Data
  Api "set $($t.Key)" { $m.DatabaseTables.SetTableForEditingArray($t.Key, [ref]$v, [ref]$fields, $t.Rows, [ref]$data) } | Out-Null
  $fatal = 0; $errors = 0; $warnings = 0; $infos = 0; $log = ""
  Api "apply $($t.Key)" { $m.DatabaseTables.ApplyEditedTables($true, [ref]$fatal, [ref]$errors, [ref]$warnings, [ref]$infos, [ref]$log) } | Out-Null
  Say "  applied: $fatal fatal, $errors errors, $warnings warnings. $log"
}
# How many beams, columns, walls and floors the open model holds.
function Held {
  $n = 0; [string[]]$l = $null; $all = 0
  foreach ($of in $m.FrameObj, $m.AreaObj) { try { if ($of.GetNameList([ref]$n, [ref]$l) -eq 0) { $all += $n } } catch {} }
  return $all
}
function TextTypes { return @([Enum]::GetValues([SAFEv1.eFileTypeIO]) | Where-Object { "$_" -like "*Text*" }) }
# A .f2k put into the SAFE of this check. SAFE 20.1 and 23.1 answer that they opened one and hold an empty model (our field tests), so
# the objects are counted; then SAFE's import call is tried, and last a person imports it, as File > Import is the way SAFE has.
function ImportText([string]$file) {
  $leaf = Split-Path $file -Leaf
  function NewModel { Api "new model" { $m.InitializeNewModel([SAFEv1.eUnits]::kN_m_C) } | Out-Null; Api "blank model" { $m.File.NewBlank() } | Out-Null }
  NewModel
  # SAFE 20 and 21 have no import call, and given a .f2k to open, SAFE 20 shows a box ("Error decompressing file") and waits for a person.
  if (-not $framework) {
  if ((Api "open $leaf" { $m.File.OpenFile($file) }) -eq 0 -and (Held) -gt 0) { Say "  opened by File.OpenFile"; return $true }
  foreach ($type in TextTypes) { foreach ($kind in 1, 2, 3) {
    NewModel
    if ((Api "import as $type, kind $kind" { $m.File.ImportFile($file, $type, $kind) }) -eq 0 -and (Held) -gt 0) { Say "  imported by File.ImportFile, $type, kind $kind"; return $true }
  } }
  NewModel
  }
  Say "  SAFE's API does not take $leaf, so please import it by hand"
  Write-Host ""
  Write-Host "  In the SAFE window this check opened: File > Import > SAFE .F2K file, and take this file:" -ForegroundColor Yellow
  Write-Host "    $file" -ForegroundColor Yellow
  Write-Host "  Import it as a new model. If SAFE shows an import log, close it. Then come back to this window." -ForegroundColor Yellow
  $said = Read-Host "  Press Enter when it is in, or type skip"
  if ($said -eq "skip") { Say "  skipped"; return $false }
  $held = Held; Say "  imported by hand: $held beams, columns, walls and floors"
  return ($held -gt 0)
}
# Every .f2k of the check, first of all, so that a person who has to import them by hand does it once and can then leave.
function ImportTexts {
  Say "text files : SAFE's File > Import of the .f2k files CSI ProMax writes"
  foreach ($set in @{ Pack = "safe-run-files.zip"; To = "run-by-text" }, @{ Pack = "safe-forms-files.zip"; To = "forms" }) {
    $files = Join-Path (Join-Path $root $set.To) "tables"; New-Item -ItemType Directory $files | Out-Null
    if (-not (Files $set.Pack $files)) { continue }
    foreach ($one in Get-ChildItem $files -Filter "*.f2k" | Sort-Object Name) {
      Say "  $($one.Name)"
      if (ImportText $one.FullName) { Api "save" { $m.File.Save((Join-Path $files "$($one.BaseName) from f2k, saved by SAFE.FDB")) } | Out-Null }
    }
  }
}
# The models that came in as text, analysed: their results must be those of thick, thin and soil.
function RunTexts {
  $files = Join-Path (Join-Path $root "run-by-text") "tables"
  foreach ($one in Get-ChildItem $files -Filter "*from f2k, saved by SAFE.FDB" -ErrorAction SilentlyContinue | Sort-Object Name) {
    $name = $one.BaseName -replace " from f2k, saved by SAFE$", ""
    Say "run-by-text : $name"
    if ((Api "open" { $m.File.OpenFile($one.FullName) }) -ne 0) { continue }
    Api "units" { $m.SetPresentUnits([SAFEv1.eUnits]::kN_m_C) } | Out-Null
    Api "run all cases" { $m.Analyze.SetRunCaseFlag("", $true, $true) } | Out-Null
    if ((Api "analysis" { $m.Analyze.RunAnalysis() }) -ne 0) { continue }
    $to = Join-Path $files "$name results"; New-Item -ItemType Directory $to | Out-Null
    Numeric $to $false
    Tables $files "tables of $name"
    Api "save" { $m.File.Save((Join-Path $files "$name, analysed by SAFE.FDB")) } | Out-Null
  }
}
# Many names changed in one save, then everything unused deleted in one save, by CSI ProMax (pull request 1267). Both are "thin", our slab
# of SAFE 20.1: each of its results must be the slab's own.
function Renamed {
  Say "renamed : many definitions renamed by CSI ProMax, then the unused ones deleted, opened by SAFE"
  $files = Join-Path (Join-Path $root "renamed") "tables"; New-Item -ItemType Directory $files | Out-Null
  if (-not (Files "safe-rename-files.zip" $files)) { return }
  foreach ($one in Get-ChildItem $files -Filter "*.FDB" | Sort-Object Name) {
    $name = $one.BaseName
    Say "  $name"
    if ((Api "open" { $m.File.OpenFile($one.FullName) }) -ne 0) { continue }
    Api "units" { $m.SetPresentUnits([SAFEv1.eUnits]::kN_m_C) } | Out-Null
    Tables $files "tables of $name"
    Api "save" { $m.File.Save((Join-Path $files "$name, saved by SAFE.FDB")) } | Out-Null
    Api "run all cases" { $m.Analyze.SetRunCaseFlag("", $true, $true) } | Out-Null
    if ((Api "analysis" { $m.Analyze.RunAnalysis() }) -ne 0) { continue }
    $to = Join-Path $files "$name results"; New-Item -ItemType Directory $to | Out-Null
    Numeric $to $false
  }
}
# Changes one at a time, each made by SAFE from the same base and saved alone: what CSI ProMax writes into a file of SAFE 20.3 is set beside them.
function OneChange([string]$files, [string]$base, [string]$what, [scriptblock]$change) {
  if ((Api "open the base" { $m.File.OpenFile($base) }) -ne 0) { return }
  Api "units" { $m.SetPresentUnits([SAFEv1.eUnits]::kN_m_C) } | Out-Null
  Say "  $what"
  try { & $change } catch { Say "  $what FAILED: $($_.Exception.Message)"; return }
  Api "save $what" { $m.File.Save(($base -replace "base\.FDB$", "$what.FDB")) } | Out-Null
}
function SingleChanges {
  $parts = "$version".Split("."); $major = 0; $minor = 0
  if ($parts.Length -lt 2 -or -not [int]::TryParse($parts[0], [ref]$major) -or -not [int]::TryParse($parts[1], [ref]$minor)) { Say "single changes : left out, the version '$version' was not understood"; return }
  if ($major -lt 20 -or ($major -eq 20 -and $minor -lt 3)) { Say "single changes : left out, they are for SAFE 20.3 or newer and this is $version"; return }
  Say "single changes : one change a file, made by SAFE $version"
  $files = Join-Path (Join-Path $root "single-changes") "tables"; New-Item -ItemType Directory $files | Out-Null
  $from = Join-Path (Join-Path $root "thin") "thin.FDB"
  if (-not (Test-Path $from)) { Say "  thin.FDB is not here: left out"; return }
  if ((Api "open thin" { $m.File.OpenFile($from) }) -ne 0) { return }
  Api "unlock" { $m.SetModelIsLocked($false) } | Out-Null
  $base = Join-Path $files "$major$minor base.FDB"
  if ((Api "save the base" { $m.File.Save($base) }) -ne 0) { return }
  Api "units" { $m.SetPresentUnits([SAFEv1.eUnits]::kN_m_C) } | Out-Null

  # what the changes work on: a floor and its property, a beam and a section another frame has
  $n = 0; [string[]]$areas = $null; [string[]]$frames = $null
  Api "floors" { $m.AreaObj.GetNameList([ref]$n, [ref]$areas) } | Out-Null
  Api "frames" { $m.FrameObj.GetNameList([ref]$n, [ref]$frames) } | Out-Null
  $floor = $null; $prop = ""; $kind = [SAFEv1.eSlabType]::Slab; $shell = [SAFEv1.eShellType]::ShellThin; $mat = ""; $thick = 0.0; $color = 0; $notes = ""; $guid = ""
  foreach ($a in $areas) {
    $q = ""; $m.AreaObj.GetProperty($a, [ref]$q) | Out-Null
    if ($q -and $m.PropArea.GetSlab($q, [ref]$kind, [ref]$shell, [ref]$mat, [ref]$thick, [ref]$color, [ref]$notes, [ref]$guid) -eq 0) { $floor = $a; $prop = $q; break }
  }
  $beam = $null; $section = ""; $other = ""
  foreach ($f in $frames) {
    $q = ""; $auto = ""; $m.FrameObj.GetSection($f, [ref]$q, [ref]$auto) | Out-Null
    if (-not $beam) { $beam = $f; $section = $q } elseif ($q -and $q -ne $section) { $other = $q }
  }
  if (-not $floor -or -not $beam) { Say "  no floor or no beam found in it: left out"; return }
  Say "  floor $floor of $prop ($thick m, $mat), frame $beam of $section, other section '$other'"

  OneChange $files $base "load pattern" { Api "pattern" { $m.LoadPatterns.Add("CPM P", [SAFEv1.eLoadPatternType]::Live, 0, $true) } | Out-Null }
  OneChange $files $base "combination" {
    Api "combination" { $m.RespCombo.Add("CPM C", 0) } | Out-Null; $of = [SAFEv1.eCNameType]::LoadCase
    Api "its cases" { $m.RespCombo.SetCaseList("CPM C", [ref]$of, "Dead", 1.2) } | Out-Null; Api "its cases" { $m.RespCombo.SetCaseList("CPM C", [ref]$of, "Live", 1.6) } | Out-Null
  }
  OneChange $files $base "slab thickness" { Api "thickness" { $m.PropArea.SetSlab($prop, $kind, $shell, $mat, ($thick + 0.02), $color, $notes, $guid) } | Out-Null }
  OneChange $files $base "material E" {
    $e = 0.0; $u = 0.0; $a1 = 0.0; $g = 0.0
    Api "read E" { $m.PropMaterial.GetMPIsotropic($mat, [ref]$e, [ref]$u, [ref]$a1, [ref]$g, 0) } | Out-Null; Say "  E of $mat was $(N $e)"
    Api "set E" { $m.PropMaterial.SetMPIsotropic($mat, (1.1 * $e), $u, $a1, 0) } | Out-Null
  }
  OneChange $files $base "new beam" { Frame @(1, 1, 3) @(3, 1, 3) $section | Out-Null }
  OneChange $files $base "new floor" { Slab 9 0 2 2 $prop | Out-Null }
  if ($other) { OneChange $files $base "beam section" { Api "section" { $m.FrameObj.SetSection($beam, $other, $item, 0, 0) } | Out-Null } }
  OneChange $files $base "floor load" { Api "load" { $m.AreaObj.SetLoadUniform($floor, "Live", 2, 10, $true, "Global", $item) } | Out-Null }
  OneChange $files $base "joint support" {
    $c = 0; [string[]]$pts = $null; Api "joints of the floor" { $m.AreaObj.GetPoints($floor, [ref]$c, [ref]$pts) } | Out-Null
    $p = $pts[0]; [bool[]]$held = @($false, $false, $true, $false, $false, $false); Say "  joint $p"
    Api "support" { $m.PointObj.SetRestraint($p, [ref]$held, $item) } | Out-Null
  }
  OneChange $files $base "floor deleted" { Api "delete" { $m.AreaObj.Delete($floor, $item) } | Out-Null }
  OneChange $files $base "analysed" { Api "run all cases" { $m.Analyze.SetRunCaseFlag("", $true, $true) } | Out-Null; Api "analysis" { $m.Analyze.RunAnalysis() } | Out-Null }
  Api "unlock" { $m.SetModelIsLocked($false) } | Out-Null
  Api "save unlocked" { $m.File.Save(($base -replace "base\.FDB$", "analysed then unlocked.FDB")) } | Out-Null
}
# A response spectrum case, if this SAFE lets one be made, as SAFE's own .f2k has it: no file we have shows that table.
function Spectrum {
  Say "spectrum : a response spectrum case in SAFE's own text file"
  $files = Join-Path (Join-Path $root "spectrum") "tables"; New-Item -ItemType Directory $files | Out-Null
  $from = Join-Path (Join-Path $root "thin") "thin.FDB"; $copy = Join-Path $files "spectrum.FDB"
  if (-not (Test-Path $from)) { Say "  thin.FDB is not here: left out"; return }
  Copy-Item $from $copy
  if ((Api "open the copy" { $m.File.OpenFile($copy) }) -ne 0) { return }
  Api "unlock" { $m.SetModelIsLocked($false) } | Out-Null
  Api "units" { $m.SetPresentUnits([SAFEv1.eUnits]::kN_m_C) } | Out-Null
  $n = 0; [string[]]$functions = $null
  try { $m.Func.GetNameList([ref]$n, [ref]$functions, 1) | Out-Null } catch { Say "  no list of functions: $($_.Exception.Message)" }
  $function = $functions | Select-Object -First 1
  if (-not $function) { $function = "CPM-F"; Api "spectrum function" { $m.Func.FuncRS.SetNTC2008($function, 3, 0, 0, 1, 3, 2, 50, 0.2, 2.4, 0.3, 1, 2, 1, 1, 5, 1) } | Out-Null }
  Say "  function $function"
  Api "spectrum case" { $m.LoadCases.ResponseSpectrum.SetCase("CPM-SPEC") } | Out-Null
  [string[]]$dirs = @("U1"); [string[]]$fs = @($function); [double[]]$sf = @(9.81); [string[]]$axes = @("Global"); [double[]]$ang = @(0)
  Api "its loads" { $m.LoadCases.ResponseSpectrum.SetLoads("CPM-SPEC", 1, [ref]$dirs, [ref]$fs, [ref]$sf, [ref]$axes, [ref]$ang) } | Out-Null
  foreach ($type in TextTypes) { if ((Api "export as $type" { $m.File.ExportFile((Join-Path $files "spectrum.f2k"), $type) }) -eq 0) { break } }
  Tables $files "tables of spectrum"
  Api "save" { $m.File.Save($copy) } | Out-Null
}
# Our .FDB files of a folder, and what SAFE made of our .f2k: each opened, every table kept, saved by SAFE under another name.
function OpenOurs([string]$folder) {
  foreach ($one in Get-ChildItem $folder -Filter "*.FDB" | Sort-Object Name) {
    Say "  $($one.Name)"
    if ((Api "open" { $m.File.OpenFile($one.FullName) }) -ne 0) { continue }
    Tables $folder "tables of $($one.BaseName)"
    if ($one.BaseName -notlike "*saved by SAFE") { Api "save" { $m.File.Save((Join-Path $folder "$($one.BaseName), saved by SAFE.FDB")) } | Out-Null }
  }
}
# One of the check's own zips, unpacked: the one beside this script (CSI ProMax puts them there), else from the repository.
function Files([string]$name, [string]$into) {
  $beside = if ($PSScriptRoot) { Join-Path $PSScriptRoot $name } else { "" }
  $pack = Join-Path $root $name
  try {
    if ($beside -and (Test-Path $beside)) { Copy-Item $beside $pack }
    else { [Net.ServicePointManager]::SecurityProtocol = "Tls12"; Invoke-WebRequest "https://raw.githubusercontent.com/ahisham92/etabs-promax/main/scripts/$name" -OutFile $pack -UseBasicParsing }
    Expand-Archive $pack $into -Force; return $true
  } catch { Say "  $name is not here: $($_.Exception.Message)"; return $false }
}
function Forms {
  $files = Join-Path (Join-Path $root "forms") "tables"
  Say "forms : SAFE's options as CSI ProMax writes them, opened by SAFE"
  OpenOurs $files

  Say "forms : what a new model of SAFE has in its slab design preferences"
  Api "new model" { $m.InitializeNewModel([SAFEv1.eUnits]::lb_in_F) } | Out-Null
  Api "blank model" { $m.File.NewBlank() } | Out-Null
  Preferences (Join-Path $files "a new model's slab design preferences.txt")

  Say "forms : the same options made by SAFE itself, on its post-tensioned example"
  $from = Join-Path (Join-Path $root "PT-SL") "PT-SL.FDB"
  if (-not (Test-Path $from)) { Say "  that example is not here: left out"; return }
  $copy = Join-Path $files "made by SAFE.FDB"; Copy-Item $from $copy
  if ((Api "open the copy" { $m.File.OpenFile($copy) }) -ne 0) { return }
  Api "unlock" { $m.SetModelIsLocked($false) } | Out-Null
  Api "units" { $m.SetPresentUnits([SAFEv1.eUnits]::lb_in_F) } | Out-Null
  Api "concrete" { $m.PropMaterial.SetMaterial("CPM-C", [SAFEv1.eMatType]::Concrete, -1, "", "") } | Out-Null
  Api "steel" { $m.PropMaterial.SetMaterial("CPM-S", [SAFEv1.eMatType]::Steel, -1, "", "") } | Out-Null
  Api "concrete tee" { $m.PropFrame.SetConcreteTee("CPM-TEE", "CPM-C", 24, 30, 6, 12, 10, $false, -1, "", "") } | Out-Null
  Api "concrete L" { $m.PropFrame.SetConcreteL("CPM-L", "CPM-C", 24, 20, 6, 12, 10, $false, $false, -1, "", "") } | Out-Null
  Api "steel channel" { $m.PropFrame.SetChannel("CPM-CH", "CPM-S", 12, 4, 0.5, 0.375, -1, "", "") } | Out-Null
  Api "Ritz case" { $m.LoadCases.ModalRitz.SetCase("CPM-RZ") } | Out-Null
  Api "modes of the Ritz case" { $m.LoadCases.ModalRitz.SetNumberModes("CPM-RZ", 6, 1) } | Out-Null
  $any = { $true }
  EditRow "*Slab Design Overwrites - Strip Based*" $any ([ordered]@{ "*CoverType*" = "User Specified"; "*CoverSpecification*" = "User Specified"; "*TopCover*" = "1.25"; "CoverTop*" = "1.25"; "*BotCover*" = "1.5"; "*BottomCover*" = "1.5"; "CoverBot*" = "1.5" })
  EditRow "*Slab Design Overwrites - Finite Element Based*" $any ([ordered]@{ "*CoverType*" = "User Specified"; "*CoverSpecification*" = "User Specified"; "*1*Top*" = "1"; "*Top*1*" = "1"; "*1*Bot*" = "1.1"; "*Bot*1*" = "1.1"; "*2*Top*" = "1.2"; "*Top*2*" = "1.2"; "*2*Bot*" = "1.3"; "*Bot*2*" = "1.3"; "LLRF" = "0.9"; "Ig*PT" = "Yes" })
  EditRow "*Tendon Section Properties*" $any ([ordered]@{ "Notes" = "CPM note"; "Color" = "Red" })
  EditRow "*Load Case Definitions - Hyperstatic*" $any ([ordered]@{ "*SupportType*" = "Restraints" })
  Tables $files "tables of made by SAFE"
  Api "save what SAFE made" { $m.File.Save($copy) } | Out-Null
}

# ---- the check ----
$jobs = @(
  @{ Name = "thick"; Note = "our thick slab, made in SAFE 20.1"; Ours = $true },
  @{ Name = "thin"; Note = "the same slab, thin"; Ours = $true },
  @{ Name = "soil"; Note = "the same slab on an area spring"; Ours = $true },
  @{ Name = "ends"; Note = "beams with every kind of end release, offset and load" },
  @{ Name = "line-springs"; Note = "a mat on line springs" },
  @{ Name = "slab-kinds"; Note = "flat, drop, stiff, ribbed and waffle slabs" },
  @{ Name = "RC-PN"; Note = "SAFE's own flat slab example, designed"; Example = "ACI 318-19 RC-PN Ex001.FDB", "ACI 318-14 RC-PN Ex001.FDB", "ACI 318-08 RC-PN Ex001.FDB", "*RC-PN*001*.FDB"; Design = $true },
  @{ Name = "PT-SL"; Note = "SAFE's own post-tensioned slab example, designed"; Example = "ACI 318-19 PT-SL Ex001.FDB", "ACI 318-14 PT-SL Ex001.FDB", "ACI 318-08 PT-SL Ex001.FDB", "*PT-SL*001*.FDB"; Design = $true },
  @{ Name = "large"; Note = "about 28,000 elements, timed only"; TimeOnly = $true }
)
try {
  ImportTexts
  $models = Join-Path $root "our models"; New-Item -ItemType Directory $models | Out-Null
  Files "safe-solved-models.zip" $models | Out-Null
  foreach ($job in $jobs) {
    $name = $job.Name
    $folder = Join-Path $root $name; New-Item -ItemType Directory $folder | Out-Null
    Say "$name : $($job.Note)"
    $fdb = Join-Path $folder "$name.FDB"
    if ($job.Ours -or $job.Example) {
      if ($job.Ours) { try { Copy-Item (Join-Path $models "$name.FDB") $fdb } catch { Say "  not here: $($_.Exception.Message)"; continue } }
      else {
        $from = $null
        foreach ($e in $job.Example) { if (-not $from) { $from = Get-ChildItem $safeDir.FullName -Recurse -Filter $e -ErrorAction SilentlyContinue | Select-Object -First 1 } }
        if (-not $from) { Say "  SAFE's own example is not installed with it: left out"; continue }
        Say "  from $($from.Name)"; Copy-Item $from.FullName $fdb; (Get-Item $fdb).IsReadOnly = $false
      }
      if ((Api "open" { $m.File.OpenFile($fdb) }) -ne 0) { continue }
      Api "units" { $m.SetPresentUnits([SAFEv1.eUnits]::kN_m_C) } | Out-Null
    } else { Build $name }
    if ((Api "save" { $m.File.Save($fdb) }) -ne 0) { continue }
    Api "run all cases" { $m.Analyze.SetRunCaseFlag("", $true, $true) } | Out-Null
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $ran = Api "analysis" { $m.Analyze.RunAnalysis() }
    Say ("  analysed in {0:N1} s" -f $watch.Elapsed.TotalSeconds)
    if ($ran -ne 0) { continue }
    Numeric $folder ([bool]$job.TimeOnly)
    # the solver's files as they are now: a save of the model can take them away
    $copies = Join-Path $folder "analysed"; New-Item -ItemType Directory $copies | Out-Null
    Get-ChildItem $folder -File | Where-Object { $_.Name -like "$name.*" -and $_.Extension -notlike ".K*" -and (-not $job.TimeOnly -or $_.Extension -in @(".FDB", ".LOG", ".OUT")) } | ForEach-Object { try { Copy-Item $_.FullName $copies } catch { Say "  could not copy $($_.Name)" } }
    if (-not $job.TimeOnly) { Tables $folder "tables" }
    if ($job.Design) {
      Api "slab design" { $m.DesignConcreteSlab.StartSlabDesign() } | Out-Null
      Api "beam and column design" { $m.DesignConcrete.StartDesign() } | Out-Null
      $w = New-Object IO.StreamWriter((Join-Path $folder "design results.txt"), $false, [Text.Encoding]::ASCII)
      try {
        foreach ($call in @("GetFlexureAndShear", "GetSummaryResultsFlexureAndShear", "GetSummaryResultsSpanDefinition")) { Dump $w $m.DesignConcreteSlab ([SAFEv1.cDesignConcreteSlab]) $call }
        foreach ($call in @("GetSummaryResultsBeam", "GetSummaryResultsBeam_2", "GetSummaryResultsColumn")) { Dump $w $m.DesignConcrete ([SAFEv1.cDesignConcrete]) $call }
      } finally { $w.Close() }
      Tables $folder "tables after design"
      Api "save the designed model" { $m.File.Save((Join-Path (Join-Path $folder "tables after design") "$name designed.FDB")) } | Out-Null
    }
  }
  DesignSettings
  RunTexts
  Renamed
  Forms
  SingleChanges
  Spectrum
} catch {
  Say "STOPPED: $($_.Exception.Message)"
} finally {
  Say "closing the check's own SAFE"
  try { $app.ApplicationExit($false) | Out-Null } catch { Say "SAFE did not close through its API: $($_.Exception.Message)" }
  Start-Sleep -Seconds 5
  PutBackPlugIns
}

# Only what is asked for goes in the zip: the large model's solver files and the stiffness files stay out.
$zip = "$root.zip"
if (Test-Path $zip) { Rename-Item $zip ((Get-Item $zip).BaseName + (Get-Item $zip).LastWriteTime.ToString(" yyyy-MM-dd HHmmss", $inv) + ".zip") }
$send = Join-Path $root "to send"; New-Item -ItemType Directory $send | Out-Null
foreach ($d in Get-ChildItem $root -Directory | Where-Object { $_.Name -notin @("to send", "our models") }) {
  $to = Join-Path $send $d.Name; New-Item -ItemType Directory $to | Out-Null
  $copies = Join-Path $d.FullName "analysed"; if (Test-Path $copies) { Copy-Item (Join-Path $copies "*") $to }
  Get-ChildItem $d.FullName -File | Where-Object { $_.Extension -eq ".txt" } | Copy-Item -Destination $to
  Get-ChildItem $d.FullName -Directory -Filter "tables*" | ForEach-Object { Copy-Item $_.FullName $to -Recurse -Exclude "*.K*", "*.Y*" }
}
Say "done: send $zip"
Copy-Item $logFile $send
try { Compress-Archive -Path (Join-Path $send "*") -DestinationPath $zip } catch { Say "The zip was not made ($($_.Exception.Message)); send the folder $send" }
if (Test-Path $zip) { Say "The zip is ready: $zip"; Say "You can close this window."; if ($env:CPM_SAFE_FOLDER) { try { Start-Process explorer.exe "/select,`"$zip`"" } catch {} } }
