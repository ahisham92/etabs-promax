namespace CsiProMax.ProgramFiles;

/// <summary>Cold formed sections as SAP2000 26.3 works them out and keeps them: its 64 sections of DA (2026-12-23, eight of
/// each shape, lips at 50 to 90 degrees, angles without lips, two flange widths) and the eight of P6, P9 and P10. The properties
/// are the Cold-Formed Steel Design Manual's formulas for rounded corners, with its rounded factors (0.637, 0.149, 0.363,
/// 0.356, 0.137, 1.637), on the middle line; the shear centre, the warping constant and a box's torsion constant are of the
/// middle line with sharp corners, a sloped lip's warping constant by <see cref="SlopedLipWarping"/>. Every number of the 64
/// records comes out to 11 digits.</summary>
public static partial class SdbSave
{
    /// <summary>The record's shape numbers.</summary>
    public static readonly IReadOnlyDictionary<string, int> ColdFormedCodes = new Dictionary<string, int>
    {
        ["Cold Formed C"] = 17, ["Cold Formed Z"] = 19, ["Cold Formed L"] = 20, ["Cold Formed Hat"] = 22, ["Cold Formed Box"] = 29, ["Cold Formed Pipe"] = 30, ["Cold Formed I"] = 31, ["Cold Formed T"] = 32,
    };

    /// <summary>The sizes SAP2000's table gives for each shape, and the record field of each.</summary>
    internal static (string Key, string Field)[] ColdFormedSizes(string shape) => shape switch
    {
        "Cold Formed Pipe" => [("t3", "T3"), ("tw", "Tw")],
        "Cold Formed L" => [("t3", "T3"), ("tw", "Tw"), ("Radius", "19"), ("LipDepth", "20")],
        "Cold Formed Box" or "Cold Formed T" => [("t3", "T3"), ("t2", "T2"), ("tw", "Tw"), ("Radius", "19")],
        "Cold Formed I" => [("t3", "T3"), ("t2", "T2"), ("tw", "Tw"), ("t2b", "T2b"), ("Radius", "19")],
        "Cold Formed Z" => [("t3", "T3"), ("t2", "T2"), ("tw", "Tw"), ("Radius", "19"), ("LipDepth", "20"), ("LipAngle", "21")],
        _ => [("t3", "T3"), ("t2", "T2"), ("tw", "Tw"), ("Radius", "19"), ("LipDepth", "20")],
    };

