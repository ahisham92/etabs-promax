namespace CsiProMax.ProgramFiles;

/// <summary>
/// The bending of a thick shell element, with its shear deformation: SAFE's slabs are thick shells unless the engineer
/// says otherwise, and many SAP2000 and ETABS slabs are too (Ahmed 2026-12-23).
///
/// Learnt from SAP2000 26.3's own numbers: a model of thick slabs and walls (s5-thick), then 22 loose elements of every kind,
/// each corner moved each way in turn (TS1, 2026-12-24: square, long, skew and warped ones, three corners, other concretes,
/// thicknesses and stiffness modifiers, axes turned). It gives their stiffness and forces to every digit the program prints. It
/// starts from the published element of the CSI programs' author (E. L. Wilson, "Three-Dimensional Static and Dynamic Analysis
/// of Structures", chapter 8), with more in it than the book has:
/// - both turns of the middle of each side are free, and with four corners two more inside the element that are zero on its
///   edges; all of them are the ones that leave no force on them, and the curvature they add is nothing on average;
/// - the slip of each side is its rise less its mean turn along it, with 2/3 of the free turn; the slips round the element add
///   up to something, and an equal part of that is taken off each side. The shear inside goes from side to side in the element's
///   own coordinates (four corners), or is the one that gives all three slips (three corners);
/// - the spin of the turns is held by 4,000 times the sum of the plate's three stiffnesses (11, 22 and 12), modifiers and all;
/// - the shear takes the section's bending thickness, not its membrane one;
/// - eight inner points (4 at 0.88 of the way to the corners, 4 at 0.68 of the way to the sides' middles), or three;
/// - the shear forces listed are the plain mean of those at the points by the corners.
/// Each run still checks its first load cases against the program's own numbers (SolvedResults.Prove).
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

    // Laid out for four corners; three use the first 9 of the 12 corner movements and the first 6 of the 10 free turns.
    private const int Corner = 12, Inner = 10, All = Corner + Inner, Points = 8, Parts = 6;
    private const double Spin = 4e3;
    private static readonly double Far = Math.Sqrt(7.0 / 9), Mid = Math.Sqrt(7.0 / 15);
    private static readonly double[] PointX = [-Far, Far, Far, -Far, 0, Mid, 0, -Mid], PointY = [-Far, -Far, Far, Far, -Mid, 0, Mid, 0];
    private static readonly double[] ThreeX = [1.0 / 6, 2.0 / 3, 1.0 / 6], ThreeY = [1.0 / 6, 1.0 / 6, 2.0 / 3];

    private static int PointsOf(int n) => n == 4 ? Points : 3;

    private static int FreeOf(int n) => n == 4 ? Inner : 6;

    /// <summary>
    /// What each corner's movement and two slopes, then the free turns, give at each inner point: three curvatures, two
    /// shear strains and the spin. <paramref name="b"/> is [point, part, movement].
    /// </summary>
    private static bool Strains(int n, ReadOnlySpan<double> xy, Span<double> b, Span<double> w)
    {
        b.Clear();
        Span<double> slip = stackalloc double[4 * All], round = stackalloc double[All];
        slip.Clear(); round.Clear();
        for (var k = 0; k < n; k++)
        {
            var j = (k + 1) % n;
            double x = xy[2 * j] - xy[2 * k], y = xy[2 * j + 1] - xy[2 * k + 1];
            var o = slip.Slice(k * All, All);
            o[3 * j] = 1; o[3 * k] = -1;
            o[3 * j + 1] = o[3 * k + 1] = -x / 2; o[3 * j + 2] = o[3 * k + 2] = -y / 2;
            o[Corner + 2 * k] = -2.0 / 3 * x; o[Corner + 2 * k + 1] = -2.0 / 3 * y;
            for (var i = 0; i < All; i++) round[i] += o[i] / n;
        }
        for (var k = 0; k < n; k++) for (var i = 0; i < All; i++) slip[k * All + i] -= round[i];

        Span<double> lx = stackalloc double[4], ly = stackalloc double[4], cx = stackalloc double[8], cy = stackalloc double[8], jac = stackalloc double[5];
        Span<double> mean = stackalloc double[3 * All];
        mean.Clear();
        double area = 0;
        var points = PointsOf(n);
        for (var g = 0; g < points; g++)
        {
            double x = n == 4 ? PointX[g] : ThreeX[g], y = n == 4 ? PointY[g] : ThreeY[g];
            SolvedShells.Slopes(n, x, y, lx, ly, cx, cy);
            SolvedShells.Jacobian(n, xy, lx, ly, jac);
            if (!(jac[4] > 0)) return false;
            w[g] = jac[4] * (n == 3 ? 1.0 / 6 : g < 4 ? 9.0 / 49 : 40.0 / 49);
            area += w[g];
            var o = b.Slice(g * Parts * All, Parts * All);
            void Turn(Span<double> to, int first, double fx, double fy, ReadOnlySpan<double> j)
            {
                var (dx, dy) = SolvedShells.ToPlane(j, fx, fy);
                to[first] = dx; to[2 * All + first] = dy; to[5 * All + first] = dy / 2;
                to[All + first + 1] = dy; to[2 * All + first + 1] = dx; to[5 * All + first + 1] = -dx / 2;
            }
            for (var k = 0; k < n; k++)
            {
                Turn(o, 3 * k + 1, lx[k], ly[k], jac);
                Turn(o, Corner + 2 * k, cx[n + k], cy[n + k], jac);
            }
            if (n == 4) Turn(o, Corner + 8, -2 * x * (1 - y * y), -2 * y * (1 - x * x), jac);
            for (var i = 0; i < All; i++)
            {
                double along = n == 3 ? slip[i] : 0.25 * ((1 - y) * slip[i] - (1 + y) * slip[2 * All + i]);
                double across = n == 3 ? -slip[2 * All + i] : 0.25 * ((1 + x) * slip[All + i] - (1 - x) * slip[3 * All + i]);
                (o[3 * All + i], o[4 * All + i]) = SolvedShells.ToPlane(jac, along, across);
            }
            for (var a = 0; a < 3; a++) for (var i = Corner; i < All; i++) mean[a * All + i] += w[g] * o[a * All + i];
        }
        for (var g = 0; g < points; g++) for (var a = 0; a < 3; a++) for (var i = Corner; i < All; i++) b[(g * Parts + a) * All + i] -= mean[a * All + i] / area;
        return true;
    }

    /// <summary>Six forces at each inner point, with the free turns at rest; <paramref name="s"/> is [point, part].</summary>
    private static bool Rest(int n, ReadOnlySpan<double> b, ReadOnlySpan<double> w, ReadOnlySpan<double> d, SolvedMembers.ShellSection sec, SolvedMembers.Material mat, Span<double> s, SolvedMembers.ShellSection? shown = null, ReadOnlySpan<double> bent = default)
    {
        int points = PointsOf(n), free = FreeOf(n), size = points * Parts;
        Span<double> e = stackalloc double[Points * Parts], one = stackalloc double[Points * Parts], held = stackalloc double[Inner * Points * Parts], k = stackalloc double[Inner * Inner], f = stackalloc double[Inner];
        for (var a = 0; a < size; a++) { double v = 0; for (var i = 0; i < 3 * n; i++) v += b[a * All + i] * d[i]; e[a] = v; }
        // less what it bends by if nothing holds it: the last three of six
        if (!bent.IsEmpty)
            for (var g = 0; g < points; g++)
                for (var a = 0; a < 3; a++) e[g * Parts + a] -= bent[3 + a];
        Stresses(points, e, sec, mat, s);
        for (var i = 0; i < free; i++)
        {
            for (var a = 0; a < size; a++) one[a] = b[a * All + Corner + i];
            Stresses(points, one, sec, mat, held.Slice(i * Points * Parts, size));
        }
        for (var i = 0; i < free; i++)
        {
            f[i] = -Work(points, b, w, s, Corner + i);
            for (var j = 0; j < free; j++) k[Inner * i + j] = j < i ? k[Inner * j + i] : Work(points, b, w, held.Slice(j * Points * Parts, size), Corner + i);
        }
        if (!Solve(free, k, f)) return false;
        for (var i = 0; i < free; i++) for (var a = 0; a < size; a++) s[a] += f[i] * held[i * Points * Parts + a];
        // the same strains as another section's forces, where the free turns are still this one's
        if (shown is null || ReferenceEquals(shown, sec)) return true;
        for (var i = 0; i < free; i++) for (var a = 0; a < size; a++) e[a] += f[i] * b[a * All + Corner + i];
        Stresses(points, e, shown, mat, s);
        return true;
    }

    /// <summary>
    /// M11, M22, M12, V13 and V23 (in the element's own plane) at each of the thin element's inner points
    /// (<see cref="SolvedShells.QuadX"/>), so they are taken to the corners the same way: the moments go straight from the
    /// points by the corners, the shears are the same over the whole element.
    /// </summary>
    /// <param name="n">3 or 4 corners.</param>
    /// <param name="xy">The corners in the element's plane, whose axes are the element's own (its stiffness modifiers lie along them).</param>
    /// <param name="d">Each corner's movement across the plane and its two slopes.</param>
    /// <param name="shown">The section whose forces its strains are given as, when it is another.</param>
    public static bool Forces(int n, ReadOnlySpan<double> xy, ReadOnlySpan<double> d, SolvedMembers.ShellSection sec, SolvedMembers.Material mat, Way way, Span<double> five, SolvedMembers.ShellSection? shown = null, ReadOnlySpan<double> free = default)
    {
        Span<double> b = stackalloc double[Points * Parts * All], w = stackalloc double[Points], s = stackalloc double[Points * Parts];
        if (!Strains(n, xy, b, w) || !Rest(n, b, w, d, sec, mat, s, shown, free)) return false;
        double v1 = 0, v2 = 0;
        for (var g = 0; g < n; g++) { v1 += s[g * Parts + 3] / n; v2 += s[g * Parts + 4] / n; }
        for (var g = 0; g < n; g++)
        {
            for (var a = 0; a < 3; a++)
            {
                double v = 0;
                for (var p = 0; p < n; p++)
                    v += s[p * Parts + a] * (n == 4 ? 0.25 * (1 + SolvedShells.QuadX[g] / PointX[p]) * (1 + SolvedShells.QuadY[g] / PointY[p])
                        : 2 * (p == 0 ? 1 - SolvedShells.TriX[g] - SolvedShells.TriY[g] : p == 1 ? SolvedShells.TriX[g] : SolvedShells.TriY[g]) - 1.0 / 3);
                five[5 * g + a] = v;
            }
            five[5 * g + 3] = v1; five[5 * g + 4] = v2;
        }
        return true;
    }

    /// <summary>The force and two moments each corner takes, against <paramref name="d"/>'s movement and slopes.</summary>
    public static bool Joints(int n, ReadOnlySpan<double> xy, ReadOnlySpan<double> d, SolvedMembers.ShellSection sec, SolvedMembers.Material mat, Way way, Span<double> rows, ReadOnlySpan<double> free = default)
    {
        Span<double> b = stackalloc double[Points * Parts * All], w = stackalloc double[Points], s = stackalloc double[Points * Parts];
        if (!Strains(n, xy, b, w) || !Rest(n, b, w, d, sec, mat, s, null, free)) return false;
        for (var i = 0; i < 3 * n; i++) rows[i] = Work(PointsOf(n), b, w, s, i);
        return true;
    }

    /// <summary>What a bending given to the element, six values for each corner of which the last three are the bending, puts on its corners' movements.</summary>
    internal static bool Loads(int n, ReadOnlySpan<double> xy, SolvedMembers.ShellSection sec, SolvedMembers.Material mat, ReadOnlySpan<double> bent, Span<double> rows)
    {
        Span<double> b = stackalloc double[Points * Parts * All], w = stackalloc double[Points], e = stackalloc double[Points * Parts], s = stackalloc double[Points * Parts];
        if (!Strains(n, xy, b, w)) return false;
        e.Clear();
        for (var g = 0; g < PointsOf(n); g++)
            for (var a = 0; a < 3; a++)
                for (var c = 0; c < n; c++) e[g * Parts + a] += bent[6 * c + 3 + a] * SolvedShells.Shape(n, c, n == 4 ? PointX[g] : ThreeX[g], n == 4 ? PointY[g] : ThreeY[g]);
        Stresses(PointsOf(n), e, sec, mat, s);
        for (var i = 0; i < 3 * n; i++) rows[i] = Work(PointsOf(n), b, w, s, i);
        return true;
    }

    /// <summary>
    /// What a nonlinear case of SAP2000 takes off the joint forces of an element with four corners that is bent by warmth or a given bending, which would move its corners as
    /// <paramref name="d"/> if nothing held it: the moments of those movements at the four points by the corners alone, each for the area at the plain two by two points, with the
    /// free turns then at rest against them (RS31, SAP2000 26.3, 2027-01-02: six elements alone, held all round, each corner in turn and all together).
    /// </summary>
    internal static bool Held(int n, ReadOnlySpan<double> xy, ReadOnlySpan<double> d, SolvedMembers.ShellSection sec, SolvedMembers.Material mat, Span<double> rows)
    {
        Span<double> b = stackalloc double[Points * Parts * All], w = stackalloc double[Points], s = stackalloc double[Points * Parts], four = stackalloc double[Points];
        if (!Strains(n, xy, b, w) || !Rest(n, b, w, d, sec, mat, s)) return false;
        Span<double> lx = stackalloc double[4], ly = stackalloc double[4], cx = stackalloc double[8], cy = stackalloc double[8], jac = stackalloc double[5];
        four.Clear();
        for (var g = 0; g < 4; g++)
        {
            SolvedShells.Slopes(n, PointX[g] / Far / Math.Sqrt(3), PointY[g] / Far / Math.Sqrt(3), lx, ly, cx, cy);
            SolvedShells.Jacobian(n, xy, lx, ly, jac);
            four[g] = jac[4];
        }
        for (var g = 0; g < Points; g++) for (var a = 3; a < Parts; a++) s[g * Parts + a] = 0;
        // the free turns are let go against these moments, with the element's whole stiffness
        int free = FreeOf(n), size = Points * Parts;
        Span<double> one = stackalloc double[Points * Parts], held = stackalloc double[Inner * Points * Parts], k = stackalloc double[Inner * Inner], f = stackalloc double[Inner];
        for (var i = 0; i < free; i++)
        {
            for (var a = 0; a < size; a++) one[a] = b[a * All + Corner + i];
            Stresses(Points, one, sec, mat, held.Slice(i * size, size));
            f[i] = -Work(Points, b, four, s, Corner + i);
        }
        for (var i = 0; i < free; i++) for (var j = 0; j < free; j++) k[Inner * i + j] = Work(Points, b, w, held.Slice(j * size, size), Corner + i);
        if (!Solve(free, k, f)) return false;
        for (var i = 0; i < 3 * n; i++)
        {
            rows[i] = Work(Points, b, four, s, i);
            for (var j = 0; j < free; j++) rows[i] += f[j] * Work(Points, b, w, held.Slice(j * size, size), i);
        }
        return true;
    }

    private static void Stresses(int points, ReadOnlySpan<double> e, SolvedMembers.ShellSection sec, SolvedMembers.Material mat, Span<double> o)
    {
        double t = sec.BendingThickness, bend = mat.Flat * t * t * t / 12, shear = 5.0 / 6 * t;
        var (one, two) = mat.Sheet is { } own ? (own.C11, own.C22) : (1, 1); var (g13, g23, both) = mat.Sheet is { } sheet ? (sheet.G13, sheet.G23, sheet.Both * Math.Sqrt(sec.Shear13 * sec.Shear23)) : (mat.G, mat.G, 0);
        var spin = Spin * bend * (one * sec.Modifiers[3] + two * sec.Modifiers[4] + mat.Skew * sec.Modifiers[5]);
        for (var g = 0; g < points; g++)
        {
            SolvedShells.Stiff(bend, mat, sec.Modifiers, 3, e[Parts * g], e[Parts * g + 1], e[Parts * g + 2], o.Slice(Parts * g, 3));
            o[Parts * g + 3] = shear * (g13 * sec.Shear13 * e[Parts * g + 3] + both * e[Parts * g + 4]); o[Parts * g + 4] = shear * (g23 * sec.Shear23 * e[Parts * g + 4] + both * e[Parts * g + 3]);
            o[Parts * g + 5] = spin * e[Parts * g + 5];
        }
    }

    /// <summary>The force on one movement.</summary>
    private static double Work(int points, ReadOnlySpan<double> b, ReadOnlySpan<double> w, ReadOnlySpan<double> s, int at)
    {
        double sum = 0;
        for (var g = 0; g < points; g++) for (var a = 0; a < Parts; a++) sum += w[g] * b[(g * Parts + a) * All + at] * s[g * Parts + a];
        return sum;
    }

    /// <summary>
    /// Solves for a few unknowns in place, the largest pivot first; false when none is held. One that nothing holds, as the free turns of a shell
    /// whose bending has a modifier of 0, stays where it is (RS22, SAP2000 26.3, 2027-01-01).
    /// </summary>
    private static bool Solve(int n, Span<double> k, Span<double> f)
    {
        double most = 0;
        for (var c = 0; c < n; c++) most = Math.Max(most, Math.Abs(k[Inner * c + c]));
        for (var c = 0; c < n; c++)
        {
            var p = c;
            for (var r = c + 1; r < n; r++) if (Math.Abs(k[Inner * r + c]) > Math.Abs(k[Inner * p + c])) p = r;
            if (!double.IsFinite(k[Inner * p + c])) return false;
            if (!(Math.Abs(k[Inner * p + c]) > 1e-13 * most)) { for (var j = 0; j < n; j++) k[Inner * c + j] = k[Inner * j + c] = 0; k[Inner * c + c] = 1; f[c] = 0; continue; }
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
