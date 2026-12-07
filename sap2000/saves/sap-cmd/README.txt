SAP2000 26.3 capture batch C01-C11, Ahmed's PC, 2026-12-06 ~12:10-12:20 UTC.
Bases: pc-captures/big-test/sap-saves/pile/P01.sdb (pile, Tonf m) and D19011/S00-26.sdb. Each item = fresh copy of the
base, opened in SAP2000 26.3 through the API, one change, File.Save(name). SAP2000 writes the .$2k (all tables) itself on save.

C01 pile: form Define > Coordinate Systems/Grids > GLOBAL > Modify/Show > Z Add (new row came at 40, blank ID), ordinate
    typed 23, OK, OK. File.Save 0.  (Z rows: Z1 0, Z2 20, <blank> 23)
C02 pile: LoadPatterns.Add("CPM-WIND",6,0,True) = 0; GetLoadType 6; Save 0.
C03 pile: LoadPatterns.Add("CPM-EQ",5,0,True); read back type 5, self wt 0; Save 0.
C04 D19011: LoadPatterns.Add("CPM-WIND",6,0,True); read back type 6, self wt 0; Save 0.
C05 D19011: LoadPatterns.Add("CPM-EQ",5,0,True) = 0; GetLoadType 5; Save 0.
    (A first C05 save hit "Error cleaning Coordinate Systems Arrays - Error No.9" while a second call queued; that file
     was deleted and C05 redone cleanly. C02 was also redone. C03/C04 come from the first run, read back OK.)
C06 pile: same form, X row A (ordinate 0, first row) selected, Delete, OK, OK. Only B 40 remains. Save 0.
C07a pile: PropMaterial.SetMaterial("CPM-A",2) = 0, ("CPM-B",2) = 0; Save 0.
C07b: then PropMaterial.Delete("CPM-A") = 0; materials now A992Fy50,35/45,steel sections,A53GrB,A615Gr60,A416Gr270,CPM-B; Save 0.
C08 pile: only shell section "SLAB 350 MM" (type 1 shell-thin, DOF True, 35/45, angle 0, membrane 0.35, bending 0.35, color 65535).
    SetShell_1 with membrane thickness 0.17 and every other value as read (bending stays 0.35) = 0; read back 0.17 / 0.35. Save 0.
C09a pile: frame 213 (first in list; before cp 10, mirror False, stiff transform True, offsets 0, Local).
    SetInsertionPoint(213,8,...) = 0, read back 8; Save 0.  C09b: then cardinal 2 = 0, read back 2; Save 0.
C10 pile: area 62 (first), pattern DEAD (first): SetLoadUniform(-2, dir 6, replace True, Global) = 0 in Tonf/m2 (model units).
    Read back: Live GLOBAL dir 10 2.0394 (already there) and DEAD GLOBAL dir 6 -2. Save 0.
C11 pile: no constraints in the model. ConstraintDef.SetDiaphragm("D1", Z, "Global") = 0; PointObj.SetConstraint("3","D1",0,False) = 0,
    then ("1","D1",0,False) = 0; read back both D1. Save 0.
