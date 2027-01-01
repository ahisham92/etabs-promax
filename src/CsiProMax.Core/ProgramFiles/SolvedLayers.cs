namespace CsiProMax.ProgramFiles;

/// <summary>
/// SAP2000's layered shell of four corners, which is another element than its plain shell: its layers push its plane when it bends, so both are worked out
/// together at two points each way. What it strains by, learnt from the stresses SAP2000 26.3 lists at each layer's own points (the layered wall of RS17, Ahmed 2027-01-01):
/// - in the plane, the middle's strains, and of the corners' movement against each other only what stretches the two middle lines, each along the other
///   (no shear of it), less where the element is wider;
/// - the bending, straight from the corners' turns;
/// - the shear across it, from the middles of the four sides, with one and the same change from side to side both ways (half of each way's own);
/// - the corners' turns about the normal are held to the plane's own by 4e-5 of its three stiffnesses, and the two ways' changes of the shear to each other by 512 times the shear stiffness.
/// Every joint force, force, moment, shear and stress of that wall comes out to the last digit, with weight, warmth and forces at the joints.
/// </summary>
internal static class SolvedLayers
{
    /// <summary>
    /// A layer: its material's place, thickness, how far its middle lies from the element's along axis 3, whether it does all (0), only stretches (1) or only
    /// bends (2), at how many points across it the stress is worked out, and how far its own axis 1 is turned from the element's, in degrees,
    /// and whether each of its stresses goes straight with its strain (one that is curved or idle still does in a linear case: RS19, SAP2000 26.3, 2027-01-01).
    /// </summary>
    internal readonly record struct Layer(int Material, double Thickness, double At, int Kind = 0, int Points = 2, double Angle = 0, bool Straight = true);

    /// <summary>A layer's shear stiffnesses across it along axes 1 and 2 and what ties them: its material's own each way where it has such (MLO of RS22, SAP2000 26.3, 2027-01-01).</summary>
    internal static (double One, double Two, double Both) Across(SolvedMembers.Material mat, double even) => mat.Sheet is { } s ? (s.G13, s.G23, s.Both) : (even, even, 0);

    /// <summary>The stiffness of a layer's material in its plane (three by three), turned to the element's axes, what a degree makes of it, and its shear stiffness across.</summary>
    internal static double Plane(SolvedMembers.Material mat, double angle, Span<double> c, Span<double> hot)
    {
        if (mat.Sheet is { } p)
        {
            c[0] = p.C11; c[4] = p.C22; c[8] = p.C33; c[1] = c[3] = p.C12; c[2] = c[6] = p.C13; c[5] = c[7] = p.C23;
            for (var i = 0; i < 3; i++) hot[i] = c[3 * i] * p.Alpha1 + c[3 * i + 1] * p.Alpha2 + c[3 * i + 2] * p.AlphaS;
            return p.G13;
        }
        if (!mat.Uniaxial)
        {
            double q = mat.E / (1 - mat.Nu * mat.Nu), h = q * (1 + mat.Nu) * mat.Alpha;
            c[0] = c[4] = q; c[1] = c[3] = q * mat.Nu; c[2] = c[5] = c[6] = c[7] = 0; c[8] = mat.G;
            hot[0] = hot[1] = h; hot[2] = 0;
            return mat.G;
        }
        // bars push along axis 1 or 2 alone, with no shear in the plane or across it; ones at an angle along axis 1 too, near 90 as well,
        // by 1 over the fourth power of the cosine
        // (SAP2000 26.3's own forces on walls with bars at -30, 0, 10, 30, 44, 45, 46, 60, 90, 120 and 180, RS18 and RS19, to the last digit, 2027-01-01)
        c.Clear(); hot.Clear();
        var (sin, cos) = Math.SinCos(angle * Math.PI / 180); var two = Math.Abs(cos) < 1e-9; if (two) cos = sin;
        c[two ? 4 : 0] = mat.E / (cos * cos * cos * cos);
        hot[two ? 1 : 0] = c[two ? 4 : 0] * mat.Alpha * cos * cos;
        return 0;
    }

    /// <summary>What the layers that only bend would add to the three stiffnesses of the plane: they hold the turns about the normal all the same (RS18, 2027-01-01).</summary>
    private static double Idle(SolvedMembers m, Layer[] layers)
    {
        Span<double> c = stackalloc double[9], hot = stackalloc double[3];
        var sum = 0.0;
        foreach (var l in layers) if (l.Kind == 2) { Plane(m.Materials[l.Material], l.Angle, c, hot); sum += (c[0] + c[4] + c[8]) * l.Thickness; }
        return sum;
    }

