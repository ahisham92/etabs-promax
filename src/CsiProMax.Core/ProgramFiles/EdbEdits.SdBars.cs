namespace CsiProMax.ProgramFiles;

/// <summary>
/// The rebar shape (section designer shape type 32, "RECT REBAR") ETABS 23.2 makes of a concrete rectangle's column bars
/// when it copies or converts the section to a section designer section, as Ahmed's PC saved it (pc-captures/tonight
/// SD2, 2026-12-14: BM300x500 copied to FSec1, CPM-COL 600 x 400 with 4 bars along 3 and 3 along 2, bar 20, ties 10,
/// cover 40, converted in place; E2 converted BM300x600). The rules here are read from those saves:
/// - the shape's size is D - 2 cover - 2 tie by B - 2 cover - 2 tie (SD2: 500 x 300 gives 400 x 200, 600 x 400 gives 500 x 300);
/// - the four sides (field 10) hold n2 - 2, n3 - 2, n2 - 2, n3 - 2 bars between the corners, the edge spacings (field 8)
///   are (D' - db) / (n2 - 1) and (B' - db) / (n3 - 1) by turns (SD2 CPM-COL 240 and 93.333), and the count is
///   2 n2 + 2 n3 - 4 (SD2 10 and 12);
/// - the main bar's area is kept in single precision (314.20001220703125 for 314.2), the tie's in double (78.5);
/// - the section's fibre hinge holds the bars' yield force n As fy (field 5) and the squash load
///   -(0.85 f'c (A - n As) + n As fy) (field 6) and half of it (field 11). The yield force summed bar by bar is SD2's to
///   the last digit (1559759.7693962755, 1299799.8078302296; n As fy is a binary digit off). The squash load is FSec1's to
///   the last digit but CPM-COL's 4 binary digits off (-6852266.923231389 against ...393): ETABS sums its concrete
///   fibres in an order two saves do not show, so field 6 is the one value the writer cannot put in exactly yet.
/// The record writer for the shape itself is not written yet (EdbEdits.SdConcrete.cs still refuses a section with column
/// bars by name): these are the values it will put in.
/// </summary>
public static class SdRectBars
{
    /// <summary>The shape's size, side counts, edge spacings and bar count for a D x B rectangle with
    /// <paramref name="along3"/> bars along the 3 axis and <paramref name="along2"/> along the 2 axis.</summary>
    public static (double Depth, double Width, int[] Sides, double[] Spacings, int Count) Layout(double d, double b, double cover, double tie, double bar, int along3, int along2)
    {
        if (along3 < 2 || along2 < 2) throw new ArgumentOutOfRangeException(nameof(along3), "A rectangle's column bars are at least 2 along each side.");
        // SD2 CPM-COL: "4 along 3, 3 along 2" gives 1 bar between the corners on the D' faces (spacing 240) and 2 on the B'
        // faces (93.333): the faces along the 2 axis carry the 2-axis count.
        double depth = d - 2 * cover - 2 * tie, width = b - 2 * cover - 2 * tie;
        int n2 = along2, n3 = along3;
        var sides = new[] { n2 - 2, n3 - 2, n2 - 2, n3 - 2 };
        double s2 = (depth - bar) / (n2 - 1), s3 = (width - bar) / (n3 - 1);
        return (depth, width, sides, [s2, s3, s2, s3], 2 * n2 + 2 * n3 - 4);
    }

    /// <summary>A bar's area as the rebar shape keeps it: in single precision.</summary>
    public static double MainBarArea(double area) => (float)area;

    /// <summary>The fibre hinge's yield force of the bars and squash load (fields 5 and 6; field 11 is half of 6).</summary>
    public static (double Yield, double Squash) Hinge(double area, double fc, double fy, double barArea, int count)
    {
        var bar = MainBarArea(barArea);
        double steel = 0, yield = 0;
        // Bar by bar, as ETABS sums them: the yield force to the last digit in both SD2 sections.
        for (var i = 0; i < count; i++) { steel += bar; yield += bar * fy; }
        return (yield, -0.85 * fc * (area - steel) - yield);
    }
}
