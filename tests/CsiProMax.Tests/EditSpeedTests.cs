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
        foreach (var (target, file) in new[] { ("ETABS", "etabs23-forms-scratch.e2k"), ("SAP2000", "sap2000-test-frame.s2k"), ("SAFE", "safe-RC-PN-v23.f2k") })
            yield return ($"live view: after random edits, undo and redo of a {target} model the window sent only the changes has the whole model", () =>
            {
                var e = new OfflineEtabs(OfflineEtabs.Load(Path.Combine(AppContext.BaseDirectory, "samples", file)), Path.Combine(Path.GetTempPath(), file));
                var view = new LiveView();
                var random = new Random(77);
                var tools = HandModel.Tools.Values.Where(t => t.Ask != Ask.Never && ModelFuzz.Fuzzed(t)).ToList();
                var page = LiveView.Whole(e);
                view.Page(e, false);
                int rev = e.Revision, late = rev, deltas = 0;
                var done = "";
                for (var i = 0; i < 1500 && deltas < 60; i++)
                {
                    var n = random.Next(12);
                    if (n == 0) { e.GoSteps(true, random.Next(1, 4)); done = "undo"; }
                    else if (n == 1) { e.GoSteps(false, random.Next(1, 4)); done = "redo"; }
                    else
                    {
                        var tool = tools[random.Next(tools.Count)]; done = tool.Name;
                        try { tool.Invoke(JsonDocument.Parse(ModelFuzz.Make(tool.Schema, ModelFuzz.Names(e.Model), random).ToJsonString()).RootElement, e); }
                        catch (Exception ex) when (ex is ToolInputException or EtabsException) { continue; }
                    }
                    var answer = view.Answer(e, $"rev={rev}&late={late}");
                    if (e.Revision == rev) { Check(answer.Length == 0, "an answer though nothing moved"); continue; }
                    var said = JsonNode.Parse(answer)!.AsObject();
                    Check(said["pack"] is null, $"{done}: the whole model was sent");
                    Apply(page, said); rev = said["rev"]!.GetValue<int>(); deltas++;
                    Apply(page, JsonNode.Parse(view.Answer(e, $"rev={rev}&late={late}"))!.AsObject()); late = rev;
                    Check(rev == e.Revision && view.Answer(e, $"rev={rev}&late={late}").Length == 0, "the window is not at the model's revision");
                    var whole = LiveView.Whole(e);
                    foreach (var o in new[] { page, whole }) foreach (var k in new[] { "created", "timing", "read_rows" }) o["manifest"]!.AsObject().Remove(k);
                    // The joints keep their places in the window, the new ones last: the same joints, and a window opened now has that order too.
                    List<string> Joints(JsonNode of) => of["model"]!["points"]!.AsArray().Select(p => p!.ToJsonString()).ToList();
                    var joints = Joints(page);
                    Check(joints.Order(StringComparer.Ordinal).SequenceEqual(Joints(whole).Order(StringComparer.Ordinal)), $"after {done} the window has other joints than the model");
                    Check(joints.SequenceEqual(Joints(JsonNode.Parse(view.Answer(e, "rev=-5&late=-5"))!["pack"]!)), $"after {done} a window opened now has its joints in another order");
                    whole["model"]!["points"] = page["model"]!["points"]!.DeepClone();
                    var where = Differs(page, whole, "");
                    Check(where is null, $"after {done} the window differs from the model at {where}");
                }
                Check(deltas > 30, $"only {deltas} changes");
                Check(JsonNode.Parse(view.Answer(e, "rev=-5&late=-5"))!["pack"] is JsonObject, "a window at a state not known gets the whole model");
            });
        yield return ("results kept: choosing cases to run and design settings leave the analysis's results, any other change takes them away", () =>
        {
            var e = new OfflineEtabs(Tower(2, 2));
            var ran = e.History.AsItStands();
            (bool Kept, bool Design) Now() => (AnalysisInput.Same(ran, e.History.AsItStands(), out var d), d);
            Check(Now() == (true, true), "nothing changed");
            Invoke(e, "set_load_cases_to_run", new { not_run = new[] { e.Model.LoadCases[0].Name } });
            Check(Now() == (true, true), "a case not to run takes the results away");
            (e.Model.DefinitionTables ??= [])["Concrete Frame Design Preferences - ACI 318-19"] = [new() { ["PhiTension"] = "0.9" }]; e.NoteStep("Preferences");
            Check(Now() == (true, false), "design preferences: the analysis stays and the design goes");
            (e.Model.LineAssigns[0].Tables ??= [])["Steel Frame Design Overwrites - AISC 360-16"] = [new() { ["FrameType"] = "SMF" }]; e.NoteStep("Overwrites");
            Check(Now() == (true, false), "design overwrites of a frame");
            Invoke(e, "set_section", new { frames = new[] { e.Frames()[0].Name }, section = e.FrameSections().First(s => s != e.Frames()[0].Section) });
            Check(!Now().Kept, "a new section keeps the results of the old one");
            e.GoSteps(true, 1);
            Check(Now() == (true, false), "and undone, the results are the model's again");
            e.GoSteps(true, 3);
            Check(Now() == (true, true), "all undone");
            foreach (var t in new[] { "Concrete Beam Overwrites - ACI 318-19", "Concrete Column Overwrites - Eurocode 2-2004", "Concrete Shell Overwrites - Eurocode 2-2004", "Shear Wall Pier Design Overwrites - ACI 318-19", "Overwrites - Steel Design - AISC 360-16", "Composite Beam Design Overwrites - AISC 360-16" })
                Check(AnalysisInput.IsDesign(t), t + " is the design's own");
            Check(!AnalysisInput.IsDesign("Slab Property Overwrites") && !AnalysisInput.IsDesign("Concrete Material Data"), "what the analysis reads is not");
            Invoke(e, "define_load_pattern", new { name = "MORE", type = "Live" });
            Check(!Now().Kept, "a new load pattern keeps the results");
        });
        yield return ("live view: one section, or one deleted frame, on a tower is sent as a few rows", () =>
        {
            var e = new OfflineEtabs(Tower());
            var view = new LiveView();
            var whole = view.Page(e, false).Length;
            var rev = e.Revision;
            Invoke(e, "set_section", new { frames = new[] { e.Frames()[5].Name }, section = e.FrameSections()[^1] });
            var answer = System.Text.Encoding.UTF8.GetString(view.Answer(e, $"rev={rev}&late={rev}"));
            Check(answer.Length < 1500, $"{answer.Length} characters for one frame: {answer[..Math.Min(1500, answer.Length)]}");
            // One deleted column sent every joint of the tower that came after its own (472,000 characters, 2026-12-31).
            rev = e.Revision;
            Invoke(e, "delete_objects", new { frames = new[] { e.Frames()[5].Name } });
            answer = System.Text.Encoding.UTF8.GetString(view.Answer(e, $"rev={rev}&late={rev}"));
            Check(answer.Length < 1500, $"{answer.Length} characters for one deleted frame: {answer[..Math.Min(1500, answer.Length)]}");
        });
        yield return ("undo steps: long lists compared in pieces side by side differ where they do", () =>
        {
            var random = new Random(5);
            for (var round = 0; round < 60; round++)
            {
                var was = Enumerable.Range(0, 20_000 + round).ToList(); var now = was.ToList();
                for (var k = random.Next(4); k > 0; k--)
                {
                    var at = random.Next(now.Count);
                    switch (random.Next(3)) { case 0: now[at] = -1 - k; break; case 1: now.RemoveAt(at); break; default: now.Insert(at, -100 - k); break; }
                }
                var made = new List<int>(); var from = 0;
                var runs = ListRuns.Of(was, now, (x, y) => x == y);
                foreach (var r in runs) { while (from < r.WasAt) made.Add(was[from++]); Check(made.Count == r.NowAt, "a run is not where it says"); made.AddRange(now.GetRange(r.NowAt, r.Put)); from += r.Gone; }
                while (from < was.Count) made.Add(was[from++]);
                Check(made.SequenceEqual(now), $"round {round}: the runs do not make the newer list");
                Check(runs.Count <= 3, $"{runs.Count} runs for three changes at most");
            }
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

    /// <summary>What viewer.html's livePatch does with an answer.</summary>
    static void Apply(JsonObject pack, JsonObject said)
    {
        JsonObject model = pack["model"]!.AsObject(), tables = pack["tables"]!.AsObject();
        static void Runs(JsonArray list, JsonNode? runs)
        {
            foreach (var r in runs as JsonArray ?? [])
            {
                int at = r![0]!.GetValue<int>(), gone = r[1]!.GetValue<int>();
                for (var i = 0; i < gone; i++) list.RemoveAt(at);
                foreach (var x in r[2]!.AsArray()) list.Insert(at++, x?.DeepClone());
            }
        }
        static void Put(JsonObject to, JsonNode? from) { foreach (var (k, v) in from as JsonObject ?? []) if (v is null) to.Remove(k); else to[k] = v.DeepClone(); }
        if (said["manifest"] is { } man) pack["manifest"] = man.DeepClone();
        foreach (var (k, runs) in said["model"] as JsonObject ?? []) Runs(model[k]!.AsArray(), runs);
        if (said["assign"] is JsonObject { Count: > 0 } assign)
        {
            var all = model["assign"] as JsonObject ?? []; model["assign"] = all;
            var names = new JsonArray[2];
            foreach (var (part, i) in new[] { ("f", 0), ("a", 1), ("j", 2) })
            {
                var to = all[part] as JsonObject ?? []; all[part] = to;
                if (i < 2) names[i] = new JsonArray(to.Select(x => (JsonNode)x.Key).ToArray());
                if (assign[part] is not JsonObject change) continue;
                foreach (var n in change["gone"]!.AsArray()) to.Remove(n!.GetValue<string>());
                Put(to, change["set"]);
                if (i < 2) Runs(names[i], change["names"]); else foreach (var k in to.Where(x => x.Value!.AsObject().Count == 0).Select(x => x.Key).ToList()) to.Remove(k);
            }
            var uid = 0;
            foreach (var (part, i) in new[] { ("f", 0), ("a", 1) }) foreach (var n in names[i]) all[part]![n!.GetValue<string>()]!["uid"] = ++uid;
            // In their order again, as the page keeps it beside them.
            foreach (var (part, i) in new[] { ("f", 0), ("a", 1) }) { var was = all[part]!.AsObject(); all[part] = new JsonObject(names[i].Select(n => KeyValuePair.Create(n!.GetValue<string>(), was[n!.GetValue<string>()]?.DeepClone()))); }
            foreach (var k in all.Where(x => x.Value!.AsObject().Count == 0).Select(x => x.Key).ToList()) all.Remove(k);
            if (all.Count == 0) model.Remove("assign");
        }
        Put(model, said["whole"]); Put(tables, said["tables"]);
        foreach (var (k, runs) in said["rows"] as JsonObject ?? []) Runs(tables[k]!["rows"]!.AsArray(), runs);
    }

    // Where two answers differ (the order of an object's names is none).
    static string? Differs(JsonNode? a, JsonNode? b, string at)
    {
        if (JsonNode.DeepEquals(a, b)) return null;
        if (a is JsonObject x && b is JsonObject y) return x.Select(k => k.Key).Union(y.Select(k => k.Key)).Select(k => Differs(x[k], y[k], at + "/" + k)).FirstOrDefault(d => d is not null);
        if (a is JsonArray p && b is JsonArray q && p.Count == q.Count) return p.Select((v, i) => Differs(v, q[i], at + "/" + i)).FirstOrDefault(d => d is not null);
        // 1 and 1.0 are the same number.
        if (a is JsonValue && b is JsonValue && double.TryParse(a.ToJsonString(), out var m) && double.TryParse(b.ToJsonString(), out var n) && m == n) return null;
        string Short(JsonNode? v) { var t = v?.ToJsonString() ?? "nothing"; return t.Length > 200 ? t[..200] : t; }
        return $"{at}: {Short(a)} and {Short(b)}";
    }

    static void Invoke(OfflineEtabs e, string tool, object args) => HandModel.Tools[tool].Invoke(JsonSerializer.SerializeToElement(args), e);

    // The file it was opened from is no part of a step.
    static string Text(StructuralModel m) { var from = m.OpenedFrom; m.OpenedFrom = null; try { return ModelFile.ToJson(m); } finally { m.OpenedFrom = from; } }
}
