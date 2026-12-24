namespace CsiProMax.ProgramFiles;

/// <summary>
/// The bending of a thick shell element, with its shear deformation: SAFE's slabs are thick shells unless the engineer
/// says otherwise, and many SAP2000 and ETABS slabs are too (Ahmed 2026-12-23).
///
/// Four corners: learnt from SAP2000 26.3's own numbers on a model of thick slabs and walls (s5-thick, 2026-12-24), whose
/// stiffness it gives to every digit the program prints. It starts from the published element of the CSI programs' author
/// (E. L. Wilson, "Three-Dimensional Static and Dynamic Analysis of Structures", chapter 8), with more in it than the book has:
/// - both turns of the middle of each side are free, and two more inside the element that are zero on its edges; all ten are
///   the ones that leave no force on them, and the curvature they add is nothing on average;
/// - the shear along a side is its slope less its mean turn, with 2/3 of the free turn along it; the four sides give the
///   shear inside as a constant and one part that changes across the element (what turns round and round is left out);
/// - the spin of the turns is held by a stiffness of 10,000 times the plate's E t3/12;
/// - eight inner points: 4 at 0.88 of the way to the corners and 4 at 0.68 of the way to the sides' middles.
/// Not told apart yet: how a skew element shares its shears, and what a stiffness modifier or another Poisson's ratio
/// does to the spin. Each run checks the first load cases against the program's own numbers and reads the rest from the
/// program when one differs (SolvedResults.Prove). Three corners are left to the program.
/// </summary>
public static class ThickPlate
{
    /// <summary>The ways the element can be made that the evidence we have does not tell apart: one now, SAP2000's own (2026-12-24).</summary>
    [Flags]
    public enum Way
    {
        Plain = 0,
    }

    /// <summary>Every way, the likeliest first.</summary>
    public static readonly IReadOnlyList<Way> Ways = [Way.Plain];

    private const int Corner = 12, Inner = 10, All = Corner + Inner, Points = 8, Parts = 6;
    private const double Spin = 1e4;
    private static readonly double Far = Math.Sqrt(7.0 / 9), Mid = Math.Sqrt(7.0 / 15);
    private static readonly double[] PointX = [-Far, Far, Far, -Far, 0, Mid, 0, -Mid], PointY = [-Far, -Far, Far, Far, -Mid, 0, Mid, 0];

