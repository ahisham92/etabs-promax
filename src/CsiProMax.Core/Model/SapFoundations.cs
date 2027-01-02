using System.Globalization;
using System.Text;
using CsiProMax.CsiTables;
using CsiProMax.S2k;

namespace CsiProMax.Model;

/// <summary>
/// SAP2000 26.3's Draw > Draw Isolated Foundation and Draw > Draw Strip Foundation. Each footing becomes the analysis objects
/// SAP2000 generates for it, since SAP2000's .$2k keeps only those: its foundation property and assembly tables are
/// written with no rows. The objects are:
/// <list type="bullet">
/// <item>a mesh of thin shells "T&lt;thickness&gt;" at half the thickness below the joint clicked;</item>
/// <item>compression-only area springs of the first soil layer's Ks under every shell and on its outer edges;</item>
/// <item>four rigid-ended spider frames FOUND_RECT-n, half the thickness square, from each column point to the next mesh points;</item>
/// <item>a link FFIX-1, stiff in all six directions, from the joint clicked down to the column point.</item>
/// </list>
/// All of it was read from SAP2000 26.3's own files on Ahmed's PC (2026-12-04, pc-captures/sap2000-objects/part1 02b and 02c,
/// part3 02-04, foundation-analysis.md), not from memory. The objects are written as SAP2000's tables beside the model's
/// own and read back, so the Engine holds them exactly as it would after opening SAP2000's file.
/// Lengths are in the model's units.
/// </summary>
public static class SapFoundations
{
    /// <summary>An Isolated Footing property (Define > Foundation Properties): its total length and width, thickness,
    /// largest mesh size, material and the Ks of its first soil layer. The defaults of SAP2000 26.3's form in kN and m are
    /// Lx 4, Ly 4, T 1, Max Mesh Size 1, 4000Psi, and layers 2 m Ks 18000 and 2 m Ks 36000 (pictures A0a, A0b).</summary>
    public sealed record Isolated(string Material, double Lx, double Ly, double Thickness, double MeshSize, double Ks);

    /// <summary>A Combined Footing property, which Draw Strip Foundation draws: total width Ly, left and right
    /// cantilevers L1 and L2, thickness, largest mesh size, material and the first soil layer's Ks. SAP2000 26.3's
    /// defaults in kN and m are Ly 4.5, L1 2.5, L2 2.5, T 1, Max Mesh Size 1 (pictures B0a, B0b). The spacing S is
    /// "Set at column points": it is the distance between the points clicked.</summary>
    public sealed record Strip(string Material, double Ly, double L1, double L2, double Thickness, double MeshSize, double Ks);

    private static string N(double v) => CsiTableText.Number(Math.Round(v, 9));

    /// <summary>The parts each side of a column is meshed into: at least 2, and none longer than the mesh size
    /// (part 3: a 3 m by 2 m footing with a 1 m mesh has 2 parts each side in both directions; part 1: a 2.5 m cantilever
    /// has 3 parts).</summary>
    private static int Parts(double length, double mesh, int least) => Math.Max(least, (int)Math.Ceiling(length / mesh - 1e-9));

    /// <summary>Draws isolated footings at the points clicked ([x, y, z]; each a joint, or a new joint where there is
    /// none), turned <paramref name="rotation"/> degrees about global Z. Answers the model with them, and what was made.</summary>
    public static (StructuralModel Model, string Said) DrawIsolated(StructuralModel m, IReadOnlyList<double[]> at, Isolated f, double rotation = 0, string? property = null)
    {
        Check(f.Lx, "Total Length, Lx"); Check(f.Ly, "Total Width, Ly"); Check(f.Thickness, "Thickness, T"); Check(f.MeshSize, "Max Mesh Size"); Check(f.Ks, "Ks of the first soil layer");
        if (at.Count == 0) throw new ArgumentException("Click the joint (or point) each isolated footing goes at.");
        var written = S2kWriter.Write(m).Text;
        var s = new SapSheet(written);
        var tol = Tolerance(m);
        var made = new Made();
        var a = rotation * Math.PI / 180;
        var (u, v) = ((Math.Cos(a), Math.Sin(a)), (-Math.Sin(a), Math.Cos(a)));
        // The joints clicked first, then each footing's joints in turn (part 1: the joints at the clicks were numbered before
        // the column points).
        var had = s.Joints.Keys.ToHashSet(StringComparer.Ordinal);
        var clicked = at.Select(p => s.JointAt(p, tol) ?? s.Joint(p)).ToList();
        for (var i = 0; i < at.Count; i++)
        {
            int nx = Parts(f.Lx / 2, f.MeshSize, 2), ny = Parts(f.Ly / 2, f.MeshSize, 2);
            var xs = Enumerable.Range(0, 2 * nx + 1).Select(k => -f.Lx / 2 + k * f.Lx / (2 * nx)).ToArray();
            var ys = Enumerable.Range(0, 2 * ny + 1).Select(k => -f.Ly / 2 + k * f.Ly / (2 * ny)).ToArray();
            Footing(s, made, at[i], clicked[i], [nx], xs, ys, u, v, f.Thickness, f.Material, f.Ks, tol, strip: false);
            made.Close("Isolated Footing", property, rotation, [clicked[i]], had.Contains(clicked[i]));
            had.Add(clicked[i]);
        }
        var now = Read(m, s.Text(written));
        SapFoundationAssemblies.Drawn(m, now, made.Assemblies);
        return (now, $"{at.Count} isolated footing{(at.Count == 1 ? "" : "s")}: {made}");
    }

