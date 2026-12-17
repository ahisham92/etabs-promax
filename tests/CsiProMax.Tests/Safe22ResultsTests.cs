using CsiProMax.ProgramFiles;

/// <summary>Clearing the results of an analysed SAFE 22.7 file (format 23.01) when the Engine changes it: the run's
/// second ~LLRF pattern goes and the model's own stays. Needs CPM_SAFE22_FDB = an analysed SAFE 22.7 .FDB with two ~LLRF
/// patterns (Ahmed's file 2, pc-captures/safe-samples/fdb-v23.01/...061520_00.FDB; Ahmed 2026-12-17).</summary>
static class Safe22ResultsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAFE22_FDB") is not { Length: > 0 } path || !File.Exists(path)) yield break;
        yield return ("safe22 results: clearing an analysed SAFE 22.7 file takes the run's second ~LLRF pattern, not the model's own", () =>
        {
            var m = ProgramModel.Open(ProgramFile.Read(File.ReadAllBytes(path)));
            static List<int> Llrf(ProgramModel m) => m.Section(6).Items![0].Items!.Select((v, i) => (v, i)).Where(x => x.v.Field("Name")?.Text == "~LLRF").Select(x => x.i).ToList();
            var before = Llrf(m);
            Check(before.Count == 2, "the file does not have two ~LLRF patterns: " + string.Join(",", before));
            var count = m.Section(6).Items![0].Items!.Count;
            var done = AnalysisResults.Clear(m);
            var back = ProgramModel.Open(ProgramFile.Read(m.Write()));
            Check(Llrf(back).SequenceEqual([before[0]]), "the model's own ~LLRF pattern did not stay alone: " + string.Join(",", Llrf(back)));
            Check(back.Section(6).Items![0].Items!.Count == count - 1, "not exactly one pattern was taken out");
            Check(!AnalysisResults.Has(back), "the file still has results: " + string.Join("; ", done));
        });
    }
}
