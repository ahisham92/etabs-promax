using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A new section designer section of any of the shapes SdShapes reads, as many as there are (Ahmed 2026-12-23: no modelling item
/// closed as "can't do"). Each shape's record is as ETABS 23.2 or a real model holds that shape: E9 (2026-12-14: a concrete
/// rectangle, an arc, a steel I, a reference point, line and circle in one section), V03 and V03b (angle, pipe), SD2 (rectangle of
/// bars), CORE1 of a real model (polygon, bars). The shapes' own properties are left 0, as ETABS's own copies hold them (V03b, SD2);
/// the frame record's are worked out (SdShapes.Work). No save shows a section this writer made opened again, so the save says
/// "not proven" (docs/NOT-PROVEN.md).
/// </summary>
public sealed partial class EdbEdits
{
    /// <param name="like">A concrete rectangle of the file for a concrete section, a steel section for a steel one.</param>
    public void AddSdShapes(string name, string like, string materialName, IReadOnlyList<SdShapes.Shape> shapes, bool steel, bool design, double lengthM)
    {
        var properties = Model.Section(PropertiesSection);
        var sections = properties.Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        var materials = properties.Field("Materials")?.Items ?? throw NoTemplate("the material list");
        var rebars = properties.Field("Rebars")?.Items ?? [];
        int Material(string n) => materials.FindIndex(x => x.Field("Name")?.Text == n) is var i and >= 0 ? i + 1 : throw Refused($"{name} with a shape of {n}, which the file has no material of");
        Value Of(string n) => materials[Material(n) - 1];
        // Young's and shear modulus at the first temperature, weight, and the yield stress or f'c.
        double Modulus(string n, int field) => Of(n).Field("Temperatures")?.Items is [{ Items: { } t }, ..] && t[field].Items is { Count: > 0 } e && e[0].Double > 0 ? e[0].Double : throw Refused($"{name} with a shape of {n}, which has no modulus");
        double Strength(string n) => Of(n).Field("Type")!.Number switch
        {
            SteelMaterialType => Of(n).Field("Steel")!.Field("Fy")!.Double, ConcreteMaterialType => Of(n).Field("Concrete")!.Field("Fc")!.Double,
            RebarMaterialType => Of(n).Field("Rebar")!.Field("Fy")!.Double, _ => 0,
        } is > 0 and var s ? s : throw Refused($"{name} with a shape of {n}, which is no steel or concrete with a strength");
        (Value Size, int Place) Bar(string n) => rebars.FindIndex(x => x.Field("Name")?.Text == n) is var i and >= 0 ? (rebars[i], i + 1) : throw Refused($"{name} with bars {n}, a size the file does not have");

        var solids = shapes.Where(s => s.Solid).ToList();
        var values = SdShapes.Work(shapes, s => Modulus(s.Material, 1) / Modulus(materialName, 1), s => Strength(s.Material) / Strength(materialName));
        var weight = SdShapes.Work(shapes, s => Of(s.Material).Field("WeightPerVolume")!.Double is > 0 and var w && Of(materialName).Field("WeightPerVolume")!.Double is > 0 and var b ? w / b : 1).Area;
        var j = SdShapes.Torsion(shapes, s => Modulus(s.Material, 2) / Modulus(materialName, 2));
        double left = shapes.Min(s => s.Box.Left), right = shapes.Max(s => s.Box.Right), bottom = shapes.Min(s => s.Box.Bottom), top = shapes.Max(s => s.Box.Top);
        double depth = top - bottom, width = right - left, midX = (left + right) / 2, midY = (bottom + top) / 2;

        Value section, entry;
        if (steel)
        {
            if (sections.Any(x => x.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
            section = Fresh(sections.FirstOrDefault(x => x.Field("Name")?.Text == like) ?? throw new InvalidDataException($"The model has no frame section {like}."));
            if (!Is(section, "FrameSection", 19)) throw NoTemplate($"the frame section record of {like}");
            var list = properties.Field("SDSections") ?? throw NoTemplate("the section designer list");
            list.Items ??= [];
            SetText(section.Items![0], name);
            section.Items[FsMaterial].Number = Material(materialName);
            section.Items[FsShape].Number = SdShape;
            section.Items[62].Number = 0;
            section.Items[FsOutlines].Number = 1;
            entry = SdOneShape(name, Material(materialName), 1, "", new double[6], 0, 0, 0);
            list.Items.Add(entry);
            section.Items[FsSdIndex].Number = list.Items.Count;
            sections.Add(section);
        }
        else
        {
            // The concrete record of a section drawn as one rectangle of the same size (W11), then its own shapes in place of that one.
            AddSdConcreteRectangle(name, like, materialName, depth, width, design, lengthM);
            section = sections[^1];
            entry = properties.Field("SDSections")!.Items![^1];
        }

        var f = section.Items!;
        double Outside(Func<(double Left, double Right, double Bottom, double Top), double> side, bool most) => most ? solids.Max(s => side(s.Box)) : solids.Min(s => side(s.Box));
        double polarSquare = (values.I33 - values.I22) / 2, principal = Math.Sqrt(polarSquare * polarSquare + values.I23 * values.I23), mean = (values.I33 + values.I22) / 2;
        SetDoubles(f, (FsT3, depth), (FsT2, width), (FsWidth, width), (27, midX - values.X), (28, values.Y - midY), (29, 0), (30, 0), (33, values.Area), (34, weight), (35, j), (36, values.I33), (37, values.I22), (38, values.I23),
            (39, values.As2), (40, values.As3), (41, values.I33 / (Outside(b => b.Top, true) - values.Y)), (42, values.I33 / (values.Y - Outside(b => b.Bottom, false))),
            (43, values.I22 / (values.X - Outside(b => b.Left, false))), (44, values.I22 / (Outside(b => b.Right, true) - values.X)), (45, values.Z33), (46, values.Z22),
            (47, Math.Sqrt(values.I33 / values.Area)), (48, Math.Sqrt(values.I22 / values.Area)), (50, mean + principal), (51, mean - principal),
            // E9: 80.658 degrees for its I23 of -2.1e9.
            (52, Math.Atan2(-2 * values.I23, values.I22 - values.I33) * 90 / Math.PI));
        SdOutlines(section, solids, midX, midY);

        var s = entry.Items!;
        s[4].Number = shapes.Count;
        s[25] = Named(Blank("S_SDProperties", 3), s[25].Name);
        // The hinge's box about the origin, its tension and squash loads (E9: Fy x the steel, 0.85 f'c x the concrete).
        SetDoubles(s[38].Items!, (13, bottom), (14, top), (15, left), (16, right));
        double Plain(Func<SdShapes.Shape, bool> which) => solids.Where(which).Sum(x => SdShapes.Work([x], _ => 1).Area * Strength(x.Material));
        var pull = Plain(x => Of(x.Material).Field("Type")!.Number == SteelMaterialType);
        var squash = -(0.85 * Plain(x => Of(x.Material).Field("Type")!.Number == ConcreteMaterialType) + pull);
        if (!steel) SetDoubles(s[38].Items!, (5, pull), (6, squash), (11, squash / 2));
        s[5].Items = [.. shapes.Select((shape, i) => SdShapeRecord(shape, i + 1, name, Material, Bar))];
        Changed();
    }

    // The frame record's outlines, one for each shape with an area, about the middle of the section's box (E9).
    void SdOutlines(Value section, List<SdShapes.Shape> solids, double midX, double midY)
    {
        var f = section.Items!;
        f[FsRebarCount].Number = 0;
        section.Field("Rebars")!.Items = null;
        if (section.Field("Polygons")?.Items is not [{ } template, ..] || template.Field("Points")?.Items is not [{ } point, ..] || template.Field("Curves")?.Items is not [{ } curve, ..])
        {
            section.Field("Polygons")!.Items = null; f[FsPolygonCount].Number = 0;
            return;
        }
        section.Field("Polygons")!.Items = [.. solids.Select(shape =>
        {
            var at = shape.Outline.Select(p => (X: (double)(float)(p.X - midX), Y: (double)(float)(p.Y - midY))).ToArray();
            var polygon = template.Clone();
            polygon.Items![5].Number = at.Length;
            foreach (var k in new[] { 0, 9, 10 }) polygon.Items[k].Number = 0;
            SetText(polygon.Items[11], "~NothingString~");
            polygon.Field("Points")!.Items = [.. at.Select(p => { var v = point.Clone(); SetDoubles(v.Items!, (0, p.X), (1, p.Y)); return v; })];
            polygon.Field("Curves")!.Items = [.. at.Select((p, k) =>
            {
                var (v, q) = (curve.Clone(), at[(k + 1) % at.Length]);
                SetDoubles(v.Items![4].Items!, (0, p.X), (1, q.X));
                SetDoubles(v.Items[5].Items!, (0, p.Y), (1, q.Y));
                return v;
            })];
            return polygon;
        })];
        f[FsPolygonCount].Number = solids.Count;
    }

    Value SdShapeRecord(SdShapes.Shape shape, int number, string section, Func<string, int> material, Func<string, (Value Size, int Place)> bar)
    {
        const int gray = 6908265, red = 255;
        var concrete = shape.Kind is SdShapes.Kind.Rectangle or SdShapes.Kind.Polygon;
        var reference = shape.Kind is SdShapes.Kind.RefPoint or SdShapes.Kind.RefLine or SdShapes.Kind.RefCircle;
        double[] z = shape.Size, steel = shape.Kind switch
        {
            SdShapes.Kind.SteelI or SdShapes.Kind.Angle => [z[0], z[1], z[2], z[3], z[1], z[2]],
            SdShapes.Kind.Pipe => [z[0], z[0], z[1], z[1], 0, 0],
            SdShapes.Kind.Arc => [0, 0, 0, 0, 0, 0, 0, 0, z[1], z[0], z[2]],
            _ => new double[6],
        };
        var g = SdOneShape(section, -1, (int)shape.Kind, shape.Kind switch
        {
            SdShapes.Kind.Rectangle => "Rectangle", SdShapes.Kind.SteelI => "ISection", SdShapes.Kind.BarRectangle => "RectBar", SdShapes.Kind.Bar => "Bar", var k => k.ToString(),
        } + number, steel, 0, 0, 0).Items![5].Items![0];
        var o = g.Items!;
        g.Field("X")!.Bytes = DoubleValue(shape.X).Bytes;
        g.Field("Y")!.Bytes = DoubleValue(shape.Y).Bytes;
        g.Field("ZOrder")!.Number = number;
        o[4].Number = reference ? red : shape.Kind is SdShapes.Kind.Bar or SdShapes.Kind.BarRectangle ? 0 : gray;
        if (!reference)
        {
            var own = SdMaterial(material(shape.Material));
            if (concrete) own.Items![1].Number = gray;
            o[concrete ? 9 : 8].Items = [own];
        }
        var solid = o[22].Items!;
        var bars = o[21].Items!;
        switch (shape.Kind)
        {
            case SdShapes.Kind.Rectangle: SetDoubles(solid, (0, z[0]), (1, z[1])); break;
            case SdShapes.Kind.Arc: SetDoubles(o[23].Items!, (0, 2 * z[0]), (1, z[2]), (2, z[3])); break;
            case SdShapes.Kind.Polygon:
                var n = shape.Outline.Length;
                List<Value> Zeros() => [.. shape.Outline.Select(_ => DoubleValue(0))];
                List<Value> Whole(int v) => [.. shape.Outline.Select(_ => new Value { Kind = Kind.Int32, Number = v })];
                List<Value> NoBars() => [.. shape.Outline.Select(_ => { var b = Blank("S_SDRebar", 2); b.Items![1].Number = -1; return b; })];
                solid[10].Number = n;
                solid[11].Items = [.. shape.Outline.Select(p => DoubleValue(p.X))];
                solid[12].Items = [.. shape.Outline.Select(p => DoubleValue(p.Y))];
                (solid[13].Items, solid[17].Items, solid[20].Items) = (Zeros(), Zeros(), Zeros());
                (solid[18].Items, solid[19].Items) = (NoBars(), NoBars());
                (solid[21].Items, solid[22].Items) = (Whole(2), Whole(0));
                break;
            case SdShapes.Kind.Bar:
                var (size, place) = bar(shape.Bar);
                bars[2].Number = 1;
                (bars[3].Items, bars[4].Items, bars[6].Items) = ([DoubleValue(shape.X)], [DoubleValue(shape.Y)], [SdBar(size, place)]);
                var own = o[8].Items![0];
                own.Items![3] = Named(SdBar(size, place), own.Items[3].Name);
                break;
            case SdShapes.Kind.BarRectangle:
                // SD2: corners 1 to 4, then the four sides from the line's edge 4, 1, 2, 3 (as SdRectRebarLines reads them).
                Value One(string s) { var (v, at) = bar(s); return SdBar(v, at); }
                int[] edge = [3, 0, 1, 2];
                SetDoubles(bars, (0, z[0]), (1, z[1]));
                bars[6].Items = [.. shape.CornerBars.Select(One)];
                bars[7].Items = [.. edge.Select(e => One(shape.EdgeBars[e]))];
                bars[8].Items = [.. edge.Select((e, i) => DoubleValue((z[i % 2] - bar(shape.EdgeBars[e]).Size.Field("Diameter")!.Double) / (shape.EdgeCounts[e] + 1)))];
                bars[9].Items = [.. edge.Select(_ => new Value { Kind = Kind.Int32, Number = 2 })];
                bars[10].Items = [.. edge.Select(e => new Value { Kind = Kind.Int32, Number = shape.EdgeCounts[e] })];
                bars[11].Number = shape.EdgeCounts.Sum() + 4;
                bars[^1] = Named(One(shape.TieBar), bars[^1].Name);
                break;
            case SdShapes.Kind.RefLine:
                var r = o[24].Items!;
                SetDoubles(r, (0, z[3] - z[1]), (1, z[2] - z[0]));
                r[2].Number = 2;
                (r[3].Items, r[4].Items) = ([DoubleValue(z[0]), DoubleValue(z[2])], [DoubleValue(z[1]), DoubleValue(z[3])]);
                break;
            case SdShapes.Kind.RefCircle: SetDoubles(o[24].Items!, (0, z[0]), (1, z[0])); break;
        }
        return g;
    }
}
