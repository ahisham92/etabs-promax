using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Steel frame design preferences and shear wall pier and spandrel design overwrites written from the form's table rows
/// (EdbEdits.SetSteelPreferenceRow, SetWallOverwrites; defs-J J01-steel-patllf and J05-pier-llrf, 2026-12-05; OW03, OW04). The
/// written file is read back and must hold every value the Engine's rows give. A row with a field the saves do not prove
/// is refused by the step, by its name.
/// </summary>
public static partial class EdbSave
{
    static bool DesignPrefTable(string table) =>
        table.StartsWith(EdbEdits.SteelPreferenceTable, StringComparison.OrdinalIgnoreCase) || WallTable(table);

    static bool WallTable(string table) => table.StartsWith(EdbEdits.PierOverwriteTable, StringComparison.OrdinalIgnoreCase) || table.StartsWith(EdbEdits.SpandrelOverwriteTable, StringComparison.OrdinalIgnoreCase);

    /// <summary>The design preference and pier overwrite tables whose rows changed, with the Engine's rows.</summary>
    static List<(string Table, List<Dictionary<string, string>> Rows)> DesignPrefChanges(StructuralModel was, StructuralModel now)
    {
        var (a, b) = (was.DefinitionTables ?? [], now.DefinitionTables ?? []);
        static string Text(List<Dictionary<string, string>>? rows) => System.Text.Json.JsonSerializer.Serialize(rows ?? []);
        return b.Keys.Where(t => t.StartsWith(EdbEdits.SteelPreferenceTable, StringComparison.OrdinalIgnoreCase)).Where(t => Text(a.GetValueOrDefault(t)) != Text(b[t])).Order(StringComparer.Ordinal)
            .Select(t => (t, b[t])).ToList();
    }

    /// <summary>One pier's or spandrel's overwrites at a story that differ from the file's: a value, or null where it goes back to
    /// the program's own.</summary>
    internal sealed record WallChange(bool Pier, string Label, string Story, Dictionary<string, string?> Values);

    /// <summary>The pier and spandrel overwrites the Engine changed. Rows under a table of another code than the model's are not used
    /// (ETABS keeps one record for all of them). A row whose label or story only has another name now is no change.</summary>
    static List<WallChange> WallOverwriteChanges(StructuralModel was, StructuralModel now)
    {
        var found = new List<WallChange>();
        if (now.Target != ProgramOptions.Etabs) return found;
        static string CodeOf(StructuralModel m) => ProgramForms.Code(m, "shear_wall");
        foreach (var pier in new[] { true, false })
        {
            var key = pier ? "Pier" : "Spandrel";
            Dictionary<(string Label, string Story), Dictionary<string, string>> Rows(StructuralModel m)
            {
                var all = new Dictionary<(string, string), Dictionary<string, string>>();
                foreach (var table in EdbModel.WallOverwriteTables(pier, CodeOf(m)))
                    foreach (var r in m.DefinitionTables?.GetValueOrDefault(table) ?? [])
                    {
                        var at = (r.GetValueOrDefault(key) ?? "", r.GetValueOrDefault("Story") ?? "");
                        var values = r.Where(kv => kv.Key != key && kv.Key != "Story" && !NoValue(kv.Key, kv.Value)).ToDictionary();
                        if (all.TryGetValue(at, out var first)) foreach (var (k, v) in values) first.TryAdd(k, v); else all[at] = values;
                    }
                return all;
            }
            // What says that the item is left to the program: nothing, Program Determined, a length or factor of 0, and the No of Check Comp Block Depth.
            static bool NoValue(string item, string value) => value.Trim() is "" or "Program Determined" || E2kText.TryNumber(value, out var d) && d == 0 || EdbModel.NoIsOwn(item) && value == "No";
            static bool Same(string? x, string? y) => x == y || x is not null && y is not null && E2kText.TryNumber(x, out var a) && E2kText.TryNumber(y, out var b) && Math.Abs(a - b) <= 1e-9 * Math.Max(Math.Abs(a), Math.Abs(b));
            var (a, b) = (Rows(was), Rows(now));
            // The code changed by the same save: the file's rows are still the ones shown under the code it had.
            if (CodeOf(was) != CodeOf(now) && b.Count == 0) continue;
            var labels = PierSpandrelRenames(was, now).Where(r => r.Kind == (pier ? "pier" : "spandrel")).ToDictionary(r => r.From, r => r.To);
            var (had, has) = (was.Stories.Select(s => s.Name).ToHashSet(), now.Stories.Select(s => s.Name).ToHashSet());
            string Label(string l) => labels.GetValueOrDefault(l, l);
            a = a.ToDictionary(x => (Label(x.Key.Label), x.Key.Story), x => x.Value);
            b = b.GroupBy(x => (Label(x.Key.Label), x.Key.Story)).ToDictionary(g => g.Key, g => g.Last().Value);
            foreach (var (at, row) in b.Where(x => !a.ContainsKey(x.Key) && !had.Contains(x.Key.Story)).ToList())
                if (a.FirstOrDefault(x => x.Key.Item1 == at.Item1 && !has.Contains(x.Key.Item2) && x.Value.Count == row.Count && x.Value.All(v => row.GetValueOrDefault(v.Key) == v.Value)) is { Value: not null } same) { a.Remove(same.Key); b.Remove(at); }
            foreach (var at in a.Keys.Union(b.Keys).OrderBy(x => x.Item1, StringComparer.Ordinal).ThenBy(x => x.Item2, StringComparer.Ordinal))
            {
                if (!b.ContainsKey(at) && !has.Contains(at.Item2)) continue; // its story is gone, or has another name now
                if (!b.ContainsKey(at) && !(pier ? LabelLists(now).Piers : LabelLists(now).Spandrels).Contains(at.Item1)) continue; // deleted with its label
                var (x, y) = (a.GetValueOrDefault(at) ?? [], b.GetValueOrDefault(at) ?? []);
                var values = x.Keys.Union(y.Keys).Where(k => !Same(x.GetValueOrDefault(k), y.GetValueOrDefault(k))).ToDictionary(k => k, k => y.GetValueOrDefault(k));
                // Design Yes alone is not shown of a pier (EdbModel.WallOverwriteValues), so it does not go when the others do.
                if (pier && !x.ContainsKey("DoDesign") && y.Count == 1 && y.GetValueOrDefault("DoDesign") == "Yes" && x.Count == 0) values["DoDesign"] = "Yes";
                if (values.Count > 0) found.Add(new(pier, at.Item1, at.Item2, values));
            }
        }
        return found;
    }

