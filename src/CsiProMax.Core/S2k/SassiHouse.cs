using System.Globalization;
using System.Text;
using CsiProMax.CsiTables;
using CsiProMax.Model;

namespace CsiProMax.S2k;

/// <summary>
/// SAP2000's File > Export > SASSI House File: the structure as the input of SASSI's HOUSE module, "&lt;model&gt; House.txt" beside
/// the model, written at once with no form. The layout is that of the one file SAP2000 26.3 has written for us (SAS1 House.txt,
/// Ahmed's PC, 2026-12-23: four beams and one shell in kN and m). What that file does not show is refused by name, or said in
/// <see cref="Result.Notes"/> where only a value is taken from elsewhere.
/// </summary>
public static class SassiHouse
{
    public sealed record Result(string Text, int Nodes, int Beams, int Shells, IReadOnlyList<string> Notes);

    /// <summary>SAP2000's own words when a frame is meshed at a run (sap-sassi, 2026-12-23).</summary>
    public const string AutoMesh = "Auto meshing is not allowed.  Can not run SASSI";

    /// <summary>A number as the file has it: four decimals without trailing zeros, with an exponent below 0.01 and from 1E+08.</summary>
    public static string Number(double v)
    {
        var a = Math.Abs(v);
        if (a == 0) return "0.";
        if (a < 0.01 || a >= 1e8) return v.ToString("0.000E+00", CultureInfo.InvariantCulture);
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
        var t = CsiTableText.Parse(S2kWriter.WriteOwn(m).Text);
        List<Dictionary<string, string>> T(string table) => t.FirstOrDefault(x => x.Key.Equals(table, StringComparison.OrdinalIgnoreCase)).Value ?? [];
        static string S(Dictionary<string, string>? r, string key) => r?.GetValueOrDefault(key) ?? "";
        static double D(Dictionary<string, string>? r, string key) => double.TryParse(S(r, key), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
        static bool Yes(Dictionary<string, string> r, string key) => S(r, key).Equals("Yes", StringComparison.OrdinalIgnoreCase);
        static InvalidDataException No(string what) => new($"{what}: the one SASSI House file of SAP2000 we have (2026-12-23) shows frames and shells only, so nothing was written.");

        var frames = T("CONNECTIVITY - FRAME");
        var areas = T("CONNECTIVITY - AREA");
        foreach (var (table, what) in new[] { ("CONNECTIVITY - CABLE", "The model has cables"), ("CONNECTIVITY - TENDON", "The model has tendons"), ("CONNECTIVITY - SOLID", "The model has solids"), ("CONNECTIVITY - LINK", "The model has links") })
            if (T(table).Count > 0) throw No(what);
        if (frames.Find(r => Yes(r, "IsCurved")) is { } curved) throw No($"Frame {S(curved, "Frame")} is curved");
        // A frame without a row of its own is meshed at a run, as SAP2000's new frames are.
        var mesh = T("FRAME AUTO MESH ASSIGNMENTS").GroupBy(r => S(r, "Frame")).ToDictionary(g => g.Key, g => g.First());
        if (frames.Exists(r => !mesh.TryGetValue(S(r, "Frame"), out var own) || !S(own, "AutoMesh").Equals("No", StringComparison.OrdinalIgnoreCase))) throw new InvalidDataException(AutoMesh);
        if (T("AREA AUTO MESH ASSIGNMENTS").Exists(r => S(r, "MeshType") is { Length: > 0 } kind && !kind.Equals("None", StringComparison.OrdinalIgnoreCase))) throw new InvalidDataException(AutoMesh);

        // The last joint first, as in SAP2000's file.
        var joints = T("JOINT COORDINATES");
        joints.Reverse();
        var node = joints.Select((r, i) => (S(r, "Joint"), i + 1)).ToDictionary(x => x.Item1, x => x.Item2, StringComparer.Ordinal);
        var at = joints.ToDictionary(r => S(r, "Joint"), r => (X: D(r, "XorR"), Y: D(r, "Y"), Z: D(r, "Z")), StringComparer.Ordinal);
        if (joints.Find(r => S(r, "CoordType").StartsWith("Cyl", StringComparison.OrdinalIgnoreCase)) is { } round) throw No($"Joint {S(round, "Joint")} is given in cylindrical coordinates");
        var held = T("JOINT RESTRAINT ASSIGNMENTS").GroupBy(r => S(r, "Joint")).ToDictionary(g => g.Key, g => g.First());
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

        var sb = new StringBuilder();
        void Line(params string[] columns) => sb.Append(string.Concat(columns)).Append("\r\n");
        static string I(int v, int width = 5) => v.ToString(CultureInfo.InvariantCulture).PadLeft(width);
        static string F(double v) => Number(v).PadLeft(10);
        var extra = 1 + frames.Count;
        var groups = (frames.Count > 0 ? 1 : 0) + (areas.Count > 0 ? 1 : 0);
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
        void Materials()
        {
            for (var i = 0; i < materials.Count; i++)
            {
                var ratio = D(damping.GetValueOrDefault(S(materials[i], "Material")), "HysStiff") / 2;
                Line(I(i + 1), F(D(materials[i], "E1")), F(D(materials[i], "U12")), F(D(materials[i], "UnitWeight")), F(ratio), F(ratio));
            }
            Line(I(materials.Count + 1), F(1), F(0), F(0), F(0), F(0));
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
        if (areas.Count > 0)
        {
            Line(I(3), I(areas.Count), I(materials.Count + 1), I(-1));
            Materials();
            for (var i = 0; i < areas.Count; i++)
            {
                var r = areas[i];
                var name = S(r, "Area");
                if (S(r, "Joint5").Length > 0) throw No($"Area {name} has more than four corners");
                var section = areaSections.GetValueOrDefault(areaSection.GetValueOrDefault(name, ""));
                if (section is null || Material(S(section, "Material")) == 0 || !S(section, "AreaType").Equals("Shell", StringComparison.OrdinalIgnoreCase)) throw No($"Area {name} is no shell with a section");
                // The element's own order of the corners: along one edge, then along the one opposite the same way.
                var corners = S(r, "Joint4").Length > 0 ? new[] { S(r, "Joint1"), S(r, "Joint2"), S(r, "Joint4"), S(r, "Joint3") } : [S(r, "Joint1"), S(r, "Joint2"), S(r, "Joint3"), S(r, "Joint3")];
                Line(I(i + 1), string.Concat(corners.Select(j => I(node[j]))), I(Material(S(section, "Material")), 10), I(0), F(D(section, "Thickness")));
            }
        }
        Line(I(0));
        var notes = new List<string> { "The soil is SAP2000's default layer, and every joint is an interaction node, as in the one file of SAP2000's we have." };
        if (held.Count > 0) notes.Add("Restraints are written as node codes: SAP2000's file with a restrained joint has not been compared yet.");
        if (materials.Exists(r => D(damping.GetValueOrDefault(S(r, "Material")), "HysStiff") > 0)) notes.Add("The damping ratios are half the materials' hysteretic stiffness coefficient: SAP2000's file with damped materials has not been compared yet.");
        return new(sb.ToString(), joints.Count + extra, frames.Count, areas.Count, notes);
    }
}
