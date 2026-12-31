using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>Gives a definition another name in its own record (EdbSave.DefinitionRenames.cs): objects and other definitions
/// name it by its place in its list, as its deletes show (EdbEdits.DefinitionDeletes.cs).</summary>
public sealed partial class EdbEdits
{
    public void RenameDefinition(string kind, string from, string to, bool grade = false)
    {
        Value? NameOf(Value d) => kind is "load pattern" or "load case" or "combination" ? d.Items?[0] : d.Field("Name");
        var properties = Model.Section(PropertiesSection);
        var list = kind switch
        {
            "material" => properties.Field("Materials")?.Items,
            "frame section" => properties.Field("FrameSections")?.Items,
            "slab or wall property" => properties.Field("Shells")?.Items,
            "point spring" => properties.Field("PointSprings")?.Items,
            "line spring" => properties.Field("Unknown8")?.Items, // the line spring list (EdbEdits.LineSprings.cs)
            "tendon section" => PropertyList("Tendons", "the tendon section list"),
            "area spring" => properties.Field("AreaSprings")?.Items,
            "load pattern" => List(LoadsSection, LoadPatternList, "load patterns"),
            "load case" => List(LoadsSection, LoadCaseList, "load cases"),
            "combination" => ItemsAt(LoadsSection, ComboList),
            "group" => List(GroupsSection, 0, "groups"),
            "diaphragm" => Model.Section(1).Items![DiaphragmList].Items,
            _ => throw NoTemplate($"a list of {kind}s"),
        } ?? throw NoTemplate($"the {kind} list");
        if (list.Any(d => string.Equals(NameOf(d)?.Text, to, StringComparison.OrdinalIgnoreCase) && NameOf(d)?.Text != from)) throw Refused($"a second {kind} named {to}");
        var record = list[DefinitionAt(list, d => NameOf(d)?.Text, from, kind) - 1];
        if (kind == "group" && record.Field("IsAll")?.Number == 1) throw Refused($"renaming group {from}, the group of everything");
        // A definition of another kind may have the same name (a load pattern and its own case) and keeps it. The name written
        // anywhere else than at the head of a definition may be how something calls this one, which no save shows.
        var own = Texts(record).Where(v => v.Text == from).ToHashSet<Value>(ReferenceEqualityComparer.Instance);
        // A case's DesignName stays as it was (Modal renamed by ETABS, RN1 of 2026-12-23).
        if (kind == "load case") own.RemoveWhere(v => v.Name == "DesignName");
        // The size a section took from a library stays that library's own (W14X500 of 00-base, AISC14), whatever the section is called.
        var library = kind == "frame section" ? own.Where(v => v.Name is "FileSection" or "ImportName").ToHashSet<Value>(ReferenceEqualityComparer.Instance) : [];
        // Another section taken from the library at the same size (ZW9 of NPZ, 2026-12-31) says it in three places of its own.
        if (kind == "frame section") foreach (var other in list) if (other.Items is { Count: > 5 } o) library.UnionWith([o[1], o[2], o[5]]);
        own.ExceptWith(library);
        // A material's grade is a word of its own, and may be the old name (CPM-MW1 on 00-base, 2026-12-23).
        var kept = !grade && kind == "material" && record.Field("Grade") is { Text: not null } g && own.Remove(g) ? g : null;
        var heads = nameHeads ?? Heads().ToHashSet<Value>(ReferenceEqualityComparer.Instance);
        // Not a call of it: an object's or a story's own name (floor D600 and slab property D600 on Ahmed's run copy), and a
        // case's own second name (DesignName: Dead on case Dead of 00-base).
        static bool OwnName(int section, Value v) => section is 1 or 3 or 4 && v.Name == "Name" || v.Name == "DesignName";
        // The steel connection design's concrete and steel are picked by the material's name: they follow the material.
        if (kind == "material") foreach (var picked in ConnectionMaterials(Model)) if (picked.Text == from) own.Add(picked);
        foreach (var (section, text, path) in nameTexts is { } known ? known.GetValueOrDefault(from) ?? [] : Written([from]).GetValueOrDefault(from) ?? [])
            if (text.Text == from && !OwnName(section, text) && !own.Contains(text) && !ReferenceEquals(text, kept) && !library.Contains(text) && !heads.Contains(text))
                throw Refused($"renaming {kind} {from}: its name is also written in {path} of the file, and no save shows what a rename does there");
        foreach (var v in own) SetText(v, to);
        if (kind == "tendon section") NotProven($"tendon section {from} renamed to {to}");
        Changed();
    }

    // Where the file writes the names about to change, and the heads of its definitions, looked up once for many renames: each rename walked
    // the whole file for them, minutes for the 497 combinations of a large model (2026-12-30).
    Dictionary<string, List<(int Section, Value Text, string Path)>>? nameTexts;
    HashSet<Value>? nameHeads;

    /// <summary>Said before many renames, with the names that change.</summary>
    internal void AboutToRename(IEnumerable<string> names)
    {
        nameTexts = Written(names);
        nameHeads = Heads().ToHashSet<Value>(ReferenceEqualityComparer.Instance);
    }

    Dictionary<string, List<(int Section, Value Text, string Path)>> Written(IEnumerable<string> names)
    {
        var found = names.Distinct(StringComparer.Ordinal).ToDictionary(n => n, _ => new List<(int, Value, string)>(), StringComparer.Ordinal);
        for (var s = 1; s <= Model.SectionCount; s++)
            foreach (var (text, path) in Where(Model.Section(s), "section " + s)) if (found.TryGetValue(text.Text!, out var list)) list.Add((s, text, path));
        return found;

        static IEnumerable<(Value Text, string Path)> Where(Value v, string path)
        {
            if (v.Items is { } items)
                for (var i = 0; i < items.Count; i++)
                    foreach (var t in Where(items[i], path + "/" + (items[i].Class ?? items[i].Name ?? i.ToString(System.Globalization.CultureInfo.InvariantCulture)))) yield return t;
            else if (v.Text is not null) yield return (v, path);
        }
    }

    IEnumerable<Value> Heads()
    {
        var properties = Model.Section(PropertiesSection);
        foreach (var part in properties.Items ?? [])
            foreach (var d in part.Items ?? []) if (d.Field("Name") is { Text: not null } n) yield return n;
        foreach (var part in Model.Section(LoadsSection).Items ?? [])
            foreach (var d in part.Items ?? []) if ((d.Field("Name") ?? (d.Items is { Count: > 0 } di ? di[0] : null)) is { Text: not null } n) yield return n;
        foreach (var d in Model.Section(1).Items![DiaphragmList].Items ?? []) if (d.Field("Name") is { Text: not null } n) yield return n;
        foreach (var part in Model.Section(GroupsSection).Items ?? [])
            foreach (var d in part.Items ?? []) if (d.Field("Name") is { Text: not null } n) yield return n;
    }
}
