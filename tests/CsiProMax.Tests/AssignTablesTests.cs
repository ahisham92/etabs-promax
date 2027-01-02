using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.S2k;

/// <summary>
/// Assign > Frame, Shell and Joint items the .e2k has no keyword for, kept as rows of ETABS's own assignment tables
/// (AssignTables, Ahmed 2026-11-26: every button): set by the assign tools, shown by property_definitions, kept in the
/// .cpm and by Replicate, written to SAP2000's tables where it has them, and refused when the table or field is not ETABS's.
/// </summary>
static class AssignTablesTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static OfflineEtabs Frame() => new(Templates.ConcreteFrame("Asg", [6, 5], [4], 2, 3.2));

    static JsonObject Run(OfflineEtabs link, string tool, object args) =>
        (JsonObject)PropertyTools.All.Concat(EditTools.All).Concat(EtabsTools.All).First(x => x.Name == tool).Invoke(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, link);

    static void Refused(OfflineEtabs link, string tool, object args, string says)
    {
        var before = ModelFile.ToJson(link.Model);
        try { Run(link, tool, args); }
        catch (ToolInputException ex)
        {
            Check(ex.Message.Contains(says, StringComparison.OrdinalIgnoreCase), $"{tool}: '{says}' expected in: {ex.Message}");
            Check(ModelFile.ToJson(link.Model) == before, $"{tool}: a refusal changed the model");
            return;
        }
        throw new Exception($"{tool} took {JsonSerializer.Serialize(args)}");
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("information forms: the automatic end offsets and the design's rebar ratio are those ETABS keeps in the file (gap 103, C1, 2027-01-01)", () =>
        {
            var file = Path.Combine(Path.GetTempPath(), "cpm-info-forms.EDB");
            using (var zip = System.IO.Compression.ZipFile.OpenRead(Path.Combine(AppContext.BaseDirectory, "samples", "info-forms.zip"))) zip.Entries[0].ExtractToFile(file, true);
            var link = new CsiProMax.Assistant.Etabs.OfflineEtabs();
            link.Replace((CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(file) ?? throw new Exception("not read")).Model, "");
            string Of(string name, string key, double length)
            {
                var o = Run(link, "property_definitions", new { objects = new[] { name } })["objects"]![0]!;
                return o["worked_out"]?[key] is { } v ? Math.Round(v.GetValue<double>() * length, 6).ToString(System.Globalization.CultureInfo.InvariantCulture) : "none";
            }
            double Long(string label)
            {
                var l = link.Model.Line(label)!; var (i, j) = (link.Model.Point(l.PointI)!, link.Model.Point(l.PointJ)!);
                return Math.Sqrt((i.X - j.X) * (i.X - j.X) + (i.Y - j.Y) * (i.Y - j.Y));
            }
            // ETABS 23.2's own forms (103-beam, -column, -brace and -wall-assignments-open.jpg).
            var said = string.Join(" ", Of("B2@L2", "offset_i", Long("B2")), Of("B2@L2", "offset_j", Long("B2")), Of("C2@L1", "offset_i", 4000), Of("C2@L1", "offset_j", 4000), Of("D1@L2", "offset_i", 1), Of("D1@L2", "offset_j", 1), Of("C2@L1", "rebar_ratio", 1), Of("W1@L2", "rebar_ratio", 1));
            Check(said == "200 200 0 600 0 0 0.023565 0.0025", said);
            // and the design each goes to: by ETABS's own choice, or by the user's, which is a word of the frame's line
            string Procedure(string name) => Run(link, "property_definitions", new { objects = new[] { name } })["objects"]![0]!["procedure"]?.GetValue<string>() ?? "none";
            Check(Procedure("B2@L2") == "Concrete Frame Design" && Procedure("W1@L2") == "none", Procedure("B2@L2") + " " + Procedure("W1@L2"));
            HandModel.Tools["set_program_form"].Invoke(JsonSerializer.SerializeToElement(new { design = "procedure", items = new Dictionary<string, string> { ["kept:B2@L2"] = "No Design" } }), link);
            Check(Procedure("B2@L2") == "No Design", Procedure("B2@L2"));
            File.Delete(file);
        });
        yield return ("etabs: one end offset or a rigid zone factor alone keeps both ends' user lengths, as ETABS's own text does (0.4.115 every-option test)", () =>
        {
            var link = Frame(); var m = link.Model;
            var beam = m.LineAssigns.First(a => m.Line(a.Label)!.Kind == LineKind.Beam && a.Story == "Story1");
            var b = beam.Label + "@Story1";
            Run(link, "assign_frame_data", new { objects = new[] { b }, offset_i = 0.4 });
            Check(PropertyDefs.Value(beam.Extra, "LENGTHOFFI") == "0.4" && PropertyDefs.Value(beam.Extra, "LENGTHOFFJ") == "0", "LENGTHOFFI 0.4 LENGTHOFFJ 0");
            var other = m.LineAssigns.First(a => m.Line(a.Label)!.Kind == LineKind.Beam && a.Story == "Story1" && a != beam);
            Run(link, "assign_frame_data", new { objects = new[] { other.Label + "@Story1" }, rigid_zone = 0.5 });
            Check(PropertyDefs.Value(other.Extra, "LENGTHOFFI") == "0" && PropertyDefs.Value(other.Extra, "LENGTHOFFJ") == "0" && PropertyDefs.Value(other.Extra, "RIGIDZONE") == "0.5", "LENGTHOFFI 0 LENGTHOFFJ 0 RIGIDZONE 0.5");
        });
        yield return ("sap2000: SAP2000's own Assign tables (joint local axes, frame skew and gravity load, area auto mesh) stay on their objects, go into the .s2k and come back; ETABS is never given them", () =>
        {
            var link = Frame();
            var m = link.Model;
            m.Target = "sap2000";
            var beam = m.LineAssigns.First(a => m.Line(a.Label)!.Kind == LineKind.Beam && a.Story == "Story1");
            var slab = m.AreaAssigns.First(a => a.Story == "Story1");
            var point = m.PointAssigns.FirstOrDefault(p => p.Story == "Story1")?.Point ?? m.Points[0].Name;
            var pattern = m.LoadPatterns[0].Name;
            Run(link, "assign_frame_data", new { objects = new[] { beam.Label + "@Story1" }, tables = new Dictionary<string, object>
            {
                ["Frame End Skew Angle Assignments"] = new[] { new { SkewI = "10", SkewJ = "-5" } },
                ["Frame Loads - Gravity"] = new[] { new { LoadPat = pattern, CoordSys = "GLOBAL", MultiplierX = "0", MultiplierY = "0", MultiplierZ = "-1" } },
            } });
            Run(link, "assign_shell_data", new { objects = new[] { slab.Label + "@Story1" }, tables = new Dictionary<string, object> { ["Area Auto Mesh Assignments"] = new[] { new { MeshType = "Number", Number1 = "4", Number2 = "3" } } } });
            Run(link, "assign_joint_data", new { objects = new[] { point + "@Story1" }, tables = new Dictionary<string, object> { ["Joint Local Axes Assignments 1 - Typical"] = new[] { new { AngleA = "30", AngleB = "0", AngleC = "0", AdvanceAxes = "No" } } } });
            var text = S2kWriter.Write(m, "own.s2k").Text;
            foreach (var t in new[] { "FRAME END SKEW ANGLE ASSIGNMENTS", "FRAME LOADS - GRAVITY", "AREA AUTO MESH ASSIGNMENTS", "JOINT LOCAL AXES ASSIGNMENTS 1 - TYPICAL" })
                Check(text.Contains("TABLE:  \"" + t + "\""), "the .s2k has " + t);
            Check(System.Text.RegularExpressions.Regex.IsMatch(text, @"Frame=\S+\s+SkewI=10\s+SkewJ=-5"), "the skew row names the frame first");
            var back = S2kReader.Read(text, "Own").Model;
            var b2 = back.LineAssigns.First(a => a.Label == beam.Label && a.Story == beam.Story);
            Check(AssignTables.Row(b2, "Frame End Skew Angle Assignments").GetValueOrDefault("SkewJ") == "-5", "the skew came back on the beam");
            Check(AssignTables.Row(b2, "Frame Loads - Gravity").GetValueOrDefault("MultiplierZ") == "-1", "the gravity load came back on the beam");
            Check(AssignTables.Row(back.AreaAssigns.First(a => a.Label == slab.Label && a.Story == slab.Story), "Area Auto Mesh Assignments").GetValueOrDefault("Number1") == "4", "the auto mesh came back on the slab");
            Check(back.PointAssigns.Exists(p => AssignTables.Row(p, "Joint Local Axes Assignments 1 - Typical").GetValueOrDefault("AngleA") == "30"), "the joint axes came back");
            Check(!(back.Kept ?? []).Keys.Any(k => k.Contains("SKEW", StringComparison.OrdinalIgnoreCase)), "not kept apart from the frame");
            Check(!ProgramOptions.HasAssignTable("etabs", "Frame End Skew Angle Assignments") && ProgramOptions.HasAssignTable("sap2000", "Frame Loads - Gravity"), "SAP2000's own, not ETABS's");
        });
        yield return ("sap2000: Assign > Frame forms' rows (advanced axes, material temperature, hinge distribution and user hinges, offsets) round-trip once each, and Reverse Connectivity keeps the ends' releases in place", () =>
        {
            var link = Frame();
            var m = link.Model;
            m.Target = "sap2000";
            var beam = m.LineAssigns.First(a => m.Line(a.Label)!.Kind == LineKind.Beam && a.Story == "Story1");
            // One of a label several stories share gets a label of its own and is turned alone; until 0.5.2 it was refused (2027-01-01).
            var apart = Frame();
            apart.Model.Target = "sap2000";
            var (was, rest) = (apart.Model.Line(beam.Label)!, apart.Model.LineAssigns.Count(x => x.Label == beam.Label) - 1);
            var (wi, wj) = (was.PointI, was.PointJ);
            Run(apart, "assign_frame_data", new { objects = new[] { beam.Label + "@Story1" }, reverse = "global" });
            var turned = apart.Model.Lines.Where(l => l.PointI == wj && l.PointJ == wi && l.Kind == LineKind.Beam).ToList();
            Check(rest > 0 && turned.Count == 1 && apart.Model.LineAssigns.Where(x => x.Label == turned[0].Label).Select(x => x.Story).SequenceEqual(["Story1"]), "only the beam of Story1 is turned");
            Check(apart.Model.Line(beam.Label) is { } kept && kept.PointI == wi && kept.PointJ == wj && apart.Model.LineAssigns.Count(x => x.Label == beam.Label) == rest, "the other stories' beams stay as they were");
            m.LineAssigns.RemoveAll(a => a.Label == beam.Label && a.Story != "Story1");
            var b = beam.Label + "@Story1";
            Run(link, "assign_frame_data", new { objects = new[] { b }, offset_i = 0.2, offset_j = 0.3, rigid_zone = 0.5, tables = new Dictionary<string, object>
            {
                ["Frame Local Axes Assignments 2 - Advanced"] = new[] { new { LocalPlane = "12", PlOption1 = "Coord Dir", PlCoordSys = "GLOBAL", CoordDir1 = "+Y", CoordDir2 = "+X" } },
                ["Frame Material Temperatures"] = new[] { new { Temp = "35" } },
                ["Frame Offset Along Length Assignments"] = new[] { new { Type = "User", LengthI = "0.2", LengthJ = "0.3", RigidFactor = "0.5" } },
                ["Frame Hinge Assigns 00 - Hinge Distribution Type"] = new[] { new { HgeDistrTyp = "User Defined", IsHgeLenRel = "No", HgeLenRel = "0", HgeLenAbs = "0" } },
                ["Frame Hinge Assigns 02 - User Defined Properties"] = new[] { new { HgeDistrTyp = "User Defined", AssignProp = "FH1", SaveFibResp = "Yes", DistType = "RelDist", RelDist = "0.25", AbsDist = "0", LenOWType = "None" } },
                ["Frame Hinge Assigns 17 - Auto ASCE 41-17 - Concrete Beam"] = new[] { new { HgeDistrTyp = "User Defined", DOF = "M3", VFrom = "Case", VCase = "DEAD", Conforming = "Yes", RatioFrom = "Design", BeyondE = "Drops", SaveFibResp = "Yes", DistType = "RelDist", RelDist = "0.1" } },
            } });
            var text = S2kWriter.Write(m, "frame.s2k").Text;
            int Rows(string table) { var at = text.IndexOf("TABLE:  \"" + table + "\"", StringComparison.Ordinal); if (at < 0) return 0; var end = text.IndexOf("TABLE:", at + 8, StringComparison.Ordinal); return text[at..(end < 0 ? text.Length : end)].Split('\n').Count(l => l.TrimStart().StartsWith("Frame=" + "", StringComparison.Ordinal)); }
            Check(Rows("FRAME OFFSET ALONG LENGTH ASSIGNMENTS") >= 1 && System.Text.RegularExpressions.Regex.Matches(text, @"TABLE:  ""FRAME OFFSET ALONG LENGTH ASSIGNMENTS""").Count == 1, "one offsets table");
            Check(System.Text.RegularExpressions.Regex.IsMatch(text, @"AdvanceAxes=Yes"), "the typical axes row says advanced");
            foreach (var t in new[] { "FRAME MATERIAL TEMPERATURES", "FRAME HINGE ASSIGNS 00 - HINGE DISTRIBUTION TYPE", "FRAME HINGE ASSIGNS 02 - USER DEFINED PROPERTIES", "FRAME LOCAL AXES ASSIGNMENTS 2 - ADVANCED" })
                Check(System.Text.RegularExpressions.Regex.Matches(text, "TABLE:  \"" + System.Text.RegularExpressions.Regex.Escape(t) + "\"").Count == 1, "the .s2k has " + t + " once");
            var back = S2kReader.Read(text, "Frame").Model;
            var b2 = back.LineAssigns.First(a => a.Label == beam.Label && a.Story == beam.Story);
            Check(AssignTables.Row(b2, "Frame Material Temperatures").GetValueOrDefault("Temp") == "35", "the material temperature came back");
            Check(AssignTables.Row(b2, "Frame Hinge Assigns 02 - User Defined Properties").GetValueOrDefault("RelDist") == "0.25", "the user hinge came back");
            Check(AssignTables.Row(b2, "Frame Hinge Assigns 17 - Auto ASCE 41-17 - Concrete Beam").GetValueOrDefault("VCase") == "DEAD", "the ASCE 41-17 auto hinge came back");
            Check(System.Text.RegularExpressions.Regex.Matches(text, @"TABLE:  ""FRAME HINGE ASSIGNS 17 - AUTO ASCE 41-17 - CONCRETE BEAM""").Count == 1, "one ASCE 41-17 concrete beam table");
            Check(AssignTables.Row(b2, "Frame Local Axes Assignments 2 - Advanced").GetValueOrDefault("CoordDir1") == "+Y", "the advanced axes came back");
            Run(link, "assign_frame_data", new { objects = new[] { b }, release_i = new[] { "M3" }, release_j = Array.Empty<string>() });
            var (pi, pj) = (m.Line(beam.Label)!.PointI, m.Line(beam.Label)!.PointJ);
            Run(link, "assign_frame_data", new { objects = new[] { b }, reverse = "global" });
            var x = link.Model.LineAssigns.First(a => a.Label == beam.Label && a.Story == "Story1");
            Check(link.Model.Line(beam.Label)!.PointI == pj && link.Model.Line(beam.Label)!.PointJ == pi, "the ends swapped");
            var (ri, rj) = PropertyDefs.ReleasesOf(x);
            Check(ri.Count == 0 && rj.SequenceEqual(new[] { "M3" }), "the M3 release stayed at the same joint: now end J");
            Check(PropertyDefs.Value(x.Extra, "LENGTHOFFI") == "0.3" && PropertyDefs.Value(x.Extra, "LENGTHOFFJ") == "0.2", "the offsets stayed at their joints");
        });
        yield return ("sap2000 Assign > Area forms: every form's rows (SapFormRoundTrip.AreaAssigns) go into the .s2k as SAP2000's own tables and come back on the area; Reverse Local 3 reverses the corners", () =>
        {
            var link = Frame();
            var m = link.Model;
            m.Target = "sap2000";
            var slab = m.AreaAssigns.First(a => a.Story == "Story1");
            var mat = m.Materials.First(x => x.IsConcrete).Name;
            var obj = slab.Label + "@Story1";
            foreach (var (form, _, args, _) in CsiProMax.Assistant.Sap2000.SapFormRoundTrip.AreaAssigns)
            {
                var json = JsonNode.Parse(args.Replace("{mat}", mat))!.AsObject();
                json["objects"] = new JsonArray(obj);
                PropertyTools.All.Single(x => x.Name == "assign_shell_data").Invoke(JsonDocument.Parse(json.ToJsonString()).RootElement, link);
            }
            var text = S2kWriter.Write(m, "area.s2k").Text;
            var name = S2kWriter.Name(slab.Label, slab.Story);
            var tables = CsiProMax.CsiTables.CsiTableText.Parse(text);
            foreach (var (form, table, _, row) in CsiProMax.Assistant.Sap2000.SapFormRoundTrip.AreaAssigns)
            {
                var rows = tables.FirstOrDefault(t => t.Key.Equals(table, StringComparison.OrdinalIgnoreCase)).Value ?? [];
                var mine = rows.Where(r => r.GetValueOrDefault("Area") == name).ToList();
                Check(mine.Count > 0, $"{form}: the .s2k has no {table} row for {name}");
                Check(mine.Exists(r => row.All(kv => double.TryParse(kv.Value.Replace("{mat}", mat), System.Globalization.CultureInfo.InvariantCulture, out var want) && double.TryParse(r.GetValueOrDefault(kv.Key), System.Globalization.CultureInfo.InvariantCulture, out var got) ? Math.Abs(want - got) < 1e-9 : r.GetValueOrDefault(kv.Key) == kv.Value.Replace("{mat}", mat))),
                    $"{form}: {table} for {name} is {string.Join(" | ", mine.Select(r => string.Join(" ", r.Select(kv => kv.Key + "=" + kv.Value))))}");
            }
            var back = S2kReader.Read(text, "Area").Model;
            var a2 = back.AreaAssigns.First(a => a.Label == slab.Label && a.Story == slab.Story);
            Check(AssignTables.Row(a2, "Area Overwrites - Thickness").GetValueOrDefault("Thick3") == "0.35", "the thickness overwrite came back");
            Check(AssignTables.Row(a2, "Area Assignments - Material Overwrites").GetValueOrDefault("Material") == mat, "the material overwrite came back");
            Check(AssignTables.Row(a2, "Area Assignments - Additional Mass").GetValueOrDefault("AddedMass") == "0.03", "the area mass came back");
            Check(AssignTables.Row(a2, "Area Assignments - Local Axes").GetValueOrDefault("Angle") == "30", "the local axis angle came back");
            Check(Math.Abs(PropertyDefs.Modifiers(a2.Extra, PropertyDefs.ShellModifiers)["M11MOD"] - 0.25) < 1e-9, "the stiffness modifiers came back");
            Check(AssignTables.Row(a2, "Area Material Temperatures").GetValueOrDefault("Temp") == "20", "the material temperature came back");
            // Reverse Local 3: corner 1 stays, the others run the other way.
            var before = m.Area(slab.Label)!.PointNames.ToList();
            var others = m.AreaAssigns.Where(a => a.Label == slab.Label).Select(a => a.Label + "@" + a.Story).ToArray();
            PropertyTools.All.Single(x => x.Name == "reverse_objects").Invoke(JsonDocument.Parse(JsonSerializer.Serialize(new { objects = others })).RootElement, link);
            var after = m.Area(slab.Label)!.PointNames;
            Check(after[0] == before[0] && after[1] == before[^1] && after[^1] == before[1], "Reverse Local 3 runs the corners the other way: " + string.Join(",", after));
            if (others.Length > 1) Refused(link, "reverse_objects", new { objects = new[] { obj } }, "select it on each");
        });
        // SAP2000 numbers frames, areas and joints each on their own: area 4's and joint 4's forms showed frame 4 (2026-12-31).
        yield return ("assign tables: with the kind given, a frame, an area and a joint of one number are each answered with their own assignments", () =>
        {
            var link = Frame();
            var m = link.Model;
            var beam = m.LineAssigns.First(a => m.Line(a.Label)!.Kind == LineKind.Beam && a.Story == "Story1");
            var slab = m.AreaAssigns.First(a => a.Story == "Story1");
            var (line, was) = (m.Line(beam.Label)!, slab.Label);
            m.Area(was)!.Label = line.Label;
            foreach (var a in m.AreaAssigns.Where(a => a.Label == was)) a.Label = line.Label;
            var name = line.Label + "@Story1";
            string Kind(object args) => Run(link, "property_definitions", args)["objects"]![0]!["kind"]!.GetValue<string>();
            Check(Kind(new { objects = new[] { name }, kind = "area" }) == "shell", "the area is answered with another object");
            Check(Kind(new { objects = new[] { name }, kind = "frame" }) == "frame" && Kind(new { objects = new[] { name } }) == "frame", "the frame is not the frame");
            var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            Check(page.Contains("function pdKind(names)") && page.Contains("liveData(o.name, o.type === \"f\" ? \"frame\" : \"area\")") && page.Contains("liveData(full, \"joint\")"), "the forms do not say which kind they ask for");
        });
        yield return ("assign tables: added mass, output stations, T/C limits, edge releases and an opening reach the model, the .cpm, Replicate and SAP2000's tables", () =>
        {
            var link = Frame();
            var m = link.Model;
            var beam = m.LineAssigns.First(a => m.Line(a.Label)!.Kind == LineKind.Beam && a.Story == "Story1");
            var slab = m.AreaAssigns.First(a => a.Story == "Story1");
            var point = m.PointAssigns.FirstOrDefault(p => p.Story == "Story1")?.Point ?? m.Points[0].Name;
            var b = beam.Label + "@Story1";
            Run(link, "assign_frame_data", new { objects = new[] { b }, tables = new Dictionary<string, object>
            {
                ["Frame Assignments - Additional Mass"] = new[] { new { AddedMass = "0.25" } },
                ["Frame Assignments - Output Stations"] = new[] { new { StationOpt = "Min Stations", MinStations = "9" } },
                ["Frame Assignments - Tension and Compression Limits"] = new[] { new Dictionary<string, object> { ["IncludeTens"] = true, ["TensLimit"] = "0" } },
            } });
            Check(AssignTables.Row(beam, "Frame Assignments - Output Stations")["MinStations"] == "9", "the output stations are kept");
            Check(AssignTables.Row(beam, "Frame Assignments - Tension and Compression Limits")["IncludeTens"] == "Yes", "true is kept as Yes");
            Run(link, "assign_shell_data", new { objects = new[] { slab.Label + "@Story1" }, tables = new Dictionary<string, object>
            {
                ["Area Assignments - Additional Mass"] = new[] { new { AddedMass = "0.1" } },
                ["Area Assignments - Edge Releases"] = new[] { new { EdgeNumber = "1", RBending = "Yes" }, new { EdgeNumber = "3", RBending = "Yes" } },
            } });
            Run(link, "assign_joint_data", new { objects = new[] { point + "@Story1" }, tables = new Dictionary<string, object> { ["Joint Assignments - Additional Mass"] = new[] { new { MassXY = "2", MassZ = "0" } } } });
            var pd = (JsonObject)PropertyTools.All.Single(x => x.Name == "property_definitions").Invoke(JsonDocument.Parse(JsonSerializer.Serialize(new { objects = new[] { b, slab.Label + "@Story1", point + "@Story1" } })).RootElement, link);
            var objs = pd["objects"]!.AsArray();
            Check(objs[0]!["tables"]!["Frame Assignments - Additional Mass"]![0]!["AddedMass"]!.GetValue<string>() == "0.25", "property_definitions shows the frame's rows");
            Check(objs[1]!["tables"]!["Area Assignments - Edge Releases"]!.AsArray().Count == 2, "two edge release rows");
            Check(objs[2]!["tables"]!["Joint Assignments - Additional Mass"] is not null, "the joint's mass");
            Check(pd["assign_tables"]!["Frame Assignments - Output Stations"]!["fields"]!.AsArray().Count == 3, "the catalogue lists the fields");
            var cpm = ModelFile.FromJson(ModelFile.ToJson(m));
            Check(AssignTables.Row(cpm.AreaAssigns.Single(a => a.Label == slab.Label && a.Story == "Story1"), "Area Assignments - Additional Mass")["AddedMass"] == "0.1", "kept in the .cpm");
            var rows = AssignTables.Rows(m);
            Check(rows["Frame Assignments - Additional Mass"].Single()["Label"] == beam.Label && rows["Frame Assignments - Additional Mass"].Single()["Story"] == "Story1", "rows carry Story and Label for ETABS");
            var copy = ((JsonObject)Run(link, "replicate_objects", new { objects = new[] { b }, mode = "linear", dy = 20.0 }))["made"]![0]!.GetValue<string>().Split('@')[0];
            Check(AssignTables.Row(m.LineAssigns.Single(a => a.Label == copy && a.Story == "Story1"), "Frame Assignments - Additional Mass")["AddedMass"] == "0.25", "a copy keeps the rows");
            var s2k = S2kWriter.Write(m, "a.s2k");
            foreach (var t in new[] { "FRAME ADDED MASS ASSIGNMENTS", "FRAME TENSION AND COMPRESSION LIMITS", "AREA ADDED MASS ASSIGNMENTS", "JOINT ADDED MASS ASSIGNMENTS" })
                Check(s2k.Text.Contains("TABLE:  \"" + t + "\"", StringComparison.Ordinal), $"the .s2k has {t}");
            Check(!s2k.Text.Contains("Cable=", StringComparison.Ordinal), "SAP2000 26.3's frame added mass has no Cable field (0.4.57 full test)");
            Check(!s2k.Notes.Any(n => n.Contains("Assignments", StringComparison.Ordinal) || n.Contains("assign it in SAP2000", StringComparison.Ordinal) && n.Contains("Output", StringComparison.Ordinal)), "no note asks for the assignments by hand: " + string.Join(" | ", s2k.Notes));
            // An opening, by the .e2k's own keyword.
            Run(link, "assign_shell_data", new { objects = new[] { slab.Label + "@Story1" }, opening = true });
            Check(System.Text.RegularExpressions.Regex.IsMatch(E2kWriter.Write(m), "AREAASSIGN\\s+\"" + slab.Label + "\"\\s+\"Story1\".*OPENING\\s+\"Yes\""), "the .e2k says OPENING \"Yes\"");
            // Taking a table off.
            Run(link, "assign_frame_data", new { objects = new[] { b }, tables = new Dictionary<string, object> { ["Frame Assignments - Output Stations"] = Array.Empty<object>() } });
            Check(!beam.Tables!.ContainsKey("Frame Assignments - Output Stations"), "[] takes the table off");
        });

        yield return ("assign tables: a table that is not ETABS's, a field it lacks, the wrong kind or two rows where one goes are refused", () =>
        {
            var link = Frame();
            var m = link.Model;
            var b = m.LineAssigns.First(a => m.Line(a.Label)!.Kind == LineKind.Beam).Label + "@Story1";
            var s = m.AreaAssigns.First(a => a.Story == "Story1").Label + "@Story1";
            Refused(link, "assign_frame_data", new { objects = new[] { b }, tables = new Dictionary<string, object> { ["Frame Assignments - Nonsense"] = new[] { new { A = "1" } } } }, "no frame assignment table");
            Refused(link, "assign_frame_data", new { objects = new[] { b }, tables = new Dictionary<string, object> { ["Frame Assignments - Additional Mass"] = new[] { new { Mass = "1" } } } }, "no field 'Mass'");
            Refused(link, "assign_frame_data", new { objects = new[] { b }, tables = new Dictionary<string, object> { ["Area Assignments - Additional Mass"] = new[] { new { AddedMass = "1" } } } }, "no frame assignment table");
            Refused(link, "assign_shell_data", new { objects = new[] { s }, tables = new Dictionary<string, object> { ["Area Assignments - Additional Mass"] = new[] { new { AddedMass = "1" }, new { AddedMass = "2" } } } }, "one row");
        });

        yield return ("assign tables: ETABS-only assignments survive the model going to SAP2000 and back to ETABS, in the model and its .cpm", () =>
        {
            var link = Frame();
            var m = link.Model;
            var beam = m.LineAssigns.First(a => m.Line(a.Label)!.Kind == LineKind.Beam && a.Story == "Story1");
            var slab = m.AreaAssigns.First(a => a.Story == "Story1");
            var etabsOnly = new Dictionary<string, object>
            {
                ["Frame Assignments - Column Splice Overwrites"] = new[] { new { SpliceOpt = "Splice at Height", SpliceHt = "1.2" } },
                ["Frame Assignments - Floor Cracking"] = new[] { new { Consider = "Yes" } },
                ["Frame Assignments - Moment Frame Beam Connection Type"] = new[] { new { Type = "Pinned" } },
                // On a line (a null line in ETABS), not an area (ETABS 23.2, the J export).
                ["Area Assignments - Slab Line Releases"] = new[] { new { ShearL = "Yes" } },
            };
            Run(link, "assign_frame_data", new { objects = new[] { beam.Label + "@Story1" }, tables = etabsOnly });
            Run(link, "assign_shell_data", new { objects = new[] { slab.Label + "@Story1" }, tables = new Dictionary<string, object> { ["Area Assignments - Slab Rib Locations"] = new[] { new { X = "1", Y = "2" } } } });
            string Rows(StructuralModel x) => JsonSerializer.Serialize(AssignTables.Rows(x).OrderBy(t => t.Key, StringComparer.Ordinal).ToDictionary(t => t.Key, t => t.Value));
            var before = Rows(m);
            var program = ModelerTools.All.Single(x => x.Name == "set_model_program");
            program.Invoke(JsonDocument.Parse("""{"program":"sap2000"}""").RootElement, link);
            Check(link.Model.Target == "sap2000", "the model is for SAP2000 now");
            S2kWriter.Write(link.Model, "a.s2k");
            var viaFile = ModelFile.FromJson(ModelFile.ToJson(link.Model));
            Check(Rows(viaFile) == before, "the SAP2000 model's .cpm keeps the ETABS-only rows");
            program.Invoke(JsonDocument.Parse("""{"program":"etabs"}""").RootElement, link);
            Check(link.Model.Target is null or "etabs", "back to ETABS: " + link.Model.Target);
            Check(Rows(link.Model) == before, "back in ETABS the rows are all there, as they were");
            Check(AssignTables.Rows(link.Model)["Frame Assignments - Column Splice Overwrites"].Single()["SpliceHt"] == "1.2", "the splice height is intact");
        });
        yield return ("SAP2000 Material Property Options: an orthotropic material keeps its E2 E3, G13 G23, U13 U23 and A2 A3 through the .s2k (forms recount 2026-12-14)", () =>
        {
            var link = Frame();
            var m = link.Model;
            m.Target = "sap2000";
            Run(link, "define_material_data", new
            {
                name = "CPM-ORTHO", type = "Concrete", values = new Dictionary<string, object> { ["WEIGHTPERVOLUME"] = 25, ["E"] = 30000000, ["U"] = 0.2, ["A"] = 1e-5, ["FC"] = 30000 },
                tables = new Dictionary<string, object>
                {
                    ["General"] = new[] { new Dictionary<string, string> { ["SymType"] = "Orthotropic" } },
                    ["Basic Mechanical Properties"] = new[] { new Dictionary<string, string> { ["E2"] = "20000000", ["E3"] = "10000000", ["G13"] = "5000000", ["G23"] = "4000000", ["G12"] = "9000000", ["U13"] = "0.15", ["U23"] = "0.1", ["A2"] = "2E-05", ["A3"] = "3E-05" } },
                },
            });
            var text = S2kWriter.Write(m, "ortho.s2k").Text;
            Check(System.Text.RegularExpressions.Regex.IsMatch(text, @"Material=CPM-ORTHO\s+Type=Concrete\s[^\n]*SymType=Orthotropic"), "the General row says Orthotropic: " + string.Join(" | ", text.Split('\n').Where(l => l.Contains("CPM-ORTHO"))));
            Check(System.Text.RegularExpressions.Regex.IsMatch(text, @"Material=CPM-ORTHO\s+UnitWeight=\S+\s+UnitMass=\S+\s+E1=30000000\s+E2=20000000\s+E3=10000000\s+G12=9000000\s+G13=5000000\s+G23=4000000\s+U12=0.2\s+U13=0.15\s+U23=0.1\s+A1=0.00001\s+A2=0.00002\s+A3=0.00003"), "the directional values in Basic Mechanical Properties: " + string.Join(" | ", text.Split('\n').Where(l => l.Contains("CPM-ORTHO"))));
            var back = S2kReader.Read(text, "Ortho").Model;
            var write2 = S2kWriter.Write(back, "ortho2.s2k").Text;
            Check(write2.Contains("SymType=Orthotropic") && write2.Contains("E3=10000000") && write2.Contains("A3=0.00003"), "read back and written again, still orthotropic with its values");
        });
        yield return ("SAP2000 Coupled Nonlinear Material Data: the coupled modeling type goes into the .s2k as P4 saved it (CPM-COUP concrete Modified Darwin-Pecknold, CPM-TD steel Von Mises, 2026-12-14)", () =>
        {
            var link = Frame();
            var m = link.Model;
            m.Target = "sap2000";
            Run(link, "define_material_data", new { name = "CPM-COUP", type = "Concrete", values = new Dictionary<string, object> { ["WEIGHTPERVOLUME"] = 25, ["E"] = 30000000, ["U"] = 0.2, ["A"] = 1e-5, ["FC"] = 30000 },
                tables = new Dictionary<string, object> { ["Concrete Data"] = new[] { new Dictionary<string, string> { ["CoupModType"] = "Modified Darwin-Pecknold" } } } });
            Run(link, "define_material_data", new { name = "CPM-VM", type = "Steel", values = new Dictionary<string, object> { ["WEIGHTPERVOLUME"] = 77, ["E"] = 200000000, ["U"] = 0.3, ["A"] = 1.17e-5, ["FY"] = 345000, ["FU"] = 450000 },
                tables = new Dictionary<string, object> { ["Steel Data"] = new[] { new Dictionary<string, string> { ["CoupModType"] = "Von Mises" } } } });
            var text = S2kWriter.Write(m, "coup.s2k").Text.Replace(" _\n", " ");
            Check(System.Text.RegularExpressions.Regex.IsMatch(text, @"Material=CPM-COUP\s+Fc=[^\n]*CoupModType=""Modified Darwin-Pecknold"""), "concrete: " + text.Split('\n').FirstOrDefault(l => l.Contains("Material=CPM-COUP   Fc")));
            Check(System.Text.RegularExpressions.Regex.IsMatch(text, @"Material=CPM-VM\s+Fy=[^\n]*CoupModType=""Von Mises"""), "steel: " + text.Split('\n').FirstOrDefault(l => l.Contains("Material=CPM-VM   Fy")));
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            Check(html.Contains("dialog(\"Coupled Nonlinear Material Data\"") && !html.Contains("id=\"mCoup\" disabled"), "the Coupled Nonlinear Data button opens SAP2000's form");
        });
        yield return ("SAP2000 Material Property Options: an anisotropic material goes into the .s2k as SAP2000 26.3 saved CPM-ANI (P4 2026-12-14), every coupling in its order", () =>
        {
            var link = Frame();
            var m = link.Model;
            m.Target = "sap2000";
            Run(link, "define_material_data", new
            {
                name = "CPM-ANI", type = "Concrete", values = new Dictionary<string, object> { ["WEIGHTPERVOLUME"] = 25, ["E"] = 30000000, ["U"] = 0.2, ["A"] = 1e-5, ["FC"] = 30000 },
                tables = new Dictionary<string, object>
                {
                    ["General"] = new[] { new Dictionary<string, string> { ["SymType"] = "Anisotropic" } },
                    ["Basic Mechanical Properties"] = new[] { new Dictionary<string, string> { ["E2"] = "20000000", ["U14"] = "0.05", ["A12"] = "1E-06" } },
                },
            });
            var text = S2kWriter.Write(m, "ani.s2k").Text;
            var lines = string.Join(" ", text.Split('\n').Where(l => l.Contains("CPM-ANI") || l.StartsWith("        U13", StringComparison.Ordinal)));
            Check(System.Text.RegularExpressions.Regex.IsMatch(text, @"Material=CPM-ANI\s+Type=Concrete\s[^\n]*SymType=Anisotropic"), "the General row says Anisotropic: " + lines);
            var flat = text.Replace(" _\n", " ");
            Check(System.Text.RegularExpressions.Regex.IsMatch(flat, @"Material=CPM-ANI\s+UnitWeight=\S+\s+UnitMass=\S+\s+E1=30000000\s+E2=20000000\s+E3=30000000\s+G12=\S+\s+G13=\S+\s+G23=\S+\s+U12=0.2\s+U13=0.2\s+U23=0.2\s+U14=0.05\s+U24=0\s+U34=0\s+U15=0\s+U25=0\s+U35=0\s+U45=0\s+U16=0\s+U26=0\s+U36=0\s+U46=0\s+U56=0\s+A1=0.00001\s+A2=0.00001\s+A3=0.00001\s+A12=0.000001\s+A13=0\s+A23=0"),
                "the couplings in P4's order: " + flat.Split('\n').FirstOrDefault(l => l.Contains("Material=CPM-ANI   UnitWeight")));
        });
        yield return ("set_section: SAP2000's None (Assign Frame Sections / Assign Area Sections list it) is taken on a SAP2000 model and goes into the .s2k as SAP2000 26.3 saved it (P1 2026-12-14); ETABS keeps refusing a section it does not have", () =>
        {
            var link = Frame();
            var m = link.Model;
            var beam = m.LineAssigns.First(a => m.Line(a.Label)!.Kind == LineKind.Beam && a.Story == "Story1");
            var slab = m.AreaAssigns.First(a => a.Story == "Story1");
            // ETABS's own None makes the beam a null line since F06 of refused-5 (2027-01-01); any other name it does not have is refused.
            Refused(link, "set_section", new { frames = new[] { beam.Label + "@Story1" }, section = "Nothing" }, "There is no frame section 'Nothing'");
            m = link.Model; // a refused edit puts the model back as it was
            beam = m.LineAssigns.First(a => a.Label == beam.Label && a.Story == "Story1");
            slab = m.AreaAssigns.First(a => a.Label == slab.Label && a.Story == "Story1");
            m.Target = "sap2000";
            Run(link, "set_section", new { frames = new[] { beam.Label + "@Story1" }, areas = new[] { slab.Label + "@Story1" }, section = "None" });
            Check(beam.Section == "None" && slab.Section == "None", "the beam and the slab hold SAP2000's None");
            // P1: "Frame=1011   AnalSect=None" (no AutoSelect, no MatProp) and "Area=62   Section=None   MatProp=Default".
            var text = S2kWriter.Write(m, "none.s2k").Text;
            var frame = S2kWriter.Name(beam.Label, "Story1"); var area = S2kWriter.Name(slab.Label, "Story1");
            Check(System.Text.RegularExpressions.Regex.IsMatch(text, @"\n\s*Frame=" + System.Text.RegularExpressions.Regex.Escape(frame) + @"\s+AnalSect=None\s*\r?\n"), "the frame's assignment is SAP2000's: " + string.Join(" | ", text.Split('\n').Where(l => l.Contains("Frame=" + frame + " ") && l.Contains("Sect"))));
            Check(System.Text.RegularExpressions.Regex.IsMatch(text, @"Area=" + System.Text.RegularExpressions.Regex.Escape(area) + @"\s+Section=None\s+MatProp=Default"), "the area's assignment is SAP2000's");
            var back = S2kReader.Read(text, "None").Model;
            Check(back.LineAssigns.Exists(x => x.Section == "None") && back.AreaAssigns.Exists(x => x.Section == "None"), "read back, both still have no section");
        });
    }
}