    static void DesignPrefPlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do)
    {
        foreach (var (table, rows) in DesignPrefChanges(was, now))
        {
            var code = table[EdbEdits.SteelPreferenceTable.Length..];
            var row = rows.FirstOrDefault() ?? [];
            Do($"steel design preferences {code} ({string.Join(", ", row.Where(kv => kv.Value.Length > 0).Select(kv => kv.Key + " " + kv.Value))})", e => e.SetSteelPreferenceRow(code, row));
        }
        foreach (var c in WallOverwriteChanges(was, now))
        {
            var (what, none) = (c.Pier ? "pier" : "spandrel", c.Values.Where(kv => HasNoWallPlace(now, c.Pier, kv.Key)).ToList());
            if (none.Any(kv => kv.Value is not null))
                Do($"shear wall {what} {c.Label} at {c.Story}: design overwrites with no known place", e => e.SayNotInFile($"{what} {c.Label} at {c.Story}: the design overwrites {string.Join(", ", none.Select(kv => $"{kv.Key} {kv.Value}"))}"));
            var values = c.Values.Except(none).ToDictionary(kv => kv.Key, kv => kv.Value);
            if (values.Count > 0)
                Do($"shear wall {what} {c.Label} at {c.Story}: design overwrites {string.Join(", ", values.Select(kv => kv.Key + " " + (kv.Value ?? "from the program")))}", e => e.SetWallOverwrites(c.Pier, c.Story, c.Label, values));
        }
    }

    /// <summary>An item of the code's pier or spandrel table that no save shows a place for: the save's note names it (Ahmed 2026-12-24).</summary>
    internal static bool HasNoWallPlace(StructuralModel m, bool pier, string key) => !Array.Exists(EdbModel.WallOverwritesOf(pier), x => x.Key == key)
        && EdbModel.WallOverwriteTables(pier, ProgramForms.Code(m, "shear_wall")).Any(table => EdbModel.WallItemIn(table, key));

    /// <summary>The written preferences and overwrites read back against the Engine's rows.</summary>
    static IEnumerable<string> DesignPrefRowDifferences(StructuralModel before, StructuralModel target, byte[] written)
    {
        var (changes, walls) = (DesignPrefChanges(before, target), WallOverwriteChanges(before, target));
        if (changes.Count + walls.Count == 0) yield break;
        var bytes = ProgramFile.Read(written);
        var file = ProgramModel.Open(bytes);
        foreach (var (table, rows) in changes)
        {
            var p = file.Section(8).All("SteelPreferences").First();
            foreach (var (key, value) in rows.FirstOrDefault() ?? [])
                if (value.Length > 0 && EdbEdits.SteelPreferenceFields.TryGetValue(key, out var f) && E2kText.TryNumber(value, out var d)
                    && p.Field(f) is { } v && Math.Abs((v.Kind == RecordLayouts.Kind.Int32 ? v.Number : v.Double) - d) > 1e-9 * Math.Max(1, Math.Abs(d)))
                    yield return $"{table} {key} is {(v.Kind == RecordLayouts.Kind.Int32 ? v.Number : v.Double)} in the file, {value} in the Engine";
        }
        if (walls.Count == 0) yield break;
        var read = new StructuralModel { Target = ProgramOptions.Etabs };
        EdbModel.PutWallOverwriteRows(bytes, read);
        foreach (var c in walls)
        {
            var row = (read.DefinitionTables ?? []).Where(t => t.Key.StartsWith(c.Pier ? EdbEdits.PierOverwriteTable : EdbEdits.SpandrelOverwriteTable, StringComparison.OrdinalIgnoreCase)).SelectMany(t => t.Value)
                .Where(r => r.GetValueOrDefault(c.Pier ? "Pier" : "Spandrel") == c.Label && r.GetValueOrDefault("Story") == c.Story).SelectMany(r => r).GroupBy(f => f.Key).ToDictionary(g => g.Key, g => g.First().Value);
            foreach (var (key, value) in c.Values)
                if (!HasNoWallPlace(target, c.Pier, key) && row.GetValueOrDefault(key) is var got && got != value && !(got is not null && value is not null && E2kText.TryNumber(got, out var x) && E2kText.TryNumber(value, out var y) && Math.Abs(x - y) <= 1e-9 * Math.Abs(y))
                    && !(c.Pier && key == "DoDesign" && value == "Yes" && row.Count == 0)
                    && !(key == "DesignCheck" && value == "Check" && got is null)) // ETABS's own table says Program Determined for a reinforcing to be checked // ETABS itself
                    yield return $"the {(c.Pier ? "pier" : "spandrel")} {c.Label} at {c.Story} reads back {key} {got ?? "from the program"}, {value ?? "from the program"} in the Engine";
        }
    }
}
