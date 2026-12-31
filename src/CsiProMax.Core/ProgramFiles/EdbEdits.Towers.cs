using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Several towers in ETABS's own file (Options > Allow Multiple Towers; TowerRecords). Every step of the writer was learnt on models
/// with one tower: the base is the last story, the top one is number 1, a height finds its story. So a step on a story of one tower
/// is run with that tower alone in sight: its stories and grid systems are the model's, numbered from 1, and what stands in the
/// others is on stories far below every one, which no step moves. Afterwards all is put back in its place in the whole list.
/// </summary>
public sealed partial class EdbEdits
{
    const long OutOfSight = 1_000_000;

    sealed record Sight(int Tower, List<Value> Towers, List<Value> SystemLists, int[] Counts, List<Value>? First, List<Value>? FirstSystems, long FirstSystemCount, List<Value>? Others,
        List<(Value Story, long Was)> Hidden, List<(Value Value, long Number)> Flags, List<(Value Value, byte[] Bytes)> Heights);
    Sight? sight;

    /// <summary>The levels of the towers out of sight, for what the file counts over all of them (LevelTexts), and those before the one in sight.</summary>
    (int All, int Before) HiddenLevels => sight is null ? (0, 0) : (sight.Counts.Sum() - sight.Counts[sight.Tower], sight.Counts.Take(sight.Tower).Sum());

    /// <summary>The base levels of the towers out of sight, by the numbers their joints have meanwhile: what a new joint on this tower's empty base is copied from.</summary>
    IEnumerable<int> OtherBases
    {
        get
        {
            if (sight is null) yield break;
            for (int t = 0, end = 0; t < sight.Counts.Length; t++) { end += sight.Counts[t]; if (t != sight.Tower) yield return (int)OutOfSight + end; }
        }
    }

    /// <summary>The tower whose stories a step names, or null for none or more than one.</summary>
    int? TowerIn(string what)
    {
        var towers = TowerRecords.TowersOf(Model.Section(1));
        int? found = null;
        for (var t = 0; t < towers.Count; t++)
        {
            var tower = towers[t].Items![TowerRecords.TowerName].Text + "-";
            var at = -1;
            while ((at = what.IndexOf(tower, at + 1, StringComparison.Ordinal)) >= 0)
                if (at == 0 || !char.IsLetterOrDigit(what[at - 1]) && what[at - 1] is not ('-' or '_'))
                {
                    if (found is not null && found != t) return null;
                    found = t;
                    break;
                }
        }
        return found;
    }

    /// <summary>Runs a step with the tower it names alone in sight. A model with one tower, or a step that names none, is run as it is.</summary>
    public void Run(string what, Action<EdbEdits> step)
    {
        if (IsSafeFile || sight is null && TowerRecords.TowersOf(Model.Section(1)).Count < 2) { step(this); return; }
        Whole();
        if (TowerIn(what) is { } tower) Only(tower);
        step(this);
    }

    /// <summary>The stories of all towers in sight again.</summary>
    public void Whole()
    {
        if (sight is not { } s) return;
        sight = null;
        var f = Model.Section(1).Items!;
        var now = TowerRecords.StoriesOf(s.Towers[s.Tower]).Count;
        var (start, end, by) = (s.Counts.Take(s.Tower).Sum(), s.Counts.Take(s.Tower + 1).Sum(), now - s.Counts[s.Tower]);
        var hidden = s.Hidden.ToDictionary(h => (object)h.Story, h => h.Was, ReferenceEqualityComparer.Instance);
        for (var n = 2; n <= Model.SectionCount; n++)
            foreach (var (record, _, story) in TowerRecords.Pairs(n, Model.Section(n)))
                if (hidden.TryGetValue(story, out var was)) story.Number = was > end ? was + by : was;
                else if (story.Number > OutOfSight / 2) throw Refused($"{record.Class} {record.Field("Name")?.Text} copied from another tower's");
                else if (story.Number > 0) story.Number += start;
        for (var t = 0; t < s.Towers.Count; t++) Shift(s.Towers[t], s.SystemLists[t], t == s.Tower ? start : t > s.Tower ? by : 0);
        foreach (var (v, number) in s.Flags) v.Number = number;
        foreach (var (v, bytes) in s.Heights) v.Bytes = bytes;
        if (s.Tower > 0)
        {
            s.SystemLists[s.Tower].Items = f[TowerRecords.Systems].Items;
            GroupOf(s.Others!, s.Tower)[1].Number = f[TowerRecords.SystemCount].Number;
            f[TowerRecords.FirstTower].Items = s.First;
            f[TowerRecords.Systems].Items = s.FirstSystems;
            f[TowerRecords.SystemCount].Number = s.FirstSystemCount;
        }
        f[TowerRecords.OtherTowers].Items = s.Others;
    }

