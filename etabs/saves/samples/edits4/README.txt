Writer series 4, captured on Ahmed's PC, ETABS 23.2, 2026-12-04 (Cairo evening).
Units kN-m-C (SetPresentUnits 6). One edit per save, each saved to a new name, cumulative.
Every API call below returned 0 unless stated.

START: 400-start-161.EDB = copy of samples/edits3/161-panel-zone-joint22.EDB.
  Not 168a-base: 168a already carries EQX auto loads; 161 is the same model without them.
  Patterns at start: Dead, Live, LL2. RS functions at start: UnifRS, RS1. Stories Story1 (3 m), Story2 (3.5 m).

401-add-EQX.EDB        LoadPatterns.Add("EQX", 5, 0, true) = 0 (Seismic, no auto load)
402-EQX-ASCE710.EDB    Table "Load Pattern Definitions - Auto Seismic - ASCE 7-10", sent header + row "EQX" only
                       (all other fields blank). 0 errors. ETABS filled its defaults; readback:
                       EQX,No,Yes,Yes,Yes,Yes,Yes,Yes,0.05,Story2,Base,,,,Program Calculated,0.028; 0.8,,User Defined,,,,2.29,0.869,8,B,1,1,8,3,5.5,1
403-add-WX.EDB         LoadPatterns.Add("WX", 6, 0, true) = 0 (Wind, no auto load)
404-WX-ASCE710.EDB     Table "Load Pattern Definitions - Auto Wind - ASCE 7-10", row "WX" only. 0 errors, 0 warnings. Readback:
                       WX,No,Diaphragms,Story2,Base,No,,No,,,1,0.15,0.15,85,C,1,0.85,0.85,,,Auto,0,Story2,D2,0,0,0,0
                       WX,No,,,,,,,,,,,,,,,,,,,,,Story2,D3,6,6,3,3   (ETABS adds one row per diaphragm)
405-top-story-plus05.EDB  Story.SetHeight("Story2", 4.0) = 0 (was 3.5, readback 4)
406 (NOT SAVED)        Add a 3 m story on top: REFUSED both ways.
                       - Table "Story Definitions" and "Tower and Base Story Definitions" have import type 1
                         (only when a new model is built), GetTableForEditingCSVString returns 1.
                       - Story.SetStories_2(0, 3, {Story1,Story2,Story3}, {3,4,3}, ...) = 1 on a model with objects.
                       So 407 onward have 2 stories (Story2 at 4 m). No 406 file.
407-EQY-EC8-2004.EDB   LoadPatterns.Add("EQY", 5, 0, true) = 0; table "Load Pattern Definitions - Auto Seismic - Eurocode8 2004"
                       (note: no space in "Eurocode8"), row "EQY" only, 0 errors. Readback:
                       EQY,No,Yes,Yes,Yes,Yes,Yes,Yes,0.05,Story2,Base,,,,Program Calculated,,,CEN Default,0.4,1,,B,,1.2,0.15,0.5,2,0.2,2,1
408-WY-EC1-2005.EDB    LoadPatterns.Add("WY", 6, 0, true) = 0; table "Load Pattern Definitions - Auto Wind - Eurocode1 2005", row "WY" only, 0 errors. Readback:
                       WY,No,Diaphragms,Story2,Base,No,,0.8,0.5,35,II,1,1,1,1.25,1,Auto,0,Story2,D2,0,0,0,0
                       WY,No,,,,,,,,,,,,,,1,,,Story2,D3,6,6,3,3
409-RS2-user.EDB       ETABS 23.2's API has NO Func.FuncRS.SetUser (search_api: only SetNTC2008/2018). Used the table
                       "Functions - Response Spectrum - User Defined": existing RS1/UnifRS rows sent back unchanged + 4 rows
                       RS2,0,0.2,0.05 / RS2,0.5,0.5 / RS2,1,0.3 / RS2,2,0.1. Apply 0 errors, 10 of 10 records read.
                       Named RS2 because 161 already has RS1. ETABS gave RS2 GUID e3ea58fe-74ed-482b-9a93-21bd4b321cc9.
410-hinge-M3-beam31.EDB  No API Set for frame hinges. Table "Frame Assignments - Hinge - ASCE 41-17 - Concrete Beam",
                       sent UniqueName=31, DOF=M3, Distance Type=Relative, Relative Distance=0.1, rest blank.
                       1 error (Str Limit Ratio blank: "field ignored and default values will be used"), 4 warnings (blank
                       -> default). Row applied. Readback:
                       31,M3,Case/Combo,,,From Design,,Yes,Yes,1.1,No,RelDist,0.1,,,,,Isotropic,...
                       ETABS also wrote: Distribution Type 31,User Defined ; Overwrites 31,Yes,0.02,Yes,No,0.1
                       Frame 31 = Story2 B1 (BM300x500).