    /// <summary>
    /// What each corner's movement and two slopes, then the free turns, give at each inner point: three curvatures, two
    /// shear strains and the spin. <paramref name="b"/> is [point, part, movement].
    /// </summary>
    private static bool Strains(ReadOnlySpan<double> xy, Span<double> b, Span<double> w)
    {
        b.Clear();
        Span<double> side = stackalloc double[4 * All], sx = stackalloc double[4], sy = stackalloc double[4], node = stackalloc double[8 * All];
        side.Clear();
        for (var k = 0; k < 4; k++)
        {
            var j = (k + 1) % 4;
            double x = xy[2 * j] - xy[2 * k], y = xy[2 * j + 1] - xy[2 * k + 1], l = Math.Sqrt(x * x + y * y);
            if (!(l > 0)) return false;
            sx[k] = x / l; sy[k] = y / l;
            var o = side.Slice(k * All, All);
            o[3 * j] = 1 / l; o[3 * k] = -1 / l;
            o[3 * j + 1] = o[3 * k + 1] = -sx[k] / 2; o[3 * j + 2] = o[3 * k + 2] = -sy[k] / 2;
            o[Corner + 2 * k] = -2.0 / 3 * sx[k]; o[Corner + 2 * k + 1] = -2.0 / 3 * sy[k];
        }
        // each corner's shear is the one that gives those of its two sides
        for (var k = 0; k < 4; k++)
        {
            var p = (k + 3) % 4;
            var det = sx[k] * sy[p] - sy[k] * sx[p];
            if (Math.Abs(det) < 1e-9) return false;
            for (var i = 0; i < All; i++)
            {
                double one = side[k * All + i], two = side[p * All + i];
                node[2 * k * All + i] = (one * sy[p] - two * sy[k]) / det; node[(2 * k + 1) * All + i] = (two * sx[k] - one * sx[p]) / det;
            }
        }
        Span<double> lx = stackalloc double[4], ly = stackalloc double[4], cx = stackalloc double[8], cy = stackalloc double[8], jac = stackalloc double[5];
        Span<double> mean = stackalloc double[5 * All], across = stackalloc double[All], ax = stackalloc double[Points], ay = stackalloc double[Points];
        mean.Clear(); across.Clear();
        double area = 0;
        for (var g = 0; g < Points; g++)
        {
            double x = PointX[g], y = PointY[g];
            SolvedShells.Slopes(4, x, y, lx, ly, cx, cy);
            SolvedShells.Jacobian(4, xy, lx, ly, jac);
            if (!(jac[4] > 0)) return false;
            w[g] = jac[4] * (g < 4 ? 9.0 / 49 : 40.0 / 49);
            area += w[g];
            var o = b.Slice(g * Parts * All, Parts * All);
            void Turn(Span<double> to, int first, int second, double fx, double fy, ReadOnlySpan<double> j)
            {
                var (dx, dy) = SolvedShells.ToPlane(j, fx, fy);
                to[first] = dx; to[2 * All + first] = dy; to[5 * All + first] = dy / 2;
                to[All + second] = dy; to[2 * All + second] = dx; to[5 * All + second] = -dx / 2;
            }
            for (var k = 0; k < 4; k++)
            {
                Turn(o, 3 * k + 1, 3 * k + 2, lx[k], ly[k], jac);
                Turn(o, Corner + 2 * k, Corner + 2 * k + 1, cx[4 + k], cy[4 + k], jac);
            }
            Turn(o, Corner + 8, Corner + 9, -2 * x * (1 - y * y), -2 * y * (1 - x * x), jac);
            for (var k = 0; k < 4; k++)
            {
                var v = 0.25 * (1 + SolvedShells.CornerX[k] * x) * (1 + SolvedShells.CornerY[k] * y);
                for (var i = 0; i < All; i++) { o[3 * All + i] += v * node[2 * k * All + i]; o[4 * All + i] += v * node[(2 * k + 1) * All + i]; }
            }
            for (var i = 0; i < All; i++) for (var a = i < Corner ? 3 : 0; a < 5; a++) mean[a * All + i] += w[g] * o[a * All + i];
            (ax[g], ay[g]) = SolvedShells.ToPlane(jac, y, x);
        }
        // the shear: its mean, and the one part that changes across the element
        double mx = 0, my = 0, size = 0;
        for (var g = 0; g < Points; g++) { mx += w[g] * ax[g] / area; my += w[g] * ay[g] / area; }
        for (var g = 0; g < Points; g++)
        {
            ax[g] -= mx; ay[g] -= my;
            size += w[g] * (ax[g] * ax[g] + ay[g] * ay[g]);
            for (var i = 0; i < All; i++) across[i] += w[g] * (ax[g] * b[(g * Parts + 3) * All + i] + ay[g] * b[(g * Parts + 4) * All + i]);
        }
        for (var g = 0; g < Points; g++)
        {
            var o = b.Slice(g * Parts * All, Parts * All);
            for (var i = Corner; i < All; i++) for (var a = 0; a < 3; a++) o[a * All + i] -= mean[a * All + i] / area;
            for (var i = 0; i < All; i++)
            {
                o[3 * All + i] = mean[3 * All + i] / area + ax[g] * across[i] / size;
                o[4 * All + i] = mean[4 * All + i] / area + ay[g] * across[i] / size;
            }
        }
        return true;
    }

    /// <summary>Six forces at each inner point, with the free turns at rest; <paramref name="s"/> is [point, part].</summary>
    private static bool Rest(ReadOnlySpan<double> b, ReadOnlySpan<double> w, ReadOnlySpan<double> d, SolvedMembers.ShellSection sec, SolvedMembers.Material mat, Span<double> s)
    {
        Span<double> e = stackalloc double[Points * Parts], one = stackalloc double[Points * Parts], held = stackalloc double[Inner * Points * Parts], k = stackalloc double[Inner * Inner], f = stackalloc double[Inner];
        for (var a = 0; a < Points * Parts; a++) { double v = 0; for (var i = 0; i < Corner; i++) v += b[a * All + i] * d[i]; e[a] = v; }
        Stresses(e, sec, mat, s);
        for (var i = 0; i < Inner; i++)
        {
            for (var a = 0; a < Points * Parts; a++) one[a] = b[a * All + Corner + i];
            Stresses(one, sec, mat, held.Slice(i * Points * Parts, Points * Parts));
        }
        for (var i = 0; i < Inner; i++)
        {
            f[i] = -Work(b, w, s, Corner + i);
            for (var j = 0; j < Inner; j++) k[Inner * i + j] = j < i ? k[Inner * j + i] : Work(b, w, held.Slice(j * Points * Parts, Points * Parts), Corner + i);
        }
        if (!Solve(Inner, k, f)) return false;
        for (var i = 0; i < Inner; i++) for (var a = 0; a < Points * Parts; a++) s[a] += f[i] * held[i * Points * Parts + a];
        return true;
    }

