F01-func-rs-user: fresh copy of R00, OpenFile 0 in 15 s, kN_m_C
  'Functions - Response Spectrum - User Defined' rows before 2; no field DampRatio; Set 0, Apply 0 (fatal 0, errors 0, warnings 0) Functions - Response Spectrum - User Defined Table:  6 of 6 records successfully read
  'Functions - Response Spectrum - User Defined' rows of CPM-URS: [Name,Period,Value,Damping Ratio,GUID] [CPM-URS,0,0.3,0.05,1e73d73c-a4fd-4d9e-a13b-5e41b23ee7c2] / [CPM-URS,0.5,0.75,,] / [CPM-URS,1,0.4,,] / [CPM-URS,3,0.1,,]
  File.Save 0; .$et True
F02-func-th-user: fresh copy of R00, OpenFile 0 in 13 s, kN_m_C
  'Functions - Time History - User Defined' rows before 5; Set 0, Apply 0 (fatal 0, errors 0, warnings 0) Functions - Time History - User Defined Table:  10 of 10 records successfully read
  'Functions - Time History - User Defined' rows of CPM-UTH: [Name,Time,Value,GUID] [CPM-UTH,0,0,35ec3cf6-b010-495b-b02f-4d18e26f429c] / [CPM-UTH,0.25,0.2,] / [CPM-UTH,0.5,0,] / [CPM-UTH,0.75,-0.2,] / [CPM-UTH,1,0,]
  File.Save 0; .$et True
F03-func-rs-asce716: fresh copy of R00, OpenFile 0 in 13 s, kN_m_C
  (SDS/SD1 are read-only in this table, so not given; no Ss/S1-from field exists) 'Functions - Response Spectrum - ASCE7-16' rows before 0; no field SiteClass; no field DampRatio; Set 0, Apply 0 (fatal 0, errors 0, warnings 0) Functions - Response Spectrum - ASCE7-16 Table:  1 of 1 records successfully read
  'Functions - Response Spectrum - ASCE7-16' rows of CPM-ERS-ASCE716: [Name,Ss,S1,TL,Site Class,Fa,Fv,Damping Ratio,GUID] [CPM-ERS-ASCE716,2.29,0.869,8,C,1.2,1.4,0.05,d94b3e1b-c181-43fe-b4f9-f561289045d2]
  File.Save 0; .$et True
F04-func-rs-ubc97: fresh copy of R00, OpenFile 0 in 14 s, kN_m_C
  'Functions - Response Spectrum - UBC 97' rows before 0; no field DampRatio; Set 0, Apply 0 (fatal 0, errors 0, warnings 0) Functions - Response Spectrum - UBC 97 Table:  1 of 1 records successfully read
  'Functions - Response Spectrum - UBC 97' rows of CPM-ERS-UBC97: [Name,Ca,Cv,Damping Ratio,GUID] [CPM-ERS-UBC97,0.4,0.4,0.05,9906cb5b-0917-46b6-8cb5-aac11bae362a]
  File.Save 0; .$et True
F03b-func-rs-asce716-siteB: fresh copy of R00, OpenFile 0 in 13 s, kN_m_C
  (same as F03 but Site Class B given by its real field name; Fa/Fv left for ETABS) 'Functions - Response Spectrum - ASCE7-16' rows before 0; Set 0, Apply 0 (fatal 0, errors 0, warnings 0) Functions - Response Spectrum - ASCE7-16 Table:  1 of 1 records successfully read
  'Functions - Response Spectrum - ASCE7-16' rows of CPM-ERS-ASCE716: [Name,Ss,S1,TL,Site Class,Fa,Fv,Damping Ratio,GUID] [CPM-ERS-ASCE716,2.29,0.869,8,B,0.9,0.8,0.05,b4cc90de-e073-4ac0-887b-878ecdcdae00]
  File.Save 0; .$et True
F05-func-th-sine: fresh copy of R00, OpenFile 0 in 13 s, kN_m_C
  'Functions - Time History - Sine' rows before 0; Set 0, Apply 0 (fatal 0, errors 1, warnings 0) Functions - Time History - Sine Table:  0 of 1 records successfully read
  'Functions - Time History - Sine' rows of CPM-ETH-SINE: [Name,Period,Steps Per Cycle,Number Cycles,Amplitude,GUID] 
  File.Save 0; .$et True
