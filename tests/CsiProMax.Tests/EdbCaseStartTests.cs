using CsiProMax.E2k;
using CsiProMax.ProgramFiles;

/// <summary>A nonlinear static case that starts from another (define_load_case initial_case, every-option rerun
/// 2026-12-15: "Nonlinear Static case CPM-NLI starting from CPM-NL0 is not written"): the record as ETABS 23.2 saved NL2
/// starting from NL1 (G5a-nl-chain of the samples' deletes, CPM_EDB_SAMPLES), and the Engine's save of the two cases on
/// 00-base read back with its initial conditions.</summary>
static class EdbCaseStartTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static string? Samples() => new[] { Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") ?? "", "/mnt/project-files/edb-older-versions/samples" }
        .FirstOrDefault(s => s.Length > 0 && File.Exists(Path.Combine(s, "deletes", "G5a-nl-chain.EDB")));

    static List<(string Path, string Text)> Fields(Value v, string path = "")
    {
        var list = new List<(string, string)>();
        if (v.Items is null) { list.Add((path, v.Kind is RecordLayouts.Kind.Double or RecordLayouts.Kind.Text or RecordLayouts.Kind.Raw ? Convert.ToHexString(v.Bytes) : v.Number.ToString())); return list; }
        list.Add((path + "#", v.Items.Count.ToString()));
        for (var i = 0; i < v.Items.Count; i++) list.AddRange(Fields(v.Items[i], path + "/" + (v.Items[i].Name ?? i.ToString())));
        return list;
    }

    public static IEnumerable<(string, Action)> All()
    {
        if (Samples() is not { } samples) yield break;
        var g5a = Path.Combine(samples, "deletes", "G5a-nl-chain.EDB");
        yield return ("edb cases: a nonlinear static case starting from another is written as ETABS 23.2 saved NL2 from NL1 (G5a)", () =>
        {
            var model = ProgramModel.Open(g5a);
            var e = new EdbEdits(model);
            e.AddNonlinearStaticCase("NL3", [("Dead", 1)], pDelta: false, "NL1");
            var cases = model.Section(6).Items![3].Items!;
            var mine = cases[^1];
            var it = cases.Single(c => c.Items![0].Text == "NL2");
            Check(mine.Items![8].Number == 5, "initial case field " + mine.Items[8].Number);
            // Every field but the name, GUID and place; the joint monitored, which the writer takes as the highest (C01 of
            // the run copy) where the API's NL2 took joint 1; and the case kind, which C01's save filled (Dead 1) and G5a's
            // API route had not filled yet (0), as SetRunCase says.
            bool Kept((string Path, string Text) f) => f.Path is not ("/Name" or "/Guid") && !f.Path.EndsWith("/CaseIndex") && !f.Path.Contains("/Point") && !f.Path.EndsWith("/CaseKind");
            var a = Fields(mine).Where(Kept).ToList();
            var b = Fields(it).Where(Kept).ToList();
            var differ = a.Zip(b).Where(p => p.First != p.Second).Select(p => $"{p.First.Path}: {p.First.Text} | {p.Second.Text}").ToList();
            Check(a.Count == b.Count && differ.Count == 0, $"{a.Count} and {b.Count} fields; " + string.Join("; ", differ.Take(8)));
            // A case to start from that is not a nonlinear static case is refused by name.
            try { new EdbEdits(ProgramModel.Open(g5a)).AddNonlinearStaticCase("NL4", [("Dead", 1)], false, "LC1"); throw new Exception("a start from a linear case was not refused"); }
            catch (InvalidDataException) { }
        });
        var base00 = Path.Combine(samples, "edits", "00-base.EDB");
        if (!File.Exists(base00)) yield break;
        yield return ("edb save: define_load_case initial_case (CPM-NLI from CPM-NL0) is written and reads back (00-base)", () =>
        {
            var text = E2kWriter.Write(EdbSave.Open(base00));
            var lines = text.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
            var at = lines.FindLastIndex(l => l.TrimStart().StartsWith("LOADCASE ", StringComparison.Ordinal));
            lines.InsertRange(at + 1, [
                "  LOADCASE \"CPM-NL0\"  TYPE  \"Nonlinear Static\"  INITCOND  \"NONE\"  MODALCASE  \"Modal\"  MASSSOURCE  \"Previous\"  ",
                "  LOADCASE \"CPM-NL0\"  LOADPAT  \"Dead\"  SF  1 ",
                "  LOADCASE \"CPM-NLI\"  TYPE  \"Nonlinear Static\"  INITCOND  \"CPM-NL0\"  MODALCASE  \"Modal\"  MASSSOURCE  \"Previous\"  ",
                "  LOADCASE \"CPM-NLI\"  LOADPAT  \"Dead\"  SF  1 ",
            ]);
            var target = E2kReader.Read(string.Join("\r\n", lines));
            var output = Path.Combine(Path.GetTempPath(), "cpm-case-start-" + Guid.NewGuid().ToString("N")[..8] + ".EDB");
            try
            {
                var r = EdbSave.Save(base00, target, output);
                Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                var back = E2kWriter.Write(EdbSave.Open(output));
                Check(back.Contains("LOADCASE  \"CPM-NLI\"  TYPE  \"Nonlinear Static\"  INITCOND  \"CPM-NL0\"", StringComparison.Ordinal),
                    "read back: " + string.Join(" / ", back.Split('\n').Where(l => l.Contains("CPM-NLI"))));
            }
            finally { File.Delete(output); }
        });
    }
}
