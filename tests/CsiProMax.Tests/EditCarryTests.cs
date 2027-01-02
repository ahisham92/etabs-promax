using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Field;
using CsiProMax.Assistant.Tools;
using CsiProMax.E2k;
using CsiProMax.F2k;
using CsiProMax.Model;
using CsiProMax.S2k;

/// <summary>
/// An edit made in the Engine reaches the program whole (Ahmed 2026-12-03: "complete data updates are smooth" in
/// ETABS, SAP2000 and SAFE). Each edit is made with the very tools the chat and the Engine's forms call, on the
/// programs' own model files; the model is then written as the program's text file (what the program opens, with no
/// CSI ProMax model carried in it) and read back. What the read-only tools show of the edited model must be what they
/// show of the file read back: whatever differs is what the program would not get.
/// </summary>
static class EditCarryTests
{
    public sealed record Finding(string Program, string Sample, string Tool, string Args, List<string> Lost);

    /// <summary>The program's text file of the model, with nothing of CSI ProMax's carried in it, read back.</summary>
    public static string Text(StructuralModel m) => m.Target switch
    {
        "sap2000" => S2kWriter.Write(m, "model.s2k").Text,
        "safe" => F2kWriter.Write(m).Text,
        _ => E2kWriter.Write(m),
    };

    public static StructuralModel Reread(StructuralModel m)
    {
        switch (m.Target)
        {
            case "sap2000": { var r = S2kReader.Read(S2kWriter.Write(m, "model.s2k").Text, m.Title); r.Model.Target = "sap2000"; return r.Model; }
            case "safe": { var r = F2kReader.Read(F2kWriter.Write(m).Text, m.Title); r.Model.Target = "safe"; return r.Model; }
            default: { var r = E2kReader.Read(E2kWriter.Write(m)); r.Target = m.Target; return AfterOpen(m, r); }
        }
    }

    /// <summary>
    /// What ETABS gets after the .e2k opens: ModelerTables.Apply puts the definitions and object assignments the .e2k has
    /// no keyword for in through ETABS's own tables (the definition tables ETABS has, and each object's assignment table
    /// rows). Offline, those rows are taken across as Apply sends them, so the check sees the whole path into ETABS.
    /// </summary>
    static StructuralModel AfterOpen(StructuralModel sent, StructuralModel opened)
    {
        foreach (var (table, rows) in sent.DefinitionTables ?? [])
            if (ProgramOptions.HasDefinitionTable(ProgramOptions.Etabs, table) && !EtabsDetailingTables.IsEngineOnly(table))
            {
                opened.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
                opened.DefinitionTables[table] = rows.Select(r => new Dictionary<string, string>(r)).ToList();
            }
        void Tables(Assign from, Assign? to)
        {
            if (to is null || from.Tables is null) return;
            foreach (var (table, rows) in from.Tables)
                if (ProgramOptions.HasAssignTable(ProgramOptions.Etabs, table))
                {
                    to.Tables ??= new(StringComparer.OrdinalIgnoreCase);
                    to.Tables[table] = rows.Select(r => new Dictionary<string, string>(r)).ToList();
                }
        }
        foreach (var a in sent.LineAssigns) Tables(a, opened.LineAssigns.Find(x => x.Label == a.Label && x.Story == a.Story));
        foreach (var a in sent.AreaAssigns) Tables(a, opened.AreaAssigns.Find(x => x.Label == a.Label && x.Story == a.Story));
        foreach (var a in sent.PointAssigns) Tables(a, opened.PointAssigns.Find(x => x.Point == a.Point && x.Story == a.Story));
        return opened;
    }

    static readonly string[] Views = ["get_model_context", "model_definitions", "list_properties", "list_load_definitions", "list_load_patterns", "property_definitions", "structure_definitions", "analysis_definitions", "extra_definitions", "query_objects", "e2k_items"];

