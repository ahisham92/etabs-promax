namespace CsiProMax.ProgramFiles;

/// <summary>
/// Frame forces from the joint displacements ETABS solved for (Ahmed 2026-12-23): each element's stiffness times its
/// end displacements, less what its own loads give with its ends held, then along its stations. The element is the
/// one ETABS uses, as Structa's author worked it out (structa engine/src/analysis.rs, used with his permission, see
/// docs/CREDITS.md): bending with shear deformation, and, for a load case that starts from a P-delta case,
/// that case's axial force in the stiffness and in the moments along the element.
///
/// Set against ETABS 23.2 on Ahmed's model, 28,000 to 57,000 rows a load case, dead, ceiling, steel, wind (12 steps),
/// temperature and a mode: every value within 3.4e-6 of the load case's largest.
///
/// End releases, partial fixity and rigid end zones (Ahmed 2026-12-30: "build literally everything so that we check
/// once") are worked out as CSI's Analysis Reference describes them: a rigid end zone does not bend or shear but
/// stretches and twists with the rest; a release lies at the face of the support, so its end offset is all rigid in
/// that plane. That a release is at the face, and what it leaves on the joint, is what ETABS 23.2 lists for the pinned
/// beams of the small design model (captured 2026-12-06). All of it, with point loads and point moments, was then every row
/// ETABS 23.2's and SAP2000 26.3's own on a model with each kind of end (PC check of 2026-12-30, samples/solved-ends.zip).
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
        if (f.Away is not { } o) return l;
        // between its ends that are away from the joints: axis 2 stays as the joints give it, square to the new axis 1
        Span<double> one = [dx * l + o[3] - o[0], dy * l + o[4] - o[1], dz * l + o[5] - o[2]];
        l = Math.Sqrt(Dot(one, one));
        for (var k = 0; k < 3; k++) r[k] = one[k] / l;
        var along = Dot(r.Slice(3, 3), r[..3]);
        for (var k = 0; k < 3; k++) r[3 + k] -= along * r[k];
        var size = Math.Sqrt(Dot(r.Slice(3, 3), r.Slice(3, 3)));
        for (var k = 0; k < 3; k++) r[3 + k] /= size;
        r[6] = r[1] * r[5] - r[2] * r[4]; r[7] = r[2] * r[3] - r[0] * r[5]; r[8] = r[0] * r[4] - r[1] * r[3];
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

    /// <summary>A load along part of the element: forces and moment about axis 1 per length, in its axes, from fraction A to B; at one point, whole, with moments about axes 2 and 3 too, when A is B.</summary>
    private readonly record struct Piece(double A, double B, double V0, double V1, double F1, double F2, double F3, double M1, double M2 = 0, double M3 = 0);

    /// <summary>
    /// An element between its two flexible ends: its forces come from twelve movements in pairs, along and about axis 1
    /// (I, J), then deflection and slope of each end in the 1-2 plane and in the 1-3 plane.
    /// </summary>
    private readonly record struct Flex(double Axial, double Twist, double Ei33, double Ei22, double Phi2, double Phi3, double L2, double L3, double N, SolvedVaried? Varied)
    {
        public void Forces(ReadOnlySpan<double> d, Span<double> f)
        {
            f[1] = Axial * (d[1] - d[0]); f[0] = -f[1];
            f[3] = Twist * (d[3] - d[2]); f[2] = -f[3];
            if (Varied is not null) { Varied.Forces(N, d.Slice(4, 8), f.Slice(4, 8)); return; }
            Bend(Ei33, Phi2, L2, N, d.Slice(4, 4), f.Slice(4, 4));
            Bend(Ei22, Phi3, L3, N, d.Slice(8, 4), f.Slice(8, 4));
        }
    }

    /// <summary>Where each of an end's six fixities (along 1, 2, 3, about 1, 2, 3; I then J) is among a <see cref="Flex"/>'s twelve.</summary>
    private static readonly int[] Place = [0, 4, 8, 2, 9, 5, 1, 6, 10, 3, 11, 7];

    /// <summary>
    /// Moves the element's own ends where they are let go: a released one goes where nothing holds it, one with a spring
    /// (partial fixity) where the spring and the element are in balance. <paramref name="held"/> is what the loads give with the ends held.
    /// </summary>
    private static void Release(in Flex el, double[] springs, ReadOnlySpan<double> held, Span<double> d)
    {
        Span<int> free = stackalloc int[12];
        var n = 0;
        for (var k = 0; k < 12; k++) if (!double.IsPositiveInfinity(springs[k])) free[n++] = k;
        if (n == 0) return;
        Span<double> a = stackalloc double[12 * 13], unit = stackalloc double[12], f = stackalloc double[12], at = stackalloc double[12];
        d.CopyTo(at);
        for (var i = 0; i < n; i++) at[Place[free[i]]] = 0;
        el.Forces(at, f);
        for (var i = 0; i < n; i++) { var k = Place[free[i]]; a[13 * i + 12] = springs[free[i]] * d[k] - held[k] - f[k]; }
        for (var c = 0; c < n; c++)
        {
            unit.Clear(); unit[Place[free[c]]] = 1;
            el.Forces(unit, f);
            for (var i = 0; i < n; i++) a[13 * i + c] = f[Place[free[i]]] + (i == c ? springs[free[i]] : 0);
        }
        Span<double> size = stackalloc double[12];
        for (var i = 0; i < n; i++) size[i] = Math.Abs(a[13 * i + i]);
        // the matrix is the element's own stiffness: symmetric, none negative, so it is solved down its diagonal
        for (var c = 0; c < n; c++)
        {
            var p = a[13 * c + c];
            // let go at both ends (twist, or both moments and a shear): it turns freely, and carries nothing that way
            var loose = !(Math.Abs(p) > 1e-10 * size[c]);
            for (var i = 0; i < n; i++)
            {
                if (i == c) continue;
                var q = loose ? 0 : a[13 * i + c] / p;
                for (var k = c; k < 13; k++) a[13 * i + k] = k == c ? 0 : a[13 * i + k] - q * a[13 * c + k];
            }
            if (loose) { for (var k = c; k < 13; k++) a[13 * c + k] = 0; a[13 * c + c] = 1; }
        }
        for (var i = 0; i < n; i++) d[Place[free[i]]] = a[13 * i + 12] / a[13 * i + i];
    }

    /// <summary>A section with a member's own property modifiers.</summary>
    private static SolvedMembers.Section Changed(SolvedMembers.Section s, double[] by) => s with
    {
        A = s.A * by[0], As2 = by[1] > 0 ? s.As2 * by[1] : double.PositiveInfinity, As3 = by[2] > 0 ? s.As3 * by[2] : double.PositiveInfinity, J = s.J * by[3],
        I22 = s.I22 * by[4], I33 = s.I33 * by[5], I23 = s.I23 * Math.Sqrt(by[4] * by[5]), WeightPerLength = s.WeightPerLength * by[7],
    };

    /// <summary>
    /// Whether the movements are those of a linear case or modes that start from a case with P-delta. A frame away from its joints then also turns their moments as its
    /// arms turn with them, which a case with P-delta of its own does not show (RS17's LP and MP beside its NP, SAP2000 26.3, 2027-01-01).
    /// </summary>
    public bool Leant { get; init; }

    /// <summary>Whether the movements are a nonlinear case's, which alone takes a target force.</summary>
    public bool Nonlinear { get; init; }

    /// <summary>
    /// The forces the program kept at each element's two ends in a nonlinear case, by the element's place in its files. What a frame was drawn together by to have its target
    /// force is found step by step there and stands in no file, so its axial force is the kept one less what its loads and joints make; all else of it is as of any frame
    /// (NF, NF2, NF3, NF5 and NFM of RS26, SAP2000 26.3, 2027-01-01).
    /// </summary>
    public (double[] I, double[] J)[]? Kept { get; init; }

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
        if (el.Mirrored && s.I23 != 0) s = s with { I23 = -s.I23 };
        // SAP2000 writes the modifiers of an aluminum or cold formed member on the member (model RM, 2026-12-30)
        // a shear area that is modified to nothing is one that does not shear at all (RS16, SAP2000 26.3, 2027-01-01)
        if (el.Modifiers is { } own) s = Changed(s, own);
        var mat = _m.Materials[s.Material];
        Span<double> r = stackalloc double[9];
        var l = Axes(_m, el, r);
        if (!(l > 0)) return false;
        var n = index < _axial.Length ? _axial[index] : 0;

        // how much of each end does not bend: the rigid part of its offset, all of it in a plane with a release there
        Span<double> stiff = [el.Rigid * el.OffsetI, el.Rigid * el.OffsetJ, el.Rigid * el.OffsetI, el.Rigid * el.OffsetJ]; // plane 1-2: I, J; plane 1-3: I, J
        if (el.Springs is { } let)
            for (var k = 0; k < 2; k++)
            {
                var offset = k == 0 ? el.OffsetI : el.OffsetJ;
                bool Let(int dof) => !double.IsPositiveInfinity(let[6 * k + dof]);
                if (Let(1) || Let(5)) stiff[k] = offset;
                if (Let(2) || Let(4)) stiff[2 + k] = offset;
            }
        // one that does not bend at all is hinged at the faces of its ends too, as one let go there (PZ4B and PZ5B of RX7L, ETABS 23.2, 2027-01-01)
        if (el.Varies is null && s.I23 == 0)
        {
            if (s.I33 == 0) (stiff[0], stiff[1]) = (el.OffsetI, el.OffsetJ);
            if (s.I22 == 0) (stiff[2], stiff[3]) = (el.OffsetI, el.OffsetJ);
        }
        double l2 = l - stiff[0] - stiff[1], l3 = l - stiff[2] - stiff[3];
        if (!(l2 > 0 && l3 > 0)) return false;
        double phi2 = 12 * mat.E * s.I33 / (mat.G * s.As2 * l2 * l2), phi3 = 12 * mat.E * s.I22 / (mat.G * s.As3 * l3 * l3);
        // one that is not alike all along, or whose two bendings go together, has its own stiffness and shapes
        var varied = el.Varies is null && s.I23 == 0 ? null : Varied(at, el, s, mat, l, stiff, l2, l3);
        var flex = new Flex(varied?.Axial ?? mat.E * s.A / l, varied?.Twist ?? mat.G * s.J / l, mat.E * s.I33, mat.E * s.I22, phi2, phi3, l2, l3, n, varied);

        Span<double> e = stackalloc double[12]; // end displacements in local axes
        double[] ui = u[el.I], uj = u[el.J];
        if (el.Away is { } o6) { ui = SolvedMembers.Carried(ui, o6.AsSpan(0, 3)); uj = SolvedMembers.Carried(uj, o6.AsSpan(3, 3)); }
        for (var k = 0; k < 3; k++)
        {
            var axis = r.Slice(3 * k, 3);
            e[k] = Dot(axis, ui); e[3 + k] = Dot(axis, ui.AsSpan(3)); e[6 + k] = Dot(axis, uj); e[9 + k] = Dot(axis, uj.AsSpan(3));
        }
        Span<double> d = [e[0], e[6], e[3], e[9], e[1] + e[5] * stiff[0], e[5], e[7] - e[11] * stiff[1], e[11], e[2] - e[4] * stiff[2], -e[4], e[8] + e[10] * stiff[3], -e[10]];
        Span<double> fixedEnds = stackalloc double[12], f = stackalloc double[12], h = stackalloc double[4];
        double p0 = 0, p1 = 0, t0 = 0, t1 = 0;
        Span<double> fv = fixedEnds.Slice(4, 4), fw = fixedEnds.Slice(8, 4);
        // what the loads on the rigid parts put straight on the joints: force and moment of each, in the two planes
        Span<double> onV = stackalloc double[4], onW = stackalloc double[4];
        fixedEnds.Clear(); onV.Clear(); onW.Clear();

        List<Piece>? pieces = null;
        foreach (var load in el.Loads)
        {
            var z = factors[load.Pattern];
            if (z == 0) continue;
            switch (load.Kind)
            {
                case SolvedMembers.LoadKind.Temperature:
                    var held = (varied is null ? mat.E * s.A : varied.Axial * l) * (el.Varies?.Warms ?? mat.Alpha) * load.Values[0] * z;
                    p0 += held; p1 -= held;
                    break;
                case SolvedMembers.LoadKind.Strain:
                    var drawn = (varied is null ? mat.E * s.A : varied.Axial * l) * load.Values[0] * z;
                    p0 += drawn; p1 -= drawn;
                    break;
                case SolvedMembers.LoadKind.Strained:
                    // stretched, sheared, twisted or bent by nothing that pushes it: what its ends go by if only I is held, and then the forces that hold them
                    Strained(load, z, l, stiff, flex with { N = 0 }, fixedEnds);
                    p0 += fixedEnds[0]; p1 += fixedEnds[1]; t0 += fixedEnds[2]; t1 += fixedEnds[3]; fixedEnds[..4].Clear();
                    break;
                case SolvedMembers.LoadKind.Target: if (Nonlinear && !(index < Kept?.Length)) return false; break;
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
                    if (el.Varies is { } grows)
                    {
                        var by = el.Modifiers?[7] ?? 1;
                        foreach (var (start, stop, at0, at1) in grows.Weights(el.Beam)) (pieces ??= []).Add(new(start, stop, at0 * by, at1 * by, r[load.Axis] * load.Values[0] * z, r[3 + load.Axis] * load.Values[0] * z, r[6 + load.Axis] * load.Values[0] * z, 0));
                        break;
                    }
                    (pieces ??= []).Add(new(a, b, 1, 1, r[load.Axis] * q, r[3 + load.Axis] * q, r[6 + load.Axis] * q, 0));
                    break;
                default:
                    double f1 = 0, f2 = 0, f3 = 0, m1 = 0, m2 = 0, m3 = 0;
                    double About(int axis, Span<double> axes) => load.Global ? axes[3 * axis + load.Axis] : axis == load.Axis ? 1 : 0;
                    if (load.Kind == SolvedMembers.LoadKind.PointMoment)
                    {
                        for (var k = 0; k < load.At.Length; k++)
                            if (load.Values[k] != 0) (pieces ??= []).Add(new(load.At[k], load.At[k], load.Values[k] * z, load.Values[k] * z, 0, 0, 0, About(0, r), About(1, r), About(2, r)));
                        break;
                    }
                    if (load.Kind == SolvedMembers.LoadKind.Moment) { m1 = About(0, r) * z; m2 = About(1, r) * z; m3 = About(2, r) * z; }
                    else if (load.Global) { f1 = r[load.Axis] * z; f2 = r[3 + load.Axis] * z; f3 = r[6 + load.Axis] * z; }
                    else if (load.Axis == 0) f1 = z;
                    else if (load.Axis == 1) f2 = z;
                    else f3 = z;
                    if (load.Kind == SolvedMembers.LoadKind.Point)
                    {
                        for (var k = 0; k < load.At.Length; k++) if (load.Values[k] != 0) (pieces ??= []).Add(new(load.At[k], load.At[k], load.Values[k], load.Values[k], f1, f2, f3, 0));
                        break;
                    }
                    for (var k = 0; k + 1 < load.At.Length; k++)
                        if (load.At[k + 1] > load.At[k]) (pieces ??= []).Add(new(load.At[k], load.At[k + 1], load.Values[k], load.Values[k + 1], f1, f2, f3, m1, m2, m3));
                    break;
            }
        }
        // what the loads give with the ends held
        if (pieces is not null)
            foreach (var c in pieces)
            {
                double[] parts = el.Varies is { } grown && c.A != c.B ? grown.Cuts(c.A, c.B) : [c.A, c.B];
                for (var g = 0; g < (c.A == c.B ? 1 : 4 * (parts.Length - 1)); g++)
                {
                    var (x, q) = Spot(c, parts[g / 4], parts[g / 4 + 1], l, g % 4);
                    if (el.Varies is not null)
                    {
                        double far = varied!.Share(x, false), turned = varied.Share(x, true);
                        p0 -= c.F1 * q * (1 - far); p1 -= c.F1 * q * far; t0 -= c.M1 * q * (1 - turned); t1 -= c.M1 * q * turned;
                        continue;
                    }
                    p0 -= c.F1 * q * (1 - x); p1 -= c.F1 * q * x;
                    t0 -= c.M1 * q * (1 - x); t1 -= c.M1 * q * x;
                }
                if (varied is not null) { Along(c, varied, l, stiff, fixedEnds.Slice(4, 8), onV, onW); continue; }
                Across(c, c.F2, l, stiff[0], stiff[1], phi2, fv, onV, h);
                Across(c, c.F3, l, stiff[2], stiff[3], phi3, fw, onW, h);
                // a slope in the 1-3 plane is a turn about axis 2 the other way
                Turn(c, c.M3, l, stiff[0], stiff[1], phi2, fv, onV);
                Turn(c, -c.M2, l, stiff[2], stiff[3], phi3, fw, onW);
            }
        // one with a modifier of 0 holds nothing that way: what pulls or twists it is all held by its first end, and it bends as between two hinges
        // (RS22, SAP2000 26.3, 2027-01-01, every modifier of 0; Ahmed: no result is left to the program. A twisting load with a torsion modifier of 0 is taken the same way)
        if (varied is null)
        {
            if (s.A == 0) { p0 += p1; p1 = 0; }
            if (s.J == 0) { t0 += t1; t1 = 0; }
            if (s.I33 == 0) Hinge(fv, l2);
            if (s.I22 == 0) Hinge(fw, l3);
        }
        static void Hinge(Span<double> f, double l) { var q = (f[1] + f[3]) / l; f[0] -= q; f[2] += q; f[1] = f[3] = 0; }
        fixedEnds[0] = p0; fixedEnds[1] = p1; fixedEnds[2] = t0; fixedEnds[3] = t1;
        // a rigid end turns with its joint, also where the element is let go at it
        Span<double> ends = [0, d[5], 0, d[7], 0, d[9], 0, d[11]];
        if (el.Springs is { } springs)
        {
            if (n != 0)
            {
                // with P-delta only the joints' movements let the ends go with the pull on; what the loads let them go by is reckoned without it
                // (the beam of RS17 with a hinge at its rigid end, SAP2000 26.3, 2027-01-01)
                var still = flex with { N = 0 };
                Span<double> by = stackalloc double[12];
                by.Clear();
                Release(still, springs, fixedEnds, by);
                still.Forces(by, f);
                for (var k = 0; k < 12; k++) { fixedEnds[k] += f[k]; f[k] = 0; }
                Release(flex, springs, f, d);
            }
            else Release(flex, springs, fixedEnds, d);
        }
        flex.Forces(d, f);
        for (var k = 0; k < 12; k++) fixedEnds[k] += f[k]; // fv and fw are parts of it
        p0 = fixedEnds[0]; p1 = fixedEnds[1]; t0 = fixedEnds[2]; t1 = fixedEnds[3];
        // (also where it was drawn in the case this one goes on from)
        if (Nonlinear && index < Kept?.Length && Array.Exists(el.Loads, q => q.Kind == SolvedMembers.LoadKind.Target)) { var more = -Kept[index].I[0] - p0; p0 += more; p1 -= more; }
        ReadOnlySpan<double> v = d.Slice(4, 4), w = d.Slice(8, 4);

        // ETABS lists the stations of a frame cut by the mesh along a length a little other than the elements' own (where
        // the mesh joins pieces millimetres long), and works them out at the same part of the element's own length.
        // a piece cut at a hinge is listed to its very end, though the files have an end length there (RS1P of 2026-12-31)
        var listed = stations.Length > 0 ? stations[^1] >= l * (1 - 1e-6) ? stations[^1] : stations[^1] + el.OffsetJ : 0;
        var stretch = listed > 0 ? l / listed : 1;
        for (var k = 0; k < stations.Length; k++)
        {
            var x = stations[k] * stretch;
            // the bending is reckoned from where each plane's flexible part begins; no station lies before it
            double x2 = x - stiff[0], x3 = x - stiff[2];
            double p = -p0, v2 = -fv[0], v3 = -fw[0], t = -t0, m2 = -fw[1] + fw[0] * x3, m3 = -fv[1] + fv[0] * x2;
            if (n != 0 && varied is not null)
            {
                // the pull bends it along the shape of an element alike all along whose share of shear is this one's (<see cref="SolvedVaried.Phi2"/>), as its stiffness under the
                // pull says too, not along the shape it takes (FN and F2O to FW5 of RS23, SAP2000 26.3, at mid-length, 2027-01-01)
                Shapes(x3 / l3, l3, varied.Phi3, h);
                m2 += n * (h[0] * w[0] + h[1] * w[1] + h[2] * w[2] + h[3] * w[3] - w[0]);
                Shapes(x2 / l2, l2, varied.Phi2, h);
                m3 += n * (h[0] * v[0] + h[1] * v[1] + h[2] * v[2] + h[3] * v[3] - v[0]);
            }
            else if (n != 0)
            {
                // one with hinges takes its bent shape without what the shear deforms (RS2U's pushover, SAP2000 26.3, every station, 2027-01-01)
                Shapes(x3 / l3, l3, el.Hinged ? 0 : phi3, h);
                m2 += n * (h[0] * w[0] + h[1] * w[1] + h[2] * w[2] + h[3] * w[3] - w[0]);
                Shapes(x2 / l2, l2, el.Hinged ? 0 : phi2, h);
                m3 += n * (h[0] * v[0] + h[1] * v[1] + h[2] * v[2] + h[3] * v[3] - v[0]);
            }
            if (pieces is not null)
                foreach (var c in pieces)
                {
                    if (c.A == c.B)
                    {
                        // a point load counts from its own station on; where that is listed twice, only at the second
                        // (one at the element's very end counts from the next element on: RS18's meshed frame, SAP2000 26.3, 2027-01-01)
                        var on = c.A * l;
                        if (on > x + 1e-9 * l || varied is not null && c.A > 1 - 1e-9 && k + 1 == stations.Length || Math.Abs(on - x) <= 1e-9 * l && k + 1 < stations.Length && Math.Abs(stations[k + 1] - stations[k]) <= 1e-9 * l) continue;
                        p -= c.F1 * c.V0; t -= c.M1 * c.V0;
                        if (on >= stiff[0]) { v2 -= c.F2 * c.V0; m3 += c.F2 * c.V0 * (x - on) - c.M3 * c.V0; }
                        if (on >= stiff[2]) { v3 -= c.F3 * c.V0; m2 += c.F3 * c.V0 * (x - on) + c.M2 * c.V0; }
                        continue;
                    }
                    var (sum, _) = Before(c, 0, x, l);
                    p -= c.F1 * sum; t -= c.M1 * sum;
                    var (sum2, arm2) = Before(c, stiff[0], x, l);
                    v2 -= c.F2 * sum2; m3 += c.F2 * arm2 - c.M3 * sum2;
                    var (sum3, arm3) = Before(c, stiff[2], x, l);
                    v3 -= c.F3 * sum3; m2 += c.F3 * arm3 + c.M2 * sum3;
                }
            var o = rows.Slice(6 * k, 6);
            o[0] = p; o[1] = v2; o[2] = v3; o[3] = t; o[4] = m2; o[5] = m3;
        }

        if (joints.Length < 12) return true;
        // from the flexible ends to the joints: the shear's moment over the rigid part, the axial force's, and the loads on it
        ToJoints(fv, ends[..4], onV, stiff[0], stiff[1], n);
        ToJoints(fw, ends[4..], onW, stiff[2], stiff[3], n);
        ReadOnlySpan<double> local = [p0, fv[0], fw[0], t0, -fw[1], fv[1], p1, fv[2], fw[2], t1, -fw[3], fv[3]];
        for (var part = 0; part < 4; part++)
            for (var a = 0; a < 3; a++)
                joints[3 * part + a] = r[a] * local[3 * part] + r[3 + a] * local[3 * part + 1] + r[6 + a] * local[3 * part + 2];
        if (el.Away is { } from) { SolvedMembers.OnJoint(joints[..6], from.AsSpan(0, 3)); SolvedMembers.OnJoint(joints.Slice(6, 6), from.AsSpan(3, 3)); }
        if (Leant && n != 0 && el.Away is { } arm)
            for (var k = 0; k < 2; k++)
            {
                // the arm from the joint turns with it, and the pull acts at its end: as much of it as lies along the element, and the turn across it
                ReadOnlySpan<double> turn = (k == 0 ? u[el.I] : u[el.J]).AsSpan(3, 3), axis = r[..3];
                double along = n * Dot(axis, arm.AsSpan(3 * k, 3)) * (k == 0 ? 1 : -1), about = Dot(axis, turn);
                for (var a = 0; a < 3; a++) joints[6 * k + 3 + a] += along * (turn[a] - about * axis[a]);
            }
        return true;
    }

    /// <summary>
    /// The axial force each frame is pulled sideways with (P-delta), from those at its ends: what it stretches by, which is their mean over its length. That is halfway between
    /// the two ends only where its loads along it are even; a load that grows or stands nearer one end takes from it (RS17, SAP2000 26.3, 2027-01-01: 0.15 % of the pull).
    /// </summary>
    /// <param name="ends">The forces at the two ends, by the element's place in the program's files.</param>
    /// <param name="factors">How much of each load pattern was on then; null when it is not known.</param>
    public static double[] Pulls(SolvedMembers m, (double[] I, double[] J)[] ends, double[]? factors)
    {
        double[] made = [.. ends.Select(e => (e.I[0] + e.J[0]) / 2)];
        if (factors is null) return made;
        Span<double> r = stackalloc double[9];
        foreach (var (index, el) in m.Frames)
        {
            if (el.Why is not null || index >= made.Length || el.Loads.Length == 0) continue;
            // one whose area changes along it stretches more where it is thin: a force counts there for more (RS17, 2027-01-01)
            double Share(double x) => el.Varies is { } grown ? grown.Stretched(x) : x;
            var l = Axes(m, el, r);
            void Spread(in Piece c, double size, ref double pull)
            {
                double[] parts = el.Varies is { } changes ? changes.Cuts(c.A, c.B) : [c.A, c.B];
                for (var g = 0; g < 4 * (parts.Length - 1); g++) { var (x, q) = Spot(c, parts[g / 4], parts[g / 4 + 1], l, g % 4); pull -= size * q * (0.5 - Share(x)); }
            }
            foreach (var load in el.Loads)
            {
                var z = factors[load.Pattern];
                if (z == 0) continue;
                var along = (load.Global ? r[load.Axis] : load.Axis == 0 ? 1 : 0) * z;
                if (load.Kind == SolvedMembers.LoadKind.Point) for (var k = 0; k < load.At.Length; k++) made[index] -= along * load.Values[k] * (0.5 - Share(load.At[k]));
                else if (load.Kind == SolvedMembers.LoadKind.Force)
                    for (var k = 0; k + 1 < load.At.Length; k++)
                    {
                        if (!(load.At[k + 1] > load.At[k])) continue;
                        var c = new Piece(load.At[k], load.At[k + 1], load.Values[k], load.Values[k + 1], 1, 0, 0, 0);
                        Spread(c, along, ref made[index]);
                    }
                else if (load.Kind == SolvedMembers.LoadKind.SelfWeight && el.Varies is { } grows)
                {
                    foreach (var (start, stop, w0, w1) in grows.Weights(el.Beam)) Spread(new Piece(start, stop, w0, w1, 1, 0, 0, 0), r[load.Axis] * z * load.Values[0] * (el.Modifiers?[7] ?? 1), ref made[index]);
                }
                else if (load.Kind == SolvedMembers.LoadKind.SelfWeight && el.Beam && el.OffsetI != el.OffsetJ)
                {
                    // over its clear length only
                    double oi = el.OffsetI / l, oj = el.OffsetJ / l;
                    if (oi + oj > 0.99) { var k = 0.99 / (oi + oj); oi *= k; oj *= k; }
                    made[index] -= r[load.Axis] * z * load.Values[0] * m.Sections[el.Section].WeightPerLength * l * (1 - oi - oj) * (oj - oi) / 2;
                }
            }
        }
        return made;
    }

    private readonly System.Collections.Concurrent.ConcurrentDictionary<int, SolvedVaried> _varied = [];

    /// <summary>The stiffness and shapes of an element that is not alike all along, made once.</summary>
    private SolvedVaried Varied(int at, SolvedMembers.Frame el, SolvedMembers.Section s, SolvedMembers.Material mat, double l, ReadOnlySpan<double> stiff, double l2, double l3) =>
        _varied.TryGetValue(at, out var made) ? made : _varied[at] = new(el.Varies is not { } v ? new(s, s, 1, 1) : el.Modifiers is { } own ? v.With(x => Changed(x, own)) : v, mat.E, mat.G, l, stiff[0], l2, stiff[2], l3);

    /// <summary>As <see cref="Across"/> and <see cref="Turn"/>, for an element whose shapes are its own: a load in one plane pushes its ends in both.</summary>
    private static void Along(in Piece c, SolvedVaried el, double l, ReadOnlySpan<double> stiff, Span<double> held, Span<double> onV, Span<double> onW)
    {
        Span<double> h = stackalloc double[32];
        for (var plane = 0; plane < 2; plane++)
        {
            // a slope in the 1-3 plane is a turn about axis 2 the other way
            double size = plane == 0 ? c.F2 : c.F3, turn = plane == 0 ? c.M3 : -c.M2;
            if (size == 0 && turn == 0) continue;
            double stiffI = stiff[2 * plane], stiffJ = stiff[2 * plane + 1], a = stiffI / l, b = 1 - stiffJ / l, flexible = l - stiffI - stiffJ;
            var on = plane == 0 ? onV : onW;
            for (var part = 0; part < 3; part++)
            {
                double from = part switch { 0 => c.A, 1 => Math.Max(c.A, a), _ => Math.Max(c.A, b) }, to = part switch { 0 => Math.Min(c.B, a), 1 => Math.Min(c.B, b), _ => c.B };
                if (c.A == c.B ? part != (c.A < a ? 0 : c.A > b ? 2 : 1) : !(to > from)) continue;
                // the shapes of an element that changes along it are not of a power of the length: more points, in parts
                double[] cuts = c.A == c.B ? [from, to] : el.Cuts(from, to);
                for (var cut = 0; cut + 1 < cuts.Length; cut++)
                    for (var g = 0; g < (c.A == c.B ? 1 : 4); g++)
                    {
                        var (x, q) = Spot(c, cuts[cut], cuts[cut + 1], l, g);
                        var m = turn * q;
                        q *= size;
                        if (part == 0) { on[0] -= q; on[1] -= q * x * l + m; }
                        else if (part == 2) { on[2] -= q; on[3] += q * (1 - x) * l - m; }
                        else
                        {
                            var t = (x * l - stiffI) / flexible;
                            if (q != 0) { el.Shapes(t, h); for (var k = 0; k < 8; k++) held[k] -= h[16 * plane + k] * q; }
                            if (m != 0) { el.Shapes(t, h, turns: true); for (var k = 0; k < 8; k++) held[k] -= h[16 * plane + 8 + k] * m; }
                        }
                    }
            }
        }
    }

    /// <summary>One of a load's four Gauss points between two fractions of the length, and what it carries there; a point load's own place.</summary>
    private static (double X, double Q) Spot(in Piece c, double from, double to, double l, int g)
    {
        if (c.A == c.B) return (c.A, c.V0);
        double x = from + (to - from) * (GaussAt[g] + 1) / 2;
        return (x, (c.V0 + (c.V1 - c.V0) * (x - c.A) / (c.B - c.A)) * (to - from) * l * GaussW[g] / 2);
    }

    /// <summary>What a load across the element gives with its ends held, in one plane: on the flexible part through its shapes, on a rigid end straight to the joint.</summary>
    private static void Across(in Piece c, double size, double l, double stiffI, double stiffJ, double phi, Span<double> held, Span<double> onJoints, Span<double> h)
    {
        if (size == 0) return;
        double a = stiffI / l, b = 1 - stiffJ / l, flexible = l - stiffI - stiffJ;
        for (var part = 0; part < 3; part++)
        {
            double from = part switch { 0 => c.A, 1 => Math.Max(c.A, a), _ => Math.Max(c.A, b) }, to = part switch { 0 => Math.Min(c.B, a), 1 => Math.Min(c.B, b), _ => c.B };
            if (c.A == c.B ? part != (c.A < a ? 0 : c.A > b ? 2 : 1) : !(to > from)) continue;
            for (var g = 0; g < (c.A == c.B ? 1 : 4); g++)
            {
                var (x, q) = Spot(c, from, to, l, g);
                q *= size;
                if (part == 0) { onJoints[0] -= q; onJoints[1] -= q * x * l; }
                else if (part == 2) { onJoints[2] -= q; onJoints[3] += q * (1 - x) * l; }
                else
                {
                    Shapes((x * l - stiffI) / flexible, flexible, phi, h);
                    for (var k = 0; k < 4; k++) held[k] -= h[k] * q;
                }
            }
        }
    }

    /// <summary>
    /// What a moment at a point, or along a part of it, gives with the ends held, in one plane: it works on the turn of the section there, which is not
    /// the slope of the deflection once the element deforms in shear. On a rigid end it goes straight to the joint.
    /// </summary>
    private static void Turn(in Piece c, double size, double l, double stiffI, double stiffJ, double phi, Span<double> held, Span<double> onJoints)
    {
        if (size == 0) return;
        double a = stiffI / l, b = 1 - stiffJ / l, flexible = l - stiffI - stiffJ;
        for (var part = 0; part < 3; part++)
        {
            double from = part switch { 0 => c.A, 1 => Math.Max(c.A, a), _ => Math.Max(c.A, b) }, to = part switch { 0 => Math.Min(c.B, a), 1 => Math.Min(c.B, b), _ => c.B };
            if (c.A == c.B ? part != (c.A < a ? 0 : c.A > b ? 2 : 1) : !(to > from)) continue;
            for (var g = 0; g < (c.A == c.B ? 1 : 4); g++)
            {
                var (at, q) = Spot(c, from, to, l, g);
                var m = size * q;
                if (part == 0) { onJoints[1] -= m; continue; }
                if (part == 2) { onJoints[3] -= m; continue; }
                double x = (at * l - stiffI) / flexible, k = m / (1 + phi);
                held[0] -= k * 6 / flexible * (x * x - x); held[2] += k * 6 / flexible * (x * x - x);
                held[1] -= k * (1 - 4 * x + 3 * x * x + phi * (1 - x)); held[3] -= k * (3 * x * x - 2 * x + phi * x);
            }
        }
    }

    /// <summary>Adds the forces that hold the ends of an element whose strain (its first value at I, its second at J, even between) nothing pushes: axis 0 a stretch, 1 and 2 a
    /// shear along 2 and 3, 3 a twist, 4 and 5 a bend about 2 and 3.</summary>
    private static void Strained(SolvedMembers.Load load, double z, double l, ReadOnlySpan<double> stiff, in Flex flex, Span<double> held)
    {
        double a = load.Values[0] * z, b = load.Values[^1] * z;
        Span<double> gone = stackalloc double[12], f = stackalloc double[12];
        gone.Clear();
        switch (load.Axis)
        {
            case 0: gone[1] = (a + b) / 2 * l; break;
            case 3: gone[3] = (a + b) / 2 * l; break;
            default:
                var plane = load.Axis is 1 or 5 ? 0 : 1;
                double span = l - stiff[2 * plane] - stiff[2 * plane + 1], rise = b - a, first = a + rise * stiff[2 * plane] / l, last = b - rise * stiff[2 * plane + 1] / l;
                if (load.Axis < 3) gone[6 + 4 * plane] = (first + last) / 2 * span;
                else { var way = plane == 0 ? 1 : -1; gone[6 + 4 * plane] = way * span * span * (first / 3 + last / 6); gone[7 + 4 * plane] = way * (first + last) / 2 * span; }
                break;
        }
        flex.Forces(gone, f);
        for (var k = 0; k < 12; k++) held[k] -= f[k];
    }

    /// <summary>A load's sum between two distances along the element, and its moment about the second.</summary>
    private static (double Sum, double Arm) Before(in Piece c, double begin, double x, double l)
    {
        double from = Math.Max(c.A * l, begin), len = Math.Min(c.B * l, x) - from;
        if (len <= 0) return (0, 0);
        double rise = (c.V1 - c.V0) / ((c.B - c.A) * l), first = c.V0 + rise * (from - c.A * l), end = first + rise * len;
        return ((first + end) / 2 * len, first * len * (x - from - len / 2) + (end - first) / 2 * len * (x - from - 2 * len / 3));
    }

    private static void ToJoints(Span<double> f, ReadOnlySpan<double> d, ReadOnlySpan<double> on, double stiffI, double stiffJ, double n)
    {
        f[1] += (f[0] + n * d[1]) * stiffI + on[1];
        f[3] += (n * d[3] - f[2]) * stiffJ + on[3];
        f[0] += on[0]; f[2] += on[2];
    }
}
