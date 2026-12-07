1 beam 31 uniform: FrameObj.SetLoadDistributed(31, Dead, force 1, gravity 10, 0-1 relative, 3.7, 3.7, Global, relative, replace) ret 0
2 beam 32 trapezoidal: FrameObj.SetLoadDistributed(32, Dead, force, gravity, 0.2-0.8 relative, 2.1 to 4.3, Global, relative, replace) ret 0
3 floor 1 uniform: AreaObj.SetLoadUniform(1, Live, 1.9, gravity 6, replace, Global) ret 0
4 floor 1 non-uniform: 'Area Load Assignments - Non-uniform' Set 0, rows added 1; Apply 0 (fatal 0, errors 0, warnings 0)  (A 0.3, B 0.4, C 0, D 1.1, Gravity, Zero Negative Values)
5 floor 1 diaphragm: AreaObj.SetDiaphragm(1, D1) ret 0
6 opening: AreaObj.AddByCoord((2,2)-(4,4) z6, prop None) ret 0 -> '2'; SetOpening(true) ret 0; SetDiaphragm(2, D1) ret 0
7 beam 33 end offsets: FrameObj.SetEndLengthOffset(33, AutoOffset false, I 0.31, J 0.47, rigid 0.5) ret 0
8 material CUSER: PropMaterial.SetMaterial(CUSER, Concrete 2) ret 0
  'Material Properties - Concrete Data' Set 0, rows edited 1; 'Material Properties - User Stress-Strain Curves' Set 0, rows added 3; Apply 0 (fatal 0, errors 0, warnings 0)  (points (-0.003,-30000,-E) (0,0,A) (0.0002,2500,E) kN/m2)
9 patterns: LoadPatterns.Add EQEC8 Quake ret 0, WEC1 Wind ret 0, EQA710 Quake ret 0, WA710 Wind ret 0
  EC8 seismic: 'Load Pattern Definitions - Auto Seismic - Eurocode8 2004' Set 0, rows added 1; Apply 0 (fatal 0, errors 0, warnings 0)
  EC1 wind: 'Load Pattern Definitions - Auto Wind - Eurocode1 2005' Set 0, rows added 1; Apply 0 (fatal 0, errors 0, warnings 0)
  ASCE 7-10 seismic, user Fa 1.3 Fv 1.9: 'Load Pattern Definitions - Auto Seismic - ASCE 7-10' Set 0, rows added 1; Apply 0 (fatal 0, errors 0, warnings 0)
  ASCE 7-10 wind: 'Load Pattern Definitions - Auto Wind - ASCE 7-10' Set 0, rows added 1; Apply 0 (fatal 0, errors 0, warnings 0)
10 SAPFire: 'Analysis Options - SAPFire Options' Set 0, rows edited 1 (SolverOpt Multithreaded, AnalysisPro Separate Process, NumAThreads 4, NumParallel 2); Apply 0 (fatal 0, errors 0, warnings 0)
11 cracking: 'Analysis Options - Cracking Analysis Options' Set 0, rows edited 1 (MinTenRat 0.003, MinCompRat 0.001); Apply 0 (fatal 0, errors 0, warnings 0)
12 tolerance: 'Preferences - Tolerance' Set 0, rows edited 1 (MaxInclVertCol 2, MaxInclHorzBmFlr 25); Apply 0 (fatal 0, errors 0, warnings 0)
13 graphics: 'Preferences - Graphics' Set 0, rows edited 1 (MaxFontSize 10); Apply 0 (fatal 0, errors 0, warnings 0)
14 misc: 'Miscellaneous Options' Set 0, rows edited 1 (Crosshairs Yes, AniSound No); Apply 0 (fatal 0, errors 0, warnings 0)
15 display colour: 'Options - Colors - Display' Set 0, rows edited 1 (Screen ColorBeams Red); Apply 0 (fatal 0, errors 0, warnings 0)
16 P-delta: 'P-Delta Option Definition' Set 0, rows edited 1, rows added 1 (AutoMethod Non-iterative Based on Mass); Apply 0 (fatal 0, errors 0, warnings 0)
17 staged case SC1 (2 stages, results End Each Stage): 'Load Case Definitions - Nonlinear Staged Construction' Set 0, rows added 4; Apply 0 (fatal 0, errors 0, warnings 0)
File.Save(tables-a.EDB) ret 0
