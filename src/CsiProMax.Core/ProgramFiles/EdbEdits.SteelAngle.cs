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
/// - the shear areas by the shear-flow formula, which on V01 is within 0.002% of ETABS;
/// - the warping constant (field 68) t^3/36 ((b - t/2)^3 + (d - t/2)^3), exact to V01;
/// - fields 31 and 32, which V01 gives as 0.0444794521 and which no closed form here gives exactly, as the thin-wall
///   shear centre at the legs' crossing (0.045, 1.2% from V01).
/// V01 has equal legs of equal thickness, so it does not show which of fields 14-18 is which leg's thickness, nor how
/// the offsets are signed when the legs differ: an angle with unequal legs or thicknesses is refused by name until an
/// ETABS save shows one. Like AddSteelSection, the outline and bars are left for ETABS to draw again.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>Adds a steel angle of equal legs d and equal thickness t in a steel material.</summary>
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
        if (d != b || tf != tw) throw Refused($"steel angle {name} with unequal legs or thicknesses ({N(d)} x {N(b)}, {N(tf)} / {N(tw)}): only an equal angle is proven by an ETABS save (V01)");
        var t = tw;
        if (d <= 0 || t <= 0 || t >= d) throw Refused($"a steel angle of sizes {N(d)} {N(t)}");
        var section = Fresh(sibling);
        var s = section.Items!;
        SetText(s[0], name);
        s[FrameSectionMaterial].Number = mi + 1;
        s[8].Number = 4;
        for (var k = 12; k <= 32; k++) if (s[k].Kind == Kind.Double) SetDouble(s[k], 0);
        // V01: 12 and 13 the legs, 14, 15, 16 and 18 the thickness, 17 0, 19 0.02 as ETABS left them.
        foreach (var (k, v) in new[] { (12, d), (13, d), (14, t), (15, t), (16, t), (17, 0.0), (18, t), (19, 0.02) }) SetDouble(s[k], v);
        // One leg along each axis from the heel; both the same, so one set of numbers serves both axes.
        var area = 2 * d * t - t * t;
        var c = (d * t * t / 2 + (d - t) * t * (t + (d - t) / 2)) / area;                // centroid from the heel
        var inertia = t * d * d * d / 12 + t * d * (d / 2 - c) * (d / 2 - c) + (d - t) * t * t * t / 12 + (d - t) * t * (t / 2 - c) * (t / 2 - c);
        var product = -(d * t * (t / 2 - c) * (d / 2 - c) + (d - t) * t * (t + (d - t) / 2 - c) * (t / 2 - c));   // ETABS's sign (V01 +)
        var plastic = d * t >= area / 2 ? area / 2 / d : t + (area / 2 - d * t) / t;  // equal-area axis from the heel
        // Plastic modulus about the equal-area axis parallel to a leg.
        var z = PlasticBands([(0, t, d), (t, d, t)], plastic);
        var j = MeshTorsion([0, t, d], [0, t, d], (x, y) => x <= t || y <= t, area);
        var shear = ShearFlowAreaFrom(d, inertia, c, y => y < t ? d : t);
        var major = inertia + Math.Abs(product); var minor = inertia - Math.Abs(product);
        var shearCentre = d / 2 - t / 2;
        var values = new (int, double)[]
        {
            (27, d / 2 - c), (28, -(d / 2 - c)), (29, d / 2 - plastic), (30, -(d / 2 - plastic)), (31, shearCentre), (32, -shearCentre),
            (33, area), (34, area), (35, j), (36, inertia), (37, inertia), (38, product), (39, shear), (40, shear),
            (41, inertia / (d - c)), (42, inertia / c), (43, inertia / c), (44, inertia / (d - c)),
            (45, z), (46, z), (47, Math.Sqrt(inertia / area)), (48, Math.Sqrt(inertia / area)), (50, major), (51, minor),
            (52, product > 0 ? -45 : 45), (68, t * t * t / 36 * 2 * Math.Pow(d - t / 2, 3)),
        };
        foreach (var (index, value) in values) if (s[index].Kind == Kind.Double) SetDouble(s[index], value);
        if (section.Field("Polygons") is { } polygons) polygons.Items = null;
        if (section.Field("Rebars") is { } rebars) { rebars.Items = null; s[90].Number = 0; }
        section.Field("Color")!.Number = NewColour;
        sections.Add(section);
        Changed();
    }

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
