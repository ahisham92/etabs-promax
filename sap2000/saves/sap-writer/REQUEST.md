# SAP2000 26.3 edit saves for the .sdb WRITER, batch x (thread "SAP2000 writer", 2026-12-04)

Why: the Engine's writer must make each kind of model change exactly as SAP2000 does. Each save below is one ordinary
modelling change (add, change or delete a row), so the writer can copy what SAP2000 writes. Reading-only: nothing is
analysed or designed.

Base: `C:\Users\amitwally\Downloads\New folder (9)\sap-edits\00-base.sdb` (kN, m), the same base as sap-vars.
Output: `...\New folder (9)\sap-writer\xNNN.sdb` and the `xNNN.$2k` SAP2000 writes beside it (Save("") again if the
.$2k is missing, as before). Copy the .sdb, .$2k and log.txt to /mnt/project-files/pc-captures/sap-writer/.

For each line: open 00-base.sdb FRESH, make the change through the API call named (or Interactive Database Editing:
GetTableForEditingArray / SetTableForEditingArray / ApplyEditedTables when the line says TABLE), File.Save, then log
`xNNN OK <API return codes>` or `xNNN REFUSED <message>`. A refused line is fine: log it and go on. Use the exact
numbers given. Names in the base: joints 1..27, frames 1..42 (frame 31 is a beam), area 1, sections COL400,
BM300x500, BM300x600 (check), slab SLAB200, patterns DEAD, LIVE, cases DEAD, MODAL, LIVE, combo COMB1, group ALL.