410a/410-analysed.EDB  File.Save to 410a\410-analysed.EDB then Analyze.RunAnalysis = 0 in 30 s, model locked after,
                       every case status 4 (finished): Dead, Live, Modal, LL2, LC1, RSX, EQX, WX, EQY, WY, ~P-Delta, ~LLRF.
                       It RUNS. Solver files .Y*, .K_*, .LOG, .OUT, .msh beside it.
410b-hinge-PMM-col1.EDB  copy of 410 + table "Frame Assignments - Hinge - ASCE 41-17 - Concrete Column":
                       UniqueName=1, DOF=P-M2-M3, Distance Type=RelDist, Relative Distance=0.9, rest blank.
                       Same 1 error (Str Limit Ratio) + 4 warnings, row applied. Readback:
                       1,P-M2-M3,Case/Combo,,,,,No,From Design,,Yes,Program Calculated,,,,,From Design,,1.1,No,RelDist,0.9,,,,,Isotropic,...
                       Distribution Type: 31,User Defined ; 1,User Defined. Frame 1 = Story1 C1 (COL400). Not analysed.
162c-hinge-axialP-H2.EDB copy of samples/edits3/162-hinge-axialP-H1.EDB + table "Hinge Definitions - Axial P":
                       H1 rows sent back unchanged + H2: Is Symmetric?=Yes, A(0,0) B(1,0) C(1.25,0.03) D(0.3,0.03) E(0.3,0.06)
                       (Force, Displacement), Positive IO/LS/CP 0.005/0.02/0.025, Hysteresis Isotropic, rest blank.
                       ApplyEditedTables returned 1 but with 0 errors, 0 warnings and an empty log; readback shows H2 in full:
                       H2,Yes,No,No,Force-Displacement,A,0,0,Yes,Yes,,,,,,,,,Drops to Zero,,,,0.005,0.02,0.025,,,,Isotropic,...,GUID fa75255b-...
                       So ETABS filled Is BC/CD Points No, Force-Displacement, Use Yield Force/Disp Yes, Beyond E Drops to Zero.
                       Saved with File.Save("") after the readback.

Each .EDB has the .$et ETABS wrote beside it on save.
411-414 continue from 410 (not 410b).
411-SC1-staged.EDB     ETABS 23.2's API has no StagedConstruction (search_api finds nothing). Table
                       "Load Case Definitions - Nonlinear Staged Construction":
                       - Row Name=SC1, Stage=1, Operation=Add Structure, Object Type=Group, Object Name=All (Age at Add blank):
                         case made but "Insufficient stage operation data found; the operation was not added to the stage".
                       - Same with Operation=Add, Age at Add=0: Apply returned 1, empty log, and SC1 was DELETED.
                       - Operation=Add Structure, Object Type=Group, Object Name=All, Age at Add=0: 0 errors. Readback:
                         SC1,Previous,Unstressed,,1,Stage1,0,Yes,,Add Structure,Group,All,0,,,,,,None,End Final Stage,,,Iterative Events,200,50,0.01,24,10,40,0.0001,,,,,,,,,No,,,,,,Program Determined,,<GUID>,
                       Case list position: Dead,SC1,Live,Modal,LL2,LC1,RSX,EQX,WX,EQY,WY (ETABS puts SC1 right after Dead).
412-SD2.EDB            No C30 in this model (materials: A992Fy50,4000Psi,A615Gr60,A416Gr270,C40,OTHER1), so C40 was used
                       rather than adding a material in the same step. Tables "Frame Section Property Definitions - Section Designer"
                       row "SD2,C40" + "Section Designer Shapes - Concrete Rectangle" row "Frame,SD2,Rect1,C40,0,0,0,0.4,0.4,No".
                       1 warning (Concrete Column Designed? blank). ETABS keeps:
                       SD2,C40,Concrete Column,No,Auto,1,,1,1,1,1,1,1,1,1,Magenta,<GUID>,
                       Frame,SD2,Rect1,C40,0,0,0,0.4,0.4,No,,,Black,1
413-OTHER2.EDB         PropMaterial.AddMaterial(ref "OTHER2", 9, "", "", "", "OTHER2") = 1 (refused) and SetMaterial("OTHER2", 9) = 1.
                       Type 9 is not Other in ETABS 23.2: OTHER1 reads back as type 3. AddMaterial(ref "OTHER2", 3, "", "", "", "OTHER2") = 0.
                       ETABS defaults for it (kN-m): E 24821128.40, u 0.2, a 9.9E-06, G 10342136.83, weight 23.5631, mass 2.40277.
                       (The file was first saved once before OTHER2 existed, then saved again with it; the final file has OTHER2.)
