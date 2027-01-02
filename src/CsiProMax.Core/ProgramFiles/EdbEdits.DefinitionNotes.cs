namespace CsiProMax.ProgramFiles;

/// <summary>
/// The notes of a material, a frame section and a deck, and a frame section's colour, as ETABS 23.2 saved them from its
/// tables in request 17 (Ahmed's run copy, 2026-12-06): U02 "Material Properties - General" Notes into the material's
/// Notes field; U04 "Frame Section Property Definitions - Steel I/Wide Flange" Notes into the section's field 4; U05
/// "Deck Property Definitions" Notes into the shell property's field 2, the record every slab, wall and deck property
/// shares (ShellProperty format 10), so a slab's and a wall's notes go there too. Nothing else in the file changed with them.
/// A frame section's colour is its Color field, the number ETABS's tables show by name (EdbModel.ColourNames).
/// </summary>
public sealed partial class EdbEdits
{
    public static readonly IReadOnlyDictionary<string, string> NoteKinds = new Dictionary<string, string> { ["material"] = "Materials", ["frame section"] = "FrameSections", ["shell property"] = "Shells" };

    Value DefinitionRecord(string kind, string name)
    {
        var list = PropertyList(NoteKinds[kind], $"the {kind} list");
        var rec = list.FirstOrDefault(r => r.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no {kind} {name}.");
        var ok = kind switch
        {
            "material" => Is(rec, "MaterialProperty", 3),
            "frame section" => Is(rec, "FrameSection", 19) || IsSafe20 && Is(rec, "FrameSection", 14),
            // SAFE 20.1's slab, wall and deck properties are of format 8, Notes the same field 2 (its RC-PN file).
            _ => Is(rec, "ShellProperty", 10) || IsSafe20 && Is(rec, "ShellProperty", 8) && rec.Items![2].Name == "Notes",
        };
        if (!ok) throw Refused($"the notes of {kind} {name}, a {rec.Class} of format {rec.Format} (proven on ETABS 23.2's own, request 17)");
        return rec;
    }

    static Value NotesField(Value rec, string kind) => kind == "frame section" ? rec.Items![4] : kind == "shell property" ? rec.Items![2] : rec.Field("Notes")!;

    /// <summary>The notes the file holds for the definition, or null when it has no such definition of the proven format.</summary>
    public static string? NotesOf(ProgramModel model, string kind, string name)
    {
        try { var rec = new EdbEdits(model).DefinitionRecord(kind, name); return NotesField(rec, kind).Text; }
        catch (Exception e) when (e is InvalidDataException) { return null; }
    }

    public void SetDefinitionNotes(string kind, string name, string notes)
    {
        if (notes.Length > 255 || notes.Any(char.IsControl)) throw Refused($"notes of {kind} {name} longer than 255 characters or with a line break");
        SetText(NotesField(DefinitionRecord(kind, name), kind), notes);
        // SAFE 20.1's FrameSection@14 starts with ETABS's own fields (name, import name, two texts and a GUID): field 4 is "" in all its saves.
        Changed();
    }

    /// <summary>A frame section's colour number (null when the file has no such section of the proven format).</summary>
    /// <summary>A slab, wall or deck property's colour: the record's own Color, the same number in ETABS and SAFE (RC-PN's Wall1 red,
    /// Model-A's walls), or null where the file has no such property.</summary>
    public static int? ShellColourOf(ProgramModel model, string name) =>
        model.Section(PropertiesSection).Field("Shells")?.Items?.FirstOrDefault(s => s.Field("Name")?.Text == name)?.Field("Color") is { } c ? (int)c.Number : null;

    public void SetShellColour(string name, int colour)
    {
        (Model.Section(PropertiesSection).Field("Shells")?.Items?.FirstOrDefault(s => s.Field("Name")?.Text == name)?.Field("Color") ?? throw new InvalidDataException($"The model has no slab, wall or deck property {name}.")).Number = colour;
        Changed();
    }

    public static int? FrameColourOf(ProgramModel model, string name)
    {
        try { return (int)new EdbEdits(model).ColouredSection(name).Field("Color")!.Number; }
        catch (InvalidDataException) { return null; }
    }

    public void SetFrameSectionColour(string name, int colour)
    {
        ColouredSection(name).Field("Color")!.Number = colour;
        Changed();
    }

    /// <summary>Each group of the file with its colour number.</summary>
    public static Dictionary<string, int> GroupColours(ProgramModel model)
    {
        var all = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var g in new EdbEdits(model).List(GroupsSection, 0, "groups"))
            if (g.Class == "Group" && g.Field("Name")?.Text is { } name && g.Field("Color") is { } c) all[name] = (int)c.Number;
        return all;
    }

    /// <summary>A group's colour number (null when the file has no such group).</summary>
    public static int? GroupColourOf(ProgramModel model, string name) =>
        new EdbEdits(model).List(GroupsSection, 0, "groups").FirstOrDefault(g => g.Class == "Group" && g.Field("Name")?.Text == name)?.Field("Color") is { } c ? (int)c.Number : null;

    /// <summary>A group's colour (Define > Group Definitions): the one number AddGroup writes when it makes a group (25 of series 2).</summary>
    public void SetGroupColour(string name, int colour)
    {
        var group = List(GroupsSection, 0, "groups").FirstOrDefault(g => g.Class == "Group" && g.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no group {name}.");
        (group.Field("Color") ?? throw NoTemplate("a group's colour")).Number = colour;
        Changed();
    }

    // SAFE 20.1's sections are of format 14, their Color the same number by name (RC-PN's COL red, ConcBm yellow, and
    // magenta on each section Ehab added on 2026-12-22).
    Value ColouredSection(string name) =>
        IsSafe20 && FrameSectionRecord(name) is var own && Is(own, "FrameSection", 14) ? own : DefinitionRecord("frame section", name);
}
