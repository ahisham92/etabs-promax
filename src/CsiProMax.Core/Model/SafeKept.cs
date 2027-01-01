using System.Text.Json;
using CsiProMax.CsiTables;

namespace CsiProMax.Model;

/// <summary>
/// What SAFE's own forms set that no save, table or picture of SAFE shows a place for (Ahmed 2026-12-23: build the forms
/// from the best evidence, without waiting for saves, and say what is not proven). Each form's values are rows of a table
/// under <see cref="Prefix"/>, by the SAFE or ETABS field name nearest to them: SAFE 23.1's own fields first, then ETABS
/// 23.2's of the same option, then CSI's public SAFE Database Documentation. They go into the .f2k over the rows the writer
/// makes. Those whose place in SAFE's own .FDB is found from the nearest evidence are written there
/// (<see cref="CsiProMax.ProgramFiles.EdbSafeValues"/>); the rest stay with the Engine, in a small file beside the .FDB
/// (<see cref="FileFor"/>), and every save says so by name. docs/NOT-PROVEN.md lists both.
/// </summary>
public static class SafeKept
{
    public const string Prefix = "SAFE not proven | ";
    public const string BeamOverwrites = "Concrete Slab Design Overwrites - Beam Based", CrackedCase = "Load Case Definitions - Nonlinear Static",
        Slabs = "Slab Property Definitions", Modeling = "Analysis Modeling Options", Sections = "Frame Section Property Definitions - ", LineSprings = "Spring Property Definitions - Line Springs", TendonSections = "Tendon Section Properties", Hyperstatic = "Load Case Definitions - Hyperstatic", CaseMore = "Load Case Data";

    static readonly string[] Drop = ["Column Drop Panel?", "Automatic Drop Panel Column 2-Axis", "Automatic Drop Panel Column 3-Axis", "Column Drop Panel Slab Property",
        "Include Column Capital?", "Column Capital 2-Axis", "Column Capital 3-Axis", "Column Capital Height"];
    static readonly string[] Beam = ["Longitudinal Rebar Material", "Shear Rebar Material", "Flange Dimension Option", "Flange Width", "Slab Depth", "Cover Top", "Cover Bottom"];

