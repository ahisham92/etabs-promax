using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>Section designer sections and design strips (Ahmed 2026-12-04, the last tables of the .EDB writer). Each
/// edit copies what ETABS 23.2 saved for the same change on Ahmed's PC (series 3, samples/edits3); anything that
/// series did not show is refused.</summary>
public sealed partial class EdbEdits
{
    // FrameSection@19 fields the section designer's new section sets.
    const int FsMaterial = 6, FsShape = 8, FsT3 = 12, FsT2 = 13, FsWidth = 17, FsSdIndex = 57, FsPolygonCount = 88, FsRebarCount = 90, FsOutlines = 93;
    const int SdShape = 13, RectangleShape = 8;

    /// <summary>The values ETABS 23.2 gave a new, empty section designer section (155b of series 3: SD1 in 4000Psi
    /// through 'Frame Section Property Definitions - Section Designer', design type No Check/Design): the program's
    /// own 900 x 600 placeholder rectangle and its properties, no outline or bars, and the concrete record's defaults
    /// where they differ from a rectangular section's. Field number and value.</summary>
    static readonly (int Index, double Value)[] SdPlaceholder =
    [
        (FsT3, 900), (FsT2, 600), (FsWidth, 600), (27, 0), (28, 0), (29, 0), (30, 0),
        (33, 540000), (34, 540000), (35, 38032000000), (36, 36450000000), (37, 16200000000), (38, 0), (39, 450000), (40, 450000),
        (41, 81000000), (42, 81000000), (43, 54000000), (44, 54000000), (45, 121500000), (46, 81000000),
        (47, 259.8076211353316), (48, 173.20508075688772), (50, 0), (51, 0), (52, 0),
    ];

    // ConcreteProperties@6 fields: 3 and 14 vary with the section, 15 and the rebar layers' 6 and 8 too (155b).
    static readonly (int Index, long Value)[] SdConcreteInts = [(3, 1), (14, 3), (15, 3)];
    const int SdConcreteCover = 4; const double SdCover = 60;

    /// <summary>Adds an empty section designer section of a concrete material, as ETABS 23.2 kept one made through its
    /// 'Frame Section Property Definitions - Section Designer' table (155b of series 3: SD1 in 4000Psi, No Check/Design):
    /// a frame section after the last, of shape 13, with the program's 900 x 600 placeholder properties and no outline,
    /// bars or section designer shapes (the section designer list stays as it is). The record is a copy of a
    /// rectangular concrete section of the model, with every value the series showed differing set as ETABS set it;
    /// a model with no such section is refused. Shapes in the section (155c, 412) are not written yet.</summary>
    public void AddSdSection(string name, string material)
    {
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        if (sections.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        var materials = Model.Section(PropertiesSection).Field("Materials")?.Items ?? throw NoTemplate("the material list");
        var index = materials.FindIndex(m => m.Field("Name")?.Text == material) + 1;
        if (index == 0) throw new InvalidDataException($"The model has no material {material}.");
        if (materials[index - 1].Field("Type")?.Number != 2) throw Refused($"a section designer section of {material}, which is not a concrete; the series used a concrete");

        var template = sections.LastOrDefault(s => Is(s, "FrameSection", 19) && s.Items![FsShape].Number == RectangleShape
                && s.Field("Concrete") is { } c && Is(c, "ConcreteProperties", 6) && c.Field("Layers")?.Items is { Count: 9 } layers
                && layers.All(l => Is(l, "S_RebarLayerNew", 2) && l.Items!.Count > 8)
                && s.Field("TimeDependent") is { } t && Is(t, "S_SectTimeDependentParam", 1))
            ?? throw NoTemplate("a rectangular concrete frame section with its nine rebar layers");

        var section = Fresh(template);
        var f = section.Items!;
        SetText(f[0], name);
        foreach (var i in new[] { 1, 2, 4, 5, 10, 11 }) SetText(f[i], "");
        f[9].Number = 0;
        f[FsMaterial].Number = index;
        f[FsShape].Number = SdShape;
        SetDoubles(f, SdPlaceholder);
        // No place in the section designer list: an empty section has no shapes (155b).
        f[FsSdIndex].Number = 0;
        f[FsPolygonCount].Number = 0;
        section.Field("Polygons")!.Items = null;
        f[FsRebarCount].Number = 0;
        section.Field("Rebars")!.Items = null;
        f[FsOutlines].Number = 0;
        section.Field("AutoSelectList")!.Items = null;

        var concrete = section.Field("Concrete")!.Items!;
        foreach (var (i, v) in SdConcreteInts) concrete[i].Number = v;
        SetDouble(concrete[SdConcreteCover], SdCover);
        // Each rebar layer's 6 and 8: 48 and 120 for the first six layers, 48 and 144 for the last three, twice a
        // rectangular section's (155b).
        var layers = section.Field("Concrete")!.Field("Layers")!.Items!;
        for (var k = 0; k < layers.Count; k++)
        {
            var l = layers[k].Items!;
            SetNumber(l[6], 48);
            SetNumber(l[8], k < 6 ? 120 : 144);
        }
        // The notional size for creep and shrinkage of an empty section: 1.
        SetDouble(section.Field("TimeDependent")!.Items![1], 1);
        sections.Add(section);
        Changed();
    }

    /// <summary>Adds a section designer section the same as another one of the model, under a new name: the frame
    /// section copied with GUIDs of its own, and the other's shapes in the section designer list copied after the last,
    /// renamed. The program computes an SD section's properties (torsion constant, shear areas) by its own method, so a
    /// section with shapes is only ever written as a copy of one it computed (412 of series 4: SD2, a 400 x 400 C40
    /// rectangle). The copy gets its own place in the list in field 57, as ETABS gave SD3 (415).</summary>
    public void AddSdSectionLike(string name, string like)
    {
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        if (sections.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        var source = sections.FirstOrDefault(s => s.Field("Name")?.Text == like) ?? throw new InvalidDataException($"The model has no frame section {like}.");
        if (!Is(source, "FrameSection", 19) || source.Items![FsShape].Number != SdShape) throw Refused($"a section like {like}, which is not a section designer section");
        var list = Model.Section(PropertiesSection).Field("SDSections") ?? throw NoTemplate("the section designer list");
        var shapes = list.Items?.Where(s => s.Field("Name")?.Text == like).ToList() ?? [];
        if (shapes.Count > 1) throw Refused($"{like}, which the section designer list holds twice");
        if (shapes.Count == 0 && source.Items[FsPolygonCount].Number != 0) throw NoTemplate($"the section designer shapes of {like}");

        if (shapes.Count == 1 && source.Items[FsSdIndex].Number != list.Items!.IndexOf(shapes[0]) + 1)
            throw NoTemplate($"{like}'s place in the section designer list");
        var section = Fresh(source);
        SetText(section.Items![0], name);
        sections.Add(section);
        if (shapes.Count == 1)
        {
            // Field 57 is the section's place in the section designer list, from 1 (415 of series 4: SD2 1, SD3 2).
            // A copy left pointing at the original's place makes the program keep one entry on its next save.
            var copy = Fresh(shapes[0]);
            SetText(copy.Field("Name")!, name);
            list.Items!.Add(copy);
            section.Items![FsSdIndex].Number = list.Items.Count;
        }
        Changed();
    }

    /// <summary>Sets an integer or double field as the template holds it.</summary>
    static void SetNumber(Value v, double d)
    {
        if (v.Kind is Kind.Double) SetDouble(v, d);
        else v.Number = (long)d;
    }
}
