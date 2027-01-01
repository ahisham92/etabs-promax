namespace CsiProMax.ProgramFiles;

/// <summary>
/// A solid's strains, stresses and joint forces from its joints' movements (Ahmed 2026-12-31: every result of a large model in seconds, in the three
/// programs). The element is the brick of eight joints with nine incompatible bending modes that SAP2000's reference describes: two points each way,
/// the modes' slopes less what they come to over the whole element (so that an even stress is carried whatever its shape), and the modes let go of
/// (condensed), or left out where the property says so. A corner's strain is carried out to it from the two points each way, the modes' part with it, less what
/// warmth alone makes it grow, and its stress follows from the material. Learnt from SAP2000 26.3's own runs: every joint force of uneven solids with their
/// weight, a pressure, warmth and forces at the joints, with and without the modes (RS5, 2027-01-01), and every strain and stress of even ones (RS4) and
/// uneven ones (RS6), is the program's to the last digit it shows. Made tables are held against the program's own after the Run.
/// </summary>
public sealed class SolvedSolids(SolvedMembers members)
{
    /// <summary>Values of a solid: six strains (11, 22, 33, 12, 13, 23), six stresses and three joint forces at each of its eight joints.</summary>
    public const int PerJoint = 15, Values = 8 * PerJoint;

    private static readonly int[][] Corner = [[-1, -1, -1], [1, -1, -1], [-1, 1, -1], [1, 1, -1], [-1, -1, 1], [1, -1, 1], [-1, 1, 1], [1, 1, 1]];

    /// <summary>Whether each solid of the model is of a kind worked out here; why not, of the first that is not.</summary>
    public string? Why => members.Solids.Select(s => s.Why ?? (Flat(s) ? "it is turned inside out" : null)).FirstOrDefault(w => w is not null);

    private double[] Places(SolvedMembers.Solid s)
    {
        var x = new double[24];
        for (var a = 0; a < 8; a++) for (var k = 0; k < 3; k++) x[3 * a + k] = members.Xyz[3 * s.Joints[a] + k];
        return x;
    }

    private bool Flat(SolvedMembers.Solid s)
    {
        var x = Places(s);
        Span<double> slope = stackalloc double[24];
        // where corners are one joint there is no volume at the corner itself: looked at where the stresses are
        var at = s.Joints.Distinct().Count() == 8 ? 1 : 1 / Math.Sqrt(3);
        for (var c = 0; c < 8; c++) if (!(Slopes(x, at * Corner[c][0], at * Corner[c][1], at * Corner[c][2], slope, default) > 0)) return true;
        return false;
    }

    /// <summary>The eight shapes' slopes along the building's axes at a place of the element; gives the volume there, and the axes' inverse.</summary>
    private static double Slopes(ReadOnlySpan<double> x, double r, double s, double t, Span<double> slope, Span<double> inverse)
    {
        Span<double> own = stackalloc double[24];
        Span<double> j = stackalloc double[9];
        for (var a = 0; a < 8; a++)
        {
            double u = Corner[a][0], v = Corner[a][1], w = Corner[a][2];
            own[3 * a] = u * (1 + v * s) * (1 + w * t) / 8;
            own[3 * a + 1] = v * (1 + u * r) * (1 + w * t) / 8;
            own[3 * a + 2] = w * (1 + u * r) * (1 + v * s) / 8;
            for (var i = 0; i < 3; i++) for (var k = 0; k < 3; k++) j[3 * i + k] += own[3 * a + i] * x[3 * a + k];
        }
        var det = j[0] * (j[4] * j[8] - j[5] * j[7]) - j[1] * (j[3] * j[8] - j[5] * j[6]) + j[2] * (j[3] * j[7] - j[4] * j[6]);
        Span<double> inv = [(j[4] * j[8] - j[5] * j[7]) / det, (j[2] * j[7] - j[1] * j[8]) / det, (j[1] * j[5] - j[2] * j[4]) / det,
            (j[5] * j[6] - j[3] * j[8]) / det, (j[0] * j[8] - j[2] * j[6]) / det, (j[2] * j[3] - j[0] * j[5]) / det,
            (j[3] * j[7] - j[4] * j[6]) / det, (j[1] * j[6] - j[0] * j[7]) / det, (j[0] * j[4] - j[1] * j[3]) / det];
        for (var a = 0; a < 8; a++) for (var k = 0; k < 3; k++) slope[3 * a + k] = inv[3 * k] * own[3 * a] + inv[3 * k + 1] * own[3 * a + 1] + inv[3 * k + 2] * own[3 * a + 2];
        if (!inverse.IsEmpty) inv.CopyTo(inverse);
        return det;
    }

