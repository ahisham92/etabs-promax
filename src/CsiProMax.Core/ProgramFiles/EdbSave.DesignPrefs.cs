using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Steel frame design preferences and shear wall pier design overwrites written from the form's table rows
/// (EdbEdits.SetSteelPreferenceRow, SetPierOverwriteRows; defs-J J01-steel-patllf and J05-pier-llrf, 2026-12-05). The
/// written file is read back and must hold every value the Engine's rows give. A row with a field the saves do not prove
/// is refused by the step, by its name.
/// </summary>
public static partial class EdbSave
{
    static bool DesignPrefTable(string table) =>
        table.StartsWith(EdbEdits.SteelPreferenceTable, StringComparison.OrdinalIgnoreCase) || table.StartsWith(EdbEdits.PierOverwriteTable, StringComparison.OrdinalIgnoreCase);

    /// <summary>The design preference and pier overwrite tables whose rows changed, with the Engine's rows.</summary>
    static List<(string Table, List<Dictionary<string, string>> Rows)> DesignPrefChanges(StructuralModel was, StructuralModel now)
    {
        var (a, b) = (was.DefinitionTables ?? [], now.DefinitionTables ?? []);
        static string Text(List<Dictionary<string, string>>? rows) => System.Text.Json.JsonSerializer.Serialize(rows ?? []);
        return b.Keys.Where(DesignPrefTable).Where(t => Text(a.GetValueOrDefault(t)) != Text(b[t])).Order(StringComparer.Ordinal)
            .Select(t => (t, b[t])).ToList();
    }

    static void DesignPrefPlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do)
    {
        foreach (var (table, rows) in DesignPrefChanges(was, now))
        {
            if (table.StartsWith(EdbEdits.SteelPreferenceTable, StringComparison.OrdinalIgnoreCase))
            {
                var code = table[EdbEdits.SteelPreferenceTable.Length..];
                var row = rows.FirstOrDefault() ?? [];
                Do($"steel design preferences {code} ({string.Join(", ", row.Where(kv => kv.Value.Length > 0).Select(kv => kv.Key + " " + kv.Value))})", e => e.SetSteelPreferenceRow(code, row));
            }
            else
            {
                var code = table[EdbEdits.PierOverwriteTable.Length..];
                Do($"shear wall pier design overwrites {code} ({rows.Count} rows)", e => e.SetPierOverwriteRows(code, rows));
            }
        }
    }

    /// <summary>The written preferences and overwrites read back against the Engine's rows.</summary>
    static IEnumerable<string> DesignPrefRowDifferences(StructuralModel before, StructuralModel target, byte[] written)
    {
        var changes = DesignPrefChanges(before, target);
        if (changes.Count == 0) yield break;
        var file = ProgramModel.Open(ProgramFile.Read(written));
        var edits = new EdbEdits(file);
        foreach (var (table, rows) in changes)
        {
            if (table.StartsWith(EdbEdits.SteelPreferenceTable, StringComparison.OrdinalIgnoreCase))
            {
                var p = file.Section(8).All("SteelPreferences").First();
                foreach (var (key, value) in rows.FirstOrDefault() ?? [])
                    if (value.Length > 0 && EdbEdits.SteelPreferenceFields.TryGetValue(key, out var f) && E2kText.TryNumber(value, out var d)
                        && p.Field(f) is { } v && Math.Abs((v.Kind == RecordLayouts.Kind.Int32 ? v.Number : v.Double) - d) > 1e-9 * Math.Max(1, Math.Abs(d)))
                        yield return $"{table} {key} is {(v.Kind == RecordLayouts.Kind.Int32 ? v.Number : v.Double)} in the file, {value} in the Engine";
            }
            else if (edits.WallCode() == table[EdbEdits.PierOverwriteTable.Length..])
                foreach (var r in rows)
                    if (EdbEdits.PierOverwriteLlrfOf(file, r.GetValueOrDefault("Story") ?? "", r.GetValueOrDefault("Pier") ?? "") is not { } got
                        || !E2kText.TryNumber((r.GetValueOrDefault("LLRF") ?? "") is { Length: > 0 } l ? l : "0", out var want) || Math.Abs(got - want) > 1e-12)
                        yield return $"{table}: pier {r.GetValueOrDefault("Pier")} at {r.GetValueOrDefault("Story")} does not read back LLRF {r.GetValueOrDefault("LLRF")}";
        }
    }
}
