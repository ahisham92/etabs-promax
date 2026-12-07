D1-del-material: OpenFile 0 (from 00-base.EDB); materials before A992Fy50|4000Psi|A615Gr60|A416Gr270; PropMaterial.Delete(A416Gr270) 1; PropMaterial.Delete(A615Gr60) 1; after A992Fy50|4000Psi|A615Gr60|A416Gr270; File.Save 0; ExportFile(.e2k) 0 exists True
D2-del-framesec-mid: OpenFile 0 (from 00-base.EDB); frame sections 129, 1st W14X500, 2nd W14X455, last BM300x600; PropFrame.Delete(W14X455) 1; after count 129; File.Save 0; ExportFile(.e2k) 0 exists True
D3-del-framesec-last: OpenFile 0 (from 00-base.EDB); last frame section BM300x600; PropFrame.Delete(BM300x600) 0; after count 128, new last BM300x500; File.Save 0; ExportFile(.e2k) 0 exists True
D4-del-shellprop-mid: OpenFile 0 (from 00-base.EDB); shell props Slab1|Deck1|Wall1|Plank1|SLAB200; PropArea.Delete(Plank1) 0; after Slab1|Deck1|Wall1|SLAB200; File.Save 0; ExportFile(.e2k) 0 exists True
D5-del-pattern-mid: OpenFile 0 (from 00-base.EDB); patterns Dead|Live, cases Dead|Live|Modal; LoadPatterns.Delete(Dead) 1; after patterns Dead|Live, cases Dead|Live|Modal; File.Save 0; ExportFile(.e2k) 0 exists True
D6-del-case: OpenFile 0 (from 00-base.EDB); cases Dead|Live|Modal; LoadCases.Delete(Modal) 0; after Dead|Live; File.Save 0; ExportFile(.e2k) 0 exists True
D7a-add-combos: OpenFile 0 (from 00-base.EDB); combos before 0; RespCombo.Add(C1,0) 0; SetCaseList(C1, LoadCase Dead, 1.4) 0; RespCombo.Add(C2,0) 0; SetCaseList(C2, Dead 1.2) 0; SetCaseList(C2, Live 1.6) 0; after C1|C2; File.Save 0; ExportFile(.e2k) 0 exists True
D7b-del-combo: OpenFile 0 (from D7a-add-combos.EDB); combos C1|C2; RespCombo.Delete(C1) 0; after C2; File.Save 0; ExportFile(.e2k) 0 exists True

--- Batch E (2026-12-05) ---
E1a-add-materials: fresh copy of 00-base, OpenFile 0, units kN_m_C
  materials before: A992Fy50|4000Psi|A615Gr60|A416Gr270
  M1: SetMaterial(Concrete) 0, GetMPIsotropic(4000Psi) 0, SetMPIsotropic 0, GetOConcrete_1 0 (fc 27579.031558063118), SetOConcrete_1 0  EXCEPTION: Object of type 'System.Double' cannot be converted to type 'System.Int32'.
E2a-add-sections: fresh copy of 00-base, OpenFile 0, units kN_m_C
  SetRectangle(S1, 4000Psi, 0.5, 0.3) 0, SetRectangle(S2, 4000Psi, 0.6, 0.3) 0
  beam 10 section was BM300x500; FrameObj.SetSection(10, S2) 0
  Save E2a-add-sections.EDB 0, ExportFile .e2k 0
E2b-del-section: from E2a, PropFrame.Delete(S1) 0
  Save E2b-del-section.EDB 0, ExportFile .e2k 0
E3a-add-patterns: fresh copy of 00-base, OpenFile 0, units kN_m_C
  patterns before: Dead|Live; cases before: Dead|Live|Modal
  LoadPatterns.Add(P1, Other, 0, true) 0, Add(P2, Other, 0, true) 0
  PointObj.SetLoadForce(1, P2, [0,0,-10,0,0,0] kN) 0
  RespCombo.Add(CP2, 0) 0, SetCaseList(CP2, LoadCase, P2, 1) 0
  patterns: Dead|Live|P1|P2; cases: Dead|Live|Modal|P1|P2
  Save E3a-add-patterns.EDB 0, ExportFile .e2k 0
