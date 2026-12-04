using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// The Engine's own modelling tools (Define, Assign, Edit, Draw: about a hundred) on the model open in the program
/// itself. Until now they worked only on the Engine's own model, and in ETABS they refused, so the chat wrote new API
/// code each time for work CSI ProMax already does (Ahmed 2026-12-04: "why is it inside the AI tool itself although we
/// have the coding of modelling itself... I feel we already have the capabilities yet it is far").
///
/// How a call goes, with nothing new in how a model is read or written:
/// 1. The open model is exported as the program's text file (File.ExportFile) and read into CSI ProMax's model.
/// 2. A tool that only reads answers from that model, and that is all.
/// 3. A tool that changes the model runs on it, as in the Engine. CSI ProMax writes its text file of the model before
///    the change (b) and after it (e). If the two are the same, nothing goes back.
/// 4. A hidden window of the program opens b and then e and gives its editable tables each time (the same reading as
///    the Engine's run, MeshedDelta). What differs between b and e is exactly what the tool changed; anything the text
///    round trip itself changes is in both, so it never reaches the engineer's model.
/// 5. Only those rows go into the open model, by its own table editing, after the model is saved (asked first, like
///    edit_table: Ahmed 2026-11-25 "Ask me before each save"). Then the tables are read back: each added row must be
///    there and each removed row gone, or the answer says what did not go in.
///
/// The same in ETABS, SAP2000 and SAFE (Ahmed 2026-12-04: "anything I ask for etabs should be for sap and safe as
/// well"): ETABS exports its .e2k through its API; SAP2000's and SAFE's importable tables are read as their .s2k and
/// .f2k. SAP2000 26 empties its load patterns on a refused import of "Load Pattern Definitions", so a change that
/// needs that table is refused there before anything is saved or written (MeshedDelta.NeverWritten).
/// </summary>
public static class LiveBridge
{
    /// <summary>The Engine's tools that are given to the chat in the programs through this link. Files, a new model and
    /// the Engine's own units and program choice stay the Engine's.</summary>
    private static readonly HashSet<string> EngineOnly = new(StringComparer.Ordinal)
    {
        "new_model", "set_model_program", "set_display_units", "open_model_file", "save_model_as",
        "export_tables_excel", "import_tables_excel", "model_tables", "edit_model_text", "model_text",
    };