    static List<Value> GroupOf(List<Value> others, int tower) => others.Where(g => g.Kind == Kind.Group).ElementAt(tower - 1).Items!;

    static void Shift(Value tower, Value systems, int by)
    {
        if (by == 0) return;
        foreach (var story in TowerRecords.StoriesOf(tower)) if (story.Items![2].Number > 0) story.Items[2].Number += by;
        foreach (var g in systems.Items ?? []) if (g.Class == "GridSystem") TowerRecords.Range(g, by);
    }

    void Only(int tower)
    {
        var f = Model.Section(1).Items!;
        var towers = TowerRecords.TowersOf(Model.Section(1));
        int[] counts = [.. towers.Select(t => TowerRecords.StoriesOf(t).Count)];
        var (start, count) = (counts.Take(tower).Sum(), counts[tower]);
        var s = new Sight(tower, towers, TowerRecords.SystemLists(Model.Section(1)), counts, f[TowerRecords.FirstTower].Items, f[TowerRecords.Systems].Items, f[TowerRecords.SystemCount].Number, f[TowerRecords.OtherTowers].Items, [], [], []);
        for (var n = 2; n <= Model.SectionCount; n++)
            foreach (var (record, _, story) in TowerRecords.Pairs(n, Model.Section(n)))
            {
                if (story.Number <= 0) continue;
                if (story.Number > start && story.Number <= start + count) { story.Number -= start; continue; }
                s.Hidden.Add((story, story.Number));
                story.Number += OutOfSight;
                // What a step says of every joint, frame and area (the marks of the top story), and heights found by their value alone.
                var r = record.Items!;
                if (record.Class switch { "Joint" => 20, "Frame" => FAt(127), "Shell" => 64, _ => -1 } is >= 0 and var at && r[at].Items is { Count: > 0 } marks) s.Flags.Add((marks[0], marks[0].Number));
                if (record.Class == "AutoWindLoad") foreach (var k in new[] { WTopElevation, WBottomElevation }) s.Heights.Add((r[k], r[k].Bytes.ToArray()));
                if (record.Class == "SlabRebar") foreach (var z in r[7].Items ?? []) s.Heights.Add((z, z.Bytes.ToArray()));
            }
        Shift(towers[tower], s.SystemLists[tower], -start);
        if (tower > 0)
        {
            f[TowerRecords.FirstTower].Items = [towers[tower]];
            f[TowerRecords.Systems].Items = s.SystemLists[tower].Items;
            f[TowerRecords.SystemCount].Number = GroupOf(s.Others!, tower)[1].Number;
        }
        f[TowerRecords.OtherTowers].Items = null;
        sight = s;
    }
}

/// <summary>Whole towers put into the file, renamed or taken out, on its records as the file has them (each tower's stories counted
/// from its own top): what ETABS 23.2 changed between T0 and T1 (allowed), T1 and T2 (a tower added), T4 and T5 (renamed), T5 and T6
/// (deleted) and T4 and T7B (not allowed any more).</summary>
static partial class TowerEdits
{
    /// <summary>A new tower's story: top first, the base last.</summary>
    internal sealed record Level(string Name, double Height, double Elevation, bool Master, int Similar);

    static Value Project(Value s1) => s1.All("ProjectInformation").FirstOrDefault() is { Items.Count: > TowerRecords.ProjectAllows } p && p.Items![TowerRecords.ProjectAllows].Kind is Kind.Byte or Kind.Int32 or Kind.Int16
        ? s1.All("ProjectInformation").First() : throw new InvalidDataException("Not changed without the program: whether the model allows several towers, in a file of this version.");

    internal static void Allow(ProgramModel model, bool allow)
    {
        var s1 = model.Section(1);
        Project(s1).Items![TowerRecords.ProjectAllows].Number = allow ? 1 : 0;
        if (!allow) Plain(TowerRecords.TowersOf(s1).Single());
    }

