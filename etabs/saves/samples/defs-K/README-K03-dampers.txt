=== K03-dampers (fresh copy of 00-base.EDB; three links made in ETABS's own form Define > Section Properties > Link/Support Properties > Add New Property, each U1 only, NonLinear ticked) ===
Form units: Mass kg, Weight kN, stiffness kN/m, damping kN*(s/m)^Cexp (exponential) or kN-s/m (bilinear), Damper Length mm, extender E MPa, area mm2. Typed: Mass 10 kg (= 0.01 kN-s2/m), Weight 0.2.
CPM-LDMP: Damper - Exponential, linear eff. K 0, eff. C 0 (left), nonlinear K 500, C 10, exp 0.5, no fixed length.
CPM-LDMPF: as CPM-LDMP + Fixed Length Damper, length 4000 mm, extender E 4176 MPa, area 7000 mm2.
CPM-LBIL: Damper - Bilinear, eff. K 0, eff. C 0, nonlinear K 500, initial C 10, yielded C 2, linear force limit 50.
Stiffness options left at form defaults (Effective Stiffness from Zero, Else Nonlinear / Initial Stiffness (K0); factor 1); line length 1000 mm, area 10000 cm2 left.
File.Save 0, ExportFile .e2k 0
-- API read back (kN_m_C) --
CPM-LDMP: GetWeightAndMass 0 W=0.2 M=0.009999999999999998 R=0,0,0; TypeOAPI 2
CPM-LDMPF: GetWeightAndMass 0 W=0.2 M=0.009999999999999998 R=0,0,0; TypeOAPI 2
CPM-LBIL: GetWeightAndMass 0 W=0.2 M=0.009999999999999998 R=0,0,0; TypeOAPI 13
# Link Property Definitions - Damper - Bilinear (1 rows)
  Name,Direction,Fixed,TransKE,TransCE,TransK,TransC,TransCy,ForceLimit,FLDamper,FLDLength,FDLModulus,FDLArea,DJ,RotKE,RotCE,RotK,RotC,RotCy,MomentLimit,Mass,Weight,RotInert1,RotInert2,RotInert3,DefLength,DefArea,PDM2I,PDM2J,PDM3I,PDM3J,StiffLOpt,StiffDOpt,StiffDFact,GUID,Notes
  CPM-LBIL,U1,No,0,0,500,10,2,50,No,,,,,,,,,,,0.009999999999999998,0.2,0,0,0,1,1,0,0,0,0,Effective from Zero,Initial,1,4c07a235-d173-414b-b826-4e1923b5b0c2,
# Link Property Definitions - Damper - Exponential (2 rows)
  Name,Direction,Fixed,TransKE,TransCE,TransK,TransC,TransCExp,FLDamper,FLDLength,FDLModulus,FDLArea,DJ,RotKE,RotCE,RotK,RotC,RotCExp,Mass,Weight,RotInert1,RotInert2,RotInert3,DefLength,DefArea,PDM2I,PDM2J,PDM3I,PDM3J,StiffLOpt,StiffDOpt,StiffDFact,GUID,Notes
  CPM-LDMP,U1,No,0,0,500,316.22776601683796,0.5,No,,,,,,,,,,0.009999999999999998,0.2,0,0,0,1,1,0,0,0,0,Effective from Zero,Initial,1,f251bd71-8dbc-4053-9432-b7897953d927,
  CPM-LDMPF,U1,No,0,0,500,316.22776601683796,0.5,Yes,4,4175999.9999999995,0.006999999999999999,,,,,,,0.009999999999999998,0.2,0,0,0,1,1,0,0,0,0,Effective from Zero,Initial,1,67527a2f-5da3-43ec-b5d5-1b5a3a2a1d94,
# Link Property Definitions - Linear (1 rows)
  Name,U1Status,U2Status,U3Status,R1Status,R2Status,R3Status,StiffU1,StiffU1U2,StiffU2,StiffU1U3,StiffU2U3,StiffU3,StiffU1U4,StiffU2U4,StiffU3U4,StiffU4,StiffU1U5,StiffU2U5,StiffU3U5,StiffU4U5,StiffU5,StiffU1U6,StiffU2U6,StiffU3U6,StiffU4U6,StiffU5U6,StiffU6,DampU1,DampU1U2,DampU2,DampU1U3,DampU2U3,DampU3,DampU1U4,DampU2U4,DampU3U4,DampU4,DampU1U5,DampU2U5,DampU3U5,DampU4U5,DampU5,DampU1U6,DampU2U6,DampU3U6,DampU4U6,DampU5U6,DampU6,DJ2,DJ3,Mass,Weight,RotInert1,RotInert2,RotInert3,DefLength,DefArea,PDM2I,PDM2J,PDM3I,PDM3J,StiffLOpt,StiffDOpt,StiffDFact,GUID,Notes
  Link1,Active,Inactive,Inactive,Inactive,Inactive,Inactive,0.9999999999999998,,,,,,,,,,,,,,,,,,,,,0,,,,,,,,,,,,,,,,,,,,,,,0,0,0,0,0,1,1,0,0,0,0,,,1,1bde9125-d7c7-4707-a9ee-63f023b6bb20,
# Link Property Definitions - Summary (0 rows)
-- .e2k LINKPROP lines (file UNITS N MM C) --
  LINKPROP  "CPM-LDMP"  TYPE "DAMPER - EXPONENTIAL"  MASS 0.01 WEIGHT 200 
  LINKPROP  "CPM-LDMP"  DOF "U1"  NONLIN "Yes"  K 500 C 316.22775 EXP 0.5 FIXEDLENGTHDAMPER "No"  
  LINKPROP  "CPM-LDMPF"  TYPE "DAMPER - EXPONENTIAL"  MASS 0.01 WEIGHT 200 
  LINKPROP  "CPM-LDMPF"  DOF "U1"  NONLIN "Yes"  K 500 C 316.22775 EXP 0.5 FIXEDLENGTHDAMPER "Yes"  FLDLENGTH 4000 EXTENDERMODULUS 4176 EXTENDERAREA 7000 
  LINKPROP  "CPM-LBIL"  TYPE "DAMPER - BILINEAR"  MASS 0.01 WEIGHT 200 
  LINKPROP  "CPM-LBIL"  DOF "U1"  NONLIN "Yes"  K 500 INITIALDAMPINGCOEFF 10 YIELDEDDAMPINGCOEFF 2 FORCELIMIT 50000 FIXEDLENGTHDAMPER "No"  
NOTE: the .e2k C 316.22775 N*(s/mm)^0.5 equals 10 kN*(s/m)^0.5 (the value typed). The 'Damper - Exponential' table read in kN_m_C shows TransC 316.2277..., i.e. ETABS's table does not convert C for the exponent (same family as I01's table import turning C 10 into 1E+10). Bilinear C (exponent 1) reads 10 and 2 correctly. Form's Damping label said kN*(s/m)^Cexp.
