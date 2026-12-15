using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Concrete Trapezoid frame sections, as ETABS 23.2's own form made them (I10 and K04's five, samples/defs-I and defs-K,
/// 2026-12-05). ETABS keeps the properties it worked out when the section was made and does not work them out again on
/// open or save (trap-recompute, PC 2026-12-05), so the writer gives them itself.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>Why the Engine does not write a new trapezoid: J (8e-5 off on K04, 4e-3 with a wider bottom) and As3 (up to
    /// 0.27%) are not ETABS's own, so EdbSave refuses it by name and does not call AddTrapezoidSection (Ahmed 2026-12-14
    /// 22:48 UTC: every gap accepted earlier as "not exact" must be identical). A trapezoid ETABS wrote is kept unchanged.</summary>
    public const string TrapezoidRefusal = "ETABS's torsion constant/shear area for a trapezoid are not known exactly"; // ETABS itself

    const int TrapezoidShape = 62;

    /// <summary>Trapezoids are refused until their J and As3 are the program's own (Ahmed 2026-12-14). Only
    /// tests turn it off, to measure the fit against the program's saves.</summary>
    public static bool TrapezoidRefused { get; set; } = true;

    /// <summary>
    /// Adds a concrete trapezoid (depth, top width, bottom width) as a copy of a concrete column rectangle with an outline
    /// and bars (COL400 in the samples): shape 62, the bottom width in field 17, field 62 at 0 and 93 at 1, the outline's four
    /// corners (bottom left, top left, top right, bottom right, from the bounding box's lower left), the bars as the form
    /// places them (corners on the faces' cover lines, the copy's bar counts along the top and the sides, evenly), and the
    /// properties: area, inertia, moduli and radii exact; the plastic neutral axis exact (ETABS's own sits up to 0.013 mm
    /// away, which moves Z33 in the 9th digit); shear areas as I² over 50 equal strips of Q at the strip's centre squared
    /// times its height over its mean width (matches all of K04 to the 15th digit, the definitions thread 2026-12-05).
    /// The torsion constant is NOT ETABS's: its mesh for a trapezoid is not known, so the warping function on a mapped
    /// mesh of about 470 four-node elements is used, within 8e-5 of ETABS on K04 (accepted 2026-12-05, withdrawn 2026-12-14: refused until exact).
    /// A wider bottom: everything matches K05 (W1-W6) but J (within 4e-3, W6 narrowest top worst) and As3 when the top is over half the bottom, where ETABS's value is
    /// up to 0.27% below the strip rule's (W1, W2, W3, W5, K04's T4; its rule is not known; written with the strip rule,
    /// 2026-12-05). A section stronger about axis 2
    /// is refused too, its principal angle being unseen.
    /// </summary>
    public void AddTrapezoidSection(string name, string like, double depth, double top, double bottom)
    {
        // Refused until the torsion constant and the wider-bottom As3 are the program's own (Ahmed 2026-12-14 22:48 UTC: "we
        // need everything to be identical"; the gap accepted 2026-12-05 is withdrawn).
        if (TrapezoidRefused) throw Refused($"trapezoid {name}, whose torsion constant (and As3 with a wider bottom) is not yet the program's own");
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        if (sections.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        var sibling = sections.FirstOrDefault(s => s.Field("Name")?.Text == like) ?? throw new InvalidDataException($"The model has no frame section {like}.");
        if (!Is(sibling, "FrameSection", 19) || sibling.Field("Shape")!.Number != 8 || sibling.Items![7].Class != "ConcreteProperties" || sibling.Items[7].Items![3].Number != 1
            || sibling.Field("Polygons")?.Items is not [{ } polygonTemplate] || polygonTemplate.Field("Points")?.Items is not { Count: 4 } || polygonTemplate.Field("Curves")?.Items is not { Count: 4 }
            || sibling.Field("Rebars")?.Items is not { Count: > 0 } barTemplates)
            throw Refused($"a trapezoid like {like}, which is not a concrete column rectangle with an outline and bars");
        if (depth <= 0 || top <= 0 || bottom <= 0) throw Refused($"a trapezoid {N(depth)} x {N(top)} x {N(bottom)}");

        double d = depth, b = top, bb = bottom, w = Math.Max(b, bb), slope = (b - bb) / d;
        var area = d * (b + bb) / 2;
        var yc = d * (bb + 2 * b) / (3 * (b + bb));
        var i33 = d * d * d * (b * b + 4 * b * bb + bb * bb) / (36 * (b + bb));
        var i22 = d * (b + bb) * (b * b + bb * bb) / 48;
        if (i22 > i33) throw Refused($"a trapezoid stronger about axis 2 (I22 {N(i22)} over I33 {N(i33)}); K04 showed only the other way");
        // Plastic neutral axis: half the area below it.
        var yp = slope == 0 ? d / 2 : (-bb + Math.Sqrt(bb * bb + slope * area)) / slope;
        double Below(double p) => bb * p + slope * p * p / 2;
        double Moment(double a, double c) => bb * (c * c - a * a) / 2 + slope * (c * c * c - a * a * a) / 3;
        var z33 = Moment(yp, d) - yp * (area - Below(yp)) - (Moment(0, yp) - yp * Below(yp));
        var z22 = d * (b * b + b * bb + bb * bb) / 12;
        var (as2, as3) = TrapezoidShearAreas(d, b, bb, i33, i22);

        var section = Fresh(sibling);
        var s = section.Items!;
        SetText(s[0], name);
        s[8].Number = TrapezoidShape;
        SetDouble(s[12], d);
        SetDouble(s[13], b);
        SetDouble(s[17], bb);
        s[62].Number = 0;
        s[93].Number = 1;
        foreach (var (index, value) in new (int, double)[]
        {
            (27, 0), (28, yc - d / 2), (29, 0), (30, yp - d / 2), (33, area), (34, area), (35, TrapezoidTorsion(d, b, bb)), (36, i33), (37, i22), (38, -0.0),
            (39, as2), (40, as3), (41, i33 / (d - yc)), (42, i33 / yc), (43, i22 / (w / 2)), (44, i22 / (w / 2)), (45, z33), (46, z22),
            (47, Math.Sqrt(i33 / area)), (48, Math.Sqrt(i22 / area)), (50, i33), (51, i22), (52, 90),
        })
            SetDouble(s[index], value);

        // The outline, from the bounding box's lower left: bottom left, top left, top right, bottom right.
        var polygon = section.Field("Polygons")!.Items![0];
        (double X, double Y)[] corners = [((w - bb) / 2, 0), ((w - b) / 2, d), ((w + b) / 2, d), ((w + bb) / 2, 0)];
        var points = polygon.Field("Points")!.Items!;
        var curves = polygon.Field("Curves")!.Items!;
        for (var k = 0; k < 4; k++)
        {
            SetDouble(points[k].Field("X")!, corners[k].X);
            SetDouble(points[k].Field("Y")!, corners[k].Y);
            var (p, q) = (corners[k], corners[(k + 1) % 4]);
            SetDouble(curves[k].Items![4].Items![0], p.X); SetDouble(curves[k].Items![4].Items![1], q.X);
            SetDouble(curves[k].Items![5].Items![0], p.Y); SetDouble(curves[k].Items![5].Items![1], q.Y);
        }

        // The bars: the copy's bar area, tie area, cover and counts along the top (field 14) and the sides (15). The cover
        // line is cover + tie + half a bar in from each face; on a sloping side the bar sits that far times the side's
        // cosine across from it (all K04 bars).
        var c = s[7].Items!;
        int alongTop = (int)c[14].Number, alongSide = (int)c[15].Number;
        if (alongTop < 2 || alongSide < 2) throw Refused($"bars of {like} ({alongTop} along the top, {alongSide} along the sides)");
        double Diameter(double a) => Math.Sqrt(4 * a / Math.PI);
        var barArea = c[20].Kind == Kind.Single ? (double)BitConverter.ToSingle(c[20].Bytes) : c[20].Double;
        var tieArea = c[22].Kind == Kind.Single ? (double)BitConverter.ToSingle(c[22].Bytes) : c[22].Double;
        var inset = c[12].Double + Diameter(tieArea) + Diameter(barArea) / 2;
        var cos = d / Math.Sqrt(d * d + (b - bb) * (b - bb) / 4);
        double Left(double y) => (w - bb) / 2 - (b - bb) / 2 * y / d + inset * cos;
        double Right(double y) => (w + bb) / 2 + (b - bb) / 2 * y / d - inset * cos;
        var (yTop, yBottom) = (d - inset, inset);
        var bars = new List<(double X, double Y)>();
        for (var k = 0; k < alongTop; k++) bars.Add((Left(yTop) + k * (Right(yTop) - Left(yTop)) / (alongTop - 1), yTop));
        for (var k = 1; k < alongSide - 1; k++) { var y = yTop - k * (yTop - yBottom) / (alongSide - 1); bars.Add((Right(y), y)); }
        for (var k = 0; k < alongTop; k++) bars.Add((Right(yBottom) - k * (Right(yBottom) - Left(yBottom)) / (alongTop - 1), yBottom));
        for (var k = 1; k < alongSide - 1; k++) { var y = yBottom + k * (yTop - yBottom) / (alongSide - 1); bars.Add((Left(y), y)); }
        var barRecord = barTemplates[0];
        section.Field("Rebars")!.Items = bars.Select(p =>
        {
            var bar = Fresh(barRecord);
            SetDouble(bar.Field("X")!, p.X);
            SetDouble(bar.Field("Y")!, p.Y);
            return bar;
        }).ToList();
        s[90].Number = bars.Count;
        sections.Add(section);
        Changed();
    }

    /// <summary>A trapezoid's shear areas as ETABS 23.2 works them (the definitions thread, 2026-12-05): I² over the sum,
    /// over 50 equal strips across the shear direction, of the first moment of the part beyond the strip's centre, squared,
    /// times the strip's height over its mean width.</summary>
    public static (double As2, double As3) TrapezoidShearAreas(double depth, double top, double bottom, double i33, double i22)
    {
        const int strips = 50;
        double d = depth, b = top, bb = bottom, slope = (b - bb) / d;
        var yc = d * (bb + 2 * b) / (3 * (b + bb));
        double Width(double y) => bb + slope * y;
        double F(double t) => bb * (t * t / 2 - yc * t) + slope * (t * t * t / 3 - yc * t * t / 2);
        var h2 = d / strips;
        var sum2 = 0.0;
        for (var k = 0; k < strips; k++)
        {
            var q = F(d) - F((k + 0.5) * h2);
            sum2 += q * q * h2 / ((Width(k * h2) + Width((k + 1) * h2)) / 2);
        }
        // Across the width: the height at x is the depth over the narrower face, less towards the wider face's ends.
        double w = Math.Max(b, bb), m = Math.Min(b, bb), k3 = d / ((w - m) / 2);
        double Height(double x) { x = Math.Abs(x); return x <= m / 2 ? d : d * (w / 2 - x) / ((w - m) / 2); }
        double G(double t)
        {
            t = Math.Abs(t);
            return t <= m / 2 ? d * t * t / 2 : d * (m / 2) * (m / 2) / 2 + k3 * (w / 2 * (t * t - m * m / 4) / 2 - (t * t * t - m * m * m / 8) / 3);
        }
        double StripArea(double x0, double x1)
        {
            var at = new List<double> { x0 };
            foreach (var p in new[] { -m / 2, m / 2 }) if (p > x0 && p < x1) at.Add(p);
            at.Add(x1);
            var a = 0.0;
            for (var k = 0; k + 1 < at.Count; k++) a += (at[k + 1] - at[k]) * (Height(at[k]) + Height(at[k + 1])) / 2;
            return a;
        }
        var h3 = w / strips;
        var sum3 = 0.0;
        for (var k = 0; k < strips; k++)
        {
            var x0 = -w / 2 + k * h3;
            var q = G(w / 2) - G(x0 + h3 / 2);
            sum3 += q * q * h3 / (StripArea(x0, x0 + h3) / h3);
        }
        return (i33 * i33 / sum2, i22 * i22 / sum3);
    }

    /// <summary>A trapezoid's torsion constant from the warping function on a mapped mesh of four-node elements, two by two
    /// Gauss points, about 470 of them. NOT ETABS's own mesh, which is not known: within 8e-5 of ETABS 23.2 on K04's five
    /// trapezoids; no general mesh rule tried came closer (mapped, triangles, clipped grids, 2026-12-05).</summary>
    public static double TrapezoidTorsion(double depth, double top, double bottom)
    {
        // Elements of about a 470th of the area, square-ish: across the mean width and along the depth (the best rule of
        // those tried on K04: within 8e-5 of ETABS on all five).
        double d = depth, mean = (top + bottom) / 2, size = Math.Sqrt(d * mean / 470);
        int nx = (int)Math.Ceiling(mean / size - 1e-9), ny = (int)Math.Ceiling(d / size - 1e-9);
        var yc = d * (bottom + 2 * top) / (3 * (top + bottom));
        int row = nx + 1, n = row * (ny + 1), band = row + 2;
        double X(int i, int j) { var width = bottom + (top - bottom) * j / ny; return -width / 2 + width * i / nx; }
        double Y(int j) => d * j / ny - yc;
        var k = new double[n, band];
        var load = new double[n];
        double polar = 0, g = 1 / Math.Sqrt(3);
        double[] gp = [-g, g];
        for (var j = 0; j < ny; j++)
            for (var i = 0; i < nx; i++)
            {
                int[] ids = [j * row + i, j * row + i + 1, (j + 1) * row + i + 1, (j + 1) * row + i];
                double[] xs = [X(i, j), X(i + 1, j), X(i + 1, j + 1), X(i, j + 1)], ys = [Y(j), Y(j), Y(j + 1), Y(j + 1)];
                foreach (var xi in gp)
                    foreach (var eta in gp)
                    {
                        double[] nn = [(1 - xi) * (1 - eta) / 4, (1 + xi) * (1 - eta) / 4, (1 + xi) * (1 + eta) / 4, (1 - xi) * (1 + eta) / 4];
                        double[] da = [-(1 - eta) / 4, (1 - eta) / 4, (1 + eta) / 4, -(1 + eta) / 4];
                        double[] db = [-(1 - xi) / 4, -(1 + xi) / 4, (1 + xi) / 4, (1 - xi) / 4];
                        double j11 = 0, j12 = 0, j21 = 0, j22 = 0, x = 0, y = 0;
                        for (var p = 0; p < 4; p++) { j11 += da[p] * xs[p]; j12 += da[p] * ys[p]; j21 += db[p] * xs[p]; j22 += db[p] * ys[p]; x += nn[p] * xs[p]; y += nn[p] * ys[p]; }
                        var det = j11 * j22 - j12 * j21;
                        var dx = new double[4]; var dy = new double[4];
                        for (var p = 0; p < 4; p++) { dx[p] = (j22 * da[p] - j12 * db[p]) / det; dy[p] = (-j21 * da[p] + j11 * db[p]) / det; }
                        polar += (x * x + y * y) * det;
                        for (var p = 0; p < 4; p++)
                        {
                            load[ids[p]] += (dx[p] * y - dy[p] * x) * det;
                            for (var q = 0; q < 4; q++)
                                if (ids[q] >= ids[p]) k[ids[p], ids[q] - ids[p]] += (dx[p] * dx[q] + dy[p] * dy[q]) * det;
                        }
                    }
            }
        k[0, 0] += 1e10;
        for (var i = 0; i < n; i++)
        {
            for (var m = Math.Max(0, i - band + 1); m < i; m++)
            {
                var lmi = k[m, i - m];
                for (var c = i; c < Math.Min(n, m + band); c++) k[i, c - i] -= lmi * k[m, c - m];
            }
            var dd = Math.Sqrt(k[i, 0]);
            k[i, 0] = dd;
            for (var c = i + 1; c < Math.Min(n, i + band); c++) k[i, c - i] /= dd;
        }
        var z = (double[])load.Clone();
        for (var i = 0; i < n; i++)
        {
            for (var m = Math.Max(0, i - band + 1); m < i; m++) z[i] -= k[m, i - m] * z[m];
            z[i] /= k[i, 0];
        }
        for (var i = n - 1; i >= 0; i--)
        {
            for (var c = i + 1; c < Math.Min(n, i + band); c++) z[i] -= k[i, c - i] * z[c];
            z[i] /= k[i, 0];
        }
        var work = 0.0;
        for (var i = 0; i < n; i++) work += z[i] * load[i];
        return polar - work;
    }
}
