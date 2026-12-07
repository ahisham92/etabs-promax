Request W2 (tendon kinds), ETABS 23.2, 2026-12-06 ~16:03-16:12 UTC. Units set 6 (kN_m_C) after open. API + tables only (no form).
Each save: fresh copy of w21\W00-pt-defs.EDB (W11: of W02-tendon2.EDB), PointObj.AddCartesian plan points, then ONE ApplyEditedTables of the 4 tendon editing
tables (Tendon Object Connectivity, Tendon Assignments - Properties, Tendon Load Assignments - Jacking Stress, - Loss Options), Save, ExportFile(.e2k,1), display dump -tables.txt.
Unless stated: CPM-TEN (0,2.5)-(12,2.5) z 11.4 (LVL 02-TOC), points 4788/4789, Straight, NumCP 2, Reverse Parabola, RD 1, A 1.2 B 1.2 C 6 (lengths), ZL -0.05 ZC -0.1 ZR -0.05,
CPM-T15 x4 Unbonded, jack CPM-PTT/CPM-PTF 1400000 Both Ends, losses Fixed 100000/150000. Every AddCartesian, Set, Apply, Save, Export returned 0 and Apply had 0 errors except where noted.
Editing keys: Connectivity Name,NumPoints,PointName,HorizSegNum,HCurveType,NumCP,Tension,CurvePtNum,GlobalX,GlobalY,NumSpans,DatumOffset,FirstSType,SpanNum,EndSType,SpanProfile,RD,A,B,C,D,ZL,ZC,ZD,ZR,Layer,GUID,MinCurvatureRadius;
  Loss: Name,LossMethod,StrLoss,LTLoss,StrLossFix,LTLossFix,CurvCoeff,WobbleCoeff,AnchorSlip,ShortStress,CreepStress,ShrnkStress,RelaxStress.
W04-bonded: BondingOpt Bonded.
W05-jack-j: JackLoc "J End".
W06-percent: LossMethod Percent, StrLoss 5, LTLoss 10.
W07-nojack: only Connectivity + Properties sent (no jacking, no loss rows).
W08-twospan: (0,2.5)-(24,2.5), NumSpans 2. Row1 = pt 4788 + span 1: FirstSType None, EndSType "Support", Reverse Parabola, A 1.2 B 1.2 C 6, ZL -0.05 ZC -0.1 ZR -0.05, RD 0.5.
  Row2 = pt 4789 + span 2: SpanNum 2, EndSType None, Parabola, A 0 B 0 C 6, ZL -0.05 ZC -0.12 ZR -0.05, RD 1.
  NOTE: first try with RD 1 on span 1 -> Apply error "Only last span can have an RD = 1, record skipped". RD = span end as fraction of tendon length.
  Display shows span 1 SpanID "Left Cantilever", EndSType "Spine" (we sent "Support"); span 2 "Right Cantilever", L 12 each.
W09-threepts: points 4788 (0,2.5), 4789 (6,2.5), 4790 (6,8.5); NumPoints 3; 4 connectivity rows: seg1 cp1 (4788,0,2.5), seg1 cp2 (4789,6,2.5),
  seg2 Straight NumCP2 cp1 (PointName 4790, 6,2.5), seg2 cp2 (6,8.5). One span, L 12. NOTE: a 3-row try (seg2 only cp2) made ETABS put seg2 cp1 at (0,0); redone.
W10-bonded-other-story: points at z 16.2 (LVL 03-TOC, the story above LVL 02-TOC); Bonded; Both Ends. Display Story LVL 03-TOC.
W11-edit (from W02): all existing rows resent; CPM-TEN NumStrands 4 -> 6, JackStress 1400000 -> 1300000; CPM-TEN2 unchanged.
