using static CsiProMax.ProgramFiles.RecordLayouts;
namespace CsiProMax.ProgramFiles;

/// <summary>
/// Wall auto select lists (Define > Wall Sections > Auto Select List), as ETABS 23.2 saved one through its table
/// "Wall Property Definitions - Auto Select List" (L13 of samples/defs-L, 2026-12-05: CPM-WAS of Wall1 and CPM-W250,
/// starting at Wall1). The list is a shell property record like its starting wall's, with its own name, Gray8Dark, a 2
/// in field 40 where a wall has 1, the start and members by their 1-based place among the shell properties, the count
/// of members and a 1 that marks it a list. Nothing else in the file changed.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>Field 40 of a shell property: 1 in a wall, 2 in a wall auto select list (L13).</summary>
    const int ShellWallKind = 40, WallAutoKind = 2;

    static bool IsWallAutoSelect(Value shell) => shell.Field("AutoSelect")?.Number == 1;

    /// <summary>Adds a wall auto select list of walls of this file, starting at <paramref name="start"/>, one of them.</summary>
    public void AddWallAutoSelectList(string name, string start, IReadOnlyList<string> members)
    {
        var shells = Model.Section(PropertiesSection).Field("Shells")?.Items ?? throw NoTemplate("the slab and wall property list");
        if (shells.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second slab or wall property named {name}");
        if (members.Count == 0) throw Refused($"wall auto select list {name} with no walls");
        if (members.Distinct().Count() != members.Count) throw Refused($"wall auto select list {name} naming a wall twice");
        if (!members.Contains(start)) throw Refused($"wall auto select list {name} starting at {start}, which is not in the list");
        var places = new List<int>();
        foreach (var m in members)
        {
            var at = shells.FindIndex(s => s.Field("Name")?.Text == m);
            if (at < 0) throw new InvalidDataException($"The model has no slab or wall property {m}.");
            var w = shells[at];
            // L13's members are plain walls of one thickness; a slab, deck or another list in a list is not captured.
            if (!Is(w, "ShellProperty", 10) || w.Field("Type") is null || w.Items![4].Number != 3 || w.Items[ShellWallKind].Number != 1 || IsWallAutoSelect(w))
                throw Refused($"{m} in wall auto select list {name}: only plain wall properties are proven (L13)");
            places.Add(at + 1);
        }
        var sibling = shells[places[members.ToList().IndexOf(start)] - 1];
        var copy = Fresh(sibling);
        if (copy.Field("AutoSelectList") is not { Kind: Kind.List } list || copy.Field("AutoSelectStart") is not { } first || copy.Field("AutoSelectCount") is not { } count)
            throw NoTemplate("a shell property with an auto select list");
        SetText(copy.Field("Name")!, name);
        copy.Field("Color")!.Number = NewColour; // Gray8Dark: L13's list was sent Cyan and ETABS kept Gray8Dark
        copy.Items![ShellWallKind].Number = WallAutoKind;
        first.Number = places[members.ToList().IndexOf(start)];
        count.Number = places.Count;
        list.Items = places.Select(p => new Value { Kind = Kind.Int32, Number = p }).ToList();
        list.Rows = 1;
        list.Columns = places.Count;
        copy.Field("AutoSelect")!.Number = 1;
        shells.Add(copy);
        Changed();
    }
}
