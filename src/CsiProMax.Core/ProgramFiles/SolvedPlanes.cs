namespace CsiProMax.ProgramFiles;

/// <summary>
/// A plane area's stresses and joint forces from its joints' movements (SAP2000's Plane-Stress and Plane-Strain sections; Ahmed 2026-12-31: every result
/// of a large model in seconds, in the three programs). The element is a solid's (<see cref="SolvedSolids"/>) in its own plane: four joints with four
/// incompatible bending modes, two points each way, the modes less what they come to over the whole element. Learnt from SAP2000 26.3's own run
/// (RS5, 2027-01-01). Made tables are held against the program's own after the Run.
/// </summary>
public sealed class SolvedPlanes(SolvedMembers members)
{
    /// <summary>Values at each joint: the stresses S11, S22, S33 and S12 along the area's own axes, and the three joint forces along the building's.</summary>
    public const int PerJoint = 7;

    private static readonly int[][] Corner = [[-1, -1], [1, -1], [-1, 1], [1, 1]];

    /// <summary>Why the model's planes are not worked out, of the first that is not; null when all are.</summary>
    public string? Why => members.Planes.Select(p => p.Why).FirstOrDefault(w => w is not null);

    /// <summary>The four shapes' slopes along the area's own axes at a place of the element; gives the area there.</summary>
    private static double Slopes(ReadOnlySpan<double> x, double r, double s, Span<double> slope, Span<double> inverse)
    {
        double a = 0, b = 0, c = 0, d = 0;
        Span<double> own = stackalloc double[8];
        for (var k = 0; k < 4; k++)
        {
            own[2 * k] = Corner[k][0] * (1 + Corner[k][1] * s) / 4; own[2 * k + 1] = Corner[k][1] * (1 + Corner[k][0] * r) / 4;
            a += own[2 * k] * x[2 * k]; b += own[2 * k] * x[2 * k + 1]; c += own[2 * k + 1] * x[2 * k]; d += own[2 * k + 1] * x[2 * k + 1];
        }
        var det = a * d - b * c;
        inverse[0] = d / det; inverse[1] = -b / det; inverse[2] = -c / det; inverse[3] = a / det; // x by r, x by s, y by r, y by s
        for (var k = 0; k < 4; k++) { slope[2 * k] = inverse[0] * own[2 * k] + inverse[1] * own[2 * k + 1]; slope[2 * k + 1] = inverse[2] * own[2 * k] + inverse[3] * own[2 * k + 1]; }
        return det;
    }

    private static void Modes(ReadOnlySpan<double> inverse, double r, double s, ReadOnlySpan<double> mean, Span<double> slope)
    {
        slope[0] = -2 * r * inverse[0]; slope[1] = -2 * r * inverse[2]; slope[2] = -2 * s * inverse[1]; slope[3] = -2 * s * inverse[3];
        if (!mean.IsEmpty) for (var k = 0; k < 4; k++) slope[k] -= mean[k];
    }

    private static void Strain(ReadOnlySpan<double> slope, ReadOnlySpan<double> u, Span<double> e)
    {
        for (var a = 0; a < slope.Length; a += 2) { e[0] += slope[a] * u[a]; e[1] += slope[a + 1] * u[a + 1]; e[2] += slope[a + 1] * u[a] + slope[a] * u[a + 1]; }
    }

    private static void Push(ReadOnlySpan<double> slope, ReadOnlySpan<double> s, double volume, Span<double> f)
    {
        for (var a = 0; a < slope.Length; a += 2) { f[a] += volume * (slope[a] * s[0] + slope[a + 1] * s[3]); f[a + 1] += volume * (slope[a + 1] * s[1] + slope[a] * s[3]); }
    }