    static IEnumerable<Value> GuidesOf(Value tower) => (tower.Items![TowerRecords.Guides].Items ?? []).Where(g => g.Class == "Guide");

    /// <summary>The level guides of a tower alone go by its stories' own names. One beside others says its tower first.</summary>
    static void Plain(Value tower)
    {
        var prefix = tower.Items![TowerRecords.TowerName].Text + "-";
        foreach (var g in GuidesOf(tower)) if (g.Items![0].Text.StartsWith(prefix, StringComparison.Ordinal)) EdbEdits.SetText(g.Items[0], g.Items[0].Text[prefix.Length..]);
    }

    internal static void Rename(ProgramModel model, string from, string to)
    {
        var tower = Tower(model, from).Record;
        foreach (var g in GuidesOf(tower)) if (g.Items![0].Text.StartsWith(from + "-", StringComparison.Ordinal)) EdbEdits.SetText(g.Items[0], to + g.Items[0].Text[from.Length..]);
        EdbEdits.SetText(tower.Items![TowerRecords.TowerName], to);
    }

    /// <summary>The tower's notes, the text after its colour (U8 of 2026-12-31: "Tower two note").</summary>
    internal static void Notes(ProgramModel model, string name, string? notes) => EdbEdits.SetText(Tower(model, name).Record.Items![TowerRecords.TowerNotes], notes ?? "");

    internal static void Colour(ProgramModel model, string name, int colour) => Tower(model, name).Record.Items![TowerRecords.TowerColour].Number = colour;

    static (Value Record, int At) Tower(ProgramModel model, string name)
    {
        var towers = TowerRecords.TowersOf(model.Section(1));
        var at = towers.FindIndex(t => t.Items![TowerRecords.TowerName].Text == name);
        return at >= 0 ? (towers[at], at) : throw new InvalidDataException($"The file has no tower {name}.");
    }

