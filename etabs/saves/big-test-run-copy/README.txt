Capture 2, ETABS 23.2 window started through the API (no message boxes reach the API). 12/5/2026 8:21:39 AM
## Part P: edits\run-copy-engine-46-edits.EDB (copy P-work.EDB)
OpenFile 0, model now P-work.EDB
SetLoadPatternsSelectedForDisplay(152) 0
Dumped 113 non-empty editable tables to etabs-dump\run-copy-engine-46\ (index.txt), 0 failures
File.Save P-engine-46-resaved.EDB 0
## Part R: each step from a fresh copy of models\run-copy.EDB, units kN-m-C
R01-joint: OpenFile 0; PointObj.AddCartesian 0 name 4788; File.Save R01-joint.EDB 0
R02-column: OpenFile 0; FrameObj.AddByCoord 0 name 1722; File.Save R02-column.EDB 0
R03-section: OpenFile 0; GetRectangle(B1000x1700-T) 0 mat C 50MPa; SetRectangle(BT-SEC, C 50MPa, 0.65, 0.35) 0; modifiers copied 0/0 [0.5,1,1,0.1,0.5,0.5,1,1]; File.Save R03-section.EDB 0
R04-local-axis: OpenFile 0; FrameObj.SetLocalAxes(681, 30) 0 (was 167.197); File.Save R04-local-axis.EDB 0
R05-combo: OpenFile 0; RespCombo.Add(BT-COMB, linear add) 0; SetCaseList(LoadCase 'Canopy _DEAD_', 1.4) 0; File.Save R05-combo.EDB 0
R06-diaphragm: OpenFile 0; Diaphragm.SetDiaphragm(BT-D, semi-rigid) 0; File.Save R06-diaphragm.EDB 0
R07-diaphragm-assign: OpenFile 0; Diaphragm.SetDiaphragm(BT-D, semi-rigid) 0; AreaObj.SetDiaphragm(1102, BT-D) 0 (was D-RF-02); File.Save R07-diaphragm-assign.EDB 0
R08-pier-label: OpenFile 0; PierLabel.SetPier(BT-P) 0; AreaObj.SetPier(240, BT-P) 0 (was C4); File.Save R08-pier-label.EDB 0
R09-creep-ratio: OpenFile 0; table 'Area Assignments - Wall Rebar Ratio for Creep Analysis' Get 0 (481 rows, header [UniqueName,Vertical Rebar Option,User Ratio]); row for wall 240 before [240,Default,]; User Ratio set to 0.004; Set 0, Apply 0 (fatal 0, errors 0, warnings 0); File.Save R09-creep-ratio.EDB 0
R09-creep-ratio (redo; the first save above kept 'Default' because the ratio only applies with option 'User Ratio', per the table's field description): OpenFile 0; row 240 sent [240,User Ratio,0.004]; Set 0, Apply 0 (fatal 0, errors 0, warnings 0); read back [240,User Ratio,0.004]; File.Save R09-creep-ratio.EDB 0
Each save's .$et (ETABS's own text export written with the save) sits beside its .EDB.
## Capture 3: edits\run-copy-engine-55-edits.EDB (copy P55-work.EDB), ETABS 23.2 window started through the API (the earlier ETABS windows had closed by 09:12 Cairo). 12/5/2026 9:15:17 AM
OpenFile 0, model now P55-work.EDB (no message reaches the API)
SetLoadPatternsSelectedForDisplay(152) 0
Dumped 113 non-empty editable tables to etabs-dump\run-copy-engine-55\ (index.txt)
File.Save P-engine-55-resaved.EDB 0
