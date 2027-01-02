namespace CsiProMax.ProgramFiles;

/// <summary>
/// The bending of a frame element that is not alike all along (a nonprismatic section) or that bends out of the plane it is pushed in (an angle on its
/// legs, whose product of inertia is not 0). SAP2000 takes it from the section's flexibility added up along the element, each value of the section where it is:
/// A, the shear areas, J and the weight grow along a line, and the root of each bending stiffness that the section names (none, square or cube) does.
/// Learnt from RS17, SAP2000 26.3 (Ahmed 2027-01-01): the ends' movements of its nonprismatic and its angle column come out to the last digit.
/// </summary>
internal sealed class SolvedVaried
{
    /// <summary>A stretch of a frame that changes along its length, from one share of it to another; whether it is an offset at its end, and what a degree stretches its ends by.</summary>
    internal readonly record struct Stretch(double From, double To, SolvedMembers.Section I, SolvedMembers.Section J, int Root33, int Root22, bool Offset, double Alpha0, double Alpha1);

    /// <summary>A section's values at a place: what they are at the element's two ends and by which root they go from one to the other.</summary>
    internal readonly record struct Ends(SolvedMembers.Section I, SolvedMembers.Section J, int Root33, int Root22)
    {
        /// <summary>
        /// For the piece a rigid end is: where its section begins to change (0.99), or ends changing, counted from the start, as a negative number (-0.01); 0 when it
        /// changes all along. SAP2000 lets the section change already over the last 1% of that piece next to the frame (FL and FR of RS19, 26.3, 2027-01-01).
        /// </summary>
        public double Kink { get; init; }

        /// <summary>The shares of its segment it begins and ends at, and what a degree stretches the section there by.</summary>
        public double From { get; init; }
        public double To { get; init; }
        public Func<double, double>? Warm { get; init; }

        /// <summary>What a degree stretches it by, over its whole length: its ends' mean, and for the piece at a rigid end that over the 1% it changes along and its end's over the rest.</summary>
        public double? Warms
        {
            get
            {
                if (Parts is not null) return Parts.Sum(p => (p.To - p.From) * (p.Alpha0 + p.Alpha1) / 2);
                if (Warm is not { } at) return null;
                double a = at(From), b = at(To);
                return Kink > 0 ? a + (b - a) * 0.5 * (1 - Kink) : Kink < 0 ? b + (a - b) * 0.5 * -Kink : (a + b) / 2;
            }
        }

        /// <summary>Its weight per length along it: stretches from one share of its length to another, each with its values at both.</summary>
        /// <param name="clear">A beam's: over its clear length only, without the offsets at its ends.</param>
        public (double From, double To, double At0, double At1)[] Weights(bool clear = false)
        {
            if (Parts is not null) return [.. Parts.Where(p => !(clear && p.Offset)).Select(p => (p.From, p.To, p.I.WeightPerLength, p.J.WeightPerLength))];
            double a = I.WeightPerLength, b = J.WeightPerLength;
            return Kink > 0 ? [(0, Kink, a, a), (Kink, 1, a, b)] : Kink < 0 ? [(0, -Kink, a, b), (-Kink, 1, b, b)] : [(0, 1, a, b)];
        }

        /// <summary>
        /// The stretches of a frame that ETABS leaves whole, in shares of its length: its section's segments over its clear length, and an offset at either end with the section beside it.
        /// SAP2000 makes an element of each, ETABS one of them all (RX7L, ETABS 23.2, 2027-01-01). Null for an element that lies on one segment.
        /// </summary>
        public Stretch[]? Parts { get; init; }

        /// <summary>A value of the section at a share of the length; <paramref name="bends"/> 33 or 22 for a bending stiffness, which goes by its root.</summary>
        public double Value(double t, Func<SolvedMembers.Section, double> of, int bends = 0)
        {
            if (Parts is null) return Between(of(I), of(J), On(t), bends == 33 ? Root33 : bends == 22 ? Root22 : 1);
            var k = 0;
            while (k + 1 < Parts.Length && t > Parts[k].To) k++;
            var p = Parts[k];
            return Between(of(p.I), of(p.J), (t - p.From) / (p.To - p.From), bends == 33 ? p.Root33 : bends == 22 ? p.Root22 : 1);
        }

        /// <summary>The places between two shares of the length to cut a sum at, so that nothing changes abruptly within a piece: eight even pieces, and the segments' ends.</summary>
        public double[] Cuts(double from, double to)
        {
            var even = Enumerable.Range(0, 9).Select(k => from + (to - from) * k / 8);
            return Parts is null ? [.. even] : [.. even.Concat(Parts.Select(p => p.To).Where(x => x > from + 1e-9 && x < to - 1e-9)).Order()];
        }

        /// <summary>How much of what a force along it stretches it by lies before a share of its length.</summary>
        public double Stretched(double x)
        {
            static double Sum(double a0, double a1, double share) => a0 == a1 ? share / a0 : Math.Log(1 + (a1 / a0 - 1) * share) / (a1 - a0);
            if (Parts is null) return Kink != 0 || I.A == J.A ? x : Sum(I.A, J.A, x) / Sum(I.A, J.A, 1);
            double all = 0, before = 0;
            foreach (var p in Parts)
            {
                all += (p.To - p.From) * Sum(p.I.A, p.J.A, 1);
                if (x > p.From) before += (p.To - p.From) * Sum(p.I.A, p.J.A, Math.Min(1, (x - p.From) / (p.To - p.From)));
            }
            return before / all;
        }

        /// <summary>The same with a member's own modifiers in every section.</summary>
        public Ends With(Func<SolvedMembers.Section, SolvedMembers.Section> by) => this with { I = by(I), J = by(J), Parts = Parts?.Select(p => p with { I = by(p.I), J = by(p.J) }).ToArray() };

        /// <summary>How much of the way from I's values to J's a place has come.</summary>
        public double On(double t) => Kink == 0 ? t : Kink > 0 ? Math.Max(0, (t - Kink) / (1 - Kink)) : Math.Min(1, t / -Kink);

        /// <summary>
        /// The piece at a rigid end of a frame with these values: its end's own section, and over its last 1% the change it has in the frame. A property that changes by less
        /// than 1 part in 1000 there, a bending stiffness by its root, stays as it is (RS18 and RS19, SAP2000 26.3, 2027-01-01: every joint force of 23 such pieces is SAP2000's own).
        /// </summary>
        /// <param name="start">Whether it is the piece at I.</param>
        /// <param name="piece">Its length as a share of the segment's beside it.</param>
        public Ends Tip(bool start, double piece)
        {
            var t = 0.01 * piece;
            var (own, on) = start ? (I, J) : (J, I);
            double At(double a, double b, int root = 1) => Kept(a, Between(a, b, t, root), root);
            var tip = own with { A = At(own.A, on.A), As2 = At(own.As2, on.As2), As3 = At(own.As3, on.As3), J = At(own.J, on.J), I22 = At(own.I22, on.I22, Root22), I33 = At(own.I33, on.I33, Root33), WeightPerLength = Between(own.WeightPerLength, on.WeightPerLength, t) };
            var ends = start ? new Ends(own, tip, Root33, Root22) { Kink = 0.99, From = 0, To = t } : new Ends(tip, own, Root33, Root22) { Kink = -0.01, From = 1 - t, To = 1 };
            return ends with { Warm = Warm };
        }

        /// <summary>
        /// The values SAP2000 works an element with: a property that changes by less than 1 part in 1000 from its one end to its other, a bending stiffness by its root, is the first
        /// end's all along. Each property on its own, its weight as it is (21 cantilevers of RS31 to the last digit, SAP2000 26.3, 2027-01-02).
        /// </summary>
        public Ends Steadied() => this with { J = J with { A = Kept(I.A, J.A), As2 = Kept(I.As2, J.As2), As3 = Kept(I.As3, J.As3), J = Kept(I.J, J.J), I22 = Kept(I.I22, J.I22, Root22), I33 = Kept(I.I33, J.I33, Root33) } };

        /// <summary>
        /// Whether a bending stiffness changes so little that SAP2000's own division by that change (to the fifth power and more, for a load along the element) leaves it few digits:
        /// up to 1 part in 1000 off in the end forces of a load along it where the root changes by 0.1% to 1%, unevenly and without a pattern; its stiffness, its weight and
        /// its warmth are whole there (F2C of RS19, XD4C to XD7C of RS27, SAP2000 26.3, 2027-01-02).
        /// </summary>
        public bool Hardly => Parts is null && Kink == 0 && (Small(I.I33, J.I33, Root33) || Small(I.I22, J.I22, Root22));
        private static bool Small(double a, double b, int root) => Math.Abs(Math.Pow(b / a, 1.0 / root) - 1) is > 1e-9 and < 1e-2;

        private static double Kept(double a, double b, int root = 1) => Math.Abs(Math.Pow(b / a, 1.0 / root) - 1) < 1e-3 ? a : b;

        public static double Between(double a, double b, double t, int root = 1) => a == b ? a : root switch
        {
            1 => a + (b - a) * t,
            2 => Math.Pow(Math.Sqrt(a) + (Math.Sqrt(b) - Math.Sqrt(a)) * t, 2),
            _ => Math.Pow(Math.Cbrt(a) + (Math.Cbrt(b) - Math.Cbrt(a)) * t, 3),
        };
    }

