# CSI ProMax field test

Please send the zip beside this report (the same name, ending in .zip) to whoever gave you CSI ProMax. The zip
holds this report and the small files the test made on its own test model. This report holds the versions on
this PC, the plug-in lists of the CSI programs, and small samples of the open model (names, counts and the first
rows of result tables). Read it before you send it.

- Result: 2169 checks passed, 66 did not, 13 not tested
- Kind: the full test (every tool: the Modeler, a second window of each CSI program on a scratch model, CSI ProMax's own features)
- Run: 2026-12-15 11:29, started from the command line
- Changes to the model: none to the open model (reading only). Every change was made on the test's own scratch models, in program windows the test opened and closed itself
- CSI ProMax: 0.4.115, in F:\TCC\CSI ProMax tests\branch-build\src\CsiProMax.Assistant\bin\Release\net8.0\
- Program tested: SAP2000 alone (its scratch window; the other programs were not tested in this run)
- Program: SAP2000 (the model could not be read: SAP2000 is not open. Open SAP2000 and a model, then try again.)
- Window: opened on its own, not from the program's Tools menu
- This PC: Microsoft Windows NT 10.0.26300.0, .NET 8.0.34, started with %USERPROFILE%\AppData\Local\dotnet-sdk8\dotnet.exe
- The test's own files (scratch models, the files it made): %USERPROFILE%\AppData\Local\CsiProMax\Field test\SAP2000 2026-12-15 112942. The zip beside this report holds the small ones; that folder can be deleted.

## Not working

SAP2000 on a scratch model (a second SAP2000 window):

- put the Modeler's data that SAP2000's file has no place for in through SAP2000's tables and API: FieldCheckException: refused: output stations of B1_Story1: SAP2000 answered 1 | edge constraint of F1_Story1: SAP2000 answered 1
- SAP2000 read the Engine's Time History - Sine function, every field: ArgumentException: An item with the same key has already been added. Key: 
- SAP2000 read every joint, frame and area the Modeler wrote: FieldCheckException: the .s2k has 52 joints, 71 frames and 14 areas; SAP2000 has 37, 63 and 12
- SAP2000 form Link/Support Property Data (Rubber Isolator): SAP2000 holds every value the Engine's form set: FieldCheckException: Link Property Definitions 07 - Rubber Isolator: SAP2000 has 0 rows for CPM-SLRUB, the form set 2
- SAP2000 form Frame Hinge Property Data (Moment M3): SAP2000 holds every value the Engine's form set: FieldCheckException: Hinges Def 01 - Overview CPM-FH1 row 1 AssignHinge: form No, SAP2000 (no field); Hinges Def 02 - Noninteracting - Deform Control - General CPM-FH1 row 1 AssignHinge: form No, SAP2000 (no field); Hinges Def 02 - Noninteracting - Deform Control - General CPM-FH1 row 1 SSAbsLen: fo...
- SAP2000 form Assign Joint Forces: SAP2000 holds every value the Engine's form set: FieldCheckException: Joint Loads - Force: no row with CoordSys=GLOBAL, F1=0, F2=0, F3=-12, M1=0, M2=0, M3=1.5; SAP2000 has =SAP2000, =24.0.0, =Ultimate, =<licence number removed>, =Yes, =Yes, =No, =KN, m, C, =AISC 360-16, =ACI 318-19, =AA 2015, =AISI-16, =Yes
- SAP2000 form Assign Joint Ground Displacements: SAP2000 holds every value the Engine's form set: FieldCheckException: Joint Loads - Ground Displacement: no row with CoordSys=GLOBAL, U1=0.002, U2=0, U3=0, R1=0, R2=0, R3=0; SAP2000 has =SAP2000, =24.0.0, =Ultimate, =<licence number removed>, =Yes, =Yes, =No, =KN, m, C, =AISC 360-16, =ACI 318-19, =AA 2015, =AISI-16, =Yes
- SAP2000 form Assign Frame Gravity Loads: SAP2000 holds every value the Engine's form set: FieldCheckException: Frame Loads - Gravity: no row with CoordSys=GLOBAL, MultiplierX=0, MultiplierY=0, MultiplierZ=-1.2; SAP2000 has =SAP2000, =24.0.0, =Ultimate, =<licence number removed>, =Yes, =Yes, =No, =KN, m, C, =AISC 360-16, =ACI 318-19, =AA 2015, =AISI-16, =Yes
- SAP2000 form Assign Frame Point Loads: SAP2000 holds every value the Engine's form set: FieldCheckException: Frame Loads - Point: no row with CoordSys=GLOBAL, Type=Moment, Dir=Y, DistType=RelDist, RelDist=0.25, Moment=4; SAP2000 has none
- SAP2000 form Assign Frame Distributed Loads: SAP2000 holds every value the Engine's form set: FieldCheckException: Frame Loads - Distributed: no row with CoordSys=Local, Type=Force, Dir=2, DistType=RelDist, RelDistA=0.25, RelDistB=0.75, FOverLA=2, FOverLB=6; SAP2000 has none; no row with CoordSys=GLOBAL, Type=Moment, Dir=Z, DistType=RelDist, RelDistA=0, RelDistB=1, MOverLA=1.5, MOverLB=1.5; ...
- SAP2000 form Assign Frame Temperature Loads: SAP2000 holds every value the Engine's form set: FieldCheckException: Frame Loads - Temperature: no row with Type=Temperature, Temp=25; SAP2000 has =SAP2000, =24.0.0, =Ultimate, =<licence number removed>, =Yes, =Yes, =No, =KN, m, C, =AISC 360-16, =ACI 318-19, =AA 2015, =AISI-16, =Yes
- SAP2000 form Assign Frame Strain Loads: SAP2000 holds every value the Engine's form set: FieldCheckException: Frame Loads - Strain: no row with Component=Strain11, Strain=0.0002; SAP2000 has =SAP2000, =24.0.0, =Ultimate, =<licence number removed>, =Yes, =Yes, =No, =KN, m, C, =AISC 360-16, =ACI 318-19, =AA 2015, =AISI-16, =Yes
- SAP2000 form Assign Frame Deformation Loads: SAP2000 holds every value the Engine's form set: FieldCheckException: Frame Loads - Deformation: no row with IncludeU1=Yes, U1=0.001; SAP2000 has =SAP2000, =24.0.0, =Ultimate, =<licence number removed>, =Yes, =Yes, =No, =KN, m, C, =AISC 360-16, =ACI 318-19, =AA 2015, =AISI-16, =Yes
- SAP2000 form Assign Frame Target Force Loads: SAP2000 holds every value the Engine's form set: FieldCheckException: Frame Loads - Target Force: no row with IncludeP=Yes, P=40, RelLocP=0.5; SAP2000 has =SAP2000, =24.0.0, =Ultimate, =<licence number removed>, =Yes, =Yes, =No, =KN, m, C, =AISC 360-16, =ACI 318-19, =AA 2015, =AISI-16, =Yes
- SAP2000 form Assign Frame Auto Wind Load (Open Structure) Overwrites: SAP2000 holds every value the Engine's form set: FieldCheckException: Overwrites - Auto Wind Loads - Frame: no row with LoadByWind=No; SAP2000 has =SAP2000, =24.0.0, =Ultimate, =<licence number removed>, =Yes, =Yes, =No, =KN, m, C, =AISC 360-16, =ACI 318-19, =AA 2015, =AISI-16, =Yes
- SAP2000 form Assign Area Gravity Loads: SAP2000 holds every value the Engine's form set: FieldCheckException: Area Loads - Gravity: no row with CoordSys=GLOBAL, MultiplierX=0, MultiplierY=0, MultiplierZ=-1; SAP2000 has =SAP2000, =24.0.0, =Ultimate, =<licence number removed>, =Yes, =Yes, =No, =KN, m, C, =AISC 360-16, =ACI 318-19, =AA 2015, =AISI-16, =Yes
- SAP2000 form Assign Area Uniform Loads: SAP2000 holds every value the Engine's form set: FieldCheckException: Area Loads - Uniform: no row with CoordSys=GLOBAL, Dir=Z Projected, UnifLoad=1.5; SAP2000 has none
- SAP2000 form Assign Area Uniform Loads to Frames: SAP2000 holds every value the Engine's form set: FieldCheckException: Area Loads - Uniform To Frame: no row with CoordSys=GLOBAL, Dir=Gravity, UnifLoad=2, DistType=Two Way; SAP2000 has =SAP2000, =24.0.0, =Ultimate, =<licence number removed>, =Yes, =Yes, =No, =KN, m, C, =AISC 360-16, =ACI 318-19, =AA 2015, =AISI-16, =Yes
- SAP2000 form Assign Area Temperature Loads: SAP2000 holds every value the Engine's form set: FieldCheckException: Area Loads - Temperature: no row with Type=Temperature, Temp=15; SAP2000 has =SAP2000, =24.0.0, =Ultimate, =<licence number removed>, =Yes, =Yes, =No, =KN, m, C, =AISC 360-16, =ACI 318-19, =AA 2015, =AISI-16, =Yes
- SAP2000 form Assign Area Thickness and Joint Offset Overwrites: SAP2000 holds every value the Engine's form set on area F1_CPM-Roof: FieldCheckException: Area Overwrites - Thickness: SAP2000 has no row for area F1_CPM-Roof; Area Overwrites - Joint Offsets: SAP2000 has no row for area F1_CPM-Roof
- SAP2000 form Assign Springs to Area Object Face: SAP2000 holds every value the Engine's form set on area F1_CPM-Roof: FieldCheckException: Area Spring Assignments: SAP2000 has no row for area F1_CPM-Roof
- SAP2000 form Assign Automatic Area Mesh: SAP2000 holds every value the Engine's form set on area F1_CPM-Roof: FieldCheckException: Area Auto Mesh Assignments F1_CPM-Roof MeshType: form Number, SAP2000 Number of Elements
- SAP2000 form Assign Area Edge Constraints: SAP2000 holds every value the Engine's form set on area F1_CPM-Roof: FieldCheckException: Area Edge Constraint Assignments F1_CPM-Roof Edge: form 1, SAP2000 (no field)
- SAP2000 form Assign > Frame > Local Axes (Advanced): SAP2000 holds every value the Engine's form set: FieldCheckException: Frame Local Axes Assignments 2 - Advanced has no field LocalPlane, PlOption1, PlCoordSys, CoordDir1, CoordDir2 (, , , , , , , , , , , , )
- SAP2000 form Assign > Frame > Material Temperatures: SAP2000 holds every value the Engine's form set: FieldCheckException: Frame Material Temperatures has no field Temp (, , , , , , , , , , , , )
- SAP2000 form Assign > Frame > Automatic Frame Mesh: SAP2000 holds every value the Engine's form set: FieldCheckException: Frame Auto Mesh Assignments: the nearest row differs: NumSegments form 3, SAP2000 0
- SAP2000 form Assign > Frame > Rebar Ratio for Creep Analysis: SAP2000 holds every value the Engine's form set: FieldCheckException: Frame Rebar Ratio For Creep Analysis Assignments has no field IsUser, UserRatio (, , , , , , , , , , , , )
- SAP2000 form Assign > Frame > End (Length) Offsets: SAP2000 holds every value the Engine's form set: FieldCheckException: Frame Offset Along Length Assignments has no field Type, LengthI, LengthJ, RigidFactor (, , , , , , , , , , , , )
- SAP2000 form Assign > Joint > Merge Number: SAP2000 holds every value the Engine's form set: FieldCheckException: Joint Merge Number Assignments has no field MergeNumber (, , , , , , , , , , , , )
- SAP2000 form Assign > Joint > Local Axes: SAP2000 holds every value the Engine's form set: FieldCheckException: Joint Local Axes Assignments 1 - Typical has no field AngleA, AngleB, AngleC, AdvanceAxes (, , , , , , , , , , , , )
- SAP2000 form Assign > Joint > Masses (As Weight): SAP2000 holds every value the Engine's form set: FieldCheckException: Joint Added Mass By Weight Assignments has no field CoordSys, Weight1, Weight2, Weight3, WMI1, WMI2, WMI3 (, , , , , , , , , , , , )
- SAP2000 form Assign > Joint Patterns: SAP2000 holds every value the Engine's form set: FieldCheckException: Joint Pattern Assignments has no field Pattern, Value (, , , , , , , , , , , , )
- SAP2000 form Assign > Joint > Springs: SAP2000 holds every value the Engine's form set: FieldCheckException: Joint Spring Assignments 1 - Uncoupled has no field CoordSys, U1, U2, U3, R1, R2, R3 (, , , , , , , , , , , , )
- SAP2000 read the Engine's cable 1 (cable): its joints and its property: FieldCheckException: SAP2000 has no cable 1 in "Connectivity - Cable"
- SAP2000 read the Engine's tendon 1 (tendon): its joints and its property: FieldCheckException: SAP2000 has no tendon 1 in "Connectivity - Tendon"
- SAP2000 read the Engine's solid 1 (solid): its joints and its property: FieldCheckException: SAP2000 has no solid 1 in "Connectivity - Solid"
- SAP2000 read the Engine's solid 2 (solid): its joints and its property: FieldCheckException: SAP2000 has no solid 2 in "Connectivity - Solid"
- SAP2000 read the Engine's solid 3 (solid): its joints and its property: FieldCheckException: SAP2000 has no solid 3 in "Connectivity - Solid"
- SAP2000 read the Engine's solid 4 (solid): its joints and its property: FieldCheckException: SAP2000 has no solid 4 in "Connectivity - Solid"
- SAP2000 read the Engine's solid 5 (solid): its joints and its property: FieldCheckException: SAP2000 has no solid 5 in "Connectivity - Solid"
- tool draw_sap_object in SAP2000: delete the drawn cable objects: EtabsException: The program refused to delete the cable 1 (CableObj.Delete answered 1).
- tool draw_sap_object in SAP2000: delete the drawn tendon objects: EtabsException: The program refused to delete the tendon 1 (TendonObj.Delete answered 1).
- tool draw_sap_object in SAP2000: delete the drawn solid objects: EtabsException: The program refused to delete the solid 1 (SolidObj.Delete answered 1).
- tool query_joints, the supports at a level: FieldCheckException: the 9 fixed column bases at z = 0 were expected: 8
- SAP2000 opened the Modeler's added mass on a beam, a floor and a joint, and the beam's output stations: FieldCheckException: 'Frame Added Mass Assignments' has no field MassPerLen: , , , , , , , , , , , ,  | 'Area Added Mass Assignments' has no row with 0.02 (1 rows) | 'Joint Added Mass Assignments' has no field Mass1: , , , , , , , , , , , ,  | 'Frame Output Station Assignments' has no row with 7 (71...
- SAP2000 opened the Modeler's shell edge release, edge constraint (after the release) and joint panel zone: FieldCheckException: 'Area Edge Release Assignments' has no field ReleasedDOF: , , , , , , , , , , , ,  | 'Joint Panel Zone Assignments' has no field PZConnect: , , , , , , , , , , , , 
- SAP2000 opened the Modeler's frame hinges: FieldCheckException: SAP2000 has 1 hinges from the Modeler's file, 2 were written (a frame's answer: {"method":"FrameObj.GetHingeAssigns","return":0,"values":{"NumberHinges":0,"HingeNum":[0],"Prop":[null],"MyType":[0],"Behavior":[0],"Source":[null],"RD":[0]}}; its hinge tables: Frame Hinge Assigns 0...
- SAP2000 knows every table and field the Modeler writes into the .s2k: FieldCheckException: 'AREA EDGE CONSTRAINT ASSIGNMENTS' has no Edge (its fields: Area, Constrained) | no table 'FRAME HINGE ASSIGNS 00 - HINGE DISTRIBUTION TYPE' (its tables starting 'FRAME': FRAME ADDED MASS ASSIGNMENTS, FRAME AUTO MESH ASSIGNMENTS, FRAME BRIDGE OBJECT FLAGS, FRAME CURVE DATA, FRAM...
- tool define_function, the program's own Sine: ToolInputException: SAP2000's Sine has no parameter Period. values needs SineP too: nothing of a code is filled in by default. Func.FuncTH.SetSine's parameters: SineP (double), SineSteps (int), SineCycles (int), SineAmp (double). A choice is given by its number in the API; the answer reads the funct...
- tool add_seismic_load, ASCE 7-16: EtabsException: SAP2000 could not set CPM-ELFY to ASCE 7-16: AutoSeismic has no method SetASCE716 in this version. Find it with search_api.
- tool set_lateral_load, seismic ASCE 7-16: EtabsException: SAP2000 refused to give CPM-AUTO-S the seismic code ASCE 7-16 (SetASCE716_1: not in this version; SetASCE716: not in this version). In SAP2000: Define > Load Patterns, choose ASCE 7-16 as CPM-AUTO-S's Auto Lateral Load.
- tool set_lateral_load gives ASCE 7-16 its R, read back: EtabsException: SAP2000 refused to give CPM-AUTO-S the seismic code ASCE 7-16 (SetASCE716_1: not in this version; SetASCE716: not in this version). In SAP2000: Define > Load Patterns, choose ASCE 7-16 as CPM-AUTO-S's Auto Lateral Load.
- tool set_lateral_load in a SAP2000 that opened an .s2k: the change is made in a second SAP2000: FieldCheckException: Dominican Republic R-001 should be given in a second SAP2000 and read back here, with the other patterns kept: {"pattern":"CPM-AUTO-S","kind":"Seismic","code":"Dominican Republic R-001","table":"Auto Seismic - Dominican Republic R-001","set_by":"the tables \u0027Load Pattern Def...
- every SAP2000 tool was run: FieldCheckException: 1 of 78 tools were not run by the field test: set_cable_tendon_shape
- your model FLAT SLAB.SDB in SAP2000: SAP2000 opens it as it is, analyses and designs it, and every table is read: FieldCheckException: SAP2000 could not open your model: open FLAT SLAB.SDB in it: EtabsException: SAP2000 could not open the file the Modeler wrote (it answered 1).
- your model Elevated Tank.SDB in SAP2000: SAP2000 opens it as it is, analyses and designs it, and every table is read: FieldCheckException: SAP2000 could not open your model: open Elevated Tank.SDB in it: EtabsException: SAP2000 could not open the file the Modeler wrote (it answered 1).
- your model Flat Slab [name removed].sdb in SAP2000: SAP2000 opens it as it is, analyses and designs it, and every table is read: FieldCheckException: SAP2000 could not open your model: open Flat Slab [name removed].sdb in it: EtabsException: SAP2000 could not open the file the Modeler wrote (it answered 1).
- your model AISC LRFD-93 SFD Ex002.sdb in SAP2000: every model table is the same after the round trip, row by row and field by field: FieldCheckException: 10 difference(s) after putting back 7 row(s) of 5 table(s): Auto Combination Option Data 01 - General: row Steel|Yes is gone | Auto Combination Option Data 01 - General: row Steel|No was added | Frame Section Properties 01 - General: row W14X176|A992Fy50|I/Wide Flange|No|No|Yell...
- your model AISC LRFD-93 SFD Ex002.sdb in SAP2000: the Engine's analysis and design results match the program's own run of your model: FieldCheckException: no result table to compare: the program's run gave Groups 3 - Masses and Weights, Material List 1 - By Object Type, Material List 2 - By Section Property, Analysis Messages, Assembled Joint Masses, Base Reactions, Element Forces - Frames, Element Joint Forces - Frames, Element S...
- your model Example 1-029a.sdb in SAP2000: every model table is the same after the round trip, row by row and field by field: FieldCheckException: 14 difference(s) after putting back 11 row(s) of 7 table(s): Area Section Property - Time Dependent: the table is gone (1 rows) | Auto Wave 3 - Wave Characteristics - General: the table is gone (1 rows) | Frame Section Properties 01 - General: row W4X13|STEEL|I/Wide Flange|No|No...
- your model Example 1-029a.sdb in SAP2000: the Engine's analysis and design results match the program's own run of your model: FieldCheckException: no result table to compare: the program's run gave Auto Wave 3 - Wave Characteristics - General, Groups 3 - Masses and Weights, Material List 1 - By Object Type, Material List 2 - By Section Property, Analysis Messages, Assembled Joint Masses, Base Reactions, Element Forces - Fr...
- your model TS 500-2000(R2018) CFD Ex001.sdb in SAP2000: every model table is the same after the round trip, row by row and field by field: FieldCheckException: 13 difference(s) after putting back 10 row(s) of 5 table(s): Auto Combination Option Data 01 - General: row Concrete|Yes is gone | Auto Combination Option Data 01 - General: row Concrete|No was added | Auto Wave 3 - Wave Characteristics - General: the table is gone (1 rows) | Fr...
- your model TS 500-2000(R2018) CFD Ex001.sdb in SAP2000: the Engine's analysis and design results match the program's own run of your model: FieldCheckException: no result table to compare: the program's run gave Auto Wave 3 - Wave Characteristics - General, Groups 3 - Masses and Weights, Material List 1 - By Object Type, Material List 2 - By Section Property, Analysis Messages, Assembled Joint Masses, Base Reactions, Element Forces - Fr...
- your model AA 2015 AFD Ex008.sdb in SAP2000: every model table is the same after the round trip, row by row and field by field: FieldCheckException: 1 difference(s) after putting back 3 row(s) of 2 table(s): Auto Combination Option Data 01 - General: the table is gone (1 rows)
- your model AA 2015 AFD Ex008.sdb in SAP2000: the Engine's analysis and design results match the program's own run of your model: FieldCheckException: no result table to compare: the program's run gave Groups 3 - Masses and Weights, Material List 1 - By Object Type, Material List 2 - By Section Property, Analysis Messages, Assembled Joint Masses, Base Reactions, Element Forces - Frames, Element Joint Forces - Frames, Element S...

CSI ProMax's own features:

- tool read_pack_comments: not tested, and that is not allowed here (no reason that holds), so it counts as failed: the pack it would read was not written (see export_pack above) (a step may be left out only when the program or its licence is not on this PC; anything else is tested another way)

## Not tested

This PC and the install:

- without the AI chat: this window started no chat and no Claude Code: [this PC is set up without it] the AI chat is on in this window; a window without it (install-no-ai.ps1, or Turn the AI chat off) checks this
- the Modeler opens from its shortcut with its model view inside, and a second double-click is answered: [your own model and your own open windows are never changed, analysed or closed by the test] a Modeler is open on this PC, so the test cannot start its own. Close it and run the test again.

SAP2000 on a scratch model (a second SAP2000 window):

- the review pack of the scratch model is written: [left out of a rerun of what failed (--no-pack); the full run tests it] left out of this rerun of what failed (--no-pack): the review pack is tested again in the full run
- the Viewer and the review pack watcher on the scratch SAP2000 model: [left out of a rerun of what failed (--no-pack); the full run tests it] left out of this rerun of what failed (--no-pack): the review pack is tested again in the full run
- a large model in SAP2000: its results are read, the pack written and SAP2000 closed within 6 minutes: [left out of a rerun of what failed (--no-pack); the full run tests it] left out of this rerun of what failed (--no-pack): the review pack is tested again in the full run
- the Run form's SAP2000 version picker: [the program is not on this PC, or no program is behind this run] a second version of SAP2000 was not found on this PC (only SAP2000 24 (24.0.0) is installed), so Run has nothing to pick from

CSI ProMax's own features:

- the panel's CDT SDK theme loaded: [this run has no CSI ProMax window (Help > Field test in the window covers it)] this run has no CSI ProMax window, and the theme belongs to a window's thread (Help > Field test in the window checks it)
- tool export_pack: [left out of a rerun of what failed (--no-pack); the full run tests it] left out of this rerun of what failed (--no-pack): the review pack is tested again in the full run
- tool export_pack with no folder saves beside the model: [left out of a rerun of what failed (--no-pack); the full run tests it] left out of this rerun of what failed (--no-pack): the review pack is tested again in the full run
- the team library on GitHub: sign in, write, read back and remove a test file: [this PC is set up without it] there is no GitHub sign-in on this PC, so the team library can't be reached. Ask the chat "sign in to the team library" (Git's own GitHub sign-in opens once), or sign in with GitHub CLI (gh auth login).
- tool capture_view_image: [the program is not on this PC, or no program is behind this run] it takes a picture of the program's window, and this window was not opened from a CSI program
- tool chat_questions lists: [this run has no CSI ProMax window (Help > Field test in the window covers it)] this run has no CSI ProMax window, so there is no chat to list from (chat_questions works only in the chat inside SAP2000: there the Questions tab shows the questions to the user.); Help > Field test in the window checks it

The open model (reading only):

- SAP2000 results: [your own model and your own open windows are never changed, analysed or closed by the test] the model has not been analysed

## Reference data (needed things, not bugs)

The test gathered these from each program by itself, so nobody has to export them by hand. They are in the zip under files/Reference data. Nothing here is a test result.

SAP2000:

- the program, its version and its files: program.txt
- every table with its fields: tables.csv (1562 tables), table fields.csv (the fields of 1561; 1 gave none)
- the Verification examples the program came with: verification files.csv (425 files listed), 0 of 0 text model files and 0 slab and punching example models copied into Verification (0 KB)
- the program's material and section libraries (Property Libraries): 42 files listed in property library files.csv, 36 copied (15197 KB) into Property Libraries
- every table of the scratch model that has data: tables/*.csv (128 of 128 tables with data)
- the status of every load case after the analysis: case status.csv (32 cases)
- the program's own text copy of the scratch model: the save answered 0; text copies beside the scratch model: cpm-field-test-ef97e9.$2k
- the program's own model file, its text export and its tables export, for CSI ProMax's own file reader (program-files): program-files\SAP2000-24.0.0: SAP2000 24.0.0: header "SAP2000" / "24.0.0" / "24.01", 885 KB of model data, no section table, a picture, written back by CSI ProMax: the same model data; cpm-field-test-ef97e9.sdb (53 KB, the save answered 0), cpm-field-test-ef97e9.$2k (the copy the program writes beside its file), text export: not made (SAP2000's API file types cannot be listed here, or none is of this kind), tables export: not made (SAP2000's API file types cannot be listed here, or none is of this kind); files converted into SAP2000 24.0.0 by CSI ProMax's writer: none opened yet (no converter yet)
- the scratch model's file written by CSI ProMax's own writer, opened in the program and exported (program-files\...\writer): original opened (answered 0), A text export: not made (SAP2000's API file types cannot be listed here, or none is of this kind); written by CSI ProMax (52 KB, not byte for byte the same); opened by SAP2000 (answered 0), W text export: not made (SAP2000's API file types cannot be listed here, or none is of this kind)
- the scratch model saved after each one change to a table or an object, with its text export (program-files\...\edits): program-files\SAP2000-24.0.0\edits: 83 saves of 83 (26.0 minutes), see index.md
- the model files in Documents\CSI ProMax\Field samples, opened as copies, exported and taken through the writer (program-files\...\samples): none: put model files in %USERPROFILE%\<OneDrive folder>\Documents\CSI ProMax\Field samples for the test to open and export them
- the files of the scratch folder: scratch folder files.csv (628 files)
- what the program holds of the Modeler's file: what the program holds.csv
- the calls the program's API has: api calls.txt (151 interfaces)
- SAP2000's own values for an area edge release and a joint panel zone: sap2000 edge release and panel zone.csv (AreaObj.SetEdgeRelease: EtabsException SAP2000 could not AreaObj.SetEdgeRelease: The program's cAreaObj has no SetEdgeRelease that takes these 4 values.; PointObj.SetPanelZone: 0)
- whether the program imports the Modeler's files that carry the model after END TABLE DATA: with model lines.s2k: OpenFile answered 0; frames 13, areas 2, points 12 | without model lines.s2k: OpenFile answered 0; frames 13, areas 2, points 12 | the Modeler's model: 13 frames, 2 areas
- the program's own forms, pictured beside the Engine's (Modeler window\Form pictures\Engine forms side by side.html): not gathered: the Engine's forms were not pictured in this run (only a full run pictures them)
- the program's own save of a small generic model, for the Engine's new models (New model files): not put there: the Engine does not read cpm-field-test new model base.SDB whole: This file cannot be changed without the program yet: section 1 A list at byte 101,399 says it holds 1313817359 items; its layout is not right.
- the program's defaults, from a new blank model: blank model/tables/*.csv (36 of 36 tables with data)

## Check by hand

No test can do these for you. Please try each one and write in your message which did not work:

- Tools > CSI ProMax is in the menu of each CSI program (ETABS, SAP2000, SAFE), and opens this window on that program's model.
- A message in the chat gets an answer from Claude Code.
- A question the chat asks shows in its Questions tab, and your answer reaches the chat.
- Help > Report a bug: the picture of the screen is in the report.
- The review pack opens in its viewer page (the .html beside the .cpmx) in your browser.
- CSI ProMax > Check for updates finds the newest version.

## Plug-in lists of the CSI programs

### ETABS 20\ETABS.ini

```ini
[PlugIn]
 NumberPlugIns=1
 PlugInName=CsiProMaxPlugin
 PlugInMenuText=CSI ProMax
 PlugInPath=%USERPROFILE%\<OneDrive folder>\Documents\CSI ProMax\CsiProMaxPlugin.dll
```

### SAFE 20\SAFE.ini

```ini
[PlugIn]
 NumberPlugIns=1
 PlugInName=CsiProMaxSafePlugin
 PlugInMenuText=CSI ProMax
 PlugInPath=%USERPROFILE%\<OneDrive folder>\Documents\CSI ProMax\CsiProMaxSafePlugin.dll
```

### SAP2000 24\SAP2000v24.ini

```ini
[PlugIn]
 NumberPlugIns=1
 PlugInName=CsiProMaxSapPlugin
 PlugInMenuText=CSI ProMax
 PlugInPath=%USERPROFILE%\<OneDrive folder>\Documents\CSI ProMax\CsiProMaxSapPlugin.dll
```

## Every check

Each part of the test, in the order it ran. Each check has what it found, or why it failed.

## This PC and the install

### ok: CSI ProMax's version, and what started it

```json
{"version":"0.4.115","folder":"F:\\TCC\\CSI ProMax tests\\branch-build\\src\\CsiProMax.Assistant\\bin\\Release\\net8.0\\","windows":"Microsoft Windows NT 10.0.26300.0","dotnet":"8.0.34","started_with":"%USERPROFILE%\\AppData\\Local\\dotnet-sdk8\\dotnet.exe","opened_from":"on its own, not from a program's Tools menu"}
```

### ok: the plug-in files are beside CsiProMax.dll

```json
CsiProMaxPlugin.dll, CsiProMaxSafePlugin.dll, CsiProMaxSapPlugin.dll are there
```

### ok: every part of CSI ProMax on this PC is one version (window, plug-ins, Modeler, Viewer, shortcuts)

```json
installed CsiProMax.dll 0.4.115, installed CsiProMaxPlugin.dll 0.4.115, installed CsiProMaxSafePlugin.dll 0.4.115, installed CsiProMaxSapPlugin.dll 0.4.115 (this run is a copy unpacked to try a version, and is not compared)
```

### ok: the Update bar at the top of the window: there exactly while a newer version is known, and it names it

```json
no window is open in this run, so only the bar's text was checked: this is the newest version known, no bar
```

### ok: ETABS on this PC

```json
{"api_file":"C:\\Program Files\\Computers and Structures\\ETABS 20\\ETABSv1.dll","file_version":"1.19.0.0","product":"ETABS API v1"}
```

### ok: SAP2000 on this PC

```json
{"api_file":"C:\\Program Files\\Computers and Structures\\SAP2000 24\\SAP2000v1.dll","file_version":"1.21.0.0","product":"SAP2000 API v1"}
```

### ok: SAFE on this PC

```json
{"api_file":"C:\\Program Files\\Computers and Structures\\SAFE 20\\SAFEv1.dll","file_version":"1.20.0.0","product":"SAFE API v1"}
```

### ok: Tools > CSI ProMax in ETABS 20

```json
ETABS 20: CSI ProMax is in the Tools menu.
```

### ok: Tools > CSI ProMax in SAFE 20

```json
SAFE 20: CSI ProMax is in the Tools menu.
```

### ok: Tools > CSI ProMax in SAP2000 24

```json
SAP2000 24: CSI ProMax is in the Tools menu.
```

### ok: ETABS 20 can create the CSI ProMax plug-in (what Tools > CSI ProMax does)

```json
created, on .NET Framework
```

### ok: SAFE 20 can create the CSI ProMax plug-in (what Tools > CSI ProMax does)

```json
created, on .NET Framework
```

### ok: SAP2000 24 can create the CSI ProMax plug-in (what Tools > CSI ProMax does)

```json
created, on .NET Framework
```

### ok: the plug-in check's own report

```json
CSI ProMax check, 2026-12-15 11:29

This PC
  Windows: Microsoft Windows NT 10.0.26300.0, PowerShell 5.1.26100.10248 (FullLanguage)
  .NET Framework: 4.8.1 (release 534296)
  .NET 8 Desktop Runtime (the CSI ProMax window needs it): 8.0.8 in C:\Program Files\dotnet; 8.0.34 in %USERPROFILE%\AppData\Local\Microsoft\dotnet

ETABS 20
  Program: C:\Program Files\Computers and Structures\ETABS 20, version 20.0.0.2760
  Its API file: ETABSv1, Version=1.0.0.0, Culture=neutral, PublicKeyToken=453d728ef24c6f5e
  It runs on: .NET Framework (the plug-in must load there; .NET 8 is only for the CSI ProMax window)
  Settings file: %USERPROFILE%\AppData\Local\Computers and Structures\ETABS 20\ETABS.ini
    [PlugIn]
     NumberPlugIns=1
     PlugInName=CsiProMaxPlugin
     PlugInMenuText=CSI ProMax
     PlugInPath=%USERPROFILE%\<OneDrive folder>\Documents\CSI ProMax\CsiProMaxPlugin.dll
  File: %USERPROFILE%\<OneDrive folder>\Documents\CSI ProMax\CsiProMaxPlugin.dll
    29184 bytes, on OneDrive, attributes: Archive, ReparsePoint
    CSI ProMax beside it: CsiProMax.dll 0.4.115+793ed76aae852638bb54a82dfe4a9c907cb899c7
    Note: the file is in a OneDrive folder. OneDrive can make it online-only later, and then the program cannot load it.
  Tried on .NET Framework 4.0.30319.42000: the plug-in was created, against the program's own API file. Its Main takes ETABSv1.cSapModel and ETABSv1.cPluginCallback.
  OK: this program can open CSI ProMax from its Tools menu.

SAFE 20
  Program: C:\Program Files\Computers and Structures\SAFE 20, version 20.1.0.1877
  Its API file: SAFEv1, Version=1.0.0.0, Culture=neutral, PublicKeyToken=453d728ef24c6f5e
  It runs on: .NET Framework (the plug-in must load there; .NET 8 is only for the CSI ProMax window)
  Settings file: %USERPROFILE%\AppData\Local\Computers and Structures\SAFE 20\SAFE.ini
    [PlugIn]
     NumberPlugIns=1
     PlugInName=CsiProMaxSafePlugin
     PlugInMenuText=CSI ProMax
     PlugInPath=%USERPROFILE%\<OneDrive folder>\Documents\CSI ProMax\CsiProMaxSafePlugin.dll
  File: %USERPROFILE%\<OneDrive folder>\Documents\CSI ProMax\CsiProMaxSafePlugin.dll
    29696 bytes, on OneDrive, attributes: Archive, ReparsePoint
    CSI ProMax beside it: CsiProMax.dll 0.4.115+793ed76aae852638bb54a82dfe4a9c907cb899c7
    Note: the file is in a OneDrive folder. OneDrive can make it online-only later, and then the program cannot load it.
  Tried on .NET Framework 4.0.30319.42000: the plug-in was created, against the program's own API file. Its Main takes SAFEv1.cSapModel and SAFEv1.cPluginCallback.
  OK: this program can open CSI ProMax from its Tools menu.

SAP2000 24
  Program: C:\Program Files\Computers and Structures\SAP2000 24, version 24.0.0.1862
  Its API file: SAP2000v1, Version=1.0.0.0, Culture=neutral, PublicKeyToken=453d728ef24c6f5e
  It runs on: .NET Framework (the plug-in must load there; .NET 8 is only for the CSI ProMax window)
  Settings file: %USERPROFILE%\AppData\Local\Computers and Structures\SAP2000 24\SAP2000v24.ini
    [PlugIn]
     NumberPlugIns=1
     PlugInName=CsiProMaxSapPlugin
     PlugInMenuText=CSI ProMax
     PlugInPath=%USERPROFILE%\<OneDrive folder>\Documents\CSI ProMax\CsiProMaxSapPlugin.dll
  File: %USERPROFILE%\<OneDrive folder>\Documents\CSI ProMax\CsiProMaxSapPlugin.dll
    29696 bytes, on OneDrive, attributes: Archive, ReparsePoint
    CSI ProMax beside it: CsiProMax.dll 0.4.115+793ed76aae852638bb54a82dfe4a9c907cb899c7
    Note: the file is in a OneDrive folder. OneDrive can make it online-only later, and then the program cannot load it.
  Tried on .NET Framework 4.0.30319.42000: the plug-in was created, against the program's own API file. Its Main takes SAP2000v1.cSapModel and SAP2000v1.cPluginCallback.
  OK: this program can open CSI ProMax from its Tools menu.

Result: nothing wrong was found.
Please send this whole text to the person who gave you CSI ProMax.
```

### ok: plug-in list ETABS 20\ETABS.ini

```json
ETABS lists CSI ProMax: %USERPROFILE%\<OneDrive folder>\Documents\CSI ProMax\CsiProMaxPlugin.dll
```

### ok: plug-in list SAFE 20\SAFE.ini

```json
SAFE lists CSI ProMax: %USERPROFILE%\<OneDrive folder>\Documents\CSI ProMax\CsiProMaxSafePlugin.dll
```

### ok: plug-in list SAP2000 24\SAP2000v24.ini

```json
SAP2000 lists CSI ProMax: %USERPROFILE%\<OneDrive folder>\Documents\CSI ProMax\CsiProMaxSapPlugin.dll
```

### ok: the folders CSI ProMax writes to take files

```json
["%USERPROFILE%\\<OneDrive folder>\\Documents\\CSI ProMax\\Bugs\\Field tests","%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942","%USERPROFILE%\\AppData\\Roaming\\CsiProMax","%USERPROFILE%\\AppData\\Local\\CsiProMax"]
```

### ok: the licence on this PC

```json
{"kind":"Licensed","pc_code":"SPM-CYPY-E8Q8-RTD6","ends":"2027-11-25"}
```

### ok: Claude Code on this PC

```json
{"path":"%USERPROFILE%\\AppData\\Roaming\\npm\\claude.cmd","version":"2.1.325","also_tried":""}
```

### ok: Claude Code is signed in (2 s)

```json
signed in (claude.ai)
```

### ok: the AI chat on this PC: on or off

```json
{"this_window":"on","saved_for_this_pc":"on","started_with_no_ai":false,"file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\ai.txt","how_to_switch":"the CSI ProMax menu: Turn the AI chat on/off (or install with install-no-ai.ps1)"}
```

### ok: the install choice is read the same way by every version

```json
off, no, false and 0 turn the chat off; on, anything else or no file keep it on
```

### ok: without the AI chat: the 3D view's page has no Chat tab

```json
the Chat tab stays hidden; Draw, Assign, Define and Edit are there as with the chat
```

### ok: with the AI chat: the 3D view's page has the Chat tab

```json
the page shows the window's own conversation in its Chat tab
```

### ok: without the AI chat: the Engine's Run, forms and results are there, as with the chat

```json
Run, Run and Design, results from a pack and the forms are on the page without the chat; the Run answers (idle)
```

### ok: without the AI chat: the chat address of the 3D view says the chat is off

```json
answers {"off":true}, and the page hides its tab; nothing was sent
```

### ok: without the AI chat: the window offers modelling, the 3D view, review packs and the Viewer

```json
Modeler: Open the 3D view and model by hand, Open the models folder, Open the Viewer (a pack someone sent), Turn the AI chat on. Beside the program: Open the 3D view of this model, Make a review pack of this model, Open the Modeler (no SAP2000 needed), Open the Viewer (a pack someone sent), Turn the AI chat on
```

### not tested: without the AI chat: this window started no chat and no Claude Code

```
skipped: the AI chat is on in this window; a window without it (install-no-ai.ps1, or Turn the AI chat off) checks this
```

### ok: the 3D view and the Viewer keep to their own window: only CSI ProMax's page loads in it

```json
the window loads only its own page; other links open in the browser
```

### ok: the Modeler, the 3D view and the Viewer are named as CSI ProMax windows

```json
CSI ProMax Engine; CSI ProMax: 3D view beside SAP2000; CSI ProMax Engine
```

### ok: the CSI ProMax Engine shortcut starts the one program (Modeler and Viewer in one window), not a page in the browser

```json
dotnet "F:\TCC\CSI ProMax tests\branch-build\src\CsiProMax.Assistant\bin\Release\net8.0\CsiProMax.dll" --modeler
```

### ok: a review pack given to the Viewer opens with the pack inside (3 s)

```json
the pack opens at once, with nothing to pick
```

### ok: every close (X) button of the 3D view and the Viewer closes its panel

```json
closes: explorer, side, chat
```

### ok: this PC can draw CSI ProMax's own windows (WebView2 Runtime)

```json
WebView2 Runtime 158.0.4370.61: the Modeler and the Viewer open in their own windows
```

### ok: the Modeler knows which copy holds its window, even after a process id is reused

```json
a start that gets no answer finds the copy holding the Modeler, and ends it only when it has no window
```

### ok: the Modeler shortcut names a CSI ProMax that is on this PC

```json
Desktop: C:\Program Files\dotnet\dotnet.exe "%USERPROFILE%\<OneDrive folder>\Documents\CSI ProMax\CsiProMax.dll" --modeler; CSI ProMax: C:\Program Files\dotnet\dotnet.exe "%USERPROFILE%\<OneDrive folder>\Documents\CSI ProMax\CsiProMax.dll" --modeler
```

### not tested: the Modeler opens from its shortcut with its model view inside, and a second double-click is answered

```
skipped: a Modeler is open on this PC, so the test cannot start its own. Close it and run the test again.
```

### ok: the CSI ProMax window opens with the AI chat (12 s)

```json
'CSI ProMax 0.4.115' opened, drew and wrote no error; closed again
```

### ok: the CSI ProMax window opens without the AI chat (11 s)

```json
'CSI ProMax 0.4.115' opened, drew and wrote no error; closed again
```

### ok: the Viewer opens in a CSI ProMax window of its own (not the browser) (10 s)

```json
'CSI ProMax Engine' opened, drew and wrote no error; closed again
```

### ok: Tools > CSI ProMax is still in each program after the test

```json
unchanged: ETABS 20, SAFE 20, SAP2000 24
```

## Chat: defaults, autopilot and phone

### ok: the crew's names by default: coordinator Pitso, workers Ali, Carmen, Carla and Dieng

```json
on this PC: coordinator Pitso, workers Ali, Carmen, Carla, Dieng (Settings > Chat > Names of the crew)
```

### ok: a new chat is a Simple chat by default; With coordinator when picked

```json
on this PC new chats start as Simple chat (the default)
```

### ok: autopilot: the run's states, its stop words and its answers for the user

```json
planning, approval, running, paused, done and stopped; stop words; changes and program dialogs answered while away; stuck answers
```

### ok: autopilot: its settings on this PC

```json
pauses at 90% of the 5-hour limit and after 25% of the week; a job pauses at 15%; phone questions wait 10 min; progress to the phone every 60 min; carries on by itself when the weekly limit resets
```

### ok: phone: a Simple chat answers the phone in its own voice, and says it is still on a long task

```json
the answer goes back to the phone from Pitso; every 5 min of a long task the phone hears it is still on it
```

### ok: phone: a change that needs an OK asks on the phone (Allow / Don't allow), never a dialog nobody sees

```json
asked once per call, made only after Allow (once), never after Don't allow; at the PC the dialog asks as before. Nothing was sent to the phone.
```

### ok: phone: on this PC

```json
no phone connected (Chat > Phone: connect)
```

## The Modeler (no CSI program needed)

### ok: tool new_model

```json
{"title":"CPM field test","program":"ETABS","file":"","stories":3,"grids":6,"frames":63,"null_lines":0,"areas":12,"openings":0,"frame_sections":8,"slab_and_wall_sections":6}
```

### ok: tool get_model_context

```json
{"file":"","program":"CSI ProMax Modeler","version":"Modeler (no ETABS)","units":{"force":"kN","length":"m","temperature":"C"},"locked":false,"stories":[{"name":"Base","elevation":0,"height":0},{"name":"Story1","elevation":3.2,"height":3.2},{"name":"Story2","elevation":6.4,"height":3.2},{"name":"Story3","elevation":9.6,"height":3.2}],"counts":{"columns":27,"beams":36,"braces":0,"floors":12,"walls":0},"frame_sections":["SteelCol","SteelBm","ConcCol","ConcBm","ConcCol1","ConcBm1","C500x500","B300x600"],"slab_and_wall_sections":["Slab1","Plank1","Drop1","Deck1","Wall1","S200"],"materials":["S355","C30/37","DefaultRebar_500"],"load_patterns":[{"name":"Dead","type":"Dead","self_weight":1},{"name":"Live","type":"Live","self_weight":0}],"load_cases":["Modal","Dead","Live"],"combinations":[],"selected":[],"selected_count":0}
```

### ok: tool set_detailing_rules

```json
{"done":"beam: set"}
```

### ok: tool detailing_rules

```json
{"rules":{"beam":{"main":{"curt":"rules","checkDev":true},"long":{"maxSp":0.2}}}}
```

### ok: tool set_detailing_rules

```json
{"done":"beam: ETABS's defaults"}
```

### ok: tool detailing_rules

```json
{"rules":{}}
```

### ok: tool add_concrete

```json
{"added":"CPM-C35"}
```

### ok: tool add_concrete says no to a name that is taken

```json
refused as it should: There is already a material named 'CPM-C35'.
```

### ok: tool add_section CPM-C400

```json
{"added":"CPM-C400","kind":"column","material":"CPM-C35"}
```

### ok: tool add_section CPM-B250x500

```json
{"added":"CPM-B250x500","kind":"beam","material":"CPM-C35"}
```

### ok: tool add_section CPM-S180

```json
{"added":"CPM-S180","kind":"slab","material":"CPM-C35"}
```

### ok: tool add_section CPM-W200

```json
{"added":"CPM-W200","kind":"wall","material":"CPM-C35"}
```

### ok: tool add_section says no to a material that is not there

```json
refused as it should: There is no material 'no such material'. The model has: S355, C30/37, DefaultRebar_500, CPM-C35.
```

### ok: tool add_stories

```json
{"added":1,"stories":["Base at 0","Story1 at 3.2","Story2 at 6.4","Story3 at 9.6","CPM-Roof at 12.6"]}
```

### ok: tool add_grids

```json
{"added":2,"grids":8}
```

### ok: tool add_columns

```json
{"added":4,"what":"columns","names":["C1@CPM-Roof","C4@CPM-Roof","C5@CPM-Roof","C2@CPM-Roof"]}
```

### ok: tool add_beams

```json
{"added":4,"what":"beams","names":["B1@CPM-Roof","B9@CPM-Roof","B3@CPM-Roof","B7@CPM-Roof"]}
```

### ok: tool add_slabs

```json
{"added":1,"what":"slabs","names":["F1@CPM-Roof"]}
```

### ok: tool add_walls

```json
{"added":1,"what":"walls","names":["W1@Story1"]}
```

### ok: tool add_columns says no to a story that is not there

```json
refused as it should: No story named No such story. The stories are: Story1, Story2, Story3, CPM-Roof.
```

### ok: tool add_beams says no to a section that is not there

```json
refused as it should: There is no frame section 'No such section'. The model has: SteelCol, SteelBm, ConcCol, ConcBm, ConcCol1, ConcBm1, C500x500, B300x600, CPM-C400, CPM-B250x500.
```

### ok: tool set_section on frames

```json
{"done":4,"failed":[]}
```

### ok: tool set_section on areas

```json
{"done":1,"failed":[]}
```

### ok: tool set_supports pinned at the base

```json
{"done":9,"failed":[]}
```

### ok: tool set_supports fixed at the base

```json
{"done":9,"failed":[]}
```

### ok: tool set_supports on a named point

```json
{"done":1,"failed":[]}
```

### ok: tool set_supports free

```json
{"done":1,"failed":[]}
```

### ok: tool add_load_pattern

```json
{"added":"CPM-SDL"}
```

### ok: tool add_load_pattern says no to a name that is taken

```json
refused as it should: The load pattern 'CPM-SDL' is already there.
```

### ok: tool set_loads

```json
{"done":5,"failed":[]}
```

### ok: tool set_loads adds to the load there

```json
{"done":1,"failed":[]}
```

### ok: tool set_loads says no to a pattern that is not there

```json
refused as it should: There is no load pattern 'No such pattern'. The model has: Dead, Live, CPM-SDL.
```

### ok: tool add_combination

```json
{"added":"CPM-ULS","cases":3}
```

### ok: tool add_combination says no to a case that is not there

```json
refused as it should: No load case named No such case. The model has: Modal, Dead, Live, CPM-SDL.
```

### ok: tool query_objects by kind, counts only

```json
{"count":31,"by_section":{"C500x500":27,"CPM-C400":4},"objects":[]}
```

### ok: tool query_objects by story

```json
{"count":4,"by_section":{"CPM-B250x500":4},"objects":[{"name":"B1@CPM-Roof","kind":"beam","section":"CPM-B250x500","story":"CPM-Roof","length":6,"from":[0,0,12.6],"to":[6,0,12.6]},{"name":"B9@CPM-Roof","kind":"beam","section":"CPM-B250x500","story":"CPM-Roof","length":5,"from":[6,0,12.6],"to":[6,5,12.6]},{"name":"B3@CPM-Roof","kind":"beam","section":"CPM-B250x500","story":"CPM-Roof","length":6,"from":[0,5,12.6],"to":[6,5,12.6]},{"name":"B7@CPM-Roof","kind":"beam","section":"CPM-B250x500","story":"CPM-Roof","length":5,"from":[0,0,12.6],"to":[0,5,12.6]}]}
```

### ok: tool query_objects by section

```json
{"count":4,"by_section":{"CPM-C400":4},"objects":[{"name":"C1@CPM-Roof","kind":"column","section":"CPM-C400","story":"CPM-Roof","length":3,"from":[0,0,9.6],"to":[0,0,12.6]},{"name":"C4@CPM-Roof","kind":"column","section":"CPM-C400","story":"CPM-Roof","length":3,"from":[6,0,9.6],"to":[6,0,12.6]},{"name":"C5@CPM-Roof","kind":"column","section":"CPM-C400","story":"CPM-Roof","length":3,"from":[6,5,9.6],"to":[6,5,12.6]},{"name":"C2@CPM-Roof","kind":"column","section":"CPM-C400","story":"CPM-Roof","length":3,"from":[0,5,9.6],"to":[0,5,12.6]}]}
```

### ok: tool query_objects by name, every field

```json
{"count":3,"by_section":{"CPM-C400":2,"CPM-W200":1},"objects":[{"name":"C1@CPM-Roof","kind":"column","section":"CPM-C400","story":"CPM-Roof","length":3,"from":[0,0,9.6],"to":[0,0,12.6]},{"name":"C4@CPM-Roof","kind":"column","section":"CPM-C400","story":"CPM-Roof","length":3,"from":[6,0,9.6],"to":[6,0,12.6]},{"name":"W1@Story1","kind":"wall","section":"CPM-W200","corners":[[12,5,0],[12,0,0],[12,0,3.2],[12,5,3.2]]}]}
```

### ok: tool select_objects

```json
{"selected":3,"failed":[]}
```

### ok: tool select_objects keeps the selection

```json
{"selected":1,"failed":[]}
```

### ok: tool query_objects, the selection only

```json
{"count":4,"by_section":{"CPM-C400":2,"CPM-B250x500":1,"Slab1":1},"objects":[{"name":"C1@CPM-Roof","kind":"column","section":"CPM-C400","story":"CPM-Roof","length":3,"from":[0,0,9.6],"to":[0,0,12.6]},{"name":"C4@CPM-Roof","kind":"column","section":"CPM-C400","story":"CPM-Roof","length":3,"from":[6,0,9.6],"to":[6,0,12.6]},{"name":"B1@CPM-Roof","kind":"beam","section":"CPM-B250x500","story":"CPM-Roof","length":6,"from":[0,0,12.6],"to":[6,0,12.6]},{"name":"F1@CPM-Roof","kind":"floor","section":"Slab1","corners":[[0,0,12.6],[6,0,12.6],[6,5,12.6],[0,5,12.6]]}]}
```

### ok: tool select_objects reports a name that is not there

```json
{"selected":0,"failed":["no such frame: There is no frame named no such frame."]}
```

### ok: tool list_tables

```json
{"count":8,"tables":["Story Definitions","Grid Definitions","Frame Assignments - Section Properties","Area Assignments - Section Properties","Model Checks","Quantities","Frame Loads - Distributed","Shell Loads - Uniform"]}
```

### ok: tool list_tables with a search

```json
{"count":1,"tables":["Story Definitions"]}
```

### ok: tool read_table Story Definitions

```json
{"table":"Story Definitions","fields":["Story","Height","Elevation"],"row_count":5,"rows":[["CPM-Roof","3","12.6"],["Story3","3.2","9.6"],["Story2","3.2","6.4"],["Story1","3.2","3.2"],["Base","0","0"]]}
```

### ok: tool read_table Grid Definitions

```json
{"table":"Grid Definitions","fields":["Label","Direction","Coordinate"],"row_count":8,"rows":[["A","X","0"],["B","X","6"],["C","X","12"],["1","Y","0"],["2","Y","5"]],"note":"Rows 1 to 5 of 8. Pass offset=5 for the next ones."}
```

### ok: tool read_table Frame Assignments - Section Properties

```json
{"table":"Frame Assignments - Section Properties","fields":["Story","UniqueName","Kind","Section Property","Length"],"row_count":71,"rows":[["Story1","C1@Story1","Column","C500x500","3.2"],["Story1","C2@Story1","Column","C500x500","3.2"],["Story1","C3@Story1","Column","C500x500","3.2"],["Story1","C4@Story1","Column","C500x500","3.2"],["Story1","C5@Story1","Column","C500x500","3.2"]],"note":"Rows 1 to 5 of 71. Pass offset=5 for the next ones."}
```

### ok: tool read_table Area Assignments - Section Properties

```json
{"table":"Area Assignments - Section Properties","fields":["Story","UniqueName","Kind","Section Property","Area"],"row_count":14,"rows":[["Story1","F1@Story1","Floor","S200","30"],["Story1","F2@Story1","Floor","S200","30"],["Story1","F3@Story1","Floor","S200","30"],["Story1","F4@Story1","Floor","S200","30"],["Story2","F1@Story2","Floor","S200","30"]],"note":"Rows 1 to 5 of 14. Pass offset=5 for the next ones."}
```

### ok: tool read_table Model Checks

```json
{"table":"Model Checks","fields":["Severity","Check","Message","Object","Story"],"row_count":0,"rows":[],"note":"The table is empty. Result tables need a finished analysis and a load case or combination chosen."}
```

### ok: tool read_table Quantities

```json
{"table":"Quantities","fields":["Kind","Section","Material","Count","Length","Area","Volume"],"row_count":7,"rows":[["Column","C500x500","C30/37","27","86.4","0","21.6"],["Column","CPM-C400","CPM-C35","4","12","0","1.92"],["Beam","B300x600","C30/37","36","198","0","35.64"],["Beam","CPM-B250x500","CPM-C35","4","22","0","2.75"],["Floor","S200","C30/37","12","0","360","72"]],"note":"Rows 1 to 5 of 7. Pass offset=5 for the next ones."}
```

### ok: tool read_table Frame Loads - Distributed

```json
{"table":"Frame Loads - Distributed","fields":["Story","Label","UniqueName","LoadPattern","LoadType","Direction","DistType","RelDistA","RelDistB","FOverLA","FOverLB"],"row_count":5,"rows":[["CPM-Roof","B1","B1@CPM-Roof","CPM-SDL","Force","Gravity","RelDist","0","1","4","4"],["CPM-Roof","B9","B9@CPM-Roof","CPM-SDL","Force","Gravity","RelDist","0","1","4","4"],["CPM-Roof","B3","B3@CPM-Roof","CPM-SDL","Force","Gravity","RelDist","0","1","4","4"],["CPM-Roof","B7","B7@CPM-Roof","CPM-SDL","Force","Gravity","RelDist","0","1","4","4"],["CPM-Roof","B1","B1@CPM-Roof","CPM-SDL","Force","Gravity","RelDist","0","1","1.5","1.5"]]}
```

### ok: tool read_table Frame Loads - Point

```json
{"table":"Frame Loads - Point","fields":["Story","Label","UniqueName","LoadPattern","LoadType","Direction","RelDist","Force"],"row_count":0,"rows":[],"note":"The table is empty. Result tables need a finished analysis and a load case or combination chosen."}
```

### ok: tool read_table Frame Loads - Temperature

```json
{"table":"Frame Loads - Temperature","fields":["Story","Label","UniqueName","LoadPattern","Type","Temperature","TempGradient"],"row_count":0,"rows":[],"note":"The table is empty. Result tables need a finished analysis and a load case or combination chosen."}
```

### ok: tool read_table Shell Loads - Uniform

```json
{"table":"Shell Loads - Uniform","fields":["Story","Label","UniqueName","LoadPattern","Direction","Load"],"row_count":25,"rows":[["Story1","F1","F1@Story1","Dead","Gravity","2"],["Story1","F1","F1@Story1","Live","Gravity","3"],["Story1","F2","F2@Story1","Dead","Gravity","2"],["Story1","F2","F2@Story1","Live","Gravity","3"],["Story1","F3","F3@Story1","Dead","Gravity","2"]],"note":"Rows 1 to 5 of 25. Pass offset=5 for the next ones."}
```

### ok: tool read_table Shell Loads - Temperature

```json
{"table":"Shell Loads - Temperature","fields":["Story","Label","UniqueName","LoadPattern","Type","Temperature","TempGradient"],"row_count":0,"rows":[],"note":"The table is empty. Result tables need a finished analysis and a load case or combination chosen."}
```

### ok: tool read_table Joint Loads - Force

```json
{"table":"Joint Loads - Force","fields":["Story","Label","UniqueName","LoadPattern","FX","FY","FZ","MX","MY","MZ"],"row_count":0,"rows":[],"note":"The table is empty. Result tables need a finished analysis and a load case or combination chosen."}
```

### ok: tool read_table Joint Loads - Temperature

```json
{"table":"Joint Loads - Temperature","fields":["Story","Label","UniqueName","LoadPattern","Temperature"],"row_count":0,"rows":[],"note":"The table is empty. Result tables need a finished analysis and a load case or combination chosen."}
```

### ok: tool read_table with where, fields, offset and limit

```json
{"table":"Frame Assignments - Section Properties","fields":["UniqueName","Section Property"],"row_count":8,"rows":[["C4@CPM-Roof","CPM-C400"],["C5@CPM-Roof","CPM-C400"]],"note":"Rows 2 to 3 of 8. Pass offset=3 for the next ones."}
```

### ok: tool read_table says no to a table that is not there

```json
refused as it should: There is no table 'Story Drift'. Find it with list_tables.
```

### ok: tool model_definitions

```json
{"units":{"force":"KN","length":"M"},"base":{"name":"Base","elevation":0},"stories":[{"name":"Story1","height":3.2,"elevation":3.2,"master":false,"similar_to":null,"splice":false,"splice_height":0,"color":null},{"name":"Story2","height":3.2,"elevation":6.4,"master":false,"similar_to":null,"splice":false,"splice_height":0,"color":null},{"name":"Story3","height":3.2,"elevation":9.600000000000001,"master":false,"similar_to":null,"splice":false,"splice_height":0,"color":null},{"name":"CPM-Roof","height":3,"elevation":12.600000000000001,"master":false,"similar_to":null,"splice":false,"splice_height":0,"color":null}],"grids":[{"label":"A","direction":"X","coordinate":0,"visible":true,"bubble":"End","system":"G1"},{"label":"B","direction":"X","coordinate":6,"visible":true,"bubble":"End","system":"G1"},{"label":"C","direction":"X","coordinate":12,"visible":true,"bubble":"End","system":"G1"},{"label":"1","direction":"Y","coordinate":0,"visible":true,"bubble":"Start","system":"G1"},{"label":"2","direction":"Y","coordinate":5,"visible":true,"bubble":"Start","system":"G1"},{"label":"3","direction":"Y","coordinate":10,"visible":true,"bubble":"Start","system":"G1"},{"label":"CPM-X","direction":"X","coordinate":18,"visible":true,"bubble":"End","system":"G1"},{"label":"CPM-Y","direction":"Y","coordinate":15,"visible":true,"bubble":"Start","system":"G1"}],"grid_system":{"name":"G1","bubble_size":1.25},"grid_systems":["G1"],"grid_system_data":[{"name":"G1","type":"CARTESIAN","origin_x":0,"origin_y":0,"rotation":0,"bubble_size":1.25,"top_story":null,"bottom_story":null,"reference_points":[],"reference_planes":[]}],"work_planes":[],"inclinations":{"from_vertical":1,"from_horizontal":20},"materials":[{"name":"S355","type":"Steel","fc":null,"fy":355000,"elastic_modulus":210000000,"unit_weight":76.97286,"poisson":0.3},{"name":"C30/37","type":"Concrete","fc":30000,"fy":null,"elastic_modulus":33000000,"unit_weight":24.992619,"poisson":0.2},{"name":"DefaultRebar_500","type":"Rebar","fc":null,"fy":500000,"elastic_modulus":200000000,"unit_weight":77,"poisson":null},{"name":"CPM-C35","type":"Concrete","fc":35000,"fy":null,"elastic_modulus":32000000,"unit_weight":25,"poisson":0.2}],"frame_sections":[{"name":"SteelCol","shape":"Steel I/Wide Flange","material":"S355","depth":0.5,"width":0.5,"tf":0.025,"tw":0.0125,"kind":"column","used":0,"editable":false},{"name":"SteelBm","shape":"Steel I/Wide Flange","material":"S355","depth":0.5,"width":0.16666667,"tf":0.0125,"tw":0.00625,"kind":"column","used":0,"editable":false},{"name":"ConcCol","shape":"Concrete Rectangular","material":"C30/37","depth":0.375,"width":0.375,"tf":null,"tw":null,"kind":"column","used":0,"editable":true},{"name":"ConcBm","shape":"Concrete Rectangular","material":"C30/37","depth":0.5,"width":0.375,"tf":null,"tw":null,"kind":"beam","used":0,"editable":true},{"name":"ConcCol1","shape":"Concrete Rectangular","material":"C30/37","depth":0.3,"width":0.3,"tf":null,"tw":null,"kind":"column","used":0,"editable":true},{"name":"ConcBm1","shape":"Concrete Tee","material":"C30/37","depth":0.6,"width":0.96666664,"tf":0.2,"tw":0.3,"kind":"beam","used":0,"editable":false},{"name":"C500x500","shape":"Concrete Rectangular","material":"C30/37","depth":0.5,"width":0.5,"tf":null,"tw":null,"kind":"column","used":27,"editable":true},{"name":"B300x600","shape":"Concrete Rectangular","material":"C30/37","depth":0.6,"width":0.3,"tf":null,"tw":null,"kind":"beam","used":36,"editable":true},{"name":"CPM-C400","shape":"Concrete Rectangular","material":"CPM-C35","depth":0.4,"width":0.4,"tf":null,"tw":null,"kind":"column","used":4,"editable":true},{"name":"CPM-B250x500","shape":"Concrete Rectangular","material":"CPM-C35","depth":0.5,"width":0.25,"tf":null,"tw":null,"kind":"beam","used":4,"editable":true}],"shell_sections":[{"name":"Slab1","kind":"slab","material":"C30/37","thickness":0.2,"used":1,"type":"Slab"},{"name":"Plank1","kind":"slab","material":"C30/37","thickness":0.2,"used":0,"type":"Slab"},{"name":"Drop1","kind":"slab","material":"C30/37","thickness":0.35,"used":0,"type":"Drop"},{"name":"Deck1","kind":"deck","material":"","thickness":0.0875,"used":0,"type":"Deck"},{"name":"Wall1","kind":"wall","material":"C30/37","thickness":0.25,"used":0,"type":"Wall"},{"name":"S200","kind":"slab","material":"C30/37","thickness":0.2,"used":12,"type":"Slab"},{"name":"CPM-S180","kind":"slab","material":"CPM-C35","thickness":0.18,"used":0,"type":"Slab"},{"name":"CPM-W200","kind":"wall","material":"CPM-C35","thickness":0.2,"used":1,"type":"Wall"}],"load_patterns":[{"name":"Dead","type":"Dead","self_weight":1,"auto_lateral":false,"lateral":null,"loads":12},{"name":"Live","type":"Live","self_weight":0,"auto_lateral":false,"lateral":null,"loads":12},{"name":"CPM-SDL","type":"Super Dead","self_weight":0,"auto_lateral":false,"lateral":null,"loads":6}],"pattern_types":["Dead","Super Dead","Live","Reducible Live","Roof Live","Pattern Live","Pattern Live - Auto","Notional","Seismic","Seismic (Drift)","Wind","Snow","Construction","Prestress-Final","Prestress-Transfer","Temperature","Other"],"load_sets":[],"load_cases":[{"name":"Modal","type":"Modal - Eigen"},{"name":"Dead","type":"Linear Static"},{"name":"Live","type":"Linear Static"},{"name":"CPM-SDL","type":"Linear Static"}],"combinations":[{"name":"CPM-ULS","type":"Linear Add","notes":"","auto":false,"cases":[{"case":"Modal","factor":1.4},{"case":"Dead","factor":1.4},{"case":"CPM-SDL","factor":1.4}]}]}
```

### ok: tool set_model_program, to SAP2000

```json
{"program":"SAP2000","was":"ETABS","kept_but_not_used":[],"saves":".cpms, .e2k and .s2k"}
```

### ok: tool set_model_program, back

```json
{"program":"ETABS","was":"SAP2000","kept_but_not_used":[],"saves":".cpme and .e2k"}
```

### ok: tool set_display_units, N mm

```json
{"shown_in":"N, mm, C","saved_in":"KN, M, C"}
```

### ok: tool set_display_units, back

```json
{"shown_in":"KN, M, C","saved_in":"KN, M, C"}
```

### ok: tool define_stories

```json
{"done":"4 stories above Base"}
```

### ok: tool define_grids adds a grid line

```json
{"done":"5 X and 4 Y grid lines"}
```

### ok: tool define_grids deletes it again

```json
{"done":"4 X and 4 Y grid lines"}
```

### ok: tool define_grid_system adds a grid system

```json
{"done":"grid system CPM-GS: TYPE \"CARTESIAN\" UX 10 UY 5 RZ 30 BUBBLESIZE 1.25"}
```

### ok: tool define_grid_system deletes it again

```json
{"done":"grid system CPM-GS deleted"}
```

### ok: tool define_material adds a concrete

```json
{"done":"added CPM-C40"}
```

### ok: tool define_material changes and renames it

```json
{"done":"changed CPM-C45"}
```

### ok: tool define_frame_section adds a beam section

```json
{"done":"added CPM-B300"}
```

### ok: tool define_frame_section changes and renames it

```json
{"done":"changed CPM-B350"}
```

### ok: tool define_shell_section adds a slab section

```json
{"done":"added CPM-S170"}
```

### ok: tool define_shell_section changes it

```json
{"done":"changed CPM-S170"}
```

### ok: tool define_load_pattern adds a pattern

```json
{"done":"added CPM-WIND"}
```

### ok: tool define_load_pattern renames it

```json
{"done":"changed CPM-W"}
```

### ok: tool define_combination adds a combination

```json
{"done":"added CPM-SLS"}
```

### ok: tool define_combination makes an envelope of combinations

```json
{"done":"added CPM-ENV"}
```

### ok: tool define_work_plane adds a work plane by three points

```json
{"work_plane":"CPM-WP1","normal":[0,-0.447213595,0.894427191]}
```

### ok: tool define_work_plane renames it

```json
{"work_plane":"CPM-WP","normal":[0,-0.447213595,0.894427191]}
```

### ok: tool define_work_plane refuses three points on one line

```json
refused as it should: The three points are on one line, so they make no plane.
```

### ok: tool delete_definition keeps a section in use

```json
refused as it should: 'CPM-C400' is used by 4 members, so it was not deleted.
```

### ok: tool delete_definition deletes CPM-ENV

```json
{"done":"deleted combination CPM-ENV"}
```

### ok: tool delete_definition deletes CPM-SLS

```json
{"done":"deleted combination CPM-SLS"}
```

### ok: tool delete_definition deletes CPM-W

```json
{"done":"deleted load pattern CPM-W"}
```

### ok: tool delete_definition deletes CPM-B350

```json
{"done":"deleted frame section CPM-B350"}
```

### ok: tool delete_definition deletes CPM-S170

```json
{"done":"deleted shell section CPM-S170"}
```

### ok: tool delete_definition deletes CPM-C45

```json
{"done":"deleted material CPM-C45"}
```

### ok: tool delete_definition deletes CPM-WP

```json
{"done":"deleted work plane CPM-WP"}
```

### ok: a hand edit in the Modeler's window is undone and redone

```json
made, undone, redone and undone again
```

### ok: tool add_braces, Draw > Draw Braces

```json
{"braces":["D1@CPM-Roof"]}
```

### ok: tool add_braces says no to a brace with both ends at one place

```json
refused as it should: A brace has two ends apart in plan (one at the same place is a column).
```

### ok: tool add_joints, Draw > Draw Joints

```json
{"joints":["10@CPM-Roof"]}
```

### ok: tool replicate_objects, Edit > Replicate linear, with the section and loads

```json
{"made":["B13@CPM-Roof","B14@CPM-Roof"]}
```

### ok: tool replicate_objects says no to a copy onto the object itself

```json
refused as it should: Each object is already on the stories given: name other stories to replicate to.
```

### ok: tool move_objects, Edit > Move, with the section and loads

```json
{"moved":["B15@CPM-Roof"]}
```

### ok: tool divide_frames, Edit > Divide Frames into 3

```json
{"parts":["B16@CPM-Roof","B17@CPM-Roof","B18@CPM-Roof"]}
```

### ok: tool reshape_object, Draw > Reshape Object moves a beam's end

```json
{"reshaped":"B19@CPM-Roof"}
```

### ok: tool divide_frames says no to a column

```json
refused as it should: C1@Story1 is a column; the Modeler divides beams (a column or brace is divided at its stories).
```

### ok: tool join_frames, Edit > Edit Frames > Join Frames joins two parts back

```json
{"frames":["B20@CPM-Roof"]}
```

### ok: tool reverse_frames, Edit > Edit Frames > Reverse Frame Connectivity

```json
{"reversed":["B18@CPM-Roof"]}
```

### ok: tool align_joints, Edit > Align Joints to X-Ordinate moves the joint and its beam's end

```json
{"aligned":1}
```

### ok: tool replicate_objects, Edit > Replicate radial

```json
{"made":["C10@Story1"]}
```

### ok: tool replicate_objects, Edit > Replicate mirror, with Replicate Assigns options

```json
{"made":["C11@Story1"]}
```

### ok: tool add_joints, two joints for Merge Joints

```json
{"joints":["23@CPM-Roof","24@CPM-Roof"]}
```

### ok: tool merge_joints, Edit > Merge Joints

```json
{"merged":1,"removed":[]}
```

### ok: tool replace_floors, Edit > Edit Shells > Divide Shells into 2 by 1

```json
{"floors":["F5@Story1","F6@Story1"]}
```

### ok: tool add_template, Edit > Add to Model from Template > 2D Frame

```json
{"frames":["C12@Story3","C13@Story3","C14@Story3","B21@Story3","D2@Story3","D3@Story3","B22@Story3","D4@Story3","D5@Story3","C12@CPM-Roof","C13@CPM-Roof","C14@CPM-Roof","B21@CPM-Roof","D2@CPM-Roof","D3@CPM-Roof","B22@CPM-Roof","D4@CPM-Roof","D5@CPM-Roof"],"walls":[],"supports":3}
```

### ok: tool add_template, Edit > Add to Model from Template > 2D Truss

```json
{"frames":["B23@CPM-Roof","B24@CPM-Roof","D6@CPM-Roof","B25@CPM-Roof","B26@CPM-Roof","D7@CPM-Roof","B27@CPM-Roof","B28@CPM-Roof","D8@CPM-Roof","B29@CPM-Roof","B30@CPM-Roof","D9@CPM-Roof","D10@CPM-Roof","D11@CPM-Roof","D12@CPM-Roof","D13@CPM-Roof","D14@CPM-Roof"],"walls":[],"supports":0}
```

### ok: tool add_template says no to a wall section the model does not have

```json
refused as it should: The model has no wall section 'No such wall'.
```

### ok: tool add_template, Edit > Add to Model from Template > 3D Flat Slab with the model's own sections

```json
{"frames":12,"floors":24}
```

### ok: tool add_walls, a wall for the openings

```json
{"added":1,"what":"walls","names":["W2@CPM-Roof"]}
```

### ok: tool add_wall_openings, Draw > Draw Wall Openings

```json
{"openings":["A1@CPM-Roof"]}
```

### ok: tool divide_walls_for_openings, Edit > Edit Shells > Divide Walls for Openings

```json
{"pieces":["W3@CPM-Roof","W4@CPM-Roof","W5@CPM-Roof","W6@CPM-Roof","W7@CPM-Roof","W8@CPM-Roof","W9@CPM-Roof","W10@CPM-Roof"]}
```

### ok: tool relabel_objects, Edit > Auto Relabel All

```json
{"relabelled":85,"kept":[]}
```

### ok: tool add_frames_by_points, a brace from the base to the top story as one object

```json
{"frames":["D15@CPM-Roof"]}
```

### ok: tool add_frames_by_points says no to an end between story levels

```json
refused as it should: Elevation 0.37 is not a story level: members join at story levels. The levels are: Base 0, Story1 3.2, Story2 6.4, Story3 9.6, CPM-Roof 12.7.
```

### ok: tool add_areas_by_points, an area on a sloped plane (a wall, as the program keeps it)

```json
{"areas":["W10@Story1"]}
```

### ok: tool add_areas_by_points says no to corners not in one plane

```json
refused as it should: The area is not flat: its corners are not in one plane.
```

### ok: the Modeler's model is as it was after the Draw and Edit checks

```json
done
```

### ok: tool define_rebar_size, Define > Reinforcing Bar Sizes

```json
{"bar":"CPM16"}
```

### ok: tool define_rebar_size says no to a bar with no diameter

```json
refused as it should: 'diameter' is missing: give a number.
```

### ok: tool define_frame_rebar, Frame Section > Modify/Show Rebar

```json
{"section":"ConcCol","rebar":{"LONGBARMATERIAL":"DefaultRebar_500","CONFINEBARMATERIAL":"DefaultRebar_500","TYPE":"Column","PATTERN":"R-5-3","TRANSREINF":"TIES","DESIGNCHECK":"DESIGN","COVER":"0.045","LONGBARAREA":"0.0003142","CONFINEBARAREA":"7.85E-05","CONFINEBARSPACING":"0.15","NUMCONFINEBARS3":"3","NUMCONFINEBARS2":"3"}}
```

### ok: tool define_frame_rebar says no to a wrong bar pattern

```json
refused as it should: PATTERN is R-n3-n2 (bars along 3 and 2) or C-n (bars in a circle).
```

### ok: tool define_table_rows, a hinge definition kept as the program's table rows

```json
{"table":"Hinge Definitions - Moment M3","name":"CPM-H1","rows":9}
```

### ok: tool define_table_rows says no to a field the table does not have

```json
refused as it should: 'Hinge Definitions - Moment M3' has no field 'Nope'. Its fields: Name, IsSymmetric, AddBC, AddCD, FDType, Point, Force, Displ, UseYldForce, UseYldDispl, FDPosForSF, FDPosDispSF, FDNegForSF, FDNegDispSF, SSPosDispSF, SSNegDispSF, BeyondE, LengthType, SSAbsLen, SSRelLen, IOPos, LSPos, CPPos, IONeg, LSNeg, CPNeg, HysType, PivotAlpha1, PivotAlpha2, PivotBeta1, PivotBeta2, PivotEta, ConcreteFact, BRBSym, BRBTensHF, BRBTensMPD, BRBTensAPD, BRBTensPro, BRBCompHF, BRBCompMPD, BRBCompAPD, BRBCompPro, DegSym, DegTensf0, DegTensf1, DegTensf2, DegTensx1, DegTensx2, DegTensADWF, DegCompf0, DegCompf1, DegCompf2, DegCompx1, DegCompx2, DegCompADWF, DegStiff, DegLargeSml.
```

### ok: tool definition_data reads the Define items

```json
{"program":"etabs","rebar_sizes":[{"name":"6","area":2.8299999E-05,"diameter":0.006},{"name":"8","area":5.03E-05,"diameter":0.008},{"name":"10","area":7.85E-05,"diameter":0.01},{"name":"12","area":0.000113099995,"diameter":0.012},{"name":"14","area":0.0001539,"diameter":0.014},{"name":"16","area":0.0002011,"diameter":0.016},{"name":"18","area":0.0002545,"diameter":0.018},{"name":"20","area":0.0003142,"diameter":0.02},{"name":"22","area":0.0003801,"diameter":0.022},{"name":"25","area":0.0004909,"diameter":0.025},{"name":"26","area":0.0005309,"diameter":0.026},{"name":"28","area":0.0006158,"diameter":0.028},{"name":"32","area":0.0008042,"diameter":0.032},{"name":"36","area":0.0010179001,"diameter":0.036},{"name":"40","area":0.0012566,"diameter":0.04},{"name":"50","area":0.0019635,"diameter":0.05},{"name":"CPM16","area":0.000201,"diameter":0.016}],"section_rebar":{"ConcCol":{"LONGBARMATERIAL":"DefaultRebar_500","CONFINEBARMATERIAL":"DefaultRebar_500","TYPE":"Column","PATTERN":"R-5-3","TRANSREINF":"TIES","DESIGNCHECK":"DESIGN","COVER":"0.045","LONGBARAREA":"0.0003142","CONFINEBARAREA":"7.85E-05","CONFINEBARSPACING":"0.15","NUMCONFINEBARS3":"3","NUMCONFINEBARS2":"3"},"ConcBm":{"LONGBARMATERIAL":"DefaultRebar_500","CONFINEBARMATERIAL":"DefaultRebar_500","TYPE":"Beam","COVERTOP":"0.06","COVERBOTTOM":"0.06","ATI":"0","ABI":"0","ATJ":"0","ABJ":"0"},"ConcCol1":{"LONGBARMATERIAL":"DefaultRebar_500","CONFINEBARMATERIAL":"DefaultRebar_500","TYPE":"Column","PATTERN":"R-5-3","TRANSREINF":"TIES","DESIGNCHECK":"DESIGN","COVER":"0.04","LONGBARAREA":"0.0003142","CONFINEBARAREA":"7.85E-05","CONFINEBARSPACING":"0.15","NUMCONFINEBARS3":"3","NUMCONFINEBARS2":"3"},"ConcBm1":{"LONGBARMATERIAL":"DefaultRebar_500","CONFINEBARMATERIAL":"DefaultRebar_500","TYPE":"Beam","COVERTOP":"0.06","COVERBOTTOM":"0.06","ATI":"0","ABI":"0","ATJ":"0","ABJ":"0"},"C500x500":{"LONGBARMATERIAL":"DefaultRebar_500","CONFINEBARMATERIAL":"DefaultRebar_500","TYPE":"Column","PATTERN":"R-5-3","TRANSREINF":"TIES","DESIGNCHECK":"DESIGN","COVER":"0.04","LONGBARAREA":"0.0003142","CONFINEBARAREA":"0.0000785","CONFINEBARSPACING":"0.15","NUMCONFINEBARS3":"3","NUMCONFINEBARS2":"3"},"B300x600":{"LONGBARMATERIAL":"DefaultRebar_500","CONFINEBARMATERIAL":"DefaultRebar_500","TYPE":"Beam","COVERTOP":"0.06","COVERBOTTOM":"0.06","ATI":"0","ABI":"0","ATJ":"0","ABJ":"0"},"CPM-C400":{"LONGBARMATERIAL":"DefaultRebar_500","CONFINEBARMATERIAL":"DefaultRebar_500","TYPE":"Column","PATTERN":"R-5-3","TRANSREINF":"TIES","DESIGNCHECK":"DESIGN","COVER":"0.04","LONGBARAREA":"0.0003142","CONFINEBARAREA":"0.0000785","CONFINEBARSPACING":"0.15","NUMCONFINEBARS3":"3","NUMCONFINEBARS2":"3"},"CPM-B250x500":{"LONGBARMATERIAL":"DefaultRebar_500","CONFINEBARMATERIAL":"DefaultRebar_500","TYPE":"Beam","COVERTOP":"0.06","COVERBOTTOM":"0.06","ATI":"0","ABI":"0","ATJ":"0","ABJ":"0"}},"tables":{"Deck Property Definitions":{"fields":[["Name","Name"],["DeckType","Deck Type"],["MaterialSlb","Slab Material"],["MaterialDck","Deck Material"],["SlabDepth","Slab Depth"],["RibDepth","Rib Depth"],["RibWidthTop","Rib Width Top"],["RibWidthBot","Rib Width Bottom"],["RibSpacing","Rib Spacing"],["DeckShrThk","Deck Shear Thickness"],["DeckUnitWt","Deck Unit Weight"],["StudDiam","Shear Stud Diameter"],["StudHeight","Shear Stud Height"],["StudFu","Shear Stud Tensile Strength"],["f11Mod","f11 Modifier"],["f22Mod","f22 Modifier"],["f12Mod","f12 Modifier"],["m11Mod","m11 Modifier"],["m22Mod","m22 Modifier"],["m12Mod","m12 Modifier"],["v13Mod","v13 Modifier"],["v23Mod","v23 Modifier"],["MMod","Mass Modifier"],["WMod","Weight Modifier"],["Color","Color"],["Notes","Notes"]],"rows":[]},"Generalized Displacement Definitions":{"fields":[["Name","Name"],["Type","Type"],["PointName","PointName"],["TransU1SF","Translational U1 SF"],["TransU2SF","Translational U2 SF"],["TransU3SF","Translational U3 SF"],["TransR1SF","Translational R1 SF"],["TransR2SF","Translational R2 SF"],["TransR3SF","Translational R3 SF"],["RotU1SF","Rotational U1 SF"],["RotU2SF","Rotational U2 SF"],["RotU3SF","Rotational U3 SF"],["RotR1SF","Rotational R1 SF"],["RotR2SF","Rotational R2 SF"],["RotR3SF","Rotational R3 SF"]],"rows":[]},"Shell Uniform Load Sets":{"fields":[["Name","Name"],["LoadPattern","Load Pattern"],["LoadValue","Load Value"]],"rows":[]},"Design Optimization - Lateral Displacement Targets":{"fields":[["StaticCase","Static Load Case"],["Story","Story"],["Label","Joint Label"],["UniqueName","UniqueName"],["MaxDispl","Maximum Displacement"],["Active","Active?"]],"rows":[]},"Design Optimization - Time Period Targets":{"fields":[["ModalCase","Modal Load Case"],["ModeNum","Mode Number"],["TargetPeriod","Target Time Period"],["Active","Active?"]],"rows":[]},"Spring Property Definitions - Soil Profiles":{"fields":[["Name","Name"],["Soil Layer Name","Soil Layer Name"],["Elevation of Top of Layer","Elevation of Top of Layer"],["Unit Weight","Unit Weight"],["Shear Modulus","Shear Modulus"],["Poissons Ratio","Poissons Ratio"],["Cohesion","Cohesion"],["Friction Angle","Friction Angle"],["Shear Wave Velocity","Shear Wave Velocity"],["Layer Color","Layer Color"],["Shear Modulus Reduction Factor","Shear Modulus Reduction Factor"],["Hysteretic Damping Ratio","Hysteretic Damping Ratio"],["Notes","Notes"]],"rows":[]},"Spring Property Definitions - Isolated Column Footings":{"fields":[["Name","Name"],["Length","Length"],["Width","Width"],["Thickness","Thickness"],["Embedment Source","Embedment Source"],["User Embedment","User Embedment"],["Color","Color"],["Notes","Notes"]],"rows":[]},"Auto Construction Sequence Definition":{"fields":[["Name","Name"],["IsActive","Is Active"],["GeoNonlin","Geometric Nonlinearity"],["NumStories","Number Stories"],["Group","Exclude Group"],["LoadPattern","Load Pattern"],["ScaleFactor","ScaleFactor"],["ReplaceDead","Replace Dead"]],"rows":[]},"Walking Vibration Definitions":{"fields":[["Name","Name"],["Story","Story"],["X","X"],["Y","Y"],["ModalOpt","Modal Case Option"],["ModePerStep","Modes per Step"],["ModalCase","Modal Case"],["DampRatio","Damping Ratio"],["Weight","Weight"],["LoadFactor","Load Factor"],["Frequency","Frequency"],["Speed","Speed"],["Duration","Duration"],["ThreshOpt","Threshold Option"],["UserThresh","User Threshold"],["Color","Color"],["Notes","Notes"]],"rows":[]},"Panel Zone Property Definitions":{"fields":[["Name","Name"],["Source","Source"],["ActiveDir","Active Direction"],["OffsetRigid","Offsets Rigid?"],["DblPlThick","Doubler Plate Thickness"],["AxLoadRatio","Axial Load Ratio"],["SpringMajor","Spring Major Stiffness"],["SpringMinor","Spring Minor Stiffness"],["LinkProp","Link Property"],["Connect","Connectivity"],["AxisSource","Local Axis Source"],["AxialDir","User Axial Direction"],["Axis2Angle","User Axis 2 Angle"],["AcceptType","Acceptance Type"],["UserAccType","User Acceptance Type"],["UserIOMomMa","User IO Moment Major"],["UserLSMomMa","User LS Moment Major"],["UserCPMomMa","User CP Moment Major"],["UserIOMomMi","User IO Moment Minor"],["UserLSMomMi","User LS Moment Minor"],["UserCPMomMi","User CP Moment Minor"],["UserIORotMa","User IO Rotation Major"],["UserLSRotMa","User LS Rotation Major"],["UserCPRotMa","User CP Rotation Major"],["UserIORotMi","User IO Rotation Minor"],["UserLSRotMi","User LS Rotation Minor"],["UserCPRotMi","User CP Rotation Minor"],["Notes","Notes"]],"rows":[]},"Panel Zone Property Definitions - User Nonlinear Data":{"fields":[["Name","Name"],["Direction","Direction"],["Type","Type"],["LinearStiff","Linear Stiffness"],["AddBC","Is BC Points?"],["AddCD","Is CD Points?"],["Point","Point"],["Force","Moment"],["Displ","Rotation"],["UseYldForce","Use Yield Moment?"],["UseYldDispl","Use Yield Rotation?"],["FDPosForSF","Moment SF"],["FDPosDispSF","Rotation SF"],["BeyondE","Beyond E"],["HysType","Hysteresis Type"],["PivotAlpha1","Pivot Alpha1"],["PivotAlpha2","Pivot Alpha2"],["PivotBeta1","Pivot Beta1"],["PivotBeta2","Pivot Beta2"],["PivotEta","Pivot Eta"],["ConcreteFact","Energy Degradation Factor"],["BRBTensHF","BRB Hardening Factor"],["BRBTensMPD","BRB Max Plastic Deformation Ratio"],["BRBTensAPD","BRB Accumulated Plastic Deformation Ratio"],["BRBTensPro","BRB Proportion"],["DegTensf0","Degrading f0"],["DegTensf1","Degrading f1"],["DegTensf2","Degrading f2"],["DegTensx1","Degrading x1"],["DegTensx2","Degrading x2"],["DegTensADWF","Degrading Accumulation Deformation Factor"],["DegStiff","Degrading Stiffness Weighting Factor"],["DegLargeSml","Degrading Larger-Smaller Weighting Factor"]],"rows":[]},"Slab Property Definitions - Layers":{"fields":[["Name","Name"],["LayerName","Layer Name"],["Distance","Distance"],["Thickness","Thickness"],["ModelType","Modeling Type"],["NumIntPts","Number Integration Points"],["Material","Material"],["MatAng","Material Angle"],["Behavior","Material Behavior"],["S11","Material S11"],["S22","Material S22"],["S12","Material S12"]],"rows":[]},"Wall Property Definitions - Layers":{"fields":[["Name","Name"],["LayerName","Layer Name"],["Distance","Distance"],["Thickness","Thickness"],["ModelType","Modeling Type"],["NumIntPts","Number Integration Points"],["Material","Material"],["MatAng","Material Angle"],["Behavior","Material Behavior"],["S11","Material S11"],["S22","Material S22"],["S12","Material S12"]],"rows":[]},"Wall Property Definitions - Auto Select List":{"fields":[["Name","Name"],["IncludedPrp","Included Property"],["StartProp","Starting Property"],["Color","Color"],["Notes","Notes"]],"rows":[]},"Frame Release Definitions":{"fields":[["Name","Name"],["PI","PI"],["PJ","PJ"],["V2I","V2I"],["V2J","V2J"],["V3I","V3I"],["V3J","V3J"],["TI","TI"],["TJ","TJ"],["M2I","M2I"],["M2J","M2J"],["M3I","M3I"],["M3J","M3J"],["PISpring","PI Spring"],["PJSpring","PJ Spring"],["V2ISpring","V2I Spring"],["V2JSpring","V2J Spring"],["V3ISpring","V3I Spring"],["V3JSpring","V3J Spring"],["TISpring","TI Spring"],["TJSpring","TJ Spring"],["M2ISpring","M2I Spring"],["M2JSpring","M2J Spring"],["M3ISpring","M3I Spring"],["M3JSpring","M3J Spring"]],"rows":[]},"Hinge Definitions - Axial P":{"fields":[["Name","Name"],["IsSymmetric","Is Symmetric?"],["AddBC","Is BC Points?"],["AddCD","Is CD Points?"],["FDType","Force Displacement Type"],["Point","Point"],["Force","Force"],["Displ","Displacement"],["UseYldForce","Use Yield Force?"],["UseYldDispl","Use Yield Displacement?"],["FDPosForSF","Positive Force SF"],["FDPosDispSF","Positive Displacement SF"],["FDNegForSF","Negative Force SF"],["FDNegDispSF","Negative Displacement SF"],["SSPosForSF","Positive Stress SF"],["SSPosDispSF","Positive Strain SF"],["SSNegForSF","Negative Stress SF"],["SSNegDispSF","Negative Strain SF"],["BeyondE","Beyond E"],["LengthType","Hinge Length Type"],["SSAbsLen","Hinge Absolute Length"],["SSRelLen","Hinge Relative Length"],["IOPos","Positive IO"],["LSPos","Positive LS"],["CPPos","Positive CP"],["IONeg","Negative IO"],["LSNeg","Negative LS"],["CPNeg","Negative CP"],["HysType","Hysteresis Type"],["PivotAlpha1","Pivot Alpha1"],["PivotAlpha2","Pivot Alpha2"],["PivotBeta1","Pivot Beta1"],["PivotBeta2","Pivot Beta2"],["PivotEta","Pivot Eta"],["ConcreteFact","Energy Degradation Factor"],["BRBSym","BRB Hardening Symmetric?"],["BRBTensHF","BRB Tension Hardening Factor"],["BRBTensMPD","BRB Tension Max Plastic Deformation Ratio"],["BRBTensAPD","BRB Tension Accumulated Plastic Deformation Ratio"],["BRBTensPro","BRB Tension Proportion"],["BRBCompHF","BRB Compression Hardening Factor"],["BRBCompMPD","BRB Compression Max Plastic Deformation Ratio"],["BRBCompAPD","BRB Compression Accumulated Plastic Deformation Ratio"],["BRBCompPro","BRB Compression Proportion"],["DegSym","Degrading Symmetric?"],["DegTensf0","Degrading Tension f0"],["DegTensf1","Degrading Tension f1"],["DegTensf2","Degrading Tension f2"],["DegTensx1","Degrading Tension x1"],["DegTensx2","Degrading Tension x2"],["DegTensADWF","Degrading Tension Accumulation Deformation Factor"],["DegCompf0","Degrading Compression f0"],["DegCompf1","Degrading Compression f1"],["DegCompf2","Degrading Compression f2"],["DegCompx1","Degrading Compression x1"],["DegCompx2","Degrading Compression x2"],["DegCompADWF","Degrading Compression Accumulation Deformation Factor"],["DegStiff","Degrading Stiffness Weighting Factor"],["DegLargeSml","Degrading Larger-Smaller Weighting Factor"]],"rows":[]},"Hinge Definitions - Fiber PM2M3":{"fields":[["Name","Name"],["FiberOpt","Fiber Definition Option"],["LengthType","Hinge Length Type"],["SSAbsLen","Hinge Absolute Length"],["SSRelLen","Hinge Relative Length"],["FiberNum","Fiber Number"],["Area","Fiber Area"],["Coord3","Fiber Coordinate 3"],["Coord2","Fiber Coordinate 2"],["Material","Fiber Material"],["SSCurve","Material Stress-Strain Curve"]],"rows":[]},"Hinge Definitions - Fiber PM3":{"fields":[["Name","Name"],["FiberNum","Fiber Number"],["Area","Fiber Area"],["Coord2","Fiber Coordinate 2"],["Material","Fiber Material"],["SSCurve","Material Stress-Strain Curve"]],"rows":[]},"Hinge Definitions - Force Controlled - Axial P":{"fields":[["Name","Name"],["IsSymmetric","Is Symmetric?"],["MaxType","Maximum Allowed Force Type"],["RatioPos","Positive Proportion"],["RatioNeg","Negative Proportion"],["ForcePos","Positive Force"],["ForceNeg","Negative Force"],["DropLoad","Drops Load?"],["IOPos","Positive IO"],["LSPos","Positive LS"],["CPPos","Positive CP"],["IONeg","Negative IO"],["LSNeg","Negative LS"],["CPNeg","Negative CP"]],"rows":[]},"Hinge Definitions - Force Controlled - Interacting M2M3":{"fields":[["Name","Name"],["CapFactor","Capacity Factor"],["DropLoad","Drops Load?"],["IO","IO"],["LS","LS"],["CP","CP"],["IntSurfType","Interaction Surface Type"],["AxialForce","Axial Force"],["SymType","Interaction Symmetry Type"],["M2SF","M2 Scale Factor"],["M3SF","M3 Scale Factor"],["Point","Point"],["M2OverSF","M2"],["M3OverSF","M3"]],"rows":[]},"Hinge Definitions - Force Controlled - Interacting PM2":{"fields":[["Name","Name"],["CapFactor","Capacity Factor"],["DropLoad","Drops Load?"],["IO","IO"],["LS","LS"],["CP","CP"],["IntSurfType","Interaction Surface Type"],["AxLoadDisp","Axial Load Displacement Type"],["IsSymmetric","Is Interaction Symmetric?"],["NumPoints","Number Points"],["PSF","P Scale Factor"],["M2SF","M2 Scale Factor"],["POvSFFirst","P First"],["M2OvSFFirst","M2 First"],["POvSFLast","P Last"],["M2OvSFLast","M2 Last"],["Curve","Curve"],["Point","Point"],["POverSF","P"],["M2OverSF","M2"]],"rows":[]},"Hinge Definitions - Force Controlled - Interacting PM2M3":{"fields":[["Name","Name"],["CapFactor","Capacity Factor"],["DropLoad","Drops Load?"],["IO","IO"],["LS","LS"],["CP","CP"],["IntSurfType","Interaction Surface Type"],["AxLoadDisp","Axial Load Displacement Type"],["SymType","Interaction Symmetry Type"],["NumCurves","Number Curves"],["NumPoints","Number Points"],["PSF","P Scale Factor"],["M2SF","M2 Scale Factor"],["M3SF","M3 Scale Factor"],["POvSFFirst","P First"],["M2OvSFFirst","M2 First"],["M3OvSFFirst","M3 First"],["POvSFLast","P Last"],["M2OvSFLast","M2 Last"],["M3OvSFLast","M3 Last"],["Curve","Curve"],["Point","Point"],["POverSF","P"],["M2OverSF","M2"],["M3OverSF","M3"]],"rows":[]},"Hinge Definitions - Force Controlled - Interacting PM3":{"fields":[["Name","Name"],["CapFactor","Capacity Factor"],["DropLoad","Drops Load?"],["IO","IO"],["LS","LS"],["CP","CP"],["IntSurfType","Interaction Surface Type"],["AxLoadDisp","Axial Load Displacement Type"],["IsSymmetric","Is Interaction Symmetric?"],["NumPoints","Number Points"],["PSF","P Scale Factor"],["M3SF","M3 Scale Factor"],["POvSFFirst","P First"],["M3OvSFFirst","M3 First"],["POvSFLast","P Last"],["M3OvSFLast","M3 Last"],["Curve","Curve"],["Point","Point"],["POverSF","P"],["M3OverSF","M3"]],"rows":[]},"Hinge Definitions - Force Controlled - Moment M2":{"fields":[["Name","Name"],["IsSymmetric","Is Symmetric?"],["MaxType","Maximum Allowed Moment Type"],["RatioPos","Positive Proportion"],["RatioNeg","Negative Proportion"],["ForcePos","Positive Moment"],["ForceNeg","Negative Moment"],["DropLoad","Drops Load?"],["IOPos","Positive IO"],["LSPos","Positive LS"],["CPPos","Positive CP"],["IONeg","Negative IO"],["LSNeg","Negative LS"],["CPNeg","Negative CP"]],"rows":[]},"Hinge Definitions - Force Controlled - Moment M3":{"fields":[["Name","Name"],["IsSymmetric","Is Symmetric?"],["MaxType","Maximum Allowed Moment Type"],["RatioPos","Positive Proportion"],["RatioNeg","Negative Proportion"],["ForcePos","Positive Moment"],["ForceNeg","Negative Moment"],["DropLoad","Drops Load?"],["IOPos","Positive IO"],["LSPos","Positive LS"],["CPPos","Positive CP"],["IONeg","Negative IO"],["LSNeg","Negative LS"],["CPNeg","Negative CP"]],"rows":[]},"Hinge Definitions - Force Controlled - Shear V2":{"fields":[["Name","Name"],["IsSymmetric","Is Symmetric?"],["MaxType","Maximum Allowed Force Type"],["RatioPos","Positive Proportion"],["RatioNeg","Negative Proportion"],["ForcePos","Positive Force"],["ForceNeg","Negative Force"],["DropLoad","Drops Load?"],["IOPos","Positive IO"],["LSPos","Positive LS"],["CPPos","Positive CP"],["IONeg","Negative IO"],["LSNeg","Negative LS"],["CPNeg","Negative CP"]],"rows":[]},"Hinge Definitions - Force Controlled - Shear V3":{"fields":[["Name","Name"],["IsSymmetric","Is Symmetric?"],["MaxType","Maximum Allowed Force Type"],["RatioPos","Positive Proportion"],["RatioNeg","Negative Proportion"],["ForcePos","Positive Force"],["ForceNeg","Negative Force"],["DropLoad","Drops Load?"],["IOPos","Positive IO"],["LSPos","Positive LS"],["CPPos","Positive CP"],["IONeg","Negative IO"],["LSNeg","Negative LS"],["CPNeg","Negative CP"]],"rows":[]},"Hinge Definitions - Force Controlled - Torsion T":{"fields":[["Name","Name"],["IsSymmetric","Is Symmetric?"],["ForcePos","Positive Moment"],["ForceNeg","Negative Moment"],["DropLoad","Drops Load?"],["IOPos","Positive IO"],["LSPos","Positive LS"],["CPPos","Positive CP"],["IONeg","Negative IO"],["LSNeg","Negative LS"],["CPNeg","Negative CP"]],"rows":[]},"Hinge Definitions - Interacting M2M3":{"fields":[["Name","Name"],["FDType","Moment Rotation Type"],["MRSymType","MR Symmetry Type"],["AddBC","Is BC Points?"],["AddCD","Is CD Points?"],["NumAngles","Number MR Angles"],["MRAngle","MR Angle"],["MRCurveNum","MR Curve Number"],["CurveAngle","MR Curve Angle"],["MRPoint","MR Point"],["Moment","Moment"],["Rotation","Rotation"],["IO","IO"],["LS","LS"],["CP","CP"],["BeyondE","Beyond E"],["SFType","Rotation SF Type"],["UserSFRot","User SF for Rotation"],["UserSFCur","User SF for Curvature"],["LengthType","Hinge Length Type"],["SSAbsLen","Hinge Absolute Length"],["SSRelLen","Hinge Relative Length"],["IntSurfType","Interaction Surface Type"],["AxialForce","Axial Force"],["SymType","Interaction Symmetry Type"],["M2SF","M2 Scale Factor"],["M3SF","M3 Scale Factor"],["Point","Point"],["M2OverSF","M2"],["M3OverSF","M3"]],"rows":[]},"Hinge Definitions - Interacting PM2":{"fields":[["Name","Name"],["FDType","Moment Rotation Type"],["IsMRSym","Is Moment-Rotation Symmetric?"],["AddBC","Is BC Points?"],["AddCD","Is CD Points?"],["NumForces","Number MR Forces"],["NumAngles","Number MR Angles"],["MRForce","MR Axial Force"],["MRAngle","MR Angle"],["MRCurveNum","MR Curve Number"],["CurveForce","MR Curve Force"],["CurveAngle","MR Curve Angle"],["MRPoint","MR Point"],["Moment","Moment"],["Rotation","Rotation"],["IO","IO"],["LS","LS"],["CP","CP"],["BeyondE","Beyond E"],["SFType","Rotation SF Type"],["UserSFRot","User SF for Rotation"],["UserSFCur","User SF for Curvature"],["LengthType","Hinge Length Type"],["SSAbsLen","Hinge Absolute Length"],["SSRelLen","Hinge Relative Length"],["IntSurfType","Interaction Surface Type"],["AxLoadDisp","Axial Load Displacement Type"],["IsSymmetric","Is Interaction Symmetric?"],["NumPoints","Number Points"],["PSF","P Scale Factor"],["M2SF","M2 Scale Factor"],["POvSFFirst","P First"],["M2OvSFFirst","M2 First"],["POvSFLast","P Last"],["M2OvSFLast","M2 Last"],["Curve","Curve"],["Point","Point"],["POverSF","P"],["M2OverSF","M2"]],"rows":[]},"Hinge Definitions - Interacting PM2M3":{"fields":[["Name","Name"],["FDType","Moment Rotation Type"],["MRSymType","MR Symmetry Type"],["AddBC","Is BC Points...
```

### ok: tool model_tables

```json
{"others":[],"tables":[{"name":"Tower and Base Story Definitions","rows":1},{"name":"Story Definitions","rows":4},{"name":"Grid Definitions - Grid Lines","rows":8},{"name":"Material Properties - Concrete Data","rows":2},{"name":"Frame Section Property Definitions - Concrete Rectangular","rows":7},{"name":"Slab Property Definitions","rows":5},{"name":"Wall Property Definitions","rows":2},{"name":"Load Pattern Definitions","rows":3},{"name":"Load Combination Definitions","rows":3},{"name":"Point Object Connectivity","rows":9},{"name":"Frame Object Connectivity","rows":21},{"name":"Area Object Connectivity","rows":5},{"name":"Frame Assignments - Section Properties","rows":71},{"name":"Area Assignments - Section Properties","rows":14},{"name":"Joint Assignments - Restraints","rows":9},{"name":"Frame Loads - Distributed","rows":5},{"name":"Area Loads - Uniform","rows":25},{"name":"Joint Loads - Force","rows":0}],"units":{"force":"kN","length":"m"}}
```

### ok: tool export_tables_excel writes the model's tables

```json
{"saved":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\CPM field test tables.xlsx","tables":[{"name":"Tower and Base Story Definitions","rows":1},{"name":"Story Definitions","rows":4},{"name":"Grid Definitions - Grid Lines","rows":8},{"name":"Material Properties - Concrete Data","rows":2},{"name":"Frame Section Property Definitions - Concrete Rectangular","rows":7},{"name":"Slab Property Definitions","rows":5},{"name":"Wall Property Definitions","rows":2},{"name":"Load Pattern Definitions","rows":3},{"name":"Load Combination Definitions","rows":3},{"name":"Point Object Connectivity","rows":9},{"name":"Frame Object Connectivity","rows":21},{"name":"Area Object Connectivity","rows":5},{"name":"Frame Assignments - Section Properties","rows":71},{"name":"Area Assignments - Section Properties","rows":14},{"name":"Joint Assignments - Restraints","rows":9},{"name":"Frame Loads - Distributed","rows":5},{"name":"Area Loads - Uniform","rows":25},{"name":"Joint Loads - Force","rows":0}],"next":"Edit the rows in Excel (keep the first three rows of each sheet: the TABLE title, the field names and the units), save, then File > Import > Tables from Excel in the Modeler."}
```

### ok: tool import_tables_excel reads the workbook back into the same model

```json
{"read":["Tower and Base Story Definitions: 1 row","Story Definitions: 4 rows","Grid Definitions - Grid Lines: 8 rows","Material Properties - Concrete Data: 2 rows","Frame Section Property Definitions - Concrete Rectangular: 7 rows","Slab Property Definitions: 5 rows","Wall Property Definitions: 2 rows","Load Pattern Definitions: 3 rows","Load Combination Definitions: 1 row","Point Object Connectivity: 9 rows","Frame Object Connectivity: 21 rows","Area Object Connectivity: 5 rows","Frame Assignments - Section Properties: 71 rows","Area Assignments - Section Properties: 14 rows","Joint Assignments - Restraints: 9 rows","Frame Loads - Distributed: 5 rows","Area Loads - Uniform: 25 rows","Joint Loads - Force: 0 rows"],"notes":[],"checks":[]}
```

### ok: tool import_tables_file adds the model's own tables to it and, ignoring what it has, changes nothing

```json
{"mode":"Add to Existing Model","read":["Tower and Base Story Definitions: 1 row","Story Definitions: 4 rows","Grid Definitions - Grid Lines: 8 rows","Material Properties - Concrete Data: 2 rows","Frame Section Property Definitions - Concrete Rectangular: 7 rows","Slab Property Definitions: 5 rows","Wall Property Definitions: 2 rows","Load Pattern Definitions: 3 rows","Load Combination Definitions: 1 row","Point Object Connectivity: 9 rows","Frame Object Connectivity: 21 rows","Area Object Connectivity: 5 rows","Frame Assignments - Section Properties: 71 rows","Area Assignments - Section Properties: 14 rows","Joint Assignments - Restraints: 9 rows","Frame Loads - Distributed: 5 rows","Area Loads - Uniform: 25 rows","Joint Loads - Force: 0 rows"],"notes":["Tower and Base Story Definitions: the model's base was kept.","Story Definitions: 4 rows with a name the model has, the model's kept and the file's left out.","Grid Definitions - Grid Lines: 8 rows with a name the model has, the model's kept and the file's left out.","Material Properties - Concrete Data: 2 rows with a name the model has, the model's kept and the file's left out.","Frame Section Property Definitions - Concrete Rectangular: 7 rows with a name the model has, the model's kept and the file's left out.","Slab Property Definitions: 5 rows with a name the model has, the model's kept and the file's left out.","Wall Property Definitions: 2 rows with a name the model has, the model's kept and the file's left out.","Load Pattern Definitions: 3 rows with a name the model has, the model's kept and the file's left out.","Load Combination Definitions: 3 rows with a name the model has, the model's kept and the file's left out.","Point Object Connectivity: 9 joints at the place of one of the model's, the model's kept and the file's left out.","Frame Object Connectivity: 21 objects at the place of one of the model's, the model's kept and the file's left out.","Area Object Connectivity: 5 objects at the place of one of the model's, the model's kept and the file's left out."],"checks":[]}
```

### ok: tool export_tables_excel writes SAP2000's own tables

```json
{"saved":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\CPM field test SAP2000 tables.xlsx","tables":[{"name":"Program Control","rows":1},{"name":"Active Degrees Of Freedom","rows":1},{"name":"Coordinate Systems","rows":1},{"name":"Grid Lines","rows":13},{"name":"Material Properties 01 - General","rows":4},{"name":"Material Properties 02 - Basic Mechanical Properties","rows":4},{"name":"Material Properties 03A - Steel Data","rows":1},{"name":"Material Properties 03B - Concrete Data","rows":2},{"name":"Material Properties 03E - Rebar Data","rows":1},{"name":"Material Properties 08B - Hysteresis Parameters - Concrete","rows":1},{"name":"Material Properties 09 - Acceptance Criteria","rows":3},{"name":"Frame Section Properties 01 - General","rows":10},{"name":"Link Property Definitions 01 - General","rows":1},{"name":"Link Property Definitions 02 - Linear","rows":1},{"name":"Area Section Properties","rows":7},{"name":"Joint Coordinates","rows":40},{"name":"Connectivity - Frame","rows":71},{"name":"Connectivity - Area","rows":14},{"name":"Frame Section Assignments","rows":71},{"name":"Area Section Assignments","rows":14},{"name":"Joint Restraint Assignments","rows":9},{"name":"Frame Insertion Point Assignments","rows":40},{"name":"Constraint Definitions - Diaphragm","rows":4},{"name":"Joint Constraint Assignments","rows":31},{"name":"Groups 1 - Definitions","rows":5},{"name":"Groups 2 - Assignments","rows":95},{"name":"Load Pattern Definitions","rows":3},{"name":"Frame Loads - Distributed","rows":5},{"name":"Area Loads - Uniform","rows":25},{"name":"Function - Response Spectrum - User","rows":2},{"name":"Function - Time History - User","rows":5},{"name":"Function - Power Spectral Density - User","rows":2},{"name":"Function - Steady State - User","rows":2},{"name":"Load Case Definitions","rows":4},{"name":"Case - Static 1 - Load Assignments","rows":3},{"name":"Case - Modal 1 - General","rows":1},{"name":"Combination Definitions","rows":3},{"name":"Tendon Section Definitions","rows":1},{"name":"Rebar Sizes","rows":17},{"name":"Mass Source","rows":1}],"next":"In SAP2000: File > Import > Excel Spreadsheet (.xlsx), choose this file."}
```

### ok: tool import_tables_excel refuses a file that is not there

```json
refused as it should: There is no file %USERPROFILE%\AppData\Local\CsiProMax\Field test\SAP2000 2026-12-15 112942\no such workbook.xlsx.
```

### ok: tool export_e2k writes the .e2k in the units asked, the model unchanged

```json
{"saved":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\CPM export check.e2k","units":"N, mm, C"}
```

### ok: tool export_tables_file writes the tables as text

```json
{"saved":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\CPM export check tables.txt","tables":[{"name":"Tower and Base Story Definitions","rows":1},{"name":"Story Definitions","rows":4},{"name":"Grid Definitions - Grid Lines","rows":8},{"name":"Material Properties - Concrete Data","rows":2},{"name":"Frame Section Property Definitions - Concrete Rectangular","rows":7},{"name":"Slab Property Definitions","rows":5},{"name":"Wall Property Definitions","rows":2},{"name":"Load Pattern Definitions","rows":3},{"name":"Load Combination Definitions","rows":3},{"name":"Point Object Connectivity","rows":9},{"name":"Frame Object Connectivity","rows":21},{"name":"Area Object Connectivity","rows":5},{"name":"Frame Assignments - Section Properties","rows":71},{"name":"Area Assignments - Section Properties","rows":14},{"name":"Joint Assignments - Restraints","rows":9},{"name":"Frame Loads - Distributed","rows":5},{"name":"Area Loads - Uniform","rows":25}]}
```

### ok: tool export_tables_file writes the tables as XML

```json
{"saved":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\CPM export check tables.xml","tables":[{"name":"Tower and Base Story Definitions","rows":1},{"name":"Story Definitions","rows":4},{"name":"Grid Definitions - Grid Lines","rows":8},{"name":"Material Properties - Concrete Data","rows":2},{"name":"Frame Section Property Definitions - Concrete Rectangular","rows":7},{"name":"Slab Property Definitions","rows":5},{"name":"Wall Property Definitions","rows":2},{"name":"Load Pattern Definitions","rows":3},{"name":"Load Combination Definitions","rows":3},{"name":"Point Object Connectivity","rows":9},{"name":"Frame Object Connectivity","rows":21},{"name":"Area Object Connectivity","rows":5},{"name":"Frame Assignments - Section Properties","rows":71},{"name":"Area Assignments - Section Properties","rows":14},{"name":"Joint Assignments - Restraints","rows":9},{"name":"Frame Loads - Distributed","rows":5},{"name":"Area Loads - Uniform","rows":25}]}
```

### ok: tool write_export_file writes the page's geometry file

```json
{"saved":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\CPM export check.obj","bytes":32}
```

### ok: tool write_export_file says no to a file type it does not write

```json
refused as it should: write_export_file writes only .dxf, .dwg, .igs, .iges, .stl, .obj, .ifc, .sdnf, .stp, .step, .html, .htm, .mtl, .xml files, not .exe.
```

### ok: tool write_picture_file writes the captured picture

```json
{"saved":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\CPM capture check.bmp","bytes":4}
```

### ok: tool write_picture_file says no to a file type it does not write

```json
refused as it should: write_picture_file writes only .bmp, .dib, .jpg, .jpeg, .jpe, .jfif, .gif, .tif, .tiff, .png, .emf, .pdf, .dxf files, not .exe.
```

### ok: tool set_project_information

```json
{"fields":[{"group":"Project Information","label":"Client Name","key":"ClientName","value":"CPM client"},{"group":"Project Information","label":"Project Name*","key":"ProjectName","value":""},{"group":"Project Information","label":"Project Number","key":"ProjectNum","value":""},{"group":"Company Information","label":"Company Name","key":"CompanyName","value":"CPM company"},{"group":"Company Information","label":"Company Logo","key":"CompanyLogo","value":""},{"group":"Company Information","label":"Engineer","key":"Engineer","value":""},{"group":"Company Information","label":"Checker","key":"Checker","value":""},{"group":"Company Information","label":"Supervisor","key":"Supervisor","value":""},{"group":"Model Information","label":"Model GUID","key":"ModelGUID","value":""},{"group":"Model Information","label":"Model Name*","key":"ModelName","value":"CPM field test"},{"group":"Model Information","label":"Model Description","key":"ModelDesc","value":""},{"group":"Model Information","label":"Revision Number*","key":"RevisionNum","value":"0"},{"group":"Model Information","label":"Issue Number","key":"IssueNum","value":""}],"log":"ETABS Plus 23.2.0 File saved as default.EDB at 11/25/2026 12:56:59 AM"}
```

### ok: tool project_information reads back what set_project_information wrote

```json
{"fields":[{"group":"Project Information","label":"Client Name","key":"ClientName","value":"CPM client"},{"group":"Project Information","label":"Project Name*","key":"ProjectName","value":""},{"group":"Project Information","label":"Project Number","key":"ProjectNum","value":""},{"group":"Company Information","label":"Company Name","key":"CompanyName","value":"CPM company"},{"group":"Company Information","label":"Company Logo","key":"CompanyLogo","value":""},{"group":"Company Information","label":"Engineer","key":"Engineer","value":""},{"group":"Company Information","label":"Checker","key":"Checker","value":""},{"group":"Company Information","label":"Supervisor","key":"Supervisor","value":""},{"group":"Model Information","label":"Model GUID","key":"ModelGUID","value":""},{"group":"Model Information","label":"Model Name*","key":"ModelName","value":"CPM field test"},{"group":"Model Information","label":"Model Description","key":"ModelDesc","value":""},{"group":"Model Information","label":"Revision Number*","key":"RevisionNum","value":"0"},{"group":"Model Information","label":"Issue Number","key":"IssueNum","value":""}],"log":"ETABS Plus 23.2.0 File saved as default.EDB at 11/25/2026 12:56:59 AM"}
```

### ok: tool set_comments_and_log keeps the log with the model

```json
{"log":"CPM log check"}
```

### ok: tool set_project_information puts the fields back

```json
{"fields":[{"group":"Project Information","label":"Client Name","key":"ClientName","value":""},{"group":"Project Information","label":"Project Name*","key":"ProjectName","value":""},{"group":"Project Information","label":"Project Number","key":"ProjectNum","value":""},{"group":"Company Information","label":"Company Name","key":"CompanyName","value":""},{"group":"Company Information","label":"Company Logo","key":"CompanyLogo","value":""},{"group":"Company Information","label":"Engineer","key":"Engineer","value":""},{"group":"Company Information","label":"Checker","key":"Checker","value":""},{"group":"Company Information","label":"Supervisor","key":"Supervisor","value":""},{"group":"Model Information","label":"Model GUID","key":"ModelGUID","value":""},{"group":"Model Information","label":"Model Name*","key":"ModelName","value":"CPM field test"},{"group":"Model Information","label":"Model Description","key":"ModelDesc","value":""},{"group":"Model Information","label":"Revision Number*","key":"RevisionNum","value":"0"},{"group":"Model Information","label":"Issue Number","key":"IssueNum","value":""}],"log":"CPM log check"}
```

### ok: tool set_comments_and_log puts the log back

```json
{"log":"ETABS Plus 23.2.0 File saved as default.EDB at 11/25/2026 12:56:59 AM"}
```

### ok: tool read_text_file shows the model's text file

```json
{"path":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\CPM export check.e2k","text":"$ File %USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\CPM export check.e2k saved 12/15/2026 11:30:31 AM\r\n\r\n$ PROGRAM INFORMATION\r\n  PROGRAM  \"ETABS\"  VERSION  \"23.2.0\"\r\n\r\n$ CONTROLS\r\n  UNITS  \"N\"  \"mm\"  \"C\"\r\n  TITLE2  \"CPM field test\"\r\n  PREFERENCE  MERGETOL 1\r\n  RLLF  METHOD \"ASCE7-10\"  USEDEFAULTMIN \"YES\"\r\n\r\n$ STORIES - IN SEQUENCE FROM TOP\r\n  STORY  \"CPM-Roof\"  HEIGHT  3100\r\n  STORY  \"Story3\"  HEIGHT  3200\r\n  STORY  \"Story2\"  HEIGHT  3200\r\n  STORY  \"Story1\"  HEIGHT  3200\r\n  STORY  \"Base\"  ELEV  0\r\n\r\n$ GRIDS\r\n  GRIDSYSTEM  \"G1\"  TYPE  \"CARTESIAN\"  BUBBLESIZE  1250\r\n  GRID  \"G1\"  LABEL  \"A\"  DIR  \"X\"  COORD  0  VISIBLE  \"Yes\"  BUBBLELOC  \"End\"\r\n  GRID  \"G1\"  LABEL  \"B\"  DIR  \"X\"  COORD  6000  VISIBLE  \"Yes\"  BUBBLELOC  \"End\"\r\n  GRID  \"G1\"  LABEL  \"C\"  DIR  \"X\"  COORD  12000  VISIBLE  \"Yes\"  BUBBLELOC  \"End\"\r\n  GRID  \"G1\"  LABEL  \"1\"  DIR  \"Y\"  COORD  0  VISIBLE  \"Yes\"  BUBBLELOC  \"Start\"\r\n  GRID  \"G1\"  LABEL  \"2\"  DIR  \"Y\"  COORD  5000  VISIBLE  \"Yes\"  BUBBLELOC  \"Start\"\r\n  GRID  \"G1\"  LABEL  \"3\"  DIR  \"Y\"  COORD  10000  VISIBLE  \"Yes\"  BUBBLELOC  \"Start\"\r\n  GRID  \"G1\"  LABEL  \"CPM-X\"  DIR  \"X\"  COORD  18000  VISIBLE  \"Yes\"  BUBBLELOC  \"End\"\r\n  GRID  \"G1\"  LABEL  \"CPM-Y\"  DIR  \"Y\"  COORD  15000  VISIBLE  \"Yes\"  BUBBLELOC  \"Start\"\r\n\r\n$ DIAPHRAGM NAMES\r\n  DIAPHRAGM  \"D1\"  TYPE  RIGID\r\n\r\n$ MATERIAL PROPERTIES\r\n  MATERIAL  \"S355\"  TYPE  \"Steel\"  GRADE  \"S355\"  WEIGHTPERVOLUME  7.697286E-05\r\n  MATERIAL  \"S355\"  SYMTYPE  \"Isotropic\"  E  210000  U  0.3  A  1.1699999959091656E-05\r\n  MATERIAL  \"S355\"  FY  355  FU  510  FYE  390.5  FUE  561\r\n  MATERIAL  \"S355\"  HYSTYPE  \"Kinematic\"  SSTYPE  \"Simple\"  STRAINATHARDENING  0.015  STRAINATMAXSTRESS  0.11  STRAINATRUPTURE  0.17  FINALSLOPE  -0.1  IOTENSION  0.01  LSTENSION  0.02  CPTENSION  0.05  IOCOMPRESSION  0.005  LSCOMPRESSION  0.01  CPCOMPRESSION  0.02\r\n  MATERIAL  \"C30/37\"  TYPE  \"Concrete\"  GRADE  \"C30/37\"  WEIGHTPERVOLUME  2.4992619E-05\r\n  MATERIAL  \"C30/37\"  SYMTYPE  \"Isotropic\"  E  33000  U  0.2  A  9.999999747378752E-06\r\n  MATERIAL  \"C30/37\"  FC  30\r\n  MATERIAL  \"C30/37\"  TIMEDEPCONCCODE  \"CEBFIP90\"\r\n  MATERIAL  \"C30/37\"  HYSTYPE  \"Concrete\"  ENERGYDEGFACT  0  SSTYPE  \"Mander\"  STRAINATFC  0.00181818  STRAINATULTIMATE  0.005  FINALSLOPE  -0.1  IOTENSION  0.01  LSTENSION  0.02  CPTENSION  0.05  IOCOMPRESSION  0.003  LSCOMPRESSION  0.006  CPCOMPRESSION  0.015\r\n  MATERIAL  \"DefaultRebar_500\"  TYPE  \"Rebar\"  GRADE  \"Grade 500\"  WEIGHTPERVOLUME  7.7E-05\r\n  MATERIAL  \"DefaultRebar_500\"  SYMTYPE  \"Uniaxial\"  E  200000  A  1.2000000424450263E-05\r\n  MATERIAL  \"DefaultRebar_500\"  FY  500  FU  630  FYE  550  FUE  690\r\n  MATERIAL  \"DefaultRebar_500\"  HYSTYPE  \"Kinematic\"  SSTYPE  \"Simple\"  STRAINATHARDENING  0.01  STRAINATULTIMATE  0.1  FINALSLOPE  -0.1  IOTENSION  0.01  LSTENSION  0.02  CPTENSION  0.05  IOCOMPRESSION  0.005  LSCOMPRESSION  0.01  CPCOMPRESSION  0.02\r\n  MATERIAL  \"CPM-C35\"  TYPE  \"Concrete\"  GRADE  \"CPM-C35\"  WEIGHTPERVOLUME  2.5E-05\r\n  MATERIAL  \"CPM-C35\"  SYMTYPE  \"Isotropic\"  E  32000  U  0.2  A  9.9E-06\r\n  MATERIAL  \"CPM-C35\"  FC  35\r\n\r\n$ REBAR DEFINITIONS\r\n  REBARDEFINITION  \"6\"  AREA  28.299999 DIA  6\r\n  REBARDEFINITION  \"8\"  AREA  50.3 DIA  8\r\n  REBARDEFINITION  \"10\"  AREA  78.5 DIA  10\r\n  REBARDEFINITION  \"12\"  AREA  113.099995 DIA  12\r\n  REBARDEFINITION  \"14\"  AREA  153.9 DIA  14\r\n  REBARDEFINITION  \"16\"  AREA  201.1 DIA  16\r\n  REBARDEFINITION  \"18\"  AREA  254.5 DIA  18\r\n  REBARDEFINITION  \"20\"  AREA  314.2 DIA  20\r\n  REBARDEFINITION  \"22\"  AREA  380.1 DIA  22\r\n  REBARDEFINITION  \"25\"  AREA  490.9 DIA  25\r\n  REBARDEFINITION  \"26\"  AREA  530.9 DIA  26\r\n  REBARDEFINITION  \"28\"  AREA  615.8 DIA  28\r\n  REBARDEFINITION  \"32\"  AREA  804.2 DIA  32\r\n  REBARDEFINITION  \"36\"  AREA  1017.9001 DIA  36\r\n  REBARDEFINITION  \"40\"  AREA  1256.6 DIA  40\r\n  REBARDEFINITION  \"50\"  AREA  1963.5 DIA  50\r\n  REBARDEFINITION  \"CPM16\"  AREA  201  DIA  16\r\n\r\n$ FRAME SECTIONS\r\n  FRAMESECTION  \"SteelCol\"  MATERIAL  \"S355\"  SHAPE  \"Steel I/Wide Flange\"  D  500  B  500  TF  25  TW  12.5\r\n  FRAMESECTION  \"SteelBm\"  MATERIAL  \"S355\"  SHAPE  \"Steel I/Wide Flange\"  D  500  B  166.66667  TF  12.5  TW  6.25\r\n  FRAMESECTION  \"ConcCol\"  MATERIAL  \"C30/37\"  SHAPE  \"Concrete Rectangular\"  D  375  B  375\r\n  FRAMESECTION  \"ConcBm\"  MATERIAL  \"C30/37\"  SHAPE  \"Concrete Rectangular\"  D  500  B  375\r\n  FRAMESECTION  \"ConcCol1\"  MATERIAL  \"C30/37\"  SHAPE  \"Concrete Rectangular\"  D  300  B  300\r\n  FRAMESECTION  \"ConcBm1\"  MATERIAL  \"C30/37\"  SHAPE  \"Concrete Tee\"  D  600  B  966.66664  TF  200  TW  300  TWB  300  IGNOREFLANGEAREA  \"Yes\"\r\n  FRAMESECTION  \"C500x500\"  MATERIAL  \"C30/37\"  SHAPE  \"Concrete Rectangular\"  D  500  B  500\r\n  FRAMESECTION  \"B300x600\"  MATERIAL  \"C30/37\"  SHAPE  \"Concrete Rectangular\"  D  600  B  300\r\n  FRAMESECTION  \"CPM-C400\"  MATERIAL  \"CPM-C35\"  SHAPE  \"Concrete Rectangular\"  D  400  B  400\r\n  FRAMESECTION  \"CPM-B250x500\"  MATERIAL  \"CPM-C35\"  SHAPE  \"Concrete Rectangular\"  D  500  B  250\r\n\r\n$ CONCRETE SECTIONS\r\n  CONCRETESECTION  \"ConcBm\"  LONGBARMATERIAL \"DefaultRebar_500\"  CONFINEBARMATERIAL \"DefaultRebar_500\"  TYPE \"Beam\"  COVERTOP 60 COVERBOTTOM 60 ATI 0 ABI 0 ATJ 0 ABJ 0\r\n  CONCRETESECTION  \"ConcCol1\"  LONGBARMATERIAL \"DefaultRebar_500\"  CONFINEBARMATERIAL \"DefaultRebar_500\"  TYPE \"Column\"  PATTERN \"R-5-3\"  TRANSREINF \"TIES\"  DESIGNCHECK \"DESIGN\"  COVER 40 LONGBARAREA 314.2 CONFINEBARAREA 78.5 CONFINEBARSPACING 150 NUMCONFINEBARS3 3 NUMCONFINEBARS2 3\r\n  CONCRETESECTION  \"ConcBm1\"  LONGBARMATERIAL \"DefaultRebar_500\"  CONFINEBARMATERIAL \"DefaultRebar_500\"  TYPE \"Beam\"  COVERTOP 60 COVERBOTTOM 60 ATI 0 ABI 0 ATJ 0 ABJ 0\r\n  CONCRETESECTION  \"C500x500\"  LONGBARMATERIAL  \"DefaultRebar_500\"  CONFINEBARMATERIAL  \"DefaultRebar_500\"  TYPE  \"Column\"  PATTERN  \"R-5-3\"  TRANSREINF  \"TIES\"  DESIGNCHECK  \"DESIGN\"  COVER  40  LONGBARAREA  314.2  CONFINEBARAREA  78.5  CONFINEBARSPACING  150  NUMCONFINEBARS3  3  NUMCONFINEBARS2  3\r\n  CONCRETESECTION  \"B300x600\"  LONGBARMATERIAL  \"DefaultRebar_500\"  CONFINEBARMATERIAL  \"DefaultRebar_500\"  TYPE  \"Beam\"  COVERTOP  60  COVERBOTTOM  60  ATI  0  ABI  0  ATJ  0  ABJ  0\r\n  CONCRETESECTION  \"CPM-C400\"  LONGBARMATERIAL  \"DefaultRebar_500\"  CONFINEBARMATERIAL  \"DefaultRebar_500\"  TYPE  \"Column\"  PATTERN  \"R-5-3\"  TRANSREINF  \"TIES\"  DESIGNCHECK  \"DESIGN\"  COVER  40  LONGBARAREA  314.2  CONFINEBARAREA  78.5  CONFINEBARSPACING  150  NUMCONFINEBARS3  3  NUMCONFINEBARS2  3\r\n  CONCRETESECTION  \"CPM-B250x500\"  LONGBARMATERIAL  \"DefaultRebar_500\"  CONFINEBARMATERIAL  \"DefaultRebar_500\"  TYPE  \"Beam\"  COVERTOP  60  COVERBOTTOM  60  ATI  0  ABI  0  ATJ  0  ABJ  0\r\n  CONCRETESECTION  \"ConcCol\"  LONGBARMATERIAL  \"DefaultRebar_500\"  CONFINEBARMATERIAL  \"DefaultRebar_500\"  TYPE  \"Column\"  PATTERN  \"R-5-3\"  TRANSREINF  \"TIES\"  DESIGNCHECK  \"DESIGN\"  COVER  45  LONGBARAREA  314.2  CONFINEBARAREA  78.5  CONFINEBARSPACING  150  NUMCONFINEBARS3  3  NUMCONFINEBARS2  3\r\n\r\n$ TENDON SECTIONS\r\n  TENDONSECTION  \"Tendon1\"  MATERIAL  \" \"  STRANDAREA  98.70948\r\n\r\n$ SLAB PROPERTIES\r\n  SHELLPROP  \"Slab1\"  PROPTYPE  \"Slab\"  MATERIAL  \"C30/37\"  MODELINGTYPE  \"ShellThin\"  SLABTYPE  \"Slab\"  SLABTHICKNESS  200\r\n  SHELLPROP  \"Plank1\"  PROPTYPE  \"Slab\"  MATERIAL  \"C30/37\"  MODELINGTYPE  \"Membrane\"  ONEWAYLOADDIST  \"Yes\"  SLABTYPE  \"Slab\"  SLABTHICKNESS  200\r\n  SHELLPROP  \"Drop1\"  PROPTYPE  \"Slab\"  MATERIAL  \"C30/37\"  MODELINGTYPE  \"ShellThin\"  SLABTYPE  \"Drop\"  SLABTHICKNESS  350\r\n  SHELLPROP  \"S200\"  PROPTYPE  \"Slab\"  MATERIAL  \"C30/37\"  MODELINGTYPE  \"ShellThin\"  SLABTYPE  \"Slab\"  SLABTHICKNESS  200\r\n  SHELLPROP  \"CPM-S180\"  PROPTYPE  \"Slab\"  MATERIAL  \"CPM-C35\"  MODELINGTYPE  \"ShellThin\"  SLABTYPE  \"Slab\"  SLABTHICKNESS  180\r\n\r\n$ DECK PROPERTIES\r\n  SHELLPROP  \"Deck1\"  PROPTYPE  \"Deck\"  DECKTYPE  \"Filled\"  CONCMATERIAL  \"C30/37\"  DECKMATERIAL  \"S355\"  DECKSLABDEPTH  87.5  DECKRIBDEPTH  75  DECKRIBWIDTHTOP  175  DECKRIBWIDTHBOTTOM  125  DECKRIBSPACING  300  DECKSHEARTHICKNESS  1  DECKUNITWEIGHT  0.0001101246  SHEARSTUDDIAM  19  SHEARSTUDHEIGHT  150  SHEARSTUDFU  400\r\n\r\n$ WALL PROPERTIES\r\n  SHELLPROP  \"Wall1\"  PROPTYPE  \"Wall\"  MATERIAL  \"C30/37\"  MODELINGTYPE  \"ShellThin\"  WALLTHICKNESS  250\r\n  SHELLPROP  \"CPM-W200\"  PROPTYPE  \"Wall\"  MATERIAL  \"CPM-C35\"  MODELINGTYPE  \"ShellThin\"  WALLTHICKNESS  200\r\n\r\n$ LINK PROPERTIES\r\n  LINKPROP  \"Link1\"  TYPE \"LINEAR\"\r\n  LINKPROP  \"Link1\"  DOF \"U1\"\r\n  LINKPROP  \"Link1\"  U1STIFF 1\r\n\r\n$ PANEL ZONE PROPERTIES\r\n  PANELZONE  \"PZone1\"  PZENDOFFSETSRIGID  \"Yes\"  PZACTIVEDIRECTIONS  \"Major\"  PZTYPE  \"From Column\"\r\n  PANELZONE  \"PZone1\"  PZDOUBLER  0\r\n\r\n$ PIER/SPANDREL NAMES\r\n  PIERNAME  \"P1\"\r\n  SPANDRELNAME  \"S1\"\r\n\r\n$ POINT COORDINATES\r\n  POINT  \"1\"  0  0\r\n  POINT  \"2\"  0  5000\r\n  POINT  \"3\"  0  10000\r\n  POINT  \"4\"  6000  0\r\n  POINT  \"5\"  6000  5000\r\n  POINT  \"6\"  6000  10000\r\n  POINT  \"7\"  12000  0\r\n  POINT  \"8\"  12000  5000\r\n  POINT  \"9\"  12000  10000\r\n\r\n$ LINE CONNECTIVITIES\r\n  LINE  \"C1\"  COLUMN  \"1\"  \"1\"  1\r\n  LINE  \"C2\"  COLUMN  \"2\"  \"2\"  1\r\n  LINE  \"C3\"  COLUMN  \"3\"  \"3\"  1\r\n  LINE  \"C4\"  COLUMN  \"4\"  \"4\"  1\r\n  LINE  \"C5\"  COLUMN  \"5\"  \"5\"  1\r\n  LINE  \"C6\"  COLUMN  \"6\"  \"6\"  1\r\n  LINE  \"C7\"  COLUMN  \"7\"  \"7\"  1\r\n  LINE  \"C8\"  COLUMN  \"8\"  \"8\"  1\r\n  LINE  \"C9\"  COLUMN  \"9\"  \"9\"  1\r\n  LINE  \"B1\"  BEAM  \"1\"  \"4\"  0\r\n  LINE  \"B2\"  BEAM  \"4\"  \"7\"  0\r\n  LINE  \"B3\"  BEAM  \"2\"  \"5\"  0\r\n  LINE  \"B4\"  BEAM  \"5\"  \"8\"  0\r\n  LINE  \"B5\"  BEAM  \"3\"  \"6\"  0\r\n  LINE  \"B6\"  BEAM  \"6\"  \"9\"  0\r\n  LINE  \"B7\"  BEAM  \"1\"  \"2\"  0\r\n  LINE  \"B8\"  BEAM  \"2\"  \"3\"  0\r\n  LINE  \"B9\"  BEAM  \"4\"  \"5\"  0\r\n  LINE  \"B10\"  BEAM  \"5\"  \"6\"  0\r\n  LINE  \"B11\"  BEAM  \"7\"  \"8\"  0\r\n  LINE  \"B12\"  BEAM  \"8\"  \"9\"  0\r\n\r\n$ AREA CONNECTIVITIES\r\n  AREA  \"F1\"  FLOOR  4  \"1\"  \"4\"  \"5\"  \"2\"  0  0  0  0\r\n  AREA  \"F2\"  FLOOR  4  \"2\"  \"5\"  \"6\"  \"3\"  0  0  0  0\r\n  AREA  \"F3\"  FLOOR  4  \"4\"  \"7\"  \"8\"  \"5\"  0  0  0  0\r\n  AREA  \"F4\"  FLOOR  4  \"5\"  \"8\"  \"9\"  \"6\"  0  0  0  0\r\n  AREA  \"W1\"  PANEL  4  \"8\"  \"7\"  \"7\"  \"8\"  1  1  0  0\r\n\r\n$ POINT ASSIGNS\r\n  POINTASSIGN  \"1\"  \"Base\"  RESTRAINT  \"UX UY UZ RX RY RZ\"\r\n  POINTASSIGN  \"2\"  \"Base\"  RESTRAINT  \"UX UY UZ RX RY RZ\"\r\n  POINTASSIGN  \"3\"  \"Base\"  RESTRAINT  \"UX UY UZ RX RY RZ\"\r\n  POINTASSIGN  \"4\"  \"Base\"  RESTRAINT  \"UX UY UZ RX RY RZ\"\r\n  POINTASSIGN  \"5\"  \"Base\"  RESTRAINT  \"UX UY UZ RX RY RZ\"\r\n  POINTASSIGN  \"6\"  \"Base\"  RESTRAINT  \"UX UY UZ RX RY RZ\"\r\n  POINTASSIGN  \"7\"  \"Base\"  RESTRAINT  \"UX UY UZ RX RY RZ\"\r\n  POINTASSIGN  \"8\"  \"Base\"  RESTRAINT  \"UX UY UZ RX RY RZ\"\r\n  POINTASSIGN  \"9\"  \"Base\"  RESTRAINT  \"UX UY UZ RX RY RZ\"\r\n  POINTASSIGN  \"1\"  \"CPM-Roof\"  USERJOINT  \"Yes\"\r\n\r\n$ LINE ASSIGNS\r\n  LINEASSIGN  \"C1\"  \"Story1\"  SECTION  \"C500x500\"  MINNUMSTA  3  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"C2\"  \"Story1\"  SECTION  \"C500x500\"  MINNUMSTA  3  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"C3\"  \"Story1\"  SECTION  \"C500x500\"  MINNUMSTA  3  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"C4\"  \"Story1\"  SECTION  \"C500x500\"  MINNUMSTA  3  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"C5\"  \"Story1\"  SECTION  \"C500x500\"  MINNUMSTA  3  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"C6\"  \"Story1\"  SECTION  \"C500x500\"  MINNUMSTA  3  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"C7\"  \"Story1\"  SECTION  \"C500x500\"  MINNUMSTA  3  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"C8\"  \"Story1\"  SECTION  \"C500x500\"  MINNUMSTA  3  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"C9\"  \"Story1\"  SECTION  \"C500x500\"  MINNUMSTA  3  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B1\"  \"Story1\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B2\"  \"Story1\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B3\"  \"Story1\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B4\"  \"Story1\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B5\"  \"Story1\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B6\"  \"Story1\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B7\"  \"Story1\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B8\"  \"Story1\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B9\"  \"Story1\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B10\"  \"Story1\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B11\"  \"Story1\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B12\"  \"Story1\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"C1\"  \"Story2\"  SECTION  \"C500x500\"  MINNUMSTA  3  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"C2\"  \"Story2\"  SECTION  \"C500x500\"  MINNUMSTA  3  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"C3\"  \"Story2\"  SECTION  \"C500x500\"  MINNUMSTA  3  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"C4\"  \"Story2\"  SECTION  \"C500x500\"  MINNUMSTA  3  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"C5\"  \"Story2\"  SECTION  \"C500x500\"  MINNUMSTA  3  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"C6\"  \"Story2\"  SECTION  \"C500x500\"  MINNUMSTA  3  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"C7\"  \"Story2\"  SECTION  \"C500x500\"  MINNUMSTA  3  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"C8\"  \"Story2\"  SECTION  \"C500x500\"  MINNUMSTA  3  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"C9\"  \"Story2\"  SECTION  \"C500x500\"  MINNUMSTA  3  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B1\"  \"Story2\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B2\"  \"Story2\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B3\"  \"Story2\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B4\"  \"Story2\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B5\"  \"Story2\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B6\"  \"Story2\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B7\"  \"Story2\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B8\"  \"Story2\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B9\"  \"Story2\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B10\"  \"Story2\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B11\"  \"Story2\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B12\"  \"Story2\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"C1\"  \"Story3\"  SECTION  \"C500x500\"  MINNUMSTA  3  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"C2\"  \"Story3\"  SECTION  \"C500x500\"  MINNUMSTA  3  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"C3\"  \"Story3\"  SECTION  \"C500x500\"  MINNUMSTA  3  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"C4\"  \"Story3\"  SECTION  \"C500x500\"  MINNUMSTA  3  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"C5\"  \"Story3\"  SECTION  \"C500x500\"  MINNUMSTA  3  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"C6\"  \"Story3\"  SECTION  \"C500x500\"  MINNUMSTA  3  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"C7\"  \"Story3\"  SECTION  \"C500x500\"  MINNUMSTA  3  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"C8\"  \"Story3\"  SECTION  \"C500x500\"  MINNUMSTA  3  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"C9\"  \"Story3\"  SECTION  \"C500x500\"  MINNUMSTA  3  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B1\"  \"Story3\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B2\"  \"Story3\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B3\"  \"Story3\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B4\"  \"Story3\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B5\"  \"Story3\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B6\"  \"Story3\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B7\"  \"Story3\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B8\"  \"Story3\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B9\"  \"Story3\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B10\"  \"Story3\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B11\"  \"Story3\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\r\n  LINEASSIGN  \"B12\"  \"Story3\"  SECTION  \"B300x600\"  CARDINALPT  8  MAXSTASPC  500  AUTOMESH  \"YES\"  MESHATINTERSECTIONS  \"YES\"\...
```

### ok: tool write_report_file writes the report to Word

```json
{"saved":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\CPM export check report.docx","bytes":4581}
```

### ok: tool write_report_file writes the report's XML contents file

```json
{"saved":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\CPM export check report.xml","bytes":114}
```

### ok: tool read_report_contents reads the contents file back

```json
{"path":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\CPM export check report.xml","text":"<ReportContents Name=\"User Report 1\"><Item Name=\"Definitions/Loads/Load Patterns\" Include=\"Yes\"/></ReportContents>"}
```

### ok: the Modeler's window opens on a scratch model, with the AI chat (134 s)

```json
{"checked_items":591,"form_pictures":0}
```

### ok: Modeler window with the AI chat, the Modeler page opens live on the scratch model

```json
26 frames, 4 areas
```

### ok: Modeler window with the AI chat, the chat tab is there (AI chat on)

```json
shown
```

### ok: Modeler window with the AI chat, Define > Frame Sections: a section is added through the form

```json
CPM-CHK450 is in the model
```

### ok: Modeler window with the AI chat, Define > Material Properties: a concrete with its design, nonlinear, damping, time dependent and notes forms filled, and undo takes it out

```json
every sub-form reached the model, then undone
```

### ok: Modeler window with the AI chat, Assign > Frame > Releases: a beam pinned at both ends through the form, and undo takes it off

```json
M3 released at both ends of B1@Story1, then undone
```

### ok: Modeler window with the AI chat, Assign > Frame > Hinges: auto hinges at both ends of a beam through the form, and undo takes them off

```json
hinges at 0.05 and 0.95 of B1@Story1, then undone
```

### ok: Modeler window with the AI chat, Assign > Joint > Springs: a point spring goes on the joints of a selected beam, and undo takes it off

```json
on 2 joints, then undone
```

### ok: Modeler window with the AI chat, Assign > Assign Objects to Group: a selected beam goes into a new group, and undo takes it out

```json
in the group, then undone
```

### ok: Modeler window with the AI chat, Draw > Draw Columns: a column is drawn by a click, and Edit > Undo takes it back

```json
drawn, then undone
```

### ok: Modeler window with the AI chat, Draw > Draw Braces and Draw Joints: a brace by two clicks and a joint by one, and Edit > Undo takes each back

```json
a brace drawn and undone; a joint placed and undone
```

### ok: Modeler window with the AI chat, Draw > Draw Links, Dimension Lines, Reference Points and Planes, Area Around Point, Wall Stacks and Developed Elevation, Edit Links, Assign > Link and a curved beam reach the model, and Edit > Undo takes them back

```json
17 changes made on the page and undone
```

### ok: Modeler window with the AI chat, Edit > Replicate, Move and Divide Frames: each form on a selected beam reaches the model, and Edit > Undo takes it back

```json
replicated twice, moved and divided in three, each undone
```

### ok: Modeler window with the AI chat, Define > Reinforcing Bar Sizes and the definition table forms open and reach the model; the menus show only the model's program's items

```json
a bar size added and undone; the Generalized Displacements form opened; each program's menus checked
```

### ok: Modeler window with the AI chat, Analyze > Check Model for Instabilities: the checker behind the window answers, and lists nothing wrong in the sound model

```json
No problems found: nothing here should stop the analysis, and the stiffness check found no mechanism.
```

### ok: Modeler window with the AI chat, Analyze: a finding selects its objects and rings its places

```json
selected and ringed
```

### ok: Modeler window with the AI chat, Define > Load Patterns (the 23.2 program's own form): a seismic pattern takes ASCE 7-16 from Auto Lateral Load, Modify Lateral Load opens its form, and the code's table rows are kept

```json
'ASCE 7-16 Seismic Loading' kept 24 fields, then the pattern was deleted
```

### ok: Modeler window with the AI chat, Edit > Model Text: a combination written in the program's own text goes into the model, and undo takes it out

```json
taken, then undone
```

### ok: Modeler window with the AI chat, File > Open: each program saves its own extension, and a SAP2000 file in a window of the first program asks before converting

```json
saved CPM program check etabs.cpme, CPM program check sap2000.cpms, CPM program check safe.cpmf; the SAP2000 file asked first, then opened converted; the start asks for one of the three programs
```

### ok: Modeler window with the AI chat, the menus follow the program: the model made for sap2000

```json
208 items, 152 only here
```

### ok: Modeler window with the AI chat, the menus follow the program: the model made for safe

```json
100 items, 21 only here
```

### ok: Modeler window with the AI chat, the units at the bottom right, as etabs has them

```json
the menu's five items; U.S. Defaults shows the model in ft, Consistent Units in mm (story height 3 -> 3000), then back to the model's
```

### ok: Modeler window with the AI chat, Set Display Options, as etabs has it

```json
Set View Options: 84 boxes, Openings among them; all ticked draw without an error
```

### ok: Modeler window with the AI chat, the units at the bottom right, as sap2000 has them

```json
16 unit sets; KN, mm, C shows the model in mm (story height 3 -> 3000), then back to the model's
```

### ok: Modeler window with the AI chat, Set Display Options, as sap2000 has it

```json
Display Options: 42 boxes, Openings among them; all ticked draw without an error
```

### ok: Modeler window with the AI chat, the units at the bottom right, as safe has them

```json
the menu's five items; U.S. Defaults shows the model in ft, Consistent Units in mm (story height 3 -> 3000), then back to the model's
```

### ok: Modeler window with the AI chat, Set Display Options, as safe has it

```json
Set View Options: 84 boxes, Openings among them; all ticked draw without an error
```

### ok: Modeler window with the AI chat, Analyze and Draw menus, as the program has them (23.2 pictures)

```json
Analyze 16 items, Draw 24 items, in the program's order and words
```

### ok: Modeler window with the AI chat, Design and Tools menus, as the program has them (23.2 pictures)

```json
Design 12 items, Steel Frame Design 15, Shear Wall Design 13, Tools as the program has them; the steel preferences form (36 rows) set Demand/Capacity Ratio Limit 0.9 in the table and the .e2k, then back
```

### ok: Modeler window with the AI chat, Detailing menu and its rule forms, as the program has them (23.2 pictures)

```json
Detailing 7 items in the program's order and words; Concrete Beam: Bar Selection and Curtailment Rule: 17 fields, 4 sub-forms; Slab/Mat/Footing: Bar Selection and Curtailment Rule: 83 fields, 5 sub-forms; Concrete Column Stack: Bar Layout and Selection Rule: 8 fields, 2 sub-forms; Concrete Wall Stack: Detailing Rules: 7 fields, 1 sub-forms; a wall rule was kept and put back to defaults
```

### ok: Modeler window with the AI chat, Steel Connection Design, Live Load Reduction and design target forms, as the program has them (23.2 pictures)

```json
connection preferences kept; live load reduction kept; a displacement target kept; a time period target kept
```

### ok: Modeler window with the AI chat, Select menu, as the program has it (23.2 pictures), and Select by Object Type selects the beams

```json
menu in order; Object Type > Beams selected all 14 beams, Deselect took them off
```

### ok: Modeler window with the AI chat, Select > Poly selects what lies inside the poly, Deselect > Poly takes it off

```json
Poly selected 27 objects and joints; Deselect > Poly took them all off
```

### ok: Modeler window with the AI chat, View menu, as the program has it (23.2 pictures), and Set Building View Limits hides what is outside

```json
menu in order; the half-width limits showed 18 of 30 objects, Ignore Limits all of them
```

### ok: Modeler window with the AI chat, Options menu, as the program has it (23.2 pictures), and Set Tolerances reaches the model

```json
23 items in order; Maximum Inclination from Vertical for Columns 2 reached the model, then back to the default
```

### ok: Modeler window with the AI chat, menu: File > New Model...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Open...

```json
opened CPM open check.cpme (26 frames)
```

### ok: Modeler window with the AI chat, menu: File > Close...

```json
asks '<model> has changed. Save current changes?' Yes/No/Cancel; Cancel keeps the model
```

### ok: Modeler window with the AI chat, menu: File > Save

```json
Saved %USERPROFILE%\AppData\Local\CsiProMax\Field test\SAP2000 2026-12-15 112942\Modeler window\files 3f8b74\CPM open check.e2k
```

### ok: Modeler window with the AI chat, menu: File > Save As...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Import > ETABS .e2k Text File...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Import > ETABS Database Tables in Excel...

```json
Add to Existing Model took the model's own 26 frames again under new labels (52)
```

### ok: Modeler window with the AI chat, menu: File > Import > ETABS Database Tables in Access...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Import > ETABS Database Tables in Text File...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Import > ETABS Database Tables in XML File...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Import > SAFE .fdb File...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Import > Perform3D Structure File...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Import > Revit .exr File...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Import > .DXF/.DWG File of Architectural Plan...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Import > .DXF File of Architectural Grids...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Import > .DXF File of Floor Plan...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Import > .DXF File of 3D Model...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Import > CIS/2 STEP File...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Import > Steel Detailing Neutral File...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Import > IFC File...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Import > IGES .igs File...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Import > STAAD/STRUDL .std/.gti File...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Export > ETABS .e2k Text File...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Export > ETABS Database Tables to Excel...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Export > ETABS Database Tables to Access...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Export > ETABS Database Tables to Text...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Export > ETABS Database Tables to XML...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Export > Partial ETABS .edb File...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Export > Story as SAFE V12 .f2k File...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Export > Revit .exr File...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Export > .DXF/.DWG File...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Export > CIS/2 STEP File...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Export > Steel Detailing Neutral File...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Export > IFC File...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Export > IGES .igs File...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Export > 3D Printing .stl File...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Export > 3D Image .obj File...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Export > Export Web Graphics...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Export > Perform3D Text File...

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: File > Export > Perform3D Structure File...

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: File > Print Graphics...

```json
the program's Print Graphics window with the page; Print asked for the printer once
```

### ok: Modeler window with the AI chat, menu: File > Create Report > Show Project Report

```json
Project Report: 8 pages.
```

### ok: Modeler window with the AI chat, menu: File > Create Report > Show Summary Report

```json
Summary Report: 3 pages.
```

### ok: Modeler window with the AI chat, menu: File > Create Report > Add New User Report...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Create Report > Advanced > Add New From XML Contents File...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Capture Picture > Entire Screen...

```json
the picture is taken by the Engine's window, then Save Picture As
```

### ok: Modeler window with the AI chat, menu: File > Capture Picture > Main Window...

```json
the picture is taken by the Engine's window, then Save Picture As
```

### ok: Modeler window with the AI chat, menu: File > Capture Picture > Current Window w/ Titlebar...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Capture Picture > Current Window w/o Titlebar...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Capture Picture > Current Window as Enhanced Metafile...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Capture Picture > Current Window as DXF/DWG...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Capture Picture > Current Window as PDF...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Project Information...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Comments and Log...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Show Input/Output Text Files...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Exit

```json
asks to save first; Cancel keeps the window open
```

### ok: Modeler window with the AI chat, menu: Assign > Joint > Restraints...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Joint > Springs...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Joint > Diaphragms...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Joint > Panel Zone...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Joint > Additional Mass...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Joint > Joint Floor Meshing Options...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Section Property...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Property Modifiers...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Releases/Partial Fixity...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > End Length Offsets...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Insertion Point...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Local Axes...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Output Stations...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Tension/Compression Limits...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Hinges...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Line Springs...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Additional Mass...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Pier Label...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Spandrel Label...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Frame Auto Mesh Options...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Frame Floor Meshing Options...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Moment Frame Beam Connection Type...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Column Splice Overwrite...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Nonprismatic Property Parameters...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Material Overwrite...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Column/Brace Rebar Ratio for Creep Analysis...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Floor Cracking...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Shell > Slab Section...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Shell > Deck Section...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Shell > Wall Section...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Shell > Openings...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Shell > Stiffness Modifiers...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Shell > Thickness Overwrites...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Shell > Insertion Point...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Shell > Diaphragms...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Shell > Edge Releases...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Shell > Line Releases...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Shell > Rib Locations...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Shell > Local Axes...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Shell > Area Springs...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Shell > Additional Mass...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Shell > Pier Label...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Shell > Spandrel Label...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Shell > Wall Hinge...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Shell > Reinforcement for Wall Hinge...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Shell > Floor Auto Mesh Options...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Shell > Wall Auto Mesh Options...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Shell > Auto Edge Constraint...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Shell > Material Overwrite...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Shell > Wall Rebar Ratio for Creep Analysis...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Shell > Floor Cracking...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Link > Link Properties...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Link > Local Axes...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Joint Loads > Force...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Joint Loads > Ground Displacement...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Joint Loads > Temperature...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame Loads > Point...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame Loads > Distributed...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame Loads > Temperature...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame Loads > Open Structure Wind Parameters...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Shell Loads > Uniform Load Sets...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Shell Loads > Uniform...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Shell Loads > Non-uniform...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Shell Loads > Temperature...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Shell Loads > Wind Pressure Coefficient...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Assign Objects to Group...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Clear Display of Assigns

```json
Ready
```

### ok: Modeler window with the AI chat, menu: Assign > Copy Assigns

```json
Copied the assignments of B1@Story1, F1@Story1. Assign > Paste Assigns puts them on the selection.
```

### ok: Modeler window with the AI chat, menu: Assign > Paste Assigns > Joint...

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Assign > Paste Assigns > Frame...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Paste Assigns > Shell...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Paste Assigns > Link...

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Define > Material Properties...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Section Properties > Frame Sections...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Section Properties > Slab Sections...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Section Properties > Deck Sections...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Section Properties > Wall Sections...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Section Properties > Reinforcing Bar Sizes...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Section Properties > Link/Support Properties...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Section Properties > Frame/Wall Nonlinear Hinges...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Section Properties > Panel Zone...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Spring Properties > Point Springs...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Spring Properties > Line Springs...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Spring Properties > Area Springs...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Spring Properties > Soil Profiles...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Spring Properties > Isolated Column Footings...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Diaphragms...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Pier Labels...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Spandrel Labels...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Group Definitions...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Section Cuts...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Functions > Response Spectrum...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Functions > Time History...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Generalized Displacements...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Mass Source...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > P-Delta Options...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Load Patterns...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Shell Uniform Load Sets...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Load Cases...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Load Combinations...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Auto Construction Sequence Case...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Walking Vibrations...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Floor Vibrations... > Excitation Sets...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Performance Checks...

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Define > Table Named Sets...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Named Assignment Sets > Frame Modifiers...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Named Assignment Sets > Shell Modifiers...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Named Assignment Sets > Frame Releases...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Draw > Select Object

```json
Ready
```

### ok: Modeler window with the AI chat, menu: Draw > Reshape Object

```json
Click the end of a beam, column or brace, or the corner of a floor or wall, to reshape it on Story2.
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Joint Objects

```json
Click a point to place a joint on Story2, for a support, spring, load or link where no member ends. Or drag a window: one at each grid crossing wholly inside it.
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Beam/Column/Brace Objects > Draw Beam/Column/Brace (Plan, Elev, 3D)

```json
Click the start, then each next point of the beams on Story2. Right click, Enter or Esc ends the line.
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Beam/Column/Brace Objects > Quick Draw Beams/Columns (Plan, Elev, 3D)

```json
Click a grid line between two crossings: a beam fills that span on Story2. Or drag a window: one at each grid line segment wholly inside it.
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Beam/Column/Brace Objects > Quick Draw Columns (Plan, 3D)

```json
Click a grid crossing or a point to place a column on Story2. Or drag a window: one at each grid crossing wholly inside it.
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Beam/Column/Brace Objects > Quick Draw Secondary Beams (Plan, 3D)

```json
Click inside a grid bay: 3 secondary beams parallel to Y fill it on Story2. Or drag a window: one at each grid bay wholly inside it.
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Beam/Column/Brace Objects > Quick Draw Braces (Plan, Elev, 3D)

```json
Click a grid line between two crossings for X bracing in the panel under it, down to the story below, or inside a grid bay for X bracing in the floor's plane, on Story2. Or drag a window: braces in ea
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Floor/Wall Objects > Draw Floor/Wall (Plan, Elev, 3D)

```json
Click the floor's corners in order round it; click the first corner again, double click or press Enter to close it, on Story2.
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Floor/Wall Objects > Draw Rectangular Floor/Wall (Plan, Elev)

```json
Click two opposite corners of the floor on Story2.
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Floor/Wall Objects > Quick Draw Floor/Wall (Plan, Elev, 3D)

```json
Click inside a grid bay: a floor fills it on Story2. Or drag a window: one at each grid bay wholly inside it.
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Floor/Wall Objects > Quick Draw Area Around Point (Plan)

```json
Click a point: a rectangular floor 2000 × 1000 mm is drawn round it on Story2.
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Floor/Wall Objects > Import User Mesh as Shell Object...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Floor/Wall Objects > Draw Walls (Plan)

```json
Click the start, then each next point of the walls on Story2. Right click, Enter or Esc ends the line.
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Floor/Wall Objects > Quick Draw Walls (Plan)

```json
Click a grid line between two crossings: a wall fills that span on Story2. Or drag a window: one at each grid line segment wholly inside it.
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Floor/Wall Objects > Draw Wall Openings (Plan, Elev, 3D)

```json
Click one corner of the opening on a wall in an elevation or the 3-D view, then the opposite corner.
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Links

```json
Click the link's first joint, then its second, in a plan view on Story2 or by points in an elevation or the 3-D view.
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Tendons

```json
Ready
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Slab Rebar

```json
Ready
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Slab Panels

```json
Not drawn: the Engine cannot write slab panels into the model yet, because ETABS's own table for them has not been captured. Nothing was changed.
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Support Lines

```json
Not drawn: the Engine cannot write support lines into the model yet, because ETABS's own table for them has not been captured. Nothing was changed.
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Design Strips

```json
Not drawn: the Engine cannot write support lines into the model yet, because ETABS's own table for them has not been captured. Nothing was changed.
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Grids

```json
Click the grid line's first point in a plan view, then its second: an X or Y grid line goes there, moved by the Plan Offset Normal.
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Dimension Lines

```json
Click the first point the dimension line measures.
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Reference Points

```json
Click a point in a plan view: a reference point goes there (with the Plan Offsets of Properties of Object).
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Reference Planes

```json
Click a story level in a plan or an elevation view: a reference plane goes at its height plus the Vertical Offset Z.
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Section Cut...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Developed Elevation Definition...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Wall Stacks (Plan, Elev, 3D)...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Draw > Auto Draw Cladding...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Line Strain Gauge

```json
Not drawn: the Engine cannot write line strain gauges into the model yet, because ETABS's own table for them has not been captured. Nothing was changed.
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Quad Strain Gauge

```json
Not drawn: the Engine cannot write quad strain gauges into the model yet, because ETABS's own table for them has not been captured. Nothing was changed.
```

### ok: Modeler window with the AI chat, menu: Draw > Snap Options...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Using Snap Only

```json
Draw Using Snap Only ticks on and off
```

### ok: Modeler window with the AI chat, menu: Draw > Working Planes...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Edit > Undo Open %USERPROFILE%\AppData\Local\CsiProMax\Field test\SAP2000 2026-12-15 112942\Modeler window\files 3f8b74\CPM program check sap2000.cpms (replaces the model open in the Modeler)

```json
Undo: Open %USERPROFILE%\AppData\Local\CsiProMax\Field test\SAP2000 2026-12-15 112942\Modeler window\files 3f8b74\CPM open check.cpme (replaces the model open in the Modeler)
```

### ok: Modeler window with the AI chat, menu: Edit > Redo

```json
Redo: Open %USERPROFILE%\AppData\Local\CsiProMax\Field test\SAP2000 2026-12-15 112942\Modeler window\files 3f8b74\CPM open check.cpme (replaces the model open in the Modeler)
```

### ok: Modeler window with the AI chat, menu: Edit > Cut

```json
changed the model, then undone: 2 objects cut: Edit > Paste puts them back at an offset.
```

### ok: Modeler window with the AI chat, menu: Edit > Copy

```json
The browser did not allow copying here.
```

### ok: Modeler window with the AI chat, menu: Edit > Paste...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Edit > Delete

```json
Deleted 2 objects. Edit > Undo brings them back.
```

### ok: Modeler window with the AI chat, menu: Edit > Add to Model from Template > Add 2D Structure...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Edit > Add to Model from Template > Add 3D Structure...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Edit > Edit Stories and Grid Systems...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Edit > Add Grid Lines at Selected Joints...

```json
Each selected joint is already on a grid line both ways.
```

### ok: Modeler window with the AI chat, menu: Edit > Grid Options > Glue Joints to Grids

```json
Glue Joints to Grids is on: a grid line moved in Edit Stories and Grid Systems takes its joints with it.
```

### ok: Modeler window with the AI chat, menu: Edit > Grid Options > Lock Onscreen Grid System Edit

```json
Lock Onscreen Grid System Edit is on: grid lines cannot be dragged in the windows.
```

### ok: Modeler window with the AI chat, menu: Edit > Interactive Database...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Edit > Replicate...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Edit > Extrude > Extrude Joints to Frames...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Edit > Extrude > Extrude Frames to Shells...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Edit > Merge Joints...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Edit > Align Joints/Frames/Edges...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Edit > Move Joints/Frames/Shells...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Edit > Edit Frames > Divide Frames...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Edit > Edit Frames > Join Frames

```json
None of the selected beams run on from each other in a straight line, end to end on one story, with nothing else at the joint between.
```

### ok: Modeler window with the AI chat, menu: Edit > Edit Frames > Convert Beams to Slab Areas

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Edit > Edit Frames > Reverse Frame Connectivity

```json
changed the model, then undone: 1 frame reversed. Edit > Undo steps back.
```

### ok: Modeler window with the AI chat, menu: Edit > Edit Frames > Modify/Show Frame Type...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Edit > Edit Shells > Divide Shells...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Edit > Edit Shells > Merge Shells

```json
Select two floors or more that touch edge to edge.
```

### ok: Modeler window with the AI chat, menu: Edit > Edit Shells > Expand/Shrink Shells...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Edit > Edit Shells > Split Shell Edges

```json
changed the model, then undone: Done: Reshape 1 floors into 1. Edit > Undo steps back.
```

### ok: Modeler window with the AI chat, menu: Edit > Edit Shells > Remove Joints from Shells

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Edit > Edit Shells > Chamfer Slab Corners...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Edit > Edit Shells > Explode User Mesh to Shells

```json
The selected floors have no user mesh: they are already single shells.
```

### ok: Modeler window with the AI chat, menu: Edit > Edit Shells > Merge Shells to Create User Mesh

```json
Select two floors or more on one story that share edges.
```

### ok: Modeler window with the AI chat, menu: Edit > Edit Shells > Remove User Mesh From Shell Object

```json
The selected floors have no user mesh: they are meshed by Floor Auto Mesh Options.
```

### ok: Modeler window with the AI chat, menu: Edit > Edit Shells > Convert Current Mesh to User Mesh

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Edit > Edit Shells > Reverse Wall Local 3 Axis

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Edit > Edit Shells > Divide Walls for Openings

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Edit > Edit Shells > Modify/Show Slab Edge Type...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Edit > Edit Shells > Modify/Show Wall Curve Type...

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Edit > Edit Links > Reverse Link Connectivity

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Edit > Add/Edit Slab Rebar > Slab Rebar...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Edit > Add/Edit Design Strips > Design Strips...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Edit > Auto Relabel All

```json
changed the model, then undone: Every object has its label again, in the program's order. Edit > Undo steps back.
```

### ok: Modeler window with the AI chat, menu: Analyze > Check Model...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Analyze > Set Active Degrees of Freedom...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Analyze > Set Load Cases To Run...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Analyze > Advanced SAPFire Options...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Analyze > Advanced Design and Response Recovery Options...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Analyze > Automatic Mesh Settings for Floors...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Analyze > Automatic Rectangular Mesh Settings for Walls...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Analyze > Analysis Model for Nonlinear Hinges...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Analyze > Cracking Analysis Options...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Analyze > Run Analysis

```json
Run Options: Analyze only / Analyze and Design / Design only, 5 designs, all or selected; closed without running
```

### ok: Modeler window with the AI chat, menu: Analyze > Model Alive

```json
Model Alive ticks on and off (no change made meanwhile, so no run)
```

### ok: Modeler window with the AI chat, menu: Analyze > Merge Analysis Results

```json
a second run's Live case was merged into the Dead results (2 rows), then cleared
```

### ok: Modeler window with the AI chat, menu: Analyze > Modify Undeformed Geometry...

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Analyze > Show Analysis Messages...

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Analyze > Last Analysis Run Log...

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Analyze > Lock Model

```json
Lock Model refuses a change with the program's box; Unlock Model lets changes in again
```

### ok: Modeler window with the AI chat, menu: Design > Steel Frame Design > View/Revise Preferences...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Steel Frame Design > View/Revise Overwrites...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Steel Frame Design > Lateral Bracing...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Steel Frame Design > Select Design Groups...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Steel Frame Design > Select Design Combinations...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Steel Frame Design > Interactive Design

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Steel Frame Design > Display Design Info...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Steel Frame Design > Make Auto Select Section Null...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Steel Frame Design > Change Design Section...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Steel Frame Design > Reset Design Section To Last Analysis

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Steel Frame Design > Verify Analysis vs Design Section...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Steel Frame Design > Verify All Members Passed...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Steel Frame Design > Reset All Overwrites...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Steel Frame Design > Delete Design Results...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Concrete Frame Design > View/Revise Preferences...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Concrete Frame Design > View/Revise Overwrites...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Concrete Frame Design > Select Design Groups...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Concrete Frame Design > Select Design Combinations...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Concrete Frame Design > Interactive Design

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Concrete Frame Design > Display Beam Design...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Concrete Frame Design > Display Design Info...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Concrete Frame Design > Change Design Section...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Concrete Frame Design > Reset Design Section to Last Analysis

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Concrete Frame Design > Verify Analysis vs Design Section...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Concrete Frame Design > Verify All Members Passed...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Concrete Frame Design > Reset All Overwrites...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Concrete Frame Design > Delete Design Results...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Composite Beam Design > View/Revise Preferences...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Composite Beam Design > View/Revise Overwrites...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Composite Beam Design > Select Design Groups...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Composite Beam Design > Select Design Combinations...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Composite Beam Design > Interactive Design

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Composite Beam Design > Display Design Info...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Composite Beam Design > Make Auto Select Section Null...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Composite Beam Design > Change Design Section...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Composite Beam Design > Copy Design...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Composite Beam Design > Paste Design...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Composite Beam Design > Reset Design Section to Last Analysis

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Composite Beam Design > Verify Analysis vs Design Section...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Composite Beam Design > Verify All Members Passed...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Composite Beam Design > Reset All Overwrites...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Composite Beam Design > Delete Design Results...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Composite Column Design > View/Revise Preferences...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Composite Column Design > View/Revise Overwrites...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Composite Column Design > Select Design Groups...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Composite Column Design > Select Design Combinations...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Composite Column Design > Interactive Design

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Composite Column Design > Display Design Info...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Composite Column Design > Make Auto Select Section Null...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Composite Column Design > Change Design Section...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Composite Column Design > Reset Design Section to Last Analysis

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Composite Column Design > Verify Analysis vs Design Section...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Composite Column Design > Verify All Members Passed...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Composite Column Design > Reset All Overwrites...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Composite Column Design > Delete Design Results...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Steel Joist Design > View/Revise Preferences...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Steel Joist Design > View/Revise Overwrites...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Steel Joist Design > Lateral Bracing...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Steel Joist Design > Select Design Groups...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Steel Joist Design > Select Design Combinations...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Steel Joist Design > Interactive Design

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Steel Joist Design > Display Design Info...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Steel Joist Design > Make Auto Select Section Null...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Steel Joist Design > Change Design Section...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Steel Joist Design > Reset Design Section to Last Analysis

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Steel Joist Design > Verify Analysis vs Design Section...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Steel Joist Design > Verify All Members Passed...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Steel Joist Design > Reset All Overwrites...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Steel Joist Design > Delete Design Results...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Overwrite Frame Design Procedure...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Shear Wall Design > View/Revise Preferences...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Shear Wall Design > Define General Pier Sections...

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Shear Wall Design > Assign Pier Sections... > Uniform Reinforcing Pier Sections...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Shear Wall Design > Assign Pier Sections... > General Reinforcing Pier Sections...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Shear Wall Design > View/Revise Pier Overwrites...

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Shear Wall Design > View/Revise Spandrel Overwrites...

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Shear Wall Design > Select Design Combinations...

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Shear Wall Design > Interactive Design

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Shear Wall Design > Display Design Info...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Shear Wall Design > Make Auto Select Section Null...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Shear Wall Design > Verify Analysis vs Design Section...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Shear Wall Design > Reset All Overwrites...

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Shear Wall Design > Delete Design Results...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Concrete Slab Design > View/Revise Punching Check Overwrites...

```json
greyed out until a joint is selected, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Concrete Slab Design > Display Punching Check

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Concrete Slab Design > Reset All Punching Overwrites...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Concrete Slab Design > Delete Design Results...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Steel Connection Design > View/Revise Preferences...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Steel Connection Design > Select Design Combinations...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Steel Connection Design > Start Design/Check

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Steel Connection Design > Interactive Design

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Steel Connection Design > Display Design Info...

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Steel Connection Design > Verify All Connections Passed...

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Steel Connection Design > Reset All Overwrites...

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Steel Connection Design > Delete Design Results...

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Design > Live Load Reduction Factors...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Set Lateral Displacement Targets...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Set Time Period Targets...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Options > Database > Set Current Format File Source...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Options > Database > Edit Format File...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Options > Database > Write Table and Field Keys To XML File...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Options > Database > Set Table and Field Names...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Options > Database > Documentation to Word...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Options > Tolerances...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Options > Graphics Preferences...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Options > Architectural Plan Options...

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Options > Graphics Colors > Display...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Options > Graphics Colors > Output...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Options > Graphics Mode > Video Card(s) Information...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Options > Auto Save Model...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Tools > Set as active instance for API (Process ID: 0)

```json
This window is now the active instance for the API: the assistant and plug-ins attach to it.
```

### ok: Modeler window with the AI chat, menu: Tools > Add/Show Plugins...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Engine Commands > File > Model for ETABS (change)...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Engine Commands > File > Results from a Review Pack (.cpmx)...

```json
a pack's results were shown on the model, then cleared
```

### ok: Modeler window with the AI chat, menu: Engine Commands > File > SAP2000 .s2k Text File...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Engine Commands > Define > Tendon Sections...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Engine Commands > Define > Frame Section Rebar (Modify/Show Rebar)...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Engine Commands > Define > Hyperstatic Load Cases...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Engine Commands > Define > Punching Shear Overwrites...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Engine Commands > Define > Work Planes...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Engine Commands > Draw > Draw Circular Floors (centre, then edge)

```json
Click the centre of the circular floor on Story2.
```

### ok: Modeler window with the AI chat, menu: Engine Commands > Analyze > Show the Last Check's Marks

```json
Ready
```

### ok: Modeler window with the AI chat, menu: Engine Commands > Analyze > What the check looks for

```json
Ready
```

### ok: Modeler window with the AI chat, menu: Engine Commands > Analyze > Run Analysis and Design...

```json
Run Options: Analyze only / Analyze and Design / Design only, 5 designs, all or selected; closed without running
```

### ok: Modeler window with the AI chat, menu: Engine Commands > Analyze > Show Results from a Review Pack (.cpmx)...

```json
a pack's results were shown on the model, then cleared
```

### ok: Modeler window with the AI chat, menu: Engine Commands > Options > Program: ETABS (ETABS, SAP2000 or SAFE)...

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: File > Import > Tables from Excel (.xlsx)... (sap2000)

```json
Imported Tower and Base Story Definitions: 1 row; Story Definitions: 2 rows; Grid Definitions - Grid Lines: 5 rows; Material Properties - Concrete Data: 1 row; Frame Section Property Definitions - Con
```

### ok: Modeler window with the AI chat, menu: File > Print the active window... (sap2000)

```json
the printer was asked for the active window, drawn at 368 x 667
```

### ok: Modeler window with the AI chat, menu: Assign > Joint > Restraints... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Joint > Constraints... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Joint > Springs... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Joint > Masses... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Joint > Local Axes... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Joint > Panel Zones... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Joint > Merge Number... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Frame Sections... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Property Modifiers... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Material Property Overwrites... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Releases/Partial Fixity... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Local Axes... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Reverse Connectivity... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > End (Length) Offsets... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Insertion Point... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Output Stations... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > P-Delta Force... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Path... (sap2000)

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Tension/Compression Limits... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Hinges... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Hinge Overwrites... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Line Springs... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Line Mass... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Material Temperatures... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Automatic Frame Mesh... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Rebar Ratio for Creep Analysis... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Load Transfer Options... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Cable > Cable Properties... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Cable > Property Modifiers... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Cable > Material Property Overwrites... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Cable > Reverse Connectivity... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Cable > Output Stations... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Cable > Line Mass... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Cable > Material Temperatures... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Tendon > Tendon Properties... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Tendon > Local Axes... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Tendon > Tension/Compression Limits... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Tendon > Material Temperatures... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Area > Sections... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Area > Area Stiffness Modifiers (Shell)... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Area > Area Material Property Overwrites... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Area > Area Thickness Overwrites (Shells)... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Area > Local Axes... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Area > Reverse Local 3... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Area > Area Springs... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Area > Area Mass... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Area > Material Temperatures... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Area > Automatic Area Mesh... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Area > Edge Releases... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Area > Generate Edge Constraints... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Area > Rebar Ratio for Creep Analysis... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Solid > Properties... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Solid > Local Axes... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Solid > Surface Springs... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Solid > Material Temperatures... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Solid > Switch Faces... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Solid > Automatic Solid Mesh... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Solid > Generate Edge Constraints... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Link/Support > Link/Support Properties... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Link/Support > Frequency Dep. Link Props... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Link/Support > Property Modifier... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Link/Support > Local Axes... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Link/Support > Reverse Connectivity (sap2000)

```json
NLLink Reverse Connectivity: click a link/support object to reverse it. Esc ends.
```

### ok: Modeler window with the AI chat, menu: Assign > Joint Patterns... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Assign to Group... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Update All Generated Hinge Properties (sap2000)

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Assign > Clear Display of Assigns (sap2000)

```json
Ready
```

### ok: Modeler window with the AI chat, menu: Assign > Copy Assigns (sap2000)

```json
Select one frame, area or joint to copy its assignments from.
```

### ok: Modeler window with the AI chat, menu: Assign > Paste Assigns > Joint... (sap2000)

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Assign > Paste Assigns > Frame/Cable/Tendon... (sap2000)

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Assign > Paste Assigns > Area... (sap2000)

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Assign > Paste Assigns > Solid... (sap2000)

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Assign > Paste Assigns > Link... (sap2000)

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Assign > Joint Loads > Forces... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Joint Loads > Ground Displacements... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Joint Loads > Temperature... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame Loads > Distributed... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame Loads > Uniform in any direction... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame Loads > Point... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame Loads > Trapezoidal... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame Loads > Temperature... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame Loads > Strain... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Area Loads > Uniform... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Area Loads > Uniform in any direction... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Area Loads > Temperature... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Area Loads > Strain... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Section Properties > Cable Sections... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Section Properties > Solid Properties... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Section Properties > Frequency Dep. Link Props... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Section Properties > Hinge Properties... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Foundation Properties... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Foundation Assemblies... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Coordinate Systems/Grids... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Joint Constraints... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Joint Patterns... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Functions > Power Spectral Density... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Functions > Steady State... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Moving Loads > Lanes... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Moving Loads > Vehicles... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Moving Loads > Vehicle Classes... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Moving Loads > Moving Load Cases... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Floor Vibration > Excitation Sets... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Named Property Sets > Frame Property Modifiers... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Named Property Sets > Cable Property Modifiers... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Pushover Parameter Sets > ATC 40 Capacity Spectrum... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Pushover Parameter Sets > FEMA 356 Coefficient Method... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Pushover Parameter Sets > ASCE 41-13 NSP... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Pushover Parameter Sets > FEMA 440 Equivalent Linearization... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Pushover Parameter Sets > Force Displacement... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Named Sets > Pushover Curves... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Draw > Draw 1 Joint Link (sap2000)

```json
Click a point: a 1 Joint Link (a support link) goes there.
```

### ok: Modeler window with the AI chat, menu: Draw > Draw 2 Joint Link (sap2000)

```json
Click the link's I end.
```

### ok: Modeler window with the AI chat, menu: Draw > Quick Draw Link (sap2000)

```json
Click a joint (a 1 Joint Link there) or a frame (a link along it).
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Isolated Foundation (sap2000)

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Strip Foundation (sap2000)

```json
greyed out, as the program greys it
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Developed Elevation Definition... (sap2000)

```json
no form, as in SAP2000: Draw Developed Elevation Definition: SAP2000 26.3 defines no developed elevation from this item (it shows no form), so n
```

### ok: Modeler window with the AI chat, menu: Draw > Draw Reference Point (sap2000)

```json
Draw Reference Point: SAP2000 26.3 keeps no reference point in the model (its box has Offset X and Offset Y only, and its file is the same before and after), so the Engine makes nothing either.
```

### ok: Modeler window with the AI chat, menu: Draw > Draw/Edit General Reference Line (sap2000)

```json
Draw Reference Point: SAP2000 26.3 keeps no reference point in the model (its box has Offset X and Offset Y only, and its file is the same before and after), so the Engine makes nothing either.
```

### ok: Modeler window with the AI chat, menu: Draw > Snap to > Points and Grid Intersections (sap2000)

```json
Snap to Points and Grid Intersections: off.
```

### ok: Modeler window with the AI chat, menu: Draw > Snap to > Ends and Midpoints (sap2000)

```json
Snap to Ends and Midpoints: on.
```

### ok: Modeler window with the AI chat, menu: Draw > Snap to > Intersections (sap2000)

```json
Snap to Intersections: on.
```

### ok: Modeler window with the AI chat, menu: Draw > Snap to > Perpendicular Projections (sap2000)

```json
Snap to Perpendicular Projections: on.
```

### ok: Modeler window with the AI chat, menu: Draw > Snap to > Lines and Edges (sap2000)

```json
Snap to Lines and Edges: on.
```

### ok: Modeler window with the AI chat, menu: Draw > Snap to > Fine Grid (sap2000)

```json
Snap to Fine Grid: on.
```

### ok: Modeler window with the AI chat, menu: Draw > New Labels... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Draw > Engine Extras > Draw Solid (8 corners) (sap2000)

```json
Click the solid's corner 1 of 8 (SAP2000's order: 1 2 along local 1, 1 3 along local 2, 1 5 along local 3).
```

### ok: Modeler window with the AI chat, menu: Edit > Replicate... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Edit > Move... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Edit > Divide Frames... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Edit > Extrude > Convert Lines To Areas (sap2000)

```json
Convert Lines To Areas: SAP2000 makes no area from these lines (it only clears the selection), and neither does the Engine. Use Add Areas between Lines or Extrude Lines to Areas.
```

### ok: Modeler window with the AI chat, menu: Edit > Extrude > Extrude Areas to Solids... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Edit > Extrude > Convert Areas To Solids (sap2000)

```json
The model has no solid property yet: define one first (Define > Section Properties > Solid Properties).
```

### ok: Modeler window with the AI chat, menu: Edit > Extrude > Add Solids between Areas... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Edit > Extrude > Add Areas between Lines (sap2000)

```json
The model has no solid property yet: define one first (Define > Section Properties > Solid Properties).
```

### ok: Modeler window with the AI chat, menu: Edit > Copy names of the selected objects (sap2000)

```json
The browser did not allow copying here.
```

### ok: Modeler window with the AI chat, menu: Edit > Hide the selected objects (sap2000)

```json
The browser did not allow copying here.
```

### ok: Modeler window with the AI chat, menu: Edit > Show all objects (sap2000)

```json
The browser did not allow copying here.
```

### ok: Modeler window with the AI chat, menu: Edit > Model Text... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Analyze > Check Model for Instabilities... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Analyze > Unlock Model (clear its results) (sap2000)

```json
the results were cleared; the model is unlocked
```

### ok: Modeler window with the AI chat, menu: Design > Steel Frame Design > View/Revise Preferences... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Concrete Frame Design > View/Revise Preferences... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Aluminum Frame Design > View/Revise Preferences... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Aluminum Frame Design > View/Revise Overwrites... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Cold-Formed Steel Frame Design > View/Revise Preferences... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Cold-Formed Steel Frame Design > View/Revise Overwrites... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Concrete Shell Design > View/Revise Preferences... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Options > Preferences > Dimensions/Tolerances... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Options > Colors > Display... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Options > Colors > Output... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame Section... (safe)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Slab or Wall Section... (safe)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Joint Restraints (Supports)... (safe)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Joint > Springs... (safe)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Releases... (safe)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Local Axes... (safe)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Insertion Point... (safe)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > End Length Offsets... (safe)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Property Modifiers... (safe)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Frame > Line Springs... (safe)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Shell > Property Modifiers... (safe)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Shell > Area Springs... (safe)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Assign > Assign Objects to Group... (safe)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Floor Openings... (safe)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Define > Slab Line Releases... (safe)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Draw > Snap and Story Options... (safe)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Concrete Slab Design > View/Revise Preferences... (safe)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Design > Concrete Slab Design > View/Revise Overwrites... (safe)

```json
SAFE's slab design overwrites form comes with the SAFE forms
```

### ok: Modeler window with the AI chat, menu: Options > Colors > Output... (safe)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Options > Miscellaneous Options... (safe)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, menu: Tools > SAFE Definition Tables... (safe)

```json
its form opened and closed
```

### ok: Modeler window with the AI chat, no errors on the page during the whole check

```json
ok
```

### ok: the Modeler's window opens on a scratch model, without the AI (124 s)

```json
{"checked_items":591,"form_pictures":0}
```

### ok: Modeler window without the AI, the Modeler page opens live on the scratch model

```json
26 frames, 4 areas
```

### ok: Modeler window without the AI, no chat tab (AI chat off)

```json
hidden
```

### ok: Modeler window without the AI, Define > Frame Sections: a section is added through the form

```json
CPM-CHK450 is in the model
```

### ok: Modeler window without the AI, Define > Material Properties: a concrete with its design, nonlinear, damping, time dependent and notes forms filled, and undo takes it out

```json
every sub-form reached the model, then undone
```

### ok: Modeler window without the AI, Assign > Frame > Releases: a beam pinned at both ends through the form, and undo takes it off

```json
M3 released at both ends of B1@Story1, then undone
```

### ok: Modeler window without the AI, Assign > Frame > Hinges: auto hinges at both ends of a beam through the form, and undo takes them off

```json
hinges at 0.05 and 0.95 of B1@Story1, then undone
```

### ok: Modeler window without the AI, Assign > Joint > Springs: a point spring goes on the joints of a selected beam, and undo takes it off

```json
on 2 joints, then undone
```

### ok: Modeler window without the AI, Assign > Assign Objects to Group: a selected beam goes into a new group, and undo takes it out

```json
in the group, then undone
```

### ok: Modeler window without the AI, Draw > Draw Columns: a column is drawn by a click, and Edit > Undo takes it back

```json
drawn, then undone
```

### ok: Modeler window without the AI, Draw > Draw Braces and Draw Joints: a brace by two clicks and a joint by one, and Edit > Undo takes each back

```json
a brace drawn and undone; a joint placed and undone
```

### ok: Modeler window without the AI, Draw > Draw Links, Dimension Lines, Reference Points and Planes, Area Around Point, Wall Stacks and Developed Elevation, Edit Links, Assign > Link and a curved beam reach the model, and Edit > Undo takes them back

```json
17 changes made on the page and undone
```

### ok: Modeler window without the AI, Edit > Replicate, Move and Divide Frames: each form on a selected beam reaches the model, and Edit > Undo takes it back

```json
replicated twice, moved and divided in three, each undone
```

### ok: Modeler window without the AI, Define > Reinforcing Bar Sizes and the definition table forms open and reach the model; the menus show only the model's program's items

```json
a bar size added and undone; the Generalized Displacements form opened; each program's menus checked
```

### ok: Modeler window without the AI, Analyze > Check Model for Instabilities: the checker behind the window answers, and lists nothing wrong in the sound model

```json
No problems found: nothing here should stop the analysis, and the stiffness check found no mechanism.
```

### ok: Modeler window without the AI, Analyze: a finding selects its objects and rings its places

```json
selected and ringed
```

### ok: Modeler window without the AI, Define > Load Patterns (the 23.2 program's own form): a seismic pattern takes ASCE 7-16 from Auto Lateral Load, Modify Lateral Load opens its form, and the code's table rows are kept

```json
'ASCE 7-16 Seismic Loading' kept 24 fields, then the pattern was deleted
```

### ok: Modeler window without the AI, Edit > Model Text: a combination written in the program's own text goes into the model, and undo takes it out

```json
taken, then undone
```

### ok: Modeler window without the AI, File > Open: each program saves its own extension, and a SAP2000 file in a window of the first program asks before converting

```json
saved CPM program check etabs.cpme, CPM program check sap2000.cpms, CPM program check safe.cpmf; the SAP2000 file asked first, then opened converted; the start asks for one of the three programs
```

### ok: Modeler window without the AI, the menus follow the program: the model made for sap2000

```json
208 items, 152 only here
```

### ok: Modeler window without the AI, the menus follow the program: the model made for safe

```json
100 items, 21 only here
```

### ok: Modeler window without the AI, the units at the bottom right, as etabs has them

```json
the menu's five items; U.S. Defaults shows the model in ft, Consistent Units in mm (story height 3 -> 3000), then back to the model's
```

### ok: Modeler window without the AI, Set Display Options, as etabs has it

```json
Set View Options: 84 boxes, Openings among them; all ticked draw without an error
```

### ok: Modeler window without the AI, the units at the bottom right, as sap2000 has them

```json
16 unit sets; KN, mm, C shows the model in mm (story height 3 -> 3000), then back to the model's
```

### ok: Modeler window without the AI, Set Display Options, as sap2000 has it

```json
Display Options: 42 boxes, Openings among them; all ticked draw without an error
```

### ok: Modeler window without the AI, the units at the bottom right, as safe has them

```json
the menu's five items; U.S. Defaults shows the model in ft, Consistent Units in mm (story height 3 -> 3000), then back to the model's
```

### ok: Modeler window without the AI, Set Display Options, as safe has it

```json
Set View Options: 84 boxes, Openings among them; all ticked draw without an error
```

### ok: Modeler window without the AI, Analyze and Draw menus, as the program has them (23.2 pictures)

```json
Analyze 16 items, Draw 24 items, in the program's order and words
```

### ok: Modeler window without the AI, Design and Tools menus, as the program has them (23.2 pictures)

```json
Design 12 items, Steel Frame Design 15, Shear Wall Design 13, Tools as the program has them; the steel preferences form (36 rows) set Demand/Capacity Ratio Limit 0.9 in the table and the .e2k, then back
```

### ok: Modeler window without the AI, Detailing menu and its rule forms, as the program has them (23.2 pictures)

```json
Detailing 7 items in the program's order and words; Concrete Beam: Bar Selection and Curtailment Rule: 17 fields, 4 sub-forms; Slab/Mat/Footing: Bar Selection and Curtailment Rule: 83 fields, 5 sub-forms; Concrete Column Stack: Bar Layout and Selection Rule: 8 fields, 2 sub-forms; Concrete Wall Stack: Detailing Rules: 7 fields, 1 sub-forms; a wall rule was kept and put back to defaults
```

### ok: Modeler window without the AI, Steel Connection Design, Live Load Reduction and design target forms, as the program has them (23.2 pictures)

```json
connection preferences kept; live load reduction kept; a displacement target kept; a time period target kept
```

### ok: Modeler window without the AI, Select menu, as the program has it (23.2 pictures), and Select by Object Type selects the beams

```json
menu in order; Object Type > Beams selected all 14 beams, Deselect took them off
```

### ok: Modeler window without the AI, Select > Poly selects what lies inside the poly, Deselect > Poly takes it off

```json
Poly selected 27 objects and joints; Deselect > Poly took them all off
```

### ok: Modeler window without the AI, View menu, as the program has it (23.2 pictures), and Set Building View Limits hides what is outside

```json
menu in order; the half-width limits showed 18 of 30 objects, Ignore Limits all of them
```

### ok: Modeler window without the AI, Options menu, as the program has it (23.2 pictures), and Set Tolerances reaches the model

```json
23 items in order; Maximum Inclination from Vertical for Columns 2 reached the model, then back to the default
```

### ok: Modeler window without the AI, menu: File > New Model...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Open...

```json
opened CPM open check.cpme (26 frames)
```

### ok: Modeler window without the AI, menu: File > Close...

```json
asks '<model> has changed. Save current changes?' Yes/No/Cancel; Cancel keeps the model
```

### ok: Modeler window without the AI, menu: File > Save

```json
Saved %USERPROFILE%\AppData\Local\CsiProMax\Field test\SAP2000 2026-12-15 112942\Modeler window\files cf4b79\CPM open check.e2k
```

### ok: Modeler window without the AI, menu: File > Save As...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Import > ETABS .e2k Text File...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Import > ETABS Database Tables in Excel...

```json
Add to Existing Model took the model's own 26 frames again under new labels (52)
```

### ok: Modeler window without the AI, menu: File > Import > ETABS Database Tables in Access...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Import > ETABS Database Tables in Text File...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Import > ETABS Database Tables in XML File...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Import > SAFE .fdb File...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Import > Perform3D Structure File...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Import > Revit .exr File...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Import > .DXF/.DWG File of Architectural Plan...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Import > .DXF File of Architectural Grids...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Import > .DXF File of Floor Plan...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Import > .DXF File of 3D Model...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Import > CIS/2 STEP File...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Import > Steel Detailing Neutral File...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Import > IFC File...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Import > IGES .igs File...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Import > STAAD/STRUDL .std/.gti File...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Export > ETABS .e2k Text File...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Export > ETABS Database Tables to Excel...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Export > ETABS Database Tables to Access...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Export > ETABS Database Tables to Text...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Export > ETABS Database Tables to XML...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Export > Partial ETABS .edb File...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Export > Story as SAFE V12 .f2k File...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Export > Revit .exr File...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Export > .DXF/.DWG File...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Export > CIS/2 STEP File...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Export > Steel Detailing Neutral File...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Export > IFC File...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Export > IGES .igs File...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Export > 3D Printing .stl File...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Export > 3D Image .obj File...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Export > Export Web Graphics...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Export > Perform3D Text File...

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: File > Export > Perform3D Structure File...

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: File > Print Graphics...

```json
the program's Print Graphics window with the page; Print asked for the printer once
```

### ok: Modeler window without the AI, menu: File > Create Report > Show Project Report

```json
Project Report: 8 pages.
```

### ok: Modeler window without the AI, menu: File > Create Report > Show Summary Report

```json
Summary Report: 3 pages.
```

### ok: Modeler window without the AI, menu: File > Create Report > Add New User Report...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Create Report > Advanced > Add New From XML Contents File...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Capture Picture > Entire Screen...

```json
the picture is taken by the Engine's window, then Save Picture As
```

### ok: Modeler window without the AI, menu: File > Capture Picture > Main Window...

```json
the picture is taken by the Engine's window, then Save Picture As
```

### ok: Modeler window without the AI, menu: File > Capture Picture > Current Window w/ Titlebar...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Capture Picture > Current Window w/o Titlebar...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Capture Picture > Current Window as Enhanced Metafile...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Capture Picture > Current Window as DXF/DWG...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Capture Picture > Current Window as PDF...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Project Information...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Comments and Log...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Show Input/Output Text Files...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Exit

```json
asks to save first; Cancel keeps the window open
```

### ok: Modeler window without the AI, menu: Assign > Joint > Restraints...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Joint > Springs...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Joint > Diaphragms...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Joint > Panel Zone...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Joint > Additional Mass...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Joint > Joint Floor Meshing Options...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Section Property...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Property Modifiers...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Releases/Partial Fixity...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > End Length Offsets...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Insertion Point...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Local Axes...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Output Stations...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Tension/Compression Limits...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Hinges...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Line Springs...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Additional Mass...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Pier Label...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Spandrel Label...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Frame Auto Mesh Options...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Frame Floor Meshing Options...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Moment Frame Beam Connection Type...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Column Splice Overwrite...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Nonprismatic Property Parameters...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Material Overwrite...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Column/Brace Rebar Ratio for Creep Analysis...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Floor Cracking...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Shell > Slab Section...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Shell > Deck Section...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Shell > Wall Section...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Shell > Openings...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Shell > Stiffness Modifiers...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Shell > Thickness Overwrites...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Shell > Insertion Point...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Shell > Diaphragms...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Shell > Edge Releases...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Shell > Line Releases...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Shell > Rib Locations...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Shell > Local Axes...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Shell > Area Springs...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Shell > Additional Mass...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Shell > Pier Label...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Shell > Spandrel Label...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Shell > Wall Hinge...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Shell > Reinforcement for Wall Hinge...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Shell > Floor Auto Mesh Options...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Shell > Wall Auto Mesh Options...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Shell > Auto Edge Constraint...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Shell > Material Overwrite...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Shell > Wall Rebar Ratio for Creep Analysis...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Shell > Floor Cracking...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Link > Link Properties...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Link > Local Axes...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Joint Loads > Force...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Joint Loads > Ground Displacement...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Joint Loads > Temperature...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame Loads > Point...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame Loads > Distributed...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame Loads > Temperature...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame Loads > Open Structure Wind Parameters...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Shell Loads > Uniform Load Sets...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Shell Loads > Uniform...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Shell Loads > Non-uniform...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Shell Loads > Temperature...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Shell Loads > Wind Pressure Coefficient...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Assign Objects to Group...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Clear Display of Assigns

```json
Ready
```

### ok: Modeler window without the AI, menu: Assign > Copy Assigns

```json
Copied the assignments of B1@Story1, F1@Story1. Assign > Paste Assigns puts them on the selection.
```

### ok: Modeler window without the AI, menu: Assign > Paste Assigns > Joint...

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Assign > Paste Assigns > Frame...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Paste Assigns > Shell...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Paste Assigns > Link...

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Define > Material Properties...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Section Properties > Frame Sections...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Section Properties > Slab Sections...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Section Properties > Deck Sections...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Section Properties > Wall Sections...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Section Properties > Reinforcing Bar Sizes...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Section Properties > Link/Support Properties...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Section Properties > Frame/Wall Nonlinear Hinges...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Section Properties > Panel Zone...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Spring Properties > Point Springs...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Spring Properties > Line Springs...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Spring Properties > Area Springs...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Spring Properties > Soil Profiles...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Spring Properties > Isolated Column Footings...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Diaphragms...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Pier Labels...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Spandrel Labels...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Group Definitions...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Section Cuts...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Functions > Response Spectrum...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Functions > Time History...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Generalized Displacements...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Mass Source...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > P-Delta Options...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Load Patterns...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Shell Uniform Load Sets...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Load Cases...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Load Combinations...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Auto Construction Sequence Case...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Walking Vibrations...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Floor Vibrations... > Excitation Sets...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Performance Checks...

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Define > Table Named Sets...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Named Assignment Sets > Frame Modifiers...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Named Assignment Sets > Shell Modifiers...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Named Assignment Sets > Frame Releases...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Draw > Select Object

```json
Ready
```

### ok: Modeler window without the AI, menu: Draw > Reshape Object

```json
Click the end of a beam, column or brace, or the corner of a floor or wall, to reshape it on Story2.
```

### ok: Modeler window without the AI, menu: Draw > Draw Joint Objects

```json
Click a point to place a joint on Story2, for a support, spring, load or link where no member ends. Or drag a window: one at each grid crossing wholly inside it.
```

### ok: Modeler window without the AI, menu: Draw > Draw Beam/Column/Brace Objects > Draw Beam/Column/Brace (Plan, Elev, 3D)

```json
Click the start, then each next point of the beams on Story2. Right click, Enter or Esc ends the line.
```

### ok: Modeler window without the AI, menu: Draw > Draw Beam/Column/Brace Objects > Quick Draw Beams/Columns (Plan, Elev, 3D)

```json
Click a grid line between two crossings: a beam fills that span on Story2. Or drag a window: one at each grid line segment wholly inside it.
```

### ok: Modeler window without the AI, menu: Draw > Draw Beam/Column/Brace Objects > Quick Draw Columns (Plan, 3D)

```json
Click a grid crossing or a point to place a column on Story2. Or drag a window: one at each grid crossing wholly inside it.
```

### ok: Modeler window without the AI, menu: Draw > Draw Beam/Column/Brace Objects > Quick Draw Secondary Beams (Plan, 3D)

```json
Click inside a grid bay: 3 secondary beams parallel to Y fill it on Story2. Or drag a window: one at each grid bay wholly inside it.
```

### ok: Modeler window without the AI, menu: Draw > Draw Beam/Column/Brace Objects > Quick Draw Braces (Plan, Elev, 3D)

```json
Click a grid line between two crossings for X bracing in the panel under it, down to the story below, or inside a grid bay for X bracing in the floor's plane, on Story2. Or drag a window: braces in ea
```

### ok: Modeler window without the AI, menu: Draw > Draw Floor/Wall Objects > Draw Floor/Wall (Plan, Elev, 3D)

```json
Click the floor's corners in order round it; click the first corner again, double click or press Enter to close it, on Story2.
```

### ok: Modeler window without the AI, menu: Draw > Draw Floor/Wall Objects > Draw Rectangular Floor/Wall (Plan, Elev)

```json
Click two opposite corners of the floor on Story2.
```

### ok: Modeler window without the AI, menu: Draw > Draw Floor/Wall Objects > Quick Draw Floor/Wall (Plan, Elev, 3D)

```json
Click inside a grid bay: a floor fills it on Story2. Or drag a window: one at each grid bay wholly inside it.
```

### ok: Modeler window without the AI, menu: Draw > Draw Floor/Wall Objects > Quick Draw Area Around Point (Plan)

```json
Click a point: a rectangular floor 2000 × 1000 mm is drawn round it on Story2.
```

### ok: Modeler window without the AI, menu: Draw > Draw Floor/Wall Objects > Import User Mesh as Shell Object...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Draw > Draw Floor/Wall Objects > Draw Walls (Plan)

```json
Click the start, then each next point of the walls on Story2. Right click, Enter or Esc ends the line.
```

### ok: Modeler window without the AI, menu: Draw > Draw Floor/Wall Objects > Quick Draw Walls (Plan)

```json
Click a grid line between two crossings: a wall fills that span on Story2. Or drag a window: one at each grid line segment wholly inside it.
```

### ok: Modeler window without the AI, menu: Draw > Draw Floor/Wall Objects > Draw Wall Openings (Plan, Elev, 3D)

```json
Click one corner of the opening on a wall in an elevation or the 3-D view, then the opposite corner.
```

### ok: Modeler window without the AI, menu: Draw > Draw Links

```json
Click the link's first joint, then its second, in a plan view on Story2 or by points in an elevation or the 3-D view.
```

### ok: Modeler window without the AI, menu: Draw > Draw Tendons

```json
Ready
```

### ok: Modeler window without the AI, menu: Draw > Draw Slab Rebar

```json
Ready
```

### ok: Modeler window without the AI, menu: Draw > Draw Slab Panels

```json
Not drawn: the Engine cannot write slab panels into the model yet, because ETABS's own table for them has not been captured. Nothing was changed.
```

### ok: Modeler window without the AI, menu: Draw > Draw Support Lines

```json
Not drawn: the Engine cannot write support lines into the model yet, because ETABS's own table for them has not been captured. Nothing was changed.
```

### ok: Modeler window without the AI, menu: Draw > Draw Design Strips

```json
Not drawn: the Engine cannot write support lines into the model yet, because ETABS's own table for them has not been captured. Nothing was changed.
```

### ok: Modeler window without the AI, menu: Draw > Draw Grids

```json
Click the grid line's first point in a plan view, then its second: an X or Y grid line goes there, moved by the Plan Offset Normal.
```

### ok: Modeler window without the AI, menu: Draw > Draw Dimension Lines

```json
Click the first point the dimension line measures.
```

### ok: Modeler window without the AI, menu: Draw > Draw Reference Points

```json
Click a point in a plan view: a reference point goes there (with the Plan Offsets of Properties of Object).
```

### ok: Modeler window without the AI, menu: Draw > Draw Reference Planes

```json
Click a story level in a plan or an elevation view: a reference plane goes at its height plus the Vertical Offset Z.
```

### ok: Modeler window without the AI, menu: Draw > Draw Section Cut...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Draw > Draw Developed Elevation Definition...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Draw > Draw Wall Stacks (Plan, Elev, 3D)...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Draw > Auto Draw Cladding...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Draw > Draw Line Strain Gauge

```json
Not drawn: the Engine cannot write line strain gauges into the model yet, because ETABS's own table for them has not been captured. Nothing was changed.
```

### ok: Modeler window without the AI, menu: Draw > Draw Quad Strain Gauge

```json
Not drawn: the Engine cannot write quad strain gauges into the model yet, because ETABS's own table for them has not been captured. Nothing was changed.
```

### ok: Modeler window without the AI, menu: Draw > Snap Options...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Draw > Draw Using Snap Only

```json
Draw Using Snap Only ticks on and off
```

### ok: Modeler window without the AI, menu: Draw > Working Planes...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Edit > Undo Open %USERPROFILE%\AppData\Local\CsiProMax\Field test\SAP2000 2026-12-15 112942\Modeler window\files cf4b79\CPM program check sap2000.cpms (replaces the model open in the Modeler)

```json
Undo: Open %USERPROFILE%\AppData\Local\CsiProMax\Field test\SAP2000 2026-12-15 112942\Modeler window\files cf4b79\CPM open check.cpme (replaces the model open in the Modeler)
```

### ok: Modeler window without the AI, menu: Edit > Redo

```json
Redo: Open %USERPROFILE%\AppData\Local\CsiProMax\Field test\SAP2000 2026-12-15 112942\Modeler window\files cf4b79\CPM open check.cpme (replaces the model open in the Modeler)
```

### ok: Modeler window without the AI, menu: Edit > Cut

```json
changed the model, then undone: 2 objects cut: Edit > Paste puts them back at an offset.
```

### ok: Modeler window without the AI, menu: Edit > Copy

```json
The browser did not allow copying here.
```

### ok: Modeler window without the AI, menu: Edit > Paste...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Edit > Delete

```json
Deleted 2 objects. Edit > Undo brings them back.
```

### ok: Modeler window without the AI, menu: Edit > Add to Model from Template > Add 2D Structure...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Edit > Add to Model from Template > Add 3D Structure...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Edit > Edit Stories and Grid Systems...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Edit > Add Grid Lines at Selected Joints...

```json
Each selected joint is already on a grid line both ways.
```

### ok: Modeler window without the AI, menu: Edit > Grid Options > Glue Joints to Grids

```json
Glue Joints to Grids is on: a grid line moved in Edit Stories and Grid Systems takes its joints with it.
```

### ok: Modeler window without the AI, menu: Edit > Grid Options > Lock Onscreen Grid System Edit

```json
Lock Onscreen Grid System Edit is on: grid lines cannot be dragged in the windows.
```

### ok: Modeler window without the AI, menu: Edit > Interactive Database...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Edit > Replicate...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Edit > Extrude > Extrude Joints to Frames...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Edit > Extrude > Extrude Frames to Shells...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Edit > Merge Joints...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Edit > Align Joints/Frames/Edges...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Edit > Move Joints/Frames/Shells...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Edit > Edit Frames > Divide Frames...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Edit > Edit Frames > Join Frames

```json
None of the selected beams run on from each other in a straight line, end to end on one story, with nothing else at the joint between.
```

### ok: Modeler window without the AI, menu: Edit > Edit Frames > Convert Beams to Slab Areas

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Edit > Edit Frames > Reverse Frame Connectivity

```json
changed the model, then undone: 1 frame reversed. Edit > Undo steps back.
```

### ok: Modeler window without the AI, menu: Edit > Edit Frames > Modify/Show Frame Type...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Edit > Edit Shells > Divide Shells...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Edit > Edit Shells > Merge Shells

```json
Select two floors or more that touch edge to edge.
```

### ok: Modeler window without the AI, menu: Edit > Edit Shells > Expand/Shrink Shells...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Edit > Edit Shells > Split Shell Edges

```json
changed the model, then undone: Done: Reshape 1 floors into 1. Edit > Undo steps back.
```

### ok: Modeler window without the AI, menu: Edit > Edit Shells > Remove Joints from Shells

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Edit > Edit Shells > Chamfer Slab Corners...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Edit > Edit Shells > Explode User Mesh to Shells

```json
The selected floors have no user mesh: they are already single shells.
```

### ok: Modeler window without the AI, menu: Edit > Edit Shells > Merge Shells to Create User Mesh

```json
Select two floors or more on one story that share edges.
```

### ok: Modeler window without the AI, menu: Edit > Edit Shells > Remove User Mesh From Shell Object

```json
The selected floors have no user mesh: they are meshed by Floor Auto Mesh Options.
```

### ok: Modeler window without the AI, menu: Edit > Edit Shells > Convert Current Mesh to User Mesh

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Edit > Edit Shells > Reverse Wall Local 3 Axis

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Edit > Edit Shells > Divide Walls for Openings

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Edit > Edit Shells > Modify/Show Slab Edge Type...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Edit > Edit Shells > Modify/Show Wall Curve Type...

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Edit > Edit Links > Reverse Link Connectivity

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Edit > Add/Edit Slab Rebar > Slab Rebar...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Edit > Add/Edit Design Strips > Design Strips...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Edit > Auto Relabel All

```json
changed the model, then undone: Every object has its label again, in the program's order. Edit > Undo steps back.
```

### ok: Modeler window without the AI, menu: Analyze > Check Model...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Analyze > Set Active Degrees of Freedom...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Analyze > Set Load Cases To Run...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Analyze > Advanced SAPFire Options...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Analyze > Advanced Design and Response Recovery Options...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Analyze > Automatic Mesh Settings for Floors...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Analyze > Automatic Rectangular Mesh Settings for Walls...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Analyze > Analysis Model for Nonlinear Hinges...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Analyze > Cracking Analysis Options...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Analyze > Run Analysis

```json
Run Options: Analyze only / Analyze and Design / Design only, 5 designs, all or selected; closed without running
```

### ok: Modeler window without the AI, menu: Analyze > Model Alive

```json
Model Alive ticks on and off (no change made meanwhile, so no run)
```

### ok: Modeler window without the AI, menu: Analyze > Merge Analysis Results

```json
a second run's Live case was merged into the Dead results (2 rows), then cleared
```

### ok: Modeler window without the AI, menu: Analyze > Modify Undeformed Geometry...

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Analyze > Show Analysis Messages...

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Analyze > Last Analysis Run Log...

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Analyze > Lock Model

```json
Lock Model refuses a change with the program's box; Unlock Model lets changes in again
```

### ok: Modeler window without the AI, menu: Design > Steel Frame Design > View/Revise Preferences...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Steel Frame Design > View/Revise Overwrites...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Steel Frame Design > Lateral Bracing...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Steel Frame Design > Select Design Groups...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Steel Frame Design > Select Design Combinations...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Steel Frame Design > Interactive Design

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Steel Frame Design > Display Design Info...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Steel Frame Design > Make Auto Select Section Null...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Steel Frame Design > Change Design Section...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Steel Frame Design > Reset Design Section To Last Analysis

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Steel Frame Design > Verify Analysis vs Design Section...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Steel Frame Design > Verify All Members Passed...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Steel Frame Design > Reset All Overwrites...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Steel Frame Design > Delete Design Results...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Concrete Frame Design > View/Revise Preferences...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Concrete Frame Design > View/Revise Overwrites...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Concrete Frame Design > Select Design Groups...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Concrete Frame Design > Select Design Combinations...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Concrete Frame Design > Interactive Design

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Concrete Frame Design > Display Beam Design...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Concrete Frame Design > Display Design Info...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Concrete Frame Design > Change Design Section...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Concrete Frame Design > Reset Design Section to Last Analysis

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Concrete Frame Design > Verify Analysis vs Design Section...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Concrete Frame Design > Verify All Members Passed...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Concrete Frame Design > Reset All Overwrites...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Concrete Frame Design > Delete Design Results...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Composite Beam Design > View/Revise Preferences...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Composite Beam Design > View/Revise Overwrites...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Composite Beam Design > Select Design Groups...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Composite Beam Design > Select Design Combinations...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Composite Beam Design > Interactive Design

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Composite Beam Design > Display Design Info...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Composite Beam Design > Make Auto Select Section Null...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Composite Beam Design > Change Design Section...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Composite Beam Design > Copy Design...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Composite Beam Design > Paste Design...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Composite Beam Design > Reset Design Section to Last Analysis

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Composite Beam Design > Verify Analysis vs Design Section...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Composite Beam Design > Verify All Members Passed...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Composite Beam Design > Reset All Overwrites...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Composite Beam Design > Delete Design Results...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Composite Column Design > View/Revise Preferences...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Composite Column Design > View/Revise Overwrites...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Composite Column Design > Select Design Groups...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Composite Column Design > Select Design Combinations...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Composite Column Design > Interactive Design

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Composite Column Design > Display Design Info...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Composite Column Design > Make Auto Select Section Null...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Composite Column Design > Change Design Section...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Composite Column Design > Reset Design Section to Last Analysis

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Composite Column Design > Verify Analysis vs Design Section...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Composite Column Design > Verify All Members Passed...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Composite Column Design > Reset All Overwrites...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Composite Column Design > Delete Design Results...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Steel Joist Design > View/Revise Preferences...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Steel Joist Design > View/Revise Overwrites...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Steel Joist Design > Lateral Bracing...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Steel Joist Design > Select Design Groups...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Steel Joist Design > Select Design Combinations...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Steel Joist Design > Interactive Design

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Steel Joist Design > Display Design Info...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Steel Joist Design > Make Auto Select Section Null...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Steel Joist Design > Change Design Section...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Steel Joist Design > Reset Design Section to Last Analysis

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Steel Joist Design > Verify Analysis vs Design Section...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Steel Joist Design > Verify All Members Passed...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Steel Joist Design > Reset All Overwrites...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Steel Joist Design > Delete Design Results...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Overwrite Frame Design Procedure...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Shear Wall Design > View/Revise Preferences...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Shear Wall Design > Define General Pier Sections...

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Shear Wall Design > Assign Pier Sections... > Uniform Reinforcing Pier Sections...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Shear Wall Design > Assign Pier Sections... > General Reinforcing Pier Sections...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Shear Wall Design > View/Revise Pier Overwrites...

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Shear Wall Design > View/Revise Spandrel Overwrites...

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Shear Wall Design > Select Design Combinations...

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Shear Wall Design > Interactive Design

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Shear Wall Design > Display Design Info...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Shear Wall Design > Make Auto Select Section Null...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Shear Wall Design > Verify Analysis vs Design Section...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Shear Wall Design > Reset All Overwrites...

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Shear Wall Design > Delete Design Results...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Concrete Slab Design > View/Revise Punching Check Overwrites...

```json
greyed out until a joint is selected, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Concrete Slab Design > Display Punching Check

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Concrete Slab Design > Reset All Punching Overwrites...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Concrete Slab Design > Delete Design Results...

```json
greyed out until the design has run, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Steel Connection Design > View/Revise Preferences...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Steel Connection Design > Select Design Combinations...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Steel Connection Design > Start Design/Check

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Steel Connection Design > Interactive Design

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Steel Connection Design > Display Design Info...

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Steel Connection Design > Verify All Connections Passed...

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Steel Connection Design > Reset All Overwrites...

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Steel Connection Design > Delete Design Results...

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Design > Live Load Reduction Factors...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Set Lateral Displacement Targets...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Set Time Period Targets...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Options > Database > Set Current Format File Source...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Options > Database > Edit Format File...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Options > Database > Write Table and Field Keys To XML File...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Options > Database > Set Table and Field Names...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Options > Database > Documentation to Word...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Options > Tolerances...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Options > Graphics Preferences...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Options > Architectural Plan Options...

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Options > Graphics Colors > Display...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Options > Graphics Colors > Output...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Options > Graphics Mode > Video Card(s) Information...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Options > Auto Save Model...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Tools > Set as active instance for API (Process ID: 0)

```json
This window is now the active instance for the API: the assistant and plug-ins attach to it.
```

### ok: Modeler window without the AI, menu: Tools > Add/Show Plugins...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Engine Commands > File > Model for ETABS (change)...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Engine Commands > File > Results from a Review Pack (.cpmx)...

```json
a pack's results were shown on the model, then cleared
```

### ok: Modeler window without the AI, menu: Engine Commands > File > SAP2000 .s2k Text File...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Engine Commands > Define > Tendon Sections...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Engine Commands > Define > Frame Section Rebar (Modify/Show Rebar)...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Engine Commands > Define > Hyperstatic Load Cases...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Engine Commands > Define > Punching Shear Overwrites...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Engine Commands > Define > Work Planes...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Engine Commands > Draw > Draw Circular Floors (centre, then edge)

```json
Click the centre of the circular floor on Story2.
```

### ok: Modeler window without the AI, menu: Engine Commands > Analyze > Show the Last Check's Marks

```json
Ready
```

### ok: Modeler window without the AI, menu: Engine Commands > Analyze > What the check looks for

```json
Ready
```

### ok: Modeler window without the AI, menu: Engine Commands > Analyze > Run Analysis and Design...

```json
Run Options: Analyze only / Analyze and Design / Design only, 5 designs, all or selected; closed without running
```

### ok: Modeler window without the AI, menu: Engine Commands > Analyze > Show Results from a Review Pack (.cpmx)...

```json
a pack's results were shown on the model, then cleared
```

### ok: Modeler window without the AI, menu: Engine Commands > Options > Program: ETABS (ETABS, SAP2000 or SAFE)...

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: File > Import > Tables from Excel (.xlsx)... (sap2000)

```json
Imported Tower and Base Story Definitions: 1 row; Story Definitions: 2 rows; Grid Definitions - Grid Lines: 5 rows; Material Properties - Concrete Data: 1 row; Frame Section Property Definitions - Con
```

### ok: Modeler window without the AI, menu: File > Print the active window... (sap2000)

```json
the printer was asked for the active window, drawn at 525 x 667
```

### ok: Modeler window without the AI, menu: Assign > Joint > Restraints... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Joint > Constraints... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Joint > Springs... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Joint > Masses... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Joint > Local Axes... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Joint > Panel Zones... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Joint > Merge Number... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Frame Sections... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Property Modifiers... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Material Property Overwrites... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Releases/Partial Fixity... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Local Axes... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Reverse Connectivity... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > End (Length) Offsets... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Insertion Point... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Output Stations... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > P-Delta Force... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Path... (sap2000)

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Assign > Frame > Tension/Compression Limits... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Hinges... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Hinge Overwrites... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Line Springs... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Line Mass... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Material Temperatures... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Automatic Frame Mesh... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Rebar Ratio for Creep Analysis... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Load Transfer Options... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Cable > Cable Properties... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Cable > Property Modifiers... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Cable > Material Property Overwrites... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Cable > Reverse Connectivity... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Cable > Output Stations... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Cable > Line Mass... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Cable > Material Temperatures... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Tendon > Tendon Properties... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Tendon > Local Axes... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Tendon > Tension/Compression Limits... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Tendon > Material Temperatures... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Area > Sections... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Area > Area Stiffness Modifiers (Shell)... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Area > Area Material Property Overwrites... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Area > Area Thickness Overwrites (Shells)... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Area > Local Axes... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Area > Reverse Local 3... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Area > Area Springs... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Area > Area Mass... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Area > Material Temperatures... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Area > Automatic Area Mesh... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Area > Edge Releases... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Area > Generate Edge Constraints... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Area > Rebar Ratio for Creep Analysis... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Solid > Properties... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Solid > Local Axes... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Solid > Surface Springs... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Solid > Material Temperatures... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Solid > Switch Faces... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Solid > Automatic Solid Mesh... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Solid > Generate Edge Constraints... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Link/Support > Link/Support Properties... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Link/Support > Frequency Dep. Link Props... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Link/Support > Property Modifier... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Link/Support > Local Axes... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Link/Support > Reverse Connectivity (sap2000)

```json
NLLink Reverse Connectivity: click a link/support object to reverse it. Esc ends.
```

### ok: Modeler window without the AI, menu: Assign > Joint Patterns... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Assign to Group... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Update All Generated Hinge Properties (sap2000)

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Assign > Clear Display of Assigns (sap2000)

```json
Ready
```

### ok: Modeler window without the AI, menu: Assign > Copy Assigns (sap2000)

```json
Select one frame, area or joint to copy its assignments from.
```

### ok: Modeler window without the AI, menu: Assign > Paste Assigns > Joint... (sap2000)

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Assign > Paste Assigns > Frame/Cable/Tendon... (sap2000)

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Assign > Paste Assigns > Area... (sap2000)

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Assign > Paste Assigns > Solid... (sap2000)

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Assign > Paste Assigns > Link... (sap2000)

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Assign > Joint Loads > Forces... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Joint Loads > Ground Displacements... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Joint Loads > Temperature... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame Loads > Distributed... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame Loads > Uniform in any direction... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame Loads > Point... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame Loads > Trapezoidal... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame Loads > Temperature... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame Loads > Strain... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Area Loads > Uniform... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Area Loads > Uniform in any direction... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Area Loads > Temperature... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Area Loads > Strain... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Section Properties > Cable Sections... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Section Properties > Solid Properties... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Section Properties > Frequency Dep. Link Props... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Section Properties > Hinge Properties... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Foundation Properties... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Foundation Assemblies... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Coordinate Systems/Grids... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Joint Constraints... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Joint Patterns... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Functions > Power Spectral Density... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Functions > Steady State... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Moving Loads > Lanes... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Moving Loads > Vehicles... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Moving Loads > Vehicle Classes... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Moving Loads > Moving Load Cases... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Floor Vibration > Excitation Sets... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Named Property Sets > Frame Property Modifiers... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Named Property Sets > Cable Property Modifiers... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Pushover Parameter Sets > ATC 40 Capacity Spectrum... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Pushover Parameter Sets > FEMA 356 Coefficient Method... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Pushover Parameter Sets > ASCE 41-13 NSP... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Pushover Parameter Sets > FEMA 440 Equivalent Linearization... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Pushover Parameter Sets > Force Displacement... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Named Sets > Pushover Curves... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Draw > Draw 1 Joint Link (sap2000)

```json
Click a point: a 1 Joint Link (a support link) goes there.
```

### ok: Modeler window without the AI, menu: Draw > Draw 2 Joint Link (sap2000)

```json
Click the link's I end.
```

### ok: Modeler window without the AI, menu: Draw > Quick Draw Link (sap2000)

```json
Click a joint (a 1 Joint Link there) or a frame (a link along it).
```

### ok: Modeler window without the AI, menu: Draw > Draw Isolated Foundation (sap2000)

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Draw > Draw Strip Foundation (sap2000)

```json
greyed out, as the program greys it
```

### ok: Modeler window without the AI, menu: Draw > Draw Developed Elevation Definition... (sap2000)

```json
no form, as in SAP2000: Draw Developed Elevation Definition: SAP2000 26.3 defines no developed elevation from this item (it shows no form), so n
```

### ok: Modeler window without the AI, menu: Draw > Draw Reference Point (sap2000)

```json
Draw Reference Point: SAP2000 26.3 keeps no reference point in the model (its box has Offset X and Offset Y only, and its file is the same before and after), so the Engine makes nothing either.
```

### ok: Modeler window without the AI, menu: Draw > Draw/Edit General Reference Line (sap2000)

```json
Draw Reference Point: SAP2000 26.3 keeps no reference point in the model (its box has Offset X and Offset Y only, and its file is the same before and after), so the Engine makes nothing either.
```

### ok: Modeler window without the AI, menu: Draw > Snap to > Points and Grid Intersections (sap2000)

```json
Snap to Points and Grid Intersections: off.
```

### ok: Modeler window without the AI, menu: Draw > Snap to > Ends and Midpoints (sap2000)

```json
Snap to Ends and Midpoints: on.
```

### ok: Modeler window without the AI, menu: Draw > Snap to > Intersections (sap2000)

```json
Snap to Intersections: on.
```

### ok: Modeler window without the AI, menu: Draw > Snap to > Perpendicular Projections (sap2000)

```json
Snap to Perpendicular Projections: on.
```

### ok: Modeler window without the AI, menu: Draw > Snap to > Lines and Edges (sap2000)

```json
Snap to Lines and Edges: on.
```

### ok: Modeler window without the AI, menu: Draw > Snap to > Fine Grid (sap2000)

```json
Snap to Fine Grid: on.
```

### ok: Modeler window without the AI, menu: Draw > New Labels... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Draw > Engine Extras > Draw Solid (8 corners) (sap2000)

```json
Click the solid's corner 1 of 8 (SAP2000's order: 1 2 along local 1, 1 3 along local 2, 1 5 along local 3).
```

### ok: Modeler window without the AI, menu: Edit > Replicate... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Edit > Move... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Edit > Divide Frames... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Edit > Extrude > Convert Lines To Areas (sap2000)

```json
Convert Lines To Areas: SAP2000 makes no area from these lines (it only clears the selection), and neither does the Engine. Use Add Areas between Lines or Extrude Lines to Areas.
```

### ok: Modeler window without the AI, menu: Edit > Extrude > Extrude Areas to Solids... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Edit > Extrude > Convert Areas To Solids (sap2000)

```json
The model has no solid property yet: define one first (Define > Section Properties > Solid Properties).
```

### ok: Modeler window without the AI, menu: Edit > Extrude > Add Solids between Areas... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Edit > Extrude > Add Areas between Lines (sap2000)

```json
The model has no solid property yet: define one first (Define > Section Properties > Solid Properties).
```

### ok: Modeler window without the AI, menu: Edit > Copy names of the selected objects (sap2000)

```json
The browser did not allow copying here.
```

### ok: Modeler window without the AI, menu: Edit > Hide the selected objects (sap2000)

```json
The browser did not allow copying here.
```

### ok: Modeler window without the AI, menu: Edit > Show all objects (sap2000)

```json
The browser did not allow copying here.
```

### ok: Modeler window without the AI, menu: Edit > Model Text... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Analyze > Check Model for Instabilities... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Analyze > Unlock Model (clear its results) (sap2000)

```json
the results were cleared; the model is unlocked
```

### ok: Modeler window without the AI, menu: Design > Steel Frame Design > View/Revise Preferences... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Concrete Frame Design > View/Revise Preferences... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Aluminum Frame Design > View/Revise Preferences... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Aluminum Frame Design > View/Revise Overwrites... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Cold-Formed Steel Frame Design > View/Revise Preferences... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Cold-Formed Steel Frame Design > View/Revise Overwrites... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Concrete Shell Design > View/Revise Preferences... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Options > Preferences > Dimensions/Tolerances... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Options > Colors > Display... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Options > Colors > Output... (sap2000)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame Section... (safe)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Slab or Wall Section... (safe)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Joint Restraints (Supports)... (safe)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Joint > Springs... (safe)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Releases... (safe)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Local Axes... (safe)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Insertion Point... (safe)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > End Length Offsets... (safe)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Property Modifiers... (safe)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Frame > Line Springs... (safe)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Shell > Property Modifiers... (safe)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Shell > Area Springs... (safe)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Assign > Assign Objects to Group... (safe)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Floor Openings... (safe)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Define > Slab Line Releases... (safe)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Draw > Snap and Story Options... (safe)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Concrete Slab Design > View/Revise Preferences... (safe)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Design > Concrete Slab Design > View/Revise Overwrites... (safe)

```json
SAFE's slab design overwrites form comes with the SAFE forms
```

### ok: Modeler window without the AI, menu: Options > Colors > Output... (safe)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Options > Miscellaneous Options... (safe)

```json
its form opened and closed
```

### ok: Modeler window without the AI, menu: Tools > SAFE Definition Tables... (safe)

```json
its form opened and closed
```

### ok: Modeler window without the AI, no errors on the page during the whole check

```json
ok
```

### ok: tool lateral_codes

```json
{"kind":"Seismic","codes":[{"code":"User Coefficient","method":"V = C W, spread up the height by w h^K.","programs":"ETABS, SAP2000","inputs":[{"key":"Dir","name":"Direction","default":"X","type":"choice","group":"Direction and Eccentricity","choices":["X","X+Ecc","X-Ecc","Y","Y+Ecc","Y-Ecc"],"about":"X+Ecc and X-Ecc move the force by the eccentricity across the building."},{"key":"Ecc","name":"Eccentricity ratio","default":"0.05","type":"number","group":"Direction and Eccentricity","choices":null,"about":"Of the plan size across the force."},{"key":"TopStory","name":"Top story","default":"","type":"story","group":"Story Range","choices":["Base","Story1","Story2","Story3","CPM-Roof"],"about":"Blank: the top story."},{"key":"BottomStory","name":"Bottom story","default":"","type":"story","group":"Story Range","choices":["Base","Story1","Story2","Story3","CPM-Roof"],"about":"Blank: the base. Forces go on the stories above it."},{"key":"C","name":"Base shear coefficient C","default":"0.1","type":"number","group":"Factors","choices":null,"about":null},{"key":"K","name":"Height exponent K","default":"1","type":"number","group":"Factors","choices":null,"about":null}]},{"code":"User Loads","method":"Story forces you give, at each story's mass center.","programs":"ETABS, SAP2000","inputs":[{"key":"Loads","name":"Story forces: story Fx Fy Mz; ...","default":"","type":"text","group":"User Loads","choices":null,"about":"One story per item, in the model's units, e.g. \"Story1 100 0 0; Story2 200 0 0\". Applied at each story's mass center."},{"key":"Ecc","name":"Eccentricity ratio","default":"0","type":"number","group":"Direction and Eccentricity","choices":null,"about":null},{"key":"TopStory","name":"Top story","default":"","type":"story","group":"Story Range","choices":["Base","Story1","Story2","Story3","CPM-Roof"],"about":"Blank: the top story."},{"key":"BottomStory","name":"Bottom story","default":"","type":"story","group":"Story Range","choices":["Base","Story1","Story2","Story3","CPM-Roof"],"about":"Blank: the base. Forces go on the stories above it."}]},{"code":"ASCE 7-22","method":"Equivalent lateral force (ASCE 7-22 12.8): Cs = SDS / (R/Ie), capped by SD1/T and SD1 TL/T², at least 0.044 SDS Ie and 0.01; k from T. SDS and SD1 from the USGS geodatabase.","programs":"ETABS, SAP2000","inputs":[{"key":"Dir","name":"Direction","default":"X","type":"choice","group":"Direction and Eccentricity","choices":["X","X+Ecc","X-Ecc","Y","Y+Ecc","Y-Ecc"],"about":"X+Ecc and X-Ecc move the force by the eccentricity across the building."},{"key":"Ecc","name":"Eccentricity ratio","default":"0.05","type":"number","group":"Direction and Eccentricity","choices":null,"about":"Of the plan size across the force."},{"key":"TopStory","name":"Top story","default":"","type":"story","group":"Story Range","choices":["Base","Story1","Story2","Story3","CPM-Roof"],"about":"Blank: the top story."},{"key":"BottomStory","name":"Bottom story","default":"","type":"story","group":"Story Range","choices":["Base","Story1","Story2","Story3","CPM-Roof"],"about":"Blank: the base. Forces go on the stories above it."},{"key":"Period","name":"Period","default":"Approximate","type":"choice","group":"Time Period","choices":["Approximate","User"],"about":"Approximate: Ct h^x. The Modeler has no analysis, so a program-calculated period is given as User."},{"key":"System","name":"Structural system (for Ct)","default":"Concrete moment frame","type":"choice","group":"Time Period","choices":["Concrete moment frame","Steel moment frame","Steel braced frame (eccentric)","All other"],"about":null},{"key":"Ct","name":"Ct (m)","default":"","type":"number","group":"Time Period","choices":null,"about":"Blank: from the system (a concrete moment frame: 0.0466)."},{"key":"x","name":"x","default":"","type":"number","group":"Time Period","choices":null,"about":"Blank: from the system (a concrete moment frame: 0.9)."},{"key":"UserT","name":"User period T (s)","default":"","type":"number","group":"Time Period","choices":null,"about":null},{"key":"R","name":"Response modification R","default":"8","type":"number","group":"Factors","choices":null,"about":null},{"key":"Omega","name":"Overstrength Ω0","default":"3","type":"number","group":"Factors","choices":null,"about":null},{"key":"Cd","name":"Deflection amplification Cd","default":"5.5","type":"number","group":"Factors","choices":null,"about":null},{"key":"I","name":"Importance factor Ie","default":"1","type":"number","group":"Factors","choices":null,"about":null},{"key":"S1","name":"S1 (g)","default":"0.6","type":"number","group":"Seismic Coefficients","choices":null,"about":null},{"key":"TL","name":"Long period TL (s)","default":"8","type":"number","group":"Seismic Coefficients","choices":null,"about":null},{"key":"SiteClass","name":"Site class","default":"D","type":"choice","group":"Seismic Coefficients","choices":["A","B","BC","C","CD","D","DE","E"],"about":null},{"key":"SDS","name":"SDS (g)","default":"","type":"number","group":"Seismic Coefficients","choices":null,"about":"Needed: from the USGS Seismic Design Geodatabase for the site class (ASCE 7-22 has no Fa and Fv tables)."},{"key":"SD1","name":"SD1 (g)","default":"","type":"number","group":"Seismic Coefficients","choices":null,"about":"Needed: from the USGS Seismic Design Geodatabase for the site class."},{"key":"CuCap","name":"Cap T at Cu Ta","default":"Yes","type":"choice","group":"Time Period","choices":["Yes","No"],"about":null}]},{"code":"ASCE 7-16","method":"Equivalent lateral force (ASCE 7 12.8): Cs = SDS / (R/Ie), capped by SD1/T and SD1 TL/T², at least 0.044 SDS Ie and 0.01; k from T.","programs":"ETABS, SAP2000","inputs":[{"key":"Dir","name":"Direction","default":"X","type":"choice","group":"Direction and Eccentricity","choices":["X","X+Ecc","X-Ecc","Y","Y+Ecc","Y-Ecc"],"about":"X+Ecc and X-Ecc move the force by the eccentricity across the building."},{"key":"Ecc","name":"Eccentricity ratio","default":"0.05","type":"number","group":"Direction and Eccentricity","choices":null,"about":"Of the plan size across the force."},{"key":"TopStory","name":"Top story","default":"","type":"story","group":"Story Range","choices":["Base","Story1","Story2","Story3","CPM-Roof"],"about":"Blank: the top story."},{"key":"BottomStory","name":"Bottom story","default":"","type":"story","group":"Story Range","choices":["Base","Story1","Story2","Story3","CPM-Roof"],"about":"Blank: the base. Forces go on the stories above it."},{"key":"Period","name":"Period","default":"Approximate","type":"choice","group":"Time Period","choices":["Approximate","User"],"about":"Approximate: Ct h^x. The Modeler has no analysis, so a program-calculated period is given as User."},{"key":"System","name":"Structural system (for Ct)","default":"Concrete moment frame","type":"choice","group":"Time Period","choices":["Concrete moment frame","Steel moment frame","Steel braced frame (eccentric)","All other"],"about":null},{"key":"Ct","name":"Ct (m)","default":"","type":"number","group":"Time Period","choices":null,"about":"Blank: from the system (a concrete moment frame: 0.0466)."},{"key":"x","name":"x","default":"","type":"number","group":"Time Period","choices":null,"about":"Blank: from the system (a concrete moment frame: 0.9)."},{"key":"UserT","name":"User period T (s)","default":"","type":"number","group":"Time Period","choices":null,"about":null},{"key":"R","name":"Response modification R","default":"8","type":"number","group":"Factors","choices":null,"about":null},{"key":"Omega","name":"Overstrength Ω0","default":"3","type":"number","group":"Factors","choices":null,"about":null},{"key":"Cd","name":"Deflection amplification Cd","default":"5.5","type":"number","group":"Factors","choices":null,"about":null},{"key":"I","name":"Importance factor Ie","default":"1","type":"number","group":"Factors","choices":null,"about":null},{"key":"Ss","name":"Ss (g)","default":"1.5","type":"number","group":"Seismic Coefficients","choices":null,"about":null},{"key":"S1","name":"S1 (g)","default":"0.6","type":"number","group":"Seismic Coefficients","choices":null,"about":null},{"key":"TL","name":"Long period TL (s)","default":"8","type":"number","group":"Seismic Coefficients","choices":null,"about":null},{"key":"SiteClass","name":"Site class","default":"D","type":"choice","group":"Seismic Coefficients","choices":["A","B","C","D","E"],"about":null},{"key":"Fa","name":"Fa","default":"","type":"number","group":"Seismic Coefficients","choices":null,"about":"Blank: from the site class table of the code's edition."},{"key":"Fv","name":"Fv","default":"","type":"number","group":"Seismic Coefficients","choices":null,"about":"Blank: from the site class table of the code's edition."},{"key":"SDS","name":"SDS (g)","default":"","type":"number","group":"Seismic Coefficients","choices":null,"about":"Blank: 2/3 Fa Ss."},{"key":"SD1","name":"SD1 (g)","default":"","type":"number","group":"Seismic Coefficients","choices":null,"about":"Blank: 2/3 Fv S1."},{"key":"CuCap","name":"Cap T at Cu Ta","default":"Yes","type":"choice","group":"Time Period","choices":["Yes","No"],"about":null}]},{"code":"ASCE 7-10","method":"Equivalent lateral force (ASCE 7 12.8): Cs = SDS / (R/Ie), capped by SD1/T and SD1 TL/T², at least 0.044 SDS Ie and 0.01; k from T.","programs":"ETABS, SAP2000","inputs":[{"key":"Dir","name":"Direction","default":"X","type":"choice","group":"Direction and Eccentricity","choices":["X","X+Ecc","X-Ecc","Y","Y+Ecc","Y-Ecc"],"about":"X+Ecc and X-Ecc move the force by the eccentricity across the building."},{"key":"Ecc","name":"Eccentricity ratio","default":"0.05","type":"number","group":"Direction and Eccentricity","choices":null,"about":"Of the plan size across the force."},{"key":"TopStory","name":"Top story","default":"","type":"story","group":"Story Range","choices":["Base","Story1","Story2","Story3","CPM-Roof"],"about":"Blank: the top story."},{"key":"BottomStory","name":"Bottom story","default":"","type":"story","group":"Story Range","choices":["Base","Story1","Story2","Story3","CPM-Roof"],"about":"Blank: the base. Forces go on the stories above it."},{"key":"Period","name":"Period","default":"Approximate","type":"choice","group":"Time Period","choices":["Approximate","User"],"about":"Approximate: Ct h^x. The Modeler has no analysis, so a program-calculated period is given as User."},{"key":"System","name":"Structural system (for Ct)","default":"Concrete moment frame","type":"choice","group":"Time Period","choices":["Concrete moment frame","Steel moment frame","Steel braced frame (eccentric)","All other"],"about":null},{"key":"Ct","name":"Ct (m)","default":"","type":"number","group":"Time Period","choices":null,"about":"Blank: from the system (a concrete moment frame: 0.0466)."},{"key":"x","name":"x","default":"","type":"number","group":"Time Period","choices":null,"about":"Blank: from the system (a concrete moment frame: 0.9)."},{"key":"UserT","name":"User period T (s)","default":"","type":"number","group":"Time Period","choices":null,"about":null},{"key":"R","name":"Response modification R","default":"8","type":"number","group":"Factors","choices":null,"about":null},{"key":"Omega","name":"Overstrength Ω0","default":"3","type":"number","group":"Factors","choices":null,"about":null},{"key":"Cd","name":"Deflection amplification Cd","default":"5.5","type":"number","group":"Factors","choices":null,"about":null},{"key":"I","name":"Importance factor Ie","default":"1","type":"number","group":"Factors","choices":null,"about":null},{"key":"Ss","name":"Ss (g)","default":"1.5","type":"number","group":"Seismic Coefficients","choices":null,"about":null},{"key":"S1","name":"S1 (g)","default":"0.6","type":"number","group":"Seismic Coefficients","choices":null,"about":null},{"key":"TL","name":"Long period TL (s)","default":"8","type":"number","group":"Seismic Coefficients","choices":null,"about":null},{"key":"SiteClass","name":"Site class","default":"D","type":"choice","group":"Seismic Coefficients","choices":["A","B","C","D","E"],"about":null},{"key":"Fa","name":"Fa","default":"","type":"number","group":"Seismic Coefficients","choices":null,"about":"Blank: from the site class table of the code's edition."},{"key":"Fv","name":"Fv","default":"","type":"number","group":"Seismic Coefficients","choices":null,"about":"Blank: from the site class table of the code's edition."},{"key":"SDS","name":"SDS (g)","default":"","type":"number","group":"Seismic Coefficients","choices":null,"about":"Blank: 2/3 Fa Ss."},{"key":"SD1","name":"SD1 (g)","default":"","type":"number","group":"Seismic Coefficients","choices":null,"about":"Blank: 2/3 Fv S1."},{"key":"CuCap","name":"Cap T at Cu Ta","default":"Yes","type":"choice","group":"Time Period","choices":["Yes","No"],"about":null}]},{"code":"ASCE 7-05","method":"Equivalent lateral force (ASCE 7 12.8): Cs = SDS / (R/Ie), capped by SD1/T and SD1 TL/T², at least 0.044 SDS Ie and 0.01; k from T.","programs":"ETABS, SAP2000","inputs":[{"key":"Dir","name":"Direction","default":"X","type":"choice","group":"Direction and Eccentricity","choices":["X","X+Ecc","X-Ecc","Y","Y+Ecc","Y-Ecc"],"about":"X+Ecc and X-Ecc move the force by the eccentricity across the building."},{"key":"Ecc","name":"Eccentricity ratio","default":"0.05","type":"number","group":"Direction and Eccentricity","choices":null,"about":"Of the plan size across the force."},{"key":"TopStory","name":"Top story","default":"","type":"story","group":"Story Range","choices":["Base","Story1","Story2","Story3","CPM-Roof"],"about":"Blank: the top story."},{"key":"BottomStory","name":"Bottom story","default":"","type":"story","group":"Story Range","choices":["Base","Story1","Story2","Story3","CPM-Roof"],"about":"Blank: the base. Forces go on the stories above it."},{"key":"Period","name":"Period","default":"Approximate","type":"choice","group":"Time Period","choices":["Approximate","User"],"about":"Approximate: Ct h^x. The Modeler has no analysis, so a program-calculated period is given as User."},{"key":"System","name":"Structural system (for Ct)","default":"Concrete moment frame","type":"choice","group":"Time Period","choices":["Concrete moment frame","Steel moment frame","Steel braced frame (eccentric)","All other"],"about":null},{"key":"Ct","name":"Ct (m)","default":"","type":"number","group":"Time Period","choices":null,"about":"Blank: from the system (a concrete moment frame: 0.0466)."},{"key":"x","name":"x","default":"","type":"number","group":"Time Period","choices":null,"about":"Blank: from the system (a concrete moment frame: 0.9)."},{"key":"UserT","name":"User period T (s)","default":"","type":"number","group":"Time Period","choices":null,"about":null},{"key":"R","name":"Response modification R","default":"8","type":"number","group":"Factors","choices":null,"about":null},{"key":"Omega","name":"Overstrength Ω0","default":"3","type":"number","group":"Factors","choices":null,"about":null},{"key":"Cd","name":"Deflection amplification Cd","default":"5.5","type":"number","group":"Factors","choices":null,"about":null},{"key":"I","name":"Importance factor Ie","default":"1","type":"number","group":"Factors","choices":null,"about":null},{"key":"Ss","name":"Ss (g)","default":"1.5","type":"number","group":"Seismic Coefficients","choices":null,"about":null},{"key":"S1","name":"S1 (g)","default":"0.6","type":"number","group":"Seismic Coefficients","choices":null,"about":null},{"key":"TL","name":"Long period TL (s)","default":"8","type":"number","group":"Seismic Coefficients","choices":null,"about":null},{"key":"SiteClass","name":"Site class","default":"D","type":"choice","group":"Seismic Coefficients","choices":["A","B","C","D","E"],"about":null},{"key":"Fa","name":"Fa","default":"","type":"number","group":"Seismic Coefficients","choices":null,"about":"Blank: from the site class table of the code's edition."},{"key":"Fv","name":"Fv","default":"","type":"number","group":"Seismic Coefficients","choices":null,"about":"Blank: from the site class table of the code's edition."},{"key":"SDS","name":"SDS (g)","default":"","type":"number","group":"Seismic Coefficients","choices":null,"about":"Blank: 2/3 Fa Ss."},{"key":"SD1","name":"SD1 (g)","default":"","type":"number","group":"Seismic Coefficients","choices":null,"about":"Blank: 2/3 Fv S1."},{"key":"CuCap","name":"Cap T at Cu Ta","default":"Yes","type":"choice","group":"Time Period","choices":["Yes","No"],"about":null}]},{"code":"KBC 2016","method":"Equivalent lateral force (ASCE 7 12.8): Cs = SDS / (R/Ie), capped by SD1/T and SD1 TL/T², at least 0.044 SDS Ie and 0.01; k from T.","programs":"ETABS, SAP2000","inputs":[{"key":"Dir","name":"Direction","default":"X","type":"choice","group":"Direction and Eccentricity","choices":["X","X+Ecc","X-Ecc","Y","Y+Ecc","Y-Ecc"],"about":"X+Ecc and X-Ecc move the force by the eccentricity across the building."},{"key":"Ecc","name":"Eccentricity ratio","default":"0.05","type":"number","group":"Direction and Eccentricity","choices":null,"about":"Of the plan size across the force."},{"key":"TopStory","name":"Top story","default":"","type":"story","group":"Story Range","choices":["Base","Story1","Story2","Story3","CPM-Roof"],"about":"Blank: the top story."},{"key":"BottomStory","name":"Bottom story","default":"","type":"story","group":"Story Range","choices":["Base","Story1","Story2","Story3","CPM-Roof"],"about":"Blank: the base. Forces go on the stories above it."},{"key":"Period","name":"Period","default":"Approximate","type":"choice","group":"Time Period","choices":["Approximate","User"],"about":"Approximate: Ct h^x. The Modeler has no analysis, so a program-calculated period is given as User."},{"key":"System","name":"Structural system (for Ct)","default":"Concrete moment frame","type":"choice","group":"Time Period","choices":["Concrete moment frame","Steel moment frame","Steel braced frame (eccentric)","All other"],"about":null},{"key":"Ct","name":"Ct (m)","default":"","type":"number","group":"Time Period","choices":null,"about":"Blank: from the system (a concrete moment frame: 0.0466)."},{"key":"x","name":"x","default":"","type":"number","group":"Time Period","choices":null,"about":"Blank: from the system (a concrete moment frame: 0.9)."},{"key":"UserT","name":"User period T (s)","default":"","type":"number","group":"Time Period","choices":null,"about":null},{"key":"R","name":"Response modification R","default":"8","type":"number","group":"Factors","choices":null,"about":null},{"key":"Omega","name":"Overstrength Ω0","default":"3","type":"number","group":"Factors","choices":null,"about":null},{"key":"Cd","name":"Deflection amplification Cd","default":"5.5","type":"number","group":"Factors","choices":null,"about":null},{"key":"I","name":"Importance factor Ie","default":"1","type":"number","group":"Factors","choices":null,"about":null},{"key":"Ss","name":"Ss (g)","default":"1.5","type":"number","group":"Seismic Coefficients","choices":null,"about":null},{"key":"S1","name":"S1 (g)","default":"0.6","type":"number","group":"Seismic Coefficients","choices":null,"about":null},{"key":"TL","name":"Long period TL (s)","default":"8","type":"number","group":"Seismic Coefficients","choices":null,"about":null},{"key":"SiteClass","name":"Site class","default":"D","type":"choice","group":"Seismic Coefficients","choices":["A","B","C","D","E"],"about":null},{"key":"Fa","name":"Fa","default":"","type":"number","group":"Seismic Coefficients","choices":null,"about":"Blank: from the site class table of the code's edition."},{"key":"Fv","name":"Fv","default":"","type":"number","group":"Seismic Coefficients","choices":null,"about":"Blank: from the site class table of the code's edition."},{"key":"SDS","name":"SDS (g)","default":"","type":"number","group":"Seismic Coefficients","choices":null,"about":"Blank: 2/3 Fa Ss."},{"key":"SD1","name":"SD1 (g)","default":"","type":"number","group":"Seismic Coefficients","choices":null,"about":"Blank: 2/3 Fv S1."},{"key":"CuCap","name":"Cap T at Cu Ta","default":"Yes","type":"choice","group":"Ti...
```

### ok: tool lateral_codes gives one code's inputs

```json
{"code":"ASCE 7-16","method":"MWFRS directional procedure (ASCE 7 27.3): qz = 0.613 Kz Kzt Kd Ke V², p = q G Cp, windward at qz, leeward at qh.","programs":"ETABS, SAP2000","inputs":[{"key":"Angle","name":"Wind direction (degrees from X)","default":"0","type":"number","group":"Exposure and Pressure Coefficients","choices":null,"about":null},{"key":"Speed","name":"Basic wind speed","default":"115","type":"number","group":"Wind Coefficients","choices":null,"about":null},{"key":"SpeedUnit","name":"Speed unit","default":"mph","type":"choice","group":"Wind Coefficients","choices":["m/s","km/h","mph"],"about":null},{"key":"Cpw","name":"Windward coefficient","default":"0.8","type":"number","group":"Exposure and Pressure Coefficients","choices":null,"about":null},{"key":"Cpl","name":"Leeward coefficient","default":"0.5","type":"number","group":"Exposure and Pressure Coefficients","choices":null,"about":null},{"key":"Width","name":"Exposure width","default":"","type":"number","group":"Exposure and Pressure Coefficients","choices":null,"about":"Blank: the plan size across the wind, from the model."},{"key":"TopStory","name":"Top story","default":"","type":"story","group":"Exposure Height","choices":["Base","Story1","Story2","Story3","CPM-Roof"],"about":"Blank: the top story."},{"key":"BottomStory","name":"Bottom story","default":"","type":"story","group":"Exposure Height","choices":["Base","Story1","Story2","Story3","CPM-Roof"],"about":"Blank: the base. Forces go on the stories above it."},{"key":"Exposure","name":"Exposure","default":"C","type":"choice","group":"Wind Coefficients","choices":["B","C","D"],"about":null},{"key":"Kzt","name":"Topographic Kzt","default":"1","type":"number","group":"Wind Coefficients","choices":null,"about":null},{"key":"Kd","name":"Directionality Kd","default":"0.85","type":"number","group":"Wind Coefficients","choices":null,"about":null},{"key":"Ke","name":"Ground elevation Ke","default":"1","type":"number","group":"Wind Coefficients","choices":null,"about":null},{"key":"G","name":"Gust factor G","default":"0.85","type":"number","group":"Wind Coefficients","choices":null,"about":null},{"key":"Iw","name":"Importance (ASCE 7-05)","default":"1","type":"number","group":"Wind Coefficients","choices":null,"about":null},{"key":"ASCECase","name":"Wind load case (Fig. 27.3-8)","default":"5","type":"choice","group":"Wind Case","choices":["1","2","3","4","5"],"about":"5: all four cases, as CSI makes them (the Modeler's pattern holds case 1 and lists the others' shear and torsion). 1 to 4: that case only, one pattern each."},{"key":"ASCEe1","name":"Eccentricity e1 (of the width)","default":"0.15","type":"number","group":"Wind Case","choices":null,"about":"Cases 2 and 4: ±0.15 of the width across the wind; give -0.15 for the other side."},{"key":"ASCEe2","name":"Eccentricity e2 (of the 90° width)","default":"0.15","type":"number","group":"Wind Case","choices":null,"about":"Case 4: ±0.15 of the width across the 90° wind."}],"kind":"Wind"}
```

### ok: tool set_lateral_load, seismic User Coefficient

```json
{"pattern":"CPM-EQ","kind":"Seismic","code":"User Coefficient","values":{},"results":{"C":0.1,"W":3448.38,"V":344.838,"k":1},"story_forces":[{"story":"Story1","elevation":3.2,"weight":1116.68,"fx":52.9604,"fy":0,"mz":0},{"story":"Story2","elevation":6.4,"weight":1076.68,"fx":102.127,"fy":0,"mz":0},{"story":"Story3","elevation":9.600000000000001,"weight":1011.51,"fx":143.917,"fy":0,"mz":0},{"story":"CPM-Roof","elevation":12.700000000000001,"weight":243.506,"fx":45.8337,"fy":0,"mz":0}],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, seismic User Loads

```json
{"pattern":"CPM-EQ","kind":"Seismic","code":"User Loads","values":{},"results":{},"story_forces":[{"story":"Story1","elevation":3.2,"weight":1116.68202652,"fx":0,"fy":0,"mz":0},{"story":"Story2","elevation":6.4,"weight":1076.6820265200004,"fx":0,"fy":0,"mz":0},{"story":"Story3","elevation":9.600000000000001,"weight":1011.50859812,"fx":0,"fy":0,"mz":0},{"story":"CPM-Roof","elevation":12.700000000000001,"weight":243.505714,"fx":0,"fy":0,"mz":0}],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, seismic ASCE 7-22

```json
{"pattern":"CPM-EQ","kind":"Seismic","code":"ASCE 7-22","values":{"SDS":"1.0","SD1":"0.6"},"results":{"Ta":0.458996,"SDS":1,"SD1":0.6,"T":0.458996,"Cs":0.125,"W":3448.38,"V":431.047,"k":1},"story_forces":[{"story":"Story1","elevation":3.2,"weight":1116.68,"fx":66.2005,"fy":0,"mz":0},{"story":"Story2","elevation":6.4,"weight":1076.68,"fx":127.658,"fy":0,"mz":0},{"story":"Story3","elevation":9.600000000000001,"weight":1011.51,"fx":179.896,"fy":0,"mz":0},{"story":"CPM-Roof","elevation":12.700000000000001,"weight":243.506,"fx":57.2921,"fy":0,"mz":0}],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, seismic ASCE 7-16

```json
{"pattern":"CPM-EQ","kind":"Seismic","code":"ASCE 7-16","values":{},"results":{"Ta":0.458996,"Fa":1,"Fv":1.7,"SDS":1,"SD1":0.68,"T":0.458996,"Cs":0.125,"W":3448.38,"V":431.047,"k":1},"story_forces":[{"story":"Story1","elevation":3.2,"weight":1116.68,"fx":66.2005,"fy":0,"mz":0},{"story":"Story2","elevation":6.4,"weight":1076.68,"fx":127.658,"fy":0,"mz":0},{"story":"Story3","elevation":9.600000000000001,"weight":1011.51,"fx":179.896,"fy":0,"mz":0},{"story":"CPM-Roof","elevation":12.700000000000001,"weight":243.506,"fx":57.2921,"fy":0,"mz":0}],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, seismic ASCE 7-10

```json
{"pattern":"CPM-EQ","kind":"Seismic","code":"ASCE 7-10","values":{},"results":{"Ta":0.458996,"Fa":1,"Fv":1.5,"SDS":1,"SD1":0.6,"T":0.458996,"Cs":0.125,"W":3448.38,"V":431.047,"k":1},"story_forces":[{"story":"Story1","elevation":3.2,"weight":1116.68,"fx":66.2005,"fy":0,"mz":0},{"story":"Story2","elevation":6.4,"weight":1076.68,"fx":127.658,"fy":0,"mz":0},{"story":"Story3","elevation":9.600000000000001,"weight":1011.51,"fx":179.896,"fy":0,"mz":0},{"story":"CPM-Roof","elevation":12.700000000000001,"weight":243.506,"fx":57.2921,"fy":0,"mz":0}],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, seismic ASCE 7-05

```json
{"pattern":"CPM-EQ","kind":"Seismic","code":"ASCE 7-05","values":{},"results":{"Ta":0.458996,"Fa":1,"Fv":1.5,"SDS":1,"SD1":0.6,"T":0.458996,"Cs":0.125,"W":3448.38,"V":431.047,"k":1},"story_forces":[{"story":"Story1","elevation":3.2,"weight":1116.68,"fx":66.2005,"fy":0,"mz":0},{"story":"Story2","elevation":6.4,"weight":1076.68,"fx":127.658,"fy":0,"mz":0},{"story":"Story3","elevation":9.600000000000001,"weight":1011.51,"fx":179.896,"fy":0,"mz":0},{"story":"CPM-Roof","elevation":12.700000000000001,"weight":243.506,"fx":57.2921,"fy":0,"mz":0}],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, seismic KBC 2016

```json
{"pattern":"CPM-EQ","kind":"Seismic","code":"KBC 2016","values":{},"results":{"Ta":0.458996,"Fa":1,"Fv":1.7,"SDS":1,"SD1":0.68,"T":0.458996,"Cs":0.125,"W":3448.38,"V":431.047,"k":1},"story_forces":[{"story":"Story1","elevation":3.2,"weight":1116.68,"fx":66.2005,"fy":0,"mz":0},{"story":"Story2","elevation":6.4,"weight":1076.68,"fx":127.658,"fy":0,"mz":0},{"story":"Story3","elevation":9.600000000000001,"weight":1011.51,"fx":179.896,"fy":0,"mz":0},{"story":"CPM-Roof","elevation":12.700000000000001,"weight":243.506,"fx":57.2921,"fy":0,"mz":0}],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, seismic UBC 97

```json
{"pattern":"CPM-EQ","kind":"Seismic","code":"UBC 97","values":{},"results":{"Ta":0.491779,"Ca":0.44,"Cv":0.64,"T":0.491779,"Cs":0.129412,"W":3448.38,"V":446.261,"k":1},"story_forces":[{"story":"Story1","elevation":3.2,"weight":1116.68,"fx":68.537,"fy":0,"mz":0},{"story":"Story2","elevation":6.4,"weight":1076.68,"fx":132.164,"fy":0,"mz":0},{"story":"Story3","elevation":9.600000000000001,"weight":1011.51,"fx":186.246,"fy":0,"mz":0},{"story":"CPM-Roof","elevation":12.700000000000001,"weight":243.506,"fx":59.3142,"fy":0,"mz":0}],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, seismic Eurocode 8 2004

```json
{"pattern":"CPM-EQ","kind":"Seismic","code":"Eurocode 8 2004","values":{},"results":{"Ta":0.504561,"ag":0.25,"S":1.15,"TB":0.2,"TC":0.6,"TD":2,"T":0.504561,"Sd":0.184295,"lambda":0.85,"Cs":0.156651,"W":3448.38,"V":540.191,"k":1},"story_forces":[{"story":"Story1","elevation":3.2,"weight":1116.68,"fx":82.9628,"fy":0,"mz":0},{"story":"Story2","elevation":6.4,"weight":1076.68,"fx":159.982,"fy":0,"mz":0},{"story":"Story3","elevation":9.600000000000001,"weight":1011.51,"fx":225.447,"fy":0,"mz":0},{"story":"CPM-Roof","elevation":12.700000000000001,"weight":243.506,"fx":71.7987,"fy":0,"mz":0}],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, seismic NBCC 2020

```json
{"pattern":"CPM-EQ","kind":"Seismic","code":"NBCC 2020","values":{},"results":{"Ta":0.504561,"T":0.504561,"S(T)":0.398175,"Cs":0.0585552,"W":3448.38,"V":201.921,"k":1},"story_forces":[{"story":"Story1","elevation":3.2,"weight":1116.68,"fx":31.0111,"fy":0,"mz":0},{"story":"Story2","elevation":6.4,"weight":1076.68,"fx":59.8005,"fy":0,"mz":0},{"story":"Story3","elevation":9.600000000000001,"weight":1011.51,"fx":84.271,"fy":0,"mz":0},{"story":"CPM-Roof","elevation":12.700000000000001,"weight":243.506,"fx":26.838,"fy":0,"mz":0}],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, seismic NBCC 2015

```json
{"pattern":"CPM-EQ","kind":"Seismic","code":"NBCC 2015","values":{},"results":{"Ta":0.504561,"T":0.504561,"S(T)":0.398175,"Cs":0.0585552,"W":3448.38,"V":201.921,"k":1},"story_forces":[{"story":"Story1","elevation":3.2,"weight":1116.68,"fx":31.0111,"fy":0,"mz":0},{"story":"Story2","elevation":6.4,"weight":1076.68,"fx":59.8005,"fy":0,"mz":0},{"story":"Story3","elevation":9.600000000000001,"weight":1011.51,"fx":84.271,"fy":0,"mz":0},{"story":"CPM-Roof","elevation":12.700000000000001,"weight":243.506,"fx":26.838,"fy":0,"mz":0}],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, seismic NBCC 2010

```json
{"pattern":"CPM-EQ","kind":"Seismic","code":"NBCC 2010","values":{},"results":{"Ta":0.504561,"T":0.504561,"S(T)":0.398175,"Cs":0.0585552,"W":3448.38,"V":201.921,"k":1},"story_forces":[{"story":"Story1","elevation":3.2,"weight":1116.68,"fx":31.0111,"fy":0,"mz":0},{"story":"Story2","elevation":6.4,"weight":1076.68,"fx":59.8005,"fy":0,"mz":0},{"story":"Story3","elevation":9.600000000000001,"weight":1011.51,"fx":84.271,"fy":0,"mz":0},{"story":"CPM-Roof","elevation":12.700000000000001,"weight":243.506,"fx":26.838,"fy":0,"mz":0}],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, seismic NBCC 2005

```json
{"pattern":"CPM-EQ","kind":"Seismic","code":"NBCC 2005","values":{},"results":{"Ta":0.504561,"T":0.504561,"S(T)":0.398175,"Cs":0.0585552,"W":3448.38,"V":201.921,"k":1},"story_forces":[{"story":"Story1","elevation":3.2,"weight":1116.68,"fx":31.0111,"fy":0,"mz":0},{"story":"Story2","elevation":6.4,"weight":1076.68,"fx":59.8005,"fy":0,"mz":0},{"story":"Story3","elevation":9.600000000000001,"weight":1011.51,"fx":84.271,"fy":0,"mz":0},{"story":"CPM-Roof","elevation":12.700000000000001,"weight":243.506,"fx":26.838,"fy":0,"mz":0}],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, seismic IS 1893:2016

```json
{"pattern":"CPM-EQ","kind":"Seismic","code":"IS 1893:2016","values":{},"results":{"Ta":0.504561,"T":0.504561,"Sa/g":2.5,"Ah":0.06,"Cs":0.06,"W":3448.38,"V":206.903,"k":2},"story_forces":[{"story":"Story1","elevation":3.2,"weight":1116.68,"fx":12.5825,"fy":0,"mz":0},{"story":"Story2","elevation":6.4,"weight":1076.68,"fx":48.527,"fy":0,"mz":0},{"story":"Story3","elevation":9.600000000000001,"weight":1011.51,"fx":102.576,"fy":0,"mz":0},{"story":"CPM-Roof","elevation":12.700000000000001,"weight":243.506,"fx":43.2168,"fy":0,"mz":0}],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, seismic IS 1893:2002

```json
{"pattern":"CPM-EQ","kind":"Seismic","code":"IS 1893:2002","values":{},"results":{"Ta":0.504561,"T":0.504561,"Sa/g":2.5,"Ah":0.06,"Cs":0.06,"W":3448.38,"V":206.903,"k":2},"story_forces":[{"story":"Story1","elevation":3.2,"weight":1116.68,"fx":12.5825,"fy":0,"mz":0},{"story":"Story2","elevation":6.4,"weight":1076.68,"fx":48.527,"fy":0,"mz":0},{"story":"Story3","elevation":9.600000000000001,"weight":1011.51,"fx":102.576,"fy":0,"mz":0},{"story":"CPM-Roof","elevation":12.700000000000001,"weight":243.506,"fx":43.2168,"fy":0,"mz":0}],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, wind User Loads

```json
{"pattern":"CPM-WIND","kind":"Wind","code":"User Loads","values":{},"results":{},"story_forces":[{"story":"Story1","elevation":3.2,"weight":1116.68202652,"fx":0,"fy":0,"mz":0},{"story":"Story2","elevation":6.4,"weight":1076.6820265200004,"fx":0,"fy":0,"mz":0},{"story":"Story3","elevation":9.600000000000001,"weight":1011.50859812,"fx":0,"fy":0,"mz":0},{"story":"CPM-Roof","elevation":12.700000000000001,"weight":243.505714,"fx":0,"fy":0,"mz":0}],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, wind ASCE 7-22

```json
{"pattern":"CPM-WIND","kind":"Wind","code":"ASCE 7-22","values":{},"results":{"Width":10,"qh":1.44953,"V":165.671,"ASCECase":5,"V case 1":165.671,"Mz case 2":186.38,"V case 3":194.09,"Mz case 4":341.379},"story_forces":[{"story":"Story1","elevation":3.2,"weight":1116.68,"fx":45.1488,"fy":0,"mz":0},{"story":"Story2","elevation":6.4,"weight":1076.68,"fx":47.0176,"fy":0,"mz":0},{"story":"Story3","elevation":9.600000000000001,"weight":1011.51,"fx":48.6781,"fy":0,"mz":0},{"story":"CPM-Roof","elevation":12.700000000000001,"weight":243.506,"fx":24.8268,"fy":0,"mz":0}],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, wind ASCE 7-16

```json
{"pattern":"CPM-WIND","kind":"Wind","code":"ASCE 7-16","values":{},"results":{"Width":10,"qh":1.44953,"V":165.671,"ASCECase":5,"V case 1":165.671,"Mz case 2":186.38,"V case 3":194.09,"Mz case 4":341.379},"story_forces":[{"story":"Story1","elevation":3.2,"weight":1116.68,"fx":45.1488,"fy":0,"mz":0},{"story":"Story2","elevation":6.4,"weight":1076.68,"fx":47.0176,"fy":0,"mz":0},{"story":"Story3","elevation":9.600000000000001,"weight":1011.51,"fx":48.6781,"fy":0,"mz":0},{"story":"CPM-Roof","elevation":12.700000000000001,"weight":243.506,"fx":24.8268,"fy":0,"mz":0}],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, wind ASCE 7-10

```json
{"pattern":"CPM-WIND","kind":"Wind","code":"ASCE 7-10","values":{},"results":{"Width":10,"qh":1.44953,"V":165.671,"ASCECase":5,"V case 1":165.671,"Mz case 2":186.38,"V case 3":194.09,"Mz case 4":341.379},"story_forces":[{"story":"Story1","elevation":3.2,"weight":1116.68,"fx":45.1488,"fy":0,"mz":0},{"story":"Story2","elevation":6.4,"weight":1076.68,"fx":47.0176,"fy":0,"mz":0},{"story":"Story3","elevation":9.600000000000001,"weight":1011.51,"fx":48.6781,"fy":0,"mz":0},{"story":"CPM-Roof","elevation":12.700000000000001,"weight":243.506,"fx":24.8268,"fy":0,"mz":0}],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, wind ASCE 7-05

```json
{"pattern":"CPM-WIND","kind":"Wind","code":"ASCE 7-05","values":{},"results":{"Width":10,"qh":0.887801,"V":101.47,"ASCECase":5,"V case 1":101.47,"Mz case 2":114.153,"V case 3":118.876,"Mz case 4":209.086},"story_forces":[{"story":"Story1","elevation":3.2,"weight":1116.68,"fx":27.6526,"fy":0,"mz":0},{"story":"Story2","elevation":6.4,"weight":1076.68,"fx":28.7972,"fy":0,"mz":0},{"story":"Story3","elevation":9.600000000000001,"weight":1011.51,"fx":29.8142,"fy":0,"mz":0},{"story":"CPM-Roof","elevation":12.700000000000001,"weight":243.506,"fx":15.2058,"fy":0,"mz":0}],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, wind Eurocode 1 2005

```json
{"pattern":"CPM-WIND","kind":"Wind","code":"Eurocode 1 2005","values":{},"results":{"Width":10,"qp(h)":1.22803,"V":171.444},"story_forces":[{"story":"Story1","elevation":3.2,"weight":1116.68,"fx":49.1556,"fy":0,"mz":0},{"story":"Story2","elevation":6.4,"weight":1076.68,"fx":49.1556,"fy":0,"mz":0},{"story":"Story3","elevation":9.600000000000001,"weight":1011.51,"fx":48.3876,"fy":0,"mz":0},{"story":"CPM-Roof","elevation":12.700000000000001,"weight":243.506,"fx":24.7448,"fy":0,"mz":0}],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, wind IS 875:2015

```json
{"pattern":"CPM-WIND","kind":"Wind","code":"IS 875:2015","values":{},"results":{"Width":10,"pz(h)":1.22517,"V":171.936},"story_forces":[{"story":"Story1","elevation":3.2,"weight":1116.68,"fx":49.3397,"fy":0,"mz":0},{"story":"Story2","elevation":6.4,"weight":1076.68,"fx":49.3397,"fy":0,"mz":0},{"story":"Story3","elevation":9.600000000000001,"weight":1011.51,"fx":48.5688,"fy":0,"mz":0},{"story":"CPM-Roof","elevation":12.700000000000001,"weight":243.506,"fx":24.6872,"fy":0,"mz":0}],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, wind IS 875:1987

```json
{"pattern":"CPM-WIND","kind":"Wind","code":"IS 875:1987","values":{},"results":{"Width":10,"pz(h)":1.22517,"V":171.936},"story_forces":[{"story":"Story1","elevation":3.2,"weight":1116.68,"fx":49.3397,"fy":0,"mz":0},{"story":"Story2","elevation":6.4,"weight":1076.68,"fx":49.3397,"fy":0,"mz":0},{"story":"Story3","elevation":9.600000000000001,"weight":1011.51,"fx":48.5688,"fy":0,"mz":0},{"story":"CPM-Roof","elevation":12.700000000000001,"weight":243.506,"fx":24.6872,"fy":0,"mz":0}],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, seismic AS 1170.4:2024

```json
{"pattern":"CPM-EQ","kind":"Seismic","code":"AS 1170.4:2024","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, seismic AS 1170 2007

```json
{"pattern":"CPM-EQ","kind":"Seismic","code":"AS 1170 2007","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, seismic ASCE 7-02

```json
{"pattern":"CPM-EQ","kind":"Seismic","code":"ASCE 7-02","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, seismic Dominican Republic R-001

```json
{"pattern":"CPM-EQ","kind":"Seismic","code":"Dominican Republic R-001","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, seismic KBC 2009

```json
{"pattern":"CPM-EQ","kind":"Seismic","code":"KBC 2009","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, seismic KDS 41 17 00:2019

```json
{"pattern":"CPM-EQ","kind":"Seismic","code":"KDS 41 17 00:2019","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, seismic KDS 41 17 00:2024

```json
{"pattern":"CPM-EQ","kind":"Seismic","code":"KDS 41 17 00:2024","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, seismic NBCC 2025

```json
{"pattern":"CPM-EQ","kind":"Seismic","code":"NBCC 2025","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, seismic NBCC 95

```json
{"pattern":"CPM-EQ","kind":"Seismic","code":"NBCC 95","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, seismic NEHRP 97

```json
{"pattern":"CPM-EQ","kind":"Seismic","code":"NEHRP 97","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, seismic NZS 1170 2004

```json
{"pattern":"CPM-EQ","kind":"Seismic","code":"NZS 1170 2004","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, seismic TCVN 9386:2012

```json
{"pattern":"CPM-EQ","kind":"Seismic","code":"TCVN 9386:2012","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, seismic TSC-2007

```json
{"pattern":"CPM-EQ","kind":"Seismic","code":"TSC-2007","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, seismic Italian NTC 2018

```json
{"pattern":"CPM-EQ","kind":"Seismic","code":"Italian NTC 2018","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, seismic Italian NTC 2008

```json
{"pattern":"CPM-EQ","kind":"Seismic","code":"Italian NTC 2008","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, seismic TSC-2018

```json
{"pattern":"CPM-EQ","kind":"Seismic","code":"TSC-2018","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, wind AS/NZS 1170.2:2021

```json
{"pattern":"CPM-WIND","kind":"Wind","code":"AS/NZS 1170.2:2021","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, wind AS/NZS 1170.2:2011

```json
{"pattern":"CPM-WIND","kind":"Wind","code":"AS/NZS 1170.2:2011","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, wind AS/NZS 1170.2:2002

```json
{"pattern":"CPM-WIND","kind":"Wind","code":"AS/NZS 1170.2:2002","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, wind ASCE 7-02

```json
{"pattern":"CPM-WIND","kind":"Wind","code":"ASCE 7-02","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, wind ASCE 7-95

```json
{"pattern":"CPM-WIND","kind":"Wind","code":"ASCE 7-95","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, wind ASCE 7-88

```json
{"pattern":"CPM-WIND","kind":"Wind","code":"ASCE 7-88","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, wind BS 6399-95

```json
{"pattern":"CPM-WIND","kind":"Wind","code":"BS 6399-95","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, wind Italian NTC 2018

```json
{"pattern":"CPM-WIND","kind":"Wind","code":"Italian NTC 2018","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, wind Italian NTC 2008

```json
{"pattern":"CPM-WIND","kind":"Wind","code":"Italian NTC 2008","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, wind KBC 2016

```json
{"pattern":"CPM-WIND","kind":"Wind","code":"KBC 2016","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, wind Mexican

```json
{"pattern":"CPM-WIND","kind":"Wind","code":"Mexican","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, wind NBCC 2025

```json
{"pattern":"CPM-WIND","kind":"Wind","code":"NBCC 2025","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, wind NBCC 2020

```json
{"pattern":"CPM-WIND","kind":"Wind","code":"NBCC 2020","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, wind NBCC 2015

```json
{"pattern":"CPM-WIND","kind":"Wind","code":"NBCC 2015","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, wind NBCC 2010

```json
{"pattern":"CPM-WIND","kind":"Wind","code":"NBCC 2010","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, wind NBCC 2005

```json
{"pattern":"CPM-WIND","kind":"Wind","code":"NBCC 2005","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, wind NBCC 95

```json
{"pattern":"CPM-WIND","kind":"Wind","code":"NBCC 95","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, wind TCVN 2737:2023

```json
{"pattern":"CPM-WIND","kind":"Wind","code":"TCVN 2737:2023","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, wind TCVN 2737:1995

```json
{"pattern":"CPM-WIND","kind":"Wind","code":"TCVN 2737:1995","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load, wind Turkish TS 498-97

```json
{"pattern":"CPM-WIND","kind":"Wind","code":"Turkish TS 498-97","values":{},"results":{},"story_forces":[],"error":null,"note":"The story forces are the pattern's joint loads, at each story's mass center with the eccentricity; they are worked out again after each change to the model. The .e2k carries them as joint loads."}
```

### ok: tool set_lateral_load takes the code load off CPM-EQ

```json
{"pattern":"CPM-EQ","code":"None","done":"CPM-EQ has no code load now; its story forces are taken off."}
```

### ok: tool delete_definition takes CPM-EQ out again

```json
{"done":"deleted load pattern CPM-EQ"}
```

### ok: tool set_lateral_load takes the code load off CPM-WIND

```json
{"pattern":"CPM-WIND","code":"None","done":"CPM-WIND has no code load now; its story forces are taken off."}
```

### ok: tool delete_definition takes CPM-WIND out again

```json
{"done":"deleted load pattern CPM-WIND"}
```

### ok: tool set_lateral_load says no to a code that is not there

```json
refused as it should: There is no seismic code 'ASCE 7-99' in ETABS. The codes: User Coefficient, User Loads, ASCE 7-22, ASCE 7-16, ASCE 7-10, ASCE 7-05, KBC 2016, UBC 97, Eurocode 8 2004, NBCC 2020, NBCC 2015, NBCC 2010, NBCC 2005, IS 1893:2016, IS 1893:2002, AS 1170.4:2024, AS 1170 2007, ASCE 7-02, Dominican Republic R-001, KBC 2009, KDS 41 17 00:2019, KDS 41 17 00:2024, NBCC 2025, NBCC 95, NEHRP 97, NZS 1170 2004, TCVN 9386:2012, TSC-2007, Italian NTC 2018, Italian NTC 2008, TSC-2018.
```

### ok: tool define_function, the ASCE 7-16 spectrum

```json
{"done":"The spectrum function CPM-RS, 61 points.","points":61,"first":[0,0.293333],"last":[8,0.063333]}
```

### ok: tool define_function, a sine history

```json
{"done":"The history function CPM-TH, 65 points.","points":65,"first":[0,0],"last":[2,-0]}
```

### ok: tool define_function says no to periods that go back

```json
refused as it should: The function CPM-BAD: the periods must go up (0.5 after 1).
```

### ok: tool define_function, ETABS's ASCE7-16 response spectrum form

```json
{"done":"The spectrum function CPM-ERS-ASCE716, 5 points.","points":5,"first":[0,0.5496],"last":[8,0.0579]}
```

### ok: tool define_function, ETABS's UBC 97 response spectrum form

```json
{"done":"The spectrum function CPM-ERS-UBC97, 7 points.","points":7,"first":[0,0.4],"last":[1.2,0.3333]}
```

### ok: tool define_function, ETABS's Sine time history form

```json
{"done":"The history function CPM-ETH-SINE, 33 points.","points":33,"first":[0,0],"last":[2,-0]}
```

### ok: tool define_function, ETABS's Ramp time history form

```json
{"done":"The history function CPM-ETH-RAMP, 3 points.","points":3,"first":[0,0],"last":[20,1]}
```

### ok: tool define_function, ETABS's Triangular time history form

```json
{"done":"The history function CPM-ETH-TRI, 7 points.","points":7,"first":[0,0],"last":[2,0]}
```

### ok: tool define_function, ETABS's User Periodic time history form

```json
{"done":"The history function CPM-ETH-PER, 3 points.","points":3,"first":[0,0],"last":[1,0]}
```

### ok: tool define_load_case, a response spectrum case

```json
{"done":"The Response Spectrum case CPM-RSX, 1 load."}
```

### ok: tool define_load_case, a linear modal history

```json
{"done":"The Linear Modal History case CPM-THX, 1 load."}
```

### ok: tool define_load_case, a nonlinear static case with P-Delta

```json
{"done":"The Nonlinear Static case CPM-NLS, 2 loads."}
```

### ok: tool define_load_case, a buckling case

```json
{"done":"The Buckling case CPM-BUCK, 1 load."}
```

### ok: tool define_load_case says no to a history in a spectrum case

```json
refused as it should: CPM-TH is a history function; a Response Spectrum case needs a spectrum function.
```

### ok: tool define_mass_source, the elements and a quarter of the live load

```json
{"done":"The mass source MsSrc1: the elements, Live × 0.25"}
```

### ok: tool define_pdelta, non-iterative from the mass

```json
{"done":"P-Delta: non-iterative."}
```

### ok: tool set_load_cases_to_run leaves the buckling case out

```json
{"done":"7 of 8 load cases set to run.","not_run":["CPM-BUCK"]}
```

### ok: tool set_load_cases_to_run runs every case again

```json
{"done":"8 of 8 load cases set to run.","not_run":[]}
```

### ok: tool order_load_cases moves the buckling case to the top

```json
{"order":["CPM-BUCK","Modal","Dead","Live","CPM-SDL","CPM-RSX","CPM-THX","CPM-NLS"]}
```

### ok: tool order_load_cases puts the cases back

```json
{"order":["Modal","Dead","Live","CPM-SDL","CPM-RSX","CPM-THX","CPM-NLS","CPM-BUCK"]}
```

### ok: tool assign_object_loads, a temperature on a beam

```json
{"done":"frame temperature loads in CPM-TEMP on 1 object.","objects":1}
```

### ok: tool assign_object_loads, a point load mid-span

```json
{"done":"frame point loads in Live on 1 object.","objects":1}
```

### ok: tool paste_object_loads, a beam's point load pasted on another beam

```json
{"done":"1 load of B1@Story1 pasted on 1 object.","loads":1}
```

### ok: tool define_table_rows, a shell load set

```json
{"table":"Shell Uniform Load Sets","name":"CPM-LSET","rows":1}
```

### ok: tool assign_shell_load_set, the set on a slab

```json
{"done":"CPM-LSET on 1 object.","objects":1}
```

### ok: tool assign_shell_load_set, None on a slab

```json
{"done":"Load sets off 1 object.","objects":1}
```

### ok: tool analysis_definitions

```json
{"functions":[{"name":"RampTH","kind":"history","damping":0.05,"points":[[0,0],[1,1],[4,1]],"source":null,"used_by":[],"sap_table":null,"sap_values":null,"etabs_table":null,"etabs_values":null,"etabs_points":null},{"name":"UnifTH","kind":"history","damping":0.05,"points":[[0,1],[1,1]],"source":null,"used_by":[],"sap_table":null,"sap_values":null,"etabs_table":null,"etabs_values":null,"etabs_points":null},{"name":"UnifRS","kind":"spectrum","damping":0.05,"points":[[0,1],[1,1]],"source":null,"used_by":[],"sap_table":null,"sap_values":null,"etabs_table":null,"etabs_values":null,"etabs_points":null},{"name":"UnifPSD","kind":"powerspecdensity","damping":0.05,"points":[[0,1],[1,1]],"source":null,"used_by":[],"sap_table":null,"sap_values":null,"etabs_table":null,"etabs_values":null,"etabs_points":null},{"name":"UnifSS","kind":"steadystate","damping":0.05,"points":[[0,1],[1,1]],"source":null,"used_by":[],"sap_table":null,"sap_values":null,"etabs_table":null,"etabs_values":null,"etabs_points":null},{"name":"CPM-RS","kind":"spectrum","damping":0.05,"points":[[0,0.293333],[0.05,0.452544],[0.1,0.611754],[0.1382,0.733333],[0.15,0.733333],[0.2,0.733333],[0.25,0.733333],[0.3,0.733333],[0.35,0.733333],[0.4,0.733333],[0.45,0.733333],[0.5,0.733333],[0.55,0.733333],[0.6,0.733333],[0.65,0.733333],[0.6909,0.733333],[0.7,0.72381],[0.75,0.675556],[0.8,0.633333],[0.85,0.596078],[0.9,0.562963],[0.95,0.533333],[1,0.506667],[1.1,0.460606],[1.2,0.422222],[1.3,0.389744],[1.4,0.361905],[1.5,0.337778],[1.6,0.316667],[1.7,0.298039],[1.8,0.281481],[1.9,0.266667],[2,0.253333],[2.1,0.24127],[2.2,0.230303],[2.3,0.22029],[2.4,0.211111],[2.5,0.202667],[2.6,0.194872],[2.7,0.187654],[2.8,0.180952],[2.9,0.174713],[3,0.168889],[3.1,0.163441],[3.2,0.158333],[3.3,0.153535],[3.4,0.14902],[3.5,0.144762],[3.6,0.140741],[3.7,0.136937],[3.8,0.133333],[3.9,0.129915],[4,0.126667],[4.5,0.112593],[5,0.101333],[5.5,0.092121],[6,0.084444],[6.5,0.077949],[7,0.072381],[7.5,0.067556],[8,0.063333]],"source":{"Type":"code","Code":"ASCE 7-16","v:Ss":"1.0","v:S1":"0.4","v:SiteClass":"D"},"used_by":["CPM-RSX"],"sap_table":null,"sap_values":null,"etabs_table":null,"etabs_values":null,"etabs_points":null},{"name":"CPM-TH","kind":"history","damping":0.05,"points":[[0,0],[0.03125,0.076536686],[0.0625,0.141421356],[0.09375,0.184775907],[0.125,0.2],[0.15625,0.184775907],[0.1875,0.141421356],[0.21875,0.076536686],[0.25,0],[0.28125,-0.076536686],[0.3125,-0.141421356],[0.34375,-0.184775907],[0.375,-0.2],[0.40625,-0.184775907],[0.4375,-0.141421356],[0.46875,-0.076536686],[0.5,0],[0.53125,0.076536686],[0.5625,0.141421356],[0.59375,0.184775907],[0.625,0.2],[0.65625,0.184775907],[0.6875,0.141421356],[0.71875,0.076536686],[0.75,0],[0.78125,-0.076536686],[0.8125,-0.141421356],[0.84375,-0.184775907],[0.875,-0.2],[0.90625,-0.184775907],[0.9375,-0.141421356],[0.96875,-0.076536686],[1,0],[1.03125,0.076536686],[1.0625,0.141421356],[1.09375,0.184775907],[1.125,0.2],[1.15625,0.184775907],[1.1875,0.141421356],[1.21875,0.076536686],[1.25,0],[1.28125,-0.076536686],[1.3125,-0.141421356],[1.34375,-0.184775907],[1.375,-0.2],[1.40625,-0.184775907],[1.4375,-0.141421356],[1.46875,-0.076536686],[1.5,0],[1.53125,0.076536686],[1.5625,0.141421356],[1.59375,0.184775907],[1.625,0.2],[1.65625,0.184775907],[1.6875,0.141421356],[1.71875,0.076536686],[1.75,0],[1.78125,-0.076536686],[1.8125,-0.141421356],[1.84375,-0.184775907],[1.875,-0.2],[1.90625,-0.184775907],[1.9375,-0.141421356],[1.96875,-0.076536686],[2,0]],"source":{"Type":"sine","period":"0.5","cycles":"4","amplitude":"0.2"},"used_by":["CPM-THX"],"sap_table":null,"sap_values":null,"etabs_table":null,"etabs_values":null,"etabs_points":null},{"name":"CPM-ERS-ASCE716","kind":"spectrum","damping":0.05,"points":[[0,0.5496],[0.0675,1.374],[0.3373,1.374],[1,0.4635],[8,0.0579]],"source":{"Type":"points"},"used_by":[],"sap_table":null,"sap_values":null,"etabs_table":"Functions - Response Spectrum - ASCE7-16","etabs_values":{"Ss":"2.29","S1":"0.869","TL":"8","SiteClass":"B","Fa":"0.9","Fv":"0.8","SDS":"1.374","SD1":"0.4635","DampRatio":"0.05"},"etabs_points":[[0,0.5496],[0.0675,1.374],[0.3373,1.374],[1,0.4635],[8,0.0579]]},{"name":"CPM-ERS-UBC97","kind":"spectrum","damping":0.05,"points":[[0,0.4],[0.08,1],[0.4,1],[0.6,0.6667],[0.8,0.5],[1,0.4],[1.2,0.3333]],"source":{"Type":"points"},"used_by":[],"sap_table":null,"sap_values":null,"etabs_table":"Functions - Response Spectrum - UBC 97","etabs_values":{"Ca":"0.4","Cv":"0.4","DampRatio":"0.05"},"etabs_points":[[0,0.4],[0.08,1],[0.4,1],[0.6,0.6667],[0.8,0.5],[1,0.4],[1.2,0.3333]]},{"name":"CPM-ETH-SINE","kind":"history","damping":0.05,"points":[[0,0],[0.0625,0.382683432365],[0.125,0.707106781187],[0.1875,0.923879532511],[0.25,1],[0.3125,0.923879532511],[0.375,0.707106781187],[0.4375,0.382683432365],[0.5,0],[0.5625,-0.382683432365],[0.625,-0.707106781187],[0.6875,-0.923879532511],[0.75,-1],[0.8125,-0.923879532511],[0.875,-0.707106781187],[0.9375,-0.382683432365],[1,0],[1.0625,0.382683432365],[1.125,0.707106781187],[1.1875,0.923879532511],[1.25,1],[1.3125,0.923879532511],[1.375,0.707106781187],[1.4375,0.382683432365],[1.5,0],[1.5625,-0.382683432365],[1.625,-0.707106781187],[1.6875,-0.923879532511],[1.75,-1],[1.8125,-0.923879532511],[1.875,-0.707106781187],[1.9375,-0.382683432365],[2,0]],"source":{"Type":"points"},"used_by":[],"sap_table":null,"sap_values":null,"etabs_table":"Functions - Time History - Sine","etabs_values":{"Period":"1","StepsPerCyc":"16","NumCycles":"2","Amplitude":"1"},"etabs_points":[[0,0],[0.0625,0.382683432365],[0.125,0.707106781187],[0.1875,0.923879532511],[0.25,1],[0.3125,0.923879532511],[0.375,0.707106781187],[0.4375,0.382683432365],[0.5,0],[0.5625,-0.382683432365],[0.625,-0.707106781187],[0.6875,-0.923879532511],[0.75,-1],[0.8125,-0.923879532511],[0.875,-0.707106781187],[0.9375,-0.382683432365],[1,-0],[1.0625,0.382683432365],[1.125,0.707106781187],[1.1875,0.923879532511],[1.25,1],[1.3125,0.923879532511],[1.375,0.707106781187],[1.4375,0.382683432365],[1.5,0],[1.5625,-0.382683432365],[1.625,-0.707106781187],[1.6875,-0.923879532511],[1.75,-1],[1.8125,-0.923879532511],[1.875,-0.707106781187],[1.9375,-0.382683432365],[2,-0]]},{"name":"CPM-ETH-RAMP","kind":"history","damping":0.05,"points":[[0,0],[1,1],[20,1]],"source":{"Type":"points"},"used_by":[],"sap_table":null,"sap_values":null,"etabs_table":"Functions - Time History - Ramp","etabs_values":{"RampTime":"1","Amplitude":"1","MaxTime":"20"},"etabs_points":[[0,0],[1,1],[20,1]]},{"name":"CPM-ETH-TRI","kind":"history","damping":0.05,"points":[[0,0],[0.25,1],[0.75,-1],[1,0],[1.25,1],[1.75,-1],[2,0]],"source":{"Type":"points"},"used_by":[],"sap_table":null,"sap_values":null,"etabs_table":"Functions - Time History - Triangular","etabs_values":{"Period":"1","NumCycles":"2","Amplitude":"1"},"etabs_points":[[0,0],[0.25,1],[0.75,-1],[1,0],[1.25,1],[1.75,-1],[2,0]]},{"name":"CPM-ETH-PER","kind":"history","damping":0.05,"points":[[0,0],[0.5,1],[1,0]],"source":{"Type":"points"},"used_by":[],"sap_table":null,"sap_values":null,"etabs_table":"Functions - Time History - User Periodic","etabs_values":{"NumCycles":"3"},"etabs_points":[[0,0],[0.5,1],[1,0]]}],"load_cases":[{"name":"Modal","type":"Modal - Eigen","initial_case":null,"max_modes":12,"min_modes":1,"modal_case":"Modal","modal_combo":"CQC","dir_combo":"SRSS","damping":0.05,"eccentricity":0,"steps":100,"step_size":0.01,"geometric":"None","run":true,"loads":[]},{"name":"Dead","type":"Linear Static","initial_case":null,"max_modes":12,"min_modes":1,"modal_case":"Modal","modal_combo":"CQC","dir_combo":"SRSS","damping":0.05,"eccentricity":0,"steps":100,"step_size":0.01,"geometric":"None","run":true,"loads":[{"pattern":"Dead","factor":1,"function":null,"angle":0,"arrival":0}]},{"name":"Live","type":"Linear Static","initial_case":null,"max_modes":12,"min_modes":1,"modal_case":"Modal","modal_combo":"CQC","dir_combo":"SRSS","damping":0.05,"eccentricity":0,"steps":100,"step_size":0.01,"geometric":"None","run":true,"loads":[{"pattern":"Live","factor":1,"function":null,"angle":0,"arrival":0}]},{"name":"CPM-SDL","type":"Linear Static","initial_case":null,"max_modes":12,"min_modes":1,"modal_case":"Modal","modal_combo":"CQC","dir_combo":"SRSS","damping":0.05,"eccentricity":0,"steps":100,"step_size":0.01,"geometric":"None","run":true,"loads":[{"pattern":"CPM-SDL","factor":1,"function":null,"angle":0,"arrival":0}]},{"name":"CPM-RSX","type":"Response Spectrum","initial_case":null,"max_modes":12,"min_modes":1,"modal_case":"Modal","modal_combo":"CQC","dir_combo":"SRSS","damping":0.05,"eccentricity":0.05,"steps":100,"step_size":0.01,"geometric":"None","run":true,"loads":[{"accel":"U1","factor":9.80665,"function":"CPM-RS","angle":0,"arrival":0}]},{"name":"CPM-THX","type":"Linear Modal History","initial_case":null,"max_modes":12,"min_modes":1,"modal_case":"Modal","modal_combo":"CQC","dir_combo":"SRSS","damping":0.05,"eccentricity":0,"steps":100,"step_size":0.02,"geometric":"None","run":true,"loads":[{"accel":"U1","factor":9.80665,"function":"CPM-TH","angle":0,"arrival":0}]},{"name":"CPM-NLS","type":"Nonlinear Static","initial_case":null,"max_modes":12,"min_modes":1,"modal_case":"Modal","modal_combo":"CQC","dir_combo":"SRSS","damping":0.05,"eccentricity":0,"steps":100,"step_size":0.01,"geometric":"P-Delta","run":true,"loads":[{"pattern":"Dead","factor":1.2,"function":null,"angle":0,"arrival":0},{"pattern":"Live","factor":0.5,"function":null,"angle":0,"arrival":0}]},{"name":"CPM-BUCK","type":"Buckling","initial_case":null,"max_modes":3,"min_modes":1,"modal_case":"Modal","modal_combo":"CQC","dir_combo":"SRSS","damping":0.05,"eccentricity":0,"steps":100,"step_size":0.01,"geometric":"None","run":true,"loads":[{"pattern":"Dead","factor":1,"function":null,"angle":0,"arrival":0}]},{"name":"CPM-TEMP","type":"Linear Static","initial_case":null,"max_modes":12,"min_modes":1,"modal_case":"Modal","modal_combo":"CQC","dir_combo":"SRSS","damping":0.05,"eccentricity":0,"steps":100,"step_size":0.01,"geometric":"None","run":true,"loads":[{"pattern":"CPM-TEMP","factor":1,"function":null,"angle":0,"arrival":0}]}],"cases_to_run":[{"name":"Modal","type":"Modal - Eigen","run":true},{"name":"Dead","type":"Linear Static","run":true},{"name":"Live","type":"Linear Static","run":true},{"name":"CPM-SDL","type":"Linear Static","run":true},{"name":"CPM-RSX","type":"Response Spectrum","run":true},{"name":"CPM-THX","type":"Linear Modal History","run":true},{"name":"CPM-NLS","type":"Nonlinear Static","run":true},{"name":"CPM-BUCK","type":"Buckling","run":true},{"name":"CPM-TEMP","type":"Linear Static","run":true}],"case_types":["Linear Static","Nonlinear Static","Modal - Eigen","Modal - Ritz","Response Spectrum","Linear Modal History","Linear Direct History","Nonlinear Modal History (FNA)","Nonlinear Direct History","Buckling"],"modal_combos":["CQC","SRSS","ABS","GMC","NRC 10 Percent","Double Sum"],"dir_combos":["SRSS","ABS","CQC3"],"mass_source":{"name":"MsSrc1","elements":true,"added_mass":true,"lateral":true,"vertical":false,"lump":true,"move":false,"move_x":0,"move_y":0,"loads":[{"pattern":"Live","factor":0.25}]},"mass_sources":[{"name":"MsSrc1","elements":true,"added_mass":true,"is_default":true,"lateral":true,"vertical":false,"lump":true,"move":false,"move_x":0,"move_y":0,"loads":[{"pattern":"Live","factor":0.25}]}],"pdelta":{"method":"non-iterative","iterations":1,"tolerance":0.001,"loads":[]},"load_kinds":["joint_force","joint_displacement","joint_temperature","frame_point","frame_trapezoid","frame_uniform","frame_temperature","frame_strain","shell_uniform","shell_temperature","shell_strain"]}
```

### ok: tool model_text

```json
{"sections":[{"section":"PROGRAM INFORMATION","lines":1},{"section":"CONTROLS","lines":4},{"section":"STORIES - IN SEQUENCE FROM TOP","lines":5},{"section":"GRIDS","lines":9},{"section":"DIAPHRAGM NAMES","lines":1},{"section":"MATERIAL PROPERTIES","lines":16},{"section":"REBAR DEFINITIONS","lines":17},{"section":"FRAME SECTIONS","lines":10},{"section":"CONCRETE SECTIONS","lines":8},{"section":"TENDON SECTIONS","lines":1},{"section":"SLAB PROPERTIES","lines":5},{"section":"DECK PROPERTIES","lines":1},{"section":"WALL PROPERTIES","lines":2},{"section":"LINK PROPERTIES","lines":3},{"section":"PANEL ZONE PROPERTIES","lines":2},{"section":"PIER/SPANDREL NAMES","lines":2},{"section":"POINT COORDINATES","lines":9},{"section":"LINE CONNECTIVITIES","lines":21},{"section":"AREA CONNECTIVITIES","lines":5},{"section":"POINT ASSIGNS","lines":10},{"section":"LINE ASSIGNS","lines":71},{"section":"AREA ASSIGNS","lines":14},{"section":"FUNCTIONS","lines":28},{"section":"LOAD PATTERNS","lines":4},{"section":"POINT OBJECT LOADS","lines":0},{"section":"FRAME OBJECT LOADS","lines":8},{"section":"SHELL OBJECT LOADS","lines":25},{"section":"ANALYSIS OPTIONS","lines":4},{"section":"MASS SOURCE","lines":2},{"section":"GENERALIZED DISPLACEMENTS","lines":0},{"section":"LOAD CASES","lines":23},{"section":"LOAD COMBINATIONS","lines":4},{"section":"STEEL DESIGN PREFERENCES","lines":11},{"section":"CONCRETE DESIGN PREFERENCES","lines":7},{"section":"COMPOSITE DESIGN PREFERENCES","lines":15},{"section":"COMPOSITE COLUMN DESIGN PREFERENCES","lines":8},{"section":"WALL DESIGN PREFERENCES","lines":8},{"section":"CONCRETE SLAB DESIGN PREFERENCES","lines":4},{"section":"CONCRETE SHELL DESIGN PREFERENCES","lines":6},{"section":"DIMENSION LINES","lines":1},{"section":"TABLE SETS","lines":0},{"section":"PROJECT INFORMATION","lines":1},{"section":"LOG","lines":4}],"note":"Read a section with model_text {section}, and change it with edit_model_text. Any section the program's .e2k has can be added, in its own syntax."}
```

### ok: tool model_text, one section

```json
{"section":"LOAD COMBINATIONS","lines":4,"text":"  COMBO  \"CPM-ULS\"  TYPE  \"Linear Add\"\n  COMBO  \"CPM-ULS\"  LOADCASE  \"Modal\"  SF  1.4\n  COMBO  \"CPM-ULS\"  LOADCASE  \"Dead\"  SF  1.4\n  COMBO  \"CPM-ULS\"  LOADCASE  \"CPM-SDL\"  SF  1.4","exists":true}
```

### ok: tool edit_model_text, a combination written by hand

```json
{"section":"LOAD COMBINATIONS","lines_before":4,"lines_after":6,"changes":{"combinations":"1 -> 2"},"applied":true}
```

### ok: tool edit_model_text says no to text that breaks the model

```json
refused as it should: Nothing was changed: the edit would leave the model broken (An assignment names line 'C1', which does not exist. An assignment names line 'C2', which does not exist. An assignment names line 'C3', which does not exist. An assignment names line 'C4', which does not exist. An assignment names line 'C5', which does not exist.).
```

### ok: tool define_material_data

```json
{"material":"CPM-S355","type":"Steel"}
```

### ok: tool define_material_data says no to Fu below Fy

```json
refused as it should: A steel needs Fy above 0 and Fu at least Fy.
```

### ok: tool define_frame_shape, a steel I with a modifier, colour, notes and fillet radius

```json
{"section":"CPM-W","shape":"Steel I/Wide Flange","area":null}
```

### ok: tool section_properties, a steel I's area

```json
{"A":0.01108,"J":7.074666666666667E-07,"I33":0.00046036549333333335,"I22":2.137233333333334E-05,"I23":0,"As2":0.005,"As3":0.005333333333333333,"S33Top":0.0018414619733333334,"S33Bot":0.0018414619733333334,"S22Left":0.00021372333333333337,"S22Right":0.00021372333333333337,"Z33":0.0020963600000000002,"Z22":0.00033170000000000004,"R33":0.20383628786430755,"R22":0.043919368741613916}
```

### ok: tool define_frame_shape, a pipe

```json
{"section":"CPM-PIPE","shape":"Steel Pipe","area":null}
```

### ok: tool define_frame_shape, an angle

```json
{"section":"CPM-ANGLE","shape":"Steel Angle","area":null}
```

### ok: tool define_frame_shape says no to a missing dimension

```json
refused as it should: Steel Pipe needs TW above 0 (outside diameter D, wall thickness TW).
```

### ok: tool define_frame_shape, a concrete trapezoid by its table fields

```json
{"section":"CPM-TRAP","shape":"Concrete Trapezoid"}
```

### ok: tool define_frame_shape, a nonprismatic section of 2 segments

```json
{"section":"CPM-NP","shape":"Nonprismatic"}
```

### ok: tool frame_section_to_sd, Copy to SD Section

```json
{"name":"FSec1","shape":"SD Section"}
```

### ok: ETABS forms: CPM-EQ22 made for the form round trip

```json
{"added":"CPM-EQ22"}
```

### ok: ETABS forms: CPM-EQUC made for the form round trip

```json
{"added":"CPM-EQUC"}
```

### ok: ETABS forms: CPM-W16 made for the form round trip

```json
{"added":"CPM-W16"}
```

### ok: ETABS forms: CPM-NOTX made for the form round trip

```json
{"added":"CPM-NOTX"}
```

### ok: ETABS forms: CPM-RSF made for the form round trip

```json
{"done":"The spectrum function CPM-RSF, 4 points.","points":4,"first":[0,0.5],"last":[4,0.15]}
```

### ok: ETABS forms: CPM-LS made for the form round trip

```json
{"done":"The Linear Static case CPM-LS, 1 load."}
```

### ok: ETABS forms: CPM-RSE made for the form round trip

```json
{"done":"The Response Spectrum case CPM-RSE, 1 load."}
```

### ok: ETABS form Load Pattern Definitions > ASCE 7-22 Seismic Load Pattern: Load Pattern Definitions - Auto Seismic - ASCE 7-22 set as the form sets it

```json
{"table":"Load Pattern Definitions - Auto Seismic - ASCE 7-22","name":"CPM-EQ22","rows":1}
```

### ok: ETABS form Load Pattern Definitions > User Defined Seismic Load Pattern (User Coefficient): Load Pattern Definitions - Auto Seismic - User Coefficient set as the form sets it

```json
{"table":"Load Pattern Definitions - Auto Seismic - User Coefficient","name":"CPM-EQUC","rows":1}
```

### ok: ETABS form Load Pattern Definitions > ASCE 7-16 Wind Load Pattern: Load Pattern Definitions - Auto Wind - ASCE 7-16 set as the form sets it

```json
{"table":"Load Pattern Definitions - Auto Wind - ASCE 7-16","name":"CPM-W16","rows":1}
```

### ok: ETABS form Load Pattern Definitions > Auto Notional Load Generation: Load Pattern Definitions - Auto Notional Loads set as the form sets it

```json
{"table":"Load Pattern Definitions - Auto Notional Loads","name":"CPM-NOTX","rows":1}
```

### ok: ETABS form Load Case Data (Linear Static): Load Case Definitions - Linear Static set as the form sets it

```json
{"table":"Load Case Definitions - Linear Static","name":"CPM-LS","rows":1}
```

### ok: ETABS form Load Case Data (Response Spectrum): Load Case Definitions - Response Spectrum set as the form sets it

```json
{"table":"Load Case Definitions - Response Spectrum","name":"CPM-RSE","rows":1}
```

### ok: ETABS form Load Case Data (Response Spectrum) > Modal Damping: Load Case Definitions - Damping - Modal set as the form sets it

```json
{"table":"Load Case Definitions - Damping - Modal","name":"CPM-RSE","rows":1}
```

### ok: ETABS form Load Combination Data: a combination with notes

```json
{"done":"added CPM-CMBN"}
```

### ok: ETABS form Add Default Design Combinations: a default design combination (not converted)

```json
{"done":"added DConS99"}
```

### ok: ETABS form AUTO CONSTRUCTION SEQUENCE CASE: set written as ETABS's own .e2k lines

```json
{"done":"AUTO CONSTRUCTION SEQUENCE CASE: set","lines":2}
```

### ok: ETABS form WALKING VIBRATIONS: CPM-WALK written as ETABS's own .e2k lines

```json
{"done":"WALKING VIBRATIONS: CPM-WALK","lines":3}
```

### ok: ETABS form FLOOR VIBRATION EXCITATION SET: CPM-EX written as ETABS's own .e2k lines

```json
{"done":"FLOOR VIBRATION EXCITATION SET: CPM-EX","lines":1}
```

### ok: ETABS form Auto Construction Sequence Load Case: its lines read back

```json
{"section":"AUTO CONSTRUCTION SEQUENCE CASE","lines":[["AUTOCONSTRUCTIONCASE","NAME","\"AutoSeq\"","NUMBERSTORIES","1","EXCLUDEDGROUP","\"All\"","USEINDESIGNCOMBOS","\"Yes\""],["AUTOCONSTRUCTIONCASE","LOADPAT","\"Dead\"","1"]]}
```

### ok: ETABS form Load Combination Data: a combination to convert

```json
{"done":"added CPM-CNV"}
```

### ok: ETABS form Load Combinations: Convert Combos to Nonlinear Cases

```json
{"done":"CPM-CNV is now the nonlinear static case CPM-CNV-NL","case":"CPM-CNV-NL"}
```

### ok: ETABS form NAMED FRAME MODIFIERS: CPM-FMOD written as ETABS's own .e2k lines

```json
{"done":"NAMED FRAME MODIFIERS: CPM-FMOD","lines":1}
```

### ok: ETABS form NAMED SHELL MODIFIERS: CPM-SHMOD written as ETABS's own .e2k lines

```json
{"done":"NAMED SHELL MODIFIERS: CPM-SHMOD","lines":1}
```

### ok: ETABS form NAMED FRAME RELEASES: CPM-FREL written as ETABS's own .e2k lines

```json
{"done":"NAMED FRAME RELEASES: CPM-FREL","lines":2}
```

### ok: ETABS form DATABASE TABLE NAMED SETS: CPM-DBSET written as ETABS's own .e2k lines

```json
{"done":"DATABASE TABLE NAMED SETS: CPM-DBSET","lines":3}
```

### ok: ETABS form Live Load Reduction Factor: Tributary Area (ASCE7-10), as the .e2k's RLLF line

```json
{"done":"live load reduction: Code ASCE7-10","e2k_line":true}
```

### ok: ETABS form Live Load Reduction By Stories Supported: two rows, kept with the model

```json
{"done":"live load reduction: Stories","e2k_line":false}
```

### ok: ETABS form Live Load Reduction Factor: back to the program's default

```json
{"done":"live load reduction: Code ASCE7-10","e2k_line":true}
```

### ok: ETABS form Steel Connection Design Preferences, Plate Depth Schedule: kept with the model

```json
{"done":"6 connection preferences set","kept":6}
```

### ok: ETABS Design menu settings read back

```json
{"rllf_line":["RLLF","METHOD","\"ASCE7-10\"","USEDEFAULTMIN","\"YES\""],"live_load_reduction":[{"Row":"Form","Method":"Code","Code":"ASCE7-10","Rate":"0.08","MinArea":"0","DefaultMin":"Yes","Single":"0.5","Multiple":"0.4","Columns":"Axial Load Only"}],"connection":[{"Group":"","Item":"Design Code","Value":"AISC 360-22"},{"Group":"Beam-Beam|Partial Depth","Item":"Bolt Spacing, S","Value":"3.5"},{"Group":"Column-Footing","Item":"Plate Thickness, T","Value":"1.25"},{"Group":"Schedule","Item":"Default Mode","Value":"Full Depth"},{"Group":"Schedule","Item":"Horizontal","Value":"12"},{"Group":"Schedule","Item":"Partial","Value":"32"}],"displacement_targets":[],"period_targets":[]}
```

### ok: ETABS form Lateral Displacement Targets: a target

```json
{"table":"Design Optimization - Lateral Displacement Targets","name":"Dead","rows":1}
```

### ok: ETABS form Time Period Targets: a target

```json
{"table":"Design Optimization - Time Period Targets","name":"Modal","rows":1}
```

### ok: Detailing > Drawing Format Properties, two items changed

```json
{"table":"Engine - Detailing Drawing Format Properties","name":"Drawing Format Properties","rows":2}
```

### ok: Detailing > Drawing Sheet Setup

```json
{"table":"Engine - Detailing Drawing Sheet Setup","name":"Drawing Sheet Setup","rows":1}
```

### ok: tool define_shell_type, a cracked drop panel

```json
{"section":"CPM-DROP","wall":false,"thickness":0.3}
```

### ok: tool define_shell_type, a ribbed slab

```json
{"section":"CPM-RIB","wall":false,"thickness":0.1}
```

### ok: tool define_shell_type says no to a ribbed slab with no ribs

```json
refused as it should: A ribbed slab needs its ribs: overall_depth, rib_width_top, rib_width_bottom, rib_spacing (and rib_direction 1 or 2).
```

### ok: tool define_deck, a filled deck

```json
{"section":"CPM-DECK","deck":true,"slab_depth":0.0875}
```

### ok: tool define_deck says no to a deck type the programs do not have

```json
refused as it should: The deck type is one of Filled, Unfilled, Solid Slab.
```

### ok: tool program_forms, the Analyze and Design menu forms

```json
{"designs":[{"design":"steel","name":"Steel Frame Design","code":"AISC 360-16","table_prefix":"Steel Frame Design Preferences - ","codes":["AISC 360-05","AISC 360-10","AISC 360-16","AISC 360-22","AISC ASD 89","AISC LRFD 93","AS 4100-1998","AS 4100-2020","BS 5950-2000","Chinese 2010","Chinese 2018","CSA S16-14","CSA S16-19","CSA S16-24","EN 1993-1-1-2005","EN 1993-1-1-2022","IS 800-2007","Italian NTC 2008","Italian NTC 2018","KBC 2009","KBC 2016","KDS 14 31 00 : 2022","NZS 3404-1997","SP 16-13330-2011","SP 16-13330-2017"],"overwrites":["Steel Frame Design Overwrites - AISC 360-16"]},{"design":"concrete","name":"Concrete Frame Design","code":"ACI 318-19","table_prefix":"Concrete Frame Design Preferences - ","codes":["ACI 318-08","ACI 318-11","ACI 318-14","ACI 318-19","ACI 318-25","AS 3600-09","AS 3600-2018","BS 8110-97","Chinese 2010","CSA A233-14","CSA A233-19","CSA A233-24","EN 1992-1-1-2023","Eurocode 2-2004","Hong Kong CP 2013","IS 456-2000","Italian NTC 2008","KBC 2009","KBC 2016","KDS 14 20 00:2022","Mexican RCDF 2004","Mexican RCDF 2017","NZS 3101-2006","Singapore CP 65-99","SP 63-13330-2012","TCVN 5574-2012","TCVN 5574-2018","TS 500-2000","TS 500-2000(R2018)"],"overwrites":["Concrete Beam Overwrites - ACI 318-19","Concrete Column Overwrites - ACI 318-19"]},{"design":"composite","name":"Composite Beam Design","code":"AISC 360-16","table_prefix":"Composite Beam Design Preferences - ","codes":["AISC 360-05","AISC 360-10","AISC 360-16","AISC 360-22","BS 5950-90","Chinese 2010","Chinese 2018","CSA S16-09","CSA S16-14","CSA S16-19","CSA S16-24","Eurocode 4-2004","IS 11384_2022","KDS 143180-2022"],"overwrites":["Composite Beam Design Overwrites - AISC 360-16"]},{"design":"composite_column","name":"Composite Column Design","code":"AISC 360-16","table_prefix":"Composite Column Design Preferences - ","codes":["AISC 360-10","AISC 360-16","AISC 360-22","Chinese 2010","CSA S16-19","CSA S16-24","Eurocode 4-2004","IS 11384:2022","KDS 14 31 00 : 2022"],"overwrites":["Composite Column Design Overwrites - AISC 360-16"]},{"design":"joist","name":"Steel Joist Design","code":"","table_prefix":"Steel Joist Design Preferences - ","codes":["SJI 100-2020","SJI-2010"],"overwrites":["Steel Joist Design Overwrites - SJI-2020"]},{"design":"shear_wall","name":"Shear Wall Design","code":"ACI 318-19","table_prefix":"Shear Wall Design Preferences - ","codes":["ACI 318-08","ACI 318-11","ACI 318-14","ACI 318-19","ACI 318-25","ACI 530-11 Masonry","AISC 360-22 Composite","AS 3600-09","AS 3600-2018","BS 8110-97","Chinese 2010","CSA A233-14","CSA A233-19","CSA A233-24","Eurocode 2-2004","Hong Kong CP 2013","IS 456-2000","KBC 2009","KBC 2016","KDS 14 20 00:2022","Mexican RCDF 2004","Mexican RCDF 2017","NZS 3101-2006","Singapore CP 65-99","SP 63-13330-2012","TS 500-2000","TS 500-2000(R2018)"],"overwrites":["Shear Wall Pier Design Overwrites - ACI 318-19","Shear Wall Spandrel Design Overwrites - ACI 318-19"]},{"design":"slab","name":"Concrete Slab Design","code":"ACI 318-19","table_prefix":"Concrete Slab Design Preferences - ","codes":["ACI 318-08","ACI 318-11","ACI 318-14","ACI 318-19","ACI 318-25","AS 3600-09","AS 3600-2018","BS 8110-97","Chinese 2010","CSA A233-14","CSA A233-19","Eurocode 2-2004","Eurocode 2-2023","Hong Kong CP 2013","IS 456-2000","Italian NTC 2008","KDS 14 20 00:2022","NZS 3101-2006","Singapore CP 65-99","SP 63-13330-2012","TS 500-2000"],"overwrites":["Concrete Slab Design Overwrites - Finite Element Based"]}],"analysis":[{"item":"Set Active Degrees of Freedom...","table":"Analysis Options - Active Degrees of Freedom","set":0},{"item":"Set Analysis Options: Nonlinear Hinges...","table":"Analysis Options - Analysis Model for Nonlinear Hinges","set":0},{"item":"Set Analysis Options: Design and Response Recovery...","table":"Analysis Options - Design and Response Recovery Options","set":0},{"item":"Automatic Mesh Settings for Floors...","table":"Analysis Options - Automatic Mesh Settings for Floors","set":0},{"item":"Automatic Rectangular Mesh Settings for Walls...","table":"Analysis Options - Automatic Rectangular Mesh Options for Walls","set":0},{"item":"Cracking Analysis Options...","table":"Analysis Options - Cracking Analysis Options","set":0},{"item":"Advanced SAPFire Options...","table":"Analysis Options - SAPFire Options","set":0}],"options":[{"group":"Preferences","item":"Dimensions/Tolerances...","table":"Preferences - Tolerance","set":0},{"group":"Preferences","item":"Graphics...","table":"Preferences - Graphics","set":0},{"group":"Colors","item":"Display...","table":"Options - Colors - Display","set":0},{"group":"Colors","item":"Output...","table":"Options - Colors - Output","set":0},{"group":"","item":"Miscellaneous Options...","table":"Miscellaneous Options","set":0}]}
```

### ok: tool set_program_form, a design code and one of its preferences

```json
{"design":"steel","code":"AISC 360-16","form":{"table":"Steel Frame Design Preferences - AISC 360-16","items":[{"field":"MultiMethod","name":"Multi-Response Design","value":""},{"field":"FrameType","name":"Frame Type","value":""},{"field":"SDC","name":"Seismic Design Category","value":""},{"field":"ImpFactor","name":"Importance Factor","value":""},{"field":"Rho","name":"Design System Rho","value":""},{"field":"Sds","name":"Design System Sds","value":""},{"field":"R","name":"Design System R","value":""},{"field":"Omega0","name":"Design System Omega0","value":""},{"field":"Cd","name":"Design System Cd","value":""},{"field":"DesProv","name":"Design Provision","value":""},{"field":"AnalMethod","name":"Analysis Method","value":""},{"field":"SOM","name":"Second Order Method","value":""},{"field":"SRedMethod","name":"Stiffness Reduction Method","value":""},{"field":"AddNotional","name":"Add Notional Load Case","value":""},{"field":"Beta","name":"Beta Factor","value":""},{"field":"BetaOmega","name":"Beta Omega Factor","value":""},{"field":"PhiBend","name":"Phi (Bending)","value":""},{"field":"PhiComp","name":"Phi (Compression)","value":""},{"field":"PhiTY","name":"Phi (Tension-Yielding)","value":""},{"field":"PhiTF","name":"Phi (Tension-Fracture)","value":""},{"field":"PhiShear","name":"Phi (Shear)","value":""},{"field":"PhiShSWRI","name":"Phi (Shear-Short Webbed Rolled I)","value":""},{"field":"PhiTors","name":"Phi (Torsion)","value":""},{"field":"OmegaBend","name":"Omega (Bending)","value":""},{"field":"OmegaComp","name":"Omega (Compression)","value":""},{"field":"OmegaTY","name":"Omega (Tension-Yielding)","value":""},{"field":"OmegaTF","name":"Omega (Tension-Fracture)","value":""},{"field":"OmegaShear","name":"Omega (Shear)","value":""},{"field":"OmegaShSWRI","name":"Omega (Shear-Short Webbed Rolled I)","value":""},{"field":"OmegaTors","name":"Omega (Torsion)","value":""},{"field":"SeismicCode","name":"Ignore Seismic Code?","value":""},{"field":"SpSeisLoad","name":"Ignore Special Seismic Load?","value":""},{"field":"PlugWelded","name":"Doubler Plate Plug-Welded?","value":""},{"field":"WeldingType","name":"HSS Welding Type","value":""},{"field":"RHSSSThick","name":"Reduced HSS Thickness","value":""},{"field":"CheckDefl","name":"Consider Deflection?","value":""},{"field":"DLRat","name":"DL Ratio","value":""},{"field":"SDLAndLLRat","name":"SDL+LL Ratio","value":""},{"field":"LLRat","name":"LL Ratio","value":""},{"field":"TotalRat","name":"Total Ratio","value":""},{"field":"TotalCamber","name":"Total Camber Limit","value":""},{"field":"PatLLF","name":"Pattern Live Load Factor","value":"0.7"},{"field":"DCLimit","name":"D/C Ratio Limit","value":""},{"field":"MaxIter","name":"Maximum Iterations","value":""}]}}
```

### ok: tool set_program_form, Set Active Degrees of Freedom

```json
{"form":{"table":"Analysis Options - Active Degrees of Freedom","items":[{"field":"UX","name":"UX","value":"Yes"},{"field":"UY","name":"UY","value":"Yes"},{"field":"UZ","name":"UZ","value":"Yes"},{"field":"RX","name":"RX","value":"Yes"},{"field":"RY","name":"RY","value":"Yes"},{"field":"RZ","name":"RZ","value":"No"}]}}
```

### ok: tool set_program_form says no to an item the form does not have

```json
refused as it should: 'Steel Frame Design Preferences - AISC 360-16' has no item 'No Such Item'. Its items: Multi-Response Design, Frame Type, Seismic Design Category, Importance Factor, Design System Rho, Design System Sds, Design System R, Design System Omega0, Design System Cd, Design Provision, Analysis Method, Second Order Method, Stiffness Reduction Method, Add Notional Load Case, Beta Factor, Beta Omega Factor, Phi (Bending), Phi (Compression), Phi (Tension-Yielding), Phi (Tension-Fracture), Phi (Shear), Phi (Shear-Short Webbed Rolled I), Phi (Torsion), Omega (Bending), Omega (Compression), Omega (Tension-Yielding), Omega (Tension-Fracture), Omega (Shear), Omega (Shear-Short Webbed Rolled I), Omega (Torsion), Ignore Seismic Code?, Ignore Special Seismic Load?, Doubler Plate Plug-Welded?, HSS Welding Type, Reduced HSS Thickness, Consider Deflection?, DL Ratio, SDL+LL Ratio, LL Ratio, Total Ratio, Total Camber Limit, Pattern Live Load Factor, D/C Ratio Limit, Maximum Iterations.
```

### ok: tool set_program_form, a steel preference on the design's .e2k line (Demand/Capacity Ratio Limit)

```json
{"items":1}
```

### ok: tool set_program_form says no to a word the .e2k cannot hold

```json
refused as it should: 'BAD WORD' is not an .e2k word.
```

### ok: tool set_program_form, Options > Preferences > Dimensions/Tolerances

```json
{"form":{"table":"Preferences - Tolerance","items":[{"field":"MergeTol","name":"Auto Merge Tolerance","value":"0.0013"},{"field":"MaxInclVertCol","name":"Maximum Inclination of Vertical Columns (deg)","value":""},{"field":"MaxInclHorzBmFlr","name":"Maximum Inclination of Horizontal Beams and Floors (deg)","value":""}]}}
```

### ok: tool set_program_form, Options > Colors > Display

```json
{"form":{"table":"Options - Colors - Display","items":[{"field":"DeviceType","name":"Device Type","value":""},{"field":"ColorColumns","name":"Columns","value":""},{"field":"ColorBeams","name":"Beams","value":""},{"field":"ColorBraces","name":"Braces","value":""},{"field":"ColorLinks","name":"Links","value":""},{"field":"ColorSprings","name":"Springs","value":""},{"field":"ColorTendons","name":"Tendons","value":""},{"field":"ColorSlabPanels","name":"Slab Panels","value":""},{"field":"ColorWalls","name":"Walls","value":""},{"field":"ColorFloors","name":"Floors","value":""},{"field":"ColorNullObjects","name":"Null Objects","value":""},{"field":"ColorOpenings","name":"Openings","value":""},{"field":"ColorColStripA","name":"Column Strip A","value":""},{"field":"ColorColStripB","name":"Column Strip B","value":""},{"field":"ColorMidStripA","name":"Middle Strip A","value":""},{"field":"ColorMidStripB","name":"Middle Strip B","value":""},{"field":"ColorStripEdge","name":"Strip Edge","value":""},{"field":"ColorOtherStripFill","name":"Other Strip Fill","value":""},{"field":"ColorSupportLines","name":"Support Lines","value":""},{"field":"ColorDimLines","name":"Dimension Lines","value":""},{"field":"ColorText","name":"Text","value":""},{"field":"ColorGridLines","name":"Grid Lines","value":""},{"field":"ColorBackground","name":"Background","value":""},{"field":"ColorUserMeshEdge","name":"User Mesh Edge","value":""},{"field":"ColorStlDesign","name":"Steel Design","value":""},{"field":"ColorCompDesign","name":"Composite Design","value":""},{"field":"ColorConcDesign","name":"Concrete Design","value":""},{"field":"ColorNoDesign","name":"No Design","value":""},{"field":"TransColumns","name":"Transparency Columns","value":""},{"field":"TransBeams","name":"Transparency Beams","value":""},{"field":"TransBraces","name":"Transparency Braces","value":""},{"field":"TransFloors","name":"Transparency Floors","value":""},{"field":"TransWalls","name":"Transparency Walls","value":""},{"field":"TransLinks","name":"Transparency Links","value":""},{"field":"Darkness","name":"Darkness","value":"0.5"}]}}
```

### ok: tool set_program_form, a colour form back to the program's default

```json
{"form":{"table":"Options - Colors - Display","items":[{"field":"DeviceType","name":"Device Type","value":""},{"field":"ColorColumns","name":"Columns","value":""},{"field":"ColorBeams","name":"Beams","value":""},{"field":"ColorBraces","name":"Braces","value":""},{"field":"ColorLinks","name":"Links","value":""},{"field":"ColorSprings","name":"Springs","value":""},{"field":"ColorTendons","name":"Tendons","value":""},{"field":"ColorSlabPanels","name":"Slab Panels","value":""},{"field":"ColorWalls","name":"Walls","value":""},{"field":"ColorFloors","name":"Floors","value":""},{"field":"ColorNullObjects","name":"Null Objects","value":""},{"field":"ColorOpenings","name":"Openings","value":""},{"field":"ColorColStripA","name":"Column Strip A","value":""},{"field":"ColorColStripB","name":"Column Strip B","value":""},{"field":"ColorMidStripA","name":"Middle Strip A","value":""},{"field":"ColorMidStripB","name":"Middle Strip B","value":""},{"field":"ColorStripEdge","name":"Strip Edge","value":""},{"field":"ColorOtherStripFill","name":"Other Strip Fill","value":""},{"field":"ColorSupportLines","name":"Support Lines","value":""},{"field":"ColorDimLines","name":"Dimension Lines","value":""},{"field":"ColorText","name":"Text","value":""},{"field":"ColorGridLines","name":"Grid Lines","value":""},{"field":"ColorBackground","name":"Background","value":""},{"field":"ColorUserMeshEdge","name":"User Mesh Edge","value":""},{"field":"ColorStlDesign","name":"Steel Design","value":""},{"field":"ColorCompDesign","name":"Composite Design","value":""},{"field":"ColorConcDesign","name":"Concrete Design","value":""},{"field":"ColorNoDesign","name":"No Design","value":""},{"field":"TransColumns","name":"Transparency Columns","value":""},{"field":"TransBeams","name":"Transparency Beams","value":""},{"field":"TransBraces","name":"Transparency Braces","value":""},{"field":"TransFloors","name":"Transparency Floors","value":""},{"field":"TransWalls","name":"Transparency Walls","value":""},{"field":"TransLinks","name":"Transparency Links","value":""},{"field":"Darkness","name":"Darkness","value":""}]}}
```

### ok: tool define_spring, a point spring

```json
{"spring":"CPM-PS","kind":"point"}
```

### ok: tool define_spring, an area spring

```json
{"spring":"CPM-AS","kind":"area"}
```

### ok: tool define_spring says no to a value the kind does not have

```json
refused as it should: A line spring has U1, U2, U3, R1, not 'UX'.
```

### ok: tool assign_frame_data, pinned ends, top center and cracked

```json
{"assigned":1}
```

### ok: tool assign_frame_data says no to torsion released at both ends

```json
refused as it should: T released at both ends leaves the member unstable.
```

### ok: tool assign_frame_data, partial fixity springs on the released ends

```json
{"assigned":1}
```

### ok: tool assign_frame_data says no to a partial fixity spring on an end not released

```json
refused as it should: A partial fixity spring needs its release: M2 is not released at the start.
```

### ok: tool assign_frame_data, insertion point mirror and joint offsets

```json
{"assigned":1}
```

### ok: tool assign_frame_data, a concrete beam's design overwrite (View/Revise Overwrites)

```json
{"assigned":1}
```

### ok: tool assign_frame_data, auto hinges at both ends and a third at midspan (M3 in ETABS, whose ASCE 41-17 beam table has no V2)

```json
{"assigned":1}
```

### ok: tool assign_frame_data says no to a hinge beyond the member

```json
refused as it should: A hinge's relative distance is from 0 to 1 of the member's length.
```

### ok: tool property_definitions, the beam's hinges

```json
{"program":"etabs","material_types":["Concrete","Steel","Rebar","Tendon","Aluminum","ColdFormed","Masonry","Other"],"material_values":[{"key":"WEIGHTPERVOLUME","label":"Weight per unit volume"},{"key":"E","label":"Modulus of elasticity"},{"key":"U","label":"Poisson's ratio"},{"key":"A","label":"Coefficient of thermal expansion"},{"key":"FC","label":"Specified concrete compressive strength f'c"},{"key":"FY","label":"Minimum yield stress Fy"},{"key":"FU","label":"Minimum tensile stress Fu"},{"key":"FYE","label":"Expected yield stress Fye"},{"key":"FUE","label":"Expected tensile stress Fue"}],"material_texts":{"HYSTYPE":["Elastic","Kinematic","Takeda","Pivot","Concrete","BRB Hardening","Degrading","Isotropic"],"SSTYPE":["Simple","Mander","Park","User","250ksi","270ksi"],"TIMEDEPCONCCODE":[]},"material_nonlinear":{"Concrete":{"keys":["HYSTYPE","ENERGYDEGFACT","SSTYPE","STRAINATFC","STRAINATULTIMATE","FINALSLOPE","IOTENSION","LSTENSION","CPTENSION","IOCOMPRESSION","LSCOMPRESSION","CPCOMPRESSION"],"defaults":{"HYSTYPE":"Concrete","ENERGYDEGFACT":"0","SSTYPE":"Mander","STRAINATFC":"0.002","STRAINATULTIMATE":"0.005","FINALSLOPE":"-0.1","IOTENSION":"0.01","LSTENSION":"0.02","CPTENSION":"0.05","IOCOMPRESSION":"0.003","LSCOMPRESSION":"0.006","CPCOMPRESSION":"0.015"}},"Steel":{"keys":["HYSTYPE","SSTYPE","STRAINATHARDENING","STRAINATMAXSTRESS","STRAINATRUPTURE","FINALSLOPE","IOTENSION","LSTENSION","CPTENSION","IOCOMPRESSION","LSCOMPRESSION","CPCOMPRESSION"],"defaults":{"HYSTYPE":"Kinematic","SSTYPE":"Simple","STRAINATHARDENING":"0.015","STRAINATMAXSTRESS":"0.11","STRAINATRUPTURE":"0.17","STRAINATULTIMATE":"0.09","FINALSLOPE":"-0.1","IOTENSION":"0.01","LSTENSION":"0.02","CPTENSION":"0.05","IOCOMPRESSION":"0.005","LSCOMPRESSION":"0.01","CPCOMPRESSION":"0.02"}},"Rebar":{"keys":["HYSTYPE","SSTYPE","STRAINATHARDENING","STRAINATULTIMATE","FINALSLOPE","IOTENSION","LSTENSION","CPTENSION","IOCOMPRESSION","LSCOMPRESSION","CPCOMPRESSION"],"defaults":{"HYSTYPE":"Kinematic","SSTYPE":"Simple","STRAINATHARDENING":"0.01","STRAINATMAXSTRESS":"0.11","STRAINATRUPTURE":"0.17","STRAINATULTIMATE":"0.09","FINALSLOPE":"-0.1","IOTENSION":"0.01","LSTENSION":"0.02","CPTENSION":"0.05","IOCOMPRESSION":"0.005","LSCOMPRESSION":"0.01","CPCOMPRESSION":"0.02"}},"Tendon":{"keys":["HYSTYPE","SSTYPE","FINALSLOPE","IOTENSION","LSTENSION","CPTENSION","IOCOMPRESSION","LSCOMPRESSION","CPCOMPRESSION"],"defaults":{"HYSTYPE":"Kinematic","SSTYPE":"270ksi","FINALSLOPE":"-0.1","IOTENSION":"0.015","LSTENSION":"0.023","CPTENSION":"0.03","IOCOMPRESSION":"0.015","LSCOMPRESSION":"0.023","CPCOMPRESSION":"0.03"}},"Aluminum":{"keys":[],"defaults":{}},"ColdFormed":{"keys":[],"defaults":{}},"Masonry":{"keys":[],"defaults":{}},"Other":{"keys":[],"defaults":{}}},"material_tables":{"Acceptance Criteria":["IOTens","LSTens","CPTens","IOComp","LSComp","CPComp","IgnoreTens"],"Aluminum Data":["AlumType","Alloy","Fcy","Fty","Ftu","Fsu","SSHysType"],"Basic Mechanical Properties":["DensityType","UnitWeight","UnitMass","E1","E2","E3","G12","G13","G23","U12","U13","U23","U14","U24","U34","U15","U25","U35","U45","U16","U26","U36","U46","U56","A1","A2","A3","A12","A13","A23"],"Coldformed Data":["Fy","Fu","SSHysType"],"Concrete Data":["Fc","eFc","LtWtConc","LtWtFact","IsUserFr","UserFr","SSCurveOpt","SSHysType","SFc","SCap","FinalSlope","FAngle","DAngle","TimeType","TimeE","EFact","TimeCreep","CreepFact","TimeShrink","ShrinkFact","CreepType","CreepTerms","CoupModType"],"Damping Parameters":["ModalRatio","VisMass","VisStiff"],"General":["Type","SymType","Grade","Color","GUID","Notes"],"Hysteresis Parameters - BRB Hardening":["IsSymmetric","TensHardFac","TensMaxPDef","TensAccPDef","TensProAcc","CompHardFac","CompMaxPDef","CompAccPDef","CompProAcc"],"Hysteresis Parameters - Concrete":["EnrgyDegFac"],"Hysteresis Parameters - Degrading":["IsSymmetric","Tensf0","Tensf1","Tensf2","Tensx1","Tensx2","TensADWtFac","Compf0","Compf1","Compf2","Compx1","Compx2","CompADWtFac","StiffWtFac","LrgSmlWtFac"],"Hysteresis Parameters - Pivot":["Alpha1","Alpha2","Beta1","Beta2","Eta"],"Masonry Data":["Fm","SSCurveOpt","SSHysType","SFm","SCap","FinalSlope","FAngle","DAngle"],"Other Data":["SSHysType","FAngle","DAngle"],"Rebar Data":["Fy","Fu","Fye","Fue","SSCurveOpt","SSHysType","SHard","SCap","FinalSlope"],"Steel Data":["Fy","Fu","Fye","Fue","SSCurveOpt","SSHysType","SHard","SMax","SRup","FinalSlope","CoupModType"],"Tendon Data":["Fy","Fu","SSCurveOpt","SSHysType","FinalSlope"],"Time Dependence - ACI 209R-92":["RelHumid","ShrinkStart","A","Beta","CuringType","Slump","FineAgg","AirContent","CementCont"],"Time Dependence - AS 3600-2009":["CompFactA","CompFactB","CreepCoeff","Environment","DryShrink"],"Time Dependence - AS 3600-2018":["CompFactA","CompFactB","CreepCoeff","Environment","DryShrink"],"Time Dependence - CEB-FIP 2010":["RelHumid","ShrinkStart","CementType","LtwtGrade","LtwtDensity"],"Time Dependence - CEB-FIP 90":["CementCoeff","RelHumid","BetaSC","ShrinkStart"],"Time Dependence - Eurocode 2-2004":["RelHumid","ShrinkStart","CementType","LtwtGrade","LtwtDensity"],"Time Dependence - GL2000":["RelHumid","ShrinkStart","CementType","StrDevParam","Correction"],"Time Dependence - NZS 3101-2006":["DeltaF","CementType","RelHumid","CreepCoeff","AggTypeFact","DryShrink"],"Time Dependence - User Creep":["A","B","Ho","AgeAtLoad","Days","CreepCoeff"],"Time Dependence - User Shrinkage":["A","B","Ho","Age","ShrinkStrn"],"Time Dependence - User Stiffness":["Age","Multiplier"],"User Stress-Strain Curves":["Point","Strain","Stress","PointID"]},"assign_tables":{"Frame Assignments - Additional Mass":{"kind":"frame","many":false,"fields":[["AddedMass","Added Mass"]]},"Frame Assignments - Advanced Nonprismatic Section Parameters":{"kind":"frame","many":false,"fields":[["ClearLength","Clear Length"],["RelDist","Relative Distance"]]},"Frame Assignments - Column Splice Overwrites":{"kind":"frame","many":false,"fields":[["SpliceOpt","Splice Option"],["SpliceHt","Splice Height"]]},"Frame Assignments - Floor Cracking":{"kind":"frame","many":false,"fields":[["Consider","Consider for Cracking"]]},"Frame Assignments - Frame Auto Mesh Options":{"kind":"frame","many":false,"fields":[["AutoMesh","Auto Mesh"],["AtIntJoints","At Intermediate Joints"],["AtIntersect","At Intersections"],["MinNumber","Min Number?"],["NumSegments","Number Segments"],["MaxLength","Max Length?"],["SegLength","Segment Length"]]},"Frame Assignments - Frame Floor Meshing Option":{"kind":"frame","many":false,"fields":[["MeshOption","Offset Option"]]},"Frame Assignments - Material Overwrites":{"kind":"frame","many":false,"fields":[["Material","Material"]]},"Frame Assignments - Insertion Point":{"kind":"frame","many":false,"fields":[["Mirror2","Mirror2"],["Mirror3","Mirror3"],["OffsetCSys","Offset CSys"],["XI","XI"],["YI","YI"],["ZI","ZI"],["XJ","XJ"],["YJ","YJ"],["ZJ","ZJ"],["NoTransform","No Transform Stiffness"]]},"Frame Assignments - Releases and Partial Fixity":{"kind":"frame","many":false,"fields":[["PISpring","PI Spring"],["PJSpring","PJ Spring"],["V2ISpring","V2I Spring"],["V2JSpring","V2J Spring"],["V3ISpring","V3I Spring"],["V3JSpring","V3J Spring"],["TISpring","TI Spring"],["TJSpring","TJ Spring"],["M2ISpring","M2I Spring"],["M2JSpring","M2J Spring"],["M3ISpring","M3I Spring"],["M3JSpring","M3J Spring"]]},"Frame Assignments - Moment Frame Beam Connection Type":{"kind":"frame","many":false,"fields":[["Type","Type"],["ConnLoc","Connection Location"],["SidePlOpt","Sideplate Option"],["RBSOption","RBS Option"],["x1","x1"],["x2","x2"],["x3","x3"],["a","a"],["b","b"],["c","c"]]},"Frame Assignments - Output Stations":{"kind":"frame","many":false,"fields":[["StationOpt","Station Option"],["MaxSpacing","Max Spacing"],["MinStations","Min Stations"]]},"Frame Assignments - Rebar Ratio For Creep Analysis":{"kind":"frame","many":false,"fields":[["RebarOpt","Rebar Option"],["UserRatio","User Ratio"]]},"Frame Assignments - Hinge - Overwrites":{"kind":"frame","many":false,"fields":[["AutoDivide","Auto Subdivide"],["RelLength","Relative Length"],["UseHngLenOW","Use Hinge Length Overwrite"],["NoDropLoad","Does Not Drop Load"],["StiffRatio","Limiting Neg Stiffness Ratio"]]},"Frame Assignments - Tension and Compression Limits":{"kind":"frame","many":false,"fields":[["IncludeTens","Include Tension Limit"],["TensLimit","Tension Limit"],["IncludeComp","Include Compression Limit"],["CompLimit","Compression Limit"]]},"Area Assignments - Additional Mass":{"kind":"area","many":false,"fields":[["AddedMass","Added Mass"]]},"Area Assignments - Auto Edge Constraints":{"kind":"area","many":false,"fields":[["Constraint","Constraint"]]},"Area Assignments - Edge Releases":{"kind":"area","many":true,"fields":[["EdgeNumber","Edge Number"],["PointLabels","Point Labels"],["RInShear","Release In Plane Shear"],["RDirForce","Release In Plane Direct Force"],["ROutShear","Release Out of Plane Shear"],["RBending","Release Bending"],["RTwisting","Release Twisting"],["SInShear","Spring In Plane Shear"],["SDirForce","Spring In Plane Direct Force"],["SOutShear","Spring Out of plane Shear"],["SBending","Spring Bending"],["STwisting","Spring Twisting"]]},"Area Assignments - Floor Auto Mesh Options":{"kind":"area","many":false,"fields":[["MeshOption","Mesh Option"],["N1","N1"],["N2","N2"],["AtBeams","At Beams"],["AtWalls","At Walls"],["AtGrids","At Grids"],["Submesh","Submesh"],["SubmeshSize","Submesh Size"],["Restraints","Add Restraints"]]},"Area Assignments - Floor Cracking":{"kind":"area","many":false,"fields":[["Consider","Consider for Cracking"]]},"Area Assignments - Insertion Point":{"kind":"area","many":true,"fields":[["CardinalPt","Cardinal Point"],["CoordSys","Coordinate System"],["PointNumber","Point Number"],["PointLabel","Point Label"],["PointName","Point Unique Name"],["Offset1","Offset1"],["Offset2","Offset2"],["Offset3","Offset3"],["Transform","Transform"]]},"Area Assignments - Local Axes":{"kind":"area","many":false,"fields":[["Angle","Angle"]]},"Area Assignments - Material Overwrites":{"kind":"area","many":false,"fields":[["Material","Material"]]},"Area Assignments - Slab Line Releases":{"kind":"frame","many":false,"fields":[["ShearL","Shear Left"],["MomentL","Moment Left"],["ShearR","Shear Right"],["MomentR","Moment Right"]]},"Area Assignments - Slab Rib Locations":{"kind":"area","many":true,"fields":[["X","X"],["Y","Y"]]},"Area Assignments - Thickness Overwrites":{"kind":"area","many":true,"fields":[["PointNumber","Point Number"],["PointLabel","Point Label"],["PointName","Point Unique Name"],["Thickness","Thickness Overwrite"]]},"Area Assignments - Wall Auto Mesh Options":{"kind":"area","many":false,"fields":[["MeshOption","Mesh Option"],["Nv","Nv"],["Nh","Nh"],["Restraints","Add Restraints"]]},"Area Assignments - Wall Rebar Ratio for Creep Analysis":{"kind":"area","many":false,"fields":[["RebarOption","Vertical Rebar Option"],["UserRatio","User Ratio"]]},"Joint Assignments - Additional Mass":{"kind":"joint","many":false,"fields":[["MassXY","Mass X and Y"],["MassZ","MassZ"],["MMIX","MMI X"],["MMIY","MMI Y"],["MMIZ","MMI Z"]]},"Joint Assignments - Floor Meshing Option":{"kind":"joint","many":false,"fields":[["IncludeInMesh","IncludeInMesh"]]},"Joint Assignments - Panel Zone":{"kind":"joint","many":false,"fields":[["PanelZone","Panel Zone Assignment"],["GenPanelZone","Generated PanelZone"]]},"Joint Loads Assignments - Force":{"kind":"joint","many":true,"fields":[["LoadPattern","Load Pattern"],["XDim","X Dimension"],["YDim","Y Dimension"]]},"Frame Loads Assignments - Temperature":{"kind":"frame","many":true,"fields":[["LoadPattern","Load Pattern"],["TempType","Temperature Type"],["Temp","Temperature"],["TempGrad2","Temperature Gradien 2-2"],["TempGrad3","Temperature Gradien 3-3"],["JointTemp","Include Joint Temp"]]},"Frame Loads Assignments - Open Structure Wind Parameters":{"kind":"frame","many":false,"fields":[["IsLoaded","Is Loaded"],["IceThick","Ice Thickness"],["CoeffType","Coefficient Type"],["UserCoeff","User Coefficient"]]},"Area Load Assignments - Temperature":{"kind":"area","many":true,"fields":[["LoadPattern","Load Pattern"],["TempType","Temperature Type"],["TempChange","Temperature Change"],["TempGrad3","Temperature Gradien 3-3"],["IncludeJts","Include Joints"]]},"Area Load Assignments - Uniform Load Sets":{"kind":"area","many":false,"fields":[["LoadSet","Load Set"]]},"Area Load Assignments - Non-uniform":{"kind":"area","many":true,"fields":[["LoadPattern","Load Pattern"],["Dir","Direction"],["A","A"],["B","B"],["C","C"],["D","D"],["Restriction","Restrictions"]]},"Area Load Assignments - Wind Pressure Coefficients":{"kind":"area","many":true,"fields":[["LoadPattern","Load Pattern"],["Dir","Direction"],["Cp","Cp"]]},"Area Assignments - Wall Hinge - Auto Fiber PM3":{"kind":"area","many":true,"fields":[["HingeProp","Hinge Property"],["HingeType","Hinge Type"],["SaveFibResp","Save Fiber Resp?"]]},"Area Assignments - Wall Hinges":{"kind":"area","many":false,"fields":[["AlignedWith","Aligned With"],["VertPM3","Vertical PM3"],["HorizPM3","Horizontal PM3"],["S11PM3","S11 PM3"],["S22PM3","S22 PM3"],["ShearMat","Shear Material"],["RotAngle","Rotation Angle"],["SaveFibResp","Save Fiber Resp?"]]},"Area Assignments - Wall Hinge Reinforcement":{"kind":"area","many":false,"fields":[["ReinfOption","Reinforcement Option"],["VertRebar","Vertical Rebar Ratio"],["VertRebarMat","Vertical Rebar Material"],["HorizRebar","Horizontal Rebar Ratio"],["HorizRebarMat","Horizontal Rebar Material"],["WallDesignType","Wall Design Type"],["RebarMatFlex","Rebar Material Flexure"],["RebarMatShear","Rebar Material Shear"],["ClearCover","Clear Cover"],["StartZoneSize","Start Zone Size"],["EndZoneSize","End Zone Size"],["FlexBarSizeS","Flexural Rebar Size in Start Zone"],["FlexNumBarsS","Number of Flexural Rebars in Start Zone"],["FlexBarSizeC","Flexural Rebar Size in Center Zone"],["FlexBarSpacingC","Flexural Rebar Spacing in Center Zone"],["FlexBarSizeE","Flexural Rebar Size in End Zone"],["FlexNumBarsE","Number of Flexural Rebars in End Zone"],["FlexBarSizeT","Flexural Rebar Size at Top"],["FlexNumBarsT","Number of Flexural Rebars at Top"],["CoverToCenterT","Top Flexure Rebar Cover to Centre"],["FlexBarSizeB","Flexural Rebar Size at Bottom"],["FlexNumBarsB","Number of Flexural Rebars at Bottom"],["CoverToCenterB","Bototm Flexure Rebar Cover to Centre"],["ShearBarSizeS","Shear Rebar Size in Start Zone"],["ShearBarSpacingS","Shear Rebar Spacing in Start Zone"],["ShearRebarConfinedS","Shear Reinf. in Start Zone Confined?"],["ShearBarSizeC","Shear Rebar Size in Center Zone"],["ShearBarSpacingC","Number of Shear Rebars in Center Zone"],["ShearRebarConfinedC","Shear Reinf. in Central Zone Confined?"],["ShearBarSizeE","Shear Rebar Size in End Zone"],["ShearBarSpacingE","Shear Rebar Spacing in End Zone"],["ShearRebarConfinedE","Shear Reinf. in End Zone Confined?"],["ShearBarSizeSpand","Spandrel Shear Rebar Size"],["ShearBarSpacingSpand","Spandrel Shear Rebar Spacing"]]},"Composite Beam Design Overwrites - AISC 360-16":{"kind":"frame","many":false,"fields":[["DesignSect","Design Section"],["ResDepth","Restrict Beam Depth?"],["MaxDepth","Max. Depth"],["MinDepth","Min. Depth"],["ResWidth","Restrict Beam Width?"],["MaxWidth","Max. Width"],["MinWidth","Min. Width"],["Shored","Shored Construction?"],["BeamFy","Beam Fy"],["BeamFu","Beam Fu"],["CoverPlate","Cover Plate Present?"],["BottomTee","Bottom Tee Present?"],["PlWidth","Plate Width"],["PlThick","Plate Thickness"],["BottomTeeSection","Bottom Tee Section"],["PlateFy","Plate Fy"],["LLRFCond","LL Reduction Factor Condition"],["LLRF","LL Reduction Factor"],["phiBC","Cb Factor (C)"],["BracingC","Bracing Condition Lb (C)"],["nPtBracesC","No. Point Braces (C)"],["nUnifBracesC","No. Uniform Braces (C)"],["IsL22CAbs","Absolute Length Lb (C)?"],["ABSL22C","Unbraced Length Lb (C)"],["RELL22C","Unbraced Length Lb Ratio (C)"],["phiB","Cb Factor (S)"],["Bracing","Bracing Condition (S)"],["nPtBraces","No. Point Braces (S)"],["nUnifBraces","No. Uniform Braces (S)"],["IsL22Abs","Absolute Length Lb (S)?"],["ABSL22","Unbraced Length Lb (S)"],["RELL22","Unbraced Length Lb Ratio (S)"],["DeckLeftCond","Deck ID Left Condition"],["DeckLeft","Deck ID Left"],["DeckDirLeftCond","Deck Direction Left Condition"],["DeckDirLeft","Deck Direction Left"],["DeckLeftWidthCond","Left Deck Width Condition"],["DeckWidthLeft","Deck Width Left"],["DeckDirRightCond","Deck Direction Right Condition"],["DeckRightCond","Deck ID Right Condition"],["DeckRight","Deck ID Right"],["DeckDirRight","Deck Direction Right"],["DeckRightWidthCond","Right Deck Width Condition"],["DeckWidthRight","Deck Width Right"],["BeamType","Beam Type"],["MinPCCPercent","Minimum PCC"],["MaxPCCPercent","Maximum PCC"],["UserStudPattern","User Stud Pattern?"],["UnifSpacing","Uniform Spacing"],["NumAddSections","No. Additional Sections"],["SingleSegment","Single Segment?"],["MaxStudsPerRow","Maximum Studs in Row"],["StudCapacity","Stud Capacity, Qn"],["DeflType","Deflection Check Type"],["PCDLLimit","PreComp DL Limit, L/"],["SDLLLimit","Super DL + LL Limit, L/"],["LLLimit","Live Load Limit, L/"],["NetLimit","Net Limit, L/"],["PCDLLimitAbs","PreComp DL Limit, Abs."],["SDLLLimitAbs","Super DL + LL Limit, Abs."],["LLLimitAbs","Live Load Limit, Abs."],["NetLimitAbs","Net Limit, Abs."],["CalculateCamber","Calculate Camber?"],["FixedCamber","Fixed Camber"],["VibCriterion","Vibration Criterion"],["OccCategory","Occupancy Category"],["ActivityType","Activity Type"],["AffectedOccCategory","Affected Occupancy Category"],["EqOrUseCAtegory","Equipment or Use Category"],["VibVelocityLimit","Vibrational Velocity Limit (mips)"],["Damp3","Damping Ratio - Sensitive Equip."],["TypeOfWalking","Walking Speed"],["DampingRatio","Damping Ratio"],["BayFreq","Bay Frequency, cyc/sec"],["DrivingForce","Driving Force"],["BjCond","Beam Effective Panel width Condition"],["Bj","Bj"],["BgCond","Girder Effective Panel width Condition"],["Bg","Bg"],["WalkAccelLimit","Walking Acceleration Limit, a0/g"],["RhythmicAccelLimit","Rhythmic Acceleration Limit, a0/g"],["UStepFreq","Upper Step Frequency, cyc/sec"],["LStepFreq","Lower Step Frequency, cyc/sec"],["NumFreqChecked","Number Frequencies Checked"],["fStep","f Step, cyc/sec"],["f_L","f_L, cyc/sec"],["f_U","f_U, cyc/sec"],["YFactor","Y"],["ModeShapeFactor","Mode Shape Factor"],["AddDLLoad","Additional Dead Load"],["AddLLLoad","Additional Live Load"],["ColateralLoad","Additional Colateral Load"],["FloorLengthCond","Floor Length Condition"],["FloorLength","Floor Length"],["FloorWidthCond","Floor Width Condition"],["FloorWidth","Floor Width"],["CompSteelGirder","Composite Steel Girder?"],["FreeEdgeCond","Free Edge Condition"],["FreeEdge","Free Edge?"]]},"Composite Column Design Overwrites - AISC 360-16":{"kind":"frame","many":false,"fields":[["DesignSect","Design Section"],["AreaRatio","Net Area Ratio"],["LLRF","LLRF"],["LMajor","Unbraced Length Ratio (Major)"],["LMinor","Unbraced Length Ratio (Minor)"],["LTB","Unbraced Length Ratio (LTB)"],["K1Major","Effective Length Factor (K1 Major)"],["K1Minor","Effective Length Factor (K1 Minor)"],["K2Major","Effective Length Factor (K2 Major)"],["K2Minor","Effective Length Factor (K2 Minor)"],["KLTB","Effective Length Factor (KLTB)"],["CmMajor","Moment Coefficient (Cm Major)"],["CmMinor","Moment Coefficient (Cm Minor)"],["Cb","Bending Coefficient (Cb)"],["B1Major","Nonsway Moment Factor (B1 Major)"],["B1Minor","Nonsway Moment Factor (B1 Minor)"],["B2Major","Sway Moment Factor (B2 Major)"],["B2Minor","Sway Moment Factor (B2 Minor)"],["RHSSThk","Reduce HSS Thickness?"],["HSSWeld","HSS Welding Type"],["Fy","Yield stress, Fy"],["Pnc","Compressive Capacity, Pnc"],["Pnt","Tensile Capacity, Pnt"],["Mn3","Major Bending Capacity, Mn3"],["Mn2","Minor Bending Capacity, Mn2"],["Vn2","Major Shear Capacity, Vn2"],["Vn3","Minor Shear Capacity, Vn3"]]},"Concrete Beam Overwrites - ACI 318-19":{"kind":"frame","many":false,"fields":[["Type","Design Type"],["DesignSect","Design Section"],["FrameType","Frame Type"],["LLRF","LLR...
```

### ok: tool assign_frame_data, added mass and output stations by the program's assignment tables

```json
{"assigned":1}
```

### ok: tool assign_frame_data says no to a field the table does not have

```json
refused as it should: 'Frame Assignments - Additional Mass' has no field 'Mass'. Its fields: AddedMass.
```

### ok: tool assign_shell_data, cracked slab modifiers

```json
{"assigned":1}
```

### ok: tool assign_shell_data, added mass by the program's assignment table

```json
{"assigned":1}
```

### ok: tool assign_shell_data, a shell edge release and an auto edge constraint

```json
{"assigned":1}
```

### ok: tool assign_joint_data, a spring under a support

```json
{"assigned":1}
```

### ok: tool assign_joint_data, added mass by the program's assignment table

```json
{"assigned":1}
```

### ok: tool assign_joint_data, a joint panel zone

```json
{"assigned":1}
```

### ok: tool define_link, a rubber isolator

```json
{"link":"CPM-LINK","directions":3}
```

### ok: tool define_link says no to a type the programs do not have

```json
refused as it should: The link type is one of LINEAR, DAMPER, GAP, HOOK, PLASTIC (WEN), RUBBER ISOLATOR, FRICTION ISOLATOR, MULTILINEAR ELASTIC, MULTILINEAR PLASTIC.
```

### ok: tool property_definitions

```json
{"program":"etabs","material_types":["Concrete","Steel","Rebar","Tendon","Aluminum","ColdFormed","Masonry","Other"],"material_values":[{"key":"WEIGHTPERVOLUME","label":"Weight per unit volume"},{"key":"E","label":"Modulus of elasticity"},{"key":"U","label":"Poisson's ratio"},{"key":"A","label":"Coefficient of thermal expansion"},{"key":"FC","label":"Specified concrete compressive strength f'c"},{"key":"FY","label":"Minimum yield stress Fy"},{"key":"FU","label":"Minimum tensile stress Fu"},{"key":"FYE","label":"Expected yield stress Fye"},{"key":"FUE","label":"Expected tensile stress Fue"}],"material_texts":{"HYSTYPE":["Elastic","Kinematic","Takeda","Pivot","Concrete","BRB Hardening","Degrading","Isotropic"],"SSTYPE":["Simple","Mander","Park","User","250ksi","270ksi"],"TIMEDEPCONCCODE":[]},"material_nonlinear":{"Concrete":{"keys":["HYSTYPE","ENERGYDEGFACT","SSTYPE","STRAINATFC","STRAINATULTIMATE","FINALSLOPE","IOTENSION","LSTENSION","CPTENSION","IOCOMPRESSION","LSCOMPRESSION","CPCOMPRESSION"],"defaults":{"HYSTYPE":"Concrete","ENERGYDEGFACT":"0","SSTYPE":"Mander","STRAINATFC":"0.002","STRAINATULTIMATE":"0.005","FINALSLOPE":"-0.1","IOTENSION":"0.01","LSTENSION":"0.02","CPTENSION":"0.05","IOCOMPRESSION":"0.003","LSCOMPRESSION":"0.006","CPCOMPRESSION":"0.015"}},"Steel":{"keys":["HYSTYPE","SSTYPE","STRAINATHARDENING","STRAINATMAXSTRESS","STRAINATRUPTURE","FINALSLOPE","IOTENSION","LSTENSION","CPTENSION","IOCOMPRESSION","LSCOMPRESSION","CPCOMPRESSION"],"defaults":{"HYSTYPE":"Kinematic","SSTYPE":"Simple","STRAINATHARDENING":"0.015","STRAINATMAXSTRESS":"0.11","STRAINATRUPTURE":"0.17","STRAINATULTIMATE":"0.09","FINALSLOPE":"-0.1","IOTENSION":"0.01","LSTENSION":"0.02","CPTENSION":"0.05","IOCOMPRESSION":"0.005","LSCOMPRESSION":"0.01","CPCOMPRESSION":"0.02"}},"Rebar":{"keys":["HYSTYPE","SSTYPE","STRAINATHARDENING","STRAINATULTIMATE","FINALSLOPE","IOTENSION","LSTENSION","CPTENSION","IOCOMPRESSION","LSCOMPRESSION","CPCOMPRESSION"],"defaults":{"HYSTYPE":"Kinematic","SSTYPE":"Simple","STRAINATHARDENING":"0.01","STRAINATMAXSTRESS":"0.11","STRAINATRUPTURE":"0.17","STRAINATULTIMATE":"0.09","FINALSLOPE":"-0.1","IOTENSION":"0.01","LSTENSION":"0.02","CPTENSION":"0.05","IOCOMPRESSION":"0.005","LSCOMPRESSION":"0.01","CPCOMPRESSION":"0.02"}},"Tendon":{"keys":["HYSTYPE","SSTYPE","FINALSLOPE","IOTENSION","LSTENSION","CPTENSION","IOCOMPRESSION","LSCOMPRESSION","CPCOMPRESSION"],"defaults":{"HYSTYPE":"Kinematic","SSTYPE":"270ksi","FINALSLOPE":"-0.1","IOTENSION":"0.015","LSTENSION":"0.023","CPTENSION":"0.03","IOCOMPRESSION":"0.015","LSCOMPRESSION":"0.023","CPCOMPRESSION":"0.03"}},"Aluminum":{"keys":[],"defaults":{}},"ColdFormed":{"keys":[],"defaults":{}},"Masonry":{"keys":[],"defaults":{}},"Other":{"keys":[],"defaults":{}}},"material_tables":{"Acceptance Criteria":["IOTens","LSTens","CPTens","IOComp","LSComp","CPComp","IgnoreTens"],"Aluminum Data":["AlumType","Alloy","Fcy","Fty","Ftu","Fsu","SSHysType"],"Basic Mechanical Properties":["DensityType","UnitWeight","UnitMass","E1","E2","E3","G12","G13","G23","U12","U13","U23","U14","U24","U34","U15","U25","U35","U45","U16","U26","U36","U46","U56","A1","A2","A3","A12","A13","A23"],"Coldformed Data":["Fy","Fu","SSHysType"],"Concrete Data":["Fc","eFc","LtWtConc","LtWtFact","IsUserFr","UserFr","SSCurveOpt","SSHysType","SFc","SCap","FinalSlope","FAngle","DAngle","TimeType","TimeE","EFact","TimeCreep","CreepFact","TimeShrink","ShrinkFact","CreepType","CreepTerms","CoupModType"],"Damping Parameters":["ModalRatio","VisMass","VisStiff"],"General":["Type","SymType","Grade","Color","GUID","Notes"],"Hysteresis Parameters - BRB Hardening":["IsSymmetric","TensHardFac","TensMaxPDef","TensAccPDef","TensProAcc","CompHardFac","CompMaxPDef","CompAccPDef","CompProAcc"],"Hysteresis Parameters - Concrete":["EnrgyDegFac"],"Hysteresis Parameters - Degrading":["IsSymmetric","Tensf0","Tensf1","Tensf2","Tensx1","Tensx2","TensADWtFac","Compf0","Compf1","Compf2","Compx1","Compx2","CompADWtFac","StiffWtFac","LrgSmlWtFac"],"Hysteresis Parameters - Pivot":["Alpha1","Alpha2","Beta1","Beta2","Eta"],"Masonry Data":["Fm","SSCurveOpt","SSHysType","SFm","SCap","FinalSlope","FAngle","DAngle"],"Other Data":["SSHysType","FAngle","DAngle"],"Rebar Data":["Fy","Fu","Fye","Fue","SSCurveOpt","SSHysType","SHard","SCap","FinalSlope"],"Steel Data":["Fy","Fu","Fye","Fue","SSCurveOpt","SSHysType","SHard","SMax","SRup","FinalSlope","CoupModType"],"Tendon Data":["Fy","Fu","SSCurveOpt","SSHysType","FinalSlope"],"Time Dependence - ACI 209R-92":["RelHumid","ShrinkStart","A","Beta","CuringType","Slump","FineAgg","AirContent","CementCont"],"Time Dependence - AS 3600-2009":["CompFactA","CompFactB","CreepCoeff","Environment","DryShrink"],"Time Dependence - AS 3600-2018":["CompFactA","CompFactB","CreepCoeff","Environment","DryShrink"],"Time Dependence - CEB-FIP 2010":["RelHumid","ShrinkStart","CementType","LtwtGrade","LtwtDensity"],"Time Dependence - CEB-FIP 90":["CementCoeff","RelHumid","BetaSC","ShrinkStart"],"Time Dependence - Eurocode 2-2004":["RelHumid","ShrinkStart","CementType","LtwtGrade","LtwtDensity"],"Time Dependence - GL2000":["RelHumid","ShrinkStart","CementType","StrDevParam","Correction"],"Time Dependence - NZS 3101-2006":["DeltaF","CementType","RelHumid","CreepCoeff","AggTypeFact","DryShrink"],"Time Dependence - User Creep":["A","B","Ho","AgeAtLoad","Days","CreepCoeff"],"Time Dependence - User Shrinkage":["A","B","Ho","Age","ShrinkStrn"],"Time Dependence - User Stiffness":["Age","Multiplier"],"User Stress-Strain Curves":["Point","Strain","Stress","PointID"]},"assign_tables":{"Frame Assignments - Additional Mass":{"kind":"frame","many":false,"fields":[["AddedMass","Added Mass"]]},"Frame Assignments - Advanced Nonprismatic Section Parameters":{"kind":"frame","many":false,"fields":[["ClearLength","Clear Length"],["RelDist","Relative Distance"]]},"Frame Assignments - Column Splice Overwrites":{"kind":"frame","many":false,"fields":[["SpliceOpt","Splice Option"],["SpliceHt","Splice Height"]]},"Frame Assignments - Floor Cracking":{"kind":"frame","many":false,"fields":[["Consider","Consider for Cracking"]]},"Frame Assignments - Frame Auto Mesh Options":{"kind":"frame","many":false,"fields":[["AutoMesh","Auto Mesh"],["AtIntJoints","At Intermediate Joints"],["AtIntersect","At Intersections"],["MinNumber","Min Number?"],["NumSegments","Number Segments"],["MaxLength","Max Length?"],["SegLength","Segment Length"]]},"Frame Assignments - Frame Floor Meshing Option":{"kind":"frame","many":false,"fields":[["MeshOption","Offset Option"]]},"Frame Assignments - Material Overwrites":{"kind":"frame","many":false,"fields":[["Material","Material"]]},"Frame Assignments - Insertion Point":{"kind":"frame","many":false,"fields":[["Mirror2","Mirror2"],["Mirror3","Mirror3"],["OffsetCSys","Offset CSys"],["XI","XI"],["YI","YI"],["ZI","ZI"],["XJ","XJ"],["YJ","YJ"],["ZJ","ZJ"],["NoTransform","No Transform Stiffness"]]},"Frame Assignments - Releases and Partial Fixity":{"kind":"frame","many":false,"fields":[["PISpring","PI Spring"],["PJSpring","PJ Spring"],["V2ISpring","V2I Spring"],["V2JSpring","V2J Spring"],["V3ISpring","V3I Spring"],["V3JSpring","V3J Spring"],["TISpring","TI Spring"],["TJSpring","TJ Spring"],["M2ISpring","M2I Spring"],["M2JSpring","M2J Spring"],["M3ISpring","M3I Spring"],["M3JSpring","M3J Spring"]]},"Frame Assignments - Moment Frame Beam Connection Type":{"kind":"frame","many":false,"fields":[["Type","Type"],["ConnLoc","Connection Location"],["SidePlOpt","Sideplate Option"],["RBSOption","RBS Option"],["x1","x1"],["x2","x2"],["x3","x3"],["a","a"],["b","b"],["c","c"]]},"Frame Assignments - Output Stations":{"kind":"frame","many":false,"fields":[["StationOpt","Station Option"],["MaxSpacing","Max Spacing"],["MinStations","Min Stations"]]},"Frame Assignments - Rebar Ratio For Creep Analysis":{"kind":"frame","many":false,"fields":[["RebarOpt","Rebar Option"],["UserRatio","User Ratio"]]},"Frame Assignments - Hinge - Overwrites":{"kind":"frame","many":false,"fields":[["AutoDivide","Auto Subdivide"],["RelLength","Relative Length"],["UseHngLenOW","Use Hinge Length Overwrite"],["NoDropLoad","Does Not Drop Load"],["StiffRatio","Limiting Neg Stiffness Ratio"]]},"Frame Assignments - Tension and Compression Limits":{"kind":"frame","many":false,"fields":[["IncludeTens","Include Tension Limit"],["TensLimit","Tension Limit"],["IncludeComp","Include Compression Limit"],["CompLimit","Compression Limit"]]},"Area Assignments - Additional Mass":{"kind":"area","many":false,"fields":[["AddedMass","Added Mass"]]},"Area Assignments - Auto Edge Constraints":{"kind":"area","many":false,"fields":[["Constraint","Constraint"]]},"Area Assignments - Edge Releases":{"kind":"area","many":true,"fields":[["EdgeNumber","Edge Number"],["PointLabels","Point Labels"],["RInShear","Release In Plane Shear"],["RDirForce","Release In Plane Direct Force"],["ROutShear","Release Out of Plane Shear"],["RBending","Release Bending"],["RTwisting","Release Twisting"],["SInShear","Spring In Plane Shear"],["SDirForce","Spring In Plane Direct Force"],["SOutShear","Spring Out of plane Shear"],["SBending","Spring Bending"],["STwisting","Spring Twisting"]]},"Area Assignments - Floor Auto Mesh Options":{"kind":"area","many":false,"fields":[["MeshOption","Mesh Option"],["N1","N1"],["N2","N2"],["AtBeams","At Beams"],["AtWalls","At Walls"],["AtGrids","At Grids"],["Submesh","Submesh"],["SubmeshSize","Submesh Size"],["Restraints","Add Restraints"]]},"Area Assignments - Floor Cracking":{"kind":"area","many":false,"fields":[["Consider","Consider for Cracking"]]},"Area Assignments - Insertion Point":{"kind":"area","many":true,"fields":[["CardinalPt","Cardinal Point"],["CoordSys","Coordinate System"],["PointNumber","Point Number"],["PointLabel","Point Label"],["PointName","Point Unique Name"],["Offset1","Offset1"],["Offset2","Offset2"],["Offset3","Offset3"],["Transform","Transform"]]},"Area Assignments - Local Axes":{"kind":"area","many":false,"fields":[["Angle","Angle"]]},"Area Assignments - Material Overwrites":{"kind":"area","many":false,"fields":[["Material","Material"]]},"Area Assignments - Slab Line Releases":{"kind":"frame","many":false,"fields":[["ShearL","Shear Left"],["MomentL","Moment Left"],["ShearR","Shear Right"],["MomentR","Moment Right"]]},"Area Assignments - Slab Rib Locations":{"kind":"area","many":true,"fields":[["X","X"],["Y","Y"]]},"Area Assignments - Thickness Overwrites":{"kind":"area","many":true,"fields":[["PointNumber","Point Number"],["PointLabel","Point Label"],["PointName","Point Unique Name"],["Thickness","Thickness Overwrite"]]},"Area Assignments - Wall Auto Mesh Options":{"kind":"area","many":false,"fields":[["MeshOption","Mesh Option"],["Nv","Nv"],["Nh","Nh"],["Restraints","Add Restraints"]]},"Area Assignments - Wall Rebar Ratio for Creep Analysis":{"kind":"area","many":false,"fields":[["RebarOption","Vertical Rebar Option"],["UserRatio","User Ratio"]]},"Joint Assignments - Additional Mass":{"kind":"joint","many":false,"fields":[["MassXY","Mass X and Y"],["MassZ","MassZ"],["MMIX","MMI X"],["MMIY","MMI Y"],["MMIZ","MMI Z"]]},"Joint Assignments - Floor Meshing Option":{"kind":"joint","many":false,"fields":[["IncludeInMesh","IncludeInMesh"]]},"Joint Assignments - Panel Zone":{"kind":"joint","many":false,"fields":[["PanelZone","Panel Zone Assignment"],["GenPanelZone","Generated PanelZone"]]},"Joint Loads Assignments - Force":{"kind":"joint","many":true,"fields":[["LoadPattern","Load Pattern"],["XDim","X Dimension"],["YDim","Y Dimension"]]},"Frame Loads Assignments - Temperature":{"kind":"frame","many":true,"fields":[["LoadPattern","Load Pattern"],["TempType","Temperature Type"],["Temp","Temperature"],["TempGrad2","Temperature Gradien 2-2"],["TempGrad3","Temperature Gradien 3-3"],["JointTemp","Include Joint Temp"]]},"Frame Loads Assignments - Open Structure Wind Parameters":{"kind":"frame","many":false,"fields":[["IsLoaded","Is Loaded"],["IceThick","Ice Thickness"],["CoeffType","Coefficient Type"],["UserCoeff","User Coefficient"]]},"Area Load Assignments - Temperature":{"kind":"area","many":true,"fields":[["LoadPattern","Load Pattern"],["TempType","Temperature Type"],["TempChange","Temperature Change"],["TempGrad3","Temperature Gradien 3-3"],["IncludeJts","Include Joints"]]},"Area Load Assignments - Uniform Load Sets":{"kind":"area","many":false,"fields":[["LoadSet","Load Set"]]},"Area Load Assignments - Non-uniform":{"kind":"area","many":true,"fields":[["LoadPattern","Load Pattern"],["Dir","Direction"],["A","A"],["B","B"],["C","C"],["D","D"],["Restriction","Restrictions"]]},"Area Load Assignments - Wind Pressure Coefficients":{"kind":"area","many":true,"fields":[["LoadPattern","Load Pattern"],["Dir","Direction"],["Cp","Cp"]]},"Area Assignments - Wall Hinge - Auto Fiber PM3":{"kind":"area","many":true,"fields":[["HingeProp","Hinge Property"],["HingeType","Hinge Type"],["SaveFibResp","Save Fiber Resp?"]]},"Area Assignments - Wall Hinges":{"kind":"area","many":false,"fields":[["AlignedWith","Aligned With"],["VertPM3","Vertical PM3"],["HorizPM3","Horizontal PM3"],["S11PM3","S11 PM3"],["S22PM3","S22 PM3"],["ShearMat","Shear Material"],["RotAngle","Rotation Angle"],["SaveFibResp","Save Fiber Resp?"]]},"Area Assignments - Wall Hinge Reinforcement":{"kind":"area","many":false,"fields":[["ReinfOption","Reinforcement Option"],["VertRebar","Vertical Rebar Ratio"],["VertRebarMat","Vertical Rebar Material"],["HorizRebar","Horizontal Rebar Ratio"],["HorizRebarMat","Horizontal Rebar Material"],["WallDesignType","Wall Design Type"],["RebarMatFlex","Rebar Material Flexure"],["RebarMatShear","Rebar Material Shear"],["ClearCover","Clear Cover"],["StartZoneSize","Start Zone Size"],["EndZoneSize","End Zone Size"],["FlexBarSizeS","Flexural Rebar Size in Start Zone"],["FlexNumBarsS","Number of Flexural Rebars in Start Zone"],["FlexBarSizeC","Flexural Rebar Size in Center Zone"],["FlexBarSpacingC","Flexural Rebar Spacing in Center Zone"],["FlexBarSizeE","Flexural Rebar Size in End Zone"],["FlexNumBarsE","Number of Flexural Rebars in End Zone"],["FlexBarSizeT","Flexural Rebar Size at Top"],["FlexNumBarsT","Number of Flexural Rebars at Top"],["CoverToCenterT","Top Flexure Rebar Cover to Centre"],["FlexBarSizeB","Flexural Rebar Size at Bottom"],["FlexNumBarsB","Number of Flexural Rebars at Bottom"],["CoverToCenterB","Bototm Flexure Rebar Cover to Centre"],["ShearBarSizeS","Shear Rebar Size in Start Zone"],["ShearBarSpacingS","Shear Rebar Spacing in Start Zone"],["ShearRebarConfinedS","Shear Reinf. in Start Zone Confined?"],["ShearBarSizeC","Shear Rebar Size in Center Zone"],["ShearBarSpacingC","Number of Shear Rebars in Center Zone"],["ShearRebarConfinedC","Shear Reinf. in Central Zone Confined?"],["ShearBarSizeE","Shear Rebar Size in End Zone"],["ShearBarSpacingE","Shear Rebar Spacing in End Zone"],["ShearRebarConfinedE","Shear Reinf. in End Zone Confined?"],["ShearBarSizeSpand","Spandrel Shear Rebar Size"],["ShearBarSpacingSpand","Spandrel Shear Rebar Spacing"]]},"Composite Beam Design Overwrites - AISC 360-16":{"kind":"frame","many":false,"fields":[["DesignSect","Design Section"],["ResDepth","Restrict Beam Depth?"],["MaxDepth","Max. Depth"],["MinDepth","Min. Depth"],["ResWidth","Restrict Beam Width?"],["MaxWidth","Max. Width"],["MinWidth","Min. Width"],["Shored","Shored Construction?"],["BeamFy","Beam Fy"],["BeamFu","Beam Fu"],["CoverPlate","Cover Plate Present?"],["BottomTee","Bottom Tee Present?"],["PlWidth","Plate Width"],["PlThick","Plate Thickness"],["BottomTeeSection","Bottom Tee Section"],["PlateFy","Plate Fy"],["LLRFCond","LL Reduction Factor Condition"],["LLRF","LL Reduction Factor"],["phiBC","Cb Factor (C)"],["BracingC","Bracing Condition Lb (C)"],["nPtBracesC","No. Point Braces (C)"],["nUnifBracesC","No. Uniform Braces (C)"],["IsL22CAbs","Absolute Length Lb (C)?"],["ABSL22C","Unbraced Length Lb (C)"],["RELL22C","Unbraced Length Lb Ratio (C)"],["phiB","Cb Factor (S)"],["Bracing","Bracing Condition (S)"],["nPtBraces","No. Point Braces (S)"],["nUnifBraces","No. Uniform Braces (S)"],["IsL22Abs","Absolute Length Lb (S)?"],["ABSL22","Unbraced Length Lb (S)"],["RELL22","Unbraced Length Lb Ratio (S)"],["DeckLeftCond","Deck ID Left Condition"],["DeckLeft","Deck ID Left"],["DeckDirLeftCond","Deck Direction Left Condition"],["DeckDirLeft","Deck Direction Left"],["DeckLeftWidthCond","Left Deck Width Condition"],["DeckWidthLeft","Deck Width Left"],["DeckDirRightCond","Deck Direction Right Condition"],["DeckRightCond","Deck ID Right Condition"],["DeckRight","Deck ID Right"],["DeckDirRight","Deck Direction Right"],["DeckRightWidthCond","Right Deck Width Condition"],["DeckWidthRight","Deck Width Right"],["BeamType","Beam Type"],["MinPCCPercent","Minimum PCC"],["MaxPCCPercent","Maximum PCC"],["UserStudPattern","User Stud Pattern?"],["UnifSpacing","Uniform Spacing"],["NumAddSections","No. Additional Sections"],["SingleSegment","Single Segment?"],["MaxStudsPerRow","Maximum Studs in Row"],["StudCapacity","Stud Capacity, Qn"],["DeflType","Deflection Check Type"],["PCDLLimit","PreComp DL Limit, L/"],["SDLLLimit","Super DL + LL Limit, L/"],["LLLimit","Live Load Limit, L/"],["NetLimit","Net Limit, L/"],["PCDLLimitAbs","PreComp DL Limit, Abs."],["SDLLLimitAbs","Super DL + LL Limit, Abs."],["LLLimitAbs","Live Load Limit, Abs."],["NetLimitAbs","Net Limit, Abs."],["CalculateCamber","Calculate Camber?"],["FixedCamber","Fixed Camber"],["VibCriterion","Vibration Criterion"],["OccCategory","Occupancy Category"],["ActivityType","Activity Type"],["AffectedOccCategory","Affected Occupancy Category"],["EqOrUseCAtegory","Equipment or Use Category"],["VibVelocityLimit","Vibrational Velocity Limit (mips)"],["Damp3","Damping Ratio - Sensitive Equip."],["TypeOfWalking","Walking Speed"],["DampingRatio","Damping Ratio"],["BayFreq","Bay Frequency, cyc/sec"],["DrivingForce","Driving Force"],["BjCond","Beam Effective Panel width Condition"],["Bj","Bj"],["BgCond","Girder Effective Panel width Condition"],["Bg","Bg"],["WalkAccelLimit","Walking Acceleration Limit, a0/g"],["RhythmicAccelLimit","Rhythmic Acceleration Limit, a0/g"],["UStepFreq","Upper Step Frequency, cyc/sec"],["LStepFreq","Lower Step Frequency, cyc/sec"],["NumFreqChecked","Number Frequencies Checked"],["fStep","f Step, cyc/sec"],["f_L","f_L, cyc/sec"],["f_U","f_U, cyc/sec"],["YFactor","Y"],["ModeShapeFactor","Mode Shape Factor"],["AddDLLoad","Additional Dead Load"],["AddLLLoad","Additional Live Load"],["ColateralLoad","Additional Colateral Load"],["FloorLengthCond","Floor Length Condition"],["FloorLength","Floor Length"],["FloorWidthCond","Floor Width Condition"],["FloorWidth","Floor Width"],["CompSteelGirder","Composite Steel Girder?"],["FreeEdgeCond","Free Edge Condition"],["FreeEdge","Free Edge?"]]},"Composite Column Design Overwrites - AISC 360-16":{"kind":"frame","many":false,"fields":[["DesignSect","Design Section"],["AreaRatio","Net Area Ratio"],["LLRF","LLRF"],["LMajor","Unbraced Length Ratio (Major)"],["LMinor","Unbraced Length Ratio (Minor)"],["LTB","Unbraced Length Ratio (LTB)"],["K1Major","Effective Length Factor (K1 Major)"],["K1Minor","Effective Length Factor (K1 Minor)"],["K2Major","Effective Length Factor (K2 Major)"],["K2Minor","Effective Length Factor (K2 Minor)"],["KLTB","Effective Length Factor (KLTB)"],["CmMajor","Moment Coefficient (Cm Major)"],["CmMinor","Moment Coefficient (Cm Minor)"],["Cb","Bending Coefficient (Cb)"],["B1Major","Nonsway Moment Factor (B1 Major)"],["B1Minor","Nonsway Moment Factor (B1 Minor)"],["B2Major","Sway Moment Factor (B2 Major)"],["B2Minor","Sway Moment Factor (B2 Minor)"],["RHSSThk","Reduce HSS Thickness?"],["HSSWeld","HSS Welding Type"],["Fy","Yield stress, Fy"],["Pnc","Compressive Capacity, Pnc"],["Pnt","Tensile Capacity, Pnt"],["Mn3","Major Bending Capacity, Mn3"],["Mn2","Minor Bending Capacity, Mn2"],["Vn2","Major Shear Capacity, Vn2"],["Vn3","Minor Shear Capacity, Vn3"]]},"Concrete Beam Overwrites - ACI 318-19":{"kind":"frame","many":false,"fields":[["Type","Design Type"],["DesignSect","Design Section"],["FrameType","Frame Type"],["LLRF","LLR...
```

### ok: tool define_diaphragm, a semi-rigid diaphragm

```json
{"diaphragm":"CPM-D2","type":"SEMIRIGID"}
```

### ok: tool assign_diaphragm_data, on a floor

```json
{"assigned":1}
```

### ok: tool define_diaphragm says no to deleting one in use

```json
refused as it should: CPM-D2 is on F1@Story1: take it off those first.
```

### ok: tool define_pier_spandrel, a pier label

```json
{"pier":"CPM-P1"}
```

### ok: tool assign_pier_spandrel_data, a pier on a wall

```json
{"assigned":1}
```

### ok: tool assign_pier_spandrel_data, a spandrel on a beam

```json
{"assigned":1}
```

### ok: tool define_group

```json
{"group":"CPM-G","color":"Blue"}
```

### ok: tool assign_group_data, three beams

```json
{"group":"CPM-G","added":3,"members":3}
```

### ok: tool define_section_cut, from the group

```json
{"section_cut":"CPM-SC","group":"CPM-G"}
```

### ok: tool define_group says no to deleting a group a section cut uses

```json
refused as it should: The section cut CPM-SC uses CPM-G: delete it first.
```

### ok: tool structure_definitions

```json
{"diaphragms":[{"name":"D1","semi_rigid":false,"floors":12,"joints":0},{"name":"CPM-D2","semi_rigid":true,"floors":1,"joints":0}],"piers":[{"name":"P1","used_by":0},{"name":"CPM-P1","used_by":1}],"spandrels":[{"name":"S1","used_by":0,"multistory":false},{"name":"CPM-S1","used_by":1,"multistory":false}],"groups":[{"name":"CPM-G","color":"Blue","members":3,"uses":{}}],"section_cuts":[{"name":"CPM-SC","group":"CPM-G","options":{"ResultType":"Analysis","ResultLoc":"Default","LocX":"0","LocY":"0","LocZ":"0","RotAboutZ":"0","RotAboutY":"0","RotAboutX":"0"}}],"colors":["Red","Green","Blue","Yellow","Cyan","Magenta","Orange","Gray"]}
```

### ok: tool set_model_program, the model made for SAP2000 for its own forms

```json
{"program":"SAP2000","was":"ETABS","kept_but_not_used":[],"saves":".cpms, .e2k and .s2k"}
```

### ok: tool define_constraint, a body constraint

```json
{"constraint":"CPM-BODY","type":"Body","joints":0}
```

### ok: tool define_constraint, a weld

```json
{"constraint":"CPM-WELD","type":"Weld","joints":0}
```

### ok: tool define_constraint says no to a weld with no tolerance

```json
refused as it should: The weld tolerance is more than 0.
```

### ok: tool define_constraint says no to a type SAP2000 does not have

```json
refused as it should: The constraint type is one of Body, Diaphragm, Plate, Rod, Beam, Equal, Local, Weld, Line, not 'Glue'.
```

### ok: tool assign_joint_constraint, a beam's two ends

```json
{"assigned":2}
```

### ok: tool assign_joint_constraint says no to a joint that is not there

```json
refused as it should: There is no point 'NOPE'.
```

### ok: tool define_lane, along beams

```json
{"lane":"CPM-LANE","frames":2}
```

### ok: tool define_vehicle, a standard truck

```json
{"vehicle":"CPM-HL93","standard":"HL-93K","axles":0}
```

### ok: tool define_vehicle, a general truck by its axles

```json
{"vehicle":"CPM-TRUCK","standard":"","axles":3}
```

### ok: tool define_vehicle says no to a general vehicle with no load

```json
refused as it should: A general vehicle needs axles (each a load and its distance from the axle before it); a uniform load goes between them.
```

### ok: tool define_vehicle_class

```json
{"vehicle_class":"CPM-CLASS","vehicles":2}
```

### ok: tool define_moving_case

```json
{"moving_case":"CPM-MOVE","assignments":1}
```

### ok: tool define_vehicle_class says no to deleting a class a case uses

```json
refused as it should: The vehicle class 'CPM-CLASS' is used by CPM-MOVE; change that first.
```

### ok: tool set_model_program, the model's own program back

```json
{"program":"ETABS","was":"SAP2000","kept_but_not_used":["joint constraints and moving loads (SAP2000 only)"],"saves":".cpme and .e2k"}
```

### ok: tool define_strip, a hand-drawn strip for SAFE

```json
{"strip":"CPM-STRIP","story":"Story1","layer":"A","points":2,"design_type":"Column"}
```

### ok: tool define_strip says no to a strip of one point

```json
refused as it should: A strip runs through at least two points (x, y).
```

### ok: tool define_material_data, a tendon material

```json
{"material":"CPM-A416","type":"Tendon"}
```

### ok: tool define_tendon_section

```json
{"tendon_section":"CPM-T15","material":"CPM-A416","strand_area":0.00014}
```

### ok: tool define_tendon_section says no to a steel material

```json
refused as it should: 'CPM-S355' is a Steel material; a tendon section takes a Tendon material.
```

### ok: tool add_load_pattern, the transfer prestress pattern

```json
{"added":"CPM-PTT"}
```

### ok: tool add_load_pattern, the final prestress pattern

```json
{"added":"CPM-PTF"}
```

### ok: tool draw_tendon, a draped tendon jacked from both ends

```json
{"tendon":"CPM-TEN","story":"CPM-Roof","length":6,"spans":1,"strands":4,"jacking":"1400000 from Both","losses":"Fixed: 100000 at stressing, 150000 long term"}
```

### ok: tool draw_tendon says no to a tendon below the slab

```json
refused as it should: Span 1: the depth at the low point (5) is below the slab, which is 0.2 thick.
```

### ok: tool define_hyperstatic_case, of the final prestress case

```json
{"load_case":"CPM-PTF-HP","type":"Hyperstatic","base_case":"CPM-PTF"}
```

### ok: tool draw_tendon, a parabola with detailed losses

```json
{"tendon":"CPM-TEN2","story":"CPM-Roof","length":6,"spans":1,"strands":2,"jacking":"1400000 from I","losses":"Detailed: friction 0.07/0.0003, anchor set 0.006; long term: shortening 7000, creep 48000, shrinkage 41000, relaxation 21000"}
```

### ok: tool set_punching_overwrite, a user perimeter with stud rails

```json
{"punching_overwrite":"10@CPM-Roof","check":"Program Determined","location":"Edge","perimeter":"4 corners","reinforcement":"Stud Rails, Radial, fy 420000, diameter 0.01 at 0.08"}
```

### ok: tool set_punching_overwrite says no to studs with no size

```json
refused as it should: Shear reinforcement needs its yield stress (fy), bar diameter and spacing, each more than 0.
```

### ok: tool draw_opening

```json
{"opening":"CPM-OPEN","story":"CPM-Roof","corners":4}
```

### ok: tool draw_opening says no to two corners

```json
refused as it should: An opening has 3 corners or more in plan: [[x, y], ...].
```

### ok: tool set_slab_line_release, on a null line it draws

```json
{"slab_line_release":"CPM-LR","story":"CPM-Roof","released":"shear left, moment left","note":"Kept in the Modeler's file and the .f2k; ETABS's .e2k has no line release, so it goes into ETABS or SAFE through their table when the Modeler runs the model."}
```

### ok: tool set_slab_line_release says no to a release of nothing

```json
refused as it should: Release at least one of shear or moment, on the left or the right.
```

### ok: tool set_slab_line_release says no to a null line on top of a beam

```json
refused as it should: There is already the line 'B1' from [0, 0] to [6, 0] on CPM-Roof; ETABS deletes a line drawn on top of another. Draw the null line where no beam or line is.
```

### ok: tool define_material_data, a rebar material

```json
{"material":"CPM-REBAR","type":"Rebar"}
```

### ok: tool draw_slab_rebar, six bars in a band

```json
{"slab_rebar":"CPM-SR","story":"CPM-Roof","bars":"6 x 6","note":"ETABS took no slab rebar object through its tables: ETABS Plus 23.2 (Ahmed's PC, 2026-11-26) and ETABS Ultimate C 20.0.0 (Ehab's PC, 2026-12-14) both answered 1 with an empty log and no licence message; SAFE takes them."}
```

### ok: tool draw_slab_rebar says no to both a number of bars and a spacing

```json
refused as it should: Give either the number of bars (total_bars) or their most spacing (max_spacing), not both.
```

### ok: tool extra_definitions

```json
{"constraint_types":["Body","Diaphragm","Plate","Rod","Beam","Equal","Local","Weld","Line"],"axes":["X","Y","Z","Auto"],"global_dofs":["UX","UY","UZ","RX","RY","RZ"],"local_dofs":["U1","U2","U3","R1","R2","R3"],"standard_vehicles":["HL-93K","HL-93M","HL-93S","HS20-44","HS15-44","H20-44","H15-44","P5","P7","P9","P11","P13"],"constraints":[{"name":"CPM-BODY","type":"Body","axis":"","dofs":["UX","UY","RZ"],"tolerance":0,"semi_rigid":false,"multi_level":false,"joints":["1@Story1","4@Story1"]},{"name":"CPM-WELD","type":"Weld","axis":"","dofs":["UX","UY","UZ","RX","RY","RZ"],"tolerance":0.01,"semi_rigid":false,"multi_level":false,"joints":[]}],"lanes":[{"name":"CPM-LANE","frames":["B1@CPM-Roof","B9@CPM-Roof"],"offset":0,"width":3}],"vehicles":[{"name":"CPM-HL93","standard":"HL-93K","scale":1,"uniform":0,"axles":[]},{"name":"CPM-TRUCK","standard":"","scale":1,"uniform":0,"axles":[{"load":35,"spacing":0},{"load":145,"spacing":4.3},{"load":145,"spacing":4.3}]}],"vehicle_classes":[{"name":"CPM-CLASS","vehicles":[{"vehicle":"CPM-HL93","scale":1},{"vehicle":"CPM-TRUCK","scale":1.25}]}],"moving_cases":[{"name":"CPM-MOVE","assignments":[{"class":"CPM-CLASS","lanes":["CPM-LANE"],"scale":1,"min_loaded":1,"max_loaded":0}]}],"strips":[{"name":"CPM-STRIP","story":"Story1","layer":"A","width_left":1,"width_right":1,"design_type":"Column","design":true,"ignore_pt":false,"rebar_material":"DefaultRebar_500","llrf":1,"points":[[0,2.5],[12,2.5]]}],"stories":["CPM-Roof","Story3","Story2","Story1"],"rebar_materials":["DefaultRebar_500","CPM-REBAR"],"bar_sizes":["6","8","10","12","14","16","18","20","22","25","26","28","32","36","40","50","CPM16"],"slab_story":"Story1","tendon_materials":["CPM-A416"],"prestress_transfer_patterns":["CPM-PTT"],"prestress_final_patterns":["CPM-PTF"],"hyperstatic_cases":[{"name":"CPM-PTF-HP","base_case":"CPM-PTF","scale":1}],"prestress_cases":["CPM-PTT","CPM-PTF"],"tendon_sections":[{"name":"Tendon1","material":" ","strand_area":9.870948E-05},{"name":"CPM-T15","material":"CPM-A416","strand_area":0.00014}],"tendons":[{"name":"CPM-TEN","story":"CPM-Roof","section":"CPM-T15","strands":4,"bonded":false,"length":6,"points":[[0,2.5],[6,2.5]],"spans":[{"length":6,"a":0.1,"b":0.1,"c":0.5,"depth_left":0.05,"depth_low":0.1,"depth_right":0.05}],"jacking":{"transfer_pattern":"CPM-PTT","final_pattern":"CPM-PTF","stress":1400000,"end":"Both"},"losses":{"method":"Fixed","stressing":100000,"long_term":150000,"curvature":0,"wobble":0,"anchor_slip":0,"elastic_shortening":0,"creep":0,"shrinkage":0,"relaxation":0},"shape":[[0,2.5,12.65],[0.375,2.5,12.646094],[0.75,2.5,12.635156],[1.125,2.5,12.624414],[1.5,2.5,12.615625],[1.875,2.5,12.608789],[2.25,2.5,12.603906],[2.625,2.5,12.600977],[3,2.5,12.6],[3.375,2.5,12.600977],[3.75,2.5,12.603906],[4.125,2.5,12.608789],[4.5,2.5,12.615625],[4.875,2.5,12.624414],[5.25,2.5,12.635156],[5.625,2.5,12.646094],[6,2.5,12.65]]},{"name":"CPM-TEN2","story":"CPM-Roof","section":"CPM-T15","strands":2,"bonded":false,"length":6,"points":[[0,3.5],[6,3.5]],"spans":[{"length":6,"a":0,"b":0,"c":0.5,"depth_left":0.05,"depth_low":0.1,"depth_right":0.05}],"jacking":{"transfer_pattern":"CPM-PTT","final_pattern":"CPM-PTF","stress":1400000,"end":"I"},"losses":{"method":"Detailed","stressing":0,"long_term":0,"curvature":0.07,"wobble":0.0003,"anchor_slip":0.006,"elastic_shortening":7000,"creep":48000,"shrinkage":41000,"relaxation":21000},"shape":[[0,3.5,12.65],[0.375,3.5,12.638281],[0.75,3.5,12.628125],[1.125,3.5,12.619531],[1.5,3.5,12.6125],[1.875,3.5,12.607031],[2.25,3.5,12.603125],[2.625,3.5,12.600781],[3,3.5,12.6],[3.375,3.5,12.600781],[3.75,3.5,12.603125],[4.125,3.5,12.607031],[4.5,3.5,12.6125],[4.875,3.5,12.619531],[5.25,3.5,12.628125],[5.625,3.5,12.638281],[6,3.5,12.65]]}],"punching_overwrites":[{"name":"10@CPM-Roof","point":"10","story":"CPM-Roof","check":"Program Determined","location":"Edge","perimeter":[[-0.3,-0.3,0],[0.3,-0.3,0],[0.3,0.3,0],[-0.3,0.3,0]],"reinforcement":{"type":"Stud Rails","pattern":"Radial","fy":420000,"diameter":0.01,"spacing":0.08}}],"punching_checks":["Program Determined","Yes","No"],"punching_locations":["Auto","Interior","Edge","Corner"],"punching_reinforcements":["None","Ties","Stud Rails"],"punching_patterns":["Radial","Orthogonal"],"openings":[{"name":"CPM-OPEN","story":"CPM-Roof","points":[[4,1],[5,1],[5,2],[4,2]]}],"slab_line_releases":[{"name":"CPM-LR","story":"CPM-Roof","shear_left":true,"moment_left":true,"shear_right":false,"moment_right":false,"points":[[3,0],[3,5]]}],"slab_rebar":[{"name":"CPM-SR","story":"CPM-Roof","from":[1,1.5],"to":[5,1.5],"width_left":0.5,"width_right":0.5,"vertical_offset":0.03,"layer":"A","bar_size":"6","material":"CPM-REBAR","total_bars":6,"max_spacing":0}]}
```

### ok: the Modeler takes bent input to every tool (20 calls each) without crashing or a half-done edit (11 s)

```json
154 tools, seed 95970906
```

### ok: the Modeler takes 600 tool calls at random in a row and its model still saves and writes (3 s)

```json
seed 95970906
```

### ok: tool check_model

```json
{"errors":0,"warnings":6,"findings":[{"severity":"warning","check":"loads","message":"Load pattern 'CPM-EQ22' has no loads.","object":"CPM-EQ22","story":null},{"severity":"warning","check":"loads","message":"Load pattern 'CPM-EQUC' has no loads.","object":"CPM-EQUC","story":null},{"severity":"warning","check":"loads","message":"Load pattern 'CPM-W16' has no loads.","object":"CPM-W16","story":null},{"severity":"warning","check":"loads","message":"Load pattern 'CPM-NOTX' has no loads.","object":"CPM-NOTX","story":null},{"severity":"warning","check":"loads","message":"Load pattern 'CPM-PTT' has no loads.","object":"CPM-PTT","story":null},{"severity":"warning","check":"loads","message":"Load pattern 'CPM-PTF' has no loads.","object":"CPM-PTF","story":null}]}
```

### ok: tool find_instabilities

```json
{"summary":"No problems found: nothing here should stop the analysis, and the stiffness check found no mechanism.","errors":0,"warnings":0,"checked":{"in":"the Modeler","joints":40,"frames":71,"areas":14,"parts":1,"stiffness_check":true,"equations":108},"findings":[],"notes":[],"next":"Run the analysis.","seconds":0}
```

### ok: the instability checker on a broken model: A sound 2 x 2 bay, 2-story concrete frame

```json
no errors, as it should
```

### ok: the instability checker on a broken model: Nothing holds the building to the ground

```json
The model has no supports: nothing holds it to the ground, so it floats as a whole.
```

### ok: the instability checker on a broken model: A beam drawn away from the building, touching nothing

```json
A part of the model (1 object(s): B99 on Story1) touches nothing that is supported: it floats free of the rest.
```

### ok: the instability checker on a broken model: A column uses a section that is not defined

```json
Frame section 'C999' is not defined, and 1 frame(s) use it: column C1 on Story1.
```

### ok: the instability checker on a broken model: The concrete has a modulus of elasticity of 0

```json
Frame section 'C500x500' is made of 'C30/37', whose modulus of elasticity is 0: its 18 frame(s) have no stiffness.
```

### ok: the instability checker on a broken model: A beam whose two ends are the same place

```json
beam B98 on Story1 is of zero length: both its ends are in the same place.
```

### ok: the instability checker on a broken model: Two beams drawn on top of each other

```json
2 members lie on top of each other: beam B1 on Story1, beam B97 on Story1.
```

### ok: the instability checker on a broken model: A beam released for torsion at both ends

```json
1 frame(s) are released for torsion (T) at both ends: beam B1 on Story1. Each is free to spin about its own axis with nothing to hold it.
```

### ok: the instability checker on a broken model: A bare frame pinned at the base with every beam pinned at both ends: it sways freely

```json
point 9 on Story1 can move about Z (RZ) with nothing to stop it: the analysis would call the model unstable here.
```

### ok: the instability checker on a broken model: Rigid floors on columns pinned at both ends: the floors can slide and turn

```json
The rigid floor (diaphragm D1) at Story2 can slide along Y and slide along X with nothing resisting it: no column, wall or brace below or above takes it sideways.
```

### ok: the instability checker on a broken model: A modal case with no mass: weightless materials and a mass source from elements only

```json
The model has no mass, and 'Modal' needs it: the modal analysis stops with no mass to work with.
```

### ok: the instability checker on a broken model: A load combination adds a load case that does not exist

```json
Load combination 'ULS1' adds 'Wind X', which is neither a load case nor a combination.
```

### ok: the instability checker on a broken model: A response spectrum case built on a modal case that does not exist

```json
Load case 'RSX' builds on case 'Modal 2', which is not defined.
```

### ok: the instability checker on a broken model: A column standing on the middle of a beam that SAP2000 does not divide there

```json
beam B1 on Story1 passes through point 10 on Story1 without being joined there: what meets it at that joint is not held by it.
```

### ok: tool model_quantities

```json
{"units":"kN, m","rows":[{"kind":"Column","section":"C500x500","material":"C30/37","count":27,"length":86.4,"area":0,"volume":21.6},{"kind":"Column","section":"CPM-C400","material":"CPM-C35","count":4,"length":12.4,"area":0,"volume":1.984},{"kind":"Beam","section":"B300x600","material":"C30/37","count":36,"length":198,"area":0,"volume":35.64},{"kind":"Beam","section":"CPM-B250x500","material":"CPM-C35","count":4,"length":22,"area":0,"volume":2.75},{"kind":"Floor","section":"S200","material":"C30/37","count":12,"length":0,"area":360,"volume":72},{"kind":"Floor","section":"Slab1","material":"C30/37","count":1,"length":0,"area":30,"volume":6},{"kind":"Wall","section":"CPM-W200","material":"CPM-C35","count":1,"length":0,"area":16,"volume":3.2}]}
```

### ok: tool results_overview with no analysis says so

```json
{"locked":false,"modal":{"status":"not available","analysis_run":false,"note":"ETABS's analysis has not run on this model (the model is not locked), so there are no results and the modes could not be checked. Run the analysis (and the design, for design checks) in ETABS first."},"base_reactions":{"status":"not available","analysis_run":false,"note":"ETABS's analysis has not run on this model (the model is not locked), so there are no results and the base reactions could not be checked. Run the analysis (and the design, for design checks) in ETABS first."},"result_tables_with_data":[],"design_tables_with_data":[],"units":"kN, m"}
```

### ok: tool check_drift with no analysis says so

```json
{"status":"not available","analysis_run":false,"note":"ETABS's analysis has not run on this model (the model is not locked), so there are no results and the drift could not be checked. Run the analysis (and the design, for design checks) in ETABS first."}
```

### ok: tool check_torsion with no analysis says so

```json
{"status":"not available","analysis_run":false,"note":"ETABS's analysis has not run on this model (the model is not locked), so there are no results and torsion could not be checked. Run the analysis (and the design, for design checks) in ETABS first."}
```

### ok: tool check_story_irregularity with no analysis says so

```json
{"status":"not available","analysis_run":false,"note":"ETABS's analysis has not run on this model (the model is not locked), so there are no results and the story stiffness and mass could not be checked. Run the analysis (and the design, for design checks) in ETABS first."}
```

### ok: tool check_modal with no analysis says so

```json
{"status":"not available","analysis_run":false,"note":"ETABS's analysis has not run on this model (the model is not locked), so there are no results and the modes could not be checked. Run the analysis (and the design, for design checks) in ETABS first."}
```

### ok: tool design_ratios with no analysis says so

```json
{"status":"not available","analysis_run":false,"note":"ETABS's analysis has not run on this model (the model is not locked), so there are no results and the design could not be checked. Run the analysis (and the design, for design checks) in ETABS first."}
```

### ok: tool check_report with no analysis says so

```json
{"program":"ETABS","model":"","units":"kN, m","analysis_run":false,"summary":["modal: not available","drift: not available","torsion: not available","story irregularity: not available","design ratios: not available"],"checks":{"modal":{"status":"not available","analysis_run":false,"note":"ETABS's analysis has not run on this model (the model is not locked), so there are no results and the modes could not be checked. Run the analysis (and the design, for design checks) in ETABS first."},"drift":{"status":"not available","analysis_run":false,"note":"ETABS's analysis has not run on this model (the model is not locked), so there are no results and the drift could not be checked. Run the analysis (and the design, for design checks) in ETABS first."},"torsion":{"status":"not available","analysis_run":false,"note":"ETABS's analysis has not run on this model (the model is not locked), so there are no results and torsion could not be checked. Run the analysis (and the design, for design checks) in ETABS first."},"story_irregularity":{"status":"not available","analysis_run":false,"note":"ETABS's analysis has not run on this model (the model is not locked), so there are no results and the story stiffness and mass could not be checked. Run the analysis (and the design, for design checks) in ETABS first."},"design_ratios":{"status":"not available","analysis_run":false,"note":"ETABS's analysis has not run on this model (the model is not locked), so there are no results and the design could not be checked. Run the analysis (and the design, for design checks) in ETABS first."}},"note":"Every value is read from ETABS's own result tables. Limits that were not given are the defaults named in each check; confirm them against the project's code."}
```

### ok: tool run_analysis says no in the Modeler

```json
refused as it should: The Modeler has no ETABS behind it, so it cannot analyse or design. Save the model (save_model), import the .e2k into licensed ETABS (File > Import > ETABS .e2k text file) and run it there.
```

### ok: tool run_design says no in the Modeler

```json
refused as it should: The Modeler has no ETABS behind it, so it cannot analyse or design. Save the model (save_model), import the .e2k into licensed ETABS (File > Import > ETABS .e2k text file) and run it there.
```

### ok: ETABS form Hinge Property Data (Moment M3): CPM-FH-M3 set as the form sets it

```json
{"table":"Hinge Definitions - Moment M3","name":"CPM-FH-M3","rows":9}
```

### ok: ETABS form Hinge Property Data (Axial P): CPM-FH-P set as the form sets it

```json
{"table":"Hinge Definitions - Axial P","name":"CPM-FH-P","rows":9}
```

### ok: ETABS form Hinge Property Data (Torsion T): CPM-FH-T set as the form sets it

```json
{"table":"Hinge Definitions - Torsion T","name":"CPM-FH-T","rows":9}
```

### ok: ETABS form Hinge Property Data (Shear V2): CPM-FH-V2 set as the form sets it

```json
{"table":"Hinge Definitions - Shear V2","name":"CPM-FH-V2","rows":9}
```

### ok: ETABS form Hinge Property Data (Interacting M2M3): CPM-FH-MM set as the form sets it

```json
{"table":"Hinge Definitions - Interacting M2M3","name":"CPM-FH-MM","rows":5}
```

### ok: ETABS form Hinge Property Data (Interacting PM2): CPM-FH-PM2 set as the form sets it

```json
{"table":"Hinge Definitions - Interacting PM2","name":"CPM-FH-PM2","rows":15}
```

### ok: ETABS form Hinge Property Data (Interacting PM2M3): CPM-FH-PMM set as the form sets it

```json
{"table":"Hinge Definitions - Interacting PM2M3","name":"CPM-FH-PMM","rows":55}
```

### ok: ETABS form Hinge Property Data (Parametric - Concrete PM2M3): CPM-FH-PC set as the form sets it

```json
{"table":"Hinge Definitions - Parametric - Concrete PM2M3","name":"CPM-FH-PC","rows":1}
```

### ok: ETABS form Hinge Property Data (Parametric - Steel PM2M3): CPM-FH-PS set as the form sets it

```json
{"table":"Hinge Definitions - Parametric - Steel PM2M3","name":"CPM-FH-PS","rows":1}
```

### ok: ETABS form Hinge Property Data (Fiber PM3): CPM-FH-F3 set as the form sets it

```json
{"table":"Hinge Definitions - Fiber PM3","name":"CPM-FH-F3","rows":2}
```

### ok: ETABS form Hinge Property Data (Fiber PM2M3): CPM-FH-F23 set as the form sets it

```json
{"table":"Hinge Definitions - Fiber PM2M3","name":"CPM-FH-F23","rows":2}
```

### ok: ETABS form Hinge Property Data (Force Controlled - Moment M3): CPM-FH-FC-M3 set as the form sets it

```json
{"table":"Hinge Definitions - Force Controlled - Moment M3","name":"CPM-FH-FC-M3","rows":1}
```

### ok: ETABS form Hinge Property Data (Force Controlled - Interacting PM2M3): CPM-FH-FC-PMM set as the form sets it

```json
{"table":"Hinge Definitions - Force Controlled - Interacting PM2M3","name":"CPM-FH-FC-PMM","rows":1}
```

### ok: ETABS form Link Property Data (Linear, coupled): Link Property Definitions - Linear set as the form sets it

```json
{"table":"Link Property Definitions - Linear","name":"CPM-LLIN","rows":1}
```

### ok: ETABS form Link Acceptance Criteria Definition (Force): Link Property Definitions - Acceptance Criteria - Force set as the form sets it

```json
{"table":"Link Property Definitions - Acceptance Criteria - Force","name":"CPM-LLIN","rows":1}
```

### ok: ETABS form Link Property Data (MultiLinear Elastic): Link Property Definitions - Multilinear - Elastic set as the form sets it

```json
{"table":"Link Property Definitions - Multilinear - Elastic","name":"CPM-LMLE","rows":5}
```

### ok: ETABS form Link Property Data (Damper - Exponential, fixed length): Link Property Definitions - Damper - Exponential set as the form sets it

```json
{"table":"Link Property Definitions - Damper - Exponential","name":"CPM-LDMP","rows":1}
```

### ok: ETABS form Link Property Data (Gap): Link Property Definitions - Gap set as the form sets it

```json
{"table":"Link Property Definitions - Gap","name":"CPM-LGAP","rows":1}
```

### ok: ETABS form Link Property Data (Hook): Link Property Definitions - Hook set as the form sets it

```json
{"table":"Link Property Definitions - Hook","name":"CPM-LHOOK","rows":1}
```

### ok: ETABS form Link Property Data (Plastic (Wen)): Link Property Definitions - Plastic Wen set as the form sets it

```json
{"table":"Link Property Definitions - Plastic Wen","name":"CPM-LWEN","rows":1}
```

### ok: ETABS form Link Property Data (Rubber Isolator): Link Property Definitions - Isolator - Rubber set as the form sets it

```json
{"table":"Link Property Definitions - Isolator - Rubber","name":"CPM-LRUB","rows":2}
```

### ok: ETABS form Link Property Data (Friction Isolator): Link Property Definitions - Isolator - Friction set as the form sets it

```json
{"table":"Link Property Definitions - Isolator - Friction","name":"CPM-LFRI","rows":2}
```

### ok: tool save_model_as

```json
{"file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test.e2k","e2k":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test.e2k","modeler_file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test.cpme","program":"ETABS","errors":0,"warnings":6,"findings":["Warning: Load pattern 'CPM-EQ22' has no loads.","Warning: Load pattern 'CPM-EQUC' has no loads.","Warning: Load pattern 'CPM-W16' has no loads.","Warning: Load pattern 'CPM-NOTX' has no loads.","Warning: Load pattern 'CPM-PTT' has no loads.","Warning: Load pattern 'CPM-PTF' has no loads."],"next":"In licensed ETABS: File > Import > ETABS .e2k text file, then run the analysis there. The Modeler does not analyse."}
```

### ok: tool save_model

```json
{"saved":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test.e2k"}
```

### ok: tool set_model_program, the model made for SAFE for its own forms

```json
{"program":"SAFE","was":"ETABS","kept_but_not_used":["joint constraints and moving loads (SAP2000 only)"],"saves":".cpmf, .e2k and .f2k"}
```

### ok: SAFE form Define > Load Patterns: SAFE's Load Pattern Definitions set as the form sets it

```json
{"table":"SAFE | Load Pattern Definitions","name":"CPM-SF-LIVE","rows":1}
```

### ok: SAFE form Define > Load Combinations: SAFE's Load Combination Definitions set as the form sets it

```json
{"table":"SAFE | Load Combination Definitions","name":"CPM-SF-COMB","rows":2}
```

### ok: SAFE form Define > Groups: SAFE's Group Definitions set as the form sets it

```json
{"table":"SAFE | Group Definitions","name":"CPM-SF-GRP","rows":1}
```

### ok: SAFE form Define > Section Properties > Reinforcing Bar Sizes: SAFE's Reinforcing Bar Sizes set as the form sets it

```json
{"table":"SAFE | Reinforcing Bar Sizes","name":"CPM-SF-B22","rows":1}
```

### ok: SAFE form Define > Section Properties > Slab Properties: SAFE's Slab Property Definitions set as the form sets it

```json
{"table":"SAFE | Slab Property Definitions","name":"CPM-SF-SLAB","rows":1}
```

### ok: SAFE form Design > Concrete Slab Design > View/Revise Preferences: SAFE's Concrete Slab Design Preferences - ACI 318-19 set as the form sets it

```json
{"table":"SAFE | Concrete Slab Design Preferences - ACI 318-19","name":"","rows":1}
```

### ok: SAFE form Analyze > Cracking Analysis Options: SAFE's Analysis Options - Cracking Analysis Options set as the form sets it

```json
{"table":"SAFE | Analysis Options - Cracking Analysis Options","name":"","rows":1}
```

### ok: tool set_model_program, the model's own program back

```json
{"program":"ETABS","was":"SAFE","kept_but_not_used":["joint constraints and moving loads (SAP2000 only)"],"saves":".cpme and .e2k"}
```

### ok: tool save_safe_file

```json
{"file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test.f2k","story":"Story1","slabs":4,"beams":12,"columns":18,"walls":1,"supports":18,"strips":7,"loads":10,"notes":["The frame section CPM-PIPE (Steel Pipe) went in as a concrete rectangle of its depth and width; give it its own shape in SAFE.","The frame section CPM-ANGLE (Steel Angle) went in as a concrete rectangle of its depth and width; give it its own shape in SAFE.","The frame section CPM-TRAP (Concrete Trapezoid) went in as a concrete rectangle of its depth and width; give it its own shape in SAFE.","The frame section CPM-NP (Nonprismatic) went in as a concrete rectangle of its depth and width; give it its own shape in SAFE.","The frame section FSec1 (SD Section) went in as a concrete rectangle of its depth and width; give it its own shape in SAFE.","4 load case(s) of a kind this .f2k does not write yet (CPM-RSX: Response Spectrum, CPM-THX: Linear Modal History, CPM-BUCK: Buckling, CPM-RSE: Response Spectrum); they are in the .e2k and .cpm.","1 load(s) on Story1 are not uniform gravity loads on slabs or beams and were left out; add them in SAFE."],"next":"In licensed SAFE: File > Import > SAFE .F2K file, check the supports and strips, then run the analysis and design there."}
```

### ok: tool save_safe_file with soil under the slabs, no grid strips

```json
{"file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test mat.f2k","story":"Story1","slabs":4,"beams":12,"columns":18,"walls":1,"supports":18,"strips":1,"loads":10,"notes":["The frame section CPM-PIPE (Steel Pipe) went in as a concrete rectangle of its depth and width; give it its own shape in SAFE.","The frame section CPM-ANGLE (Steel Angle) went in as a concrete rectangle of its depth and width; give it its own shape in SAFE.","The frame section CPM-TRAP (Concrete Trapezoid) went in as a concrete rectangle of its depth and width; give it its own shape in SAFE.","The frame section CPM-NP (Nonprismatic) went in as a concrete rectangle of its depth and width; give it its own shape in SAFE.","The frame section FSec1 (SD Section) went in as a concrete rectangle of its depth and width; give it its own shape in SAFE.","4 load case(s) of a kind this .f2k does not write yet (CPM-RSX: Response Spectrum, CPM-THX: Linear Modal History, CPM-BUCK: Buckling, CPM-RSE: Response Spectrum); they are in the .e2k and .cpm.","1 load(s) on Story1 are not uniform gravity loads on slabs or beams and were left out; add them in SAFE."],"next":"In licensed SAFE: File > Import > SAFE .F2K file, check the supports and strips, then run the analysis and design there."}
```

### ok: tool set_model_program, the model made for SAP2000 for its own forms

```json
{"program":"SAP2000","was":"ETABS","kept_but_not_used":[],"saves":".cpms, .e2k and .s2k"}
```

### ok: SAP2000 form Link/Support Property Data (Linear): Link Property Definitions 01 - General set as the form sets it

```json
{"table":"Link Property Definitions 01 - General","name":"CPM-SLLIN","rows":1}
```

### ok: SAP2000 form Link/Support Property Data (Linear): Link Property Definitions 02 - Linear set as the form sets it

```json
{"table":"Link Property Definitions 02 - Linear","name":"CPM-SLLIN","rows":2}
```

### ok: SAP2000 form Link/Support Property Data (Rubber Isolator): Link Property Definitions 01 - General set as the form sets it

```json
{"table":"Link Property Definitions 01 - General","name":"CPM-SLRUB","rows":1}
```

### ok: SAP2000 form Link/Support Property Data (Rubber Isolator): Link Property Definitions 07 - Rubber Isolator set as the form sets it

```json
{"table":"Link Property Definitions 07 - Rubber Isolator","name":"CPM-SLRUB","rows":2}
```

### ok: SAP2000 form Link/Support Property Data (Damper - Exponential): Link Property Definitions 01 - General set as the form sets it

```json
{"table":"Link Property Definitions 01 - General","name":"CPM-SLDMP","rows":1}
```

### ok: SAP2000 form Link/Support Property Data (Damper - Exponential): Link Property Definitions 04 - Damper set as the form sets it

```json
{"table":"Link Property Definitions 04 - Damper","name":"CPM-SLDMP","rows":1}
```

### ok: SAP2000 form Frame Hinge Property Data (Moment M3): Hinges Def 01 - Overview set as the form sets it

```json
{"table":"Hinges Def 01 - Overview","name":"CPM-FH1","rows":1}
```

### ok: SAP2000 form Frame Hinge Property Data (Moment M3): Hinges Def 02 - Noninteracting - Deform Control - General set as the form sets it

```json
{"table":"Hinges Def 02 - Noninteracting - Deform Control - General","name":"CPM-FH1","rows":1}
```

### ok: SAP2000 form Frame Hinge Property Data (Moment M3): Hinges Def 03 - Noninteracting - Deform Control - Force-Deform set as the form sets it

```json
{"table":"Hinges Def 03 - Noninteracting - Deform Control - Force-Deform","name":"CPM-FH1","rows":9}
```

### ok: SAP2000 form Frame Hinge Property Data (Moment M3): Hinges Def 04 - Noninteracting - Deform Control - Acceptance set as the form sets it

```json
{"table":"Hinges Def 04 - Noninteracting - Deform Control - Acceptance","name":"CPM-FH1","rows":3}
```

### ok: SAP2000 form Frequency Dependent Link Property Data: Link Frequency Dependent Properties 01 - General set as the form sets it

```json
{"table":"Link Frequency Dependent Properties 01 - General","name":"CPM-FD1","rows":1}
```

### ok: SAP2000 form Frequency Dependent Link Property Data: Link Frequency Dependent Properties 02 - Details set as the form sets it

```json
{"table":"Link Frequency Dependent Properties 02 - Details","name":"CPM-FD1","rows":2}
```

### ok: SAP2000 form Define Pattern Names: Joint Pattern Definitions set as the form sets it

```json
{"table":"Joint Pattern Definitions","name":"CPM-JPAT","rows":1}
```

### ok: SAP2000 form Solid Property Data: Solid Property Definitions set as the form sets it

```json
{"table":"Solid Property Definitions","name":"CPM-SOLID","rows":1}
```

### ok: SAP2000 form Auto Selection Sections: Frame Section Properties 04 - Auto Select set as the form sets it

```json
{"table":"Frame Section Properties 04 - Auto Select","name":"CPM-AUTO","rows":2}
```

### ok: SAP2000 form Auto Selection Sections: Frame Section Properties 01 - General set as the form sets it

```json
{"table":"Frame Section Properties 01 - General","name":"CPM-AUTO","rows":1}
```

### ok: SAP2000 form Shell Section Data (Plate - Thick): Area Section Properties set as the form sets it

```json
{"table":"Area Section Properties","name":"CPM-PLATE","rows":1}
```

### ok: tool define_load_pattern, the pattern of the SAP2000 load forms

```json
{"done":"added CPM-ASGL"}
```

### ok: tool assign_sap_loads, SAP2000 form Assign Joint Forces: Joint Loads - Force set as the form sets it

```json
{"done":"Joint Loads - Force: replace on 1 object in CPM-ASGL.","objects":1}
```

### ok: tool assign_sap_loads, SAP2000 form Assign Joint Ground Displacements: Joint Loads - Ground Displacement set as the form sets it

```json
{"done":"Joint Loads - Ground Displacement: replace on 1 object in CPM-ASGL.","objects":1}
```

### ok: tool assign_sap_loads, SAP2000 form Assign Frame Gravity Loads: Frame Loads - Gravity set as the form sets it

```json
{"done":"Frame Loads - Gravity: replace on 1 object in CPM-ASGL.","objects":1}
```

### ok: tool assign_sap_loads, SAP2000 form Assign Frame Point Loads: Frame Loads - Point set as the form sets it

```json
{"done":"Frame Loads - Point: replace on 1 object in CPM-ASGL.","objects":1}
```

### ok: tool assign_sap_loads, SAP2000 form Assign Frame Distributed Loads: Frame Loads - Distributed set as the form sets it

```json
{"done":"Frame Loads - Distributed: replace on 1 object in CPM-ASGL.","objects":1}
```

### ok: tool assign_sap_loads, SAP2000 form Assign Frame Temperature Loads: Frame Loads - Temperature set as the form sets it

```json
{"done":"Frame Loads - Temperature: replace on 1 object in CPM-ASGL.","objects":1}
```

### ok: tool assign_sap_loads, SAP2000 form Assign Frame Strain Loads: Frame Loads - Strain set as the form sets it

```json
{"done":"Frame Loads - Strain: replace on 1 object in CPM-ASGL.","objects":1}
```

### ok: tool assign_sap_loads, SAP2000 form Assign Frame Deformation Loads: Frame Loads - Deformation set as the form sets it

```json
{"done":"Frame Loads - Deformation: replace on 1 object in CPM-ASGL.","objects":1}
```

### ok: tool assign_sap_loads, SAP2000 form Assign Frame Target Force Loads: Frame Loads - Target Force set as the form sets it

```json
{"done":"Frame Loads - Target Force: replace on 1 object in CPM-ASGL.","objects":1}
```

### ok: tool assign_sap_loads, SAP2000 form Assign Frame Auto Wind Load (Open Structure) Overwrites: Overwrites - Auto Wind Loads - Frame set as the form sets it

```json
{"done":"Overwrites - Auto Wind Loads - Frame: replace on 1 object in CPM-ASGL.","objects":1}
```

### ok: tool assign_sap_loads, SAP2000 form Assign Area Gravity Loads: Area Loads - Gravity set as the form sets it

```json
{"done":"Area Loads - Gravity: replace on 1 object in CPM-ASGL.","objects":1}
```

### ok: tool assign_sap_loads, SAP2000 form Assign Area Uniform Loads: Area Loads - Uniform set as the form sets it

```json
{"done":"Area Loads - Uniform: replace on 1 object in CPM-ASGL.","objects":1}
```

### ok: tool assign_sap_loads, SAP2000 form Assign Area Uniform Loads to Frames: Area Loads - Uniform To Frame set as the form sets it

```json
{"done":"Area Loads - Uniform To Frame: replace on 1 object in CPM-ASGL.","objects":1}
```

### ok: tool assign_sap_loads, SAP2000 form Assign Area Temperature Loads: Area Loads - Temperature set as the form sets it

```json
{"done":"Area Loads - Temperature: replace on 1 object in CPM-ASGL.","objects":1}
```

### ok: SAP2000 form Assign Area Stiffness Modifiers: set on area F1@CPM-Roof as the form sets it

```json
{"assigned":1}
```

### ok: SAP2000 form Assign Area Material Overwrites: set on area F1@CPM-Roof as the form sets it

```json
{"assigned":1}
```

### ok: SAP2000 form Assign Area Thickness and Joint Offset Overwrites: set on area F1@CPM-Roof as the form sets it

```json
{"assigned":1}
```

### ok: SAP2000 form Assign Area Thickness and Joint Offset Overwrites: set on area F1@CPM-Roof as the form sets it

```json
{"assigned":1}
```

### ok: SAP2000 form Assign Area Local Axes: set on area F1@CPM-Roof as the form sets it

```json
{"assigned":1}
```

### ok: SAP2000 form Assign Springs to Area Object Face: set on area F1@CPM-Roof as the form sets it

```json
{"assigned":1}
```

### ok: SAP2000 form Assign Area Mass: set on area F1@CPM-Roof as the form sets it

```json
{"assigned":1}
```

### ok: SAP2000 form Assign Area Material Temperature: set on area F1@CPM-Roof as the form sets it

```json
{"assigned":1}
```

### ok: SAP2000 form Assign Automatic Area Mesh: set on area F1@CPM-Roof as the form sets it

```json
{"assigned":1}
```

### ok: SAP2000 form Assign Area Edge Constraints: set on area F1@CPM-Roof as the form sets it

```json
{"assigned":1}
```

### ok: SAP2000 form Assign Area Rebar Ratio for Creep Analysis: set on area F1@CPM-Roof as the form sets it

```json
{"assigned":1}
```

### ok: SAP2000 form Assign Area Reverse Local 3 Axis: the corners run the other way

```json
{"reversed":4}
```

### ok: SAP2000 form Assign Area Reverse Local 3 Axis, again: the corners are back

```json
{"reversed":4}
```

### ok: SAP2000 forms Assign Cable, Tendon, Solid and Link/Support: their tables are listed

```json
{"objects_by_kind":{"cable":[],"tendon":[],"solid":[],"link":[]},"properties":{"cable":[],"tendon":["Tendon1","CPM-T15"],"solid":["CPM-SOLID"],"link":["CPM-SLLIN","CPM-SLRUB","CPM-SLDMP","Link1","CPM-LINK","CPM-LLIN","CPM-LMLE","CPM-LDMP","CPM-LGAP","CPM-LHOOK","CPM-LWEN","CPM-LRUB","CPM-LFRI"]},"tables":{"Cable Section Assignments":{"kind":"cable","many":false,"fields":["CableSect","MatProp"]},"Cable Property Modifiers":{"kind":"cable","many":false,"fields":["AMod","AS2Mod","AS3Mod","JMod","I22Mod","I33Mod","MassMod","WeightMod","EAModifier","EIModifier"]},"Cable Output Station Assignments":{"kind":"cable","many":false,"fields":["StationType","MinNumSta","MaxStaSpcg","AddAtElmInt","AddAtPtLoad"]},"Cable Added Mass Assignments":{"kind":"cable","many":false,"fields":["MassPerLen"]},"Cable Material Temperatures":{"kind":"cable","many":false,"fields":["Temp","JtPattern"]},"Tendon Section Assignments":{"kind":"tendon","many":false,"fields":["TendonSect"]},"Cable Shape Data":{"kind":"cable","many":false,"fields":["CableType","NumSegs","TensionI","TensionJ","TensionHorz","SagMax","SagLow","UnDefLength","UnDefRelLen","AddedWt","ProjLoad","UseDefGeom","UseFrames"]},"Tendon Layout Data 01 - General":{"kind":"tendon","many":false,"fields":["MaxDiscLen","LoadGroup"]},"Tendon Layout Data 02 - Segments":{"kind":"tendon","many":true,"fields":["SegType","XGlobal","YGlobal","ZGlobal"]},"Tendon Local Axes Assignments 1 - Typical":{"kind":"tendon","many":false,"fields":["Angle","AdvanceAxes"]},"Tendon Tension And Compression Limits":{"kind":"tendon","many":false,"fields":["TensLimit","CompLimit","Tension","Compression"]},"Tendon Material Temperatures":{"kind":"tendon","many":false,"fields":["Temp","JtPattern"]},"Solid Property Assignments":{"kind":"solid","many":false,"fields":["SolidProp"]},"Solid Local Axes Assignments 1 - Typical":{"kind":"solid","many":false,"fields":["AngleA","AngleB","AngleC","AdvanceAxes"]},"Solid Local Axes Assignments 2 - Advanced":{"kind":"solid","many":false,"fields":["LocalPlane","AxOption1","AxCoordSys","AxCoordDir","AxVecJt1","AxVecJt2","PlOption1","PlCoordSys","CoordDir1","CoordDir2","PlVecJt1","PlVecJt2","AxVecX","AxVecY","AxVecZ","PlVecX","PlVecY","PlVecZ"]},"Solid Spring Assignments":{"kind":"solid","many":true,"fields":["Type","Stiffness","SimpleType","LinkProp","Face","Dir1Type","Dir","NormalDir","CoordSys","VecX","VecY","VecZ","Axis2Angle"]},"Solid Material Temperatures":{"kind":"solid","many":false,"fields":["JtPattern","Temp"]},"Solid Auto Mesh Assignments":{"kind":"solid","many":false,"fields":["AutoMesh","MeshType","Number1","Number2","Number3","Max1","Max2","Max3","AddSupport","AddSuppSurf"]},"Solid Edge Constraint Assignments":{"kind":"solid","many":true,"fields":["Edge","Constrained"]},"Link Property Assignments":{"kind":"link","many":false,"fields":["LinkType","LinkJoints","LinkProp","LinkFDProp","PropMod"]},"Link Local Axes Assignments 1 - Typical":{"kind":"link","many":false,"fields":["Angle","AdvanceAxes"]},"Link Local Axes Assignments 2 - Advanced":{"kind":"link","many":false,"fields":["LocalPlane","AxOption1","AxCoordSys","AxCoordDir","AxVecJt1","AxVecJt2","PlOption1","PlCoordSys","CoordDir1","CoordDir2","PlVecJt1","PlVecJt2","AxVecX","AxVecY","AxVecZ","PlVecX","PlVecY","PlVecZ"]},"Cable Loads - Gravity":{"kind":"cable","many":true,"fields":["LoadPat","CoordSys","MultiplierX","MultiplierY","MultiplierZ"]},"Cable Loads - Distributed":{"kind":"cable","many":true,"fields":["LoadPat","CoordSys","Type","Dir","FOverL","MOverL"]},"Cable Loads - Temperature":{"kind":"cable","many":true,"fields":["LoadPat","Type","Temp","TempGrad2","TempGrad3","JtPattern","AutoBridge","BridgeObj"]},"Cable Loads - Strain":{"kind":"cable","many":true,"fields":["LoadPat","Component","Strain","Curvature","JtPattern"]},"Cable Loads - Deformation":{"kind":"cable","many":true,"fields":["LoadPat","IncludeU1","IncludeU2","IncludeU3","IncludeR1","IncludeR2","IncludeR3","U1","U2","U3","R1","R2","R3"]},"Cable Loads - Target Force":{"kind":"cable","many":true,"fields":["LoadPat","IncludeP","IncludeV2","IncludeV3","IncludeT","IncludeM2","IncludeM3","P","V2","V3","T","M2","M3","RelLocP","RelLocV2","RelLocV3","RelLocT","RelLocM2","RelLocM3"]},"Tendon Loads - Gravity":{"kind":"tendon","many":true,"fields":["LoadPat","CoordSys","MultiplierX","MultiplierY","MultiplierZ"]},"Tendon Loads - Tension Force Or Stress":{"kind":"tendon","many":true,"fields":["LoadPat","LoadType","Force","Stress","JackFrom","Curvature","Wobble","LossAnchor","LossEShort","LossCreep","LossShrink","LossSRelax","AutoBridge","BridgeObj"]},"Tendon Loads - Temperature":{"kind":"tendon","many":true,"fields":["LoadPat","Type","Temp","TempGrad2","TempGrad3","JtPattern","AutoBridge","BridgeObj"]},"Tendon Loads - Strain":{"kind":"tendon","many":true,"fields":["LoadPat","Component","Strain","Curvature","JtPattern"]},"Tendon Loads - Deformation":{"kind":"tendon","many":true,"fields":["LoadPat","IncludeU1","IncludeU2","IncludeU3","IncludeR1","IncludeR2","IncludeR3","U1","U2","U3","R1","R2","R3"]},"Solid Loads - Gravity":{"kind":"solid","many":true,"fields":["LoadPat","CoordSys","MultiplierX","MultiplierY","MultiplierZ"]},"Solid Loads - Surface Pressure":{"kind":"solid","many":true,"fields":["LoadPat","Face","JtPattern","Pressure"]},"Solid Loads - Pore Pressure":{"kind":"solid","many":true,"fields":["LoadPat","JtPattern","Pressure"]},"Solid Loads - Temperature":{"kind":"solid","many":true,"fields":["LoadPat","JtPattern","Temp"]},"Solid Loads - Strain":{"kind":"solid","many":true,"fields":["LoadPat","Component","Strain","JtPattern"]},"Link Loads - Gravity":{"kind":"link","many":true,"fields":["LoadPat","CoordSys","MultiplierX","MultiplierY","MultiplierZ"]},"Link Loads - Deformation":{"kind":"link","many":true,"fields":["LoadPat","IncludeU1","IncludeU2","IncludeU3","IncludeR1","IncludeR2","IncludeR3","U1","U2","U3","R1","R2","R3"]},"Link Loads - Target Force":{"kind":"link","many":true,"fields":["LoadPat","IncludeP","IncludeV2","IncludeV3","IncludeT","IncludeM2","IncludeM3","P","V2","V3","T","M2","M3","RelLocP","RelLocV2","RelLocV3","RelLocT","RelLocM2","RelLocM3"]}}}
```

### ok: SAP2000 form Assign Cable Sections: a cable that is not in the model is refused in words

```json
refused as it should: There is no cable 'CPM_NO_CABLE' (only a model opened from a SAP2000 file has them).
```

### ok: SAP2000 form Assign Solid Switch Faces: a solid that is not in the model is refused in words

```json
refused as it should: There is no solid 'CPM_NO_SOLID' (only a model opened from a SAP2000 file has them).
```

### ok: SAP2000 Assign > Frame forms: a beam gets each form's values (advanced axes, material temperature, auto mesh, creep rebar ratio, end offsets)

```json
{"assigned":1}
```

### ok: SAP2000 Assign > Joint forms: a joint gets each form's values (merge number, local axes, mass by weight, joint pattern, springs)

```json
{"assigned":1}
```

### ok: SAP2000 form Cable Section Data: a cable section for the drawn cable

```json
{"table":"Cable Section Definitions","name":"CPM-CAB","rows":1}
```

### ok: SAP2000 form Tendon Section Data: a tendon section for the drawn tendon

```json
{"table":"Tendon Section Definitions","name":"CPM-TEN","rows":1}
```

### ok: tool draw_sap_object, SAP2000's Draw: a cable with CPM-CAB

```json
{"drawn":"1","kind":"cable","property":"CPM-CAB","joints":["new joint","new joint"]}
```

### ok: tool draw_sap_object, SAP2000's Draw: a tendon with CPM-TEN

```json
{"drawn":"1","kind":"tendon","property":"CPM-TEN","joints":["new joint","new joint"]}
```

### ok: tool draw_sap_object, SAP2000's Draw: a 2 Joint Link with CPM-SLLIN

```json
{"drawn":"1","kind":"link","property":"CPM-SLLIN","joints":["new joint","new joint"]}
```

### ok: tool draw_sap_object, SAP2000's Draw: a 1 Joint Link with CPM-SLLIN

```json
{"drawn":"2","kind":"link","property":"CPM-SLLIN","joints":["new joint"]}
```

### ok: tool draw_sap_object, SAP2000's Draw: a solid with CPM-SOLID

```json
{"drawn":"1","kind":"solid","property":"CPM-SOLID","joints":["new joint","new joint","new joint","new joint","new joint","new joint","new joint","new joint"]}
```

### ok: tool extrude_areas_to_solids, SAP2000's Edit > Extrude > Extrude Areas to Solids: area F1@Story1

```json
{"solids":["2"],"property":"CPM-SOLID","deleted_source":0}
```

### ok: tool add_areas_between_lines, SAP2000's Line To Line Extrusion: B1@Story1 and B5@Story1

```json
{"areas":["F5@Story1"],"section":"Slab1"}
```

### ok: tool convert_areas_to_solids, SAP2000's Convert Areas To Solids: F5@Story1

```json
{"solids":["3","4"],"property":"CPM-SOLID","deleted_source":1}
```

### ok: tool add_solids_between_areas, SAP2000's Area to Area Extrusion: F1@Story1 and F1@Story2

```json
{"solids":["5"],"property":"CPM-SOLID"}
```

### ok: tool general_reference_line, SAP2000's Draw/Edit General Reference Line

```json
{"lines":[{"name":"CPM-GRL","points":[[0,0],[6,0]]}]}
```

### ok: tool set_cable_tendon_shape, SAP2000's Cable Data: Undeformed Relative Length 1.01

```json
{"set":1,"kind":"cable"}
```

### ok: tool set_cable_tendon_shape, SAP2000's Tendon Data: a parabola

```json
{"set":1,"kind":"tendon"}
```

### ok: tool define_function, SAP2000's ASCE 7-16 response spectrum form

```json
{"done":"The spectrum function CPM-RS-ASCE716, 5 points.","points":5,"first":[0,0.5496],"last":[8,0.0579]}
```

### ok: tool define_function, SAP2000's EuroCode8 2004 response spectrum form

```json
{"done":"The spectrum function CPM-RS-EC8, 5 points.","points":5,"first":[0,0.32],"last":[4,0.08]}
```

### ok: tool define_function, SAP2000's UBC97 response spectrum form

```json
{"done":"The spectrum function CPM-RS-UBC97, 5 points.","points":5,"first":[0,0.36],"last":[4,0.135]}
```

### ok: tool define_function, SAP2000's Sine time history form

```json
{"done":"The history function CPM-TH-SINE, 9 points.","points":9,"first":[0,0],"last":[2,0]}
```

### ok: tool define_function, SAP2000's Ramp time history form

```json
{"done":"The history function CPM-TH-RAMP, 3 points.","points":3,"first":[0,0],"last":[20,1]}
```

### ok: tool define_function, SAP2000's User psd form

```json
{"done":"The power spectral density function CPM-PSD, 3 points.","points":3,"first":[1,0.1],"last":[20,0.05]}
```

### ok: tool define_function, SAP2000's User steady form

```json
{"done":"The steady state function CPM-SS, 3 points.","points":3,"first":[0.5,1],"last":[10,0.5]}
```

### ok: tool save_model_s2k

```json
{"saved":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test.s2k","joints":52,"frames":71,"areas":14,"left_out":["Link property CPM-LMLE (MultiLinear Elastic) goes across with its type only: set its stiffness and damping in SAP2000 (Define > Section Properties > Link/Support Properties).","Link property CPM-LDMP (Damper) goes across with its type only: set its stiffness and damping in SAP2000 (Define > Section Properties > Link/Support Properties).","Link property CPM-LGAP (Gap) goes across with its type only: set its stiffness and damping in SAP2000 (Define > Section Properties > Link/Support Properties).","Link property CPM-LHOOK (Hook) goes across with its type only: set its stiffness and damping in SAP2000 (Define > Section Properties > Link/Support Properties).","Link property CPM-LWEN (Plastic (Wen)) goes across with its type only: set its stiffness and damping in SAP2000 (Define > Section Properties > Link/Support Properties).","Link property CPM-LFRI (Friction Isolator) goes across with its type only: set its stiffness and damping in SAP2000 (Define > Section Properties > Link/Support Properties).","Load case CPM-PTF-HP (Hyperstatic) has no plain SAP2000 equal here and was left out: define it in SAP2000 (Define > Load Cases)."],"next":"In SAP2000: File > Import > SAP2000 .s2k Text File, choose this file, then check the model and run the analysis there."}
```

### ok: tool sap_foundation_properties, SAP2000's Define > Foundation Properties: an isolated footing 2 x 2, 0.6 thick

```json
{"properties":[{"Name":"CPM-FOOT","Type":"Isolated Footing","Material":"4000Psi","Lx":"2","Ly":"2","T":"0.6","MeshSize":"1","SoilCover":"1","Layers":"2,18000,0.1;2,36000,0.1"}]}
```

### ok: tool sap_foundation_properties: a combined footing for a strip

```json
{"properties":[{"Name":"CPM-FOOT","Type":"Isolated Footing","Material":"4000Psi","Lx":"2","Ly":"2","T":"0.6","MeshSize":"1","SoilCover":"1","Layers":"2,18000,0.1;2,36000,0.1"},{"Name":"CPM-STRIP","Type":"Combined Footing","Material":"4000Psi","Ly":"2","L1":"1","L2":"1","T":"0.6","MeshSize":"1","SoilCover":"1","Layers":"2,18000,0.1;2,36000,0.1"}]}
```

### ok: tool draw_sap_foundation, SAP2000's Draw Isolated Foundation: 16 shells and 4 spider frames

```json
{"made":"1 isolated footing: 16 areas, 32 area springs, 4 frames, 1 link and 25 joints"}
```

### ok: tool draw_sap_foundation, SAP2000's Draw Strip Foundation: through 2 points

```json
{"made":"a strip foundation through 2 points: 24 areas, 44 area springs, 8 frames, 2 links and 35 joints"}
```

### ok: tool extrude_along_path, SAP2000's Extrude Points to Frames/Cables, Advanced: 2 frames along a 3 point path

```json
{"frames":2}
```

### ok: tool extrude_along_path, SAP2000's Extrude Lines to Areas, Advanced: 2 areas along the path

```json
{"areas":2}
```

### ok: tool save_model_s2k: the model with the footings and the extrusions

```json
{"saved":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test-foundations.s2k","joints":109,"frames":85,"areas":56,"left_out":["Area 1_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 2_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 3_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 4_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 5_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 6_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 7_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 8_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 9_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 10_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 11_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 12_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 13_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 14_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 15_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 16_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 17_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 18_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 19_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 20_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 21_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 22_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 23_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 24_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 25_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 26_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 27_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 28_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 29_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 30_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 31_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 32_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 33_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 34_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 35_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 36_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 37_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 38_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 39_Base has no section that went across (T0.6); SAP2000 gives it its default.","Area 40_Base has no section that went across (T0.6); SAP2000 gives it its default."],"next":"In SAP2000: File > Import > SAP2000 .s2k Text File, choose this file, then check the model and run the analysis there."}
```

### ok: the footings are in the .s2k: shells with their springs, spider frames and FFIX-1 links

```json
40 shells with springs, 12 spider frames, 3 FFIX-1 links
```

### ok: tool set_model_program, the model's own program back

```json
{"program":"ETABS","was":"SAP2000","kept_but_not_used":["joint constraints and moving loads (SAP2000 only)"],"saves":".cpme and .e2k"}
```

### ok: tool model_snapshot

```json
{"snapshot":"cpm-before","replaced_an_older_one":false,"frames":71,"areas":14,"has_results":false}
```

### ok: tool delete_objects

```json
{"done":2,"failed":[]}
```

### ok: tool list_snapshots

```json
{"count":1,"snapshots":[{"name":"cpm-before","taken":"2026-12-15 11:35"}]}
```

### ok: tool compare_snapshots

```json
{"frames":{"before":71,"after":70,"added":0,"removed":1,"section_changed":0,"moved":0,"added_names":[],"removed_names":["C2@CPM-Roof"],"section_changes":[],"moved_names":[]},"areas":{"before":14,"after":13,"added":0,"removed":1,"section_changed":0,"moved":0,"added_names":[],"removed_names":["W1@Story1"],"section_changes":[],"moved_names":[]},"definitions":{},"results":"Neither has results.","changes":2,"from":"cpm-before","to":"the model now"}
```

### ok: tool open_model_file reads the .cpme back

```json
{"title":"CPM field test","program":"ETABS","file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test.e2k","stories":4,"grids":8,"frames":71,"null_lines":1,"areas":14,"openings":1,"frame_sections":16,"slab_and_wall_sections":11}
```

### ok: tool open_model_file reads the .e2k back

```json
{"title":"CPM field test","program":"ETABS","file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test.e2k","stories":4,"grids":8,"frames":71,"null_lines":1,"areas":14,"openings":1,"frame_sections":16,"slab_and_wall_sections":11}
```

### ok: tool open_model_file reads the .s2k back, the whole model

```json
{"title":"CPM field test","program":"SAP2000","file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test.e2k","stories":4,"grids":8,"frames":71,"null_lines":1,"areas":14,"openings":1,"frame_sections":17,"slab_and_wall_sections":12}
```

### ok: tool open_model_file reads the .f2k back, the whole model

```json
{"title":"CPM field test","program":"ETABS","file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test.e2k","stories":4,"grids":8,"frames":71,"null_lines":1,"areas":14,"openings":1,"frame_sections":16,"slab_and_wall_sections":11}
```

### ok: tool set_model_program makes the model for ETABS

```json
{"program":"ETABS","was":"ETABS","kept_but_not_used":["joint constraints and moving loads (SAP2000 only)"],"saves":".cpme and .e2k"}
```

### ok: tool save_model_as writes a ETABS model as .cpme

```json
{"file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test etabs.e2k","e2k":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test etabs.e2k","modeler_file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test etabs.cpme","program":"ETABS","errors":0,"warnings":6,"findings":["Warning: Load pattern 'CPM-EQ22' has no loads.","Warning: Load pattern 'CPM-EQUC' has no loads.","Warning: Load pattern 'CPM-W16' has no loads.","Warning: Load pattern 'CPM-NOTX' has no loads.","Warning: Load pattern 'CPM-PTT' has no loads.","Warning: Load pattern 'CPM-PTF' has no loads."],"next":"In licensed ETABS: File > Import > ETABS .e2k text file, then run the analysis there. The Modeler does not analyse."}
```

### ok: tool open_model_file opens the .cpme for ETABS

```json
{"title":"CPM field test","program":"ETABS","file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test etabs.e2k","stories":4,"grids":8,"frames":71,"null_lines":1,"areas":14,"openings":1,"frame_sections":16,"slab_and_wall_sections":11}
```

### ok: tool set_model_program makes the model for SAP2000

```json
{"program":"SAP2000","was":"ETABS","kept_but_not_used":[],"saves":".cpms, .e2k and .s2k"}
```

### ok: tool save_model_as writes a SAP2000 model as .cpms

```json
{"file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test sap2000.s2k","e2k":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test sap2000.e2k","modeler_file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test sap2000.cpms","program":"SAP2000","errors":0,"warnings":6,"findings":["Warning: Load pattern 'CPM-EQ22' has no loads.","Warning: Load pattern 'CPM-EQUC' has no loads.","Warning: Load pattern 'CPM-W16' has no loads.","Warning: Load pattern 'CPM-NOTX' has no loads.","Warning: Load pattern 'CPM-PTT' has no loads.","Warning: Load pattern 'CPM-PTF' has no loads."],"next":"In licensed SAP2000: File > Import > SAP2000 .s2k Text File, then run the analysis there. The Modeler does not analyse."}
```

### ok: tool open_model_file opens the .cpms for SAP2000

```json
{"title":"CPM field test","program":"SAP2000","file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test sap2000.e2k","stories":4,"grids":8,"frames":71,"null_lines":1,"areas":14,"openings":1,"frame_sections":16,"slab_and_wall_sections":11}
```

### ok: tool set_model_program makes the model for SAFE

```json
{"program":"SAFE","was":"SAP2000","kept_but_not_used":["joint constraints and moving loads (SAP2000 only)"],"saves":".cpmf, .e2k and .f2k"}
```

### ok: tool save_model_as writes a SAFE model as .cpmf

```json
{"file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test safe.f2k","e2k":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test safe.e2k","modeler_file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test safe.cpmf","program":"SAFE","errors":0,"warnings":6,"findings":["Warning: Load pattern 'CPM-EQ22' has no loads.","Warning: Load pattern 'CPM-EQUC' has no loads.","Warning: Load pattern 'CPM-W16' has no loads.","Warning: Load pattern 'CPM-NOTX' has no loads.","Warning: Load pattern 'CPM-PTT' has no loads.","Warning: Load pattern 'CPM-PTF' has no loads."],"next":"In licensed SAFE: File > Import > SAFE .F2K file, then run the analysis and design there. The Modeler does not analyse."}
```

### ok: tool open_model_file opens the .cpmf for SAFE

```json
{"title":"CPM field test","program":"SAFE","file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test safe.e2k","stories":4,"grids":8,"frames":71,"null_lines":1,"areas":14,"openings":1,"frame_sections":16,"slab_and_wall_sections":11}
```

### ok: write a Modeler file of the old kind (.cpm) for SAP2000

```json
done
```

### ok: tool open_model_file opens an old .cpm, for the program it holds

```json
{"title":"CPM field test","program":"SAP2000","file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test old.e2k","stories":4,"grids":8,"frames":71,"null_lines":1,"areas":14,"openings":1,"frame_sections":16,"slab_and_wall_sections":11}
```

### ok: tool save_model writes the new .cpms beside the old .cpm, and keeps the old file

```json
{"saved":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test old.e2k"}
```

### ok: tool open_model_file opens the ETABS model again

```json
{"title":"CPM field test","program":"ETABS","file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test etabs.e2k","stories":4,"grids":8,"frames":71,"null_lines":1,"areas":14,"openings":1,"frame_sections":16,"slab_and_wall_sections":11}
```

### ok: tool open_model_file recognises a SAP2000 file in an ETABS window and asks first

```json
{"opened":false,"needs_choice":true,"path":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test sap2000.cpms","file_program":"SAP2000","file_program_key":"sap2000","window_program":"ETABS","window_program_key":"etabs"}
```

### ok: tool open_model_file converts it to ETABS when the person says so

```json
{"title":"CPM field test","program":"ETABS","file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test sap2000.e2k","stories":4,"grids":8,"frames":71,"null_lines":1,"areas":14,"openings":1,"frame_sections":16,"slab_and_wall_sections":11,"converted_from":"SAP2000"}
```

### ok: tool open_model_file keeps the file's own program when the person says so

```json
{"title":"CPM field test","program":"SAP2000","file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test sap2000.e2k","stories":4,"grids":8,"frames":71,"null_lines":1,"areas":14,"openings":1,"frame_sections":16,"slab_and_wall_sections":11}
```

### ok: tool set_model_program puts the model's program back

```json
{"program":"ETABS","was":"SAP2000","kept_but_not_used":["joint constraints and moving loads (SAP2000 only)"],"saves":".cpme and .e2k"}
```

### ok: tool open_model_file opens the .e2k again for the steps after

```json
{"title":"CPM field test","program":"ETABS","file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test.e2k","stories":4,"grids":8,"frames":71,"null_lines":1,"areas":14,"openings":1,"frame_sections":16,"slab_and_wall_sections":11}
```

### ok: tool open_model_file says no to a file that is not there

```json
refused as it should: There is no file at %USERPROFILE%\AppData\Local\CsiProMax\Field test\SAP2000 2026-12-15 112942\no such file.e2k.
```

### ok: every Modeler tool was run

```json
all 162 tools were run
```

## SAP2000 on a scratch model (a second SAP2000 window)

### ok: find SAP2000's API file

```json
C:\Program Files\Computers and Structures\SAP2000 24\SAP2000v1.dll: SAP2000v1, Version=1.0.0.0, Culture=neutral, PublicKeyToken=453d728ef24c6f5e
```

### ok: start a second SAP2000 window (turning cpm-field-test.s2k into a .sdb first) (199 s)

```json
SAP2000 process 11788, through SAP2000v1.dll
```

### ok: open cpm-field-test.s2k in it (turning cpm-field-test.s2k into a .sdb first) (27 s)

```json
opened
```

### ok: save it as the scratch model (turning cpm-field-test.s2k into a .sdb first) (7 s)

```json
%USERPROFILE%\AppData\Local\CsiProMax\Field test\SAP2000 2026-12-15 112942\cpm-field-test-92f7e1.sdb
```

### ok: close the SAP2000 that opened cpm-field-test.s2k (SAP2000 takes no table import in a process that opened a text file) (2 s)

```json
the scratch SAP2000 window was closed without saving (windows of it the test answered itself along the way: SAP2000: the import reached SAP2000's limit of import errors (No, the import goes on and its log is read (1 of 10)); Access Database Import Log (Done; its errors: Table name:  CONNECTIVITY - SOLID Record:  2 Invalid solid element - error adding solid element; record skipped | Table name:  CONNECTIVITY - SOLID Field name:  JOINT5 Record:  3 Invalid Joint 5 name, joint D3 not found; record skipped | Table name:  CONNECTIVITY - SOLID Field name:  JOINT1 Record:  4 Invalid Joint 1 name, joint D3 not found; record skipped | Table name:  CONNECTIVITY - SOLID Field name:  JOINT1 Record:  5 Invalid Joint 1 name, joint D3 not found; record skipped Connectivity - Solid Table:  1 of 5 records successfully read Connectivity - Link Table:  2 of 2 records successfully read | Table name:  GROUPS 2 - ASSIGNMENTS Field name:  OBJECTLABEL Record:  27 Joint object D3 not recognized; record skipped Groups 2 - Assignments Table:  98 of 99 records successfully read Constraint Definitions - Body Table:  1 of 1 records successfully read | Table name:  FUNCTION - TIME HISTORY - SINE Field name:  STEPSPERCYC Record:  1 StepsPerCyc cannot be less than 8; record skipped Function - Time History - Sine Table:  0 of 9 records successfully read Function - Time History - User Table:  116 of 116 records successfully read | Table name:  JOINT CONSTRAINT ASSIGNMENTS Field name:  JOINT Record:  1 Joint D3 is not defined; record skipped | Table name:  JOINT CONSTRAINT ASSIGNMENTS Field name:  JOINT Record:  4 Joint D8 is not defined; record skipped | Table name:  JOINT CONSTRAINT ASSIGNMENTS Field name:  JOINT Record:  5 Joint D8 is not defined; record skipped | Table name:  JOINT CONSTRAINT ASSIGNMENTS Field name:  JOINT Record:  35 Joint D3 is not defined; record skipped Joint Constraint Assignments Table:  32 of 36 records successfully read Joint Restraint Assignments Table:  9 of 9 records successfully read))
```

### ok: find SAP2000's API file

```json
C:\Program Files\Computers and Structures\SAP2000 24\SAP2000v1.dll: SAP2000v1, Version=1.0.0.0, Culture=neutral, PublicKeyToken=453d728ef24c6f5e
```

### ok: start a second SAP2000 window (177 s)

```json
SAP2000 process 42680, through SAP2000v1.dll
```

### ok: open cpm-field-test-92f7e1.sdb in it (12 s)

```json
opened
```

### ok: save it as the scratch model (10 s)

```json
%USERPROFILE%\AppData\Local\CsiProMax\Field test\SAP2000 2026-12-15 112942\cpm-field-test-ef97e9.sdb
```

### ok: the link reads the scratch model, and no other

```json
cpm-field-test-ef97e9.sdb
```

### FAIL: put the Modeler's data that SAP2000's file has no place for in through SAP2000's tables and API (4 s)

```
FieldCheckException: refused: output stations of B1_Story1: SAP2000 answered 1 | edge constraint of F1_Story1: SAP2000 answered 1
```

### ok: reach the scratch window by its process id, as the Tools menu does (4 s)

```json
process 42680 answers with cpm-field-test-ef97e9.sdb
```

### ok: SAP2000 read the Engine's Response Spectrum - ASCE 7-16 function, every field

```json
27 rows; Ss=2.29, S1=0.869, TL=8, SiteClass=B, Fa=0.9, Fv=0.8, SDS=1.374, SD1=0.463467
```

### ok: SAP2000 read the Engine's Response Spectrum - EuroCode8 2004 function, every field

```json
29 rows; Country=CEN Default, Direction=Horizontal, Ag=0.4, SpecType=1, GroundType=B, SoilFact=1.2, Tb=0.15, Tc=0.5, Td=2, LBFact=0.2, BehaveFact=2
```

### ok: SAP2000 read the Engine's Response Spectrum - UBC97 function, every field

```json
26 rows; Ca=0.36, Cv=0.54
```

### FAIL: SAP2000 read the Engine's Time History - Sine function, every field

```
ArgumentException: An item with the same key has already been added. Key: 
```

### ok: SAP2000 read the Engine's Time History - Ramp function, every field

```json
3 rows; RampTime=1, Amplitude=1, MaxTime=20
```

### ok: SAP2000 read the Engine's Power Spectral Density - User function, every field

```json
3 rows; 
```

### ok: SAP2000 read the Engine's Steady State - User function, every field

```json
3 rows; 
```

### FAIL: SAP2000 read every joint, frame and area the Modeler wrote

```
FieldCheckException: the .s2k has 52 joints, 71 frames and 14 areas; SAP2000 has 37, 63 and 12
```

### ok: the material, sections, load pattern and combination came across

```json
all there
```

### ok: SAP2000 form Link/Support Property Data (Linear): SAP2000 holds every value the Engine's form set

```json
2 tables, every field the same
```

### FAIL: SAP2000 form Link/Support Property Data (Rubber Isolator): SAP2000 holds every value the Engine's form set

```
FieldCheckException: Link Property Definitions 07 - Rubber Isolator: SAP2000 has 0 rows for CPM-SLRUB, the form set 2
```

### ok: SAP2000 form Link/Support Property Data (Damper - Exponential): SAP2000 holds every value the Engine's form set

```json
2 tables, every field the same
```

### FAIL: SAP2000 form Frame Hinge Property Data (Moment M3): SAP2000 holds every value the Engine's form set (2 s)

```
FieldCheckException: Hinges Def 01 - Overview CPM-FH1 row 1 AssignHinge: form No, SAP2000 (no field); Hinges Def 02 - Noninteracting - Deform Control - General CPM-FH1 row 1 AssignHinge: form No, SAP2000 (no field); Hinges Def 02 - Noninteracting - Deform Control - General CPM-FH1 row 1 SSAbsLen: form 1, SAP2000 0.1; Hinges Def 03 - Noninteracting - Deform Control - Force-Deform CPM-FH1 row 1 AssignHinge: form No, SAP2000 (no field); Hinges Def 03 - Noninteracting - Deform Control - Force-Deform CPM-FH1 row 2 AssignHinge: form No, SAP2000 (no field); Hinges Def 03 - Noninteracting - Deform Control - Force-Deform CPM-FH1 row 3 AssignHinge: form No, SAP2000 (no field); Hinges Def 03 - Noninteracting - Deform Control - Force-Deform CPM-FH1 row 4 AssignHinge: form No, SAP2000 (no field); Hinges Def 03 - Noninteracting - Deform Control - Force-Deform CPM-FH1 row 5 AssignHinge: form No, SAP2000 (no field); Hinges Def 03 - Noninteracting - Deform Control - Force-Deform CPM-FH1 row 6 AssignHinge: form No, SAP2000 (no field); Hinges Def 03 - Noninteracting - Deform Control - Force-Deform CPM-FH1 row 7 AssignHinge: form No, SAP2000 (no field); Hinges Def 03 - Noninteracting - Deform Control - Force-Deform CPM-FH1 row 8 AssignHinge: form No, SAP2000 (no field); Hinges Def 03 - Noninteracting - Deform Control - Force-Deform CPM-FH1 row 9 AssignHinge: form No, SAP2000 (no field); and 3 more
```

### ok: SAP2000 form Frequency Dependent Link Property Data: SAP2000 holds every value the Engine's form set

```json
2 tables, every field the same
```

### ok: SAP2000 form Define Pattern Names: SAP2000 holds every value the Engine's form set

```json
1 tables, every field the same
```

### ok: SAP2000 form Solid Property Data: SAP2000 holds every value the Engine's form set

```json
1 tables, every field the same
```

### ok: SAP2000 form Auto Selection Sections: SAP2000 holds every value the Engine's form set

```json
2 tables, every field the same
```

### ok: SAP2000 form Shell Section Data (Plate - Thick): SAP2000 holds every value the Engine's form set

```json
1 tables, every field the same
```

### FAIL: SAP2000 form Assign Joint Forces: SAP2000 holds every value the Engine's form set

```
FieldCheckException: Joint Loads - Force: no row with CoordSys=GLOBAL, F1=0, F2=0, F3=-12, M1=0, M2=0, M3=1.5; SAP2000 has =SAP2000, =24.0.0, =Ultimate, =<licence number removed>, =Yes, =Yes, =No, =KN, m, C, =AISC 360-16, =ACI 318-19, =AA 2015, =AISI-16, =Yes
```

### FAIL: SAP2000 form Assign Joint Ground Displacements: SAP2000 holds every value the Engine's form set

```
FieldCheckException: Joint Loads - Ground Displacement: no row with CoordSys=GLOBAL, U1=0.002, U2=0, U3=0, R1=0, R2=0, R3=0; SAP2000 has =SAP2000, =24.0.0, =Ultimate, =<licence number removed>, =Yes, =Yes, =No, =KN, m, C, =AISC 360-16, =ACI 318-19, =AA 2015, =AISI-16, =Yes
```

### FAIL: SAP2000 form Assign Frame Gravity Loads: SAP2000 holds every value the Engine's form set

```
FieldCheckException: Frame Loads - Gravity: no row with CoordSys=GLOBAL, MultiplierX=0, MultiplierY=0, MultiplierZ=-1.2; SAP2000 has =SAP2000, =24.0.0, =Ultimate, =<licence number removed>, =Yes, =Yes, =No, =KN, m, C, =AISC 360-16, =ACI 318-19, =AA 2015, =AISI-16, =Yes
```

### FAIL: SAP2000 form Assign Frame Point Loads: SAP2000 holds every value the Engine's form set

```
FieldCheckException: Frame Loads - Point: no row with CoordSys=GLOBAL, Type=Moment, Dir=Y, DistType=RelDist, RelDist=0.25, Moment=4; SAP2000 has none
```

### FAIL: SAP2000 form Assign Frame Distributed Loads: SAP2000 holds every value the Engine's form set

```
FieldCheckException: Frame Loads - Distributed: no row with CoordSys=Local, Type=Force, Dir=2, DistType=RelDist, RelDistA=0.25, RelDistB=0.75, FOverLA=2, FOverLB=6; SAP2000 has none; no row with CoordSys=GLOBAL, Type=Moment, Dir=Z, DistType=RelDist, RelDistA=0, RelDistB=1, MOverLA=1.5, MOverLB=1.5; SAP2000 has none
```

### FAIL: SAP2000 form Assign Frame Temperature Loads: SAP2000 holds every value the Engine's form set

```
FieldCheckException: Frame Loads - Temperature: no row with Type=Temperature, Temp=25; SAP2000 has =SAP2000, =24.0.0, =Ultimate, =<licence number removed>, =Yes, =Yes, =No, =KN, m, C, =AISC 360-16, =ACI 318-19, =AA 2015, =AISI-16, =Yes
```

### FAIL: SAP2000 form Assign Frame Strain Loads: SAP2000 holds every value the Engine's form set

```
FieldCheckException: Frame Loads - Strain: no row with Component=Strain11, Strain=0.0002; SAP2000 has =SAP2000, =24.0.0, =Ultimate, =<licence number removed>, =Yes, =Yes, =No, =KN, m, C, =AISC 360-16, =ACI 318-19, =AA 2015, =AISI-16, =Yes
```

### FAIL: SAP2000 form Assign Frame Deformation Loads: SAP2000 holds every value the Engine's form set

```
FieldCheckException: Frame Loads - Deformation: no row with IncludeU1=Yes, U1=0.001; SAP2000 has =SAP2000, =24.0.0, =Ultimate, =<licence number removed>, =Yes, =Yes, =No, =KN, m, C, =AISC 360-16, =ACI 318-19, =AA 2015, =AISI-16, =Yes
```

### FAIL: SAP2000 form Assign Frame Target Force Loads: SAP2000 holds every value the Engine's form set

```
FieldCheckException: Frame Loads - Target Force: no row with IncludeP=Yes, P=40, RelLocP=0.5; SAP2000 has =SAP2000, =24.0.0, =Ultimate, =<licence number removed>, =Yes, =Yes, =No, =KN, m, C, =AISC 360-16, =ACI 318-19, =AA 2015, =AISI-16, =Yes
```

### FAIL: SAP2000 form Assign Frame Auto Wind Load (Open Structure) Overwrites: SAP2000 holds every value the Engine's form set

```
FieldCheckException: Overwrites - Auto Wind Loads - Frame: no row with LoadByWind=No; SAP2000 has =SAP2000, =24.0.0, =Ultimate, =<licence number removed>, =Yes, =Yes, =No, =KN, m, C, =AISC 360-16, =ACI 318-19, =AA 2015, =AISI-16, =Yes
```

### FAIL: SAP2000 form Assign Area Gravity Loads: SAP2000 holds every value the Engine's form set

```
FieldCheckException: Area Loads - Gravity: no row with CoordSys=GLOBAL, MultiplierX=0, MultiplierY=0, MultiplierZ=-1; SAP2000 has =SAP2000, =24.0.0, =Ultimate, =<licence number removed>, =Yes, =Yes, =No, =KN, m, C, =AISC 360-16, =ACI 318-19, =AA 2015, =AISI-16, =Yes
```

### FAIL: SAP2000 form Assign Area Uniform Loads: SAP2000 holds every value the Engine's form set

```
FieldCheckException: Area Loads - Uniform: no row with CoordSys=GLOBAL, Dir=Z Projected, UnifLoad=1.5; SAP2000 has none
```

### FAIL: SAP2000 form Assign Area Uniform Loads to Frames: SAP2000 holds every value the Engine's form set

```
FieldCheckException: Area Loads - Uniform To Frame: no row with CoordSys=GLOBAL, Dir=Gravity, UnifLoad=2, DistType=Two Way; SAP2000 has =SAP2000, =24.0.0, =Ultimate, =<licence number removed>, =Yes, =Yes, =No, =KN, m, C, =AISC 360-16, =ACI 318-19, =AA 2015, =AISI-16, =Yes
```

### FAIL: SAP2000 form Assign Area Temperature Loads: SAP2000 holds every value the Engine's form set

```
FieldCheckException: Area Loads - Temperature: no row with Type=Temperature, Temp=15; SAP2000 has =SAP2000, =24.0.0, =Ultimate, =<licence number removed>, =Yes, =Yes, =No, =KN, m, C, =AISC 360-16, =ACI 318-19, =AA 2015, =AISI-16, =Yes
```

### ok: SAP2000 form Assign Area Stiffness Modifiers: SAP2000 holds every value the Engine's form set on area F1_CPM-Roof

```json
1 tables, every field the same
```

### ok: SAP2000 form Assign Area Material Overwrites: SAP2000 holds every value the Engine's form set on area F1_CPM-Roof

```json
1 tables, every field the same
```

### FAIL: SAP2000 form Assign Area Thickness and Joint Offset Overwrites: SAP2000 holds every value the Engine's form set on area F1_CPM-Roof

```
FieldCheckException: Area Overwrites - Thickness: SAP2000 has no row for area F1_CPM-Roof; Area Overwrites - Joint Offsets: SAP2000 has no row for area F1_CPM-Roof
```

### ok: SAP2000 form Assign Area Local Axes: SAP2000 holds every value the Engine's form set on area F1_CPM-Roof

```json
1 tables, every field the same
```

### FAIL: SAP2000 form Assign Springs to Area Object Face: SAP2000 holds every value the Engine's form set on area F1_CPM-Roof

```
FieldCheckException: Area Spring Assignments: SAP2000 has no row for area F1_CPM-Roof
```

### ok: SAP2000 form Assign Area Mass: SAP2000 holds every value the Engine's form set on area F1_CPM-Roof

```json
1 tables, every field the same
```

### ok: SAP2000 form Assign Area Material Temperature: SAP2000 holds every value the Engine's form set on area F1_CPM-Roof

```json
1 tables, every field the same
```

### FAIL: SAP2000 form Assign Automatic Area Mesh: SAP2000 holds every value the Engine's form set on area F1_CPM-Roof

```
FieldCheckException: Area Auto Mesh Assignments F1_CPM-Roof MeshType: form Number, SAP2000 Number of Elements
```

### FAIL: SAP2000 form Assign Area Edge Constraints: SAP2000 holds every value the Engine's form set on area F1_CPM-Roof

```
FieldCheckException: Area Edge Constraint Assignments F1_CPM-Roof Edge: form 1, SAP2000 (no field)
```

### ok: SAP2000 form Assign Area Rebar Ratio for Creep Analysis: SAP2000 holds every value the Engine's form set on area F1_CPM-Roof

```json
1 tables, every field the same
```

### FAIL: SAP2000 form Assign > Frame > Local Axes (Advanced): SAP2000 holds every value the Engine's form set

```
FieldCheckException: Frame Local Axes Assignments 2 - Advanced has no field LocalPlane, PlOption1, PlCoordSys, CoordDir1, CoordDir2 (, , , , , , , , , , , , )
```

### FAIL: SAP2000 form Assign > Frame > Material Temperatures: SAP2000 holds every value the Engine's form set

```
FieldCheckException: Frame Material Temperatures has no field Temp (, , , , , , , , , , , , )
```

### FAIL: SAP2000 form Assign > Frame > Automatic Frame Mesh: SAP2000 holds every value the Engine's form set

```
FieldCheckException: Frame Auto Mesh Assignments: the nearest row differs: NumSegments form 3, SAP2000 0
```

### FAIL: SAP2000 form Assign > Frame > Rebar Ratio for Creep Analysis: SAP2000 holds every value the Engine's form set

```
FieldCheckException: Frame Rebar Ratio For Creep Analysis Assignments has no field IsUser, UserRatio (, , , , , , , , , , , , )
```

### FAIL: SAP2000 form Assign > Frame > End (Length) Offsets: SAP2000 holds every value the Engine's form set

```
FieldCheckException: Frame Offset Along Length Assignments has no field Type, LengthI, LengthJ, RigidFactor (, , , , , , , , , , , , )
```

### FAIL: SAP2000 form Assign > Joint > Merge Number: SAP2000 holds every value the Engine's form set

```
FieldCheckException: Joint Merge Number Assignments has no field MergeNumber (, , , , , , , , , , , , )
```

### FAIL: SAP2000 form Assign > Joint > Local Axes: SAP2000 holds every value the Engine's form set

```
FieldCheckException: Joint Local Axes Assignments 1 - Typical has no field AngleA, AngleB, AngleC, AdvanceAxes (, , , , , , , , , , , , )
```

### FAIL: SAP2000 form Assign > Joint > Masses (As Weight): SAP2000 holds every value the Engine's form set

```
FieldCheckException: Joint Added Mass By Weight Assignments has no field CoordSys, Weight1, Weight2, Weight3, WMI1, WMI2, WMI3 (, , , , , , , , , , , , )
```

### FAIL: SAP2000 form Assign > Joint Patterns: SAP2000 holds every value the Engine's form set

```
FieldCheckException: Joint Pattern Assignments has no field Pattern, Value (, , , , , , , , , , , , )
```

### FAIL: SAP2000 form Assign > Joint > Springs: SAP2000 holds every value the Engine's form set

```
FieldCheckException: Joint Spring Assignments 1 - Uncoupled has no field CoordSys, U1, U2, U3, R1, R2, R3 (, , , , , , , , , , , , )
```

### FAIL: SAP2000 read the Engine's cable 1 (cable): its joints and its property

```
FieldCheckException: SAP2000 has no cable 1 in "Connectivity - Cable"
```

### FAIL: SAP2000 read the Engine's tendon 1 (tendon): its joints and its property

```
FieldCheckException: SAP2000 has no tendon 1 in "Connectivity - Tendon"
```

### ok: SAP2000 read the Engine's link 1 (2 joint link): its joints and its property

```json
joints D4 D2, LinkProp CPM-SLLIN
```

### ok: SAP2000 read the Engine's link 2 (1 joint link): its joints and its property (1 s)

```json
joints D6, LinkProp CPM-SLLIN
```

### FAIL: SAP2000 read the Engine's solid 1 (solid): its joints and its property

```
FieldCheckException: SAP2000 has no solid 1 in "Connectivity - Solid"
```

### FAIL: SAP2000 read the Engine's solid 2 (solid): its joints and its property

```
FieldCheckException: SAP2000 has no solid 2 in "Connectivity - Solid"
```

### FAIL: SAP2000 read the Engine's solid 3 (solid): its joints and its property

```
FieldCheckException: SAP2000 has no solid 3 in "Connectivity - Solid"
```

### FAIL: SAP2000 read the Engine's solid 4 (solid): its joints and its property

```
FieldCheckException: SAP2000 has no solid 4 in "Connectivity - Solid"
```

### FAIL: SAP2000 read the Engine's solid 5 (solid): its joints and its property

```
FieldCheckException: SAP2000 has no solid 5 in "Connectivity - Solid"
```

### ok: SAP2000 read the Engine's general reference line CPM-GRL

```json
CPM-GRL with its 2 plan points
```

### FAIL: tool draw_sap_object in SAP2000: delete the drawn cable objects

```
EtabsException: The program refused to delete the cable 1 (CableObj.Delete answered 1).
```

### FAIL: tool draw_sap_object in SAP2000: delete the drawn tendon objects

```
EtabsException: The program refused to delete the tendon 1 (TendonObj.Delete answered 1).
```

### ok: tool draw_sap_object in SAP2000: delete the drawn link objects (3 s)

```json
{"deleted":2,"kind":"link"}
```

### FAIL: tool draw_sap_object in SAP2000: delete the drawn solid objects

```
EtabsException: The program refused to delete the solid 1 (SolidObj.Delete answered 1).
```

### ok: link Info: file, version, units

```json
{"File":"cpm-field-test-ef97e9.sdb","Version":"24.0.0","Force":"kN","Length":"m","Temperature":"C","Locked":false}
```

### ok: link FrameSections, AreaSections, Materials

```json
{"frame_sections":["SteelCol","SteelBm","ConcCol","ConcBm","ConcCol1","ConcBm1","C500x500","B300x600","CPM-C400","CPM-B250x500","CPM-W","CPM-PIPE","CPM-ANGLE","CPM-AUTO"],"area_sections":["Slab1","Plank1","Drop1","S200","CPM-S180","Wall1","CPM-W200","CPM-DROP","CPM-RIB","CPM-PLATE"],"materials":["S355","C30/37","DefaultRebar_500","CPM-C35","CPM-S355","CPM-A416","CPM-REBAR"]}
```

### ok: link Frames: every frame's name, section, kind and ends

```json
{"count":63,"columns":27,"beams":36,"braces":0,"first":[{"Name":"C3_Story1","Section":"C500x500","Story":"","Kind":"column","X1":0,"Y1":10,"Z1":0,"X2":0,"Y2":10,"Z2":3.2},{"Name":"C4_Story1","Section":"C500x500","Story":"","Kind":"column","X1":6,"Y1":0,"Z1":0,"X2":6,"Y2":0,"Z2":3.2}]}
```

### ok: link Areas: every area's name, section, kind and corners

```json
{"count":12,"floors":11,"walls":1,"first":[{"Name":"F3_Story1","Section":"S200","Kind":"floor","Corners":[{"Item1":6,"Item2":0,"Item3":3.2},{"Item1":12,"Item2":0,"Item3":3.2},{"Item1":12,"Item2":5,"Item3":3.2},{"Item1":6,"Item2":5,"Item3":3.2}]}]}
```

### ok: link Points and Restraint: every point's name and place, a support read back

```json
{"count":37,"lowest":{"Name":"D5","X":6,"Y":0,"Z":0},"its_restraint":[true,true,true,true,true,true]}
```

### ok: link LoadPatterns, LoadCases, Combos

```json
{"patterns":[{"Name":"Dead","Type":"Dead","SelfWeight":1},{"Name":"Live","Type":"Live","SelfWeight":0},{"Name":"CPM-SDL","Type":"Super Dead","SelfWeight":0},{"Name":"CPM-TEMP","Type":"Temperature","SelfWeight":0},{"Name":"CPM-EQ22","Type":"Seismic","SelfWeight":0},{"Name":"CPM-EQUC","Type":"Seismic","SelfWeight":0},{"Name":"CPM-W16","Type":"Wind","SelfWeight":0},{"Name":"CPM-NOTX","Type":"Notional","SelfWeight":0},{"Name":"CPM-PTT","Type":"Other","SelfWeight":0},{"Name":"CPM-PTF","Type":"Other","SelfWeight":0},{"Name":"CPM-ASGL","Type":"Other","SelfWeight":0}],"cases":["Modal","Dead","Live","CPM-SDL","CPM-RSX","CPM-THX","CPM-NLS","CPM-BUCK","CPM-TEMP","CPM-EQ22","CPM-EQUC","CPM-W16","CPM-NOTX","CPM-LS","CPM-RSE","CPM-CNV-NL","CPM-PTT","CPM-PTF","CPM-ASGL","CPM-MOVE"],"combos":["CPM-ULS","CPM-TXT","CPM-CMBN","DConS99","CPM-CNV"]}
```

### ok: link Tables: the program's table list

```json
{"count":1562,"with_data":113,"first":["Active Degrees of Freedom","Analysis Options","Area Added Mass Assignments","Area Auto Mesh Assignments","Area Bridge Object Flags","Area Edge Constraint Assignments","Area Edge Release Assignments","Area Loads - Gravity"]}
```

### ok: link Select, Selected, ClearSelection

```json
frame C3_Story1 selected, read back, cleared
```

### ok: tool get_model_context

```json
{"program":"SAP2000","file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test-ef97e9.sdb","version":"24.0.0","units":"kN, m, C","analysis_run":false,"joints":37,"frames":{"vertical":27,"level":36,"sloping":0},"areas":{"level":11,"upright":1,"other":0},"bounds":{"x":[0,12],"y":[0,10],"z":[0,12.7],"z_levels":[0,3.2,6.4,9.6,12.7]},"frame_sections":["SteelCol","SteelBm","ConcCol","ConcBm","ConcCol1","ConcBm1","C500x500","B300x600","CPM-C400","CPM-B250x500","CPM-W","CPM-PIPE","CPM-ANGLE","CPM-AUTO"],"area_sections":["Slab1","Plank1","Drop1","S200","CPM-S180","Wall1","CPM-W200","CPM-DROP","CPM-RIB","CPM-PLATE"],"materials":["S355","C30/37","DefaultRebar_500","CPM-C35","CPM-S355","CPM-A416","CPM-REBAR"],"load_patterns":["Dead (Dead, self weight 1)","Live (Live, self weight 0)","CPM-SDL (Super Dead, self weight 0)","CPM-TEMP (Temperature, self weight 0)","CPM-EQ22 (Seismic, self weight 0)","CPM-EQUC (Seismic, self weight 0)","CPM-W16 (Wind, self weight 0)","CPM-NOTX (Notional, self weight 0)","CPM-PTT (Other, self weight 0)","CPM-PTF (Other, self weight 0)","CPM-ASGL (Other, self weight 0)"],"load_cases":["Modal","Dead","Live","CPM-SDL","CPM-RSX","CPM-THX","CPM-NLS","CPM-BUCK","CPM-TEMP","CPM-EQ22","CPM-EQUC","CPM-W16","CPM-NOTX","CPM-LS","CPM-RSE","CPM-CNV-NL","CPM-PTT","CPM-PTF","CPM-ASGL","CPM-MOVE"],"combinations":["CPM-ULS","CPM-TXT","CPM-CMBN","DConS99","CPM-CNV"],"groups":["ALL","Story1","Story2","Story3","CPM-Roof","Base","CPM-G"],"selected":{"count":0,"by_kind":{}}}
```

### ok: tool query_joints

```json
{"count":37,"joints":[{"name":"D2","x":6,"y":5,"z":3.2,"support":"free"},{"name":"D4","x":6,"y":0,"z":3.2,"support":"free"},{"name":"D5","x":6,"y":0,"z":0,"support":"fixed"}]}
```

### FAIL: tool query_joints, the supports at a level

```
FieldCheckException: the 9 fixed column bases at z = 0 were expected: 8
```

### ok: tool add_material concrete

```json
{"added":"CPM-SAP-C30","type":"concrete"}
```

### ok: tool add_material steel

```json
{"added":"CPM-SAP-S355","type":"steel"}
```

### ok: tool add_frame_section CPM-R300x600

```json
{"added":"CPM-R300x600","shape":"rectangle","material":"CPM-SAP-C30"}
```

### ok: tool add_frame_section CPM-D500

```json
{"added":"CPM-D500","shape":"circle","material":"CPM-SAP-C30"}
```

### ok: tool add_frame_section CPM-I400

```json
{"added":"CPM-I400","shape":"i_section","material":"CPM-SAP-S355"}
```

### ok: tool add_frame_section CPM-T200

```json
{"added":"CPM-T200","shape":"tube","material":"CPM-SAP-S355"}
```

### ok: tool add_frame_section CPM-P219

```json
{"added":"CPM-P219","shape":"pipe","material":"CPM-SAP-S355"}
```

### ok: tool add_area_section

```json
{"added":"CPM-SH200","type":"shell_thin","thickness":0.2}
```

### ok: tool add_joints (4 s)

```json
{"added":5,"joints":["1","2","3","4","5"]}
```

### ok: tool add_frames by coordinates (3 s)

```json
{"added":4,"frames":["1","2","3","4"]}
```

### ok: tool add_frames by joint names (3 s)

```json
{"added":4,"frames":["5","6","7","8"]}
```

### ok: tool add_areas (3 s)

```json
{"added":1,"areas":["1"]}
```

### ok: tool add_frames, one to delete again (3 s)

```json
{"added":1,"frames":["9"]}
```

### ok: tool set_section on a frame (3 s)

```json
{"done":1,"failed":[]}
```

### ok: tool set_section on an area (3 s)

```json
{"done":1,"failed":[]}
```

### ok: tool set_restraints pinned at named joints (3 s)

```json
{"set":4,"support":"pinned","joints":["1","2","3","4"]}
```

### ok: tool set_restraints by degrees of freedom (3 s)

```json
{"set":1,"support":"UX UY UZ RZ","joints":["1"]}
```

### ok: tool set_restraints fixed at the lowest joints (3 s)

```json
{"set":13,"support":"fixed","joints":["D5","D6","D7","27","28","29","31","33","1","2","3","4","5"]}
```

### ok: tool set_restraints roller (3 s)

```json
{"set":1,"support":"UZ","joints":["5"]}
```

### ok: tool set_restraints at a level (3 s)

```json
{"set":13,"support":"fixed","joints":["D5","D6","D7","27","28","29","31","33","1","2","3","4","5"]}
```

### ok: tool add_load_pattern

```json
{"added":"CPM-TEST"}
```

### ok: tool set_loads (3 s)

```json
{"done":5,"failed":[]}
```

### ok: tool set_member_loads on a frame, along x (3 s)

```json
{"frames":1,"areas":0,"pattern":"CPM-TEST","value":2}
```

### ok: tool set_member_loads on an area, local 3 (3 s)

```json
{"frames":0,"areas":1,"pattern":"CPM-TEST","value":1}
```

### ok: tool set_releases pinned at one end (3 s)

```json
{"frames":1,"type":"pinned","ends":"j"}
```

### ok: tool set_releases fixed again (3 s)

```json
{"frames":1,"type":"fixed","ends":"both"}
```

### ok: tool set_joint_loads (3 s)

```json
{"loaded":1,"pattern":"CPM-TEST"}
```

### ok: tool add_combination

```json
{"added":"CPM-TEST-COMBO","cases":2}
```

### ok: tool select_objects (3 s)

```json
{"selected":2,"failed":[]}
```

### ok: tool query_objects, the selection only

```json
{"count":2,"by_section":{"CPM-R300x600":1,"CPM-S180":1},"objects":[{"name":"1","kind":"column","section":"CPM-R300x600","story":"","length":3,"from":[30,0,0],"to":[30,0,3]},{"name":"1","kind":"floor","section":"CPM-S180","corners":[[30,0,3],[36,0,3],[36,5,3],[30,5,3]]}]}
```

### ok: tool query_joints, the selection only

```json
{"count":0,"joints":[]}
```

### ok: tool select_objects with nothing clears the selection (3 s)

```json
{"selected":0,"failed":[]}
```

### ok: tool query_objects by section

```json
{"count":4,"by_section":{"CPM-R300x600":4},"objects":[{"name":"1","kind":"column","section":"CPM-R300x600","story":"","length":3,"from":[30,0,0],"to":[30,0,3]},{"name":"2","kind":"column","section":"CPM-R300x600","story":"","length":3,"from":[36,0,0],"to":[36,0,3]},{"name":"3","kind":"column","section":"CPM-R300x600","story":"","length":3,"from":[36,5,0],"to":[36,5,3]},{"name":"4","kind":"column","section":"CPM-R300x600","story":"","length":3,"from":[30,5,0],"to":[30,5,3]}]}
```

### ok: tool list_tables

```json
{"count":114,"tables":["Active Degrees of Freedom","Analysis Options","Area Added Mass Assignments","Area Auto Mesh Assignments","Area Edge Constraint Assignments","Area Loads - Uniform","Area Local Axes Assignments 1 - Typical","Area Material Temperatures","Area Rebar Ratio For Creep Analysis Assignments","Area Section Assignments","Area Section Properties","Area Section Property Design Parameters","Area Section Property - Time Dependent","Area Stiffness Modifiers","Auto Wave 3 - Wave Characteristics - General","Bridge Response","Cable Section Definitions","Case - Buckling 1 - General","Case - Buckling 2 - Load Assignments","Case - Modal 1 - General","Case - Modal History 1 - General","Case - Modal History 2 - Load Assignments","Case - Moving Load 1 - Lane Assignments","Case - Moving Load 2 - Lanes Loaded","Case - Moving Load 3 - MultiLane Factors","Case - Response Spectrum 1 - General","Case - Response Spectrum 2 - Load Assignments","Case - Static 1 - Load Assignments","Case - Static 2 - Nonlinear Load Application","Case - Static 4 - Nonlinear Parameters","Combination Definitions","Connectivity - Area","Connectivity - Frame","Constraint Definitions - Body","Constraint Definitions - Diaphragm","Constraint Definitions - Weld","Coordinate Systems","Database Documentation","Database Format Types","Frame Auto Mesh Assignments","Frame Design Procedures","Frame Insertion Point Assignments","Frame Loads - Distributed","Frame Loads - Point","Frame Load Transfer Options","Frame Output Station Assignments","Frame Section Assignments","Frame Section Properties 01 - General","Frame Section Properties 02 - Concrete Column","Frame Section Properties 04 - Auto Select","Frame Section Properties 13 - Time Dependent","Function - Plot Functions","Function - Power Spectral Density - User","Function - Response Spectrum - EuroCode8 2004","Function - Response Spectrum - ASCE 7-16","Function - Response Spectrum - UBC97","Function - Response Spectrum - User","Function - Steady State - User","Function - Time History - Ramp","Function - Time History - User","General Reference Line 01 - General","General Reference Line 02 - Plan Points","General Reference Line 03 - Elevation Points","General Reference Line 04 - Discretized Coordinates","Grid Lines","Groups 1 - Definitions","Groups 2 - Assignments","Hinges Def 01 - Overview","Hinges Def 02 - Noninteracting - Deform Control - General","Hinges Def 03 - Noninteracting - Deform Control - Force-Deform","Hinges Def 04 - Noninteracting - Deform Control - Acceptance","Joint Constraint Assignments","Joint Coordinates","Joint Loads - Force","Joint Pattern Definitions","Joint Restraint Assignments","Lane Centerline Points","Lane Definition Data","Link Frequency Dependent Properties 01 - General","Link Frequency Dependent Properties 02 - Details","Link Property Definitions 01 - General","Link Property Definitions 02 - Linear","Link Property Definitions 04 - Damper","Link Property Definitions 07 - Rubber Isolator","Load Case Definitions","Load Pattern Definitions","Mass Source","Material Properties 01 - General","Material Properties 02 - Basic Mechanical Properties","Material Properties 03a - Steel Data","Material Properties 03b - Concrete Data","Material Properties 03e - Rebar Data","Material Properties 03f - Tendon Data","Material Properties 03j - Coupled Nonlinear Von Mises Data","Material Properties 06 - Damping Parameters","Material Properties 08b - Hysteresis Parameters - Concrete","Material Properties 09 - Acceptance Criteria","Options - Colors - Display","Options - Colors - Output","Preferences - Aluminum Design - AA 2015","Preferences - Cold Formed Design - AISI-16","Preferences - Concrete Design - ACI 318-19","Preferences - Concrete Shell Design - Eurocode 2-2004","Preferences - Dimensional","Preferences - Steel Design - AISC 360-16","Program Control","Project Information","Rebar Sizes","Section Cuts 1 - General","Solid Property Definitions","Tendon Section Definitions","Vehicles 2 - General Vehicles 1 - General","Vehicles 3 - General Vehicles 2 - Loads","Vehicles 4 - Vehicle Classes"]}
```

### ok: tool read_table Active Degrees of Freedom

```json
{"table":"Active Degrees of Freedom","fields":["UX","UY","UZ","RX","RY","RZ"],"row_count":1,"rows":[["Yes","Yes","Yes","Yes","Yes","Yes"]]}
```

### ok: tool add_columns says what to use instead

```json
refused as it should: SAP2000 has no stories. Use add_frames with both ends' x, y and z.
```

### ok: tool add_beams says what to use instead

```json
refused as it should: SAP2000 has no stories. Use add_frames with both ends' x, y and z.
```

### ok: tool add_slabs says what to use instead

```json
refused as it should: SAP2000 has no stories. Use add_areas with each corner's x, y and z.
```

### ok: tool add_walls says what to use instead

```json
refused as it should: SAP2000 has no stories. Use add_areas with each corner's x, y and z.
```

### ok: tool check_drift says what to use instead

```json
refused as it should: SAP2000 has no stories. Use check_displacement (lateral displacement against height), or read_table with "Joint Displacements".
```

### ok: tool check_torsion says what to use instead

```json
refused as it should: SAP2000 has no stories. Compare joint displacements at the corners of a level with joint_displacements.
```

### ok: tool check_story_irregularity says what to use instead

```json
refused as it should: SAP2000 has no stories. Read the masses and stiffnesses with read_table, or compare levels with joint_displacements and base_reactions.
```

### ok: tool set_supports at a named joint (3 s)

```json
{"done":1,"failed":[]}
```

### ok: tool delete_objects (3 s)

```json
{"done":1,"failed":[]}
```

### ok: tool delete_joints (3 s)

```json
{"deleted":["5"],"not_deleted":[]}
```

### ok: tool model_snapshot (2 s)

```json
{"snapshot":"cpm-before-analysis","replaced_an_older_one":false,"frames":71,"areas":13,"has_results":true}
```

### ok: tool save_model (2 s)

```json
{"saved":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test-ef97e9.sdb"}
```

### ok: a spring on joint 49 (for the Viewer's spring results)

```json
10 in X, Y and Z
```

### ok: a linear link between joints 49 and 52 (for the Viewer's link results)

```json
link 1 with CPM-LIN
```

### ok: a section cut through columns C3_Story1 and C4_Story1 (for the Viewer's section cut forces)

```json
CPM-SC by group CPM-CUT, through the API
```

### ok: a nonlinear static case pushed to a displacement, every state saved (for the Viewer's pushover curve)

```json
CPM-PUSH: CPM-EQ22 until joint 49 moves 0.1 in X
```

### ok: a time history function and a linear modal history case (for the Viewer's plot functions)

```json
CPM-MHL: CPM-TH as ground acceleration in X, 20 steps of 0.02 s
```

### ok: a tendon section (for the Viewer's tendon and cable results)

```json
tendon 9 with CPM-TEN of CPM-A416, modelled as loads
```

### ok: the fields of SAP2000's hinge, history, tendon and section cut tables are written down (5 s)

```json
%USERPROFILE%\AppData\Local\CsiProMax\Field test\table-shapes-sap2000.txt
```

### ok: no check passes or fails before SAP2000's analysis has run

```json
{"summary":["modal: not available","displacement: not available","base reactions: not available","design ratios: not available"],"tables_with_data_before_the_analysis":["Active Degrees of Freedom","Analysis Options","Area Added Mass Assignments","Area Auto Mesh Assignments","Area Edge Constraint Assignments","Area Loads - Uniform","Area Local Axes Assignments 1 - Typical","Area Material Temperatures","Area Rebar Ratio For Creep Analysis Assignments","Area Section Assignments","Area Section Properties","Area Section Property Design Parameters","Area Section Property - Time Dependent","Area Stiffness Modifiers","Auto Wave 3 - Wave Characteristics - General","Bridge Response","Cable Section Definitions","Case - Buckling 1 - General","Case - Buckling 2 - Load Assignments","Case - Modal 1 - General","Case - Modal History 1 - General","Case - Modal History 2 - Load Assignments","Case - Moving Load 1 - Lane Assignments","Case - Moving Load 2 - Lanes Loaded","Case - Moving Load 3 - MultiLane Factors","Case - Response Spectrum 1 - General","Case - Response Spectrum 2 - Load Assignments","Case - Static 1 - Load Assignments","Case - Static 2 - Nonlinear Load Application","Case - Static 4 - Nonlinear Parameters","Combination Definitions","Connectivity - Area","Connectivity - Frame","Connectivity - Link","Connectivity - Tendon","Constraint Definitions - Body","Constraint Definitions - Diaphragm","Constraint Definitions - Weld","Coordinate Systems","Database Documentation","Database Format Types","Frame Auto Mesh Assignments","Frame Design Procedures","Frame Insertion Point Assignments","Frame Loads - Distributed","Frame Loads - Point","Frame Load Transfer Options","Frame Output Station Assignments","Frame Section Assignments","Frame Section Properties 01 - General","Frame Section Properties 02 - Concrete Column","Frame Section Properties 04 - Auto Select","Frame Section Properties 13 - Time Dependent","Function - Plot Functions","Function - Power Spectral Density - User","Function - Response Spectrum - EuroCode8 2004","Function - Response Spectrum - ASCE 7-16","Function - Response Spectrum - UBC97","Function - Response Spectrum - User","Function - Steady State - User","Function - Time History - Ramp","Function - Time History - User","General Reference Line 01 - General","General Reference Line 02 - Plan Points","General Reference Line 03 - Elevation Points","General Reference Line 04 - Discretized Coordinates","Grid Lines","Groups 1 - Definitions","Groups 2 - Assignments","Hinges Def 01 - Overview","Hinges Def 02 - Noninteracting - Deform Control - General","Hinges Def 03 - Noninteracting - Deform Control - Force-Deform","Hinges Def 04 - Noninteracting - Deform Control - Acceptance","Joint Constraint Assignments","Joint Coordinates","Joint Loads - Force","Joint Pattern Definitions","Joint Restraint Assignments","Joint Spring Assignments 1 - Uncoupled","Lane Centerline Points","Lane Definition Data","Link Frequency Dependent Properties 01 - General","Link Frequency Dependent Properties 02 - Details","Link Property Assignments","Link Property Definitions 01 - General","Link Property Definitions 02 - Linear","Link Property Definitions 04 - Damper","Link Property Definitions 07 - Rubber Isolator","Load Case Definitions","Load Pattern Definitions","Mass Source","Material Properties 01 - General","Material Properties 02 - Basic Mechanical Properties","Material Properties 03a - Steel Data","Material Properties 03b - Concrete Data","Material Properties 03e - Rebar Data","Material Properties 03f - Tendon Data","Material Properties 03j - Coupled Nonlinear Von Mises Data","Material Properties 06 - Damping Parameters","Material Properties 08b - Hysteresis Parameters - Concrete","Material Properties 09 - Acceptance Criteria","Options - Colors - Display","Options - Colors - Output","Preferences - Aluminum Design - AA 2015","Preferences - Cold Formed Design - AISI-16","Preferences - Concrete Design - ACI 318-19","Preferences - Concrete Shell Design - Eurocode 2-2004","Preferences - Dimensional","Preferences - Steel Design - AISC 360-16","Program Control","Project Information","Rebar Sizes","Section Cuts 1 - General","Solid Property Definitions","Tendon Layout Data 01 - General","Tendon Layout Data 02 - Segments","Tendon Section Assignments","Tendon Section Definitions","Vehicles 2 - General Vehicles 1 - General","Vehicles 3 - General Vehicles 2 - Loads"]}
```

### ok: tool run_analysis (23 s)

```json
{"done":true,"note":"The analysis ran. Read results with read_table."}
```

### ok: tool run_design (29 s)

```json
{"designed":["steel","concrete"],"notes":[],"next":"Read the results with design_ratios."}
```

### ok: tool joint_displacements

```json
{"units":"kN, m","rows":5088,"largest":{"U1":{"value":-0.255937,"joint":"8","case":"Modal","step":"Mode 12"},"U2":{"value":-0.235076,"joint":"9","case":"Modal","step":"Mode 7"},"U3":{"value":-0.13538,"joint":"49","case":"Modal","step":"Mode 10"},"R1":{"value":0.051313,"joint":null,"case":"Modal","step":"Mode 10"},"R2":{"value":-0.083119,"joint":"8","case":"Modal","step":"Mode 12"},"R3":{"value":-0.05929,"joint":"8","case":"Modal","step":"Mode 8"}},"list":[{"joint":"7","case":"Modal","step":"Mode 8","U1":-0.18687,"U2":-0.178425,"U3":-0.000179,"R1":0.03526,"R2":-0.078751,"R3":-0.059289},{"joint":"6","case":"Modal","step":"Mode 8","U1":-0.18687,"U2":0.178425,"U3":0.000179,"R1":-0.03526,"R2":-0.078751,"R3":-0.059289},{"joint":"8","case":"Modal","step":"Mode 12","U1":-0.255937,"U2":0.029106,"U3":0.001442,"R1":-0.008861,"R2":-0.083119,"R3":0.009643},{"joint":"9","case":"Modal","step":"Mode 12","U1":-0.255937,"U2":-0.029106,"U3":-0.001442,"R1":0.008861,"R2":-0.083119,"R3":0.009643},{"joint":"50","case":"Modal","step":"Mode 11","U1":-0.141239,"U2":-0.202367,"U3":-0.004018,"R1":0.031827,"R2":-0.026061,"R3":-0.056396}]}
```

### ok: tool frame_forces (1 s)

```json
{"units":"kN, m","rows":56352,"largest":{"P":{"value":8078.4712,"frame":"B3_CPM-Roof","station":0,"case":"Modal","step":"Mode 9"},"V2":{"value":-7626.8883,"frame":"3","station":0,"case":"Modal","step":"Mode 12"},"V3":{"value":4530.5371,"frame":"C1_Story3","station":0,"case":"Modal","step":"Mode 10"},"T":{"value":-855.7219,"frame":"C1_CPM-Roof","station":0,"case":"Modal","step":"Mode 11"},"M2":{"value":7635.3453,"frame":"C1_Story3","station":0,"case":"Modal","step":"Mode 10"},"M3":{"value":-15479.9367,"frame":"3","station":0,"case":"Modal","step":"Mode 12"}},"by_frame":[{"frame":"3","P":2335.5974,"P_case":"Modal","V2":-7626.8883,"V3":249.027,"V_case":"Modal","M2":481.1973,"M3":-15479.9367,"M_case":"Modal","M_station":0,"T":-824.3924},{"frame":"4","P":-2335.5984,"P_case":"Modal","V2":-7626.8883,"V3":-249.027,"V_case":"Modal","M2":-481.1973,"M3":-15479.9367,"M_case":"Modal","M_station":0,"T":-824.3924},{"frame":"1","P":-1585.3464,"P_case":"Modal","V2":-5197.157,"V3":-409.8127,"V_case":"Modal","M2":-639.2178,"M3":-11632.1462,"M_case":"Modal","M_station":0,"T":-824.3797},{"frame":"2","P":-1585.3464,"P_case":"Modal","V2":-5197.157,"V3":409.8127,"V_case":"Modal","M2":639.2178,"M3":-11632.1462,"M_case":"Modal","M_station":0,"T":-824.3797},{"frame":"B7_Story3","P":3639.2406,"P_case":"Modal","V2":3511.1277,"V3":-11.6106,"V_case":"Modal","M2":29.0265,"M3":-9119.0998,"M_case":"Modal","M_station":5,"T":263.5223}]}
```

### ok: tool base_reactions

```json
{"units":"kN, m","about":[0,0,0],"base_reactions":[{"case":"Modal","step":"Mode 1","FX":1529.8133,"FY":-2319.9367,"FZ":-45.1971,"MX":19335.1492,"MY":10292.9317,"MZ":-8704.2318},{"case":"Modal","step":"Mode 2","FX":4266.7867,"FY":1246.2446,"FZ":481.1091,"MX":-9856.4808,"MY":31863.5891,"MZ":-14698.3489},{"case":"Modal","step":"Mode 3","FX":-5587.1848,"FY":2306.1023,"FZ":3769.4323,"MX":-16007.7676,"MY":-24479.5232,"MZ":68183.0161},{"case":"Modal","step":"Mode 4","FX":-2785.8152,"FY":-8710.6388,"FZ":3927.1623,"MX":85290.2954,"MY":-9239.1947,"MZ":-89218.1299},{"case":"Modal","step":"Mode 5","FX":12314.946,"FY":-3002.9307,"FZ":3763.3914,"MX":-11932.9356,"MY":-27195.1956,"MZ":-47660.5686},{"case":"Modal","step":"Mode 6","FX":9259.6353,"FY":6822.7751,"FZ":8627.3194,"MX":46335.5482,"MY":-23441.1688,"MZ":19440.0921},{"case":"Modal","step":"Mode 7","FX":0,"FY":11591.4815,"FZ":-0.2665,"MX":-34895.7551,"MY":8.7972,"MZ":382518.9007},{"case":"Modal","step":"Mode 8","FX":2530.8158,"FY":-0.0002,"FZ":0.0074,"MX":0.061,"MY":7594.7024,"MZ":54415.1065},{"case":"Modal","step":"Mode 9","FX":-12006.5521,"FY":1140.7719,"FZ":6908.221,"MX":16974.6499,"MY":-43853.1255,"MZ":45696.9114},{"case":"Modal","step":"Mode 10","FX":2422.6239,"FY":6148.0583,"FZ":-3774.6876,"MX":-69462.3244,"MY":-4416.5074,"MZ":23374.7949},{"case":"Modal","step":"Mode 11","FX":4074.4285,"FY":1367.0257,"FZ":2461.5528,"MX":19283.0436,"MY":-8273.6584,"MZ":-63667.088},{"case":"Modal","step":"Mode 12","FX":25648.0906,"FY":0.0001,"FZ":0.0012,"MX":0.0117,"MY":77338.9869,"MZ":-80757.8785},{"case":"Dead","step":"","FX":0,"FY":0,"FZ":3903.9548,"MX":18475.1824,"MY":-30790.74,"MZ":0},{"case":"Live","step":"","FX":0,"FY":0,"FZ":910,"MX":4500,"MY":-6030,"MZ":0},{"case":"CPM-SDL","step":"","FX":0,"FY":0,"FZ":217,"MX":520,"MY":-651,"MZ":0},{"case":"CPM-RSX","step":"Max","FX":2052.2024,"FY":563.3295,"FZ":278.3719,"MX":4544.1063,"MY":15074.3872,"MZ":8813.068},{"case":"CPM-THX","step":"Max","FX":0,"FY":0,"FZ":0,"MX":0,"MY":0,"MZ":0},{"case":"CPM-THX","step":"Min","FX":0,"FY":0,"FZ":0,"MX":0,"MY":0,"MZ":0},{"case":"CPM-NLS","step":"Max","FX":-0.005,"FY":-0.0021,"FZ":5139.7458,"MX":24417.1452,"MY":-39939.6093,"MZ":0.1695},{"case":"CPM-NLS","step":"Min","FX":-0.005,"FY":-0.0021,"FZ":5139.7458,"MX":24417.1452,"MY":-39939.6093,"MZ":0.1695},{"case":"CPM-BUCK","step":"Mode 1","FX":-583.6955,"FY":1775.1355,"FZ":0.5579,"MX":-11988.5052,"MY":-3772.4241,"MZ":3758.089},{"case":"CPM-BUCK","step":"Mode 2","FX":3440.39,"FY":497.7347,"FZ":-2.6579,"MX":-5648.5034,"MY":28380.8458,"MZ":-16370.5037},{"case":"CPM-BUCK","step":"Mode 3","FX":1105.4128,"FY":-4748.1059,"FZ":0.4841,"MX":-1750.4879,"MY":488.0448,"MZ":-12055.1312},{"case":"CPM-TEMP","step":"","FX":0,"FY":0,"FZ":0,"MX":0,"MY":0,"MZ":0},{"case":"CPM-EQ22","step":"","FX":0,"FY":0,"FZ":0,"MX":0,"MY":0,"MZ":0},{"case":"CPM-EQUC","step":"","FX":0,"FY":0,"FZ":0,"MX":0,"MY":0,"MZ":0},{"case":"CPM-W16","step":"","FX":0,"FY":0,"FZ":0,"MX":0,"MY":0,"MZ":0},{"case":"CPM-NOTX","step":"","FX":0,"FY":0,"FZ":0,"MX":0,"MY":0,"MZ":0},{"case":"CPM-LS","step":"","FX":0,"FY":0,"FZ":5465.5367,"MX":25865.2553,"MY":-43107.0359,"MZ":0},{"case":"CPM-RSE","step":"Max","FX":2533.6582,"FY":705.458,"FZ":314.6313,"MX":5705.7061,"MY":18649.851,"MZ":10679.4704},{"case":"CPM-CNV-NL","step":"Max","FX":-0.0022,"FY":-0.0009,"FZ":3903.9548,"MX":18473.3948,"MY":-30776.7016,"MZ":0.1217},{"case":"CPM-CNV-NL","step":"Min","FX":-0.0022,"FY":-0.0009,"FZ":3903.9548,"MX":18473.3948,"MY":-30776.7016,"MZ":0.1217},{"case":"CPM-PTT","step":"","FX":0,"FY":0,"FZ":0,"MX":0,"MY":0,"MZ":0},{"case":"CPM-PTF","step":"","FX":0,"FY":0,"FZ":0,"MX":0,"MY":0,"MZ":0},{"case":"CPM-ASGL","step":"","FX":0,"FY":0,"FZ":0,"MX":0,"MY":0,"MZ":0},{"case":"CPM-MOVE","step":"Max","FX":-0,"FY":-0,"FZ":-0,"MX":-0,"MY":-0,"MZ":-0},{"case":"CPM-MOVE","step":"Min","FX":0,"FY":0,"FZ":0,"MX":0,"MY":0,"MZ":0},{"case":"CPM-TEST","step":"","FX":-11,"FY":-0,"FZ":116,"MX":277.5,"MY":-3801.5,"MZ":25},{"case":"CPM-PUSH","step":"Max","FX":0,"FY":0,"FZ":0,"MX":0,"MY":0,"MZ":0},{"case":"CPM-PUSH","step":"Min","FX":0,"FY":0,"FZ":0,"MX":0,"MY":0,"MZ":0},{"case":"CPM-MHL","step":"Max","FX":383.1209,"FY":12.8852,"FZ":52.2241,"MX":349.92,"MY":2693.8586,"MZ":2342.7293},{"case":"CPM-MHL","step":"Min","FX":-643.6587,"FY":-49.9455,"FZ":-70.7372,"MX":-106.6887,"MY":-4721.6885,"MZ":-1681.4189},{"case":"~TorsionCPM-RSX","step":"","FX":-0,"FY":0,"FZ":0,"MX":-0,"MY":-0,"MZ":-759.9382},{"case":"~TorsionCPM-RSE","step":"","FX":-0,"FY":0,"FZ":-0,"MX":-0,"MY":-0,"MZ":-933.5755},{"case":"CPM-ULS","step":"","FX":2141.7386,"FY":-3247.9114,"FZ":5706.0608,"MX":53662.4642,"MY":-29608.3316,"MZ":-12185.9245},{"case":"CPM-TXT","step":"","FX":0,"FY":0,"FZ":5465.5367,"MX":25865.2553,"MY":-43107.0359,"MZ":0},{"case":"CPM-CMBN","step":"","FX":0,"FY":0,"FZ":4684.7458,"MX":22170.2189,"MY":-36948.888,"MZ":0},{"case":"DConS99","step":"","FX":0,"FY":0,"FZ":5465.5367,"MX":25865.2553,"MY":-43107.0359,"MZ":0},{"case":"CPM-CNV","step":"","FX":-0.0022,"FY":-0.0009,"FZ":3903.9548,"MX":18473.3948,"MY":-30776.7016,"MZ":0.1217},{"case":"CPM-TEST-COMBO","step":"","FX":-17.6,"FY":0,"FZ":4870.3458,"MX":22614.2189,"MY":-43031.288,"MZ":40},{"case":"DSTL1","step":"","FX":0,"FY":0,"FZ":13117.2882,"MX":62076.6128,"MY":-103456.8863,"MZ":0},{"case":"DSTL2","step":"","FX":-17.6,"FY":0,"FZ":12884.9899,"MX":60852.5252,"MY":-104407.7311,"MZ":40},{"case":"DSTL3","step":"","FX":-11,"FY":0,"FZ":12269.3899,"MX":57986.0252,"MY":-98508.8311,"MZ":25},{"case":"DSTL4","step":"","FX":-11,"FY":0,"FZ":12269.3899,"MX":57986.0252,"MY":-98508.8311,"MZ":25},{"case":"DSTL5","step":"","FX":0,"FY":0,"FZ":8432.5424,"MX":39906.3939,"MY":-66507.9983,"MZ":0},{"case":"DSTL6","step":"","FX":0,"FY":0,"FZ":8432.5424,"MX":39906.3939,"MY":-66507.9983,"MZ":0},{"case":"DSTL7","step":"","FX":-11,"FY":0,"FZ":13206.339,"MX":62420.069,"MY":-105898.6087,"MZ":25},{"case":"DSTL8","step":"","FX":-11,"FY":0,"FZ":13206.339,"MX":62420.069,"MY":-105898.6087,"MZ":25},{"case":"DSTL9","step":"","FX":-11,"FY":0,"FZ":13206.339,"MX":62420.069,"MY":-105898.6087,"MZ":25},{"case":"DSTL10","step":"","FX":-11,"FY":0,"FZ":13206.339,"MX":62420.069,"MY":-105898.6087,"MZ":25},{"case":"DSTL11","step":"","FX":0,"FY":0,"FZ":7495.5932,"MX":35472.3502,"MY":-59118.2207,"MZ":0},{"case":"DSTL12","step":"","FX":0,"FY":0,"FZ":7495.5932,"MX":35472.3502,"MY":-59118.2207,"MZ":0},{"case":"DSTL13","step":"","FX":0,"FY":0,"FZ":7495.5932,"MX":35472.3502,"MY":-59118.2207,"MZ":0},{"case":"DSTL14","step":"","FX":0,"FY":0,"FZ":7495.5932,"MX":35472.3502,"MY":-59118.2207,"MZ":0},{"case":"DSTL15","step":"Max","FX":2041.2024,"FY":563.3295,"FZ":13484.7109,"MX":66964.1754,"MY":-90824.2215,"MZ":8838.068},{"case":"DSTL15","step":"Min","FX":-2063.2024,"FY":-563.3295,"FZ":12927.9671,"MX":57875.9627,"MY":-120972.9959,"MZ":-8788.068},{"case":"DSTL16","step":"Max","FX":2522.6582,"FY":705.458,"FZ":13520.9703,"MX":68125.7751,"MY":-87248.7577,"MZ":10704.4704},{"case":"DSTL16","step":"Min","FX":-2544.6582,"FY":-705.458,"FZ":12891.7078,"MX":56714.363,"MY":-124548.4597,"MZ":-10654.4704},{"case":"DSTL17","step":"Max","FX":2052.2024,"FY":563.3295,"FZ":7773.9651,"MX":40016.4565,"MY":-44043.8335,"MZ":8813.068},{"case":"DSTL17","step":"Min","FX":-2052.2024,"FY":-563.3295,"FZ":7217.2213,"MX":30928.2438,"MY":-74192.6079,"MZ":-8813.068},{"case":"DSTL18","step":"Max","FX":2533.6582,"FY":705.458,"FZ":7810.2245,"MX":41178.0562,"MY":-40468.3697,"MZ":10679.4704},{"case":"DSTL18","step":"Min","FX":-2533.6582,"FY":-705.458,"FZ":7180.962,"MX":29766.6441,"MY":-77768.0718,"MZ":-10679.4704},{"case":"DSTL19","step":"","FX":0,"FY":0,"FZ":9586.4916,"MX":44860.4377,"MY":-74548.7759,"MZ":0},{"case":"DSTL20","step":"","FX":-11,"FY":0,"FZ":10612.4916,"MX":49637.9377,"MY":-84380.2759,"MZ":25},{"case":"DCON1","step":"","FX":0,"FY":0,"FZ":13421.0882,"MX":62804.6128,"MY":-104368.2863,"MZ":0},{"case":"DCON2","step":"","FX":-17.6,"FY":0,"FZ":13145.3899,"MX":61476.5252,"MY":-105188.9311,"MZ":40},{"case":"DCON3","step":"","FX":-11,"FY":0,"FZ":12529.7899,"MX":58610.0252,"MY":-99290.0311,"MZ":25},{"case":"DCON4","step":"","FX":-11,"FY":0,"FZ":12529.7899,"MX":58610.0252,"MY":-99290.0311,"MZ":25},{"case":"DCON5","step":"","FX":0,"FY":0,"FZ":8627.8424,"MX":40374.3939,"MY":-67093.8983,"MZ":0},{"case":"DCON6","step":"","FX":0,"FY":0,"FZ":8627.8424,"MX":40374.3939,"MY":-67093.8983,"MZ":0},{"case":"DCON7","step":"","FX":-11,"FY":0,"FZ":13488.439,"MX":63096.069,"MY":-106744.9087,"MZ":25},{"case":"DCON8","step":"","FX":-11,"FY":0,"FZ":13488.439,"MX":63096.069,"MY":-106744.9087,"MZ":25},{"case":"DCON9","step":"","FX":-11,"FY":0,"FZ":13488.439,"MX":63096.069,"MY":-106744.9087,"MZ":25},{"case":"DCON10","step":"","FX":-11,"FY":0,"FZ":13488.439,"MX":63096.069,"MY":-106744.9087,"MZ":25},{"case":"DCON11","step":"","FX":0,"FY":0,"FZ":7669.1932,"MX":35888.3502,"MY":-59639.0207,"MZ":0},{"case":"DCON12","step":"","FX":0,"FY":0,"FZ":7669.1932,"MX":35888.3502,"MY":-59639.0207,"MZ":0},{"case":"DCON13","step":"","FX":0,"FY":0,"FZ":7669.1932,"MX":35888.3502,"MY":-59639.0207,"MZ":0},{"case":"DCON14","step":"","FX":0,"FY":0,"FZ":7669.1932,"MX":35888.3502,"MY":-59639.0207,"MZ":0},{"case":"DCON15","step":"Max","FX":2041.2024,"FY":563.3295,"FZ":13766.8109,"MX":67640.1754,"MY":-91670.5215,"MZ":8838.068},{"case":"DCON15","step":"Min","FX":-2063.2024,"FY":-563.3295,"FZ":13210.0671,"MX":58551.9627,"MY":-121819.2959,"MZ":-8788.068},{"case":"DCON16","step":"Max","FX":2522.6582,"FY":705.458,"FZ":13803.0703,"MX":68801.7751,"MY":-88095.0577,"MZ":10704.4704},{"case":"DCON16","step":"Min","FX":-2544.6582,"FY":-705.458,"FZ":13173.8078,"MX":57390.363,"MY":-125394.7597,"MZ":-10654.4704},{"case":"DCON17","step":"Max","FX":2052.2024,"FY":563.3295,"FZ":7947.5651,"MX":40432.4565,"MY":-44564.6335,"MZ":8813.068},{"case":"DCON17","step":"Min","FX":-2052.2024,"FY":-563.3295,"FZ":7390.8213,"MX":31344.2438,"MY":-74713.4079,"MZ":-8813.068},{"case":"DCON18","step":"Max","FX":2533.6582,"FY":705.458,"FZ":7983.8245,"MX":41594.0562,"MY":-40989.1697,"MZ":10679.4704},{"case":"DCON18","step":"Min","FX":-2533.6582,"FY":-705.458,"FZ":7354.562,"MX":30182.6441,"MY":-78288.8718,"MZ":-10679.4704}],"joint_reactions":[{"joint":"D5","case":"Modal","F1":641.9413,"F2":-522.3667,"F3":-562.2565,"M1":1087.2248,"M2":1371.1413,"M3":102.7837},{"joint":"D5","case":"Modal","F1":437.6874,"F2":98.2253,"F3":1813.7843,"M1":-241.1152,"M2":935.6717,"M3":-24.3699},{"joint":"D5","case":"Modal","F1":-611.2683,"F2":-326.1599,"F3":3287.3401,"M1":525.6473,"M2":-1071.3757,"M3":43.6565},{"joint":"D5","case":"Modal","F1":-133.8159,"F2":202.3954,"F3":160.4608,"M1":-148.4202,"M2":-476.8024,"M3":-8.8159},{"joint":"D5","case":"Modal","F1":2545.5939,"F2":-906.9912,"F3":3957.0379,"M1":1618.4135,"M2":4308.1243,"M3":130.4251},{"joint":"D5","case":"Modal","F1":1004.3921,"F2":192.3512,"F3":-1458.3653,"M1":-526.8328,"M2":1585.4894,"M3":-50.4052},{"joint":"D5","case":"Modal","F1":-0,"F2":-0,"F3":-0,"M1":0,"M2":-0,"M3":-0},{"joint":"D5","case":"Modal","F1":-0,"F2":-0,"F3":-0.0011,"M1":0,"M2":-0,"M3":-0},{"joint":"D5","case":"Modal","F1":-2156.9047,"F2":417.21,"F3":3981.6325,"M1":-661.024,"M2":-3210.6227,"M3":-44.3706},{"joint":"D5","case":"Modal","F1":-226.8851,"F2":630.9484,"F3":2682.5115,"M1":-1125.6068,"M2":-407.3898,"M3":-83.4223},{"joint":"D5","case":"Modal","F1":-212.9127,"F2":1093.1937,"F3":2259.3634,"M1":-1825.8495,"M2":-513.1775,"M3":-140.4004},{"joint":"D5","case":"Modal","F1":-0,"F2":-0,"F3":-0.0003,"M1":0,"M2":-0,"M3":-0},{"joint":"D5","case":"Dead","F1":7.2171,"F2":-2.3663,"F3":919.9403,"M1":0.9964,"M2":11.9249,"M3":-0.3039},{"joint":"D5","case":"Live","F1":2.234,"F2":-0.7225,"F3":209.4069,"M1":0.4665,"M2":3.307,"M3":-0.0676},{"joint":"D5","case":"CPM-SDL","F1":1.0093,"F2":-0.6779,"F3":139.5378,"M1":0.3189,"M2":1.7953,"M3":-0.0606},{"joint":"D5","case":"CPM-RSX","F1":287.4285,"F2":113.7556,"F3":770.9951,"M1":234.3245,"M2":615.0855,"M3":22.1398},{"joint":"D5","case":"CPM-NLS","F1":9.7712,"F2":-3.2274,"F3":1209.4451,"M1":1.4053,"M2":16.0874,"M3":-0.4071},{"joint":"D5","case":"CPM-NLS","F1":9.7712,"F2":-3.2274,"F3":1209.4451,"M1":1.4053,"M2":16.0874,"M3":-0.4071},{"joint":"D5","case":"CPM-BUCK","F1":-419.9252,"F2":414.5046,"F3":211.0404,"M1":-879.4354,"M2":-940.25,"M3":-84.7069},{"joint":"D5","case":"CPM-BUCK","F1":351.5439,"F2":47.3485,"F3":1044.47,"M1":-133.0576,"M2":829.6398,"M3":-14.8281},{"joint":"D5","case":"CPM-BUCK","F1":862.2147,"F2":-863.4729,"F3":590.8295,"M1":1394.3633,"M2":1408.0904,"M3":94.7288},{"joint":"D5","case":"CPM-LS","F1":10.1039,"F2":-3.3129,"F3":1287.9164,"M1":1.3949,"M2":16.6949,"M3":-0.4254},{"joint":"D5","case":"CPM-RSE","F1":360.6113,"F2":146.4557,"F3":943.5021,"M1":301.7522,"M2":772.3149,"M3":28.5042},{"joint":"D5","case":"CPM-CNV-NL","F1":7.2138,"F2":-2.3823,"F3":920.4096,"M1":0.9838,"M2":11.9968,"M3":-0.3088},{"joint":"D5","case":"CPM-CNV-NL","F1":7.2138,"F2":-2.3823,"F3":920.4096,"M1":0.9838,"M2":11.9968,"M3":-0.3088},{"joint":"D5","case":"CPM-MOVE","F1":2.6738,"F2":0.2702,"F3":388.8357,"M1":0.9136,"M2":4.5658,"M3":0.0009},{"joint":"D5","case":"CPM-MOVE","F1":-0.2471,"F2":-1.8126,"F3":0,"M1":-0.2676,"M2":-0.1335,"M3":-0.149},{"joint":"D5","case":"CPM-MHL","F1":54.0472,"F2":15.4973,"F3":107.5377,"M1":19.9435,"M2":114.2554,"M3":1.7708},{"joint":"D5","case":"CPM-MHL","F1":-91.5142,"F2":-10.7299,"F3":-218.8972,"M1":-27.0004,"M2":-195.6663,"M3":-2.3244},{"joint":"D5","case":"~TorsionCPM-RSX","F1":-10.9742,"F2":16.0454,"F3":3.8059,"M1":-31.3946,"M2":-25.7977,"M3":-2.9292},{"joint":"D5","case":"~TorsionCPM-RSE","F1":-13.4792,"F2":19.7197,"F3":4.6875,"M1":-38.5873,"M2":-31.7003,"M3":-3.6007},{"joint":"D5","case":"CPM-ULS","F1":910.2347,"F2":-735.5753,"F3":696.1102,"M1":1523.9561,"M2":1938.806,"M3":143.3869},{"joint":"D5","case":"CPM-TXT","F1":10.1039,"F2":-3.3129,"F3":1287.9164,"M1":1.3949,"M2":16.6949,"M3":-0.4254},{"joint":"D5","case":"CPM-CMBN","F1":8.6605,"F2":-2.8396,"F3":1103.9283,"M1":1.1957,"M2":14.3099,"M3":-0.3647},{"joint":"D5","case":"DConS99","F1":10.1039,"F2":-3.3129,"F3":1287.9164,"M1":1.3949,"M2":16.6949,"M3":-0.4254},{"joint":"D5","case":"CPM-CNV","F1":7.2138,"F2":-2.3823,"F3":920.4096,"M1":0.9838,"M2":11.9968,"M3":-0.3088},{"joint":"D5","case":"CPM-TEST-COMBO","F1":8.6605,"F2":-2.8396,"F3":1103.9283,"M1":1.1957,"M2":14.3099,"M3":-0.3647},{"joint":"D5","case":"DSTL1","F1":24.2494,"F2":-7.9509,"F3":3090.9993,"M1":3.3479,"M2":40.0677,"M3":-1.0211},{"joint":"D5","case":"DSTL2","F1":24.3596,"F2":-7.9711,"F3":2984.479,"M1":3.616,"M2":39.6349,"M3":-0.9833},{"joint":"D5","case":"DSTL3","F1":23.0192,"F2":-7.5376,"F3":2858.8349,"M1":3.3361,"M2":37.6507,"M3":-0.9428},{"joint":"D5","case":"DSTL4","F1":23.0192,"F2":-7.5376,"F3":2858.8349,"M1":3.3361,"M2":37.6507,"M3":-0.9428},{"joint":"D5","case":"DSTL5","F1":15.5889,"F2":-5.1113,"F3":1987.071,"M1":2.1522,"M2":25.7578,"M3":-0.6564},{"joint":"D5","case":"DSTL6","F1":15.5889,"F2":-5.1113,"F3":1987.071,"M1":2.1522,"M2":25.7578,"M3":-0.6564},{"joint":"D5","case":"DSTL7","F1":24.7513,"F2":-8.1055,"F3":3079.6205,"M1":3.5752,"M2":40.5127,"M3":-1.0157},{"joint":"D5","case":"DSTL8","F1":24.7513,"F2":-8.1055,"F3":3079.6205,"M1":3.5752,"M2":40.5127,"M3":-1.0157},{"joint":"D5","case":"DSTL9","F1":24.7513,"F2":-8.1055,"F3":3079.6205,"M1":3.5752,"M2":40.5127,"M3":-1.0157},{"joint":"D5","case":"DSTL10","F1":24.7513,"F2":-8.1055,"F3":3079.6205,"M1":3.5752,"M2":40.5127,"M3":-1.0157},{"joint":"D5","case":"DSTL11","F1":13.8568,"F2":-4.5433,"F3":1766.2853,"M1":1.9131,"M2":22.8958,"M3":-0.5835},{"joint":"D5","case":"DSTL12","F1":13.8568,"F2":-4.5433,"F3":1766.2853,"M1":1.9131,"M2":22.8958,"M3":-0.5835},{"joint":"D5","case":"DSTL13","F1":13.8568,"F2":-4.5433,"F3":1766.2853,"M1":1.9131,"M2":22.8958,"M3":-0.5835},{"joint":"D5","case":"DSTL14","F1":13.8568,"F2":-4.5433,"F3":1766.2853,"M1":1.9131,"M2":22.8958,"M3":-0.5835},{"joint":"D5","case":"DSTL15","F1":312.1798,"F2":105.6501,"F3":3850.6157,"M1":237.8997,"M2":655.5982,"M3":21.1241},{"joint":"D5","case":"DSTL15","F1":-262.6772,"F2":-121.8611,"F3":2308.6254,"M1":-230.7493,"M2":-574.5728,"M3":-23.1555},{"joint":"D5","case":"DSTL16","F1":385.3626,"F2":138.3502,"F3":4023.1226,"M1":305.3274,"M2":812.8276,"M3":27.4885},{"joint":"D5","case":"DSTL16","F1":-335.86,"F2":-154.5611,"F3":2136.1185,"M1":-298.1769,"M2":-731.8022,"M3":-29.5198},{"joint":"D5","case":"DSTL17","F1":301.2852,"F2":109.2122,"F3":2537.2804,"M1":236.2376,"M2":637.9814,"M3":21.5563},{"joint":"D5","case":"DSTL17","F1":-273.5717,"F2":-118.2989,"F3":995.2902,"M1":-232.4114,"M2":-592.1897,"M3":-22.7233},{"joint":"D5","case":"DSTL18","F1":374.4681,"F2":141.9123,"F3":2709.7874,"M1":303.6652,"M2":795.2107,"M3":27.9207},{"joint":"D5","case":"DSTL18","F1":-346.7545,"F2":-150.999,"F3":822.7832,"M1":-299.8391,"M2":-749.419,"M3":-29.0876},{"joint":"D5","case":"DSTL19","F1":18.3302,"F2":-6.3571,"F3":2347.3944,"M1":2.7102,"M2":30.4151,"M3":-0.7899},{"joint":"D5","case":"DSTL20","F1":20.5643,"F2":-7.0796,"F3":2556.8013,"M1":3.1767,"M2":33.722,"M3":-0.8575},{"joint":"D5","case":"DCON1","F1":25.6623,"F2":-8.8999,"F3":3286.3522,"M1":3.7943,"M2":42.5811,"M3":-1.1059},{"joint":"D5","case":"DCON2","F1":25.5707,"F2":-8.7846,"F3":3151.9244,"M1":3.9986,"M2":41.7892,"M3":-1.056},{"joint":"D5","case":"DCON3","F1":24.2303,"F2":-8.351,"F3":3026.2802,"M1":3.7187,"M2":39.805,"M3":-1.0155},{"joint":"D5","case":"DCON4","F1":24.2303,"F2":-8.351,"F3":3026.2802,"M1":3.7187,"M2":39.805,"M3":-1.0155},{"joint":"D5","case":"DCON5","F1":16.4972,"F2":-5.7214,"F3":2112.655,"M1":2.4392,"M2":27.3736,"M3":-0.7109},{"joint":"D5","case":"DCON6","F1":16.4972,"F2":-5.7214,"F3":2112.655,"M1":2.4392,"M2":27.3736,"M3":-0.7109},{"joint":"D5","case":"DCON7","F1":26.0633,"F2":-8.9867,"F3":3261.0196,"M1":3.9898,"M2":42.8465,"M3":-1.0945},{"joint":"D5","case":"DCON8","F1":26.0633,"F2":-8.9867,"F3":3261.0196,"M1":3.9898,"M2":42.8465,"M3":-1.0945},{"joint":"D5","case":"DCON9","F1":26.0633,"F2":-8.9867,"F3":3261.0196,"M1":3.9898,"M2":42.8465,"M3":-1.0945},{"joint":"D5","case":"DCON10","F1":26.0633,"F2":-8.9867,"F3":3261.0196,"M1":3.9898,"M2":42.8465,"M3":-1.0945},{"joint":"D5","case":"DCON11","F1":14.6642,"F2":-5.0857,"F3":1877.9155,"M1":2.1682,"M2":24.332,"M3":-0.6319},{"joint":"D5","case":"DCON12","F1":14.6642,"F2":-5.0857,"F3":1877.9155,"M1":2.1682,"M2":24.332,"M3":-0.6319},{"joint":"D5","case":"DCON13","F1":14.6642,"F2":-5.0857,"F3":1877.9155,"M1":2.1682,"M2":24.332,"M3":-0.6319},{"joint":"D5","case":"DCON14","F1":14.6642,"F2":-5.0857,"F3":1877.9155,"M1":2.1682,"M2":24.332,"M3":-0.6319},{"joint":"D5","case":"DCON15","F1":313.4918,"F2":104.7689,"F3":4032.0148,"M1":238.3143,"M2":657.932,"M3":21.0453},{"joint":"D5","case":"DCON15","F1":-261.3651,"F2":-122.7423,"F3":2490.0245,"M1":-230.3348,"M2":-572.239,"M3":-23.2343},{"joint":"D5","case":"DCON16","F1":386.6746,"F2":137.4689,"F3":4204.5217,"M1":305.7419,"M2":815.1614,"M3":27.4097},{"joint":"D5","case":"DCON16","F1":-334.5479,"F2":-155.4424,"F3":2317.5176,"M1":-297.7624,"M2":-729.4684,"M3":-29.5986},{"joint":"D5","case":"DCON17","F1":302.0926,"F2":108.6699,"F3":2648.9106,"M1":236.4927,"M2":639.4176,"M3":21.5079},{"joint":"D5","case":"DCON17","F1":-272.7643,"F2":-118.8413,"F3":1106.9204,"M1":-232.1564,"M2":-590.7535,"M3":-22.7717},{"joint":"D5","case":"DCON18","F1":375.2755,"F2":141.37,"F3":2821.4176,"M1":303.9203,"M2":796.6469,"M3":27.8722},{"joint":"D5","case":"DCON18","F1":-345.9471,"F2":-151.5413,"F3":934.4134,"M1":-299.584,"M2":-747.9828,"M3":-29.1361},{"joint":"D7","case":"Modal","F1":254.3718,"F2":-631.3338,"F3":208.1401,"M1":1199.3702,"M2":516.127,"M3":102.7837},{"joint":"D7","case":"Modal","F1":569.5108,"F2":128.8629,"F3":973.5984,"M1":-272.6465,"M2":1179.4902,"M3":-24.3699},{"joint":"D7","case":"Modal","F1":-727.1477,"F2":-331.6241,"F3":860.4113,"M1":531.271,"M2":-1384.3769,"M3":43.6565},{"joint":"D7","case":"Modal","F1":-343.7946,"F2":131.2463,"F3":1250.1363,"M1":-75.1959,"M2":-653.7815,"M3":-8.8159},{"joint":"D7","case":"Modal","F1":1759.204,"F2":-993.6232,"F3":327.8615,"M1":1707.5722,"M2":2919.9884,"M3":130.4251},{"joint":"D7","case":"Modal","F1":1262.3884,...
```

### ok: tool modal_results

```json
{"modes":[{"case":"Modal","mode":1,"period":0.4556,"frequency":2.195,"UX":0.0948,"UY":0.3655,"UZ":0.0002,"RZ":0.287,"sum_UX":0.0948,"sum_UY":0.3655,"sum_UZ":0.0002},{"case":"Modal","mode":2,"period":0.405,"frequency":2.4692,"UX":0.7065,"UY":0.0686,"UZ":0.0115,"RZ":0.0268,"sum_UX":0.8013,"sum_UY":0.4341,"sum_UZ":0.0117},{"case":"Modal","mode":3,"period":0.2338,"frequency":4.278,"UX":0.0721,"UY":0.0315,"UZ":0.0784,"RZ":0.0623,"sum_UX":0.8734,"sum_UY":0.4656,"sum_UZ":0.0901},{"case":"Modal","mode":4,"period":0.2028,"frequency":4.9319,"UX":0.0041,"UY":0.2237,"UZ":0.0482,"RZ":0.0389,"sum_UX":0.8775,"sum_UY":0.6892,"sum_UZ":0.1383},{"case":"Modal","mode":5,"period":0.1446,"frequency":6.9177,"UX":0.0052,"UY":0.0022,"UZ":0.0114,"RZ":0,"sum_UX":0.8827,"sum_UY":0.6914,"sum_UZ":0.1497},{"case":"Modal","mode":6,"period":0.1229,"frequency":8.136,"UX":0.0001,"UY":0.0148,"UZ":0.0314,"RZ":0.0006,"sum_UX":0.8828,"sum_UY":0.7062,"sum_UZ":0.1811},{"case":"Modal","mode":7,"period":0.1204,"frequency":8.308,"UX":0,"UY":0.0487,"UZ":0,"RZ":0.4688,"sum_UX":0.8828,"sum_UY":0.7549,"sum_UZ":0.1811},{"case":"Modal","mode":8,"period":0.1032,"frequency":9.6897,"UX":0.0015,"UY":0,"UZ":0,"RZ":0.0133,"sum_UX":0.8844,"sum_UY":0.7549,"sum_UZ":0.1811},{"case":"Modal","mode":9,"period":0.102,"frequency":9.8031,"UX":0.0108,"UY":0,"UZ":0.0096,"RZ":0.0013,"sum_UX":0.8951,"sum_UY":0.7549,"sum_UZ":0.1907},{"case":"Modal","mode":10,"period":0.0893,"frequency":11.2038,"UX":0.0005,"UY":0.0017,"UZ":0.0017,"RZ":0.0002,"sum_UX":0.8956,"sum_UY":0.7566,"sum_UZ":0.1924},{"case":"Modal","mode":11,"period":0.0885,"frequency":11.3044,"UX":0.0014,"UY":0.0006,"UZ":0.0007,"RZ":0.0044,"sum_UX":0.897,"sum_UY":0.7572,"sum_UZ":0.1931},{"case":"Modal","mode":12,"period":0.0804,"frequency":12.4391,"UX":0.0577,"UY":0,"UZ":0,"RZ":0.0017,"sum_UX":0.9547,"sum_UY":0.7572,"sum_UZ":0.1931}],"first_period":0.4556,"mass_ux":0.9547,"mass_uy":0.7572,"target":0.9,"passes":false,"note":"The modes reach 95% in UX and 76% in UY, under 90%: add modes to the modal case (Define > Load Cases > MODAL)."}
```

### ok: tool check_displacement

```json
{"units":"kN, m","height":12.7,"lateral":{"largest":0.255937,"direction":"UX","joint":"8","case":"Modal","allowed":0.0254,"limit":"H/500","passes":false,"ratio":10.076},"vertical":{"largest":-0.13538,"joint":"49","case":"Modal","allowed":0.02,"passes":false,"joints_over":["D23","D25","40","41","49","52",null]},"note":"Displacements are SAP2000's, from its analysis; vertical displacement here is the joint's own, not relative to the member ends."}
```

### ok: tool design_ratios

```json
{"steel":{"members":4,"max_ratio":0,"at":"5","combination":"DSTL2","over_1":[],"with_errors":["5: Lb/ry > 0.095*E/(Ry*Fy) (ANSI/AISC 341-16 E3.4b, D1.2b); Section is not seismically compact for highly ductile members (AISC 341-16 Table D1.1)","6: Lb/ry > 0.095*E/(Ry*Fy) (ANSI/AISC 341-16 E3.4b, D1.2b)","7: Lb/ry > 0.095*E/(Ry*Fy) (ANSI/AISC 341-16 E3.4b, D1.2b)","8: Lb/ry > 0.095*E/(Ry*Fy) (ANSI/AISC 341-16 E3.4b, D1.2b)"],"list":[{"frame":"5","ratio":0,"governs":"other","combination":"DSTL2"},{"frame":"6","ratio":0,"governs":"other","combination":"DSTL2"},{"frame":"7","ratio":0,"governs":"other","combination":"DSTL16"},{"frame":"8","ratio":0,"governs":"other","combination":"DSTL2"}]},"units":"kN, m"}
```

### ok: tool check_report

```json
{"program":"SAP2000","model":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test-ef97e9.sdb","units":"kN, m","analysis_run":true,"summary":["modal: fail","displacement: fail","base reactions: reported","design ratios: reported"],"checks":{"modal":{"modes":[{"case":"Modal","mode":1,"period":0.4556,"frequency":2.195,"UX":0.0948,"UY":0.3655,"UZ":0.0002,"RZ":0.287,"sum_UX":0.0948,"sum_UY":0.3655,"sum_UZ":0.0002},{"case":"Modal","mode":2,"period":0.405,"frequency":2.4692,"UX":0.7065,"UY":0.0686,"UZ":0.0115,"RZ":0.0268,"sum_UX":0.8013,"sum_UY":0.4341,"sum_UZ":0.0117},{"case":"Modal","mode":3,"period":0.2338,"frequency":4.278,"UX":0.0721,"UY":0.0315,"UZ":0.0784,"RZ":0.0623,"sum_UX":0.8734,"sum_UY":0.4656,"sum_UZ":0.0901},{"case":"Modal","mode":4,"period":0.2028,"frequency":4.9319,"UX":0.0041,"UY":0.2237,"UZ":0.0482,"RZ":0.0389,"sum_UX":0.8775,"sum_UY":0.6892,"sum_UZ":0.1383},{"case":"Modal","mode":5,"period":0.1446,"frequency":6.9177,"UX":0.0052,"UY":0.0022,"UZ":0.0114,"RZ":0,"sum_UX":0.8827,"sum_UY":0.6914,"sum_UZ":0.1497},{"case":"Modal","mode":6,"period":0.1229,"frequency":8.136,"UX":0.0001,"UY":0.0148,"UZ":0.0314,"RZ":0.0006,"sum_UX":0.8828,"sum_UY":0.7062,"sum_UZ":0.1811},{"case":"Modal","mode":7,"period":0.1204,"frequency":8.308,"UX":0,"UY":0.0487,"UZ":0,"RZ":0.4688,"sum_UX":0.8828,"sum_UY":0.7549,"sum_UZ":0.1811},{"case":"Modal","mode":8,"period":0.1032,"frequency":9.6897,"UX":0.0015,"UY":0,"UZ":0,"RZ":0.0133,"sum_UX":0.8844,"sum_UY":0.7549,"sum_UZ":0.1811},{"case":"Modal","mode":9,"period":0.102,"frequency":9.8031,"UX":0.0108,"UY":0,"UZ":0.0096,"RZ":0.0013,"sum_UX":0.8951,"sum_UY":0.7549,"sum_UZ":0.1907},{"case":"Modal","mode":10,"period":0.0893,"frequency":11.2038,"UX":0.0005,"UY":0.0017,"UZ":0.0017,"RZ":0.0002,"sum_UX":0.8956,"sum_UY":0.7566,"sum_UZ":0.1924},{"case":"Modal","mode":11,"period":0.0885,"frequency":11.3044,"UX":0.0014,"UY":0.0006,"UZ":0.0007,"RZ":0.0044,"sum_UX":0.897,"sum_UY":0.7572,"sum_UZ":0.1931},{"case":"Modal","mode":12,"period":0.0804,"frequency":12.4391,"UX":0.0577,"UY":0,"UZ":0,"RZ":0.0017,"sum_UX":0.9547,"sum_UY":0.7572,"sum_UZ":0.1931}],"first_period":0.4556,"mass_ux":0.9547,"mass_uy":0.7572,"target":0.9,"passes":false,"note":"The modes reach 95% in UX and 76% in UY, under 90%: add modes to the modal case (Define > Load Cases > MODAL).","status":"fail"},"displacement":{"units":"kN, m","height":12.7,"lateral":{"largest":0.255937,"direction":"UX","joint":"8","case":"Modal","allowed":0.0254,"limit":"H/500","passes":false,"ratio":10.076},"vertical":{"largest":-0.13538,"joint":"49","case":"Modal"},"note":"Displacements are SAP2000's, from its analysis; vertical displacement here is the joint's own, not relative to the member ends.","status":"fail"},"base_reactions":{"units":"kN, m","about":[0,0,0],"base_reactions":[{"case":"Modal","step":"Mode 1","FX":1529.8133,"FY":-2319.9367,"FZ":-45.1971,"MX":19335.1492,"MY":10292.9317,"MZ":-8704.2318},{"case":"Modal","step":"Mode 2","FX":4266.7867,"FY":1246.2446,"FZ":481.1091,"MX":-9856.4808,"MY":31863.5891,"MZ":-14698.3489},{"case":"Modal","step":"Mode 3","FX":-5587.1848,"FY":2306.1023,"FZ":3769.4323,"MX":-16007.7676,"MY":-24479.5232,"MZ":68183.0161},{"case":"Modal","step":"Mode 4","FX":-2785.8152,"FY":-8710.6388,"FZ":3927.1623,"MX":85290.2954,"MY":-9239.1947,"MZ":-89218.1299},{"case":"Modal","step":"Mode 5","FX":12314.946,"FY":-3002.9307,"FZ":3763.3914,"MX":-11932.9356,"MY":-27195.1956,"MZ":-47660.5686},{"case":"Modal","step":"Mode 6","FX":9259.6353,"FY":6822.7751,"FZ":8627.3194,"MX":46335.5482,"MY":-23441.1688,"MZ":19440.0921},{"case":"Modal","step":"Mode 7","FX":0,"FY":11591.4815,"FZ":-0.2665,"MX":-34895.7551,"MY":8.7972,"MZ":382518.9007},{"case":"Modal","step":"Mode 8","FX":2530.8158,"FY":-0.0002,"FZ":0.0074,"MX":0.061,"MY":7594.7024,"MZ":54415.1065},{"case":"Modal","step":"Mode 9","FX":-12006.5521,"FY":1140.7719,"FZ":6908.221,"MX":16974.6499,"MY":-43853.1255,"MZ":45696.9114},{"case":"Modal","step":"Mode 10","FX":2422.6239,"FY":6148.0583,"FZ":-3774.6876,"MX":-69462.3244,"MY":-4416.5074,"MZ":23374.7949},{"case":"Modal","step":"Mode 11","FX":4074.4285,"FY":1367.0257,"FZ":2461.5528,"MX":19283.0436,"MY":-8273.6584,"MZ":-63667.088},{"case":"Modal","step":"Mode 12","FX":25648.0906,"FY":0.0001,"FZ":0.0012,"MX":0.0117,"MY":77338.9869,"MZ":-80757.8785},{"case":"Dead","step":"","FX":0,"FY":0,"FZ":3903.9548,"MX":18475.1824,"MY":-30790.74,"MZ":0},{"case":"Live","step":"","FX":0,"FY":0,"FZ":910,"MX":4500,"MY":-6030,"MZ":0},{"case":"CPM-SDL","step":"","FX":0,"FY":0,"FZ":217,"MX":520,"MY":-651,"MZ":0},{"case":"CPM-RSX","step":"Max","FX":2052.2024,"FY":563.3295,"FZ":278.3719,"MX":4544.1063,"MY":15074.3872,"MZ":8813.068},{"case":"CPM-THX","step":"Max","FX":0,"FY":0,"FZ":0,"MX":0,"MY":0,"MZ":0},{"case":"CPM-THX","step":"Min","FX":0,"FY":0,"FZ":0,"MX":0,"MY":0,"MZ":0},{"case":"CPM-NLS","step":"Max","FX":-0.005,"FY":-0.0021,"FZ":5139.7458,"MX":24417.1452,"MY":-39939.6093,"MZ":0.1695},{"case":"CPM-NLS","step":"Min","FX":-0.005,"FY":-0.0021,"FZ":5139.7458,"MX":24417.1452,"MY":-39939.6093,"MZ":0.1695},{"case":"CPM-BUCK","step":"Mode 1","FX":-583.6955,"FY":1775.1355,"FZ":0.5579,"MX":-11988.5052,"MY":-3772.4241,"MZ":3758.089},{"case":"CPM-BUCK","step":"Mode 2","FX":3440.39,"FY":497.7347,"FZ":-2.6579,"MX":-5648.5034,"MY":28380.8458,"MZ":-16370.5037},{"case":"CPM-BUCK","step":"Mode 3","FX":1105.4128,"FY":-4748.1059,"FZ":0.4841,"MX":-1750.4879,"MY":488.0448,"MZ":-12055.1312},{"case":"CPM-TEMP","step":"","FX":0,"FY":0,"FZ":0,"MX":0,"MY":0,"MZ":0},{"case":"CPM-EQ22","step":"","FX":0,"FY":0,"FZ":0,"MX":0,"MY":0,"MZ":0},{"case":"CPM-EQUC","step":"","FX":0,"FY":0,"FZ":0,"MX":0,"MY":0,"MZ":0},{"case":"CPM-W16","step":"","FX":0,"FY":0,"FZ":0,"MX":0,"MY":0,"MZ":0},{"case":"CPM-NOTX","step":"","FX":0,"FY":0,"FZ":0,"MX":0,"MY":0,"MZ":0},{"case":"CPM-LS","step":"","FX":0,"FY":0,"FZ":5465.5367,"MX":25865.2553,"MY":-43107.0359,"MZ":0},{"case":"CPM-RSE","step":"Max","FX":2533.6582,"FY":705.458,"FZ":314.6313,"MX":5705.7061,"MY":18649.851,"MZ":10679.4704},{"case":"CPM-CNV-NL","step":"Max","FX":-0.0022,"FY":-0.0009,"FZ":3903.9548,"MX":18473.3948,"MY":-30776.7016,"MZ":0.1217},{"case":"CPM-CNV-NL","step":"Min","FX":-0.0022,"FY":-0.0009,"FZ":3903.9548,"MX":18473.3948,"MY":-30776.7016,"MZ":0.1217},{"case":"CPM-PTT","step":"","FX":0,"FY":0,"FZ":0,"MX":0,"MY":0,"MZ":0},{"case":"CPM-PTF","step":"","FX":0,"FY":0,"FZ":0,"MX":0,"MY":0,"MZ":0},{"case":"CPM-ASGL","step":"","FX":0,"FY":0,"FZ":0,"MX":0,"MY":0,"MZ":0},{"case":"CPM-MOVE","step":"Max","FX":-0,"FY":-0,"FZ":-0,"MX":-0,"MY":-0,"MZ":-0},{"case":"CPM-MOVE","step":"Min","FX":0,"FY":0,"FZ":0,"MX":0,"MY":0,"MZ":0},{"case":"CPM-TEST","step":"","FX":-11,"FY":-0,"FZ":116,"MX":277.5,"MY":-3801.5,"MZ":25},{"case":"CPM-PUSH","step":"Max","FX":0,"FY":0,"FZ":0,"MX":0,"MY":0,"MZ":0},{"case":"CPM-PUSH","step":"Min","FX":0,"FY":0,"FZ":0,"MX":0,"MY":0,"MZ":0},{"case":"CPM-MHL","step":"Max","FX":383.1209,"FY":12.8852,"FZ":52.2241,"MX":349.92,"MY":2693.8586,"MZ":2342.7293},{"case":"CPM-MHL","step":"Min","FX":-643.6587,"FY":-49.9455,"FZ":-70.7372,"MX":-106.6887,"MY":-4721.6885,"MZ":-1681.4189},{"case":"~TorsionCPM-RSX","step":"","FX":-0,"FY":0,"FZ":0,"MX":-0,"MY":-0,"MZ":-759.9382},{"case":"~TorsionCPM-RSE","step":"","FX":-0,"FY":0,"FZ":-0,"MX":-0,"MY":-0,"MZ":-933.5755},{"case":"CPM-ULS","step":"","FX":2141.7386,"FY":-3247.9114,"FZ":5706.0608,"MX":53662.4642,"MY":-29608.3316,"MZ":-12185.9245},{"case":"CPM-TXT","step":"","FX":0,"FY":0,"FZ":5465.5367,"MX":25865.2553,"MY":-43107.0359,"MZ":0},{"case":"CPM-CMBN","step":"","FX":0,"FY":0,"FZ":4684.7458,"MX":22170.2189,"MY":-36948.888,"MZ":0},{"case":"DConS99","step":"","FX":0,"FY":0,"FZ":5465.5367,"MX":25865.2553,"MY":-43107.0359,"MZ":0},{"case":"CPM-CNV","step":"","FX":-0.0022,"FY":-0.0009,"FZ":3903.9548,"MX":18473.3948,"MY":-30776.7016,"MZ":0.1217},{"case":"CPM-TEST-COMBO","step":"","FX":-17.6,"FY":0,"FZ":4870.3458,"MX":22614.2189,"MY":-43031.288,"MZ":40},{"case":"DSTL1","step":"","FX":0,"FY":0,"FZ":13117.2882,"MX":62076.6128,"MY":-103456.8863,"MZ":0},{"case":"DSTL2","step":"","FX":-17.6,"FY":0,"FZ":12884.9899,"MX":60852.5252,"MY":-104407.7311,"MZ":40},{"case":"DSTL3","step":"","FX":-11,"FY":0,"FZ":12269.3899,"MX":57986.0252,"MY":-98508.8311,"MZ":25},{"case":"DSTL4","step":"","FX":-11,"FY":0,"FZ":12269.3899,"MX":57986.0252,"MY":-98508.8311,"MZ":25},{"case":"DSTL5","step":"","FX":0,"FY":0,"FZ":8432.5424,"MX":39906.3939,"MY":-66507.9983,"MZ":0},{"case":"DSTL6","step":"","FX":0,"FY":0,"FZ":8432.5424,"MX":39906.3939,"MY":-66507.9983,"MZ":0},{"case":"DSTL7","step":"","FX":-11,"FY":0,"FZ":13206.339,"MX":62420.069,"MY":-105898.6087,"MZ":25},{"case":"DSTL8","step":"","FX":-11,"FY":0,"FZ":13206.339,"MX":62420.069,"MY":-105898.6087,"MZ":25},{"case":"DSTL9","step":"","FX":-11,"FY":0,"FZ":13206.339,"MX":62420.069,"MY":-105898.6087,"MZ":25},{"case":"DSTL10","step":"","FX":-11,"FY":0,"FZ":13206.339,"MX":62420.069,"MY":-105898.6087,"MZ":25},{"case":"DSTL11","step":"","FX":0,"FY":0,"FZ":7495.5932,"MX":35472.3502,"MY":-59118.2207,"MZ":0},{"case":"DSTL12","step":"","FX":0,"FY":0,"FZ":7495.5932,"MX":35472.3502,"MY":-59118.2207,"MZ":0},{"case":"DSTL13","step":"","FX":0,"FY":0,"FZ":7495.5932,"MX":35472.3502,"MY":-59118.2207,"MZ":0},{"case":"DSTL14","step":"","FX":0,"FY":0,"FZ":7495.5932,"MX":35472.3502,"MY":-59118.2207,"MZ":0},{"case":"DSTL15","step":"Max","FX":2041.2024,"FY":563.3295,"FZ":13484.7109,"MX":66964.1754,"MY":-90824.2215,"MZ":8838.068},{"case":"DSTL15","step":"Min","FX":-2063.2024,"FY":-563.3295,"FZ":12927.9671,"MX":57875.9627,"MY":-120972.9959,"MZ":-8788.068},{"case":"DSTL16","step":"Max","FX":2522.6582,"FY":705.458,"FZ":13520.9703,"MX":68125.7751,"MY":-87248.7577,"MZ":10704.4704},{"case":"DSTL16","step":"Min","FX":-2544.6582,"FY":-705.458,"FZ":12891.7078,"MX":56714.363,"MY":-124548.4597,"MZ":-10654.4704},{"case":"DSTL17","step":"Max","FX":2052.2024,"FY":563.3295,"FZ":7773.9651,"MX":40016.4565,"MY":-44043.8335,"MZ":8813.068},{"case":"DSTL17","step":"Min","FX":-2052.2024,"FY":-563.3295,"FZ":7217.2213,"MX":30928.2438,"MY":-74192.6079,"MZ":-8813.068},{"case":"DSTL18","step":"Max","FX":2533.6582,"FY":705.458,"FZ":7810.2245,"MX":41178.0562,"MY":-40468.3697,"MZ":10679.4704},{"case":"DSTL18","step":"Min","FX":-2533.6582,"FY":-705.458,"FZ":7180.962,"MX":29766.6441,"MY":-77768.0718,"MZ":-10679.4704},{"case":"DSTL19","step":"","FX":0,"FY":0,"FZ":9586.4916,"MX":44860.4377,"MY":-74548.7759,"MZ":0},{"case":"DSTL20","step":"","FX":-11,"FY":0,"FZ":10612.4916,"MX":49637.9377,"MY":-84380.2759,"MZ":25},{"case":"DCON1","step":"","FX":0,"FY":0,"FZ":13421.0882,"MX":62804.6128,"MY":-104368.2863,"MZ":0},{"case":"DCON2","step":"","FX":-17.6,"FY":0,"FZ":13145.3899,"MX":61476.5252,"MY":-105188.9311,"MZ":40},{"case":"DCON3","step":"","FX":-11,"FY":0,"FZ":12529.7899,"MX":58610.0252,"MY":-99290.0311,"MZ":25},{"case":"DCON4","step":"","FX":-11,"FY":0,"FZ":12529.7899,"MX":58610.0252,"MY":-99290.0311,"MZ":25},{"case":"DCON5","step":"","FX":0,"FY":0,"FZ":8627.8424,"MX":40374.3939,"MY":-67093.8983,"MZ":0},{"case":"DCON6","step":"","FX":0,"FY":0,"FZ":8627.8424,"MX":40374.3939,"MY":-67093.8983,"MZ":0},{"case":"DCON7","step":"","FX":-11,"FY":0,"FZ":13488.439,"MX":63096.069,"MY":-106744.9087,"MZ":25},{"case":"DCON8","step":"","FX":-11,"FY":0,"FZ":13488.439,"MX":63096.069,"MY":-106744.9087,"MZ":25},{"case":"DCON9","step":"","FX":-11,"FY":0,"FZ":13488.439,"MX":63096.069,"MY":-106744.9087,"MZ":25},{"case":"DCON10","step":"","FX":-11,"FY":0,"FZ":13488.439,"MX":63096.069,"MY":-106744.9087,"MZ":25},{"case":"DCON11","step":"","FX":0,"FY":0,"FZ":7669.1932,"MX":35888.3502,"MY":-59639.0207,"MZ":0},{"case":"DCON12","step":"","FX":0,"FY":0,"FZ":7669.1932,"MX":35888.3502,"MY":-59639.0207,"MZ":0},{"case":"DCON13","step":"","FX":0,"FY":0,"FZ":7669.1932,"MX":35888.3502,"MY":-59639.0207,"MZ":0},{"case":"DCON14","step":"","FX":0,"FY":0,"FZ":7669.1932,"MX":35888.3502,"MY":-59639.0207,"MZ":0},{"case":"DCON15","step":"Max","FX":2041.2024,"FY":563.3295,"FZ":13766.8109,"MX":67640.1754,"MY":-91670.5215,"MZ":8838.068},{"case":"DCON15","step":"Min","FX":-2063.2024,"FY":-563.3295,"FZ":13210.0671,"MX":58551.9627,"MY":-121819.2959,"MZ":-8788.068},{"case":"DCON16","step":"Max","FX":2522.6582,"FY":705.458,"FZ":13803.0703,"MX":68801.7751,"MY":-88095.0577,"MZ":10704.4704},{"case":"DCON16","step":"Min","FX":-2544.6582,"FY":-705.458,"FZ":13173.8078,"MX":57390.363,"MY":-125394.7597,"MZ":-10654.4704},{"case":"DCON17","step":"Max","FX":2052.2024,"FY":563.3295,"FZ":7947.5651,"MX":40432.4565,"MY":-44564.6335,"MZ":8813.068},{"case":"DCON17","step":"Min","FX":-2052.2024,"FY":-563.3295,"FZ":7390.8213,"MX":31344.2438,"MY":-74713.4079,"MZ":-8813.068},{"case":"DCON18","step":"Max","FX":2533.6582,"FY":705.458,"FZ":7983.8245,"MX":41594.0562,"MY":-40989.1697,"MZ":10679.4704},{"case":"DCON18","step":"Min","FX":-2533.6582,"FY":-705.458,"FZ":7354.562,"MX":30182.6441,"MY":-78288.8718,"MZ":-10679.4704}],"status":"reported"},"design_ratios":{"steel":{"members":4,"max_ratio":0,"at":"5","combination":"DSTL2","over_1":[],"with_errors":["5: Lb/ry > 0.095*E/(Ry*Fy) (ANSI/AISC 341-16 E3.4b, D1.2b); Section is not seismically compact for highly ductile members (AISC 341-16 Table D1.1)","6: Lb/ry > 0.095*E/(Ry*Fy) (ANSI/AISC 341-16 E3.4b, D1.2b)","7: Lb/ry > 0.095*E/(Ry*Fy) (ANSI/AISC 341-16 E3.4b, D1.2b)","8: Lb/ry > 0.095*E/(Ry*Fy) (ANSI/AISC 341-16 E3.4b, D1.2b)"],"list":[{"frame":"5","ratio":0,"governs":"other","combination":"DSTL2"},{"frame":"6","ratio":0,"governs":"other","combination":"DSTL2"},{"frame":"7","ratio":0,"governs":"other","combination":"DSTL16"},{"frame":"8","ratio":0,"governs":"other","combination":"DSTL2"}]},"units":"kN, m","status":"reported"}},"note":"Every value is read from SAP2000's own analysis and design results. Limits that were not given are the defaults named in each check; confirm them against the project's code."}
```

### ok: every SAP2000 check had its results to read

```json
modal: fail, displacement: fail, base_reactions: reported, design_ratios: reported
```

### ok: tool results_overview (the ETABS tool, as SAP2000 answers it) (2 s)

```json
{"locked":true,"modal":{"status":"fail","modes_in_table":12,"sum_mass_x":0.9547,"sum_mass_y":0.7572,"min_mass":0.9,"modes":[{"mode":"1","period":0.4556,"UX":0.0948,"UY":0.3655,"RZ":0.287,"mainly":"Y"},{"mode":"2","period":0.405,"UX":0.7065,"UY":0.0686,"RZ":0.0268,"mainly":"X"},{"mode":"3","period":0.2338,"UX":0.0721,"UY":0.0315,"RZ":0.0623,"mainly":"X"}],"note":"The modes in the table carry 95% of the mass in X and 76% in Y, below 90%. More modes are needed in the modal case."},"base_reactions":[{"case":"Modal","step":"Mode"},{"case":"Modal","step":"Mode"},{"case":"Modal","step":"Mode"},{"case":"Modal","step":"Mode"},{"case":"Modal","step":"Mode"},{"case":"Modal","step":"Mode"},{"case":"Modal","step":"Mode"},{"case":"Modal","step":"Mode"},{"case":"Modal","step":"Mode"},{"case":"Modal","step":"Mode"},{"case":"Modal","step":"Mode"},{"case":"Modal","step":"Mode"},{"case":"Dead"},{"case":"Live"},{"case":"CPM-SDL"},{"case":"CPM-RSX","step":"Max"},{"case":"CPM-THX","step":"Max"},{"case":"CPM-THX","step":"Min"},{"case":"CPM-NLS","step":"Max"},{"case":"CPM-NLS","step":"Min"},{"case":"CPM-BUCK","step":"Mode"},{"case":"CPM-BUCK","step":"Mode"},{"case":"CPM-BUCK","step":"Mode"},{"case":"CPM-TEMP"},{"case":"CPM-EQ22"},{"case":"CPM-EQUC"},{"case":"CPM-W16"},{"case":"CPM-NOTX"},{"case":"CPM-LS"},{"case":"CPM-RSE","step":"Max"},{"case":"CPM-CNV-NL","step":"Max"},{"case":"CPM-CNV-NL","step":"Min"},{"case":"CPM-PTT"},{"case":"CPM-PTF"},{"case":"CPM-ASGL"},{"case":"CPM-MOVE","step":"Max"},{"case":"CPM-MOVE","step":"Min"},{"case":"CPM-TEST"},{"case":"CPM-PUSH","step":"Max"},{"case":"CPM-PUSH","step":"Min"},{"case":"CPM-MHL","step":"Max"},{"case":"CPM-MHL","step":"Min"},{"case":"~TorsionCPM-RSX"},{"case":"~TorsionCPM-RSE"},{"case":"CPM-ULS"},{"case":"CPM-TXT"},{"case":"CPM-CMBN"},{"case":"DConS99"},{"case":"CPM-CNV"},{"case":"CPM-TEST-COMBO"},{"case":"DSTL1"},{"case":"DSTL2"},{"case":"DSTL3"},{"case":"DSTL4"},{"case":"DSTL5"},{"case":"DSTL6"},{"case":"DSTL7"},{"case":"DSTL8"},{"case":"DSTL9"},{"case":"DSTL10"},{"case":"DSTL11"},{"case":"DSTL12"},{"case":"DSTL13"},{"case":"DSTL14"},{"case":"DSTL15","step":"Max"},{"case":"DSTL15","step":"Min"},{"case":"DSTL16","step":"Max"},{"case":"DSTL16","step":"Min"},{"case":"DSTL17","step":"Max"},{"case":"DSTL17","step":"Min"},{"case":"DSTL18","step":"Max"},{"case":"DSTL18","step":"Min"},{"case":"DSTL19"},{"case":"DSTL20"},{"case":"DCON1"},{"case":"DCON2"},{"case":"DCON3"},{"case":"DCON4"},{"case":"DCON5"},{"case":"DCON6"},{"case":"DCON7"},{"case":"DCON8"},{"case":"DCON9"},{"case":"DCON10"},{"case":"DCON11"},{"case":"DCON12"},{"case":"DCON13"},{"case":"DCON14"},{"case":"DCON15","step":"Max"},{"case":"DCON15","step":"Min"},{"case":"DCON16","step":"Max"},{"case":"DCON16","step":"Min"},{"case":"DCON17","step":"Max"},{"case":"DCON17","step":"Min"},{"case":"DCON18","step":"Max"},{"case":"DCON18","step":"Min"}],"result_tables_with_data":["Case - Modal 1 - General","Case - Modal History 1 - General","Base Reactions","Element Forces - Area Shells","Element Forces - Frames","Element Forces - Links","Joint Displacements","Joint Displacements - Absolute","Joint Reactions","Modal Load Participation Ratios","Modal Participating Mass Ratios","Modal Participation Factors","Modal Periods And Frequencies","Response Spectrum Modal Information"],"design_tables_with_data":[],"units":"kN, m"}
```

### ok: tool check_modal (the ETABS tool, as SAP2000 answers it)

```json
{"status":"fail","modes_in_table":12,"sum_mass_x":0.9547,"sum_mass_y":0.7572,"min_mass":0.9,"modes":[{"mode":"1","period":0.4556,"UX":0.0948,"UY":0.3655,"RZ":0.287,"mainly":"Y"},{"mode":"2","period":0.405,"UX":0.7065,"UY":0.0686,"RZ":0.0268,"mainly":"X"},{"mode":"3","period":0.2338,"UX":0.0721,"UY":0.0315,"RZ":0.0623,"mainly":"X"},{"mode":"4","period":0.2028,"UX":0.0041,"UY":0.2237,"RZ":0.0389,"mainly":"Y"},{"mode":"5","period":0.1446,"UX":0.0052,"UY":0.0022,"RZ":0,"mainly":"X"},{"mode":"6","period":0.1229,"UX":0.0001,"UY":0.0148,"RZ":0.0006,"mainly":"Y"}],"note":"The modes in the table carry 95% of the mass in X and 76% in Y, below 90%. More modes are needed in the modal case."}
```

### ok: SAP2000 table Joint Spring Assignments 1 - Uncoupled has rows for the spring

```json
1 rows
```

### ok: SAP2000 table Element Forces - Links has rows for the link's forces

```json
192 rows
```

### ok: SAP2000 table Element Deformations - Links has rows for the link's deformations

```json
96 rows
```

### ok: SAP2000 table Section Cut Forces - Analysis has rows for the section cut's forces

```json
96 rows
```

### ok: SAP2000 tables with data after the analysis and design

```json
["Active Degrees of Freedom","Analysis Options","Area Added Mass Assignments","Area Auto Mesh Assignments","Area Edge Constraint Assignments","Area Loads - Uniform","Area Local Axes Assignments 1 - Typical","Area Material Temperatures","Area Section Assignments","Area Section Properties","Area Section Property Design Parameters","Area Section Property - Time Dependent","Area Stiffness Modifiers","Auto Combination Option Data 01 - General","Auto Combination Option Data 02 - User Data","Auto Wave 3 - Wave Characteristics - General","Bridge Response","Cable Section Definitions","Case - Buckling 1 - General","Case - Buckling 2 - Load Assignments","Case - Modal 1 - General","Case - Modal History 1 - General","Case - Modal History 2 - Load Assignments","Case - Moving Load 1 - Lane Assignments","Case - Moving Load 2 - Lanes Loaded","Case - Moving Load 3 - MultiLane Factors","Case - Response Spectrum 1 - General","Case - Response Spectrum 2 - Load Assignments","Case - Static 1 - Load Assignments","Case - Static 2 - Nonlinear Load Application","Case - Static 4 - Nonlinear Parameters","Combination Definitions","Connectivity - Area","Connectivity - Frame","Connectivity - Link","Connectivity - Tendon","Constraint Definitions - Body","Constraint Definitions - Diaphragm","Constraint Definitions - Weld","Coordinate Systems","Database Documentation","Database Format Types","Frame Auto Mesh Assignments","Frame Design Procedures","Frame Insertion Point Assignments","Frame Loads - Distributed","Frame Loads - Point","Frame Load Transfer Options","Frame Output Station Assignments","Frame Property Modifiers","Frame Section Assignments","Frame Section Properties 01 - General","Frame Section Properties 02 - Concrete Column","Frame Section Properties 04 - Auto Select","Frame Section Properties 13 - Time Dependent","Function - Plot Functions","Function - Power Spectral Density - User","Function - Response Spectrum - EuroCode8 2004","Function - Response Spectrum - ASCE 7-16","Function - Response Spectrum - UBC97","Function - Response Spectrum - User","Function - Steady State - User","Function - Time History - Ramp","Function - Time History - User","General Reference Line 01 - General","General Reference Line 02 - Plan Points","General Reference Line 03 - Elevation Points","General Reference Line 04 - Discretized Coordinates","Grid Lines","Groups 1 - Definitions","Groups 2 - Assignments","Groups 3 - Masses and Weights","Hinges Def 01 - Overview","Hinges Def 02 - Noninteracting - Deform Control - General","Hinges Def 03 - Noninteracting - Deform Control - Force-Deform","Hinges Def 04 - Noninteracting - Deform Control - Acceptance","Joint Constraint Assignments","Joint Coordinates","Joint Loads - Force","Joint Pattern Definitions","Joint Restraint Assignments","Joint Spring Assignments 1 - Uncoupled","Lane Centerline Points","Lane Definition Data","Link Frequency Dependent Properties 01 - General","Link Frequency Dependent Properties 02 - Details","Link Property Assignments","Link Property Definitions 01 - General","Link Property Definitions 02 - Linear","Link Property Definitions 04 - Damper","Link Property Definitions 07 - Rubber Isolator","Load Case Definitions","Load Pattern Definitions","Mass Source","Material List 1 - By Object Type","Material List 2 - By Section Property","Material Properties 01 - General","Material Properties 02 - Basic Mechanical Properties","Material Properties 03a - Steel Data","Material Properties 03b - Concrete Data","Material Properties 03e - Rebar Data","Material Properties 03f - Tendon Data","Material Properties 03j - Coupled Nonlinear Von Mises Data","Material Properties 06 - Damping Parameters","Material Properties 08b - Hysteresis Parameters - Concrete","Material Properties 09 - Acceptance Criteria","Options - Colors - Display","Options - Colors - Output","Overwrites - Concrete Design - ACI 318-19","Overwrites - Steel Design - AISC 360-16","Preferences - Aluminum Design - AA 2015","Preferences - Cold Formed Design - AISI-16","Preferences - Concrete Design - ACI 318-19","Preferences - Concrete Shell Design - Eurocode 2-2004","Preferences - Dimensional","Preferences - Steel Design - AISC 360-16","Program Control","Project Information","Rebar Sizes","Section Cuts 1 - General","Solid Property Definitions","Tendon Layout Data 01 - General","Tendon Layout Data 02 - Segments","Tendon Section Assignments","Tendon Section Definitions","Vehicles 2 - General Vehicles 1 - General","Vehicles 3 - General Vehicles 2 - Loads","Vehicles 4 - Vehicle Classes","Analysis Messages","Assembled Joint Masses","Base Reactions","Buckling Factors","Element Deformations - Links","Element Forces - Area Shells","Element Forces - Frames","Element Forces - Links","Element Joint Forces - Areas","Element Joint Forces - Frames","Element Joint Forces - Links","Element Soil Pressure - Area Shells","Element Stresses - Frames","Element Stresses - Area Shells","Element Strains - Area Shells","Joint Accelerations - Absolute","Joint Accelerations - Relative","Joint Displacements","Joint Displacements - Absolute","Joint Reactions","Joint Velocities - Absolute","Joint Velocities - Relative","Modal Load Participation Ratios","Modal Participating Mass Ratios","Modal Participation Factors","Modal Periods And Frequencies","Objects And Elements - Areas","Objects And Elements - Frames","Objects And Elements - Joints","Objects And Elements - Links","Response Spectrum Modal Information","Section Cut Forces - Analysis","Total Energy Components","Element Nonlinear Energy By Group"]
```

### ok: tool list_snapshots

```json
{"count":1,"snapshots":[{"name":"cpm-before-analysis","taken":"2026-12-15 11:44"}]}
```

### ok: tool compare_snapshots (2 s)

```json
{"frames":{"before":71,"after":71,"added":0,"removed":0,"section_changed":0,"moved":0,"added_names":[],"removed_names":[],"section_changes":[],"moved_names":[]},"areas":{"before":13,"after":13,"added":0,"removed":0,"section_changed":0,"moved":0,"added_names":[],"removed_names":[],"section_changes":[],"moved_names":[]},"definitions":{"load_cases":{"added":["CPM-PUSH","CPM-MHL","~TorsionCPM-RSX","~TorsionCPM-RSE"],"removed":[]},"combinations":{"added":["DSTL1","DSTL2","DSTL3","DSTL4","DSTL5","DSTL6","DSTL7","DSTL8","DSTL9","DSTL10","DSTL11","DSTL12","DSTL13","DSTL14","DSTL15","DSTL16","DSTL17","DSTL18","DSTL19","DSTL20","DCON1","DCON2","DCON3","DCON4","DCON5","DCON6","DCON7","DCON8","DCON9","DCON10","DCON11","DCON12","DCON13","DCON14","DCON15","DCON16","DCON17","DCON18"],"removed":[]}},"results":{"base_reactions_changed":{}},"changes":42,"from":"cpm-before-analysis","to":"the model now"}
```

### not tested: the review pack of the scratch model is written

```
skipped: left out of this rerun of what failed (--no-pack): the review pack is tested again in the full run
```

### ok: tool list_programs

```json
{"programs":[{"program":"ETABS","installed":true,"version":"20.0.0.2760","api_file":"C:\\Program Files\\Computers and Structures\\ETABS 20\\ETABSv1.dll","windows_open":0,"this_window":false},{"program":"SAP2000","installed":true,"version":"24.0.0.1862","api_file":"C:\\Program Files\\Computers and Structures\\SAP2000 24\\SAP2000v1.dll","windows_open":1,"this_window":true},{"program":"SAFE","installed":true,"version":"20.1.0.1877","api_file":"C:\\Program Files\\Computers and Structures\\SAFE 20\\SAFEv1.dll","windows_open":0,"this_window":false}],"this_window_works_in":"SAP2000"}
```

### ok: tool refresh_view (3 s)

```json
{"refreshed":true}
```

### ok: SAP2000 opened the Modeler's response spectrum, history, nonlinear static and buckling cases

```json
all there
```

### ok: SAP2000 opened the Modeler's steel, section shapes, modifiers, releases and springs (5 s)

```json
all there
```

### ok: SAP2000 opened the Modeler's material damping, notes and nonlinear data (2 s)

```json
all there
```

### FAIL: SAP2000 opened the Modeler's added mass on a beam, a floor and a joint, and the beam's output stations (3 s)

```
FieldCheckException: 'Frame Added Mass Assignments' has no field MassPerLen: , , , , , , , , , , , ,  | 'Area Added Mass Assignments' has no row with 0.02 (1 rows) | 'Joint Added Mass Assignments' has no field Mass1: , , , , , , , , , , , ,  | 'Frame Output Station Assignments' has no row with 7 (71 rows)
```

### FAIL: SAP2000 opened the Modeler's shell edge release, edge constraint (after the release) and joint panel zone (2 s)

```
FieldCheckException: 'Area Edge Release Assignments' has no field ReleasedDOF: , , , , , , , , , , , ,  | 'Joint Panel Zone Assignments' has no field PZConnect: , , , , , , , , , , , , 
```

### ok: SAP2000 opened the Modeler's groups, links

```json
all there
```

### FAIL: SAP2000 opened the Modeler's frame hinges (1 s)

```
FieldCheckException: SAP2000 has 1 hinges from the Modeler's file, 2 were written (a frame's answer: {"method":"FrameObj.GetHingeAssigns","return":0,"values":{"NumberHinges":0,"HingeNum":[0],"Prop":[null],"MyType":[0],"Behavior":[0],"Source":[null],"RD":[0]}}; its hinge tables: Frame Hinge Assigns 01 - Overview: Frame, AssignType, UserProp, HingeTable, GenHinge, DistType, RelDist, AbsDist, ActualRDist, ActualDist, OverWrites | Frame Hinge Assigns 02 - User Defined Properties: Frame, AssignProp, GenHinge, DistType, RelDist, AbsDist, ActualRDist, ActualDist | Frame Hinge Assigns 03 - Auto Caltrans - Flexural Hinge: Frame, GenHinge, DOF, NumCurves, NumPoints, PFrom, PCase, PUser, HingeLength, Idealized, BeyondE, DistType, RelDist, AbsDist, ActualRDist, ActualDist | Frame Hinge Assigns 04 - Auto FEMA 356 - Concrete Beam: Frame, GenHinge, CompType, DOF, VFrom, VCase, VUser, Conforming, RatioFrom, RatioUser, BeyondE, DistType, RelDist, AbsDist, ActualDist | Frame Hinge Assigns 05 - Auto FEMA 356 - Concrete Column: Frame, GenHinge, CompType, DOF, PandVFrom, PandVCase, PUser, V2User, V3User, Conforming, BeyondE, DistType, RelDist, AbsDist, ActualDist | Frame Hinge Assigns 06 - Auto FEMA 356 - Steel Beam: Frame, GenHinge, CompType, DOF, BeyondE, DistType, RelDist, AbsDist, ActualDist | Frame Hinge Assigns 07 - Auto FEMA 356 - Steel Column: Frame, GenHinge, CompType, DOF, PFrom, PCase, PUser, DropLoad, BeyondE, DistType, RelDist, AbsDist, ActualDist | Frame Hinge Assigns 08 - Auto FEMA 356 - Steel Brace: Frame, GenHinge, CompType, BeyondE, DistType, RelDist, AbsDist, ActualDist | Frame Hinge Assigns 09 - Hinge Overwrites: Frame, AutoDivide, RelLength, NoLoadDrop, LimNegStiff | Frame Hinge Assigns 10 - Auto ASCE 41-13 - Concrete Beam: Frame, GenHinge, DOF, VFrom, VCase, VUser, Conforming, RatioFrom, RatioUser, BeyondE, DistType, RelDist, AbsDist, ActualRDist, ActualDist | Frame Hinge Assigns 11 - Auto ASCE 41-13 - Concrete Column: Frame, GenHinge, DOF, PandVFrom, PandVCase, PUser, V2User, V3User, FailureCond, RatioFrom, RatioUser, BeyondE, DistType, RelDist, AbsDist, ActualRDist, ActualDist | Frame Hinge Assigns 12 - Auto ASCE 41-13 - Steel Beam: Frame, GenHinge, DOF, BeyondE, DistType, RelDist, AbsDist, ActualRDist, ActualDist | Frame Hinge Assigns 13 - Auto ASCE 41-13 - Steel Column: Frame, GenHinge, DOF, PFrom, PCase, PUser, DropLoad, BeyondE, DistType, RelDist, AbsDist, ActualRDist, ActualDist | Frame Hinge Assigns 14 - Auto ASCE 41-13 - Steel Brace: Frame, GenHinge, BeyondE, DistType, RelDist, AbsDist, ActualRDist, ActualDist | Frame Hinge Assigns 15 - Auto ASCE 41-13 - Conc Wall - Flexural: Frame, GenHinge, PM3Option, PandVFrom, PandVCase, PUser, VUser, PRatioFrom, PRatioUser, VRatioFrom, VRatioUser, BeyondE, AccptSource, BndyConfnd, DistType, RelDist, AbsDist, ActualRDist, ActualDist | Frame Hinge Assigns 16 - Auto ASCE 41-13 - Conc Wall - Shear: Frame, GenHinge, PFrom, PCase, PUser, RatioFrom, RatioUser, BeyondE, DistType, RelDist, AbsDist, ActualRDist, ActualDist | Frame Hinge Assigns 17 - Auto ASCE 41-17 - Concrete Beam: Frame, GenHinge, DOF, VFrom, VCase, VUser, Conforming, RatioFrom, RatioUser, BeyondE, DistType, RelDist, AbsDist, ActualRDist, ActualDist | Frame Hinge Assigns 18 - Auto ASCE 41-17 - Concrete Column: Frame, GenHinge, DOF, PFrom, PCaseGrav, PCaseGravLt, PUserGrav, PUserGravLt, ColBehavior, ShrDmdOpt, VyE2, VyE3, VyE2Ratio, VyE3Ratio, ShrRRatOpt, UserShrRRat, ShrRSpcOpt, UserShrRSpc, BeyondE, DistType, RelDist, AbsDist, ActualRDist, ActualDist | Frame Hinge Assigns 19 - Auto ASCE 41-17 - Steel Beam: Frame, GenHinge, DOF, BeyondE, DistType, RelDist, AbsDist, ActualRDist, ActualDist | Frame Hinge Assigns 20 - Auto ASCE 41-17 - Steel Column: Frame, GenHinge, DOF, PFrom, PCase, PUser, DropLoad, BeyondE, DistType, RelDist, AbsDist, ActualRDist, ActualDist | Frame Hinge Assigns 21 - Auto ASCE 41-17 - Steel Brace: Frame, GenHinge, BeyondE, DistType, RelDist, AbsDist, ActualRDist, ActualDist)
```

### FAIL: SAP2000 knows every table and field the Modeler writes into the .s2k

```
FieldCheckException: 'AREA EDGE CONSTRAINT ASSIGNMENTS' has no Edge (its fields: Area, Constrained) | no table 'FRAME HINGE ASSIGNS 00 - HINGE DISTRIBUTION TYPE' (its tables starting 'FRAME': FRAME ADDED MASS ASSIGNMENTS, FRAME AUTO MESH ASSIGNMENTS, FRAME BRIDGE OBJECT FLAGS, FRAME CURVE DATA, FRAME DESIGN BRACING - POINT, FRAME DESIGN BRACING - UNIFORM, FRAME DESIGN PROCEDURES, FRAME END SKEW ANGLE ASSIGNMENTS, FRAME FIREPROOFING ASSIGNMENTS, FRAME HINGE ASSIGNS 01 - OVERVIEW, FRAME HINGE ASSIGNS 02 - USER DEFINED PROPERTIES, FRAME HINGE ASSIGNS 03 - AUTO CALTRANS - FLEXURAL HINGE, FRAME HINGE ASSIGNS 04 - AUTO FEMA 356 - CONCRETE BEAM, FRAME HINGE ASSIGNS 05 - AUTO FEMA 356 - CONCRETE COLUMN, FRAME HINGE ASSIGNS 06 - AUTO FEMA 356 - STEEL BEAM, FRAME HINGE ASSIGNS 07 - AUTO FEMA 356 - STEEL COLUMN, FRAME HINGE ASSIGNS 08 - AUTO FEMA 356 - STEEL BRACE, FRAME HINGE ASSIGNS 09 - HINGE OVERWRITES, FRAME HINGE ASSIGNS 10 - AUTO ASCE 41-13 - CONCRETE BEAM, FRAME HINGE ASSIGNS 11 - AUTO ASCE 41-13 - CONCRETE COLUMN, FRAME HINGE ASSIGNS 12 - AUTO ASCE 41-13 - STEEL BEAM, FRAME HINGE ASSIGNS 13 - AUTO ASCE 41-13 - STEEL COLUMN, FRAME HINGE ASSIGNS 14 - AUTO ASCE 41-13 - STEEL BRACE, FRAME HINGE ASSIGNS 15 - AUTO ASCE 41-13 - CONC WALL - FLEXURAL, FRAME HINGE ASSIGNS 16 - AUTO ASCE 41-13 - CONC WALL - SHEAR, FRAME HINGE ASSIGNS 17 - AUTO ASCE 41-17 - CONCRETE BEAM, FRAME HINGE ASSIGNS 18 - AUTO ASCE 41-17 - CONCRETE COLUMN, FRAME HINGE ASSIGNS 19 - AUTO ASCE 41-17 - STEEL BEAM, FRAME HINGE ASSIGNS 20 - AUTO ASCE 41-17 - STEEL COLUMN, FRAME HINGE ASSIGNS 21 - AUTO ASCE 41-17 - STEEL BRACE, FRAME INSERTION POINT ASSIGNMENTS, FRAME JOINT OFFSETS - BRIDGE OBJECT FLAGS, FRAME LOADS - DEFORMATION, FRAME LOADS - DISTRIBUTED, FRAME LOADS - GRAVITY, FRAME LOADS - OPEN STRUCTURE WIND, FRAME LOADS - POINT, FRAME LOADS - STRAIN, FRAME LOADS - TARGET FORCE, FRAME LOADS - TEMPERATURE) | 'FRAME HINGE ASSIGNS 04 - AUTO FEMA 356 - CONCRETE BEAM' has no HgeDistrTyp, SaveFibResp, LenOWType, LenOWRel, LenOWAbs (its fields: Frame, GenHinge, CompType, DOF, VFrom, VCase, VUser, Conforming, RatioFrom, RatioUser, BeyondE, DistType, RelDist, AbsDist, ActualDist) | 'HINGES DEF 01 - OVERVIEW' has no AssignHinge (its fields: HingeName, DOFType, Behavior) | 'HINGES DEF 02 - NONINTERACTING - DEFORM CONTROL - GENERAL' has no AssignHinge (its fields: HingeName, DOFType, Symmetric, BeyondE, FDType, UseYldForce, UseYldDispl, FDPosForSF, FDPosDisSF, FDNegForSF, FDNegDisSF, MRPosMoSF, MRPosRoSF, MRNegMoSF, MRNegRoSF, SSPosStrsSF, SSPosStnSF, SSNegStrsSF, SSNegStnSF, MCPosMoSF, MCPosCuSF, MCNegMoSF, MCNegCuSF, LengthType, SSAbsLen, SSRelLen, HysType, PivotAlpha1, PivotAlpha2, PivotBeta1, PivotBeta2, PivotEta) | 'HINGES DEF 03 - NONINTERACTING - DEFORM CONTROL - FORCE-DEFORM' has no AssignHinge (its fields: HingeName, DOFType, FDPoint, Force, Displ) | 'HINGES DEF 04 - NONINTERACTING - DEFORM CONTROL - ACCEPTANCE' has no AssignHinge (its fields: HingeName, DOFType, ACPoint, ACPos, ACNeg)
```

### not tested: the Viewer and the review pack watcher on the scratch SAP2000 model

```
skipped: left out of this rerun of what failed (--no-pack): the review pack is tested again in the full run
```

### ok: tool unlock_model on the analysed scratch model (2 s)

```json
{"was_locked":true,"locked":false,"note":"The results were deleted: run the analysis again for new ones."}
```

### ok: tool what_changed sets its starting point (1 s)

```json
{"baseline":"set","note":"The starting point is the model as it is now. Ask again after changes (made here or by hand) to see them."}
```

### ok: tool what_changed reports a change made outside the tools (1 s)

```json
{"frames":{"before":71,"after":71,"added":0,"removed":0,"section_changed":0,"moved":0,"added_names":[],"removed_names":[],"section_changes":[],"moved_names":[]},"areas":{"before":13,"after":13,"added":0,"removed":0,"section_changed":0,"moved":0,"added_names":[],"removed_names":[],"section_changes":[],"moved_names":[]},"definitions":{"load_patterns":{"added":["CPM-BYHAND (Other, self weight 0)"],"removed":[]},"load_cases":{"added":["CPM-BYHAND"],"removed":[]}},"results":{"base_reactions_changed":{}},"changes":2,"since":"2026-12-15T08:46:01Z"}
```

### ok: tool list_checkpoints before any

```json
{"folder":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test-ef97e9 checkpoints","count":0,"checkpoints":[]}
```

### ok: tool search_api

```json
{"program":"SAP2000","methods_in_api":1970,"found":1,"methods":[{"path":"PointObj.SetRestraint","signature":"PointObj.SetRestraint(string Name, ref bool[] Value, eItemType ItemType) -> int","reads_only":false}],"note":null}
```

### ok: tool describe_api

```json
{"program":"SAP2000","overloads":[{"path":"PointObj.SetRestraint","returns":"int","parameters":[{"name":"Name","type":"string","direction":"in"},{"name":"Value","type":"bool[]","direction":"ref"},{"name":"ItemType","type":"eItemType","direction":"in","default":"Objects","values":{"Objects":0,"Group":1,"SelectedObjects":2}}],"reads_only":false,"call":"It changes the model: run it with the code tool (the engineer sees the code first)."}]}
```

### ok: tool describe_api says no to a method that is not there

```json
refused as it should: The API has no PointObj.NoSuchMethod. Find it with search_api.
```

### ok: tool call_api reads the point names

```json
{"method":"PointObj.GetNameList","return":0,"values":{"NumberNames":45,"MyName":["D2","D4","D5","D6","D7","D17","D18","D23","D24","D25","D26","27","28","29","30","31","32","33","34","35","36","37","38","39","40","41","42","43","44","45","46","47","48","49","50","51","52","1","2","3","4","6","7","8","9"]}}
```

### ok: tool call_api, two calls in one go

```json
{"calls":2,"results":[{"method":"cSapModel.GetModelIsLocked","return":false},{"method":"FrameObj.Count","return":71}]}
```

### ok: tool call_api says no to a call that changes the model

```json
refused as it should: FrameObj.Delete changes the model, and call_api only reads. Write the change with the code tool (the engineer sees it first), or use the tool made for it.
```

### ok: tool set_units to kN, mm

```json
{"before":"kN, m, C","now":"kN, mm, C","units":"kN_mm_C"}
```

### ok: tool set_units back to the model's own

```json
{"before":"kN, mm, C","now":"kN, m, C","units":"kN_m_C"}
```

### ok: tool set_units says no to units that are not a set

```json
refused as it should: 'furlong_C' is not one of the program's unit sets: lb_in_F, lb_ft_F, kip_in_F, kip_ft_F, kN_mm_C, kN_m_C, kgf_mm_C, kgf_m_C, N_mm_C, N_m_C, Ton_mm_C, Ton_m_C, kN_cm_C, kgf_cm_C, N_cm_C, Ton_cm_C.
```

### ok: tool list_properties

```json
{"units":"kN, m","materials":[{"name":"S355","type":"Steel","e":210000000,"poisson":0.3,"unit_weight":76.97286,"fy":355000,"fu":510000},{"name":"C30/37","type":"Concrete","e":33000000,"poisson":0.2,"unit_weight":24.992619,"fc":30000},{"name":"DefaultRebar_500","type":"Rebar","unit_weight":77,"fy":500000,"fu":630000},{"name":"CPM-C35","type":"Concrete","e":32000000,"poisson":0.2,"unit_weight":25,"fc":35000},{"name":"CPM-S355","type":"Steel","e":210000000,"poisson":0.3,"unit_weight":77,"fy":355000,"fu":510000},{"name":"CPM-A416","type":"Tendon","unit_weight":0},{"name":"CPM-REBAR","type":"Rebar","unit_weight":0,"fy":420000,"fu":620000},{"name":"CPM-SAP-C30","type":"Concrete","e":27000000,"poisson":0.2,"unit_weight":25,"fc":30000},{"name":"CPM-SAP-S355","type":"Steel","e":200000000,"poisson":0.3,"unit_weight":77,"fy":355000,"fu":470000}],"frame_sections":[{"name":"SteelCol","shape":"I","mat_prop":"S355","t3":0.5,"t2":0.5,"tf":0.025,"tw":0.0125,"t2b":0.5,"tfb":0.025},{"name":"SteelBm","shape":"I","mat_prop":"S355","t3":0.5,"t2":0.16666667,"tf":0.0125,"tw":0.00625,"t2b":0.16666667,"tfb":0.0125},{"name":"ConcCol","shape":"Rectangular","mat_prop":"C30/37","t3":0.375,"t2":0.375},{"name":"ConcBm","shape":"Rectangular","mat_prop":"C30/37","t3":0.5,"t2":0.375},{"name":"ConcCol1","shape":"Rectangular","mat_prop":"C30/37","t3":0.3,"t2":0.3},{"name":"ConcBm1","shape":"General"},{"name":"C500x500","shape":"Rectangular","mat_prop":"C30/37","t3":0.5,"t2":0.5},{"name":"B300x600","shape":"Rectangular","mat_prop":"C30/37","t3":0.6,"t2":0.3},{"name":"CPM-C400","shape":"Rectangular","mat_prop":"CPM-C35","t3":0.4,"t2":0.4},{"name":"CPM-B250x500","shape":"Rectangular","mat_prop":"CPM-C35","t3":0.5,"t2":0.25},{"name":"CPM-W","shape":"I","mat_prop":"CPM-S355","t3":0.5,"t2":0.2,"tf":0.016,"tw":0.01,"t2b":0.2,"tfb":0.016},{"name":"CPM-PIPE","shape":"Pipe","mat_prop":"CPM-S355","t3":0.3,"tw":0.01},{"name":"CPM-ANGLE","shape":"Angle","mat_prop":"CPM-S355","t3":0.1,"t2":0.1,"tf":0.01,"tw":0.01},{"name":"CPM-AUTO","shape":"Auto"},{"name":"CPM-R300x600","shape":"Rectangular","mat_prop":"CPM-SAP-C30","t3":0.6,"t2":0.3},{"name":"CPM-D500","shape":"Circle","mat_prop":"CPM-SAP-C30","t3":0.5},{"name":"CPM-I400","shape":"I","mat_prop":"CPM-SAP-S355","t3":0.4,"t2":0.2,"tf":0.015,"tw":0.01,"t2b":0.2,"tfb":0.015},{"name":"CPM-T200","shape":"Box","mat_prop":"CPM-SAP-S355","t3":0.2,"t2":0.2,"tf":0.01,"tw":0.01},{"name":"CPM-P219","shape":"Pipe","mat_prop":"CPM-SAP-S355","t3":0.219,"tw":0.008}],"area_sections":[{"name":"Slab1","kind":"shell","shell_type":1,"include_drilling_dof":true,"mat_prop":"C30/37","mat_ang":0,"thickness":0.2,"bending":0.2},{"name":"Plank1","kind":"shell","shell_type":5,"include_drilling_dof":true,"mat_prop":"C30/37","mat_ang":0,"thickness":0.2,"bending":0.2},{"name":"Drop1","kind":"shell","shell_type":1,"include_drilling_dof":true,"mat_prop":"C30/37","mat_ang":0,"thickness":0.35,"bending":0.35},{"name":"S200","kind":"shell","shell_type":1,"include_drilling_dof":true,"mat_prop":"C30/37","mat_ang":0,"thickness":0.2,"bending":0.2},{"name":"CPM-S180","kind":"shell","shell_type":1,"include_drilling_dof":true,"mat_prop":"CPM-C35","mat_ang":0,"thickness":0.18,"bending":0.18},{"name":"Wall1","kind":"shell","shell_type":1,"include_drilling_dof":true,"mat_prop":"C30/37","mat_ang":0,"thickness":0.25,"bending":0.25},{"name":"CPM-W200","kind":"shell","shell_type":1,"include_drilling_dof":true,"mat_prop":"CPM-C35","mat_ang":0,"thickness":0.2,"bending":0.2},{"name":"CPM-DROP","kind":"shell","shell_type":2,"include_drilling_dof":true,"mat_prop":"C30/37","mat_ang":0,"thickness":0.3,"bending":0.3},{"name":"CPM-RIB","kind":"shell","shell_type":1,"include_drilling_dof":true,"mat_prop":"C30/37","mat_ang":0,"thickness":0.1,"bending":0.1},{"name":"CPM-PLATE","kind":"shell","shell_type":4,"include_drilling_dof":false,"mat_prop":"CPM-C35","mat_ang":0,"thickness":0.25,"bending":0.25},{"name":"CPM-SH200","kind":"shell","shell_type":1,"include_drilling_dof":true,"mat_prop":"CPM-SAP-C30","mat_ang":0,"thickness":0.2,"bending":0.2}]}
```

### ok: tool list_load_definitions

```json
{"load_patterns":[{"name":"Dead","type":"Dead","self_weight":1},{"name":"CPM-TEST","type":"Live","self_weight":0},{"name":"Live","type":"Live","self_weight":0},{"name":"CPM-SDL","type":"Super Dead","self_weight":0},{"name":"CPM-TEMP","type":"Temperature","self_weight":0},{"name":"CPM-EQ22","type":"Seismic","self_weight":0},{"name":"CPM-EQUC","type":"Seismic","self_weight":0},{"name":"CPM-W16","type":"Wind","self_weight":0},{"name":"CPM-NOTX","type":"Notional","self_weight":0},{"name":"CPM-PTT","type":"Other","self_weight":0},{"name":"CPM-PTF","type":"Other","self_weight":0},{"name":"CPM-ASGL","type":"Other","self_weight":0},{"name":"CPM-BYHAND","type":"Other","self_weight":0}],"load_cases":[{"name":"Modal","type":"Modal","sub_type":1},{"name":"Dead","type":"LinearStatic","sub_type":0},{"name":"Live","type":"LinearStatic","sub_type":0},{"name":"CPM-SDL","type":"LinearStatic","sub_type":0},{"name":"CPM-RSX","type":"ResponseSpectrum","sub_type":0},{"name":"CPM-THX","type":"LinearHistory","sub_type":1},{"name":"CPM-NLS","type":"NonlinearStatic","sub_type":1},{"name":"CPM-BUCK","type":"Buckling","sub_type":0},{"name":"CPM-TEMP","type":"LinearStatic","sub_type":0},{"name":"CPM-EQ22","type":"LinearStatic","sub_type":0},{"name":"CPM-EQUC","type":"LinearStatic","sub_type":0},{"name":"CPM-W16","type":"LinearStatic","sub_type":0},{"name":"CPM-NOTX","type":"LinearStatic","sub_type":0},{"name":"CPM-LS","type":"LinearStatic","sub_type":0},{"name":"CPM-RSE","type":"ResponseSpectrum","sub_type":0},{"name":"CPM-CNV-NL","type":"NonlinearStatic","sub_type":1},{"name":"CPM-PTT","type":"LinearStatic","sub_type":0},{"name":"CPM-PTF","type":"LinearStatic","sub_type":0},{"name":"CPM-ASGL","type":"LinearStatic","sub_type":0},{"name":"CPM-MOVE","type":"MovingLoad","sub_type":0},{"name":"CPM-TEST","type":"LinearStatic","sub_type":0},{"name":"CPM-PUSH","type":"NonlinearStatic","sub_type":1},{"name":"CPM-MHL","type":"LinearHistory","sub_type":1},{"name":"~TorsionCPM-RSX","type":"LinearStatic","sub_type":0},{"name":"~TorsionCPM-RSE","type":"LinearStatic","sub_type":0},{"name":"CPM-BYHAND","type":"LinearStatic","sub_type":0}],"combinations":[{"name":"CPM-ULS","type":"linear add","cases":[{"case":"Modal","factor":1.4},{"case":"Dead","factor":1.4},{"case":"CPM-SDL","factor":1.4}]},{"name":"CPM-TXT","type":"linear add","cases":[{"case":"Dead","factor":1.4}]},{"name":"CPM-CMBN","type":"linear add","cases":[{"case":"Dead","factor":1.2}]},{"name":"DConS99","type":"linear add","cases":[{"case":"Dead","factor":1.4}]},{"name":"CPM-CNV","type":"linear add","cases":[{"case":"CPM-CNV-NL","factor":1}]},{"name":"CPM-TEST-COMBO","type":"linear add","cases":[{"case":"Dead","factor":1.2},{"case":"CPM-TEST","factor":1.6}]},{"name":"DSTL1","type":"linear add","cases":[{"case":"Dead","factor":1.4},{"case":"CPM-LS","factor":1.4}]},{"name":"DSTL2","type":"linear add","cases":[{"case":"Dead","factor":1.2},{"case":"Live","factor":1.6},{"case":"CPM-LS","factor":1.2},{"case":"CPM-TEST","factor":1.6}]},{"name":"DSTL3","type":"linear add","cases":[{"case":"Dead","factor":1.2},{"case":"Live","factor":1},{"case":"CPM-LS","factor":1.2},{"case":"CPM-TEST","factor":1},{"case":"CPM-W16","factor":1}]},{"name":"DSTL4","type":"linear add","cases":[{"case":"Dead","factor":1.2},{"case":"Live","factor":1},{"case":"CPM-LS","factor":1.2},{"case":"CPM-TEST","factor":1},{"case":"CPM-W16","factor":-1}]},{"name":"DSTL5","type":"linear add","cases":[{"case":"Dead","factor":0.9},{"case":"CPM-LS","factor":0.9},{"case":"CPM-W16","factor":1}]},{"name":"DSTL6","type":"linear add","cases":[{"case":"Dead","factor":0.9},{"case":"CPM-LS","factor":0.9},{"case":"CPM-W16","factor":-1}]},{"name":"DSTL7","type":"linear add","cases":[{"case":"Dead","factor":1.3},{"case":"Live","factor":1},{"case":"CPM-LS","factor":1.3},{"case":"CPM-TEST","factor":1},{"case":"CPM-EQ22","factor":1}]},{"name":"DSTL8","type":"linear add","cases":[{"case":"Dead","factor":1.3},{"case":"Live","factor":1},{"case":"CPM-LS","factor":1.3},{"case":"CPM-TEST","factor":1},{"case":"CPM-EQ22","factor":-1}]},{"name":"DSTL9","type":"linear add","cases":[{"case":"Dead","factor":1.3},{"case":"Live","factor":1},{"case":"CPM-LS","factor":1.3},{"case":"CPM-TEST","factor":1},{"case":"CPM-EQUC","factor":1}]},{"name":"DSTL10","type":"linear add","cases":[{"case":"Dead","factor":1.3},{"case":"Live","factor":1},{"case":"CPM-LS","factor":1.3},{"case":"CPM-TEST","factor":1},{"case":"CPM-EQUC","factor":-1}]},{"name":"DSTL11","type":"linear add","cases":[{"case":"Dead","factor":0.8},{"case":"CPM-LS","factor":0.8},{"case":"CPM-EQ22","factor":1}]},{"name":"DSTL12","type":"linear add","cases":[{"case":"Dead","factor":0.8},{"case":"CPM-LS","factor":0.8},{"case":"CPM-EQ22","factor":-1}]},{"name":"DSTL13","type":"linear add","cases":[{"case":"Dead","factor":0.8},{"case":"CPM-LS","factor":0.8},{"case":"CPM-EQUC","factor":1}]},{"name":"DSTL14","type":"linear add","cases":[{"case":"Dead","factor":0.8},{"case":"CPM-LS","factor":0.8},{"case":"CPM-EQUC","factor":-1}]},{"name":"DSTL15","type":"linear add","cases":[{"case":"Dead","factor":1.3},{"case":"Live","factor":1},{"case":"CPM-LS","factor":1.3},{"case":"CPM-TEST","factor":1},{"case":"CPM-RSX","factor":1}]},{"name":"DSTL16","type":"linear add","cases":[{"case":"Dead","factor":1.3},{"case":"Live","factor":1},{"case":"CPM-LS","factor":1.3},{"case":"CPM-TEST","factor":1},{"case":"CPM-RSE","factor":1}]},{"name":"DSTL17","type":"linear add","cases":[{"case":"Dead","factor":0.8},{"case":"CPM-LS","factor":0.8},{"case":"CPM-RSX","factor":1}]},{"name":"DSTL18","type":"linear add","cases":[{"case":"Dead","factor":0.8},{"case":"CPM-LS","factor":0.8},{"case":"CPM-RSE","factor":1}]},{"name":"DSTL19","type":"linear add","cases":[{"case":"Dead","factor":1},{"case":"CPM-SDL","factor":1},{"case":"CPM-LS","factor":1}]},{"name":"DSTL20","type":"linear add","cases":[{"case":"Dead","factor":1},{"case":"Live","factor":1},{"case":"CPM-SDL","factor":1},{"case":"CPM-LS","factor":1},{"case":"CPM-TEST","factor":1}]},{"name":"DCON1","type":"linear add","cases":[{"case":"Dead","factor":1.4},{"case":"CPM-SDL","factor":1.4},{"case":"CPM-LS","factor":1.4}]},{"name":"DCON2","type":"linear add","cases":[{"case":"Dead","factor":1.2},{"case":"Live","factor":1.6},{"case":"CPM-SDL","factor":1.2},{"case":"CPM-LS","factor":1.2},{"case":"CPM-TEST","factor":1.6}]},{"name":"DCON3","type":"linear add","cases":[{"case":"Dead","factor":1.2},{"case":"Live","factor":1},{"case":"CPM-SDL","factor":1.2},{"case":"CPM-LS","factor":1.2},{"case":"CPM-TEST","factor":1},{"case":"CPM-W16","factor":1}]},{"name":"DCON4","type":"linear add","cases":[{"case":"Dead","factor":1.2},{"case":"Live","factor":1},{"case":"CPM-SDL","factor":1.2},{"case":"CPM-LS","factor":1.2},{"case":"CPM-TEST","factor":1},{"case":"CPM-W16","factor":-1}]},{"name":"DCON5","type":"linear add","cases":[{"case":"Dead","factor":0.9},{"case":"CPM-SDL","factor":0.9},{"case":"CPM-LS","factor":0.9},{"case":"CPM-W16","factor":1}]},{"name":"DCON6","type":"linear add","cases":[{"case":"Dead","factor":0.9},{"case":"CPM-SDL","factor":0.9},{"case":"CPM-LS","factor":0.9},{"case":"CPM-W16","factor":-1}]},{"name":"DCON7","type":"linear add","cases":[{"case":"Dead","factor":1.3},{"case":"Live","factor":1},{"case":"CPM-SDL","factor":1.3},{"case":"CPM-LS","factor":1.3},{"case":"CPM-TEST","factor":1},{"case":"CPM-EQ22","factor":1}]},{"name":"DCON8","type":"linear add","cases":[{"case":"Dead","factor":1.3},{"case":"Live","factor":1},{"case":"CPM-SDL","factor":1.3},{"case":"CPM-LS","factor":1.3},{"case":"CPM-TEST","factor":1},{"case":"CPM-EQ22","factor":-1}]},{"name":"DCON9","type":"linear add","cases":[{"case":"Dead","factor":1.3},{"case":"Live","factor":1},{"case":"CPM-SDL","factor":1.3},{"case":"CPM-LS","factor":1.3},{"case":"CPM-TEST","factor":1},{"case":"CPM-EQUC","factor":1}]},{"name":"DCON10","type":"linear add","cases":[{"case":"Dead","factor":1.3},{"case":"Live","factor":1},{"case":"CPM-SDL","factor":1.3},{"case":"CPM-LS","factor":1.3},{"case":"CPM-TEST","factor":1},{"case":"CPM-EQUC","factor":-1}]},{"name":"DCON11","type":"linear add","cases":[{"case":"Dead","factor":0.8},{"case":"CPM-SDL","factor":0.8},{"case":"CPM-LS","factor":0.8},{"case":"CPM-EQ22","factor":1}]},{"name":"DCON12","type":"linear add","cases":[{"case":"Dead","factor":0.8},{"case":"CPM-SDL","factor":0.8},{"case":"CPM-LS","factor":0.8},{"case":"CPM-EQ22","factor":-1}]},{"name":"DCON13","type":"linear add","cases":[{"case":"Dead","factor":0.8},{"case":"CPM-SDL","factor":0.8},{"case":"CPM-LS","factor":0.8},{"case":"CPM-EQUC","factor":1}]},{"name":"DCON14","type":"linear add","cases":[{"case":"Dead","factor":0.8},{"case":"CPM-SDL","factor":0.8},{"case":"CPM-LS","factor":0.8},{"case":"CPM-EQUC","factor":-1}]},{"name":"DCON15","type":"linear add","cases":[{"case":"Dead","factor":1.3},{"case":"Live","factor":1},{"case":"CPM-SDL","factor":1.3},{"case":"CPM-LS","factor":1.3},{"case":"CPM-TEST","factor":1},{"case":"CPM-RSX","factor":1}]},{"name":"DCON16","type":"linear add","cases":[{"case":"Dead","factor":1.3},{"case":"Live","factor":1},{"case":"CPM-SDL","factor":1.3},{"case":"CPM-LS","factor":1.3},{"case":"CPM-TEST","factor":1},{"case":"CPM-RSE","factor":1}]},{"name":"DCON17","type":"linear add","cases":[{"case":"Dead","factor":0.8},{"case":"CPM-SDL","factor":0.8},{"case":"CPM-LS","factor":0.8},{"case":"CPM-RSX","factor":1}]},{"name":"DCON18","type":"linear add","cases":[{"case":"Dead","factor":0.8},{"case":"CPM-SDL","factor":0.8},{"case":"CPM-LS","factor":0.8},{"case":"CPM-RSE","factor":1}]}],"mass_sources":["MSSSRC1"]}
```

### ok: tool design_codes

```json
{"codes":{"steel":"AISC 360-16","concrete":"ACI 318-19","composite":"not in this program","shear_wall":"not in this program","slab":"not in this program"}}
```

### ok: tool assign_group

```json
{"group":"CPM-G1","done":4,"failed":[],"in_group_now":4}
```

### ok: tool assign_group takes an object out

```json
{"group":"CPM-G1","done":1,"failed":[],"in_group_now":3}
```

### ok: tool edit_table gives a table's fields

```json
{"table":"Load Pattern Definitions","key":"Load Pattern Definitions","fields":[{"key":"LoadPat","name":"LoadPat","units":"","about":"Name of the load pattern","editable":true},{"key":"DesignType","name":"DesignType","units":"","about":"This is either Dead, Super Dead, Live, Reducible Live, Quake, Wind, Snow, Other, Vehicle Live, Temperature, Roof Live, Notional, Pattern Live, Wave, Braking, Centrifugal, Friction, Ice, Wind - Live Load, Hor Earth Pr, Ver Earth Pr, Earth Surchr, Downdrag, Vehicle Collision, Vessel Collision, Temp Grad, Settlement, Shrinkage, Creep, Water Pr, LL Surchr, Locked In, Pedestrian LL, Prestress, Hyperstatic, Bouyancy, Stream Flow, Impact, Construction, Wearing Surface, Water DL, Dead Manufacture, Hydrostatic, Passive Earth Pr, Active Earth Pr, Pedestrian LL Reduced, Snow HighAltitude, Euro LoadModel1 Character, Euro LoadModel1 Frequent, Euro LoadModel2, Euro LoadModel3, Euro LoadModel4, SeaState, Permit Veh Live, Vehicle Fatigue, Permit Veh Fatigue, Vehicle Deflection, Train Live.   It is used for determining load case multipliers when the program creates default design load combinations.","editable":true},{"key":"SelfWtMult","name":"SelfWtMult","units":"","about":"The self weight multiplier for the load pattern","editable":true},{"key":"AutoLoad","name":"AutoLoad","units":"","about":"If the Type item is Quake or Wind then this is either None, User or the name of the design code used to create the auto load.","editable":true},{"key":"NotBasePat","name":"NotBasePat","units":"","about":"The notional load base load pattern.  This item only applies when the DesignType item is NOTIONAL.","editable":true},{"key":"NotRatio","name":"NotRatio","units":"","about":"The notional load load ratio.  This item only applies when the DesignType item is NOTIONAL.","editable":true},{"key":"NotDir","name":"NotDir","units":"","about":"This is either Global X or Global Y indicating the notional load pattern direction.  This item only applies when the DesignType item is NOTIONAL.","editable":true},{"key":"GUID","name":"GUID","units":"","about":"The global unique identifier (GUID) for the specified load pattern.","editable":true},{"key":"Notes","name":"Notes","units":"","about":"User notes for the specified load pattern.","editable":true}]}
```

### ok: tool edit_table reads a table's rows

```json
{"table":"Load Pattern Definitions","fields":["LoadPat","DesignType","SelfWtMult","AutoLoad","NotBasePat","NotRatio","NotDir","GUID","Notes"],"rows_total":13,"read_note":null,"rows":[["Dead","Dead","1","","","","","069807f2-c7e1-46d7-a051-f7cd2c95dab9",""],["CPM-BYHAND","Other","0","","","","","a655c5dc-33f6-48cc-bc38-9afce5aded67",""],["CPM-TEST","Live","0","","","","","aeb92c81-4905-42d2-ace8-0900856b5abf",""],["Live","Live","0","","","","","d7f5f22d-9757-49eb-94a4-659f417de99d",""],["CPM-SDL","Super Dead","0","","","","","cd4a746a-517a-4616-a6fe-f0b3ff548ce2",""],["CPM-TEMP","Temperature","0","","","","","11c1176d-c49a-4ccd-8b5a-e6697d33a606",""],["CPM-EQ22","Quake","0","None","","","","62a226d0-e52b-4b80-a4e6-bc8d67076bd3",""],["CPM-EQUC","Quake","0","None","","","","981b4a8a-6336-4fc3-b81e-ad77d961a467",""],["CPM-W16","Wind","0","None","","","","03fe930f-2a06-4658-9db9-1ed7f279a8f7",""],["CPM-NOTX","Notional","0","","None","","","5819060e-e7f6-418a-8cb2-4bd4c994f990",""],["CPM-PTT","Prestress","0","","","","","9ea35499-9171-45fe-a8b2-a1220adc47b1",""],["CPM-PTF","Prestress","0","","","","","cac5c94e-107d-42af-ab2e-22d0814bbc9d",""],["CPM-ASGL","Other","0","","","","","9dc757a1-ffa9-4ec7-a5dc-ca20914a2f78",""]]}
```

### ok: tool edit_table updates a row, read back (5 s)

```json
{"table":"Load Pattern Definitions","rows_changed":1,"applied":true,"set":["CPM-SDL: 0.5"],"note":"Set through SAP2000's API (LoadPatterns.SetSelfWTMultiplier): SAP2000 does not take this table back for a model with loads."}
```

### ok: tool edit_table sets the row back (3 s)

```json
{"table":"Load Pattern Definitions","rows_changed":1,"applied":true,"set":["CPM-SDL: 0"],"note":"Set through SAP2000's API (LoadPatterns.SetSelfWTMultiplier): SAP2000 does not take this table back for a model with loads."}
```

### ok: tool edit_table says no to deleting rows that are not there

```json
refused as it should: No row of Load Pattern Definitions matches. Read it with action 'read' first.
```

### ok: tool find_instabilities on the scratch model (1 s)

```json
{"summary":"1 error(s) would stop the analysis or make it unstable, and 0 warning(s). Fix the errors first: the list starts with them.","errors":1,"warnings":0,"checked":{"in":"SAP2000","joints":45,"frames":71,"areas":13,"parts":3,"stiffness_check":true,"equations":126},"findings":[{"level":"error","check":"cases","message":"Load case '~TorsionCPM-RSE' applies load pattern '', which is not defined.","fix":"Define '', or take it out of '~TorsionCPM-RSE' (Define > Load Cases).","objects":[],"at":[]}],"notes":[],"next":"Fix the errors (each says how), then check again before running the analysis.","seconds":1.4}
```

### ok: tool define_function, a spectrum of user points

```json
{"done":"The response spectrum function CPM-FN-RS in SAP2000, 3 user points.","name":"CPM-FN-RS","points":3,"damping":0.05,"first":[0,0.2],"last":[2,0.15],"peak":0.5,"table":"Function - Response Spectrum - User","table_row":{"Name":"CPM-FN-RS","Period":"0","Accel":"0.2","FuncDamp":"0.05"}}
```

### ok: tool define_function, a sine as user points

```json
{"done":"The time history function CPM-FN-TH in SAP2000, 17 user points.","name":"CPM-FN-TH","points":17,"first":[0,0],"last":[1,-0],"table":"Function - Time History - User","table_row":{"Name":"CPM-FN-TH","Time":"0","Value":"0"}}
```

### ok: tool define_function lists the program's own time history types

```json
{"program":"SAP2000","kind":"history","types":["Cosine","Ramp","Sawtooth","Sine","Triangular","UserPeriodic","Matched to Response Spectrum"]}
```

### FAIL: tool define_function, the program's own Sine

```
ToolInputException: SAP2000's Sine has no parameter Period. values needs SineP too: nothing of a code is filled in by default. Func.FuncTH.SetSine's parameters: SineP (double), SineSteps (int), SineCycles (int), SineAmp (double). A choice is given by its number in the API; the answer reads the function back in the program's own words (table_row), to check against the form.
```

### ok: tool set_mass_source

```json
{"mass_source":"CPM-MS","loads":["CPM-SDL x 1"],"from_elements":true,"from_loads":["CPM-SDL"],"is_default":true}
```

### ok: tool set_modal_case

```json
{"case":"CPM-MODAL","type":"eigen","set":"through the API","max_modes":6,"min_modes":1}
```

### ok: tool assign_diaphragm

```json
{"diaphragms":[{"diaphragm":"CPM-D-1","z":3,"joints":4},{"diaphragm":"CPM-D-2","z":3.2,"joints":7},{"diaphragm":"CPM-D-3","z":6.4,"joints":9},{"diaphragm":"CPM-D-4","z":9.6,"joints":9},{"diaphragm":"CPM-D-5","z":12.7,"joints":4}],"joints_done":33}
```

### ok: tool add_seismic_load, a user coefficient

```json
{"pattern":"CPM-ELFX","method":"user","direction":"x","dir_flag":1,"read_back":{"DirFlag":1,"Eccen":0.05,"UserZ":false,"TopZ":0,"BottomZ":0,"C":0.1,"K":1},"note":"SAP2000 computes the loads when the analysis runs. Check them in its Load Patterns > Modify Lateral Load."}
```

### FAIL: tool add_seismic_load, ASCE 7-16

```
EtabsException: SAP2000 could not set CPM-ELFY to ASCE 7-16: AutoSeismic has no method SetASCE716 in this version. Find it with search_api.
```

### ok: tool add_seismic_load says no to a pattern of another type

```json
refused as it should: The load pattern CPM-SDL is there as Super Dead: give another name for the seismic load.
```

### ok: tool add_response_spectrum

```json
{"function":"CPM-ASCE716","case":"CPM-RS","modal_case":"CPM-MODAL","fa":1.1,"fv":1.9,"sds":0.7333,"sd1":0.5067,"points":65,"scale_factor":1.225831,"directions":["U1"],"read_back":{"loads":["U1"],"functions":["CPM-ASCE716"],"scale_factors":[1.22583125]},"warning":"ASCE 7-16 11.4.8 requires a site-specific ground motion hazard analysis for site class D with S1 = 0.4 (0.2 or more), unless one of its exceptions applies (for site class D, ELF with Cs by Eq. 12.8-2 up to T = 1.5 Ts and 1.5 times Eq. 12.8-3 or 12.8-4 above; Supplement 3 instead raises SM1 by 50%). The table's Fa and Fv are then only for Ts and the exceptions: confirm with the engineer which applies before using these loads."}
```

### ok: SAP2000 analyses the model with the seismic loads, the spectrum and the mass source (17 s)

```json
analysed
```

### ok: tool analysis_status

```json
{"locked":true,"cases":[{"case":"Modal","status":"finished"},{"case":"Dead","status":"finished"},{"case":"Live","status":"finished"},{"case":"CPM-SDL","status":"finished"},{"case":"CPM-RSX","status":"finished"},{"case":"CPM-THX","status":"finished"},{"case":"CPM-NLS","status":"finished"},{"case":"CPM-BUCK","status":"finished"},{"case":"CPM-TEMP","status":"finished"},{"case":"CPM-EQ22","status":"finished"},{"case":"CPM-EQUC","status":"finished"},{"case":"CPM-W16","status":"finished"},{"case":"CPM-NOTX","status":"finished"},{"case":"CPM-LS","status":"finished"},{"case":"CPM-RSE","status":"finished"},{"case":"CPM-CNV-NL","status":"finished"},{"case":"CPM-PTT","status":"finished"},{"case":"CPM-PTF","status":"finished"},{"case":"CPM-ASGL","status":"finished"},{"case":"CPM-MOVE","status":"finished"},{"case":"CPM-TEST","status":"finished"},{"case":"CPM-PUSH","status":"not finished"},{"case":"CPM-MHL","status":"finished"},{"case":"CPM-BYHAND","status":"finished"},{"case":"CPM-MODAL","status":"finished"},{"case":"CPM-ELFX","status":"finished"},{"case":"CPM-ELFY","status":"finished"},{"case":"CPM-RS","status":"finished"},{"case":"~TorsionCPM-RSX","status":"finished"},{"case":"~TorsionCPM-RSE","status":"finished"}],"finished":29,"set_to_run":["Modal","Dead","Live","CPM-SDL","CPM-RSX","CPM-THX","CPM-NLS","CPM-BUCK","CPM-TEMP","CPM-EQ22","CPM-EQUC","CPM-W16","CPM-NOTX","CPM-LS","CPM-RSE","CPM-CNV-NL","CPM-PTT","CPM-PTF","CPM-ASGL","CPM-MOVE","CPM-TEST","CPM-PUSH","CPM-MHL","CPM-BYHAND","CPM-MODAL","CPM-ELFX","CPM-ELFY","CPM-RS","~TorsionCPM-RSX","~TorsionCPM-RSE"]}
```

### ok: tool set_run_cases leaves a case out

```json
{"locked":true,"cases":[{"case":"Modal","status":"finished"},{"case":"Dead","status":"finished"},{"case":"Live","status":"finished"},{"case":"CPM-SDL","status":"finished"},{"case":"CPM-RSX","status":"finished"},{"case":"CPM-THX","status":"finished"},{"case":"CPM-NLS","status":"finished"},{"case":"CPM-BUCK","status":"finished"},{"case":"CPM-TEMP","status":"finished"},{"case":"CPM-EQ22","status":"finished"},{"case":"CPM-EQUC","status":"finished"},{"case":"CPM-W16","status":"finished"},{"case":"CPM-NOTX","status":"finished"},{"case":"CPM-LS","status":"finished"},{"case":"CPM-RSE","status":"finished"},{"case":"CPM-CNV-NL","status":"finished"},{"case":"CPM-PTT","status":"finished"},{"case":"CPM-PTF","status":"finished"},{"case":"CPM-ASGL","status":"finished"},{"case":"CPM-MOVE","status":"finished"},{"case":"CPM-TEST","status":"finished"},{"case":"CPM-PUSH","status":"not finished"},{"case":"CPM-MHL","status":"finished"},{"case":"CPM-BYHAND","status":"finished"},{"case":"CPM-MODAL","status":"finished"},{"case":"CPM-ELFX","status":"finished"},{"case":"CPM-ELFY","status":"finished"},{"case":"CPM-RS","status":"finished"},{"case":"~TorsionCPM-RSX","status":"finished"},{"case":"~TorsionCPM-RSE","status":"finished"}],"finished":29,"set_to_run":["Modal","Dead","Live","CPM-SDL","CPM-RSX","CPM-THX","CPM-NLS","CPM-BUCK","CPM-TEMP","CPM-EQ22","CPM-EQUC","CPM-W16","CPM-NOTX","CPM-LS","CPM-RSE","CPM-CNV-NL","CPM-PTT","CPM-PTF","CPM-ASGL","CPM-MOVE","CPM-TEST","CPM-PUSH","CPM-MHL","CPM-BYHAND","CPM-MODAL","CPM-ELFX","CPM-ELFY","CPM-RS","~TorsionCPM-RSX"]}
```

### ok: tool set_run_cases runs every case again

```json
{"locked":true,"cases":[{"case":"Modal","status":"finished"},{"case":"Dead","status":"finished"},{"case":"Live","status":"finished"},{"case":"CPM-SDL","status":"finished"},{"case":"CPM-RSX","status":"finished"},{"case":"CPM-THX","status":"finished"},{"case":"CPM-NLS","status":"finished"},{"case":"CPM-BUCK","status":"finished"},{"case":"CPM-TEMP","status":"finished"},{"case":"CPM-EQ22","status":"finished"},{"case":"CPM-EQUC","status":"finished"},{"case":"CPM-W16","status":"finished"},{"case":"CPM-NOTX","status":"finished"},{"case":"CPM-LS","status":"finished"},{"case":"CPM-RSE","status":"finished"},{"case":"CPM-CNV-NL","status":"finished"},{"case":"CPM-PTT","status":"finished"},{"case":"CPM-PTF","status":"finished"},{"case":"CPM-ASGL","status":"finished"},{"case":"CPM-MOVE","status":"finished"},{"case":"CPM-TEST","status":"finished"},{"case":"CPM-PUSH","status":"not finished"},{"case":"CPM-MHL","status":"finished"},{"case":"CPM-BYHAND","status":"finished"},{"case":"CPM-MODAL","status":"finished"},{"case":"CPM-ELFX","status":"finished"},{"case":"CPM-ELFY","status":"finished"},{"case":"CPM-RS","status":"finished"},{"case":"~TorsionCPM-RSX","status":"finished"},{"case":"~TorsionCPM-RSE","status":"finished"}],"finished":29,"set_to_run":["Modal","Dead","Live","CPM-SDL","CPM-RSX","CPM-THX","CPM-NLS","CPM-BUCK","CPM-TEMP","CPM-EQ22","CPM-EQUC","CPM-W16","CPM-NOTX","CPM-LS","CPM-RSE","CPM-CNV-NL","CPM-PTT","CPM-PTF","CPM-ASGL","CPM-MOVE","CPM-TEST","CPM-PUSH","CPM-MHL","CPM-BYHAND","CPM-MODAL","CPM-ELFX","CPM-ELFY","CPM-RS","~TorsionCPM-RSX","~TorsionCPM-RSE"]}
```

### ok: tool scale_response_spectrum compares

```json
{"rs_base_shear":214.438,"elf_base_shear":339.28,"target":1,"rs_over_elf":0.632,"passes":false,"scale_needed":1.5822,"applied":false}
```

### ok: tool scale_response_spectrum scales (2 s)

```json
{"rs_base_shear":214.438,"elf_base_shear":339.28,"target":1,"rs_over_elf":0.632,"passes":false,"scale_needed":1.5822,"applied":true,"scale_factors_now":[1.939493],"note":"The case is scaled and the results were deleted: run the analysis again."}
```

### ok: tool add_wind_load

```json
{"pattern":"CPM-WX","code":"ASCE 7-16","read_back":{"ExposureFrom":1,"DirAngle":0,"Cpw":0.8,"Cpl":0.5,"ASCECase":5,"ASCEe1":0.15,"ASCEe2":0.15,"UserZ":false,"TopZ":12.7,"BottomZ":0,"WindSpeed":110,"ExposureType":2,"Kzt":1,"GustFactor":0.85,"Kd":0.85,"SolidGrossRatio":0,"UserExposure":false},"note":"SAP2000 computes the wind loads when the analysis runs, from the extents of the diaphragms or of the model."}
```

### ok: tool lateral_codes lists SAP2000's seismic codes

```json
{"kind":"Seismic","program":"SAP2000","codes":["AS 1170 2007","BOCA96","Chinese 2010","Dominican Republic R-001","Eurocode8 2004","IBC2003","IBC2006","IBC2009","IBC2012","ASCE 7-16","IS1893:2002","IS 1893:2016","ITALIAN NTC 2018","ITALIAN NTC 2008","TCVN 9386-2012","KBC 2009","KBC 2016","KDS 41 17 00-2019","NBCC 2015","NBCC 2010","NBCC 2005","NBCC95","NEHRP97","NZS 1170 2004","TSC 2007","TSC-2018","UBC94","UBC97","UBC97 Isolated","User Coefficient","User Loads"],"count":31}
```

### ok: tool lateral_codes gives the inputs of seismic AS 1170 2007

```json
{"kind":"Seismic","code":"AS 1170 2007","table":"Auto Seismic - AS 1170 2007","inputs":[{"key":"LoadPat","name":"LoadPat","units":"","about":"Label of the load pattern to which the specified auto seismic load applies"},{"key":"Dir","name":"Dir","units":"","about":"This item is either X or Y indicating the global direction in which the specified auto seismic load acts."},{"key":"PercentEcc","name":"PercentEcc","units":"","about":"The percentage eccentricity applicable to all rigid diaphragms.  This item only applies if the Dir item indicates that there is eccentricity.  Note that if the EccOverride item is Yes, then this eccentricity may be overwritten for some diaphragms."},{"key":"PeriodCalc","name":"PeriodCalc","units":"","about":"This item indicates the method used to determine the building period for use in calculating the magnitude of the auto seismic load.  It is either Approximate, Prog Calc (short for program calculated), or User."},{"key":"kt","name":"kt","units":"","about":"The kt factor used in calculating the building period"},{"key":"UserT","name":"UserT","units":"Sec","about":"The user-defined value of the building period used in calculating the magnitude of the auto seismic load"},{"key":"UserZ","name":"UserZ","units":"","about":"This item is Yes if the TopZ and BotZ items are specified by the user.  It is No if these items are automatically calculated by the program.  The program calculated values put TopZ at the maximum global Z-coordinate found for all point objects in the structure and BotZ at the minimum global Z-coordinate."},{"key":"MaxZ","name":"MaxZ","units":"m","about":"The global Z-coordinate at the highest level where auto seismic loads are applied.  This item only applies when the Z values are user defined."},{"key":"MinZ","name":"MinZ","units":"m","about":"The global Z-coordinate at the lowest level where auto seismic loads are applied.  This item only applies when the Z values are user defined."},{"key":"SiteClass","name":"SiteClass","units":"","about":"This is either A, B, C, D or E indicating the Site Sub Soil Class "},{"key":"ProbFact","name":"ProbFact","units":"","about":"The AS 1170.4 2007 probability factor, kp, specified in Table 3.1"},{"key":"HazFact","name":"HazFact","units":"","about":"The AS 1170.4 2007 hazard factor, Z, specified in Table 3.2"},{"key":"StPerFact","name":"StPerFact","units":"","about":"The AS 1170.4 2007 structure performance factor, Sp, specified in Table 6.5"},{"key":"StDucFact","name":"StDucFact","units":"","about":"The AS 1170.4 2007 structure ductility factor, u, specified in Table 6.5"}]}
```

### ok: tool set_lateral_load, seismic AS 1170 2007 (1 s)

```json
{"pattern":"CPM-AUTO-S","kind":"Seismic","code":"AS 1170 2007","table":"Auto Seismic - AS 1170 2007","set_by":"LoadPatterns.AutoSeismic.SetAS11702007","read_back":{"DirFlag":1,"Eccen":0.05,"PeriodFlag":1,"Ct":1,"UserT":0,"UserZ":false,"TopZ":0,"BottomZ":0,"AS2007SiteClass":3,"AS2007Kp":1,"AS2007Z":0.08,"AS2007Sp":0.77,"AS2007Mu":2},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Seismic - AS 1170 2007'."}
```

### ok: tool set_lateral_load, seismic BOCA96

```json
{"pattern":"CPM-AUTO-S","kind":"Seismic","code":"BOCA96","table":"Auto Seismic - BOCA96","set_by":"LoadPatterns.AutoSeismic.SetBOCA96","read_back":{"DirFlag":1,"Eccen":0.05,"PeriodFlag":1,"Ct":1,"UserT":0,"UserZ":false,"TopZ":0,"BottomZ":0,"BOCA96Aa":0.1,"BOCA96Av":0.1,"BOCA96S":1,"BOCA96R":8},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Seismic - BOCA96'."}
```

### ok: tool set_lateral_load, seismic Chinese 2010

```json
{"pattern":"CPM-AUTO-S","kind":"Seismic","code":"Chinese 2010","table":"Auto Seismic - Chinese 2010","set_by":"LoadPatterns.AutoSeismic.SetChinese2010","read_back":{"DirFlag":1,"Eccen":0.05,"PeriodFlag":2,"UserT":0,"UserZ":false,"TopZ":0,"BottomZ":0,"JGJ32002AlphaMax":0.16,"JGJ32002SI":4,"JGJ32002DampRatio":0.05,"JGJ32002Tg":0.4,"JGJ32002PTDF":1,"EnhancementFactor":1},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Seismic - Chinese 2010'."}
```

### ok: tool set_lateral_load, seismic Dominican Republic R-001 (10 s)

```json
{"pattern":"CPM-AUTO-S","kind":"Seismic","code":"Dominican Republic R-001","table":"Auto Seismic - Dominican Republic R-001","set_by":"the tables 'Load Pattern Definitions' and 'Auto Seismic - Dominican Republic R-001', in one import (SAP2000's API has no call for this code)","read_back":{"LoadPat":"CPM-AUTO-S","Dir":"X","PercentEcc":"0.05","PeriodCalc":"Prog Calc","MaxZ":"","MinZ":"","Ss":"1.55","S1":"0.75","Fa":"1","Fv":"1.3","UseCoeff":"1"},"note":"SAP2000 filled in its own defaults for the inputs not given. It computes the story forces when the analysis runs.","saved_before_edit":"The model was saved as cpm-field-test-ef97e9.sdb just before the import, so that it could be opened again if SAP2000 lost a pattern. Tell the engineer that the file was saved.","unlocked":null,"second_sap2000":null}
```

### ok: tool set_lateral_load, seismic Eurocode8 2004

```json
{"pattern":"CPM-AUTO-S","kind":"Seismic","code":"Eurocode8 2004","table":"Auto Seismic - Eurocode8 2004","set_by":"LoadPatterns.AutoSeismic.SetEurocode82004_1","read_back":{"DirFlag":1,"Eccen":0.05,"PeriodFlag":1,"Ct":1,"UserT":0,"UserZ":false,"TopZ":0,"BottomZ":0,"EURO2004Country":1,"EURO2004SpectrumType":1,"EURO2004GroundType":1,"EURO2004Ag":0.25,"EURO2004S":1,"EURO2004Tb":0.15,"EURO2004Tc":0.4,"EURO2004Td":2,"EURO2004Beta":0.2,"EURO2004Q":4,"EURO2004Lambda":1},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Seismic - Eurocode8 2004'."}
```

### ok: tool set_lateral_load, seismic IBC2003

```json
{"pattern":"CPM-AUTO-S","kind":"Seismic","code":"IBC2003","table":"Auto Seismic - IBC2003","set_by":"LoadPatterns.AutoSeismic.SetIBC2003","read_back":{"DirFlag":1,"Eccen":0.05,"PeriodFlag":1,"Ct":1,"UserT":0,"UserZ":false,"TopZ":0,"BottomZ":0,"Sg":1,"SeismicCoeffFlag":1,"Site":4,"Ss":1,"S1":0.4,"Fa":1.1,"Fv":1.6,"R":8,"Omega":3,"Cd":1},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Seismic - IBC2003'."}
```

### ok: tool set_lateral_load, seismic IBC2006

```json
{"pattern":"CPM-AUTO-S","kind":"Seismic","code":"IBC2006","table":"Auto Seismic - IBC2006","set_by":"LoadPatterns.AutoSeismic.SetIBC2006","read_back":{"DirFlag":1,"Eccen":0.05,"PeriodFlag":1,"CtType":1,"UserT":0,"UserZ":false,"TopZ":0,"BottomZ":0,"R":8,"Omega":3,"Cd":1,"I":1,"IBC2006Option":2,"Latitude":0,"Longitude":0,"ZipCode":"","Ss":1.5,"S1":0.6,"Tl":8,"SiteClass":4,"Fa":1,"Fv":1.5},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Seismic - IBC2006'."}
```

### ok: tool set_lateral_load, seismic IBC2009

```json
{"pattern":"CPM-AUTO-S","kind":"Seismic","code":"IBC2009","table":"Auto Seismic - IBC2009","set_by":"LoadPatterns.AutoSeismic.SetIBC2009","read_back":{"DirFlag":1,"Eccen":0.05,"PeriodFlag":1,"CtType":1,"UserT":0,"UserZ":false,"TopZ":0,"BottomZ":0,"R":8,"Omega":3,"Cd":1,"I":1,"IBC2009Option":2,"Latitude":0,"Longitude":0,"ZipCode":"","Ss":1.5,"S1":0.6,"Tl":8,"SiteClass":4,"Fa":1,"Fv":1.5},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Seismic - IBC2009'."}
```

### ok: tool set_lateral_load, seismic IBC2012

```json
{"pattern":"CPM-AUTO-S","kind":"Seismic","code":"IBC2012","table":"Auto Seismic - IBC2012","set_by":"LoadPatterns.AutoSeismic.SetIBC2012","read_back":{"DirFlag":1,"Eccen":0.05,"PeriodFlag":1,"CtType":1,"UserT":0,"UserZ":false,"TopZ":0,"BottomZ":0,"R":8,"Omega":3,"Cd":1,"I":1,"IBC2012Option":2,"Latitude":0,"Longitude":0,"ZipCode":"","Ss":1.5,"S1":0.6,"Tl":8,"SiteClass":4,"Fa":1,"Fv":1.5},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Seismic - IBC2012'."}
```

### FAIL: tool set_lateral_load, seismic ASCE 7-16

```
EtabsException: SAP2000 refused to give CPM-AUTO-S the seismic code ASCE 7-16 (SetASCE716_1: not in this version; SetASCE716: not in this version). In SAP2000: Define > Load Patterns, choose ASCE 7-16 as CPM-AUTO-S's Auto Lateral Load.
```

### ok: tool set_lateral_load, seismic IS1893:2002

```json
{"pattern":"CPM-AUTO-S","kind":"Seismic","code":"IS1893:2002","table":"Auto Seismic - IS1893:2002","set_by":"LoadPatterns.AutoSeismic.SetIS1893_2002","read_back":{"DirFlag":1,"Eccen":0.05,"PeriodFlag":1,"Ct":1,"UserT":0,"UserZ":false,"TopZ":0,"BottomZ":0,"INZFlag":1,"INZ":0.24,"INS":2,"INI":1,"INR":5},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Seismic - IS1893:2002'."}
```

### ok: tool set_lateral_load, seismic IS 1893:2016 (8 s)

```json
{"pattern":"CPM-AUTO-S","kind":"Seismic","code":"IS 1893:2016","table":"Auto Seismic - IS 1893:2016","set_by":"the tables 'Load Pattern Definitions' and 'Auto Seismic - IS 1893:2016', in one import (SAP2000's API has no call for this code)","read_back":{"LoadPat":"CPM-AUTO-S","Dir":"X","PercentEcc":"0.05","PeriodCalc":"Prog Calc","Ct":"0.035","UserT":"","UserZ":"No","MaxZ":"","MinZ":"","ZCode":"0.36","ZUser":"","SoilType":"II","I":"1","R":"5"},"note":"SAP2000 filled in its own defaults for the inputs not given. It computes the story forces when the analysis runs.","saved_before_edit":"The model was saved as cpm-field-test-ef97e9.sdb just before the import, so that it could be opened again if SAP2000 lost a pattern. Tell the engineer that the file was saved.","unlocked":null,"second_sap2000":null}
```

### ok: tool set_lateral_load, seismic ITALIAN NTC 2018

```json
{"pattern":"CPM-AUTO-S","kind":"Seismic","code":"ITALIAN NTC 2018","table":"Auto Seismic - ITALIAN NTC 2018","set_by":"LoadPatterns.AutoSeismic.SetNTC2018","read_back":{"DirFlag":1,"Eccen":0.05,"PeriodFlag":1,"UserT":0,"UserZ":false,"TopZ":0,"BottomZ":0,"ParamsOption":2,"Latitude":45.95721,"Longitude":12.661589,"Island":1,"LimitState":2,"UsageClass":2,"NomLife":50,"PeakAccel":0.0558,"F0":2.7,"Tcs":0.4,"SpecType":1,"SoilType":1,"Topography":1,"hRatio":1,"Damping":5,"q":1,"lambda":1},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Seismic - ITALIAN NTC 2018'."}
```

### ok: tool set_lateral_load, seismic ITALIAN NTC 2008

```json
{"pattern":"CPM-AUTO-S","kind":"Seismic","code":"ITALIAN NTC 2008","table":"Auto Seismic - ITALIAN NTC 2008","set_by":"LoadPatterns.AutoSeismic.SetNTC2008","read_back":{"DirFlag":1,"Eccen":0.05,"PeriodFlag":1,"C1Type":1,"UserT":0,"UserZ":false,"TopZ":0,"BottomZ":0,"ParamsOption":2,"Latitude":45.95721,"Longitude":12.661589,"Island":1,"LimitState":2,"UsageClass":2,"NomLife":50,"PeakAccel":0.0558,"F0":2.7,"Tcs":0.4,"SpecType":1,"SoilType":1,"Topography":1,"hRatio":1,"Damping":5,"q":1,"lambda":1},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Seismic - ITALIAN NTC 2008'."}
```

### ok: tool set_lateral_load, seismic TCVN 9386-2012 (8 s)

```json
{"pattern":"CPM-AUTO-S","kind":"Seismic","code":"TCVN 9386-2012","table":"Auto Seismic - TCVN 9386-2012","set_by":"the tables 'Load Pattern Definitions' and 'Auto Seismic - TCVN 9386-2012', in one import (SAP2000's API has no call for this code)","read_back":{"LoadPat":"CPM-AUTO-S","Dir":"X","PercentEcc":"0.05","PeriodCalc":"Prog Calc","Ct":"","UserT":"","UserZ":"No","MaxZ":"","MinZ":"","Ag":"0.4","GroundType":"B","SoilFact":"1.2","Tb":"0.15","Tc":"0.5","Td":"2","LBFact":"0.2","BehaveFact":"2","CorrFact":"1"},"note":"SAP2000 filled in its own defaults for the inputs not given. It computes the story forces when the analysis runs.","saved_before_edit":"The model was saved as cpm-field-test-ef97e9.sdb just before the import, so that it could be opened again if SAP2000 lost a pattern. Tell the engineer that the file was saved.","unlocked":null,"second_sap2000":null}
```

### ok: tool set_lateral_load, seismic KBC 2009 (8 s)

```json
{"pattern":"CPM-AUTO-S","kind":"Seismic","code":"KBC 2009","table":"Auto Seismic - KBC 2009","set_by":"the tables 'Load Pattern Definitions' and 'Auto Seismic - KBC 2009', in one import (SAP2000's API has no call for this code)","read_back":{"LoadPat":"CPM-AUTO-S","Dir":"X","PercentEcc":"0.05","PeriodCalc":"Prog Calc","CtAndX":"0.085m, 0.75","UserT":"","UserZ":"No","MaxZ":"","MinZ":"","R":"8","Omega":"3","Cd":"5.5","I":"1","Ss":"2.29","S1":"0.869","SiteClass":"SB","Fa":"1","Fv":"1"},"note":"SAP2000 filled in its own defaults for the inputs not given. It computes the story forces when the analysis runs.","saved_before_edit":"The model was saved as cpm-field-test-ef97e9.sdb just before the import, so that it could be opened again if SAP2000 lost a pattern. Tell the engineer that the file was saved.","unlocked":null,"second_sap2000":null}
```

### ok: tool set_lateral_load, seismic KBC 2016 (8 s)

```json
{"pattern":"CPM-AUTO-S","kind":"Seismic","code":"KBC 2016","table":"Auto Seismic - KBC 2016","set_by":"the tables 'Load Pattern Definitions' and 'Auto Seismic - KBC 2016', in one import (SAP2000's API has no call for this code)","read_back":{"LoadPat":"CPM-AUTO-S","Dir":"X","PercentEcc":"0.05","PeriodCalc":"Prog Calc","CtAndX":"0.085m, 0.75","UserT":"","UserZ":"No","MaxZ":"","MinZ":"","R":"8","Omega":"3","Cd":"5.5","I":"1","SoilDepth":">= 20 m","Ss":"2.29","S1":"0.869","SiteClass":"SB","Fa":"1","Fv":"1"},"note":"SAP2000 filled in its own defaults for the inputs not given. It computes the story forces when the analysis runs.","saved_before_edit":"The model was saved as cpm-field-test-ef97e9.sdb just before the import, so that it could be opened again if SAP2000 lost a pattern. Tell the engineer that the file was saved.","unlocked":null,"second_sap2000":null}
```

### ok: tool set_lateral_load, seismic KDS 41 17 00-2019 (8 s)

```json
{"pattern":"CPM-AUTO-S","kind":"Seismic","code":"KDS 41 17 00-2019","table":"Auto Seismic - KDS 41 17 00-2019","set_by":"the tables 'Load Pattern Definitions' and 'Auto Seismic - KDS 41 17 00-2019', in one import (SAP2000's API has no call for this code)","read_back":{"LoadPat":"CPM-AUTO-S","Dir":"X","PercentEcc":"0.05","PeriodCalc":"Prog Calc","CtAndX":"0.0466m, 0.9","UserT":"","UserZ":"No","MaxZ":"","MinZ":"","R":"8","Omega":"3","Cd":"5.5","I":"1","SeismicZone":"I","SWAVE":"Yes","S":"2.29","SiteClass":"S2","Fa":"1","Fv":"1"},"note":"SAP2000 filled in its own defaults for the inputs not given. It computes the story forces when the analysis runs.","saved_before_edit":"The model was saved as cpm-field-test-ef97e9.sdb just before the import, so that it could be opened again if SAP2000 lost a pattern. Tell the engineer that the file was saved.","unlocked":null,"second_sap2000":null}
```

### ok: tool set_lateral_load, seismic NBCC 2015

```json
{"pattern":"CPM-AUTO-S","kind":"Seismic","code":"NBCC 2015","table":"Auto Seismic - NBCC 2015","set_by":"LoadPatterns.AutoSeismic.SetNBCC2015","read_back":{"DirFlag":1,"Eccen":0.05,"CtType":2,"PeriodFlag":1,"UserT":0,"UserZ":false,"TopZ":0,"BottomZ":0,"PGA":0.3,"S02":0.6,"S05":0.4,"S1":0.4,"S2":0.1,"S5":0.04,"S10":0.02,"SiteClass":4,"F02":1,"F05":1.2,"F1":1.31,"F2":1.36,"F5":1.41,"F10":1.37,"I":1,"Mv":1,"Rd":4,"Ro":1.7},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Seismic - NBCC 2015'."}
```

### ok: tool set_lateral_load, seismic NBCC 2010

```json
{"pattern":"CPM-AUTO-S","kind":"Seismic","code":"NBCC 2010","table":"Auto Seismic - NBCC 2010","set_by":"LoadPatterns.AutoSeismic.SetNBCC2010","read_back":{"DirFlag":1,"Eccen":0.05,"CtType":2,"PeriodFlag":1,"UserT":0,"UserZ":false,"TopZ":0,"BottomZ":0,"PGA":0.3,"S02":0.6,"S05":0.4,"S1":0.4,"S2":0.1,"S4":0.05,"SiteClass":4,"Fa":1.16,"Fv":1.1,"I":1,"Mv":1,"Rd":4,"Ro":1.7},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Seismic - NBCC 2010'."}
```

### ok: tool set_lateral_load, seismic NBCC 2005

```json
{"pattern":"CPM-AUTO-S","kind":"Seismic","code":"NBCC 2005","table":"Auto Seismic - NBCC 2005","set_by":"LoadPatterns.AutoSeismic.SetNBCC2005","read_back":{"DirFlag":1,"Eccen":0.05,"CtType":2,"PeriodFlag":1,"UserT":0,"UserZ":false,"TopZ":0,"BottomZ":0,"PGA":0.3,"S02":0.6,"S05":0.4,"S1":0.4,"S2":0.1,"SiteClass":4,"Fa":1.16,"Fv":1.1,"I":1,"Mv":1,"Rd":4,"Ro":1.7},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Seismic - NBCC 2005'."}
```

### ok: tool set_lateral_load, seismic NBCC95

```json
{"pattern":"CPM-AUTO-S","kind":"Seismic","code":"NBCC95","table":"Auto Seismic - NBCC95","set_by":"LoadPatterns.AutoSeismic.SetNBCC95","read_back":{"DirFlag":1,"Eccen":0.05,"PFlag":1,"Ds":0,"PeriodFlag":1,"UserT":0,"UserZ":false,"TopZ":0,"BottomZ":0,"Za":4,"Zv":4,"ZvFlag":1,"Zvr":0.2,"I":1,"F":1,"R":8},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Seismic - NBCC95'."}
```

### ok: tool set_lateral_load, seismic NEHRP97

```json
{"pattern":"CPM-AUTO-S","kind":"Seismic","code":"NEHRP97","table":"Auto Seismic - NEHRP97","set_by":"LoadPatterns.AutoSeismic.SetNEHRP97","read_back":{"DirFlag":1,"Eccen":0.05,"PeriodFlag":1,"Ct":1,"UserT":0,"UserZ":false,"TopZ":0,"BottomZ":0,"NEHRP97Sg":1,"NEHRP97SeismicCoeffFlag":1,"NEHRP97Site":4,"NEHRP97Ss":1,"NEHRP97S1":0.4,"NEHRP97Fa":1,"NEHRP97Fv":1.4,"NEHRP97R":8},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Seismic - NEHRP97'."}
```

### ok: tool set_lateral_load, seismic NZS 1170 2004

```json
{"pattern":"CPM-AUTO-S","kind":"Seismic","code":"NZS 1170 2004","table":"Auto Seismic - NZS 1170 2004","set_by":"LoadPatterns.AutoSeismic.SetNZS11702004_2","read_back":{"DirFlag":1,"Eccen":0.05,"PeriodFlag":2,"UserT":0,"UserZ":false,"TopZ":0,"BottomZ":0,"NZS2004SiteClass":3,"NZS2004Z":0.4,"NZS2004R":1.3,"NZS2004Dist":20,"NZS2004Sp":0.7,"NZS2004Mu":3,"NZS2004ConsiderTSite":false,"NZS2004TSite":1,"NZS2004ConsiderSingleStory":false},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Seismic - NZS 1170 2004'."}
```

### ok: tool set_lateral_load, seismic TSC 2007 (8 s)

```json
{"pattern":"CPM-AUTO-S","kind":"Seismic","code":"TSC 2007","table":"Auto Seismic - TSC 2007","set_by":"the tables 'Load Pattern Definitions' and 'Auto Seismic - TSC 2007', in one import (SAP2000's API has no call for this code)","read_back":{"LoadPat":"CPM-AUTO-S","Dir":"X","PercentEcc":"0.05","PeriodCalc":"Prog Calc","Ct":"","UserT":"","UserZ":"No","MaxZ":"","MinZ":"","ZCode":"0.36","ZUser":"","SeismicZone":"Zone 1","SiteClass":"Z2","A0":"0.4","I":"1","R":"8"},"note":"SAP2000 filled in its own defaults for the inputs not given. It computes the story forces when the analysis runs.","saved_before_edit":"The model was saved as cpm-field-test-ef97e9.sdb just before the import, so that it could be opened again if SAP2000 lost a pattern. Tell the engineer that the file was saved.","unlocked":null,"second_sap2000":null}
```

### ok: tool set_lateral_load, seismic TSC-2018 (8 s)

```json
{"pattern":"CPM-AUTO-S","kind":"Seismic","code":"TSC-2018","table":"Auto Seismic - TSC-2018","set_by":"the tables 'Load Pattern Definitions' and 'Auto Seismic - TSC-2018', in one import (SAP2000's API has no call for this code)","read_back":{"LoadPat":"CPM-AUTO-S","Dir":"X","PercentEcc":"0.05","PeriodCalc":"Prog Calc","CtAndX":"0.10m, 0.75","UserT":"","UserZ":"No","MaxZ":"","MinZ":"","R":"8","D":"3","I":"1","Ss":"2.29","S1":"0.869","TL":"8","SiteClass":"ZB","Fs":"0","F1":"0"},"note":"SAP2000 filled in its own defaults for the inputs not given. It computes the story forces when the analysis runs.","saved_before_edit":"The model was saved as cpm-field-test-ef97e9.sdb just before the import, so that it could be opened again if SAP2000 lost a pattern. Tell the engineer that the file was saved.","unlocked":null,"second_sap2000":null}
```

### ok: tool set_lateral_load, seismic UBC94

```json
{"pattern":"CPM-AUTO-S","kind":"Seismic","code":"UBC94","table":"Auto Seismic - UBC94","set_by":"LoadPatterns.AutoSeismic.SetUBC94","read_back":{"DirFlag":1,"Eccen":0.05,"PeriodFlag":1,"Ct":1,"UserT":0,"UserZ":false,"TopZ":0,"BottomZ":0,"UBC94ZFlag":1,"UBC94Z":0.4,"UBC94S":1.2,"UBC94I":1,"UBC94Rw":8},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Seismic - UBC94'."}
```

### ok: tool set_lateral_load, seismic UBC97

```json
{"pattern":"CPM-AUTO-S","kind":"Seismic","code":"UBC97","table":"Auto Seismic - UBC97","set_by":"LoadPatterns.AutoSeismic.SetUBC97","read_back":{"DirFlag":1,"Eccen":0.05,"PeriodFlag":1,"Ct":1,"UserT":0,"UserZ":false,"TopZ":0,"BottomZ":0,"UBC97SeismicCoeffFlag":1,"UBC97SoilProfileType":4,"UBC97Z":0.4,"UBC97Ca":0.44,"UBC97Cv":0.768,"UBC97NearSourceFlag":1,"UBC97SourceType":1,"UBC97Dist":10,"UBC97Na":1,"UBC97Nv":1.2,"UBC97I":1,"UBC97R":8.5},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Seismic - UBC97'."}
```

### ok: tool set_lateral_load, seismic UBC97 Isolated

```json
{"pattern":"CPM-AUTO-S","kind":"Seismic","code":"UBC97 Isolated","table":"Auto Seismic - UBC97 Isolated","set_by":"LoadPatterns.AutoSeismic.SetUBC97Iso","read_back":{"DirFlag":1,"Eccen":0.05,"UserZ":false,"TopZ":0,"BottomZ":0,"UBC97IsoSeismicCoeffFlag":1,"UBC97IsoSoilProfileType":4,"UBC97IsoZ":0.4,"UBC97IsoCv":0.768,"UBC97IsoNearSourceFlag":1,"UBC97IsoSourceType":1,"UBC97IsoDist":10,"UBC97IsoNv":1.2,"UBC97IsoRi":2,"UBC97IsoBd":1,"UBC97IsoKDmax":1000,"UBC97IsoKDmin":500},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Seismic - UBC97 Isolated'."}
```

### ok: tool set_lateral_load, seismic User Coefficient

```json
{"pattern":"CPM-AUTO-S","kind":"Seismic","code":"User Coefficient","table":"Auto Seismic - User Coefficient","set_by":"LoadPatterns.AutoSeismic.SetUserCoefficient","read_back":{"DirFlag":1,"Eccen":0.05,"UserZ":false,"TopZ":0,"BottomZ":0,"C":0.1,"K":1},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Seismic - User Coefficient'."}
```

### ok: tool set_lateral_load, seismic User Loads

```json
{"pattern":"CPM-AUTO-S","kind":"Seismic","code":"User Loads","table":"Auto Seismic - User Loads","set_by":"LoadPatterns.AutoSeismic.SetUserLoad","read_back":{"MyType":1,"Eccen":0,"Num":10,"Diaph":["CPM-D2_Story1","D1_Story1","D1_Story2","D1_Story3","D1_CPM-Roof","CPM-D-1","CPM-D-2","CPM-D-3","CPM-D-4","CPM-D-5"],"FX":[0,0,0,0,0,0,0,0,0,0],"FY":[0,0,0,0,0,0,0,0,0,0],"MZ":[0,0,0,0,0,0,0,0,0,0],"X":[0,0,0,0,0,0,0,0,0,0],"Y":[0,0,0,0,0,0,0,0,0,0]},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Seismic - User Loads'."}
```

### ok: tool set_lateral_load takes the seismic code off CPM-AUTO-S

```json
{"pattern":"CPM-AUTO-S","code":"None","set_by":"LoadPatterns.AutoSeismic.SetNone","done":"CPM-AUTO-S has no auto seismic load now."}
```

### ok: tool lateral_codes lists SAP2000's wind codes

```json
{"kind":"Wind","program":"SAP2000","codes":["API 4F","API 4F 2013","ASCE7-88","ASCE7-95","ASCE7-02","ASCE7-05","ASCE7-10","ASCE 7-16","AS-NZS 1170 2 2002","AS-NZS 1170 2 2011","BOCA96","BS6399-95","Chinese 2010","CSA S6-14","Eurocode1 2005","IRC 6-2017","IS875-1987","IS 875-2015","ITALIAN NTC 2018","ITALIAN NTC 2008","KBC 2016","Mexican","NBCC 2015","NBCC 2010","NBCC 2005","NBCC95","SP 20.13330.2016","TS 498-97","UBC94","UBC97","User","Live Load"],"count":32}
```

### ok: tool lateral_codes gives the inputs of wind API 4F

```json
{"kind":"Wind","code":"API 4F","table":"Auto Wind - API 4F","inputs":[{"key":"LoadPat","name":"LoadPat","units":"","about":"Label of the load pattern to which the specified auto wind load applies"},{"key":"ExposeFrom","name":"ExposeFrom","units":"","about":"This item is either Areas, Frames, or Areas and Frames. Areas means that the wind exposure is based on user-defined wind pressure coefficients assigned to area objects.  Frames means that the wind load is applied to frame objects assuming that the structure is an open structure."},{"key":"Angle","name":"Angle","units":"Degrees","about":"Angle measured counterclockwise from the positive global X-axis to the direction that the wind is blowing."},{"key":"UserZ","name":"UserZ","units":"","about":"This item is Yes if the TopZ and BotZ items are specified by the user.  It is No if these items are automatically calculated by the program.  The program calculated values put TopZ at the maximum global Z-coordinate found for all point objects in the structure and BotZ at the minimum global Z-coordinate."},{"key":"MaxZ","name":"MaxZ","units":"m","about":"The global Z-coordinate at the highest level where auto wind loads are applied. This item only applies when the Z values are user defined."},{"key":"MinZ","name":"MinZ","units":"m","about":"The global Z-coordinate at the lowest level where auto wind loads are applied. This item only applies when the Z values are user defined."},{"key":"WindVel","name":"WindVel","units":"","about":"The design reference wind velocity in knots, Vref"},{"key":"SSLMult","name":"SSLMult","units":"","about":"The structural safety level multiplier, alpha"},{"key":"ShieldFact","name":"ShieldFact","units":"","about":"The shielding factor"}]}
```

### ok: tool set_lateral_load, wind API 4F

```json
{"pattern":"CPM-AUTO-W","kind":"Wind","code":"API 4F","table":"Auto Wind - API 4F","set_by":"LoadPatterns.AutoWind.SetAPI4F2008_1","read_back":{"ExposureFrom":2,"DirAngle":0,"UserZ":false,"TopZ":12.7,"BottomZ":0,"WindSpeed":100,"SSLFactor":1,"ShieldingFactor":1},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Wind - API 4F'."}
```

### ok: tool set_lateral_load, wind API 4F 2013

```json
{"pattern":"CPM-AUTO-W","kind":"Wind","code":"API 4F 2013","table":"Auto Wind - API 4F 2013","set_by":"LoadPatterns.AutoWind.SetAPI4F2013","read_back":{"ExposureFrom":2,"DirAngle":0,"UserZ":false,"TopZ":12.7,"BottomZ":0,"WindSpeed":100,"SSLFactor":1,"ShieldingFactor":1},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Wind - API 4F 2013'."}
```

### ok: tool set_lateral_load, wind ASCE7-88

```json
{"pattern":"CPM-AUTO-W","kind":"Wind","code":"ASCE7-88","table":"Auto Wind - ASCE7-88","set_by":"LoadPatterns.AutoWind.SetASCE788","read_back":{"ExposureFrom":2,"DirAngle":0,"Cpw":0,"Cpl":0,"UserZ":false,"TopZ":12.7,"BottomZ":0,"WindSpeed":100,"ExposureType":2,"ImportanceFactor":1,"GustFactor":0.85,"UserExposure":false},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Wind - ASCE7-88'."}
```

### ok: tool set_lateral_load, wind ASCE7-95

```json
{"pattern":"CPM-AUTO-W","kind":"Wind","code":"ASCE7-95","table":"Auto Wind - ASCE7-95","set_by":"LoadPatterns.AutoWind.SetASCE795","read_back":{"ExposureFrom":2,"DirAngle":0,"Cpw":0,"Cpl":0,"UserZ":false,"TopZ":12.7,"BottomZ":0,"WindSpeed":100,"ExposureType":2,"ImportanceFactor":1,"Kzt":1,"GustFactor":0.85,"UserExposure":false},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Wind - ASCE7-95'."}
```

### ok: tool set_lateral_load, wind ASCE7-02 (1 s)

```json
{"pattern":"CPM-AUTO-W","kind":"Wind","code":"ASCE7-02","table":"Auto Wind - ASCE7-02","set_by":"LoadPatterns.AutoWind.SetASCE702","read_back":{"ExposureFrom":2,"DirAngle":0,"Cpw":0,"Cpl":0,"ASCECase":0,"ASCEe1":0,"ASCEe2":0,"UserZ":false,"TopZ":12.7,"BottomZ":0,"WindSpeed":100,"ExposureType":2,"ImportanceFactor":1,"Kzt":1,"GustFactor":0.85,"Kd":0.85,"SolidGrossRatio":0,"UserExposure":false},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Wind - ASCE7-02'."}
```

### ok: tool set_lateral_load, wind ASCE7-05

```json
{"pattern":"CPM-AUTO-W","kind":"Wind","code":"ASCE7-05","table":"Auto Wind - ASCE7-05","set_by":"LoadPatterns.AutoWind.SetASCE705","read_back":{"ExposureFrom":2,"DirAngle":0,"Cpw":0,"Cpl":0,"ASCECase":0,"ASCEe1":0,"ASCEe2":0,"UserZ":false,"TopZ":12.7,"BottomZ":0,"WindSpeed":100,"ExposureType":2,"ImportanceFactor":1,"Kzt":1,"GustFactor":0.85,"Kd":0.85,"SolidGrossRatio":0,"UserExposure":false},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Wind - ASCE7-05'."}
```

### ok: tool set_lateral_load, wind ASCE7-10 (1 s)

```json
{"pattern":"CPM-AUTO-W","kind":"Wind","code":"ASCE7-10","table":"Auto Wind - ASCE7-10","set_by":"LoadPatterns.AutoWind.SetASCE710","read_back":{"ExposureFrom":2,"DirAngle":0,"Cpw":0,"Cpl":0,"ASCECase":0,"ASCEe1":0,"ASCEe2":0,"UserZ":false,"TopZ":12.7,"BottomZ":0,"WindSpeed":100,"ExposureType":2,"ImportanceFactor":1,"Kzt":1,"GustFactor":0.85,"Kd":0.85,"SolidGrossRatio":0,"UserExposure":false},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Wind - ASCE7-10'."}
```

### ok: tool set_lateral_load, wind ASCE 7-16

```json
{"pattern":"CPM-AUTO-W","kind":"Wind","code":"ASCE 7-16","table":"Auto Wind - ASCE 7-16","set_by":"LoadPatterns.AutoWind.SetASCE716","read_back":{"ExposureFrom":1,"DirAngle":0,"Cpw":0.8,"Cpl":0.5,"ASCECase":5,"ASCEe1":0.15,"ASCEe2":0.15,"UserZ":false,"TopZ":12.7,"BottomZ":0,"WindSpeed":100,"ExposureType":2,"Kzt":1,"GustFactor":0.85,"Kd":0.85,"SolidGrossRatio":0,"UserExposure":false},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Wind - ASCE 7-16'."}
```

### ok: tool set_lateral_load, wind AS-NZS 1170 2 2002

```json
{"pattern":"CPM-AUTO-W","kind":"Wind","code":"AS-NZS 1170 2 2002","table":"Auto Wind - AS-NZS 1170 2 2002","set_by":"LoadPatterns.AutoWind.SetASNZS117022002","read_back":{"ExposureFrom":2,"DirAngle":0,"Cpw":0,"Cpl":0,"Ka":1,"Kc":1,"Kl":1,"Kp":1,"UserZ":false,"TopZ":12.7,"BottomZ":0,"WindSpeed":100,"Cat":2,"CycloneRegion":false,"Md":1,"Ms":1,"Mt":1,"Cdyn":1,"UserExposure":false},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Wind - AS-NZS 1170 2 2002'."}
```

### ok: tool set_lateral_load, wind AS-NZS 1170 2 2011

```json
{"pattern":"CPM-AUTO-W","kind":"Wind","code":"AS-NZS 1170 2 2011","table":"Auto Wind - AS-NZS 1170 2 2011","set_by":"LoadPatterns.AutoWind.SetASNZS117022011","read_back":{"ExposureFrom":2,"DirAngle":0,"Cpw":0,"Cpl":0,"Ka":1,"Kc":1,"Kl":1,"Kp":1,"UserZ":false,"TopZ":12.7,"BottomZ":0,"WindSpeed":100,"Cat":2,"ASCECase":5,"Md":1,"Ms":1,"Mt":1,"Cdyn":1,"UserExposure":false},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Wind - AS-NZS 1170 2 2011'."}
```

### ok: tool set_lateral_load, wind BOCA96

```json
{"pattern":"CPM-AUTO-W","kind":"Wind","code":"BOCA96","table":"Auto Wind - BOCA96","set_by":"LoadPatterns.AutoWind.SetBOCA96","read_back":{"ExposureFrom":2,"DirAngle":0,"Cpw":0,"Cpl":0,"UserZ":false,"TopZ":12.7,"BottomZ":0,"WindSpeed":100,"ExposureType":2,"ImportanceFactor":1,"UserGust":false,"GustFactor":0,"UserExposure":false},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Wind - BOCA96'."}
```

### ok: tool set_lateral_load, wind BS6399-95

```json
{"pattern":"CPM-AUTO-W","kind":"Wind","code":"BS6399-95","table":"Auto Wind - BS6399-95","set_by":"LoadPatterns.AutoWind.SetBS639995","read_back":{"ExposureFrom":2,"DirAngle":0,"Cpw":0,"Cpl":0,"UserZ":false,"TopZ":12.7,"BottomZ":0,"Ve":30,"Ca":1,"Cr":1,"UserExposure":false},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Wind - BS6399-95'."}
```

### ok: tool set_lateral_load, wind Chinese 2010

```json
{"pattern":"CPM-AUTO-W","kind":"Wind","code":"Chinese 2010","table":"Auto Wind - Chinese 2010","set_by":"LoadPatterns.AutoWind.SetChinese2010","read_back":{"ExposureFrom":1,"DirAngle":0,"BuildingWidth":12,"Us":0.5,"UniformTaper":false,"BHoverB0":1,"UserZ":false,"TopZ":12.7,"BottomZ":0,"WZero":0.48,"Rt":3,"PhiZOpt":1,"T1Opt":1,"UserT":0.6,"DampRatio":0.04,"UserExposure":false},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Wind - Chinese 2010'."}
```

### ok: tool set_lateral_load, wind CSA S6-14 (8 s)

```json
{"pattern":"CPM-AUTO-W","kind":"Wind","code":"CSA S6-14","table":"Auto Wind - CSA S6-14","set_by":"the tables 'Load Pattern Definitions' and 'Auto Wind - CSA S6-14', in one import (SAP2000's API has no call for this code)","read_back":{"LoadPat":"CPM-AUTO-W","Superstructure":"Yes","Substructure":"Yes","Vertical":"Yes","GrndElev":"0","SuperZProg":"Yes","SuperZ":"","q":"0.7","Cg":"2","CeProg":"Yes","Ce":"","ChStruct":"2","ChLiveLoad":"1.2","Cv":"1"},"note":"SAP2000 filled in its own defaults for the inputs not given. It computes the story forces when the analysis runs.","saved_before_edit":"The model was saved as cpm-field-test-ef97e9.sdb just before the import, so that it could be opened again if SAP2000 lost a pattern. Tell the engineer that the file was saved.","unlocked":null,"second_sap2000":null}
```

### ok: tool set_lateral_load, wind Eurocode1 2005

```json
{"pattern":"CPM-AUTO-W","kind":"Wind","code":"Eurocode1 2005","table":"Auto Wind - Eurocode1 2005","set_by":"LoadPatterns.AutoWind.SetEurocode12005_1","read_back":{"ExposureFrom":2,"DirAngle":0,"Cpw":0,"Cpl":0,"UserZ":false,"TopZ":12.7,"BottomZ":0,"WindSpeed":100,"Terrain":2,"Orography":1,"K1":1,"CsCd":1,"Rho":1.25,"UserExposure":false},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Wind - Eurocode1 2005'."}
```

### ok: tool set_lateral_load, wind IRC 6-2017 (8 s)

```json
{"pattern":"CPM-AUTO-W","kind":"Wind","code":"IRC 6-2017","table":"Auto Wind - IRC 6-2017","set_by":"the tables 'Load Pattern Definitions' and 'Auto Wind - IRC 6-2017', in one import (SAP2000's API has no call for this code)","read_back":{"LoadPat":"CPM-AUTO-W","Superstructure":"Yes","Substructure":"Yes","Vertical":"Yes","GrndElev":"0","SuperZProg":"Yes","SuperZ":"","SubZProg":"Yes","SubZ":"","vb":"33","Terrain":"Plain","G":"2","CDSuper":"1.5","CDSub":"1.5","CL":"0.75"},"note":"SAP2000 filled in its own defaults for the inputs not given. It computes the story forces when the analysis runs.","saved_before_edit":"The model was saved as cpm-field-test-ef97e9.sdb just before the import, so that it could be opened again if SAP2000 lost a pattern. Tell the engineer that the file was saved.","unlocked":null,"second_sap2000":null}
```

### ok: tool set_lateral_load, wind IS875-1987

```json
{"pattern":"CPM-AUTO-W","kind":"Wind","code":"IS875-1987","table":"Auto Wind - IS875-1987","set_by":"LoadPatterns.AutoWind.SetIS8751987","read_back":{"ExposureFrom":2,"DirAngle":0,"Cpw":0,"Cpl":0,"UserZ":false,"TopZ":12.7,"BottomZ":0,"WindSpeed":100,"Terrain":2,"Class":1,"K1":1,"K3":1,"UserExposure":false},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Wind - IS875-1987'."}
```

### ok: tool set_lateral_load, wind IS 875-2015 (1 s)

```json
{"pattern":"CPM-AUTO-W","kind":"Wind","code":"IS 875-2015","table":"Auto Wind - IS 875-2015","set_by":"LoadPatterns.AutoWind.SetIS8752015","read_back":{"ExposureFrom":2,"DirAngle":0,"Cpw":0,"Cpl":0,"UserZ":false,"TopZ":12.7,"BottomZ":0,"WindSpeed":100,"TerrainCategory":2,"ImportanceFactor":1,"k1":1,"k3":1,"UserExposure":false},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Wind - IS 875-2015'."}
```

### ok: tool set_lateral_load, wind ITALIAN NTC 2018

```json
{"pattern":"CPM-AUTO-W","kind":"Wind","code":"ITALIAN NTC 2018","table":"Auto Wind - ITALIAN NTC 2018","set_by":"LoadPatterns.AutoWind.SetNTC2018","read_back":{"ExposureFrom":2,"DirAngle":0,"Cpw":0,"Cpl":0,"UserZ":false,"TopZ":12.7,"BottomZ":0,"Vb":27,"ExposureCategory":2,"ct":1,"cd":1,"cp":1,"UserExposure":false},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Wind - ITALIAN NTC 2018'."}
```

### ok: tool set_lateral_load, wind ITALIAN NTC 2008

```json
{"pattern":"CPM-AUTO-W","kind":"Wind","code":"ITALIAN NTC 2008","table":"Auto Wind - ITALIAN NTC 2008","set_by":"LoadPatterns.AutoWind.SetNTC2008","read_back":{"ExposureFrom":2,"DirAngle":0,"Cpw":0,"Cpl":0,"UserZ":false,"TopZ":12.7,"BottomZ":0,"Vb":27,"ExposureCategory":2,"ct":1,"cd":1,"cp":1,"UserExposure":false},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Wind - ITALIAN NTC 2008'."}
```

### ok: tool set_lateral_load, wind KBC 2016 (8 s)

```json
{"pattern":"CPM-AUTO-W","kind":"Wind","code":"KBC 2016","table":"Auto Wind - KBC 2016","set_by":"the tables 'Load Pattern Definitions' and 'Auto Wind - KBC 2016', in one import (SAP2000's API has no call for this code)","read_back":{"LoadPat":"CPM-AUTO-W","ExposeFrom":"Diaphragms","Angle":"0","WindwardCp":"0.8","LeewardCp":"0.5","UserZ":"No","MaxZ":"","MinZ":"","WindSpeed":"35","ExposureCat":"C","GustFactor":"1","Topographic":"1","Importance":"1","ExpWidth":"From diaphs"},"note":"SAP2000 filled in its own defaults for the inputs not given. It computes the story forces when the analysis runs.","saved_before_edit":"The model was saved as cpm-field-test-ef97e9.sdb just before the import, so that it could be opened again if SAP2000 lost a pattern. Tell the engineer that the file was saved.","unlocked":null,"second_sap2000":null}
```

### ok: tool set_lateral_load, wind Mexican

```json
{"pattern":"CPM-AUTO-W","kind":"Wind","code":"Mexican","table":"Auto Wind - Mexican","set_by":"LoadPatterns.AutoWind.SetMexican","read_back":{"ExposureFrom":2,"DirAngle":0,"Cpw":0,"Cpl":0,"UserZ":false,"TopZ":12.7,"BottomZ":0,"WindSpeed":100,"UserExposure":false},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Wind - Mexican'."}
```

### ok: tool set_lateral_load, wind NBCC 2015

```json
{"pattern":"CPM-AUTO-W","kind":"Wind","code":"NBCC 2015","table":"Auto Wind - NBCC 2015","set_by":"LoadPatterns.AutoWind.SetNBCC2015","read_back":{"ExposureFrom":2,"DirAngle":0,"Cpw":0,"Cpl":0,"NBCCCase":0,"e1":0,"e2":0,"UserZ":false,"TopZ":12.7,"BottomZ":0,"Q":0.5,"GustFactor":0.85,"TopographicFactor":1,"ImportanceFactor":1,"TerrainType":1,"CeWindward":1,"CeLeeward":1,"UserExposure":false},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Wind - NBCC 2015'."}
```

### ok: tool set_lateral_load, wind NBCC 2010

```json
{"pattern":"CPM-AUTO-W","kind":"Wind","code":"NBCC 2010","table":"Auto Wind - NBCC 2010","set_by":"LoadPatterns.AutoWind.SetNBCC2010_1","read_back":{"ExposureFrom":2,"DirAngle":0,"Cpw":0,"Cpl":0,"UserZ":false,"TopZ":12.7,"BottomZ":0,"Q":0.5,"GustFactor":0.85,"ImportanceFactor":1,"TerrainType":1,"CeWindward":1,"CeLeeward":1,"UserExposure":false},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Wind - NBCC 2010'."}
```

### ok: tool set_lateral_load, wind NBCC 2005

```json
{"pattern":"CPM-AUTO-W","kind":"Wind","code":"NBCC 2005","table":"Auto Wind - NBCC 2005","set_by":"LoadPatterns.AutoWind.SetNBCC2005","read_back":{"ExposureFrom":2,"DirAngle":0,"Cpw":0,"Cpl":0,"UserZ":false,"TopZ":12.7,"BottomZ":0,"Q":0.5,"GustFactor":0.85,"ImportanceFactor":1,"UserExposure":false},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Wind - NBCC 2005'."}
```

### ok: tool set_lateral_load, wind NBCC95

```json
{"pattern":"CPM-AUTO-W","kind":"Wind","code":"NBCC95","table":"Auto Wind - NBCC95","set_by":"LoadPatterns.AutoWind.SetNBCC95","read_back":{"ExposureFrom":2,"DirAngle":0,"Cpw":0,"Cpl":0,"UserZ":false,"TopZ":12.7,"BottomZ":0,"Q":0.5,"GustFactor":0.85,"UserExposure":false},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Wind - NBCC95'."}
```

### ok: tool set_lateral_load, wind SP 20.13330.2016

```json
{"pattern":"CPM-AUTO-W","kind":"Wind","code":"SP 20.13330.2016","table":"Auto Wind - SP 20.13330.2016","set_by":"LoadPatterns.AutoWind.SetSP20133302016","read_back":{"LoadingType":1,"ExposureFrom":2,"DirAngle":0,"Cp":0,"UserZ":false,"TopZ":12.7,"BottomZ":0,"StructureType":1,"LogDecrement":2,"BuildingWidth":10,"BuildingDepth":0,"Zeq":0,"WindDistrict":2,"WindPressure":0.17,"TerrainType":1,"LimitFreq":0,"ModalCase":"Auto Ritz","FirstValMode":0,"UserExposure":false},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Wind - SP 20.13330.2016'."}
```

### ok: tool set_lateral_load, wind TS 498-97 (9 s)

```json
{"pattern":"CPM-AUTO-W","kind":"Wind","code":"TS 498-97","table":"Auto Wind - TS 498-97","set_by":"the tables 'Load Pattern Definitions' and 'Auto Wind - TS 498-97', in one import (SAP2000's API has no call for this code)","read_back":{"LoadPat":"CPM-AUTO-W","ExposeFrom":"Diaphragms","Angle":"0","WindwardCp":"0.8","LeewardCp":"0.5","UserZ":"No","MaxZ":"","MinZ":"","WindSpeed":"30","CoeffDyn":"1","ExpWidth":"From diaphs"},"note":"SAP2000 filled in its own defaults for the inputs not given. It computes the story forces when the analysis runs.","saved_before_edit":"The model was saved as cpm-field-test-ef97e9.sdb just before the import, so that it could be opened again if SAP2000 lost a pattern. Tell the engineer that the file was saved.","unlocked":null,"second_sap2000":null}
```

### ok: tool set_lateral_load, wind UBC94

```json
{"pattern":"CPM-AUTO-W","kind":"Wind","code":"UBC94","table":"Auto Wind - UBC94","set_by":"LoadPatterns.AutoWind.SetUBC94","read_back":{"ExposureFrom":2,"DirAngle":0,"Cpw":0,"Cpl":0,"UserZ":false,"TopZ":12.7,"BottomZ":0,"WindSpeed":100,"ExposureType":2,"ImportanceFactor":1,"UserExposure":false},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Wind - UBC94'."}
```

### ok: tool set_lateral_load, wind UBC97

```json
{"pattern":"CPM-AUTO-W","kind":"Wind","code":"UBC97","table":"Auto Wind - UBC97","set_by":"LoadPatterns.AutoWind.SetUBC97","read_back":{"ExposureFrom":2,"DirAngle":0,"Cpw":0,"Cpl":0,"UserZ":false,"TopZ":12.7,"BottomZ":0,"WindSpeed":100,"ExposureType":2,"ImportanceFactor":1,"UserExposure":false},"note":"SAP2000 computes the story forces when the analysis runs. They show in its Load Patterns > Modify Lateral Load, and in the table 'Auto Wind - UBC97'."}
```

### ok: tool set_lateral_load, wind User (11 s)

```json
{"pattern":"CPM-AUTO-W","kind":"Wind","code":"User","table":"Auto Wind - User","set_by":"the tables 'Load Pattern Definitions' and 'Auto Wind - User', in one import (SAP2000's API has no call for this code)","read_back":{"LoadPat":"CPM-AUTO-W","Diaphragm":"CPM-D-5","FX":"0","FY":"0","MZ":"0","X":"3","Y":"2.5"},"note":"SAP2000 filled in its own defaults for the inputs not given. It computes the story forces when the analysis runs.","saved_before_edit":"The model was saved as cpm-field-test-ef97e9.sdb just before the import, so that it could be opened again if SAP2000 lost a pattern. Tell the engineer that the file was saved.","unlocked":null,"second_sap2000":null}
```

### ok: tool set_lateral_load, wind Live Load (9 s)

```json
{"pattern":"CPM-AUTO-W","kind":"Wind","code":"Live Load","table":"Auto Wind - Live Load","set_by":"the tables 'Load Pattern Definitions' and 'Auto Wind - Live Load', in one import (SAP2000's API has no call for this code)","read_back":{"LoadPat":"CPM-AUTO-W","RefLoadPat":"","Height":"0"},"note":"SAP2000 filled in its own defaults for the inputs not given. It computes the story forces when the analysis runs.","saved_before_edit":"The model was saved as cpm-field-test-ef97e9.sdb just before the import, so that it could be opened again if SAP2000 lost a pattern. Tell the engineer that the file was saved.","unlocked":null,"second_sap2000":null}
```

### ok: tool set_lateral_load takes the wind code off CPM-AUTO-W

```json
{"pattern":"CPM-AUTO-W","code":"None","set_by":"LoadPatterns.AutoWind.SetNone","done":"CPM-AUTO-W has no auto wind load now."}
```

### FAIL: tool set_lateral_load gives ASCE 7-16 its R, read back

```
EtabsException: SAP2000 refused to give CPM-AUTO-S the seismic code ASCE 7-16 (SetASCE716_1: not in this version; SetASCE716: not in this version). In SAP2000: Define > Load Patterns, choose ASCE 7-16 as CPM-AUTO-S's Auto Lateral Load.
```

### ok: tool set_lateral_load says no to a code the program does not list

```json
refused as it should: SAP2000 has no seismic code 'ASCE 7-99'. Its codes: AS 1170 2007, BOCA96, Chinese 2010, Dominican Republic R-001, Eurocode8 2004, IBC2003, IBC2006, IBC2009, IBC2012, ASCE 7-16, IS1893:2002, IS 1893:2016, ITALIAN NTC 2018, ITALIAN NTC 2008, TCVN 9386-2012, KBC 2009, KBC 2016, KDS 41 17 00-2019, NBCC 2015, NBCC 2010, NBCC 2005, NBCC95, NEHRP97, NZS 1170 2004, TSC 2007, TSC-2018, UBC94, UBC97, UBC97 Isolated, User Coefficient, User Loads.
```

### ok: tool save_checkpoint (7 s)

```json
{"checkpoint":"cpm-cp1","file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test-ef97e9 checkpoints\\cpm-cp1.sdb","saved":true,"model":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test-ef97e9.sdb","note":null}
```

### ok: tool list_checkpoints

```json
{"folder":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test-ef97e9 checkpoints","count":1,"checkpoints":[{"name":"cpm-cp1","saved":"2026-12-15 11:49"}]}
```

### ok: tool restore_checkpoint (19 s)

```json
{"restored":"cpm-cp1","model":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test-ef97e9.sdb","frames":71,"areas":13}
```

### ok: tool restore_checkpoint says no to a checkpoint that is not there

```json
refused as it should: There is no checkpoint 'no-such-checkpoint'. The checkpoints: cpm-cp1.
```

### ok: tool open_model opens a .sdb file in SAP2000 (11 s)

```json
{"opened":"cpm-cp1.sdb","model":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test-ef97e9 checkpoints\\cpm-cp1.sdb","closed":"cpm-field-test-ef97e9.sdb","units":"kN, m","locked":false}
```

### ok: tool open_model opens the scratch model's own file again (11 s)

```json
{"opened":"cpm-field-test-ef97e9.sdb","model":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test-ef97e9.sdb","closed":"cpm-cp1.sdb","units":"kN, m","locked":false}
```

### ok: tool open_model says no to a file that is not a model of this program

```json
refused as it should: SAP2000 opens .sdb, .s2k, .$2k files; 'not a model.rvt' is not one.
```

### ok: tool generate_building (11 s)

```json
{"new_model":true,"system":"concrete_frame","bays":"2 x 1","stories":2,"columns":12,"beams":14,"slabs":4,"supports":6,"sections":{"column":"CPM-C500x500","beam":"CPM-B300x600","slab":"CPM-S200"},"materials":["CPM-C30"],"loads":{"SDL":1.5,"LIVE":2.5},"notes":["Rigid diaphragms on every floor."]}
```

### ok: the scratch model is open again in the scratch SAP2000 window (14 s)

```json
cpm-field-test-ef97e9.sdb
```

### ok: the scratch SAP2000 opens an .s2k, then the scratch model again (as an engineer's window that opened the Modeler's .s2k) (19 s)

```json
cpm-field-test-ef97e9.sdb
```

### FAIL: tool set_lateral_load in a SAP2000 that opened an .s2k: the change is made in a second SAP2000 (9 s)

```
FieldCheckException: Dominican Republic R-001 should be given in a second SAP2000 and read back here, with the other patterns kept: {"pattern":"CPM-AUTO-S","kind":"Seismic","code":"Dominican Republic R-001","table":"Auto Seismic - Dominican Republic R-001","set_by":"the tables \u0027Load Pattern Definitions\u0027 and \u0027Auto Seismic - Dominican Republic R-001\u0027, in one import (SAP2000\u0027s API has no call for this code)","read_back":{"LoadPat":"CPM-AUTO-S","Dir":"X","PercentEcc":"0.05","PeriodCalc":"Prog Calc","MaxZ":"","MinZ":"","Ss":"1.55","S1":"0.75","Fa":"1","Fv":"1.3","UseCoeff":"1"},"note":"SAP2000 filled in its own defaults for the inputs not given. It computes the story forces when the analysis runs.","saved_before_edit":"The model was saved as cpm-field-test-ef97e9.sdb just before the import, so that it could be opened again if SAP2000 lost a pattern. Tell the engineer that the file was saved.","unlocked":null,"second_sap2000":null} | Import sent and its whole log: ApplyEditedTables answered 0 (0 fatal, 8 errors, 7 warnings). Table 'Load Pattern Definitions', fields LoadPat | DesignType | SelfWtMult | AutoLoad | NotBasePat | NotRatio | NotDir | GUID | Notes; 18 rows sent: [Dead | Dead | 1 |  |  |  |  | 069807f2-c7e1-46d7-a051-f7cd2c95dab9 | ] [CPM-AUTO-W | Wind | 0 |  |  |  |  | cd0e7a75-de02-4b25-b9db-6b2b2f1f66be | ] [CPM-WX | Wind | 0 |  |  |  |  | 13f93a85-15a2-4425-8bd5-fcb7cb5f779e | ] [CPM-AUTO-S | Quake | 0 | Dominican Republic R-001 |  |  |  | ceef7fb5-f52c-40b1-9a82-2adc4c38d0c5 | ] [CPM-BYHAND | Other | 0 |  |  |  |  | a655c5dc-33f6-48cc-bc38-9afce5aded67 | ] [CPM-ELFX | Quake | 0 |  |  |  |  | fffb785d-4d29-462b-b6cc-647b2c749d45 | ] [CPM-ELFY | Quake | 0 |  |  |  |  | 09dfdcd8-9db6-40df-9cc3-71c63da8137e | ] [CPM-TEST | Live | 0 |  |  |  |  | aeb92c81-4905-42d2-ace8-0900856b5abf | ] [Live | Live | 0 |  |  |  |  | d7f5f22d-9757-49eb-94a4-659f417de99d | ] [CPM-SDL | Super Dead | 0 |  |  |  |  | cd4a746a-517a-4616-a6fe-f0b3ff548ce2 | ] [CPM-TEMP | Temperature | 0 |  |  |  |  | 11c1176d-c49a-4ccd-8b5a-e6697d33a606 | ] [CPM-EQ22 | Quake | 0 |  |  |  |  | 62a226d0-e52b-4b80-a4e6-bc8d67076bd3 | ] [CPM-EQUC | Quake | 0 |  |  |  |  | 981b4a8a-6336-4fc3-b81e-ad77d961a467 | ] [CPM-W16 | Wind | 0 |  |  |  |  | 03fe930f-2a06-4658-9db9-1ed7f279a8f7 | ] [CPM-NOTX | Notional | 0 |  | None |  |  | 5819060e-e7f6-418a-8cb2-4bd4c994f990 | ] [CPM-PTT | Prestress | 0 |  |  |  |  | 9ea35499-9171-45fe-a8b2-a1220adc47b1 | ] [CPM-PTF | Prestress | 0 |  |  |  |  | cac5c94e-107d-42af-ab2e-22d0814bbc9d | ] [CPM-ASGL | Other | 0 |  |  |  |  | 9dc757a1-ffa9-4ec7-a5dc-ca20914a2f78 | ]. Table 'Auto Seismic - Dominican Republic R-001', fields LoadPat | Dir; 1 rows sent: [CPM-AUTO-S | X]. Whole import log: ********** DATABASE IMPORT DEFINITION DATA ********** /  / SAP2000 Version 24.0.0 Interactive Database Import / Import Type and Options:   /      Elements Deleted from DB:   /      Other Items Deleted from DB:   /      Elements with Same Name in Model and DB:   /      Other Items with Same Name in Model and DB:   /      Elements (Except Links) in the Same Location:  Allow duplicates in the same location /      Link Elements in the Same Location:  Allow duplicates in the same location /      Items With Same Name in a DB Table:  Overwrite previous item /      Import Control for Errors:  Abort import after 20 errors /      Import Control for Warnings:  Abort import after 200 warnings /  / Import started at 11:50:37 AM / Import completed at 11:50:59 AM / Number of errors:  8 / Number of warnings:  7 / Number of informational messages:  0 /  /  / ********** DATABASE IMPORT SUMMARY LOG ********** /  / Load Pattern Definitions Table:  18 of 18 records successfully read / Auto Seismic - Dominican Republic R-001 Table:  1 of 1 records successfully read /  /  /  / ********** DATABASE IMPORT DETAILED LOG ********** /  /  / *** Warning Message 1 *** / Table name:  LOAD PATTERN DEFINITIONS / Field name:  AUTOLOAD / Record:  2 / AutoLoad field is blank; default value is used /  / *** Warning Message 2 *** / Table name:  LOAD PATTERN DEFINITIONS / Field name:  AUTOLOAD / Record:  3 / AutoLoad field is blank; default value is used /  / *** Warning Message 3 *** / Table name:  LOAD PATTERN DEFINITIONS / Field name:  AUTOLOAD / Record:  6 / AutoLoad field is blank; default value is used /  / *** Warning Message 4 *** / Table name:  LOAD PATTERN DEFINITIONS / Field name:  AUTOLOAD / Record:  7 / AutoLoad field is blank; default value is used /  / *** Warning Message 5 *** / Table name:  LOAD PATTERN DEFINITIONS / Field name:  AUTOLOAD / Record:  12 / AutoLoad field is blank; default value is used /  / *** Warning Message 6 *** / Table name:  LOAD PATTERN DEFINITIONS / Field name:  AUTOLOAD / Record:  13 / AutoLoad field is blank; default value is used /  / *** Warning Message 7 *** / Table name:  LOAD PATTERN DEFINITIONS / Field name:  AUTOLOAD / Record:  14 / AutoLoad field is blank; default value is used /  / Load Pattern Definitions Table:  18 of 18 records successfully read /  / *** Error Message 1 *** / Table name:  AUTO SEISMIC - DOMINICAN REPUBLIC R-001 / Record:  1 / The PercentEcc field was not found; default values will be used /  / *** Error Message 2 *** / Table name:  AUTO SEISMIC - DOMINICAN REPUBLIC R-001 / Record:  1 / The PeriodCalc field was not found; default values will be used /  / *** Error Message 3 *** / Table name:  AUTO SEISMIC - DOMINICAN REPUBLIC R-001 / Record:  1 / The Ss field was not found; default values will be used /  / *** Error Message 4 *** / Table name:  AUTO SEISMIC - DOMINICAN REPUBLIC R-001 / Record:  1 / The S1 field was not found; default values will be used /  / *** Error Message 5 *** / Table name:  AUTO SEISMIC - DOMINICAN REPUBLIC R-001 / Record:  1 / The Fa field was not found; default values will be used /  / *** Error Message 6 *** / Table name:  AUTO SEISMIC - DOMINICAN REPUBLIC R-001 / Record:  1 / The Fv field was not found; default values will be used /  / *** Error Message 7 *** / Table name:  AUTO SEISMIC - DOMINICAN REPUBLIC R-001 / Record:  1 / The UseCoeff field was not found; default values will be used /  / *** Error Message 8 *** / Table name:  AUTO SEISMIC - DOMINICAN REPUBLIC R-001 / Record:  1 / The R field was not found; default values will be used /  / Auto Seismic - Dominican Republic R-001 Table:  1 of 1 records successfully read /
```

### FAIL: every SAP2000 tool was run

```
FieldCheckException: 1 of 78 tools were not run by the field test: set_cable_tendon_shape
```

### ok: a learned tool made in another program runs in SAP2000 (8 s)

```json
it counted 71 frames through SAP2000's API and now says it runs in etabs, sap2000
```

### ok: the learned tool of SAP2000's check is taken away again

```json
nothing of the test is left
```

### ok: the scratch SAP2000 window still has the scratch model open

```json
cpm-field-test-ef97e9.sdb
```

### ok: close the scratch SAP2000 window without saving (1 s)

```json
the scratch SAP2000 window was closed without saving (windows of it the test answered itself along the way: SAP2000: OK Version 26.3 text file cannot be imported in older Version 24.0.0.  You may be able to import the text file by changing its version number to 24.0.0.  The import has been aborted. (OK); SAP2000: OK The version is not recognized for the file you are attempting to import.

The import has been aborted. (OK))
```

### ok: SAP2000's plug-in lists are as they were before the scratch window

```json
the scratch window had emptied them; put back: SAP2000v24.ini
```

### ok: CSI ProMax Engine in SAP2000: Run Analysis brings the results back, writes the pack beside the model, and closes the program (569 s)

```json
9 result tables; pack cpm-engine-run.cpmx; 70 tables read (71 frames, 14 areas); review pack: %USERPROFILE%\AppData\Local\CsiProMax\Field test\SAP2000 2026-12-15 112942\engine\cpm-engine-run.cpmx | Closing SAP2000... | SAP2000 was closed; its licence is free. The scratch SAP2000 window was closed without saving.
```

### ok: CSI ProMax Engine in SAP2000: the Run Monitor showed every step with its time, the program's own analysis log, and a Run Report

```json
392 log lines from cpm-engine-run (CSI ProMax run).LOG; The run finished in SAP2000 with no warnings.
```

### ok: CSI ProMax Engine in SAP2000: a design alone on the unchanged model is not analysed again, and the program closes after it (362 s)

```json
designed: steel, concrete; 72 tables read (71 frames, 14 areas); review pack: %USERPROFILE%\AppData\Local\CsiProMax\Field test\SAP2000 2026-12-15 112942\engine\cpm-engine-run.cpmx | Closing SAP2000... | SAP2000 was closed; its licence is free. The scratch SAP2000 window was closed without saving.
```

### ok: CSI ProMax Engine in SAP2000: a design of the selected objects selects them in the program first (364 s)

```json
Selected in SAP2000 for the design: 2 of 2 frames, 1 of 1 areas.
```

### ok: CSI ProMax Engine in SAP2000: a change to the model removes the pack at once, and its comments are kept beside the model (5 s)

```json
The results were removed (the model changed): cpm-engine-run.cpmx is gone; its comments are kept in cpm-engine-run comments.json when it had any.
```

### ok: CSI ProMax Engine in SAP2000: Run again after the change analyses again, and the pack comes back with the comments (395 s)

```json
Save the model (File > Save) to keep these results with its file: opened again, it then shows them, locked. | Closing SAP2000... | SAP2000 was closed; its licence is free. The scratch SAP2000 window was closed without saving.
```

### ok: CSI ProMax Engine in SAP2000: Unlock Model removes the pack, and the next design analyses again

```json
The results were removed (the model was unlocked): cpm-engine-run.cpmx is gone; its comments are kept in cpm-engine-run comments.json when it had any.
```

### ok: CSI ProMax Engine in SAP2000: Run Analysis and Design with one chosen design does both in one job, only that design, and closes the program (428 s)

```json
Concrete frames; Save the model (File > Save) to keep these results with its file: opened again, it then shows them, locked. | Closing SAP2000... | SAP2000 was closed; its licence is free. The scratch SAP2000 window was closed without saving.
```

### ok: CSI ProMax Engine in SAP2000: with Keep the program open, the run leaves it open with the analysed model, and the next run closes it first (617 s)

```json
70 tables read (71 frames, 14 areas); review pack: %USERPROFILE%\AppData\Local\CsiProMax\Field test\SAP2000 2026-12-15 112942\engine\cpm-engine-run.cpmx (1 comments kept) | Save the model (File > Save) to keep these results with its file: opened again, it then shows them, locked. | SAP2000 was left open with the analysed model (Settings > Runs: keep the program open after a run). It holds a licence until you close it; the next run closes it first. | Save the model (File > Save) to keep these results with its file: opened again, it then shows them, locked. | Closing SAP2000... | SAP2000 was closed; its licence is free. The scratch SAP2000 window was closed without saving.
```

### ok: CSI ProMax Engine in SAP2000: a model the instability check finds errors in is stopped before the program starts, and the Run Report lists them (1 s)

```json
The run stopped at "Check the model for instabilities". The instability check found 1 error(s) that would stop the analysis or make it unstable, so SAP2000 was not started (no licence was used). Fix them (Show on model), or press Run anyway. If a licence message is showing in the program's window, answer it there, close that window and run again.
```

### ok: CSI ProMax Engine in SAP2000: Run anyway on the unstable model: SAP2000's own words come back in plain terms, nothing hangs, and it is closed (503 s)

```json
The run finished in SAP2000, with things to look at below. [unstable, mechanism] The program found the structure unstable or ill-conditioned: some part of it can move without anything resisting.
```

### ok: CSI ProMax Engine in SAP2000: Cancel during a run ends the program at once, and the Run Report says it was cancelled (198 s)

```json
SAP2000 was ended without saving; its licence is free; Cancelled. SAP2000 was ended without saving; your model is as it was.
```

### not tested: a large model in SAP2000: its results are read, the pack written and SAP2000 closed within 6 minutes

```
skipped: left out of this rerun of what failed (--no-pack): the review pack is tested again in the full run
```

### ok: your model FLAT SLAB.SDB in SAP2000: a copy is made (your file is only read)

```json
6,352,008 bytes from <user folder>\FLAT SLAB.SDB
```

### FAIL: your model FLAT SLAB.SDB in SAP2000: SAP2000 opens it as it is, analyses and designs it, and every table is read (199 s)

```
FieldCheckException: SAP2000 could not open your model: open FLAT SLAB.SDB in it: EtabsException: SAP2000 could not open the file the Modeler wrote (it answered 1).
```

### ok: your model Elevated Tank.SDB in SAP2000: a copy is made (your file is only read)

```json
3,013,664 bytes from <user folder>\Elevated Tank.SDB
```

### FAIL: your model Elevated Tank.SDB in SAP2000: SAP2000 opens it as it is, analyses and designs it, and every table is read (244 s)

```
FieldCheckException: SAP2000 could not open your model: open Elevated Tank.SDB in it: EtabsException: SAP2000 could not open the file the Modeler wrote (it answered 1).
```

### ok: your model Flat Slab [name removed].sdb in SAP2000: a copy is made (your file is only read)

```json
6,413,117 bytes from <user folder>\Flat Slab [name removed].sdb
```

### FAIL: your model Flat Slab [name removed].sdb in SAP2000: SAP2000 opens it as it is, analyses and designs it, and every table is read (226 s)

```
FieldCheckException: SAP2000 could not open your model: open Flat Slab [name removed].sdb in it: EtabsException: SAP2000 could not open the file the Modeler wrote (it answered 1).
```

### ok: your model AISC LRFD-93 SFD Ex002.sdb in SAP2000: a copy is made (your file is only read)

```json
7,968 bytes from C:\Program Files\Computers and Structures\SAP2000 24\Verification\Design Examples\Steel Frame\AISC LRFD-93 SFD Ex002.sdb
```

### ok: your model AISC LRFD-93 SFD Ex002.sdb in SAP2000: SAP2000 opens it as it is, analyses and designs it, and every table is read (289 s)

```json
151 model tables, 220 rows; 13 result and design tables
```

### ok: your model AISC LRFD-93 SFD Ex002.sdb in SAP2000: find_instabilities on the model open in SAP2000 finds no error in it

```json
1 error(s), and SAP2000's own analysis of the model says the same: its log cpm-field-test-3cc568.LOG says "THE STRUCTURE IS UNSTABLE OR ILL-CONDITIONED !!" (joint 1 can move about Z (RZ) with nothing to stop it: the analysis would call the model unstable here.)
```

### ok: your model AISC LRFD-93 SFD Ex002.sdb in SAP2000: CSI ProMax reads it

```json
1 frames, 0 areas
```

### ok: your model AISC LRFD-93 SFD Ex002.sdb in SAP2000: the pre-run instability check finds no error in it (SAP2000 analyses it as it is)

```json
1 error(s), and SAP2000's own analysis of the model says the same: its log cpm-field-test-3cc568.LOG says "THE STRUCTURE IS UNSTABLE OR ILL-CONDITIONED !!" (point 1 on z1 can move about Z (RZ) with nothing to stop it: the analysis would call the model unstable here.)
```

### ok: your model AISC LRFD-93 SFD Ex002.sdb in SAP2000: the Engine writes it, SAP2000 opens that with no message, analyses and designs it, and the results come back (388 s)

```json
Closing SAP2000... | SAP2000 was closed; its licence is free. The scratch SAP2000 window was closed without saving.
```

### ok: your model AISC LRFD-93 SFD Ex002.sdb in SAP2000: the model tables after the round trip through the text file alone are read and compared (228 s)

```json
10 difference(s) the text file does not carry, put in through the tables next: Auto Combination Option Data 01 - General: row Steel|Yes is gone | Auto Combination Option Data 01 - General: row Steel|No was added | Frame Section Properties 01 - General: row W14X176|A992Fy50|I/Wide Flange|No|No|Yellow|Yes|W14X176|C:\Temp\SAP2000_V16.0.0_3N\sections8.pro|Imported 6/4/2008 1:31:... is gone | Frame Section Properties 01 - General: row W14X176|A992Fy50|I/Wide Flange|No|No|Yellow|Yes|W14X176|C:\Program Files\Computers and Structures\SAP2000 24\sections8.p... was added | Frame Section Properties 13 - Time Dependent: W14X176|Auto| AutoValSize is '0.25', not '0' | Material Properties 01 - General: row 4000Psi|Concrete||Isotropic|No|Cyan|Normalweight f'c = 4 ksi added 6/4/2008 1:30:41 PM is gone | Material Properties 01 - General: row A416Gr270|Tendon||Uniaxial|No|Cyan|ASTM A416 Grade 270 12/7/2017 12:13:04 PM is gone | Material Properties 01 - General: row A992Fy50|Steel||Isotropic|No|Green|ASTM A992 Fy=50 ksi added 6/4/2008 1:30:41 PM is gone | Material Properties 01 - General: row 4000Psi|Concrete|f'c 4000 psi|Isotropic|No|Cyan|Normalweight f'c = 4 ksi added 6/4/2008 1:30:41 PM was added | Material Properties 01 - General: row A992Fy50|Steel|Grade 50|Isotropic|No|Green|ASTM A992 Fy=50 ksi added 6/4/2008 1:30:41 PM was added
```

### FAIL: your model AISC LRFD-93 SFD Ex002.sdb in SAP2000: every model table is the same after the round trip, row by row and field by field (636 s)

```
FieldCheckException: 10 difference(s) after putting back 7 row(s) of 5 table(s): Auto Combination Option Data 01 - General: row Steel|Yes is gone | Auto Combination Option Data 01 - General: row Steel|No was added | Frame Section Properties 01 - General: row W14X176|A992Fy50|I/Wide Flange|No|No|Yellow|Yes|W14X176|C:\Temp\SAP2000_V16.0.0_3N\sections8.pro|Imported 6/4/2008 1:31:... is gone | Frame Section Properties 01 - General: row W14X176|A992Fy50|I/Wide Flange|No|No|Yellow|Yes|W14X176|C:\Program Files\Computers and Structures\SAP2000 24\sections8.p... was added | Frame Section Properties 13 - Time Dependent: W14X176|Auto| AutoValSize is '0.25', not '0' | Material Properties 01 - General: row 4000Psi|Concrete||Isotropic|No|Cyan|Normalweight f'c = 4 ksi added 6/4/2008 1:30:41 PM is gone | Material Properties 01 - General: row A416Gr270|Tendon||Uniaxial|No|Cyan|ASTM A416 Grade 270 12/7/2017 12:13:04 PM is gone | Material Properties 01 - General: row A992Fy50|Steel||Isotropic|No|Green|ASTM A992 Fy=50 ksi added 6/4/2008 1:30:41 PM is gone | Material Properties 01 - General: row 4000Psi|Concrete|f'c 4000 psi|Isotropic|No|Cyan|Normalweight f'c = 4 ksi added 6/4/2008 1:30:41 PM was added | Material Properties 01 - General: row A992Fy50|Steel|Grade 50|Isotropic|No|Green|ASTM A992 Fy=50 ksi added 6/4/2008 1:30:41 PM was added
```

### FAIL: your model AISC LRFD-93 SFD Ex002.sdb in SAP2000: the Engine's analysis and design results match the program's own run of your model

```
FieldCheckException: no result table to compare: the program's run gave Groups 3 - Masses and Weights, Material List 1 - By Object Type, Material List 2 - By Section Property, Analysis Messages, Assembled Joint Masses, Base Reactions, Element Forces - Frames, Element Joint Forces - Frames, Element Stresses - Frames, Joint Displacements; the Engine's Function - Plot Functions, Overwrites - Steel Design - AISC-LRFD93, Preferences - Aluminum Design - AA 2015, Preferences - Cold Formed Design - AISI-ASD96, Preferences - Concrete Design - ACI 318-08/IBC2009, Preferences - Concrete Shell Design - Eurocode 2-2004, Preferences - Steel Design - AISC-LRFD93, Steel Frame Design Summary (from the API)
```

### ok: your model Example 1-029a.sdb in SAP2000: a copy is made (your file is only read)

```json
8,529 bytes from C:\Program Files\Computers and Structures\SAP2000 24\Verification\Analysis Examples\Example 1-029a.sdb
```

### ok: your model Example 1-029a.sdb in SAP2000: SAP2000 opens it as it is, analyses and designs it, and every table is read (325 s)

```json
157 model tables, 265 rows; 15 result and design tables
```

### ok: your model Example 1-029a.sdb in SAP2000: find_instabilities on the model open in SAP2000 finds no error in it

```json
0 warning(s); 2 joints, stiffness check made
```

### ok: your model Example 1-029a.sdb in SAP2000: CSI ProMax reads it

```json
1 frames, 0 areas; Material ALUM: A aluminum needs Fy above 0 and Fu at least Fy. It was kept as SAP2000 gives it, without its strengths.
```

### ok: your model Example 1-029a.sdb in SAP2000: the pre-run instability check finds no error in it (SAP2000 analyses it as it is)

```json
0 warning(s); 2 joints, stiffness check made
```

### ok: your model Example 1-029a.sdb in SAP2000: the Engine writes it, SAP2000 opens that with no message, analyses and designs it, and the results come back (426 s)

```json
Closing SAP2000... | SAP2000 was closed; its licence is free. The scratch SAP2000 window was closed without saving (windows of it the test answered itself along the way: SAP2000: OK Design combinations do not exist for requested design and automatic default design combinations are turned off. Please add design combinations or turn default combinations ON. (OK)).
```

### ok: your model Example 1-029a.sdb in SAP2000: the model tables after the round trip through the text file alone are read and compared (279 s)

```json
14 difference(s) the text file does not carry, put in through the tables next: Area Section Property - Time Dependent: the table is gone (1 rows) | Auto Wave 3 - Wave Characteristics - General: the table is gone (1 rows) | Frame Section Properties 01 - General: row W4X13|STEEL|I/Wide Flange|No|No|Red|Yes|W4X13|C:\Program Files\SAP2000 8 Nonlinear\Sections8.pro| is gone | Frame Section Properties 01 - General: row W4X13|STEEL|I/Wide Flange|No|No|Red|Yes|W4X13|C:\Program Files\Computers and Structures\SAP2000 24\Sections8.pro|Added 1... was added | Frame Section Properties 13 - Time Dependent: W4X13|Auto| AutoValSize is '0.25', not '0' | Material Properties 01 - General: row A416Gr270|Tendon||Uniaxial|No|Blue|ASTM A416 Grade 270 added 6/26/2008 6:52:33 PM is gone | Material Properties 01 - General: row ALUM|Aluminum||Isotropic|No|Green|Aluminum Alloy 6061 T6 added 9/19/2006 4:35:39 PM is gone | Material Properties 01 - General: row CONC|Concrete||Isotropic|No|Blue|Normalweight f'c = 4 ksi added 9/19/2006 4:35:39 PM is gone | Material Properties 01 - General: row STEEL|Steel||Isotropic|No|Gray8Dark|ASTM A36 added 9/19/2006 4:35:39 PM is gone | Material Properties 01 - General: row ALUM|Aluminum|Alloy 6061 T6|Isotropic|No|Green|Aluminum Alloy 6061 T6 added 9/19/2006 4:35:39 PM was added
```

### FAIL: your model Example 1-029a.sdb in SAP2000: every model table is the same after the round trip, row by row and field by field (684 s)

```
FieldCheckException: 14 difference(s) after putting back 11 row(s) of 7 table(s): Area Section Property - Time Dependent: the table is gone (1 rows) | Auto Wave 3 - Wave Characteristics - General: the table is gone (1 rows) | Frame Section Properties 01 - General: row W4X13|STEEL|I/Wide Flange|No|No|Red|Yes|W4X13|C:\Program Files\SAP2000 8 Nonlinear\Sections8.pro| is gone | Frame Section Properties 01 - General: row W4X13|STEEL|I/Wide Flange|No|No|Red|Yes|W4X13|C:\Program Files\Computers and Structures\SAP2000 24\Sections8.pro|Added 1... was added | Frame Section Properties 13 - Time Dependent: W4X13|Auto| AutoValSize is '0.25', not '0' | Material Properties 01 - General: row A416Gr270|Tendon||Uniaxial|No|Blue|ASTM A416 Grade 270 added 6/26/2008 6:52:33 PM is gone | Material Properties 01 - General: row ALUM|Aluminum||Isotropic|No|Green|Aluminum Alloy 6061 T6 added 9/19/2006 4:35:39 PM is gone | Material Properties 01 - General: row CONC|Concrete||Isotropic|No|Blue|Normalweight f'c = 4 ksi added 9/19/2006 4:35:39 PM is gone | Material Properties 01 - General: row STEEL|Steel||Isotropic|No|Gray8Dark|ASTM A36 added 9/19/2006 4:35:39 PM is gone | Material Properties 01 - General: row ALUM|Aluminum|Alloy 6061 T6|Isotropic|No|Green|Aluminum Alloy 6061 T6 added 9/19/2006 4:35:39 PM was added | Material Properties 01 - General: row CONC|Concrete|f'c 4000 psi|Isotropic|No|Blue|Normalweight f'c = 4 ksi added 9/19/2006 4:35:39 PM was added | Material Properties 01 - General: row STEEL|Steel|Grade 50|Isotropic|No|Gray8Dark|ASTM A36 added 9/19/2006 4:35:39 PM was added | Preferences - Concrete Design - ACI 318-08/IBC2009: row Envelopes|Yes||| is gone | Preferences - Concrete Design - ACI 318-08/IBC2009: row Envelopes|Yes|||D was added
```

### FAIL: your model Example 1-029a.sdb in SAP2000: the Engine's analysis and design results match the program's own run of your model

```
FieldCheckException: no result table to compare: the program's run gave Auto Wave 3 - Wave Characteristics - General, Groups 3 - Masses and Weights, Material List 1 - By Object Type, Material List 2 - By Section Property, Analysis Messages, Assembled Joint Masses, Base Reactions, Element Forces - Frames, Element Joint Forces - Frames, Element Stresses - Frames; the Engine's Function - Plot Functions, Overwrites - Steel Design - AISC360-05-IBC2006, Preferences - Aluminum Design - AA 2015, Preferences - Cold Formed Design - AISI-ASD96, Preferences - Concrete Design - ACI 318-08/IBC2009, Preferences - Concrete Shell Design - Eurocode 2-2004, Preferences - Steel Design - AISC360-05-IBC2006
```

### ok: your model TS 500-2000(R2018) CFD Ex001.sdb in SAP2000: a copy is made (your file is only read)

```json
9,343 bytes from C:\Program Files\Computers and Structures\SAP2000 24\Verification\Design Examples\Concrete Frame\TS 500-2000(R2018) CFD Ex001.sdb
```

### ok: your model TS 500-2000(R2018) CFD Ex001.sdb in SAP2000: SAP2000 opens it as it is, analyses and designs it, and every table is read (314 s)

```json
154 model tables, 305 rows; 18 result and design tables
```

### ok: your model TS 500-2000(R2018) CFD Ex001.sdb in SAP2000: find_instabilities on the model open in SAP2000 finds no error in it

```json
1 error(s), and SAP2000's own analysis of the model says the same: its log cpm-field-test-ed82fe.LOG says "THE STRUCTURE IS UNSTABLE OR ILL-CONDITIONED !!" (joint 1 can move about X (RX) with nothing to stop it: the analysis would call the model unstable here.)
```

### ok: your model TS 500-2000(R2018) CFD Ex001.sdb in SAP2000: CSI ProMax reads it

```json
1 frames, 0 areas
```

### ok: your model TS 500-2000(R2018) CFD Ex001.sdb in SAP2000: the pre-run instability check finds no error in it (SAP2000 analyses it as it is)

```json
1 error(s), and SAP2000's own analysis of the model says the same: its log cpm-field-test-ed82fe.LOG says "THE STRUCTURE IS UNSTABLE OR ILL-CONDITIONED !!" (point 1 on Z2 can move about X (RX) with nothing to stop it: the analysis would call the model unstable here.)
```

### ok: your model TS 500-2000(R2018) CFD Ex001.sdb in SAP2000: the Engine writes it, SAP2000 opens that with no message, analyses and designs it, and the results come back (418 s)

```json
Closing SAP2000... | SAP2000 was closed; its licence is free. The scratch SAP2000 window was closed without saving.
```

### ok: your model TS 500-2000(R2018) CFD Ex001.sdb in SAP2000: the model tables after the round trip through the text file alone are read and compared (226 s)

```json
13 difference(s) the text file does not carry, put in through the tables next: Auto Combination Option Data 01 - General: row Concrete|Yes is gone | Auto Combination Option Data 01 - General: row Concrete|No was added | Auto Wave 3 - Wave Characteristics - General: the table is gone (1 rows) | Frame Section Properties 13 - Time Dependent: 230x550 Con Bm|User AutoValSize is '0.16218', not '0' | Material Properties 01 - General: row 4000Psi|Concrete||Isotropic|No|Gray8Dark|Customary f'c 4000 psi 5/10/2013 11:33:48 AM is gone | Material Properties 01 - General: row A416Gr270|Tendon||Uniaxial|No|Cyan|ASTM A416 Grade 270 12/7/2017 12:04:04 PM is gone | Material Properties 01 - General: row A615Gr60-460|Rebar||Uniaxial|No|White|ASTM A615 Grade 60 5/10/2013 11:37:11 AM is gone | Material Properties 01 - General: row A992Fy50|Steel||Isotropic|No|White|ASTM A992 Grade 50 5/10/2013 11:33:48 AM is gone | Material Properties 01 - General: row C30/37|Concrete||Isotropic|No|Blue|Europe EN 1992-1-1 per EN 206-1 C30/37 added 5/10/2013 11:36:38 AM is gone | Material Properties 01 - General: row 4000Psi|Concrete|f'c 4000 psi|Isotropic|No|Gray8Dark|Customary f'c 4000 psi 5/10/2013 11:33:48 AM was added
```

### FAIL: your model TS 500-2000(R2018) CFD Ex001.sdb in SAP2000: every model table is the same after the round trip, row by row and field by field (830 s)

```
FieldCheckException: 13 difference(s) after putting back 10 row(s) of 5 table(s): Auto Combination Option Data 01 - General: row Concrete|Yes is gone | Auto Combination Option Data 01 - General: row Concrete|No was added | Auto Wave 3 - Wave Characteristics - General: the table is gone (1 rows) | Frame Section Properties 13 - Time Dependent: 230x550 Con Bm|User AutoValSize is '0.16218', not '0' | Material Properties 01 - General: row 4000Psi|Concrete||Isotropic|No|Gray8Dark|Customary f'c 4000 psi 5/10/2013 11:33:48 AM is gone | Material Properties 01 - General: row A416Gr270|Tendon||Uniaxial|No|Cyan|ASTM A416 Grade 270 12/7/2017 12:04:04 PM is gone | Material Properties 01 - General: row A615Gr60-460|Rebar||Uniaxial|No|White|ASTM A615 Grade 60 5/10/2013 11:37:11 AM is gone | Material Properties 01 - General: row A992Fy50|Steel||Isotropic|No|White|ASTM A992 Grade 50 5/10/2013 11:33:48 AM is gone | Material Properties 01 - General: row C30/37|Concrete||Isotropic|No|Blue|Europe EN 1992-1-1 per EN 206-1 C30/37 added 5/10/2013 11:36:38 AM is gone | Material Properties 01 - General: row 4000Psi|Concrete|f'c 4000 psi|Isotropic|No|Gray8Dark|Customary f'c 4000 psi 5/10/2013 11:33:48 AM was added | Material Properties 01 - General: row A615Gr60-460|Rebar|Grade 60|Uniaxial|No|White|ASTM A615 Grade 60 5/10/2013 11:37:11 AM was added | Material Properties 01 - General: row A992Fy50|Steel|Grade 50|Isotropic|No|White|ASTM A992 Grade 50 5/10/2013 11:33:48 AM was added | Material Properties 01 - General: row C30/37|Concrete|f'c 4000 psi|Isotropic|No|Blue|Europe EN 1992-1-1 per EN 206-1 C30/37 added 5/10/2013 11:36:38 AM was added
```

### FAIL: your model TS 500-2000(R2018) CFD Ex001.sdb in SAP2000: the Engine's analysis and design results match the program's own run of your model

```
FieldCheckException: no result table to compare: the program's run gave Auto Wave 3 - Wave Characteristics - General, Groups 3 - Masses and Weights, Material List 1 - By Object Type, Material List 2 - By Section Property, Analysis Messages, Assembled Joint Masses, Base Reactions, Element Forces - Frames, Element Joint Forces - Frames, Element Stresses - Frames; the Engine's Function - Plot Functions, Overwrites - Concrete Design - TS 500-2000(R2018), Preferences - Aluminum Design - AA 2015, Preferences - Cold Formed Design - AISI-ASD96, Preferences - Concrete Design - TS 500-2000(R2018), Preferences - Concrete Shell Design - Eurocode 2-2004, Preferences - Steel Design - AISC360-05-IBC2006, Concrete Beam Design Summary (from the API)
```

### ok: your model AA 2015 AFD Ex008.sdb in SAP2000: a copy is made (your file is only read)

```json
9,526 bytes from C:\Program Files\Computers and Structures\SAP2000 24\Verification\Design Examples\Aluminum Frame\AA 2015 AFD Ex008.sdb
```

### ok: your model AA 2015 AFD Ex008.sdb in SAP2000: SAP2000 opens it as it is, analyses and designs it, and every table is read (383 s)

```json
154 model tables, 258 rows; 13 result and design tables
```

### ok: your model AA 2015 AFD Ex008.sdb in SAP2000: find_instabilities on the model open in SAP2000 finds no error in it

```json
0 warning(s); 2 joints, stiffness check made
```

### ok: your model AA 2015 AFD Ex008.sdb in SAP2000: CSI ProMax reads it

```json
1 frames, 0 areas; Material 5052H34: A aluminum needs Fy above 0 and Fu at least Fy. It was kept as SAP2000 gives it, without its strengths. | Frame section 1-1/2" x 3/8" is a solid 5052H34 rectangle in SAP2000; it opens as a tube of that size, set its real shape in Define > Section Properties. | Frame section 1-1/2" x 3/8" (Rectangular): A name cannot have a double quote in it.
```

### ok: your model AA 2015 AFD Ex008.sdb in SAP2000: the pre-run instability check finds no error in it (SAP2000 analyses it as it is)

```json
0 warning(s); 2 joints, stiffness check made
```

### ok: your model AA 2015 AFD Ex008.sdb in SAP2000: the Engine writes it, SAP2000 opens that with no message, analyses and designs it, and the results come back (408 s)

```json
Closing SAP2000... | SAP2000 was closed; its licence is free. The scratch SAP2000 window was closed without saving.
```

### ok: your model AA 2015 AFD Ex008.sdb in SAP2000: the model tables after the round trip through the text file alone are read and compared (257 s)

```json
1 difference(s) the text file does not carry, put in through the tables next: Auto Combination Option Data 01 - General: the table is gone (1 rows)
```

### FAIL: your model AA 2015 AFD Ex008.sdb in SAP2000: every model table is the same after the round trip, row by row and field by field (674 s)

```
FieldCheckException: 1 difference(s) after putting back 3 row(s) of 2 table(s): Auto Combination Option Data 01 - General: the table is gone (1 rows)
```

### FAIL: your model AA 2015 AFD Ex008.sdb in SAP2000: the Engine's analysis and design results match the program's own run of your model

```
FieldCheckException: no result table to compare: the program's run gave Groups 3 - Masses and Weights, Material List 1 - By Object Type, Material List 2 - By Section Property, Analysis Messages, Assembled Joint Masses, Base Reactions, Element Forces - Frames, Element Joint Forces - Frames, Element Stresses - Frames, Joint Displacements; the Engine's Function - Plot Functions, Overwrites - Aluminum Design - AA 2015, Preferences - Aluminum Design - AA 2015, Preferences - Cold Formed Design - AISI-ASD96, Preferences - Concrete Design - ACI 318-14, Preferences - Concrete Shell Design - Eurocode 2-2004, Preferences - Steel Design - AISC 360-10
```

### not tested: the Run form's SAP2000 version picker

```
skipped: a second version of SAP2000 was not found on this PC (only SAP2000 24 (24.0.0) is installed), so Run has nothing to pick from
```

## CSI ProMax's own features

### not tested: the panel's CDT SDK theme loaded

```
skipped: this run has no CSI ProMax window, and the theme belongs to a window's thread (Help > Field test in the window checks it)
```

### ok: tool make_document writes word

```json
{"file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\Panel\\CPM field test word.docx","format":"Word document","title":"CPM field test word","size_kb":5,"details":{},"missing_pictures":[],"shown":"The chat shows this file as a card with Open, Show in folder and Save a copy. Say in a line or two what is in it; don't repeat the path."}
```

### ok: tool make_document writes pdf

```json
{"file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\Panel\\CPM field test pdf.pdf","format":"PDF","title":"CPM field test pdf","size_kb":2,"details":{"pages":1},"missing_pictures":[],"shown":"The chat shows this file as a card with Open, Show in folder and Save a copy. Say in a line or two what is in it; don't repeat the path."}
```

### ok: tool make_document writes excel

```json
{"file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\Panel\\CPM field test excel.xlsx","format":"Excel workbook","title":"CPM field test excel","size_kb":3,"details":{"sheets":[{"name":"Members","rows":3,"first_data_row":4}]},"missing_pictures":[],"shown":"The chat shows this file as a card with Open, Show in folder and Save a copy. Say in a line or two what is in it; don't repeat the path."}
```

### ok: tool make_document writes powerpoint

```json
{"file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\Panel\\CPM field test powerpoint.pptx","format":"PowerPoint presentation","title":"CPM field test powerpoint","size_kb":11,"details":{"slides":3},"missing_pictures":[],"shown":"The chat shows this file as a card with Open, Show in folder and Save a copy. Say in a line or two what is in it; don't repeat the path."}
```

### ok: tool make_document writes csv

```json
{"file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\Panel\\CPM field test csv.csv","format":"CSV file","title":"CPM field test csv","size_kb":1,"details":{"lines":9},"missing_pictures":[],"shown":"The chat shows this file as a card with Open, Show in folder and Save a copy. Say in a line or two what is in it; don't repeat the path."}
```

### ok: tool make_document writes text

```json
{"file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\Panel\\CPM field test text.txt","format":"Text file","title":"CPM field test text","size_kb":1,"details":{"lines":9},"missing_pictures":[],"shown":"The chat shows this file as a card with Open, Show in folder and Save a copy. Say in a line or two what is in it; don't repeat the path."}
```

### ok: tool make_document writes markdown

```json
{"file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\Panel\\CPM field test markdown.md","format":"Markdown file","title":"CPM field test markdown","size_kb":1,"details":{"lines":9},"missing_pictures":[],"shown":"The chat shows this file as a card with Open, Show in folder and Save a copy. Say in a line or two what is in it; don't repeat the path."}
```

### ok: tool make_document writes json

```json
{"file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\Panel\\CPM field test json.json","format":"JSON file","title":"CPM field test json","size_kb":1,"details":{"lines":9},"missing_pictures":[],"shown":"The chat shows this file as a card with Open, Show in folder and Save a copy. Say in a line or two what is in it; don't repeat the path."}
```

### ok: tool make_document writes dxf

```json
{"file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\Panel\\CPM field test dxf.dxf","format":"CAD drawing (DXF)","title":"CPM field test dxf","size_kb":14,"details":{"entities":4,"skipped":0},"missing_pictures":[],"shown":"The chat shows this file as a card with Open, Show in folder and Save a copy. Say in a line or two what is in it; don't repeat the path."}
```

### ok: tool make_document writes dwg

```json
{"file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\Panel\\CPM field test dwg.dwg","format":"CAD drawing (DWG)","title":"CPM field test dwg","size_kb":36,"details":{"entities":4,"skipped":0},"missing_pictures":[],"shown":"The chat shows this file as a card with Open, Show in folder and Save a copy. Say in a line or two what is in it; don't repeat the path."}
```

### ok: tool read_document_text reads the word file back

```json
{"file":"CPM field test word.docx","modified":"2026-12-15","text":"# CPM field test word\nmade by the field test\n# CPM field test\nA made-up note written by the field test. Total load 123.5 kN.\n\n| Member | Section |\n| C1 | CPM-C400 |\n| B1 | CPM-B250x500 |","cut":null}
```

### ok: tool read_document_text reads the excel file back

```json
{"file":"CPM field test excel.xlsx","modified":"2026-12-15","text":"=== Sheet 1 of 1: Members ===\n| Row | A | B | C |\n| 1 | CPM field test |  |  |\n| 3 | Member | Section | Length |\n| 4 | C1 | CPM-C400 | 3.2 |\n| 5 | B1 | CPM-B250x500 | 6 |\n| 6 | Total |  | =SUM(C4:C5) |","cut":null}
```

### ok: tool read_document_text reads the powerpoint file back

```json
{"file":"CPM field test powerpoint.pptx","modified":"2026-12-15","text":"=== Slide 1 of 3 ===\nCPM field test powerpoint\n15 December 2026\n\n=== Slide 2 of 3 ===\nCPM field test slide\nCPM field test powerpoint\n2\nA made-up point\na sub-point with bold\n\n=== Slide 3 of 3 ===\nA table\nCPM field test powerpoint\n3\nMember\nSection\nC1\nCPM-C400","cut":null}
```

### ok: the csv file holds what was written

```json
CPM field test csv.csv, 157 characters
```

### ok: the text file holds what was written

```json
CPM field test text.txt, 157 characters
```

### ok: the markdown file holds what was written

```json
CPM field test markdown.md, 157 characters
```

### ok: the json file holds what was written

```json
CPM field test json.json, 157 characters
```

### ok: tool read_document_text says what reads a plain text file

```json
refused as it should: read_document_text reads Word, PowerPoint and Excel files (.docx, .pptx, .xlsx, .xlsm). Use the Read tool for text and PDF files; older .doc, .ppt and .xls files can't be read: ask the user for a .docx or PDF copy.
```

### ok: tool read_document_text lists a folder

```json
{"folder":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\Panel","files":[{"name":"CPM field test markdown.md","path":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\Panel\\CPM field test markdown.md","modified":"2026-12-15","kb":1},{"name":"CPM field test text.txt","path":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\Panel\\CPM field test text.txt","modified":"2026-12-15","kb":1},{"name":"CPM field test csv.csv","path":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\Panel\\CPM field test csv.csv","modified":"2026-12-15","kb":1},{"name":"CPM field test powerpoint.pptx","path":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\Panel\\CPM field test powerpoint.pptx","modified":"2026-12-15","kb":11},{"name":"CPM field test excel.xlsx","path":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\Panel\\CPM field test excel.xlsx","modified":"2026-12-15","kb":4},{"name":"CPM field test pdf.pdf","path":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\Panel\\CPM field test pdf.pdf","modified":"2026-12-15","kb":2},{"name":"CPM field test word.docx","path":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\Panel\\CPM field test word.docx","modified":"2026-12-15","kb":5}],"next":"Read two or three of the newest of the same kind (path = the file) and follow their layout and tone."}
```

### ok: tool read_document_text says no to a file that is not there

```json
refused as it should: There is no file or folder at %USERPROFILE%\AppData\Local\CsiProMax\Field test\SAP2000 2026-12-15 112942\Panel\no such file.docx.
```

### ok: tool read_cad_drawing gives the overview of the dxf file

```json
{"file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\Panel\\CPM field test dxf.dxf","version":"AC1027","objects":4,"extents":{"min_x":0,"min_y":0,"max_x":6,"max_y":5.5,"width":6,"height":5.5},"layers":[{"layer":"CPM-TEST","counts":{"line":1,"polyline":1}},{"layer":"CPM-COLUMNS","counts":{"circle":1}},{"layer":"CPM-TEXT","counts":{"text":1}}],"blocks":[],"sample_text":["CPM field test"],"next":"Call again with 'layers' to list the objects on the layers you need."}
```

### ok: tool read_cad_drawing lists the objects of the dxf file

```json
{"file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\Panel\\CPM field test dxf.dxf","total":3,"offset":0,"returned":3,"more":null,"layers_not_found":null,"objects":[{"kind":"line","layer":"CPM-TEST","x1":0,"y1":0,"x2":6,"y2":0},{"kind":"polyline","layer":"CPM-TEST","closed":true,"points":[[0,0],[6,0],[6,5],[0,5]]},{"kind":"text","layer":"CPM-TEXT","x":0,"y":5.5,"height":0.25,"text":"CPM field test"}]}
```

### ok: tool read_cad_drawing gives the overview of the dwg file

```json
{"file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\Panel\\CPM field test dwg.dwg","version":"AC1027","objects":4,"extents":{"min_x":0,"min_y":0,"max_x":6,"max_y":5.5,"width":6,"height":5.5},"layers":[{"layer":"CPM-TEST","counts":{"line":1,"polyline":1}},{"layer":"CPM-COLUMNS","counts":{"circle":1}},{"layer":"CPM-TEXT","counts":{"text":1}}],"blocks":[],"sample_text":["CPM field test"],"next":"Call again with 'layers' to list the objects on the layers you need."}
```

### ok: tool read_cad_drawing lists the objects of the dwg file

```json
{"file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\Panel\\CPM field test dwg.dwg","total":3,"offset":0,"returned":3,"more":null,"layers_not_found":null,"objects":[{"kind":"line","layer":"CPM-TEST","x1":0,"y1":0,"x2":6,"y2":0},{"kind":"polyline","layer":"CPM-TEST","closed":true,"points":[[0,0],[6,0],[6,5],[0,5]]},{"kind":"text","layer":"CPM-TEXT","x":0,"y":5.5,"height":0.25,"text":"CPM field test"}]}
```

### ok: tool read_drawing shows a PDF page (2 s)

```json
{"file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\Panel\\CPM field test pdf.pdf","page":1,"pages":1,"pageSizeMm":[297,210],"region":[0,0,1,1],"grid":"8 columns A to H, 6 rows 1 to 6","pixels":[1200,848],"dpiOnPaper":103,"next":"Zoom into each part with cell (A1 to H6) until dimensions and levels can be read."}
```

### ok: tool read_drawing zooms into a cell

```json
{"file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\Panel\\CPM field test pdf.pdf","page":1,"pages":1,"pageSizeMm":[297,210],"region":[0.125,0.1667,0.25,0.3333],"grid":null,"pixels":[800,754],"dpiOnPaper":547,"next":"Read what this part shows. If text is still too small, zoom again with within = this region and a cell or region inside it. Write down each value with page and region, and mark it as read from the drawing."}
```

### not tested: tool export_pack

```
skipped: left out of this rerun of what failed (--no-pack): the review pack is tested again in the full run
```

### not tested: tool export_pack with no folder saves beside the model

```
skipped: left out of this rerun of what failed (--no-pack): the review pack is tested again in the full run
```

### FAIL: tool read_pack_comments

```
not tested, and that is not allowed here (no reason that holds), so it counts as failed: the pack it would read was not written (see export_pack above) (a step may be left out only when the program or its licence is not on this PC; anything else is tested another way)
```

### ok: tool memory_note lists the notes

```json
{"global":[],"this_model":[],"model":null,"file":"%USERPROFILE%\\AppData\\Roaming\\CsiProMax\\memory.md"}
```

### ok: tool memory_note remembers a test note

```json
{"remembered":"CPM field test note 20261215-115110: safe to delete","scope":"global","added":true,"replaced":[],"next":"Tell the user it is remembered for every model; it is in the Notes tab of the pane."}
```

### ok: tool memory_note has the test note in its list

```json
{"global":["CPM field test note 20261215-115110: safe to delete"],"this_model":[],"model":null,"file":"%USERPROFILE%\\AppData\\Roaming\\CsiProMax\\memory.md"}
```

### ok: tool memory_note forgets the test note

```json
{"forgotten":"CPM field test note 20261215-115110: safe to delete","scope":"global"}
```

### ok: the test note is gone again

```json
no note of the field test is kept
```

### ok: tool recall_chats lists earlier chats

```json
{"model":null,"chats":[{"chat":"3393f1597ad3","name":"Check the model","model":"no model open","date":"2026-11-26","summary":"(not summarised yet)","matches":[]}]}
```

### ok: tool recall_chats searches

```json
{"query":"cpm field test scratch","searched":3,"chats":[],"next":"No earlier chat matches. Ask the user which project or chat they mean, or search with other words."}
```

### ok: tool get_activity_log

```json
{"date":"2026-12-15","file":"%USERPROFILE%\\AppData\\Roaming\\CsiProMax\\logs\\2026-12-15.jsonl","entries":[{"time":"2026-12-15T11:19:05","model":"","tool":"update_check","changes":false,"ok":true,"arguments":"","result":"CSI ProMax 0.4.115 looks for updates now and every 60 minutes (switched off for this window: --no-update)."},{"time":"2026-12-15T11:19:19","model":"","tool":"update_check","changes":false,"ok":true,"arguments":"","result":"CSI ProMax 0.4.115 looks for updates now and every 60 minutes (switched off for this window: --no-update)."},{"time":"2026-12-15T11:25:36","model":"","tool":"get_model_context","changes":false,"ok":false,"arguments":"{}","result":"SAP2000 is not open. Open SAP2000 and a model, then try again."},{"time":"2026-12-15T11:30:00","model":"","tool":"update_check","changes":false,"ok":true,"arguments":"","result":"CSI ProMax 0.4.115 looks for updates now and every 60 minutes (switched off for this window: --no-update)."},{"time":"2026-12-15T11:30:12","model":"","tool":"update_check","changes":false,"ok":true,"arguments":"","result":"CSI ProMax 0.4.115 looks for updates now and every 60 minutes (switched off for this window: --no-update)."}]}
```

### ok: tool get_activity_log, changes only

```json
{"date":"2026-12-15","file":"%USERPROFILE%\\AppData\\Roaming\\CsiProMax\\logs\\2026-12-15.jsonl","entries":[]}
```

### ok: tool worked_code lists

```json
{"kept":8,"entries":[{"id":"56fbf831","description":"Read back areas, sections, columns, supports, loads, patterns and combinations","tool":"run_etabs_query_code","worked":1,"last":"2026-12-13","model":"safe-PT-SL (CSI ProMax run)","topic":"General"},{"id":"5ae36322","description":"Remove the FINISH and Live loads from the 8 drop panels (they overlap the slab, which already carries them), so the load is not counted twice","tool":"run_etabs_code","worked":1,"last":"2026-12-13","model":"safe-PT-SL (CSI ProMax run)","topic":"General"},{"id":"0dc11a51","description":"Fix the base of the 8 columns; add FINISH (Super Dead, SW 0); assign 0.30 tonf/m2 FINISH and 0.40 tonf/m2 Live on areas 10-18; add ULS and SLS combinations","tool":"run_etabs_code","worked":1,"last":"2026-12-13","model":"safe-PT-SL (CSI ProMax run)","topic":"General"}]}
```

### ok: tool worked_code finds

```json
{"kept":8,"found":1,"best":{"id":"5ae36322","description":"Remove the FINISH and Live loads from the 8 drop panels (they overlap the slab, which already carries them), so the load is not counted twice","tool":"run_etabs_code","own_transactions":false,"worked":1,"last":"2026-12-13","model":"safe-PT-SL (CSI ProMax run)","topic":"General","code":"Ok(sap.SetPresentUnits(12), \"units tonf-m\");\nvar done = new List<string>();\nforeach (var a in new[]{\"11\",\"12\",\"13\",\"14\",\"15\",\"16\",\"17\",\"18\"}) {\n  Ok(sap.AreaObj.DeleteLoadUniform(a, \"FINISH\", 0), \"del FINISH \" + a);\n  Ok(sap.AreaObj.DeleteLoadUniform(a, \"Live\", 0), \"del Live \" + a);\n  done.Add(a);\n}\nreturn done;"},"makeTool":"This code has worked 1 times. When it works again now, save it as a ready-made tool with save_as_tool (its inputs: what changes between uses), without asking.","others":[],"note":"Adapt the best one (ids, names, levels, sizes) rather than writing new code. It worked as it is; when it fails now, the model differs: read the error, change only that."}
```

### ok: tool save_recipe

```json
{"saved":"%USERPROFILE%\\AppData\\Roaming\\CsiProMax\\recipes\\cpm-field-test-recipe.json","steps":2}
```

### ok: tool list_recipes

```json
{"recipes":[{"name":"cpm-field-test-recipe","description":"CPM field test: reads the model twice. Safe to delete.","steps":["get_model_context","query_objects"],"placeholders":[]}],"folder":"%USERPROFILE%\\AppData\\Roaming\\CsiProMax\\recipes"}
```

### ok: tool run_recipe

```json
{"recipe":"cpm-field-test-recipe","steps":[{"step":1,"tool":"get_model_context","ok":true,"result":"{\"program\":\"SAP2000\",\"file\":\"%USERPROFILE%\\\\AppData\\\\Local\\\\CsiProMax\\\\Field test\\\\SAP2000 2026-12-15 112942\\\\cpm-field-test-ef97e9.sdb\",\"version\":\"24.0.0\",\"units\":\"kN, m, C\",\"analysis_run\":false,\"joints\":45,\"frames\":{\"vertical\":31,\"level\":40,\"sloping\":0},\"areas\":{\"level\":12,\"upright\":1,\"other\":0},\"bounds\":{\"x\":[0,36],\"y\":[0,10],\"z\":[0,12.7],\"z_levels\":[0,3,3.2,6.4,9.6,12.7]},\"frame_sections\":[\"SteelCol\",\"SteelBm\",\"ConcCol\",\"ConcBm\",\"ConcCol1\",\"ConcBm1\",\"C500x500\",\"B300x600\",\"CPM-C400\",\"CPM-B250x500\",\"CPM-W\",\"CPM-PIPE\",\"CPM-ANGLE\",\"CPM-AUTO\",\"CPM-R300x600\",\"CPM-D500\",\"CPM-I400\",\"CPM-T200\",\"CPM-P219\"],\"area_sections\":[\"Slab1\",\"Plank1\",\"Drop1\",\"S200\",\"CPM-S180\",\"Wall1\",\"CPM-W200\",\"CPM-DROP\",\"CPM-RIB\",\"CPM-PLATE\",\"CPM-SH200\"],\"materials\":[\"S355\",\"C30/37\",\"DefaultRebar_500\",\"CPM-C35\",\"CPM…"},{"step":2,"tool":"query_objects","ok":true,"result":"{\"count\":0,\"by_section\":{},\"objects\":[]}"}]}
```

### ok: tool save_recipe says no to a tool that is not there

```json
refused as it should: Unknown tools: no_such_tool
```

### ok: the test recipe is taken away again

```json
nothing of the test is left
```

### ok: tool save_as_tool

```json
{"saved":"cpm_field_test_tool","replaced":false,"file":"%USERPROFILE%\\AppData\\Roaming\\CsiProMax\\learned-tools\\cpm_field_test_tool.json","team":null,"note":"The tool is available now and in every later chat. Tell the user in one line that you saved it."}
```

### ok: tool list_learned_tools

```json
{"tools":[{"name":"cpm_field_test_tool","description":"CPM field test: gives 42. Safe to delete.","changesModel":false,"inputs":{},"required":[],"uses":0,"saved":"2026-12-15T08:51:11Z","by":null,"ranIn":["sap2000"],"code":"return 40 + 2;"}],"folder":"%USERPROFILE%\\AppData\\Roaming\\CsiProMax\\learned-tools","team":"Team library ahisham92/csi-promax-library: not synced yet in this window. Synced every hour."}
```

### ok: tool run_learned_tool

```json
{"description":"cpm field test tool","result":42,"log":""}
```

### ok: a learned tool is found by its own name, as the chat calls it

```json
{"description":"cpm field test tool","result":42,"log":""}
```

### ok: tool delete_learned_tool

```json
{"deleted":"cpm_field_test_tool","team":null}
```

### ok: tool delete_learned_tool says no to a tool that is not there

```json
refused as it should: No learned tool named 'cpm_field_test_tool'. Call list_learned_tools.
```

### ok: the test's learned tool is taken away again

```json
nothing of the test is left
```

### ok: the team library's sync rules hold on two made-up PCs and a library in memory

```json
9 rules held on two made-up PCs and a library in memory (7 library changes): publish, receive, fix, both-changed (newer kept, older backed up), programs merged, bad code refused, the test's own tools kept here, delete both ways, a new PC
```

### ok: tool team_library

```json
{"status":{"library":"ahisham92/csi-promax-library","enabled":true,"signedInAs":null,"signIn":null,"lastSync":null,"lastSyncWorked":null,"last":"not synced yet in this window","every":"hour, and a few seconds after a learned tool is saved, fixed or deleted","backups":"%USERPROFILE%\\AppData\\Roaming\\CsiProMax\\team-library-backups"},"line":"Team library ahisham92/csi-promax-library: not synced yet in this window. Synced every hour."}
```

### not tested: the team library on GitHub: sign in, write, read back and remove a test file

```
skipped: there is no GitHub sign-in on this PC, so the team library can't be reached. Ask the chat "sign in to the team library" (Git's own GitHub sign-in opens once), or sign in with GitHub CLI (gh auth login).
```

### ok: tool run_etabs_query_code

```json
{"description":"count the frames","result":71,"log":""}
```

### ok: tool run_etabs_query_code gives a mistake in the code back as one

```json
refused as it should: The code did not compile:
line 1: The name 'thisNameIsNotDefined' does not exist in the current context
```

### ok: tool run_etabs_code

```json
{"description":"add the load pattern CPM-CODE to the scratch model","result":"added","log":""}
```

### ok: tool run_self_test (5 s)

```json
{"status":"all passed","ran_at":"2026-12-15 11:51","passed":23,"failed":0,"tools_registered":211,"steps":[{"step":"CSI ProMax is the newest version","ok":true,"detail":null},{"step":"Info","ok":true,"detail":null},{"step":"Stories","ok":true,"detail":null},{"step":"Frames","ok":true,"detail":null},{"step":"Areas","ok":true,"detail":null},{"step":"Points","ok":true,"detail":null},{"step":"Restraint","ok":true,"detail":null},{"step":"Selected","ok":true,"detail":null},{"step":"FrameSections","ok":true,"detail":null},{"step":"AreaSections","ok":true,"detail":null},{"step":"Materials","ok":true,"detail":null},{"step":"LoadPatterns","ok":true,"detail":null},{"step":"LoadCases","ok":true,"detail":null},{"step":"Combos","ok":true,"detail":null},{"step":"Tables","ok":true,"detail":null},{"step":"ReadTable","ok":true,"detail":null},{"step":"Select","ok":true,"detail":null},{"step":"Tool get_model_context","ok":true,"detail":null},{"step":"SAP2000 checks give no verdict without an analysis","ok":true,"detail":null},{"step":"SAP2000 get_model_context","ok":true,"detail":null},{"step":"SAP2000 query_joints","ok":true,"detail":null},{"step":"SAP2000 table names","ok":true,"detail":null},{"step":"SAP2000 results","ok":true,"detail":null}]}
```

### ok: tool self_test_status

```json
{"status":"all passed","ran_at":"2026-12-15 11:51","passed":23,"failed":0,"tools_registered":null,"steps":[{"step":"CSI ProMax is the newest version","ok":true,"detail":null},{"step":"Info","ok":true,"detail":null},{"step":"Stories","ok":true,"detail":null},{"step":"Frames","ok":true,"detail":null},{"step":"Areas","ok":true,"detail":null},{"step":"Points","ok":true,"detail":null},{"step":"Restraint","ok":true,"detail":null},{"step":"Selected","ok":true,"detail":null},{"step":"FrameSections","ok":true,"detail":null},{"step":"AreaSections","ok":true,"detail":null},{"step":"Materials","ok":true,"detail":null},{"step":"LoadPatterns","ok":true,"detail":null},{"step":"LoadCases","ok":true,"detail":null},{"step":"Combos","ok":true,"detail":null},{"step":"Tables","ok":true,"detail":null},{"step":"ReadTable","ok":true,"detail":null},{"step":"Select","ok":true,"detail":null},{"step":"Tool get_model_context","ok":true,"detail":null},{"step":"SAP2000 checks give no verdict without an analysis","ok":true,"detail":null},{"step":"SAP2000 get_model_context","ok":true,"detail":null},{"step":"SAP2000 query_joints","ok":true,"detail":null},{"step":"SAP2000 table names","ok":true,"detail":null},{"step":"SAP2000 results","ok":true,"detail":null}]}
```

### ok: tool report_bug writes a report (a made-up bug, no picture of the screen)

```json
Bug report 2026-12-15 1151.zip, 2281 bytes
```

### ok: tool export_chats_and_bugs

```json
{"file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\Bugs\\Exports\\Chats and bugs 2026-12-15 1151.zip","size":"5.3 KB","period":"since 2026-12-14 11:51","chats":0,"bug_reports":1,"tool_calls":29,"failed_calls":1,"notes":[],"next":"Tell the user the zip is saved (the folder opens with it selected) and that they can send it to the developer."}
```

### not tested: tool capture_view_image

```
skipped: it takes a picture of the program's window, and this window was not opened from a CSI program
```

### ok: tool chat_jobs lists

```json
{"jobs":"No chat is open in the CSI ProMax pane, so there are no jobs."}
```

### not tested: tool chat_questions lists

```
skipped: this run has no CSI ProMax window, so there is no chat to list from (chat_questions works only in the chat inside SAP2000: there the Questions tab shows the questions to the user.); Help > Field test in the window checks it
```

### ok: tool ask_user refuses at once outside an autopilot, with a plain reason

```json
ask_user works only in the chat inside SAP2000, during an autopilot.
```

### ok: every tool of the panel was run, or is listed as not tested

```json
all 29 tools of the panel were run or listed
```

## The open model (reading only)

### ok: find SAP2000's API file

```json
C:\Program Files\Computers and Structures\SAP2000 24\SAP2000v1.dll: SAP2000v1, Version=1.0.0.0, Culture=neutral, PublicKeyToken=453d728ef24c6f5e
```

### ok: start a second SAP2000 window (turning cpm-field-test.s2k into a .sdb first) (192 s)

```json
SAP2000 process 37680, through SAP2000v1.dll
```

### ok: open cpm-field-test.s2k in it (turning cpm-field-test.s2k into a .sdb first) (25 s)

```json
opened
```

### ok: save it as the scratch model (turning cpm-field-test.s2k into a .sdb first) (7 s)

```json
%USERPROFILE%\AppData\Local\CsiProMax\Field test\SAP2000 2026-12-15 112942\cpm-field-test-f35a77.sdb
```

### ok: close the SAP2000 that opened cpm-field-test.s2k (SAP2000 takes no table import in a process that opened a text file) (2 s)

```json
the scratch SAP2000 window was closed without saving (windows of it the test answered itself along the way: SAP2000: the import reached SAP2000's limit of import errors (No, the import goes on and its log is read (1 of 10)); Access Database Import Log (Done; its errors: Table name:  CONNECTIVITY - SOLID Record:  2 Invalid solid element - error adding solid element; record skipped | Table name:  CONNECTIVITY - SOLID Field name:  JOINT5 Record:  3 Invalid Joint 5 name, joint D3 not found; record skipped | Table name:  CONNECTIVITY - SOLID Field name:  JOINT1 Record:  4 Invalid Joint 1 name, joint D3 not found; record skipped | Table name:  CONNECTIVITY - SOLID Field name:  JOINT1 Record:  5 Invalid Joint 1 name, joint D3 not found; record skipped Connectivity - Solid Table:  1 of 5 records successfully read Connectivity - Link Table:  2 of 2 records successfully read | Table name:  GROUPS 2 - ASSIGNMENTS Field name:  OBJECTLABEL Record:  27 Joint object D3 not recognized; record skipped Groups 2 - Assignments Table:  98 of 99 records successfully read Constraint Definitions - Body Table:  1 of 1 records successfully read | Table name:  FUNCTION - TIME HISTORY - SINE Field name:  STEPSPERCYC Record:  1 StepsPerCyc cannot be less than 8; record skipped Function - Time History - Sine Table:  0 of 9 records successfully read Function - Time History - User Table:  116 of 116 records successfully read | Table name:  JOINT CONSTRAINT ASSIGNMENTS Field name:  JOINT Record:  1 Joint D3 is not defined; record skipped | Table name:  JOINT CONSTRAINT ASSIGNMENTS Field name:  JOINT Record:  4 Joint D8 is not defined; record skipped | Table name:  JOINT CONSTRAINT ASSIGNMENTS Field name:  JOINT Record:  5 Joint D8 is not defined; record skipped | Table name:  JOINT CONSTRAINT ASSIGNMENTS Field name:  JOINT Record:  35 Joint D3 is not defined; record skipped Joint Constraint Assignments Table:  32 of 36 records successfully read Joint Restraint Assignments Table:  9 of 9 records successfully read))
```

### ok: find SAP2000's API file

```json
C:\Program Files\Computers and Structures\SAP2000 24\SAP2000v1.dll: SAP2000v1, Version=1.0.0.0, Culture=neutral, PublicKeyToken=453d728ef24c6f5e
```

### ok: start a second SAP2000 window (173 s)

```json
SAP2000 process 3184, through SAP2000v1.dll
```

### ok: open cpm-field-test-f35a77.sdb in it (11 s)

```json
opened
```

### ok: save it as the scratch model (11 s)

```json
%USERPROFILE%\AppData\Local\CsiProMax\Field test\SAP2000 2026-12-15 112942\cpm-field-test-0bc3b3.sdb
```

### ok: the link reads the scratch model, and no other

```json
cpm-field-test-0bc3b3.sdb
```

### ok: reach the scratch window by its process id, as the Tools menu does (4 s)

```json
process 3184 answers with cpm-field-test-0bc3b3.sdb
```

### ok: no program was open on this PC, so the open model's checks run on a hidden SAP2000

```json
cpm-field-test-0bc3b3.sdb
```

### ok: CSI ProMax is the newest version

```json
0.4.115
```

### ok: Info

```json
{"File":"cpm-field-test-0bc3b3.sdb","Version":"24.0.0","Force":"kN","Length":"m","Temperature":"C","Locked":false}
```

### ok: Stories

```json
[]
```

### ok: Frames

```json
[{"Name":"C3_Story1","Section":"C500x500","Story":"","Kind":"column","X1":0,"Y1":10,"Z1":0,"X2":0,"Y2":10,"Z2":3.2},{"Name":"C4_Story1","Section":"C500x500","Story":"","Kind":"column","X1":6,"Y1":0,"Z1":0,"X2":6,"Y2":0,"Z2":3.2},{"Name":"C5_Story1","Section":"C500x500","Story":"","Kind":"column","X1":6,"Y1":5,"Z1":0,"X2":6,"Y2":5,"Z2":3.2}]
```

### ok: Areas

```json
[{"Name":"F3_Story1","Section":"S200","Kind":"floor","Corners":[{"Item1":6,"Item2":0,"Item3":3.2},{"Item1":12,"Item2":0,"Item3":3.2},{"Item1":12,"Item2":5,"Item3":3.2},{"Item1":6,"Item2":5,"Item3":3.2}]},{"Name":"F4_Story1","Section":"S200","Kind":"floor","Corners":[{"Item1":6,"Item2":5,"Item3":3.2},{"Item1":12,"Item2":5,"Item3":3.2},{"Item1":12,"Item2":10,"Item3":3.2},{"Item1":6,"Item2":10,"Item3":3.2}]}]
```

### ok: Points

```json
[{"Name":"D2","X":6,"Y":5,"Z":3.2},{"Name":"D4","X":6,"Y":0,"Z":3.2},{"Name":"D5","X":6,"Y":0,"Z":0}]
```

### ok: Restraint

```json
[false,false,false,false,false,false]
```

### ok: Selected

```json
[]
```

### ok: FrameSections

```json
["SteelCol","SteelBm","ConcCol","ConcBm","ConcCol1","ConcBm1","C500x500","B300x600","CPM-C400","CPM-B250x500","CPM-W","CPM-PIPE","CPM-ANGLE","CPM-AUTO"]
```

### ok: AreaSections

```json
["Slab1","Plank1","Drop1","S200","CPM-S180","Wall1","CPM-W200","CPM-DROP","CPM-RIB","CPM-PLATE"]
```

### ok: Materials

```json
["S355","C30/37","DefaultRebar_500","CPM-C35","CPM-S355","CPM-A416","CPM-REBAR"]
```

### ok: LoadPatterns

```json
[{"Name":"Dead","Type":"Dead","SelfWeight":1},{"Name":"Live","Type":"Live","SelfWeight":0},{"Name":"CPM-SDL","Type":"Super Dead","SelfWeight":0},{"Name":"CPM-TEMP","Type":"Temperature","SelfWeight":0},{"Name":"CPM-EQ22","Type":"Seismic","SelfWeight":0},{"Name":"CPM-EQUC","Type":"Seismic","SelfWeight":0},{"Name":"CPM-W16","Type":"Wind","SelfWeight":0},{"Name":"CPM-NOTX","Type":"Notional","SelfWeight":0},{"Name":"CPM-PTT","Type":"Other","SelfWeight":0},{"Name":"CPM-PTF","Type":"Other","SelfWeight":0},{"Name":"CPM-ASGL","Type":"Other","SelfWeight":0}]
```

### ok: LoadCases

```json
["Modal","Dead","Live","CPM-SDL","CPM-RSX","CPM-THX","CPM-NLS","CPM-BUCK","CPM-TEMP","CPM-EQ22","CPM-EQUC","CPM-W16","CPM-NOTX","CPM-LS","CPM-RSE","CPM-CNV-NL","CPM-PTT","CPM-PTF","CPM-ASGL","CPM-MOVE"]
```

### ok: Combos

```json
["CPM-ULS","CPM-TXT","CPM-CMBN","DConS99","CPM-CNV"]
```

### ok: Tables

```json
1562
```

### ok: ReadTable

```json
{"table":"Active Degrees of Freedom","Fields":["UX","UY","UZ","RX","RY","RZ"],"Rows":[["Yes","Yes","Yes","Yes","Yes","Yes"]]}
```

### ok: Select

```json
{"selected":"frame C3_Story1","read_back":true,"selection_put_back":"0 of 0 objects that were selected before"}
```

### ok: Tool get_model_context

```json
{"program":"SAP2000","file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test-0bc3b3.sdb","version":"24.0.0","units":"kN, m, C","analysis_run":false,"joints":37,"frames":{"vertical":27,"level":36,"sloping":0},"areas":{"level":11,"upright":1,"other":0},"bounds":{"x":[0,12],"y":[0,10],"z":[0,12.7],"z_levels":[0,3.2,6.4,9.6,12.7]},"frame_sections":["SteelCol","SteelBm","ConcCol","ConcBm","ConcCol1","ConcBm1","C500x500","B300x600","CPM-C400","CPM-B250x500","CPM-W","CPM-PIPE","CPM-ANGLE","CPM-AUTO"],"area_sections":["Slab1","Plank1","Drop1","S200","CPM-S180","Wall1","CPM-W200","CPM-DROP","CPM-RIB","CPM-PLATE"],"materials":["S355","C30/37","DefaultRebar_500","CPM-C35","CPM-S355","CPM-A416","CPM-REBAR"],"load_patterns":["Dead (Dead, self weight 1)","Live (Live, self weight 0)","CPM-SDL (Super Dead, self weight 0)","CPM-TEMP (Temperature, self weight 0)","CPM-EQ22 (Seismic, self weight 0)","CPM-EQUC (Seismic, self weight 0)","CPM-W16 (Wind, self weight 0)","CPM-NOTX (Notional, self weight 0)","CPM-PTT (Other, self weight 0)","CPM-PTF (Other, self weight 0)","CPM-ASGL (Other, self weight 0)"],"load_cases":["Modal","Dead","Live","CPM-SDL","CPM-RSX","CPM-THX","CPM-NLS","CPM-BUCK","CPM-TEMP","CPM-EQ22","CPM-EQUC","CPM-W16","CPM-NOTX","CPM-LS","CPM-RSE","CPM-CNV-NL","CPM-PTT","CPM-PTF","CPM-ASGL","CPM-MOVE"],"combinations":["CPM-ULS","CPM-TXT","CPM-CMBN","DConS99","CPM-CNV"],"groups":["ALL","Story1","Story2","Story3","CPM-Roof","Base","CPM-G"],"selected":{"count":0,"by_kind":{}}}
```

### ok: SAP2000 checks give no verdict without an analysis

```json
{"analysed":false,"summary":["modal: not available","displacement: not available","base reactions: not available","design ratios: not available"]}
```

### ok: SAP2000 get_model_context

```json
{"program":"SAP2000","file":"%USERPROFILE%\\AppData\\Local\\CsiProMax\\Field test\\SAP2000 2026-12-15 112942\\cpm-field-test-0bc3b3.sdb","version":"24.0.0","units":"kN, m, C","analysis_run":false,"joints":37,"frames":{"vertical":27,"level":36,"sloping":0},"areas":{"level":11,"upright":1,"other":0},"bounds":{"x":[0,12],"y":[0,10],"z":[0,12.7],"z_levels":[0,3.2,6.4,9.6,12.7]},"frame_sections":["SteelCol","SteelBm","ConcCol","ConcBm","ConcCol1","ConcBm1","C500x500","B300x600","CPM-C400","CPM-B250x500","CPM-W","CPM-PIPE","CPM-ANGLE","CPM-AUTO"],"area_sections":["Slab1","Plank1","Drop1","S200","CPM-S180","Wall1","CPM-W200","CPM-DROP","CPM-RIB","CPM-PLATE"],"materials":["S355","C30/37","DefaultRebar_500","CPM-C35","CPM-S355","CPM-A416","CPM-REBAR"],"load_patterns":["Dead (Dead, self weight 1)","Live (Live, self weight 0)","CPM-SDL (Super Dead, self weight 0)","CPM-TEMP (Temperature, self weight 0)","CPM-EQ22 (Seismic, self weight 0)","CPM-EQUC (Seismic, self weight 0)","CPM-W16 (Wind, self weight 0)","CPM-NOTX (Notional, self weight 0)","CPM-PTT (Other, self weight 0)","CPM-PTF (Other, self weight 0)","CPM-ASGL (Other, self weight 0)"],"load_cases":["Modal","Dead","Live","CPM-SDL","CPM-RSX","CPM-THX","CPM-NLS","CPM-BUCK","CPM-TEMP","CPM-EQ22","CPM-EQUC","CPM-W16","CPM-NOTX","CPM-LS","CPM-RSE","CPM-CNV-NL","CPM-PTT","CPM-PTF","CPM-ASGL","CPM-MOVE"],"combinations":["CPM-ULS","CPM-TXT","CPM-CMBN","DConS99","CPM-CNV"],"groups":["ALL","Story1","Story2","Story3","CPM-Roof","Base","CPM-G"],"selected":{"count":0,"by_kind":{}}}
```

### ok: SAP2000 query_joints

```json
{"count":37,"joints":[{"name":"D2","x":6,"y":5,"z":3.2,"support":"free"},{"name":"D4","x":6,"y":0,"z":3.2,"support":"free"},{"name":"D5","x":6,"y":0,"z":0,"support":"fixed"}]}
```

### ok: SAP2000 table names

```json
["Joint Loads - Ground Displacement (empty)","Assembled Joint Masses (empty)","Base Reactions (empty)","Element Forces - Frames (empty)","Element Joint Forces - Frames (empty)","Joint Displacements (empty)","Joint Displacements - Absolute (empty)","Joint Displacements - Generalized (empty)","Joint Displacements - Generalized - Absolute (empty)","Joint Reactions (empty)","Modal Participating Mass Ratios (empty)","Modal Periods And Frequencies (empty)","Concrete Design 1 - Column Summary Data - ACI 318-19 (empty)","Concrete Design 2 - Beam Summary Data - ACI 318-19 (empty)","Concrete Design 3 - Joint Summary Data - ACI 318-19 (empty)","Concrete Shell Design 1 - Summary Data - Eurocode 2-2004 (empty)","Steel Design 1 - Summary Data - AISC 360-16 (empty)"]
```

### not tested: SAP2000 results

```
skipped: the model has not been analysed
```

### ok: close the scratch SAP2000 window without saving

```json
the scratch SAP2000 window was closed without saving
```

