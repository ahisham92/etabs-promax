Request 17 (2026-12-06 ~08:45-08:50 UTC, ETABS 23.2 API). Copies of big-test/models/run-copy.EDB (md5 f206f214...). GetPresentUnits after SetPresentUnits(6) = kN_m_C (6) for every file.
R34-wall-opening: OpenFile 0; SetPresentUnits(6) 0; AreaObj.GetNameFromLabel(W29, ST-00-GF-TOC) 0 -> 235 (W600), corners 1771 (-39.966537, 223.76869, -10.35), 1770 (-35.05472, 228.86081, -10.35), 1778 (-35.05472, 228.86081, -0.6), 1779 (-39.966537, 223.76869, -0.6); wall length 7.075000518437362.
  AreaObj.AddByCoord(4 pts, "W600", "", "Global") 0 -> name 1381, label W226 @ Tunnel ROOF (ETABS put it on that story). Corners (0.5..1.5 m along from pt 1771, z -9.85..-8.35):
   -39.61941214911131, 224.12855711143908, -9.85 | -38.925162447333925, 224.84829133431722, -9.85 | -38.925162447333925, 224.84829133431722, -8.35 | -39.61941214911131, 224.12855711143908, -8.35
  New points 4788=830@Tunnel ROOF, 4789=1027@Tunnel ROOF, 4790=1046@Tunnel ROOF, 4791=1047@Tunnel ROOF.
  AreaObj.SetOpening(1381, true) 0; GetOpening True; File.Save 0; ExportFile .$et 0.
R35-wall-opening-new-wall: fresh copy. Wall as R14 (corners read from R14's area 1381): AreaObj.AddByCoord(4 pts, "W300") 0 -> name 1381, label W226 @ LVL 02-TOC; corners -14.780479,161.23415,6.6 | -10.955718,163.07182,6.6 | -10.955718,163.07182,11.4 | -14.780479,161.23415,11.4 (bottom length 4.2433274368143).
  Opening: AreaObj.AddByCoord(4 pts, "W300") 0 -> name 1382, label W227 @ LVL 02-TOC; corners -14.329799544201101,161.45068643601206,7.1 | -13.428440632603307,161.88375930803622,7.1 | -13.428440632603307,161.88375930803622,8.6 | -14.329799544201101,161.45068643601206,8.6.
  AreaObj.SetOpening(1382, true) 0; GetOpening True; File.Save 0; ExportFile .$et 0.
R36-divide-wall-for-opening: SKIPPED. ETABS 23.2 API has no shell divide: search of all 1,283 API methods finds no "Divide"; EditArea has only MergeToCreateUserMesh.
