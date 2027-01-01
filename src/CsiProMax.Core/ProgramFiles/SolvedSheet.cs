namespace CsiProMax.ProgramFiles;

/// <summary>
/// A shell's material that is not the same all ways, orthotropic or anisotropic: its stiffness in the plane (stress across it is nothing), its two shear stiffnesses across
/// and what a degree stretches it, along axes turned from the material's own. Ahmed 2027-01-01: "everything ETABS does we do".
/// </summary>
internal sealed record SolvedSheet(double C11, double C12, double C22, double C13, double C23, double C33, double G13, double G23, double Alpha1, double Alpha2, double AlphaS)
{
    /// <summary>Three forces of three strains, with the shell's modifiers from <paramref name="from"/> on, as <see cref="SolvedShells.Stiff"/>.</summary>
    public void Stiff(double c, double[] mods, int from, double a, double b, double s, Span<double> o)
    {
        double m1 = mods[from], m2 = mods[from + 1], m3 = mods[from + 2], m12 = Math.Sqrt(m1 * m2) * C12, m13 = Math.Sqrt(m1 * m3) * C13, m23 = Math.Sqrt(m2 * m3) * C23;
        o[0] = c * (m1 * C11 * a + m12 * b + m13 * s); o[1] = c * (m12 * a + m2 * C22 * b + m23 * s); o[2] = c * (m13 * a + m23 * b + m3 * C33 * s);
    }

    /// <summary>From the six by six of what each stress (11, 22, 33, 12, 13, 23) strains it by and what a degree does, turned by an angle in degrees from the shell's axis 1.</summary>
    public static SolvedSheet? Of(double[,] s, double[] alpha, double angle)
    {
        double a = s[0, 0], b = s[0, 1], c = s[1, 1], d = s[0, 3], e = s[1, 3], f = s[3, 3];
        var det = a * (c * f - e * e) - b * (b * f - e * d) + d * (b * e - c * d);
        double g = s[4, 4], h = s[4, 5], i = s[5, 5], flat = g * i - h * h;
        if (!(det > 0 && flat > 0)) return null;
        double c11 = (c * f - e * e) / det, c12 = (d * e - b * f) / det, c13 = (b * e - c * d) / det, c22 = (a * f - d * d) / det, c23 = (b * d - a * e) / det, c33 = (a * c - b * b) / det;
        double g13 = i / flat, g23 = g / flat;
        var made = new SolvedSheet(c11, c12, c22, c13, c23, c33, g13, g23, alpha[0], alpha[1], alpha[3]);
        return angle == 0 ? made : made.Turned(angle);
    }

    private SolvedSheet Turned(double angle)
    {
        var (n, m) = Math.SinCos(angle * Math.PI / 180);
        // strains along the material's axes from those along the shell's: the stiffness goes back by the same three by three turned over
        double[,] t = { { m * m, n * n, m * n }, { n * n, m * m, -m * n }, { -2 * m * n, 2 * m * n, m * m - n * n } }, c = { { C11, C12, C13 }, { C12, C22, C23 }, { C13, C23, C33 } }, o = new double[3, 3];
        for (var i = 0; i < 3; i++) for (var j = 0; j < 3; j++) for (var k = 0; k < 3; k++) for (var l = 0; l < 3; l++) o[i, j] += t[k, i] * c[k, l] * t[l, j];
        return new(o[0, 0], o[0, 1], o[1, 1], o[0, 2], o[1, 2], o[2, 2], m * m * G13 + n * n * G23, n * n * G13 + m * m * G23,
            m * m * Alpha1 + n * n * Alpha2 - m * n * AlphaS, n * n * Alpha1 + m * m * Alpha2 + m * n * AlphaS, 2 * m * n * (Alpha1 - Alpha2) + (m * m - n * n) * AlphaS);
    }
}
