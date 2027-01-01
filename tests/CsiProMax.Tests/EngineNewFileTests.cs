using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>A model started new in the Engine saves as its program's own file (.EDB, .SDB, .FDB), and Save As writes
/// one from an opened file (Ahmed 2026-12-07: "when I am creating a model it does not save as edb sdb or fdb").</summary>
static class EngineNewFileTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static string Temp() { var d = Path.Combine(Path.GetTempPath(), "cpm-newfile-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(d); return d; }

    // A small building on the Engine's new model: two stories, grids, columns, beams and a slab on each story.
    static void Build(StructuralModel m)
    {
        m.AddStory("Story1", 3); m.AddStory("Story2", 3);
        m.AddGrid("A", "X", 0); m.AddGrid("B", "X", 6); m.AddGrid("1", "Y", 0); m.AddGrid("2", "Y", 6);
        var col = m.FrameSections.First(s => s.Name.Contains("Col", StringComparison.Ordinal)).Name;
        var beam = m.FrameSections.First(s => s.Name.Contains("Bm", StringComparison.Ordinal)).Name;
        var slab = m.ShellSections.First().Name;
        foreach (var story in new[] { "Story1", "Story2" })
        {
            foreach (var (x, y) in new[] { (0.0, 0.0), (6.0, 0.0), (6.0, 6.0), (0.0, 6.0) }) m.AddColumn(x, y, story, col);
            m.AddBeam(0, 0, 6, 0, story, beam); m.AddBeam(6, 0, 6, 6, story, beam); m.AddBeam(6, 6, 0, 6, story, beam); m.AddBeam(0, 6, 0, 0, story, beam);
            m.AddSlab([(0, 0), (6, 0), (6, 6), (0, 6)], story, slab);
        }
    }


    // The programs' own generic saves a new model starts from, from the test data (none is shipped: Ehab 2026-12-07):
    // ETABS 23.2's and SAP2000 26.3's 00-base of the small sample, SAFE 20.1's field test slab ("00 as it is").
    static string? Blanks()
    {
        var dir = Temp();
        var any = false;
        void Put(string? from, string target) { if (from is not null && File.Exists(from)) { File.Copy(from, Path.Combine(dir, BlankFiles.FileName(target))); any = true; } }
        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is { Length: > 0 } e) Put(Path.Combine(e, "edits", "00-base.EDB"), "etabs");
        if (Environment.GetEnvironmentVariable("CPM_SAP_EDITS") is { Length: > 0 } s) Put(Path.Combine(s, "00-base.sdb"), "sap2000");
        foreach (var f in (Environment.GetEnvironmentVariable("CPM_SAFE20_EDITS") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
            if (Directory.Exists(Path.Combine(f, "00 as it is"))) { Put(Directory.GetFiles(Path.Combine(f, "00 as it is"), "*.FDB").FirstOrDefault(), "safe"); break; }
        if (!any) Directory.Delete(dir, true);
        return any ? dir : null;
    }

    // The model as JSON, without what is the file's and not the model's (its path, the version of the program that saved
    // it, empty tables) and with each object's extra words as pairs in one order (the file gives RELEASE on the same line
    // as the rest of a frame's assignment, the Engine on its own).
    static string Same(StructuralModel m)
    {
        var node = JsonNode.Parse(ModelFile.ToJson(m))!;
        void Walk(JsonNode? n)
        {
            if (n is JsonObject o)
            {
                foreach (var k in new[] { "openedFrom", "title", "programVersion" }) o.Remove(k);
                foreach (var (k, v) in o.ToList()) if (v is JsonObject { Count: 0 } or null) o.Remove(k);
                if (o["extra"] is JsonArray lines && lines.All(l => l is JsonArray))
                {
                    var words = lines.SelectMany(l => ((JsonArray)l!).Select(w => w!.ToString())).ToList();
                    var pairs = Enumerable.Range(0, words.Count / 2).Select(i => words[2 * i] + " " + words[2 * i + 1]).Concat(words.Count % 2 == 1 ? [words[^1]] : []).Order(StringComparer.Ordinal);
                    o["extra"] = new JsonArray(pairs.Select(x => (JsonNode)JsonValue.Create(x)!).ToArray());
                }
                foreach (var (_, v) in o.ToList()) Walk(v);
            }
            else if (n is JsonArray a) foreach (var v in a) Walk(v);
        }
        Walk(node);
        return node.ToJsonString();
    }

    /// <summary>Where two models' JSON first differs, the file's words and then the Engine's.</summary>
    static string FirstDifference(string file, string engine)
    {
        var at = file.Zip(engine).TakeWhile(x => x.First == x.Second).Count();
        string Around(string s) => s[Math.Max(0, at - 200)..Math.Min(s.Length, at + 200)];
        return $"file: {Around(file)}\nEngine: {Around(engine)}";
    }

    static FieldContextHolder Context(OfflineEtabs engine, string target, string folder)
    {
        var program = target switch { "sap2000" => CsiProgram.Sap2000, "safe" => CsiProgram.Safe, _ => CsiProgram.Etabs };
        var ctx = new CsiProMax.Assistant.FieldContext(program, folder, engine);
        foreach (var tools in new[] { EtabsTools.All, ModelerTools.All, ProgramTools.Modeler, HandTools.All, EditTools.All, CaseTools.All, StructureTools.All, PropertyTools.All, ExtraTools.All })
            ctx.Offer(tools);
        return new FieldContextHolder(ctx);
    }

    sealed record FieldContextHolder(CsiProMax.Assistant.FieldContext Ctx)
    {
        public void Run(IEnumerable<string> steps) { foreach (var s in steps) { var bar = s.IndexOf('|'); Ctx.Call(s[..bar], s[(bar + 1)..]); } }
    }

    // Every modelling command on a model started new: stories and grids, a material, frame, slab and wall sections,
    // columns, beams, a brace, a wall, a slab, patterns, loads on frames and floors, a case, combinations, supports,
    // releases; then a group in a second save. ETABS in its file's units (N, mm), SAP2000 in its own (kN, m).
    static readonly Dictionary<string, (string[] First, string[] Second)> Steps = new()
    {
        ["etabs"] = ([
            """add_stories|{"stories":[{"name":"L1","height":3500},{"name":"L2","height":3200},{"name":"L3","height":3200}]}""",
            """add_grids|{"grids":[{"label":"A","direction":"X","coordinate":0},{"label":"B","direction":"X","coordinate":8000},{"label":"1","direction":"Y","coordinate":0},{"label":"2","direction":"Y","coordinate":7000}]}""",
            """add_concrete|{"name":"C35","fc":35,"elastic_modulus":30000}""",
            """add_section|{"name":"C500","kind":"column","depth":500,"width":500,"material":"C35"}""",
            """add_section|{"name":"B300x600","kind":"beam","depth":600,"width":300,"material":"C35"}""",
            """add_section|{"name":"S180","kind":"slab","thickness":180,"material":"C35"}""",
            """add_section|{"name":"W250","kind":"wall","thickness":250,"material":"C35"}""",
            """add_columns|{"points":[[0,0],[8000,0],[8000,7000],[0,7000]],"section":"C500"}""",
            """add_beams|{"lines":[[0,0,8000,0],[8000,0,8000,7000],[8000,7000,0,7000],[0,7000,0,0]],"section":"B300x600"}""",
            """add_braces|{"braces":[[0,0,8000,0]],"stories":["L1"],"section":"B300x600"}""",
            """add_walls|{"lines":[[0,3000,0,5000]],"stories":["L1"],"section":"W250"}""",
            """add_slabs|{"outlines":[[[0,0],[8000,0],[8000,7000],[0,7000]]],"stories":["L2"],"section":"S180"}""",
            """add_load_pattern|{"name":"SDL","type":"Super Dead"}""",
            """add_load_pattern|{"name":"LL","type":"Live"}""",
            """set_loads|{"areas":["F1@L2"],"pattern":"SDL","value":0.0015}""",
            """set_loads|{"frames":["B1@L1"],"pattern":"SDL","value":4}""",
            """define_load_case|{"name":"SDLC","type":"Linear Static","loads":[{"pattern":"SDL","factor":1}]}""",
            """add_combination|{"name":"U1","cases":[{"case":"Dead","factor":1.4},{"case":"SDL","factor":1.4}]}""",
            """add_combination|{"name":"U2","cases":[{"case":"Dead","factor":1.2},{"case":"LL","factor":1.6}]}""",
            """set_supports|{"type":"fixed","at_base":true}""",
            """assign_frame_data|{"objects":["B2@L1"],"release_i":["M3"]}""",
        ], [
            """define_group|{"name":"G1"}""",
            """assign_group_data|{"group":"G1","objects":["C1@L1","B1@L1"]}""",
        ]),
        // SAP2000's 00-base has its levels from its joints (no grid lines): the new model keeps them.
        ["sap2000"] = ([
            """add_concrete|{"name":"C35","fc":35000,"elastic_modulus":30000000}""",
            """add_section|{"name":"C500","kind":"column","depth":0.5,"width":0.5,"material":"C35"}""",
            """add_section|{"name":"B300x600","kind":"beam","depth":0.6,"width":0.3,"material":"C35"}""",
            """add_section|{"name":"S180","kind":"slab","thickness":0.18,"material":"C35"}""",
            """add_section|{"name":"W250","kind":"wall","thickness":0.25,"material":"C35"}""",
            """add_columns|{"points":[[0,0],[8,0],[8,7],[0,7]],"section":"C500"}""",
            """add_beams|{"lines":[[0,0,8,0],[8,0,8,7],[8,7,0,7],[0,7,0,0]],"section":"B300x600"}""",
            """add_braces|{"braces":[[0,0,8,0]],"stories":["Story1"],"section":"B300x600"}""",
            """add_walls|{"lines":[[0,3,0,5]],"stories":["Story1"],"section":"W250"}""",
            """add_slabs|{"outlines":[[[0,0],[8,0],[8,7],[0,7]]],"stories":["Story2"],"section":"S180"}""",
            """add_load_pattern|{"name":"SDL","type":"Super Dead"}""",
            """add_load_pattern|{"name":"LL","type":"Live"}""",
            """set_loads|{"frames":["B1@Story1"],"pattern":"SDL","value":4}""",
            """define_load_case|{"name":"SDLC","type":"Linear Static","loads":[{"pattern":"SDL","factor":1}]}""",
            """set_supports|{"type":"fixed","at_base":true}""",
            """assign_frame_data|{"objects":["B2@Story1"],"release_i":["M3"],"release_j":["M3"]}""",
            """add_combination|{"name":"U1","cases":[{"case":"SDL","factor":1.4},{"case":"LL","factor":1.6}]}""",
        ], []),
    };

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("engine new file: Save As takes only the model's own program's file, and the page offers .EDB/.SDB/.FDB first in Open and Save As", () =>
        {
            var o = new OfflineEtabs(ModelEdit.New("Wrong"));
            var dir = Temp();
            try
            {
                try { o.SaveAsProgramFile(Path.Combine(dir, "x.SDB")); Check(false, "an ETABS model was saved as an .SDB"); }
                catch (EtabsException ex) { Check(ex.Message.Contains(".EDB", StringComparison.Ordinal), "the refusal does not name the .EDB: " + ex.Message); }
                Check(!File.Exists(Path.Combine(dir, "x.SDB")), "a refused save left a file");
                if (BlankFiles.For("etabs") is null)
                {
                    try { o.SaveAsProgramFile(Path.Combine(dir, "x.EDB")); Check(false, "a new model saved with no empty file to start from"); }
                    catch (EtabsException ex) { Check(ex.Message.Contains("no empty", StringComparison.Ordinal), ex.Message); }
                    Check(Directory.GetFiles(dir).Length == 0, "a refused save left " + string.Join(", ", Directory.GetFiles(dir)));
                }
            }
            finally { Directory.Delete(dir, true); }
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            Check(html.Contains("const progFile = {etabs: \"EDB\", sap2000: \"SDB\", safe: \"FDB\"};", StringComparison.Ordinal), "the page has no program model files");
            var hand = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Assistant", "Tools", "HandModel.cs"));
            Check(hand.Contains("o[\"file\"] = model.FilePath;", StringComparison.Ordinal), "the page is not told the .EDB it saves into, so Save asks Save As for a text file");
        });

        // A model made from scratch with every modelling command saves as the program's own file and reads back as the
        // Engine's model; Open lists and opens it; a second save goes into it (Ehab 2026-12-07).
        if (Blanks() is { } blanks)
        {
            foreach (var (target, (first, second)) in Steps)
            {
                if (!File.Exists(Path.Combine(blanks, BlankFiles.FileName(target)))) continue;
                yield return ($"engine new file: a {target} model made from scratch with every modelling command saves as {BlankFiles.Extension(target).ToUpperInvariant()} and reopens with 0 loss", () =>
                {
                    var (dir, folder) = (Temp(), BlankFiles.Folder);
                    BlankFiles.Folder = blanks;
                    try
                    {
                        var engine = new OfflineEtabs(BlankFiles.NewModel(target, "New building")!);
                        var run = Context(engine, target, dir);
                        run.Run(first);
                        var path = Path.Combine(dir, "New building" + BlankFiles.Extension(target).ToUpperInvariant());
                        engine.SaveAsProgramFile(path);
                        Check(Directory.GetFiles(dir).Count(f => ProgramFile.Takes(f)) == 1, "work files were left: " + string.Join(", ", Directory.GetFiles(dir)));
                        var back = ProgramModelOpen.Open(path).Model;
                        Check(Same(back) == Same(engine.ForSave), "the file read back is not the Engine's model: " + engine.LastSave + "\n" + FirstDifference(Same(back), Same(engine.ForSave)));
                        // File > Open lists the program's file and opens it as the same model.
                        var other = new OfflineEtabs();
                        Context(other, target, dir).Ctx.Call("open_model_file", "{\"path\":" + System.Text.Json.JsonSerializer.Serialize(path) + "}");
                        Check(Same(other.Model) == Same(back) && other.FilePath == Path.GetFullPath(path), "Open did not give the saved model");
                        if (second.Length > 0)
                        {
                            run.Run(second);
                            engine.Save();
                            Check(Same(ProgramModelOpen.Open(path).Model) == Same(engine.ForSave), "the second save did not read back as the model: " + engine.LastSave);
                        }
                    }
                    finally { BlankFiles.Folder = folder; Directory.Delete(dir, true); }
                });
            }
        }

        // ETABS's alone: what SAP2000 starts with has no ETABS sections (NewModelFileTests has every start of both).
        foreach (var target in new[] { "etabs" })
        {
            yield return ($"engine new file: a {target} model started new in the Engine saves as {BlankFiles.Extension(target).ToUpperInvariant()} from the program's own empty file, reads back the same, and Save writes into it", () =>
            {
                var dir = Temp();
                var folder = OfflineEtabs.DefaultFolder;
                try
                {
                    var m = ModelEdit.New("New building"); m.Target = target;
                    var o = new OfflineEtabs(m);
                    Build(o.Model);
                    var path = Path.Combine(dir, "New building" + BlankFiles.Extension(target).ToUpperInvariant());
                    Check(o.SaveAsProgramFile(path) == Path.GetFullPath(path) && File.Exists(path), "no file at " + path + ": " + o.LastSave);
                    Check(o.FilePath == Path.GetFullPath(path) && o.Path.Length == 0 && !o.Unsaved, "Save does not go into the new file next");
                    Check(Directory.GetFiles(dir).Length == 1, "work files were left: " + string.Join(", ", Directory.GetFiles(dir)));
                    var back = target == "sap2000" ? SdbSave.Open(path) : EdbSave.Open(path);
                    Check(back.Lines.Count == o.Model.Lines.Count && back.Areas.Count == o.Model.Areas.Count && back.Stories.Count == 3, $"read back {back.Lines.Count} lines, {back.Areas.Count} areas, {back.Stories.Count} stories");
                    // A change, then Save: into the same file, nothing else written.
                    o.Edit(x => x.AddBeam(0, 0, 6, 6, "Story2", x.FrameSections.First(s => s.Name.Contains("Bm", StringComparison.Ordinal)).Name));
                    o.Save();
                    Check(Directory.GetFiles(dir).Length == 1, "Save wrote other files: " + string.Join(", ", Directory.GetFiles(dir)));
                    var again = target == "sap2000" ? SdbSave.Open(path) : EdbSave.Open(path);
                    Check(again.Lines.Count == back.Lines.Count + 1, "the second save's beam is not in the file");
                    // Save of a model never saved goes to the program's file in the default folder.
                    OfflineEtabs.DefaultFolder = dir;
                    var n = ModelEdit.New("Second"); n.Target = target;
                    var o2 = new OfflineEtabs(n);
                    Build(o2.Model);
                    o2.Save();
                    Check(File.Exists(Path.Combine(dir, "Second" + BlankFiles.Extension(target).ToUpperInvariant())), "Save of a new model wrote " + string.Join(", ", Directory.GetFiles(dir)));
                }
                finally { OfflineEtabs.DefaultFolder = folder; Directory.Delete(dir, true); }
            });
        }

        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is { Length: > 0 } samples && File.Exists(Path.Combine(samples, "edits", "00-base.EDB")))
        yield return ("engine new file: Save As .EDB of a model opened from an .EDB writes a new file from it and leaves the opened file as it was", () =>
        {
            var dir = Temp();
            try
            {
                var source = Path.Combine(dir, "00-base.EDB");
                File.Copy(Path.Combine(samples, "edits", "00-base.EDB"), source);
                var bytes = File.ReadAllBytes(source);
                var o = new OfflineEtabs(ProgramModelOpen.Open(source).Model);
                o.Edit(x => x.AddColumn(15, 0, "Story1", "COL400"));
                var copy = Path.Combine(dir, "copy.EDB");
                o.SaveAsProgramFile(copy);
                Check(File.ReadAllBytes(source).SequenceEqual(bytes), "the opened file was changed");
                Check(EdbSave.Open(copy).Lines.Count == EdbSave.Open(source).Lines.Count + 1, "the column is not in the new file: " + o.LastSave);
                Check(o.FilePath == Path.GetFullPath(copy), "Save goes to " + o.FilePath);
            }
            finally { Directory.Delete(dir, true); }
        });
    }
}
