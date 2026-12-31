using CsiProMax.ProgramFiles;

/// <summary>A strip's design overwrites and taking a strip off, written into the .EDB as ETABS 23.2 saved them (edits3
/// 198 -> 199: CSA1's LLRF 1 -> 0.8; 121 with CSA1 taken off is 120 again; layer B as Model-C's 114 layer B strips). The
/// 0.4.115 every-option test refused define_strip layer=B, rebar_material, llrf and delete. Needs CPM_EDB_SAMPLES.</summary>
static class EdbStripOverwriteTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is not { Length: > 0 } samples) yield break;
        var edits3 = Path.Combine(samples, "edits3");
        if (!File.Exists(Path.Combine(edits3, "199-slab-ow-strip-CSA1-LLRF.EDB"))) yield break;

        List<string> Diffs(ProgramModel ours, string etabs) => ProgramFileDiff.Of(ours, ProgramModel.Open(Path.Combine(edits3, etabs)), new HashSet<int> { 1, 2, 3, 5, 6, 7, 8, 9, 10, 11 })
            .Where(d => d.Path.StartsWith("/4/", StringComparison.Ordinal) && !d.Path.Contains("Guid", StringComparison.OrdinalIgnoreCase)).Select(d => $"{d.Path}: {d.Ours} / {d.Theirs}").ToList();
        ProgramModel Written(ProgramModel m)
        {
            var output = Path.Combine(Path.GetTempPath(), "cpm-stripow-" + Guid.NewGuid().ToString("N") + ".EDB");
            m.Write(output);
            try { return ProgramModel.Open(output); } finally { File.Delete(output); }
        }

        yield return ("edb edits: a strip's LLRF overwrite as ETABS saved it (edits3 198 -> 199)", () =>
        {
            var model = ProgramModel.Open(Path.Combine(edits3, "198-slab-ow-FE-slab1-LLRF.EDB"));
            new EdbEdits(model).SetStripOverwrites("CSA1", false, 0.8, "A615Gr60");
            var diffs = Diffs(Written(model), "199-slab-ow-strip-CSA1-LLRF.EDB");
            if (diffs.Count != 0) throw new Exception(diffs.Count + ": " + string.Join(" | ", diffs.Take(6)));
        });

        yield return ("edb edits: taking the last strip off is the exact undoing of adding it (edits3 121 -> 120)", () =>
        {
            var model = ProgramModel.Open(Path.Combine(edits3, "121-strip-CSA1.EDB"));
            new EdbEdits(model).RemoveStrip("CSA1");
            var diffs = Diffs(Written(model), "120-null-area-opening-slab1.EDB");
            if (diffs.Count != 0) throw new Exception(diffs.Count + ": " + string.Join(" | ", diffs.Take(6)));
        });

        yield return ("edb edits: a layer B strip sits one bar below layer A and reads back as layer B (Model-C)", () =>
        {
            var model = ProgramModel.Open(Path.Combine(edits3, "121-strip-CSA1.EDB"));
            var before = model.Section(4).Items![5].Items!.Single(s => s.Field("Name")?.Text == "CSA1").Items!;
            var (top, bottom) = (before[19].Double, before[20].Double);
            new EdbEdits(model).SetStripOverwrites("CSA1", true, 1, "A615Gr60");
            var output = Path.Combine(Path.GetTempPath(), "cpm-stripow-b-" + Guid.NewGuid().ToString("N") + ".EDB");
            model.Write(output);
            var back = ProgramModel.Open(output);
            var text = EdbModel.E2k(ProgramFile.Read(output));
            File.Delete(output);
            var f = back.Section(4).Items![5].Items!.Single(s => s.Field("Name")?.Text == "CSA1").Items!;
            if (f[2].Number != 2 || Math.Abs(f[19].Double - top - 18) > 1e-9 || Math.Abs(f[20].Double - bottom - 18) > 1e-9)
                throw new Exception($"layer {f[2].Number}, covers {f[19].Double} {f[20].Double} (were {top} {bottom})");
            if (!System.Text.RegularExpressions.Regex.IsMatch(text, "SLABSTRIPDESIGNOVERWRITES\\s+\"CSA1\".*LAYER\\s+\"B\""))
                throw new Exception("no layer B overwrite line read back");
        });

        yield return ("edb edits: a strip on neither layer (Other) keeps its covers and reads back so (U29 of ETABS 23.2)", () =>
        {
            var model = ProgramModel.Open(Path.Combine(edits3, "121-strip-CSA1.EDB"));
            var before = model.Section(4).Items![5].Items!.Single(s => s.Field("Name")?.Text == "CSA1").Items!;
            var (top, bottom) = (before[19].Double, before[20].Double);
            new EdbEdits(model).SetStripOverwrites("CSA1", false, 1, "A615Gr60", "Column", true, otherLayer: true);
            var output = Path.Combine(Path.GetTempPath(), "cpm-stripow-o-" + Guid.NewGuid().ToString("N") + ".EDB");
            model.Write(output);
            var f = ProgramModel.Open(output).Section(4).Items![5].Items!.Single(s => s.Field("Name")?.Text == "CSA1").Items!;
            var text = EdbModel.E2k(ProgramFile.Read(output));
            File.Delete(output);
            if (f[2].Number != 0 || f[19].Double != top || f[20].Double != bottom) throw new Exception($"layer {f[2].Number}, covers {f[19].Double} {f[20].Double} (were {top} {bottom})");
            if (!System.Text.RegularExpressions.Regex.IsMatch(text, "SLABSTRIPDESIGNOVERWRITES\\s+\"CSA1\".*LAYER\\s+\"OTHER\"")) throw new Exception("no overwrite line of layer Other read back");
        });
    }
}
