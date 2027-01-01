using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Towers allowed, added, renamed, deleted or given up (Edit > Edit Towers, Stories and Grid Systems; Ahmed 2026-12-31) in ETABS's own
/// file. New towers and names go in first, then everything else by the ordinary save, with a deleted tower still there but
/// empty, and last the empty towers go. Each of the three is read back and compared with the Engine's own words for the same step.
/// </summary>
public static partial class EdbSave
{
    /// <summary>On while the ordinary save goes through what the towers' own steps left it.</summary>
    [ThreadStatic] static bool towersDone;

    static IEnumerable<double> Levels(StructuralModel m, string tower) => m.Stories.Select((s, i) => (s.Tower, Z: Math.Round(m.Elevation(i), 4))).Where(x => x.Tower == tower).Select(x => x.Z);

    static Result? SaveTowers(ProgramFile file, string source, StructuralModel before, StructuralModel target, string output, byte[]? shapes)
    {
        if (!file.Program.StartsWith("ETABS", StringComparison.Ordinal)) return null; // ETABS itself
        if (towersDone || before.Towers is null && target.Towers is null) return null;
        EdbModel.MakeWriter(file).PutTowers(before);
        var had = before.Towers?.Select(t => t.Name).ToList() ?? [];
        var now = target.Towers?.Select(t => t.Name).ToList() ?? [];
        var colours = (target.Towers ?? []).Where(t => t.Color is { Length: > 0 } && before.Towers?.Find(b => b.Name == (had.Contains(t.Name) ? t.Name : t.InFile)) is { } b && TowerColour(b.Color) != TowerColour(t.Color) && TowerColour(t.Color) is not null).ToList();
        var notes = (target.Towers ?? []).Where(t => (t.Notes ?? "") != (before.Towers?.Find(b => b.Name == (had.Contains(t.Name) ? t.Name : t.InFile))?.Notes ?? "")).ToList();
        if (had.SequenceEqual(now) && colours.Count == 0 && notes.Count == 0 && !Towers.Several(before)) return null;

        var edits = new List<string>();
        var first = Clone(before); // what the file says after the names and the new towers
        var filed = before.Stories.Select(s => s.Name).Zip(first.Stories).ToDictionary(x => x.Second, x => x.First); // each story's name in the file
        Action<ProgramModel> Do = m => { };
        void Step(string what, Action<StructuralModel> model, Action<ProgramModel> records) { edits.Add(what); model(first); var so = Do; Do = m => { so(m); records(m); }; }

        var end = Clone(target); // what the ordinary save is given: the deleted towers still there, with nothing on them
        var goes = new List<string>();
        List<(string Tower, List<(bool Area, string Label, string Story)> Of, List<string> Frames, List<string> Areas)> assigned = [];
        HashSet<string> stood = new(StringComparer.Ordinal); // the plan points a tower that goes gave its joints from
        try
        {
            if (before.Towers is null) Step("allow multiple towers", Towers.Allow, m => TowerEdits.Allow(m, true));
            var names = first.Towers!.Select(t => t.Name).ToList();
            // Not allowed any more: the tower kept is the one whose stories and objects the Engine's model has.
            var kept = target.Towers is null ? Retained(first, target) : null;
            if (kept is not null) { Towers.Allow(end); Towers.Rename(end, "T1", kept); }
            foreach (var t in end.Towers!.Where(t => !names.Contains(t.Name)).ToList())
                if (t.InFile is { } was && names.Contains(was) && !end.Towers!.Exists(x => x.Name == was)) Step($"rename tower {was} to {t.Name}", m => Towers.Rename(m, was, t.Name), m => TowerEdits.Rename(m, was, t.Name));
            foreach (var t in end.Towers!.Where(t => !first.Towers!.Exists(x => x.Name == t.Name)).ToList())
            {
                var stories = Towers.StoriesOf(end, t.Name);
                var system = Towers.PlainSystems(end, t.Name).FirstOrDefault();
                if (stories.Count < 2 || system.Name is null) return new Result(false, edits, [$"tower {t.Name} has no story or no grid system"]);
                var levels = new List<TowerEdits.Level>();
                for (var i = stories.Count - 1; i >= 0; i--)
                {
                    var similar = StoryGridOptions.SimilarTo(stories[i]) is { } s ? stories.Count - stories.FindIndex(x => x.Name == s) : 0;
                    levels.Add(new(Towers.Plain(end, t.Name, stories[i].Name), i == 0 ? 0 : stories[i].Height, end.Elevation(end.Stories.IndexOf(stories[i])), StoryGridOptions.IsMaster(stories[i]), similar > stories.Count ? 0 : similar));
                }
                double? bubble = StoryGridOptions.Get(system.Extra, "BUBBLESIZE") is { } size && double.TryParse(size, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : null;
                Step($"add tower {t.Name}, {levels.Count - 1} stories", m => Towers.AddAs(m, end, t.Name), m => TowerEdits.Add(m, t.Name, levels, system.Name, bubble, TowerColour(t.Color) ?? 0xFF0000));
            }
            foreach (var t in colours) Step($"tower {t.Name}: colour {t.Color}", _ => { }, m => TowerEdits.Colour(m, t.Name, TowerColour(t.Color)!.Value));
            foreach (var t in notes) Step($"tower {t.Name}: notes", _ => { }, m => TowerEdits.Notes(m, t.Name, t.Notes));
            assigned = Assigned(file, first, end, filed);
            foreach (var (tower, of, frames, areas) in assigned)
            {
                Dictionary<(bool Area, string Label, string Story), string> labels = [];
                List<PlanPoint> points = [];
                Step($"{of.Count} object{(of.Count == 1 ? "" : "s")} assigned to tower {tower}{(areas.Count > 0 ? NotProvenMark : "")}", m => { labels = Towers.AssignNamed(m, of, tower); points = [.. m.Points]; },
                    m => TowerEdits.Assign(m, Named(false, frames), Named(true, areas), points, tower));
                Dictionary<string, string> Named(bool area, List<string> unique) => of.Where(x => x.Area == area).Zip(unique).ToDictionary(x => x.Second, x => labels[x.First]);
            }
            goes = first.Towers!.Select(t => t.Name).Where(n => !end.Towers!.Exists(t => t.Name == n)).ToList();
            if (goes.Count > 0)
            {
                var asFiled = ProgramModel.Open(file, null, towersAsFiled: true);
                foreach (var gone in goes)
                    if (filed.FirstOrDefault(x => x.Key.Tower == gone).Value is { } story && before.Stories.Find(s => s.Name == story)?.Tower is { } old && TowerEdits.Lends(asFiled, old))
                        Step($"tower {gone}'s joints under other towers' objects given to those towers", m => Towers.GiveJoints(m, gone), m => stood.UnionWith(TowerEdits.GiveJoints(m, gone)));
            }
            foreach (var gone in goes) Towers.PutBack(end, first, gone);
            if (!first.Towers!.Select(t => t.Name).SequenceEqual(end.Towers!.Select(t => t.Name))) return new Result(false, edits, ["the towers in another order than the file has them"]);
        }
        catch (ArgumentException e) { return new Result(false, edits, [e.Message]); }

        (byte[]? Bytes, string? No) Change(ProgramFile of, Action<ProgramModel> how, StructuralModel expected)
        {
            try
            {
                var model = ProgramModel.Open(of, null, towersAsFiled: true);
                foreach (var line in AnalysisResults.Clear(model).Concat(AnalysisResults.ModelChanged(model))) if (!edits.Contains("results cleared: " + line)) edits.Add("results cleared: " + line);
                how(model);
                var bytes = model.Write();
                var differ = Differences(EdbModel.Read(ProgramFile.Read(bytes)), expected);
                return differ.Count == 0 ? (bytes, null) : (null, "read back: " + string.Join("; ", differ.Take(5)));
            }
            catch (Exception e) when (e is InvalidDataException or InvalidOperationException or NotSupportedException) { return (null, e.Message); }
        }

        // An object given to another tower stands on the first tower's joints (U3), and ETABS places it by them: with a level of either
        // tower moved, the Engine would show it with its story and ETABS where the joints are (ours-2.EDB, saved by ETABS 2026-12-31).
        var levelled = first.Towers!.Select(t => t.Name).Where(t => !goes.Contains(t) && !Levels(first, t).SequenceEqual(Levels(end, t))).ToList();
        if (levelled.Count > 0)
        {
            string Filed(string tower) => filed.FirstOrDefault(x => x.Key.Tower == tower).Value is { } story ? before.Stories.Find(s => s.Name == story)?.Tower ?? "" : "";
            var sharing = TowerEdits.Sharing(ProgramModel.Open(file, null, towersAsFiled: true));
            sharing.UnionWith(assigned.SelectMany(x => x.Of.Select(o => first.Stories.Find(s => s.Name == o.Story)?.Tower ?? "").Append(x.Tower)).Select(Filed));
            if (levelled.Where(name => sharing.Contains(Filed(name))).ToList() is { Count: > 0 } moved)
                return new Result(false, edits, [$"Not changed without the program: the story levels of tower {string.Join(", ", moved)} while an object assigned to a tower stands on another tower's joints. Give the levels before the objects are assigned."]);
        }
        if (edits.Count == 0 && goes.Count == 0 && target.Towers is not null) return null;
        byte[]? done = null;
        var folder = Path.GetTempPath();
        string named = Path.Combine(folder, "cpm-towers-" + Guid.NewGuid().ToString("N") + Path.GetExtension(source)), rest = named + ".out";
        try
        {
            if (edits.Count > 0)
            {
                var (bytes, no) = Change(file, Do, first);
                if (bytes is null) return new Result(false, edits, [no!]);
                File.WriteAllBytes(named, done = bytes);
            }
            Result through;
            towersDone = true;
            try { through = Save(done is null ? source : named, end, rest, shapes); } finally { towersDone = false; }
            if (through.Refused.Count > 0) return through with { Edits = [.. edits, .. through.Edits] };
            if (through.Written) done = File.ReadAllBytes(rest);
            var last = target.Towers is null;
            if (goes.Count > 0 || last)
            {
                var from = done is null ? file : ProgramFile.Read(done);
                var expected = EdbModel.Read(from);
                Do = m => { };
                first = expected;
                foreach (var gone in goes) Step($"delete tower {gone}", m => { Towers.Delete(m, gone, null); StorySpans.DropPoints(m, stood); }, m => { TowerEdits.Delete(m, gone); TowerEdits.DropPoints(m, stood); });
                if (last) Step("do not allow multiple towers", m => Towers.Disallow(m, m.Towers![0].Name, false), m => TowerEdits.Allow(m, false));
                var (bytes, no) = Change(from, Do, expected);
                if (bytes is null) return new Result(false, edits, [no!]);
                done = bytes;
            }
            if (done is null) return new Result(false, edits, ["nothing of the towers was written"]);
            var temp = output + ".writing";
            File.WriteAllBytes(temp, done);
            File.Move(temp, output, overwrite: true);
            var saved = EdbModel.Read(ProgramFile.Read(done));
            if (through.Saved is { } kept && !last && goes.Count == 0) saved = kept;
            return through with { Written = true, Edits = [.. edits, .. through.Edits.Where(e => !edits.Contains(e))], Saved = saved };
        }
        finally { File.Delete(named); File.Delete(rest); }
    }

    /// <summary>The objects Assign > Assign Objects to Tower took from one of the file's towers to another: gone from their story, and
    /// there again in the other tower at the same place with the same property, under the name the Engine's own step gives them. An
    /// object changed in another way as well is deleted and drawn again by the ordinary save.</summary>
    static List<(string Tower, List<(bool Area, string Label, string Story)> Of, List<string> Frames, List<string> Areas)> Assigned(ProgramFile file, StructuralModel first, StructuralModel end, Dictionary<Story, string> filed)
    {
        var found = new List<(string, List<(bool, string, string)>, List<string>, List<string>)>();
        if (!Towers.Several(first)) return found;
        static string? Tower(StructuralModel m, string story) => m.Stories[m.StoryIndex(story)].Tower;
        static Dictionary<(string, string), string> Places(StructuralModel m, bool area)
        {
            var points = m.Points.GroupBy(p => p.Name).ToDictionary(g => g.Key, g => g.First());
            string At(string point, int story) => points.TryGetValue(point, out var p) && story >= 0 ? FormattableString.Invariant($"{Math.Round(p.X, 4)},{Math.Round(p.Y, 4)},{Math.Round(m.Elevation(story) - p.Below, 4)}") : "?";
            var places = new Dictionary<(string, string), string>();
            if (!area)
            {
                var lines = m.Lines.GroupBy(l => l.Label).ToDictionary(g => g.Key, g => g.First());
                foreach (var a in m.LineAssigns) if (lines.TryGetValue(a.Label, out var l) && m.StoryIndex(a.Story) is >= 0 and var s) places[(a.Label, a.Story)] = $"{l.Kind} {a.Section} {At(l.PointI, s - l.BelowI)} {At(l.PointJ, s - l.BelowJ)}";
                return places;
            }
            var areas = m.Areas.GroupBy(l => l.Label).ToDictionary(g => g.Key, g => g.First());
            foreach (var a in m.AreaAssigns) if (areas.TryGetValue(a.Label, out var x) && m.StoryIndex(a.Story) is >= 0 and var s) places[(a.Label, a.Story)] = $"{x.Kind} {a.Section} " + string.Join(" ", x.PointNames.Select((p, c) => At(p, s - x.StoriesBelow.ElementAtOrDefault(c))));
            return places;
        }
        var going = new List<(string Tower, bool Area, string Label, string Story)>();
        foreach (var area in new[] { false, true })
        {
            var (a, b) = (Places(first, area), Places(end, area));
            var fresh = b.Where(x => !a.ContainsKey(x.Key)).GroupBy(x => x.Value).ToDictionary(g => g.Key, g => g.Select(x => x.Key).ToList());
            foreach (var (key, place) in a)
                if (!b.ContainsKey(key) && end.Towers!.Exists(w => w.Name == Tower(first, key.Item2)) && fresh.TryGetValue(place, out var to) && to.FindIndex(t => Tower(end, t.Item2) != Tower(first, key.Item2) && first.Towers!.Exists(w => w.Name == Tower(end, t.Item2))) is >= 0 and var i)
                {
                    going.Add((Tower(end, to[i].Item2)!, area, key.Item1, key.Item2));
                    to.RemoveAt(i);
                }
        }
        if (going.Count == 0) return found;
        var names = EdbModel.E2kWithNames(file).Names;
        var story = first.Stories.Where(filed.ContainsKey).ToDictionary(s => s.Name, s => filed[s]);
        var trial = Clone(first);
        foreach (var g in going.GroupBy(x => x.Tower))
        {
            var of = g.Select(x => (x.Area, x.Label, x.Story)).ToList();
            List<string> Unique(bool area) => of.Where(x => x.Area == area).Select(x => (area ? names.Areas : names.Frames).GetValueOrDefault((x.Label, story.GetValueOrDefault(x.Story, "")), "")).ToList();
            var (frames, areas) = (Unique(false), Unique(true));
            if (frames.Contains("") || areas.Contains("")) return [];
            try { Towers.Assign(trial, of, g.Key); } catch (ArgumentException) { return []; }
            found.Add((g.Key, of, frames, areas));
        }
        // Every point and object under the name and at the place the Engine's model has it.
        if (trial.Points.Exists(p => first.Point(p.Name) is null && (end.Point(p.Name) is not { } q || Math.Abs(q.X - p.X) + Math.Abs(q.Y - p.Y) + Math.Abs(q.Below - p.Below) > 1e-6))) return [];
        foreach (var area in new[] { false, true })
        {
            var (a, b) = (Places(trial, area), Places(end, area));
            var was = Places(first, area);
            if (a.Any(x => !was.ContainsKey(x.Key) && b.GetValueOrDefault(x.Key) != x.Value)) return [];
        }
        return found;
    }

    static StructuralModel Clone(StructuralModel m) => ModelFile.FromJson(ModelFile.ToJson(m));

    static int? TowerColour(string? rgb) => rgb?.Split(',') is [var r, var g, var b] && byte.TryParse(r, out var x) && byte.TryParse(g, out var y) && byte.TryParse(b, out var z) ? x | y << 8 | z << 16 : EdbEdits.ColourNumber(rgb);

    /// <summary>The file's tower that is the Engine's model once several are not allowed any more: the one with its stories, and of two alike the one with more of its objects.</summary>
    static string Retained(StructuralModel first, StructuralModel target) => first.Towers!.Select(t => t.Name).OrderByDescending(n =>
    {
        var own = Towers.StoriesOf(first, n);
        var same = own.Count == target.Stories.Count && own.Zip(target.Stories).All(p => Towers.Plain(first, n, p.First.Name) == p.Second.Name && p.First.Height == p.Second.Height && p.First.Elevation == p.Second.Elevation);
        var objects = target.LineAssigns.Select(a => (a.Label, a.Story)).ToHashSet();
        return (same ? 1_000_000 : 0) + first.LineAssigns.Count(a => own.Exists(s => s.Name == a.Story) && objects.Contains((a.Label, Towers.Plain(first, n, a.Story))));
    }).First();
}
