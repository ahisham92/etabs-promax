namespace CsiProMax.ProgramFiles;

/// <summary>A steel channel, tee, angle or tube with a fillet radius as SAP2000 26.3 makes it (SC1c, 2026-12-23: SC CH, SC TEE, SC ANG and
/// SC TUBE, one section of each). The fillets are chords, as an I's are (<see cref="SapFilletChords"/>); area, inertias, moduli and the
/// centre of gravity follow that outline to 1e-9 and the shear areas ETABS's outline rule to 1e-4. The shear centre and the warping constant stay
/// the plain shape's. Torsion is Roark's: a tee's joint grows with the fillet, an angle's and a channel's do not. A tube's radius is
/// its outer corner's, the inner one's less the wall (the thicker of two), each of five chords; its shear areas are named not proven, about 1% off SAP2000's.</summary>
public static partial class SdbSave
{
    static List<(double X, double Y)> Chords(double cx, double cy, double r, double from, double sweep, int n) =>
        [.. Enumerable.Range(0, n + 1).Select(k => (from + sweep * k / n) * Math.PI / 180).Select(t => (cx + r * Math.Cos(t), cy + r * Math.Sin(t)))];

    /// <summary>The outline of the shape, clockwise from its upper left corner, and a tube's inside; null when the fillets do not fit.
    /// SAP2000 cuts it into triangles from that corner: begun there the shear area along 3 of a channel or an angle is its own to 9 digits, begun at the lower one it
    /// was up to 0.06% off (SECVAL V01 to V03, 341 channels and 180 angles of 2026-12-31).</summary>
    static (double X, double Y)[][]? FilletOutlines(long code, double d, double b, double tf, double tw, double r)
    {
        if (r <= 0 || tf <= 0 || tw <= 0) return null;
        var n = SapFilletChords(r);
        double m = b / 2, w = tw / 2;
        switch (code)
        {
            case 2 when d - 2 * tf >= 2 * r && b - tw >= r:
                return [[(0, d), (b, d), (b, d - tf), .. Chords(tw + r, d - tf - r, r, 90, 90, n), .. Chords(tw + r, tf + r, r, 180, 90, n), (b, tf), (b, 0), (0, 0)]];
            case 3 when d - tf >= r && m - w >= r:
                return [[(0, d), (b, d), (b, d - tf), .. Chords(m + w + r, d - tf - r, r, 90, 90, n), (m + w, 0), (m - w, 0), .. Chords(m - w - r, d - tf - r, r, 0, 90, n), (0, d - tf)]];
            case 4 when d - tf >= r && b - tw >= r:
                return [[(0, d), (tw, d), .. Chords(tw + r, tf + r, r, 180, 90, n), (b, tf), (b, 0), (0, 0)]];
            case 6 when Math.Min(d, b) >= 2 * r:
                // A tube's corners have 5 chords in metres and 6 in millimetres (Q02-sections and Q04-millimetres, 2026-12-31), and 6 for a radius of 0.1 m where one of
                // 0.08 has 5 (SECVAL V04): one per 0.03 of arc in the model's own unit, 5 at least and 6 at most, fits them all.
                static int Corner(double c) => Math.Clamp((int)Math.Ceiling(Math.PI * c / 2 / 0.03 - 1e-9), 5, 6);
                (double X, double Y)[] Box(double x, double y, double c) { n = Corner(c); return [.. Chords(x + c, d - y - c, c, 180, -90, n), .. Chords(b - x - c, d - y - c, c, 90, -90, n), .. Chords(b - x - c, y + c, c, 0, -90, n), .. Chords(x + c, y + c, c, 270, -90, n)]; }
                return [Box(0, 0, r), [.. Enumerable.Reverse(Box(tw, tf, Math.Max(0, r - Math.Max(tf, tw))))]]; // less the thicker plate, where they differ (Q02 of 2026-12-31)
            default:
                return null;
        }
    }

    /// <summary>Why a shape of the Engine's cannot have this fillet or corner radius, told as the section is given and not at the save; null when it
    /// can (Ahmed 2026-12-24: nothing left open). The sizes are by the .e2k's keywords.</summary>
    public static string? FilletProblem(string shape, Func<string, double> size, double r)
    {
        if (r <= 0) return null;
        double d = size("D"), b = size("B"), tf = size("TF"), tw = size("TW"), bb = size("BBOTTOM") is > 0 and var x ? x : b, tfb = size("TFBOTTOM") is > 0 and var y ? y : tf;
        var code = shape switch { "Steel I/Wide Flange" => 1, "Steel Channel" => 2, "Steel Tee" => 3, "Steel Angle" => 4, "Steel Tube" => 6, _ => 0 };
        if (code == 0 || d <= 0 || b <= 0 || (code == 1 ? SapFilletI(d, b, tf, tw, bb, tfb, r) is not null : FilletOutlines(code, d, b, tf, tw, r) is not null)) return null;
        var most = code switch
        {
            1 => Math.Min((d - tf - tfb) / 2, (Math.Min(b, bb) - tw) / 2), 2 => Math.Min((d - 2 * tf) / 2, b - tw), 3 => Math.Min(d - tf, (b - tw) / 2), 4 => Math.Min(d - tf, b - tw), _ => Math.Min(d, b) / 2,
        };
        return $"{(code == 6 ? "A corner" : "A fillet")} radius of {N(r)} does not fit this section: {N(Math.Round(most, 6))} is the largest its flanges and web leave room for.";
    }

