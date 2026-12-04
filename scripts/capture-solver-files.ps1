# CSI ProMax: builds a few very small ETABS models, analyses each, and keeps (1) every file the solver writes beside
# the model (.Y00-.Y0A, .Y$$, .K_*, .msh, .LOG, .OUT) and (2) ETABS's own results for the same run: every table ETABS
# lists, as CSV, and the numeric Results calls written with every digit. CSI ProMax learns the layout of the solver's
# result files from these pairs only (never from CSI's program files) and proves its reader against ETABS's own
# values (Ahmed 2026-12-04, step 3: results straight from the .Y and .K files).
#
# Starts its OWN hidden ETABS through the API and closes it through the API; never touches an ETABS that is open,
# never ends a process. ETABS started through its API can empty its Tools menu list when it closes, so each settings
# file's [PlugIn] section is kept first and put back after (as KeptPlugIns does in CSI ProMax).
# Result: Downloads\CSI ProMax solver capture.zip (and the folder of the same name).
#
# Windows PowerShell 5.1 (ETABSv1.dll is a .NET Framework library), no administrator rights:
#   irm https://raw.githubusercontent.com/ahisham92/etabs-promax/claude/project-thread-74u0rv/scripts/capture-solver-files.ps1 | iex
#
# This file is plain ASCII on purpose.
$ErrorActionPreference = "Stop"
$inv = [Globalization.CultureInfo]::InvariantCulture
$downloads = Join-Path $env:USERPROFILE "Downloads"
$root = Join-Path $downloads "CSI ProMax solver capture"
if (Test-Path $root) { Remove-Item $root -Recurse -Force }
New-Item -ItemType Directory $root | Out-Null
$logFile = Join-Path $root "capture.log"
function Say($t) { $line = (Get-Date -Format "HH:mm:ss") + "  " + $t; Write-Host $line; Add-Content -Path $logFile -Value $line }
function N($x) { return ([double]$x).ToString("R", $inv) }
# One API call: say what it answered, keep going on a refusal so one bad call never loses the whole capture.
function Api($label, [scriptblock]$b) {
  try { $r = & $b; if ($r -is [array]) { $r = $r[0] }; if ("$r" -ne "0") { Say "  $label answered $r" }; return $r }
  catch { Say "  $label FAILED: $($_.Exception.Message)"; return -1 }
}

$etabsDir = Get-ChildItem "C:\Program Files\Computers and Structures" -Directory -Filter "ETABS 2*" -ErrorAction SilentlyContinue | Sort-Object Name -Descending | Select-Object -First 1
if (-not $etabsDir) { Say "ETABS is not installed under C:\Program Files\Computers and Structures"; return }
if ($PSVersionTable.PSEdition -eq "Core") { Say "Please run this in Windows PowerShell 5.1 (powershell.exe), not PowerShell 7."; return }
Add-Type -Path (Join-Path $etabsDir.FullName "ETABSv1.dll")
Say "ETABS folder: $($etabsDir.FullName)"

