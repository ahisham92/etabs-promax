Named property sets, ETABS 23.2, 2026-12-05, PC operator. Base = edb-older-versions/samples/edits/00-base.EDB (md5 4ac6da57c535df21459a82a962f230de), a fresh copy per file, units kN_m_C. Route = ETABS's own database tables (the ETABS 23.2 API has no named-property-set call). The PC was locked, so the window route (Define > Named Property Sets) was not available; the table names are ETABS's own. Each file also has its .e2k (File.ExportFile type 1). No assignment to objects.
N01-named-frame-release: fresh copy of 00-base.EDB, OpenFile 0
  table 'Frame Release Definitions' before (0): Name,PI,PJ,V2I,V2J,V3I,V3J,TI,TJ,M2I,M2J,M3I,M3J,PI Spring,PJ Spring,V2I Spring,V2J Spring,V3I Spring,V3J Spring,TI Spring,TJ Spring,M2I Spring,M2J Spring,M3I Spring,M3J Spring // 
  row sent [CPM-FREL,No,No,No,No,No,No,No,No,No,No,No,Yes,0,0,0,0,0,0,0,0,0,0,0,0]: SetTableForEditingCSVString 0, ApplyEditedTables 0 (fatal 0, errors 0, warnings 0) Frame Release Definitions Table:  1 of 1 records successfully read
  after: Name,PI,PJ,V2I,V2J,V3I,V3J,TI,TJ,M2I,M2J,M3I,M3J,PI Spring,PJ Spring,V2I Spring,V2J Spring,V3I Spring,V3J Spring,TI Spring,TJ Spring,M2I Spring,M2J Spring,M3I Spring,M3J Spring // CPM-FREL,No,No,No,No,No,No,No,No,No,No,No,Yes,,,,,,,,,,,,0 // 
  File.Save N01-named-frame-release.EDB 0, ExportFile .e2k 0 exists True
N02-named-frame-modifier: fresh copy of 00-base.EDB, OpenFile 0
  table 'Frame Property Modifier Definitions' before (0): Name,Area Modifier,As2 Modifier,As3 Modifier,J Modifier,I22 Modifier,I33 Modifier,Mass Modifier,Weight Modifier // 
  row sent [CPM-FMOD,1,1,1,1,1,0.35,1,1]: SetTableForEditingCSVString 0, ApplyEditedTables 0 (fatal 0, errors 0, warnings 0) Frame Property Modifier Definitions Table:  1 of 1 records successfully read
  after: Name,Area Modifier,As2 Modifier,As3 Modifier,J Modifier,I22 Modifier,I33 Modifier,Mass Modifier,Weight Modifier // CPM-FMOD,1,1,1,1,1,0.35,1,1 // 
  File.Save N02-named-frame-modifier.EDB 0, ExportFile .e2k 0 exists True
N03-named-shell-modifier: fresh copy of 00-base.EDB, OpenFile 0
  table 'Shell Property Modifier Definitions' before (0): Name,f11 Modifier,f22 Modifier,f12 Modifier,m11 Modifier,m22 Modifier,m12 Modifier,v13 Modifier,v23 Modifier,Mass Modifier,Weight Modifier // 
  row sent [CPM-SMOD,1,1,1,0.5,1,1,1,1,1,1]: SetTableForEditingCSVString 0, ApplyEditedTables 0 (fatal 0, errors 0, warnings 0) Shell Property Modifier Definitions Table:  1 of 1 records successfully read
  after: Name,f11 Modifier,f22 Modifier,f12 Modifier,m11 Modifier,m22 Modifier,m12 Modifier,v13 Modifier,v23 Modifier,Mass Modifier,Weight Modifier // CPM-SMOD,1,1,1,0.5,1,1,1,1,1,1 // 
  File.Save N03-named-shell-modifier.EDB 0, ExportFile .e2k 0 exists True
