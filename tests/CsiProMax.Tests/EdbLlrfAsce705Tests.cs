using CsiProMax.ProgramFiles;

/// <summary>
/// Design > Live Load Reduction Factors, Tributary Area ASCE7-05 with Application to Columns "All Forces/Components", as
/// ETABS Plus 23.2 saved W07 of FINALSAVES2 from VD02 (2026-12-17): the code's field 2 goes 0 -> 2 and field 10 to 1; the
/// .e2k word is the form's, ASCE7-05.
/// </summary>
static class EdbLlrfAsce705Tests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edb llrf asce7-05: the code's number is 2, and the Engine's form offers it", () =>
        {
            Check(EdbEdits.LlrfCodeNumbers.TryGetValue("ASCE7-05", out var n) && n == 2, "ASCE7-05 is not 2");
            Check(CsiProMax.Assistant.Tools.EtabsDesignTools.LlrfCodes.Contains("ASCE7-05"), "the form has no ASCE7-05");
        });

        var root = "/mnt/project-files/pc-captures/tonight";
        var (vd02, w07) = (Path.Combine(root, "verify", "demcbl", "VD02-spandrel.EDB"), Path.Combine(root, "results", "FINALSAVES2", "W07", "W07.EDB"));
        yield return ("edb llrf asce7-05: written record for record as ETABS saved W07, and read back as its RLLF line", () =>
        {
            if (!File.Exists(vd02) || !File.Exists(w07)) return;
            var line = string.Join(" ", CsiProMax.E2k.E2kText.Tokenize(CsiProMax.E2k.E2kWriter.Write(EdbModel.Read(ProgramFile.Read(w07))).Split('\n').First(l => l.TrimStart().StartsWith("RLLF", StringComparison.Ordinal))));
            Check(line == "RLLF METHOD \"ASCE7-05\" USEDEFAULTMIN \"YES\" COLUMNALLFORCES \"YES\"", "W07 read as " + line);
            var model = ProgramModel.Open(vd02);
            new EdbEdits(model).SetLlrf(new EdbEdits.LlrfSpec(1, 2, 0, 0, true, 0.5, 0.4, [], [], AllForces: true));
            var output = Path.Combine(Path.GetTempPath(), "cpm-w07-llrf.EDB");
            model.Write(output);
            var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(w07), new HashSet<int> { 9, 10, 11 })
                .Where(d => d.Section == 1 && d.Path.StartsWith("/31/", StringComparison.Ordinal)).ToList();
            File.Delete(output);
            Check(diffs.Count == 0, diffs.Count + ": " + string.Join(" | ", diffs.Take(8).Select(d => $"{d.Path}: {d.Ours} / {d.Theirs}")));
        });
    }
}
