using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// The Engine's own save into the .EDB it opened (Ahmed 2026-12-05 "proceed accordingly"): Engine changes become the
/// writer's edits, and the written file read back must be the Engine's model. Needs Ahmed's run copy (CPM_BIG_TEST,
/// as <see cref="EdbEditsBigTestTests"/>), which is not in the public repo.
/// </summary>
static class EdbSaveTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    /// <summary>
    /// The every-command test's row for one save. A command that puts back a change of an earlier command which this shard
    /// left unsaved (define_grids deleting the CPM-G it added, order_load_cases putting the cases back, set_supports
    /// freeing the point it pinned, define_grid_system deleting CPM-GS) brings the Engine model back to what the .EDB
    /// holds: nothing is left to write, and the shard that saved the first command writes this one with its next save.
    /// The rerun of 2026-12-15 on the run copy (two shards) read those four as silent drops; run in one shard, each wrote
    /// its own change. Only a change the .EDB does not hold and the save left out is a silent drop.
    /// </summary>
    internal static (string Outcome, string Detail) SaveRow(bool changed, bool wrote, bool backToFile, IReadOnlyCollection<string> unsaved, string? said, string changedLines)
    {
        if (!changed) return ("FAILED", "not tested: the test's input changed nothing in the Engine model");
        if (wrote) return ("WRITTEN", said ?? "");
        if (backToFile && unsaved.Count > 0) return ("WRITTEN", $"the .EDB already holds the model: this command put back the change of {string.Join(", ", unsaved.Distinct())}, which this shard did not save (the shard that saved it writes this one with its next save)");
        return ("FAILED", $"silent drop: the Engine model changed but nothing was written into the .EDB: {changedLines}");
    }

    public static IEnumerable<(string, Action)> All()
    {
        // Every-command rerun 2026-12-15 on the run copy: define_grids, define_grid_system, order_load_cases and
        // set_supports undo their own earlier step; in a shard that left that step unsaved, nothing is left to write.
        yield return ("edb save: a command that puts back a change its shard left unsaved is no silent drop", () =>
        {
            Check(SaveRow(true, false, true, ["define_grids"], "already holds", "").Outcome == "WRITTEN", "a put-back read as a failure");
            Check(SaveRow(true, false, false, ["define_grids"], "already holds", "x").Detail.StartsWith("silent drop", StringComparison.Ordinal), "a change left out not read as a silent drop");
            Check(SaveRow(true, false, true, [], "already holds", "x").Detail.StartsWith("silent drop", StringComparison.Ordinal), "with nothing left unsaved, the model back as the file is still a silent drop");
            Check(SaveRow(false, true, false, [], "Saved 1", "").Outcome == "FAILED", "a command that changed nothing passed");
            Check(SaveRow(true, true, false, [], "Saved 1 change(s)", "").Detail == "Saved 1 change(s)", "a save written lost its words");
        });
        // Every-command test 2026-12-05: a step taken back after the Engine saved into the file then refused the next
        // save as "changed by someone else"; the file the Engine wrote itself stays the one it knows.
        yield return ("edb save: taking a step back keeps the write time of the Engine's own last save", () =>
        {
            var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
            var m = new StructuralModel { OpenedFrom = new OpenedFromFile { Path = "/x/run.EDB", WrittenUtc = new DateTime(2026, 12, 5, 10, 0, 0, DateTimeKind.Utc) } };
            engine.Replace(m, "");
            var before = ModelFile.ToJson(engine.Model);
            engine.Model.OpenedFrom = new OpenedFromFile { Path = "/x/run.EDB", WrittenUtc = new DateTime(2026, 12, 5, 10, 5, 0, DateTimeKind.Utc) };
            engine.Rollback(ModelFile.FromJson(before), false);
            if (engine.Model.OpenedFrom?.WrittenUtc != new DateTime(2026, 12, 5, 10, 5, 0, DateTimeKind.Utc)) throw new Exception("write time went back: " + engine.Model.OpenedFrom?.WrittenUtc);
            if (!engine.Unsaved) throw new Exception("the model put back differs from the file but is not marked unsaved");
        });
        // SAFE's .FDB the same way (Ahmed 2026-12-05): opened by CSI ProMax itself, saved into itself only once SAFE's own
        // saves prove the writer (EdbEdits.SafeProven); until then refused by name, and the text file is saved instead.
        yield return ("fdb save: SAFE's file is opened only by CSI ProMax itself and written only once SAFE's saves prove the writer", () =>
        {
            var path = Path.Combine(Path.GetTempPath(), "cpm-fdbsave-" + Guid.NewGuid().ToString("N") + ".fdb");
            var data = new MemoryStream();
            foreach (var t in new[] { "SAFE", "23.01", "22.7.0" }) { data.WriteByte(16); data.Write(System.Text.Encoding.ASCII.GetBytes(t.PadRight(16))); }
            File.WriteAllBytes(path, new ProgramFile { Program = "SAFE", Version = "23.01", Version2 = "22.7.0", Data = data.ToArray() }.Write());
            var was = EdbEdits.SafeProven;
            try
            {
                // On since 2026-12-06 for the steps proven on SAFE's own files only (EdbSave.SafeWrites); off, refused by name.
                Check(was, "SAFE's writer is off although its proven steps are on (Ahmed 2026-12-06)");
                Check(EdbSave.SafeWrites("add concrete C50") && EdbSave.SafeWrites("add slab property S250 0.25") && EdbSave.SafeWrites("add linear add combination U1")
                    && EdbSave.SafeWrites("joint 12 at Story1: pinned") && EdbSave.SafeWrites("joint 12 at Story1: force in LL")
                    && !EdbSave.SafeWrites("delete frame B1") && !EdbSave.SafeWrites("new frame B9") && !EdbSave.SafeWrites("joint 12 at Story1: diaphragm D1") && !EdbSave.SafeWrites("add strip CS1"),
                    "SAFE's proven steps are not the ones the read-back proved");
                EdbEdits.SafeProven = false;
                Check(EdbEdits.Writes("ETABS           ") && !EdbEdits.Writes("SAFE            ") && !EdbEdits.Writes("SAP2000         "), "the writer takes SAFE before its saves prove it");
                var r = EdbSave.Save(path, new StructuralModel(), path + ".out.fdb");
                Check(!r.Written && r.Refused.Count == 1 && r.Refused[0].Contains("SAFE's own saves", StringComparison.Ordinal) && !File.Exists(path + ".out.fdb"), "SAFE's file not refused by name: " + string.Join("; ", r.Refused));
                EdbEdits.SafeProven = true;
                Check(EdbEdits.Writes("SAFE            ") && !EdbEdits.Writes("SAP2000         "), "the switch does not turn SAFE's writer on");
                EdbEdits.SafeProven = false;
                Check(CsiProMax.Assistant.Etabs.ProgramModelOpen.Takes(path) && CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(path) is null, "a .fdb is not taken, or a file with no model was read");
                try { CsiProMax.Assistant.Etabs.ProgramModelOpen.Open(path); Check(false, "a SAFE file CSI ProMax cannot read went to a hidden program window"); }
                catch (CsiProMax.Assistant.Etabs.EtabsException ex) { Check(ex.Message.Contains(".f2k", StringComparison.Ordinal), "the refusal does not say to open its .f2k: " + ex.Message); }
                var root = SourceText.Root();
                var offline = File.ReadAllText(Path.Combine(root, "src/CsiProMax.Assistant/Etabs/OfflineEtabs.cs"));
                Check(offline.Contains("\".fdb\" when Model.Target is \"safe\" => CsiProgram.Safe", StringComparison.Ordinal) && offline.Contains("OpenIn(from.Path, own)", StringComparison.Ordinal), "Save does not write a SAFE model into its .FDB");
                var run = File.ReadAllText(Path.Combine(root, "src/CsiProMax.Assistant/Tools/EngineRun.cs"));
                Check(run.Contains("program == CsiProgram.Safe && CsiProMax.ProgramFiles.EdbEdits.SafeProven", StringComparison.Ordinal), "a SAFE run does not take the edits into a copy of its .FDB once proven");
            }
            finally { EdbEdits.SafeProven = was; File.Delete(path); }
        });

        var folder = Environment.GetEnvironmentVariable("CPM_BIG_TEST");
        if (string.IsNullOrEmpty(folder)) yield break;
        var copy = Path.Combine(folder, "models", "run-copy.EDB");
        string Out(string name) => Path.Combine(Path.GetTempPath(), "cpm-edbsave-" + name + ".EDB");

        // Link properties written from their form rows, then a second save with nothing changed (every-button test 2026-12-06:
        // Gap, Hook, Rubber and Wen were refused on the save after the one that wrote them): the model takes the file's rows.
        yield return ("edb save: a beam's added mass row stays the model's after the save writes it (every-command test, 00-base 2026-12-14)", () =>
        {
            var work = Out("mass-row"); File.Copy(copy, work, overwrite: true);
            var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
            engine.Replace((CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model, "");
            var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, Path.GetTempPath(), engine);
            ctx.Offer(CsiProMax.Assistant.Tools.PropertyTools.All);
            var m = engine.Model;
            var beam = m.LineAssigns.First(x => m.Line(x.Label)?.Kind == CsiProMax.Model.LineKind.Beam);
            ctx.Call("assign_frame_data", "{\"objects\":[\"" + beam.Label + "@" + beam.Story + "\"],\"tables\":{\"Frame Assignments - Additional Mass\":[{\"AddedMass\":\"0.05\"}]}}");
            string Mass() => CsiProMax.Model.AssignTables.Row(engine.Model.LineAssigns.First(x => x.Label == beam.Label && x.Story == beam.Story), "Frame Assignments - Additional Mass").GetValueOrDefault("AddedMass") ?? "none";
            Check(Mass() == "0.05", "before the save: " + Mass());
            var said = engine.SaveIntoOpenedFile() ?? "";
            Check(Mass() == "0.05", "after the save (" + said + "): " + Mass());
        });
        yield return ("edb save: a beam's hinges stay the model's after the save writes them (every-command test, 00-base 2026-12-14)", () =>
        {
            var work = Out("hinges"); File.Copy(copy, work, overwrite: true);
            var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
            engine.Replace((CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model, "");
            var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, Path.GetTempPath(), engine);
            ctx.Offer(CsiProMax.Assistant.Tools.PropertyTools.All);
            var m = engine.Model;
            var beam = m.LineAssigns.First(x => m.Line(x.Label)?.Kind == CsiProMax.Model.LineKind.Beam);
            var obj = "\"" + beam.Label + "@" + beam.Story + "\"";
            ctx.Call("assign_frame_data", "{\"objects\":[" + obj + "],\"hinges\":[{\"at\":0.05,\"dof\":\"M3\"},{\"at\":0.95,\"dof\":\"M3\"},{\"at\":0.5,\"dof\":\"M3\"}]}");
            int Hinges() => ctx.Call("property_definitions", "{\"objects\":[" + obj + "]}")["objects"]![0]!["hinges"]!.AsArray().Count;
            Check(Hinges() == 3, "before the save: " + Hinges());
            var hl = string.Join(" / ", CsiProMax.E2k.E2kWriter.Write(engine.Model).Split('\n').Where(l => l.Contains("HINGEASSIGN")));
            var said = engine.SaveIntoOpenedFile() ?? "";
            Check(Hinges() == 3, "after the save (" + said + "): " + Hinges() + " " + hl);
        });
        yield return ("edb save: links written from their form rows are not taken for a change by the next save", () =>
        {
            var work = Out("link-rows"); File.Copy(copy, work, overwrite: true);
            var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
            engine.Replace((CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model, "");
            var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, Path.GetTempPath(), engine);
            ctx.Offer(CsiProMax.Assistant.Tools.DefineTools.All);
            foreach (var (_, table, name, rows) in CsiProMax.Assistant.Etabs.EtabsLinkRoundTrip.Forms.Where(f => f.Name != "CPM-LLIN"))
                ctx.Call("define_table_rows", new System.Text.Json.Nodes.JsonObject { ["table"] = table, ["name"] = name, ["rows"] = new System.Text.Json.Nodes.JsonArray(rows.Select(r => (System.Text.Json.Nodes.JsonNode)new System.Text.Json.Nodes.JsonObject(r.Select(kv => KeyValuePair.Create(kv.Key, (System.Text.Json.Nodes.JsonNode?)kv.Value)))).ToArray()) }.ToJsonString());
            var first = engine.SaveIntoOpenedFile() ?? "";
            Check(first.StartsWith("Saved", StringComparison.Ordinal), "the links were not written: " + first);
            var second = engine.SaveIntoOpenedFile() ?? "";
            Check(second.Contains("already holds"), "the second save: " + second);
        });

        // SAP2000's damper form (CPM-SLDMP of the SAP2000 field steps, every-button test 2026-12-06) left in the model when it
        // is made for ETABS again: written as ETABS's own Damper - Exponential, P-Delta M3 in field 16 as ETABS saved W03
        // (request 21); the SAP2000 strain load beside it is no ETABS input (ETABS 23.2 has none) and is no change.
        yield return ("edb save: SAP2000's damper form is written as ETABS's damper; a strain load is no ETABS change", () =>
        {
            var work = Out("sap-damper"); File.Copy(copy, work, overwrite: true);
            var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
            engine.Replace((CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model, "");
            var m = engine.Model;
            DefineTables.Set(m, DefineTables.SapLinkGeneral, "CPM-SLDMP", [new() { ["LinkType"] = "Damper - Exponential", ["Mass"] = "0", ["Weight"] = "0", ["DefLength"] = "1", ["DefArea"] = "1", ["PDM2I"] = "0.25", ["PDM2J"] = "0.75", ["PDM3I"] = "0.25", ["PDM3J"] = "0.75" }]);
            DefineTables.Set(m, "Link Property Definitions 04 - Damper", "CPM-SLDMP", [new() { ["DOF"] = "U1", ["Fixed"] = "No", ["NonLinear"] = "Yes", ["TransKE"] = "0", ["TransCE"] = "0", ["TransK"] = "50000", ["TransC"] = "300", ["CExp"] = "0.5" }]);
            DefineTables.SyncSapLink(m, "CPM-SLDMP");
            var beam = m.LineAssigns.First(x => m.Line(x.Label)?.Kind == LineKind.Beam);
            m.LineLoads.Add(new LineLoad { Object = beam.Label, Story = beam.Story, Tokens = AnalysisDefs.LoadTokens("frame_strain", m.LoadPatterns[0].Name, new Dictionary<string, double> { ["strain"] = 0.0002 }, "11") });
            var said = engine.SaveIntoOpenedFile() ?? "";
            Check(said.StartsWith("Saved", StringComparison.Ordinal), "not written: " + said);
            var rec = ProgramModel.Open(ProgramFile.Read(work)).Section(2).Field("Links")!.Items!.First(l => l.Field("Name")?.Text == "CPM-SLDMP").Items!;
            Check(rec[3].Number == 2 && rec[11].Items![0].Double == 50000 && rec[15].Items![0].Double == 300 && rec[15].Items![6].Double == 0.5, "not the damper: type " + rec[3].Number);
            Check(string.Join(",", rec[16].Items!.Select(x => x.Double)) == "0.25,0.75,0.25,0.75", "P-Delta " + string.Join(",", rec[16].Items!.Select(x => x.Double)));
            File.Delete(work);
        });

        // Every SAP2000 link form ETABS has a form for goes in as ETABS's own link of that type, field for field (not only
        // the damper, coordinator 2026-12-06 "every case of that kind"): a rubber isolator with U1 linear and U2 nonlinear,
        // a gap, and a linear link with a stiffness and damping in U1 and a fixed R1.
        yield return ("edb save: SAP2000's rubber, gap and linear link forms are written as ETABS's own links of those types", () =>
        {
            var work = Out("sap-links"); File.Copy(copy, work, overwrite: true);
            var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
            engine.Replace((CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model, "");
            var m = engine.Model;
            Dictionary<string, string> General(string type) => new() { ["LinkType"] = type, ["Mass"] = "0", ["Weight"] = "0", ["DefLength"] = "1", ["DefArea"] = "1", ["PDM2I"] = "0", ["PDM2J"] = "0", ["PDM3I"] = "0", ["PDM3J"] = "0" };
            DefineTables.Set(m, DefineTables.SapLinkGeneral, "CPM-SLRUB", [General("Rubber Isolator")]);
            DefineTables.Set(m, "Link Property Definitions 07 - Rubber Isolator", "CPM-SLRUB", [
                new() { ["DOF"] = "U1", ["Fixed"] = "No", ["NonLinear"] = "No", ["TransKE"] = "900000", ["TransCE"] = "0" },
                new() { ["DOF"] = "U2", ["Fixed"] = "No", ["NonLinear"] = "Yes", ["TransKE"] = "1000", ["TransCE"] = "0", ["TransK"] = "8000", ["TransYield"] = "60", ["Ratio"] = "0.1" }]);
            DefineTables.SyncSapLink(m, "CPM-SLRUB");
            DefineTables.Set(m, DefineTables.SapLinkGeneral, "CPM-SLGAP", [General("Gap")]);
            DefineTables.Set(m, "Link Property Definitions 05 - Gap", "CPM-SLGAP", [
                new() { ["DOF"] = "U1", ["Fixed"] = "No", ["NonLinear"] = "Yes", ["TransKE"] = "0", ["TransCE"] = "0", ["TransK"] = "70000", ["TransOpen"] = "0.002" }]);
            DefineTables.SyncSapLink(m, "CPM-SLGAP");
            DefineTables.Set(m, DefineTables.SapLinkGeneral, "CPM-SLLIN", [General("Linear")]);
            DefineTables.Set(m, DefineTables.SapLinkLinear, "CPM-SLLIN", [
                new() { ["DOF"] = "U1", ["Fixed"] = "No", ["TransKE"] = "5000", ["TransCE"] = "20", ["TransRotKE"] = "0", ["TransRotCE"] = "0" },
                new() { ["DOF"] = "R1", ["Fixed"] = "Yes", ["RotKE"] = "0", ["RotCE"] = "0", ["TransRotKE"] = "0", ["TransRotCE"] = "0" }]);
            DefineTables.SyncSapLink(m, "CPM-SLLIN");
            var said = engine.SaveIntoOpenedFile() ?? "";
            Check(said.StartsWith("Saved", StringComparison.Ordinal), "not written: " + said);
            var links = ProgramModel.Open(ProgramFile.Read(work)).Section(2).Field("Links")!.Items!;
            long TypeOf(string n) => links.First(l => l.Field("Name")?.Text == n).Items![3].Number;
            Check(TypeOf("CPM-SLRUB") == 6 && TypeOf("CPM-SLGAP") == 3 && TypeOf("CPM-SLLIN") == 1,
                $"types: rubber {TypeOf("CPM-SLRUB")}, gap {TypeOf("CPM-SLGAP")}, linear {TypeOf("CPM-SLLIN")}");
            File.Delete(work);
        });

        // Deletes in the middle of the lists, against ETABS 23.2's own deletes of the same objects (R10-R12, 2026-12-05):
        // only the mesh may differ (the writer drops every mesh; ETABS makes it again), and the save marks.
        var saves = Path.Combine(folder, "etabs-saves", "run-copy");
        foreach (var (file, delete) in new (string, Action<EdbEdits>)[]
        {
            ("R10-delete-middle-beam", e => e.DeleteFrame("711")),
            ("R11-delete-middle-slab", e => e.DeleteArea("1")),
            ("R12-delete-grouped-slab", e => e.DeleteArea("1380")),
            // A column whose base joint is restrained (111111) and used by nothing else: ETABS deletes the joint with its
            // restraint, as it does a free end (R39, 2026-12-06).
            ("R39-delete-frame-restrained-end", e => e.DeleteFrame("333")),
            // New joints first, then the object, as ETABS's own AddByCoord saved them (request 08, 2026-12-05).
            ("R23-brace", e => { var a = e.AddJoint(990, 990, 6.6000000000000005); var b = e.AddJoint(995, 990, 11.4); e.AddBrace(a, b, "dummy"); }),
            ("R24-slab-new-corners", e => { var c = new[] { (990.0, 990.0), (995.0, 990.0), (995.0, 995.0), (990.0, 995.0) }.Select(p => e.AddJoint(p.Item1, p.Item2, 11.4)).ToList(); e.AddArea(c, "D600"); }),
            // A vertical member drawn with a brace section inside one story, between a point 1.5 below the level and the
            // level: ETABS keeps it as column C114 (R32).
            ("R32-vertical-brace", e => { var a = e.AddJoint(990, 990, 31.200000000000003, dz: 1.5); var b = e.AddJoint(990, 990, 31.200000000000003); e.AddBrace(a, b, "D900"); }),
            // R14's wall, then a 1 x 1.5 m opening in it 0.5 m in and 0.5 m up, on four joints of LVL 02-TOC below its level (R35).
            ("R35-wall-opening-new-wall", e =>
            {
                e.AddWall(["716", "882", "883", "717"], "W300");
                var (x0, y0, x1, y1) = (-14.329799544201101, 161.45068643601206, -13.428440632603307, 161.88375930803622);
                var js = new[] { (x0, y0, 4.3), (x1, y1, 4.3), (x1, y1, 2.8), (x0, y0, 2.8) }.Select(p => e.AddJoint(p.Item1, p.Item2, 11.4, dz: p.Item3)).ToList();
                // ETABS labelled it A28 here but A18 (the lowest free) in R34; the rule between them is not known, and the
                // Engine gives its own label (EdbSave), so the label is named.
                e.NewLabel = "A28";
                e.AddWallOpening(js, "W300");
            }),
            // F57 (12 corners) deleted, then drawn again by AddByCoord on its 12 corners: its 4 corners nothing else used went
            // with it and came back under their old names; the other 8 were still there (R38, 2026-12-06).
            ("R38-floor-12-points", e =>
            {
                e.DeleteArea("1");
                foreach (var (j, x, y) in new[] { ("923", 180.03787, 37.55321), ("924", 178.50188, 37.86507), ("925", 177.0879, 38.527855), ("926", 175.88342, 39.494637) })
                    e.AddJoint(x, y, 11.4, j);
                e.AddArea(["921", "922", "923", "924", "925", "926", "927", "928", "929", "930", "931", "932"], "D600", "1");
            }),
            // R14's wall line in four pieces round a 1 x 1.5 m opening 0.5 m in and 0.5 m up, as Divide Walls for Openings
            // leaves it, drawn in ETABS's order (R37): the pier, the piece under the opening, the one over it, the other pier.
            ("R37-wall-pieces", e =>
            {
                var (x0, y0, x1, y1) = (-14.329799544201101, 161.45068643601206, -13.428440632603307, 161.88375930803622);
                var b0 = e.AddJoint(x0, y0, 6.6); var t0 = e.AddJoint(x0, y0, 11.4);
                e.AddWall(["716", b0, t0, "717"], "W300");
                var b1 = e.AddJoint(x1, y1, 6.6); var u1 = e.AddJoint(x1, y1, 11.4, dz: 4.3); var u0 = e.AddJoint(x0, y0, 11.4, dz: 4.3);
                e.AddWall([b0, b1, u1, u0], "W300");
                var o0 = e.AddJoint(x0, y0, 11.4, dz: 2.8); var o1 = e.AddJoint(x1, y1, 11.4, dz: 2.8); var t1 = e.AddJoint(x1, y1, 11.4);
                e.AddWall([o0, o1, t1, t0], "W300");
                e.AddWall([b1, "882", "883", t1], "W300");
            }),
            // A brace from the base to the top drawn by points: ETABS keeps one object over the eight stories, D21 on ROOF-TOC
            // (R40, 2026-12-06).
            ("R40-brace-base-to-roof", e => { var a = e.AddJoint(-144.83585, -25.676548, -10.35); var b = e.AddJoint(-103.28585, -25.676548, 31.200000000000003); e.AddBrace(a, b, "D900"); }),
            // An area drawn by points on a 45-degree plane up one story: ETABS 23.2 has no ramp object, it keeps a wall,
            // W226 on Tunnel ROOF, with the floor section it was given (R41, 2026-12-06).
            ("R41-ramp", e =>
            {
                var a = e.AddJoint(-144.83585, -25.676548, -10.35); var b = e.AddJoint(-137.58585, -25.676548, -10.35);
                var c = e.AddJoint(-137.58585, -18.426548, -3.0999999999999996); var d = e.AddJoint(-144.83585, -18.426548, -3.0999999999999996);
                e.AddWall([a, b, c, d], "D600");
            }),
            ("R26-null-line", e => { var a = e.AddJoint(990, 990, 11.4); var b = e.AddJoint(990, 995, 11.4); e.AddNullLine(a, b); }),
        })
            yield return ($"edb save: {file} written as ETABS deletes it", () =>
            {
                var model = ProgramModel.Open(Path.Combine(saves, "R00-resave-unchanged.EDB"));
                delete(new EdbEdits(model));
                AnalysisResults.ModelChanged(model);
                var written = Out(file);
                model.Write(written);
                model = ProgramModel.Open(written);
                File.Delete(written);
                var theirs = ProgramModel.Open(Path.Combine(saves, file + ".EDB"));
                var mesh = new[] { "/Shell@30/96", "/Shell@30/98", "/Shell@30/100", "/NumMeshPoints", "/NumMeshElements", "/S_FrameAutoMesh@1/" };
                var left = ProgramFileDiff.Of(model, theirs, new HashSet<int> { 9, 10, 11 })
                    .Where(d => !(d.Section == 1 && d.Path.EndsWith("/ProjectInformation@6/14")))
                    .Where(d => !mesh.Any(d.Path.Contains))
                    // R23, R24 (request 08), R32, R40 and R41 all carry the same 557 changes to the shear wall design sections, whatever
                    // object was added: ETABS's own design records from that PC session, not the edit.
                    .Where(d => !((file.StartsWith("R2", StringComparison.Ordinal) || file.StartsWith("R3", StringComparison.Ordinal) || file.StartsWith("R4", StringComparison.Ordinal)) && d.Section == 8 && d.Path.Contains("/WallSection/")))
                    // R35: ETABS worked the wall's and the opening's area, tributary shares and polar moment again with the
                    // opening in, in another order of sums: they differ from the Engine's in the 15th-16th digit only.
                    // R37: the same for wall pieces, and their perimeter (field 23); R41 for a sloping wall's polar moment.
                    .Where(d => !((file.StartsWith("R35", StringComparison.Ordinal) || file.StartsWith("R37", StringComparison.Ordinal) || file.StartsWith("R41", StringComparison.Ordinal)) && System.Text.RegularExpressions.Regex.IsMatch(d.Path, @"/Shell@30/(21/\d|22|23|26)$")
                        && double.TryParse(d.Ours, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var o)
                        && double.TryParse(d.Theirs, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var t)
                        && Math.Abs(o - t) <= 1e-14 * Math.Max(1, Math.Max(Math.Abs(o), Math.Abs(t)))))
                    // Ahmed 2026-12-05: differences in the 16th-17th digit only are accepted.
                    .Where(d => !(double.TryParse(d.Ours, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var o)
                        && double.TryParse(d.Theirs, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var t)
                        && Math.Abs(o - t) <= 4e-16 * Math.Max(1, Math.Max(Math.Abs(o), Math.Abs(t)))))
                    .ToList();
                if (Environment.GetEnvironmentVariable("CPM_DIFF_DUMP") is { Length: > 0 } dump) File.WriteAllLines(Path.Combine(dump, file + ".diff.txt"), left.Select(d => $"{d.Section}{d.Path}: {d.Ours} | {d.Theirs}"));
                Check(left.Count == 0, $"{left.Count} differences, first {string.Join("; ", left.Take(5).Select(d => $"{d.Section}{d.Path}: {d.Ours} | {d.Theirs}"))}");
            });

        // Every Engine command that changes the model, on the run copy (Ahmed 2026-12-05: every Engine button writes the
        // .EDB directly on real models). The Modeler's field steps run every tool with their own arguments; here they run
        // on the run copy read by CSI ProMax itself instead of a new model, and after each tool that changes the model
        // the Engine saves into the .EDB: written, nothing to write, or refused (then the model goes back to the file).
        // CPM_ENGINE_COMMANDS = a folder for the report (engine-commands.md). Slow: one save per command.
        if (Environment.GetEnvironmentVariable("CPM_ENGINE_COMMANDS") is { Length: > 0 } reportFolder)
            yield return ("edb save: every Engine command that changes the model saves into the run copy's .EDB", () =>
            {
                // CPM_COMMANDS_SHARD=k/n: this run saves only every n-th changing command from the k-th (0-based), so n runs
                // side by side cover them all sooner; every command still runs, so the model grows as in one run.
                var shard = (Environment.GetEnvironmentVariable("CPM_COMMANDS_SHARD") ?? "0/1").Split('/').Select(int.Parse).ToArray();
                var counter = -1;
                var only = Environment.GetEnvironmentVariable("CPM_COMMANDS_ONLY") is { Length: > 0 } onlyFile ? File.ReadAllLines(onlyFile).Select(l => l.Trim()).Where(l => l.Length > 0).ToHashSet() : null;
                var work = Out("commands-" + shard[0]);
                // CPM_COMMANDS_MODEL=<an .EDB>: the same steps on another model, a small one too (Ahmed 2026-12-06: the
                // test applies to large and small models).
                var source = Environment.GetEnvironmentVariable("CPM_COMMANDS_MODEL") is { Length: > 0 } other ? other : copy;
                // A model the Engine does not read: every command FAILED by name with the reader's reason. Run on it, the
                // field steps reloaded a file that could not be read before each tool and the run hung after
                // write_export_file (two real ETABS 21.2 and 22.4 models; 0.4.114 report gap E9, Ehab 2026-12-13).
                if (ModelReadable.FailEveryCommand(source, CsiProMax.Model.ProgramOptions.Etabs, Path.Combine(reportFolder, $"engine-commands-live-{shard[0]}of{shard[1]}.txt"))) return;
                File.Copy(source, work, overwrite: true);
                var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
                // Every tested command ends WRITTEN or FAILED (Ahmed 2026-12-06: "nothing to write" is no pass). The Engine
                // model's text (the .e2k text and the kept tables) is taken after each changing command: a command that
                // changed it and was saved with nothing written is a silent drop; a command whose test input changed
                // nothing was not tested, which is a failure of the test to fix. Detailing rules (curtailment and the
                // like) are skipped (Ahmed 2026-12-06).
                var skipped = CsiProMax.Assistant.Tools.DetailingTools.All.Select(t => t.Name).ToHashSet();
                string? lastText = null;
                // The Engine model's text as the .EDB holds it (after the reload or the last save written), and the changing
                // commands since then that this shard left for another shard to save: a command that puts back such a change
                // leaves nothing to write, which is no silent drop (SaveRow).
                string? fileText = null;
                var unsaved = new List<string>();
                // The whole Engine model, as the Engine saves it (every table it holds), detailing rules aside; what only the
                // Modeler or another program holds (work planes, the target program, SAP2000/SAFE extras, the file it came
                // from) is compared apart (Other), as it has no place in an .EDB.
                string Text()
                {
                    var m = engine.Model;
                    var kept = m.Kept; List<Dictionary<string, string>>? rules = null;
                    if (kept is not null && kept.Remove(CsiProMax.Assistant.Tools.DetailingTools.KeptName, out var r)) rules = r;
                    var (planes, target, extras, source, opened) = (m.WorkPlanes, m.Target, m.Extras, m.Source, m.OpenedFrom);
                    (m.WorkPlanes, m.Target, m.Extras, m.Source, m.OpenedFrom) = (null, "etabs", null, null, null);
                    if (kept is { Count: 0 }) m.Kept = null; // kept tables that held the detailing rules only are no tables
                    try { return CsiProMax.Model.ModelFile.ToJson(m).Replace("},", "},\n"); }
                    finally { m.Kept = kept; (m.WorkPlanes, m.Target, m.Extras, m.Source, m.OpenedFrom) = (planes, target, extras, source, opened); if (rules is not null) kept![CsiProMax.Assistant.Tools.DetailingTools.KeptName] = rules; }
                }
                string Other() => System.Text.Json.JsonSerializer.Serialize(new { engine.Model.WorkPlanes, engine.Model.Target, engine.Model.Extras });
                string? lastOther = null;
                // The file's model is read into the Engine's own model object, not put in its place: the field steps hold that
                // object (var m = modeler.Model) for their checks, and a new one under them made every later check look at the
                // old model (every-command test on 00-base 2026-12-06: after a refused brace, add_joints, replicate, move,
                // divide and merge all failed their checks).
                void Reload()
                {
                    var read = (CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model;
                    var into = engine.Model;
                    foreach (var p in typeof(CsiProMax.Model.StructuralModel).GetProperties().Where(p => p.CanRead && p.CanWrite && p.GetIndexParameters().Length == 0))
                        p.SetValue(into, p.GetValue(read));
                    // The path is kept: a snapshot is filed under the model's file name, and a reload after a refused save filed the next
                    // ones elsewhere (0.4.115 test on 00-base: compare_snapshots found no cpm-before).
                    engine.Replace(into, engine.Path); lastText = Text(); lastOther = Other(); fileText = lastText; unsaved.Clear();
                }
                var folderRun = Path.Combine(Path.GetTempPath(), "cpm-commands-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(folderRun);
                var rows = new List<(string Tool, string Outcome, string Detail)>();
                var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, folderRun, new CsiProMax.Assistant.Etabs.MemoryEtabs());
                var started = false;
                var live = Path.Combine(reportFolder, $"engine-commands-live-{shard[0]}of{shard[1]}.txt");
                File.WriteAllText(live, "");
                void RowAll(string t, string o, string d) { rows.Add((t, o, d)); File.AppendAllText(live, $"{t}\t{o}\t{d}\n"); }
                var quiet = false; // set by each changing command: CPM_COMMANDS_ONLY leaves it without a row
                string? otherSince = null; // the model made for another program since a command: the model's text then if the .EDB held it all, else ""
                void Row(string t, string o, string d) { if (!quiet) RowAll(t, o, d); }
                // Each command's own check in the field steps counts too: a check that fails is a FAILED row; only reinforcement
                // detailing (curtailment, bar bending schedules) is skipped (Ahmed 2026-12-06). Exports are tested (Ahmed 2026-12-06):
                // their checks give their rows, and the .e2k export is read back and must give the same model.
                static bool Skip(string step) => step == "every Modeler tool was run" || new[] { "detailing", "bar bending", "curtail" }.Any(w => step.Contains(w, StringComparison.OrdinalIgnoreCase));
                // Commands that write or open files rather than change the model (exports, saves, opens): their own checks
                // are their test, each a row (WRITTEN when its check held).
                static bool Output(string tool) => tool.StartsWith("export_", StringComparison.Ordinal) || tool.StartsWith("save_", StringComparison.Ordinal) || tool.StartsWith("open_", StringComparison.Ordinal) || tool.StartsWith("import_", StringComparison.Ordinal) || tool is "write_export_file" or "write_picture_file" or "write_report_file";
                static bool IsExport(string step) => step.StartsWith("tool ", StringComparison.Ordinal) && step.Split(' ', 3) is [_, var t, ..] && Output(t.TrimEnd(',')) ;
                ctx.Failed = step => { if (started && shard[0] == 0 && !Skip(step.Name)) RowAll(step.Name, "FAILED", "check: " + step.Detail.Replace('\n', ' ')); };
                var reloadBeforeNext = false;
                // A tool that only reads (Ask.Never) reads the model as the Engine holds it, the refused change still in it, as
                // the engineer's Engine does after a refused save; the file is read again before the next tool that changes
                // the model, so that tool's save is its own (rerun 2026-12-16: design_settings, compare_snapshots,
                // property_definitions and extra_definitions read the file without what a refused save had left out, and
                // failed their checks for another tool's refusal).
                ctx.BeforeTool = name =>
                {
                    if (reloadBeforeNext && !ctx.OnlyReads(name)) { reloadBeforeNext = false; Reload(); }
                    // In a part of the run (CPM_COMMANDS_SHARD) the ETABS changes not saved yet go into the file before the field
                    // steps make the model another program's: the .EDB is read again after those steps, and with changes unsaved it
                    // was not, so SAP2000's cables and solids went into delete_objects' save (run copy, 2026-12-23).
                    if (name == "set_model_program" && started && unsaved.Count > 0 && engine.Model.OpenedFrom is not null && engine.Model.Target is "etabs" or "")
                        try { engine.SaveIntoOpenedFile(); fileText = lastText = Text(); unsaved.Clear(); }
                        catch (Exception ex) { RowAll("before set_model_program", "FAILED", "refused: " + ex.Message.Replace('\n', ' ')); Reload(); }
                };
                // A step that puts the model back to a snapshot after its checks (the Draw and Edit steps, the Define items):
                // the file read again first when a refused save left that pending, so the snapshot is the file's model, and
                // the file as it is then put back with the model. The put-back model was saved as one change undoing all
                // the steps had written (relabels, areas, joints), which the writer refused on the next command's save
                // (define_rebar_size on 00-base and the run copy, rerun 2026-12-15).
                var snapshots = new Stack<(string Copy, string? FileText, List<string> Unsaved, string Stamp)?>();
                ctx.Snapshotting = () =>
                {
                    if (!started || engine.Model.OpenedFrom is null) { snapshots.Push(null); return; }
                    if (reloadBeforeNext) { reloadBeforeNext = false; Reload(); }
                    var copy = work + ".snapshot" + snapshots.Count;
                    File.Copy(work, copy, true);
                    snapshots.Push((copy, fileText, [.. unsaved], engine.Model.OpenedFrom.Stamp));
                };
                ctx.PutBack = () =>
                {
                    if (snapshots.Count == 0 || snapshots.Pop() is not { } s) return;
                    File.Copy(s.Copy, work, true);
                    File.Delete(s.Copy);
                    if (engine.Model.OpenedFrom is { } o && string.Equals(o.Path, Path.GetFullPath(work), StringComparison.OrdinalIgnoreCase)) { o.WrittenUtc = File.GetLastWriteTimeUtc(work); o.Stamp = s.Stamp; }
                    reloadBeforeNext = false;
                    fileText = s.FileText; unsaved.Clear(); unsaved.AddRange(s.Unsaved);
                    lastText = Text(); lastOther = Other();
                };
                ctx.AfterTool = (name, tool) =>
                {
                    if (name == "new_model" && !started) { started = true; Reload(); RowAll(name, "run copy", "the run copy read in place of a new model"); return; }
                    if (started && name == "export_e2k" && shard[0] == 0)
                        try
                        {
                            var text = CsiProMax.E2k.E2kWriter.Write(engine.Model);
                            var back = CsiProMax.E2k.E2kWriter.Write(CsiProMax.E2k.E2kReader.Read(text));
                            RowAll("export_e2k (read back)", text == back ? "WRITTEN" : "FAILED", text == back ? "the model's .e2k read back gives the same .e2k" : "the .e2k read back differs: " + Changed(text, back));
                        }
                        catch (Exception ex) { RowAll("export_e2k (read back)", "FAILED", "refused: " + ex.Message.Replace('\n', ' ')); }
                    if (!started || tool.Ask == CsiProMax.Assistant.Tools.Ask.Never || skipped.Contains(name)) return;
                    // CPM_COMMANDS_ONLY=<file of tool names>: rows only for those tools (the ones refused last time; Ahmed
                    // 2026-12-06: rerun only what failed). The other tools still save, without a row, as in the whole run:
                    // their changes piled into the listed tool's save made it refuse what the whole run had written
                    // (relabel_objects and delete_objects on 00-base, rerun 2026-12-15).
                    quiet = only is not null && !only.Contains(name);
                    // A command that put another model in place (open_model_file, open_template, an import) has its own check
                    // still to run on the model it opened (the .e2k read back holds CPM-C35, CPM-C400...): the run copy is read
                    // again only before the next command, never under that check (field test on the run copy 2026-12-06: the
                    // .e2k's definitions looked lost because the .EDB was read in before the check looked).
                    if (Output(name)) { if (engine.Model.OpenedFrom is null) reloadBeforeNext = true; else lastText = Text(); return; }
                    if (engine.Model.OpenedFrom is null) { Row(name, "FAILED", "not on the .EDB: the tool put another model in place of the one read from the .EDB"); Reload(); return; }
                    var was = lastText;
                    var now = Text();
                    lastText = now;
                    var otherWas = lastOther; lastOther = Other();
                    // While the field steps hold the model made for another program (ModelerFieldSteps.ForProgram: SAP2000's or
                    // SAFE's own forms), the Engine saves nothing into the .EDB (SaveIntoOpenedFile says nothing): those commands
                    // were rows WRITTEN with nothing written, and their changes went into the next ETABS command's save, which
                    // refused them by name (delete_objects on 00-base, rerun 2026-12-15: SAP2000's cables, links and solids).
                    // They are that program's, tested in its run; the .EDB is read again once the model is ETABS's again, when
                    // they changed it and nothing of ETABS's was left unsaved before.
                    if (engine.Model.Target is { Length: > 0 } target && target != "etabs")
                    {
                        otherSince ??= fileText == was ? was : "";
                        Row(name, "OTHER PROGRAM", $"the model is made for {CsiProMax.Model.StructuralModel.TargetName(target)} here (the field steps' forms of that program): the Engine saves it into that program's file, not the .EDB; tested in that program's run");
                        return;
                    }
                    if (otherSince is { } since) { otherSince = null; if (since.Length > 0 && since != now) { reloadBeforeNext = true; Row(name, "OTHER PROGRAM", "the model is ETABS's again: the .EDB is read again, without the other program's changes"); return; } }
                    if (now == was && (otherWas is not null && lastOther != otherWas || name is "set_model_program" or "define_work_plane")) { Row(name, "OTHER PROGRAM", "changes only what the Modeler or SAP2000/SAFE hold (work planes, target program, SAP2000/SAFE extras), not ETABS data: tested in that program's run"); return; }
                    // A SAP2000 step of the field steps (foundations, extrude along a path) works on the Modeler's own SAP2000
                    // model from its .s2k, not on this ETABS model: it is SAP2000's, tested in SAP2000's run (0.4.115 test:
                    // three "changed nothing" rows per model; Ahmed 2026-12-14 "Make Test for everything").
                    if (now == was && ctx.Link is CsiProMax.Assistant.Etabs.OfflineEtabs { Model.Target: "sap2000" }) { Row(name, "OTHER PROGRAM", "SAP2000's own (foundations, extrude along a path): the field steps run it on the Modeler's SAP2000 model, not on the ETABS model; tested in SAP2000's run"); return; }
                    if (++counter % shard[1] != shard[0]) { if (now != was) unsaved.Add(name); return; }
                    // CPM_COMMANDS_NOSAVE=1: the steps and their checks only, no save (minutes, not hours): what the
                    // test itself gets wrong on the run copy, before a run that saves.
                    if (Environment.GetEnvironmentVariable("CPM_COMMANDS_NOSAVE") == "1") { if (now == was) Row(name, "FAILED", "not tested: the test's input changed nothing in the Engine model"); else Row(name, "CHANGED", ""); return; }
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    try
                    {
                        var said = engine.SaveIntoOpenedFile();
                        // Rows the file already holds as its own records (a load case's form rows equal to its case) are its: no drop (2026-12-17).
                        var wrote = !(said is not null && said.Contains("already holds") && !said.Contains(CsiProMax.Assistant.Etabs.OfflineEtabs.HeldSaid));
                        var (outcome, detail) = SaveRow(now != was, wrote, now == fileText, unsaved, said, Changed(was, now));
                        Row(name, outcome, $"{detail} ({watch.Elapsed.TotalSeconds:0.0} s)");
                        if (wrote) { fileText = Text(); unsaved.Clear(); ReopenCheck.Row(name, engine.Model, work); }
                        // A save may put the Engine's words as the program's (a notional pattern's rows, EdbSave.NotionalWords):
                        // the next command's change is told from the model as saved (0.4.115 test: define_table_rows' notional
                        // and response spectrum rows read as silent drops of what the save had put in).
                        lastText = Text();
                    }
                    catch (Exception ex)
                    {
                        Row(name, "FAILED", "refused: " + ex.Message.Replace('\n', ' '));
                        // The model goes back to the file before the next command, not now: the step's own check still
                        // looks at the model the tool made (and at the model object it holds), so a refused save is one
                        // failure, not a second one for the check (every-command test on 00-base 2026-12-06: after a
                        // refused brace, add_joints, replicate, move, divide and merge all failed their checks).
                        reloadBeforeNext = true;
                    }
                };
                // The first lines that differ, so a silent drop says what was dropped.
                static string Changed(string? was, string now)
                {
                    var before = (was ?? "").Split('\n').ToHashSet();
                    var added = now.Split('\n').Where(l => !before.Contains(l)).Take(3).Select(l => l.Trim());
                    return string.Join(" / ", added);
                }
                // CPM_COMMANDS_FINAL=1: one more save after the last command, with whatever is still unsaved (with a shard
                // such as 0/100000, the one save of the run: every gap said in one go, in minutes).
                try
                {
                    CsiProMax.Assistant.ModelerFieldSteps.Run(ctx, engine);
                    if (shard[0] == 0)
                        foreach (var step in ctx.Steps.Where(st => st.Ok && !st.Skipped && IsExport(st.Name) && !Skip(st.Name)).ToList())
                            RowAll(step.Name, "WRITTEN", "export checked: " + step.Detail.Replace('\n', ' '));
                    if (Environment.GetEnvironmentVariable("CPM_COMMANDS_FINAL") == "1" && engine.Model.OpenedFrom is not null)
                        try { RowAll("FINAL", "WRITTEN", engine.SaveIntoOpenedFile() ?? ""); }
                        catch (Exception ex) { RowAll("FINAL", "FAILED", "refused: " + ex.Message.Replace('\n', ' ')); }
                }
                finally
                {
                    var report = new System.Text.StringBuilder("# Engine commands saved into the run copy's .EDB\n\n| Tool | Outcome | Detail |\n| --- | --- | --- |\n");
                    foreach (var (t, o, d) in rows) report.Append($"| {t} | {o} | {d.Replace("|", "/")} |\n");
                    report.Append($"\nWritten {rows.Count(r => r.Outcome == "WRITTEN")}, failed {rows.Count(r => r.Outcome == "FAILED")}.\n");
                    File.WriteAllText(Path.Combine(reportFolder, $"engine-commands-{shard[0]}of{shard[1]}.md"), report.ToString());
                    Directory.Delete(folderRun, true);
                    File.Delete(work);
                }
                var bad = rows.Where(r => r.Outcome is "REFUSED" or "NOT ON THE EDB").ToList();
                Check(bad.Count == 0, $"{bad.Count} commands not written: " + string.Join("; ", bad.Take(8).Select(r => r.Tool + ": " + r.Detail)));
            });

        // Replicate radial and mirror of a column standing on the base (every-button test, 2026-12-05): the copy's base
        // joint keeps the restraint the Engine gave it and the column its local axis angle, as read back.
        foreach (var mode in new[] { "radial", "mirror" })
            yield return ($"edb save: a base column replicated {mode} is written with its own base restraint and angle", () =>
            {
                var model = EdbSave.Open(copy);
                var column = model.LineAssigns.First(x => model.Line(x.Label) is { Kind: LineKind.Column, StoriesBelowI: 1 } && model.StoryIndex(x.Story) == 1);
                var (minX, minY) = (model.Points.Min(p => p.X), model.Points.Min(p => p.Y));
                var o = new ModelOps.Obj(true, column.Label, column.Story);
                var made = mode == "radial" ? ModelOps.ReplicateRadial(model, [o], minX - 20, minY - 20, 180, 1) : ModelOps.ReplicateMirror(model, [o], minX - 30, 0, minX - 30, 1);
                Check(made.Count == 1, "no copy");
                var r = EdbSave.Save(copy, model, Out("replicate-" + mode));
                Check(r.Written, "refused: " + string.Join("; ", r.Refused));
            });

        // Edit Shells > Divide into 2 by 1 (replace_floors): the two new floors' middle corners are new joints.
        yield return ("edb save: a floor replaced by two on new corner joints is written", () =>
        {
            var model = EdbSave.Open(copy);
            var floor = model.AreaAssigns.First(x => model.Area(x.Label) is { Kind: not AreaKind.Wall } fa && fa.StoriesBelow.All(b => b == 0) && fa.PointNames.Count == 4);
            var pts = model.Area(floor.Label)!.PointNames.Select(n => model.Point(n)!).ToList();
            var (x0, x1, y0, y1) = (pts.Min(p => p.X), pts.Max(p => p.X), pts.Min(p => p.Y), pts.Max(p => p.Y)); var xm = (x0 + x1) / 2;
            var made = ModelOps.ReplaceFloors(model, [new ModelOps.Obj(false, floor.Label, floor.Story)], [[(x0, y0), (xm, y0), (xm, y1), (x0, y1)], [(xm, y0), (x1, y0), (x1, y1), (xm, y1)]]);
            Check(made.Count == 2, "not two floors");
            var r = EdbSave.Save(copy, model, Out("replace-floors"));
            Check(r.Written, "refused: " + string.Join("; ", r.Refused));
        });

        // Draw > Draw Braces (add_braces) on the top story across the model's plan, as the every-button test draws it.
        // Joint Assignments - Floor Meshing Option on joints the file has (every-command test 2026-12-06: define_table_rows set
        // four LVL 02-TOC joints to Yes, and nothing wrote them): written into the joints' field 48, read back as set.
        yield return ("edb save: a joint's floor meshing option is written", () =>
        {
            var model = EdbSave.Open(copy);
            static bool In(PointAssign a) => a.Extra.Any(l => l.Contains("INCLUDEINANALYSISMESH"));
            // Joints out of the mesh go in; one in it goes out.
            var outOf = model.PointAssigns.Where(a => !In(a)).Take(3).ToList();
            var inIt = model.PointAssigns.First(In);
            foreach (var a in outOf) a.Extra.Add(["INCLUDEINANALYSISMESH", "\"Yes\""]);
            inIt.Extra.RemoveAll(l => l.Contains("INCLUDEINANALYSISMESH"));
            var (story, points) = ("", outOf.Select(a => a.Point + "@" + a.Story).ToList());
            var r = EdbSave.Save(copy, model, Out("floor-mesh"));
            Check(r.Written, $"not written ({story}, {string.Join(" ", points)}): edits {string.Join("; ", r.Edits)}; refused " + string.Join("; ", r.Refused));
            var back = EdbSave.Open(Out("floor-mesh"));
            foreach (var a in outOf)
                Check(back.PointAssigns.Any(b => b.Point == a.Point && b.Story == a.Story && In(b)), $"joint {a.Point} at {a.Story} not in the mesh when read back");
            Check(!back.PointAssigns.Any(b => b.Point == inIt.Point && b.Story == inIt.Story && In(b)), $"joint {inIt.Point} at {inIt.Story} still in the mesh");
            var again = EdbSave.Save(Out("floor-mesh"), back, Out("floor-mesh-2"));
            Check(again.Edits.Count == 0 && again.Refused.Count == 0, "second save: " + string.Join(" | ", again.Refused.Concat(again.Edits)));
        });

        yield return ("edb save: a new brace on new joints is written", () =>
        {
            var model = EdbSave.Open(copy);
            var top = model.Stories[^1].Name;
            var section = model.LineAssigns.First(x => model.Line(x.Label)?.Kind == LineKind.Brace).Section!;
            var (minX, maxX, minY) = (model.Points.Min(p => p.X), model.Points.Max(p => p.X), model.Points.Min(p => p.Y));
            var (pi, pj) = (model.PointAt(minX, minY), model.PointAt(maxX, minY));
            var label = "D" + (model.Lines.Count + 1000);
            model.Lines.Add(new LineObject { Label = label, Kind = LineKind.Brace, PointI = pi.Name, PointJ = pj.Name, StoriesBelowI = 1 });
            model.LineAssigns.Add(new LineAssign { Label = label, Story = top, Section = section, Extra = [ModelEdit.LineAssignDefaults(LineKind.Brace)] });
            var r = EdbSave.Save(copy, model, Out("brace"));
            Check(r.Written, "refused: " + string.Join("; ", r.Refused));
        });

        // A brace drawn straight up (both ends on one plan spot) is a column in ETABS: R32 drew D900 vertically and ETABS
        // kept column C114, the lowest free column label (every-button test 2026-12-06 refused D638/D639 as braces).
        yield return ("edb save: a vertical brace is written as the column ETABS makes of it (R32's label C114)", () =>
        {
            var model = EdbSave.Open(copy);
            var top = model.Stories[^1].Name;
            var section = model.LineAssigns.First(x => model.Line(x.Label)?.Kind == LineKind.Brace).Section!;
            model.Points.Add(new PlanPoint { Name = "99990", X = 990, Y = 990 });
            var label = "D" + (model.Lines.Count + 1000);
            model.Lines.Add(new LineObject { Label = label, Kind = LineKind.Brace, PointI = "99990", PointJ = "99990", StoriesBelowI = 1 });
            model.LineAssigns.Add(new LineAssign { Label = label, Story = top, Section = section, Extra = [ModelEdit.LineAssignDefaults(LineKind.Brace)] });
            var r = EdbSave.Save(copy, model, Out("vertical-brace"));
            Check(r.Written, "refused: " + string.Join("; ", r.Refused));
            var back = EdbSave.Open(Out("vertical-brace"));
            Check(back.Line("C114") is { Kind: LineKind.Column } && back.LineAssigns.Any(x => x.Label == "C114" && x.Section == section), "no column C114 of " + section + " in the file");
        });

        // A truss template's vertical (a brace inside one story from a point below the level up to the level) is a column
        // in ETABS too (R32 drew exactly that: column C114 between plan points 830 at DZ 1.5 and 1027).
        yield return ("edb save: a vertical brace inside one story is written as the column ETABS makes of it (R32)", () =>
        {
            var model = EdbSave.Open(copy);
            var top = model.Stories[^1].Name;
            var section = model.LineAssigns.First(x => model.Line(x.Label)?.Kind == LineKind.Brace).Section!;
            model.Points.Add(new PlanPoint { Name = "99990", X = 990, Y = 990, Below = 1.5 });
            model.Points.Add(new PlanPoint { Name = "99991", X = 990, Y = 990 });
            var label = "D" + (model.Lines.Count + 1000);
            model.Lines.Add(new LineObject { Label = label, Kind = LineKind.Brace, PointI = "99990", PointJ = "99991", StoriesBelowI = 0 });
            model.LineAssigns.Add(new LineAssign { Label = label, Story = top, Section = section, Extra = [ModelEdit.LineAssignDefaults(LineKind.Brace)] });
            var r = EdbSave.Save(copy, model, Out("vertical-brace-in-story"));
            Check(r.Written, "refused: " + string.Join("; ", r.Refused));
            var back = EdbSave.Open(Out("vertical-brace-in-story"));
            Check(back.Line("C114") is { Kind: LineKind.Column, StoriesBelowI: 0 }, "no column C114 inside the story in the file");
        });

        // An area put into a group the file has (every-button test 2026-12-06: GROUP "Drop" AREA "F57" "LVL 02-TOC").
        yield return ("edb save: an area put into a group the file has is written", () =>
        {
            var model = EdbSave.Open(copy);
            var groups = model.Passthrough.First(r => r.Lines.Any(l => l.TrimStart().StartsWith("GROUP ", StringComparison.Ordinal) && l.Contains(" AREA ")));
            var group = E2kText.Tokenize(groups.Lines.First(l => l.TrimStart().StartsWith("GROUP ", StringComparison.Ordinal) && l.Contains(" AREA ")))[1];
            static string N(string l) => System.Text.RegularExpressions.Regex.Replace(l.Trim(), @"\s+", " ");
            var area = model.AreaAssigns.First(a => !groups.Lines.Any(l => N(l).Contains($"AREA \"{a.Label}\" \"{a.Story}\"")));
            // and a member the group holds already, put in a second time (the Engine did so with F57 in Drop): ETABS keeps it once.
            var twice = groups.Lines.First(l => N(l).StartsWith($"GROUP {group} AREA ", StringComparison.Ordinal));
            var line = $"GROUP {group} AREA \"{area.Label}\" \"{area.Story}\"";
            var at = groups.Lines.FindLastIndex(l => l.Contains($"GROUP {group} "));
            groups.Lines.Insert(at + 1, "  " + line);
            groups.Lines.Insert(at + 1, twice);
            var r = EdbSave.Save(copy, model, Out("group-area"));
            Check(r.Written, "refused: " + string.Join("; ", r.Refused) + " | edits: " + string.Join("; ", r.Edits));
            var back = EdbSave.Open(Out("group-area"));
            Check(back.Passthrough.Any(x => x.Lines.Any(l => N(l) == line)), "the group does not hold the area in the file: " + line);
        });

        // Define > Frame Sections > Rebar (define_frame_rebar): a column section's cover and tie material, as read back.
        yield return ("edb save: a column section's rebar changed is written", () =>
        {
            var model = EdbSave.Open(copy);
            var section = model.FrameSections.First(f => DefineTables.Rebar(model, f.Name)?.GetValueOrDefault("TYPE") == "Column").Name;
            var bars = DefineTables.Rebar(model, section)!;
            DefineTables.SetRebar(model, section, new Dictionary<string, string> { ["TYPE"] = "Column", ["COVER"] = "0.045", ["CONFINEBARMATERIAL"] = bars["LONGBARMATERIAL"] });
            var r = EdbSave.Save(copy, model, Out("rebar"));
            Check(r.Written, "refused: " + string.Join("; ", r.Refused));
        });

        // Assign > Frame > End Length Offsets on a beam with none (assign_frame_data in the every-button test).
        yield return ("edb save: end length offsets on a beam with none are written", () =>
        {
            var model = EdbSave.Open(copy);
            var beam = model.LineAssigns.First(x => model.Line(x.Label)?.Kind == LineKind.Beam && x.Extra.All(l => E2kText.Value(l, "LENGTHOFFI") is null && E2kText.Value(l, "RIGIDZONE") is null));
            beam.Extra.Add(["LENGTHOFFI", "0.137", "LENGTHOFFJ", "0.163", "RIGIDZONE", "0.45"]);
            var r = EdbSave.Save(copy, model, Out("offsets"));
            Check(r.Written, "refused: " + string.Join("; ", r.Refused));
        });

        // Draw > Draw Floor Openings (draw_opening, CPM-OPEN in the every-button test) on four new plan points.
        yield return ("edb save: an opening on new plan points is written", () =>
        {
            var model = EdbSave.Open(copy);
            var story = model.Stories[3].Name;
            SlabDefs.SetOpening(model, "CPM-OPEN", story, [[994, 991], [995, 991], [995, 992], [994, 992]]);
            var r = EdbSave.Save(copy, model, Out("opening"));
            Check(r.Written, "refused: " + string.Join("; ", r.Refused));
        });

        // A slab line release (set_slab_line_release, CPM-LR): ETABS took it through its table on R26's null line and saved
        // R27, which also rebuilt the mesh and story data on that table apply; the null line's frame and bay must match.
        yield return ("edb save: R27-R29 slab line releases written as ETABS saves them, and read", () =>
        {
            foreach (var (save, sl, ml, sr, mr) in new[] { ("R27-null-line-release", true, true, false, false), ("R28-release-shear-left", true, false, false, false), ("R29-release-moment-right", false, false, false, true) })
            {
                if (!File.Exists(Path.Combine(saves, save + ".EDB"))) continue;
                var model = ProgramModel.Open(Path.Combine(saves, "R26-null-line.EDB"));
                new EdbEdits(model).SetSlabLineRelease("1722", sl, ml, sr, mr);
                var theirs = ProgramModel.Open(Path.Combine(saves, save + ".EDB"));
                var left = ProgramFileDiff.Of(model, theirs, new HashSet<int> { 9, 10, 11 })
                    .Where(d => d.Section == 4 && d.Path.StartsWith("/1/1721/") && !d.Path.Contains("/Curve/") || d.Section == 3 && d.Path.StartsWith("/4/")).ToList();
                Check(left.Count == 0, $"{save}: {left.Count} differences, first {string.Join("; ", left.Take(5).Select(d => $"{d.Section}{d.Path}: {d.Ours} | {d.Theirs}"))}");
            }
            var read = EdbModel.Read(ProgramFile.Read(Path.Combine(saves, "R27-null-line-release.EDB")));
            var r = SlabDefs.LineReleases(read);
            Check(r.Count == 1 && r[0] is { Line: "L1", Story: "LVL 02-TOC", ShearLeft: true, MomentLeft: true, ShearRight: false, MomentRight: false }, "read: " + string.Join("; ", r));
            Check(SlabDefs.NullLines(read).Any(n => n.Name == "L1"), "the null line L1 is not read");
        });

        // Frame releases and a spandrel label on beam 711 (B612 at LVL 02-TOC), as ETABS 23.2 saved them from R00 (requests
        // 14 and 15, 2026-12-05): R30 M2 and M3 at both ends ("PINNED"), R31 M2 at I, R33 spandrel CPM-S1 (a new label).
        yield return ("edb save: R30, R31 releases and R33 spandrel written as ETABS saves them, and read", () =>
        {
            if (!File.Exists(Path.Combine(saves, "R33-spandrel-beam.EDB"))) return;
            foreach (var (save, m2, m3) in new[] { ("R30-release-m2m3-both", 3, 3), ("R31-release-m2i", 1, 0), ("R33-spandrel-beam", 0, 0) })
            {
                var model = ProgramModel.Open(Path.Combine(saves, "R00-resave-unchanged.EDB"));
                var edits = new EdbEdits(model);
                if (m2 + m3 > 0) edits.SetFrameReleases("711", m2, m3);
                else { edits.AddSpandrelLabel("CPM-S1"); edits.SetFrameSpandrel("711", "CPM-S1"); }
                var theirs = ProgramModel.Open(Path.Combine(saves, save + ".EDB"));
                var left = ProgramFileDiff.Of(model, theirs, new HashSet<int> { 9, 10, 11 }).Where(d => d.Section is 4 or 8).ToList();
                Check(left.Count == 0, $"{save}: {left.Count} differences, first {string.Join("; ", left.Take(5).Select(d => $"{d.Section}{d.Path}: {d.Ours} | {d.Theirs}"))}");
                var read = EdbModel.Read(ProgramFile.Read(Path.Combine(saves, save + ".EDB")));
                var b612 = read.LineAssigns.First(x => x.Label == "B612" && x.Story == "LVL 02-TOC");
                var want = save switch { "R30-release-m2m3-both" => ("RELEASE", "PINNED"), "R31-release-m2i" => ("RELEASE", "M2I"), _ => ("SPANDREL", "CPM-S1") };
                Check(b612.Extra.Any(l => E2kText.Value(l, want.Item1) is { } v && E2kText.Unquote(v) == want.Item2), $"{save}: B612 reads {string.Join(" | ", b612.Extra.Select(l => string.Join(" ", l)))}");
            }
        });

        // Assign > Frame > Releases (M2 and M3 at both ends, as the truss template's members) and a spandrel label of a
        // new name on a beam of the run copy, through the Engine's save.
        yield return ("edb save: pinned releases and a new spandrel on run-copy beams are written", () =>
        {
            var model = EdbSave.Open(copy);
            var beams = model.LineAssigns.Where(x => model.Line(x.Label)?.Kind == LineKind.Beam && x.Extra.All(l => E2kText.Value(l, "RELEASE") is null && E2kText.Value(l, "SPANDREL") is null)).Take(2).ToList();
            beams[0].Extra.Add(["RELEASE", "\"M2I M3I M2J M3J\""]);
            beams[1].Extra.Add(["SPANDREL", "\"CPM-S1\""]);
            var names = model.Passthrough.Find(x => x.Heading == "PIER/SPANDREL NAMES") ?? throw new Exception("the run copy has no pier/spandrel names");
            names.Lines.Add("  SPANDRELNAME  \"CPM-S1\"");
            var r = EdbSave.Save(copy, model, Out("pinned-spandrel"));
            Check(r.Written, "refused: " + string.Join("; ", r.Refused));
        });

        // Draw > Draw Null Lines (draw_null_line, CPM-LR in the every-button test) on two new plan points, as R26.
        yield return ("edb save: a null line on new plan points with a slab line release is written", () =>
        {
            var model = EdbSave.Open(copy);
            var story = model.Stories[3].Name;
            SlabDefs.SetNullLine(model, "CPM-LR", story, [994, 991], [994, 993]);
            SlabDefs.SetLineRelease(model, new SlabDefs.LineRelease("CPM-LR", story, true, true, false, false));
            var r = EdbSave.Save(copy, model, Out("null-line"));
            Check(r.Written, "refused: " + string.Join("; ", r.Refused));
            var back = EdbSave.Open(Out("null-line"));
            Check(SlabDefs.LineReleases(back).Any(x => x is { Line: "CPM-LR", ShearLeft: true, MomentLeft: true, ShearRight: false }), "the release is not read back");
        });

        // Edit > Auto Relabel All (relabel_objects): the bays take the new labels, swaps included.
        yield return ("edb save: relabel_objects on the run copy is written", () =>
        {
            var model = EdbSave.Open(copy);
            var (n, _) = ModelOps.Relabel(model);
            Check(n > 0, "nothing relabelled");
            var r = EdbSave.Save(copy, model, Out("relabel"));
            Check(r.Written, "refused: " + string.Join("; ", r.Refused.Take(5)));
            var back = EdbSave.Open(Out("relabel"));
            Check(EdbSave.Differences(back, model).Count == 0, "read back differs");
        });

        yield return ("edb save: the run copy opened and saved unchanged writes nothing", () =>
        {
            var model = EdbSave.Open(copy);
            var r = EdbSave.Save(copy, model, Out("same"));
            Check(!r.Written && r.Refused.Count == 0 && r.Edits.Count == 0, "unchanged: " + string.Join("; ", r.Refused.Concat(r.Edits)));
        });

        yield return ("edb save: Engine changes on the run copy are written and read back as the Engine has them", () =>
        {
            var model = EdbSave.Open(copy);
            model.LoadPatterns.Add(new LoadPattern { Name = "ENGINE LIVE", Type = "Live", SelfWeight = 0 });
            var linear = model.Combos.First(c => c.Lines.Any(l => E2kText.Value(l, "TYPE") is { } t && t.Contains("Linear Add")) && c.Lines.Any(l => E2kText.Value(l, "LOADCASE") is not null));
            model.Combos.Add(new LoadCombo { Name = "ENGINE COMBO", Lines = linear.Lines.Select(l => E2kText.Value(l, "TYPE") is not null ? new List<string> { "TYPE", "\"Linear Add\"" } : l.ToList()).ToList() });
            var beam = model.LineAssigns.First(a => model.LineAssigns.Any(b => b.Section != a.Section && b.Section is not null));
            var other = model.LineAssigns.First(b => b.Section != beam.Section && b.Section is not null).Section;
            beam.Section = other;
            var output = Out("changed");
            var r = EdbSave.Save(copy, model, output);
            Check(r.Written, "not written: " + string.Join("; ", r.Refused));
            Check(r.Edits.Count(e => !e.StartsWith("results cleared")) == 3, "edits: " + string.Join("; ", r.Edits));
            var back = EdbSave.Open(output);
            Check(EdbSave.Differences(back, r.Saved!).Count == 0 && back.LoadPatterns.Any(p => p.Name == "ENGINE LIVE"), "read back differs");
            // CPM_EDBSAVE_KEEP: a folder the written file is kept in, for the proof that ETABS opens it.
            if (Environment.GetEnvironmentVariable("CPM_EDBSAVE_KEEP") is { Length: > 0 } keep)
            {
                File.Copy(output, Path.Combine(keep, "run-copy-engine-save.EDB"), overwrite: true);
                File.WriteAllLines(Path.Combine(keep, "run-copy-engine-save.edits.txt"), r.Edits);
            }
            File.Delete(output);
        });

        yield return ("edb save: the Engine opens the run copy itself and Save writes its changes into that .EDB", () =>
        {
            var work = Out("engine-open");
            File.Copy(copy, work, overwrite: true);
            var opened = CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read by CSI ProMax itself");
            Check(opened.Model.OpenedFrom?.Path == Path.GetFullPath(work), "opened from");
            var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs(opened.Model);
            engine.Model.LoadPatterns.Add(new LoadPattern { Name = "ENGINE SAVE", Type = "Dead", SelfWeight = 0 });
            engine.Save();
            Check(engine.Path.Length == 0 && engine.LastSave.Contains("1 change"), "saved: " + engine.LastSave);
            var back = EdbSave.Open(work);
            Check(back.LoadPatterns.Any(p => p.Name == "ENGINE SAVE") && back.LoadCases.Any(c => c.Name == "ENGINE SAVE"), "pattern and its case in the file");
            // Saving again with no change writes nothing and refuses nothing (the case ETABS adds is the model's now).
            engine.Save();
            Check(engine.LastSave.Contains("nothing to save"), "second save: " + engine.LastSave);
            File.Delete(work);
        });

        // Every-button test (Ahmed 2026-12-06): the field test's set_program_form, the steel code AISC 360-16 with its
        // preference table's PatLLF 0.75, was refused on the run copy as "read back: only in the Engine: STEELPREFERENCE
        // SRLIMIT 0.95". Saved by the Engine into the run copy it is written with no refusal, and the file's PatternLLF
        // is 0.75 as in ETABS 23.2's own save J01-steel-patllf.
        yield return ("edb save: the steel code AISC 360-16 with PatLLF 0.75 from set_program_form saves into the run copy", () =>
        {
            var work = Out("steel-patllf");
            File.Copy(copy, work, overwrite: true);
            try
            {
                var opened = CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read by CSI ProMax itself");
                var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs(opened.Model);
                var tool = CsiProMax.Assistant.Tools.DefineTools.All.First(t => t.Name == "set_program_form");
                using var args = System.Text.Json.JsonDocument.Parse("""{"design":"steel","code":"AISC 360-16","table":"Steel Frame Design Preferences - AISC 360-16","values":{"PatLLF":"0.75"}}""");
                tool.Run(args.RootElement, engine);
                var said = engine.SaveIntoOpenedFile();
                var p = ProgramModel.Open(work).Section(8).All("SteelPreferences").Single();
                // The run copy is AISC 360-22 with a limit of 1: ETABS's change to 360-16 puts back 0.95 (H15a), and the
                // Engine's form takes it.
                Check(p.Field("Code")!.Text == "AISC 360-16" && p.Field("SRLimit")!.Double == 0.95, $"code {p.Field("Code")!.Text}, limit {p.Field("SRLimit")!.Double} in the file ({said})");
                Check(ProgramForms.E2kPreferences(engine.Model, "steel").GetValueOrDefault("SRLIMIT") == "0.95", "the Engine's limit after the save: " + ProgramForms.E2kPreferences(engine.Model, "steel").GetValueOrDefault("SRLIMIT"));
                var j01 = ProgramModel.Open(Path.Combine(folder, "..", "..", "edb-older-versions", "samples", "defs-J", "J01-steel-patllf.EDB")).Section(8).All("SteelPreferences").Single();
                Check(p.Field("PatternLLF")!.Double == 0.75 && j01.Field("PatternLLF")!.Double == 0.75, $"PatternLLF {p.Field("PatternLLF")!.Double} in the file, {j01.Field("PatternLLF")!.Double} in J01");
                // The field test then sets the limit 0.95 on the .e2k line: the file already holds it.
                tool.Run(System.Text.Json.JsonDocument.Parse("""{"design":"steel","items":{"e2k:SRLIMIT":"0.95"}}""").RootElement, engine);
                var again = engine.SaveIntoOpenedFile();
                Check(again is not null, "second save: " + again);
            }
            finally { File.Delete(work); }
        });

        // Every-button test (Ahmed 2026-12-06): the field test's per-frame form rows on beam B608@LVL 03-TOC. Output
        // Stations' Min Stations 7 is written as ETABS's own MINNUMSTA (edits3 136) and the beam overwrite's LLRF 0.8 as
        // ETABS keeps it (edits3 184: the frame's concrete design record, field 14 -LLRF). Added mass, fixity and
        // insertion rows are EdbAssignRowsTests'.
        yield return ("edb save: the field test's frame rows on B608 (output stations, beam LLRF) save into the run copy", () =>
        {
            var work = Out("frame-rows");
            File.Copy(copy, work, overwrite: true);
            try
            {
                var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
                engine.Replace((CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model, "");
                var tool = CsiProMax.Assistant.Tools.PropertyTools.All.First(t => t.Name == "assign_frame_data");
                void Run(string json) { using var d = System.Text.Json.JsonDocument.Parse(json); tool.Run(d.RootElement, engine); }
                var obj = "\"B608@LVL 03-TOC\"";
                var cCode = ProgramForms.Code(engine.Model, "concrete") is { Length: > 0 } cc ? cc : ProgramForms.Codes(engine.Model.Target, "concrete").FirstOrDefault() ?? "";
                var owTable = ProgramForms.OverwriteTables(engine.Model.Target, "concrete", cCode).First(t => !t.Contains("Column", StringComparison.Ordinal));
                Run("""{"objects":[""" + obj + """],"tables":{""" + "\"" + owTable + "\"" + """:[{"LLRF":"0.8"}]}}""");
                Run("""{"objects":[""" + obj + """],"tables":{"Frame Assignments - Output Stations":[{"StationOpt":"Min Stations","MinStations":"7"}]}}""");
                var said = engine.SaveIntoOpenedFile();
                var file = ProgramModel.Open(work);
                var unique = EdbModel.E2kWithNames(ProgramFile.Read(work)).Names.Frames[("B608", "LVL 03-TOC")];
                Check(EdbEdits.FrameLlrfOf(file, unique) is { } llrf && Math.Abs(llrf - 0.8) < 1e-12, $"LLRF {EdbEdits.FrameLlrfOf(file, unique)} in the file ({said})");
                var back = EdbSave.Open(work).LineAssigns.Single(a => a.Label == "B608" && a.Story == "LVL 03-TOC");
                Check(back.Extra.SelectMany(l => l).ToList() is var w && E2kText.Value(w, "MINNUMSTA") == "7" && E2kText.Value(w, "MAXSTASPC") is null, "MINNUMSTA 7 read back: " + string.Join(" ", back.Extra.SelectMany(l => l)));
                // ETABS's own records: 184 holds beam 31's LLRF 0.7 as -0.7 in the same field, 136 MINNUMSTA 5.
                var s184 = Path.Combine(folder, "..", "..", "edb-older-versions", "samples", "edits3", "184-conc-beam-ow-ACI318-14-b31.EDB");
                if (File.Exists(s184)) Check(EdbEdits.FrameLlrfOf(ProgramModel.Open(s184), "31") == 0.7, "184 does not read 0.7 for beam 31");
                Check(engine.SaveIntoOpenedFile() is not null, "second save");
            }
            finally { File.Delete(work); }
        });

        yield return ("edb save: a change the writer does not make is named and nothing is written", () =>
        {
            var model = EdbSave.Open(copy);
            model.Combos.RemoveAt(0);
            var output = Out("refused");
            File.Delete(output);
            var r = EdbSave.Save(copy, model, output);
            Check(!r.Written && r.Refused.Any(x => x.Contains("deleting combination")), "refusal: " + string.Join("; ", r.Refused));
            Check(!File.Exists(output), "a file was written");
        });
    }
}

/// <summary>Each kind of Engine change on Ahmed's run copy on its own, written into the .EDB or refused, printed
/// (CPM_EDBSAVE_PROBE=1 with CPM_BIG_TEST). A survey for the work, not a check.</summary>
static class EdbSaveProbe
{
    public static IEnumerable<(string, Action)> All()
    {
        var folder = Environment.GetEnvironmentVariable("CPM_BIG_TEST");
        if (string.IsNullOrEmpty(folder) || Environment.GetEnvironmentVariable("CPM_EDBSAVE_PROBE") != "1") yield break;
        var copy = Path.Combine(folder, "models", "run-copy.EDB");
        yield return ("edb save probe: every kind of change", () =>
        {
            const string S = "LVL 02-TOC";
            var m0 = EdbSave.Open(copy);
            var cols = m0.LineAssigns.Where(a => a.Story == S && m0.Line(a.Label)?.Kind == LineKind.Column).Select(a => m0.Point(m0.Line(a.Label)!.PointI)!).ToList();
            var (c1, c2) = (cols[0], cols.OrderBy(p => Math.Abs(p.X - cols[0].X) + Math.Abs(p.Y - cols[0].Y)).Skip(1).First());
            var c3 = cols.Where(p => p != c1 && p != c2).OrderBy(p => Math.Abs(p.X - c1.X) + Math.Abs(p.Y - c1.Y)).First();
            var beam = m0.LineAssigns.First(a => a.Story == S && m0.Line(a.Label)?.Kind == LineKind.Beam);
            var slab = m0.AreaAssigns.First(a => a.Story == S && m0.Areas.Find(x => x.Label == a.Label)?.Kind == AreaKind.Floor);
            var conc = m0.Materials.First(x => x.IsConcrete).Name;
            var pattern = m0.LoadPatterns[0].Name;
            var joint = m0.PointAssigns.First(a => a.Story == S);
            var kinds = new (string, Action<StructuralModel>)[]
            {
                ("new beam between two columns", m => m.AddBeam(c1.X, c1.Y, c2.X, c2.Y, S, beam.Section!)),
                ("new beam on two new points", m => m.AddBeam(990, 990, 995, 990, S, beam.Section!)),
                ("new beam from a column to a new point", m => m.AddBeam(c1.X, c1.Y, 990, 995, S, beam.Section!)),
                ("new column at a new point", m => m.AddColumn(999, 999, S, m.LineAssigns.First(a => m.Line(a.Label)?.Kind == LineKind.Column).Section!)),
                ("new slab over three columns", m => m.AddSlab([(c1.X, c1.Y), (c2.X, c2.Y), (c3.X, c3.Y)], S, slab.Section!)),
                ("new wall between two columns", m => m.AddWall(c1.X, c1.Y, c2.X, c2.Y, S, m.ShellSections.First(x => x.IsWall).Name)),
                ("delete the last beam", m => { var l = m.LineAssigns.Last(a => m.Line(a.Label)?.Kind == LineKind.Beam); ModelOps.Remove(m, new ModelOps.Obj(true, l.Label, l.Story)); }),
                ("delete a beam in the middle", m => { var l = m.LineAssigns.First(a => a.Story == S && m.Line(a.Label)?.Kind == LineKind.Beam); ModelOps.Remove(m, new ModelOps.Obj(true, l.Label, l.Story)); }),
                ("delete the last slab", m => { var a = m.AreaAssigns.Last(a => m.Areas.Find(x => x.Label == a.Label)?.Kind == AreaKind.Floor); ModelOps.Remove(m, new ModelOps.Obj(false, a.Label, a.Story)); }),
                ("delete a slab in the middle", m => { var a = m.AreaAssigns.First(a => a.Story == S && m.Areas.Find(x => x.Label == a.Label)?.Kind == AreaKind.Floor); ModelOps.Remove(m, new ModelOps.Obj(false, a.Label, a.Story)); }),
                ("new concrete", m => m.AddConcrete("C 60 ENGINE", 60000, 36000000, 25)),
                ("new rectangle section", m => m.AddRectangularSection("R 450x750", conc, 0.75, 0.45, true)),
                ("new slab property", m => m.AddSlabSection("S 275 ENGINE", conc, 0.275)),
                ("new wall property", m => m.AddWallSection("W 325 ENGINE", conc, 0.325)),
                ("story height", m => m.Stories.First(x => x.Name == S).Height = 5.0),
                ("linear static case", m => m.LoadCases.Add(new LoadCase { Name = "ENGINE CASE", Lines = [["TYPE", "\"Linear Static\"", "INITCOND", "\"PRESET\""], ["LOADPAT", $"\"{pattern}\"", "SF", "1.5"]] })),
                ("frame uniform load", m => m.AddLineLoad(beam.Label, S, pattern, 7)),
                ("area uniform load", m => m.AddAreaLoad(slab.Label, S, pattern, 2)),
                ("frame temperature", m => m.LineLoads.Add(new LineLoad { Object = beam.Label, Story = S, Tokens = ["TYPE", "\"TEMP\"", "LC", $"\"{pattern}\"", "T", "15"] })),
                ("frame point load", m => m.LineLoads.Add(new LineLoad { Object = beam.Label, Story = S, Tokens = ["TYPE", "\"POINTF\"", "DIR", "\"GRAV\"", "LC", $"\"{pattern}\"", "FVAL", "20", "RDIST", "0.5"] })),
                ("joint force", m => m.PointLoads.Add(new PointLoad { Object = joint.Point, Story = S, Tokens = ["TYPE", "\"FORCE\"", "LC", $"\"{pattern}\"", "FZ", "-10"] })),
                ("beam release", m => m.LineAssigns.First(a => a.Label == beam.Label && a.Story == S).Extra.Add(["RELEASE", "\"M3I M3J\""])),
                ("area modifiers", m => m.AreaAssigns.First(a => a.Label == slab.Label && a.Story == S).Extra.Add(["M11MOD", "0.25", "M22MOD", "0.25"])),
            };
            foreach (var (name, change) in kinds)
            {
                var m = EdbSave.Open(copy);
                string result;
                try
                {
                    change(m);
                    var r = EdbSave.Save(copy, m, Path.Combine(Path.GetTempPath(), "cpm-probe.EDB"));
                    result = r.Written ? "WRITTEN " + string.Join("; ", r.Edits.Where(e => !e.StartsWith("results"))) : "REFUSED " + string.Join(" | ", r.Refused.Take(4));
                }
                catch (Exception ex) { result = "ERROR " + ex.GetType().Name + ": " + ex.Message; }
                Console.WriteLine($"  PROBE {name}: {result}");
            }
        });
    }
}

/// <summary>The tables a Run puts into ETABS for the change kinds the file writer does not make yet (LiveBridge.PutModel),
/// written as the CSV text it would set, for the PC operator to apply in ETABS 23.2 and prove (CPM_EDBSAVE_TABLES = an
/// output folder, with CPM_BIG_TEST; the open model's tables are the run copy's ETABS dump).</summary>
static class EdbSaveTablesProbe
{
    public static IEnumerable<(string, Action)> All()
    {
        var folder = Environment.GetEnvironmentVariable("CPM_BIG_TEST");
        var output = Environment.GetEnvironmentVariable("CPM_EDBSAVE_TABLES");
        if (string.IsNullOrEmpty(folder) || string.IsNullOrEmpty(output)) yield break;
        var copy = Path.Combine(folder, "models", "run-copy.EDB");
        yield return ("edb save tables probe: the rows a Run puts into ETABS", () =>
        {
            const string S = "LVL 02-TOC";
            var dump = Path.Combine(folder, "etabs-dump", "run-copy");
            var openTables = Directory.GetFiles(dump, "*.csv").ToDictionary(f => Path.GetFileNameWithoutExtension(f), f => CsiProMax.Assistant.Tools.LiveBridge.ParseCsv(File.ReadAllText(f)), StringComparer.OrdinalIgnoreCase);
            var rowsOpen = openTables.ToDictionary(kv => kv.Key, kv => CsiProMax.Assistant.Tools.LiveBridge.AsRows(kv.Value), StringComparer.OrdinalIgnoreCase);
            var m0 = EdbSave.Open(copy);
            var cols = m0.LineAssigns.Where(a => a.Story == S && m0.Line(a.Label)?.Kind == LineKind.Column).Select(a => m0.Point(m0.Line(a.Label)!.PointI)!).ToList();
            var (c1, c2) = (cols[0], cols.OrderBy(p => Math.Abs(p.X - cols[0].X) + Math.Abs(p.Y - cols[0].Y)).Skip(1).First());
            var c3 = cols.Where(p => p != c1 && p != c2).OrderBy(p => Math.Abs(p.X - c1.X) + Math.Abs(p.Y - c1.Y)).First();
            var conc = m0.Materials.First(x => x.IsConcrete).Name;
            var kinds = new (string, Action<StructuralModel>)[]
            {
                ("T10-delete-middle-beam", m => m.LineAssigns.RemoveAll(a => a.Label == "B612" && a.Story == S)),
                ("T11-delete-middle-slab", m => m.AreaAssigns.RemoveAll(a => a.Label == "F57" && a.Story == S)),
                ("T13-slab-3-corners", m => m.AddSlab([(c1.X, c1.Y), (c2.X, c2.Y), (c3.X, c3.Y)], S, "D600")),
                ("T14-wall-two-columns", m => m.AddWall(c1.X, c1.Y, c2.X, c2.Y, S, "W300")),
                ("T15-new-concrete", m => m.AddConcrete("C 60 ENGINE", 60000, 36000000, 25)),
                ("T17-new-rectangle", m => m.AddRectangularSection("R 450x750", conc, 0.75, 0.45, true)),
                ("T18-new-slab-property", m => m.AddSlabSection("S 275 ENGINE", conc, 0.275)),
                ("T16-story-height", m => m.Stories.First(x => x.Name == S).Height = 5.0),
            };
            var report = new List<string>();
            foreach (var (name, change) in kinds)
            {
                var was = EdbSave.Open(copy);
                var now = EdbSave.Open(copy);
                change(now);
                var dir = Path.Combine(output, name);
                Directory.CreateDirectory(dir);
                try
                {
                    var (wt, nt) = (CsiProMax.Assistant.Tools.LiveBridge.Text(was), CsiProMax.Assistant.Tools.LiveBridge.Text(now));
                    var uncarried = CsiProMax.CsiTables.EtabsTableCover.Uncarried(wt, nt, CsiProMax.CsiTables.EtabsTableRows.UniqueNames(now, rowsOpen));
                    var before = CsiProMax.Assistant.Tools.LiveBridge.EtabsRows!(was, rowsOpen);
                    var after = CsiProMax.Assistant.Tools.LiveBridge.EtabsRows!(now, rowsOpen);
                    var changes = CsiProMax.Assistant.Tools.LiveBridge.Changes(before, after);
                    var lines = new List<string> { $"uncarried: {string.Join("; ", uncarried)}" };
                    foreach (var (key, ch) in changes)
                    {
                        var present = openTables.TryGetValue(key, out var t) ? t : new CsiProMax.Assistant.Tools.LiveBridge.Csv(ch.SelectMany(c => (c.After ?? c.Before)!.Keys).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(), []);
                        var (merged, note, left) = CsiProMax.Assistant.Tools.LiveBridge.Apply(present, ch);
                        lines.Add($"{key}: {ch.Count} row change(s){(merged is null ? " REFUSED " + note : "")}{(left.Count > 0 ? " ignored " + string.Join(",", left) : "")}");
                        if (merged is not null) File.WriteAllText(Path.Combine(dir, key + ".csv"), CsiProMax.Assistant.Tools.LiveBridge.WriteCsv(merged));
                    }
                    File.WriteAllLines(Path.Combine(dir, "changes.txt"), lines);
                    report.Add($"{name}: " + string.Join(" | ", lines));
                }
                catch (Exception ex) { report.Add($"{name}: ERROR {ex.GetType().Name}: {ex.Message}"); }
            }
            File.WriteAllLines(Path.Combine(output, "index.txt"), report);
            foreach (var r in report) Console.WriteLine("  TABLES " + r);
        });
    }
}