    /// <summary>How much of a plane's volume moves with each of its joints: shared by the squares of the shapes, as a solid's is (<see cref="SolvedSolids.Volumes"/>).</summary>
    public double[] Volumes(int at)
    {
        var el = members.Planes[at];
        var n = el.Joints.Length;
        Span<int> joint = [el.Joints[0], el.Joints[1], el.Joints[n - 1], el.Joints[2]];
        Span<double> x = stackalloc double[8], slope = stackalloc double[8], axes = stackalloc double[4];
        for (var c = 0; c < 4; c++)
            for (var k = 0; k < 3; k++)
                for (var a = 0; a < 2; a++) x[2 * c + a] += el.Axes[3 * a + k] * (members.Xyz[3 * joint[c] + k] - members.Xyz[3 * joint[0] + k]);
        var part = new double[n]; var whole = 0.0;
        Span<double> shape = stackalloc double[4];
        for (var q = 0; q < 4; q++)
        {
            double r = Corner[q][0] / Math.Sqrt(3), t = Corner[q][1] / Math.Sqrt(3);
            var here = Slopes(x, r, t, slope, axes) * el.Thickness;
            whole += here;
            for (var c = 0; c < 4; c++) shape[c] = (1 + Corner[c][0] * r) * (1 + Corner[c][1] * t) / 4;
            // the two corners at a triangle's one joint are one shape
            for (var i = 0; i < n; i++) { var f = i < 2 ? shape[i] : n == 3 ? shape[2] + shape[3] : i == 2 ? shape[3] : shape[2]; part[i] += here * f * f; }
        }
        var all = part.Sum();
        return [.. part.Select(v => v / all * whole)];
    }

