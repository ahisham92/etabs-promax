using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Slab rebar in SAFE 20.1's own file, from Ehab's four saves of RC-PN (issue 784, 2026-12-20/21): slab-rebar.FDB with
/// SAFE's defaults (layer A, #5, A615Gr60, 24 in each side, offset -2 in, 4 bars), slab-rebar-b (layer B), -size (#6)
/// and -spacing (Max. Bar Spacing 12 in). Each object read from his save, drawn on RC-PN by the Engine and saved, gives
/// his file; so do his two of 2026-12-22, -widths (24 left, 36 right) and -spacing-2 (8 in, 6 bars). The Engine opens each with the object he drew. Needs CPM_SAFE20_OWN = the saves folder.
/// </summary>
static class Safe20SlabRebarTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is not { Length: > 0 } folder) yield break;
        var start = Path.Combine(folder, "safe20-RC-PN-asis.FDB");
        if (!File.Exists(start)) yield break;
        foreach (var (save, layer, size, total) in new[] { ("slab-rebar", "A", "#5", 4), ("slab-rebar-b", "B", "#5", 4), ("slab-rebar-size", "A", "#6", 4), ("slab-rebar-spacing", "A", "#5", 0), ("slab-rebar-widths", "A", "#5", 4), ("slab-rebar-spacing-2", "A", "#5", 0), ("slab-rebar-spacing-3", "A", "#5", 0) })
        {
            var theirs = Path.Combine(folder, save + ".FDB");
            if (!File.Exists(theirs)) continue;
            yield return ($"safe20 slab rebar: {save} read and drawn into RC-PN as SAFE 20.1 saved it", () =>
            {
                var b = SlabDefs.SlabRebars(EdbSave.Open(theirs)).Single();
                Check(b.Story == "Story1" && b.Layer == layer && b.BarSize == size && b.Material == "A615Gr60" && b.TotalBars == total && (total > 0 || b.MaxSpacing == (save.EndsWith("-2", StringComparison.Ordinal) ? 8 : save.EndsWith("-3", StringComparison.Ordinal) ? 7 : 12))
                    && b.WidthLeft == 24 && b.WidthRight == (save == "slab-rebar-widths" ? 36 : 24) && b.VerticalOffset == -2 && b.From[0] == 288 && b.From[1] == 138,
                    $"his save reads {b}");
                var model = EdbSave.Open(start);
                Check(SlabDefs.SlabRebars(model).Count == 0, "RC-PN has no slab rebar");
                SlabDefs.SetSlabRebar(model, b);
                var output = Path.Combine(Path.GetTempPath(), $"cpm-safe20-{save}.FDB");
                try
                {
                    var r = EdbSave.Save(start, model, output);
                    Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                    // The GUID is SAFE's own, new each time, and the Engine keeps a coordinate to 12 digits (575.956136205 for his
                    // 575.9561362050407); the rest of his record is ours.
                    static bool Near(string a, string b) => double.TryParse(a, System.Globalization.CultureInfo.InvariantCulture, out var x) && double.TryParse(b, System.Globalization.CultureInfo.InvariantCulture, out var y) && Math.Abs(x - y) < 1e-6;
                    var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(theirs), new HashSet<int> { 1, 3, 6, 8, 9, 10, 11 })
                        .Where(d => !d.Path.EndsWith("/Guid", StringComparison.Ordinal) && !Near(d.Ours, d.Theirs)).ToList();
                    Check(diffs.Count == 0, string.Join(" | ", diffs.Take(6).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}")));
                    // Deleted again: RC-PN's own list, empty.
                    var again = EdbSave.Open(output);
                    SlabDefs.DeleteSlabRebar(again, b.Name);
                    var back = Path.Combine(Path.GetTempPath(), $"cpm-safe20-{save}-deleted.FDB");
                    try
                    {
                        var d2 = EdbSave.Save(output, again, back);
                        Check(d2.Written, "delete not written: " + string.Join(" | ", d2.Refused));
                        Check(ProgramFileDiff.Of(ProgramModel.Open(back), ProgramModel.Open(start), new HashSet<int> { 1, 3, 6, 8, 9, 10, 11 }).Count == 0, "the delete does not give RC-PN back");
                    }
                    finally { File.Delete(back); }
                }
                finally { File.Delete(output); }
            });
        }

        yield return ("safe20 slab rebar: what the saves do not tell apart is refused by name", () =>
        {
            var model = EdbSave.Open(start);
            SlabDefs.SlabRebar B(string layer, double left, double right, int total, double spacing) => new("CPM-SR", "Story1", [288, 138], [576, 138], left, right, -2, layer, "#5", "A615Gr60", total, spacing);
            Check(EdbEdits.Safe20SlabRebarRefusal(model, B("A", 24, 24, 4, 0)) is null, "SAFE's defaults are written");
            Check(EdbEdits.Safe20SlabRebarRefusal(model, B("A", 24, 12, 4, 0)) is null, "unequal widths are written");
            Check(EdbEdits.Safe20SlabRebarRefusal(model, B("A", 24, 24, 0, 7)) is null && EdbEdits.Safe20SlabRebarRefusal(model, B("A", 0, 0, 0, 7)) is not null, "a spacing that does not divide the width, or no width");
            Check(EdbEdits.Safe20SlabRebarRefusal(model, B("Top", 24, 24, 4, 0))?.Contains("layers A and B") == true, "a layer other than A or B");
        });

        yield return ("safe20 slab rebar: drawn in a file in kN and m, and said to be not proven", () =>
        {
            string metric = Path.Combine(Path.GetTempPath(), "cpm-safe20-metric-rebar.FDB"), output = Path.Combine(Path.GetTempPath(), "cpm-safe20-metric-rebar-out.FDB");
            try
            {
                Safe20SectionTests.Metric(start, metric);
                var model = EdbSave.Open(metric);
                var b = new SlabDefs.SlabRebar("CPM-SR", "Story1", [2, 3], [8, 3], 0.6, 0.6, -0.05, "A", "#5", "A615Gr60", 4, 0);
                SlabDefs.SetSlabRebar(model, b);
                var r = EdbSave.Save(metric, model, output);
                Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                Check((r.Unproven ?? []).Any(u => u.Contains("not the inch", StringComparison.Ordinal)), "not said to be not proven");
                var record = ProgramModel.Open(output).Section(4).Items![11].Items!.Single();
                Check(Math.Abs(record.Items![12].Double - 0.3048) < 1e-12 && Math.Abs(record.Items[13].Double - 0.3048) < 1e-12, "SAFE's 12 in is 0.3048 m");
            }
            finally { File.Delete(metric); File.Delete(output); }
        });
    }
}
