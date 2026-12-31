using CsiProMax.E2k;

namespace CsiProMax.Model;

/// <summary>
/// What the forms of ETABS's Design menu pick beside the preferences and overwrites: the combinations and the groups of each design, a
/// frame's own design procedure, and the general pier sections. The forms used to keep their picks in the Engine alone, so none
/// reached ETABS (Ahmed 2026-12-30, "check things for remaining results without PC build literally everything"). They are read and set
/// here where ETABS's own text has them: a combination's DESIGN words, a group's use, a frame's DESIGN word, and PIERSECTION.
/// </summary>
public static class DesignChoices
{
    /// <summary>Each design as the forms name it, its word on a combination's line and its place among the combination's nine numbers in the .EDB.
    /// Steel Joist's word is in no .e2k we have: its place is from ETABS's own default combination DJST1.</summary>
    public static readonly (string Kind, string Word, int Place)[] Combinations =
    [
        ("steel", "Steel", 1), ("composite", "Composite", 2), ("composite_column", "Composite Column", 3), ("joist", "Steel Joist", 4),
        ("connection", "Connection", 5), ("concrete", "Concrete", 6), ("shear_wall", "Wall", 7), ("slab", "Slab", 8),
    ];

    /// <summary>What a combination is for in a design, by its number in the .EDB (4: ETABS's own DCmpC1, composite beams while built).</summary>
    public static readonly string[] Uses = ["", "Strength", "Deflection", "", "Construction"];

    /// <summary>The form's lists, a tab each.</summary>
    static readonly (string Item, string Use)[] Lists = [("Design Combinations", "Strength"), ("Deflection Combinations", "Deflection"), ("Construction Combinations", "Construction")];

    const string Groups = "Design Groups";
    static readonly Dictionary<string, string> GroupUse = new(StringComparer.Ordinal) { ["steel"] = "Steel", ["concrete"] = "Concrete", ["composite"] = "Composite" };

    /// <summary>ETABS's procedures by the number a frame's record has (design-small.EDB designed by ETABS: 4 its joists, 7 an encased column, 13 a filled one).
    /// The words of No Design and Composite Column Design are from an .e2k of ETABS Ultimate 23.2 (ULT4, 2026-12-30); concrete's and the joists' are not shown by any yet.</summary>
    public static readonly (string Name, int Number, string Word, bool InText)[] Procedures =
    [
        ("Steel Frame Design", 1, "STEEL", true), ("Concrete Frame Design", 2, "CONCRETE", false), ("Composite Beam Design", 3, "COMPOSITE", true),
        ("Steel Joist Design", 4, "STEEL JOIST", false), ("No Design", 7, "NODESIGN", true), ("Composite Column Design", 13, "COMPOSITECOLUMN", true),
    ];

    public const string ProcedureWord = "DESIGN", PierSections = "PIER SECTIONS";

    public static string FrameName(LineAssign a) => a.Label + "@" + a.Story;

    /// <summary>A combination's use in a design, or "".</summary>
    public static string UseOf(LoadCombo c, string word) => c.Lines.Where(l => E2kText.Value(l, "DESIGN") is { } d && E2kText.Unquote(d) == word)
        .Select(l => E2kText.Unquote(E2kText.Value(l, "COMBOTYPE") ?? "Strength")).FirstOrDefault() ?? "";

    /// <summary>The combinations of a design's service checks: ETABS's own table of the design's combinations has a type for each (ComboType),
    /// its text and the saves we have show none, so they go with the file in its log and into the table at the Run (DesignKept).</summary>
    internal static readonly (string Kind, string Item, string Table, string Type)[] ByTable =
    [
        ("concrete", "Crack Width Combinations", "Concrete Frame Design Load Combination Data", "Crack Width"),
        ("slab", "Service Initial Combinations", "Concrete Slab Design Load Combination Data", "Service Initial"),
        ("slab", "Service Normal Combinations", "Concrete Slab Design Load Combination Data", "Service Normal"),
        ("slab", "Service Sustained Combinations", "Concrete Slab Design Load Combination Data", "Service Sustained"),
    ];

