using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;

/// <summary>The quick look-ups of a large model (Ahmed 2026-12-31: edits, undo and redo at once on a tower) give what the
/// slow ones gave, also after the lists were changed behind their back.</summary>
static class EditSpeedTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static StructuralModel Tower(int bays = 6, int stories = 8) =>
        Templates.ConcreteFrame("Tower", Enumerable.Repeat(6.0, bays).ToArray(), Enumerable.Repeat(5.0, bays).ToArray(), stories, 3.2);

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edit speed: an item is found by name after renames, deletes, moves and a new list", () =>
        {
            var m = Tower();
            var random = new Random(12);
            void Same(string when)
            {
                foreach (var a in m.LineAssigns.Where((_, i) => i % 7 == 0).Concat(m.LineAssigns.TakeLast(3)).ToList())
                    Check(m.LineOn(a.Label, a.Story) == m.LineAssigns.Find(x => x.Label == a.Label && x.Story == a.Story), $"{when}: {a.Label}@{a.Story} is another frame");
                foreach (var l in m.Lines.ToList()) Check(m.Line(l.Label) == l, $"{when}: {l.Label} is another line");
                Check(m.LineOn("no such", "Story1") is null && m.Point("no such") is null, when + ": something was found that is not there");
            }
            Same("as built");
            for (var k = 0; k < 40; k++) m.LineAssigns.RemoveAt(random.Next(m.LineAssigns.Count));
            Same("after deletes");
            m.Lines[3].Label = "RENAMED"; m.LineAssigns.Where((_, i) => i % 11 == 0).ToList().ForEach(a => a.Label = "R" + a.Label);
            Same("after renames");
            m.LineAssigns.Reverse();
            Same("in another order");
            m.LineAssigns = m.LineAssigns.Skip(5).ToList();
            Same("in a new list");
            m.LineAssigns.Add(new LineAssign { Label = "NEW", Story = "Story1" });
            Check(m.LineOn("NEW", "Story1") is not null, "an added frame is not found");
        });
        yield return ("edit speed: a place in plan is the first point there, within the tolerance, on cell edges too", () =>
        {
            var random = new Random(5);
            var points = Enumerable.Range(0, 400).Select(i => new PlanPoint { Name = "P" + i, X = random.Next(-8, 8) + (i % 3 - 1) * 4e-4, Y = random.Next(-8, 8) + (i % 5 - 2) * 3e-4 }).ToList();
            var places = new PlanPlaces(points, 1e-3);
            for (var i = 0; i < 4000; i++)
            {
                var (x, y) = (random.Next(-9, 9) + (random.NextDouble() - 0.5) * 3e-3, random.Next(-9, 9) + (random.NextDouble() - 0.5) * 3e-3);
                Check(places.At(x, y) == points.Find(p => Math.Abs(p.X - x) <= 1e-3 && Math.Abs(p.Y - y) <= 1e-3), $"another point at {x}, {y}");
            }
        });
        yield return ("edit speed: joints and slabs of a model are listed as before", () =>
        {
            var e = new OfflineEtabs(Tower());
            e.Model.AreaAssigns[4].Extra.Add(["OPENING", "\"Yes\""]);
            var opening = e.Model.AreaAssigns[4];
            Check(e.Areas().Count == e.Model.AreaAssigns.Count - 1 && e.Areas().All(a => a.Name != opening.Label + "@" + opening.Story), "an opening is listed as a slab");
            var levels = new StoryLevels(e.Model);
            for (var i = 0; i < e.Model.Stories.Count; i++) Check(levels.Elevation(i) == e.Model.Elevation(i) && levels.Index(e.Model.Stories[i].Name.ToUpperInvariant()) == i, "a story stands elsewhere");
            Check(e.Points().Count == 49 * 9 && e.Points().DistinctBy(p => p.Name).Count() == 49 * 9, $"{e.Points().Count} joints");
        });
        foreach (var (target, file) in new[] { ("ETABS", "etabs23-forms-scratch.e2k"), ("SAP2000", "sap2000-test-frame.s2k"), ("SAFE", "safe-RC-PN-v23.f2k") })
            yield return ($"undo steps: random edits of a {target} model go back and forward exactly", () =>
            {
                var e = OfflineEtabs.Load(Path.Combine(AppContext.BaseDirectory, "samples", file)) is var m ? new OfflineEtabs(m, Path.Combine(Path.GetTempPath(), file)) : null!;
                var random = new Random(31);
                var tools = HandModel.Tools.Values.Where(t => t.Ask != Ask.Never && ModelFuzz.Fuzzed(t)).ToList();
                var said = new List<string> { Text(e.Model) };
                var names = new List<string>();
                for (var i = 0; i < 1500 && said.Count < 70; i++)
                {
                    var tool = tools[random.Next(tools.Count)];
                    var before = Text(e.Model);
                    var args = ModelFuzz.Make(tool.Schema, ModelFuzz.Names(e.Model), random).ToJsonString();
                    try { tool.Invoke(JsonDocument.Parse(args).RootElement, e); }
                    catch (Exception ex) when (ex is ToolInputException or EtabsException) { Check(Text(e.Model) == before, $"{tool.Name} was refused and left something behind"); }
                    Check(Text(e.History.Kept) == Text(e.Model), $"after {tool.Name} the kept copy is not the model");
                    if (Text(e.Model) == before) continue;
                    said.Add(Text(e.Model)); names.Add(tool.Name);
                }
                Check(said.Count > 30, $"only {said.Count} edits went through");
                Check(e.History.Undos.Count == said.Count - 1, $"{e.History.Undos.Count} steps for {said.Count - 1} edits");
                for (var i = said.Count - 2; i >= 0; i--) { e.GoSteps(true, 1); Check(Text(e.Model) == said[i] && Text(e.History.Kept) == said[i], $"undo of {names[i]} (step {i}) is not the model before it"); }
                for (var i = 1; i < said.Count; i++) { e.GoSteps(false, 1); Check(Text(e.Model) == said[i] && Text(e.History.Kept) == said[i], $"redo of {names[i - 1]} is not the model after it"); }
                Check(e.GoSteps(true, 25).Count == 25 && Text(e.Model) == said[^26], "25 steps at once");
                Check(e.GoSteps(false, 1000).Count == 25 && Text(e.Model) == said[^1], "all of them forward");
            });
        yield return ("undo steps: a step holds only what changed, also for items deleted all over the list", () =>
        {
            var e = new OfflineEtabs(Tower());
            var first = Text(e.Model);
            Invoke(e, "set_section", new { frames = new[] { e.Frames()[5].Name }, section = e.FrameSections()[^1] });
            Check(e.History.Items == 2, $"a section on one frame keeps {e.History.Items} items");
            var some = e.Frames().Where((_, i) => i % 40 == 0).Select(f => f.Name).ToArray();
            Invoke(e, "delete_objects", new { frames = some });
            Check(e.History.Items < some.Length * 4 + 10, $"{some.Length} deleted frames keep {e.History.Items} items");
            Check(e.GoSteps(true, 2).Count == 2 && Text(e.Model) == first, "both undone");
        });
        yield return ("undo steps: a unit shown meanwhile stays, another model opened is one step, and a save keeps the list", () =>
        {
            HandModel.Reset();
            var e = new OfflineEtabs(Tower(2, 2));
            Invoke(e, "define_load_pattern", new { name = "ONE", type = "Live" });
            var one = Text(e.Model);
            Invoke(e, "move_objects", new { objects = new[] { e.Frames().First(f => f.Kind == "beam").Name }, dx = 0.5 });
            Invoke(e, "set_display_units", new { force = "N", length = "mm" });
            Check(e.History.Undos.Count == 2, "showing other units is no step");
            e.GoSteps(true, 1);
            Check(e.Model.Units.Length.Equals("MM", StringComparison.OrdinalIgnoreCase), "undo put the shown units back");
            Invoke(e, "set_display_units", new { own = true });
            // (Showing other units writes some words of the text anew, 7.85E-05 as 0.0000785: the numbers are compared.)
            var was = ModelFile.FromJson(one);
            Check(e.Model.Points.Zip(was.Points).All(p => p.First.X == p.Second.X && p.First.Y == p.Second.Y) && e.Model.Points.Count == was.Points.Count && e.Model.Lines.Count == was.Lines.Count, "the moved beam is not back where it was");
            one = Text(e.Model);
            var path = e.Path;
            e.Replace(Tower(1, 1), "other.e2k"); e.NoteStep("Open other");
            Invoke(e, "define_load_pattern", new { name = "TWO", type = "Live" });
            Check(e.GoSteps(true, 2).SequenceEqual(["TWO", "Open other"]) || e.History.Undos.Count == 1, "the list goes over the opened model");
            Check(Text(e.Model) == one && e.Path == path, $"the first model does not stand again ({e.Path}): " + string.Join("; ", Text(e.Model).Split('\n').Zip(one.Split('\n')).Where(x => x.First != x.Second).Take(3)));
            e.GoSteps(false, 2);
            Check(e.Path == "other.e2k" && e.Model.LoadPatterns.Exists(p => p.Name == "TWO") && !e.Model.LoadPatterns.Exists(p => p.Name == "ONE"), "and the other one after redo");
            var folder = Directory.CreateTempSubdirectory("cpm-steps").FullName;
            try { Invoke(e, "save_model_as", new { name = "steps", folder }); Check(e.History.Undos.Count == 3 && e.GoSteps(true, 1).Count == 1 && !e.Model.LoadPatterns.Exists(p => p.Name == "TWO") && e.Path.Contains("steps"), "a save takes the list away, or an undo after it the file"); }
            finally { Directory.Delete(folder, true); }
        });
    }

    static void Invoke(OfflineEtabs e, string tool, object args) => HandModel.Tools[tool].Invoke(JsonSerializer.SerializeToElement(args), e);

    // The file it was opened from is no part of a step.
    static string Text(StructuralModel m) { var from = m.OpenedFrom; m.OpenedFrom = null; try { return ModelFile.ToJson(m); } finally { m.OpenedFrom = from; } }
}
