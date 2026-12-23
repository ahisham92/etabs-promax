namespace CsiProMax.ProgramFiles;

/// <summary>A steel I with a fillet radius as SAP2000 26.3 makes it (P22g, PropFrame.SetISection_1 on P01, 14 sections of
/// 0.4/0.2 with the radius 0.002 to 0.03, the web 0.006 to 0.02 and the flanges 0.01 to 0.025; pc-captures/sap-forms/P22,
/// 2026-12-17). SAP2000 draws each of the four fillets as chords: at least 3, and more as the arc grows (4 for r 0.02 and
/// 0.025, 5 for r 0.03: one chord per 0.01 of arc on this size, which is d/40 and b/20 too, so the rule is only taken where
/// those three agree). Area, I33, I22, S, Z and r follow that outline to 1e-14 on all 14; J is (2 b tf³ + (d - tf) tw³)/3
/// and Cw (d - tf)² tf b³/24, both as SAP2000's to the last digits. Its shear areas with a fillet are SAP2000's own
/// numerical values (As2 goes down then up as the radius grows): no exact rule of them is learnt. The writer takes the
/// shear-flow integral over the same outline (<see cref="SapFilletShearAreas"/>), the closest rule found: As2 0.01 to 2.6%
/// and As3 0.9 to 4.1% under or over SAP2000's on P22g. Ahmed 2026-12-17: write it with the gap named, as he took ETABS's
/// fillet I on 2026-12-06. A size whose chord count is not learnt is still refused by name.</summary>
public static partial class SdbSave
{
    /// <summary>Why a SAP2000 I with a fillet radius is not written: the refusal's own words (the tests).</summary>
    public const string SapFilletRefusal = "a fillet radius on a size whose fillet chords SAP2000 draws are not learnt (P22g learnt 0.4 x 0.2)";

    /// <summary>The chords SAP2000 draws one fillet with, or null where the learnt rule (one per 0.01 of arc on 0.4/0.2,
    /// at least 3) does not say: d/40, b/20 and 0.01 must give the same count.</summary>
    public static int? SapFilletChords(double d, double b, double r)
    {
        // One chord per 0.01 of arc whatever the depth and the width, three at least (DA, 2026-12-23: the areas of 12 I sections
        // 0.16 to 0.66 deep and 0.17 to 0.33 wide with radii 0.007 to 0.029 are those of 3, 4 and 5 chords by this rule alone).
        var arc = Math.PI * r / 2;
        return d > 0 && b > 0 ? Math.Max(3, (int)Math.Ceiling(arc / 0.01 - 1e-9)) : null;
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

    /// <summary>The shear areas of a symmetric fillet I by the shear-flow integral, A2 = I33² / ∫ Q(y)² / t(y) dy over
    /// horizontal cuts and A3 = I22² / ∫ Q(x)² / t(x) dx over vertical ones, on SAP2000's chorded outline. SAP2000's own
    /// are its numerical values: this is within 2.6% (As2) and 4.1% (As3) of them on P22g's 14 sections (the gap Ahmed
    /// took, 2026-12-17). Null where the chord count is not known.</summary>
    public static (double As2, double As3)? SapFilletShearAreas(double d, double b, double tf, double tw, double r)
    {
        if (SapFilletChords(d, b, r) is not { } n || d <= 2 * tf || b <= tw || r <= 0) return null;
        double h = d / 2, cx = tw / 2 + r, cy = h - tf - r;
        double[] px = new double[n + 1], py = new double[n + 1];
        for (var k = 0; k <= n; k++) { var t = Math.PI - Math.PI / 2 * k / n; px[k] = cx + r * Math.Cos(t); py[k] = cy + r * Math.Sin(t); }
        // The fillet's width beside the web at a height y, and its height below the flange at a distance x from the middle.
        double FilletX(double y)
        {
            for (var i = 0; i < n; i++) if (y >= py[i] && y <= py[i + 1]) return (py[i + 1] > py[i] ? px[i] + (px[i + 1] - px[i]) * (y - py[i]) / (py[i + 1] - py[i]) : px[i]) - tw / 2;
            return 0;
        }
        double FilletY(double x)
        {
            for (var i = 0; i < n; i++) if (x >= px[i] && x <= px[i + 1]) return h - tf - (px[i + 1] > px[i] ? py[i] + (py[i + 1] - py[i]) * (x - px[i]) / (px[i + 1] - px[i]) : py[i]);
            return 0;
        }
        double Width(double y) { y = Math.Abs(y); return y > h - tf ? b : y < cy ? tw : tw + 2 * FilletX(y); }
        double Depth(double x) { x = Math.Abs(x); return x < tw / 2 ? d : x < cx ? 2 * tf + 2 * FilletY(x) : 2 * tf; }
        static double Shear(double length, Func<double, double> t, int steps)
        {
            var step = length / steps;
            double i2 = 0, q = 0, sum = 0;
            for (var k = 0; k < steps; k++) { var u = -length / 2 + (k + 0.5) * step; i2 += t(u) * u * u * step; }
            for (var k = 0; k < steps; k++)
            {
                var u = -length / 2 + (k + 0.5) * step; var w = t(u);
                q += w * u * step / 2; sum += q * q / w * step; q += w * u * step / 2;
            }
            return i2 * i2 / sum;
        }
        return (Shear(d, Width, 40000), Shear(b, Depth, 40000));
    }
}