    /// <summary>A plane's values for the joints' movements, in the file's units; false when a load on it is of a kind not worked out yet.</summary>
    public bool Work(int at, double[][] u, double[] factors, Span<double> values, Span<double> points = default)
    {
        var el = members.Planes[at];
        if (el.Why is not null) return false;
        var m = members.Materials[el.Material];
        var n = el.Joints.Length;
        // a triangle is a four-sided one whose last two corners are one joint
        Span<int> joint = [el.Joints[0], el.Joints[1], el.Joints[n - 1], el.Joints[2]];
        Span<double> x = stackalloc double[8], d = stackalloc double[8];
        for (var c = 0; c < 4; c++)
            for (var k = 0; k < 3; k++)
            {
                var far = members.Xyz[3 * joint[c] + k] - members.Xyz[3 * joint[0] + k];
                for (var a = 0; a < 2; a++) { x[2 * c + a] += el.Axes[3 * a + k] * far; d[2 * c + a] += el.Axes[3 * a + k] * u[joint[c]][k]; }
            }
        Span<double> across = stackalloc double[4];
        var some = Gone(el, x, factors, d, across);
        var warm = Warm(el, factors);
        var given = Given(el, factors);
        void Stress(ReadOnlySpan<double> e, Span<double> s, double warm = 0, (double A, double B, double G) given = default)
        {
            if (el.Law is { } law) { law.Flat([e[0] - given.A, e[1] - given.B, e[2] - given.G], warm, el.Strain, s); return; }
            double a = e[0] - warm - given.A, b = e[1] - warm - given.B;
            if (el.Strain) { double two = m.E / (1 + m.Nu), all = two * m.Nu / (1 - 2 * m.Nu) * (a + b - warm); s[0] = all + two * a; s[1] = all + two * b; s[2] = all - two * warm; }
            else { var f = m.E / (1 - m.Nu * m.Nu); s[0] = f * (a + m.Nu * b); s[1] = f * (b + m.Nu * a); s[2] = 0; }
            s[3] = m.G * (e[2] - given.G);
        }

        Span<double> slope = stackalloc double[8], axes = stackalloc double[4], inner = stackalloc double[4], mean = stackalloc double[4], e = stackalloc double[3], s = stackalloc double[4], one = stackalloc double[4], push = stackalloc double[4], h = stackalloc double[20];
        var place = 1 / Math.Sqrt(3);
        var whole = 0.0;
        for (var q = 0; q < 4; q++)
        {
            double r = Corner[q][0] * place, t = Corner[q][1] * place;
            var here = Slopes(x, r, t, slope, axes);
            if (!(here > 0)) return false;
            Modes(axes, r, t, default, inner);
            for (var k = 0; k < 4; k++) mean[k] += inner[k] * here;
            whole += here;
        }
        for (var k = 0; k < 4; k++) mean[k] /= whole;
        for (var q = 0; q < 4 && el.Bends; q++)
        {
            double r = Corner[q][0] * place, t = Corner[q][1] * place;
            var here = Slopes(x, r, t, slope, axes);
            Modes(axes, r, t, mean, inner);
            e.Clear(); Strain(slope, d, e); Stress(e, s, warm, given);
            push.Clear(); Push(inner, s, here, push);
            for (var i = 0; i < 4; i++) h[5 * i + 4] -= push[i];
            for (var i = 0; i < 4; i++)
            {
                one.Clear(); one[i] = 1; e.Clear(); Strain(inner, one, e); Stress(e, s);
                push.Clear(); Push(inner, s, here, push);
                for (var k = 0; k < 4; k++) h[5 * k + i] += push[k];
            }
        }
        one.Clear();
        if (el.Bends) SolvedSolids.Solve(h, one);

        Span<double> flat = stackalloc double[8], part = stackalloc double[4], force = stackalloc double[12], inside = stackalloc double[16];
        for (var q = 0; q < 4; q++)
        {
            double r = Corner[q][0] * place, t = Corner[q][1] * place;
            var here = Slopes(x, r, t, slope, axes) * el.Thickness;
            Modes(axes, r, t, mean, inner);
            e.Clear(); Strain(slope, d, e); Strain(inner, one, e); Stress(e, s, warm, given);
            if (some) for (var a = 0; a < 4; a++) s[2] -= across[a] * (1 + Corner[a][0] * r) * (1 + Corner[a][1] * t) / 4;
            s.CopyTo(inside[(4 * q)..]);
            if (!points.IsEmpty) s.CopyTo(points[(4 * q)..]);
            Push(slope, s, here, flat);
            for (var a = 0; a < 4; a++) part[a] += here * (1 + Corner[a][0] * r) * (1 + Corner[a][1] * t) / 4;
            foreach (var load in el.Loads)
            {
                if (load.Kind != SolvedMembers.LoadKind.Pore || load.Values.Length == 1 || factors[load.Pattern] == 0) continue;
                // the pressure in the pores pushes with its slope, as a solid's does
                double p = 0, w = 0;
                for (var a = 0; a < 4; a++) { p += slope[2 * a] * At(load.Values, a, n); w += slope[2 * a + 1] * At(load.Values, a, n); }
                for (var a = 0; a < 4; a++) for (var k = 0; k < 2; k++) flat[2 * a + k] += factors[load.Pattern] * here * (1 + Corner[a][0] * r) * (1 + Corner[a][1] * t) / 4 * (k == 0 ? p : w);
            }
        }
        for (var c = 0; c < 4; c++) for (var k = 0; k < 3; k++) force[3 * c + k] = el.Axes[k] * flat[2 * c] + el.Axes[3 + k] * flat[2 * c + 1];
        foreach (var load in el.Loads)
        {
            if (factors[load.Pattern] == 0 || load.Kind is SolvedMembers.LoadKind.Temperature or SolvedMembers.LoadKind.Strain or SolvedMembers.LoadKind.Pore) continue;
            if (load.Kind == SolvedMembers.LoadKind.Force)
            {
                if (load.Axis < 0)
                {
                    // on its bottom (-1) or top (-2) face: along its own third axis, or against it
                    if (load.Values.Length > 1) return false;
                    for (var c = 0; c < 4; c++) for (var k = 0; k < 3; k++) force[3 * c + k] -= (load.Axis == -1 ? 1 : -1) * factors[load.Pattern] * load.Values[0] * part[c] / el.Thickness * el.Axes[6 + k];
                    continue;
                }
                // on an edge: square to it, into the element (RSK3, SAP2000 26.3, 2027-01-01)
                int first = Ring[load.Axis - 1], next = Ring[load.Axis % 4];
                double along = x[2 * next] - x[2 * first], up = x[2 * next + 1] - x[2 * first + 1], a = At(load.Values, first, n), b = At(load.Values, next, n);
                foreach (var (c, much) in new[] { (first, 2 * a + b), (next, a + 2 * b) })
                    for (var k = 0; k < 3; k++) force[3 * c + k] -= factors[load.Pattern] * el.Thickness * much / 6 * (along * el.Axes[3 + k] - up * el.Axes[k]);
                continue;
            }
            if (load.Kind != SolvedMembers.LoadKind.SelfWeight) return false;
            for (var c = 0; c < 4; c++) force[3 * c + load.Axis] -= factors[load.Pattern] * load.Values[0] * m.Weight * part[c];
        }
        values[..(n * PerJoint)].Clear();
        for (var c = 0; c < 4; c++)
        {
            var to = c < 2 ? c : c == 3 ? 2 : n - 1;
            var row = values.Slice(to * PerJoint, PerJoint);
            for (var k = 0; k < 3; k++) row[4 + k] += force[3 * c + k];
            // carried out to the corner from the two points each way, as a solid's are; the two corners at one joint each give half
            for (var q = 0; q < 4; q++)
                for (var k = 0; k < 4; k++) row[k] += (n == 3 && c >= 2 ? 0.5 : 1) * (1 + Corner[c][0] * Corner[q][0] / place) * (1 + Corner[c][1] * Corner[q][1] / place) / 4 * inside[4 * q + k];
        }
        return true;
    }

