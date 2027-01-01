namespace CsiProMax.Model;

/// <summary>
/// SAP2000's curved frame of the type "Circular Arc - 3rd Point Coords" (Edit > Edit Lines > Edit Curved Frame Geometry):
/// the arc from joint I to joint J through a third point in global coordinates, cut into a number of straight segments.
/// Learnt from SAP2000 26.3's own save sap-kinds-am V01 (Ahmed's PC, 2026-12-06): frame 1002 of the pile model through
/// (26.25, 28.805, 20), 10 segments, the form's default. SAP2000 keeps the segments' 11 points, equally spaced in angle
/// along the arc (both ends included), and the frame's length as the sum of the segments (0.5130951 m, the form's Curve
/// Length 0.5131), not the true arc. The Engine keeps such a curve in <see cref="StructuralModel.Curves"/> with this type,
/// its points [I, J, third point] and Extra ["NUMSEGS", n].
/// The two other types are from P1 (Ahmed's PC, 2026-12-12), frames 1002 and 1003: a circular arc by its radius and a point its
/// plane passes through, on the side of its centre (Extra ["NUMSEGS", n, "RADIUS", r]), and a parabola through a third point.
/// </summary>
public static class SapCurve
{
    /// <summary>SAP2000 26.3's words for its curve types.</summary>
    public const string CircularArc3rdPoint = "Circular Arc - 3rd Point Coords", PlanarRadius = "Circular Arc - Planar Point & Radius", Parabola = "Parabolic Arc - 3rd Point Coords";

    /// <summary>The form's Line Object Type of a frame with no curve: what set_curve takes to make a curved frame straight again.</summary>
    public const string Straight = "Straight Frame";

    /// <summary>The number of segments SAP2000's form gives a new curve (V01: Number of Linear Segments 10).</summary>
    public const int DefaultSegments = 10;

    /// <summary>SAP2000 26.3's curve types and the whole number its record keeps for each (V01 2, P1 3 and 5).</summary>
    public static readonly (string Name, long Code)[] Types = [(CircularArc3rdPoint, 2), (PlanarRadius, 3), (Parabola, 5)];

    /// <summary>A curve type in SAP2000's own writing, or null when it has no such type.</summary>
    public static string? Type(string type) => Types.FirstOrDefault(t => t.Name.Equals(type.Trim(), StringComparison.OrdinalIgnoreCase)).Name;