    /// <summary>Draws a strip foundation through the points clicked in order: the column points along one straight line.
    /// A point off the line of the first two ends the strip, as SAP2000 26.3 drew only A1 to B1 of clicks A1, B1, B3
    /// (part 3, 04). Answers the model with it, and what was made.</summary>
    public static (StructuralModel Model, string Said) DrawStrip(StructuralModel m, IReadOnlyList<double[]> points, Strip f, string? property = null)
    {
        Check(f.Ly, "Total Width, Ly"); Check(f.Thickness, "Thickness, T"); Check(f.MeshSize, "Max Mesh Size"); Check(f.Ks, "Ks of the first soil layer");
        if (f.L1 < 0 || f.L2 < 0) throw new ArgumentException("The cantilevers L1 and L2 are 0 or more.");
        if (points.Count < 2) throw new ArgumentException("A strip foundation runs through two points at least: click its column points in order.");
        var tol = Tolerance(m);
        var d = new[] { points[1][0] - points[0][0], points[1][1] - points[0][1] };
        var len = Math.Sqrt(d[0] * d[0] + d[1] * d[1]);
        if (len <= tol || Math.Abs(points[1][2] - points[0][2]) > tol) throw new ArgumentException("A strip foundation's first two points are two different points at one level.");
        var u = (d[0] / len, d[1] / len);
        var v = (-u.Item2, u.Item1);
        var along = new List<double> { 0 };
        var used = new List<double[]> { points[0] };
        var said = "";
        for (var i = 1; i < points.Count; i++)
        {
            double dx = points[i][0] - points[0][0], dy = points[i][1] - points[0][1];
            var t = dx * u.Item1 + dy * u.Item2;
            var off = -dx * u.Item2 + dy * u.Item1;
            if (Math.Abs(off) > tol || Math.Abs(points[i][2] - points[0][2]) > tol || t <= along[^1] + tol)
            {
                said = $" Point {i + 1} is off the strip's line, so the strip ends at point {i}, as SAP2000 draws it.";
                break;
            }
            along.Add(t);
            used.Add(points[i]);
        }
        var written = S2kWriter.Write(m).Text;
        var s = new SapSheet(written);
        var made = new Made();
        var clicked = used.Select(p => s.JointAt(p, tol) ?? s.Joint(p)).ToList();
        // Along the strip: the left cantilever, each span and the right cantilever in parts no longer than the mesh size
        // (part 1: 2.5 m in 3 parts, 8 m in 8); across: each half in at least 2 (4.5 m: 3 parts each side of 0.75 m).
        var xs = new List<double>();
        void Run(double from, double to, int least)
        {
            var n = Parts(to - from, f.MeshSize, least);
            for (var k = xs.Count == 0 ? 0 : 1; k <= n; k++) xs.Add(from + (to - from) * k / n);
        }
        if (f.L1 > tol) Run(-f.L1, 0, 1); else xs.Add(0);
        for (var i = 1; i < along.Count; i++) Run(along[i - 1], along[i], 1);
        if (f.L2 > tol) Run(along[^1], along[^1] + f.L2, 1);
        var ny = Parts(f.Ly / 2, f.MeshSize, 2);
        var ys = Enumerable.Range(0, 2 * ny + 1).Select(k => -f.Ly / 2 + k * f.Ly / (2 * ny)).ToArray();
        var columns = along.Select(t => xs.FindIndex(x => Math.Abs(x - t) <= 1e-9)).ToList();
        Footing(s, made, used[0], null, columns, [.. xs], ys, u, v, f.Thickness, f.Material, f.Ks, tol, strip: true, clicked: clicked, columnPoints: used);
        made.Close("Combined Footing", property, 0, clicked, true);
        var now = Read(m, s.Text(written));
        SapFoundationAssemblies.Drawn(m, now, made.Assemblies);
        return (now, $"a strip foundation through {used.Count} points: {made}{said}");
    }

