using CsiProMax.ProgramFiles;

/// <summary>A joint taken out before a tendon's joints: the tendon's joint numbers go down one, as ETABS 23.2 saved FS23
/// of 2026-12-16 (W01-tendon with column C5, frame 558, deleted). Before this, any such delete was refused (Engine command
/// test delete_objects on 00-base). The save test needs CPM_BIG_TEST and the FINALSAVES folder (CPM_TONIGHT, tonight's results folder of
/// pc-captures); the other test runs anywhere.</summary>
static class EdbTendonJointTests
{
    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edb edits: a joint a tendon stands on is still refused, by name", () =>
        {
            var source = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Core/ProgramFiles/EdbEdits.TendonJoints.cs"));
            if (!source.Contains("which tendon") || !source.Contains("v.Number > number")) throw new Exception("the tendon joint rule is gone");
        });
        var big = Environment.GetEnvironmentVariable("CPM_BIG_TEST");
        var tonight = Environment.GetEnvironmentVariable("CPM_TONIGHT");
        if (big is not { Length: > 0 } || tonight is not { Length: > 0 }) yield break;
        var w01 = Path.Combine(big, "etabs-saves", "run-copy", "W01-tendon.EDB");
        var fs23 = Path.Combine(tonight, "FINALSAVES", "FS23", "FS23.EDB");
        if (!File.Exists(w01) || !File.Exists(fs23) || !File.Exists(Path.Combine(tonight, "FINALSAVES", "FS22", "FS22.EDB"))) yield break;
        yield return ("edb edits: column C5 deleted from W01-tendon gives ETABS's FS23, the tendon's joints moved down", () =>
        {
            var model = ProgramModel.Open(w01);
            new EdbEdits(model).DeleteFrame("558");
            AnalysisResults.ModelChanged(model);
            var written = Path.Combine(Path.GetTempPath(), $"cpm-tendon-joint-{Guid.NewGuid():N}.EDB");
            model.Write(written);
            model = ProgramModel.Open(written);
            File.Delete(written);
            var theirs = ProgramModel.Open(fs23);
            // What any save of a tendon file changes: FS22 is W02-tendon2 saved with nothing changed (its tendon delete
            // threw), so a kind of field that changes there is the save's, not the delete's.
            static string Kind(string path) => System.Text.RegularExpressions.Regex.Replace(path, @"/\d+", "/N");
            var big2 = Path.Combine(big, "etabs-saves", "run-copy", "W02-tendon2.EDB");
            var fs22 = Path.Combine(tonight, "FINALSAVES", "FS22", "FS22.EDB");
            var saveOnly = ProgramFileDiff.Of(ProgramModel.Open(big2), ProgramModel.Open(fs22), new HashSet<int> { 9, 10, 11 }).Select(d => d.Section + Kind(d.Path)).ToHashSet();
            var mesh = new[] { "/Shell@30/96", "/Shell@30/98", "/Shell@30/100", "/NumMeshPoints", "/NumMeshElements", "/S_FrameAutoMesh@1/" };
            var left = ProgramFileDiff.Of(model, theirs, new HashSet<int> { 9, 10, 11 })
                .Where(d => !d.Path.EndsWith("/Selected") && !(d.Section == 1 && d.Path.EndsWith("/ProjectInformation@6/14")) && !mesh.Any(d.Path.Contains))
                .Where(d => !saveOnly.Contains(d.Section + Kind(d.Path)))
                .ToList();
            if (Environment.GetEnvironmentVariable("CPM_DIFF_DUMP") is { Length: > 0 } dump) File.WriteAllLines(Path.Combine(dump, "FS23.diff.txt"), left.Select(d => $"{d.Section}{d.Path}: {d.Ours} | {d.Theirs}"));
            if (left.Count > 0) throw new Exception($"{left.Count} differences, first {string.Join("; ", left.Take(6).Select(d => $"{d.Section}{d.Path}: {d.Ours} | {d.Theirs}"))}");
        });
    }
}
