namespace CsiProMax.ProgramFiles;

/// <summary>A steel I with a fillet radius as SAP2000 26.3 makes it. SAP2000 draws each of the four fillets as chords: one per
/// 0.01 of arc, at least 3 and at most 6 (P22g, PropFrame.SetISection_1 on P01, 14 sections, 2026-12-17; and its API's 40
/// sections of other sizes, 0.1 to 0.45 deep, pc-captures/tonight/sap-sweep2.csv, 2026-12-15; all in m). Area, I33, I22, S, Z and r
/// follow that outline to 1e-14; J is (2 b tf³ + (d - tf) tw³)/3 and Cw (d - tf)² tf b³/24. The shear areas are ETABS's own
/// outline rule (EdbEdits.OutlineShearArea) on the same outline: SAP2000's to the last digits on most of the 54 and within 0.07%
/// on the rest, but up to 1.2% on three of P22g whose fillets end on one of its 100 slice lines, which are named not proven
/// (<see cref="ShapeUnproven"/>; found 2026-12-23). SAP2000's save DA of 2026-12-23 (pc-captures/tonight/results/SAPSAVES26) has 12
/// more, all within 0.03%, and one with flanges of two sizes, DA-FU: its values follow the same outline, J and Cw the plain I's
/// rule, and its shear areas are 0.31% and 0.02% off.</summary>
public static partial class SdbSave
{
    static double Num(Dictionary<string, string> r, string key) => double.TryParse(S(r, key), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0;

    /// <summary>How many of the model's length units are in a metre, while a file is saved (<see cref="FilletUnits"/>); 0 stands for 1, the metre.</summary>
    [ThreadStatic] static double filletUnitsInMetre;

    /// <summary>The model's length unit for the fillets of the sections worked out until it is disposed.</summary>
    public readonly struct FilletUnits : IDisposable
    {
        readonly double before;
        public FilletUnits(double unitsInMetre) { before = filletUnitsInMetre; filletUnitsInMetre = unitsInMetre; }
        public void Dispose() => filletUnitsInMetre = before;
    }

    /// <summary>The chords SAP2000 draws one fillet with: one per 10 mm of arc, in a model in metres or millimetres (Q04-millimetres of 2026-12-31: an I, a channel and a tube, as in
    /// metres) or centimetres. In inches and feet one per 0.04 ft, 12.19 mm: an I of every fillet from 5 to 45 mm by half a millimetre in each unit gives 3, 4, 5 and 6 where this
    /// does (NPQ14 K1 to K4, 2026-12-31).</summary>
    public static int SapFilletChords(double r)
    {
        var unit = filletUnitsInMetre > 0 ? filletUnitsInMetre : 1;
        var step = Math.Abs(unit * 0.0254 - 1) < 1e-9 || Math.Abs(unit * 0.3048 - 1) < 1e-9 ? 0.04 * 0.3048 : 0.01;
        return Math.Clamp((int)Math.Ceiling(Math.PI * r / unit / 2 / step - 1e-3), 3, 6);
    }

    /// <summary>A steel I with fillets as SAP2000 26.3 makes it, with its shear areas; null when the fillets do not fit. Flanges
    /// of two sizes are worked out the same way (DA-FU, the one such section saved).</summary>
    public static Dictionary<string, double>? SapFilletI(double d, double b, double tf, double tw, double bb, double tfb, double r)
    {
        double web = d - tf - tfb;
        if (r <= 0 || tf <= 0 || tfb <= 0 || tw <= 0 || web < 2 * r || Math.Min(b, bb) < tw + 2 * r) return null;
        var n = SapFilletChords(r);
        double w = Math.Max(b, bb), mid = w / 2;
        var o = new List<(double X, double Y)> { (mid - b / 2, d), (mid + b / 2, d), (mid + b / 2, d - tf) };
        double right = mid + tw / 2, left = mid - tw / 2;
        o.AddRange(SapFillet(right, d - tf, 1, -1, r, n, false)); o.AddRange(SapFillet(right, tfb, 1, 1, r, n, true));
        o.AddRange([(mid + bb / 2, tfb), (mid + bb / 2, 0), (mid - bb / 2, 0), (mid - bb / 2, tfb)]);
        o.AddRange(SapFillet(left, tfb, -1, 1, r, n, false)); o.AddRange(SapFillet(left, d - tf, -1, -1, r, n, true));
        o.Add((mid - b / 2, d - tf));
        var outline = o.ToArray();
        Dictionary<string, double> f;
        if (b == bb && tf == tfb) f = SapFilletIValues(d, b, tf, tw, r)!;
        else
        {
            // The plain I and four fillets about the new centre.
            f = ShapedFields(1, new() { ["t3"] = $"{d:R}", ["t2"] = $"{b:R}", ["tf"] = $"{tf:R}", ["tw"] = $"{tw:R}", ["t2b"] = $"{bb:R}", ["tfb"] = $"{tfb:R}" })!;
            if (f is null) return null;
            double area = 0, sy = 0, xx = 0, yy = 0;
            for (var i = 0; i < o.Count; i++)
            {
                var ((x0, y0), (x1, y1)) = (o[i], o[(i + 1) % o.Count]);
                x0 -= mid; x1 -= mid;
                var cross = x1 * y0 - x0 * y1;                                                                              // clockwise: positive
                area += cross / 2; sy += cross * (y0 + y1) / 6; yy += cross * (y0 * y0 + y0 * y1 + y1 * y1) / 12; xx += cross * (x0 * x0 + x0 * x1 + x1 * x1) / 12;
            }
            var yc = sy / area; var i33 = yy - area * yc * yc;
            // The width at a height, for the plastic modulus about the line that halves the area.
            double[] ys = [.. o.Select(p => p.Y).Distinct().Order()];
            double Width(double y)
            {
                var cuts = new List<double>();
                for (var i = 0; i < o.Count; i++) { var (p, q) = (o[i], o[(i + 1) % o.Count]); if (p.Y < y != q.Y < y) cuts.Add(p.X + (q.X - p.X) * (y - p.Y) / (q.Y - p.Y)); }
                cuts.Sort(); double sum = 0; for (var i = 0; i + 1 < cuts.Count; i += 2) sum += cuts[i + 1] - cuts[i]; return sum;
            }
            double z33 = 0, below = 0, half = 0;
            for (var pass = 0; pass < 2; pass++)
                for (var i = 0; i + 1 < ys.Length; i++)
                {
                    double y0 = ys[i], h = ys[i + 1] - y0, w0 = Width(y0 + h * 1e-9), w1 = Width(y0 + h * (1 - 1e-9)), part = (w0 + w1) / 2 * h;
                    if (pass == 0)
                    {
                        if (below < area / 2 && below + part >= area / 2) { double need = area / 2 - below, k = (w1 - w0) / h; half = y0 + (Math.Abs(k) < 1e-12 ? need / w0 : (Math.Sqrt(w0 * w0 + 2 * k * need) - w0) / k); }
                        below += part;
                    }
                    else z33 += half <= y0 || half >= y0 + h ? Math.Abs(part * (y0 - half) + h * h * (w0 + 2 * w1) / 6) : Piece(half - y0, w0 + (w1 - w0) * (half - y0) / h, w0) + Piece(y0 + h - half, w0 + (w1 - w0) * (half - y0) / h, w1);
                }
            static double Piece(double h, double near, double far) => h * h * (near + 2 * far) / 6;
            // One fillet's area and first moment about the middle, for the plastic modulus the other way.
            double quarter = 0, chordArea = 0;
            double cx = tw / 2 + r;
            List<(double X, double Y)> fillet = [(tw / 2, r), (tw / 2, 0)];
            for (var k = 1; k < n; k++) { var t = Math.PI - Math.PI / 2 * k / n; fillet.Add((cx + r * Math.Cos(t), r * Math.Sin(t))); }
            fillet.Add((cx, r));
            for (var i = 0; i < fillet.Count; i++)
            {
                var ((x0, y0), (x1, y1)) = (fillet[i], fillet[(i + 1) % fillet.Count]);
                var cross = x0 * y1 - x1 * y0;
                chordArea += cross / 2; quarter += cross * (x0 + x1) / 6;
            }
            var z22 = f["Z22"] + 4 * quarter * Math.Sign(chordArea);
            f["Area"] = area; f["I33"] = i33; f["I22"] = xx; f["S33Top"] = i33 / (d - yc); f["S33Bot"] = i33 / yc; f["S22Left"] = f["S22Right"] = xx / mid;
            f["Z33"] = z33; f["Z22"] = z22; f["R33"] = Math.Sqrt(i33 / area); f["R22"] = Math.Sqrt(xx / area);
            // The centre of gravity from the depth's middle, the shear centre (between the flanges' middles, by their I22) from the
            // centre of gravity (both DA-FU's).
            double it = tf * b * b * b, ib = tfb * bb * bb * bb;
            f["23"] = yc - d / 2; f["25"] = tfb / 2 + (d - (tf + tfb) / 2) * it / (it + ib) - yc; f["40"] = 0; f["54"] = 90; // as fifteen of them were saved (R02 of 2026-12-31)
            f["J"] = (b * tf * tf * tf + bb * tfb * tfb * tfb + (d - (tf + tfb) / 2) * tw * tw * tw) / 3;
        }
        f["As2"] = EdbEdits.OutlineShearArea(outline, false, f["I33"]); f["As3"] = EdbEdits.OutlineShearArea(outline, true, f["I22"]);
        return f;
    }

    /// <summary>What of a steel shape's values no save shows, in plain words for SdbEdits.NotProven; null when SAP2000 saved such a one.</summary>
    public static string? ShapeUnproven(string shape, Dictionary<string, string> r)
    {
        if (shape == "Double Angle" && Num(r, "tf") != Num(r, "tw")) return "its warping constant with legs of two thicknesses, taken from ETABS 23.2's own";
        if (Num(r, "FilletRadius") <= 0) return null;
        var slice = FilletOnSlice(Num(r, "t3"), Num(r, "tf"), Num(r, "FilletRadius"));
        // On a channel or an angle only an end just past the line is left (LostSlice), and of an angle's plastic moduli only very round or thick ones (AngleModulusOff; 2,580 angles of 2027-01-02).
        var past = FilletEnd(Num(r, "t3"), Num(r, "tf"), Num(r, "FilletRadius")) is (_, > 0);
        var offZ = shape == "Angle" && AngleModulusUnsure(Num(r, "t3"), Num(r, "t2"), Num(r, "tf"), Num(r, "tw"), Num(r, "FilletRadius"));
        // SECVAL of 2026-12-31: 341 channels, 180 angles, 102 tees, 161 tubes and 422 I's made by SAP2000 26.3 through its API. Every value not named here is the same to 0.1%.
        // Where a fillet ends on one of the 100 slices, SAP2000 loses or doubles a piece of the web by the last digit of its own sums, so no rule of sizes gives it.
        return shape switch
        {
            "I/Wide Flange" when Num(r, "t2b") > 0 && Num(r, "t2b") != Num(r, "t2") || Num(r, "tfb") > 0 && Num(r, "tfb") != Num(r, "tf") => "its shear area along the 2 axis with a fillet radius and flanges of two sizes, within about 1.2% of SAP2000's",
            "I/Wide Flange" when slice => "its shear area along the 2 axis, within about 1.7% of SAP2000's",
            "Tee" when slice => "its shear area along the 2 axis, within about 3% of SAP2000's",
            "Box/Tube" => "its shear areas with a corner radius, the same as SAP2000's or within 0.1% on most sizes, and up to about 1% off (3% with wholly round sides) where a corner ends on one of its 100 slices",
            "Channel" when past => "its shear area along the 2 axis, where SAP2000's own value jumps because the fillet ends on one of its 100 slices: up to half less than between them",
            "Angle" when past || offZ => string.Join(" and ", new[] { offZ ? "its plastic moduli, which are SAP2000's own on 9 of 10 such angles and up to 20% off on the others" : "",
                past ? "its shear area along the 2 axis, where SAP2000's own value jumps because the fillet ends a last digit past one of its 100 slices" : "" }.Where(t => t.Length > 0)),
            _ => null,
        };
    }

    /// <summary>What is said beside a value not proven that SAP2000 works out itself in the Engine's Run (SapSectionsAgain).</summary>
    internal const string RunWorksOut = "; the Engine's Run has SAP2000 work it out itself before the analysis";

    /// <summary>Whether the fillets end on one of the 100 lines the depth is cut at.</summary>
    static bool FilletOnSlice(double d, double tf, double r) => d > 0 && Math.Abs((tf + r) / d * 100 - Math.Round((tf + r) / d * 100)) < 1e-6;

    /// <summary>A symmetric steel I with fillets as SAP2000 26.3 makes it, every value but the shear areas (P22g): Area, I33,
    /// I22, S33, S22, Z33, Z22, R33, R22, J and Cw.</summary>
    public static Dictionary<string, double>? SapFilletIValues(double d, double b, double tf, double tw, double r)
    {
        if (d <= 2 * tf || b <= tw || r <= 0) return null;
        var n = SapFilletChords(r);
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
