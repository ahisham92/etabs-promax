using CsiProMax.E2k;

namespace CsiProMax.Model;

/// <summary>
/// What the Design menu's own commands pick (every-button sweep 2026-12-30: the forms said they had set these and the
/// save lost them without a word):
/// - Select Design Combinations: a combination's lines COMBO "x" DESIGN "Concrete" COMBOTYPE "Strength", as ETABS's .e2k has
///   them; SAP2000's SteelDesign, ConcDesign, AlumDesign and ColdDesign of its Combination Definitions.
/// - Select Design Groups: the group's row (Define > Groups), ETABS's Steel, Concrete and Composite, SAP2000's SelDes fields.
/// - Overwrite Frame Design Procedure: a row on the frame, by the number the file keeps for it.
/// </summary>
public static class DesignSelections
{
    static bool Sap(StructuralModel m) => m.Target == ProgramOptions.Sap2000;

    /// <summary>Each design with its word on a combination's DESIGN line, its place among the nine of ETABS's combination
    /// record (composite, connection, concrete, wall and slab from ETABS's own files; steel, joist and composite column
    /// inferred), SAP2000's combination field and the group field of ETABS and of SAP2000.</summary>
    public sealed record Kind(string Key, string Word, int Place, string SapCombo, string Group, string SapGroup);

    public static readonly Kind[] Kinds =
    [
        new("steel", "Steel", 1, "SteelDesign", "Steel", "SelDesSteel"), new("concrete", "Concrete", 6, "ConcDesign", "Concrete", ""),
        new("composite", "Composite", 2, "", "Composite", ""), new("composite_column", "Composite Column", 4, "", "", ""), new("joist", "Steel Joist", 3, "", "", ""),
        new("shear_wall", "Wall", 7, "", "", ""), new("slab", "Slab", 8, "", "", ""), new("connection", "Connection", 5, "", "", ""),
        new("aluminum", "Aluminum", -1, "AlumDesign", "", "SelDesAlum"), new("cold_formed", "Cold Formed", -1, "ColdDesign", "", "SelDesCold"),
    ];

    public static Kind Of(string key) => Array.Find(Kinds, k => k.Key == key) ?? throw new ArgumentException($"There is no design '{key}'. The designs: {string.Join(", ", Kinds.Select(k => k.Key))}.");

    /// <summary>The two lists of a design's Select Design Combinations.</summary>
    public static string[] Types(StructuralModel m, Kind k) => Sap(m) && k.Key == "concrete" ? ["Strength", "Crack Width"] : k.Key is "concrete" or "shear_wall" or "slab" or "connection" ? ["Strength"] : ["Strength", "Deflection"];

    static bool Is(List<string> line, Kind k) => E2kText.Value(line, "DESIGN") is { } d && E2kText.Unquote(d).Equals(k.Word, StringComparison.OrdinalIgnoreCase);

    /// <summary>SAP2000's own row of a combination, when the model has it from its file: it says the design use.</summary>
    static Dictionary<string, string>? SapCombo(StructuralModel m, LoadCombo c) => Sap(m) ? m.DefinitionTables?.GetValueOrDefault("Combination Definitions")?.Find(r => r.GetValueOrDefault("ComboName") == c.Name) : null;

    /// <summary>The list a combination is in for a design ("Strength", "Deflection", "Crack Width"), or "".</summary>
    public static string TypeOf(StructuralModel m, LoadCombo c, Kind k) => SapCombo(m, c) is { } row && k.SapCombo.Length > 0 ? row.GetValueOrDefault(k.SapCombo) is { Length: > 0 } list and not "None" ? list : ""
        : c.Lines.Find(l => Is(l, k)) is { } line ? E2kText.Unquote(E2kText.Value(line, "COMBOTYPE") ?? "Strength") : "";

    static void SetType(StructuralModel m, LoadCombo c, Kind k, string type)
    {
        if (SapCombo(m, c) is { } row && k.SapCombo.Length > 0) { row[k.SapCombo] = type.Length > 0 ? type : "None"; return; }
        c.Lines.RemoveAll(l => Is(l, k));
        // After the TYPE line, before the cases, as ETABS writes them.
        if (type.Length > 0) c.Lines.Insert(Math.Min(1, c.Lines.Count), ["DESIGN", E2kText.Quote(k.Word), "COMBOTYPE", E2kText.Quote(type)]);
    }

