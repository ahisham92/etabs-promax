namespace CsiProMax.ProgramFiles;

/// <summary>
/// Slab and wall forces from the joint displacements ETABS solved for (Ahmed 2026-12-23), at each corner of each shell
/// element in its own axes: F11, F22, F12, M11, M22, M12, V13 and V23. The element is ETABS's thin shell, as Structa's
/// author worked it out (structa engine/src/shell.rs, used with his permission, see docs/CREDITS.md): a
/// membrane with drilling rotations and a plate without shear deformation, both with mid-side points tied to the
/// corners; forces at the inner points carried out to the corners; shears from the slope of the moments.
///
/// Set against ETABS 23.2 on Ahmed's model, 467,854 rows a load case, dead, ceiling, steel, wind (12 steps) and
/// temperature: every value within about 1e-6 of the load case's largest, except one sliver of 120,365 elements.
/// SAP2000 26.3 has the same element, without the ties at a wall's framed corners (<paramref name="ties"/> false), exact
/// to 1e-12 on a small model of our own (2026-12-23).
/// </summary>
/// <param name="members">The analysis model's own records.</param>
/// <param name="ties">Whether a wall's corner is held to a frame that ends at it, as ETABS does (<see cref="Ties"/>).</param>
/// <param name="thick">Which way a thick shell's bending is worked out (<see cref="ThickPlate"/>).</param>
public sealed class SolvedShells(SolvedMembers members, bool ties = true, ThickPlate.Way thick = ThickPlate.Way.Plain)
{
    private const double G2 = 0.5773502691896258;
    internal static readonly double[] CornerX = [-1, 1, 1, -1], CornerY = [-1, -1, 1, 1];
    internal static readonly double[] QuadX = [-G2, -G2, G2, G2], QuadY = [-G2, G2, -G2, G2];
    internal static readonly double[] TriX = [0.5, 0.5, 0], TriY = [0, 0.5, 0.5];
    private static readonly double[] TriCornerX = [0, 1, 0], TriCornerY = [0, 0, 1];

    /// <summary>The slopes, in the element's own coordinates, of the straight shapes (corners) and the curved ones (corners, then mid-sides).</summary>
    internal static void Slopes(int n, double x, double y, Span<double> lx, Span<double> ly, Span<double> qx, Span<double> qy)
    {
        if (n == 4)
        {
            for (var k = 0; k < 4; k++)
            {
                double a = CornerX[k], b = CornerY[k];
                lx[k] = 0.25 * a * (1 + b * y); ly[k] = 0.25 * b * (1 + a * x);
                qx[k] = lx[k] * (2 * a * x + b * y); qy[k] = ly[k] * (a * x + 2 * b * y);
            }
            qx[4] = -x * (1 - y); qy[4] = -0.5 * (1 - x * x);
            qx[5] = 0.5 * (1 - y * y); qy[5] = -y * (1 + x);
            qx[6] = -x * (1 + y); qy[6] = 0.5 * (1 - x * x);
            qx[7] = -0.5 * (1 - y * y); qy[7] = -y * (1 - x);
            return;
        }
        ReadOnlySpan<double> f = [1 - x - y, x, y];
        lx[0] = -1; lx[1] = 1; lx[2] = 0; ly[0] = -1; ly[1] = 0; ly[2] = 1;
        for (var k = 0; k < 3; k++)
        {
            var j = (k + 1) % 3;
            qx[k] = (4 * f[k] - 1) * lx[k]; qy[k] = (4 * f[k] - 1) * ly[k];
            qx[3 + k] = 4 * (lx[k] * f[j] + f[k] * lx[j]); qy[3 + k] = 4 * (ly[k] * f[j] + f[k] * ly[j]);
        }
    }

    /// <summary>How much of each inner point's value a place takes, with its slopes.</summary>
    private static void Spread(int n, double x, double y, Span<double> v, Span<double> dx, Span<double> dy)
    {
        if (n == 4)
        {
            for (var k = 0; k < 4; k++)
            {
                double sx = Math.Sign(QuadX[k]) / G2, sy = Math.Sign(QuadY[k]) / G2, a = 1 + sx * x, b = 1 + sy * y;
                v[k] = 0.25 * a * b; dx[k] = 0.25 * sx * b; dy[k] = 0.25 * a * sy;
            }
            return;
        }
        v[0] = 1 - 2 * y; dx[0] = 0; dy[0] = -2;
        v[1] = -1 + 2 * x + 2 * y; dx[1] = 2; dy[1] = 2;
        v[2] = 1 - 2 * x; dx[2] = -2; dy[2] = 0;
    }

    /// <summary>A 2 x 2 tensor (11, 22, 12) turned into other axes.</summary>
    private static void Turn(ReadOnlySpan<double> q, double a, double b, double c, double sign, Span<double> o)
    {
        o[0] = sign * (q[0] * q[0] * a + 2 * q[0] * q[1] * c + q[1] * q[1] * b);
        o[1] = sign * (q[2] * q[2] * a + 2 * q[2] * q[3] * c + q[3] * q[3] * b);
        o[2] = sign * (q[0] * q[2] * a + (q[0] * q[3] + q[1] * q[2]) * c + q[1] * q[3] * b);
    }

    /// <summary>
    /// The element's own plane (axes 1, 2 and 3 as rows), its corners in it and how far each corner lies off it (a
    /// quadrilateral a little out of flat); false when it has no area.
    /// </summary>
    /// <summary>
    /// What an element would stretch (11, 22, 12) and bend (11, 22, 12) by if nothing held it, along the axes it is worked out in: what it is warmed by and the strains given to it, where
    /// they are even over it. Those that change from corner to corner by a joint pattern are in <paramref name="uneven"/>, six for each corner. False when it has a load not known.
    /// </summary>
    private static bool Free(SolvedMembers.Shell el, ReadOnlySpan<double> r, in SolvedMembers.Material mat, double[] factors, Span<double> free, Span<double> uneven, out bool some)
    {
        some = false;
        free.Clear(); uneven.Clear();
        Span<double> q = stackalloc double[4];
        ReadOnlySpan<double> ax = el.Axes ?? Global;
        // along its own axes turned into the plane it is worked out in, whole: one tilted by uneven offsets loses nothing of them (KO of RSK4, SAP2000 26.3, 2027-01-01)
        q[0] = ax[6] * r[6] + ax[7] * r[7] + ax[8] * r[8] < 0 ? -1 : 1; q[1] = 0; q[2] = 0; q[3] = 1;
        foreach (var t in el.Loads)
        {
            var z = factors[t.Pattern];
            if (z == 0) continue;
            if (t.Kind == SolvedMembers.LoadKind.Unknown) return false;
            if (t.Kind == SolvedMembers.LoadKind.Temperature)
            {
                var on = t.Values.Length == 1 ? free : uneven; some |= t.Values.Length > 1;
                for (var k = 0; k < t.Values.Length; k++) { var e = z * t.Values[k]; on[6 * k] += e * mat.Alpha; on[6 * k + 1] += e * mat.Alpha2; on[6 * k + 2] += e * mat.AlphaS; }
            }
            else if (t.Kind == SolvedMembers.LoadKind.Strained)
            {
                int from = t.Axis / 3 * 3, way = t.Axis % 3;
                double a = way == 0 ? 1 : 0, b = way == 1 ? 1 : 0, c = way == 2 ? 0.5 : 0;
                double x = a * q[0] * q[0] + b * q[2] * q[2] + 2 * c * q[0] * q[2], y = a * q[1] * q[1] + b * q[3] * q[3] + 2 * c * q[1] * q[3], s = 2 * (a * q[0] * q[1] + b * q[2] * q[3] + c * (q[0] * q[3] + q[1] * q[2]));
                var turned = from == 3 ? z * Math.Sign(ax[6] * r[6] + ax[7] * r[7] + ax[8] * r[8]) : z;
                var on = t.Values.Length == 1 ? free : uneven; some |= t.Values.Length > 1;
                for (var k = 0; k < t.Values.Length; k++) { var e = turned * t.Values[k]; on[6 * k + from] += e * x; on[6 * k + from + 1] += e * y; on[6 * k + from + 2] += e * s; }
            }
        }
        return true;
    }