    /// <summary>The tables with their fields, the first the item's name.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Tables = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        [Sections + "Concrete Rectangular"] = ["Name", .. Drop], [Sections + "Concrete Circle"] = ["Name", .. Drop],
        [Sections + "Concrete Trapezoid"] = ["Name", .. Drop], [Sections + "General"] = ["Name", .. Drop],
        [Sections + "Concrete Tee"] = ["Name", .. Beam], [Sections + "Concrete L"] = ["Name", .. Beam],
        [Slabs] = ["Name", "Orthotropic?", "Effective Thickness 1", "Effective Thickness 2", "Effective Thickness 12"],
        [BeamOverwrites] = ["Unique Name", "Cover Specification Type", "Cover Top", "Cover Bottom", "LLRF", "Ignore PT?"],
        [CrackedCase] = ["Name", "Cracking Analysis", "Creep and Shrinkage Option", "Age", "Creep Coefficient", "Shrinkage Strain", "Aging Coefficient", "Relative Convergence Tolerance", "Maximum Iterations"],
        [LineSprings] = ["Name", "Nonlinear Option for U2", "Compression Stiffness", "Compression Strength", "Tension Stiffness", "Tension Strength"],
        // The display colour of a tendon section (Tendon Property Data), a field of its record in the .FDB (Ahmed 2026-12-30).
        [TendonSections] = ["Name", "Color"],
        // A hyperstatic case's own three points (Hyperstatic Restraints, Advanced - User Specified Point Objects): no save has them set.
        [Hyperstatic] = ["Name", "Restraint Type", "User Point 1", "User Point 2", "User Point 3"],
        // What Load Case Data sets beside the case itself (Ahmed 2027-01-01: refused at OK until then): the fields with a place in the case's record are
        // written there (EdbCaseMore), the rest stay here. The last three are for each load of a modal case, "UX=95; Dead=90".
        [CaseMore] = ["Name", "Mass Source", ProgramFiles.EdbCaseMore.Geometric, .. ProgramFiles.EdbCaseMore.Fields.Select(f => f.Field), "Design Type", "User Design Type", .. CaseLoads],
        [Modeling] = ["", "Two Dimensional Only", "Rigid Diaphragm At Top", "Ignore Vertical Offsets"],
    };

    /// <summary>A modal case's values for each of its loads: the share of the mass its modes reach for, the static correction and the cycles.</summary>
    public const string Targets = "Target Mass Participation Ratios", Corrections = "Static Corrections", Cycles = "Maximum Cycles";
    static string[] CaseLoads => [Targets, Corrections, Cycles];
    /// <summary>The tables of a .f2k a load case can have its first row in.</summary>
    static readonly string[] CaseTables = ["LOAD CASE DEFINITIONS - LINEAR STATIC", "LOAD CASE DEFINITIONS - NONLINEAR STATIC", "LOAD CASE DEFINITIONS - NONLINEAR STAGED CONSTRUCTION", "MODAL CASE DEFINITIONS - EIGEN",
        "MODAL CASE DEFINITIONS - RITZ", "LOAD CASE DEFINITIONS - HYPERSTATIC"];
    /// <summary>"UX=95; Dead=90" as its pairs.</summary>
    public static List<(string Load, string Value)> ByLoad(string? text) => [.. (text ?? "").Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(p => (At: p.LastIndexOf('='), P: p)).Where(x => x.At > 0).Select(x => (x.P[..x.At].Trim(), x.P[(x.At + 1)..].Trim()))];

    /// <summary>The fields that are lengths, in the model's units.</summary>
    static readonly HashSet<string> Lengths = ["Automatic Drop Panel Column 2-Axis", "Automatic Drop Panel Column 3-Axis", "Column Capital 2-Axis", "Column Capital 3-Axis", "Column Capital Height",
        "Flange Width", "Slab Depth", "Cover Top", "Cover Bottom", "Effective Thickness 1", "Effective Thickness 2", "Effective Thickness 12"];

    public static string? Full(string table) => table.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) && Tables.Keys.FirstOrDefault(k => k.Equals(table[Prefix.Length..].Trim(), StringComparison.OrdinalIgnoreCase)) is { } k ? Prefix + k : null;
    public static bool Has(string table) => Full(table) is not null;
    /// <summary>
    /// Tables of the model itself that go the same way: a point, line or area spring's nonlinear option, notes and colour (its
    /// stiffnesses are written with the spring). They stay in their own table.
    /// </summary>
    static readonly string[] OwnTables = [StructureExtras.SpringTable("point"), StructureExtras.SpringTable("line"), StructureExtras.SpringTable("area")];
    public static bool Own(string table) => OwnTables.Contains(table, StringComparer.OrdinalIgnoreCase);
    /// <summary>
    /// SAFE's Assign > Shell > Rib Locations, whose place in its file no save shows. Its rows stay on the object (Assign.Tables), are
    /// kept beside the .FDB and go into the .f2k (2026-12-24).
    /// </summary>
    public const string RibTable = "Area Assignments - Slab Rib Locations";
    static bool OnObjects(string table) => table.Equals(RibTable, StringComparison.OrdinalIgnoreCase);

    static IEnumerable<(string Table, string Name, Dictionary<string, string> Row)> ObjectRows(StructuralModel m)
    {
        if (m.Target != ProgramOptions.Safe) yield break;
        foreach (var a in m.AreaAssigns)
            if (a.Tables?.GetValueOrDefault(RibTable) is [var row, ..]) yield return (RibTable, a.Label + "@" + a.Story, row);
    }

    /// <summary>A SAFE object's rows without the ones kept here: what a save has to find a place for in the file itself.</summary>
    public static Dictionary<string, List<Dictionary<string, string>>>? WithoutKept(StructuralModel m, Dictionary<string, List<Dictionary<string, string>>>? tables)
    {
        if (m.Target != ProgramOptions.Safe || tables is null || !tables.Keys.Any(OnObjects)) return tables;
        var rest = tables.Where(t => !OnObjects(t.Key)).ToDictionary(t => t.Key, t => t.Value, StringComparer.OrdinalIgnoreCase);
        return rest.Count > 0 ? rest : null;
    }

    static IEnumerable<(string Table, string Name, Dictionary<string, string> Row)> OwnRows(StructuralModel m) => m.Target == ProgramOptions.Safe ? SpringRows(m) : [];

    /// <summary>The rows of the springs the model has, in ETABS as in SAFE.</summary>
    internal static IEnumerable<(string Table, string Name, Dictionary<string, string> Row)> SpringRows(StructuralModel m)
    {
        if (m.DefinitionTables is null) yield break;
        var springs = PropertyDefs.Springs(m);
        foreach (var t in OwnTables)
            foreach (var row in m.DefinitionTables.GetValueOrDefault(t) ?? [])
                if (row.GetValueOrDefault("Name") is { } name && springs.Exists(s => s.Name == name && StructureExtras.SpringTable(s.Kind) == t)) yield return (t, name, row);
    }

    const string SlabPreferences = "Concrete Slab Design Preferences - ";
    static bool IsPreference(string table) => table.StartsWith(SlabPreferences, StringComparison.OrdinalIgnoreCase);

    /// <summary>The items of a slab design preferences form that SAFE's own file has no known place for (EdbModel.Safe20Beside; Ahmed 2026-12-24: nothing left
    /// open). They stay in the form's row, are kept beside the .FDB, and the Engine's Run puts them into SAFE through its own table.</summary>
    public static IReadOnlyList<string> NoPlace(StructuralModel m, string table) => m.Target != ProgramOptions.Safe || !IsPreference(table) ? []
        : ProgramFiles.EdbModel.Safe20Beside(table[SlabPreferences.Length..], int.TryParse(m.ProgramVersion.Split('.')[0], out var v) && v < 22);

    /// <summary>Those items as they are set, a row for each code's form.</summary>
    public static IEnumerable<(string Table, string Name, Dictionary<string, string> Row)> PreferenceRows(StructuralModel m)
    {
        if (m.Target != ProgramOptions.Safe) yield break;
        foreach (var (table, rows) in m.DefinitionTables ?? [])
            if (NoPlace(m, table) is { Count: > 0 } keys && rows is [var all, ..] && all.Where(kv => keys.Contains(kv.Key) && kv.Value.Length > 0).ToDictionary(kv => kv.Key, kv => kv.Value) is { Count: > 0 } row) yield return (table, "", row);
    }

    /// <summary>Every row under its whole table name, the springs' own tables with them.</summary>
    public static IEnumerable<(string Table, string Name, Dictionary<string, string> Row)> All(StructuralModel m) => Of(m).Select(x => (Prefix + x.Table, x.Name, x.Row)).Concat(OwnRows(m)).Concat(ObjectRows(m)).Concat(PreferenceRows(m));

    /// <summary>The rows as the .FDB itself holds them, in its own units; none when there is nothing to compare.</summary>
    static List<ProgramFiles.EdbSafeValues.Row> InFile(StructuralModel m, string fdb)
    {
        if (!File.Exists(fdb) || !All(m).Any()) return [];
        try { return ProgramFiles.EdbSafeValues.Rows(ProgramFiles.ProgramModel.Open(ProgramFiles.ProgramFile.Read(fdb))); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or NotSupportedException or ArgumentException) { return []; }
    }

    /// <summary>What the .FDB does not hold: each row without the values it says too, and without a "No" or "None" that is only the default. Part: the file holds the rest of the row.</summary>
    static List<Kept> Beside(StructuralModel m, string fdb)
    {
        var file = InFile(m, fdb); var left = new List<Kept>();
        foreach (var (table, name, row) in All(m))
        {
            var there = file.Find(r => r.Table == table && r.Name == name);
            var rest = row.Where(kv => kv.Value.Length > 0 && !ProgramFiles.EdbSafeValues.Equal(there?.Values.GetValueOrDefault(kv.Key), kv.Value)
                && !(kv.Value is "No" or "None" && (table == Prefix + Modeling || Own(table))) && !ProgramFiles.EdbSafeValues.Idle(table, row, kv.Key)).ToList();
            // How creep is given says nothing of a short term crack, nor the age of creep that is the user's own value.
            if (there is not null && table == Prefix + CrackedCase && !(row.GetValueOrDefault("Cracking Analysis") == "Cracked (Long Term)" && row.GetValueOrDefault("Creep and Shrinkage Option") == "From Material Properties")) rest.RemoveAll(kv => kv.Key is "Creep and Shrinkage Option" or "Age");
            if (!rest.Exists(kv => kv.Key is not ("Name" or "Unique Name"))) continue;
            left.Add(new(table, name, rest.OrderBy(kv => kv.Key, StringComparer.Ordinal).ToDictionary(kv => kv.Key, kv => kv.Value), there is not null));
        }
        return left;
    }

    static bool IsLength(string field) => Lengths.Contains(field);
    /// <summary>The units of a field, for a model whose units change.</summary>
    public static ModelUnits.Dim DimOf(string field) => IsLength(field) ? ModelUnits.Dim.Len
        : field.EndsWith("ion Stiffness", StringComparison.Ordinal) ? ModelUnits.Dim.Stress : field.EndsWith("ion Strength", StringComparison.Ordinal) ? ModelUnits.Dim.PerLen : ModelUnits.Dim.None;

    /// <summary>Sets an item's row; no row, or one with only empty values, takes it off.</summary>
    public static void Set(StructuralModel m, string table, string name, IReadOnlyList<Dictionary<string, string>> rows)
    {
        var full = Full(table) ?? throw new ArgumentException($"There is no table '{table}'. The tables: {string.Join(", ", Tables.Keys.Select(t => Prefix + t))}.");
        var fields = Tables[full[Prefix.Length..]];
        if (rows.Count > 1) throw new ArgumentException($"'{full}' holds one row for an item, not {rows.Count}.");
        if (fields[0].Length > 0 && string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Give the item's name.");
        var row = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (f, v) in rows.FirstOrDefault() ?? [])
        {
            var field = fields.FirstOrDefault(x => x.Length > 0 && x.Equals(f, StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException($"'{full}' has no field '{f}'. Its fields: {string.Join(", ", fields.Skip(1))}.");
            if (field == fields[0] || string.IsNullOrWhiteSpace(v)) continue;
            if (!DimOf(field).IsNone && !(double.TryParse(v.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var n) && n >= 0)) throw new ArgumentException($"{field} is a number, 0 or more.");
            row[field] = v.Trim();
        }
        m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
        var list = m.DefinitionTables.TryGetValue(full, out var l) ? l : m.DefinitionTables[full] = [];
        list.RemoveAll(r => fields[0].Length == 0 || r.GetValueOrDefault(fields[0]) == name.Trim());
        if (row.Count > 0) { if (fields[0].Length > 0) row[fields[0]] = name.Trim(); list.Add(row); }
        if (list.Count == 0) m.DefinitionTables.Remove(full);
        if (m.DefinitionTables.Count == 0) m.DefinitionTables = null;
        // A case read from the file holds its step limits on its own line too: both say the same, or the save finds two values for one place.
        if (full == Prefix + CaseMore && m.LoadCases.Find(c => c.Name == name.Trim()) is { } lc)
            foreach (var line in lc.Lines)
                foreach (var (word, field, own) in new[] { ("MAXTOTALSTEPS", "Max Total Steps", "200"), ("MAXNULLSTEPS", "Max Null Steps", "50") })
                    if (line.ToList().IndexOf(word) is >= 0 and var at && at + 1 < line.Count) line[at + 1] = row.GetValueOrDefault(field) ?? own;
    }

    /// <summary>
    /// A frame section renamed, given another shape or deleted: what its Drop Panel or Beam Design form set goes with it, to a
    /// shape with the same form, or goes away.
    /// </summary>
    public static void SectionNow(StructuralModel m, string was, string name) =>
        Move(m, t => t.StartsWith(Sections, StringComparison.Ordinal), was, m.FrameSections.Find(s => s.Name == name) is { } now ? Sections + now.Shape : "", name);

    /// <summary>A slab renamed or deleted: its orthotropic thicknesses go with it, and the drop panels made of it follow its name.</summary>
    public static void SlabNow(StructuralModel m, string was, string name)
    {
        Move(m, t => t == Slabs, was, m.ShellSections.Exists(s => s.Name == name) ? Slabs : "", name);
        Renamed(m, was, name, "Column Drop Panel Slab Property");
    }

    /// <summary>A tendon section renamed or deleted: its colour goes with it.</summary>
    public static void TendonSectionNow(StructuralModel m, string was, string name) =>
        Move(m, t => t == TendonSections, was, SlabDefs.TendonSectionList(m).Exists(s => s.Name == name) ? TendonSections : "", name);

    /// <summary>A line spring renamed or deleted: its elasto-plastic values go with it.</summary>
    public static void LineSpringNow(StructuralModel m, string was, string name) =>
        Move(m, t => t == LineSprings, was, PropertyDefs.Springs(m).Exists(s => s.Kind == "line" && s.Name == name) ? LineSprings : "", name);

    /// <summary>A rebar material renamed: the beams' design data follow its name.</summary>
    public static void MaterialNow(StructuralModel m, string was, string name) => Renamed(m, was, name, "Longitudinal Rebar Material", "Shear Rebar Material");

    /// <summary>The sections whose drop panel is made of this slab.</summary>
    public static int DropPanelsOf(StructuralModel m, string slab) => Of(m).Count(x => x.Row.GetValueOrDefault("Column Drop Panel Slab Property") == slab);

    static void Renamed(StructuralModel m, string was, string name, params string[] fields)
    {
        if (was == name) return;
        foreach (var row in (m.DefinitionTables ?? []).Where(t => Has(t.Key)).SelectMany(t => t.Value))
            foreach (var f in fields) if (row.GetValueOrDefault(f) == was) row[f] = name;
    }

    static void Move(StructuralModel m, Func<string, bool> from, string was, string to, string name)
    {
        Dictionary<string, string>? had = null;
        foreach (var t in (m.DefinitionTables ?? []).Keys.Where(Has).ToList())
        {
            var bare = Full(t)![Prefix.Length..];
            if (!from(bare) || bare == to && was == name || m.DefinitionTables![t].Find(r => r.GetValueOrDefault("Name") == was) is not { } row) continue;
            Set(m, Prefix + bare, was, []);
            if (Tables.TryGetValue(to, out var fields) && fields.SequenceEqual(Tables[bare])) had = row;
            if (m.DefinitionTables is null) break;
        }
        if (had is not null) Set(m, Prefix + to, name, [had]);
    }

    /// <summary>The rows of items the model still has: a section, slab, case or beam since deleted takes its row with it.</summary>
    public static IEnumerable<(string Table, string Name, Dictionary<string, string> Row)> Of(StructuralModel m)
    {
        if (m.Target != ProgramOptions.Safe) yield break;
        foreach (var (table, rows) in (m.DefinitionTables ?? []).Where(t => Has(t.Key)).OrderBy(t => t.Key, StringComparer.Ordinal))
        {
            var bare = Full(table)![Prefix.Length..]; var key = Tables[bare][0];
            foreach (var row in rows)
            {
                var name = key.Length == 0 ? "" : row.GetValueOrDefault(key) ?? "";
                var there = bare switch
                {
                    Modeling => true,
                    LineSprings => PropertyDefs.Springs(m).Exists(s => s.Kind == "line" && s.Name == name),
                    Slabs => m.ShellSections.Exists(s => s.Name == name),
                    TendonSections => SlabDefs.TendonSectionList(m).Exists(s => s.Name == name),
                    CrackedCase => m.LoadCases.Exists(c => c.Name == name && AnalysisDefs.CaseType(c).StartsWith("Nonlinear", StringComparison.Ordinal)),
                    BeamOverwrites => m.LineAssigns.Exists(a => a.Label + "@" + a.Story == name),
                    CaseMore => m.LoadCases.Exists(c => c.Name == name),
                    // Until 2027-01-01 a hyperstatic case's row was looked for among the frame sections and never kept.
                    Hyperstatic => m.LoadCases.Exists(c => c.Name == name && AnalysisDefs.CaseType(c) == "Hyperstatic"),
                    _ => m.FrameSections.Exists(s => s.Name == name && Sections + s.Shape == bare),
                };
                if (there) yield return (bare, name, row);
            }
        }
    }

    /// <summary>
    /// Takes off the rows of load cases and beams that a change deleted, so that a new one given the same name does not
    /// start with the old one's floor cracking or design overwrites. The other tables' items are deleted and made again by
    /// their own forms, so their rows stay.
    /// </summary>
    public static void Prune(StructuralModel m)
    {
        if (m.Target != ProgramOptions.Safe || m.DefinitionTables is null) return;
        foreach (var bare in new[] { CrackedCase, CaseMore, Hyperstatic, BeamOverwrites })
        {
            if (!m.DefinitionTables.TryGetValue(Prefix + bare, out var rows)) continue;
            var stay = Of(m).Where(x => x.Table == bare).Select(x => x.Row).ToHashSet();
            if (rows.All(stay.Contains)) continue;
            rows.RemoveAll(r => !stay.Contains(r));
            if (rows.Count == 0) m.DefinitionTables.Remove(Prefix + bare);
            if (m.DefinitionTables.Count == 0) { m.DefinitionTables = null; return; }
        }
    }

    /// <summary>A renamed load case keeps its floor cracking, and a hyperstatic one its three points.</summary>
    public static void RenameCase(StructuralModel m, string was, string name)
    {
        if (was == name) return;
        foreach (var table in new[] { CrackedCase, CaseMore, Hyperstatic })
        {
            if (m.DefinitionTables?.GetValueOrDefault(Prefix + table) is not { } rows) continue;
            rows.RemoveAll(r => r.GetValueOrDefault("Name") == name && rows.Exists(x => x.GetValueOrDefault("Name") == was));
            foreach (var r in rows.Where(r => r.GetValueOrDefault("Name") == was)) r["Name"] = name;
        }
    }

    /// <summary>A spring's nonlinear option and notes; its colour alone is not worth a line in every save.</summary>
    static string OwnSaid(string name, Dictionary<string, string> row)
    {
        var parts = new List<string>();
        if (row.Any(kv => kv.Key.StartsWith("NonlinOpt", StringComparison.Ordinal) && kv.Value is not ("" or "None"))) parts.Add("nonlinear option");
        if (row.GetValueOrDefault("Notes") is { Length: > 0 }) parts.Add("notes");
        return parts.Count == 0 ? "" : $"spring {name}'s {string.Join(" and ", parts)}";
    }

    /// <summary>What a save says of them, by the form's own name; "" when there are none.</summary>
    /// <param name="fdb">The .FDB just saved, whose own values are left out; none, every row is said.</param>
    public static string Said(StructuralModel m, string fdb = "")
    {
        var rows = Beside(m, fdb);
        // A beam section's bar materials and covers are written into the .FDB with the section; they stay here for the .f2k, unsaid.
        var all = rows.Where(x => !Own(x.Table) && !OnObjects(x.Table) && !IsPreference(x.Table)).Select(x => x with { Table = x.Table[Prefix.Length..] }).Where(x => !x.Row.Keys.All(k => k is "Name" or "Longitudinal Rebar Material" or "Shear Rebar Material" or "Cover Top" or "Cover Bottom")).Select(x => x.Table switch
        {
            Modeling => "Advanced Modeling Options", LineSprings => $"{x.Name}'s elasto-plastic values", Slabs => $"{x.Name}'s orthotropic thicknesses", CrackedCase => $"{x.Name}'s floor cracking analysis",
            CaseMore => $"load case {x.Name}'s {string.Join(", ", x.Row.Keys.Where(k => k != "Name").Select(k => k.ToLowerInvariant()))}", Hyperstatic => $"{x.Name}'s restraint points",
            BeamOverwrites => $"{x.Name}'s beam design overwrites", TendonSections => $"{x.Name}'s colour",
            _ => x.Row.ContainsKey(Drop[0]) || x.Row.ContainsKey(Drop[4]) ? $"{x.Name}'s drop panel and column capital" : $"{x.Name}'s design flange",
        }).Concat(rows.Where(x => Own(x.Table)).Select(x => OwnSaid(x.Name, x.Row))).Concat(rows.Where(x => OnObjects(x.Table)).Select(x => x.Name + "'s rib locations"))
            .Concat(rows.Where(x => IsPreference(x.Table)).Select(x => $"{x.Table[SlabPreferences.Length..]}'s slab design preferences {string.Join(", ", x.Row.Select(kv => kv.Key + " " + kv.Value))}")).Where(s => s.Length > 0).ToList();
        return all.Count == 0 ? "" : $". Not in SAFE's own file: {string.Join("; ", all.Take(6))}{(all.Count > 6 ? $" and {all.Count - 6} more" : "")}. No save of SAFE shows where it keeps {(all.Count == 1 ? "this" : "these")}: the Engine keeps {(all.Count == 1 ? "it" : "them")} beside the file and writes {(all.Count == 1 ? "it" : "them")} into the .f2k (not proven), so set {(all.Count == 1 ? "it" : "them")} in SAFE before you rely on {(all.Count == 1 ? "it" : "them")}";
    }

    /// <summary>The Engine's own file beside a .FDB that holds these rows.</summary>
    public static string FileFor(string fdb) => fdb + ".not-proven.json";

    /// <summary>Where the rows go that were kept for the .FDB as it was before something else changed it (<see cref="Read"/>).</summary>
    public static string AsideFor(string fdb) => fdb + ".not-proven.aside.json";

    sealed record Kept(string Table, string Name, Dictionary<string, string> Row, bool Part = false);
    /// <summary>The file beside the .FDB: the stamp of the .FDB it was written for, the units of the rows, and the rows. The first ones were the list of rows alone.</summary>
    sealed record KeptFile(string Stamp, string Force, string Length, string Temperature, List<Kept> Rows);

    static KeptFile Load(string fdb)
    {
        var text = File.ReadAllText(FileFor(fdb));
        var file = text.TrimStart().StartsWith('[') ? new KeptFile("", "", "", "", JsonSerializer.Deserialize<List<Kept>>(text) ?? []) : JsonSerializer.Deserialize<KeptFile>(text) ?? throw new JsonException("empty");
        // The first files gave a form's table without the prefix, so a line spring's elasto-plastic row stood under the name
        // of the spring's own table: only it has this field.
        return file with { Rows = (file.Rows ?? []).Select(k => Full(k.Table) is null && Full(Prefix + k.Table) is { } full && (!Own(k.Table) || k.Row.ContainsKey("Nonlinear Option for U2")) ? k with { Table = full } : k).ToList() };
    }

    internal static string FdbStamp(string fdb)
    {
        if (!File.Exists(fdb)) return "";
        using var s = File.OpenRead(fdb);
        return s.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + "-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(s));
    }

    /// <summary>The model's stamp without these rows: a save tells a change of them from a change of the rest.</summary>
    public static string RestStamp(StructuralModel m)
    {
        if (m.Target != ProgramOptions.Safe) return "";
        var was = m.DefinitionTables;
        List<Dictionary<string, string>> Rest(string table, List<Dictionary<string, string>> rows) => NoPlace(m, table) is { Count: > 0 } keys ? rows.Select(r => r.Where(kv => !keys.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value)).Where(r => r.Count > 0).ToList() : rows;
        m.DefinitionTables = was?.Where(t => !Has(t.Key) && !Own(t.Key)).Select(t => (t.Key, Value: Rest(t.Key, t.Value))).Where(t => t.Value.Count > 0 || !IsPreference(t.Key)).ToDictionary(t => t.Key, t => t.Value, StringComparer.OrdinalIgnoreCase);
        var held = m.LineAssigns.Cast<Assign>().Concat(m.AreaAssigns).Where(a => a.Tables?.Keys.Any(OnObjects) == true).Select(a => (a, a.Tables)).ToList();
        foreach (var (a, tables) in held) a.Tables = WithoutKept(m, tables);
        try { return ModelFile.Stamp(m); } finally { m.DefinitionTables = was; foreach (var (a, tables) in held) a.Tables = tables; }
    }

    /// <summary>True when the file beside the .FDB says something else than the model, both in the same units.</summary>
    public static bool Changed(StructuralModel m, string fdb)
    {
        var now = JsonSerializer.Serialize(Beside(m, fdb));
        try { return now != (File.Exists(FileFor(fdb)) ? JsonSerializer.Serialize(Load(fdb).Rows) : "[]"); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return true; }
    }

    /// <summary>Writes the file beside the .FDB just saved, or takes it away when there is nothing to keep. The rows are in the units of <paramref name="m"/>, the file's own.</summary>
    public static void Write(StructuralModel m, string fdb)
    {
        var rows = Beside(m, fdb);
        if (rows.Count > 0) File.WriteAllText(FileFor(fdb), JsonSerializer.Serialize(new KeptFile(FdbStamp(fdb), m.Units.Force, m.Units.Length, m.Units.Temperature, rows)));
        else if (File.Exists(FileFor(fdb))) File.Delete(FileFor(fdb));
    }

    /// <summary>
    /// Puts the kept rows back into a model just read from its .FDB; one of an item SAFE has since deleted stays out. When the
    /// .FDB is not the one they were kept for (saved in SAFE since, or another file of that name), none is put back: they are
    /// copied aside, and what is returned says so. "" otherwise.
    /// </summary>
    public static string Read(StructuralModel m, string fdb)
    {
        if (!File.Exists(FileFor(fdb))) return "";
        var moving = 0;
        try
        {
            var file = Load(fdb);
            if (file.Stamp.Length > 0 && (file.Stamp != FdbStamp(fdb) || !ModelUnits.Same(m.Units, new Units { Force = file.Force, Length = file.Length, Temperature = file.Temperature })))
            {
                var at = FileFor(fdb);
                try { File.Copy(at, AsideFor(fdb), true); at = AsideFor(fdb); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                var names = file.Rows.Select(k => (k.Name.Length > 0 ? k.Name + ": " : "") + k.Table.Replace(Prefix, "", StringComparison.Ordinal)).Distinct().ToList();
                return $"{Path.GetFileName(fdb)} was changed since the Engine last saved it, so the values the Engine kept beside it were not put back ({string.Join("; ", names.Take(6))}{(names.Count > 6 ? $" and {names.Count - 6} more" : "")}). They are in {Path.GetFileName(at)}; set again those you still want.";
            }
            foreach (var k in file.Rows)
            {
                // The rest of a row the file itself holds: gone from the file (changed in SAFE), it goes with it.
                if (k.Part)
                {
                    if (m.DefinitionTables?.GetValueOrDefault(k.Table)?.Find(r => ProgramFiles.EdbSafeValues.NameOf(r) == k.Name) is { } had) foreach (var (f, v) in k.Row) had.TryAdd(f, v);
                    continue;
                }
                if (IsPreference(k.Table))
                {
                    var tables = m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
                    var list = tables.TryGetValue(k.Table, out var own) && own.Count > 0 ? own : tables[k.Table] = [new(StringComparer.Ordinal)];
                    foreach (var (f, v) in k.Row) list[0].TryAdd(f, v);
                    continue;
                }
                // Versions 0.4.124 and 0.4.125 kept a frame's floor meshing option here; it has its place in the file now, so the next save writes it there.
                if (k.Table.Equals(AssignTables.FrameInMesh, StringComparison.OrdinalIgnoreCase))
                {
                    if (AssignTables.InFloorMesh(k.Row.GetValueOrDefault("MeshOption")) is not { } include || m.LineAssigns.Find(a => a.Label + "@" + a.Story == k.Name) is not { } frame || AssignTables.InFloorMesh(frame) is not null) continue;
                    AssignTables.SetFloorMesh(frame, include);
                    moving++;
                    continue;
                }
                if (OnObjects(k.Table))
                {
                    if (m.AreaAssigns.Find(a => a.Label + "@" + a.Story == k.Name) is not { } on || on.Tables?.ContainsKey(k.Table) == true) continue;
                    AssignTables.Set(on, new Dictionary<string, List<Dictionary<string, string>>> { [k.Table] = [k.Row] });
                    continue;
                }
                if (Own(k.Table))
                {
                    if (!PropertyDefs.Springs(m).Exists(s => s.Name == k.Name)) continue;
                    m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
                    var list = m.DefinitionTables.TryGetValue(k.Table, out var l) ? l : m.DefinitionTables[k.Table] = [];
                    if (!list.Exists(r => r.GetValueOrDefault("Name") == k.Name)) list.Add(k.Row);
                    continue;
                }
                if (Of(m).Any(x => Prefix + x.Table == Full(k.Table) && x.Name == k.Name)) continue; // the file's own row wins
                Set(m, k.Table, k.Name, [k.Row.Where(kv => kv.Key != Tables[Full(k.Table)![Prefix.Length..]][0]).ToDictionary(kv => kv.Key, kv => kv.Value)]);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException or KeyNotFoundException or NullReferenceException) { }
        var gone = (m.DefinitionTables ?? []).Where(t => Has(t.Key)).ToList();
        var stay = Of(m).Select(x => x.Row).ToHashSet();
        foreach (var (t, rows) in gone) { rows.RemoveAll(r => !stay.Contains(r)); if (rows.Count == 0) m.DefinitionTables!.Remove(t); }
        if (m.DefinitionTables is { Count: 0 }) m.DefinitionTables = null;
        return moving == 0 ? "" : $"The floor meshing option of {moving} frame{(moving == 1 ? "" : "s")}, kept beside {Path.GetFileName(fdb)} until now, goes into the file itself at the next save.";
    }

    /// <summary>
    /// Called before an edit; what it returns is called after it. A row goes with its item: a section, slab, case or beam that
    /// has another name now (its story's name too) takes its row along, and one the edit deleted takes it off, so a new item
    /// of that name does not get it. Null when the model has no such row.
    /// </summary>
    public static Action? Follow(StructuralModel m)
    {
        var had = All(m).ToList();
        if (had.Count == 0) return null;
        // Each item itself with its name before: all are read before any row changes, so names that change places do not mix.
        static string Beam(LineAssign a) => a.Label + "@" + a.Story;
        var (frames, slabs, cases, beams, materials) = (m.FrameSections.Select(x => (x, x.Name)).ToList(), m.ShellSections.Select(x => (x, x.Name)).ToList(), m.LoadCases.Select(x => (x, x.Name)).ToList(),
            m.LineAssigns.Select(x => (x, Name: Beam(x))).ToList(), m.Materials.Select(x => (x, x.Name)).ToList());
        return () =>
        {
            static Dictionary<string, string> Moved<T>(List<(T Item, string Name)> was, Func<T, string> now)
            {
                var map = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var (item, name) in was) if (now(item) != name) map[name] = now(item);
                return map;
            }
            var (frame, slab, lc, beam, material) = (Moved(frames, x => x.Name), Moved(slabs, x => x.Name), Moved(cases, x => x.Name), Moved(beams, Beam), Moved(materials, x => x.Name));
            var mine = had.Select(x => x.Row).ToHashSet(ReferenceEqualityComparer.Instance);
            foreach (var (table, name, row) in had)
            {
                foreach (var f in new[] { "Longitudinal Rebar Material", "Shear Rebar Material" }) if (row.TryGetValue(f, out var v) && material.TryGetValue(v, out var to)) row[f] = to;
                if (row.TryGetValue("Column Drop Panel Slab Property", out var drop) && slab.TryGetValue(drop, out var dropTo)) row["Column Drop Panel Slab Property"] = dropTo;
                if (Own(table) || OnObjects(table) || Tables[table[Prefix.Length..]][0] is not { Length: > 0 } key) continue;
                var map = table[Prefix.Length..] switch { Slabs => slab, CrackedCase or CaseMore or Hyperstatic => lc, BeamOverwrites => beam, LineSprings => new(), _ => frame };
                if (!map.TryGetValue(name, out var next) || row.GetValueOrDefault(key) != name) continue;
                // A form that moved the row itself (Move) has put it under its new name already.
                if (m.DefinitionTables?.GetValueOrDefault(table)?.Exists(r => ReferenceEquals(r, row)) != true) continue;
                m.DefinitionTables?.GetValueOrDefault(table)?.RemoveAll(r => !mine.Contains(r) && r.GetValueOrDefault(key) == next);
                row[key] = next;
            }
            var stay = All(m).Select(x => x.Row).ToHashSet(ReferenceEqualityComparer.Instance);
            foreach (var (t, rows) in (m.DefinitionTables ?? []).Where(t => Has(t.Key) || Own(t.Key)).ToList())
                if (rows.RemoveAll(r => mine.Contains(r) && !stay.Contains(r)) > 0 && rows.Count == 0) m.DefinitionTables!.Remove(t);
            if (m.DefinitionTables is { Count: 0 }) m.DefinitionTables = null;
        };
    }


    /// <summary>
    /// Lays the rows over the .f2k's tables: the fields on the item's first written row, the item's other rows (a case's
    /// further loads) as they are; an item the written table has no row of, and a table it lacks, are added.
    /// </summary>
    /// <param name="frame">A beam's (label@story) name in this .f2k; null when it is on another floor.</param>
    /// <param name="area">A slab's, the same way.</param>
    public static void WriteInto(StructuralModel m, List<string> tables, Func<string, string?> frame, Func<string, string?> area)
    {
        foreach (var group in ObjectRows(m).GroupBy(x => x.Table))
        {
            var name = group.Key.ToUpperInvariant();
            var at = tables.FindIndex(t => CsiTableText.Names(t) is [var n] && n == name);
            var rows = at >= 0 ? CsiTableText.Parse(tables[at]).Values.FirstOrDefault() ?? [] : [];
            var any = false;
            foreach (var x in group)
            {
                if (area(x.Name) is not { } item) continue;
                any = true;
                var row = rows.Find(r => r.GetValueOrDefault("UniqueName") == item);
                if (row is null) rows.Add(row = new Dictionary<string, string> { ["UniqueName"] = item });
                foreach (var (f, v) in x.Row) row[f] = v;
            }
            if (!any) continue;
            var text = CsiTableText.Table(name, rows.Select(r => (IReadOnlyList<(string, string)>)r.Select(kv => (kv.Key, kv.Value)).ToList()));
            if (at >= 0) tables[at] = text; else tables.Add(text);
        }
        // Load Case Data's own values go on the case's first row in its type's table, by load on the row of the load.
        foreach (var x in Of(m).Where(x => x.Table == CaseMore))
            foreach (var name in CaseTables)
            {
                var at = tables.FindIndex(t => CsiTableText.Names(t) is [var n] && n == name);
                if (at < 0 || CsiTableText.Parse(tables[at]).Values.FirstOrDefault() is not { } rows || rows.Find(r => r.GetValueOrDefault("Name") == x.Name) is not { } first) continue;
                foreach (var (f, v) in x.Row) if (f != "Name" && !CaseLoads.Contains(f)) first[f] = v;
                foreach (var (field, column) in new[] { (Targets, "Target Ratio"), (Corrections, "Static Correction?"), (Cycles, "Max Cycles") })
                    foreach (var (load, v) in ByLoad(x.Row.GetValueOrDefault(field)))
                        if (rows.Find(r => r.GetValueOrDefault("Name") == x.Name && r.GetValueOrDefault("Load Name") == (load switch { "UX" => "U1", "UY" => "U2", "UZ" => "U3", _ => load })) is { } row) row[column] = v; // SAFE's text names an acceleration U1
                tables[at] = CsiTableText.Table(name, rows.Select(r => (IReadOnlyList<(string, string)>)r.Select(kv => (kv.Key, kv.Value)).ToList()));
            }
        foreach (var group in Of(m).Where(x => x.Table != CaseMore).GroupBy(x => x.Table))
        {
            var name = group.Key.ToUpperInvariant(); var key = Tables[group.Key][0];
            var at = tables.FindIndex(t => CsiTableText.Names(t) is [var n] && n == name);
            var rows = at >= 0 ? CsiTableText.Parse(tables[at]).Values.FirstOrDefault() ?? [] : [];
            var any = false;
            foreach (var x in group)
            {
                var item = group.Key == BeamOverwrites ? frame(x.Name) : x.Name;
                if (item is null) continue;
                any = true;
                var row = rows.Find(r => key.Length == 0 || r.FirstOrDefault(kv => kv.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value == item);
                if (row is null) rows.Add(row = key.Length == 0 ? [] : new Dictionary<string, string> { [key] = item });
                foreach (var (f, v) in x.Row) if (f != key) row[f] = v;
            }
            if (!any) continue;
            var text = CsiTableText.Table(name, rows.Select(r => (IReadOnlyList<(string, string)>)r.Select(kv => (kv.Key, kv.Value)).ToList()));
            if (at >= 0) tables[at] = text; else tables.Add(text);
        }
    }
}
