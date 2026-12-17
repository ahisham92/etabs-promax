using System.Text.Json;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// SAP2000 silent drops of the every-command test on the pile model P01 and D19011 (2026-12-14): a step that changed the
/// Engine's model while nothing reached the .SDB and nothing was said. Ahmed's rule: a change is written, or refused by
/// name. A deck section is hidden on a SAP2000 model, Story Data's ETABS-only fields are refused on one, and a section's
/// rebar the .SDB has no row for is named by the save.
/// </summary>
static class SdbSilentDropTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static OfflineEtabs Sap()
    {
        var m = ModelEdit.New("t");
        m.AddStory("Story1", 3);
        m.AddStory("Story2", 3);
        m.Target = ProgramOptions.Sap2000;
        return new OfflineEtabs(m);
    }

    static void Run(ICsiLink link, string tool, string args) => HandModel.Tools[tool].Invoke(JsonDocument.Parse(args).RootElement, link);

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("sdb silent drops: define_deck is hidden on a SAP2000 model (no deck sections there) and kept on ETABS and SAFE", () =>
        {
            Check(!ToolPrograms.Has(ProgramOptions.Sap2000, "define_deck"), "define_deck is offered on SAP2000");
            Check(ToolPrograms.Has(ProgramOptions.Etabs, "define_deck") && ToolPrograms.Has(ProgramOptions.Safe, "define_deck"), "define_deck is not on ETABS and SAFE");
            var link = Sap();
            var before = ModelFile.ToJson(link.Model);
            var why = ToolPrograms.Refusal("define_deck", ProgramOptions.Sap2000)!;
            Check(why.StartsWith("SAP2000 has no deck sections", StringComparison.Ordinal), why);
            try { ToolPrograms.Check("define_deck", link); throw new Exception("not refused"); }
            catch (ToolInputException ex) { Check(ex.Message == why, ex.Message); }
            Check(ModelFile.ToJson(link.Model) == before, "the model changed");
        });

        yield return ("sdb silent drops: define_stories on a SAP2000 model refuses a changed master, similar_to, splice, splice_height or color by name and changes nothing", () =>
        {
            foreach (var (field, json, words) in new[]
            {
                ("master", "\"master\":true", "SAP2000 has no master stories"),
                ("similar_to", "\"similar_to\":\"Story1\"", "SAP2000 has no similar stories"),
                ("splice", "\"splice\":true,\"splice_height\":1", "SAP2000 has no splice stories"),
                ("splice_height", "\"splice_height\":1.2", "SAP2000 has no splice stories"),
                ("color", "\"color\":\"#ff8000\"", "SAP2000 has no story colours"),
            })
            {
                var link = Sap();
                var before = ModelFile.ToJson(link.Model);
                string why;
                try { Run(link, "define_stories", $$"""{"stories":[{"name":"Story1","height":3,"was":"Story1"},{"name":"Story2","height":3,"was":"Story2",{{json}}}]}"""); throw new Exception(field + " went through"); }
                catch (ToolInputException ex) { why = ex.Message; }
                Check(why.StartsWith(words, StringComparison.Ordinal) && why.Contains("Story2", StringComparison.Ordinal), $"{field}: {why}");
                Check(ModelFile.ToJson(link.Model) == before, field + " changed the SAP2000 model while it refused");
            }
        });

        yield return ("sdb silent drops: define_stories on a SAP2000 model refuses a new base name by name and keeps its own", () =>
        {
            var link = Sap();
            var before = ModelFile.ToJson(link.Model);
            var baseName = link.Model.Stories[0].Name;
            try { Run(link, "define_stories", """{"stories":[{"name":"Story1","height":3,"was":"Story1"},{"name":"Story2","height":3,"was":"Story2"}],"base_name":"CPM-BASE"}"""); throw new Exception("went through"); }
            catch (ToolInputException ex) { Check(ex.Message.StartsWith("SAP2000 has no base story name", StringComparison.Ordinal), ex.Message); }
            Check(ModelFile.ToJson(link.Model) == before, "the model changed");
            Run(link, "define_stories", $$"""{"stories":[{"name":"Story1","height":3,"was":"Story1"},{"name":"Story2","height":3,"was":"Story2"}],"base_name":"{{baseName}}"}""");
        });

        // SAP2000 has no base elevation either (cloud .SDB option run on P01, 2026-12-17: a base of -1 left the save
        // refusing restraints it could not copy). The base's own elevation sent back passes.
        yield return ("sdb silent drops: define_stories on a SAP2000 model refuses a new base elevation by name and keeps its own", () =>
        {
            var link = Sap();
            var before = ModelFile.ToJson(link.Model);
            var at = link.Model.Stories[0].Elevation;
            try { Run(link, "define_stories", $$"""{"stories":[{"name":"Story1","height":3,"was":"Story1"},{"name":"Story2","height":3,"was":"Story2"}],"base_elevation":{{(at - 1).ToString(System.Globalization.CultureInfo.InvariantCulture)}}}"""); throw new Exception("went through"); }
            catch (ToolInputException ex) { Check(ex.Message.StartsWith("SAP2000 has no base elevation", StringComparison.Ordinal), ex.Message); }
            Check(ModelFile.ToJson(link.Model) == before, "the model changed");
            Run(link, "define_stories", $$"""{"stories":[{"name":"Story1","height":3,"was":"Story1"},{"name":"Story2","height":3,"was":"Story2"}],"base_elevation":{{at.ToString(System.Globalization.CultureInfo.InvariantCulture)}}}""");
        });

        yield return ("sdb silent drops: define_stories on a SAP2000 model takes the story values model_definitions gives back, and a height change", () =>
        {
            var link = Sap();
            var shown = HandModel.Tools["model_definitions"].Invoke(JsonDocument.Parse("{}").RootElement, link)!["stories"]!.AsArray();
            foreach (var s in shown) s!["was"] = s["name"]!.GetValue<string>();
            shown[1]!["height"] = 4.0;
            Run(link, "define_stories", new System.Text.Json.Nodes.JsonObject { ["stories"] = shown.DeepClone() }.ToJsonString());
            Check(Math.Abs(link.Model.Stories[2].Height - 4) < 1e-9, "the height did not change");
        });

        yield return ("sdb silent drops: an ETABS model keeps define_stories' master, splice and color", () =>
        {
            var m = ModelEdit.New("t"); m.AddStory("Story1", 3); m.AddStory("Story2", 3);
            var link = new OfflineEtabs(m);
            Run(link, "define_stories", """{"stories":[{"name":"Story1","height":3,"was":"Story1"},{"name":"Story2","height":3,"was":"Story2","master":true,"splice":true,"splice_height":1,"color":"#ff8000"}]}""");
            Check(StoryGridOptions.IsMaster(link.Model.Stories[2]), "master not kept");
            Check(StoryGridOptions.Splice(link.Model, "Story2") is { Splice: true, Color: "#ff8000" }, "splice or colour not kept");
        });

        yield return ("sdb silent drops: a beam's rebar changed in the Engine is named by the .SDB save, a column's with its table row is not", () =>
        {
            var opened = Templates.ConcreteFrame("T", [6], [5], 1, 3);
            var beam = opened.FrameSections.First(f => DefineTables.Rebar(opened, f.Name)?.GetValueOrDefault("TYPE") == "Beam").Name;
            var column = opened.FrameSections.First(f => DefineTables.Rebar(opened, f.Name)?.GetValueOrDefault("TYPE") == "Column").Name;
            var target = Templates.ConcreteFrame("T", [6], [5], 1, 3);
            var rows = new Dictionary<string, List<Dictionary<string, string>>>
            {
                ["FRAME SECTION PROPERTIES 02 - CONCRETE COLUMN"] = [new() { ["SectionName"] = column }],
            };
            Check(SdbSave.UnwrittenRebar(opened, target, rows).Count == 0, "an unchanged model was named");
            DefineTables.SetRebar(target, column, new Dictionary<string, string> { ["COVER"] = "0.045" });
            Check(SdbSave.UnwrittenRebar(opened, target, rows).Count == 0, "a column's rebar with its row was named");
            DefineTables.SetRebar(target, beam, new Dictionary<string, string> { ["COVERTOP"] = "0.07" });
            var named = SdbSave.UnwrittenRebar(opened, target, rows);
            Check(named.Count == 1 && named[0].Contains(beam, StringComparison.Ordinal) && named[0].Contains("COVERTOP 0.07", StringComparison.Ordinal), string.Join(" | ", named));
            // A column the file keeps no column row for is named too.
            Check(SdbSave.UnwrittenRebar(opened, target, []).Count == 2, "a column with no row was not named");
        });
    }
}
