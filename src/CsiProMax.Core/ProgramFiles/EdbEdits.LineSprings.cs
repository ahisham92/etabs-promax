namespace CsiProMax.ProgramFiles;

/// <summary>Line spring properties written into SAFE 20.1's own file (format 19.16), as SAFE 20.1 saved its own CPM-LS1
/// (Ehab's one-change saves, branch ehab/safe20-own-saves, safe/saves/safe20/line-spring.FDB, 2026-12-14; he handed the
/// line springs to us on issue 784).</summary>
public sealed partial class EdbEdits
{
    /// <summary>The fields of a SAFE 20.1 line spring (LineSpringProperty format 3) that hold U1, U2, U3 and R1 in SAFE
    /// 20.1's own saves (CPM-LS1 U3 5710; CPM-LS2 1001, 2002, 5710, 3003 in line-spring2.FDB, Ehab 2026-12-14).</summary>
    const int LineSpringU1 = 8;

    /// <summary>
    /// Adds a linear line spring property with U1, U2, U3 (per unit length) and R1, as SAFE 20.1 saved
    /// SetLineSpringProp("CPM-LS1", 0, 0, 5710, 0) and ("CPM-LS2", 1001, 2002, 5710, 3003), linear, colour -1: format 3
    /// in section 2's eighth list, the colour -1 as SAFE kept it, the four in fields 8 to 11 and the values SAFE 20.1 gave
    /// the rest. Any other file than SAFE 20.1's is refused by name.
    /// </summary>
    public void AddLineSpring(string name, double u1, double u2, double u3, double r1)
    {
        if (!IsSafe20 && !EtabsLineSprings) throw Refused($"line spring {name}: line springs are written only into SAFE 20.1's and ETABS 23.2's own files yet"); // ETABS itself
        var field = Model.Section(PropertiesSection).Field("Unknown8") ?? throw NoTemplate("the line spring list");
        var list = field.Items ??= [];
        if (list.Any(p => p.Field("Name")?.Text == name)) throw Refused($"a second line spring named {name}");
        if (list.Any(p => p.Class != "LineSpringProperty" || p.Format != 3)) throw Refused("a line spring list holding records of another format");
        var spring = Blank("LineSpringProperty", 3);
        var f = spring.Items!;
        SetText(f[0], name);
        SetText(f[1], Guid.NewGuid().ToString("D"));
        f[3].Number = -1;
        f[5].Number = 1;
        f[12].Number = 1;
        SetDouble(f[LineSpringU1], u1); SetDouble(f[LineSpringU1 + 1], u2); SetDouble(f[LineSpringU1 + 2], u3); SetDouble(f[LineSpringU1 + 3], r1);
        SetDoubles(f, (14, 1), (15, 1), (17, 1), (18, 1), (19, 1), (20, 1));
        list.Add(spring);
        Changed();
    }

    /// <summary>
    /// A line spring property SAFE's file has, renamed, given other stiffnesses or deleted (Ahmed 2026-12-23). A frame holds
    /// its spring's place in the list, not its name (SetLineSpring), so a rename is the name alone and the frames follow it,
    /// and a delete moves every later place down one, as ETABS 23.2 saved for a slab property before the end (D4). No SAFE
    /// save shows one of these yet.
    /// </summary>
    public void RenameLineSpring(string name, string to)
    {
        var (list, at) = KeptLineSpring(name);
        if (list.Any(p => p.Field("Name")?.Text == to)) throw Refused($"a second line spring named {to}");
        SetText(list[at - 1].Items![0], to);
        Changed();
    }

    /// <inheritdoc cref="RenameLineSpring"/>
    public void SetLineSpringStiffness(string name, IReadOnlyList<double> u1u2u3r1)
    {
        var (list, at) = KeptLineSpring(name, EtabsLineSprings);
        for (var k = 0; k < 4; k++) SetDouble(list[at - 1].Items![LineSpringU1 + k], u1u2u3r1[k]);
        if (IsEtabsFile) NotProvenInEtabs($"line spring {name} given other stiffnesses"); // no save of ETABS's own shows it (2026-12-23)
        Changed();
    }

    /// <summary>Deletes a line spring property. A frame still on it is left with none: the Engine deletes only one that is
    /// assigned to nothing, so such a frame is given another spring, or none, later in the same save.</summary>
    /// <inheritdoc cref="RenameLineSpring"/>
    public void DeleteLineSpring(string name)
    {
        var (list, at) = KeptLineSpring(name, EtabsLineSprings);
        var frames = List(ObjectsSection, FrameList, "frames");
        if (frames.Any(f => f.Items is not { Count: > FLineSpring } || f.Items[FLineSpring].Kind != RecordLayouts.Kind.Int32)) throw NoTemplate("a frame's line spring slot");
        list.RemoveAt(at - 1);
        foreach (var place in frames.Select(f => f.Items![FLineSpring]))
            if (place.Number == at) place.Number = 0;
            else if (place.Number > at) place.Number--;
        // The first line spring made the list (AddLineSpring); with none left it is none again.
        if (list.Count == 0) Model.Section(PropertiesSection).Field("Unknown8")!.Items = null;
        if (IsEtabsFile) NotProvenInEtabs($"line spring {name} deleted"); // ETABS's own delete of a point and an area spring is RN9 (2026-12-23)
        Changed();
    }

    (List<Value> List, int At) KeptLineSpring(string name, bool etabs = false)
    {
        if (!IsSafe20 && !IsSafe227 && !etabs) throw Refused($"changing line spring {name}, which is written into SAFE's own file only");
        var list = Model.Section(PropertiesSection).Field("Unknown8")?.Items ?? throw new InvalidDataException($"The model has no line spring {name}.");
        var at = DefinitionAt(list, d => d.Field("Name")?.Text, name, "line spring");
        return list[at - 1] is { Class: "LineSpringProperty", Format: 3 } ? (list, at) : throw Refused($"line spring {name}, whose record is of another format");
    }
}
