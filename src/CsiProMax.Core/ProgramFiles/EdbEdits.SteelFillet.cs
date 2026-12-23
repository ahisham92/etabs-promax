using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A steel I's fillet radius (Frame Section Property Definitions - Steel I/Wide Flange, FilletRad), as ETABS 23.2 saved
/// CPM-W with 0.012 in U03 of request 17 (2026-12-06): the radius in field 20 and the properties of the outline with
/// the four fillets drawn as 15° chords. Area, inertia, section and plastic moduli and radii follow that outline to
/// within 1e-13 of ETABS's (FilletValues). ETABS's rule for the torsion constant and the shear areas with a fillet is
/// not known exactly, and every value must be identical (Ahmed 2026-12-14 22:48 UTC, 2026-12-22: "it should be
/// matched"), so those come from ETABS's own: the IF lines (metres) and IFM lines (millimetres) of
/// Seeds/sections-metres-etabs.txt, the rolled sizes ETABS 23.2 made with their radii in SWEEP16. For a size it was
/// not seen to make they come from FilletByRule, and the save says "not proven" (Ahmed 2026-12-23).
/// The warping constant does not change with the fillet (U03).
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>Why a fillet radius is not proven (EdbSave.DefinitionNotes.cs, the tests).</summary>
    public const string FilletRefusal = "fillet radius: ETABS was not seen to make this size with this radius, and its J/As2/As3 rule is not known exactly"; // ETABS itself

    /// <summary>ETABS's own values, by record field, for a steel I with this fillet radius in a model whose length unit is
    /// <paramref name="lengthM"/> metres; null when it was not seen to make it.</summary>
    static (int Field, double Value)[]? FilletSize(double lengthM, double d, double b, double tf, double tw, double r) =>
        lengthM == 1 ? MetreSize("IF", d, b, tf, tw, r)
        : ByRule(lengthM) ? MetreSize("IFM", d / 1000, b / 1000, tf / 1000, tw / 1000, r / 1000)
        : null;

    /// <summary>Whether the fillet radius can be written with ETABS's own values.</summary>
    public static bool FilletKnown(double lengthM, double d, double b, double tf, double tw, double r) => FilletSize(lengthM, d, b, tf, tw, r) is not null;

    /// <summary>
    /// J, As2 and As3 of a steel I with a fillet radius ETABS was not seen to make. The shear areas are OutlineShearArea's on the
    /// filleted outline: on the 372 sizes of SWEEP16 in mm As2 is ETABS's own on 328 and within 1.2% on the rest, As3 on 261
    /// and within 0.04%. J is the plain I's (IShapeTorsion) and what the fillets add, tf^4 times a polynomial in r/tf and tw/tf
    /// fitted to these and the 84 of SWEEP17 (within 1.3%, within 0.1% on 95 of 100; at a radius of 3 mm or less ETABS's own
    /// J can be up to 8% under it). On SWEEP17's 84 As2 is within 0.8% and As3 within 1.7%. Worked out in mm, with the arcs' points rounded to
    /// 1e-10: an arc's end a hair off the flange's line otherwise cuts into other triangles.
    /// </summary>
    static (int Field, double Value)[] FilletByRule(double lengthM, double d, double b, double tf, double tw, double r)
    {
        var mm = lengthM * 1000;
        (d, b, tf, tw, r) = (d * mm, b * mm, tf * mm, tw * mm, r * mm);
        var outline = FilletOutline(d, b, tf, tw, r).Select(p => (Math.Round(p.X, 10), Math.Round(p.Y, 10))).ToArray();
        var (_, _, _, i33, i22, _) = OutlineProperties(outline);
        double x = r / tf, y = tw / tf;
        var added = x * (0.54797 + y * (-1.3843 + y * 1.4406))
            + x * x * (-0.61651 + y * (4.8555 + y * -2.958))
            + x * x * x * (0.88324 + y * (-2.5908 + y * 2.1983))
            + x * x * x * x * (-0.13495 + y * (0.64944 + y * -0.54544));
        return [(35, (IShapeTorsion(d, b, tf, tw) + added * Math.Pow(tf, 4)) / Math.Pow(mm, 4)), (39, OutlineShearArea(outline, false, i33) / (mm * mm)), (40, OutlineShearArea(outline, true, i22) / (mm * mm)), (52, -90)];
    }

    /// <summary>Gives a steel I its fillet radius, with ETABS's own values for the size where it was seen to make it.</summary>
    /// <param name="lengthM">The model's length unit in metres; read from the file's own mesh size when not given.</param>
    public void SetSteelFillet(string name, double d, double b, double tf, double tw, double r, double? lengthM = null)
    {
        if (!(r > 0) || r > (b - tw) / 2 || r > d / 2 - tf) throw Refused($"frame section {name}: a fillet radius of {N(r)}, which does not fit between its web and flanges");
        var unit = lengthM ?? Math.Round(MillimetresPerUnit(), 9) / 1000;
        var own = FilletSize(unit, d, b, tf, tw, r) ?? FilletByRule(unit, d, b, tf, tw, r);
        var section = Model.Section(PropertiesSection).Field("FrameSections")?.Items?.FirstOrDefault(v => v.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no frame section {name}.");
        if (!Is(section, "FrameSection", 19) || section.Items![8].Number != 1) throw Refused($"a fillet radius on {name}, which is not a steel I of the proven format");
        foreach (var (field, value) in FilletValues(d, b, tf, tw, r).Concat(own)) SetDouble(section.Items[field], value);
        if (section.Field("Polygons") is { } polygons) polygons.Items = null; // drawn again by ETABS, as a new section's
        Changed();
    }

    /// <summary>The fields of a steel I with fillets that are ETABS's own to 1e-13 (U03): 20 the radius, 33/34 area,
    /// 36/37 inertia, 41-44 section moduli, 45/46 plastic moduli, 47/48 radii of gyration, 50/51 principal inertia.
    /// J (35) and the shear areas (39, 40) are not among them: those are ETABS's own (FilletSize).</summary>
    public static (int Field, double Value)[] FilletValues(double d, double b, double tf, double tw, double r)
    {
        var p = FilletOutline(d, b, tf, tw, r);
        var (area, xc, yc, i33, i22, i23) = OutlineProperties(p);
        double z33 = Plastic(p, 1, yc), z22 = Plastic(p, 0, xc);
        double m = (i33 + i22) / 2, q = Math.Sqrt(Math.Pow((i33 - i22) / 2, 2) + i23 * i23);
        return
        [
            (20, r), (33, area), (34, area), (36, i33), (37, i22), (38, 0), (41, i33 / (d / 2)), (42, i33 / (d / 2)), (43, i22 / (b / 2)), (44, i22 / (b / 2)),
            (45, z33), (46, z22), (47, Math.Sqrt(i33 / area)), (48, Math.Sqrt(i22 / area)), (50, m + q), (51, m - q),
        ];
    }

    /// <summary>A frame section's fillet radius (field 20, 21 in SAFE 20.1's), or null when the file has no steel I of that name.</summary>
    public static double? FilletOf(ProgramModel model, string name)
    {
        var x = model.Section(PropertiesSection).Field("FrameSections")?.Items?.FirstOrDefault(v => v.Field("Name")?.Text == name);
        return x is null || x.Items![8].Number != 1 ? null : Is(x, "FrameSection", 19) ? x.Items[20].Double : Is(x, "FrameSection", 14) ? x.Items[21].Double : null; // one place later in SAFE 20.1's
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
}
