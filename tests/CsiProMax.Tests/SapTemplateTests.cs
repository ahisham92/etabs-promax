using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.S2k;

/// <summary>
/// SAP2000's File > New Model templates (Ahmed 2026-12-04: every modelling command does the real work, as the program
/// does, and the model goes into the program complete): every type of 2D/3D Trusses, 2D/3D Frames, Wall, Flat Slab,
/// Shells, Staircases, Storage Structures and Underground Concrete builds its model, and the .s2k it writes reads back to the same joints,
/// frames, shells and restraints.
/// </summary>
static class SapTemplateTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static JsonObject New(OfflineEtabs link, string template, object sap) =>
        (JsonObject)ModelerTools.All.Single(x => x.Name == "new_model").Invoke(JsonDocument.Parse(JsonSerializer.Serialize(new { title = "T", template, sap })).RootElement, link);

    static Dictionary<string, string> Row(string line) =>
        Regex.Matches(line, @"(\w+)=(""[^""]*""|\S+)").ToDictionary(x => x.Groups[1].Value, x => x.Groups[2].Value.Trim('"'));

    /// <summary>The .s2k's joints (by name, rounded), frames and areas as sets of joint coordinates, and the restrained joints.</summary>
    static (HashSet<string> Joints, HashSet<string> Frames, HashSet<string> Areas, HashSet<string> Restrained) Geometry(string s2k)
    {
        var tables = new Dictionary<string, List<Dictionary<string, string>>>();
        List<Dictionary<string, string>>? now = null; var row = "";
        foreach (var raw in s2k.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith("TABLE:")) { tables[line[6..].Trim().Trim('"')] = now = []; row = ""; continue; }
            if (now is null || line.Trim().Length == 0 || line.StartsWith("END TABLE DATA")) continue;
            row += " " + line.TrimEnd('_');
            if (line.EndsWith('_')) continue;
            now.Add(Row(row)); row = "";
        }
        string R(string v) => Math.Round(double.Parse(v, CultureInfo.InvariantCulture), 4).ToString("0.####", CultureInfo.InvariantCulture);
        var at = tables["JOINT COORDINATES"].ToDictionary(r => r["Joint"], r => $"({R(r.GetValueOrDefault("GlobalX", r.GetValueOrDefault("XorR", "0")))},{R(r.GetValueOrDefault("GlobalY", r.GetValueOrDefault("Y", "0")))},{R(r.GetValueOrDefault("GlobalZ", r.GetValueOrDefault("Z", "0")))})");
        var frames = (tables.GetValueOrDefault("CONNECTIVITY - FRAME") ?? []).Select(r => string.Join("-", new[] { at[r["JointI"]], at[r["JointJ"]] }.Order())).ToHashSet();
        var areas = (tables.GetValueOrDefault("CONNECTIVITY - AREA") ?? []).Select(r => string.Join("-", r.Where(kv => Regex.IsMatch(kv.Key, @"^Joint\d+$")).Select(kv => at[kv.Value]).Order())).ToHashSet();
        var restrained = (tables.GetValueOrDefault("JOINT RESTRAINT ASSIGNMENTS") ?? []).Select(r => at[r["Joint"]] + (r.GetValueOrDefault("R1") == "Yes" ? "F" : "P")).ToHashSet();
        return (at.Values.ToHashSet(), frames, areas, restrained);
    }

    static (HashSet<string> Joints, HashSet<string> Frames, HashSet<string> Areas, HashSet<string> Restrained) RoundTrip(StructuralModel m, string what)
    {
        var text = S2kWriter.Write(m, "t.s2k").Text;
        var first = Geometry(text);
        var back = S2kReader.Read(text, "t").Model;
        var again = Geometry(S2kWriter.Write(back, "u.s2k").Text);
        Check(first.Joints.SetEquals(again.Joints), $"{what}: the joints come back ({first.Joints.Count} vs {again.Joints.Count}: {string.Join(" ", first.Joints.Except(again.Joints).Take(5))} | {string.Join(" ", again.Joints.Except(first.Joints).Take(5))})");
        Check(first.Frames.SetEquals(again.Frames), $"{what}: the frames come back ({first.Frames.Count} vs {again.Frames.Count})");
        Check(first.Areas.SetEquals(again.Areas), $"{what}: the shells come back ({first.Areas.Count} vs {again.Areas.Count})");
        Check(first.Restrained.SetEquals(again.Restrained), $"{what}: the restraints come back ({first.Restrained.Count} vs {again.Restrained.Count})");
        return first;
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("sap2000 templates: every type of every template builds a model that goes out as .s2k and comes back the same", () =>
        {
            foreach (var (kind, types) in SapTemplates.Types)
                foreach (var type in types)
                {
                    var link = new OfflineEtabs(ModelEdit.New("x"));
                    New(link, kind, new { type });
                    var m = link.Model;
                    Check(m.Target == "sap2000", $"{type}: the model is for SAP2000");
                    var g = RoundTrip(m, type);
                    var solids = SapOtherObjects.List(m).Count(o => o.Kind == "solid");
                    // SAP2000's Straight pipe has no supports (its export, 2026-12-04); every other template has some.
                    Check(g.Joints.Count >= 3 && g.Frames.Count + g.Areas.Count + solids > 0 && (g.Restrained.Count > 0 || kind == SapPipesPlates.Kind), $"{type}: it made joints, members and supports ({g.Joints.Count}, {g.Frames.Count}, {g.Areas.Count}, {g.Restrained.Count})");
                }
        });

        yield return ("sap2000 templates: every other component of Pipes and Plates has its exact surface, joined at every joint, and says it is not compared with SAP2000", () =>
        {
            const double pi = Math.PI;
            double U(double l, double w) => l * w;
            // The exact surface of each with the form's own values, and the length of its free edges (pipe ends, plate edges, holes).
            var tilt = pi * 0.15 * 0.15;
            foreach (var (type, surface, free, near) in new (string, double, double, double)[]
            {
                ("Pipes: Bent Sharply", pi * 0.3 * 1.5, 2 * pi * 0.3, 0.01), ("Pipes: Bent Arc", pi * 0.3 * (1.5 + 0.6 * pi / 3), 2 * pi * 0.3, 0.01),
                ("Pipes: Unequal S Bend", pi * 0.3 * (1.5 + 2 * pi * 0.6), 2 * pi * 0.3, 0.01), ("Pipes: Single U Bend", pi * 0.3 * (2.1 + pi * 0.6), 2 * pi * 0.3, 0.01),
                ("Tubes: Straight", 0.6, 2, 1e-9), ("Tubes: Bent Sharply", 1.5, 2, 1e-9),
                ("Transitions: Pipe to Pipe", pi * (0.3 * 0.3 + 0.2 * 0.45 + 0.25 * Math.Sqrt(0.15 * 0.15 + 0.05 * 0.05)), pi * 0.5, 0.01),
                ("Rectangular Plates: Without Hole", U(0.6, 0.4), 2, 1e-9), ("Rectangular Plates: With Rectangular Hole", U(0.6, 0.4) - U(0.3, 0.2), 3, 1e-9), ("Rectangular Plates: With Circular Hole", 0.24 - tilt, 2 + pi * 0.3, 0.01),
                ("Circular Plates: Without Hole", pi * 0.09, pi * 0.6, 0.01), ("Circular Plates: With Rectangular Hole", pi * 0.16 - 0.04, pi * 0.8 + 0.8, 0.01), ("Circular Plates: With Circular Hole", pi * 0.07, pi * 1.4, 0.01),
                ("Connections: Pipe and Rectangular Plate", 0.48 - tilt + pi * 0.3 * 0.6, 2.8 + pi * 0.3, 0.01), ("Connections: Pipe and Circular Plate", pi * 0.09 - tilt + pi * 0.3 * 0.3, pi * 0.9, 0.02),
                ("Connections: Pipe with Two Pipe Branches", double.NaN, 2 * pi * 0.3 + 2 * pi * 0.2, 0.01),
            })
            {
                var link = new OfflineEtabs(ModelEdit.New("x")); New(link, "sap_pipes_plates", new { type });
                var t = Tables(S2kWriter.Write(link.Model, "a.s2k").Text);
                double V(Dictionary<string, string> r, string k) => double.Parse(r[k], CultureInfo.InvariantCulture);
                var at = t["JOINT COORDINATES"].ToDictionary(r => r["Joint"], r => new[] { V(r, "XorR"), V(r, "Y"), V(r, "Z") });
                double[] D(string a, string b) => [.. at[a].Zip(at[b], (p, q) => q - p)];
                double Size(double[] v) => Math.Sqrt(v.Sum(x => x * x));
                double Triangle(string a, string b, string c) { var (u, v) = (D(a, b), D(a, c)); return Size([u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0]]) / 2; }
                double area = 0; var edges = new Dictionary<(string, string), int>();
                foreach (var r in t["CONNECTIVITY - AREA"])
                {
                    var c = Enumerable.Range(1, 4).Select(i => r.GetValueOrDefault("Joint" + i)).OfType<string>().ToArray();
                    var one = Triangle(c[0], c[1], c[2]) + (c.Length > 3 ? Triangle(c[0], c[2], c[3]) : 0); Check(one > 1e-7, $"{type}: an element without a surface"); area += one;
                    for (var i = 0; i < c.Length; i++) { var (a, b) = (c[i], c[(i + 1) % c.Length]); var k = string.CompareOrdinal(a, b) < 0 ? (a, b) : (b, a); edges[k] = edges.GetValueOrDefault(k) + 1; }
                }
                // An edge with one element is a free one: everywhere else the parts share their joints.
                var open = edges.Where(e => e.Value == 1).Sum(e => Size(D(e.Key.Item1, e.Key.Item2)));
                Check(Math.Abs(open - free) <= free * Math.Max(near, 1e-6), $"{type}: free edges of {open:0.####} m, {free:0.####} by its sizes");
                if (!double.IsNaN(surface)) Check(Math.Abs(area - surface) <= surface * Math.Max(near, 1e-6), $"{type}: a surface of {area:0.#####} m2, {surface:0.#####} by its sizes");
            }
            // Added to a model: two thicknesses are two sections, its answer says what is not proven, the Straight pipe's does not.
            var on = new OfflineEtabs(ModelEdit.New("x")); New(on, "sap_beam", new { });
            JsonNode Add(object sap) => JsonNode.Parse(EditTools.All.Single(x => x.Name == "add_template").Invoke(JsonDocument.Parse(JsonSerializer.Serialize(new { kind = "sap_pipes_plates", sap })).RootElement, on).ToJsonString())!;
            Check(Add(new { type = "Connections: Pipe and Circular Plate", origin = new[] { 0.0, 5, 0, 0, 0, 0 } })["note"]?.ToString().Contains("not been compared") == true, "said as not compared");
            Check(on.Model.ShellSections.Exists(s => s.Name == "T0.04") && on.Model.ShellSections.Exists(s => s.Name == "T0.01"), "the plate's and the pipe's own sections");
            Check(Add(new { type = "Straight Pipe", origin = new[] { 0.0, 9, 0, 0, 0, 0 } })["note"] is null, "the Straight pipe is SAP2000's own");
        });

        yield return ("sap2000 templates: Underground Concrete is added to an open model as SAP2000 26.3 adds its Riser (S9ug), stands where it is put, and the model's own names stay", () =>
        {
            var link = new OfflineEtabs(ModelEdit.New("x")); New(link, "sap_beam", new { });
            JsonNode Add(object sap) => JsonNode.Parse(EditTools.All.Single(x => x.Name == "add_template").Invoke(JsonDocument.Parse(JsonSerializer.Serialize(new { kind = "sap_underground", sap })).RootElement, link).ToJsonString())!;
            double V(Dictionary<string, string> r, string k) => double.Parse(r[k], CultureInfo.InvariantCulture);
            Dictionary<string, List<Dictionary<string, string>>> Now() => Tables(S2kWriter.Write(link.Model, "a.s2k").Text);
            var before = Now();
            var r = Add(new { type = "Riser", origin = new[] { 0.0, 20, 0, 0, 0, 0 } });
            var t = Now();
            Check((int)r["joints"]! == 180 && (int)r["areas"]! == 144 && r["coordinate_system"]!.ToString() == "CSYS1", r.ToJsonString());
            // SAP2000's own numbers in S9ug: the sums of its joint loads, the pattern values at the foot, COMB1 and the patterns.
            foreach (var (pattern, sum) in new[] { ("TRAFFIC", -28.9132841088), ("TOP", -169.03238736), ("COVSOIL", -532.3773136038) })
                Check(Math.Abs(t["JOINT LOADS - FORCE"].Where(x => x["LoadPat"] == pattern).Sum(x => V(x, "F3")) - sum) < 1e-6, $"{pattern}: {sum}");
            foreach (var (pattern, foot) in new[] { ("LatWater", 17.92644624), ("LatSubmSoil", 42.3476580528), ("LatSoil", 30.336939072) })
                Check(Math.Abs(t["JOINT PATTERN ASSIGNMENTS"].Where(x => x["Pattern"] == pattern).Max(x => V(x, "Value")) - foot) < 1e-9, $"{pattern}: {foot} at the foot");
            Check(t["AREA LOADS - SURFACE PRESSURE"].Count == 432 && t["AREA LOADS - UNIFORM"].Count == 144 && t["JOINT LOADS - FORCE"].Count == 108, "as many loads as S9ug");
            Check(string.Join(" ", t["COMBINATION DEFINITIONS"].Select(x => x["CaseName"] + x["ScaleFactor"])) == "SELF1.4 WATER1.7 TRAFFIC1.7 TOP1.7 LATSOIL1.7 LAT_SUBM_SOIL0 LAT_UNI1.7 COVSOIL1.7", "COMB1 as S9ug's");
            var patterns = t["LOAD PATTERN DEFINITIONS"].Select(x => x["LoadPat"]).ToList();
            Check(string.Join(" ", patterns) == string.Join(" ", before["LOAD PATTERN DEFINITIONS"].Select(x => x["LoadPat"]).Concat(["SELF", "WATER", "LAT_SUBM_SOIL", "TRAFFIC", "TOP", "LATSOIL", "LAT_UNI", "COVSOIL"])), $"its patterns after the model's own ({string.Join(" ", patterns)})");
            Check(t["AREA SECTION PROPERTIES"].Any(x => x["Section"] == "WALL" && x["Material"] == "4000Psi") && t["JOINT COORDINATES"].Count == before["JOINT COORDINATES"].Count + 180
                && t["JOINT COORDINATES"].Skip(before["JOINT COORDINATES"].Count).All(x => V(x, "Y") > 20 - 1e-9), "on its own section, at Y 20");
            // A second one with thicker walls: its section beside the first, the next combination, no pattern twice.
            Add(new { type = "3-Sided Bridge", values = new { wall_thickness = 0.3 }, origin = new[] { 30.0, 0, 2, 90, 0, 0 } });
            t = Now();
            Check(t["AREA SECTION PROPERTIES"].Any(x => x["Section"] == "WALL-1" && Math.Abs(V(x, "Thickness") - 0.3) < 1e-9) && t["AREA SECTION PROPERTIES"].Any(x => x["Section"] == "WALL" && Math.Abs(V(x, "Thickness") - 0.1524) < 1e-9), "WALL and WALL-1");
            Check(t["LOAD PATTERN DEFINITIONS"].Count == patterns.Count && t["COMBINATION DEFINITIONS"].Exists(x => x["ComboName"] == "COMB2"), "the same patterns, COMB2");
            // File > New Model with Locate Origin...: the same structure turned and moved, its lines in CSYS1.
            StructuralModel Made(object sap) { var l = new OfflineEtabs(ModelEdit.New("x")); New(l, "sap_underground", sap); return l.Model; }
            var (a, b) = (Tables(S2kWriter.Write(Made(new { type = "Top Section" }), "a.s2k").Text), Tables(S2kWriter.Write(Made(new { type = "Top Section", origin = new[] { 10.0, 5, 1, 90, 0, 0 } }), "b.s2k").Text));
            Check(a["JOINT COORDINATES"].Zip(b["JOINT COORDINATES"]).All(p => Math.Abs(V(p.Second, "XorR") - (10 - V(p.First, "Y"))) < 1e-6 && Math.Abs(V(p.Second, "Y") - (5 + V(p.First, "XorR"))) < 1e-6 && Math.Abs(V(p.Second, "Z") - 1 - V(p.First, "Z")) < 1e-6), "every joint turned 90 degrees and moved");
            List<string> Lines(Dictionary<string, List<Dictionary<string, string>>> t, string system) => [.. t["GRID LINES"].Where(x => x["CoordSys"] == system && x["AxisDir"] != "Z").Select(x => $"{x["AxisDir"]}{V(x, "XRYZCoord"):0.######}")];
            Check(b["COORDINATE SYSTEMS"].Exists(x => x["Name"] == "CSYS1" && V(x, "AboutZ") == 90 && V(x, "X") == 10) && Lines(b, "CSYS1").SequenceEqual(Lines(a, "GLOBAL")) && Lines(b, "GLOBAL").Count == 0, "its grid lines in CSYS1");
            Check(a["AREA LOADS - SURFACE PRESSURE"].Count == b["AREA LOADS - SURFACE PRESSURE"].Count && a["JOINT RESTRAINT ASSIGNMENTS"].Count == b["JOINT RESTRAINT ASSIGNMENTS"].Count, "its loads and supports with it");
        });

        // The full test of 0.5.3's templates 7 and 8 (2027-01-02), against SAP2000 26.3's own texts.
        yield return ("sap2000 templates: a Riser with Locate Origin in a new model has its traffic, top and cover loads (F134), and the last template's support holds a joint two share", () =>
        {
            StructuralModel Made(object sap) { var l = new OfflineEtabs(ModelEdit.New("x")); New(l, "sap_underground", sap); return l.Model; }
            var t = Tables(S2kWriter.Write(Made(new { type = "Riser", origin = new[] { 10.0, 0, 0, 90, 0, 0 } }), "a.s2k").Text);
            Check(string.Join(" ", t["LOAD PATTERN DEFINITIONS"].Select(x => x["LoadPat"])) == "SELF WATER LAT_SUBM_SOIL TRAFFIC TOP LATSOIL LAT_UNI COVSOIL" && t["JOINT LOADS - FORCE"].Count == 108 && t["COMBINATION DEFINITIONS"].Count == 8, "the patterns, joint loads and COMB1 of SAP2000's");
            t = Tables(S2kWriter.Write(Made(new { type = "Riser" }), "a.s2k").Text);
            Check(t["LOAD PATTERN DEFINITIONS"].Count == 5 && !t.ContainsKey("JOINT LOADS - FORCE"), "without it, as before");
            var link = new OfflineEtabs(ModelEdit.New("x")); New(link, "sap_underground", new { type = "Riser" });
            string Corner() { var (rows, at) = (Tables(S2kWriter.Write(link.Model, "a.s2k").Text), ""); at = rows["JOINT COORDINATES"].Single(x => new[] { "XorR", "Y", "Z" }.All(k => Math.Abs(double.Parse(x[k], CultureInfo.InvariantCulture)) < 1e-6))["Joint"]; return string.Join(" ", rows["JOINT RESTRAINT ASSIGNMENTS"].Single(x => x["Joint"] == at).Where(c => c.Value == "Yes").Select(c => c.Key)); }
            Check(Corner() == "U1 U3", "the Riser's corner: " + Corner());
            EditTools.All.Single(x => x.Name == "add_template").Invoke(JsonDocument.Parse("""{"kind":"sap_underground","sap":{"type":"3-Sided Bridge"}}""").RootElement, link);
            Check(Corner() == "U1 U2 U3", "the 3-Sided Bridge's at the same corner: " + Corner());
        });

        yield return ("sap2000 templates: a new model takes the sections of the form's \"+\" and the lines of Edit Grid...", () =>
        {
            // As the form sends it: a SAP2000 model on the definitions of SAP2000's own new file.
            var link = new OfflineEtabs(ModelEdit.New("x"));
            void Sap(string template, object sap) => ModelerTools.All.Single(x => x.Name == "new_model").Invoke(JsonDocument.Parse(JsonSerializer.Serialize(new { title = "T", program = "sap2000", template, sap })).RootElement, link);
            Sap("sap_2d_frames", new { type = "Portal", sections = new { beams = "MINE", columns = "COL" }, grid = new { x = new[] { 0.0, 4, 12 }, y = new[] { 2.0 }, z = new[] { 0.0, 5, 8 } },
                new_sections = new object[] { new { kind = "frame", name = "MINE", shape = "Steel I/Wide Flange", material = "A992Fy50", dims = new { D = 0.4, B = 0.2, TF = 0.016, TW = 0.01, BBOTTOM = 0.2, TFBOTTOM = 0.016 } }, new { kind = "frame", name = "COL", shape = "Concrete Rectangular", material = "4000Psi", dims = new { D = 0.6, B = 0.3 } } } });
            var g = Geometry(S2kWriter.Write(link.Model, "a.s2k").Text);
            Check(g.Joints.SetEquals(new[] { 0, 4, 12 }.SelectMany(x => new[] { 0, 5, 8 }.Select(z => $"({x},2,{z})"))), string.Join(" ", g.Joints));
            Check(link.Model.LineAssigns.Count(l => l.Section == "MINE") == 4 && link.Model.LineAssigns.Count(l => l.Section == "COL") == 6 && link.Model.FrameSections.Find(s => s.Name == "MINE")?.Number("D") == 0.4, "its frames are on the new sections");
            Check(link.Model.Grids.Count(x => x.Direction == "X") == 3 && link.Model.Grids.Exists(x => x.Direction == "X" && x.Coordinate == 12), "and its grid lines where they were put");
            Sap("sap_wall", new { sections = new { areas = "W30" }, new_sections = new[] { new { kind = "area", name = "W30", material = "4000Psi", thickness = 0.3 } } });
            Check(link.Model.AreaAssigns.TrueForAll(x => x.Section == "W30") && Tables(S2kWriter.Write(link.Model, "a.s2k").Text)["AREA SECTION PROPERTIES"].Exists(x => x["Section"] == "W30" && x["Thickness"] == "0.3"), "a wall on its new section");
            // Solid Models' "+": a solid property on a material added with the "+" in its form (the coordinator for Ahmed, 2027-01-02).
            Sap(SapSolids.Kind, new { type = "Prism 1", sections = new { solids = "Rock" }, new_sections = new object[] { new { kind = "material", name = "C30", type = "Concrete", grade = "C30/37", values = new { E = 33e6, U = 0.2, A = 1e-5, WEIGHTPERVOLUME = 25, FC = 30000 } }, new { kind = "solid", name = "Rock", material = "C30", angle_a = 30, angle_b = 0, angle_c = 0, incompatible = false } } });
            void Rock(StructuralModel m, string when)
            {
                var t = Tables(S2kWriter.Write(m, "a.s2k").Text);
                Check(t["SOLID PROPERTY DEFINITIONS"].Exists(x => x["SolidProp"] == "Rock" && x["Material"] == "C30" && x["MatAngleA"] == "30" && x["InComp"] == "No") && t["SOLID PROPERTY DEFINITIONS"].Exists(x => x["SolidProp"] == "Solid1"), $"the solid property, {when}");
                Check(t["SOLID PROPERTY ASSIGNMENTS"].Count == 60 && t["SOLID PROPERTY ASSIGNMENTS"].TrueForAll(x => x["SolidProp"] == "Rock"), $"all 60 solids on it, {when}");
                Check(t["MATERIAL PROPERTIES 02 - BASIC MECHANICAL PROPERTIES"].Exists(x => x["Material"] == "C30" && Math.Abs(double.Parse(x["E1"], CultureInfo.InvariantCulture) / ModelUnits.Factor(ModelUnits.Dim.Stress, new CsiProMax.Model.Units { Force = "kN", Length = "m", Temperature = "C" }, m.Units) - 33e6) < 1), $"its material, {when}");
            }
            Rock(link.Model, "new");
            var dir = Directory.CreateTempSubdirectory("cpm-rock-").FullName;
            try { var to = Path.Combine(dir, "a.SDB"); link.SaveAsProgramFile(to); Rock(ProgramModelOpen.Open(to).Model, "saved as .SDB and read back"); }
            finally { Directory.Delete(dir, true); }
            try { Sap("sap_2d_frames", new { grid = new { x = new[] { 0.0, 4 } } }); Check(false, "refused"); } catch (Exception ex) { Check(ex.Message.Contains("has 3 lines along X, not 2"), ex.Message); }
            var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            Check(page.Contains(": sapTplNewSection(f, u, b.dataset.plus, b.previousElementSibling));") && page.Contains("sap.new_sections = own; if (grid) sap.grid = grid;") && !page.Contains("SAP2000's grid form for a template is not in the Engine yet"), "the form has both");
        });

        yield return ("sap2000 templates: Solid Models makes SAP2000's four types, in a new model and added to one, and saves as .SDB", () =>
        {
            foreach (var (type, joints, solids, held) in new[] { ("Thick Arch", 924, 600, 164), ("Variable Arch", 1344, 900, 204), ("Prism 1", 120, 60, 24), ("Block", 594, 400, 54) })
            {
                var link = new OfflineEtabs(ModelEdit.New("x"));
                ModelerTools.All.Single(x => x.Name == "new_model").Invoke(JsonDocument.Parse(JsonSerializer.Serialize(new { title = "T", program = "sap2000", template = SapSolids.Kind, sap = new { type } })).RootElement, link);
                void Same(StructuralModel m, string when)
                {
                    var all = SapOtherObjects.List(m).Where(o => o.Kind == "solid").ToList();
                    var g = Geometry(S2kWriter.Write(m, "a.s2k").Text);
                    Check(all.Count == solids && g.Joints.Count == joints && g.Restrained.Count == held, $"{type}, {when}: {all.Count} solids, {g.Joints.Count} joints, {g.Restrained.Count} held");
                    // SAP2000's order of the corners (1 + x + 2y + 4z): the three edges from corner 1 are right-handed.
                    foreach (var s in all)
                    {
                        double[] D(int i) => [.. s.Points[i].Zip(s.Points[0], (a, b) => a - b)];
                        var (a, b, c) = (D(1), D(2), D(4));
                        Check(a[0] * (b[1] * c[2] - b[2] * c[1]) - a[1] * (b[0] * c[2] - b[2] * c[0]) + a[2] * (b[0] * c[1] - b[1] * c[0]) > 0, $"{type}: solid {s.Name} is inside out");
                    }
                }
                Same(link.Model, "new");
                var dir = Directory.CreateTempSubdirectory("cpm-solid-").FullName;
                try { var to = Path.Combine(dir, "a.SDB"); link.SaveAsProgramFile(to); Same(ProgramModelOpen.Open(to).Model, "saved and read back"); }
                finally { Directory.Delete(dir, true); }
                // The grid as in SAP2000's own files of 2027-01-02 (TA, VA, P1, BL): an arch makes GLOBAL cylindrical.
                static string Grid(StructuralModel m)
                {
                    var t = S2kWriter.Write(m).Text;
                    List<Dictionary<string, string>> Rows(string table) => [.. t.Split($"\"{table}\"")[1].Split("TABLE:")[0].Split('\n').Where(l => l.Contains('=')).Select(l => l.Trim().Split("   ").Select(f => f.Split('=', 2)).ToDictionary(f => f[0], f => f[1]))];
                    return Rows("COORDINATE SYSTEMS")[0]["Type"] + " " + string.Join(" ", Rows("GRID LINES").Select(r => r["AxisDir"] + r["GridID"] + "=" + r[r["AxisDir"] == "T" ? "TAngle" : "XRYZCoord"]).Where(x => x[0] != 'T' || x.StartsWith("T2=") || x.StartsWith("T21=")));
                }
                var grid = type switch { "Thick Arch" => "Cylindrical RA=18 RB=20 T2=49.5 T21=135 ZZ1=0 ZZ2=20", "Variable Arch" => "Cylindrical RA=28 RB=36 RC=40 T2=49.5 T21=135 ZZ1=0 ZZ2=20 ZZ3=30",
                    "Prism 1" => "Cartesian XA=-10 XC=-7 XD=8 XB=10 Y1=-15 Y3=-12 Y4=3 Y2=15 ZZ1=0 ZZ2=20", _ => "Cartesian XA=-20 XB=20 Y1=-20 Y2=20 ZZ1=0 ZZ2=50" };
                Check(Grid(link.Model) == grid, $"{type}: the grid is {Grid(link.Model)}");
                if (type == "Thick Arch")
                {
                    // Its lines and a level changed in the saved file.
                    var at = Directory.CreateTempSubdirectory("cpm-round-").FullName;
                    try
                    {
                        string Kept(string name) { var to = Path.Combine(at, name); link.SaveAsProgramFile(to); return Grid(ProgramModelOpen.Open(to).Model); }
                        Check(Kept("a.SDB") == grid, "the cylindrical grid is not in the saved file");
                        link = new OfflineEtabs(ProgramModelOpen.Open(Path.Combine(at, "a.SDB")).Model, Path.Combine(at, "a.SDB"));
                        var rows = link.Model.DefinitionTables!["Grid Lines"];
                        rows.RemoveAll(r => r["AxisDir"] == "T" && r["GridID"] != "2" && r["GridID"] != "21");
                        rows.Insert(1, new(rows[0]) { ["GridID"] = "M", ["XRYZCoord"] = "19" });
                        link.Model.Stories[1].Height = 21;
                        Check(Kept("b.SDB") is "Cylindrical RA=18 RM=19 RB=20 T2=49.5 T21=135 ZZ1=0 ZZ2=21", "changed: " + Kept("c.SDB"));
                    }
                    finally { Directory.Delete(at, true); }
                }
                if (type != "Prism 1") continue;
                EditTools.All.Single(x => x.Name == "add_template").Invoke(JsonDocument.Parse(JsonSerializer.Serialize(new { kind = SapSolids.Kind, sap = new { type, origin = new[] { 100.0, 0, 0, 0, 0, 0 } } })).RootElement, link);
                Check(SapOtherObjects.List(link.Model).Count(o => o.Kind == "solid") == 120, "the second prism is not beside the first");
                RoundTrip(link.Model, "two prisms");
            }
        });

        yield return ("sap2000 templates: Locate Origin and Add to Model From Template place the template on the model's own sections", () =>
        {
            // Pictured 2026-12-22 (forms-1222, C2 and C8). A new model located at X 10, Y 5, turned 90 degrees about Z.
            var link = new OfflineEtabs(ModelEdit.New("x"));
            var m = Model(link, "sap_2d_trusses", new { type = "Sloped Truss", origin = new[] { 10.0, 5, 0, 90, 0, 0 } });
            var g = Geometry(S2kWriter.Write(m, "a.s2k").Text);
            Check(g.Joints.Contains("(10,0.5,0)") && g.Joints.Contains("(10,9.5,0)") && g.Joints.Count == 7, $"the truss is turned about its origin and moved: {string.Join(" ", g.Joints.Take(4))}");
            Check(m.DefinitionTables!["Coordinate Systems"].Single()["Name"] == "CSYS1" && m.DefinitionTables["Grid Lines"].Count(r => r["AxisDir"] == "X") == 7, "its grid lines are in CSYS1");
            RoundTrip(m, "located truss");

            // Added to that model: one joint is shared (the truss's end at the origin of the wall), the rest are new.
            var add = EditTools.All.Single(x => x.Name == "add_template");
            JsonObject Add(object a) => (JsonObject)add.Invoke(JsonDocument.Parse(JsonSerializer.Serialize(a)).RootElement, link);
            var frame = m.FrameSections[0].Name; var shell = m.ShellSections[0].Name; int frames = m.LineAssigns.Count, areas = m.AreaAssigns.Count;
            var r = Add(new { kind = "sap_2d_frames", sap = new { type = "Portal", sections = new { beams = frame, columns = frame }, origin = new[] { 16.0, 0.5, 0, 0, 0, 0 } } });
            Check((int)r["frames"]! == 10 && (int)r["joints"]! == 8 && (string)r["coordinate_system"]! == "CSYS2", $"portal: 10 frames on 8 new joints, one shared, its grid in CSYS2 ({r.ToJsonString()})");
            Check(link.Model.LineAssigns.Count == frames + 10 && link.Model.LineAssigns.TakeLast(10).All(l => l.Section == frame), "on the model's own section");
            r = Add(new { kind = "sap_shells", sap = new { type = "Barrel Shell", sections = new { areas = shell }, gridlines = false, origin = new[] { 0.0, 0, 20, 0, 0, 0 } } });
            Check((int)r["areas"]! == 64 && link.Model.AreaAssigns.Count == areas + 64 && (string)r["coordinate_system"]! == "", $"barrel: 64 areas, no grid lines ({r.ToJsonString()})");
            r = Add(new { kind = "sap_beam", sap = new { sections = new { beams = frame }, origin = new[] { 0.0, 40, 0, 0, 0, 0 } } });
            Check((int)r["frames"]! == 2, "a beam of two spans");
            RoundTrip(link.Model, "the model with all three");
            foreach (var (bad, says) in new (object, string)[] {
                (new { kind = "sap_wall", sap = new { sections = new { areas = "No such" } } }, "no area section"),
                (new { kind = "sap_wall", sap = new { sections = new { areas = shell }, origin = new[] { 0.0, 0, 0, 10, 10, 0 } } }, "one rotation at a time") })
            {
                string? why = null; try { Add(bad); } catch (Exception e) { why = e.Message; }
                Check(why?.Contains(says) == true, $"refused by name: {says} ({why})");
            }
        });

        yield return ("sap2000 templates: 2D Frames, 3D Frames, Wall and Flat Slab make SAP2000's counts", () =>
        {
            var link = new OfflineEtabs(ModelEdit.New("x"));
            // SAP2000 26.3's own Portal, Concentric and Open Frame models (exported on Ahmed's PC, 2026-12-04).
            var g = Geometry(S2kWriter.Write(Model(link, "sap_2d_frames", new { type = "Portal" }), "a.s2k").Text);
            Check(g.Joints.Count == 9 && g.Frames.Count == 10 && g.Restrained.SetEquals(["(-6,0,0)F", "(0,0,0)F", "(6,0,0)F"]), $"portal default: 9 joints, 10 frames, centred, 2D pins ({g.Joints.Count}, {g.Frames.Count}, {string.Join(" ", g.Restrained)})");
            g = Geometry(S2kWriter.Write(Model(link, "sap_2d_frames", new { type = "Portal", values = new { stories = 3, bays = 2, story_height = 3.0, bay_width = 6.0 } }), "a.s2k").Text);
            Check(g.Joints.Count == 12 && g.Frames.Count == 9 + 6 && g.Joints.Contains("(6,0,9)"), $"portal 3x2: 12 joints, 15 frames, top right corner at (6, 0, 9) ({g.Joints.Count}, {g.Frames.Count})");
            g = Geometry(S2kWriter.Write(Model(link, "sap_2d_frames", new { type = "Braced (Concentric)" }), "a.s2k").Text);
            Check(g.Joints.Count == 12 && g.Frames.Count == 18 && Has(g, "(-3,0,0)", "(3,0,3)") && Has(g, "(-3,0,3)", "(3,0,0)") && Has(g, "(-3,0,3)", "(3,0,6)")
                && !Has(g, "(-9,0,0)", "(-3,0,3)") && g.Restrained.Count == 4, $"concentric default: 3 bays, an X of whole braces in the middle bay only ({g.Joints.Count}, {g.Frames.Count})");
            g = Geometry(S2kWriter.Write(Model(link, "sap_2d_frames", new { type = "Braced (Concentric)", values = new { bays = 4 } }), "a.s2k").Text);
            Check(g.Frames.Count == 26 && Has(g, "(-6,0,0)", "(0,0,3)") && Has(g, "(6,0,3)", "(12,0,0)") && !Has(g, "(-12,0,0)", "(-6,0,3)") && !Has(g, "(0,0,0)", "(6,0,3)"),
                $"concentric 4 bays: X braces in the 2nd and 4th bays only ({g.Frames.Count})");
            g = Geometry(S2kWriter.Write(Model(link, "sap_2d_frames", new { type = "Braced (Eccentric)" }), "a.s2k").Text);
            Check(g.Joints.Count == 16 && g.Frames.Count == 18 && Has(g, "(-3,0,0)", "(-0.5,0,3)") && Has(g, "(0.5,0,3)", "(3,0,0)") && Has(g, "(-3,0,3)", "(3,0,3)"),
                $"eccentric default: braces meet the whole beam either side of a 1 m gap in the middle bay ({g.Joints.Count}, {g.Frames.Count})");

            g = Geometry(S2kWriter.Write(Model(link, "sap_3d_frames", new { type = "Open Frame Building" }), "a.s2k").Text);
            Check(g.Joints.Count == 36 && g.Frames.Count == 58 && g.Restrained.Count == 12 && g.Restrained.All(r => r.EndsWith('P')) && g.Joints.Contains("(-9,-6,0)") && g.Joints.Contains("(9,6,6)"),
                $"open frame default: 2 stories, 3 x 2 bays, centred, pinned ({g.Joints.Count}, {g.Frames.Count}, {g.Restrained.Count})");
            g = Geometry(S2kWriter.Write(Model(link, "sap_3d_frames", new { type = "Open Frame Building", values = new { stories = 2, bays_x = 2, bays_y = 1, story_height = 3.0, bay_width_x = 5.0, bay_width_y = 4.0 } }), "a.s2k").Text);
            Check(g.Frames.Count == 2 * 6 + 2 * 7 && g.Restrained.Count == 6, $"open frame 2x1, 2 stories: 12 columns and 14 beams, 6 supports ({g.Frames.Count}, {g.Restrained.Count})");
            g = Geometry(S2kWriter.Write(Model(link, "sap_3d_frames", new { type = "Perimeter Frame Building", values = new { stories = 1, bays_x = 3, bays_y = 3 } }), "a.s2k").Text);
            Check(g.Frames.Count == 12 + 12 && g.Restrained.Count == 12, $"perimeter 3x3: 12 columns and 12 beams on the edges ({g.Frames.Count})");
            g = Geometry(S2kWriter.Write(Model(link, "sap_3d_frames", new { type = "Flat Plate Building", values = new { stories = 1, bays_x = 2, bays_y = 2, divisions_x = 3, divisions_y = 2 } }), "a.s2k").Text);
            Check(g.Areas.Count == 4 && g.Frames.Count == 9, $"flat plate 2x2 bays: a slab per bay and 9 columns ({g.Areas.Count}, {g.Frames.Count})");
            var plate = Model(link, "sap_3d_frames", new { type = "Flat Plate Building", values = new { stories = 1, bays_x = 2, bays_y = 2, divisions_x = 3, divisions_y = 2 } });
            var mesh = AssignTables.Row(plate.AreaAssigns[0], "Area Auto Mesh Assignments");
            Check(mesh.GetValueOrDefault("MeshType") == "Number of Elements" && mesh.GetValueOrDefault("Number1") == "3" && mesh.GetValueOrDefault("Number2") == "2", "each slab is auto meshed 3 x 2, as SAP2000 assigns it");
            g = Geometry(S2kWriter.Write(Model(link, "sap_3d_frames", new { type = "Beam-Slab Building" }), "a.s2k").Text);
            Check(g.Joints.Count == 264 && g.Frames.Count == 620 && g.Areas.Count == 150, $"beam-slab default as SAP2000 26.3: 10 stories, 5 x 3 bays, a slab per bay ({g.Joints.Count}, {g.Frames.Count}, {g.Areas.Count})");
            g = Geometry(S2kWriter.Write(Model(link, "sap_3d_frames", new { type = "Beam-Slab Building", values = new { stories = 1, bays_x = 1, bays_y = 1, divisions_x = 2, divisions_y = 2 } }), "a.s2k").Text);
            Check(g.Areas.Count == 1 && g.Frames.Count == 4 + 4, $"beam-slab 1 bay: one slab, 4 columns and 4 whole beams ({g.Areas.Count}, {g.Frames.Count})");
            g = Geometry(S2kWriter.Write(Model(link, "sap_3d_frames", new { type = "Perimeter Frame Building" }), "a.s2k").Text);
            Check(g.Joints.Count == 176 && g.Frames.Count == 320 && g.Restrained.Count == 16 && g.Joints.Contains("(-15,-9,30)"), $"perimeter default as SAP2000 26.3: 10 stories, 5 x 3 bays, centred ({g.Joints.Count}, {g.Frames.Count})");

            var wall = Model(link, "sap_wall", new { values = new { divisions_x = 3, divisions_z = 2, width_x = 2.0, width_z = 1.5 } });
            Check(wall.Areas.Count == 6 && wall.Areas.All(a => a.Kind == AreaKind.Wall), "a 3x2 wall: 6 wall shells");
            g = Geometry(S2kWriter.Write(wall, "a.s2k").Text);
            Check(g.Joints.Contains("(3,0,3)") && g.Joints.Contains("(-3,0,0)") && g.Restrained.Count == 4 && g.Restrained.All(r => r.EndsWith('F')), "the wall is centred, reaches (3, 0, 3) and its 4 base joints are fixed");
            g = Geometry(S2kWriter.Write(Model(link, "sap_wall", new { }), "a.s2k").Text);
            Check(g.Joints.Count == 49 && g.Areas.Count == 36 && g.Restrained.Count == 7 && g.Joints.Contains("(-3,0,6)"), $"wall default as SAP2000 26.3: 6 x 6 of 1 m, centred ({g.Joints.Count}, {g.Areas.Count})");

            var slab = Model(link, "sap_flat_slab", new { values = new { divisions_x = 2, divisions_y = 1, width_x = 6.0, width_y = 5.0, middle_strip_x = 3.0, middle_strip_y = 2.0 } });
            Check(slab.Areas.Count == 12 * 6 && slab.PointAssigns.Count(p => p.Restraint == "UX UY UZ") == 6, $"flat slab 2x1 spans, each strip meshed in two: 72 shells, 6 pinned column joints ({slab.Areas.Count})");
            g = Geometry(S2kWriter.Write(slab, "a.s2k").Text);
            Check(g.Joints.Contains("(-4.5,-1,0)") && g.Joints.Contains("(-1.5,1,0)") && g.Joints.Contains("(-5.25,-1.75,0)"), "centred; the strips' edges at -4.5 and -1.5 m, -1 and 1 m, each strip halved");
            g = Geometry(S2kWriter.Write(Model(link, "sap_flat_slab", new { }), "a.s2k").Text);
            Check(g.Joints.Count == 361 && g.Areas.Count == 324 && g.Restrained.Count == 16 && g.Joints.Contains("(-11,-11,0)"), $"slab default as SAP2000 26.3: 3 x 3 spans of 8 m, 4 m middle strips ({g.Joints.Count}, {g.Areas.Count})");
        });

        yield return ("sap2000 templates: shells, trusses, stairs and storage have SAP2000's shapes", () =>
        {
            var link = new OfflineEtabs(ModelEdit.New("x"));
            var dome = Geometry(S2kWriter.Write(Model(link, "sap_shells", new { type = "Spherical Dome", values = new { radius = 10.0, roll_down_angle = 90.0, divisions_angular = 8, divisions_z = 4 } }), "a.s2k").Text);
            Check(dome.Joints.Contains("(0,0,10)") && dome.Joints.Contains("(10,0,0)") && dome.Restrained.Count == 8, "a hemisphere: crown at 10 m, edge ring of 8 pinned joints at z 0");
            Check(dome.Areas.Count == 32, $"8 x 4 shells, triangles at the crown ({dome.Areas.Count})");
            var cyl = Geometry(S2kWriter.Write(Model(link, "sap_shells", new { type = "Cylinder", values = new { height = 6.0, radius = 3.0, divisions_z = 3, divisions_angular = 12 } }), "a.s2k").Text);
            Check(cyl.Areas.Count == 36 && cyl.Joints.Count == 48 && cyl.Joints.Contains("(-3,0,6)"), $"cylinder 12 x 3: 36 shells, 48 joints ({cyl.Areas.Count}, {cyl.Joints.Count})");
            var hp = Geometry(S2kWriter.Write(Model(link, "sap_shells", new { type = "Hyperbolic Paraboloid", values = new { span_x = 8.0, span_y = 8.0, h1 = 3.0, h2 = 5.0, divisions_x = 4, divisions_y = 4 } }), "a.s2k").Text);
            Check(hp.Joints.Contains("(-4,-4,3)") && hp.Joints.Contains("(0,-4,8)") && hp.Joints.Contains("(0,0,8)") && hp.Joints.Contains("(-2,-2,6.75)") && hp.Areas.Count == 64 && hp.Frames.Count == 4,
                "hypar: four patches, H1 at the outer corners, H1 + H2 on the centre lines, 4 columns");
            // Each shell type's SAP2000 26.3 default model: joint and shell counts from its own export.
            foreach (var (type, joints, shells) in new[] { ("Cylinder", 80, 64), ("Barrel Shell", 81, 64), ("Multi-Bay Cylindrical Shell", 225, 192), ("Hyperbolic Paraboloid", 293, 256),
                ("Partial Sphere", 341, 300), ("Spherical Dome", 129, 128), ("Parabolic Dome", 165, 150) })
            {
                var d = Geometry(S2kWriter.Write(Model(link, "sap_shells", new { type }), "a.s2k").Text);
                Check(d.Joints.Count == joints && d.Areas.Count == shells, $"{type}: {joints} joints and {shells} shells as SAP2000 makes it ({d.Joints.Count}, {d.Areas.Count})");
            }
            var barrel = Model(link, "sap_shells", new { type = "Multi-Bay Cylindrical Shell", values = new { length = 10.0, radius = 5.0, roll_down_angle = 30.0, divisions_axial = 5, divisions_angular = 4, bays_y = 2 } });
            Check(barrel.Areas.Count == 40, "two barrels of 5 x 4 shells");

            var stairs = Model(link, "sap_staircases", new { type = "Staircase 2", values = new { stories = 1, story_height = 3.0, stair_length = 3.0, left_width = 1.0, right_width = 1.0, opening = 0.0, width_1 = 1.0, width_2 = 1.0, max_mesh = 1.0 } });
            var sg = Geometry(S2kWriter.Write(stairs, "a.s2k").Text);
            Check(sg.Joints.Contains("(-2.5,1,1.5)") && sg.Joints.Contains("(1.5,-1,3)") && sg.Joints.Contains("(2.5,1,3)") && sg.Joints.Contains("(1.5,1,0)"),
                "centred: up the +Y lane to a left landing at 1.5 m, then up the -Y lane to a right landing at 3 m");
            // Each staircase and storage structure's SAP2000 26.3 default model: joint and shell counts from its own export.
            foreach (var (kind, type, joints, shells) in new[] { ("sap_staircases", "Staircase 1", 1061, 864), ("sap_staircases", "Staircase 2", 1061, 864), ("sap_staircases", "Spiral Staircase", 365, 288),
                ("sap_storage", "Water Tower Type 1", 480, 464), ("sap_storage", "Water Tower Type 2", 528, 512), ("sap_storage", "Circular Silo", 528, 512) })
            {
                var d = Geometry(S2kWriter.Write(Model(link, kind, new { type }), "a.s2k").Text);
                Check(d.Joints.Count == joints && d.Areas.Count == shells, $"{type}: {joints} joints and {shells} shells as SAP2000 makes it ({d.Joints.Count}, {d.Areas.Count})");
            }
            Check(stairs.Areas.Any(a => a.Kind == AreaKind.Ramp), "the flights are sloped shells");
            var spiral = Geometry(S2kWriter.Write(Model(link, "sap_staircases", new { type = "Spiral Staircase", values = new { t1 = 0.0, t2 = 360.0, inner_radius = 0.5, outer_radius = 2.0, total_height = 4.0, divisions_angular = 8, divisions_radial = 1 } }), "a.s2k").Text);
            Check(spiral.Joints.Contains("(2,0,4)") && spiral.Joints.Contains("(2,0,0)") && spiral.Areas.Count == 8, "a full turn rising 4 m");

            var silo = Model(link, "sap_storage", new { type = "Circular Silo", values = new { divisions_angular = 8, max_spacing_z = 5.0 }, rows = new[] { new[] { 0.0, 2 }, new[] { 5.0, 8 }, new[] { 20.0, 8 } } });
            var si = Geometry(S2kWriter.Write(silo, "a.s2k").Text);
            Check(si.Joints.Contains("(4,0,20)") && si.Joints.Contains("(1,0,0)") && si.Areas.Count == 8 * (2 + 3), $"silo: hopper from 2 to 8 m, 15 m wall meshed at 5 m ({si.Areas.Count})");
            Check(silo.Stories.Select(s => s.Name).SequenceEqual(["Z1", "Z2", "Z3"]), "the levels are the rows' elevations, Z1 to Z3");
        });

        yield return ("sap2000 templates: the trusses and towers are SAP2000 26.3's own default models (read from its .s2k export, 2026-12-04)", () =>
        {
            var link = new OfflineEtabs(ModelEdit.New("x"));
            // Joint and frame counts of SAP2000 26.3's default model of each type, exported on Ahmed's PC.
            foreach (var (type, joints, frames) in new[] { ("Sloped Truss", 7, 11), ("Vertical Truss", 8, 16), ("Pratt Truss", 22, 41), ("Roof Truss", 761, 2888), ("Transmission Tower 1", 72, 132),
                ("Transmission Tower 2", 20, 72), ("Transmission Tower 3", 36, 80), ("Transmission Tower 4", 39, 60) })
            {
                var g = Geometry(S2kWriter.Write(Model(link, type.EndsWith("Truss") && type != "Roof Truss" ? "sap_2d_trusses" : "sap_3d_trusses", new { type }), "a.s2k").Text);
                Check(g.Joints.Count == joints && g.Frames.Count == frames, $"{type}: {joints} joints and {frames} frames as SAP2000 makes it ({g.Joints.Count}, {g.Frames.Count})");
            }

            // Sloped Truss: a Warren truss centred on the origin, pin left (U1 U2 U3 R1 R3), roller right (U2 U3 R1 R3),
            // the diagonals released T and M3 at the bottom end and M3 at the top.
            var sloped = Model(link, "sap_2d_trusses", new { type = "Sloped Truss" });
            var sg = Geometry(S2kWriter.Write(sloped, "a.s2k").Text);
            Check(sg.Joints.SetEquals(["(-4.5,0,0)", "(-1.5,0,0)", "(1.5,0,0)", "(4.5,0,0)", "(-3,0,3)", "(0,0,3)", "(3,0,3)"]), "sloped: bottom chord -4.5 to 4.5, top nodes over the middle of each division at 3 m");
            Check(Has(sg, "(-1.5,0,0)", "(-3,0,3)") && Has(sg, "(-1.5,0,0)", "(0,0,3)") && !Has(sg, "(-1.5,0,0)", "(-1.5,0,3)"), "sloped: diagonals both ways, no verticals");
            Check(sloped.PointAssigns.Select(p => p.Restraint).Order().SequenceEqual(["UX UY UZ RX RZ", "UY UZ RX RZ"]), "sloped: a pin and a roller, each with R1 and R3 held");
            var text = S2kWriter.Write(sloped, "a.s2k").Text;
            Check(text.Split('\n').Count(l => l.Contains("TI=Yes") && l.Contains("M3I=Yes") && l.Contains("M3J=Yes") && !l.Contains("M2I=Yes")) == 6, "sloped: the 6 diagonals released T, M3 at the start and M3 at the end");
            // Pratt Truss: 10 diagonals released (T and M3 at the bottom end, M3 at the top); the 11 verticals carry no releases.
            var pratt = S2kWriter.Write(Model(link, "sap_2d_trusses", new { type = "Pratt Truss" }), "a.s2k").Text;
            Check(pratt.Split('\n').Count(l => l.Contains("TI=Yes") && l.Contains("M3I=Yes") && l.Contains("M3J=Yes")) == 10, "pratt: only the 10 diagonals are released");

            // Roof Truss: bottom layer at z 0 pinned at the 16 bay corners, top layer at 1.5 m reaching half a cell past the edge.
            var roof = Model(link, "sap_3d_trusses", new { type = "Roof Truss" });
            var rg = Geometry(S2kWriter.Write(roof, "a.s2k").Text);
            Check(rg.Joints.Contains("(-13.5,-13.5,0)") && rg.Joints.Contains("(-14.25,-14.25,1.5)") && roof.PointAssigns.Count(p => p.Restraint == "UX UY UZ") == 16, "roof: bottom grid at z 0 with 16 pins, top grid at 1.5 m");
            Check(Has(rg, "(-13.5,-13.5,0)", "(-14.25,-14.25,1.5)"), "roof: each bottom joint braced to the top joints round it");

            // Towers: Tower 1's braces start 0.3 up the leg and end 0.3 of the width along the ring above; Tower 4 is a triangle.
            var t1 = Geometry(S2kWriter.Write(Model(link, "sap_3d_trusses", new { type = "Transmission Tower 1" }), "a.s2k").Text);
            Check(Has(t1, "(-4.7,-4.7,1.2)", "(-4,-1.6,4)") && Has(t1, "(-1,-1,22)", "(1,1,22)"), "tower 1: a and b of the rows, and the plan X at the top");
            var t4 = Geometry(S2kWriter.Write(Model(link, "sap_3d_trusses", new { type = "Transmission Tower 4" }), "a.s2k").Text);
            Check(t4.Joints.Contains("(0,2.3094,0)") && t4.Joints.Contains("(-2,-1.1547,1.5)") && t4.Restrained.Count == 3, "tower 4: a triangle of side 4 round the origin, 3 supports");
            var own = Geometry(S2kWriter.Write(Model(link, "sap_3d_trusses", new { type = "Transmission Tower 3", rows = new[] { new[] { 0.0, 6, 0, 0 }, new[] { 10.0, 2, 0.5, 1 } } }), "a.s2k").Text);
            Check(Has(own, "(-2,-2,5)", "(-1,1,10)") && Has(own, "(-1,1,10)", "(1,-1,10)"), "the table's own rows: a brace from half up the leg to the next corner, plan diagonals");
        });

        yield return ("sap2000 templates: Underground Concrete is SAP2000 26.3's own six models, loads and soil included (its exports, 2026-12-04)", () =>
        {
            var link = new OfflineEtabs(ModelEdit.New("x"));
            // Joints, shells, restrained joints, uniform and surface pressure load rows, joint forces, joint pattern
            // values and area springs, as each type's export has them.
            foreach (var (type, joints, shells, held, uniform, surface, forces, patterns, springs) in new[] {
                ("Top Slab", 91, 72, 36, 144, 0, 0, 0, 0), ("Bottom Slab", 91, 72, 4, 0, 0, 108, 0, 72), ("Riser", 180, 144, 36, 144, 432, 0, 540, 0),
                ("Top Section", 235, 216, 36, 288, 432, 0, 705, 0), ("Bottom Section", 235, 216, 4, 144, 432, 72, 705, 72), ("3-Sided Bridge", 195, 168, 26, 240, 288, 0, 585, 0) })
            {
                var t = Tables(S2kWriter.Write(Model(link, "sap_underground", new { type }), "a.s2k").Text);
                int N(string table) => t.GetValueOrDefault(table)?.Count ?? 0;
                Check(N("JOINT COORDINATES") == joints && N("CONNECTIVITY - AREA") == shells && N("JOINT RESTRAINT ASSIGNMENTS") == held, $"{type}: {joints} joints, {shells} shells, {held} restrained ({N("JOINT COORDINATES")}, {N("CONNECTIVITY - AREA")}, {N("JOINT RESTRAINT ASSIGNMENTS")})");
                Check(N("AREA LOADS - UNIFORM") == uniform && N("AREA LOADS - SURFACE PRESSURE") == surface && N("JOINT LOADS - FORCE") == forces, $"{type}: its load rows ({N("AREA LOADS - UNIFORM")}, {N("AREA LOADS - SURFACE PRESSURE")}, {N("JOINT LOADS - FORCE")})");
                Check(N("JOINT PATTERN ASSIGNMENTS") == patterns && N("AREA SPRING ASSIGNMENTS") == springs, $"{type}: joint patterns and springs ({N("JOINT PATTERN ASSIGNMENTS")}, {N("AREA SPRING ASSIGNMENTS")})");
            }
            double V(string s) => double.Parse(s, CultureInfo.InvariantCulture);
            var top = Tables(S2kWriter.Write(Model(link, "sap_underground", new { type = "Top Section" }), "a.s2k").Text);
            // Cover soil at 3.6576 m, the 0.6096 m below the water table at 3.048 m submerged: SAP2000's 62.97210672 kN/m².
            Check(top["AREA LOADS - UNIFORM"].Any(r => r["LoadPat"] == "COVSOIL" && Math.Abs(V(r["UnifLoad"]) + 62.97210672) < 1e-6), "cover soil as SAP2000 has it");
            Check(top["COMBINATION DEFINITIONS"].Any(r => r["CaseName"] == "LAT_SUBM_SOIL" && V(r["ScaleFactor"]) == 0), "COMB1 leaves the submerged soil out, as SAP2000's does");
            var bottom = Tables(S2kWriter.Write(Model(link, "sap_underground", new { type = "Bottom Section" }), "a.s2k").Text);
            // Joint forces round the top edge: each joint its share of the edge; a long-side joint 0.3175 m of 11.5824 m.
            Check(bottom["JOINT LOADS - FORCE"].Count(r => r["LoadPat"] == "TRAFFIC" && Math.Abs(V(r["F3"]) + 0.79257906) < 1e-6) == 22, "traffic on the long sides' joints as SAP2000 has it");
            Check(bottom["JOINT LOADS - FORCE"].Count(r => r["LoadPat"] == "COVSOIL" && Math.Abs(V(r["F3"]) + 14.5936763598) < 1e-6) == 22, "cover soil on the long sides' joints as SAP2000 has it");
            Check(bottom["JOINT PATTERN ASSIGNMENTS"].Any(r => r["Pattern"] == "LatSubmSoil" && Math.Abs(V(r["Value"]) - 43.32211935) < 1e-6), "the submerged soil at the floor as SAP2000 has it");
            Check(link.Model.LoadPatterns.Select(p => p.Name).SequenceEqual(["SELF", "WATER", "LAT_SUBM_SOIL", "TRAFFIC", "LATSOIL", "LAT_UNI", "COVSOIL"]), "SAP2000's load patterns, in its order");
            // Without the water table: no WATER or LAT_SUBM_SOIL, the soil dry (SAP2000's export without it).
            var dry = Tables(S2kWriter.Write(Model(link, "sap_underground", new { type = "Bottom Section", values = new { water_table = 0 } }), "a.s2k").Text);
            Check(!dry.ContainsKey("AREA LOADS - SURFACE PRESSURE") || dry["AREA LOADS - SURFACE PRESSURE"].All(r => r["LoadPat"] == "LATSOIL"), "no water pressures without the water table");
            Check(link.Model.LoadPatterns.Select(p => p.Name).SequenceEqual(["SELF", "TRAFFIC", "LATSOIL", "LAT_UNI", "COVSOIL"]), "no WATER or LAT_SUBM_SOIL patterns without the water table");
            // The 3-Sided Bridge open along Y: walls at the X ends, 3.81 by 1.8288 (SAP2000's export, 2026-12-04).
            var openY = Tables(S2kWriter.Write(Model(link, "sap_underground", new { type = "3-Sided Bridge", values = new { opening_axis_y = 1 } }), "a.s2k").Text);
            Check(openY["JOINT COORDINATES"].Count == 147 && openY["CONNECTIVITY - AREA"].Count == 120 && openY["JOINT PATTERN ASSIGNMENTS"].Count == 441 && openY["AREA LOADS - SURFACE PRESSURE"].Count == 144, "the Y opening's joints, shells and soil as SAP2000 has them");
            Check(openY["JOINT COORDINATES"].Any(r => Math.Abs(V(r["XorR"]) - 3.81) < 1e-9 && Math.Abs(V(r["Y"]) - 1.8288) < 1e-9), "the Y opening's far corner at 3.81, 1.8288");
            // A 0.3048 m haunch: sloped WALL plates across the top corners without loads, the spacing round them SAP2000's.
            var haunch = Tables(S2kWriter.Write(Model(link, "sap_underground", new { type = "3-Sided Bridge", values = new { haunch = 0.3048 } }), "a.s2k").Text);
            Check(haunch["JOINT COORDINATES"].Count == 247 && haunch["CONNECTIVITY - AREA"].Count == 240 && haunch["JOINT RESTRAINT ASSIGNMENTS"].Count == 26 && haunch["AREA LOADS - SURFACE PRESSURE"].Count == 360 && haunch["AREA LOADS - UNIFORM"].Count == 312, "the haunch's joints, shells and loads as SAP2000 has them");
            Check(haunch["JOINT COORDINATES"].Any(r => Math.Abs(V(r["Y"]) - 0.381) < 1e-9 && Math.Abs(V(r["Z"]) - 1.2954) < 1e-9) && haunch["JOINT COORDINATES"].Any(r => Math.Abs(V(r["Y"])) < 1e-9 && Math.Abs(V(r["Z"]) - 0.9144) < 1e-9), "the haunch reaches 0.381 into the top and down to 0.9144");
            // Both default trucks on the Top Slab: TRAFFIC-1 (Other) as joint forces, 12.3252786 kN at each truck's middle joint per plate.
            var trucks = Tables(S2kWriter.Write(Model(link, "sap_underground", new { type = "Top Slab", values = new { truck1_active = 1, truck2_active = 1 } }), "a.s2k").Text);
            Check(trucks["JOINT LOADS - FORCE"].Count == 32 && trucks["JOINT LOADS - FORCE"].Count(r => Math.Abs(V(r["F3"]) + 12.3252786) < 1e-6) == 8 && trucks["JOINT COORDINATES"].Count == 107, "the trucks' joint forces and joints as SAP2000 has them");
            Check(trucks["LOAD PATTERN DEFINITIONS"].Any(r => r["LoadPat"] == "TRAFFIC-1" && r["DesignType"] == "Other") && !trucks["COMBINATION DEFINITIONS"].Any(r => r["CaseName"] == "TRAFFIC-1"), "TRAFFIC-1 of design type Other, not in COMB1");
            var sectionTrucks = Tables(S2kWriter.Write(Model(link, "sap_underground", new { type = "Top Section", values = new { truck1_active = 1, truck2_active = 1 } }), "a.s2k").Text);
            Check(sectionTrucks["JOINT LOADS - FORCE"].Count == 40 && sectionTrucks["JOINT LOADS - FORCE"].All(r => Math.Abs(V(r["M1"]) - 31.284968418) < 1e-6), "the Top Section's truck rows carry M1 as SAP2000 writes it");
            // Holes, SAP2000's layout with the Engine's counts (Ahmed 2026-12-04): the hole left open, the band round it
            // (a quarter of the hole's shorter side) meshed as a ring, every plate edge-constrained, the outer grid only.
            foreach (var (holeType, values, open) in new (string, object, double)[] {
                ("Top Slab", new { holes = 1, hole1_active = 1, hole1_x = 1.8288, hole1_y = 0.9144 }, 0.3048 * 0.3048),
                ("Top Slab", new { holes = 1, hole1_active = 1, hole1_x = 1.8288, hole1_y = 0.9144, hole1_circular = 1 }, 6 * 0.1524 * 0.1524 * Math.Sin(Math.PI / 6)),
                ("Bottom Slab", new { hole1_active = 1, hole2_active = 1 }, 2 * 0.3048 * 0.3048) })
            {
                var hm = Model(link, "sap_underground", new { type = holeType, values });
                var ht = Tables(S2kWriter.Write(hm, "a.s2k").Text);
                var pts = ht["JOINT COORDINATES"].ToDictionary(r => r["Joint"], r => (X: V(r["XorR"]), Y: V(r["Y"])));
                var plate = ht["CONNECTIVITY - AREA"].Sum(r =>
                {
                    var p = Enumerable.Range(1, int.Parse(r["NumJoints"])).Select(k => pts[r["Joint" + k]]).ToList();
                    return Enumerable.Range(0, p.Count).Sum(k => p[k].X * p[(k + 1) % p.Count].Y - p[(k + 1) % p.Count].X * p[k].Y) / 2;
                });
                Check(Math.Abs(plate - (3.6576 * 1.8288 - open)) < 1e-6, $"{holeType}: the plate less its holes ({plate})");
                Check(ht["AREA EDGE CONSTRAINT ASSIGNMENTS"].Count == ht["CONNECTIVITY - AREA"].Count && ht["GRID LINES"].Count(r => r["AxisDir"] != "Z") == 4, $"{holeType}: every plate edge-constrained, the outer grid lines");
                Check(pts.Values.Any(p => Math.Abs(p.X - 1.8288 - 0.2286) < 1e-9 || Math.Abs(p.X - 0.2286 - 0.2286) < 1e-9), $"{holeType}: the band round the hole, a quarter of it wide");
            }
            // Batch 5 (2026-12-04): Load 2 is pattern TRAFFIC-2; a truck on a slab with a hole; the haunch open along Y.
            var load2 = Tables(S2kWriter.Write(Model(link, "sap_underground", new { type = "Top Slab", values = new { truck1_active = 1, truck1_pattern = 2 } }), "a.s2k").Text);
            Check(load2["LOAD PATTERN DEFINITIONS"].Any(r => r["LoadPat"] == "TRAFFIC-2" && r["DesignType"] == "Other") && load2["JOINT LOADS - FORCE"].All(r => r["LoadPat"] == "TRAFFIC-2"), "Load 2 makes TRAFFIC-2");
            var holeTruck = Tables(S2kWriter.Write(Model(link, "sap_underground", new { type = "Top Slab", values = new { holes = 1, hole1_active = 1, hole1_x = 1.8288, hole1_y = 0.9144, truck1_active = 1 } }), "a.s2k").Text);
            Check(holeTruck["JOINT LOADS - FORCE"].Count > 0 && holeTruck["JOINT COORDINATES"].Count(r => r["SpecialJt"] == "Yes") >= 4, "a truck on a slab with a hole: its joint forces and patch joints");
            var haunchY = Tables(S2kWriter.Write(Model(link, "sap_underground", new { type = "3-Sided Bridge", values = new { opening_axis_y = 1, haunch = 0.3048 } }), "a.s2k").Text);
            Check(haunchY["CONNECTIVITY - AREA"].Count == 156 && haunchY["JOINT COORDINATES"].Any(r => Math.Abs(V(r["XorR"]) - 0.381) < 1e-9 && Math.Abs(V(r["Z"]) - 1.2954) < 1e-9), "the haunch open along Y reaches 0.381 into the top from each end wall");
            var holeSlab = Tables(S2kWriter.Write(Model(link, "sap_underground", new { type = "Bottom Slab", values = new { hole1_active = 1, hole2_active = 1 } }), "a.s2k").Text);
            Check(Math.Abs(holeSlab["JOINT LOADS - FORCE"].Where(r => r["LoadPat"] == "TOP").Sum(r => V(r["F3"])) + 14.5939 * 2 * (3.6576 + 1.8288)) < 1e-6, "the edge's line load all there with the edge's own spacing");
            foreach (var refused in new object[] { new { type = "Top Section", values = new { haunch = 0.2 } },
                new { type = "Top Slab", values = new { holes = 1, hole1_active = 1, hole1_x = 3.6 } }, new { type = "Riser", values = new { hole1_active = 1 } },
                new { type = "Top Slab", values = new { truck1_active = 1, truck1_pattern = 0 } }, new { type = "Bottom Slab", values = new { truck1_active = 1 } }, new { type = "Top Slab", values = new { truck1_active = 1, truck1_x = 3.5 } } })
            {
                try { New(link, "sap_underground", refused); throw new Exception($"{JsonSerializer.Serialize(refused)} was not refused"); }
                catch (ToolInputException) { }
            }
        });

        yield return ("sap2000 templates: Pipes and Plates' Straight pipe is SAP2000 26.3's own (its export, 2026-12-04)", () =>
        {
            var link = new OfflineEtabs(ModelEdit.New("x"));
            var t = Tables(S2kWriter.Write(Model(link, "sap_pipes_plates", new { type = "Straight Pipe" }), "a.s2k").Text);
            double V(string s) => double.Parse(s, CultureInfo.InvariantCulture);
            // D 0.3, L 0.6, 24 radial meshes, 0.06 along: 264 joints, 240 shells of T0.01 (A992Fy50), no supports, DEAD.
            Check(t["JOINT COORDINATES"].Count == 264 && t["CONNECTIVITY - AREA"].Count == 240 && !t.ContainsKey("JOINT RESTRAINT ASSIGNMENTS"), $"the pipe's joints and shells ({t["JOINT COORDINATES"].Count}, {t["CONNECTIVITY - AREA"].Count})");
            Check(t["AREA SECTION PROPERTIES"].Single() is var sec && sec["Section"] == "T0.01" && sec["Material"] == "A992Fy50", "one section T0.01 of A992Fy50");
            Check(t["JOINT COORDINATES"].All(r => Math.Abs(Math.Sqrt(V(r["Y"]) * V(r["Y"]) + V(r["Z"]) * V(r["Z"])) - 0.15) < 1e-9 && V(r["XorR"]) > -1e-9 && V(r["XorR"]) < 0.6 + 1e-9), "every joint on the 0.15 m ring between x 0 and 0.6");
            Check(link.Model.LoadPatterns.Select(p => p.Name).SequenceEqual(["DEAD"]), "load pattern DEAD");
            foreach (var refused in new object[] { new { values = new { mesh_size = 0.07 } } })
            {
                try { New(link, "sap_pipes_plates", refused); throw new Exception($"{JsonSerializer.Serialize(refused)} was not refused"); }
                catch (ToolInputException) { }
            }
        });

        // SAP2000 26.3's File menu item for item (pictured 2026-12-16, File/File menu.jpg).
        yield return ("sap2000 forms: the File menu is SAP2000's own, item for item, and an unpictured item says so by name", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var w in new[] { "if (program === \"sap2000\") m.File = sapFileMenu();", "[\"Batch File Control...\", \"m:sapf:batch\"]", "[\"Print Graphics\", \"print\", \"Ctrl+P\"]", "[\"Print Tables...\", \"m:sapf:printTables\", \"Ctrl+Shift+T\"]",
                "[\"Create Report\", \"m:sapf:report\", \"Ctrl+Shift+R\"]", "[\"Modify/Show Comments and Log...\", \"m:etf:log\", \"Ctrl+Shift+C\"]", "[\"Show Input/Log Files...\", \"m:etf:io\", \"Ctrl+Shift+F\"]", "the Engine has no form or writer for it yet, so nothing was done" })
                Check(html.Contains(w), "the SAP2000 File menu lacks " + w);
        });

        // SAP2000 26.3's View menu and its Set 3D View and Set 2D View forms (pictured 2026-12-17, View/*.jpg).
        yield return ("sap2000 forms: the View menu is SAP2000's own, item for item, with its Set 3D View and Set 2D View forms", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            var menu = html[html.IndexOf("function sapViewMenu() {", StringComparison.Ordinal)..html.IndexOf("function sapViewAct(a) {", StringComparison.Ordinal)];
            var labels = System.Text.RegularExpressions.Regex.Matches(menu, "\\[\"([^\"]+)\", (?:\"|\\[\\[)").Select(m => m.Groups[1].Value).Where(l => !l.StartsWith("Measure ", StringComparison.Ordinal)).ToArray();
            Check(labels.SequenceEqual(new[] { "Set 3D View...", "Set 2D View...", "Set Limits...", "Set Display Options...", "Rubber Band Zoom", "Restore Full View", "Previous Zoom", "Zoom In One Step", "Zoom Out One Step",
                "Pan", "Walk", "Measure", "Show Grid", "Show Axes", "Show Selection Only", "Invert View Selection", "Remove Selection From View", "Restore Previous Selection To View", "Show All",
                "Refresh Window", "Refresh View", "DirectX View Settings" }), "the View menu is not SAP2000's: " + string.Join(" | ", labels));
            foreach (var w in new[] { "if (program === \"sap2000\") m.View = sapViewMenu();", "[\"Set 3D View...\", \"m:sapV:3d\", \"Ctrl+Shift+F3\"]", "[\"Set 2D View...\", \"m:sapV:2d\", \"Ctrl+Shift+F2\"]", "[\"Pan\", \"t:pan\", \"Shift+F4\"]",
                "[\"Show Grid\", \"o:grid\", \"Ctrl+D\"]", "[\"Show All\", \"showAll\", \"Ctrl+Shift+A\", !anyHidden]",
                "dialog(\"Set 3D View\"", "<legend>View Direction Angle</legend>", "<legend>Fast View</legend>", ">3-d</button>", "const sapView3dDefault = [225, 35, 60];", "Reset Form to Default Values", "Reset Form to Current Window Settings",
                "dialog(\"Set 2D View\"", "Single click on point to set value; window area to zoom", "rb(\"yz\", \"Y-Z plane\")", "rb(\"xz\", \"X-Z plane\")", "rb(\"xy\", \"X-Y plane\")",
                "<legend>View Direction</legend>", "Front Face", "Back Face", "Large Model Plotted Points Control for this Form", "Plotted Points Ratio", "0 (Minimum:  Recommended)",
                "The Engine draws the front face only, so the view was not changed." })
                Check(html.Contains(w, StringComparison.Ordinal), "SAP2000's View forms lack " + w);
        });

        // SAP2000 26.3's Edit menu and its Replicate, Move and Divide Frames forms (pictured 2026-12-17, Edit/*.jpg).
        yield return ("sap2000 forms: the Edit menu is SAP2000's own, item for item, with its Replicate, Move Selected Objects and Divide Selected Frames forms", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            var menu = html[html.IndexOf("function sapEditMenu(engine) {", StringComparison.Ordinal)..html.IndexOf("async function sapEditAct(a) {", StringComparison.Ordinal)];
            foreach (var w in new[] { "Undo", "Redo", "Cut", "Copy", "Paste...", "Delete", "Add to Model From Template...", "Interactive Database Editing...", "Replicate...", "Extrude", "Move...",
                "Edit Points", "Edit Lines", "Edit Areas", "Edit Solids", "Select Duplicates", "Merge Duplicates...", "Change Labels...",
                "Divide Frames...", "Join Frames", "Trim/Extend Frames...", "Edit Curved Frame Geometry...", "Edit Cable Geometry...", "Edit Tendon Profile..." })
                Check(menu.Contains("[\"" + w + "\"", StringComparison.Ordinal), "SAP2000's Edit menu lacks " + w);
            Check(menu.IndexOf("[\"Replicate...\"", StringComparison.Ordinal) < menu.IndexOf("[\"Extrude\", ext", StringComparison.Ordinal) && menu.IndexOf("[\"Extrude\", ext", StringComparison.Ordinal) < menu.IndexOf("[\"Move...\"", StringComparison.Ordinal)
                && menu.IndexOf("[\"Select Duplicates\"", StringComparison.Ordinal) < menu.IndexOf("[\"Change Labels...\"", StringComparison.Ordinal), "the Edit menu is not in SAP2000's order");
            foreach (var w in new[] { "if (program === \"sap2000\") m.Edit = sapEditMenu(m.Edit);", "[\"Interactive Database Editing...\", \"m:ete:idb\", \"Ctrl+E\"]", "[\"Move...\", \"m:sapE:move\", \"Ctrl+M\", !any]", "[\"Replicate...\", \"m:sapE:replicate\", \"Ctrl+R\", !any]",
                // Replicate: three tabs, SAP2000's boxes and defaults, the options form's tabs and boxes.
                "dialog(\"Replicate\", `<div class=\"itabs\"><button class=\"on\" data-page=\"linear\">Linear</button><button data-page=\"radial\">Radial</button><button data-page=\"mirror\">Mirror</button></div>",
                "<legend>Increments</legend>", "<legend>Increment Data</legend>", "<legend>Rotate About Line</legend>", "<legend>Mirror About Plane</legend>", "Modify/Show Replicate Options...", "active boxes are selected", "Delete Original Objects", "Reset Form to Default Values",
                "const sapRepDefaults = {dx: \"0.\", dy: \"0.\", dz: \"0.\", n: \"1\", axis: \"x\", a1: \"0.\", a2: \"0.\", rn: \"1\", ang: \"90.\", plane: \"z\", x1: \"0.\", y1: \"0.\", x2: \"0.\", y2: \"1.\"};",
                "dialog(\"Replicate Options\"", "Rotate local axes, where applicable", "Merge joint force loads, frame span<br>loads, frame mass and area mass", "\"Frame Design Overwrites\", [\"Steel\", \"Concrete\", \"Aluminum\", \"Cold Formed\"]",
                "eteApply(d, \"replicate_objects\", args, close",
                // Move Selected Objects and Divide Selected Frames.
                "dialog(\"Move Selected Objects\"", "Change Coordinates by:", "eteApply(d, \"move_objects\", {objects, dx: v[0], dy: v[1], dz: v[2]}, close",
                "dialog(\"Divide Selected Frames\"", "Divide Options for Selected Straight Frame Objects", "Divide into Specified Number of Frames", "Last/First Length Ratio", "Break at Intersections with Selected Joints, Straight Frames, Area Edges and Solid Edges",
                "Divide at Specified Distance from I-end of Frame", "Divide at Intersection with a Coordinate Plane in the Current Coordinate System", "Divide at Intersection with Visible Grid Planes in the Current Coordinate System",
                "eteApply(d, \"divide_frames\", {objects, parts: n}, close, done)", "eteApply(d, \"divide_frames\", {objects, points}, close, done)",
                "SAP2000's form for it is not pictured yet, so the Engine has none and nothing was changed" })
                Check(html.Contains(w, StringComparison.Ordinal), "SAP2000's Edit forms lack " + w);
        });

        // SAP2000 26.3's File > Import and Export submenus and their forms (pictured 2026-12-17: File/Import submenu.jpg,
        // Export submenu.jpg, Import Excel Spreadsheet 1-5, Export Excel Spreadsheet, Export s2k Text File).
        yield return ("sap2000 forms: File > Import and Export are SAP2000's submenus item for item, with its Import Tabular Database and Choose Tables forms", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            var import = html[html.IndexOf("const sapFileImport = [", StringComparison.Ordinal)..html.IndexOf("const sapFileExport = [", StringComparison.Ordinal)];
            var export = html[html.IndexOf("const sapFileExport = [", StringComparison.Ordinal)..html.IndexOf("function sapFileMenu()", StringComparison.Ordinal)];
            string[] Labels(string part) => System.Text.RegularExpressions.Regex.Matches(part, "\\[\"([^\"]+)\", \"m:").Select(m => m.Groups[1].Value).ToArray();
            Check(Labels(import).SequenceEqual(new[] { "SAP2000 MS Access Database .mdb File...", "SAP2000 MS Excel Spreadsheet .xls File...", "SAP2000 .s2k Text File...", "SAP2000 .XML File...",
                "CIS/2 STEP File...", "Steel Detailing Neutral File...", "FrameWorks Plus File...", "Revit .exr File...", "AutoCAD .dxf File...", "IFC .ifc File...", "IGES .igs File...",
                "NASTRAN .dat File...", "STAAD/GTSTRUDL .std/.gti File...", "Modify STRUDL Section Cuts...", "StruCAD*3D File...", "SACS File..." }), "Import is not SAP2000's: " + string.Join(" | ", Labels(import)));
            Check(Labels(export).SequenceEqual(new[] { "SAP2000 MS Access Database .mdb File...", "SAP2000 MS Excel Spreadsheet .xls File...", "SAP2000 .s2k Text File...", "SAP2000 .XML File...",
                "SAFE .F2k Text File...", "CIS/2 STEP File...", "Steel Detailing Neutral File...", "Revit .exr File...", "AutoCAD .dxf File...", "FrameWorks Plus File...", "IGES .igs File...", "SASSI House File",
                "IFC .ifc File...", "Perform3D Text File...", "Perform3D Structure...", "3D Printing .stl File...", "Export Web Graphics..." }), "Export is not SAP2000's: " + string.Join(" | ", Labels(export)));
            Check(export.Contains("[\"Perform3D Text File...\", \"m:etf:p3dTxt\", \"\", true]") && export.Contains("[\"Perform3D Structure...\", \"m:etf:p3dStr\", \"\", true]"), "Perform3D items are greyed as pictured");
            foreach (var w in new[] { "case \"i:xls\": return etiTabular(\"xlsx\");", "case \"x:s2k\": return etfChooseTables(\"s2k\");", "case \"x:xls\": return etfChooseTables(\"excel\");",
                "\"New model\"", "\"Add to existing model\"", "\"Tabular Database Import Options - New Model\"", "\"Joint, Frame, Area, Solid and Link Elements\"", "\"Frames, Areas and Solids\"",
                "Ignore new one except merge frame/cable span loads and frame", "\"Save Named Set...\", \"Show Named Set...\", \"Delete Named Set...\"", "\"Options/Preferences Data\"",
                "submit(d, \"export_tables_file\", {...args, path, format: \"s2k\"}, said)", "s2k: \"Choose Tables for Export to Text File\"", "\"cpm.recent.\" + (program === \"etabs\" ? \"etabs\" : program)" })
                Check(html.Contains(w, StringComparison.Ordinal), "SAP2000's Import/Export forms lack " + w);
        });

        // SAP2000 26.3's File > Print Setup for Graphics is Windows' Print box (pictured 2026-12-17: File/Print Setup for Graphics.jpg).
        yield return ("sap2000 forms: File > Print Setup for Graphics is the Print box as pictured, no longer refused", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            Check(!html.Contains("sapFileNotYet", StringComparison.Ordinal), "the File menu still refuses items by a list");
            var form = html[html.IndexOf("function sapPrintSetup()", StringComparison.Ordinal)..];
            form = form[..form.IndexOf("\n}\n", StringComparison.Ordinal)];
            var at = -1;
            foreach (var w in new[] { "dialog(\"Print\"", "<legend>Printer</legend>", "Name:", "Properties...", "Status:", "Type:", "Where:", "Comment:", "Print to file",
                "<legend>Print range</legend>", "All", "Pages", "Selection", "<legend>Copies</legend>", "Number of copies:", "Collate", "[\"OK\"", "[\"Cancel\"]" })
            {
                var i = form.IndexOf(w, at + 1, StringComparison.Ordinal);
                Check(i > at, "the Print box lacks, or has out of order, " + w);
                at = i;
            }
            Check(html.Contains("case \"printSetup\": return sapPrintSetup();", StringComparison.Ordinal), "File > Print Setup for Graphics does not open the Print box");
        });

        yield return ("sap2000 templates: wrong numbers and unknown sections are refused", () =>
        {
            var link = new OfflineEtabs(ModelEdit.New("x"));
            foreach (var (kind, sap) in new (string, object)[]
            {
                ("sap_2d_frames", new { values = new { bays = 0 } }),
                ("sap_2d_frames", new { values = new { bays = 1.5 } }),
                ("sap_wall", new { values = new { width_x = -1.0 } }),
                ("sap_shells", new { type = "Spherical Dome", values = new { roll_down_angle = 200.0 } }),
                ("sap_shells", new { type = "Pyramid" }),
                ("sap_3d_frames", new { sections = new { columns = "NoSuch" } }),
                ("sap_storage", new { rows = new[] { new[] { 0.0, 4 }, new[] { 0.0, 6 } } }),
            })
            {
                try { New(link, kind, sap); }
                catch (ToolInputException) { continue; }
                throw new Exception($"{kind} {JsonSerializer.Serialize(sap)} was not refused");
            }
            Check(link.Model.Title == "x", "the model is untouched after a refused template");
        });
    }

    static bool Has((HashSet<string> Joints, HashSet<string> Frames, HashSet<string> Areas, HashSet<string> Restrained) g, string a, string b) =>
        g.Frames.Contains(string.Join("-", new[] { a, b }.Order()));

    static StructuralModel Model(OfflineEtabs link, string kind, object sap) { New(link, kind, sap); return link.Model; }

    /// <summary>An .s2k's tables, each row as its fields.</summary>
    static Dictionary<string, List<Dictionary<string, string>>> Tables(string s2k)
    {
        var tables = new Dictionary<string, List<Dictionary<string, string>>>();
        List<Dictionary<string, string>>? now = null; var row = "";
        foreach (var raw in s2k.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith("TABLE:")) { tables[line[6..].Trim().Trim('"')] = now = []; row = ""; continue; }
            if (now is null || line.Trim().Length == 0 || line.StartsWith("END TABLE DATA")) continue;
            row += " " + line.TrimEnd('_');
            if (line.EndsWith('_')) continue;
            now.Add(Row(row)); row = "";
        }
        return tables;
    }
}
