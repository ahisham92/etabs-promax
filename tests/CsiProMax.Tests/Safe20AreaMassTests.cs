using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// An area's added mass in SAFE 20.1's own file: Ehab's area-mass.FDB, SAFE 20.1's Assign > Shell > Additional Mass 1.5
/// lb-s²/ft per ft² on slab 1 of RC-PN (0.000868 lb-s²/in per in² in the file; issue 784, 2026-12-21). Its row read from
/// his save, put on the same slab of RC-PN and saved by the Engine, gives his file. Needs CPM_SAFE20_OWN = the saves folder.
/// </summary>
static class Safe20AreaMassTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    const string Table = "Area Assignments - Additional Mass";

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is not { Length: > 0 } folder) yield break;
        var start = Path.Combine(folder, "safe20-RC-PN-asis.FDB");
        var theirs = Path.Combine(folder, "area-mass.FDB");
        if (!File.Exists(start) || !File.Exists(theirs)) yield break;

        yield return ("safe20 area mass: slab 1's added mass written into RC-PN as SAFE 20.1 saved it", () =>
        {
            var saved = EdbSave.Open(theirs).AreaAssigns.Single(a => AssignTables.Row(a, Table).Count > 0);
            var row = AssignTables.Row(saved, Table);
            Check(saved.Label.Length > 0 && double.Parse(row.GetValueOrDefault("AddedMass") ?? "0", System.Globalization.CultureInfo.InvariantCulture) is > 0.000868 and < 0.000869,
                $"his save reads {saved.Label} {string.Join(" ", row)}");
            var model = EdbSave.Open(start);
            var mine = model.AreaAssigns.Single(a => a.Label == saved.Label && a.Story == saved.Story);
            AssignTables.Set(mine, new Dictionary<string, List<Dictionary<string, string>>> { [Table] = [new(row)] });
            var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-area-mass.FDB");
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
