=== defs-Q (2026-12-06 ~06:08 UTC, ETABS 23.2, kN_m_C; each a fresh copy of etabs-block\deletes\00-base.EDB (same md5 as samples/edits/00-base.EDB); File.Save + ExportFile .e2k) ===
Q00-resave: OpenFile 0, File.Save 0, ExportFile 0 (no change; noise baseline). Note size 87,677 bytes; Q01/Q02 (after a table Apply) are ~182 KB.
Q01-cut-group:
 GroupDef.SetGroup(CPM-G, -1, all true) 0; FrameObj.SetGroupAssign(1 = C1@Story1, CPM-G) 0; FrameObj.SetGroupAssign(2 = C2@Story1, CPM-G) 0
 Section Cut Definitions editing keys: Name,DefinedBy,Group,ResultType,ResultLoc,LocX,LocY,LocZ,RotAboutZ,RotAboutY,RotAboutX,AxisAngle,ElementSide,NumQuads,QuadNum,PointNum,QuadX,QuadY,QuadZ,GUID (0 rows before)
 row sent: CPM-SC,Group,CPM-G,Analysis,Default,,,,0,0,0,,,,,,,,,
 Set 0, Apply 0: fatal 0 errors 0 warnings 0 info 0; "Section Cut Definitions Table: 1 of 1 records successfully read"
 read back: Name,DefinedBy,Group,ResultType,ResultLoc,RotAboutZ,RotAboutY,RotAboutX,GUID = CPM-SC,Group,CPM-G,Analysis,Default,0,0,0,8f05290c-78a0-4c2e-b4ef-496da1346e32
Q02-floor-vib:
 Table "Floor Vibration Excitation Sets" (import type 2). It has NO Story field; joints are point unique names. Fields:
  Name | Type (Excitation Type) | Ejoint (Excitation Joint) | Rjoint (Response Joint) | Function (steady-state function) | ModalCase | Damping (stiffness coefficient for hysteretic damping, unit "sec") | LastFreq (cyc/sec) | GUID
 Top story = Story2. Ejoint 23 = label 5@Story2 (centre), Rjoint 19 = label 1@Story2 (corner). Functions in model: RampTH,UnifTH,UnifRS,UnifPSD,UnifSS.
 row sent: CPM-EX,Walking,23,19,UnifSS,Modal,0.05,20,
 Set 0, Apply 0: fatal 0 errors 0 warnings 0 info 0; "Floor Vibration Excitation Sets Table: 1 of 1 records successfully read"
 read back: CPM-EX,Walking,23,19,UnifSS,Modal,0.05,20,d5e9ebd9-b1bd-4ddd-b288-149940e2f27c
 Load cases after: Dead,Live,Modal (no new case is made by the set).
 Other tables seen: "Floor Vibration - Walking Excitations" (import 0), "Walking Vibration Definitions" (import 2), "Walking Vibration Results".
