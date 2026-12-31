using CsiProMax.E2k;

namespace CsiProMax.Model;

/// <summary>
/// Several towers in one ETABS model (Options > Allow Multiple Towers), each with stories, a base elevation and grid systems of
/// its own; SAP2000 and SAFE have none. Ahmed asked for them on 2026-12-31. The rules are what ETABS 23.2 saved on his PC that day
/// (T0 to T7B: allowed, a second tower, its stories, objects in it, a rename, both ways to delete one, both ways to give them up):
/// <list type="bullet">
/// <item>With one tower the names stay plain. With two or more, everything that names a story or a grid system says the tower
/// first, "T1-Story2" and "T1-G1"; only the lines that make them (STORY, SIMILARTO, GRIDSYSTEM) stay plain, with TOWER "T1".</item>
/// <item>Objects given to another tower stay where they are: each joint goes onto the lowest story of that tower at or above it,
/// on a plan point that far below the story, and what stands on new points takes the next free label.</item>
/// </list>
/// </summary>
public static class Towers
{
    /// <summary>The colours of the first two towers as ETABS gives them (gray, blue).</summary>
    static readonly string[] Colours = ["128,128,128", "0,0,255", "255,255,0"];

    public static bool Several(StructuralModel m) => m.Towers is { Count: > 1 };

    /// <summary>A story's or grid system's own name, without its tower.</summary>
    public static string Plain(StructuralModel m, string? tower, string name) =>
        Several(m) && tower is not null && name.StartsWith(tower + "-", StringComparison.Ordinal) ? name[(tower.Length + 1)..] : name;

    /// <summary>The name everything else says: with its tower while there are several.</summary>
    public static string Full(StructuralModel m, string tower, string name) => Several(m) ? tower + "-" + name : name;

    /// <summary>The tower a grid system is in: with several, the longest tower name its full name starts with.</summary>
    public static string? OfSystem(StructuralModel m, string system) => m.Towers is not { Count: > 0 } all ? null : all.Count == 1 ? all[0].Name
        : all.Select(t => t.Name).Where(t => system.StartsWith(t + "-", StringComparison.Ordinal)).OrderByDescending(t => t.Length).FirstOrDefault();

    /// <summary>The tower's levels, bottom first: its base, then its stories.</summary>
    public static List<Story> StoriesOf(StructuralModel m, string tower) => m.Stories.Where(s => s.Tower == tower).ToList();

    // ---- the text file -------------------------------------------------------------------------------------------------

    /// <summary>After a text file is read: the TOWER words of its story and grid lines become the stories' towers and full names.</summary>
    internal static void Read(StructuralModel m)
    {
        if (m.Towers is not { Count: > 0 } towers) { m.Towers = null; return; }
        var tower = towers[0].Name;
        for (var i = m.Stories.Count - 1; i >= 0; i--)
        {
            var s = m.Stories[i];
            if (StoryGridOptions.Get(s.Extra, "TOWER") is { Length: > 0 } said) { tower = said; StoryGridOptions.Set(s.Extra, "TOWER", null); }
            s.Tower = tower;
            SetSimilar(s, similar => Full(m, tower, similar));
            s.Name = Full(m, tower, s.Name);
        }
        string System(string name, List<string> extra)
        {
            var own = StoryGridOptions.Get(extra, "TOWER") ?? towers[0].Name;
            StoryGridOptions.Set(extra, "TOWER", null);
            return Full(m, own, name);
        }
        m.GridSystem = System(m.GridSystem, m.GridSystemExtra);
        foreach (var g in m.MoreGridSystems) g.Name = System(g.Name, g.Extra);
        foreach (var g in m.Grids) if (g.System == m.GridSystem) g.System = null;
    }

    /// <summary>A story's own line: its plain name, and TOWER on the top story of each tower.</summary>
    internal static (string Name, List<string> Extra) StoryWords(StructuralModel m, int i)
    {
        var s = m.Stories[i];
        var own = new Story { Extra = [.. s.Extra] };
        SetSimilar(own, similar => Plain(m, s.Tower, similar));
        if (i == m.Stories.Count - 1 || m.IsBase(i + 1)) StoryGridOptions.Set(own.Extra, "TOWER", s.Tower);
        return (Plain(m, s.Tower, s.Name), own.Extra);
    }