    private static readonly double[] At = [-0.9324695142031521, -0.6612093864662645, -0.2386191860831969, 0.2386191860831969, 0.6612093864662645, 0.9324695142031521];
    private static readonly double[] W = [0.1713244923791704, 0.3607615730481386, 0.4679139345726910, 0.4679139345726910, 0.3607615730481386, 0.1713244923791704];

    private readonly Ends _s;
    private readonly double _l, _e, _g, _l2, _l3, _from2, _from3;
    private readonly int _parts;
    private readonly double[] _at;
    /// <summary>What the end forces (V2, M3, V3, M2 at J) come to for the eight movements; rows of eight.</summary>
    private readonly double[] _force = new double[32];
    /// <summary>At the start of each part, for each of the four end forces: the turns and the movements in the two planes up to there.</summary>
    private readonly double[] _turn, _move;
    private readonly double[] _axial, _twist;
    /// <summary>The stiffness, and what each unit of axial force adds to it: eight by eight.</summary>
    public readonly double[] Stiff = new double[64], Pull = new double[64];

    /// <summary>The share of shear of an even element that an axial force pulls as it does this one, in the 1-2 plane and in the 1-3 plane (<see cref="Pulled"/>).</summary>
    public double Phi2 { get; private set; }
    public double Phi3 { get; private set; }
    public double[] Cuts(double from, double to) => _s.Cuts(from, to);
    public double Axial => 1 / _axial[^1];
    public double Twist => 1 / _twist[^1];

