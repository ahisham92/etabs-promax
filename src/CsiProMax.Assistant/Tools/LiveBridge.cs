using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.CsiTables;
using CsiProMax.Model;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// The Engine's own modelling tools (Define, Assign, Edit, Draw: about a hundred) on the model open in the program
/// itself. Until now they worked only on the Engine's own model, and in ETABS they refused, so the chat wrote new API
/// code each time for work CSI ProMax already does (Ahmed 2026-12-04: "why is it inside the AI tool itself although we
/// have the coding of modelling itself... I feel we already have the capabilities yet it is far").
///
/// How a call goes, all in the window that is open (its own licence, no second program, no text file imported:
/// Ahmed 2026-12-04, no extra licence and "no way to accept any loss"):
/// 1. The open model's editable tables are read once (ReadOpen) and read as CSI ProMax's model, as the Engine opens a
///    real SAP2000 or SAFE model (ETABS: from its own .e2k export).
/// 2. A tool that only reads answers from that model, and that is all.
/// 3. A tool that changes the model runs on it, as in the Engine. CSI ProMax's own writer gives the model's table rows
///    before the change and after it; what differs is exactly what the tool changed, since anything the reading or
///    writing itself changes is in both.
/// 4. Only those rows go into the open model's own tables, matched there field by field; the fields the tool did not
///    change (GUIDs, notes, fields CSI ProMax does not carry) and every other row stay as the program had them. The
///    model is saved first (asked each time, like edit_table: Ahmed 2026-11-25 "Ask me before each save"), the tables
///    go in in one apply, and they are read back: each changed or added row must be there and each removed row gone.
///
/// The same in ETABS, SAP2000 and SAFE (Ahmed 2026-12-04: "anything I ask for etabs should be for sap and safe as
/// well"). SAP2000 26 empties its load patterns on a refused import of "Load Pattern Definitions", so a change that
/// needs that table is refused there before anything is saved or written (MeshedDelta.NeverWritten).
/// </summary>
public static class LiveBridge
{
    /// <summary>The Engine's tools that are given to the chat in the programs through this link. Files, a new model and
    /// the Engine's own units and program choice stay the Engine's.</summary>
    private static readonly HashSet<string> EngineOnly = new(StringComparer.Ordinal)
    {
        "new_model", "set_model_program", "set_display_units", "open_model_file", "save_model_as", "list_model_settings", "save_model_settings",
        "export_tables_excel", "import_tables_excel", "import_tables_file", "model_tables", "edit_model_text", "model_text",
        // They go through the model file's own names and deletes, written by the Engine's save; a program's tables would make each new name a new definition.
        "definition_usage", "unused_definitions", "delete_unused_definitions", "preview_renames", "rename_definitions",
    };

    /// <summary>The Engine tools the chat gets in <paramref name="program"/>, each wrapped by this link, leaving out a
    /// name the program already has a tool of its own for (<paramref name="taken"/>).</summary>
    public static IReadOnlyList<Tool> For(CsiProgram program, IEnumerable<Tool> engine, ICollection<string> taken)
    {
        // In ETABS a change needs ETABS's table rows of the model (EtabsRows): until they exist only the reading tools
        // are given, so the chat never picks a tool that can only refuse.
        var changes = program.Key != CsiProgram.Etabs.Key || EtabsRows is not null;
        return engine.Where(t => !EngineOnly.Contains(t.Name) && !taken.Contains(t.Name) && (changes || t.Ask == Ask.Never)).DistinctBy(t => t.Name).Select(Wrap).ToList();
    }

    /// <summary>Every modelling tool the Engine's chat has, in the order the Engine gives them.</summary>
    public static IEnumerable<Tool> Engine =>
        ModelerTools.All.Concat(HandTools.All).Concat(CaseTools.All).Concat(PropertyTools.All).Concat(StructureTools.All)
            .Concat(ExtraTools.All).Concat(EditTools.All).Concat(DefineTools.All).Concat(EtabsDefineTools.All)
            .Concat(EtabsDesignTools.All).Concat(DetailingTools.All);

