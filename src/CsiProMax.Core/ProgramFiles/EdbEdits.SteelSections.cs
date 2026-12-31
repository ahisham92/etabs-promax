using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// New steel I and pipe frame sections (Ahmed 2026-12-06, the every-button test on his run copy: CPM-W, CPM-PIPE). The
/// run copy has no steel section, so the record is a copy of one of its frame sections given the steel shape's fields as
/// ETABS 23.2 saved CPM-W and CPM-PIPE (T02 of the big test): Shape 1 (I) or 7 (pipe), the sizes in fields 12-19, the
/// outline as ETABS draws it (EdbEdits.SteelOutlines.cs), and the properties:
/// area, inertia, section and plastic moduli, radii and the I's warping constant (field 68) in closed form, exact to
/// ETABS's own. The I's torsion constant is ETABS's mesh (IShapeTorsion), equal on all five I sizes of T02 and T04.
/// ETABS's own rules, found from the sections made in ETABS 23.2 (SWEEP2 and SWEEP3 of 2026-12-15 and 16, SWEEP5 to
/// SWEEP9 of 2026-12-22, about 800 sections in all):
/// - the shear areas of a steel I: OutlineShearArea;
/// - a pipe's torsion constant: the polar moment of the 24-sided polygon on each circle (PipeTorsion), and its shear
///   areas 3 I / (R^2 + R r + r^2) (PipeShearArea);
/// - a pipe's outline fields (34 the outline's area, 50 and 51 its principal inertias): the polygons ETABS draws, with one
///   side to every half inch of each circle, an even number from 24 to 32 (PipeSides; 22 on the smallest ones in metres).
///   Field 52, the angle of a round shape's principal axes, is only ETABS's own rounding, so 0 is written.
/// Written again since Ahmed 2026-12-22 ("it should be matched"); refused by name from 2026-12-14 until then. Sizes
/// outside what ETABS was seen to follow (SteelIUnknown, PipeUnknown) are written by the same rules and said to be not proven
/// (Ahmed 2026-12-23).
/// A section ETABS wrote is read and kept as before.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>Why a steel section is not proven, said first; the reason follows.</summary>
    public const string SteelSizeRefusal = "ETABS's own values are not known exactly for"; // ETABS itself

    /// <summary>Why a steel I of these sizes is not proven, or null: thinner than anything ETABS was seen to follow the
    /// rules on (a flange of 5 mm on 1000 mm is not; from 12 x 8 x 1 x 0.5 up they are, T3 of 2026-12-31), or a corner that stands on a slice line only by rounding.</summary>
    public static string? SteelIUnknown(double d, double b, double tf, double tw, double lengthM) =>
        !ByRule(lengthM) ? NotMadeInEtabs(lengthM, "I", d, b, tf, tw)
        : Math.Min(d, b) * lengthM < 0.00799 ? $"{SteelSizeRefusal} a steel I under 8 mm"
        : tf < 0.0075 * b ? $"{SteelSizeRefusal} a flange thinner than 1/133 of its width"
        : tw < Math.Max(d, b) / 500 ? $"{SteelSizeRefusal} a web thinner than 1/500 of the section"
        : (b - tw) / 2 < 0.0075 * b ? $"{SteelSizeRefusal} a web almost as wide as the flange"
        : OutlineRounding(IOutline(d, b, tf, tw, b, tf), 50) ? $"{SteelSizeRefusal} a corner on one of its slice lines ({N(d)} x {N(b)} x {N(tf)} x {N(tw)})"
        : null;

    /// <summary>Why a steel pipe of these sizes is not proven, or null: a circle whose number of sides is not known (between
    /// 38.15 and 38.2 mm in radius in a model in metres), or a model in neither millimetres nor metres.</summary>
    public static string? PipeUnknown(double d, double t, double lengthM)
    {
        static bool Between(double r) => r > SmallCircle.Below + 1e-9 && r < SmallCircle.From - 1e-9;
        return ByRule(lengthM) || (lengthM == 1 && !Between(d / 2) && !Between(d / 2 - t)) ? null
            : $"{SteelSizeRefusal} a pipe of this size in these units ({N(d)} x {N(t)})";
    }

    /// <summary>Adds a steel I (d, bf, tf, tw; its bottom flange the same, or <paramref name="bb"/> x <paramref name="tfb"/>) or pipe (d, t) of a steel material.</summary>
    /// <param name="lengthM">The model's length unit in metres: ETABS's number of sides on a pipe goes by its real size.</param>
    /// <param name="fillet">A steel I's fillet radius, one <see cref="FilletKnown"/> knows, or 0.</param>
    public void AddSteelSection(string name, string like, string material, bool pipe, double d, double b, double tf, double tw, double lengthM, double fillet = 0, double bb = 0, double tfb = 0)
    {
        if (bb <= 0) bb = b;
        if (tfb <= 0) tfb = tf;
        var unequal = !pipe && (bb != b || tfb != tf);
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        if (sections.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        var sibling = sections.FirstOrDefault(s => s.Field("Name")?.Text == like) ?? throw new InvalidDataException($"The model has no frame section {like}.");
        if (!Is(sibling, "FrameSection", 19)) throw Refused($"a section like {like}, which is not of the proven format");
        var materials = Model.Section(PropertiesSection).Field("Materials")!.Items!;
        var mi = materials.FindIndex(m => m.Field("Name")?.Text == material);
        if (mi < 0) throw new InvalidDataException($"The model has no material {material}.");
        if (materials[mi].Field("Type")!.Number != SteelType) throw Refused($"a steel section in {material}, which is not a steel");
        if (d <= 0 || tw <= 0 || (!pipe && (b <= 0 || tf <= 0 || tf + tfb >= d || tw >= b || tw >= bb)) || (pipe && 2 * tw >= d)) throw Refused($"a steel section of sizes {N(d)} {N(b)} {N(tf)} {N(tw)}");
        // A size outside what ETABS was seen to follow (SteelIUnknown, PipeUnknown) is written by the same rules since Ahmed
        // 2026-12-23; the save says "not proven" beside it.
        var section = Fresh(sibling);
        NoSource(section);
        var s = section.Items!;
        SetText(s[0], name);
        s[FrameSectionMaterial].Number = mi + 1;
        s[8].Number = pipe ? 7 : 1;
        for (var k = 12; k <= 32; k++) if (s[k].Kind == Kind.Double) SetDouble(s[k], 0);
        double area, area2, j, i33, i22, as2, as3, s33, s22, z33, z22, cw = 0, outline33 = 0, low33 = 0;
        if (pipe)
        {
            // T02 CPM-PIPE and the sweeps' pipes: 12, 13 the diameter, 15 the wall; 14, 16, 18 and 19 are the same lengths on
            // every pipe, 0.15, 0.2, 0.15 and 0.02 m.
            foreach (var (k, v) in new[] { (12, d), (13, d), (14, 0.15 / lengthM), (15, tw), (16, 0.2 / lengthM), (17, 0.0), (18, 0.15 / lengthM), (19, 0.02 / lengthM) }) SetDouble(s[k], v);
            double di = d - 2 * tw, r = d / 2, ri = di / 2;
            int sides = PipeSides(r * lengthM, lengthM), inner = PipeSides(ri * lengthM, lengthM);
            static double Turn(int n) => 2 * Math.PI / n;
            area = Math.PI / 4 * (d * d - di * di);
            area2 = sides / 2.0 * Math.Sin(Turn(sides)) * r * r - inner / 2.0 * Math.Sin(Turn(inner)) * ri * ri;
            outline33 = PolygonPolar(sides, r) / 2 - PolygonPolar(inner, ri) / 2;
            i33 = i22 = Math.PI / 64 * (Math.Pow(d, 4) - Math.Pow(di, 4));
            j = PipeTorsion(d, tw);
            as2 = as3 = PipeShearArea(d, tw, i33);
            s33 = s22 = i33 / (d / 2);
            z33 = z22 = (d * d * d - di * di * di) / 6;
        }
        else
        {
            // 12 depth, 13 and 17 the flange widths, 14 and 18 the flange thicknesses, 15 the web; 16 and 19 are 0.2 and 0.02 m on
            // every steel I ETABS made.
            foreach (var (k, v) in new[] { (12, d), (13, b), (14, tf), (15, tw), (16, 0.2 / lengthM), (17, bb), (18, tfb), (19, 0.02 / lengthM) }) SetDouble(s[k], v);
            var hw = d - 2 * tf;
            area = area2 = 2 * b * tf + hw * tw;
            i33 = (b * d * d * d - (b - tw) * hw * hw * hw) / 12;
            i22 = (2 * tf * b * b * b + hw * tw * tw * tw) / 12;
            j = IShapeTorsion(d, b, tf, tw);
            var outline = IOutline(d, b, tf, tw, b, tf);
            as2 = OutlineShearArea(outline, false, i33);
            as3 = OutlineShearArea(outline, true, i22);
            s33 = i33 / (d / 2); s22 = i22 / (b / 2);
            z33 = b * tf * (d - tf) + tw * hw * hw / 4;
            z22 = tf * b * b / 2 + hw * tw * tw / 4;
            cw = tf * b * b * b / 24 * (d - tf) * (d - tf);
            if (unequal)
            {
                // RI3 of NPZ8 (ETABS 23.2, 2026-12-31): 300 x 200/150 x 20/12 x 12. The three places are from the middle of the depth: the centroid, the plastic axis and the shear centre.
                hw = d - tf - tfb;
                double top = b * tf, web = hw * tw, bottom = bb * tfb, y = (top * (d - tf / 2) + web * (tfb + hw / 2) + bottom * tfb / 2) / (top + web + bottom);
                area = area2 = top + web + bottom;
                i33 = (b * tf * tf * tf + tw * hw * hw * hw + bb * tfb * tfb * tfb) / 12 + top * Sq(d - tf / 2 - y) + web * Sq(tfb + hw / 2 - y) + bottom * Sq(tfb / 2 - y);
                double i1 = tf * b * b * b / 12, i2 = tfb * bb * bb * bb / 12, apart = d - (tf + tfb) / 2;
                i22 = i1 + i2 + hw * tw * tw * tw / 12;
                var alone = SdShapes.Plain(SdShapes.Kind.SteelI, d, b, tf, tw, bb, tfb) ?? throw Refused($"a steel section of sizes {N(d)} {N(b)} {N(tf)} {N(tw)} {N(bb)} {N(tfb)}");
                j = SdShapes.Torsion([alone], _ => 1);
                outline = IOutline(d, b, tf, tw, bb, tfb);
                as2 = OutlineShearArea(outline, false, i33);
                as3 = OutlineShearArea(outline, true, i22);
                s33 = i33 / (d - y); low33 = i33 / y; s22 = i22 / (Math.Max(b, bb) / 2);
                var half = area / 2;
                var plastic = half <= bottom ? half / bb : half <= bottom + web ? tfb + (half - bottom) / tw : d - (area - half) / b;
                double Moment(double from, double to, double width) { double a = Math.Clamp(plastic, from, to); return width * (Sq(to - plastic) - Sq(a - plastic) + Sq(from - plastic) - Sq(a - plastic)) / 2; }
                z33 = Moment(0, tfb, bb) + Moment(tfb, d - tf, tw) + Moment(d - tf, d, b);
                z22 = (tf * b * b + tfb * bb * bb + hw * tw * tw) / 4;
                cw = apart * apart * i1 * i2 / (i1 + i2);
                SetDoubles(s, (28, y - d / 2), (30, plastic - d / 2), (32, d - tf / 2 - apart * i2 / (i1 + i2) - d / 2));
            }
        }
        var values = new (int, double)[]
        {
            (33, area), (34, area2), (35, j), (36, i33), (37, i22), (38, 0), (39, as2), (40, as3), (41, s33), (42, low33 > 0 ? low33 : s33), (43, s22), (44, s22),
            (45, z33), (46, z22), (47, Math.Sqrt(i33 / area)), (48, Math.Sqrt(i22 / area)), (50, pipe ? outline33 : Math.Max(i33, i22)), (51, pipe ? outline33 : Math.Min(i33, i22)),
            (52, pipe ? 0 : i33 >= i22 ? 90 : 0), (68, cw),
        };
        foreach (var (index, value) in values) if (s[index].Kind == Kind.Double) SetDouble(s[index], value);
        if (!pipe && !unequal && lengthM == 1) foreach (var (index, value) in MetreSize("I", d, b, tf, tw) ?? []) SetDouble(s[index], value);
        DrawSteelOutline(section, lengthM); // EdbEdits.SteelOutlines.cs
        if (section.Field("Rebars") is { } rebars) { rebars.Items = null; s[90].Number = 0; }
        section.Field("Color")!.Number = NewColour;
        sections.Add(section);
        Changed();
        if (!pipe && fillet > 0) SetSteelFillet(name, d, b, tf, tw, fillet, lengthM);
    }

    /// <summary>A size of a property file under a name of its own, from the file's own section of that size: ETABS keeps the size's
    /// name beside the section's and the property file it came from (Z32 of NPZ, ETABS 23.2, 2026-12-31: ZW from W14X90 of AISC15).</summary>
    public void AddLibrarySection(string name, string size, string material, string? library)
    {
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        if (sections.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        var sibling = sections.FirstOrDefault(s => Is(s, "FrameSection", 19) && s.Field("FileSection")?.Text == size) ?? throw NoTemplate($"a section of size {size}");
        var (place, _) = MaterialOf(material);
        var section = Fresh(sibling);
        SetText(section.Items![0], name);
        SetText(section.Items[2], size);
        section.Items[FrameSectionMaterial].Number = place;
        if (library is { Length: > 0 } && section.Field("LibraryFile") is { Text: { Length: > 0 } path } file)
        {
            var stem = Path.GetFileNameWithoutExtension(path.Replace('\\', '/'));
            if (!stem.Equals(library, StringComparison.OrdinalIgnoreCase))
            {
                SetText(file, path[..(path.LastIndexOf(stem, StringComparison.Ordinal))] + library + ".xml");
                if (library.Equals("AISC15", StringComparison.OrdinalIgnoreCase)) SetText(section.Field("Library")!, "AISC 15 Section Database");
                NotProvenInEtabs($"frame section {name}: {size} of {library} with the sizes the file's own {size} of {stem} has");
            }
        }
        sections.Add(section);
        Changed();
    }

    /// <summary>What a section made in the form does not have, taken off a copy: its name in a property file and that file (a
    /// copy of W14X90 was read back as W14X90), an auto select list's sizes, and a place in the section designer list. Every
    /// section made in ETABS 23.2 has them empty (SDALL's frame sections against its AISC14 ones and auto select lists).</summary>
    static void NoSource(Value section)
    {
        var f = section.Items!;
        foreach (var k in new[] { 1, 5, 10, 11 }) SetText(f[k], "");
        foreach (var k in new[] { 9, FsSdIndex, 58, 59 }) f[k].Number = 0;
        section.Field("AutoSelectList")!.Items = null;
        NoParts(section);
    }

    /// <summary>The 50-strip shear area (what OutlineShearArea is without its triangles) of a section made of bands across one axis (from, to, width; bands may overlap and
    /// their widths add): the axis cut into 50 equal strips, each strip's width its area over its height, Q the first moment
    /// about the centroid of the part beyond the strip's middle, As = I^2 / sum of Q^2 / width * height. A rectangle gives
    /// 5/6 A (1 - 1.4e-7), ETABS's own to the last digits (SWEEP SW, the run copy's beams); a steel I's As2 is ETABS's on
    /// PI01-PI30 (2e-15), its As3 within 1e-4 only.</summary>
    public static double StripShearArea(double inertia, (double From, double To, double Width)[] bands)
    {
        const int strips = 50;
        double low = bands.Min(b => b.From), high = bands.Max(b => b.To);
        var area = bands.Sum(b => b.Width * (b.To - b.From));
        var centroid = bands.Sum(b => b.Width * (b.To * b.To - b.From * b.From) / 2) / area;
        double Below(double s) => bands.Sum(b => b.Width * (Math.Clamp(s, b.From, b.To) - b.From));
        double Beyond(double s) => bands.Sum(b => s >= b.To ? 0 : b.Width * (Sq(b.To - centroid) - Sq(Math.Max(s, b.From) - centroid)) / 2);
        var h = (high - low) / strips;
        var energy = 0.0;
        for (var i = 0; i < strips; i++)
        {
            double from = low + i * h, to = i == strips - 1 ? high : from + h, q = Beyond(from + h / 2), width = (Below(to) - Below(from)) / h;
            if (width > 0) energy += q * q / width * h;
        }
        return inertia * inertia / energy;
    }

    /// <summary>ETABS 23.2's torsion constant of a pipe (diameter d, wall t): the polar moment of the 24-sided polygon on the
    /// outer circle less that on the inner one, n/12 sin(2 pi/n) (2 + cos(2 pi/n)) (R^4 - r^4) with n = 24, the same 2I x
    /// 0.97738717249403... on every pipe of SWEEP2 (PP01-PP20) and T02/T04, thin or thick, to rounding.</summary>
    public static double PipeTorsion(double d, double t)
    {
        double r = d / 2;
        return PolygonPolar(24, r) - PolygonPolar(24, r - t);
    }

    // The polar moment about its centre of the regular polygon of n sides with its corners on a circle.
    static double PolygonPolar(int n, double radius)
    {
        var a = 2 * Math.PI / n;
        return n / 12.0 * Math.Sin(a) * (2 + Math.Cos(a)) * Math.Pow(radius, 4);
    }

    /// <summary>The number of sides ETABS 23.2 draws a pipe's circle with (each circle on its own): two for every whole
    /// inch of its length, to the nearest, from 24 to 32. SWEEP8's pipes changed at radii of 50.54, 54.55, 58.65 and
    /// 62.7 mm (24, 26, 28, 30, 32 sides), and all 156 pipes made on 2026-12-22 follow it, whatever the units shown.</summary>
    public static int PipeSides(double radiusM, double lengthM = 0.001) =>
        lengthM == 1 && radiusM < SmallCircle.Below + 1e-9 ? 22 : Math.Clamp(2 * (int)Math.Floor(2 * Math.PI * radiusM / 0.0254 + 0.5), 24, 32);

    // In a model in metres a circle of 38.15 mm in radius or less has 22 sides and one of 38.2 mm or more follows the rule above
    // (SWEEP12 and SWEEP14 of 2026-12-22: 222 circles from 4 to 305 mm); in between ETABS was not seen.
    static readonly (double Below, double From) SmallCircle = (0.03815, 0.0382);

    /// <summary>ETABS 23.2's shear areas of a pipe (both the same): 3 I / (R^2 + R r + r^2), that is I times the wall over
    /// the first moment of the half ring, (2 t) I / (2/3 (R^3 - r^3)); A/2 for a thin wall. SWEEP2 PP01-PP20 and CPM-PIPE to
    /// rounding (A x 0.75 (1 + m^2) / (1 + m + m^2), m = r/R).</summary>
    public static double PipeShearArea(double d, double t, double inertia)
    {
        double r = d / 2, ri = r - t;
        return 3 * inertia / (r * r + r * ri + ri * ri);
    }

    /// <summary>The torsion constant of a steel I as ETABS 23.2 works it out: the warping function on a mesh of four-node
    /// rectangles, two by two Gauss points, the element size h = sqrt(A / 400) and each part (half flange outstand, web
    /// thickness, web height between flanges, flange thickness) cut into ceil(length / h). Equal to ETABS on CPM-W and
    /// CPM-I1 to I4 of the big test (T02, T04) to about 1e-10.</summary>
    public static double IShapeTorsion(double d, double b, double tf, double tw) =>
        MeshTorsion([0, (b - tw) / 2, (b + tw) / 2, b], [0, tf, d - tf, d], IOutline(d, b, tf, tw, b, tf), 2 * b * tf + (d - 2 * tf) * tw);

    /// <summary>ETABS's mesh for the torsion constant of a section made of rectangles (IShapeTorsion; the steel angle
    /// of V01 too): breaks across x and y between the parts, each part cut into ceil(length / h) with h = sqrt(A / 400).
    /// A cell is part of the section when its centre is in one of the triangles the outline is cut into (OutlineTriangles).
    /// Where a centre falls on the line between two triangles, the computer's rounding can put it in neither, and ETABS then
    /// leaves the cell out: J is up to 1.5% low on about 1 size in 100 (90 x 60 x 9 has all its cells, 45 x 60 x 9 not). The same
    /// arithmetic in the same order loses the same cells: all 568 angles in mm of SWEEP13 and SWEEP15 (2026-12-22).</summary>
    public static double MeshTorsion(double[] xBreaks, double[] yBreaks, (double X, double Y)[] clockwise, double area)
    {
        var h = Math.Sqrt(area / 400);
        var (xs, ys) = (MeshLines(xBreaks, h), MeshLines(yBreaks, h));
        var triangles = OutlineTriangles(clockwise);
        bool Inside(int i, int k) => InTriangles(triangles, xs[i], xs[i + 1], ys[k], ys[k + 1]);
        // The centroid of the cells (0 for a doubly symmetric section such as the I).
        double cellArea = 0, cx = 0, cy = 0;
        for (var i = 0; i < xs.Length - 1; i++)
            for (var k = 0; k < ys.Length - 1; k++)
                if (Inside(i, k))
                {
                    var a = (xs[i + 1] - xs[i]) * (ys[k + 1] - ys[k]);
                    cellArea += a; cx += a * (xs[i] + xs[i + 1]) / 2; cy += a * (ys[k] + ys[k + 1]) / 2;
                }
        (cx, cy) = (cx / cellArea, cy / cellArea);
        if (Math.Abs(cx) < 1e-12 * h && Math.Abs(cy) < 1e-12 * h) (cx, cy) = (0, 0);
        int nx = xs.Length, ny = ys.Length;
        var id = new int[nx, ny];
        for (var i = 0; i < nx; i++) for (var k = 0; k < ny; k++) id[i, k] = -1;
        var elements = new List<(int, int)>();
        var count = 0;
        for (var i = 0; i < nx - 1; i++)
            for (var k = 0; k < ny - 1; k++)
                if (Inside(i, k))
                {
                    elements.Add((i, k));
                    foreach (var (a, c) in new[] { (i, k), (i + 1, k), (i + 1, k + 1), (i, k + 1) }) if (id[a, c] < 0) id[a, c] = count++;
                }
        var stiffness = new Dictionary<int, double>[count];
        for (var i = 0; i < count; i++) stiffness[i] = [];
        var load = new double[count];
        double polar = 0, g = 1 / Math.Sqrt(3);
        foreach (var (i, k) in elements)
        {
            double hx = xs[i + 1] - xs[i], hy = ys[k + 1] - ys[k];
            int[] ids = [id[i, k], id[i + 1, k], id[i + 1, k + 1], id[i, k + 1]];
            foreach (var xi in new[] { -g, g })
                foreach (var eta in new[] { -g, g })
                {
                    double[] dx = [-(1 - eta) / 2 / hx, (1 - eta) / 2 / hx, (1 + eta) / 2 / hx, -(1 + eta) / 2 / hx];
                    double[] dy = [-(1 - xi) / 2 / hy, -(1 + xi) / 2 / hy, (1 + xi) / 2 / hy, (1 - xi) / 2 / hy];
                    double x = xs[i] + (1 + xi) / 2 * hx - cx, y = ys[k] + (1 + eta) / 2 * hy - cy, w = hx * hy / 4;
                    polar += (x * x + y * y) * w;
                    for (var p = 0; p < 4; p++)
                    {
                        load[ids[p]] += (dx[p] * y - dy[p] * x) * w;
                        for (var q = 0; q < 4; q++) stiffness[ids[p]][ids[q]] = stiffness[ids[p]].GetValueOrDefault(ids[q]) + (dx[p] * dx[q] + dy[p] * dy[q]) * w;
                    }
                }
        }
        // The warping function is free to within a constant: hold node 0 at zero and solve the rest by conjugate gradients.
        var rows = stiffness.Select(r => r.Where(kv => kv.Key != 0).Select(kv => (kv.Key, kv.Value)).ToArray()).ToArray();
        double[] Mul(double[] v) { var r = new double[count]; for (var i = 1; i < count; i++) { var sum = 0.0; foreach (var (c, val) in rows[i]) sum += val * v[c]; r[i] = sum; } return r; }
        var z = new double[count];
        var res = (double[])load.Clone(); res[0] = 0;
        var dir = (double[])res.Clone();
        var rr = res.Sum(v => v * v);
        for (var it = 0; it < 20 * count && rr > 1e-40; it++)
        {
            var kd = Mul(dir);
            var alpha = rr / dir.Zip(kd, (a, c) => a * c).Sum();
            for (var i = 0; i < count; i++) { z[i] += alpha * dir[i]; res[i] -= alpha * kd[i]; }
            var next = res.Sum(v => v * v);
            for (var i = 0; i < count; i++) dir[i] = res[i] + next / rr * dir[i];
            rr = next;
        }
        var work = 0.0;
        for (var i = 1; i < count; i++) work += z[i] * load[i];
        return polar - work;
    }

    // The mesh lines from the first break to the last: each part cut into ceil(length / h), the lines worked out in ETABS's order.
    static double[] MeshLines(double[] breaks, double h) => [breaks[0], .. breaks.Zip(breaks.Skip(1)).SelectMany(p =>
    {
        var parts = Math.Max(1, (int)Math.Ceiling((p.Second - p.First) / h));
        return Enumerable.Range(1, parts).Select(k => k == parts ? p.Second : p.First + (double)k / parts * (p.Second - p.First));
    })];

    // Whether the centre of a cell is in one of the triangles, by the cross product from each side's first corner. A centre on
    // the line between two triangles can come out in neither, as it does in ETABS: do not reorder this arithmetic.
    static bool InTriangles(List<(double X, double Y)[]> triangles, double x0, double x1, double y0, double y1)
    {
        var c = (X: (x0 + x1 + x1 + x0) / 4, Y: (y0 + y0 + y1 + y1) / 4);
        double Side((double X, double Y) a, (double X, double Y) b) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        return triangles.Any(t => Side(t[0], t[1]) <= 0 && Side(t[1], t[2]) <= 0 && Side(t[2], t[0]) <= 0);
    }
}