    /// <summary>The modes' slopes at a place: 1 - r squared and its two like, along the building's axes, less what they come to over the whole element.</summary>
    private static void Modes(ReadOnlySpan<double> inverse, double r, double s, double t, ReadOnlySpan<double> mean, Span<double> slope)
    {
        for (var k = 0; k < 3; k++) { slope[k] = -2 * r * inverse[3 * k]; slope[3 + k] = -2 * s * inverse[3 * k + 1]; slope[6 + k] = -2 * t * inverse[3 * k + 2]; }
        if (!mean.IsEmpty) for (var k = 0; k < 9; k++) slope[k] -= mean[k];
    }

    private static void Strain(ReadOnlySpan<double> slope, ReadOnlySpan<double> u, Span<double> e)
    {
        for (var a = 0; a < slope.Length; a += 3)
        {
            double x = slope[a], y = slope[a + 1], z = slope[a + 2], p = u[a], q = u[a + 1], w = u[a + 2];
            e[0] += x * p; e[1] += y * q; e[2] += z * w; e[3] += y * p + x * q; e[4] += z * p + x * w; e[5] += z * q + y * w;
        }
    }

    private static void Push(ReadOnlySpan<double> slope, ReadOnlySpan<double> s, double volume, Span<double> f)
    {
        for (var a = 0; a < slope.Length; a += 3)
        {
            double x = slope[a] * volume, y = slope[a + 1] * volume, z = slope[a + 2] * volume;
            f[a] += x * s[0] + y * s[3] + z * s[4]; f[a + 1] += y * s[1] + x * s[3] + z * s[5]; f[a + 2] += z * s[2] + x * s[4] + y * s[5];
        }
    }

