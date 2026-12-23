namespace CsiProMax.ProgramFiles;

/// <summary>A trapezoid's torsion constant and shear areas as close to SAP2000 26.3's as is known. Both shear areas over the area
/// depend on the two widths alone, on all 40 trapezoids of its API (pc-captures/tonight/sap-sweep2.csv, 2026-12-15), so they are read
/// off those 40: within 0.01% between them, and nothing is known past them. The torsion constant is EdbEdits.TrapezoidTorsion: SAP2000's to the last digits
/// where its mesh cuts no corner off (13 of the 40), within 0.7% on the others. Ahmed 2026-12-23: write it, and name what is not proven.</summary>
public static partial class SdbSave
{
    // (top - bottom) / (top + bottom), and As2 over 5/24 d (3 top + bottom).
    static readonly (double X, double Y)[] TrapezoidAs2 =
    [
        (-0.75234635, 0.9999702447), (-0.56062581, 0.999889082), (-0.52051749, 0.9998759983), (-0.48872314, 0.9998680493), (-0.4829045, 0.9998668582), (-0.46926059, 0.9998644069), (-0.45033626,
        0.9998618325), (-0.4490211, 0.9998616904), (-0.43008715, 0.9998601897), (-0.4283962, 0.999860106), (-0.42583447, 0.9998599951), (-0.4, 0.9998599637), (-0.33333333, 0.9998691641),
        (-0.29673891, 0.9998797462), (-0.25, 0.999898291), (-0.24729825, 0.9998995131), (-0.19106999, 0.9999277005), (-0.14391439, 0.9999534433), (-0.14285714, 0.9999540183), (-0.12827198,
        0.9999618641), (-0.095199443, 0.9999785714), (-0.025807403, 1.000002608), (-0.0026688754, 1.000004931), (-9.2518585e-17, 1.000004948), (0.011722521, 1.000004335), (0.093896283,
        0.9999585511), (0.11692095, 0.9999283326), (0.12969421, 0.9999073257), (0.13779407, 0.9998922847), (0.15127256, 0.9998640807), (0.17917055, 0.9997917756), (0.2, 0.9997239622), (0.22501008,
        0.9996245898), (0.23636565, 0.999572293), (0.24323654, 0.999538298), (0.28809404, 0.999267571), (0.3254184, 0.9989669641)
    ];

    // The narrower width over the wider one, and As3 over the area.
    static readonly (double X, double Y)[] TrapezoidAs3 =
    [
        (0.14132688, 0.7522135932), (0.28153718, 0.8140889248), (0.31534166, 0.8261074373), (0.33636364, 0.8327337871), (0.34343314, 0.8348069453), (0.34870452, 0.8363007533), (0.35506003,
        0.8380420684), (0.36122891, 0.8396693147), (0.37899055, 0.8440050221), (0.38024215, 0.8442908777), (0.39734974, 0.8479380587), (0.39851616, 0.8481691056), (0.40017175, 0.8484931944),
        (0.40268736, 0.8489769975), (0.42857143, 0.853355352), (0.5, 0.8601059903), (0.50895748, 0.8604535225), (0.54233052, 0.8609133027), (0.55268167, 0.8608124618), (0.6, 0.8591436189),
        (0.60346574, 0.8589548219), (0.60870433, 0.8586548664), (0.61764442, 0.8581047189), (0.63263962, 0.8570841987), (0.66666667, 0.854408009), (0.67916245, 0.8533327145), (0.69610749,
        0.8518226414), (0.73720808, 0.8480436512), (0.74838258, 0.8470166806), (0.75, 0.8468687831), (0.75778733, 0.8461602629), (0.7703906, 0.8450293158), (0.77262224, 0.8448315064), (0.79063701,
        0.843267929), (0.8261514, 0.8404086451), (0.8283269, 0.8402450765), (0.94968373, 0.8339835546), (0.97682661, 0.8334805866), (0.99467646, 0.8333466969), (1, 0.8333374564)
    ];

    /// <summary>The value at x by the cubic through the four points of the table around it. Points nearly on each other are taken
    /// once. A point left out of the table is found again within 0.0001% for As2 and 0.005% for As3 (a straight line: 0.3%).</summary>
    static double At((double X, double Y)[] table, double x)
    {
        var t = table.Where((p, i) => i == table.Length - 1 || i == 0 || p.X - table[i - 1].X >= 0.004 && table[^1].X - p.X >= 0.004).ToArray();
        var from = Math.Clamp(t.Count(p => p.X < x) - 2, 0, t.Length - 4);
        double sum = 0;
        for (var i = from; i < from + 4; i++)
        {
            var part = t[i].Y;
            for (var j = from; j < from + 4; j++) if (j != i) part *= (x - t[j].X) / (t[i].X - t[j].X);
            sum += part;
        }
        return sum;
    }

    /// <summary>J, As2 and As3 of a trapezoid.</summary>
    public static (double J, double As2, double As3) SapTrapezoid(double depth, double top, double bottom)
    {
        // Past the table's ends the last value is kept (SapTrapezoidUnproven says so). As2 is never over the area: 1.4083 x 0.3498 / 0.1242 has it.
        double area = depth * (top + bottom) / 2, x2 = Math.Clamp((top - bottom) / (top + bottom), TrapezoidAs2[0].X, TrapezoidAs2[^1].X), x3 = Math.Max(Math.Min(top, bottom) / Math.Max(top, bottom), TrapezoidAs3[0].X);
        double as2 = 5.0 / 24 * depth * (3 * top + bottom) * At(TrapezoidAs2, x2);
        return (EdbEdits.TrapezoidTorsion(depth, top, bottom), Math.Min(area, as2), area * At(TrapezoidAs3, x3));
    }

    /// <summary>What of a trapezoid's values is not SAP2000's own to the last digits, in plain words.</summary>
    public static string SapTrapezoidUnproven(double depth, double top, double bottom)
    {
        EdbEdits.TrapezoidTorsion(depth, top, bottom, out var cut, out _);
        double ratio = Math.Min(top, bottom) / Math.Max(top, bottom), x = (top - bottom) / (top + bottom);
        // Between the table's end and where As2 reaches the area (0.4) nothing is known of As2; under 0.1413 nothing of As3.
        var shear = ratio < TrapezoidAs3[0].X || x < TrapezoidAs2[0].X || x > TrapezoidAs2[^1].X && x < 0.41 ? "its shear areas, for widths this far apart not seen from SAP2000" : "its shear areas, within about 0.01% of SAP2000's";
        return cut == 0 ? shear : "its torsion constant, within about 0.7% of SAP2000's, and " + shear;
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