F05-func-th-sine REDONE on the same file: ETABS refuses Steps Per Cycle 4 ('Value cannot be less than 8; record skipped'), so Steps Per Cycle 16 (Period 1, Number Cycles 2, Amplitude 1). Table now: CPM-ETH-SINE,1,16,2,1. File.Save 0
F06-func-th-ramp: fresh copy of R00, OpenFile 0 in 5 s, kN_m_C
  'Functions - Time History - Ramp' rows before 0; Set 0, Apply 0 (fatal 0, errors 0, warnings 0) Functions - Time History - Ramp Table:  1 of 1 records successfully read
  'Functions - Time History - Ramp' rows of CPM-ETH-RAMP: [Name,Ramp Time,Amplitude,Maximum Time,GUID] [CPM-ETH-RAMP,1,1,20,6a16a1e7-9dd1-4bc0-8e62-b417b8bf5c5b]
  File.Save 0; .$et True
F07-func-th-tri: fresh copy of R00, OpenFile 0 in 6 s, kN_m_C
  'Functions - Time History - Triangular' rows before 0; Set 0, Apply 0 (fatal 0, errors 0, warnings 0) Functions - Time History - Triangular Table:  1 of 1 records successfully read
  'Functions - Time History - Triangular' rows of CPM-ETH-TRI: [Name,Period,Number Cycles,Amplitude,GUID] [CPM-ETH-TRI,1,2,1,2445e6ee-a0a2-46ba-a229-de4a5c605453]
  File.Save 0; .$et True
F08-func-th-periodic: fresh copy of R00, OpenFile 0 in 6 s, kN_m_C
  'Functions - Time History - User Periodic' rows before 0; Set 0, Apply 0 (fatal 0, errors 0, warnings 0) Functions - Time History - User Periodic Table:  3 of 3 records successfully read
  'Functions - Time History - User Periodic' rows of CPM-ETH-PER: [Name,Time,Value,Number Cycles,GUID] [CPM-ETH-PER,0,0,3,2aee20e7-a75e-4be1-804b-062d252aa544] / [CPM-ETH-PER,0.5,1,,] / [CPM-ETH-PER,1,0,,]
  File.Save 0; .$et True
C01-case-nls-pdelta: fresh copy of R00, OpenFile 0 in 6 s, kN_m_C
  StaticNonlinear.SetCase(CPM-NLS) 0, SetLoads(Dead 1.2, Live 0.5) 0, SetGeometricNonlinearity(1) 0
  'Load Case Definitions - Nonlinear Static' rows of CPM-NLS: [Name,Mass Source,Initial Condition,Nonlinear Case,Load Type,Load Name,Load SF,Trans Accel SF,Rot Accel SF,Modal Case,Geometric Nonlinearity,Load App Type,Control Displ,Displ Translational,Displ Rotational,Monitor Type,DOF,Unique Point,Generalized Displ,Time Step,Mass Damping,Alpha,Results Type,Min States,Max States,Positive Only,Solution Scheme,Max Total Steps,Max Null Steps,Event Tolerance,Max Events,Max CS Iterations,Max NR Iterations,Iteration Tolerance,Line Search?,Max Searches,Search Tolerance,Search Factor,Stop Analysis?,Min Event Step Size,Max Null Events per Step,Use Correction Step?,Cracked Option,Long Term Option,Age at Loading,Cracked Age,Creep Coefficient,Shrinkage Strain,Convergence Check Type,Displ Tolerance,Max Iterations,Design Type,User Design Type,GUID,Notes] [CPM-NLS,Previous,Nonlinear Case,None,Load,Dead,1.2,,,Modal,P-Delta,Full,,,,DOF/Joint,U1,,,,,,Final State,,,,Iterative Events,200,50,0.01,24,10,40,0.0001,,,,,,,,,,,,,,,,,,Program Determined,,777ded5c-d564-4616-aace-66f92b5cf3d1,] / [CPM-NLS,,,,Load,Live,0.5,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,]
  File.Save 0; .$et True
C02-case-buckling: fresh copy of R00, OpenFile 0 in 6 s, kN_m_C
  (cCaseBuckling has no methods in ETABS 23.2, so table route; LoadType text 'Load' copied from the Linear Static table) 'Load Case Definitions - Buckling' rows before 0; Set 0, Apply 0 (fatal 0, errors 0, warnings 0) Load Case Definitions - Buckling Table:  1 of 1 records successfully read
  'Load Case Definitions - Buckling' rows of CPM-BUCK: [Name,Stiffness Type,Nonlinear Case,Load Type,Load Name,Load SF,Trans Accel SF,Rot Accel SF,Number Modes,Eigen Tolerance,Design Type,User Design Type,GUID,Notes] [CPM-BUCK,P-Delta,,Load,Dead,1,,,3,1E-09,Program Determined,,a5e43538-cf7c-4fba-a08c-54e7a60382db,]
  File.Save 0; .$et True