    /// <summary>The combinations picked for one of them that the model still has.</summary>
    internal static List<string> Picked(StructuralModel m, string kind, string item) => m.Target != ProgramOptions.Etabs ? []
        : [.. (m.Kept?.GetValueOrDefault(ProgramForms.PreferenceExtrasKept)?.Find(r => r.GetValueOrDefault("Kind") == kind && r.GetValueOrDefault("Item") == item)?.GetValueOrDefault("Value") ?? "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries).Where(n => m.Combos.Exists(c => c.Name == n))];

    /// <summary>The slab design's picked stories and the concrete shell design's requests. ETABS has a table for neither; both are in its .EDB
    /// (SL2 to SL4, S4 and S5 of ETABS Ultimate 23.2, 2026-12-30), where the Engine reads and writes them.</summary>
    public const string StoriesItem = "Design Stories", RequestsItem = "Design Requests";

    public sealed record ShellRequest(string Name, string Notes, List<string> Groups, List<string> Combos);

    /// <summary>The requests as one text: name, notes, groups and combinations with a bar between them, two bars between requests.</summary>
    public static string Said(IEnumerable<ShellRequest> requests) => string.Join(" || ", requests.Select(r => $"{r.Name} | {r.Notes} | {string.Join(";", r.Groups)} | {string.Join(";", r.Combos)}"));

    public static List<ShellRequest> Requests(string text) => [.. text.Split("||", StringSplitOptions.RemoveEmptyEntries).Select(r => r.Split('|', StringSplitOptions.TrimEntries)).Select(p => p.Length == 4
        ? new ShellRequest(p[0], p[1], List(p[2]), List(p[3])) : throw new ArgumentException("A design request is a name, notes, groups and combinations with a bar between them."))];

    static List<string> List(string text) => [.. text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    /// <summary>One of the two as the model holds it, "" for none; a story, group or combination it has no more is left out.</summary>
    public static string Held(StructuralModel m, string kind, string item)
    {
        if (m.Target != ProgramOptions.Etabs) return "";
        var text = Kept(m, kind, item);
        if (item == StoriesItem) return string.Join(";", m.Stories.Select(s => s.Name).Where(List(text).Contains));
        var groups = GroupNames(m).Prepend("All").ToList();
        return Said(Requests(text).Select(r => r with { Groups = [.. r.Groups.Where(groups.Contains)], Combos = [.. r.Combos.Where(c => m.Combos.Exists(x => x.Name == c))] }));
    }

    internal static string Kept(StructuralModel m, string kind, string item) => m.Kept?.GetValueOrDefault(ProgramForms.PreferenceExtrasKept)?.Find(r => r.GetValueOrDefault("Kind") == kind && r.GetValueOrDefault("Item") == item)?.GetValueOrDefault("Value") ?? "";

    /// <summary>Keeps what the file says of one of them, for the forms.</summary>
    internal static void Keep(StructuralModel m, string kind, string item, string value)
    {
        if (value.Length == 0) return;
        m.Kept ??= new(StringComparer.OrdinalIgnoreCase);
        if (!m.Kept.TryGetValue(ProgramForms.PreferenceExtrasKept, out var rows)) m.Kept[ProgramForms.PreferenceExtrasKept] = rows = [];
        rows.Add(new() { ["Kind"] = kind, ["Item"] = item, ["Value"] = value });
    }

    /// <summary>What the forms show of a design (or of "procedure" by frame, "pier_sections" by name).</summary>
    public static Dictionary<string, string> Read(StructuralModel m, string kind)
    {
        var o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (m.Target != ProgramOptions.Etabs) return o;
        if (kind == "procedure")
        {
            foreach (var a in m.LineAssigns)
                if (PropertyDefs.Value(a.Extra, ProcedureWord) is { } word) o[FrameName(a)] = Array.Find(Procedures, p => p.Word == E2kText.Unquote(word)).Name ?? E2kText.Unquote(word);
            return o;
        }
        if (kind == "pier_sections")
        {
            // The base material, then each line of its drawn shape (2026-12-31).
            foreach (var t in PierLines(m)) o[E2kText.Unquote(t[1])] = string.Join("\n", SectionDesigner.Lines(m, E2kText.Unquote(t[1])).Select(l => string.Join(" ", l)).Prepend(E2kText.Unquote(E2kText.Value(t, "BASEMATERIAL") ?? "")));
            return o;
        }
        if (Array.Find(Combinations, c => c.Kind == kind) is { Word: { } design })
            foreach (var (item, use) in Lists)
                if (m.Combos.Where(c => UseOf(c, design) == use).Select(c => c.Name).ToList() is { Count: > 0 } picked) o[item] = string.Join(";", picked);
        if (GroupUse.TryGetValue(kind, out var field) && GroupNames(m).Prepend("All").Where(g => InDesign(m, g, field)).ToList() is { Count: > 0 } groups) o[Groups] = string.Join(";", groups);
        return o;
    }

    /// <summary>Sets one of them; false when the item is not one of these.</summary>
    public static bool Set(StructuralModel m, string kind, string item, string value)
    {
        if (m.Target != ProgramOptions.Etabs) return false;
        var names = value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.Ordinal);
        if (kind == "procedure") { SetProcedure(m, item, value); return true; }
        if (kind == "pier_sections") { SetPierSection(m, item, value); return true; }
        if (kind == "slab" && item == StoriesItem && names.FirstOrDefault(n => m.Stories.All(s => s.Name != n)) is { } story) throw new ArgumentException($"There is no story named '{story}'.");
        if (kind == "shell" && item == RequestsItem) CheckRequests(m, Requests(value));
        if (Array.Exists(ByTable, t => t.Kind == kind && t.Item == item) && names.FirstOrDefault(n => m.Combos.All(c => c.Name != n)) is { } gone) throw new ArgumentException($"There is no load combination named '{gone}'.");
        if (Array.Find(Lists, l => l.Item.Equals(item, StringComparison.OrdinalIgnoreCase)) is { Use: { } use } && Array.Find(Combinations, c => c.Kind == kind) is { Word: { } design })
        {
            if (names.FirstOrDefault(n => m.Combos.All(c => c.Name != n)) is { } none) throw new ArgumentException($"There is no load combination named '{none}'.");
            foreach (var c in m.Combos)
                if (names.Contains(c.Name)) SetUse(c, design, use);
                else if (UseOf(c, design) == use) SetUse(c, design, "");
            return true;
        }
        if (item.Equals(Groups, StringComparison.OrdinalIgnoreCase) && GroupUse.TryGetValue(kind, out var field))
        {
            // "All" is always there in ETABS's list; its record has the same uses as another group's (EdbSave.AllGroupPlan).
            List<string> all = ["All", .. GroupNames(m)];
            if (names.FirstOrDefault(n => !all.Contains(n)) is { } none) throw new ArgumentException($"There is no group named '{none}'.");
            foreach (var g in all)
                if (names.Contains(g) != InDesign(m, g, field))
                    StructureExtras.Set(m, StructureExtras.GroupTable, g, new Dictionary<string, string>(StructureExtras.Get(m, StructureExtras.GroupTable, g)) { [field] = names.Contains(g) ? "Yes" : "No" });
            return true;
        }
        return false;
    }

    static void CheckRequests(StructuralModel m, List<ShellRequest> requests)
    {
        var groups = GroupNames(m).Prepend("All").ToList();
        foreach (var r in requests)
        {
            if (r.Name.Length == 0) throw new ArgumentException("A design request needs a name.");
            if (requests.Count(x => x.Name.Equals(r.Name, StringComparison.OrdinalIgnoreCase)) > 1) throw new ArgumentException($"There are two design requests named '{r.Name}'.");
            if (r.Groups.Count == 0 || r.Combos.Count == 0) throw new ArgumentException($"Design request '{r.Name}' needs a group and a combination.");
            if (r.Groups.Find(g => !groups.Contains(g)) is { } group) throw new ArgumentException($"There is no group named '{group}'.");
            if (r.Combos.Find(c => !m.Combos.Exists(x => x.Name == c)) is { } combo) throw new ArgumentException($"There is no load combination named '{combo}'.");
        }
    }

    /// <summary>Gives a combination one use in a design, "" for none. ETABS keeps one number for each design, so a combination is picked for strength or for deflection, not both.</summary>
    public static void SetUse(LoadCombo c, string word, string use)
    {
        var at = c.Lines.FindIndex(l => E2kText.Value(l, "DESIGN") is { } d && E2kText.Unquote(d) == word);
        if (at >= 0) c.Lines.RemoveAt(at);
        // After the type, before the cases, as ETABS writes them, in the order of the designs.
        if (use.Length == 0) return;
        int Place(List<string> l) => E2kText.Value(l, "DESIGN") is { } d ? Array.FindIndex(Combinations, k => k.Word == E2kText.Unquote(d)) : -1;
        var mine = Array.FindIndex(Combinations, k => k.Word == word);
        var last = c.Lines.FindLastIndex(l => E2kText.Value(l, "TYPE") is not null || Place(l) is >= 0 and var p && p < mine);
        c.Lines.Insert(last + 1, ["DESIGN", E2kText.Quote(word), "COMBOTYPE", E2kText.Quote(use)]);
    }

    static List<List<string>> GroupLines(StructuralModel m) => [.. m.Passthrough.Where(s => s.Heading == GroupDefs.Heading).SelectMany(s => s.Lines).Select(E2kText.Tokenize).Where(t => t.Count >= 2 && t[0] == "GROUP")];

    static List<string> GroupNames(StructuralModel m) => [.. GroupLines(m).Select(t => E2kText.Unquote(t[1])).Distinct().Where(n => !n.Equals("All", StringComparison.OrdinalIgnoreCase))];

    public static bool HasGroup(StructuralModel m, string name) => GroupNames(m).Contains(name);

    static bool InDesign(StructuralModel m, string group, string field) => StructureExtras.Get(m, StructureExtras.GroupTable, group).TryGetValue(field, out var said) && said.Length > 0
        ? said.Equals("Yes", StringComparison.OrdinalIgnoreCase) : GroupLines(m).Exists(t => t.Count == 3 && E2kText.Unquote(t[1]) == group && t[2] == field.ToUpperInvariant() + "DESIGN");

    static void SetProcedure(StructuralModel m, string frame, string name)
    {
        var a = m.LineAssigns.Find(x => FrameName(x) == frame) ?? throw new ArgumentException($"There is no frame {frame}.");
        if (name.Length == 0 || name.Equals("Program Determined", StringComparison.OrdinalIgnoreCase)) { PropertyDefs.Put(a.Extra, ProcedureWord, null); return; }
        var p = Array.Find(Procedures, x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (p.Name is null) throw new ArgumentException($"There is no design procedure '{name}'. The procedures: Program Determined, {string.Join(", ", Procedures.Select(x => x.Name))}.");
        // A steel section has no concrete design and a concrete one no steel design, in the program too.
        if (SectionMaterialType(m, a.Section) is { } type && p.Number != 7 && (type.Equals("Concrete", StringComparison.OrdinalIgnoreCase) ? p.Number != 2 : type.Equals("Steel", StringComparison.OrdinalIgnoreCase) && p.Number == 2))
            throw new ArgumentException($"Frame {frame} has the {type.ToLowerInvariant()} section {a.Section}, which {p.Name} does not design.");
        PropertyDefs.Put(a.Extra, ProcedureWord, E2kText.Quote(p.Word));
    }

    /// <summary>The type of a frame section's material, or null where it is not told (an auto select list, a section of several materials).</summary>
    static string? SectionMaterialType(StructuralModel m, string? section) =>
        m.FrameSections.Find(s => s.Name == section)?.Material is { Length: > 0 } name ? m.Materials.Find(x => x.Name == name)?.Type : null;

    static IEnumerable<List<string>> PierLines(StructuralModel m) => m.Passthrough.Where(s => s.Heading.Trim() == PierSections).SelectMany(s => s.Lines).Select(E2kText.Tokenize).Where(t => t.Count >= 2 && t[0] == "PIERSECTION");

    /// <summary>A pier section's base material and, on the lines after it, the lines of its drawn shape without SDSECTION and its name;
    /// a value of one line leaves the shape as it is, and an empty one deletes the section.</summary>
    static void SetPierSection(StructuralModel m, string name, string value)
    {
        var lines = value.Split('\n', StringSplitOptions.TrimEntries);
        var material = lines[0];
        if (lines.Length > 1 && material.Length > 0)
        {
            if (m.FrameSections.Exists(f => f.Name == name) && SectionDesigner.Has(m, name)) throw new ArgumentException($"A frame section drawn in the Section Designer is named {name} already.");
            var why = "";
            var drawn = lines.Skip(1).Where(l => l.Length > 0).Select(E2kText.Tokenize).ToList();
            if (drawn.Count > 0 && (E2kText.Unquote(E2kText.Value(drawn[0], "TYPE") ?? "") != "PIER" || ProgramFiles.SdShapes.Read(PierShapes(drawn), out why) is null)) throw new ArgumentException($"The drawing of pier section {name} is not written: {(why.Length > 0 ? why : "it is no pier section")}.");
            SectionDesigner.Set(m, name, drawn);
        }
        var s = m.Passthrough.Find(x => x.Heading.Trim() == PierSections);
        var at = s?.Lines.FindIndex(l => E2kText.Tokenize(l) is { Count: >= 2 } t && t[0] == "PIERSECTION" && E2kText.Unquote(t[1]) == name) ?? -1;
        if (material.Length == 0)
        {
            if (at < 0) return;
            foreach (var (_, rows) in (m.DefinitionTables ?? []).Where(t => t.Key.StartsWith("Shear Wall Pier", StringComparison.OrdinalIgnoreCase)))
                if (rows.Find(r => r.GetValueOrDefault("PierSecBot") == name || r.GetValueOrDefault("PierSecTop") == name) is { } used)
                    throw new ArgumentException($"The pier section {name} is used by pier {used.GetValueOrDefault("Pier")} at {used.GetValueOrDefault("Story")}, so it was not deleted.");
            s!.Lines.RemoveAt(at);
            if (s.Lines.Count == 0) m.Passthrough.Remove(s);
            // Its drawn shape goes with it.
            SectionDesigner.Set(m, name, []);
            return;
        }
        if (m.Materials.Find(x => x.Name == material) is not { } mat) throw new ArgumentException($"There is no material '{material}'.");
        if (!mat.Type.Equals("Concrete", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException($"A general pier section's base material is a concrete, and {material} is not.");
        if (s is null) m.Passthrough.Add(s = new RawSection { Heading = PierSections, After = "FRAME SECTIONS" });
        var line = $"  PIERSECTION {E2kText.Quote(name)}  BASEMATERIAL {E2kText.Quote(material)}";
        if (at >= 0) s.Lines[at] = line; else s.Lines.Add(line);
    }

    /// <summary>The shapes of a pier section's lines, with the bars' material said twice where ETABS names it alone (a section started from a
    /// wall pier, CW2 of 2026-12-31), so that they read as any drawn section's.</summary>
    internal static List<List<string>> PierShapes(IReadOnlyList<List<string>> lines) => [.. lines.Skip(1).Select(l =>
        E2kText.Value(l, "SHAPETYPE") == "POLYGON" && E2kText.Value(l, "REBARMATERIAL") is null && lines.Any(x => x.Count > 2 && x[1] == l[1] && x[2] == "EDGE") && E2kText.Value(l, "MATERIAL") is { } bars ? [.. l, "REBARMATERIAL", E2kText.Quote(bars)] : l)];

    /// <summary>Takes out of a text file for ETABS the words no .e2k of ETABS's shows (a wrong one stops its import with a box), and names them.</summary>
    public static List<List<string>> ForText(LoadCombo c, List<string>? leftOut) => leftOut is null ? c.Lines : [.. c.Lines.Where(l =>
    {
        var no = E2kText.Value(l, "DESIGN") is { } d && E2kText.Unquote(d) is var word && (word == "Steel Joist" || E2kText.Unquote(E2kText.Value(l, "COMBOTYPE") ?? "") == "Construction");
        if (no) leftOut.Add($"{c.Name} (picked for {E2kText.Unquote(E2kText.Value(l, "DESIGN")!)} design)");
        return !no;
    })];

    /// <summary>The same for a frame's procedure; the frame's lines as they go into the text.</summary>
    public static List<List<string>> ForText(LineAssign a, List<string>? leftOut)
    {
        if (leftOut is null || PropertyDefs.Value(a.Extra, ProcedureWord) is not { } word || Array.Exists(Procedures, p => p.InText && p.Word == E2kText.Unquote(word))) return a.Extra;
        leftOut.Add($"{FrameName(a)} (design procedure {E2kText.Unquote(word)})");
        List<List<string>> lines = [.. a.Extra.Select(l => new List<string>(l))];
        PropertyDefs.Put(lines, ProcedureWord, null);
        return lines;
    }
}
