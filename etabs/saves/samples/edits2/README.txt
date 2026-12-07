ETABS 23.2.0 edit series 2, made 2026-12-04 about 15:42-15:52 Cairo on Ahmed's PC through the ETABS API (CSI ProMax
run_etabs_code, present units kN-m-C). Start: 10-start.EDB = copy of edits/10-unlocked.EDB. Steps are CUMULATIVE: each
step is made on the model of the step before and saved with File.Save(<new name>), which also writes <name>.$et (.e2k text).
No analysis was run. All saves returned 0.

Names in the model: joint "7" is at (6,0,0), joint "22" at (6,0,6), beam "31" is joints 19-22 (0,0,6)-(6,0,6),
slab "1" and slab "2" are the two floor panels at z=6, joint "28" is the user joint at (15.5,0,0).

11-restraint-pinned: PointObj.SetRestraint("7", {UX,UY,UZ}) fixed -> pinned
12-joint-load: PointObj.SetLoadForce("22", "Dead", {0,0,-10,0,0,0} kN, Replace false, "Global")
13-material-C40: PropMaterial.SetMaterial("C40", Concrete) + SetMPIsotropic and SetWeightAndMass copied from 4000Psi (E 24855578.06 kN/m2, U 0.2, A 9.9E-06, W 23.5631 kN/m3) + SetOConcrete_1 fc 40000 kN/m2 (4000Psi has 27579.03); other concrete data as 4000Psi
14-section-BM300x600B: PropFrame.SetRectangle("BM300x600B", "4000Psi", T3 0.6, T2 0.3) (same size as BM300x600, new name)
15-frame-modifiers: FrameObj.SetModifiers("31", {1,1,1,1,1,0.35,1,1}) I33 = 0.35
16-frame-releases: FrameObj.SetReleases("31", M3 released at I and J, partial fixity 0)
17-end-offsets: FrameObj.SetEndLengthOffset("31", AutoOffset true, 0, 0, rigid zone 0.5)
18-area-load: AreaObj.SetLoadUniform("1", "Live", 2 kN/m2, Dir 6 gravity, Replace true, "Global")
19-slab-SLAB250: PropArea.SetSlab("SLAB250", Slab, ShellThin, "4000Psi", 0.25)
20-slab2-SLAB250: AreaObj.SetProperty("2", "SLAB250")
21-case-LC1: LoadCases.StaticLinear.SetCase("LC1") + SetLoads("LC1", 2, {Load,Load}, {Dead,Live}, {1.0,0.5})
22-combo-COMB1: RespCombo.Add("COMB1", Linear Additive) + SetCaseList("COMB1", LoadCase, "Dead", 1.2) + SetCaseList(LoadCase, "Live", 1.6)
23-mass-source: PropMaterial.SetMassSource_1(elements true, added mass true, loads true, 1, {Live}, {0.25}) (was elements, added mass, no loads)
24-diaphragm-D2: Diaphragm.SetDiaphragm("D2", SemiRigid false) + AreaObj.SetDiaphragm("2", "D2")
25-group-G1: GroupDef.SetGroup("G1", -1, true x8, AutoSeismic false, AutoWind false, MassAndWeight true) + FrameObj.SetGroupAssign("31","G1") + PointObj.SetGroupAssign("28","G1")
26-local-axis-30: FrameObj.SetLocalAxes("31", 30)
27-area-modifiers: AreaObj.SetModifiers("1", {f11 1, f22 1, f12 1, m11 0.25, m22 0.25, m12 1, v13 1, v23 1, mass 1, weight 1})
28-joint-spring: PointObj.SetSpring("28", {U1 100, U2 200, U3 300, 0, 0, 0} kN/m, Global, Replace true)
29-new-column: FrameObj.AddByCoord(3,0,3 -> 3,0,6, "COL400") -> frame "43" (plan (3,0), Story1 level to Story2 level, no column was there)
30-new-joint: PointObj.AddCartesian(9, 9, 3, "Global") -> joint "31" on Story1
31-delete-slab2: AreaObj.Delete("2") (its SLAB250 and D2 assignments go with it)
32-response-spectrum: function RS1 added through table "Functions - Response Spectrum - User Defined" (fields Name,Period,Value,DampRatio,GUID; rows (0,0.1) (0.5,0.25) (1,0.2) (3,0.07), damping 0.05; ApplyEditedTables 0, no errors) + LoadCases.ResponseSpectrum.SetCase("RSX") + SetLoads("RSX", 1, {U1}, {RS1}, {9.81}, {Global}, {0})
33-story-height: Story.SetHeight("Story2", 3.5) (was 3)
34-pier-P1: PierLabel.SetPier("P1") + FrameObj.SetPier("1", "P1") (column "1" at (0,0), Story1)
35-delete-joint28: PointObj.DeleteSpecialPoint("28") (joint had the spring and group G1); 28 gone after
36-frame-point-load: FrameObj.SetLoadPoint("31", "Live", force, Dir 6 gravity, RelDist 0.5, 20 kN, "Global", Replace true)
37-frame-temperature: FrameObj.SetLoadTemperature("31", "Dead", temperature, 20 C, Replace true)
38-concrete-E: PropMaterial.SetMPIsotropic("4000Psi", E 26000000 kN/m2 (was 24855578.06), U 0.2, A 9.9E-06)
Note: the ETABS API has no user response-spectrum function setter in this version's method list, hence the table route in 32.