    /// <summary>
    /// M11, M22, M12, V13 and V23 (in the element's own plane) at each of the thin element's inner points
    /// (<see cref="SolvedShells.QuadX"/>), so they are taken to the corners the same way: the moments go straight from the four points
    /// by the corners, the shears are the same over the whole element.
    /// </summary>
    /// <param name="n">3 or 4 corners; three are not worked out.</param>
    /// <param name="xy">The corners in the element's plane.</param>
    /// <param name="d">Each corner's movement across the plane and its two slopes.</param>
    public static bool Forces(int n, ReadOnlySpan<double> xy, ReadOnlySpan<double> d, SolvedMembers.ShellSection sec, SolvedMembers.Material mat, Way way, Span<double> five)
    {
        Span<double> b = stackalloc double[Points * Parts * All], w = stackalloc double[Points], s = stackalloc double[Points * Parts];
        if (n != 4 || !Strains(xy, b, w) || !Rest(b, w, d, sec, mat, s)) return false;
        double area = 0, v1 = 0, v2 = 0;
        for (var g = 0; g < Points; g++) { area += w[g]; v1 += w[g] * s[g * Parts + 3]; v2 += w[g] * s[g * Parts + 4]; }
        for (var g = 0; g < 4; g++)
        {
            for (var a = 0; a < 3; a++)
            {
                double v = 0;
                for (var p = 0; p < 4; p++) v += 0.25 * (1 + SolvedShells.QuadX[g] / PointX[p]) * (1 + SolvedShells.QuadY[g] / PointY[p]) * s[p * Parts + a];
                five[5 * g + a] = v;
            }
            five[5 * g + 3] = v1 / area; five[5 * g + 4] = v2 / area;
        }
        return true;
    }

    /// <summary>The force and two moments each corner takes, against <paramref name="d"/>'s movement and slopes.</summary>
    public static bool Joints(int n, ReadOnlySpan<double> xy, ReadOnlySpan<double> d, SolvedMembers.ShellSection sec, SolvedMembers.Material mat, Way way, Span<double> rows)
    {
        Span<double> b = stackalloc double[Points * Parts * All], w = stackalloc double[Points], s = stackalloc double[Points * Parts];
        if (n != 4 || !Strains(xy, b, w) || !Rest(b, w, d, sec, mat, s)) return false;
        for (var i = 0; i < Corner; i++) rows[i] = Work(b, w, s, i);
        return true;
    }

    private static void Stresses(ReadOnlySpan<double> e, SolvedMembers.ShellSection sec, SolvedMembers.Material mat, Span<double> o)
    {
        double t = sec.BendingThickness, plate = mat.E * t * t * t / 12, bend = plate / (1 - mat.Nu * mat.Nu), shear = 5.0 / 6 * mat.G * sec.Thickness;
        for (var g = 0; g < Points; g++)
        {
            SolvedShells.Stiff(bend, mat.Nu, sec.Modifiers, 3, e[Parts * g], e[Parts * g + 1], e[Parts * g + 2], o.Slice(Parts * g, 3));
            o[Parts * g + 3] = shear * sec.Shear13 * e[Parts * g + 3]; o[Parts * g + 4] = shear * sec.Shear23 * e[Parts * g + 4];
            o[Parts * g + 5] = Spin * plate * e[Parts * g + 5];
        }
    }

    /// <summary>The force on one movement.</summary>
    private static double Work(ReadOnlySpan<double> b, ReadOnlySpan<double> w, ReadOnlySpan<double> s, int at)
    {
        double sum = 0;
        for (var g = 0; g < Points; g++) for (var a = 0; a < Parts; a++) sum += w[g] * b[(g * Parts + a) * All + at] * s[g * Parts + a];
        return sum;
    }

    /// <summary>Solves for a few unknowns in place, the largest pivot first; false when they are not held.</summary>
    private static bool Solve(int n, Span<double> k, Span<double> f)
    {
        for (var c = 0; c < n; c++)
        {
            var p = c;
            for (var r = c + 1; r < n; r++) if (Math.Abs(k[Inner * r + c]) > Math.Abs(k[Inner * p + c])) p = r;
            if (!(Math.Abs(k[Inner * p + c]) > 0)) return false;
            if (p != c) { for (var j = 0; j < n; j++) (k[Inner * c + j], k[Inner * p + j]) = (k[Inner * p + j], k[Inner * c + j]); (f[c], f[p]) = (f[p], f[c]); }
            for (var r = c + 1; r < n; r++)
            {
                var by = k[Inner * r + c] / k[Inner * c + c];
                for (var j = c; j < n; j++) k[Inner * r + j] -= by * k[Inner * c + j];
                f[r] -= by * f[c];
            }
        }
        for (var r = n - 1; r >= 0; r--)
        {
            for (var j = r + 1; j < n; j++) f[r] -= k[Inner * r + j] * f[j];
            f[r] /= k[Inner * r + r];
        }
        return true;
    }
}
