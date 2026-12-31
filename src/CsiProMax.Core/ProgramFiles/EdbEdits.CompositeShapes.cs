using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// ETABS's own composite column sections in its file: Filled Steel Tube and Pipe, Concrete Encasement Rectangle and Circle (Ahmed 2026-12-31: every edit proven
/// before 0.5.0). Until then a save drew the same parts as a Section Designer section and the Run put the shape in. The record is read off nine sections ETABS 23.2 made
/// itself (SHAPES, CG-form and U07 of 2026-12-31):
/// - the shape's number, the sizes the form shows and the ones it does not (the same lengths in every one), the fill's or encasement's material;
/// - three outlines: the steel in two halves and the fill inside it, or the concrete in two pieces round the steel section and that section, which is named by its place;
/// - the reinforcement of a new concrete column, eight bars, which no form of ETABS shows for these;
/// - the values in the section's own material: areas and inertias by E, the torsion constant by G on a mesh of the whole (within 0.4% of ETABS's, 2.6% on one of the two pipes); the shear areas are within 1.4%, a pipe's within 3%.
/// ETABS's circles have 32 sides round a fill and 24 round an encased section.
/// </summary>
public sealed partial class EdbEdits
{
    public const int FilledTubeShape = 27, FilledPipeShape = 28, EncasedRectangleShape = 29, EncasedCircleShape = 30;
    const int FsFill = 86, FsEncasement = 87, OutlineOf = 8;

    /// <summary>The number the file gives a composite column's shape; 0 for another.</summary>
    public static int CompositeShape(string shape) => shape switch
    {
        "Filled Steel Tube" => FilledTubeShape, "Filled Steel Pipe" => FilledPipeShape, "Concrete Encasement Rectangle" => EncasedRectangleShape, "Concrete Encasement Circle" => EncasedCircleShape, _ => 0,
    };

    /// <summary>True when the file has a section whose record can be copied: one with an outline and concrete data, as every new model of ETABS has. // ETABS itself</summary>
    public static bool HoldsCompositeTemplate(ProgramModel model) => CompositeTemplate(model) is not null;

    static Value? CompositeTemplate(ProgramModel model) => (model.Section(PropertiesSection).Field("FrameSections")?.Items ?? [])
        .Where(s => Is(s, "FrameSection", 19) && s.Items![7] is { Class: "ConcreteProperties", Items.Count: > 22 } && s.Field("TimeDependent")?.Items is { Count: > 1 } && s.Field("Rebars")?.Items is { Count: > 0 }
            && s.Field("Polygons")?.Items is [{ Items: { Count: > 10 } } p, ..] && p.Field("Points")?.Items is { Count: > 0 } && p.Field("Curves")?.Items is { Count: > 0 })
        .OrderBy(s => s.Items![7].Items![3].Number == 1 ? 0 : 1).FirstOrDefault();

