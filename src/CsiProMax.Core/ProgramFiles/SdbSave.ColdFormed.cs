using System.Globalization;

namespace CsiProMax.ProgramFiles;

/// <summary>A cold formed section's record fields from its sizes, as SAP2000 26.3 worked them out for the 64 sections its Frame
/// Section Properties table took on Ahmed's PC (DA, 2026-12-23: eight each of C, Z, Hat, Box, I, L, Pipe and T).
/// <para>C, Z and Hat, the three the Engine's form has, are worked out here, each value SAP2000's to the last digits on its eight
/// sections: the area and inertias by the AISI manual's line formulas with rounded corners (0.637 r and 0.149 r³ for a
/// corner); J = A t² / 3; the shear areas the flat widths times t; the plastic moduli the least elastic ones; and the shear
/// centre, j and the warping constant from the middle line with square corners. A Z's product of inertia is SAP2000's to
/// 0.04 %, and its warping constant to 0.4 % when its lips are not square to the flanges.</para>
/// <para>Box, I, L, Pipe and T keep the properties their row gives; the buckling values SAP2000 keeps beside them (fields 37 to
/// 42) are not learnt, so the save names such a section not proven.</para></summary>
public static partial class SdbSave
{
    /// <summary>SAP2000's shape number of a cold formed shape (DA's records).</summary>
    public static long? ColdFormedCode(string shape) => shape switch
    {
        "Cold Formed C" => 17, "Cold Formed Z" => 19, "Cold Formed L" => 20, "Cold Formed Hat" => 22,
        "Cold Formed Box" => 29, "Cold Formed Pipe" => 30, "Cold Formed I" => 31, "Cold Formed T" => 32, _ => null,
    };

