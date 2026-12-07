Request W (tendons, damper, strain), ETABS 23.2, 2026-12-06 ~12:35-12:50 UTC. Fresh copy of models/run-copy.EDB, units 6 kN_m_C.

W00-pt-defs: PropMaterial.SetMaterial("CPM-A416",7 Tendon)=0; SetMPUniaxial(E 196500000, A 1.17e-5)=0; SetWeightAndMass(1,0)=0;
  SetOTendon_1(Fy 1675000, Fu 1862000, SSType 1, Hys 1, FinalSlope -0.1)=0 (read back same; .e2k shows SSTYPE "250ksi", HYSTYPE Kinematic).
  PropTendon.SetProp("CPM-T15","CPM-A416",1,0.00014,-1)=0. LoadPatterns.Add("CPM-PTT",59 PrestressTransfer,0)=0, ("CPM-PTF",34 Prestress,0)=0.
  (eLoadPatternType has no separate "Prestress Final"; 34 is the final prestress type.) Save 0, ExportFile(.e2k,1) 0.
W01-tendon (from W00): no TendonObj add API and no Draw Tendon in ETABS Plus, so tables only. Plan points first:
  PointObj.AddCartesian (0,2.5,11.4)=4788, (12,2.5,11.4)=4789 (LVL 02-TOC). One Apply of 4 tables (editing keys):
  Connectivity row 1: Name CPM-TEN, NumPoints 2, PointName 4788, HorizSegNum 1, HCurveType Straight, NumCP 2, CurvePtNum 1,
    GlobalX 0, GlobalY 2.5, NumSpans 1, DatumOffset 0, FirstSType None, SpanNum 1, EndSType None, SpanProfile Reverse Parabola,
    RD 1, A B C, ZL -0.05, ZC -0.1, ZR -0.05, Layer Other; row 2: Name, PointName 4789, HorizSegNum 1, CurvePtNum 2, GlobalX 12, GlobalY 2.5.
  IMPORTANT: table A/B/C are LENGTHS (m); the .e2k TENDONVP stores fractions of L. A 1.2 B 1.2 C 6 gives A 0.1 B 0.1 C 0.5 (first try
  with 0.1/0.1/0.5 saved 0.00833/0.00833/0.04167, then fixed and re-saved). Editing table has no Story column; story comes from the points.
  "Line" is not a HCurveType ("Straight" is). NumCP must be 2 for a straight segment. ETABS labels the span "Right Cantilever".
  Properties: CPM-T15, 4, Unbonded. Jacking: CPM-PTT, CPM-PTF, 1400000, "Both Ends". Losses: Fixed 100000 / 150000. Apply 0, 0 errors.
  Tables after save: W01-tables.txt. Save 0, export 0.
W02-tendon2 (from W01): points 4790/4791 at y 3.5; Parabola A 0 B 0 C 6 (-> 0.5), 2 strands, JackLoc "I End" (.e2k JACKLOC "Start"),
  LossMethod Detailed: CurvCoeff 0.07 WobbleCoeff 0.0003 AnchorSlip 0.006 ShortStress 7000 CreepStress 48000 ShrnkStress 41000 RelaxStress 21000.
  Existing rows resent. Apply 0, 0 errors. W02-tables.txt. Save 0, export 0.
W03-damper (from W00): PropLink.SetDamper("CPM-SLDMP", DOF U1, Fixed none, NL U1, Ke 0, Ce 0, K 50000, C 300, Exp 0.5, DJ2 0, DJ3 0)=0;
  SetPDelta([0.25,0.75,0.25,0.75])=0; GetPDelta same; GetDamper same, GUID 45d78c1a-aeda-47b5-b378-7e579b2cf0f2.
  "Link Property Definitions - Damper - Exponential": GetTableForDisplayArray returns 1 (0 rows); GetTableForEditingArray returns the row
  (in W03-tables.txt): ...|TransK 50000|TransC 300|TransCExp 0.5|FLDamper Yes|FLDLength 0|FDLModulus 0|FDLArea 0|...|DefLength 1|DefArea 1|
  PDM2I 0.25|PDM2J 0.75|PDM3I 0.25|PDM3J 0.75|Effective from Zero|Initial|1. Note FLDamper = Yes with zeros from the API. Save 0, export 0.
S1-strain: ETABS 23.2 has NO frame strain load: no FrameObj.SetLoadStrain (or any Strain load method) in the API, no
  "Frame Loads Assignments - Strain" table, and Assign > Frame Loads lists only Point, Distributed, Temperature, Open Structure Wind.
  Not saved.