    /// <summary>The share of a tie between the plane and a shear across that counts: the root of a shear's own 5/6 (WLA of RS23, 2027-01-01).</summary>
    private static readonly double Shared = Math.Sqrt(5.0 / 6);
    private const double G2 = 0.5773502691896258, Turning = 4e-5, Shearing = 512;
    /// <summary>The bending's forces are listed as if the points they are worked out at lay further out, as a plain thick shell's do.</summary>
    private static readonly double Near = G2 / Math.Sqrt(7.0 / 9);
    public const int Moves = 24, Parts = 8;
    private static ReadOnlySpan<double> X => [-1, 1, 1, -1];
    private static ReadOnlySpan<double> Y => [-1, -1, 1, 1];

    /// <summary>The layers' stiffness (11, 22 and 12 in the plane, then bending, then the two shears; eight by eight) and what one degree makes of it.</summary>
    /// <param name="listed">As a nonlinear case lists them: a layer that only stretches gives the bending its stress times its place all the same, and one that only bends the
    /// plane its stress, though neither is in the joint forces (RS18's NA and NZ, SAP2000 26.3, 2027-01-01).</param>
    public static void Stiffness(SolvedMembers m, Layer[] layers, Span<double> d, Span<double> warm, bool listed = false)
    {
        d.Clear(); warm.Clear();
        Span<double> c = stackalloc double[9], hot = stackalloc double[3];
        foreach (var l in layers)
        {
            var across = Plane(m.Materials[l.Material], l.Angle, c, hot);
            // a layer of one point has its stress at its middle alone
            double t = l.Kind == 2 ? 0 : l.Thickness, arm = l.Thickness * l.At, two = l.Kind == 0 || listed && l.Kind == 2 ? arm : 0, back = l.Kind == 0 || listed && l.Kind == 1 ? arm : 0;
            var three = l.Kind == 1 ? 0 : l.Thickness * l.At * l.At + (l.Points > 1 ? l.Thickness * l.Thickness * l.Thickness / 12 : 0);
            for (var i = 0; i < 3; i++)
            {
                for (var j = 0; j < 3; j++)
                {
                    var s = c[3 * i + j];
                    d[8 * i + j] += s * t; d[8 * i + 3 + j] -= s * two; d[8 * (3 + i) + j] -= s * back; d[8 * (3 + i) + 3 + j] += s * three;
                }
                warm[i] += hot[i] * t; warm[3 + i] -= hot[i] * back;
            }
            if (l.Kind == 1) continue;
            var (one, other, both) = Across(m.Materials[l.Material], across);
            d[54] += one * l.Thickness * 5 / 6; d[63] += other * l.Thickness * 5 / 6; d[55] += both * l.Thickness * 5 / 6; d[62] = d[55];
            if (m.Materials[l.Material].Sheet is not { Ties: { } ties } own) continue;
            for (var i = 0; i < 3; i++)
                for (var j = 0; j < 2; j++)
                {
                    var s = Shared * ties[2 * i + j];
                    warm[6 + j] += s * t * (i == 0 ? own.Alpha1 : i == 1 ? own.Alpha2 : own.AlphaS);
                    d[8 * i + 6 + j] += s * t; d[8 * (6 + j) + i] += s * t; d[8 * (3 + i) + 6 + j] -= s * back; d[8 * (6 + j) + 3 + i] -= s * two;
                }
        }
    }

    /// <summary>What one degree stretches and bends the section by when nothing holds it (six); false where nothing in it bends or stretches.</summary>
    public static bool Freely(SolvedMembers m, Layer[] layers, Span<double> free)
    {
        Span<double> d = stackalloc double[64], warm = stackalloc double[8], a = stackalloc double[42];
        Stiffness(m, layers, d, warm);
        for (var i = 0; i < 6; i++) { for (var j = 0; j < 6; j++) a[7 * i + j] = d[8 * i + j]; a[7 * i + 6] = warm[i]; }
        for (var i = 0; i < 6; i++)
        {
            if (!(a[8 * i] > 1e-12 * d[9 * i])) return false;
            for (var r = 0; r < 6; r++)
            {
                if (r == i) continue;
                var by = a[7 * r + i] / a[8 * i];
                for (var j = i; j < 7; j++) a[7 * r + j] -= by * a[7 * i + j];
            }
        }
        for (var i = 0; i < 6; i++) free[i] = a[7 * i + 6] / a[8 * i];
        return true;
    }

