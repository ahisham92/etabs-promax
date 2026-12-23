using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.ProgramFiles;

/// <summary>
/// Every Engine command that changes the model, run on Ahmed's real SAP2000 models (Ahmed 2026-12-05: "it is revised
/// button by button"): the model is read from the .SDB, the command is run as the panel runs it, and Save must write
/// the change into the .SDB (no refusal, no .s2k), read back as the Engine has it. CPM_SAP_BUTTONS = the .SDB files,
/// separated by '|' (the pile model and D19011, not in the public repo).
/// </summary>
static class SdbButtonTests
{
    public static IEnumerable<(string, Action)> All()
    {
        foreach (var model in (Environment.GetEnvironmentVariable("CPM_SAP_BUTTONS") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            // The cases are made from the model's own objects, so a model the Engine does not read has none to make: each
            // command fails by name with the reader's reason, instead of the whole run stopping before its first case
            // ("not read by CSI ProMax itself" thrown here; 0.4.114 report gap S6, Ehab 2026-12-13).
            if (ModelReadable.Why(model) is { } why)
            {
                foreach (var tool in ModelReadable.Commands(CsiProMax.Model.ProgramOptions.Sap2000).Where(t => Only is null || Only.Contains(t)))
                    yield return ($"sdb button: {tool} on {Path.GetFileName(model)} is saved into the .SDB", () => throw new Exception(ModelReadable.Failure(model, why)));
                continue;
            }
            foreach (var (tool, args) in Calls(model))
                if (Only is null || Only.Contains(tool))
                    yield return ($"sdb button: {tool} on {Path.GetFileName(model)} is saved into the .SDB", () => Run(model, tool, args));
        }
        // Several commands, then one save (every-command test 2026-12-06: a save that adds a material, a section of it and
        // frames drawn with it; a plain re-save writes nothing, D19011's end offsets with their rigid zone factor kept).
        foreach (var model in (Environment.GetEnvironmentVariable("CPM_SAP_BUTTONS") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            if (ModelReadable.Why(model) is { } unread)
            {
                yield return ($"sdb button: a plain re-save of {Path.GetFileName(model)} writes nothing", () => throw new Exception(ModelReadable.Failure(model, unread)));
                continue;
            }
            yield return ($"sdb button: a plain re-save of {Path.GetFileName(model)} writes nothing", () =>
            {
                var engine = Fresh(model, out var work);
                try { engine.Save(); if (!engine.LastSave.Contains("already holds", StringComparison.Ordinal)) throw new Exception("written: " + engine.LastSave); }
                finally { File.Delete(work); }
            });
            foreach (var (what, steps) in Sequences(model))
                yield return ($"sdb button: {what} on {Path.GetFileName(model)}, in one save", () => Sequence(model, steps));
        }
        // The SAP2000 cases of EngineCases/sap2000.txt, one option each, on CPM_SAP_OPTIONS's .SDB files (or
        // CPM_SAP_BUTTONS's): each on a fresh copy, saved into it (Ehab 2026-12-07: every Engine option is tried).
        foreach (var t in EngineCases.Tests("sap2000", Environment.GetEnvironmentVariable("CPM_SAP_OPTIONS") ?? Environment.GetEnvironmentVariable("CPM_SAP_BUTTONS"), "sdb option")) yield return t;
        // CPM_SAP_REPLAY=<stem>: the save the every-command test refused, again (<stem>.sdb and the Engine's <stem>.cpms).
        if (Environment.GetEnvironmentVariable("CPM_SAP_REPLAY") is { Length: > 0 } stem)
            yield return ("sdb replay: " + Path.GetFileName(stem), () =>
            {
                var r = SdbSave.Save(stem + ".sdb", CsiProMax.Model.ModelFile.FromJson(File.ReadAllText(stem + ".cpms")), stem + ".out.sdb");
                foreach (var x in r.Edits.Where(x => !x.StartsWith("results", StringComparison.Ordinal))) Console.WriteLine("  edit " + x);
                if (!r.Written) throw new Exception(string.Join("\n", r.Refused));
            });
        // Every Engine command the Modeler's field steps run, on the real .SDB in place of a new model, with a save into
        // the .SDB after each one that changes the model (Ahmed 2026-12-06: the button list above held only about 50 of
        // the Engine's commands). CPM_SAP_COMMANDS = a folder for the report; the models are CPM_SAP_BUTTONS's.
        if (Environment.GetEnvironmentVariable("CPM_SAP_COMMANDS") is { Length: > 0 } reportFolder)
            foreach (var model in (Environment.GetEnvironmentVariable("CPM_SAP_BUTTONS") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries))
                yield return ($"sdb commands: every Engine command that changes {Path.GetFileName(model)} saves into the .SDB", () => EveryCommand(model, reportFolder));
    }

    static IEnumerable<(string What, (string Tool, string Args)[] Steps)> Sequences(string model)
    {
        var e = Fresh(model, out var work);
        File.Delete(work);
        var m = e.Model;
        var top = m.Stories[^1].Name;
        var pt = m.Points[0];
        string N(double v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        yield return ("a new concrete, a beam section of it with a small I22 and beams drawn with it", [
            ("add_concrete", """{"name":"CPM-C35","fc":35000,"elastic_modulus":32000000,"unit_weight":25}"""),
            ("add_section", """{"name":"CPM-B250x500","kind":"beam","depth":0.5,"width":0.25,"material":"CPM-C35"}"""),
            ("add_beams", $$$"""{"lines":[[{{{N(pt.X)}}},{{{N(pt.Y)}}},{{{N(pt.X + 2)}}},{{{N(pt.Y)}}}]],"stories":["{{{top}}}"],"section":"CPM-B250x500"}""")]);
        yield return ("a Super Dead load pattern", [("add_load_pattern", """{"name":"CPM-SDL","type":"Super Dead","self_weight":0}""")]);
        // A SAP2000 object made, then changed in the same save (coverage check, 2026-12-06).
        var (x, y) = (pt.X, pt.Y);
        var z = m.Stories[0].Elevation + m.Stories.Skip(1).Sum(q => q.Height);
        string P(double a, double b, double c) => $"[{N(a)},{N(b)},{N(c)}]";
        // SAP2000 26.3's Edit > Replicate (Radial about a line Parallel to Z, Mirror about a plane Parallel to Z) and Edit >
        // Edit Lines > Divide Frames (Break at Intersections) as its forms send them (pictured 2026-12-17, Edit/*.jpg).
        var rb = m.LineAssigns.FirstOrDefault(q => q.Section is not null && m.Lines.FirstOrDefault(l => l.Label == q.Label) is { } ln && ln.Kind != CsiProMax.Model.LineKind.Column) ?? m.LineAssigns.First(q => q.Section is not null);
        var rbName = $"\"{rb.Label}@{rb.Story}\"";
        // The centre and the mirror line stand clear of the model, so neither copy lands on a frame P01 already has
        // (about a point of the model the mirror fell on frame 213@Z2 itself, cloud run 2026-12-17).
        var (outX, outY) = (m.Points.Max(q => q.X) + 10, m.Points.Max(q => q.Y) + 10);
        yield return ("Edit > Replicate Radial (Parallel to Z) and Mirror (Parallel to Z) of a frame", [
            ("replicate_objects", $$"""{"objects":[{{rbName}}],"mode":"radial","cx":{{N(outX)}},"cy":{{N(outY)}},"angle":90,"number":1}"""),
            ("replicate_objects", $$"""{"objects":[{{rbName}}],"mode":"mirror","x1":{{N(outX)}},"y1":{{N(outY)}},"x2":{{N(outX)}},"y2":{{N(outY + 1)}}}""")]);
        if (m.Lines.FirstOrDefault(l => l.Label == rb.Label) is { } rl && m.Points.FirstOrDefault(q => q.Name == rl.PointI) is { } ra && m.Points.FirstOrDefault(q => q.Name == rl.PointJ) is { } re)
            yield return ("Edit > Edit Lines > Divide Frames, broken at a point between its ends", [
                ("divide_frames", $$"""{"objects":[{{rbName}}],"points":[[{{N((ra.X + re.X) / 2)}},{{N((ra.Y + re.Y) / 2)}}]]}""")]);
        yield return ("a dimension line drawn, then deleted", [
            ("add_dimension_lines", $$"""{"lines":[[{{N(x)}},{{N(y)}},{{N(x + 3)}},{{N(y)}}]]}"""),
            ("delete_dimension_lines", """{"numbers":[1]}""")]);
        // SAP2000's own link drawing (draw_sap_object kind link; add_links, assign_links and edit_links are ETABS's and answer
        // in SAP2000's words): no SAP2000 save shows a new link's .SDB records, so the save names it (0.4.113 SAP2000 report
        // bugs 12, 13, Ehab 2026-12-07). The link property from define_link is one draw_sap_object finds.
        yield return ("a 2-joint link drawn, then reversed", [
            ("define_link", """{"name":"BTN LINK","type":"Linear","dofs":{"U1":{"stiffness":1000}}}"""),
            ("draw_sap_object", $$"""{"kind":"link","name":"BTN L1","property":"BTN LINK","points":[{{P(x, y, z)}},{{P(x + 1, y, z)}}]}"""),
            ("reverse_objects", """{"kind":"link","objects":["BTN L1"]}""")]);
        // Its cable section defined first, as SAP2000's Define > Section Properties > Cable Sections does by area (kind M, 2026-12-06).
        var cableSteel = m.Materials.FirstOrDefault(q => q.Type.Equals("Steel", StringComparison.OrdinalIgnoreCase))?.Name ?? m.Materials[0].Name;
        yield return ("a cable drawn, then its shape set and its data assigned", [
            ("define_table_rows", $$"""{"table":"Cable Section Definitions","name":"BTN CABLE","rows":[{"Material":"{{cableSteel}}","Specify":"Area","Area":0.001}]}"""),
            ("draw_sap_object", $$"""{"kind":"cable","name":"BTN CAB","property":"BTN CABLE","points":[{{P(x, y, z)}},{{P(x + 3, y, z)}}]}"""),
            ("set_cable_tendon_shape", """{"kind":"cable","objects":["BTN CAB"],"cable_type":"Maximum Vertical Sag","value":0.1}"""),
            ("assign_sap_object_data", """{"kind":"cable","objects":["BTN CAB"],"tables":{"Cable Output Station Assignments":[{"StationType":"MinNumSta","MinNumSta":4}]}}""")]);
        yield return ("a tendon drawn, then its profile set", [
            ("define_tendon_section", $$"""{"name":"BTN TENDON","material":"{{m.Materials.FirstOrDefault(q => q.Type.Equals("Tendon", StringComparison.OrdinalIgnoreCase))?.Name ?? m.Materials[0].Name}}","strand_area":0.0001}"""),
            ("draw_sap_object", $$"""{"kind":"tendon","name":"BTN TEN","property":"BTN TENDON","points":[{{P(x, y, z)}},{{P(x + 3, y, z)}}]}"""),
            // A profile is its points and a segment type for each (0.4.113 SAP2000 report: the call lacked seg_types).
            ("set_cable_tendon_shape", $$"""{"kind":"tendon","objects":["BTN TEN"],"points":[{{P(x, y, z)}},{{P(x + 1.5, y, z - 0.2)}},{{P(x + 3, y, z)}}],"seg_types":["Start of Tendon","Parabola Intermediate Point","Parabola End Point"]}""")]);
        yield return ("a solid drawn, then two faces switched", [
            ("draw_sap_object", $$"""{"kind":"solid","name":"BTN S1","points":[{{P(x, y, z)}},{{P(x + 1, y, z)}},{{P(x, y + 1, z)}},{{P(x + 1, y + 1, z)}},{{P(x, y, z + 1)}},{{P(x + 1, y, z + 1)}},{{P(x, y + 1, z + 1)}},{{P(x + 1, y + 1, z + 1)}}]}"""),
            // Faces 1 and 3: the pair SAP2000's own saves showed (P22c, 2026-12-17); others are refused, not guessed.
            ("switch_solid_faces", """{"objects":["BTN S1"],"face":1,"with":3}""")]);
        yield return ("two floors side by side merged to one with a user mesh", [
            ("add_slabs", $$"""{"outlines":[[[{{N(x)}},{{N(y)}}],[{{N(x + 1)}},{{N(y)}}],[{{N(x + 1)}},{{N(y + 1)}}],[{{N(x)}},{{N(y + 1)}}]],[[{{N(x + 1)}},{{N(y)}}],[{{N(x + 2)}},{{N(y)}}],[{{N(x + 2)}},{{N(y + 1)}}],[{{N(x + 1)}},{{N(y + 1)}}]]],"stories":["{{top}}"],"section":"{{m.ShellSections.FirstOrDefault()?.Name}}"}"""),
            ("user_mesh", """{"action":"merge","objects":["__NEW_FLOORS__"]}""")]);
        var lines = m.LineAssigns.Where(q => q.Section is not null && m.Lines.FirstOrDefault(l => l.Label == q.Label) is { Kind: not CsiProMax.Model.LineKind.Column }).Take(2).Select(q => $"\"{q.Label}@{q.Story}\"").ToList();
        if (lines.Count == 2)
            yield return ("a beam's uniform load pasted on another beam", [
                ("set_loads", $$"""{"frames":[{{lines[0]}}],"pattern":"{{m.LoadPatterns[0].Name}}","value":2.5,"add":true}"""),
                ("paste_object_loads", $$"""{"from":{{lines[0]}},"objects":[{{lines[1]}}],"types":["UNIFF"]}""")]);
        if (CsiProMax.Model.Physical.Areas(m).FirstOrDefault(q => q.Kind == CsiProMax.Model.AreaKind.Wall && q.Corners.Count == 4) is { } wall)
        {
            var w = $"\"{wall.Label}@{wall.Story}\"";
            var height = wall.Corners.Max(q => q.Z) - wall.Corners.Min(q => q.Z);
            var length = Math.Sqrt(Math.Pow(wall.Corners[1].X - wall.Corners[0].X, 2) + Math.Pow(wall.Corners[1].Y - wall.Corners[0].Y, 2));
            yield return ("an opening in a wall, then the wall divided round it", [
                ("add_wall_openings", $$"""{"openings":[{"wall":{{w}},"from":{{N(length * 0.3)}},"sill":{{N(height * 0.3)}},"width":{{N(length * 0.4)}},"height":{{N(height * 0.4)}}}]}"""),
                ("divide_walls_for_openings", $$"""{"objects":[{{w}}]}""")]);
        }
        // A code load is SAP2000's own auto lateral record, not story forces as joint loads (Ehab 2026-12-07): ASCE 7-16 wind
        // is the code SAP2000's saves show whole (SdbLateralTests runs every code, the others refused by name).
        yield return ("a wind code load", [
            ("set_lateral_load", """{"name":"CPM-W","kind":"wind","code":"ASCE 7-16"}""")]);
        // A new tendon or solid has no SAP2000 save showing its records yet, so the save refuses each by name
        // (every-command test 2026-12-06). The cable is drawn in "a cable drawn, then its shape set and its data assigned".
        var steel = m.Materials.FirstOrDefault(q => q.Type.Equals("Tendon", StringComparison.OrdinalIgnoreCase))?.Name ?? m.Materials.FirstOrDefault(q => q.Type.Equals("Steel", StringComparison.OrdinalIgnoreCase))?.Name ?? m.Materials[0].Name;
        var z0 = m.Stories[^1].Elevation;
        yield return ("a tendon section defined, then a tendon drawn with it", [
            ("define_tendon_section", $$$"""{"name":"BTN TENDON","material":"{{{steel}}}","strand_area":0.0001}"""),
            ("draw_sap_object", $$$"""{"kind":"tendon","name":"BTN TEN","property":"BTN TENDON","points":[{{{P(pt.X, pt.Y, z0)}}},{{{P(pt.X + 3, pt.Y, z0)}}}]}""")]);
        // Solids between areas on a model with no two areas in different planes (P01, all at Z 20; Ahmed 2026-12-06): a copy of
        // a level four-sided area drawn at another story's level first, then the solids between the two. The new area's label
        // is the one the Engine gives it (worked out on this throw-away copy of the model, so it is the last step here).
        var areas = CsiProMax.Model.Physical.Areas(m).Where(q => q.Corners.Count == 4).ToList();
        var level = areas.FirstOrDefault(q => q.Section is not null && q.Corners.All(c => Math.Abs(c.Z - q.Corners[0].Z) < 1e-6));
        var other = level is null ? null : m.Stories.Select(q => q.Elevation).Where(e => Math.Abs(e - level.Corners[0].Z) > 0.1).OrderBy(e => Math.Abs(e - level.Corners[0].Z)).Cast<double?>().FirstOrDefault();
        if (level is not null && other is { } z2 && !areas.Any(o => o != level && o.Corners.Any(c => Math.Abs(c.Z - level.Corners[0].Z) > 0.1)))
        {
            var corners = level.Corners.Select(c => new CsiProMax.Model.Xyz(c.X, c.Y, z2)).ToList();
            var made = CsiProMax.Model.ModelEdit.AddArea(m, corners, level.Section!, m.Diaphragms.FirstOrDefault()?.Name ?? "D1");
            yield return ("an area drawn above another, then solids between the two", [
                ("add_areas_by_points", $$$"""{"areas":[[{{{string.Join(",", corners.Select(c => P(c.X, c.Y, c.Z)))}}}]],"section":"{{{level.Section}}}"}"""),
                ("add_solids_between_areas", $$$"""{"areas":["{{{level.Label}}}@{{{level.Story}}}","{{{made.Label}}}@{{{made.Story}}}"]}""")]);
        }
    }

    /// <summary>The steps whose new object the .SDB save refuses by name, with what the refusal says. None now: a new link
    /// (reverse_objects draws BTN L1 first) is written since P19a showed its records (2026-12-16).</summary>
    static readonly (string Tool, string Says)[] RefusedByName = [];

    static void Sequence(string model, (string Tool, string Args)[] steps)
    {
        var engine = Fresh(model, out var work);
        try
        {
            var before = engine.Model.AreaAssigns.Select(x => x.Label + "@" + x.Story).ToHashSet();
            foreach (var (tool, given) in steps)
            {
                // The floors an earlier step of the sequence drew, by the labels the Engine gave them.
                var args = given.Replace("\"__NEW_FLOORS__\"", string.Join(",", engine.Model.AreaAssigns.Select(x => x.Label + "@" + x.Story).Where(n => !before.Contains(n)).Select(n => $"\"{n}\"")));
                var result = new CsiProMax.Tools.ModelTool(CsiProMax.Assistant.Tools.HandModel.Tools[tool]).Execute(new CsiProMax.ETABS.EtabsApp(engine), new CsiProMax.Tools.ToolArgs(JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(args)!));
                // Dimension lines, user meshes and wall openings are ETABS's own: on a SAP2000 model the tool says so and the
                // item is hidden, which is the pass (the rerun of 2026-12-15 counted the refusal as a failure).
                if (result.IsError && (tool is "add_dimension_lines" or "user_mesh" && result.Text.Contains("it is ETABS's own", StringComparison.Ordinal)
                    || tool == "add_wall_openings" && result.Text.Contains("SAP2000 has no wall openings", StringComparison.Ordinal))) return;
                if (result.IsError) throw new Exception($"{tool} failed: " + result.Text[..Math.Min(300, result.Text.Length)]);
            }
            // A sequence whose new object no SAP2000 save shows must be refused by that object's name, not written or dropped
            // (a link drawn: 0.4.113 SAP2000 report bug 12, Ehab 2026-12-07).
            if (RefusedByName.FirstOrDefault(r => steps.Any(x => x.Tool == r.Tool)) is { Tool: not null } expected)
            {
                try { engine.Save(); }
                catch (Exception ex) when (ex.Message.Contains(expected.Says, StringComparison.Ordinal)) { return; }
                throw new Exception($"saved, but no SAP2000 save shows {expected.Says}: " + engine.LastSave);
            }
            engine.Save();
            if (!engine.LastSave.StartsWith("Saved", StringComparison.Ordinal) || engine.LastSave.Contains("already holds", StringComparison.Ordinal)) throw new Exception("not saved: " + engine.LastSave);
            if (Environment.GetEnvironmentVariable("CPM_SAP_SAVES") is { Length: > 0 } keep)
                File.Copy(work, Path.Combine(keep, $"{Path.GetFileNameWithoutExtension(model)}-seq-{string.Join("+", steps.Select(x => x.Tool))}.sdb"), true);
        }
        finally { File.Delete(work); }
    }

    static void EveryCommand(string model, string reportFolder)
    {
        if (ModelReadable.FailEveryCommand(model, CsiProMax.Model.ProgramOptions.Sap2000, Path.Combine(reportFolder, $"sdb-commands-{Path.GetFileNameWithoutExtension(model)}.txt"))) return;
        var work = Path.Combine(Path.GetTempPath(), "cpm-commands-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
        File.Copy(model, work);
        var engine = new OfflineEtabs();
        void Reload() => engine.Replace((ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model, "");
        var folderRun = Path.Combine(Path.GetTempPath(), "cpm-commands-run-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folderRun);
        var rows = new List<(string Tool, string Outcome, string Detail)>();
        var ctx = new CsiProMax.Assistant.FieldContext(CsiProgram.Sap2000, folderRun, new MemoryEtabs());
        var started = false;
        // CPM_SAP_COMMANDS_SHARD=k/n: this run saves only every n-th changing command from the k-th (0-based), so n runs side
        // by side cover them all sooner, as CPM_COMMANDS_SHARD does for ETABS; every command still runs. A save also holds the
        // commands before it that this run left to the others, named in its row when it fails.
        var shard = (Environment.GetEnvironmentVariable("CPM_SAP_COMMANDS_SHARD") ?? "0/1").Split('/').Select(int.Parse).ToArray();
        var live = Path.Combine(reportFolder, $"sdb-commands-{Path.GetFileNameWithoutExtension(model)}{(shard[1] > 1 ? $"-{shard[0]}of{shard[1]}" : "")}.txt");
        File.WriteAllText(live, "");
        void Row(string t, string o, string d) { rows.Add((t, o, d)); File.AppendAllText(live, $"{t}\t{o}\t{d}\n"); }
        // CPM_SAP_COMMANDS_BATCH=n: one save after every n changing commands (default 1), and always before a tool that
        // puts another model or program in place, so a refusal names the batch and every change is saved on the .SDB.
        var size = int.TryParse(Environment.GetEnvironmentVariable("CPM_SAP_COMMANDS_BATCH"), out var n) ? n : 1;
        var batch = new List<string>();
        var counter = -1;
        var unsaved = new List<string>();
        var away = false;
        // What the Engine's model was at the last save or read: a "nothing to write" save whose model did change is a change
        // the save dropped (Ahmed 2026-12-06: "nothing to write" is not a pass until checked). Its changed parts are named.
        var lastJson = System.Text.Json.Nodes.JsonNode.Parse(CsiProMax.Model.ModelFile.ToJson(engine.Model))!;
        string Changed()
        {
            var now = System.Text.Json.Nodes.JsonNode.Parse(CsiProMax.Model.ModelFile.ToJson(engine.Model))!;
            var a = lastJson["model"]?.AsObject(); var b = now["model"]?.AsObject();
            if (a is null || b is null) return "";
            var keys = a.Select(kv => kv.Key).Union(b.Select(kv => kv.Key)).Where(k => k is not ("openedFrom" or "source"));
            var parts = new List<string>();
            foreach (var k in keys.Where(k => a[k]?.ToJsonString() != b[k]?.ToJsonString()))
            {
                if (k == "definitionTables" && a[k] is System.Text.Json.Nodes.JsonObject ta && b[k] is System.Text.Json.Nodes.JsonObject tb)
                    parts.AddRange(ta.Select(kv => kv.Key).Union(tb.Select(kv => kv.Key)).Where(t => ta[t]?.ToJsonString() != tb[t]?.ToJsonString()).Select(t => "table " + t));
                else parts.Add(k);
            }
            return string.Join(", ", parts);
        }
        // Detailing, drawings and bar schedules are left out of the test (Ahmed 2026-12-06): the Engine's own detailing tables.
        static bool DetailingOnly(string changed) => changed.Length > 0 && changed.Split(", ").All(p => p.StartsWith("table Engine - Detailing", StringComparison.Ordinal));
        void Saved() { lastJson = System.Text.Json.Nodes.JsonNode.Parse(CsiProMax.Model.ModelFile.ToJson(engine.Model))!; unsaved.Clear(); }
        string Others() => unsaved.Count == 0 ? "" : " [with " + string.Join(", ", unsaved.Distinct()) + " of the other shards]";
        void Flush()
        {
            if (batch.Count == 0) return;
            var names = string.Join(",", batch.Distinct());
            batch.Clear();
            if (engine.Model.OpenedFrom is null || engine.Model.Target != "sap2000") { Row(names, "LOST", "the model left the .SDB before its save"); return; }
            var watch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var said = engine.SaveIntoOpenedFile();
                var nothing = said is not null && said.Contains("already holds");
                var changed = nothing ? Changed() : "";
                // Every modelling command ends written or failed (Ahmed 2026-12-06): nothing written for a change is a silent
                // drop, and a command that changed nothing was not tested by its input, which is a failure of the test.
                if (!nothing) Row(names, "WRITTEN", $"{said} ({watch.Elapsed.TotalSeconds:0.0} s)");
                else if (DetailingOnly(changed)) Row(names, "SKIPPED", "detailing only: " + changed);
                else if (changed.Length > 0) Row(names, "DROPPED", $"the Engine's model changed ({changed}) but nothing was written" + Others());
                // Back to what the file holds: this command put back a change another shard saves.
                else if (unsaved.Count > 0) Row(names, "WRITTEN", "the .SDB already holds the model: put back" + Others());
                else Row(names, "NO CHANGE", "the command changed nothing in the model, so its save was not tested");
                Saved();
                // CPM_SAP_SAVES=<folder>: each written file kept, for SAP2000 to open on a PC (Ahmed 2026-12-06).
                if (Environment.GetEnvironmentVariable("CPM_SAP_SAVES") is { Length: > 0 } keep && said?.StartsWith("Saved", StringComparison.Ordinal) == true)
                    File.Copy(work, Path.Combine(keep, $"{Path.GetFileNameWithoutExtension(model)}-{rows.Count:000}-{names.Split(',')[^1]}.sdb"), true);
            }
            // The Engine's model is back to what the .SDB holds (set_supports freeing the joint it pinned, which another shard saves).
            catch (Exception ex) when (unsaved.Count > 0 && ex.Message.Contains("no line of its text and no row of its definition tables differs", StringComparison.Ordinal))
            {
                Row(names, "WRITTEN", "the .SDB already holds the model: put back" + Others());
                Reload();
                Saved();
            }
            catch (Exception ex)
            {
                // The save itself may stop on the model (two cases named alike on D19011, 2026-12-23): that is a row too, not the end of the run.
                IReadOnlyList<string> all;
                try { all = SdbSave.Save(work, engine.ForSave, Path.ChangeExtension(work, ".refused.sdb")).Refused; }
                catch (Exception stopped) { all = ["the save stopped: " + stopped.Message]; }
                File.Delete(Path.ChangeExtension(work, ".refused.sdb"));
                Row(names, "REFUSED", all.Count > 0 ? string.Join(" || ", all) + Others() : ex.Message.Replace('\n', ' ') + Others());
                // The file before the refused save and the Engine's model, to repeat it on its own (CPM_SAP_COMMANDS_KEEP=1).
                if (Environment.GetEnvironmentVariable("CPM_SAP_COMMANDS_KEEP") == "1")
                {
                    var stem = Path.Combine(reportFolder, $"refused-{Path.GetFileNameWithoutExtension(model)}{(shard[1] > 1 ? $"-{shard[0]}of{shard[1]}" : "")}-{rows.Count:000}");
                    File.Copy(work, stem + ".sdb", true);
                    File.WriteAllText(stem + ".cpms", CsiProMax.Model.ModelFile.ToJson(engine.Model));
                }
                Reload();
                Saved();
            }
        }
        // The real model is read again only before the next command, never under the check of the one that put another
        // model in place: open_model_file's check looks at the file it opened (field test on the run copy 2026-12-06: the
        // .e2k's definitions looked lost because the real model was read in before the check looked).
        var reloadBeforeNext = false;
        ctx.BeforeTool = name =>
        {
            if (reloadBeforeNext) { reloadBeforeNext = false; Reload(); Saved(); }
            if (started && name is "set_model_program" or "open_model_file" or "new_model" or "save_model_as" or "open_template" or "import_model") Flush();
        };
        ctx.AfterTool = (name, tool) =>
        {
            if (name == "new_model" && !started) { started = true; Reload(); Saved(); Row(name, "real model", "the .SDB read in place of a new model"); return; }
            if (!started) return;
            // Steps for another program's forms (set_model_program) are left out: the model is read again once it is SAP2000's.
            if (engine.Model.Target != "sap2000") { batch.Clear(); away = true; return; }
            if (away || engine.Model.OpenedFrom is null) { away = false; batch.Clear(); reloadBeforeNext = true; return; }
            if (tool.Ask == CsiProMax.Assistant.Tools.Ask.Never) return;
            // Exports are checked by their own step (the file against the model) and counted below; detailing settings are
            // left out (Ahmed 2026-12-06).
            if (Exports.Contains(name) || name is "set_detailing_rules") return;
            // File commands change no model: their own steps check them (0.4.113 SAP2000 report, 13 test-side failures).
            if (name is "set_model_program" or "save_model" or "save_model_as" or "open_model_file") return;
            // A command SAP2000 has not (dimension lines, wall openings) is hidden on a SAP2000 model, so it is no button here.
            if (!CsiProMax.Assistant.Tools.ToolPrograms.Has(CsiProMax.Model.ProgramOptions.Sap2000, name)) return;
            if (++counter % shard[1] != shard[0]) { unsaved.Add(name); return; }
            batch.Add(name);
            if (batch.Count >= size) Flush();
        };
        try
        {
            try { CsiProMax.Assistant.ModelerFieldSteps.Run(ctx, engine); }
            catch (Exception ex) { Row("STOPPED", "STOPPED", ex.ToString().Replace('\n', ' ')[..Math.Min(1500, ex.ToString().Length)]); }
            Flush();
        }
        finally { Directory.Delete(folderRun, true); File.Delete(work); }
        // Each export step: written when its check of the file against the model held, failed when not.
        foreach (var step in ctx.Steps.Where(x => Exports.Any(t => x.Name.Contains(t, StringComparison.Ordinal))))
            Row(step.Name.Replace("tool ", ""), step.Ok ? "WRITTEN" : "FAILED", step.Ok ? "export checked: " + step.Detail : step.Detail);
        var written = rows.Count(r => r.Outcome == "WRITTEN");
        var failed = rows.Count(r => r.Outcome is "REFUSED" or "STOPPED" or "LOST" or "DROPPED" or "NO CHANGE" or "FAILED");
        File.AppendAllText(live, $"TOTAL\twritten {written}, failed {failed}, skipped (detailing) {rows.Count(r => r.Outcome == "SKIPPED")}\n");
        var bad = rows.Where(r => r.Outcome is "REFUSED" or "STOPPED" or "LOST" or "DROPPED" or "NO CHANGE" or "FAILED").ToList();
        if (bad.Count > 0) throw new Exception($"{bad.Count} of {rows.Count} commands refused: " + string.Join("; ", bad.Take(8).Select(r => r.Tool + ": " + r.Detail)));
    }

    static readonly string[] Exports = ["export_e2k", "export_tables_file", "export_tables_excel", "write_export_file", "write_picture_file", "write_report_file", "export_pack", "save_model_s2k", "save_safe_file", "save_model_settings"];

    static readonly Dictionary<string, (OfflineEtabs Engine, string Work)> Opened = new();

    /// <summary>CPM_SAP_BUTTON_TOOLS = only these commands, separated by ',' (to re-run the ones that failed).</summary>
    static readonly HashSet<string>? Only = Environment.GetEnvironmentVariable("CPM_SAP_BUTTON_TOOLS") is { Length: > 0 } only ? only.Split(',', StringSplitOptions.TrimEntries).ToHashSet() : null;

    static OfflineEtabs Fresh(string model, out string work)
    {
        work = Path.Combine(Path.GetTempPath(), "cpm-button-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
        File.Copy(model, work);
        var opened = ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read by CSI ProMax itself");
        return new OfflineEtabs(opened.Model);
    }

    static void Run(string model, string tool, string args)
    {
        // A command SAP2000 has not is hidden on a SAP2000 model (ToolPrograms; Ahmed 2026-12-06), so it is no button here.
        if (!CsiProMax.Assistant.Tools.ToolPrograms.Has(CsiProMax.Model.ProgramOptions.Sap2000, tool)) return;
        var engine = Fresh(model, out var work);
        try
        {
            CsiProMax.Tools.ToolResult Call(string t, string json) =>
                new CsiProMax.Tools.ModelTool(CsiProMax.Assistant.Tools.HandModel.Tools[t]).Execute(new CsiProMax.ETABS.EtabsApp(engine), new CsiProMax.Tools.ToolArgs(JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!));
            // A command that needs a definition first gets it in the same copy (each command runs on a fresh copy).
            if (Before.TryGetValue(tool, out var before) && Call(before.Tool, before.Args) is { IsError: true } pre) throw new Exception($"{before.Tool} first failed: " + pre.Text[..Math.Min(300, pre.Text.Length)]);
            var was = CsiProMax.Model.ModelFile.ToJson(engine.Model);
            var result = Call(tool, args);
            var (text, failed) = (result.Text, result.IsError);
            // A form SAP2000 does not have (P-Delta Options, Live Load Reduction Factors, Spring Properties, Convert to SD Section) answers so and changes nothing.
            if (failed && tool is "define_pdelta" or "set_live_load_reduction" or "define_spring" or "define_pier_spandrel" or "set_connection_preferences" or "frame_section_to_sd" && text.Contains("SAP2000 has no", StringComparison.Ordinal)) return;
            // ETABS's link, curve and relabel items answer in SAP2000's own words on its .SDB: links are drawn with
            // draw_sap_object, and no SAP2000 26.3 save shows a curved frame or relabelled objects (0.4.113 SAP2000 report
            // bugs 7 and 13, Ehab 2026-12-07).
            if (failed && tool is "add_links" or "relabel_objects" && text.Contains("SAP2000", StringComparison.Ordinal) && !text.Contains("ETABS", StringComparison.Ordinal)) return; // ETABS itself
            if (failed) throw new Exception("the command failed: " + text[..Math.Min(400, text.Length)]);
            // The input must really change the model (Ahmed 2026-12-06: "nothing to write" is no pass), and the change must
            // reach the .SDB: a save that finds the file already holding it dropped the change.
            if (CsiProMax.Model.ModelFile.ToJson(engine.Model) == was) throw new Exception("the command changed nothing in the model: " + text[..Math.Min(300, text.Length)]);
            engine.Save();
            if (!engine.LastSave.StartsWith("Saved", StringComparison.Ordinal) || engine.LastSave.Contains("already holds", StringComparison.Ordinal)) throw new Exception("not saved: " + engine.LastSave);
            if (File.Exists(Path.ChangeExtension(work, ".s2k"))) throw new Exception("a .s2k was written");
        }
        finally { File.Delete(work); }
    }

    /// <summary>The definition a command uses, made first in the same copy: SAP2000 keeps a floor diaphragm only on the
    /// floors that use it, and a constraint is the joints' (button test, 2026-12-05).</summary>
    static readonly Dictionary<string, (string Tool, string Args)> Before = new()
    {
        ["assign_joint_constraint"] = ("define_constraint", """{"name":"BTN D2","type":"Diaphragm","axis":"Z"}"""),
        ["assign_diaphragm_data"] = ("define_diaphragm", """{"name":"BTN D1"}"""),
    };

    /// <summary>The commands, with arguments on objects the model has.</summary>
    static IEnumerable<(string Tool, string Args)> Calls(string model)
    {
        var e = Fresh(model, out var work);
        File.Delete(work);
        var m = e.Model;
        var frame = m.LineAssigns.First(a => a.Section is not null);
        var f = $"\"{frame.Label}@{frame.Story}\"";
        // A frame that is not a column (the Modeler keeps a column running upward; D19011's first frame is one).
        var beamAssign = m.LineAssigns.FirstOrDefault(x => x.Section is not null && m.Lines.FirstOrDefault(l => l.Label == x.Label) is { } ln && ln.Kind != CsiProMax.Model.LineKind.Column) ?? frame;
        var beam = $"\"{beamAssign.Label}@{beamAssign.Story}\"";
        var otherSection = m.LineAssigns.Select(a => a.Section).First(s => s is not null && s != frame.Section);
        var area = m.AreaAssigns.FirstOrDefault(a => a.Section is not null);
        var a = area is null ? null : $"\"{area.Label}@{area.Story}\"";
        var otherShell = area is null ? null : m.AreaAssigns.Select(x => x.Section).FirstOrDefault(s => s is not null && s != area.Section);
        var joint = m.PointAssigns.FirstOrDefault(p => string.IsNullOrEmpty(p.Restraint)) ?? m.PointAssigns.First();
        var j = $"\"{joint.Point}@{joint.Story}\"";
        // Freeing a joint that is free already changes nothing (every-command run 2026-12-06): "free" is tried on a held one.
        var held = m.PointAssigns.FirstOrDefault(p => !string.IsNullOrEmpty(p.Restraint)) ?? joint;
        var h = $"\"{held.Point}@{held.Story}\"";
        var pattern = m.LoadPatterns[0].Name;
        // A case that runs now (the pile model's MODAL is set not to run already, so leaving it out changes nothing).
        var c = CsiProMax.Model.RunCases.List(m).FirstOrDefault(x => x.Run).Name ?? pattern;
        var story = frame.Story;
        var stories = m.Stories.Select(x => x.Name).ToList();
        var top = stories[^1];
        var pt = m.Points.First(p => p.Name == (m.Lines.FirstOrDefault(l => l.Label == frame.Label)?.PointI ?? m.Points[0].Name));
        var (x, y) = (pt.X, pt.Y);
        string N(double v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        var shell = otherShell ?? area?.Section ?? "NONE";
        var material = m.Materials.FirstOrDefault()?.Name ?? "";
        var mat = m.Materials.Select(q => q.Name).FirstOrDefault(n => n.Length > 0) ?? "";
        var groupName = "BTN GROUP";
        var concrete = m.Materials.FirstOrDefault(q => q.IsConcrete)?.Name ?? mat;
        var tendon = m.Materials.FirstOrDefault(q => q.Type.Equals("Tendon", StringComparison.OrdinalIgnoreCase))?.Name ?? mat;
        var zTop = m.Stories[0].Elevation + m.Stories.Skip(1).Sum(q => q.Height);
        var calls = new List<(string, string)>
        {
            ("set_section", $$$"""{"frames":[{{{f}}}],"section":"{{{otherSection}}}"}"""),
            ("set_supports", $$$"""{"type":"pinned","points":[{{{j}}}]}"""),
            ("set_supports", $$$"""{"type":"free","points":[{{{h}}}]}"""),
            ("add_load_pattern", """{"name":"BTN LIVE","type":"Live"}"""),
            ("add_load_pattern", """{"name":"BTN DEAD","type":"Dead","self_weight":0}"""),
            ("define_load_pattern", """{"name":"BTN OTHER","type":"Other","self_weight":0}"""),
            ("add_combination", $$$"""{"name":"BTN COMBO","cases":[{"case":"{{{pattern}}}","factor":1.4}]}"""),
            ("define_combination", $$$"""{"name":"BTN ENV","type":"Envelope","cases":[{"case":"{{{pattern}}}","factor":1}]}"""),
            ("set_loads", $$$"""{"frames":[{{{f}}}],"pattern":"{{{pattern}}}","value":2.5,"add":true}"""),
            ("assign_object_loads", $$$"""{"kind":"joint_force","pattern":"{{{pattern}}}","objects":[{{{j}}}],"values":{"F1":1,"F2":2,"F3":-3}}"""),
            ("assign_object_loads", $$$"""{"kind":"frame_point","pattern":"{{{pattern}}}","objects":[{{{f}}}],"values":{"value":20,"distance":0.5},"dir":"GRAV"}"""),
            ("assign_object_loads", $$$"""{"kind":"frame_temperature","pattern":"{{{pattern}}}","objects":[{{{f}}}],"values":{"temperature":20}}"""),
            ("define_frame_section", $$$"""{"name":"BTN B300X600","kind":"beam","depth":0.6,"width":0.3}"""),
            ("add_section", """{"name":"BTN C400X400","kind":"column","depth":0.4,"width":0.4}"""),
            ("define_frame_shape", $$$"""{"name":"BTN CIRC","shape":"Concrete Circle","material":"{{{concrete}}}","dims":{"D":0.5}}"""),
            ("define_shell_section", """{"name":"BTN SLAB250","kind":"slab","thickness":0.25}"""),
            ("define_material", """{"name":"BTN C40","fc":40000,"elastic_modulus":30000000,"unit_weight":25}"""),
            ("add_concrete", """{"name":"BTN C35","fc":35000,"elastic_modulus":28000000,"unit_weight":25}"""),
            ("define_group", $$$"""{"name":"{{{groupName}}}"}"""),
            ("assign_group_data", $$$"""{"group":"BTN GROUP2","objects":[{{{f}}}]}"""),
            ("assign_frame_data", $$$"""{"objects":[{{{f}}}],"angle":30}"""),
            ("assign_frame_data", $$$"""{"objects":[{{{f}}}],"cardinal":1}"""),
            ("assign_frame_data", $$$"""{"objects":[{{{f}}}],"offset_i":0.1,"offset_j":0.1,"rigid_zone":0.5}"""),
            ("assign_frame_data", $$$"""{"objects":[{{{f}}}],"modifiers":{"I2MOD":0.35,"I3MOD":0.35,"JMOD":0.5}}"""),
            ("assign_frame_data", $$$"""{"objects":[{{{f}}}],"release_i":["M3"],"release_j":["M3"]}"""),
            ("assign_joint_data", $$$"""{"objects":[{{{j}}}],"restraint":["UX","UY","UZ"]}"""),
            ("define_constraint", """{"name":"BTN D2","type":"Diaphragm","axis":"Z"}"""),
            ("assign_joint_constraint", $$$"""{"objects":[{{{j}}}],"constraint":"BTN D2"}"""),
            ("define_load_case", """{"name":"BTN MODAL","type":"Modal - Eigen","max_modes":20,"min_modes":1}"""),
            ("define_load_case", $$$"""{"name":"BTN LS","type":"Linear Static","loads":[{"pattern":"{{{pattern}}}","factor":1}]}"""),
            ("define_rebar_size", """{"name":"BTN 25","area":0.000491,"diameter":0.025}"""),
            ("define_mass_source", $$$"""{"name":"BTN MASS","elements":true,"added_mass":true}"""),
            ("define_spring", """{"kind":"point","name":"BTN SPR","values":{"UX":1000,"UY":1000,"UZ":5000}}"""),
            ("define_section_cut", $$$"""{"name":"BTN CUT","group":"ALL"}"""),
            ("define_function", """{"name":"BTN RS","kind":"spectrum","points":[[0,0.5],[1,1]]}"""),
            ("define_function", """{"name":"BTN TH","kind":"history","points":[[0,0],[1,1]]}"""),
            ("define_link", """{"name":"BTN LINK","type":"Linear","dofs":{"U1":{"stiffness":1000}}}"""),
            ("define_tendon_section", $$$"""{"name":"BTN TENDON","material":"{{{tendon}}}","strand_area":0.0001}"""),
            ("define_pdelta", $$$"""{"method":"non-iterative"}"""),
            ("set_live_load_reduction", """{"method":"None"}"""),
            ("set_load_cases_to_run", $$$"""{"not_run":["{{{c}}}"]}"""),
            ("add_joints", $$$"""{"points":[[{{{N(x + 0.5)}}},{{{N(y + 0.5)}}}]],"stories":["{{{top}}}"]}"""),
            ("add_frames_by_points", $$$"""{"frames":[[{{{N(x)}}},{{{N(y)}}},{{{N(zTop)}}},{{{N(x + 3)}}},{{{N(y)}}},{{{N(zTop)}}}]],"section":"{{{frame.Section}}}"}"""),
            ("add_columns", $$$"""{"points":[[{{{N(x + 0.25)}}},{{{N(y + 0.25)}}}]],"stories":["{{{top}}}"],"section":"{{{frame.Section}}}"}"""),
            ("add_beams", $$$"""{"lines":[[{{{N(x)}}},{{{N(y)}}},{{{N(x + 2)}}},{{{N(y)}}}]],"stories":["{{{top}}}"],"section":"{{{frame.Section}}}"}"""),
            ("add_braces", $$$"""{"braces":[[{{{N(x)}}},{{{N(y)}}},{{{N(x + 2)}}},{{{N(y)}}}]],"stories":["{{{top}}}"],"section":"{{{frame.Section}}}"}"""),
            ("add_areas_by_points", $$$"""{"areas":[[[{{{N(x)}}},{{{N(y)}}},{{{N(zTop)}}}],[{{{N(x + 2)}}},{{{N(y)}}},{{{N(zTop)}}}],[{{{N(x + 2)}}},{{{N(y + 2)}}},{{{N(zTop)}}}],[{{{N(x)}}},{{{N(y + 2)}}},{{{N(zTop)}}}]]],"section":"{{{shell}}}"}"""),
            ("add_slabs", $$$"""{"outlines":[[[{{{N(x)}}},{{{N(y)}}}],[{{{N(x + 2)}}},{{{N(y)}}}],[{{{N(x + 2)}}},{{{N(y + 2)}}}],[{{{N(x)}}},{{{N(y + 2)}}}]]],"stories":["{{{top}}}"],"section":"{{{shell}}}"}"""),
            ("add_walls", $$$"""{"lines":[[{{{N(x)}}},{{{N(y)}}},{{{N(x + 2)}}},{{{N(y)}}}]],"stories":["{{{top}}}"],"section":"{{{shell}}}"}"""),
            ("add_grids", """{"grids":[{"label":"BTN","direction":"X","coordinate":123.5}]}"""),
            ("move_objects", $$$"""{"objects":[{{{f}}}],"dx":0.1}"""),
            ("replicate_objects", $$$"""{"objects":[{{{f}}}],"mode":"linear","dx":0.5,"number":1}"""),
            ("divide_frames", $$$"""{"objects":[{{{beam}}}],"parts":2}"""),
            ("reverse_frames", $$$"""{"objects":[{{{beam}}}]}"""),
            ("delete_objects", $$$"""{"frames":[{{{f}}}]}"""),
            ("delete_definition", """{"kind":"combination","name":"__FIRST_COMBO__"}"""),
        };
        if (a is not null)
        {
            // Only where the model has another shell section to change to (the pile model has one).
            if (otherShell is not null) calls.Add(("set_section", $$$"""{"areas":[{{{a}}}],"section":"{{{shell}}}"}"""));
            calls.Add(("set_loads", $$$"""{"areas":[{{{a}}}],"pattern":"{{{pattern}}}","value":1.5,"add":true}"""));
            calls.Add(("assign_shell_data", $$$"""{"objects":[{{{a}}}],"modifiers":{"F11MOD":0.25,"F22MOD":0.25,"M11MOD":0.25,"M22MOD":0.25}}"""));
            // A diaphragm goes on a floor (D19011's first area is a wall).
            if (m.AreaAssigns.FirstOrDefault(x => m.Area(x.Label)?.Kind == CsiProMax.Model.AreaKind.Floor) is { } floor)
                calls.Add(("assign_diaphragm_data", $$$"""{"objects":["{{{floor.Label}}}@{{{floor.Story}}}"],"diaphragm":"BTN D1"}"""));
            calls.Add(("reverse_objects", $$$"""{"kind":"area","objects":[{{{a}}}]}"""));
            calls.Add(("delete_objects", $$$"""{"areas":[{{{a}}}]}"""));
        }
        // Commands no SAP2000 test had tried (coverage check, Ahmed 2026-12-06: every Engine command that changes the model):
        // drawing, extrusion, reference geometry and SAP2000's own objects. Links, cables, solids and the shapes made on them
        // are tried in Sequences, where the object is made first in the same save.
        var beams = m.LineAssigns.Where(x => x.Section is not null && m.Lines.FirstOrDefault(l => l.Label == x.Label) is { Kind: not CsiProMax.Model.LineKind.Column }).Take(2).Select(x => $"\"{x.Label}@{x.Story}\"").ToList();
        var quads = CsiProMax.Model.Physical.Areas(m).Where(q => q.Corners.Count == 4).Take(2).Select(q => $"\"{q.Label}@{q.Story}\"").ToList();
        // Two beams side by side (parallel, apart): two beams on one line make an area with no plane (P01, 2026-12-06).
        var flat = CsiProMax.Model.Physical.Frames(m).Where(q => q.Kind != CsiProMax.Model.LineKind.Column && Math.Abs(q.I.Z - q.J.Z) < 1e-6).Take(400).ToList();
        static (double, double) Dir(CsiProMax.Model.PhysicalFrame q) { var (dx, dy) = (q.J.X - q.I.X, q.J.Y - q.I.Y); var l = Math.Sqrt(dx * dx + dy * dy); return l < 1e-9 ? (0, 0) : (dx / l, dy / l); }
        var side = flat.SelectMany(p => flat.Where(o => o != p && o.Story == p.Story && Math.Abs(o.I.Z - p.I.Z) < 1e-6
            && Math.Abs(Dir(o).Item1 * Dir(p).Item2 - Dir(o).Item2 * Dir(p).Item1) < 1e-6
            && Math.Abs((o.I.X - p.I.X) * Dir(p).Item2 - (o.I.Y - p.I.Y) * Dir(p).Item1) > 0.1).Take(1).Select(o => (p, o))).FirstOrDefault();
        if (side.p is not null) beams = [$"\"{side.p.Label}@{side.p.Story}\"", $"\"{side.o.Label}@{side.o.Story}\""];
        if (beams.Count == 2) calls.Add(("add_areas_between_lines", $$$"""{"frames":[{{{beams[0]}}},{{{beams[1]}}}],"section":"{{{shell}}}"}"""));
        calls.Add(("add_links", $$$"""{"links":[[{{{N(x)}}},{{{N(y)}}},{{{N(x + 1)}}},{{{N(y)}}}]],"stories":["{{{top}}}"]}"""));
        var apart = CsiProMax.Model.Physical.Areas(m).Where(q => q.Corners.Count == 4).ToList();
        // Two areas in different planes, the second the first moved off its plane (a floor and the one straight above it), so the
        // solid between them has volume: two areas side by side in one plane make a flat solid (P01, Ahmed 2026-12-06).
        static bool Stacked(CsiProMax.Model.PhysicalArea p, CsiProMax.Model.PhysicalArea o)
        {
            var (a, b, c) = (p.Corners[0], p.Corners[1], p.Corners[2]);
            var (ux, uy, uz) = (b.X - a.X, b.Y - a.Y, b.Z - a.Z);
            var (vx, vy, vz) = (c.X - a.X, c.Y - a.Y, c.Z - a.Z);
            var (nx, ny, nz) = (uy * vz - uz * vy, uz * vx - ux * vz, ux * vy - uy * vx);
            var nl = Math.Sqrt(nx * nx + ny * ny + nz * nz);
            if (nl < 1e-9) return false;
            var o0 = o.Corners.OrderBy(oc => Math.Pow(oc.X - a.X, 2) + Math.Pow(oc.Y - a.Y, 2) + Math.Pow(oc.Z - a.Z, 2)).First();
            var (dx, dy, dz) = (o0.X - a.X, o0.Y - a.Y, o0.Z - a.Z);
            if (Math.Abs((dx * nx + dy * ny + dz * nz) / nl) < 0.1) return false;
            return p.Corners.All(pc => o.Corners.Any(oc => Math.Abs(pc.X + dx - oc.X) + Math.Abs(pc.Y + dy - oc.Y) + Math.Abs(pc.Z + dz - oc.Z) < 0.01));
        }
        var pair = apart.SelectMany(p => apart.Where(o => o != p && Stacked(p, o)).Take(1).Select(o => (p, o))).FirstOrDefault();
        // A model whose areas are all in one plane (P01: all 5166 at Z 20) tries it in Sequences, on an area drawn for it.
        if (pair.p is not null) calls.Add(("add_solids_between_areas", $$$"""{"areas":["{{{pair.p.Label}}}@{{{pair.p.Story}}}","{{{pair.o.Label}}}@{{{pair.o.Story}}}"]}"""));
        calls.Add(("add_wall_stack", $$$"""{"shape":"straight","at":[{{{N(x)}}},{{{N(y)}}}],"bottom_story":"{{{stories[Math.Max(0, stories.Count - 2)]}}}","top_story":"{{{top}}}"}"""));
        calls.Add(("assign_sap_loads", $$$"""{"table":"Frame Loads - Distributed","objects":[{{{f}}}],"pattern":"{{{pattern}}}","option":"add","rows":[{"Type":"Force","Dir":"Gravity","DistType":"RelDist","RelDistA":0,"RelDistB":1,"FOverLA":2,"FOverLB":2}]}"""));
        calls.Add(("auto_draw_cladding", "{}"));
        if (quads.Count > 0) calls.Add(("convert_areas_to_solids", $$$"""{"areas":[{{{quads[0]}}}]}"""));
        if (quads.Count > 0) calls.Add(("extrude_areas_to_solids", $$$"""{"areas":[{{{quads[0]}}}],"mode":"linear","dz":0.5,"number":1}"""));
        if (m.Combos.FirstOrDefault()?.Name is { } combo) calls.Add(("convert_combo_to_nonlinear", $$$"""{"name":"{{{combo}}}"}"""));
        // a cable is drawn in Sequences, after its property is defined
        // a tendon is drawn in Sequences, after a tendon section is defined
        // a link is drawn in Sequences, after its property is defined
        calls.Add(("draw_sap_object", $$$"""{"kind":"solid","points":[[{{{N(x)}}},{{{N(y)}}},{{{N(zTop)}}}],[{{{N(x + 1)}}},{{{N(y)}}},{{{N(zTop)}}}],[{{{N(x)}}},{{{N(y + 1)}}},{{{N(zTop)}}}],[{{{N(x + 1)}}},{{{N(y + 1)}}},{{{N(zTop)}}}],[{{{N(x)}}},{{{N(y)}}},{{{N(zTop + 1)}}}],[{{{N(x + 1)}}},{{{N(y)}}},{{{N(zTop + 1)}}}],[{{{N(x)}}},{{{N(y + 1)}}},{{{N(zTop + 1)}}}],[{{{N(x + 1)}}},{{{N(y + 1)}}},{{{N(zTop + 1)}}}]]}"""));
        calls.Add(("general_reference_line", $$$"""{"name":"BTN REF","points":[[{{{N(x)}}},{{{N(y)}}}],[{{{N(x + 5)}}},{{{N(y)}}}]]}"""));
        calls.Add(("quick_area_around_point", $$$"""{"at":[{{{N(x + 1)}}},{{{N(y + 1)}}}],"x":1,"y":1,"stories":["{{{top}}}"],"section":"{{{shell}}}"}"""));
        // SAP2000's own curved frame, as sap-kinds-am V01 made it: a level frame through its midpoint moved a tenth of its
        // length aside in plan, 10 segments.
        if (flat.FirstOrDefault(q => Dir(q) != (0, 0)) is { } bow)
        {
            var len = Math.Sqrt(Math.Pow(bow.J.X - bow.I.X, 2) + Math.Pow(bow.J.Y - bow.I.Y, 2));
            var (ux, uy) = Dir(bow);
            calls.Add(("set_curve", $$$"""{"object":"{{{bow.Label}}}@{{{bow.Story}}}","type":"Circular Arc - 3rd Point Coords","through":[[{{{N((bow.I.X + bow.J.X) / 2 - uy * 0.1 * len)}}},{{{N((bow.I.Y + bow.J.Y) / 2 + ux * 0.1 * len)}}},{{{N(bow.I.Z)}}}]],"segments":10}"""));
        }
        calls.Add(("set_developed_elevation", $$$"""{"name":"BTN DEV","points":[[{{{N(x)}}},{{{N(y)}}}],[{{{N(x + 5)}}},{{{N(y)}}}]]}"""));
        calls.Add(("add_dimension_lines", $$$"""{"lines":[[{{{N(x)}}},{{{N(y)}}},{{{N(x + 3)}}},{{{N(y)}}}]],"offset":0.5}"""));
        calls.Add(("set_connection_preferences", """{"code":"AISC 360-16"}"""));
        calls.Add(("set_reference_geometry", $$$"""{"points":[{"x":{{{N(x)}}},"y":{{{N(y)}}},"visible":true}],"planes":[{"z":{{{N(zTop)}}},"label":"BTN","visible":true}]}"""));
        // A second option for each command the field steps try only one way (Ahmed 2026-12-06: "all options are checked"),
        // on objects this model has, so the same list runs on a small model and a large one.
        string Q(string s) => "\"" + s + "\"";
        calls.Add(("add_stories", """{"stories":[{"name":"BTN TOP","height":3.5}]}"""));
        if (m.Stories.Count > 1)
            calls.Add(("define_stories", "{\"stories\":[" + string.Join(",", m.Stories.Skip(1).Select((q, i) =>
                $$"""{"name":{{Q(q.Name)}},"was":{{Q(q.Name)}},"height":{{N(i == m.Stories.Count - 2 ? q.Height + 0.5 : q.Height)}}}""")) + "]}"));
        // A joint at its story level: the Engine moves no point set below its story (P01's frame 1 starts at one, 849,
        // cloud run 2026-12-17), so the joint is the end of a frame whose point has none.
        bool Level(CsiProMax.Model.PlanPoint p) => p.Below == 0 && m.Points.All(o => o == p || Math.Abs(o.X - p.X) + Math.Abs(o.Y - p.Y) > 1e-6)
            && m.Lines.Where(l => l.PointI == p.Name || l.PointJ == p.Name).All(l => m.Point(l.PointI) is { Below: 0 } && m.Point(l.PointJ) is { Below: 0 });
        var level = m.LineAssigns.Select(q => (q, l: m.Lines.FirstOrDefault(l => l.Label == q.Label)))
            .Select(t => (t.q, p: t.l is null ? null : m.Point(t.l.PointI))).FirstOrDefault(t => t.p is { } p && Level(p));
        if (level.p is { } lp)
            calls.Add(("align_joints", $$$"""{"mode":"y","joints":[[{{{N(lp.X)}}},{{{N(lp.Y)}}},{{{Q(level.q.Story)}}}]],"value":{{{N(lp.Y + 0.25)}}}}"""));
        var beamLine = m.Lines.FirstOrDefault(l => l.Label == beamAssign.Label);
        if (beamLine is not null && m.Points.FirstOrDefault(p => p.Name == beamLine.PointI) is { } bi)
            calls.Add(("reshape_object", $$$"""{"object":{{{beam}}},"from":[{{{N(bi.X)}}},{{{N(bi.Y)}}}],"to":[{{{N(bi.X)}}},{{{N(bi.Y + 0.25)}}}]}"""));
        // The joint nearest to the first one in plan, merged with a tolerance just over their distance.
        // Both at their story level, as Merge Joints leaves a point set below its story alone (P01 merged none, 2026-12-17).
        if (m.Points.FirstOrDefault(p => p.Below == 0) is { } m1
            && m.Points.Where(p => p.Name != m1.Name && p.Below == 0).OrderBy(p => Math.Pow(p.X - m1.X, 2) + Math.Pow(p.Y - m1.Y, 2)).FirstOrDefault() is { } near)
            calls.Add(("merge_joints", $$$"""{"joints":[{{{Q(m1.Name)}}},{{{Q(near.Name)}}}],"tolerance":{{{N(Math.Sqrt(Math.Pow(near.X - m1.X, 2) + Math.Pow(near.Y - m1.Y, 2)) + 0.001)}}}}"""));
        calls.Add(("frame_section_to_sd", $$$"""{"name":{{{Q(frame.Section!)}}},"convert":true}"""));
        calls.Add(("define_pier_spandrel", """{"kind":"spandrel","name":"BTN S1","multistory":true}"""));
        calls.Add(("define_lane", $$$"""{"name":"BTN LANE","frames":[{{{beam}}}],"offset":1,"width":2.5}"""));
        calls.Add(("relabel_objects", "{}"));
        if (CsiProMax.Model.Physical.Areas(m).FirstOrDefault(q => q.Kind == CsiProMax.Model.AreaKind.Floor && q.Corners.Count == 4) is { } fl)
        {
            // The floor shrunk by a tenth of its size towards its middle (Edit Shells > Expand/Shrink).
            var (cx, cy) = (fl.Corners.Average(q => q.X), fl.Corners.Average(q => q.Y));
            calls.Add(("replace_floors", $$$"""{"objects":[{{{Q(fl.Label + "@" + fl.Story)}}}],"outlines":[[{{{string.Join(",", fl.Corners.Select(q => $"[{N(cx + (q.X - cx) * 0.9)},{N(cy + (q.Y - cy) * 0.9)}]"))}}}]]}"""));
        }
        if (CsiProMax.Model.Physical.Areas(m).FirstOrDefault(q => q.Kind == CsiProMax.Model.AreaKind.Wall && q.Corners.Count == 4) is { } wall)
        {
            // An opening given by its corners, in the middle of the wall's plane (the field steps give one by wall, from and sill).
            var k = wall.Corners;
            CsiProMax.Model.Xyz At(double u, double v) => new(k[0].X + (k[1].X - k[0].X) * u + (k[3].X - k[0].X) * v,
                k[0].Y + (k[1].Y - k[0].Y) * u + (k[3].Y - k[0].Y) * v, k[0].Z + (k[1].Z - k[0].Z) * u + (k[3].Z - k[0].Z) * v);
            string P(CsiProMax.Model.Xyz q) => $"[{N(q.X)},{N(q.Y)},{N(q.Z)}]";
            calls.Add(("add_wall_openings", "{\"openings\":[{\"corners\":[" + string.Join(",", new[] { At(0.3, 0.3), At(0.7, 0.3), At(0.7, 0.7), At(0.3, 0.7) }.Select(P)) + "]}]}"));
        }
        var firstCombo = m.Combos.FirstOrDefault()?.Name;
        foreach (var (t, args) in calls)
        {
            if (args.Contains("__FIRST_COMBO__")) { if (firstCombo is not null) yield return (t, args.Replace("__FIRST_COMBO__", firstCombo)); continue; }
            yield return (t, args);
        }
    }
}

static class SdbButtonList
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_LIST_BUTTONS") is not { Length: > 0 } path) yield break;
        yield return ("list the Engine's model-changing commands", () =>
            File.WriteAllLines(path, CsiProMax.Assistant.Tools.HandModel.Tools.Values.Where(t => t.Ask != CsiProMax.Assistant.Tools.Ask.Never)
                .OrderBy(t => t.Name).Select(t => t.Name + "\t" + t.Ask + "\t" + System.Text.RegularExpressions.Regex.Replace(t.Schema ?? "", @"\s+", " "))));
    }
}
