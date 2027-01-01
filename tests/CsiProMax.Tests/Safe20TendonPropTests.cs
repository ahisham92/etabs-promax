using CsiProMax.E2k;
using CsiProMax.ProgramFiles;

/// <summary>A tendon section written into SAFE 20.1's own file as SAFE 20.1 saved CPM-T1 (Ehab's one-change save
/// tendon-prop.FDB of SAFE 20's RC-PN example, branch ehab/safe20-own-saves, 2026-12-14; he handed tendons to us on issue
/// 784). Needs CPM_SAFE20_OWN = the saves folder (not in the repository).</summary>
static class Safe20TendonPropTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("safe20 tendon section: adding a tendon section is a SAFE 20.1 step", () =>
            Check(EdbSave.Safe20Writes("add tendon section CPM-T1"), "tendon sections are not a SAFE 20.1 step"));

        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is not { Length: > 0 } folder) yield break;
        var start = Path.Combine(folder, "safe20-RC-PN-asis.FDB");
        var theirs = Path.Combine(folder, "tendon-prop.FDB");
        if (!File.Exists(start) || !File.Exists(theirs)) yield break;

        yield return ("safe20 tendon section: CPM-T1 (A416Gr270, 98.7) written into SAFE 20.1's RC-PN as SAFE 20.1 saved it", () =>
        {
            var text = E2kWriter.Write(EdbSave.Open(start)).Split('\n').ToList();
            var at = text.FindIndex(l => l.TrimEnd() == "$ TENDON SECTIONS");
            Check(at >= 0, "the base has no tendon sections");
            text.Insert(at + 1, "  TENDONSECTION  \"CPM-T1\"  MATERIAL  \"A416Gr270\"  STRANDAREA  98.7");
            var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-tendon-prop.FDB");
            try
            {
                var model = E2kReader.Read(string.Join("\n", text));
                Safe20TendonDrawTests.AreaTables(EdbSave.Open(start), model);
                var r = EdbSave.Save(start, model, output);
                Check(r.Written && r.Edits.Contains("add tendon section CPM-T1"), "not written: " + string.Join(" | ", r.Refused) + "; the steps: " + string.Join(" | ", r.Edits));
                // SAFE's own save cleared the base's results and redrew its views (sections 1, 6, 8 to 11): the definitions are what count.
                var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(theirs), new HashSet<int> { 1, 6, 8, 9, 10, 11 });
                Check(diffs.Count == 0, string.Join(" | ", diffs.Take(6).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}")));
            }
            finally { File.Delete(output); }
        });
    }
}