E3b-del-pattern: from E3a, LoadPatterns.Delete(P1) 1; cases now: Dead|Live|Modal|P1|P2; LoadCases.Delete(P1) 0; patterns: Dead|Live|P1|P2; cases: Dead|Live|Modal|P2
  Save E3b-del-pattern.EDB 0, ExportFile .e2k 0
E4a-add-cases: fresh copy of 00-base, OpenFile 0, units kN_m_C
  StaticLinear.SetCase(LC1) 0, SetLoads(LC1, Dead x1 + Live x1) 0
  StaticLinear.SetCase(LC2) 0, SetLoads(LC2, Dead x1 + Live x1) 0
  RespCombo.Add(CL2, 0) 0, SetCaseList(CL2, LoadCase, LC2, 1) 0
  cases: Dead|Live|Modal|LC1|LC2
  Save E4a-add-cases.EDB 0, ExportFile .e2k 0
E4b-del-case: from E4a, LoadCases.Delete(LC1) 0; cases: Dead|Live|Modal|LC2
  Save E4b-del-case.EDB 0, ExportFile .e2k 0
(redo) GetWeightAndMass params: String Name,Double& W,Double& M,Double Temp
E1a-add-materials (redo): fresh copy of 00-base, OpenFile 0
  M1: SetMaterial(Concrete) 0, SetMPIsotropic(E 24855578.060051773, U 0.2, A 9.9E-06) 0, SetOConcrete_1 (copied from 4000Psi) 0, GetWeightAndMass (W 23.563121616185445, M 2.402769605589257), SetWeightAndMass(1, W) 0
  M2: SetMaterial(Concrete) 0, SetMPIsotropic(E 24855578.060051773, U 0.2, A 9.9E-06) 0, SetOConcrete_1 (copied from 4000Psi) 0, GetWeightAndMass (W 23.563121616185445, M 2.402769605589257), SetWeightAndMass(1, W) 0
  materials: A992Fy50|4000Psi|A615Gr60|A416Gr270|M1|M2
  Save E1a-add-materials.EDB 0, ExportFile .e2k 0
E1b-del-material: from E1a, PropMaterial.Delete(M1) 0; materials: A992Fy50|4000Psi|A615Gr60|A416Gr270|M2
  Save E1b-del-material.EDB 0, ExportFile .e2k 0
E3b-del-pattern (redo): open E3a 0; cases Dead|Live|Modal|P1|P2
  LoadCases.Delete(P1) 0, then LoadPatterns.Delete(P1) 0; patterns: Dead|Live|P2; cases: Dead|Live|Modal|P2
  Save E3b-del-pattern.EDB 0, ExportFile .e2k 0

--- Batch F (2026-12-05) ---
F1a-pattern-loads-mass: fresh copy of 00-base, OpenFile 0 in 14 s, units kN_m_C
  LoadPatterns.Add(P1, Other, 0, true) 0, Add(P2, Other, 0, true) 0
  floor 1: AreaObj.SetLoadUniform(1, P2, 2, Gravity(10), true, Global) 0
  beam 10: FrameObj.SetLoadDistributed(P2, force, Gravity, rel 0..1, 5, 5) 0, SetLoadPoint(P2, force, Gravity, rel 0.5, 10) 0
  mass source was: elements True, added mass True, loads False, n 0 [] x [0]
  PropMaterial.SetMassSource_1(elements true, added mass true, loads true, Dead 1 + P2 0.5) 0
  patterns Dead|Live|P1|P2; cases Dead|Live|Modal|P1|P2
  Save F1a-pattern-loads-mass.EDB 0, ExportFile .e2k 0
F1b-del-pattern: from F1a, LoadCases.Delete(P1) 0, LoadPatterns.Delete(P1) 0; patterns Dead|Live|P2; cases Dead|Live|Modal|P2
  Save F1b-del-pattern.EDB 0, ExportFile .e2k 0
F2a-autoselect: fresh copy of 00-base, OpenFile 0 in 2 s, units kN_m_C
  SetRectangle(S1, 4000Psi, 0.5, 0.3) 0, SetRectangle(S2, 4000Psi, 0.6, 0.3) 0
  PropFrame.SetAutoSelectSteel(AUTO1, 1, [S2], S2) 1; AUTO1 in frame props: False
  Save F2a-autoselect.EDB 0, ExportFile .e2k 0