    /// <summary>A grid system's own line: its plain name, and TOWER before the rest.</summary>
    internal static (string Name, List<string> Extra) SystemWords(StructuralModel m, string system, List<string> extra) =>
        OfSystem(m, system) is { } tower ? (Plain(m, tower, system), ["TOWER", E2kText.Quote(tower), .. extra]) : (system, extra);

    static void SetSimilar(Story s, Func<string, string> to)
    {
        if (StoryGridOptions.Get(s.Extra, "SIMILARTO") is { Length: > 0 } similar && !similar.Equals("None", StringComparison.OrdinalIgnoreCase))
            StoryGridOptions.Set(s.Extra, "SIMILARTO", to(similar));
    }

    // ---- what Edit > Edit Towers, Stories and Grid Systems does ---------------------------------------------------------

    /// <summary>Options > Allow Multiple Towers: the model becomes tower T1.</summary>
    public static void Allow(StructuralModel m)
    {
        if (m.Towers is not null) return;
        m.Towers = [new TowerDef { Name = "T1", Color = Colours[0], InFile = "T1" }];
        foreach (var s in m.Stories) s.Tower = "T1";
    }

    /// <summary>Do Not Allow Multiple Towers: one tower is kept, and what is in the others goes to it or goes away.</summary>
    public static int Disallow(StructuralModel m, string retain, bool combine)
    {
        Need(m, retain);
        var moved = 0;
        foreach (var other in m.Towers!.Select(t => t.Name).Where(n => n != retain).ToList()) moved += Delete(m, other, combine ? retain : null);
        m.Towers = null;
        foreach (var s in m.Stories) s.Tower = null;
        return moved;
    }

    /// <summary>Add New Tower: stories named as in a new model, similar to its top one, and a grid system G1 with no lines.</summary>
    public static void Add(StructuralModel m, string name, int stories, double typical, double bottom)
    {
        if (stories < 1) throw new ArgumentException("Give at least one story.");
        if (!(typical > 0) || !(bottom > 0)) throw new ArgumentException("Give story heights above 0.");
        var list = new List<Story> { new() { Name = "Base" } };
        for (var i = 1; i <= stories; i++)
        {
            var s = new Story { Name = "Story" + i, Height = i == 1 ? bottom : typical };
            StoryGridOptions.SetMaster(s, i == stories, i == stories ? null : "Story" + stories);
            list.Add(s);
        }
        Put(m, name, list, [("G1", ["TYPE", "\"CARTESIAN\"", "BUBBLESIZE", BubbleSize(m)], [])]);
    }

    /// <summary>Add Copy of Tower: its stories, base elevation and grid systems under a new name, with none of its objects.</summary>
    public static void Copy(StructuralModel m, string from, string name)
    {
        Need(m, from);
        var stories = PlainStories(m, from);
        var systems = Systems(m).Where(s => OfSystem(m, s.Name) == from).Select(s => (Plain(m, from, s.Name), (List<string>)[.. s.Extra], m.Grids.Where(g => (g.System ?? m.GridSystem) == s.Name)
            .Select(g => new GridLine { Label = g.Label, Direction = g.Direction, Coordinate = g.Coordinate, Extra = [.. g.Extra] }).ToList())).ToList();
        Put(m, name, stories, systems);
    }

    /// <summary>A tower's grid systems by their own names.</summary>
    internal static List<(string Name, List<string> Extra)> PlainSystems(StructuralModel m, string tower) => Systems(m).Where(s => OfSystem(m, s.Name) == tower).Select(s => (Plain(m, tower, s.Name), s.Extra)).ToList();

    static List<Story> PlainStories(StructuralModel m, string tower) => StoriesOf(m, tower).Select(s =>
    {
        var copy = new Story { Name = Plain(m, tower, s.Name), Height = s.Height, Elevation = s.Elevation, Extra = [.. s.Extra] };
        SetSimilar(copy, similar => Plain(m, tower, similar));
        return copy;
    }).ToList();

