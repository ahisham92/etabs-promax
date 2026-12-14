SAFE 20.1.0's own saves of one change each, made through SAFE's API (SAFEv1.dll) on Ehab's PC, 2026-12-14.
Base: safe20-RC-PN-asis.FDB, the ACI 318 RC-PN verification example that ships with SAFE 20, opened and saved
by SAFE 20.1 with no change. Each other file is the base plus one API call, then File.Save:

- line-spring.FDB:  PropLineSpring.SetLineSpringProp("CPM-LS1", U1 0, U2 0, U3 5710, R1 0, NonlinearOption2 0,
                    NonlinearOption3 0, color -1). Property only, not assigned to any line.
- frame-temp.FDB:   FrameObj.SetLoadTemperature("1", "Dead", MyType 1, Val 20, PatternName "", Replace true, Objects).
- group-add.FDB:    GroupDef.SetGroup("CPM-G2", color -1, all 11 "specified for" flags true).
- case-hyper.FDB:   LoadCases.HyperStatic.SetCase + SetBaseCase. SAFE writes HYPERSTATICSUPPORT field 16 = 0
                    ("Support0000000000000000"), where the Engine's model asks for Springs (1).

- line-spring2.FDB: PropLineSpring.SetLineSpringProp("CPM-LS2", U1 1001, U2 2002, U3 5710, R1 3003, 0, 0, color -1).
- tendon-prop.FDB:  PropTendon.SetProp("CPM-T1", "A416Gr270" (the base's own tendon material), ModelingOption 1,
                    Area 98.7, color -1).
- group-delete.FDB: GroupDef.Delete("PunchingCheck"), the base's only group besides All.

No .f2k beside them: not made tonight (the PC screen was locked).
Not made: a group rename (SAFE 20.1's wGroup has no ChangeName) and strip overwrites (SAFE 20.1's API has no
design-strip overwrite call; its only Set call on cDesignStrip is SetGUID).
