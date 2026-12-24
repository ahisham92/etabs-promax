using System.Text.Json;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The few design overwrites and preferences an ETABS file has no known place for (Ahmed 2026-12-24, "No need of anything open
/// find a way so that everything is closed clearly"): the crack width factor kw of EN 1992-1-1:2023, a composite beam's own slab
/// widths, a Chinese pier's end column and middle zone, and four slab preferences. ETABS 23.2 itself loses the first two as it
/// saves (PR12, OV03 to OV06). So that a value given in the Engine's form is not lost there, it is kept in a small file beside the
/// .EDB and put back when the Engine opens it. The save says so by name; docs/NOT-PROVEN.md lists them.
/// </summary>
public static class DesignKept
{
    /// <summary>One table's values of a frame ("B1@Story2"), a pier or spandrel ("P1@Story2") or the model ("").</summary>
    sealed record Kept(string Table, string Name, Dictionary<string, string> Values);

    /// <summary>One table's row for the program itself: of the model (no name), a frame ("Label") or a pier or spandrel, by story.</summary>
    public sealed record Row(string Table, string Kind, string Name, string Story, Dictionary<string, string> Values);

    /// <summary>The kept values as rows for the program's own tables, which the Engine's Run puts in (Ahmed 2026-12-24).</summary>
    public static List<Row> Rows(StructuralModel m) => [.. Of(m).Select(k => k.Name.LastIndexOf('@') is var at && at < 0 ? new Row(k.Table, "", "", "", k.Values)
        : new Row(k.Table, Array.Find(Walls, w => k.Table.StartsWith(w.Table, StringComparison.OrdinalIgnoreCase)).Field ?? "Label", k.Name[..at], k.Name[(at + 1)..], k.Values))];

    /// <summary>The Engine's own file beside the program's.</summary>
    public static string FileFor(string path) => path + ".design.json";

    static readonly (string Table, string Field)[] Walls = [(EdbEdits.PierOverwriteTable, "Pier"), (EdbEdits.SpandrelOverwriteTable, "Spandrel")];

    static bool Said(string? value) => value is { Length: > 0 } && !value.Equals("Program Determined", StringComparison.OrdinalIgnoreCase);

    static IEnumerable<Kept> Of(StructuralModel m)
    {
        if (m.Target != ProgramOptions.Etabs) yield break;
        foreach (var a in m.LineAssigns)
            foreach (var (table, rows) in a.Tables ?? [])
                if (rows is [var row, ..] && row.Where(f => f.Key is not ("Type" or "UniqueName" or "Story" or "Label") && Said(f.Value) && EdbModel.HasNoPlace(table, f.Key)).ToDictionary() is { Count: > 0 } values)
                    yield return new(table, a.Label + "@" + a.Story, values);
        foreach (var (table, field) in Walls)
            foreach (var (name, rows) in (m.DefinitionTables ?? []).Where(t => t.Key.StartsWith(table, StringComparison.OrdinalIgnoreCase)))
                foreach (var row in rows)
                    if (row.Where(f => f.Key != field && f.Key != "Story" && Said(f.Value) && EdbSave.HasNoWallPlace(m, field == "Pier", f.Key)).ToDictionary() is { Count: > 0 } values)
                        yield return new(name, row.GetValueOrDefault(field) + "@" + row.GetValueOrDefault("Story"), values);
        foreach (var d in ProgramForms.Designs(m.Target))
        {
            var table = d.TablePrefix + ProgramForms.Code(m, d.Kind);
            var none = EdbModel.PreferencesOf(m, table).Items.Where(p => p.At == EdbModel.NoPlace).Select(p => p.Key).ToList();
            if (none.Count > 0 && ProgramForms.Values(m, table).Where(v => none.Contains(v.Field.Key) && v.Value.Length > 0).ToDictionary(v => v.Field.Key, v => v.Value) is { Count: > 0 } values)
                yield return new(table, "", values);
        }
    }

    static string Json(StructuralModel m) => JsonSerializer.Serialize(Of(m));

    /// <summary>True when the file beside the program's says something else than the model, both in the same units.</summary>
    public static bool Changed(StructuralModel m, string path) => Json(m) != (File.Exists(FileFor(path)) ? File.ReadAllText(FileFor(path)) : "[]");

    /// <summary>Writes the file beside the program's, or takes it away when the model has no such value. The values are in the units of <paramref name="m"/>, the file's own.</summary>
    public static void Write(StructuralModel m, string path)
    {
        var text = Json(m);
        if (text != "[]") File.WriteAllText(FileFor(path), text);
        else if (File.Exists(FileFor(path))) File.Delete(FileFor(path));
    }

    /// <summary>Puts them back into a model just read from its file. A frame or wall that is not there any more, or a design by
    /// another code now, keeps its values out. Returns what was put back, in words, or "".</summary>
    public static string Read(StructuralModel m, string path)
    {
        if (m.Target != ProgramOptions.Etabs || !File.Exists(FileFor(path))) return "";
        List<Kept> all;
        try { all = JsonSerializer.Deserialize<List<Kept>>(File.ReadAllText(FileFor(path))) ?? []; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return $"{Path.GetFileName(FileFor(path))}, the Engine's design values beside the file, could not be read ({ex.Message})."; }
        var back = PutBack(m, all);
        return back.Count == 0 ? "" : $"Design values the program's own file does not hold, put back from {Path.GetFileName(FileFor(path))}: {string.Join(", ", back.Take(6))}{(back.Count > 6 ? $" and {back.Count - 6} more" : "")}.";
    }

    /// <summary>Gives a model just read from the .EDB the values another model of the same file has beside it, both in the same units.</summary>
    public static void Carry(StructuralModel from, StructuralModel to) => PutBack(to, Of(from));

    static List<string> PutBack(StructuralModel m, IEnumerable<Kept> all)
    {
        var codes = ProgramForms.Designs(m.Target).Select(d => ProgramForms.Code(m, d.Kind)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var back = new List<string>();
        foreach (var k in all)
        {
            if (!codes.Any(c => k.Table.TrimEnd().EndsWith(" - " + c.Trim(), StringComparison.OrdinalIgnoreCase))) continue;
            if (k.Name.Length == 0) ProgramForms.Set(m, k.Table, k.Values);
            else if (Array.Find(Walls, w => k.Table.StartsWith(w.Table, StringComparison.OrdinalIgnoreCase)) is { Field: { } field })
            {
                var (label, story) = (k.Name[..k.Name.LastIndexOf('@')], k.Name[(k.Name.LastIndexOf('@') + 1)..]);
                m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
                if (!m.DefinitionTables.TryGetValue(k.Table, out var rows)) m.DefinitionTables[k.Table] = rows = [];
                if (rows.Find(r => r.GetValueOrDefault(field) == label && r.GetValueOrDefault("Story") == story) is not { } row) rows.Add(row = new() { [field] = label, ["Story"] = story });
                foreach (var (f, v) in k.Values) row[f] = v;
            }
            else if (m.LineAssigns.Find(a => a.Label + "@" + a.Story == k.Name) is { } frame)
            {
                var row = new Dictionary<string, string>(frame.Tables?.GetValueOrDefault(k.Table)?.FirstOrDefault() ?? []);
                foreach (var (f, v) in k.Values) row[f] = v;
                AssignTables.Set(frame, new Dictionary<string, List<Dictionary<string, string>>> { [k.Table] = [row] });
            }
            else continue;
            back.AddRange(k.Values.Select(v => (k.Name.Length > 0 ? k.Name + " " : "") + $"{v.Key} {v.Value}"));
        }
        return back;
    }
}
