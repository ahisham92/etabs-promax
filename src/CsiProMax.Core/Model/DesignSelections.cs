using CsiProMax.E2k;

namespace CsiProMax.Model;

/// <summary>
/// What the Design menu's own commands pick (every-button sweep 2026-12-30: the forms said they had set these and the
/// save lost them without a word):
/// - Select Design Combinations: a combination's lines COMBO "x" DESIGN "Concrete" COMBOTYPE "Strength", as ETABS's .e2k has
///   them; SAP2000's SteelDesign, ConcDesign, AlumDesign and ColdDesign of its Combination Definitions.
/// - Select Design Groups: the group's row (Define > Groups), ETABS's Steel, Concrete and Composite, SAP2000's SelDes fields.
/// - Overwrite Frame Design Procedure: the frame's own word (DesignChoices).
/// </summary>
public static class DesignSelections
{
    static bool Sap(StructuralModel m) => m.Target == ProgramOptions.Sap2000;

    /// <summary>Each design with its word on a combination's DESIGN line, its place among the nine of ETABS's combination
    /// record (as DesignChoices has them), SAP2000's combination field and the group field of ETABS and of SAP2000.</summary>
    public sealed record Kind(string Key, string Word, int Place, string SapCombo, string Group, string SapGroup);

    public static readonly Kind[] Kinds =
    [
        new("steel", "Steel", 1, "SteelDesign", "Steel", "SelDesSteel"), new("concrete", "Concrete", 6, "ConcDesign", "Concrete", ""),
        new("composite", "Composite", 2, "", "Composite", ""), new("composite_column", "Composite Column", 3, "", "", ""), new("joist", "Joist", 4, "", "", ""),
        new("shear_wall", "Wall", 7, "", "", ""), new("slab", "Slab", 8, "", "", ""), new("connection", "Connection", 5, "", "", ""),
        new("aluminum", "Aluminum", -1, "AlumDesign", "", "SelDesAlum"), new("cold_formed", "Cold Formed", -1, "ColdDesign", "", "SelDesCold"),
    ];

    public static Kind Of(string key) => Array.Find(Kinds, k => k.Key == key) ?? throw new ArgumentException($"There is no design '{key}'. The designs: {string.Join(", ", Kinds.Select(k => k.Key))}.");

    /// <summary>The two lists of a design's Select Design Combinations.</summary>
    public static string[] Types(StructuralModel m, Kind k) => Sap(m) && k.Key == "concrete" ? ["Strength", "Crack Width"] : k.Key is "concrete" or "shear_wall" or "slab" or "connection" ? ["Strength"] : k.Key == "composite" ? ["Strength", "Deflection", "Construction"] : ["Strength", "Deflection"];

    static bool Is(List<string> line, Kind k) => E2kText.Value(line, "DESIGN") is { } d && E2kText.Unquote(d).Equals(k.Word, StringComparison.OrdinalIgnoreCase);

    /// <summary>SAP2000's own row of a combination, when the model has it from its file: it says the design use.</summary>
    static Dictionary<string, string>? SapCombo(StructuralModel m, LoadCombo c) => Sap(m) ? m.DefinitionTables?.GetValueOrDefault("Combination Definitions")?.Find(r => r.GetValueOrDefault("ComboName") == c.Name) : null;

    /// <summary>What SAP2000's own row of a combination says in a field, or "".</summary>
    public static string SapSaid(StructuralModel m, LoadCombo c, string field) => SapCombo(m, c)?.GetValueOrDefault(field) ?? "";

    /// <summary>A combination's notes and whether the program made it (AutoDesign), in SAP2000's own row of it. A new row takes over the design uses the lines had.</summary>
    public static void SapSay(StructuralModel m, LoadCombo c, string? notes, bool auto)
    {
        if (SapCombo(m, c) is not { } row)
        {
            if (string.IsNullOrEmpty(notes) && !auto) return;
            var uses = Kinds.Where(k => k.SapCombo.Length > 0).Select(k => (k.SapCombo, Type: TypeOf(m, c, k))).ToList();
            row = new() { ["ComboName"] = c.Name };
            foreach (var (field, type) in uses) row[field] = type.Length > 0 ? type : "None";
            m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
            if (!m.DefinitionTables.TryGetValue("Combination Definitions", out var rows)) m.DefinitionTables["Combination Definitions"] = rows = [];
            rows.Add(row);
        }
        if (notes is { Length: > 0 }) row["Notes"] = notes; else if (notes is not null) row.Remove("Notes");
        if (auto) row["AutoDesign"] = "Yes";
    }