    /// <summary>
    /// A solid's values for the joints' movements <paramref name="u"/>, in the file's units; <paramref name="factors"/> is how much of each load pattern
    /// the load case has. False when a load on it is of a kind not worked out yet.
    /// </summary>
    public bool Work(int at, double[][] u, double[] factors, Span<double> values, Span<double> points = default)
    {
        var solid = members.Solids[at];
        if (solid.Why is not null) return false;
        var m = members.Materials[solid.Material];
        double two = m.E / (1 + m.Nu), lam = two * m.Nu / (1 - 2 * m.Nu), g = m.G;
        // warmed or given a strain, it changes its size freely: that part of its strain makes no stress
        Span<double> free = stackalloc double[6];
        var loose = Free(solid, factors, free);
        void Stress(ReadOnlySpan<double> e, Span<double> s)
        {
            if (solid.Law is { } law) { law.Stress(e, 0, s); return; }
            var all = lam * (e[0] + e[1] + e[2]);
            s[0] = all + two * e[0]; s[1] = all + two * e[1]; s[2] = all + two * e[2]; s[3] = g * e[3]; s[4] = g * e[4]; s[5] = g * e[5];
        }
        var x = Places(solid);
        Span<double> d = stackalloc double[24];
        for (var a = 0; a < 8; a++) for (var k = 0; k < 3; k++) d[3 * a + k] = u[solid.Joints[a]][k];
        Gone(solid, x, factors, d);

        Span<double> slope = stackalloc double[24], inner = stackalloc double[9], axes = stackalloc double[9], mean = stackalloc double[9], e = stackalloc double[6], s = stackalloc double[6], one = stackalloc double[9], push = stackalloc double[9];
        var place = 1 / Math.Sqrt(3);
        var whole = 0.0;
        for (var n = 0; n < 8; n++)
        {
            double r = Corner[n][0] * place, v = Corner[n][1] * place, t = Corner[n][2] * place;
            var here = Slopes(x, r, v, t, slope, axes);
            Modes(axes, r, v, t, default, inner);
            for (var k = 0; k < 9; k++) mean[k] += inner[k] * here;
            whole += here;
        }
        for (var k = 0; k < 9; k++) mean[k] /= whole;
        // the modes' sizes: nothing holds them, so what the joints' movements push them with and their own stiffness are in balance
        Span<double> h = stackalloc double[90];
        for (var n = 0; n < 8 && solid.Bends; n++)
        {
            double r = Corner[n][0] * place, v = Corner[n][1] * place, t = Corner[n][2] * place;
            var here = Slopes(x, r, v, t, slope, axes);
            Modes(axes, r, v, t, mean, inner);
            e.Clear(); Strain(slope, d, e); if (loose) Less(free, e); Stress(e, s);
            push.Clear(); Push(inner, s, here, push);
            for (var i = 0; i < 9; i++) h[10 * i + 9] -= push[i];
            for (var i = 0; i < 9; i++)
            {
                one.Clear(); one[i] = 1; e.Clear(); Strain(inner, one, e); Stress(e, s);
                push.Clear(); Push(inner, s, here, push);
                for (var k = 0; k < 9; k++) h[10 * k + i] += push[k];
            }
        }
        one.Clear();
        if (solid.Bends) Solve(h, one);

        Span<double> force = stackalloc double[24];
        Span<double> part = stackalloc double[8], inside = stackalloc double[48];
        for (var n = 0; n < 8; n++)
        {
            double r = Corner[n][0] * place, v = Corner[n][1] * place, t = Corner[n][2] * place;
            var here = Slopes(x, r, v, t, slope, axes);
            Modes(axes, r, v, t, mean, inner);
            e.Clear(); Strain(slope, d, e); Strain(inner, one, e); if (loose) Less(free, e); Stress(e, s);
            e.CopyTo(inside[(6 * n)..]);
            if (!points.IsEmpty) s.CopyTo(points[(6 * n)..]);
            Push(slope, s, here, force);
            for (var a = 0; a < 8; a++) part[a] += here * (1 + Corner[a][0] * r) * (1 + Corner[a][1] * v) * (1 + Corner[a][2] * t) / 8;
            foreach (var load in solid.Loads) if (load.Kind == SolvedMembers.LoadKind.Pore && load.Values.Length == 8) Seep(slope, load.Values, factors[load.Pattern] * here, a => (1 + Corner[a][0] * r) * (1 + Corner[a][1] * v) * (1 + Corner[a][2] * t) / 8, force);
        }
        foreach (var load in solid.Loads)
        {
            if (factors[load.Pattern] == 0) continue;
            if (load.Kind is SolvedMembers.LoadKind.Temperature or SolvedMembers.LoadKind.Strain or SolvedMembers.LoadKind.Pore) continue;
            if (load.Kind == SolvedMembers.LoadKind.Force) { Press(x, Face[load.Axis - 1], factors[load.Pattern], load.Values, force); continue; }
            if (load.Kind != SolvedMembers.LoadKind.SelfWeight) return false;
            for (var a = 0; a < 8; a++) force[3 * a + load.Axis] -= factors[load.Pattern] * load.Values[0] * m.Weight * part[a];
        }
        for (var c = 0; c < 8; c++)
        {
            var row = values.Slice(c * PerJoint, PerJoint);
            row.Clear();
            for (var n = 0; n < 8; n++)
            {
                var share = (1 + Corner[c][0] * Corner[n][0] / place) * (1 + Corner[c][1] * Corner[n][1] / place) * (1 + Corner[c][2] * Corner[n][2] / place) / 8;
                for (var k = 0; k < 6; k++) row[k] += share * inside[6 * n + k];
            }
            Stress(row[..6], row.Slice(6, 6)); // the program lists the strain that makes stress, without what warmth or a given strain alone gives
            if (solid.Axes is { } own) { Turned(own, row[..6], 0.5); Turned(own, row.Slice(6, 6), 1); }
            force.Slice(3 * c, 3).CopyTo(row[12..]);
        }
        Gather(solid.Joints, values, true);
        return true;
    }