    public SolvedVaried(in Ends s, double e, double g, double l, double from2, double l2, double from3, double l3)
    {
        (_s, _e, _g, _l, _from2, _l2, _from3, _l3) = (s, e, g, l, from2, l2, from3, l3);
        // the sums go from one cut to the next, and every abrupt change of the section lies on a cut of each of the three: along the whole, and along either plane's flexible part
        var even = s.Parts is null && s.I == s.J ? 1 : s.Kink != 0 ? 200 : 16;
        _at = [.. Enumerable.Range(0, even + 1).Select(k => (double)k / even)];
        if (s.Parts is { } cut)
        {
            var all = new List<double>(_at);
            foreach (var p in cut[..^1]) foreach (var y0 in new[] { p.To, (p.To * l - from2) / l2, (p.To * l - from3) / l3 }) if (y0 is > 0 and < 1 && !all.Exists(y => Math.Abs(y - y0) < 1e-12)) all.Add(y0);
            all.Sort();
            _at = [.. all];
        }
        _parts = _at.Length - 1;
        _axial = new double[_parts + 1]; _twist = new double[_parts + 1];
        _turn = new double[8 * (_parts + 1)]; _move = new double[8 * (_parts + 1)];
        for (var k = 0; k < _parts; k++)
        {
            for (var q = 0; q < 6; q++)
            {
                double t = _at[k] + (_at[k + 1] - _at[k]) * (At[q] + 1) / 2, w = W[q] / 2 * (_at[k + 1] - _at[k]) * l;
                _axial[k + 1] += w / (e * s.Value(t, x => x.A)); _twist[k + 1] += w / (g * s.Value(t, x => x.J));
            }
            _axial[k + 1] += _axial[k]; _twist[k + 1] += _twist[k];
            On(k, 1, _turn.AsSpan(8 * k, 8), _move.AsSpan(8 * k, 8), _turn.AsSpan(8 * k + 8, 8), _move.AsSpan(8 * k + 8, 8));
        }
        // the end's movements (v, its slope, w, its slope) for each end force, and the other way about
        Span<double> h = stackalloc double[4 * 5], x = stackalloc double[4];
        Span<double> f = stackalloc double[16];
        for (var b = 0; b < 4; b++)
        {
            f[b] = _move[8 * _parts + b]; f[4 + b] = _turn[8 * _parts + b]; f[8 + b] = _move[8 * _parts + 4 + b]; f[12 + b] = _turn[8 * _parts + 4 + b];
        }
        for (var d = 0; d < 8; d++)
        {
            for (var i = 0; i < 4; i++) for (var b = 0; b < 4; b++) h[5 * i + b] = f[4 * i + b];
            // the end's movement beyond what the start carries along
            for (var i = 0; i < 4; i++) h[5 * i + 4] = Beyond(i, d);
            SolvedSolids.Solve(h, x);
            for (var b = 0; b < 4; b++) _force[8 * b + d] = x[b];
        }
        for (var i = 0; i < 8; i++) for (var d = 0; d < 8; d++) for (var b = 0; b < 4; b++) Stiff[8 * i + d] += Beyond(b, i) * _force[8 * b + d];
        Pulled(0, _l2); Pulled(4, _l3);
    }

