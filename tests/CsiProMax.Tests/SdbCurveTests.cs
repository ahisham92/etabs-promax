using System.Globalization;
using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.CsiTables;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using CsiProMax.S2k;

/// <summary>
/// SAP2000 curved frames (set_curve, Circular Arc - 3rd Point Coords) against SAP2000 26.3's own save of one: sap-kinds-am
/// V01 (Ahmed's PC, 2026-12-06), frame 1002 of the pile model P01 made curved through (26.25, 28.805, 20) with 10 segments
/// in Edit > Edit Lines > Edit Curved Frame Geometry. CPM_SAP_KINDS is the sap-kinds-am folder and CPM_SAP_P01 the pile
/// base (big-test sap-saves/pile/P01.sdb); the saves are not in the public repo. The plain tests run without them.
/// </summary>
static class SdbCurveTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static Dictionary<string, List<Dictionary<string, string>>> Of(string path) => CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(path)).Text);
    static string Rows(Dictionary<string, List<Dictionary<string, string>>> t, string table, string frame) =>
        string.Join(" | ", (t.GetValueOrDefault(table) ?? []).Where(r => r.GetValueOrDefault("Frame") == frame)
            .Select(r => string.Join("  ", r.Where(kv => kv.Key != "GUID").OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value))));

    /// <summary>V01's 11 curve points of frame 1002, as SAP2000 26.3 wrote them (X and Y; Z is 20 throughout).</summary>
    static readonly double[][] V01Points =
    [
        [25.999999999999996, 28.755000000000003], [26.048104619334946, 28.772849702812884], [26.097467281659604, 28.78684948352865],
        [26.147780400187767, 28.796912107234203], [26.198730465685838, 28.802974872082842], [26.24999999999998, 28.80499999999963],
        [26.30126953431412, 28.802974872082796], [26.35221959981219, 28.796912107234125], [26.40253271834034, 28.786849483528524],
        [26.45189538066499, 28.77284970281272], [26.5, 28.755000000000003],
    ];

    /// <summary>The records of the two files, apart from the display flags and the concrete design overwrites SAP2000 rewrites (as
    /// SdbKindCaptureTests compares them); a double that differs is compared to 1e-12 of its size, since SAP2000's own arc
    /// points carry its rounding (V01's middle point is 28.80499999999963 for 28.805).</summary>
    static string Compare(byte[] sap, byte[] engine)
    {
        static List<string> Lines(byte[] b)
        {
            var section = ProgramModel.Open(ProgramFile.Read(b)).Section(1);
            var overwrites = SdbKindCaptureTests.Overwrites(section);
            return SdbEditsTests.Flatten(section).Where(l => !SdbEditsTests.FlagLine(l) && !l.StartsWith(overwrites, StringComparison.Ordinal)).ToList();
        }
        var (a, e) = (Lines(sap), Lines(engine));
        if (a.Count != e.Count) return SdbEditsTests.Differences(a, e);
        var off = new List<string>();
        for (var k = 0; k < a.Count; k++)
        {
            if (a[k] == e[k]) continue;
            var (pa, pe) = (a[k].Split(" = ", 2), e[k].Split(" = ", 2));
            if (pa.Length == 2 && pe.Length == 2 && pa[0] == pe[0] && pa[1].Length == 16 && pe[1].Length == 16)
            {
                var (x, y) = (BitConverter.ToDouble(Convert.FromHexString(pa[1])), BitConverter.ToDouble(Convert.FromHexString(pe[1])));
                if (Math.Abs(x - y) <= 1e-12 * Math.Max(1, Math.Abs(x))) continue;
                off.Add($"{pa[0]}: SAP2000 {x:R}, Engine {y:R}");
            }
            else off.Add($"SAP2000 {a[k]} | Engine {e[k]}");
        }
        return string.Join("\n  ", off.Take(12));
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("SAP2000 curved frame: the arc's points and length are SAP2000 26.3's own (V01), and a straight 'arc' is refused", () =>
        {
            var pts = SapCurve.Points([26, 28.755, 20], [26.25, 28.805, 20], [26.5, 28.755, 20], 10);
            Check(pts.Count == 11, "11 points for 10 segments");
            for (var k = 0; k < 11; k++)
                Check(Math.Abs(pts[k][0] - V01Points[k][0]) < 1e-12 && Math.Abs(pts[k][1] - V01Points[k][1]) < 1e-12 && pts[k][2] == 20, $"point {k}: {pts[k][0]:R}, {pts[k][1]:R}");
            Check(Math.Abs(SapCurve.Length(pts) - 0.5130951463294289) < 1e-12, "the sum of the segments, 0.5130951463294289: " + SapCurve.Length(pts).ToString("R", CultureInfo.InvariantCulture));
            try { SapCurve.Points([0, 0, 0], [1, 0, 0], [2, 0, 0], 10); throw new Exception("a straight 'arc' was taken"); } catch (ArgumentException) { }
            // An arc in a vertical plane goes through its third point too.
            var up = SapCurve.Points([0, 0, 0], [1, 0, 1], [2, 0, 0], 2);
            Check(Math.Abs(up[1][0] - 1) < 1e-12 && Math.Abs(up[1][2] - 1) < 1e-12 && Math.Abs(up[1][1]) < 1e-12, "a vertical arc's middle point");
        });

        yield return ("SAP2000 curved frame: set_curve keeps the arc and the writer gives IsCurved and FRAME CURVE DATA; an ETABS model refuses SAP2000's type", () =>
        {
            var link = new OfflineEtabs(Templates.ConcreteFrame("Sap", [6, 5], [4], 2, 3.2));
            link.Model.Target = ProgramOptions.Sap2000;
            var f = Physical.Frames(link.Model).First(x => x.Kind == LineKind.Beam && Math.Abs(x.I.Z - x.J.Z) < 1e-9);
            var mid = new[] { (f.I.X + f.J.X) / 2, (f.I.Y + f.J.Y) / 2 + 0.3, f.I.Z };
            var args = JsonSerializer.Serialize(new { @object = f.Label + "@" + f.Story, type = "Circular Arc - 3rd Point Coords", through = new[] { mid }, segments = 8 });
            var r = EtabsObjectTools.All.Single(t => t.Name == "set_curve").Invoke(JsonDocument.Parse(args).RootElement, link);
            Check(r["segments"]!.GetValue<int>() == 8, "segments: " + r.ToJsonString());
            var t = CsiTableText.Parse(S2kWriter.Write(link.Model).Text);
            var curve = t.GetValueOrDefault("FRAME CURVE DATA") ?? [];
            Check(curve.Count == 1 && curve[0]["CurveType"] == "Circular Arc - 3rd Point Coords" && curve[0]["NumSegs"] == "8" && !curve[0].ContainsKey("Radius"), "FRAME CURVE DATA: " + string.Join(" | ", curve.Select(x => string.Join(" ", x))));
            var frame = curve[0]["Frame"];
            Check(t["CONNECTIVITY - FRAME"].Count(x => x["IsCurved"] == "Yes") == 1 && t["CONNECTIVITY - FRAME"].Single(x => x["IsCurved"] == "Yes")["Frame"] == frame, "IsCurved Yes on that frame only");
            Check(double.Parse(curve[0]["YGlobal"], CultureInfo.InvariantCulture) == mid[1], "the third point's Y");
            EtabsObjectTools.All.Single(x => x.Name == "set_curve").Invoke(JsonDocument.Parse(JsonSerializer.Serialize(new { @object = f.Label + "@" + f.Story, type = "Straight Frame" })).RootElement, link);
            t = CsiTableText.Parse(S2kWriter.Write(link.Model).Text);
            Check((t.GetValueOrDefault("FRAME CURVE DATA") ?? []).Count == 0 && t["CONNECTIVITY - FRAME"].All(x => x["IsCurved"] == "No"), "straight again");

            var etabs = new OfflineEtabs(Templates.ConcreteFrame("Etabs", [6, 5], [4], 2, 3.2));
            var b = Physical.Frames(etabs.Model).First(x => x.Kind == LineKind.Beam);
            try
            {
                EtabsObjectTools.All.Single(x => x.Name == "set_curve").Invoke(JsonDocument.Parse(JsonSerializer.Serialize(new { @object = b.Label + "@" + b.Story, type = "Circular Arc - 3rd Point Coords", through = new[] { new[] { b.I.X, b.I.Y + 0.3, b.I.Z } } })).RootElement, etabs);
                throw new Exception("an ETABS model took SAP2000's curve type"); // ETABS itself
            }
            catch (ToolInputException x) { Check(x.Message.Contains("SAP2000 curve type", StringComparison.Ordinal), x.Message); }
        });

        yield return ("SAP2000 parabolic frame: the third point stands along the chord where it is, on a curve that is not level (F9 PB-1, PB-2, S1c)", () =>
        {
            var pb = SapCurve.Points(SapCurve.Parabola, [0, 70, 30], [3, 70, 32], [10, 70, 30], 10, 0);
            Check(Math.Abs(pb[1][0] - 1) < 1e-12 && Math.Abs(pb[1][2] - 30.857142857142858) < 1e-12 && Math.Abs(pb[5][2] - 32.38095238095238) < 1e-12, "PB-1's points");
            var high = SapCurve.Points(SapCurve.Parabola, [0, 75, 30], [3, 75, 40], [10, 75, 30], 10, 0);
            Check(Math.Abs(high[3][2] - 40) < 1e-12 && Math.Abs(high[5][2] - 41.904761904761905) < 1e-12, "PB-2's points");
            var deep = SapCurve.Points(SapCurve.Parabola, [-5, -12, 6], [0, 0, 0], [5, -12, 6], 10, 0);
            Check(Math.Abs(deep[1][1] + 7.68) < 1e-12 && Math.Abs(deep[5][1]) < 1e-12, "S1c's points");
        });
        yield return ("SAP2000 general grid: GLOBAL converted goes into the .s2k as a General system with no Grid Lines rows, and its lines come back as the plan's grids", () =>
        {
            var link = new OfflineEtabs(Templates.ConcreteFrame("Sap", [6, 5], [4], 2, 3.2));
            link.Model.Target = ProgramOptions.Sap2000;
            static object Grid(string id, double x1, double y1, double x2, double y2, params (string, string)[] more) =>
                new Dictionary<string, string> { ["CoordSys"] = "GLOBAL", ["GridID"] = id, ["LineType"] = more.Length > 0 ? "Arc" : "Straight", ["X1"] = x1 + "", ["Y1"] = y1 + "", ["X2"] = x2 + "", ["Y2"] = y2 + "", ["PrimaryGrid"] = "Yes", ["LineColor"] = "Red", ["ColorByUser"] = "Yes", ["BubbleSize"] = "1.25" }
                    .Concat(more.Select(p => KeyValuePair.Create(p.Item1, p.Item2))).ToDictionary(p => p.Key, p => p.Value);
            DefineTools.All.Single(x => x.Name == "define_table_rows").Invoke(JsonDocument.Parse(JsonSerializer.Serialize(new { table = "General Grids", name = "GLOBAL", rows = new[] { Grid("A", 0, 0, 0, 4), Grid("1", 0, 0, 11, 0), Grid("R", 0, 0, 12, 0, ("XC", "6"), ("YC", "0")) } })).RootElement, link);
            var text = S2kWriter.Write(link.Model).Text;
            var t = CsiTableText.Parse(text);
            Check(t["COORDINATE SYSTEMS"].Single(r => r["Name"] == "GLOBAL")["Type"] == "General" && !t.ContainsKey("GRID LINES"), "GLOBAL is General, with no Grid Lines rows");
            Check(t["GENERAL GRIDS"].Count == 3 && t["GENERAL GRIDS"].Single(r => r["GridID"] == "R")["XC"] == "6", "the arc's centre");
            var back = S2kReader.Read(text, "t").Model;
            Check(back.Grids.Count == 2 && back.Grids.Any(g => g.Label == "A" && g.Direction == "X") && back.Grids.Any(g => g.Label == "1" && g.Direction == "Y"), "the plan's grids: " + string.Join(", ", back.Grids.Select(g => g.Label)));
            Check(S2kWriter.Write(back).Text.Contains("Type=General", StringComparison.Ordinal), "still General");
        });
        yield return ("SAP2000 general grid: a coordinate system of type General and its lines go into the .s2k and come back", () =>
        {
            var link = new OfflineEtabs(Templates.ConcreteFrame("Sap", [6, 5], [4], 2, 3.2));
            link.Model.Target = ProgramOptions.Sap2000;
            void Rows(string table, object[] rows) => DefineTools.All.Single(x => x.Name == "define_table_rows").Invoke(JsonDocument.Parse(JsonSerializer.Serialize(new { table, name = "CSYS1", rows })).RootElement, link);
            Rows("Coordinate Systems", [new { Name = "CSYS1", Type = "General", X = "0", Y = "0", Z = "0", AboutZ = "0", AboutY = "0", AboutX = "0" }]);
            Rows("General Grids", [new { CoordSys = "CSYS1", GridID = "A", LineType = "Straight", X1 = "0", Y1 = "0", X2 = "0", Y2 = "12", PrimaryGrid = "Yes", LineColor = "Gray8Dark", ColorByUser = "No", BubbleSize = "1.5", SwitchBub = "No", Visible = "Yes" }]);
            var text = S2kWriter.Write(link.Model).Text;
            foreach (var x in new[] { text, S2kWriter.Write(S2kReader.Read(text, "t").Model).Text })
            {
                var t = CsiTableText.Parse(x);
                Check(t["COORDINATE SYSTEMS"].Single(r => r["Name"] == "CSYS1")["Type"] == "General", "the system's type");
                var line = (t.GetValueOrDefault("GENERAL GRIDS") ?? []).SingleOrDefault();
                Check(line is not null && line["CoordSys"] == "CSYS1" && line["GridID"] == "A" && line["Y2"] == "12" && line["PrimaryGrid"] == "Yes", "GENERAL GRIDS: " + (line is null ? "none" : string.Join(" ", line)));
            }
        });

        yield return ("SDB curved frame: Circular Arc - 3rd Point Coords on frame 1002 gives SAP2000's own V01, by its tables and by set_curve; other types are refused, and it is made straight again (CPM_SAP_KINDS)", () =>
        {
            var dir = Environment.GetEnvironmentVariable("CPM_SAP_KINDS");
            var p01 = Environment.GetEnvironmentVariable("CPM_SAP_P01");
            if (string.IsNullOrEmpty(dir) || !File.Exists(Path.Combine(dir, "V01.sdb")) || string.IsNullOrEmpty(p01) || !File.Exists(p01)) return;
            var v01 = Path.Combine(dir, "V01.sdb");
            var sap = Of(v01);
            var failures = new List<string>();
            const string edit = "frame 1002: Circular Arc - 3rd Point Coords through (26.25, 28.805, 20), 10 segments";
            void Same(string step, SdbSave.Result r, string output)
            {
                if (!r.Written) { failures.Add($"{step}: refused: {string.Join(" | ", r.Refused.Take(4))}"); return; }
                var made = r.Edits.Where(e => !e.StartsWith("results", StringComparison.Ordinal)).ToList();
                if (!made.SequenceEqual([edit])) failures.Add($"{step}: edits {string.Join("; ", made.Take(6))}");
                var diff = Compare(File.ReadAllBytes(v01), File.ReadAllBytes(output));
                if (diff.Length > 0) failures.Add($"{step} (against V01): {diff}");
                var got = Of(output);
                foreach (var table in new[] { "FRAME CURVE DATA", "CONNECTIVITY - FRAME", "FRAME DESIGN PROCEDURES", "FRAME LOAD TRANSFER OPTIONS", "FRAME SECTION ASSIGNMENTS" })
                    if (Rows(got, table, "1002") != Rows(sap, table, "1002")) failures.Add($"{step}: {table}: {Rows(got, table, "1002")} (V01: {Rows(sap, table, "1002")})");
                File.Delete(output);
            }

            // V01's own tables written into P01.
            var out1 = Path.Combine(Path.GetTempPath(), "cpm-sapcurve-tables.sdb");
            Same("V01 tables", SdbSave.Save(p01, sap, out1), out1);

            // The Engine's set_curve on P01's frame 1002 (joint 737 at (26, 28.755, 20) to 733 at (26.5, 28.755, 20)), saved.
            var model = SdbSave.Open(p01);
            var link = new OfflineEtabs(model);
            var f = Physical.Frames(model).Single(x => Math.Abs(x.I.X - 26) < 1e-9 && Math.Abs(x.I.Y - 28.755) < 1e-9 && Math.Abs(x.J.X - 26.5) < 1e-9 && Math.Abs(x.J.Y - 28.755) < 1e-9 && Math.Abs(x.I.Z - 20) < 1e-9);
            var args = JsonSerializer.Serialize(new { @object = f.Label + "@" + f.Story, type = "Circular Arc - 3rd Point Coords", through = new[] { new[] { 26.25, 28.805, 20 } } });
            EtabsObjectTools.All.Single(t => t.Name == "set_curve").Invoke(JsonDocument.Parse(args).RootElement, link);
            var out2 = Path.Combine(Path.GetTempPath(), "cpm-sapcurve-engine.sdb");
            Same("set_curve", SdbSave.Save(p01, link.Model, out2), out2);

            // A type SAP2000 does not have is refused by name; a curve taken off V01's frame is saved (F1b, 2026-12-22).
            foreach (var type in new[] { "Spline Curve" })
            {
                var other = Of(v01);
                other["FRAME CURVE DATA"].Single(x => x["Frame"] == "1002")["CurveType"] = type;
                var out3 = Path.Combine(Path.GetTempPath(), "cpm-sapcurve-other.sdb");
                var r = SdbSave.Save(p01, other, out3);
                if (r.Written || !r.Refused.Any(x => x.Contains("does not have", StringComparison.Ordinal))) failures.Add($"{type}: not refused by name: {string.Join(" | ", r.Refused.Take(3))}");
                if (File.Exists(out3)) File.Delete(out3);
            }
            var straight = Of(p01);
            var out4 = Path.Combine(Path.GetTempPath(), "cpm-sapcurve-straight.sdb");
            var back = SdbSave.Save(v01, straight, out4);
            if (!back.Written) failures.Add("a curve taken off was refused: " + string.Join(" | ", back.Refused.Take(3)));
            else if (Rows(Of(out4), "FRAME CURVE DATA", "1002").Length > 0 || Rows(Of(out4), "CONNECTIVITY - FRAME", "1002") != Rows(straight, "CONNECTIVITY - FRAME", "1002") || Rows(Of(out4), "FRAME DESIGN PROCEDURES", "1002") != Rows(straight, "FRAME DESIGN PROCEDURES", "1002")) failures.Add("the frame made straight again is not P01's");
            if (File.Exists(out4)) File.Delete(out4);
            if (failures.Count > 0) throw new Exception(string.Join("\n", failures));
        });
    }
}
