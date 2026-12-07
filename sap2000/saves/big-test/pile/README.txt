SAP2000 26.3 one-change saves on B00-pile-26.sdb (Tonf, m, C), each from a fresh copy (P14b from P14a). API only. 12/5/2026 9:07:44 AM
P01: OpenFile 0; FrameObj.AddByPoint(52, 932, TRANSVERSE BEAMS) 1 name ; File.Save P01.sdb 0
P02: OpenFile 0; FrameObj.Delete(2878) 0; File.Save P02.sdb 0
P03: OpenFile 0; FrameObj.Delete(213) 0; File.Save P03.sdb 0
P04: OpenFile 0; joint 7292 at (40, 28.755000000000003, -24.000000000000018); EditPoint.ChangeCoordinates_1(x+0.1) 0 now (40.1, 28.755000000000003, -24.000000000000018); File.Save P04.sdb 0
P05: OpenFile 0; AreaObj.AddByPoint(138,154,155,156, SLAB 350 MM) 1 name ; File.Save P05.sdb 0
P06: OpenFile 0; PropFrame.SetCircle(BT-CIR, 35/45, 1.0) 0; File.Save P06.sdb 0
P07: OpenFile 0; FrameObj.SetEndLengthOffset(213, False, 0.1, 0.1, 0.5) 0; File.Save P07.sdb 0
P08: OpenFile 0; LoadCases.StaticLinear.SetLoads(DEAD, [Load DEAD 1, Load Live 0.5]) 0; File.Save P08.sdb 0
P09: OpenFile 0; PropMaterial.SetMaterial(BT-S, Steel) 0; File.Save P09.sdb 0
P10: OpenFile 0; PropMaterial.SetWeightAndMass(35/45, 1, 2.5) 0; File.Save P10.sdb 0
P11: OpenFile 0; GroupDef.SetGroup(BT-G) 0; table 'Section Cut Definitions' Get -96 header [] rows -1; File.Save P11.sdb 0
P12: OpenFile 0; AreaObj.Delete(5227) 0; File.Save P12.sdb 0
P13: OpenFile 0; PointObj.AddCartesian(41, 31, 20) 0 name 7293; File.Save P13.sdb 0
P14a: OpenFile 0; 213 modifiers before []; FrameObj.SetModifiers(213, [1,1,1,0.5,0.35,0.35,1,1]) 0; File.Save P14a.sdb 0
P14b: OpenFile 0; 213 modifiers before []; FrameObj.SetModifiers(213, [1,1,1,0.7,0.7,0.7,1,1]) 0; File.Save P14b.sdb 0
P15: OpenFile 0; frame 1 had 2 distributed load(s) (Get 0, first: Ft-x type 1 dir 4 0.31611201958895..0.31611201958895); SetLoadDistributed(1, Ft-x, type 1, dir 4, 0..1 relative, 0.77, 0.77, Replace False) 0; File.Save P15.sdb 0
P16: OpenFile 0; AreaObj.SetLoadUniform(62, DEAD, 0.33, gravity, Replace False) 0; File.Save P16.sdb 0
P17: OpenFile 0; FrameObj.SetLoadDistributed(213, DEAD, force, gravity, 0..1, 0.55, 0.55) 0; File.Save P17.sdb 0
P18: OpenFile 0; RespCombo.Add(BT-COMB, linear add) 0; SetCaseList(LoadCase DEAD, 1.4) 0; File.Save P18.sdb 0
P11 (redo; the first try used a table name that does not exist, 'Section Cut Definitions', so that P11.sdb held only the group): OpenFile 0; GroupDef.SetGroup(BT-G) 0; table 'Section Cuts 1 - General' (empty before) sent [CutName,DefinedBy,Group,ResultType,DefaultLoc / BT-CUT,Group,BT-G,Analysis,Yes / ] Set 0 Apply 1 (fatal 0, errors 0, warnings 0); read back (1) []; File.Save P11.sdb 0
P01 note: AddByPoint(52, 932) returned 1 because frame 213 already joins joints 52 and 932 (SAP2000 refuses a duplicate frame); P01.sdb is therefore an unchanged save.
P05 note: AddByPoint(138,154,155,156) returned 1 because area 62 already has exactly those 4 points (a flat 0.5 x 0.5 m panel at z 20, not sloped); P05.sdb is therefore an unchanged save.
P14 note: 213's modifiers before P14a were all 1 (the 'before []' in the P14 lines is a read slip of mine, not SAP2000's data).
P11 (second redo; with BT-G empty, Apply returned 1 with 0 errors and no cut was kept, log tail: ): OpenFile 0; GroupDef.SetGroup(BT-G) 0; FrameObj.SetGroupAssign(213, BT-G) 0; same row sent, Set 0 Apply 1 (fatal 0, errors 0, warnings 0); read back (1) []; File.Save P11.sdb 0