414-strip-CSA2-grid2.EDB Table "Strip Object Connectivity": CSA1 row sent back unchanged + CSA2 rows "CSA2,Story2,20,23,,,,,,A," and
                       "CSA2,Story2,,26,,,,,,A," (points 20(0,6), 23(6,6), 26(12,6) on grid 2, Story2; widths blank).
                       8 warnings (widths blank -> default). ETABS keeps widths 0 (not 1 like CSA1), Auto Widen No, and NO GUID for CSA2:
                       CSA2,Story2,20,23,0,0,0,0,No,A,
                       CSA2,,,26,0,0,0,0,,,
                       ETABS also added "Concrete Slab Design Overwrites - Strip Based" CSA2,A,Column Strip,Yes,No,A615Gr60,From Preferences,,,1
400-start-168a.EDB is also included (copy of 168a-base, not used).
None of 401-414 was analysed except the 410a copy.

--- Follow-up batch (writer, 2026-12-04 ~22:55 Cairo), folder a36/ ---
420-start-A36.EDB: copy of A36-Part4.EDB (cpm-live-bridge-test\export-src). Base -2.5 m; stories bottom->top
  GROUND 1.95 (h 4.45), FIRST 8.9 (h 6.95), SECOND 12.9 (h 4), THIRD 16.9 (h 4), ROOF 20.5 (h 3.6), TOP ROOF 24.4 (h 3.9).
  It already has ASCE 7-10 auto loads EQX, EQY, WIND and their generated sub-patterns EQX(1/2) ... WIND(12/12).
421-EQZ-ASCE710.EDB  LoadPatterns.Add("EQZ",5,0,true)=0, then table "Auto Seismic - ASCE 7-10" sent with all existing
  rows + row "EQZ". Readback EQZ: Top Story TOP ROOF, Bottom Story Base (ETABS's defaults = top and bottom of the model).
  EQZ,No,Yes,Yes,Yes,Yes,Yes,Yes,0.05,TOP ROOF,Base,,,,Program Calculated,0.028; 0.8,,User Defined,,,,2.29,0.869,8,B,1,1,8,3,5.5,1
  WARNING, side effects of the table round trip on this model: ETABS read only "3 of 7 records" (the 4 generated
  sub-pattern rows, Is Auto Load = Yes, are not imported). After apply the sub-patterns EQX(1/2), EQX(2/2), EQY(1/2),
  EQY(2/2) still exist but their auto code is None, and EQX/EQY's Fa,Fv changed from 1,1 to 1.2,1.7 (the values the
  sub-patterns carried). So 421 differs from 420 in more than EQZ.
422-WZ-ASCE710.EDB  LoadPatterns.Add("WZ",6,0,true)=0, table "Auto Wind - ASCE 7-10" all existing rows + "WZ".
  "7 of 79 records" read; the 12 WIND(n/12) sub-patterns lose their auto load (code None) the same way.
  WZ readback: Diaphragms, TOP ROOF, Base, no parapet, case 1, e 0.15/0.15, 85, C, kzt 1, G 0.85, Kd 0.85, one row per
  diaphragm TOP ROOF D6 SEMI ... GROUND D1 SEMI with ETABS's widths/centres.
423 SKIPPED: the form route needs clicks in ETABS's window (not done unattended tonight).
424-SECOND-plus05.EDB  Story.SetHeight("SECOND", 4.5) = 0 (was 4). Elevations after: SECOND 13.4, THIRD 17.4, ROOF 21,
  TOP ROOF 24.9 (stories above shift up). Log: a36/421-422-log.txt (before/after of both tables).

--- SD/strip follow-up (2026-12-04 ~22:57 Cairo) ---
415-SD3.EDB  copy of 412-SD2 + one apply of both tables: existing SD2 rows + "SD3,C40" and
  "Frame,SD3,Rect1,C40,0,0,0,0.3,0.3,No". 0 errors, 1 warning (Concrete Column Designed? blank). ETABS gave SD3 Color Cyan.
416-resave.EDB  415 File.Save to the new name with no change, then reopened: SD2 STILL shows Rect1 (0.4x0.4) and SD3
  Rect1 (0.3x0.3); GetSectProps SD2 A 0.16, I33 0.00213333; SD3 A 0.09, I33 0.000675. Log: 415-416-log.txt.
