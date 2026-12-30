using CsiProMax.CsiTables;
using CsiProMax.ProgramFiles;

/// <summary>
/// SAP2000 kinds the .SDB writer adds against SAP2000 26.3's own saves of them (Ahmed's PC, 2026-12-06): each change is
/// written by <see cref="SdbSave"/> into the file before it, and the written file must be SAP2000's save record for
/// record. CPM_SAP_KINDS is the sap-kinds-am folder, CPM_SAP_KIND_ABCM the sap-kind-abcm folder, CPM_SAP_P01 the pile
/// base and CPM_SAP_BIG_MODELB the Model-B base (big-test sap-saves); the saves are not in the public repo.
/// </summary>
static class SdbKindCaptureTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static Dictionary<string, List<Dictionary<string, string>>> Of(string path) => CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(path)).Text);
    /// <summary>The file's records as lines, without the display flags SAP2000 rewrites on opening: those of the objects
    /// the file had, and a reference line's points' ten (0 in R01, the first 1 in S00-C1, saved in another session); and
    /// without the concrete design overwrites, whose hidden bytes SAP2000 rewrote in some sessions with or without the change (R01 and
    /// R02 have the same, the pile base another; its exports of them are the same, 2026-12-30). They are found by their name: they
    /// were record 79 of the layout of 2026-12-06 and are another in each since.</summary>
    static List<string> Records(byte[] bytes)
    {
        var section = ProgramModel.Open(ProgramFile.Read(bytes)).Section(1);
        var overwrites = Overwrites(section);
        return SdbEditsTests.Flatten(section)
            .Where(l => !SdbEditsTests.FlagLine(l) && !l.StartsWith(overwrites, StringComparison.Ordinal) && !System.Text.RegularExpressions.Regex.IsMatch(l, @"^GeneralReferenceLines\[\d+\]\.\w+\[\d+\]\.Shown\[\d+\] = ")).ToList();
    }

    /// <summary>How the lines of the concrete design overwrites start: they have no name of their own, only their number.</summary>
    internal static string Overwrites(Value section) =>
        $"#{section.Items!.FindIndex(v => v.Name is null or "" && v.Items?.Any(x => x.Name == "ConcreteOverwrites") == true)}[";

    /// <summary>Writes SAP2000's save's tables into the file before it and compares the result with the save, record for record.</summary>
    static void Same(List<string> failures, string step, string from, string sap, params string[] edits)
    {
        var output = Path.Combine(Path.GetTempPath(), $"cpm-sapkind-{Path.GetFileNameWithoutExtension(sap)}.sdb");
        var r = SdbSave.Save(from, Of(sap), output);
        if (!r.Written) { failures.Add($"{step}: refused: {string.Join(" | ", r.Refused.Take(4))}"); return; }
        var made = r.Edits.Where(e => !e.StartsWith("results", StringComparison.Ordinal)).ToList();
        if (!made.SequenceEqual(edits)) failures.Add($"{step}: edits {string.Join("; ", made.Take(6))} (want {string.Join("; ", edits)})");
        var diff = SdbEditsTests.Differences(Records(File.ReadAllBytes(sap)), Records(File.ReadAllBytes(output)));
        if (diff.Length > 0) failures.Add($"{step} (against {Path.GetFileName(sap)}): {diff}");
        File.Delete(output);
    }

    /// <summary>The rows of the tables whose names start with <paramref name="prefix"/>, as text, for comparing the read-back with SAP2000's export.</summary>
    static List<string> Rows(Dictionary<string, List<Dictionary<string, string>>> tables, string prefix) =>
        tables.Where(t => t.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).OrderBy(t => t.Key, StringComparer.Ordinal)
            .SelectMany(t => t.Value.Select(r => t.Key + ": " + string.Join("  ", r.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value)))).ToList();

    public static IEnumerable<(string Name, Action Body)> All()
    {
        // A general reference line added and deleted on a model built from the layouts: the line and its developed
        // elevation go in, the tables read it back, and deleting it gives the file's bytes back (as R02 gave P01's).
        yield return ("SDB kinds: a general reference line added, read back and deleted on the test model", () =>
        {
            var bytes = SdbEditsTests.Model();
            var m = ProgramModel.Open(ProgramFile.Read(bytes));
            var e = new SdbEdits(m);
            e.AddReferenceLine("RL1", 0, 0, 3, 4, 3);
            var written = m.Write();
            var t = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(written)).Text);
            var g = t.GetValueOrDefault("GENERAL REFERENCE LINE 01 - GENERAL") ?? [];
            Check(g.Count == 1 && g[0]["GRLName"] == "RL1" && g[0]["DiscLength"] == "3" && g[0]["DiscAngle"] == "5" && g[0]["Color"] == "Magenta" && g[0]["Visible"] == "Yes", "01: " + string.Join("; ", Rows(t, "GENERAL REFERENCE")));
            var p = t.GetValueOrDefault("GENERAL REFERENCE LINE 02 - PLAN POINTS") ?? [];
            Check(p.Count == 2 && p[1]["X"] == "3" && p[1]["Y"] == "4", "02: " + string.Join("; ", Rows(t, "GENERAL REFERENCE")));
            var z = t.GetValueOrDefault("GENERAL REFERENCE LINE 03 - ELEVATION POINTS") ?? [];
            Check(z.Count == 2 && z[0]["S"] == "0" && z[1]["S"] == "5" && z[1]["Z"] == "0", "03: " + string.Join("; ", Rows(t, "GENERAL REFERENCE")));
            try { e.AddReferenceLine("RL1", 0, 0, 1, 0, 3); throw new Exception("the same name twice was not refused"); } catch (InvalidDataException) { }
            var again = ProgramModel.Open(ProgramFile.Read(written));
            new SdbEdits(again).DeleteReferenceLine("RL1");
            Check(again.Write().AsSpan().SequenceEqual(ProgramModel.Open(ProgramFile.Read(bytes)).Write()), "deleting the line did not give the file's bytes back");
        });
        // The second line's elevation is the second reference line's, along its own way (DD2 of 2026-12-23: GR1 to GR30 have 1 to 29).
        yield return ("SDB kinds: a second general reference line's elevation keeps its own number and direction", () =>
        {
            var m = ProgramModel.Open(ProgramFile.Read(SdbEditsTests.Model()));
            var e = new SdbEdits(m);
            e.AddReferenceLine("RL1", 0, 0, 5, 0, 3);
            e.AddReferenceLine("RL2", 0, 0, 3, 4, 3);
            var made = m.Section(1).Field("DevelopedElevations")!.Items!.TakeLast(2).ToList();
            Check(made[0].Items![3].Number == 1 && made[1].Items![3].Number == 2, $"the elevations are of lines {made[0].Items![3].Number} and {made[1].Items![3].Number}");
            var way = made[1].Items![11].Items!;
            Check(Math.Abs(way[0].Double - 0.6) < 1e-12 && Math.Abs(way[1].Double - 0.8) < 1e-12, $"RL2's elevation runs {way[0].Double}, {way[1].Double}");
        });
        // A line of three straight plan points is written (sap-kind-cd R03 showed SAP2000's record), as the two-point one is.
        yield return ("SDB kinds: a general reference line of three points is written, as a straight one is", () =>
        {
            var source = Path.Combine(Path.GetTempPath(), "cpm-sapkind-model.sdb");
            var output = Path.Combine(Path.GetTempPath(), "cpm-sapkind-out.sdb");
            File.WriteAllBytes(source, SdbEditsTests.Model());
            Dictionary<string, List<Dictionary<string, string>>> With(params double[][] plan)
            {
                var now = Of(source);
                now["GENERAL REFERENCE LINE 01 - GENERAL"] = [new() { ["GRLName"] = "BTN REF", ["CoordSys"] = "GLOBAL", ["DiscLength"] = "3", ["DiscAngle"] = "5", ["Color"] = "Magenta", ["Visible"] = "Yes" }];
                now["GENERAL REFERENCE LINE 02 - PLAN POINTS"] = plan.Select(q => new Dictionary<string, string> { ["GRLName"] = "BTN REF", ["X"] = q[0].ToString(System.Globalization.CultureInfo.InvariantCulture), ["Y"] = q[1].ToString(System.Globalization.CultureInfo.InvariantCulture), ["CurveType"] = "None" }).ToList();
                var s = 0.0;
                now["GENERAL REFERENCE LINE 03 - ELEVATION POINTS"] = plan.Select((q, i) =>
                {
                    if (i > 0) s += Math.Sqrt(Math.Pow(q[0] - plan[i - 1][0], 2) + Math.Pow(q[1] - plan[i - 1][1], 2));
                    return new Dictionary<string, string> { ["GRLName"] = "BTN REF", ["S"] = s.ToString(System.Globalization.CultureInfo.InvariantCulture), ["Z"] = "0", ["CurveType"] = "None" };
                }).ToList();
                return now;
            }
            var bent = SdbSave.Save(source, With([0, 0], [3, 0], [3, 3]), output);
            Check(bent.Written && bent.Edits.Contains("add general reference line BTN REF through 3 points"), "three points: " + string.Join(" | ", bent.Refused.Concat(bent.Edits)));
            var straight = SdbSave.Save(source, With([1, 28.755], [6, 28.755]), output);
            Check(straight.Written && straight.Edits.Contains("add general reference line BTN REF from (1, 28.755) to (6, 28.755)"), "straight: " + string.Join(" | ", straight.Refused.Concat(straight.Edits)));
            File.Delete(source); File.Delete(output);
        });

        // A new tendon the saves did not show (a parabola, as set_cable_tendon_shape gives) is refused by name, its rows
        // not named one by one.
        yield return ("SDB kinds: a new parabola tendon is planned (its shape no longer refused)", () =>
        {
            var source = Path.Combine(Path.GetTempPath(), "cpm-sapkind-tendon.sdb");
            var output = Path.Combine(Path.GetTempPath(), "cpm-sapkind-tendon-out.sdb");
            File.WriteAllBytes(source, SdbEditsTests.Model());
            var now = Of(source);
            static Dictionary<string, string> R(params string[] kv) { var d = new Dictionary<string, string>(); for (var i = 0; i < kv.Length; i += 2) d[kv[i]] = kv[i + 1]; return d; }
            now["CONNECTIVITY - TENDON"] = [R("Tendon", "BTN TEN", "JointI", "7", "JointJ", "8")];
            now["TENDON SECTION ASSIGNMENTS"] = [R("Tendon", "BTN TEN", "TendonSect", "T1")];
            now["TENDON LAYOUT DATA 01 - GENERAL"] = [R("Tendon", "BTN TEN", "MaxDiscLen", "1.524", "LoadGroup", "ALL")];
            now["TENDON LAYOUT DATA 02 - SEGMENTS"] = [R("Tendon", "BTN TEN", "SegType", "Start of Tendon", "XGlobal", "0", "YGlobal", "0", "ZGlobal", "3"),
                R("Tendon", "BTN TEN", "SegType", "Parabola Intermediate Point", "XGlobal", "3", "YGlobal", "0", "ZGlobal", "2.8"), R("Tendon", "BTN TEN", "SegType", "Parabola End Point", "XGlobal", "6", "YGlobal", "0", "ZGlobal", "3")];
            var r = SdbSave.Save(source, now, output);
            // A parabola is written now (sap-tendon-shapes, Ehab 2026-12-07): this test model has no tendon section T1, so the
            // save says that, not the tendon's shape.
            Check(!r.Written && r.Refused.Count == 1 && r.Refused[0].Contains("no tendon section T1", StringComparison.Ordinal) && !r.Refused[0].Contains("only a tendon", StringComparison.Ordinal), string.Join("; ", r.Refused));
            File.Delete(source);
        });
        // Parabola, sloping and three-segment tendons (sap-tendon-shapes P1-P3, made from the pile model with TEN1 as P01-B1
        // made it): the Engine's save of each, from P01-B1, is SAP2000's own file record for record (Ehab 2026-12-07).
        if (Environment.GetEnvironmentVariable("CPM_SAP_TENDON_SHAPES") is { Length: > 0 } shapes && Environment.GetEnvironmentVariable("CPM_SAP_KIND_ABCM") is { Length: > 0 } abcmShapes)
            yield return ("SDB kinds: parabola, sloping and three-segment tendons give SAP2000's own records (CPM_SAP_TENDON_SHAPES)", () =>
            {
                var failures = new List<string>();
                foreach (var (file, edits) in new[] { ("P1", new[] { "add joint 7293 at (46, 30, 20)", "add tendon TP1 from 2 to 7293 (TEN1, 2 segments)" }),
                    ("P2", new[] { "add joint 7293 at (46, 30, 21.5)", "add tendon TS1 from 2 to 7293 (TEN1)" }),
                    ("P3", new[] { "add joint 7293 at (49, 30, 20)", "add tendon TM1 from 2 to 7293 (TEN1, 3 segments)" }) })
                {
                    // TEN1's colour is SAP2000's pick of the session (RED in B1, another in each shape save): the base takes
                    // the save's, so the tendon alone is compared.
                    static List<Value> Tendons(ProgramModel pm) => SdbEdits.PlacesAfter(pm.Section(1), "LinkProperties").SelectMany(p => p.Items ?? []).First(x => x.Name == "TendonSections").Items!;
                    var baseModel = ProgramModel.Open(Path.Combine(abcmShapes, "P01-B1-tendon-section.sdb"));
                    var saved = ProgramModel.Open(Path.Combine(shapes, file + ".sdb"));
                    var (mine, theirs) = (Tendons(baseModel).First(t => t.Field("Name")?.Text == "TEN1"), Tendons(saved).First(t => t.Field("Name")?.Text == "TEN1"));
                    mine.Field("Color")!.Number = theirs.Field("Color")!.Number;
                    var from = Path.Combine(Path.GetTempPath(), $"cpm-tendon-base-{file}.sdb");
                    baseModel.Write(from);
                    // A parabola's points carry SAP2000's own last-digit rounding (its arc length differs in the 16th
                    // digit): P1 is written and proven field by field to 10^-12 (SdbTendonShapeTests); the straight ones
                    // are the save's bytes.
                    if (file == "P1")
                    {
                        var r = SdbSave.Save(from, Of(Path.Combine(shapes, file + ".sdb")), Path.Combine(Path.GetTempPath(), "cpm-tendon-P1-out.sdb"));
                        if (!r.Written || !r.Edits.Where(e => !e.StartsWith("results", StringComparison.Ordinal)).SequenceEqual(edits)) failures.Add($"P1: {string.Join(" | ", r.Refused.Concat(r.Edits).Take(4))}");
                    }
                    else Same(failures, file, from, Path.Combine(shapes, file + ".sdb"), edits);
                    File.Delete(from);
                }
                Check(failures.Count == 0, string.Join(" || ", failures));
            });
        // sap-kinds-am T01 (Model-B: joint 26 at (12.8, 10.8, 18.4), then TX1 from 8240 to it, 6T22(BEAM), Start of Tendon and
        // Linear) and sap-kind-abcm P01-B2 (pile model after P01-B1's TEN1: joint 7293 at (42, 30, 20), TX1 from 2 to it).
        // T02 (T01's TX1 made a parabola through a third point) is a change no save shows how to cut, so it stayed
        // refused until S4a (2026-12-22) showed it; the points of T02 are Tendon Data's own cut (each half in two), the Engine's are the
        // tables' (SdbEdits.SetTendonShape), so its four tables are compared and not its records.
        yield return ("SDB kinds: a straight tendon drawn gives SAP2000's own records (CPM_SAP_KINDS, CPM_SAP_KIND_ABCM)", () =>
        {
            var kinds = Environment.GetEnvironmentVariable("CPM_SAP_KINDS");
            var abcm = Environment.GetEnvironmentVariable("CPM_SAP_KIND_ABCM");
            var p01 = Environment.GetEnvironmentVariable("CPM_SAP_P01");
            var modelB = Environment.GetEnvironmentVariable("CPM_SAP_BIG_MODELB");
            var failures = new List<string>();
            if (!string.IsNullOrEmpty(kinds) && Directory.Exists(kinds) && File.Exists(modelB))
            {
                Same(failures, "T01 tendon", modelB!, Path.Combine(kinds, "T01.sdb"), "add joint 26 at (12.8, 10.8, 18.4)", "add tendon TX1 from 8240 to 26 (6T22(BEAM))");
                var t02 = Path.Combine(Path.GetTempPath(), "cpm-sapkind-T02.sdb");
                var parabola = SdbSave.Save(Path.Combine(kinds, "T01.sdb"), Of(Path.Combine(kinds, "T02.sdb")), t02);
                if (!parabola.Written || !parabola.Edits.Contains("tendon TX1: a new shape of 2 segments")) failures.Add("T02 parabola: " + string.Join("; ", parabola.Refused.Concat(parabola.Edits)));
                // The read-back gives SAP2000's own export of TX1.
                foreach (var (step, file) in new[] { ("T01", Path.Combine(kinds, "T01.sdb")), ("T02", t02) })
                foreach (var table in new[] { "CONNECTIVITY - TENDON", "TENDON SECTION ASSIGNMENTS", "TENDON LAYOUT DATA 01 - GENERAL", "TENDON LAYOUT DATA 02 - SEGMENTS" })
                {
                    static IEnumerable<string> Tx1(Dictionary<string, List<Dictionary<string, string>>> t, string table) =>
                        (t.GetValueOrDefault(table) ?? []).Where(r => r.GetValueOrDefault("Tendon") == "TX1").Select(r => string.Join("  ", r.Where(kv => kv.Key is not ("GUID" or "LoadGroup")).OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value)));
                    var want = Tx1(CsiTableText.Parse(File.ReadAllText(Path.Combine(kinds, step + ".$2k"))), table).ToList();
                    var got = Tx1(Of(file), table).ToList();
                    if (want.Count == 0 || !want.SequenceEqual(got)) failures.Add($"{step} read-back {table}: {string.Join(" | ", got)} (SAP2000: {string.Join(" | ", want)})");
                }
            }
            if (!string.IsNullOrEmpty(abcm) && Directory.Exists(abcm))
                Same(failures, "P01-B2 tendon", Path.Combine(abcm, "P01-B1-tendon-section.sdb"), Path.Combine(abcm, "P01-B2-tendon.sdb"), "add joint 7293 at (42, 30, 20)", "add tendon TX1 from 2 to 7293 (TEN1)");
            if (failures.Count > 0) throw new Exception(string.Join("\n", failures));
        });

        // sap-kinds-am R01 (pile model, the General Reference Line tables imported: BTN REF from (1, 28.755) to (6, 28.755))
        // and R02 (from R01, the three tables emptied); sap-kind-abcm S00-C1 (the same line on Model-B).
        yield return ("SDB kinds: a general reference line added and deleted gives SAP2000's own records (CPM_SAP_KINDS, CPM_SAP_KIND_ABCM)", () =>
        {
            var kinds = Environment.GetEnvironmentVariable("CPM_SAP_KINDS");
            var abcm = Environment.GetEnvironmentVariable("CPM_SAP_KIND_ABCM");
            var p01 = Environment.GetEnvironmentVariable("CPM_SAP_P01");
            var modelB = Environment.GetEnvironmentVariable("CPM_SAP_BIG_MODELB");
            var failures = new List<string>();
            const string add = "add general reference line BTN REF from (1, 28.755) to (6, 28.755)";
            if (!string.IsNullOrEmpty(kinds) && Directory.Exists(kinds) && File.Exists(p01))
            {
                var r01 = Path.Combine(kinds, "R01.sdb");
                Same(failures, "R01 add", p01!, r01, add);
                Same(failures, "R02 delete", r01, Path.Combine(kinds, "R02.sdb"), "delete general reference line BTN REF");
                // The overwrites are left out above: SAP2000's two saves of the session, with the line and without, have the same.
                var all = (string f) => { var section = ProgramModel.Open(ProgramFile.Read(Path.Combine(kinds, f))).Section(1); return SdbEditsTests.Flatten(section).Where(l => l.StartsWith(Overwrites(section), StringComparison.Ordinal)).ToList(); };
                if (all("R01.sdb").Count == 0 || !all("R01.sdb").SequenceEqual(all("R02.sdb"))) failures.Add("the concrete design overwrites differ between R01 and R02");
                // The read-back gives SAP2000's own export of the line.
                var want = Rows(CsiTableText.Parse(File.ReadAllText(Path.Combine(kinds, "R01.$2k"))), "GENERAL REFERENCE LINE 0");
                var got = Rows(Of(r01), "GENERAL REFERENCE LINE 0");
                if (!want.SequenceEqual(got)) failures.Add("R01 read-back: " + string.Join(" | ", got.Except(want).Take(4)) + " (SAP2000: " + string.Join(" | ", want.Except(got).Take(4)) + ")");
            }
            if (!string.IsNullOrEmpty(abcm) && Directory.Exists(abcm) && File.Exists(modelB))
                Same(failures, "S00-C1 add", modelB!, Path.Combine(abcm, "S00-C1-refline.sdb"), add);
            if (failures.Count > 0) throw new Exception(string.Join("\n", failures));
        });

        // sap-kind-cd R03 (pile model, BTN REF through (1, 28.755), (6, 28.755), (6, 33.755): SAP2000 keeps the last S as
        // 10.000000000000004, the summed plan lengths) and R04 (the two-point line rising to Z 2 at its end).
        yield return ("SDB kinds: a general reference line of three points, and one with Z, gives SAP2000's own records (CPM_SAP_KIND_CD)", () =>
        {
            var cd = Environment.GetEnvironmentVariable("CPM_SAP_KIND_CD");
            var p01 = Environment.GetEnvironmentVariable("CPM_SAP_P01");
            if (string.IsNullOrEmpty(cd) || !Directory.Exists(cd) || !File.Exists(p01)) return;
            var failures = new List<string>();
            Same(failures, "R03 three points", p01!, Path.Combine(cd, "R03.sdb"), "add general reference line BTN REF through 3 points");
            Same(failures, "R04 Z 2", p01!, Path.Combine(cd, "R04.sdb"), "add general reference line BTN REF through 2 points");
            foreach (var f in new[] { "R03", "R04" })
            {
                var output = Path.Combine(Path.GetTempPath(), "cpm-sapkind-rb.sdb");
                SdbSave.Save(p01!, Of(Path.Combine(cd, f + ".sdb")), output);
                var want = Rows(CsiTableText.Parse(File.ReadAllText(Path.Combine(cd, f + ".$2k"))), "GENERAL REFERENCE LINE 0");
                var got = Rows(Of(output), "GENERAL REFERENCE LINE 0");
                if (!want.SequenceEqual(got)) failures.Add(f + " read-back: " + string.Join(" | ", got.Except(want).Take(4)) + " (SAP2000: " + string.Join(" | ", want.Except(got).Take(4)) + ")");
                File.Delete(output);
            }
            if (failures.Count > 0) throw new Exception(string.Join("\n", failures));
        });
    }
}
