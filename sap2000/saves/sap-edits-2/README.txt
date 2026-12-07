SAP2000 26.3 edit series 2, 2026-12-04 about 14:47-14:52 Cairo, Ahmed's PC, through the CSI ProMax plug-in (run_etabs_code).
Each step = the previous file + one edit, saved with File.Save(new path), 2.5 s wait, .$2k checked.
PC folder: Downloads\New folder (9)\sap-edits-2\.

Series A (kN, m, C). A00-start.sdb = byte copy of sap-edits/10-unlocked.sdb (analysed once, then unlocked), opened in SAP2000.
 A01-add-joint          PointObj.AddCartesian(20, 0, 0, ref name, "", "Global", false, 0) -> joint 29
 A02-add-frame          FrameObj.AddByPoint("3", "15", ref name, "BM300x500", "") -> frame 43, joints 3 (0,0,6) - 15 (6,6,6)
                        (a diagonal at z=6; every grid edge at z=6 is already a beam)
 A03-add-area           AreaObj.AddByPoint(4, {"6","15","18","9"}, ref name, "SLAB200", "") -> area 3, (0,6)-(6,6)-(6,12)-(0,12) at z=6
 A04-move-joint         select joint 29, EditGeneral.Move(0.5, 0, 0) -> joint 29 at (20.5,0,0)
 A05-delete-frame       FrameObj.Delete("43", 0)
 A06a-pattern-AAA       LoadPatterns.Add("AAA", 3 = Live, 0, true)  (true = also adds its load case)
 A06b-pattern-ZZZ       LoadPatterns.Add("ZZZ", 8 = Other, 0, true)
 A07a-dist-load-frame32 FrameObj.SetLoadDistributed("32", "LIVE", 1 force, 10 gravity, 0, 1, 3, 3, "Global", RelDist true, Replace true, 0)
 A07b-dist-load-frame33 the same on frame 33 (frames 32 and 33 had no distributed loads before)

Series B (pile-26 is in Ton, m, C). B00-pile-26.sdb = byte copy of sap-edits/pile-26.sdb (7292 joints, 2837 frames).
 B01-pile26-add-frame   FrameObj.AddByPoint("2", "4", ...) section "TRANSVERSE BEAMS" (the section of the first frame)
                        -> frame 139, joints 2 (40,30,20) - 4 (40,0,20)
 B02-pile26-add-joint   from B00 again: PointObj.AddCartesian(46, 0, 0) -> joint 7293 (largest X in the model + 5)

Series C. C00-start.sdb = byte copy of sap-edits/10-unlocked.sdb.
 C01-analysed           Analyze.RunAnalysis() (2.5 s), then File.Save -> locked. LOG/OUT beside it. No .K/.Y files stay in the folder.
 C02-unlocked           SetModelIsLocked(false), File.Save.

SAP2000 skipped the .$2k on the first save of A03, A06a, A06b and C02 (a known quirk). Each of those was reopened and
saved again with the same name, which wrote the .$2k. The re-save makes SAP2000 keep the first save as <name>.sbk, so
A03-add-area.sbk, A06a-pattern-AAA.sbk, A06b-pattern-ZZZ.sbk and C02-unlocked.sbk ARE the first-save bytes; the .sdb
beside them is the open-and-save copy (a few bytes to a few hundred bytes different). .ico files were not copied.