    private sealed class Made
    {
        public int Joints, Areas, Springs, Frames, Links;
        public readonly List<string> JointNames = [], AreaNames = [], FrameNames = [], LinkNames = [];
        public readonly List<Dictionary<string, string>> Assemblies = [];

        /// <summary>One footing done: with a property it is a foundation assembly. A joint made for the click is the first of its objects,
        /// one that was there already is not among them (FNASM1 and FNASM2 of sap2000-objects part 3).</summary>
        public void Close(string type, string? property, double rotation, IReadOnlyList<string> points, bool there)
        {
            static string All(IEnumerable<string> names) => string.Join('\t', names);
            if (!string.IsNullOrEmpty(property))
                Assemblies.Add(new(StringComparer.Ordinal)
                {
                    ["Property"] = property, ["Type"] = type, ["Rotation"] = CsiTableText.Number(rotation), ["Points"] = All(points),
                    ["Joints"] = All(there ? JointNames : points.Concat(JointNames)), ["Frames"] = All(FrameNames), ["Areas"] = All(AreaNames), ["Links"] = All(LinkNames),
                });
            JointNames.Clear(); AreaNames.Clear(); FrameNames.Clear(); LinkNames.Clear();
        }

        public override string ToString() => $"{N(Areas, "area")}, {N(Springs, "area spring")}, {N(Frames, "frame")}, {N(Links, "link")} and {N(Joints, "joint")}";
        private static string N(int n, string what) => $"{n} {what}{(n == 1 ? "" : "s")}";
    }

    private static void Check(double v, string what)
    {
        if (!double.IsFinite(v) || v <= 0) throw new ArgumentException($"{what} is more than 0.");
    }

    internal static double Tolerance(StructuralModel m) => 1e-4 / (ModelUnits.LengthM(m.Units.Length) ?? 1);