    /// <summary>The view with each object drawn since the SAP2000 file was read under the number it gets in the file (Ahmed 2027-01-02), as the file read back has it.</summary>
    static HashSet<string> Numbered(StructuralModel m, HashSet<string> view)
    {
        if (m.Target != "sap2000" || S2kWriter.Write(m).Numbers is not { Count: > 0 } numbers) return view;
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (label, story) in m.LineAssigns.Select(a => (a.Label, a.Story))) if (numbers.TryGetValue("frame|" + S2kWriter.Name(label, story), out var n)) names[label + "@" + story] = n;
        foreach (var (label, story) in m.AreaAssigns.Select(a => (a.Label, a.Story))) if (numbers.TryGetValue("area|" + S2kWriter.Name(label, story), out var n)) names[label + "@" + story] = n;
        // An object is B1@Story1 in most lines, and Story1|B1 in a load's.
        return [.. view.Select(l => System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Replace(l, @"(\w+)@(\w+)", x => names.TryGetValue(x.Value, out var n) ? n + "@" + x.Groups[2].Value : x.Value),
            @"(\w+)\|(\w+)(?=\|)", x => names.TryGetValue(x.Groups[2].Value + "@" + x.Groups[1].Value, out var n) ? x.Groups[1].Value + "|" + n : x.Value))];
    }

    /// <summary>The view of the file read back, for an edit that puts an object above the highest level of a SAP2000 model. SAP2000 has no stories, so the
    /// reader gives such an object a level of its own, where the Engine keeps it on the top story: the same object at the same place under another
    /// story's name. That name is set back here, so its place, section, loads and diaphragm are still compared (2027-01-02).</summary>
    static HashSet<string> OnTopStory(StructuralModel edited, StructuralModel back, HashSet<string> view)
    {
        if (edited.Target != "sap2000" || edited.Stories.Count == 0) return view;
        var at = Enumerable.Range(0, edited.Stories.Count).MaxBy(edited.Elevation);
        var top = edited.Stories[at].Name;
        var above = Enumerable.Range(0, back.Stories.Count).Where(i => edited.Stories.TrueForAll(e => e.Name != back.Stories[i].Name) && back.Elevation(i) > edited.Elevation(at) + 1e-3).Select(i => back.Stories[i].Name).ToList();
        if (above.Count == 0) return view;
        var named = new System.Text.RegularExpressions.Regex($@"(?<=@|: ?)({string.Join("|", above.Select(System.Text.RegularExpressions.Regex.Escape))})\b");
        return [.. view.Select(l => l.StartsWith("extra_definitions.slab_story=", StringComparison.Ordinal) ? "extra_definitions.slab_story=" + top : named.Replace(l, top))];
    }

    /// <summary>What the read-only tools show of the model, a line per value.</summary>
    public static HashSet<string> View(StructuralModel m)
    {
        var link = new OfflineEtabs(ModelFile.FromJson(ModelFile.ToJson(m)));
        var lines = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in Views)
        {
            if (!HandModel.Tools.TryGetValue(name, out var tool) && !ProgramTools.Modeler.Any(t => t.Name == name)) continue;
            tool ??= ProgramTools.Modeler.First(t => t.Name == name);
            JsonNode? answer;
            try { using var doc = JsonDocument.Parse("{}"); answer = tool.Run(doc.RootElement, link); }
            catch (Exception ex) { lines.Add($"{name}: refused {ex.GetType().Name}"); continue; }
            Flatten(name, answer, lines);
        }
        // A floor diaphragm's joints are compared by their place, in structure_definitions ("at"): a floor moved above the highest level gets a
        // level of its own in the .s2k, so the same joint has another story's name there (2027-01-02).
        if (link.Model.Target == "sap2000")
            foreach (var d in link.Model.Diaphragms) lines.RemoveWhere(l => l.StartsWith($"extra_definitions.constraints[{d.Name}].joints[", StringComparison.Ordinal));
        // Every object with its section and place, every joint's restraint, every object load.
        static string R(double v) => Math.Round(v, 4).ToString(System.Globalization.CultureInfo.InvariantCulture);
        foreach (var f in link.Frames()) lines.Add($"frame {f.Name}@{f.Story} {f.Kind} {f.Section} {R(f.X1)},{R(f.Y1)},{R(f.Z1)} {R(f.X2)},{R(f.Y2)},{R(f.Z2)}");
        foreach (var a in link.Areas()) lines.Add($"area {a.Name} {a.Kind} {a.Section} " + string.Join(" ", a.Corners.Select(c => $"{R(c.X)},{R(c.Y)},{R(c.Z)}")));
        foreach (var p in link.Points()) { var r = link.Restraint(p.Name); if (r.Any(x => x)) lines.Add($"restraint {R(p.X)},{R(p.Y)},{R(p.Z)} " + string.Concat(r.Select(x => x ? '1' : '0'))); }
        // The program's own table rows the model keeps (definitions, and each object's assignment rows), field by field.
        static string Row(Dictionary<string, string> r) => string.Join("|", r.Where(kv => kv.Key != "UniqueName" && kv.Value.Length > 0).OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value));
        foreach (var (table, rows) in m.DefinitionTables ?? []) foreach (var r in rows) lines.Add($"table {table}: {Row(r)}");
        foreach (var a in m.LineAssigns.Concat<Assign>(m.AreaAssigns))
            foreach (var (table, rows) in a.Tables ?? []) foreach (var r in rows) lines.Add($"assigntable {table} {(a is LineAssign l ? l.Label : ((AreaAssign)a).Label)}@{a.Story}: {Row(r)}");
        foreach (var a in m.PointAssigns) foreach (var (table, rows) in a.Tables ?? []) foreach (var r in rows) lines.Add($"assigntable {table} {a.Point}@{a.Story}: {Row(r)}");
        // Pairs as written; a modifier of 1 is the default, so whether it is written is no difference.
        static string Toks(Assign a)
        {
            var words = new List<string>();
            foreach (var e in a.Extra)
                for (var i = 0; i < e.Count; i++)
                    if (i + 1 < e.Count && (e[i].EndsWith("MOD", StringComparison.Ordinal) && e[i + 1] == "1" || e[i] == "USERJOINT")) i++;
                    else words.Add(e[i] + (i + 1 < e.Count && !char.IsLetter(e[i + 1].TrimStart('"', '-')[0]) ? " " + e[++i] : ""));
            return string.Join(" ", words.OrderBy(x => x, StringComparer.Ordinal));
        }
        foreach (var a in link.Model.LineAssigns) lines.Add($"lineassign {a.Label}@{a.Story} {Toks(a)}");
        foreach (var a in link.Model.AreaAssigns) lines.Add($"areaassign {a.Label}@{a.Story} {Toks(a)}");
        // A point assign that holds nothing (a support set free) is no assign at all in any program's file.
        // Keyed by the joint's place, not its label: a program that lists only restrained joints (SAFE) numbers its
        // points again when a support is set free, so the same label names another joint in the file read back.
        string At(string point) => link.Model.Point(point) is { } pp ? $"{R(pp.X)},{R(pp.Y)}" : point;
        foreach (var a in link.Model.PointAssigns)
            if ($"{a.Restraint} {a.Diaphragm} {Toks(a)}".Trim().Length > 0) lines.Add($"pointassign {At(a.Point)}@{a.Story} {a.Restraint} {a.Diaphragm} {Toks(a)}");
        foreach (var t in OfflineEtabs.LoadTables)
            foreach (var row in link.ReadTable(t, null, null).Rows) lines.Add($"load {t}: " + string.Join("|", row.Where((_, i) => i != 2)));
        return lines;
    }

    static void Flatten(string path, JsonNode? n, HashSet<string> into)
    {
        switch (n)
        {
            case JsonObject o: foreach (var (k, v) in o) Flatten(path + "." + k, v, into); break;
            case JsonArray a:
                for (var i = 0; i < a.Count; i++)
                {
                    // Items keyed by their name where they have one, so a new item does not shift the others.
                    var key = a[i] is JsonObject io && (io["name"] ?? io["Name"] ?? io["label"]) is JsonValue nv ? nv.ToString() : a[i] is JsonValue sv && sv.TryGetValue<string>(out var str) ? str : i.ToString();
                    Flatten($"{path}[{key}]", a[i], into);
                }
                break;
            case JsonValue v:
                var s = v.TryGetValue<double>(out var d) ? (Math.Abs(d) < 1e-9 ? "0" : d.ToString("G6", System.Globalization.CultureInfo.InvariantCulture)) : v.ToString();
                into.Add(path + "=" + s);
                break;
            default: into.Add(path + "=null"); break;
        }
    }

    public static List<Finding> Measure(string program, string sample, StructuralModel start, int tries, int seed, TimeSpan budget, Action<string>? say = null)
    {
        var findings = new List<Finding>();
        var until = DateTime.UtcNow + budget;
        var random = new Random(seed);
        var baseView = View(start);
        var baseFile = View(Reread(start));
        var json = ModelFile.ToJson(start);
        var tried = 0; var editing = new HashSet<string>();
        // A tool the program does not have is hidden on its model (ToolPrograms, Ahmed 2026-12-06), so it is no edit there.
        var tools = HandModel.Tools.Values.Where(t => t.Ask != Ask.Never && ModelFuzz.Fuzzed(t) && CsiProMax.Assistant.Tools.ToolPrograms.Has(program, t.Name)).OrderBy(t => t.Name, StringComparer.Ordinal).ToList();
        foreach (var tool in tools)
        {
            var made = 0;
            for (var i = 0; i < tries && DateTime.UtcNow < until && made < 3; i++)
            {
                var link = new OfflineEtabs(ModelFile.FromJson(json));
                var args = ModelFuzz.Make(tool.Schema, ModelFuzz.Names(link.Model), random).ToJsonString();
                try { using var doc = JsonDocument.Parse(args); tool.Invoke(doc.RootElement, link); }
                catch (Exception) { continue; }
                if (ModelFile.ToJson(link.Model) == json) continue;
                made++; editing.Add(tool.Name);
                HashSet<string> edited, file;
                try { edited = Numbered(link.Model, View(link.Model)); var back = Reread(link.Model); file = OnTopStory(link.Model, back, View(back)); }
                catch (Exception ex) { findings.Add(new Finding(program, sample, tool.Name, args, [$"the file could not be written or read back: {ex.GetType().Name}: {ex.Message}"])); continue; }
                // What the edit changed in the view, that the file read back does not show (beyond what the unedited file already lost).
                var changed = edited.Except(baseView).ToList();
                var lost = changed.Where(l => !file.Contains(l) && baseFile.Contains(l) == baseView.Contains(l)).ToList();
                var gone = baseView.Except(edited).Where(l => file.Contains(l) && !baseFile.Except(baseView).Contains(l)).ToList();
                var all = lost.Select(l => "not carried: " + l).Concat(gone.Select(l => "still there: " + l)).ToList();
                // A new model made for another program (new_model with program) is that program's model now.
                if (all.Count > 0) findings.Add(new Finding(link.Model.Target is { Length: > 0 } now ? now : program, sample, tool.Name, args, all));
            }
        }
        say?.Invoke($"{program} {sample}: view {baseView.Count} lines, file read back loses {baseView.Except(baseFile).Count()} unedited; {editing.Count} of {tools.Count} tools made an edit; no edit from: {string.Join(" ", tools.Select(t => t.Name).Except(editing))}");
        return findings;
    }

    /// <summary>Valid edits an engineer makes, with the model's own names put in for {beam}, {col}, {area}, ...</summary>
    static readonly (string Tool, string Args)[] Edits =
    [
        ("set_section", """{"frames":["{beam}"],"section":"{fsec2}"}"""),
        ("set_section", """{"areas":["{area}"],"section":"{asec2}"}"""),
        ("set_loads", """{"frames":["{beam}"],"pattern":"{pattern}","value":7.5}"""),
        ("set_loads", """{"areas":["{area}"],"pattern":"{pattern}","value":2.5}"""),
        ("assign_object_loads", """{"kind":"joint_force","pattern":"{pattern}","objects":["{point}"],"values":{"fz":-12,"mx":3}}"""),
        ("assign_object_loads", """{"kind":"frame_point","pattern":"{pattern}","objects":["{beam}"],"values":{"value":9,"at":0.25}}"""),
        ("assign_object_loads", """{"kind":"frame_trapezoid","pattern":"{pattern}","objects":["{beam}"],"values":{"start":2,"end":4,"from":0.1,"to":0.9}}"""),
        ("assign_object_loads", """{"kind":"frame_temperature","pattern":"{pattern}","objects":["{beam}"],"values":{"temperature":20}}"""),
        ("assign_object_loads", """{"kind":"shell_uniform","pattern":"{pattern}","objects":["{area}"],"values":{"value":1.5},"dir":"Z"}"""),
        ("assign_object_loads", """{"kind":"shell_temperature","pattern":"{pattern}","objects":["{area}"],"values":{"temperature":15}}"""),
        ("assign_object_loads", """{"kind":"joint_displacement","pattern":"{pattern}","objects":["{point}"],"values":{"uz":-0.01}}"""),
        ("set_supports", """{"type":"pinned","points":["{point}"]}"""),
        ("set_supports", """{"type":"fixed","points":["{free}"]}"""),
        ("assign_joint_data", """{"objects":["{point}"],"restraint":["UX","UY","UZ","RZ"]}"""),
        ("assign_frame_data", """{"objects":["{beam}"],"release_i":["M3"],"release_j":["M3"]}"""),
        ("assign_frame_data", """{"objects":["{beam}"],"modifiers":{"I3MOD":0.35,"I2MOD":0.35}}"""),
        ("assign_frame_data", """{"objects":["{beam}"],"angle":30}"""),
        ("assign_frame_data", """{"objects":["{col}"],"cardinal":8}"""),
        ("assign_frame_data", """{"objects":["{beam}"],"offset_i":0.2,"offset_j":0.2,"rigid_zone":0.5}"""),
        ("assign_shell_data", """{"objects":["{area}"],"modifiers":{"M11MOD":0.25,"M22MOD":0.25}}"""),
        ("add_beams", """{"lines":[[{x0},{y0},{x1},{y0}]],"stories":["{story}"],"section":"{bsec}"}"""),
        ("add_columns", """{"points":[[{xm},{ym}]],"stories":["{story}"],"section":"{csec}"}"""),
        ("add_frames_by_points", """{"frames":[[{x0},{y0},{z0},{x1},{y1},{z1}]],"section":"{bsec}","brace":true}"""),
        ("add_slabs", """{"outlines":[[[{x0},{y0}],[{xm},{y0}],[{xm},{ym}],[{x0},{ym}]]],"stories":["{story}"],"section":"{ssec}"}"""),
        ("add_walls", """{"lines":[[{x0},{y0},{xm},{y0}]],"stories":["{story}"],"section":"{wsec}"}"""),
        ("add_joints", """{"points":[[{xm},{ym}]],"stories":["{story}"]}"""),
        ("delete_objects", """{"frames":["{beam}"]}"""),
        ("delete_objects", """{"areas":["{area}"]}"""),
        ("move_objects", """{"objects":["{beam}"],"dz":0.25}"""),
        // A slab corner and a beam moved far away (the random edits of 2026-12-04 lost a SAFE slab's loads this way).
        ("move_objects", """{"objects":["{area}","{beam}"],"dx":1000}"""),
        ("replicate_objects", """{"objects":["{beam}"],"mode":"linear","dx":0.5,"number":1}"""),
        ("divide_frames", """{"objects":["{beam}"],"parts":2}"""),
        ("define_load_pattern", """{"name":"CPM-P","type":"Live","self_weight":0}"""),
        ("define_load_pattern", """{"name":"{pattern}","was":"{pattern}","type":"Super Dead","self_weight":0}"""),
        ("define_load_case", """{"name":"CPM-LC","type":"Linear Static","loads":[{"pattern":"{pattern}","factor":1.2}]}"""),
        ("define_combination", """{"name":"CPM-COMB","cases":[{"case":"{case}","factor":1.4}]}"""),
        ("define_combination", """{"name":"CPM-ENV","type":"Envelope","cases":[{"case":"{case}","factor":1}]}"""),
        // A combination turned into a nonlinear static case (ETABS objects thread, 2026-12-04: SAFE's file left the case out).
        ("define_combination>convert_combo_to_nonlinear", """{"name":"CPM-NLC","cases":[{"case":"{pattern}","factor":1.2}]} >> {"name":"CPM-NLC"}"""),
        ("define_material", """{"name":"CPM-C40","fc":40000,"elastic_modulus":30000000,"unit_weight":25}"""),
        ("define_frame_section", """{"name":"CPM-R400","kind":"beam","depth":0.6,"width":0.4,"material":"{cmat}"}"""),
        ("define_shell_section", """{"name":"CPM-S250","kind":"slab","thickness":0.25,"material":"{cmat}"}"""),
        ("define_mass_source", """{"elements":true,"added_mass":true,"loads":[{"pattern":"{pattern}","factor":0.25}]}"""),
        ("define_pdelta", """{"method":"non-iterative","loads":[{"pattern":"{pattern}","factor":1}]}"""),
        ("set_load_cases_to_run", """{"all":true,"not_run":["{case}"]}"""),
        ("define_spring", """{"kind":"point","name":"CPM-PS","values":{"UZ":5000}}"""),
        ("define_group", """{"name":"CPM-G"}"""),
        ("define_grids", """{"grids":[{"label":"CPM1","direction":"X","coordinate":{xm}}]}"""),
        // The grid system's name (not in SAP2000, which refuses it) and bubble size (ETABS objects thread, 2026-12-04).
        ("define_grids", """{"grids":[{"label":"CPM1","direction":"X","coordinate":{xm}}],"system_name":"CPM-GS","bubble_size":1.7}"""),
        ("define_grids", """{"grids":[{"label":"CPM1","direction":"X","coordinate":{xm}}],"bubble_size":1.7}"""),
        ("define_grids", """{"grids":[],"bubble_size":0.5}"""),
        // A second grid system with its own place, turn and line (SAFE's .f2k gave its lines to the first until 2026-12-30).
        ("define_grid_system", """{"name":"CPM-G2","origin_x":5,"origin_y":3,"rotation":30,"bubble_size":1.5,"grids":[{"label":"Q1","direction":"X","coordinate":2},{"label":"Q2","direction":"Y","coordinate":1}]}"""),
        ("define_group", """{"name":"Story1"}"""),
        ("define_grids", """{"grids":[{"label":"\u0022","direction":"Y","coordinate":1}]}"""),
        // A support joint at the base in a group: SAFE's file left it out, as only the slab level's points were looked at.
        ("define_group>assign_group_data", """{"name":"CPM-G4"} >> {"group":"CPM-G4","objects":["{basejoint}"],"joints":true}"""),
        // Every other Engine tool that changes the model (Ahmed 2026-12-04: no modelling gap in the three programs).
        ("add_areas_by_points", """{"areas":[[[{x0},{y0},{z1}],[{xm},{y0},{z1}],[{xm},{ym},{z1}]]],"section":"{ssec}"}"""),
        ("add_braces", """{"braces":[[{x0},{y0},{x1},{y1}]],"stories":["{story}"],"section":"{bsec}"}"""),
        ("add_combination", """{"name":"CPM-AC","cases":[{"case":"{case}","factor":1.2}]}"""),
        ("add_concrete", """{"name":"CPM-C35","fc":35000,"elastic_modulus":29000000,"unit_weight":24}"""),
        ("add_grids", """{"grids":[{"label":"CPM2","direction":"Y","coordinate":{ym}}]}"""),
        ("add_load_pattern", """{"name":"CPM-W","type":"Wind","self_weight":0}"""),
        ("add_section", """{"name":"CPM-C500","kind":"column","depth":0.5,"width":0.5,"material":"{cmat}"}"""),
        ("add_stories", """{"stories":[{"name":"CPM-TOP","height":3.5}]}"""),
        ("define_stories", """{"stories":[{"name":"{story}","was":"{story}","height":4.25}]}"""),
        ("align_joints", """{"mode":"x","joints":[[{xm},{ym},"{story}"]],"value":{x0}}"""),
        ("define_diaphragm>assign_diaphragm_data", """{"name":"CPM-D2"} >> {"objects":["{area}"],"diaphragm":"CPM-D2"}"""),
        ("define_group>assign_group_data", """{"name":"CPM-G2"} >> {"group":"CPM-G2","objects":["{beam}"]}"""),
        ("define_constraint>assign_joint_constraint", """{"name":"CPM-BODY2","type":"Body","dofs":["UX","UY","UZ"]} >> {"objects":["{point}"],"constraint":"CPM-BODY2"}"""),
        ("define_pier_spandrel>assign_pier_spandrel_data", """{"kind":"pier","name":"CPM-P2"} >> {"objects":["{wallobj}"],"pier":"CPM-P2"}"""),
        ("define_table_rows>assign_shell_load_set", """{"table":"Shell Uniform Load Sets","name":"CPM-LS","rows":[{"Name":"CPM-LS","LoadPattern":"{pattern}","LoadValue":"1.5"}]} >> {"objects":["{area}"],"set":"CPM-LS"}"""),
        ("define_constraint", """{"name":"CPM-BODY","type":"Body","dofs":["UX","UY","UZ"]}"""),
        ("define_deck", """{"name":"CPM-DECK","deck_type":"Filled","slab_depth":0.065,"rib_depth":0.075,"rib_width_top":0.15,"rib_width_bottom":0.1,"rib_spacing":0.3,"slab_material":"{cmat}","deck_material":"{smat}"}"""),
        ("define_diaphragm", """{"name":"CPM-D","semi_rigid":true}"""),
        ("define_frame_section>define_frame_rebar", """{"name":"CPM-R450","kind":"column","depth":0.45,"width":0.45,"material":"{cmat}"} >> {"section":"CPM-R450","values":{"Cover":0.05}}"""),
        ("define_frame_shape", """{"name":"CPM-CIRC","shape":"Concrete Circle","material":"{cmat}","dims":{"D":0.6}}"""),
        ("define_function", """{"name":"CPM-TH","kind":"history","points":[[0,0],[1,1],[2,0]]}"""),
        ("define_load_case>define_hyperstatic_case", """{"name":"CPM-LC2","type":"Linear Static","loads":[{"pattern":"{pattern}","factor":1}]} >> {"name":"CPM-HYP","base_case":"CPM-LC2"}"""),
        ("define_link", """{"name":"CPM-LINK","type":"Linear","dofs":{"U1":{"stiffness":1000}}}"""),
        ("define_material_data", """{"name":"{cmat}","was":"{cmat}","type":"Concrete","values":{"E":31000000}}"""),
        ("define_pier_spandrel", """{"kind":"pier","name":"CPM-P1"}"""),
        ("define_pier_spandrel", """{"kind":"spandrel","name":"CPM-S1"}"""),
        ("define_rebar_size", """{"name":"CPM-28","area":0.000616,"diameter":0.028}"""),
        ("define_group>assign_group_data>define_section_cut", """{"name":"CPM-G3"} >> {"group":"CPM-G3","objects":["{beam}"]} >> {"name":"CPM-CUT","group":"CPM-G3"}"""),
        ("define_shell_type", """{"name":"CPM-W300","kind":"wall","thickness":0.3,"material":"{cmat}"}"""),
        ("define_strip", """{"name":"CPM-STRIP","story":"{story}","layer":"A","points":[[{x0},{ym}],[{x1},{ym}]],"width_left":1,"width_right":1}"""),
        ("define_tendon_section", """{"name":"CPM-TEN","material":"{tmat}","strand_area":0.0001}"""),
        ("define_lane", """{"name":"CPM-LANE","frames":["{beam}"],"width":3}"""),
        ("define_vehicle", """{"name":"CPM-VEH","axles":[{"load":100,"spacing":0},{"load":100,"spacing":4}]}"""),
        ("define_vehicle>define_vehicle_class", """{"name":"CPM-VEH2","axles":[{"load":100,"spacing":0},{"load":100,"spacing":4}]} >> {"name":"CPM-VC","vehicles":[{"vehicle":"CPM-VEH2","scale":1}]}"""),
        ("draw_opening", """{"name":"CPM-OPEN","story":"{story}","points":[[{x0},{y0}],[{xm},{y0}],[{xm},{ym}],[{x0},{ym}]]}"""),
        ("define_rebar_size>draw_slab_rebar", """{"name":"CPM-28","area":0.000616,"diameter":0.028} >> {"name":"CPM-RB","story":"{story}","from":[{x0},{ym}],"to":[{x1},{ym}],"width_left":0.5,"width_right":0.5,"bar_size":"CPM-28","material":"{rmat}","total_bars":4}"""),
        ("define_tendon_section>draw_tendon", """{"name":"CPM-TEN2","material":"{tmat}","strand_area":0.0001} >> {"name":"CPM-T","story":"{story}","points":[[{x0},{ym}],[{x1},{ym}]],"section":"CPM-TEN2","strands":4}"""),
        ("join_frames", """{"objects":["{beam}","{beam2}"]}"""),
        ("merge_joints", """{"joints":["{mj1}","{mj2}"],"tolerance":{mtol}}"""),
        ("paste_object_loads", """{"from":"{area}","objects":["{area2}"],"types":["UNIFF"]}"""),
        ("replace_floors", """{"objects":["{area}"],"outlines":[[[{x0},{y0}],[{xm},{y0}],[{xm},{ym}],[{x0},{ym}]]]}"""),
        ("reshape_object", """{"object":"{beam}","from":[{bx},{by}],"to":[{bx},{by2}]}"""),
        ("reverse_frames", """{"objects":["{beam}"]}"""),
        ("reverse_objects", """{"kind":"area","objects":["{area}"]}"""),
        ("set_lateral_load", """{"name":"CPM-EQ","kind":"seismic","code":"User Coefficient","values":{"Dir":"X","C":"0.08","K":"1"}}"""),
        ("set_live_load_reduction", """{"method":"Code","code":"ASCE7-10"}"""),
        ("set_punching_overwrite", """{"point":"{pointname}","story":"{story}","check":"No"}"""),
        ("set_slab_line_release", """{"name":"CPM-REL","story":"{story}","points":[[{x0},{ym}],[{x1},{ym}]],"moment_left":true}"""),
        ("delete_definition", """{"kind":"frame_section","name":"{unused}"}"""),
        ("relabel_objects", """{}"""),
    ];

    static string Fill(string args, StructuralModel m)
    {
        var link = new OfflineEtabs(m);
        var frames = link.Frames();
        var beam = frames.FirstOrDefault(f => f.Kind == "beam") ?? frames.FirstOrDefault();
        var col = frames.FirstOrDefault(f => f.Kind == "column") ?? frames.FirstOrDefault();
        var area = m.AreaAssigns.FirstOrDefault(a => a.Section is not null);
                var fsec = m.FrameSections.Select(s => s.Name).FirstOrDefault(s => s != beam?.Section) ?? "";
        var asec = m.ShellSections.Select(s => s.Name).FirstOrDefault(s => s != area?.Section) ?? "";
        var xs = m.Points.Select(p => p.X).DefaultIfEmpty(0).ToList(); var ys = m.Points.Select(p => p.Y).DefaultIfEmpty(0).ToList();
        double x0 = xs.Min(), x1 = xs.Max(), y0 = ys.Min(), y1 = ys.Max();
        var story = m.Stories.Count > 1 ? m.Stories[1].Name : m.Stories.FirstOrDefault()?.Name ?? "";
        var pa = m.PointAssigns.FirstOrDefault(p => p.Restraint is not null) ?? m.PointAssigns.FirstOrDefault();
        var point = pa is null ? (m.Points.FirstOrDefault()?.Name ?? "") + "@" + story : pa.Point + "@" + pa.Story;
        var top = m.Stories.LastOrDefault()?.Name ?? "";
        var free = m.Points.Select(p => p.Name + "@" + top).FirstOrDefault(p => !m.PointAssigns.Any(a => a.Point + "@" + a.Story == p && a.Restraint is not null)) ?? point;
        static string N(double v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        var slab = m.ShellSections.FirstOrDefault(s => !s.IsWall && !s.IsDeck)?.Name ?? asec;
        var wall = m.ShellSections.FirstOrDefault(s => s.IsWall)?.Name ?? slab;
        var beam2 = frames.FirstOrDefault(f => f != beam && beam is not null && f.Kind == beam.Kind && f.Story == beam.Story && Math.Abs(f.X1 - beam.X2) < 1e-6 && Math.Abs(f.Y1 - beam.Y2) < 1e-6);
        var area2 = m.AreaAssigns.FirstOrDefault(a => a.Section is not null && a != area);
        var wallObj = m.AreaAssigns.FirstOrDefault(a => a.Section is { } sec && m.ShellSections.Any(s => s.Name == sec && s.IsWall));
        var used = m.LineAssigns.Select(l => l.Section).ToHashSet();
        var unused = m.FrameSections.Select(s => s.Name).FirstOrDefault(s => !used.Contains(s)) ?? "";
        string Mat(string type) => m.Materials.FirstOrDefault(x => x.Type.Equals(type, StringComparison.OrdinalIgnoreCase))?.Name ?? "";
        var (mj1, mj2) = m.Points.Count > 1 ? (m.Points[0], m.Points.Skip(1).MinBy(q => Math.Abs(q.X - m.Points[0].X) + Math.Abs(q.Y - m.Points[0].Y))!) : (m.Points.FirstOrDefault(), m.Points.FirstOrDefault());
        var mtol = mj1 is null || mj2 is null ? 0.01 : Math.Sqrt(Math.Pow(mj1.X - mj2.X, 2) + Math.Pow(mj1.Y - mj2.Y, 2)) + 0.01;
        args = args.Replace("{smat}", Mat("Steel")).Replace("{tmat}", Mat("Tendon")).Replace("{rmat}", Mat("Rebar"))
            .Replace("{mj1}", mj1?.Name ?? "").Replace("{mj2}", mj2?.Name ?? "").Replace("{mtol}", N(mtol));
        args = args.Replace("{beam2}", beam2?.Name ?? "").Replace("{area2}", area2 is null ? "" : area2.Label + "@" + area2.Story)
            .Replace("{wallobj}", wallObj is null ? "" : wallObj.Label + "@" + wallObj.Story).Replace("{unused}", unused)
            .Replace("{pointname}", pa?.Point ?? m.Points.FirstOrDefault()?.Name ?? "")
            .Replace("{basejoint}", m.Stories.Count > 0 && m.PointAssigns.FirstOrDefault(p => p.Story == m.Stories[0].Name) is { } bj ? bj.Point + "@" + bj.Story : "")
            .Replace("{bx}", N(beam?.X1 ?? 0)).Replace("{by}", N(beam?.Y1 ?? 0)).Replace("{by2}", N((beam?.Y1 ?? 0) + 0.3));
        return args.Replace("{beam}", beam?.Name ?? "").Replace("{col}", col?.Name ?? "")
            .Replace("{area}", area is null ? "" : area.Label + "@" + area.Story).Replace("{point}", point).Replace("{free}", free)
            .Replace("{fsec2}", fsec).Replace("{asec2}", asec).Replace("{bsec}", beam?.Section ?? fsec).Replace("{csec}", col?.Section ?? fsec)
            .Replace("{ssec}", slab).Replace("{wsec}", wall)
            .Replace("{pattern}", m.LoadPatterns.FirstOrDefault(p => !p.Name.StartsWith('~'))?.Name ?? m.LoadPatterns.FirstOrDefault()?.Name ?? "").Replace("{case}", m.LoadCases.FirstOrDefault(c => !c.Name.StartsWith('~'))?.Name ?? m.LoadPatterns.FirstOrDefault()?.Name ?? "")
            .Replace("{mat}", m.Materials.FirstOrDefault()?.Name ?? "").Replace("{cmat}", m.Materials.FirstOrDefault(x => x.Get("TYPE")?.Contains("Concrete", StringComparison.OrdinalIgnoreCase) == true)?.Name ?? m.Materials.FirstOrDefault()?.Name ?? "").Replace("{story}", story)
            .Replace("{x0}", N(x0)).Replace("{x1}", N(x1)).Replace("{y0}", N(y0)).Replace("{y1}", N(y1)).Replace("{xm}", N((x0 + x1) / 2 + 0.37)).Replace("{ym}", N((y0 + y1) / 2 + 0.41))
            .Replace("{z0}", N(m.Elevation(0))).Replace("{z1}", N(m.Elevation(Math.Min(1, m.Stories.Count - 1))));
    }

    public static List<Finding> Scripted(string program, string sample, StructuralModel start, List<string> notes)
    {
        var findings = new List<Finding>();
        var baseView = View(start);
        var baseFile = View(Reread(start));
        var json = ModelFile.ToJson(start);
        foreach (var (name, template) in Edits)
        {
            // "a>b" runs tool a first with the args before " >> " (what b needs, made by its own tool), then b.
            var link = new OfflineEtabs(ModelFile.FromJson(json));
            var args = Fill(template, link.Model);
            try
            {
                foreach (var (part, call) in name.Split('>').Zip(args.Split(" >> ")))
                {
                    using var doc = JsonDocument.Parse(call);
                    HandModel.Tools[part].Invoke(doc.RootElement, link);
                }
            }
            catch (Exception ex) { notes.Add($"{program} {sample}: {name} {args} refused: {ex.Message.Split('\n')[0]}"); continue; }
            if (ModelFile.ToJson(link.Model) == json) { notes.Add($"{program} {sample}: {name} {args} changed nothing"); continue; }
            if (Environment.GetEnvironmentVariable("CPM_EDIT_DUMP") is { Length: > 0 } dump)
            {
                Directory.CreateDirectory(dump);
                var stem = Path.Combine(dump, $"{Path.GetFileNameWithoutExtension(sample)} {Array.IndexOf(Edits, (name, template)):00} {name}");
                File.WriteAllText(stem + " before.txt", Text(start)); File.WriteAllText(stem + " after.txt", Text(link.Model));
            }
            HashSet<string> edited, file;
            try { edited = Numbered(link.Model, View(link.Model)); var back = Reread(link.Model); file = OnTopStory(link.Model, back, View(back)); }
            catch (Exception ex) { findings.Add(new Finding(program, sample, name, args, [$"the file could not be written or read back: {ex.GetType().Name}: {ex.Message}"])); continue; }
            var lost = edited.Except(baseView).Where(l => !file.Contains(l)).Select(l => "not carried: " + l);
            var gone = baseView.Except(edited).Where(l => file.Contains(l)).Select(l => "still there: " + l);
            // The program's table rows a SAP2000 or SAFE file is read back with (its own tables, kept as they are) say the
            // same as the model's own values: only rows the edit made and the file lacks count.
            var extra = file.Except(edited).Where(l => !baseFile.Contains(l) || baseView.Contains(l)).Where(l => !edited.Contains(l))
                .Where(l => !l.StartsWith("table ", StringComparison.Ordinal) && !l.StartsWith("assigntable ", StringComparison.Ordinal)).Select(l => "file has instead: " + l);
            var all = lost.Concat(gone).Concat(extra).ToList();
            if (all.Count == 0 && edited.SetEquals(baseView)) notes.Add($"{program} {sample}: {name} {args} not seen by the view");
            if (all.Count > 0) findings.Add(new Finding(program, sample, name, args, all));
        }
        return findings;
    }

    /// <summary>
    /// What the program's text file is known not to carry, and why it is all right or where else it goes in. Measured
    /// 2026-12-03 and 2026-12-04 on the five samples; anything else that goes missing fails the test. "GAP:" marks one
    /// still to close (Ahmed 2026-12-04: no modelling gap in the three programs).
    /// </summary>
    static readonly Dictionary<string, string> Known = new()
    {
        ["etabs set_load_cases_to_run"] = "the .e2k has no run flags; the Engine run and ModelerTables.Apply set them through set_run_cases",
        ["etabs define_constraint"] = "SAP2000's own (Define > Joint Constraints, Moving Loads): ETABS has none of them; they stay in the .cpme and go to SAP2000",
        ["etabs define_constraint>assign_joint_constraint"] = "SAP2000's own (Define > Joint Constraints, Moving Loads): ETABS has none of them; they stay in the .cpme and go to SAP2000",
        ["etabs define_lane"] = "SAP2000's own (Define > Joint Constraints, Moving Loads): ETABS has none of them; they stay in the .cpme and go to SAP2000",
        ["etabs define_vehicle"] = "SAP2000's own (Define > Joint Constraints, Moving Loads): ETABS has none of them; they stay in the .cpme and go to SAP2000",
        ["etabs define_vehicle>define_vehicle_class"] = "SAP2000's own (Define > Joint Constraints, Moving Loads): ETABS has none of them; they stay in the .cpme and go to SAP2000",
        ["etabs define_function"] = "how a function was entered (points or a file) is the Engine's own note; the function's values go across",
        ["etabs define_rebar_size>draw_slab_rebar"] = "slab rebar goes in through ETABS's tables once the file is open (ModelerTables.Apply, SlabTables.PutRebar)",
        ["etabs set_lateral_load"] = "the code's story forces go across as joint loads (the Engine works them out); the code's own form stays in the .cpme",
        ["sap2000 add_walls"] = "the test puts a slab section on a wall, so the file reads it back as a wall section",
        ["sap2000 add_concrete"] = "the file writes the material's full rows (unit mass, stress-strain curve), more than the edit gave",
        ["sap2000 define_material"] = "the file writes the material's full rows (unit mass, stress-strain curve), more than the edit gave",
        ["sap2000 define_material_data"] = "the file writes the material's full rows (unit mass, stress-strain curve), more than the edit gave",
        ["sap2000 define_spring"] = "a named point spring no joint uses has no SAP2000 table of its own",
        ["sap2000 define_diaphragm"] = "SAP2000's diaphragm is a constraint on joints: one nothing uses is not written",
        ["sap2000 define_diaphragm>assign_diaphragm_data"] = "SAP2000's diaphragm is a constraint on joints: a floor's diaphragm goes to the floor's joints",
        ["sap2000 define_function"] = "how a function was entered (points or a file) is the Engine's own note; the function's values go across",
        ["sap2000 define_pier_spandrel"] = "pier and spandrel labels are ETABS's own; SAP2000 has none",
        ["sap2000 sap_foundation_properties"] = "SAP2000 26.3 writes its foundation property tables header-only in its own .$2k (part 1 capture, Ahmed's PC 2026-12-04), so the Engine keeps them in its model file; the footings drawn from them go across whole",
        ["sap2000 define_rebar_size"] = "ETABS's and SAFE's bar size list; SAP2000 keeps no list of its own",
        ["sap2000 define_rebar_size>draw_slab_rebar"] = "ETABS's and SAFE's own slab objects (slab rebar, strips, punching overwrites, slab line releases, openings): SAP2000 has none",
        ["sap2000 define_strip"] = "ETABS's and SAFE's own slab objects (slab rebar, strips, punching overwrites, slab line releases, openings): SAP2000 has none",
        ["sap2000 set_punching_overwrite"] = "ETABS's and SAFE's own slab objects (slab rebar, strips, punching overwrites, slab line releases, openings): SAP2000 has none",
        ["sap2000 set_slab_line_release"] = "ETABS's and SAFE's own slab objects (slab rebar, strips, punching overwrites, slab line releases, openings): SAP2000 has none",
        ["sap2000 draw_opening"] = "ETABS's and SAFE's own slab objects (slab rebar, strips, punching overwrites, slab line releases, openings): SAP2000 has none",
        ["sap2000 define_shell_section"] = "SAP2000's shell sections have no wall or slab kind; the section goes across as a shell of its thickness",
        ["sap2000 define_shell_type"] = "SAP2000's shell sections have no wall or slab kind; the section goes across as a shell of its thickness",
        ["sap2000 define_table_rows>assign_shell_load_set"] = "shell uniform load sets are ETABS's own; SAP2000 has none",
        ["sap2000 define_stories"] = "an object whose joints move or turn gets a new name in the file (e.g. C1_Story1~1); its geometry goes across; the test's story list also takes the upper stories away",
        ["sap2000 merge_joints"] = "an object whose joints move or turn gets a new name in the file (e.g. C1_Story1~1); its geometry goes across",
        ["sap2000 reverse_frames"] = "an object whose joints move or turn gets a new name in the file (e.g. C1_Story1~1); its geometry goes across",
        ["sap2000 relabel_objects"] = "an object whose joints move or turn gets a new name in the file (e.g. C1_Story1~1); its geometry goes across",
        ["sap2000 set_lateral_load"] = "the code's story forces go across as joint loads (the Engine works them out); the code's own form stays in the .cpme",
        ["safe add_beams"] = "SAFE supports the far end of a column or wall; its points are named afresh",
        ["safe add_columns"] = "SAFE supports the far end of a column or wall; its points are named afresh",
        ["safe add_walls"] = "SAFE supports the far end of a column or wall; its points are named afresh, and the test puts a slab section on a wall",
        ["safe add_joints"] = "the loose point goes across, under a new name",
        ["safe add_slabs"] = "diaphragms are not a SAFE thing; supports are named afresh",
        ["safe add_areas_by_points"] = "diaphragms are not a SAFE thing; supports are named afresh",
        ["safe delete_objects"] = "supports are named afresh",
        ["safe add_frames_by_points"] = "SAFE has no braces",
        ["safe add_braces"] = "SAFE has no braces",
        ["safe add_stories"] = "a SAFE model is one story of slabs; the Engine's other stories have nothing of SAFE's",
        ["safe define_stories"] = "a SAFE model is one story of slabs; the Engine's other stories have nothing of SAFE's",
        ["safe assign_object_loads"] = "GAP: SAFE's .f2k writer has no shell or frame temperature load yet (no SAFE export with one to copy its Temperature Type values from); a Z load goes in as the same gravity load with its sign turned",
        ["safe define_frame_section"] = "the section kind (beam or column) is read back from how it is used",
        ["safe define_frame_section>define_frame_rebar"] = "the section kind (beam or column) is read back from how it is used",
        ["safe add_section"] = "the section kind (beam or column) is read back from how it is used",
        ["safe define_material"] = "the .f2k writes the material's full rows, more than the edit gave",
        ["safe add_concrete"] = "the .f2k writes the material's full rows, more than the edit gave",
        ["safe define_material_data"] = "the .f2k writes the material's full rows, more than the edit gave",
        ["safe define_spring"] = "a named point spring nothing uses is not written",
        ["safe set_load_cases_to_run"] = "the .f2k has no run flags; the Engine run sets them through set_run_cases",
        ["safe define_constraint"] = "SAP2000's own (Define > Joint Constraints, Moving Loads): SAFE has none of them; they stay in the .cpme and go to SAP2000",
        ["safe define_constraint>assign_joint_constraint"] = "SAP2000's own (Define > Joint Constraints, Moving Loads): SAFE has none of them; they stay in the .cpme and go to SAP2000",
        ["safe define_vehicle"] = "SAP2000's own (Define > Joint Constraints, Moving Loads): SAFE has none of them; they stay in the .cpme and go to SAP2000",
        ["safe define_vehicle>define_vehicle_class"] = "SAP2000's own (Define > Joint Constraints, Moving Loads): SAFE has none of them; they stay in the .cpme and go to SAP2000",
        ["safe define_diaphragm"] = "SAFE has no diaphragms",
        ["safe define_diaphragm>assign_diaphragm_data"] = "SAFE has no diaphragms",
        ["safe define_function"] = "SAFE has no time history or spectrum functions",
        ["safe set_reference_geometry"] = "reference points and planes are in SAFE's own .FDB; no SAFE text file with one shows its table yet",
        ["safe define_link"] = "SAFE has no link properties",
        ["safe define_pier_spandrel"] = "pier and spandrel labels are ETABS's own; SAFE has none",
        ["safe define_shell_type"] = "SAFE reads a wall section back as a slab of its thickness",
        ["safe divide_frames"] = "a new point takes SAFE's next free point name, so other joints' labels can differ when the file is read back; their places and supports are the same",
        ["safe join_frames"] = "a new point takes SAFE's next free point name, so other joints' labels can differ when the file is read back; their places and supports are the same",
        ["safe replicate_objects"] = "a new point takes SAFE's next free point name, so other joints' labels can differ when the file is read back; their places and supports are the same",
        ["safe reshape_object"] = "a new point takes SAFE's next free point name, so other joints' labels can differ when the file is read back; their places and supports are the same",
        ["safe reverse_frames"] = "a new point takes SAFE's next free point name, so other joints' labels can differ when the file is read back; their places and supports are the same",
        ["safe define_lane"] = "SAP2000's own (Define > Joint Constraints, Moving Loads): SAFE has none of them; they stay in the .cpme and go to SAP2000",
        ["safe move_objects"] = "a new point takes SAFE's next free point name, so other joints' labels can differ when the file is read back; their places and supports are the same",
        ["safe merge_joints"] = "an object whose joints move or turn gets a new name in the file (e.g. C1_Story1~1); its geometry goes across",
        ["safe replace_floors"] = "an object whose joints move or turn gets a new name in the file (e.g. C1_Story1~1); its geometry goes across",
        ["safe reverse_objects"] = "an object whose joints move or turn gets a new name in the file (e.g. C1_Story1~1); its geometry goes across",
        ["safe set_lateral_load"] = "the code's story forces go across as joint loads (the Engine works them out); the code's own form stays in the .cpme",
        ["etabs define_work_plane"] = "a work plane goes into the .EDB (EdbWorkPlanes); the .e2k has no word for one",
        ["sap2000 define_work_plane"] = "a work plane is the Engine's own drawing aid (no program file has one); it stays in the .cpme",
        ["safe new_model"] = "a new model made for SAFE: a frame section's kind (beam or column) is read back from how it is used, the Engine's choice of SAFE story is its own, and the SAP2000 tables the file is read through (and their materials) show in the read-back view",
        ["sap2000 new_model"] = "a new model made for SAP2000: SAP2000 has no drop panels or decks and takes a concrete tee as a General section (SAP2000 refused Shape=\"Concrete Tee\", 0.4.54 field run)",
        ["safe define_work_plane"] = "a work plane is the Engine's own drawing aid (no program file has one); it stays in the .cpme",
        ["sap2000 assign_pier_spandrel_data"] = "pier and spandrel labels are ETABS's own; SAP2000 has none",
        ["sap2000 define_pier_spandrel>assign_pier_spandrel_data"] = "pier and spandrel labels are ETABS's own; SAP2000 has none",
        ["safe assign_pier_spandrel_data"] = "pier and spandrel labels are ETABS's own; SAFE has none",
        ["safe define_pier_spandrel>assign_pier_spandrel_data"] = "pier and spandrel labels are ETABS's own; SAFE has none",
        ["etabs frame_section_to_sd"] = "a copy of a steel angle, I or pipe goes as ETABS's own SDSECTION lines (FSec<n>, V03b of the big test 2026-12-06); any other keeps the section's own shape line and goes into ETABS through its tables (ModelerTables.Apply)",
        ["sap2000 frame_section_to_sd"] = "GAP: the .s2k has no Section Designer shapes yet; the section goes across with the shape it had",
        ["safe frame_section_to_sd"] = "GAP: the .f2k has no Section Designer shapes yet; the section goes across with the shape it had",
    };

    /// <summary>
    /// Losses excused only for the part of an edit the program has no place for, so the rest of the same tool's edits are
    /// still checked (random edits on PR 431, 2026-12-04): the tool, a text the edit's input holds ("" for any), and a text
    /// each lost line holds.
    /// </summary>
    static readonly (string Key, string Args, string Lost, string Why)[] KnownLoss =
    [
        // Found by the random edits on PR 467 (2026-12-04), and the same on main: a column's far end set free in SAFE is
        // written fixed again, as F2kWriter gives a far end with no restraint ("as SAFE makes it"). What SAFE writes for a
        // free far end is not captured yet, so it is not written from memory.
        ("safe set_supports", "\"type\":\"free\"", "pointassign", "GAP: SAFE's own file for a column whose far end is free is still to be captured"),
        // SAFE's text file is one story: a grid system's own story range, general lines and reference points have no table seen in one.
        // Found by the random edits once the slab layout tool moved the random picks (PR 1344, 2026-12-31).
        ("safe define_combination", "\"notes\"", ".notes=", "SAFE's combination table has no field for notes in any file seen (tables-safe.txt); the save says so"),
        // ETABS 23.2's own T2.e2k and U8.e2k (a tower saved with a colour and a note, 2026-12-31) have TOWER "T2" and nothing more.
        ("etabs edit_towers", "", "].color=", "ETABS's text file has no place for a tower's colour; the .EDB keeps it"),
        ("etabs edit_towers", "", "].notes=", "ETABS's text file has no place for a tower's notes; the .EDB keeps them"),
        ("safe define_grid_system", "", "_story=", "a SAFE text file has one story, so no story range"),
        ("safe define_grid_system", "", ".general_grids", "GAP: no SAFE text file with a general grid line shows its table yet"),
        ("safe define_grid_system", "", ".reference_p", "GAP: no SAFE text file with a reference point or plane shows its table yet"),
        // Found by the random edits once the slab tools were hidden on SAP2000 (PR 763, 2026-12-14), which moved the random
        // picks: the model's only bar material deleted comes back from the .s2k as the Engine's own default bar, which the
        // concrete sections' and preferences' rows still name (S2kReader keeps a material that is named). A gap of the
        // .s2k reader, open in Ehab's PR 760; not changed here.
        ("sap2000 delete_definition", "\"name\":\"DefaultRebar_500\"", "DefaultRebar_500", "GAP: the .s2k reader brings the default bar material back while the sections name it"),
    ];

    static bool Excused(Finding f) => f.Lost.All(l => KnownLoss.Any(k => k.Key == f.Program + " " + f.Tool && f.Args.Contains(k.Args) && l.Contains(k.Lost)));

    /// <summary>
    /// SAFE's two samples have no beams, so every beam edit was refused on them and never checked for SAFE (the audit of
    /// 2026-12-04). Two beams in a row are drawn along the slab's edge, and the model goes through SAFE's file once, so it
    /// starts as a SAFE file with beams.
    /// </summary>
    private static StructuralModel WithBeams(StructuralModel m)
    {
        if (m.Lines.Count > 0) return m;
        var link = new OfflineEtabs(ModelFile.FromJson(ModelFile.ToJson(m)));
        var section = m.FrameSections.FirstOrDefault(s => s.Name.Length > 0)?.Name ?? "";
        using var doc = JsonDocument.Parse(Fill("""{"lines":[[{x0},{y0},{xm},{y0}],[{xm},{y0},{x1},{y0}]],"stories":["{story}"],"section":"SECTION"}""", link.Model).Replace("SECTION", section));
        HandModel.Tools["add_beams"].Invoke(doc.RootElement, link);
        var r = F2kReader.Read(F2kWriter.Write(link.Model).Text, m.Title);
        r.Model.Target = "safe";
        return r.Model;
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        // Found by the random edits on PR 1426 (2027-01-02): every floor of the top story came back without its diaphragm.
        yield return ("sap2000: a floor moved above the highest story keeps that story's diaphragm in the .s2k", () =>
        {
            var m = OfflineEtabs.Load(Path.Combine(AppContext.BaseDirectory, "samples", "sap2000-test-frame.s2k"));
            m.Target = "sap2000";
            var link = new OfflineEtabs(m);
            using var move = JsonDocument.Parse("""{"objects":["F2@Story2"],"dz":12345.678}""");
            HandModel.Tools["move_objects"].Invoke(move.RootElement, link);
            static int Floors(StructuralModel x)
            {
                using var none = JsonDocument.Parse("{}");
                using var all = JsonDocument.Parse(HandModel.Tools["structure_definitions"].Invoke(none.RootElement, new OfflineEtabs(x)).ToString()!);
                return all.RootElement.GetProperty("diaphragms")[0].GetProperty("floors").GetInt32();
            }
            var (here, back) = (Floors(link.Model), Floors(S2kReader.Read(S2kWriter.Write(link.Model).Text, "moved").Model));
            if (here != 6 || back != here) throw new Exception($"{here} floors in D1, {back} read back");
        });
        yield return ("edit carry: every Engine edit reaches ETABS, SAP2000 and SAFE through their text files, but for the known gaps", () =>
        {
            if (Environment.GetEnvironmentVariable("CPM_SCHEMAS") is { Length: > 0 } sf) { File.WriteAllLines(sf, HandModel.Tools.Values.Where(t => t.Ask != Ask.Never).OrderBy(t => t.Name).Select(t => t.Name + " " + System.Text.RegularExpressions.Regex.Replace(t.Schema, "\\s+", " "))); return; }
            var outFile = Environment.GetEnvironmentVariable("CPM_EDIT_CARRY");
            var dir = Path.Combine(AppContext.BaseDirectory, "samples");
            var samples = new (string Program, string File)[]
            {
                ("etabs", "etabs23-forms-scratch.e2k"), ("etabs", "etabs-RC-PN-v20.e2k"), ("sap2000", "sap2000-test-frame.s2k"), ("safe", "safe-RC-PN-v23.f2k"), ("safe", "safe-PT-SL-v23.f2k"),
            };
            var all = new List<Finding>();
            var notes = new List<string>();
            foreach (var (program, file) in samples)
            {
                var m = OfflineEtabs.Load(Path.Combine(dir, file));
                m.Target = program;
                if (program == "safe") m = WithBeams(m);
                // CPM_EDIT_RANDOM=1 gives each sample 6 minutes of random edits; a number above 1 is the minutes each sample gets
                // (CI gives 2, Ahmed 2026-12-04: the tests cover every gap).
                if (Environment.GetEnvironmentVariable("CPM_EDIT_RANDOM") is { Length: > 0 } random)
                    all.AddRange(Measure(program, file, m, 60, 20261203, TimeSpan.FromMinutes(int.TryParse(random, out var minutes) && minutes > 1 ? minutes : 6), notes.Add));
                all.AddRange(Scripted(program, file, m, notes));
            }
            if (outFile is { Length: > 0 })
            {
                using var w = new StreamWriter(outFile);
                foreach (var n in notes) w.WriteLine(n);
                foreach (var g in all.GroupBy(f => (f.Program, f.Tool)).OrderBy(g => g.Key.Program).ThenBy(g => g.Key.Tool))
                {
                    w.WriteLine($"== {g.Key.Program} {g.Key.Tool}: {g.Count()} edits not carried whole");
                    foreach (var f in g.Take(3)) { w.WriteLine($"   {f.Sample} {f.Args}"); foreach (var l in f.Lost.Take(10)) w.WriteLine("      " + l); }
                }
                Console.WriteLine($"      {all.Count} findings in {all.Select(f => (f.Program, f.Tool)).Distinct().Count()} program/tool pairs; written to {outFile}");
            }
            // Every edit not on the known list must reach the program whole: a new loss fails here.
            var fresh = all.Where(f => !Known.ContainsKey(f.Program + " " + f.Tool) && !Excused(f)).ToList();
            if (fresh.Count > 0)
                throw new Exception("edits the program file does not carry: " + string.Join("; ", fresh.Take(4).Select(f => $"{f.Program} {f.Tool} {f.Args} on {f.Sample}: {string.Join(", ", f.Lost.Take(3))}")));
        });
    }
}
