Request V (section rows), ETABS 23.2, 2026-12-06 ~12:22-12:40 UTC. Start: copy of t-batch T02-steel-sections.EDB
(CPM-S355, CPM-W, CPM-PIPE), units 6 kN_m_C. Each step builds on the previous; after each File.Save(V0x.EDB),
ExportFile(.e2k, 1) and reopen. (The first exports used file type 2 by mistake, a zip; all .e2k were re-exported as type 1 text.)

V01-steel-angle: PropFrame.SetAngle("CPM-ANGLE","CPM-S355",0.1,0.1,0.01,0.01,-1,"","") = 0
  GetSectProps = 0: A 0.0019 As2 0.0008915072880171902 As3 0.0008915180648721041 J 6.215960064454385E-08
  I22 1.8000438596491232E-06 I33 1.8000438596491227E-06 S22 2.524046740467405E-05 S33 2.5240467404674046E-05
  Z22 4.547500000027445E-05 Z33 4.547500000027446E-05 R22 0.030779725552358094 R33 0.03077972555235809
  (no I23: GetSectProps_1 does not exist in 23.2). Save 0.
V02-nonprismatic: SetNonPrismatic("CPM-NP",2,[W,W],[W,PIPE],L[1,1],type[1,1],EI33[2,1],EI22[1,1],-1) = 0
  GetNonPrismatic = 0: n 2, color 65280 (ETABS default), guid 56f3cad5-ac84-4609-9523-22eff33e6a38
    seg 1: CPM-W -> CPM-W L 1 type 1 EI33 2 EI22 1 ; seg 2: CPM-W -> CPM-PIPE L 1 type 1 EI33 1 EI22 1
  GetSectProps(CPM-NP) = 0 but returns the default 0.6x0.9-type values: A 0.54 As2 0.45 As3 0.45 J 0.038032 I22 0.0162
  I33 0.03645 S22 0.054 S33 0.081 Z22 0.081 Z33 0.1215 R22 0.1732 R33 0.2598 (ETABS keeps placeholder props on nonprismatic).
V02b-nonprismatic2: SetNonPrismatic("CPM-NP2",1,[PIPE],[W],L[2.5],type[2],EI33[3],EI22[2],color 255 = Red) = 0
  GetNonPrismatic = 0: n 1 color 255 guid 6b10bb44-e067-416a-a7de-89bd0a7925e8; seg CPM-PIPE -> CPM-W L 2.5 type 2 EI33 3 EI22 2
  GetSectProps same placeholder values as CPM-NP.
V03-sd-copy-angle: form Define > Section Properties > Frame Sections, select CPM-ANGLE, Copy to SD Section, OK.
  ETABS names the copy FSec1 (NOT SDCPM-ANGLE). GetSectProps(FSec1) = identical to CPM-ANGLE above.
  Tables: V03-tables.txt ("Frame Section Property Definitions - Section Designer" + all "Section Designer Shapes - *").
V03b-sd-copy-w-pipe: same button on CPM-W -> FSec2, then CPM-PIPE -> FSec3, one save. Props equal their sources:
  FSec2 A 0.011080000000000007 As2 0.004954640469931983 As3 0.0061408062886370894 J 6.923077233930095E-07 I22 2.1372333333333346E-05 I33 0.00046036549333333383
  FSec3 A 0.00911061869541041 As2 0.0045589189430678845 As3 0.0045589189430678845 J 0.0001874418688662671 I22 9.588926176919458E-05 I33 9.588926176919458E-05
  SD colours: FSec1 Gray8Dark, FSec2 Cyan, FSec3 Red; material CPM-S355, General Steel Section. Tables: V03b-tables.txt.