    /// <summary>The corners in turn round the element: its edges 1 to 4 go from each to the next.</summary>
    private static readonly int[] Ring = [0, 1, 3, 2];

    /// <summary>A load's value at a corner: one for the whole element, or one for each joint.</summary>
    private static double At(double[] values, int corner, int joints) => values.Length == 1 ? values[0] : values[corner < 2 ? corner : corner == 3 ? 2 : joints - 1];

    /// <summary>The strains a plane is given along its own axes, which make no stress by themselves.</summary>
    private static (double A, double B, double G) Given(SolvedMembers.Plane el, double[] factors)
    {
        double a = 0, b = 0, g = 0;
        foreach (var load in el.Loads)
            if (load.Kind == SolvedMembers.LoadKind.Strain && load.Values.Length == 1) { var much = factors[load.Pattern] * load.Values[0]; if (load.Axis == 0) a += much; else if (load.Axis == 1) b += much; else g += much; }
        return (a, b, g);
    }

    /// <summary>
    /// Takes off the corners' movements those that warmth or strains going by a joint pattern give them when nothing holds them, as <see cref="SolvedSolids"/> does; what such a warmth
    /// pulls across a plane that cannot grow out of itself is in <paramref name="across"/>, for each corner. False when it has none.
    /// </summary>
    private bool Gone(SolvedMembers.Plane el, ReadOnlySpan<double> x, double[] factors, Span<double> d, Span<double> across)
    {
        var any = false;
        Span<double> slope = stackalloc double[8], axes = stackalloc double[4], e = stackalloc double[4], at = stackalloc double[4];
        foreach (var load in el.Loads)
        {
            var much = factors[load.Pattern];
            if (much == 0 || load.Values.Length == 1 || load.Kind is not (SolvedMembers.LoadKind.Temperature or SolvedMembers.LoadKind.Strain)) continue;
            any = true;
            for (var c = 0; c < 4; c++) at[c] = At(load.Values, c, el.Joints.Length);
            e.Clear();
            if (load.Kind == SolvedMembers.LoadKind.Strain) { if (load.Axis < 2) e[3 * load.Axis] = 1; else e[1] = e[2] = 0.5; }
            else
            {
                var m = members.Materials[el.Material];
                if (el.Law is { } law) law.FlatGrowth(el.Strain, e);
                else e[0] = e[3] = m.Alpha * (el.Strain ? 1 + m.Nu : 1);
            }
            Slopes(x, 0, 0, slope, axes);
            if (el.Strain && load.Kind == SolvedMembers.LoadKind.Temperature)
            {
                // the warmth even in its slope, as the corners' movements have it
                double a = 0, b = 0, p = 0, q = 0, mean = 0, by = much * (el.Law?.Across() ?? members.Materials[el.Material].E * members.Materials[el.Material].Alpha);
                for (var c = 0; c < 4; c++) { a += x[2 * c] / 4; b += x[2 * c + 1] / 4; p += slope[2 * c] * at[c]; q += slope[2 * c + 1] * at[c]; mean += at[c] / 4; }
                for (var c = 0; c < 4; c++) across[c] += by * (mean + p * (x[2 * c] - a) + q * (x[2 * c + 1] - b));
            }
            SolvedSolids.Goes(x, slope, at, much, e, 2, d);
        }
        return any;
    }

