namespace CsiProMax.ProgramFiles;

/// <summary>
/// Frame forces from the joint displacements ETABS solved for (Ahmed 2026-12-23): each element's stiffness times its
/// end displacements, less what its own loads give with its ends held, then along its stations. The element is the
/// one ETABS uses, as Structa's author worked it out (structa engine/src/analysis.rs, used with his permission, see
/// src/EtabsY.Reader/NOTICE.md): bending with shear deformation, and, for a load case that starts from a P-delta case,
/// that case's axial force in the stiffness and in the moments along the element.
///
/// Set against ETABS 23.2 on Ahmed's model, 28,000 to 57,000 rows a load case, dead, ceiling, steel, wind (12 steps),
/// temperature and a mode: every value within 3.4e-6 of the load case's largest.
/// </summary>
public sealed class SolvedFrames
{
    private readonly SolvedMembers _m;
    private readonly double[] _axial;

    /// <summary>The frames of a model and the axial force (tension positive) each has in the P-delta case the load case starts from, by its place in the file; none for 0.</summary>
    public SolvedFrames(SolvedMembers members, double[]? axial = null) { _m = members; _axial = axial ?? []; }

    /// <summary>The four Gauss points: exact for a load that varies along a line times the element's shapes.</summary>
    private static readonly double[] GaussAt = [-0.8611363115940526, -0.3399810435848563, 0.3399810435848563, 0.8611363115940526];
    private static readonly double[] GaussW = [0.3478548451374538, 0.6521451548625461, 0.6521451548625461, 0.3478548451374538];

    /// <summary>An element's length and local axes (rows 1, 2 and 3): axis 2 points up, or to +X on a vertical element, turned by its angle.</summary>
    public static double Axes(SolvedMembers m, SolvedMembers.Frame f, Span<double> r)
    {
        double dx = m.Xyz[3 * f.J] - m.Xyz[3 * f.I], dy = m.Xyz[3 * f.J + 1] - m.Xyz[3 * f.I + 1], dz = m.Xyz[3 * f.J + 2] - m.Xyz[3 * f.I + 2];
        var l = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        dx /= l; dy /= l; dz /= l;
        double ux = 0, uz = 1;
        if (Math.Sqrt(dx * dx + dy * dy) < 1e-3) { ux = 1; uz = 0; }
        var dot = dx * ux + dz * uz;
        double ax = ux - dx * dot, ay = -dy * dot, az = uz - dz * dot;
        var n = Math.Sqrt(ax * ax + ay * ay + az * az);
        ax /= n; ay /= n; az /= n;
        double bx = dy * az - dz * ay, by = dz * ax - dx * az, bz = dx * ay - dy * ax;
        var (s, c) = Math.SinCos(f.Angle * Math.PI / 180);
        r[0] = dx; r[1] = dy; r[2] = dz;
        r[3] = ax * c + bx * s; r[4] = ay * c + by * s; r[5] = az * c + bz * s;
        r[6] = bx * c - ax * s; r[7] = by * c - ay * s; r[8] = bz * c - az * s;
        return l;
    }

    /// <summary>The element's deflection shapes with shear deformation (deflection and slope of each end) at a fraction of its length.</summary>
    private static void Shapes(double x, double l, double p, Span<double> h)
    {
        double c = 1 / (1 + p), x2 = x * x, x3 = x2 * x;
        h[0] = c * (1 - 3 * x2 + 2 * x3 + p * (1 - x));
        h[1] = c * l * (x - 2 * x2 + x3 + 0.5 * p * (x - x2));
        h[2] = c * (3 * x2 - 2 * x3 + p * x);
        h[3] = c * l * (-x2 + x3 - 0.5 * p * (x - x2));
    }

