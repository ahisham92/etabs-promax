using System.Globalization;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;

namespace CsiProMax.Assistant.Sap2000;

/// <summary>
/// Every design combination at every station of the concrete columns, as SAP2000's Concrete Column Design Information lists them. Its own table of a design holds only the
/// governing ones (error 39 of the 0.5.2 test; Ahmed 2027-01-02: all of them are to be shown). SAP2000 is told to design for one combination at a time, in the run copy and
/// after all else is read, so each row is its own, for every design code: equal to its form in all 18 rows of a column of the model DM (SAP2000 26.3, 2027-01-02).
/// The rows of a column are kept only when the largest of them are the values the design for all combinations gave.
/// ETABS 23.2's form lists them the same way (c7-concrete-column of 2027-01-01, F92), so its columns are designed one combination at a time too; its table is the one of its own
/// summary, and a column whose rows do not give back the design for all combinations keeps the governing ones. // ETABS itself
/// The automatic combinations go when they are turned off, so copies of all of them are designed, and the rows carry the combinations' own names.
/// </summary>
internal static class SapColumnCombos
{
    /// <summary>SAP2000's own name for the table behind the form's Tabular Data.</summary>
    internal const string Name = "Concrete Details 1 - Column Summary Data";
    const string Mark = "CPM~";
    static readonly string[] Values = ["As", "PMMArea", "PMMRatio", "VMajRebar", "VMinRebar"];

    static int Code(object? answer) => Convert.ToInt32(answer, CultureInfo.InvariantCulture);
    static void Must(ICsiLink link, string what, Func<dynamic, object?> call)
    {
        if (Code(link.Raw(what, call)) is not 0 and var no) throw new EtabsException($"{link.Program.Name} answered {no} when asked to {what}");
    }

    /// <summary>Reads them; null, with the reason in <paramref name="said"/>, when they can't be had or would take longer than <paramref name="most"/>.
    /// <paramref name="restore"/>: the program stays open after the Run, so its combinations and its design for all of them are put back.</summary>
    internal static JsonObject? Read(ICsiLink link, TableName table, TimeSpan most, bool restore, Func<bool> cancelled, List<string> said)
    {
        var (names, auto) = ((string[], bool))link.Raw("read the concrete design's combinations", m =>
        {
            int n = 0; string[] all = []; var on = false;
            Code(m.DesignConcrete.GetComboStrength(ref n, ref all));
            Code(m.DesignConcrete.GetComboAutoGenerate(ref on));
            return ((all ?? []).Take(n).ToArray(), on);
        })!;
        if (names.Length < 2) return null; // the one there is stands in every row already
        var governing = link.ReadTable(table.Key, null, null);
        if (governing.Rows.Count == 0) return null;
        // ETABS designs a large building for a minute or more each time: known from its table, so nothing is started there. // ETABS itself
        if (link.Program.Key != CsiProgram.Sap2000.Key && (long)governing.Rows.Count * names.Length > 20_000)
        {
            said.Add($"The concrete columns' design information lists the governing combination of each station only: {governing.Rows.Count:N0} places and {names.Length} combinations are too many to design one at a time.");
            return null;
        }
        var defs = Combos.AsRan(link, new Dictionary<string, Combos.Def>(), names, designed: true);
        if (names.FirstOrDefault(n => !defs.ContainsKey(n)) is { } unknown) { said.Add($"The concrete columns' rows of each combination were not read: {link.Program.Name} did not tell what {unknown} is made of."); return null; }
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var tables = new List<(string Combo, TableData Rows)>();
        try
        {
            foreach (var d in names.Select(n => defs[n]))
            {
                var kind = d.Type switch { "linear" => 0, "envelope" => 1, "absolute" => 2, "srss" => 3, _ => 4 };
                Must(link, $"add a copy of {d.Name}", m => m.RespCombo.Add(Mark + d.Name, kind));
                foreach (var (part, isCombo, factor) in d.Parts)
                    Must(link, $"add {part} to the copy of {d.Name}", m => { var k = isCombo ? 1 : 0; return m.RespCombo.SetCaseList(Mark + d.Name, ref k, part, factor); });
            }
            if (auto) Must(link, "turn the automatic combinations off", m => m.DesignConcrete.SetComboAutoGenerate(false));
            foreach (var n in names) link.Raw("leave a combination out of the design", m => m.DesignConcrete.SetComboStrength(n, false)); // one that is gone already answers an error
            for (var i = 0; i < names.Length; i++)
            {
                if (cancelled()) return null;
                // Without the results deleted first, the steel keeps the combination of the design before (the PC's trial).
                Must(link, "delete the concrete design's results", m => m.DesignConcrete.DeleteResults());
                if (i > 0) Must(link, "leave a combination out of the design", m => m.DesignConcrete.SetComboStrength(Mark + names[i - 1], false));
                Must(link, $"design for {names[i]} alone", m => m.DesignConcrete.SetComboStrength(Mark + names[i], true));
                Must(link, $"design for {names[i]} alone", m => m.DesignConcrete.StartDesign());
                // A table read before in the Run is answered from what was kept: the design for all combinations came back six times (the PC's Run of DM, 2027-01-02).
                PackSession.Forget(link);
                var one = link.ReadTable(table.Key, null, null);
                if (Another(one, names, Mark + names[i]) is { } other) throw new EtabsException($"{link.Program.Name}'s table names {other} after a design for {names[i]} alone");
                tables.Add((names[i], one));
                if (clock.Elapsed * ((double)names.Length / (i + 1)) > most && i + 1 < names.Length)
                {
                    said.Add($"The concrete columns' design information lists the governing combination of each station only: designing this model for each of its {names.Length} combinations would take {link.Program.Name} about {clock.Elapsed.TotalSeconds * names.Length / (i + 1):0} s.");
                    return null;
                }
            }
            return Together(governing, tables, table.Name, said);
        }
        finally
        {
            PackSession.Forget(link); // the last one's rows are not the design's for all combinations
            if (restore)
                try
                {
                    foreach (var n in names) link.Raw("take a copied combination off again", m => m.RespCombo.Delete(Mark + n));
                    if (auto) link.Raw("turn the automatic combinations on again", m => m.DesignConcrete.SetComboAutoGenerate(true));
                    foreach (var n in names) link.Raw("put a combination back in the design", m => m.DesignConcrete.SetComboStrength(n, true));
                    link.Raw("delete the concrete design's results", m => m.DesignConcrete.DeleteResults());
                    Must(link, "design for all combinations again", m => m.DesignConcrete.StartDesign());
                }
                catch (Exception ex) when (ex is EtabsException or InvalidOperationException) { said.Add(link.Program.Name + " was left open without its design for all combinations; start the concrete design there again to see it: " + ex.Message); }
        }
    }

