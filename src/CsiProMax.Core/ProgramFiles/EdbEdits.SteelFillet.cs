using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A steel I's fillet radius (Frame Section Property Definitions - Steel I/Wide Flange, FilletRad), as ETABS 23.2 saved
/// CPM-W with 0.012 in U03 of request 17 (2026-12-06): the radius in field 20 and the properties of the outline with
/// the four fillets drawn as 15° chords. Area, inertia, section and plastic moduli and radii follow that outline to
/// within 1e-15 of ETABS's. A GAP Ahmed accepted (2026-12-06 12:50 UTC, "do it as a gap ... we will fix that after"):
/// the torsion constant takes the fillet's El Darwish-Johnston increase on ETABS's mesh value (0.13% over ETABS on
/// CPM-W), and the shear areas stay those without the fillet (As2 -0.03%, As3 -1.6% against ETABS). The warping
/// constant does not change with the fillet (U03). The outline itself is left out, as AddSteelSection leaves it.
/// </summary>
public sealed partial class EdbEdits
{
    public void SetSteelFillet(string name, double d, double b, double tf, double tw, double r)
    {
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        var section = sections.FirstOrDefault(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no frame section {name}.");
        if (!Is(section, "FrameSection", 19) || section.Items![8].Number != 1) throw Refused($"a fillet radius on frame section {name}, which is not a steel I of the proven format");
        var s = section.Items!;
        double hw = d - 2 * tf;
        if (r < 0 || 2 * r > (b - tw) / 2 + 1e-12 || 2 * r > hw / 2) throw Refused($"a fillet radius of {N(r)} on a steel I of sizes {N(d)} {N(b)} {N(tf)} {N(tw)}");
        var p = FilletOutline(d, b, tf, tw, r);
        var (area, xc, yc, i33, i22, i23) = OutlineProperties(p);
        double z33 = Plastic(p, 1, yc), z22 = Plastic(p, 0, xc);
        var j = IShapeTorsion(d, b, tf, tw) + FilletTorsion(d, b, tf, tw, r) - FilletTorsion(d, b, tf, tw, 0);
        double m = (i33 + i22) / 2, q = Math.Sqrt(Math.Pow((i33 - i22) / 2, 2) + i23 * i23);
        var values = new (int, double)[]
        {
            (20, r), (33, area), (34, area), (35, j), (36, i33), (37, i22), (38, 0), (41, i33 / (d / 2)), (42, i33 / (d / 2)), (43, i22 / (b / 2)), (44, i22 / (b / 2)),
            (45, z33), (46, z22), (47, Math.Sqrt(i33 / area)), (48, Math.Sqrt(i22 / area)), (50, m + q), (51, m - q),
        };
        foreach (var (index, value) in values) if (s[index].Kind == Kind.Double) SetDouble(s[index], value);
        Changed();
    }

    /// <summary>A frame section's fillet radius (field 20), or null when the file has no steel I of that name.</summary>
    public static double? FilletOf(ProgramModel model, string name)
    {
        var x = model.Section(PropertiesSection).Field("FrameSections")?.Items?.FirstOrDefault(v => v.Field("Name")?.Text == name);
        return x is not null && Is(x, "FrameSection", 19) && x.Items![8].Number == 1 ? x.Items[20].Double : null;
    }

    /// <summary>The outline ETABS saved in U03: bottom-left corner at the origin, each fillet a 90° arc in 15° steps.</summary>
    static (double X, double Y)[] FilletOutline(double d, double b, double tf, double tw, double r)
    {
        IEnumerable<(double, double)> Arc(double cx, double cy, double from) =>
            r == 0 ? [(cx, cy)] : Enumerable.Range(0, 7).Select(k => (cx + r * Math.Cos((from + 15 * k) * Math.PI / 180), cy + r * Math.Sin((from + 15 * k) * Math.PI / 180)));
        double right = b / 2 + tw / 2, left = b / 2 - tw / 2;
        return [(0, d), (b, d), (b, d - tf), .. Arc(right + r, d - tf - r, 90), .. Arc(right + r, tf + r, 180), (b, tf), (b, 0), (0, 0), (0, tf),
            .. Arc(left - r, tf + r, 270), .. Arc(left - r, d - tf - r, 0), (0, d - tf)];
    }

    static (double A, double Xc, double Yc, double I33, double I22, double I23) OutlineProperties((double X, double Y)[] p)
    {
        int n = p.Length; double a = 0, sx = 0, sy = 0;
        for (var i = 0; i < n; i++) { var (x0, y0) = p[i]; var (x1, y1) = p[(i + 1) % n]; var c = x0 * y1 - x1 * y0; a += c; sx += (x0 + x1) * c; sy += (y0 + y1) * c; }
        double xc = sx / (3 * a), yc = sy / (3 * a), ixx = 0, iyy = 0, ixy = 0;
        for (var i = 0; i < n; i++)
        {
            double x0 = p[i].X - xc, y0 = p[i].Y - yc, x1 = p[(i + 1) % n].X - xc, y1 = p[(i + 1) % n].Y - yc, c = x0 * y1 - x1 * y0;
            ixx += (y0 * y0 + y0 * y1 + y1 * y1) * c; iyy += (x0 * x0 + x0 * x1 + x1 * x1) * c; ixy += (x0 * y1 + 2 * x0 * y0 + 2 * x1 * y1 + x1 * y0) * c;
        }
        var sign = Math.Sign(a);
        return (Math.Abs(a) / 2, xc, yc, sign * ixx / 12, sign * iyy / 12, sign * ixy / 24);
    }

    /// <summary>Plastic modulus: the outline cut at the centroid line (axis 1 horizontal, 0 vertical), both halves' first moments.</summary>
    static double Plastic((double X, double Y)[] p, int axis, double c)
    {
        double Half(bool above)
        {
            var q = new List<(double X, double Y)>();
            for (var i = 0; i < p.Length; i++)
            {
                var a = p[i]; var b = p[(i + 1) % p.Length];
                double va = axis == 0 ? a.X : a.Y, vb = axis == 0 ? b.X : b.Y;
                bool ina = above ? va >= c : va <= c, inb = above ? vb >= c : vb <= c;
                if (ina) q.Add(a);
                if (ina != inb) { var t = (c - va) / (vb - va); q.Add((a.X + t * (b.X - a.X), a.Y + t * (b.Y - a.Y))); }
            }
            double ar = 0, m = 0;
            for (var i = 0; i < q.Count; i++) { var (x0, y0) = q[i]; var (x1, y1) = q[(i + 1) % q.Count]; var cr = x0 * y1 - x1 * y0; ar += cr; m += (axis == 0 ? x0 + x1 : y0 + y1) * cr; }
            return Math.Abs(m / 6 - ar / 2 * c);
        }
        return Half(true) + Half(false);
    }

    /// <summary>El Darwish-Johnston's torsion constant of a filleted I; only its increase with the fillet is used.</summary>
    static double FilletTorsion(double d, double b, double tf, double tw, double r)
    {
        var j1 = b * tf * tf * tf * (1.0 / 3 - 0.21 * (tf / b) * (1 - Math.Pow(tf, 4) / (12 * Math.Pow(b, 4))));
        var j2 = (d - 2 * tf) * tw * tw * tw / 3;
        double t = Math.Min(tf, tw), big = Math.Max(tf, tw);
        var alpha = t / big * (0.15 + 0.10 * r / big);
        var dd = (Math.Pow(tf + r, 2) + tw * (r + tw / 4)) / (2 * r + tf);
        return 2 * j1 + j2 + 2 * alpha * Math.Pow(dd, 4);
    }
}