# Keep each ETABS settings file's [PlugIn] section, to put back after ETABS closes.
$settingsRoot = Join-Path $env:LOCALAPPDATA "Computers and Structures"
$kept = @{}
foreach ($ini in Get-ChildItem $settingsRoot -Directory -Filter "ETABS *" -ErrorAction SilentlyContinue | ForEach-Object { Get-ChildItem $_.FullName -Filter *.ini -File }) {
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

# ---- the models: each is small enough that every number can be found by hand ----
$models = @(
  @{ Name = "m1-one-column";  Note = "1 column 0.5x0.4 m, 3 m, fixed base; PX: top point load FX 10 FY 20 FZ -30 MX 1 MY 2 MZ 3 kN, kN-m" },
  @{ Name = "m2-portal";      Note = "2 columns + 1 beam, 6 m bay, 3 m high, fixed bases; PX: FX 10 at left top; Live: FZ -50 at right top" },
  @{ Name = "m3-slab";        Note = "4x4 m slab 0.2 m on 4 pinned corner points at z 3; Live: FZ -10 at each corner point" },
  @{ Name = "m4-two-stories"; Note = "column line of 2 stories (0-3, 3-6 m) + beam each floor; PX at both floor tops; modal case" }
)

$helper = New-Object ETABSv1.Helper
$app = $helper.CreateObjectProgID("CSI.ETABS.API.ETABSObject")
Say "starting a hidden ETABS (answer a licence box if one appears)"
$app.ApplicationStart() | Out-Null
try { $app.Hide() | Out-Null } catch {}
$m = $app.SapModel
Say ("ETABS version: " + $(try { $v = ""; $d = 0.0; $m.GetVersion([ref]$v, [ref]$d) | Out-Null; $v } catch { "?" }))

function Point([double]$x, [double]$y, [double]$z) {
  $name = ""; Api "point $x,$y,$z" { $m.PointObj.AddCartesian($x, $y, $z, [ref]$name, "", "Global", $false, 0) } | Out-Null; return $name
}
function Frame([double[]]$a, [double[]]$b, [string]$prop) {
  $name = ""; Api "frame" { $m.FrameObj.AddByCoord($a[0], $a[1], $a[2], $b[0], $b[1], $b[2], [ref]$name, $prop, "", "Global") } | Out-Null; return $name
}
function Fix([string]$p, [bool]$rot) {
  [bool[]]$r = @($true, $true, $true, $rot, $rot, $rot); Api "restraint $p" { $m.PointObj.SetRestraint($p, [ref]$r, [ETABSv1.eItemType]::Objects) } | Out-Null
}
function Load([string]$p, [string]$pat, [double[]]$v) {
  [double[]]$f = $v; Api "load $pat on $p" { $m.PointObj.SetLoadForce($p, $pat, [ref]$f, $true, "Global", [ETABSv1.eItemType]::Objects) } | Out-Null
}

function CaseNames { $n = 0; [string[]]$c = $null; $m.LoadCases.GetNameList([ref]$n, [ref]$c, [Enum]::ToObject([ETABSv1.eLoadCaseType], 0)) | Out-Null; return ,$c }
function ComboNames { $n = 0; [string[]]$c = $null; $m.RespCombo.GetNameList([ref]$n, [ref]$c) | Out-Null; return ,$c }

function Build($name) {
  Api "new model" { $m.InitializeNewModel([ETABSv1.eUnits]::kN_m_C) } | Out-Null
  Api "grid-only model" { $m.File.NewGridOnly(2, 3, 3, 2, 2, 6, 6) } | Out-Null
  Api "units" { $m.SetPresentUnits([ETABSv1.eUnits]::kN_m_C) } | Out-Null
  Api "material" { $m.PropMaterial.SetMaterial("C30", [ETABSv1.eMatType]::Concrete, -1, "", "") } | Out-Null
  Api "material E" { $m.PropMaterial.SetMPIsotropic("C30", 30000000, 0.2, 0.00001, 0) } | Out-Null
  Api "material weight" { $m.PropMaterial.SetWeightAndMass("C30", 1, 25, 0) } | Out-Null
  Api "column section" { $m.PropFrame.SetRectangle("COL", "C30", 0.5, 0.4, -1, "", "") } | Out-Null
  Api "beam section" { $m.PropFrame.SetRectangle("BM", "C30", 0.6, 0.3, -1, "", "") } | Out-Null
  Api "slab section" { $m.PropArea.SetSlab("SLAB", [ETABSv1.eSlabType]::Slab, [ETABSv1.eShellType]::ShellThin, "C30", 0.2, -1, "", "") } | Out-Null
  if ((CaseNames) -notcontains "Live") { Api "pattern Live" { $m.LoadPatterns.Add("Live", [ETABSv1.eLoadPatternType]::Live, 0, $true) } | Out-Null }
  Api "pattern PX" { $m.LoadPatterns.Add("PX", [ETABSv1.eLoadPatternType]::Other, 0, $true) } | Out-Null
  switch ($name) {
    "m1-one-column" {
      $c = Frame @(0, 0, 0) @(0, 0, 3) "COL"
      $ends = ""; $j = ""; Api "ends" { $m.FrameObj.GetPoints($c, [ref]$ends, [ref]$j) } | Out-Null
      Fix $ends $true
      Load $j "PX" @(10, 20, -30, 1, 2, 3)
    }
    "m2-portal" {
      $c1 = Frame @(0, 0, 0) @(0, 0, 3) "COL"; $c2 = Frame @(6, 0, 0) @(6, 0, 3) "COL"; Frame @(0, 0, 3) @(6, 0, 3) "BM" | Out-Null
      $a = ""; $b = ""; Api "ends" { $m.FrameObj.GetPoints($c1, [ref]$a, [ref]$b) } | Out-Null; Fix $a $true; Load $b "PX" @(10, 0, 0, 0, 0, 0)
      $a2 = ""; $b2 = ""; Api "ends" { $m.FrameObj.GetPoints($c2, [ref]$a2, [ref]$b2) } | Out-Null; Fix $a2 $true; Load $b2 "Live" @(0, 0, -50, 0, 0, 0)
    }
    "m3-slab" {
      [double[]]$x = @(0, 4, 4, 0); [double[]]$y = @(0, 0, 4, 4); [double[]]$z = @(3, 3, 3, 3); $area = ""
      Api "slab" { $m.AreaObj.AddByCoord(4, [ref]$x, [ref]$y, [ref]$z, [ref]$area, "SLAB", "", "Global") } | Out-Null
      $n = 0; [string[]]$pts = $null; Api "slab points" { $m.AreaObj.GetPoints($area, [ref]$n, [ref]$pts) } | Out-Null
      foreach ($p in $pts) { Fix $p $false; Load $p "Live" @(0, 0, -10, 0, 0, 0) }
    }
    "m4-two-stories" {
      $c1 = Frame @(0, 0, 0) @(0, 0, 3) "COL"; $c2 = Frame @(0, 0, 3) @(0, 0, 6) "COL"
      $c3 = Frame @(6, 0, 0) @(6, 0, 3) "COL"; $c4 = Frame @(6, 0, 3) @(6, 0, 6) "COL"
      Frame @(0, 0, 3) @(6, 0, 3) "BM" | Out-Null; Frame @(0, 0, 6) @(6, 0, 6) "BM" | Out-Null
      foreach ($c in @($c1, $c3)) { $a = ""; $b = ""; Api "ends" { $m.FrameObj.GetPoints($c, [ref]$a, [ref]$b) } | Out-Null; Fix $a $true; Load $b "PX" @(10, 0, 0, 0, 0, 0) }
      $a = ""; $b = ""; Api "ends" { $m.FrameObj.GetPoints($c2, [ref]$a, [ref]$b) } | Out-Null; Load $b "PX" @(20, 0, 0, 0, 0, 0)
    }
  }
  # Two combinations so it shows whether combinations reach the solver's files at all.
  Api "combo LIN" { $m.RespCombo.Add("LIN", 0) } | Out-Null
  $t = [ETABSv1.eCNameType]::LoadCase
  Api "LIN Dead" { $m.RespCombo.SetCaseList("LIN", [ref]$t, "Dead", 1.4) } | Out-Null
  Api "LIN PX" { $m.RespCombo.SetCaseList("LIN", [ref]$t, "PX", 1.6) } | Out-Null
  Api "combo ENV" { $m.RespCombo.Add("ENV", 1) } | Out-Null
  Api "ENV Dead" { $m.RespCombo.SetCaseList("ENV", [ref]$t, "Dead", 1) } | Out-Null
  Api "ENV PX" { $m.RespCombo.SetCaseList("ENV", [ref]$t, "PX", 1) } | Out-Null
}

# One numeric Results call for every object, its arguments built from the call's own parameter list (as
# NumericResults.Call does), written with every digit: one line per result, the columns in the call's own order.
function Dump($w, [string]$call) {
  $method = [ETABSv1.cAnalysisResults].GetMethod($call)
  if (-not $method) { $w.WriteLine("== $call not in this ETABS"); return }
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
  try { $ret = $method.Invoke($m.Results, $args2) } catch { $ret = $_.Exception.InnerException.Message }
  $rows = 0; $cols = @(); $names = @()
  for ($i = 0; $i -lt $ps.Length; $i++) {
    if ($ps[$i].Name -eq "NumberResults") { $rows = [int]$args2[$i] }
    elseif ($args2[$i] -is [array] -and $i -gt 0) { $cols += ,$args2[$i]; $names += $ps[$i].Name }
  }
  $w.WriteLine("== $call answer $ret rows $rows  (" + ($names -join " ") + ")")
  for ($r = 0; $r -lt $rows; $r++) {
    $cells = foreach ($c in $cols) { if ($r -lt $c.Length) { $x = $c[$r]; if ($x -is [double]) { N $x } else { "$x" } } else { "" } }
    $w.WriteLine($cells -join "`t")
  }
}


function Numeric($folder) {
  $out = Join-Path $folder "numeric results.txt"
  $w = New-Object IO.StreamWriter($out, $false, [Text.Encoding]::ASCII)
  try {
    $cases = CaseNames; $combos = ComboNames
    $m.Results.Setup.DeselectAllCasesAndCombosForOutput() | Out-Null
    foreach ($c in $cases) { $m.Results.Setup.SetCaseSelectedForOutput($c, $true) | Out-Null }
    foreach ($c in $combos) { $m.Results.Setup.SetComboSelectedForOutput($c, $true) | Out-Null }
    $w.WriteLine("cases: " + ($cases -join ", ")); $w.WriteLine("combos: " + ($combos -join ", "))
    foreach ($call in @("JointDispl", "JointDisplAbs", "JointReact", "JointAcc", "JointVel", "FrameForce", "FrameJointForce", "AreaForceShell", "AreaStressShell", "AreaJointForceShell", "BaseReact", "ModalPeriod", "ModalParticipatingMassRatios", "ModalShape", "StoryDrifts", "AssembledJointMass")) { Dump $w $call }
    # Object to element and point names, so the solver's own numbering can be matched to ETABS's labels.
    $w.WriteLine("== points (name x y z)")
    $np = 0; [string[]]$pn = $null; $m.PointObj.GetNameList([ref]$np, [ref]$pn) | Out-Null
    foreach ($q in $pn) { $x = 0.0; $y = 0.0; $z = 0.0; $m.PointObj.GetCoordCartesian($q, [ref]$x, [ref]$y, [ref]$z, "Global") | Out-Null; $w.WriteLine(($q, (N $x), (N $y), (N $z)) -join "`t") }
    $w.WriteLine("== point elements (name x y z)")
    $np = 0; [string[]]$pn = $null; try { $m.PointElm.GetNameList([ref]$np, [ref]$pn) | Out-Null } catch {}
    foreach ($q in $pn) { $x = 0.0; $y = 0.0; $z = 0.0; try { $m.PointElm.GetCoordCartesian($q, [ref]$x, [ref]$y, [ref]$z, "Global") | Out-Null } catch {}; $w.WriteLine(($q, (N $x), (N $y), (N $z)) -join "`t") }
    $w.WriteLine("== line elements (name pointI pointJ object)")
    $np = 0; [string[]]$pn = $null; try { $m.LineElm.GetNameList([ref]$np, [ref]$pn) | Out-Null } catch {}
    foreach ($q in $pn) { $a = ""; $b = ""; $ob = ""; $d1 = 0.0; $d2 = 0.0; try { $m.LineElm.GetPoints($q, [ref]$a, [ref]$b) | Out-Null; $m.LineElm.GetObj($q, [ref]$ob, [ref]$d1, [ref]$d2) | Out-Null } catch {}; $w.WriteLine(($q, $a, $b, $ob) -join "`t") }
    $w.WriteLine("== area elements (name points)")
    $np = 0; [string[]]$pn = $null; try { $m.AreaElm.GetNameList([ref]$np, [ref]$pn) | Out-Null } catch {}
    foreach ($q in $pn) { $k = 0; [string[]]$ps = $null; try { $m.AreaElm.GetPoints($q, [ref]$k, [ref]$ps) | Out-Null } catch {}; $w.WriteLine(($q, ($ps -join " ")) -join "`t") }
  } finally { $w.Close() }
}

function Tables($folder) {
  $dir = Join-Path $folder "tables"; New-Item -ItemType Directory $dir | Out-Null
  [string[]]$cases = CaseNames; [string[]]$combos = ComboNames
  Api "cases for display" { $m.DatabaseTables.SetLoadCasesSelectedForDisplay([ref]$cases) } | Out-Null
  Api "combos for display" { $m.DatabaseTables.SetLoadCombinationsSelectedForDisplay([ref]$combos) } | Out-Null
  $c = 0; [string[]]$keys = $null; [string[]]$names = $null; [int[]]$imp = $null
  Api "table list" { $m.DatabaseTables.GetAvailableTables([ref]$c, [ref]$keys, [ref]$names, [ref]$imp) } | Out-Null
  $done = 0
  foreach ($key in $keys) {
    $file = Join-Path $dir (($key -replace '[^A-Za-z0-9 ._-]', '_') + ".csv")
    [string[]]$fl = $null; $v = 0
    try { if ($m.DatabaseTables.GetTableForDisplayCSVFile($key, [ref]$fl, "", [ref]$v, $file, ",") -eq 0) { $done++ } } catch {}
  }
  Say "  $done of $c tables written"
}

try {
  foreach ($md in $models) {
    $name = $md.Name
    $folder = Join-Path $root $name; New-Item -ItemType Directory $folder | Out-Null
    Say "$name : $($md.Note)"
    Set-Content -Path (Join-Path $folder "about.txt") -Value $md.Note
    Build $name
    $edb = Join-Path $folder "$name.EDB"
    Api "save" { $m.File.Save($edb) } | Out-Null
    try { $m.File.ExportFile((Join-Path $folder "$name.e2k"), [ETABSv1.eFileTypeIO]::TextFile) | Out-Null } catch { Say "  e2k export: $($_.Exception.Message)" }
    Api "run all cases" { $m.Analyze.SetRunCaseFlag("", $true, $true) } | Out-Null
    $w = [Diagnostics.Stopwatch]::StartNew()
    Api "analysis" { $m.Analyze.RunAnalysis() } | Out-Null
    Say ("  analysed in {0:N1} s" -f $w.Elapsed.TotalSeconds)
    Numeric $folder
    Tables $folder
    # Snapshot of the solver files while the model is still open (ETABS may tidy some on close).
    $snap = Join-Path $folder "solver files while open"; New-Item -ItemType Directory $snap | Out-Null
    Get-ChildItem $folder -File | Where-Object { $_.Name -like "$name.*" -and $_.Extension -notin @(".EDB", ".e2k", ".ebk") } | ForEach-Object { try { Copy-Item $_.FullName $snap } catch { Say "  could not copy $($_.Name) while open" } }
    Api "close model" { $m.InitializeNewModel([ETABSv1.eUnits]::kN_m_C) } | Out-Null
  }
} catch {
  Say "STOPPED: $($_.Exception.Message)"
} finally {
  Say "closing the capture's ETABS"
  try { $app.ApplicationExit($false) | Out-Null } catch { Say "ETABS did not close through its API: $($_.Exception.Message)" }
  Start-Sleep -Seconds 5
  PutBackPlugIns
}

Get-ChildItem $root -Recurse -File | Select-Object @{n = "file"; e = { $_.FullName.Substring($root.Length + 1) } }, Length | Format-Table -AutoSize | Out-String -Width 200 | Add-Content $logFile
$zip = "$root.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
try { Compress-Archive -Path (Join-Path $root "*") -DestinationPath $zip; Say "done: $zip" } catch { Say "zip failed ($($_.Exception.Message)); the folder is $root" }