    /// <summary>The record fields of a cold formed section from its row, or null when the sizes are not all there or do not fit
    /// (no flat part left between the corners).</summary>
    public static Dictionary<string, double>? ColdFormedFields(string shape, Dictionary<string, string> row)
    {
        double A = Num(row, "t3"), t = Num(row, "tw"), B = shape is "Cold Formed Pipe" or "Cold Formed L" ? A : Num(row, "t2"), R = Num(row, "Radius"), lip = Num(row, "LipDepth");
        if (A <= 0 || t <= 0 || B <= 0 || R < 0) return null;
        const double q1 = 0.637, q2 = 0.149, q3 = 0.363, q4 = 0.356, q5 = 1.637;
        double r = R + t / 2, u = Math.PI * r / 2, r3 = r * r * r;
        double a = A - 2 * r - t, b = B - 2 * r - t, c = lip - r - t / 2, open = B - r - t / 2;   // flat parts; open: a flange with a corner at one end only
        static double Cube(double x) => x * x * x;
        static double Sq(double x) => x * x;
        var f = new Dictionary<string, double>(StringComparer.Ordinal) { ["T3"] = A, ["T2"] = B, ["Tf"] = t, ["Tw"] = t, ["Notional"] = 1 };
        void Set(double area, double j, double i33, double i22, double as2, double as3, double top, double bottom, double left, double right)
        {
            f["Area"] = area; f["J"] = j; f["I33"] = i33; f["I22"] = i22; f["As2"] = as2; f["As3"] = as3;
            f["S33Top"] = i33 / top; f["S33Bot"] = i33 / bottom; f["S22Left"] = i22 / left; f["S22Right"] = i22 / right;
            // SAP2000 gives a cold formed section no plastic modulus of its own: the smaller elastic one stands there.
            f["Z33"] = Math.Min(f["S33Top"], f["S33Bot"]); f["Z22"] = Math.Min(f["S22Left"], f["S22Right"]);
            f["R33"] = Math.Sqrt(i33 / area); f["R22"] = Math.Sqrt(i22 / area);
            f["48"] = i33; f["49"] = i22; f["50"] = Math.Max(f["R33"], f["R22"]); f["51"] = Math.Min(f["R33"], f["R22"]); f["52"] = f["Z33"]; f["53"] = f["Z22"];
        }
        if (shape == "Cold Formed Pipe")
        {
            if (2 * t >= A) return null;
            double mid = (A - t) / 2, area = 2 * Math.PI * mid * t, i = Math.PI * mid * mid * mid * t;                          // a thin ring
            Set(area, 2 * i, i, i, 0.75 * area, 0.75 * area, A / 2, A / 2, A / 2, A / 2);
            return f;
        }
        f["18"] = R + t; f["19"] = R;
        switch (shape)
        {
            case "Cold Formed C" or "Cold Formed Hat" or "Cold Formed Z":
            {
                // Without a lip (a C or a Z; ETABS's CC3 and CZ3 of NPZ9, 2026-12-31) the flange has one corner and ends flat.
                var plain = lip == 0 && shape != "Cold Formed Hat";
                if (plain) (b, c) = (open, 0);
                if (a <= 0 || b <= 0 || c < 0) return null;
                f["20"] = lip;
                double area = t * (a + 2 * b + 2 * u + (plain ? 0 : 2 * (c + u))), j = t * t * t / 3 * (area / t);
                double am = A - t, bm = plain ? B - t / 2 : B - t, cm = plain ? 0 : lip - t / 2;                                                              // the middle line with sharp corners
                double web = 0.0417 * Cube(a) + b * Sq(a / 2 + r) + u * Sq(a / 2 + q1 * r) + q2 * r3;
                if (shape == "Cold Formed Z")
                {
                    var angle = S(row, "LipAngle").Length > 0 ? Num(row, "LipAngle") : 90;
                    if (angle is <= 0 or > 180) return null;
                    f["21"] = angle;
                    double g = angle * Math.PI / 180, s = Math.Sin(g), o = angle == 90 ? 0 : Math.Cos(g), v = plain ? 0 : g * r, tan = plain ? 0 : angle == 90 ? 1 : Math.Tan(g / 2);
                    // A lip less than upright takes less of the flange and of itself at their corner.
                    if (!plain) { b = B - r - t / 2 - (r + t / 2) * tan; c = lip - (r + t / 2) * tan; }
                    if (b <= 0 || c < 0) return null;
                    web = 0.0417 * Cube(a) + b * Sq(a / 2 + r) + u * Sq(a / 2 + q1 * r) + q2 * r3;
                    area = t * (a + 2 * b + 2 * u + 2 * (c + v)); j = t * t * t / 3 * (area / t);
                    // The lip's corner and flat part exactly, from the point where the flange's flat part ends.
                    // A flange without a lip has none of these.
                    var corner = plain ? 0 : r;
                    double yArc = a / 2 + s / g * r, xArc = b + r + (1 - o) / g * r, yLip = a / 2 + r * o - c / 2 * s, xLip = b + r + r * s + c / 2 * o;
                    double i33 = 2 * t * (web + ((g + s * o) / 2 - s * s / g) * Cube(corner) + v * yArc * yArc + Cube(c) * s * s / 12 + c * yLip * yLip);
                    double i22 = 2 * t * (b * Sq(b / 2 + r) + Cube(b) / 12 + q4 * r3 + ((g - s * o) / 2 - Sq(1 - o) / g) * Cube(corner) + v * xArc * xArc + Cube(c) * o * o / 12 + c * xLip * xLip);
                    // SAP2000 has 0.28 for the web corner's a r2, 0.285 worked out (DA's eight Z sections).
                    double i23 = -2 * t * (b * (a / 2 + r) * (b / 2 + r) + 0.28 * a * r * r + 0.5 * r3
                        + (b + r) * a / 2 * v + (b + r) * corner * corner * s + a / 2 * corner * corner * (1 - o) + Cube(corner) * s * s / 2 + c * xLip * yLip - Cube(c) * s * o / 12);
                    double edge = B - t / 2 + Math.Max(0, lip * o);
                    Set(area, j, i33, i22, a * t, 2 * b * t, A / 2, A / 2, edge, edge);
                    f["47"] = i23;
                    double mid = (i33 + i22) / 2, rad = Math.Sqrt(Sq((i33 - i22) / 2) + i23 * i23);
                    f["48"] = mid + rad; f["49"] = mid - rad; f["50"] = Math.Sqrt((mid + rad) / area); f["51"] = Math.Sqrt((mid - rad) / area);
                    f["54"] = Math.PI / 2 + 0.5 * Math.Atan2(-2 * i23, i33 - i22);
                    double wide = B - t / 2 - t / 2 * tan, turned = lip - t / 2 * tan;
                    f["Cw"] = Warping(Z(am, wide, turned, g), t).Cw + (plain ? 0 : SlopedLipWarping(am, wide, turned, o, t));
                    return f;
                }
                {
                    var hat = shape == "Cold Formed Hat";
                    double lipCorner = hat ? (2 - q1) * r : q1 * r, lipArm = hat ? (a + c + 4 * r) / 2 : (a - c) / 2, corner = plain ? 0 : r, bend = plain ? 0 : u;
                    double i33 = 2 * t * (web + 0.0833 * Cube(c) + c * lipArm * lipArm + bend * Sq(a / 2 + lipCorner) + q2 * Cube(corner));
                    double x = 2 * t / area * (b * (b / 2 + r) + u * q3 * r + bend * (b + q5 * r) + c * (b + 2 * r));
                    double i22 = 2 * t * (b * Sq(b / 2 + r) + Cube(b) / 12 + q4 * r3 + c * Sq(b + 2 * r) + bend * Sq(b + q5 * r) + q2 * Cube(corner)) - area * x * x;
                    var far = hat ? A / 2 + lip - t : A / 2;
                    Set(area, j, i33, i22, (hat ? a + c : a) * t, 2 * b * t, far, far, x + t / 2, B - x - t / 2);
                    (double X, double Y)[] line = [(bm, am / 2 + (hat ? cm : -cm)), (bm, am / 2), (0, am / 2), (0, -am / 2), (bm, -am / 2), (bm, -am / 2 - (hat ? cm : -cm))];
                    var w = Warping(line, t);
                    double m = -w.X, ecc = m + x, n = bm - x;
                    f["22"] = B / 2 - x - t / 2; f["24"] = ecc; f["37"] = x; f["39"] = -ecc; f["41"] = m;
                    // The manual's j: the middle line's three parts about the centre, over twice I22, and the shear centre's distance.
                    double third = hat ? Cube(am / 2 + cm) - Cube(am / 2) : Cube(am / 2) - Cube(am / 2 - cm);
                    double parts = -(t * x * Cube(am) / 12 + t * Cube(x) * am) + t / 2 * (Sq(n * n) - Sq(x * x)) + t * am * am / 4 * (n * n - x * x) + 2 * cm * t * Cube(n) + 2.0 / 3 * t * n * third;
                    f["42"] = parts / 2 / i22 + ecc;
                    f["Cw"] = w.Cw;
                    return f;
                }
            }
            case "Cold Formed Box":
            {
                if (a <= 0 || b <= 0) return null;
                double area = 2 * t * (a + b + 2 * u), am = A - t, bm = B - t;
                double Side(double own, double other) => 2 * t * (0.0833 * Cube(own) + other * Sq(own / 2 + r)) + 4 * t * (u * Sq(own / 2 + q1 * r) + q2 * r3);
                Set(area, 2 * t * am * am * bm * bm / (am + bm), Side(a, b), Side(b, a), 2 * a * t, 2 * b * t, A / 2, A / 2, B / 2, B / 2);
                return f;
            }
            case "Cold Formed I":
            {
                // Two channels without lips, back to back; SAP2000 leaves out the webs' own I22 about the middle.
                var B2 = Num(row, "t2b") > 0 ? Num(row, "t2b") : B;
                double open2 = B2 - r - t / 2;
                if (a <= 0 || open <= 0 || open2 <= 0) return null;
                f["T2b"] = B2;
                double area = 2 * t * (a + open + open2 + 2 * u), am = A - t;
                double Half(double flat) => 2 * t * (flat * Sq(t / 2 + r + flat / 2) + 0.0833 * Cube(flat) + u * Sq(t / 2 + q3 * r) + q2 * r3);
                double Flange(double w) => t * Cube(2 * (w - t / 2)) / 12;
                // About the middle of the depth, then about the centre (the two are one with equal flanges).
                double yc = 2 * t * ((open - open2) * (a / 2 + r)) / area;
                double i33 = 2 * t * (Cube(a) / 12 + (open + open2) * Sq(a / 2 + r) + 2 * (u * Sq(a / 2 + q1 * r) + 0.15000886940762 * r3)) - area * yc * yc, i22 = Half(open) + Half(open2);
                Set(area, t * t * t / 3 * (area / t), i33, i22, 2 * a * t, 2 * (open + open2) * t, A / 2 - yc, A / 2 + yc, Math.Max(B, B2), Math.Max(B, B2));
                f["38"] = f["41"] = am / 2;
                if (B != B2)
                {
                    // Off the middle: the centre, the shear centre and the manual's j of the two flanges and the web.
                    double up = am / 2 - yc, down = am / 2 + yc, h = B - t / 2, h2 = B2 - t / 2, down41 = am * Cube(h2) / (Cube(h) + Cube(h2));
                    f["23"] = yc; f["38"] = up; f["41"] = down41; f["40"] = up - down41;
                    f["42"] = up - down41 - (2 * t * (Sq(up * up) - Sq(down * down)) / 4 + 2 * t * (h * Cube(up) - h2 * Cube(down)) + 2 * t / 3 * (Cube(h) * up - Cube(h2) * down)) / 2 / i33;
                }
                f["Cw"] = am * am * Flange(B) * Flange(B2) / (Flange(B) + Flange(B2));
                return f;
            }
            case "Cold Formed T":
            {
                // Two angles without lips, back to back.
                var stem = A - r - t / 2;
                if (stem <= 0 || open <= 0) return null;
                double area = 2 * t * (stem + open + u), y = 2 * t * (stem * (r + stem / 2) + u * q3 * r) / area;
                double i33 = 2 * t * (stem * Sq(r + stem / 2) + Cube(stem) / 12 + 0.358 * r3) - area * y * y;
                double i22 = 2 * t * (open * Sq(t / 2 + r + open / 2) + 0.0833 * Cube(open) + u * Sq(t / 2 + q3 * r) + q2 * r3);
                Set(area, t * t * t / 3 * (area / t), i33, i22, 2 * stem * t, 2 * open * t, y + t / 2, A - y - t / 2, B, B);
                f["23"] = A / 2 - t / 2 - y; f["38"] = f["40"] = y;
                double down = A - t / 2 - y, half = B - t / 2;
                f["42"] = (2 * t * (Sq(down * down) - Sq(y * y)) / 4 - 2 * t * half * Cube(y) - 2 * t * Cube(half) / 3 * y) / 2 / i33 + y;
                f["Cw"] = 0;
                return f;
            }
            case "Cold Formed L":
            {
                // No lip (depth 0): two legs and the one corner.
                var lips = lip > 0 ? 1 : 0;
                if (lips == 0) { a = A - r - t / 2; c = 0; }
                if (a <= 0 || c < 0) return null;
                f["20"] = lip;
                double area = t * (2 * a + 2 * c + (1 + 2 * lips) * u), end = a + q5 * r, tip = r + c / 2;
                double x = t / area * (a * (a / 2 + r) + u * q3 * r + lips * (u * end + c * (a + 2 * r) + c * tip + u * q3 * r));
                double i = t * (a * Sq(a / 2 + r) + Cube(a) / 12 + u * Sq(q3 * r) + q2 * r3 + lips * (u * Sq(end) + q2 * r3 + c * Sq(a + 2 * r) + c * Sq(tip) + Cube(c) / 12 + u * Sq(q3 * r) + q2 * r3)) - area * x * x;
                double i23 = t * (u * Sq(q3 * r) - 0.137 * r3 + 2 * lips * (u * end * q3 * r + 0.137 * r3 + c * (a + 2 * r) * tip)) - area * x * x;
                // SAP2000 takes the root of 2 as 1.414 in the shear centre and j, which are of the middle line with sharp corners.
                double root = Math.Sqrt(2), short2 = 1.414, am = lips == 1 ? A - t : A - t / 2, cm = lips == 1 ? lip - t / 2 : 0;
                (double X, double Y)[] line = lips == 1 ? [(am, cm), (am, 0), (0, 0), (0, am), (cm, am)] : [(am, 0), (0, 0), (0, am)];
                Set(area, t * t * t / 3 * (area / t), i, i, a * t, a * t, A - x - t / 2, x + t / 2, x + t / 2, A - x - t / 2);
                f["22"] = A / 2 - x - t / 2; f["23"] = -f["22"]; f["37"] = f["38"] = x; f["47"] = i23;
                f["48"] = i - i23; f["49"] = i + i23; f["50"] = Math.Sqrt((i - i23) / area); f["51"] = Math.Sqrt((i + i23) / area);
                f["52"] = (i - i23) / (lips == 1 ? (A - 2 * (R + t)) / root + R + t : am / root);
                f["53"] = (i + i23) / (lips == 1 ? (A + lip - t / 2) / root - root * (x + t / 2) : am / root - root * x);
                f["54"] = -Math.PI / 4;
                var m = am * cm * cm * (3 * am - 2 * cm) / (short2 * (2 * Cube(am) - Cube(am - cm)));
                f["41"] = m; f["39"] = -(m + short2 * x); f["42"] = SymmetryJ(line, t, i + i23) * short2 / root + m + short2 * x;
                f["Cw"] = lips == 1 ? Warping(line, t).Cw : 0;
                return f;
            }
        }
        return null;
    }