    /// <summary>
    /// The same of a layered one, whose layers each stretch by their own material: twelve numbers (<see cref="SolvedLayers.Given"/>), even over it, and those of each corner that are not.
    /// </summary>
    private static bool Given(SolvedMembers.Shell el, ReadOnlySpan<double> r, double[] factors, Span<double> even, Span<double> each, out bool some)
    {
        some = false; even.Clear(); each.Clear();
        ReadOnlySpan<double> ax = el.Axes ?? Global;
        double side = Math.Sign(ax[6] * r[6] + ax[7] * r[7] + ax[8] * r[8]), cos = side < 0 ? -1 : 1;
        Span<double> q = [cos, 0, 0, 1];
        foreach (var t in el.Loads)
        {
            var z = factors[t.Pattern];
            if (z == 0) continue;
            if (t.Kind == SolvedMembers.LoadKind.Unknown) return false;
            if (t.Kind is not (SolvedMembers.LoadKind.Temperature or SolvedMembers.LoadKind.Strained)) continue;
            var on = t.Values.Length == 1 ? even : each; some |= t.Values.Length > 1;
            for (var k = 0; k < t.Values.Length; k++)
            {
                var e = z * t.Values[k]; var o = on.Slice(SolvedLayers.Given * k, SolvedLayers.Given);
                if (t.Kind == SolvedMembers.LoadKind.Temperature) { if (t.Axis == 3) for (var a3 = 1; a3 < 4; a3++) o[a3] += side * e; else o[0] += e; continue; }
                if (t.Axis > 5) { o[4 + t.Axis] += (t.Axis == 6 ? cos : 1) * side * e; continue; } // (a shear across)
                int from = t.Axis / 3 * 3, way = t.Axis % 3;
                double a = way == 0 ? 1 : 0, b = way == 1 ? 1 : 0, c = way == 2 ? 0.5 : 0;
                if (from == 3) e *= side;
                o[4 + from] += e * (a * q[0] * q[0] + b * q[2] * q[2] + 2 * c * q[0] * q[2]); o[5 + from] += e * (a * q[1] * q[1] + b * q[3] * q[3] + 2 * c * q[1] * q[3]);
                o[6 + from] += e * 2 * (a * q[0] * q[1] + b * q[2] * q[3] + c * (q[0] * q[3] + q[1] * q[2]));
            }
        }
        return true;
    }

    /// <summary>What an element is warmed and strained by, of a plain one and of a layered one, and how far its corners go for what is not even over it.</summary>
    private bool Loosed(SolvedMembers.Shell el, ReadOnlySpan<double> r, ReadOnlySpan<double> xy, SolvedMembers.ShellSection sec, SolvedMembers.Material mat, double[] factors, Span<double> free, Span<double> given, Span<double> each, Span<double> gone, out bool some, bool listed = false, Span<double> more = default)
    {
        var n = el.Joints.Length;
        if (sec.Layers is { } layers)
        {
            free.Clear(); gone.Clear();
            if (!Given(el, r, factors, given, each, out some)) return false;
            if (!some) return true;
            if (Nonlinear && listed) return SolvedLayers.Turned(n, xy, each);
            Span<double> goes = stackalloc double[4 * SolvedLayers.Given];
            goes.Clear();
            // (in a nonlinear case what is uneven in the plane, and a shear across, is taken at each point as it is there; the joints' forces of three corners take its mean: N_ cases of RS27)
            for (var k = 0; k < SolvedLayers.Given * n; k++) if (!Nonlinear || n == 3 || k % SolvedLayers.Given is 1 or 2 or 3 or 7 or 8 or 9) { goes[k] = each[k]; each[k] = 0; }
            if (!SolvedLayers.Goes(members, layers, n, xy, goes, gone)) return false;
            return true;
        }
        each.Clear();
        Span<double> uneven = stackalloc double[24];
        if (!Free(el, r, mat, factors, free, uneven, out some)) return false;
        // in a nonlinear case SAP2000's joint forces have what bends a thick shell in another way than its linear cases (ThickPlate.Held), an even bending too; the forces inside
        // are its linear cases'. Three corners: as in its linear cases (RS31, 26.3, 2027-01-02)
        if (Nonlinear && !listed && sec.Thick && n == 4 && !more.IsEmpty)
            for (var a = 3; a < 6; a++)
            {
                if (free[a] == 0) continue;
                for (var k = 0; k < n; k++) uneven[6 * k + a] += free[a];
                free[a] = 0; some = true;
            }
        return !some || Goes(n, xy, sec, mat, uneven, gone, listed, more);
    }

    internal static double Shape(int n, int k, double x, double y) => n == 4 ? 0.25 * (1 + CornerX[k] * x) * (1 + CornerY[k] * y) : k == 0 ? 1 - x - y : k == 1 ? x : y;

    private bool Plane(SolvedMembers.Shell el, Span<double> r, Span<double> xy, Span<double> off)
    {
        var n = el.Joints.Length;
        var xyz = members.Xyz;
        Span<double> p = stackalloc double[12];
        for (var k = 0; k < n; k++) for (var a = 0; a < 3; a++) p[3 * k + a] = xyz[3 * el.Joints[k] + a] + (el.Away?[3 * k + a] ?? 0);
        Span<double> e2 = stackalloc double[3], d1 = stackalloc double[3], d2 = stackalloc double[3];
        for (var a = 0; a < 3; a++)
        {
            d1[a] = n == 4 ? p[6 + a] - p[a] : p[3 + a] - p[a];
            d2[a] = n == 4 ? p[9 + a] - p[3 + a] : p[6 + a] - p[a];
        }
        double n1 = d1[1] * d2[2] - d1[2] * d2[1], n2 = d1[2] * d2[0] - d1[0] * d2[2], n3 = d1[0] * d2[1] - d1[1] * d2[0];
        var len = Math.Sqrt(n1 * n1 + n2 * n2 + n3 * n3);
        if (!(len > 0)) return false;
        r[6] = n1 / len; r[7] = n2 / len; r[8] = n3 / len;
        // Its axes are the element's own, laid in its plane: the stiffness modifiers lie along them (SAP2000 26.3, TS1, 2026-12-24).
        ReadOnlySpan<double> own = el.Axes ?? Global;
        var dot = own[3] * r[6] + own[4] * r[7] + own[5] * r[8];
        for (var a = 0; a < 3; a++) e2[a] = own[3 + a] - r[6 + a] * dot;
        len = Math.Sqrt(e2[0] * e2[0] + e2[1] * e2[1] + e2[2] * e2[2]);
        if (!(len > 1e-6)) return false;
        for (var a = 0; a < 3; a++) r[3 + a] = e2[a] / len;
        r[0] = r[4] * r[8] - r[5] * r[7]; r[1] = r[5] * r[6] - r[3] * r[8]; r[2] = r[3] * r[7] - r[4] * r[6];
        Span<double> c = stackalloc double[3];
        for (var a = 0; a < 3; a++) { for (var k = 0; k < n; k++) c[a] += p[3 * k + a]; c[a] /= n; }
        for (var k = 0; k < n; k++)
            for (var i = 0; i < 2; i++)
                xy[2 * k + i] = r[3 * i] * (p[3 * k] - c[0]) + r[3 * i + 1] * (p[3 * k + 1] - c[1]) + r[3 * i + 2] * (p[3 * k + 2] - c[2]);
        for (var k = 0; k < n; k++) off[k] = n == 3 ? 0 : r[6] * (p[3 * k] - c[0]) + r[7] * (p[3 * k + 1] - c[1]) + r[8] * (p[3 * k + 2] - c[2]);
        return true;
    }

    /// <summary>
    /// The corners' movements in the element's plane (u, v and the rotation about its normal; w and the two slopes) and
    /// those of the curved shapes' points: in the plane, the part of it the rotation about the normal gives, and the
    /// rotations that bend the element.
    /// </summary>
    private static bool Points(SolvedMembers.Shell el, double[][] u, ReadOnlySpan<double> r, ReadOnlySpan<double> xy, ReadOnlySpan<double> off, Span<double> um, Span<double> ub, Span<double> qm, Span<double> qd, Span<double> qb, ReadOnlySpan<double> gone = default)
    {
        var n = el.Joints.Length;
        for (var k = 0; k < n; k++)
        {
            var j = Corner(el, u, k);
            um[3 * k] = r[0] * j[0] + r[1] * j[1] + r[2] * j[2];
            um[3 * k + 1] = r[3] * j[0] + r[4] * j[1] + r[5] * j[2];
            um[3 * k + 2] = r[6] * j[3] + r[7] * j[4] + r[8] * j[5];
            ub[3 * k] = r[6] * j[0] + r[7] * j[1] + r[8] * j[2];
            ub[3 * k + 1] = -(r[3] * j[3] + r[4] * j[4] + r[5] * j[5]);
            ub[3 * k + 2] = r[0] * j[3] + r[1] * j[4] + r[2] * j[5];
            // a corner off the plane is tied stiffly to its place in it: the joint's rotations move it along
            um[3 * k] += ub[3 * k + 1] * off[k]; um[3 * k + 1] += ub[3 * k + 2] * off[k];
            if (!gone.IsEmpty) for (var a = 0; a < 3; a++) { um[3 * k + a] -= gone[3 * k + a]; ub[3 * k + a] -= gone[12 + 3 * k + a]; }
        }
        return Curved(n, xy, um, ub, qm, qd, qb);
    }

