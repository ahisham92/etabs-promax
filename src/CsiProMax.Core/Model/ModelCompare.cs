using System.Globalization;
using System.Text.Json.Nodes;
using CsiProMax.E2k;

namespace CsiProMax.Model;

/// <summary>
/// What was added, deleted and changed between two models, in plain words and with units (Ahmed 2026-12-30). It only reads
/// them. The second model's numbers are taken into the first one's units; an object that only has another label, or a
/// definition or story that only has another name, is found by where it is or what it holds and said once, as renamed. Every
/// part of the model is looked at: what no line here names is compared as the model file has it.
/// </summary>
public static class ModelCompare
{
    /// <summary>One change. <paramref name="What"/>: added, deleted, changed or renamed. <paramref name="Names"/>: the items it is about (several
    /// objects with the very same change are one line); <paramref name="Details"/>: each value that is another, "Depth: 500 mm, now 600 mm".</summary>
    public sealed record Change(string Group, string What, IReadOnlyList<string> Names, IReadOnlyList<string> Details);

    /// <summary>The changes, and how many of each kind each model has.</summary>
    public sealed record Result(Units Units, IReadOnlyList<Change> Changes, IReadOnlyList<(string What, int Before, int After)> Counts, IReadOnlyList<string> Notes)
    {
        public int Of(string what) => Changes.Where(c => c.What == what).Sum(c => c.Names.Count);
    }

    const double Tolerance = 1e-5;

    // One value of an item: its words, the value as the model has it and its unit.
    readonly record struct Fact(string Label, string Value, string Unit = "");
    sealed record Item(string Name, List<Fact> Facts);

    public static Result Run(StructuralModel before, StructuralModel after)
    {
        var notes = new List<string>();
        if (before.Target != after.Target) notes.Add($"The first is a {StructuralModel.TargetName(before.Target)} model and the second a {StructuralModel.TargetName(after.Target)} model.");
        if (before.ProgramVersion != after.ProgramVersion) notes.Add($"The first file is of version {before.ProgramVersion}, the second of {after.ProgramVersion}.");
        if (!ModelUnits.Same(before.Units, after.Units)) notes.Add($"The first is in {Said(before.Units)}, the second in {Said(after.Units)}. All values here are in {Said(before.Units)}.");
        // Copies: the names of the first are changed below as the second has them, and the second goes into the first's units.
        var a = ModelFile.FromJson(ModelFile.ToJson(before));
        var b = ModelUnits.Same(before.Units, after.Units) ? ModelFile.FromJson(ModelFile.ToJson(after)) : ModelUnits.Convert(after, before.Units);
        var changes = new List<Change>();
        Stories(a, b, changes);
        Renames(a, b, changes);
        var (one, two) = (Definitions(a), Definitions(b));
        foreach (var group in one.Keys.Concat(two.Keys).Distinct().ToList())
            Compare(group, one.GetValueOrDefault(group) ?? [], two.GetValueOrDefault(group) ?? [], changes);
        Objects(a, b, changes);
        Rest(a, b, changes);
        (string, int, int) Count(string what, Func<StructuralModel, int> of) => (what, of(before), of(after));
        var counts = new List<(string, int, int)>
        {
            Count("Stories", m => m.Stories.Count - 1), Count("Joints", m => m.Points.Count), Count("Frames", m => m.LineAssigns.Count), Count("Shells", m => m.AreaAssigns.Count), Count("Materials", m => m.Materials.Count), Count("Frame sections", m => m.FrameSections.Count),
            Count("Slab, deck and wall sections", m => m.ShellSections.Count), Count("Load patterns", m => m.LoadPatterns.Count), Count("Load cases", m => m.LoadCases.Count), Count("Load combinations", m => m.Combos.Count),
            Count("Loads on objects", m => m.PointLoads.Count + m.LineLoads.Count + m.AreaLoads.Count),
        };
        if (before.Target == ProgramOptions.Sap2000 && after.Target == ProgramOptions.Sap2000) counts.RemoveAll(c => c.Item1 == "Stories");
        return new(before.Units, Order(changes), counts, notes);
    }

    static string Said(Units u) => $"{ModelUnits.UnitText(ModelUnits.Dim.Force, u)}, {u.Length.ToLowerInvariant()}, {(ModelUnits.TempC(u.Temperature) == 1 ? "C" : "F")}";

    static List<Change> Order(List<Change> changes)
    {
        var groups = changes.Select(c => c.Group).Distinct().ToList();
        string[] first = ["Stories", "Grids", "Materials", "Frame sections", "Slab, deck and wall sections", "Load patterns", "Load cases", "Load combinations", "Frames", "Shells", "Joints"];
        string[] what = ["added", "deleted", "renamed", "changed"];
        int At(string g) => Array.IndexOf(first, g) is >= 0 and var i ? i : first.Length + groups.IndexOf(g);
        return [.. changes.OrderBy(c => At(c.Group)).ThenBy(c => Array.IndexOf(what, c.What))];
    }

    // ---- values ----