    /// <summary>
    /// What each corner's movements (in the plane u, v and the turn about the normal, twelve; across it w and the two slopes, twelve) strain each of the four points by
    /// (<see cref="SolvedShells.QuadX"/>), [point, part, movement]; the turn held at each point, [point, movement]; the change of the shears held, [movement]; and the points' areas.
    /// </summary>
    public static bool Strains(int corners, ReadOnlySpan<double> xy, Span<double> b, Span<double> turn, Span<double> change, Span<double> w)
    {
        b.Clear(); turn.Clear(); change.Clear();
        if (corners == 3) return Three(xy, b, turn, change, w);
        Span<double> lx = stackalloc double[4], ly = stackalloc double[4], cx = stackalloc double[8], cy = stackalloc double[8], mid = stackalloc double[5], jac = stackalloc double[5];
        SolvedShells.Slopes(4, 0, 0, lx, ly, cx, cy);
        SolvedShells.Jacobian(4, xy, lx, ly, mid);
        if (!(mid[4] > 0)) return false;
        // the middle's slopes, and how much of each corner's movement is the corners' moving against each other
        Span<double> mx = stackalloc double[4], my = stackalloc double[4], against = stackalloc double[4];
        double ax = 0, ay = 0;
        for (var k = 0; k < 4; k++) { (mx[k], my[k]) = SolvedShells.ToPlane(mid, lx[k], ly[k]); ax += X[k] * Y[k] * xy[2 * k] / 4; ay += X[k] * Y[k] * xy[2 * k + 1] / 4; }
        for (var k = 0; k < 4; k++) against[k] = X[k] * Y[k] / 4 - ax * mx[k] - ay * my[k];

        // the shear along each of the four sides' middles: across the first and third, then along the second and fourth
        Span<double> side = stackalloc double[4 * Moves], along = stackalloc double[Moves];
        side.Clear();
        ReadOnlySpan<double> sx = [0, 0, -1, 1], sy = [-1, 1, 0, 0];
        for (var s = 0; s < 4; s++)
        {
            SolvedShells.Slopes(4, sx[s], sy[s], lx, ly, cx, cy);
            SolvedShells.Jacobian(4, xy, lx, ly, jac);
            var o = side.Slice(s * Moves, Moves); var from = s < 2 ? 0 : 2;
            for (var k = 0; k < 4; k++)
            {
                var shape = 0.25 * (1 + X[k] * sx[s]) * (1 + Y[k] * sy[s]);
                o[12 + 3 * k] = s < 2 ? lx[k] : ly[k]; o[13 + 3 * k] = -jac[from] * shape; o[14 + 3 * k] = -jac[from + 1] * shape;
            }
        }
        for (var i = 0; i < Moves; i++)
        {
            double one = side[Moves + i] - side[i], two = side[3 * Moves + i] - side[2 * Moves + i];
            along[i] = (one + two) / 4; change[i] = (one - two) / 4;
        }
        for (var g = 0; g < 4; g++)
        {
            double x = SolvedShells.QuadX[g], y = SolvedShells.QuadY[g];
            SolvedShells.Slopes(4, x, y, lx, ly, cx, cy);
            SolvedShells.Jacobian(4, xy, lx, ly, jac);
            if (!(jac[4] > 0)) return false;
            w[g] = jac[4];
            var o = b.Slice(g * Parts * Moves, Parts * Moves); var held = turn.Slice(g * Moves, Moves);
            // the two middle lines' stretches, from their own directions to the element's axes
            double wide = mid[4] / jac[4], a = y * wide, c = x * wide, t00 = mid[3] / mid[4], t01 = -mid[1] / mid[4], t10 = -mid[2] / mid[4], t11 = mid[0] / mid[4];
            for (var k = 0; k < 4; k++)
            {
                int u = 3 * k, v = u + 1, f = 12 + 3 * k + 1;
                for (var way = 0; way < 2; way++)
                {
                    double e1 = a * mid[way] * against[k], e2 = c * mid[2 + way] * against[k];
                    o[u + way] = t00 * t00 * e1 + t01 * t01 * e2; o[Moves + u + way] = t10 * t10 * e1 + t11 * t11 * e2; o[2 * Moves + u + way] = 2 * (t00 * t10 * e1 + t01 * t11 * e2);
                }
                o[u] += mx[k]; o[Moves + v] += my[k]; o[2 * Moves + u] += my[k]; o[2 * Moves + v] += mx[k];
                var (dx, dy) = SolvedShells.ToPlane(jac, lx[k], ly[k]);
                o[3 * Moves + f] = dx; o[4 * Moves + f + 1] = dy; o[5 * Moves + f] = dy; o[5 * Moves + f + 1] = dx;
                held[u] = dy / 2; held[v] = -dx / 2; held[u + 2] = 0.25 * (1 + X[k] * x) * (1 + Y[k] * y);
            }
            for (var i = 12; i < Moves; i++)
                (o[6 * Moves + i], o[7 * Moves + i]) = SolvedShells.ToPlane(jac, (side[i] + side[Moves + i]) / 2 + along[i] * y, (side[2 * Moves + i] + side[3 * Moves + i]) / 2 + along[i] * x);
        }
        return true;
    }