    /// <summary>The names of the wrapped tools that change the model: they save it first, so they are asked each time
    /// (OutputPaths.AlwaysAskReason). Filled when the chat's tools are made.</summary>
    public static HashSet<string> Changing { get; } = new(StringComparer.Ordinal);

    /// <summary>True for a wrapped tool that changes the model, so saves it first.</summary>
    public static bool Saves(string tool) { lock (Changing) return Changing.Contains(tool); }

    public static Tool Wrap(Tool engine)
    {
        if (engine.Ask != Ask.Never) lock (Changing) Changing.Add(engine.Name);
        return engine with
        {
            Description = engine.Description + " (In the program itself: CSI ProMax reads the open model, makes the change as the Engine does, and puts only the rows that changed into the program's tables; a change saves the model first and is asked each time.)",
            Run = (a, e) => e is OfflineEtabs ? engine.Run(a, e) : Run(engine, a, e),
        };
    }

    /// <summary>The program and its text file: what the open model is read from and written to.</summary>
    internal static JsonNode Run(Tool engine, JsonElement a, ICsiLink live)
    {
        if (live.Program.Key == CsiProgram.Etabs.Key) return RunEtabs(engine, a, live);

        // SAP2000 and SAFE: the open model's editable tables are the model (read once, in its database units).
        var open = ReadOpen(live);
        var model = ReadModel(live.Program, Sap2000.SapTablesText.Write(open.Info, open.Tables.Select(kv => (kv.Key, new TableData(kv.Value.Fields, kv.Value.Rows)))));
        var own = new OfflineEtabs(model, "");
        if (engine.Ask == Ask.Never) return engine.Run(a, own);

        var before = Text(own.ForSave);
        var answer = engine.Run(a, own);
        var after = Text(own.ForSave);
        if (Same(before, after)) return With(answer, "nothing changed in the model, so nothing went into the program");
        return With(answer, PutChange(live, open, TableRows(before), TableRows(after)));
    }