--- N04-N06 (2026-12-05, PC operator): each file is a fresh copy of big-test\models\run-copy.EDB with one addition. PC was locked, so these went through the ETABS 23.2 API / database tables, not the window. Units kN_m_C.
N04-two-hinges-B608: fresh copy of run-copy.EDB, OpenFile 0, units kN_m_C
  B608 @ LVL 03-TOC = unique 703 (ret 0)
  Table 'Frame Assignments - Hinge - ASCE 41-17 - Concrete Beam' add 2 rows (Story, Label, UniqueName, DOF M3, Distance Type Relative, Relative Distance 0.05 / 0.95; other fields left blank = ETABS defaults): rows before 0; no field Story; no field Label; no field Story; no field Label; Set 0, Apply 0 (fatal 0, errors 2, warnings 8) Number of errors:  2 | Number of warnings:  8 | Frame Assignments - Hinge - ASCE 41-17 - Concrete Beam Table:  2 of 2 records successfully read | *** Warning Message 1 *** | Field name:  TRANSVERSE CONFORMING | *** Warning Message 2 *** | Field name:  DROPS LOAD | *** Error Message 1 *** | Field name:  STR LIMIT RATIO | Error reading field StrLimitRatio; field ignored and default values will be used | *** Warning Message 3 *** | Field name:  SAVE FIBER RESP? | *** Warning Message 4 *** | Field name:  HINGE LENGTH OVERWRITE TYPE | *** Warning Message 5 *** | *** Warning Message 6 *** | *** Error Message 2 *** | *** Warning Message 7 *** | *** Warning Message 8 ***
  after: [UniqueName,DOF,V From,V Case,User V,Reinf Ratio Source,User Reinf Ratio,Transverse Conforming,Drops Load,Str Limit Ratio,Save Fiber Resp?,Distance Type,Relative Distance,Distance From End,Hinge Length Overwrite Type,Relative Length Overwrite,Absolute Length Overwrite,Hysteresis Type,Pivot Alpha1,Pivot Alpha2,Pivot Beta1,Pivot Beta2,Pivot Eta,Energy Degradation Factor,BRB Hardening Symmetric?,BRB Tension Hardening Factor,BRB Tension Max Plastic Deformation Ratio,BRB Tension Accumulated Plastic Deformation Ratio,BRB Tension Proportion,BRB Compression Hardening Factor,BRB Compression Max Plastic Deformation Ratio,BRB Compression Accumulated Plastic Deformation Ratio,BRB Compression Proportion,Degrading Symmetric?,Degrading Tension f0,Degrading Tension f1,Degrading Tension f2,Degrading Tension x1,Degrading Tension x2,Degrading Tension Accumulation Deformation Factor,Degrading Compression f0,Degrading Compression f1,Degrading Compression f2,Degrading Compression x1,Degrading Compression x2,Degrading Compression Accumulation Deformation Factor,Degrading Stiffness Weighting Factor,Degrading Larger-Smaller Weighting Factor]  (rows 2)
  File.Save N04-two-hinges-B608.EDB 0, ExportFile .e2k 0 exists True
N05-point-spring-first: fresh copy of run-copy.EDB, OpenFile 0, units kN_m_C
  before: [Name,Stiffness Option,Stiffness UX,Stiffness UY,Stiffness UZ,Stiffness RX,Stiffness RY,Stiffness RZ,Nonlinearity Specification,Nonlinear Option,Compression Stiffness,Compression Strength,Tension Stiffness,Tension Strength,Link Property,Link Axial Direction,Link Axis 2 Angle,Soil Profile,Isolated Column Footing,First Period,Color,GUID,Notes]  (rows 0)
  PropPointSpring.SetPointSpringProp(CPM-PS, option 1 user, k [1000,1000,50000,0,0,0], CSys Global) 0
  after: [Name,Stiffness Option,Stiffness UX,Stiffness UY,Stiffness UZ,Stiffness RX,Stiffness RY,Stiffness RZ,Nonlinearity Specification,Nonlinear Option,Compression Stiffness,Compression Strength,Tension Stiffness,Tension Strength,Link Property,Link Axial Direction,Link Axis 2 Angle,Soil Profile,Isolated Column Footing,First Period,Color,GUID,Notes] [CPM-PS,User,1000,1000,50000,0,0,0,Quick,None (Linear),,,,,,,,,,,Green,7931ae02-3a45-4c79-b51a-6d250a4b6f95,] (rows 1)
  File.Save N05-point-spring-first.EDB 0, ExportFile .e2k 0 exists True
