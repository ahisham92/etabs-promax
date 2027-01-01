namespace CsiProMax.ProgramFiles;

/// <summary>
/// What a material unlike along its three axes makes of a strain (11, 22, 33, 12, 13, 23; shears whole), along the axes of the solid or the plane it is in, however it
/// lies there. Learnt from SAP2000 26.3's own run (RS24; Ahmed 2027-01-01: nothing of the results is left to the program that can be worked out).
/// </summary>
public sealed class MaterialLaw
{
    private static readonly (int I, int J)[] Ways = [(0, 0), (1, 1), (2, 2), (0, 1), (0, 2), (1, 2)];

    /// <summary>The stresses (a row each) that each strain makes.</summary>
    private readonly double[] _c;

    /// <summary>What a degree makes it grow, as a strain.</summary>
    public double[] Grows { get; }

    /// <summary>
    /// What a plane that cannot grow out of itself grows in itself (11, 22, 12) for each part it would have grown out of it. SAP2000 takes it along the material's own axes and does
    /// not turn it with them, so a turned one is warmed by a little other than the material says (RS24's PC, 26.3: its stresses to the last digit, 2027-01-01).
    /// </summary>
    private readonly double[] _more;

    private MaterialLaw(double[] c, double[] grows, double[] more) { _c = c; Grows = grows; _more = more; }

    /// <summary>The law of a material (<see cref="SolvedMembers.Material.Ways"/>) turned by the angles in degrees about axis 3, then 2, then 1; null where there is none.</summary>
    internal static MaterialLaw? Of((double[,] Strain, double[] Warmth)? ways, double about3, double about2, double about1)
    {
        if (ways is not { } way) return null;
        var k = new double[36];
        Span<double> row = stackalloc double[42], one = stackalloc double[6];
        for (var c = 0; c < 6; c++)
        {
            for (var i = 0; i < 6; i++) { for (var j = 0; j < 6; j++) row[7 * i + j] = way.Strain[i, j]; row[7 * i + 6] = i == c ? 1 : 0; }
            one.Clear();
            SolvedSolids.Solve(row, one);
            for (var i = 0; i < 6; i++) k[6 * i + c] = one[i];
        }
        if (k.Any(x => !double.IsFinite(x)) || Enumerable.Range(0, 6).Any(i => !(k[7 * i] > 0))) return null;
        var law = new MaterialLaw(k, [.. way.Warmth], [-way.Strain[0, 2] / way.Strain[2, 2], -way.Strain[1, 2] / way.Strain[2, 2], -way.Strain[3, 2] / way.Strain[2, 2]]);
        if (about3 == 0 && about2 == 0 && about1 == 0) return law;
        double[] own = [1, 0, 0, 0, 1, 0, 0, 0, 1];
        void Turn(int i, int j, double angle)
        {
            var (s, d) = Math.SinCos(angle * Math.PI / 180);
            for (var x = 0; x < 3; x++) (own[3 * i + x], own[3 * j + x]) = (d * own[3 * i + x] + s * own[3 * j + x], d * own[3 * j + x] - s * own[3 * i + x]);
        }
        Turn(0, 1, about3); Turn(2, 0, about2); Turn(1, 2, about1);
        return law.From(own);
    }

    /// <summary>The same law along other axes, in which its own axes are the rows of <paramref name="axes"/>.</summary>
    public MaterialLaw From(double[] axes)
    {
        // a strain along its own axes of each strain along the others; the stresses go back by the same numbers
        var t = new double[36];
        for (var i = 0; i < 6; i++)
            for (var j = 0; j < 6; j++)
            {
                var ((p, q), (r, s)) = (Ways[i], Ways[j]);
                var both = axes[3 * p + r] * axes[3 * q + s] + (r == s ? 0 : axes[3 * p + s] * axes[3 * q + r]);
                t[6 * i + j] = both * (i >= 3 ? 2 : 1) * (j >= 3 ? 0.5 : 1);
            }
        var c = new double[36];
        for (var i = 0; i < 6; i++) for (var j = 0; j < 6; j++) for (var p = 0; p < 6; p++) for (var q = 0; q < 6; q++) c[6 * i + j] += t[6 * p + i] * _c[6 * p + q] * t[6 * q + j];
        var grows = new double[6];
        for (var j = 0; j < 6; j++)
        {
            var (r, s) = Ways[j];
            for (var p = 0; p < 3; p++) for (var q = 0; q < 3; q++) grows[j] += (r == s ? 1 : 2) * axes[3 * p + r] * axes[3 * q + s] * Growth(p, q);
        }
        return new(c, grows, _more);
    }

    /// <summary>What a degree makes it grow, as a tensor.</summary>
    public double Growth(int i, int j) => i == j ? Grows[i] : Grows[2 + i + j] / 2;

    /// <summary>The stresses of a strain, less what <paramref name="warm"/> degrees make it grow.</summary>
    public void Stress(ReadOnlySpan<double> e, double warm, Span<double> s)
    {
        for (var i = 0; i < 6; i++)
        {
            var sum = 0.0;
            for (var j = 0; j < 6; j++) sum += _c[6 * i + j] * (e[j] - warm * Grows[j]);
            s[i] = sum;
        }
    }

    /// <summary>The stresses 11, 22, 33 and 12 of a plane's strains 11, 22 and 12: one that cannot move out of its plane (<paramref name="held"/>), or that nothing holds there.</summary>
    public void Flat(ReadOnlySpan<double> e, double warm, bool held, Span<double> s)
    {
        double a = e[0] - warm * Grows[0], b = e[1] - warm * Grows[1], g = e[2] - warm * Grows[3];
        if (held && warm != 0)
        {
            Span<double> ties = stackalloc double[3];
            Ties(ties);
            (a, b, g) = (a - warm * Grows[2] * (_more[0] - ties[0]), b - warm * Grows[2] * (_more[1] - ties[1]), g - warm * Grows[2] * (_more[2] - ties[2]));
        }
        // (the plane's material is turned only about its third axis, so nothing of these goes into the shears out of it)
        var c = held ? -warm * Grows[2] : -(_c[12] * a + _c[13] * b + _c[15] * g) / _c[14];
        double One(int i) => _c[6 * i] * a + _c[6 * i + 1] * b + _c[6 * i + 2] * c + _c[6 * i + 3] * g;
        (s[0], s[1], s[2], s[3]) = (One(0), One(1), held ? One(2) : 0, One(3));
    }

    /// <summary>The strain in the plane (11, 22, 12) that leaves no stress in it for each part of a third one that is held.</summary>
    private void Ties(Span<double> ties) =>
        SolvedSolids.Solve([_c[0], _c[1], _c[3], _c[2], _c[6], _c[7], _c[9], _c[8], _c[18], _c[19], _c[21], _c[20]], ties);

    /// <summary>What a degree pulls across a plane that cannot grow out of itself, when nothing is stressed in it.</summary>
    public double Across()
    {
        Span<double> ties = stackalloc double[3];
        Ties(ties);
        return Grows[2] * (_c[14] - _c[12] * ties[0] - _c[13] * ties[1] - _c[15] * ties[2]);
    }

    /// <summary>What a degree makes a plane grow in itself, as a tensor: one that cannot grow out of its plane grows by that much more in it.</summary>
    public void FlatGrowth(bool held, Span<double> grown)
    {
        var third = held ? Grows[2] : 0;
        double a = Grows[0] + third * _more[0], b = Grows[1] + third * _more[1], g = Grows[3] + third * _more[2];
        (grown[0], grown[1], grown[2], grown[3]) = (a, g / 2, g / 2, b);
    }
}
