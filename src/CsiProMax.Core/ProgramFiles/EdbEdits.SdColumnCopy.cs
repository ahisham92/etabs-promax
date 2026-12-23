using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Copy to SD Section of a concrete rectangle with its column bars, as ETABS 23.2 Ultimate saved it with one click and no
/// form (SWEEP of tonight's captures, Ahmed's PC 2026-12-14: eleven column rectangles SW02-SW20 copied to FSec1-FSec11,
/// 2 x 2 to 6 x 4 bars of 12 to 32, ties 10 to 16, covers 30 to 60, three concretes). Every field of the eleven is what
/// this writes, to the last digit (EdbSdColumnCopyTests):
/// - the frame record is the source's as it is, GUID too, with shape 13 and its place in the section designer list
///   (field 57): ETABS does not work the properties again on such a copy, and keeps the column's bars;
/// - the section designer entry is the concrete's (design type concrete, check as the source has it), its properties
///   and the fibre hinge's forces 0 (the one-click copy leaves them for the section designer form to work out), the
///   fibre hinge box the half depth and the half width turned by 90 degrees;
/// - two shapes: Rectangle1 (type 9, the concrete in its second material list, the solid's width field D and depth
///   field B), and RectBar1 (type 32, RECT REBAR) of the bars' material, D - 2 cover - 2 tie by B - 2 cover - 2 tie
///   (SdRectBars.Layout), four corner bars and four edge bars of the section's size as the rebar list holds it (index,
///   area, diameter), the edge spacings and side counts, the bar count and the tie bar.
/// A column to be designed gets its properties and fibre hinge worked out instead (W10 and SD2's FSec1, 2026-12-23).
/// </summary>
public sealed partial class EdbEdits
{
    // ConcreteProperties@6: bar materials, column (3 = 1), cover, bars along 3 and 2, check (0) or design (1), bar sizes.
    const int CpLongMaterial = 1, CpConfineMaterial = 2, CpType = 3, CpCover = 12, CpAlong3 = 14, CpAlong2 = 15, CpDesign = 16,
        CpLongSize = 17, CpCornerSize = 18, CpTieSize = 19;