C03-case-rs: fresh copy of F01-func-rs-user, OpenFile 0 in 5 s, kN_m_C
  ResponseSpectrum.SetCase(CPM-RSX) 0, SetLoads(U1, CPM-URS, 9.80665, Global, 0) 0, SetModalCase(Modal) 0, SetEccentricity(0.05) 0; no SetDampConstant/SetModalComb/SetDirComb in 23.2 (ModalCombo/DirCombo left as ETABS sets them)
  damping before: 'Load Case Definitions - Damping - Modal' rows of CPM-RSX: [Name,Consider Max Freq?,Max Frequency,Damping Type,Constant Damping,Interpolated By,Interpolated Time Value,Interpolated Damping,Proportional By,Mass Coefficient,Stiffness Coefficient,Proportional Time Value 1,Proportional Damping 1,Proportional Time Value 2,Proportional Damping 2,Mode For Ratio,Overwrite Mode,Overwrite Damping] [CPM-RSX,,,Constant,0.05,,,,,,,,,,,,,]
  set ConstDamp 0.05: 'Load Case Definitions - Damping - Modal' rows before 1; Set 0, Apply 0 (fatal 0, errors 0, warnings 0) Load Case Definitions - Damping - Modal Table:  1 of 1 records successfully read
  'Load Case Definitions - Response Spectrum' rows of CPM-RSX: [Name,Load Name,Function,Trans Accel SF,Rot Accel SF,Angle,Modal Case,Modal Combo Method,Rigid Response?,f1,f2,Rigid Combo,td,Directional Combo Type,Absolute SF,Eccentricity Ratio,Story Overwrite,Diaphragm Overwrite,Eccentricity OverWrite,Design Type,User Design Type,GUID,Notes] [CPM-RSX,U1,CPM-URS,9.80665,,0,Modal,CQC,No,,,,,SRSS,,0.05,,,,Program Determined,,714914a6-a5f6-451a-b966-46bd26fdf66f,]
  'Load Case Definitions - Damping - Modal' rows of CPM-RSX: [Name,Consider Max Freq?,Max Frequency,Damping Type,Constant Damping,Interpolated By,Interpolated Time Value,Interpolated Damping,Proportional By,Mass Coefficient,Stiffness Coefficient,Proportional Time Value 1,Proportional Damping 1,Proportional Time Value 2,Proportional Damping 2,Mode For Ratio,Overwrite Mode,Overwrite Damping] [CPM-RSX,,,Constant,0.05,,,,,,,,,,,,,]
  File.Save 0; .$et True
C04-case-modal-th: fresh copy of F02-func-th-user, OpenFile 0 in 5 s, kN_m_C
  ModHistLinear.SetCase(CPM-THX) 0, SetLoads(Accel U1 CPM-UTH 9.80665 Tf 1 At 0 Global 0) 0; no SetModalCase/SetTimeStep/SetDampConstant in 23.2, so table edit of the case row
  before: 'Load Case Definitions - Time History - Linear Modal' rows of CPM-THX: [Name,Load Type,Load Name,Function,Load SF,Trans Accel SF,Rot Accel SF,Time Factor,Arrival Time,Angle,Modal Case,Motion Type,Number Steps,Step Size,Design Type,User Design Type,GUID,Notes] [CPM-THX,Accel,U1,CPM-UTH,,9.80665,,1,0,0,Modal,Transient,100,0.1,Program Determined,,f69d66bb-a88d-4921-a322-8a093611cc5f,]
  set ModalCase Modal, NumSteps 100, StepSize 0.02: 'Load Case Definitions - Time History - Linear Modal' rows before 1; Set 0, Apply 0 (fatal 0, errors 0, warnings 0) Load Case Definitions - Time History - Linear Modal Table:  1 of 1 records successfully read
  damping before: 'Load Case Definitions - Damping - Modal' rows of CPM-THX: [Name,Consider Max Freq?,Max Frequency,Damping Type,Constant Damping,Interpolated By,Interpolated Time Value,Interpolated Damping,Proportional By,Mass Coefficient,Stiffness Coefficient,Proportional Time Value 1,Proportional Damping 1,Proportional Time Value 2,Proportional Damping 2,Mode For Ratio,Overwrite Mode,Overwrite Damping] [CPM-THX,,,Constant,0.05,,,,,,,,,,,,,]
  set ConstDamp 0.05: 'Load Case Definitions - Damping - Modal' rows before 1; Set 0, Apply 0 (fatal 0, errors 0, warnings 0) Load Case Definitions - Damping - Modal Table:  1 of 1 records successfully read
  'Load Case Definitions - Time History - Linear Modal' rows of CPM-THX: [Name,Load Type,Load Name,Function,Load SF,Trans Accel SF,Rot Accel SF,Time Factor,Arrival Time,Angle,Modal Case,Motion Type,Number Steps,Step Size,Design Type,User Design Type,GUID,Notes] [CPM-THX,Accel,U1,CPM-UTH,,9.80665,,1,0,0,Modal,Transient,100,0.02,Program Determined,,f69d66bb-a88d-4921-a322-8a093611cc5f,]
  'Load Case Definitions - Damping - Modal' rows of CPM-THX: [Name,Consider Max Freq?,Max Frequency,Damping Type,Constant Damping,Interpolated By,Interpolated Time Value,Interpolated Damping,Proportional By,Mass Coefficient,Stiffness Coefficient,Proportional Time Value 1,Proportional Damping 1,Proportional Time Value 2,Proportional Damping 2,Mode For Ratio,Overwrite Mode,Overwrite Damping] [CPM-THX,,,Constant,0.05,,,,,,,,,,,,,]
  File.Save 0; .$et True
