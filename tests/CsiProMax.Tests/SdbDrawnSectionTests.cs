using CsiProMax.CsiTables;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>Drawn sections (Section Designer) against SAP2000 26.3's own save of one of each shape and arrangement of bars (SDS1 to SDS3, pc-captures/tonight/sapsaves26/results/SDS,
/// 2026-12-24): each read, drawn again from what was read, and its records compared field by field. CPM_SAP_SDS=the SDS folder.</summary>
static class SdbDrawnSectionTests
{
    // Worked by a mesh or a series of SAP2000's own that ours follows closely (the torsion constant and the shear areas), and the hinge's loads, which SAP2000 works out again for each analysis.
    static readonly string[] Close = ["J", "As2", "As3", "Properties.5", "Properties.12", "Properties.13", "Properties.32", "Properties.33", "Properties.25", "Properties.26"], Hinge = ["FiberHinge.6", "FiberHinge.7", "FiberHinge.12"];

    // Lengths, which are nought but for the rounding in a section alike on both sides.
    static readonly string[] Lengths = ["SD.24", "SD.23", "Frame.22", "Frame.23", .. new[] { 2, 3, 10, 23, 24, 25, 26, 29, 32, 33 }.Select(n => $"SD.25.{n}")];

    static void Compare(Value a, Value b, string at, List<string> differ, double size)
    {
        if (a.Items is not null || b.Items is not null)
        {
            if ((a.Items?.Count ?? 0) != (b.Items?.Count ?? 0)) { differ.Add($"{at}: {a.Items?.Count} and SAP2000 {b.Items?.Count}"); return; }
            for (var i = 0; i < (a.Items?.Count ?? 0); i++) Compare(a.Items![i], b.Items![i], $"{at}.{(b.Items[i].Name is { Length: > 0 } n && !n.StartsWith("Properties", StringComparison.Ordinal) ? n : i.ToString())}", differ, size);
            return;
        }
        if (b.Kind == RecordLayouts.Kind.Text ? a.Text == b.Text : b.Bytes is not { Length: > 0 } ? a.Number == b.Number && a.Bytes is not { Length: > 0 } : a.Bytes.SequenceEqual(b.Bytes)) return;
        if (b.Kind != RecordLayouts.Kind.Double) { differ.Add($"{at}: {(a.Bytes is { Length: > 0 } x ? Convert.ToHexString(x) : a.Number.ToString())} and SAP2000 {(b.Bytes is { Length: > 0 } y ? Convert.ToHexString(y) : b.Number.ToString())}"); return; }
        var name = at.Split('.') is var parts && parts.Length > 2 && parts[^2] == "25" ? "Properties." + parts[^1] : string.Join('.', parts[^2..]) is "FiberHinge.6" or "FiberHinge.7" or "FiberHinge.12" ? string.Join('.', parts[^2..]) : parts[^1];
        if (Hinge.Contains(name)) return;
        var off = Math.Abs(a.Double - b.Double);
        if (off <= 1e-9 * Math.Max(Math.Abs(a.Double), Math.Abs(b.Double)) || off < 1e-9 * size) return;
        if (Lengths.Contains(at) && off < 1e-10) return;
        // SAP2000 looks for the plastic middle by steps, and meshes a round or polygon shape for its torsion constant in a way of its own; an I drawn turned gets
        // 2.5% more there than the same I upright (SD32).
        if (name is "Z33" or "Z22" or "Properties.18" or "Properties.19" or "Properties.30" or "Properties.31" && off <= 1e-7 * Math.Abs(b.Double)) return;
        if (name is "J" or "Properties.5" && off <= 0.025 * Math.Abs(b.Double)) return;
        if (Close.Contains(name) && off <= 0.005 * Math.Max(Math.Abs(a.Double), Math.Abs(b.Double))) return;
        differ.Add($"{at}: {a.Double:R} and SAP2000 {b.Double:R}");
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("SAP2000's interaction surfaces: read from a model saved after its concrete design, equal to SAP2000's own window, and kept in the results file", () =>
        {
            using var packed = new System.IO.Compression.GZipStream(File.OpenRead(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples/sap2000-interaction.bin.gz")), System.IO.Compression.CompressionMode.Decompress);
            using var all = new MemoryStream();
            packed.CopyTo(all);
            var data = all.ToArray();
            var found = SapInteraction.ReadData(data);
            var one = found.Single();
            if (one.Section != "COL" || one.Areas.Length != 8 || one.Sets.Count != 3) throw new InvalidOperationException($"{one.Section}: {one.Areas.Length} areas, {one.Sets.Count} sets");
            // The first curve at a column's 2875.544 mm2, as SAP2000 26.3's window lists it (c11-column-interaction, 2027-01-01): P in N, M3 in N-mm.
            var window = new[] { (-2543355.2, 0.0), (-2543355.2, 76369579), (-2289444.7, 118006399), (-1900521.3, 150276007), (-1464302.0, 172442286), (-919358.6, 183894597), (-705790.7, 195523523), (-318591.4, 197083574), (124153.0, 143490208), (813049.1, 50336284), (1086955.6, 0) };
            var k = one.Areas.ToList().FindLastIndex(a => a <= 2875.544e-6);
            var part = (2875.544e-6 - one.Areas[k]) / (one.Areas[k + 1] - one.Areas[k]);
            for (var p = 0; p < 11; p++)
            {
                double At(double[] list) => list[p * 24 * 8 + k] * (1 - part) + list[p * 24 * 8 + k + 1] * part;
                if (Math.Abs(-At(one.Sets[0].P) * 1000 - window[p].Item1) > 0.06 || Math.Abs(At(one.Sets[0].M3) * 1e6 - window[p].Item2) > 1) throw new InvalidOperationException($"point {p + 1}: {-At(one.Sets[0].P) * 1000}, {At(one.Sets[0].M3) * 1e6}");
            }
            // The same numbers in a file in kip and inch.
            var other = data.ToArray();
            other[data.AsSpan().IndexOf("S_ProjectStartUp"u8) + 16 + 4] = 3;
            var kip = SapInteraction.ReadData(other).Single();
            if (Math.Abs(kip.Sets[0].P[0] / one.Sets[0].P[0] - 4.4482216152605) > 1e-9 || Math.Abs(kip.Areas[0] / one.Areas[0] - 0.0254 * 0.0254) > 1e-9) throw new InvalidOperationException("the file's units are not followed");
            if (SapInteraction.ReadData(data.AsSpan(0, data.Length / 2)).Count != 0) throw new InvalidOperationException("a record cut short was taken");
            var content = new System.Text.Json.Nodes.JsonObject { ["manifest"] = new System.Text.Json.Nodes.JsonObject(), ["model"] = new System.Text.Json.Nodes.JsonObject(), ["tables"] = new System.Text.Json.Nodes.JsonObject() };
            CsiProMax.Assistant.Tools.Pack.AddSurfaces(found, content);
            using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(CsiProMax.Assistant.Tools.Pack.ZipOf(content)));
            using var kept = new StreamReader(zip.GetEntry("surfaces.json")!.Open());
            var back = System.Text.Json.Nodes.JsonNode.Parse(kept.ReadToEnd())!["COL"]!;
            if (back["sets"]!.AsArray().Count != 3 || back["sets"]![0]!["P"]!.AsArray().Count != 11 * 24 * 8) throw new InvalidOperationException("the results file does not hold them whole");
        });

        yield return ("design shown: ETABS's interaction surfaces, read from a model it saved after its concrete design, equal to its own window", () =>
        {
            using var packed = new System.IO.Compression.GZipStream(File.OpenRead(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples/etabs-interaction.bin.gz")), System.IO.Compression.CompressionMode.Decompress);
            using var all = new MemoryStream();
            packed.CopyTo(all);
            var data = all.ToArray();
            var one = SapInteraction.ReadData(data).Single();
            if (one.Section != "COL400" || one.Areas.Length != 8 || one.Sets.Count != 3) throw new InvalidOperationException($"{one.Section}: {one.Areas.Length} areas, {one.Sets.Count} sets");
            // The first curve at the column's 1600 mm2, as ETABS 23.2's window lists it (c7-concrete-column-interaction, 2027-01-01): P in kN, M3 in kN-m, compression positive.
            var window = new[] { (2275.0715, 0.0), (2275.0715, 62.9134), (2118.867, 101.7174), (1788.3709, 129.3587), (1430.3869, 146.2176), (1034.2278, 153.3858), (858.4786, 167.03), (612.4826, 169.8264), (187.8614, 123.84), (-264.0922, 58.8097) };
            var k = one.Areas.ToList().FindLastIndex(a => a <= 1600e-6);
            var part = (1600e-6 - one.Areas[k]) / (one.Areas[k + 1] - one.Areas[k]);
            for (var p = 0; p < window.Length; p++)
            {
                double At(double[] list) => list[p * 24 * 8 + k] * (1 - part) + list[p * 24 * 8 + k + 1] * part;
                if (Math.Abs(At(one.Sets[0].P) - window[p].Item1) > 6e-5 || Math.Abs(At(one.Sets[0].M3) - window[p].Item2) > 6e-5 || Math.Abs(At(one.Sets[0].M2)) > 6e-5) throw new InvalidOperationException($"point {p + 1}: {At(one.Sets[0].P)}, {At(one.Sets[0].M3)}, {At(one.Sets[0].M2)}");
            }
            if (SapInteraction.ReadData(data.AsSpan(0, data.Length - 100)).Count != 0) throw new InvalidOperationException("a record cut short was taken");
        });

        yield return ("design shown: the sections of an auto select list, each with the ratio of the program's own design with it", () =>
        {
            string[] fields = ["UniqueName", "DesignSect", "PMMRatio"];
            static CsiProMax.Assistant.Etabs.TableData T(string[] f, params string[][] rows) => new(f, rows);
            var was = T(fields, ["1", "W10", "0.5"], ["2", "W10", "0.6"], ["3", "W10", "0.7"]);
            var members = new[] { "1", "2", "3" }.Select(n => new CsiProMax.Assistant.Etabs.AutoListDesigns.Member(n, "W10", ["W10", "W8"])).ToList();
            var said = new List<string>();
            // 2 was given another section than asked for, and 3 does not give its own ratio again: both are left out, and said.
            var rows = CsiProMax.Assistant.Etabs.AutoListDesigns.Together(was, [T(fields, ["1", "W10", "0.5"], ["2", "W10", "0.6"], ["3", "W10", "0.71"]), T(fields, ["1", "W8", "0.9"], ["2", "W10", "0.6"], ["3", "W8", "1.2"])], members, false, said);
            var text = string.Join("|", rows.Select(r => string.Join(",", r.Select(v => v!.ToString()))));
            if (text != "1,steel,W10,0.5,,|1,steel,W8,0.9,," || said.Count != 1 || !said[0].Contains("2 members (2, 3)", StringComparison.Ordinal)) throw new InvalidOperationException(text + " / " + string.Join(" ", said));
        });

        // And the turned shapes, two solids, a steel shape in concrete and the design types of NPQ5 (U04 to U07, 2026-12-31): CPM_SAP_DRAWN=that folder.
        var saves = Environment.GetEnvironmentVariable("CPM_SAP_SDS") is { Length: > 0 } folder ? new[] { "SDS1", "SDS2", "SDS3" }.Select(s => Path.Combine(folder, s, s + ".sdb")) : [];
        if (Environment.GetEnvironmentVariable("CPM_SAP_DRAWN") is { Length: > 0 } drawn) saves = saves.Concat(new[] { "U04-mix", "U04-two", "U04-type3", "U06-drawn", "U07-mix", "U07-channel", "U07-tee", "U07-angle", "U07-tube" }.Select(s => Path.Combine(drawn, s + ".sdb")));
        foreach (var path in saves)
        {
            var save = Path.GetFileNameWithoutExtension(path);
            if (!File.Exists(path)) continue;
            yield return ($"sdb drawn sections: every section of {save} is read, and drawn again as SAP2000's own record (CPM_SAP_SDS)", () =>
            {
                var file = ProgramFile.Read(path);
                var model = SdbModel.Read(file);
                var (ours, sap) = (ProgramModel.Open(file), ProgramModel.Open(ProgramFile.Read(path)));
                var (root, mine) = (sap.Section(1), ours.Section(1));
                var said = new List<string>();
                var done = 0;
                foreach (var entry in root.Field("SDSections")!.Items!.Where(d => d.Field("Name")!.Text.StartsWith("SD", StringComparison.Ordinal) || d.Field("Name")!.Text.StartsWith("Q-", StringComparison.Ordinal)).ToList())
                {
                    var name = entry.Field("Name")!.Text;
                    var frame = root.Field("FrameSections")!.Items!.Single(f => f.Field("Name")!.Text == name);
                    var lines = SectionDesigner.Lines(model, name);
                    // SDS1's steel shapes were refused by SAP2000 (SDS3 has them): sections with nothing drawn.
                    if ((entry.Field("Shapes")!.Items?.Count ?? 0) == 0) continue;
                    if (lines.Count == 0) { said.Add($"{name}: not read"); continue; }
                    var shapes = SdShapes.InSap2000(SdShapes.Read(lines.Skip(1).ToList(), out var why, true) ?? throw new InvalidOperationException($"{name}: {why}"));
                    var edits = new SdbEdits(ours);
                    var material = root.Field("Materials")!.Items![(int)frame.Field("Material")!.Number - 1].Field("Name")!.Text;
                    // In its own place, so the place it keeps is SAP2000's too.
                    var temp = "Z" + name[1..];
                    edits.AddDrawnSection(temp, new(shapes, material, (int)entry.Items![3].Number, 90, frame.Field("Concrete")?.Items?[16].Number == 1), frame.Field("Color")!.Number);
                    edits.ReplaceFrameSection(name, temp, [1, 1, 1, 1, 1, 1, 1, 1]);
                    var (madeFrame, made) = (mine.Field("FrameSections")!.Items!.Single(f => f.Field("Name")!.Text == name), mine.Field("SDSections")!.Items![^1]);
                    if (made.Field("Name")!.Text != name) said.Add($"{name}: its drawing is named {made.Field("Name")!.Text}");
                    var differ = new List<string>();
                    var size = frame.Field("T3")!.Double;
                    Compare(made, entry, "SD", differ, size * size * size * size / 1000);
                    Compare(madeFrame, frame, "Frame", differ, size * size * size * size / 1000);
                    // The Engine names a shape by its kind, SAP2000's API by what it is given; the drawing went to the end of the list.
                    differ.RemoveAll(d => d.StartsWith("Frame.56:", StringComparison.Ordinal) || d.StartsWith("SD.Shapes.", StringComparison.Ordinal) && d.Split(':')[0] is var n && n.EndsWith(".Name", StringComparison.Ordinal) && n.Count(c => c == '.') == 3);
                    // SDS2's bar, set by the API's own call, came with its area on the first side alone; the section with a reference circle was saved before its values were worked out.
                    differ.RemoveAll(d => d.StartsWith("SD.Shapes.0.Solid.PointRebars2.0.Area: 0 ", StringComparison.Ordinal) || d.StartsWith("SD.Shapes.0.Solid.PointRebars2.0.Diameter: 0 ", StringComparison.Ordinal));
                    if (name == "SD29-REF" && entry.Field("Properties")!.Items![4].Double == 0) differ.RemoveAll(d => (d.StartsWith("SD.25.", StringComparison.Ordinal) || d.StartsWith("Frame.", StringComparison.Ordinal)) && d.EndsWith(" SAP2000 0", StringComparison.Ordinal));
                    // A tube drawn turned is meshed for its torsion constant as SAP2000 does it, within half a percent (47 of them, SECVAL of 2026-12-31).
                    if (name == "Q-TUBE" && Math.Abs(madeFrame.Field("J")!.Double / frame.Field("J")!.Double - 1) < 0.005) differ.RemoveAll(d => d.StartsWith("SD.25.5:", StringComparison.Ordinal) || d.StartsWith("Frame.J:", StringComparison.Ordinal));
                    done++;
                    if (differ.Count > 0) said.Add($"{name} {string.Join("; ", differ.Take(14))}{(differ.Count > 14 ? $" and {differ.Count - 14} more" : "")}");
                }
                Console.WriteLine($"      {done} section(s) drawn again");
                if (said.Count > 0) throw new InvalidOperationException(string.Join("\n        ", said));
            });
        }
    }
}
