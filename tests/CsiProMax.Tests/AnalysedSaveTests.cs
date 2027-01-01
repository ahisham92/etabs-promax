using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.ProgramFiles;

/// <summary>
/// Saving into an ETABS file that still has its results (Ahmed 2027-01-01). A seismic load with one direction names itself as its
/// own generated pattern, and every save into such a file was refused. ETABS's own files are in pc-captures/refused-analysed
/// (ETABS 23.2: R1 after a run, R2 the same unlocked; U3 and U4 the same with a pattern after ~LLRF); CPM_ANALYSED names another folder.
/// </summary>
static class AnalysedSaveTests
{
    static readonly string Folder = Environment.GetEnvironmentVariable("CPM_ANALYSED") is { Length: > 0 } f ? f : "/mnt/project-files/pc-captures/refused-analysed";
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }
    static ProgramModel Open(string path) => ProgramModel.Open(ProgramFile.Read(path));
    static JsonObject Run(OfflineEtabs e, string tool, object args) => HandModel.Tools[tool].Invoke(JsonSerializer.SerializeToElement(args), e).AsObject();
    static List<Value> All(ProgramModel m, string cls) => [.. Enumerable.Range(1, m.SectionCount).SelectMany(s => m.Section(s).All(cls))];

    /// <summary>Opens a copy of the file in the Engine, makes the changes, saves, and gives the file read again.</summary>
    static ProgramModel Saved(string file, string pattern, bool column)
    {
        var dir = Directory.CreateTempSubdirectory("cpm-analysed-").FullName;
        try
        {
            var path = Path.Combine(dir, "E051.EDB");
            File.Copy(Path.Combine(Folder, file), path);
            var e = new OfflineEtabs();
            var opened = Run(e, "open_model_file", new { path });
            Check(opened["note"]!.GetValue<string>() == "Saving writes into E051.EDB itself.", "what opening says: " + opened["note"]);
            Run(e, "define_load_pattern", new { name = pattern, type = "Other" });
            var m = 1 / CsiProMax.Model.ModelUnits.LengthM(e.Model.Units.Length)!.Value; // the file is in mm
            if (column) Run(e, "add_columns", new { points = new[] { new[] { 2.5 * m, 3.5 * m } }, section = e.Model.LineAssigns.First(a => e.Model.Line(a.Label)!.Kind == CsiProMax.Model.LineKind.Column).Section });
            var said = Run(e, "save_model", new { });
            Check(said["saved"]!.GetValue<string>() == path && said["note"]!.GetValue<string>().StartsWith("Saved ", StringComparison.Ordinal), "not saved into the file: " + said.ToJsonString());
            if (Environment.GetEnvironmentVariable("CPM_ANALYSED_OUT") is { Length: > 0 } keep) File.Copy(path, Path.Combine(keep, "Engine-" + Path.GetFileName(file)), true);
            return Open(path);
        }
        finally { Directory.Delete(dir, true); }
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("a model opened from a program's own file has that file's name in the window, and a save that wrote the text file alone does not begin with Saved", () =>
        {
            var e = new OfflineEtabs(CsiProMax.Model.Templates.ConcreteFrame("", [6], [5], 2, 3));
            string Name() => Pack.Build(e, [], [], [], null, null, withTables: false).Content["manifest"]!["model"]!.GetValue<string>();
            e.Model.OpenedFrom = new CsiProMax.Model.OpenedFromFile { Path = "/models/E051.EDB", WrittenUtc = DateTime.UtcNow };
            Check(Name() == "E051", "the model is called " + Name());
            Check(Pack.ViewerHtml().Contains("hmSay(left ? note : \"Saved \" + file", StringComparison.Ordinal), "the save's message");
        });
        if (!File.Exists(Path.Combine(Folder, "R2-unlocked-saved.EDB"))) yield break;
        foreach (var (run, unlocked) in new[] { ("R1-right-after-run.EDB", "R2-unlocked-saved.EDB"), ("U3.EDB", "U4.EDB"), ("V0.EDB", "V1.EDB") })
            yield return ($"analysed save: {run} cleared has the patterns, cases' loads, auto loads and joint forces of ETABS's own {unlocked}", () =>
            {
                var ours = Open(Path.Combine(Folder, run));
                AnalysisResults.Clear(ours);
                // The worked-out base shear coefficient alone is not ETABS's: 168c to 168d put it to 0, this unlock kept it.
                var wrong = ProgramFileDiff.Of(ours, Open(Path.Combine(Folder, unlocked)), new HashSet<int> { 10, 11 }).Where(d => !d.Path.Contains("AutoSeismicLoad@10/16", StringComparison.Ordinal)
                    && (d.Path.Contains("Joint@", StringComparison.Ordinal) || d.Path.Contains("LoadPattern@", StringComparison.Ordinal) || d.Path.Contains("LoadAssignment@", StringComparison.Ordinal)
                        || d.Path.Contains("AutoSeismicLoad@", StringComparison.Ordinal) || d.Path.Contains("AutoWindLoad@", StringComparison.Ordinal) || d.Ours.EndsWith(" items", StringComparison.Ordinal))).ToList();
                Check(wrong.Count == 0, $"{wrong.Count} differ: " + string.Join("; ", wrong.Take(5)));
            });
        // wind-left: N1 has wind sets and no generated seismic pattern, so the first pattern added stands at the first set's number. The
        // "as-0.5.1" ones are files as 0.5.1 saved them, the run's wind forces left at the joints; the next save takes those off.
        foreach (var file in new[] { "E051.EDB", "R1-right-after-run.EDB", "U3.EDB", "U2.EDB", "wind-left/N1-right-after-run.EDB", "wind-left/N2-as-0.5.1-1-pattern.EDB", "wind-left/W2-as-0.5.1-8-patterns.EDB" }.Where(f => File.Exists(Path.Combine(Folder, f))))
            yield return ($"analysed save: a load pattern and a column over every story go into {file} itself", () =>
            {
                var back = Saved(file, "CPNEW", column: true);
                Check(!AnalysisResults.Has(back), "results are left");
                var patterns = All(back, "LoadPattern");
                var at = patterns.FindIndex(p => p.Field("Name")!.Text == "CPNEW") + 1;
                Check(at > 0, "no CPNEW");
                Check(All(back, "JointForceLoad").All(f => f.Items![2].Number != at), "the new pattern has joint forces of an old wind load");
                Check(All(back, "JointForceLoad").All(f => f.Items![5].Number == 0 || patterns.ElementAtOrDefault((int)f.Items[2].Number - 1)?.Field("AutoWind")?.Number > 0), "a pattern without an automatic wind load has the run's wind forces");
                Check(All(back, "LoadCase").Single(c => c.Field("Name")!.Text == "CPNEW").All("LoadAssignment").Single().Field("LoadName")!.Number == at, "its case loads another pattern");
            });
    }
}
