using System.Text.Json;
using CsiProMax.ProgramFiles;

namespace CsiProMax.Model;

/// <summary>
/// SAP2000 design settings its .SDB has no known place for (Ahmed 2026-12-24: nothing left open): IRC 112's Phief, a
/// cold formed section with holes, the concrete shell overwrites of ACI 350-20. SapDesign says which. The save does not refuse them: they are kept in a file of the Engine's beside the .SDB
/// (<see cref="FileFor"/>), shown in the Engine as the rest, and the Engine's Run puts them into SAP2000 through its own tables
/// once it has the model open. docs/NOT-PROVEN.md lists them.
/// </summary>
public static class SapKept
{
    /// <summary>One setting: its table, the field that names the row's object ("Frame", "Area", or "" for a preference), the object, the field and the value; <c>Row</c> counts an object's rows in a table that has several (bracing points).</summary>
    public sealed record Item(string Table, string Key, string Object, string Field, string Value, int Row = 0);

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
        // Bracing and the targets of a steel design: the whole table, for no save shows a place for any of it.
        foreach (var (whole, key) in DesignSelections.SapWhole)
        {
            if (tables.Keys.FirstOrDefault(t => t.Equals(whole, StringComparison.OrdinalIgnoreCase)) is not { } table) continue;
            foreach (var of in tables[table].GroupBy(r => r.GetValueOrDefault(key) ?? ""))
                kept.AddRange(of.SelectMany((r, i) => r.Where(f => f.Key != key && f.Key != "GUID" && f.Value.Length > 0).Select(f => new Item(whole, key, of.Key, f.Key, f.Value, i))));
            tables.Remove(table);
        }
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
                        if (row[field] is { } value && !Free(value)) kept.Add(new Item(name, key, key.Length == 0 ? "" : row[key], field, value));
                        row.Remove(field);
                    }
                    if (part == 'O' && row.Keys.All(k => k == key || k == "GUID")) tables[table].Remove(row);
                }
                if (tables[table].Count == 0) tables.Remove(table);
            }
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
            return ([], $"{Path.GetFileName(sdb)} was changed since the Engine last saved it, so the design settings the Engine kept beside it were not put back ({Names(file.Items)}). They are in {Path.GetFileName(at)}; set again those you still want.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return ([], $"The Engine's file beside {Path.GetFileName(sdb)} could not be read ({ex.Message.TrimEnd('.')}), so the design settings in it are not shown."); }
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
        string.Join("; ", items.Take(6).Select(i => (i.Object.Length > 0 ? $"{(i.Key == "Frame" ? "frame" : i.Key.EndsWith("Case", StringComparison.Ordinal) ? "case" : "area")} {i.Object} " : "") + $"{i.Field} {i.Value}" + (SapDesign.Of(i.Table) is var (kind, code) ? $" ({kind.ToLowerInvariant()}, {code})" : "")))
        + (items.Count > 6 ? $" and {items.Count - 6} more" : "");

    /// <summary>What a save says of them.</summary>
    public static string Said(IReadOnlyList<Item> items) => items.Count == 0 ? ""
        : $". Not in SAP2000's own file: {Names(items)}. No save of SAP2000 shows where it keeps {(items.Count == 1 ? "this" : "these")}: the Engine keeps {(items.Count == 1 ? "it" : "them")} beside the file, and its Run puts {(items.Count == 1 ? "it" : "them")} into SAP2000 through its own tables (not proven). Opening the file in SAP2000 by hand does not show {(items.Count == 1 ? "it" : "them")}";
}
