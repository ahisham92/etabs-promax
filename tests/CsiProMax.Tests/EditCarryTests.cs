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
            default: { var r = E2kReader.Read(E2kWriter.Write(m)); r.Target = m.Target; return r; }
        }
    }

    static readonly string[] Views = ["get_model_context", "model_definitions", "list_properties", "list_load_definitions", "list_load_patterns", "property_definitions", "structure_definitions", "analysis_definitions", "extra_definitions", "query_objects", "e2k_items"];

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
        // Every object with its section and place, every joint's restraint, every object load.
        static string R(double v) => Math.Round(v, 4).ToString(System.Globalization.CultureInfo.InvariantCulture);
        foreach (var f in link.Frames()) lines.Add($"frame {f.Name}@{f.Story} {f.Kind} {f.Section} {R(f.X1)},{R(f.Y1)},{R(f.Z1)} {R(f.X2)},{R(f.Y2)},{R(f.Z2)}");
        foreach (var a in link.Areas()) lines.Add($"area {a.Name} {a.Kind} {a.Section} " + string.Join(" ", a.Corners.Select(c => $"{R(c.X)},{R(c.Y)},{R(c.Z)}")));
        foreach (var p in link.Points()) { var r = link.Restraint(p.Name); if (r.Any(x => x)) lines.Add($"restraint {R(p.X)},{R(p.Y)},{R(p.Z)} " + string.Concat(r.Select(x => x ? '1' : '0'))); }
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
        foreach (var a in link.Model.PointAssigns) lines.Add($"pointassign {a.Point}@{a.Story} {a.Restraint} {a.Diaphragm} {Toks(a)}");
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
        var tools = HandModel.Tools.Values.Where(t => t.Ask != Ask.Never && ModelFuzz.Fuzzed(t)).OrderBy(t => t.Name, StringComparer.Ordinal).ToList();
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
                try { edited = View(link.Model); file = View(Reread(link.Model)); }
                catch (Exception ex) { findings.Add(new Finding(program, sample, tool.Name, args, [$"the file could not be written or read back: {ex.GetType().Name}: {ex.Message}"])); continue; }
                // What the edit changed in the view, that the file read back does not show (beyond what the unedited file already lost).
                var changed = edited.Except(baseView).ToList();
                var lost = changed.Where(l => !file.Contains(l) && baseFile.Contains(l) == baseView.Contains(l)).ToList();
                var gone = baseView.Except(edited).Where(l => file.Contains(l) && !baseFile.Except(baseView).Contains(l)).ToList();
                var all = lost.Select(l => "not carried: " + l).Concat(gone.Select(l => "still there: " + l)).ToList();
                if (all.Count > 0) findings.Add(new Finding(program, sample, tool.Name, args, all));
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
        ("replicate_objects", """{"objects":["{beam}"],"mode":"linear","dx":0.5,"number":1}"""),
        ("divide_frames", """{"objects":["{beam}"],"parts":2}"""),
        ("define_load_pattern", """{"name":"CPM-P","type":"Live","self_weight":0}"""),
        ("define_load_pattern", """{"name":"{pattern}","was":"{pattern}","type":"Super Dead","self_weight":0}"""),
        ("define_load_case", """{"name":"CPM-LC","type":"Linear Static","loads":[{"pattern":"{pattern}","factor":1.2}]}"""),
        ("define_combination", """{"name":"CPM-COMB","cases":[{"case":"{case}","factor":1.4}]}"""),
        ("define_combination", """{"name":"CPM-ENV","type":"Envelope","cases":[{"case":"{case}","factor":1}]}"""),
        ("define_material", """{"name":"CPM-C40","fc":40000,"elastic_modulus":30000000,"unit_weight":25}"""),
        ("define_frame_section", """{"name":"CPM-R400","kind":"beam","depth":0.6,"width":0.4,"material":"{cmat}"}"""),
        ("define_shell_section", """{"name":"CPM-S250","kind":"slab","thickness":0.25,"material":"{cmat}"}"""),
        ("define_mass_source", """{"elements":true,"added_mass":true,"loads":[{"pattern":"{pattern}","factor":0.25}]}"""),
        ("define_pdelta", """{"method":"non-iterative","loads":[{"pattern":"{pattern}","factor":1}]}"""),
        ("set_load_cases_to_run", """{"all":true,"not_run":["{case}"]}"""),
        ("define_spring", """{"kind":"point","name":"CPM-PS","values":{"UZ":5000}}"""),
        ("define_group", """{"name":"CPM-G"}"""),
        ("define_grids", """{"grids":[{"label":"CPM1","direction":"X","coordinate":{xm}}]}"""),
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
        return args.Replace("{beam}", beam?.Name ?? "").Replace("{col}", col?.Name ?? "")
            .Replace("{area}", area is null ? "" : area.Label + "@" + area.Story).Replace("{point}", point).Replace("{free}", free)
            .Replace("{fsec2}", fsec).Replace("{asec2}", asec).Replace("{bsec}", beam?.Section ?? fsec).Replace("{csec}", col?.Section ?? fsec)
            .Replace("{ssec}", slab).Replace("{wsec}", wall)
            .Replace("{pattern}", m.LoadPatterns.FirstOrDefault()?.Name ?? "").Replace("{case}", m.LoadCases.FirstOrDefault(c => !c.Name.StartsWith('~'))?.Name ?? m.LoadPatterns.FirstOrDefault()?.Name ?? "")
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
            var tool = HandModel.Tools[name];
            var link = new OfflineEtabs(ModelFile.FromJson(json));
            var args = Fill(template, link.Model);
            try { using var doc = JsonDocument.Parse(args); tool.Invoke(doc.RootElement, link); }
            catch (Exception ex) { notes.Add($"{program} {sample}: {name} {args} refused: {ex.Message.Split('\n')[0]}"); continue; }
            if (ModelFile.ToJson(link.Model) == json) { notes.Add($"{program} {sample}: {name} {args} changed nothing"); continue; }
            if (Environment.GetEnvironmentVariable("CPM_EDIT_DUMP") is { Length: > 0 } dump)
            {
                Directory.CreateDirectory(dump);
                var stem = Path.Combine(dump, $"{Path.GetFileNameWithoutExtension(sample)} {Array.IndexOf(Edits, (name, template)):00} {name}");
                File.WriteAllText(stem + " before.txt", Text(start)); File.WriteAllText(stem + " after.txt", Text(link.Model));
            }
            HashSet<string> edited, file;
            try { edited = View(link.Model); file = View(Reread(link.Model)); }
            catch (Exception ex) { findings.Add(new Finding(program, sample, name, args, [$"the file could not be written or read back: {ex.GetType().Name}: {ex.Message}"])); continue; }
            var lost = edited.Except(baseView).Where(l => !file.Contains(l)).Select(l => "not carried: " + l);
            var gone = baseView.Except(edited).Where(l => file.Contains(l)).Select(l => "still there: " + l);
            var extra = file.Except(edited).Where(l => !baseFile.Contains(l) || baseView.Contains(l)).Where(l => !edited.Contains(l)).Select(l => "file has instead: " + l);
            var all = lost.Concat(gone).Concat(extra).ToList();
            if (all.Count == 0 && edited.SetEquals(baseView)) notes.Add($"{program} {sample}: {name} {args} not seen by the view");
            if (all.Count > 0) findings.Add(new Finding(program, sample, name, args, all));
        }
        return findings;
    }

    /// <summary>
    /// What the program's text file is known not to carry, and why it is all right or where else it goes in. Measured
    /// 2026-12-03 on the five samples; anything else that goes missing fails the test.
    /// </summary>
    static readonly Dictionary<string, string> Known = new()
    {
        ["etabs set_load_cases_to_run"] = "the .e2k has no run flags; the Engine run and ModelerTables.Apply set them through set_run_cases",
        ["sap2000 add_walls"] = "the test puts a slab section on a wall, so the file reads it back as a wall section",
        ["sap2000 define_material"] = "the .s2k writes the material's full rows (unit mass, stress-strain curve), more than the edit gave",
        ["sap2000 define_spring"] = "a named point spring no joint uses has no SAP2000 table of its own",
        ["safe add_beams"] = "SAFE supports the far end of a column or wall; its points are named afresh",
        ["safe add_columns"] = "SAFE supports the far end of a column or wall; its points are named afresh",
        ["safe add_walls"] = "SAFE supports the far end of a column or wall, and the test puts a slab section on a wall",
        ["safe add_joints"] = "the loose point goes across, under a new name",
        ["safe add_slabs"] = "diaphragms are not a SAFE thing; supports are named afresh",
        ["safe delete_objects"] = "supports are named afresh",
        ["safe add_frames_by_points"] = "SAFE has no braces",
        ["safe assign_object_loads"] = "SAFE's .f2k writer has no shell temperature, frame point, trapezoid or temperature load, nor a load on a Base point; a Z load goes in as the same gravity load",
        ["safe assign_shell_data"] = "area stiffness modifiers are not yet written to the .f2k (SAFE table name to be checked on SAFE)",
        ["safe define_frame_section"] = "the section kind (beam or column) is read back from how it is used",
        ["safe define_mass_source"] = "the mass source's load patterns are not yet written to the .f2k",
        ["safe define_material"] = "the .f2k writes the material's full rows, more than the edit gave",
        ["safe define_spring"] = "a named point spring nothing uses is not written",
        ["safe set_load_cases_to_run"] = "the .f2k has no run flags; the Engine run sets them through set_run_cases",
    };

    public static IEnumerable<(string Name, Action Body)> All()
    {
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
                if (Environment.GetEnvironmentVariable("CPM_EDIT_RANDOM") is { Length: > 0 }) all.AddRange(Measure(program, file, m, 60, 20261203, TimeSpan.FromMinutes(6), notes.Add));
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
            var fresh = all.Where(f => !Known.ContainsKey(f.Program + " " + f.Tool)).ToList();
            if (fresh.Count > 0)
                throw new Exception("edits the program file does not carry: " + string.Join("; ", fresh.Take(4).Select(f => $"{f.Program} {f.Tool} {f.Args} on {f.Sample}: {string.Join(", ", f.Lost.Take(3))}")));
        });
    }
}
