using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

public static partial class EdbSave
{
    // The every-command run on 00-base (rc7, build 6e5685d, 2026-12-17) refused two define_table_rows steps of the Load
    // Patterns and Load Cases forms (EtabsFormRoundTrip) with the generic "the model changed since ... was read, but the
    // change is not one the Engine writes" text: the Load Case Definitions - Linear Static rows of CPM-LS (Preset P-Delta,
    // Dead 1.4) and the Load Case Definitions - Response Spectrum rows of CPM-RSE (U1, CPM-RSF 9.80665, CQC, SRSS, 0.05)
    // say exactly what define_load_case had already written into the .EDB for those cases (CaseRow). The rows are not
    // records of their own in the file, so there is nothing to write; the save now says which rows the file holds, by
    // table and name, instead of the generic refusal.

    /// <summary>The ETABS definition tables whose rows differ between the file's model and the Engine's, each with the
    /// items its changed rows are for: when the plan has no step and the written file reads back as the Engine's model
    /// (no refusal, no difference), these rows say only what the file's own records already say.</summary>
    internal static List<string> HeldRows(StructuralModel before, StructuralModel target)
    {
        var held = new List<string>();
        var (a, b) = (before.DefinitionTables ?? [], target.DefinitionTables ?? []);
        static string Key(Dictionary<string, string> r) => string.Join("\u0001", r.Where(kv => kv.Value.Length > 0).OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value));
        foreach (var table in a.Keys.Union(b.Keys, StringComparer.OrdinalIgnoreCase).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(t => t, StringComparer.Ordinal))
        {
            if (!ProgramOptions.HasDefinitionTable(ProgramOptions.Etabs, table) || EtabsDetailingTables.IsEngineOnly(table) || PanelObjects.Tables.ContainsKey(table)) continue;
            var was = (a.FirstOrDefault(kv => kv.Key.Equals(table, StringComparison.OrdinalIgnoreCase)).Value ?? []).Select(Key).ToList();
            var now = b.FirstOrDefault(kv => kv.Key.Equals(table, StringComparison.OrdinalIgnoreCase)).Value ?? [];
            var changed = now.Where(r => !was.Remove(Key(r))).ToList();
            if (changed.Count == 0 && was.Count == 0) continue;
            var names = changed.Select(r => r.GetValueOrDefault("Name") ?? r.GetValueOrDefault("LoadPattern") ?? r.Values.FirstOrDefault() ?? "")
                .Where(n => n.Length > 0).Distinct().Take(4).ToList();
            held.Add(names.Count > 0 ? $"{table} ({string.Join(", ", names)})" : table);
        }
        return held;
    }
}