    /// <summary>The radius of a curve given by one (RADIUS in its Extra), or null.</summary>
    public static double? Radius(CurveData c)
    {
        var k = c.Extra.IndexOf("RADIUS");
        return k >= 0 && k + 1 < c.Extra.Count && double.TryParse(c.Extra[k + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var r) ? r : null;
    }

    /// <summary>The points of a curve the Engine keeps, by its type.</summary>
    public static List<double[]> Points(CurveData c) => Points(c.Type, c.Points[0], c.Points[2], c.Points[1], Segments(c), Radius(c) ?? 0);

    /// <summary>The points of a curve of any of the three types.</summary>
    public static List<double[]> Points(string type, double[] i, double[] third, double[] j, int segments, double radius)
    {
        if (segments < 1) throw new ArgumentException("A curved frame has one segment or more.");
        var a = Sub(third, i); var b = Sub(j, i); var bb = Dot(b, b);
        if (type == Parabola)
        {
            // The quadratic through I, the third point and J, its points equally spaced in the parameter that has the third point
            // where it stands along the chord, a.b / b.b (a from I to it, b from I to J): F9's PB-1 and PB-2, F1a's CV-PAR and S1c,
            // 2026-12-22. A curve level throughout has it at a.a / a.b instead (P1's 1003, the one level save).
            var n = Cross(a, b);
            var level = Math.Abs(a[2]) + Math.Abs(b[2]) < 1e-9 * Math.Sqrt(bb);
            var at = level ? Dot(a, a) / Dot(a, b) : Dot(a, b) / bb;
            if (!(Dot(n, n) > 1e-18 * Dot(a, a) * bb) || !(at > 0 && at < 1)) throw new ArgumentException("The third point does not give a parabola between the frame's ends: it is on the frame's own line, or too far from its middle for the frame's length.");
            var c2 = Scale(Sub(a, Scale(b, at)), 1 / (at * at - at));
            var c1 = Sub(b, c2);
            return [.. Enumerable.Range(0, segments + 1).Select(k => k == segments ? j : Add(i, Add(Scale(c1, (double)k / segments), Scale(c2, (double)k / segments * k / segments))))];
        }
        if (type != PlanarRadius) return Points(i, third, j, segments);
        // P1's 1002: the shorter arc of that radius, its centre on the side of the point given.
        var chord = Math.Sqrt(bb);
        var side = Sub(a, Scale(b, Dot(a, b) / bb));
        var ss = Math.Sqrt(Dot(side, side));
        if (!(bb > 0) || !(ss > 1e-9 * chord)) throw new ArgumentException("The point given is on the frame's own line: it gives no plane for the arc.");
        if (!(radius > chord / 2)) throw new ArgumentException("The radius is more than half the distance between the frame's ends.");
        var up = Scale(side, 1 / ss);
        var c = Add(Add(i, Scale(b, 0.5)), Scale(up, Math.Sqrt(radius * radius - bb / 4)));
        var along = Scale(b, 1 / chord);
        var half = Math.Asin(chord / 2 / radius);
        return [.. Enumerable.Range(0, segments + 1).Select(k => -half + 2 * half * k / segments).Select(t => Add(c, Add(Scale(along, radius * Math.Sin(t)), Scale(up, -radius * Math.Cos(t)))))];
    }

    /// <summary>A place along a circular curve of either type, as a share of its arc.</summary>
    public static double[] At(CurveData c, double t)
    {
        var (i, j) = (c.Points[0], c.Points[1]);
        if (t <= 0) return i;
        if (t >= 1) return j;
        var third = c.Type == PlanarRadius ? Points(c.Type, i, c.Points[2], j, 2, Radius(c) ?? 0)[1] : c.Points[2];
        return Points(i, third, j, [0, t, 1])[1];
    }

    /// <summary>The part of a circular curve between two places along it: an arc of the same circle through its own middle, cut into its share
    /// of the segments.</summary>
    public static CurveData Part(CurveData c, string label, string story, double from, double to) => new()
    {
        Kind = c.Kind, Label = label, Story = story, Type = CircularArc3rdPoint, Points = [At(c, from), At(c, to), At(c, (from + to) / 2)],
        Extra = ["NUMSEGS", Math.Max(1, (int)Math.Round(Segments(c) * (to - from))).ToString(System.Globalization.CultureInfo.InvariantCulture)],
    };

    /// <summary>The curve's segments (NUMSEGS in its Extra), the default when it has none.</summary>
    public static int Segments(CurveData c)
    {
        var k = c.Extra.IndexOf("NUMSEGS");
        return k >= 0 && k + 1 < c.Extra.Count && int.TryParse(c.Extra[k + 1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : DefaultSegments;
    }

    /// <summary>The arc's points from <paramref name="i"/> to <paramref name="j"/> through <paramref name="third"/>, each
    /// [x, y, z]: <paramref name="segments"/> + 1 of them, equally spaced in angle. Throws when the three points are in one line.</summary>
    public static List<double[]> Points(double[] i, double[] third, double[] j, int segments) =>
        segments < 1 ? throw new ArgumentException("A curved frame has one segment or more.") : Points(i, third, j, [.. Enumerable.Range(0, segments + 1).Select(k => (double)k / segments)]);

    private static List<double[]> Points(double[] i, double[] third, double[] j, double[] places)
    {
        var a = Sub(third, i); var b = Sub(j, i); var n = Cross(a, b);
        var nn = Dot(n, n);
        if (!(nn > 1e-18 * Dot(a, a) * Dot(b, b)) || Dot(b, b) == 0) throw new ArgumentException("The third point is on the straight line between the frame's ends: that is a straight frame.");
        // The circle's centre through the three points, its plane's axes u (towards I) and v, and J's angle from I the way
        // that passes the third point (I, third, J go round the normal a x b in that order).
        var c = Add(i, Scale(Add(Scale(Cross(n, a), Dot(b, b)), Scale(Cross(b, n), Dot(a, a))), 1 / (2 * nn)));
        var r = Math.Sqrt(Dot(Sub(i, c), Sub(i, c)));
        var u = Scale(Sub(i, c), 1 / r);
        var v = Cross(Scale(n, 1 / Math.Sqrt(nn)), u);
        var dj = Sub(j, c);
        var sweep = Math.Atan2(Dot(dj, v), Dot(dj, u));
        if (sweep < 0) sweep += 2 * Math.PI;
        var list = new List<double[]>(places.Length);
        foreach (var place in places)
        {
            var t = sweep * place;
            list.Add(Add(c, Add(Scale(u, r * Math.Cos(t)), Scale(v, r * Math.Sin(t)))));
        }
        return list;
    }

    /// <summary>The length SAP2000 keeps for the frame: the sum of its segments.</summary>
    public static double Length(IReadOnlyList<double[]> points)
    {
        var len = 0.0;
        for (var k = 1; k < points.Count; k++) { var d = Sub(points[k], points[k - 1]); len += Math.Sqrt(Dot(d, d)); }
        return len;
    }

    static double[] Sub(double[] p, double[] q) => [p[0] - q[0], p[1] - q[1], p[2] - q[2]];
    static double[] Add(double[] p, double[] q) => [p[0] + q[0], p[1] + q[1], p[2] + q[2]];
    static double[] Scale(double[] p, double s) => [p[0] * s, p[1] * s, p[2] * s];
    static double Dot(double[] p, double[] q) => p[0] * q[0] + p[1] * q[1] + p[2] * q[2];
    static double[] Cross(double[] p, double[] q) => [p[1] * q[2] - p[2] * q[1], p[2] * q[0] - p[0] * q[2], p[0] * q[1] - p[1] * q[0]];
}