    private double Warm(SolvedMembers.Plane el, double[] factors)
    {
        double warm = 0;
        foreach (var load in el.Loads) if (load.Kind == SolvedMembers.LoadKind.Temperature && load.Values.Length == 1) warm += factors[load.Pattern] * load.Values[0] * (el.Law is null ? members.Materials[el.Material].Alpha : 1);
        return warm;
    }

    /// <summary>Adds to a plane's joint forces what its stresses pull it sideways with under P-delta, as <see cref="SolvedSolids.Pull"/>.</summary>
    public bool Pull(int at, double[][] u, double[] factors, Span<double> values, double[][]? from = null, double[]? held = null)
    {
        var el = members.Planes[at];
        var n = el.Joints.Length;
        Span<double> own = stackalloc double[4 * PerJoint], points = stackalloc double[16], slope = stackalloc double[8], axes = stackalloc double[4], g = stackalloc double[6], x = stackalloc double[8], all = stackalloc double[12];
        if (!Work(at, from ?? u, held ?? factors, own[..(n * PerJoint)], points)) return false;
        // one that cannot grow out of its plane grows by that much more in it
        var warm = from is not null ? 0 : Warm(el, factors) * (el.Strain && el.Law is null ? 1 + members.Materials[el.Material].Nu : 1);
        Span<double> grown = stackalloc double[4];
        if (el.Law is { } law) law.FlatGrowth(el.Strain, grown);
        var given = from is not null ? default : Given(el, factors);
        Span<int> joint = [el.Joints[0], el.Joints[1], el.Joints[n - 1], el.Joints[2]];
        for (var c = 0; c < 4; c++) for (var k = 0; k < 3; k++) for (var a = 0; a < 2; a++) x[2 * c + a] += el.Axes[3 * a + k] * (members.Xyz[3 * joint[c] + k] - members.Xyz[3 * joint[0] + k]);
        Span<double> gone = stackalloc double[8], across = stackalloc double[4];
        if (from is null) Gone(el, x, factors, gone, across);
        var place = 1 / Math.Sqrt(3);
        for (var q = 0; q < 4; q++)
        {
            var here = Slopes(x, Corner[q][0] * place, Corner[q][1] * place, slope, axes) * el.Thickness;
            g.Clear();
            for (var c = 0; c < 4; c++) for (var k = 0; k < 3; k++) for (var j = 0; j < 2; j++) g[2 * k + j] += slope[2 * c + j] * (u[joint[c]][k] + gone[2 * c] * el.Axes[k] + gone[2 * c + 1] * el.Axes[3 + k]);
            for (var k = 0; k < 3; k++)
                for (var j = 0; j < 2; j++)
                    g[2 * k + j] -= warm * (el.Law is null ? el.Axes[3 * j + k] : grown[2 * j] * el.Axes[k] + grown[2 * j + 1] * el.Axes[3 + k])
                        + (j == 0 ? given.A : given.B) * el.Axes[3 * j + k] + given.G / 2 * el.Axes[3 * (1 - j) + k];
            var s = points.Slice(4 * q, 4);
            SolvedSolids.Lean(slope, [s[0], s[3], s[3], s[1]], g, here, all, 2, 3, 0);
        }
        for (var c = 0; c < 4; c++) for (var k = 0; k < 3; k++) values[(c < 2 ? c : c == 3 ? 2 : n - 1) * PerJoint + 4 + k] += all[3 * c + k];
        return true;
    }
}
