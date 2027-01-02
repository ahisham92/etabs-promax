using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.CsiTables;
using CsiProMax.Model;
using CsiProMax.S2k;

/// <summary>
/// SAP2000 26.3's Draw Isolated Foundation and Draw Strip Foundation (SapFoundations), against the files SAP2000 itself
/// saved on Ahmed's PC (2026-12-04, pc-captures/sap2000-objects/part3): footing ISO3x2 at B2, the default footing at A3,
/// then strip STRIP3 through A1, B1 and B3, each drawn on the file of the step before. The joints, shells, springs, spider
/// frames, links and the group None the Engine makes must be SAP2000's, name for name. The one difference is SAP2000's second
/// shell of an isolated footing: SAP2000 gives it the model's first area section and no springs, and the Engine does not
/// copy that.
/// </summary>
static class SapFoundationsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static string Sample(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "samples", "sap2000-foundations", name));

    static StructuralModel Open(string name) { var m = S2kReader.Read(Sample(name), "Model").Model; m.Target = "sap2000"; return m; }

    static Dictionary<string, List<Dictionary<string, string>>> Tables(StructuralModel m) => CsiTableText.Parse(S2kWriter.Write(m).Text);

    static string Key(Dictionary<string, string> r, params string[] keys) => string.Join("|", keys.Select(k => r.GetValueOrDefault(k) ?? ""));

    static HashSet<string> Rows(Dictionary<string, List<Dictionary<string, string>>> t, string table, params string[] keys) =>
        (t.TryGetValue(table, out var rows) ? rows : []).Select(r => Key(r, keys)).ToHashSet(StringComparer.Ordinal);

    static double D(string v) => double.Parse(v, CultureInfo.InvariantCulture);

    static JsonNode Run(OfflineEtabs link, string tool, object args) =>
        PropertyTools.All.Single(x => x.Name == tool).Invoke(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, link);

    /// <summary>What the step added in SAP2000's file must be what the Engine added, but for the shells named in quirk.</summary>
    static void Same(StructuralModel before, StructuralModel ours, string expectedFile, string step, string[] quirk)
    {
        var was = CsiTableText.Parse(S2kWriter.Write(before).Text);
        var sap = CsiTableText.Parse(Sample(expectedFile));
        var got = Tables(ours);
        void Compare(string table, string[] keys, Func<string, bool>? skip = null)
        {
            var old = Rows(was, table, keys);
            var want = Rows(sap, table, keys).Except(old).Where(k => skip is null || !skip(k)).ToHashSet();
            var have = Rows(got, table, keys).Except(old).Where(k => skip is null || !skip(k)).ToHashSet();
            var missing = want.Except(have).Take(4).ToList();
            var extra = have.Except(want).Take(4).ToList();
            Check(missing.Count == 0 && extra.Count == 0, $"{step}, {table}: SAP2000 has {string.Join("; ", missing)}; the Engine has {string.Join("; ", extra)}");
        }
        bool Quirk(string k) => quirk.Contains(k.Split('|')[0]);

        // Joints by name, within 1e-5 (SAP2000 writes float noise: 2.999999523162842 for 3).
        var oldJoints = Rows(was, "JOINT COORDINATES", "Joint");
        var sapJoints = sap["JOINT COORDINATES"].Where(r => !oldJoints.Contains(r["Joint"])).ToList();
        var ourJoints = got["JOINT COORDINATES"].Where(r => !oldJoints.Contains(r["Joint"])).ToDictionary(r => r["Joint"]);
        Check(sapJoints.Count == ourJoints.Count, $"{step}: SAP2000 made {sapJoints.Count} joints, the Engine {ourJoints.Count}");
        foreach (var j in sapJoints)
        {
            Check(ourJoints.TryGetValue(j["Joint"], out var o), $"{step}: the Engine has no joint {j["Joint"]}");
            foreach (var k in new[] { "XorR", "Y", "Z" })
                Check(Math.Abs(D(j[k]) - D(o![k])) < 1e-5, $"{step}: joint {j["Joint"]} {k} is {o![k]}, SAP2000's {j[k]}");
        }
        Compare("CONNECTIVITY - AREA", ["Area", "Joint1", "Joint2", "Joint3", "Joint4"]);
        Compare("AREA SECTION ASSIGNMENTS", ["Area", "Section"], Quirk);
        Compare("AREA SPRING ASSIGNMENTS", ["Area", "Type", "SimpleType", "Face", "Dir1Type", "NormalDir"], Quirk);
        Compare("CONNECTIVITY - FRAME", ["Frame", "JointI", "JointJ"]);
        Compare("FRAME SECTION ASSIGNMENTS", ["Frame", "AnalSect"]);
        Compare("FRAME RELEASE ASSIGNMENTS 1 - GENERAL", ["Frame", "PJ", "V2J", "V3J", "TJ", "M2J", "M3J"]);
        Compare("FRAME AUTO MESH ASSIGNMENTS", ["Frame", "AutoMesh", "NumSegments"]);
        Compare("CONNECTIVITY - LINK", ["Link", "JointI", "JointJ"]);
        Compare("LINK PROPERTY ASSIGNMENTS", ["Link", "LinkProp"]);
        Compare("AREA SECTION PROPERTIES", ["Section", "Type", "Thickness", "Material"]);
        Compare("FRAME SECTION PROPERTIES 01 - GENERAL", ["SectionName", "Shape", "t3", "t2"]);
        Compare("GROUPS 2 - ASSIGNMENTS", ["GroupName", "ObjectType", "ObjectLabel"]);
        // Every spring has the first soil layer's Ks.
        var ks = sap["AREA SPRING ASSIGNMENTS"].Where(r => !Rows(was, "AREA SPRING ASSIGNMENTS", "Area").Contains(r["Area"])).Select(r => Math.Round(D(r["Stiffness"]), 6)).Distinct().ToList();
        var ourKs = got["AREA SPRING ASSIGNMENTS"].Where(r => !Rows(was, "AREA SPRING ASSIGNMENTS", "Area").Contains(r["Area"])).Select(r => Math.Round(D(r["Stiffness"]), 6)).Distinct().ToList();
        Check(ks.SequenceEqual(ourKs), $"{step}: springs of {string.Join(", ", ourKs)}, SAP2000's {string.Join(", ", ks)}");
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("SAP2000 foundations: isolated footings and a strip drawn in the Engine are the objects SAP2000 26.3 generates, name for name", () =>
        {
            var m0 = Open("00_base3.s2k");
            var (m1, said1) = SapFoundations.DrawIsolated(m0, [[4, 4, 0]], new SapFoundations.Isolated("4000Psi", 3, 2, 0.6, 1, 25000));
            Same(m0, m1, "02_isolated_iso3x2_B2.s2k", "ISO3x2 at B2", ["2"]);
            Check(said1.Contains("16 areas", StringComparison.Ordinal), said1);

            // The next step starts from SAP2000's own file of the step before, as SAP2000 drew it.
            var b2 = Open("02_isolated_iso3x2_B2.s2k");
            var (m2, _) = SapFoundations.DrawIsolated(b2, [[0, 8, 0]], new SapFoundations.Isolated("4000Psi", 4, 4, 1, 1, 18000));
            Same(b2, m2, "03_isolated_default_A3.s2k", "default footing at A3", ["18"]);

            var a3 = Open("03_isolated_default_A3.s2k");
            var (m3, said3) = SapFoundations.DrawStrip(a3, [[0, 0, 0], [4, 0, 0], [4, 8, 0]], new SapFoundations.Strip("4000Psi", 3, 2.5, 2.5, 0.8, 1, 18000));
            Same(a3, m3, "04_strip_A1_B1_B3.s2k", "STRIP3 through A1, B1, B3", []);
            Check(said3.Contains("Point 3 is off the strip's line", StringComparison.Ordinal), said3);
        });

        yield return ("SAP2000 extrude along a path: points to frames, lines to areas and areas to solids are SAP2000 26.3's, name for name", () =>
        {
            // Path (0,0,0), (0,0,3), (2,0,5), as Define Extrusion Path had it (part 3, D1); each step on SAP2000's file of the step before.
            var path = new[] { new[] { 0.0, 0, 0 }, new[] { 0.0, 0, 3 }, new[] { 2.0, 0, 5 } };

            bool There(double[] p, double x, double y, double z) => Math.Abs(p[0] - x) + Math.Abs(p[1] - y) + Math.Abs(p[2] - z) < 1e-9;
            // An extrusion path's twist, scale and skew as SAP2000 26.3 made them on 2027-01-01 (EX1 to EX4): a 4 m beam and a 4 x 4 m area at z 3.
            double[] up = [0, 0, 0, 0, 0, 0, 1, 1];
            double[] mid = [2, 0, 3], end = [4, 0, 3];
            Check(There(SapPathExtrude.Turned(end, [up, [0, 0, 3, 30, 0, 0, 1, 1]], 1, mid), 2 + Math.Sqrt(3), 1, 6), "EX1: twisted about its own middle");
            Check(There(SapPathExtrude.Turned(end, [up, [0, 0, 3, 0, 0, 0, 2, 3], [0, 0, 6, 0, 0, 0, 0.5, 1]], 1, mid), 6, 0, 6), "EX2: twice as long");
            Check(There(SapPathExtrude.Turned(end, [up, [0, 0, 3, 0, 20, 0, 1, 1], [0, 0, 6, 0, 0, 20, 1, 1]], 2, mid), 4, 0, 9 - 2 * Math.Sin(Math.PI / 9)), "EX3: a skew slides along the path");
            double[][] bent = [up, [0, 0, 3, 30, 0, 0, 2, 0.5], [2, 0, 5, 30, 0, 0, 2, 0.5]];
            bool Near(double[] p, double x, double y, double z) => Math.Abs(p[0] - x) + Math.Abs(p[1] - y) + Math.Abs(p[2] - z) < 2e-4;
            double[][] own = [[0.5981, 0.672, 5.7523], [7.0974, 1.5959, 4.717], [3.4019, 3.328, 6.2477], [-3.0974, 2.4041, 7.283]], area = [[0, 0, 3], [4, 0, 3], [4, 4, 3], [0, 4, 3]];
            for (var c = 0; c < 4; c++)
                Check(Near(SapPathExtrude.Turned(area[c], bent, 1, [2, 2, 3]), own[c][0], own[c][1], own[c][2]) && Near(SapPathExtrude.Turned(area[c], bent, 2, [2, 2, 3]), own[c][0] + 2, own[c][1], own[c][2] + 2), $"EX4, corner {c + 1}");
            // EX20 to EX23 (2027-01-02): a skew together with a twist or a scale, and a path that bends twice with twists or scales, where the object follows each bend, also at a point without any.
            void Ex(string name, double[][] way, params double[][] ends) { for (var k = 1; k < way.Length; k++) Check(Near(SapPathExtrude.Turned([0, 0, 3], way, k, mid), ends[k - 1][0], ends[k - 1][1], ends[k - 1][2]) && Near(SapPathExtrude.Turned(end, way, k, mid), ends[k - 1][3], ends[k - 1][4], ends[k - 1][5]), $"{name}, point {k}"); }
            Ex("EX20", [up, [0, 0, 3, 30, 20, 0, 1, 1], [0, 0, 6, 30, 0, 0, 1, 1]], [0.26795, -1, 5.65798, 3.73205, 1, 6.34202], [0.26795, -1, 9, 3.73205, 1, 9]);
            Ex("EX21", [up, [0, 0, 3, 0, 0, 20, 2, 1], [0, 0, 6, 0, 0, 0, 2, 1]], [-2, 0, 7.36808, 6, 0, 4.63192], [-2, 0, 9, 6, 0, 9]);
            Ex("EX22", [up, [0, 0, 3, 20, 0, 0, 1, 1], [2, 0, 5, 20, 0, 0, 1, 1], [2, 3, 6, 50, 0, 0, 1, 1]], [0.10295, -0.63197, 5.95736, 3.89705, 0.63197, 6.04264], [3.48196, -1.75251, 8.81262, 4.51804, 1.75251, 7.18738], [4.32462, 1.067, 9.39767, 3.67538, 4.933, 8.60233]);
            Ex("EX23", [up, [0, 0, 3, 0, 0, 0, 2, 1], [2, 0, 5, 0, 0, 0, 1, 1], [2, 3, 6, 0, 0, 0, 1.5, 1]], [-1.70711, 0, 6.70711, 5.70711, 0, 5.29289], [2.9317, -1.43328, 8.8969, 5.0683, 1.43328, 7.1031], [2.57052, 1.08215, 10.59568, 5.42948, 4.91785, 7.40432]);
            var two = SapPathExtrude.Middle([[0, 0, 3], [4, 0, 3], [4, 0, 3], [4, 4, 3]]);
            Check(Near(SapPathExtrude.Turned([4, 4, 3], [up, [0, 0, 3, 30, 0, 0, 1, 1]], 1, two), 2.7321, 4.7321, 6), "EX13: two beams turn about the middle of the box round both");

            var m4 = Open("04_strip_A1_B1_B3.s2k");
            var l5 = new OfflineEtabs(Open("04_strip_A1_B1_B3.s2k"));
            var r5 = Run(l5, "extrude_along_path", new { what = "points", points = new[] { new[] { 0.0, 0, 3 } }, path, section = "FSEC1" });
            Check((int)r5["frames"]! == 2, r5.ToJsonString());
            Same(m4, l5.Model, "05_extrude_path_joint.s2k", "joint 2 along the path", []);

            var m5 = Open("05_extrude_path_joint.s2k");
            var l6 = new OfflineEtabs(Open("05_extrude_path_joint.s2k"));
            Run(l6, "extrude_along_path", new { what = "lines", lines = new[] { new[] { 0.0, 0, 3, 4, 0, 3 } }, path, section = "ASEC1" });
            Same(m5, l6.Model, "06_extrude_path_frame.s2k", "frame B1 along the path", []);

            var l7 = new OfflineEtabs(Open("06_extrude_path_frame.s2k"));
            var a1 = Physical.Areas(l7.Model).Single(x => x.Label == "A1");
            Run(l7, "extrude_areas_to_solids", new { areas = new[] { a1.Label + "@" + a1.Story }, mode = "path", path, property = "Solid1" });
            // The solids' corners, joint by joint, against SAP2000's (its new joints have other numbers than the Engine's D-joints).
            var sap = CsiTableText.Parse(Sample("07_extrude_path_area.s2k"));
            var got = Tables(l7.Model);
            double[] At(Dictionary<string, List<Dictionary<string, string>>> t, string joint) => t["JOINT COORDINATES"].Where(r => r["Joint"] == joint).Select(r => new[] { D(r["XorR"]), D(r["Y"]), D(r["Z"]) }).Single();
            string Corners(Dictionary<string, List<Dictionary<string, string>>> t, Dictionary<string, string> r) =>
                string.Join(" ", Enumerable.Range(1, 8).Select(i => string.Join(",", At(t, r["Joint" + i]).Select(v => Math.Round(v, 5).ToString(CultureInfo.InvariantCulture)))));
            var want = sap["CONNECTIVITY - SOLID"].Select(r => Corners(sap, r)).ToList();
            var have = got["CONNECTIVITY - SOLID"].Select(r => Corners(got, r)).ToList();
            Check(want.SequenceEqual(have), $"solids: SAP2000's {string.Join(" | ", want)}; the Engine's {string.Join(" | ", have)}");
            Check(got["SOLID EDGE CONSTRAINT ASSIGNMENTS"].Count == 2, "the solids' edges are constrained, as SAP2000 constrains them");
        });

        yield return ("SAP2000 foundations: the tool draws the default footing in the model's units, and is the Engine's only", () =>
        {
            var link = new OfflineEtabs(Open("00_base3.s2k"));
            var r = Run(link, "draw_sap_foundation", new { kind = "isolated", points = new[] { new[] { 4.0, 4, 0 } } });
            Check(r["made"]!.ToString().Contains("16 areas", StringComparison.Ordinal), r.ToJsonString());
            var t = Tables(link.Model);
            Check(t["AREA SECTION PROPERTIES"].Any(x => x["Section"] == "T1" && x["Thickness"] == "1"), "section T1 of 1 m");
            Check(t["AREA SPRING ASSIGNMENTS"].All(x => Math.Abs(D(x["Stiffness"]) - 18000) < 1e-6), "springs of 18000 kN/m3, SAP2000's default first layer");
            var etabs = new OfflineEtabs(Open("00_base3.s2k")); etabs.Model.Target = "etabs";
            try { Run(etabs, "draw_sap_foundation", new { kind = "isolated", points = new[] { new[] { 4.0, 4, 0 } } }); throw new Exception("an ETABS model took a SAP2000 footing"); }
            catch (ToolInputException) { }
        });

        yield return ("SAP2000 foundations: a footing is refused a size of 0, and a strip one point", () =>
        {
            var m0 = Open("00_base3.s2k");
            static void Throws(Action a, string what) { try { a(); } catch (ArgumentException) { return; } throw new Exception(what + " was not refused"); }
            Throws(() => SapFoundations.DrawIsolated(m0, [[4, 4, 0]], new SapFoundations.Isolated("4000Psi", 0, 2, 0.6, 1, 25000)), "Lx 0");
            Throws(() => SapFoundations.DrawStrip(m0, [[0, 0, 0]], new SapFoundations.Strip("4000Psi", 3, 2.5, 2.5, 0.8, 1, 18000)), "a strip of one point");
        });
    }
}