    /// <summary>One footing's objects. The mesh's x values run along u from the origin (the first column point), its y
    /// values along v; columns are the x indexes of the column points (one, the middle, for an isolated footing).</summary>
    private static void Footing(SapSheet s, Made made, double[] origin, string? clickedJoint, List<int> columns, double[] xs, double[] ys,
        (double, double) u, (double, double) v, double thickness, string material, double ks, double tolerance, bool strip,
        List<string>? clicked = null, List<double[]>? columnPoints = null)
    {
        if (!strip) columns = [xs.Length / 2];
        var jy = ys.Length / 2;
        var z = origin[2] - thickness / 2;
        double[] P(int i, int j) => [origin[0] + xs[i] * u.Item1 + ys[j] * v.Item1, origin[1] + xs[i] * u.Item2 + ys[j] * v.Item2, z];
        var node = new Dictionary<(int, int), string>();
        string At(int i, int j)
        {
            if (node.TryGetValue((i, j), out var n)) return n;
            // A footing drawn where another one is goes on its joints: a joint has one place (one-file test, 2027-01-02).
            n = s.JointAt(P(i, j), tolerance);
            if (n is null) { n = s.Joint(P(i, j)); made.Joints++; made.JointNames.Add(n); }
            return node[(i, j)] = n;
        }

        // The area section T<thickness> (part 3: T0.6, T0.8), made once.
        var section = "T" + CsiTableText.Number(thickness);
        if (!s.Rows("AREA SECTION PROPERTIES").Any(r => r.GetValueOrDefault("Section") == section) && !s.Added.Any(a => a.Table == "AREA SECTION PROPERTIES" && a.Row[0].Item2 == section))
        {
            var t = CsiTableText.Number(thickness);
            s.Add("AREA SECTION PROPERTIES", ("Section", section), ("Material", material), ("MatAngle", "0"), ("AreaType", "Shell"), ("Type", "Shell-Thin"), ("DrillDOF", "Yes"),
                ("Thickness", t), ("BendThick", t), ("Color", "Cyan"), ("F11Mod", "1"), ("F22Mod", "1"), ("F12Mod", "1"), ("M11Mod", "1"), ("M22Mod", "1"), ("M12Mod", "1"),
                ("V13Mod", "1"), ("V23Mod", "1"), ("MMod", "1"), ("WMod", "1"));
            s.Add("AREA SECTION PROPERTY - TIME DEPENDENT", ("Section", section), ("TypeSize", "Auto"), ("AutoSFSize", "1"));
            s.Add("AREA SECTION PROPERTY DESIGN PARAMETERS", ("Section", section), ("RebarMat", "None"), ("RebarOpt", "Default"));
        }

        // The spider frames' section: a square half the footing's thickness (part 1: T 1 gave 0.5; part 3: T 0.6 gave 0.3,
        // T 0.8 gave 0.4), named FOUND_RECT-n by the next number; one of the same size is used again.
        var side = thickness / 2;
        string? spider = null;
        var maxRect = 0;
        foreach (var r in s.Rows("FRAME SECTION PROPERTIES 01 - GENERAL").Select(r => (Name: r.GetValueOrDefault("SectionName") ?? "", T3: r.GetValueOrDefault("t3"), T2: r.GetValueOrDefault("t2")))
            .Concat(s.Added.Where(a => a.Table == "FRAME SECTION PROPERTIES 01 - GENERAL").Select(a => (Name: a.Row[0].Item2, T3: (string?)a.Row[3].Item2, T2: (string?)a.Row[4].Item2))))
        {
            if (!r.Name.StartsWith("FOUND_RECT-", StringComparison.Ordinal)) continue;
            if (int.TryParse(r.Name["FOUND_RECT-".Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var k)) maxRect = Math.Max(maxRect, k);
            if (r.T3 == CsiTableText.Number(side) && r.T2 == CsiTableText.Number(side)) spider = r.Name;
        }
        if (spider is null)
        {
            spider = "FOUND_RECT-" + (maxRect + 1).ToString(CultureInfo.InvariantCulture);
            var p = S2kWriter.Rectangle(side, side);
            s.Add("FRAME SECTION PROPERTIES 01 - GENERAL", ("SectionName", spider), ("Material", material), ("Shape", "Rectangular"), ("t3", CsiTableText.Number(side)), ("t2", CsiTableText.Number(side)),
                ("Area", CsiTableText.Number(p.A)), ("TorsConst", CsiTableText.Number(p.J)), ("I33", CsiTableText.Number(p.I33)), ("I22", CsiTableText.Number(p.I22)), ("I23", "0"), ("AS2", CsiTableText.Number(p.As2)), ("AS3", CsiTableText.Number(p.As3)), ("S33Top", CsiTableText.Number(p.S33)), ("S33Bot", CsiTableText.Number(p.S33)),
                ("S22Left", CsiTableText.Number(p.S22)), ("S22Right", CsiTableText.Number(p.S22)), ("Z33", CsiTableText.Number(p.Z33)), ("Z22", CsiTableText.Number(p.Z22)), ("R33", CsiTableText.Number(Math.Sqrt(p.I33 / p.A))), ("R22", CsiTableText.Number(Math.Sqrt(p.I22 / p.A))),
                ("CGOffset3", "0"), ("CGOffset2", "0"), ("EccV2", "0"), ("EccV3", "0"), ("Cw", "0"), ("Color", "Red"), ("FromFile", "No"),
                ("AMod", "1"), ("A2Mod", "1"), ("A3Mod", "1"), ("JMod", "1"), ("I2Mod", "1"), ("I3Mod", "1"), ("MMod", "1"), ("WMod", "1"));
            s.Add("FRAME SECTION PROPERTIES 02 - CONCRETE COLUMN", ("SectionName", spider), ("RebarMatL", "A615Gr60"), ("RebarMatC", "A615Gr60"), ("ReinfConfig", "Rectangular"), ("LatReinf", "Ties"),
                ("Cover", "0.04"), ("NumBars3Dir", "3"), ("NumBars2Dir", "3"), ("BarSizeL", "#9"), ("BarSizeC", "#4"), ("SpacingC", "0.15"), ("NumCBars2", "3"), ("NumCBars3", "3"), ("ReinfType", "Design"));
            s.Add("FRAME SECTION PROPERTIES 13 - TIME DEPENDENT", ("SectionName", spider), ("TypeSize", "Auto"), ("AutoSFSize", "1"));
        }

        // The link property FFIX-1: linear, 1e11 in all six directions (part 1, 02b).
        if (!s.Rows("LINK PROPERTY DEFINITIONS 01 - GENERAL").Any(r => r.GetValueOrDefault("Link") == "FFIX-1") && !s.Added.Any(a => a.Table == "LINK PROPERTY DEFINITIONS 01 - GENERAL"))
        {
            s.Add("LINK PROPERTY DEFINITIONS 01 - GENERAL", ("Link", "FFIX-1"), ("LinkType", "Linear"), ("Mass", "0"), ("Weight", "0"), ("RotInert1", "0"), ("RotInert2", "0"), ("RotInert3", "0"),
                ("DefLength", "1"), ("DefArea", "1"), ("PDM2I", "0"), ("PDM2J", "0"), ("PDM3I", "0"), ("PDM3J", "0"), ("StiffDFact", "1"), ("Color", "Gray8Dark"));
            foreach (var dof in new[] { "U1", "U2", "U3" })
                s.Add("LINK PROPERTY DEFINITIONS 02 - LINEAR", dof == "U1"
                    ? [("Link", "FFIX-1"), ("DOF", dof), ("Fixed", "No"), ("TransKE", "100000000000"), ("TransCE", "0")]
                    : [("Link", "FFIX-1"), ("DOF", dof), ("Fixed", "No"), ("TransKE", "100000000000"), ("TransCE", "0"), ("DJ", "0")]);
            foreach (var dof in new[] { "R1", "R2", "R3" })
                s.Add("LINK PROPERTY DEFINITIONS 02 - LINEAR", ("Link", "FFIX-1"), ("DOF", dof), ("Fixed", "No"), ("RotKE", "100000000000"), ("RotCE", "0"));
        }

        // Joints in SAP2000's order: the column points, then each one's four spider ends (-u, +u, -v, +v), then the mesh
        // corners as the areas first use them.
        var centres = columns.Select(c => At(c, jy)).ToList();
        var frames = new List<string>();
        var areas = new List<string>();
        foreach (var c in columns)
            foreach (var (i, j) in new[] { (c - 1, jy), (c + 1, jy), (c, jy - 1), (c, jy + 1) })
            {
                if (i < 0 || i >= xs.Length) continue;
                var end = At(i, j);
                var name = s.Next("frame", "CONNECTIVITY - FRAME", "Frame");
                frames.Add(name); made.Frames++; made.FrameNames.Add(name);
                s.Add("CONNECTIVITY - FRAME", ("Frame", name), ("JointI", node[(c, jy)]), ("JointJ", end), ("IsCurved", "No"));
                s.Add("FRAME SECTION ASSIGNMENTS", ("Frame", name), ("AutoSelect", "N.A."), ("AnalSect", spider), ("MatProp", "Default"));
                s.Add("FRAME RELEASE ASSIGNMENTS 1 - GENERAL", ("Frame", name), ("PI", "No"), ("V2I", "No"), ("V3I", "No"), ("TI", "No"), ("M2I", "No"), ("M3I", "No"),
                    ("PJ", "Yes"), ("V2J", "Yes"), ("V3J", "No"), ("TJ", "Yes"), ("M2J", "Yes"), ("M3J", "Yes"));
                s.Add("FRAME OFFSET ALONG LENGTH ASSIGNMENTS", ("Frame", name), ("Type", "User"), ("LengthI", "0"), ("LengthJ", "0"), ("RigidFactor", "0.5"));
                s.Add("FRAME AUTO MESH ASSIGNMENTS", ("Frame", name), ("AutoMesh", "Yes"), ("AtJoints", "No"), ("AtFrames", "No"), ("NumSegments", "6"), ("MaxLength", "0"), ("MaxDegrees", "0"));
                s.Add("FRAME OUTPUT STATION ASSIGNMENTS", ("Frame", name), ("StationType", "MaxStaSpcg"), ("MaxStaSpcg", "0.5"), ("AddAtElmInt", "Yes"), ("AddAtPtLoad", "Yes"));
                s.Add("FRAME DESIGN PROCEDURES", ("Frame", name), ("DesignProc", "From Material"));
                s.Add("FRAME LOAD TRANSFER OPTIONS", ("Frame", name), ("Transfer", "Yes"));
            }

        // The shells: x columns in turn, each up its y rows; corners counter-clockwise from the low corner. Every shell
        // gets the footing's section and a bottom spring, the outer ones a spring on each outer edge (face n runs from
        // corner n to corner n + 1). SAP2000 26.3 gives the second shell of an isolated footing the model's first area
        // section and no springs (part 1 area 4, part 3 area 2); the Engine gives it the footing's, as every other shell.
        int last = xs.Length - 1, top = ys.Length - 1;
        for (var i = 0; i < last; i++)
            for (var j = 0; j < top; j++)
            {
                var corners = new[] { At(i, j), At(i + 1, j), At(i + 1, j + 1), At(i, j + 1) };
                var name = s.Next("area", "CONNECTIVITY - AREA", "Area");
                areas.Add(name); made.Areas++; made.AreaNames.Add(name);
                s.Add("CONNECTIVITY - AREA", ("Area", name), ("Joint1", corners[0]), ("Joint2", corners[1]), ("Joint3", corners[2]), ("Joint4", corners[3]));
                s.Add("AREA SECTION ASSIGNMENTS", ("Area", name), ("Section", section), ("MatProp", "Default"));
                s.Add("AREA DESIGN PROCEDURES", ("Area", name), ("DesignProc", "Concrete Shell Design"));
                var faces = new List<string> { "Bottom" };
                if (j == 0) faces.Add("1");
                if (i == last - 1) faces.Add("2");
                if (j == top - 1) faces.Add("3");
                if (i == 0) faces.Add("4");
                foreach (var face in faces)
                {
                    s.Add("AREA SPRING ASSIGNMENTS", ("Area", name), ("Type", "Simple"), ("Stiffness", CsiTableText.Number(ks)), ("SimpleType", "Compression Only"), ("Face", face),
                        ("Dir1Type", "Normal To Face"), ("NormalDir", "Inward"));
                    made.Springs++;
                }
            }

        // A link from each joint clicked down to its column point.
        var tops = strip ? clicked! : [clickedJoint!];
        for (var k = 0; k < centres.Count; k++)
        {
            var name = s.Next("link", "CONNECTIVITY - LINK", "Link");
            made.Links++; made.LinkNames.Add(name);
            s.Add("CONNECTIVITY - LINK", ("Link", name), ("JointI", tops[k]), ("JointJ", centres[k]));
            s.Add("LINK PROPERTY ASSIGNMENTS", ("Link", name), ("LinkProp", "FFIX-1"), ("LinkFDProp", "None"), ("PropMod", "1"));
        }

        // The group "None": the first footing defines it with nothing in it; the frames and areas of every footing after
        // that go in it (part 3: ISO3x2, the first, none; the default footing and the strip after it, theirs; part 1 the same).
        var had = s.Rows("GROUPS 1 - DEFINITIONS").Any(r => r.GetValueOrDefault("GroupName") == "None") || s.Added.Any(a => a.Table == "GROUPS 1 - DEFINITIONS");
        if (!had)
            s.Add("GROUPS 1 - DEFINITIONS", ("GroupName", "None"), ("Selection", "Yes"), ("SectionCut", "Yes"), ("Steel", "Yes"), ("Concrete", "Yes"), ("Aluminum", "Yes"), ("ColdFormed", "Yes"),
                ("Stage", "Yes"), ("Bridge", "Yes"), ("AutoSeismic", "No"), ("AutoWind", "No"), ("SelDesSteel", "No"), ("SelDesAlum", "No"), ("SelDesCold", "No"), ("MassWeight", "Yes"), ("Color", "Red"));
        if (had)
        {
            foreach (var fr in frames) s.Add("GROUPS 2 - ASSIGNMENTS", ("GroupName", "None"), ("ObjectType", "Frame"), ("ObjectLabel", fr));
            foreach (var ar in areas) s.Add("GROUPS 2 - ASSIGNMENTS", ("GroupName", "None"), ("ObjectType", "Area"), ("ObjectLabel", ar));
        }
    }

    /// <summary>The model read from SAP2000's tables, its own and the footing's, kept in place of the old one.</summary>
    internal static StructuralModel Read(StructuralModel m, string text)
    {
        var r = S2kReader.Read(text, m.Title);
        r.Model.Target = m.Target;
        SectionDesigner.Carry(m, r.Model);
        return r.Model;
    }

    /// <summary>Puts every property of <paramref name="from"/> into <paramref name="into"/>, so an edit that works on
    /// the model in place (the Engine's Edit) ends with the model read back. What the Engine keeps that SAP2000's file has
    /// no table for (its own definition tables, such as the foundation properties, work planes, developed elevations and
    /// dimension lines) stays as it was.</summary>
    public static void Take(StructuralModel into, StructuralModel from)
    {
        var tables = into.DefinitionTables;
        var (planes, elevations, dims) = (into.WorkPlanes, into.DevelopedElevations, into.DimensionLines);
        var opened = into.OpenedFrom; // still the same .sdb: without it a footing or an extrusion could not be saved into the file (2027-01-01)
        foreach (var p in typeof(StructuralModel).GetProperties())
            if (p.CanRead && p.CanWrite && p.GetIndexParameters().Length == 0) p.SetValue(into, p.GetValue(from));
        foreach (var (k, rows) in tables ?? [])
            if (!(into.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase)).ContainsKey(k)) into.DefinitionTables[k] = rows;
        into.OpenedFrom ??= opened;
        into.WorkPlanes ??= planes;
        into.DevelopedElevations ??= elevations;
        into.DimensionLines ??= dims;
    }