F2b-del-section: from F2a, PropFrame.Delete(S1) 0
  Save F2b-del-section.EDB 0, ExportFile .e2k 0
F3a-combo-of-combo: fresh copy of 00-base, OpenFile 0 in 2 s, units kN_m_C
  RespCombo.Add(C1) 0, SetCaseList(C1, case, Dead, 1) 0; Add(C2) 0, SetCaseList(C2, case, Live, 1) 0; Add(C3) 0, SetCaseList(C3, combo, C2, 1) 0; combos C1|C2|C3
  Save F3a-combo-of-combo.EDB 0, ExportFile .e2k 0
F3b-del-combo: from F3a, RespCombo.Delete(C1) 0; combos C2|C3
  Save F3b-del-combo.EDB 0, ExportFile .e2k 0
F4a-nonlinear-case: fresh copy of 00-base, OpenFile 0 in 2 s, units kN_m_C
  StaticLinear.SetCase(LC1) 0, SetLoads(Dead x1) 0;  StaticLinear.SetCase(LC2) 0, SetLoads(Dead x1) 0;
  StaticNonlinear.SetCase(NL1) 0, SetLoads(Dead x1) 0, SetInitialCase(NL1, "") zero initial 0
  RespCombo.Add(CN) 0, SetCaseList(CN, NL1, 1) 0, SetCaseList(CN, LC2, 1) 0; cases Dead|Live|Modal|LC1|LC2|NL1
  Save F4a-nonlinear-case.EDB 0, ExportFile .e2k 0
F4b-del-case: from F4a, LoadCases.Delete(LC1) 0; cases Dead|Live|Modal|LC2|NL1
  Save F4b-del-case.EDB 0, ExportFile .e2k 0
F5a-auto-seismic: fresh copy of 00-base, OpenFile 0 in 2 s, units kN_m_C
  LoadPatterns.Add(P1, Other, 0, true) 0, Add(EQX, Seismic(5), 0, true) 0
  GetASCE716(EQX) before set 1
  AutoSeismic.SetASCE716(EQX, dir X only [T,F,F,F,F,F], ecc 0.05, PeriodFlag 1 approx, CtType 0, UserT 0, UserZ false, R 8, Omega 3, Cd 5.5, I 1, Ss 1, S1 0.4, TL 8, SiteClass 4 (D), Fa 0, Fv 0) 1
  GetASCE716(EQX) after 1: dirs [], R 0, site 0, Fa 0, Fv 0
  patterns Dead|Live|P1|EQX; cases Dead|Live|Modal|P1|EQX
  Save F5a-auto-seismic.EDB 0, ExportFile .e2k 0
F5b-del-pattern: from F5a, LoadCases.Delete(P1) 0, LoadPatterns.Delete(P1) 0; patterns Dead|Live|EQX; cases Dead|Live|Modal|EQX
  Save F5b-del-pattern.EDB 0, ExportFile .e2k 0
F5a-auto-seismic (redo): SetASCE716 returned 1 for every try; SetASCE716_1(EQX, nDir 6 items [T,F,F,F,F,F], ecc 0.05, PeriodFlag 1, CtType 0, UserT 0, UserZ false, 0, 0, R 8, Omega 3, Cd 5.5, I 1, Ss 1, S1 0.4, TL 8, SiteClass 4 (D), Fa 1, Fv 1) returned 0. GetASCE716 then gives 7 dir flags [F,T,F,F,F,F,F] (index 1 = X), R 8, Ss 1, S1 0.4, site 4, Fa 1.1, Fv 1.9 (ETABS computed Fa/Fv itself).
  Save F5a-auto-seismic.EDB 0, ExportFile .e2k 0
F5b-del-pattern (redo): from F5a, LoadCases.Delete(P1) 0, LoadPatterns.Delete(P1) 0; patterns Dead|Live|EQX; cases Dead|Live|Modal|EQX
  Save F5b-del-pattern.EDB 0, ExportFile .e2k 0
