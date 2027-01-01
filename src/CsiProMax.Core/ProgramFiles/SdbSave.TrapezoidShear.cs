namespace CsiProMax.ProgramFiles;

/// <summary>A trapezoid's torsion constant and shear areas as SAP2000 26.3 makes them. The shear areas are those of a Section Designer
/// shape (<see cref="SdShapes.ShearArea"/>), As2 with the top's width as the far end's and never over the area: SAP2000's own to the last
/// digits on all 217 trapezoids of SECVAL V07 and V07b (2026-12-31, found 2027-01-01; until then they were read off a table, within 0.01%). The
/// torsion constant is EdbEdits.TrapezoidTorsion: SAP2000's to the last digits where its mesh cuts no corner off (13 of the 40 of its API,
/// pc-captures/tonight/sap-sweep2.csv), within 0.7% on the others. Ahmed 2026-12-23: write it, and name what is not proven.</summary>
public static partial class SdbSave
{
    /// <summary>J, As2 and As3 of a trapezoid.</summary>
    public static (double J, double As2, double As3) SapTrapezoid(double depth, double top, double bottom)
    {
        double area = depth * (top + bottom) / 2, half = Math.Max(top, bottom) / 2;
        (double X, double Y)[] outline = [(half - bottom / 2, 0), (half - top / 2, depth), (half + top / 2, depth), (half + bottom / 2, 0)];
        double as2 = SdShapes.ShearArea([(outline, 1)], false), as3 = SdShapes.ShearArea([([.. outline.Select(p => (p.Y, p.X))], 1)], false);
        return (EdbEdits.TrapezoidTorsion(depth, top, bottom), Math.Min(area, as2), Math.Min(area, as3));
    }

    /// <summary>What of a trapezoid's values is not SAP2000's own to the last digits, in plain words; null when all are.</summary>
    public static string? SapTrapezoidUnproven(double depth, double top, double bottom)
    {
        EdbEdits.TrapezoidTorsion(depth, top, bottom, out var cut, out _);
        return cut == 0 ? null : "its torsion constant, within about 0.7% of SAP2000's";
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
