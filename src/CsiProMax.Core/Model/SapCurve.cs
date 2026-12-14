namespace CsiProMax.Model;

/// <summary>
/// SAP2000's curved frame of the type "Circular Arc - 3rd Point Coords" (Edit > Edit Lines > Edit Curved Frame Geometry):
/// the arc from joint I to joint J through a third point in global coordinates, cut into a number of straight segments.
/// Learnt from SAP2000 26.3's own save sap-kinds-am V01 (Ahmed's PC, 2026-12-06): frame 1002 of the pile model through
/// (26.25, 28.805, 20), 10 segments, the form's default. SAP2000 keeps the segments' 11 points, equally spaced in angle
/// along the arc (both ends included), and the frame's length as the sum of the segments (0.5130951 m, the form's Curve
/// Length 0.5131), not the true arc. The Engine keeps such a curve in <see cref="StructuralModel.Curves"/> with this type,
/// its points [I, J, third point] and Extra ["NUMSEGS", n].
/// </summary>
public static class SapCurve
{
    /// <summary>SAP2000 26.3's word for the one curve type a save shows.</summary>
    public const string CircularArc3rdPoint = "Circular Arc - 3rd Point Coords";

    /// <summary>The number of segments SAP2000's form gives a new curve (V01: Number of Linear Segments 10).</summary>
    public const int DefaultSegments = 10;

    /// <summary>SAP2000 26.3's other curve types (its FRAME CURVE DATA table help): no save shows their records yet.</summary>
    public static readonly string[] NotSaved = ["Circular Arc - Planar Point & Radius", "Parabolic Arc - 3rd Point Coords"];

    /// <summary>The curve's segments (NUMSEGS in its Extra), the default when it has none.</summary>
    public static int Segments(CurveData c)
    {
        var k = c.Extra.IndexOf("NUMSEGS");
        return k >= 0 && k + 1 < c.Extra.Count && int.TryParse(c.Extra[k + 1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : DefaultSegments;
    }

    /// <summary>The arc's points from <paramref name="i"/> to <paramref name="j"/> through <paramref name="third"/>, each
    /// [x, y, z]: <paramref name="segments"/> + 1 of them, equally spaced in angle. Throws when the three points are in one line.</summary>
    public static List<double[]> Points(double[] i, double[] third, double[] j, int segments)
    {
        if (segments < 1) throw new ArgumentException("A curved frame has one segment or more.");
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
        var list = new List<double[]>(segments + 1);
        for (var k = 0; k <= segments; k++)
        {
            var t = sweep * k / segments;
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
