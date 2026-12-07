=== I09-design (fresh copy of 00-base.EDB, kN_m_C, DatabaseTables SetTableForEditingArray + ApplyEditedTables per table) ===
TABLE Steel Frame Design Preferences - AISC 360-16 | modified 1 row(s) where : DCLimit=0.95
  Set 0 Apply 0 fatal 0 errors 0 warnings 0 log: Steel Frame Design Preferences - AISC 360-16 Table:  1 of 1 records successfully read / Steel Frame Design Preferences - AISC 360-16 Table:  1 of 1 records successfully read
TABLE Shear Wall Pier Design Overwrites - ACI 318-19: no row matches Story=Story2;Pier=P1 (0 rows)
TABLE Shear Wall Pier Design Overwrites - ACI 318-14: no row matches Story=Story2;Pier=P1 (0 rows)
SKIPPED Shear Wall Pier Design Overwrites - ACI 318-19|Shear Wall Pier Design Overwrites - ACI 318-14
TABLE Design Optimization - Lateral Displacement Targets | StaticCase=Dead | 1 row(s) sent | {topjoint}=19
  Set 0 Apply 0 fatal 0 errors 0 warnings 0 log: Design Optimization - Lateral Displacement Targets Table:  1 of 1 records successfully read / Design Optimization - Lateral Displacement Targets Table:  1 of 1 records successfully read
TABLE Design Optimization - Time Period Targets | ModalCase=Modal | 1 row(s) sent
  sent unchanged with it (same item family, so ETABS deletes nothing): Design Optimization - Lateral Displacement Targets (1 rows, set 0)
  Set 0 Apply 0 fatal 0 errors 1 warnings 0 log: Design Optimization - Lateral Displacement Targets Table:  0 of 1 records successfully read / Design Optimization - Time Period Targets Table:  1 of 1 records successfully read / *** Error Message 1 *** / Table name:  DESIGN OPTIMIZATION - LATERAL DISPLACEMENT TARGETS / Field name:  STATIC LOAD CASE / Record:  1 / Load case C1 has not been defined; record skipped / Design Optimization - Lateral Displacement Targets Table:  0 of 1 records successfully read / Design Optimization - Time Period Targets Table:  1 of 1 records successfully read
File.Save 0, ExportFile .e2k 0
-- read back from ETABS after save --
# Steel Frame Design Preferences - AISC 360-16
  MultiMethod,FrameType,SDC,ImpFactor,Rho,Sds,R,Omega0,Cd,DesProv,AnalMethod,SOM,SRedMethod,AddNotional,Beta,BetaOmega,PhiBend,PhiComp,PhiTY,PhiTF,PhiShear,PhiShSWRI,PhiTors,OmegaBend,OmegaComp,OmegaTY,OmegaTF,OmegaShear,OmegaShSWRI,OmegaTors,SeismicCode,SpSeisLoad,PlugWelded,WeldingType,RHSSSThick,CheckDefl,DLRat,SDLAndLLRat,LLRat,TotalRat,TotalCamber,PatLLF,DCLimit,MaxIter
  Step-by-Step - All,SMF,D,1,1,0.5,8,3,5.5,LRFD,Direct Analysis,General 2nd Order,Tau-b Fixed,No,1.3,1.6,0.9,0.9,0.9,0.75,0.9,1,0.9,,,,,,,,No,No,Yes,ERW,No,Yes,120,120,360,240,240,0.75,0.95,1
# Design Optimization - Lateral Displacement Targets
  StaticCase,UniqueName,MaxDispl,Active
  (no row for Dead)
# Design Optimization - Time Period Targets
  ModeNum,TargetPeriod,ModalCase,Active
  (no row for Modal)
