using CsiProMax.E2k;
using CsiProMax.ProgramFiles;

/// <summary>
/// Ehab's six SAFE 20.1 one-change saves of RC-PN (issue 784, branch ehab/safe20-own-saves, 2026-12-17): punching-ow,
/// strip-new, mass-source, tendon-new, slab-rebar and joint-mass. Each reads whole, every section written back byte for
/// byte, and holds the change he read back through SAFE's API. Needs CPM_SAFE20_OWN = the saves folder.
/// </summary>
static class Safe20NewSavesTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is not { Length: > 0 } folder) yield break;
        var start = Path.Combine(folder, "safe20-RC-PN-asis.FDB");
        if (!File.Exists(start)) yield break;
        string Path1(string name) => Path.Combine(folder, name + ".FDB");

        foreach (var name in new[] { "punching-ow", "strip-new", "mass-source", "tendon-new", "slab-rebar", "joint-mass" })
            yield return ($"safe20 new saves: SAFE 20.1's own {name}.FDB reads whole", () =>
            {
                if (!File.Exists(Path1(name))) return;
                var file = ProgramFile.Read(Path1(name));
                var failed = RecordCoverage.Check(file, RecordLayouts.Shipped(file.Program)).Where(r => !r.Same).ToList();
                Check(failed.Count == 0, string.Join("; ", failed.Select(r => $"section {r.Section}: {r.Stopped ?? "not the same"}")));
            });

        yield return ("safe20 new saves: mass-source.FDB holds MsSrc2 from Dead x 1 beside the default MsSrc1", () =>
        {
            var text = E2kWriter.Write(EdbSave.Open(Path1("mass-source")));
            Check(text.Contains("MASSSOURCE  \"MsSrc1\"", StringComparison.Ordinal) && text.Contains("MASSSOURCELOAD  \"MsSrc2\"  \"Dead\"  1", StringComparison.Ordinal), "MsSrc2 is not read");
        });

        yield return ("safe20 new saves: tendon-new.FDB holds tendon 1 from X 0 to 864 at Y 720 in three spans", () =>
        {
            var text = E2kWriter.Write(EdbSave.Open(Path1("tendon-new")));
            Check(text.Contains("TENDONHL  \"1\"  \"Story1\"  SEGMENTNUM  1  POINT  2  GLOBALX  864  GLOBALY  720", StringComparison.Ordinal), "the tendon's plan is not read");
            Check(text.Contains("TENDONVP  \"1\"  \"Story1\"  SPANNUM  3", StringComparison.Ordinal), "its third span is not read");
            Check(text.Contains("TENDONASSIGN  \"1\"  \"Story1\"  PROPERTY  \"Tendon1\"", StringComparison.Ordinal), "its tendon property is not read");
        });

        yield return ("safe20 new saves: slab-rebar.FDB's region runs from X 288 to 575.956 with offset -2", () =>
        {
            var model = ProgramModel.Open(ProgramFile.Read(Path1("slab-rebar")));
            var rebar = model.Section(4).All("SlabRebar").Single();
            Check(rebar.Field("X")!.Items!.Select(v => v.Double).SequenceEqual([288, 575.956], new Near()), "X is not 288 to 575.956");
            Check(Math.Abs(rebar.Field("VertOffset")!.Double + 2) < 1e-9, "the vertical offset is not -2");
        });

        yield return ("safe20 new saves: MsSrc2 written into RC-PN as SAFE 20.1 saved it", () =>
        {
            var lines = E2kWriter.Write(EdbSave.Open(start)).Split('\n').ToList();
            var at = lines.FindIndex(l => l.TrimStart().StartsWith("MASSSOURCE  \"MsSrc1\"", StringComparison.Ordinal));
            lines.Insert(at + 1, "   MASSSOURCE  \"MsSrc2\"  INCLUDEELEMENTS  \"Yes\"  INCLUDEADDEDMASS  \"Yes\"  INCLUDELOADS  \"Yes\"  INCLUDEMOVE  \"No\"  INCLUDELATERALMASS  \"No\"  INCLUDEVERTICALMASS  \"Yes\"  LUMPATSTORIES  \"Yes\"");
            lines.Insert(at + 2, "   MASSSOURCELOAD  \"MsSrc2\"  \"Dead\"  1");
            var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-mass-source.FDB");
            try
            {
                var r = EdbSave.Save(start, E2kReader.Read(string.Join("\n", lines)), output);
                Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                // SAFE's own save also redrew its grids and project details in section 1: the mass sources (its item 5) and the
                // other sections are what count.
                var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(Path1("mass-source")), new HashSet<int> { 6, 8, 9, 10, 11 })
                    .Where(d => d.Section != 1 || d.Path.StartsWith("/MassSources", StringComparison.Ordinal)).ToList();
                Check(diffs.Count == 0, string.Join(" | ", diffs.Take(6).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}")));
            }
            finally { File.Delete(output); }
        });
    }

    sealed class Near : IEqualityComparer<double>
    {
        public bool Equals(double a, double b) => Math.Abs(a - b) < 1e-3;
        public int GetHashCode(double v) => 0;
    }
}
