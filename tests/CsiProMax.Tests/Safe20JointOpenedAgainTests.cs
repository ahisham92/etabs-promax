using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;

/// <summary>
/// A joint drawn by itself is still in the Engine when the saved .FDB, .EDB or .SDB is opened again, and can be aligned and
/// merged there. SAFE's and ETABS's text has no line for such a joint, so it was in the file but not in the Engine (rerun
/// of every option on Ehab's RC-PN, 2026-12-23). Needs the models, which are not in the repository: CPM_SAFE20_OWN (the
/// saves folder), CPM_EDB_SMALL (00-base), CPM_COMMANDS_MODEL (the run copy) and CPM_SAP_P01 (the pile model).
/// </summary>
static class Safe20JointOpenedAgainTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        var own = Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is { Length: > 0 } folder ? Path.Combine(folder, "safe20-RC-PN-asis.FDB") : null;
        foreach (var start in new[] { own, Environment.GetEnvironmentVariable("CPM_EDB_SMALL"), Environment.GetEnvironmentVariable("CPM_COMMANDS_MODEL"), Environment.GetEnvironmentVariable("CPM_SAP_P01") }.OfType<string>().Distinct())
            if (File.Exists(start)) yield return ($"a joint drawn by itself in {Path.GetFileName(start)} is there when the file is opened again, and is aligned and merged", () => Run(start));
    }

    static void Run(string start)
    {
        var work = Path.Combine(Path.GetTempPath(), "cpm-lone-joint-" + Guid.NewGuid().ToString("N")[..8] + Path.GetExtension(start));
        File.Copy(start, work);
        try
        {
            CsiProMax.Model.StructuralModel Open() => (ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model;
            // Each step on the file opened afresh, as an engineer opens it the next day.
            void Step(string tool, string json)
            {
                var engine = new OfflineEtabs();
                engine.Replace(Open(), "");
                HandModel.Tools[tool].Invoke(JsonDocument.Parse(json).RootElement, engine);
                engine.SaveIntoOpenedFile();
            }
            var model = Open();
            var story = JsonSerializer.Serialize(model.Stories[^1].Name);
            var (left, right) = (model.Points.Min(p => p.X), model.Points.Max(p => p.X));
            // Clear of the model, in whole units of its own.
            var (step, y) = (Math.Max(1, Math.Round((right - left) / 100)), Math.Round(model.Points.Min(p => p.Y)));
            var x = Math.Round(right) + 10 * step;
            static string N(double v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);
            List<(double X, double Y)> Alone()
            {
                var m = Open();
                var used = m.Lines.SelectMany(l => new[] { l.PointI, l.PointJ }).Concat(m.Areas.SelectMany(r => r.PointNames)).ToHashSet();
                return m.PointAssigns.Where(a => a.Story == model.Stories[^1].Name && !used.Contains(a.Point)).Select(a => m.Point(a.Point)!).Select(p => (Math.Round(p.X, 6), Math.Round(p.Y, 6))).ToList();
            }
            var before = Alone();
            Console.WriteLine($"      {before.Count} joints on their own on the top story as it is");
            Step("add_joints", $$"""{"points":[[{{N(x)}},{{N(y)}}]],"stories":[{{story}}]}""");
            Check(Alone().Except(before).SequenceEqual([(x, y)]), "the joint after opening again: " + string.Join(" ", Alone().Except(before)));
            Step("align_joints", $$"""{"mode":"x","joints":[[{{N(x)}},{{N(y)}},{{story}}]],"value":{{N(x + step)}}}""");
            Check(Alone().Except(before).SequenceEqual([(x + step, y)]), "the aligned joint after opening again: " + string.Join(" ", Alone().Except(before)));
            // Two joints a step apart merged into one: the file holds one of them.
            Step("add_joints", $$"""{"points":[[{{N(x + 2 * step)}},{{N(y)}}]],"stories":[{{story}}]}""");
            var now = Open();
            string At(double px) => now.Points.Single(p => Math.Abs(p.X - px) < 1e-6 && Math.Abs(p.Y - y) < 1e-6 && now.PointAssigns.Any(a => a.Point == p.Name)).Name;
            Step("merge_joints", $$"""{"joints":["{{At(x + step)}}","{{At(x + 2 * step)}}"],"tolerance":{{N(1.5 * step)}}}""");
            Check(Alone().Except(before).Count() == 1, "the merged joints after opening again: " + string.Join(" ", Alone().Except(before)));
        }
        finally { File.Delete(work); }
    }
}
