namespace CsiProMax.ProgramFiles;

/// <summary>A trapezoid's torsion constant and shear areas as SAP2000 26.3 makes them. The shear areas are those of a Section Designer
/// shape (<see cref="SdShapes.ShearArea"/>), As2 with the top's width as the far end's and never over the area: SAP2000's own to the last
/// digits on all 217 trapezoids of SECVAL V07 and V07b (2026-12-31, found 2027-01-01; until then they were read off a table, within 0.01%). The
/// torsion constant is <see cref="SapTrapezoidTorsion"/>, SAP2000's own on the same 217 and on the 208 of SECVAL3's X5. Ahmed 2026-12-23:
/// write it, and name what is not proven.</summary>
public static partial class SdbSave
{
    /// <summary>J, As2 and As3 of a trapezoid.</summary>
    public static (double J, double As2, double As3) SapTrapezoid(double depth, double top, double bottom)
    {
        double area = depth * (top + bottom) / 2, half = Math.Max(top, bottom) / 2;
        (double X, double Y)[] outline = [(half - bottom / 2, 0), (half - top / 2, depth), (half + top / 2, depth), (half + bottom / 2, 0)];
        double as2 = SdShapes.ShearArea([(outline, 1)], false), as3 = SdShapes.ShearArea([([.. outline.Select(p => (p.Y, p.X))], 1)], false);
        return (SapTrapezoidTorsion(depth, top, bottom), Math.Min(area, as2), Math.Min(area, as3));
    }

    /// <summary>What of a trapezoid's values is not SAP2000's own to the last digits, in plain words; null when all are.</summary>
    public static string? SapTrapezoidUnproven(double depth, double top, double bottom)
    {
        double h = Math.Sqrt(depth * (top + bottom) / 800), slope = Math.Abs(top - bottom) / 2, columns = slope / h;
        // A whole number of elements: SAP2000's own rounding then decides whether there is one more.
        static bool Whole(double v) => v > 0.5 && Math.Abs(v - Math.Round(v)) < 1e-9;
        if (columns is > 0.0101 and < 0.0141) return "its torsion constant, within about 0.01% of SAP2000's";
        return columns >= 0.0141 && (Whole(columns) || Whole(Math.Min(top, bottom) / h) || Whole(depth / Math.Ceiling(columns) / h)) ? "its torsion constant, within about 0.04% of SAP2000's" : null;
    }

    /// <summary>A trapezoid's torsion constant as SAP2000 26.3 works it out (found 2027-01-01 from 425 trapezoids of its API: SECVAL V07 and
    /// V07b, SECVAL3 X5; 424 of them equal to 8 digits or better. The other, 0.5 deep, 0.7 over 0.3, has a slope of exactly 8 elements, and SAP2000's
    /// rounding makes 8 of one side and 9 of the other: with that it is equal too; turned over, 0.3 over 0.7, SAP2000 makes 8 of both). ETABS's method
    /// (EdbEdits.TrapezoidTorsion) with other lines: the width is cut at the four corners, each part into ceil(length / h), h = sqrt(A / 400);
    /// the depth is cut wherever one of these lines meets a sloped side, and each part again into ceil(length / h). So no element loses a
    /// corner, where ETABS cuts the depth evenly and splits the cells the side goes through. Two corners within about 0.012 h of each other
    /// are one, at their mean: such a trapezoid is meshed as the rectangle of its mean width.</summary>
    public static double SapTrapezoidTorsion(double depth, double top, double bottom)
    {
        double wide = Math.Max(top, bottom), narrow = Math.Min(top, bottom), h = Math.Sqrt(depth * (top + bottom) / 800), slope = (wide - narrow) / 2;
        if (slope < 0.012 * h) { wide = narrow = (top + bottom) / 2; slope = 0; }
        static int Parts(double length, double h) => Math.Max(1, (int)Math.Ceiling(length / h - 1e-9));
        static IEnumerable<double> Even(double from, double to, int n) => Enumerable.Range(1, n).Select(k => k == n ? to : from + (to - from) * k / n);
        int side = slope > 0 ? Parts(slope, h) : 0, middle = Parts(narrow, h), rows = Math.Max(1, side) * Parts(depth / Math.Max(1, side), h);
        double[] xs = [0, .. side > 0 ? Even(0, slope, side) : [], .. Even(slope, slope + narrow, middle), .. side > 0 ? Even(slope + narrow, wide, side) : []], ys = [0, .. Even(0, depth, rows)];
        (double X, double Y)[] outline = [(slope, 0), (slope + narrow, 0), (wide, depth), (0, depth)]; // the narrow side down: turned over it is the same section
        var planes = Enumerable.Range(0, 4).Select(k => (P: outline[k], Q: outline[(k + 1) % 4])).Select(s => (A: s.P.Y - s.Q.Y, C: s.Q.X - s.P.X, E: (s.Q.Y - s.P.Y) * s.P.X - (s.Q.X - s.P.X) * s.P.Y)).ToArray();
        return EdbEdits.ClippedGridTorsion(xs, ys, planes, h, wide / 2, depth * (narrow + 2 * wide) / (3 * (narrow + wide)));
    }

    /// <summary>A new trapezoid's row with the properties the record gets from its sizes, in place of those the row gives: the
    /// section form sends the Engine's own torsion constant and shear areas, and SAP2000 works them out from the sizes too
    /// (2026-12-23). Null for another shape, or sizes that make no section.</summary>
    static Dictionary<string, string>? WorkedOut(Dictionary<string, string> r)
    {
        if (S(r, "Shape") != "Trapezoidal" || !(Num(r, "t3") > 0 && Num(r, "t2") > 0 && Num(r, "t2b") > 0)) return null;
        var (d, top, bottom) = (Num(r, "t3"), Num(r, "t2"), Num(r, "t2b"));
        var p = CsiProMax.S2k.S2kWriter.Trapezoid(d, top, bottom);
        var (j, as2, as3) = SapTrapezoid(d, top, bottom);
        var own = new Dictionary<string, double>
        {
            ["Area"] = p.A, ["TorsConst"] = j, ["I33"] = p.I33, ["I22"] = p.I22, ["AS2"] = as2, ["AS3"] = as3, ["Z33"] = p.Z33, ["Z22"] = p.Z22, ["R33"] = Math.Sqrt(p.I33 / p.A), ["R22"] = Math.Sqrt(p.I22 / p.A),
            ["S33Top"] = p.S33Top, ["S33Bot"] = p.S33Bot, ["S22Left"] = p.S22Left, ["S22Right"] = p.S22Right, ["CGOffset2"] = (bottom * d * d / 2 + (top - bottom) * d / 2 * (2 * d / 3)) / p.A - d / 2,
        };
        var row = new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase);
        foreach (var (k, v) in own) if (row.ContainsKey(k)) row[k] = N(v);
        return row;
    }
}