    /// <summary>A cold formed section's sizes and its shear centre tick, which the export of a file with no such section has no columns for.</summary>
    static bool ColdFormedSize(string table, Dictionary<string, string> r, string key) =>
        table.Equals("FRAME SECTION PROPERTIES 01 - GENERAL", StringComparison.OrdinalIgnoreCase) && S(r, "Shape") is var shape && ColdFormedCodes.ContainsKey(shape)
        && (key == "IncludeSCAn" ? shape is "Cold Formed C" or "Cold Formed Hat" : ColdFormedSizes(shape).Any(x => x.Key.Equals(key, StringComparison.OrdinalIgnoreCase)));

    /// <summary>A new cold formed section's row with the properties the record gets from its sizes, in place of those the row
    /// gives, which would stop the save at the read back. Null for another shape, or sizes that make no section.</summary>
    static Dictionary<string, string>? ColdFormedWorkedOut(Dictionary<string, string> r)
    {
        if (!ColdFormedCodes.ContainsKey(S(r, "Shape")) || ColdFormedFields(S(r, "Shape"), r) is not { } f) return null;
        var row = new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase);
        foreach (var (k, field) in ColdFormedValues) if (row.ContainsKey(k)) row[k] = N(f.GetValueOrDefault(field));
        return row;
    }

    /// <summary>The table's property columns and the record field of each.</summary>
    public static readonly (string Key, string Field)[] ColdFormedValues =
    [
        ("Area", "Area"), ("TorsConst", "J"), ("I33", "I33"), ("I22", "I22"), ("I23", "47"), ("AS2", "As2"), ("AS3", "As3"), ("S33Top", "S33Top"), ("S33Bot", "S33Bot"), ("S22Left", "S22Left"),
        ("S22Right", "S22Right"), ("Z33", "Z33"), ("Z22", "Z22"), ("R33", "R33"), ("R22", "R22"), ("Cw", "Cw"), ("CGOffset3", "22"), ("CGOffset2", "23"), ("EccV2", "24"), ("EccV3", "25"),
    ];

    /// <summary>A Z's middle line with sharp corners, its lips turned by an angle from the flanges.</summary>
    static (double X, double Y)[] Z(double depth, double flange, double lip, double angle)
    {
        double dx = lip * Math.Cos(angle), dy = lip * Math.Sin(angle);
        return [(-flange - dx, -depth / 2 + dy), (-flange, -depth / 2), (0, -depth / 2), (0, depth / 2), (flange, depth / 2), (flange + dx, depth / 2 - dy)];
    }

    /// <summary>What SAP2000 26.3's warping constant of a Z with sloped lips has over the middle line's own. In the design manual's formula the
    /// part with the cosine squared is c^3 (2a^3 + 4a^2 b - 8ab^2 - 16b^3 + a^2 c - 4b^2 c), which is the middle line's own; SAP2000 has
    /// c^4 (2a^3 + 4a^2 b - 8ab^2 - 16b^3) + a^2 c^5 there, so its value goes with the units of the file. Found 2027-01-01 from the 87 lipped Z
    /// sections of SECVAL V08, equal to the last digits on all; ETABS 23.2 has the same formula, in millimetres in its file (CPM-CZ2 and CZ4). At 90 degrees it is nothing.</summary>
    static double SlopedLipWarping(double a, double b, double c, double cosine, double t)
    {
        double four = 2 * a * a * a + 4 * a * a * b - 8 * a * b * b - 16 * b * b * b;
        return t / 12 / (a + 2 * b + 2 * c) * cosine * cosine * c * c * c * (c * four + a * a * c * c - four - c * (a * a - 4 * b * b));
    }

    /// <summary>The centre and the inertias of a thin line of thickness t with sharp corners.</summary>
    static (double Xc, double Yc, double I33, double I22, double I23, double Area) MidLine((double X, double Y)[] p, double t)
    {
        double length = 0, sx = 0, sy = 0, xx = 0, yy = 0, xy = 0;
        for (var k = 0; k + 1 < p.Length; k++)
        {
            var ((x0, y0), (x1, y1)) = (p[k], p[k + 1]);
            var l = Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
            length += l; sx += l * (x0 + x1) / 2; sy += l * (y0 + y1) / 2;
            xx += l * (x0 * x0 + x0 * x1 + x1 * x1) / 3; yy += l * (y0 * y0 + y0 * y1 + y1 * y1) / 3; xy += l * (2 * x0 * y0 + 2 * x1 * y1 + x0 * y1 + x1 * y0) / 6;
        }
        double xc = sx / length, yc = sy / length;
        return (xc, yc, t * (yy - length * yc * yc), t * (xx - length * xc * xc), t * (xy - length * xc * yc), length * t);
    }

    /// <summary>The shear centre and the warping constant of an open thin line, by its sectorial area.</summary>
    static (double X, double Y, double Cw) Warping((double X, double Y)[] p, double t)
    {
        var (xc, yc, i33, i22, i23, area) = MidLine(p, t);
        var w = new double[p.Length];
        for (var k = 1; k < p.Length; k++) w[k] = w[k - 1] + (p[k - 1].X - xc) * (p[k].Y - p[k - 1].Y) - (p[k - 1].Y - yc) * (p[k].X - p[k - 1].X);
        double L(int k) => Math.Sqrt((p[k + 1].X - p[k].X) * (p[k + 1].X - p[k].X) + (p[k + 1].Y - p[k].Y) * (p[k + 1].Y - p[k].Y));
        double wx = 0, wy = 0;
        for (var k = 0; k + 1 < p.Length; k++)
        {
            double x0 = p[k].X - xc, x1 = p[k + 1].X - xc, y0 = p[k].Y - yc, y1 = p[k + 1].Y - yc, l = t * L(k) / 6;
            wx += l * (2 * w[k] * x0 + 2 * w[k + 1] * x1 + w[k] * x1 + w[k + 1] * x0);
            wy += l * (2 * w[k] * y0 + 2 * w[k + 1] * y1 + w[k] * y1 + w[k + 1] * y0);
        }
        double det = i33 * i22 - i23 * i23, ex = (wy * i22 - wx * i23) / det, ey = -(wx * i33 - wy * i23) / det;
        for (var k = 0; k < p.Length; k++) w[k] += -ex * (p[k].Y - yc) + ey * (p[k].X - xc);
        double mean = 0, cw = 0;
        for (var k = 0; k + 1 < p.Length; k++) mean += t * L(k) * (w[k] + w[k + 1]) / 2 / area;
        for (var k = 0; k + 1 < p.Length; k++) { double a = w[k] - mean, b = w[k + 1] - mean; cw += t * L(k) * (a * a + a * b + b * b) / 3; }
        return (xc + ex, yc + ey, cw);
    }

    /// <summary>The first half of j for a line symmetric about 45 degrees: the third moment along that axis over twice the inertia.</summary>
    static double SymmetryJ((double X, double Y)[] p, double t, double inertia)
    {
        var (xc, yc, _, _, _, _) = MidLine(p, t);
        double sum = 0, root = Math.Sqrt(2);
        for (var k = 0; k + 1 < p.Length; k++)
        {
            (double S, double T) At(double g) { double x = p[k].X + (p[k + 1].X - p[k].X) * g - xc, y = p[k].Y + (p[k + 1].Y - p[k].Y) * g - yc; return ((x + y) / root, (x - y) / root); }
            var l = Math.Sqrt((p[k + 1].X - p[k].X) * (p[k + 1].X - p[k].X) + (p[k + 1].Y - p[k].Y) * (p[k + 1].Y - p[k].Y));
            foreach (var (g, w) in new[] { (0.5 - Math.Sqrt(0.15), 5.0 / 18), (0.5, 8.0 / 18), (0.5 + Math.Sqrt(0.15), 5.0 / 18) }) { var (s, v) = At(g); sum += w * l * t * (s * s * s + s * v * v); }
        }
        return sum / 2 / inertia;
    }
}
