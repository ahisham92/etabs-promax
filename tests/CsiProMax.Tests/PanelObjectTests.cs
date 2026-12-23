using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// ETABS Ultimate's Draw tools built without a save (Ahmed 2026-12-23): strain gauges, slab panels and support lines kept
/// with the Engine's model and named by the save, and slab rebar written into the .EDB as SAFE 20.1 keeps it. The .EDB
/// part needs CPM_EDB_PERF, the folder of E6.EDB.
/// </summary>
static class PanelObjectTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static JsonElement Run(OfflineEtabs link, string tool, string json) => JsonDocument.Parse(HandModel.Tools[tool].Invoke(JsonDocument.Parse(json).RootElement, link).ToString()!).RootElement;

    static string? Refusal(OfflineEtabs link, string tool, string json)
    {
        try { HandModel.Tools[tool].Invoke(JsonDocument.Parse(json).RootElement, link); return null; }
        catch (ToolInputException ex) { return ex.Message; }
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("panel objects: gauges, slab panels and support lines are drawn, changed, listed and deleted by name", () =>
        {
            var link = new OfflineEtabs(Templates.ConcreteFrame("Kept", [6, 5], [4], 2, 3.2));
            var story = link.Model.Stories[1].Name;
            Check(Refusal(link, "draw_panel_object", $$"""{"kind":"line_gauge","story":"{{story}}","points":[[0,0,0],[0,0,3]],"property":"LG"}""")!.Contains("define it first"), "a property that is not there");
            Run(link, "define_table_rows", """{"table":"Line Gauge Property Definitions","name":"LG","rows":[{"Direction":"Axial","Enable":"Yes","IOPos":"0.001","LSPos":"0.002","CPPos":"0.003"}]}""");
            Run(link, "draw_panel_object", $$"""{"kind":"line_gauge","story":"{{story}}","points":[[0,0,0],[0,0,3]],"property":"LG","angle":30}""");
            Run(link, "draw_panel_object", $$"""{"kind":"slab_panel","story":"{{story}}","points":[[0,0],[6,0],[6,5],[0,5]]}""");
            Run(link, "draw_panel_object", $$"""{"kind":"support_line","story":"{{story}}","points":[[0,0],[6,0]]}""");
            Check(PanelObjects.All(link.Model, PanelObjects.Of("line_gauge")) is [{ Name: "LG1", Property: "LG", Angle: 30, Points.Count: 2 }], "the line gauge");
            var z = link.Model.Elevation(1);
            Check(PanelObjects.All(link.Model, PanelObjects.Of("slab_panel")) is [{ Name: "SP1" } sp] && sp.Points.Count == 4 && sp.Points.All(p => p[2] == z), "the slab panel lies on its story");
            Check(Refusal(link, "draw_panel_object", $$"""{"kind":"quad_gauge","story":"{{story}}","points":[[0,0,0],[0,0,3]]}""")!.Contains("has 4 points"), "a quad gauge has four joints");
            Check(Run(link, "extra_definitions", "{}").GetProperty("panel_objects").GetArrayLength() == 3, "all three listed");
            Run(link, "draw_panel_object", """{"kind":"slab_panel","name":"SP1","delete":true}""");
            Check(PanelObjects.All(link.Model, PanelObjects.Of("slab_panel")).Count == 0, "the slab panel is gone");
        });
        if (Environment.GetEnvironmentVariable("CPM_EDB_PERF") is not { Length: > 0 } folder || !File.Exists(Path.Combine(folder, "E6.EDB"))) yield break;
        yield return ("panel objects: slab rebar drawn on ETABS's own E6.EDB is saved, said as not proven, and reads back", () =>
        {
            var source = Path.Combine(folder, "E6.EDB");
            var model = EdbSave.Open(source);
            var bar = DefineTables.RebarSizes(model)[3].Name;
            var steel = model.Materials.First(x => x.Type.Equals("Rebar", StringComparison.OrdinalIgnoreCase)).Name;
            SlabDefs.SetSlabRebar(model, new SlabDefs.SlabRebar("SR1", model.Stories[1].Name, [0, 0], [4, 1], 0.5, 0.6, 0.05, "B", bar, steel, 0, 0.3));
            var output = Path.Combine(Path.GetTempPath(), $"cpm-sr-{Guid.NewGuid():N}.EDB");
            try
            {
                var r = EdbSave.Save(source, model, output);
                Check(r.Written && r.Refused.Count == 0, "refused: " + string.Join("; ", r.Refused));
                Check(r.Edits.Any(e => e.Contains("slab rebar SR1") && e.EndsWith(EdbSave.NotProvenMark, StringComparison.Ordinal)), "not said as not proven: " + string.Join("; ", r.Edits));
                var back = EdbSave.Open(output);
                Check(SlabDefs.SlabRebars(back) is [{ Name: "SR1", Layer: "B", WidthLeft: 0.5, WidthRight: 0.6, VerticalOffset: 0.05, MaxSpacing: 0.3 }], "reads back " + string.Join("; ", SlabDefs.SlabRebars(back)));
                SlabDefs.DeleteSlabRebar(back, "SR1");
                Check(EdbSave.Save(output, back, output).Written && SlabDefs.SlabRebars(EdbSave.Open(output)).Count == 0, "deleted again");
            }
            finally { File.Delete(output); }
        });
    }
}