    /// <summary>
    /// Where corners of a wedge, a pyramid or a solid of four faces are one joint, the program gives the joint's whole force to the first of them and nothing to the
    /// others, and the same strain and stress, their mean, to all of them: RS17's wedge, SAP2000 26.3, every value to the last digit (Ahmed 2027-01-01).
    /// </summary>
    private static void Gather(int[] joints, Span<double> values, bool stresses)
    {
        for (var c = 0; c < 8; c++)
        {
            if (joints.AsSpan(0, c).Contains(joints[c])) continue;
            var many = joints.Count(j => j == joints[c]);
            if (many == 1) continue;
            for (var k = stresses ? 0 : 12; k < PerJoint; k++)
            {
                var sum = 0.0;
                for (var o = c; o < 8; o++) if (joints[o] == joints[c]) sum += values[o * PerJoint + k];
                for (var o = c; o < 8; o++) if (joints[o] == joints[c]) values[o * PerJoint + k] = k < 12 ? sum / many : o == c ? sum : 0;
            }
        }
    }

    /// <summary>
    /// Adds to a solid's joint forces what its stresses pull it sideways with under P-delta: the stress times the slope of all that it moved, less what warmth
    /// alone makes it grow. Unlike a frame's and a shell's it is whole also where P-delta begins after a case without it: RS14, SAP2000 26.3, 2027-01-01, every force to the
    /// last digit its API gives. In a linear case or modes that start from a P-delta case it is the stress at that case's end, which the joints had moved
    /// <paramref name="from"/> to under <paramref name="held"/> of the load patterns, times the whole slope of what they move now, warmth's too: RS17, 26.3, 2027-01-01.
    /// </summary>
    public bool Pull(int at, double[][] u, double[] factors, Span<double> values, double[][]? from = null, double[]? held = null)
    {
        var solid = members.Solids[at];
        // one that is warmed or strained and has corners that are one joint: ours were up to 0.02% away, and the rule is not known (W1 of RS25, SAP2000 26.3, 2027-01-01)
        if (solid.Joints.Distinct().Count() != 8 && solid.Loads.Any(l => l.Kind is SolvedMembers.LoadKind.Temperature or SolvedMembers.LoadKind.Strain && (factors is not null && factors[l.Pattern] != 0 || held is not null && held[l.Pattern] != 0))) return false;
        Span<double> own = stackalloc double[Values], points = stackalloc double[48], slope = stackalloc double[24], g = stackalloc double[9];
        if (!Work(at, from ?? u, held ?? factors, own, points)) return false;
        Span<double> free = stackalloc double[6];
        var loose = Free(solid, factors, free) && from is null;
        var x = Places(solid);
        Span<double> d = stackalloc double[24];
        for (var a = 0; a < 8; a++) for (var k = 0; k < 3; k++) d[3 * a + k] = u[solid.Joints[a]][k];
        if (from is null) Gone(solid, x, factors, d);
        var place = 1 / Math.Sqrt(3);
        for (var n = 0; n < 8; n++)
        {
            var here = Slopes(x, Corner[n][0] * place, Corner[n][1] * place, Corner[n][2] * place, slope, default);
            g.Clear();
            for (var a = 0; a < 8; a++) for (var k = 0; k < 3; k++) for (var j = 0; j < 3; j++) g[3 * k + j] += slope[3 * a + j] * d[3 * a + k];
            if (loose)
            {
                for (var k = 0; k < 3; k++) g[4 * k] -= free[k];
                g[1] -= free[3] / 2; g[3] -= free[3] / 2; g[2] -= free[4] / 2; g[6] -= free[4] / 2; g[5] -= free[5] / 2; g[7] -= free[5] / 2;
            }
            var s = points.Slice(6 * n, 6);
            Lean(slope, [s[0], s[3], s[4], s[3], s[1], s[5], s[4], s[5], s[2]], g, here, values, 3, PerJoint, 12);
        }
        Gather(solid.Joints, values, false);
        return true;
    }

