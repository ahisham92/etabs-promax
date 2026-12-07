# SAP2000 26.3 saves for new kinds A-M (fix thread "Fix SAP2000 new kinds A-M", 2026-12-06)

API only, SAP2000 26.3, never close any SAP2000/ETABS window. Bases as in sap-cmd4: pile = sap-cmd\base\P01.sdb,
D19011 = sap-cmd\base\S00-26.sdb. FRESH copy for every save unless "from Xnn". Save each as <name>.sdb plus the .$2k
into this folder (pc-captures/sap-kinds-am). Log every return code to log.txt. For table edits use
SetModelIsLocked(False); DatabaseTables.SetTableForEditingArray(table, ...) with exactly the fields given, ApplyEditedTables;
log fatal/errors/warnings and the import log. If a table import fails, use the API call named instead and log it.

## Solids (A)  - pile
- S01: PropSolid.SetProp("SOLID1", <the model's first concrete material>, 0, 0, 0, True). Save.
- S02 (from S01): PointObj.AddCartesian 8 new joints (box 1 x 1 x 1 at X=100,Y=100,Z=0..1); SolidObj.AddByPoint(those 8, "SOLID1"). Save.
- S03 (from S01): SolidObj.AddByCoord 8 corners, the bottom 4 = an existing area's 4 joints, top 4 = same +1 m in Z ("SOLID1"). Save.
- S04 (from S03): add a 2nd solid sharing the top face of the first (AddByCoord). Save.
- S05 (from S03): SolidObj.SetEdgeConstraint(<that solid>, True). Save.
- S06 (from S05): SolidObj.Delete(<that solid>). Save.

## Tendon (B)  - D19011 (it has tendon section 6T22(BEAM))
- T01: table "Connectivity - Tendon" row Tendon=TX1 JointI=8240 JointJ=<new joint at 12.8,10.8,18.4 made by PointObj.AddCartesian first>,
  plus "Tendon Section Assignments" Tendon=TX1 TendonSect=6T22(BEAM), plus "Tendon Layout Data 01 - General" Tendon=TX1 MaxDiscLen=1.524,
  plus "Tendon Layout Data 02 - Segments" two rows: START OF TENDON at 10.8,10.8,18.4 and LINEAR at 12.8,10.8,18.4 (XGlobal YGlobal ZGlobal). Save.
  (Fallback: TendonObj.AddByPoint + SetProperty + SetTendonData.)
- T02 (from T01): change segment 2 to PARABOLA via a 3rd point 11.8,10.8,18.0 (table edit). Save.

## General reference line (C)  - pile
- R01: tables "General Reference Line 01 - General" GRLName=BTN REF CoordSys=GLOBAL Color=MAGENTA Visible=YES DiscLength=3 DiscAngle=5;
  "... 02 - Plan Points" two rows CurveType=NONE X=1 Y=28.755 and X=6 Y=28.755; "... 03 - Elevation Points" two rows S=0 Z=0 and S=5 Z=0. Save.
- R02 (from R01): delete it (apply the three tables without its rows). Save.

## Combo to nonlinear (D)  - pile
- N01: the program's own Define > Load Combinations > "Convert Combos to Nonlinear Cases" on ULT, if the API has it;
  otherwise LoadCases.StaticNonlinear.SetCase("ULT-NL"); SetLoads with ULT's patterns and factors (DEAD 1.2, LIVE 1.7);
  SetGeometricNonlinearity("ULT-NL", 1). Log what ULT itself looks like after (RespCombo.GetCaseList). Save.

## Lane (J)  - D19011
- L01: table "Lane Definition Data" Lane=BTN LANE Frame=39_STORY2 Offset=1 Width=2.5 (log the full field list it shows). Save.
- L02 (from L01): a second frame row on the same lane (next frame along). Save.

## Cable (M)  - pile
- C01: PropCable.SetProp("CAB1", <first steel or tendon material>, 0.001). Save.
- C02 (from C01): CableObj.AddByCoord from an existing joint to a new point 5 m away, "CAB1". Save.

## Curved frame (L)  - pile
- V01: table "Frame Curve Data" on one existing beam: curve type Circular Arc - 3rd Point (log the field list and the row you use). Save.

## Lists (no saves)
- SAP2000 26.3 Draw menu items and Edit menu items (names only), and whether "Quick Draw Area", "Draw Dimension Line"
  (or similar), "Pier/Spandrel" labels, "Openings", and steel connection preferences exist anywhere in SAP2000's menus.

Order if short of time: S01-S05, T01, R01, N01, L01, C01-C02, V01, lists, the rest.
