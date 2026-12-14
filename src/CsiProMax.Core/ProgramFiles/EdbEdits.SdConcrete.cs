using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Copy to SD Section and Convert to SD Section of a concrete rectangle (frame_section_to_sd; tonight's checklist
/// 2026-12-14: "a change to the SD Section rows of frame section FSec1 / CPM-SDC is not written into the .EDB"), as ETABS
/// 23.2 saved them on Ahmed's PC: E1 copied ConcBm (500 x 375, beam rebar) to FSec1, E2 converted BM300x600 (600 x 300)
/// in place (pc-captures/tonight). ETABS works the section's properties again by its section designer:
/// - the frame record is the source's, with shape 13, its place in the section designer list (field 57), concrete field
///   3 set to 1, and the properties of the rectangle as the section designer gives them: area, inertias, moduli and radii
///   in closed form (E1 and E2 to the last digit), the half width the corner rotated by 90 degrees in doubles (E1
///   375.00000000000006), principal angle -90, product of inertia +0, and the notional size A / (D + B);
/// - the torsion constant by RectangleTorsion, ETABS's own for a rectangle (the section designer's differs from it in the
///   15th digit: E1 4767554396.05524 against ConcBm's 4767554396.055257; a section made from the .e2k holds the program's
///   900 x 600 placeholder until it is drawn, as 00-base's ConcBm), and the shear areas are 5/6 A times 1.000004947649479, the factor of the section
///   designer's mesh in both E1 and E2 (to the 16th digit);
/// - the section designer entry holds one solid rectangle of the concrete (Rectangle1), its properties and the fibre
///   hinge's -0.85 f'c A and half of it (E1 to the last digit); the shape's product of inertia, which ETABS left at
///   -5.96e-8 (E1) or 0 (E2) by rounding, is written 0.
/// The outline and bars (Polygons, Rebars) stay as the source has them, for ETABS to draw again, as the other writers.
/// Copy gives the copy new GUIDs, as the steel copies (CopyToSdSection); convert keeps the section's record and GUIDs
/// (E2). Only a section with beam rebar is written: a column's bars become a rebar shape (E2), which is not written.
/// </summary>
public sealed partial class EdbEdits
{
    const double SdShearFactor = 1.000004947649479;
    const int ConcreteMaterialType = 2;

    /// <summary>Copy to SD Section of a concrete rectangle with beam rebar: a new section <paramref name="name"/>.</summary>
    public void CopyConcreteToSdSection(string name, string source)
    {
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        if (sections.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        var from = sections.FirstOrDefault(s => s.Field("Name")?.Text == source) ?? throw new InvalidDataException($"The model has no frame section {source}.");
        var copy = Fresh(from);
        SetText(copy.Items![0], name);
        ConcreteToSd(copy, name, source);
        sections.Add(copy);
        Changed();
    }

    /// <summary>Convert to SD Section of a concrete rectangle with beam rebar: the section itself, its members keep it.</summary>
    public void ConvertConcreteToSdSection(string name)
    {
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        var section = sections.FirstOrDefault(s => s.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no frame section {name}.");
        ConcreteToSd(section, name, name);
        Changed();
    }

    void ConcreteToSd(Value section, string name, string source)
    {
        if (!Is(section, "FrameSection", 19)) throw NoTemplate($"the frame section record of {source}");
        var f = section.Items!;
        if (f[FsShape].Number != RectangleShape) throw Refused($"{source} to a section designer section (shape {f[FsShape].Number}); the saves made one of a concrete rectangle");
        var properties = Model.Section(PropertiesSection);
        var materials = properties.Field("Materials")?.Items ?? throw NoTemplate("the material list");
        var material = f[FsMaterial].Number;
        if (material < 1 || material > materials.Count || materials[(int)material - 1].Field("Type")?.Number != ConcreteMaterialType)
            throw Refused($"{source} to a section designer section, which is not of a concrete material");
        var fc = materials[(int)material - 1].Field("Concrete")?.Field("Fc") ?? throw NoTemplate($"the f'c of {source}'s concrete");
        if (section.Field("Concrete")?.Items is not { } concrete || concrete.Count < 17 || !Is(section.Field("Concrete")!, "ConcreteProperties", 6))
            throw NoTemplate($"the concrete record of {source}");
        // Beam rebar (3 = 2) as ConcBm in E1, or a beam made a column already; a column's bars are a rebar shape (E2).
        if (concrete[3].Number != 2) throw Refused($"{source} to a section designer section with its column bars; the bars become a rebar shape (type 32, SdRectBars), whose record and the fibre hinge's summed bar terms are not written yet");
        double d = f[FsT3].Double, b = f[FsT2].Double;
        if (!(d > 0) || !(b > 0) || b > d) throw Refused($"{source} ({N(d)} x {N(b)}) to a section designer section; the saves made one deeper than wide");

        var list = properties.Field("SDSections") ?? throw NoTemplate("the section designer list");
        list.Items ??= [];
        if (list.Items.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second section designer entry named {name}");

        // The rectangle rotated by the section's 90 degrees: the half width picks up the half depth times cos(pi/2).
        var halfWidth = b / 2 + d / 2 * Math.Cos(Math.PI / 2);
        var area = d * b;
        double i33 = b * d * d * d / 12, i22 = d * b * b * b / 12, z33 = b * d * d / 4, z22 = d * b * b / 4;
        var shear = area * 5 / 6 * SdShearFactor;
        var j = RectangleTorsion(d, b);
        f[FsShape].Number = SdShape;
        SetDoubles(f, (FsT2, 2 * halfWidth), (FsWidth, 2 * halfWidth), (33, area), (34, area), (35, j), (36, i33), (37, i22), (38, 0), (39, shear), (40, shear),
            (41, i33 / (d / 2)), (42, i33 / (d / 2)), (43, i22 / halfWidth), (44, i22 / halfWidth), (45, z33), (46, z22),
            (47, Math.Sqrt(i33 / area)), (48, Math.Sqrt(i22 / area)), (50, Math.Max(i33, i22)), (51, Math.Min(i33, i22)), (52, -90));
        concrete[3].Number = 1;
        if (section.Field("TimeDependent")?.Items is { Count: > 1 } time) SetDouble(time[1], area / (d + b));

        var entry = SdOneShape(name, material, 9, "Rectangle1", new double[6], d / 2, halfWidth, halfWidth);
        var s = entry.Items!;
        s[3].Number = 2;
        var polar = i33 + i22;
        var sectionProperties = Blank("S_SDProperties", 3);
        SetDoubles(sectionProperties.Items!, (0, d), (1, 2 * halfWidth), (4, area), (5, j), (6, i22), (7, i33), (9, polar), (10, shear), (11, shear),
            (12, i22 / halfWidth), (13, i33 / (d / 2)), (14, i22 / halfWidth), (15, i33 / (d / 2)), (16, z22), (17, z33),
            (18, Math.Sqrt(i22 / area)), (19, Math.Sqrt(i33 / area)), (20, Math.Sqrt(polar / area)), (25, area), (26, area), (30, z33), (31, z22));
        s[25] = Named(sectionProperties, s[25].Name);
        var hinge = s[38].Items!;
        var squash = -0.85 * fc.Double * area;
        SetDoubles(hinge, (6, squash), (11, squash / 2), (13, -d / 2), (14, d / 2), (15, -halfWidth), (16, halfWidth));

        var shape = s[5].Items![0];
        var g = shape.Items!;
        // The concrete is in the shape's second material list (E1: Material -1, RebarMaterial the concrete, its colour
        // and a field holding the bits of 3).
        g[8].Items = [SdMaterial(-1)];
        var concreteMaterial = SdMaterial(material);
        concreteMaterial.Items![1].Number = 6908265;
        SetDouble(concreteMaterial.Items[7], BitConverter.Int64BitsToDouble(3));
        g[9].Items = [concreteMaterial];
        g[20] = Named(Blank("S_SDStructSteelObject", 2), g[20].Name);
        var solid = g[22].Items!;
        SetDoubles(solid, (0, d), (1, b));
        var shapeProperties = Blank("S_SDProperties", 3);
        SetDoubles(shapeProperties.Items!, (4, area), (6, i33), (7, i22), (9, polar), (10, area), (11, area), (12, i33 / (d / 2)), (13, i22 / (b / 2)),
            (14, i33 / (d / 2)), (15, i22 / (b / 2)), (18, Math.Sqrt(i33 / area)), (19, Math.Sqrt(i22 / area)), (20, Math.Sqrt(polar / area)));
        g[25] = Named(shapeProperties, g[25].Name);
        g[27].Number = 1;
        g[28].Items = [new Value { Kind = Kind.Int32, Number = 1 }, new Value { Kind = Kind.Int32, Name = "Index", Number = 1 }];
        list.Items.Add(entry);
        f[FsSdIndex].Number = list.Items.Count;
    }
}