    /// <summary>
    /// What an axial force adds to the stiffness in one plane: as that of an element alike all along (<see cref="SolvedFrames"/>), whose share of shear comes from the
    /// whole of this one's: its shear flexibility beside its bending flexibility about the place where that is in balance (RS17's nonprismatic and angle columns with
    /// P-delta, SAP2000 26.3, 2027-01-01, to the last digit; the element's own shapes do not give it).
    /// </summary>
    private void Pulled(int at, double l)
    {
        double shear = 0, c0 = 0, c1 = 0, c2 = 0;
        Span<double> c = stackalloc double[8];
        for (var k = 0; k < _parts; k++)
            for (var q = 0; q < 6; q++)
            {
                double t = _at[k] + (_at[k + 1] - _at[k]) * (At[q] + 1) / 2, w = W[q] / 2 * (_at[k + 1] - _at[k]);
                Curve(t, c);
                // the curve a moment alone gives in its own plane
                var bend = c[at == 0 ? 1 : 7];
                c0 += w * bend; c1 += w * bend * t; c2 += w * bend * t * t;
                shear += w / (_g * (at == 0 ? _s.Value((_from2 + t * _l2) / _l, x => x.As2) : _s.Value((_from3 + t * _l3) / _l, x => x.As3)));
            }
        double p = shear / (l * l * (c2 - c1 * c1 / c0)); if (at == 0) Phi2 = p; else Phi3 = p; double g = 1 / (l * (1 + p) * (1 + p));
        double a = g * (1.2 + 2 * p + p * p), b = g * l / 10, d = g * l * l * (2.0 / 15 + p / 6 + p * p / 12), e = -g * l * l * (1.0 / 30 + p / 6 + p * p / 12);
        ReadOnlySpan<double> own = [a, b, -a, b, b, d, -b, e, -a, -b, a, -b, b, e, -b, d];
        for (var i = 0; i < 4; i++) for (var j = 0; j < 4; j++) Pull[8 * (at + i) + at + j] = own[4 * i + j];
    }

    private double Beyond(int end, int d) => end switch
    {
        0 => d switch { 0 => -1, 1 => -_l2, 2 => 1, _ => 0 },
        1 => d switch { 1 => -1, 3 => 1, _ => 0 },
        2 => d switch { 4 => -1, 5 => -_l3, 6 => 1, _ => 0 },
        _ => d switch { 5 => -1, 7 => 1, _ => 0 },
    };

    /// <summary>The slopes without the shear's part that each end force gives from a place on: in the 1-2 plane (4) and in the 1-3 plane (4).</summary>
    private void Curve(double t, Span<double> c)
    {
        double a = (_from2 + t * _l2) / _l, b = (_from3 + t * _l3) / _l;
        double i33 = _e * _s.Value(a, x => x.I33, 33), i22 = _e * _s.Value(b, x => x.I22, 22), i23 = _e * _s.I.I23, det = i33 * i22 - i23 * i23;
        double one = _l2 * (1 - t), two = _l3 * (1 - t);
        c[0] = one * i22 / det; c[1] = i22 / det; c[2] = -two * i23 / det; c[3] = -i23 / det;
        c[4] = -one * i23 / det; c[5] = -i23 / det; c[6] = two * i33 / det; c[7] = i33 / det;
    }

