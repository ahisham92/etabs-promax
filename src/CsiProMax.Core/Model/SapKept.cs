using System.Text.Json;
using CsiProMax.ProgramFiles;

namespace CsiProMax.Model;

/// <summary>
/// SAP2000 design settings its .SDB has no known place for (Ahmed 2026-12-24: nothing left open): IRC 112's Phief, a
/// cold formed section with holes, the concrete shell overwrites of ACI 350-20. SapDesign says which. The save does not refuse them: they are kept in a file of the Engine's beside the .SDB
/// (<see cref="FileFor"/>), shown in the Engine as the rest, and the Engine's Run puts them into SAP2000 through its own tables
/// once it has the model open. docs/NOT-PROVEN.md lists them.
/// Since 2026-12-30 also definitions and assignments none of SAP2000's files at hand uses, so nothing shows where the .SDB holds them: some named sets, pushover
/// parameters, nonprismatic parameters and a few words of a choice. Those go in before the analysis. TakeOut gives every such value; what SAP2000's saves of 2026-12-31 show
/// a place for (time dependent materials, soils, fireproofing, the undeformed geometry) goes from there into the file (SapPlaces, SapRecords).
/// </summary>
public static class SapKept
{
    /// <summary>One setting: its table, the field that names the row's object ("Frame", "Area", or "" for a preference), the object, the field and the value.
    /// A whole row kept is one of these for each of its fields, its first field after "#" as the Key and the row's number as the Object.</summary>
    public sealed record Item(string Table, string Key, string Object, string Field, string Value)
    {
        [System.Text.Json.Serialization.JsonIgnore] public bool WholeRow => Key.StartsWith('#');
    }

    const string General = "MATERIAL PROPERTIES 01 - GENERAL", Other = "MATERIAL PROPERTIES 03G - OTHER DATA",
        Plan = "GENERAL REFERENCE LINE 02 - PLAN POINTS", Elevations = "GENERAL REFERENCE LINE 03 - ELEVATION POINTS";

    /// <summary>Tables kept whole: no save or export of SAP2000 shows one with a row.</summary>
    static bool KeptWhole(string table) => new[] { "NAMED SETS - ", "PUSHOVER PARAMETERS - ", "MATERIAL PROPERTIES 05", "MATERIAL PROPERTIES 03H - ", "MATERIAL PROPERTIES 03I - ", "FRAME FIREPROOFING ASSIGNMENTS",
        "FRAME DESIGN BRACING - ", "AREA DESIGN REQUESTS", "STEEL FRAME DESIGN LATERAL DISPLACEMENT TARGETS", "STEEL FRAME DESIGN TIME PERIOD TARGETS" }
        .Any(t => table.StartsWith(t, StringComparison.OrdinalIgnoreCase));

    /// <summary>Fields kept of a table the file has the rest of, with the field that names the row.</summary>
    static readonly (string Table, string Key, string[] Fields)[] KeptFields =
    [
        ("MATERIAL PROPERTIES 03B - CONCRETE DATA", "Material", ["TimeType", "TimeE", "EFact", "TimeCreep", "CreepFact", "TimeShrink", "ShrinkFact", "CreepType", "CreepTerms"]),
        ("MATERIAL PROPERTIES 03F - TENDON DATA", "Material", ["TimeType", "TimeRelax", "RelaxFact", "RelaxType", "RelaxTerms"]),
        ("FRAME SECTION ASSIGNMENTS", "Frame", ["NPSectType", "NPSectLen", "NPSectRD"]),
        ("JOINT COORDINATES", "Joint", TargetFields),
    ];

    /// <summary>What the Run still puts into SAP2000 through its own tables: what is not in the .SDB, and what is in it at a place that is not proven.</summary>
    public static List<Item> ForTheRun(Dictionary<string, List<Dictionary<string, string>>> tables) => SapRecords.Split(SapPlaces.ToSend(TakeOut(tables), tables), tables).Left;

    /// <summary>SAP2000's own field list says of these that they "should not be modified in the database tables", so the Run does not put them in.</summary>
    static string[] TargetFields => ["TargetGX", "TargetGY", "TargetGZ", "TargetCase", "TargetStage", "TargetSF", "OriginalGX", "OriginalGY", "OriginalGZ", "SModeCase", "SModeNumber", "SModeDispl", "ModCSys", "ModDirX", "ModDirY", "ModDirZ"];

    public static bool IsTarget(Item i) => i.Key == "Joint" && TargetFields.Contains(i.Field);

