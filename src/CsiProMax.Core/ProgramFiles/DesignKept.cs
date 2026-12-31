using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The few design overwrites and preferences an ETABS file has no place for (Ahmed 2026-12-24, "No need of anything open
/// find a way so that everything is closed clearly"): the crack width factor kw of EN 1992-1-1:2023, a composite beam's own slab
/// widths, and four slab preferences. ETABS 23.2 itself drops them as it saves: the values it was given are nowhere in its files (PR09,
/// PR12, OV03 to OV06), and its Chinese slab record (PR10) has no number at the 0 its table shows for the two ratios. So they go into
/// the .EDB as lines of the model's Comments and Log, one for each frame or table, which ETABS shows, keeps from save to save and does
/// not read as design input. They travel with the file under any name. The Engine reads them back when it opens it, and its Run puts
/// them into ETABS through its tables. A file beside the .EDB, which 0.4.121 to 0.4.125 kept them in, is still read, and goes at the
/// next save. The save names them; docs/NOT-PROVEN.md lists them.
/// </summary>
public static partial class DesignKept
{
    /// <summary>One table's values of a frame ("B1@Story2"), a pier or spandrel ("P1@Story2") or the model ("").</summary>
    sealed record Kept(string Table, string Name, Dictionary<string, string> Values);

    /// <summary>One table's row for the program itself: of the model (no name), a frame ("Label") or a pier or spandrel, by story.</summary>
    public sealed record Row(string Table, string Kind, string Name, string Story, Dictionary<string, string> Values);

    /// <summary>The kept values as rows for the program's own tables, which the Engine's Run puts in (Ahmed 2026-12-24).
    /// A model that went in as its text file (another version) needs its frames' bracing and studs too: the .EDB has them, the text not.</summary>
    public static List<Row> Rows(StructuralModel m, bool fromText = false) => [.. Of(m, fromText).Where(k => !FrameStandIns.IsTable(k.Table) || FrameStandIns.HasOwnTable(k.Table)).Select(k => FrameStandIns.IsTable(k.Table) ? new Row(k.Table, "Section", k.Name, "", FrameStandIns.TableRow(m, k.Name, k.Values)) : k.Name.LastIndexOf('@') is var at && at < 0 && k.Table != StructureExtras.GroupTable && !IsCombos(k.Table) ? new Row(k.Table, "", "", "", k.Values)
        : IsCombos(k.Table) ? new Row(k.Table, "Combo", k.Name, "", k.Values) : k.Table == StructureExtras.GroupTable ? new Row(k.Table, "Name", k.Name, "", k.Values) : new Row(k.Table, Array.Find(Walls, w => k.Table.StartsWith(w.Table, StringComparison.OrdinalIgnoreCase)).Field ?? (k.Table.StartsWith(AssignTables.ShellOverwrites, StringComparison.OrdinalIgnoreCase) ? "Area" : "Label"), k.Name[..at], k.Name[(at + 1)..], k.Values))];

    /// <summary>The file beside the program's that 0.4.121 to 0.4.125 kept the values in.</summary>
    public static string FileFor(string path) => path + ".design.json";

    static readonly (string Table, string Field)[] Walls = [(EdbEdits.PierOverwriteTable, "Pier"), (EdbEdits.SpandrelOverwriteTable, "Spandrel")];

    static bool IsCombos(string table) => Array.Exists(DesignChoices.ByTable, t => t.Table == table);

    static bool Said(string? value) => value is { Length: > 0 } && !value.Equals("Program Determined", StringComparison.OrdinalIgnoreCase);

    static IEnumerable<Kept> Of(StructuralModel m, bool fromText = false)
    {
        if (m.Target != ProgramOptions.Etabs) yield break;
        foreach (var (table, name, values) in FrameStandIns.Kept(m, fromText)) yield return new(table, name, values);
        foreach (var a in m.LineAssigns)
            foreach (var (table, rows) in a.Tables ?? [])
                if (EdbBracing.Has(table) && !fromText) continue; // in the frame's own records since 2026-12-31
                else if (AssignTables.IsDesignRows(table)) foreach (var each in rows) yield return new(table, a.Label + "@" + a.Story, each.Where(f => Said(f.Value)).ToDictionary());
                else if (rows is [var row, ..] && row.Where(f => f.Key is not ("Type" or "UniqueName" or "Story" or "Label") && Said(f.Value)
                    && (EdbModel.HasNoPlace(table, f.Key) || fromText && f.Key.StartsWith("BEff", StringComparison.Ordinal))).ToDictionary() is { Count: > 0 } values) // b-eff is in the .EDB, and ETABS's text has no word for it (WF, 2026-12-31)
                    yield return new(table, a.Label + "@" + a.Story, values);
        foreach (var a in m.AreaAssigns)
            foreach (var (table, rows) in a.Tables ?? [])
                if (AssignTables.IsDesignRows(table) && rows is [var row, ..] && row.Where(f => Said(f.Value) && !AssignTables.HasShellPlace(table, f.Key)).ToDictionary() is { Count: > 0 } values) yield return new(table, a.Label + "@" + a.Story, values);
        foreach (var (table, field) in Walls)
            foreach (var (name, rows) in (m.DefinitionTables ?? []).Where(t => t.Key.StartsWith(table, StringComparison.OrdinalIgnoreCase)))
                foreach (var row in rows)
                    if (row.Where(f => f.Key != field && f.Key != "Story" && Said(f.Value) && EdbSave.HasNoWallPlace(m, field == "Pier", f.Key)).ToDictionary() is { Count: > 0 } values)
                        yield return new(name, row.GetValueOrDefault(field) + "@" + row.GetValueOrDefault("Story"), values);
        // A composite design group is in the group's own record since 2026-12-31 (EdbSave.GroupUses.cs): only a model that goes in as its text file needs the row.
        if (fromText) foreach (var row in m.DefinitionTables?.GetValueOrDefault(StructureExtras.GroupTable) ?? [])
            if (row.GetValueOrDefault("Composite") == "Yes") yield return new(StructureExtras.GroupTable, row.GetValueOrDefault("Name") ?? "", new() { ["Composite"] = "Yes" });
        foreach (var d in ProgramForms.Designs(m.Target))
        {
            var table = d.TablePrefix + ProgramForms.Code(m, d.Kind);
            var none = EdbModel.PreferencesOf(m, table).Items.Where(p => p.At == EdbModel.NoPlace).Select(p => p.Key).ToList();
            if (none.Count > 0 && ProgramForms.Values(m, table).Where(v => none.Contains(v.Field.Key) && v.Value.Length > 0).ToDictionary(v => v.Field.Key, v => v.Value) is { Count: > 0 } values)
                yield return new(table, "", values);
        }
    }

    /// <summary>Puts the values as lines into the model's comments and log, before it is written. The length unit goes with them, as the
    /// file may be in other units when it is read again.</summary>
    public static void IntoLog(StructuralModel m)
    {
        if (m.Target == ProgramOptions.Etabs)
            ProjectInformation.SetKeptLines(m, [.. Of(m).Concat(StandInsThere(m)).Select(k => $"{ProjectInformation.KeptLine}[{(FrameStandIns.IsTable(k.Table) ? m.Units.Force + " " : "")}{m.Units.Length}]: {k.Table} | {k.Name} | {string.Join("; ", k.Values.Select(v => $"{v.Key} = {v.Value}"))}")]);
    }

    // A save in two halves comes here again with the sections it can write already in the shapes' place: their lines stay.
    static List<Kept> StandInsThere(StructuralModel m) => [.. InLog(m).Where(k => FrameStandIns.IsTable(k.Table) && FrameStandIns.Stands(m, k.Table, k.Name, k.Values))];

    /// <summary>Puts back only the frame section shapes a save had to write as other sections (FrameStandIns).</summary>
    internal static void ShapesBack(StructuralModel m) => PutBack(m, InLog(m).Where(k => FrameStandIns.IsTable(k.Table)));

    // A story's or a frame's name may hold a bar itself, so the name is all between the first and the last one.
    [GeneratedRegex(@"^\[(?<unit>[^\]]*)\]: (?<table>.+?) \| (?<name>.*) \| (?<values>.+)$")]
    private static partial Regex Line();

    /// <summary>The values the model's comments and log hold, in the model's own units.</summary>
    static List<Kept> InLog(StructuralModel m)
    {
        var all = new List<Kept>();
        foreach (var line in ProjectInformation.LogLines(m).Where(l => l.StartsWith(ProjectInformation.KeptLine, StringComparison.Ordinal)))
        {
            // A line someone changed by hand in the program is read as far as it still says a value.
            if (Line().Match(line[ProjectInformation.KeptLine.Length..].TrimEnd()) is not { Success: true } said) continue;
            var (table, values) = (said.Groups["table"].Value, new Dictionary<string, string>());
            foreach (var pair in said.Groups["values"].Value.Split("; "))
                if (pair.Split(" = ", 2) is [var key, var value] && value.Trim().Length > 0) values[key.Trim()] = InUnits(table, key.Trim(), value.Trim(), said.Groups["unit"].Value, m.Units.Length);
            if (FrameStandIns.IsTable(table) && said.Groups["unit"].Value.Split(' ') is [var force, var length])
                values = FrameStandIns.InUnits(values, new Units { Force = force, Length = length, Temperature = m.Units.Temperature }, m.Units);
            if (values.Count > 0) all.Add(new(table, said.Groups["name"].Value.Trim(), values));
        }
        return all;
    }

    /// <summary>True for a kept value that is a length.</summary>
    public static bool LengthIn(string table, string field) => (AssignTables.IsDesignRows(table) && !ProgramForms.IsOverwrite(table) ? ModelUnits.FieldDim(field) : DesignUnits.FieldDim(table, field)) == ModelUnits.Dim.Len;

    static string InUnits(string table, string field, string value, string from, string to) =>
        !FrameStandIns.IsTable(table) && LengthIn(table, field) && ModelUnits.LengthM(from) is { } theirs && ModelUnits.LengthM(to) is { } ours && theirs != ours
        && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            ? ModelUnits.Round(number * theirs / ours).ToString(CultureInfo.InvariantCulture) : value;

    /// <summary>Takes away the file an earlier version kept beside the program's, once the values are in the program's own.</summary>
    public static void DropBeside(string path) { if (File.Exists(FileFor(path))) File.Delete(FileFor(path)); }

    /// <summary>Puts them back into a model just read from its file. A frame or wall that is not there any more, or a design by
    /// another code now, keeps its values out. Returns what was put back, in words, or "".</summary>
    /// <param name="placelessOnly">For the model a save compares with: a value the file beside it holds and the program's own file has a
    /// place for since (a Chinese pier's end column) is left out, so that the save writes it there.</param>
    public static string Read(StructuralModel m, string path, bool placelessOnly = false)
    {
        if (m.Target != ProgramOptions.Etabs) return "";
        // The model a save compares with has the sections the file itself holds.
        // A value an earlier version kept in the log and the file has a place for since is no part of that model, so the save writes it there.
        if (InLog(m).Where(k => !placelessOnly || !FrameStandIns.IsTable(k.Table)).Select(k => placelessOnly ? k with { Values = k.Values.Where(v => !HasPlace(m, k, v.Key)).ToDictionary() } : k).Where(k => k.Values.Count > 0).ToList() is { Count: > 0 } held)
        {
            var put = PutBack(m, held);
            return put.Count == 0 ? "" : $"Design values the program itself does not keep, read from the file's Comments and Log: {string.Join(", ", put.Take(6))}{(put.Count > 6 ? $" and {put.Count - 6} more" : "")}.";
        }
        if (!File.Exists(FileFor(path))) return "";
        List<Kept> all;
        try { all = JsonSerializer.Deserialize<List<Kept>>(File.ReadAllText(FileFor(path))) ?? []; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return $"{Path.GetFileName(FileFor(path))}, the Engine's design values beside the file, could not be read ({ex.Message})."; }
        if (placelessOnly)
            all = [.. all.Select(k => k with { Values = k.Values.Where(v => !HasPlace(m, k, v.Key)).ToDictionary() }).Where(k => k.Values.Count > 0)];
        var back = PutBack(m, all);
        return back.Count == 0 ? "" : $"Design values the program's own file does not hold, put back from {Path.GetFileName(FileFor(path))}: {string.Join(", ", back.Take(6))}{(back.Count > 6 ? $" and {back.Count - 6} more" : "")}.";
    }

    static bool HasPlace(StructuralModel m, Kept k, string field) => EdbBracing.Has(k.Table) || k.Table == StructureExtras.GroupTable || IsCombos(k.Table) || AssignTables.HasShellPlace(k.Table, field) || k.Name.Length == 0 && k.Table.StartsWith("Concrete Shell Preferences", StringComparison.OrdinalIgnoreCase)
            && EdbModel.PreferencesOf(m, k.Table).Items.Any(p => p.Key == field && p.At != EdbModel.NoPlace) || k.Name.Length > 0 && !IsCombos(k.Table) && !FrameStandIns.IsTable(k.Table)
        && !AssignTables.IsDesignRows(k.Table) && (Array.Find(Walls, w => k.Table.StartsWith(w.Table, StringComparison.OrdinalIgnoreCase)) is { Field: { } wall } ? !EdbSave.HasNoWallPlace(m, wall == "Pier", field) : !EdbModel.HasNoPlace(k.Table, field));

    /// <summary>Gives a model just read from the .EDB the values another model of the same file has beside it, both in the same units.</summary>
    public static void Carry(StructuralModel from, StructuralModel to) => PutBack(to, Of(from));

    static List<string> PutBack(StructuralModel m, IEnumerable<Kept> read)
    {
        var all = read.ToList();
        var codes = ProgramForms.Designs(m.Target).Select(d => ProgramForms.Code(m, d.Kind)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var back = new List<string>();
        // The bracing and stud rows of a frame come back together, in place of those it has.
        foreach (var rows in all.Where(k => AssignTables.IsDesignRows(k.Table)).GroupBy(k => (k.Table, k.Name)))
            if ((rows.Key.Table.StartsWith(AssignTables.ShellOverwrites, StringComparison.OrdinalIgnoreCase) ? m.AreaAssigns.Find(a => a.Label + "@" + a.Story == rows.Key.Name) : (Assign?)m.LineAssigns.Find(a => a.Label + "@" + a.Story == rows.Key.Name)) is { } braced)
            {
                // An area's other overwrites are in its own record, so the log's join them.
                var own = braced is AreaAssign ? braced.Tables?.GetValueOrDefault(rows.Key.Table)?.FirstOrDefault() : null;
                AssignTables.Set(braced, new Dictionary<string, List<Dictionary<string, string>>> { [rows.Key.Table] = [.. rows.Select(r => new Dictionary<string, string>((own ?? []).Where(f => !r.Values.ContainsKey(f.Key)).Concat(r.Values)))] });
                back.Add($"{rows.Key.Name} {rows.Key.Table} ({rows.Count()})");
            }
        foreach (var k in all.Where(k => !AssignTables.IsDesignRows(k.Table)))
        {
            if (FrameStandIns.IsTable(k.Table)) { if (FrameStandIns.PutBack(m, k.Table, k.Name, k.Values)) back.Add($"section {k.Name}"); continue; }
            if (k.Table == StructureExtras.GroupTable)
            {
                if (k.Name != "All" && !DesignChoices.HasGroup(m, k.Name)) continue;
                StructureExtras.Set(m, k.Table, k.Name, new Dictionary<string, string>(StructureExtras.Get(m, k.Table, k.Name)) { ["Composite"] = "Yes" });
                back.Add($"{k.Name} a composite design group");
                continue;
            }
            if (IsCombos(k.Table))
            {
                if (Array.Find(DesignChoices.ByTable, t => t.Table == k.Table && t.Type == k.Values.GetValueOrDefault("ComboType")) is not { Kind: { } design } t || !m.Combos.Exists(c => c.Name == k.Name)) continue;
                DesignChoices.Set(m, design, t.Item, string.Join(";", DesignChoices.Picked(m, design, t.Item).Append(k.Name).Distinct()));
                back.Add($"{k.Name} for {t.Type}");
                continue;
            }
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