    /// <summary>The curved shapes' points from the corners' movements in the element's plane.</summary>
    private static bool Curved(int n, ReadOnlySpan<double> xy, ReadOnlySpan<double> um, ReadOnlySpan<double> ub, Span<double> qm, Span<double> qd, Span<double> qb)
    {
        for (var k = 0; k < n; k++)
        {
            qm[2 * k] = um[3 * k]; qm[2 * k + 1] = um[3 * k + 1];
            qb[2 * k] = ub[3 * k + 1]; qb[2 * k + 1] = ub[3 * k + 2];
        }
        for (var k = 0; k < n; k++)
        {
            int j = (k + 1) % n, m = 2 * (n + k);
            double dx = xy[2 * j] - xy[2 * k], dy = xy[2 * j + 1] - xy[2 * k + 1], turn = (um[3 * j + 2] - um[3 * k + 2]) / 8;
            qd[m] = dy * turn; qd[m + 1] = -dx * turn;
            qm[m] = (um[3 * k] + um[3 * j]) / 2 + qd[m]; qm[m + 1] = (um[3 * k + 1] + um[3 * j + 1]) / 2 + qd[m + 1];
            var l = Math.Sqrt(dx * dx + dy * dy);
            if (!(l > 0)) return false;
            double sx = dx / l, sy = dy / l, slope = (ub[3 * j] - ub[3 * k]) * 1.5 / l;
            double along = -0.25 * (sx * (ub[3 * k + 1] + ub[3 * j + 1]) + sy * (ub[3 * k + 2] + ub[3 * j + 2]));
            double across = 0.5 * (sy * (ub[3 * k + 1] + ub[3 * j + 1]) - sx * (ub[3 * k + 2] + ub[3 * j + 2]));
            qb[m] = sx * (slope + along) + sy * across; qb[m + 1] = sy * (slope + along) - sx * across;
        }
        return true;
    }

    /// <summary>
    /// How far an element's corners go, if nothing holds them, for strains that are not even over it: its stiffness's answer to what those put on its corners. SAP2000 takes the strains
    /// so, as movements, for both its forces and its joints' (RSK2's ATJ, AGJ and ASJ1 to ASJ6 of an element held all round, 26.3, 2027-01-01): what the corners cannot go by stresses
    /// nothing. Six values of strain for each corner; then u, v and the turn of each corner, and from the thirteenth on w and the two slopes of each.
    /// </summary>
    /// <param name="listed">For the forces SAP2000 lists in a triangle, where it holds the turns of the second and third corners together, not the first two's (TR, TRH, KR and KRH of RSK4, 2027-01-01).</param>
    private bool Goes(int n, ReadOnlySpan<double> xy, SolvedMembers.ShellSection sec, SolvedMembers.Material mat, ReadOnlySpan<double> uneven, Span<double> gone, bool listed = false, Span<double> more = default)
    {
        var size = 3 * n;
        gone.Clear(); more.Clear();
        Span<double> rest = stackalloc double[more.IsEmpty ? 0 : 144];
        double ef = mat.Flat, em = ef * sec.Thickness, eb = ef * sec.BendingThickness * sec.BendingThickness * sec.BendingThickness / 12;
        Span<double> one = stackalloc double[12], none = stackalloc double[12], qm = stackalloc double[16], qd = stackalloc double[16], qb = stackalloc double[16], tx = stackalloc double[4], ty = stackalloc double[4];
        Span<double> cx = stackalloc double[32], cy = stackalloc double[32], jac = stackalloc double[5], w = stackalloc double[4], bubble = stackalloc double[8], o = stackalloc double[3], s = stackalloc double[3];
        // what each corner's movement strains the element by at its inner points: 3 by points by movements
        Span<double> bm = stackalloc double[144], bb = stackalloc double[144], turns = stackalloc double[12], sways = stackalloc double[12], held = stackalloc double[12], mean = stackalloc double[3];
        double area = 0, middle = n == 4 ? 0 : 1.0 / 3;
        for (var g = 0; g < n; g++)
        {
            double x = n == 4 ? QuadX[g] : TriX[g], y = n == 4 ? QuadY[g] : TriY[g];
            Slopes(n, x, y, tx, ty, cx[(8 * g)..], cy[(8 * g)..]);
            Jacobian(n, xy, tx, ty, jac);
            w[g] = jac[4] * (n == 4 ? 1 : 1.0 / 6); area += w[g];
            for (var k = 0; k < 2 * n; k++) (cx[8 * g + k], cy[8 * g + k]) = ToPlane(jac, cx[8 * g + k], cy[8 * g + k]);
            (bubble[2 * g], bubble[2 * g + 1]) = n == 4 ? ToPlane(jac, -2 * x * (1 - y * y), -2 * y * (1 - x * x)) : ToPlane(jac, 27 * y * (1 - 2 * x - y), 27 * x * (1 - x - 2 * y));
        }
        Span<double> mx = stackalloc double[8], my = stackalloc double[8];
        Slopes(n, middle, middle, tx, ty, mx, my);
        Jacobian(n, xy, tx, ty, jac);
        for (var k = 0; k < 2 * n; k++) (mx[k], my[k]) = ToPlane(jac, mx[k], my[k]);
        for (var i = 0; i < size; i++)
        {
            one.Clear(); one[i] = 1; qm.Clear(); qd.Clear(); qb.Clear(); mean.Clear();
            if (!Curved(n, xy, one, one, qm, qd, qb)) return false;
            for (var g = 0; g < n; g++) { Sum(n, cx[(8 * g)..], cy[(8 * g)..], qd, s); for (var a = 0; a < 3; a++) mean[a] += w[g] * s[a] / area; }
            for (var g = 0; g < n; g++)
            {
                Sum(n, cx[(8 * g)..], cy[(8 * g)..], qm, s); for (var a = 0; a < 3; a++) bm[12 * (3 * g + a) + i] = s[a] - mean[a];
                Sum(n, cx[(8 * g)..], cy[(8 * g)..], qb, s); for (var a = 0; a < 3; a++) bb[12 * (3 * g + a) + i] = s[a];
            }
            for (var k = 0; k < 2 * n; k++) turns[i] += (mx[k] * qm[2 * k + 1] - my[k] * qm[2 * k]) / 2;
            if (i % 3 == 2) { var k = i / 3; turns[i] -= 1.0 / n; if (n == 4 || (listed || !more.IsEmpty ? k > 0 : k < 2)) sways[i] = k % 2 == 0 ? 1 : -1; if (n == 4 || k < 2) held[i] = k % 2 == 0 ? 1 : -1; }
        }
        Span<double> h = stackalloc double[9 * 10], ways = stackalloc double[size - 3], full = stackalloc double[144], f = stackalloc double[12], c1 = stackalloc double[12], c2 = stackalloc double[12];
        for (var side = 0; side < 2; side++)
        {
            var b = side == 0 ? bm : bb; var rigid = side == 0 ? em : eb;
            full.Clear(); f.Clear(); h.Clear(); rest.Clear();
            var any = false;
            for (var k = 0; k < n; k++) for (var a = 0; a < 3; a++) any |= uneven[6 * k + 3 * side + a] != 0;
            if (!any) continue;
            if (side == 1 && sec.Thick)
            {
                for (var i = 0; i < size; i++) { one.Clear(); one[i] = 1; none.Clear(); if (!ThickPlate.Joints(n, xy, one, sec, mat, thick, none)) return false; for (var j = 0; j < size; j++) full[12 * j + i] = none[j]; }
                if (!ThickPlate.Loads(n, xy, sec, mat, uneven, f)) return false;
            }
            else
            {
                double k11 = 0, k12 = 0, k22 = 0;
                c1.Clear(); c2.Clear();
                for (var g = 0; g < n; g++)
                {
                    double px = n == 4 ? QuadX[g] : TriX[g], py = n == 4 ? QuadY[g] : TriY[g];
                    s.Clear();
                    for (var k = 0; k < n; k++) for (var a = 0; a < 3; a++) s[a] += Shape(n, k, px, py) * uneven[6 * k + 3 * side + a];
                    Stiff(rigid, mat, sec.Modifiers, 3 * side, s[0], s[1], s[2], o);
                    for (var i = 0; i < size; i++) for (var a = 0; a < 3; a++) f[i] += w[g] * b[12 * (3 * g + a) + i] * o[a];
                    double u1 = bubble[2 * g], u2 = bubble[2 * g + 1];
                    for (var i = 0; i < size; i++)
                    {
                        Stiff(rigid, mat, sec.Modifiers, 3 * side, b[12 * 3 * g + i], b[12 * (3 * g + 1) + i], b[12 * (3 * g + 2) + i], o);
                        for (var j = 0; j < size; j++) for (var a = 0; a < 3; a++) full[12 * j + i] += w[g] * b[12 * (3 * g + a) + j] * o[a];
                        c1[i] += w[g] * (u1 * o[0] + u2 * o[2]); c2[i] += w[g] * (u2 * o[1] + u1 * o[2]);
                    }
                    Stiff(rigid, mat, sec.Modifiers, 3 * side, u1, 0, u2, o); k11 += w[g] * (u1 * o[0] + u2 * o[2]); k12 += w[g] * (u2 * o[1] + u1 * o[2]);
                    Stiff(rigid, mat, sec.Modifiers, 3 * side, 0, u2, u1, o); k22 += w[g] * (u2 * o[1] + u1 * o[2]);
                }
                var det = k11 * k22 - k12 * k12;
                var shear = em * mat.Skew * sec.Modifiers[2] * area;
                for (var i = 0; side == 0 && i < size; i++)
                    for (var j = 0; j < size; j++)
                    {
                        double bubbled = det > 0 ? (c1[j] * (k22 * c1[i] - k12 * c2[i]) + c2[j] * (k11 * c2[i] - k12 * c1[i])) / det : 0, swayed = shear * Hourglass * sways[i] * sways[j];
                        full[12 * j + i] += shear * Drill * turns[i] * turns[j] + swayed - bubbled;
                        if (!rest.IsEmpty) rest[12 * j + i] = shear * Hourglass * held[i] * held[j] - bubbled;
                    }
            }
            // the first corner is held, which takes off what moves the element as a whole and strains nothing
            int left = size - 3, line = left + 1;
            for (var j = 0; j < left; j++) { for (var i = 0; i < left; i++) h[line * j + i] = full[12 * (j + 3) + i + 3]; h[line * j + left] = f[j + 3]; }
            SolvedSolids.Solve(h[..(left * line)], ways);
            for (var i = 0; i < left; i++) { if (!double.IsFinite(ways[i])) return false; gone[12 * side + 3 + i] = ways[i]; }
            if (!more.IsEmpty) for (var j = 0; j < size; j++) for (var i = 0; i < left; i++) more[12 * side + j] += rest[12 * j + i + 3] * ways[i];
            if (!more.IsEmpty && side == 1 && sec.Thick && n == 4)
            {
                // what the corners' own stiffness makes of those movements is put back, and what SAP2000 takes off in its place
                if (!ThickPlate.Held(n, xy, gone.Slice(12, 12), sec, mat, none)) return false;
                for (var j = 0; j < size; j++) { more[12 + j] -= none[j]; for (var i = 0; i < left; i++) more[12 + j] += full[12 * j + i + 3] * ways[i]; }
            }
        }
        return true;
    }