    /// <summary>A tower as another model has it, put in as ETABS puts in a new one: its stories, and one grid system with no lines.</summary>
    internal static void AddAs(StructuralModel m, StructuralModel from, string name)
    {
        var (system, extra) = PlainSystems(from, name)[0];
        var stories = PlainStories(from, name);
        foreach (var s in stories) { StoryGridOptions.Set(s.Extra, "SPLICE", null); StoryGridOptions.Set(s.Extra, "SPLICEHEIGHT", null); }
        Put(m, name, stories, [(system, ["TYPE", "\"CARTESIAN\"", "BUBBLESIZE", StoryGridOptions.Get(extra, "BUBBLESIZE") ?? BubbleSize(m)], [])]);
    }

    /// <summary>A tower <paramref name="from"/> still has, back in its place with nothing on it.</summary>
    internal static void PutBack(StructuralModel m, StructuralModel from, string name)
    {
        var systems = Systems(from).Where(s => OfSystem(from, s.Name) == name).ToList();
        Put(m, name, PlainStories(from, name), systems.Select(s => (Plain(from, name, s.Name), (List<string>)[.. s.Extra], from.Grids.Where(g => (g.System ?? from.GridSystem) == s.Name)
            .Select(g => new GridLine { Label = g.Label, Direction = g.Direction, Coordinate = g.Coordinate, Extra = [.. g.Extra] }).ToList())).ToList());
        foreach (var g in from.GeneralGrids ?? []) if (systems.Exists(s => s.Name == g.System)) (m.GeneralGrids ??= []).Add(g);
        foreach (var g in from.ReferencePlanes ?? []) if (systems.Exists(s => s.Name == g.System)) (m.ReferencePlanes ??= []).Add(g);
        foreach (var g in from.ReferencePoints ?? []) if (systems.Exists(s => s.Name == g.System)) (m.ReferencePoints ??= []).Add(g);
        // In the other model's order: its block of stories and its grid systems.
        var order = from.Towers!.Select(t => t.Name).ToList();
        int At(string? tower) => tower is not null && order.IndexOf(tower) is >= 0 and var i ? i : order.Count;
        m.Towers = [.. m.Towers!.Select(t => t.Name == name ? from.Towers!.First(f => f.Name == name) : t).OrderBy(t => At(t.Name))];
        m.Stories = [.. m.Stories.OrderByDescending(s => At(s.Tower))];
        var all = Systems(m).Select((s, i) => (s.Name, s.Extra, i)).OrderBy(s => At(OfSystem(m, s.Name))).ToList();
        if (all[0].Name != m.GridSystem)
        {
            foreach (var g in m.Grids) g.System = (g.System ?? m.GridSystem) is var on && on == all[0].Name ? null : on;
            (m.GridSystem, m.GridSystemExtra) = (all[0].Name, all[0].Extra);
        }
        m.MoreGridSystems = [.. all.Skip(1).Select(s => new GridSystemDef { Name = s.Name, Extra = s.Extra })];
        var own = (m.DimensionLines ?? []).Where(d => d.DefaultSystem is not null).ToList();
        foreach (var (d, was) in own.Zip((from.DimensionLines ?? []).Where(d => d.DefaultSystem is not null))) d.DefaultSystem = was.DefaultSystem;
    }

    static void Put(StructuralModel m, string name, List<Story> stories, List<(string Name, List<string> Extra, List<GridLine> Lines)> systems)
    {
        Free(m, name = name.Trim());
        var first = m.Towers!.Count == 1 ? m.Towers[0].Name : null;
        m.Towers.Add(new TowerDef { Name = name, Color = m.Towers.Count < Colours.Length ? Colours[m.Towers.Count] : null });
        if (first is not null) Rename(m, n => first + "-" + n, n => first + "-" + n);
        foreach (var s in stories)
        {
            s.Tower = name;
            SetSimilar(s, similar => name + "-" + similar);
            s.Name = name + "-" + s.Name;
        }
        m.Stories.InsertRange(0, stories); // the list is the file's turned over, so the newest tower is the lowest block
        foreach (var (system, extra, lines) in systems)
        {
            m.MoreGridSystems.Add(new GridSystemDef { Name = name + "-" + system, Extra = extra });
            foreach (var g in lines) { g.System = name + "-" + system; m.Grids.Add(g); }
        }
    }