    /// <summary>
    /// The same of three corners: every strain is one and the same all over it, the shears from the three sides' middles as they are at its own middle; the turns about the normal are
    /// held at three points, and how the sides' shears go round is held with 6 times the shear stiffness (RS18's triangle and its warped wall, SAP2000 26.3, to the last digit, 2027-01-01).
    /// </summary>
    private static bool Three(ReadOnlySpan<double> xy, Span<double> b, Span<double> turn, Span<double> change, Span<double> w)
    {
        double x1 = xy[2] - xy[0], y1 = xy[3] - xy[1], x2 = xy[4] - xy[0], y2 = xy[5] - xy[1], twice = x1 * y2 - x2 * y1;
        if (!(twice > 0)) return false;
        w.Clear();
        ReadOnlySpan<double> dx = [(y1 - y2) / twice, y2 / twice, -y1 / twice], dy = [(x2 - x1) / twice, -x2 / twice, x1 / twice];
        // the shear along each side's middle, times the side: 1 to 2, 1 to 3, 2 to 3
        Span<double> side = stackalloc double[3 * Moves];
        side.Clear();
        ReadOnlySpan<int> from = [0, 0, 1], to = [1, 2, 2];
        for (var s = 0; s < 3; s++)
        {
            int i = from[s], j = to[s]; var o = side.Slice(s * Moves, Moves);
            o[12 + 3 * i] = -1; o[12 + 3 * j] = 1;
            o[13 + 3 * i] = o[13 + 3 * j] = -(xy[2 * j] - xy[2 * i]) / 2; o[14 + 3 * i] = o[14 + 3 * j] = -(xy[2 * j + 1] - xy[2 * i + 1]) / 2;
        }
        var held = Math.Sqrt(6.0 / Shearing);
        for (var g = 0; g < 3; g++)
        {
            w[g] = twice / 6;
            var o = b.Slice(g * Parts * Moves, Parts * Moves); var spin = turn.Slice(g * Moves, Moves);
            for (var k = 0; k < 3; k++)
            {
                int u = 3 * k, v = u + 1, f = 12 + 3 * k + 1;
                o[u] = dx[k]; o[Moves + v] = dy[k]; o[2 * Moves + u] = dy[k]; o[2 * Moves + v] = dx[k];
                o[3 * Moves + f] = dx[k]; o[4 * Moves + f + 1] = dy[k]; o[5 * Moves + f] = dy[k]; o[5 * Moves + f + 1] = dx[k];
                spin[u] = dy[k] / 2; spin[v] = -dx[k] / 2; spin[u + 2] = k == g ? 2.0 / 3 : 1.0 / 6;
            }
            for (var i = 12; i < Moves; i++)
            {
                var round = side[Moves + i] - side[i] - side[2 * Moves + i];
                double one = side[i] + round / 3, two = side[Moves + i] - round / 3;
                o[6 * Moves + i] = (y2 * one - y1 * two) / twice; o[7 * Moves + i] = (x1 * two - x2 * one) / twice;
                change[i] = held * round;
            }
        }
        return true;
    }