    /// <summary>Strains or stresses (11, 22, 33, 12, 13, 23) along other axes; <paramref name="shear"/> is how much of a shear the tensor has.</summary>
    private static void Turned(ReadOnlySpan<double> axes, Span<double> s, double shear)
    {
        ReadOnlySpan<double> t = [s[0], s[3] * shear, s[4] * shear, s[3] * shear, s[1], s[5] * shear, s[4] * shear, s[5] * shear, s[2]];
        ReadOnlySpan<(int I, int J)> of = [(0, 0), (1, 1), (2, 2), (0, 1), (0, 2), (1, 2)];
        for (var k = 0; k < 6; k++)
        {
            var sum = 0.0;
            for (var a = 0; a < 3; a++) for (var b = 0; b < 3; b++) sum += axes[3 * of[k].I + a] * t[3 * a + b] * axes[3 * of[k].J + b];
            s[k] = k < 3 ? sum : sum / shear;
        }
    }

    /// <summary>The strain that makes no stress, along the building's axes: of its warmth, and of the strains it is given along its own. False when it has none.</summary>
    private bool Free(SolvedMembers.Solid solid, double[] factors, Span<double> free)
    {
        var any = false;
        Span<double> given = stackalloc double[6];
        foreach (var load in solid.Loads)
        {
            var much = factors[load.Pattern];
            if (much == 0 || load.Values.Length > 1) continue;
            if (load.Kind == SolvedMembers.LoadKind.Temperature) { any = true; for (var k = 0; k < 6; k++) free[k] += much * load.Values[0] * (solid.Law is { } law ? law.Grows[k] : k < 3 ? members.Materials[solid.Material].Alpha : 0); }
            else if (load.Kind == SolvedMembers.LoadKind.Strain)
            {
                any = true; given.Clear(); given[load.Axis] = much * load.Values[0];
                if (solid.Axes is { } own) Turned([own[0], own[3], own[6], own[1], own[4], own[7], own[2], own[5], own[8]], given, 0.5);
                for (var k = 0; k < 6; k++) free[k] += given[k];
            }
        }
        return any;
    }

    /// <summary>
    /// Takes off the corners' movements those that warmth or strains going by a joint pattern give them when nothing holds them. SAP2000 takes such a strain as even in its slope, which is
    /// the pattern's in the element's middle, so that the corners can go by it: each goes by the strain there times its place from the middle, less half the slope times the strain between the two. All of it is then in the
    /// corners' movements, and nothing is left between them (RSK2's BS1J to BS6J and BTJ, RSK3's planes, 26.3: every force and stress to the last digit, Ahmed 2027-01-01).
    /// </summary>
    private void Gone(SolvedMembers.Solid solid, ReadOnlySpan<double> x, double[] factors, Span<double> d)
    {
        Span<double> slope = stackalloc double[24], e = stackalloc double[6], t = stackalloc double[9];
        foreach (var load in solid.Loads)
        {
            var much = factors[load.Pattern];
            if (much == 0 || load.Values.Length == 1 || load.Kind is not (SolvedMembers.LoadKind.Temperature or SolvedMembers.LoadKind.Strain)) continue;
            e.Clear();
            if (load.Kind == SolvedMembers.LoadKind.Temperature) for (var k = 0; k < 6; k++) e[k] = solid.Law is { } law ? law.Grows[k] : k < 3 ? members.Materials[solid.Material].Alpha : 0;
            else { e[load.Axis] = 1; if (solid.Axes is { } own) Turned([own[0], own[3], own[6], own[1], own[4], own[7], own[2], own[5], own[8]], e, 0.5); }
            (t[0], t[1], t[2], t[3], t[4], t[5], t[6], t[7], t[8]) = (e[0], e[3] / 2, e[4] / 2, e[3] / 2, e[1], e[5] / 2, e[4] / 2, e[5] / 2, e[2]);
            Slopes(x, 0, 0, 0, slope, default);
            Goes(x, slope, load.Values, much, t, 3, d);
        }
    }

