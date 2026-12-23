namespace CsiProMax.ProgramFiles;

/// <summary>The steps that write SAP2000's multi-step static cases, linear and nonlinear (Z4, 2026-12-23).</summary>
public static partial class SdbSave
{
    internal const string MultiStepTable = "CASE - MULTISTEP STATIC 1 - LOAD ASSIGNMENTS";

    static void MultiStepCase(string name, Dictionary<string, string> r, Dictionary<string, string>? old, Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now,
        Action<string, Dictionary<string, string>> handled, Action<string> own, Action<string, Action<SdbEdits>> step, Action<string> no)
    {
        const string definitions = "LOAD CASE DEFINITIONS";
        var nonlinear = S(r, "Type").Equals("NonMSStat", StringComparison.OrdinalIgnoreCase);
        var type = nonlinear ? 17 : 13;
        if (old is not null && S(old, "Type") != S(r, "Type")) return;
        List<(string Table, Dictionary<string, string> Row)> Of(Dictionary<string, List<Dictionary<string, string>>> t) => [.. NonlinearRows(t, name).Where(x => !x.Table.Equals(definitions, StringComparison.OrdinalIgnoreCase))];
        var (rows, rowsWas) = (Of(now), old is null ? [] : Of(was));
        static string All(IEnumerable<(string Table, Dictionary<string, string> Row)> x) => string.Join("\n", x.Select(y => y.Table.ToUpperInvariant() + Row(y.Row)));
        if (old is not null && All(rows) == All(rowsWas)) return;
        foreach (var (t, x) in rows.Concat(rowsWas)) handled(t, x);
        if (old is null) { handled(definitions, r); own(name); }
        var what = $"{(nonlinear ? "nonlinear" : "linear")} multi-step static case {name}";
        bool Settings(string table) => nonlinear && table.Equals(StaticNonlinear, StringComparison.OrdinalIgnoreCase);
        if (rows.FirstOrDefault(x => !x.Table.Equals(MultiStepTable, StringComparison.OrdinalIgnoreCase) && !Settings(x.Table)) is { Table: not null } other)
        { no($"{what}: {other.Table} ({Row(other.Row)}; no SAP2000 26.3 save has it)"); return; }
        List<Dictionary<string, string>> LoadRows(List<(string Table, Dictionary<string, string> Row)> x) => [.. x.Where(y => y.Table.Equals(MultiStepTable, StringComparison.OrdinalIgnoreCase)).Select(y => y.Row)];
        var loadRows = LoadRows(rows);
        if (loadRows.Count == 0) { no($"{what} with no load"); return; }
        if (loadRows.Find(x => !S(x, "LoadType").Equals("Load pattern", StringComparison.OrdinalIgnoreCase)) is { } bad) { no($"{what} with the load {Row(bad)} (load patterns are in SAP2000's saves)"); return; }
        int Whole(Dictionary<string, string> x, string key) => S(x, key).Length > 0 ? (int)D(x, key) : 1;
        var loads = loadRows.Select(x => new SdbEdits.StepLoad(S(x, "LoadName"), S(x, "LoadSF").Length > 0 ? D(x, "LoadSF") : 1, S(x, "StepRange").Equals("User", StringComparison.OrdinalIgnoreCase),
            Whole(x, "FirstStep"), Whole(x, "LastStep"), Whole(x, "StartStep"), S(x, "Extrapolate") is { Length: > 0 } past ? past : "Last Step")).ToList();
        var settings = rows.Where(x => Settings(x.Table)).SelectMany(x => x.Row.Where(kv => kv.Value.Length > 0 && kv.Key is not ("Case" or "GUID")).Select(kv => (x.Table, Field: kv.Key, kv.Value))).ToList();
        if (settings.Find(x => !SdbEdits.CaseFields.Any(f => f.Types.Contains(type) && f.Table.Equals(x.Table, StringComparison.OrdinalIgnoreCase) && f.Field == x.Field)
            && !SdbEdits.CaseWords.Any(w => w.Types.Contains(type) && w.Field == x.Field && w.Value.Equals(x.Value, StringComparison.OrdinalIgnoreCase))) is { Field: not null } odd)
        { no($"{what} with {odd.Field} {odd.Value} (no SAP2000 26.3 save has it)"); return; }
        var said = string.Join(", ", loads.Select(l => $"{N(l.Factor)} {l.Pattern}{(l.User ? $" steps {l.First} to {l.Last}" : "")}{(l.Start != 1 ? $" from output step {l.Start}" : "")}{(l.Extrapolate != "Last Step" ? $", then {l.Extrapolate}" : "")}"));
        if (old is null)
        {
            step($"add {what}: {said}{(settings.Count == 0 ? "" : "; " + string.Join(", ", settings.Select(x => $"{x.Field} {x.Value}")))}", e =>
            {
                e.AddMultiStepCase(name, nonlinear, loads);
                if (settings.Count > 0) e.SetCaseSettings(name, settings);
                if (S(r, "RunCase").Equals("No", StringComparison.OrdinalIgnoreCase)) e.SetField(definitions, e.FindRow(definitions, "Case", name), "RunCase", "No");
            });
            return;
        }
        var changed = settings.Where(x => !rowsWas.Any(w => w.Table.Equals(x.Table, StringComparison.OrdinalIgnoreCase) && SdbEdits.SameSetting(S(w.Row, x.Field), x.Value))).ToList();
        if (changed.Count > 0) step($"{what}: {string.Join(", ", changed.Select(x => $"{x.Field} {x.Value}"))}", e => e.SetCaseSettings(name, changed));
        if (string.Join("\n", loadRows.Select(Row)) != string.Join("\n", LoadRows(rowsWas).Select(Row))) step($"{what}: loads {said}", e => e.SetMultiStepLoads(name, loads));
    }
}