N06-strip-run-copy: fresh copy of run-copy.EDB, OpenFile 0, units kN_m_C
  joints on LVL 02-TOC: 887; chosen start unique 2329 label 1659 (X -39.604, Y 204.411), end unique 56 label 2048 (X -32.966, Y 204.419), length 6.638 m
  before: [Name,Story,Strip Start Point,Segment End Point,Start Width Left,Start Width Right,End Width Left,End Width Right,Auto Widen,Layer,GUID]  (rows 0)
  Table 'Strip Object Connectivity' add 1 row (point labels): rows before 0; no field Number Segments; Set 0, Apply 0 (fatal 0, errors 0, warnings 0) Number of errors:  0 | Number of warnings:  0 | Strip Object Connectivity Table:  1 of 1 records successfully read
  after: [Name,Story,Strip Start Point,Segment End Point,Start Width Left,Start Width Right,End Width Left,End Width Right,Auto Widen,Layer,GUID] [CPM-STRIP,LVL 03-TOC,1659,2048,1,1,1,1,No,A,] (rows 1)
  File.Save N06-strip-run-copy.EDB 0, ExportFile .e2k 0 exists True
N04 read-back (reopened the saved N04 file, not saved again): [UniqueName,DOF,V From,V Case,User V,Reinf Ratio Source,User Reinf Ratio,Transverse Conforming,Drops Load,Str Limit Ratio,Save Fiber Resp?,Distance Type,Relative Distance,Distance From End,Hinge Length Overwrite Type,Relative Length Overwrite,Absolute Length Overwrite,Hysteresis Type,Pivot Alpha1,Pivot Alpha2,Pivot Beta1,Pivot Beta2,Pivot Eta,Energy Degradation Factor,BRB Hardening Symmetric?,BRB Tension Hardening Factor,BRB Tension Max Plastic Deformation Ratio,BRB Tension Accumulated Plastic Deformation Ratio,BRB Tension Proportion,BRB Compression Hardening Factor,BRB Compression Max Plastic Deformation Ratio,BRB Compression Accumulated Plastic Deformation Ratio,BRB Compression Proportion,Degrading Symmetric?,Degrading Tension f0,Degrading Tension f1,Degrading Tension f2,Degrading Tension x1,Degrading Tension x2,Degrading Tension Accumulation Deformation Factor,Degrading Compression f0,Degrading Compression f1,Degrading Compression f2,Degrading Compression x1,Degrading Compression x2,Degrading Compression Accumulation Deformation Factor,Degrading Stiffness Weighting Factor,Degrading Larger-Smaller Weighting Factor] [703,M3,Case/Combo,,,From Design,,Yes,Yes,1.1,No,RelDist,0.05,,,,,Isotropic,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,] / [703,M3,Case/Combo,,,From Design,,Yes,Yes,1.1,No,RelDist,0.95,,,,,Isotropic,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,] (rows 2)
Notes (PC operator, 2026-12-05):
- N06: the strip row was sent with Story = LVL 02-TOC (both joints 2329/56, labels 1659/2048, are on LVL 02-TOC, Z 11.4), but ETABS read it back and saved it as Story = LVL 03-TOC (checked again after reopening the saved file). So the "Strip Object Connectivity" table import puts the strip one story up, or reads Story differently. A window-drawn strip is needed to know which one ETABS means; ask and I will draw it once the PC is unlocked.
- N04: the editing table has no Story/Label/Hinge Distr Type columns (UniqueName only); B608 @ LVL 03-TOC = unique 703. Blank fields took ETABS defaults: V From Case/Combo, Reinf Ratio From Design, Transverse Conforming Yes, Drops Load Yes, Str Limit Ratio 1.1, Save Fiber No, Isotropic.
- Sizes: N04 and N06 (table Apply) save a 2.3 MB .EDB; N05 (API call only) keeps 5.2 MB, as noted before for table Apply on the run copy.

