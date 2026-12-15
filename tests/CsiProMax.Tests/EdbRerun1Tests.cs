using CsiProMax.Assistant.Tools;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>The every-command rerun on 00-base (2026-12-15): commands the Engine saved into the .EDB wrongly or refused.
/// Each case runs the field steps' own tool calls on 00-base and saves into the .EDB, as the every-command test does.
/// The .EDB cases need CPM_EDB_SAMPLES (edits/00-base.EDB); the others run anywhere.</summary>
static class EdbRerun1Tests
{
    public static IEnumerable<(string, Action)> All()
    {
        // set_project_information with a Company Name on a model that never had one: ETABS writes TITLE1 under CONTROLS
        // once it has a name (the run copy's TITLE1 "Dar"), and the .EDB read back has it; the Engine model must too.
        yield return ("project information: a company name on a model without TITLE1 adds the TITLE1 line", () =>
        {
            var m = E2kReader.Read(File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Core/Seeds/etabs23.e2k")));
            if (E2kWriter.Write(m).Contains("TITLE1", StringComparison.Ordinal)) throw new Exception("the seed already has TITLE1");
            ProjectInformation.Set(m, new Dictionary<string, string> { ["Client Name"] = "CPM client", ["CompanyName"] = "CPM company" });
            var text = E2kWriter.Write(m);
            if (!text.Contains("TITLE1  \"CPM company\"", StringComparison.Ordinal)) throw new Exception("no TITLE1 line");
            var back = E2kReader.Read(text);
            if (E2kWriter.Write(back) != text) throw new Exception("not the same read back");
            ProjectInformation.Set(back, new Dictionary<string, string> { ["CompanyName"] = "" });
            if (E2kWriter.Write(back).Contains("TITLE1", StringComparison.Ordinal)) throw new Exception("TITLE1 kept with no company name");
        });

        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is not { Length: > 0 } samples || !File.Exists(Path.Combine(samples, "edits", "00-base.EDB"))) yield break;
        var baseFile = Path.Combine(samples, "edits", "00-base.EDB");

        yield return ("edb save: set_project_information with a company name reads back from the .EDB (00-base)", () =>
            Run(baseFile, "info", ("set_project_information", """{"fields":{"Client Name":"CPM client","CompanyName":"CPM company"}}""")));
    }

    /// <summary>Copies the file, runs the tool calls on the Engine model read from it, saving at each "SAVE" and at the end;
    /// a save that is not "Saved ..." throws with what it said. Returns the file written.</summary>
    internal static string Run(string baseFile, string name, params (string Tool, string Json)[] steps)
    {
        var folder = Path.Combine(Path.GetTempPath(), "cpm-rerun1-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var work = Path.Combine(folder, name + ".EDB");
        File.Copy(baseFile, work);
        var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
        engine.Replace(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work)!.Model, "");
        var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, folder, engine);
        ctx.Offer(HandModel.Tools.Values);
        foreach (var (tool, json) in steps)
        {
            if (tool == "SAVE") { Save(); continue; }
            ctx.Call(tool, json);
        }
        Save();
        return work;
        void Save()
        {
            var s = engine.SaveIntoOpenedFile() ?? "";
            if (!s.StartsWith("Saved", StringComparison.Ordinal)) throw new Exception($"{name} save: {s}");
        }
    }
}