    internal static void Add(ProgramModel model, string name, IReadOnlyList<Level> levels, string system, double? bubble, int colour)
    {
        var s1 = model.Section(1);
        var f = s1.Items!;
        var towers = TowerRecords.TowersOf(s1);
        if (towers.Count == 0 || f.Count <= TowerRecords.OtherTowers || towers[0].Format != 3) throw new InvalidDataException("Not changed without the program: a tower added to a file of this version.");
        if (towers.Count == 1)
        {
            var prefix = towers[0].Items![TowerRecords.TowerName].Text + "-";
            foreach (var g in GuidesOf(towers[0])) if (!g.Items![0].Text.StartsWith(prefix, StringComparison.Ordinal)) EdbEdits.SetText(g.Items[0], prefix + g.Items[0].Text);
        }
        var project = Project(s1).Items!;
        if (project[TowerRecords.ProjectTowers].Number == 1) project[TowerRecords.ProjectTowers].Number = 2;
        // The texts ETABS keeps for every level (LevelTexts): empty ones for the new tower's, after the others'.
        var had = (long)towers.Sum(t => TowerRecords.StoriesOf(t).Count);
        if (LevelTexts.Of(model, had) is var (field, starts)) for (var i = 0; i < levels.Count; i++) { field.Bytes = LevelTexts.Add(field.Bytes, starts, starts.Count - 1); starts = LevelTexts.Starts(field.Bytes, had + i + 1)!; }

        var tower = towers[0].Clone();
        var t = tower.Items!;
        EdbEdits.SetText(t[0], Guid.NewGuid().ToString("D"));
        EdbEdits.SetText(t[TowerRecords.TowerName], name);
        t[TowerRecords.TowerColour].Number = colour;
        EdbEdits.SetText(t[TowerRecords.TowerNotes], "");
        TowerRecords.DropCuttingPlane(tower);
        var stories = TowerRecords.StoriesOf(tower);
        if (stories.Count == 0 || !stories.All(s => s.Class == "Story" && s.Format == 3)) throw new InvalidDataException("Not changed without the program: a tower added beside one whose stories are not of format 3.");
        var guide = GuidesOf(tower).First();
        var guides = t[TowerRecords.Guides].Items!;
        var none = guides[^1].Class is null ? guides[^1] : throw new InvalidDataException("Not changed without the program: a tower added beside one whose level guides do not end as ETABS's do.");
        guides.Clear();
        for (var i = levels.Count - 1; i >= 0; i--)
        {
            var g = guide.Clone();
            EdbEdits.SetText(g.Items![0], name + "-" + levels[i].Name);
            BitConverter.GetBytes(levels[i].Elevation).CopyTo(g.Items[2].Bytes, 8);
            guides.Add(g);
        }
        guides.Add(none);
        t[TowerRecords.GuideCount].Number = levels.Count;
        t[TowerRecords.GuideListLength].Number = guides.Count;
        t[TowerRecords.StoryCount].Number = levels.Count - 1;
        var made = new List<Value>();
        var before = towers.Sum(x => TowerRecords.StoriesOf(x).Count - 1);
        for (var i = 0; i < levels.Count; i++)
        {
            var s = stories[i == levels.Count - 1 ? ^1 : 0].Clone();
            var v = s.Items!;
            EdbEdits.SetText(v[0], Guid.NewGuid().ToString("D"));
            EdbEdits.SetText(v[1], levels[i].Name);
            v[2].Number = levels[i].Similar;
            v[3].Bytes = BitConverter.GetBytes(levels[i].Height);
            v[4].Bytes = BitConverter.GetBytes(levels[i].Elevation);
            v[7].Number = levels[i].Master ? 1 << 24 : 0;
            // A list of diaphragm values with one empty place each, as a story with nothing on it has.
            for (var k = 8; k < v.Count; k++)
                if (v[k].Items is { Count: > 0 } list && v[k].Kind == Kind.List)
                    if (list[0].Class is null) { list.RemoveRange(1, list.Count - 1); list[0].Number = 0; if (list[0].Kind == Kind.Double) list[0].Bytes = new byte[8]; v[k].Columns = Math.Min(v[k].Columns, 1); }
                    else foreach (var d in list)
                        if (d.Class == "StoryDiaphragm" && d.Items![2].Items is { Count: > 0 } on) { d.Items[0].Number = 0; d.Items[1].Number = 1; on.RemoveRange(1, on.Count - 1); on[0].Number = 0; }
            if (v[22].Bytes is { Length: 10 } marks) { Array.Clear(marks); BitConverter.GetBytes(i == levels.Count - 1 ? colour : StoryColours[(before + i) % StoryColours.Length]).CopyTo(marks, 6); }
            made.Add(s);
        }
        t[TowerRecords.StoryList].Items = made;

        var grid = (f[TowerRecords.Systems].Items ?? []).FirstOrDefault(g => g.Class == "GridSystem" && g.Format == 2)?.Clone() ?? throw new InvalidDataException("Not changed without the program: a tower added to a file whose grid system is not of format 2.");
        EmptyGrid(grid, system, bubble);

        // The tower's own place: the tower, its grid systems and the empty tables ETABS fills in as it opens the file.
        Value Whole(Value like, long n) => new() { Kind = like.Kind, Number = n };
        var group = new Value
        {
            Kind = Kind.Group,
            Items = [Copy(tower), Whole(f[TowerRecords.SystemCount], 1), new Value { Kind = f[TowerRecords.Systems].Kind, Items = [grid], Rows = 1, Columns = 1 },
                .. Enumerable.Range(TowerRecords.Systems + 1, 11).Select(i => new Value { Kind = f[i].Kind }), One(f[TowerRecords.OtherTowers - 1])],
        };
        var others = f[TowerRecords.OtherTowers];
        (others.Items ??= []).Add(group);
        f[TowerRecords.FirstTower].Columns = towers.Count + 1;
        static Value Copy(Value v) => v;
        static Value One(Value like)
        {
            var one = like.Clone();
            foreach (var v in one.Items ?? []) if (v.Kind == Kind.Int32) v.Number = 1;
            return one;
        }
    }

    /// <summary>The colours ETABS gives stories one after the other, from the top down (T2: red and magenta in T1, then yellow, gray,
    /// blue and green in T2, red and magenta again in T3 of U6).</summary>
    static readonly int[] StoryColours = [0x0000FF, 0xFF00FF, 0x00FFFF, 0x808080, 0xFF0000, 0x00FF00];