    /// <summary>The Engine's table of SAP2000 foundation properties (Define > Foundation Properties). SAP2000 writes its
    /// foundation property table with no rows (part 1 02a, part 3 01), so the Engine keeps them for itself, with the
    /// model, and only the objects a footing makes go into the .s2k. Lengths in m, Ks in kN/m3; Layers is
    /// "thickness,Ks,shear factor" per layer, separated by ";".</summary>
    public const string PropertyTable = "Engine - SAP2000 Foundation Properties";

    public static readonly string[] PropertyFields = ["Name", "Type", "Material", "Lx", "Ly", "L1", "L2", "T", "MeshSize", "SoilCover", "Layers",
        "PileMaterial", "Ox", "Oy", "Nx", "Ny", "D", "H", "Sx", "Sy", "Ax", "Ay", "EndSpring", "Hollow", "WallT", "Db", "Hb"];

    /// <summary>SAP2000's types of Advanced Foundation Properties: the shallow footings and the deep ones (piles).</summary>
    public static readonly string[] PropertyTypes = ["Isolated Footing", "Combined Footing", "Pile Group", "Pile Pier", "Pile Shaft"];

    // The pile types' five soil layers and their end restraint (Ux Uy Uz Rx fixed, Ry Rz free), as their forms open (2026-12-22, C5).
    private static string FiveLayers(string t) => string.Join(";", new[] { "18000", "22500", "27000", "31500", "36000" }.Select(k => $"{t},{k},0.1"));
    private const string EndFixed = "Fixed;Fixed;Fixed;Fixed;Free;Free";