C05-case-nls-nopdelta: fresh copy of R00, OpenFile 0, kN_m_C
  StaticNonlinear.SetCase(CPM-NLS2) 0, SetLoads(Dead 1) 0, SetGeometricNonlinearity(0) 0
  'Load Case Definitions - Nonlinear Static' rows of CPM-NLS2: [CPM-NLS2,Previous,Nonlinear Case,None,Load,Dead,1,,,Modal,None,Full,,,,DOF/Joint,U1,,,,,,Final State,,,,Iterative Events,200,50,0.01,24,10,40,0.0001,,,,,,,,,,,,,,,,,,Program Determined,,3acc46e9-5d2d-49d1-b537-bdf17e76517a,]
  File.Save 0; .$et True
C06-all: fresh copy of R00, every change in order F01,F02,F03b,F04,F05 (16 steps),F06,F07,F08,C01,C02,C03,C04,C05 applied by the same calls as the single files (all 13 ran; the 90 s limit stopped the call just before File.Save, so File.Save done in the next call). CPM rows read back before the save:
Functions - Response Spectrum - User Defined: CPM-URS,0,0.3,0.05,98657150-6556-40a1-9ff8-7eb749080354 / CPM-URS,0.5,0.75,, / CPM-URS,1,0.4,, / CPM-URS,3,0.1,,
Functions - Time History - User Defined: CPM-UTH,0,0,4aed3131-e1da-4df3-861a-25c3ee1f42a2 / CPM-UTH,0.25,0.2, / CPM-UTH,0.5,0, / CPM-UTH,0.75,-0.2, / CPM-UTH,1,0,
Functions - Response Spectrum - ASCE7-16: CPM-ERS-ASCE716,2.29,0.869,8,B,0.9,0.8,0.05,e19a96e8-e4df-4d62-b9b4-cb88ec8df509
Functions - Response Spectrum - UBC 97: CPM-ERS-UBC97,0.4,0.4,0.05,681f36d5-a800-412a-9b69-8734bcf7d7aa
Functions - Time History - Sine: CPM-ETH-SINE,1,16,2,1,5204209b-48c2-41f2-8810-eb58ff78ebb1
Functions - Time History - Ramp: CPM-ETH-RAMP,1,1,20,143d5b41-5e06-431a-8692-946818b90b2f
Functions - Time History - Triangular: CPM-ETH-TRI,1,2,1,2c54629c-d0bd-4fe4-a49d-db7d67e701da
Functions - Time History - User Periodic: CPM-ETH-PER,0,0,3,16d34ecd-34f9-4d7b-9aa1-6186ca8bf58b / CPM-ETH-PER,0.5,1,, / CPM-ETH-PER,1,0,,
Load Case Definitions - Nonlinear Static: CPM-NLS,Previous,Nonlinear Case,None,Load,Dead,1.2,,,Modal,P-Delta,Full,,,,DOF/Joint,U1,52 / CPM-NLS,,,,Load,Live,0.5,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,, / CPM-NLS2,Previous,Nonlinear Case,None,Load,Dead,1,,,Modal,None,Full,,,,DOF/Joint,U1,527,,,
Load Case Definitions - Buckling: CPM-BUCK,P-Delta,,Load,Dead,1,,,3,1E-09,Program Determined,,82607f2f-b09a-4555-a721-bf1ff5
Load Case Definitions - Response Spectrum: CPM-RSX,U1,CPM-URS,9.80665,,0,Modal,CQC,No,,,,,SRSS,,0.05,,,,Program Determined,,b6293cba-
Load Case Definitions - Time History - Linear Modal: CPM-THX,Accel,U1,CPM-UTH,,9.80665,,1,0,0,Modal,Transient,100,0.02,Program Determined,,f820
  File.Save C06-all.EDB 0; .$et True