F2a-autoselect (retry by table): open F2a 0 (S1, S2 already in it; SetAutoSelectSteel(AUTO1,[S2]) had returned 1, and a steel control list with W14X455 returned 0)
  table row [AUTO1,Concrete,No,,S2,S2,,]: Set 0, Apply 0 (fatal 0, errors 0, warnings 0) Import Control for Errors:  Abort import after 20 errors | Number of errors:  0 | Frame Section Property Definitions - Auto Select List Table:  179 of 179 records successfully read; AUTO1 exists: True
  Save F2a-autoselect.EDB 0, ExportFile .e2k 0
F2b-del-section (redo): from F2a, PropFrame.Delete(S1) 0; AUTO1 exists: True
  Save F2b-del-section.EDB 0, ExportFile .e2k 0
--- Batch G (2026-12-05, PC operator): each a-file is a fresh copy of 00-base.EDB; each b-file is its a-file with one delete. ETABS 23.2 API, units kN_m_C. ExportFile type 1 = .e2k.
G1a-loadset: fresh copy of 00-base.EDB, OpenFile 0, units kN_m_C
  LoadPatterns.Add(P1, Other 8, 0, true) 0, Add(P2, Other 8, 0, true) 0
  table 'Shell Uniform Load Sets' fields [Name,LoadPattern,LoadValue,GUID] add [LS1, P2, 2]: rows before 0; Set 0, Apply 0 (fatal 0, errors 0, warnings 0) Import Control for Errors:  Abort import after 20 errors | Import Control for Warnings:  Abort import after 200 warnings | Number of errors:  0 | Number of warnings:  0 | Shell Uniform Load Sets Table:  1 of 1 records successfully read
    rows: [Name,Load Pattern,Load Value,GUID] [LS1,P2,1.9999999999999998,194ad4a6-f936-46e9-ac59-24059965f8bb]
  floor area unique 1 = F1 @ Story2; table 'Area Load Assignments - Uniform Load Sets' fields [Story,Label,UniqueName,LoadSet] add: rows before 0; no field Story; no field Label; Set 0, Apply 0 (fatal 0, errors 0, warnings 0) Import Control for Errors:  Abort import after 20 errors | Import Control for Warnings:  Abort import after 200 warnings | Number of errors:  0 | Number of warnings:  0 | Area Load Assignments - Uniform Load Sets Table:  1 of 1 records successfully read
    rows: [1,LS1]
  patterns Dead|Live|P1|P2; cases Dead|Live|Modal|P1|P2
  File.Save G1a-loadset.EDB 0, ExportFile .e2k 0 exists True
G1b-del-pattern: fresh copy of G1a-loadset.EDB, OpenFile 0, units kN_m_C
  LoadCases.Delete(P1) 0, LoadPatterns.Delete(P1) 0
  Shell Uniform Load Sets rows: [LS1,P2,1.9999999999999998,194ad4a6-f936-46e9-ac59-24059965f8bb]
  patterns Dead|Live|P2; cases Dead|Live|Modal|P2
  File.Save G1b-del-pattern.EDB 0, ExportFile .e2k 0 exists True
G2a-autowind: fresh copy of 00-base.EDB, OpenFile 0, units kN_m_C
  LoadPatterns.Add(P1, Other 8, 0, true) 0, Add(WX, Wind 6, 0, true) 0
  table 'Load Pattern Definitions - Auto Wind - ASCE 7-16' add Name-only row (ETABS defaults): rows before 0; Set 0, Apply 0 (fatal 0, errors 0, warnings 0) Import Control for Errors:  Abort import after 20 errors | Import Control for Warnings:  Abort import after 200 warnings | Number of errors:  0 | Number of warnings:  0 | Load Pattern Definitions - Auto Wind - ASCE 7-16 Table:  1 of 1 records successfully read
    rows: [Name,Is Auto Load,Exposure Source,Top Story,Bottom Story,Include Parapet,Parapet Height,User Cp?,User Cpw,User Cpl,ASCE Case,e1 Ratio,e2 Ratio,Wind Speed,Exposure Type,Ground Elev Factor,kzt,Gust Factor,Kd,Solid Ratio,Exposure Set,Width Type,Direction Angle,Story,Diaphragm,Width,Depth,X,Y] [WX,No,Diaphragms,Story2,Base,No,,No,,,1,0.15,0.15,85,C,1,1,0.85,0.85,,,,,,,,,,]
  patterns Dead|Live|P1|WX; cases Dead|Live|Modal|P1|WX
  File.Save G2a-autowind.EDB 0, ExportFile .e2k 0 exists True
