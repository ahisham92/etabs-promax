namespace CsiProMax.ProgramFiles;

/// <summary>
/// A shell's material that is not the same all ways, orthotropic or anisotropic: its stiffness in the plane (stress across it is nothing), its two shear stiffnesses across
/// and what a degree stretches it, along axes turned from the material's own. Ahmed 2027-01-01: "everything ETABS does we do".
/// </summary>
internal sealed record SolvedSheet(double C11, double C12, double C22, double C13, double C23, double C33, double G13, double G23, double Both, double Alpha1, double Alpha2, double AlphaS)
{
    /// <summary>What ties the stresses in the plane (11, 22, 12) to the two shears across (13, 23), three rows of two: an anisotropic material's alone. A layered shell has them in it, a plain plate none (WLA, WA2 and WA23 of RS23, SAP2000 26.3, to the last digit, 2027-01-01).</summary>
    public double[]? Ties { get; init; }
    /// <summary>What a degree shears it by across, 13 and 23: counted by the pull of a P-delta case alone (<see cref="SolvedLayers.Forces"/>).</summary>
    public (double One, double Two) Slant { get; init; }

    /// <summary>Three forces of three strains, with the shell's modifiers from <paramref name="from"/> on, as <see cref="SolvedShells.Stiff"/>.</summary>
    public void Stiff(double c, double[] mods, int from, double a, double b, double s, Span<double> o)
    {
        double m1 = mods[from], m2 = mods[from + 1], m3 = mods[from + 2], m12 = Math.Sqrt(m1 * m2) * C12, m13 = Math.Sqrt(m1 * m3) * C13, m23 = Math.Sqrt(m2 * m3) * C23;
        o[0] = c * (m1 * C11 * a + m12 * b + m13 * s); o[1] = c * (m12 * a + m2 * C22 * b + m23 * s); o[2] = c * (m13 * a + m23 * b + m3 * C33 * s);
    }

    /// <summary>The three strains that make three forces: <see cref="Stiff"/> the other way about.</summary>
    public (double, double, double) Strained(double size, double[] mods, int from, double a, double b, double s)
    {
        Span<double> d = stackalloc double[9];
        for (var i = 0; i < 3; i++) Stiff(size, mods, from, i == 0 ? 1 : 0, i == 1 ? 1 : 0, i == 2 ? 1 : 0, d.Slice(3 * i, 3));
        double k11 = d[4] * d[8] - d[5] * d[5], k12 = d[2] * d[5] - d[1] * d[8], k13 = d[1] * d[5] - d[2] * d[4], k22 = d[0] * d[8] - d[2] * d[2], k23 = d[1] * d[2] - d[0] * d[5], k33 = d[0] * d[4] - d[1] * d[1];
        var det = d[0] * k11 + d[1] * k12 + d[2] * k13;
        return ((k11 * a + k12 * b + k13 * s) / det, (k12 * a + k22 * b + k23 * s) / det, (k13 * a + k23 * b + k33 * s) / det);
    }

    /// <summary>
    /// From the six by six of what each stress (11, 22, 33, 12, 13, 23) strains it by and what a degree does, turned by an angle in degrees from the shell's axis 1. The stress across
    /// the shell is taken as nothing for the two stretches alone: the shear in the plane keeps what the material has in all three directions, which shows once it is turned
    /// (WOA of RS22, SAP2000 26.3, to the last digit, 2027-01-01).
    /// </summary>
    public static SolvedSheet? Of(double[,] strain, double[] alpha, double angle)
    {
        if (Inverse(strain) is not { } d) return null;
        var (n, m) = Math.SinCos(angle * Math.PI / 180);
        // the material's strains from the shell's
        var t = new double[6, 6];
        t[0, 0] = t[1, 1] = m * m; t[0, 1] = t[1, 0] = n * n; t[0, 3] = m * n; t[1, 3] = -m * n; t[3, 0] = -2 * m * n; t[3, 1] = 2 * m * n; t[3, 3] = m * m - n * n;
        t[2, 2] = 1; t[4, 4] = t[5, 5] = m; t[4, 5] = n; t[5, 4] = -n;
        var c = new double[6, 6];
        for (var i = 0; i < 6; i++)
            for (var k = 0; k < 6; k++)
                for (var l = 0; l < 6; l++)
                    for (var j = 0; j < 6; j++) c[i, j] += t[k, i] * d[k, l] * t[l, j];
        double Flat(int i, int j) => c[i, j] - c[i, 2] * c[2, j] / c[2, 2];
        double c11 = Flat(0, 0), c12 = Flat(0, 1), c22 = Flat(1, 1), c13 = c[0, 3], c23 = c[1, 3], c33 = c[3, 3];
        // the stretch of a degree along the shell's axes
        double One(int i) => (i == 0 ? m * m : n * n) * alpha[0] + (i == 0 ? n * n : m * m) * alpha[1] - (i == 0 ? m * n : -m * n) * alpha[3];
        return new(c11, c12, c22, c13, c23, c33, c[4, 4], c[5, 5], c[4, 5], One(0), One(1), 2 * m * n * (alpha[0] - alpha[1]) + (m * m - n * n) * alpha[3])
        {
            Ties = new[] { c[0, 4], c[0, 5], c[1, 4], c[1, 5], c[3, 4], c[3, 5] } is var ties && ties.Any(x => Math.Abs(x) > 1e-12 * c11) ? ties : null,
            Slant = (m * alpha[4] - n * alpha[5], n * alpha[4] + m * alpha[5]),
        };
    }

    private static double[,]? Inverse(double[,] of)
    {
        var n = of.GetLength(0); var a = (double[,])of.Clone(); var o = new double[n, n];
        for (var i = 0; i < n; i++) o[i, i] = 1;
        for (var i = 0; i < n; i++)
        {
            if (!(a[i, i] > 0)) return null; // a stiffness that holds has none that is not
            var by = a[i, i];
            for (var j = 0; j < n; j++) { a[i, j] /= by; o[i, j] /= by; }
            for (var r = 0; r < n; r++)
            {
                if (r == i || a[r, i] == 0) continue;
                by = a[r, i];
                for (var j = 0; j < n; j++) { a[r, j] -= by * a[i, j]; o[r, j] -= by * o[i, j]; }
            }
        }
        return o;
    }
}
