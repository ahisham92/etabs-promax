using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>What a group is used for (Define > Group Definitions: Steel Frame Design Group, Concrete Frame Design Group). The Engine's form keeps it as a row,
/// ETABS's text file as a line of the group (GROUP "name" STEELDESIGN) and its record as a number (GP10a, 2026-12-23).</summary>
public static partial class EdbSave
{
    static readonly (string Key, string Word)[] GroupUseWords = [("Steel", "STEELDESIGN"), ("Concrete", "CONCRETEDESIGN"), ("Composite", "COMPOSITEDESIGN")];

    /// <summary>The rows' steel and concrete as the group's own lines. A composite design group is not proven: no save shows it.</summary>
    static void GroupUsesToText(StructuralModel m)
    {
        if (m.DefinitionTables?.GetValueOrDefault(StructureExtras.GroupTable) is not { Count: > 0 } rows) return;
        foreach (var row in rows)
        {
            var name = row.GetValueOrDefault("Name") ?? "";
            if (name == "All") continue; // no line of its own in the text: AllGroupUses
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
        }
        rows.RemoveAll(r => r.All(kv => kv.Key == "Name" || kv.Value.Length == 0));
        if (rows.Count == 0) m.DefinitionTables!.Remove(StructureExtras.GroupTable);
    }

    /// <summary>Puts the designs the program's own group All is picked for into the model: Select Design Groups lists it first.</summary>
    public static void TakeAllGroup(StructuralModel model, ProgramModel records)
    {
        if (EdbEdits.AllGroup(records) is not { } all) return;
        var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Name"] = "All" };
        foreach (var (key, on) in EdbEdits.UsesOf(all)) if (on) row[key] = "Yes";
        if (row.Count == 1) return;
        model.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
        if (!model.DefinitionTables.TryGetValue(StructureExtras.GroupTable, out var rows)) model.DefinitionTables[StructureExtras.GroupTable] = rows = [];
        if (!rows.Exists(r => r.GetValueOrDefault("Name") == "All")) rows.Add(row);
    }

    static (bool Steel, bool Concrete, bool Composite) AllUses(StructuralModel m)
    {
        var row = StructureExtras.Get(m, StructureExtras.GroupTable, "All");
        return (StructureExtras.Yes(row, "Steel", false), StructureExtras.Yes(row, "Concrete", false), StructureExtras.Yes(row, "Composite", false));
    }

    static void AllGroupPlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do)
    {
        if (AllUses(was) != AllUses(now) && AllUses(now) is var (steel, concrete, composite))
            Do($"group All: {(steel ? "a" : "no")} steel design group, {(concrete ? "a" : "no")} concrete design group", e => e.SetGroupUses("All", steel, concrete, composite));
    }

    /// <summary>The groups both have whose steel or concrete design use is another.</summary>
    static List<(string Name, bool Steel, bool Concrete, bool Composite)> GroupUseChanges(StructuralModel was, StructuralModel now)
    {
        static Dictionary<string, (bool Steel, bool Concrete, bool Composite)> Uses(StructuralModel m) => m.Passthrough.Where(s => s.Heading == GroupDefs.Heading).SelectMany(s => s.Lines).Select(E2kText.Tokenize)
            .Where(t => t.Count >= 2 && t[0] == "GROUP").GroupBy(t => E2kText.Unquote(t[1]), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (g.Any(t => t.Count == 3 && t[2] == "STEELDESIGN"), g.Any(t => t.Count == 3 && t[2] == "CONCRETEDESIGN"), g.Any(t => t.Count == 3 && t[2] == "COMPOSITEDESIGN")), StringComparer.Ordinal);
        var had = Uses(was);
        return Uses(now).Where(u => had.TryGetValue(u.Key, out var old) && old != u.Value).Select(u => (u.Key, u.Value.Steel, u.Value.Concrete, u.Value.Composite)).ToList();
    }
}

public sealed partial class EdbEdits
{
    /// <summary>The program's own group of everything.</summary>
    internal static Value? AllGroup(ProgramModel m) => m.Section(GroupsSection).All("Group").FirstOrDefault(g => g.Field("IsAll") is { Number: not 0 });

    internal static (string Key, bool On)[] UsesOf(Value g) => [("Steel", g.Field("SteelDesign")!.Number != 0), ("Concrete", g.Field("ConcreteDesign")!.Number != 0), ("Composite", g.Items![g.Items.IndexOf(g.Field("ConcreteDesign")!) + 1] is { Kind: RecordLayouts.Kind.Int32, Number: not 0 })];

    /// <summary>Whether a group is a steel and a concrete design group (GP10a: 1 by ETABS's own table, -1 as its form leaves it).</summary>
    public void SetGroupUses(string name, bool steel, bool concrete, bool composite = false)
    {
        var group = name == "All" && AllGroup(Model) is { } all ? all : List(GroupsSection, 0, "groups").FirstOrDefault(g => g.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no group {name}.");
        group.Field("SteelDesign")!.Number = steel ? -1 : 0;
        group.Field("ConcreteDesign")!.Number = concrete ? -1 : 0;
        // The number after them, as the table lists the three: 0 in every file we have.
        var third = group.Items![group.Items.IndexOf(group.Field("ConcreteDesign")!) + 1];
        if ((third.Number != 0) != composite) { third.Number = composite ? -1 : 0; NotProvenInEtabs($"group {name} as a composite design group"); }
        Changed();
    }
}