    /// <summary>SAP2000 26.3's defaults of a new property of each type (pictures A0a, A0b, B0a, B0b), in m and kN.</summary>
    public static Dictionary<string, string> Default(string type) => type == "Pile Group"
        ? new(StringComparer.Ordinal) { ["Name"] = type, ["Type"] = type, ["Material"] = "4000Psi", ["T"] = "1", ["Ox"] = "0.5", ["Oy"] = "0.5", ["MeshSize"] = "1", ["PileMaterial"] = "4000Psi", ["Nx"] = "3", ["Ny"] = "3", ["D"] = "0.5", ["H"] = "15",
            ["Sx"] = "1.5", ["Sy"] = "1.5", ["Ax"] = "0", ["Ay"] = "0", ["EndSpring"] = EndFixed, ["SoilCover"] = "1", ["Layers"] = FiveLayers("3.4") }
        : type == "Pile Pier"
        ? new(StringComparer.Ordinal) { ["Name"] = type, ["Type"] = type, ["Material"] = "4000Psi", ["D"] = "1", ["H"] = "12.5", ["EndSpring"] = EndFixed, ["SoilCover"] = "1", ["Layers"] = FiveLayers("2.9") }
        : type == "Pile Shaft"
        ? new(StringComparer.Ordinal) { ["Name"] = type, ["Type"] = type, ["Material"] = "4000Psi", ["D"] = "3", ["Hollow"] = "True", ["WallT"] = "0.6", ["H"] = "12.5", ["Db"] = "5", ["Hb"] = "1.5", ["EndSpring"] = EndFixed, ["SoilCover"] = "1", ["Layers"] = FiveLayers("2.9") }
        : type == "Combined Footing"
        ? new(StringComparer.Ordinal) { ["Name"] = "Combined Footing", ["Type"] = type, ["Material"] = "4000Psi", ["Ly"] = "4.5", ["L1"] = "2.5", ["L2"] = "2.5", ["T"] = "1", ["MeshSize"] = "1", ["SoilCover"] = "1", ["Layers"] = "2,18000,0.1;2,36000,0.1" }
        : new(StringComparer.Ordinal) { ["Name"] = "Isolated Footing", ["Type"] = "Isolated Footing", ["Material"] = "4000Psi", ["Lx"] = "4", ["Ly"] = "4", ["T"] = "1", ["MeshSize"] = "1", ["SoilCover"] = "1", ["Layers"] = "2,18000,0.1;2,36000,0.1" };

