using System.Globalization;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Sap2000;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

namespace CsiProMax.Assistant.Etabs;

/// <summary>
/// The few design values an .EDB has no place for (DesignKept: CSA A23.3-19's slab factors, a composite beam's slab widths...),
/// put into ETABS through its own tables when the Engine's Run has the model open there, as SapDesignAtRun does for SAP2000 and
/// SAFE (Ahmed 2026-12-24, "find a way so that everything is closed clearly"). ETABS loses some of them as it saves, so they go in at every
/// run. Each value is read back; one ETABS did not take is named in the Run Report. Not proven on ETABS yet.
/// </summary>
public static class EtabsDesignAtRun
{
    static string Plain(string x) => new(x.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    /// <summary>
    /// The same without an Engine Run (Ahmed 2026-12-30, "literally everything"): the model the engineer opened in the program has these
    /// settings in its Comments and Log only, so they are read from its saved file and put into the program's tables, where the design
    /// uses them until the program is closed. It is the engineer's to ask for: what they changed in the program since would be put back.
    /// </summary>
    public static readonly Tool PutBack = new("put_back_design_settings",
        $"Puts the design settings that {CsiProgram.Etabs.Name}'s own file does not keep (saved by the Engine in the model's Comments and Log: slab Phi factors of CSA A23.3-19, a composite beam's slab widths, Concrete Shell Design overwrites, bracing...) into the open model through its design tables, reads each back and says which ones the program did not take. For a model edited in the Engine and then opened in {CsiProgram.Etabs.Name} itself; an Engine Run does it by itself. Use it before run_design. It overwrites those settings where the engineer changed them in {CsiProgram.Etabs.Name} since.",
        """{"type":"object","properties":{}}""", Ask.Changes, (_, e) => Back(e), _ => "Put the Engine's design settings into the model");

    static JsonNode Back(ICsiLink link)
    {
        if (link is OfflineEtabs) throw new ToolInputException("The Engine's model has these settings already; its Run puts them into the program.");
        var path = link.Info().File;
        if (!File.Exists(path) || !Path.GetExtension(path).Equals(".edb", StringComparison.OrdinalIgnoreCase)) throw new ToolInputException($"The open model has no saved {link.Program.Name} file to read the settings from. Save it first.");
        if (ProgramModelOpen.ReadItself(path) is not { } read) throw new ToolInputException($"{Path.GetFileName(path)} could not be read by CSI ProMax itself (saved by a version before 20?), so its kept design settings are not known.");
        var said = PutInto(link, read.Model);
        return new JsonObject { ["result"] = said.Count == 0 ? $"{Path.GetFileName(path)} holds no design setting that {link.Program.Name} does not keep itself: nothing to put back." : string.Join(" ", said) };
    }

    /// <summary>How long the program may take over one table before the Run stops waiting. ETABS works out every section of the model again at
    /// each table of shapes: 10 to 49 s a table on a small model with 19 shapes (PC check, 2026-12-30), more on a large one. // ETABS itself
    /// </summary>
    internal static TimeSpan TableLimit = TimeSpan.FromMinutes(10);

    /// <summary>The section shapes the program did not come back from, "table|name": the next Run leaves them out. Their stand-ins are in the file.</summary>
    internal static readonly HashSet<string> NeverCameBack = new(StringComparer.OrdinalIgnoreCase);

    static string Id(DesignKept.Row row) => row.Table + "|" + row.Name;

    /// <summary>
    /// Puts them in and says what was done, for the Run Report; nothing to do says nothing. <paramref name="say"/> is told each table of
    /// section shapes before it goes in. A program that does not come back from a table ends it with a <see cref="EtabsException.NoAnswer"/>
    /// failure that names the table: nothing more can be asked of that window.
    /// </summary>
    public static List<string> PutInto(ICsiLink link, StructuralModel model, Action<string>? say = null, bool fromText = false)
    {
        try
        {
            var rows = DesignKept.Rows(model, fromText);
            force = model.Units.Force;
            var put = rows.Count == 0 ? [] : Put(link, rows, model.Units.Length, say);
            // A table of section shapes that went in has had every section worked out again already.
            if (!rows.Exists(r => r.Kind == "Section")) put.AddRange(WorkOutAgain(link, EdbSave.WorkedOutClose(model), say));
            return put;
        }
        catch (Exception ex) when (SapDesignAtRun.Expected(ex) && ex is not EtabsException { NoAnswer: true }) { return [SapDesignAtRun.NotIn(link, ex)]; }
    }

    /// <summary>
    /// ETABS works every section of the model out again when a table of plain sections goes in (PC check NPZ10, 2026-12-31: the torsion constant of a
    /// steel I turned 30 degrees became ETABS's own), so the sections whose torsion or shear values the Engine only comes close to are the
    /// program's own before the analysis. One plain section's row goes back as the program gave it: no size changes. // ETABS itself
    /// </summary>
    static List<string> WorkOutAgain(ICsiLink link, List<string> names, Action<string>? say)
    {
        if (names.Count == 0) return [];
        var program = link.Program.Name;
        var what = $"section{(names.Count == 1 ? "" : "s")} {string.Join(", ", names.Take(8))}{(names.Count > 8 ? $" and {names.Count - 8} more" : "")}";
        var tables = link.Tables();
        foreach (var plain in new[] { "Concrete Rectangular", "Steel I/Wide Flange" })
        {
            if (Model.FrameTableShapes.Table(plain) is not { } name || tables.FirstOrDefault(t => Plain(t.Name) == Plain(name) || Plain(t.Key) == Plain(name)) is not { } table) continue;
            if (SapDesignAtRun.Rows(link, table.Key).FirstOrDefault() is not { } row) continue;
            var sent = row.Where(v => v.Value.Length > 0).ToDictionary(v => v.Key, v => v.Value, StringComparer.OrdinalIgnoreCase);
            var id = new DesignKept.Row(name, "Section", row.GetValueOrDefault("Name") ?? "", "", sent);
            lock (NeverCameBack) if (NeverCameBack.Contains(Id(id))) return [];
            say?.Invoke($"{program} works out the torsion and shear values of {what} itself (it works all its sections out again, which can take minutes)");
            var before = names.Select(n => Torsion(link, n)).ToList();
            string? no = null;
            Within(link, [id], TableLimit, () => { try { EditableTables.Put(link, table.Key, "Name", [sent], Import); } catch (EtabsException ex) when (!ex.NoAnswer) { no = ex.Message; } });
            if (no is not null) return [$"{program} did not work the torsion and shear values of {what} out again, so they are the Engine's, close to its own: {no}"];
            var changed = names.Zip(before).Select(n => (Name: n.First, Was: n.Second, Is: Torsion(link, n.First))).Where(n => n.Was is > 0 && n.Is is > 0 && Math.Abs(n.Is.Value / n.Was.Value - 1) > 1e-6).ToList();
            return [$"{program} worked out the torsion and shear values of {what} itself{(changed.Count == 0 ? "; no torsion constant changed" : ". Torsion constants that changed: " + string.Join(", ", changed.Take(8).Select(c => FormattableString.Invariant($"{c.Name} by {(c.Is!.Value / c.Was!.Value - 1) * 100:0.##}%"))))}."];
        }
        return [$"The torsion and shear values of {what} are the Engine's, close to {program}'s own: the model has no plain section to have them worked out again with."];
    }

    static double? Torsion(ICsiLink link, string name)
    {
        try
        {
            return (double?)link.Raw($"read section {name}'s torsion constant", m =>
            {
                double a = 0, as2 = 0, as3 = 0, j = 0, i22 = 0, i33 = 0, s22 = 0, s33 = 0, z22 = 0, z33 = 0, r22 = 0, r33 = 0;
                return Convert.ToInt32(m.PropFrame.GetSectProps(name, ref a, ref as2, ref as3, ref j, ref i22, ref i33, ref s22, ref s33, ref z22, ref z33, ref r22, ref r33)) == 0 ? j : (double?)null;
            });
        }
        catch (EtabsException ex) when (!ex.NoAnswer) { return null; }
    }

    /// <summary>The work on these rows, for at most the time given whatever the link itself allows for a call.</summary>
    static void Within(ICsiLink link, List<DesignKept.Row> rows, TimeSpan limit, Action work)
    {
        var (shapes, ours) = (rows[0].Kind == "Section", force);
        string? why = null;
        try
        {
            var done = Task.Run(() => { force = ours; work(); });
            if (((IAsyncResult)done).AsyncWaitHandle.WaitOne(limit)) { done.GetAwaiter().GetResult(); return; }
        }
        catch (EtabsException ex) when (ex.NoAnswer) { why = ex.Message; }
        var tables = rows.Select(r => r.Table).Distinct().ToList();
        var what = shapes ? $"{Sections(rows)}{(tables.Count == 1 ? $" ({tables[0]})" : "")}" : $"the table '{tables[0]}'";
        if (shapes) lock (NeverCameBack) foreach (var row in rows) NeverCameBack.Add(Id(row));
        throw new EtabsException($"{link.Program.Name} did not come back from putting in {what}." + (shapes
            ? $" Run again: until CSI ProMax is closed, a Run leaves {(rows.Count == 1 ? "it" : "them")} as the section of the same properties that the file has, which the analysis uses."
            : "") + (why is null ? "" : " " + why)) { NoAnswer = true };
    }

    static string Sections(List<DesignKept.Row> rows) => $"section{(rows.Count == 1 ? "" : "s")} {string.Join(", ", rows.Select(r => r.Name))}";

    /// <summary>What the program's table does not show of a row that was sent.</summary>
    internal static Dictionary<string, string> NotTaken(DesignKept.Row row, Dictionary<string, string> key, List<Dictionary<string, string>> has)
    {
        // A frame has a row for each point or part it is braced or studded at: this one is there when any of its rows says it whole.
        if (Model.AssignTables.IsDesignRows(row.Table)) return has.Exists(r => Missing([r], key, row.Values).Count == 0) ? [] : row.Values;
        var gone = Missing(has, key, row.Values);
        // ETABS 23.2's own .$et of O1 (2026-12-30) has the castellated beam's hole as it was sent, 150 wide and 200 high, though its table // ETABS itself
        // did not read back so: these two alone are not a refusal.
        return row.Table == Model.FrameTableShapes.Table("Steel Castellated") && gone.Keys.All(k => k is "HoleWidth" or "HoleHeight") ? [] : gone;
    }

    static List<string> Put(ICsiLink link, List<DesignKept.Row> rows, string length, Action<string>? say)
    {
        var program = link.Program.Name;
        List<DesignKept.Row> left;
        lock (NeverCameBack) left = [.. rows.Where(r => NeverCameBack.Contains(Id(r)))];
        rows = [.. rows.Except(left)];
        var names = link.Tables();
        var (taken, missed, why) = (new List<string>(), new List<string>(), new List<string>());
        // The tables of all the section shapes go in with one apply: one each took ETABS 7 minutes for 17 of them. // ETABS itself
        var shapes = rows.Where(r => r.Kind == "Section").ToList();
        var together = false;
        if (shapes.Select(r => r.Table).Distinct().Count() is > 1 and var many)
        {
            say?.Invoke($"Putting {Sections(shapes)} into {program}, all at once ({many} tables; it works all its sections out again, which can take minutes)");
            Within(link, shapes, TimeSpan.FromTicks(Math.Min(TableLimit.Ticks * many, TableLimit.Ticks * 3)), () =>
            {
                EditableTables.ClearStaged(link, "make ready for the section shapes");
                var staged = 0;
                foreach (var group in shapes.GroupBy(r => (r.Table, r.Kind)))
                    if (TableOf(group.Key.Table) is { } table)
                        // One that can't be made ready goes in on its own below, where its reason is said.
                        try { EditableTables.Put(link, table.Key, "Name", Lines(SentTo(table, group), null), Import, stageOnly: true); staged++; }
                        catch (EtabsException ex) when (!ex.NoAnswer) { }
                if (staged > 0) try { EditableTables.ApplyStaged(link, Import); together = true; } catch (EtabsException ex) when (!ex.NoAnswer) { }
            });
        }
        foreach (var group in rows.GroupBy(r => (r.Table, r.Kind))) Within(link, [.. group], TableLimit, () => PutTable(group));
        TableName? TableOf(string name) => names.FirstOrDefault(t => Plain(t.Name) == Plain(name) || Plain(t.Key) == Plain(name));
        List<(DesignKept.Row Row, Dictionary<string, string> Key)> SentTo(TableName? table, IGrouping<(string Table, string Kind), DesignKept.Row> group)
        {
            var sent = new List<(DesignKept.Row Row, Dictionary<string, string> Key)>();
            var units = table is null ? [] : UnitsOf(link, table.Key);
            foreach (var whole in group.Select(g => g with { Values = InUnits(group.Key.Table, g.Values, length, units) }))
            {
                var row = whole;
                // ETABS's joist table has no property modifiers, and one field it does not know refuses the section whole (PC check, 2026-12-30). // ETABS itself
                // A modifier of 1 changes nothing; another one is named as not taken.
                // A precast girder's sketch type only picks which picture the form draws, and its table has no such field either.
                if (row.Kind == "Section" && units.Count > 0 && row.Values.Where(v => Model.FrameTableShapes.IsModifier(v.Key) || v.Key == "SketchType").Where(v => !units.ContainsKey(v.Key)).ToDictionary() is { Count: > 0 } none)
                {
                    row = row with { Values = row.Values.Where(v => !none.ContainsKey(v.Key)).ToDictionary() };
                    if (Said(row, none.Where(v => v.Value != "1" && v.Key != "SketchType")).Except(missed).ToList() is { Count: > 0 } lost) { missed.AddRange(lost); why.Add($"{program}'s table '{group.Key.Table}' has no property modifiers."); }
                }
                if (KeyOf(row, table is null || row.Kind is not ("Label" or "Area") ? null : UniqueName(link, row)) is { } key) sent.Add((row, key)); else missed.AddRange(Said(row, row.Values));
            }
            return sent;
        }
        void PutTable(IGrouping<(string Table, string Kind), DesignKept.Row> group)
        {
            var table = TableOf(group.Key.Table);
            if (table is null) why.Add($"{program} has no table {group.Key.Table}");
            var sent = SentTo(table, group);
            var has = together && group.Key.Kind == "Section" && table is not null ? SapDesignAtRun.Rows(link, table.Key) : null;
            // In already, with all the shapes' tables at once.
            if (has is not null && sent.TrueForAll(s => NotTaken(s.Row, s.Key, has).Count == 0)) { taken.AddRange(sent.SelectMany(s => Said(s.Row, s.Row.Values))); return; }
            if (table is not null && sent.Count > 0)
            {
                if (group.Key.Kind == "Section") say?.Invoke($"Putting {Sections([.. group])} into {program} ({group.Key.Table})");
                // All of a table at once; when it is refused, each field on its own, so one value ETABS does not take stops no other. // ETABS itself
                var fields = sent.SelectMany(s => s.Row.Values.Keys).Distinct().ToList();
                log = "";
                if (Send(link, table.Key, sent, null) is { } refused)
                    // A section's fields make one shape together: one of them alone is no section, so it is not tried.
                    if (fields.Count == 1 || group.Key.Kind == "Section") why.Add(refused); else foreach (var field in fields) if (Send(link, table.Key, sent, field) is { } no) why.Add(no);
            }
            has = table is null ? [] : SapDesignAtRun.Rows(link, table.Key);
            foreach (var (row, key) in sent)
            {
                var gone = NotTaken(row, key, has);
                // Taken by its answer, not by its table: what it wrote about the import is the only word on why.
                if (gone.Count > 0 && log is { Length: > 0 } said) why.Add($"{program} answered that it read '{group.Key.Table}'. Its rows by the group All: {EditableTables.RowsByAll}. Its import log: {EditableTables.LogCut(said)}");
                missed.AddRange(Said(row, gone));
                taken.AddRange(Said(row, row.Values.Where(v => !gone.ContainsKey(v.Key))));
            }
        }
        static string List(List<string> what) => string.Join(", ", what.Take(8)) + (what.Count > 8 ? $" and {what.Count - 8} more" : "");
        var said = new List<string>();
        if (left.Count > 0) said.Add($"{program} did not come back from {(left.Count == 1 ? "this section" : "these sections")} in an earlier Run, so {(left.Count == 1 ? "it is" : "they are")} left as the section of the same properties that the file has: {List([.. left.Select(r => r.Name)])}. The analysis is the same; a design of {(left.Count == 1 ? "it" : "them")} is of that section.");
        if (taken.Count > 0) said.Add($"{taken.Count} design setting{(taken.Count == 1 ? "" : "s")} put into {program} through its own tables: {List(taken)}.");
        if (missed.Count > 0) said.Add($"{program} did not take {missed.Count} design setting{(missed.Count == 1 ? "" : "s")}, so its design is without {(missed.Count == 1 ? "it" : "them")}: {List(missed)}.{string.Concat(why.Distinct().Take(3).Select(w => " " + w))}");
        return said;
    }

    static IEnumerable<string> Said(DesignKept.Row row, IEnumerable<KeyValuePair<string, string>> values) => values.Select(v => (row.Name.Length > 0 ? (row.Kind == "Section" ? $"section {row.Name} " : $"{row.Name} at {row.Story} ") : "") + $"{v.Key} {v.Value}");

    /// <summary>The fields that name the row in the program's table: a frame's unique name, a wall's label and story, none for the preferences' one row.
    /// Null for a frame the program does not know.</summary>
    internal static Dictionary<string, string>? KeyOf(DesignKept.Row row, string? unique) => row.Kind switch
    {
        "" => new(),
        "Section" => new() { ["Name"] = row.Name },
        "Label" => unique is { Length: > 0 } ? new() { ["UniqueName"] = unique } : null,
        "Area" => unique is { Length: > 0 } ? new() { ["AreaName"] = unique } : null,
        "Combo" => new() { ["ComboType"] = row.Values.GetValueOrDefault("ComboType") ?? "", ["ComboName"] = row.Name },
        "Name" => new() { ["Name"] = row.Name },
        _ => new() { [row.Kind] = row.Name, ["Story"] = row.Story },
    };

    /// <summary>The unit each of the table's fields is in, as the program says it.</summary>
    static Dictionary<string, string> UnitsOf(ICsiLink link, string table) => (Dictionary<string, string>)link.Raw($"read the units of '{table}'", m =>
    {
        int version = 0, n = 0; string[] keys = [], names = [], about = [], units = []; bool[] importable = [];
        var of = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (Convert.ToInt32(m.DatabaseTables.GetAllFieldsInTable(table, ref version, ref n, ref keys, ref names, ref about, ref units, ref importable)) != 0 || keys is null || units is null) return of;
        for (var i = 0; i < Math.Min(keys.Length, units.Length); i++) of[keys[i]] = units[i] ?? "";
        return of;
    })!;

    /// <summary>The model's lengths in the unit the program's table is in; every other kept value has no unit.</summary>
    internal static Dictionary<string, string> InUnits(string table, Dictionary<string, string> values, string length, Dictionary<string, string> units) => values.ToDictionary(v => v.Key, v =>
        FrameStandIns.IsTable(table) ? ShapeValue(v.Key, v.Value, values, length, units) :
        DesignKept.LengthIn(table, v.Key) && units.TryGetValue(v.Key, out var unit) && ModelUnits.LengthM(unit) is { } theirs && ModelUnits.LengthM(length) is { } ours && theirs != ours
            && double.TryParse(v.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            ? ModelUnits.Round(number * ours / theirs).ToString(CultureInfo.InvariantCulture) : v.Value);

    // A section's form has areas, inertias and forces too: the table's own words say its length and, where it has one, its force.
    static string ShapeValue(string field, string value, Dictionary<string, string> row, string length, Dictionary<string, string> units)
    {
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || !units.TryGetValue(field, out var said) || said.Length == 0) return value;
        var words = System.Text.RegularExpressions.Regex.Split(said, @"[^A-Za-z]+").Where(w => w.Length > 0).ToList();
        var (theirs, force) = (words.FirstOrDefault(w => ModelUnits.LengthM(w) is not null) ?? length, words.FirstOrDefault(w => ModelUnits.ForceKn(w) is not null) ?? Force);
        var factor = FrameStandIns.Factor(field, row, new CsiProMax.Model.Units { Force = Force, Length = length }, new CsiProMax.Model.Units { Force = force, Length = theirs });
        return factor == 1 ? value : ModelUnits.Round(number * factor).ToString(CultureInfo.InvariantCulture);
    }

    // The model's own force unit, for a joist's weight and capacities.
    [ThreadStatic] static string? force;
    static string Force => force ?? "kN";

    static string? UniqueName(ICsiLink link, DesignKept.Row row) => (string?)link.Raw($"find {(row.Kind == "Area" ? "area" : "frame")} {row.Name} at {row.Story}", m =>
    {
        string name = "";
        return Convert.ToInt32(row.Kind == "Area" ? m.AreaObj.GetNameFromLabel(row.Name, row.Story, ref name) : m.FrameObj.GetNameFromLabel(row.Name, row.Story, ref name)) == 0 ? name : null;
    });

    /// <summary>What tells one row of the table from another: with many rows for a frame, all of the row.</summary>
    static string KeyFields(string table, (DesignKept.Row Row, Dictionary<string, string> Key) sent) =>
        string.Join("|", Model.AssignTables.IsDesignRows(sent.Row.Table) ? sent.Key.Keys.Concat(Model.AssignTables.Tables[sent.Row.Table].Fields.Select(f => f.Key)) : sent.Key.Keys);

    // The link gives a call that starts with "import " its long limit: a large model's sections may take more than 3 minutes. TableLimit ends it.
    const string Import = "import the section shapes";

    static List<IReadOnlyDictionary<string, string>> Lines(List<(DesignKept.Row Row, Dictionary<string, string> Key)> sent, string? field) => sent.Where(s => field is null || s.Row.Values.ContainsKey(field)).Select(s =>
    {
        var row = new Dictionary<string, string>(s.Key, StringComparer.OrdinalIgnoreCase);
        foreach (var (f, v) in s.Row.Values) if (field is null || f == field) row[f] = v;
        return (IReadOnlyDictionary<string, string>)row;
    }).ToList();

    // The program's import log of the last table it answered for.
    [ThreadStatic] static string? log;
    static string? Note(string said) { log = said; return null; }

    /// <summary>Null when the table took the rows (of one field, or of all), else why not.</summary>
    static string? Send(ICsiLink link, string table, List<(DesignKept.Row Row, Dictionary<string, string> Key)> sent, string? field)
    {
        try { return EditableTables.Put(link, table, KeyFields(table, sent[0]), Lines(sent, field), sent[0].Row.Kind == "Section" ? Import : "put the design settings in") is { } said ? Note(said) : null; }
        catch (EtabsException ex) when (!ex.NoAnswer) { return ex.Message; }
    }

    /// <summary>The values the program's row does not show after they were sent.</summary>
    internal static Dictionary<string, string> Missing(List<Dictionary<string, string>> rows, Dictionary<string, string> key, Dictionary<string, string> values)
    {
        var of = rows.Where(r => key.All(k => r.TryGetValue(k.Key, out var v) && v.Equals(k.Value, StringComparison.OrdinalIgnoreCase))).ToList();
        // A frame has several bracing points: the row that shows the most of these values is theirs.
        var row = of.MinBy(r => SapDesignAtRun.Missing([r], [.. values.Select(v => new SapKept.Item("", "", "", v.Key, v.Value))]).Count);
        return values.Where(v => row is null || SapDesignAtRun.Missing([row], [new("", "", "", v.Key, v.Value)]).Count > 0).ToDictionary();
    }
}