    /// <summary>The tables of the designs for one combination each as one, a column's rows combination by combination. A column is left out when the largest of its rows are not
    /// the values of <paramref name="governing"/>, the design for all of them.</summary>
    internal static JsonObject? Together(TableData governing, IReadOnlyList<(string Combo, TableData Rows)> tables, string name, List<string> said)
    {
        var fields = governing.Fields;
        int frame = Math.Max(At(fields, "Frame"), At(fields, "UniqueName")), place = Math.Max(At(fields, "Location"), At(fields, "Station"));
        if (frame < 0 || place < 0 || tables.Count == 0) return null;
        var rows = new JsonArray();
        var left = new List<string>();
        // a place where two elements meet stands twice: the rows of a column are told apart by their order
        foreach (var column in governing.Rows.Select((r, i) => (Row: r, At: i)).GroupBy(x => x.Row[frame]))
        {
            var want = column.Select(x => x.Row).ToList();
            var each = tables.Select(t => t.Rows.Fields.SequenceEqual(fields) ? t.Rows.Rows.Where(r => r[frame] == column.Key).ToList() : []).ToList();
            if (each.Exists(e => e.Count != want.Count || e.Where((r, i) => r[place] != want[i][place]).Any()) || !Governs(fields, want, each)) { left.Add(column.Key); continue; }
            for (var c = 0; c < each.Count; c++)
                foreach (var r in each[c]) rows.Add(new JsonArray([.. r.Select(v => (JsonNode?)(v == Mark + tables[c].Combo || v.StartsWith(Mark + tables[c].Combo + " (", StringComparison.Ordinal) ? v[Mark.Length..] : v))]));
        }
        if (left.Count > 0) said.Add($"The design information of {left.Count} concrete column{(left.Count == 1 ? "" : "s")} ({string.Join(", ", left.Take(6))}{(left.Count > 6 ? ", ..." : "")}) lists the governing combination of each station only: designed for one combination at a time, the program did not give the same largest values.");
        var dash = name.LastIndexOf("Summary Data", StringComparison.OrdinalIgnoreCase);
        var own = dash < 0 ? name : Name + name[(dash + "Summary Data".Length)..];
        return rows.Count == 0 ? null : new JsonObject { [own] = new JsonObject { ["name"] = own, ["fields"] = new JsonArray([.. fields.Select(f => (JsonNode)f)]), ["rows"] = rows } };
    }

    /// <summary>One of the combinations designed for, in <paramref name="rows"/>, that is not <paramref name="own"/>; null when there is none: the rows are of another design then.</summary>
    static string? Another(TableData rows, string[] names, string own)
    {
        var at = Enumerable.Range(0, rows.Fields.Count).Where(i => rows.Fields[i].EndsWith("Combo", StringComparison.OrdinalIgnoreCase)).ToList();
        return rows.Rows.SelectMany(r => at.Select(i => r[i])).Distinct().FirstOrDefault(v => Array.Exists(names, n => Is(v, n)) || (v.StartsWith(Mark, StringComparison.Ordinal) && !Is(v, own)));
        static bool Is(string v, string n) => v == n || v.StartsWith(n + " (", StringComparison.Ordinal);
    }

    static int At(IReadOnlyList<string> fields, string name) { for (var i = 0; i < fields.Count; i++) if (fields[i].Equals(name, StringComparison.OrdinalIgnoreCase)) return i; return -1; }

    static bool Governs(IReadOnlyList<string> fields, List<string[]> want, List<List<string[]>> each)
    {
        foreach (var c in Values.Select(v => At(fields, v)).Where(c => c >= 0))
            for (var i = 0; i < want.Count; i++)
            {
                var all = each.Select(e => e[i][c]).ToList();
                if (!Number(want[i][c], out var w)) { if (want[i][c] != "" && !all.Contains(want[i][c])) return false; continue; }
                var most = all.Max(v => Number(v, out var x) ? x : double.NegativeInfinity);
                // the table is rounded: one in the last figure it shows
                var dot = want[i][c].IndexOf('.');
                if (!(Math.Abs(most - w) <= 1.01 * Math.Pow(10, dot < 0 || want[i][c].Contains('E', StringComparison.OrdinalIgnoreCase) ? 0 : dot + 1 - want[i][c].Length) || Math.Abs(most - w) <= 1e-5 * Math.Abs(w))) return false;
            }
        return true;
    }

    static bool Number(string v, out double x) => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out x);
}
