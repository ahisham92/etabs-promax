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
        var wall = shape == "Composite Shear Wall"; // a tube too, its own number at the end (F23)
        var number = CompositeShape(wall ? "Filled Steel Tube" : shape);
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
        SetEmbedded(section, encased ? place : 0);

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
        if (wall) s[FsShape].Number = CompositeWallShape;
        sections.Add(section);
        if (corner > 0 && tf != tw) NoSaveShows($"the rounded corners of {shape} {name}, whose walls are not of one thickness");
        Changed();
    }

    public const int ConcreteBoxShape = 41, ConcretePipeShape = 42, ConcreteCrossShape = 43, SteelPlateShape = 50;

    /// <summary>The number the file gives a concrete box, pipe or cross or a steel plate, and the composite columns'; 0 for another.</summary>
    public static int OwnShape(string shape) => shape switch
    {
        "Concrete Box" => ConcreteBoxShape, "Concrete Pipe" => ConcretePipeShape, "Concrete Cross" => ConcreteCrossShape, "Steel Plate" => SteelPlateShape,
        "Steel Castellated" => CastellatedShape, "Steel Cellular" => CellularShape, "Precast I" => PrecastIShape,
        "Cold Formed C" => ColdFormedCShape, "Cold Formed Z" => ColdFormedZShape, "Cold Formed Hat" => ColdFormedHatShape, "BU I Cover Plate" => CoverPlatedShape, "Custom Steel Joist" => CustomJoistShape,
        "Composite Shear Wall" => CompositeWallShape, "Buckling Restrained Brace" => RestrainedBraceShape, "Standard Joist Section" => JoistShape, _ => CompositeShape(shape),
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

    // A section record with none of the copied one's own: no bars, no source, the reinforcement data a new section has.
    Value Blank(string name, int shape, long material, double lengthM)
    {
        var template = CompositeTemplate(Model) ?? throw NoTemplate("a concrete section with its outline and bars");
        var section = Fresh(template);
        NoSource(section);
        var s = section.Items!;
        SetText(s[0], name);
        SetMirrors(section, false, false);
        (s[FsMaterial].Number, s[FsShape].Number, s[FsSdIndex].Number, s[62].Number, s[FsFill].Number, s[FsEncasement].Number) = (material, shape, 0, 1, 0, 0);
        for (var k = 14; k <= 52; k++) if (s[k].Kind == Kind.Double) SetDouble(s[k], 0);
        SetDouble(s[68], 0);
        NewColumnBars(section, template, false, lengthM, (_, _) => []);
        SetDouble(section.Field("TimeDependent")!.Items![1], 1);
        section.Field("Color")!.Number = NewColour;
        return section;
    }

    /// <summary>A cover plate: its width, thickness and material.</summary>
    public sealed record Plate(double Width, double Thick, string Material);

    /// <summary>
    /// Adds a steel I section with a cover plate on its top, its bottom or both as ETABS 23.2 made its own in NPZ9 (CV1 to CV4, 2026-12-31): the I section and the plates by their places, an outline for each, and
    /// the values of all together, a plate of another material counted by its modulus. ETABS's table gave its own the model's first concrete; here it is the I section's material.
    /// </summary>
    public void AddCoverPlated(string name, string inside, Plate? top, Plate? bottom, double lengthM)
    {
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        if (sections.Any(x => x.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        var at = sections.FindIndex(x => x.Field("Name")?.Text == inside);
        if (at < 0) throw new InvalidDataException($"The model has no frame section {inside}.");
        var root = sections[at].Items!;
        if (root[FsShape].Number != 1 || SteelOutlines(root, lengthM) is not [{ } steel]) throw Refused($"cover plated section {name} of {inside}, which is not a steel I section");
        if (top is null && bottom is null || top is { } t0 && !(t0.Width > 0 && t0.Thick > 0) || bottom is { } b0 && !(b0.Width > 0 && b0.Thick > 0)) throw Refused($"cover plated section {name}, whose plates have no size");
        double own = Math.Max(root[FsT2].Double, root[FsWidth].Double), under = bottom?.Thick ?? 0, tall = root[FsT3].Double, d = tall + under + (top?.Thick ?? 0);
        double high = Math.Max(root[FsT2].Double, top?.Width ?? 0), low = Math.Max(root[FsWidth].Double, bottom?.Width ?? 0), wide = Math.Max(high, low), c = wide / 2;
        (double X, double Y)[] Rectangle(double width, double from, double to) => [(c - width / 2, to), (c + width / 2, to), (c + width / 2, from), (c - width / 2, from)];
        var place = root[FsMaterial].Number;
        double E(long material, string modulus = "E") => Model.Section(PropertiesSection).Items![0].Items![(int)material - 1].Field("Temperatures")!.Items![0].Field(modulus)!.Items![0].Double;
        var parts = new List<((double X, double Y)[] Outline, long Material, double Ratio)> { ([.. steel.Select(p => (p.X - own / 2 + c, p.Y + under))], place, 1) };
        void Add(Plate? plate, double from)
        {
            if (plate is null) return;
            var of = MaterialOf(plate.Material).Number;
            parts.Add((Rectangle(plate.Width, from, from + plate.Thick), of, of == place ? 1 : E(of) / E(place)));
        }
        Add(bottom, 0); Add(top, under + tall);
        var v = SdShapes.Work([.. parts.Select((p, k) => SdShapes.Outlined(k.ToString(System.Globalization.CultureInfo.InvariantCulture), p.Outline))], x => parts[int.Parse(x.Material, System.Globalization.CultureInfo.InvariantCulture)].Ratio);
        double plastic = PlasticAxis(y => parts.Sum(p => p.Ratio * AreaBelow(p.Outline, y)), v.Area, d, v.Y);
        (double X, double Y)[][] outlines = [.. parts.Select(p => p.Outline)];
        var section = Blank(name, CoverPlatedShape, place, lengthM);
        var s = section.Items!;
        // Each flange with its plate, about axis 2: the shear centre and the warping constant.
        static double Bent(double width, double thick) => width * width * width * thick / 12;
        double i1 = Bent(root[FsT2].Double, root[14].Double), p1 = top is null ? 0 : Bent(top.Width, top.Thick), i2 = Bent(root[FsWidth].Double, root[18].Double), p2 = bottom is null ? 0 : Bent(bottom.Width, bottom.Thick);
        double y1 = (i1 * (under + tall - root[14].Double / 2) + p1 * (d - (top?.Thick ?? 0) / 2)) / (i1 + p1), y2 = (i2 * (under + root[18].Double / 2) + p2 * under / 2) / (i2 + p2), apart = y1 - y2;
        (i1, i2) = (i1 + p1, i2 + p2);
        SetDoubles(s, (FsT3, d), (FsT2, high), (14, 0.15 / lengthM), (15, 0.2 / lengthM), (16, 0.2 / lengthM), (FsWidth, low), (18, 0.15 / lengthM), (19, 0.02 / lengthM), (28, v.Y - d / 2), (30, plastic - d / 2), (32, y2 + apart * i1 / (i1 + i2) - d / 2),
            (33, v.Area), (34, parts.Sum(p => AreaBelow(p.Outline, d) * (p.Material == place ? 1 : Weight(p.Material) / Weight(place)))), (35, SdTorsion.Of([.. parts.Select(p => (p.Outline, p.Material == place ? 1 : E(p.Material, "G") / E(place, "G")))])), (36, v.I33), (37, v.I22), (39, parts.Any(p => p.Ratio != 1) ? v.As2 : OutlineShearArea(outlines, false, v.I33)), (40, parts.Any(p => p.Ratio != 1) ? v.As3 : OutlineShearArea(outlines, true, v.I22)),
            (41, v.I33 / (d - v.Y)), (42, v.I33 / v.Y), (43, v.I22 / c), (44, v.I22 / c), (45, v.Z33), (46, v.Z22), (47, Math.Sqrt(v.I33 / v.Area)), (48, Math.Sqrt(v.I22 / v.Area)), (50, Math.Max(v.I33, v.I22)), (51, Math.Min(v.I33, v.I22)),
            (52, v.I33 >= v.I22 ? 90 : 0), (68, apart * apart * i1 * i2 / (i1 + i2)));
        DrawPieces(section, CompositeTemplate(Model)!.Field("Polygons")!.Items![0], [.. parts.Select(p => p.Outline)], place);
        for (var k = 0; k < parts.Count; k++)
        {
            var record = section.Field("Polygons")!.Items![k].Items!;
            (record[0].Number, record[10].Number) = (parts[k].Material, k == 0 ? 1 : parts.Count - k + 1);
        }
        List<Value> items = [BuiltUpItem(1, at + 1, null)];
        if (top is not null) items.Add(BuiltUpItem(2, 0, top));
        if (bottom is not null) items.Add(BuiltUpItem(3, 0, bottom));
        var list = section.Field("BuiltUpItems")!;
        list.Items = items;
        s[s.IndexOf(list) - 1].Number = items.Count;
        sections.Add(section);
        Changed();

        double Weight(long material) => Model.Section(PropertiesSection).Items![0].Items![(int)material - 1].Field("WeightPerVolume")!.Double;
        Value BuiltUpItem(int kind, int of, Plate? plate)
        {
            var item = Blank("BuiltUpItem", 1);
            (item.Field("Kind")!.Number, item.Field("Section")!.Number) = (kind, of);
            if (plate is null) return item;
            SetDouble(item.Field("Thickness")!, plate.Thick); SetDouble(item.Field("Width")!, plate.Width);
            item.Field("Material")!.Number = MaterialOf(plate.Material).Number;
            return item;
        }
    }

    const int FsJoistWeb = 85, TeeShape = 3, DoubleAngleShape = 5, DoubleChannelShape = 11, RodShape = 51;

    // The outlines as they are worked out: each clockwise, without the corners that stand on a straight side, as each angle has one.
    static (double X, double Y)[][] Clockwise((double X, double Y)[][] pieces)
    {
        static bool Turns((double X, double Y) u, (double X, double Y) x, (double X, double Y) w) =>
            Math.Abs((x.X - u.X) * (w.Y - x.Y) - (x.Y - u.Y) * (w.X - x.X)) > 1e-9 * Math.Pow(Math.Abs(w.X - u.X) + Math.Abs(w.Y - u.Y), 2);
        return [.. pieces.Select(p => p.Where((x, k) => Turns(p[(k + p.Length - 1) % p.Length], x, p[(k + 1) % p.Length])).ToArray())
            .Select(p => p.Select((x, k) => (p[(k + 1) % p.Length].X - x.X) * (p[(k + 1) % p.Length].Y + x.Y)).Sum() > 0 ? p : [p[0], .. Enumerable.Reverse(p[1..])])];
    }

    // The right one of two angles or channels.
    static (double X, double Y)[] RightOfPair(int shape, double d, double b, double tf, double tw, double gap)
    {
        var x = (b + gap) / 2;
        return shape == DoubleAngleShape ? [(x, 0), (x + tw, 0), (x + tw, d - tf), (b, d - tf), (b, d), (x, d), (x, d - tf)]
            : [(x, d), (b, d), (b, d - tf), (x + tw, d - tf), (x + tw, tf), (b, tf), (b, 0), (x, 0)];
    }

    /// <summary>
    /// Adds a steel tee, double angle, double channel or rod of the engineer's own sizes as ETABS 23.2 made its own (S-TEE, S-2ANG, S-2CH and S-ROD of SHAPES, 2026-12-31).
    /// <paramref name="b"/> is the width over all, <paramref name="gap"/> what stands between two angles or channels.
    /// </summary>
    public void AddSteelShape(string name, string shape, string material, double d, double b, double tf, double tw, double gap, double lengthM)
    {
        var number = shape switch { "Steel Tee" => TeeShape, "Steel Double Angle" => DoubleAngleShape, "Steel Double Channel" => DoubleChannelShape, "Steel Rod" => RodShape, _ => throw Refused($"a new {shape} section") };
        var (rod, channels) = (number == RodShape, number == DoubleChannelShape);
        if (rod) b = d;
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        if (sections.Any(x => x.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        double leg = number == TeeShape ? b : (b - gap) / 2, c = b / 2;
        if (!(d > 0) || !rod && !(b > 0 && tf > 0 && tw > 0 && gap >= 0 && (channels ? 2 * tf : tf) < d && tw < leg)) throw Refused($"{shape} {name}, whose sizes do not make a section");
        // The right one of two and then its mirror image; ETABS begins an angle at the foot of its back and a channel at the top of it.
        (double X, double Y)[] half = number switch
        {
            RodShape => [],
            TeeShape => [(0, d), (b, d), (b, d - tf), (c + tw / 2, d - tf), (c + tw / 2, 0), (c - tw / 2, 0), (c - tw / 2, d - tf), (0, d - tf)],
            _ => RightOfPair(number, d, b, tf, tw, gap),
        };
        (double X, double Y)[][] pieces = rod ? [[.. Enumerable.Range(0, 24).Select(k => (c - c * Math.Cos(k * Math.PI / 12), c + c * Math.Sin(k * Math.PI / 12)))]] : number == TeeShape ? [half] : [half, [.. half.Select(p => (b - p.X, p.Y))]];
        var outlines = Clockwise(pieces);
        var v = SdShapes.Work([.. outlines.Select((p, k) => SdShapes.Outlined(k.ToString(System.Globalization.CultureInfo.InvariantCulture), p))], _ => 1);
        double area = v.Area, i33 = v.I33, i22 = v.I22, z33 = v.Z33, z22 = v.Z22, as2, as3, j, plastic = d / 2, shear = 0, warping = 0;
        if (rod)
        {
            (area, i33, z33) = (Math.PI / 4 * d * d, Math.PI / 64 * Math.Pow(d, 4), d * d * d / 6);
            (i22, z22, as2, as3, j) = (i33, z33, 0.9 * area, 0.9 * area, 0.974742 * 2 * i33); // ETABS works a round bar's torsion out on its 24 sides
        }
        else
        {
            (as2, as3, j) = (Math.Min(v.Area, OutlineShearArea(outlines, false, v.I33)), OutlineShearArea(outlines, true, v.I22), SdTorsion.Of([.. outlines.Select(p => (p, 1.0))]));
            if (!channels) plastic = PlasticAxis(y => outlines.Sum(p => AreaBelow(p, y)), v.Area, d, v.Y);
            static double Cube(double x) => x * x * x;
            if (number == TeeShape)
            {
                double flange = tf * Cube(b) / 12, stem = (d - tf) * Cube(tw) / 12;
                shear = d / 2 - tf / 2 - d / 2 * stem / (flange + stem);
                warping = Cube(b * tf) / 144 + Cube((d - tf / 2) * tw) / 36;
            }
            else if (number == DoubleAngleShape)
            {
                shear = d / 2 - tf / 2 - d / 2 * (d * Cube(tw) / 12) / i22;
                warping = Cube(tw) * (Cube(leg - tw / 2) + Cube(d - tf / 2)) / 18;
            }
            else
            {
                // Each channel's own, moved by how far its shear centre stands from the middle as ETABS counts it: less the web's place, not over it.
                double w = leg - tw / 2, h = d - tf, all = 6 * w * tf + h * tw, off = 3 * w * w * tf / all - (gap + tw) / 2;
                warping = 2 * (tf * Cube(w) * h * h / 12 * (3 * w * tf + 2 * h * tw) / all + off * off * i33 / 2);
            }
        }
        var place = MaterialOf(material).Number;
        var section = Blank(name, number, place, lengthM);
        var s = section.Items!;
        SetDoubles(s, (FsT3, d), (FsT2, b), (14, rod ? 0.15 / lengthM : tf), (15, rod ? 0.2 / lengthM : tw), (16, rod || channels ? 0.2 / lengthM : tw), (FsWidth, 0), (18, rod || channels ? 0.15 / lengthM : tf), (19, number is TeeShape or RodShape ? 0.02 / lengthM : gap),
            (28, rod ? 0 : v.Y - d / 2), (30, plastic - d / 2), (32, shear), (33, area), (34, v.Area), (35, j), (36, i33), (37, i22), (39, as2), (40, as3), (41, i33 / (rod ? c : d - v.Y)), (42, i33 / (rod ? c : v.Y)), (43, i22 / c), (44, i22 / c), (45, z33), (46, z22),
            (47, Math.Sqrt(i33 / area)), (48, Math.Sqrt(i22 / area)), (50, Math.Max(v.I33, v.I22)), (51, Math.Min(v.I33, v.I22)), (52, v.I33 >= v.I22 ? 90 : 0), (68, warping));
        DrawPieces(section, CompositeTemplate(Model)!.Field("Polygons")!.Items![0], pieces, place);
        if (rod) section.Field("Polygons")!.Items![0].Items![9].Number = 1;
        sections.Add(section);
        Changed();
    }

    /// <summary>
    /// Adds a custom steel joist as ETABS 23.2 made its own in F22 (CJ1 and CJ2, 2026-12-31): two chords of a double angle or a double channel at its depth over all and a rod between them, each by its place. The values are
    /// those of all of them drawn together, but for the area and the weight, which are the mean of the two chords' own. ETABS's form gives it no material; it is the top chord's.
    /// </summary>
    public void AddCustomJoist(string name, string top, string bottom, string web, double depth, double panel, bool pratt, double lengthM)
    {
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        if (sections.Any(x => x.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        (int Place, List<Value> Items, (double X, double Y)[][] Drawn) Part(string of, int pieces, params int[] shapes)
        {
            var at = sections.FindIndex(x => x.Field("Name")?.Text == of);
            if (at < 0) throw new InvalidDataException($"The model has no frame section {of}.");
            (double X, double Y)[][] drawn = [.. (sections[at].Field("Polygons")?.Items ?? []).Select(p => (p.Field("Points")?.Items ?? []).Select(c => (c.Field("X")!.Double, c.Field("Y")!.Double)).ToArray())];
            if (!shapes.Contains((int)sections[at].Field("Shape")!.Number) || drawn.Length != pieces) throw Refused($"custom steel joist {name} of {of}, which is not a {(pieces == 1 ? "steel rod" : "double angle or double channel")}");
            return (at + 1, sections[at].Items!, drawn);
        }
        var (t, l, r) = (Part(top, 2, DoubleAngleShape, DoubleChannelShape), Part(bottom, 2, DoubleAngleShape, DoubleChannelShape), Part(web, 1, RodShape));
        double high = t.Items[FsT3].Double, low = l.Items[FsT3].Double, wide = Math.Max(t.Items[FsT2].Double, l.Items[FsT2].Double), c = wide / 2, rod = r.Items[FsT3].Double;
        if (!(depth > high + low) || !(panel > 0)) throw Refused($"custom steel joist {name}, whose depth is not over its two chords' or which has no panel length");
        // ETABS draws the lower chord in the upper one's shape, with its own sizes: two angles under two channels are two channels as deep as the angles, and the rod then
        // stands half way up to the upper chord (E-CJ2 of NPZ15, 2026-12-31).
        var channels = t.Items[FsShape].Number == DoubleChannelShape;
        IEnumerable<(double X, double Y)[]> LowerChord()
        {
            double b = l.Items[FsT2].Double;
            var right = RightOfPair(channels ? DoubleChannelShape : DoubleAngleShape, low, b, l.Items[14].Double, l.Items[15].Double, l.Items[19].Double);
            var left = right.Select(x => (X: b - x.X, x.Y)).ToArray();
            return (channels ? [right, left] : new[] { left, right }).Select(p => p.Select(x => (x.X - b / 2 + c, channels ? x.Y : low - x.Y)).ToArray());
        }
        (double X, double Y)[][] pieces =
        [
            .. Enumerable.Reverse(t.Drawn).Select(p => p.Select(x => (x.X - t.Items[FsT2].Double / 2 + c, x.Y + depth - high)).ToArray()),
            .. LowerChord(),
            [.. r.Drawn[0].Select(x => (x.X - rod / 2 + c, x.Y - rod / 2 + (channels ? depth - high : depth) / 2))],
        ];
        var outlines = Clockwise(pieces);
        var v = SdShapes.Work([.. outlines.Select((p, k) => SdShapes.Outlined(k.ToString(System.Globalization.CultureInfo.InvariantCulture), p))], _ => 1);
        var plastic = PlasticAxis(y => outlines.Sum(p => AreaBelow(p, y)), v.Area, depth, v.Y);
        var place = t.Items[FsMaterial].Number;
        var section = Blank(name, CustomJoistShape, place, lengthM);
        var s = section.Items!;
        SetDoubles(s, (FsT3, depth), (FsT2, t.Items[FsT2].Double), (14, t.Items[14].Double), (15, rod), (16, rod), (FsWidth, l.Items[FsT2].Double), (18, l.Items[14].Double), (19, 0.02 / lengthM), (28, v.Y - depth / 2), (30, plastic - depth / 2),
            (33, (t.Items[33].Double + l.Items[33].Double) / 2), (34, (t.Items[34].Double + l.Items[34].Double) / 2), (35, SdTorsion.Of([.. outlines.Select(p => (p, 1.0))])), (36, v.I33), (37, v.I22),
            (39, Math.Min(v.Area, OutlineShearArea(outlines, false, v.I33))), (40, OutlineShearArea(outlines, true, v.I22)), (41, v.I33 / (depth - v.Y)), (42, v.I33 / v.Y), (43, v.I22 / c), (44, v.I22 / c), (45, v.Z33), (46, v.Z22),
            (47, Math.Sqrt(v.I33 / v.Area)), (48, Math.Sqrt(v.I22 / v.Area)), (50, Math.Max(v.I33, v.I22)), (51, Math.Min(v.I33, v.I22)), (52, v.I33 >= v.I22 ? 90 : 0), (68, 0));
        (section.Field("Roots")!.Items![0].Number, section.Field("Roots")!.Items![1].Number, s[FsJoistWeb].Number) = (t.Place, l.Place, r.Place);
        var spans = section.Field("JoistSpans")!;
        spans.Items = [.. new[] { panel, pratt ? 2 : 1 }.Select(x => new Value { Kind = Kind.Double, Bytes = BitConverter.GetBytes(x) })];
        (s[s.IndexOf(spans) - 1].Number, s[62].Number) = (2, 0);
        DrawPieces(section, CompositeTemplate(Model)!.Field("Polygons")!.Items![0], pieces, place);
        for (var k = 0; k < pieces.Length; k++) (section.Field("Polygons")!.Items![k].Items![10].Number, section.Field("Polygons")!.Items![k].Items![9].Number) = (k + 1, k == 4 ? 1 : 0);
        sections.Add(section);
        Changed();
    }

    static void DrawPieces(Value section, Value outline, (double X, double Y)[][] pieces, long material)
    {
        section.Field("Polygons")!.Items = [.. pieces.Select((p, k) =>
        {
            var record = OutlineRecord(outline, p, material);
            (record.Items![OutlineOf].Number, record.Items[9].Number, record.Items[10].Number) = (0, 0, pieces.Length - k);
            return record;
        })];
        section.Items![FsPolygonCount].Number = pieces.Length;
    }

    /// <summary>
    /// Adds a castellated or a cellular section as ETABS 23.2 made its own in NPZ9 (CA1 to CA3, CE1 to CE3, 2026-12-31): two tees with the hole between them, the lower one first. Everything is worked out at
    /// the hole but the area and the weight, which are the mean of the two I sections it is cut from. The section moduli, inertias and As3 are ETABS's to ten figures, the torsion constant is within 0.3%; As2 is not
    /// over the area at the hole. ETABS's table gave its own the model's first concrete; here it is the upper I section's material.
    /// </summary>
    public void AddCutSection(string name, string shape, string top, string bottom, double spacing, double hole, double width, double lengthM)
    {
        var round = shape == "Steel Cellular";
        if (round) width = hole;
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        if (sections.Any(x => x.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        (int Place, List<Value> Items) Root(string of)
        {
            var at = sections.FindIndex(x => x.Field("Name")?.Text == of);
            if (at < 0) throw new InvalidDataException($"The model has no frame section {of}.");
            if (sections[at].Items![FsShape].Number != 1) throw Refused($"{shape} {name} of {of}, which is not a steel I section");
            return (at + 1, sections[at].Items!);
        }
        var (up, low) = (Root(top), Root(bottom));
        double U(int k) => up.Items[k].Double; double L(int k) => low.Items[k].Double;
        var rise = round ? Math.Sqrt(Math.Max(0, hole * hole - Sq(spacing - hole))) / 2 : hole / 2;
        double d = (U(FsT3) + L(FsT3)) / 2 + rise, b = U(FsT2), tf = U(14), tw = U(15), bb = L(FsWidth), tfb = L(18), twb = L(15), y1 = round ? (L(FsT3) + rise - hole) / 2 : (d - hole) / 2, y2 = y1 + hole, wide = Math.Max(b, bb), c = wide / 2;
        if (!(hole > 0 && spacing > 0 && (round || width > 0) && y1 > tfb && d - y2 > tf)) throw Refused($"{shape} {name}, whose holes leave no web at the flanges");
        // The halves of the two I sections as ETABS draws those, with their fillets (CA3 of W14X90): what lies under the lower one's middle and over the upper one's.
        (double X, double Y)[] Half(List<Value> root, bool over)
        {
            if (SteelOutlines(root, lengthM) is not [{ } whole]) throw Refused($"{shape} {name} of {root[0].Text}, whose outline is not known");
            double tall = root[FsT3].Double, own = Math.Max(root[FsT2].Double, root[FsWidth].Double) / 2;
            var turn = Array.FindIndex(whole, p => over != p.Y > tall / 2);
            return [.. whole.Skip(turn).Concat(whole.Take(turn)).SkipWhile(p => over != p.Y > tall / 2).TakeWhile(p => over == p.Y > tall / 2).Select(p => (p.X - own + c, over ? p.Y - tall + d : p.Y))];
        }
        (double X, double Y)[] under = Half(low.Items, false), above = Half(up.Items, true);
        var first = Array.FindIndex(above, p => p.Y > d - 1e-9 * d);
        (double X, double Y)[][] pieces = [[(c - twb / 2, y1), (c + twb / 2, y1), .. under], [.. above[first..], (c + tw / 2, y2), (c - tw / 2, y2), .. above[..first]]];
        var v = SdShapes.Work([.. pieces.Select((p, k) => SdShapes.Outlined(k.ToString(System.Globalization.CultureInfo.InvariantCulture), p))], _ => 1);
        double area = (U(33) + L(33)) / 2, i1 = tf * b * b * b / 12, i2 = tfb * bb * bb * bb / 12, apart = d - (tf + tfb) / 2, half = v.Area / 2, part = AreaBelow(pieces[0], d);
        double lo = 0, hi = d;
        for (var k = 0; k < 60; k++) if (pieces.Sum(p => AreaBelow(p, (lo + hi) / 2)) < half) lo = (lo + hi) / 2; else hi = (lo + hi) / 2;
        var plastic = Math.Abs(part - half) < 1e-9 * half ? d / 2 : (lo + hi) / 2;
        var section = Blank(name, OwnShape(shape), up.Items[FsMaterial].Number, lengthM);
        var s = section.Items!;
        SetDoubles(s, (FsT3, d), (FsT2, b), (14, tf), (15, (tw + twb) / 2), (16, twb), (FsWidth, bb), (18, tfb), (19, 0.02 / lengthM), (20, U(20)), (24, hole), (25, spacing), (26, width),
            (28, v.Y - d / 2), (30, plastic - d / 2), (32, d - tf / 2 - apart * i2 / (i1 + i2) - d / 2), (33, area), (34, (U(34) + L(34)) / 2), (35, SdTorsion.Of([.. pieces.Select(p => (p, 1.0))])), (36, v.I33), (37, v.I22),
            (39, Math.Min(v.Area, OutlineShearArea(pieces, false, v.I33))), (40, OutlineShearArea(pieces, true, v.I22)), (41, v.I33 / (d - v.Y)), (42, v.I33 / v.Y), (43, v.I22 / c), (44, v.I22 / c), (45, v.Z33), (46, v.Z22),
            (47, Math.Sqrt(v.I33 / v.Area)), (48, Math.Sqrt(v.I22 / v.Area)), (50, Math.Max(v.I33, v.I22)), (51, Math.Min(v.I33, v.I22)), (52, v.I33 >= v.I22 ? 90 : 0), (68, apart * apart * i1 * i2 / (i1 + i2)));
        (section.Field("Roots")!.Items![0].Number, section.Field("Roots")!.Items![1].Number) = (up.Place, low.Place);
        DrawPieces(section, CompositeTemplate(Model)!.Field("Polygons")!.Items![0], pieces, up.Items[FsMaterial].Number);
        sections.Add(section);
        Changed();
    }

    /// <summary>
    /// Adds a precast I as ETABS 23.2 made its own in NPZ9 (PI1 to PI3, 2026-12-31): <paramref name="sizes"/> B1 to B4 and D1 to D6. Its values are ETABS's to ten figures, the torsion constant within 1.1%.
    /// </summary>
    public void AddPrecastI(string name, string material, double[] sizes, double lengthM)
    {
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        if (sections.Any(x => x.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        if (sizes is not [var b1, var b2, var b3, var b4, var d, var d2, var d3, var d4, var d5, var d6] || !(b1 > 0 && b2 > 0 && b3 > 0 && d2 > 0 && d6 > 0 && sizes.All(x => x >= 0) && d > d2 + d3 + d4 + d5 + d6)) throw Refused($"Precast I {name}, whose sizes do not make a section");
        double wide = Math.Max(b1, b2), c = wide / 2;
        // Half its width from the top down; a slope of no size gives no corner of its own.
        var side = new List<(double W, double Y)>();
        foreach (var at in new[] { (b1, d), (b1, d - d2), (b3 + 2 * b4, d - d2 - d3), (b3, d - d2 - d3 - d4), (b3, d6 + d5), (b2, d6), (b2, 0) }) if (side.Count == 0 || side[^1] != at) side.Add(at);
        (double X, double Y)[] outline = [(c - b1 / 2, d), .. side.Select(p => (c + p.W / 2, p.Y)), .. Enumerable.Reverse(side).SkipLast(1).Select(p => (c - p.W / 2, p.Y))];
        var alone = SdShapes.Outlined("", outline);
        var v = SdShapes.Work([alone], _ => 1);
        var plastic = PlasticAxis(y => AreaBelow(outline, y), v.Area, d, v.Y);
        var place = MaterialOf(material).Number;
        var section = Blank(name, PrecastIShape, place, lengthM);
        var s = section.Items!;
        SetDoubles(s, (FsT3, d), (FsT2, b1), (14, 0.15 / lengthM), (15, 0.2 / lengthM), (16, 0.2 / lengthM), (FsWidth, b2), (18, 0.15 / lengthM), (19, 0.02 / lengthM), (28, v.Y - d / 2), (30, plastic - d / 2), (33, v.Area), (34, v.Area),
            (35, SdShapes.Torsion([alone], _ => 1)), (36, v.I33), (37, v.I22), (39, OutlineShearArea(outline, false, v.I33)), (40, OutlineShearArea(outline, true, v.I22)), (41, v.I33 / (d - v.Y)), (42, v.I33 / v.Y), (43, v.I22 / c), (44, v.I22 / c),
            (45, v.Z33), (46, v.Z22), (47, Math.Sqrt(v.I33 / v.Area)), (48, Math.Sqrt(v.I22 / v.Area)), (50, Math.Max(v.I33, v.I22)), (51, Math.Min(v.I33, v.I22)), (52, v.I33 >= v.I22 ? 90 : 0));
        var spans = section.Field("JoistSpans")!;
        spans.Items = [.. sizes.Select(x => new Value { Kind = Kind.Double, Bytes = BitConverter.GetBytes(x) })];
        s[s.IndexOf(spans) - 1].Number = sizes.Length;
        s[93].Number = 0;
        DrawPieces(section, CompositeTemplate(Model)!.Field("Polygons")!.Items![0], [outline], place);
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

    // The steel section inside an encased one once more, after the two Mirror ticks: the name ETABS's form and its .e2k show (CMP's own export of the Engine's
    // sections, 2026-12-31, had EMBEDDEDSECTION " " without it).
    const int FsMirrorsAndEmbedded = 83;

    static int EmbeddedNumber(Value section) => section.Items is { Count: > FsMirrorsAndEmbedded } s && s[FsMirrorsAndEmbedded].Bytes is { Length: 6 } b ? BitConverter.ToInt32(b, 2) : 0;

    static void SetEmbedded(Value section, int place)
    {
        var at = section.Items![FsMirrorsAndEmbedded];
        if (at.Bytes is not { Length: 6 } was) throw new InvalidDataException($"The record of section {section.Field("Name")?.Text} has no place for the steel section inside it.");
        at.Bytes = [was[0], was[1], .. BitConverter.GetBytes(place)];
    }

    /// <summary>The places of other sections a section names: the steel inside an encased one, from its outlines; the I section of a cover plated one, and the two a castellated or cellular one is cut from (NPZ9, 2026-12-31).</summary>
    static IEnumerable<Value> EmbeddedPlaces(Value section) => section.Field("Shape")?.Number switch
    {
        EncasedRectangleShape or EncasedCircleShape => (section.Field("Polygons")?.Items ?? []).Where(p => p.Items is { Count: > OutlineOf } && p.Items[OutlineOf].Number > 0).Select(p => p.Items![OutlineOf]),
        CoverPlatedShape => (section.Field("BuiltUpItems")?.Items ?? []).Select(p => p.Field("Section")!).Where(v => v.Number > 0),
        CastellatedShape or CellularShape => (section.Field("Roots")?.Items ?? []).Where(v => v.Number > 0),
        CustomJoistShape when section.Items is { Count: > FsJoistWeb } s => (section.Field("Roots")?.Items ?? []).Append(s[FsJoistWeb]).Where(v => v.Number > 0),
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
    public const int JoistShape = 15, ColdFormedCShape = 17, ColdFormedZShape = 19, ColdFormedHatShape = 22, CoverPlatedShape = 23, CustomJoistShape = 63, PrecastIShape = 24, RestrainedBraceShape = 31, CastellatedShape = 60, CellularShape = 61;

    /// <summary>A section made from the record of another keeps none of its plates, root sections, joist or precast sizes.</summary>
    static void NoParts(Value section)
    {
        foreach (var list in new[] { "BuiltUpItems", "JoistSpans" })
            if (section.Field(list) is { Items: not null } parts) { parts.Items = null; section.Items![section.Items.IndexOf(parts) - 1].Number = 0; }
        foreach (var root in section.Field("Roots")?.Items ?? []) root.Number = 0;
        if (EmbeddedNumber(section) != 0) SetEmbedded(section, 0);
    }
}