    /// <summary>The list a combination is in for a design ("Strength", "Deflection", "Crack Width"), or "".</summary>
    public static string TypeOf(StructuralModel m, LoadCombo c, Kind k) => SapCombo(m, c) is { } row && k.SapCombo.Length > 0 ? row.GetValueOrDefault(k.SapCombo) is { Length: > 0 } list and not "None" ? list : ""
        : c.Lines.Find(l => Is(l, k)) is { } line ? E2kText.Unquote(E2kText.Value(line, "COMBOTYPE") ?? "Strength") : "";

    /// <summary>Whether a combination is in one list of a design; ETABS can have it in several.</summary>
    public static bool InList(StructuralModel m, LoadCombo c, Kind k, string type) => m.Target == ProgramOptions.Etabs ? DesignChoices.UsesOf(c, k.Word).Contains(type) : TypeOf(m, c, k) == type;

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
        // ETABS keeps a combination in each list it is picked for (2026-12-31).
        if (m.Target == ProgramOptions.Etabs)
        {
            foreach (var c in m.Combos)
                foreach (var t in types)
                    if (chosen.GetValueOrDefault(t)?.Contains(c.Name) == true is var on && on != DesignChoices.UsesOf(c, k.Word).Contains(t)) DesignChoices.PutUse(c, k.Word, t, on);
            return;
        }
        // One in both lists: SAP2000 keeps one word a combination and design, so the first list has it.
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
    /// sections: several rows a frame, by the program's own fields. The .EDB has them in the frame's own records (EdbBracing), as ETABS
    /// saved them on 2026-12-31; the .SDB too (SapBracing).</summary>
    public static readonly (string Design, string Title, string Point, string Uniform)[] EtabsBracing =
    [
        ("steel", "Lateral Bracing", "Steel Frame Lateral Bracing - Point", "Steel Frame Lateral Bracing - Uniform"),
        ("composite", "Construction Bracing", "Composite Beam Construction Bracing - Point", "Composite Beam Construction Bracing - Uniform"),
        ("composite", "Strength Bracing", "Composite Beam Strength Bracing - Point", "Composite Beam Strength Bracing - Uniform"),
    ];
    public const string AddedStuds = "Composite Beam Additional Sections With Studs", SapBracingPoint = "Frame Design Bracing - Point", SapBracingUniform = "Frame Design Bracing - Uniform",
        SapDisplacementTargets = "Steel Frame Design Lateral Displacement Targets", SapPeriodTargets = "Steel Frame Design Time Period Targets";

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

    /// <summary>A frame's rows of a bracing or stud table: on the frame in ETABS, in SAP2000's own table of all frames there (its file has
    /// no known place for it, so SapKept keeps the table beside the .SDB and the Run puts it in).</summary>
    public static IReadOnlyList<IReadOnlyDictionary<string, string>> Along(StructuralModel m, LineAssign a, string table) => !Sap(m) ? AssignTables.Rows(a, table)
        : [.. (m.DefinitionTables?.GetValueOrDefault(table) ?? []).Where(r => Names(r, a)).Select(r => r.Where(f => f.Key != "Frame" && f.Value.Length > 0).ToDictionary())];

    /// <summary>The fields of such a table, without the frame's.</summary>
    public static string[] AlongFields(StructuralModel m, string table) => Sap(m) ? [.. DefineTables.SapHinges[table].Where(f => f != "Frame")] : [.. AssignTables.Tables[table].Fields.Select(f => f.Key)];

    /// <summary>SAP2000's own word for a distance's kind along a frame: its bracing tables took RelDist and gave it back (SAP2000 26.3, 2026-12-30).</summary>
    public static string SapDistance(string word) => word.StartsWith("Rel", StringComparison.OrdinalIgnoreCase) ? "RelDist" : word.StartsWith("Abs", StringComparison.OrdinalIgnoreCase) ? "AbsDist" : word;

