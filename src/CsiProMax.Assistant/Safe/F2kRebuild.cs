using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.CsiTables;

namespace CsiProMax.Assistant.Safe;

/// <summary>
/// Builds the model of a .f2k (the Modeler's SAFE file) in an open SAFE model through the API, for a SAFE that cannot
/// open the file through its API: SAFE 20 and 21 read every file given to File.OpenFile as a packed .fdb, and their
/// cFile has no import (tester's PC, 2026-11-26). The program must already hold a blank model in the file's units.
/// Materials, slab, beam, column and wall properties, the points, beams, columns, walls and slabs, the supports, the
/// load patterns, the surface loads and the combinations go in. Design strips go in
/// apart (<see cref="BuildStrips"/>): SAFE's API reads them and has no call to draw them, so they go through its table.
/// </summary>
public static class F2kRebuild
{
    /// <summary>The program's unit set (InitializeNewModel's number) for the file's "PROGRAM CONTROL" CurrUnits.</summary>
    public static int UnitsOf(string f2kText)
    {
        var tables = CsiTableText.Parse(f2kText);
        var units = Rows(tables, "PROGRAM CONTROL").FirstOrDefault()?.GetValueOrDefault("CurrUnits") ?? "";
        var parts = units.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        try { return parts.Length >= 2 ? Units.Code(parts[0], parts[1]) : 6; }
        catch (ToolInputException) { return 6; }
    }

    /// <summary>
    /// The height of the file's one story (GRID DEFINITIONS - GENERAL "Story Height Below", else "Model Datum"), for the
    /// blank model it is built in: SAFE 22.7 refused every floor of the Modeler's file (slabs at 3.2 m) in a blank
    /// model whose story was at 3 m ("SAFE refused to add an area with section S200", tester's SAFE-only run, 0.4.66).
    /// 3 when the file names none.
    /// </summary>
    public static double StoryHeightOf(string f2kText)
    {
        var row = Rows(CsiTableText.Parse(f2kText), "GRID DEFINITIONS - GENERAL").FirstOrDefault();
        var below = N(row, "Story Height Below", 0);
        if (below > 0) return below;
        var datum = N(row, "Model Datum", 0);
        return datum > 0 ? datum : 3;
    }

    /// <summary>The level of the file's floors (their points' Z), or null when it has none.</summary>
    public static double? FloorLevelOf(string f2kText)
    {
        var t = CsiTableText.Parse(f2kText);
        var points = Rows(t, "POINT OBJECT CONNECTIVITY").GroupBy(r => r.GetValueOrDefault("UniqueName") ?? "", StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => N(g.First(), "Z", 0), StringComparer.OrdinalIgnoreCase);
        foreach (var row in Rows(t, "FLOOR OBJECT CONNECTIVITY"))
            if (points.TryGetValue(row.GetValueOrDefault("UniquePt1") ?? "", out var z)) return z;
        return null;
    }

    /// <summary>
    /// Why a floor may be refused: the model has no story at the file's floor level. "" when it has one, or when the
    /// stories could not be read.
    /// </summary>
    internal static string LevelProblem(IReadOnlyList<StoryRow> stories, double? level)
    {
        if (level is not { } z || stories.Count == 0) return "";
        if (stories.Any(s => Math.Abs(s.Elevation - z) < 1e-4)) return "";
        return $" The file's floors are at Z = {CsiTableText.Number(z)}, and the model's stories are at {string.Join(", ", stories.Select(s => $"{s.Name} {CsiTableText.Number(s.Elevation)}"))}: no story is at the floors' level.";
    }

