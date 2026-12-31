using System.Globalization;
using System.Text;
using CsiProMax.CsiTables;
using CsiProMax.Model;

namespace CsiProMax.S2k;

/// <summary>
/// SAP2000's File > Export > SASSI House File: the structure as the input of SASSI's HOUSE module, "&lt;model&gt; House.txt" beside
/// the model, written at once with no form. The layout of frames and shells is that of the one file SAP2000 26.3 has written for us (SAS1 House.txt,
/// Ahmed's PC, 2026-12-23: four beams and one shell in kN and m). Solids go out as HOUSE's element type 1, as in
/// of SF1d House.txt (a solid, three frames, a shell and a link, 2026-12-23). What HOUSE's file has no known card for is left out and said in
/// <see cref="Result.Notes"/> where only a value is taken from elsewhere.
/// </summary>
public static class SassiHouse
{
    public sealed record Result(string Text, int Nodes, int Beams, int Shells, IReadOnlyList<string> Notes, int Solids = 0);

    /// <summary>SAP2000's own words when a frame is meshed at a run (sap-sassi, 2026-12-23).</summary>
    public const string AutoMesh = "Auto meshing is not allowed.  Can not run SASSI";

    /// <summary>A number as the file has it: four decimals without trailing zeros, with an exponent below 0.01 and from 1E+08.</summary>
    public static string Number(double v)
    {
        var a = Math.Abs(v);
        if (a == 0) return "0.";
        if (a < 0.01 || a >= 1e8) return v.ToString("0.000E+00", CultureInfo.InvariantCulture);
        // A number a ten-millionth of itself or less from a whole one is that one: 3474886.868 is "3474887." and 2534563.564 "2534563.6" (12-0 House.txt, 2026-12-31).
        if (a >= 1e5 && Math.Abs(a - Math.Round(a)) <= 1e-7 * a) return Math.Round(v).ToString("0", CultureInfo.InvariantCulture) + ".";
        // Four decimals, fewer for a long number: 24855578.06 is "24855578." in SAP2000's file.
        var s = Math.Round(v, Math.Clamp(8 - (int)Math.Floor(Math.Log10(Math.Max(a, 1)) + 1), 0, 4), MidpointRounding.AwayFromZero).ToString("0.####", CultureInfo.InvariantCulture);
        return s.Contains('.') ? s : s + ".";
    }

