--- Request 12 (2026-12-05, PC operator), ETABS 23.2 API, units kN_m_C.
H00-pattern-ptf: fresh copy of R00-resave-unchanged.EDB, OpenFile 0 (7 s), units kN_m_C
  eLoadPatternType has PrestressTransfer=59 and Prestress=34, and no separate 'Prestress Final'; used Prestress (34). LoadPatterns.Add(CPM-PTF, 34, 0, true) 0; GetLoadType 0 -> 34 (Prestress); its case CPM-PTF GetTypeOAPI_1 0 -> type LinearStatic, subtype 0
  File.Save H00-pattern-ptf.EDB 0; .$et True
H01-case-hyperstatic: fresh copy of H00-pattern-ptf.EDB, OpenFile 0 (6 s), units kN_m_C
  LoadCases.HyperStatic.SetCase(CPM-PTF-HP) 0, SetBaseCase(CPM-PTF-HP, CPM-PTF) 0; GetBaseCase 0 -> CPM-PTF
  'Load Case Definitions - Hyperstatic': Name,Base Case,Support Type,Relative SF,Restraint Type,User Point 1,User Point 2,User Point 3,Design Type,User Design Type,GUID,Notes // CPM-PTF-HP,CPM-PTF,Springs,1,,,,,Program Determined,,71a09ba7-984c-47b9-986b-9bd9a8775622, // 
  File.Save H01-case-hyperstatic.EDB 0; .$et True
N00-combo: fresh copy of R00-resave-unchanged.EDB, OpenFile 0 (6 s), units kN_m_C
  RespCombo.Add(CPM-CNV, 0 Linear Add) 0, SetCaseList(CPM-CNV, LoadCase, Dead, 1.2) 0, SetCaseList(CPM-CNV, LoadCase, Live, 1.6) 0
  'Load Combination Definitions' CPM-CNV: [Name,Type,Is Auto,Load Name,Mode,SF,GUID,Notes] [CPM-CNV,Linear Add,No,Dead,,1.2,deec9964-45b8-4885-af44-b11e561cde07,] / [CPM-CNV,,,Live,,1.6,,]
  File.Save N00-combo.EDB 0; .$et True
N01-combo-converted: fresh copy of N00-combo.EDB, OpenFile 0 (6 s), units kN_m_C
  Window: Define > Load Combinations, selected CPM-CNV, clicked Convert Combos to Nonlinear Cases (clicked twice and pressed space once: ETABS showed no form or message, so I could not see which press did it), then OK. Result: one new case CPM-CNV-NL (no duplicates).
  StaticNonlinear.GetLoadApplication(CPM-CNV-NL) 0: LoadControl 1, DispType 0, Displ 0, Monitor 1, DOF 1, PointName '', GDispl ''
  'Load Case Definitions - Nonlinear Static' CPM-CNV-NL: [Name,Mass Source,Initial Condition,Nonlinear Case,Load Type,Load Name,Load SF,Trans Accel SF,Rot Accel SF,Modal Case,Geometric Nonlinearity,Load App Type,Control Displ,Displ Translational,Displ Rotational,Monitor Type,DOF,Unique Point,Generalized Displ,Time Step,Mass Damping,Alpha,Results Type,Min States,Max States,Positive Only,Solution Scheme,Max Total Steps,Max Null Steps,Event Tolerance,Max Events,Max CS Iterations,Max NR Iterations,Iteration Tolerance,Line Search?,Max Searches,Search Tolerance,Search Factor,Stop Analysis?,Min Event Step Size,Max Null Events per Step,Use Correction Step?,Cracked Option,Long Term Option,Age at Loading,Cracked Age,Creep Coefficient,Shrinkage Strain,Convergence Check Type,Displ Tolerance,Max Iterations,Design Type,User Design Type,GUID,Notes] [CPM-CNV-NL,Previous,Unstressed,,Load,Dead,1.2,,,,P-Delta,Full,,,,DOF/Joint,U1,,,,,,Final State,,,,Iterative Events,200,50,0.01,24,10,40,0.0001,,,,,,,,,,,,,,,,,,Program Determined,,4c8c68ed-4e85-4a63-be9d-951f5a1c93d2,] / [CPM-CNV-NL,,,,Load,Live,1.6,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,]
  'Load Combination Definitions' CPM-CNV after: [Name,Type,Is Auto,Load Name,Mode,SF,GUID,Notes] [CPM-CNV,Linear Add,No,CPM-CNV-NL,,1,deec9964-45b8-4885-af44-b11e561cde07,]
  File.Save N01-combo-converted.EDB 0; .$et True
