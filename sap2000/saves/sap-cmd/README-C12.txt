SAP2000 26.3 C12-C15, 2026-12-06 ~13:00 UTC. Fresh copy of the named start file, opened through the API, one change, File.Save (SAP2000 writes the .$2k).
C12 (from C09b): FrameObj.SetInsertionPoint("213",10,False,True,0s,0s,"Local",0) = 0; read back cp 10, mirror False, stiff True, offsets 0, Local. Save 0.
C13 (from C08): "SLAB 350 MM" before: type 1, DOF True, 35/45, angle 0, membrane 0.17, bending 0.35, color 65535.
    SetShell_1(... membrane 0.17, bending 0.2 ...) = 0; read back 0.17 / 0.2. Save 0.
C14 (from C11): PointObj.DeleteConstraint("1",0) = 0; joint 1 none, joint 3 D1. Save 0.
C15 (from C11): ConstraintDef.SetDiaphragm("D2",Z,"Global") = 0; PointObj.SetConstraint("1","D2",0,False) = 0; joint 1 D1,D2; joint 3 D1. Save 0.
