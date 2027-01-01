using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Concrete Trapezoid frame sections, as ETABS 23.2's own form made them (I10 and K04's five, samples/defs-I and defs-K,
/// 2026-12-05). ETABS keeps the properties it worked out when the section was made and does not work them out again on
/// open or save (trap-recompute, PC 2026-12-05), so the writer gives them itself.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>
    /// Why a trapezoid of these sizes is not proven, or null. Written again since Ahmed 2026-12-22 ("it should be
    /// matched"), when the last rules were found from 123 trapezoids made in ETABS 23.2 (SWEEP5 to SWEEP8): the plastic axis
    /// (PlasticAxis), As3 with a wider bottom (OutlineShearArea) and how a cut corner of the torsion mesh is split. Refused
    /// by name from 2026-12-14 until then. Still not known: a side so upright that ETABS's torsion mesh joins points
    /// (its slope under 0.72 of an element, or two points of the mesh within 2% of one), and a wide side over 10 times the other. 45 more of 2026-12-31 (T3): a bottom up to 5.2 times
    /// the top, a top up to 10 times the bottom and sections stronger about axis 2 are ETABS's own; close to a rectangle only the torsion constant is not (up to 0.43%).
    /// </summary>
    public static string? TrapezoidUnknown(double depth, double top, double bottom, double lengthM)
    {
        const string words = SteelSizeRefusal;
        if (!ByRule(lengthM)) return NotMadeInEtabs(lengthM, "T", depth, top, bottom);
        if (TrapezoidInMm(depth, top, bottom) is not null) return null;
        double slope = Math.Abs(top - bottom) / 2, wide = Math.Max(top, bottom), element = Math.Sqrt(depth * (top + bottom) / 800);
        if (slope < 0.72 * element || slope < 0.0101 * wide) return $"{words} a trapezoid this close to a rectangle";
        if (OutlineRounding(TrapezoidOutline(depth, top, bottom))) return $"{words} a corner on one of its slice lines ({N(depth)} x {N(top)} x {N(bottom)})";
        if (wide > 10 * Math.Min(top, bottom)) return $"{words} a side over 10 times the other";
        TrapezoidTorsion(depth, top, bottom, out _, out var closest);
        return closest < 0.02 ? $"{words} these sizes (the torsion constant)" : null;
    }

    // ETABS's own values for such a trapezoid in a model in millimetres (SWEEP17 of 2026-12-23), or null.
    static (int Field, double Value)[]? TrapezoidInMm(double depth, double top, double bottom) => MetreSize("TM", depth / 1000, top / 1000, bottom / 1000);

    const int TrapezoidShape = 62;

    /// <summary>
    /// Adds a concrete trapezoid (depth, top width, bottom width) as a copy of a concrete column rectangle with an outline
    /// and bars (COL400 in the samples): shape 62, the bottom width in field 17, field 62 at 0 and 93 at 1, the outline's four
    /// corners (bottom left, top left, top right, bottom right, from the bounding box's lower left), the bars as the form
    /// places them (corners on the faces' cover lines, the copy's bar counts along the top and the sides, evenly), and the
    /// properties: area, inertia, moduli and radii exact; shear areas as I² over 50 equal strips of Q at the strip's centre
    /// squared times its height over its mean width (all of K04 to the 15th digit, the definitions thread 2026-12-05);
    /// the torsion constant by ETABS's own mesh (TrapezoidTorsion), the plastic axis by its search (PlasticAxis) with Z33 the
    /// exact integral about it, and the shear areas by its slices and triangles (OutlineShearArea).
    /// </summary>
    public void AddTrapezoidSection(string name, string like, double depth, double top, double bottom, double lengthM)
    {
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
        double Below(double p) => bb * p + slope * p * p / 2;
        double Moment(double a, double c) => bb * (c * c - a * a) / 2 + slope * (c * c * c - a * a * a) / 3;
        var yp = PlasticAxis(Below, area, d, yc);
        var z33 = Moment(yp, d) - yp * (area - Below(yp)) - (Moment(0, yp) - yp * Below(yp));
        var z22 = d * (b * b + b * bb + bb * bb) / 12;
        var outline = TrapezoidOutline(d, b, bb);
        var (as2, as3) = (OutlineShearArea(outline, false, i33), OutlineShearArea(outline, true, i22));

        var section = Fresh(sibling);
        var s = section.Items!;
        SetText(s[0], name);
        s[8].Number = TrapezoidShape;
        // Fields 14, 15, 16, 18 and 19 are not the trapezoid's: 0.15, 0.2, 0.2, 0.15 and 0.02 m on every one ETABS made.
        foreach (var (k, v) in new[] { (12, d), (13, b), (14, 0.15 / lengthM), (15, 0.2 / lengthM), (16, 0.2 / lengthM), (17, bb), (18, 0.15 / lengthM), (19, 0.02 / lengthM) }) SetDouble(s[k], v);
        s[62].Number = 0;
        s[93].Number = 1;
        foreach (var (index, value) in new (int, double)[]
        {
            (27, 0), (28, yc - d / 2), (29, 0), (30, yp - d / 2), (33, area), (34, area), (35, TrapezoidTorsion(d, b, bb)), (36, i33), (37, i22), (38, -0.0),
            (39, as2), (40, as3), (41, i33 / (d - yc)), (42, i33 / yc), (43, i22 / (w / 2)), (44, i22 / (w / 2)), (45, z33), (46, z22),
            (47, Math.Sqrt(i33 / area)), (48, Math.Sqrt(i22 / area)), (50, Math.Max(i33, i22)), (51, Math.Min(i33, i22)), (52, i33 >= i22 ? 90 : 0), // as the steel I's when it is stronger about axis 2
        })
            SetDouble(s[index], value);
        foreach (var (index, value) in (lengthM == 1 ? MetreSize("T", depth, top, bottom) : ByRule(lengthM) ? TrapezoidInMm(depth, top, bottom) : null) ?? []) SetDouble(s[index], value);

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
    /// times the strip's height over its mean width. ETABS's own As3 with the bottom wider than the top differs
    /// (OutlineShearArea).</summary>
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

    /// <summary>
    /// A trapezoid's torsion constant as ETABS 23.2 and SAP2000 26.3 work it out (found 2026-12-17 from K04, K05 and
    /// SAP2000's sweep of 40 trapezoids, pc-captures/tonight/sweep2): the warping function on a grid of the bounding box,
    /// the element size h = sqrt(A / 400) as for the steel I (MeshTorsion), the width cut at the four corners' x and each
    /// part into ceil(length / h), the depth into ceil(d / h); each cell clipped to the outline, a whole or cut cell of four
    /// corners a four-node element (two by two Gauss points), a cut corner of three a constant-strain triangle. Equal to
    /// the program on every size whose grid cuts no cell to five corners: K04 T1 and T5, K05 W1, W4 and W5 (mm) and 14 of
    /// SAP2000's 40 (m), all to 2e-14.
    /// A cell cut to five corners (a corner cut off) is split in two through one of its cut points, along the grid: across
    /// at the cut point on its side when the shares of the cell's width and height that are cut off add up to less than 1,
    /// else along at the cut point on its top or bottom: ETABS's own on K04, K05 and all SWEEP5 to SWEEP8's trapezoids but
    /// the ones TrapezoidUnknown names (2026-12-22). SAP2000's 26 such sizes in m are not checked against it, so
    /// <paramref name="cutCorners"/> says how many such cells there were. <paramref name="closest"/> is the distance between
    /// the two closest points of the mesh over h: ETABS joins points that are too close.
    /// </summary>
    public static double TrapezoidTorsion(double depth, double top, double bottom, out int cutCorners, out double closest) =>
        TrapezoidTorsion(depth, top, bottom, 400, false, out cutCorners, out closest);

    // The same with a mesh of another number of elements, and every cut corner split along its top or bottom point when
    // <paramref name="alwaysAlong"/> is true (SAFE 20.1, Safe20TrapezoidTorsionNear).
    static double TrapezoidTorsion(double depth, double top, double bottom, int elementCount, bool alwaysAlong, out int cutCorners, out double closest)
    {
        double d = depth, b = top, bb = bottom, w = Math.Max(b, bb), area = d * (b + bb) / 2, h = Math.Sqrt(area / elementCount);
        (double X, double Y)[] outline = [((w - bb) / 2, 0), ((w + bb) / 2, 0), ((w + b) / 2, d), ((w - b) / 2, d)];
        // Inside where a x + c y + e >= 0, for each side (counter-clockwise).
        var sides = new (double A, double C, double E)[4];
        for (var k = 0; k < 4; k++)
        {
            var (p, q) = (outline[k], outline[(k + 1) % 4]);
            double a = -(q.Y - p.Y), c = q.X - p.X;
            sides[k] = (a, c, -(a * p.X + c * p.Y));
        }
        double[] Cut(double[] breaks) => MeshLines(breaks, h);
        var xs = Cut(new[] { 0, (w - bb) / 2, (w - b) / 2, (w + b) / 2, (w + bb) / 2, w }.Distinct().OrderBy(v => v).ToArray());
        var ys = Cut([0, d]);
        var triangles = OutlineTriangles(TrapezoidOutline(d, b, bb));
        var tolerance = 1e-9 * h;
        var nodes = new Dictionary<(long, long), int>();
        var points = new List<(double X, double Y)>();
        int Node((double X, double Y) p)
        {
            var key = ((long)Math.Round(p.X / h * 1e7), (long)Math.Round(p.Y / h * 1e7));
            if (!nodes.TryGetValue(key, out var id)) { nodes[key] = id = points.Count; points.Add(p); }
            return id;
        }
        List<(double X, double Y)> Clip(List<(double X, double Y)> poly, IEnumerable<(double A, double C, double E)> planes) => ClipPiece(poly, planes, tolerance);
        static double Area(List<(double X, double Y)> p) => PieceArea(p);
        var elements = new List<int[]>();
        void Add(List<(double X, double Y)> p) { if (p.Count is 3 or 4 && Area(p) > 1e-12 * h * h) elements.Add(p.Select(Node).ToArray()); }
        cutCorners = 0;
        for (var i = 0; i + 1 < xs.Length; i++)
            for (var j = 0; j + 1 < ys.Length; j++)
            {
                List<(double X, double Y)> cell = [(xs[i], ys[j]), (xs[i + 1], ys[j]), (xs[i + 1], ys[j + 1]), (xs[i], ys[j + 1])];
                var piece = Clip(cell, sides);
                if (piece.Count == 0 || Area(piece) <= 1e-12 * h * h) continue;
                // A whole cell whose centre the rounding puts in neither triangle is left out, as in MeshTorsion.
                if (piece.Count == 4 && Math.Abs(Area(piece) - Area(cell)) < 1e-9 * h * h && !InTriangles(triangles, xs[i], xs[i + 1], ys[j], ys[j + 1])) continue;
                if (piece.Count != 5) { Add(piece); continue; }
                cutCorners++;
                foreach (var half in HalvesOf(piece, cell, tolerance, alwaysAlong)) Add(half);
            }

        closest = ClosestPoints(points) / h;
        double cx = w / 2, cy = d * (bb + 2 * b) / (3 * (b + bb));
        return WarpingTorsion(points, elements, cx, cy);
    }

    /// <summary>The torsion constant of a grid clipped to an outline's half planes, where no cell is cut to five corners (SAP2000's trapezoid,
    /// SdbSave.SapTrapezoidTorsion).</summary>
    internal static double ClippedGridTorsion(double[] xs, double[] ys, (double A, double C, double E)[] planes, double h, double cx, double cy)
    {
        var tolerance = 1e-7 * h;
        var points = new List<(double X, double Y)>();
        var near = new Dictionary<(long, long), int>();
        var elements = new List<int[]>();
        int Node((double X, double Y) p)
        {
            var (kx, ky) = ((long)Math.Round(p.X / h * 1e5), (long)Math.Round(p.Y / h * 1e5));
            for (var i = -1; i <= 1; i++) for (var j = -1; j <= 1; j++) if (near.TryGetValue((kx + i, ky + j), out var there)) return there;
            near[(kx, ky)] = points.Count; points.Add(p); return points.Count - 1;
        }
        for (var i = 0; i + 1 < xs.Length; i++)
            for (var j = 0; j + 1 < ys.Length; j++)
            {
                var piece = ClipPiece([(xs[i], ys[j]), (xs[i + 1], ys[j]), (xs[i + 1], ys[j + 1]), (xs[i], ys[j + 1])], planes, tolerance);
                if (piece.Count is 3 or 4 && PieceArea(piece) > 1e-9 * h * h) elements.Add(piece.Select(Node).ToArray());
            }
        return WarpingTorsion(points, elements, cx, cy);
    }

    /// <summary>
    /// The torsion constant of anything drawn in Section Designer, as ETABS 23.2 and SAP2000 26.3 both mesh it (found 2027-01-01 from SDTURN, ten shapes
    /// turned 10 to 60 degrees, then equal to the last digits on SDALL's two rectangles, steel in concrete, box, tube, circle, tee, cross, channel and polygon, and
    /// on SAP2000's plates, rectangles, polygons and double angles turned 0, 20, 45 and 90 degrees, NPQ10 and NPQ12): the height is cut at every corner, each part into ceil(length / h), h = sqrt(A / 400); the width is cut at every corner and wherever one of
    /// these lines meets a side, each part again so. Of several shapes each part of the height is cut first to the
    /// nearest whole number of tenths of the whole, as for the shear areas (SdShapes.ShearArea); where two lie on each other the last drawn counts. No cell then loses a corner. ETABS's own to 1e-10 for a plate and an I at 15 degrees, to 2e-6 for an angle and a
    /// channel, to 1.3e-4 for a tee and an I at 20, 45 and 60; 0.3% under for an I at 10, where lines fall within about h / 100 of each other and ETABS joins
    /// some of them by a rule not found (docs/NOT-PROVEN.md).
    /// </summary>
    internal static double TurnedTorsion((double X, double Y)[] outline, (double Area, double X, double Y) middle) => TurnedTorsion([(outline, 1)], middle, 1e-6);

    /// <param name="join">Lines closer than this share of h are one.</param>
    internal static double TurnedTorsion(((double X, double Y)[] Outline, double Ratio)[] shapes, (double Area, double X, double Y) middle, double join)
    {
        var h = Math.Sqrt(middle.Area / 400);
        double[] Lines(IEnumerable<double> at, bool tenths)
        {
            var marks = new List<double>(); foreach (var v in at.Order()) if (marks.Count == 0 || v - marks[^1] > join * h) marks.Add(v);
            if (tenths) marks = [marks[0], .. marks.Zip(marks.Skip(1)).SelectMany(g => { var n = Math.Max(1, (int)Math.Round((g.Second - g.First) / (marks[^1] - marks[0]) * 10)); return Enumerable.Range(1, n).Select(k => k == n ? g.Second : g.First + (g.Second - g.First) * k / n); })];
            var all = new List<double> { marks[0] };
            for (var i = 1; i < marks.Count; i++) { double p = marks[i - 1], q = marks[i]; var n = Math.Max(1, (int)Math.Ceiling((q - p) / h - 1e-9)); for (var k = 1; k <= n; k++) all.Add(k == n ? q : p + (q - p) * k / n); }
            return [.. all];
        }
        var sides = shapes.SelectMany(s => s.Outline.Select((p, i) => (P: p, Q: s.Outline[(i + 1) % s.Outline.Length]))).Where(s => Math.Abs(s.P.Y - s.Q.Y) > 1e-9 * h).Select(s => (Low: Math.Min(s.P.Y, s.Q.Y), High: Math.Max(s.P.Y, s.Q.Y), Slope: (s.Q.X - s.P.X) / (s.Q.Y - s.P.Y), s.P)).ToList();
        double At((double Low, double High, double Slope, (double X, double Y) P) s, double y) => s.P.X + s.Slope * (y - s.P.Y);
        var ys = Lines(shapes.SelectMany(s => s.Outline.Select(p => p.Y)), shapes.Length > 1);
        var xs = Lines(shapes.SelectMany(s => s.Outline.Select(p => p.X)).Concat(ys.SelectMany(y => sides.Where(s => s.Low < y && y < s.High).Select(s => At(s, y)))), false);
        // Between two lines across, the shape is one or more pieces, each from one side to the next.
        var pieces = new List<(double Low, double High, (double A, double C, double E)[] Planes, double Ratio)>();
        for (var j = 0; j + 1 < ys.Length; j++)
        {
            var mid = (ys[j] + ys[j + 1]) / 2;
            var met = sides.Where(s => s.Low < mid && mid < s.High).OrderBy(s => At(s, mid)).ToList();
            for (var k = 0; k + 1 < met.Count; k++)
                // The last drawn of the shapes that hold it, of two that lie on each other.
                if (At(met[k + 1], mid) - At(met[k], mid) > 1e-7 * h && shapes.LastOrDefault(s => SdShapes.Inside(s.Outline, ((At(met[k], mid) + At(met[k + 1], mid)) / 2, mid))) is { Outline: not null } holds)
                    pieces.Add((ys[j], ys[j + 1], [(1, -met[k].Slope, -At(met[k], 0)), (-1, met[k + 1].Slope, At(met[k + 1], 0))], holds.Ratio));
        }
        return PiecesTorsion(xs, pieces, h, middle.X, middle.Y);
    }

    static double PiecesTorsion(double[] xs, List<(double Low, double High, (double A, double C, double E)[] Planes, double Ratio)> pieces, double h, double cx, double cy)
    {
        var points = new List<(double X, double Y)>(); var near = new Dictionary<(long, long), int>(); var elements = new List<int[]>();
        int Node((double X, double Y) p)
        {
            var (kx, ky) = ((long)Math.Round(p.X / h * 1e5), (long)Math.Round(p.Y / h * 1e5));
            for (var i = -1; i <= 1; i++) for (var j = -1; j <= 1; j++) if (near.TryGetValue((kx + i, ky + j), out var there)) return there;
            near[(kx, ky)] = points.Count; points.Add(p); return points.Count - 1;
        }
        var ratios = new List<double>();
        foreach (var (low, high, planes, ratio) in pieces)
            for (var i = 0; i + 1 < xs.Length; i++)
            {
                var piece = ClipPiece([(xs[i], low), (xs[i + 1], low), (xs[i + 1], high), (xs[i], high)], planes, 1e-7 * h);
                if (piece.Count < 3 || PieceArea(piece) <= 1e-9 * h * h) continue;
                var nodes = piece.Select(Node).ToList(); for (var k = nodes.Count - 1; k >= 0 && nodes.Count > 1; k--) if (nodes[k] == nodes[(k + 1) % nodes.Count]) nodes.RemoveAt(k);
                if (nodes.Count is 3 or 4) elements.Add([.. nodes]); else for (var k = 1; k + 1 < nodes.Count; k++) elements.Add([nodes[0], nodes[k], nodes[k + 1]]);
                while (ratios.Count < elements.Count) ratios.Add(ratio);
            }
        return WarpingTorsion(points, elements, cx, cy, ratios);
    }

    // Part of a cell inside the half planes a x + c y + e >= 0.
    static List<(double X, double Y)> ClipPiece(List<(double X, double Y)> poly, IEnumerable<(double A, double C, double E)> planes, double tolerance)
    {
        foreach (var (a, c, e) in planes)
        {
            var kept = new List<(double X, double Y)>();
            for (var k = 0; k < poly.Count; k++)
            {
                var (p, q) = (poly[k], poly[(k + 1) % poly.Count]);
                double fp = (a * p.X + c * p.Y + e) / Math.Sqrt(a * a + c * c), fq = (a * q.X + c * q.Y + e) / Math.Sqrt(a * a + c * c);
                if (fp >= -tolerance) kept.Add(p);
                if ((fp > tolerance && fq < -tolerance) || (fp < -tolerance && fq > tolerance))
                {
                    var t = fp / (fp - fq);
                    kept.Add((p.X + t * (q.X - p.X), p.Y + t * (q.Y - p.Y)));
                }
            }
            poly = [];
            foreach (var p in kept)
                if (poly.Count == 0 || Math.Abs(p.X - poly[^1].X) > tolerance || Math.Abs(p.Y - poly[^1].Y) > tolerance) poly.Add(p);
            if (poly.Count > 1 && Math.Abs(poly[0].X - poly[^1].X) <= tolerance && Math.Abs(poly[0].Y - poly[^1].Y) <= tolerance) poly.RemoveAt(poly.Count - 1);
            if (poly.Count < 3) return [];
        }
        return poly;
    }

    static double PieceArea(List<(double X, double Y)> p) => Enumerable.Range(0, p.Count).Sum(k => p[k].X * p[(k + 1) % p.Count].Y - p[(k + 1) % p.Count].X * p[k].Y) / 2;

    // The two parts of a cell cut to five corners, split as ETABS does (TrapezoidTorsion's summary).
    static IEnumerable<List<(double X, double Y)>> HalvesOf(List<(double X, double Y)> piece, List<(double X, double Y)> cell, double tolerance, bool alwaysAlong)
    {
        double left = cell[0].X, right = cell[2].X, bottom = cell[0].Y, top = cell[2].Y;
        bool Same((double X, double Y) p, (double X, double Y) q) => Math.Abs(p.X - q.X) <= tolerance && Math.Abs(p.Y - q.Y) <= tolerance;
        bool OnSide((double X, double Y) p) => Math.Abs(p.X - left) <= tolerance || Math.Abs(p.X - right) <= tolerance;
        bool OnEnd((double X, double Y) p) => Math.Abs(p.Y - bottom) <= tolerance || Math.Abs(p.Y - top) <= tolerance;
        var corner = cell.First(c => !piece.Any(p => Same(p, c)));
        var cuts = piece.Where(p => !cell.Any(c => Same(p, c))).ToList();
        var onSide = cuts.First(p => OnSide(p) && !OnEnd(p));
        var onEnd = cuts.First(p => OnEnd(p) && !OnSide(p));
        // The shares of the cell's width and height that are cut off (98 trapezoids of ETABS's, 2026-12-22).
        // A side flatter than the cell's own diagonal is split the other way round (six of ETABS's own, 200 x 1500 / 900 to 350 x 1425 / 475, found 2027-01-01).
        double wide = Math.Abs(onEnd.X - corner.X) / (right - left), high = Math.Abs(onSide.Y - corner.Y) / (top - bottom);
        var across = !alwaysAlong && wide + high < 1 != wide > high;
        (double, double, double)[] halves = across ? [(0, 1, -onSide.Y), (0, -1, onSide.Y)] : [(1, 0, -onEnd.X), (-1, 0, onEnd.X)];
        return halves.Select(half => ClipPiece(piece, [half], tolerance));
    }

    // The distance between the closest two points of a mesh (TrapezoidTorsionKnown).
    static double ClosestPoints(List<(double X, double Y)> points)
    {
        var closest = double.MaxValue;
        for (var p = 0; p < points.Count; p++)
            for (var q = 0; q < p; q++)
                closest = Math.Min(closest, Math.Sqrt(Sq(points[p].X - points[q].X) + Sq(points[p].Y - points[q].Y)));
        return closest;
    }

    // The torsion constant of a mesh of elements of three and four points, about the centroid.
    static double WarpingTorsion(List<(double X, double Y)> points, List<int[]> elements, double cx, double cy, List<double>? ratios = null)
    {
        // The warping function: four-node elements by two by two Gauss points, triangles exactly.
        int n = points.Count;
        var k2 = new double[n, n];
        var load = new double[n];
        double polar = 0, g = 1 / Math.Sqrt(3);
        for (var at = 0; at < elements.Count; at++)
        {
            var (e, ratio) = (elements[at], ratios?[at] ?? 1);
            var px = e.Select(id => points[id].X - cx).ToArray();
            var py = e.Select(id => points[id].Y - cy).ToArray();
            if (e.Length == 3)
            {
                var a2 = (px[1] - px[0]) * (py[2] - py[0]) - (px[2] - px[0]) * (py[1] - py[0]);
                double[] gx = [(py[1] - py[2]) / a2, (py[2] - py[0]) / a2, (py[0] - py[1]) / a2];
                double[] gy = [(px[2] - px[1]) / a2, (px[0] - px[2]) / a2, (px[1] - px[0]) / a2];
                double a = a2 / 2 * ratio, mx = px.Sum() / 3, my = py.Sum() / 3;
                polar += a * ((px.Sum(v => v * v) + px.Sum() * px.Sum()) / 12 + (py.Sum(v => v * v) + py.Sum() * py.Sum()) / 12);
                for (var p = 0; p < 3; p++)
                {
                    load[e[p]] += a * (gx[p] * my - gy[p] * mx);
                    for (var q = 0; q < 3; q++) k2[e[p], e[q]] += a * (gx[p] * gx[q] + gy[p] * gy[q]);
                }
                continue;
            }
            foreach (var xi in new[] { -g, g })
                foreach (var eta in new[] { -g, g })
                {
                    double[] nn = [(1 - xi) * (1 - eta) / 4, (1 + xi) * (1 - eta) / 4, (1 + xi) * (1 + eta) / 4, (1 - xi) * (1 + eta) / 4];
                    double[] da = [-(1 - eta) / 4, (1 - eta) / 4, (1 + eta) / 4, -(1 + eta) / 4];
                    double[] db = [-(1 - xi) / 4, -(1 + xi) / 4, (1 + xi) / 4, (1 - xi) / 4];
                    double j11 = 0, j12 = 0, j21 = 0, j22 = 0, x = 0, y = 0;
                    for (var p = 0; p < 4; p++) { j11 += da[p] * px[p]; j12 += da[p] * py[p]; j21 += db[p] * px[p]; j22 += db[p] * py[p]; x += nn[p] * px[p]; y += nn[p] * py[p]; }
                    var det = j11 * j22 - j12 * j21;
                    var weight = det * ratio;
                    polar += (x * x + y * y) * weight;
                    for (var p = 0; p < 4; p++)
                    {
                        double dxp = (j22 * da[p] - j12 * db[p]) / det, dyp = (-j21 * da[p] + j11 * db[p]) / det;
                        load[e[p]] += (dxp * y - dyp * x) * weight;
                        for (var q = 0; q < 4; q++)
                        {
                            double dxq = (j22 * da[q] - j12 * db[q]) / det, dyq = (-j21 * da[q] + j11 * db[q]) / det;
                            k2[e[p], e[q]] += (dxp * dxq + dyp * dyq) * weight;
                        }
                    }
                }
        }
        // The warping function is free to within a constant: hold node 0 and solve the rest by Cholesky.
        int m = n - 1;
        var l = new double[m, m];
        // What stands before a row's first number stays nothing: left out, so a mesh of a thousand points takes no second (2027-01-01).
        var first = new int[m];
        for (var r = 0; r < m; r++) { while (first[r] < r && k2[r + 1, first[r] + 1] == 0) first[r]++; }
        for (var r = 0; r < m; r++)
            for (var c = first[r]; c <= r; c++)
            {
                var sum = k2[r + 1, c + 1];
                for (var t = Math.Max(first[r], first[c]); t < c; t++) sum -= l[r, t] * l[c, t];
                // A piece that touches no other (the second angle of two) has a point of its own held: its number here is nothing but rounding.
                l[r, c] = r == c ? sum > 1e-11 * k2[r + 1, r + 1] ? Math.Sqrt(sum) : double.PositiveInfinity : sum / l[c, c];
            }
        var z = new double[m];
        for (var r = 0; r < m; r++) { var sum = load[r + 1]; for (var t = 0; t < r; t++) sum -= l[r, t] * z[t]; z[r] = sum / l[r, r]; }
        for (var r = m - 1; r >= 0; r--) { var sum = z[r]; for (var t = r + 1; t < m; t++) sum -= l[t, r] * z[t]; z[r] = sum / l[r, r]; }
        var work = 0.0;
        for (var r = 0; r < m; r++) work += z[r] * load[r + 1];
        return polar - work;
    }

    /// <summary>
    /// ETABS's torsion constant of a concrete tee or L whose web tapers: a trapezoid's mesh for the web and whole cells for the flange, the
    /// width cut at every corner's x and the depth at the flange's edge. ETABS's own two (TEEL's TL2, 700 x 1200 x 200 x 300 with 250 at the
    /// tip, in mm: 6981109201 for the tee, 6650570209 for the L; 2026-12-23) to the last digits.
    /// </summary>
    /// <param name="closest">The distance between the two closest points of the mesh over the element size, as TrapezoidTorsion's.</param>
    public static double TaperedWebTorsion(bool tee, double d, double b, double tf, double tw, double tip, out double closest)
    {
        double area = b * tf + (tw + tip) / 2 * (d - tf), h = Math.Sqrt(area / 400), tolerance = 1e-9 * h;
        // The web's trapezoid, counter-clockwise, and the levels between which the flange is.
        (double X, double Y)[] web = tee ? [((b - tip) / 2, 0), ((b + tip) / 2, 0), ((b + tw) / 2, d - tf), ((b - tw) / 2, d - tf)] : [(0, tf), (tw, tf), (tip, d), (0, d)];
        var (flangeBottom, flangeTop) = tee ? (d - tf, d) : (0, tf);
        var sides = Enumerable.Range(0, 4).Select(k => (P: web[k], Q: web[(k + 1) % 4])).Select(s => (A: s.P.Y - s.Q.Y, C: s.Q.X - s.P.X, E: (s.Q.Y - s.P.Y) * s.P.X - (s.Q.X - s.P.X) * s.P.Y)).ToArray();
        var xs = MeshLines([.. web.Select(p => p.X).Append(0).Append(b).Distinct().Order()], h);
        var ys = MeshLines([0, tee ? d - tf : tf, d], h);
        var nodes = new Dictionary<(long, long), int>();
        var points = new List<(double X, double Y)>();
        var elements = new List<int[]>();
        double sx = 0, sy = 0;
        int Node((double X, double Y) p)
        {
            var key = ((long)Math.Round(p.X / h * 1e7), (long)Math.Round(p.Y / h * 1e7));
            if (!nodes.TryGetValue(key, out var id)) { nodes[key] = id = points.Count; points.Add(p); }
            return id;
        }
        void Add(List<(double X, double Y)> piece)
        {
            if (piece.Count is not (3 or 4) || PieceArea(piece) <= 1e-12 * h * h) return;
            elements.Add([.. piece.Select(Node)]);
            for (var k = 0; k < piece.Count; k++)
            {
                var (p, q) = (piece[k], piece[(k + 1) % piece.Count]);
                var cross = p.X * q.Y - q.X * p.Y;
                (sx, sy) = (sx + (p.X + q.X) * cross / 6, sy + (p.Y + q.Y) * cross / 6);
            }
        }
        for (var i = 0; i + 1 < xs.Length; i++)
            for (var j = 0; j + 1 < ys.Length; j++)
            {
                List<(double X, double Y)> cell = [(xs[i], ys[j]), (xs[i + 1], ys[j]), (xs[i + 1], ys[j + 1]), (xs[i], ys[j + 1])];
                var middle = (ys[j] + ys[j + 1]) / 2;
                if (middle > flangeBottom && middle < flangeTop) { Add(cell); continue; }
                var piece = ClipPiece(cell, sides, tolerance);
                if (piece.Count != 5) { Add(piece); continue; }
                foreach (var half in HalvesOf(piece, cell, tolerance, false)) Add(half);
            }
        closest = ClosestPoints(points) / h;
        return WarpingTorsion(points, elements, sx / area, sy / area);
    }

    /// <summary>The torsion constant as the program works it out (TrapezoidTorsion), for the .s2k writer and AddTrapezoidSection.</summary>
    public static double TrapezoidTorsion(double depth, double top, double bottom) => TrapezoidTorsion(depth, top, bottom, out _, out _);
}