    /// <summary>The same for an element of as many <paramref name="ways"/>: <paramref name="slope"/> is that of its shapes at its middle, <paramref name="strain"/> the strain of a whole one of the pattern.</summary>
    internal static void Goes(ReadOnlySpan<double> x, ReadOnlySpan<double> slope, ReadOnlySpan<double> pattern, double much, ReadOnlySpan<double> strain, int ways, Span<double> d)
    {
        var n = x.Length / ways;
        Span<double> middle = stackalloc double[ways], steep = stackalloc double[ways], by = stackalloc double[ways];
        for (var a = 0; a < n; a++) for (var k = 0; k < ways; k++) { middle[k] += x[ways * a + k] / n; steep[k] += slope[ways * a + k] * pattern[a]; }
        var mean = 0.0;
        for (var a = 0; a < n; a++) mean += pattern[a] / n;
        for (var a = 0; a < n; a++)
        {
            double both = 0, here = mean;
            for (var k = 0; k < ways; k++) here += steep[k] * (x[ways * a + k] - middle[k]);
            for (var k = 0; k < ways; k++) { by[k] = 0; for (var j = 0; j < ways; j++) by[k] += strain[ways * k + j] * (x[ways * a + j] - middle[j]); both += by[k] * (x[ways * a + k] - middle[k]); }
            for (var k = 0; k < ways; k++) d[ways * a + k] -= much * (here * by[k] - steep[k] * both / 2);
        }
    }

    private static void Less(ReadOnlySpan<double> free, Span<double> e) { for (var k = 0; k < 6; k++) e[k] -= free[k]; }

    /// <summary>A load's value at a corner: one for the whole element, or one for each.</summary>
    private static double At(double[] values, int corner) => values.Length == 1 ? values[0] : values[corner];

    /// <summary>
    /// The pressure in the pores pushes the element with its slope, from where it is high to where it is low; an even one pushes nothing, and none makes stress by
    /// itself (RSK2, SAP2000 26.3, 2027-01-01). Takes that push off the forces at the joints.
    /// </summary>
    private static void Seep(ReadOnlySpan<double> slope, double[] pores, double volume, Func<int, double> shape, Span<double> force)
    {
        for (var k = 0; k < 3; k++)
        {
            var steep = 0.0;
            for (var a = 0; a < 8; a++) steep += slope[3 * a + k] * pores[a];
            for (var a = 0; a < 8; a++) force[3 * a + k] += volume * steep * shape(a);
        }
    }

    /// <summary>What the stresses (<paramref name="ways"/> by as many) at a point pull each joint with, for the slopes of the three movements there.</summary>
    internal static void Lean(ReadOnlySpan<double> slope, ReadOnlySpan<double> stress, ReadOnlySpan<double> moved, double volume, Span<double> values, int ways, int each, int first)
    {
        for (var a = 0; a * ways < slope.Length; a++)
            for (var i = 0; i < ways; i++)
                for (var j = 0; j < ways; j++)
                    for (var k = 0; k < 3; k++) values[a * each + first + k] += volume * slope[ways * a + i] * stress[ways * i + j] * moved[ways * k + j];
    }