    /// <summary>Adds one. <paramref name="inner"/>: the fill's or the encasement's material; <paramref name="embedded"/>: the steel I section inside.</summary>
    public void AddCompositeColumn(string name, string shape, string material, double d, double b, double tf, double tw, double corner, string inner, string embedded, double lengthM)
    {
        var number = CompositeShape(shape);
        var (encased, round) = (number is EncasedRectangleShape or EncasedCircleShape, number is FilledPipeShape or EncasedCircleShape);
        if (round) b = d;
        if (number == FilledPipeShape) tf = 0.013 / lengthM; // the form's size before it, which the bars' places go by (T-FPIPE, RFP)
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        if (sections.Any(x => x.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        var template = CompositeTemplate(Model) ?? throw NoTemplate("a concrete section with its outline and bars");
        var materials = Model.Section(PropertiesSection).Field("Materials")!.Items!;
        var (own, other) = ((Value)materials[MaterialOf(material).Number - 1], materials[MaterialOf(inner).Number - 1]);
        long Place(Value m) => materials.IndexOf(m) + 1;
        if (number == 0 || !(d > 0 && b > 0) || !encased && !(tw > 0 && 2 * tw < b && (round || tf > 0 && 2 * tf < d))) throw Refused($"{shape} {name}, whose sizes do not make a section");

        (double X, double Y)[]? steel = null; int place = 0; Value of = other;
        if (encased)
        {
            place = sections.FindIndex(x => x.Field("Name")?.Text == embedded) + 1;
            if (place == 0) throw new InvalidDataException($"The model has no frame section {embedded}.");
            var i = sections[place - 1].Items!;
            if (i[FsShape].Number != 1) throw Refused($"{shape} {name} round {embedded}, which is not a steel I section");
            double id = i[FsT3].Double, wide = Math.Max(i[FsT2].Double, i[FsWidth].Double);
            if (!(id < d && wide < b)) throw Refused($"{shape} {name}, which {embedded} does not fit in");
            // ETABS refuses both of these in its own form (ER3 and ER1 of NPZ8, 2026-12-31).
            if (i[FsWidth].Double != i[FsT2].Double || i[18].Double != i[14].Double) throw Refused($"{shape} {name} round {embedded}: ETABS takes a doubly-symmetric section only");
            // With its fillets, where it has them (ENC500 round W10X49).
            if (SteelOutlines(i, lengthM) is not [{ } alone]) throw Refused($"{shape} {name} round {embedded}, whose outline is not known");
            steel = [.. alone.Select(p => (p.X + (b - wide) / 2, p.Y + (d - id) / 2))];
            of = materials[(int)i[FsMaterial].Number - 1];
        }
        var (drawn, parts) = CompositeOutlines(number, d, b, tf, tw, steel, corner, lengthM);
        // The materials of the three outlines and of the two parts.
        Value[] made = encased ? [other, other, of] : [own, own, other], worked = encased ? [other, of] : [own, other];

        var section = Fresh(template);
        NoSource(section);
        var s = section.Items!;
        SetText(s[0], name);
        SetMirrors(section, false, false);
        s[FsMaterial].Number = Place(own);
        s[FsShape].Number = number;
        for (var k = 14; k <= 52; k++) if (s[k].Kind == Kind.Double) SetDouble(s[k], 0);
        SetDoubles(s, (68, 0), (FsT3, d), (FsT2, b), (14, encased ? 0.15 / lengthM : tf), (15, encased ? 0.2 / lengthM : tw), (16, 0.2 / lengthM), (FsWidth, number == EncasedRectangleShape ? b : 0), (18, 0.15 / lengthM), (19, 0.02 / lengthM), (20, corner));
        s[FsSdIndex].Number = 0;
        s[62].Number = 1;
        s[FsFill].Number = encased ? 0 : Place(other);
        s[FsEncasement].Number = encased ? Place(other) : 0;

        double Modulus(Value m, int field) => m.Field("Temperatures")?.Items is [{ Items: { } t }, ..] && t[field].Items is { Count: > 0 } e && e[0].Double > 0 ? e[0].Double : throw Refused($"{shape} {name}, a material of which has no modulus");
        double Weight(Value m) => m.Field("WeightPerVolume")!.Double;
        var shapes = parts.Select((p, k) => SdShapes.Outlined(k.ToString(System.Globalization.CultureInfo.InvariantCulture), p)).ToList();
        Value Of(SdShapes.Shape x) => worked[ReferenceEquals(x, shapes[0]) ? 0 : 1];
        var v = SdShapes.Work(shapes, x => Modulus(Of(x), 1) / Modulus(own, 1));
        var weight = Weight(own) > 0 ? SdShapes.Work(shapes, x => Weight(Of(x)) / Weight(own)).Area : v.Area;
        var j = SdTorsion.Of([.. parts.Select((p, k) => (p, Modulus(worked[k], 2) / Modulus(own, 2)))]);
        SetDoubles(s, (27, b / 2 - v.X), (28, v.Y - d / 2), (33, v.Area), (34, weight), (35, j), (36, v.I33), (37, v.I22), (39, v.As2), (40, v.As3), (41, v.I33 / (d - v.Y)), (42, v.I33 / v.Y), (43, v.I22 / v.X), (44, v.I22 / (b - v.X)),
            (45, v.Z33), (46, v.Z22), (47, Math.Sqrt(v.I33 / v.Area)), (48, Math.Sqrt(v.I22 / v.Area)), (50, Math.Max(v.I33, v.I22)), (51, Math.Min(v.I33, v.I22)), (52, v.I33 >= v.I22 ? 90 : 0));

        var outline = template.Field("Polygons")!.Items![0];
        section.Field("Polygons")!.Items = [.. drawn.Select((p, k) =>
        {
            var record = OutlineRecord(outline, p, Place(made[k]));
            record.Items![OutlineOf].Number = encased && k == 2 ? place : 0;
            record.Items[9].Number = encased ? k == 2 ? 2 : 1 : 0;
            record.Items[10].Number = k == 2 ? 2 : 1;
            return record;
        })];
        s[FsPolygonCount].Number = drawn.Length;

        // A new column's eight bars; inside the steel's thickness in a filled section.
        NewColumnBars(section, template, round, lengthM, (cover, _) =>
        {
            double coverX = cover + (encased ? 0 : round ? tf : tw), coverY = cover + (encased ? 0 : tf);
            return round ? [.. Enumerable.Range(0, 8).Select(k => (d / 2 + (d / 2 - coverY) * Math.Cos(k * Math.PI / 4), d / 2 + (d / 2 - coverY) * Math.Sin(k * Math.PI / 4)))]
                : [(coverX, d - coverY), (b / 2, d - coverY), (b - coverX, d - coverY), (b - coverX, d / 2), (b - coverX, coverY), (b / 2, coverY), (coverX, coverY), (coverX, d / 2)];
        });
        if (steel is not null && section.Field("Rebars")!.Items!.Any(r => SdShapes.Inside(steel, (r.Items![1].Double, r.Items[2].Double)) || steel.Select((p, k) => Away(p, steel[(k + 1) % steel.Length], (r.Items![1].Double, r.Items[2].Double))).Min() < r.Items![4].Double / 2))
            throw Refused($"{shape} {name}: {embedded} lies on the column's own bars, 40 mm inside its faces, which ETABS does not take");
        // The notional size: the area over half the way round an encased section, the diameter's half for a circle, 1 for a filled one.
        SetDouble(section.Field("TimeDependent")!.Items![1], !encased ? 1 : round ? d / 2 : d * b / (d + b));
        section.Field("Color")!.Number = NewColour;
        sections.Add(section);
        if (corner > 0 && tf != tw) NoSaveShows($"the rounded corners of {shape} {name}, whose walls are not of one thickness");
        Changed();
    }

    public const int ConcreteBoxShape = 41, ConcretePipeShape = 42, ConcreteCrossShape = 43, SteelPlateShape = 50;

    /// <summary>The number the file gives a concrete box, pipe or cross or a steel plate, and the composite columns'; 0 for another.</summary>
    public static int OwnShape(string shape) => shape switch
    {
        "Concrete Box" => ConcreteBoxShape, "Concrete Pipe" => ConcretePipeShape, "Concrete Cross" => ConcreteCrossShape, "Steel Plate" => SteelPlateShape, _ => CompositeShape(shape),
    };

    /// <summary>
    /// Adds a concrete box, pipe or cross or a steel plate as ETABS 23.2 made its own in SHAPES (2026-12-31): the outline in one piece, or in two halves round a hole, the bars a new
    /// column of the shape has, and the values of the shape alone. A pipe has a true circle's area and inertia, its weight and principal ones its outline's.
    /// </summary>
    public void AddPlainShape(string name, string shape, string material, double d, double b, double tf, double tw, double lengthM)
    {
        var number = OwnShape(shape);
        var (plate, pipe, box) = (number == SteelPlateShape, number == ConcretePipeShape, number == ConcreteBoxShape);
        if (pipe) b = d;
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        if (sections.Any(x => x.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        var template = CompositeTemplate(Model) ?? throw NoTemplate("a concrete section with its outline and bars");
        var place = MaterialOf(material).Number;
        if (!(d > 0 && b > 0) || !plate && !(tw > 0) || !plate && !pipe && !(tf > 0) || pipe && 2 * tw >= d || box && (2 * tf >= d || 2 * tw >= b) || number == ConcreteCrossShape && (tf >= d || tw >= b)) throw Refused($"{shape} {name}, whose sizes do not make a section");
        var alone = (plate ? SdShapes.Plain(SdShapes.Kind.Rectangle, d, b) : pipe ? SdShapes.Outlined("", Circle(0, d / 2, 32, 180)) : SdShapes.Plain(box ? SdShapes.Kind.Box : SdShapes.Kind.Cross, d, b, tf, tw)) ?? throw Refused($"{shape} {name}, whose sizes do not make a section");

        double x1 = (b - tw) / 2, x2 = (b + tw) / 2, y1 = (d - tf) / 2, y2 = (d + tf) / 2;
        (double X, double Y)[][] drawn = plate ? [[(0, 0), (0, d), (b, d), (b, 0)]]
            : box || pipe ? CompositeOutlines(pipe ? FilledPipeShape : FilledTubeShape, d, b, tf, tw, null, 0, lengthM).Drawn[..2]
            : [[(x1, d), (x2, d), (x2, y2), (b, y2), (b, y1), (x2, y1), (x2, 0), (x1, 0), (x1, y1), (0, y1), (0, y2), (x1, y2)]];
        var section = Fresh(template);
        NoSource(section);
        var s = section.Items!;
        SetText(s[0], name);
        SetMirrors(section, false, false);
        s[FsMaterial].Number = place;
        s[FsShape].Number = number;
        for (var k = 14; k <= 52; k++) if (s[k].Kind == Kind.Double) SetDouble(s[k], 0);
        SetDoubles(s, (68, 0), (FsT3, d), (FsT2, b), (14, plate ? 0.15 / lengthM : pipe ? tw : tf), (15, plate ? 0.2 / lengthM : tw), (16, 0.2 / lengthM), (FsWidth, plate ? b : 0), (18, 0.15 / lengthM), (19, 0.02 / lengthM));
        s[FsSdIndex].Number = 0;
        s[62].Number = 1;
        s[FsFill].Number = s[FsEncasement].Number = 0;

        var v = SdShapes.Work(pipe ? [alone, SdShapes.Outlined("hole", Circle(0, d / 2 - tw, 32, 180))] : [alone], x => x.Material == "hole" ? 0 : 1);
        double area = v.Area, i33 = v.I33, i22 = v.I22, as2 = v.As2, as3 = v.As3, z33 = v.Z33, z22 = v.Z22, j = pipe ? PipeTorsion(d, tw) : plate ? RectangleTorsion(d, b) : SdShapes.Torsion([alone], _ => 1);
        if (pipe)
        {
            double inside = d - 2 * tw;
            area = Math.PI / 4 * (d * d - inside * inside);
            i33 = i22 = Math.PI / 64 * (Math.Pow(d, 4) - Math.Pow(inside, 4));
            as2 = as3 = PipeShearArea(d, tw, i33);
            z33 = z22 = (d * d * d - inside * inside * inside) / 6;
        }
        SetDoubles(s, (33, area), (34, v.Area), (35, j), (36, i33), (37, i22), (39, as2), (40, as3), (41, i33 / (d / 2)), (42, i33 / (d / 2)), (43, i22 / (b / 2)), (44, i22 / (b / 2)), (45, z33), (46, z22),
            (47, Math.Sqrt(i33 / area)), (48, Math.Sqrt(i22 / area)), (50, Math.Max(v.I33, v.I22)), (51, Math.Min(v.I33, v.I22)), (52, i33 >= i22 ? 90 : 0));
        var outline = template.Field("Polygons")!.Items![0];
        section.Field("Polygons")!.Items = [.. drawn.Select(p =>
        {
            var record = OutlineRecord(outline, p, place);
            record.Items![OutlineOf].Number = 0;
            record.Items[9].Number = plate ? 1 : 0;
            return record;
        })];
        s[FsPolygonCount].Number = drawn.Length;
        // Its bars, a new column's in each part of the section: along both faces of a box's walls and a pipe's, round each leg of a cross.
        NewColumnBars(section, template, pipe, lengthM, (cover, tie) =>
        {
            if (plate) return [];
            double r = d / 2, inner = r - tw + cover - tie;
            if (pipe) return [.. new[] { r - cover, inner }.SelectMany(at => Enumerable.Range(0, 8).Select(k => (r + at * Math.Cos(k * Math.PI / 4), r + at * Math.Sin(k * Math.PI / 4))))];
            double left = cover, right = b - cover, low = cover, high = d - cover;
            if (box)
            {
                double under = d - tf + cover, over = tf - cover, near = tw - cover, far = b - tw + cover, // the full cover from the inner face too
                     x = b / 2, y = d / 2;
                return [(left, high), (right, high), (right, under), (left, under), (left, low), (right, low), (right, over), (left, over), (left, high), (near, high), (near, low), (left, low), (far, high), (right, high), (right, low), (far, low),
                    (x, high), (x, under), (x, over), (x, low), (left, y), (near, y), (far, y), (right, y)];
            }
            return [(left, y2 - cover), (right, y2 - cover), (right, y1 + cover), (left, y1 + cover), (x1 + cover, high), (x2 - cover, high), (x2 - cover, low), (x1 + cover, low), (b / 2, y2 - cover), (b / 2, y1 + cover), (x1 + cover, d / 2), (x2 - cover, d / 2)];
        });
        // The notional size: the wall of a pipe, 1 for steel, else twice the area over the way round. A box's own is 13% under it in the one file with a box, by a rule not found.
        SetDouble(section.Field("TimeDependent")!.Items![1], plate ? 1 : pipe ? tw : area / (d + b));
        section.Field("Color")!.Number = NewColour;
        sections.Add(section);
        Changed();
    }

    // The reinforcement a new column has, and its bars where the shape has them, given the cover to a bar's middle and the tie's thickness.
    static void NewColumnBars(Value section, Value template, bool round, double lengthM, Func<double, double, (double X, double Y)[]> places)
    {
        var c = section.Items![7].Items!;
        foreach (var (k, n) in new[] { (3, 1), (10, round ? 2 : 1), (11, 1), (13, 8), (14, 3), (15, 3) }) c[k].Number = n;
        SetDouble(c[12], 0.04 / lengthM);
        double bar = c[20].Double, thick = Math.Sqrt(4 * bar / Math.PI), tie = Math.Sqrt(4 * c[22].Double / Math.PI);
        var at = places(c[12].Double + tie + thick / 2, tie);
        var sample = template.Field("Rebars")!.Items![0];
        section.Field("Rebars")!.Items = at.Length == 0 ? null : [.. at.Select(p =>
        {
            var record = sample.Clone();
            record.Items![0].Number = c[1].Number;
            SetDoubles(record.Items, (1, p.X), (2, p.Y), (3, bar), (4, thick));
            return record;
        })];
        section.Items[FsRebarCount].Number = at.Length;
    }

    /// <summary>The three outlines ETABS keeps of a composite column, from its lower left corner, and the two parts its values are worked out of, the second over the first.
    /// <paramref name="steel"/>: the outline of the section inside an encased one, clockwise from its top left.</summary>
    public static ((double X, double Y)[][] Drawn, (double X, double Y)[][] Parts) CompositeOutlines(int shape, double d, double b, double tf, double tw, (double X, double Y)[]? steel, double corner = 0, double lengthM = 0.001)
    {
        var round = shape is FilledPipeShape or EncasedCircleShape;
        (double X, double Y)[] box = [(0, d), (b, d), (b, 0), (0, 0)];
        var h = d / 2;
        if (steel is not null)
        {
            // The concrete goes round the steel and leaves a gap over it, which a piece of its own closes. A circle's gap ends at its point nearest to the
            // direction of the steel's top corner (60 degrees over 310 x 205, 75 over 500 x 200).
            var up = Math.Clamp((int)Math.Round(Math.Atan2(steel[1].Y - h, steel[1].X - b / 2) * 12 / Math.PI), 0, 5);
            (double X, double Y)[] back = [steel[0], .. Enumerable.Reverse(steel[1..])], ring = round ? Circle(h, h, 24, 15 * up)[..(2 * up + 13)] : [box[1], box[2], box[3], box[0]],
                over = round ? Circle(h, h, 24, 180 - 15 * up)[..(13 - 2 * up)] : [box[0], box[1]];
            return ([[.. back, .. ring], [steel[0], .. over, steel[1]], steel], [round ? Circle(h, h, 24, 180) : box, steel]);
        }
        if (round)
        {
            // Each circle has the sides of a steel pipe's of its size (FP3 of NPZ8: 32 and 28).
            int most = PipeSides(h * lengthM, lengthM), few = PipeSides((h - tw) * lengthM, lengthM);
            (double X, double Y)[] outside = Circle(h, h, most, 180), inside = Circle(h, h - tw, few, 180);
            return ([[.. outside[..(most / 2 + 1)], .. Enumerable.Reverse(inside[..(few / 2 + 1)])], [inside[0], .. Enumerable.Reverse(inside[(few / 2)..]), .. outside[(most / 2)..], outside[0]], inside], [outside, inside]);
        }
        // The four corners from the top left, clockwise, each a point or, rounded, a point every 15 degrees; those inside are rounder by the wall (FT3 of NPZ8).
        static (double X, double Y)[][] Corners(double left, double right, double low, double high, double r) => r <= 0 ? [[(left, high)], [(right, high)], [(right, low)], [(left, low)]]
            : [.. new[] { (X: left + r, Y: high - r, From: 180), (X: right - r, Y: high - r, From: 90), (X: right - r, Y: low + r, From: 0), (X: left + r, Y: low + r, From: 270) }
                .Select(c => Enumerable.Range(0, 7).Select(k => (c.From - 15 * k) * Math.PI / 180).Select(a => (c.X + r * Math.Cos(a), c.Y + r * Math.Sin(a))).ToArray())];
        (double X, double Y)[][] o = Corners(0, b, 0, d, corner), i = Corners(tw, b - tw, tf, d - tf, corner - Math.Max(tf, tw));
        return ([[(0, h), .. o[0], .. o[1], (b, h), (b - tw, h), .. Enumerable.Reverse(i[1]), .. Enumerable.Reverse(i[0]), (tw, h)],
            [(0, h), (tw, h), .. Enumerable.Reverse(i[3]), .. Enumerable.Reverse(i[2]), (b - tw, h), (b, h), .. o[2], .. o[3]], [.. i.SelectMany(p => p)]], [[.. o.SelectMany(p => p)], [.. i.SelectMany(p => p)]]);
    }

    // How far a point is from a side.
    static double Away((double X, double Y) a, (double X, double Y) b, (double X, double Y) p)
    {
        double x = b.X - a.X, y = b.Y - a.Y, at = Math.Clamp(((p.X - a.X) * x + (p.Y - a.Y) * y) / (x * x + y * y), 0, 1);
        return Math.Sqrt(Sq(p.X - a.X - at * x) + Sq(p.Y - a.Y - at * y));
    }

    // Clockwise from an angle, with that many sides.
    static (double X, double Y)[] Circle(double middle, double radius, int sides, double from) =>
        [.. Enumerable.Range(0, sides).Select(k => (from - 360.0 * k / sides) * Math.PI / 180).Select(a => (middle + radius * Math.Cos(a), middle + radius * Math.Sin(a)))];

    /// <summary>The places of other sections a section names: the steel inside an encased one, from its outlines; the I section of a cover plated one, and the two a castellated or cellular one is cut from (NPZ9, 2026-12-31).</summary>
    static IEnumerable<Value> EmbeddedPlaces(Value section) => section.Field("Shape")?.Number switch
    {
        EncasedRectangleShape or EncasedCircleShape => (section.Field("Polygons")?.Items ?? []).Where(p => p.Items is { Count: > OutlineOf } && p.Items[OutlineOf].Number > 0).Select(p => p.Items![OutlineOf]),
        CoverPlatedShape => (section.Field("BuiltUpItems")?.Items ?? []).Select(p => p.Field("Section")!).Where(v => v.Number > 0),
        CastellatedShape or CellularShape => (section.Field("Roots")?.Items ?? []).Where(v => v.Number > 0),
        _ => [],
    };

    /// <summary>The fill's, the encasement's and the cover plates' material of a section, by their places in the list.</summary>
    static IEnumerable<Value> InnerMaterials(Value section) => section.Field("Shape")?.Number switch
    {
        >= FilledTubeShape and <= EncasedCircleShape when section.Items is { Count: > FsEncasement } s => new[] { s[FsFill], s[FsEncasement] }.Where(v => v.Number > 0),
        CoverPlatedShape => (section.Field("BuiltUpItems")?.Items ?? []).Select(p => p.Field("Material")!).Where(v => v.Number > 0),
        _ => [],
    };

    /// <summary>The shapes ETABS 23.2 made in NPZ9 (2026-12-31) that are read as their own; one made here still goes in as a stand-in (FrameStandIns.cs).</summary>
    public const int JoistShape = 15, ColdFormedCShape = 17, ColdFormedZShape = 19, ColdFormedHatShape = 22, CoverPlatedShape = 23, PrecastIShape = 24, RestrainedBraceShape = 31, CastellatedShape = 60, CellularShape = 61;

    /// <summary>A section made from the record of another keeps none of its plates, root sections, joist or precast sizes.</summary>
    static void NoParts(Value section)
    {
        foreach (var list in new[] { "BuiltUpItems", "JoistSpans" })
            if (section.Field(list) is { Items: not null } parts) { parts.Items = null; section.Items![section.Items.IndexOf(parts) - 1].Number = 0; }
        foreach (var root in section.Field("Roots")?.Items ?? []) root.Number = 0;
    }
}