    /// <summary>
    /// ETABS: the open model is read from its own .e2k export (no second window, no licence of its own), so every tool
    /// that only reads works. A change needs ETABS's table rows of CSI ProMax's model (the .e2k is not table text):
    /// until those rows are written from ETABS 23.2's own tables (the modelling work of 2026-12-04), a change is not
    /// made here at all, rather than through a second ETABS window and an .e2k import that lost 6 points of a real
    /// model (Ahmed 2026-12-04: no extra licence, "no way to accept any loss").
    /// </summary>
    private static JsonNode RunEtabs(Tool engine, JsonElement a, ICsiLink live)
    {
        var folder = Path.Combine(Path.GetTempPath(), "CsiProMax", "live " + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
        Directory.CreateDirectory(folder);
        try
        {
            var text = MeshedDelta.ExportText(live, Path.Combine(folder, "open model.e2k")) ?? throw new EtabsException($"{live.Program.Name} did not export the open model as text.");
            var own = new OfflineEtabs(ReadModel(live.Program, text), "");
            if (engine.Ask == Ask.Never) return engine.Run(a, own);
            if (EtabsRows is not { } rows)
                throw new EtabsException($"This Engine tool cannot change the model open in {live.Program.Name} yet. Use {live.Program.Name}'s own tools for this change; nothing was changed.");
            var open = ReadOpen(live);
            var tables = open.Tables.ToDictionary(kv => kv.Key, kv => AsRows(kv.Value), StringComparer.OrdinalIgnoreCase);
            var before = rows(own.ForSave, tables);
            var beforeText = Text(own.ForSave);
            var answer = engine.Run(a, own);
            var afterText = Text(own.ForSave);
            if (Same(beforeText, afterText)) return With(answer, "nothing changed in the model, so nothing went into the program");
            // All of the change goes in, or none of it (Ahmed 2026-12-04: zero gaps, no silent loss).
            var uncarried = EtabsTableCover.Uncarried(beforeText, afterText, EtabsTableRows.UniqueNames(own.ForSave, tables));
            if (uncarried.Count > 0)
                throw new EtabsException($"This change cannot go into the model open in {live.Program.Name} through its tables yet, so none of it was put in and nothing was saved or changed. Not carried yet: {string.Join("; ", uncarried.Take(8))}{(uncarried.Count > 8 ? $" and {uncarried.Count - 8} more" : "")}. Use {live.Program.Name}'s own tools for it.");
            var after = rows(own.ForSave, tables);
            return With(answer, PutChange(live, open, before, after));
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>ETABS's table rows of CSI ProMax's model, by ETABS 23.2's own table and field keys, given the open
    /// model's own tables (its objects' unique names, which the .e2k does not carry, come from its connectivity tables).
    /// EtabsTableRows writes them by ETABS 23.2's own keys, taken from ETABS 23.2 on Ahmed's PC (PR 433); a table it does
    /// not cover is not given, so a tool's change there does not go in and is not touched. Null leaves ETABS reading only.</summary>
    public static Func<StructuralModel, IReadOnlyDictionary<string, List<Dictionary<string, string>>>, Dictionary<string, List<Dictionary<string, string>>>>? EtabsRows { get; set; }
        = (m, open) => EtabsTableRows.Of(m, EtabsTableRows.UniqueNames(m, open));

    /// <summary>A table's rows as field key to value.</summary>
    internal static List<Dictionary<string, string>> AsRows(Csv table) =>
        table.Rows.Select(r => table.Fields.Select((f, i) => (f, i)).GroupBy(p => p.f, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().i < r.Length ? r[g.First().i] : "", StringComparer.OrdinalIgnoreCase)).ToList();

    /// <summary>
    /// The whole difference between two of CSI ProMax's models of the same file (as the program has it, and as the Engine
    /// has it now) put into the model open in the program, through its own tables: the Engine's run of a model the file
    /// writer could not write all of (Ahmed 2026-12-05: no text file import for the same version), and a save while the
    /// program has the file open. All of it goes in, or none.
    /// </summary>
    internal static string PutModel(ICsiLink live, StructuralModel was, StructuralModel now)
    {
        if (EtabsRows is not { } rows) throw new EtabsException($"CSI ProMax cannot write {live.Program.Name}'s table rows of a model yet.");
        var open = ReadOpen(live);
        var tables = open.Tables.ToDictionary(kv => kv.Key, kv => AsRows(kv.Value), StringComparer.OrdinalIgnoreCase);
        var (wasText, nowText) = (Text(was), Text(now));
        if (Same(wasText, nowText)) return "nothing to change";
        var uncarried = EtabsTableCover.Uncarried(wasText, nowText, EtabsTableRows.UniqueNames(now, tables));
        if (uncarried.Count > 0)
            throw new EtabsException($"not carried through the tables yet: {string.Join("; ", uncarried.Take(8))}{(uncarried.Count > 8 ? $" and {uncarried.Count - 8} more" : "")}");
        return PutChange(live, open, rows(was, tables), rows(now, tables));
    }

    /// <summary>
    /// What a tool changed, put into the open model. The rows before and after come from CSI ProMax's own writer on the
    /// one model, so what differs between them is exactly the tool's change: anything the reading or writing itself
    /// changes is in both and never reaches the program. Each changed row is found in the open table by every field it
    /// has (numbers as numbers), and only its changed fields are written; every other field of that row (its GUID,
    /// notes, fields CSI ProMax does not carry) stays as the program had it, and every other row stays as it is. A row
    /// that cannot be found that way, or a field the program's table does not have, stops the change before anything is
    /// saved. Then the model is saved (asked first: Ahmed 2026-11-25 "Ask me before each save"), the tables go in in one
    /// apply in the window that is open (its licence, no other), and are read back: each changed or added row must be
    /// there and each removed row gone.
    /// </summary>
    internal static string PutChange(ICsiLink live, OpenModel open, Dictionary<string, List<Dictionary<string, string>>> before, Dictionary<string, List<Dictionary<string, string>>> after)
    {
        var program = live.Program.Name;
        var changes = Changes(before, after);
        if (changes.Count == 0) return $"{program} reads the change as no change in its tables, so nothing went in";
        if (changes.Keys.FirstOrDefault(k => MeshedDelta.NeverWritten(live.Program, k)) is { } never)
            throw new EtabsException($"The change needs the table '{never}', which {program} cannot take back safely. Nothing was changed.");
        var unknown = changes.Keys.Where(k => !open.Editable.Contains(k)).ToList();
        if (unknown.Count > 0)
            throw new EtabsException($"{program} has no editable table '{string.Join("', '", unknown)}', so the change was not put in and nothing was saved or changed.");

        var empty = changes.Keys.Where(k => !open.Tables.ContainsKey(k)).ToList();
        var headers = empty.Count == 0 ? new Dictionary<string, string>() : ReadTables(live, empty);
        var tables = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var refused = new List<string>();
        var ignored = new List<string>();
        foreach (var (key, change) in changes)
        {
            var present = open.Tables.TryGetValue(key, out var t) ? t
                : ParseCsv(headers.TryGetValue(key, out var h) ? h : "") is { Fields.Length: > 0 } got ? got
                : new Csv(change.SelectMany(c => (c.After ?? c.Before)!.Keys).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(), []);
            var (merged, note, left) = Apply(present, change);
            if (merged is null) refused.Add($"{key}: {note}");
            else tables[ProgramKey(open, key)] = WriteCsv(merged);
            ignored.AddRange(left.Select(f => $"{key}: {f}"));
        }
        if (refused.Count > 0)
            throw new EtabsException($"{program}'s open model does not hold these rows as CSI ProMax read them, so the change was not put in and nothing was saved or changed: {string.Join("; ", refused.Take(6))}");

        live.Save();
        PutTables(live, tables);
        var back = ReadTables(live, tables.Keys);
        var missing = new List<string>();
        foreach (var (key, change) in changes)
        {
            var got = ParseCsv(back.TryGetValue(ProgramKey(open, key), out var b) ? b : "");
            foreach (var c in change)
                if (c.After is { } e && Find(got, e, []) < 0) missing.Add($"{key}: not in: {Show(e)}");
                else if (c.After is null && c.Before is { } r && Count(got, r) >= Count(open.Tables.TryGetValue(key, out var was) ? was : got, r)) missing.Add($"{key}: not removed: {Show(r)}");
        }
        try { live.Refresh(); } catch (Exception ex) when (ex is not OutOfMemoryException) { }
        var rows = changes.Values.Sum(c => c.Count);
        var said = $"{rows} row{(rows == 1 ? "" : "s")} changed in {changes.Count} table{(changes.Count == 1 ? "" : "s")} of {program} ({string.Join(", ", changes.Keys.Take(10))}), the model saved first";
        if (missing.Count > 0) said += $"; {program} did not take everything: " + string.Join("; ", missing.Take(8));
        if (ignored.Count > 0) said += $"; fields {program} works out itself and does not import, so left to it: " + string.Join(", ", ignored.Distinct().Take(8));
        return said;
    }

    /// <summary>The open model: its editable tables that hold rows (editing text, database units), the keys of every
    /// editable table, and the units the rows are in.</summary>
    internal sealed record OpenModel(Dictionary<string, Csv> Tables, HashSet<string> Editable, ModelInfo Info);

    /// <summary>One editable table as the program gives it for editing: its field keys and its rows.</summary>
    internal sealed record Csv(string[] Fields, List<string[]> Rows);

    /// <summary>
    /// Every editable table of the open model that holds rows, read once. On a real ETABS 23.2 model (2026-12-04) all
    /// 785 editable tables took 35 to 51 s at 40 to 65 ms each, though only about 107 held rows, so the empty ones
    /// (GetAllTables' IsEmpty) are left out. The rows are read in the model's database units, which the patch is written
    /// in too; the units the engineer had are put back at the end.
    /// </summary>
    internal static OpenModel ReadOpen(ICsiLink live)
    {
        var program = live.Program.Name;
        var version = "";
        try { version = live.Info().Version; } catch (Exception ex) when (ex is EtabsException or InvalidOperationException) { }
        var file = "";
        try { file = live.Info().File; } catch (Exception ex) when (ex is EtabsException or InvalidOperationException) { }
        return (OpenModel)live.Raw("read the open model's tables", m =>
        {
            var had = EditableTables.PresentUnits(m);
            try
            {
                EditableTables.PresentAsDatabase(m);
                EditableTables.ShowEveryPattern(m);
                (string force, string length, string temperature) = ComEtabs.Units((object?)EditableTables.PresentUnits(m));
                int n = 0; string[] keys = [], names = []; int[] import = []; bool[] empty = [];
                var listed = Convert.ToInt32(m.DatabaseTables.GetAllTables(ref n, ref keys, ref names, ref import, ref empty));
                if (listed != 0) throw new EtabsException($"{program} refused to list its tables (GetAllTables answered {listed})");
                keys ??= []; import ??= []; empty ??= [];
                var editable = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var tables = new Dictionary<string, Csv>(StringComparer.OrdinalIgnoreCase);
                for (var i = 0; i < keys.Length; i++)
                {
                    if (i >= import.Length || import[i] < 2 || string.IsNullOrEmpty(keys[i])) continue;
                    editable.Add(keys[i]);
                    if (i < empty.Length && empty[i]) continue;
                    int v = 0; string csv = "";
                    var answer = Convert.ToInt32(m.DatabaseTables.GetTableForEditingCSVString(keys[i], "", ref v, ref csv));
                    if (answer != 0) throw new EtabsException($"{program} would not give its table '{keys[i]}' (answer {answer})");
                    if (ParseCsv(csv ?? "") is { Fields.Length: > 0, Rows.Count: > 0 } t) tables[keys[i]] = t;
                }
                return new OpenModel(tables, editable, new ModelInfo(file, version, force.Length > 0 ? force : "kN", length.Length > 0 ? length : "m", temperature.Length > 0 ? temperature : "C", false));
            }
            finally { EditableTables.KeepUnits(m, had); }
        })!;
    }

    /// <summary>The tables of CSI ProMax's SAP2000 or SAFE text file, each as its rows of field to value.</summary>
    internal static Dictionary<string, List<Dictionary<string, string>>> TableRows(string text) => CsiTableText.Parse(text);

    /// <summary>One changed row: Before is the row as it was (null for a new row), After the row as it is now (null for
    /// a removed row).</summary>
    internal sealed record RowChange(Dictionary<string, string>? Before, Dictionary<string, string>? After);

    /// <summary>
    /// The rows that differ between before and after, table by table. A row taken away and a row put in with the same
    /// first field (a joint's, frame's or pattern's name) are one row changed, in the order they come; the others are
    /// rows removed or added.
    /// </summary>
    internal static Dictionary<string, List<RowChange>> Changes(Dictionary<string, List<Dictionary<string, string>>> before, Dictionary<string, List<Dictionary<string, string>>> after)
    {
        var changes = new Dictionary<string, List<RowChange>>(StringComparer.OrdinalIgnoreCase);
        foreach (var key in before.Keys.Concat(after.Keys).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var b = before.TryGetValue(key, out var x) ? x : [];
            var e = after.TryGetValue(key, out var y) ? y : [];
            var removed = Without(b, e);
            var added = Without(e, b);
            if (removed.Count + added.Count == 0) continue;
            var list = new List<RowChange>();
            foreach (var r in removed)
            {
                var first = r.FirstOrDefault();
                var pair = added.FindIndex(n => n.FirstOrDefault() is var f && f.Key is not null && f.Key.Equals(first.Key, StringComparison.OrdinalIgnoreCase) && f.Value == first.Value);
                if (pair >= 0) { list.Add(new RowChange(r, added[pair])); added.RemoveAt(pair); }
                else list.Add(new RowChange(r, null));
            }
            list.AddRange(added.Select(n => new RowChange(null, n)));
            changes[key] = list;
        }
        return changes;
    }

    /// <summary>The rows of <paramref name="a"/> not in <paramref name="b"/>, each row counted as often as it comes.</summary>
    private static List<Dictionary<string, string>> Without(List<Dictionary<string, string>> a, List<Dictionary<string, string>> b)
    {
        var left = b.GroupBy(Show).ToDictionary(g => g.Key, g => g.Count());
        var only = new List<Dictionary<string, string>>();
        foreach (var row in a)
            if (left.TryGetValue(Show(row), out var n) && n > 0) left[Show(row)] = n - 1;
            else only.Add(row);
        return only;
    }

    private static string Show(Dictionary<string, string> row) => string.Join("  ", row.Select(p => p.Key + "=" + p.Value));

    /// <summary>
    /// The open table with the changes on it, or null and why. A changed row keeps the open row's place and every field
    /// the change does not touch; a removed row is taken out; a new row goes at the end with only its own fields (the
    /// program fills the rest with its defaults, as on its own import). A field the table's editing text does not have
    /// is one the program does not import (SAP2000 26.3's "Combination Definitions" CaseType: GetAllFieldsInTable says
    /// not importable, on Ahmed's PC 2026-12-04): the program works it out itself, so it is left out and named in Ignored.
    /// </summary>
    internal static (Csv? Table, string? Note, List<string> Ignored) Apply(Csv open, List<RowChange> changes)
    {
        var ignored = new List<string>();
        var index = open.Fields.Select((f, i) => (f, i)).GroupBy(p => p.f, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().i, StringComparer.OrdinalIgnoreCase);
        var rows = open.Rows.Select(r => r.Length >= open.Fields.Length ? (string[])r.Clone() : r.Concat(Enumerable.Repeat("", open.Fields.Length - r.Length)).ToArray()).ToList();
        var gone = new HashSet<int>();
        var added = new List<string[]>();
        foreach (var c in changes)
        {
            var fields = (c.After ?? c.Before)!;
            foreach (var f in (c.After?.Keys ?? Enumerable.Empty<string>()).Concat(c.Before?.Keys ?? Enumerable.Empty<string>()))
                if (!index.ContainsKey(f) && Changed(c, f) && !ignored.Contains(f, StringComparer.OrdinalIgnoreCase))
                    ignored.Add(f);
            if (c.Before is { } was)
            {
                var at = Find(new Csv(open.Fields, rows), was, gone);
                if (at < 0) return (null, $"the row {Show(was)} is not in the open model", ignored);
                if (c.After is { } now)
                {
                    foreach (var f in now.Keys.Concat(was.Keys).Distinct(StringComparer.OrdinalIgnoreCase))
                        if (index.TryGetValue(f, out var i) && Changed(c, f)) rows[at][i] = now.TryGetValue(f, out var v) ? v : "";
                }
                gone.Add(at);
                if (c.After is null) rows[at] = null!;
            }
            else
            {
                var row = new string[open.Fields.Length];
                for (var i = 0; i < row.Length; i++) row[i] = fields.TryGetValue(open.Fields[i], out var v) ? v : "";
                added.Add(row);
            }
        }
        return (new Csv(open.Fields, rows.Where(r => r is not null).Concat(added).ToList()), null, ignored);
    }

    private static bool Changed(RowChange c, string field)
    {
        var b = c.Before is { } x && x.TryGetValue(field, out var v1) ? v1 : null;
        var e = c.After is { } y && y.TryGetValue(field, out var v2) ? v2 : null;
        if (c.Before is null || c.After is null) return (b ?? e) is { Length: > 0 };
        return !(b is null && e is null) && !(b is not null && e is not null && SameValue(b, e)) && !((b ?? "").Length == 0 && (e ?? "").Length == 0);
    }

    /// <summary>The first open row (not one already taken) that holds every field of <paramref name="row"/> the table
    /// has, numbers compared as numbers; -1 when none does.</summary>
    internal static int Find(Csv table, Dictionary<string, string> row, HashSet<int> taken)
    {
        var index = table.Fields.Select((f, i) => (f, i)).GroupBy(p => p.f, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().i, StringComparer.OrdinalIgnoreCase);
        var wanted = row.Where(p => index.ContainsKey(p.Key)).Select(p => (index[p.Key], p.Value)).ToList();
        if (wanted.Count == 0) return -1;
        for (var r = 0; r < table.Rows.Count; r++)
        {
            if (taken.Contains(r) || table.Rows[r] is not { } cells) continue;
            if (wanted.All(w => SameValue(w.Item1 < cells.Length ? cells[w.Item1] : "", w.Value))) return r;
        }
        return -1;
    }

    private static int Count(Csv table, Dictionary<string, string> row)
    {
        var taken = new HashSet<int>();
        int n = 0, at;
        while ((at = Find(table, row, taken)) >= 0) { taken.Add(at); n++; }
        return n;
    }

    /// <summary>Two values of one field are the same: as text, or as numbers to 9 significant digits (the program's
    /// own 28.755000000000003 is CSI ProMax's 28.755).</summary>
    internal static bool SameValue(string a, string b)
    {
        if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return true;
        const System.Globalization.NumberStyles style = System.Globalization.NumberStyles.Float;
        var c = System.Globalization.CultureInfo.InvariantCulture;
        return double.TryParse(a, style, c, out var x) && double.TryParse(b, style, c, out var y)
            && Math.Abs(x - y) <= 1e-9 * Math.Max(1, Math.Max(Math.Abs(x), Math.Abs(y)));
    }

    /// <summary>The program's own spelling of a table key (CSI ProMax's text file writes table names in capitals).</summary>
    private static string ProgramKey(OpenModel open, string key) => open.Editable.FirstOrDefault(k => k.Equals(key, StringComparison.OrdinalIgnoreCase)) ?? key;

    /// <summary>The program's editing text of a table: a line of field keys, then a line per row, comma separated, a
    /// value with a comma, quote or line break in double quotes.</summary>
    internal static Csv ParseCsv(string text)
    {
        var rows = new List<string[]>();
        var row = new List<string>();
        var cell = new System.Text.StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (quoted)
            {
                if (ch != '"') cell.Append(ch);
                else if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                else quoted = false;
                continue;
            }
            switch (ch)
            {
                case '"': quoted = true; break;
                case ',': row.Add(cell.ToString()); cell.Clear(); break;
                case '\r': break;
                case '\n':
                    row.Add(cell.ToString()); cell.Clear();
                    if (row.Count > 1 || row[0].Length > 0) rows.Add(row.ToArray());
                    row.Clear();
                    break;
                default: cell.Append(ch); break;
            }
        }
        if (cell.Length > 0 || row.Count > 0) { row.Add(cell.ToString()); rows.Add(row.ToArray()); }
        return rows.Count == 0 ? new Csv([], []) : new Csv(rows[0], rows.Skip(1).ToList());
    }

    /// <summary>A table's editing text as its fields and rows.</summary>
    internal static (string Key, IReadOnlyList<string> Fields, IEnumerable<string[]> Rows) CsvRows(string key, string text) => ParseCsv(text) is var t ? (key, t.Fields, t.Rows) : default;

    internal static string WriteCsv(Csv table)
    {
        static string Cell(string v) => v.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
        var text = new System.Text.StringBuilder();
        text.Append(string.Join(",", table.Fields.Select(Cell))).Append('\n');
        foreach (var r in table.Rows) text.Append(string.Join(",", r.Select(v => Cell(v ?? "")))).Append('\n');
        return text.ToString();
    }

    /// <summary>Two of CSI ProMax's text files of a model hold the same model: the line that names the time they were
    /// written (.s2k and .f2k "File written by CSI ProMax ... on 2026-12-04 08:06") and the .e2k's "$ File" line left out.</summary>
    internal static bool Same(string a, string b)
    {
        // The .s2k's first line has the second it was written ("File model.s2k was saved on ... by CSI ProMax"): two writes on either side of a
        // second were a change where there was none (CI, 2026-12-22).
        static string Plain(string t) => string.Join("\n", MeshedDelta.Normal(t).Split('\n').Where(l => !l.Contains("written by CSI ProMax", StringComparison.Ordinal)
            && !(l.Contains(" was saved on ", StringComparison.Ordinal) && l.TrimEnd().EndsWith("by CSI ProMax", StringComparison.Ordinal))));
        return Plain(a) == Plain(b);
    }

    /// <summary>The program's own text file: .e2k for ETABS, .s2k for SAP2000, .f2k for SAFE.</summary>
    internal static string Extension(CsiProgram program) => program.Key switch { "sap2000" => ".s2k", "safe" => ".f2k", _ => ".e2k" };

    /// <summary>CSI ProMax's model of a program's text file.</summary>
    internal static StructuralModel ReadModel(CsiProgram program, string text)
    {
        var model = program.Key switch
        {
            "sap2000" => S2k.S2kReader.Read(text).Model,
            "safe" => F2k.F2kReader.Read(text).Model,
            _ => E2k.E2kReader.Read(text),
        };
        model.Target = program.Key;
        return model;
    }

    /// <summary>CSI ProMax's text file of the model, for the program it is for (the same writers as the Engine's run).</summary>
    internal static string Text(StructuralModel m) => m.Target switch
    {
        "sap2000" => S2k.S2kWriter.ForProgram(S2k.S2kWriter.Write(m, "model.s2k").Text),
        "safe" => F2k.F2kWriter.Write(m).Text,
        _ => E2k.E2kWriter.Write(m),
    };

    /// <summary>The open model's editing text of these tables, in its database units ("" for one it does not give).</summary>
    internal static Dictionary<string, string> ReadTables(ICsiLink live, IEnumerable<string> keys)
    {
        var wanted = keys.ToList();
        return (Dictionary<string, string>)live.Raw("read the tables the change touches", m =>
        {
            EditableTables.PresentAsDatabase(m);
            var all = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var key in wanted)
            {
                int version = 0; string csv = "";
                var answer = Convert.ToInt32(m.DatabaseTables.GetTableForEditingCSVString(key, "", ref version, ref csv));
                all[key] = answer == 0 ? csv ?? "" : "";
            }
            return all;
        })!;
    }

    /// <summary>Puts these whole tables into the open model in one apply; refused or with errors: cancelled and thrown.</summary>
    internal static void PutTables(ICsiLink live, Dictionary<string, string> tables)
    {
        var program = live.Program.Name;
        foreach (var key in tables.Keys) EditableTables.NoDesignTargets(live, key);
        var refused = (string?)live.Raw("put the changed rows in", m =>
        {
            try { m.DatabaseTables.CancelTableEditing(); } catch { /* nothing staged */ }
            var newer = Etabs24Tables.Before(live.Program, (object)m, tables.Select(t => CsvRows(t.Key, t.Value)));
            foreach (var (key, text) in tables)
            {
                int version = 0; string csv = text;
                var set = Convert.ToInt32(m.DatabaseTables.SetTableForEditingCSVString(key, ref version, ref csv));
                if (set != 0) { try { m.DatabaseTables.CancelTableEditing(); } catch { } return $"{program} did not take the rows of '{key}' (answer {set})"; }
            }
            int fatal = 0, errors = 0, warnings = 0, info = 0; string log = "";
            var units = EditableTables.PresentUnits(m);
            var applied = Convert.ToInt32(m.DatabaseTables.ApplyEditedTables(true, ref fatal, ref errors, ref warnings, ref info, ref log));
            newer?.After((object)m, ref fatal, ref log);
            EditableTables.KeepUnits(m, units);
            if (applied != 0 || fatal > 0 || errors > 0)
            {
                try { m.DatabaseTables.CancelTableEditing(); } catch { }
                return $"{program} did not apply the change (answer {applied}, {fatal} fatal, {errors} errors): {EditableTables.LogCut(log ?? "")}. The model was saved just before, so File > Open on it brings it back as it was.";
            }
            return null;
        });
        if (refused is not null) throw new EtabsException(refused);
    }

    private static JsonNode With(JsonNode answer, string said)
    {
        if (answer is JsonObject o) { o["in_program"] = said; return o; }
        return new JsonObject { ["answer"] = answer.DeepClone(), ["in_program"] = said };
    }
}