    /// <summary>
    /// Puts every table of the file that the program can import into the open (blank, saved) model through its
    /// interactive database (DatabaseTables.SetTableForEditingArray, then one ApplyEditedTables), as File > Import
    /// does by hand. SAFE 23.1's File.OpenFile held nothing of any .f2k, SAFE's own export of the RC-PN example too
    /// (the field test's probe, tester's SAFE-only run on 0.4.68), and its AreaObj.AddByCoord refused the floors: the
    /// tables are the way in. Fields the program does not have are left out and named; the import log comes back.
    /// </summary>
    public static JsonObject ImportTables(ICsiLink e, string f2kText)
    {
        var file = CsiTableText.Parse(f2kText);
        var program = e.Program.Name;
        var staged = new List<Staged>();
        object? before = null;
        var result = (JsonObject)e.Raw("import the file's tables", m =>
        {
            int n = 0; string[] keys = [], names = []; int[] import = []; bool[] empty = [];
            var listed = Convert.ToInt32(m.DatabaseTables.GetAllTables(ref n, ref keys, ref names, ref import, ref empty));
            if (listed != 0) throw new EtabsException($"{program} refused to list its tables (GetAllTables answered {listed}), so the file's tables cannot go in.");
            keys ??= []; import ??= [];
            var byName = new Dictionary<string, (string Key, int Import)>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < keys.Length; i++) byName.TryAdd(keys[i] ?? "", (keys[i] ?? "", i < import.Length ? import[i] : 0));
            var sent = new JsonArray(); var notThere = new JsonArray(); var notImported = new JsonArray(); var leftOut = new JsonArray();
            try { m.DatabaseTables.CancelTableEditing(); } catch { /* nothing staged */ }
            foreach (var (table, rows) in file)
            {
                if (table == "PROGRAM CONTROL" || rows.Count == 0) continue;
                // SAP2000 26 wipes its load patterns on any import of this table (EditableTables.Put's guard): never here.
                if (e.Program.Key == CsiProgram.Sap2000.Key && string.Equals(table, "LOAD PATTERN DEFINITIONS", StringComparison.OrdinalIgnoreCase)) { notImported.Add(table + " (SAP2000 loses its patterns on its import)"); continue; }
                if (!byName.TryGetValue(table, out var have)) { notThere.Add(table); continue; }
                if (have.Import < 2) { notImported.Add(have.Key); continue; }
                int version = 0, count = 0; string[] fieldKeys = [], fieldNames = [], about = [], units = []; bool[] importable = [];
                m.DatabaseTables.GetAllFieldsInTable(have.Key, ref version, ref count, ref fieldKeys, ref fieldNames, ref about, ref units, ref importable);
                fieldKeys ??= [];
                var wanted = rows.SelectMany(r => r.Keys).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                var map = new List<(string From, string To)>();
                foreach (var w in wanted)
                {
                    var to = FieldKeyOf(fieldKeys, fieldNames ?? [], w);
                    if (to is null) leftOut.Add($"{have.Key}: {w}"); else map.Add((w, to));
                }
                if (map.Count == 0) { leftOut.Add($"{have.Key}: every field"); continue; }
                var fields = map.Select(x => x.To).ToArray();
                var data = rows.SelectMany(r => map.Select(x => r.GetValueOrDefault(x.From) ?? "")).ToArray();
                var answer = Convert.ToInt32(m.DatabaseTables.SetTableForEditingArray(have.Key, ref version, ref fields, rows.Count, ref data));
                if (answer != 0) { notImported.Add($"{have.Key} (SetTableForEditingArray answered {answer})"); continue; }
                sent.Add($"{have.Key} ({rows.Count})");
                staged.Add(new Staged(have.Key, fields, rows.Count, data));
            }
            int fatal = 0, errors = 0, warnings = 0, info = 0; string log = "";
            before = EditableTables.PresentUnits(m);
            var applied = sent.Count == 0 ? -1 : Convert.ToInt32(m.DatabaseTables.ApplyEditedTables(true, ref fatal, ref errors, ref warnings, ref info, ref log));
            EditableTables.KeepUnits(m, before);
            if (applied != 0) try { m.DatabaseTables.CancelTableEditing(); } catch { /* nothing more to undo */ }
            return new JsonObject
            {
                ["applied"] = applied, ["fatal"] = fatal, ["errors"] = errors, ["warnings"] = warnings,
                ["tables"] = sent, ["not_in_program"] = notThere, ["not_importable"] = notImported, ["fields_left_out"] = leftOut,
                ["log"] = EditableTables.LogCut(log ?? "", 1500),
            };
        })!;
        // SAFE 22.7 answered 1 to the one apply of every table, with no error counted and so nothing came in
        // (colleague's SAFE field test, 0.4.110, 2026-12-05): the tables then go in again in parts, so one table the
        // program refuses no longer keeps the others out, and the refused one is named. Not on SAFE 20 (see
        // NoTableFallback): there the API build that follows puts the model in.
        var answered = (int?)result["applied"] ?? 0;
        if (answered > 0 && staged.Count > 1)
        {
            var programVersion = OlderProgram.VersionOf(e);
            if (NoTableFallback(e.Program, programVersion))
                result["one_by_one_skipped"] = $"{program} {programVersion} answered {answered} to the one apply: its tables are not put in again in parts (about a minute an apply on SAFE 20.1, Ehab 2026-12-14); the model is built through the API.";
            else
            {
                var refused = ApplyInParts(e, "import the file's tables", staged, before, wholeRefused: true, out var applies);
                result["one_by_one_refused"] = new JsonArray(refused.Select(x => (JsonNode?)x).ToArray());
                result["one_by_one_applies"] = applies;
            }
        }
        return result;
    }

    /// <summary>A table set for editing (SetTableForEditingArray's arguments), so it can be set again.</summary>
    internal sealed record Staged(string Key, string[] Fields, int Rows, string[] Data);

    /// <summary>
    /// True when a refused one apply of the file's tables is not tried again in parts. SAFE 20.1 answered 1 to the
    /// one apply at once, with no error counted and nothing in, and the API build then made the model (Ehab's field
    /// test, 0.4.109, 2026-12-05). With the parts added for SAFE 22.7 in 0.4.110 it applied the field test's 75 tables
    /// one at a time, about a minute each, and never came back within the 10-minute limit (Ehab, 7, 8 and
    /// 14 December, gap F10). Only SAFE 20 is known to answer so; SAFE 21 is not measured and keeps the parts.
    /// </summary>
    internal static bool NoTableFallback(CsiProgram program, string version) =>
        program.Key == CsiProgram.Safe.Key && Major(version) == 20;

    private static int Major(string version)
    {
        var digits = new string(version.Trim().TakeWhile(char.IsDigit).ToArray());
        return int.TryParse(digits, out var m) ? m : -1;
    }

    /// <summary>
    /// Applies the staged tables in parts: the whole set, and when the program refuses it, each half again, down to the
    /// one table it refuses, which is named. All going in costs one apply; one refused table about 2·log2(n). Each apply
    /// is a call of its own, so the time limit (the program's 10 minutes for an import) is per apply and the whole grows
    /// with the number of tables: SAFE 20.1 takes about a minute an apply (Ehab 2026-12-14, F10).
    /// <paramref name="wholeRefused"/>: the whole set was already applied and refused, so its halves come first.
    /// </summary>
    internal static List<string> ApplyInParts(ICsiLink e, string what, IReadOnlyList<Staged> staged, object? before, bool wholeRefused, out int applies)
    {
        var count = 0;
        var refused = InParts(staged, part =>
        {
            count++;
            return (string?)e.Raw($"{what} ({part.Count} of {staged.Count}, apply {count})", m =>
            {
                try { m.DatabaseTables.CancelTableEditing(); } catch { /* nothing staged */ }
                foreach (var t in part)
                {
                    int version = 0; var f = t.Fields; var d = t.Data;
                    var set = Convert.ToInt32(m.DatabaseTables.SetTableForEditingArray(t.Key, ref version, ref f, t.Rows, ref d));
                    if (set != 0)
                    {
                        try { m.DatabaseTables.CancelTableEditing(); } catch { /* nothing more to undo */ }
                        return $"refused (SetTableForEditingArray answered {set} for {t.Key})";
                    }
                }
                int fatal = 0, errors = 0, warnings = 0, info = 0; string log = "";
                var one = Convert.ToInt32(m.DatabaseTables.ApplyEditedTables(true, ref fatal, ref errors, ref warnings, ref info, ref log));
                EditableTables.KeepUnits(m, before);
                if (one == 0 && fatal == 0 && errors == 0) return null;
                try { m.DatabaseTables.CancelTableEditing(); } catch { /* nothing more to undo */ }
                return $"refused (ApplyEditedTables answered {one}, {errors} errors) {EditableTables.LogCut(log ?? "", 200)}".TrimEnd();
            });
        }, wholeRefused);
        applies = count;
        return refused.Select(r => $"{r.Item.Key}: {r.Why}").ToList();
    }

    /// <summary>
    /// The parts <see cref="ApplyInParts"/> tries, as plain data: <paramref name="apply"/> gives null when a part goes
    /// in, or why not. A refused part is halved until the one item it refuses, which comes back with its reason, in
    /// the items' order.
    /// </summary>
    internal static List<(T Item, string Why)> InParts<T>(IReadOnlyList<T> items, Func<IReadOnlyList<T>, string?> apply, bool wholeRefused = false)
    {
        var refused = new List<(T, string)>();
        void Try(IReadOnlyList<T> part, string? knownWhy)
        {
            if (part.Count == 0) return;
            var why = knownWhy ?? apply(part);
            if (why is null) return;
            if (part.Count == 1) { refused.Add((part[0], why)); return; }
            var half = part.Count / 2;
            Try(part.Take(half).ToList(), null);
            Try(part.Skip(half).ToList(), null);
        }
        if (wholeRefused && items.Count > 1) Try(items, "refused as a whole");
        else Try(items, null);
        return refused;
    }

    /// <summary>The file's tables <see cref="Build"/> makes through the API (and <see cref="BuildStrips"/> through SAFE's strip
    /// table): <see cref="ImportRest"/> leaves them out.</summary>
    internal static readonly HashSet<string> BuiltByApi = new(StringComparer.OrdinalIgnoreCase)
    {
        "PROGRAM CONTROL",
        "MATERIAL PROPERTIES - GENERAL", "MATERIAL PROPERTIES - BASIC MECHANICAL PROPERTIES", "MATERIAL PROPERTIES - CONCRETE DATA",
        "MATERIAL PROPERTIES - REBAR DATA", "MATERIAL PROPERTIES - TENDON DATA", "MATERIAL PROPERTIES - STEEL DATA",
        "SLAB PROPERTY DEFINITIONS", "FRAME SECTION PROPERTY DEFINITIONS - CONCRETE RECTANGULAR", "FRAME SECTION PROPERTY DEFINITIONS - CONCRETE CIRCLE",
        "WALL PROPERTY DEFINITIONS - SPECIFIED", "POINT OBJECT CONNECTIVITY", "BEAM OBJECT CONNECTIVITY", "COLUMN OBJECT CONNECTIVITY",
        "WALL OBJECT CONNECTIVITY", "FLOOR OBJECT CONNECTIVITY", "FRAME ASSIGNMENTS - SECTION PROPERTIES", "AREA ASSIGNMENTS - SECTION PROPERTIES",
        "JOINT ASSIGNMENTS - RESTRAINTS", "LOAD PATTERN DEFINITIONS", "AREA LOAD ASSIGNMENTS - UNIFORM", "FRAME LOADS ASSIGNMENTS - DISTRIBUTED",
        "LOAD COMBINATION DEFINITIONS", "STRIP OBJECT CONNECTIVITY",
    };

    /// <summary>The file's other tables as they go in after the API build, and those that cannot, each named with why.</summary>
    internal sealed record RestPlan(List<(string Table, List<Dictionary<string, string>> Rows)> Tables, List<string> NotTaken);

    /// <summary>
    /// What of the file <see cref="ImportRest"/> puts in after <see cref="Build"/>: every table the build does not make
    /// (<see cref="BuiltByApi"/>), in the file's order. The build gives frames and areas the file's names, so their rows
    /// go in as they are; it gives points SAFE's own numbers, so a row that names a point (a joint's assignments and loads,
    /// a group's point) is given the name of the built point at the file's coordinates of that point
    /// (<paramref name="built"/>). A row whose point was not built, and an object table whose rows are made of the file's
    /// points (null areas, tendons, dimension lines, rebar), cannot go in: each is named, never dropped. Ehab's SAFE 20.1
    /// field test (0.4.109, 2026-12-05): the one import of every table was refused, the model was built through the API,
    /// and every other table of the file was lost with no word (Miscellaneous Options' Bounding Plane came back No).
    /// </summary>
    internal static RestPlan PlanRest(string f2kText, IReadOnlyList<PointRow> built)
    {
        var file = CsiTableText.Parse(f2kText);
        var at = Rows(file, "POINT OBJECT CONNECTIVITY").GroupBy(r => r.GetValueOrDefault("UniqueName") ?? "", StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => (X: N(g.First(), "X", double.NaN), Y: N(g.First(), "Y", double.NaN), Z: N(g.First(), "Z", double.NaN)), StringComparer.OrdinalIgnoreCase);
        static bool Near(double a, double b) => Math.Abs(a - b) <= 1e-4 + 1e-7 * Math.Abs(a);
        string? Built(string filePoint) =>
            at.TryGetValue(filePoint.Trim(), out var p) ? built.FirstOrDefault(b => Near(b.X, p.X) && Near(b.Y, p.Y) && Near(b.Z, p.Z))?.Name : null;
        var tables = new List<(string, List<Dictionary<string, string>>)>();
        var notTaken = new List<string>();
        static string Rows_(int n) => $"{n} row{(n == 1 ? "" : "s")}";
        foreach (var (table, rows) in file)
        {
            if (rows.Count == 0 || BuiltByApi.Contains(table)) continue;
            if (MadeOfPoints(table, rows)) { notTaken.Add($"{table} ({Rows_(rows.Count)}): its rows are made of the file's points, which the API build numbers its own way"); continue; }
            var joint = table.StartsWith("JOINT ", StringComparison.OrdinalIgnoreCase);
            var kept = new List<Dictionary<string, string>>();
            var lost = 0;
            foreach (var row in rows)
            {
                var field = joint ? "UniqueName" : GroupPointRow(row) ? "Object Unique Name" : null;
                if (field is null) { kept.Add(row); continue; }
                if (row.GetValueOrDefault(field) is { } name && Built(name) is { } own)
                    kept.Add(new Dictionary<string, string>(row, StringComparer.OrdinalIgnoreCase) { [field] = own });
                else lost++;
            }
            if (lost > 0) notTaken.Add($"{table} ({Rows_(lost)}): no point of the built model is where the file's point is");
            if (kept.Count > 0) tables.Add((table, kept));
        }
        return new RestPlan(tables, notTaken);
    }

    /// <summary>An object table whose rows name the file's points as the object's own (UniquePt1..., Point), not a joint's
    /// assignment: it would make the object on other points.</summary>
    internal static bool MadeOfPoints(string table, IEnumerable<Dictionary<string, string>> rows) =>
        !table.StartsWith("JOINT ", StringComparison.OrdinalIgnoreCase)
        && (table.Contains("OBJECT CONNECTIVITY", StringComparison.OrdinalIgnoreCase) || table.Contains("OBJECT GEOMETRY", StringComparison.OrdinalIgnoreCase)
            || table.Contains("DISCRETIZED POINTS", StringComparison.OrdinalIgnoreCase)
            || rows.SelectMany(r => r.Keys).Any(k => k.StartsWith("UniquePt", StringComparison.OrdinalIgnoreCase) || k.Equals("Point", StringComparison.OrdinalIgnoreCase)));

    /// <summary>A group's row that names a point ("Object Type"=Point or Joint), by the file's number.</summary>
    internal static bool GroupPointRow(Dictionary<string, string> row) =>
        row.GetValueOrDefault("Object Type") is { } type && (type.Equals("Point", StringComparison.OrdinalIgnoreCase) || type.Equals("Joint", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// After <see cref="Build"/>, the file's other tables (<see cref="PlanRest"/>) go in, in parts (<see cref="ApplyInParts"/>), in the file's
    /// order: grids, load cases, mass source, analysis and design options, preferences, overwrites, the frames' and
    /// floors' own assignments, joint loads... Each table the program refuses is named with its log, each it has no such
    /// table for or does not import is left to it, and what cannot be placed is named (Ehab 2026-12-07).
    /// </summary>
    public static JsonObject ImportRest(ICsiLink e, string f2kText)
    {
        var plan = PlanRest(f2kText, e.Points());
        var program = e.Program.Name;
        var staged = new List<Staged>();
        object? before = null;
        var result = (JsonObject)e.Raw("put in the file's other tables", m =>
        {
            int n = 0; string[] keys = [], names = []; int[] import = []; bool[] empty = [];
            var listed = Convert.ToInt32(m.DatabaseTables.GetAllTables(ref n, ref keys, ref names, ref import, ref empty));
            if (listed != 0) throw new EtabsException($"{program} refused to list its tables (GetAllTables answered {listed}), so the file's other tables cannot go in.");
            keys ??= []; import ??= [];
            var byName = new Dictionary<string, (string Key, int Import)>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < keys.Length; i++) byName.TryAdd(keys[i] ?? "", (keys[i] ?? "", i < import.Length ? import[i] : 0));
            var refused = new JsonArray(); var leftOut = new JsonArray(); var notThere = new JsonArray();
            before = EditableTables.PresentUnits(m);
            foreach (var (table, rows) in plan.Tables)
            {
                // A table the program has not, or does not import (its own summaries and lists), is its own to make.
                if (!byName.TryGetValue(table, out var have) || have.Import < 2) { notThere.Add(table); continue; }
                int version = 0, count = 0; string[] fieldKeys = [], fieldNames = [], about = [], units = []; bool[] importable = [];
                m.DatabaseTables.GetAllFieldsInTable(have.Key, ref version, ref count, ref fieldKeys, ref fieldNames, ref about, ref units, ref importable);
                fieldKeys ??= [];
                var map = new List<(string From, string To)>();
                foreach (var w in rows.SelectMany(r => r.Keys).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    var to = FieldKeyOf(fieldKeys, fieldNames ?? [], w);
                    if (to is null) leftOut.Add($"{have.Key}: {w}"); else map.Add((w, to));
                }
                if (map.Count == 0) { refused.Add($"{have.Key}: {program} has none of its fields"); continue; }
                var fields = map.Select(x => x.To).ToArray();
                var data = rows.SelectMany(r => map.Select(x => r.GetValueOrDefault(x.From) ?? "")).ToArray();
                staged.Add(new Staged(have.Key, fields, rows.Count, data));
            }
            return new JsonObject
            {
                ["taken"] = new JsonArray(), ["refused"] = refused, ["not_taken"] = new JsonArray(plan.NotTaken.Select(x => (JsonNode)x).ToArray()),
                ["not_in_program"] = notThere, ["fields_left_out"] = leftOut,
            };
        })!;
        // The tables go in in parts, not one at a time: one apply when the program takes them all, and each refused one
        // still named with its log. One at a time, SAFE 20.1 takes about a minute an apply (Ehab 2026-12-14, F10).
        var notIn = ApplyInParts(e, "import the file's other tables", staged, before, wholeRefused: false, out var applies);
        var refusedKeys = new HashSet<string>(notIn.Select(r => r[..r.IndexOf(": ", StringComparison.Ordinal)]), StringComparer.OrdinalIgnoreCase);
        var taken = (JsonArray)result["taken"]!;
        foreach (var t in staged.Where(t => !refusedKeys.Contains(t.Key))) taken.Add($"{t.Key} ({t.Rows})");
        var refusedAll = (JsonArray)result["refused"]!;
        foreach (var r in notIn) refusedAll.Add(r);
        result["applies"] = applies;
        return result;
    }

    /// <summary>
    /// What a table import did, verdict first: the report cut the whole answer at its table list and the import's own
    /// log never showed (colleague's SAFE field test, 0.4.110, 2026-12-05).
    /// </summary>
    internal static string ImportVerdict(JsonObject? tables)
    {
        if (tables is null) return "(no import)";
        var o = new JsonObject();
        foreach (var k in new[] { "error", "applied", "fatal", "errors", "warnings", "objects", "of_the_file", "one_by_one_refused", "log", "not_importable", "fields_left_out", "not_in_program", "started_again" })
            if (tables[k] is { } v) o[k] = v.DeepClone();
        if (tables["tables"] is JsonArray sent) o["tables_sent"] = sent.Count;
        return o.ToJsonString();
    }

    /// <summary>
    /// The table field a file's field goes into. A .f2k names its fields as the program shows them ("Slab Thickness",
    /// "Strip Start Point"); SetTableForEditingArray takes the field keys ("Thickness", "StartPoint"). SAFE 23.1 left
    /// out every such field when only the keys were matched, and took the floors with no section (tester's SAFE field
    /// test on 0.4.69). So the shown names come first, then the keys, then both without spaces.
    /// </summary>
    internal static string? FieldKeyOf(IReadOnlyList<string> keys, IReadOnlyList<string> names, string field)
    {
        string? By(Func<string, string, bool> same)
        {
            for (var i = 0; i < keys.Count; i++)
                if (keys[i] is { Length: > 0 } key && ((i < names.Count && names[i] is { } shown && same(shown, field)) || same(key, field))) return key;
            return null;
        }
        return By((a, b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
            ?? By((a, b) => string.Equals(Plain(a), Plain(b), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Builds what the file holds; the answer counts it the way save_safe_file does, with what was left out.</summary>
    public static JsonObject Build(ICsiLink e, string f2kText)
    {
        var t = CsiTableText.Parse(f2kText);
        var notes = new JsonArray();

        // ---- materials ----
        var mechanical = ByName(t, "MATERIAL PROPERTIES - BASIC MECHANICAL PROPERTIES", "Material");
        var concrete = ByName(t, "MATERIAL PROPERTIES - CONCRETE DATA", "Material");
        var strength = ByName(t, "MATERIAL PROPERTIES - REBAR DATA", "Material");
        foreach (var (k, v) in ByName(t, "MATERIAL PROPERTIES - TENDON DATA", "Material")) strength.TryAdd(k, v);
        foreach (var (k, v) in ByName(t, "MATERIAL PROPERTIES - STEEL DATA", "Material")) strength.TryAdd(k, v);
        var have = e.Materials().ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var row in Rows(t, "MATERIAL PROPERTIES - GENERAL"))
        {
            var name = row.GetValueOrDefault("Material") ?? "";
            if (name.Length == 0 || have.Contains(name)) continue;
            var type = (row.GetValueOrDefault("Type") ?? "").ToLowerInvariant() switch { "concrete" => "concrete", "rebar" or "tendon" => "rebar", "steel" => "steel", _ => "other" };
            var m = mechanical.GetValueOrDefault(name);
            var args = new JsonObject
            {
                ["name"] = name, ["type"] = type, ["elastic_modulus"] = N(m, "E1", type == "concrete" ? 25e6 : 2e8),
                ["poisson"] = N(m, "U12", type == "concrete" ? 0.2 : 0.3), ["thermal"] = N(m, "A1", 1e-5), ["unit_weight"] = N(m, "UnitWeight", 0),
            };
            if (concrete.TryGetValue(name, out var c)) args["fc"] = N(c, "Fc", 0);
            if (strength.TryGetValue(name, out var r)) { args["fy"] = N(r, "Fy", 0); args["fu"] = N(r, "Fu", 0); }
            Run(e, Sap2000.SapTools.All, "add_material", args);
        }

        // ---- properties ----
        foreach (var row in Rows(t, "SLAB PROPERTY DEFINITIONS"))
        {
            var kind = (row.GetValueOrDefault("Property Type") ?? "slab").ToLowerInvariant() switch { "drop" => "drop", "mat" => "mat", "footing" => "footing", "ribbed" => "ribbed", "waffle" => "waffle", _ => "slab" };
            Run(e, SafeTools.All, "add_slab_section", new JsonObject
            {
                ["name"] = row.GetValueOrDefault("Name"), ["type"] = kind, ["material"] = row.GetValueOrDefault("Material"),
                ["thickness"] = N(row, "Slab Thickness", 0.2), ["thick_plate"] = string.Equals(row.GetValueOrDefault("Modeling Type"), "Shell-Thick", StringComparison.OrdinalIgnoreCase),
            });
        }
        var refusedSections = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in Rows(t, "FRAME SECTION PROPERTY DEFINITIONS - CONCRETE RECTANGULAR"))
            Section(e, "add_frame_section", new JsonObject
            {
                ["name"] = row.GetValueOrDefault("Name"), ["shape"] = "rectangle", ["material"] = row.GetValueOrDefault("Material"),
                ["depth"] = N(row, "Depth", 0.6), ["width"] = N(row, "Width", 0.3),
            }, notes, refusedSections);
        foreach (var row in Rows(t, "FRAME SECTION PROPERTY DEFINITIONS - CONCRETE CIRCLE"))
            Section(e, "add_frame_section", new JsonObject { ["name"] = row.GetValueOrDefault("Name"), ["shape"] = "circle", ["material"] = row.GetValueOrDefault("Material"), ["diameter"] = N(row, "Diameter", 0.5) }, notes, refusedSections);
        foreach (var row in Rows(t, "FRAME SECTION PROPERTY DEFINITIONS - STEEL I/WIDE FLANGE"))
            notes.Add($"The steel section {row.GetValueOrDefault("Name")} was not defined (only concrete rectangles and circles are built through the API); its frames take the first frame section.");
        var walls = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in Rows(t, "WALL PROPERTY DEFINITIONS - SPECIFIED"))
        {
            var name = row.GetValueOrDefault("Name") ?? "";
            var material = row.GetValueOrDefault("Material") ?? "";
            var thickness = N(row, "Wall Thickness", 0.2);
            try
            {
                e.Raw("define a wall property", m => { Ok(m.PropArea.SetWall(name, 1, 1, material, thickness, -1, "", ""), $"define the wall property {name}"); return null; });
                walls[name] = name;
            }
            catch (Exception ex) when (ex is EtabsException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or MissingMethodException)
            {
                // A wall still stands on a slab property of its thickness: what it carries is the same.
                var stand = name + "-SLAB";
                Run(e, SafeTools.All, "add_slab_section", new JsonObject { ["name"] = stand, ["type"] = "slab", ["material"] = material, ["thickness"] = thickness });
                walls[name] = stand;
                notes.Add($"The wall property {name} could not be defined through the API ({ex.Message}); its walls carry the slab property {stand}.");
            }
        }

        // ---- objects ----
        var points = Rows(t, "POINT OBJECT CONNECTIVITY").ToDictionary(r => r.GetValueOrDefault("UniqueName") ?? "",
            r => (X: N(r, "X", 0), Y: N(r, "Y", 0), Z: N(r, "Z", 0)), StringComparer.OrdinalIgnoreCase);
        (double X, double Y, double Z) P(Dictionary<string, string> row, string key) =>
            points.TryGetValue(row.GetValueOrDefault(key) ?? "", out var p) ? p : throw new EtabsException($"The .f2k names point {row.GetValueOrDefault(key)}, which it does not list.");
        var frameSection = Assignments(t, "FRAME ASSIGNMENTS - SECTION PROPERTIES", "UniqueName", "Section Property");
        var areaSection = Assignments(t, "AREA ASSIGNMENTS - SECTION PROPERTIES", "UniqueName", "Section Property");
        var firstFrame = e.FrameSections().FirstOrDefault(x => !refusedSections.Contains(x)) ?? "";
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        int beams = 0, columns = 0, wallCount = 0, slabs = 0;
        foreach (var (table, isColumn) in new[] { ("BEAM OBJECT CONNECTIVITY", false), ("COLUMN OBJECT CONNECTIVITY", true) })
            foreach (var row in Rows(t, table))
            {
                var name = row.GetValueOrDefault("Unique Name") ?? "";
                var (i, j) = (P(row, "UniquePtI"), P(row, "UniquePtJ"));
                var section = frameSection.GetValueOrDefault(name, firstFrame);
                if (refusedSections.Contains(section)) section = firstFrame;
                Rename(e, "FrameObj", AddFrame(e, name, i, j, section), name, names);
                if (isColumn) columns++; else beams++;
            }
        List<(double X, double Y, double Z)> Corners(Dictionary<string, string> row) =>
            Enumerable.Range(1, 64).Select(k => "UniquePt" + k.ToString(CultureInfo.InvariantCulture)).TakeWhile(row.ContainsKey).Select(k => P(row, k)).ToList();
        foreach (var row in Rows(t, "WALL OBJECT CONNECTIVITY"))
        {
            var name = row.GetValueOrDefault("UniqueName") ?? "";
            var corners = Corners(row);
            if (corners.Count < 3) { notes.Add($"The wall {name} has fewer than 3 points and was left out."); continue; }
            var property = walls.GetValueOrDefault(areaSection.GetValueOrDefault(name, "")) ?? walls.Values.FirstOrDefault() ?? e.AreaSections().FirstOrDefault() ?? "";
            Rename(e, "AreaObj", e.AddArea(corners, property), name, names);
            wallCount++;
        }
        var firstSlab = e.AreaSections().FirstOrDefault() ?? "";
        var refusedFloors = new JsonArray();
        foreach (var row in Rows(t, "FLOOR OBJECT CONNECTIVITY"))
        {
            var name = row.GetValueOrDefault("Unique Name") ?? "";
            var corners = Corners(row);
            if (corners.Count < 3) { notes.Add($"The area {name} has fewer than 3 points and was left out."); continue; }
            var section = areaSection.GetValueOrDefault(name, firstSlab);
            string made;
            try { made = AddArea(e, corners, section); }
            catch (EtabsException ex)
            {
                // Said with what the program has, so the next report shows why (the section, the story levels).
                var why = "";
                try
                {
                    if (!e.AreaSections().Contains(section, StringComparer.OrdinalIgnoreCase)) why += $" The model has no area section {section} (it has {string.Join(", ", e.AreaSections().Take(20))}).";
                    why += LevelProblem(e.Stories(), corners[0].Z);
                }
                catch (EtabsException) { /* the first message is enough */ }
                // Noted and the build goes on: the colleague's SAFE 22.7/23.1 field test (0.4.110, 2026-12-05) lost the
                // whole SAFE part, its one-change saves included, to one refused floor. The objects that went in stay.
                refusedFloors.Add($"{ex.Message} (floor {name}, {corners.Count} corners at Z = {CsiTableText.Number(corners[0].Z)}).{why}");
                continue;
            }
            Rename(e, "AreaObj", made, name, names);
            slabs++;
        }

        // ---- supports, by where the file's restrained points are ----
        var supports = 0;
        var built = e.Points();
        foreach (var row in Rows(t, "JOINT ASSIGNMENTS - RESTRAINTS"))
        {
            if (!points.TryGetValue(row.GetValueOrDefault("UniqueName") ?? "", out var at)) continue;
            var point = built.FirstOrDefault(p => Math.Abs(p.X - at.X) < 1e-4 && Math.Abs(p.Y - at.Y) < 1e-4 && Math.Abs(p.Z - at.Z) < 1e-4);
            if (point is null) { notes.Add($"No point of the model is at the support {row.GetValueOrDefault("UniqueName")} ({at.X}, {at.Y}, {at.Z})."); continue; }
            e.SetRestraint(point.Name, new[] { "UX", "UY", "UZ", "RX", "RY", "RZ" }.Select(d => Yes(row, d)).ToArray());
            supports++;
        }

        // ---- loads ----
        var patterns = e.LoadPatterns().Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var row in Rows(t, "LOAD PATTERN DEFINITIONS"))
        {
            var name = row.GetValueOrDefault("Name") ?? "";
            if (name.Length == 0 || patterns.Contains(name)) continue;
            e.AddLoadPattern(name, PatternType(row.GetValueOrDefault("Type") ?? ""), N(row, "Self Weight Multiplier", 0));
            patterns.Add(name);
        }
        var loads = 0;
        foreach (var row in Rows(t, "AREA LOAD ASSIGNMENTS - UNIFORM"))
        {
            var area = row.GetValueOrDefault("UniqueName") ?? "";
            var named = names.GetValueOrDefault(area);
            if (named is null) { notes.Add($"The surface load on {area} was left out: the area was not built."); continue; }
            e.SetAreaLoad(named, row.GetValueOrDefault("Load Pattern") ?? "", N(row, "Load", 0), false);
            loads++;
        }
        foreach (var row in Rows(t, "FRAME LOADS ASSIGNMENTS - DISTRIBUTED"))
        {
            var frame = row.GetValueOrDefault("UniqueName") ?? "";
            var named = names.GetValueOrDefault(frame);
            if (named is null) { notes.Add($"The line load on {frame} was left out: the beam was not built."); continue; }
            e.SetFrameLoad(named, row.GetValueOrDefault("Load Pattern") ?? "", N(row, "Force A", 0), false);
            loads++;
        }
        var pointLoads = Rows(t, "JOINT LOADS ASSIGNMENTS - FORCE").Count();
        if (pointLoads > 0) notes.Add($"{pointLoads} point load(s) of the file were left out: they go in through SAFE's own import of the file.");
        var cases = e.LoadCases().Concat(e.Combos()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var combos = 0;
        foreach (var combo in Rows(t, "LOAD COMBINATION DEFINITIONS").GroupBy(r => r.GetValueOrDefault("Name") ?? "", StringComparer.OrdinalIgnoreCase).Where(g => g.Key.Length > 0))
        {
            var items = combo.Select(r => (Case: r.GetValueOrDefault("Load Name") ?? "", Factor: N(r, "SF", 1))).ToList();
            var missing = items.Where(x => !cases.Contains(x.Case)).Select(x => x.Case).ToList();
            if (missing.Count > 0) notes.Add($"The combination {combo.Key} leaves out {string.Join(", ", missing)}: SAFE has no such case.");
            var kept = items.Where(x => cases.Contains(x.Case)).ToList();
            if (kept.Count == 0) continue;
            e.AddCombo(combo.Key, kept);
            cases.Add(combo.Key);
            combos++;
        }
        var tendons = Rows(t, "TENDON OBJECT CONNECTIVITY").Select(r => r.GetValueOrDefault("Name")).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        if (tendons > 0) notes.Add($"{tendons} tendon(s) of the file were left out: SAFE's API has no call to draw a tendon; they go in through SAFE's own import of the file.");

        var openings = Rows(t, "NULL AREA OBJECT CONNECTIVITY").Count();
        if (openings > 0) notes.Add($"{openings} floor opening(s) of the file were left out: they go in through SAFE's own import of the file.");
        var punching = Rows(t, "CONCRETE SLAB DESIGN OVERWRITES - PUNCHING SHEAR - GENERAL").Count();
        if (punching > 0) notes.Add($"{punching} punching shear overwrite(s) of the file were left out: they go in through SAFE's own import of the file, or edit_table on SAFE's punching shear overwrite tables.");
        var strips = Rows(t, "STRIP OBJECT CONNECTIVITY").Select(r => r.GetValueOrDefault("Name")).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        e.Refresh();
        return new JsonObject
        {
            ["slabs"] = slabs, ["beams"] = beams, ["columns"] = columns, ["walls"] = wallCount, ["supports"] = supports,
            ["loads"] = loads, ["combinations"] = combos, ["strips_in_file"] = strips, ["tendons_in_file"] = tendons, ["notes"] = notes,
            ["refused_floors"] = refusedFloors,
        };
    }

    /// <summary>SAFE's table of design strips, which its API (cDesignStrip: read, rename, delete only) cannot draw.</summary>
    public const string StripTable = "Strip Object Connectivity";

    /// <summary>
    /// The file's design strips, one row per strip point, in the fields SAFE's strip table has (<paramref name="fields"/>,
    /// as SAFE lists them): each value goes to the first field named like it. Throws, naming SAFE's fields, when the
    /// table has no field for the strip's name or for a point's place, so the report shows what to match next time.
    /// </summary>
    public static List<Dictionary<string, string>> StripRows(string f2kText, IReadOnlyList<string> fields, Func<string, string, string, string>? pointAt = null)
    {
        string? Field(params string[] names) => FieldOf(fields, names);
        var name = NameField(fields);
        if (name is not null && Field("StartPoint", "StripStartPoint") is { } start && Field("EndPoint", "SegmentEndPoint") is { } end)
            return StripSegments(CsiTableText.Parse(f2kText), fields, name, start, end, pointAt);
        var x = Field("GlobalX", "X", "XCoord", "PointX");
        var y = Field("GlobalY", "Y", "YCoord", "PointY");
        if (name is null || x is null || y is null)
            throw new EtabsException($"SAFE's table '{StripTable}' has no field for {(name is null ? "the strip's name" : "a point's X and Y")}, so the strips cannot be written. Its fields: {string.Join(", ", fields)}.");
        var map = new (string? Field, string From)[]
        {
            (name, "Strip"), (Field("Layer", "StripLayer"), "Layer"), (Field("Point", "PointNumber", "PointNum", "PointOrder", "Order"), "Point"),
            (x, "GlobalX"), (y, "GlobalY"), (Field("GlobalZ", "Z", "ZCoord", "PointZ"), "GlobalZ"),
            (Field("WBLeft", "WidthBeforeLeft", "StartWidthLeft", "WidthLeftStart", "WidthLeft", "LeftWidth"), "WBLeft"),
            (Field("WBRight", "WidthBeforeRight", "StartWidthRight", "WidthRightStart", "WidthRight", "RightWidth"), "WBRight"),
            (Field("WALeft", "WidthAfterLeft", "EndWidthLeft", "WidthLeftEnd"), "WALeft"),
            (Field("WARight", "WidthAfterRight", "EndWidthRight", "WidthRightEnd"), "WARight"),
            (Field("AutoWiden", "AutoWidening"), "AutoWiden"),
        };
        var rows = new List<Dictionary<string, string>>();
        foreach (var row in StripPoints(CsiTableText.Parse(f2kText)))
        {
            var r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (field, from) in map)
                if (field is not null && !r.ContainsKey(field) && row.TryGetValue(from, out var v)) r[field] = from == "GlobalZ" && v.Length == 0 ? "0" : v;
            rows.Add(r);
        }
        return rows;
    }

    /// <summary>
    /// The file's strips one row per segment, for a strip table whose rows name point objects (SAFE 20's and SAFE 23.1's:
    /// Name, NumSegs, StartPoint, EndPoint, WStartLeft, WStartRight, WEndLeft, WEndRight, AutoWiden, Layer; tester's
    /// SAFE field test on 0.4.69). Each point is the program's point at the file's point's place (<paramref name="pointAt"/>
    /// with X, Y, Z), or the file's own name when no such call is given.
    /// </summary>
    private static List<Dictionary<string, string>> StripSegments(Dictionary<string, List<Dictionary<string, string>>> t, IReadOnlyList<string> fields,
        string name, string start, string end, Func<string, string, string, string>? pointAt)
    {
        string? Field(params string[] names) => FieldOf(fields, names);
        var points = Rows(t, "POINT OBJECT CONNECTIVITY").GroupBy(r => r.GetValueOrDefault("UniqueName") ?? "", StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var placed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string Point(string strip, string point)
        {
            if (pointAt is null) return point;
            if (placed.TryGetValue(point, out var known)) return known;
            if (!points.TryGetValue(point, out var p)) throw new EtabsException($"The strip {strip} names point {point}, which the file does not list.");
            return placed[point] = pointAt(p.GetValueOrDefault("X") ?? "0", p.GetValueOrDefault("Y") ?? "0", p.GetValueOrDefault("Z") ?? "0");
        }
        var map = new (string? Field, string From)[]
        {
            (Field("NumSegs", "NumberSegments"), "Number Segments"),
            (Field("WStartLeft", "StartWidthLeft"), "Start Width Left"), (Field("WStartRight", "StartWidthRight"), "Start Width Right"),
            (Field("WEndLeft", "EndWidthLeft"), "End Width Left"), (Field("WEndRight", "EndWidthRight"), "End Width Right"),
            (Field("AutoWiden", "AutoWidening"), "Auto Widen"), (Field("Layer", "StripLayer"), "Layer"),
        };
        var rows = new List<Dictionary<string, string>>();
        foreach (var row in Rows(t, "STRIP OBJECT CONNECTIVITY"))
        {
            var strip = row.GetValueOrDefault("Name") ?? "";
            if (strip.Length == 0) continue;
            var r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [name] = strip,
                [start] = Point(strip, row.GetValueOrDefault("Strip Start Point") ?? ""),
                [end] = Point(strip, row.GetValueOrDefault("Segment End Point") ?? ""),
            };
            foreach (var (field, from) in map)
                if (field is not null && !r.ContainsKey(field) && row.TryGetValue(from, out var v)) r[field] = v;
            rows.Add(r);
        }
        return rows;
    }

    /// <summary>
    /// The file's strips one row per strip point (Strip, Layer, Point, GlobalX, GlobalY, GlobalZ and the widths before and
    /// after the point), from SAFE 20's "Strip Object Connectivity", whose rows name point objects.
    /// </summary>
    public static List<Dictionary<string, string>> StripPoints(Dictionary<string, List<Dictionary<string, string>>> t)
    {
        var points = Rows(t, "POINT OBJECT CONNECTIVITY").GroupBy(r => r.GetValueOrDefault("UniqueName") ?? "", StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var list = new List<Dictionary<string, string>>();
        foreach (var strip in Rows(t, "STRIP OBJECT CONNECTIVITY").GroupBy(r => r.GetValueOrDefault("Name") ?? "", StringComparer.OrdinalIgnoreCase).Where(g => g.Key.Length > 0))
        {
            var first = strip.First();
            var layer = first.GetValueOrDefault("Layer") ?? "A";
            var places = new List<(string Point, string Left, string Right)> { (first.GetValueOrDefault("Strip Start Point") ?? "", first.GetValueOrDefault("Start Width Left") ?? "", first.GetValueOrDefault("Start Width Right") ?? "") };
            places.AddRange(strip.Select(r => (r.GetValueOrDefault("Segment End Point") ?? "", r.GetValueOrDefault("End Width Left") ?? "", r.GetValueOrDefault("End Width Right") ?? "")));
            var n = 0;
            foreach (var (point, left, right) in places)
            {
                if (!points.TryGetValue(point, out var p)) throw new EtabsException($"The strip {strip.Key} names point {point}, which the file does not list.");
                n++;
                list.Add(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Strip"] = strip.Key, ["Layer"] = layer, ["Point"] = n.ToString(CultureInfo.InvariantCulture),
                    ["GlobalX"] = p.GetValueOrDefault("X") ?? "0", ["GlobalY"] = p.GetValueOrDefault("Y") ?? "0", ["GlobalZ"] = p.GetValueOrDefault("Z") ?? "0",
                    ["WBLeft"] = left, ["WBRight"] = right, ["WALeft"] = left, ["WARight"] = right, ["AutoWiden"] = first.GetValueOrDefault("Auto Widen") ?? "No",
                });
            }
        }
        return list;
    }

    private static Dictionary<string, Dictionary<string, string>> ByName(Dictionary<string, List<Dictionary<string, string>>> tables, string table, string key) =>
        Rows(tables, table).Where(r => r.ContainsKey(key)).GroupBy(r => r[key], StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

    private static string? FieldOf(IReadOnlyList<string> fields, params string[] names) =>
        names.Select(n => fields.FirstOrDefault(f => string.Equals(Plain(f), Plain(n), StringComparison.OrdinalIgnoreCase))).FirstOrDefault(f => f is not null);

    private static double Num(string text) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;

    /// <summary>The strip table's field for the strip's name.</summary>
    public static string? NameField(IReadOnlyList<string> fields) => FieldOf(fields, "Name", "Strip", "StripName", "Label");

    /// <summary>A field name without spaces, dashes or the like, to match "WB Left" with "WBLeft".</summary>
    private static string Plain(string field) => new(field.Where(char.IsLetterOrDigit).ToArray());

    /// <summary>
    /// Puts the file's design strips into SAFE through its strip table (<see cref="EditableTables.Put"/>), and gives how
    /// many SAFE then lists. The table's fields are read from SAFE first: the names differ between versions.
    /// </summary>
    public static int BuildStrips(ICsiLink e, string f2kText)
    {
        var fields = (string[])(e.Raw($"read the fields of {StripTable}", m =>
        {
            int version = 0, n = 0; string[] keys = [], names = [], about = [], units = []; bool[] importable = [];
            var answer = Convert.ToInt32(m.DatabaseTables.GetAllFieldsInTable(StripTable, ref version, ref n, ref keys, ref names, ref about, ref units, ref importable), CultureInfo.InvariantCulture);
            if (answer != 0 || keys is not { Length: > 0 }) throw new EtabsException($"SAFE gave no fields for its table '{StripTable}' (it answered {answer}).");
            return keys;
        }) ?? Array.Empty<string>());
        // Strips that came in with the file's tables (ImportTables) are not put in twice.
        var file = Rows(CsiTableText.Parse(f2kText), "STRIP OBJECT CONNECTIVITY").Select(r => r.GetValueOrDefault("Name") ?? "").Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        var already = Convert.ToInt32(e.Raw("count the design strips", m => { int n = 0; string[] names = []; m.DesignConcreteSlab.DesignStrip.GetNameList(ref n, ref names); return n; }), CultureInfo.InvariantCulture);
        if (file > 0 && already >= file) return already;
        var rows = StripRows(f2kText, fields, (x, y, z) => Convert.ToString(e.Raw($"the point at {x}, {y}, {z}", m =>
        {
            string point = "";
            var answer = Convert.ToInt32(m.PointObj.AddCartesian(Num(x), Num(y), Num(z), ref point, "", "Global", false, 0), CultureInfo.InvariantCulture);
            if (answer != 0 || string.IsNullOrEmpty(point)) throw new EtabsException($"SAFE gave no point at {x}, {y}, {z} for a strip (it answered {answer}).");
            return point;
        }), CultureInfo.InvariantCulture) ?? "");
        if (rows.Count == 0) return 0;
        EditableTables.Put(e, StripTable, NameField(fields)!, rows, "put in the design strips");
        return Convert.ToInt32(e.Raw("count the design strips", m => { int n = 0; string[] names = []; m.DesignConcreteSlab.DesignStrip.GetNameList(ref n, ref names); return n; }), CultureInfo.InvariantCulture);
    }

    /// <summary>The beams, columns, walls and floors the file holds (what Build would draw).</summary>
    public static int ObjectCount(string f2kText)
    {
        var t = CsiTableText.Parse(f2kText);
        return new[] { "BEAM OBJECT CONNECTIVITY", "COLUMN OBJECT CONNECTIVITY", "WALL OBJECT CONNECTIVITY", "FLOOR OBJECT CONNECTIVITY" }.Sum(x => Rows(t, x).Count());
    }

    private static IEnumerable<Dictionary<string, string>> Rows(Dictionary<string, List<Dictionary<string, string>>> tables, string name) =>
        tables.TryGetValue(name, out var rows) ? rows : [];

    private static Dictionary<string, string> Assignments(Dictionary<string, List<Dictionary<string, string>>> tables, string table, string key, string value) =>
        Rows(tables, table).Where(r => r.ContainsKey(key) && r.ContainsKey(value)).GroupBy(r => r[key], StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Last()[value], StringComparer.OrdinalIgnoreCase);

    private static double N(Dictionary<string, string>? row, string key, double fallback) =>
        row is not null && row.TryGetValue(key, out var text) && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : fallback;

    private static bool Yes(Dictionary<string, string> row, string key) => string.Equals(row.GetValueOrDefault(key), "Yes", StringComparison.OrdinalIgnoreCase);

    /// <summary>A .f2k pattern type ("SUPER DEAD") as the link names it ("Super Dead"); one it does not know is Other.</summary>
    public static string PatternType(string f2k)
    {
        var known = EtabsWords.PatternTypes.FirstOrDefault(p => string.Equals(p.Name, f2k.Trim(), StringComparison.OrdinalIgnoreCase)).Name;
        return known ?? "Other";
    }

    private static void Run(ICsiLink e, IReadOnlyList<Tool> from, string tool, JsonObject args)
    {
        var was = Sap2000.SapTools.Refuser;
        Sap2000.SapTools.Refuser = e is MemoryEtabs or OfflineEtabs ? was : e.Program.Name;
        try { from.First(x => x.Name == tool).Run(JsonSerializer.SerializeToElement(args), e); }
        catch (EtabsException ex) when (ex.Message.Contains("already", StringComparison.OrdinalIgnoreCase)) { /* kept as it is */ }
        finally { Sap2000.SapTools.Refuser = was; }
    }

    /// <summary>
    /// A section the build needs but the program refused, or one with no size: said in the notes, and the build goes on
    /// (its frames take another section) instead of stopping. SAFE 20.1 stopped the whole build on CPM-TRAP, a trapezoid
    /// written as a 0 by 0 rectangle (tester's SAFE-only field test, 0.4.76, 2026-11-28).
    /// </summary>
    private static bool Section(ICsiLink e, string tool, JsonObject args, JsonArray notes, HashSet<string> refused)
    {
        var name = args["name"]?.ToString() ?? "";
        foreach (var size in new[] { "depth", "width", "diameter" })
            if (args[size] is JsonValue v && v.TryGetValue<double>(out var d) && d <= 0)
            {
                notes.Add($"The frame section {name} has no {size} in the file, so it was not defined; its frames take another section.");
                refused.Add(name);
                return false;
            }
        try { Run(e, Sap2000.SapTools.All, tool, args); return true; }
        catch (EtabsException ex)
        {
            notes.Add($"The frame section {name} was not defined ({ex.Message}); its frames take another section.");
            refused.Add(name);
            return false;
        }
    }

    /// <summary>
    /// An area by its corners; when the program refuses that, by its points first (PointObj.AddCartesian), then
    /// AreaObj.AddByPoint, as <see cref="AddFrame"/> does for frames. SAFE 20.1 refused the Modeler's floors at
    /// Z = 3.2 by coordinates although its story was there and S200 was defined, while the beams at the same level went
    /// in by their points (colleague's SAFE-only field test, 0.4.106, 2026-12-05). The first refusal stands when this
    /// way is refused too.
    /// </summary>
    internal static string AddArea(ICsiLink e, IReadOnlyList<(double X, double Y, double Z)> corners, string section)
    {
        try { return e.AddArea(corners, section); }
        catch (EtabsException first)
        {
            string? made = null;
            string? second = null;
            try
            {
                made = e.Raw("add an area by its points", m =>
                {
                    object model = m;
                    var points = corners.Select(p =>
                    {
                        var call = ApiCall.Must(model, "PointObj.AddCartesian", CsiTools.D(("x", p.X), ("y", p.Y), ("z", p.Z)), "add a point");
                        return ApiCall.Value(call, "Name")?.ToString() ?? throw new EtabsException("the program gave the point no name");
                    }).ToArray();
                    string name = "";
                    var answer = Convert.ToInt32(m.AreaObj.AddByPoint(points.Length, ref points, ref name, section, ""), CultureInfo.InvariantCulture);
                    if (answer != 0 || string.IsNullOrEmpty(name)) throw new EtabsException($"AreaObj.AddByPoint answered {answer}");
                    // SAFE 20.1 answered 0 with a name and made no slab (Ehab, 2026-12-24, #784): only an area the program lists is there.
                    int n = 0;
                    string[] listed = [];
                    if (Convert.ToInt32(m.AreaObj.GetNameList(ref n, ref listed), CultureInfo.InvariantCulture) != 0 || listed is null || !listed.Contains(name, StringComparer.OrdinalIgnoreCase))
                        throw new EtabsException($"AreaObj.AddByPoint answered 0 and named the area {name}, but the model does not have it");
                    return (object?)name;
                }) as string;
            }
            catch (Exception ex) when (ex is EtabsException or ToolInputException or MissingMethodException or InvalidOperationException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { second = ex.Message; }
            if (!string.IsNullOrEmpty(made)) return made;
            throw new EtabsException(first.Message + (second is null ? "" : $" By its points too: {second}."));
        }
    }

    /// <summary>
    /// A frame by its two ends; when the program refuses that (SAFE 20.1 refused the Modeler's columns, tester's SAFE-only
    /// field test, 0.4.76), by two points first, then FrameObj.AddByPoint. Still refused: the message names the ends'
    /// levels against the stories and the units, so the next report shows why.
    /// </summary>
    internal static string AddFrame(ICsiLink e, string name, (double X, double Y, double Z) i, (double X, double Y, double Z) j, string section)
    {
        try { return e.AddFrame(i.X, i.Y, i.Z, j.X, j.Y, j.Z, section); }
        catch (EtabsException first)
        {
            string? made = null;
            try
            {
                made = e.Raw("add a frame by its points", m =>
                {
                    object model = m;
                    string P((double X, double Y, double Z) p)
                    {
                        var call = ApiCall.Must(model, "PointObj.AddCartesian", CsiTools.D(("x", p.X), ("y", p.Y), ("z", p.Z)), "add a point");
                        return ApiCall.Value(call, "Name")?.ToString() ?? throw new EtabsException("the program gave the point no name");
                    }
                    var (a, b) = (P(i), P(j));
                    var frame = ApiCall.Must(model, "FrameObj.AddByPoint", CsiTools.D(("Point1", a), ("Point2", b), ("PropName", section)), $"add a frame with section {section} by its points");
                    return (object?)(ApiCall.Value(frame, "Name")?.ToString() ?? "");
                }) as string;
            }
            catch (Exception ex) when (ex is EtabsException or ToolInputException or MissingMethodException or InvalidOperationException) { }
            if (!string.IsNullOrEmpty(made)) return made;
            var why = "";
            try
            {
                var info = e.Info();
                why = $" The model's stories: {string.Join(", ", e.Stories().Select(s => $"{s.Name} at {CsiTableText.Number(s.Elevation)} (height {CsiTableText.Number(s.Height)})"))}; units {info.Force}, {info.Length}.";
            }
            catch (EtabsException) { /* the first message is enough */ }
            throw new EtabsException($"{first.Message} (frame {name}, from Z = {CsiTableText.Number(i.Z)} to Z = {CsiTableText.Number(j.Z)}).{why}");
        }
    }

    /// <summary>
    /// Gives the object the file's name (FrameObj.ChangeName / AreaObj.ChangeName), so the loads and the checks find it;
    /// the program's own name stays when it says no. <paramref name="names"/> keeps which name each one ended up with.
    /// </summary>
    private static void Rename(ICsiLink e, string kind, string made, string wanted, Dictionary<string, string> names)
    {
        names[wanted] = made;
        if (wanted.Length == 0 || string.Equals(made, wanted, StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            var answer = e.Raw($"name {made} {wanted}", m => kind == "FrameObj" ? m.FrameObj.ChangeName(made, wanted) : m.AreaObj.ChangeName(made, wanted));
            if (Convert.ToInt32(answer, CultureInfo.InvariantCulture) == 0) names[wanted] = wanted;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { /* the program's name stands */ }
    }

    private static void Ok(object? answer, string what)
    {
        if (Convert.ToInt32(answer, CultureInfo.InvariantCulture) != 0) throw new EtabsException($"SAFE refused to {what}.");
    }
}
