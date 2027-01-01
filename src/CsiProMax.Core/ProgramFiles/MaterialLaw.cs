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

    private MaterialLaw(double[] c, double[] grows) { _c = c; Grows = grows; }

    /// <summary>The law of twelve numbers (<see cref="SolvedMembers.Material.Three"/>) turned by the angles in degrees about axis 3, then 2, then 1; null where there are none.</summary>
    public static MaterialLaw? Of(double[]? t, double about3, double about2, double about1)
    {
        if (t is null || !(t[0] > 0 && t[1] > 0 && t[2] > 0 && t[6] > 0 && t[7] > 0 && t[8] > 0)) return null;
        double a = 1 / t[0], b = 1 / t[1], c = 1 / t[2], f = -t[3] / t[0], g = -t[4] / t[0], h = -t[5] / t[1];
        var det = a * (b * c - h * h) - f * (f * c - h * g) + g * (f * h - b * g);
        if (!(det > 0)) return null;
        var k = new double[36];
        k[0] = (b * c - h * h) / det; k[7] = (a * c - g * g) / det; k[14] = (a * b - f * f) / det;
        k[1] = k[6] = (g * h - f * c) / det; k[2] = k[12] = (f * h - b * g) / det; k[8] = k[13] = (f * g - a * h) / det;
        k[21] = t[6]; k[28] = t[7]; k[35] = t[8];
        var law = new MaterialLaw(k, [t[9], t[10], t[11], 0, 0, 0]);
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
        return new(c, grows);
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
        // (the plane's material is turned only about its third axis, so nothing of these goes into the shears out of it)
        var c = held ? -warm * Grows[2] : -(_c[12] * a + _c[13] * b + _c[15] * g) / _c[14];
        double One(int i) => _c[6 * i] * a + _c[6 * i + 1] * b + _c[6 * i + 2] * c + _c[6 * i + 3] * g;
        (s[0], s[1], s[2], s[3]) = (One(0), One(1), held ? One(2) : 0, One(3));
    }

    /// <summary>What a degree makes a plane grow in itself, as a tensor: one that cannot grow out of its plane grows by that much more in it.</summary>
    public void FlatGrowth(bool held, Span<double> grown)
    {
        double a = Grows[0], b = Grows[1], g = Grows[3];
        if (held)
        {
            // the strain in the plane that leaves no stress in it while the third one is held
            double x = _c[2] * Grows[2], y = _c[8] * Grows[2], z = _c[20] * Grows[2];
            Span<double> m = [_c[0], _c[1], _c[3], x, _c[6], _c[7], _c[9], y, _c[18], _c[19], _c[21], z];
            Span<double> more = stackalloc double[3];
            SolvedSolids.Solve(m, more);
            a += more[0]; b += more[1]; g += more[2];
        }
        (grown[0], grown[1], grown[2], grown[3]) = (a, g / 2, g / 2, b);
    }
}