    static void EmptyGrid(Value grid, string name, double? bubble)
    {
        var g = grid.Items!;
        EdbEdits.SetText(g[0], name);
        g[1].Number = 0;
        EdbEdits.SetText(g[2], Guid.NewGuid().ToString("D"));
        (g[3].Number, g[4].Number, g[5].Number, g[6].Number) = (1, 0, 0, 1);
        var guide = g[7].Items?.FirstOrDefault(x => x.Class == "Guide")?.Clone() ?? g[8].Items?.FirstOrDefault(x => x.Class == "Guide")?.Clone() ?? g[9].Items?.FirstOrDefault(x => x.Class == "Guide")?.Clone();
        g[7].Items = g[8].Items = null;
        if (guide is null) (g[6].Number, g[9].Items) = (0, null);
        else
        {
            EdbEdits.SetText(guide.Items![0], "");
            EdbEdits.SetText(guide.Items[1], Guid.NewGuid().ToString("D"));
            var block = new byte[guide.Items[2].Bytes.Length];
            block[^8] = 1; block[^4] = 1;
            guide.Items[2].Bytes = block;
            var end = new byte[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 0, 0, 0, 1, 0, 1, 0, 0, 0, 0 };
            BitConverter.GetBytes(bubble ?? g[11].Double).CopyTo(end, 1);
            guide.Items[4].Bytes = end;
            g[9].Items = [guide];
            (g[9].Rows, g[9].Columns) = (1, 1);
        }
        g[10].Bytes = new byte[g[10].Bytes.Length];
        if (bubble is { } size) g[11].Bytes = BitConverter.GetBytes(size);
        for (var i = 13; i <= 18; i++) if (g[i].Kind == Kind.Double) g[i].Bytes = new byte[8]; else g[i].Number = 0;
        g[19].Number = 1;
        for (var i = 0; i < (g[20].Items?.Count ?? 0); i++) g[20].Items![i].Bytes = BitConverter.GetBytes(i % 4 == 0 ? 1.0 : 0.0);
        g[21].Number = 0; g[22].Items = null; g[23].Number = 0; g[24].Items = null;
        g[26].Number = 0; g[27].Number = 1; g[28].Number = 0; g[29].Items = null; g[30].Number = 0; g[31].Items = null; g[32].Number = 0;
        foreach (var drawn in g[33].Items ?? [])
            foreach (var v in drawn.Items ?? [])
                if (v.Kind == Kind.List) v.Items = null; else if (v.Kind is Kind.Int32 or Kind.Int16 or Kind.Byte) v.Number = 0;
        (g[34].Number, g[35].Number, g[36].Number) = (1, 0, 0);
    }

    /// <summary>Takes out a tower with nothing on its stories. The towers after it count one less wherever they are said.</summary>
    internal static void Delete(ProgramModel model, string name)
    {
        var s1 = model.Section(1);
        var f = s1.Items!;
        var (tower, at) = Tower(model, name);
        var towers = TowerRecords.TowersOf(s1);
        if (towers.Count < 2) throw new InvalidDataException($"{name} is the model's only tower.");
        for (var n = 2; n <= model.SectionCount; n++)
            foreach (var (record, number, story) in TowerRecords.Pairs(n, model.Section(n)))
                if (story.Number > 0 && number.Number == at + 1) throw new InvalidDataException($"Not changed without the program: deleting tower {name} while {record.Class} {record.Field("Name")?.Text} is on it.");
                else if (number.Number > at + 1) number.Number--;
        var all = (long)towers.Sum(t => TowerRecords.StoriesOf(t).Count);
        var before = towers.Take(at).Sum(t => TowerRecords.StoriesOf(t).Count);
        for (var i = TowerRecords.StoriesOf(tower).Count; i > 0 && LevelTexts.Of(model, all) is var (field, starts); i--, all--) field.Bytes = LevelTexts.Drop(field.Bytes, starts, before);
        var others = f[TowerRecords.OtherTowers].Items!;
        if (at == 0)
        {
            // The second tower takes the first one's place in the file.
            var next = others.First(g => g.Kind == Kind.Group).Items!;
            f[TowerRecords.FirstTower].Items = [next[0]];
            for (var i = 1; i < next.Count; i++)
            {
                var to = f[TowerRecords.FirstTower + i];
                if (to.Kind != next[i].Kind) throw new InvalidDataException("Not changed without the program: deleting the first tower of this file.");
                f[TowerRecords.FirstTower + i] = next[i];
            }
            others.RemoveAt(others.FindIndex(g => g.Kind == Kind.Group));
        }
        else others.Remove(others.Where(g => g.Kind == Kind.Group).ElementAt(at - 1));
        f[TowerRecords.FirstTower].Columns = towers.Count - 1;
        if (towers.Count == 2) Plain(TowerRecords.TowersOf(s1).Single());
        Views(model, at + 1);
    }