    /// <summary>How much of a solid's volume moves with each of its joints: shared by the squares of the shapes, not by the shapes as its weight is (the joint masses of
    /// RS6, SAP2000 26.3: every one to the last digit, 2027-01-01).</summary>
    public double[] Volumes(int at)
    {
        var x = Places(members.Solids[at]);
        var part = new double[8]; var whole = 0.0;
        var place = 1 / Math.Sqrt(3);
        Span<double> slope = stackalloc double[24];
        for (var n = 0; n < 8; n++)
        {
            double r = Corner[n][0] * place, v = Corner[n][1] * place, t = Corner[n][2] * place;
            var here = Slopes(x, r, v, t, slope, default);
            whole += here;
            for (var a = 0; a < 8; a++) { var shape = (1 + Corner[a][0] * r) * (1 + Corner[a][1] * v) * (1 + Corner[a][2] * t) / 8; part[a] += here * shape * shape; }
        }
        var all = part.Sum();
        return [.. part.Select(p => p / all * whole)];
    }

    /// <summary>The corners of a face, in turn round it, so that its own axis points into the element.</summary>
    private static readonly int[][] Face = [[0, 4, 5, 1], [1, 5, 7, 3], [3, 7, 6, 2], [2, 6, 4, 0], [0, 1, 3, 2], [4, 6, 7, 5]];

    /// <summary>Takes what a pressure on a face gives its joints off the forces there: pressed in where it is positive, square to the face at each of two points each way.</summary>
    private static void Press(ReadOnlySpan<double> x, int[] face, double much, double[] values, Span<double> force)
    {
        Span<double> shape = stackalloc double[4], a = stackalloc double[3], b = stackalloc double[3];
        var place = 1 / Math.Sqrt(3);
        for (var n = 0; n < 4; n++)
        {
            double r = n is 0 or 3 ? -place : place, s = n < 2 ? -place : place;
            a.Clear(); b.Clear();
            for (var c = 0; c < 4; c++)
            {
                double u = c is 0 or 3 ? -1 : 1, v = c < 2 ? -1 : 1;
                shape[c] = (1 + u * r) * (1 + v * s) / 4;
                for (var k = 0; k < 3; k++) { a[k] += u * (1 + v * s) / 4 * x[3 * face[c] + k]; b[k] += v * (1 + u * r) / 4 * x[3 * face[c] + k]; }
            }
            var pressure = 0.0;
            for (var c = 0; c < 4; c++) pressure += much * shape[c] * At(values, face[c]);
            double p = pressure * (a[1] * b[2] - a[2] * b[1]), q = pressure * (a[2] * b[0] - a[0] * b[2]), w = pressure * (a[0] * b[1] - a[1] * b[0]);
            for (var c = 0; c < 4; c++) { force[3 * face[c]] -= shape[c] * p; force[3 * face[c] + 1] -= shape[c] * q; force[3 * face[c] + 2] -= shape[c] * w; }
        }
    }

    /// <summary>As many equations as there are unknowns, each row's right side in its last place.</summary>
    internal static void Solve(Span<double> h, Span<double> x)
    {
        int n = x.Length, w = n + 1;
        for (var i = 0; i < n; i++)
        {
            var top = i;
            for (var k = i + 1; k < n; k++) if (Math.Abs(h[w * k + i]) > Math.Abs(h[w * top + i])) top = k;
            if (top != i) for (var c = i; c < w; c++) (h[w * i + c], h[w * top + c]) = (h[w * top + c], h[w * i + c]);
            for (var k = i + 1; k < n; k++) { var f = h[w * k + i] / h[w * i + i]; if (f != 0) for (var c = i; c < w; c++) h[w * k + c] -= f * h[w * i + c]; }
        }
        for (var i = n - 1; i >= 0; i--) { var v = h[w * i + n]; for (var c = i + 1; c < n; c++) v -= h[w * i + c] * x[c]; x[i] = v / h[w * i + i]; }
    }
}