    /// <summary>The eight forces at each of the four points, less what warmth alone would give; <paramref name="strain"/>, when asked for, the eight strains that make them.</summary>
    /// <param name="pull">As the pull of a P-delta case has them in the plane: the ties to the shears across whole, not by <see cref="Shared"/>, and less what warmth shears it by across
    /// (WLA of RS23 in the linear case after NP, SAP2000 26.3, to the last digit, 2027-01-01).</param>
    public static bool Forces(SolvedMembers m, Layer[] layers, int corners, ReadOnlySpan<double> xy, ReadOnlySpan<double> um, ReadOnlySpan<double> ub, double hot, Span<double> f, Span<double> strain = default, bool listed = false, bool pull = false)
    {
        Span<double> b = stackalloc double[4 * Parts * Moves], turn = stackalloc double[4 * Moves], change = stackalloc double[Moves], w = stackalloc double[4], d = stackalloc double[64], warm = stackalloc double[8], e = stackalloc double[32];
        if (!Strains(corners, xy, b, turn, change, w)) return false;
        Stiffness(m, layers, d, warm, listed);
        Strained(b, um, ub, e);
        for (var g = 0; g < 4; g++)
            for (var i = 0; i < 8; i++) { var s = -hot * warm[i]; for (var j = 0; j < 8; j++) s += d[8 * i + j] * e[8 * g + j]; f[8 * g + i] = s; }
        if (pull)
            foreach (var l in layers)
                if (l.Kind != 1 && m.Materials[l.Material].Sheet is { Ties: { } ties } own)
                    for (var g = 0; g < 4; g++)
                        for (var i = 0; i < 3; i++)
                            for (var j = 0; j < 2; j++) f[8 * g + i] += (l.Kind == 2 ? 0 : l.Thickness) * ties[2 * i + j] * ((1 - Shared) * e[8 * g + 6 + j] - hot * (j == 0 ? own.Slant.One : own.Slant.Two));
        if (!strain.IsEmpty) e.CopyTo(strain);
        return true;
    }

    private static void Strained(ReadOnlySpan<double> b, ReadOnlySpan<double> um, ReadOnlySpan<double> ub, Span<double> e)
    {
        for (var r = 0; r < 32; r++) { var s = 0.0; for (var i = 0; i < 12; i++) s += b[r * Moves + i] * um[i] + b[r * Moves + 12 + i] * ub[i]; e[r] = s; }
    }

    /// <summary>The bending's and the shears' forces as the program lists them, whose change across the element is less than their own.</summary>
    public static void Listed(Span<double> f)
    {
        for (var a = 3; a < 8; a++)
        {
            // the points go up before they go across
            double p = f[a], q = f[16 + a], r = f[24 + a], s = f[8 + a];
            double mean = (p + q + r + s) / 4, x = Near * (q + r - p - s) / 4, y = Near * (r + s - p - q) / 4, both = Near * Near * (p + r - q - s) / 4;
            f[a] = mean - x - y + both; f[16 + a] = mean + x - y - both; f[24 + a] = mean + x + y + both; f[8 + a] = mean - x + y - both;
        }
    }

    /// <summary>The force and moment on each corner's movements: in the plane (twelve) and across it (twelve).</summary>
    public static bool Joints(SolvedMembers m, Layer[] layers, int corners, ReadOnlySpan<double> xy, ReadOnlySpan<double> um, ReadOnlySpan<double> ub, double hot, Span<double> fm, Span<double> fb)
    {
        Span<double> b = stackalloc double[4 * Parts * Moves], turn = stackalloc double[4 * Moves], change = stackalloc double[Moves], w = stackalloc double[4], d = stackalloc double[64], warm = stackalloc double[8], e = stackalloc double[32], all = stackalloc double[Moves];
        if (!Strains(corners, xy, b, turn, change, w)) return false;
        Stiffness(m, layers, d, warm);
        Strained(b, um, ub, e);
        var hold = Turning * (d[0] + d[9] + d[18] + Idle(m, layers));
        all.Clear();
        for (var g = 0; g < 4; g++)
        {
            for (var i = 0; i < 8; i++)
            {
                var s = -hot * warm[i];
                for (var j = 0; j < 8; j++) s += d[8 * i + j] * e[8 * g + j];
                for (var k = 0; k < Moves; k++) all[k] += w[g] * b[(8 * g + i) * Moves + k] * s;
            }
            var spin = 0.0;
            for (var k = 0; k < 12; k++) spin += turn[g * Moves + k] * um[k];
            for (var k = 0; k < 12; k++) all[k] += w[g] * hold * spin * turn[g * Moves + k];
        }
        var apart = 0.0;
        for (var k = 0; k < 12; k++) apart += change[12 + k] * ub[k];
        for (var k = 12; k < Moves; k++) all[k] += Shearing * (d[54] + d[63]) / 2 * apart * change[k];
        all[..12].CopyTo(fm); all[12..].CopyTo(fb);
        return true;
    }
}
