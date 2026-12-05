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

    static string Say(List<ProgramFileDiff.Difference> d) => $"{d.Count} differences, first {string.Join("; ", d.Take(6).Select(x => $"{x.Section}{x.Path}: {x.Ours} | {x.Theirs}"))}";

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is { Length: > 0 } samples)
        {
            yield return ("edb functions: a user response spectrum written as ETABS 23.2 saved RS2 (409 of series 4)", () =>
            {
                var model = ProgramModel.Open(Path.Combine(samples, "edits4", "408-WY-EC1-2005.EDB"));
                new EdbEdits(model).AddUserSpectrumFunction("RS2", 0.05, [(0, 0.2), (0.5, 0.5), (1, 0.3), (2, 0.1)]);
                var ours = ProgramModel.Open(ProgramFile.Read(model.Write()));
                var left = Real(ours, ProgramModel.Open(Path.Combine(samples, "edits4", "409-RS2-user.EDB")));
                Check(left.Count == 0, Say(left));
            });
        }

        var folder = Environment.GetEnvironmentVariable("CPM_BIG_TEST");
        if (string.IsNullOrEmpty(folder)) yield break;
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
                var functions = CsiProMax.Model.AnalysisDefs.ListFunctions(back);
                var rs = functions.Single(f => f.Name == "CPM-RS");
                var th = functions.Single(f => f.Name == "CPM-TH");
                Check(rs.Kind == "spectrum" && rs.Points.Count == 61 && th.Kind == "history" && th.Points[^1].X == 2, $"read back: CPM-RS {rs.Points.Count} points, CPM-TH last time {th.Points[^1].X}");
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
    }
}
