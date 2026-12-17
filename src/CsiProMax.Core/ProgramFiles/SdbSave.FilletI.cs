namespace CsiProMax.ProgramFiles;

/// <summary>A steel I with a fillet radius as SAP2000 26.3 makes it (P22g, PropFrame.SetISection_1 on P01, 14 sections of
/// 0.4/0.2 with the radius 0.002 to 0.03, the web 0.006 to 0.02 and the flanges 0.01 to 0.025; pc-captures/sap-forms/P22,
/// 2026-12-17). SAP2000 draws each of the four fillets as chords: at least 3, and more as the arc grows (4 for r 0.02 and
/// 0.025, 5 for r 0.03: one chord per 0.01 of arc on this size, which is d/40 and b/20 too, so the rule is only taken where
/// those three agree). Area, I33, I22, S, Z and r follow that outline to 1e-14 on all 14; J is (2 b tf³ + (d - tf) tw³)/3
/// and Cw (d - tf)² tf b³/24, both as SAP2000's to the last digits. Its shear areas with a fillet are SAP2000's own
/// numerical values (As2 goes down then up as the radius grows): no rule of them is learnt (I t / Q was 10 to 42% off, the
/// shear-flow integral 0.01 to 4%), so a fillet I is still refused by name (Ahmed 2026-12-14: every gap refused until
/// exact; ETABS's fillet is refused the same way, EdbEdits.SteelFillet.cs).</summary>
public static partial class SdbSave
{
    /// <summary>Why a SAP2000 I with a fillet radius is not written: the refusal's own words (the tests).</summary>
    public const string SapFilletRefusal = "a fillet radius: SAP2000's shear areas with a fillet are not learnt (its area, inertia, moduli, J and Cw are, P22g)";

    /// <summary>The chords SAP2000 draws one fillet with, or null where the learnt rule (one per 0.01 of arc on 0.4/0.2,
    /// at least 3) does not say: d/40, b/20 and 0.01 must give the same count.</summary>
    public static int? SapFilletChords(double d, double b, double r)
    {
        var arc = Math.PI * r / 2;
        int Count(double step) => Math.Max(3, (int)Math.Ceiling(arc / step - 1e-9));
        var (a, c, e) = (Count(d / 40), Count(b / 20), Count(0.01));
        return a == c && c == e ? a : null;
    }

    /// <summary>A symmetric steel I with fillets as SAP2000 26.3 makes it, every value but the shear areas (P22g): Area, I33,
    /// I22, S33, S22, Z33, Z22, R33, R22, J and Cw. Null where the chord count is not known.</summary>
    public static Dictionary<string, double>? SapFilletIValues(double d, double b, double tf, double tw, double r)
    {
        if (SapFilletChords(d, b, r) is not { } n || d <= 2 * tf || b <= tw || r <= 0) return null;
        double h = d / 2, cx = tw / 2 + r, cy = h - tf - r;
        // One fillet (top right): the web face, down the web to the arc, the chords, along the flange's underside back.
        var pts = new List<(double X, double Y)> { (tw / 2, h - tf), (tw / 2, cy) };
        for (var k = 1; k < n; k++) { var t = Math.PI - Math.PI / 2 * k / n; pts.Add((cx + r * Math.Cos(t), cy + r * Math.Sin(t))); }
        pts.Add((cx, h - tf));
        double fa = 0, fsx = 0, fsy = 0, fix = 0, fiy = 0;
        for (var i = 0; i < pts.Count; i++)
        {
            var ((x0, y0), (x1, y1)) = (pts[i], pts[(i + 1) % pts.Count]);
            var cr = x0 * y1 - x1 * y0;
            fa += cr / 2; fsx += cr * (x0 + x1) / 6; fsy += cr * (y0 + y1) / 6;
            fix += cr * (y0 * y0 + y0 * y1 + y1 * y1) / 12; fiy += cr * (x0 * x0 + x0 * x1 + x1 * x1) / 12;
        }
        var s = Math.Sign(fa);
        (fa, fsx, fsy, fix, fiy) = (s * fa, s * fsx, s * fsy, s * fix, s * fiy);
        double hw = d - 2 * tf, area = 2 * b * tf + hw * tw + 4 * fa;
        double i33 = 2 * (b * tf * tf * tf / 12 + b * tf * (h - tf / 2) * (h - tf / 2)) + tw * hw * hw * hw / 12 + 4 * fix;
        double i22 = 2 * tf * b * b * b / 12 + hw * tw * tw * tw / 12 + 4 * fiy;
        double z33 = 2 * (b * tf * (h - tf / 2) + tw * (h - tf) * (h - tf) / 2 + 2 * fsy);
        double z22 = 2 * (2 * tf * (b / 2) * (b / 4) + hw * (tw / 2) * (tw / 4) + 2 * fsx);
        var f = new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["Area"] = area, ["I33"] = i33, ["I22"] = i22, ["S33Top"] = i33 / h, ["S33Bot"] = i33 / h, ["S22Left"] = i22 / (b / 2), ["S22Right"] = i22 / (b / 2),
            ["Z33"] = z33, ["Z22"] = z22, ["R33"] = Math.Sqrt(i33 / area), ["R22"] = Math.Sqrt(i22 / area),
            ["J"] = (2 * b * tf * tf * tf + (d - tf) * tw * tw * tw) / 3, ["Cw"] = (d - tf) * (d - tf) * tf * b * b * b / 24,
        };
        return f;
    }
}