    /// <summary>The file's text, in the model's own units.</summary>
    public static Result Write(StructuralModel m)
    {
        // A length and a force of the model's own units, in metres and kilonewtons.
        var metre = 1 / m.FromMetres(1);
        var kilonewton = metre * metre * metre / m.FromKnPerM3(1);
        var t = CsiTableText.Parse(S2kWriter.Write(m).Text);
        List<Dictionary<string, string>> T(string table) => t.FirstOrDefault(x => x.Key.Equals(table, StringComparison.OrdinalIgnoreCase)).Value ?? [];
        static string S(Dictionary<string, string>? r, string key) => r?.GetValueOrDefault(key) ?? "";
        static double D(Dictionary<string, string>? r, string key) => double.TryParse(S(r, key), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
        static bool Yes(Dictionary<string, string> r, string key) => S(r, key).Equals("Yes", StringComparison.OrdinalIgnoreCase);
        static InvalidDataException No(string what) => new($"{what}: the one SASSI House file of SAP2000 we have (2026-12-23) does not show how it is written, so nothing was written.");

        var frames = T("CONNECTIVITY - FRAME");
        var areas = S2kReader.WholeAreas(T("CONNECTIVITY - AREA"));
        var solids = T("CONNECTIVITY - SOLID");
        var notes = new List<string>();
        // No card of these is known: the file goes out without them, and says so first, as it changes the structure.
        var without = new[] { ("CONNECTIVITY - CABLE", "cable"), ("CONNECTIVITY - TENDON", "tendon"), ("CONNECTIVITY - LINK", "link") }.Select(x => (x.Item2, T(x.Item1).Count)).Where(x => x.Count > 0).ToList();
        if (without.Count > 0) notes.Add($"NOT IN THE FILE: {string.Join(", ", without.Select(x => $"{x.Count} {x.Item1}{(x.Count > 1 ? "s" : "")}"))}. Add them in SASSI before the run.");
        // Nor of these assignments, which change the stiffness or the mass of the structure too.
        static bool Every(Dictionary<string, string> r, double value) => r.Skip(1).All(x => !double.TryParse(x.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || v == value);
        var assigned = new (string Table, string Words, Func<Dictionary<string, string>, bool> Plain)[]
        {
            ("JOINT SPRING ASSIGNMENTS", "joint springs", r => Every(r, 0)), ("FRAME SPRING ASSIGNMENTS", "frame springs", _ => false), ("AREA SPRING ASSIGNMENTS", "area springs", _ => false),
            ("JOINT CONSTRAINT ASSIGNMENTS", "joint constraints", _ => false), ("JOINT LOCAL AXES ASSIGNMENTS", "joint local axes", r => Every(r, 0) && !Yes(r, "AdvanceAxes")),
            ("JOINT ADDED MASS ASSIGNMENTS", "joint masses", r => Every(r, 0)), ("FRAME ADDED MASS ASSIGNMENTS", "frame masses", r => Every(r, 0)), ("AREA ADDED MASS ASSIGNMENTS", "area masses", r => Every(r, 0)),
            ("FRAME RELEASE ASSIGNMENTS 1", "frame releases", r => !r.Any(x => x.Value.Equals("Yes", StringComparison.OrdinalIgnoreCase))), ("FRAME OFFSET ALONG LENGTH ASSIGNMENTS", "frame end offsets", r => D(r, "Offset1") == 0 && D(r, "Offset2") == 0 && !S(r, "LengthType").StartsWith("Auto", StringComparison.OrdinalIgnoreCase)),
            ("FRAME INSERTION POINT ASSIGNMENTS", "frame insertion points", r => S(r, "CardinalPt").StartsWith("10", StringComparison.Ordinal) && r.All(x => !x.Key.StartsWith("JtOffset", StringComparison.OrdinalIgnoreCase) || D(r, x.Key) == 0)),
            ("FRAME PROPERTY MODIFIERS", "frame property modifiers", r => Every(r, 1)), ("AREA STIFFNESS MODIFIERS", "area stiffness modifiers", r => Every(r, 1)),
            ("AREA OVERWRITES - THICKNESS", "area thickness overwrites", _ => false), ("AREA OVERWRITES - JOINT OFFSETS", "area joint offsets", _ => false), ("AREA EDGE RELEASE ASSIGNMENTS", "area edge releases", _ => false),
        }.Select(x => (x.Words, Count: t.Where(y => y.Key.StartsWith(x.Table, StringComparison.OrdinalIgnoreCase)).SelectMany(y => y.Value).Count(r => !x.Plain(r)))).Where(x => x.Count > 0).ToList();
        if (assigned.Count > 0) notes.Add($"NOT IN THE FILE, as no SAP2000 file shows how they are written: {string.Join(", ", assigned.Select(x => $"{x.Words} ({x.Count})"))}. Add them in SASSI before the run.");
        if (frames.Exists(r => Yes(r, "IsCurved"))) notes.Add("A curved frame is a straight beam between its ends.");
        // A frame without a row of its own is meshed at a run, as SAP2000's new frames are. One meshed at joints with no joint between its ends stays one piece and is
        // no reason to stop: SAP2000 26.3 wrote the file of sixteen such frames (12-0 House.txt, 2026-12-31).
        var mesh = T("FRAME AUTO MESH ASSIGNMENTS").GroupBy(r => S(r, "Frame")).ToDictionary(g => g.Key, g => g.First());
        var places = T("JOINT COORDINATES").GroupBy(r => S(r, "Joint")).ToDictionary(g => g.Key, g => Place(g.First()));
        bool Cut(Dictionary<string, string> frame)
        {
            var own = mesh.GetValueOrDefault(S(frame, "Frame"));
            if (own is not null && S(own, "AutoMesh").Equals("No", StringComparison.OrdinalIgnoreCase)) return false;
            if (own is not null && (Yes(own, "AtFrames") || D(own, "NumSegments") > 1 || D(own, "MaxLength") > 0 || D(own, "MaxDegrees") > 0)) return true;
            if (!places.TryGetValue(S(frame, "JointI"), out var i) || !places.TryGetValue(S(frame, "JointJ"), out var j)) return true;
            var (dx, dy, dz) = (j.X - i.X, j.Y - i.Y, j.Z - i.Z);
            var length = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            return length <= 0 || places.Any(p =>
            {
                if (p.Key == S(frame, "JointI") || p.Key == S(frame, "JointJ")) return false;
                var (x, y, z) = (p.Value.X - i.X, p.Value.Y - i.Y, p.Value.Z - i.Z);
                var along = (x * dx + y * dy + z * dz) / length;
                return along > 1e-3 && along < length - 1e-3 && Math.Sqrt(Math.Max(0, x * x + y * y + z * z - along * along)) < 1e-3;
            });
        }
        if (frames.Exists(Cut)) throw new InvalidDataException(AutoMesh);
        // SAP2000 says the same of an area of more than four corners, meshed or not (SF1c, 2026-12-23).
        if (areas.Exists(r => S(r, "Joint5").Length > 0)) throw new InvalidDataException(AutoMesh);
        if (T("AREA AUTO MESH ASSIGNMENTS").Exists(r => S(r, "MeshType") is { Length: > 0 } kind && !kind.Equals("None", StringComparison.OrdinalIgnoreCase))) throw new InvalidDataException(AutoMesh);

        // A joint given in cylindrical coordinates at its own place.
        static (double X, double Y, double Z) Place(Dictionary<string, string> r)
        {
            if (!S(r, "CoordType").StartsWith("Cyl", StringComparison.OrdinalIgnoreCase)) return (D(r, "XorR"), D(r, "Y"), D(r, "Z"));
            var turn = D(r, "T") * Math.PI / 180;
            return (D(r, "XorR") * Math.Cos(turn), D(r, "XorR") * Math.Sin(turn), D(r, "Z"));
        }
        var held = T("JOINT RESTRAINT ASSIGNMENTS").GroupBy(r => S(r, "Joint")).ToDictionary(g => g.Key, g => g.First());
        // From the lowest up, and at one level the last joint first (12-0 House.txt of 2026-12-31, whose joint 932 is 4E-15 above 52 and comes after it; SAS1 and SF1d).
        var joints = T("JOINT COORDINATES");
        joints.Reverse();
        joints = [.. joints.OrderBy(r => Place(r).Z)];
        var node = joints.Select((r, i) => (S(r, "Joint"), i + 1)).ToDictionary(x => x.Item1, x => x.Item2, StringComparer.Ordinal);
        var at = joints.ToDictionary(r => S(r, "Joint"), Place, StringComparer.Ordinal);
        var angles = T("FRAME LOCAL AXES ASSIGNMENTS 1 - TYPICAL").GroupBy(r => S(r, "Frame")).ToDictionary(g => g.Key, g => D(g.First(), "Angle"));

        var materials = T("MATERIAL PROPERTIES 02 - BASIC MECHANICAL PROPERTIES");
        var damping = T("MATERIAL PROPERTIES 06 - DAMPING PARAMETERS").GroupBy(r => S(r, "Material")).ToDictionary(g => g.Key, g => g.First());
        int Material(string name) => materials.FindIndex(r => S(r, "Material") == name) + 1;
        var sections = T("FRAME SECTION PROPERTIES 01 - GENERAL").ToDictionary(r => S(r, "SectionName"), StringComparer.Ordinal);
        var frameSection = T("FRAME SECTION ASSIGNMENTS").GroupBy(r => S(r, "Frame")).ToDictionary(g => g.Key, g => S(g.First(), "AnalSect"));
        var usedSections = frames.Select(r => frameSection.GetValueOrDefault(S(r, "Frame"), "")).Distinct().ToList();
        if (usedSections.Find(s => !sections.ContainsKey(s) || Material(S(sections[s], "Material")) == 0) is { } bare) throw No($"Frame section {(bare.Length > 0 ? bare : "None")} has no values");
        var areaSections = T("AREA SECTION PROPERTIES").ToDictionary(r => S(r, "Section"), StringComparer.Ordinal);
        var areaSection = T("AREA SECTION ASSIGNMENTS").GroupBy(r => S(r, "Area")).ToDictionary(g => g.Key, g => S(g.First(), "Section"));

        // The shells, each with the nodes of its corners, its material and thickness.
        var shells = new List<(int[] Nodes, int Material, double Thickness)>();
        var other = new List<string>();
        foreach (var r in areas)
        {
            var name = S(r, "Area");
            var section = areaSections.GetValueOrDefault(areaSection.GetValueOrDefault(name, ""));
            if (section is null || Material(S(section, "Material")) == 0 || !S(section, "AreaType").Equals("Shell", StringComparison.OrdinalIgnoreCase)) { other.Add(name); continue; }
            var c = Enumerable.Range(1, 400).Select(k => S(r, "Joint" + k.ToString(CultureInfo.InvariantCulture))).TakeWhile(x => x.Length > 0).Select(x => node[x]).ToList();
            void Shell(int[] nodes) => shells.Add((nodes, Material(S(section, "Material")), D(section, "Thickness")));
            // The element's own order of the corners: along one edge, then along the one opposite the same way.
            if (c.Count == 4) Shell([c[0], c[1], c[3], c[2]]);
            else Shell([c[0], c[1], c[2], c[2]]);
        }
        if (other.Count > 0) notes.Add($"NOT IN THE FILE: area{(other.Count > 1 ? "s" : "")} {string.Join(", ", other.Take(8))}{(other.Count > 8 ? $" and {other.Count - 8} more" : "")}, no shell with a section.");
        var solidProps = T("SOLID PROPERTY DEFINITIONS").ToDictionary(r => S(r, "SolidProp"), r => S(r, "Material"), StringComparer.Ordinal);
        var solidProp = T("SOLID PROPERTY ASSIGNMENTS").GroupBy(r => S(r, "Solid")).ToDictionary(g => g.Key, g => S(g.First(), "SolidProp"));
        int SolidMaterial(string solid) => Material(solidProps.GetValueOrDefault(solidProp.GetValueOrDefault(solid, ""), ""));
        if (solids.Find(r => SolidMaterial(S(r, "Solid")) == 0) is { } plain) throw No($"Solid {S(plain, "Solid")} has no property with a material, and");

        var sb = new StringBuilder();
        void Line(params string[] columns) => sb.Append(string.Concat(columns)).Append("\r\n");
        static string I(int v, int width = 5) => v.ToString(CultureInfo.InvariantCulture).PadLeft(width);
        static string F(double v) => Number(v).PadLeft(10);
        var extra = 1 + frames.Count;
        var groups = (frames.Count > 0 ? 1 : 0) + (shells.Count > 0 ? 1 : 0) + (solids.Count > 0 ? 1 : 0);
        Line(I(1), "   ");
        Line(I(0, 10), I(0, 10), I(0, 10));
        Line(I(joints.Count + extra), I(joints.Count), I(groups), I(1), I(0), I(0), I(3), I(3));
        // Gravity and the elevation of the ground.
        Line(F(9.80665 / metre));
        Line(F(0));
        void Node(int n, int[] codes, double x, double y, double z) => Line(I(n), string.Concat(codes.Select(c => I(c))), F(x), F(y), F(z), I(0));
        foreach (var r in joints)
        {
            var name = S(r, "Joint");
            var fixedAt = held.GetValueOrDefault(name);
            var p = at[name];
            Node(node[name], new[] { "U1", "U2", "U3", "R1", "R2", "R3" }.Select(k => fixedAt is not null && Yes(fixedAt, k) ? 1 : 0).ToArray(), p.X, p.Y, p.Z);
        }
        int[] all = [1, 1, 1, 1, 1, 1];
        Node(joints.Count + 1, all, 0, 0, 0);
        // One held node for each beam, a beam's length away from its I end along its local 2 axis.
        for (var i = 0; i < frames.Count; i++)
        {
            var (a, b) = (at[S(frames[i], "JointI")], at[S(frames[i], "JointJ")]);
            var (dx, dy, dz) = (b.X - a.X, b.Y - a.Y, b.Z - a.Z);
            var length = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (length <= 0) throw No($"Frame {S(frames[i], "Frame")} has no length");
            var (ax, ay, az) = (dx / length, dy / length, dz / length);
            // SAP2000's default axes: 2 is upward in the vertical plane of the frame, or along global X for a vertical one.
            var flat = Math.Sqrt(ax * ax + ay * ay);
            var (x2, y2, z2) = flat < 1e-3 ? (1.0, 0.0, 0.0) : (-ax * az / flat, -ay * az / flat, flat);
            var (x3, y3, z3) = (ay * z2 - az * y2, az * x2 - ax * z2, ax * y2 - ay * x2);
            var turn = angles.GetValueOrDefault(S(frames[i], "Frame")) * Math.PI / 180;
            var (c, s) = (Math.Cos(turn), Math.Sin(turn));
            Node(joints.Count + 2 + i, all, Clean(a.X + length * (c * x2 + s * x3)), Clean(a.Y + length * (c * y2 + s * y3)), Clean(a.Z + length * (c * z2 + s * z3)));
        }
        static double Clean(double v) => Math.Abs(v) < 1e-9 ? 0 : v;
        // Every joint is an interaction node, sixteen on a line.
        Line(I(joints.Count));
        for (var i = 0; i < joints.Count; i += 16) Line(string.Concat(Enumerable.Range(i, 16).Select(k => I(k < joints.Count ? k + 1 : 0))));
        // SAP2000's default soil profile: one layer, 4 ft of 134 lb/ft3, 253 and 1290 ft/s, 17% damping.
        Line(I(1), F(1.2192 / metre), F(21.0497 / kilonewton * metre * metre * metre), F(77.1144 / metre), F(393.192 / metre), F(0.17), F(0.17));
        void List(List<Dictionary<string, string>> materials)
        {
            for (var i = 0; i < materials.Count; i++)
            {
                var ratio = D(damping.GetValueOrDefault(S(materials[i], "Material")), "HysStiff") / 2;
                Line(I(i + 1), F(D(materials[i], "E1")), F(D(materials[i], "U12")), F(D(materials[i], "UnitWeight")), F(ratio), F(ratio));
            }
        }
        void Materials()
        {
            List(materials);
            Line(I(materials.Count + 1), F(1), F(0), F(0), F(0), F(0));
        }
        if (solids.Count > 0)
        {
            // Element type 1: the materials of the model's solid properties, all of them in the file's order, then each solid's eight corners round one face and
            // round the one opposite, a 2, a 1, its property and a 0 (SF1d, and 12-0 House.txt of 2026-12-31 with two solids of two of its three properties).
            var props = solidProps.ToList();
            Line(I(1), I(solids.Count), I(props.Count), I(-1), I(0));
            List([.. props.Select(p => materials[Material(p.Value) - 1])]);
            for (var i = 0; i < solids.Count; i++)
                Line(I(i + 1), string.Concat(new[] { 1, 2, 4, 3, 5, 6, 8, 7 }.Select(k => I(node[S(solids[i], "Joint" + k.ToString(CultureInfo.InvariantCulture))]))), I(2), I(1), I(props.FindIndex(p => p.Key == solidProp[S(solids[i], "Solid")]) + 1), I(0));
        }
        if (frames.Count > 0)
        {
            Line(I(2), I(frames.Count), I(materials.Count + 1), I(usedSections.Count), I(-1));
            Materials();
            for (var i = 0; i < usedSections.Count; i++)
            {
                var r = sections[usedSections[i]];
                double By(string value, string modifier) => D(r, value) * (S(r, modifier).Length > 0 ? D(r, modifier) : 1);
                Line(I(i + 1), F(By("Area", "AMod")), F(By("AS2", "A2Mod")), F(By("AS3", "A3Mod")), F(By("TorsConst", "JMod")), F(By("I22", "I2Mod")), F(By("I33", "I3Mod")));
            }
            for (var i = 0; i < frames.Count; i++)
            {
                var section = frameSection[S(frames[i], "Frame")];
                Line(I(i + 1), I(node[S(frames[i], "JointI")]), I(node[S(frames[i], "JointJ")]), I(joints.Count + 2 + i), I(Material(S(sections[section], "Material"))), I(usedSections.IndexOf(section) + 1), I(0), I(0, 10), I(0, 10));
            }
        }
        if (shells.Count > 0)
        {
            Line(I(3), I(shells.Count), I(materials.Count + 1), I(-1));
            Materials();
            for (var i = 0; i < shells.Count; i++) Line(I(i + 1), string.Concat(shells[i].Nodes.Select(n => I(n))), I(shells[i].Material, 10), I(0), F(shells[i].Thickness));
        }
        Line(I(0));
        notes.Add("The soil is SAP2000's default layer, and every joint is an interaction node, as in the files of SAP2000's we have.");
        if (materials.Exists(r => D(damping.GetValueOrDefault(S(r, "Material")), "HysStiff") > 0)) notes.Add("The damping ratios are half the materials' hysteretic stiffness coefficient: SAP2000's file with damped materials has not been compared yet.");
        return new(sb.ToString(), joints.Count + extra, frames.Count, shells.Count, notes, solids.Count);
    }
}
