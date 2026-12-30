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
        var library = kind == "frame section" ? own.Where(v => v.Name == "FileSection").ToHashSet<Value>(ReferenceEqualityComparer.Instance) : [];
        own.ExceptWith(library);
        // A material's grade is a word of its own, and may be the old name (CPM-MW1 on 00-base, 2026-12-23).
        var kept = !grade && kind == "material" && record.Field("Grade") is { Text: not null } g && own.Remove(g) ? g : null;
        var heads = Heads().ToHashSet<Value>(ReferenceEqualityComparer.Instance);
        // Not a call of it: an object's or a story's own name (floor D600 and slab property D600 on Ahmed's run copy), and a
        // case's own second name (DesignName: Dead on case Dead of 00-base).
        static bool OwnName(int section, Value v) => section is 1 or 3 or 4 && v.Name == "Name" || v.Name == "DesignName";
        // The steel connection design's concrete and steel are picked by the material's name: they follow the material.
        if (kind == "material") foreach (var picked in ConnectionMaterials(Model)) if (picked.Text == from) own.Add(picked);
        for (var s = 1; s <= Model.SectionCount; s++)
            if (Where(Model.Section(s), "section " + s).FirstOrDefault(x => x.Text.Text == from && !OwnName(s, x.Text) && !own.Contains(x.Text) && !ReferenceEquals(x.Text, kept) && !library.Contains(x.Text) && !heads.Contains(x.Text)) is { Text: not null } other)
                throw Refused($"renaming {kind} {from}: its name is also written in {other.Path} of the file, and no save shows what a rename does there");
        foreach (var v in own) SetText(v, to);
        if (kind == "tendon section") NotProven($"tendon section {from} renamed to {to}");
        Changed();

        IEnumerable<Value> Heads()
        {
            foreach (var part in properties.Items ?? [])
                foreach (var d in part.Items ?? []) if (d.Field("Name") is { Text: not null } n) yield return n;
            foreach (var part in Model.Section(LoadsSection).Items ?? [])
                foreach (var d in part.Items ?? []) if ((d.Field("Name") ?? (d.Items is { Count: > 0 } di ? di[0] : null)) is { Text: not null } n) yield return n;
            foreach (var d in Model.Section(1).Items![DiaphragmList].Items ?? []) if (d.Field("Name") is { Text: not null } n) yield return n;
            foreach (var part in Model.Section(GroupsSection).Items ?? [])
                foreach (var d in part.Items ?? []) if (d.Field("Name") is { Text: not null } n) yield return n;
        }

        static IEnumerable<(Value Text, string Path)> Where(Value v, string path)
        {
            if (v.Items is { } items)
                for (var i = 0; i < items.Count; i++)
                    foreach (var t in Where(items[i], path + "/" + (items[i].Class ?? items[i].Name ?? i.ToString(System.Globalization.CultureInfo.InvariantCulture)))) yield return t;
            else if (v.Text is not null) yield return (v, path);
        }
    }
}