    /// <summary>A tower's new name, in everything that says it.</summary>
    public static void Rename(StructuralModel m, string from, string to)
    {
        var tower = Need(m, from);
        if (from == (to = to.Trim())) return;
        Free(m, to);
        var stories = StoriesOf(m, from).Select(s => s.Name).ToHashSet(StringComparer.Ordinal);
        var systems = Systems(m).Select(s => s.Name).Where(s => OfSystem(m, s) == from).ToHashSet(StringComparer.Ordinal);
        if (Several(m)) Rename(m, n => stories.Contains(n) ? to + n[from.Length..] : n, n => systems.Contains(n) ? to + n[from.Length..] : n);
        foreach (var s in m.Stories.Where(s => s.Tower == from)) s.Tower = to;
        tower.Name = to;
    }

    /// <summary>Delete Tower: its objects go with it, or go to <paramref name="keepIn"/> and stay where they stand. Returns how many did.</summary>
    public static int Delete(StructuralModel m, string name, string? keepIn)
    {
        var tower = Need(m, name);
        if (!Several(m)) throw new ArgumentException($"{name} is the model's only tower.");
        GiveJoints(m, name);
        var stories = StoriesOf(m, name).Select(s => s.Name).ToHashSet(StringComparer.Ordinal);
        var count = m.LineAssigns.Count(a => stories.Contains(a.Story)) + m.AreaAssigns.Count(a => stories.Contains(a.Story));
        if (keepIn is not null) { if (keepIn == name) throw new ArgumentException("Give the objects to another tower than the one deleted."); Move(m, stories, null, keepIn); }
        else
        {
            StorySpans.DropStories(m, stories);
            EtabsObjects.StoriesChanged(m, new Dictionary<string, string>(), stories);
        }
        // Rows and words of its stories that are of no object (an automatic load's range) are not touched: the save names them.
        m.DefinitionTables?.GetValueOrDefault(StoryGridOptions.StoryTable)?.RemoveAll(r => stories.Contains(r.GetValueOrDefault("Story") ?? ""));
        m.Stories.RemoveAll(s => s.Tower == name);
        var systems = Systems(m).Select(s => s.Name).Where(s => OfSystem(m, s) == name).ToHashSet(StringComparer.Ordinal);
        m.Grids.RemoveAll(g => systems.Contains(g.System ?? m.GridSystem));
        m.GeneralGrids?.RemoveAll(g => systems.Contains(g.System));
        m.ReferencePlanes?.RemoveAll(g => systems.Contains(g.System));
        m.ReferencePoints?.RemoveAll(g => systems.Contains(g.System));
        m.MoreGridSystems.RemoveAll(s => systems.Contains(s.Name));
        if (systems.Contains(m.GridSystem))
        {
            var next = m.MoreGridSystems[0];
            foreach (var g in m.Grids) if (g.System == next.Name) g.System = null;
            foreach (var d in m.DimensionLines ?? []) if (d.DefaultSystem == m.GridSystem) d.DefaultSystem = next.Name;
            (m.GridSystem, m.GridSystemExtra) = (next.Name, next.Extra);
            m.MoreGridSystems.RemoveAt(0);
        }
        foreach (var d in m.DimensionLines ?? []) if (d.DefaultSystem is { } s && systems.Contains(s)) d.DefaultSystem = m.GridSystem;
        var last = m.Towers!.Count == 2 ? m.Towers.Find(t => t != tower)!.Name : null;
        if (last is not null)
        {
            string Cut(string n) => n.StartsWith(last + "-", StringComparison.Ordinal) ? n[(last.Length + 1)..] : n;
            Rename(m, Cut, Cut);
        }
        m.Towers.Remove(tower);
        return count;
    }