    /// <summary>The record fields of the shape with its fillets, or null when they do not fit.</summary>
    static Dictionary<string, double>? FilletShapeFields(long code, Dictionary<string, string> r, double d, double b, double tf, double tw, double radius)
    {
        var plain = new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase);
        plain.Remove("FilletRadius");
        if (FilletOutlines(code, d, b, tf, tw, radius) is not { } outlines || ShapedFields(code, plain) is not { } f) return null;
        double area = 0, sx = 0, sy = 0, xx = 0, yy = 0, xy = 0;
        foreach (var o in outlines)
            for (var i = 0; i < o.Length; i++)
            {
                var ((x0, y0), (x1, y1)) = (o[i], o[(i + 1) % o.Length]);
                var c = x1 * y0 - x0 * y1; // clockwise: positive, and a tube's inside, the other way round, negative
                area += c / 2; sx += c * (x0 + x1) / 6; sy += c * (y0 + y1) / 6;
                xx += c * (x0 * x0 + x0 * x1 + x1 * x1) / 12; yy += c * (y0 * y0 + y0 * y1 + y1 * y1) / 12; xy += c * (x0 * y1 + 2 * x0 * y0 + 2 * x1 * y1 + x1 * y0) / 24;
            }
        double cx = sx / area, cy = sy / area, i33 = yy - area * cy * cy, i22 = xx - area * cx * cx, i23 = area * cx * cy - xy;
        if (code is 2 or 3 or 6) i23 = 0; // symmetric: only the last digits' remainder
        double mid = (i33 + i22) / 2, rad = Math.Sqrt((i33 - i22) * (i33 - i22) / 4 + i23 * i23);
        // The shear centre stays where the plain shape has it, and is told from the new centre of gravity.
        double shearX = f.GetValueOrDefault("22") + f.GetValueOrDefault("24"), shearY = f.GetValueOrDefault("23") + f.GetValueOrDefault("25");
        f["18"] = radius;
        f["Area"] = area; f["I33"] = i33; f["I22"] = i22; f["R33"] = Math.Sqrt(i33 / area); f["R22"] = Math.Sqrt(i22 / area);
        f["S33Top"] = i33 / (d - cy); f["S33Bot"] = i33 / cy; f["S22Left"] = i22 / cx; f["S22Right"] = i22 / (b - cx);
        f["Z33"] = OutlineModulus(outlines, true); f["Z22"] = OutlineModulus(outlines, false);
        f["22"] = code is 2 or 4 ? b / 2 - cx : 0; f["23"] = code is 3 or 4 ? cy - d / 2 : 0;
        f["24"] = shearX - f["22"]; f["25"] = shearY - f["23"];
        f["47"] = i23; f["48"] = mid + rad; f["49"] = mid - rad;
        f["54"] = code switch { 2 => -90, 4 => -0.5 * Math.Atan2(-2 * i23, i33 - i22) * 180 / Math.PI - 90, _ => 90 };
        f.Remove("39"); f.Remove("40");
        f["Notional"] = 0; // as SC1c has it on all four
        // Roark's torsion constants: each plate with its own end correction, and the joint.
        static double Plate(double a, double t, bool full) => a * t * t * t * (1.0 / 3 - (full ? 0.21 : 0.105) * t / a * (1 - t * t * t * t / ((full ? 12 : 192) * a * a * a * a)));
        double min = Math.Min(tf, tw), max = Math.Max(tf, tw), joint = min * max * max * max;
        // A channel is two angles of half its depth: where the web is the thicker it is the web's halves that run through (SECVAL V01 and V02, 62 such channels).
        if (code == 2) f["J"] = 2 * 0.07 * joint + (tw > tf ? 2 * (Plate(d / 2, tw, true) + Plate(b - tw, tf, false)) : 2 * Plate(b, tf, true) + Plate(d - 2 * tf, tw, true));
        if (code == 4) f["J"] = (tw >= tf ? Plate(d, tw, true) + Plate(b - tw, tf, false) : Plate(b, tf, true) + Plate(d - tf, tw, false)) + 0.07 * joint;
        if (code == 3) f["J"] = Plate(b, tf, true) + Plate(d - tf, tw, false) + 0.15 * min / max * Math.Pow(((tf + radius) * (tf + radius) + radius * tw + tw * tw / 4) / (2 * radius + tf), 4);
        if (code == 6) { f["As2"] = SlicedShearArea(outlines, false, i33); f["As3"] = SlicedShearArea(outlines, true, i22); }
        else
        {
            var rounded = outlines[0].Select(p => (Math.Round(p.X, 10), Math.Round(p.Y, 10))).ToArray();
            f["As2"] = EdbEdits.OutlineShearArea(rounded, false, i33); f["As3"] = EdbEdits.OutlineShearArea(rounded, true, i22);
        }
        return f;
    }

    /// <summary>The width of the outlines at a height (or their height at a width), a tube's inside left out.</summary>
    static double OutlineWidth((double X, double Y)[][] outlines, bool atY, double s)
    {
        double all = 0;
        for (var k = 0; k < outlines.Length; k++)
        {
            var o = outlines[k];
            var cuts = new List<double>();
            for (var i = 0; i < o.Length; i++)
            {
                var ((px, py), (qx, qy)) = (o[i], o[(i + 1) % o.Length]);
                var (ps, qs, pt, qt) = atY ? (py, qy, px, qx) : (px, qx, py, qy);
                if (ps < s != qs < s) cuts.Add(pt + (qt - pt) * (s - ps) / (qs - ps));
            }
            cuts.Sort();
            for (var i = 0; i + 1 < cuts.Count; i += 2) all += (k == 0 ? 1 : -1) * (cuts[i + 1] - cuts[i]);
        }
        return all;
    }

    /// <summary>The strips between the outlines' corners: from, to and the width at each end.</summary>
    static List<(double From, double To, double W0, double W1)> OutlineStrips((double X, double Y)[][] outlines, bool atY)
    {
        var at = outlines.SelectMany(o => o).Select(p => atY ? p.Y : p.X).Distinct().Order().ToArray();
        var strips = new List<(double, double, double, double)>();
        for (var i = 0; i + 1 < at.Length; i++)
        {
            var h = at[i + 1] - at[i];
            if (h < 1e-12 * at[^1]) continue;
            double w1 = OutlineWidth(outlines, atY, at[i] + h / 4), w3 = OutlineWidth(outlines, atY, at[i] + 3 * h / 4);
            strips.Add((at[i], at[i + 1], w1 - (w3 - w1) / 2, w3 + (w3 - w1) / 2));
        }
        return strips;
    }

    /// <summary>The plastic modulus about the line that halves the area.</summary>
    static double OutlineModulus((double X, double Y)[][] outlines, bool atY)
    {
        var strips = OutlineStrips(outlines, atY);
        double half = strips.Sum(s => (s.To - s.From) * (s.W0 + s.W1) / 2) / 2, below = 0, line = strips[^1].To;
        foreach (var (from, to, w0, w1) in strips)
        {
            double h = to - from, part = h * (w0 + w1) / 2, k = (w1 - w0) / h, need = half - below;
            if (part >= need) { line = from + 2 * need / (w0 + Math.Sqrt(w0 * w0 + 2 * k * need)); break; }
            below += part;
        }
        // The first moment of a piece of a strip about that line.
        static double Moment(double from, double to, double w0, double w1, double line) => (to - from) * (w0 * (2 * from + to) + w1 * (from + 2 * to)) / 6 - line * (to - from) * (w0 + w1) / 2;
        return strips.Sum(s =>
        {
            if (line <= s.From || line >= s.To) return Math.Abs(Moment(s.From, s.To, s.W0, s.W1, line));
            var w = s.W0 + (s.W1 - s.W0) * (line - s.From) / (s.To - s.From);
            return Math.Abs(Moment(s.From, line, s.W0, w, line)) + Math.Abs(Moment(line, s.To, w, s.W1, line));
        });
    }

    /// <summary>The energy shear area I² / ∫(Q²/b) over 100 slices.</summary>
    static double SlicedShearArea((double X, double Y)[][] outlines, bool acrossWidth, double inertia)
    {
        var strips = OutlineStrips(outlines, !acrossWidth);
        double size = strips[^1].To, h = size / 100, centre = size / 2, q = 0, sum = 0;
        for (var i = 0; i < 100; i++)
        {
            // The slice's own area and first moment, from the parts of the strips in it.
            double area = 0, moment = 0;
            foreach (var (from, to, w0, w1) in strips)
            {
                double u = Math.Max(from, i * h), v = Math.Min(to, (i + 1) * h);
                if (v <= u) continue;
                double wu = w0 + (w1 - w0) * (u - from) / (to - from), wv = w0 + (w1 - w0) * (v - from) / (to - from);
                area += (v - u) * (wu + wv) / 2;
                moment += (v - u) * (wu * (2 * u + v) + wv * (u + 2 * v)) / 6;
            }
            var part = moment - centre * area;
            var middle = q + part / 2;
            sum += middle * middle / area * h * h;
            q += part;
        }
        return inertia * inertia / sum;
    }
}