N07-strip-760-762: fresh copy of run-copy.EDB, OpenFile 0, units kN_m_C
  label 760 @ LVL 01-TOC: GetNameFromLabel 0 unique 716 XYZ -14.780479,161.23415,6.6000000000000005
  label 760 @ LVL 02-TOC: GetNameFromLabel 0 unique 717 XYZ -14.780479,161.23415,11.4
  label 762 @ LVL 01-TOC: GetNameFromLabel 0 unique 721 XYZ -9.568694,159.33904,6.6000000000000005
  label 762 @ LVL 02-TOC: GetNameFromLabel 0 unique 722 XYZ -9.568694,159.33904,11.4
  unique 717 = label 760 @ LVL 02-TOC XYZ -14.780479,161.23415,11.4
  unique 722 = label 762 @ LVL 02-TOC XYZ -9.568694,159.33904,11.4
  before: [Name,Story,StartPoint,EndPoint,WStartLeft,WStartRight,WEndLeft,WEndRight,AutoWiden,Layer,GUID] (rows 0)
  no field Strip Start Point
  no field Segment End Point
  no field Start Width Left
  no field Start Width Right
  no field End Width Left
  no field End Width Right
  no field Auto Widen
  sent row: [CPM-STRIP2,LVL 01-TOC,,,,,,,,A,]; Set 0, Apply 0 (fatal 0, errors 1, warnings 0) Strip Object Connectivity Table:  0 of 1 records successfully read | *** Error Message 1 *** | Table name:  STRIP OBJECT CONNECTIVITY | Field name:  SEGMENT END POINT | Record:  1 | Error reading field; record skipped | Strip Object Connectivity Table:  0 of 1 records successfully read
  read back: 
  File.Save 0, ExportFile .e2k 0
Try 1 above sent display names; the editing header uses keys, so nothing was added. Try 2: fresh copy again, OpenFile 0, point labels 760/762 on LVL 01-TOC (units 716/721; same labels on LVL 02-TOC are 717/722)
  sent row: [CPM-STRIP2,LVL 01-TOC,760,762,1,1,1,1,No,A,]; Set 0, Apply 0 (fatal 0, errors 0, warnings 0) Strip Object Connectivity Table:  1 of 1 records successfully read | Strip Object Connectivity Table:  1 of 1 records successfully read
  read back: [CPM-STRIP2,Base,760,762,1,1,1,1,No,A,]
  File.Save 0, ExportFile .e2k 0
Try 2 result explained: the table's StartPoint/EndPoint are point UNIQUE names, not labels. Unique 760 = label 572 @ Base, unique 762 = label 600 @ Base, so the strip went to Base with e2k points 572/600. Same for N06: unique 1659 = label 2629 @ LVL 02-TOC, unique 2048 = label 972 @ LVL 03-TOC, saved as LVL 03-TOC points 2629/972 (the Story column is overridden by the points' story).
Try 3 (kept file): fresh copy again, OpenFile 0, StartPoint 717 / EndPoint 722 (unique names of labels 760/762 @ LVL 02-TOC), Story LVL 02-TOC
  sent row: [CPM-STRIP2,LVL 02-TOC,717,722,1,1,1,1,No,A,]; Set 0, Apply 0 (fatal 0, errors 0, warnings 0)
  read back: [CPM-STRIP2,LVL 02-TOC,717,722,1,1,1,1,No,A,]
  File.Save 0, ExportFile .e2k 0

N08-strip-760-850: fresh copy of run-copy.EDB, OpenFile 0; label 760 @ LVL 02-TOC = unique 717 (0), label 850 = unique 888 (0); widths 1
  sent: [CPM-N08,LVL 02-TOC,717,888,1,1,1,1,No,A,] (rows before 0); Set 0, Apply 0 (fatal 0, errors 0, warnings 0)
  read back: [CPM-N08,LVL 02-TOC,717,888,1,1,1,1,No,A,]
  File.Save 0, ExportFile .e2k 0 (29 s)

