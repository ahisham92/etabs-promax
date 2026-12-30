using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// Parabola, sloping and many-segment tendons written as SAP2000 26.3 saved them (sap-tendon-shapes P1-P3 on the pile model
/// P01, S1-S2 on Model-B; Ehab 2026-12-07, after Ahmed lifted the gap). The Engine's tendon, drawn in the same file between
/// the same joints along the same segments, must be SAP2000's record field by field: whole numbers exactly, numbers to a
/// part in 10^12 (SAP2000's points on a parabola carry its own last-digit rounding). CPM_SAP_TENDON_SHAPES = that folder.
/// </summary>
static class SdbTendonShapeTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_TENDON_SHAPES") is not { Length: > 0 } folder) yield break;
        foreach (var (file, name, section) in new[] { ("P1", "TP1", "TEN1"), ("P2", "TS1", "TEN1"), ("P3", "TM1", "TEN1"), ("S1", "TP1", "6T22(BEAM)"), ("S2", "TS1", "6T22(BEAM)") })
            yield return ($"sdb tendon: {file} {name} written as SAP2000 26.3 saved it", () =>
            {
                var m = ProgramModel.Open(Path.Combine(folder, file + ".sdb"));
                var frames = m.Section(1).Field("Frames")!.Items!;
                var theirs = frames.First(f => f.Field("Name")?.Text == name);
                var pts = m.Section(1).Field("Points")!.Items!;
                string Joint(long place) => pts[(int)place - 1].Items![0].Text!;
                var f0 = theirs.Items!;
                var (ji, jj) = (Joint(f0[6].Number), Joint(f0[7].Number));
                var segs = theirs.Field("PTTendon")!.Field("Segments")!.Items!.Skip(1)
                    .Select(s => (s.Field("Type")!.Number, s.Field("X")!.Double, s.Field("Y")!.Double, s.Field("Z")!.Double)).ToList();
                var disc = theirs.Field("PTTendon")!.Field("MaxDiscLength")!.Double;
                new SdbEdits(m).AddTendon(name + "X", ji, jj, section, disc, segs);
                var ours = m.Section(1).Field("Frames")!.Items!.First(f => f.Field("Name")?.Text == name + "X");
                var bad = new List<string>();
                void Same(Value a, Value b, string path)
                {
                    if (path is "/0" or "/2") return; // its name and GUID
                    if (a.Items is { } ai && b.Items is { } bi && a.Kind != Kind.Double)
                    {
                        if (ai.Count != bi.Count) { bad.Add($"{path}: {ai.Count} items, SAP2000 {bi.Count}"); return; }
                        for (var k = 0; k < ai.Count; k++) Same(ai[k], bi[k], path + "/" + k);
                    }
                    else if (a.Kind == Kind.Double) { if (Math.Abs(a.Double - b.Double) > 1e-12 * Math.Max(1, Math.Abs(b.Double))) bad.Add($"{path}: {a.Double:R}, SAP2000 {b.Double:R}"); }
                    else if (a.Number != b.Number || (a.Text ?? "") != (b.Text ?? "")) bad.Add($"{path}: {a.Number} {a.Text}, SAP2000 {b.Number} {b.Text}");
                }
                Same(ours, theirs, "");
                if (bad.Count > 0) throw new Exception(string.Join("; ", bad.Take(10)));
            });
    }
}