    public static List<Dictionary<string, string>> Properties(StructuralModel m) => m.DefinitionTables?.GetValueOrDefault(PropertyTable) ?? [];
}

/// <summary>SAP2000's tables of a model as S2kWriter writes them, with rows added beside them under the names SAP2000
/// would give, then read back (SapFoundations, SapPathExtrude).</summary>
internal sealed class SapSheet
{
    public readonly Dictionary<string, List<Dictionary<string, string>>> Have;
    public readonly List<(string Table, List<(string, string)> Row)> Added = [];
    public readonly Dictionary<string, double[]> Joints = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> next = new(StringComparer.Ordinal);

    public SapSheet(string text)
    {
        Have = CsiTableText.Parse(text);
        foreach (var r in Rows("JOINT COORDINATES"))
            if (r.TryGetValue("Joint", out var j))
                Joints[j] = [Num(r, "XorR"), Num(r, "Y"), Num(r, "Z")];
    }

    public List<Dictionary<string, string>> Rows(string table) => Have.TryGetValue(table, out var rows) ? rows : [];

    private static double Num(Dictionary<string, string> r, string key) =>
        r.TryGetValue(key, out var v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0;

    /// <summary>The next name SAP2000 gives in a file just opened: one past the largest number taken (part 3: beside
    /// areas A1 and A2 and frames B1 to F2 the footing's areas and frames started at 1, its joints after joint 16 at 17,
    /// its link after links 1 to 4 at 5). In part 1, drawn in the session that made the model, they started one past
    /// how many there were.</summary>
    public string Next(string kind, string table, string key)
    {
        if (!next.TryGetValue(kind, out var n))
        {
            var names = Rows(table).Select(r => r.GetValueOrDefault(key) ?? "").Where(x => x.Length > 0).Distinct(StringComparer.Ordinal).ToList();
            n = names.Select(x => int.TryParse(x, NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : 0).DefaultIfEmpty(0).Max();
            taken[kind] = names.ToHashSet(StringComparer.Ordinal);
        }
        string name;
        do name = (++n).ToString(CultureInfo.InvariantCulture); while (taken[kind].Contains(name));
        next[kind] = n;
        taken[kind].Add(name);
        return name;
    }

    private readonly Dictionary<string, HashSet<string>> taken = new(StringComparer.Ordinal);

    /// <summary>The joints whose support in the text goes, as an added row gives them another.</summary>
    public readonly HashSet<string> Freed = new(StringComparer.Ordinal);

    public void Add(string table, params (string, string)[] row) => Added.Add((table, [.. row]));

    public string? JointAt(double[] p, double tolerance) =>
        Joints.FirstOrDefault(j => Math.Abs(j.Value[0] - p[0]) <= tolerance && Math.Abs(j.Value[1] - p[1]) <= tolerance && Math.Abs(j.Value[2] - p[2]) <= tolerance).Key;

    public string Joint(double[] p)
    {
        var name = Next("joint", "JOINT COORDINATES", "Joint");
        Joints[name] = p;
        Add("JOINT COORDINATES", ("Joint", name), ("CoordSys", "GLOBAL"), ("CoordType", "Cartesian"), ("XorR", N(p[0])), ("Y", N(p[1])), ("Z", N(p[2])), ("SpecialJt", "No"));
        return name;
    }

    public string Text(string written)
    {
        var end = written.LastIndexOf("END TABLE DATA", StringComparison.OrdinalIgnoreCase);
        var head = end >= 0 ? written[..end] : written;
        if (Freed.Count > 0)
        {
            var (kept, inside) = (new StringBuilder(head.Length), false);
            foreach (var line in head.Split('\n'))
            {
                if (line.StartsWith("TABLE:", StringComparison.OrdinalIgnoreCase)) inside = line.Contains("\"JOINT RESTRAINT ASSIGNMENTS\"", StringComparison.OrdinalIgnoreCase);
                if (!inside || !CsiTableText.Parse("TABLE:  \"R\"\r\n" + line).Values.Any(rows => rows.Exists(r => Freed.Contains(r.GetValueOrDefault("Joint") ?? "")))) kept.Append(line).Append('\n');
            }
            head = kept.ToString(0, Math.Max(0, kept.Length - 1));
        }
        var sb = new StringBuilder(head);
        foreach (var g in Added.GroupBy(a => a.Table, StringComparer.OrdinalIgnoreCase))
            sb.Append(CsiTableText.Table(g.Key, g.Select(a => (IReadOnlyList<(string, string)>)a.Row)));
        return sb.Append("END TABLE DATA\r\n").ToString();
    }

    private static string N(double v) => CsiTableText.Number(Math.Round(v, 9));
}