    /// <summary>Assign Objects to Tower: these frames and areas go to a tower and stay where they stand. Their joints stay
    /// the first tower's, with their supports and loads (U3 of 2026-12-31).</summary>
    public static int Assign(StructuralModel m, IReadOnlyCollection<(bool Area, string Label, string Story)> objects, string tower) => AssignNamed(m, objects, tower).Count;

    /// <summary>The same, and the label each of them has now.</summary>
    internal static Dictionary<(bool Area, string Label, string Story), string> AssignNamed(StructuralModel m, IReadOnlyCollection<(bool Area, string Label, string Story)> objects, string tower)
    {
        Need(m, tower);
        var inside = StoriesOf(m, tower).Select(s => s.Name).ToHashSet(StringComparer.Ordinal);
        var moving = objects.Where(o => !inside.Contains(o.Story)).ToHashSet();
        return moving.Count > 0 ? Move(m, moving.Select(o => o.Story).ToHashSet(StringComparer.Ordinal), moving, tower) : [];
    }

    /// <summary>A tower's joints that only its file keeps, under objects assigned to another tower (U3), go to that tower with their
    /// supports and loads before their own is deleted.</summary>
    internal static void GiveJoints(StructuralModel m, string from)
    {
        string Place(string point, int story) => m.Point(point) is { } p && story >= 0 ? FormattableString.Invariant($"{Math.Round(p.X, 4)},{Math.Round(p.Y, 4)},{Math.Round(m.Elevation(story) - p.Below, 4)}") : "?";
        var others = new Dictionary<string, (string Point, string Story)>();
        var lines = m.Lines.GroupBy(l => l.Label).ToDictionary(g => g.Key, g => g.First());
        var areas = m.Areas.GroupBy(a => a.Label).ToDictionary(g => g.Key, g => g.First());
        void End(string point, int story) { if (story >= 0 && m.Stories[story].Tower != from) others.TryAdd(Place(point, story), (point, m.Stories[story].Name)); }
        foreach (var a in m.LineAssigns) if (lines.TryGetValue(a.Label, out var l) && m.StoryIndex(a.Story) is var s) { End(l.PointI, s - l.StoriesBelowI); End(l.PointJ, s); }
        foreach (var a in m.AreaAssigns) if (areas.TryGetValue(a.Label, out var x) && m.StoryIndex(a.Story) is var s) for (var c = 0; c < x.PointNames.Count; c++) End(x.PointNames[c], s - x.StoriesBelow.ElementAtOrDefault(c));
        others.Remove("?");
        var gone = m.PointAssigns.Select(a => (a.Point, a.Story)).Concat(m.PointLoads.Select(a => (Point: a.Object, a.Story))).Distinct()
            .Where(a => m.StoryIndex(a.Story) is >= 0 and var s && m.Stories[s].Tower == from && others.TryGetValue(Place(a.Point, s), out var to) && !m.PointAssigns.Exists(p => (p.Point, p.Story) == to)).ToList();
        foreach (var (point, story) in gone)
        {
            var to = others[Place(point, m.StoryIndex(story))];
            foreach (var a in m.PointAssigns) if (a.Point == point && a.Story == story) (a.Point, a.Story) = to;
            foreach (var a in m.PointLoads) if (a.Object == point && a.Story == story) (a.Object, a.Story) = to;
        }
        StorySpans.DropPoints(m, gone.Select(a => a.Point));
    }

    // ---- how ------------------------------------------------------------------------------------------------------------

    static TowerDef Need(StructuralModel m, string name) => m.Towers is null ? throw new ArgumentException("The model does not allow several towers: turn on Options > Allow Multiple Towers first.")
        : m.Towers.Find(t => t.Name == name) ?? throw new ArgumentException($"There is no tower named '{name}'. Towers: {string.Join(", ", m.Towers.Select(t => t.Name))}.");