    /// <summary>How a corner of an element moves: as its joint, or as the place its joint holds rigidly where the element is offset from it.</summary>
    private static double[] Corner(SolvedMembers.Shell el, double[][] u, int k) => el.Away is { } away ? SolvedMembers.Carried(u[el.Joints[k]], away.AsSpan(3 * k, 3)) : u[el.Joints[k]];

    /// <summary>ETABS's stiffness of the corners' mean rotation about the normal against the plate's own turn at its centre, as a part of G t A.</summary>
    private const double Drill = 0.4;
    /// <summary>And of the corners turning against each other (1, -1, 1, -1).</summary>
    private const double Hourglass = 5e-5;

    /// <summary>The area each corner of an element holds, by which its own weight and its mass are shared; null for one that is not worked out.</summary>
    public double[]? Shares(int at)
    {
        var el = members.Shells[at];
        if (el.Why is not null) return null;
        var n = el.Joints.Length;
        Span<double> r = stackalloc double[9], xy = stackalloc double[8], off = stackalloc double[4], tx = stackalloc double[4], ty = stackalloc double[4], cx = stackalloc double[8], cy = stackalloc double[8], jac = stackalloc double[5];
        if (!Plane(el, r, xy, off)) return null;
        var share = new double[n];
        for (var g = 0; g < n; g++)
        {
            double x = n == 4 ? QuadX[g] : TriX[g], y = n == 4 ? QuadY[g] : TriY[g];
            Slopes(n, x, y, tx, ty, cx, cy);
            Jacobian(n, xy, tx, ty, jac);
            for (var k = 0; k < n; k++) share[k] += jac[4] * (n == 4 ? 0.25 * (1 + CornerX[k] * x) * (1 + CornerY[k] * y) : (k == 0 ? 1 - x - y : k == 1 ? x : y) / 6);
        }
        return share;
    }

    /// <summary>That it is for a nonlinear case, where SAP2000 takes and lists a layered shell a little otherwise.</summary>
    public bool Nonlinear { get; init; }

    /// <summary>That it is for the stresses and strains SAP2000 lists in a time history, where it takes a layered shell's loads in another way (<see cref="SolvedMembers.Shell.InHistory"/>).</summary>
    public bool History { get; init; }

    private SolvedMembers.Shell Of(int at) => History && members.Shells[at] is { InHistory: { } loads } el ? el with { Loads = loads } : members.Shells[at];