    /// <summary>A plan view of a level that is gone, because the tower has fewer stories now, shows its tower's top story: ETABS cannot
    /// open a file whose view names a level that is not there (ours-3.EDB, 2026-12-31).</summary>
    internal static void ViewsInRange(ProgramModel model)
    {
        var towers = TowerRecords.TowersOf(model.Section(1));
        foreach (var view in Enumerable.Range(1, model.SectionCount).SelectMany(s => model.Section(s).All("WindowState")))
            if (view.Field("Display") is { Format: 3, Items: { Count: > 15 } d } && d[13].Number > 0 && d[15].Number > 0 && d[14].Number >= 1 && d[14].Number <= towers.Count
                && TowerRecords.StoriesOf(towers[(int)d[14].Number - 1]) is { Count: > 0 } levels && d[13].Number > levels.Count)
            {
                (d[13].Number, d[15].Number) = (1, levels.Count);
                EdbEdits.SetDouble(d[3], levels[0].Field("Elevation")!.Double);
            }
    }

    /// <summary>The open views after a tower is gone. A view keeps its level as the story's number in its tower (Display 13), the
    /// tower's number (14) and the level's number from the bottom (15). A plan of the gone tower shows the first tower's top story,
    /// as ETABS 23.2 saved T6 and T7 of 2026-12-31; left as it was, ETABS answers "Error in performing miOpen", draws nothing and
    /// cannot save (ours-3.EDB on Ahmed's PC, 2026-12-31).</summary>
    static void Views(ProgramModel model, int gone)
    {
        var towers = TowerRecords.TowersOf(model.Section(1));
        List<Value> Levels(Value t) => TowerRecords.StoriesOf(t);
        double Top(Value t) => Levels(t)[0].Field("Elevation")!.Double;
        var highest = towers.Max(Top);
        var views = Enumerable.Range(1, model.SectionCount).SelectMany(s => model.Section(s).All("WindowState")).ToList();
        for (var w = 0; w < views.Count; w++)
        {
            if (views[w].Field("Display") is not { Format: 3, Items: { Count: > 15 } d }) continue;
            var (story, tower, level) = (d[13], d[14], d[15]);
            if (story.Number == 0 || level.Number == 0)
            {
                // A 3-D view shows every level: up to the highest there is.
                if (tower.Number > towers.Count) tower.Number = 1;
                if (d[3].Double > highest) EdbEdits.SetDouble(d[3], highest);
                continue;
            }
            if (tower.Number > gone) { tower.Number--; continue; }
            if (tower.Number < gone) continue;
            var (was, top) = (d[3].Double, Top(towers[0]));
            (story.Number, tower.Number, level.Number) = (1, 1, Levels(towers[0]).Count);
            EdbEdits.SetDouble(d[3], top);
            TowerRecords.DropCuttingPlane(towers[0]);
            // The first tower's grid lines as this view draws them, at its level.
            foreach (var system in model.Section(1).Items![TowerRecords.Systems].Items ?? [])
                if (system.All("Grid").ElementAtOrDefault(w) is { Items: { Count: > 8 } grid })
                {
                    void At(Value v) { if (v.Kind == Kind.Double && Math.Abs(v.Double - was) < 1e-6 * Math.Max(1, Math.Abs(was))) EdbEdits.SetDouble(v, top); }
                    foreach (var (list, count, number, heights) in new[] { (2, 1, 4, new[] { 15, 16 }), (4, 3, 6, [12]), (6, 5, 4, [15, 16]) })
                        foreach (var line in (grid[list].Items ?? []).Take((int)grid[count].Number))
                            if (line.Items is { } l && l.Count > heights[^1]) { l[number].Number = 1; foreach (var h in heights) At(l[h]); }
                    foreach (var area in (grid[8].Items ?? []).Take((int)grid[7].Number))
                        if (area.Items is { Count: > 8 } a) { a[3].Number = 1; foreach (var h in a[8].Items ?? []) At(h); }
                }
        }
    }
}