G2b-del-pattern: fresh copy of G2a-autowind.EDB, OpenFile 0, units kN_m_C
  LoadCases.Delete(P1) 0, LoadPatterns.Delete(P1) 0
  WX rows after: [Name,Is Auto Load,Exposure Source,Top Story,Bottom Story,Include Parapet,Parapet Height,User Cp?,User Cpw,User Cpl,ASCE Case,e1 Ratio,e2 Ratio,Wind Speed,Exposure Type,Ground Elev Factor,kzt,Gust Factor,Kd,Solid Ratio,Exposure Set,Width Type,Direction Angle,Story,Diaphragm,Width,Depth,X,Y] [WX,No,Diaphragms,Story2,Base,No,,No,,,1,0.15,0.15,85,C,1,1,0.85,0.85,,,,,,,,,,]
  patterns Dead|Live|WX; cases Dead|Live|Modal|WX
  File.Save G2b-del-pattern.EDB 0, ExportFile .e2k 0 exists True
G3a-userloads: fresh copy of 00-base.EDB, OpenFile 0, units kN_m_C
  LoadPatterns.Add(P1, Other 8, 0, true) 0, Add(EQU, Seismic 5, 0, true) 0
  00-base has diaphragm D1 defined but assigned to no area (Area Assignments - Diaphragms: 1,None; joints From Shell Object); used Story2 (top) with D1
  table 'Load Pattern Definitions - Auto Seismic - User Loads' add [EQU, 1 set, Story2, D1, Fx 100]: rows before 0; Set 0, Apply 0 (fatal 0, errors 0, warnings 0) Import Control for Errors:  Abort import after 20 errors | Import Control for Warnings:  Abort import after 200 warnings | Number of errors:  0 | Number of warnings:  0 | Load Pattern Definitions - Auto Seismic - User Loads Table:  1 of 1 records successfully read
    rows: [Name,Number Load Sets,Load Set Number,Load at CM?,Eccentricity Ratio,Story,Diaphragm,Fx,Fy,Mz,X,Y] [EQU,1,1,Yes,0.05,Story2,D1,100,0,0,,]
  patterns Dead|Live|P1|EQU; cases Dead|Live|Modal|P1|EQU
  File.Save G3a-userloads.EDB 0, ExportFile .e2k 0 exists True
G3b-del-pattern: fresh copy of G3a-userloads.EDB, OpenFile 0, units kN_m_C
  LoadCases.Delete(P1) 0, LoadPatterns.Delete(P1) 0
  EQU rows after: [Name,Number Load Sets,Load Set Number,Load at CM?,Eccentricity Ratio,Story,Diaphragm,Fx,Fy,Mz,X,Y] [EQU,1,1,Yes,0.05,Story2,D1,100,0,0,,]
  patterns Dead|Live|EQU; cases Dead|Live|Modal|EQU
  File.Save G3b-del-pattern.EDB 0, ExportFile .e2k 0 exists True
