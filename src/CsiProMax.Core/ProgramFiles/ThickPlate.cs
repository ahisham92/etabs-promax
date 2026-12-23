namespace CsiProMax.ProgramFiles;

/// <summary>
/// The bending of a thick shell element, with its shear deformation: SAFE's slabs are thick shells unless the engineer
/// says otherwise, so without it none of a SAFE model's slab forces could be shown at once (Ahmed 2026-12-23).
///
/// NOT PROVEN: no analysed model with a thick shell was there to set it against. It is the published element of the CSI
/// programs' author (E. L. Wilson, "Three-Dimensional Static and Dynamic Analysis of Structures", chapter 8, plate bending
/// with shear deformations): the thin element of <see cref="SolvedShells"/>, which is proven, with the turn at the middle
/// of each side left free instead of being fixed by no shear, and a constant shear along each side. Made very stiff in shear it gives
/// the thin element (a test holds it to that). What the book leaves open is a <see cref="Way"/>; the run takes the
/// one that gives SAFE's own numbers, and when none does it reads the forces from SAFE (SolvedResults.Prove).
/// </summary>
public static class ThickPlate
{
    /// <summary>The ways the element can be made that the evidence we have does not tell apart.</summary>
    [Flags]
    public enum Way
    {
        Plain = 0,
        /// <summary>The curvature of the free turns adds nothing on average over the element, as the drilling part in the plane (the book's; without it a skew element does not hold a plain curve).</summary>
        MeanOut = 1,
        /// <summary>The shears given are the slope of the moments, as for a thin shell, not the shear strain's own.</summary>
        SlopeShears = 2,
    }

    /// <summary>Every way, the book's own first.</summary>
    public static readonly IReadOnlyList<Way> Ways = [Way.MeanOut, Way.Plain, Way.MeanOut | Way.SlopeShears, Way.SlopeShears];

    /// <summary>Three curvatures and two shear strains at each inner point, from the corners' (w and two slopes each) and the sides' free turns.</summary>
    private static bool Strains(int n, ReadOnlySpan<double> xy, ReadOnlySpan<double> d, ReadOnlySpan<double> turns, Way way, Span<double> e, Span<double> w)
    {
        Span<double> q = stackalloc double[16], own = stackalloc double[16], gx = stackalloc double[4], gy = stackalloc double[4], side = stackalloc double[4], sx = stackalloc double[4], sy = stackalloc double[4];
        for (var k = 0; k < n; k++) { q[2 * k] = d[3 * k + 1]; q[2 * k + 1] = d[3 * k + 2]; }
        for (var k = 0; k < n; k++)
        {
            int j = (k + 1) % n, m = 2 * (n + k);
            double x = xy[2 * j] - xy[2 * k], y = xy[2 * j + 1] - xy[2 * k + 1], l = Math.Sqrt(x * x + y * y);
            if (!(l > 0)) return false;
            sx[k] = x / l; sy[k] = y / l;
            q[m] = (q[2 * k] + q[2 * j]) / 2; q[m + 1] = (q[2 * k + 1] + q[2 * j + 1]) / 2;
            own[m] = sx[k] * turns[k]; own[m + 1] = sy[k] * turns[k];
            // the slope of the side less its mean turn: the shear along it
            side[k] = (d[3 * j] - d[3 * k]) / l - (sx[k] * q[m] + sy[k] * q[m + 1]) - 2.0 / 3 * turns[k];
        }
        // each corner's shear is the one that gives those of its two sides
        for (var k = 0; k < n; k++)
        {
            var p = (k + n - 1) % n;
            var det = sx[k] * sy[p] - sy[k] * sx[p];
            if (Math.Abs(det) < 1e-9) return false;
            gx[k] = (side[k] * sy[p] - side[p] * sy[k]) / det; gy[k] = (side[p] * sx[k] - side[k] * sx[p]) / det;
        }
        Span<double> lx = stackalloc double[4], ly = stackalloc double[4], cx = stackalloc double[8], cy = stackalloc double[8], jac = stackalloc double[5], mean = stackalloc double[3];
        double area = 0;
        for (var g = 0; g < n; g++)
        {
            double x = n == 4 ? SolvedShells.QuadX[g] : SolvedShells.TriX[g], y = n == 4 ? SolvedShells.QuadY[g] : SolvedShells.TriY[g];
            SolvedShells.Slopes(n, x, y, lx, ly, cx, cy);
            SolvedShells.Jacobian(n, xy, lx, ly, jac);
            if (!(jac[4] > 0)) return false;
            w[g] = jac[4] * (n == 4 ? 1 : 1.0 / 6);
            area += w[g];
            var o = e.Slice(5 * g, 5);
            o.Clear();
            for (var k = 0; k < 2 * n; k++)
            {
                var (a, b) = SolvedShells.ToPlane(jac, cx[k], cy[k]);
                double q1 = q[2 * k] + own[2 * k], q2 = q[2 * k + 1] + own[2 * k + 1];
                o[0] += a * q1; o[1] += b * q2; o[2] += b * q1 + a * q2;
                mean[0] += w[g] * a * own[2 * k]; mean[1] += w[g] * b * own[2 * k + 1]; mean[2] += w[g] * (b * own[2 * k] + a * own[2 * k + 1]);
            }
            for (var k = 0; k < n; k++)
            {
                var v = n == 4 ? 0.25 * (1 + SolvedShells.CornerX[k] * x) * (1 + SolvedShells.CornerY[k] * y) : k == 0 ? 1 - x - y : k == 1 ? x : y;
                o[3] += v * gx[k]; o[4] += v * gy[k];
            }
        }
        if (way.HasFlag(Way.MeanOut)) for (var g = 0; g < n; g++) for (var a = 0; a < 3; a++) e[5 * g + a] -= mean[a] / area;
        return true;
    }

