using CsiProMax.CsiTables;
using CsiProMax.ProgramFiles;

/// <summary>
/// The Engine's save of single SAP2000 commands against SAP2000 26.3's own saves of them (sap-cmd batch, Ahmed's PC,
/// 2026-12-06): each change is written by <see cref="SdbSave"/> into the file before it, and the written file must be
/// SAP2000's save record for record. CPM_SAP_CMD is the sap-cmd folder and CPM_SAP_P01 the pile base (big-test
/// sap-saves/pile/P01.sdb); the saves are not in the public repo.
/// </summary>
static class SdbCommandCaptureTests
{
    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("SDB command saves: membrane and bending thickness, cardinal point and Z diaphragms added and deleted give SAP2000's own records (CPM_SAP_CMD)", () =>
        {
            var dir = Environment.GetEnvironmentVariable("CPM_SAP_CMD");
            var p01 = Environment.GetEnvironmentVariable("CPM_SAP_P01");
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir) || string.IsNullOrEmpty(p01) || !File.Exists(p01)) return;
            static Dictionary<string, List<Dictionary<string, string>>> Of(string path) => CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(path)).Text);
            static List<string> Records(byte[] bytes) =>
                SdbEditsTests.Flatten(ProgramModel.Open(ProgramFile.Read(bytes)).Section(1)).Where(l => !SdbEditsTests.FlagLine(l)).ToList();
            string Sap(string name) => Path.Combine(dir, name + ".sdb");
            var failures = new List<string>();
            void Same(string step, string from, string sap, params string[] edits)
            {
                var output = Path.Combine(Path.GetTempPath(), $"cpm-sapcmd-{sap}.sdb");
                var r = SdbSave.Save(from, Of(Sap(sap)), output);
                if (!r.Written) { failures.Add($"{step}: refused: {string.Join(" | ", r.Refused.Take(4))}"); return; }
                var made = r.Edits.Where(e => !e.StartsWith("results", StringComparison.Ordinal)).ToList();
                if (!made.SequenceEqual(edits)) failures.Add($"{step}: edits {string.Join("; ", made.Take(6))} (want {string.Join("; ", edits)})");
                var diff = SdbEditsTests.Differences(Records(File.ReadAllBytes(Sap(sap))), Records(File.ReadAllBytes(output)));
                if (diff.Length > 0) failures.Add($"{step} (against {sap}): {diff}");
                File.Delete(output);
            }
            // C08: SetShell_1 with only the membrane thickness changed (0.35 to 0.17), bending kept.
            Same("C08 membrane thickness", p01, "C08", "AREA SECTION PROPERTIES row 1: Thickness = 0.17");
            // C09a: frame 213 to top centre (a new insertion record); C09b: then to bottom centre (field 40 only). The other
            // frames' centroid rows SAP2000's export gives once one frame has a cardinal point are no edit.
            Same("C09a cardinal point 8", p01, "C09a", "frame 213: insertion point 8");
            Same("C09b cardinal point 8 to 2", Sap("C09a"), "C09b", "frame 213: insertion point 2");
            // C12: back to the centroid (the record stays, field 40 is 10 again); C13: bending thickness alone (0.35 to 0.2).
            Same("C12 cardinal point 2 back to 10", Sap("C09b"), "C12", "frame 213: insertion point 10");
            Same("C13 bending thickness", Sap("C08"), "C13", "AREA SECTION PROPERTIES row 1: BendThick = 0.2");
            // C11: D1 about Z, then joints 3 and 1 in it, kept in that order.
            Same("C11 Z diaphragm on joints 3 and 1", p01, "C11", "add diaphragm D1", "joint 3: constraint D1", "joint 1: constraint D1");
            // C14: joint 1 out of D1 (its entry goes, joint 3's stays); C15: a second diaphragm D2 on joint 1 too.
            Same("C14 joint 1 out of D1", Sap("C11"), "C14", "joint 1: out of constraint D1");
            Same("C15 joint 1 also in D2", Sap("C11"), "C15", "add diaphragm D2", "joint 1: constraint D2");
            // C16: D1 deleted (its entries go, D2's entry points one place lower); C17: D2, the last one, deleted.
            Same("C16 delete diaphragm D1", Sap("C15"), "C16", "delete diaphragm D1");
            Same("C17 delete diaphragm D2", Sap("C15"), "C17", "delete diaphragm D2");

            // The same diaphragm put on through the writer's own calls in SAP2000's call order.
            var m = ProgramModel.Open(ProgramFile.Read(p01));
            var e = new SdbEdits(m);
            e.ClearResults();
            e.AddDiaphragm("D1");
            e.AddToConstraint("3", "D1");
            e.AddToConstraint("1", "D1");
            var d = SdbEditsTests.Differences(Records(File.ReadAllBytes(Sap("C11"))), Records(m.Write()));
            if (d.Length > 0) failures.Add("C11 by the writer's calls: " + d);
            try { e.AddToConstraint("3", "D1"); failures.Add("a joint put in the same constraint twice was not refused"); } catch (InvalidDataException) { }
            if (failures.Count > 0) throw new Exception(string.Join("\n", failures));
        });
        // sap-cmd4 (SAP2000 26.3, Ahmed's PC, 2026-12-06): a Wind pattern added second and deleted with its case, on the
        // pile model (F01) and D19011 (F02); group TRANSVERSE BEAMS of the pile model, not the last and holding 693 objects,
        // deleted (F04). CPM_SAP_CMD4 is the sap-cmd4 folder, CPM_SAP_P01 the pile base.
        yield return ("SDB command saves: a load pattern and a group deleted give SAP2000's own records (CPM_SAP_CMD4)", () =>
        {
            var dir = Environment.GetEnvironmentVariable("CPM_SAP_CMD4");
            var p01 = Environment.GetEnvironmentVariable("CPM_SAP_P01");
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir) || string.IsNullOrEmpty(p01) || !File.Exists(p01)) return;
            static Dictionary<string, List<Dictionary<string, string>>> Of(string path) => CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(path)).Text);
            static List<string> Records(byte[] bytes) =>
                SdbEditsTests.Flatten(ProgramModel.Open(ProgramFile.Read(bytes)).Section(1)).Where(l => !SdbEditsTests.FlagLine(l)).ToList();
            string Sap(string name) => Path.Combine(dir, name + ".sdb");
            var failures = new List<string>();
            void Same(string step, string from, string sap, params string[] edits)
            {
                var output = Path.Combine(Path.GetTempPath(), $"cpm-sapcmd4-{sap}.sdb");
                var r = SdbSave.Save(from, Of(Sap(sap)), output);
                if (!r.Written) { failures.Add($"{step}: refused: {string.Join(" | ", r.Refused.Take(4))}"); return; }
                var made = r.Edits.Where(e => !e.StartsWith("results", StringComparison.Ordinal)).ToList();
                if (!made.SequenceEqual(edits)) failures.Add($"{step}: edits {string.Join("; ", made.Take(6))} (want {string.Join("; ", edits)})");
                var diff = SdbEditsTests.Differences(Records(File.ReadAllBytes(Sap(sap))), Records(File.ReadAllBytes(output)));
                if (diff.Length > 0) failures.Add($"{step} (against {sap}): {diff}");
                File.Delete(output);
            }
            Same("F01 pile: Wind pattern CPM-W and its case deleted", Sap("F01a"), "F01b", "delete load case CPM-W", "delete load pattern CPM-W");
            Same("F02 D19011: Wind pattern CPM-W and its case deleted", Sap("F02a"), "F02b", "delete load case CPM-W", "delete load pattern CPM-W");
            Same("F04 pile: group TRANSVERSE BEAMS deleted", p01, "F04", "delete group TRANSVERSE BEAMS");
            if (failures.Count > 0) throw new Exception(string.Join("\n", failures));
        });
        // sap-kind-cd (SAP2000 26.3, Ahmed's PC, 2026-12-06): the window's Define > Load Combinations > Convert Combos to
        // Nonlinear Cases on ULT of the pile model (N02) and Total Dead of D19011 (N03). CPM_SAP_KIND_CD is the folder,
        // CPM_SAP_P01 and CPM_SAP_S00 the bases (big-test sap-saves pile/P01.sdb and D19011/S00-26.sdb).
        yield return ("SDB command saves: a combination converted to a nonlinear static case gives SAP2000's own records (CPM_SAP_KIND_CD)", () =>
        {
            var dir = Environment.GetEnvironmentVariable("CPM_SAP_KIND_CD");
            var p01 = Environment.GetEnvironmentVariable("CPM_SAP_P01");
            var s00 = Environment.GetEnvironmentVariable("CPM_SAP_S00");
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir) || string.IsNullOrEmpty(p01) || !File.Exists(p01)) return;
            static Dictionary<string, List<Dictionary<string, string>>> Of(string path) => CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(path)).Text);
            static List<string> Records(byte[] bytes) =>
                SdbEditsTests.Flatten(ProgramModel.Open(ProgramFile.Read(bytes)).Section(1)).Where(l => !SdbEditsTests.FlagLine(l)).ToList();
            string Sap(string name) => Path.Combine(dir, name + ".sdb");
            var failures = new List<string>();
            void Same(string step, string from, string sap, params string[] edits)
            {
                var output = Path.Combine(Path.GetTempPath(), $"cpm-sapcd-{sap}.sdb");
                var r = SdbSave.Save(from, Of(Sap(sap)), output);
                if (!r.Written) { failures.Add($"{step}: refused: {string.Join(" | ", r.Refused.Take(4))}"); return; }
                var made = r.Edits.Where(e => !e.StartsWith("results", StringComparison.Ordinal)).ToList();
                if (!made.SequenceEqual(edits)) failures.Add($"{step}: edits {string.Join("; ", made.Take(6))} (want {string.Join("; ", edits)})");
                var diff = SdbEditsTests.Differences(Records(File.ReadAllBytes(Sap(sap))), Records(File.ReadAllBytes(output)));
                if (diff.Length > 0) failures.Add($"{step} (against {sap}): {diff}");
                File.Delete(output);
            }
            Same("N02 pile: ULT converted", p01, "N02", "convert combination ULT to the nonlinear static case ULT-NL: 1.2 DEAD, 1.7 Live");
            if (!string.IsNullOrEmpty(s00) && File.Exists(s00) && File.Exists(Sap("N03")))
                Same("N03 D19011: Total Dead converted", s00, "N03", "convert combination Total Dead to the nonlinear static case Total Dead-NL: 1 OW, 1 PARTITION, 1 SDL, 1 ST-D");
            if (failures.Count > 0) throw new Exception(string.Join("\n", failures));
        });
        // General reference lines through the General Reference Line tables (SAP2000 26.3, Ahmed's PC, 2026-12-06):
        // sap-kinds-am R01 (two points), sap-kind-cd R03 (three) and R04 (Z 2 at the end), each from the pile model.
        // CPM_SAP_KINDS_AM and CPM_SAP_KIND_CD are the folders, CPM_SAP_P01 the base.
        yield return ("SDB command saves: a general reference line gives SAP2000's own records (CPM_SAP_KIND_CD)", () =>
        {
            var am = Environment.GetEnvironmentVariable("CPM_SAP_KINDS_AM");
            var cd = Environment.GetEnvironmentVariable("CPM_SAP_KIND_CD");
            var p01 = Environment.GetEnvironmentVariable("CPM_SAP_P01");
            if (string.IsNullOrEmpty(cd) || !Directory.Exists(cd) || string.IsNullOrEmpty(p01) || !File.Exists(p01)) return;
            static Dictionary<string, List<Dictionary<string, string>>> Of(string path) => CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(path)).Text);
            // The table import that made these saves also had SAP2000 work out its concrete frame design overwrites again
            // (section item 79, the 12 overwrites of the pile model; the window's own Convert in N02 left them as they
            // were), so they are left out here: the Engine keeps the file's.
            static List<string> Records(byte[] bytes) =>
                SdbEditsTests.Flatten(ProgramModel.Open(ProgramFile.Read(bytes)).Section(1)).Where(l => !SdbEditsTests.FlagLine(l) && !l.StartsWith("#79[", StringComparison.Ordinal)).ToList();
            var failures = new List<string>();
            void Same(string step, string sap, string edit)
            {
                if (!File.Exists(sap)) return;
                var output = Path.Combine(Path.GetTempPath(), $"cpm-sapgrl-{Path.GetFileNameWithoutExtension(sap)}.sdb");
                var r = SdbSave.Save(p01, Of(sap), output);
                if (!r.Written) { failures.Add($"{step}: refused: {string.Join(" | ", r.Refused.Take(4))}"); return; }
                var made = r.Edits.Where(e => !e.StartsWith("results", StringComparison.Ordinal)).ToList();
                if (!made.SequenceEqual([edit])) failures.Add($"{step}: edits {string.Join("; ", made.Take(6))} (want {edit})");
                var diff = SdbEditsTests.Differences(Records(File.ReadAllBytes(sap)), Records(File.ReadAllBytes(output)));
                if (diff.Length > 0) failures.Add($"{step}: {diff}");
                File.Delete(output);
            }
            if (!string.IsNullOrEmpty(am)) Same("R01 two points", Path.Combine(am, "R01.sdb"), "add general reference line BTN REF through 2 points");
            Same("R03 three points", Path.Combine(cd, "R03.sdb"), "add general reference line BTN REF through 3 points");
            Same("R04 Z 2 at the end", Path.Combine(cd, "R04.sdb"), "add general reference line BTN REF through 2 points");
            if (failures.Count > 0) throw new Exception(string.Join("\n", failures));
        });
        // sap-cmd3 (SAP2000 26.3, Ahmed's PC, 2026-12-06): two sections added, then the first (not the last) deleted: frame
        // sections on the pile model (E01) and D19011 (E03), area sections on both (E02, E04). CPM_SAP_CMD3 is the folder.
        yield return ("SDB command saves: a frame or area section that is not the last, deleted, gives SAP2000's own records (CPM_SAP_CMD3)", () =>
        {
            var dir = Environment.GetEnvironmentVariable("CPM_SAP_CMD3");
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            static Dictionary<string, List<Dictionary<string, string>>> Of(string path) => CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(path)).Text);
            static List<string> Records(byte[] bytes) =>
                SdbEditsTests.Flatten(ProgramModel.Open(ProgramFile.Read(bytes)).Section(1)).Where(l => !SdbEditsTests.FlagLine(l)).ToList();
            string Sap(string name) => Path.Combine(dir, name + ".sdb");
            var failures = new List<string>();
            void Same(string step, string from, string sap, params string[] edits)
            {
                var output = Path.Combine(Path.GetTempPath(), $"cpm-sapcmd3-{sap}.sdb");
                var r = SdbSave.Save(from, Of(Sap(sap)), output);
                if (!r.Written) { failures.Add($"{step}: refused: {string.Join(" | ", r.Refused.Take(4))}"); return; }
                var made = r.Edits.Where(e => !e.StartsWith("results", StringComparison.Ordinal)).ToList();
                if (!made.SequenceEqual(edits)) failures.Add($"{step}: edits {string.Join("; ", made.Take(6))} (want {string.Join("; ", edits)})");
                var diff = SdbEditsTests.Differences(Records(File.ReadAllBytes(Sap(sap))), Records(File.ReadAllBytes(output)));
                if (diff.Length > 0) failures.Add($"{step} (against {sap}): {diff}");
                File.Delete(output);
            }
            Same("E01 pile: frame section CPM-DEL1 deleted", Sap("E01b"), "E01c", "delete frame section CPM-DEL1");
            Same("E02 pile: area section CPM-SDEL1 deleted", Sap("E02b"), "E02c", "delete area section CPM-SDEL1");
            Same("E03 D19011: frame section CPM-DEL1 deleted", Sap("E03b"), "E03c", "delete frame section CPM-DEL1");
            Same("E04 D19011: area section CPM-SDEL1 deleted", Sap("E04b"), "E04c", "delete area section CPM-SDEL1");
            if (failures.Count > 0) throw new Exception(string.Join("\n", failures));
        });
        // sap-kinds-am N01 (SAP2000 26.3, Ahmed's PC, 2026-12-06): StaticNonlinear.SetCase ULT-NL on the pile model, its loads
        // DEAD 1.2 and Live 1.7 (combination ULT's) and P-Delta; ULT itself kept. CPM_SAP_KINDS_AM is the folder, CPM_SAP_P01
        // the pile base. Saved by the Engine from SAP2000's own tables, and by the writer's call, record for record.
        yield return ("SDB command saves: a nonlinear static case with P-Delta gives SAP2000's own records (CPM_SAP_KINDS_AM)", () =>
        {
            var dir = Environment.GetEnvironmentVariable("CPM_SAP_KINDS_AM");
            var p01 = Environment.GetEnvironmentVariable("CPM_SAP_P01");
            if (string.IsNullOrEmpty(dir) || !File.Exists(Path.Combine(dir, "N01.sdb")) || string.IsNullOrEmpty(p01) || !File.Exists(p01)) return;
            static List<string> Records(byte[] bytes) =>
                SdbEditsTests.Flatten(ProgramModel.Open(ProgramFile.Read(bytes)).Section(1)).Where(l => !SdbEditsTests.FlagLine(l)).ToList();
            var sap = Path.Combine(dir, "N01.sdb");
            var failures = new List<string>();
            var output = Path.Combine(Path.GetTempPath(), "cpm-sapkinds-N01.sdb");
            var r = SdbSave.Save(p01, CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(sap)).Text), output);
            if (!r.Written) failures.Add("refused: " + string.Join(" | ", r.Refused.Take(4)));
            else
            {
                var made = r.Edits.Where(e => !e.StartsWith("results", StringComparison.Ordinal)).ToList();
                if (!made.SequenceEqual(["add nonlinear static case ULT-NL with P-Delta: 1.2 DEAD, 1.7 Live"])) failures.Add("edits " + string.Join("; ", made));
                var diff = SdbEditsTests.Differences(Records(File.ReadAllBytes(sap)), Records(File.ReadAllBytes(output)));
                if (diff.Length > 0) failures.Add("against N01: " + diff);
                File.Delete(output);
            }
            var m = ProgramModel.Open(ProgramFile.Read(p01));
            var e = new SdbEdits(m);
            e.ClearResults();
            e.AddNonlinearStaticCase("ULT-NL", [("DEAD", 1.2), ("Live", 1.7)]);
            var d = SdbEditsTests.Differences(Records(File.ReadAllBytes(sap)), Records(m.Write()));
            if (d.Length > 0) failures.Add("N01 by the writer's call: " + d);
            var t = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(sap)).Text);
            if (!t.TryGetValue("CASE - STATIC 4 - NONLINEAR PARAMETERS", out var p4) || !p4.Any(x => x["Case"] == "ULT-NL" && x["GeoNonLin"] == "P-Delta")) failures.Add("N01 reads back without ULT-NL's P-Delta");
            try { new SdbEdits(ProgramModel.Open(ProgramFile.Read(p01))).AddNonlinearStaticCase("X", [("DEAD", 1)], "P-Delta plus Large Displacements"); failures.Add("large displacements, in no save, were not refused"); } catch (InvalidDataException) { }
            if (failures.Count > 0) throw new Exception(string.Join("\n", failures));
        });
    }
}
