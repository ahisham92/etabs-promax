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
        var records = ProgramModel.Open(file);
        Safe20CodeWords(records, before, target);
        Safe20CodeRows(records, before, target);
        if (target.DefinitionTables is not { } tables) { SlabFactorWords(file, target); return; }
        foreach (var (full, rows) in SafeTables.Of(target).ToList())
        {
            var bare = full[SafeTables.Prefix.Length..];
            if (rows.Count != 1 || !bare.StartsWith(SlabPreferenceTable, StringComparison.OrdinalIgnoreCase) && !bare.Equals(CrackingTable, StringComparison.OrdinalIgnoreCase)) continue;
            var row = tables.GetValueOrDefault(bare)?.FirstOrDefault() ?? [];
            foreach (var (label, value) in rows[0]) row[SafeTables.All[bare].FirstOrDefault(f => f.Label == label).Key ?? label] = value;
            tables[bare] = [row];
            if (row.GetValueOrDefault("ReinfSource") is { } source && source.StartsWith("Quick", StringComparison.OrdinalIgnoreCase)) row["ReinfSource"] = "Quick";
            tables.Remove(full);
        }
        var held = ProgramForms.E2kPreferences(target, "slab");
        var code = EdbModel.Safe20CodeOf(held.GetValueOrDefault("CODE"));
        foreach (var table in tables.Keys.Where(t => t.StartsWith(SlabPreferenceTable, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            // Rows of a code the model does not design by stay rows, and are named.
            if (tables[table] is not [var row] || table[SlabPreferenceTable.Length..] != held.GetValueOrDefault("CODE")) continue;
            foreach (var (word, key, _) in EdbModel.Safe20SlabPreferenceFields)
                if ((code is null or { Aci: true } || !word.StartsWith("PHI", StringComparison.Ordinal)) && held.ContainsKey(word) && row.TryGetValue(key, out var text) && E2kText.TryNumber(text, out var value))
                {
                    ProgramForms.SetPreferenceItems(target, "slab", new Dictionary<string, string> { ["e2k:" + word] = E2kText.Number(value) });
                    row.Remove(key);
                }
            foreach (var (word, key) in EdbModel.Safe20SlabChoiceFields)
                if (held.ContainsKey(word) && row.TryGetValue(key, out var chosen) && chosen.Length > 0)
                {
                    if (word == "INNERLAYER" && chosen.StartsWith("Layer ", StringComparison.Ordinal)) chosen = chosen["Layer ".Length..];
                    ProgramForms.SetPreferenceItems(target, "slab", new Dictionary<string, string> { ["e2k:" + word] = chosen });
                    row.Remove(key);
                }
            if (row.Count == 0) tables.Remove(table);
        }
        SlabFactorWords(file, target);
        if (tables.GetValueOrDefault(CrackingTable) is [var cracking] && EdbModel.OptionRows(file).GetValueOrDefault(CrackingTable) is [var inFile])
            (before.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))[CrackingTable] = [inFile.Where(kv => cracking.ContainsKey(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value)];
    }

    /// <summary>The design code's line as the file reads back after a change of code: its table's name, and the
    /// ACI factors' words only with an ACI code.</summary>
    static void Safe20CodeWords(ProgramModel records, StructuralModel before, StructuralModel target)
    {
        var (was, now) = (ProgramForms.E2kPreferences(before, "slab"), ProgramForms.E2kPreferences(target, "slab"));
        if (EdbModel.Safe20CodeOf(now.GetValueOrDefault("CODE")) is not { } code || !was.TryGetValue("CODE", out var old)) return;
        if (now["CODE"] != code.Code) ProgramForms.SetPreferenceItems(target, "slab", new Dictionary<string, string> { ["e2k:CODE"] = code.Code });
        if (old == code.Code) return;
        var factors = EdbModel.Safe20CodeFactors(records, code);
        foreach (var model in new[] { before, target })
            foreach (var section in model.Passthrough.Where(x => x.Heading == SlabDefs.SlabPreferences))
                for (var i = 0; i < section.Lines.Count; i++)
                {
                    var t = E2kText.Tokenize(section.Lines[i]);
                    if (t.Count == 0 || t[0] != "CONCRETESLABPREFERENCE" || t.IndexOf("CODE") is not (> 0 and var at) || at + 1 >= t.Count) continue;
                    foreach (var (word, key, _) in EdbModel.Safe20SlabPreferenceFields.Where(f => f.Word.StartsWith("PHI", StringComparison.Ordinal)).Reverse())
                        if (code.Aci && !t.Contains(word)) t.InsertRange(at + 2, [word, E2kText.Number(ReferenceEquals(model, before) ? factors[key] : code.Factors.First(f => f.Key == key).Default)]);
                        else if (!code.Aci && t.IndexOf(word) is > 0 and var w) t.RemoveRange(w, 2);
                    section.Lines[i] = "  " + string.Join("  ", t);
                }
    }

    /// <summary>The factors of the codes other than ACI's, which have no known .e2k word and stay rows: the model's own code
    /// with what the file will keep for them before the row is written (its own values, or the code's defaults when the
    /// code is only now picked), a row that says the same taken off; another code's row only where the file says otherwise.</summary>
    static void Safe20CodeRows(ProgramModel records, StructuralModel before, StructuralModel target)
    {
        var (was, now) = (ProgramForms.E2kPreferences(before, "slab").GetValueOrDefault("CODE"), ProgramForms.E2kPreferences(target, "slab").GetValueOrDefault("CODE"));
        foreach (var code in EdbModel.Safe20Codes)
        {
            var table = SlabPreferenceTable + code.Code;
            var had = before.DefinitionTables?.GetValueOrDefault(table)?.FirstOrDefault() ?? [];
            before.DefinitionTables?.Remove(table);
            var file = EdbModel.Safe20CodeItems(records, code);
            if (file.Count == 0) return;
            var row = target.DefinitionTables?.GetValueOrDefault(table)?.FirstOrDefault() ?? [];
            if (code.Code == "Chinese 2010" && code.Code == now)
                foreach (var (key, same) in EdbModel.ChineseStresses)
                    if (row.Remove(key, out var stress) && stress.Length > 0)
                        ProgramForms.SetPreferenceItems(target, "slab", new Dictionary<string, string> { ["kept:" + EdbModel.Safe20Items.First(i => i.Key == same).Label] = stress });
            // The form's rows that SAFE's table has no field for are kept by the form's names (KeptItems).
            if (code.Code == now)
                foreach (var (key, value) in KeptItems(target, code))
                    if (file.ContainsKey(key)) row[key] = value.Length > 0 ? value : EdbModel.Safe20Default(code, key);
            // A factor given back its default has no item in the row any more.
            if (code.Code == now && code.Code == was)
                foreach (var key in had.Keys.Where(k => file.ContainsKey(k) && !row.ContainsKey(k))) row[key] = EdbModel.Safe20Default(code, key);
            // A code only now picked leaves the items every code shares as the file has them, and the model says so, or the save
            // after this one put them to their defaults (Model-A changed to IS 456, 2026-12-24).
            if (code.Code == now && code.Code != was)
                foreach (var key in file.Keys.Where(k => !row.ContainsKey(k) && code.Factors.All(f => f.Key != k) && !SameValue(file[k], EdbModel.Safe20Default(code, k))).ToList()) row[key] = file[key];
            var kept = new Dictionary<string, string>();
            foreach (var key in row.Keys.Where(file.ContainsKey).ToList())
            {
                // A code only now picked starts with its own factors; the items every code shares stay as the file has them.
                var held = code.Code == now && code.Code != was && code.Factors.Any(f => f.Key == key) ? EdbModel.Safe20Default(code, key) : file[key];
                // The Engine's own model is saved, so what the file holds other than the default stays in its row: taken off, the next
                // save read the item as given back its default and changed it unasked (Model-A's Ignore Beneficial Pu, 2026-12-24).
                if (SameValue(held, row[key]) && (code.Code != now || SameValue(held, EdbModel.Safe20Default(code, key)))) row.Remove(key); else kept[key] = held;
            }
            if (row.Count == 0) target.DefinitionTables?.Remove(table);
            else (target.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))[table] = [row];
            // China's live load coefficient is the line's LLFRACTION in the file: the row writes it, so the line says the same before and after.
            if (code.Code == now && row.GetValueOrDefault("LLCoeff") is { } live && E2kText.TryNumber(live, out var share))
                foreach (var model in new[] { before, target }) ProgramForms.SetPreferenceItems(model, "slab", new Dictionary<string, string> { ["e2k:LLFRACTION"] = E2kText.Number(share) });
            if (kept.Count > 0 && code.Code == now) (before.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))[table] = [kept];
        }
    }

    /// <summary>The items of a code's form that SAFE's own table has no field for, as the model keeps them by the form's names.</summary>
    static IEnumerable<(string Key, string Value)> KeptItems(StructuralModel m, EdbModel.Safe20Code code)
    {
        var kept = m.Kept?.GetValueOrDefault(ProgramForms.PreferenceExtrasKept)?.Where(r => r.GetValueOrDefault("Kind") == "slab").ToList() ?? [];
        foreach (var item in NoField(code))
            if (kept.Find(r => r.GetValueOrDefault("Item") == item.Label) is { } row) yield return (item.Key, row.GetValueOrDefault("Value") ?? "");
    }

    static IEnumerable<EdbModel.Safe20Item> NoField(EdbModel.Safe20Code code)
    {
        var fields = ProgramForms.Fields(ProgramOptions.Safe, SlabPreferenceTable + code.Code);
        return EdbModel.Safe20Items.Where(i => i.Label is not null && i.Codes?.Contains(code.Code) != false && !fields.Exists(f => f.Key == i.Key));
    }

    /// <summary>What a SAFE file keeps for its own design code other than the code's defaults, in the form's row: the form
    /// shows the file's factors. ACI's are words of the design code's line.</summary>
    public static void TakeSafeCodeFactors(StructuralModel model, ProgramModel records)
    {
        if (!records.File.Program.StartsWith("SAFE", StringComparison.Ordinal) || records.Section(8).Field("ConcreteSlab") is not { Items.Count: > 0 } slab || EdbModel.Safe20CodeOf(slab.Items[0].Text) is not { } code) return;
        var row = EdbModel.Safe20CodeItems(records, code).Where(f => !SameValue(f.Value, EdbModel.Safe20Default(code, f.Key))).ToDictionary(f => f.Key, f => f.Value);
        foreach (var item in NoField(code))
            if (row.Remove(item.Key, out var value)) ProgramForms.SetPreferenceItems(model, "slab", new Dictionary<string, string> { ["kept:" + item.Label] = value });
        if (row.Count > 0) (model.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))[SlabPreferenceTable + code.Code] = [row];
    }

    /// <summary>The factors of the model's own code, other than ACI's, that its row sets otherwise than the file.</summary>
    static List<(string Code, string Key, string Value)> Safe20FactorChanges(StructuralModel was, StructuralModel now)
    {
        if (EdbModel.Safe20CodeOf(ProgramForms.E2kPreferences(now, "slab").GetValueOrDefault("CODE")) is not { } code) return [];
        var (file, rows) = (was.DefinitionTables?.GetValueOrDefault(SlabPreferenceTable + code.Code)?.FirstOrDefault() ?? [], now.DefinitionTables?.GetValueOrDefault(SlabPreferenceTable + code.Code)?.FirstOrDefault() ?? []);
        return rows.Where(kv => file.ContainsKey(kv.Key) && !SameValue(file[kv.Key], kv.Value)).Select(kv => (code.Code, kv.Key, kv.Value)).ToList();
    }

    /// <summary>The factors in the written file against the Engine's row.</summary>
    static IEnumerable<string> Safe20FactorDifferences(StructuralModel before, StructuralModel target, byte[] written)
    {
        var changes = Safe20FactorChanges(before, target);
        if (changes.Count == 0) yield break;
        var got = EdbModel.Safe20CodeItems(ProgramModel.Open(ProgramFile.Read(written)), EdbModel.Safe20CodeOf(changes[0].Code)!);
        foreach (var (code, key, value) in changes)
            if (!SameValue(got[key], value) && !got[key].Equals(value, StringComparison.OrdinalIgnoreCase)) yield return $"{SlabPreferenceTable}{code} {key} is {got[key]} in the file, {value} in the Engine";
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
            else if (old is not null && value is not null && EdbModel.Safe20SlabChoiceFields.Any(f => f.Word == word)) Do($"slab design preference {word} {value}", e => e.SetSafe20SlabChoice(word, value));
            else No($"the slab design preference {word} {value}".TrimEnd());
        }
        foreach (var (code, key, value) in Safe20FactorChanges(was, now))
            if (EdbModel.Safe20CodeOf(code) is { } of && (of.Aci || of.Factors.All(f => f.Key != key))) Do($"slab design preference {key} {value} of {code}", e => e.SetSafe20CodeItem(code, key, value));
            else if (E2kText.TryNumber(value, out var number)) Do($"slab design preference {key} {E2kText.Number(number)} of {code}", e => e.SetSafe20CodeFactor(code, key, number));
            else No($"the slab design preference {key} {value} of {code}");
        // The read-back compares the line whole.
        taken.UnionWith(lineDiffs.Where(d => d.Contains(": CONCRETESLABPREFERENCE ", StringComparison.Ordinal)));
    }

    static void Safe20CrackingPlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do, Action<string> No)
    {
        foreach (var (key, value) in CrackingChanges(was, now))
            if (key == "MinTenRat" && E2kText.TryNumber(value, out var ratio)) Do($"least tension rebar for cracking {E2kText.Number(ratio)}", e => e.SetAnalysisOption("cracking-min-tension", value));
            else if (key == "MinCompRat" && E2kText.TryNumber(value, out var compression)) Do($"least compression rebar for cracking {E2kText.Number(compression)}", e => e.SetAnalysisOption("cracking-min-compression", value));
            else if (key is "ReinfSource" or "TopSpacing" or "BotSpacing" or "TopBarSize" or "BotBarSize") Do($"analysis option {key} {value}", e => e.SetRunOption(key, value));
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
