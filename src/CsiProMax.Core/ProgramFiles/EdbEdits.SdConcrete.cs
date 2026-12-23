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

        var entry = SdOneShape(name, material, 9, "Rectangle1", new double[6], d / 2, b / 2, b / 2);
        var s = entry.Items!;
        s[3].Number = 2;
        var halfWidth = SdRectangleProperties(section, entry, d, b);
        f[FsShape].Number = SdShape;
        var area = d * b;
        concrete[3].Number = 1;
        if (section.Field("TimeDependent")?.Items is { Count: > 1 } time) SetDouble(time[1], area / (d + b));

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
        SdRectangleShape(g, d, b);
        list.Items.Add(entry);
        f[FsSdIndex].Number = list.Items.Count;
    }

    /// <summary>A concrete rectangle's properties as the section designer works them out, on its frame record and its section
    /// designer entry (E1, E2, W10, W11 and SWEEP's twelve conversions); the half width turned with the section.</summary>
    double SdRectangleProperties(Value section, Value entry, double d, double b)
    {
        // The rectangle rotated by the section's 90 degrees: the half width picks up the half depth times cos(pi/2) where that
        // is a binary digit of it (W10 300.00000000000006 wide; not 600 x 600, W11).
        var halfWidth = b / 2 + d / 2 * Math.Cos(Math.PI / 2);
        var area = d * b;
        double i33 = b * d * d * d / 12, i22 = d * b * b * b / 12, z33 = b * d * d / 4, z22 = d * b * b / 4;
        var shear = area * 5 / 6 * SdShearFactor;
        var j = RectangleTorsion(d, b);
        // Its principal axis: turned when it is deeper than wide, none on a square (W11).
        SetDoubles(section.Items!, (FsT2, 2 * halfWidth), (FsWidth, 2 * halfWidth), (28, 0), (33, area), (34, area), (35, j), (36, i33), (37, i22), (38, 0), (39, shear), (40, shear),
            (41, i33 / (d / 2)), (42, i33 / (d / 2)), (43, i22 / halfWidth), (44, i22 / halfWidth), (45, z33), (46, z22),
            (47, Math.Sqrt(i33 / area)), (48, Math.Sqrt(i22 / area)), (50, Math.Max(i33, i22)), (51, Math.Min(i33, i22)), (52, d > b ? -90 : -0.0));
        var polar = i33 + i22;
        var p = Blank("S_SDProperties", 3);
        SetDoubles(p.Items!, (0, d), (1, 2 * halfWidth), (4, area), (5, j), (6, i22), (7, i33), (9, polar), (10, shear), (11, shear),
            (12, i22 / halfWidth), (13, i33 / (d / 2)), (14, i22 / halfWidth), (15, i33 / (d / 2)), (16, z22), (17, z33),
            (18, Math.Sqrt(i22 / area)), (19, Math.Sqrt(i33 / area)), (20, Math.Sqrt(polar / area)), (25, area), (26, area), (30, z33), (31, z22));
        entry.Items![25] = Named(p, entry.Items[25].Name);
        return halfWidth;
    }

    /// <summary>The solid rectangle's own size, properties and index in its shape record.</summary>
    void SdRectangleShape(List<Value> g, double d, double b)
    {
        double area = d * b, i33 = b * d * d * d / 12, i22 = d * b * b * b / 12, polar = i33 + i22;
        g[20] = Named(Blank("S_SDStructSteelObject", 2), g[20].Name);
        SetDoubles(g[22].Items!, (0, d), (1, b));
        var p = Blank("S_SDProperties", 3);
        SetDoubles(p.Items!, (4, area), (6, i33), (7, i22), (9, polar), (10, area), (11, area), (12, i33 / (d / 2)), (13, i22 / (b / 2)),
            (14, i33 / (d / 2)), (15, i22 / (b / 2)), (18, Math.Sqrt(i33 / area)), (19, Math.Sqrt(i22 / area)), (20, Math.Sqrt(polar / area)));
        g[25] = Named(p, g[25].Name);
        g[27].Number = 1;
        g[28].Items = [new Value { Kind = Kind.Int32, Number = 1 }, new Value { Kind = Kind.Int32, Name = "Index", Number = 1 }];
    }

    /// <summary>A section to be checked has one hinge strain where one to be designed has eight (W11 and SWEEP against W10).</summary>
    static void SdCheckHinge(List<Value> entry)
    {
        entry[11].Number = 0; entry[12].Number = 1; entry[18].Number = 1;
        entry[13].Items = [DoubleValue(1)];
    }

    /// <summary>
    /// A new section designer section of one concrete rectangle at the origin, as ETABS 23.2 saved W11 of FINALSAVES2 (2026-12-17:
    /// 600 x 600, Concrete Column, Reinforcement to be Checked, drawn in the section designer with no bars): the frame record
    /// of a concrete rectangle of the file (<paramref name="like"/>) with what a new section holds in place of its own.
    /// </summary>
    public void AddSdConcreteRectangle(string name, string like, string materialName, double d, double b, bool design, double lengthM)
    {
        var properties = Model.Section(PropertiesSection);
        var sections = properties.Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        if (sections.Any(x => x.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        var from = sections.FirstOrDefault(x => x.Field("Name")?.Text == like) ?? throw new InvalidDataException($"The model has no frame section {like}.");
        if (!Is(from, "FrameSection", 19) || from.Items![FsShape].Number != RectangleShape || from.Items[7].Class != "ConcreteProperties") throw NoTemplate($"the frame section record of {like}");
        var materials = properties.Field("Materials")?.Items ?? throw NoTemplate("the material list");
        var material = materials.FindIndex(x => x.Field("Name")?.Text == materialName) + 1;
        if (material < 1 || materials[material - 1].Field("Concrete")?.Field("Fc")?.Double is not { } fc) throw Refused($"{name} of {materialName}, which is not a concrete");
        var list = properties.Field("SDSections") ?? throw NoTemplate("the section designer list");
        list.Items ??= [];

        var section = Fresh(from);
        var f = section.Items!;
        SetText(f[0], name);
        f[FsMaterial].Number = material;
        f[FsShape].Number = SdShape;
        var c = f[7].Items!;
        c[CpType].Number = 1; c[CpAlong3].Number = 3; c[CpAlong2].Number = 3; c[CpDesign].Number = design ? 1 : 0;
        // The sizes of a new section, 25, 15, 15, 25 and 20 mm, that no shape has yet (as the auto select lists of a new model).
        SetDoubles(f, (FsT3, d), (14, 0.025 / lengthM), (15, 0.015 / lengthM), (16, 0.015 / lengthM), (18, 0.025 / lengthM), (19, 0.02 / lengthM), (28, 0), (30, 0));
        f[62].Number = 0;
        section.Field("Color")!.Number = 16776960; // cyan, W11's own; the save sets the Engine's after
        f[FsOutlines].Number = 1;
        f[FsRebarCount].Number = 0;
        section.Field("Rebars")!.Items = null;
        if (section.Field("Polygons")?.Items is [{ } polygon] && polygon.Field("Points")?.Items is { Count: 4 } points && polygon.Field("Curves")?.Items is { Count: 4 } curves)
        {
            // About the section's middle: top left, top right, bottom right, bottom left.
            (double X, double Y)[] corners = [(-b / 2, d / 2), (b / 2, d / 2), (b / 2, -d / 2), (-b / 2, -d / 2)];
            for (var k = 0; k < 4; k++)
            {
                var (p, q) = (corners[k], corners[(k + 1) % 4]);
                SetDoubles(points[k].Items!, (0, p.X), (1, p.Y));
                SetDoubles(curves[k].Items![4].Items!, (0, p.X), (1, q.X));
                SetDoubles(curves[k].Items![5].Items!, (0, p.Y), (1, q.Y));
            }
            foreach (var k in new[] { 0, 9, 10 }) polygon.Items![k].Number = 0;
            SetText(polygon.Items![11], "~NothingString~");
            f[FsPolygonCount].Number = 1;
        }
        else { section.Field("Polygons")!.Items = null; f[FsPolygonCount].Number = 0; }
        if (section.Field("TimeDependent")?.Items is { Count: > 4 } time)
        {
            SetDouble(time[1], d * b / (d + b));
            if (time[4].Items is { Count: > 16 } t) SetDoubles(t, (1, 0.6 / lengthM), (2, 0.6 / lengthM), (3, 0.6 / lengthM), (7, 1.2 / lengthM), (8, 1.2 / lengthM), (16, 0.3 / lengthM));
        }

        var entry = SdOneShape(name, material, 9, "Rectangle1", new double[6], d / 2, b / 2, b / 2);
        var s = entry.Items!;
        s[3].Number = 2;
        if (!design) SdCheckHinge(s);
        var halfWidth = SdRectangleProperties(section, entry, d, b);
        var squash = -0.85 * fc * d * b;
        SetDoubles(s[38].Items!, (6, squash), (11, squash / 2), (13, -d / 2), (14, d / 2), (15, -halfWidth), (16, halfWidth));
        var g = s[5].Items![0].Items!;
        g[8].Items = [SdMaterial(-1)];
        g[9].Items = [SdMaterial(material)];
        g[9].Items![0].Items![1].Number = 6908265;
        SdRectangleShape(g, d, b);
        list.Items.Add(entry);
        f[FsSdIndex].Number = list.Items.Count;
        sections.Add(section);
        Changed();
    }
}
