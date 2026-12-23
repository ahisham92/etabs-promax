using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// SAFE 20.1's slab design preferences and cracking options, written from the forms' rows (set_program_form, and SAFE's own
/// tables through define_table_rows) as Ehab's slab-pref, slab-pref-cover, slab-pref-code and cracking saves show them
/// (issue 784, 2026-12-22). A preference goes on the model's CONCRETESLABPREFERENCE line, which the file reads back; a
/// row that says what the file already holds is no change; any other item is refused by its name.
/// </summary>
public static partial class EdbSave
{
    const string SlabPreferenceTable = "Concrete Slab Design Preferences - ", CrackingTable = "Analysis Options - Cracking Analysis Options";

    /// <summary>The rows in the words the plan compares: SAFE's own rows under the shared table's name and keys, the slab
    /// preferences on their line, and beside the cracking row what the file holds for the same items.</summary>
    static void Safe20OptionWords(ProgramFile file, StructuralModel before, StructuralModel target)
    {
        if (target.DefinitionTables is not { } tables) { SlabFactorWords(file, target); return; }
        foreach (var (full, rows) in SafeTables.Of(target).ToList())
        {
            var bare = full[SafeTables.Prefix.Length..];
            if (rows.Count != 1 || !bare.StartsWith(SlabPreferenceTable, StringComparison.OrdinalIgnoreCase) && !bare.Equals(CrackingTable, StringComparison.OrdinalIgnoreCase)) continue;
            var row = tables.GetValueOrDefault(bare)?.FirstOrDefault() ?? [];
            foreach (var (label, value) in rows[0]) row[SafeTables.All[bare].FirstOrDefault(f => f.Label == label).Key ?? label] = value;
            tables[bare] = [row];
            tables.Remove(full);
        }
        var held = ProgramForms.E2kPreferences(target, "slab");
        foreach (var table in tables.Keys.Where(t => t.StartsWith(SlabPreferenceTable, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            // Rows of a code the model does not design by stay rows, and are named.
            if (tables[table] is not [var row] || table[SlabPreferenceTable.Length..] != held.GetValueOrDefault("CODE")) continue;
            foreach (var (word, key, _) in EdbModel.Safe20SlabPreferenceFields)
                if (held.ContainsKey(word) && row.TryGetValue(key, out var text) && E2kText.TryNumber(text, out var value))
                {
                    ProgramForms.SetPreferenceItems(target, "slab", new Dictionary<string, string> { ["e2k:" + word] = E2kText.Number(value) });
                    row.Remove(key);
                }
            if (row.Count == 0) tables.Remove(table);
        }
        SlabFactorWords(file, target);
        if (tables.GetValueOrDefault(CrackingTable) is [var cracking] && EdbModel.OptionRows(file).GetValueOrDefault(CrackingTable) is [var inFile])
            (before.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))[CrackingTable] = [inFile.Where(kv => cracking.ContainsKey(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value)];
    }

    /// <summary>The strength reduction factors' words are the ACI codes' own (EdbModel.Safe20SlabPreferences): a model changed to
    /// another code has them no more, and one changed to an ACI code has the ones the file kept for it.</summary>
    static void SlabFactorWords(ProgramFile file, StructuralModel target)
    {
        var lines = target.Passthrough.Find(x => x.Heading == SlabDefs.SlabPreferences)?.Lines;
        var at = lines?.FindIndex(l => E2kText.Tokenize(l) is { Count: > 2 } t && t[0] == "CONCRETESLABPREFERENCE" && t[1] == "CODE") ?? -1;
        if (at < 0) return;
        var tokens = E2kText.Tokenize(lines![at]);
        var factors = EdbModel.Safe20SlabPreferenceFields.Where(f => f.Word.StartsWith("PHI", StringComparison.Ordinal)).ToList();
        var aci = E2kText.Unquote(tokens[2]).StartsWith("ACI 318", StringComparison.Ordinal);
        if (aci == tokens.Contains(factors[0].Word)) return;
        if (aci)
        {
            if (ProgramModel.Open(file).Section(8).Field("ConcreteSlab") is not { } p) return;
            tokens.InsertRange(3, factors.SelectMany(f => new[] { f.Word, E2kText.Number(p.Items![f.Field].Double) }));
        }
        else foreach (var (word, _, _) in factors)
            if (tokens.IndexOf(word) is var i and > 0) tokens.RemoveRange(i, 2);
        lines[at] = "  " + string.Join("  ", tokens);
    }

    static void Safe20SlabPreferencePlan(StructuralModel was, StructuralModel now, List<string> lineDiffs, HashSet<string> taken, Action<string, Action<EdbEdits>> Do, Action<string> No)
    {
        var (a, b) = (ProgramForms.E2kPreferences(was, "slab"), ProgramForms.E2kPreferences(now, "slab"));
        foreach (var word in a.Keys.Union(b.Keys, StringComparer.OrdinalIgnoreCase).ToList())
        {
            var (old, value) = (a.GetValueOrDefault(word), b.GetValueOrDefault(word));
            if (SameValue(old, value)) continue;
            // The file keeps every code's factors; the ACI ones only have no words while another code is chosen (SlabFactorWords).
            var factor = word.StartsWith("PHI", StringComparison.Ordinal);
            if (factor && value is null) continue;
            if (word == "CODE" && value is not null) Do($"slab design code {value}", e => e.SetSafe20DesignCode(value));
            else if ((old is not null || factor) && EdbModel.Safe20SlabPreferenceFields.Any(f => f.Word == word) && E2kText.TryNumber(value, out var number))
                Do($"slab design preference {word} {E2kText.Number(number)}", e => e.SetSafe20SlabPreference(word, number));
            else No($"the slab design preference {word} {value}".TrimEnd());
        }
        // The read-back compares the line whole.
        taken.UnionWith(lineDiffs.Where(d => d.Contains(": CONCRETESLABPREFERENCE ", StringComparison.Ordinal)));
    }

    static void Safe20CrackingPlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do, Action<string> No)
    {
        foreach (var (key, value) in CrackingChanges(was, now))
            if (key == "MinTenRat" && E2kText.TryNumber(value, out var ratio)) Do($"least tension rebar for cracking {E2kText.Number(ratio)}", e => e.SetAnalysisOption("cracking-min-tension", value));
            else if (key == "MinCompRat" && E2kText.TryNumber(value, out var compression)) Do($"least compression rebar for cracking {E2kText.Number(compression)}", e => e.SetAnalysisOption("cracking-min-compression", value));
            else No($"the {CrackingTable} item {key} {value}");
    }

    /// <summary>The written cracking options against the Engine's row.</summary>
    static IEnumerable<string> Safe20CrackingDifferences(StructuralModel before, StructuralModel target, byte[] written)
    {
        if (CrackingChanges(before, target).Count == 0) yield break;
        var got = EdbModel.OptionRows(ProgramFile.Read(written)).GetValueOrDefault(CrackingTable)?.FirstOrDefault() ?? [];
        foreach (var (key, value) in target.DefinitionTables![CrackingTable][0])
            if (value.Length > 0 && !SameValue(got.GetValueOrDefault(key), value)) yield return $"{CrackingTable} {key} is {got.GetValueOrDefault(key)} in the file, {value} in the Engine";
    }

    static List<(string Key, string Value)> CrackingChanges(StructuralModel was, StructuralModel now)
    {
        var file = was.DefinitionTables?.GetValueOrDefault(CrackingTable)?.FirstOrDefault() ?? [];
        return (now.DefinitionTables?.GetValueOrDefault(CrackingTable)?.FirstOrDefault() ?? []).Where(kv => kv.Value.Length > 0 && !SameValue(file.GetValueOrDefault(kv.Key), kv.Value)).Select(kv => (kv.Key, kv.Value)).ToList();
    }

    static bool SameValue(string? a, string? b) => a == b || E2kText.TryNumber(a, out var x) && E2kText.TryNumber(b, out var y) && Math.Abs(x - y) <= 1e-9 * Math.Max(1, Math.Abs(y));
}