```
x001 JOINT RESTRAINT  | PointObj.SetRestraint("14", [true,true,true,false,false,false])  (pinned)
x002 JOINT RESTRAINT  | PointObj.SetRestraint("1", all six false)  (remove a base restraint)
x003 JOINT RESTRAINT  | PointObj.SetRestraint("14", all six true)  (fixed)
x004 GROUPS 2         | GroupDef.SetGroup("G2"), then FrameObj.SetGroupAssign("31","G2"), PointObj.SetGroupAssign("14","G2"),
                        AreaObj.SetGroupAssign("1","G2")
x005 GROUPS 2         | FrameObj.SetGroupAssign("31","ALL", Remove:=True)   (only if SAP2000 allows; else log)
x006 AREA SECTION     | PropArea.SetShell_1("SLAB250", 1 (Shell-Thin), True, "<the slab's material in the base>", 0, 0.25, 0.25)
x007 AREA SECTION     | AreaObj.SetProperty("1", "SLAB250") after x006's call in the same file
x008 MATERIAL         | PropMaterial.AddMaterial(name, eMatType Concrete, "United States", "Customary", "f'c 5000 psi") (log the name)
x009 MATERIAL         | PropMaterial.SetMaterial("C50", eMatType Concrete) then SetMPIsotropic("C50", 3.5E7, 0.2, 9.9E-06)
                        and SetWeightAndMass("C50", 1, 24) and SetOConcrete_1("C50", 50000, False, 0, 2, 4, 0.002, 0.005, -0.1, 0, 0)
x010 MATERIAL         | PropMaterial.SetMaterial("S355", eMatType Steel), SetMPIsotropic("S355", 2.0E8, 0.3, 1.17E-05),
                        SetOSteel_1("S355", 355000, 510000, 355000, 510000, 1, 2, 0.02, 0.14, 0.2, -0.1)
x011 MATERIAL         | PropMaterial.SetMaterial("B500", eMatType Rebar), SetORebar_1 with Fy 500000, Fu 550000 (defaults else)
x012 MATERIAL         | PropMaterial.SetMaterial("T1860", eMatType Tendon), SetOTendon_1 with Fy 1674000, Fu 1860000
x013 MATERIAL         | PropMaterial.SetDampingBasic("<the concrete material of the base>", 0.03, 0, 0, 0, 0)
x014 MATERIAL         | TABLE MATERIAL PROPERTIES 02: the concrete material's UnitWeight -> 25
x015 MATERIAL         | PropMaterial.Delete("<the tendon material>")   (if refused because used, log)
x016 REBAR SIZES      | PropRebar.SetRebarProp("#20", 0.000314, 0.02)   (log the call used if the name differs)
x017 FRAME SECTION    | PropFrame.SetRectangle("BM300x700", "<concrete material>", 0.7, 0.3) then
                        PropFrame.SetRebarBeam("BM300x700", "<rebar mat>", "<rebar mat>", 0.04, 0.04, 0, 0, 0, 0)
x018 FRAME SECTION    | PropFrame.SetRectangle("COL600", "<concrete>", 0.6, 0.6) then SetRebarColumn("COL600", rebar, rebar,
                        2 (rectangular), 1 (ties), 0.04, 0, 4, 4, "#20" or the base's bar, "#10" or the base's tie bar, 0.15, 2, 2, False)
x019 FRAME SECTION    | PropFrame.SetCircle("CIRC500", "<concrete>", 0.5)
x020 FRAME SECTION    | PropFrame.SetModifiers("COL400", [1, 1, 1, 1, 0.7, 0.7, 1, 1])
x021 FRAME SECTION    | PropFrame.Delete("BM300x600")   (or the section no frame uses)
x022 LOAD PATTERN     | LoadPatterns.SetSelfWTMultiplier("DEAD", 1.1)
x023 LOAD PATTERN     | LoadPatterns.Add("SDL", 2 (SuperDead), 0, True)
x024 LOAD PATTERN     | LoadPatterns.Delete("LIVE")  (if refused, log)
x025 LOAD CASE        | LoadCases.StaticLinear.SetLoads("LIVE", 2, ["Load","Load"], ["LIVE","DEAD"], [1, 0.5])
x026 LOAD CASE        | LoadCases.ModalEigen.SetCase("MODAL2") then SetNumberModes("MODAL2", 20, 1)
x027 LOAD CASE        | LoadCases.Delete("MODAL")   (if refused, log)
x028 COMBINATION      | RespCombo.Add("COMB2", 0) then SetCaseList("COMB2", 0 (case), "DEAD", 1.2) and ("LIVE", 1.6)
x029 COMBINATION      | RespCombo.Add("ENV1", 1 (envelope)) then SetCaseList ENV1: case DEAD 1, combo COMB1 1
x030 COMBINATION      | RespCombo.SetCaseList("COMB1", 0, "LIVE", 0.5)  (add or change LIVE in COMB1; log the list after)
x031 COMBINATION      | RespCombo.Delete("COMB1")
x032 MASS SOURCE      | SourceMass.SetMassSource("MSSRC2", True, True, True, False, 2, ["DEAD","LIVE"], [1, 0.25]) and make it default
x033 JOINT PATTERN    | PatternDef.SetPattern("JP2")
x034 FUNCTION RS      | Func.FuncRS.SetUser("RS2", 3, [0, 1, 2], [0.5, 1, 0.3], 0.05)
x035 FUNCTION TH      | Func.FuncTH.SetUser("TH2", 3, [0, 1, 2], [0, 1, 0])
x036 FUNCTION PSD     | Func.FuncPSD.SetUser("PSD2", 2, [1, 10], [0.1, 0.2])
x037 FUNCTION SS      | Func.FuncSS.SetUser("SS2", 2, [1, 10], [1, 2])
x038 PROJECT INFO     | SetProjectInfo("Client Name", "TEST CLIENT") and ("Project Name", "TEST PROJECT") and ("Engineer", "ENG")
x039 ACTIVE DOF       | Analyze.SetActiveDOF([true, false, true, false, true, false])  (plane XZ)
x040 DIMENSIONAL      | TABLE PREFERENCES - DIMENSIONAL: MergeTol -> 0.002, FineGrid -> 0.3, Nudge -> 0.4, SelectTol -> 4, SnapTol -> 13
x041 WAVE             | TABLE AUTO WAVE 3: add a second wave like the first named WAVE2 with WaveHeight 5, WavePeriod 9 (if the
                        API/table refuses, log)
x042 SOLID PROPERTY   | PropSolid.SetProp("SOLID2", "<concrete>", 0, 0, 0, True)
x043 AREA (delete)    | AreaObj.Delete("1")
x044 JOINT (delete)   | add PointObj.AddCartesian(15,0,0) then save as x044a; then PointObj.DeleteSpecialPoint/Delete of that joint
                        in a fresh copy of x044a, save as x044
x045 FRAME            | FrameObj.SetReleases("31", I [F,F,F,F,F,T], J [F,F,F,F,F,T], zero springs)  (pinned M3 both ends)
x046 FRAME            | FrameObj.SetInsertionPoint("31", 8 (top centre), False, True, [0,0,0], [0,0,0])
x047 FRAME            | FrameObj.SetLocalAxes("31", 30)
x048 FRAME            | FrameObj.SetModifiers("31", [1, 1, 1, 1, 0.35, 0.35, 1, 1])
x049 FRAME            | FrameObj.SetEndLengthOffset("31", False, 0.2, 0.2, 0.5)
x050 AREA             | AreaObj.SetModifiers("1", [0.25, 0.25, 0.25, 0.25, 0.25, 0.25, 1, 1, 1, 1])
x051 AREA             | AreaObj.SetLocalAxes("1", 45)
x052 JOINT LOAD       | PointObj.SetLoadForce("14", "DEAD", [10, 0, -20, 0, 0, 5])
x053 JOINT MASS       | PointObj.SetMass("14", [1, 1, 0, 0, 0, 0])
x054 JOINT SPRING     | PointObj.SetSpring("1", [1000, 1000, 5000, 0, 0, 0])
x055 DIAPHRAGM        | Diaphragm.SetDiaphragm("D1", False) then PointObj.SetDiaphragm("14", 3, "D1") and joint "15" the same
x056 AREA LOAD        | AreaObj.SetLoadUniform("1", "LIVE", 3, 10 (gravity), True, "Global")
x057 FRAME LOAD POINT | FrameObj.SetLoadPoint("31", "DEAD", 1, 10, 0.5, 20, "Global", True)
x058 FRAME LOAD (trap)| FrameObj.SetLoadDistributed("31", "LIVE", 1, 10, 0, 1, 5, 5, "Global", True)
x059 FRAME TEMP       | FrameObj.SetLoadTemperature("31", "DEAD", 1, 20)
x060 COORD SYSTEM     | add CSYS2 as v080, then CoordSys.Delete("CSYS2") in a fresh copy (save x060a first, then x060 deleted)
x061 GROUP (delete)   | GroupDef.SetGroup("G2"), save x061a; then GroupDef.Delete("G2") in a fresh copy of x061a, save x061
x062 SECTION CUT      | TABLE SECTION CUT DEFINITIONS (if listed): add one by group G2 (needs x004's group; log if not listed)
```

Log one line per id in log.txt; copy the folder when done, then message the SAP2000 writer thread
(cmsg_019BAfx1TnA2TtmBiHrJ6YdiAi2hzVGBpFCNWdocLvQwGf). If a call's argument list differs in SAP2000 26.3's API, use
the nearest form that makes the same change and write what you used in the log.
