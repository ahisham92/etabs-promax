using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Towers allowed, added, renamed, deleted or given up (Edit > Edit Towers, Stories and Grid Systems; Ahmed 2026-12-31) in ETABS's own
/// file. New towers and names go in first, then everything else by the ordinary save, with a deleted tower still there but
/// empty, and last the empty towers go. Each of the three is read back and compared with the Engine's own words for the same step.
/// </summary>
public static partial class EdbSave
{
    static Result? SaveTowers(ProgramFile file, string source, StructuralModel before, StructuralModel target, string output, byte[]? shapes)
    {
        if (!file.Program.StartsWith("ETABS", StringComparison.Ordinal)) return null; // ETABS itself
        if (before.Towers is null && target.Towers is null) return null;
        EdbModel.MakeWriter(file).PutTowers(before);
        var had = before.Towers?.Select(t => t.Name).ToList() ?? [];
        var now = target.Towers?.Select(t => t.Name).ToList() ?? [];
        var colours = (target.Towers ?? []).Where(t => t.Color is { Length: > 0 } && before.Towers?.Find(b => b.Name == (had.Contains(t.Name) ? t.Name : t.InFile)) is { } b && TowerColour(b.Color) != TowerColour(t.Color) && TowerColour(t.Color) is not null).ToList();
        if (had.SequenceEqual(now) && colours.Count == 0) return null;
        if (target.Towers?.Find(t => t.Notes is { Length: > 0 }) is { } noted) return new Result(false, [], [$"the notes of tower {noted.Name} are not written into the .EDB by the Engine yet"]);

        var edits = new List<string>();
        var first = Clone(before); // what the file says after the names and the new towers
        Action<ProgramModel> Do = m => { };
        void Step(string what, Action<StructuralModel> model, Action<ProgramModel> records) { edits.Add(what); model(first); var so = Do; Do = m => { so(m); records(m); }; }

        var end = Clone(target); // what the ordinary save is given: the deleted towers still there, with nothing on them
        var goes = new List<string>();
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
            goes = first.Towers!.Select(t => t.Name).Where(n => !end.Towers!.Exists(t => t.Name == n)).ToList();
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

        var start = file;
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
            var through = Save(done is null ? source : named, end, rest, shapes);
            if (through.Refused.Count > 0) return through with { Edits = [.. edits, .. through.Edits] };
            if (through.Written) done = File.ReadAllBytes(rest);
            var last = target.Towers is null;
            if (goes.Count > 0 || last)
            {
                var from = done is null ? file : ProgramFile.Read(done);
                var expected = EdbModel.Read(from);
                Do = m => { };
                first = expected;
                foreach (var gone in goes) Step($"delete tower {gone}", m => Towers.Delete(m, gone, null), m => TowerEdits.Delete(m, gone));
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
