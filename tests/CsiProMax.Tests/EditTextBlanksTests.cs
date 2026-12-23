using CsiProMax.Assistant.Tools;

/// <summary>
/// edit_model_text after a change whose lines come back from the text with other blanks between their words (the live load
/// reduction, the project information): every edit of another section was refused with "CONTROLS changed" (every-option run
/// on Ahmed's run copy, 2026-12-23).
/// </summary>
static class EditTextBlanksTests
{
    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edit_model_text: goes through after the live load reduction and the project information were set", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-edit-blanks-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
                engine.Replace(CsiProMax.E2k.E2kReader.Read(File.ReadAllText(Path.Combine(SourceText.Root(), "tests", "CsiProMax.Tests", "samples", "etabs23-default.e2k"))), "");
                var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, folder, engine);
                ctx.Offer(HandModel.Tools.Values.Where(t => t.Name is "set_live_load_reduction" or "set_project_information" or "edit_model_text"));
                ctx.Call("set_project_information", """{"fields":{"Client Name":"CPM client","Company Name":"CPM company"}}""");
                ctx.Call("set_live_load_reduction", """{"method":"User","rate":0.0086,"min_area":14,"default_min":false,"single":0.5,"multiple":0.4,"all_forces":true}""");
                ctx.Call("edit_model_text", """{"section":"LOAD COMBINATIONS","text":"COMBO \"CPM-TXT\"  TYPE \"Linear Add\"\nCOMBO \"CPM-TXT\"  LOADCASE \"Dead\"  SF 1.4","check_only":true}""");
            }
            finally { Directory.Delete(folder, true); }
        });
    }
}