    /// <summary>End forces of bending in one plane: (stiffness + axial force's part) x (deflection, slope, deflection, slope).</summary>
    private static void Bend(double ei, double p, double l, double n, ReadOnlySpan<double> v, Span<double> f)
    {
        double c = ei / (l * l * l * (1 + p)), g = n / (l * (1 + p) * (1 + p));
        double a = 12 * c + g * (1.2 + 2 * p + p * p), b = 6 * c * l + g * l / 10;
        double d = (4 + p) * c * l * l + g * l * l * (2.0 / 15 + p / 6 + p * p / 12), e = (2 - p) * c * l * l - g * l * l * (1.0 / 30 + p / 6 + p * p / 12);
        f[0] = a * (v[0] - v[2]) + b * (v[1] + v[3]);
        f[2] = -f[0];
        f[1] = b * (v[0] - v[2]) + d * v[1] + e * v[3];
        f[3] = b * (v[0] - v[2]) + e * v[1] + d * v[3];
    }

    private static double Dot(ReadOnlySpan<double> a, ReadOnlySpan<double> b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];

    /// <summary>A load along part of the element: forces and moment about axis 1 per length, in its axes, from fraction A to B.</summary>
    private readonly record struct Piece(double A, double B, double V0, double V1, double F1, double F2, double F3, double M1);