    static void Free(StructuralModel m, string name)
    {
        if (m.Towers is null) throw new ArgumentException("The model does not allow several towers: turn on Options > Allow Multiple Towers first.");
        if (name.Length == 0 || name.Contains('"')) throw new ArgumentException("Give the tower a name.");
        if (m.Towers.Exists(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) throw new ArgumentException($"There is a tower named '{name}' already.");
    }

    static IEnumerable<(string Name, List<string> Extra)> Systems(StructuralModel m) => m.MoreGridSystems.Select(g => (g.Name, g.Extra)).Prepend((m.GridSystem, m.GridSystemExtra));

    static string BubbleSize(StructuralModel m) => StoryGridOptions.Get(m.GridSystemExtra, "BUBBLESIZE") ?? "1.25";

    /// <summary>Stories' new full names, in everything that says them.</summary>
    internal static void RenameStories(StructuralModel m, IReadOnlyDictionary<string, string> names) => Rename(m, n => names.GetValueOrDefault(n, n), n => n);

    /// <summary>New names of stories and grid systems, in everything that says them.</summary>
    static void Rename(StructuralModel m, Func<string, string> story, Func<string, string> system)
    {
        var names = m.Stories.Select(s => s.Name).Where(n => story(n) != n).ToDictionary(n => n, story, StringComparer.Ordinal);
        (string, string)? At(string name, string on) => names.TryGetValue(on, out var to) ? (name, to) : null;
        StoryKeep.Follow(m, s => names.TryGetValue(s, out var to) ? (to, to) : null, At, At, At);
        foreach (var r in m.DefinitionTables?.GetValueOrDefault(StoryGridOptions.StoryTable) ?? []) if (names.TryGetValue(r.GetValueOrDefault("Story") ?? "", out var to)) r["Story"] = to;
        foreach (var s in m.Stories) { SetSimilar(s, similar => names.GetValueOrDefault(similar, similar)); s.Name = names.GetValueOrDefault(s.Name, s.Name); }
        foreach (var g in m.Grids) if (g.System is { } s) g.System = system(s);
        foreach (var g in m.GeneralGrids ?? []) g.System = system(g.System);
        foreach (var g in m.ReferencePlanes ?? []) g.System = system(g.System);
        foreach (var g in m.ReferencePoints ?? []) g.System = system(g.System);
        foreach (var d in m.DimensionLines ?? []) if (d.DefaultSystem is { } s) d.DefaultSystem = system(s);
        foreach (var g in m.MoreGridSystems) g.Name = system(g.Name);
        m.GridSystem = system(m.GridSystem);
    }

    /// <summary>Gives what is on these stories (or only <paramref name="only"/> of it) to a tower, where it stands (T7 and T6B).</summary>
    static Dictionary<(bool Area, string Label, string Story), string> Move(StructuralModel m, IReadOnlySet<string> stories, IReadOnlySet<(bool Area, string Label, string Story)>? only, string tower)
    {
        var levels = Enumerable.Range(0, m.Stories.Count).Where(i => m.Stories[i].Tower == tower).Select(i => (Index: i, Z: m.Elevation(i))).ToList(); // bottom first
        var lines = m.Lines.GroupBy(l => l.Label, StringComparer.Ordinal).ToDictionary(x => x.Key, x => x.First(), StringComparer.Ordinal);
        var areas = m.Areas.GroupBy(a => a.Label, StringComparer.Ordinal).ToDictionary(x => x.Key, x => x.First(), StringComparer.Ordinal);
        bool Goes(bool area, string label, string story) => stories.Contains(story) && (only is null || only.Contains((area, label, story)));

        (int Index, double Z) At(double z) => levels.Where(l => l.Z >= z - ModelEdit.Tolerance).DefaultIfEmpty(levels[^1]).First();

        // Each joint: the lowest story of the tower at or above it; above the top one, the top story with the point above it (as F03 did).
        var joints = new Dictionary<(string Point, int Story), (string Point, int Story)>();
        (string Point, int Story) Joint(string point, int story)
        {
            if (joints.TryGetValue((point, story), out var known)) return known;
            var p = m.Point(point)!;
            var z = m.Elevation(story) - p.Below;
            var at = At(z);
            var below = Math.Round(at.Z - z, 9);
            if (Math.Abs(below) < 1e-9) below = 0;
            if (m.Points.Find(x => Math.Abs(x.X - p.X) < 1e-9 && Math.Abs(x.Y - p.Y) < 1e-9 && Math.Abs(x.Below - below) < 1e-6) is not { } to)
            {
                var n = 1;
                while (m.Point(n.ToString(System.Globalization.CultureInfo.InvariantCulture)) is not null) n++;
                m.Points.Add(to = new PlanPoint { Name = n.ToString(System.Globalization.CultureInfo.InvariantCulture), X = p.X, Y = p.Y, Below = below, Extra = [.. p.Extra] });
            }
            return joints[(point, story)] = (to.Name, at.Index);
        }
        string Label(string old)
        {
            var prefix = old.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
            var n = 1;
            while (lines.ContainsKey(prefix + n) || areas.ContainsKey(prefix + n) || m.AreaAssigns.Exists(a => a.Label == prefix + n)) n++;
            return prefix + n;
        }

        // Joints in the file's order of points, which gives the new ones their numbers.
        var ends = new HashSet<(string, int)>();
        foreach (var a in m.LineAssigns) if (Goes(false, a.Label, a.Story) && lines.TryGetValue(a.Label, out var l) && m.StoryIndex(a.Story) is var s) { ends.Add((l.PointI, s - l.StoriesBelowI)); ends.Add((l.PointJ, s)); }
        foreach (var a in m.AreaAssigns) if (Goes(true, a.Label, a.Story) && areas.TryGetValue(a.Label, out var x) && m.StoryIndex(a.Story) is var s) for (var c = 0; c < x.PointNames.Count; c++) ends.Add((x.PointNames[c], s - x.StoriesBelow.ElementAtOrDefault(c)));
        if (only is null)
        {
            foreach (var a in m.PointAssigns) if (stories.Contains(a.Story)) ends.Add((a.Point, m.StoryIndex(a.Story)));
            foreach (var a in m.PointLoads) if (stories.Contains(a.Story)) ends.Add((a.Object, m.StoryIndex(a.Story)));
            foreach (var k in m.Links ?? []) { if (stories.Contains(k.StoryI)) ends.Add((k.PointI, m.StoryIndex(k.StoryI))); if (stories.Contains(k.StoryJ)) ends.Add((k.PointJ, m.StoryIndex(k.StoryJ))); }
        }
        var openings = StorySpans.Openings(m).GroupBy(o => o.Label, StringComparer.Ordinal).ToDictionary(x => x.Key, x => x.First().Points, StringComparer.Ordinal);
        if (m.AreaAssigns.Exists(a => openings.ContainsKey(a.Label) && Goes(true, a.Label, a.Story))) throw new ArgumentException("A slab opening does not go to another tower with its floor yet: delete it first and draw it again there.");
        var order = m.Points.Select((p, i) => (p.Name, i)).ToDictionary(x => x.Name, x => x.i, StringComparer.Ordinal);
        // Objects assigned alone: story by story from the top, as U3 numbered them.
        var known = ends.Where(e => order.ContainsKey(e.Item1)).ToList();
        foreach (var (point, story) in only is null ? known.OrderBy(e => order[e.Item1]).ThenBy(e => e.Item2) : known.OrderByDescending(e => e.Item2).ThenBy(e => order[e.Item1])) Joint(point, story);

        var movedLines = new Dictionary<(string, string), (string, string)>();
        var movedAreas = new Dictionary<(string, string), (string, string)>();
        foreach (var a in m.LineAssigns)
        {
            if (!Goes(false, a.Label, a.Story) || !lines.TryGetValue(a.Label, out var l)) continue;
            var s = m.StoryIndex(a.Story);
            var (i, j) = (Joint(l.PointI, s - l.StoriesBelowI), Joint(l.PointJ, s));
            var turned = i.Story > j.Story; // the story of a line is its J end's: one drawn downwards is written from its other end
            if (turned) throw new ArgumentException($"{a.Label} on {a.Story} would stand upside down in {tower}.");
            bool Same(LineObject x) => x.Kind == l.Kind && x.PointI == i.Point && x.PointJ == j.Point && x.StoriesBelowI == j.Story - i.Story;
            if (lines.Values.FirstOrDefault(Same) is not { } to)
            {
                var label = Label(l.Label);
                m.Lines.Add(lines[label] = to = new LineObject { Label = label, Kind = l.Kind, PointI = i.Point, PointJ = j.Point, StoriesBelowI = j.Story - i.Story, Extra = [.. l.Extra] });
            }
            movedLines[(a.Label, a.Story)] = (to.Label, m.Stories[j.Story].Name);
        }
        foreach (var a in m.AreaAssigns)
        {
            if (!Goes(true, a.Label, a.Story) || !areas.TryGetValue(a.Label, out var x)) continue;
            var s = m.StoryIndex(a.Story);
            var corners = x.PointNames.Select((p, c) => Joint(p, s - x.StoriesBelow.ElementAtOrDefault(c))).ToList();
            var top = corners.Max(c => c.Story);
            var (points, below) = (corners.Select(c => c.Point).ToList(), corners.Select(c => top - c.Story).ToList());
            bool Same(AreaObject o) => o.Kind == x.Kind && o.PointNames.SequenceEqual(points) && o.StoriesBelow.SequenceEqual(below);
            if (areas.Values.FirstOrDefault(Same) is not { } to)
            {
                var label = Label(x.Label);
                m.Areas.Add(areas[label] = to = new AreaObject { Label = label, Kind = x.Kind, PointNames = points, StoriesBelow = below, Extra = [.. x.Extra] });
            }
            movedAreas[(a.Label, a.Story)] = (to.Label, m.Stories[top].Name);
        }
        var taken = movedLines.Values.Concat(movedAreas.Values).GroupBy(x => x).FirstOrDefault(g => g.Count() > 1)?.Key
            ?? movedLines.Values.Where(v => m.LineAssigns.Exists(a => (a.Label, a.Story) == v)).Concat(movedAreas.Values.Where(v => m.AreaAssigns.Exists(a => (a.Label, a.Story) == v))).Select(v => ((string, string)?)v).FirstOrDefault();
        if (taken is var (twice, on)) throw new ArgumentException($"Two objects would stand at the same place in {tower} ({twice} on {on}): delete one of them first.");

        // Objects assigned alone leave their joints as they are, with their supports and loads: ETABS keeps the joints the first
        // tower's, also one nothing of it stands on any more (U3 of 2026-12-31).
        var byName = only is not null ? [] : joints.ToDictionary(j => (j.Key.Point, m.Stories[j.Key.Story].Name), j => (j.Value.Point, m.Stories[j.Value.Story].Name));
        // A story named alone (a strip's, a table row's, an automatic load's) of a tower that goes becomes the story its level is under.
        (string, string)? Alone(string s)
        {
            if (only is not null || !stories.Contains(s)) return null;
            var at = m.Stories[At(m.Elevation(m.StoryIndex(s))).Index].Name;
            return (at, at);
        }
        StoryKeep.Follow(m, Alone, (p, s) => byName.TryGetValue((p, s), out var to) ? to : null,
            (l, s) => movedLines.TryGetValue((l, s), out var to) ? to : null, (l, s) => movedAreas.TryGetValue((l, s), out var to) ? to : null);
        m.Lines.RemoveAll(l => !m.LineAssigns.Exists(a => a.Label == l.Label));
        SlabDefs.DropNullLines(m);
        m.Areas.RemoveAll(x => !m.AreaAssigns.Exists(a => a.Label == x.Label));
        StorySpans.DropPoints(m, joints.Keys.Select(j => j.Point));
        return movedLines.Select(x => ((false, x.Key.Item1, x.Key.Item2), x.Value.Item1)).Concat(movedAreas.Select(x => ((true, x.Key.Item1, x.Key.Item2), x.Value.Item1))).ToDictionary(x => x.Item1, x => x.Item2);
    }
}
