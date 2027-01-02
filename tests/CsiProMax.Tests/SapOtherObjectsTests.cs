using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.CsiTables;
using CsiProMax.Model;
using CsiProMax.S2k;

/// <summary>
/// SAP2000's cables, tendons, solids and links (SapOtherObjects): read from a .s2k as SAP2000's own tables, listed,
/// assigned through the Assign > Cable, Tendon, Solid and Link/Support forms' tool in place, reversed and switched, and
/// written back with every other row and field as the file had it.
/// </summary>
static class SapOtherObjectsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static string Sample(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "samples", name));

    /// <summary>The frame sample as a model of the Engine's own.</summary>
    static StructuralModel Plain() { var m = S2kReader.Read(Sample("sap2000-test-frame.s2k"), "Frame").Model; m.Source = null; return m; }

    /// <summary>The sample frame with a cable, a tendon, a solid and a link on its joints, and a few of their assignments.</summary>
    static string WithOthers()
    {
        var add = string.Join("\r\n", [
            "TABLE:  \"CONNECTIVITY - CABLE\"",
            "   Cable=C1   JointI=1   JointJ=2   Length=3.5   GUID=c-1",
            "   Cable=C2   JointI=3   JointJ=4   Length=3.5   GUID=c-2",
            "",
            "TABLE:  \"CONNECTIVITY - TENDON\"",
            "   Tendon=T1   JointI=1   JointJ=3   Length=5   GUID=t-1",
            "",
            "TABLE:  \"CONNECTIVITY - SOLID\"",
            "   Solid=S1   Joint1=1   Joint2=2   Joint3=3   Joint4=4   Joint5=5   Joint6=6   Joint7=7   Joint8=8   GUID=s-1",
            "",
            "TABLE:  \"CONNECTIVITY - LINK\"",
            "   Link=L1   JointI=2   JointJ=4   GUID=l-1",
            "",
            "TABLE:  \"CABLE SECTION ASSIGNMENTS\"",
            "   Cable=C1   CableSect=CAB1   MatProp=Default   GUID=cs-1",
            "   Cable=C2   CableSect=CAB1   MatProp=Default   GUID=cs-2",
            "",
            "TABLE:  \"SOLID SPRING ASSIGNMENTS\"",
            "   Solid=S1   Type=Simple   Stiffness=10   SimpleType=\"Tension And Compression\"   Face=1   Dir1Type=\"Normal To Face\"   NormalDir=Inward",
            "",
            ""]);
        var text = Sample("sap2000-test-frame.s2k").Replace("\r", "");
        var at = text.IndexOf("END TABLE DATA", StringComparison.Ordinal);
        return (text[..at] + add.Replace("\r", "") + text[at..]).Replace("\n", "\r\n");
    }

    static JsonNode Run(OfflineEtabs link, string tool, object args) =>
        PropertyTools.All.Concat(EditTools.All).Concat(CaseTools.All).First(x => x.Name == tool).Invoke(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, link);

    static List<Dictionary<string, string>> Rows(string text, string table) =>
        CsiTableText.Parse(text).FirstOrDefault(t => t.Key.Equals(table, StringComparison.OrdinalIgnoreCase)).Value ?? [];

    public static IEnumerable<(string Name, Action Body)> All()
    {
        // Ehab's SAP2000 24 field test (issue 802, 2026-12-15): the Modeler's .s2k had TENDON SECTION DEFINITIONS and
        // LINK PROPERTY DEFINITIONS 07 - RUBBER ISOLATOR twice, and what stood only in the second one (the tendon section
        // CPM-TEN, the Rubber Isolator CPM-SLRUB) did not come back from SAP2000 24. Each table is written once now.
        yield return ("sap tendon: a new shape that shares points with the old one keeps its points in order in the file (2026-12-23)", () =>
        {
            const string Head = "File x was saved\r\n\r\nTABLE:  \"TENDON LAYOUT DATA 02 - SEGMENTS\"\r\n";
            static string Text(params (string Type, string X)[] p) => Head + string.Concat(p.Select(x => $"   Tendon=1   SegType=\"{x.Type}\"   XGlobal={x.X}   YGlobal=0   ZGlobal=5\r\n")) + "\r\nEND TABLE DATA\r\n";
            var was = Text(("Start of Tendon", "0"), ("Linear", "5"), ("Linear", "10"));
            var now = Text(("Start of Tendon", "0"), ("Linear", "2"), ("Linear", "5"), ("Linear", "8"), ("Linear", "10"));
            var made = CsiProMax.CsiTables.SourceTables.Merge(CsiProMax.CsiTables.SourceTables.Capture("sap2000", was, was), now, ["TENDON LAYOUT DATA 02 - SEGMENTS"]);
            var at = System.Text.RegularExpressions.Regex.Matches(made, @"XGlobal=(\S+)").Select(m => m.Groups[1].Value);
            Check(string.Join(",", at) == "0,2,5,8,10", "the tendon's points in the file: " + string.Join(",", at));
        });
        yield return ("SAP2000 24 objects: a table written twice goes into the .s2k once, its rows in the order written", () =>
        {
            var tables = new List<string>
            {
                CsiTableText.Table("TENDON SECTION DEFINITIONS", [[("TendonSect", "A"), ("Area", "1")]]),
                CsiTableText.Table("REBAR SIZES", [[("RebarID", "8")]]),
                CsiTableText.Table("Tendon Section Definitions", [[("TendonSect", "B"), ("Area", "2")], [("TendonSect", "C"), ("Area", "3")]]),
            };
            S2kWriter.OneTableEach(tables);
            Check(tables.Count == 2, $"two tables are left, not {tables.Count}");
            var text = CsiTableText.Document("x", tables);
            Check(text.Split("\"TENDON SECTION DEFINITIONS\"").Length == 2, "the tendon table's heading once: " + text);
            var rows = Rows(text, "TENDON SECTION DEFINITIONS").Select(r => r["TendonSect"]).ToList();
            Check(string.Join(",", rows) == "A,B,C", "the rows of both, in order: " + string.Join(",", rows));
            Check(Rows(text, "REBAR SIZES").Count == 1 && tables[0].EndsWith("\r\n\r\n", StringComparison.Ordinal), "the blank line after the merged table, and the table between kept: " + text);
        });
        yield return ("SAP2000 24 objects: the Engine's tendon section and SAP2000's own row go into one TENDON SECTION DEFINITIONS", () =>
        {
            var m = S2kReader.Read(WithOthers(), "Others").Model;
            // The Engine's own tendon section, as its TENDON SECTIONS line holds it (the material need not be a tendon one here).
            var line = "  TENDONSECTION \"CPM-T15\"  MATERIAL \"" + m.Materials[0].Name + "\"  STRANDAREA 0.00014";
            if (m.Passthrough.Find(x => x.Heading == SlabDefs.TendonSections) is { } had) had.Lines.Add(line);
            else m.Passthrough.Add(new RawSection { Heading = SlabDefs.TendonSections, Lines = [line] });
            m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
            m.DefinitionTables[SlabDefs.SapTendonTable] = [new Dictionary<string, string> { ["TendonSect"] = "CPM-TEN", ["ModelOpt"] = "Loads", ["PreType"] = "Post Tension", ["Material"] = m.Materials[0].Name, ["Specify"] = "Area", ["Area"] = "0.0001" }];
            m.Source = null;
            var text = S2kWriter.WriteOwn(m).Text;
            var headings = text.Split('\n').Where(l => l.StartsWith("TABLE:", StringComparison.Ordinal)).Select(l => l.Trim()).ToList();
            var twice = headings.GroupBy(h => h, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            Check(twice.Count == 0, "tables written twice: " + string.Join(", ", twice));
            var sections = Rows(text, "TENDON SECTION DEFINITIONS").Select(r => r.GetValueOrDefault("TendonSect")).ToList();
            Check(sections.Contains("CPM-T15") && sections.Contains("CPM-TEN"), "both tendon sections in the one table: " + string.Join(",", sections));
        });
        // Our cable and tendon were both "1" and SAP2000 24 kept the tendon alone (Ehab, issue 802, 2026-12-22).
        yield return ("SAP2000 24 objects: a drawn cable and tendon never take each other's name, nor a frame's number", () =>
        {
            var m = S2kReader.Read(WithOthers(), "Others").Model;
            m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
            m.DefinitionTables["Cable Section Definitions"] = [new Dictionary<string, string> { ["CableSect"] = "CAB" }];
            m.DefinitionTables[SlabDefs.SapTendonTable] = [new Dictionary<string, string> { ["TendonSect"] = "TEN" }];
            double[][] at = [[0, 0, 50], [5, 0, 50]];
            var names = new[] { SapOtherObjects.Draw(m, "cable", at, "CAB"), SapOtherObjects.Draw(m, "tendon", at, "TEN"), SapOtherObjects.Draw(m, "cable", at, "CAB"), SapOtherObjects.Draw(m, "tendon", at, "TEN") };
            Check(names.Distinct().Count() == 4 && !names.Any(n => m.Lines.Exists(l => l.Label == n)), "four names of their own: " + string.Join(", ", names));
            var said = "";
            try { SapOtherObjects.Draw(m, "cable", at, "CAB", "T1"); } catch (ArgumentException x) { said = x.Message; }
            Check(said.Contains("a tendon 'T1' already", StringComparison.Ordinal), "a cable does not take the tendon's name: " + said);
        });
        // The field test names what the program does not have of the .s2k, not only the counts (Ehab's SAP2000 24 run had
        // 37 of 52 joints, 63 of 71 frames, 12 of 14 areas, and no names).
        yield return ("SAP2000 24 objects: the field test names the joints, frames and areas of the .s2k the program does not have", () =>
        {
            var file = Path.Combine(Path.GetTempPath(), "cpm-missing-" + Guid.NewGuid().ToString("N") + ".s2k");
            File.WriteAllText(file, WithOthers());
            try
            {
                var m = S2kReader.Read(WithOthers(), "Others").Model;
                var all = CsiTableText.Parse(WithOthers());
                var joints = all["JOINT COORDINATES"].Select(r => r["Joint"]).ToList();
                var frames = all["CONNECTIVITY - FRAME"].Select(r => r["Frame"]).ToList();
                var areas = (all.GetValueOrDefault("CONNECTIVITY - AREA") ?? []).Select(r => r["Area"]).ToList();
                Check(CsiProMax.Assistant.Sap2000.SapFieldSteps.Missing(file, joints, frames, areas) == "", "nothing missing says nothing");
                var said = CsiProMax.Assistant.Sap2000.SapFieldSteps.Missing(file, joints.Skip(1), frames.Skip(1), areas);
                Check(said.Contains("joints " + joints[0], StringComparison.Ordinal) && said.Contains("frames " + frames[0], StringComparison.Ordinal), said);
                Check(CsiProMax.Assistant.Sap2000.SapFieldSteps.Missing(null, [], [], []) == "", "no file says nothing");
            }
            finally { File.Delete(file); }
        });
        // draw_sap_object's delete in a live SAP2000 asks for the program's list first and refuses an object it does not
        // have by name (SAP2000 24 answered 1 to CableObj/TendonObj/SolidObj.Delete for objects it never read in).
        yield return ("SAP2000 24 objects: draw_sap_object refuses to delete an object the program does not have, by name", () =>
        {
            var src = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Assistant", "Tools", "PropertyTools.cs"));
            var at = src.IndexOf("LiveNames(e, kind, obj)", StringComparison.Ordinal);
            Check(at > 0 && at < src.IndexOf("obj + \".Delete\"", StringComparison.Ordinal), "the program's own list is read before Delete");
            Check(src.Contains("obj + \".GetNameList\"", StringComparison.Ordinal) && src.Contains("has no {kind} '{absent}'", StringComparison.Ordinal), "the refusal names the object");
            var steps = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Assistant", "Sap2000", "SapObjectsRoundTrip.cs"));
            Check(steps.Contains("found.Contains((d.Kind, d.Name))", StringComparison.Ordinal) && steps.Contains("so there is none to delete", StringComparison.Ordinal), "the field test deletes only what SAP2000 read back");
        });
        // 0.4.113 SAP2000 report bugs 4 and 13 (Ehab 2026-12-07): on a model saved into SAP2000's own .SDB, a work plane
        // was kept in the Engine and lost at the save, and add_links and set_curve answered as another
        // program's objects. Each now says no in SAP2000's own words and changes nothing; an ETABS model keeps its work plane.
        yield return ("sap2000 .SDB model: work planes, ETABS-style links and curves are refused in SAP2000's words", () =>
        {
            var link = new OfflineEtabs(Templates.ConcreteFrame("Sdb", [6, 5], [4], 2, 3.2));
            link.Model.Target = ProgramOptions.Sap2000;
            link.Model.OpenedFrom = new OpenedFromFile { Path = Path.Combine(Path.GetTempPath(), "P01.sdb") };
            var beam = link.Model.LineAssigns.First(a => link.Model.Line(a.Label)?.Kind == LineKind.Beam);
            void Says(IReadOnlyList<Tool> tools, string tool, object args, string says)
            {
                var before = ModelFile.ToJson(link.Model);
                try { tools.Single(x => x.Name == tool).Invoke(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, link); }
                catch (ToolInputException ex)
                {
                    Check(ex.Message.Contains(says, StringComparison.Ordinal), $"{tool}: '{says}' expected in: {ex.Message}");
                    Check(!ex.Message.Contains(CsiProMax.Assistant.Etabs.CsiProgram.Etabs.Name, StringComparison.Ordinal), $"{tool} answered in another program's words: {ex.Message}");
                    Check(ModelFile.ToJson(link.Model) == before, $"{tool}: a refusal changed the model");
                    return;
                }
                throw new Exception($"{tool} was taken on a SAP2000 .SDB model");
            }
            Says(HandTools.All, "define_work_plane", new { name = "WP1", points = new[] { new[] { 0.0, 0, 0 }, new[] { 6.0, 0, 0 }, new[] { 0.0, 6, 3 } } }, "SAP2000 has no work planes");
            Says(EtabsObjectTools.All, "add_links", new { links = new[] { new[] { 0.0, 0, 6, 0 } }, stories = new[] { beam.Story } }, "draw_sap_object");
            // SAP2000's curved frames are Circular Arc - 3rd Point Coords (sap-kinds-am V01): ETABS's types, floor edges and
            // spline tension are not SAP2000's.
            Says(EtabsObjectTools.All, "set_curve", new { @object = beam.Label + "@" + beam.Story, type = "Circular Curve", through = new[] { new[] { 3.0, 0.3 } } }, "SAP2000 has no 'Circular Curve' curve type");
            foreach (var t in new[] { "Straight Line", "Multilinear Curve", "Spline Curve", "Bezier Curve" })
                Says(EtabsObjectTools.All, "set_curve", new { @object = beam.Label + "@" + beam.Story, type = t }, "SAP2000 has no");
            Says(EtabsObjectTools.All, "set_curve", new { @object = beam.Label + "@" + beam.Story, type = "Circular Arc - 3rd Point Coords", through = new[] { new[] { 3.0, 0.3, 3.2 } }, edge = 1 }, "SAP2000 has no floor edge curves");
            Says(EtabsObjectTools.All, "set_curve", new { @object = beam.Label + "@" + beam.Story, type = "Circular Arc - 3rd Point Coords", through = new[] { new[] { 3.0, 0.3, 3.2 } }, tension = 1 }, "SAP2000 has no spline tension");
            Says(EtabsObjectTools.All, "set_curve", new { @object = beam.Label + "@" + beam.Story, type = "Parabolic Arc - 3rd Point Coords", through = new[] { new[] { 3.0, 0.3, 3.2 } }, radius = 2 }, "'radius' above 0 goes with");
            Says(EtabsObjectTools.All, "set_curve", new { @object = beam.Label + "@" + beam.Story, type = "Circular Arc - Planar Point & Radius", through = new[] { new[] { 3.0, 0.3, 3.2 } } }, "'radius' above 0 goes with");
            Says(EtabsObjectTools.All, "set_curve", new { @object = beam.Label + "@" + beam.Story, type = "Circular Arc - 3rd Point Coords", through = new[] { new[] { 3.0, 0.3 } } }, "one 'through' point [x, y, z]");
            var etabs = new OfflineEtabs(Templates.ConcreteFrame("Etabs", [6, 5], [4], 2, 3.2));
            HandTools.All.Single(x => x.Name == "define_work_plane").Invoke(JsonDocument.Parse("""{"name":"WP1","points":[[0,0,0],[6,0,0],[0,6,3]]}""").RootElement, etabs);
            Check(etabs.Model.WorkPlanes?.Exists(w => w.Name == "WP1") == true, "an ETABS model lost its work plane");
        });
        // Ahmed 2026-12-24, "find a way so that everything is closed clearly": what no SAP2000 model can hold is told as it is given, and
        // never at the save.
        yield return ("sap2000 entries: a fillet with no room and bars along a round column's sides are stopped before the model changes, and one that fits is taken", () =>
        {
            var link = new OfflineEtabs(Templates.ConcreteFrame("Sap", [6, 5], [4], 2, 3.2));
            link.Model.Target = ProgramOptions.Sap2000;
            var steel = new Material { Name = "CPM-S", Lines = [["MATERIAL", "\"CPM-S\"", "TYPE", "\"Steel\""]] };
            link.Model.Materials.Add(steel);
            string? Run(string tool, string json) { try { HandModel.Tools[tool].Invoke(JsonDocument.Parse(json).RootElement, link); return null; } catch (ToolInputException ex) { return ex.Message; } }
            string Shape(string name, string shape, string dims, string extras) => $$$"""{"name":"{{{name}}}","shape":"{{{shape}}}","material":"CPM-S","dims":{{{dims}}},"extras":{{{extras}}}}""";
            var i = """{"D":0.4,"B":0.2,"TF":0.016,"TW":0.01}""";
            Check(Run("define_frame_shape", Shape("CPM-I", "Steel I/Wide Flange", i, """{"FilletRad":0.15}""")) is { } big && big.Contains("0.095 is the largest", StringComparison.Ordinal), "an I with a fillet of 0.15");
            Check(!link.Model.FrameSections.Exists(x => x.Name == "CPM-I"), "nothing was added");
            Check(Run("define_frame_shape", Shape("CPM-I", "Steel I/Wide Flange", i, """{"FilletRad":0.02}""")) is null, "an I with a fillet that fits");
            Check(Run("define_frame_shape", Shape("CPM-A", "Steel Angle", """{"D":0.1,"B":0.1,"TF":0.01,"TW":0.01}""", """{"FilletRad":0.1}""")) is { } angle && angle.Contains("0.09 is the largest", StringComparison.Ordinal), "an angle");
            var concrete = link.Model.Materials.First(x => x.IsConcrete).Name;
            Check(Run("define_frame_shape", $$$"""{"name":"CPM-C","shape":"Concrete Circle","material":"{{{concrete}}}","dims":{"D":0.5}}""") is null, "a round section");
            Check(Run("define_frame_rebar", """{"section":"CPM-C","values":{"TYPE":"Column","PATTERN":"R-3-3"}}""") is { } bars && bars.Contains("C-n", StringComparison.Ordinal), "bars along its sides");
            Check(Run("define_frame_rebar", """{"section":"CPM-C","values":{"TYPE":"Column","PATTERN":"C-8"}}""") is null, "bars in a circle");
        });
        // 0.4.113 SAP2000 report bug 5 (Ehab 2026-12-07): a section renamed after a save left its file's time-dependent row
        // under the old name in the Engine's tables; it goes with the section, the other sections' rows stay.
        yield return ("sap2000 .SDB save: a renamed section's old time-dependent row goes with it", () =>
        {
            var now = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase)
            {
                ["FRAME SECTION PROPERTIES 01 - GENERAL"] = [new() { ["SectionName"] = "CPM-B350" }, new() { ["SectionName"] = "FSEC1" }],
                ["FRAME SECTION PROPERTIES 13 - TIME DEPENDENT"] = [new() { ["SectionName"] = "CPM-B300", ["TypeSize"] = "Auto" }, new() { ["SectionName"] = "FSEC1", ["TypeSize"] = "Auto" }],
                ["AREA SECTION PROPERTIES"] = [new() { ["Section"] = "SLAB1" }],
                ["AREA SECTION PROPERTY - TIME DEPENDENT"] = [new() { ["Section"] = "SLAB1" }, new() { ["Section"] = "OLD" }],
            };
            CsiProMax.ProgramFiles.SdbSave.NoOrphanCompanions(now);
            Check(now["FRAME SECTION PROPERTIES 13 - TIME DEPENDENT"].Select(r => r["SectionName"]).SequenceEqual(["FSEC1"]), "frame time-dependent rows: " + string.Join(",", now["FRAME SECTION PROPERTIES 13 - TIME DEPENDENT"].Select(r => r["SectionName"])));
            Check(now["AREA SECTION PROPERTY - TIME DEPENDENT"].Select(r => r["Section"]).SequenceEqual(["SLAB1"]), "area time-dependent rows");
        });
        // 0.4.113 SAP2000 report bug 14 (Ehab 2026-12-07): SAP2000 numbers frames and areas apart, so a label can be both;
        // replace_floors means the area.
        yield return ("a label both a frame and an area have is the area's for replace_floors", () =>
        {
            var m = Templates.ConcreteFrame("Same", [6, 5], [4], 2, 3.2);
            var area = m.AreaAssigns.First();
            var frame = m.LineAssigns.First(a => a.Story == area.Story);
            var name = frame.Label + "@" + frame.Story;
            Check(ModelOps.Find(m, name).Line, "a plain find no longer finds the frame first");
            area.Label = frame.Label;
            Check(!ModelOps.Find(m, name, areasFirst: true).Line, "replace_floors found the frame, not the floor");
        });
        // define_pier_spandrel and set_connection_preferences on P01 and Model-B were kept only in the Engine and the .SDB
        // save found nothing to write (every-command test 2026-12-06): SAP2000 has neither, so the tools say so there.
        yield return ("sap2000 has no pier or spandrel labels and no steel connection preferences: the tools say so and change nothing", () =>
        {
            var link = new OfflineEtabs(Templates.ConcreteFrame("NoPier", [6, 5], [4], 2, 3.2));
            link.Model.Target = ProgramOptions.Sap2000;
            void Says(IReadOnlyList<Tool> tools, string tool, object args, string says)
            {
                var before = ModelFile.ToJson(link.Model);
                try { tools.Single(x => x.Name == tool).Invoke(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, link); }
                catch (ToolInputException ex)
                {
                    Check(ex.Message.Contains(says, StringComparison.Ordinal), $"{tool}: '{says}' expected in: {ex.Message}");
                    Check(ModelFile.ToJson(link.Model) == before, $"{tool}: a refusal changed the model");
                    return;
                }
                throw new Exception($"{tool} was taken on a SAP2000 model");
            }
            Says(StructureTools.All, "define_pier_spandrel", new { kind = "spandrel", name = "S1", multistory = true }, "SAP2000 has no pier or spandrel");
            Says(StructureTools.All, "define_pier_spandrel", new { kind = "pier", name = "P1" }, "SAP2000 has no pier or spandrel");
            Says(StructureTools.All, "assign_pier_spandrel_data", new { objects = new[] { link.Model.LineAssigns[0].Label + "@" + link.Model.LineAssigns[0].Story }, pier = "P1" }, "SAP2000 has no pier or spandrel");
            Says(EtabsDesignTools.All, "set_connection_preferences", new { code = "AISC 360-16" }, "SAP2000 has no Steel Connection Design");
            // An ETABS model keeps both.
            link.Model.Target = ProgramOptions.Etabs;
            StructureTools.All.Single(x => x.Name == "define_pier_spandrel").Invoke(JsonDocument.Parse("""{"kind":"spandrel","name":"S1"}""").RootElement, link);
            EtabsDesignTools.All.Single(x => x.Name == "set_connection_preferences").Invoke(JsonDocument.Parse("""{"code":"AISC 360-16"}""").RootElement, link);
        });
        // define_lane on P01 and Model-B: lanes are written as sap-kinds-am L01/L02 saved them (SdbEdits.AddLane), so a new lane
        // is no longer refused by name after the writer has made it (0.4.113 SAP2000 report bug 11, Ehab 2026-12-07), and
        // nor is a general reference line (sap-kinds-am R01).
        yield return ("sap2000 .SDB save: a new lane or general reference line is not refused by name (both are written)", () =>
        {
            var was = new Dictionary<string, List<Dictionary<string, string>>>
            {
                ["LANE DEFINITION DATA"] = [new() { ["Lane"] = "OLD", ["Frame"] = "1", ["Offset"] = "0", ["Width"] = "3" }],
            };
            var now = new Dictionary<string, List<Dictionary<string, string>>>
            {
                ["GENERAL REFERENCE LINE 01 - GENERAL"] = [new() { ["GRLName"] = "BTN REF", ["CoordSys"] = "GLOBAL" }],
                ["GENERAL REFERENCE LINE 02 - PLAN POINTS"] = [new() { ["GRLName"] = "BTN REF", ["X"] = "1", ["Y"] = "2" }, new() { ["GRLName"] = "BTN REF", ["X"] = "6", ["Y"] = "2" }],
                ["LANE DEFINITION DATA"] = [new() { ["Lane"] = "OLD", ["Frame"] = "1", ["Offset"] = "0", ["Width"] = "3" }, new() { ["Lane"] = "BTN LANE", ["Frame"] = "39", ["Offset"] = "1", ["Width"] = "2.5" }],
            };
            var u = CsiProMax.ProgramFiles.SdbSave.Uncaptured(was, now);
            Check(u.Count == 0, "refusals: " + string.Join("; ", u.Select(x => x.What)));
        });
        // A tendon section made by define_tendon_section is one draw_sap_object can use (every-command test 2026-12-06:
        // "There is no tendon section 'BTN TENDON'" on Model-B, "no tendon section yet" on P01).
        yield return ("sap2000 Draw > Tendon: a tendon section from define_tendon_section draws a tendon", () =>
        {
            var m = S2kReader.Read(WithOthers(), "Others").Model;
            var mat = new Material { Name = "BTN-A416" };
            mat.Lines.Add(["TYPE", "\"Tendon\""]);
            m.Materials.Add(mat);
            SlabDefs.SetTendonSection(m, "BTN TENDON", "BTN-A416", 0.0001);
            Check(SapOtherObjects.Properties(m, "tendon").Contains("BTN TENDON"), "the tendon section is listed: " + string.Join(", ", SapOtherObjects.Properties(m, "tendon")));
            var link = new OfflineEtabs(m);
            Run(link, "draw_sap_object", new { kind = "tendon", points = new[] { new[] { 0.0, 0, 0 }, new[] { 6.0, 0, 0 } }, property = "BTN TENDON", name = "T7" });
            var back = S2kWriter.Write(link.Model).Text;
            Check(Rows(back, "TENDON SECTION ASSIGNMENTS").Exists(r => r["Tendon"] == "T7" && r["TendonSect"] == "BTN TENDON"), "the tendon's section row");
            Check(Rows(back, "TENDON SECTION DEFINITIONS").Exists(r => r["TendonSect"] == "BTN TENDON"), "and the section's own row");
        });
        yield return ("sap2000 Assign > Cable, Tendon, Solid, Link/Support: the file's objects are listed with their joints and rows, and an unchanged file writes back the same", () =>
        {
            var text = WithOthers();
            var m = S2kReader.Read(text, "Others").Model;
            var all = SapOtherObjects.List(m);
            Check(all.Count(o => o.Kind == "cable") == 2 && all.Exists(o => o.Kind == "tendon" && o.Name == "T1") && all.Exists(o => o.Kind == "link" && o.Name == "L1"), "the objects: " + string.Join(", ", all.Select(o => o.Kind + " " + o.Name)));
            var solid = all.Single(o => o.Kind == "solid");
            Check(solid.Joints.Count == 8 && solid.Points.Count == 8, "the solid has its 8 corners");
            Check(SapOtherObjects.RowsOf(m, "cable", "C1")["Cable Section Assignments"][0]["CableSect"] == "CAB1", "C1's section row");
            var back = S2kWriter.Write(m).Text;
            foreach (var t in new[] { "CONNECTIVITY - CABLE", "CONNECTIVITY - TENDON", "CONNECTIVITY - SOLID", "CONNECTIVITY - LINK", "CABLE SECTION ASSIGNMENTS", "SOLID SPRING ASSIGNMENTS" })
            {
                var a = Rows(text, t); var b = Rows(back, t);
                Check(a.Count == b.Count && a.Zip(b).All(p => p.First.Count == p.Second.Count && p.First.All(kv => p.Second.GetValueOrDefault(kv.Key) == kv.Value)), $"{t} came back different");
            }
            var link = new OfflineEtabs(m);
            var data = Run(link, "sap_object_data", new { kind = "cable", objects = new[] { "C1" } });
            Check(data["objects_by_kind"]!["solid"]!.AsArray().Count == 1 && data["objects"]![0]!["tables"]!["Cable Section Assignments"] is not null, "sap_object_data: " + data.ToJsonString()[..Math.Min(300, data.ToJsonString().Length)]);
        });

        yield return ("sap2000 Assign > Cable and Link/Support: rows set in place (order, GUID and other fields kept), new tables in SAP2000's frame shape, Reverse Connectivity swaps the ends", () =>
        {
            var m = S2kReader.Read(WithOthers(), "Others").Model;
            var link = new OfflineEtabs(m);
            Run(link, "assign_sap_object_data", new { kind = "cable", objects = new[] { "C1" }, tables = new Dictionary<string, object>
            {
                ["Cable Section Assignments"] = new[] { new { CableSect = "CAB2" } },
                ["Cable Property Modifiers"] = new[] { new { AMod = "0.5", MassMod = "1", WeightMod = "1" } },
            } });
            var text = S2kWriter.Write(link.Model).Text;
            var sect = Rows(text, "CABLE SECTION ASSIGNMENTS");
            Check(sect.Count == 2 && sect[0]["Cable"] == "C1" && sect[0]["CableSect"] == "CAB2" && sect[0].GetValueOrDefault("GUID") == "cs-1" && sect[1]["CableSect"] == "CAB1", "the section row changed in place: " + string.Join(" | ", sect.Select(r => string.Join(" ", r.Select(kv => kv.Key + "=" + kv.Value)))));
            var mods = Rows(text, "CABLE PROPERTY MODIFIERS");
            Check(mods.Count == 1 && mods[0]["Cable"] == "C1" && !mods[0].ContainsKey("Frame") && mods[0]["AMod"] == "0.5", "the modifiers named by the cable, as SAP2000's own files do: " + string.Join(" ", mods.SelectMany(r => r.Select(kv => kv.Key + "=" + kv.Value))));
            var back = S2kReader.Read(text, "Back").Model;
            Check(SapOtherObjects.RowsOf(back, "cable", "C1")["Cable Property Modifiers"][0]["AMod"] == "0.5", "the modifiers came back on C1");
            Check(!SapOtherObjects.RowsOf(back, "cable", "C2").ContainsKey("Cable Property Modifiers"), "C2 has no modifiers");
            Run(link, "reverse_objects", new { kind = "cable", objects = new[] { "C1" } });
            Run(link, "reverse_objects", new { kind = "link", objects = new[] { "L1" } });
            text = S2kWriter.Write(link.Model).Text;
            var c = Rows(text, "CONNECTIVITY - CABLE");
            Check(c[0]["JointI"] == "2" && c[0]["JointJ"] == "1" && c[0]["GUID"] == "c-1" && c[1]["JointI"] == "3", "C1's ends swapped, C2's stayed");
            Check(Rows(text, "CONNECTIVITY - LINK")[0]["JointI"] == "4", "L1's ends swapped");
            // Taking a table off: [] removes the object's rows and only its.
            Run(link, "assign_sap_object_data", new { kind = "cable", objects = new[] { "C1" }, tables = new Dictionary<string, object> { ["Cable Property Modifiers"] = Array.Empty<object>() } });
            Check(Rows(S2kWriter.Write(link.Model).Text, "CABLE PROPERTY MODIFIERS").Count == 0, "the modifiers came off");
        });

        yield return ("sap2000 Edit > Change Labels keeps a drawn section drawn: the text gives it back as General, and the next save was refused for its shapes", () =>
        {
            StructuralModel With(string shape) { var x = S2kReader.Read(WithOthers(), "Others").Model; x.FrameSections[0].Lines = [["MATERIAL", "\"" + x.FrameSections[0].Material + "\"", "SHAPE", "\"" + shape + "\""]]; return x; }
            var (was, made) = (With("SD Section"), With("General"));
            var name = was.FrameSections[0].Name;
            SectionDesigner.Set(was, name, [["DESIGNTYPE", "\"STEEL\"", "ANGLE", "90"]]);
            SectionDesigner.Carry(was, made);
            Check(made.FrameSections[0].Shape == "SD Section" && SectionDesigner.Has(made, name), "the section is " + made.FrameSections[0].Shape);
        });

        yield return ("sap2000 Edit > Merge Duplicates: the loads ticked are added to the frame that stays, the others go with their frame", () =>
        {
            var link = new OfflineEtabs(Plain());
            var f = Physical.Frames(link.Model).First(x => x.Kind == LineKind.Beam);
            var pattern = link.Model.LoadPatterns[0].Name;
            var keep = f.Label + "@" + f.Story;
            link.Edit(m => { var l = m.Lines.First(x => x.Label == f.Label); m.Lines.Add(new LineObject { Label = "DUP", Kind = l.Kind, PointI = l.PointI, PointJ = l.PointJ, StoriesBelowI = l.StoriesBelowI }); m.LineAssigns.Add(new LineAssign { Label = "DUP", Story = f.Story, Section = f.Section }); return 0; });
            Run(link, "assign_sap_loads", new { table = "Frame Loads - Distributed", objects = new[] { "DUP@" + f.Story }, pattern, option = "add", rows = new[] { new { CoordSys = "GLOBAL", Type = "Force", Dir = "Gravity", DistType = "RelDist", RelDistA = "0", RelDistB = "1", FOverLA = "9", FOverLB = "9" } } });
            Run(link, "assign_sap_loads", new { table = "Frame Loads - Point", objects = new[] { "DUP@" + f.Story }, pattern, option = "add", rows = new[] { new { CoordSys = "GLOBAL", Type = "Force", Dir = "Gravity", DistType = "RelDist", RelDist = "0.5", Force = "4" } } });
            var had = link.Model.LineLoads.Count(l => l.Object == f.Label);
            Run(link, "merge_duplicates", new { frames = new[] { new[] { keep, "DUP@" + f.Story } }, merge = new[] { "distributed" } });
            Check(!link.Model.LineAssigns.Exists(x => x.Label == "DUP") && !link.Model.LineLoads.Exists(l => l.Object == "DUP"), "the second frame is gone");
            Check(link.Model.LineLoads.Count(l => l.Object == f.Label) == had + 1, "the distributed load alone is added: " + link.Model.LineLoads.Count(l => l.Object == f.Label) + " of " + had);
        });

        yield return ("sap2000 Edit > Edit Solids > Divide Solids: the pieces fill the solid, keep its property and groups, and a spring on face 1 stays on the pieces at face 1", () =>
        {
            var link = new OfflineEtabs(S2kReader.Read(WithOthers(), "Others").Model);
            double[][] Corners(string name) => SapOtherObjects.List(link.Model).Single(o => o.Kind == "solid" && o.Name == name).Points.ToArray();
            var whole = Corners("S1");
            (link.Model.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))["Solid Property Definitions"] = [new() { ["SolidProp"] = "SOL1", ["Material"] = "4000Psi" }];
            const string property = "SOL1";
            SapOtherObjects.Set(link.Model, "solid", ["S1"], new Dictionary<string, List<Dictionary<string, string>>> { ["Solid Property Assignments"] = [new() { ["SolidProp"] = property }] });
            Run(link, "divide_solids", new { objects = new[] { "S1" }, between_2_and_4 = 3, between_1_and_3 = 2, between_5_and_6 = 1 });
            var pieces = SapOtherObjects.List(link.Model).Where(o => o.Kind == "solid").Select(o => o.Name).ToList();
            Check(pieces.Count == 6 && !pieces.Contains("S1"), "six pieces in its place: " + string.Join(",", pieces));
            Check(SapOtherObjects.Kept(link.Model, "Solid Property Assignments").Count(r => r["SolidProp"] == property) == 6, "each piece has the solid's property");
            Check(SapOtherObjects.Kept(link.Model, "Solid Spring Assignments").Count(r => r["Face"] == "1") == 3, "three pieces are at face 1");
            for (var i = 0; i < 8; i++)
                Check(pieces.Any(p => Corners(p)[i].Zip(whole[i], (a, b) => Math.Abs(a - b)).Max() < 1e-9), $"corner {i + 1} of the solid is corner {i + 1} of a piece");
        });

        yield return ("sap2000 Edit > Extrude > Add Areas between Lines: two lines drawn in opposite directions give an area whose sides don't cross, and it is in the text", () =>
        {
            var link = new OfflineEtabs(Plain());
            var frame = Physical.Frames(link.Model).First(x => x.Kind == LineKind.Beam);
            double[] P(Xyz p, double dy) => [p.X, p.Y + dy, p.Z];
            var made = Run(link, "add_frames_by_points", new { frames = new[] { P(frame.J, 50).Concat(P(frame.I, 50)).ToArray() }, section = link.Model.FrameSections[0].Name });
            var other = Physical.Frames(link.Model).Single(f => Math.Abs(f.I.Y - frame.I.Y - 50) < 1e-6);
            var name = Run(link, "add_areas_between_lines", new { frames = new[] { frame.Label + "@" + frame.Story, other.Label + "@" + other.Story } })["areas"]![0]!.GetValue<string>();
            var c = Physical.Areas(link.Model).Single(a => a.Label + "@" + a.Story == name).Corners;
            Check((c[1].X - c[0].X) * (c[2].X - c[3].X) + (c[1].Y - c[0].Y) * (c[2].Y - c[3].Y) > 0, "the area's sides cross");
        });

        yield return ("sap2000 Assign > Solid: Switch Faces 1 and 3 turns the corners as SAP2000 did (P22c), twice gives them back; moved springs keep their face, unmoved ones go 1 to 3 (P22d); faces 5 and 6, 1 and 2 as P24b; wrong tables are refused", () =>
        {
            var m = S2kReader.Read(WithOthers(), "Others").Model;
            var link = new OfflineEtabs(m);
            var before = SapOtherObjects.JointsOf("solid", SapOtherObjects.Kept(m, "CONNECTIVITY - SOLID")[0]);
            Run(link, "switch_solid_faces", new { objects = new[] { "S1" }, face = 1, with = 3 });
            var after = SapOtherObjects.JointsOf("solid", SapOtherObjects.Kept(link.Model, "CONNECTIVITY - SOLID")[0]);
            // P22c: 7293 to 7300 became 7296 7295 7294 7293 7300 7299 7298 7297.
            Check(after.SequenceEqual(new[] { 3, 2, 1, 0, 7, 6, 5, 4 }.Select(i => before[i])), "the corners turned as SAP2000's: " + string.Join(",", after));
            Check(SapOtherObjects.Kept(link.Model, "Solid Spring Assignments")[0]["Face"] == "1", "a moved spring keeps face 1 (P22c)");
            Run(link, "switch_solid_faces", new { objects = new[] { "S1" }, face = 1, with = 3 });
            Check(SapOtherObjects.JointsOf("solid", SapOtherObjects.Kept(link.Model, "CONNECTIVITY - SOLID")[0]).SequenceEqual(before), "switching twice gives the corners back");
            Run(link, "switch_solid_faces", new { objects = new[] { "S1" }, face = 3, with = 1, move = false });
            Check(SapOtherObjects.Kept(link.Model, "Solid Spring Assignments")[0]["Face"] == "3", "a spring not moved goes from face 1 to face 3 (P22d)");
            // P24b (2026-12-17): faces 5 and 6 of CPM-F56 gave corners 7 8 5 6 3 4 1 2; twice gives them back. A spring not
            // moved, on face 3, stays on its corners, which faces 5 and 6 make face 1 (and 1 and 2 then face 2).
            var three = SapOtherObjects.JointsOf("solid", SapOtherObjects.Kept(link.Model, "CONNECTIVITY - SOLID")[0]);
            Run(link, "switch_solid_faces", new { objects = new[] { "S1" }, face = 5, with = 6 });
            Check(SapOtherObjects.JointsOf("solid", SapOtherObjects.Kept(link.Model, "CONNECTIVITY - SOLID")[0]).SequenceEqual(new[] { 6, 7, 4, 5, 2, 3, 0, 1 }.Select(i => three[i])), "faces 5 and 6 turn the corners as P24b's CPM-F56");
            Run(link, "switch_solid_faces", new { objects = new[] { "S1" }, face = 6, with = 5, move = false });
            Check(SapOtherObjects.Kept(link.Model, "Solid Spring Assignments")[0]["Face"] == "1", "faces 5 and 6 not moved take face 3 to face 1");
            Run(link, "switch_solid_faces", new { objects = new[] { "S1" }, face = 1, with = 2, move = false });
            Check(SapOtherObjects.Kept(link.Model, "Solid Spring Assignments")[0]["Face"] == "2", "faces 1 and 2 not moved take face 1 to face 2 (P24b's CPM-F12)");
            foreach (var (args, says) in new (object, string)[]
            {
                (new { kind = "solid", objects = new[] { "S1" }, tables = new Dictionary<string, object> { ["Cable Section Assignments"] = new[] { new { CableSect = "X" } } } }, "not one of SAP2000's solid"),
                (new { kind = "solid", objects = new[] { "S1" }, tables = new Dictionary<string, object> { ["Solid Property Assignments"] = new[] { new { Nope = "X" } } } }, "no field"),
                (new { kind = "solid", objects = new[] { "S9" }, tables = new Dictionary<string, object> { ["Solid Property Assignments"] = new[] { new { SolidProp = "X" } } } }, "There is no solid"),
            })
            {
                try { Run(link, "assign_sap_object_data", args); throw new Exception("took " + JsonSerializer.Serialize(args)); }
                catch (Exception ex) when (ex is ToolInputException or ArgumentException or CsiProMax.Assistant.Etabs.EtabsException) { Check(ex.Message.Contains(says, StringComparison.OrdinalIgnoreCase), $"'{says}' expected in: {ex.Message}"); }
            }
        });

        yield return ("sap2000 Assign > Cable, Tendon, Solid and Link/Support Loads: rows set by load pattern with Add, Replace and Delete, in SAP2000's tables (Frame-named with Cable/Tendon flags where SAP2000 has them), through the .s2k and back", () =>
        {
            var m = S2kReader.Read(WithOthers(), "Others").Model;
            var pat = m.LoadPatterns[0].Name;
            Dictionary<string, string> R(params (string K, string V)[] f) => f.ToDictionary(x => x.K, x => x.V);
            var link = new OfflineEtabs(m);
            JsonNode Set(string table, string obj, string option, params Dictionary<string, string>[] rows) =>
                CaseTools.All.Single(x => x.Name == "assign_sap_loads").Invoke(JsonDocument.Parse(JsonSerializer.Serialize(new { table, objects = new[] { obj }, pattern = pat, option, rows })).RootElement, link);
            Set("Cable Loads - Distributed", "C1", "replace", R(("CoordSys", "Local"), ("Type", "Force"), ("Dir", "2"), ("FOverL", "3")));
            Set("Cable Loads - Distributed", "C1", "add", R(("CoordSys", "GLOBAL"), ("Type", "Moment"), ("Dir", "Z"), ("MOverL", "1.5")));
            Set("Cable Loads - Gravity", "C2", "replace", R(("CoordSys", "GLOBAL"), ("MultiplierX", "0"), ("MultiplierY", "0"), ("MultiplierZ", "-1")));
            Set("Cable Loads - Temperature", "C2", "replace", R(("Type", "Temperature"), ("Temp", "20"), ("JtPattern", "Default")));
            Set("Tendon Loads - Tension Force Or Stress", "T1", "replace", R(("LoadType", "Stress"), ("Stress", "1500000"), ("JackFrom", "I-End"), ("Curvature", "0.15"), ("Wobble", "0.003"), ("LossAnchor", "0.006")));
            Set("Tendon Loads - Strain", "T1", "replace", R(("Component", "Strain11"), ("Strain", "0.0001")));
            Set("Solid Loads - Surface Pressure", "S1", "replace", R(("Face", "6"), ("Pressure", "4")));
            Set("Link Loads - Gravity", "L1", "replace", R(("CoordSys", "GLOBAL"), ("MultiplierX", "0"), ("MultiplierY", "0"), ("MultiplierZ", "-1")));
            Check(SapOtherObjects.Rows(m, "cable", "C1", "Cable Loads - Distributed").Count == 2, "Add to Existing keeps the first cable load");
            Set("Cable Loads - Distributed", "C1", "replace", R(("CoordSys", "GLOBAL"), ("Type", "Force"), ("Dir", "Gravity"), ("FOverL", "2")));
            var c1 = SapOtherObjects.Rows(m, "cable", "C1", "Cable Loads - Distributed");
            Check(c1.Count == 1 && c1[0]["Dir"] == "Gravity" && !c1[0].ContainsKey("MOverL"), "Replace leaves the one new row, with none of the old fields: " + string.Join(" | ", c1.Select(r => string.Join(",", r))));
            var text = S2kWriter.Write(m).Text;
            var grav = Rows(text, "CABLE LOADS - GRAVITY");
            Check(grav.Count == 1 && grav[0].GetValueOrDefault("Cable") == "C2" && !grav[0].ContainsKey("Frame") && !grav[0].ContainsKey("Tendon") && grav[0].GetValueOrDefault("MultiplierZ") == "-1",
                "cable gravity named by the cable, as SAP2000's own files do: " + string.Join(" | ", grav.Select(r => string.Join(",", r))));
            Check(Rows(text, "CABLE LOADS - DISTRIBUTED").Single().GetValueOrDefault("Cable") == "C1", "cable distributed names the cable");
            Check(Rows(text, "TENDON LOADS - TENSION FORCE OR STRESS").Single() is var t && t.GetValueOrDefault("Tendon") == "T1" && t.GetValueOrDefault("Stress") == "1500000" && t.GetValueOrDefault("LoadPat") == pat, "the tendon load");
            Check(Rows(text, "TENDON LOADS - STRAIN").Single().GetValueOrDefault("Tendon") == "T1", "the tendon strain row names the tendon");
            Check(Rows(text, "SOLID LOADS - SURFACE PRESSURE").Single().GetValueOrDefault("Face") == "6", "the solid face 6 pressure");
            Check(Rows(text, "LINK LOADS - GRAVITY").Single().GetValueOrDefault("Link") == "L1", "the link gravity");
            var again = S2kReader.Read(text, "Again").Model;
            Check(SapOtherObjects.Rows(again, "cable", "C2", "Cable Loads - Temperature").Single()["JtPattern"] == "Default", "the cable temperature by joint pattern came back from the .s2k");
            Set("Cable Loads - Temperature", "C2", "delete");
            Check(SapOtherObjects.Rows(m, "cable", "C2", "Cable Loads - Temperature").Count == 0, "Delete Existing Loads takes the cable's temperature load off");
            foreach (var (table, obj, says) in new[] { ("Cable Loads - Distributed", "NOPE", "There is no cable"), ("Solid Loads - Gravity", "C1", "There is no solid") })
                try { Set(table, obj, "replace", R(("CoordSys", "GLOBAL"))); throw new Exception("not refused: " + table); }
                catch (Exception ex) when (ex is ToolInputException or ArgumentException) { Check(ex.Message.Contains(says), $"'{says}' expected in: {ex.Message}"); }
        });

        yield return ("sap2000 Draw: a cable, tendon, 1 and 2 joint link and solid drawn in the Engine of a model opened from a .s2k go into the .s2k with new joints (D1...), join the file's joints they end on, and come back from it; the file's other rows stay word for word", () =>
        {
            var text = WithOthers();
            var m = S2kReader.Read(text, "Others").Model;
            Properties(m);
            var link = new OfflineEtabs(m);
            var cable = Run(link, "draw_sap_object", new { kind = "cable", points = new[] { new[] { 0.0, 0, 3.5 }, new[] { 3.0, 2.5, 7 } }, property = "CAB1" });
            Check(cable["drawn"]!.GetValue<string>() == "3" && cable["joints"]![0]!.GetValue<string>() == "2" && cable["joints"]![1]!.GetValue<string>() == "new joint", "the cable: " + cable.ToJsonString());
            Run(link, "draw_sap_object", new { kind = "tendon", points = new[] { new[] { 0.0, 0, 0 }, new[] { 6.0, 0, 0 } }, property = "TEN1", name = "T9" });
            Run(link, "draw_sap_object", new { kind = "link", points = new[] { new[] { 3.0, 2.5, 7 }, new[] { 3.0, 2.5, 9 } }, property = "LIN1" });
            Run(link, "draw_sap_object", new { kind = "link", points = new[] { new[] { 6.0, 5, 0 } }, property = "LIN1" });
            var corners = Enumerable.Range(0, 8).Select(c => new[] { 10.0 + (c & 1), 0.0 + ((c >> 1) & 1), 0.0 + ((c >> 2) & 1) }).ToArray();
            Run(link, "draw_sap_object", new { kind = "solid", points = corners, property = "SOL1" });
            var back = S2kWriter.Write(link.Model).Text;
            var joints = Rows(back, "JOINT COORDINATES");
            Check(Rows(text, "JOINT COORDINATES").All(o => joints.Exists(j => j["Joint"] == o["Joint"] && j["GlobalZ"] == o["GlobalZ"])), "the file's joints are all there as they were");
            string At(string j) { var r = joints.Single(x => x["Joint"] == j); return r["GlobalX"] + "," + r["GlobalY"] + "," + r["GlobalZ"]; }
            var cables = Rows(back, "CONNECTIVITY - CABLE");
            Check(cables.Count == 3 && cables[0].GetValueOrDefault("GUID") == "c-1" && cables[1].GetValueOrDefault("GUID") == "c-2", "the file's cables word for word, then the new one");
            Check(cables[2]["Cable"] == "3" && cables[2]["JointI"] == "2" && cables[2]["JointJ"].StartsWith('D') && At(cables[2]["JointJ"]) == "3,2.5,7", "the new cable on joint 2 and a new joint at (3, 2.5, 7): " + string.Join(" ", cables[2]));
            var links = Rows(back, "CONNECTIVITY - LINK");
            Check(links.Count == 3 && links[1]["JointI"] == cables[2]["JointJ"], "the 2 joint link starts on the cable's new joint (one joint, shared)");
            Check(links[2]["JointI"] == "7" && links[2]["JointJ"] == "7", "the 1 joint link is on joint 7, the file's joint there, as both I and J (SAP2000's way)");
            Check(joints.Single(j => j["Joint"] == links[1]["JointJ"])["SpecialJt"] == "Yes", "the link's own new joint is a special joint, as SAP2000 makes it");
            Check(Rows(back, "CONNECTIVITY - TENDON").Exists(r => r["Tendon"] == "T9" && r["JointI"] == "1" && r["JointJ"] == "5"), "the tendon on joints 1 and 5");
            var solid = Rows(back, "CONNECTIVITY - SOLID").Last();
            Check(Enumerable.Range(1, 8).Select(c => At(solid["Joint" + c])).SequenceEqual(corners.Select(p => string.Join(",", p.Select(v => v.ToString(System.Globalization.CultureInfo.InvariantCulture))))), "the solid's 8 corners in order: " + string.Join(" ", solid));
            Check(Rows(back, "CABLE SECTION ASSIGNMENTS").Last() is var cs && cs["Cable"] == "3" && cs["CableSect"] == "CAB1" && cs["MatProp"] == "Default", "the cable's section row");
            Check(Rows(back, "TENDON SECTION ASSIGNMENTS").Single() is var ts && ts["Tendon"] == "T9" && ts["TendonSect"] == "TEN1", "the tendon's section row");
            var lp = Rows(back, "LINK PROPERTY ASSIGNMENTS");
            Check(lp.Count == 2 && lp.All(r => r["LinkProp"] == "LIN1" && r["LinkFDProp"] == "None" && r["PropMod"] == "1" && !r.ContainsKey("LinkType") && !r.ContainsKey("LinkJoints")),
                "the links' property rows as SAP2000 26.3's file has them (Link, LinkProp, LinkFDProp, PropMod): " + string.Join(" | ", lp.Select(r => string.Join(" ", r))));
            var layout = Rows(back, "TENDON LAYOUT DATA 02 - SEGMENTS");
            Check(Rows(back, "TENDON LAYOUT DATA 01 - GENERAL").Single() is var tl && tl["Tendon"] == "T9" && tl["LoadGroup"] == "ALL" && tl.ContainsKey("MaxDiscLen") && !tl.ContainsKey("NumSegs"), "the tendon's layout row, as SAP2000's AddByCoord writes it");
            Check(layout.Count == 2 && layout[0]["SegType"] == "Start of Tendon" && layout[0]["XGlobal"] == "0" && layout[1]["SegType"] == "Linear" && layout[1]["XGlobal"] == "6", "the straight tendon's segments: Start of Tendon at I, Linear at J");
            Check(Rows(back, "SOLID PROPERTY ASSIGNMENTS").Single()["SolidProp"] == "SOL1", "the solid's property row");
            Check(!back.Contains('@'), "no drawn joint is left unnamed in the file");
            // Read back: every object is there again, at the same points.
            var again = SapOtherObjects.List(S2kReader.Read(back, "Again").Model);
            var before = SapOtherObjects.List(link.Model);
            Check(again.Count == before.Count && again.Count == 10, $"{again.Count} objects came back of {before.Count}");
            foreach (var o in before)
                Check(again.Exists(x => x.Kind == o.Kind && x.Name == o.Name && x.Points.Zip(o.Points).All(p => p.First.Zip(p.Second).All(v => Math.Abs(v.First - v.Second) < 1e-9))), $"{o.Kind} {o.Name} came back at its points");
        });

        yield return ("sap2000 Draw: in a model made in the Engine (no .s2k behind it) drawn objects get joints D1, D2..., a frame drawn to the same point shares the joint, and delete takes an object off with its rows; bad input is refused", () =>
        {
            var m = S2kReader.Read(Sample("sap2000-test-frame.s2k"), "Frame").Model;
            m.Source = null;
            Properties(m);
            var link = new OfflineEtabs(m);
            // A cable from the top of column C1 (0, 0, 3.5): the Engine's own joint there, named when written.
            Run(link, "draw_sap_object", new { kind = "cable", points = new[] { new[] { 0.0, 0, 3.5 }, new[] { 0.0, 0, 8 } }, property = "CAB1" });
            Run(link, "draw_sap_object", new { kind = "link", points = new[] { new[] { 0.0, 0, 8 } }, property = "LIN1" });
            var text = S2kWriter.Write(link.Model).Text;
            var joints = Rows(text, "JOINT COORDINATES");
            var c = Rows(text, "CONNECTIVITY - CABLE").Single();
            var top = Rows(text, "CONNECTIVITY - FRAME").Select(r => r["JointJ"]).Where(j => joints.Single(x => x["Joint"] == j) is var r && r["GlobalX"] == "0" && r["GlobalY"] == "0" && r["GlobalZ"] == "3.5").ToList();
            Check(top.Count == 1 && c["JointI"] == top[0], $"the cable and column C1 share the joint at its top ({c["JointI"]} and {string.Join(",", top)})");
            Check(joints.Count(j => j["Joint"] == c["JointJ"]) == 1 && Rows(text, "CONNECTIVITY - LINK").Single()["JointI"] == c["JointJ"], "the link sits on the cable's other end, one joint");
            Check(joints.Select(j => j["Joint"]).Distinct().Count() == joints.Count, "every joint named once");
            var again = SapOtherObjects.List(S2kReader.Read(text, "Again").Model);
            Check(again.Count(o => o.Kind == "cable") == 1 && again.Count(o => o.Kind == "link") == 1, "both came back from the .s2k");

            Run(link, "assign_sap_object_data", new { kind = "cable", objects = new[] { "1" }, tables = new Dictionary<string, object> { ["Cable Property Modifiers"] = new[] { new { AMod = "0.5" } } } });
            var gone = Run(link, "draw_sap_object", new { kind = "cable", delete = true, objects = new[] { "1" } });
            Check(gone["deleted"]!.GetValue<int>() == 1 && SapOtherObjects.List(link.Model).All(o => o.Kind != "cable"), "the cable is deleted");
            var after = S2kWriter.Write(link.Model).Text;
            Check(Rows(after, "CONNECTIVITY - CABLE").Count == 0 && Rows(after, "CABLE SECTION ASSIGNMENTS").Count == 0 && Rows(after, "CABLE PROPERTY MODIFIERS").Count == 0, "with its section and modifier rows");

            foreach (var (args, says) in new (object, string)[]
            {
                (new { kind = "cable", points = new[] { new[] { 0.0, 0, 0 } }, property = "CAB1" }, "2 points"),
                (new { kind = "link", points = new[] { new[] { 1.0, 1, 1 }, new[] { 1.0, 1, 1 } }, property = "LIN1" }, "1 Joint Link"),
                (new { kind = "solid", points = new[] { new[] { 0.0, 0, 0 }, new[] { 1.0, 0, 0 } }, property = "SOL1" }, "8 corners"),
                (new { kind = "tendon", points = new[] { new[] { 0.0, 0, 0 }, new[] { 1.0, 0, 0 } }, property = "NOPE" }, "There is no tendon section 'NOPE'"),
                (new { kind = "cable", points = new[] { new[] { 0.0, 0, 0 }, new[] { 1.0, 0, 0 } }, property = "CAB1", name = "1x" }, ""),
            })
            {
                if (says.Length == 0) { Run(link, "draw_sap_object", args); try { Run(link, "draw_sap_object", args); throw new Exception("a second cable '1x' was taken"); } catch (ToolInputException ex) { Check(ex.Message.Contains("already"), ex.Message); } continue; }
                try { Run(link, "draw_sap_object", args); throw new Exception("took " + JsonSerializer.Serialize(args)); }
                catch (ToolInputException ex) { Check(ex.Message.Contains(says, StringComparison.OrdinalIgnoreCase), $"'{says}' expected in: {ex.Message}"); }
            }
            var bare = S2kReader.Read(Sample("sap2000-test-frame.s2k"), "Bare").Model;
            try { Run(new OfflineEtabs(bare), "draw_sap_object", new { kind = "solid", points = Enumerable.Range(0, 8).Select(i => new[] { 0.0 + (i & 1), (i >> 1) & 1, (i >> 2) & 1 }).ToArray() }); throw new Exception("drew a solid with no solid property"); }
            catch (ToolInputException ex) { Check(ex.Message.Contains("Solid Properties"), ex.Message); }
        });

        yield return ("sap2000 Edit > Extrude Areas to Solids: Linear and Radial tabs make 8-corner solids in SAP2000's corner order on the area's joints, Delete Source takes the area off, and they go through the .s2k and back", () =>
        {
            var m = S2kReader.Read(Sample("sap2000-test-frame.s2k"), "Frame").Model;
            Properties(m);
            var link = new OfflineEtabs(m);
            var area = Physical.Areas(m).First(a => a.Corners.Count == 4);
            var name = area.Label + "@" + area.Story;
            var r = Run(link, "extrude_areas_to_solids", new { areas = new[] { name }, dz = -0.5, number = 2 });
            Check(r["solids"]!.AsArray().Count == 2, "two solids: " + r.ToJsonString());
            var solids = SapOtherObjects.List(link.Model).Where(o => o.Kind == "solid").ToList();
            var c = area.Corners;
            bool Near(double[] p, double x, double y, double z) => Math.Abs(p[0] - x) < 1e-9 && Math.Abs(p[1] - y) < 1e-9 && Math.Abs(p[2] - z) < 1e-9;
            var s1 = solids[0].Points;
            // Extruded down, the moved face comes first so the solid's volume is above 0 (SAP2000 24 refused it the other way
            // round, Ehab's field test, issue 802, 2026-12-15); within each face the corners are the area's 1 2 4 3.
            Check(Near(s1[4], c[0].X, c[0].Y, c[0].Z) && Near(s1[5], c[1].X, c[1].Y, c[1].Z) && Near(s1[6], c[3].X, c[3].Y, c[3].Z) && Near(s1[7], c[2].X, c[2].Y, c[2].Z), "corners 5 6 7 8 are the area's 1 2 4 3");
            Check(Near(s1[0], c[0].X, c[0].Y, c[0].Z - 0.5) && Near(solids[1].Points[3], c[2].X, c[2].Y, c[2].Z - 1), "corners 1-4 moved by dz, the second solid on from the first");
            var text = S2kWriter.Write(link.Model).Text;
            var conn = Rows(text, "CONNECTIVITY - SOLID");
            var areaJoints = Rows(text, "CONNECTIVITY - AREA").SelectMany(x => x.Where(kv => kv.Key.StartsWith("Joint")).Select(kv => kv.Value)).ToHashSet();
            Check(conn.Count == 2 && areaJoints.Contains(conn[0]["Joint5"]) && conn[0]["Joint1"] == conn[1]["Joint5"], "the solids sit on the area's joints and share their face");
            Check(SapOtherObjects.List(S2kReader.Read(text, "Again").Model).Count(o => o.Kind == "solid") == 2, "both came back");

            // Radial: a quarter turn in 3 steps about Z through the area's first corner; then Delete Source.
            var before = Physical.Areas(link.Model).Count();
            // A floor turned about Z needs a rise: without one its solids have no volume and are refused in the form (2027-01-02).
            Run(link, "extrude_areas_to_solids", new { areas = new[] { name }, mode = "radial", axis = "Z", cx = c[0].X - 10, cy = c[0].Y, cz = 0.0, angle = 30.0, number = 3, total_rise = 3.0, delete_source = true });
            var turned = SapOtherObjects.List(link.Model).Where(o => o.Kind == "solid").Skip(2).ToList();
            Check(turned.Count == 3, "three radial solids");
            var lastSolid = turned[2].Points;
            var last = Math.Abs(Math.Atan2(lastSolid[4][1] - c[0].Y, lastSolid[4][0] - (c[0].X - 10)) * 180 / Math.PI - 90) < Math.Abs(Math.Atan2(lastSolid[0][1] - c[0].Y, lastSolid[0][0] - (c[0].X - 10)) * 180 / Math.PI - 90) ? lastSolid[4] : lastSolid[0];
            var ang = Math.Atan2(last[1] - c[0].Y, last[0] - (c[0].X - 10)) * 180 / Math.PI;
            Check(Math.Abs(ang - 90) < 1e-6 && Math.Abs(Math.Sqrt(Math.Pow(last[0] - (c[0].X - 10), 2) + Math.Pow(last[1] - c[0].Y, 2)) - 10) < 1e-6, $"the last face is turned 90 degrees about the point (it is at {ang})");
            Check(Physical.Areas(link.Model).Count() == before - 1, "Delete Source took the area off");
            try { Run(link, "extrude_areas_to_solids", new { areas = new[] { "NOPE@Story1" }, dz = 1 }); throw new Exception("took a missing area"); }
            catch (ToolInputException ex) { Check(ex.Message.Contains("no area"), ex.Message); }
        });
        yield return ("sap2000 Cable Data and Tendon Data: a cable's shape (SAP2000's 9 CableType words) and a tendon's parabola or circle profile go into the .s2k as SAP2000 26.3 writes them and come back; an extruded solid gets SAP2000's edge constraint and number", () =>
        {
            var m = S2kReader.Read(Sample("sap2000-test-frame.s2k"), "Frame").Model;
            m.Source = null;
            Properties(m);
            var link = new OfflineEtabs(m);
            var c = Run(link, "draw_sap_object", new { kind = "cable", points = new[] { new[] { 0.0, 0, 3.5 }, new[] { 10.0, 0, 3.5 } }, property = "CAB1" })["drawn"]!.GetValue<string>();
            var t = Run(link, "draw_sap_object", new { kind = "tendon", points = new[] { new[] { 0.0, 2, 0 }, new[] { 10.0, 2, 0 } }, property = "TEN1" })["drawn"]!.GetValue<string>();
            Run(link, "set_cable_tendon_shape", new { kind = "cable", objects = new[] { c }, cable_type = "Undeformed Relative Length", value = 1.01, segments = 10 });
            Run(link, "set_cable_tendon_shape", new { kind = "tendon", objects = new[] { t }, seg_types = new[] { "Start of Tendon", "Parabola Intermediate Point", "Parabola End Point" }, points = new[] { new[] { 0.0, 2, 0 }, new[] { 5.0, 2, -0.5 }, new[] { 10.0, 2, 0 } } });
            var text = S2kWriter.Write(link.Model).Text;
            var shape = Rows(text, "CABLE SHAPE DATA").Single();
            Check(shape["Cable"] == c && shape["CableType"] == "Undeformed Relative Length" && shape["UnDefRelLen"] == "1.01" && shape["NumSegs"] == "10" && shape["UseDefGeom"] == "No" && shape["UseFrames"] == "No", "the cable's shape row: " + string.Join(" ", shape));
            Check(text.Contains("CableType=\"Undeformed Relative Length\""), "the CableType word is quoted, as SAP2000 writes it");
            var seg = Rows(text, "TENDON LAYOUT DATA 02 - SEGMENTS");
            Check(seg.Select(r => r["SegType"]).SequenceEqual(new[] { "Start of Tendon", "Parabola Intermediate Point", "Parabola End Point" }) && seg[1]["ZGlobal"] == "-0.5", "the tendon's parabola: " + string.Join(" | ", seg.Select(r => string.Join(" ", r))));
            var again = S2kReader.Read(text, "Again").Model;
            Check(SapOtherObjects.Rows(again, "cable", c, "Cable Shape Data").Single()["CableType"] == "Undeformed Relative Length", "the cable's shape came back from the .s2k");
            Check(SapOtherObjects.Rows(again, "tendon", t, "Tendon Layout Data 02 - Segments").Count == 3, "the tendon's 3 points came back from the .s2k");
            Check(SapOtherObjects.CableTypes.Length == 9 && SapOtherObjects.CableTypes[5] == "Maximum Vertical Sag", "SAP2000's 9 cable types in its order");
            Run(link, "set_cable_tendon_shape", new { kind = "cable", objects = new[] { c }, cable_type = "6", value = 0.4 });
            Check(SapOtherObjects.Rows(link.Model, "cable", c, "Cable Shape Data").Single() is var s6 && s6["CableType"] == "Maximum Vertical Sag" && s6["SagMax"] == "0.4" && s6["NumSegs"] == "10", "type 6 by its number, the other fields kept");
            foreach (var (args, says) in new (object, string)[]
            {
                (new { kind = "cable", objects = new[] { c }, cable_type = "Sagging", value = 1.0 }, "not one of SAP2000's cable types"),
                (new { kind = "tendon", objects = new[] { t }, seg_types = new[] { "Start of Tendon", "Parabola Intermediate Point", "Parabola Intermediate Point" }, points = new[] { new[] { 0.0, 2, 0 }, new[] { 5.0, 2, -0.5 }, new[] { 10.0, 2, 0 } } }, "is followed by its Parabola End Point"),
                (new { kind = "tendon", objects = new[] { t }, seg_types = new[] { "Start of Tendon", "Linear" }, points = new[] { new[] { 10.0, 2, 0 }, new[] { 0.0, 2, 0 } } }, "toward its joint J"),
                (new { kind = "tendon", objects = new[] { t }, seg_types = new[] { "Linear", "Linear" }, points = new[] { new[] { 0.0, 2, 0 }, new[] { 10.0, 2, 0 } } }, "Start of Tendon"),
            })
                try { Run(link, "set_cable_tendon_shape", args); throw new Exception("took " + JsonSerializer.Serialize(args)); }
                catch (ToolInputException ex) { Check(ex.Message.Contains(says, StringComparison.OrdinalIgnoreCase), $"'{says}' expected in: {ex.Message}"); }

            // Extrude beside a solid named S1: SAP2000 numbered the new ones 2 and 3, each with Constrained=Yes.
            Run(link, "draw_sap_object", new { kind = "solid", points = Enumerable.Range(0, 8).Select(i => new[] { 20.0 + (i & 1), (i >> 1) & 1, (i >> 2) & 1 }).ToArray(), property = "SOL1", name = "S1" });
            var area = Physical.Areas(link.Model).First(a => a.Corners.Count == 4);
            var made = Run(link, "extrude_areas_to_solids", new { areas = new[] { area.Label + "@" + area.Story }, dz = 0.25, number = 2 });
            Check(made["solids"]!.AsArray().Select(x => x!.GetValue<string>()).SequenceEqual(new[] { "2", "3" }), "the extruded solids are 2 and 3 beside S1: " + made.ToJsonString());
            var edge = Rows(S2kWriter.Write(link.Model).Text, "SOLID EDGE CONSTRAINT ASSIGNMENTS");
            Check(edge.Count == 2 && edge.All(r => r["Constrained"] == "Yes" && !r.ContainsKey("Edge")) && edge[0]["Solid"] == "2", "SOLID EDGE CONSTRAINT ASSIGNMENTS as SAP2000 writes it for extruded solids: " + string.Join(" | ", edge.Select(r => string.Join(" ", r))));
        });
        yield return ("sap2000 Edit > Extrude as SAP2000 26.3 did it: Convert Areas To Solids (two solids through the thickness, area gone, edges constrained), Add Solids between Areas (2 x 2 x 2 in its order), Add Areas between Lines, Normal to Area Surface; and a General Reference Line in its three tables, through the .s2k and back", () =>
        {
            var m = S2kReader.Read(Sample("sap2000-test-frame.s2k"), "Frame").Model;
            m.Source = null;
            Properties(m);
            var link = new OfflineEtabs(m);
            var areas = Physical.Areas(m).Where(a => a.Corners.Count == 4).ToList();
            var first = areas[0];
            var t = m.ShellSections.Find(x => x.Name == first.Section)!.Thickness!.Value;
            var before = Physical.Areas(m).Count();
            var conv = Run(link, "convert_areas_to_solids", new { areas = new[] { first.Label + "@" + first.Story } });
            var solids = SapOtherObjects.List(link.Model).Where(o => o.Kind == "solid").ToList();
            var c = first.Corners; var n = SapOtherObjects.Normal(c.Select(p => new[] { p.X, p.Y, p.Z }).ToList());
            Check(solids.Count == 2 && conv["deleted_source"]!.GetValue<int>() == 1 && Physical.Areas(link.Model).Count() == before - 1, "two solids, the area gone: " + conv.ToJsonString());
            Check(Math.Abs(solids[0].Points[0][2] - (c[0].Z - n[2] * t / 2)) < 1e-9 && Math.Abs(solids[0].Points[4][2] - c[0].Z) < 1e-9 && Math.Abs(solids[1].Points[4][2] - (c[0].Z + n[2] * t / 2)) < 1e-9,
                $"the -3 half first, then the +3 half, {t} through (SAP2000: 2.9-3.0 and 3.0-3.1 for 0.2 at 3)");
            Check(SapOtherObjects.Rows(link.Model, "solid", solids[0].Name, "Solid Edge Constraint Assignments").Single()["Constrained"] == "Yes", "edges constrained, as SAP2000 writes for converted solids");

            // Add Solids between Areas: two flat squares 1 m apart, 2 x 2 x 2.
            double[][] A = [[0, 0, 3], [4, 0, 3], [4, 4, 3], [0, 4, 3]], B = [[0, 0, 4], [4, 0, 4], [4, 4, 4], [0, 4, 4]];
            var block = SapOtherObjects.BetweenAreas(A, B, 2, 2, 2);
            bool At(double[] p, double x, double y, double z) => Math.Abs(p[0] - x) + Math.Abs(p[1] - y) + Math.Abs(p[2] - z) < 1e-9;
            Check(block.Count == 8 && At(block[0][1], 2, 0, 3) && At(block[0][2], 0, 2, 3) && At(block[0][4], 0, 0, 3.5) && At(block[1][1], 4, 0, 3) && At(block[2][2], 0, 4, 3) && At(block[7][7], 4, 4, 4),
                "SAP2000's 8 solids: along edge 1-2 first, then 1-4, then across (its solids 6 to 13)");
            var two = areas.Skip(1).Take(2).Select(a => a.Label + "@" + a.Story).ToArray();
            Check(Run(link, "add_solids_between_areas", new { areas = two })["solids"]!.AsArray().Count == 8, "the tool makes 8 by default");

            // Make Best Shape: the second area drawn from another corner and the other way round gives the straight block again; Regular Shape
            // (Block): the upright block of two faces, and nothing of others (SAP2000's EX6 to EX11, 2027-01-01).
            double[][] turned = [B[2], B[1], B[0], B[3]];
            double Volume(double[][] x)
            {
                double[] D(int i) => [x[i][0] - x[0][0], x[i][1] - x[0][1], x[i][2] - x[0][2]];
                double[] e = D(1), f = D(2), g = D(4);
                return e[0] * (f[1] * g[2] - f[2] * g[1]) - e[1] * (f[0] * g[2] - f[2] * g[0]) + e[2] * (f[0] * g[1] - f[1] * g[0]);
            }
            var straight = SapOtherObjects.BetweenAreas(A, SapOtherObjects.BestPairing(A, turned), 2, 2, 2);
            Check(straight.SelectMany(x => x).SelectMany(x => x).SequenceEqual(block.SelectMany(x => x).SelectMany(x => x)) && SapOtherObjects.BestPairing(A, B).SequenceEqual(B), "the corners paired across");
            double[][] pulled = [[0, 0, 4], [5, 0.5, 4], [4, 4, 4], [0, 4, 4]];
            var (low, high) = SapOtherObjects.Block(A, turned, 2);
            Check(At(low[0], 0, 0, 3) && At(low[2], 4, 4, 3) && At(high[1], 4, 0, 4) , "the block of two faces");
            // Two floors face along Z alone: in its two other directions SAP2000 makes nothing of them (EX24, EX25, 2027-01-02). Two walls across from one another do face along Y.
            foreach (var along in new[] { 1, 0 })
            {
                var none = false; try { SapOtherObjects.Block(A, turned, along); } catch (ArgumentException) { none = true; }
                Check(none, $"no solids of two floors along axis {along}");
            }
            double[][] front = [[0, 0, 3], [4, 0, 3], [4, 0, 4], [0, 0, 4]], back = [[0, 4, 3], [4, 4, 3], [4, 4, 4], [0, 4, 4]];
            var (near, far) = SapOtherObjects.Block(front, back, 1);
            var parts = SapOtherObjects.BetweenAreas(near, far, 1, 2, 3);
            Check(parts.Count == 6 && parts.All(x => Math.Abs(Volume(x)) > 0) && Math.Abs(parts.Sum(Volume) - 16) < 1e-9, $"two walls: the whole block is filled, all solids right handed: {parts.Sum(Volume)}");
            // The upper floor turned a quarter: Make Best Shape takes the turn out again, and as it is the solids twist, each layer the mean of the corners joined (EX26, EX27).
            double[][] quarter = [[4, 0, 4], [4, 4, 4], [0, 4, 4], [0, 0, 4]];
            Check(SapOtherObjects.BestPairing(A, quarter).SequenceEqual([quarter[3], quarter[0], quarter[1], quarter[2]]), "EX26: the quarter turn taken out");
            var twisted = SapOtherObjects.BetweenAreas(A, quarter, 2, 2, 2);
            Check(At(twisted[0][4], 2, 0, 3.5) && At(twisted[0][5], 3, 1, 3.5) && At(twisted[0][6], 1, 1, 3.5) && At(twisted[0][7], 2, 2, 3.5) && At(twisted[1][5], 4, 2, 3.5) && At(twisted[3][7], 2, 4, 3.5)
                && At(twisted[5][4], 4, 2, 4) && At(twisted[5][5], 4, 4, 4) && At(twisted[6][6], 0, 0, 4) && At(twisted[7][7], 0, 4, 4), "EX27: the twisted solids joint for joint");
            var nothing = false; try { SapOtherObjects.Block(A, pulled, 2); } catch (ArgumentException) { nothing = true; }
            Check(nothing, "no block of areas that are not its faces (SAP2000's EX9)");

            // Add Areas between Lines: two beams of one story side by side.
            var beams = Physical.Frames(link.Model).Where(f => f.Kind == LineKind.Beam).ToList();
            var pair = beams.SelectMany(f => beams.Where(g => g != f && g.Story == f.Story && Math.Abs(f.I.X - g.I.X) < 1e-9 && Math.Abs(f.J.X - g.J.X) < 1e-9 && Math.Abs(f.I.Y - f.J.Y) < 1e-9 && Math.Abs(f.I.Y - g.I.Y) > 1e-9).Select(g => (f, g))).First();
            var made = Run(link, "add_areas_between_lines", new { frames = new[] { pair.g.Label + "@" + pair.g.Story, pair.f.Label + "@" + pair.f.Story }, sort = "Y" });
            var name = made["areas"]![0]!.GetValue<string>();
            var area = Physical.Areas(link.Model).Single(a => a.Label + "@" + a.Story == name);
            var (lo, hi) = pair.f.I.Y < pair.g.I.Y ? (pair.f, pair.g) : (pair.g, pair.f);
            Check(area.Corners.Count == 4 && Math.Abs(area.Corners[0].Y - lo.I.Y) < 1e-9 && Math.Abs(area.Corners[2].Y - hi.I.Y) < 1e-9, "the area runs from the lower line (sorted by Y) to the next, on I, J, then J, I");

            // Normal to Area Surface: +3 and -3 thicknesses.
            var nrm = SapOtherObjects.ExtrudeNormal(A, 0.125, 1, 0.125, 1);
            Check(nrm.Count == 2 && At(nrm[0][0], 0, 0, 2.875) && At(nrm[1][4], 0, 0, 3.125), "Normal to Area Surface: 0.125 below then 0.125 above");

            // General Reference Line: SAP2000's three tables, S along the line.
            Run(link, "general_reference_line", new { name = "GRL1", points = new[] { new[] { 0.0, 0 }, new[] { 4.0, 0 }, new[] { 4.0, 3 } } });
            var text = S2kWriter.Write(link.Model).Text;
            Check(Rows(text, "GENERAL REFERENCE LINE 01 - GENERAL").Single() is var g && g["GRLName"] == "GRL1" && g["CoordSys"] == "GLOBAL" && g["DiscAngle"] == "5" && g["Color"] == "Magenta" && g["Visible"] == "Yes", "the line's general row");
            Check(Rows(text, "GENERAL REFERENCE LINE 02 - PLAN POINTS").Select(r => r["X"] + "," + r["Y"] + "," + r["CurveType"]).SequenceEqual(new[] { "0,0,None", "4,0,None", "4,3,None" }), "its plan points");
            Check(Rows(text, "GENERAL REFERENCE LINE 03 - ELEVATION POINTS").Select(r => r["S"] + "," + r["Z"]).SequenceEqual(new[] { "0,0", "4,0", "7,0" }), "its elevation points: S along the line, Z 0");
            Check(SapOtherObjects.ReferenceLines(S2kReader.Read(text, "Again").Model).Single().Plan.Count == 3, "the line came back from the .s2k");
            Run(link, "general_reference_line", new { name = "GRL1", delete = true });
            Check(Rows(S2kWriter.Write(link.Model).Text, "GENERAL REFERENCE LINE 02 - PLAN POINTS").Count == 0, "delete takes it off");
        });

        // Ehab's SAP2000 24 field test (issue 802, 2026-12-15): solid 2, extruded 0.3 down from a floor, was written with
        // the floor's face first; SAP2000 24 refused it as an invalid solid and lost joints D3 and D8 with all on them.
        yield return ("sap2000 solids: every extruded or filled solid has its corners turned so its volume is above 0 (SAP2000 24 refused one extruded down)", () =>
        {
            double Volume(double[][] s)
            {
                double[] D(int i) => [s[i][0] - s[0][0], s[i][1] - s[0][1], s[i][2] - s[0][2]];
                double[] a = D(1), b = D(2), c = D(4);
                return a[0] * (b[1] * c[2] - b[2] * c[1]) - a[1] * (b[0] * c[2] - b[2] * c[0]) + a[2] * (b[0] * c[1] - b[1] * c[0]);
            }
            double[][] floor = [[0, 0, 3.2], [6, 0, 3.2], [6, 5, 3.2], [0, 5, 3.2]];
            var down = SapOtherObjects.ExtrudeLinear(floor, 0, 0, -0.3, 1).Single();
            Check(Volume(down) > 0, "extruded down: volume above 0");
            Check(down.Take(4).All(p => Math.Abs(p[2] - 2.9) < 1e-9) && down.Skip(4).All(p => Math.Abs(p[2] - 3.2) < 1e-9), "the lower face first, then the floor's face, as SAP2000 26.3's Convert Areas To Solids gave them");
            var up = SapOtherObjects.ExtrudeLinear(floor, 0, 0, 0.3, 2);
            Check(up.All(x => Volume(x) > 0) && Math.Abs(up[0][0][2] - 3.2) < 1e-9 && Math.Abs(up[1][4][2] - 3.8) < 1e-9, "extruded up: unchanged, the floor's face first");
            double[][] clockwise = [[0, 0, 0], [0, 5, 0], [6, 5, 0], [6, 0, 0]];
            Check(SapOtherObjects.ExtrudeLinear(clockwise, 0, 0, 1, 1).All(x => Volume(x) > 0), "a floor whose corners go clockwise: still above 0");
            double[][] wall = [[1, 0, 0], [3, 0, 0], [3, 0, 2], [1, 0, 2]];
            Check(SapOtherObjects.ExtrudeRadial(wall, "Z", 0, 0, 0, -10, 3, 0).All(x => Volume(x) > 0) && SapOtherObjects.ExtrudeRadial(wall, "Z", 0, 0, 0, 10, 3, 0).All(x => Volume(x) > 0), "radial, either way round");
            double[][] A = [[0, 0, 3], [4, 0, 3], [4, 4, 3], [0, 4, 3]], B = [[0, 0, 4], [4, 0, 4], [4, 4, 4], [0, 4, 4]];
            Check(SapOtherObjects.BetweenAreas(B, A, 2, 2, 2).All(x => Volume(x) > 0) && SapOtherObjects.BetweenAreas(A, B, 2, 2, 2).All(x => Volume(x) > 0), "between areas, from the upper one or the lower one");
            Check(SapOtherObjects.BetweenAreas(A, B, 2, 2, 2)[0][4][2] == 3.5, "SAP2000 26.3's own order between areas is kept");
            var flipped = SapOtherObjects.RightHanded([.. down.Skip(4), .. down.Take(4)]);
            Check(flipped.Zip(down).All(p => p.First.SequenceEqual(p.Second)), "a solid given with its faces the wrong way round is turned");
        });

        // SAP2000 every-command test on P01 and Model-B (2026-12-14): define_tendon_section, save into the .SDB, then
        // draw_tendon or a delete of it said "There is no tendon section 'CPM-T15'". The model is the file read back after
        // a save, and the file's tendon sections are SAP2000's own table rows there, not the Engine's own lines.
        yield return ("sap2000 tendon section: one made by define_tendon_section is still there after the model is read back from its file, can be used and deleted, and is written once", () =>
        {
            var m = S2kReader.Read(WithOthers(), "Others").Model;
            var mat = new Material { Name = "CPM-A416" };
            mat.Lines.Add(["TYPE", "\"Tendon\""]);
            m.Materials.Add(mat);
            SlabDefs.SetTendonSection(m, "CPM-T15", "CPM-A416", 0.00014);
            var back = S2kReader.Read(S2kWriter.Write(m).Text, "Back").Model;
            Check(SlabDefs.TendonSectionList(back).Exists(t => t.Name == "CPM-T15" && Math.Abs(t.StrandArea - 0.00014) < 1e-12), "CPM-T15 is a tendon section of the model read back: " + string.Join(", ", SlabDefs.TendonSectionList(back).Select(t => t.Name)));
            Check(SapOtherObjects.Properties(back, "tendon").Contains("CPM-T15"), "and one a tendon can be drawn with");
            var rows = Rows(S2kWriter.Write(back).Text, "TENDON SECTION DEFINITIONS");
            Check(rows.Count(r => r["TendonSect"] == "CPM-T15") == 1, "written once: " + rows.Count(r => r["TendonSect"] == "CPM-T15"));
            // Defined again in the Engine: the Engine's own line takes the place of the file's row, still one row.
            SlabDefs.SetTendonSection(back, "CPM-T15", SlabDefs.TendonSectionList(back).Single(t => t.Name == "CPM-T15").Material, 0.0002);
            rows = Rows(S2kWriter.Write(back).Text, "TENDON SECTION DEFINITIONS");
            Check(rows.Count(r => r["TendonSect"] == "CPM-T15") == 1 && rows.Single(r => r["TendonSect"] == "CPM-T15")["Area"] == "0.0002", "redefined: one row with the new area");
            SlabDefs.DeleteTendonSection(back, "CPM-T15");
            Check(!SlabDefs.TendonSectionList(back).Exists(t => t.Name == "CPM-T15") && !Rows(S2kWriter.Write(back).Text, "TENDON SECTION DEFINITIONS").Exists(r => r["TendonSect"] == "CPM-T15"), "deleted: gone from the model and the .s2k");
            // A section a SAP2000 tendon of the file uses is not deleted.
            var again = S2kReader.Read(WithOthers(), "Again").Model;
            Properties(again);
            SapOtherObjects.Draw(again, "tendon", [new double[] { 0, 0, 0 }, new double[] { 6, 0, 0 }], "TEN1", "T8");
            try { SlabDefs.DeleteTendonSection(again, "TEN1"); throw new Exception("deleted a section a tendon uses"); }
            catch (ArgumentException ex) { Check(ex.Message.Contains("used by tendon"), ex.Message); }
        });

        // The same test, P01 (2026-12-14): extrude_areas_to_solids with delete_source said "The model has no joint D1". The
        // area's corner joints were used by the new solid only; the merge with the file took corner 138 for a free joint,
        // moved it up to the new joint D1 straight above it, and the solid, kept as the file's own row, still named D1.
        yield return ("sap2000 Edit > Extrude Areas to Solids with Delete Source: an area's corners the solid ends on stay the file's joints where they were, and every joint the solid names is written", () =>
        {
            var text = Sample("sap2000-test-frame.s2k").Replace("\r", "");
            text = text.Replace("TABLE:  \"CONNECTIVITY - FRAME\"", string.Join("\n", [
                "   Joint=101   CoordSys=GLOBAL   CoordType=Cartesian   XorR=100   Y=0   Z=10.5   SpecialJt=No   GlobalX=100   GlobalY=0   GlobalZ=10.5",
                "   Joint=102   CoordSys=GLOBAL   CoordType=Cartesian   XorR=100.5   Y=0   Z=10.5   SpecialJt=No   GlobalX=100.5   GlobalY=0   GlobalZ=10.5",
                "   Joint=103   CoordSys=GLOBAL   CoordType=Cartesian   XorR=100.5   Y=0.5   Z=10.5   SpecialJt=No   GlobalX=100.5   GlobalY=0.5   GlobalZ=10.5",
                "   Joint=104   CoordSys=GLOBAL   CoordType=Cartesian   XorR=100   Y=0.5   Z=10.5   SpecialJt=No   GlobalX=100   GlobalY=0.5   GlobalZ=10.5",
                "", "TABLE:  \"CONNECTIVITY - FRAME\""]));
            text = text.Replace("TABLE:  \"FRAME SECTION ASSIGNMENTS\"", "   Area=A9   NumJoints=4   Joint1=101   Joint2=102   Joint3=103   Joint4=104\n\nTABLE:  \"FRAME SECTION ASSIGNMENTS\"");
            text = text.Replace("TABLE:  \"JOINT RESTRAINT ASSIGNMENTS\"", "   Area=A9   Section=S200   MatProp=Default\n\nTABLE:  \"JOINT RESTRAINT ASSIGNMENTS\"").Replace("\n", "\r\n");
            var m = S2kReader.Read(text, "Lone").Model;
            Properties(m);
            var link = new OfflineEtabs(m);
            var area = Physical.Areas(m).Single(a => a.Corners.All(c => c.X >= 100));
            Run(link, "extrude_areas_to_solids", new { areas = new[] { area.Label + "@" + area.Story }, dz = 0.5, number = 1, delete_source = true });
            var back = S2kWriter.Write(link.Model).Text;
            var joints = Rows(back, "JOINT COORDINATES");
            var solid = Rows(back, "CONNECTIVITY - SOLID").Single();
            var named = Enumerable.Range(1, 8).Select(i => solid["Joint" + i]).ToList();
            Check(named.All(j => joints.Count(r => r["Joint"] == j) == 1), "every joint the solid names has one row: " + string.Join(" ", named) + " of " + string.Join(" ", joints.Select(r => r["Joint"])));
            Check(named.Take(4).OrderBy(j => j).SequenceEqual(["101", "102", "103", "104"]), "the solid's bottom face is the area's joints: " + string.Join(" ", named));
            Check(new[] { "101", "102", "103", "104" }.All(j => joints.Single(r => r["Joint"] == j)["GlobalZ"] == "10.5"), "and they stay at 10.5, not moved up to the new joints");
            Check(named.Skip(4).All(j => joints.Single(r => r["Joint"] == j)["GlobalZ"] == "11"), "the top face's new joints at 11");
            Check(!Rows(back, "CONNECTIVITY - AREA").Exists(r => r["Area"] == "A9"), "Delete Source took the area off");
            var again = SapOtherObjects.List(S2kReader.Read(back, "Again").Model).Single(o => o.Kind == "solid");
            Check(again.Points.Count == 8 && again.Points.Select(p => p[2]).Distinct().Count() == 2, "the solid comes back with 8 corners on two levels");
        });
    }

    /// <summary>A cable section, a tendon section, a solid property and a linear link property, as SAP2000's Define forms keep them.</summary>
    static void Properties(StructuralModel m)
    {
        m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
        m.DefinitionTables["Cable Section Definitions"] = [new() { ["CableSect"] = "CAB1", ["Material"] = "A416Gr270", ["Specify"] = "Diameter", ["Diameter"] = "0.025" }];
        m.DefinitionTables["Tendon Section Definitions"] = [new() { ["TendonSect"] = "TEN1", ["ModelOpt"] = "Loads", ["Material"] = "A416Gr270", ["Specify"] = "Area", ["Area"] = "0.0001" }];
        m.DefinitionTables["Solid Property Definitions"] = [new() { ["SolidProp"] = "SOL1", ["Material"] = "4000Psi" }];
        m.DefinitionTables[DefineTables.SapLinkGeneral] = [new() { ["Link"] = "LIN1", ["LinkType"] = "Linear", ["Mass"] = "0", ["Weight"] = "0" }];
    }
}