    /// <summary>Copy to SD Section of a concrete rectangle with column bars: a new section <paramref name="name"/>.</summary>
    public void CopyConcreteColumnToSdSection(string name, string source)
    {
        var properties = Model.Section(PropertiesSection);
        var sections = properties.Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        if (sections.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        var from = sections.FirstOrDefault(s => s.Field("Name")?.Text == source) ?? throw new InvalidDataException($"The model has no frame section {source}.");
        if (!Is(from, "FrameSection", 19)) throw NoTemplate($"the frame section record of {source}");
        var f = from.Items!;
        if (f[FsShape].Number != RectangleShape) throw Refused($"{source} to a section designer section (shape {f[FsShape].Number}); the saves made one of a concrete rectangle");
        var materials = properties.Field("Materials")?.Items ?? throw NoTemplate("the material list");
        var material = f[FsMaterial].Number;
        if (material < 1 || material > materials.Count || materials[(int)material - 1].Field("Type")?.Number != ConcreteMaterialType)
            throw Refused($"{source} to a section designer section, which is not of a concrete material");
        if (from.Field("Concrete") is not { } cr || !Is(cr, "ConcreteProperties", 6) || cr.Items!.Count <= CpTieSize) throw NoTemplate($"the concrete record of {source}");
        var c = cr.Items!;
        if (c[CpType].Number != 1) throw Refused($"{source} to a section designer section with its column bars; it has none");
        var rebars = properties.Field("Rebars")?.Items ?? throw NoTemplate("the rebar size list");
        Value Size(int field)
        {
            var at = c[field].Number;
            return at >= 1 && at <= rebars.Count ? rebars[(int)at - 1] : throw NoTemplate($"the bar size of {source}");
        }
        var (bar, corner, tie) = (Size(CpLongSize), Size(CpCornerSize), Size(CpTieSize));
        // SWEEP's columns had one bar size at corners and edges; which list (Bars1, Bars2) holds the corners is not shown.
        if (c[CpCornerSize].Number != c[CpLongSize].Number) throw Refused($"{source} to a section designer section with corner bars of another size; the saves had one size");
        if (c[CpLongMaterial].Number < 1 || c[CpLongMaterial].Number > materials.Count) throw NoTemplate($"the bar material of {source}");
        int along3 = (int)c[CpAlong3].Number, along2 = (int)c[CpAlong2].Number;
        if (along3 < 2 || along2 < 2) throw Refused($"{source} to a section designer section with fewer than 2 bars along a side");
        double d = f[FsT3].Double, b = f[FsT2].Double;
        if (!(d > 0) || !(b > 0)) throw Refused($"{source} ({N(d)} x {N(b)}) to a section designer section");
        var layout = SdRectBars.Layout(d, b, c[CpCover].Double, D(tie, "Diameter"), D(bar, "Diameter"), along3, along2);
        if (!(layout.Depth > 0) || !(layout.Width > 0) || layout.Spacings.Any(s => !(s > 0))) throw Refused($"{source} to a section designer section, whose bars do not fit inside the cover");

        var list = properties.Field("SDSections") ?? throw NoTemplate("the section designer list");
        list.Items ??= [];
        if (list.Items.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second section designer entry named {name}");

        var entry = SdOneShape(name, material, 9, "Rectangle1", new double[6], d / 2, b / 2, b / 2);
        var s = entry.Items!;
        var design = c[CpDesign].Number != 0;
        s[3].Number = 2; s[4].Number = 0;
        if (!design) SdCheckHinge(s);
        // The half width is the corner turned by the section's 90 degrees, in doubles (SWEEP FSec4: 150.00000000000003).
        var halfWidth = b / 2 + d / 2 * Math.Cos(Math.PI / 2);
        SetDoubles(s[38].Items!, (13, -d / 2), (14, d / 2), (15, -halfWidth), (16, halfWidth));
        var rectangle = s[5].Items![0].Items!;
        rectangle[8].Items = [SdMaterial(-1)];
        rectangle[9].Items = [SdMaterial(material)];
        SetDoubles(rectangle[22].Items!, (0, d), (1, b));

        var bars = SdOneShape(name, c[CpLongMaterial].Number, 32, "RectBar1", new double[6], 0, 0, 0).Items![5].Items![0];
        var g = bars.Items!;
        g[9].Items = [SdMaterial(-1)];
        g[15].Number = 0; g[16].Number = 2;
        var r = g[21].Items!;
        SetDoubles(r, (0, layout.Depth), (1, layout.Width));
        r[6].Items = [SdBar(corner, c[CpCornerSize].Number), SdBar(corner, c[CpCornerSize].Number), SdBar(corner, c[CpCornerSize].Number), SdBar(corner, c[CpCornerSize].Number)];
        r[7].Items = [SdBar(bar, c[CpLongSize].Number), SdBar(bar, c[CpLongSize].Number), SdBar(bar, c[CpLongSize].Number), SdBar(bar, c[CpLongSize].Number)];
        r[8].Items = layout.Spacings.Select(DoubleValue).ToList();
        r[9].Items = [Int32(2), Int32(2), Int32(2), Int32(2)];
        r[10].Items = layout.Sides.Select(n => Int32(n)).ToList();
        r[11].Number = layout.Count;
        r[^1] = Named(SdBar(tie, c[CpTieSize].Number), r[^1].Name);
        s[5].Items!.Add(bars);
        s[Sd(entry, "NumShapes")].Number = 2;

        var copy = from.Clone();
        SetText(copy.Items![0], name);
        list.Items.Add(entry);
        copy.Items[FsShape].Number = SdShape;
        copy.Items[FsSdIndex].Number = list.Items.Count;
        // To be designed (W10 of FINALSAVES2, one click on BM300x500 of 00-base; SD2's FSec1 through the form is the same): ETABS
        // works the properties and the fibre hinge out at once.
        if (design)
        {
            var m = materials[(int)material - 1];
            var fc = m.Field("Concrete")?.Field("Fc")?.Double ?? throw NoTemplate($"the f'c of {source}'s concrete");
            var fy = materials[(int)c[CpLongMaterial].Number - 1].Field("Rebar")?.Field("Fy")?.Double ?? throw NoTemplate($"the yield stress of {source}'s bars");
            halfWidth = SdRectangleProperties(copy, entry, d, b);
            SdRectangleShape(rectangle, d, b);
            // The concrete's colour and the bits of 3, as E1's rectangle to be designed; the bars' shape has no colour of its own
            // and its material names the bar size (W10).
            var concrete = rectangle[9].Items![0].Items!;
            concrete[1].Number = 6908265;
            SetDouble(concrete[7], BitConverter.Int64BitsToDouble(3));
            g[4].Number = 0;
            g[27].Number = 1;
            g[28].Items = [new Value { Kind = Kind.Int32, Number = 1 }, new Value { Kind = Kind.Int32, Name = "Index", Number = 2 }];
            var steel = g[8].Items![0];
            steel.Items![3] = Named(SdBar(bar, c[CpLongSize].Number), steel.Items[3].Name);
            var (yield, squash) = SdRectBars.Hinge(d * b, fc, fy, D(bar, "Area"), layout.Count);
            SetDoubles(s[38].Items!, (5, yield), (6, squash), (11, squash / 2), (15, -halfWidth), (16, halfWidth));
        }
        sections.Add(copy);
        Changed();

        static double D(Value v, string field) => (v.Field(field) ?? throw new InvalidDataException($"A rebar size has no {field}.")).Double;
        static Value Int32(long n) => new() { Kind = Kind.Int32, Number = n };
        static int Sd(Value v, string field) => v.Items!.FindIndex(x => x.Name == field) is var i and >= 0 ? i : throw new InvalidDataException($"The section designer entry has no {field}.");
    }

    /// <summary>A section designer bar of a size of the rebar list (its 1-based place, area and diameter, as SWEEP held them).</summary>
    Value SdBar(Value size, long place)
    {
        var v = Blank("S_SDRebar", 2);
        var items = v.Items!;
        items[1].Number = place;
        items[2].Bytes = (byte[])size.Field("Area")!.Bytes.Clone();
        items[3].Bytes = (byte[])size.Field("Diameter")!.Bytes.Clone();
        return v;
    }
}
