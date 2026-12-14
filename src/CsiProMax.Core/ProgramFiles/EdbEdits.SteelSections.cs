using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// New steel I and pipe frame sections (Ahmed 2026-12-06, the every-button test on his run copy: CPM-W, CPM-PIPE). The
/// run copy has no steel section, so the record is a copy of one of its frame sections given the steel shape's fields as
/// ETABS 23.2 saved CPM-W and CPM-PIPE (T02 of the big test): Shape 1 (I) or 7 (pipe), the sizes in fields 12-19, the
/// outline left out (ETABS saved a steel I with none in sample H01 and draws it again itself), and the properties:
/// area, inertia, section and plastic moduli, radii and the I's warping constant (field 68) in closed form, exact to
/// ETABS's own. The I's torsion constant is ETABS's mesh (IShapeTorsion), equal on all five I sizes of T02 and T04.
/// The shear areas of a steel I (the shear-flow formula, about 1.5% (As2) and 6% (As3) off ETABS on T02/T04) and the
/// torsion constant of a pipe (2I times 0.977387172494036, a ratio fitted to T02/T04) are not ETABS's own rule, and the
/// FR01-FR12 sweep of ETABS 23.2 (2026-12-14) did not give it: Ahmed (2026-12-14 22:48 UTC) withdrew the gap he accepted
/// 2026-12-06, so a new steel I or pipe is refused by name (SteelIShearRefusal, PipeTorsionRefusal). The formulas stay
/// below for when ETABS's rule is known. A section ETABS wrote is read and kept as before.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>Adds a steel I (d, bf, tf, tw; bottom flange the same) or pipe (d, t) of a steel material.</summary>
    public void AddSteelSection(string name, string like, string material, bool pipe, double d, double b, double tf, double tw) =>
        throw Refused($"frame section {name}: {(pipe ? PipeTorsionRefusal : SteelIShearRefusal)}");

    /// <summary>Why a new steel I is not written (Ahmed 2026-12-14): its shear areas are not ETABS's rule.</summary>
    public const string SteelIShearRefusal = "ETABS's shear areas for a steel I are not known exactly"; // ETABS itself

    /// <summary>Why a new steel pipe is not written (Ahmed 2026-12-14): its torsion constant is a fitted ratio.</summary>
    public const string PipeTorsionRefusal = "ETABS's torsion constant for a pipe is not known exactly"; // ETABS itself

    /// <summary>The approximate writer, kept for when ETABS's rule is known; not called.</summary>
    void AddSteelSectionApproximate(string name, string like, string material, bool pipe, double d, double b, double tf, double tw)
    {
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        if (sections.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        var sibling = sections.FirstOrDefault(s => s.Field("Name")?.Text == like) ?? throw new InvalidDataException($"The model has no frame section {like}.");
        if (!Is(sibling, "FrameSection", 19)) throw Refused($"a section like {like}, which is not of the proven format");
        var materials = Model.Section(PropertiesSection).Field("Materials")!.Items!;
        var mi = materials.FindIndex(m => m.Field("Name")?.Text == material);
        if (mi < 0) throw new InvalidDataException($"The model has no material {material}.");
        if (materials[mi].Field("Type")!.Number != SteelType) throw Refused($"a steel section in {material}, which is not a steel");
        if (d <= 0 || tw <= 0 || (!pipe && (b <= 0 || tf <= 0 || 2 * tf >= d || tw >= b)) || (pipe && 2 * tw >= d)) throw Refused($"a steel section of sizes {N(d)} {N(b)} {N(tf)} {N(tw)}");
        var section = Fresh(sibling);
        var s = section.Items!;
        SetText(s[0], name);
        s[FrameSectionMaterial].Number = mi + 1;
        s[8].Number = pipe ? 7 : 1;
        for (var k = 12; k <= 32; k++) if (s[k].Kind == Kind.Double) SetDouble(s[k], 0);
        double area, area2, j, i33, i22, as2, as3, s33, s22, z33, z22, cw = 0;
        if (pipe)
        {
            // T02 CPM-PIPE: 12, 13 the diameter, 14 and 18 the radius, 15 the wall, 16 0.2 and 19 0.02 as ETABS left them.
            foreach (var (k, v) in new[] { (12, d), (13, d), (14, d / 2), (15, tw), (16, 0.19999999999999998), (17, 0.0), (18, d / 2), (19, 0.02) }) SetDouble(s[k], v);
            double di = d - 2 * tw, x = 2 * Math.PI / 32;
            area = Math.PI / 4 * (d * d - di * di);
            area2 = area * Math.Sin(x) / x;
            i33 = i22 = Math.PI / 64 * (Math.Pow(d, 4) - Math.Pow(di, 4));
            j = 2 * i33 * 0.977387172494036;
            as2 = as3 = area / 2;
            s33 = s22 = i33 / (d / 2);
            z33 = z22 = (d * d * d - di * di * di) / 6;
        }
        else
        {
            // T02 CPM-W: 12 depth, 13 and 17 the flange widths, 14 and 18 the flange thicknesses, 15 the web, 16 b - tw + tw
            // (0.2), 19 0.02, as ETABS left them.
            foreach (var (k, v) in new[] { (12, d), (13, b), (14, tf), (15, tw), (16, b), (17, b), (18, tf), (19, 0.02) }) SetDouble(s[k], v);
            var hw = d - 2 * tf;
            area = area2 = 2 * b * tf + hw * tw;
            i33 = (b * d * d * d - (b - tw) * hw * hw * hw) / 12;
            i22 = (2 * tf * b * b * b + hw * tw * tw * tw) / 12;
            j = IShapeTorsion(d, b, tf, tw);
            as2 = ShearFlowArea(d, i33, y => Math.Abs(y) >= d / 2 - tf ? b : tw);
            as3 = ShearFlowArea(b, i22, x => Math.Abs(x) <= tw / 2 ? d : 2 * tf);
            s33 = i33 / (d / 2); s22 = i22 / (b / 2);
            z33 = b * tf * (d - tf) + tw * hw * hw / 4;
            z22 = tf * b * b / 2 + hw * tw * tw / 4;
            cw = tf * b * b * b / 24 * (d - tf) * (d - tf);
        }
        var values = new (int, double)[]
        {
            (33, area), (34, area2), (35, j), (36, i33), (37, i22), (38, 0), (39, as2), (40, as3), (41, s33), (42, s33), (43, s22), (44, s22),
            (45, z33), (46, z22), (47, Math.Sqrt(i33 / area)), (48, Math.Sqrt(i22 / area)), (50, Math.Max(i33, i22)), (51, Math.Min(i33, i22)),
            (52, pipe ? 0 : i33 >= i22 ? 90 : 0), (68, cw),
        };
        foreach (var (index, value) in values) if (s[index].Kind == Kind.Double) SetDouble(s[index], value);
        if (section.Field("Polygons") is { } polygons) polygons.Items = null;
        if (section.Field("Rebars") is { } rebars) { rebars.Items = null; s[90].Number = 0; }
        section.Field("Color")!.Number = NewColour;
        sections.Add(section);
        Changed();
    }

    /// <summary>Shear area by the shear-flow formula As = I^2 / integral of Q^2 / t along the section (exact 5/6 for a
    /// rectangle), with t the width across the section at each place.</summary>
    static double ShearFlowArea(double length, double inertia, Func<double, double> width)
    {
        const int n = 200000;
        var h = length / n;
        var q = new double[n + 1];
        for (var i = n - 1; i >= 0; i--)
        {
            double s0 = -length / 2 + i * h, s1 = s0 + h;
            q[i] = q[i + 1] + (width(s0) * s0 + width(s1) * s1) / 2 * h;
        }
        var energy = 0.0;
        for (var i = 0; i < n; i++)
        {
            double s0 = -length / 2 + i * h, s1 = s0 + h;
            energy += (q[i] * q[i] / width(s0) + q[i + 1] * q[i + 1] / width(s1)) / 2 * h;
        }
        return inertia * inertia / energy;
    }

    /// <summary>The torsion constant of a steel I as ETABS 23.2 works it out: the warping function on a mesh of four-node
    /// rectangles, two by two Gauss points, the element size h = sqrt(A / 400) and each part (half flange outstand, web
    /// thickness, web height between flanges, flange thickness) cut into ceil(length / h). Equal to ETABS on CPM-W and
    /// CPM-I1 to I4 of the big test (T02, T04) to about 1e-10.</summary>
    public static double IShapeTorsion(double d, double b, double tf, double tw) =>
        MeshTorsion([-b / 2, -tw / 2, tw / 2, b / 2], [-d / 2, -d / 2 + tf, d / 2 - tf, d / 2], (x, y) => Math.Abs(y) >= d / 2 - tf || Math.Abs(x) <= tw / 2, 2 * b * tf + (d - 2 * tf) * tw);

    /// <summary>ETABS's mesh for the torsion constant of a section made of rectangles (IShapeTorsion; the steel angle
    /// of V01 too): breaks across x and y between the parts, each part cut into ceil(length / h) with h = sqrt(A / 400),
    /// inside(x, y) saying whether a cell is part of the section; coordinates are taken from the centroid.</summary>
    public static double MeshTorsion(double[] xBreaks, double[] yBreaks, Func<double, double, bool> inside, double area)
    {
        var h = Math.Sqrt(area / 400);
        int Cut(double len) => Math.Max(1, (int)Math.Ceiling(len / h - 1e-9));
        double[] Along(double[] breaks) => breaks.Zip(breaks.Skip(1)).SelectMany((p, i) => Lines(p.First, p.Second, Cut(p.Second - p.First)).Skip(i == 0 ? 0 : 1)).ToArray();
        var (xs, ys) = (Along(xBreaks), Along(yBreaks));
        bool Inside(double x, double y) => inside(x, y);
        // The centroid of the cells (0 for a doubly symmetric section such as the I).
        double cellArea = 0, cx = 0, cy = 0;
        for (var i = 0; i < xs.Length - 1; i++)
            for (var k = 0; k < ys.Length - 1; k++)
                if (Inside((xs[i] + xs[i + 1]) / 2, (ys[k] + ys[k + 1]) / 2))
                {
                    var a = (xs[i + 1] - xs[i]) * (ys[k + 1] - ys[k]);
                    cellArea += a; cx += a * (xs[i] + xs[i + 1]) / 2; cy += a * (ys[k] + ys[k + 1]) / 2;
                }
        (cx, cy) = (cx / cellArea, cy / cellArea);
        if (Math.Abs(cx) < 1e-12 * h && Math.Abs(cy) < 1e-12 * h) (cx, cy) = (0, 0);
        int nx = xs.Length, ny = ys.Length;
        var id = new int[nx, ny];
        for (var i = 0; i < nx; i++) for (var k = 0; k < ny; k++) id[i, k] = -1;
        var elements = new List<(int, int)>();
        var count = 0;
        for (var i = 0; i < nx - 1; i++)
            for (var k = 0; k < ny - 1; k++)
                if (Inside((xs[i] + xs[i + 1]) / 2, (ys[k] + ys[k + 1]) / 2))
                {
                    elements.Add((i, k));
                    foreach (var (a, c) in new[] { (i, k), (i + 1, k), (i + 1, k + 1), (i, k + 1) }) if (id[a, c] < 0) id[a, c] = count++;
                }
        var stiffness = new Dictionary<int, double>[count];
        for (var i = 0; i < count; i++) stiffness[i] = [];
        var load = new double[count];
        double polar = 0, g = 1 / Math.Sqrt(3);
        foreach (var (i, k) in elements)
        {
            double hx = xs[i + 1] - xs[i], hy = ys[k + 1] - ys[k];
            int[] ids = [id[i, k], id[i + 1, k], id[i + 1, k + 1], id[i, k + 1]];
            foreach (var xi in new[] { -g, g })
                foreach (var eta in new[] { -g, g })
                {
                    double[] dx = [-(1 - eta) / 2 / hx, (1 - eta) / 2 / hx, (1 + eta) / 2 / hx, -(1 + eta) / 2 / hx];
                    double[] dy = [-(1 - xi) / 2 / hy, -(1 + xi) / 2 / hy, (1 + xi) / 2 / hy, (1 - xi) / 2 / hy];
                    double x = xs[i] + (1 + xi) / 2 * hx - cx, y = ys[k] + (1 + eta) / 2 * hy - cy, w = hx * hy / 4;
                    polar += (x * x + y * y) * w;
                    for (var p = 0; p < 4; p++)
                    {
                        load[ids[p]] += (dx[p] * y - dy[p] * x) * w;
                        for (var q = 0; q < 4; q++) stiffness[ids[p]][ids[q]] = stiffness[ids[p]].GetValueOrDefault(ids[q]) + (dx[p] * dx[q] + dy[p] * dy[q]) * w;
                    }
                }
        }
        // The warping function is free to within a constant: hold node 0 at zero and solve the rest by conjugate gradients.
        var rows = stiffness.Select(r => r.Where(kv => kv.Key != 0).Select(kv => (kv.Key, kv.Value)).ToArray()).ToArray();
        double[] Mul(double[] v) { var r = new double[count]; for (var i = 1; i < count; i++) { var sum = 0.0; foreach (var (c, val) in rows[i]) sum += val * v[c]; r[i] = sum; } return r; }
        var z = new double[count];
        var res = (double[])load.Clone(); res[0] = 0;
        var dir = (double[])res.Clone();
        var rr = res.Sum(v => v * v);
        for (var it = 0; it < 20 * count && rr > 1e-40; it++)
        {
            var kd = Mul(dir);
            var alpha = rr / dir.Zip(kd, (a, c) => a * c).Sum();
            for (var i = 0; i < count; i++) { z[i] += alpha * dir[i]; res[i] -= alpha * kd[i]; }
            var next = res.Sum(v => v * v);
            for (var i = 0; i < count; i++) dir[i] = res[i] + next / rr * dir[i];
            rr = next;
        }
        var work = 0.0;
        for (var i = 1; i < count; i++) work += z[i] * load[i];
        return polar - work;
    }

    static IEnumerable<double> Lines(double from, double to, int parts) => Enumerable.Range(0, parts + 1).Select(i => i == parts ? to : from + (to - from) * i / parts);
}
