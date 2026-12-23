using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>What a group is used for (Define > Group Definitions: Steel Frame Design Group, Concrete Frame Design Group). The Engine's form keeps it as a row,
/// ETABS's text file as a line of the group (GROUP "name" STEELDESIGN) and its record as a number (GP10a, 2026-12-23).</summary>
public static partial class EdbSave
{
    static readonly (string Key, string Word)[] GroupUseWords = [("Steel", "STEELDESIGN"), ("Concrete", "CONCRETEDESIGN")];

    /// <summary>The rows' steel and concrete as the group's own lines. A composite design group set to "Yes" stays a row, named as not written: no save shows it.</summary>
    static void GroupUsesToText(StructuralModel m)
    {
        if (m.DefinitionTables?.GetValueOrDefault(StructureExtras.GroupTable) is not { Count: > 0 } rows) return;
        foreach (var row in rows)
        {
            var name = row.GetValueOrDefault("Name") ?? "";
            foreach (var (key, word) in GroupUseWords)
            {
                if (!row.TryGetValue(key, out var value)) continue;
                var quoted = E2kText.Quote(name);
                int At(RawSection s, Func<List<string>, bool> which) => s.Lines.FindIndex(l => E2kText.Tokenize(l) is { Count: >= 2 } t && t[0] == "GROUP" && t[1] == quoted && which(t));
                var section = m.Passthrough.Find(s => s.Heading == GroupDefs.Heading && At(s, _ => true) >= 0);
                if (section is null) continue;
                var at = At(section, t => t.Count == 3 && t[2] == word);
                if (value == "Yes" && at < 0) section.Lines.Insert(At(section, _ => true) + 1, $"  GROUP {quoted} {word}");
                else if (value != "Yes" && at >= 0) section.Lines.RemoveAt(at);
                row.Remove(key);
            }
            if (row.GetValueOrDefault("Composite") == "No") row.Remove("Composite");
        }
        rows.RemoveAll(r => r.All(kv => kv.Key == "Name" || kv.Value.Length == 0));
        if (rows.Count == 0) m.DefinitionTables!.Remove(StructureExtras.GroupTable);
    }

    /// <summary>The groups both have whose steel or concrete design use is another.</summary>
    static List<(string Name, bool Steel, bool Concrete)> GroupUseChanges(StructuralModel was, StructuralModel now)
    {
        static Dictionary<string, (bool Steel, bool Concrete)> Uses(StructuralModel m) => m.Passthrough.Where(s => s.Heading == GroupDefs.Heading).SelectMany(s => s.Lines).Select(E2kText.Tokenize)
            .Where(t => t.Count >= 2 && t[0] == "GROUP").GroupBy(t => E2kText.Unquote(t[1]), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (g.Any(t => t.Count == 3 && t[2] == "STEELDESIGN"), g.Any(t => t.Count == 3 && t[2] == "CONCRETEDESIGN")), StringComparer.Ordinal);
        var had = Uses(was);
        return Uses(now).Where(u => had.TryGetValue(u.Key, out var old) && old != u.Value).Select(u => (u.Key, u.Value.Steel, u.Value.Concrete)).ToList();
    }
}

public sealed partial class EdbEdits
{
    /// <summary>Whether a group is a steel and a concrete design group (GP10a: 1 by ETABS's own table, -1 as its form leaves it).</summary>
    public void SetGroupUses(string name, bool steel, bool concrete)
    {
        var group = List(GroupsSection, 0, "groups").FirstOrDefault(g => g.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no group {name}.");
        group.Field("SteelDesign")!.Number = steel ? -1 : 0;
        group.Field("ConcreteDesign")!.Number = concrete ? -1 : 0;
        Changed();
    }
}
