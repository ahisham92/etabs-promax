using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>What a group is used for (Define > Group Definitions: Steel Frame, Concrete Frame and Composite Beam Design Group). The Engine's form keeps it as a row,
/// ETABS's text file as a line of the group (GROUP "name" STEELDESIGN) and its record as a number (GP10a, 2026-12-23; composite
/// by CG-composite and CG-form, which ETABS saved on 2026-12-31).</summary>
public static partial class EdbSave
{
    static readonly (string Key, string Word)[] GroupUseWords = [("Steel", "STEELDESIGN"), ("Concrete", "CONCRETEDESIGN"), ("Composite", "COMPOSITEDESIGN")];

    /// <summary>The rows' steel, concrete and composite as the group's own lines.</summary>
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
                if (m.Passthrough.Find(s => s.Heading == GroupDefs.Heading && UseLine(s, name, _ => true) >= 0) is not { } section) continue;
                PutUse(section, name, word, value == "Yes");
                row.Remove(key);
            }
        }
        rows.RemoveAll(r => r.All(kv => kv.Key == "Name" || kv.Value.Length == 0));
        if (rows.Count == 0) m.DefinitionTables!.Remove(StructureExtras.GroupTable);
    }

    static int UseLine(RawSection s, string name, Func<List<string>, bool> which) =>
        s.Lines.FindIndex(l => E2kText.Tokenize(l) is { Count: >= 2 } t && t[0] == "GROUP" && t[1] == E2kText.Quote(name) && which(t));

    static void PutUse(RawSection section, string name, string word, bool on)
    {
        var at = UseLine(section, name, t => t.Count == 3 && t[2] == word);
        if (on && at < 0) section.Lines.Insert(UseLine(section, name, _ => true) + 1, $"  GROUP {E2kText.Quote(name)} {word}");
        else if (!on && at >= 0) section.Lines.RemoveAt(at);
    }

    /// <summary>The same for an exported text, the model left as it is: a design group picked in the Engine since the file was read had
    /// only its row, and the text lost it without a word (2026-12-31). Group All goes by its row at the Run.</summary>
    internal static List<RawSection> WithGroupUses(StructuralModel m, List<RawSection> sections)
    {
        if (m.Target != ProgramOptions.Etabs || m.DefinitionTables?.GetValueOrDefault(StructureExtras.GroupTable) is not { Count: > 0 } rows) return sections;
        return [.. sections.Select(s =>
        {
            if (s.Heading != GroupDefs.Heading) return s;
            var made = new RawSection { Heading = s.Heading, After = s.After, Lines = [.. s.Lines] };
            foreach (var row in rows)
                foreach (var (key, word) in GroupUseWords)
                    if (row.GetValueOrDefault("Name") is { } name and not "All" && row.TryGetValue(key, out var value) && UseLine(made, name, _ => true) >= 0) PutUse(made, name, word, value == "Yes");
            return made;
        })];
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
            Do($"group All: {UsesSaid(steel, concrete, composite)}", e => e.SetGroupUses("All", steel, concrete, composite));
    }

    static string UsesSaid(bool steel, bool concrete, bool composite) => $"{(steel ? "a" : "no")} steel design group, {(concrete ? "a" : "no")} concrete design group, {(composite ? "a" : "no")} composite design group";

    /// <summary>The groups both have whose steel, concrete or composite design use is another.</summary>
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

    internal static (string Key, bool On)[] UsesOf(Value g) => [("Steel", g.Field("SteelDesign")!.Number != 0), ("Concrete", g.Field("ConcreteDesign")!.Number != 0), ("Composite", g.Field("CompositeDesign") is { Number: not 0 })];

    /// <summary>Whether a group is a steel, a concrete and a composite design group (steel and concrete, GP10a: 1 by ETABS's own table, -1 as its form leaves it;
    /// composite is 1 by both, CG-composite and CG-form of 2026-12-31).</summary>
    public void SetGroupUses(string name, bool steel, bool concrete, bool composite)
    {
        var group = name == "All" && AllGroup(Model) is { } all ? all : List(GroupsSection, 0, "groups").FirstOrDefault(g => g.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no group {name}.");
        group.Field("SteelDesign")!.Number = steel ? -1 : 0;
        group.Field("ConcreteDesign")!.Number = concrete ? -1 : 0;
        group.Field("CompositeDesign")!.Number = composite ? 1 : 0;
        Changed();
    }
}
