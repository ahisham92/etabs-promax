using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;

/// <summary>
/// A joint drawn by itself in SAFE 20.1's own file is still in the Engine when the saved file is opened again, and can be
/// aligned and merged there. SAFE's text has no line for such a joint, so it was in the file but not in the Engine
/// (rerun of every option on Ehab's RC-PN, 2026-12-23). Needs CPM_SAFE20_OWN = the saves folder (not in the repository).
/// </summary>
static class Safe20JointOpenedAgainTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is not { Length: > 0 } folder) yield break;
        var start = Path.Combine(folder, "safe20-RC-PN-asis.FDB");
        if (!File.Exists(start)) yield break;

        yield return ("SAFE 20.1 .FDB: a joint drawn by itself is there when the file is opened again, and is aligned and merged", () =>
        {
            var work = Path.Combine(Path.GetTempPath(), "cpm-safe20-lone-joint-" + Guid.NewGuid().ToString("N")[..8] + ".FDB");
            File.Copy(start, work);
            try
            {
                // Each step on the file opened afresh, as an engineer opens it the next day.
                void Step(string tool, string json)
                {
                    var engine = new OfflineEtabs();
                    engine.Replace((ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model, "");
                    HandModel.Tools[tool].Invoke(JsonDocument.Parse(json).RootElement, engine);
                    engine.SaveIntoOpenedFile();
                }
                List<(double X, double Y)> Alone()
                {
                    var m = (ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model;
                    return m.PointAssigns.Where(a => a.Story == "Story1" && !m.Lines.Any(l => l.PointI == a.Point || l.PointJ == a.Point) && !m.Areas.Any(r => r.PointNames.Contains(a.Point)))
                        .Select(a => m.Point(a.Point)!).Select(p => (p.X, p.Y)).ToList();
                }
                var before = Alone();
                Step("add_joints", """{"points":[[777,333]],"stories":["Story1"]}""");
                Check(Alone().Except(before).SequenceEqual([(777, 333)]), "the joint after opening again: " + string.Join(" ", Alone()));
                Step("align_joints", """{"mode":"x","joints":[[777,333,"Story1"]],"value":800}""");
                Check(Alone().Except(before).SequenceEqual([(800, 333)]), "the aligned joint after opening again: " + string.Join(" ", Alone()));
                // Two joints 1 in apart merged into one: the file holds one of them.
                Step("add_joints", """{"points":[[801,333]],"stories":["Story1"]}""");
                var m = (ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model;
                var (a, b) = (m.Points.Single(p => p.X == 800 && p.Y == 333).Name, m.Points.Single(p => p.X == 801 && p.Y == 333).Name);
                Step("merge_joints", $$"""{"joints":["{{a}}","{{b}}"],"tolerance":2}""");
                Check(Alone().Except(before).Count() == 1, "the merged joints after opening again: " + string.Join(" ", Alone()));
            }
            finally { File.Delete(work); }
        });
    }
}