    /// <summary>Select Design Combinations' OK: exactly these combinations are the design's, by list.</summary>
    public static void SetCombinations(StructuralModel m, Kind k, IReadOnlyDictionary<string, IReadOnlyList<string>> chosen)
    {
        var types = Types(m, k);
        foreach (var (type, names) in chosen)
        {
            if (!types.Contains(type)) throw new ArgumentException($"{k.Word} design has no '{type}' combinations; its lists: {string.Join(", ", types)}.");
            foreach (var n in names) if (m.Combos.All(c => c.Name != n)) throw new ArgumentException($"There is no combination named '{n}'.");
        }
        // One in both lists: ETABS and SAP2000 keep one word a combination and design, so the first list has it.
        foreach (var c in m.Combos)
        {
            var type = types.FirstOrDefault(t => chosen.GetValueOrDefault(t)?.Contains(c.Name) == true) ?? "";
            if (TypeOf(m, c, k) != type) SetType(m, c, k, type);
        }
    }

    static string GroupField(StructuralModel m, Kind k) => Sap(m) ? k.SapGroup : k.Group;

    /// <summary>True when the program has design groups for this design.</summary>
    public static bool HasGroups(StructuralModel m, Kind k) => m.Target != ProgramOptions.Safe && GroupField(m, k).Length > 0;

    /// <summary>Whether a group is picked for a design: its row when it says so, else the .e2k's word on it.</summary>
    static bool GroupPicked(StructuralModel m, Kind k, string group)
    {
        var field = GroupField(m, k);
        var row = StructureExtras.Get(m, StructureExtras.GroupTable, group);
        if (row.ContainsKey(field)) return StructureExtras.Yes(row, field, false);
        var word = k.Key switch { "steel" => "STEELDESIGN", "concrete" => "CONCRETEDESIGN", "composite" => "COMPOSITEDESIGN", _ => "" };
        return !Sap(m) && word.Length > 0 && m.Passthrough.Where(s => s.Heading == GroupDefs.Heading).SelectMany(s => s.Lines).Select(E2kText.Tokenize).Any(t => t.Count == 3 && t[0] == "GROUP" && E2kText.Unquote(t[1]) == group && t[2] == word);
    }

    public static List<string> Groups(StructuralModel m, Kind k) => [.. AllGroups(m).Where(g => GroupPicked(m, k, g))];