    public static void SetAlong(StructuralModel m, LineAssign a, string table, IEnumerable<Dictionary<string, string>> rows)
    {
        if (!Sap(m)) { AssignTables.Set(a, new Dictionary<string, List<Dictionary<string, string>>> { [table] = [.. rows.Select(r => new Dictionary<string, string>(r))] }); return; }
        var frame = FileName(m, a);
        SetTable(m, table, r => Names(r, a), rows.Select(r => new Dictionary<string, string>(r.Select(f => f.Key == "DistType" ? KeyValuePair.Create(f.Key, SapDistance(f.Value)) : f).Prepend(KeyValuePair.Create("Frame", frame)), StringComparer.OrdinalIgnoreCase)));
    }

    static void SetTable(StructuralModel m, string table, Predicate<Dictionary<string, string>> old, IEnumerable<Dictionary<string, string>> rows)
    {
        m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
        var all = m.DefinitionTables.GetValueOrDefault(table) ?? [];
        all.RemoveAll(old); all.AddRange(rows);
        if (all.Count == 0) m.DefinitionTables.Remove(table); else m.DefinitionTables[table] = all;
    }

    /// <summary>SAP2000's Set Displacement Targets and Set Time Period Targets: the rows as SAP2000's own table has them.</summary>
    public static List<Dictionary<string, string>> SapTargets(StructuralModel m, bool period) => m.DefinitionTables?.GetValueOrDefault(period ? SapPeriodTargets : SapDisplacementTargets) ?? [];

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
        SetTable(m, period ? SapPeriodTargets : SapDisplacementTargets, _ => true, rows);
    }

    public static string[] Procedures(StructuralModel m) => Sap(m) ? ["Program Determined", "No Design"] : ["Program Determined", .. DesignChoices.Procedures.Select(p => p.Name)];

    /// <summary>The name of a frame in the SAP2000 file: its label where the file has it so, its label and level (B1_Story1) in a file the Engine made. A row for "B1"
    /// named no frame there, and No Design was lost at the save without a message (form test, 2027-01-02).</summary>
    static string FileName(StructuralModel m, LineAssign a) => Procedures(m, a.Label) is not null && Procedures(m, S2k.S2kWriter.Name(a.Label, a.Story)) is null ? a.Label : S2k.S2kWriter.Name(a.Label, a.Story);

    static bool Names(Dictionary<string, string> row, LineAssign a) => row.GetValueOrDefault("Frame") is { } f && (f == a.Label || f == S2k.S2kWriter.Name(a.Label, a.Story));

    static Dictionary<string, string>? Procedures(StructuralModel m, string frame) => m.Kept?.GetValueOrDefault("sap2000|FRAME DESIGN PROCEDURES")?.Find(r => r.GetValueOrDefault("Frame") == frame);

    static Dictionary<string, string>? SapRow(StructuralModel m, LineAssign a) => Procedures(m, FileName(m, a));

    public static string ProcedureOf(StructuralModel m, LineAssign a) => Sap(m)
        ? SapRow(m, a)?.GetValueOrDefault("DesignProc") == "No Design" ? "No Design" : "Program Determined"
        : PropertyDefs.Value(a.Extra, DesignChoices.ProcedureWord) is { } word ? Array.Find(DesignChoices.Procedures, p => p.Word == E2kText.Unquote(word)).Name ?? E2kText.Unquote(word) : "Program Determined";

    public static void SetProcedure(StructuralModel m, LineAssign a, string procedure)
    {
        if (Array.Find(Procedures(m), p => p.Equals(procedure, StringComparison.OrdinalIgnoreCase)) is not { } name)
            throw new ArgumentException($"There is no design procedure '{procedure}'. The procedures: {string.Join(", ", Procedures(m))}.");
        if (Sap(m))
        {
            if (m.Curves?.Exists(c => c.Kind == "line" && c.Label == a.Label && c.Story == a.Story) == true)
                throw new ArgumentException($"{a.Label}@{a.Story} is a curved frame: {StructuralModel.TargetName(ProgramOptions.Sap2000)} keeps no design procedure for one.");
            if (SapRow(m, a) is { } row) row["DesignProc"] = name == "No Design" ? name : "From Material";
            else if (name == "No Design")
            {
                m.Kept ??= new(StringComparer.OrdinalIgnoreCase);
                if (!m.Kept.TryGetValue("sap2000|FRAME DESIGN PROCEDURES", out var rows)) m.Kept["sap2000|FRAME DESIGN PROCEDURES"] = rows = [];
                rows.Add(new() { ["Frame"] = FileName(m, a), ["DesignProc"] = name });
            }
            return;
        }
        DesignChoices.Set(m, "procedure", DesignChoices.FrameName(a), name);
    }
}
