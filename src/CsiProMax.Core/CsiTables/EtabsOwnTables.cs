using System.Reflection;
using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.CsiTables;

/// <summary>
/// The whole model as ETABS 23.2's own database tables, with the names ETABS's File > Export gives them, for its File > Import as a new
/// model. ETABS opened our Access file on 2026-12-31 (CK11) and stopped at its first table, Program Control, as the Engine's own tables
/// (<see cref="ModelTables"/>) have ETABS's table names but fields of their own. The rows are those the Engine puts into a model open in
/// ETABS (<see cref="EtabsTableRows"/>), with the tables only a new model needs: the program and units, stories, bays and objects.
/// ETABS's own export of the same small model shows each one's form (CK11-own.accdb).
/// </summary>
public static partial class EtabsOwnTables
{
    /// <summary>Each table's fields in ETABS's order: the key its tables are edited by, and the name an exported table shows.</summary>
    static readonly Lazy<Dictionary<string, List<(string Key, string Name)>>> fields = new(() =>
    {
        var all = new Dictionary<string, List<(string, string)>>(StringComparer.OrdinalIgnoreCase);
        using var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("table-fields-etabs.txt")!);
        while (r.ReadLine() is { } line)
            if (!line.StartsWith('#') && line.Split(" :: ", 2) is { Length: 2 } parts)
                all[parts[0]] = parts[1].Split('|').Select(f => f.IndexOf('=') is var i and > 0 ? (f[..i], f[(i + 1)..]) : (f, f)).ToList();
        return all;
    });

    /// <summary>The first tables of an import, each after what it uses; the rest follow by name.</summary>
    static readonly string[] First =
    [
        "Program Control", "Tower and Base Story Definitions", "Story Definitions", "Grid Definitions - General", "Grid Definitions - Grid Lines", "Material Properties - General",
    ];
    static readonly string[] Last = ["Point Bays", "Beam Bays", "Column Bays", "Brace Bays", "Null Line Bays", "Floor Bays", "Wall Bays", "Null Area Bays", "Point Object Connectivity"];

    static string N(double v) => E2kText.Number(v);

    static readonly (string Key, string Value)[] Defaults = [("Color", "Gray8Dark"), ("BSColor", "Gray8Dark"), ("FromFile", "No"), ("RigidZone", "No"), ("NotSizeType", "Auto"), ("NotAutoFact", "1"),
        ("MaxInclVertCol", "1"), ("MaxInclHorzBmFlr", "20")];

    /// <summary>The model's tables. What has no row of ETABS's own yet is named in <paramref name="left"/>.</summary>
    public static List<ModelTable> Of(StructuralModel m, List<string>? left = null)
    {
        var t = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
        void Add(string table, Dictionary<string, string> row) { if (!t.TryGetValue(table, out var rows)) t[table] = rows = []; rows.Add(row); }

        // ---- the program, its units and codes ----
        string Code(string word) => m.Passthrough.SelectMany(p => p.Lines).Select(E2kText.Tokenize).Where(w => w.Count >= 3 && w[0] == word && w[1] == "CODE").Select(w => E2kText.Unquote(w[2])).FirstOrDefault() ?? "";
        var program = new Dictionary<string, string>
        {
            ["ProgramName"] = "ETABS", ["Version"] = "23.2.0", ["ProgLevel"] = "Ultimate", ["CurrUnits"] = $"{Force(m.Units.Force)}, {m.Units.Length.ToLowerInvariant()}, {m.Units.Temperature}", // ETABS itself
        };
        foreach (var (key, word) in new[] { ("StlFrmCode", "STEELPREFERENCE"), ("CompBmCode", "COMPOSITEPREFERENCE"), ("CompColCode", "COMPOSITECOLUMNPREFERENCE"), ("StlJstCode", "STEELJOISTPREFERENCE"),
            ("ConcFrmCode", "CONCRETEPREFERENCE"), ("ConcSlbCode", "CONCRETESLABPREFERENCE"), ("ShrWallCode", "WALLPREFERENCE") })
            if (Code(word) is { Length: > 0 } code) program[key] = code;
        Add("Program Control", program);

        // ---- stories, from the top ----
        Add("Tower and Base Story Definitions", new() { ["Tower"] = "T1", ["BSName"] = m.Base.Name, ["BSElev"] = N(m.Base.Elevation) });
        for (var i = m.Stories.Count - 1; i > 0; i--)
        {
            var s = m.Stories[i];
            string? Word(string w) { for (var k = 0; k + 1 < s.Extra.Count; k++) if (s.Extra[k] == w) return E2kText.Unquote(s.Extra[k + 1]); return null; }
            var row = new Dictionary<string, string> { ["Tower"] = "T1", ["Story"] = s.Name, ["Height"] = N(s.Height), ["IsMaster"] = Word("MASTERSTORY") ?? "No", ["SimilarTo"] = Word("SIMILARTO") ?? "None", ["IsSpliced"] = Word("SPLICEHEIGHT") is null ? "No" : "Yes" };
            if (Word("SPLICEHEIGHT") is { } splice) row["SpliceHt"] = splice;
            Add("Story Definitions", row);
        }

        // ---- points, lines and areas in plan ----
        foreach (var p in m.Points) Add("Point Bays", new() { ["Label"] = p.Name, ["IsAuto"] = "No", ["X"] = N(p.X), ["Y"] = N(p.Y), ["DZBelow"] = N(p.Below) });
        foreach (var l in m.Lines)
        {
            var row = new Dictionary<string, string> { ["Label"] = l.Label, ["PointBayI"] = l.PointI, ["PointBayJ"] = l.PointJ };
            if (l.Kind is LineKind.Column or LineKind.Brace) row["IEndStory"] = Level(l.StoriesBelowI);
            if (LineTable(l.Kind) is { } word) Add(word + " Bays", row);
        }
        var plan = m.Areas.Concat(ModelTables.KeptNullAreas(m).Select(k => k.Area)).ToList(); // an opening is a null area the text keeps as read
        foreach (var a in plan)
            for (var i = 0; i < a.PointNames.Count; i++)
            {
                var row = new Dictionary<string, string> { ["Label"] = a.Label, ["PointNumber"] = N(i + 1), ["PointBay"] = a.PointNames[i] };
                if (i == 0) row["NumPoints"] = N(a.PointNames.Count);
                if (a.Kind is not AreaKind.Floor) row["PointStory"] = Level(i < a.StoriesBelow.Count ? a.StoriesBelow[i] : 0);
                Add(AreaTable(a.Kind) + " Bays", row);
            }

        // ---- the objects on their stories, with numbers of their own as ETABS gives a new model's ----
        var open = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
        var joints = new Dictionary<(string, int), string>();
        var points = m.Points.GroupBy(p => p.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        string? Joint(string point, int story)
        {
            if (story < 0 || story >= m.Stories.Count || !points.TryGetValue(point, out var p)) return null;
            if (joints.TryGetValue((point, story), out var had)) return had;
            var (name, at) = (N(joints.Count + 1), Physical.At(m, p, story));
            joints[(point, story)] = name;
            Add("Point Object Connectivity", new() { ["UniqueName"] = name, ["IsAuto"] = "No", ["Story"] = m.Stories[story].Name, ["PointBay"] = point, ["IsSpecial"] = "No", ["X"] = N(at.X), ["Y"] = N(at.Y), ["Z"] = N(at.Z) });
            return name;
        }
        var labels = new Dictionary<(char Kind, string Unique), (string Label, string Story)>();
        var lines = m.Lines.GroupBy(l => l.Label, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var count = 0;
        foreach (var a in m.LineAssigns)
        {
            var s = m.StoryIndex(a.Story);
            if (s < 0 || !lines.TryGetValue(a.Label, out var line) || LineTable(line.Kind) is not { } word || Joint(line.PointI, s - line.BelowI) is not { } i || Joint(line.PointJ, s - line.BelowJ) is not { } j) continue;
            var unique = N(++count);
            labels[('f', unique)] = (a.Label, a.Story);
            Add(word + " Object Connectivity", new() { ["UniqueName"] = unique, ["Story"] = a.Story, [(word == "Null Line" ? "Line" : word) + "Bay"] = a.Label, ["UniquePtI"] = i, ["UniquePtJ"] = j });
        }
        var areas = plan.GroupBy(x => x.Label, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        count = 0;
        foreach (var a in m.AreaAssigns)
        {
            var s = m.StoryIndex(a.Story);
            if (s < 0 || !areas.TryGetValue(a.Label, out var area)) continue;
            var corners = area.PointNames.Select((p, i) => Joint(p, s - (i < area.StoriesBelow.Count ? area.StoriesBelow[i] : 0))).ToList();
            if (corners.Count < 3 || corners.Any(c => c is null)) continue;
            var unique = N(++count);
            labels[('a', unique)] = (a.Label, a.Story);
            var word = AreaTable(area.Kind);
            // More than four corners take more rows of the same name.
            for (var i = 0; i < corners.Count; i += 4)
            {
                var row = new Dictionary<string, string> { ["UniqueName"] = unique };
                if (i == 0) (row["Story"], row[(word == "Null Area" ? "Area" : word) + "Bay"]) = (a.Story, a.Label);
                for (var k = 0; k < 4 && i + k < corners.Count; k++) row["UniquePt" + N(k + 1)] = corners[i + k]!;
                Add(word + " Object Connectivity", row);
            }
        }
        foreach (var a in m.PointAssigns)
            Joint(a.Point, m.StoryIndex(a.Story));
        foreach (var ((point, story), unique) in joints) labels[('j', unique)] = (point, m.Stories[story].Name);
        foreach (var (table, rows) in t.Where(x => x.Key.EndsWith("Object Connectivity", StringComparison.Ordinal))) open[table] = rows;

        // ---- everything the Engine puts into a model open in ETABS ----
        var names = EtabsTableRows.UniqueNames(m, open);
        foreach (var (table, rows) in EtabsTableRows.Of(m, names))
        {
            if (t.ContainsKey(table) || rows.Count == 0) continue;
            var kind = table.StartsWith("Frame ", StringComparison.Ordinal) ? 'f' : table.StartsWith("Area ", StringComparison.Ordinal) ? 'a' : 'j';
            foreach (var r in rows)
                if (r.TryGetValue("UniqueName", out var u) && labels.TryGetValue((kind, u), out var at)) { r.TryAdd("Story", at.Story); r.TryAdd("Label", at.Label); }
            t[table] = rows;
        }
        var lists = m.Passthrough.SelectMany(p => p.Lines).Select(E2kText.Tokenize).Where(w => w.Count > 2 && w[0] == "AUTOSECTION")
            .SelectMany(w => w.Skip(2).Select(x => (Name: E2kText.Unquote(w[1]), Size: E2kText.Unquote(x)))).ToLookup(x => x.Name, x => x.Size, StringComparer.Ordinal);
        Sections(m, t, Add, lists, left);
        Rest(m, t, Add, lists, labels.ToDictionary(x => (x.Key.Kind, x.Value.Label, x.Value.Story), x => x.Key.Unique));

        Left(m, t, left);
        var known = fields.Value;
        // What ETABS asks for and the model does not say: a tower without a colour is refused, and its stories and grids with it
        // (CK12-ours-log.txt, 2026-12-31); the others it warns of. The values are those of its own export of a new model (CK11-own.accdb).
        var zoned = m.FrameSections.Where(s => s.Get("AUTORIGIDZONEAREA") == "Yes").Select(s => "F" + s.Name).Concat(m.ShellSections.Where(s => s.Get("AUTORIGIDZONEAREA") == "Yes").Select(s => "S" + s.Name)).ToHashSet(StringComparer.Ordinal);
        foreach (var (table, rows) in t.Where(x => x.Key.StartsWith("Frame Section Property Definitions", StringComparison.Ordinal) || x.Key.StartsWith("Wall Property Definitions", StringComparison.Ordinal)))
            if (known.TryGetValue(table, out var its) && its.Any(f => f.Key == "RigidZone"))
                foreach (var r in rows) if (zoned.Contains(table[..1].Replace('W', 'S') + r.GetValueOrDefault("Name"))) r["RigidZone"] = "Yes";
        foreach (var (table, rows) in t)
            if (known.TryGetValue(table, out var its))
                foreach (var (key, value) in Defaults)
                    if (its.Any(f => f.Key == key) && (key != "Color" || table is "Tower and Base Story Definitions" or "Story Definitions" or "Grid Definitions - General"))
                        foreach (var r in rows) if (r.GetValueOrDefault(key) is not { Length: > 0 } && (key != "NotAutoFact" || r["NotSizeType"] == "Auto") && !(key == "FromFile" && table.EndsWith("Auto Select List", StringComparison.Ordinal)))
                            r[key] = key != "Color" ? value : table == "Grid Definitions - General" ? "Gray6" : table == "Story Definitions" && rows.IndexOf(r) is < 3 and var top ? new[] { "Red", "Magenta", "Yellow" }[top] : value;
        foreach (var gone in t.Keys.Where(k => !known.ContainsKey(k))) left?.Add(gone);
        int Order(string name) => Array.IndexOf(First, name) is var f and >= 0 ? f - 1000 : Array.IndexOf(Last, name) is var l and >= 0 ? 1000 + l : name.EndsWith("Object Connectivity", StringComparison.Ordinal) ? 2000 : name.Contains("Assign", StringComparison.Ordinal) ? 3000 : 0;
        return t.Where(x => known.ContainsKey(x.Key)).OrderBy(x => Order(x.Key)).ThenBy(x => x.Key, StringComparer.Ordinal).Select(x =>
        {
            var have = known[x.Key].Where(f => x.Value.Any(r => r.TryGetValue(f.Key, out var v) && v.Length > 0)).ToList();
            return new ModelTable(x.Key, have.Select(f => f.Name).ToList(), have.Select(_ => "").ToList(), x.Value.Select(r => have.Select(f => r.GetValueOrDefault(f.Key) ?? "").ToList()).ToList());
        }).Where(x => x.Fields.Count > 0).ToList();
    }

    static string Force(string unit) => unit.ToUpperInvariant() switch { "KN" => "kN", "N" => "N", "KGF" => "kgf", "TONF" => "tonf", "KIP" => "kip", "LB" => "lb", _ => unit };

    // ETABS's own words: a column's lower end is "Below" (CK11-own), a brace's or wall's corner on its own story "Same".
    static string Level(int below) => below == 0 ? "Same" : below == 1 ? "Below" : N(below);

    static string? LineTable(LineKind kind) => kind switch { LineKind.Beam => "Beam", LineKind.Column => "Column", LineKind.Brace => "Brace", _ => null };
    static string AreaTable(AreaKind kind) => kind switch { AreaKind.Wall => "Wall", AreaKind.Null => "Null Area", _ => "Floor" };

    /// <summary>The section tables of the shapes the live link has no need of, by the sizes the .e2k names.</summary>
    static readonly Dictionary<string, (string Table, (string Word, string Key)[] Sizes)> Shapes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Steel I/Wide Flange"] = ("Steel I/Wide Flange", [("D", "t3"), ("B", "t2"), ("TF", "tf"), ("TW", "tw"), ("BB", "t2b"), ("TFB", "tfb"), ("FILLETRADIUS", "FilletRad")]),
        ["Steel Channel"] = ("Steel Channel", [("D", "t3"), ("B", "t2"), ("TF", "tf"), ("TW", "tw"), ("FILLETRADIUS", "FilletRad")]),
        ["Steel Tee"] = ("Steel Tee", [("D", "t3"), ("B", "t2"), ("TF", "tf"), ("TW", "tw"), ("FILLETRADIUS", "FilletRad")]),
        ["Steel Angle"] = ("Steel Angle", [("D", "t3"), ("B", "t2"), ("TF", "tf"), ("TW", "tw"), ("FILLETRADIUS", "FilletRad")]),
        ["Steel Tube"] = ("Steel Tube", [("D", "t3"), ("B", "t2"), ("TF", "tf"), ("TW", "tw"), ("CORNERRADIUS", "CornerRad")]),
        ["Steel Pipe"] = ("Steel Pipe", [("D", "t3"), ("TW", "tw")]),
        ["Steel Plate"] = ("Steel Plate", [("D", "t3"), ("B", "t2")]),
        ["Steel Rod"] = ("Steel Rod", [("D", "t3")]),
        ["Concrete Pipe"] = ("Concrete Pipe", [("D", "t3"), ("TW", "tw")]),
        ["Concrete Box"] = ("Concrete Box", [("D", "t3"), ("B", "t2"), ("TF", "tf"), ("TW", "tw")]),
        ["Concrete Cross"] = ("Concrete Cross", [("D", "t3"), ("B", "t2"), ("TF", "tf"), ("TW", "tw")]),
        ["Concrete Tee"] = ("Concrete Tee", [("D", "t3"), ("B", "t2"), ("TF", "tf"), ("TW", "tw"), ("TWB", "twb")]),
        ["Concrete L"] = ("Concrete L", [("D", "t3"), ("B", "t2"), ("TF", "tf"), ("TW", "tw"), ("TWB", "twb")]),
        ["Concrete Trapezoidal"] = ("Concrete Trapezoid", [("D", "t3"), ("B", "t2"), ("BB", "t2b")]),
    };

    static void Sections(StructuralModel m, Dictionary<string, List<Dictionary<string, string>>> t, Action<string, Dictionary<string, string>> add, ILookup<string, string> lists, List<string>? left)
    {
        const string Start = "Frame Section Property Definitions - ";
        var have = t.Where(x => x.Key.StartsWith(Start, StringComparison.Ordinal) && !x.Key.Contains("Reinforcing", StringComparison.Ordinal)).SelectMany(x => x.Value).Select(r => r.GetValueOrDefault("Name") ?? "").ToHashSet(StringComparer.Ordinal);
        var inch = m.Units.Length.ToUpperInvariant() switch { "IN" => 1, "FT" => 1 / 12.0, "M" => 0.0254, "CM" => 2.54, _ => 25.4 };
        var missing = new List<string>();
        // A library section names its file on the first one of it only (FILE "AISC15").
        var library = "";
        foreach (var s in m.FrameSections)
        {
            if (s.Get("FILE") is { Length: > 0 } file) library = file;
            if (have.Contains(s.Name)) continue;
            Dictionary<string, string> Row()
            {
                var r = new Dictionary<string, string> { ["Name"] = s.Name, ["Material"] = s.Material };
                var mods = PropertyDefs.Modifiers(s.Lines, PropertyDefs.FrameModifiers);
                foreach (var (k, f) in new[] { ("AMOD", "AMod"), ("A2MOD", "A2Mod"), ("A3MOD", "A3Mod"), ("JMOD", "JMod"), ("I2MOD", "I2Mod"), ("I3MOD", "I3Mod"), ("MMOD", "MMod"), ("WMOD", "WMod") }) r[f] = N(mods[k]);
                return r;
            }
            if (Shapes.TryGetValue(s.Shape ?? "", out var shape) && s.Number(shape.Sizes[0].Word) is not null)
            {
                var r = Row();
                foreach (var (word, key) in shape.Sizes) if (s.Number(word) is { } v) r[key] = N(v);
                if (shape.Table == "Steel I/Wide Flange") { r.TryAdd("t2b", r.GetValueOrDefault("t2") ?? ""); r.TryAdd("tfb", r.GetValueOrDefault("tf") ?? ""); r["FromFile"] = "No"; r.TryAdd("FilletRad", "0"); }
                add(Start + shape.Table, r);
            }
            else if (s.Shape is { Length: > 0 } size && LibrarySizes.Find(size) is { } z)
            {
                var r = Row();
                (r["FromFile"], r["FileName"], r["SectInFile"]) = ("Yes", library.Length > 0 ? library : "AISC15", size);
                foreach (var (key, v) in new[] { ("t3", z.D), ("t2", z.B), ("tf", z.TF), ("tw", z.TW), ("t2b", z.B), ("tfb", z.TF), ("FilletRad", z.Fillet) }) r[key] = N(v * inch);
                add(Start + "Steel I/Wide Flange", r);
            }
            else if (AutoSelect(lists, s, add, Start)) { }
            else missing.Add(s.Name);
        }
        if (missing.Count > 0) left?.Add($"frame section{(missing.Count == 1 ? "" : "s")} {string.Join(", ", missing.Take(8))}{(missing.Count > 8 ? $" and {missing.Count - 8} more" : "")}");
    }

    /// <summary>An auto select list: a row a section, the start on the first.</summary>
    static bool AutoSelect(ILookup<string, string> lists, FrameSection s, Action<string, Dictionary<string, string>> add, string start)
    {
        var sizes = lists[s.Name].ToList();
        if (sizes.Count == 0) return false;
        for (var i = 0; i < sizes.Count; i++)
        {
            var r = new Dictionary<string, string> { ["Name"] = s.Name, ["IncludedSec"] = sizes[i] };
            if (i == 0) 
            {
                // Its sizes from the library, as ETABS's own export says of the lists of a new model; a list of drawn sections has no file.
                var library = sizes.All(x => LibrarySizes.Find(x) is not null);
                (r["DesignType"], r["FromFile"], r["StartSect"]) = ("Steel", library ? "Yes" : "No", "Median");
                if (library) r["FileName"] = "AISC15";
            }
            add(start + "Auto Select List", r);
        }
        return true;
    }

    /// <summary>What the live link leaves to the open model and a new one needs: the case list, an auto select frame's own size, an area's kind.</summary>
    static void Rest(StructuralModel m, Dictionary<string, List<Dictionary<string, string>>> t, Action<string, Dictionary<string, string>> add, ILookup<string, string> lists, Dictionary<(char Kind, string Label, string Story), string> uniques)
    {
        List<Dictionary<string, string>> Rows(string table) => t.GetValueOrDefault(table) ?? [];
        // Plain slabs of the other types ETABS's form lists: mats, footings and stiff areas.
        var slabs = Rows("Slab Property Definitions").Select(r => r["Name"]).ToHashSet(StringComparer.Ordinal);
        foreach (var x in m.ShellSections)
            if (!x.IsWall && !x.IsDeck && !slabs.Contains(x.Name) && x.Get("SLABTYPE") is "Mat" or "Footing" or "Stiff" && x.Number("SLABTHICKNESS") is { } thick)
            {
                var r = new Dictionary<string, string> { ["Name"] = x.Name, ["PropType"] = x.Get("SLABTYPE")!, ["Material"] = x.Material, ["Thickness"] = N(thick) };
                var mods = PropertyDefs.Modifiers(x.Lines, PropertyDefs.ShellModifiers);
                foreach (var k in PropertyDefs.ShellModifiers) r[k is "MMOD" or "WMOD" ? k[..1] + "Mod" : k[..3].ToLowerInvariant() + "Mod"] = N(mods[k]);
                add("Slab Property Definitions", r);
            }
        // The notes of combinations.
        foreach (var c in m.Combos)
            if (c.Lines.Where(l => l.Contains("NOTES")).Select(l => l[l.IndexOf("NOTES") + 1]).FirstOrDefault() is { } remark && Rows("Load Combination Definitions").FirstOrDefault(r => r["Name"] == c.Name) is { } head) head["Notes"] = E2kText.Unquote(remark);
        // Spring and spandrel names on the objects.
        void Named(char kind, IEnumerable<(string Label, string Story, List<List<string>> Extra)> all, params (string Word, string Table, string Key)[] tables)
        {
            foreach (var (label, story, extra) in all)
                foreach (var (word, table, key) in tables)
                    if (extra.Select(x => x.IndexOf(word) is var i and >= 0 && i + 1 < x.Count ? E2kText.Unquote(x[i + 1]) : "").FirstOrDefault(x => x.Length > 0) is { } name && uniques.TryGetValue((kind, label, story), out var u))
                        add(table, new() { ["Story"] = story, ["Label"] = label, ["UniqueName"] = u, [key] = name });
        }
        Named('j', m.PointAssigns.Select(a => (a.Point, a.Story, a.Extra)), ("SPRINGPROP", "Joint Assignments - Springs", "SpringProp"));
        Named('f', m.LineAssigns.Select(a => (a.Label, a.Story, a.Extra)), ("SPRINGPROP", "Frame Assignments - Line Springs", "SpringProp"), ("SPANDREL", "Frame Assignments - Spandrel Labels", "SpandLabel"));
        Named('a', m.AreaAssigns.Select(a => (a.Label, a.Story, a.Extra)), ("SPRINGPROP", "Area Assignments - Area Springs", "SpringProp"), ("SPANDREL", "Area Assignments - Spandrel Labels", "SpandName"));
        // Uniform frame loads and moments: a new model's import has no open rows for the live link to keep them by.
        var lengths = Physical.Frames(m).GroupBy(f => (f.Label, f.Story)).ToDictionary(g => g.Key, g => g.First().Length);
        foreach (var l in m.LineLoads)
        {
            string? Word(string w) => l.Tokens.IndexOf(w) is var i and >= 0 && i + 1 < l.Tokens.Count ? E2kText.Unquote(l.Tokens[i + 1]) : null;
            double? Num(string w) => E2kText.TryNumber(Word(w), out var v) ? v : null;
            var (type, moment) = (Word("TYPE"), Word("TYPE")?.EndsWith('M') == true);
            if (!uniques.TryGetValue(('f', l.Object, l.Story), out var u) || !lengths.TryGetValue((l.Object, l.Story), out var length) || Word("LC") is not { } pattern) continue;
            var dir = Word("DIR")?.ToUpperInvariant() switch { "GRAV" => "Gravity", "X" => "X", "Y" => "Y", "Z" => "Z", "1" => "Local-1", "2" => "Local-2", "3" => "Local-3", "XPROJ" => "X Projected", "YPROJ" => "Y Projected", "GRAVPROJ" => "Gravity Projected", _ => null };
            if (dir is null) continue;
            var key = moment ? "Moment" : "Force";
            var row = new Dictionary<string, string> { ["Story"] = l.Story, ["Label"] = l.Object, ["UniqueName"] = u, ["LoadPattern"] = pattern, ["LoadType"] = key, ["Dir"] = dir, ["DistType"] = "Relative" };
            if (type is "UNIFF" or "UNIFM" && (Num("FVAL") ?? Num("MVAL")) is { } value)
            {
                (row["RelDistA"], row["RelDistB"], row["AbsDistA"], row["AbsDistB"], row[key + "A"], row[key + "B"]) = ("0", "1", "0", N(length), N(value), N(value));
                add("Frame Loads Assignments - Distributed", row);
            }
            else if (type == "TRAPM" && (Num("MSTART") ?? Num("FSTART")) is { } from && (Num("MEND") ?? Num("FEND")) is { } to && Num("RDSTART") is { } ra && Num("RDEND") is { } rb)
            {
                (row["RelDistA"], row["RelDistB"], row["AbsDistA"], row["AbsDistB"], row["MomentA"], row["MomentB"]) = (N(ra), N(rb), N(ra * length), N(rb * length), N(from), N(to));
                add("Frame Loads Assignments - Distributed", row);
            }
            else if (type == "POINTM" && (Num("MVAL") ?? Num("FVAL")) is { } turn && Num("RDIST") is { } rel)
            {
                (row["RelDist"], row["AbsDist"], row["Moment"]) = (N(rel), N(rel * length), N(turn));
                add("Frame Loads Assignments - Point", row);
            }
        }
        if (Rows("Load Case Definitions - Summary").Count == 0)
            foreach (var c in m.LoadCases)
                if (c.Lines.Select(l => l.IndexOf("TYPE") is var i and >= 0 && i + 1 < l.Count ? E2kText.Unquote(l[i + 1]) : null).FirstOrDefault(x => x is not null) is { } type)
                    add("Load Case Definitions - Summary", new() { ["Name"] = c.Name, ["Type"] = type });

        // The median of a list by the weight in the size's name: W24X94 of A-LatBm, W18X46 of A-CompBm, W14X90 of A-LatCol in ETABS's own export.
        var medians = new Dictionary<string, string>(StringComparer.Ordinal);
        string Median(string list)
        {
            if (medians.TryGetValue(list, out var had)) return had;
            double[] Said(string size) => [.. size.Split(['X', 'x']).Select(p => E2kText.TryNumber(p.TrimStart('W', 'M', 'S', 'H', 'P', 'C', 'L', 'T'), out var v) ? v : 0)];
            var sorted = lists[list].Select(x => (Name: x, Said: Said(x))).OrderBy(x => x.Said[^1]).ThenByDescending(x => x.Said[0]).ToList();
            return medians[list] = sorted[sorted.Count / 2].Name;
        }
        foreach (var r in Rows("Frame Assignments - Section Properties"))
            if (r.GetValueOrDefault("SectProp") is { } list && lists.Contains(list)) (r["Shape"], r["AutoSelect"], r["SectProp"]) = ("Auto Select", list, Median(list));

        var kinds = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (table, kind) in new[] { ("Deck Property Definitions", "Deck"), ("Slab Property Definitions", "Slab"), ("Wall Property Definitions - Specified", "Wall"), ("Wall Property Definitions - Auto Select List", "Wall") })
            foreach (var r in Rows(table)) if (r.GetValueOrDefault("Name") is { Length: > 0 } name) kinds.TryAdd(name, kind);
        var openings = m.AreaAssigns.Where(a => a.Extra.Exists(x => x.IndexOf("OPENING") is var i and >= 0 && i + 1 < x.Count && E2kText.Unquote(x[i + 1]).Equals("Yes", StringComparison.OrdinalIgnoreCase))).Select(a => (a.Label, a.Story)).ToHashSet();
        foreach (var r in Rows("Area Assignments - Section Properties"))
            if (openings.Contains((r.GetValueOrDefault("Label") ?? "", r.GetValueOrDefault("Story") ?? ""))) r["PropType"] = "Opening"; else
            if (kinds.TryGetValue(r.GetValueOrDefault("SectProp") ?? "", out var kind)) r["PropType"] = kind;

        // A slab's membrane is not said by the live link, whose table of the open model has it already.
        var said = m.ShellSections.GroupBy(x => x.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        foreach (var r in Rows("Slab Property Definitions"))
            if (string.IsNullOrEmpty(r.GetValueOrDefault("ModelType")) && r.GetValueOrDefault("Name") is { } name && said.TryGetValue(name, out var slab) && slab.Get("MODELINGTYPE") is { Length: > 0 } model) r["ModelType"] = model == "ShellThick" ? "Shell-Thick" : model;
        foreach (var r in Rows("Slab Property Definitions").Concat(Rows("Wall Property Definitions - Specified")))
            if (said.TryGetValue(r.GetValueOrDefault("Name") ?? "", out var sheet))
            {
                if (string.IsNullOrEmpty(r.GetValueOrDefault("ModelType")) && sheet.Get("MODELINGTYPE") is { Length: > 0 } way) r["ModelType"] = way == "ShellThick" ? "Shell-Thick" : way;
                if (sheet.Get("ONEWAYLOADDIST") is "Yes" or "YES") r["OneWayLoad"] = "Yes";
            }

        // A new link's length and area are one of the model's large unit: 12 in and 144 in2 in ETABS's own export, 1000 in a model in mm.
        var one = m.Units.Length.ToUpperInvariant() switch { "IN" => 12.0, "MM" => 1000, "CM" => 100, _ => 1 };
        foreach (var (table, rows) in t.Where(x => x.Key.StartsWith("Link Property Definitions - ", StringComparison.Ordinal)))
            foreach (var r in rows)
            {
                if (r.GetValueOrDefault("DefLength") == "1") r["DefLength"] = N(one);
                if (r.GetValueOrDefault("DefArea") == "1") r["DefArea"] = N(one * one);
            }
        // The curve and hysteresis of a material, whose rows the live link gives by strength only.
        var materials = m.Materials.GroupBy(x => x.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        foreach (var (table, words) in new[] {
            ("Concrete", new[] { ("SFc", "STRAINATFC"), ("SCap", "STRAINATULTIMATE"), ("FinalSlope", "FINALSLOPE") }),
            ("Steel", new[] { ("SHard", "STRAINATHARDENING"), ("SMax", "STRAINATMAXSTRESS"), ("SRup", "STRAINATRUPTURE"), ("FinalSlope", "FINALSLOPE") }),
            ("Rebar", new[] { ("SHard", "STRAINATHARDENING"), ("SCap", "STRAINATULTIMATE"), ("FinalSlope", "FINALSLOPE") }) })
            foreach (var r in Rows($"Material Properties - {table} Data"))
            {
                if (!materials.TryGetValue(r.GetValueOrDefault("Material") ?? "", out var x)) continue;
                if (x.Get("SSTYPE") is { Length: > 0 } curve) r.TryAdd("SSCurveOpt", curve);
                if (x.Get("HYSTYPE") is { Length: > 0 } hysteresis) r.TryAdd("SSHysType", hysteresis);
                foreach (var (key, word) in words) if (x.Number(word) is { } v) r.TryAdd(key, N(v));
                if (table == "Concrete") { r.TryAdd("LtWtConc", x.Get("LTWTCONC") is "Yes" or "YES" ? "Yes" : "No"); r.TryAdd("IsUserFr", "No"); r.TryAdd("FAngle", "0"); r.TryAdd("DAngle", "0"); }
            }
        // A floor cut at beams and walls with no size for its pieces, as a new model's are.
        var meshed = Rows("Area Assignments - Floor Auto Mesh Options").Select(r => (r.GetValueOrDefault("Label"), r.GetValueOrDefault("Story"))).ToHashSet();
        var unique = Rows("Area Assignments - Section Properties").GroupBy(r => (r.GetValueOrDefault("Label") ?? "", r.GetValueOrDefault("Story") ?? "")).ToDictionary(g => g.Key, g => g.First().GetValueOrDefault("UniqueName") ?? "");
        foreach (var a in m.AreaAssigns)
        {
            var words = a.Extra.SelectMany(x => x).ToList();
            string? Word(string w) => words.IndexOf(w) is var i and >= 0 && i + 1 < words.Count ? E2kText.Unquote(words[i + 1]) : null;
            if (Word("OBJMESHTYPE") != "AUTOMESH" || Word("MAXMESHSIZE") is not null || kinds.GetValueOrDefault(a.Section ?? "") is not ("Slab" or "Deck") || meshed.Contains((a.Label, a.Story)) || !unique.TryGetValue((a.Label, a.Story), out var u)) continue;
            var at = words.Select((w, i) => w == "MESHAT" && i + 1 < words.Count ? E2kText.Unquote(words[i + 1]) : "").ToHashSet();
            string Cut(string where) => at.Contains(where) ? "Yes" : "No";
            add("Area Assignments - Floor Auto Mesh Options", new() { ["Story"] = a.Story, ["Label"] = a.Label, ["UniqueName"] = u, ["MeshOption"] = "Auto Cookie Cut", ["AtBeams"] = Cut("BEAMS"), ["AtWalls"] = Cut("WALLS"), ["AtGrids"] = Cut("GRIDS"),
                ["Submesh"] = "No", ["Restraints"] = Word("ADDRESTRAINT") is { } held && held.Equals("Yes", StringComparison.OrdinalIgnoreCase) ? "Yes" : "No" });
        }
        // Where a linear case starts from: the preset P-Delta, or the end of a nonlinear case.
        foreach (var c in m.LoadCases)
            if (c.Lines.Select(l => l.IndexOf("INITCOND") is var i and >= 0 && i + 1 < l.Count ? E2kText.Unquote(l[i + 1]) : null).FirstOrDefault(x => x is not null) is { } from && Rows("Load Case Definitions - Linear Static").Find(r => r["Name"] == c.Name) is { } head)
                (head["Group"], head["StiffType"], head["NonlinCase"], head["DesignType"]) = ("None", from is "PRESET" or "NONE" ? "P-Delta" : "Nonlinear Case", from is "PRESET" or "NONE" ? "" : from, "Program Determined");
        foreach (var r in Rows("Material Properties - Basic Mechanical Properties"))
            if (!r.ContainsKey("G12") && E2kText.TryNumber(r.GetValueOrDefault("E1") ?? "", out var e) && E2kText.TryNumber(r.GetValueOrDefault("U12") ?? "", out var u)) r["G12"] = N(e / (2 * (1 + u)));
    }

    /// <summary>What the model has and no row says, so that an export never leaves something out without naming it.</summary>
    static void Left(StructuralModel m, Dictionary<string, List<Dictionary<string, string>>> t, List<string>? left)
    {
        if (left is null) return;
        void Names(string what, IEnumerable<string> all, Func<string, bool> tables)
        {
            var have = t.Where(x => tables(x.Key)).SelectMany(x => x.Value).SelectMany(r => new[] { r.GetValueOrDefault("Name"), r.GetValueOrDefault("Material") }).Where(x => x is not null).ToHashSet(StringComparer.Ordinal);
            var gone = all.Where(x => !have.Contains(x)).Distinct(StringComparer.Ordinal).ToList();
            if (gone.Count > 0) left.Add($"{(gone.Count == 1 ? what : what + "s")} {string.Join(", ", gone.Take(8))}{(gone.Count > 8 ? $" and {gone.Count - 8} more" : "")}");
        }
        void Count(string what, int all, params string[] tables)
        {
            var rows = tables.Sum(x => t.GetValueOrDefault(x)?.Count ?? 0);
            if (rows < all) left.Add($"{all - rows} of {all} {what}");
        }
        Names("slab, deck or wall section", m.ShellSections.Select(x => x.Name), k => k.StartsWith("Slab Property", StringComparison.Ordinal) || k.StartsWith("Deck Property", StringComparison.Ordinal) || k.StartsWith("Wall Property", StringComparison.Ordinal));
        Names("load case", m.LoadCases.Select(x => x.Name), k => (k.StartsWith("Load Case Definitions - ", StringComparison.Ordinal) && k != "Load Case Definitions - Summary") || k.StartsWith("Modal Case Definitions", StringComparison.Ordinal));
        Names("spring property", m.Passthrough.SelectMany(x => x.Lines).Concat(m.UnparsedLines.Values.SelectMany(x => x)).Select(E2kText.Tokenize).Where(w => w.Count > 1 && w[0] is "POINTSPRING" or "LINESPRING" or "AREASPRING").Select(w => E2kText.Unquote(w[1])), k => k.StartsWith("Spring Property Definitions", StringComparison.Ordinal));
        Names("load combination", m.Combos.Select(x => x.Name), k => k == "Load Combination Definitions");
        var auto = m.Passthrough.Where(x => x.Heading == "LOAD PATTERNS").SelectMany(x => x.Lines).Concat(m.UnparsedLines.GetValueOrDefault("LOAD PATTERNS") ?? []).Select(E2kText.Tokenize).Where(w => w.Count > 2 && w[0] is "SEISMIC" or "WIND").Select(w => E2kText.Unquote(w[1]));
        Names("automatic load of pattern", auto, k => k.StartsWith("Load Pattern Definitions - Auto", StringComparison.Ordinal));
        Names("function", m.Passthrough.Where(x => x.Heading == "FUNCTIONS").SelectMany(x => x.Lines).Select(E2kText.Tokenize).Where(w => w.Count > 2 && w[0] == "FUNCTION").Select(w => E2kText.Unquote(w[1])), k => k.StartsWith("Functions - ", StringComparison.Ordinal));
        Count("area loads", m.AreaLoads.Count, "Area Load Assignments - Uniform", "Area Load Assignments - Uniform Load Sets", "Area Load Assignments - Temperature", "Area Load Assignments - Non-uniform");
        Count("frame loads", m.LineLoads.Count, "Frame Loads Assignments - Distributed", "Frame Loads Assignments - Point", "Frame Loads Assignments - Temperature");
        Count("joint loads", m.PointLoads.Count, "Joint Loads Assignments - Force");
        if (m.Passthrough.SelectMany(x => x.Lines).Any(l => l.TrimStart().Split(' ')[0].EndsWith("PREFERENCE", StringComparison.Ordinal) && !l.Contains(" CODE ", StringComparison.Ordinal)))
            left.Add("design preferences, design overwrites and the combinations picked for design (the design codes are in it)");
        if (m.Links is { Count: > 0 } links) left.Add($"{links.Count} drawn link{(links.Count == 1 ? "" : "s")}");
    }
}