    /// <summary>The model's groups, with ETABS's own All first; SAP2000 refuses any change to its ALL (v103).</summary>
    static List<string> AllGroups(StructuralModel m) => [.. GroupDefs.Groups(m).Select(g => g.Name).Where(g => !g.Equals("All", StringComparison.OrdinalIgnoreCase)).Prepend(Sap(m) ? "" : "All").Where(g => g.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];

    public static void SetGroups(StructuralModel m, Kind k, IReadOnlyList<string> chosen)
    {
        if (!HasGroups(m, k)) throw new ArgumentException($"{StructuralModel.TargetName(m.Target)} has no design groups for {k.Word.ToLowerInvariant()} design.");
        var all = AllGroups(m);
        foreach (var n in chosen) if (!all.Contains(n)) throw new ArgumentException($"There is no group named '{n}'.");
        var field = GroupField(m, k);
        foreach (var g in all)
            if (GroupPicked(m, k, g) != chosen.Contains(g))
            {
                m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
                if (!m.DefinitionTables.TryGetValue(StructureExtras.GroupTable, out var rows)) m.DefinitionTables[StructureExtras.GroupTable] = rows = [];
                if (rows.Find(r => r.GetValueOrDefault("Name") == g) is not { } row) rows.Add(row = new(StringComparer.OrdinalIgnoreCase) { ["Name"] = g });
                row[field] = chosen.Contains(g) ? "Yes" : "No";
            }
    }

    /// <summary>The program's own tables of bracing points and lengths along a frame, and of a composite beam's extra stud
    /// sections: several rows a frame, by the program's own fields. No save shows where its file keeps them, so the .EDB has them as
    /// lines of its Comments and Log (DesignKept) and the .SDB in the Engine's file beside it (SapKept); Run puts them in.</summary>
    public static readonly (string Design, string Title, string Point, string Uniform)[] EtabsBracing =
    [
        ("steel", "Lateral Bracing", "Steel Frame Lateral Bracing - Point", "Steel Frame Lateral Bracing - Uniform"),
        ("composite", "Construction Bracing", "Composite Beam Construction Bracing - Point", "Composite Beam Construction Bracing - Uniform"),
        ("composite", "Strength Bracing", "Composite Beam Strength Bracing - Point", "Composite Beam Strength Bracing - Uniform"),
    ];
    public const string AddedStuds = "Composite Beam Additional Sections With Studs", SapBracingPoint = "Frame Design Bracing - Point", SapBracingUniform = "Frame Design Bracing - Uniform",
        SapDisplacementTargets = "Steel Frame Design Lateral Displacement Targets", SapPeriodTargets = "Steel Frame Design Time Period Targets";

    static readonly (string, string)[] PointFields = [("Type", "Bracing Type"), ("DistType", "Distance Type"), ("RelDist", "Rel Distance"), ("AbsDist", "Abs Distance")],
        LengthFields = [("DistType", "Distance Type"), ("RelDistS", "Rel Dist Start"), ("RelDistE", "Rel Dist End"), ("AbsDistS", "Abs Dist Start"), ("AbsDistE", "Abs Dist End")];

    /// <summary>ETABS's tables of the above with their fields, for AssignTables.</summary>
    internal static IEnumerable<(string Table, (string, string)[] Fields)> AlongFrame =>
        [.. EtabsBracing.SelectMany(b => new[] { (b.Point, PointFields), (b.Uniform, LengthFields.Prepend(("Type", "Bracing Type")).ToArray()) }), (AddedStuds, [.. LengthFields, ("NumStuds", "Number of Studs")])];

    /// <summary>True for a table that is kept whole, row by row, because the program's own file has no known place for it.</summary>
    public static bool IsAlongFrame(string table) => table.Equals(AddedStuds, StringComparison.OrdinalIgnoreCase) || Array.Exists(EtabsBracing, b => table.Equals(b.Point, StringComparison.OrdinalIgnoreCase) || table.Equals(b.Uniform, StringComparison.OrdinalIgnoreCase));

    /// <summary>Refuses a bracing or stud row whose distances are not a place along the frame.</summary>
    public static void CheckAlong(IReadOnlyList<Dictionary<string, string>> rows, string what)
    {
        foreach (var r in rows)
        {
            var absolute = (r.GetValueOrDefault("DistType") ?? "").StartsWith("Abs", StringComparison.OrdinalIgnoreCase);
            var ends = r.Where(f => f.Key.StartsWith(absolute ? "AbsDist" : "RelDist", StringComparison.Ordinal)).Select(f => E2kText.TryNumber(f.Value, out var n) ? n : double.NaN).ToList();
            if (ends.Count == 0 || ends.Exists(n => double.IsNaN(n) || n < 0 || !absolute && n > 1)) throw new ArgumentException($"{what}: a {(absolute ? "distance is a number, 0 or more" : "relative distance is from 0 to 1")}.");
            if (ends.Count == 2 && !(ends[1] > ends[0])) throw new ArgumentException($"{what}: the end is beyond the start.");
            if (r.TryGetValue("NumStuds", out var studs) && (!E2kText.TryNumber(studs, out var count) || count < 0 || count != Math.Floor(count))) throw new ArgumentException($"{what}: the number of studs is a whole number.");
        }
    }

    /// <summary>SAP2000's tables kept whole, each with the field that names its row's object.</summary>
    public static readonly IReadOnlyDictionary<string, string> SapWhole = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        { [SapBracingPoint] = "Frame", [SapBracingUniform] = "Frame", [SapDisplacementTargets] = "StaticCase", [SapPeriodTargets] = "ModalCase" };

    /// <summary>SAP2000's Set Displacement Targets and Set Time Period Targets: the rows as SAP2000's own table has them.</summary>
    public static List<Dictionary<string, string>> SapTargets(StructuralModel m, bool period) => m.Kept?.GetValueOrDefault("sap2000|" + (period ? SapPeriodTargets : SapDisplacementTargets).ToUpperInvariant()) ?? [];

    public static void SetSapTargets(StructuralModel m, bool period, List<Dictionary<string, string>> rows)
    {
        foreach (var r in rows)
        {
            var name = r.GetValueOrDefault(period ? "ModalCase" : "StaticCase") ?? "";
            if (m.LoadCases.All(c => c.Name != name)) throw new ArgumentException($"There is no load case named '{name}'.");
            if (!period && m.Points.All(p => p.Name != (r.GetValueOrDefault("PointObj") ?? ""))) throw new ArgumentException($"There is no joint named '{r.GetValueOrDefault("PointObj")}'.");
            foreach (var f in period ? new[] { "ModeNum", "Period" } : ["MaxDispl"])
                if (!E2kText.TryNumber(r.GetValueOrDefault(f) ?? "", out var n) || n <= 0) throw new ArgumentException($"A target's {(f == "ModeNum" ? "mode number" : f == "Period" ? "period" : "displacement")} is a number more than 0.");
        }
        m.Kept ??= new(StringComparer.OrdinalIgnoreCase);
        var key = "sap2000|" + (period ? SapPeriodTargets : SapDisplacementTargets).ToUpperInvariant();
        if (rows.Count == 0) m.Kept.Remove(key); else m.Kept[key] = rows;
    }

    /// <summary>A frame's design procedure of the user's, kept as a row on it.</summary>
    public const string ProcedureTable = "Frame Assignments - Design Procedure";

    /// <summary>ETABS's procedures and the number its frame record keeps for each: 1, 2, 3 and 13 from its files, 4 and 7 its API's own numbers.</summary>
    public static readonly (string Name, int Number)[] EtabsProcedures = [("Steel Frame Design", 1), ("Concrete Frame Design", 2), ("Composite Beam Design", 3), ("Composite Column Design", 13), ("Steel Joist Design", 4), ("No Design", 7)];

    public static string[] Procedures(StructuralModel m) => Sap(m) ? ["Program Determined", "No Design"] : ["Program Determined", .. EtabsProcedures.Select(p => p.Name)];

    static Dictionary<string, string>? SapRow(StructuralModel m, LineAssign a) =>
        m.Kept?.GetValueOrDefault("sap2000|FRAME DESIGN PROCEDURES")?.Find(r => r.GetValueOrDefault("Frame") == a.Label);

    public static string ProcedureOf(StructuralModel m, LineAssign a) => Sap(m)
        ? SapRow(m, a)?.GetValueOrDefault("DesignProc") == "No Design" ? "No Design" : "Program Determined"
        : AssignTables.Row(a, ProcedureTable).GetValueOrDefault("DesignProc") is { Length: > 0 } own ? own : "Program Determined";

    public static void SetProcedure(StructuralModel m, LineAssign a, string procedure)
    {
        if (Array.Find(Procedures(m), p => p.Equals(procedure, StringComparison.OrdinalIgnoreCase)) is not { } name)
            throw new ArgumentException($"There is no design procedure '{procedure}'. The procedures: {string.Join(", ", Procedures(m))}.");
        if (Sap(m))
        {
            if (SapRow(m, a) is { } row) row["DesignProc"] = name == "No Design" ? name : "From Material";
            else if (name == "No Design")
            {
                m.Kept ??= new(StringComparer.OrdinalIgnoreCase);
                if (!m.Kept.TryGetValue("sap2000|FRAME DESIGN PROCEDURES", out var rows)) m.Kept["sap2000|FRAME DESIGN PROCEDURES"] = rows = [];
                rows.Add(new() { ["Frame"] = a.Label, ["DesignProc"] = name });
            }
            return;
        }
        AssignTables.Set(a, new Dictionary<string, List<Dictionary<string, string>>> { [ProcedureTable] = name == "Program Determined" ? [] : [new() { ["DesignProc"] = name }] });
    }
}
