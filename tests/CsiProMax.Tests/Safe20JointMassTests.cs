using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// A joint's added mass in SAFE 20.1's own file: Ehab's joint-mass.FDB, SAFE 20.1's Assign > Joint > Additional Mass on
/// joint 1 of RC-PN (MassXY 1.5 lb-s²/ft, 0.125 lb-s²/in in the file; issue 784, 2026-12-17). Its row read from his save,
/// put on the same joint of RC-PN and saved by the Engine, gives his file. Needs CPM_SAFE20_OWN = the saves folder.
/// </summary>
static class Safe20JointMassTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is not { Length: > 0 } folder) yield break;
        var start = Path.Combine(folder, "safe20-RC-PN-asis.FDB");
        var theirs = Path.Combine(folder, "joint-mass.FDB");
        if (!File.Exists(start) || !File.Exists(theirs)) yield break;

        yield return ("safe20 joint mass: joint 1's added mass written into RC-PN as SAFE 20.1 saved it", () =>
        {
            var saved = EdbSave.Open(theirs).PointAssigns.Single(a => AssignTables.Row(a, EdbModel.JointMassTable).Count > 0);
            var row = AssignTables.Row(saved, EdbModel.JointMassTable);
            Check(saved.Point == "1" && row.GetValueOrDefault("MassXY") == "0.125", $"his save reads {saved.Point} {string.Join(" ", row)}");
            var model = EdbSave.Open(start);
            var mine = model.PointAssigns.Single(a => a.Point == saved.Point && a.Story == saved.Story);
            AssignTables.Set(mine, new Dictionary<string, List<Dictionary<string, string>>> { [EdbModel.JointMassTable] = [new(row)] });
            var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-joint-mass.FDB");
            try
            {
                var r = EdbSave.Save(start, model, output);
                Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                // His save also selected the joints (section 3) and redrew its views: the objects are what count.
                var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(theirs), new HashSet<int> { 1, 3, 6, 8, 9, 10, 11 });
                Check(diffs.Count == 0, string.Join(" | ", diffs.Take(6).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}")));
            }
            finally { File.Delete(output); }
        });
    }
}