    /// <summary>
    /// The forces and moments an element's corners take from their joints, in global axes, six for each corner: its
    /// stiffness times its movements, less its own loads, shared by the area each corner holds. The stiffness has what
    /// ETABS adds to the strains' own: an inner bubble in the plane, the two ties of the rotation about the normal, the
    /// membrane force of the P-delta case the load case starts from (<paramref name="start"/>, that case's
    /// displacements), and a tie at each corner of a wall where a frame ends. Set against ETABS 23.2 on the capture
    /// model m5 (2026-12-23), dead, live and sideways: 600 rows, within 4e-13 of the largest.
    /// </summary>
    /// <param name="startFactors">How much of each load pattern was on in that case: what its warmth stretches is no force (RS17, SAP2000 26.3, 2027-01-01).</param>
    public bool Joints(int at, double[][] u, double[][]? start, double[] factors, Span<double> rows, double[]? startFactors = null)
    {
        var el = members.Shells[at];
        if (el.Why is not null) return false;
        var n = el.Joints.Length;
        var sec = members.ShellSections[el.Section];
        var mat = members.Materials[sec.Material];
        Span<double> r = stackalloc double[9], xy = stackalloc double[8], off = stackalloc double[4];
        Span<double> qm = stackalloc double[16], qd = stackalloc double[16], qb = stackalloc double[16], um = stackalloc double[12], ub = stackalloc double[12];
        Span<double> sm = stackalloc double[16], sd = stackalloc double[16], sb = stackalloc double[16], tm = stackalloc double[12], tb = stackalloc double[12];
        Span<double> free = stackalloc double[6], then = stackalloc double[6], given = stackalloc double[SolvedLayers.Given], givenThen = stackalloc double[SolvedLayers.Given], each = stackalloc double[4 * SolvedLayers.Given], eachThen = stackalloc double[4 * SolvedLayers.Given], gone = stackalloc double[24], more = stackalloc double[Nonlinear && sec.Layers is null ? 24 : 0];
        if (!Plane(el, r, xy, off) || !Loosed(el, r, xy, sec, mat, factors, free, given, each, gone, out var some, more: more) || !Points(el, u, r, xy, off, um, ub, qm, qd, qb, some ? gone : default)) return false;
        givenThen.Clear(); eachThen.Clear();
        if (start is not null)
        {
            var then2 = false;
            if (startFactors is not null && !Loosed(el, r, xy, sec, mat, startFactors, then, givenThen, eachThen, gone, out then2) || !Points(el, start, r, xy, off, tm, tb, sm, sd, sb, then2 ? gone : default)) return false;
        }
        Span<double> plate = stackalloc double[12];
        if (sec.Layers is null && sec.Thick && !ThickPlate.Joints(n, xy, ub, sec, mat, thick, plate, free)) return false;

        Span<double> face = stackalloc double[12], corners = stackalloc double[12]; // the load on it along X, Y and Z, as it is at each corner; and what is put straight on them
        foreach (var t in el.Loads)
        {
            var z = factors[t.Pattern];
            if (z == 0) continue;
            if (t.Kind is SolvedMembers.LoadKind.Temperature or SolvedMembers.LoadKind.Strained) continue;
            var into = t.Kind == SolvedMembers.LoadKind.Corners ? corners : face;
            for (var k = 0; k < n; k++) into[3 * k + t.Axis] += z * t.Values[t.Values.Length > 1 ? k : 0] * (t.Kind == SolvedMembers.LoadKind.SelfWeight ? sec.WeightPerArea * (Nonlinear && sec.Layers is not null ? 1 : el.Weight) : 1);
        }

        double ef = mat.Flat, em = ef * sec.Thickness, eb = ef * sec.BendingThickness * sec.BendingThickness * sec.BendingThickness / 12;
        Span<double> dx = stackalloc double[32], dy = stackalloc double[32], lx = stackalloc double[16], ly = stackalloc double[16], w = stackalloc double[4], bx = stackalloc double[4], by = stackalloc double[4];
        Span<double> em3 = stackalloc double[12], es3 = stackalloc double[12], ed3 = stackalloc double[12], eb3 = stackalloc double[12], mean = stackalloc double[3], meanStart = stackalloc double[3], share = stackalloc double[12];
        Span<double> tx = stackalloc double[4], ty = stackalloc double[4], cx = stackalloc double[8], cy = stackalloc double[8], jac = stackalloc double[5];
        double area = 0;
        for (var g = 0; g < n; g++)
        {
            double x = n == 4 ? QuadX[g] : TriX[g], y = n == 4 ? QuadY[g] : TriY[g];
            Slopes(n, x, y, tx, ty, cx, cy);
            Jacobian(n, xy, tx, ty, jac);
            w[g] = jac[4] * (n == 4 ? 1 : 1.0 / 6);
            for (var k = 0; k < 2 * n; k++) (dx[8 * g + k], dy[8 * g + k]) = ToPlane(jac, cx[k], cy[k]);
            for (var k = 0; k < n; k++)
            {
                (lx[4 * g + k], ly[4 * g + k]) = ToPlane(jac, tx[k], ty[k]);
            }
            for (var a = 0; a < 3; a++)
            {
                double on = 0;
                for (var k = 0; k < n; k++) on += face[3 * k + a] * Shape(n, k, x, y);
                if (on != 0) for (var k = 0; k < n; k++) share[3 * k + a] += w[g] * on * Shape(n, k, x, y);
            }
            (bx[g], by[g]) = n == 4 ? ToPlane(jac, -2 * x * (1 - y * y), -2 * y * (1 - x * x)) : ToPlane(jac, 27 * y * (1 - 2 * x - y), 27 * x * (1 - x - 2 * y));
            Sum(n, dx[(8 * g)..], dy[(8 * g)..], qm, em3[(3 * g)..]);
            Sum(n, dx[(8 * g)..], dy[(8 * g)..], qb, eb3[(3 * g)..]);
            Sum(n, dx[(8 * g)..], dy[(8 * g)..], qd, ed3[(3 * g)..]);
            for (var a = 0; a < 3; a++) mean[a] += w[g] * ed3[3 * g + a];
            if (start is not null)
            {
                Sum(n, dx[(8 * g)..], dy[(8 * g)..], sm, es3[(3 * g)..]);
                Sum(n, dx[(8 * g)..], dy[(8 * g)..], sd, ed3[(3 * g)..]);
                for (var a = 0; a < 3; a++) meanStart[a] += w[g] * ed3[3 * g + a];
            }
            area += w[g];
        }
        // the bubble's two movements: what leaves no force on them
        Span<double> s3 = stackalloc double[12], b3 = stackalloc double[3], o3 = stackalloc double[3];
        double k11 = 0, k12 = 0, k22 = 0, f1 = 0, f2 = 0;
        for (var g = 0; g < n; g++)
        {
            for (var k = 0; k < 3; k++) eb3[3 * g + k] -= free[3 + k];
            double a = em3[3 * g] - mean[0] / area - free[0], b = em3[3 * g + 1] - mean[1] / area - free[1], c = em3[3 * g + 2] - mean[2] / area - free[2];
            em3[3 * g] = a; em3[3 * g + 1] = b; em3[3 * g + 2] = c;
            Stiff(em, mat, sec.Modifiers, 0, a, b, c, o3);
            f1 += w[g] * (bx[g] * o3[0] + by[g] * o3[2]); f2 += w[g] * (by[g] * o3[1] + bx[g] * o3[2]);
            Stiff(em, mat, sec.Modifiers, 0, bx[g], 0, by[g], o3);
            k11 += w[g] * (bx[g] * o3[0] + by[g] * o3[2]); k12 += w[g] * (by[g] * o3[1] + bx[g] * o3[2]);
            Stiff(em, mat, sec.Modifiers, 0, 0, by[g], bx[g], o3);
            k22 += w[g] * (by[g] * o3[1] + bx[g] * o3[2]);
        }
        var det = k11 * k22 - k12 * k12;
        double q1 = det > 0 ? -(k22 * f1 - k12 * f2) / det : 0, q2 = det > 0 ? -(k11 * f2 - k12 * f1) / det : 0;
        for (var g = 0; g < n; g++)
        {
            Stiff(em, mat, sec.Modifiers, 0, em3[3 * g] + bx[g] * q1, em3[3 * g + 1] + by[g] * q2, em3[3 * g + 2] + by[g] * q1 + bx[g] * q2, s3[(3 * g)..]);
            for (var a = 0; a < 3; a++) b3[a] += w[g] * s3[3 * g + a] / area;
        }
        // the forces on the curved shapes' points, then on the corners (in the plane: u, v, turn; across it: w and slopes)
        Span<double> pm = stackalloc double[16], pd = stackalloc double[16], pb = stackalloc double[16], fm = stackalloc double[12], fb = stackalloc double[12];
        for (var g = 0; g < n; g++)
        {
            Stiff(eb, mat, sec.Modifiers, 3, eb3[3 * g], eb3[3 * g + 1], eb3[3 * g + 2], o3);
            for (var k = 0; k < 2 * n; k++)
            {
                double x = w[g] * dx[8 * g + k], y = w[g] * dy[8 * g + k];
                pm[2 * k] += x * s3[3 * g] + y * s3[3 * g + 2]; pm[2 * k + 1] += y * s3[3 * g + 1] + x * s3[3 * g + 2];
                pd[2 * k] += x * (s3[3 * g] - b3[0]) + y * (s3[3 * g + 2] - b3[2]); pd[2 * k + 1] += y * (s3[3 * g + 1] - b3[1]) + x * (s3[3 * g + 2] - b3[2]);
                pb[2 * k] += x * o3[0] + y * o3[2]; pb[2 * k + 1] += y * o3[1] + x * o3[2];
            }
        }
        // the turn about the normal, tied to the plate's own at its centre
        {
            var g = em * mat.Skew * sec.Modifiers[2] * area;
            double x = n == 4 ? 0 : 1.0 / 3, turn = 0;
            Slopes(n, x, x, tx, ty, cx, cy);
            Jacobian(n, xy, tx, ty, jac);
            for (var k = 0; k < 2 * n; k++)
            {
                (cx[k], cy[k]) = ToPlane(jac, cx[k], cy[k]);
                turn += (cx[k] * qm[2 * k + 1] - cy[k] * qm[2 * k]) / 2;
            }
            double sway = 0;
            for (var k = 0; k < n; k++) { turn -= um[3 * k + 2] / n; if (k < 2 || n == 4) sway += (k % 2 == 0 ? 1 : -1) * um[3 * k + 2]; }
            turn *= Drill * g; sway *= Hourglass * g;
            for (var k = 0; k < 2 * n; k++)
            {
                double a = -cy[k] * turn / 2, b = cx[k] * turn / 2;
                pm[2 * k] += a; pm[2 * k + 1] += b; pd[2 * k] += a; pd[2 * k + 1] += b;
            }
            for (var k = 0; k < n; k++) { fm[3 * k + 2] -= turn / n; if (k < 2 || n == 4) fm[3 * k + 2] += (k % 2 == 0 ? 1 : -1) * sway; }
        }
        for (var k = 0; k < n; k++)
        {
            fm[3 * k] += pm[2 * k]; fm[3 * k + 1] += pm[2 * k + 1];
            fb[3 * k + 1] += pb[2 * k]; fb[3 * k + 2] += pb[2 * k + 1];
            int j = (k + 1) % n, m = 2 * (n + k);
            double sx = xy[2 * j] - xy[2 * k], sy = xy[2 * j + 1] - xy[2 * k + 1], l = Math.Sqrt(sx * sx + sy * sy), turn = (sy * pd[m] - sx * pd[m + 1]) / 8;
            fm[3 * j + 2] += turn; fm[3 * k + 2] -= turn;
            sx /= l; sy /= l;
            double along = sx * pb[m] + sy * pb[m + 1], across = sy * pb[m] - sx * pb[m + 1];
            fb[3 * j] += 1.5 / l * along; fb[3 * k] -= 1.5 / l * along;
            foreach (var c in (ReadOnlySpan<int>)[k, j])
            {
                fm[3 * c] += pm[m] / 2; fm[3 * c + 1] += pm[m + 1] / 2;
                fb[3 * c + 1] += -0.25 * sx * along + 0.5 * sy * across; fb[3 * c + 2] += -0.25 * sy * along - 0.5 * sx * across;
            }
        }
        if (sec.Thick) plate[..(3 * n)].CopyTo(fb);
        // a nonlinear case takes off what the warmth or strain puts on corners that are held without letting the movements inside the element go along, and without the tie of
        // the corners turning against each other (the held shells of RS27, SAP2000 26.3, 2027-01-01)
        if (some) for (var k = 0; k < 3 * n && !more.IsEmpty; k++) { fm[k] += more[k]; fb[k] += more[12 + k]; }
        if (sec.Layers is { } layers && !SolvedLayers.Joints(members, layers, n, xy, um, ub, given, fm, fb, each)) return false;
        for (var k = 0; k < n; k++) { fb[3 * k + 1] += off[k] * fm[3 * k]; fb[3 * k + 2] += off[k] * fm[3 * k + 1]; }
        for (var k = 0; k < n; k++)
            for (var a = 0; a < 3; a++)
            {
                rows[6 * k + a] = r[a] * fm[3 * k] + r[3 + a] * fm[3 * k + 1] + r[6 + a] * fb[3 * k];
                rows[6 * k + 3 + a] = r[a] * fb[3 * k + 2] - r[3 + a] * fb[3 * k + 1] + r[6 + a] * fm[3 * k + 2];
            }
        for (var k = 0; k < n; k++) for (var a = 0; a < 3; a++) rows[6 * k + a] -= share[3 * k + a] + corners[3 * k + a];
        // what is put on an edge is put in the element's plane, so a corner that lies off it is turned by it too (TW, KW, KO and TO of RSK4, 2027-01-01)
        for (var k = 0; k < n; k++)
            if (off[k] != 0)
                for (var a = 0; a < 3; a++) { int b = (a + 1) % 3, c = (a + 2) % 3; rows[6 * k + 3 + a] += off[k] * (r[6 + b] * corners[3 * k + c] - r[6 + c] * corners[3 * k + b]); }
        // the membrane force of the case it starts from
        // in its plane, where a corner that lies off it is held to its place there (WOFFV of RS17, a wall with four uneven offsets, 2027-01-01)
        var ends = new double[start is null ? 0 : n][]; Span<double> pulls = stackalloc double[6], to = stackalloc double[3], pulled = stackalloc double[12];
        for (var k = 0; k < ends.Length; k++) { for (var a = 0; a < 3; a++) to[a] = -off[k] * r[6 + a]; ends[k] = SolvedMembers.Carried(Corner(el, u, k), to); }
        Span<double> pushed = stackalloc double[32];
        if (start is not null && sec.Layers is { } own && !SolvedLayers.Forces(members, own, n, xy, tm, tb, givenThen, pushed, pull: true, each: eachThen)) return false;
        if (start is not null)
            for (var g = 0; g < n; g++)
            {
                // ETABS takes three quarters of it in a triangle (Ahmed's large model, timed run of 2026-12-23: 13,606 triangles, exact)
                Stiff(em, mat, sec.Modifiers, 0, es3[3 * g] - meanStart[0] / area - then[0], es3[3 * g + 1] - meanStart[1] / area - then[1], es3[3 * g + 2] - meanStart[2] / area - then[2], o3);
                if (sec.Layers is not null) pushed.Slice(8 * g, 3).CopyTo(o3);
                for (var a = 0; a < 3; a++)
                {
                    double x = 0, y = 0;
                    for (var k = 0; k < n; k++) { var d = ends[k][a]; x += lx[4 * g + k] * d; y += ly[4 * g + k] * d; }
                    double much = n == 3 ? 0.75 * w[g] : w[g], fx = much * (o3[0] * x + o3[2] * y), fy = much * (o3[2] * x + o3[1] * y);
                    for (var k = 0; k < n; k++) { var f = lx[4 * g + k] * fx + ly[4 * g + k] * fy; rows[6 * k + a] += f; pulled[3 * k + a] += f; }
                }
            }
        for (var k = 0; k < ends.Length; k++)
        {
            pulls.Clear(); for (var a = 0; a < 3; a++) { pulls[a] = pulled[3 * k + a]; to[a] = -off[k] * r[6 + a]; }
            SolvedMembers.OnJoint(pulls, to);
            for (var a = 3; a < 6; a++) rows[6 * k + a] += pulls[a];
        }
        if (ties && n == 4 && Tied(Math.Abs(r[8]))) Ties(el, u, r, xy, mat.E * sec.Thickness * sec.Modifiers[2], rows);
        if (el.Away is { } away) for (var k = 0; k < n; k++) SolvedMembers.OnJoint(rows.Slice(6 * k, 6), away.AsSpan(3 * k, 3));
        return true;
    }