    /// <summary>M11, M22, M12, V13 and V23 (in the element's own plane) at each inner point.</summary>
    /// <param name="n">3 or 4 corners.</param>
    /// <param name="xy">The corners in the element's plane.</param>
    /// <param name="d">Each corner's movement across the plane and its two slopes.</param>
    public static bool Forces(int n, ReadOnlySpan<double> xy, ReadOnlySpan<double> d, SolvedMembers.ShellSection sec, SolvedMembers.Material mat, Way way, Span<double> five)
    {
        Span<double> e = stackalloc double[20], w = stackalloc double[4], one = stackalloc double[80], s = stackalloc double[80], turns = stackalloc double[4], none = stackalloc double[12];
        Span<double> k = stackalloc double[16], f = stackalloc double[4];
        if (!Strains(n, xy, d, turns, way, e, w)) return false;
        Stresses(n, e, sec, mat, five);
        // the free turns are the ones that leave no force on them
        for (var i = 0; i < n; i++)
        {
            turns.Clear(); turns[i] = 1;
            if (!Strains(n, xy, none, turns, way, one.Slice(20 * i, 20), w)) return false;
            Stresses(n, one.Slice(20 * i, 20), sec, mat, s.Slice(20 * i, 20));
        }
        for (var i = 0; i < n; i++)
        {
            f[i] = -Work(n, one.Slice(20 * i, 20), five, w);
            for (var j = 0; j < n; j++) k[4 * i + j] = Work(n, one.Slice(20 * i, 20), s.Slice(20 * j, 20), w);
        }
        if (!Solve(n, k, f)) return false;
        for (var i = 0; i < n; i++) for (var a = 0; a < 5 * n; a++) five[a] += f[i] * s[20 * i + a];
        return true;
    }

    /// <summary>The force and two moments each corner takes, against <paramref name="d"/>'s movement and slopes.</summary>
    public static bool Joints(int n, ReadOnlySpan<double> xy, ReadOnlySpan<double> d, SolvedMembers.ShellSection sec, SolvedMembers.Material mat, Way way, Span<double> rows)
    {
        Span<double> five = stackalloc double[20], e = stackalloc double[20], w = stackalloc double[4], one = stackalloc double[12], turns = stackalloc double[4];
        if (!Forces(n, xy, d, sec, mat, way, five)) return false;
        for (var i = 0; i < 3 * n; i++)
        {
            one.Clear(); one[i] = 1;
            if (!Strains(n, xy, one, turns, way, e, w)) return false;
            rows[i] = Work(n, e, five, w);
        }
        return true;
    }

    private static void Stresses(int n, ReadOnlySpan<double> e, SolvedMembers.ShellSection sec, SolvedMembers.Material mat, Span<double> o)
    {
        double t = sec.BendingThickness, bend = mat.E / (1 - mat.Nu * mat.Nu) * t * t * t / 12, shear = 5.0 / 6 * mat.G * sec.Thickness;
        for (var g = 0; g < n; g++)
        {
            SolvedShells.Stiff(bend, mat.Nu, sec.Modifiers, 3, e[5 * g], e[5 * g + 1], e[5 * g + 2], o.Slice(5 * g, 3));
            o[5 * g + 3] = shear * sec.Shear13 * e[5 * g + 3]; o[5 * g + 4] = shear * sec.Shear23 * e[5 * g + 4];
        }
    }

    private static double Work(int n, ReadOnlySpan<double> e, ReadOnlySpan<double> s, ReadOnlySpan<double> w)
    {
        double sum = 0;
        for (var g = 0; g < n; g++) for (var a = 0; a < 5; a++) sum += w[g] * e[5 * g + a] * s[5 * g + a];
        return sum;
    }

    /// <summary>Solves for a few unknowns in place, the largest pivot first; false when they are not held.</summary>
    private static bool Solve(int n, Span<double> k, Span<double> f)
    {
        for (var c = 0; c < n; c++)
        {
            var p = c;
            for (var r = c + 1; r < n; r++) if (Math.Abs(k[4 * r + c]) > Math.Abs(k[4 * p + c])) p = r;
            if (!(Math.Abs(k[4 * p + c]) > 0)) return false;
            if (p != c) { for (var j = 0; j < n; j++) (k[4 * c + j], k[4 * p + j]) = (k[4 * p + j], k[4 * c + j]); (f[c], f[p]) = (f[p], f[c]); }
            for (var r = c + 1; r < n; r++)
            {
                var by = k[4 * r + c] / k[4 * c + c];
                for (var j = c; j < n; j++) k[4 * r + j] -= by * k[4 * c + j];
                f[r] -= by * f[c];
            }
        }
        for (var r = n - 1; r >= 0; r--)
        {
            for (var j = r + 1; j < n; j++) f[r] -= k[4 * r + j] * f[j];
            f[r] /= k[4 * r + r];
        }
        return true;
    }
}