    /// <summary>SAP2000's steel design targets. A row of the displacement targets sent through SAP2000 26.3's table gave "System memory preserve
    /// error for OptimizationD!" and damaged the open model (PC check, 2026-12-30), and the time period targets are kept in the same way there,
    /// so neither table is ever sent to SAP2000: the save writes them in the .SDB, where SAP2000's own form does (SapRecords, 2026-12-31).</summary>
    public static bool IsDesignTarget(string table) => DesignTargets.Contains(new string([.. table.Where(char.IsLetterOrDigit)]), StringComparer.OrdinalIgnoreCase);
    static readonly string[] DesignTargets = [.. new[] { DesignSelections.SapDisplacementTargets, DesignSelections.SapPeriodTargets }.Select(t => new string([.. t.Where(char.IsLetterOrDigit)]))];

    /// <summary>Why such a table is not sent, for an error or a report.</summary>
    public const string DesignTargetsWhy = "a row sent through this table damages the model open in SAP2000 26.3";

    /// <summary>The curves of a general reference line SAP2000's field list has and no save showed: the two Child words. Every other one is saved with the same number and
    /// fields in plan (MD) and in elevation (MD2), 2026-12-31.</summary>
    static bool CurveKept(string word) => word is "Bezier Child" or "BSpline Child";

    static void TakeOutRest(Dictionary<string, List<Dictionary<string, string>>> tables, List<Item> kept)
    {
        List<Dictionary<string, string>> Rows(string table) => tables.FirstOrDefault(t => t.Key.Equals(table, StringComparison.OrdinalIgnoreCase)).Value ?? [];
        static string At(Dictionary<string, string> r, string k) => r.GetValueOrDefault(k) ?? "";
        void Whole(string table, IEnumerable<Dictionary<string, string>> rows)
        {
            var n = 0;
            foreach (var r in rows)
                if (r.Count > 0) { n++; foreach (var (k, v) in r) if (v.Length > 0 && k != "GUID") kept.Add(new(table, "#" + r.Keys.First(), n.ToString(System.Globalization.CultureInfo.InvariantCulture), k, v)); }
        }
        // A soil stands in the save's plan as a material of type Other, with SAP2000's own values of one; its own go into its soil record (SapPlaces).
        foreach (var r in Rows(General).Where(r => At(r, "Type").Equals("Soil", StringComparison.OrdinalIgnoreCase)))
        {
            var name = At(r, "Material");
            kept.Add(new(General, "Material", name, "Type", "Soil"));
            r["Type"] = "Other";
            if (!tables.Keys.Any(k => k.Equals(Other, StringComparison.OrdinalIgnoreCase))) tables[Other] = [];
            Rows(Other).RemoveAll(o => At(o, "Material") == name);
            Rows(Other).Add(new(StringComparer.OrdinalIgnoreCase) { ["Material"] = name, ["SSHysType"] = "Takeda", ["FAngle"] = "0", ["DAngle"] = "0" });
        }
        foreach (var (table, key, fields) in KeptFields)
            foreach (var r in Rows(table))
                foreach (var f in fields)
                    if (r.Remove(f, out var v) && v.Length > 0) kept.Add(new(table, key, At(r, key), f, v));
        // Of a member, joint or case that is no longer in the model a design table's row says nothing.
        foreach (var table in tables.Keys.Where(t => KeptWhole(t) && t.Contains("DESIGN", StringComparison.OrdinalIgnoreCase)).ToList())
            foreach (var (field, objects, name) in new[] { ("Frame", "CONNECTIVITY - FRAME", "Frame"), ("PointObj", "JOINT COORDINATES", "Joint"), ("StaticCase", "LOAD CASE DEFINITIONS", "Case"), ("ModalCase", "LOAD CASE DEFINITIONS", "Case") })
                tables[table].RemoveAll(r => At(r, field) is { Length: > 0 } o && !Rows(objects).Exists(x => At(x, name).Equals(o, StringComparison.OrdinalIgnoreCase)));
        foreach (var table in tables.Keys.Where(KeptWhole).ToList()) { Whole(table.ToUpperInvariant(), tables[table]); tables.Remove(table); }
        // A line with such a curve stands in the file as a straight one through its points, level from its first to its last elevation.
        var curved = new[] { Plan, Elevations }.SelectMany(t => Rows(t).Where(r => CurveKept(At(r, "CurveType"))).Select(r => At(r, "GRLName"))).Distinct(StringComparer.Ordinal).ToList();
        foreach (var t in new[] { Plan, Elevations }) Whole(t, Rows(t).Where(r => curved.Contains(At(r, "GRLName"))));
        foreach (var line in curved)
        {
            double Number(Dictionary<string, string> r, string k) => double.TryParse(At(r, k), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0;
            var (plan, up) = (Rows(Plan).Where(r => At(r, "GRLName") == line).ToList(), Rows(Elevations).Where(r => At(r, "GRLName") == line).ToList());
            if (plan.Count < 2 || up.Count == 0) continue;
            var length = plan.Zip(plan.Skip(1)).Sum(p => Math.Sqrt(Math.Pow(Number(p.Second, "X") - Number(p.First, "X"), 2) + Math.Pow(Number(p.Second, "Y") - Number(p.First, "Y"), 2)));
            foreach (var r in plan)
                foreach (var k in r.Keys.Where(k => k is not ("GRLName" or "X" or "Y")).ToList()) if (k == "CurveType") r[k] = "None"; else r.Remove(k);
            Dictionary<string, string> Level(double s, Dictionary<string, string> of) => new(StringComparer.OrdinalIgnoreCase) { ["GRLName"] = line, ["S"] = E2k.E2kText.Number(Math.Round(s, 9)), ["Z"] = At(of, "Z"), ["CurveType"] = "None" };
            var rows = Rows(Elevations);
            var place = rows.IndexOf(up[0]);
            rows.RemoveAll(up.Contains);
            rows.InsertRange(place, [Level(0, up[0]), Level(length, up[^1])]);
        }
    }

    sealed record KeptFile(string Stamp, List<Item> Items);

    public static string FileFor(string sdb) => sdb + ".not-proven.json";

    /// <summary>Where they go when the .SDB was saved by something else since.</summary>
    public static string AsideFor(string sdb) => sdb + ".not-proven.aside.json";

    static bool Free(string v) => v.Length == 0 || v.StartsWith("Prog", StringComparison.OrdinalIgnoreCase) || double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var n) && n == 0;

