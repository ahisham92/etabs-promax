using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.CsiTables;
using CsiProMax.E2k;
using CsiProMax.F2k;
using CsiProMax.Model;
using CsiProMax.S2k;

/// <summary>What the .e2k has no place for: SAP2000's joint constraints and moving loads, SAFE's own strips and soil (ExtraTools).</summary>
static class ExtrasTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static OfflineEtabs Frame() => new(Templates.ConcreteFrame("Extras", [6, 5], [4], 3, 3.2));

    static JsonObject Run(ICsiLink link, string tool, object args) =>
        (JsonObject)ExtraTools.All.Concat(PropertyTools.All).Concat(ModelerTools.All).Concat(DefineTools.All).Concat(CaseTools.All).Single(x => x.Name == tool).Run(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, link);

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

    static Dictionary<string, List<Dictionary<string, string>>> Tables(string text) => CsiTableText.Parse(text);

    static List<LineAssign> Beams(StructuralModel m) => m.LineAssigns.Where(x => m.Line(x.Label)!.Kind == LineKind.Beam).ToList();

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("extras: a Modeler model is made for one program, chosen at New Model; it is kept in the .cpm, and saving writes that program's file", () =>
        {
            var link = new OfflineEtabs();
            Run(link, "new_model", new { title = "P", program = "sap2000", template = "concrete_frame", x_spans = new[] { 6.0 }, y_spans = new[] { 5.0 }, stories = 2, story_height = 3.0 });
            Check(link.Model.Target == "sap2000", "made for SAP2000");
            Check(ModelFile.FromJson(ModelFile.ToJson(link.Model)).Target == "sap2000", "kept in the .cpm");
            var folder = Path.Combine(Path.GetTempPath(), "cpm-target-" + Guid.NewGuid().ToString("N"));
            try
            {
                var saved = Run(link, "save_model_as", new { name = "P", folder });
                Check(saved["program"]!.GetValue<string>() == "SAP2000" && File.Exists(Path.Combine(folder, "P.s2k")) && saved["file"]!.GetValue<string>().EndsWith(".s2k"), "saving writes the .s2k: " + saved.ToJsonString());
                Check(File.Exists(Path.Combine(folder, "P.cpms")), "and the .cpms (a SAP2000 model's own extension)");
                Check(OfflineEtabs.Load(Path.Combine(folder, "P.cpms")).Target == "sap2000", "the .cpms opens as a SAP2000 model again");
                var changed = Run(link, "set_model_program", new { program = "safe" });
                Check(changed["program"]!.GetValue<string>() == "SAFE" && changed["was"]!.GetValue<string>() == "SAP2000" && link.Model.Target == "safe", "changed to SAFE");
                Run(link, "save_model_as", new { name = "P2", folder });
                Check(File.Exists(Path.Combine(folder, "P2.f2k")), "a SAFE model saves its .f2k");
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
            Refused(link, "set_model_program", new { program = "revit" }, "one of");
            var etabs = new OfflineEtabs();
            Run(etabs, "new_model", new { title = "E" });
            Check(etabs.Model.Target == "etabs", "ETABS when none is given");
        });

        yield return ("extras: joint constraints of every type go into the .s2k with their joints, beside the floors' diaphragms, and stay out of the .e2k", () =>
        {
            var link = Frame(); link.Model.Target = ProgramOptions.Sap2000; // SAP2000's own (Ahmed 2026-12-05: an ETABS model takes none)
            // The .e2k's header carries the time it was written: fixed, so the two writes compare (CI flake, 2026-11-26).
            var was = E2kWriter.SavedAt;
            E2kWriter.SavedAt = new DateTime(2026, 11, 26, 12, 0, 0);
            var e2kBefore = E2kWriter.Write(link.Model);
            foreach (var type in ExtrasDefs.ConstraintTypes)
                Run(link, "define_constraint", new { name = "C-" + type, type, tolerance = 0.01 });
            Check(link.Model.Extras!.Constraints.Single(c => c.Type == "Local").Dofs.SequenceEqual(ExtrasDefs.LocalDofs), "a local constraint ties U1..R3 by default");
            Check(link.Model.Extras.Constraints.Single(c => c.Type == "Plate").Axis == "Z", "a plate is about Z by default");
            var b = Beams(link.Model)[0];
            var line = link.Model.Line(b.Label)!;
            Run(link, "assign_joint_constraint", new { objects = new[] { line.PointI + "@" + b.Story, line.PointJ + "@" + b.Story.ToLowerInvariant() }, constraint = "C-Body" });
            Check(link.Model.Extras.Constraints.Single(c => c.Name == "C-Body").Joints.SequenceEqual([line.PointI + "@" + b.Story, line.PointJ + "@" + b.Story]), "the joints, by the story's own name");
            var t = Tables(S2kWriter.Write(link.Model, "a.s2k").Text);
            Check(t["CONSTRAINT DEFINITIONS - BODY"].Single()["UX"] == "Yes", "the body constraint");
            Check(t["CONSTRAINT DEFINITIONS - WELD"].Single()["Tolerance"] == "0.01", "the weld's tolerance");
            Check(t["CONSTRAINT DEFINITIONS - LOCAL"].Single().ContainsKey("U1") && !t["CONSTRAINT DEFINITIONS - LOCAL"].Single().ContainsKey("CoordSys"), "the local constraint in local axes");
            Check(t["JOINT CONSTRAINT ASSIGNMENTS"].Count(r => r["Constraint"] == "C-Body") == 2, "its two joints");
            // As SAP2000 24 exports the table: Joint and Constraint only. SAP2000 24 refused rows with a Type field and aborted
            // the Modeler's .s2k (gap S8, 0.4.114 rerun, Ehab 2026-12-13); the reader finds the type by its definition table.
            Check(t["JOINT CONSTRAINT ASSIGNMENTS"].All(r => !r.ContainsKey("Type")), "no Type field in Joint Constraint Assignments (SAP2000 24 refuses it)");
            var reread = CsiProMax.S2k.S2kReader.Read(S2kWriter.Write(link.Model, "a.s2k").Text, "Extras").Model;
            Check(reread.Extras!.Constraints.Single(c => c.Name == "C-Body").Joints.Count == 2 && reread.Diaphragms.Count >= 1, "read back without a Type field: the body's two joints and the floors' diaphragm");
            Check(t["CONSTRAINT DEFINITIONS - DIAPHRAGM"].Count >= 2, "the floors' diaphragms and the one defined, in one table");
            var e2kAfter = E2kWriter.Write(link.Model);
            E2kWriter.SavedAt = was;
            Check(e2kAfter == e2kBefore, "the .e2k does not change");
            var back = ModelFile.FromJson(ModelFile.ToJson(link.Model));
            Check(back.Extras!.Constraints.Count == ExtrasDefs.ConstraintTypes.Length, "kept in the .cpm");
            Refused(link, "define_constraint", new { name = "C-X", type = "Glue" }, "constraint type");
            Refused(link, "define_constraint", new { name = "C-X", type = "Weld" }, "tolerance");
            Refused(link, "define_constraint", new { name = "C-X", type = "Equal", dofs = new[] { "U1" } }, "not 'U1'");
            Refused(link, "assign_joint_constraint", new { objects = new[] { "NOPE@" + b.Story }, constraint = "C-Body" }, "no point");
            Refused(link, "assign_joint_constraint", new { objects = new[] { line.PointI + "@" + b.Story }, constraint = "C-None" }, "no constraint");
            Run(link, "assign_joint_constraint", new { objects = new[] { line.PointI + "@" + b.Story }, constraint = "" });
            Check(link.Model.Extras.Constraints.Single(c => c.Name == "C-Body").Joints.Count == 1, "\"\" takes a joint out");
            foreach (var type in ExtrasDefs.ConstraintTypes) Run(link, "define_constraint", new { name = "C-" + type, delete = true });
            Check(link.Model.Extras is null, "nothing left: no extras in the file");
        });

        yield return ("extras: lanes, vehicles, vehicle classes and a moving load case go into the .s2k, and what is used cannot be deleted", () =>
        {
            var link = Frame(); link.Model.Target = ProgramOptions.Sap2000; // SAP2000's own (Ahmed 2026-12-05: an ETABS model takes none)
            var beams = Beams(link.Model).Where(x => x.Story == Beams(link.Model)[^1].Story).Take(2).Select(x => x.Label + "@" + x.Story).ToArray();
            Run(link, "define_lane", new { name = "L1", frames = beams, offset = 0.5, width = 3 });
            Run(link, "define_vehicle", new { name = "HL", standard = "hl-93k" });
            Run(link, "define_vehicle", new { name = "TRK", axles = new object[] { new { load = 35 }, new { load = 145, spacing = 4.3 } }, uniform = 9.3 });
            Run(link, "define_vehicle_class", new { name = "VC", vehicles = new object[] { new { vehicle = "HL" }, new { vehicle = "TRK", scale = 1.25 } } });
            Run(link, "define_moving_case", new { name = "MOVE", assignments = new object[] { new { @class = "VC", lanes = new[] { "L1" } } } });
            var t = Tables(S2kWriter.Write(link.Model, "a.s2k").Text);
            Check(t["LANE DEFINITION DATA"].Count == 2 && t["LANE DEFINITION DATA"][0]["Width"] == "3", "the lane along its two frames");
            Check(t["VEHICLES 1 - STANDARD VEHICLES"].Single(r => r["VehName"] == "HL")["Type"] == "HL-93K", "the standard truck by its own name");
            Check(t["VEHICLES 2 - GENERAL VEHICLES 1 - GENERAL"].Single()["NumInter"] == "1", "the general truck, one axle behind the first");
            var loads = t["VEHICLES 3 - GENERAL VEHICLES 2 - LOADS"];
            Check(loads.Count == 3 && loads[0]["LoadType"] == "Leading Load" && loads[1]["InterMinD"] == "4.3" && loads[1]["InterAxle"] == "145" && loads[2]["LoadType"] == "Trailing Load", "the general truck's axles");
            Check(t["VEHICLES 4 - VEHICLE CLASSES"].Count == 2, "the class's two vehicles");
            Check(t["LOAD CASE DEFINITIONS"].Single(r => r["Case"] == "MOVE")["Type"] == "LinMoving", "the moving load case");
            Check(t["CASE - MOVING LOAD 1 - LANE ASSIGNMENTS"].Single() is var asg && asg["MaxLoaded"] == "1" && asg["NumLanes"] == "1" && !asg.ContainsKey("Lane"), "its lane assignment");
            Check(t["CASE - MOVING LOAD 2 - LANES LOADED"].Single()["Lane"] == "L1", "the lane it loads");
            Refused(link, "define_vehicle", new { name = "X" }, "axles");
            Refused(link, "define_vehicle", new { name = "X", standard = "Lorry" }, "standard vehicle");
            Refused(link, "define_lane", new { name = "X", frames = new[] { "NOPE@NOPE" }, width = 3 }, "no frame");
            Refused(link, "define_vehicle_class", new { name = "X", vehicles = new object[] { new { vehicle = "NOPE" } } }, "no vehicle");
            Refused(link, "define_moving_case", new { name = "X", assignments = new object[] { new { @class = "VC", lanes = new[] { "L1" }, min_loaded = 2 } } }, "cannot be");
            Refused(link, "define_moving_case", new { name = "Dead", assignments = new object[] { new { @class = "VC", lanes = new[] { "L1" } } } }, "already a load case");
            Refused(link, "define_lane", new { name = "L1", delete = true }, "used by MOVE");
            Refused(link, "define_vehicle", new { name = "TRK", delete = true }, "used by VC");
            Run(link, "define_moving_case", new { name = "MOVE", delete = true });
            Run(link, "define_vehicle_class", new { name = "VC", delete = true });
            Run(link, "define_lane", new { name = "L1", delete = true });
            var defs = Run(link, "extra_definitions", new { });
            Check(defs["vehicles"]!.AsArray().Count == 2 && defs["lanes"]!.AsArray().Count == 0, "listed: " + defs.ToJsonString());
        });

        yield return ("extras: a hand-drawn strip and each slab's area spring as soil go into the SAFE file", () =>
        {
            var link = Frame();
            Run(link, "define_strip", new { name = "MY-A", layer = "A", points = new[] { new[] { 0.0, 2.5 }, new[] { 6.0, 2.5 }, new[] { 11.0, 3.0 } }, width_left = 1, width_right = 1.5 });
            Run(link, "define_strip", new { name = "CSA1", layer = "B", points = new[] { new[] { 1.0, 0.0 }, new[] { 1.0, 4.0 } }, width_left = 0.5, width_right = 0.5 });
            var plain = F2kWriter.Write(link.Model, new F2kOptions(Story: link.Model.Stories[1].Name));
            var strips = Tables(plain.Text)["STRIP OBJECT CONNECTIVITY"];
            Check(strips.Count(r => r["Name"] == "MY-A") == 2 && strips.First(r => r["Name"] == "MY-A")["Number Segments"] == "2" && strips.First(r => r["Name"] == "MY-A")["Start Width Right"] == "1.5", "the hand-drawn strip through its three points");
            Check(strips.Where(r => r["Name"] == "CSA1").All(r => r["Layer"] == "B"), "it replaces the grid strip of the same name");
            Check(!Tables(plain.Text).ContainsKey("SPRING PROPERTY DEFINITIONS - AREA SPRINGS"), "no soil without a spring or a subgrade");
            Run(link, "define_spring", new { kind = "area", name = "SOIL-K", values = new { U3 = 20000 } });
            var floor = link.Model.AreaAssigns.First(x => link.Model.Area(x.Label)!.Kind == AreaKind.Floor && x.Story == link.Model.Stories[1].Name);
            Run(link, "assign_shell_data", new { objects = new[] { floor.Label + "@" + floor.Story }, spring = "SOIL-K" });
            var t = Tables(F2kWriter.Write(link.Model, new F2kOptions(Story: floor.Story)).Text);
            Check(t["SPRING PROPERTY DEFINITIONS - AREA SPRINGS"].Single()["Stiffnes U3"] == "20000", "the spring's U3 as the subgrade modulus");
            Check(t["AREA ASSIGNMENTS - AREA SPRINGS"].Single()["Spring Property"] == "SOIL-K", "on that slab only");
            var mat = Tables(F2kWriter.Write(link.Model, new F2kOptions(Story: floor.Story, Subgrade: 5000)).Text);
            Check(mat["SPRING PROPERTY DEFINITIONS - AREA SPRINGS"].Single()["Name"] == "SOIL1" && mat["AREA ASSIGNMENTS - AREA SPRINGS"].Count > 1, "a subgrade given puts one soil under every slab");
            Refused(link, "define_strip", new { name = "X", points = new[] { new[] { 0.0, 0.0 } }, width_left = 1 }, "two points");
            Refused(link, "define_strip", new { name = "X", layer = "C", points = new[] { new[] { 0.0, 0.0 }, new[] { 1.0, 0.0 } }, width_left = 1 }, "strip layer");
            Refused(link, "define_strip", new { name = "X", points = new[] { new[] { 0.0, 0.0 }, new[] { 1.0, 0.0 } } }, "a width");
        });

        // What a Run in another SAFE takes by text file (gaps line 33, built 2027-01-01): a spectrum case with its function, and both kinds of modes.
        yield return ("extras: response spectrum and modal cases go into the SAFE file and come back the same (2027-01-01)", () =>
        {
            var link = Frame();
            Run(link, "define_load_case", new { name = "EIG", type = "Modal - Eigen", max_modes = 8, min_modes = 2, eigen_shift = 0.5, eigen_cutoff = 3, eigen_tolerance = 1e-7 });
            Run(link, "define_load_case", new { name = "RTZ", type = "Modal - Ritz", max_modes = 9, min_modes = 1, loads = new object[] { new { accel = "U1" }, new { pattern = "Dead" } } });
            AnalysisDefs.SetFunction(link.Model, new FunctionDef("RS1", "spectrum", [(0, 0.4), (0.5, 1), (2, 0.25)], 0.03));
            Run(link, "define_load_case", new { name = "SX", type = "Response Spectrum", modal_case = "EIG", damping = 0.03, eccentricity = 0.05, loads = new object[] { new { accel = "U1", function = "RS1", factor = 9.81, angle = 30 } } });
            var written = F2kWriter.Write(link.Model); var back = F2kReader.Read(written.Text, "t").Model;
            foreach (var n in new[] { "EIG", "RTZ", "SX" })
            {
                var (a, b) = (AnalysisDefs.ReadCase(link.Model.LoadCases.Find(c => c.Name == n)!), AnalysisDefs.ReadCase(back.LoadCases.Find(c => c.Name == n) ?? throw new Exception(n + " did not come back: " + string.Join("; ", written.Notes))));
                string Said(CaseDef d) => string.Join(" ", d.Type, d.MaxModes, d.MinModes, d.EigenShift, d.EigenCutoff, d.EigenTolerance, E2kText.Unquote(d.ModalCase ?? ""), d.ModalCombo, d.DirCombo, d.Damping, d.Eccentricity, string.Join(", ", d.Loads.Select(l => $"{l.Kind} {l.Name} {l.Factor} {E2kText.Unquote(l.Function ?? "")} {l.Angle}")));
                Check(Said(a) == Said(b), $"{n}: {Said(a)} / {Said(b)}");
            }
            Check(AnalysisDefs.ListFunctions(back).Find(f => f.Name == "RS1") is { Points.Count: 3 } f1 && f1.Points[1].Y == 1, "the function");
        });

        yield return ("extras: the Modeler gives its loads as the programs' load tables, so Properties and the information window show them (Ahmed 2026-11-26)", () =>
        {
            var link = Frame();
            var frame = link.Frames().First().Name;
            link.SetFrameLoad(frame, "Dead", 5, false);
            var point = link.Points().First();
            var (label, story) = (point.Name.Split('@')[0], point.Name.Split('@')[1]);
            link.Model.PointLoads.Add(new PointLoad { Object = label, Story = story, Tokens = ["TYPE", "\"FORCE\"", "LC", "\"Dead\"", "FZ", "-80"] });
            var names = link.Tables();
            foreach (var t in new[] { "Frame Loads - Distributed", "Joint Loads - Force" })
                Check(names.Any(n => n.Name == t && !n.Empty), t + " is listed with rows: " + string.Join(", ", names.Select(n => n.Name)));
            var dist = link.ReadTable("Frame Loads - Distributed", null, null);
            int U(string f) => Array.IndexOf(dist.Fields.ToArray(), f);
            Check(dist.Rows.Any(r => r[U("UniqueName")] == frame && r[U("LoadPattern")] == "Dead" && r[U("FOverLA")] == "5" && r[U("Direction")] == "Gravity"), "the frame's load is a row named as the Modeler names the frame");
            var joint = link.ReadTable("Joint Loads - Force", null, null);
            Check(joint.Rows.Any(r => r[Array.IndexOf(joint.Fields.ToArray(), "UniqueName")] == point.Name && r[Array.IndexOf(joint.Fields.ToArray(), "FZ")] == "-80"), "the joint load is a row named as the Modeler names the joint");
            var tables = (JsonObject)Pack.Build(link, ["Grid Definitions", .. OfflineEtabs.LoadTables], [], [], null, null).Content["tables"]!;
            Check(tables.ContainsKey("Frame Loads - Distributed") && tables.ContainsKey("Joint Loads - Force"), "the Modeler page's pack carries them: " + string.Join(", ", tables.Select(t => t.Key)));
            foreach (var file in new[] { "src/CsiProMax.Assistant/Tools/LiveView.cs", "src/CsiProMax.Assistant/Field/ModelerCheck.cs" })
                Check(File.ReadAllText(Path.Combine(SourceText.Root(), file)).Contains(".. OfflineEtabs.LoadTables]"), file + " does not give the Modeler page its load tables");
        });
        yield return ("extras: the Viewer and Modeler select joints and supports, open information on a right click, and filter the selection (Ahmed 2026-11-26)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "function jointsIn(p)", "function jointAt(p, x, y, r)", "function jointInfo(name)", "function rightClick(p, x, y, shift, cx, cy)", "function selFilter()", "function loadRowsOf(o)", "function showJointInTable(name, hit)", "addComment(t, {type: \"j\", kind: \"joint\"", "gotJ.forEach(n => pickOff ? selJ.delete(n) : selJ.add(n))", "function loadGrid(loads)", "[\"Filter Selection...\", \"selFilter\"" })
                Check(html.Contains(part), "viewer.html lost " + part);
            var check = ViewerCheck.Script;
            foreach (var step in new[] { "selection: a left-to-right window round a support selects the support joint", "selection: right click on an object opens its information, with a Loads tab holding its loads", "selection: the Filter keeps only the checked kinds of the selection" })
                Check(check.Contains(step), "the field test lost the step " + step);
        });
        yield return ("extras: the results forms match the programs field by field: Deformed Shape, Member Force Diagram for Frames, Shell Forces/Stresses, Joint Reactions (Ahmed 2026-11-26)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "function caseBox(list)", "function caseBoxWire(d, list)", "Case/Combo type", "Multivalued options", "<legend>Contour Options</legend>", "Draw Contours on Objects",
                "<legend>Other Options</legend>", ">Wire Shadow<", "Moment 3-3\"", "Fill Diagram", "Show Values on Diagram", "<legend>Component Type</legend>", "<legend>Output Components</legend>", "<legend>Stress Averaging</legend>" })
                Check(html.Contains(part), "viewer.html lost " + part);
            Check(html.Contains("[[\"OK\", d => applyDeformed(d)], [\"Close\"], [\"Apply\"") && html.Contains("[[\"OK\", d => applyForces(d)], [\"Close\"], [\"Apply\""), "OK, Close, Apply as the programs");
        });
        yield return ("extras: ETABS's Display result forms are ETABS 23.2's as pictured on Ahmed's PC: Deformed Shape, Reactions, Member Force Diagram for Frames/Piers/Spandrels/Links, Shell Forces/Stresses with Select Groups, Energy/Virtual Work Diagram, Story Response (2026-11-27)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "<legend>Load Case/Load Combination/Modal Case</legend>", "value=\"case\">Case</label>", "value=\"combo\">Combo</label>", "value=\"mode\">Mode</label>",
                "dialog(\"Deformed Shape\"", "Draw Contours on Objects", "Show Contours for", "Minimum Value for Contour Range", "Cubic Curve", "Hinge State Colored Dots are For", "IO, LS and CP Acceptance Points", "<legend>Animation Controls</legend>", "Time Increment",
                "dialog(\"Reactions\"", "Integrated Wall Reactions", "Reset Tabulation Location", "Force Min/Max Range", "Moment Min/Max Range", "Display Results for These Components",
                "dialog(\"Member Force Diagram for Frames/Piers/Spandrels/Links\"", "\"Inplane Shear\"", "\"Inplane Moment\"", "Show Values at Controlling Stations on Diagram", "<legend>Frame Contours</legend>", "<legend>Include</legend>",
                "dialog(\"Shell Forces/Stresses\"", "\"Resultant Forces\"", "\"Shell Stresses\"", "\"Shell Strains\"", "\"Visible Face\", \"Top Face\", \"Bottom Face\", \"Maximum\", \"Minimum\", \"Absolute Maximum\"", "\"Display on Undeformed Shape\", \"Display on Deformed Shape\", \"Display in Extruded Form\"",
                "Contour Averaging at Nodes", "\"None\", \"By Objects\", \"By Selected Groups\"", "dialog(\"Select Groups\"", "User Scale Factor", "\"0.0\", \"0.1\", \"0.2\"",
                "dialog(\"Energy/Virtual Work Diagram\"", "value=\"Not Applicable\"", "energyvirtualwork",
                "dialog(\"Story Response\"", "\"Max story displ\"", "\"Max story drifts\"", "\"Story shears\"", "\"Overturning moments\"", "\"Story stiffness\"", "\"Diaph CM displ\"", "\"Diaph drifts\"", "Indicates the type of story response to be displayed.",
                "dialog(\"Choose Tables for Display\"", "Load Patterns (Model Def.)", "Select Load Patterns...", "Show if Used in Model", "Show Unformatted", "Show Named Set...", "Table Format File...", "Current Table Format File:", "\"Set Table Formats File...\"",
                "\"Export Current Table\"", "\"Print All Tables as Text File\"", "\"Save All Table Formats to Table Formats File\"", "\"Apply Default Format to All Tables\"", "\"Remove Current Table\"", "\"Auto Width for All Columns\"", "\"Maximize Form Size (Toggle)\"", "\"Format Table...\"", "\"Filter Table...\"", "\"Sort Table...\"", "\"Print Hyperlinked Contents\"", "Add Tables...", "Record:",
                "Modify/Show Database Table Format - ", "Use up and down arrows to set field display order", "Reset Display Order to Default", "<legend>Filter Type</legend>", "<legend>Quick Filter</legend>", "<legend>Database Table Filters</legend>", "Clear All Filters", "Advanced Filter - SQL String", "Table Sorting - Sort by These Fields", "Save Table Format to File",
                "case \"tables\": if ((etnOn() || program === \"sap2000\") && P) return etrOpenTables();", "function etrChooseTables",
                "if (etrOn()) return etrShells(); if (program === \"sap2000\") return sapShellForm(); openShells(); }", "if (etrOn()) return etrForces();", "if (etrOn()) return etrReactions();", "if (etrOn()) return etrDeformed(" })
                Check(html.Contains(part), "viewer.html lost " + part);
            Check(ViewerCheck.Script.Contains("Display result forms as the program draws them: Deformed Shape, Reactions, Member Force Diagram"), "the field test lost the ETABS Display result forms step");
        });
        yield return ("extras: Display > Strip Forces of ETABS 23.2, its contour colours from magenta to blue, and contours not averaged at the joints (pictures of 2026-12-31)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "[\"Strip Forces...\", \"dlg:strips\", \"\", !etrStripTable()], 0, [\"Diaphragm Forces...\"", "dialog(\"Strip Forces\"", "[\"M3\", \"Moment\"], [\"P\", \"Axial Force\"], [\"V2\", \"Shear Force\"], [\"T\", \"Torsion\"]",
                "<legend>Show Forces for These Strip Layers</legend>", "Show Values on Diagram</label>", "uniform vec3 uBands[15]", "us(\"#7\")", "us(\"#9\")", "const bar = mm ? \"10\" : \"#3\";", "r.vals.ConcWidth || wide(at0)" })
                Check(html.Contains(part), "viewer.html lost " + part);
            string Taken(string from, string to) { var i = html.IndexOf(from, StringComparison.Ordinal); return html[i..html.IndexOf(to, i, StringComparison.Ordinal)]; }
            // Two elements of one floor and one of another meet at joint 2: 10 and 20 of the first, 60 of the second.
            var js = "const norm = s => String(s).toLowerCase().replace(/[^a-z0-9]/g, ''), etgShellCase = 'x', geoGen = 1, program = 'etabs', etrOn = () => true, pointXyz = new Map([['2', [0, 0, 0]]]), meshPts = new Map(), pointAt = new Map(), key = () => '';\n" +
                "const col = (f, ...n) => { for (const x of n) { const i = f.findIndex(y => norm(y) === norm(x)); if (i >= 0) return i; } return -1; }, caseCol = f => col(f, 'OutputCase'), stepCol = () => -1, stepNumCol = () => -1, caseKey = (t, r, c) => r[c], isShellTable = n => n === 'elementforcesareashells', envRows = t => t;\n" +
                "const P = {tables: {T: {name: 'Element Forces - Area Shells', fields: ['UniqueName', 'Element', 'Joint', 'OutputCase', 'M11'], rows: [['A', 'A-1', '2', 'Dead', '10'], ['A', 'A-2', '2', 'Dead', '20'], ['B', 'B-1', '2', 'Dead', '60'], ['B', 'B-1', '2', 'Live', '7']]}}}, tablesLike = test => Object.values(P.tables).filter(t => test(norm(t.name)));\n" +
                "const runName = (k, n) => String(n), envOf = () => ({part: 'Max'}), res = {mode: 'shell', case: 'Dead', comp: 'M11', etrS: {avg: 'None'}}, shellFields = [{name: 'M11', f: 'M11', t: 'T'}], assign = {a: {A: {grp: ['G']}, B: {grp: ['G']}}}; let etrShellGroups = ['All'];\n" +
                Taken("function rowsWhere(", "\n") + "\n" + Taken("function shellSplit() {", "// The corners of every shell element") + Taken("let shellPartsKept", "// Which object, pier, spandrel, joint or story a row") +
                "const say = d => { const s = shellSplit(), v = s && shellParts(s), dom = s && shellDomain(s); return s ? [['A-1', 'A'], ['A-2', 'A'], ['B-1', 'B']].map(([e, o]) => v.get(dom(e, o) + '\\u0001' + '2')).join() : 'all'; };\n" +
                "const out = [say()]; res.etrS.avg = 'By Objects'; out.push(say()); res.etrS.avg = 'By Selected Groups'; out.push(say()); etrShellGroups = []; out.push(say()); etrShellGroups = ['G']; out.push(say()); console.log(out.join(' | '));";
            if (SpectrumFormCurveTests.Node(js) is not { } said) return; // a PC without node; GitHub's runners have it
            Check(said.Trim() == "10,20,60 | 15,15,60 | all | 15,15,60 | 30,30,30", "the values at joint 2: each element's own, each floor's, every shell's, the group's: " + said);
        });
        yield return ("extras: a modal case's member forces and joint reactions stand mode by mode, by ETABS's StepNumber as by SAP2000's StepNum (0.4.0 to 0.5.0 mixed ETABS's modes, 2027-01-01)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            string Fn(string start) { var i = html.IndexOf("\n" + start, StringComparison.Ordinal); Check(i >= 0, start + " is gone"); return html[i..(html.IndexOf("\n}", i, StringComparison.Ordinal) + 2)]; }
            string Line(string start) { var i = html.IndexOf("\n" + start, StringComparison.Ordinal); Check(i >= 0, start + " is gone"); return html[i..html.IndexOf('\n', i + 1)]; }
            foreach (var (step, late) in new[] { ("StepNumber", false), ("StepNum", false), ("StepNumber", true) })
            {
                var js = $"const late = {(late ? "true" : "false")}, program = '{(step == "StepNum" ? "sap2000" : "etabs")}';" + "let forces, reacts, layerShown = null, caseSteps = new Set(); const later = {modes: new Set(), at: new Map()}, runName = (k, n) => String(n), jointNamer = (t, u) => r => String(r[u]);" + Line("const norm = ") + Line("function col(") + Line("function tablesLike(") + Fn("function caseKey(") + Fn("class CaseMap ") + Fn("function readLater(") + Fn("function readForces(") + Fn("function readReactions(") + "\n" +
                    $"const P = {{tables: {{F: {{name: 'Element Forces - Frames', fields: ['UniqueName', 'OutputCase', 'StepType', '{step}', 'Station', 'M3'], rows: [['1', 'Modal', 'Mode', '1', '0', '10'], ['1', 'Modal', 'Mode', '2', '0', '20'], ['1', 'Dead', '', '', '0', '5']]}},\n" +
                    $"  R: {{name: 'Joint Reactions', fields: ['UniqueName', 'OutputCase', 'StepType', '{step}', 'FZ'], rows: [['7', 'Modal', 'Mode', '1', '3'], ['7', 'Modal', 'Mode', '2', '4'], ['7', 'Dead', '', '', '9']]}}}}}};\n" +
                    // The same of a table whose rows stand on the disk: nothing is read before a load case is looked at, and then that one alone (2027-01-02).
                    "const all = P.tables.F.rows, read = []; if (late) P.tables.F.rows = Object.assign([...all], {kinds: all, of: w => { read.push(w.join()); return w.map(i => all[i]); }});\n" +
                    "readForces(); if (late) { const k = [...forces.keys()], none = read.length; forces.get(k[1]); if (k.length !== 3 || none || read.join(' ') !== '1') console.log('read too early: ' + k.length + ' ' + none + ' ' + read.join(' ')); }\n" +
                    "readReactions(); console.log([...[...forces].map(([c, m]) => c + '=' + m.get('1').map(x => x.M3)), ...[...reacts].map(([c, m]) => c + '=' + m.get('7')[2])].join('; '));";
                if (SapTableFormatTests.Node(js) is not { Length: > 0 } said) return; // a PC without node; GitHub's runners have it
                Check(said == "Modal · Mode 1=10; Modal · Mode 2=20; Dead=5; Modal · Mode 1=3; Modal · Mode 2=4; Dead=9", step + ": " + said);
            }
        });
        yield return ("extras: a SAP2000 design finds its members in the Engine, where their names have a level after them, and the form's OK closes it (S1 on the PC, 2027-01-01)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            var at = html.IndexOf("const byName = (list, only)", StringComparison.Ordinal);
            var line = html[at..html.IndexOf('\n', at)].TrimEnd('\r');
            if (SapTableFormatTests.Node("let program = 'sap2000';" + line + "const l = [{name: '213@Z2'}, {name: '7'}, {name: '9@Z1', other: 'link'}, {name: '9@Z2'}], of = (n, f) => (byName(l, f).get(n) || {}).name;"
                + "const sap = [of('213'), of('213@Z2'), of('7'), of('9', o => !o.other), of('99')].join(); program = 'etabs'; console.log(sap + ' | ' + [of('213'), of('213@Z2')].join());") is { Length: > 0 } said) // a PC without node has nothing to run it with
                Check(said.Trim() == "213@Z2,213@Z2,7,9@Z2, | ,213@Z2", said);
            var form = html[html.IndexOf("function sapDesignForm(key)", StringComparison.Ordinal)..html.IndexOf("function buildDesignInput(", StringComparison.Ordinal)];
            Check(form.Contains("selChanged(); } }], [\"Cancel\"]]", StringComparison.Ordinal), "the design form stays open after OK");
        });
        yield return ("extras: a SAP2000 column's steel has (O/S) after it when its design has an error, and is red only when the steel is too much (S1R, pictures 30 and 31, 2027-01-01)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            string Fn(string start) { var i = html.IndexOf("\n" + start, StringComparison.Ordinal); Check(i >= 0, start + " is gone"); return html[i..(html.IndexOf("\n}", i, StringComparison.Ordinal) + 2)]; }
            string Line(string start) { var i = html.IndexOf("\n" + start, StringComparison.Ordinal); Check(i >= 0, start + " is gone"); return html[i..html.IndexOf('\n', i + 1)]; }
            var js = "const unit = 'm', res = {}, len = () => 2, sub = (a, b) => a, add = a => a, mul = a => a, sapSectionArea = () => 1.1309734;" + Line("const norm = ") + Line("const sapErr = ") + Line("const sapEuler = ") + Fn("function sapConcreteLabels(") + "\n" +
                "const most = 'The required column flexural reinforcing exceeds maximum limit.', euler = 'Column factored axial load exceeds 0.75*Euler Force (ACI 6.6.4.5.2).', none = 'No Messages';\n" +
                "const of = (id, rows) => { const labels = [], it = {objs: [{a: 0, b: 1}], rows: rows.map(([v, e]) => ({fields: ['DesignType', 'PMMArea', 'ErrMsg'], raw: ['Column', v, e], vals: {PMMArea: v}}))}; const c = sapConcreteLabels(it, {id: 'sap:' + id, a: ['PMMArea'], pct: id === 'pct'}, labels, {txt: [], sel: []}, !!sapErr(it)); return labels.map(l => l.text) + ' ' + c; };\n" +
                "const m33 = [[0.077472, most], [0.22723, most], [0.011, none]], m34 = [[0.22723, most], [0.028517, euler]], m35 = [[0.028517, euler], [0.067633, euler]], fine = [[0.01131, none]];\n" +
                "console.log(['long', 'pct'].map(id => [m33, m34, m35, fine].map(m => of(id, m)).join('; ')).join(' | '));";
            if (SapTableFormatTests.Node(js) is not { Length: > 0 } said) return; // a PC without node; GitHub's runners have it
            Check(said == "0.2272 (O/S) 2; 0.2272 (O/S) 2; 0.0676 (O/S) 0.95; 0.0113 0.95 | 20.09% (O/S) 2; 20.09% (O/S) 2; 5.98% (O/S) 0.95; 1% 0.95", said);
        });
        yield return ("extras: the time-dependent curves of a concrete are ETABS 23.2's own numbers; steam curing, age, humidity and lightweight too (pictures F2, gap 85)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            string Fn(string start) { var i = html.IndexOf("\n" + start, StringComparison.Ordinal); Check(i >= 0, start + " is gone"); return html[i..(html.IndexOf("\n}", i, StringComparison.Ordinal) + 2)]; }
            string Line(string start) { var i = html.IndexOf("\n" + start, StringComparison.Ordinal); Check(i >= 0, start + " is gone"); return html[i..html.IndexOf('\n', i + 1)]; }
            var js = Line("const matTimeItems = ") + Fn("function matTimeCurve(") + "\n" +
                "const ceb = {CementCoeff: '0.25', RelHumid: '50', BetaSC: '5', ShrinkStart: '0'}, aci = {A: '2.3', Beta: '0.92', RelHumid: '50', ShrinkStart: '0', CuringType: 'Moist', SlumpIn: 2.7, FineAgg: '50', AirContent: '6', CementCont: '700'};\n" +
                "const top = (c, i, v, age, h, to) => { const p = matTimeCurve(c, matTimeItems[i], v, 27.57903, 24855.57806, h || 300, age || 7, 0, to || 10000); return p ? p.length + ':' + p[p.length - 1][1].toPrecision(6) : 'none'; };\n" +
                "console.log([0, 1, 2, 3].map(i => top('CEB-FIP 90', i, ceb)).join(' ') + ' | ' + [0, 1, 2, 3].map(i => top('ACI 209R-92', i, aci)).join(' ') + ' | ' + top('ACI 209R-92', 2, {...aci, CuringType: 'Steam'}) + ' ' + top('ACI 209R-92', 2, aci, 28) + ' ' + top('Eurocode 2-2023', 0, aci) + ' ' + ['40', '80'].flatMap(h => [2, 3].map(i => top('ACI 209R-92', i, {...aci, RelHumid: h}))).join(' ') + ' | ' + top('ACI 209R-92', 3, aci, 7, 1) + ' ' + top('ACI 209R-92', 3, aci, 7, 300, 35)" +
                " + ' | ' + [['Eurocode 2-2004', {RelHumid: '50', ShrinkStart: '0', CementType: 'Class R', LtwtGrade: ''}], ['CEB-FIP 2010', {RelHumid: '50', ShrinkStart: '0', CementType: '42.5N'}], ...['AS 3600-2018', 'AS 3600-2009'].map(c => [c, {CompFactA: '2.3', CompFactB: '0.92', CreepCoeff: '4.2', Environment: 'Temperate Inland', DryShrink: '0.0008'}]), ['GL2000', {RelHumid: '50', ShrinkStart: '0', CementType: 'Type II'}], ['NZS 3101-2006', {DeltaF: '10', CementType: '42.5N', RelHumid: '50', CreepCoeff: '4.2', AggTypeFact: '1', DryShrink: '0.0008'}]].map(([c, v]) => [0, 1, 2, 3].map(i => top(c, i, v)).join(' ')).join(' | ') + ' | ' + ['40', '60', '70', '80', '30'].map(h => top('NZS 3101-2006', 2, {DeltaF: '10', CementType: '42.5N', RelHumid: h, CreepCoeff: '4.2', AggTypeFact: '1', DryShrink: '0.0008'})).join(' '));";
            if (SapTableFormatTests.Node(js) is not { Length: > 0 } said) return; // a PC without node; GitHub's runners have it
            var parts = said.Split(" | ");
            void Near(string got, params double[] want)
            {
                var v = got.Split(' ').Where(x => x != "none").Select(x => double.Parse(x[(x.IndexOf(':') + 1)..], System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                Check(v.Length == want.Length && v.Zip(want).All(z => Math.Abs(z.First - z.Second) < 2e-4 * z.Second + 5e-7), "got " + got + ", ETABS has " + string.Join(" ", want));
            }
            // ETABS's own "Max:" lines for 4000Psi at 10000 days.
            Near(parts[0], 45.08, 27979.38, 3.06413, 0.000511); Near(parts[1], 29.97, 25910.49, 1.475267, 0.000409); Near(parts[3], 0.000829, 0.000205);
            double[][] six = [[43, 26308.9, 2.737824, 0.000548], [45.08, 27979.38, 3.083717, 0.000569], [29.97, 25910.49, 3.950068, 0.000451], [29.97, 25910.49, 3.950068, 0.000421], [51.61, 29414.8, 3.582744, 0.000511], [47.62, 27979.38, 4.476743, 0.000598]];
            for (var k = 0; k < six.Length; k++) Near(parts[4 + k], six[k]); // the other six codes (P6, 2027-01-01)
            Near(parts[10], 4.87175, 4.015902, 3.291723, 2.567544); // NZS 3101 at 40, 60, 70 and 80% humidity; none at 30%
            // ACI 209R-92 steam cured, loaded at 28 days, and at 40 and 80% humidity: ETABS's own (gap 85, 2027-01-02). Eurocode 2-2023 has no creep coefficient of its own here.
            Near(parts[2], 1.388385, 1.2445, 1.577826, 0.00046, 1.158124, 0.000269); Check(parts[2].Contains(" none "), said);
        });
        yield return ("extras: the bent members of a deformed shape stay when another window shows a plain view (2027-01-02)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            string Fn(string start) { var i = html.IndexOf("\n" + start, StringComparison.Ordinal); Check(i >= 0, start + " is gone"); return html[i..(html.IndexOf("\n}", i, StringComparison.Ordinal) + 2)]; }
            var drop = html.IndexOf("\nfunction dropShows(", StringComparison.Ordinal);
            var js = "let window1 = 'deformed', showKey = '', colourDirty = false, pointsDirty = false, ptsTex = null, contour, baseColour, legend, dview, loadMap, jointLoads, gl = {deleteTexture() {}}, glLost = false; const gone = [], shows = new Map(), bent = {buf: null, on: false, lines: null}, showKeyOf = () => window1, pointTexture = () => ({}), uploadPoints = () => {}, dropBuf = b => gone.push(b.of), buildColours = () => { bent.on = window1 === 'deformed'; bent.buf = bent.on ? {of: window1} : null; };" +
                html[drop..html.IndexOf('\n', drop + 1)] + Fn("function useShow(") + "\nconst said = []; for (const w of ['deformed', 'plain', 'deformed', 'plain', 'deformed']) { window1 = w; useShow(new Set()); said.push(bent.on ? bent.buf.of : 'straight'); } dropShows(); console.log(said.join(' ') + ' ' + gone.length);";
            if (SapTableFormatTests.Node(js) is not { Length: > 0 } said) return; // a PC without node; GitHub's runners have it
            Check(said == "deformed straight deformed straight deformed 0", said);
        });
        yield return ("extras: a lightweight concrete's creep and shrinkage go by its code's own factors (2027-01-01)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            string Fn(string start) { var i = html.IndexOf("\n" + start, StringComparison.Ordinal); Check(i >= 0, start + " is gone"); return html[i..(html.IndexOf("\n}", i, StringComparison.Ordinal) + 2)]; }
            var at = html.IndexOf("\nconst matTimeItems = ", StringComparison.Ordinal);
            var js = html[at..html.IndexOf('\n', at + 1)] + Fn("function matTimeCurve(") + "\n" +
                "const v = {RelHumid: '50', ShrinkStart: '0', CementType: 'Class R', LtwtGrade: ''}, end = (i, o, c) => matTimeCurve(c || 'Eurocode 2-2004', matTimeItems[i], {...v, ...o}, 27.57903, 24855.57806, 300, 7, 0, 10000).at(-1)[1];\n" +
                "const r = [2, 3].flatMap(i => [{LtwtGrade: 'LC 16/18 and lower', LtwtDensity: '1760'}, {LtwtGrade: 'LC 20/22 and higher', LtwtDensity: '1760'}].map(o => (end(i, o) / end(i, {})).toFixed(3)));\n" +
                "for (const g of ['LC8 to LC16', 'LC20 to LC80']) r.push((end(2, {CementType: '42.5N', LtwtGrade: g, LtwtDensity: '2200'}, 'CEB-FIP 2010') / end(2, {CementType: '42.5N'}, 'CEB-FIP 2010')).toFixed(3));\n" +
                "console.log(r.join(' '));";
            if (SapTableFormatTests.Node(js) is not { Length: > 0 } said) return; // a PC without node; GitHub's runners have it
            // 11.3.3 (2) raises the drying part only; ETABS 23.2 puts 1.5 and 1.2 on the whole (0.000822 and 0.000657, gap 85, 2027-01-02).
            Check(said == "0.832 0.640 1.500 1.200 1.300 1.000", said);
        });
        yield return ("extras: an arc of SAP2000's general reference line has as many steps as SAP2000 draws (four arcs of 26.3, read 2027-01-01)", () =>
        {
            int Steps(double degrees, double radius, double length, bool highway = false) => CsiProMax.ProgramFiles.SdbEdits.ArcSteps(degrees * Math.PI / 180, radius, length, 5, highway);
            var got = $"{Steps(Math.Atan2(10, 30) * 180 / Math.PI, 41, 3)} {Steps((Math.Atan2(2, 30) + Math.Atan2(1, 30)) * 180 / Math.PI, 41, 3)} {Steps(90, 4, 3)} {Steps(Math.Atan2(10, 30) * 180 / Math.PI, 34.19, 3, highway: true)}";
            Check(got == "39 42 18 4", "steps: " + got);
            // The Highway Curve in plan: SAP2000's own points, which start at the point before the corner (learn-curve-highway).
            var curve = CsiProMax.ProgramFiles.SdbEdits.HighwayPoints((0, 0, 0), 1, 0, 1, 34.18797527987973, Math.Atan2(10, 30), 4).ToList();
            (double X, double Y, double S)[] own = [(0, 0, 0), (2.747035444613823, 0.11054213118581657, 2.75), (5.476306564197884, 0.44145367908966193, 5.5), (8.170163910741717, 0.9905947294615771, 8.25), (10.811187047395247, 1.754414137693992, 11)];
            Check(curve.Count == 5 && curve.Zip(own).All(p => Math.Abs(p.First.X - p.Second.X) + Math.Abs(p.First.Y - p.Second.Y) + Math.Abs(p.First.S - p.Second.S) < 1e-9), "the Highway Curve: " + string.Join("; ", curve));
        });
        yield return ("extras: Merge Shells puts together the floors that touch, story by story and section by section (picture F6, 2027-01-01)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            string Fn(string start) { var i = html.IndexOf("\n" + start, StringComparison.Ordinal); Check(i >= 0, start + " is gone"); return html[i..(html.IndexOf("\n}", i, StringComparison.Ordinal) + 2)]; }
            var at = html.IndexOf("\nconst eteStoryOf = ", StringComparison.Ordinal);
            var js = "const tol = () => 1e-6;" + html[at..html.IndexOf('\n', at + 1)] + Fn("function eteAddEdgePoints(") + Fn("function eteUnion(") + Fn("function eteMergedAreas(") + "\n" +
                "const sq = (n, x, y, s) => ({name: n, section: s || 'S1', pts: [[x, y, 0], [x + 6, y, 0], [x + 6, y + 6, 0], [x, y + 6, 0]]});\n" +
                "const r = eteMergedAreas([sq('F1@L1', 0, 0), sq('F2@L1', 6, 0), sq('F3@L1', 0, 6), sq('F4@L1', 30, 0), sq('F5@L1', 12, 0, 'S2'), sq('F1@L2', 0, 0), sq('F2@L2', 6, 0)]);\n" +
                "console.log(r.map(([l, o]) => l.map(x => x.name).sort().join('+') + ':' + o.length).join(' '));";
            if (SapTableFormatTests.Node(js) is not { Length: > 0 } said) return;
            // ETABS keeps the corners on a straight side: two slabs of four corners gave one of six (MERGE1, saved by ETABS 23.2, 2027-01-02).
            Check(said == "F1@L1+F2@L1+F3@L1:8 F1@L2+F2@L2:6", "merged: " + said);
        });
        yield return ("extras: Export to XML File writes a section as the program's own property libraries have it, and our import reads the same size back (2027-01-01)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            string Fn(string start) { var i = html.IndexOf("\n" + start, StringComparison.Ordinal); Check(i >= 0, start + " is gone"); return html[i..(html.IndexOf("\n}", i, StringComparison.Ordinal) + 2)]; }
            string To(string start, string end) { var i = html.IndexOf("\n" + start, StringComparison.Ordinal); Check(i >= 0, start + " is gone"); return html[i..(html.IndexOf(end, i + 1, StringComparison.Ordinal) + end.Length)]; }
            var js = "const progLabel = p => p, program = 'etabs';" + To("const etLibShapes = ", "];\n") + To("const etLibFields = ", "};\n") + To("const etLibKind = ", "\n") + Fn("function etLibNot(") + Fn("function etLibText(") + Fn("function etLibSection(") + "\n" +
                "const all = [['Steel I/Wide Flange', {D: 500, B: 300, TF: 25, TW: 12.5}], ['Steel Double Angle', {D: 100, B: 75, TF: 10, TW: 10, DIS: 8}], ['Steel Pipe', {D: 219.1, TW: 8}], ['Concrete Rectangular', {D: 600, B: 400}]].map(([shape, dims], i) => ({name: 'S' + i, shape, dims, material: 'M'}));\n" +
                "const out = all.map(s => { const t = etLibText(s, 1 / 25.4, null, all), f = {}; t.replace(/<(\\w+)>([^<\\n]*)<\\/\\1>/g, (_, k, v) => (f[k] = v, '')); const b = etLibSection({label: f.LABEL, kind: etLibKind(s), shape: s.shape, f, list: []}, 25.4, 'M'); return Object.keys(s.dims).every(k => Math.abs(b.dims[k] - s.dims[k]) < 1e-3 * s.dims[k]) ? 'same' : t + JSON.stringify(b); });\n" +
                "const two = {name: 'U', shape: 'Steel I/Wide Flange', dims: {D: 500, B: 300, TF: 25, TW: 12, BBOTTOM: 400, TFBOTTOM: 25}}, lib = {...all[0], library: {source: 'AISC14'}}, odd = {name: 'X', shape: 'Concrete Cross', dims: {}};\n" +
                "console.log(out.join(' ') + ' | ' + [all[0], two, lib, odd].map(s => etLibNot(s, all) ? 'no' : 'yes').join(' '));";
            if (SapTableFormatTests.Node(js) is not { Length: > 0 } said) return;
            Check(said == "same same same same | yes no no no", said);
        });
        yield return ("extras: the damping forms of the time history cases stand as ETABS 23.2's (pictures F10, 2027-01-01): a period and a frequency turn over, and Recalculate Coefficients works", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "Specify as Period Ratio, T/T_mode, for This Mode\", show: \"ProBy=Period\"", "if (k === \"recalc\")", "for (const t of [\"ProTimeVal1\", \"ProTimeVal2\"]) if (+s[t] > 0) s[t] = String(", "s.MaxFreq = \"100\"", "act: \"recalc\", tall: 2, on: \"ProBy!=Direct\", show: \"_UseRatio!=Yes\"", "fill: [\"ProBy=Period\", \"_UseRatio!=Yes\"]", "if (it.items && !it.cols)" })
                Check(html.Contains(part, StringComparison.Ordinal), "viewer.html lost " + part);
            string Fn(string start) { var i = html.IndexOf("\n" + start, StringComparison.Ordinal); Check(i >= 0, start + " is gone"); return html[i..(html.IndexOf("\n}", i, StringComparison.Ordinal) + 2)]; }
            // 5% at 1 and at 10 cycles/sec: 2 x 0.05 x w1 w2 / (w1 + w2) x 2 and 2 x 0.05 x 2 / (w1 + w2).
            if (SapTableFormatTests.Node(Fn("function sapRayleigh(") + "\nconsole.log(sapRayleigh(1, 0.05, 10, 0.05).map(x => x.toFixed(6)).join(' '));") is not { Length: > 0 } said) return;
            Check(said == "0.571199 0.001447", "the coefficients: " + said);
        });
        yield return ("extras: a slab strip's design diagram stands on the strip in 3-D, top bars up and bottom bars down, with no line where no bars are wanted; a force's line runs along the whole strip (L13 and L12b, 2026-12-31)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            var i = html.IndexOf("function etgDrawStrips(", StringComparison.Ordinal);
            // A strip of 10 with a station at each end of three stretches: bars at the top of the first, at the bottom of the second, none in the third.
            var js = "const sub = (a, b) => a.map((x, i) => x - b[i]), add = (a, b) => a.map((x, i) => x + b[i]), mul = (a, k) => a.map(x => x * k), ptShown = () => true; let dview, path, lines;\n" +
                "const g = {beginPath() { path = []; }, moveTo(x, y) { path.push('M' + x + ',' + +y.toFixed(3)); }, lineTo(x, y) { path.push('L' + x + ',' + +y.toFixed(3)); }, closePath() {}, fill() {}, stroke() { lines.push(path.join('')); }};\n" +
                html[i..html.IndexOf("// The controlling stations", i, StringComparison.Ordinal)] +
                "const say = s => { lines = []; dview = {S: {}, hi: 2, strips: [{at: [[0, 0, 0], [2, 0, 0], [6, 0, 0], [10, 0, 0]], ...s}]}; etgDrawStrips({mode: '3d'}, g, q => [q[0], q[2], 0, 1]); return lines.join(' '); };\n" +
                "console.log(say({t: [2, 0, 0, 0], b: [0, 0, 0, 0]}) + ' | ' + say({t: [0, 0, 0, 0], b: [0, 2, 0, 0]}) + ' | ' + say({v: [0, 0, 0, 0]}));";
            if (SpectrumFormCurveTests.Node(js) is not { } said) return; // a PC without node; GitHub's runners have it
            Check(said.Trim() == "M0,0.65L2,0L2,0 M0,0L2,0M6,0M10,0 | M0,0L2,-0.65L2,0 M2,-0.65L6,0L6,0 M0,0L2,0L6,0M10,0 | M0,0L2,0L6,0L10,0", "the lines of a top bar, a bottom bar and a force: " + said);
        });
        yield return ("extras: a composite beam's Vibration tab under IS 11384 has ETABS's rows and values, Walking and Sensitive Equipment, and no Walking Speed under any code (E7-IS-vibration, 2026-12-31)", () =>
        {
            var root = SourceText.Root(); var html = File.ReadAllText(Path.Combine(root, "src", "CsiProMax.Viewer", "viewer.html"));
            string Fields(string code) => File.ReadLines(Path.Combine(root, "src", "CsiProMax.Core", "Seeds", "overwrites-etabs.txt")).First(l => l.StartsWith("Composite Beam Design Overwrites - " + code, StringComparison.Ordinal)).Split(" :: ")[1];
            var i = html.IndexOf("function etgOverComposite(", StringComparison.Ordinal);
            var js = "const etgPD = 'Program Determined', etDU = () => ({}), hmU = () => ({f: 'lb', l: 'ft'}), sapConv = v => v / 0.04788026, etgOverBase = '', etgOverDesc = {};\n" +
                html[i..html.IndexOf("// The grid of one tab.", i, StringComparison.Ordinal)] +
                "const make = (k, label, m) => ({k, label, v: (m || {}).start === undefined ? etgPD : m.start, choices: [], ...m}), f = {IS: " + System.Text.Json.JsonSerializer.Serialize(Fields("IS 11384")) + ", CSA: " + System.Text.Json.JsonSerializer.Serialize(Fields("CSA S16-19")) + "};\n" +
                "const say = (code, c) => { const l = etgOverComposite('Composite Beam Design Overwrites - ' + (code === 'IS' ? 'IS 11384_2022' : 'CSA S16-19'), {fields: f[code].split('|').map(x => x.split('='))}, make, [], []), g = k => (l.find(x => x.k === k) || {}).v; g('VibCriterion'); l.find(x => x.k === 'VibCriterion').v = c;\n" +
                "  return l.filter(x => x.tab === 6 && (!x.show || x.show(g))).map(x => x.k + '=' + (x.ownOf && x.ownOf(g) || x.v)).join(';'); };\n" +
                "console.log([say('IS', 'Walking'), say('IS', 'Sensitive Equipment'), say('IS', 'Running').includes('OccCategory=Program Determined;DampingRatio=Program Determined'), say('CSA', 'Sensitive Equipment').includes('TypeOfWalking')].join('\\n'));";
            if (SpectrumFormCurveTests.Node(js) is not { } said) return; // a PC without node; GitHub's runners have it
            const string pd = "Program Determined", rest = "AddDLLoad=4;AddLLLoad=11;ColateralLoad=0;FloorLengthCond=" + pd + ";FloorLength=0;FloorWidthCond=" + pd + ";FloorWidth=0;CompSteelGirder=Yes;FreeEdgeCond=" + pd + ";FreeEdge=Yes";
            var lines = said.Trim().Split('\n').Select(l => l.Trim()).ToArray();
            Check(lines[0] == "VibCriterion=Walking;OccCategory=Paper Office;DampingRatio=0.025;BayFreq=0;DrivingForce=65;BjCond=" + pd + ";Bj=0;BgCond=" + pd + ";Bg=0;WalkAccelLimit=0.005;" + rest, "Walking: " + lines[0]);
            Check(lines[1] == "VibCriterion=Sensitive Equipment;EqOrUseCAtegory=Computer System;VibVelocityLimit=8000;DampingRatio=0.03;BayFreq=0;fStep=1.25;f_L=6;f_U=8;YFactor=0.1;ModeShapeFactor=1;" + rest, "Sensitive Equipment: " + lines[1]);
            Check(lines[2] == "true" && lines[3] == "false", "what no picture shows, and Walking Speed: " + said);
        });
        yield return ("extras: Display Design Info as the programs (Design Output and Design Input lists by their names), the Detailing menu's schedules and the Units button (Ahmed 2026-11-26)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "function designOutputName(fam, s)", "\"P-M Ratio Colors & Values\"", "\"P-M Colors/No Values\"", "\"Column P-M-M Interaction Ratios\"", "\"Rebar Percentage\"", "<legend>Choose Display Type</legend>",
                "Design Output</label>", "Design Input</label>", "function buildDesignInput(fam, field)", "\"Design Sections\"", "\"Live Load Red. Factors\"",
                "data-menu=\"Detailing\"", "function detailingItems()", "\"Beam Schedule...\"", "\"Column Schedule...\"", "function openSchedule(what)", "dialogs.deformed(ms, \"Mode Shape\")", "<button id=\"units\"", "$(\"units\").onclick", "dialog(\"Consistent Units\"" })
                Check(html.Contains(part), "viewer.html lost " + part);
            Check(html.Contains("det.hidden = program === \"sap2000\""), "SAP2000 has no Detailing menu");
        });
        yield return ("extras: the material forms are ETABS 23.2's as pictured on Ahmed's PC: Add New Material Property with its 13 regions, Material Property Data with a type that can be changed and orthotropic data, Design Data with the grade, Nonlinear Material Data with hysteresis parameters and acceptance strains, Additional Material Damping with Make Other Damping Similar, Time Dependent Properties for Concrete (Ahmed 2026-11-27 07:34, 19:48)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "dialog(\"Add New Material Property\"", "<span>Region</span><select id=\"anR\">", "<span>Standard</span><select id=\"anS\">", "<span>Grade</span><select id=\"anG\">", "[\"Add New Material...\", () => hmMaterialNew(again)]",
                "<select id=\"mT\" class=\"w2\">", "<button id=\"mCol\">Change...</button>", "function hmColor(now, done)", ".dlg .ex{display:grid;grid-template-columns:1fr 150px 64px", "<legend>Material Name and Type</legend>", "<legend>Design Properties for ${esc(label)} Materials</legend>",
                "<legend>Miscellaneous Parameters</legend>", "<legend>Stress Strain Curve Definition Options</legend>", "<legend>Parametric Strain Data</legend>", "<legend>Acceptance Criteria Strains</legend>", "Ignore Tension Acceptance Criteria",
                "<button id=\"nPlot\">Show Stress-Strain Plot...</button>", "<button id=\"nConv\">Convert to User Defined</button>", "Modify/Show Hysteresis Parameters...", "<legend>Creep Analysis Type</legend>", "<legend>Time Dependence Considered For</legend>", "Current Time Dependent Type",
                "dialog(\"Additional Material Damping\"", "Make Other Damping Similar...", "<legend>Viscous Proportional Damping</legend>", "<span>Grade</span><input id=\"dGr\"", "Effective Tensile Strength, Fue", "Modify/Show Mechanical Property Data...",
                "\"Australia\", \"Canada\", \"China\", \"Europe\", \"India\", \"Italy\", \"Korea\", \"New Zealand\", \"Russia\", \"Spain\", \"United States\", \"User\", \"Vietnam\"" })
                Check(html.Contains(part), "viewer.html lost " + part);
            // ETABS has no Material Grade box in Material Property Data: the grade comes from Add New Material Property.
            Check(!html.Contains("<span>Material Grade</span>"), "Material Property Data shows a Material Grade box ETABS does not have");
        });
        yield return ("extras: Section Designer draws ETABS 23.2's Arc, Defined Section and reference point, line and circle with the words its E9 save wrote", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "\"ARC\": {k: \"Arc\", steel: 1, rot: \"ROTN\"", "\"REF POINT\": {k: \"ReferencePoint\"", "\"REF LINE\": {k: \"ReferenceLine\"", "\"REF CIRCLE\": {k: \"ReferenceCircle\"",
                "[\"Arc\", \"ARC\"]", "dialog(\"Defined Steel Section\"", "<legend>Select Defined Steel Section To Draw</legend>", "setMode(\"refline\"", "setMode(\"x:REF CIRCLE\"" })
                Check(html.Contains(part), "Section Designer lacks " + part);
            Check(!html.Contains("notYet(\"Reference \" + n)") && !html.Contains("notYet(\"reference lines\")"), "the reference shapes are still not-yet items");
        });
        yield return ("extras: File > Import > .DXF File of Architectural Grids opens ETABS 23.2's DXF Import - Architectural Grid (E9) and adds the picked layers' X and Y lines as grid lines", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "dialog(\"DXF Import - Architectural Grid\"", "<legend>Select Layers for Grids</legend>", "<fieldset disabled><legend>Select Blocks</legend>", "<span>Global Up Direction</span>", "<span>Ignore Lines Shorter Than</span>",
                "case \"dxfGrids\": { const f = await etiOpen(\"Import DXF File\", dxf); if (f) etDxfGrids(f.path); return; }", "etDxfGrids(f.path, q(d, \"#sgL\").value)" })
                Check(html.Contains(part), "the DXF grid import lacks " + part);
        });
        yield return ("extras: Design > Concrete Slab Design > View/Revise Punching Check Overwrites opens ETABS 23.2 Ultimate's Punching Shear Design Overwrites (2026-12-14) and refuses by name what no save shows yet", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "[\"Concrete Slab Design\", slab]", "dialog(\"Punching Shear Design Overwrites\"", "<legend>Punching Shear Design Overwrite Options</legend>",
                "[\"Auto\", \"Interior\", \"Edge 1\", \"Edge 2\", \"Edge 3\", \"Edge 4\", \"Corner 1\", \"Corner 2\", \"Corner 3\", \"Corner 4\"]", "[\"Auto\", \"Specified Perimeter\", \"Specified Support/Load Size\"]",
                "[\"No\", \"Rebar Ties\", \"Stud Rails\"]", "Reinforcement Spacing", "hmRun(\"set_punching_overwrite\", {point: p.point, story: p.story", "case \"resetPunching\":" })
                Check(html.Contains(part), "the punching overwrites form lacks " + part);
        });
        yield return ("extras: Options > Database > Hide GUIDs for Table Displays is ETABS 23.2 Ultimate's tick (2026-12-14): ticked, the table displays leave out their GUID columns", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "[\"Hide GUIDs for Table Displays...\", \"eto:guids\"]", "if (a === \"eto:guids\") return !!etoLocal.hideGuids;", "case \"guids\": etoLocal.hideGuids = !etoLocal.hideGuids;",
                "/^GUID$/i.test(String(field))", "cols = f.order.filter(i => f.visible[i] && !etoGuidHidden(t.fields[i]))" })
                Check(html.Contains(part), "Hide GUIDs lacks " + part);
        });
        yield return ("extras: Draw > Import User Mesh as Shell Object opens ETABS 23.2 Ultimate's form (Location, Scaling, Rotation Z/Y/X, Slab Property) and imports the DXF's faces with user_mesh import", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "[\"Import User Mesh as Shell Object...\", \"m:umesh\"]", "dialog(\"Import User Mesh as Shell Object\"", "<legend>Location</legend>", "<legend>Scaling</legend>", "<legend>Rotation</legend>", "<legend>Slab Property</legend>",
                "${num(\"umRz\", 0, \"deg\")}${num(\"umRy\", 0, \"deg\")}${num(\"umRx\", 0, \"deg\")}", "hmRun(\"user_mesh\", {action: \"import\", faces: placed(), section: q(x, \"#umS\").value})", "function etDxfFaces(text)" })
                Check(html.Contains(part), "Import User Mesh lacks " + part);
        });
        yield return ("extras: File > Import > .DXF File of Floor Plan and of 3D Model open ETABS 23.2 Ultimate's forms (FP1, 3D1) and import with add_dxf_model", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "case \"dxfFloor\": case \"dxf3d\": { const f = await etiOpen(\"Import DXF File\", dxf); if (f) etDxfModel(f.path, kind); return; }", "dialog(plan ? \"DXF Import - Floor Plan\" : \"DXF Import - 3D Model\"",
                "<legend>Select Layers for Plan Items</legend>", "<legend>Plan Location</legend>", "<legend>Select Layers to Import</legend>", "<legend>Default Properties</legend>", "${row(\"Tendon Layouts\", \"dmT\")}",
                "prop(\"Wall Properties\", \"dmPW\", walls)", "hmRun(\"add_dxf_model\", args)",
                // W32 (ETABS 23.2, 2026-12-23): the lists open at A-LatBm and A-LatCol though the model has A-CompBm and A-GravCol, and the limit stays in mm for a drawing in m.
                ".filter(n => !/^A-(CompBm|GravBm|GravCol)$/.test(n))", "* (uLen[lu] || 1) / uLen.mm;",
                // CSI's help for the form: 3D faces and polylines are floors. Tendon Layouts open Tendon Data.
                "else if (v === \"3DFACE\") face = {layer: \"0\"};", "else if (v === \"POLYLINE\") poly = ", "async function etDxfTendons(plans, story)" })
                Check(html.Contains(part), "the DXF model import lacks " + part);
        });
        yield return ("extras: ETABS's menus have no Engine Extras; Draw and Edit carry ETABS 23.2 Ultimate's tendon, slab rebar, slab panel, support line, design strip and strain gauge items as pictured (draw-menu-ultimate.jpg, edit-links-reverse.jpg, Ahmed's PC 2026-12-14), and the Engine's own items are in Engine Commands (Ctrl+Alt+E; Ahmed 2026-12-15)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            string Fn(string head) { var at = html.IndexOf(head, StringComparison.Ordinal); Check(at > 0, "no " + head); return html[at..html.IndexOf("\n}\n", at, StringComparison.Ordinal)]; }
            foreach (var head in new[] { "function etfFileMenu()", "function hmDefineMenu()", "function etnDrawMenu()", "function eteEditMenu()", "function etnAnalyzeMenu(", "function etqDetailingMenu()", "function etoOptionsMenu(", "function etgToolsMenu(", "function modelerMenus(" })
            {
                var body = head == "function hmDefineMenu()" ? Fn(head)[Fn(head).LastIndexOf("return [[\"Material Properties...\"", StringComparison.Ordinal)..] : head == "function modelerMenus(" ? Fn(head)[Fn(head).IndexOf("if (etnOn()) { const seen", StringComparison.Ordinal)..] : Fn(head);
                Check(!body.Contains("\"Engine Extras\"", StringComparison.Ordinal), head + " still shows an Engine Extras submenu");
            }
            foreach (var (menu, item) in new[] { ("File", "\"SAP2000 .s2k Text File...\", \"m:s2k\""), ("Define", "\"Work Planes...\", \"m:workPlanes\""), ("Draw", "\"Draw Circular Floors (centre, then edge)\", \"d:circ\""), ("Analyze", "\"Run Analysis and Design...\", \"eng:runDesign\"") })
                Check(html.Contains("etnStash(\"" + menu + "\", [", StringComparison.Ordinal) && html.Contains(item, StringComparison.Ordinal), menu + "'s Engine item " + item + " is not kept in Engine Commands");
            foreach (var menu in new[] { "Design", "Detailing", "Options", "Tools" })
                Check(html.Contains("etnStash(\"" + menu + "\", ", StringComparison.Ordinal), menu + "'s Engine items are not kept in Engine Commands");
            var draw = Fn("function etnDrawMenu()");
            var order = new[] { "\"Quick Draw Area Around Point (Plan)\", \"d:qarea\"], [\"Import User Mesh as Shell Object...\", \"m:umesh\"], [\"Draw Walls (Plan)\"", "[\"Draw Links\", \"d:link\"], [\"Draw Tendons\", \"m:ex:tendons\"], [\"Draw Slab Rebar\", \"m:ex:slabrebar\"], [\"Draw Slab Panels\", \"m:etn:slabPanels\"], [\"Draw Support Lines\", \"m:etn:supportLines\"], [\"Draw Design Strips\", \"m:ex:strips\"], 0,",
                "[\"Auto Draw Cladding...\", \"m:edx:clad\"], [\"Draw Line Strain Gauge\", \"m:etn:lineGauge\"], [\"Draw Quad Strain Gauge\", \"m:etn:quadGauge\"], 0," };
            foreach (var o in order) Check(draw.Contains(o, StringComparison.Ordinal), "the Draw menu is not ETABS 23.2 Ultimate's at " + o);
            var edit = Fn("function eteEditMenu()");
            Check(edit.Contains("[\"Edit Links\", [[\"Reverse Link Connectivity\", \"m:ete:revLinks\", \"\", !links]]", StringComparison.Ordinal) && !edit.Contains("m:ete:divLinks", StringComparison.Ordinal), "Edit Links is not Reverse Link Connectivity alone");
            // The five Add/Edit submenus are ETABS's own since their pictures of 2026-12-30: etlMenu, between Edit Links and Auto Relabel All.
            edit = edit.Replace("...etlMenu(beams)", Fn("function etlMenu(beams)"), StringComparison.Ordinal);
            foreach (var item in new[] { "Add Tendons Using Selected Strips...", "Add Tendons Using Selected Support Lines...", "Add Tendon to Selected Beams", "Edit Plan Layout (Horizontal)...", "Edit Vertical Profile...", "Reset Supports and Spans to Default", "Copy Vertical Profile", "Paste Vertical Profile", "Add Slab Rebar...", "Edit Slab Rebar...", "Add Slab Panels Using Grids...", "Add Slab Panels Using Selected Support Lines", "Add Support Lines...", "Add Design Strips Using Grids...", "Add Design Strips Using Selected Support Lines...", "Edit Strip Widths..." })
                Check(edit.Contains("[\"" + item + "\"", StringComparison.Ordinal), "Edit menu: no " + item);
            var last = edit.IndexOf("[\"Edit Links\"", StringComparison.Ordinal);
            foreach (var item in new[] { "[\"Add/Edit Tendons\", [[\"Add Tendons", "[\"Add/Edit Slab Rebar\"", "[\"Add/Edit Slab Panels\"", "[\"Add/Edit Support Lines\"", "[\"Add/Edit Design Strips\"", "[\"Auto Relabel All\"" })
            {
                var i = edit.IndexOf(item, StringComparison.Ordinal);
                Check(i > last, "Edit menu: " + item + (i < 0 ? " is missing" : " is out of ETABS's order"));
                last = i;
            }
            // ETABS 23.2 Ultimate's Assign menu (pictures of 2026-12-30): Tendon after Link, Tendon Loads after Shell Loads, then Gauge Properties.
            var asg = Fn("function hmEtabsAssignMenu()"); last = -1;
            foreach (var item in new[] { "[\"Link\", [", "[\"Tendon\", [it(\"Tendon Properties...\"", "[\"Shell Loads\", [", "[\"Tendon Loads\", [it(\"Tendon Loads...\", \"tLoads\"", "it(\"Tendon Losses...\", \"tLosses\"", "[\"Gauge Properties\", [it(\"Line Gauge Property...\"", "it(\"Quad Gauge Property...\"", "it(\"Assign Objects to Group...\"" })
            {
                var i = asg.IndexOf(item, StringComparison.Ordinal);
                Check(i > last, "Assign menu: " + item + (i < 0 ? " is missing" : " is out of ETABS's order"));
                last = i;
            }
            // A right click while results are drawn opens the program's own diagram or displacements, from its rows only.
            var rc = Fn("function rightClick(");
            Check(rc.Contains("return frameDiagramForm(objOf(id))", StringComparison.Ordinal) && rc.Contains("? jointDisplForm(j) : jointInfo(j)", StringComparison.Ordinal) && rc.IndexOf("frameDiagramForm", StringComparison.Ordinal) < rc.IndexOf("return infoWindow(id)", StringComparison.Ordinal), "a right click on a drawn diagram opens the information only");
            // A slab rebar drawn by clicks lies below the slab top in ETABS as in SAFE: the offset goes as typed, negative.
            Check(Fn("async function safeDrawClick(").Contains("vertical_offset: +S.rOff.toPrecision(12)", StringComparison.Ordinal), "a drawn slab rebar's offset changes its sign");
            var ec = Fn("function etnCommands()");
            Check(ec.Contains("dialog(\"Engine Commands\"", StringComparison.Ordinal) && html.Contains("e.key.toLowerCase() !== \"e\" || (e.getModifierState && e.getModifierState(\"AltGraph\"))", StringComparison.Ordinal), "no Engine Commands list on Ctrl+Alt+E");
        });
        yield return ("extras: a beam's equivalent loads and deflection are ETABS 23.2's own for its pictured beam (FORMS336)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            string Fn(string start) { var i = html.IndexOf("\n" + start, StringComparison.Ordinal); Check(i >= 0, start + " is gone"); return html[i..(html.IndexOf("\n}", i, StringComparison.Ordinal) + 2)]; }
            var line = html.Split('\n').Single(l => l.StartsWith("function onStations(", StringComparison.Ordinal));
            // ETABS's own rows of the beam (6 m, seven pieces, kN and m), the vertical displacements of each piece's joints, and EI = 200000 MPa x 0.00032139 m4.
            // Its form scrolled to 1.7666 m (1.76655 before rounding: M3 moves 0.0007 in 0.0001 m) said V2 -6.6053, M3 7.7302 and 0.406 mm.
            var o = SapTableFormatTests.Node(Fn("function memberLoads(") + Fn("function memberSag(") + Fn("function sagFrom(") + "\n" + line + """

                const R = [ROWS], D = {1: [-.000199718, -.000301872], 2: [-.000304707, -.000523178], 3: [-.000523178, -.000794194], 4: [-.000794194, -.000802701], 5: [-.000802701, -.00058746], 6: [-.00058746, -.00045732], 7: [-.000454167, -.000421305]};
                const l = memberLoads(R), A = memberSag(R, e => D[e].map(v => -v), 6, 2e8 * .00032139), z = sagFrom(A, "ends"), f = (v, n) => v.toFixed(n), big = z.reduce((a, b) => b.v > a.v ? b : a);
                console.log([...l.at.map(p => `${p.s} ${f(p.F, 4)} ${f(p.M, 4)}`), f(l.along[l.along.length - 1].w, 3), f(onStations(R, 1.76654, "V2"), 4), f(onStations(R, 1.76654, "M3"), 4), `${big.s} ${f(big.v * 1000, 3)}`, f(onStations(z, 1.76654, "v") * 1000, 3), memberSag(R, () => null, 6, 1), ...["abs", "min"].map(h => { const t = sagFrom(A, h).reduce((a, b) => b.v > a.v ? b : a); return `${t.s} ${f(t.v * 1000, 3)}`; }),
                  // SAP2000's own beam B3 (RS2Z, 6 m, stations 0.5 m apart, kN and m): 0.000387232 at 3 m and 0.000255778 at 1.45758 m.
                  ...(() => { const V = -1.1452555820810475, M = -.7688396660990887, w = .3941010633843963, S = [...Array(13).keys()].map(i => i / 2).map(s => ({s, V2: V + w * s, M3: M - V * s - w * s * s / 2, el: "", es: s})), y = sagFrom(memberSag(S, () => [0, 0], 6, 199947978.795958 * .00003427242666666667), "ends"); return [f(onStations(y, 3, "v"), 9), f(onStations(y, 1.45758, "v"), 9), f(onStations(S, 1.45758, "M3"), 9)]; })(),
                  // SAP2000's own column 28 (views-last 8e to 8g, 3 m, kN and m): its top goes 0.000132084 along axis 2; the least it is measured from is its foot.
                  ...(() => { const C = memberSag([0, 1.5, 3].map(s => ({s, V2: 0, M3: 3.6689887288666343, el: "", es: s})), () => [0, -.00013208359423919], 3, 125000); return ["abs", "min", "ends"].map(h => { const t = sagFrom(C, h).reduce((a, b) => Math.abs(b.v) > Math.abs(a.v) ? b : a); return `${t.s} ${t.v.toPrecision(12)}`; }); })(),
                  // ETABS's own beam B5 that a load lifts (views-last 7a to 7d, rigid ends of 0.6 m): 1.641, 1.803, 1.722 and 1.803 mm up at 3.5 m, its load 20 up.
                  ...(() => { const D5 = {1: [.08129, .83209], 2: [.83209, 1.51794], 3: [1.51794, 1.80309], 4: [1.80309, 1.58348], 5: [1.58348, .95471], 6: [.95471, .24256]}, R5 = [[0.6,"1",0.6,37.1443,17.6236],[0.883333,"1",0.883333,31.4776,7.9021],[1.16667,"1",1.16667,25.8109,-0.2137],[1.16667,"2",0,19.8404,-2.7845],[1.55556,"2",0.388889,12.0626,-8.9879],[1.94444,"2",0.777778,4.2849,-12.1666],[2.33333,"2",1.16667,-3.4929,-12.3206],[2.33333,"3",0,13.9878,-14.8263],[2.72222,"3",0.388889,6.2100,-18.7537],[3.11111,"3",0.777778,-1.5678,-19.6563],[3.5,"3",1.16667,-9.3456,-17.5343],[3.5,"4",0,9.5321,-17.5789],[3.88889,"4",0.388889,1.7543,-19.7735],[4.27778,"4",0.777778,-6.0235,-18.9434],[4.66667,"4",1.16667,-13.8013,-15.0886],[4.66667,"5",0,3.8299,-12.7020],[5.05556,"5",0.388889,-3.9479,-12.6791],[5.44444,"5",0.777778,-11.7256,-9.6314],[5.83333,"5",1.16667,-19.5034,-3.5591],[5.83333,"6",0,-24.3594,-1.0693],[6.11667,"6",0.283333,-30.0260,6.6353],[6.4,"6",0.566667,-35.6927,15.9454]].map(([s, el, es, V2, M3]) => ({s, el, es, V2, M3})), U = memberSag(R5, e => D5[e].map(v => -v / 1000), 7, 2e8 * .00024, "V2", "M3", 1);
                    return [...["ends", "abs", "min", "story"].map(h => { const t = sagFrom(U, h, 3.1387e-7).reduce((a, b) => Math.abs(b.v) > Math.abs(a.v) ? b : a); return `${t.s} ${(t.v * 1000).toFixed(3)}`; }), memberLoads(R5).along[0].w.toFixed(3), U.every(p => isFinite(p.v))]; })()].join("; "));
                """.Replace("ROWS", """{s:0.18,V2:-8.2642,M3:-11.9425,el:"1",es:0.18},{s:0.462,V2:-8.0578,M3:-9.6411,el:"1",es:0.462},{s:0.462,V2:-11.0628,M3:-5.7071,el:"2",es:0},{s:0.831,V2:-10.7928,M3:-1.6747,el:"2",es:0.369},{s:1.2,V2:-10.5228,M3:2.258,el:"2",es:0.738},{s:1.2,V2:-7.0199,M3:3.8848,el:"3",es:0},{s:1.6,V2:-6.7272,M3:6.6342,el:"3",es:0.4},{s:2,V2:-6.4345,M3:9.2665,el:"3",es:0.8},{s:2.4,V2:-6.1417,M3:11.7817,el:"3",es:1.2},{s:2.4,V2:0.9112,M3:12.0164,el:"4",es:0},{s:2.8,V2:1.2039,M3:11.5934,el:"4",es:0.4},{s:3.2,V2:1.4966,M3:11.0533,el:"4",es:0.8},{s:3.6,V2:1.7893,M3:10.3961,el:"4",es:1.2},{s:3.6,V2:8.3598,M3:9.9089,el:"5",es:0},{s:4,V2:8.6525,M3:6.5064,el:"5",es:0.4},{s:4.4,V2:8.9453,M3:2.9869,el:"5",es:0.8},{s:4.8,V2:9.238,M3:-0.6498,el:"5",es:1.2},{s:4.8,V2:8.4241,M3:-2.8571,el:"6",es:0},{s:5.169,V2:8.6942,M3:-6.0155,el:"6",es:0.369},{s:5.538,V2:8.9642,M3:-9.2734,el:"6",es:0.738},{s:5.538,V2:7.2624,M3:-14.0608,el:"7",es:0},{s:5.82,V2:7.4687,M3:-16.1379,el:"7",es:0.282}"""));
            if (o.Length == 0) return; // no node here
            Check(o == "0.18 -8.2642 -11.9425; 0.462 -3.0050 3.9340; 1.2 3.5029 1.6268; 2.4 7.0529 0.2347; 3.6 6.5705 -0.4872; 4.8 -0.8139 -2.2073; 5.538 -1.7018 -4.7874; 5.82 -7.4687 16.1379; 0.732; -6.6053; 7.7302; 2.8 0.522; 0.406; ; 3.2 0.828; 3.2 0.628; 0.000387232; 0.000255778; 0.477995478; 3 -0.000132083594239; 3 -0.000132083594239; 1.5 0.0000330208985598; 3.5 -1.641; 3.5 -1.803; 3.5 -1.722; 3.5 -1.803; -20.000; true", "not ETABS's own: " + o);
        });
        yield return ("extras: Section Designer's Moment-Curvature Curve opens ETABS 23.2's Moment Curvature Plot (SD 124-127), is grey for steel alone, and names what it was not compared for", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "dialog(\"Moment Curvature Plot\"", "Axial Force, P&nbsp; (Tension Positive)", "<button id=\"mcT\">Show Table...</button>", "dialog(\"Moment Curvature Data\"", "() => sdMomentCurvatureForm(sd, u, base, bars), \"\", () => !hasConcrete()", "function sdMomentCurvature(", "It is not compared with ETABS yet for ", "its values make no stress-strain curve." })
                Check(html.Contains(part), "Moment-Curvature lacks " + part);
            Check(!html.Contains("notYet(\"Moment-Curvature Curve\")"), "Moment-Curvature is still a not-yet item");
        });
        yield return ("extras: the Moment-Curvature Curve equals ETABS 23.2's tables with a steel I in the concrete, a user curve and Park's rebar (C7, C9, C10, 2027-01-01)", () =>
        {
            var root = SourceText.Root(); var html = File.ReadAllText(Path.Combine(root, "src", "CsiProMax.Viewer", "viewer.html"));
            string Cut(string from, string to) { int a = html.IndexOf(from, StringComparison.Ordinal); return html[a..html.IndexOf(to, a, StringComparison.Ordinal)]; }
            var js = Cut("const uForce = ", "\n") + "\n" + Cut("const sdTok = l", "function sdMomentCurvatureForm(") + Cut("function matCurvePoints(", "// Mander's confined curve of a column") + Cut("const etKipIn = ", "\n") + "\n"
                + File.ReadAllText(Path.Combine(root, "tests/fixtures/moment-curvature-etabs-check.js"));
            if (SpectrumFormCurveTests.Node(js, Path.Combine(root, "tests/fixtures/moment-curvature-etabs.json")) is { } told) Check(told == "ok", told); // null: no node here
            Check(html.Contains("() => !hasConcrete() || !hasBars()]"), "without bars ETABS greys the curve (C8)");
        });
        yield return ("extras: Load Cases has ETABS 23.2's up and down arrows (LC 1), and order_load_cases puts the cases in the order given", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "<button id=\"kUp\" title=\"Move up\"", "<button id=\"kDn\" title=\"Move down\"", "hmRun(\"order_load_cases\", {order: names}, true)" })
                Check(html.Contains(part), "Load Cases lacks " + part);
            var link = Frame();
            var names = ((JsonArray)Run(link, "analysis_definitions", new { })["load_cases"]!).Select(c => c!["name"]!.GetValue<string>()).ToList();
            Check(names.Count >= 2, "the model has two cases to move");
            var order = new List<string> { names[^1] }; order.AddRange(names.Take(names.Count - 1));
            Run(link, "order_load_cases", new { order });
            var now = ((JsonArray)Run(link, "analysis_definitions", new { })["load_cases"]!).Select(c => c!["name"]!.GetValue<string>()).ToList();
            Check(now.SequenceEqual(order), "the cases are in the order given: " + string.Join(", ", now));
            Refused(link, "order_load_cases", new { order = new[] { "NO SUCH CASE" } }, "no load case");
        });
        yield return ("extras: Import New Properties is ETABS 23.2's as pictured (Define/Frame 40, 41, 41a-c): the shape step in import mode, then Frame Section Property Import Data reading the program's own Property Libraries files", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "return hmFrameShapeType(after, true);", "[\"Precast I\", \"SD Section\", \"Nonprismatic\"].includes(s)", "const next = sh => imp ? hmFrameImportData(after, sh) : hmFrameSection(null, after, false, sh);",
                "<legend>Property File</legend>", "<span>Name of XML Property File</span>", "<span>Path of XML Property File</span>", "<span>Description Item</span>", "<span>Default Material for Section</span>",
                "<legend>Filter</legend>", "<span>Section Shape Type</span>", "<span>Filter text</span>", "<legend>Select Section Properties To Import</legend>", "opts(etPropLibs, \"AISC15\")", "\"Property Libraries\\\\\"",
                "[\"Steel Tube\", \"STEEL_BOX\"]", "[\"CoreBrace BRB\", \"COREBRACE_BRB\"]", "[\"Auto Select\", \"AUTO_SELECT_LIST\"]", "localeCompare(b, \"en\", {numeric: true", "hmPost({tool: \"read_text_file\", args: {path}})" })
                Check(html.Contains(part), "Import New Properties lacks " + part);
            // The 38 files of ETABS 23.2's list, in its order, with no built-in made-up section sizes left.
            Check(html.Contains("\"Russian2020_ru\", \"SJIJoists\", \"SJIJoists2020\", \"StarSeismicBRB\", \"TATA_Steel\"]"), "the property file list is not ETABS's");
            Check(!html.Contains("const sectionFiles"), "the made-up built-in section files are still there");
        });
        yield return ("extras: the frame section forms are ETABS 23.2's as pictured on Ahmed's PC: Frame Properties with Filter, Find This Property, Click to: with Convert/Copy to SD Section and Export to XML File; Frame Property Shape Type with its 37 shapes and Frequently Used tiles; Frame Section Property Data for every shape (dimensions by the table's fields, fill, encasement, cover plates, root I-sections and holes, joists, BRB, General's section properties, Nonprismatic segments, Auto Select list, SD Section, Composite Shear Wall Data); Reinforcement Data; Time Dependent Parameters (Ahmed 2026-11-27 16:39, 19:48, 20:12)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "dialog(\"Frame Properties\"", "<legend>Filter Properties List</legend>", "[\"Import New Properties...\", () => hmFrameImport(again)]", "[\"Delete Multiple Properties...\"", "[\"Convert to SD Section\"", "[\"Copy to SD Section\"", "[\"Export to XML File...\"",
                "dialog(\"Frame Property Shape Type\"", "<legend>Frequently Used Shape Types</legend>", "dialog(\"Frame Section Property Import Data\"", "<button id=\"sNot\">Modify/Show Notional Size...</button>", "dialog(\"Time Dependent Parameters\"", "<legend>Notional Size of Section</legend>",
                "<legend>Section Property Source</legend>", "<button id=\"sProps\">${sp.special === \"general\" ? \"Modify/Show Section Properties...\" : \"Show Section Properties...\"}</button>", "hmRun(\"section_properties\", {shape, dims}, true)", "<button id=\"sMod\">Modify/Show Modifiers...</button>",
                "<button id=\"sRebar\">Modify/Show Rebar...</button>", "[\"t2b\", \"Bottom Flange Width\", \"L\", 10, \"BBOTTOM\"]", "[\"FilletRad\", \"Fillet Radius\", \"L\", 0]", "Mirror About Local ${f.slice(-1)}-Axis", "dialog(\"Property/Stiffness Modification Factors\"", "function shapeSvg(shape, v)",
                "<legend>Embedded I-Section</legend>", "<legend>Fill</legend>", "Cover Plate Data</legend>", "<legend>Top and Bottom Root I-Sections</legend>", "<legend>Holes Dimensions</legend>", "<legend>Joist Design Type</legend>", "<legend>BRB Section Dimensions</legend>",
                "<legend>Nonprismatic Section Segments</legend>", "<legend>Choose Sections in Auto Select List</legend>", "<legend>Starting Section</legend>", "dialog(\"Composite Shear Wall Data\"", "<legend>Cracked Concrete Stiffness Modifiers</legend>",
                "dialog(\"Frame Section Property Reinforcement Data\"", "<legend>Reinforcement Configuration</legend>", "Corner Bar Size and Area", "<legend>Reinforcement Area Overwrites for Ductile Beams</legend>", "hmRun(\"define_frame_rebar\", {section: nm, values: rebar.values, sizes: rebar.sizes}, true)",
                "Include Automatic Rigid Zone Area Over Column", "Ignore Flange for Area, Weight and Mass", "<span>Sketch Type</span>" })
                Check(html.Contains(part), "viewer.html lost " + part);
            var shapes = System.Text.RegularExpressions.Regex.Matches(html[html.IndexOf("const fsShapes = [")..html.IndexOf("const fsShape = ")], "^  \\[\"([^\"]+)\"", System.Text.RegularExpressions.RegexOptions.Multiline).Select(m => m.Groups[1].Value).ToList();
            Check(shapes.Count == 37, $"ETABS 23.2 lists 37 shapes; the form has {shapes.Count}");
            foreach (var sh in shapes) Check(PropertyDefs.Shape(sh) is not null || FrameTableShapes.Is(sh), $"the model keeps a {sh} section");
        });
        yield return ("extras: the slab and wall forms match ETABS 23.2 and SAP2000 26.3 field by field: Slab Properties and Wall Properties lists of their own, Slab Property Data with notional size, modeling type, modifiers, colour, notes, one-way load and rib data, Wall Property Data with the automatic rigid zone, SAP2000's Shell Section Data with type, material angle and membrane/bending thickness (Ahmed 2026-11-27)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "kind === \"wall\" ? \"Wall Properties\" : \"Slab Properties\"", "[\"Slab Sections...\", \"m:shellSections\"], [\"Deck Sections...\", \"m:decks\"], [\"Wall Sections...\", \"m:wallSections\"]", "case \"wallSections\": return hmShellSections(\"wall\");",
                "sap ? \"Shell Section Data\" : wall ? \"Wall Property Data\" : \"Slab Property Data\"", "<button id=\"aNot\">Modify/Show Notional Size...</button>", "Include Automatic Rigid Zone Area Over Wall", "Use Special One-Way Load Distribution",
                "<span data-rib>Rib Spacing (Perpendicular to Rib Direction)</span>", "<span data-rib>Stem Width at Top</span>", "<span>Material Angle</span><input id=\"aMA\"", "<span>Bending</span><input id=\"aBT\"", "<legend>Select Section Type To Add</legend>" })
                Check(html.Contains(part), "viewer.html lost " + part);
            Check(!html.Contains("\"Slab or Wall Property Data\""), "ETABS has no Slab or Wall Property Data window: a slab and a wall have forms of their own");
        });
        yield return ("extras: the load forms match ETABS 23.2 and SAP2000 26.3 field by field: Define Load Patterns with each program's words, Load Cases as a table with Show Load Case Tree, Load Case Data's General, sub-type and Initial Condition, Load Combinations with Add Default Design Combos, Mass Sources then Mass Source Data with the move ratios and Mass Options (Ahmed 2026-11-27)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "add: \"Add New Load\", mod: \"Modify Load\", lat: \"Modify Lateral Load...\"", "<button id=\"pCopy\">Add Copy of Load Pattern</button>", "<th>Load Case Name</th><th>Load Case Type</th>", "<button data-k=\"tree\">Show Load Case Tree...</button>",
                "Zero Initial Conditions - Start from Unstressed State", "Continue from State at End of Nonlinear Case", "<span>Exclude Objects in this Group</span>", "Add Code-Generated Load Combinations", "Define Combination of Load Case/Combo Results",
                "\"Mass Sources\", \"Mass Sources\"", "<span>Mass Source Name</span><input id=\"mN\"", "Adjust Diaphragm Lateral Mass to Move Mass Centroid by:", "This Ratio of Diaphragm Width in X Direction", "<legend>Mass Options</legend>", "Lump Lateral Mass at Story Levels", "Element Self Mass and Additional Mass" })
                Check(html.Contains(part), "viewer.html lost " + part);
        });
        yield return ("extras: Story Data, Grid System Data, diaphragms, pier and spandrel labels, groups and section cuts match ETABS 23.2 and SAP2000 26.3 field by field (Ahmed 2026-11-27)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "<th>Master<br>Story</th><th>Similar To</th><th>Splice<br>Story</th><th>Splice Height<br>${u.l}</th><th>Story Color</th>", "Note:  Right Click on Grid for Options", "dialog(\"Add Story - Keep Existing Story Heights\"", "dialog(\"Add Story - Keep Existing Story Elevations\"", "[\"Set Story Names to Default\", ",
                "sapG ? \"Define Grid System Data\" : \"Grid System Data\"", "<legend>Story Range Option</legend>", "Display Grid Data as", "Quick Start New Rectangular Grids", "sapG ? \"Bubble Loc\" : \"Bubble Location\"",
                "<legend>Rigidity</legend>", "<button id=\"zRen\">Change Name</button>", "Multi-Story Spandrel", "sapX ? \"Use Group For\" : \"Group Design Usage\"", "[\"Composite\", \"Composite Beam Design\"]", "[\"MassWeight\", \"Mass and Weight\"]",
                "<legend>Define Section Cut By</legend>", "Design (P, V2, V3, T, M2, M3)", "<legend>Section Cut Force Location</legend>", "<legend>Rotation of Section Cut Local Axes</legend>" })
                Check(html.Contains(part), "viewer.html lost " + part);
        });
        yield return ("extras: Link/Support Property Data and the spring forms match ETABS 23.2 and SAP2000 26.3 field by field: Total Mass and Weight, Factors For Line and Area Springs, Directional Properties, Nonlinearity Specification, Display Color and Property Notes (Ahmed 2026-11-27)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "<legend>Total Mass and Weight</legend>", "<legend>Factors For Line and Area Springs</legend>", "<legend>Directional Properties</legend>", "<span>Property is Defined for This Length In a Line Spring</span>",
                "<span>Rotational Inertia 1</span>", "<legend>Nonlinearity Specification</legend>", "<legend>Stiffness Options</legend>", "<span>Display Color</span>", "<span>Link/Support Type</span>", "\"Link/Support Property Data\"" })
                Check(html.Contains(part), "viewer.html lost " + part);
        });
        yield return ("extras: Define Functions match ETABS 23.2 and SAP2000 26.3: Choose Function Type to Add, each type's definition form with its own fields, the Function Graph and Convert to User Defined (Ahmed 2026-11-27)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "<legend>Choose Function Type to Add</legend>", "\"Modify/Show Spectrum...\" : \"Modify/Show Function...\"", "[\"periodic\", \"User Periodic\"]", "[\"sawtooth\", \"Sawtooth\"]",
                "\"Response Spectrum Function Definition\" : \"Time History Function Definition\"", "<span>Function Damping Ratio</span>", "<legend>Function File</legend>", "<span>Header Lines to Skip</span>", "<span>Prefix Characters per Line to Skip</span>",
                "Values at Equal Intervals of", "<legend>Function Graph</legend>", "<button id=\"fConv\">Convert to User Defined</button>", "[\"ramp_time\", \"Ramp Time\", 1], [\"amplitude\", \"Amplitude\", 1], [\"max_time\", \"Maximum Time\", 2]", "[\"steps_per_cycle\", \"Number of Steps per Cycle\", 16]" })
                Check(html.Contains(part), "viewer.html lost " + part);
        });
        yield return ("extras: Define is each program's own menu in its order and words (Section Properties, Spring Properties, Group Definitions / Groups, Coordinate Systems/Grids in SAP2000), stories and grids from ETABS's Edit menu, strips, tendons and slab rebar under Draw (Ahmed 2026-11-27)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "m.Define = hmDefineMenu();", "[\"Edit Stories and Grid Systems...\", \"m:storyGrid\"]", ": \"Edit Story and Grid System Data\", ", "<legend>Story Data</legend>", "<button id=\"sgQA\">Quick Add Story</button>", "function etabsObjBox(box, kind, s)", "<span>Moment Releases</span>", "<span>Plan Offset Normal, ${L}</span>", "<span>Draw Object Using</span>", "<span>Type of Area</span>", "<span>Auto Pier/Spandrel IDs?</span>", "<span>X Dimension (if no drag), ${LM}</span>", "[\"Y\", \"Parallel to Y or R\"]", "async function pobjAfter(names)", "function etnOptionForm(f, was)", "[\"Add 2D Structure...\", \"m:ete:tpl2d\"]", "[\"Floor Vibrations...\", [[\"Excitation Sets...\"", "[\"Performance Checks...\", \"m:etdPerf\", \"\", !hmHasPerf()]", "[\"Assign Pier Sections...\", [[", "[\"Panel Zones\", [\"Joint Assignments - Panel Zone\"]]", "noun: \"Releases\"}", "id=\"frNo\" ${rel.length ? \"\" : \"checked\"}", "shell ? \"2.5E-03\" : \"0.01\"", "Assign Floor Cracking Option to ${shell ? \"Floor\" : \"Beam\"} Objects", "<button id=\"rcTree\">Show Load Case Tree...</button>", "<legend>Show Messages after Run</legend>", "<legend>Analysis Monitor Options</legend>", "Calculate Diaphragm Centers of Rigidity", "Modify/Show Automatic Tabular Output Data...", "<button id=\"rcNow\" style=\"font-weight:bold\">Run Now</button>", "dialog(\"Active Degrees of Freedom\"", "<legend>Building Active Degrees of Freedom</legend>", "dialog(\"Advanced SAPFire Options\"", "Run Load Cases in Parallel (Limited to 16 by license)", "dialog(\"Design and Response Recovery Options\"", "dialog(\"Automatic Mesh Options (for Floors)\"", "dialog(\"Automatic Rectangular Mesh Options (for Walls)\"", "dialog(\"Analysis Model for Nonlinear Hinges\"", "Model Hinges as Separate Link Elements  (Permits FNA)", "if (k === \"energy\") return dialogs.energy ? dialogs.energy() : etrEnergyDialog();", "<button id=\"sgSN\">Set Story Names to Default</button>", "<button id=\"sgRV\" style=\"width:90px\">Refresh View</button>", "[\"Coordinate Systems/Grids...\", \"m:grids\"]",
                "[\"Group Definitions...\", \"m:st:group\"]", "if (program === \"safe\") return safeDefineMenu();", "dt(\"Shell Uniform Load Sets...\")", "only([\"etabs\", \"safe\"], [\"Design Strips...\", \"m:ex:strips\"]), [\"Tendons...\", \"m:ex:tendons\"]" })
                Check(html.Contains(part), "viewer.html lost " + part);
        });
        yield return ("extras: Deck Sections and Deck Property Data match ETABS 23.2 field by field (Ahmed 2026-11-27)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "[\"Deck Sections...\", \"m:decks\"]", "listForm(\"Deck Properties\"", "dialog(\"Deck Property Data\"", "\"Slab Depth, tc\"", "\"Rib Width Bottom, wrb\"", "\"Deck Shear Thickness\"", "\"Shear Stud Tensile Strength, Fu\"", "submit(d, \"define_deck\"" })
                Check(html.Contains(part), "viewer.html lost " + part);
        });
        yield return ("extras: the views and toolbars are drawn as ETABS draws them: grey see-through slabs with white edges, thin columns, solid grid, light-blue ground grid with flat bubbles, the axes at the origin, column squares in plan, captions as tabs, the toolbar and strip in the program's order (Ahmed 2026-11-26 22:19)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "const opt = {grid: true, extrude: false,", "floor: \"#737373\"", "ground: [0.85, 0.925, 1]", "const dash = gridsGuessed ? 7 : 0;", "flat: bay * (sap ? 0.11 : 0.09)}", "function drawPlanColumns(p, g, to, T)", "const presetCam = {iso: {yaw: Math.PI / 4, pitch: 0.57}",
                "thin(bufs.edges, 1, [1, 1, 1])", "function buildBars()", "function ddOpen(key, from)", "[\"t3d\", \"Set Default 3D View\", \"v:3d\"]", "[\"zprev\", \"Restore Previous Zoom\", \"zprev\"]", "[\"sall\", \"Select All (Ctrl+A)\", \"selAll\"]", "case \"selPrev\":", "case \"zprev\":",
                "<button class=\"dd\" title=\"Window Position\">", "function ddMenu(btn, items)", ".menu[hidden]{display:none}" })
                Check(html.Contains(part), "viewer.html lost " + part);
            // The four ETABS tools that were greyed out are now real (Ahmed 2026-11-26 22:37: "Add please the tools that we don't have").
            foreach (var part in new[] { "[\"reshape\", \"Reshape Object (click an end or corner, then its new place)\", \"d:reshape\"]", "[\"dqsec\", \"Quick Draw Secondary Beams (click in a bay)\", \"d:qsec\"]", "[\"dcirc\", \"Draw Circular Floor (click the centre, then a point on the edge)\", \"d:circ\"]",
                "[\"sint\", \"Select Using Intersecting Line (drag a line across the objects)\", \"t:iline\"]", "return hmRun(\"reshape_object\", {object: r.name", "function lineSelect(p, a, b)", "const circleOutline = (c, r, n)", "[\"Using Intersecting Line\", \"t:iline\"]" })
                Check(html.Contains(part), "viewer.html lost " + part);
            Check(!html.Contains("(not in CSI ProMax yet)\", \"\", 0, 0, 1]"), "a strip button is still greyed out as not in CSI ProMax");
            // The old corner-only axes must not come back: the triad stands at the global origin when it is in view.
            Check(html.Contains("const o = inside ? [at[0], at[1]] : [38, h - 38]"), "the global axes are drawn at the origin");
        });
        yield return ("extras: the Engine is one window laid out as the program: no window menu bar above it (its items in Tools and Help), white views in the light theme (black in the dark one), collapsed Model Explorer, plan dimensions, Ready (Ahmed 2026-11-26 22:11)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "function appMenuLoad()", "fetch(\"app-menu\"", "function drawDims(g, to, T, bub)", "#tools{display:none!important}", "bg = bgForTheme();", "return b === \"white\" || b === \"black\" ? b : darkTheme() ? \"black\" : \"white\";", "sapModel() : node(\"model\", \"Model\", null,", "|| \"Ready\";", "<option>Global</option>", "[\"run\", \"Run Analysis (F5)\", \"eng:run\"]" })
                Check(html.Contains(part), "viewer.html lost " + part);
            // The live page's script goes in before every closing body tag (Pack.LiveViewerHtml): one in a script breaks the page.
            Check(html.Split("</body>").Length == 2, "viewer.html has more than one closing body tag; the live page's script would go into the other one");
            var main = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Assistant", "Panel", "Host", "MainWindow.cs"));
            Check(main.Contains("if (!CsiProMax.App.Modeler) layout.Children.Add(top);") && main.Contains("internal static bool RunAppMenu(string id)"), "the Engine window has no menu bar of its own; its items run from the page");
            var view = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Assistant", "Panel", "Host", "ModelView.cs"));
            Check(view.Contains("case \"app-menu\":") && view.Contains("path == \"app\" ? AppAsync(body)"), "the page reaches the window's items");
        });
        yield return ("extras: right click opens ETABS's Object Information: Object ID, property-grid tabs, a description, OK and Cancel; no browser menu (Ahmed 2026-11-26)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "function infoDialog(spec)", "<legend>Object ID</legend>", "<legend>Object Data</legend>", "class=\"pgdesc\"", "[\"OK\", w => {", "[\"Cancel\"]], {float: true, info: true",
                "[sap ? \"Location\" : \"Geometry\", geo], [\"Assignments\", asg], ...(link ? [] : [[\"Loads\", etabsLoads(loadGrid(loads))]])", "\"Opening\": \"Indicates if the shell object is an opening or not.\"", "\"Polar Inertia (Ix + Iy)\"",
                "async function applyInfo(name, kind, c, L)", "document.addEventListener(\"contextmenu\", e => {", "pickAt(p, x, y, 8)", "if (n === undefined) { n = \"(\"" })
                Check(html.Contains(part), "viewer.html lost " + part);
            Check(!html.Contains("[[\"Show in Tables\", () => showInTable(o)], [\"Close\"]]"), "the old information window's buttons are back");
            // Slab Information is ETABS 23.2's own, row by row, from its pictures; every value is read (Ahmed 2026-12-26: "still for version 127 the forms are still not the same").
            var slab = html[html.IndexOf("function infoShellRows(", StringComparison.Ordinal)..html.IndexOf("function infoJointGeometry(", StringComparison.Ordinal)];
            var at = 0;
            foreach (var row in new[] { "\"Opening\"", "\"Section Property\"", "\"Diaphragm\"", "infoModifiers(now", "\"Local Axis 2 Angle\"", "\"Cardinal Point\"", "\"Joint Offsets\"", "\"Transform Stiffness for Offsets\"", "\"Thickness Overwrites\"", "\"Springs\"", "\"Area Mass\"",
                "\"Floor Meshing Options\"", "\"Create Auto Edge Constraints\"", "\"Edge Releases\"", "\"Material Overwrite\"", "infoGroups(", "\"Consider for Floor Cracking\"" })
            {
                var next = slab.IndexOf(row, slab.IndexOf("return infoHead(\"Assignments\"", StringComparison.Ordinal) + at, StringComparison.Ordinal);
                Check(next >= 0, "Slab Information has not " + row + " in ETABS's order");
                at = next - slab.IndexOf("return infoHead(\"Assignments\"", StringComparison.Ordinal);
            }
            foreach (var part in new[] { "class=\"oid3\"", "GUID:&nbsp;", "now.unique_name : o.name, \"unique\"", "Number of joints/edges constituting the shell object.", "return etaThen(() => sapTendonForm(), back);" })
                Check(html.Contains(part), "viewer.html lost " + part);
            Check(ViewerCheck.Script.Contains("const objInfoProblem = d =>"), "the field test no longer checks the window's layout");
            var tools = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Assistant", "Tools", "PropertyTools.cs"));
            Check(tools.Contains("[\"groups\"] = GroupsOf(m, \"AREA\", label, story)") && tools.Contains("[\"opening\"] ="), "property_definitions no longer answers a shell's groups and opening");
        });
        yield return ("extras: CSI ProMax Engine: one program, ETABS's Model Explorer and menus, a run's results shown on the model and cleared by a change (Ahmed 2026-11-26)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "<span id=\"app\">CSI ProMax Engine</span>", "data-menu=\"Analyze\"", "data-menu=\"Tools\"", "[[\"model\", \"Model\"], [\"display\", \"Display\"], [\"tables\", \"Tables\"], [\"reports\", \"Reports\"]]",
                "node(\"named\", \"Named Output Items\"", "function engineWith(pack, keep)", "async function engineImport(file)", "[\"Results from a Review Pack (.cpmx)...\", \"eng:import\"]", "function jointNamer(t, u)", "<span id=\"vname\"></span>" })
                Check(html.Contains(part), "viewer.html lost " + part);
            Check(ViewerCheck.Script.Contains("the Model Explorer is the program's"), "the field test no longer checks the explorer");
            Check(CsiProMax.Host.WebPages.Title(CsiProMax.Host.WebPages.Kind.ModelerView, "") == "CSI ProMax Engine", "the window is not named CSI ProMax Engine");
            var install = File.ReadAllText(Path.Combine(SourceText.Root(), "install.ps1"));
            Check(install.Contains("'CSI ProMax Engine.lnk'") && !install.Contains("'CSI ProMax Modeler.lnk'"), "the installer does not make the one Engine shortcut");
        });
        yield return ("extras: CSI ProMax Engine works with no AI: Run, the forms and the review pack are CSI ProMax's own code, never the chat's (Ahmed 2026-11-26)", () =>
        {
            var root = SourceText.Root();
            string Src(params string[] parts) => File.ReadAllText(Path.Combine([root, "src", "CsiProMax.Assistant", .. parts]));
            foreach (var (name, text) in new[] { ("EngineRun.cs", Src("Tools", "EngineRun.cs")), ("HandModel.cs", Src("Tools", "HandModel.cs")), ("HandTools.cs", Src("Tools", "HandTools.cs")), ("Pack.cs", Src("Tools", "Pack.cs")) })
                foreach (var chat in new[] { "ChatPane", "ChatEngine", "ChatMcp", "ChatAuto", "AiMode.On", "CsiProMax.Chat." })
                    Check(!text.Contains(chat, StringComparison.Ordinal), $"{name} uses the chat ({chat}); the Engine must work without the AI");
            var engine = Src("Tools", "EngineRun.cs");
            Check(engine.Contains("ProgramTools.Chat(program)", StringComparison.Ordinal), "the Run does not use the same tools the chat runs");
            var view = Src("Panel", "Host", "ModelView.cs");
            Check(view.Contains("path == \"run\" ? RunAsync(body)", StringComparison.Ordinal) && view.Contains("path == \"edit\" ? EditAsync(body)", StringComparison.Ordinal), "the window's Run or forms are not served whatever the AI choice");
            var steps = Src("Field", "AiModeFieldSteps.cs");
            Check(steps.Contains("without the AI chat: the Engine's Run, forms and results are there", StringComparison.Ordinal), "the field test does not check the Engine without the chat");
        });
        yield return ("extras: CSI ProMax Engine's pack lives as the model's results do: written beside the model, removed with its comments kept, replaced while another window reads it (Ahmed 2026-11-26)", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-life-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(folder);
            var oldTries = CsiProMax.Assistant.Packs.PackLife.Tries;
            try
            {
                CsiProMax.Assistant.Packs.PackLife.Tries = 3;
                var link = Frame();
                link.SaveAs(Path.Combine(folder, "Tower.e2k"));
                var (pack, page) = EngineRun.PackFiles(link);
                Check(pack == Path.Combine(folder, "Tower.cpmx") && page == Path.Combine(folder, "Tower viewer.html"), $"the Engine's pack is not beside the model, named as the pack written after a run in the program: {pack} | {page}");
                var comment = new JsonObject { ["id"] = "c1", ["text"] = "check this beam" };
                var built = Pack.Build(link, [], [], [], null, new JsonArray(comment.DeepClone()));
                CsiProMax.Assistant.Packs.PackLife.Write(pack, page, built.Zip, Pack.ViewerHtml(built.Content));
                Check(File.Exists(pack) && File.Exists(page), "the pack and its page were not written");
                // Another window reading the pack (as the Viewer does) while it is replaced.
                using (var reader = new FileStream(pack, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    CsiProMax.Assistant.Packs.PackLife.Write(pack, page, built.Zip, Pack.ViewerHtml(built.Content));
                Check(Pack.ReadComments(pack).Comments.Count == 1, "the pack replaced while it was read is not whole");
                var left = CsiProMax.Assistant.Packs.PackLife.Remove(pack, page);
                Check(left.Count == 0 && !File.Exists(pack) && !File.Exists(page), "the pack was not removed: " + string.Join(", ", left));
                var kept = CsiProMax.Assistant.Packs.PackLife.Comments(pack);
                Check(kept.Count == 1 && kept[0]!["id"]!.GetValue<string>() == "c1" && File.Exists(CsiProMax.Assistant.Packs.PackLife.CommentsFile(pack)), "the comments were lost with the pack");
                // The next pack takes them back, each once (also when the sidecar and the pack both hold one).
                var again = Pack.Build(link, [], [], [], null, CsiProMax.Assistant.Packs.PackLife.Comments(pack));
                CsiProMax.Assistant.Packs.PackLife.Write(pack, page, again.Zip, Pack.ViewerHtml(again.Content));
                Check(CsiProMax.Assistant.Packs.PackLife.Comments(pack).Count == 1 && Pack.ReadComments(pack).Comments.Count == 1, "the comments did not come back once into the next pack");
                Check(CsiProMax.Assistant.Packs.PackLife.Remove(Path.Combine(folder, "none.cpmx"), "").Count == 0, "removing a pack that is not there is not quiet");
                Check(!Directory.EnumerateFiles(folder, "*.writing").Any(), "a half-written file was left behind");
            }
            finally { CsiProMax.Assistant.Packs.PackLife.Tries = oldTries; try { Directory.Delete(folder, true); } catch (IOException) { } }
        });
        yield return ("extras: CSI ProMax Engine's Run form asks each program for its own designs, and finds the selected objects in the program by where they are", () =>
        {
            Check(EngineRun.Kinds["etabs"].Select(k => k.Kind).SequenceEqual(["steel", "concrete", "composite", "composite_column", "joist", "shear_wall", "slab", "shell", "connection"]) && EngineRun.Kinds["sap2000"].Select(k => k.Kind).SequenceEqual(["steel", "concrete", "aluminum", "cold_formed"]) && EngineRun.Kinds["safe"].Single().Kind == "slab", "the design kinds per program are not ETABS's, SAP2000's and SAFE's");
            Check(EngineRun.DesignArgs(CsiProgram.Sap2000, ["steel"]) == """{"steel":true,"concrete":false,"aluminum":false,"cold_formed":false}""", "SAP2000's design arguments: " + EngineRun.DesignArgs(CsiProgram.Sap2000, ["steel"]));
            Check(EngineRun.DesignArgs(CsiProgram.Etabs, ["concrete", "slab"]) == """{"kinds":["concrete","slab"]}""", "ETABS's design arguments: " + EngineRun.DesignArgs(CsiProgram.Etabs, ["concrete", "slab"]));
            var link = Frame();
            var names = link.Frames().Take(2).Select(f => f.Name).Concat(link.Areas().Take(1).Select(a => a.Name)).ToList();
            var at = EngineRun.Places(link, names);
            var (frames, areas) = EngineRun.Find(link, at);
            Check(frames.SequenceEqual(link.Frames().Take(2).Select(f => f.Name)) && areas.Count == Math.Min(1, link.Areas().Count), $"the selected objects were not found by where they are: {string.Join(", ", frames)} | {string.Join(", ", areas)}");
            var refused = EngineRun.Start(link, analyse: false, kinds: [], apiFile: _ => Path.Combine(Path.GetTempPath(), "none.dll"));
            Check(refused["ok"]?.GetValue<bool>() == false && (refused["error"]?.GetValue<string>() ?? "").Contains("Nothing was asked", StringComparison.Ordinal), "a run with nothing ticked was not refused: " + refused.ToJsonString());
            var wrong = EngineRun.Start(link, analyse: true, kinds: ["punching"], apiFile: _ => Path.Combine(Path.GetTempPath(), "none.dll"));
            Check(wrong["ok"]?.GetValue<bool>() == false, "a design kind the program does not have was not refused");
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var marker in new[] { "dialog(\"Run Options\"", "Selected objects only", "\"eng:design\"", "enginePost({unlock: true})", "enginePost({changed: true})" })
                Check(html.Contains(marker, StringComparison.Ordinal), "the page has no " + marker);
            var view = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Assistant", "Panel", "Host", "ModelView.cs"));
            Check(view.Contains("EngineRun.Changed(moved)", StringComparison.Ordinal) && view.Contains("EngineRun.Changed(edited)", StringComparison.Ordinal), "a change to the model does not remove the run's pack");
            var program = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Assistant", "Program.cs"));
            Check(program.Contains("WebPages.RemovedPageFor(file)", StringComparison.Ordinal), "a Viewer window on a removed pack does not say it was removed");
        });
        yield return ("Ahmed 2026-11-27 12:37: a setting (Settings > Runs, and the Run form) keeps the CSI program open with the analysed model after a Run; the next run closes it first. Off by default since 2026-12-02 (Ahmed 2026-11-28 23:32: close it to release the licence)", () =>
        {
            Check(!new CsiProMax.Settings.AgentSettings().KeepProgramOpenAfterRun, "keeping the program open is on by default, so the run holds the licence");
            Check(!CsiProMax.Settings.AgentSettings.Upgraded(new CsiProMax.Settings.AgentSettings { KeepProgramOpenAfterRun = true }).KeepProgramOpenAfterRun, "a settings file with the old default still keeps the program open");
            Check(CsiProMax.Settings.AgentSettings.Upgraded(new CsiProMax.Settings.AgentSettings { KeepProgramOpenAfterRun = true, KeepProgramOpenChosen = true }).KeepProgramOpenAfterRun, "Keep open ticked by the engineer is lost");
            var saved = System.Text.Json.JsonSerializer.Deserialize<CsiProMax.Settings.AgentSettings>("{\"KeepProgramOpenAfterRun\":true}")!;
            Check(!CsiProMax.Settings.AgentSettings.Upgraded(saved).KeepProgramOpenAfterRun, "a settings.json saved before 2026-12-02 still keeps the program open");
            Check(CsiProMax.UI.SettingsLayout.Settings.TryGetValue("KeepProgramOpenAfterRun", out var tab) && tab == CsiProMax.UI.SettingsLayout.Runs, "the setting is not on the Runs tab");
            var root = SourceText.Root();
            var html = File.ReadAllText(Path.Combine(root, "src", "CsiProMax.Viewer", "viewer.html"));
            Check(html.Contains("id=\"rKeep\"", StringComparison.Ordinal) && html.Contains("keep_open: !!(q(d, \"#rKeep\")", StringComparison.Ordinal), "the Run form has no Keep open choice sent with the run");
            var view = File.ReadAllText(Path.Combine(root, "src", "CsiProMax.Assistant", "Panel", "Host", "ModelView.cs"));
            Check(view.Contains("keepOpen: keepOpen", StringComparison.Ordinal) && view.Contains("st.KeepProgramOpenAfterRun = kv; st.KeepProgramOpenChosen = true;", StringComparison.Ordinal), "the Engine does not pass or remember the Keep open choice");
            var run = File.ReadAllText(Path.Combine(root, "src", "CsiProMax.Assistant", "Tools", "EngineRun.cs"));
            Check(run.Contains("kept.Reveal()", StringComparison.Ordinal) && run.Contains("CloseKept();", StringComparison.Ordinal), "the run does not leave the program shown, or does not close it before the next run");
            var scratch = File.ReadAllText(Path.Combine(root, "src", "CsiProMax.Assistant", "Field", "ScratchProgram.cs"));
            var reveal = scratch[scratch.IndexOf("public bool Reveal()", StringComparison.Ordinal)..];
            Check(reveal[..reveal.IndexOf("public bool Running", StringComparison.Ordinal)].Contains("_watch?.Dispose()", StringComparison.Ordinal), "the program left open would still have its close question answered No");
            var field = File.ReadAllText(Path.Combine(root, "src", "CsiProMax.Assistant", "FieldTest.cs"));
            Check(field.Contains("keepOpen: true), keptOpen: true)", StringComparison.Ordinal) && field.Contains("the last run left open", StringComparison.Ordinal), "the field test does not check Keep open");
            var old = EngineRun.KeepOpenSetting;
            try
            {
                EngineRun.KeepOpenSetting = () => true;
                Check(EngineRun.Status(false)["keep_open"]?.GetValue<bool>() == true, "the Run form is not told the setting");
            }
            finally { EngineRun.KeepOpenSetting = old; }
        });
        yield return ("Ahmed 2026-11-27: the Options menu forms carry each program's items: Preferences (Dimensions/Tolerances, Graphics), Colors (Display, Output), Miscellaneous Options; colours stay with the model for ETABS and go into SAP2000's .s2k", () =>
        {
            Check(ProgramForms.OptionForms("etabs").Select(f => f.Table).SequenceEqual(["Preferences - Tolerance", "Preferences - Graphics", "Options - Colors - Display", "Options - Colors - Output", "Miscellaneous Options"]), "ETABS's Options forms");
            Check(ProgramForms.OptionForms("sap2000").Select(f => f.Table).SequenceEqual(["Preferences - Dimensional", "Options - Colors - Display", "Options - Colors - Output"]), "SAP2000's Options forms");
            foreach (var target in new[] { "etabs", "sap2000", "safe" })
                foreach (var f in ProgramForms.OptionForms(target))
                    Check(ProgramForms.Fields(target, f.Table).Count > 0, $"{target} has no items for {f.Table}");
            Check(ProgramForms.Fields("etabs", "Options - Colors - Display").Exists(f => f.Key == "ColorBeams" && f.Label == "Beams") && ProgramForms.Fields("etabs", "Preferences - Tolerance").Exists(f => f.Key == "MergeTol" && f.Label == "Auto Merge Tolerance"), "the Options items do not have readable names");
            Check(ProgramForms.Fields("sap2000", "Preferences - Dimensional").Exists(f => f.Key == "MergeTol" && f.Label == "Auto Merge Tolerance"), "SAP2000's tolerance names");
            Check(!ProgramOptions.HasDefinitionTable("etabs", "Options - Colors - Display") && ProgramOptions.HasDefinitionTable("sap2000", "Options - Colors - Display") && ProgramOptions.HasDefinitionTable("etabs", "Preferences - Tolerance"), "the colours are not kept for ETABS and written for SAP2000");
            var link = Frame();
            var forms = Run(link, "program_forms", new { });
            Check((forms["options"] as JsonArray)!.Count == 5, "program_forms does not list the Options forms");
            Run(link, "set_program_form", new { table = "Options - Colors - Display", values = new Dictionary<string, string> { ["Beams"] = "255" } });
            Check(link.Model.DefinitionTables!["Options - Colors - Display"].Single()["ColorBeams"] == "255", "the colour is not the table's row");
            link.Model.Target = "sap2000";
            Run(link, "set_program_form", new { table = "Preferences - Dimensional", values = new Dictionary<string, string> { ["MergeTol"] = "0.002" } });
            var text = CsiProMax.S2k.S2kWriter.Write(link.Model).Text;
            Check(text.Contains("TABLE:  \"PREFERENCES - DIMENSIONAL\"", StringComparison.Ordinal) && text.Contains("MergeTol=0.002", StringComparison.Ordinal), "the .s2k has no tolerance preferences");
            var read = CsiProMax.S2k.S2kReader.Read(text, "Extras").Model;
            Check(read.DefinitionTables?.GetValueOrDefault("Preferences - Dimensional")?.Single()["MergeTol"] == "0.002" && read.DefinitionTables?.GetValueOrDefault("Options - Colors - Display")?.Single()["ColorBeams"] is null, "the .s2k's preferences do not come back");
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            Check(html.Contains("\"m:oform:\" + i", StringComparison.Ordinal) && html.Contains("hmProgForm(+a.slice(6), \"options\")", StringComparison.Ordinal) && html.Contains("Assign ${word} Colors", StringComparison.Ordinal), "the Options menu does not open the forms");
        });
        yield return ("Ahmed 2026-11-27: Analyze > Set Load Cases to Run (ETABS 23.2, SAP2000 26.3, SAFE): the cases left out are kept, go into SAP2000's .s2k as RunCase=No and come back, and the Run sets the program's flags", () =>
        {
            var link = Frame();
            var cases = RunCases.List(link.Model);
            Check(cases.Count >= 2 && cases.All(c => c.Run), "every case should run until it is set not to: " + cases.Count);
            var off = cases[0].Name;
            var r = Run(link, "set_load_cases_to_run", new { not_run = new[] { off } });
            Check(!RunCases.Runs(link.Model, off) && RunCases.NotRun(link.Model).Count == 1 && r["not_run"]!.AsArray().Single()!.GetValue<string>() == off, "the case was not set not to run");
            var a = Run(link, "analysis_definitions", new { });
            Check(a["cases_to_run"]!.AsArray().Any(c => c!["name"]!.GetValue<string>() == off && !c["run"]!.GetValue<bool>()), "analysis_definitions does not show the case as not run");
            Refused(link, "set_load_cases_to_run", new { not_run = new[] { "NO SUCH CASE" } }, "no load case");
            link.Model.Target = "sap2000";
            var text = CsiProMax.S2k.S2kWriter.Write(link.Model, "a.s2k").Text;
            Check(text.Contains("RunCase=No", StringComparison.Ordinal) && text.Contains("RunCase=Yes", StringComparison.Ordinal), "the .s2k does not carry RunCase=No");
            var read = CsiProMax.S2k.S2kReader.Read(text, "Run").Model;
            Check(!RunCases.Runs(read, off) && RunCases.NotRun(read).Count == 1, "the .s2k's RunCase=No did not come back");
            link.Model.Target = "etabs";
            Run(link, "set_load_cases_to_run", new { all = true });
            Check(RunCases.NotRun(link.Model).Count == 0 && link.Model.Kept?.ContainsKey(RunCases.NotRunKept) != true, "Run All did not set every case to run");
            Run(link, "set_load_cases_to_run", new { all = false, run = new[] { off } });
            Check(RunCases.Runs(link.Model, off) && RunCases.NotRun(link.Model).Count == cases.Count - 1, "Do Not Run All then one case");
            Check(CsiTools.Every.Any(t => t.Name == "set_run_cases"), "no live tool sets the program's run flags");
            Check(File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Assistant", "Tools", "EngineRun.cs")).Contains("ctx.Tool(\"set_run_cases\"", StringComparison.Ordinal), "the Engine's Run does not set the cases to run");
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            Check(html.Contains("[\"Set Load Cases to Run...\", \"m:runCases\"]", StringComparison.Ordinal) && html.Contains("Run/Do Not Run Case", StringComparison.Ordinal) && html.Contains("Run/Do Not Run All", StringComparison.Ordinal), "the Analyze menu has no Set Load Cases to Run form");
        });
        yield return ("Ahmed 2026-11-27: each code's lateral load form is laid out in the programs' group boxes, and the Engine's forms are pictured for a side-by-side page", () =>
        {
            var asce = CsiProMax.Lateral.LateralCodes.Find("Seismic", "ASCE 7-16")!;
            string G(CsiProMax.Lateral.LateralCode c, string key) => CsiProMax.Lateral.LateralCodes.Group(c, c.Params.First(p => p.Key == key));
            Check(G(asce, "Dir") == "Direction and Eccentricity" && G(asce, "Period") == "Time Period" && G(asce, "TopStory") == "Story Range" && G(asce, "R") == "Factors" && G(asce, "Ss") == "Seismic Coefficients", "the ASCE 7-16 seismic groups");
            var wind = CsiProMax.Lateral.LateralCodes.Find("Wind", "ASCE 7-16")!;
            Check(G(wind, "Cpw") == "Exposure and Pressure Coefficients" && G(wind, "TopStory") == "Exposure Height" && G(wind, "ASCECase") == "Wind Case" && G(wind, "Kzt") == "Wind Coefficients", "the ASCE 7-16 wind groups");
            var listed = LateralTools.OfflineCodes(Frame().Model, "seismic", "ASCE 7-16");
            Check(listed.ToJsonString().Contains("\"group\":\"Seismic Coefficients\"", StringComparison.Ordinal), "lateral_codes gives no group: " + listed.ToJsonString()[..Math.Min(300, listed.ToJsonString().Length)]);
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            Check(html.Contains("`${code} ${word} Load Pattern`", StringComparison.Ordinal) && html.Contains("i.group || \"Parameters\"", StringComparison.Ordinal), "the lateral form is not titled and grouped as the programs'");
            Check(CsiProMax.Assistant.ModelerCheck.Script.Contains("#cpmform=", StringComparison.Ordinal), "the Modeler page cannot open one form for its picture");
            var dom = "<html><script type=\"application/json\" id=\"cpm-selfcheck\">{\"items\":[],\"forms\":[{\"path\":\"Define > Load Patterns...\",\"act\":\"m:patterns\",\"target\":\"sap2000\"}]}</script></html>";
            var forms = CsiProMax.Assistant.ModelerCheck.Forms(dom);
            Check(forms.Count == 1 && forms[0].Act == "m:patterns" && forms[0].Target == "sap2000", "the forms the check opened are not read back");
            Check(CsiProMax.Assistant.ReferenceForms.PathFor("sap2000", "Define > Frame Sections...").SequenceEqual(["Define", "Section Properties", "Frame Sections"]) && CsiProMax.Assistant.ReferenceForms.PathFor("etabs", "Define > Load Patterns...").SequenceEqual(["Define", "Load Patterns"]), "the program's menu path for an Engine form");
            Check(CsiProMax.Assistant.ReferenceForms.FileName("Define > Functions > Response Spectrum...") == "Define - Functions - Response Spectrum", "the picture's file name");
            Check(CsiProMax.Assistant.ReferenceData.Items.Any(i => i.Name.StartsWith("the program's own forms", StringComparison.Ordinal)), "the field test does not picture the program's own forms");
        });
        yield return ("Ahmed 2026-11-27: File > Open, Save As, Import and Export open Windows' own pickers straight away in the Engine's window, with no typed path", () =>
        {
            Check(CsiProMax.Host.FilePicker.Kind(System.Text.Json.Nodes.JsonNode.Parse("{\"kind\":\"save\"}")) == "save" && CsiProMax.Host.FilePicker.Kind(System.Text.Json.Nodes.JsonNode.Parse("{\"kind\":\"probe\"}")) == "probe" && CsiProMax.Host.FilePicker.Kind(null) == "open", "the picker kinds");
            Check(CsiProMax.Host.FilePicker.Filter(System.Text.Json.Nodes.JsonNode.Parse("{\"filter\":\"ETABS text file (*.e2k)|*.e2k\"}")) == "ETABS text file (*.e2k)|*.e2k" && CsiProMax.Host.FilePicker.Filter(System.Text.Json.Nodes.JsonNode.Parse("{\"filter\":\"broken\"}")) == "All files|*.*", "the picker filter");
            var view = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Assistant", "Panel", "Host", "ModelView.cs"));
            Check(view.Contains("path == \"pick\" ? PickAsync(body)", StringComparison.Ordinal), "the Engine's window does not answer the page's picker requests");
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var marker in new[] { "hostPick({kind: \"open\", title: \"Open Model\"", "hostPick({kind: \"save\", title: \"Save Model As\"", "title: \"Export SAP2000 .s2k Text File\"", "title: \"Export SAFE .f2k Text File\"", "title: \"Export Tables to Excel\"", "title: \"Import Tables from Excel\"" })
                Check(html.Contains(marker, StringComparison.Ordinal), "the page does not use Windows' picker for: " + marker);
        });
        yield return ("Ahmed 2026-11-27: the units at the bottom right are each program's own: the Units... button with U.S./Metric SI/Metric MKS Defaults, Consistent Units and the Units form, SAP2000's units drop-down of its 16 sets", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var marker in new[] { "<select id=\"unitsSap\"", "[\"U.S. Defaults\", () => setDispUnits(unitDefaults.us)]", "[\"Metric SI Defaults\"", "[\"Metric MKS Defaults\"", "[\"Consistent Units...\", consistentUnits]", "[\"Show Units Form...\", unitsForm]", "dialog(\"Consistent Units\"", "[\"Tonf\", \"cm\", \"C\"]]", "b.hidden = sap; s.hidden = !sap;" })
                Check(html.Contains(marker, StringComparison.Ordinal), "the units control lacks: " + marker);
            Check(CsiProMax.Assistant.ReferenceForms.PathFor("etabs", "Units > Consistent Units...").SequenceEqual([CsiProMax.Assistant.Etabs.MenuCommand.StatusBar, "Units...", "Consistent Units..."]), "the program's Consistent Units form is not opened from its status bar");
            Check(CsiProMax.Assistant.ReferenceForms.PathFor("safe", "Units > Show Units Form...")[0] == CsiProMax.Assistant.Etabs.MenuCommand.StatusBar, "SAFE's Units form is not opened from its status bar");
            Check(CsiProMax.Assistant.ModelerCheck.Script.Contains("the units at the bottom right, as ${target} has them", StringComparison.Ordinal), "the window check does not try the units control");
        });
        yield return ("Ahmed 2026-11-27: File > New Model is ETABS 23.2's own forms (Model Initialization, New Model Quick Templates, Grid Labels, Grid System Data, Story Data, each template's form) and every template builds", () =>
        {
            object Grids(string first, int n, double step) => Enumerable.Range(0, n).Select(i => new { label = first == "A" ? ((char)('A' + i)).ToString() : (i + 1).ToString(), at = i * step }).ToArray();
            var stories = new[] { new { name = "Story1", height = 3.5 }, new { name = "Story2", height = 3.0 }, new { name = "Story3", height = 3.0 }, new { name = "Story4", height = 3.0 } };
            var counts = new Dictionary<string, StructuralModel>();
            foreach (var kind in QuickTemplates.Kinds.Except(QuickTemplates.SafeOnly)) // SAFE's own: SafeKeptTests
            {
                var link = new OfflineEtabs();
                Run(link, "new_model", new
                {
                    title = "Q", template = kind, x_grids = Grids("A", 4, 8), y_grids = Grids("1", 4, 8), story_data = stories,
                    quick = new { left_edge = 0.3, right_edge = 0.3, top_edge = 0.3, bottom_edge = 0.3, slab_thickness = 0.2, column_size = 0.3, stiff_at_columns = true, drop_panels = true, drop_size = 3.0, drop_thickness = 0.35, dead_load = 1.0, live_load = 4.0, restraints = "fixed", diaphragm = "semi-rigid" },
                });
                var m = link.Model; counts[kind] = m;
                Check(m.Stories.Count == 5 && Math.Abs(m.Stories[1].Height - 3.5) < 1e-9, kind + ": the stories as Story Data has them");
                var text = E2kWriter.Write(m);
                Check(E2kReader.Read(text).Stories.Count == 5, kind + ": the .e2k reads back");
            }
            Check(counts["blank"].Grids.Count == 0 && counts["blank"].LineAssigns.Count == 0, "Blank: stories only");
            Check(counts["grid_only"].Grids.Count == 8 && counts["grid_only"].LineAssigns.Count == 0, "Grid Only: grid lines, nothing drawn");
            var flat = counts["flat_slab"];
            Check(flat.ShellSections.Exists(s => s.Lines[0].Contains("\"Drop\"")) && flat.ShellSections.Exists(s => s.Lines[0].Contains("\"Stiff\"")), "Flat Slab: drop panels and stiff slab at the columns");
            Check(flat.LineAssigns.Count == 16 * 4 && flat.PointAssigns.Count(p => p.Restraint == "UX UY UZ RX RY RZ") == 16, "Flat Slab: a column on every grid crossing, fixed at the bottom");
            Check(flat.AreaLoads.Count > 0 && flat.Diaphragms.Exists(d => d.Type == "SEMIRIGID"), "Flat Slab: its loads and a semi-rigid diaphragm");
            Check(flat.AreaAssigns.Any(a => flat.Area(a.Label) is { } o && o.PointNames.Select(n => flat.Points.Find(p => p.Name == n)!.X).Min() < -0.29), "Flat Slab: the overhang");
            Check(counts["flat_slab_perimeter_beams"].LineAssigns.Count(a => counts["flat_slab_perimeter_beams"].Line(a.Label)!.Kind == LineKind.Beam) == 12 * 4, "Perimeter beams on the outer grid lines only");
            Check(counts["waffle_slab"].ShellSections.Exists(s => s.Lines[0].Contains("\"Waffle\"")), "Waffle Slab: a waffle section");
            Check(counts["two_way_or_ribbed_slab"].ShellSections.Exists(s => s.Lines[0].Contains("\"Ribbed\"")), "Two Way or Ribbed Slab: ribbed by default");
            var deck = counts["steel_deck"];
            foreach (var name in QuickTemplates.SteelDeckSections) Check(deck.FrameSections.Exists(s => s.Name == name) || deck.ShellSections.Exists(s => s.Name == name), "Steel Deck: the form's section " + name);
            Check(deck.LineAssigns.Exists(a => a.Section == "A-CompBm"), "Steel Deck: secondary beams");
            var truss = counts["staggered_truss"];
            Check(truss.LineAssigns.Exists(a => a.Section == "A-TrWebW10" && truss.Line(a.Label)!.Kind == LineKind.Brace), "Staggered Truss: diagonals");
            Check(truss.LineAssigns.Count(a => a.Section == "A-LatCol") == 8 * 4, "Staggered Truss: columns at the two ends of every truss line");
            Check(counts["beam"].LineAssigns.Count == 3 && counts["beam"].PointAssigns.Count == 4, "SAP2000's Beam: one beam over the grid lines, restrained at each");
            Refused(new OfflineEtabs(), "new_model", new { title = "Q", template = "flat_slab", x_grids = Grids("A", 2, 8), y_grids = Grids("1", 2, 8), story_data = stories, quick = new { slab_thickness = 0.0 } }, "above 0");
            Refused(new OfflineEtabs(), "new_model", new { title = "Q", template = "staggered_truss", x_grids = Grids("A", 2, 8), y_grids = Grids("1", 2, 8), story_data = stories, quick = new { vierendeel_width = 20.0 } }, "wider");

            var html = Pack.ViewerHtml();
            foreach (var marker in new[] { "\"Model Initialization\"", "Use Saved User Default Settings", "Use Settings from a Model File...", "Use Built-in Settings With:", "Region for Default Materials", "Steel Section Database",
                         "\"New Model Quick Templates\"", "Uniform Grid Spacing", "Custom Grid Spacing", "Grid Labels...", "Edit Grid Data...", "Edit Story Data...", "\"Grid Labeling Options\"", "Beginning X ID", "Label Right to Left",
                         "\"Grid System Data\"", "Display Grid Data as Spacing", "\"Story Data\"", "Splice Height", "Structural Geometry and Properties for ", "Model Column Intersection as Stiff Slab", "Include Drop Panels",
                         "Post Tensioning", "Restraints at Bottom", "Floor Diaphragm Rigidity", "Vierendeel Panel Width", "First Bay has Truss at Top Level", "Special Moment Beams", "Transverse Beam", "Two Way or Ribbed Slab",
                         "New Model Initialization", "Initialize Model from Default Settings", "Storage Structures" })
                Check(html.Contains(marker, StringComparison.Ordinal), "New Model lacks: " + marker);
            Check(!html.Contains("Program the model is for", StringComparison.Ordinal), "New Model has no item the program's form lacks");
        });
        yield return ("Ahmed 2026-11-27: Set Display Options is the form read from ETABS 23.2 (Set View Options: General, Object Assignments, Other Assignments) and SAP2000 26.3 (Display Options: Object Options, General Options) on his PC, and every item has what it draws", () =>
        {
            var m = Seed.Etabs23();
            var line = m.LineAssigns.First(l => l.Section is not null);
            CsiProMax.Model.PropertyDefs.Put(line.Extra, "RELEASE", "\"M2I M3I M3J\"");
            CsiProMax.Model.PropertyDefs.Put(line.Extra, "ANG", "30");
            CsiProMax.Model.PropertyDefs.Put(line.Extra, "I3MOD", "0.35");
            CsiProMax.Model.PropertyDefs.Put(line.Extra, "LENGTHOFFI", "0.25");
            CsiProMax.Model.PropertyDefs.Put(line.Extra, "PIER", "\"P1\"");
            var floor = m.AreaAssigns.First(a => m.Areas.Exists(x => x.Label == a.Label && x.Kind == AreaKind.Floor));
            CsiProMax.Model.PropertyDefs.Put(floor.Extra, "OPENING", "\"Yes\"");
            var j = m.PointAssigns.FirstOrDefault() ?? new PointAssign { Point = m.Points[0].Name, Story = m.Stories[^1].Name };
            if (!m.PointAssigns.Contains(j)) m.PointAssigns.Add(j);
            j.Diaphragm = "D1";
            var a = CsiProMax.Assistant.Tools.Drawing.Assignments(m);
            var f = a["f"]![line.Label + "@" + line.Story]!;
            Check((string?)f["rel_i"] == "M2 M3" && (string?)f["rel_j"] == "M3", "the releases are not sent: " + f.ToJsonString());
            Check((double?)f["ang"] == 30 && (double?)f["mod"]!["I3MOD"] == 0.35 && (double?)f["off"]![0] == 0.25 && (string?)f["pier"] == "P1", "the local axis, modifier, offset or pier is not sent: " + f.ToJsonString());
            Check((string?)a["a"]![floor.Label + "@" + floor.Story]!["kind"] == "opening", "an area assigned as an opening is not sent as one");
            Check((string?)a["j"]![j.Point + "@" + j.Story]!["dia"] == "D1", "a joint's diaphragm is not sent");
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var marker in new[] { "title = \"Set View Options\"", "title = \"Display Options\"", "data-page=\"a\">Object Assignments</button>", "data-page=\"x\">Other Assignments</button>", "data-page=\"o\" class=\"on\">Object Options</button>", "data-page=\"g\">General Options</button>",
                "kb(\"opening\", \"Openings\")", "nv(\"floor,wall,ramp,opening\", \"Not in View\")", "cb(\"shrink\", \"Object Shrink\")", "cb(\"extrudeA\", \"Extrude Shells\")", "[\"fReleases\", \"End Releases\", \"rel\"]", "[\"fAxes\", \"Local Axes\", \"axes\"]", "cb(\"pierNames\", \"Labels\")",
                "cb(\"horizon\", \"Horizon\")", "Set to Default View Options", "Reset Form to Current Window Settings", "[\"story\", \"Stories\"]", "if (a.kind === \"opening\") {", "function drawAssigns(p, g, to, T)", "[\"opening\", \"Openings\", areas]" })
                Check(html.Contains(marker, StringComparison.Ordinal), "the display form lacks: " + marker);
            // Every assignment item shows something: a value the pack carries or the keywords it is about.
            Check(html.Contains("function asgText(item, o, s)", StringComparison.Ordinal) && html.Contains("texts(mid, fOn.map(it => asgText(it, f, s))", StringComparison.Ordinal), "the assignment items are not drawn");
        });
        yield return ("Ahmed 2026-11-27: a units change shows the whole model in the new units (stories, sections, materials, loads, tables) and it is saved in its own units, exactly as it was", () =>
        {
            static string Text(StructuralModel m) => string.Join("\n", E2kWriter.Write(m).Split('\n').Where(l => !l.StartsWith("$ File", StringComparison.Ordinal)));
            var m = Seed.Etabs23();
            m.LineLoads.Add(new LineLoad { Object = "B1", Story = m.Stories[^1].Name, Tokens = ["TYPE", "\"UNIFF\"", "DIR", "\"GRAV\"", "LC", "\"Dead\"", "FVAL", "10"] });
            m.PointLoads.Add(new PointLoad { Object = "1", Story = m.Stories[^1].Name, Tokens = ["TYPE", "\"FORCE\"", "LC", "\"Dead\"", "FX", "5", "MZ", "2"] });
            (m.DefinitionTables ??= [])["Deck Property Definitions"] = [new() { ["Name"] = "D1", ["SlabDepth"] = "0.1", ["DeckUnitWt"] = "0.11", ["Notes"] = "12" }];
            var before = Text(m);
            var mm = ModelUnits.Convert(m, new CsiProMax.Model.Units { Force = "N", Length = "mm", Temperature = "C" });
            Check(mm.Units.Length == "mm" && mm.Units.Force == "N", "the copy is not in N, mm");
            Check(Math.Abs(mm.Stories[1].Height - m.Stories[1].Height * 1000) < 1e-6, $"a story height {m.Stories[1].Height} m reads {mm.Stories[1].Height} mm");
            Check(Math.Abs(mm.Grids[1].Coordinate - m.Grids[1].Coordinate * 1000) < 1e-6 && Math.Abs(mm.Points[1].X - m.Points[1].X * 1000) < 1e-6, "grids and points are not in mm");
            Check(mm.FrameSections.Find(f => f.Name == "ConcCol")!.Number("D") == 375, "a 0.375 m column depth reads " + mm.FrameSections.Find(f => f.Name == "ConcCol")!.Number("D") + " mm");
            Check(Math.Abs(mm.Materials.Find(x => x.Name == "C30/37")!.Number("FC")!.Value - 30) < 1e-9, "fc 30000 kN/m2 reads " + mm.Materials.Find(x => x.Name == "C30/37")!.Number("FC") + " N/mm2");
            Check(Math.Abs(mm.Materials.Find(x => x.Name == "C30/37")!.Number("WEIGHTPERVOLUME")!.Value - 24.992619e-6) < 1e-12, "the unit weight is not in N/mm3");
            Check(mm.ShellSections.Find(x => x.Name == "Slab1")!.Number("SLABTHICKNESS") == 200, "a 0.2 m slab reads " + mm.ShellSections.Find(x => x.Name == "Slab1")!.Number("SLABTHICKNESS"));
            Check(E2kText.Value(mm.LineLoads[^1].Tokens, "FVAL") == "10", "a 10 kN/m line load reads " + E2kText.Value(mm.LineLoads[^1].Tokens, "FVAL") + " N/mm");
            Check(E2kText.Value(mm.PointLoads[^1].Tokens, "FX") == "5000" && E2kText.Value(mm.PointLoads[^1].Tokens, "MZ") == "2000000", "a point load of 5 kN and 2 kN-m does not read 5000 N and 2000000 N-mm");
            Check(mm.AreaLoads.Count == 0 || E2kText.Value(mm.AreaLoads[0].Tokens, "FVAL") == (double.Parse(E2kText.Value(m.AreaLoads[0].Tokens, "FVAL")!, System.Globalization.CultureInfo.InvariantCulture) * 0.001).ToString("G15", System.Globalization.CultureInfo.InvariantCulture), "an area load in kN/m2 does not read in N/mm2");
            var deck = mm.DefinitionTables!["Deck Property Definitions"][0];
            Check(deck["SlabDepth"] == "100" && deck["Notes"] == "12" && deck["Name"] == "D1", "a table's lengths are not in mm, or its words changed");
            Check(mm.Passthrough.SelectMany(r => r.Lines).Any(l => l.Contains("REBARDEFINITION  \"12\"  AREA  113.099995", StringComparison.Ordinal)), "the rebar sizes are not in mm2: " + string.Join(" | ", mm.Passthrough.SelectMany(r => r.Lines).Where(l => l.Contains("\"12\"", StringComparison.Ordinal))));
            var kip = ModelUnits.Convert(m, new CsiProMax.Model.Units { Force = "kip", Length = "ft", Temperature = "C" });
            var fahrenheit = ModelUnits.Convert(m, new CsiProMax.Model.Units { Force = "kip", Length = "ft", Temperature = "F" });
            Check(Math.Abs(fahrenheit.Materials.Find(x => x.Name == "S355")!.Number("A")!.Value - m.Materials.Find(x => x.Name == "S355")!.Number("A")!.Value * 5 / 9) < 1e-15, "the thermal coefficient per degree F is wrong");
            Check(Math.Abs(kip.Materials.Find(x => x.Name == "C30/37")!.Number("FC")!.Value - 30000 / 4.4482216152605 * 0.3048 * 0.3048) < 1e-6, "fc in kip/ft2 is wrong");
            Check(Text(ModelUnits.Convert(mm, m.Units)) == before && Text(ModelUnits.Convert(kip, m.Units)) == before, "the model is not the same after going to N, mm (or kip, ft) and back");
            Check(Text(m) == before, "converting changed the model it was given");
            // The Modeler: shown in mm, saved in m, back to m exactly.
            var o = new OfflineEtabs(ModelFile.FromJson(ModelFile.ToJson(m)));
            o.ShowIn(new CsiProMax.Model.Units { Force = "kN", Length = "mm", Temperature = "C" });
            Check(o.Model.Units.Length == "mm" && o.SavedUnits is { Length: "M" } && Math.Abs(o.Model.Stories[1].Height - m.Stories[1].Height * 1000) < 1e-6, "the Modeler does not show its model in mm with its own units kept");
            Check(Text(o.ForSave) == before, "the Modeler does not save its model in its own units");
            o.ShowIn(null);
            Check(o.SavedUnits is null && Text(o.Model) == before, "back to its own units the model is not as it was");
            var tools = HandModel.Tools;
            Check(tools.ContainsKey("set_display_units") && tools["set_display_units"].Ask == Ask.Never, "the window cannot change the units shown (set_display_units)");
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var marker in new[] { "hmRun(\"set_display_units\"", "function convertTables(tables, from, to)", "!engine.unitsOnly", "man.saved_units" })
                Check(html.Contains(marker, StringComparison.Ordinal), "the page does not show everything in the new units: " + marker);
        });
        yield return ("Ahmed 2026-11-27: Design > View/Revise Overwrites is each code's overwrite table of the program (ETABS 23.2, SAP2000 26.3), the selected frames' rows; SAP2000's go into its .s2k and come back", () =>
        {
            Check(ProgramForms.OverwriteTables("etabs", "steel", "AISC 360-16").SequenceEqual(["Steel Frame Design Overwrites - AISC 360-16"]), "ETABS's steel overwrites: " + string.Join(", ", ProgramForms.OverwriteTables("etabs", "steel", "AISC 360-16")));
            Check(ProgramForms.OverwriteTables("etabs", "concrete", "ACI 318-19").SequenceEqual(["Concrete Beam Overwrites - ACI 318-19", "Concrete Column Overwrites - ACI 318-19"]), "ETABS's concrete beam and column overwrites");
            Check(ProgramForms.OverwriteTables("sap2000", "steel", "AISC 360-16").SequenceEqual(["Overwrites - Steel Design - AISC 360-16"]) && ProgramForms.OverwriteTables("sap2000", "concrete", "ACI 318-19").Count == 1, "SAP2000's overwrites");
            Check(ProgramForms.OverwriteTables("etabs", "slab", "ACI 318-19").SequenceEqual([ProgramForms.SlabOverwrites]), "ETABS's slab overwrites");
            Check(AssignTables.Tables["Steel Frame Design Overwrites - AISC 360-16"].Fields.Any(f => f.Key == "Fy") && !AssignTables.Tables["Steel Frame Design Overwrites - AISC 360-16"].Fields.Any(f => f.Key is "Story" or "Label" or "UniqueName"), "the overwrite fields are not ETABS's, without the object's key");
            Check(AssignTables.Tables[ProgramForms.SlabOverwrites].Kind == "area" && !AssignTables.Tables["Overwrites - Steel Design - AISC 360-16"].Fields.Any(f => f.Key == "Frame"), "the slab table is for areas, SAP2000's without Frame");
            Check(ProgramOptions.HasAssignTable("etabs", "Concrete Beam Overwrites - ACI 318-19") && !ProgramOptions.HasAssignTable("etabs", "Overwrites - Steel Design - AISC 360-16") && ProgramOptions.HasAssignTable("sap2000", "Overwrites - Steel Design - AISC 360-16") && !ProgramOptions.HasAssignTable("sap2000", "Concrete Beam Overwrites - ACI 318-19"), "each program takes only its own overwrite tables");
            var link = Frame();
            var forms = Run(link, "program_forms", new { });
            var steel = (forms["designs"] as JsonArray)!.First(d => d!["design"]!.GetValue<string>() == "steel")!;
            Check((steel["overwrites"] as JsonArray)!.Single()!.GetValue<string>() == "Steel Frame Design Overwrites - " + ProgramForms.Code(link.Model, "steel"), "program_forms does not name the code's overwrite table");
            var defs = Run(link, "property_definitions", new { });
            var listed = (defs["assign_tables"] as JsonObject)!.Select(t => t.Key).Where(ProgramForms.IsOverwrite).ToList();
            Check(listed.Contains("Steel Frame Design Overwrites - " + ProgramForms.Code(link.Model, "steel")) && listed.Count < 12, "property_definitions lists other codes' overwrite tables: " + listed.Count);
            var b = link.Model.LineAssigns.First(x => link.Model.Line(x.Label)?.Kind == LineKind.Beam);
            var obj = b.Label + "@" + b.Story;
            var concrete = ProgramForms.OverwriteTables("etabs", "concrete", ProgramForms.Code(link.Model, "concrete") is { Length: > 0 } c ? c : ProgramForms.Codes("etabs", "concrete")[0])[0];
            Run(link, "assign_frame_data", new { objects = new[] { obj }, tables = new Dictionary<string, object> { [concrete] = new[] { new Dictionary<string, string> { ["LLRF"] = "0.8" } } } });
            Check(AssignTables.Row(b, concrete)["LLRF"] == "0.8" && AssignTables.Rows(link.Model)[concrete].Single()["Story"] == b.Story, "the beam's overwrite is not its row of ETABS's table");
            // SAP2000: its own table, a row per frame, through the .s2k and back.
            link.Model.Target = "sap2000";
            Run(link, "assign_frame_data", new { objects = new[] { obj }, tables = new Dictionary<string, object> { ["Overwrites - Steel Design - AISC 360-16"] = new[] { new Dictionary<string, string> { ["Fy"] = "345000" } } } });
            var text = CsiProMax.S2k.S2kWriter.Write(link.Model).Text;
            Check(text.Contains("TABLE:  \"OVERWRITES - STEEL DESIGN - AISC 360-16\"", StringComparison.Ordinal) && text.Contains("Fy=345000", StringComparison.Ordinal), "the .s2k has no steel overwrites");
            var read = CsiProMax.S2k.S2kReader.Read(text, "Extras").Model;
            Check(read.LineAssigns.Any(x => AssignTables.Row(x, "Overwrites - Steel Design - AISC 360-16").GetValueOrDefault("Fy") == "345000"), "the .s2k's overwrites do not come back");
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            Check(html.Contains("\"View/Revise Overwrites...\", \"m:over:\" + d.design", StringComparison.Ordinal) && html.Contains("async function hmOverwrites(kind)", StringComparison.Ordinal), "the Design menu has no View/Revise Overwrites");
        });
        yield return ("Ahmed 2026-11-27: Design > Shear Wall Design > View/Revise Pier and Spandrel Overwrites are ETABS's tables of the code, a row per story of each label, put into ETABS by label and story", () =>
        {
            Check(ProgramForms.OverwriteTables("etabs", "shear_wall", "ACI 318-19").SequenceEqual(["Shear Wall Pier Design Overwrites - ACI 318-19", "Shear Wall Spandrel Design Overwrites - ACI 318-19"]), "ETABS's pier and spandrel overwrites: " + string.Join(", ", ProgramForms.OverwriteTables("etabs", "shear_wall", "ACI 318-19")));
            var pier = DefineTables.Tables["Shear Wall Pier Design Overwrites - ACI 318-19"];
            Check(pier[0].Key == "Pier" && pier.Any(f => f.Key == "Story") && pier.Any(f => f.Key == "LLRF"), "the pier table is not by label with ETABS's items");
            Check(CsiProMax.Assistant.Etabs.ModelerTables.KeyOf("Shear Wall Pier Design Overwrites - ACI 318-19") == "Pier|Story" && CsiProMax.Assistant.Etabs.ModelerTables.KeyOf("Shear Wall Spandrel Design Overwrites - ACI 318-19") == "Spandrel|Story", "the overwrites do not go into ETABS by label and story");
            Check(ProgramOptions.HasDefinitionTable("etabs", "Shear Wall Pier Design Overwrites - ACI 318-19") && !ProgramOptions.HasDefinitionTable("sap2000", "Shear Wall Pier Design Overwrites - ACI 318-19"), "the pier overwrites are ETABS's only");
            var link = Frame();
            var code = ProgramForms.Code(link.Model, "shear_wall") is { Length: > 0 } c ? c : ProgramForms.Codes("etabs", "shear_wall")[0];
            var table = ProgramForms.OverwriteTables("etabs", "shear_wall", code)[0];
            var story = link.Model.Stories.Last().Name;
            Run(link, "define_table_rows", new { table, name = "P1", rows = new[] { new Dictionary<string, string> { ["Story"] = story, ["LLRF"] = "0.9" } } });
            Check(link.Model.DefinitionTables![table].Single()["Pier"] == "P1" && link.Model.DefinitionTables[table].Single()["LLRF"] == "0.9", "the pier's overwrite is not its row");
            var dd = Run(link, "definition_data", new { });
            var walls = (dd["tables"] as JsonObject)!.Select(t => t.Key).Where(ProgramForms.IsWallOverwrite).ToList();
            Check(walls.Count == 2 && walls.Contains(table), "definition_data lists other codes' wall overwrites: " + string.Join(", ", walls));
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            Check(html.Contains("\"View/Revise Pier Overwrites...\"", StringComparison.Ordinal) && html.Contains("\"View/Revise Spandrel Overwrites...\"", StringComparison.Ordinal), "the Shear Wall Design menu has no pier and spandrel overwrites");
        });
        yield return ("Ahmed 2026-11-27: Releases/Partial Fixity springs and Insertion Point's mirror and joint offsets, as ETABS's tables and SAP2000's .s2k", () =>
        {
            var link = Frame();
            var b = link.Model.LineAssigns.First(x => link.Model.Line(x.Label)?.Kind == LineKind.Beam);
            var obj = b.Label + "@" + b.Story;
            Refused(link, "assign_frame_data", new { objects = new[] { obj }, partial_fixity = new Dictionary<string, double> { ["M3I"] = 5000 } }, "needs its release");
            Run(link, "assign_frame_data", new { objects = new[] { obj }, release_i = new[] { "M3" }, release_j = new[] { "M3" }, partial_fixity = new Dictionary<string, double> { ["M3I"] = 5000, ["M3J"] = 4000 } });
            Check(PropertyDefs.PartialFixity(b)["M3I"] == 5000 && AssignTables.Row(b, AssignTables.PartialFixity)["M3JSpring"] == "4000", "the springs are not ETABS's table row");
            Refused(link, "assign_frame_data", new { objects = new[] { obj }, partial_fixity = new Dictionary<string, double> { ["X3I"] = 1 } }, "no partial fixity");
            Run(link, "assign_frame_data", new { objects = new[] { obj }, tables = new Dictionary<string, object[]> { [AssignTables.Insertion] = [new Dictionary<string, string> { ["Mirror2"] = "Yes", ["OffsetCSys"] = "Global", ["ZI"] = "0.05" }] } });
            link.Model.Target = "sap2000";
            var text = CsiProMax.S2k.S2kWriter.Write(link.Model, "a.s2k").Text;
            Check(text.Contains("FRAME RELEASE ASSIGNMENTS 2 - PARTIAL FIXITY", StringComparison.Ordinal) && !text.Contains("PartialFix", StringComparison.Ordinal) && !text.Contains("V2I=0", StringComparison.Ordinal) && text.Contains("Mirror2=Yes", StringComparison.Ordinal) && text.Contains("JtOffsetZI=0.05", StringComparison.Ordinal), "the .s2k does not carry them");
            var read = CsiProMax.S2k.S2kReader.Read(text, "Extras").Model;
            var rb = read.LineAssigns.First(x => x.Label == b.Label && x.Story == b.Story);
            Check(PropertyDefs.PartialFixity(rb).GetValueOrDefault("M3J") == 4000 && AssignTables.Row(rb, AssignTables.Insertion).GetValueOrDefault("Mirror2") == "Yes" && AssignTables.Row(rb, AssignTables.Insertion).GetValueOrDefault("ZI") == "0.05", "the .s2k's springs or insertion point did not come back");
            link.Model.Target = "etabs";
            Run(link, "assign_frame_data", new { objects = new[] { obj }, release_j = Array.Empty<string>() });
            Check(!PropertyDefs.PartialFixity(b).ContainsKey("M3J") && PropertyDefs.PartialFixity(b).ContainsKey("M3I"), "taking a release off did not take its spring");
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var marker in new[] { "Frame Partial Fixity Springs", "Mirror about Local 2 Axis", "Frame Joint Offsets to Cardinal Point", "Do not transform frame stiffness for offsets from centroid" })
                Check(html.Contains(marker, StringComparison.Ordinal), "the page has no " + marker);
        });
        yield return ("Ahmed 2026-11-27: the Analyze and Design forms carry the program's own items (ETABS 23.2, SAP2000 26.3): design codes, each code's preferences, active DOF; kept as the program's table rows, the code in the .e2k", () =>
        {
            Check(ProgramForms.Codes("etabs", "steel").Contains("AISC 360-16") && ProgramForms.Codes("etabs", "concrete").Contains("ACI 318-19") && ProgramForms.Codes("etabs", "shear_wall").Contains("ACI 318-19"), "ETABS's design codes: " + string.Join(", ", ProgramForms.Codes("etabs", "steel")));
            Check(ProgramForms.Codes("sap2000", "steel").Contains("AISC 360-16") && ProgramForms.Codes("sap2000", "concrete").Contains("Eurocode 2-2004"), "SAP2000's design codes: " + string.Join(", ", ProgramForms.Codes("sap2000", "concrete")));
            Check(ProgramForms.Fields("etabs", "Steel Frame Design Preferences - AISC 360-16").Exists(f => f.Key == "PatLLF" && f.Label == "Pattern Live Load Factor"), "the steel preferences do not have ETABS's item names");
            Check(ProgramForms.Designs("safe").Single().Kind == "slab" && ProgramForms.AnalysisForms("etabs")[0].Table == "Analysis Options - Active Degrees of Freedom" && ProgramForms.AnalysisForms("sap2000").Any(f => f.Table == "Active Degrees of Freedom"), "the designs and Analyze forms per program");
            Check(CsiProMax.Assistant.Etabs.ModelerTables.KeyOf("Steel Frame Design Preferences - AISC 360-16") == "" && ProgramOptions.HasDefinitionTable("etabs", "Analysis Options - SAPFire Options") && !ProgramOptions.HasDefinitionTable("etabs", "Preferences - Steel Design - AISC 360-16"), "a form's table goes into its own program as one row");
            var link = Frame();
            Check(ProgramForms.Code(link.Model, "steel") == "AISC 360-16", "the template's steel code from the .e2k: " + ProgramForms.Code(link.Model, "steel"));
            var forms = Run(link, "program_forms", new { });
            Check((forms["designs"] as JsonArray)!.Count == ProgramForms.Designs("etabs").Count && (forms["analysis"] as JsonArray)!.Count == ProgramForms.AnalysisForms("etabs").Count, "program_forms lists every design and Analyze form");
            Run(link, "set_program_form", new { design = "steel", code = "EN 1993-1-1-2005", table = "Steel Frame Design Preferences - EN 1993-1-1-2005", values = new Dictionary<string, string> { ["Pattern Live Load Factor"] = "0.8" } });
            Check(ProgramForms.Code(link.Model, "steel") == "EN 1993-1-1-2005", "the code did not change");
            var e2k = CsiProMax.E2k.E2kWriter.Write(link.Model);
            Check(e2k.Contains("STEELPREFERENCE  CODE  \"EN 1993-1-1:2005/A1:2014\"", StringComparison.Ordinal) && !e2k.Contains("STEELPREFERENCE  CODE \"AISC 360-16\"", StringComparison.Ordinal), "the .e2k does not carry the new steel code");
            Check(link.Model.DefinitionTables!["Steel Frame Design Preferences - EN 1993-1-1-2005"].Single()["PatLLF"] == "0.8", "the preference is not the table's row");
            var one = Run(link, "program_forms", new { design = "steel" });
            Check(((one["items"] as JsonArray)!.First(i => i!["field"]!.GetValue<string>() == "PatLLF"))!["value"]!.GetValue<string>() == "0.8", "the form does not show the value set");
            Run(link, "set_program_form", new { table = "Steel Frame Design Preferences - EN 1993-1-1-2005", values = new Dictionary<string, string> { ["PatLLF"] = "" } });
            Check(!link.Model.DefinitionTables!.ContainsKey("Steel Frame Design Preferences - EN 1993-1-1-2005"), "a blank value did not go back to the program's default");
            Refused(link, "set_program_form", new { table = "Steel Frame Design Preferences - AISC 360-16", values = new Dictionary<string, string> { ["Nope"] = "1" } }, "no item");
            Refused(link, "set_program_form", new { design = "steel", code = "AISC 999" }, "no code");
            Refused(link, "set_program_form", new { table = "Preferences - Steel Design - AISC 360-16", values = new Dictionary<string, string> { ["PatLLF"] = "1" } }, "no form");
            var back = ModelFile.FromJson(ModelFile.ToJson(link.Model));
            Check(ProgramForms.Code(back, "steel") == "EN 1993-1-1-2005", "the code is not kept in the .cpm");
            // SAP2000: the preference tables are its .s2k's own, read back as they were written.
            var sap = Frame();
            sap.Model.Target = "sap2000";
            Run(sap, "set_program_form", new { design = "concrete", code = "ACI 318-19", table = "Preferences - Concrete Design - ACI 318-19", values = new Dictionary<string, string> { ["PatLLF"] = "0.7" } });
            Run(sap, "set_program_form", new { table = "Active Degrees of Freedom", values = new Dictionary<string, string> { ["RZ"] = "No" } });
            var text = CsiProMax.S2k.S2kWriter.Write(sap.Model, "a.s2k").Text;
            Check(text.Contains("TABLE:  \"PREFERENCES - CONCRETE DESIGN - ACI 318-19\"", StringComparison.Ordinal) && text.Contains("TABLE:  \"ACTIVE DEGREES OF FREEDOM\"", StringComparison.Ordinal), "the .s2k has no preference or DOF table");
            var read = CsiProMax.S2k.S2kReader.Read(text, "Extras").Model;
            Check(read.DefinitionTables?.GetValueOrDefault("Preferences - Concrete Design - ACI 318-19")?.Single().GetValueOrDefault("PatLLF") == "0.7" && read.DefinitionTables?.GetValueOrDefault("Active Degrees of Freedom")?.Single().GetValueOrDefault("RZ") == "No", "the .s2k's forms did not come back");
            Check(ProgramForms.Code(sap.Model, "concrete") == "ACI 318-19", "SAP2000's code is not kept");
            var engine = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Assistant", "Tools", "EngineRun.cs"));
            Check(engine.Contains("ctx.Tool(\"design_codes\"", StringComparison.Ordinal), "SAP2000's codes are not set before its design");
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var marker in new[] { "async function hmPrefs(kind, code, changed)", "\"View/Revise Preferences...\"", "Set To Default Values", "Reset To Previous Values", "Fast DOFs", "\"m:pform:\" + i", "Preferences for ${code}" })
                Check(html.Contains(marker, StringComparison.Ordinal), "the page has no " + marker);
        });
        yield return ("Ahmed 2026-11-27: Run asks Analyze only / Analyze and Design / Design only, opens the design types only for a design, and the job counts as closed only when the program's process has ended", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            var run = html[html.IndexOf("async function engineRun(mode", StringComparison.Ordinal)..html.IndexOf("async function engineStart(ask)", StringComparison.Ordinal)];
            foreach (var marker in new[] { "> Analyze only</label>", "> Analyze and Design</label>", "> Design only</label>", "Select All", "Clear All", "x.disabled = m === \"a\"", "analyse: m !== \"d\"", "Tick at least one design to run." })
                Check(run.Contains(marker, StringComparison.Ordinal), "the Run form has no " + marker);
            var engine = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Assistant", "Tools", "EngineRun.cs"));
            Check(engine.Contains("var ended = Ended(window);", StringComparison.Ordinal) && engine.Contains("[\"closed\"] = _closed", StringComparison.Ordinal) && engine.Contains("did not end after the job", StringComparison.Ordinal), "the Run does not check that the program's process ended");
            Check(EngineRun.Status(false)["closed"] is not null, "the Run's status does not say whether the program closed");
            var field = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Assistant", "FieldTest.cs"));
            Check(field.Contains("Run Analysis and Design with one chosen design does both in one job, only that design, and closes the program", StringComparison.Ordinal) && field.Contains("status[\"closed\"]?.GetValue<bool>() == true", StringComparison.Ordinal), "the field test does not check Ahmed's Run and that the program closed");
        });
        yield return ("extras: CSI ProMax Engine's Run writes the model for its program beside the model, says plainly when the program is not on this PC, and never touches the model's own file (Ahmed 2026-11-26)", () =>
        {
            var link = Frame();
            var folder = Path.Combine(Path.GetTempPath(), "cpm-engine-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var own = link.SaveAs(Path.Combine(folder, "Tower.e2k"));
                var revision = link.Revision;
                Check(Path.GetDirectoryName(EngineRun.RunFolder(link)) == Path.GetDirectoryName(own) && EngineRun.RunFolder(link).EndsWith(" run", StringComparison.Ordinal), "the run's folder is not beside the model: " + EngineRun.RunFolder(link));
                var written = link.WriteForRun(Path.Combine(folder, "run", "Tower.e2k"));
                Check(File.Exists(written) && written.EndsWith(".e2k", StringComparison.Ordinal), "the ETABS model was not written for the run: " + written);
                Check(link.Path == own && link.Revision == revision && !link.Unsaved, "writing for the run changed the model's own file or revision");
                link.Model.Target = "sap2000";
                var s2k = link.WriteForRun(Path.Combine(folder, "run2", "Tower.e2k"));
                Check(s2k.EndsWith(".s2k", StringComparison.Ordinal) && File.Exists(s2k), "a SAP2000 model is not run from its .s2k: " + s2k);
                var answer = EngineRun.Start(link, false, _ => Path.Combine(folder, "nothing-here.dll"));
                Check(answer["ok"]!.GetValue<bool>() == false && answer["error"]!.GetValue<string>().Contains("SAP2000 is not installed on this PC", StringComparison.Ordinal), "no program on the PC is not said plainly: " + answer.ToJsonString());
                Check(EngineRun.Status(false)["running"]!.GetValue<bool>() == false, "a run that could not start says it is running");
                var view = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Assistant", "Panel", "Host", "ModelView.cs"));
                Check(view.Contains("path == \"run\" ? RunAsync(body)") && view.Contains("EngineRun.Start(offline, design)"), "the Engine window cannot start a run");
                var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
                Check(html.Contains("[\"Run Analysis...\", \"eng:run\", \"F5\"]") && html.Contains("async function engineRun(mode"), "Analyze > Run Analysis is not in the Engine");
                var scratch = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Assistant", "Field", "ScratchProgram.cs"));
                Check(scratch.Contains("_app.Hide();"), "the program is not hidden while it runs");
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });
        yield return ("extras: Edit > Model Text keeps them, and Undo in the Modeler window takes one back", () =>
        {
            var link = Frame(); link.Model.Target = ProgramOptions.Sap2000; // SAP2000's own (Ahmed 2026-12-05: an ETABS model takes none)
            HandModel.Reset();
            JsonObject Do(object request) => HandModel.Handle(link, JsonDocument.Parse(JsonSerializer.Serialize(request)).RootElement);
            Check(Do(new { tool = "define_constraint", args = new { name = "C1", type = "Rod" } })["ok"]!.GetValue<bool>(), "defined through the window");
            Do(new { undo = true });
            Check(link.Model.Extras is null || link.Model.Extras.Constraints.Count == 0, "Undo took it back");
            Run(link, "define_constraint", new { name = "C2", type = "Beam" });
            var text = (JsonObject)ModelTextTools.All.Single(x => x.Name == "model_text").Run(JsonDocument.Parse("""{"section":"LOAD PATTERNS"}""").RootElement, link);
            ModelTextTools.All.Single(x => x.Name == "edit_model_text").Run(JsonDocument.Parse(JsonSerializer.Serialize(new { section = "LOAD PATTERNS", text = text["text"]!.GetValue<string>() })).RootElement, link);
            Check(link.Model.Extras?.Constraints.Single().Name == "C2", "Model Text kept the constraint");
        });

        yield return ("extras: ETABS forms show their numbers in ETABS's Display Units (U.S. set, Options > Display Units pictures, 2026-12-14)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var unit in new[] { "mass: [\"lb\", \"ft\", 1, -1, \"lb-s²/ft\"", "massLen: [\"lb\", \"ft\", 1, -2, \"lb-s²/ft²\"", "massArea: [\"lb\", \"ft\", 1, -3, \"lb-s²/ft³\"",
                "massVol: [\"lb\", \"ft\", 1, -4, \"lb-s²/ft⁴\"", "weightArea: [\"lb\", \"ft\", 1, -2, \"lb/ft²\"", "weightVol: [\"lb\", \"ft\", 1, -3, \"lb/ft³\"",
                "rotInertia: [\"kip\", \"ft\", 1, 1, \"kip-ft-s²\"", "displ: [\"lb\", \"in\", 0, 1, \"in\"", "stress: [\"lb\", \"in\", 1, -2, \"lb/in²\"",
                "transStiff: [\"kip\", \"in\", 1, -1, \"kip/in\"", "rotStiff: [\"kip\", \"in\", 1, 1, \"kip-in/rad\"", "stiffLen: [\"kip\", \"in\", 1, -2, \"kip/in/in\"" })
                Check(html.Contains(unit, StringComparison.Ordinal), "the display units lack " + unit);
            foreach (var use in new[] { "const DW = etDU(\"weightVol\"), DS = etDU(\"stress\")", "etDU(id === \"dk7\" ? \"weightArea\" : id === \"dk10\" ? \"stress\" : \"secLen\")",
                "const DU = [etDU(\"mass\"), etDU(\"mass\"), etDU(\"rotInertia\")", "etDU(\"displ\").back(+v[i])", "etDU(/^[PV]/.test(r) ? \"transStiff\" : \"rotStiff\")",
                "const DL = etDU(\"secLen\")", "const DM = etDU(shell ? \"massArea\" : \"massLen\")", "etDU(\"stiffLen\")", "<legend>${shell ? \"Shell Mass/Area\" : \"Frame Mass/Length\"}</legend>" })
                Check(html.Contains(use, StringComparison.Ordinal), "a form does not use the display units: " + use);
            Check(html.Contains("const us = program === \"etabs\" && F[u.f] && L[u.l];", StringComparison.Ordinal), "the U.S. display units are not kept to ETABS models in U.S. units");
        });

        yield return ("extras: ETABS Select and Deselect have Poly, Intersecting Poly and Coordinate Specification as pictured (Select 01, 02, 05)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "[\"Pointer/Window\", \"t:select\"], [\"Poly\", t(\"poly\"), de ? \"\" : \"Shift+Ctrl+O\"], [\"Intersecting Poly\", t(\"ipoly\"), de ? \"\" : \"Shift+Ctrl+P\"], [\"Intersecting Line\"",
                "[\"Coordinate Specification\", [[\"Click Joint in XY Plane\", t(\"cxy\")], [\"Click Joint in XZ Plane\", t(\"cxz\")], [\"Click Joint in YZ Plane\", t(\"cyz\")]]]",
                "function etsPolyEnd(p)", "function etsCoordClick(p, x, y)", "if (d.act === \"spoly\") { if (!d.moved) etsPolyClick(p, x, y); return; }" })
                Check(html.Contains(part, StringComparison.Ordinal), "the Select menu lacks " + part);
        });

        yield return ("extras: ETABS Display forms follow the recount (plugins, named displays, pattern order, force values, shell load directions)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "[\"#epMod\", \"#epDel\"].forEach(s => { q(d, s).disabled = none || !picked || !!(list[at] || {}).own; });", "q(d, \"#ndC\").disabled = q(d, \"#ndD\").disabled = !list.length;",
                "pats.slice().sort((a, b) => a.localeCompare(b))", "res.values = res.fValues = q(d, \"#dVals\").checked;", "d.querySelectorAll(\"[data-dir]\").forEach(s => {" })
                Check(html.Contains(part, StringComparison.Ordinal), "a Display form lacks " + part);
        });

        yield return ("extras: ETABS Automatic Tabular Output forms as pictured (Analyze 10-13) and written after a run", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "dialog(\"Automatic Tabular Output After Analysis Is Complete\",", "${rb(\"none\", \"No Output\")}${rb(\"xml\", \"XML Output File\")}${rb(\"excel\", \"Microsoft Excel Output File\")}${rb(\"access\", \"Microsoft Access Output File\")}",
                "<legend>Files To Be Saved After Analysis</legend>", "<button id=\"atAdd\">Add New File...</button><button id=\"atMod\">Modify/Show File...</button><button id=\"atDel\">Delete</button>",
                "dialog(\"Data For Automatic Tabular Output After Analysis Is Complete\",", "<button id=\"afD\">Set to Default</button>", "opts([\"None\", ...sets], f ? f.set : \"None\")",
                "q(d, \"#rcTab\").onclick = () => etnAutoTab(", "if (!(mon.report && !mon.report.ok)) etnAutoTabWrite();" })
                Check(html.Contains(part, StringComparison.Ordinal), "Automatic Tabular Output lacks " + part);
        });

        yield return ("extras: ETABS Edit > Interactive Database as pictured (Choose Tables for Interactive Editing, the editing window and its menus, Import Options - Interactive Editing)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "if (ed) q(d, \".dt b\").textContent = \"Choose Tables for Interactive Editing\";", "Show All Fields</label><label><input type=\"checkbox\" id=\"ctExp\">Expose All Input Tables</label>", "Click the OK button to interactively edit the selected tables",
                "[\"Select Load Patterns...\", pickPats], 0, [\"Show Named Set...\"", "\"Interactive Database Editing - \" + cur.name", "<button id=\"idUndo\" style=\"min-width:110px\">Undo Last Apply</button><button id=\"idApply\" style=\"min-width:110px\">Apply to Model</button><button id=\"idDone\" style=\"min-width:110px\">Done</button>",
                "[\"Apply to Model\", cmd.apply", "[\"Done (Close and Return to Model)\", cmd.done, true, null, \"Ctrl+Q\"]", "[\"Send Table to Excel\", cmd.send, true, null, \"Ctrl+E\"]", "[\"Retrieve Table from Excel\", cmd.retrieve, !!cur.excel, null, \"Ctrl+L\"]", "[\"Cancel Table in Excel\", cmd.cancelXl, !!cur.excel]",
                "\"Can't Undo\"", "[\"Paste Append\", cmd.pasteAppend, true, null, \"Ctrl+J\"]", "[\"Delete Row\", cmd.delRow, true, null, \"Ctrl+U\"]", "[\"Insert Blank Rows\", cmd.insRows, true, null, \"Ctrl+I\"]", "[\"Append Blank Rows\", cmd.appRows, true, null, \"Ctrl+P\"]", "[\"Move Row Up\", cmd.up]", "[\"Replace...\", cmd.replace, true, null, \"Ctrl+R\"]",
                "[\"Maximize (Toggle)\", cmd.max, true, null, \"Ctrl+M\"]", "[\"Goto Specified Row\", cmd.row, true, null, \"Ctrl+S\"]", "[\"Hide Selected Column\", cmd.hide, true, null, \"Ctrl+N\"]", "[\"Autofit Column\", cmd.autofit]", "[\"Field Description...\", cmd.field, true, null, \"Ctrl+D\"]", "[\"Drop Down List\", cmd.drop,",
                "[\"Overwrite Mode\", cmd.overwrite, true, () => eteIdbOpt.overwrite, \"Insert\"]", "[\"Highlight Table Changes\", cmd.highlight, true, () => eteIdbOpt.highlight, \"Ctrl+H\"]", "[\"Always Display Log After Import\", cmd.log, true, () => eteIdbOpt.log, \"Ctrl+G\"]", "[\"Advanced Import Options...\", cmd.adv, true, null, \"Ctrl+O\"]",
                "q(d, \".dt b\").textContent = \"Tabular Database Import Options - Interactive Editing\";", "<button data-pg=\"del\">Items Deleted from Database</button>", "Delete from model when model is unlocked", "Do not delete from model",
                "const j = await hmRun(\"import_tables_file\", args, true);", "hmPost({tool: \"model_tables\", args: {rows: names, ...eteIdbOwn()}})", "function eteIdb() { if (P) return eteIdbChoose();" })
                Check(html.Contains(part, StringComparison.Ordinal), "Interactive Database lacks " + part);
        });

        yield return ("extras: ETABS Edit, Options and Draw forms as the 2026-12-15 recount's pictures show them (Frame Object Type Options, Interactive Database toolbar, Named Units Sets, Color box, Database files, Quick Draw Area, New Wall Stack, User Mesh)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] {
                // Frame Object Type Options 1-6 and the Bezier picture: the midpoint box only for Straight and Circular.
                "const box = slab || t === \"Straight\" || t === \"Circular Curve\";", "q(d, \"#ctMF\").style.display = box ? \"\" : \"none\";",
                // Interactive Database Editing window and its File menu; Import Options 2's "Joins".
                "q(d, \"#idTools\").innerHTML = [[\"copy\", \"Copy\", \"&#128203;\"], [\"paste\", \"Paste\", \"&#128196;\"], [\"pasteInsert\", \"Paste Insert\", \"&#8689;\"], [\"pasteAppend\", \"Paste Append\", \"&#8690;\"], 0,",
                "[\"delRow\", \"Delete Row\", \"&#10007;\"], [\"appRows\", \"Append Blank Rows\", \"&#8863;\"], 0, [\"find\", \"Find\"", "[\"Apply to Model\", cmd.apply, true, null, \"Ctrl+A\"], 0, [\"Undo Last Apply\", cmd.undoApply, true]",
                "<legend>Joins and Structural Objects</legend>${rb(\"delObj\"",
                // Named Units Sets: five icons, no Name box on the form.
                "${ic(\"nuR\",", "${ic(\"nuS\",", "${ic(\"nuD\",", "${ic(\"nuO\",", "${ic(\"nuX\",",
                // Color picker.jpg: the Windows Color box from a swatch.
                "function winColorBox(hex, done)", "Basic colors:</div>", "Custom colors:</div>", "Define Custom Colors &gt;&gt;</button>", "Add to Custom Colors</button>", "Color|Solid", "winColorBox(b.value, h => { b.value = h; })",
                // Edit Format File / Write Table and Field Keys To XML: the Windows Open and Save As boxes.
                "etiOpen(\"Open\", [[\"xml files (*.xml)\", \"*.xml\"]])", "etfSaveAs(\"Save XML File As\", [[\"xml files (*.xml)\", \"xml\"]], \"Table and Field Keys\")",
                // Quick Draw Area Around Point: Trim at Slab Edges? Yes and editable; it reaches the tool.
                "<span>Trim at Slab Edges?</span><select id=\"exTr\">${opts([\"Yes\", \"No\"], edxS.qaTrim ? \"Yes\" : \"No\")}</select>", "qaTrim: true", "trim: edxS.qaTrim});",
                // New Wall Stack: preview toolbar, description pane, dimensions.
                "id=\"wsTB\"", "<b id=\"wsDT\">Name</b><div id=\"wsDD\">Item name</div>", "L = ${dim(\"L\")}", "T = ${dim(\"T\")}",
                // Import User Mesh: 3D, Plan; whole, in, out, window; the curved arrow.
                "[[\"3d\", \"<b>3D</b>\"],", "[\"win\", \"&#9635;\"], 0, [\"rot\", \"&#10226;\"]]" })
                Check(html.Contains(part, StringComparison.Ordinal), "the recount's forms lack " + part);
            Check(!html.Contains("id=\"nuN\" placeholder=\"Name\"", StringComparison.Ordinal), "Named Units Sets still has a Name box");
            Check(!html.Contains("<span title=\"The Engine draws the whole rectangle; trim it with Edit > Edit Shells\">", StringComparison.Ordinal), "Trim at Slab Edges is still greyed at No");
        });

        // The pictures of 2026-12-22 (pc-captures/forms-1222, groups B1 to B8 and C9).
        yield return ("extras: ETABS Select lists, Add Grid Lines, Paste Coordinates, wall curve, Paste Link Assigns and brittle hinges, SAP2000 .dxf and .gti forms as pictured 2026-12-22", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "\"Select by Link Property\"", "\"Select by Link Unique Name\"", "et ? \"Materials\"", "dialog(\"Add Grid Lines at Selected Joints\"", "At Angle(s) From", "\"Change Plan Coordinates By\"",
                "wall ? \"Line Type\"", "(Bottom of Wall)", "\"Named Shell Stiffness Modifiers\"", "[[\"Properties\", [\"section\"]], [\"Local Axes\", [\"angle\"]]]", "hmRun(\"assign_links\", {links: to,",
                "Specified Proportion of Yield ${F}", "Hinge is Symmetric", "Capacity Factor Defining Lower Bound Strength", "Interaction Surface (Capacity) Data...", "IOPos: \"0.5\", LSPos: \"0.8\", CPPos: \"1\"",
                "case \"x:dxf\": return sapDxf();", "case \"i:strudlCuts\": return sapStrudlCuts();", "[\"NL Links\", \"NLLINKS\", \"Link\"]", "Delete Existing Section Cuts" })
                Check(html.Contains(part, StringComparison.Ordinal), "the forms pictured 2026-12-22 lack " + part);
        });

        yield return ("extras: ETABS Design Select Design Groups and Design Load Combinations Selection as pictured (Design 14-16)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "const groupsAll = [\"All\",", "dialog(what === \"groups\" ? program === \"etabs\" && kind === \"steel\" ? \"Steel Frame\" : name.replace(/ Design$/, \"\") : `Design Load Combinations Selection - ${name}`", "Object.keys(sap.combinations).map(t => [\"Design Combinations\", t])",
                "\"Choose Groups\" : \"Choose Combinations\"", "\"List of Groups\" : \"List of Combinations\"", "<button type=\"button\" data-show=\"${i}\" disabled>Show...</button>" })
                Check(html.Contains(part, StringComparison.Ordinal), "the design selection forms lack " + part);
        });

        yield return ("extras: ETABS Shear Wall Design greys as pictured (Design 06, 08) and LLRF User Parameters unticks the default minimum factors (picture 92)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "[\"Define General Pier Sections...\", \"m:etg:pierSections:shear_wall\", \"\", !piers]", "[\"View/Revise Pier Overwrites...\", a(\"pierOver\"), \"\", !piers || !(fr || hmSelected(\"a\").length)]", "[\"Reset All Overwrites...\", a(\"resetOver\"), \"\", !piers]",
                "s.single = 0.6; s.multiple = 0.4; s.defMin = false; q(d, \"#llDef\").checked = false;" })
                Check(html.Contains(part, StringComparison.Ordinal), "viewer.html lacks " + part);
        });

        yield return ("extras: ETABS Staged Construction Tree's Tree Navigator is its own window and steps through operations (pictures LC 4e-4g)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "nw = dialog(\"Tree Navigator\", `<div id=\"nvB\"></div>`, [], {width: 760, float: true});", "<span style=\"text-align:right\">Operation</span><input id=\"nvO\"",
                "nw.querySelectorAll(\"[data-o]\").forEach(b => b.onclick", "let shut = new Set(), nav = false, at = 0, op = 0, nw = null;" })
                Check(html.Contains(part, StringComparison.Ordinal), "the staged construction tree lacks " + part);
        });

        yield return ("extras: ETABS Options > Display Units is ETABS's grid as pictured (Display Units 1-9, Named Units Sets), and the forms follow it", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "if (program === \"etabs\") return etDisplayUnits();", "const d = dialog(\"Display Units\",", "<th>Item</th><th>Length<br>Unit</th><th>Force<br>Unit</th><th>Temperature<br>Unit</th><th>Units Label</th><th>Decimal<br>Places</th><th>Minimum<br>Significant Figures</th><th>Zero Tolerance</th>",
                "[\"Mass\", \"ft\", \"lb\", \"\", \"F-s2/L\", 2, 1, \"5E-05\"]", "[\"Stress Input\", \"in\", \"lb\", \"\", \"F/L2\", 2, 1, \"5E-05\"]", "[\"Unitless Percent\", \"\", \"\", \"\", \"%\", 2, 1, \"5E-05\"]",
                "[\"Consistent Units\",", "[\"US Defaults\",", "[\"Metric SI Defaults\",", "[\"Metric MKS Defaults\",", "dialog(\"Named Units Sets\",", "> Expand Form</label>", "> Use Architectural Dimensioning</label>",
                "set = program === \"etabs\" && ((etDuKept() || {}).items || (metric && etDuSet(\"c\", {l: u.l === \"m\" ? \"mm\" : u.l, l2: u.l, f: u.f, t: \"C\"})));", "const it = set && set[etDuItem[kind]];" })
                Check(html.Contains(part, StringComparison.Ordinal), "Display Units lacks " + part);
        });

        yield return ("extras: ETABS Draw > Snap Options as pictured (four columns, Arch. Layer, increments as lists, OK/Close/Apply, its defaults)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "${cb(\"joints\", \"Joints\")}${cb(\"lines\", \"Lines and Frames\")}${cb(\"mesh\", \"User Mesh Joints\")}${cb(\"ext\", \"Extensions\")}",
                "${cb(\"grid\", \"Grid Intersections\")}${cb(\"perp\", \"Perpendicular Projections\")}${cb(\"fine\", \"Fine Grid\")}${cb(\"smart\", \"Intelligent Snaps\")}",
                "(Imperial in Inches) Snap at length increments of", "(Metric in mm) Snap at length increments of", "(Degree) Snap at angle increments",
                "incIn: true, lenIn: \"12; 6; 1; 0.25;\", incMm: true, lenMm: \"500; 100; 25; 5;\", incDeg: true, deg: \"1;\"", "selTol: 5, snapTol: 5",
                "[[\"OK\", t => applySnap(t) !== false], [\"Close\"], [\"Apply\"," })
                Check(html.Contains(part, StringComparison.Ordinal), "Snap Options lacks " + part);
            Check(!html.Contains("Move Draft Helper Controls with Mouse", StringComparison.Ordinal), "Snap Options still has an item ETABS lacks");
        });

        yield return ("extras: ETABS Draw > Working Planes is ETABS's form as pictured (list, Click to:, Working Plane Data with Origin/Axis1/3rd Pt. and Pick)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "[\"Working Planes...\", \"m:etwp\"]", "case \"etwp\": return etWorkingPlanes();", "const d = dialog(\"Working Planes\",", "<button id=\"wkA\">Add New Working Plane</button><button id=\"wkM\">Modify Selected Working Plane</button><button id=\"wkD\">Delete Selected Working Plane</button>",
                "const rows = [[\"Origin\", [1, 0, 0]], [\"Axis1\", [0, 1, 0]], [\"3rd Pt.\", [0, 0, 1]]];", "<button id=\"wkP\">Pick three points for plane...</button>", "if (k === \"row\") return wpRowPicked(s.q);" })
                Check(html.Contains(part, StringComparison.Ordinal), "Working Planes lacks " + part);
        });

        yield return ("extras: ETABS Draw > Draw Grids draws a grid line with its Properties of Object box (Grid System, Plan Offset Normal) as pictured", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "[\"Draw Grids\", \"d:grid\"]", "else if (k === \"grid\") rows = grid + row(`Plan Offset Normal, ${U}`, \"exO\", edxS.gridOff);", "return hmRun(\"add_grids\", {grids: [{label, direction: dir, coordinate: +at.toPrecision(12)}]});" })
                Check(html.Contains(part, StringComparison.Ordinal), "Draw Grids lacks " + part);
        });

        yield return ("extras: ETABS Draw > Draw Wall Openings is a draw mode with Width, Height, Bottom and Left Distance and their locks, as pictured", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "[\"Draw Wall Openings (Plan, Elev, 3D)\", \"d:wopen\"]", "[[\"W\", \"Width\"], [\"H\", \"Height\"], [\"B\", \"Bottom Distance\"], [\"L\", \"Left Distance\"]]",
                "return hmRun(\"add_wall_openings\", {openings: [{wall: fullName(wall), from: +from.toPrecision(12), sill: +sill.toPrecision(12), width: v.W, height: v.H}]});" })
                Check(html.Contains(part, StringComparison.Ordinal), "Draw Wall Openings lacks " + part);
        });

        yield return ("extras: the vertical plot functions, plot display settings, tendon loads (Display > Load Assigns > Tendon, as pictured) and material usage are there", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "[\"Set Vertical Plot Functions...\", \"m:plotVertical\"", "[\"Quick Plot Function Display Settings...\", \"m:plotDisplay\"", "[\"Tendon...\", \"m:tendonShow\", \"\", !tendons.length]", "[\"Material Usage...\", \"m:cleanup:usage\"]",
                "plotLooked(spec, xySeries(spec) || [])", "drawTendonLoads(p, g, to);", "Available Functions", "<th>Function Name</th><th>Function Type</th><th>Line Type</th><th>Line Width</th><th>Line Color</th><th>Scale Factor</th>", "Tendon Assigned Loads</label>", "`${x.form} Assignment - Properties`", "<span>Angle From Default</span>", "hmRun(\"definition_usage\", {kind: \"material\", name}, true)" })
                Check(html.Contains(part, StringComparison.Ordinal), "the forms of 3.36 lack " + part);
            // ETABS's tables call the mode's number StepNumber: without it a modal case's forces and reactions ran together (2027-01-01).
            Check(!html.Contains("\"StepNum\", \"Step Num\")", StringComparison.Ordinal), "a reader of results does not know ETABS's StepNumber");
        });
    }
}