    /// <summary>
    /// One element's P, V2, V3, T, M2 and M3 at its stations (distances from joint I as the program lists them, up to
    /// the end of its clear length), and the forces and moments it puts on its two joints, in global axes. False when the element is not one to work out.
    /// </summary>
    /// <param name="at">The element's place in <see cref="SolvedMembers.Frames"/>.</param>
    /// <param name="u">The joints' displacements (six each), in the file's order.</param>
    /// <param name="factors">The load case's scale factor for each load pattern.</param>
    public bool Work(int at, double[][] u, double[] factors, ReadOnlySpan<double> stations, Span<double> rows, Span<double> joints)
    {
        var (index, el) = _m.Frames[at];
        if (el.Why is not null) return false;
        var s = _m.Sections[el.Section];
        var mat = _m.Materials[s.Material];
        Span<double> r = stackalloc double[9];
        var l = Axes(_m, el, r);
        if (!(l > 0)) return false;
        double phi2 = 12 * mat.E * s.I33 / (mat.G * s.As2 * l * l), phi3 = 12 * mat.E * s.I22 / (mat.G * s.As3 * l * l);
        var n = index < _axial.Length ? _axial[index] : 0;

        Span<double> e = stackalloc double[12]; // end displacements in local axes
        double[] ui = u[el.I], uj = u[el.J];
        for (var k = 0; k < 3; k++)
        {
            var axis = r.Slice(3 * k, 3);
            e[k] = Dot(axis, ui); e[3 + k] = Dot(axis, ui.AsSpan(3)); e[6 + k] = Dot(axis, uj); e[9 + k] = Dot(axis, uj.AsSpan(3));
        }
        double p1 = mat.E * s.A / l * (e[6] - e[0]), t1 = mat.G * s.J / l * (e[9] - e[3]);
        double p0 = -p1, t0 = -t1;
        Span<double> v = [e[1], e[5], e[7], e[11]], w = [e[2], -e[4], e[8], -e[10]];
        Span<double> fv = stackalloc double[4], fw = stackalloc double[4], h = stackalloc double[4];
        Bend(mat.E * s.I33, phi2, l, n, v, fv);
        Bend(mat.E * s.I22, phi3, l, n, w, fw);

        List<Piece>? pieces = null;
        foreach (var load in el.Loads)
        {
            var z = factors[load.Pattern];
            if (z == 0) continue;
            switch (load.Kind)
            {
                case SolvedMembers.LoadKind.Temperature:
                    var held = mat.E * s.A * mat.Alpha * load.Values[0] * z;
                    p0 += held; p1 -= held;
                    break;
                case SolvedMembers.LoadKind.SelfWeight:
                    // a beam weighs over its clear length only, never taken as less than 1% of its length; a column over all of it
                    double a = 0, b = 1;
                    if (el.Beam)
                    {
                        double oi = el.OffsetI / l, oj = el.OffsetJ / l;
                        if (oi + oj > 0.99) { var k = 0.99 / (oi + oj); oi *= k; oj *= k; }
                        a = oi; b = 1 - oj;
                    }
                    var q = load.Values[0] * s.WeightPerLength * z;
                    (pieces ??= []).Add(new(a, b, 1, 1, r[2] * q, r[5] * q, r[8] * q, 0));
                    break;
                default:
                    double f1 = 0, f2 = 0, f3 = 0, m1 = 0;
                    if (load.Kind == SolvedMembers.LoadKind.Moment) m1 = z;
                    else if (load.Global) { f1 = r[load.Axis] * z; f2 = r[3 + load.Axis] * z; f3 = r[6 + load.Axis] * z; }
                    else if (load.Axis == 0) f1 = z;
                    else if (load.Axis == 1) f2 = z;
                    else f3 = z;
                    for (var k = 0; k + 1 < load.At.Length; k++)
                        if (load.At[k + 1] > load.At[k]) (pieces ??= []).Add(new(load.At[k], load.At[k + 1], load.Values[k], load.Values[k + 1], f1, f2, f3, m1));
                    break;
            }
        }
        // what the loads give with the ends held
        if (pieces is not null)
            foreach (var c in pieces)
                for (var g = 0; g < 4; g++)
                {
                    double t = (GaussAt[g] + 1) / 2, x = c.A + (c.B - c.A) * t, q = (c.V0 + (c.V1 - c.V0) * t) * (c.B - c.A) * l * GaussW[g] / 2;
                    p0 -= c.F1 * q * (1 - x); p1 -= c.F1 * q * x;
                    t0 -= c.M1 * q * (1 - x); t1 -= c.M1 * q * x;
                    Shapes(x, l, phi2, h);
                    for (var k = 0; k < 4; k++) fv[k] -= h[k] * c.F2 * q;
                    Shapes(x, l, phi3, h);
                    for (var k = 0; k < 4; k++) fw[k] -= h[k] * c.F3 * q;
                }

        // ETABS lists the stations of a frame cut by the mesh along a length a little other than the elements' own (where
        // the mesh joins pieces millimetres long), and works them out at the same part of the element's own length.
        var listed = stations.Length > 0 ? stations[^1] + el.OffsetJ : 0;
        var stretch = listed > 0 ? l / listed : 1;
        for (var k = 0; k < stations.Length; k++)
        {
            var x = stations[k] * stretch;
            double p = -p0, v2 = -fv[0], v3 = -fw[0], t = -t0, m2 = -fw[1] + fw[0] * x, m3 = -fv[1] + fv[0] * x;
            if (n != 0)
            {
                Shapes(x / l, l, phi3, h);
                m2 += n * (h[0] * w[0] + h[1] * w[1] + h[2] * w[2] + h[3] * w[3] - w[0]);
                Shapes(x / l, l, phi2, h);
                m3 += n * (h[0] * v[0] + h[1] * v[1] + h[2] * v[2] + h[3] * v[3] - v[0]);
            }
            if (pieces is not null)
                foreach (var c in pieces)
                {
                    double from = c.A * l, len = Math.Min(c.B * l, x) - from;
                    if (len <= 0) continue;
                    var end = c.V0 + (c.V1 - c.V0) * len / ((c.B - c.A) * l);
                    double sum = (c.V0 + end) / 2 * len, arm = c.V0 * len * (x - from - len / 2) + (end - c.V0) / 2 * len * (x - from - 2 * len / 3);
                    p -= c.F1 * sum; v2 -= c.F2 * sum; v3 -= c.F3 * sum; t -= c.M1 * sum;
                    m2 += c.F3 * arm; m3 += c.F2 * arm;
                }
            var o = rows.Slice(6 * k, 6);
            o[0] = p; o[1] = v2; o[2] = v3; o[3] = t; o[4] = m2; o[5] = m3;
        }

        if (joints.Length < 12) return true;
        ReadOnlySpan<double> local = [p0, fv[0], fw[0], t0, -fw[1], fv[1], p1, fv[2], fw[2], t1, -fw[3], fv[3]];
        for (var part = 0; part < 4; part++)
            for (var a = 0; a < 3; a++)
                joints[3 * part + a] = r[a] * local[3 * part] + r[3 + a] * local[3 * part + 1] + r[6 + a] * local[3 * part + 2];
        return true;
    }
}