    /// <summary>The fields of a new cold formed section; null when its sizes are not all there or do not fit each other.</summary>
    internal static Dictionary<string, double>? ColdFormedFields(long code, Dictionary<string, string> row)
    {
        double V(string k) => row.TryGetValue(k, out var v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : 0;
        double D = V("t3"), B = V("t2"), t = V("tw"), R = V("Radius"), lip = V("LipDepth");
        var angle = V("LipAngle") > 0 ? V("LipAngle") : V("AngleOfLip") > 0 ? V("AngleOfLip") : 90;
        var f = new Dictionary<string, double>(StringComparer.Ordinal);
        if (code is not (17 or 19 or 22))
        {
            // As the row gives them (a General section's way), with the sizes each shape keeps.
            if (!(D > 0) || !(t > 0) || !(V("Area") > 0)) return null;
            f["T3"] = D; f["T2"] = code is 20 or 30 ? D : B; f["Tf"] = t; f["Tw"] = t;
            if (code == 31) f["T2b"] = V("t2b") > 0 ? V("t2b") : B;
            if (code != 30) { f["18"] = R + t; f["19"] = R; }
            if (code == 20) { f["20"] = lip; f["77"] = 0; f["78"] = 0; } // DA's eight cold formed angles keep 0 in 77 and 78
            foreach (var (k, field) in new[] { ("Area", "Area"), ("TorsConst", "J"), ("I33", "I33"), ("I22", "I22"), ("AS2", "As2"), ("AS3", "As3"), ("S33Top", "S33Top"), ("S33Bot", "S33Bot"),
                ("S22Left", "S22Left"), ("S22Right", "S22Right"), ("Z33", "Z33"), ("Z22", "Z22"), ("R33", "R33"), ("R22", "R22"), ("Cw", "Cw"), ("I23", "47"), ("CGOffset3", "22"), ("CGOffset2", "23"), ("EccV2", "24"), ("EccV3", "25") })
                f[field] = V(k);
            Principal(f);
            return f;
        }
        if (!(D > 0) || !(B > 0) || !(t > 0) || R < 0 || lip < 0 || !(angle > 0) || angle > 90) return null;
        double r = R + t / 2, ro = R + t, a = D - (2 * r + t), u = Math.PI * r / 2;
        var al = lip > 0 ? 1 : 0;
        f["T3"] = D; f["T2"] = B; f["Tf"] = t; f["Tw"] = t; f["18"] = ro; f["19"] = R; f["20"] = lip;
        double area, ix, iy, cw;
        if (code == 19)
        {
            double ga = angle * Math.PI / 180, T = Math.Tan(ga / 2), S = Math.Sin(ga), K = Math.Cos(ga);
            double b = B - (r + t / 2 + al * (r + t / 2) * T), c = al * (lip - (r + t / 2) * T), u2 = ga * r;
            if (!(a > 0) || !(b > 0) || c < 0) return null;
            area = t * (a + 2 * b + 2 * u + al * (2 * c + 2 * u2));
            ix = 2 * t * (.0417 * a * a * a + b * Sq(a / 2 + r) + u * Sq(a / 2 + .637 * r) + .149 * r * r * r
                + al * (c * c * c * S * S / 12 + c * Sq(a / 2 + r * K - c / 2 * S) + u2 * Sq(a / 2 + r * S / ga) + ((ga + S * K) / 2 - S * S / ga) * r * r * r));
            iy = 2 * t * (b * Sq(b / 2 + r) + b * b * b / 12 + .356 * r * r * r
                + al * (c * c * c * K * K / 12 + c * Sq(b + r * (1 + S) + c / 2 * K) + u2 * Sq(b + r * (1 + (1 - K) / ga)) + ((ga - S * K) / 2 - Sq(1 - K) / ga) * r * r * r));
            var ixy = 2 * t * (b * (a / 2 + r) * (b / 2 + r) + .5 * r * r * r + .285 * a * r * r
                + al * (-c * c * c * S * K / 12 + c * (a / 2 + r * K - c / 2 * S) * (b + r * (1 + S) + c / 2 * K) + u2 * (a / 2 + r * S / ga) * (b + r * (1 + (1 - K) / ga)) + (S * S / 2 - S * (1 - K) / ga) * r * r * r));
            double ab = D - t, bb = B - (t / 2 + al * t / 2 * T), cb = al * (lip - t / 2 * T);
            cw = MiddleLine([(bb + cb * K, ab / 2 - cb * S), (bb, ab / 2), (0, ab / 2), (0, -ab / 2), (-bb, -ab / 2), (-bb - cb * K, -ab / 2 + cb * S)], t).Cw;
            f["21"] = angle;
            f["47"] = -ixy;
            f["As2"] = t * (D - 2 * ro); f["As3"] = 2 * t * (B - ro * (1 + al * T));
            f["S33Top"] = f["S33Bot"] = f["Z33"] = ix / (D / 2);
            f["S22Left"] = f["S22Right"] = f["Z22"] = iy / (B - t / 2 + al * lip * K);
        }
        else
        {
            var hat = code == 22;
            double b = B - (r + t / 2 + al * (r + t / 2)), c = al * (lip - (r + t / 2));
            if (!(a > 0) || !(b > 0) || c < 0 || !hat && 2 * lip > D) return null;
            area = t * (a + 2 * b + 2 * u + al * (2 * c + 2 * u));
            var lipPart = hat ? .0833 * c * c * c + c / 4 * Sq(a + c + 4 * r) + u * Sq(a / 2 + 1.363 * r) + .149 * r * r * r
                : .0833 * c * c * c + c / 4 * Sq(a - c) + u * Sq(a / 2 + .637 * r) + .149 * r * r * r;
            ix = 2 * t * (.0417 * a * a * a + b * Sq(a / 2 + r) + u * Sq(a / 2 + .637 * r) + .149 * r * r * r + al * lipPart);
            var x = 2 * t / area * (b * (b / 2 + r) + u * .363 * r + al * (u * (b + 1.637 * r) + c * (b + 2 * r)));
            iy = 2 * t * (b * Sq(b / 2 + r) + b * b * b / 12 + .356 * r * r * r + al * (c * Sq(b + 2 * r) + u * Sq(b + 1.637 * r) + .149 * r * r * r)) - area * x * x;
            // The shear centre, j and the warping constant, from the middle line with square corners.
            double ab = D - t, bb = B - (t / 2 + al * t / 2), cb = al * (lip - t / 2), s = hat ? -1 : 1;
            var ixSquare = 2 * t * (ab * ab * ab / 24 + bb * Sq(ab / 2) + cb * cb * cb / 12 + cb * Sq(ab / 2 - s * cb / 2));
            var m = bb * t / (12 * ixSquare) * (6 * cb * ab * ab + 3 * bb * ab * ab - 8 * cb * cb * cb);
            var x0 = -(x + m);
            cw = MiddleLine([(bb, ab / 2 - s * cb), (bb, ab / 2), (0, ab / 2), (0, -ab / 2), (bb, -ab / 2), (bb, -ab / 2 + s * cb)], t).Cw;
            var bw = -(t * x * ab * ab * ab / 12 + t * x * x * x * ab);
            var bf = t / 2 * (Math.Pow(bb - x, 4) - Math.Pow(x, 4)) + t * ab * ab / 4 * (Sq(bb - x) - x * x);
            var bl = 2 * cb * t * Math.Pow(bb - x, 3) + 2.0 / 3 * t * (bb - x) * (hat ? Math.Pow(ab / 2 + cb, 3) - Math.Pow(ab / 2, 3) : Math.Pow(ab / 2, 3) - Math.Pow(ab / 2 - cb, 3));
            f["37"] = x; f["39"] = x0; f["41"] = m; f["42"] = (bw + bf + bl) / (2 * iy) - x0;
            f["22"] = B / 2 - (x + t / 2); f["24"] = x + m;
            f["As2"] = t * (D - 2 * ro + (hat ? al * (lip - ro) : 0)); f["As3"] = 2 * t * (B - ro * (1 + al));
            f["S33Top"] = f["S33Bot"] = f["Z33"] = ix / (D / 2 + (hat ? al * (lip - t) : 0));
            f["S22Left"] = iy / (x + t / 2); f["S22Right"] = iy / (B - t / 2 - x);
            f["Z22"] = Math.Min(f["S22Left"], f["S22Right"]);
        }
        f["Area"] = area; f["J"] = area * t * t / 3; f["I33"] = ix; f["I22"] = iy; f["Cw"] = cw;
        f["R33"] = Math.Sqrt(ix / area); f["R22"] = Math.Sqrt(iy / area);
        Principal(f);
        return f;
        static double Sq(double v) => v * v;
    }

    /// <summary>The principal values SAP2000 keeps after a section's own (fields 48 to 54): the two moments, their radii (the
    /// greater first), the plastic moduli again, and the angle. With no product of inertia the moments are I33 and I22 as they
    /// stand (DA's hats with I22 the greater keep that order, and the greater radius first).</summary>
    static void Principal(Dictionary<string, double> f)
    {
        double i3 = f["I33"], i2 = f["I22"], i23 = f.GetValueOrDefault("47"), area = f["Area"];
        if (i23 == 0)
        {
            f["48"] = i3; f["49"] = i2;
            f["50"] = Math.Sqrt(Math.Max(i3, i2) / area); f["51"] = Math.Sqrt(Math.Min(i3, i2) / area);
        }
        else
        {
            var h = Math.Sqrt((i3 - i2) / 2 * ((i3 - i2) / 2) + i23 * i23);
            f["48"] = (i3 + i2) / 2 + h; f["49"] = (i3 + i2) / 2 - h;
            f["50"] = Math.Sqrt(f["48"] / area); f["51"] = Math.Sqrt(f["49"] / area);
            f["54"] = Math.PI / 2 + 0.5 * Math.Atan2(-2 * i23, i3 - i2);
        }
        f["52"] = f["Z33"]; f["53"] = f["Z22"];
    }

    /// <summary>A thin open section's warping constant about its shear centre, from its middle line as straight pieces of one
    /// thickness: the sectorial area about the centroid, made free of the two bending moments, squared over the area.</summary>
    internal static (double Cw, double X, double Y) MiddleLine(IReadOnlyList<(double X, double Y)> nodes, double t)
    {
        var n = nodes.Count;
        double Length(int i) => Math.Sqrt(Math.Pow(nodes[i + 1].X - nodes[i].X, 2) + Math.Pow(nodes[i + 1].Y - nodes[i].Y, 2));
        double area = 0, cx = 0, cy = 0;
        for (var i = 0; i < n - 1; i++) { var da = Length(i) * t; area += da; cx += da * (nodes[i].X + nodes[i + 1].X) / 2; cy += da * (nodes[i].Y + nodes[i + 1].Y) / 2; }
        cx /= area; cy /= area;
        var x = nodes.Select(p => p.X - cx).ToArray();
        var y = nodes.Select(p => p.Y - cy).ToArray();
        double I(double[] p, double[] q) { double sum = 0; for (var i = 0; i < n - 1; i++) sum += Length(i) * t / 6 * (2 * p[i] * q[i] + p[i] * q[i + 1] + p[i + 1] * q[i] + 2 * p[i + 1] * q[i + 1]); return sum; }
        var w = new double[n];
        for (var i = 0; i < n - 1; i++) w[i + 1] = w[i] + x[i] * y[i + 1] - x[i + 1] * y[i];
        var one = Enumerable.Repeat(1.0, n).ToArray();
        var mean = I(w, one) / area;
        for (var i = 0; i < n; i++) w[i] -= mean;
        double ixx = I(y, y), iyy = I(x, x), ixy = I(x, y), iwx = I(w, x), iwy = I(w, y), det = iyy * ixx - ixy * ixy;
        double a = (iwy * iyy - iwx * ixy) / det, b = (iwy * ixy - iwx * ixx) / det;
        for (var i = 0; i < n; i++) w[i] += -a * y[i] + b * x[i];
        return (I(w, w), cx + a, cy + b);
    }
}
