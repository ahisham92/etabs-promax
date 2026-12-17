using CsiProMax.Assistant;
using CsiProMax.Assistant.Tools;
using System.Buffers.Binary;
using System.Globalization;
using System.Text.RegularExpressions;
using CsiProMax.CsiTables;
using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// SAP2000 solids written into the .SDB (SdbEdits.Solids): a solid property set, solids added at new joints and on an
/// area's joints, an edge constraint, a solid deleted, against SAP2000 26.3's own saves of each (sap-kinds-am S01 to S06,
/// Ahmed's PC, 2026-12-06). CPM_SAP_KINDS is the sap-kinds-am folder and CPM_SAP_P01 the pile base (big-test
/// sap-saves/pile/P01.sdb); the saves are not in the public repo. The plain tests run on the test model.
/// </summary>
static class SdbSolidTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static readonly Regex Share = new(@"^Solids\[(\d+)\]\.(Weights|Centre)\[\d+\] = ([0-9A-F]{16})$");
    static readonly Regex Flags = new(@"^Solids\[(\d+)\]\.(15|16)\[\d+\] = ");
    static readonly Regex JointFlags = new(@"^Points\[(\d+)\]\.(20|21)\[\d+\] = ");

    /// <summary>The file's lines as SdbEditsTests compares them, less the display flags of the solids that were there
    /// before and of the joints that were there before (SAP2000 rewrites them on opening: S04 and S05 turned solid 1's first
    /// flag to 0, S05 joint 7293's), with
    /// each joint volume and centre value apart: those are compared to 1e-14 of their size (SolidGeometry comes within
    /// two units in the last place of SAP2000's own).</summary>
    static (List<string> Lines, Dictionary<string, double> Shares) Records(byte[] bytes, int solidsBefore, int jointsBefore)
    {
        var lines = new List<string>();
        var shares = new Dictionary<string, double>();
        foreach (var l in SdbEditsTests.Flatten(ProgramModel.Open(ProgramFile.Read(bytes)).Section(1)).Where(l => !SdbEditsTests.FlagLine(l)))
        {
            if (Flags.Match(l) is { Success: true } f && int.Parse(f.Groups[1].Value, CultureInfo.InvariantCulture) < solidsBefore) continue;
            if (JointFlags.Match(l) is { Success: true } jf && int.Parse(jf.Groups[1].Value, CultureInfo.InvariantCulture) < jointsBefore) continue;
            if (Share.Match(l) is { Success: true } s) { shares[l[..l.IndexOf(" = ", StringComparison.Ordinal)]] = BinaryPrimitives.ReadDoubleLittleEndian(Convert.FromHexString(s.Groups[3].Value)); continue; }
            lines.Add(l);
        }
        return (lines, shares);
    }

    static string Compare(byte[] sap, byte[] engine, int solidsBefore, int jointsBefore)
    {
        var (a, sa) = Records(sap, solidsBefore, jointsBefore);
        var (b, sb) = Records(engine, solidsBefore, jointsBefore);
        var diff = SdbEditsTests.Differences(a, b);
        var off = sa.Where(kv => !sb.TryGetValue(kv.Key, out var v) || Math.Abs(v - kv.Value) > 1e-14 * Math.Max(1, Math.Abs(kv.Value))).Select(kv => $"{kv.Key} {kv.Value:R} vs {sb.GetValueOrDefault(kv.Key):R}").ToList();
        if (sa.Count != sb.Count) off.Add($"{sa.Count} joint volume and centre values in SAP2000's save, {sb.Count} in the Engine's");
        return diff + (off.Count > 0 ? "\n  " + string.Join("\n  ", off.Take(8)) : "");
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        // Every-command rerun 2026-12-15: assign_sap_object_data kind=solid gives a solid property with no material angles,
        // which SAP2000 takes as 0; the save stopped at "MatAngleA is not a number ()".
        if (Environment.GetEnvironmentVariable("CPM_SAP_P01") is { Length: > 0 } p01a && File.Exists(p01a))
            yield return ("SDB solids: a solid property with its material angles left out is written as 0 (CPM_SAP_P01)", () =>
            {
                var work = Path.Combine(Path.GetTempPath(), "cpm-solidprop-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
                File.Copy(p01a, work);
                try
                {
                    var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs((CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model);
                    var material = engine.Model.Materials.First(m => m.IsConcrete).Name;
                    CsiProMax.Assistant.Tools.HandModel.Tools["define_table_rows"].Invoke(System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(new { table = "Solid Property Definitions", name = "CPM-SOLID", rows = new[] { new Dictionary<string, string> { ["Material"] = material } } })).RootElement, engine);
                    var r = SdbSave.Save(work, engine.Model, work);
                    if (!r.Written) throw new Exception("not written: " + string.Join("; ", r.Refused));
                    var back = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(work)).Text)["SOLID PROPERTY DEFINITIONS"].Single(x => x.GetValueOrDefault("SolidProp") == "CPM-SOLID");
                    if (back.GetValueOrDefault("Material") != material || back.GetValueOrDefault("MatAngleA") != "0") throw new Exception("read back: " + string.Join(" ", back.Select(kv => kv.Key + "=" + kv.Value)));
                }
                finally { File.Delete(work); }
            });
        yield return ("SDB solids: joint volumes and centre of a brick, in either corner order; a flat one is refused", () =>
        {
            double[][] box = [[100, 100, 0], [101, 100, 0], [100, 101, 0], [101, 101, 0], [100, 100, 1], [101, 100, 1], [100, 101, 1], [101, 101, 1]];
            var (w, c) = SdbEdits.SolidGeometry(box);
            Check(w.All(v => Math.Abs(v - 0.125) < 1e-15), "an eighth of 1 m3 at each joint: " + string.Join(" ", w));
            Check(Math.Abs(c[0] - 100.5) < 1e-12 && Math.Abs(c[1] - 100.5) < 1e-12 && Math.Abs(c[2] - 0.5) < 1e-12, "centre (100.5, 100.5, 0.5)");
            var (m, _) = SdbEdits.SolidGeometry([.. box.Skip(4), .. box.Take(4)]);
            Check(m.All(v => Math.Abs(v - 0.125) < 1e-15), "top and bottom swapped: the same volumes");
            try { SdbEdits.SolidGeometry(box.Select(p => new[] { p[0], p[1], 0.0 }).ToArray()); throw new Exception("a flat solid was not refused"); }
            catch (InvalidDataException x) when (x.Message.Contains("no volume", StringComparison.Ordinal)) { }
        });

        yield return ("SDB solids: a solid added on eight joints, its edge constraint turned on, then deleted, read back as SAP2000's tables", () =>
        {
            var m = ProgramModel.Open(ProgramFile.Read(SdbEditsTests.Model()));
            var sp = SdbEditsTests.Rec("SOLIDPROPERTYARRAY", 1);
            SdbEditsTests.Txt(sp.Field("Name")!, "SOLID1");
            sp.Field("IncompatibleModes")!.Number = 1;
            sp.Field("Material")!.Number = 1;
            m.Section(1).Field("SolidProperties")!.Items = [sp];
            m.Section(1).Field("SolidProperties")!.Columns = 1;
            m.Section(1).Field("SolidProperties")!.Rows = 1;
            var e = new SdbEdits(m);
            try { e.SetSolidProperty("SOLID2", "NO SUCH MATERIAL", 65280); throw new Exception("a material the model has not got was not refused"); } catch (InvalidDataException) { }
            Check(e.AddSolid(["1", "2", "4", "5", "7", "8", "10", "11"], "SOLID1") == "1", "solid 1");
            try { e.AddSolid(["1", "2", "4", "5", "7", "8", "10"], "SOLID1"); throw new Exception("seven joints were not refused"); } catch (ArgumentException) { }
            try { e.AddSolid(["1", "2", "4", "5", "1", "2", "4", "5"], "SOLID1"); throw new Exception("a joint named twice was not refused"); } catch (ArgumentException) { }
            var back = ProgramModel.Open(ProgramFile.Read(m.Write()));
            var t = CsiTableText.Parse(SdbModel.S2k(back.Section(1), "SAP2000", "26.3.0").Text);
            var row = t["CONNECTIVITY - SOLID"].Single();
            Check(row["Solid"] == "1" && row["Joint1"] == "1" && row["Joint4"] == "5" && row["Joint8"] == "11", "connectivity 1 2 4 5 7 8 10 11");
            Check(t["SOLID PROPERTY ASSIGNMENTS"].Single()["SolidProp"] == "SOLID1", "property SOLID1");
            Check(!t.ContainsKey("SOLID EDGE CONSTRAINT ASSIGNMENTS"), "no edge constraint row while it is off");
            var solid = back.Section(1).Field("Solids")!.Items!.Single();
            Check(Math.Abs(solid.Field("Weights")!.Items!.Sum(v => v.Double) - 108) < 1e-9, "6 x 6 x 3 m shared by the joints");
            var joint1 = back.Section(1).Field("Points")!.Items![0].Items!;
            Check(joint1[35].Items!.Last().Number == 6 && joint1[36].Items!.Last().Number == 1, "joint 1 lists solid 1 (kind 6)");

            var e2 = new SdbEdits(back);
            e2.SetSolidEdgeConstraint("1", true);
            var t2 = CsiTableText.Parse(SdbModel.S2k(back.Section(1), "SAP2000", "26.3.0").Text);
            Check(t2["SOLID EDGE CONSTRAINT ASSIGNMENTS"].Single()["Constrained"] == "Yes", "edge constraint on");
            e2.DeleteSolid("1");
            var after = ProgramModel.Open(ProgramFile.Read(back.Write()));
            Check(after.Section(1).Field("Solids")!.Items is null, "no solid left");
            Check(after.Section(1).Field("Points")!.Items!.Count == 12, "the joints stay: they have frames");
            Check(after.Section(1).Field("Points")!.Items![0].Items![35].Items!.All(v => v.Number != 6), "joint 1 lists no solid");
        });

        yield return ("SDB command saves: a solid property, solids at new joints and on an area's joints, an edge constraint and a delete give SAP2000's own records (CPM_SAP_KINDS)", () =>
        {
            var dir = Environment.GetEnvironmentVariable("CPM_SAP_KINDS");
            var p01 = Environment.GetEnvironmentVariable("CPM_SAP_P01");
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir) || string.IsNullOrEmpty(p01) || !File.Exists(p01)) return;
            static Dictionary<string, List<Dictionary<string, string>>> Of(string path) => CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(path)).Text);
            string Sap(string name) => Path.Combine(dir, name + ".sdb");
            var failures = new List<string>();
            void Same(string step, string from, string sap, int solidsBefore, params string[] solidEdits)
            {
                var output = Path.Combine(Path.GetTempPath(), $"cpm-sapsolid-{sap}.sdb");
                var r = SdbSave.Save(from, Of(Sap(sap)), output);
                if (!r.Written) { failures.Add($"{step}: refused: {string.Join(" | ", r.Refused.Take(4))}"); return; }
                var made = r.Edits.Where(e => e.Contains("solid", StringComparison.Ordinal)).ToList();
                if (!made.SequenceEqual(solidEdits)) failures.Add($"{step}: edits {string.Join("; ", made)} (want {string.Join("; ", solidEdits)})");
                var diff = Compare(File.ReadAllBytes(Sap(sap)), File.ReadAllBytes(output), solidsBefore, ProgramModel.Open(ProgramFile.Read(from)).Section(1).Field("Points")!.Items!.Count);
                if (diff.Length > 0) failures.Add($"{step} (against {sap}): {diff}");
                File.Delete(output);
            }
            // S01: PropSolid.SetProp("SOLID1", 35/45, ...) on the pile model, whose Solid1 it renames in place.
            Same("S01 solid property SOLID1", p01, "S01", 0, "set solid property SOLID1 of 35/45");
            // S03: a solid whose bottom is area 62's joints and top four new joints; S04: a second on its top face.
            Same("S03 solid on area 62's joints", Sap("S01"), "S03", 0, "add solid 1 on joints 138 154 156 155 7293 7294 7295 7296, SOLID1");
            Same("S04 second solid on the first's top", Sap("S03"), "S04", 1, "add solid 2 on joints 7293 7294 7295 7296 7297 7298 7299 7300, SOLID1");
            // S05: the edge constraint on; S06: the solid deleted, and the four joints made with it.
            Same("S05 edge constraint", Sap("S03"), "S05", 1, "solid 1: edge constraint on");
            Same("S06 solid deleted", Sap("S05"), "S06", 1, "delete solid 1");

            // S02: eight joints added on their own (PointObj.AddCartesian, -1 in field 16), then SolidObj.AddByPoint: the
            // writer's own calls in SAP2000's order (a save of tables cannot tell joints added alone from joints drawn with it).
            var m = ProgramModel.Open(ProgramFile.Read(Sap("S01")));
            var e = new SdbEdits(m);
            var joints = new List<string>();
            foreach (var z in new[] { 0.0, 1 }) foreach (var y in new[] { 100.0, 101 }) foreach (var x in new[] { 100.0, 101 }) joints.Add(e.AddJoint(x, y, z));
            Check(string.Join(" ", joints) == "7293 7294 7295 7296 7297 7298 7299 7300", "joints 7293 to 7300: " + string.Join(" ", joints));
            e.AddSolid(joints, "SOLID1");
            var d = Compare(File.ReadAllBytes(Sap("S02")), m.Write(), 0, 7292);
            if (d.Length > 0) failures.Add("S02 by the writer's calls: " + d);
            if (failures.Count > 0) throw new Exception(string.Join("\n", failures));
        });

        // P19b (pc-captures/sap-forms/P19, SAP2000 26.3, 2026-12-16): P15b plus PropSolid.SetProp("CPM-SOL", A992Fy50, 0, 0, 0,
        // True) and SolidObj.AddByCoord of solid CPM-S1, a 1 m cube at (900, 0, 0), saved. The Engine's save of P19b's own
        // tables onto P15b must give P19b's records (the row "sdb option: assign_sap_object_data kind=solid", 2026-12-16).
        if (Environment.GetEnvironmentVariable("CPM_SAP_P19") is { Length: > 0 } p19 && File.Exists(Path.Combine(p19, "P19b", "P19b.sdb"))
            && Environment.GetEnvironmentVariable("CPM_SAP_P15") is { Length: > 0 } p15 && File.Exists(Path.Combine(p15, "P15b", "P15b.sdb")))
            yield return ("SDB command saves: solid property CPM-SOL and solid CPM-S1 on P15b give P19b's records (CPM_SAP_P19, CPM_SAP_P15)", () =>
            {
                var from = Path.Combine(p15, "P15b", "P15b.sdb");
                var sap = Path.Combine(p19, "P19b", "P19b.sdb");
                var output = Path.Combine(Path.GetTempPath(), "cpm-sapsolid-P19b-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
                try
                {
                    var r = SdbSave.Save(from, CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(sap)).Text), output);
                    if (!r.Written) throw new Exception("refused: " + string.Join(" | ", r.Refused.Take(4)));
                    var made = r.Edits.Where(e => e.Contains("solid", StringComparison.Ordinal)).ToList();
                    Check(made.Count == 2 && made[0] == "add solid property CPM-SOL of A992Fy50" && made[1].StartsWith("add solid CPM-S1 on joints ", StringComparison.Ordinal) && made[1].EndsWith(", CPM-SOL", StringComparison.Ordinal),
                        "edits " + string.Join("; ", made));
                    var before = ProgramModel.Open(ProgramFile.Read(from)).Section(1);
                    var diff = Compare(File.ReadAllBytes(sap), File.ReadAllBytes(output), before.Field("Solids")?.Items?.Count ?? 0, before.Field("Points")!.Items!.Count);
                    if (diff.Length > 0) throw new Exception(diff);
                    var back = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(output)).Text);
                    Check(back["SOLID PROPERTY DEFINITIONS"].Any(x => x["SolidProp"] == "CPM-SOL" && x["Material"] == "A992Fy50"), "CPM-SOL of A992Fy50 reads back");
                    Check(back["SOLID PROPERTY ASSIGNMENTS"].Any(x => x["Solid"] == "CPM-S1" && x["SolidProp"] == "CPM-SOL"), "CPM-S1 of CPM-SOL reads back");
                }
                finally { File.Delete(output); }
            });

        // P20b (pc-captures/sap-forms/P20, SAP2000 26.3, 2026-12-16): P19b plus PropSolid.SetProp("CPM-SOL2", A992Fy50, ...,
        // True) and SolidObj.SetProperty("CPM-S1", "CPM-SOL2"), saved. The Engine's save of P20b's own tables onto P19b must give
        // P20b's records (the row "sdb option: assign_sap_object_data kind=solid" changes an existing solid's property).
        if (Environment.GetEnvironmentVariable("CPM_SAP_P20") is { Length: > 0 } p20 && File.Exists(Path.Combine(p20, "P20b", "P20b.sdb"))
            && Environment.GetEnvironmentVariable("CPM_SAP_P19") is { Length: > 0 } p19b && File.Exists(Path.Combine(p19b, "P19b", "P19b.sdb")))
            yield return ("SDB command saves: solid CPM-S1 given new property CPM-SOL2 on P19b gives P20b's records (CPM_SAP_P20, CPM_SAP_P19)", () =>
            {
                var from = Path.Combine(p19b, "P19b", "P19b.sdb");
                var sap = Path.Combine(p20, "P20b", "P20b.sdb");
                var output = Path.Combine(Path.GetTempPath(), "cpm-sapsolid-P20b-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
                try
                {
                    var r = SdbSave.Save(from, CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(sap)).Text), output);
                    if (!r.Written) throw new Exception("refused: " + string.Join(" | ", r.Refused.Take(4)));
                    var made = r.Edits.Where(e => e.Contains("solid", StringComparison.Ordinal)).ToList();
                    Check(made.Count == 2 && made[0] == "add solid property CPM-SOL2 of A992Fy50" && made[1] == "solid CPM-S1: property CPM-SOL2",
                        "edits " + string.Join("; ", made));
                    var before = ProgramModel.Open(ProgramFile.Read(from)).Section(1);
                    var diff = Compare(File.ReadAllBytes(sap), File.ReadAllBytes(output), before.Field("Solids")?.Items?.Count ?? 0, before.Field("Points")!.Items!.Count);
                    if (diff.Length > 0) throw new Exception(diff);
                    var back = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(output)).Text);
                    Check(back["SOLID PROPERTY ASSIGNMENTS"].Any(x => x["Solid"] == "CPM-S1" && x["SolidProp"] == "CPM-SOL2"), "CPM-S1 of CPM-SOL2 reads back");
                }
                finally { File.Delete(output); }
            });

        // P22b to P22d (pc-captures/sap-forms/P22, SAP2000 26.3, 2026-12-17): P19b with a surface spring on face 1 of solid
        // CPM-S1 (P22b), then faces 1 and 3 switched with the springs moved (P22c) and not moved (P22d). P22b to P22d were
        // saved from SAP2000's window, whose own window records the Engine does not read, so the Engine's saves on P19b are
        // checked by the spring record and the solid's joints, byte for byte against SAP2000's.
        if (Environment.GetEnvironmentVariable("CPM_SAP_P22") is { Length: > 0 } p22 && File.Exists(Path.Combine(p22, "P22c", "P22c.sdb"))
            && Environment.GetEnvironmentVariable("CPM_SAP_P19") is { Length: > 0 } p19c && File.Exists(Path.Combine(p19c, "P19b", "P19b.sdb")))
            yield return ("SDB command saves: a surface spring on solid CPM-S1 and faces 1 and 3 switched, moved and not, give P22b, P22c and P22d's records (CPM_SAP_P22, CPM_SAP_P19)", () =>
            {
                var from = Path.Combine(p19c, "P19b", "P19b.sdb");
                static byte[] Data(string path) => ProgramFile.Read(path).Data;
                static string Hex(byte[] b) => Convert.ToHexString(b);
                static string Spring(byte[] data) { var h = Hex(data); var i = h.IndexOf("0109545953537072696E67", StringComparison.Ordinal); return i < 0 ? "" : h.Substring(i, 178); }
                static string Joints(byte[] data) { var h = Hex(data); var i = h.IndexOf(Convert.ToHexString("\u0006CPM-S1"u8.ToArray()), StringComparison.Ordinal); return i < 0 ? "" : h.Substring(i + 14 + 74 + 10, 64); }
                var tables = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(from)).Text);
                tables["SOLID SPRING ASSIGNMENTS"] = [new(StringComparer.Ordinal) { ["Solid"] = "CPM-S1", ["Type"] = "Simple", ["Stiffness"] = "1000", ["SimpleType"] = "Tension and Compression", ["Face"] = "1", ["Dir1Type"] = "Normal To Face", ["NormalDir"] = "Outward" }];
                var outB = Path.Combine(Path.GetTempPath(), "cpm-P22b-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
                var outC = outB.Replace("P22b", "P22c"); var outD = outB.Replace("P22b", "P22d");
                try
                {
                    var r = SdbSave.Save(from, tables, outB);
                    if (!r.Written) throw new Exception("P22b refused: " + string.Join(" | ", r.Refused.Take(4)));
                    Check(r.Edits.SequenceEqual(new[] { "solid CPM-S1: 1 surface spring face 1 1000" }), "edits " + string.Join("; ", r.Edits));
                    Check(Spring(Data(outB)) == Spring(Data(Path.Combine(p22, "P22b", "P22b.sdb"))) && Spring(Data(outB)).Length > 0, "the spring record is P22b's: " + Spring(Data(outB)));
                    var back = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(outB)).Text);
                    Check(back["SOLID SPRING ASSIGNMENTS"].Single()["Face"] == "1", "the spring reads back");
                    foreach (var (out_, face, sap) in new[] { (outC, "1", "P22c"), (outD, "3", "P22d") })
                    {
                        var t = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(outB)).Text);
                        var c = t["CONNECTIVITY - SOLID"].Single(x => x["Solid"] == "CPM-S1");
                        var j = Enumerable.Range(1, 8).Select(k => c["Joint" + k]).ToArray();
                        int[] turn = [3, 2, 1, 0, 7, 6, 5, 4];
                        for (var k = 0; k < 8; k++) c["Joint" + (k + 1)] = j[turn[k]];
                        t["SOLID SPRING ASSIGNMENTS"].Single()["Face"] = face;
                        var rr = SdbSave.Save(outB, t, out_);
                        if (!rr.Written) throw new Exception(sap + " refused: " + string.Join(" | ", rr.Refused.Take(4)));
                        var sapData = Data(Path.Combine(p22, sap, sap + ".sdb"));
                        Check(Joints(Data(out_)) == Joints(sapData) && Joints(sapData).Length == 64, $"{sap}: the solid's joints are SAP2000's: {Joints(Data(out_))} vs {Joints(sapData)}");
                        Check(Spring(Data(out_)) == Spring(sapData), $"{sap}: the spring record is SAP2000's: {Spring(Data(out_))}");
                    }
                }
                finally { File.Delete(outB); File.Delete(outC); File.Delete(outD); }
            });
    }
}