    /// <summary>
    /// Whether ETABS takes an element for a wall, and ties it, by how far its normal is from upright (1 for a level slab): one that slopes 20 degrees or
    /// more, whichever property it has (ETABS 23.2's own 56 ramps and walls, 2026-12-31; then slopes of 19.95, 20 and 20.05 degrees of a slab and of a wall: the
    /// first two it did not tie, the others it did, RX1, 2027-01-01).
    /// </summary>
    public static bool Tied(double upright) => upright <= 0.93969262078590838 + 1e-9; // the cosine of 20 degrees

    /// <summary>
    /// The tie ETABS adds to a wall element at a corner a frame ends at (one of the ties it makes itself along the edges of
    /// meshes that do not meet counts too): the corner's rotation about the wall's normal
    /// held to the turn of one of the element's sides, as a beam along that side half the element deep. The sides taken are the first and the third while
    /// the first climbs less than 30 degrees, and the second and the fourth from there: a ramp of 20.1 to 29.95 degrees drawn up from its foot is tied
    /// along its slope, one of 30.05 along its level sides, and only the first side counts (one 29.0 on one edge and 30.3 on the other goes by
    /// the edge drawn first). The depth is half the sum of the
    /// two sides that meet it; on the side from the last corner back to the first, ETABS takes that side itself in place of the one at its far end.
    /// So a ramp drawn up from its foot has a weaker tie there than one drawn along it (its own 56 ramps and walls, each to the last digit, 2026-12-31).
    /// Of the wall's modifiers it takes f12, the shear's (MWCMA, MWOMA and MWAMA of RX10, whose three are unlike, 2027-01-01; until then f22 was taken, which
    /// only walls with f12 equal to f22 had been compared with).
    /// </summary>
    private void Ties(SolvedMembers.Shell el, double[][] u, ReadOnlySpan<double> r, ReadOnlySpan<double> xy, double et, Span<double> rows)
    {
        Span<double> length = stackalloc double[4]; // of the side from each corner to the next
        for (var k = 0; k < 4; k++)
        {
            double dx = xy[2 * ((k + 1) % 4)] - xy[2 * k], dy = xy[2 * ((k + 1) % 4) + 1] - xy[2 * k + 1];
            length[k] = Math.Sqrt(dx * dx + dy * dy);
        }
        var rise = Math.Abs(r[2] * (xy[2] - xy[0]) + r[5] * (xy[3] - xy[1])) / length[0];
        var first = AlongFirst(rise);
        Span<double> pn = stackalloc double[3];
        for (var c = 0; c < 4; c++)
        {
            if (!members.Framed[el.Joints[c]]) continue;
            int next = (c + 1) % 4, prev = (c + 3) % 4;
            var back = (c % 2 == 0) != first;
            int p = back ? prev : next, side = back ? prev : c;
            double s = length[side], k = et * TieOver(length, c, back);
            double ex = xy[2 * p] - xy[2 * c], ey = xy[2 * p + 1] - xy[2 * c + 1], turn = 0;
            double[] uc = Corner(el, u, c), up = Corner(el, u, p);
            for (var a = 0; a < 3; a++)
            {
                pn[a] = (r[3 + a] * ex - r[a] * ey) / (s * s);
                turn += r[6 + a] * uc[3 + a] + pn[a] * (uc[a] - up[a]);
            }
            turn *= k;
            for (var a = 0; a < 3; a++) { rows[6 * c + 3 + a] += r[6 + a] * turn; rows[6 * c + a] += pn[a] * turn; rows[6 * p + a] -= pn[a] * turn; }
        }
    }

