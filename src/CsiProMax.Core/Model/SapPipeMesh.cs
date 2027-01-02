namespace CsiProMax.Model;

/// <summary>
/// The components of SAP2000 26.3's Pipes and Plates beside the Straight pipe (Ahmed 2027-01-02: "the 6 small gaps are easy
/// and should be handled easily"). Their boxes, starting values and drawings are SAP2000's own (2026-12-04,
/// pc-captures/templates/batch5). SAP2000's form stopped answering on OK with each of them, so there is no model of SAP2000's
/// to compare with: the sizes, axes and thicknesses are those of its drawings, the order and number of the elements are the
/// Engine's, and every answer says so. Axes 1, 2 and 3 are X, Y and Z, as in the Straight pipe's save. A mesh size is the
/// largest an element may be along that direction. Parts that meet share their joints. Lengths in m, angles in degrees.
/// </summary>
internal static class SapPipeMesh
{
    internal readonly record struct P(double X, double Y, double Z)
    {
        public static P operator +(P a, P b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static P operator -(P a, P b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static P operator *(double k, P a) => new(k * a.X, k * a.Y, k * a.Z);
    }

    internal static readonly string[] Types =
    [
        "Pipes: Bent Sharply", "Pipes: Bent Arc", "Pipes: Unequal S Bend", "Pipes: Single U Bend", "Tubes: Straight", "Tubes: Bent Sharply", "Transitions: Pipe to Pipe",
        "Rectangular Plates: Without Hole", "Rectangular Plates: With Rectangular Hole", "Rectangular Plates: With Circular Hole",
        "Circular Plates: Without Hole", "Circular Plates: With Rectangular Hole", "Circular Plates: With Circular Hole",
        "Connections: Pipe and Rectangular Plate", "Connections: Pipe and Circular Plate", "Connections: Pipe with Two Pipe Branches",
    ];

    private const double Deg = Math.PI / 180;
    private static readonly P Up = new(0, 0, 1);

    /// <summary>Each element's corners and its thickness.</summary>
    internal static List<(P[] C, double T)> Make(SapTemplates.Form f, string type)
    {
        var made = new List<(P[] C, double T)>();
        double L(string key, double start) => f.Len(key, start);
        double along = type is "Pipes: Single U Bend" ? 0.09 : type is "Transitions: Pipe to Pipe" or "Connections: Pipe and Circular Plate" ? 0.03 : type is "Connections: Pipe with Two Pipe Branches" ? 0.08 : 0.06;
        double Size() => L("mesh_size_along_length", along);
        int Radial() => f.Count("number_of_radial_meshes", 24, 4);
        double Angle(double start, double most)
        {
            var t = L("angle_t", start);
            return t < most ? t : throw new ArgumentException($"Angle, T is below {most:0} degrees.");
        }
        switch (type)
        {
            case "Pipes: Bent Sharply" or "Tubes: Bent Sharply":
            {
                // The bend is the component's origin: the first leg comes along axis 1, the second leaves turned by T towards axis 2.
                var pipe = type[0] == 'P';
                double l1 = L("length_l1", pipe ? 0.9 : 0.6), l2 = L("length_l2", pipe ? 0.6 : 0.9), turn = Angle(pipe ? 45 : 60, 180) * Deg;
                var (ring, t) = pipe ? (Circle(L("diameter_d", 0.3) / 2, Radial()), L("pipe_thickness", 0.01)) : Tube(f);
                P a = new(1, 0, 0), b = new(Math.Cos(turn), Math.Sin(turn), 0);
                // Both legs are cut by the plane half way between them, so they meet in the same joints.
                P Mitre((double N, double Z) q) => new P(-q.N * Math.Tan(turn / 2), q.N, q.Z);
                if (ring.Max(q => q.N) * Math.Tan(turn / 2) >= Math.Min(l1, l2)) throw new ArgumentException("The legs are too short for so sharp a bend.");
                Skin(made, t, ring.Select(q => At(-l1 * a, a, q)).ToArray(), ring.Select(Mitre).ToArray(), Parts(l1, Size()));
                Skin(made, t, ring.Select(Mitre).ToArray(), ring.Select(q => At(l2 * b, b, q)).ToArray(), Parts(l2, Size()));
                break;
            }
            case "Pipes: Bent Arc":
            {
                double l1 = L("length_l1", 0.9), l2 = L("length_l2", 0.6), r = Bend(f, "bend_radius_r"), turn = Angle(60, 180), back = r * Math.Tan(turn * Deg / 2);
                // The origin is where the two centre lines meet; L1 and L2 are the straight parts, up to the arc.
                Path(made, f, new(-back - l1, 0, 0), 0, [(l1, 0), (r, turn), (l2, 0)], Size(), Radial());
                break;
            }
            case "Pipes: Unequal S Bend":
            {
                double l1 = L("length_l1", 0.6), l2 = L("length_l2", 0.9), r = Bend(f, "radius_r");
                Path(made, f, new(-2 * r, l1, 0), -90, [(l1, 0), (r, 180), (r, -180), (l2, 0)], Size(), Radial());
                break;
            }
            case "Pipes: Single U Bend":
            {
                double l1 = L("length_l1", 0.9), l2 = L("length_l2", 1.2), r = Bend(f, "radius_r");
                Path(made, f, new(-r, -l1, 0), 90, [(l1, 0), (r, -180), (l2, 0)], Size(), Radial());
                break;
            }
            case "Tubes: Straight":
            {
                var (ring, t) = Tube(f);
                var l = L("length_l", 0.6); P a = new(1, 0, 0);
                Skin(made, t, ring.Select(q => At(default, a, q)).ToArray(), ring.Select(q => At(l * a, a, q)).ToArray(), Parts(l, Size()));
                break;
            }
            case "Transitions: Pipe to Pipe":
            {
                double r1 = L("pipe1_diameter_d1", 0.3) / 2, r2 = L("pipe2_diameter_d2", 0.2) / 2, l1 = L("pipe1_length_l1", 0.3), l3 = L("pipe2_length_l3", 0.45), l2 = L("joint_length_l2", 0.15), t = L("thickness", 0.01);
                var n = Radial(); P a = new(1, 0, 0);
                P[] Ring(double x, double r) => [.. Circle(r, n).Select(q => At(x * a, a, q))];
                Skin(made, t, Ring(0, r1), Ring(l1, r1), Parts(l1, Size()));
                Skin(made, t, Ring(l1, r1), Ring(l1 + l2, r2), Parts(l2, Size()));
                Skin(made, t, Ring(l1 + l2, r2), Ring(l1 + l2 + l3, r2), Parts(l3, Size()));
                break;
            }
            case "Rectangular Plates: Without Hole" or "Rectangular Plates: With Rectangular Hole" or "Rectangular Plates: With Circular Hole":
            {
                double w = L("width_w", 0.6), h = L("height_h", 0.4), t = L("plate_thickness", 0.025), sw = L("mesh_size_along_width", 0.04), sh = L("mesh_size_along_height", 0.04);
                int nw = Parts(w, sw), nh = Parts(h, sh);
                var edge = Rectangle(w, h, nw, nh);
                if (type.EndsWith("Without Hole", StringComparison.Ordinal)) { Fill(made, t, edge, nw, nh); break; }
                var layers = f.Count("meshes_outside_hole", 2);
                P[] hole;
                if (type.EndsWith("Rectangular Hole", StringComparison.Ordinal))
                {
                    double w1 = L("hole_width_w1", 0.3), h1 = L("hole_height_h1", 0.2);
                    if (w1 >= w || h1 >= h) throw new ArgumentException("The hole is smaller than the plate.");
                    hole = Rectangle(w1, h1, nw, nh);
                }
                else
                {
                    var r = L("radius_r", 0.15);
                    if (2 * r >= Math.Min(w, h)) throw new ArgumentException("The hole is smaller than the plate.");
                    hole = Round(nw, nh, Math.Atan2(h, w), a => new P(r * Math.Cos(a), r * Math.Sin(a), 0));
                }
                Skin(made, t, hole, edge, layers);
                if (f.N("close_hole", 0) != 0) Fill(made, t, hole, nw, nh);
                break;
            }
            case "Circular Plates: Without Hole":
            {
                double r = L("radius_r", 0.3), t = L("plate_thickness", 0.04), size = L("max_mesh_size", 0.06);
                // A square in the middle and rings round it, so no element comes to a point.
                var n = Parts(Math.PI * r / 2, size); var s = r / 2;
                var middle = Round(n, n, Math.PI / 4, a => new P(s * Math.Cos(a), s * Math.Sin(a), 0));
                Fill(made, t, middle, n, n);
                Skin(made, t, middle, Round(n, n, Math.PI / 4, a => new P(r * Math.Cos(a), r * Math.Sin(a), 0)), Parts(r - s, size));
                break;
            }
            case "Circular Plates: With Rectangular Hole":
            {
                double r = L("radius_r", 0.4), w = L("hole_width_w", 0.2), h = L("hole_height_h", 0.2), t = L("plate_thickness", 0.01), size = L("max_mesh_size", 0.08), turn = Math.Atan2(h, w);
                if (Math.Sqrt(w * w + h * h) / 2 >= r) throw new ArgumentException("The hole is smaller than the plate.");
                int nw = Parts((Math.PI - 2 * turn) * r, size), nh = Parts(2 * turn * r, size);
                Skin(made, t, Rectangle(w, h, nw, nh), Round(nw, nh, turn, a => new P(r * Math.Cos(a), r * Math.Sin(a), 0)), Parts(r - Math.Min(w, h) / 2, size));
                break;
            }
            case "Circular Plates: With Circular Hole":
            {
                double r1 = L("inner_radius_r1", 0.3), r2 = L("outer_radius_r2", 0.4), t = L("plate_thickness", 0.04), size = L("max_mesh_size", 0.06);
                if (r1 >= r2) throw new ArgumentException("The inner radius is smaller than the outer one.");
                var n = Parts(Math.PI * r2 / 2, size);
                P[] Ring(double r) => Round(n, n, Math.PI / 4, a => new P(r * Math.Cos(a), r * Math.Sin(a), 0));
                Skin(made, t, Ring(r1), Ring(r2), Parts(r2 - r1, size));
                break;
            }
            case "Connections: Pipe and Rectangular Plate" or "Connections: Pipe and Circular Plate":
            {
                var flat = type.Contains("Rectangular", StringComparison.Ordinal);
                double r = L("pipe_diameter_d", 0.3) / 2, l = L("pipe_length_l", flat ? 0.6 : 0.3), tp = L("plate_thickness", 0.04), t = L("pipe_thickness", 0.01), turn = Angle(90, 180) * Deg, size = Size();
                // The pipe leans towards axis 1, T from the plate; the plate is cut out where the pipe stands on it.
                var u = new P(Math.Cos(turn), 0, Math.Sin(turn)); double a1 = r / Math.Sin(turn);
                P Foot(double a) => new(a1 * Math.Cos(a), r * Math.Sin(a), 0);
                // The pipe's end is square to it: each of its lines runs from the plate to that end.
                P End(P q) => q + (l - (q.X * u.X + q.Z * u.Z)) * u;
                P[] foot, edge; double far;
                if (flat)
                {
                    double w = L("plate_width_w", 0.8), h = L("plate_height_h", 0.6);
                    if (2 * a1 >= w || 2 * r >= h) throw new ArgumentException("The pipe's foot is smaller than the plate.");
                    int nw = Parts(w, size), nh = Parts(h, size);
                    (foot, edge, far) = (Round(nw, nh, Math.Atan2(h, w), Foot), Rectangle(w, h, nw, nh), Math.Max(w / 2 - a1, h / 2 - r));
                }
                else
                {
                    var big = L("plate_radius_r", 0.3); var n = Quarters(Radial());
                    if (a1 >= big) throw new ArgumentException("The pipe's foot is smaller than the plate.");
                    (foot, edge, far) = (Round(n, n, Math.PI / 4, Foot), Round(n, n, Math.PI / 4, a => new P(big * Math.Cos(a), big * Math.Sin(a), 0)), big - r);
                }
                if (foot.Any(q => q.X * u.X >= l)) throw new ArgumentException("The pipe is too short for its angle.");
                Skin(made, tp, foot, edge, Parts(far, size));
                Skin(made, t, foot, [.. foot.Select(End)], Parts(l + Math.Abs(a1 * u.X), size));
                break;
            }
            case "Connections: Pipe with Two Pipe Branches": Branches(made, f, Size(), Quarters(Radial())); break;
            default: throw new ArgumentException($"There is no component '{type}'.");
        }
        return made;
    }

    /// <summary>The main pipe along axis 2, from L1 below the origin to L2 above it; the first branch along axis 1, the second turned T
    /// from it about axis 2, towards -3 (the drawing seen along axis 2). Round each branch the main pipe has a patch of its own
    /// between the branch's curve and straight mesh lines, so all three pipes share their joints.</summary>
    private static void Branches(List<(P[] C, double T)> made, SapTemplates.Form f, double size, int quarter)
    {
        double r1 = f.Len("main_diameter_d1", 0.3) / 2, l1 = f.Len("length1_l1", 0.6), l2 = f.Len("length2_l2", 0.6), t1 = f.Len("pipe_thickness", 0.01);
        double r2 = f.Len("pipe_diameter_d2", 0.2) / 2, t2 = f.Len("branch_pipe_thickness", 0.01), turn = f.Len("angle_t", 120);
        double[] reach = [f.Len("branch_1_length_l3", 0.4), f.Len("branch_2_length_l4", 0.4)];
        if (r2 >= r1) throw new ArgumentException("The branches are smaller than the main pipe.");
        if (turn >= 360) throw new ArgumentException("Angle, T is below 360 degrees.");
        if (reach.Min() <= r1) throw new ArgumentException("The branches reach past the main pipe.");
        double hole = Math.Asin(r2 / r1), gap = Math.Min(turn, 360 - turn) * Deg, half = Math.Min(hole + 15 * Deg, gap / 2), tall = Math.Min(1.35 * r2, (r2 + Math.Min(l1, l2)) / 2);
        if (half < hole + Deg) throw new ArgumentException("The two branches run into one another: give a larger angle.");
        if (Math.Min(l1, l2) <= r2) throw new ArgumentException("The main pipe goes on past the branches on both sides.");
        P Main(double a, double y) => new(r1 * Math.Cos(a), y, r1 * Math.Sin(a));
        double[] centres = [0, -turn * Deg];
        for (var b = 0; b < 2; b++)
        {
            var c = centres[b];
            var u = new P(Math.Cos(c), 0, Math.Sin(c)); var side = new P(-Math.Sin(c), 0, Math.Cos(c));
            // The branch's curve and the patch's edge, both on the main pipe unrolled (the angle about axis 2, the height).
            var curve = Round(quarter, quarter, Math.PI / 4, a => new P(Math.Asin(r2 * Math.Cos(a) / r1), r2 * Math.Sin(a), 0));
            var edge = Rectangle(2 * half, 2 * tall, quarter, quarter);
            var flat = new List<(P[] C, double T)>();
            Skin(flat, t1, curve, edge, Parts(Math.Max((half - hole) * r1, tall - r2), size));
            made.AddRange(flat.Select(x => (x.C.Select(q => Main(c + q.X, q.Y)).ToArray(), x.T)));
            var foot = curve.Select(q => Main(c + q.X, q.Y)).ToArray();
            var l = reach[b];
            Skin(made, t2, foot, [.. foot.Select(q => l * u + (q.X * side.X + q.Z * side.Z) * side + new P(0, q.Y, 0))], Parts(l - Math.Sqrt(r1 * r1 - r2 * r2), size));
        }
        // The rest of the main pipe: between the patches over their height, and the whole way round above and below them.
        var rows = Enumerable.Range(0, quarter + 1).Select(i => -tall + 2 * tall * i / quarter).ToList();
        List<double> Between(double from, double to) { var n = to - from < 1e-9 ? 0 : Math.Max(1, (int)Math.Ceiling((to - from) / (Math.PI / 2 / quarter) - 1e-6)); return [.. Enumerable.Range(0, n + 1).Select(i => n == 0 ? from : from + (to - from) * i / n)]; }
        List<double> Patch(double c) => [.. Enumerable.Range(0, quarter + 1).Select(i => c - half + 2 * half * i / quarter)];
        var gaps = new[] { Between(centres[1] + half, centres[0] - half), Between(centres[0] + half, centres[1] + 2 * Math.PI - half) };
        foreach (var g in gaps)
            for (var i = 0; i + 1 < g.Count; i++) for (var k = 0; k < quarter; k++)
                made.Add(([Main(g[i], rows[k]), Main(g[i], rows[k + 1]), Main(g[i + 1], rows[k + 1]), Main(g[i + 1], rows[k])], t1));
        var around = Patch(centres[1]).Concat(gaps[0].Skip(1)).Concat(Patch(centres[0]).Skip(1)).Concat(gaps[1].Skip(1)).ToList();
        foreach (var (from, to) in new[] { (-l1, -tall), (tall, l2) })
        {
            var n = Parts(to - from, size);
            for (var k = 0; k < n; k++) for (var i = 0; i + 1 < around.Count; i++)
            {
                double y0 = from + (to - from) * k / n, y1 = from + (to - from) * (k + 1) / n;
                made.Add(([Main(around[i], y0), Main(around[i], y1), Main(around[i + 1], y1), Main(around[i + 1], y0)], t1));
            }
        }
    }

    /// <summary>A pipe along a centre line in the 1-2 plane: straight parts (length, 0) and arcs (radius, angle turned to the left).</summary>
    private static void Path(List<(P[] C, double T)> made, SapTemplates.Form f, P at, double heading, (double Size, double Turn)[] parts, double size, int round)
    {
        var ring = Circle(f.Len("diameter_d", 0.3) / 2, round); var t = f.Len("pipe_thickness", 0.01);
        P Dir(double a) => new(Math.Cos(a * Deg), Math.Sin(a * Deg), 0);
        P[] Now() { var (p, d) = (at, Dir(heading)); return [.. ring.Select(q => At(p, d, q))]; }
        foreach (var (length, turn) in parts)
        {
            var n = Parts(turn == 0 ? length : length * Math.Abs(turn) * Deg, size);
            var (from, start, was) = (at, heading, Now());
            // The arc's centre is a radius to the left of the line, or to its right.
            var centre = from + Math.Sign(turn) * length * Dir(start + 90);
            for (var i = 1; i <= n; i++)
            {
                if (turn == 0) at = from + length * i / n * Dir(start);
                else { heading = start + turn * i / n; at = centre - Math.Sign(turn) * length * Dir(heading + 90); }
                var next = Now();
                Skin(made, t, was, next, 1);
                was = next;
            }
        }
    }

    private static double Bend(SapTemplates.Form f, string key)
    {
        var r = f.Len(key, 0.6);
        return r > f.Len("diameter_d", 0.3) / 2 ? r : throw new ArgumentException("The bend's radius is larger than the pipe's.");
    }

    private static int Parts(double length, double size)
    {
        var n = Math.Ceiling(length / size - 1e-6);
        return n <= 2000 ? Math.Max(1, (int)n) : throw new ArgumentException("The mesh size is too small: more than 2,000 elements along one part.");
    }
    private static int Quarters(int round) => round % 4 == 0 ? round / 4 : throw new ArgumentException("Number of Radial Meshes is a multiple of 4 here.");

    /// <summary>A pipe's ring as the Straight pipe's save has it: from the top (axis 3), turning to the left of the centre line.</summary>
    private static (double N, double Z)[] Circle(double r, int n) => [.. Enumerable.Range(0, n).Select(k => (r * Math.Sin(2 * Math.PI * k / n), r * Math.Cos(2 * Math.PI * k / n)))];

    /// <summary>A tube's ring: B along axis 2, A along axis 3, its corners always joints.</summary>
    private static ((double N, double Z)[] Ring, double T) Tube(SapTemplates.Form f)
    {
        double a = f.Len("width_a", 0.2), b = f.Len("height_b", 0.3), size = f.Len("mesh_size_along_section", 0.04);
        return ([.. Rectangle(b, a, Parts(b, size), Parts(a, size)).Select(p => (p.X, p.Y))], f.Len("tube_thickness", 0.01));
    }

    private static P At(P centre, P along, (double N, double Z) q) => centre + q.N * new P(-along.Y, along.X, 0) + q.Z * Up;

    /// <summary>The joints round a rectangle about the origin, from its lower left corner, counter-clockwise.</summary>
    private static P[] Rectangle(double w, double h, int nw, int nh) =>
    [
        .. Enumerable.Range(0, nw).Select(i => new P(-w / 2 + w * i / nw, -h / 2, 0)), .. Enumerable.Range(0, nh).Select(i => new P(w / 2, -h / 2 + h * i / nh, 0)),
        .. Enumerable.Range(0, nw).Select(i => new P(w / 2 - w * i / nw, h / 2, 0)), .. Enumerable.Range(0, nh).Select(i => new P(-w / 2, h / 2 - h * i / nh, 0)),
    ];

    /// <summary>The joints round a closed curve that stand over a rectangle's: its corners at the angles <paramref name="corner"/> from axis 1.</summary>
    private static P[] Round(int nw, int nh, double corner, Func<double, P> at)
    {
        double low = Math.PI + corner, wide = Math.PI - 2 * corner, tall = 2 * corner;
        return [.. Enumerable.Range(0, nw).Select(i => at(low + wide * i / nw)), .. Enumerable.Range(0, nh).Select(i => at(low + wide + tall * i / nh)),
            .. Enumerable.Range(0, nw).Select(i => at(low + Math.PI + wide * i / nw)), .. Enumerable.Range(0, nh).Select(i => at(low + Math.PI + wide + tall * i / nh))];
    }

    /// <summary>The elements between two closed rings of as many joints, along the way first and then round, as the Straight pipe's save orders them.</summary>
    private static void Skin(List<(P[] C, double T)> made, double t, P[] from, P[] to, int n)
    {
        P V(int i, int k) { k %= from.Length; return i == 0 ? from[k] : i == n ? to[k] : from[k] + (double)i / n * (to[k] - from[k]); }
        for (var i = 0; i < n; i++)
            for (var k = 0; k < from.Length; k++) made.Add(([V(i, k), V(i + 1, k), V(i + 1, k + 1), V(i, k + 1)], t));
    }

    /// <summary>The elements inside a closed ring of nw, nh, nw and nh spaces, its four sides drawn across one another.</summary>
    private static void Fill(List<(P[] C, double T)> made, double t, P[] ring, int nw, int nh)
    {
        P Low(int i) => ring[i]; P High(int i) => ring[2 * nw + nh - i]; P Right(int j) => ring[nw + j]; P Left(int j) => ring[(2 * nw + 2 * nh - j) % ring.Length];
        P V(int i, int j)
        {
            if (j == 0) return Low(i); if (j == nh) return High(i); if (i == 0) return Left(j); if (i == nw) return Right(j);
            double a = (double)i / nw, b = (double)j / nh;
            return (1 - b) * Low(i) + b * High(i) + (1 - a) * Left(j) + a * Right(j) - ((1 - a) * (1 - b) * Low(0) + a * (1 - b) * Low(nw) + (1 - a) * b * High(0) + a * b * High(nw));
        }
        for (var i = 0; i < nw; i++) for (var j = 0; j < nh; j++) made.Add(([V(i, j), V(i + 1, j), V(i + 1, j + 1), V(i, j + 1)], t));
    }
}
