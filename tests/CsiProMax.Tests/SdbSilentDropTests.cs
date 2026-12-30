using CsiProMax.S2k;
using CsiProMax.CsiTables;
using System.Text.Json;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// SAP2000 silent drops of the every-command test on the pile model P01 and Model-B (2026-12-14): a step that changed the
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

        // Refused until 2026-12-24 ("find a way so that everything is closed clearly", Ahmed): SAP2000's base is its lowest Z grid line,
        // which its Grids form renames and moves.
        yield return ("sdb silent drops: define_stories on a SAP2000 model renames its lowest level", () =>
        {
            var link = Sap();
            Run(link, "define_stories", """{"stories":[{"name":"Story1","height":3,"was":"Story1"},{"name":"Story2","height":3,"was":"Story2"}],"base_name":"CPM-BASE"}""");
            Check(link.Model.Stories[0].Name == "CPM-BASE", link.Model.Stories[0].Name);
        });

        yield return ("sdb silent drops: define_stories on a SAP2000 model moves its levels with their joints, and every name, load and support stays", () =>
        {
            var link = Sap();
            static Dictionary<string, List<string>> Of(OfflineEtabs l) => CsiTableText.Parse(S2kWriter.Write(l.Model).Text).ToDictionary(t => t.Key, t => t.Value.Select(r => string.Join(" ", r.Where(f => f.Key is not ("Z" or "XRYZCoord")).Select(f => f.Key + "=" + f.Value).Order(StringComparer.Ordinal))).Order(StringComparer.Ordinal).ToList());
            Run(link, "define_stories", """{"stories":[{"name":"Story1","height":3,"was":"Story1"},{"name":"Story2","height":3,"was":"Story2"}]}""");
            var before = Of(link);
            var at = link.Model.Stories[0].Elevation;
            Run(link, "define_stories", $$"""{"stories":[{"name":"Story1","height":4,"was":"Story1"},{"name":"Story2","height":3.5,"was":"Story2"}],"base_elevation":{{(at - 1).ToString(System.Globalization.CultureInfo.InvariantCulture)}}}""");
            var m = link.Model;
            Check(Math.Abs(m.Elevation(0) - at + 1) < 1e-9 && Math.Abs(m.Elevation(1) - at - 3) < 1e-9 && Math.Abs(m.Elevation(2) - at - 6.5) < 1e-9, "levels: " + string.Join(", ", m.Stories.Select((s, i) => s.Name + " " + m.Elevation(i))));
            var after = Of(link);
            foreach (var (table, rows) in before) Check(rows.SequenceEqual(after.GetValueOrDefault(table) ?? []), $"{table}: {rows.Except(after.GetValueOrDefault(table) ?? []).FirstOrDefault()}");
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
