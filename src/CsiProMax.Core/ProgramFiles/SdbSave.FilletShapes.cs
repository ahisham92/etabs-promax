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

    /// <summary>How far a fillet's ends stand from the corner it rounds, in SAP2000's own last digit: from the circle's middle, r / sin 45 from the corner, by Pythagoras. That is r, or r and one or
    /// two last digits more, and those decide which side of a slice line the end counts on and whether a point of SAP2000's comes back where it was (found 2027-01-02 from 2,500 angles made by SAP2000 26.3).</summary>
    internal static double SapFilletLength(double r) { var h = r / Math.Sin(Math.PI / 4); return Math.Sqrt(h * h - r * r); }

    /// <summary>The fillet in the corner (x, y) whose room lies towards (sx, sy), as SAP2000 draws it: from its end on the upright side to the one on the level side, or the other way round.</summary>
    internal static List<(double X, double Y)> SapFillet(double x, double y, int sx, int sy, double r, int n, bool uprightFirst)
    {
        double length = SapFilletLength(r), cx = x + sx * r, cy = y + sy * r;
        var points = Enumerable.Range(0, n + 1).Select(k => k * Math.PI / 2 / n).Select(t => (Math.Round(cx - sx * r * Math.Cos(t), 10), Math.Round(cy - sy * r * Math.Sin(t), 10))).ToList();
        points[0] = (x, y + sy * length); points[n] = (x + sx * length, y);
        if (!uprightFirst) points.Reverse();
        return points;
    }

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
                return [[(0, d), (b, d), (b, d - tf), .. SapFillet(tw, d - tf, 1, -1, r, n, false), .. SapFillet(tw, tf, 1, 1, r, n, true), (b, tf), (b, 0), (0, 0)]];
            case 3 when d - tf >= r && m - w >= r:
                return [[(0, d), (b, d), (b, d - tf), .. SapFillet(m + w, d - tf, 1, -1, r, n, false), (m + w, 0), (m - w, 0), .. SapFillet(m - w, d - tf, -1, -1, r, n, true), (0, d - tf)]];
            case 4 when d - tf >= r && b - tw >= r:
                return [[(0, d), (tw, d), .. SapFillet(tw, tf, 1, 1, r, n, true), (b, tf), (b, 0), (0, 0)]];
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
        if (code == 4) { f["Z33"] += AngleModulusOff(area, b, tf, tw, radius, false); f["Z22"] += AngleModulusOff(area, d, tw, tf, radius, true); }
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
        if (code == 6) { f["As2"] = TubeShearArea(outlines, false, i33); f["As3"] = TubeShearArea(outlines, true, i22); }
        else
        {
            f["As2"] = EdbEdits.OutlineShearArea(outlines[0], false, i33, code is 2 or 4 ? LostSlice(d, tf, tw, radius) : null); f["As3"] = EdbEdits.OutlineShearArea(outlines[0], true, i22);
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

    /// <summary>Where the lower fillet of a channel or an angle ends against the 100 slice lines, in the last digit: null when it ends on none of them, 0 exactly on one,
    /// -1 just short of it and 1 just past it. The lines are a running sum, as ETABS's are.</summary>
    internal static (int Line, int Side)? FilletEnd(double d, double tf, double r)
    {
        if (!FilletOnSlice(d, tf, r)) return null;
        var k = (int)Math.Round((tf + r) / d * 100);
        return k is > 0 and < 100 ? (k, (tf + SapFilletLength(r)).CompareTo(EdbEdits.SliceLines(d)[k])) : null;
    }

    /// <summary>The web SAP2000 loses in the slice above a fillet that ends exactly on a slice line: half a slice of it, less the web triangle's narrowing there (94 channels and 79 angles of 2026-12-31 and 2027-01-02, every one
    /// of them; just short of the line, 65 and 121, nothing is lost). Just past it SAP2000's own value jumps by far more, by no rule found: ShapeUnproven names it.</summary>
    static (int Slice, double Area)? LostSlice(double d, double tf, double tw, double r) => FilletEnd(d, tf, r) is (var k, 0) ? (k, tw * d / 200 * (1 - 1.0 / (100 - k))) : null;

    /// <summary>Whether a point of SAP2000's comes back where it was: it finds the far end of an edge as the near end and the way there, and the last digit can differ.</summary>
    static int Back(double from, double to) => (from + (to - from)).CompareTo(to);

    /// <summary>What SAP2000's plastic modulus of an angle with a fillet is above the true one, where the line that halves the area runs inside one leg (gap 5 of 0.5.2; 2,530 angles of SAP2000 26.3, 2027-01-02).
    /// Where the far end of the leg, or the heel's side, does not come back to the same last digit seen from the fillet's end, SAP2000 takes its point for another one and counts a triangle beside the line
    /// twice or leaves it out. Z22 follows from that triangle; for Z33 the amount was read from 98 angles and depends on nothing but where the line runs.</summary>
    /// <param name="leg">The leg the line runs in: its length, its thickness, and the other leg's thickness.</param>
    static double AngleModulusOff(double area, double leg, double thick, double other, double r, bool upright)
    {
        var x = area / (2 * leg * thick); // the line's place, in thicknesses of the leg
        if (x >= 1) return 0;
        double end = other + SapFilletLength(r), twice = 0, gone = 0, third = 0;
        if (upright)
        {
            var near = Back(end, other) != 0;
            if (Back(end, leg) > 0) twice = 1 - end / leg;
            if (near) gone = 1 - other / leg;
        }
        else if (Back(end, leg) != 0) (twice, gone, third) = (0.81299, 0, 0.12276);
        if (twice == 0 && gone == 0) return 0;
        // The line SAP2000 finds: both sides the same with the piece counted wrongly, 2X + first X + twice X^2/2 + third X^3/3 - gone X(1 - X)/2 = 2x.
        double first = upright ? 0 : 1.12354, low = 0, high = 1;
        for (var i = 0; i < 60; i++)
        {
            var at = (low + high) / 2;
            if ((2 + first) * at + twice * at * at / 2 + third * at * at * at / 3 - gone * at * (1 - at) / 2 < 2 * x) low = at; else high = at;
        }
        var line = (low + high) / 2;
        return leg * thick * thick * ((line - x) * (line - x) + first * line * line / 2 + twice * line * line * line / 6 + third * line * line * line * line / 12 - gone * (1 - line) * line * line / 6);
    }

    /// <summary>The angles AngleModulusOff is not sure of: a fillet of half a millimetre or less, one of four chords or more, or a thick upright leg, each where the halving line runs inside that leg.</summary>
    static bool AngleModulusUnsure(double d, double b, double tf, double tw, double r)
    {
        double area = d * tw + (b - tw) * tf + (1 - Math.PI / 4) * r * r, end = tf + SapFilletLength(r);
        var round = SapFilletChords(r) > 3;
        return r < b * 0.006 || round && area < 2 * d * tw && Back(end, tf) != 0 || (round || tw > 0.12 * b) && area < 2.5 * b * tf;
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

    /// <summary>SAP2000's shear area of a tube with round corners (SECVAL and SECVAL3, 2027-01-01). The tube is cut at mid depth into an upper and a lower half,
    /// each cut into triangles from its left cut on, and its 100 slices are added up. As with the other outlines (EdbEdits.OutlineShearArea) a slice that holds a
    /// triangle's middle corner, the triangle going on past both its lines, counts it too wide. Whether it goes past a line is told to the last digit: where the
    /// running sum of the lines ends just short of the edge, the last slice counts its corners so too, which is up to half of a thin tube's shear area.
    /// Equal to SAP2000 to the last digit on most sizes; where the corner radius ends on one of the slices it can be half a percent off, seldom 1%, and up to 2.7% with wholly round sides.</summary>
    static double TubeShearArea((double X, double Y)[][] outlines, bool acrossWidth, double inertia)
    {
        const double close = 1e-10; // of a slice: how far a corner on a line is taken to stand past it
        double depth = outlines[0].Max(p => p.Y), width = outlines[0].Max(p => p.X), size = acrossWidth ? width : depth, h = size / 100, mid = depth / 2;
        // The outer corners clockwise from the left cut, and the inner ones the same way round.
        (double X, double Y)[] Half((double X, double Y)[] o, bool upper)
        {
            var at = Enumerable.Range(0, o.Length).First(i => o[i].Y > mid && o[(i + o.Length - 1) % o.Length].Y <= mid);
            var turned = Enumerable.Range(0, o.Length).Select(i => o[(at + i) % o.Length]);
            return turned.Where(p => Math.Abs(p.Y - mid) > 1e-9 * depth && p.Y > mid == upper).ToArray(); // a round side's end at mid depth is the cut's own corner
        }
        // Where two corners' arcs meet, or the inside has none, their ends are one corner.
        (double X, double Y)[] Once(IEnumerable<(double X, double Y)> o) => o.Aggregate(new List<(double X, double Y)>(), (kept, p) => { if (!kept.Any(q => Math.Abs(q.X - p.X) + Math.Abs(q.Y - p.Y) < 1e-9 * depth)) kept.Add(p); return kept; }).ToArray();
        (double X, double Y)[] outer = Once(outlines[0]), inner = Once(Enumerable.Reverse(outlines[1]));
        double left = inner.Min(p => p.X), right = inner.Max(p => p.X);
        (double X, double Y)[][] halves =
        [
            [(0, mid), .. Half(outer, true), (width, mid), (right, mid), .. Enumerable.Reverse(Half(inner, true)), (left, mid)],
            [(0, mid), (left, mid), .. Enumerable.Reverse(Half(inner, false)), (right, mid), (width, mid), .. Half(outer, false)],
        ];
        var lines = new double[101];
        for (var k = 1; k <= 100; k++) lines[k] = lines[k - 1] + h;
        // s runs across the slices, in slices; t is the other direction.
        (double S, double T) Turned((double X, double Y) p)
        {
            double at = acrossWidth ? p.X : p.Y, s = at / h;
            var k = (int)Math.Round(s);
            if (Math.Abs(s - k) < 1e-6) s = k + close * Math.Sign(at - lines[k]);
            return (s, acrossWidth ? p.Y : -p.X);
        }
        var area = new double[100];
        var moment = new double[100];
        foreach (var half in halves)
            for (var i = 0; i < half.Length; i++)
            {
                var (p, q) = (Turned(half[i]), Turned(half[(i + 1) % half.Length]));
                double from = Math.Min(p.S, q.S), to = Math.Max(p.S, q.S), sign = q.S > p.S ? 1 : -1;
                if (to - from < 1e-5) continue;
                double rise = (q.T - p.T) / (q.S - p.S), start = p.T - rise * p.S;
                for (var k = Math.Max(0, (int)Math.Floor(from)); k < 100 && k < to; k++)
                {
                    double u = Math.Max(k, from), v = Math.Min(k + 1, to);
                    if (v <= u) continue;
                    area[k] += sign * (start * (v - u) + rise * (v * v - u * u) / 2);
                    moment[k] += sign * (start * (v * v - u * u) / 2 + rise * (v * v * v - u * u * u) / 3);
                }
            }
        var centroid = moment.Sum() / area.Sum();
        List<(double X, double Y)[]> triangles;
        try { triangles = [.. halves.SelectMany(EdbEdits.OutlineTriangles)]; }
        catch (InvalidOperationException) { return SlicedShearArea(outlines, acrossWidth, inertia); }
        foreach (var triangle in triangles)
        {
            var corners = triangle.Select(Turned).OrderBy(c => c.S).ToArray();
            var (first, middle, last) = (corners[0], corners[1], corners[2]);
            double before = middle.S - first.S, after = last.S - middle.S, p = middle.S;
            if (before + after < 1e-5) continue;
            // The triangle's width at its middle corner, positive when the corner is on the side where the pieces overlap.
            var w = middle.T - (first.T + (last.T - first.T) * before / (before + after));
            var k = (int)Math.Floor(p);
            if (w <= 0 || k is < 0 or > 99) continue;
            if (p == k)
            {
                // Just on a line: where the triangle starts at that corner, the slice before is counted as two pieces of its narrow end.
                if (before <= 1 + 1e-6 || after < 1e-5 || Turned(triangle[0]).S != p) continue;
                var narrow = w * (1 - 1 / before);
                area[k - 1] += narrow - w * (1 - 0.5 / before);
                moment[k - 1] += narrow * (p - 2 / 3.0) - w * (p - 0.5 - (p / 2 - 1 / 3.0) / before);
                continue;
            }
            if (first.S >= k || last.S <= k + 1) continue;
            double x = p - k, y = 1 - x, counted = w * (1 + x * y * (1 / before + 1 / after) / 2);
            area[k] += counted - w * (1 - (x * x / before + y * y / after) / 2);
            moment[k] += counted * (p + (y - x) / 3)
                - w * (p * x - x * x / 2 - (p * x * x / 2 - x * x * x / 3) / before)
                - w * (p * y + y * y / 2 - (p * y * y / 2 + y * y * y / 3) / after);
        }
        double energy = 0, areaBeyond = 0, momentBeyond = 0;
        for (var strip = 49; strip >= 0; strip--)
        {
            areaBeyond += area[2 * strip + 1]; momentBeyond += moment[2 * strip + 1];
            double q = momentBeyond - centroid * areaBeyond, w = (area[2 * strip] + area[2 * strip + 1]) / 2;
            if (Math.Abs(w) > 0) energy += q * q / Math.Abs(w) * 2;
            areaBeyond += area[2 * strip]; momentBeyond += moment[2 * strip];
        }
        return inertia * inertia / (energy * h * h * h * h * h);
    }

    /// <summary>The energy shear area I² / ∫(Q²/b) over 100 slices: for a tube whose halves do not cut into triangles.</summary>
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