    /// <summary>Whether the ties run along the element's first and third sides, from what its first climbs over its length (30 degrees, see <see cref="Ties"/>).</summary>
    public static bool AlongFirst(double climb) => climb < 0.5;

    /// <summary>A tie's stiffness over E t, from the lengths of the element's sides (each from its corner to the next): <paramref name="back"/>, along the side that ends at the corner, not the one that begins there.</summary>
    public static double TieOver(ReadOnlySpan<double> length, int corner, bool back)
    {
        int prev = (corner + 3) % 4, side = back ? prev : corner;
        var d = 0.5 * (length[back ? corner : prev] + length[side == 3 ? 3 : back ? (prev + 3) % 4 : (corner + 1) % 4]);
        return d * d * d / (32 * length[side]);
    }

    internal static void Jacobian(int n, ReadOnlySpan<double> xy, ReadOnlySpan<double> lx, ReadOnlySpan<double> ly, Span<double> j)
    {
        double xx = 0, yx = 0, xe = 0, ye = 0;
        for (var k = 0; k < n; k++) { xx += xy[2 * k] * lx[k]; yx += xy[2 * k + 1] * lx[k]; xe += xy[2 * k] * ly[k]; ye += xy[2 * k + 1] * ly[k]; }
        j[0] = xx; j[1] = yx; j[2] = xe; j[3] = ye; j[4] = xx * ye - yx * xe;
    }

    internal static (double X, double Y) ToPlane(ReadOnlySpan<double> j, double fx, double fy) => ((j[3] * fx - j[1] * fy) / j[4], (-j[2] * fx + j[0] * fy) / j[4]);

    private static void Sum(int n, ReadOnlySpan<double> dx, ReadOnlySpan<double> dy, ReadOnlySpan<double> d, Span<double> s)
    {
        double a = 0, b = 0, c = 0;
        for (var k = 0; k < 2 * n; k++) { a += dx[k] * d[2 * k]; b += dy[k] * d[2 * k + 1]; c += dy[k] * d[2 * k] + dx[k] * d[2 * k + 1]; }
        s[0] = a; s[1] = b; s[2] = c;
    }

    /// <summary>One element's eight forces at each corner, in the order of its joints; false when it is not one to work out.</summary>
    /// <param name="u">The joints' displacements (six each), in the file's order.</param>
    /// <param name="factors">The load case's scale factor for each load pattern (for temperature).</param>
    public bool Work(int at, double[][] u, double[] factors, Span<double> rows) => Work(at, u, factors, rows, -1, 0);

    /// <summary>
    /// The same of an area some stiffness of which has a modifier of 0, as if it had none: what its strains come from, as no force tells how far a part
    /// that holds nothing has moved. The shears stay those of its own moments (RS22, SAP2000 26.3, 2027-01-01).
    /// </summary>
    public bool Bare(int at, double[][] u, double[] factors, Span<double> rows) => Work(at, u, factors, rows, -1, 0, bare: true);

    /// <summary>
    /// A layered element's stresses (or strains) at the top face of its uppermost layer and the bottom face of its lowest (11, 22, 12 each), then its two shears across it,
    /// which are the lowest's, at each corner; false where it is not one.
    /// </summary>
    public bool Faces(int at, double[][] u, double[] factors, Span<double> rows, bool strains = false)
    {
        if (Of(at) is not { Why: null } el || members.ShellSections[el.Section].Layers is not { } layers) return false;
        int top = 0, low = 0;
        for (var k = 1; k < layers.Length; k++)
        {
            if (layers[k].At + layers[k].Thickness / 2 > layers[top].At + layers[top].Thickness / 2) top = k;
            if (layers[k].At - layers[k].Thickness / 2 < layers[low].At - layers[low].Thickness / 2) low = k;
        }
        Span<double> one = stackalloc double[32];
        // a nonlinear case has one value of a layer worked out at one point, its middle's (WONE of RS18)
        double Out(int k) => Nonlinear && layers[k].Points == 1 ? 0 : layers[k].Thickness / 2;
        if (!Work(at, u, factors, one, top, layers[top].At + Out(top), strains) || !Work(at, u, factors, rows, low, layers[low].At - Out(low), strains)) return false;
        for (var k = 0; k < el.Joints.Length; k++)
        {
            rows.Slice(8 * k, 3).CopyTo(rows[(8 * k + 3)..]);
            one.Slice(8 * k, 3).CopyTo(rows[(8 * k)..]);
        }
        return true;
    }

