=== I11-damper-form (fresh copy of 00-base.EDB; CPM-LDMP made in ETABS's own form: Define > Section Properties > Link/Support Properties > Add New Property; Damper - Exponential, U1 only, not fixed, NonLinear; Mass typed 10 kg (= 0.01 kN-s2/m, form shows mass in kg), Weight 0.2 kN, rotational inertias 0; U1: effective K 0, effective C 0, K 500 kN/m, C 2000 kN*(s/m)^Cexp, exponent 0.5, no fixed length; every other field left at ETABS's default) ===
model C:\Users\amitwally\Downloads\New folder (9)\etabs-block\defs-I\I11-damper-form.e2k
File.Save 0, ExportFile .e2k 0
GetPresentUnits = 6 (6 = kN_m_C)
PropLink.GetWeightAndMass: W 0.2 M 0.009999999999999998
# Link Property Definitions - Damper - Exponential (get 0, 1 rows)
  Name,Direction,Fixed,TransKE,TransCE,TransK,TransC,TransCExp,FLDamper,FLDLength,FDLModulus,FDLArea,DJ,RotKE,RotCE,RotK,RotC,RotCExp,Mass,Weight,RotInert1,RotInert2,RotInert3,DefLength,DefArea,PDM2I,PDM2J,PDM3I,PDM3J,StiffLOpt,StiffDOpt,StiffDFact,GUID,Notes
  CPM-LDMP,U1,No,0,0,500,63245.55320336759,0.5,No,,,,,,,,,,0.009999999999999998,0.2,0,0,0,1,1,0,0,0,0,Effective from Zero,Initial,1,3d9be8d9-5484-4425-aa4e-e980055818db,
NOTE: the .e2k (N-mm) C 63245.553 N*(s/mm)^0.5 equals 2000 kN*(s/m)^0.5 as typed. The table read in kN_m_C shows TransC 63245.55 = 2000*sqrt(1000), i.e. the table reports C in kN*(s/mm)^0.5-scaled units (same as K03: 10 read back as 316.23).