G4a-staged: fresh copy of 00-base.EDB, OpenFile 0, units kN_m_C
  StaticLinear.SetCase(LC1) 0, SetLoads(LC1, Load Dead x1) 0; StaticLinear.SetCase(LC2) 0, SetLoads(LC2, Load Dead x1) 0
  StaticNonlinearStaged.SetCase(SC1) 0, SetStageDefinitions_2(SC1, 1 stage, duration 0, output true) 0, SetStageData_2(SC1, stage 1, 1 op: Operation 1 Add structure, Group All, age 0) 0
  staged table rows: [Name,Mass Source,Initial Condition,Nonlinear Case,Stage,Stage Name,Duration,Output?,Comments,Operation,Object Type,Object Name,Age at Add,Item Type,Item Name,Load SF,Trans Accel SF,Rot Accel SF,Geometric Nonlinearity,Results Type,Min Instantaneous,Min Time Dependent,Solution Scheme,Max Total Steps,Max Null Steps,Event Tolerance,Max Events,Max CS Iterations,Max NR Iterations,Iteration Tolerance,Line Search?,Max Searches,Search Tolerance,Search Factor,Stop Analysis?,Min Event Step Size,Max Null Events per Step,Use Correction Step?,Materials Time Dep?,Cracked Option,Cracked Age,Convergence Check Type,Displ Tolerance,Max Iterations,Design Type,User Design Type,GUID,Notes] [SC1,Previous,Nonlinear Case,None,1,,0,Yes,,Add Structure,Group,All,0,,,,,,None,End Final Stage,,,Iterative Events,200,50,0.01,24,10,40,0.0001,,,,,,,,,No,,,,,,Program Determined,,dcea8340-5424-4e34-80de-b00fb4eb4f56,]
  patterns Dead|Live; cases Dead|Live|Modal|LC1|LC2|SC1
  File.Save G4a-staged.EDB 0, ExportFile .e2k 0 exists True
G4b-del-case: fresh copy of G4a-staged.EDB, OpenFile 0, units kN_m_C
  LoadCases.Delete(LC1) 0
  patterns Dead|Live; cases Dead|Live|Modal|LC2|SC1
  File.Save G4b-del-case.EDB 0, ExportFile .e2k 0 exists True
G5a-nl-chain: fresh copy of 00-base.EDB, OpenFile 0, units kN_m_C
  StaticLinear.SetCase(LC1) 0, SetLoads(LC1, Load Dead x1) 0
  StaticNonlinear.SetCase(NL1) 0, SetLoads(NL1, Load Dead x1) 0, SetInitialCase(NL1, "") 0
  StaticNonlinear.SetCase(NL2) 0, SetLoads(NL2, Load Dead x1) 0, SetInitialCase(NL2, "NL1") 0
  nonlinear static rows: [Name,Mass Source,Initial Condition,Nonlinear Case,Load Type,Load Name,Load SF,Trans Accel SF,Rot Accel SF,Modal Case,Geometric Nonlinearity,Load App Type,Control Displ,Displ Translational,Displ Rotational,Monitor Type,DOF,Unique Point,Generalized Displ,Time Step,Mass Damping,Alpha,Results Type,Min States,Max States,Positive Only,Solution Scheme,Max Total Steps,Max Null Steps,Event Tolerance,Max Events,Max CS Iterations,Max NR Iterations,Iteration Tolerance,Line Search?,Max Searches,Search Tolerance,Search Factor,Stop Analysis?,Min Event Step Size,Max Null Events per Step,Use Correction Step?,Cracked Option,Long Term Option,Age at Loading,Cracked Age,Creep Coefficient,Shrinkage Strain,Convergence Check Type,Displ Tolerance,Max Iterations,Design Type,User Design Type,GUID,Notes] [NL1,Previous,Nonlinear Case,None,Load,Dead,1,,,Modal,None,Full,,,,DOF/Joint,U1,,,,,,Final State,,,,Iterative Events,200,50,0.01,24,10,40,0.0001,,,,,,,,,,,,,,,,,,Program Determined,,8cb4b714-6649-400a-b495-2641a0700eb9,] / [NL2,Previous,Nonlinear Case,NL1,Load,Dead,1,,,Modal,None,Full,,,,DOF/Joint,U1,,,,,,Final State,,,,Iterative Events,200,50,0.01,24,10,40,0.0001,,,,,,,,,,,,,,,,,,Program Determined,,e65beb89-6f29-497b-abf8-e1a64c83f2e3,]
  patterns Dead|Live; cases Dead|Live|Modal|LC1|NL1|NL2
  File.Save G5a-nl-chain.EDB 0, ExportFile .e2k 0 exists True
G5b-del-case: fresh copy of G5a-nl-chain.EDB, OpenFile 0, units kN_m_C
  LoadCases.Delete(LC1) 0; NL2 initial case after: "NL1"
  patterns Dead|Live; cases Dead|Live|Modal|NL1|NL2
  File.Save G5b-del-case.EDB 0, ExportFile .e2k 0 exists True