    static bool Number(string s, out double v) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);

    static bool Same(string a, string b)
    {
        if (a == b) return true;
        if (Number(a, out var x) && Number(b, out var y)) return Math.Abs(x - y) <= Math.Max(Tolerance * Math.Max(Math.Abs(x), Math.Abs(y)), 1e-9);
        // A list of numbers in one text (a function's points): each by itself.
        if (a.Contains(' ') && b.Contains(' '))
        {
            var (p, q) = (a.Split(' ', StringSplitOptions.RemoveEmptyEntries), b.Split(' ', StringSplitOptions.RemoveEmptyEntries));
            return p.Length == q.Length && !p.Where((t, i) => t != q[i] && !(Number(t, out var m) && Number(q[i], out var n) && Math.Abs(m - n) <= Math.Max(Tolerance * Math.Max(Math.Abs(m), Math.Abs(n)), 1e-9))).Any();
        }
        return string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase) && a.Trim().ToUpperInvariant() is "YES" or "NO" && a.Trim().Equals(b.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    static string Show(string v, string unit, string digits = "G6")
    {
        if (v.Trim().Length == 0) return "(blank)";
        if (Number(v, out var d) && !(v.Length > 1 && v[0] == '0' && char.IsDigit(v[1]))) v = Math.Abs(d) < 1e-9 ? "0" : Math.Abs(d) is >= 1e6 and < 1e15 ? Math.Round(d).ToString("0", CultureInfo.InvariantCulture) : d.ToString(digits, CultureInfo.InvariantCulture);
        else if (v.Length > 120) v = v[..117] + "...";
        return unit.Length > 0 ? v + " " + unit : v;
    }

    static List<string> Differences(List<Fact> a, List<Fact> b)
    {
        var said = new List<string>();
        var (p, q) = (Keyed(a), Keyed(b));
        foreach (var (label, was) in p)
            if (!q.TryGetValue(label, out var now)) said.Add($"{label}: {Show(was.Value, was.Unit)}, now not given");
            else if (!Same(was.Value, now.Value))
            {
                var (x, y) = (Show(was.Value, was.Unit), Show(now.Value, now.Unit));
                if (x == y) (x, y) = (Show(was.Value, was.Unit, "G12"), Show(now.Value, now.Unit, "G12"));
                said.Add(x == y ? $"{label}: other values" : $"{label}: {x}, now {y}");
            }
        foreach (var (label, now) in q) if (!p.ContainsKey(label)) said.Add($"{label}: {Show(now.Value, now.Unit)}, not given before");
        return said;
    }

    // The facts by their words; the same words again get a number (a second load of one pattern on a beam).
    static Dictionary<string, Fact> Keyed(List<Fact> facts)
    {
        var by = new Dictionary<string, Fact>(StringComparer.Ordinal);
        foreach (var f in facts)
        {
            var key = f.Label;
            for (var n = 2; !by.TryAdd(key, f); n++) key = $"{f.Label} ({n})";
        }
        return by;
    }

    static string Unit(ModelUnits.Dim d, StructuralModel m) => ModelUnits.UnitText(d, m.Units);

    // KEY value KEY value ...: each word with what follows it.
    static void Words(List<Fact> into, IReadOnlyList<string> t, int from, Func<string, ModelUnits.Dim> dim, StructuralModel m, string before = "")
    {
        for (var i = from; i < t.Count;)
        {
            var word = t[i];
            if (E2kText.IsQuoted(word) || Number(word, out _)) { into.Add(new(before + "Value", E2kText.Unquote(word))); i++; continue; }
            var values = new List<string>();
            for (i++; i < t.Count && (E2kText.IsQuoted(t[i]) || Number(t[i], out _)); i++) values.Add(E2kText.Unquote(t[i]));
            into.Add(new(before + CompareWords.Of(word), values.Count == 0 ? "Yes" : string.Join(" ", values), values.Count == 1 && Number(values[0], out _) ? Unit(dim(word), m) : ""));
        }
    }

    // ---- items of a list ----

    static void Compare(string group, List<Item> a, List<Item> b, List<Change> changes)
    {
        var (p, q) = (ByName(a), ByName(b));
        void Add(string what, List<Item> items)
        {
            // Many of one kind are one line; a few are shown with what they hold.
            if (items.Count > 0) changes.Add(new(group, what, items.Select(x => x.Name).ToList(), items.Count == 1 ? items[0].Facts.Take(12).Select(f => f.Label.Length > 0 ? $"{f.Label}: {Show(f.Value, f.Unit)}" : f.Value).ToList() : []));
        }
        Add("added", q.Where(x => !p.ContainsKey(x.Key)).Select(x => x.Value).ToList());
        Add("deleted", p.Where(x => !q.ContainsKey(x.Key)).Select(x => x.Value).ToList());
        Together(group, p.Where(x => q.ContainsKey(x.Key)).Select(x => (x.Value.Name, Differences(x.Value.Facts, q[x.Key].Facts))), changes);
    }

    static Dictionary<string, Item> ByName(List<Item> items)
    {
        var by = new Dictionary<string, Item>(StringComparer.Ordinal);
        foreach (var x in items) if (!by.TryAdd(x.Name, x)) by[x.Name].Facts.AddRange(x.Facts);
        return by;
    }

    static void Together(string group, IEnumerable<(string Name, List<string> Details)> changed, List<Change> changes)
    {
        foreach (var same in changed.Where(x => x.Details.Count > 0).GroupBy(x => string.Join("\n", x.Details)))
            changes.Add(new(group, "changed", same.Select(x => x.Name).ToList(), same.First().Details));
    }

    static readonly HashSet<string> PatternLines = new(StringComparer.Ordinal) { "SEISMIC", "WIND", "WINDEXPOSURE", "LOADPATTERN" };

    // Rows of the program's tables that say again what the definition's own lines say.
    static readonly HashSet<string> Again = new(["Combination Definitions|CaseName", "Combination Definitions|ScaleFactor", "Combination Definitions|ComboType", "Load Pattern Definitions|DesignType", "Load Pattern Definitions|SelfWtMult", "Load Case Definitions|Type"], StringComparer.OrdinalIgnoreCase);

    static bool Skip(string field) => field is "GUID" or "UniqueName" or "";

    /// <summary>The definitions of a model, by group, each with its values.</summary>
    static Dictionary<string, List<Item>> Definitions(StructuralModel m)
    {
        var all = new Dictionary<string, List<Item>>(StringComparer.Ordinal);
        List<Item> Group(string name) => all.TryGetValue(name, out var l) ? l : all[name] = [];
        var typed = new Dictionary<string, Dictionary<string, Item>>(StringComparer.Ordinal);
        void Put(string group, Item x) { Group(group).Add(x); (typed.TryGetValue(group, out var t) ? t : typed[group] = new(StringComparer.Ordinal)).TryAdd(x.Name, x); }
        Item? Has(string group, string name) => typed.GetValueOrDefault(group)?.GetValueOrDefault(name);

        Group("Grids").AddRange(m.Grids.Select(g => new Item($"{(g.System is { Length: > 0 } s && s != m.GridSystem ? s + ", " : "")}{g.Direction} grid {g.Label}", [new("Place", E2kText.Number(g.Coordinate), g.Direction == "T" ? "deg" : Unit(ModelUnits.Dim.Len, m)), .. Words(g.Extra)])));
        List<Fact> Words(IReadOnlyList<string> t) { var f = new List<Fact>(); ModelCompare.Words(f, t, 0, _ => ModelUnits.Dim.None, m); return f; }
        void Define(string group, Definition d)
        {
            var facts = new List<Fact>();
            foreach (var l in d.Lines) ModelCompare.Words(facts, l, 0, ModelUnits.DefinitionDim, m);
            foreach (var (table, rows) in d.Tables ?? []) foreach (var r in rows) Row(facts, table, r, m, "");
            Put(group, new(d.Name, facts));
        }
        foreach (var x in m.Materials) Define("Materials", x);
        foreach (var x in m.FrameSections) Define("Frame sections", x);
        foreach (var x in m.ShellSections) Define("Slab, deck and wall sections", x);
        foreach (var x in m.LoadPatterns)
        {
            List<Fact> facts = [new("Type", x.Type), new("Self weight multiplier", E2kText.Number(x.SelfWeight)), .. Words(x.Extra)];
            if (x.Auto is { } auto) facts.Add(new("Lateral load by the code", System.Text.Json.JsonSerializer.Serialize(auto)));
            Put("Load patterns", new(x.Name, facts));
        }
        foreach (var x in m.LoadCases)
        {
            var facts = new List<Fact>();
            foreach (var l in x.Lines)
                if (l.Count >= 2 && l[0] is "LOADPAT" or "ACCEL" && l.Count >= 2) ModelCompare.Words(facts, l, 2, _ => ModelUnits.Dim.None, m, $"Load {E2kText.Unquote(l[1])}, ");
                else ModelCompare.Words(facts, l, 0, _ => ModelUnits.Dim.None, m);
            Put("Load cases", new(x.Name, facts));
        }
        foreach (var x in m.Combos)
        {
            var facts = new List<Fact>();
            foreach (var l in x.Lines)
                if (l.Count >= 2 && l[0] is "LOADCASE" or "LOADCOMBO" && l.Count >= 2) facts.Add(new($"{E2kText.Unquote(l[1])}, factor", E2kText.Value(l, "SF") is { } sf ? E2kText.Unquote(sf) : "1"));
                else ModelCompare.Words(facts, l, 0, _ => ModelUnits.Dim.None, m);
            if (x.Notes is { Length: > 0 } n) facts.Add(new("Notes", n));
            Put("Load combinations", new(x.Name, facts));
        }
        foreach (var d in m.Diaphragms) Put("Diaphragms", new(d.Name, [new("Type", d.Type), .. Words(d.Extra)]));

        // The program's text kept as it is: by its first word and name.
        foreach (var (heading, lines) in m.Passthrough.Select(r => (r.Heading, r.Lines)).Concat(m.UnparsedLines.Select(u => (u.Key, u.Value))).Append(("CONTROLS", m.Controls)))
        {
            if (heading is "LOG" or "TABLE SETS") continue; // the log is said once, in Rest
            var items = new Dictionary<string, Item>(StringComparer.Ordinal);
            foreach (var line in lines)
            {
                var t = E2kText.Tokenize(line);
                if (t.Count == 0) continue;
                var named = t.Count > 1 && E2kText.IsQuoted(t[1]);
                var name = named ? E2kText.Unquote(t[1]) : "";
                var owner = t[0] is "CONCRETESECTION" or "SDSECTION" or "AUTOSECTION" or "NONPRISMATICSECTION" ? Has("Frame sections", name) : PatternLines.Contains(t[0]) ? Has("Load patterns", name) : null;
                var from = named ? 2 : 1;
                if (named && t.Count > 2 && E2kText.IsQuoted(t[2]) && (heading.StartsWith("TENDON", StringComparison.Ordinal) && heading != "TENDON SECTIONS" || heading.StartsWith("STRIP", StringComparison.Ordinal) || heading.StartsWith("LINK A", StringComparison.Ordinal) || heading.Contains("OVERWRITES", StringComparison.Ordinal))) { name += " at " + E2kText.Unquote(t[2]); from = 3; }
                if (!named) name = heading is "CONTROLS" || !heading.Contains("PREFERENCES", StringComparison.Ordinal) ? CompareWords.Of(t[0]) : "";
                else if (heading == "PIER/SPANDREL NAMES") name = (t[0] == "PIERNAME" ? "pier " : "spandrel ") + name;
                var item = owner ?? (items.TryGetValue(name, out var have) ? have : items[name] = new(name.Length == 0 ? CompareWords.Title(heading) : name, []));
                if (t[0] == "GROUP" && from < t.Count) { item.Facts.Add(new("Has " + string.Join(" ", t.Skip(from).Select(E2kText.Unquote)), "Yes")); continue; }
                if (t[0] is "MASSSOURCELOAD" && t.Count > 3) { item.Facts.Add(new($"Load {E2kText.Unquote(t[2])}, multiplier", E2kText.Unquote(t[3]))); continue; }
                if (t[0] == "SHELLUNIFORMLOADSET" && E2kText.Value(t, "LOADPAT") is { } pattern) { item.Facts.Add(new("Load " + E2kText.Unquote(pattern), E2kText.Value(t, "VALUE") ?? "", Unit(ModelUnits.Dim.Stress, m))); continue; }
                if (t[0] == "AUTOSECTION") { foreach (var x in t.Skip(2)) if (E2kText.IsQuoted(x)) item.Facts.Add(new("Lists " + E2kText.Unquote(x), "Yes")); continue; }
                var lead = owner is null ? "" : t[0] switch { "CONCRETESECTION" => "Bars, ", "SDSECTION" => "Drawn shape, ", "NONPRISMATICSECTION" => "Part, ", _ => "" };
                ModelCompare.Words(item.Facts, t, from, k => ModelUnits.LineDim(heading, k), m, lead);
            }
            Group(CompareWords.Title(heading)).AddRange(items.Values);
        }

        // The program's own tables: a row of a definition above goes to it, the others by the table and what the row is about.
        foreach (var (key, rows) in (m.DefinitionTables ?? []).Concat(m.Kept ?? []).Concat(m.Carried?.Rows ?? []))
        {
            var table = key[(key.IndexOf('|') + 1)..].Trim();
            if (table.Length == 0 || rows.Count == 0 || table.Equals("Case - Static 1 - Load Assignments", StringComparison.OrdinalIgnoreCase) || table.StartsWith("DATABASE FORMAT", StringComparison.OrdinalIgnoreCase)) continue;
            var items = new Dictionary<string, Item>(StringComparer.Ordinal);
            foreach (var r in rows)
            {
                var first = r.FirstOrDefault(kv => !Skip(kv.Key) && !Again.Contains(table + "|" + kv.Key) && kv.Value.Length > 0 && kv.Key is not ("Color" or "Table"));
                var own = table.StartsWith("Tendon Section Def", StringComparison.OrdinalIgnoreCase) ? "TendonSect" : table.StartsWith("Cable Section Def", StringComparison.OrdinalIgnoreCase) ? "CableSect" : table.StartsWith("Solid Property Def", StringComparison.OrdinalIgnoreCase) ? "SolidProp" : "";
                var id = r.ContainsKey(own) ? own : new[] { "Name", "SectionName", "Section", "Material", "Case", "ComboName", "LoadPat", "Frame", "Area", "Joint", "Solid", "Tendon", "Cable", "Link", "Item", "Kind", "Table" }.FirstOrDefault(r.ContainsKey) ?? (rows.Count > 1 ? first.Key : null);
                var name = id is null ? "" : r[id];
                var group = id switch { "SectionName" => "Frame sections", "Section" => table.StartsWith("Area", StringComparison.OrdinalIgnoreCase) ? "Slab, deck and wall sections" : "Frame sections", "Material" when table.StartsWith("Material", StringComparison.OrdinalIgnoreCase) => "Materials",
                    "Case" => "Load cases", "ComboName" => "Load combinations", "LoadPat" => "Load patterns", "Name" when table.StartsWith("Load Pattern", StringComparison.OrdinalIgnoreCase) => "Load patterns", "Name" when table.StartsWith("Load Case", StringComparison.OrdinalIgnoreCase) => "Load cases", _ => "" };
                var owner = group.Length > 0 ? Has(group, name) : null;
                var item = owner ?? (items.TryGetValue(name, out var have) ? have : items[name] = new(name.Length == 0 ? CompareWords.Title(table) : name, []));
                Row(item.Facts, table, r, m, id);
            }
            Group(CompareWords.Title(table)).AddRange(items.Values);
        }
        return all;
    }

    static void Row(List<Fact> facts, string table, Dictionary<string, string> r, StructuralModel m, string? key)
    {
        // Rows of a list inside an item (a tendon's points) are told apart by their number, in order.
        foreach (var (f, v) in r)
            if (!Skip(f) && f != key && f != "Table" && !Again.Contains(table + "|" + f)) facts.Add(new(CompareWords.Of(f), v, Number(v, out _) ? Unit(ModelUnits.RowDim(table, r, f), m) : ""));
    }

    // ---- stories and names ----

    static void Stories(StructuralModel a, StructuralModel b, List<Change> changes)
    {
        if (a.Target == ProgramOptions.Sap2000 && b.Target == ProgramOptions.Sap2000) return; // SAP2000 has none; the Engine's levels are its own
        var len = Unit(ModelUnits.Dim.Len, a);
        var tol = 0.002 / (ModelUnits.LengthM(a.Units.Length) ?? 1);
        var (gone, come) = (a.Stories.Where(s => b.Stories.All(x => x.Name != s.Name)).ToList(), b.Stories.Where(s => a.Stories.All(x => x.Name != s.Name)).ToList());
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var s in gone)
            if (come.Find(x => !names.ContainsValue(x.Name) && Math.Abs(b.Elevation(b.StoryIndex(x.Name)) - a.Elevation(a.StoryIndex(s.Name))) < tol) is { } same) names[s.Name] = same.Name;
        List<Item> Items(StructuralModel m) => m.Stories.Select((s, i) =>
        {
            var facts = new List<Fact> { new("Elevation", E2kText.Number(m.Elevation(i)), len) };
            if (i > 0) facts.Add(new("Height", E2kText.Number(s.Height), len));
            Words(facts, s.Extra, 0, k => k == "SPLICEHEIGHT" ? ModelUnits.Dim.Len : ModelUnits.Dim.None, m);
            return new Item(s.Name, facts);
        }).ToList();
        foreach (var (was, now) in names) changes.Add(new("Stories", "renamed", [now], [$"Name: {was}, now {now}"]));
        if (names.Count > 0)
            foreach (var p in NamePlaces.Find(a, names.Keys.ToHashSet(StringComparer.Ordinal)))
                if (p.Of == "Story" || p.Word.Contains("Story", StringComparison.OrdinalIgnoreCase) || p.Word == "SIMILARTO" || p.At >= 2 && NameKinds.At(p) is null or NameKind.None && p.Row is null && p.At >= 2) p.Put(names[p.Value]);
        Compare("Stories", Items(a), Items(b), changes);
    }

    static readonly (NameKind Kind, string Group, string Before)[] Named =
    [
        (NameKind.Material, "Materials", ""), (NameKind.Frame, "Frame sections", ""), (NameKind.Shell, "Slab, deck and wall sections", ""), (NameKind.Tendon, "Tendon sections", ""), (NameKind.Tendon, "Tendon Section Definitions", ""), (NameKind.Cable, "Cable Section Definitions", ""), (NameKind.Solid, "Solid Property Definitions", ""), (NameKind.Pattern, "Load patterns", ""), (NameKind.Function, "Functions", ""),
        (NameKind.Case, "Load cases", ""), (NameKind.Combo, "Load combinations", ""), (NameKind.Group, "Groups", ""), (NameKind.Diaphragm, "Diaphragms", ""), (NameKind.Pier, "Pier and spandrel labels", "pier "), (NameKind.Spandrel, "Pier and spandrel labels", "spandrel "),
        (NameKind.PointSpring, "Point spring properties", ""), (NameKind.LineSpring, "Line spring properties", ""), (NameKind.AreaSpring, "Area spring properties", ""),
    ];

    /// <summary>A definition only the first has and one only the second has, holding the very same: one renamed. The first model takes the new
    /// name everywhere, so what uses it does not count as changed.</summary>
    static void Renames(StructuralModel a, StructuralModel b, List<Change> changes)
    {
        Dictionary<string, List<Item>>? second = null;
        // A list of sections, or a combination of combinations, is told once the ones it names are: so until no more are found.
        for (var more = true; more;)
        {
            more = false;
            foreach (var (kind, group, before) in Named)
            {
                var (had, has) = (NameKinds.Names(a, kind), NameKinds.Names(b, kind));
                var (gone, come) = (had.Except(has, StringComparer.Ordinal).ToList(), has.Except(had, StringComparer.Ordinal).ToList());
                if (gone.Count == 0 || come.Count == 0) continue;
                var (p, q) = (ByName(Definitions(a).GetValueOrDefault(group) ?? []), ByName((second ??= Definitions(b)).GetValueOrDefault(group) ?? []));
                var names = new Dictionary<string, string>(StringComparer.Ordinal);
                // The one at the same place in the list first; at another place only one that holds enough to be told by it.
                foreach (var x in gone)
                    if (p.TryGetValue(before + x, out var was) && come.Where(y => q.TryGetValue(before + y, out var now) && ButName(was.Facts, x, now.Facts, y)).OrderBy(y => had.IndexOf(x) == has.IndexOf(y) ? 0 : 1).FirstOrDefault() is { } same
                        && (had.IndexOf(x) == has.IndexOf(same) || was.Facts.Count > 3))
                    {
                        names[x] = same;
                        come.Remove(same);
                    }
                if (names.Count == 0) continue;
                more = true;
                foreach (var (was, now) in names) changes.Add(new(group, "renamed", [before + now], [$"Name: {was}, now {now}"]));
                foreach (var place in NamePlaces.Find(a, names.Keys.ToHashSet(StringComparer.Ordinal)))
                    if (NameKinds.At(place) is { } at && (at & kind) != 0) place.Put(names[place.Value]);
            }
        }
    }

    /// <summary>The definitions the second model has under another name at the same place among the ones both have, each holding what the
    /// first's does (with every other new name in it too): for a save, which writes the names alone (2026-12-30).</summary>
    internal static Dictionary<NameKind, Dictionary<string, string>> GivenNames(StructuralModel was, StructuralModel now)
    {
        var maps = new Dictionary<NameKind, Dictionary<string, string>>();
        foreach (var kind in Named.Select(n => n.Kind).Distinct())
        {
            var (a, b) = (NameKinds.Names(was, kind), NameKinds.Names(now, kind));
            var (had, has) = (a.ToHashSet(StringComparer.Ordinal), b.ToHashSet(StringComparer.Ordinal));
            if (had.SetEquals(has)) continue;
            for (int i = 0, j = 0; i < a.Count && j < b.Count;)
            {
                var (gone, come) = (!has.Contains(a[i]), !had.Contains(b[j]));
                if (gone && come) { (maps.TryGetValue(kind, out var map) ? map : maps[kind] = new(StringComparer.Ordinal))[a[i]] = b[j]; i++; j++; }
                else if (gone) i++;
                else if (come) j++;
                else if (a[i] == b[j]) { i++; j++; }
                else break; // another order: nothing is told by place
            }
        }
        // The first with all those names, and the ones that then hold the same stay; those taken out may be named by others, so again.
        while (maps.Count > 0)
        {
            var named = ModelFile.FromJson(ModelFile.ToJson(was));
            RenameMany.Give(named, maps);
            var (p, q) = (Definitions(named), Definitions(now));
            var wrong = new List<(NameKind, string)>();
            foreach (var (kind, map) in maps)
            {
                var groups = Named.Where(n => n.Kind == kind).Select(n => (n.Group, n.Before)).ToList();
                foreach (var (from, to) in map)
                    if (!groups.Exists(g => (p.GetValueOrDefault(g.Group) ?? []).Find(x => x.Name == g.Before + to) is { } x && (q.GetValueOrDefault(g.Group) ?? []).Find(y => y.Name == g.Before + to) is { } y && Differences(x.Facts, y.Facts).Count == 0)) wrong.Add((kind, from));
            }
            if (wrong.Count == 0) break;
            foreach (var (kind, from) in wrong) { maps[kind].Remove(from); if (maps[kind].Count == 0) maps.Remove(kind); }
        }
        return maps;
    }

    // The same values, where the one's name stands for the other's (a pattern's case loads the pattern of its own name).
    static bool ButName(List<Fact> a, string x, List<Fact> b, string y) => a.Count == b.Count && !a.Where((f, i) =>
        !(f.Label == b[i].Label || f.Label.Contains(x, StringComparison.Ordinal) && f.Label.Replace(x, y, StringComparison.Ordinal) == b[i].Label) || !(Same(f.Value, b[i].Value) || f.Value == x && b[i].Value == y)).Any();

    // ---- objects ----

    sealed record Thing(string Name, string Label, string Story, IReadOnlyList<Xyz> At, List<Fact> Facts);

    static void Objects(StructuralModel a, StructuralModel b, List<Change> changes)
    {
        var tol = 0.002 / (ModelUnits.LengthM(a.Units.Length) ?? 1); // 2 mm: nearer than any two joints are drawn
        Pair("Frames", Frames(a), Frames(b), a, tol, changes);
        Pair("Shells", Shells(a), Shells(b), a, tol, changes);
        Pair("Joints", Joints(a), Joints(b), a, tol, changes);
    }

    static string Name(StructuralModel m, string label, string story) => m.Target == ProgramOptions.Sap2000 ? label : $"{label} at {story}";

    static void Assigned(List<Fact> facts, Assign x, StructuralModel m)
    {
        foreach (var l in x.Extra) Words(facts, l, 0, ModelUnits.AssignDim, m);
        foreach (var (table, rows) in x.Tables ?? []) foreach (var r in rows) Row(facts, table, r, m, null);
    }

    static ILookup<(string, string), ObjectLoad> Loads(IEnumerable<ObjectLoad> loads) => loads.ToLookup(l => (l.Object, l.Story));

    static void Loaded(List<Fact> facts, IEnumerable<ObjectLoad> loads, StructuralModel m)
    {
        // In one order in both models: a program does not keep the order in which loads were given.
        foreach (var l in loads.OrderBy(l => string.Join(" ", l.Tokens), StringComparer.Ordinal))
        {
            var t = l.Tokens;
            var type = E2kText.Value(t, "TYPE") is { } ty ? E2kText.Unquote(ty) : "";
            if (type is "UNIFLOADSET" or "UNIFORMLOADSET") { facts.Add(new("Load set " + (t.LastOrDefault(E2kText.IsQuoted) is { } set ? E2kText.Unquote(set) : ""), "Yes")); continue; }
            var name = $"Load {l.Pattern}, {CompareWords.LoadType(type)}" + (E2kText.Value(t, "DIR") is { } d ? ", " + CompareWords.Direction(E2kText.Unquote(d)) : "");
            var values = new List<string>();
            for (var i = 0; i + 1 < t.Count; i += 2)
                if (t[i] is not ("TYPE" or "LC" or "DIR") && !(t[i] is "RDSTART" && t[i + 1] == "0") && !(t[i] is "RDEND" && t[i + 1] == "1"))
                    facts.Add(new(name + (CompareWords.Of(t[i]) is "Value" ? "" : t[i] is "A" or "B" or "C" or "D" ? $", {t[i]} of Ax+By+Cz+D" : ", " + (t[i].Length == 2 && t[i][0] is 'F' or 'M' && t[i].Length == 2 ? t[i] : CompareWords.Of(t[i]).ToLowerInvariant())), E2kText.Unquote(t[i + 1]), Unit(ModelUnits.LoadDim(l, t[i]), m)));
        }
    }

    static List<Thing> Frames(StructuralModel m)
    {
        var at = Physical.Frames(m).GroupBy(f => (f.Label, f.Story)).ToDictionary(g => g.Key, g => g.First());
        var loads = Loads(m.LineLoads);
        return m.LineAssigns.Select(x =>
        {
            var facts = new List<Fact> { new("Section", x.Section ?? "None") };
            foreach (var second in x.Seconds ?? []) { facts.Add(new("Second frame's section", second.Section ?? "None")); foreach (var l in second.Extra) Words(facts, l, 0, ModelUnits.AssignDim, m, "Second frame, "); }
            Assigned(facts, x, m);
            Loaded(facts, loads[(x.Label, x.Story)], m);
            return new Thing(Name(m, x.Label, x.Story), x.Label, x.Story, at.TryGetValue((x.Label, x.Story), out var f) ? [f.I, f.J] : [], facts);
        }).ToList();
    }

    static List<Thing> Shells(StructuralModel m)
    {
        var at = Physical.Areas(m).GroupBy(f => (f.Label, f.Story)).ToDictionary(g => g.Key, g => g.First());
        var loads = Loads(m.AreaLoads);
        return m.AreaAssigns.Select(x =>
        {
            var facts = new List<Fact> { new("Section", x.Section ?? "None") };
            if (x.Diaphragm is { Length: > 0 } d) facts.Add(new("Diaphragm", d));
            Assigned(facts, x, m);
            Loaded(facts, loads[(x.Label, x.Story)], m);
            return new Thing(Name(m, x.Label, x.Story), x.Label, x.Story, at.TryGetValue((x.Label, x.Story), out var f) ? f.Corners : [], facts);
        }).ToList();
    }

    // A joint counts when it has something of its own: a support, a diaphragm, a load. The others come and go with the frames and shells.
    static List<Thing> Joints(StructuralModel m)
    {
        var loads = Loads(m.PointLoads);
        var points = m.Points.GroupBy(p => p.Name).ToDictionary(g => g.Key, g => g.First());
        var assigns = m.PointAssigns.GroupBy(x => (x.Point, x.Story)).ToDictionary(g => g.Key, g => g.First());
        var all = new List<Thing>();
        foreach (var key in assigns.Keys.Concat(loads.Select(l => l.Key)).Distinct())
        {
            var facts = new List<Fact>();
            if (assigns.TryGetValue(key, out var x))
            {
                if (x.Restraint is { Length: > 0 } r) facts.Add(new("Restraints", r));
                if (x.Diaphragm is { Length: > 0 } d) facts.Add(new("Diaphragm", d));
                Assigned(facts, x, m);
            }
            Loaded(facts, loads[key], m);
            if (facts.Count == 0) continue;
            var story = m.StoryIndex(key.Item2);
            all.Add(new(Name(m, key.Item1, key.Item2), key.Item1, key.Item2, points.TryGetValue(key.Item1, out var p) && story >= 0 ? [Physical.At(m, p, story)] : [], facts));
        }
        return all;
    }

    static void Pair(string group, List<Thing> a, List<Thing> b, StructuralModel m, double tol, List<Change> changes)
    {
        bool Here(Thing x, Thing y) => x.At.Count == y.At.Count && !x.At.Where((p, i) => Math.Abs(p.X - y.At[i].X) > tol || Math.Abs(p.Y - y.At[i].Y) > tol || Math.Abs(p.Z - y.At[i].Z) > tol).Any();
        var named = b.GroupBy(x => x.Name).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var free = b.ToHashSet(ReferenceEqualityComparer.Instance);
        var changed = new List<(string, List<string>)>();
        var (left, relabelled) = (new List<Thing>(), new List<(string Was, string Now)>());
        void Matched(Thing x, Thing y, string? place)
        {
            free.Remove(y);
            var said = Differences(x.Facts, y.Facts);
            if (place is not null) said.Insert(0, place);
            if (said.Count > 0) changed.Add((y.Name, said));
        }
        foreach (var x in a) if (named.TryGetValue(x.Name, out var y) && Here(x, y)) Matched(x, y, null); else left.Add(x);
        // By where it is, its corners in any order: the same object with another label.
        long Cell(double v) => (long)Math.Round(v / (tol * 5));
        string Key(IEnumerable<Xyz> at) => string.Join(";", at.Select(p => $"{Cell(p.X)},{Cell(p.Y)},{Cell(p.Z)}").Order(StringComparer.Ordinal));
        var places = b.Where(x => free.Contains(x) && x.At.Count > 0).GroupBy(x => Key(x.At)).ToDictionary(g => g.Key, g => g.ToList());
        var moved = new List<Thing>();
        foreach (var x in left)
            if (x.At.Count > 0 && places.TryGetValue(Key(x.At), out var there) && there.Find(free.Contains) is { } y)
            {
                if (x.Name != y.Name) relabelled.Add((x.Name, y.Name));
                Matched(x, y, Here(x, y) || group == "Joints" ? null : group == "Frames" ? "Drawn from the other end" : "Corners in another order");
            }
            else moved.Add(x);
        var deleted = new List<Thing>();
        foreach (var x in moved)
            if (named.TryGetValue(x.Name, out var y) && free.Contains(y)) Matched(x, y, $"Place: {Where(x, m)}, now {Where(y, m)}");
            else deleted.Add(x);
        var added = b.Where(free.Contains).ToList();
        void Add(string what, List<Thing> things)
        {
            foreach (var same in things.GroupBy(x => x.Facts.Find(f => f.Label == "Section").Value ?? ""))
                changes.Add(new(group, what, same.Select(x => x.Name).ToList(), same.Count() == 1 ? [.. same.First().At.Count > 0 ? new[] { "Place: " + Where(same.First(), m) } : [], .. same.First().Facts.Take(10).Select(f => $"{f.Label}: {Show(f.Value, f.Unit)}")] : same.Key.Length > 0 ? [$"Section: {same.Key}"] : []));
        }
        Add("added", added); Add("deleted", deleted);
        if (relabelled.Count > 0) changes.Add(new(group, "renamed", relabelled.Select(r => r.Now).ToList(), [.. relabelled.Take(200).Select(r => $"{r.Was}, now {r.Now}"), .. relabelled.Count > 200 ? new[] { $"and {relabelled.Count - 200} more" } : []]));
        Together(group, changed, changes);
    }

    static string Where(Thing x, StructuralModel m)
    {
        static string N(double v) => Math.Abs(v) < 1e-9 ? "0" : v.ToString("0.###", CultureInfo.InvariantCulture);
        if (x.At.Count == 0) return "not known";
        var shown = x.At.Take(4).Select(p => $"({N(p.X)}, {N(p.Y)}, {N(p.Z)})");
        return string.Join(" to ", shown) + (x.At.Count > 4 ? $" and {x.At.Count - 4} more corners" : "") + " " + Unit(ModelUnits.Dim.Len, m);
    }

    // ---- everything else ----

    // What the lists above have looked at, or what is the file's own and not the model's.
    static readonly HashSet<string> Seen = new(StringComparer.OrdinalIgnoreCase)
    {
        "Units", "Stories", "Grids", "Diaphragms", "Materials", "FrameSections", "ShellSections", "Points", "Lines", "Areas", "PointAssigns", "LineAssigns", "AreaAssigns", "LoadPatterns", "PointLoads", "LineLoads", "AreaLoads", "LoadCases", "Combos",
        "Passthrough", "DefinitionTables", "Kept", "Carried", "Controls", "UnparsedLines", "Source", "OpenedFrom", "SourceHeadings", "Target", "ProgramVersion",
    };

    static void Rest(StructuralModel a, StructuralModel b, List<Change> changes)
    {
        static JsonObject Json(StructuralModel m) => JsonNode.Parse(ModelFile.ToJson(m))!.AsObject().FirstOrDefault(x => x.Key.Equals("Model", StringComparison.OrdinalIgnoreCase)).Value as JsonObject ?? [];
        var (p, q) = (Json(a), Json(b));
        foreach (var key in p.Select(x => x.Key).Concat(q.Select(x => x.Key)).Distinct().Where(k => !Seen.Contains(k)).ToList())
        {
            var title = key.Equals("Title", StringComparison.OrdinalIgnoreCase) ? "Model title" : Spaced(key);
            List<Item> Items(JsonNode? n)
            {
                if (n is JsonObject o && o.All(x => x.Value is JsonArray or null)) return o.SelectMany(x => Items(x.Value).Select(i => i with { Name = Spaced(x.Key) + " " + i.Name })).ToList();
                if (n is JsonArray list && list.Any(x => x is JsonObject)) return list.Select((x, i) => new Item(NameOf(x, i), Flat(x, ""))).ToList();
                return n is null ? [] : [new(title, Flat(n, ""))];
            }
            Compare(title, Items(p[key]), Items(q[key]), changes);
        }
        static List<string> Log(StructuralModel m) => m.Passthrough.Find(r => r.Heading == "LOG")?.Lines.Where(l => l.Trim().Length > 0).ToList() ?? [];
        if (!Log(a).SequenceEqual(Log(b))) changes.Add(new("Comments and log", "changed", ["Comments and log"], [$"{Log(a).Count} lines, now {Log(b).Count}"]));
    }

    static string NameOf(JsonNode? x, int i) => x is JsonObject o && o.FirstOrDefault(k => k.Key.Equals("Name", StringComparison.OrdinalIgnoreCase) || k.Key.Equals("Label", StringComparison.OrdinalIgnoreCase)).Value is JsonValue v ? v.ToString() : $"number {i + 1}";
    static string Spaced(string key) => string.Concat(key.Select((c, i) => i == 0 ? char.ToUpperInvariant(c).ToString() : char.IsUpper(c) && !char.IsUpper(key[i - 1]) ? " " + char.ToLowerInvariant(c) : c.ToString()));

    static List<Fact> Flat(JsonNode? n, string at) => n switch
    {
        JsonObject o => o.SelectMany(x => Flat(x.Value, at.Length == 0 ? Spaced(x.Key) : at + ", " + Spaced(x.Key))).ToList(),
        JsonArray list when list.All(x => x is JsonValue) => [new(at, string.Join(" ", list.Select(x => x!.ToString())))],
        JsonArray list => list.SelectMany((x, i) => Flat(x, $"{at} {i + 1}")).ToList(),
        null => [],
        _ => [new(at, n.ToString())],
    };
}
