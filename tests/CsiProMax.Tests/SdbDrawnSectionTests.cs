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
