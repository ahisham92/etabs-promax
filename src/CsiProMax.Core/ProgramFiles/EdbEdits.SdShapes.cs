using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A new section designer section of any of the shapes SdShapes reads, as many as there are (Ahmed 2026-12-23: no modelling item
/// closed as "can't do"). Each shape's record is as ETABS 23.2 holds that shape: E9 (2026-12-14: arc, reference shapes), V03 and
/// V03b (angle, pipe), SD2 (rectangle of bars by number), CORE1 of a real model (polygon) and SDALL (2026-12-23: every other shape,
/// one turned, bars of their own, the composite column and Other design types). ETABS opened nine sections this writes and saved
/// them unchanged (NP04, 2026-12-23). The shapes' own properties are left 0, as ETABS's own copies hold them (V03b, SD2); the frame
/// record's are worked out (SdShapes.Work). What no save showed is said as "not proven" (SdShapes.Seen, docs/NOT-PROVEN.md).
/// </summary>
public sealed partial class EdbEdits
{
    /// <param name="designType">The section designer's own number: 1 steel, 2 concrete, 7 other, 13 composite column (SDALL); 0 by <paramref name="steel"/>.</param>
    /// <param name="like">A concrete rectangle of the file for a concrete section, a steel section for a steel one.</param>
    public void AddSdShapes(string name, string like, string materialName, IReadOnlyList<SdShapes.Shape> shapes, bool steel, bool design, double lengthM, int designType = 0)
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
            // The copied section's fillet, shear centre and warping constant: 0 on every steel section of SDALL.
            SetDoubles(section.Items, (20, 0), (31, 0), (32, 0), (68, 0));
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
        double Outside(Func<(double X, double Y), double> side, bool most) => most ? solids.Max(s => s.Worked.Max(side)) : solids.Min(s => s.Worked.Min(side));
        double polarSquare = (values.I33 - values.I22) / 2, principal = Math.Sqrt(polarSquare * polarSquare + values.I23 * values.I23), mean = (values.I33 + values.I22) / 2;
        SetDoubles(f, (FsT3, depth), (FsT2, width), (FsWidth, width), (27, midX - values.X), (28, values.Y - midY), (29, 0), (30, 0), (33, values.Area), (34, weight), (35, j), (36, values.I33), (37, values.I22), (38, values.I23),
            (39, values.As2), (40, values.As3), (41, values.I33 / (Outside(p => p.Y, true) - values.Y)), (42, values.I33 / (values.Y - Outside(p => p.Y, false))),
            (43, values.I22 / (values.X - Outside(p => p.X, false))), (44, values.I22 / (Outside(p => p.X, true) - values.X)), (45, values.Z33), (46, values.Z22),
            (47, Math.Sqrt(values.I33 / values.Area)), (48, Math.Sqrt(values.I22 / values.Area)), (50, mean + principal), (51, mean - principal),
            // E9: 80.658 degrees for its I23 of -2.1e9.
            (52, Math.Atan2(-2 * values.I23, values.I22 - values.I33) * 90 / Math.PI));
        SdOutlines(section, solids, midX, midY);
        // The notional size for creep and shrinkage: the area over half the box's way round (all 25 sections of SDALL).
        if (section.Field("TimeDependent")?.Items is { Count: > 1 } time) SetDouble(time[1], values.Area / (depth + width));

        var s = entry.Items!;
        s[4].Number = shapes.Count;
        s[25] = Named(Blank("S_SDProperties", 3), s[25].Name);
        if (designType != 0) s[3].Number = designType;
        // The hinge's box about the origin, its x the other way round (S01 and S15 of SDALL).
        SetDoubles(s[38].Items!, (13, (float)bottom), (14, (float)top), (15, (float)-right), (16, (float)-left));
        // Its tension is Fy x the steel and the bars; its squash load that and 0.85 f'c x the concrete they leave (S24, S25).
        double pull = 0, squash = 0;
        foreach (var x in shapes.Where(x => x.Solid && Of(x.Material).Field("Type")!.Number == ConcreteMaterialType)) squash += 0.85 * Strength(x.Material) * SdShapes.OutlineArea(x);
        void Pull(double area, string of, (double X, double Y) at)
        {
            var under = solids.LastOrDefault(c => !c.Steel && Of(c.Material).Field("Type")!.Number == ConcreteMaterialType && SdShapes.Inside(c.Outline, at));
            pull += area * Strength(of);
            squash += area * (Strength(of) - (under is null ? 0 : 0.85 * Strength(under.Material)));
        }
        foreach (var x in shapes)
        {
            if (x.Solid && Of(x.Material).Field("Type")!.Number == SteelMaterialType) Pull(SdShapes.OutlineArea(x), x.Material, (x.X, x.Y));
            if (x.Bars.Length > 0) Pull(SdBarCounts(x, Bar).Area, x.BarMaterial.Length > 0 ? x.BarMaterial : x.Material, (x.X, x.Y));
        }
        SetDoubles(s[38].Items!, (5, pull), (6, -squash), (11, -squash / 2));
        s[5].Items = SdShapeRecords(shapes, name, Material, Bar);
        Changed();
    }

    // The shapes' records, each with its parts numbered through the section.
    List<Value> SdShapeRecords(IReadOnlyList<SdShapes.Shape> shapes, string name, Func<string, int> material, Func<string, (Value Size, int Place)> bar)
    {
        var part = 0;
        return [.. shapes.Select((shape, i) =>
        {
            var record = SdShapeRecord(shape, i + 1, name, material, bar);
            // A shape's parts, numbered through the section: itself, and the bars of its own (S04); two for each place of a tee's, an
            // L's, a box's and a cross's sides, and a wall's each bar and corner (SDBAR).
            var parts = !shape.Solid || shape.BarMaterial.Length == 0 || shape.Kind == SdShapes.Kind.ConcretePipe ? 1 : shape.Kind switch
            {
                SdShapes.Kind.Tee or SdShapes.Kind.Ell or SdShapes.Kind.Cross => 17, SdShapes.Kind.Box => 33,
                SdShapes.Kind.Wall => 5 + SdBarCounts(shape, bar).Sides.Sum(), _ => 2,
            };
            record.Field("NumParts")!.Number = parts;
            record.Field("Parts")!.Items = [.. Enumerable.Range(part + 1, parts).Select(n => new Value { Kind = Kind.Int32, Number = n })];
            part += parts;
            return record;
        })];
    }

    /// <summary>A pier section's design type in the section designer list. Its drawing is found there by its name: the two saves with one
    /// (CW2-pier-section-overwrites of 2026-12-31 and OW03) have both whole numbers of the pier record's fifth field, and its sixth, at 1, so
    /// they do not show which of them is the place.</summary>
    internal const int SdPier = 5;
    internal static int PierDrawing(Value pier, List<Value>? drawings) => (drawings?.FindIndex(d => d.Items is { Count: > 3 } s && s[3].Number == SdPier && d.Field("Name")?.Text == pier.Field("Name")?.Text) ?? -1) + 1;
    static void NamePierDrawing(Value pier, int place)
    {
        var p = pier.Items!;
        p[2].Number = 2; p[6].Number = 1;
        SetDouble(p[4], BitConverter.Int64BitsToDouble((long)place << 32 | 1));
    }

    /// <summary>
    /// The drawn shape of a general pier section (Define General Pier Sections > Section Designer...), from its SDSECTION lines, as ETABS 23.2
    /// keeps the two it saved: an entry of its own in the section designer list, about the drawing's own origin (not the section's middle), its
    /// base material, angle 0 and the box and middle of its shapes. ETABS works the section's values out itself, as for a frame's drawn section.
    /// </summary>
    public void SetPierShapes(string name, IReadOnlyList<List<string>> lines)
    {
        var properties = Model.Section(PropertiesSection);
        var pier = properties.Field("PierSections")?.Items?.Find(p => p.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no pier section {name}.");
        if (lines.Count == 0) throw Refused($"the drawn shape of pier section {name} taken away");
        var alone = lines.Where(l => CsiProMax.E2k.E2kText.Value(l, "SHAPETYPE") is not null && CsiProMax.E2k.E2kText.Value(l, "REBARMATERIAL") is null).Select(l => l[1]).ToHashSet(StringComparer.Ordinal);
        var shapes = SdShapes.Read(CsiProMax.Model.DesignChoices.PierShapes(lines), out var why) ?? throw Refused($"pier section {name} with {why}");
        var materials = properties.Field("Materials")?.Items ?? throw NoTemplate("the material list");
        var rebars = properties.Field("Rebars")?.Items ?? [];
        int Material(string n) => materials.FindIndex(x => x.Field("Name")?.Text == n) is var i and >= 0 ? i + 1 : throw Refused($"{name} with a shape of {n}, which the file has no material of");
        (Value Size, int Place) Bar(string n) => rebars.FindIndex(x => x.Field("Name")?.Text == n) is var i and >= 0 ? (rebars[i], i + 1) : throw Refused($"{name} with bars {n}, a size the file does not have");
        var (left, right) = ((float)shapes.Min(x => x.Box.Left), (float)shapes.Max(x => x.Box.Right));
        var (bottom, top) = ((float)shapes.Min(x => x.Box.Bottom), (float)shapes.Max(x => x.Box.Top));
        var entry = SdOneShape(name, pier.Items![3].Number, 1, "", new double[6], 0, 0, 0);
        var s = entry.Items!;
        s[3].Number = SdPier; s[4].Number = shapes.Count; s[10].Number = 1; s[12].Number = 0; s[13].Items = null; s[18].Number = 1; s[11].Number = 0;
        var middle = SdShapes.Work(shapes, _ => 1);
        SetDoubles(s, (6, 0), (14, 0.04), (15, 0.0025), (23, Math.Round(middle.X, 6)), (24, Math.Round(middle.Y, 6)));
        SetDoubles(s[38].Items!, (13, left), (14, right), (15, bottom), (16, top));
        s[5].Items = SdShapeRecords(shapes, name, Material, Bar);
        for (var i = 0; i < shapes.Count; i++)
            if (shapes[i] is { Kind: SdShapes.Kind.Polygon, Bars.Length: > 0 } && alone.Contains((i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture))) s[5].Items![i].Field("RebarMaterial")!.Items = [SdMaterial(-1)];
        var list = properties.Field("SDSections") ?? throw NoTemplate("the section designer list");
        list.Items ??= [];
        if (PierDrawing(pier, list.Items) is >= 1 and var at) list.Items[at - 1] = entry;
        else if (!list.Items.Exists(d => d.Items is { Count: > 3 } x && x[3].Number == SdPier))
        {
            // The first one goes first in the list, where both saves have it; the frame sections' drawings move one on.
            list.Items.Insert(0, entry);
            foreach (var f in properties.Field("FrameSections")?.Items ?? []) if (DrawingPlace(f) > 0) f.Items![FsSdIndex].Number++;
            NamePierDrawing(pier, 1);
        }
        else
        {
            list.Items.Add(entry);
            NamePierDrawing(pier, list.Items.Count);
            NoSaveShows($"a second pier section with a drawn shape ({name})");
        }
        NotProvenInEtabs($"the drawn shape of pier section {name}");
        Changed();
    }

    // The frame record's outlines, one for each shape with an area, about the middle of the section's box (E9).
    void SdOutlines(Value section, List<SdShapes.Shape> solids, double midX, double midY)
    {
        var f = section.Items!;
        f[FsRebarCount].Number = 0;
        section.Field("Rebars")!.Items = null;
        // A steel section has none to copy: any other's.
        if ((section.Field("Polygons")?.Items ?? Model.Section(PropertiesSection).Field("FrameSections")!.Items!.Select(x => x.Field("Polygons")?.Items).FirstOrDefault(x => x is { Count: > 0 })) is not [{ } template, ..] || template.Field("Points")?.Items is not [{ } point, ..] || template.Field("Curves")?.Items is not [{ } curve, ..])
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

    // The bars of each side of a shape between its corners, all ETABS counts, and their area. Its own bars by number are counted on a
    // rectangle by the corners alone, and a pipe's not at all (SDBAR); a bar shape's side is less a bar (SD2).
    static (int[] Sides, int All, double Area) SdBarCounts(SdShapes.Shape shape, Func<string, (Value Size, int Place)> bar)
    {
        double Size(string n, string field) => bar(n).Size.Field(field)!.Double;
        var own = shape.BarMaterial.Length > 0;
        var sides = shape.Counts.Length > 0 ? shape.Counts : own ? SdShapes.OwnCounts(shape, n => n.Length == 0 ? 0 : Size(n, "Diameter")) // no tie picked: a pier section (CW2, OW03)
            : [.. shape.Spacings.Select((at, i) => Math.Max(1, (int)Math.Floor((shape.Size[i % 2 == 0 ? 1 : 0] - Size(shape.Bars[i], "Diameter")) / at + 1e-9)))];
        if (shape.Kind == SdShapes.Kind.ConcretePipe) return (sides, sides[0], 0);
        var counted = own && shape.Counts.Length > 0 && shape.Kind != SdShapes.Kind.Circle ? new int[sides.Length] : sides;
        return (sides, counted.Sum() + shape.Corners.Count(c => c.Length > 0), counted.Select((n, i) => n == 0 ? 0 : n * Size(shape.Bars[i], "Area")).Sum() + shape.Corners.Where(c => c.Length > 0).Sum(c => Size(c, "Area")));
    }

    Value SdShapeRecord(SdShapes.Shape shape, int number, string section, Func<string, int> material, Func<string, (Value Size, int Place)> bar)
    {
        const int gray = 6908265, red = 255;
        var concrete = shape.Solid && !shape.Steel && shape.Kind != SdShapes.Kind.Arc;
        var reference = shape.Kind is SdShapes.Kind.RefPoint or SdShapes.Kind.RefLine or SdShapes.Kind.RefCircle;
        double[] z = shape.Size, steel = shape.Kind switch
        {
            SdShapes.Kind.SteelI or SdShapes.Kind.Angle or SdShapes.Kind.Tube => [z[0], z[1], z[2], z[3], z[1], z[2]],
            SdShapes.Kind.Channel or SdShapes.Kind.SteelTee => [z[0], z[1], z[2], z[3], 0, 0],
            SdShapes.Kind.Pipe => [z[0], z[0], z[1], z[1], 0, 0],
            SdShapes.Kind.Plate => [z[1], z[0], z[1], 0, 0, 0],
            SdShapes.Kind.Rod => [z[0], 0, 0, 0, 0, 0],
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
        // The turn is a double over two whole numbers (S02: 30 degrees).
        var turn = BitConverter.DoubleToInt64Bits(shape.Turn);
        (o[11].Number, o[12].Number) = ((int)turn, (int)(turn >> 32));
        // Only the L has it (S09).
        if (shape.Kind == SdShapes.Kind.Ell) o[3].Number = 16777216;
        o[4].Number = reference ? red : shape.Solid ? gray : 0;
        // None has no size (N04 of SDN, 2026-12-31).
        Value One(string n) { if (n.Length == 0) { var none = Blank("S_SDRebar", 2); none.Items![1].Number = -1; return none; } var (v, at) = bar(n); return SdBar(v, at); }
        static Value Whole(int n) => new() { Kind = Kind.Int32, Number = n };
        if (!reference)
        {
            var own = SdMaterial(material(shape.Material));
            if (concrete) own.Items![1].Number = gray;
            o[concrete ? 9 : 8].Items = [own];
            // The bars' material holds the bar's size too.
            if (shape.Bars.Length > 0 || shape.BarMaterial.Length > 0)
            {
                o[15].Number = 0;
                var bars1 = concrete ? SdMaterial(material(shape.BarMaterial)) : own;
                if (shape.Bars.Length > 0 && shape.Kind != SdShapes.Kind.ConcretePipe) bars1.Items![3] = Named(One(shape.Bars[concrete && shape.Kind == SdShapes.Kind.Rectangle ? 3 : 0]), bars1.Items[3].Name);
                o[8].Items = [bars1];
            }
        }
        var solid = o[22].Items!;
        var bars = o[21].Items!;
        // A rectangle's sides are held as the lines' edges 4, 3, 2, 1 and its corners as 1, 4, 3, 2; a wall's and a polygon's as they are (SDBAR).
        var back = shape.Kind is SdShapes.Kind.Rectangle or SdShapes.Kind.BarRectangle;
        int[] edge = back ? [3, 2, 1, 0] : [.. Enumerable.Range(0, shape.Bars.Length)], corner = back ? [0, 3, 2, 1] : [.. Enumerable.Range(0, shape.Corners.Length)];
        // A solid shape's own bars, one of each for every corner of its outline (SDALL).
        var places = shape.Kind switch
        {
            SdShapes.Kind.Rectangle or SdShapes.Kind.Wall => 4, SdShapes.Kind.Circle => 1, SdShapes.Kind.Tee or SdShapes.Kind.Ell or SdShapes.Kind.Cross => 8,
            SdShapes.Kind.Box => 16, SdShapes.Kind.ConcretePipe => 2, SdShapes.Kind.Polygon => shape.Outline.Length, _ => 0,
        };
        if (places > 0)
        {
            List<Value> Zeros() => [.. Enumerable.Range(0, places).Select(_ => DoubleValue(0))];
            List<Value> Wholes(int v) => [.. Enumerable.Range(0, places).Select(_ => Whole(v))];
            List<Value> NoBars() => [.. Enumerable.Range(0, places).Select(_ => NoBar(-1))];
            Value NoBar(int size) { var b = Blank("S_SDRebar", 2); b.Items![1].Number = size; return b; }
            (solid[17].Items, solid[20].Items) = (Zeros(), Zeros());
            (solid[18].Items, solid[19].Items) = (NoBars(), NoBars());
            (solid[21].Items, solid[22].Items) = (Wholes(shape.Kind == SdShapes.Kind.Polygon ? 2 : 0), Wholes(0));
            if (shape.Bars.Length > 0)
            {
                var (sides, all, _) = SdBarCounts(shape, bar);
                solid[17].Items = [.. edge.Select(e => DoubleValue(shape.Covers[e]))];
                if (shape.Corners.Length > 0) solid[18].Items = [.. corner.Select(c => shape.Corners[c].Length > 0 ? One(shape.Corners[c]) : NoBar(0))];
                solid[19].Items = [.. edge.Select(e => shape.Bars[e].Length > 0 ? One(shape.Bars[e]) : NoBar(-1))];
                if (shape.Spacings.Length > 0) (solid[20].Items, solid[21].Items) = ([.. edge.Select(e => DoubleValue(shape.Spacings[e]))], [.. edge.Select(e => Whole(shape.Bars[e].Length > 0 ? 1 : 2))]);
                else if (shape.Kind is not (SdShapes.Kind.Circle or SdShapes.Kind.ConcretePipe)) (solid[21].Items, solid[22].Items) = (Wholes(2), [.. edge.Select(e => Whole(sides[e]))]);
                solid[23].Number = shape.Kind == SdShapes.Kind.Wall ? 0 : all;
            }
        }
        if (concrete && shape.Tie.Length > 0) solid[26] = Named(One(shape.Tie), solid[26].Name);
        switch (shape.Kind)
        {
            case SdShapes.Kind.Rectangle or SdShapes.Kind.Wall: SetDoubles(solid, (0, z[0]), (1, z[1])); break;
            case SdShapes.Kind.Circle: SetDouble(solid[0], z[0]); break;
            case SdShapes.Kind.Tee or SdShapes.Kind.Ell or SdShapes.Kind.Box or SdShapes.Kind.Cross: SetDoubles(solid, (0, z[0]), (1, z[1]), (2, z[2]), (3, z[3])); break;
            case SdShapes.Kind.ConcretePipe: SetDoubles(solid, (0, z[0]), (2, z[1]), (3, z[1])); break;
            case SdShapes.Kind.Arc: SetDoubles(o[23].Items!, (0, 2 * z[0]), (1, z[2]), (2, z[3])); break;
            case SdShapes.Kind.Sector: SetDoubles(o[23].Items!, (0, 2 * z[0]), (1, z[1]), (2, z[2])); break;
            case SdShapes.Kind.Polygon:
                solid[10].Number = shape.Outline.Length;
                solid[11].Items = [.. shape.Outline.Select(p => DoubleValue(p.X))];
                solid[12].Items = [.. shape.Outline.Select(p => DoubleValue(p.Y))];
                solid[13].Items = [.. shape.Outline.Select(_ => DoubleValue(0))];
                break;
            case SdShapes.Kind.Bar:
                bars[2].Number = 1;
                (bars[3].Items, bars[4].Items, bars[6].Items) = ([DoubleValue(shape.X)], [DoubleValue(shape.Y)], [One(shape.Bars[0])]);
                break;
            case SdShapes.Kind.BarLine or SdShapes.Kind.BarArc:
                if (shape.Kind == SdShapes.Kind.BarLine)
                {
                    SetDoubles(bars, (0, z[3] - z[1]), (1, z[2] - z[0]));
                    bars[2].Number = 2;
                    (bars[3].Items, bars[4].Items) = ([DoubleValue(z[0]), DoubleValue(z[2])], [DoubleValue(z[1]), DoubleValue(z[3])]);
                }
                else SetDoubles(o[23].Items!, (0, 2 * z[0]), (1, z[1]), (2, z[2]));
                // 1 with no bars at the ends (S25).
                bars[5].Number = shape.EndBars ? 0 : 1;
                (bars[7].Items, bars[8].Items, bars[9].Items) = ([One(shape.Bars[0])], [DoubleValue(shape.Spacings[0])], [Whole(1)]);
                bars[11].Number = shape.Counts[0];
                break;
            case SdShapes.Kind.BarRectangle:
                // SD2 by number, S25 by spacing: corners 1 to 4, then the four sides.
                var (between, total, _) = SdBarCounts(shape, bar);
                SetDoubles(bars, (0, z[0]), (1, z[1]));
                bars[6].Items = [.. corner.Select(c => One(shape.Corners[c]))];
                bars[7].Items = [.. edge.Select(e => One(shape.Bars[e]))];
                bars[8].Items = [.. edge.Select((e, i) => DoubleValue(shape.Spacings.Length > 0 ? shape.Spacings[e] : (z[i % 2] - bar(shape.Bars[e]).Size.Field("Diameter")!.Double) / (between[e] + 1)))];
                bars[9].Items = [.. edge.Select(_ => Whole(shape.Spacings.Length > 0 ? 1 : 2))];
                bars[10].Items = [.. edge.Select(e => Whole(between[e]))];
                bars[11].Number = total;
                bars[^1] = Named(One(shape.Tie), bars[^1].Name);
                break;
            case SdShapes.Kind.BarCircle:
                SetDoubles(bars, (0, z[0]), (1, z[0]));
                bars[7].Items = [One(shape.Bars[0])];
                bars[11].Number = solid[23].Number = shape.Counts[0];
                bars[^1] = Named(One(shape.Tie), bars[^1].Name);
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