    private bool Work(int at, double[][] u, double[] factors, Span<double> rows, int face, double z, bool strains = false, bool bare = false)
    {
        var el = Of(at);
        if (el.Why is not null) return false;
        var n = el.Joints.Length;
        var sec = members.ShellSections[el.Section];
        var mat = members.Materials[sec.Material];
        var shown = bare ? sec with { Modifiers = [1, 1, 1, 1, 1, 1], Shear13 = 1, Shear23 = 1 } : sec;

        Span<double> r = stackalloc double[9], xy = stackalloc double[8], off = stackalloc double[4];
        Span<double> free = stackalloc double[6], given = stackalloc double[SolvedLayers.Given], each = stackalloc double[4 * SolvedLayers.Given], gone = stackalloc double[24];
        if (!Plane(el, r, xy, off) || !Loosed(el, r, xy, sec, mat, factors, free, given, each, gone, out var some, true)) return false;

        Span<double> qm = stackalloc double[16], qd = stackalloc double[16], qb = stackalloc double[16], um = stackalloc double[12], ub = stackalloc double[12];
        if (!Points(el, u, r, xy, off, um, ub, qm, qd, qb, some ? gone : default)) return false;

        // strains at the inner points; the drilling rotation's part adds nothing on average over the element
        Span<double> lx = stackalloc double[4], ly = stackalloc double[4], qx = stackalloc double[8], qy = stackalloc double[8];
        Span<double> jac = stackalloc double[20], sm = stackalloc double[12], sb = stackalloc double[12], mean = stackalloc double[3], one = stackalloc double[3];
        double area = 0;
        for (var g = 0; g < n; g++)
        {
            double x = n == 4 ? QuadX[g] : TriX[g], y = n == 4 ? QuadY[g] : TriY[g];
            Slopes(n, x, y, lx, ly, qx, qy);
            double xx = 0, yx = 0, xe = 0, ye = 0;
            for (var k = 0; k < n; k++) { xx += xy[2 * k] * lx[k]; yx += xy[2 * k + 1] * lx[k]; xe += xy[2 * k] * ly[k]; ye += xy[2 * k + 1] * ly[k]; }
            var det = xx * ye - yx * xe;
            jac[5 * g] = xx; jac[5 * g + 1] = yx; jac[5 * g + 2] = xe; jac[5 * g + 3] = ye; jac[5 * g + 4] = det;
            Strain(n, jac.Slice(5 * g, 5), qx, qy, qm, sm.Slice(3 * g, 3));
            Strain(n, jac.Slice(5 * g, 5), qx, qy, qb, sb.Slice(3 * g, 3));
            Strain(n, jac.Slice(5 * g, 5), qx, qy, qd, one);
            for (var a = 0; a < 3; a++) mean[a] += det * one[a];
            area += det;
        }

        // a strain nothing holds is listed whole, the warmth's in it (RS22's Z0a, Z1a and ZFa, SAP2000 26.3, 2027-01-01)
        if (bare) for (var k = 0; k < 6; k++) if (sec.Modifiers[k] == 0) free[k] = 0;
        double ef = mat.Flat, em = ef * sec.Thickness, eb = ef * sec.BendingThickness * sec.BendingThickness * sec.BendingThickness / 12;
        Span<double> f = stackalloc double[32]; // eight forces at each inner point
        for (var g = 0; g < n; g++)
        {
            for (var k = 0; k < 3; k++) sb[3 * g + k] -= free[3 + k];
            double a = sm[3 * g] - mean[0] / area - free[0], b = sm[3 * g + 1] - mean[1] / area - free[1], s = sm[3 * g + 2] - mean[2] / area - free[2];
            Stiff(em, mat, shown.Modifiers, 0, a, b, s, f.Slice(8 * g, 3));
            Stiff(eb, mat, sec.Modifiers, 3, sb[3 * g], sb[3 * g + 1], sb[3 * g + 2], f.Slice(8 * g + 3, 3));
        }
        // a thick shell's bending has its own shear in it
        Span<double> five = stackalloc double[20];
        if (sec.Layers is { } layers)
        {
            Span<double> e = stackalloc double[32];
            if (!SolvedLayers.Forces(members, layers, n, xy, um, ub, given, f, e, Nonlinear, each: each)) return false;
            if (face < 0) { if (n == 4) SolvedLayers.Listed(f); }
            else
            {
                // the strains at one outer layer's outer face, less what the warmth alone would stretch the whole section by, and the stresses they make: a layer that only
                // stretches knows nothing of the bending, one that only bends nothing of the plane (RS18, SAP2000 26.3, 2027-01-01)
                Span<double> at10 = stackalloc double[SolvedLayers.Given], loose = stackalloc double[6], d3 = stackalloc double[9], hot3 = stackalloc double[3];
                if (!SolvedLayers.Freely(members, layers, given, loose)) return false;
                var l = layers[face]; var across = SolvedLayers.Plane(members.Materials[l.Material], l.Angle, d3, hot3); var (one3, two3, both) = SolvedLayers.Across(members.Materials[l.Material], across);
                f.Clear();
                for (var g = 0; g < n; g++)
                {
                    if (some && Nonlinear)
                    {
                        SolvedLayers.At(n, each, g, at10);
                        for (var k = 0; k < SolvedLayers.Given; k++) at10[k] += given[k];
                        if (!SolvedLayers.Freely(members, layers, at10, loose)) return false;
                    }
                    for (var k = 0; k < 3; k++) one[k] = (l.Kind == 2 ? 0 : e[8 * g + k] - loose[k]) - (l.Kind == 1 ? 0 : z * (e[8 * g + 3 + k] - loose[3 + k]));
                    for (var k = 0; k < 3; k++) f[8 * g + k] = strains ? one[k] : d3[3 * k] * one[0] + d3[3 * k + 1] * one[1] + d3[3 * k + 2] * one[2];
                    // what an anisotropic material's ties add: the plane's stress has the shears' in full, the shears' has 5/6 of the plane's (WLA of RS23, SAP2000 26.3, 2027-01-01)
                    if (!strains && l.Kind != 1 && members.Materials[l.Material].Sheet?.Ties is { } ties)
                        for (var k = 0; k < 3; k++) for (var j = 0; j < 2; j++) { f[8 * g + k] += ties[2 * k + j] * e[8 * g + 6 + j]; f[8 * g + 6 + j] += ties[2 * k + j] * one[k] * 5 / 6; }
                    for (var k = 6; k < 8; k++) f[8 * g + k] = l.Kind == 1 ? 0 : strains ? e[8 * g + k] : ((k == 6 ? one3 : two3) * e[8 * g + k] + both * e[8 * g + 13 - k]) * 5 / 6 + f[8 * g + k];
                }
            }
        }
        else if (sec.Thick)
        {
            if (!ThickPlate.Forces(n, xy, ub, sec, mat, thick, five, shown, free)) return false;
            for (var g = 0; g < n; g++) five.Slice(5 * g, 3).CopyTo(f.Slice(8 * g + 3, 3));
        }
        // shears from the slope of the moments; in a nonlinear case from the slope of those the turns alone make, what bends it by a joint pattern left in (WS and WST of RS27, 2027-01-01)
        Span<double> turned = stackalloc double[12];
        for (var g = 0; g < n; g++) f.Slice(8 * g + 3, 3).CopyTo(turned.Slice(3 * g, 3));
        if (Nonlinear && some && !sec.Thick && sec.Layers is null)
        {
            if (!Points(el, u, r, xy, off, um, ub, qm, qd, qb)) return false;
            for (var g = 0; g < n; g++)
            {
                Slopes(n, n == 4 ? QuadX[g] : TriX[g], n == 4 ? QuadY[g] : TriY[g], lx, ly, qx, qy);
                Strain(n, jac.Slice(5 * g, 5), qx, qy, qb, one);
                Stiff(eb, mat, sec.Modifiers, 3, one[0], one[1], one[2], turned.Slice(3 * g, 3));
            }
        }
        Span<double> v = stackalloc double[4], vx = stackalloc double[4], vy = stackalloc double[4];
        for (var g = 0; g < n && sec.Layers is null; g++)
        {
            Spread(n, n == 4 ? QuadX[g] : TriX[g], n == 4 ? QuadY[g] : TriY[g], v, vx, vy);
            double xx = jac[5 * g], yx = jac[5 * g + 1], xe = jac[5 * g + 2], ye = jac[5 * g + 3], det = jac[5 * g + 4];
            double q1 = 0, q2 = 0;
            for (var k = 0; k < n; k++)
            {
                double dx = (ye * vx[k] - yx * vy[k]) / det, dy = (-xe * vx[k] + xx * vy[k]) / det;
                q1 -= dx * turned[3 * k] + dy * turned[3 * k + 2];
                q2 -= dx * turned[3 * k + 2] + dy * turned[3 * k + 1];
            }
            f[8 * g + 6] = q1; f[8 * g + 7] = q2;
        }
        if (sec.Thick && sec.Layers is null) for (var g = 0; g < n; g++) five.Slice(5 * g + 3, 2).CopyTo(f.Slice(8 * g + 6, 2));

        if (bare && !sec.Thick && sec.Layers is null) for (var g = 0; g < n; g++) Stiff(eb, mat, shown.Modifiers, 3, sb[3 * g], sb[3 * g + 1], sb[3 * g + 2], f.Slice(8 * g + 3, 3));

        // to the corners, then into the element's own axes
        ReadOnlySpan<double> ax = el.Axes ?? Global;
        Span<double> q = stackalloc double[4], at8 = stackalloc double[8];
        for (var i = 0; i < 2; i++) for (var j = 0; j < 2; j++) q[2 * i + j] = ax[3 * i] * r[3 * j] + ax[3 * i + 1] * r[3 * j + 1] + ax[3 * i + 2] * r[3 * j + 2];
        var side = Math.Sign(ax[6] * r[6] + ax[7] * r[7] + ax[8] * r[8]);
        // a warped element's own axes lie a little out of the plane it is worked out in: axis 2 is laid in that plane and axis 1 put
        // square to it, so nothing of the forces is lost (SAP2000 26.3, the 22 warped elements of a real model's stair slabs, 2026-12-24)
        double long2 = Math.Sqrt(q[2] * q[2] + q[3] * q[3]);
        if (!(long2 > 0)) return false;
        var hand = Math.Sign(q[0] * q[3] - q[1] * q[2]);
        q[2] /= long2; q[3] /= long2;
        q[0] = hand * q[3]; q[1] = -hand * q[2];
        for (var k = 0; k < n; k++)
        {
            Spread(n, n == 4 ? CornerX[k] : TriCornerX[k], n == 4 ? CornerY[k] : TriCornerY[k], v, vx, vy);
            at8.Clear();
            for (var g = 0; g < n; g++) for (var a = 0; a < 8; a++) at8[a] += v[g] * f[8 * g + a];
            var o = rows.Slice(8 * k, 8);
            Turn(q, at8[0], at8[1], at8[2], 1, o);
            Turn(q, at8[3], at8[4], at8[5], side, o[3..]);
            o[6] = side * (q[0] * at8[6] + q[1] * at8[7]);
            o[7] = side * (q[2] * at8[6] + q[3] * at8[7]);
        }
        return true;
    }

    private static readonly double[] Global = [1, 0, 0, 0, 1, 0, 0, 0, 1];

    private static void Strain(int n, ReadOnlySpan<double> j, ReadOnlySpan<double> qx, ReadOnlySpan<double> qy, ReadOnlySpan<double> d, Span<double> s)
    {
        double a = 0, b = 0, c = 0;
        for (var k = 0; k < 2 * n; k++)
        {
            double dx = (j[3] * qx[k] - j[1] * qy[k]) / j[4], dy = (-j[2] * qx[k] + j[0] * qy[k]) / j[4];
            a += dx * d[2 * k]; b += dy * d[2 * k + 1]; c += dy * d[2 * k] + dx * d[2 * k + 1];
        }
        s[0] = a; s[1] = b; s[2] = c;
    }

    internal static void Stiff(double c, in SolvedMembers.Material mat, double[] mods, int from, double a, double b, double s, Span<double> o)
    {
        if (mat.Sheet is { } sheet) { sheet.Stiff(c, mods, from, a, b, s, o); return; }
        var nu = mat.Nu;
        double m1 = mods[from], m2 = mods[from + 1], m12 = nu * Math.Sqrt(m1 * m2);
        o[0] = c * (m1 * a + m12 * b); o[1] = c * (m12 * a + m2 * b); o[2] = c * (1 - nu) / 2 * mods[from + 2] * s;
    }
}