    /// <summary>The model's code of each design kind, as its Program Control row gives it.</summary>
    public static IEnumerable<(string Kind, string Code)> CodesOf(Dictionary<string, List<Dictionary<string, string>>> tables)
    {
        if (tables.GetValueOrDefault("PROGRAM CONTROL")?.FirstOrDefault() is not { } control) yield break;
        foreach (var (kind, field) in new[] { ("Steel", "SteelCode"), ("Concrete", "ConcCode"), ("Aluminum", "AlumCode"), ("Cold Formed", "ColdCode"), ("Concrete Shell", "ConcSCode") })
            if (control.GetValueOrDefault(field) is { Length: > 0 } code) yield return (kind, code);
    }

    /// <summary>Takes the settings with no place in the file out of the rows (of the model's own codes), and gives them back. What the program works out itself is not one.</summary>
    public static List<Item> TakeOut(Dictionary<string, List<Dictionary<string, string>>> tables)
    {
        var kept = new List<Item>();
        foreach (var (kind, code) in CodesOf(tables).ToList())
            foreach (var part in new[] { 'P', 'O' })
            {
                var name = SapDesign.Table(part, kind, code);
                if (tables.Keys.FirstOrDefault(t => t.Equals(name, StringComparison.OrdinalIgnoreCase)) is not { } table) continue;
                var out_ = SapDesign.Items(kind, part, code).Where(i => i.Name != "AreaName" && !SapDesign.InFile(kind, part, code, i.Name)).Select(i => i.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (out_.Count == 0) continue;
                foreach (var row in tables[table].ToList())
                {
                    var key = part == 'P' ? "" : row.Keys.FirstOrDefault(k => k is "Frame" or "Area" or "AreaName") ?? "";
                    if (part == 'O' && key.Length == 0) continue;
                    foreach (var field in row.Keys.Where(out_.Contains).ToList())
                    {
                        if (row[field] is { } value && !Free(value) && SapDesign.OnlyWord(kind, part, code, field) is null) kept.Add(new Item(name, key, key.Length == 0 ? "" : row[key], field, value));
                        row.Remove(field);
                    }
                    if (part == 'O' && row.Keys.All(k => k == key || k == "GUID")) tables[table].Remove(row);
                }
                if (tables[table].Count == 0) tables.Remove(table);
            }
        TakeOutRest(tables, kept);
        return kept;
    }

    static KeptFile? Load(string sdb) => File.Exists(FileFor(sdb)) ? JsonSerializer.Deserialize<KeptFile>(File.ReadAllText(FileFor(sdb))) : null;

    /// <summary>The settings kept beside this .SDB; none, and why in words, when the .SDB is not the one they were kept for.</summary>
    public static (List<Item> Items, string Said) Read(string sdb)
    {
        try
        {
            if (Load(sdb) is not { Items.Count: > 0 } file) return ([], "");
            if (file.Stamp == SafeKept.FdbStamp(sdb)) return (file.Items, "");
            var at = FileFor(sdb);
            try { File.Copy(at, AsideFor(sdb), true); at = AsideFor(sdb); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            return ([], $"{Path.GetFileName(sdb)} was changed since the Engine last saved it, so the settings the Engine kept beside it were not put back ({Names(file.Items)}). They are in {Path.GetFileName(at)}; set again those you still want.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return ([], $"The Engine's file beside {Path.GetFileName(sdb)} could not be read ({ex.Message.TrimEnd('.')}), so the settings in it are not shown."); }
    }

    /// <summary>True when the file beside the .SDB says something else than these.</summary>
    public static bool Changed(IReadOnlyList<Item> items, string sdb)
    {
        try { return !(Load(sdb)?.Items ?? []).ToHashSet().SetEquals(items); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return true; }
    }

    /// <summary>Writes the file beside the .SDB just saved, or takes it away when there is nothing to keep.</summary>
    public static void Write(IReadOnlyList<Item> items, string sdb)
    {
        if (items.Count > 0) File.WriteAllText(FileFor(sdb), JsonSerializer.Serialize(new KeptFile(SafeKept.FdbStamp(sdb), [.. items])));
        else if (File.Exists(FileFor(sdb))) File.Delete(FileFor(sdb));
    }

    /// <summary>Their names in words: "frame 12 BracedMajor Yes (Concrete, Eurocode 2-2004)".</summary>
    public static string Names(IReadOnlyList<Item> items) =>
        All(items) is var all ? string.Join("; ", all.Take(6)) + (all.Count > 6 ? $" and {all.Count - 6} more" : "") : "";

    /// <summary>A whole row is named once by its table and its name ("named sets - virtual work VW1"), the rest each.</summary>
    static List<string> All(IReadOnlyList<Item> items) =>
    [
        .. items.Where(i => !i.WholeRow).Select(i => (i.Object.Length > 0 ? $"{(i.Key == "AreaName" ? "area" : i.Key.ToLowerInvariant())} {i.Object} " : "") + $"{i.Field} {i.Value}" + (SapDesign.Of(i.Table) is var (kind, code) ? $" ({kind.ToLowerInvariant()}, {code})" : "")),
        .. items.Where(i => i.WholeRow).GroupBy(i => (i.Table, i.Object)).Select(g => g.FirstOrDefault(i => i.Field == i.Key[1..]) is { } named ? $"{named.Table.ToLowerInvariant()} {named.Value}"
            : $"{g.Key.Table.ToLowerInvariant()} row {g.Key.Object}: {string.Join(", ", g.Select(i => $"{i.Field} {i.Value}"))}").Distinct(),
    ];

    /// <summary>What a save says of them. The joints' target and original positions apart: SAP2000 works with them only in Analyze > Modify Undeformed Geometry, and the
    /// joints that moved are in the file.</summary>
    public static string Said(IReadOnlyList<Item> items)
    {
        var rest = items.Where(i => !IsTarget(i) && !IsDesignTarget(i.Table)).ToList();
        var design = items.Where(i => IsDesignTarget(i.Table)).ToList();
        var joints = items.Where(IsTarget).Select(i => i.Object).Distinct().Count();
        return (rest.Count == 0 ? ""
            : $". Not in SAP2000's own file: {Names(rest)}. No save of SAP2000 shows where it keeps {(rest.Count == 1 ? "this" : "these")}: the Engine keeps {(rest.Count == 1 ? "it" : "them")} beside the file, and its Run puts {(rest.Count == 1 ? "it" : "them")} into SAP2000 through its own tables (not proven). Opening the file in SAP2000 by hand does not show {(rest.Count == 1 ? "it" : "them")}")
            + (design.Count == 0 ? "" : $". Kept beside the file only: {Names(design)}. A steel design target needs its load case, its joint or mode, and a value more than 0; set these again")
            + (joints == 0 ? "" : $". The original position{(joints == 1 ? "" : "s")} of {joints} joint{(joints == 1 ? "" : "s")} with a target of {(joints == 1 ? "its" : "their")} own (Analyze > Modify Undeformed Geometry) {(joints == 1 ? "is" : "are")} kept beside the file, as SAP2000 keeps only the target");
    }
}
