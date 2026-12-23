using System.Text.Json.Nodes;
using CsiProMax.E2k;
using CsiProMax.ProgramFiles;

/// <summary>
/// Functions and load cases written into the .EDB (Ahmed 2026-12-05 12:06 UTC: "No buttons should be missing"): the
/// writer's edits against ETABS 23.2's own saves of the same change (CPM_EDB_SAMPLES = the samples folder), and the
/// Engine's define_function on Ahmed's run copy saved straight into it (CPM_BIG_TEST, as <see cref="EdbSaveTests"/>).
/// </summary>
static class EdbSaveAnalysisTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    /// <summary>The differences between two files that are not save noise: GUIDs aside, the window, detailing and save
    /// log sections, the save counter, the frame section colours ETABS turns on every save, and last digits.</summary>
    static List<ProgramFileDiff.Difference> Real(ProgramModel ours, ProgramModel theirs) =>
        ProgramFileDiff.Of(ours, theirs, new HashSet<int> { 9, 10, 11 })
            .Where(d => !(d.Section == 1 && d.Path.EndsWith("/ProjectInformation@6/14")) && !d.Path.EndsWith("/Color") && !LastDigits(d.Ours, d.Theirs))
            .ToList();

    /// <summary>Two numbers equal to 12 significant digits: ETABS works a section's J out again on each save (Ahmed
    /// 2026-12-04 18:08 Cairo: differences in the last digits are fine).</summary>
    static bool LastDigits(string a, string b) =>
        double.TryParse(a, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x)
        && double.TryParse(b, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var y)
        && Math.Abs(x - y) <= 1e-12 * Math.Max(Math.Abs(x), Math.Abs(y));

    /// <summary>Every field of a record, by its path, as text (the GUIDs are records' own).</summary>
    static List<(string Path, string Text)> Fields(Value v, string path = "")
    {
        var list = new List<(string, string)>();
        if (v.Items is null) { list.Add((path, v.Kind is RecordLayouts.Kind.Double or RecordLayouts.Kind.Text or RecordLayouts.Kind.Raw ? Convert.ToHexString(v.Bytes) : v.Number.ToString())); return list; }
        list.Add((path + "#", v.Items.Count.ToString()));
        for (var i = 0; i < v.Items.Count; i++) list.AddRange(Fields(v.Items[i], path + "/" + (v.Items[i].Name ?? i.ToString())));
        return list;
    }

    static string Say(List<ProgramFileDiff.Difference> d) => $"{d.Count} differences, first {string.Join("; ", d.Take(6).Select(x => $"{x.Section}{x.Path}: {x.Ours} | {x.Theirs}"))}";

    public static IEnumerable<(string, Action)> All()
    {
        var folder = Environment.GetEnvironmentVariable("CPM_BIG_TEST");
        if (string.IsNullOrEmpty(folder)) yield break;

        // The writer's edits against ETABS 23.2's own one-change saves on the run copy (request 10, 2026-12-05). Saves made
        // through ETABS's tables also re-make other things (wind exposures, meshes, story lists), so a function is compared
        // by the function list alone; a case made through the API (C01, C03, C05) by the whole loads section; one ETABS's
        // table put second in the list (C02, C04) by its own record.
        var saves = Path.Combine(folder, "etabs-saves", "run-copy");
        ProgramModel Base(string name) => ProgramModel.Open(Path.Combine(saves, name + ".EDB"));
        List<ProgramFileDiff.Difference> Loads(ProgramModel ours, string theirs, string path) =>
            Real(ProgramModel.Open(ProgramFile.Read(ours.Write())), Base(theirs)).Where(d => d.Section == 6 && d.Path.StartsWith(path, StringComparison.Ordinal)).ToList();
        foreach (var (file, from, edit, path) in new (string, string, Action<EdbEdits>, string)[]
        {
            ("C01-case-nls-pdelta", "R00-resave-unchanged", e => e.AddNonlinearStaticCase("CPM-NLS", [("Dead", 1.2), ("Live", 0.5)], pDelta: true), ""),
            ("C05-case-nls-nopdelta", "R00-resave-unchanged", e => e.AddNonlinearStaticCase("CPM-NLS2", [("Dead", 1)], pDelta: false), ""),
            ("C03-case-rs", "F01-func-rs-user", e => e.AddSpectrumCase("CPM-RSX", [("U1", "CPM-URS", 9.80665)], 0.05, 0.05), ""),
            // Request 12: a Prestress-Final pattern, a hyperstatic case of its case, and Convert Combos to Nonlinear Cases.
            ("H00-pattern-ptf", "R00-resave-unchanged", e => e.AddPrestressFinalPattern("CPM-PTF", 0), ""),
            ("H01-case-hyperstatic", "H00-pattern-ptf", e => e.AddHyperstaticCase("CPM-PTF-HP", "CPM-PTF"), ""),
            ("N01-combo-converted", "N00-combo", e => e.ConvertComboToNonlinear("CPM-CNV", "CPM-CNV-NL", [("Dead", 1.2), ("Live", 1.6)]), ""),
            // Request 13: combinations of cases and of combinations, linear add and envelope.
            ("K01-combo-linear", "R00-resave-unchanged", e => e.AddCombination("CPM-ULS", [("Dead", false, 1.2), ("Live", false, 1.6)], false), ""),
            ("K02-combo-sls", "K01-combo-linear", e => e.AddCombination("CPM-SLS", [("Dead", false, 1), ("Live", false, 1)], false), ""),
            ("K03-combo-envelope", "K02-combo-sls", e => e.AddCombination("CPM-ENV", [("CPM-ULS", true, 1), ("CPM-SLS", true, 1)], true), ""),
            ("K04-combo-mixed", "K02-combo-sls", e => e.AddCombination("CPM-LAC", [("CPM-ULS", true, 0.5), ("Live", false, 1)], false), ""),
        })
            yield return ($"edb cases: {file} written as ETABS 23.2 saved it on the run copy", () =>
            {
                var model = Base(from);
                edit(new EdbEdits(model));
                var left = Loads(model, file, path);
                Check(left.Count == 0, Say(left));
            });
        foreach (var (file, from, edit) in new (string, string, Action<EdbEdits>)[]
        {
            ("C02-case-buckling", "R00-resave-unchanged", e => e.AddBucklingCase("CPM-BUCK", [("Dead", 1)], 3)),
            ("C04-case-modal-th", "F02-func-th-user", e => e.AddModalHistoryCase("CPM-THX", [("U1", "CPM-UTH", 9.80665)], 100, 0.02)),
        })
            yield return ($"edb cases: {file}'s record written as ETABS 23.2 saved it on the run copy", () =>
            {
                var model = Base(from);
                edit(new EdbEdits(model));
                var ours = model.Section(6).Items![3].Items!;
                var theirs = Base(file).Section(6).Items![3].Items!;
                var mine = ours[^1];
                var it = theirs.Single(c => c.Items![0].Text == mine.Items![0].Text);
                // Compared as two one-record models' worth of fields: every field but the GUID and the place in the list.
                var a = Fields(mine).Where(f => !f.Path.EndsWith("/CaseIndex") && !f.Path.EndsWith("/Guid")).ToList();
                var b = Fields(it).Where(f => !f.Path.EndsWith("/CaseIndex") && !f.Path.EndsWith("/Guid")).ToList();
                var differ = a.Zip(b).Where(p => p.First != p.Second).Select(p => $"{p.First.Path}: {p.First.Text} | {p.Second.Text}").ToList();
                Check(a.Count == b.Count && differ.Count == 0, $"{a.Count} and {b.Count} fields; " + string.Join("; ", differ.Take(8)));
            });
        foreach (var (file, name, edit) in new (string, string, Action<EdbEdits>)[]
        {
            ("K05-combo-notes", "CPM-CMBN", e => { e.AddCombination("CPM-CMBN", [("Dead", false, 1.2)], false); e.SetCombinationNotes("CPM-CMBN", "CPM combination notes"); }),
            ("K06-combo-isauto", "DConS99", e => { e.AddCombination("DConS99", [("Dead", false, 1.4)], false); e.SetCombinationAuto("DConS99", true); }),
        })
            yield return ($"edb combinations: {file}'s record written as ETABS 23.2 saved it on the run copy (its table route aside)", () =>
            {
                var model = Base("R00-resave-unchanged");
                edit(new EdbEdits(model));
                var mine = model.Section(6).Items![5].Items!.Single(c => c.Items![0].Text == name);
                var it = Base(file).Section(6).Items![5].Items!.Single(c => c.Items![0].Text == name);
                // ETABS's table route (Apply) also set fields 36, 37 and 39 the same way on both (K05, K06): not the change.
                var a = Fields(mine).Where(f => !f.Path.EndsWith("/Guid") && f.Path is not ("/1" or "/36" or "/37" or "/39")).ToList();
                var b = Fields(it).Where(f => !f.Path.EndsWith("/Guid") && f.Path is not ("/1" or "/36" or "/37" or "/39")).ToList();
                var differ = a.Zip(b).Where(p => p.First != p.Second).Select(p => $"{p.First.Path}: {p.First.Text} | {p.Second.Text}").ToList();
                Check(a.Count == b.Count && differ.Count == 0, $"{a.Count} and {b.Count} fields; " + string.Join("; ", differ.Take(8)));
            });
        // define_grids sending the model's own lines back (every-command test 2026-12-06: the run copy's lines, CPM-G added
        // and taken away again, was a silent drop): the lines keep the file's order, so the Engine model is the file's again
        // and there is nothing to save; a new line in the middle of the others is written.
        yield return ("edb save: define_grids with the model's own lines changes nothing; a new line is written", () =>
        {
            var work = Path.Combine(Path.GetTempPath(), "cpm-edbsave-grids.EDB");
            File.Copy(Path.Combine(folder, "models", "run-copy.EDB"), work, true);
            try
            {
                var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs((CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model);
                JsonObject Tool(string args) => CsiProMax.Assistant.Tools.HandModel.Handle(engine, System.Text.Json.JsonDocument.Parse($$"""{"tool":"define_grids","args":{{args}}}""").RootElement);
                string Rows(IEnumerable<CsiProMax.Model.GridLine> g) => string.Join(",", g.Select(x => $$"""{"label":"{{x.Label}}","direction":"{{x.Direction}}","coordinate":{{CsiProMax.E2k.E2kText.Number(x.Coordinate)}}}"""));
                // Lines in an order of their own (X lines high to low), written, then read back in the file's order.
                Check(Tool("""{"grids":[{"label":"A","direction":"X","coordinate":0},{"label":"B","direction":"X","coordinate":8},{"label":"1","direction":"Y","coordinate":0},{"label":"2","direction":"Y","coordinate":6}]}""")["ok"]!.GetValue<bool>(), "first lines");
                Check(engine.SaveIntoOpenedFile()!.StartsWith("Saved", StringComparison.Ordinal), "first lines: " + engine.LastSave);
                // add_grids as the field steps call it: its lines go at the end of the model's list, out of the sorted order.
                Check(CsiProMax.Assistant.Tools.HandModel.Handle(engine, System.Text.Json.JsonDocument.Parse("""{"tool":"add_grids","args":{"grids":[{"label":"CPM-X","direction":"X","coordinate":18},{"label":"CPM-Y","direction":"Y","coordinate":15}]}}""").RootElement)["ok"]!.GetValue<bool>(), "add_grids");
                Check(engine.SaveIntoOpenedFile()!.StartsWith("Saved", StringComparison.Ordinal), "add_grids: " + engine.LastSave);
                var own = engine.Model.Grids.ToList();
                var saved = CsiProMax.E2k.E2kWriter.Write(engine.Model);
                // Sent back in another order, and with a line added and taken away again: nothing to save.
                Check(Tool($$"""{"grids":[{{Rows(own.AsEnumerable().Reverse())}},{"label":"CPM-G","direction":"X","coordinate":-3}]}""")["ok"]!.GetValue<bool>(), "CPM-G");
                Check(Tool($$"""{"grids":[{{Rows(own.AsEnumerable().Reverse())}}]}""")["ok"]!.GetValue<bool>(), "without CPM-G");
                Check(string.Join(",", own.Select(g => g.Label)) == string.Join(",", engine.Model.Grids.Select(g => g.Label)), "the lines' order: " + string.Join(",", engine.Model.Grids.Select(g => g.Label)));
                Check(CsiProMax.E2k.E2kWriter.Write(engine.Model) == saved, "the model's text is not as saved");
                Check(engine.SaveIntoOpenedFile()!.Contains("nothing to save", StringComparison.Ordinal), "sent back as they are: " + engine.LastSave);
                // A line between A and B goes in between them, and is written.
                Check(Tool($$"""{"grids":[{{Rows(own)}},{"label":"AB","direction":"X","coordinate":4}]}""")["ok"]!.GetValue<bool>(), "AB");
                Check(engine.Model.Grids.FindIndex(g => g.Label == "AB") == engine.Model.Grids.FindIndex(g => g.Label == "A") + 1, "AB not after A: " + string.Join(",", engine.Model.Grids.Select(g => g.Label)));
                Check(engine.SaveIntoOpenedFile()!.StartsWith("Saved", StringComparison.Ordinal), "AB: " + engine.LastSave);
            }
            finally { File.Delete(work); }
        });
        yield return ("edb save: define_function's user spectrum and history on the run copy are written into its .EDB", () =>
        {
            var work = Path.Combine(Path.GetTempPath(), "cpm-edbsave-functions.EDB");
            File.Copy(Path.Combine(folder, "models", "run-copy.EDB"), work, true);
            var dir = Path.Combine(Path.GetTempPath(), "cpm-edbsave-functions-run");
            Directory.CreateDirectory(dir);
            try
            {
                var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs((CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model);
                var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, dir, engine);
                ctx.Offer(CsiProMax.Assistant.Tools.EtabsTools.All);
                ctx.Offer(CsiProMax.Assistant.Tools.ModelerTools.All);
                ctx.Offer(CsiProMax.Assistant.Tools.ProgramTools.Modeler);
                ctx.Offer(CsiProMax.Assistant.Tools.CaseTools.All);
                ctx.Offer(CsiProMax.Assistant.Tools.DefineTools.All);
                ctx.Offer(CsiProMax.Assistant.Tools.EtabsDefineTools.All);
                string Save(string what)
                {
                    try { return engine.SaveIntoOpenedFile() ?? "not from the file"; }
                    catch (Exception ex) { throw new Exception(what + ": " + ex.Message); }
                }
                // The same calls as the Modeler's field steps (ModelerFieldSteps.Analysis).
                ctx.Tool("define_function", """{"name":"CPM-RS","kind":"spectrum","from":"code","code":"ASCE 7-16","values":{"Ss":"1.0","S1":"0.4","SiteClass":"D"}}""");
                Check(Save("CPM-RS").StartsWith("Saved 1 change", StringComparison.Ordinal), "CPM-RS: " + engine.LastSave);
                ctx.Tool("define_function", """{"name":"CPM-TH","kind":"history","from":"sine","period":0.5,"cycles":4,"amplitude":0.2}""");
                Check(Save("CPM-TH").StartsWith("Saved 1 change", StringComparison.Ordinal), "CPM-TH: " + engine.LastSave);
                Check(Save("again").Contains("nothing to save", StringComparison.Ordinal), "a second save: " + engine.LastSave);
                // The same name again with other points: the function's points change.
                ctx.Tool("define_function", """{"name":"CPM-TH","kind":"history","from":"sine","period":1,"cycles":2,"amplitude":0.3}""");
                Check(Save("CPM-TH again").StartsWith("Saved 1 change", StringComparison.Ordinal), "CPM-TH again: " + engine.LastSave);
                var back = EdbSave.Open(work);
                // Since 2026-12-23 a function of a code or a wave is written as that code or wave, not as its points (FC-E2-R).
                string Line(string name) => string.Join(" ", CsiProMax.E2k.E2kText.Tokenize(back.Passthrough.Single(x => x.Heading == "FUNCTIONS").Lines.Single(l => l.Contains($"\"{name}\""))));
                Check(Line("CPM-RS") == "FUNCTION \"CPM-RS\" FUNCTYPE \"SPECTRUM\" DAMPRATIO 0.05 SPECTYPE \"ASCE716\" SS 1 S1 0.4 TL 8 SITECLASS D", "read back: " + Line("CPM-RS"));
                Check(Line("CPM-TH") == "FUNCTION \"CPM-TH\" FUNCTYPE \"HISTORY\" HISTTYPE \"SINE\" P 1 STEPS 16 NCYC 2 A 0.3", "read back: " + Line("CPM-TH"));
                Check(ctx.Steps.All(s => s.Ok), string.Join("; ", ctx.Steps.Where(s => !s.Ok).Select(s => s.Name + ": " + s.Detail)));
            }
            finally { Directory.Delete(dir, true); File.Delete(work); }
        });

        yield return ("edb save: edit_model_text on the run copy stays on its .EDB and is saved as the difference", () =>
        {
            var work = Path.Combine(Path.GetTempPath(), "cpm-edbsave-modeltext.EDB");
            File.Copy(Path.Combine(folder, "models", "run-copy.EDB"), work, true);
            var dir = Path.Combine(Path.GetTempPath(), "cpm-edbsave-modeltext-run");
            Directory.CreateDirectory(dir);
            try
            {
                var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs((CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model);
                var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, dir, engine);
                ctx.Offer(CsiProMax.Assistant.Tools.ModelTextTools.All);
                // The Modeler's field step (ModelerFieldSteps.ModelText): a combination written by hand.
                var combos = ctx.Tool("model_text", """{"section":"LOAD COMBINATIONS"}""")!["text"]!.GetValue<string>();
                var text = combos + "\n  COMBO \"CPM-TXT\"  TYPE \"Linear Add\"\n  COMBO \"CPM-TXT\"  LOADCASE \"Dead\"  SF 1.4";
                ctx.Tool("edit_model_text", System.Text.Json.JsonSerializer.Serialize(new { section = "LOAD COMBINATIONS", text }));
                Check(ctx.Steps.All(s => s.Ok), string.Join("; ", ctx.Steps.Where(s => !s.Ok).Select(s => s.Name + ": " + s.Detail)));
                Check(engine.Model.OpenedFrom?.Path == Path.GetFullPath(work), "the edited model is no longer the one read from the .EDB");
                var said = engine.SaveIntoOpenedFile();
                Check(said?.StartsWith("Saved 1 change", StringComparison.Ordinal) == true, "saved: " + said);
                Check(EdbSave.Open(work).Combos.Any(c => c.Name == "CPM-TXT"), "CPM-TXT is not in the file");
            }
            finally { Directory.Delete(dir, true); File.Delete(work); }
        });

        yield return ("edb save: ETABS's function forms and the field steps' load cases on the run copy are written into its .EDB", () =>
        {
            var work = Path.Combine(Path.GetTempPath(), "cpm-edbsave-forms.EDB");
            File.Copy(Path.Combine(folder, "models", "run-copy.EDB"), work, true);
            var dir = Path.Combine(Path.GetTempPath(), "cpm-edbsave-forms-run");
            Directory.CreateDirectory(dir);
            try
            {
                var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs((CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model);
                var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, dir, engine);
                ctx.Offer(CsiProMax.Assistant.Tools.EtabsTools.All);
                ctx.Offer(CsiProMax.Assistant.Tools.ModelerTools.All);
                ctx.Offer(CsiProMax.Assistant.Tools.ProgramTools.Modeler);
                ctx.Offer(CsiProMax.Assistant.Tools.CaseTools.All);
                ctx.Offer(CsiProMax.Assistant.Tools.DefineTools.All);
                ctx.Offer(CsiProMax.Assistant.Tools.EtabsDefineTools.All);
                ctx.Offer(CsiProMax.Assistant.Tools.ExtraTools.All);
                ctx.Offer(CsiProMax.Assistant.Tools.HandTools.All);
                string Save(string what)
                {
                    try { return engine.SaveIntoOpenedFile() ?? "not from the file"; }
                    catch (Exception ex) { throw new Exception(what + ": " + ex.Message); }
                }
                // The same calls as the Modeler's field steps (ModelerFieldSteps.Analysis), a save after each.
                ctx.Tool("define_function", """{"name":"CPM-RS","kind":"spectrum","from":"code","code":"ASCE 7-16","values":{"Ss":"1.0","S1":"0.4","SiteClass":"D"}}""");
                ctx.Tool("define_function", """{"name":"CPM-TH","kind":"history","from":"sine","period":0.5,"cycles":4,"amplitude":0.2}""");
                Check(Save("user functions").StartsWith("Saved 2 change", StringComparison.Ordinal), "user functions: " + engine.LastSave);
                CsiProMax.Assistant.EtabsFunctionRoundTrip.Define(ctx);
                Check(ctx.Steps.All(s => s.Ok), string.Join("; ", ctx.Steps.Where(s => !s.Ok).Select(s => s.Name + ": " + s.Detail)));
                Check(Save("the function forms").StartsWith("Saved 6 change", StringComparison.Ordinal), "the function forms: " + engine.LastSave);
                Check(Save("again").Contains("nothing to save", StringComparison.Ordinal), "a second save: " + engine.LastSave);
                foreach (var call in new[]
                {
                    """{"name":"CPM-RSX","type":"Response Spectrum","modal_case":"Modal","modal_combo":"CQC","dir_combo":"SRSS","damping":0.05,"eccentricity":0.05,"loads":[{"accel":"U1","factor":9.80665,"function":"CPM-RS"}]}""",
                    """{"name":"CPM-THX","type":"Linear Modal History","modal_case":"Modal","steps":100,"step_size":0.02,"loads":[{"accel":"U1","factor":9.80665,"function":"CPM-TH"}]}""",
                    """{"name":"CPM-NLS","type":"Nonlinear Static","geometric":"P-Delta","loads":[{"pattern":"Dead","factor":1.2},{"pattern":"Live","factor":0.5}]}""",
                    """{"name":"CPM-BUCK","type":"Buckling","max_modes":3,"loads":[{"pattern":"Dead","factor":1}]}""",
                })
                {
                    ctx.Tool("define_load_case", call);
                    var name = System.Text.Json.Nodes.JsonNode.Parse(call)!["name"]!.GetValue<string>();
                    Check(Save(name).StartsWith("Saved 1 change", StringComparison.Ordinal), name + ": " + engine.LastSave);
                }
                // ETABS's Load Case Data forms (EtabsFormRoundTrip): a linear static case and a spectrum case, then their form rows.
                ctx.Tool("define_function", """{"name":"CPM-RSF","kind":"spectrum","points":[[0,0.5],[0.5,1],[1,0.6],[4,0.15]]}""");
                ctx.Tool("define_load_case", """{"name":"CPM-LS","type":"Linear Static","loads":[{"pattern":"Dead","factor":1.4}]}""");
                ctx.Tool("define_load_case", """{"name":"CPM-RSE","type":"Response Spectrum","modal_case":"Modal","modal_combo":"CQC","dir_combo":"SRSS","damping":0.05,"eccentricity":0.05,"loads":[{"accel":"U1","factor":9.80665,"function":"CPM-RSF"}]}""");
                Check(ctx.Steps.All(s => s.Ok), string.Join("; ", ctx.Steps.Where(s => !s.Ok).Select(s => s.Name + ": " + s.Detail)));
                Check(Save("CPM-LS, CPM-RSE").StartsWith("Saved 3 change", StringComparison.Ordinal), "CPM-LS, CPM-RSE: " + engine.LastSave);
                foreach (var (_, table, name, rows) in CsiProMax.Assistant.Etabs.EtabsFormRoundTrip.Forms("x", "y").Where(f => f.Table.StartsWith("Load Case Definitions", StringComparison.Ordinal)))
                {
                    var json = new System.Text.Json.Nodes.JsonObject { ["table"] = table, ["name"] = name, ["rows"] = new System.Text.Json.Nodes.JsonArray(rows.Select(r => (System.Text.Json.Nodes.JsonNode)new System.Text.Json.Nodes.JsonObject(r.Select(kv => KeyValuePair.Create(kv.Key, (System.Text.Json.Nodes.JsonNode?)kv.Value)))).ToArray()) };
                    ctx.Tool("define_table_rows", json.ToJsonString());
                    Check(ctx.Steps[^1].Ok, table + ": " + ctx.Steps[^1].Detail);
                    var said = Save(table);
                    Check(said.StartsWith("Saved", StringComparison.Ordinal) || said.Contains("nothing to save", StringComparison.Ordinal), table + ": " + said);
                }
                Check(EdbModel.E2k(ProgramFile.Read(work)).Contains("CONSTDAMP  0.04", StringComparison.Ordinal), "CPM-RSE's damping is not the form's 0.04");
                // The post-tensioning steps' pattern and hyperstatic case, and the combination converted (request 12).
                ctx.Tool("add_load_pattern", """{"name":"CPM-PTF","type":"Prestress-Final","self_weight":0}""");
                Check(Save("CPM-PTF").StartsWith("Saved 1 change", StringComparison.Ordinal), "CPM-PTF: " + engine.LastSave);
                ctx.Tool("define_hyperstatic_case", """{"name":"CPM-PTF-HP","base_case":"CPM-PTF"}""");
                Check(ctx.Steps[^1].Ok, "define_hyperstatic_case: " + ctx.Steps[^1].Detail);
                Check(Save("CPM-PTF-HP").StartsWith("Saved 1 change", StringComparison.Ordinal), "CPM-PTF-HP: " + engine.LastSave);
                ctx.Tool("define_combination", """{"name":"CPM-CNV","type":"Linear Add","cases":[{"case":"Dead","factor":1.2},{"case":"Live","factor":1.6}]}""");
                Check(ctx.Steps[^1].Ok, "define_combination: " + ctx.Steps[^1].Detail);
                Check(Save("CPM-CNV").StartsWith("Saved 1 change", StringComparison.Ordinal), "CPM-CNV: " + engine.LastSave);
                // The combinations of the field steps (ModelerFieldSteps, EtabsDefineRoundTrip), request 13.
                foreach (var call in new[]
                {
                    """{"name":"CPM-ULS","type":"Linear Add","cases":[{"case":"Dead","factor":1.2},{"case":"Live","factor":1.6}]}""",
                    """{"name":"CPM-SLS","type":"Linear Add","cases":[{"case":"Dead","factor":1},{"case":"Live","factor":1}]}""",
                    """{"name":"CPM-ENV","type":"Envelope","cases":[{"case":"CPM-ULS","factor":1},{"case":"CPM-SLS","factor":1}]}""",
                    """{"name":"CPM-CMBN","type":"Linear Add","notes":"CPM combination notes","cases":[{"case":"Dead","factor":1.2}]}""",
                    """{"name":"DConS99","type":"Linear Add","auto":true,"cases":[{"case":"Dead","factor":1.4}]}""",
                })
                {
                    ctx.Tool("define_combination", call);
                    var name = System.Text.Json.Nodes.JsonNode.Parse(call)!["name"]!.GetValue<string>();
                    Check(ctx.Steps[^1].Ok, name + ": " + ctx.Steps[^1].Detail);
                    Check(Save(name).StartsWith("Saved 1 change", StringComparison.Ordinal), name + ": " + engine.LastSave);
                }
                Check(Save("again").Contains("nothing to save", StringComparison.Ordinal), "after the combinations: " + engine.LastSave);
                ctx.Tool("convert_combo_to_nonlinear", """{"name":"CPM-CNV"}""");
                Check(ctx.Steps[^1].Ok, "convert_combo_to_nonlinear: " + ctx.Steps[^1].Detail);
                Check(Save("CPM-CNV-NL").StartsWith("Saved 1 change", StringComparison.Ordinal), "CPM-CNV-NL: " + engine.LastSave);
                Check(Save("again").Contains("nothing to save", StringComparison.Ordinal), "a second save: " + engine.LastSave);
                Check(ctx.Steps.All(s => s.Ok), string.Join("; ", ctx.Steps.Where(s => !s.Ok).Select(s => s.Name + ": " + s.Detail)));
                // Read back as ETABS 23.2's own .e2k says the same (C06-all).
                static string Spaced(string t) => System.Text.RegularExpressions.Regex.Replace(t, @"[ \t]+", " ");
                var text = Spaced(EdbModel.E2k(ProgramFile.Read(work)));
                foreach (var want in new[]
                {
                    "FUNCTION \"CPM-ERS-ASCE716\"  FUNCTYPE \"SPECTRUM\"  DAMPRATIO 0.05  SPECTYPE \"ASCE716\"",
                    "FUNCTION \"CPM-ETH-SINE\"  FUNCTYPE \"HISTORY\"  HISTTYPE \"SINE\"  P 1  STEPS 16  NCYC 2  A 1",
                    "LOADCASE \"CPM-NLS\"  NLGEOMTYPE  \"PDelta\"",
                    "LOADCASE \"CPM-BUCK\"  NUMBUCKLINGMODES  3",
                    "LOADCASE \"CPM-THX\"  NUMBEROUTPUTSTEPS  100 OUTPUTSTEPSIZE  0.02",
                    "LOADCASE \"CPM-RSX\"  ECCENRATIOTYPICAL  0.05",
                    "LOADCASE \"CPM-PTF-HP\"  TYPE  \"Hyperstatic\"  HYPERSTATICCASE  \"CPM-PTF\"  HYPERSTATICSUPPORT  \"Springs\"  HYPERSTATICSF  1",
                    "LOADCASE \"CPM-CNV-NL\"  TYPE  \"Nonlinear Static\"  INITCOND  \"NONE\"  MASSSOURCE  \"Previous\"",
                    "COMBO \"CPM-CNV\"  LOADCASE \"CPM-CNV-NL\"  SF 1",
                    "COMBO \"CPM-ENV\"  TYPE \"Envelope\"",
                    "COMBO \"CPM-ENV\"  LOADCOMBO \"CPM-ULS\"  SF 1",
                    "COMBO \"CPM-CMBN\"  TYPE \"Linear Add\"  NOTES \"CPM combination notes\"",
                })
                    Check(text.Contains(Spaced(want), StringComparison.Ordinal), "not in the file: " + want + " (it has " + string.Join(" | ", text.Split('\n').Where(l => l.Contains(want.Split('"')[1], StringComparison.Ordinal)).Take(3)) + ")");
            }
            finally { Directory.Delete(dir, true); File.Delete(work); }
        });
    }
}
