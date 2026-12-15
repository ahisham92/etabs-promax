using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A new steel angle (every-button test 2026-12-06 on Ahmed's run copy: define_frame_shape CPM-ANGLE, refused as "not
/// written into the .EDB yet"), written as ETABS 23.2 saved CPM-ANGLE (0.1 x 0.1 x 0.01) in V01 of the big test
/// (etabs-saves/run-copy/V01-steel-angle.EDB, README-20-V.txt). The record is a copy of a frame section of the file, as
/// AddSteelSection makes a steel I, with shape 4, the sizes in fields 12-19 and the properties worked out the way V01
/// shows them:
/// - area, centroidal inertias, product of inertia (ETABS's sign), principal inertias and angle, section moduli to each
///   face, plastic moduli and radii in closed form, equal to V01 to the last digits;
/// - fields 27 and 28 the centroid's offset from the box centre, fields 29 and 30 the plastic (equal-area) axis's offset
///   (V01 0.0404999476, ETABS finds it by iteration; the closed form gives 0.0405);
/// - the torsion constant by ETABS's own mesh (MeshTorsion, as for the steel I): 6.2159600645e-8, V01 6.2159600645e-8;
/// - the shear areas by the shear-flow formula: within 0.002% of ETABS on V01, up to 1.5% below it with unequal legs
///   (V04-V06; ETABS's own method is not known, as for the steel I);
/// - the warping constant (field 68) tmin^3/36 ((d - tf/2)^3 + (b - tw/2)^3), with the thinner leg's thickness for both
///   legs as ETABS does, exact to V01 and V04-V06;
/// - fields 31 and 32 as the thin-wall shear centre at the legs' crossing (0.3-2.6% from ETABS's own, V01-V06).
/// Unequal legs and thicknesses (every-button test 2026-12-06, request V2, README-21-V2.txt): field 12 is the vertical
/// leg d, 13 the horizontal leg b, 14 and 18 tf (the horizontal leg's thickness), 15 and 16 tw (the vertical leg's).
/// Like AddSteelSection, the outline and bars are left for ETABS to draw again.
/// Refused by name in the save plan since Ahmed 2026-12-14 22:48 UTC (every gap accepted earlier as "not exact" must be
/// identical): the shear areas and fields 31/32 are not ETABS's own, so EdbSave does not call AddSteelAngle (AngleRefusal);
/// an angle ETABS wrote itself is read and kept unchanged.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>Why the Engine does not write a new steel angle: the refusal's own words (EdbSave.cs, the tests).</summary>
    public const string AngleRefusal = "ETABS's shear areas and shear centre for an angle are not known exactly"; // ETABS itself

    /// <summary>Adds a steel angle with a vertical leg d of thickness tw and a horizontal leg b of thickness tf, in a steel material.</summary>
    public void AddSteelAngle(string name, string like, string material, double d, double b, double tf, double tw)
    {
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        if (sections.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        var sibling = sections.FirstOrDefault(s => s.Field("Name")?.Text == like) ?? throw new InvalidDataException($"The model has no frame section {like}.");
        if (!Is(sibling, "FrameSection", 19)) throw Refused($"a section like {like}, which is not of the proven format");
        var materials = Model.Section(PropertiesSection).Field("Materials")!.Items!;
        var mi = materials.FindIndex(m => m.Field("Name")?.Text == material);
        if (mi < 0) throw new InvalidDataException($"The model has no material {material}.");
        if (materials[mi].Field("Type")!.Number != SteelType) throw Refused($"a steel angle in {material}, which is not a steel");
        if (d <= 0 || b <= 0 || tf <= 0 || tw <= 0 || tf >= d || tw >= b) throw Refused($"a steel angle of sizes {N(d)} {N(b)} {N(tf)} {N(tw)}");
        var section = Fresh(sibling);
        var s = section.Items!;
        SetText(s[0], name);
        s[FrameSectionMaterial].Number = mi + 1;
        s[8].Number = 4;
        for (var k = 12; k <= 32; k++) if (s[k].Kind == Kind.Double) SetDouble(s[k], 0);
        // V01, V04-V06: 12 the vertical leg d, 13 the horizontal leg b, 14 and 18 tf, 15 and 16 tw, 17 0, 19 0.02.
        foreach (var (k, v) in new[] { (12, d), (13, b), (14, tf), (15, tw), (16, tw), (17, 0.0), (18, tf), (19, 0.02) }) SetDouble(s[k], v);
        // The heel at the origin: the horizontal leg b x tf along x, the vertical leg tw x (d - tf) above it along y.
        var (bottom, upright) = (b * tf, tw * (d - tf));
        var area = bottom + upright;
        var cx = (bottom * b / 2 + upright * tw / 2) / area;                 // centroid from the heel
        var cy = (bottom * tf / 2 + upright * (tf + (d - tf) / 2)) / area;
        var i33 = b * tf * tf * tf / 12 + bottom * Sq(tf / 2 - cy) + tw * Math.Pow(d - tf, 3) / 12 + upright * Sq(tf + (d - tf) / 2 - cy);
        var i22 = tf * b * b * b / 12 + bottom * Sq(b / 2 - cx) + (d - tf) * tw * tw * tw / 12 + upright * Sq(tw / 2 - cx);
        var i23 = -(bottom * (b / 2 - cx) * (tf / 2 - cy) + upright * (tw / 2 - cx) * (tf + (d - tf) / 2 - cy));   // ETABS's sign (V01-V06 +)
        // The equal-area (plastic) axes from the heel.
        var py = bottom >= area / 2 ? area / 2 / b : tf + (area / 2 - bottom) / tw;
        var px = d * tw >= area / 2 ? area / 2 / d : tw + (area / 2 - d * tw) / tf;
        var z33 = PlasticBands([(0, tf, b), (tf, d, tw)], py);
        var z22 = PlasticBands([(0, tw, d), (tw, b, tf)], px);
        var j = MeshTorsion([0, tw, b], [0, tf, d], (x, y) => x <= tw || y <= tf, area);
        var as2 = ShearFlowAreaFrom(d, i33, cy, y => y < tf ? b : tw);
        var as3 = ShearFlowAreaFrom(b, i22, cx, x => x < tw ? d : tf);
        var (mean, half) = ((i33 + i22) / 2, Math.Sqrt(Sq((i33 - i22) / 2) + i23 * i23));
        // V01 -45, V04 -66.019 (d 0.15, b 0.1), V06 ANG5 with b > d: the major axis's angle less 90 degrees.
        var angle = Math.Atan2(2 * i23, i33 - i22) * 90 / Math.PI - 90;
        // Fields 31 and 32: the thin-wall shear centre at the legs' crossing; ETABS's own value is 0.3-2.6% inside it (V01-V06).
        var values = new (int, double)[]
        {
            (27, b / 2 - cx), (28, -(d / 2 - cy)), (29, b / 2 - px), (30, -(d / 2 - py)), (31, b / 2 - tw / 2), (32, -(d / 2 - tf / 2)),
            (33, area), (34, area), (35, j), (36, i33), (37, i22), (38, i23), (39, as2), (40, as3),
            (41, i33 / (d - cy)), (42, i33 / cy), (43, i22 / cx), (44, i22 / (b - cx)),
            (45, z33), (46, z22), (47, Math.Sqrt(i33 / area)), (48, Math.Sqrt(i22 / area)), (50, mean + half), (51, mean - half),
            (52, angle),
            // Warping: ETABS takes the thinner leg's thickness for both legs (V04-V06 to the last digit; V01 has one thickness).
            (68, Math.Pow(Math.Min(tf, tw), 3) / 36 * (Math.Pow(d - tf / 2, 3) + Math.Pow(b - tw / 2, 3))),
        };
        foreach (var (index, value) in values) if (s[index].Kind == Kind.Double) SetDouble(s[index], value);
        if (section.Field("Polygons") is { } polygons) polygons.Items = null;
        if (section.Field("Rebars") is { } rebars) { rebars.Items = null; s[90].Number = 0; }
        section.Field("Color")!.Number = NewColour;
        sections.Add(section);
        Changed();
    }

    static double Sq(double v) => v * v;

    // The plastic modulus of bands (from, to, width) across one axis about the line at `axis`: the sum of |y - axis| dA.
    static double PlasticBands((double From, double To, double Width)[] bands, double axis)
    {
        static double F(double u) => u * Math.Abs(u) / 2;   // integral of |u| du
        return bands.Sum(b => b.Width * (F(b.To - axis) - F(b.From - axis)));
    }

    /// <summary>Shear area by the shear-flow formula for a section of width width(s) from 0 to length, with its centroid at
    /// centroid (an unsymmetric section such as an angle): As = I^2 / integral of Q^2 / t.</summary>
    static double ShearFlowAreaFrom(double length, double inertia, double centroid, Func<double, double> width)
    {
        const int n = 200000;
        var h = length / n;
        var q = new double[n + 1];
        for (var i = n - 1; i >= 0; i--)
        {
            double s0 = i * h, s1 = s0 + h;
            q[i] = q[i + 1] + (width(s0) * (s0 - centroid) + width(s1) * (s1 - centroid)) / 2 * h;
        }
        var energy = 0.0;
        for (var i = 0; i < n; i++)
            energy += (q[i] * q[i] / width(i * h) + q[i + 1] * q[i + 1] / width((i + 1) * h)) / 2 * h;
        return inertia * inertia / energy;
    }
}
