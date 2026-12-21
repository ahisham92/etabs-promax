using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// An area's edge release in SAFE 20.1's own file: Ehab's area-edge-release.FDB, SAFE 20.1's Assign > Shell > Edge
/// Releases, edge 1 of slab 1 of RC-PN released for bending moment (issue 784, 2026-12-21). The same release given to
/// RC-PN and saved by the Engine gives his file. Needs CPM_SAFE20_OWN = the saves folder.
/// </summary>
static class Safe20EdgeReleaseTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    const string Table = "Area Edge Release Assignments";

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is not { Length: > 0 } folder) yield break;
        var start = Path.Combine(folder, "safe20-RC-PN-asis.FDB");
        var theirs = Path.Combine(folder, "area-edge-release.FDB");
        if (!File.Exists(start) || !File.Exists(theirs)) yield break;

        yield return ("safe20 edge release: edge 1 of slab 1 released for moment in RC-PN as SAFE 20.1 saved it", () =>
        {
            Check(EdbEdits.EdgeMomentReleasesOf(ProgramModel.Open(theirs), "1").SequenceEqual([1]), "his save does not read as edge 1 of slab 1 released");
            var model = EdbSave.Open(start);
            var names = EdbModel.E2kWithNames(ProgramFile.Read(start)).Names;
            var key = names.Areas.Single(kv => kv.Value == "1").Key;
            var mine = model.AreaAssigns.Single(a => a.Label == key.Item1 && a.Story == key.Item2);
            AssignTables.Set(mine, new Dictionary<string, List<Dictionary<string, string>>> { [Table] = [new() { ["Edge"] = "1", ["ReleasedDOF"] = "Moment", ["StiffRot"] = "0" }] });
            var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-edge-release.FDB");
            try
            {
                var r = EdbSave.Save(start, model, output);
                Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                // His save also selected the objects (section 3) and redrew its views: the objects are what count.
                var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(theirs), new HashSet<int> { 1, 3, 6, 8, 9, 10, 11 });
                Check(diffs.Count == 0, string.Join(" | ", diffs.Take(6).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}")));
            }
            finally { File.Delete(output); }
        });
    }
}
