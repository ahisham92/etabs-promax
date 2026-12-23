using System.Text.Json;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;

/// <summary>
/// Silent drops on a model saved into ETABS's own .EDB (every-option rerun 2026-12-15 on 00-base): a work plane, slab
/// rebar and SAP2000's own objects drawn with draw_sap_object changed the Engine's model and the save wrote nothing.
/// Each is now refused by name: the tools on a model opened from an .EDB, and the save plan for rows it has no record for.
/// </summary>
static class EdbKeptExtrasTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static OfflineEtabs Model(string target, string? opened)
    {
        var m = Templates.ConcreteFrame("Kept", [6, 5], [4], 2, 3.2);
        m.Target = target;
        if (opened is not null) m.OpenedFrom = new OpenedFromFile { Path = Path.Combine(Path.GetTempPath(), opened) };
        return new OfflineEtabs(m);
    }

    static string? Refusal(OfflineEtabs link, string tool, string json)
    {
        var before = ModelFile.ToJson(link.Model);
        try { HandModel.Tools[tool].Invoke(JsonDocument.Parse(json).RootElement, link); return null; }
        catch (ToolInputException ex) { Check(ModelFile.ToJson(link.Model) == before, tool + ": a refusal changed the model"); return ex.Message; }
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edb save: slab rebar and SAP2000's own object rows the .EDB has no record for are refused by name, unchanged ones are not", () =>
        {
            var was = new StructuralModel();
            var now = new StructuralModel
            {
                Kept = new()
                {
                    [SlabDefs.SlabRebarKept] = [new() { ["Name"] = "CPM-SRD", ["Story"] = "Story2" }],
                    ["sap2000|CONNECTIVITY - LINK"] = [new() { ["Link"] = "CPM-DL1", ["JointI"] = "@7425,6000,6", ["JointJ"] = "@7427,6000,6" }],
                },
            };
            var said = CsiProMax.ProgramFiles.EdbSave.KeptExtraRefusals(was, now);
            Check(said.Count == 2, "two refusals: " + string.Join("; ", said));
            Check(said.Exists(s => s.Contains("slab rebar") && s.Contains("CPM-SRD")), "the slab rebar by name: " + string.Join("; ", said));
            Check(said.Exists(s => s.Contains("CONNECTIVITY - LINK") && s.Contains("CPM-DL1")), "the link by name: " + string.Join("; ", said));
            // A delete is a change too (the rebar the file never took is gone again: nothing to say).
            Check(CsiProMax.ProgramFiles.EdbSave.KeptExtraRefusals(now, was).Count == 2, "taking them away is said too");
            Check(CsiProMax.ProgramFiles.EdbSave.KeptExtraRefusals(now, now).Count == 0, "unchanged rows are no refusal");
            Check(CsiProMax.ProgramFiles.EdbSave.KeptExtraRefusals(was, was).Count == 0, "no rows, no refusal");
            // SAFE 20.1's own file takes slab rebar (Ehab's saves, 2026-12-21): only the SAP2000 rows are said there.
            Check(CsiProMax.ProgramFiles.EdbSave.KeptExtraRefusals(was, now, safe20: true) is [var only] && only.Contains("CPM-DL1"), "SAFE 20.1 takes the slab rebar");
            var source = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Core", "ProgramFiles", "EdbSave.cs"));
            Check(source.Contains("refused.AddRange(KeptExtraRefusals(before, target, safe20 || safe227));", StringComparison.Ordinal), "the save plan asks for them");
        });
        yield return ("tool programs: draw_sap_object is SAP2000's alone; on an ETABS model it names add_links and draw_tendon", () =>
        {
            Check(!ToolPrograms.Has(ProgramOptions.Etabs, "draw_sap_object") && ToolPrograms.Has(ProgramOptions.Sap2000, "draw_sap_object") && !ToolPrograms.Has(ProgramOptions.Safe, "draw_sap_object"), "programs");
            var why = Refusal(Model(ProgramOptions.Etabs, "small.EDB"), "draw_sap_object", """{"kind":"link","property":"Link1","points":[[0,0,3.2],[2,0,3.2]]}""") ?? throw new Exception("drawn on an ETABS model");
            Check(why.Contains("add_links") && why.Contains("draw_tendon"), "the program's own tools are named: " + why);
        });
        yield return ("work planes and slab rebar: refused by name on a model saved into an .EDB, kept on a Modeler model and an .SDB's refusal stays", () =>
        {
            var plane = """{"name":"WP1","points":[[0,0,0],[6,0,0],[0,6,3]]}""";
            var rebar = """{"name":"SR1","story":"Story2","from":[1,1.5],"to":[5,1.5],"width_left":0.5,"width_right":0.5,"layer":"A","bar_size":"16","material":"DefaultRebar_500","total_bars":6}""";
            var edb = Model(ProgramOptions.Etabs, "small.EDB");
            Check(Refusal(edb, "define_work_plane", plane) is { } p && p.Contains("has no work planes") && p.Contains(".EDB"), "work plane on an .EDB model");
            Check(Refusal(edb, "draw_slab_rebar", rebar) is { } r && r.Contains("no save of"), "slab rebar on an .EDB model");
            Check(Refusal(edb, "draw_slab_rebar", """{"name":"SR1","delete":true}""") is { } d && d.Contains("no save of"), "a slab rebar delete on an .EDB model");
            var own = Model(ProgramOptions.Etabs, null);
            Check(Refusal(own, "define_work_plane", plane) is null && own.Model.WorkPlanes?.Exists(w => w.Name == "WP1") == true, "a Modeler model keeps its work plane");
            Check(Refusal(own, "draw_slab_rebar", rebar) is var ok && ok is null && SlabDefs.SlabRebars(own.Model).Exists(b => b.Name == "SR1"), "a Modeler model keeps its slab rebar (for the .f2k): " + ok);
            Check(Refusal(Model(ProgramOptions.Sap2000, "P01.sdb"), "define_work_plane", plane) is { } s && s.Contains("SAP2000 has no work planes"), "an .SDB model still says no");
            Check(HandTools.WorkPlaneRefusal(Model(ProgramOptions.Safe, "s.FDB").Model) is null && ExtraTools.SlabRebarRefusal(Model(ProgramOptions.Safe, "s.FDB").Model) is null, "SAFE keeps both");
        });
    }
}