N09-strip-756-758: fresh copy of run-copy.EDB, OpenFile 0; label 756 @ LVL 02-TOC = unique 878 (0), label 758 = unique 876 (0); widths 1
  sent: [CPM-N09,LVL 02-TOC,878,876,1,1,1,1,No,A,] (rows before 0); Set 0, Apply 0 (fatal 0, errors 0, warnings 0)
  read back: [CPM-N09,LVL 02-TOC,878,876,1,1,1,1,No,A,]
  File.Save 0, ExportFile .e2k 0 (40 s)

N10-strip-572-600: fresh copy of run-copy.EDB, OpenFile 0; label 572 @ LVL 02-TOC = unique 879 (0), label 600 = unique 880 (0); widths 1
  sent: [CPM-N10,LVL 02-TOC,879,880,1,1,1,1,No,A,] (rows before 0); Set 0, Apply 0 (fatal 0, errors 0, warnings 0)
  read back: [CPM-N10,LVL 02-TOC,879,880,1,1,1,1,No,A,]
  File.Save 0, ExportFile .e2k 0 (80 s)

N11-strip-760-762-w05: fresh copy of run-copy.EDB, OpenFile 0; label 760 @ LVL 02-TOC = unique 717 (0), label 762 = unique 722 (0); widths 0.5
  sent: [CPM-N11,LVL 02-TOC,717,722,0.5,0.5,0.5,0.5,No,A,] (rows before 0); Set 0, Apply 0 (fatal 0, errors 0, warnings 0)
  read back: [CPM-N11,LVL 02-TOC,717,722,0.5,0.5,0.5,0.5,No,A,]
  File.Save 0, ExportFile .e2k 0 (19 s)

N12-strip-width-change: copy of N07-strip-760-762.EDB opened (0), Save As N12 0
  before: [CPM-STRIP2,LVL 02-TOC,717,722,1,1,1,1,No,A,2e9e4fcb-94b3-4e2c-87d2-02faf771ac48]
  WStartLeft 1 -> 1.2 (row unchanged otherwise, GUID sent as read): Set 0, Apply 0 (fatal 0, errors 0, warnings 0)
  read back: [CPM-STRIP2,LVL 02-TOC,717,722,1.2,1,1,1,No,A,2e9e4fcb-94b3-4e2c-87d2-02faf771ac48]
  File.Save 0, ExportFile .e2k 0

--- E07 (engine/E07-strip-no-stations.EDB) ---
E07 (a): copy of E07-strip-no-stations.EDB opened, OpenFile 0
  strip table: [CPM-STRIP2,LVL 02-TOC,717,722,1,1,1,1,No,A,d0553406-34ed-4f45-b70a-072ac1974aa1]
E07 (b): Save As E07a.EDB 0, ExportFile E07a.e2k 0 (nothing changed)
E07 (c): fresh copy of E07-strip-no-stations.EDB, OpenFile 0
  AutoWiden -> Yes: Set 0, Apply 0 (errors 0, warnings 0); read back [CPM-STRIP2,LVL 02-TOC,717,722,1,1,1,1,Yes,A,094fa101-4edd-4ce6-9076-9d12ea231a52]
  AutoWiden -> No: Set 0, Apply 0 (errors 0, warnings 0); read back [CPM-STRIP2,LVL 02-TOC,717,722,1,1,1,1,No,A,094fa101-4edd-4ce6-9076-9d12ea231a52]
  Save As E07b.EDB 0, ExportFile E07b.e2k 0
E07 (d): not available in this ETABS Plus licence: Display > Force/Stress Diagrams is greyed (no results), Display has no strip item, and View > Set Display Options (Ctrl+W) General tab has no Design Strips entry. So no E07c was saved.
E07 (a): no message box appeared on open (OpenFile 0, screen checked).
Sizes: E07-strip-no-stations.EDB 2266177, E07a (plain Save As) 2298560, E07b (strip row re-applied) 2299561, N07 2299455 bytes.