    /// <summary>The Engine tools the chat gets in <paramref name="program"/>, each wrapped by this link, leaving out a
    /// name the program already has a tool of its own for (<paramref name="taken"/>).</summary>
    public static IReadOnlyList<Tool> For(CsiProgram program, IEnumerable<Tool> engine, ICollection<string> taken)
    {
        return engine.Where(t => !EngineOnly.Contains(t.Name) && !taken.Contains(t.Name)).DistinctBy(t => t.Name).Select(Wrap).ToList();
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
        var folder = Path.Combine(Path.GetTempPath(), "CsiProMax", "live " + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
        Directory.CreateDirectory(folder);
        try
        {
            var extension = Extension(live.Program);
            var model = ReadModel(live.Program, OpenText(live, Path.Combine(folder, "open model" + extension)));
            var own = new OfflineEtabs(model, "");
            if (engine.Ask == Ask.Never) return engine.Run(a, own);

            var before = Path.Combine(folder, "b" + extension);
            File.WriteAllText(before, Text(own.ForSave));
            var answer = engine.Run(a, own);
            var after = Path.Combine(folder, "e" + extension);
            File.WriteAllText(after, Text(own.ForSave));
            if (Same(File.ReadAllText(before), File.ReadAllText(after)))
                return With(answer, "nothing changed in the model, so nothing went into the program");

            var (b, e) = Translate(live.Program, folder, before, after);
            var patch = Patch(b, e);
            if (patch.Count == 0) return With(answer, $"{live.Program.Name} reads the change as no change in its tables, so nothing went in");
            if (patch.Keys.FirstOrDefault(k => MeshedDelta.NeverWritten(live.Program, k)) is { } never)
                throw new EtabsException($"The change needs the table '{never}', which {live.Program.Name} cannot take back safely. Nothing was changed.");

            var present = ReadTables(live, patch.Keys);
            var merged = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var refused = new List<string>();
            foreach (var (key, p) in patch)
            {
                var (text, note) = Merge(present.TryGetValue(key, out var now) ? now : "", p);
                if (text is null) refused.Add($"{key}: {note}");
                else merged[key] = text;
            }
            // A row to change that the open model holds another way would be put in twice: nothing goes in then.
            if (refused.Count > 0)
                throw new EtabsException($"{live.Program.Name}'s open model holds these rows another way than CSI ProMax's file of it, so the change was not put in and nothing was saved or changed: {string.Join("; ", refused.Take(6))}");
            var notes = new List<string>();

            // The model is saved first (the engineer said yes to that save), so a refused change is undone by opening it.
            live.Save();
            PutTables(live, merged);
            var check = ReadTables(live, patch.Keys);
            var missing = patch.SelectMany(kv => Lines(check.TryGetValue(kv.Key, out var t) ? t : "") is var got
                ? kv.Value.Added.Where(l => !got.Contains(l)).Select(l => $"{kv.Key}: not added: {l}")
                    .Concat(kv.Value.Removed.Where(got.Contains).Select(l => $"{kv.Key}: not removed: {l}"))
                : []).Take(8).ToList();
            try { live.Refresh(); } catch (Exception ex) when (ex is not OutOfMemoryException) { }
            var said = $"{patch.Count} table{(patch.Count == 1 ? "" : "s")} changed in {live.Program.Name} ({string.Join(", ", patch.Keys.Take(10))}), the model saved first";
            if (missing.Count > 0) said += $"; {live.Program.Name} did not take everything: " + string.Join("; ", missing);
            if (notes.Count > 0) said += "; " + string.Join("; ", notes);
            return With(answer, said);
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>Two of CSI ProMax's text files of a model hold the same model: the line that names the time they were
    /// written (.s2k and .f2k "File written by CSI ProMax ... on 2026-12-04 08:06") and the .e2k's "$ File" line left out.</summary>
    internal static bool Same(string a, string b)
    {
        static string Plain(string t) => string.Join("\n", MeshedDelta.Normal(t).Split('\n').Where(l => !l.Contains("written by CSI ProMax", StringComparison.Ordinal)));
        return Plain(a) == Plain(b);
    }

    /// <summary>The program's own text file: .e2k for ETABS, .s2k for SAP2000, .f2k for SAFE.</summary>
    internal static string Extension(CsiProgram program) => program.Key switch { "sap2000" => ".s2k", "safe" => ".f2k", _ => ".e2k" };

    /// <summary>The open model as the program's text file. ETABS exports its .e2k through its API; SAP2000 and SAFE
    /// have no text export there, so their importable tables are read and written as their text file (SapTablesText,
    /// as the Engine opens a real SAP2000 model).</summary>
    private static string OpenText(ICsiLink live, string file)
    {
        if (live.Program.Key == CsiProgram.Etabs.Key)
            return MeshedDelta.ExportText(live, file) ?? throw new EtabsException($"{live.Program.Name} did not export the open model as text.");
        var text = Sap2000.SapTablesText.Read(live);
        File.WriteAllText(file, text);
        return text;
    }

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
        "sap2000" => S2k.S2kWriter.Write(m, "model.s2k").Text,
        "safe" => F2k.F2kWriter.Write(m).Text,
        _ => E2k.E2kWriter.Write(m),
    };

    /// <summary>A hidden window of the program reads CSI ProMax's text file before and after the change.</summary>
    private static (Dictionary<string, string> Before, Dictionary<string, string> After) Translate(CsiProgram program, string folder, string before, string after)
    {
        var ctx = new FieldContext(program, Path.Combine(folder, "hidden"), new OfflineEtabs());
        Directory.CreateDirectory(ctx.Folder);
        using var window = ScratchProgram.Start(program, ctx, before)
            ?? throw new EtabsException($"A hidden {program.Name} window could not be started to read the change: " +
                string.Join(" ", ctx.Steps.Where(s => !s.Ok && !s.Skipped).Select(s => s.Name + ": " + s.Detail)));
        try
        {
            var b = Filled(window.Link);
            CsiTools.OpenFile(window.Link, "open the changed model", after);
            var e = Filled(window.Link);
            return (b, e);
        }
        finally { window.Close(); }
    }

    /// <summary>
    /// Every editable table that holds rows, as its editing text. On a real ETABS 23.2 model (2026-12-04) all 785
    /// editable tables took 35 to 51 s at 40 to 65 ms each, though only about 107 held rows, so the empty ones
    /// (GetAllTables' IsEmpty) are left out: a table empty on one side and filled on the other still counts as changed.
    /// </summary>
    internal static Dictionary<string, string> Filled(ICsiLink link)
    {
        var program = link.Program.Name;
        return (Dictionary<string, string>)link.Raw("read every editable table that holds rows", m =>
        {
            EditableTables.PresentAsDatabase(m);
            EditableTables.ShowEveryPattern(m);
            int n = 0; string[] keys = [], names = []; int[] import = []; bool[] empty = [];
            var listed = Convert.ToInt32(m.DatabaseTables.GetAllTables(ref n, ref keys, ref names, ref import, ref empty));
            if (listed != 0) throw new EtabsException($"{program} refused to list its tables (GetAllTables answered {listed})");
            keys ??= []; import ??= []; empty ??= [];
            var all = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < keys.Length; i++)
            {
                if (i >= import.Length || import[i] < 2 || string.IsNullOrEmpty(keys[i]) || i < empty.Length && empty[i]) continue;
                int version = 0; string csv = "";
                var answer = Convert.ToInt32(m.DatabaseTables.GetTableForEditingCSVString(keys[i], "", ref version, ref csv));
                if (answer != 0) throw new EtabsException($"{program} would not give its table '{keys[i]}' (answer {answer})");
                all[keys[i]] = csv ?? "";
            }
            return all;
        })!;
    }

    /// <summary>What a tool changed in one table: the lines only the changed model has, the lines only the model before
    /// it had, and both whole tables as the hidden window gave them.</summary>
    internal sealed record TablePatch(List<string> Added, List<string> Removed, string Before, string After);

    /// <summary>The tables whose text differs between before and after, as line patches. A table only one side has is
    /// all added or all removed.</summary>
    internal static Dictionary<string, TablePatch> Patch(IReadOnlyDictionary<string, string> before, IReadOnlyDictionary<string, string> after)
    {
        var patch = new Dictionary<string, TablePatch>(StringComparer.OrdinalIgnoreCase);
        foreach (var key in MeshedDelta.Changed(after, before))
        {
            var bt = before.TryGetValue(key, out var x) ? x : "";
            var et = after.TryGetValue(key, out var y) ? y : "";
            var added = Without(Rows(et), Rows(bt));
            var removed = Without(Rows(bt), Rows(et));
            if (added.Count + removed.Count > 0) patch[key] = new TablePatch(added, removed, bt, et);
        }
        return patch;
    }

    /// <summary>
    /// The open model's table with the patch on it. When the open table holds the same rows as the hidden window's
    /// table before the change, the changed table is taken whole, so the order of rows (stories above all) is the
    /// program's own. Otherwise (rows the text file does not carry, or added by hand since the export) the open table
    /// keeps its own rows, the removed ones are taken out and the added ones put at the end. When a row to remove is not
    /// in the open model word for word, or its fields differ, nothing is guessed: Text is null and Note says why (the
    /// .e2k round trip is not lossless: ETABS 23.2 on a real model, 2026-12-04, imported its own export with 6 points
    /// fewer, so a changed row could otherwise go in beside the old one).
    /// </summary>
    internal static (string? Text, string? Note) Merge(string present, TablePatch patch)
    {
        var lines = Lines(present);
        if (lines.Count == 0) return (patch.After, null);
        var rows = lines.Skip(1).ToList();
        var before = Rows(patch.Before);
        if (lines[0] == Lines(patch.Before).FirstOrDefault() && Without(rows, before).Count == 0 && Without(before, rows).Count == 0)
            return (patch.After, null);
        if (lines[0] != Lines(patch.Before).FirstOrDefault()) return (null, "its fields are not the same as in CSI ProMax's file");
        var gone = Without(patch.Removed, rows);
        if (gone.Count > 0) return (null, $"{gone.Count} row(s) to change or remove are not in the open model as written, e.g. {gone[0]}");
        foreach (var r in patch.Removed) rows.Remove(r);
        rows.AddRange(patch.Added);
        return (string.Join("\n", new[] { lines[0] }.Concat(rows)) + "\n", null);
    }

    private static List<string> Lines(string text) => MeshedDelta.Normal(text).Split('\n').Where(l => l.Length > 0).ToList();

    private static List<string> Rows(string text) => Lines(text).Skip(1).ToList();

    /// <summary>The lines of <paramref name="a"/> not in <paramref name="b"/>, each line counted as often as it comes.</summary>
    private static List<string> Without(List<string> a, List<string> b)
    {
        var left = b.GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
        var only = new List<string>();
        foreach (var line in a)
            if (left.TryGetValue(line, out var n) && n > 0) left[line] = n - 1;
            else only.Add(line);
        return only;
    }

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
        var refused = (string?)live.Raw("put the changed rows in", m =>
        {
            try { m.DatabaseTables.CancelTableEditing(); } catch { /* nothing staged */ }
            foreach (var (key, text) in tables)
            {
                int version = 0; string csv = text;
                var set = Convert.ToInt32(m.DatabaseTables.SetTableForEditingCSVString(key, ref version, ref csv));
                if (set != 0) { try { m.DatabaseTables.CancelTableEditing(); } catch { } return $"{program} did not take the rows of '{key}' (answer {set})"; }
            }
            int fatal = 0, errors = 0, warnings = 0, info = 0; string log = "";
            var units = EditableTables.PresentUnits(m);
            var applied = Convert.ToInt32(m.DatabaseTables.ApplyEditedTables(true, ref fatal, ref errors, ref warnings, ref info, ref log));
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