    /// <summary>From a part's start to a share of it: the turns and movements there.</summary>
    private void On(int part, double share, ReadOnlySpan<double> turn, ReadOnlySpan<double> move, Span<double> turned, Span<double> moved)
    {
        Span<double> c = stackalloc double[8];
        turn.CopyTo(turned); move.CopyTo(moved);
        var wide = _at[part + 1] - _at[part];
        for (var q = 0; q < 6; q++)
        {
            double at = (At[q] + 1) / 2 * share, t = _at[part] + at * wide, w = W[q] / 2 * share * wide, rest = (share - at) * wide;
            Curve(t, c);
            for (var b = 0; b < 8; b++)
            {
                var l = b < 4 ? _l2 : _l3;
                turned[b] += w * l * c[b];
                moved[b] += w * l * rest * l * c[b];
            }
            moved[0] += w * _l2 / (_g * _s.Value((_from2 + t * _l2) / _l, x => x.As2));
            moved[6] += w * _l3 / (_g * _s.Value((_from3 + t * _l3) / _l, x => x.As3));
        }
        for (var b = 0; b < 8; b++) moved[b] += turn[b] * (b < 4 ? _l2 : _l3) * share * wide;
    }

    /// <summary>
    /// What each of the eight movements (deflection and slope of each end, in the 1-2 and then the 1-3 plane) gives at a share of the flexible length: the movement
    /// in the 1-2 plane (8) and its slope (8), then those in the 1-3 plane. With <paramref name="turns"/> the slopes are the section's turns, without what shear adds.
    /// </summary>
    public void Shapes(double t, Span<double> h, bool turns = false)
    {
        var (part, into) = Part(t);
        Span<double> turned = stackalloc double[8], moved = stackalloc double[8];
        On(part, into, _turn.AsSpan(8 * part, 8), _move.AsSpan(8 * part, 8), turned, moved);
        h.Clear();
        h[0] = 1; h[1] = t * _l2; h[9] = 1; h[20] = 1; h[21] = t * _l3; h[29] = 1;
        double s2 = turns ? 0 : 1 / (_g * _s.Value((_from2 + t * _l2) / _l, x => x.As2)), s3 = turns ? 0 : 1 / (_g * _s.Value((_from3 + t * _l3) / _l, x => x.As3));
        for (var d = 0; d < 8; d++)
        {
            for (var b = 0; b < 4; b++)
            {
                var f = _force[8 * b + d];
                h[d] += moved[b] * f; h[8 + d] += turned[b] * f; h[16 + d] += moved[4 + b] * f; h[24 + d] += turned[4 + b] * f;
            }
            h[8 + d] += s2 * _force[d]; h[24 + d] += s3 * _force[16 + d];
        }
    }

    /// <summary>The part a share of the length lies in, and how much of it lies before it.</summary>
    private (int, double) Part(double t)
    {
        var k = Array.BinarySearch(_at, t);
        k = Math.Clamp(k < 0 ? ~k - 1 : k, 0, _parts - 1);
        return (k, (t - _at[k]) / (_at[k + 1] - _at[k]));
    }

    /// <summary>The share of a force along it (or of a moment about it) at a place that end J takes with both ends held.</summary>
    public double Share(double x, bool twist)
    {
        var sum = twist ? _twist : _axial;
        var (part, share) = Part(x);
        double here = sum[part], wide = _at[part + 1] - _at[part];
        for (var q = 0; q < 6; q++)
        {
            var t = _at[part] + (At[q] + 1) / 2 * share * wide;
            here += W[q] / 2 * share * wide * _l / (twist ? _g * _s.Value(t, x => x.J) : _e * _s.Value(t, x => x.A));
        }
        return here / sum[^1];
    }

    public void Forces(double n, ReadOnlySpan<double> v, Span<double> f)
    {
        for (var i = 0; i < 8; i++) { var sum = 0.0; for (var k = 0; k < 8; k++) sum += (Stiff[8 * i + k] + n * Pull[8 * i + k]) * v[k]; f[i] = sum; }
    }
}
