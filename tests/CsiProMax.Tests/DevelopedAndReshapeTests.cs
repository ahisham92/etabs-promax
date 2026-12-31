using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;

/// <summary>
/// Draw > Reshape Object on every drawn object, and the developed elevation's view, unrolled along its line
/// (Ahmed 2026-12-31: everything Yousef's program has).
/// </summary>
static class DevelopedAndReshapeTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static JsonObject Run(OfflineEtabs link, object args) =>
        (JsonObject)EditTools.All.Single(x => x.Name == "reshape_object").Invoke(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, link);

    static void Refused(OfflineEtabs link, object args, string says)
    {
        var before = ModelFile.ToJson(link.Model);
        try { Run(link, args); }
        catch (ToolInputException ex)
        {
            Check(ex.Message.Contains(says, StringComparison.OrdinalIgnoreCase), $"'{says}' expected in: {ex.Message}");
            Check(ModelFile.ToJson(link.Model) == before, "a refusal changed the model");
            return;
        }
        throw new Exception($"not refused: {says}");
    }

    static bool Same(IReadOnlyList<double[]> got, params double[][] want) => got.Count == want.Length && got.Zip(want).All(p => p.First.Zip(p.Second).All(v => Math.Abs(v.First - v.Second) < 1e-6));

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("reshape others: a link, strip, tendon, rebar band, opening, support line, dimension line and developed elevation each move one point and keep the rest", () =>
        {
            var link = new OfflineEtabs(Templates.ConcreteFrame("Edit", [6, 5], [4], 3, 3.2));
            var m = link.Model;
            double[] from = [1, 1], to = [1.5, 0.5];
            EtabsObjects.Add(m, 1, 1, "Story1", 3, 1, "Story1", null, 30);
            var k = m.Links!.Single();
            Run(link, new { @object = k.Label, kind = "link", from, to });
            var ends = EtabsObjects.Ends(link.Model, link.Model.Links!.Single())!.Value;
            Check(Same([ends.I, ends.J], [1.5, 0.5, 3.2], [3, 1, 3.2]) && link.Model.Links!.Single().Angle == 30, "the link's I end");
            Refused(link, new { @object = k.Label, kind = "link", from = to, to = new[] { 3.0, 1 } }, "both its ends");
            Refused(link, new { @object = k.Label, kind = "link", from = new[] { 9.0, 9 }, to }, "no point");

            m = link.Model;
            SlabDefs.SetStrip(m, "CSA1", "Story1", "A", [[1, 1], [4, 1], [6, 1]], 0.6, 0.9, endLeft: 1, endRight: 1.2);
            var strip = SlabDefs.Strips(m).Single(s => s.Name == "CSA1");
            Run(link, new { @object = "CSA1", kind = "strip", from = new[] { 4.0, 1 }, to = new[] { 4.0, 2 } });
            var strip2 = SlabDefs.Strips(link.Model).Single(s => s.Name == "CSA1");
            Check(Same(strip2.Plan, [1, 1], [4, 2], [6, 1]) && strip2.WidthLeft == strip.WidthLeft && strip2.AtEndRight == strip.AtEndRight && strip2.Story == "Story1", "the strip's middle point");
            Refused(link, new { @object = "CSA1", kind = "strip", from = new[] { 4.0, 2 }, to = new[] { 6.0, 1 } }, "in a row");

            m = link.Model;
            m.Materials.Add(new Material { Name = "A416", Lines = [["TYPE", "\"Tendon\""]] });
            m.Materials.Add(new Material { Name = "BAR", Lines = [["TYPE", "\"Rebar\""]] });
            SlabDefs.SetSlabRebar(m, new SlabDefs.SlabRebar("R1", "Story1", [1, 1], [4, 1], 0.5, 0.5, 0.05, "Top", DefineTables.RebarSizes(m).Select(x => x.Name).FirstOrDefault() ?? "16", "BAR", 6, 0));
            Run(link, new { @object = "R1", kind = "slab_rebar", from, to });
            m = link.Model;
            Check(Same([SlabDefs.SlabRebars(m).Single().From, SlabDefs.SlabRebars(m).Single().To], [1.5, 0.5], [4, 1]) && SlabDefs.SlabRebars(m).Single().TotalBars == 6, "the rebar band's start");
            SlabDefs.SetTendonSection(m, "T15", "A416", 0.00014);
            SlabDefs.SetTendon(m, "TN1", "Story1", [[1, 1], [5, 1]], [new SlabDefs.SpanInput(0, 0.05, 0.1, 0.05), new SlabDefs.SpanInput(0, 0.05, 0.1, 0.05)], "T15", 3, false, null, null);
            Run(link, new { @object = "TN1", kind = "tendon", from, to = new[] { -1.0, 1 } });
            var t = SlabDefs.Tendons(link.Model).Single();
            Check(Same(t.Plan, [-1, 1], [5, 1]) && t.Strands == 3 && t.Spans.Count == 2 && t.Spans.All(s => Math.Abs(s.Length - 3) < 1e-6) && t.Points.Count == 2, "the tendon's end and its spans: " + string.Join(" ", t.Spans.Select(s => s.Length)));

            m = link.Model;
            SlabDefs.SetOpening(m, "O1", "Story1", [[1, 1], [2, 1], [2, 2], [1, 2]]);
            Run(link, new { @object = "O1", kind = "opening", from, to });
            Check(Same(SlabDefs.Openings(link.Model).Single(o => o.Name == "O1").Plan, [1.5, 0.5], [2, 1], [2, 2], [1, 2]), "the opening's corner");

            m = link.Model;
            var name = PanelObjects.Set(m, PanelObjects.Of("support_line"), "", "Story1", [[1, 1], [3, 1], [6, 1]], "", 0, "B").Name;
            Run(link, new { @object = name, kind = "support_line", from, to });
            var line = PanelObjects.All(link.Model, PanelObjects.Of("support_line")).Single();
            Check(Same(line.Points, [1.5, 0.5, 3.2], [3, 1, 3.2], [6, 1, 3.2]) && line.Layer == "B", "the support line's end and layer");

            m = link.Model;
            (m.DimensionLines ??= []).Add(new DimensionLine { X1 = 1, Y1 = 1, X2 = 5, Y2 = 1, DrawX1 = 1, DrawY1 = 2, DrawX2 = 5, DrawY2 = 2 });
            Run(link, new { @object = "1", kind = "dimension", from, to = new[] { 5.0, 5 } });
            var d = link.Model.DimensionLines!.Single(x => x.DefaultSystem is null);
            Check((d.X1, d.Y1, d.X2, d.Y2) == (5, 5, 5, 1) && Math.Abs(d.DrawX1 - 6) < 1e-9 && Math.Abs(d.DrawX2 - 6) < 1e-9, "the dimension line and its distance");

            EtabsObjects.SetDevelopedElevation(link.Model, "Elev1", [[0, 0], [6, 0], [6, 4], [0, 0]]);
            Run(link, new { @object = "Elev1", kind = "developed", from = new[] { 0.0, 0 }, to });
            Check(Same(link.Model.DevelopedElevations!.Single().Points, [1.5, 0.5], [6, 0], [6, 4], [1.5, 0.5]), "a closed developed elevation stays closed");
        });

        yield return ("reshape others: a SAP2000 cable, link and tendon move one joint at its own height, a frame there stays", () =>
        {
            var m = Templates.ConcreteFrame("Sap", [6], [4], 2, 3.2);
            m.Target = ProgramOptions.Sap2000;
            (m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))["Cable Section Definitions"] = [new(StringComparer.Ordinal) { ["CableSect"] = "CAB" }];
            m.DefinitionTables["Tendon Section Definitions"] = [new(StringComparer.Ordinal) { ["TendonSect"] = "TEN" }];
            var cable = SapOtherObjects.Draw(m, "cable", [[0, 0, 3.2], [0, 0, 6.4]], "CAB");
            var tendon = SapOtherObjects.Draw(m, "tendon", [[0, 0, 3.2], [6, 0, 3.2]], "TEN");
            var link = new OfflineEtabs(m);
            var before = m.Lines.Count;
            Refused(link, new { @object = cable, kind = "cable", from = new[] { 0.0, 0 }, to = new[] { 1.0, 0 } }, "height");
            Run(link, new { @object = cable, kind = "cable", from = new[] { 0.0, 0, 6.4 }, to = new[] { 1.0, 0 } });
            Run(link, new { @object = tendon, kind = "tendon", from = new[] { 6.0, 0, 3.2 }, to = new[] { 6.0, 2 } });
            var all = SapOtherObjects.List(link.Model);
            Check(Same(all.Single(o => o.Kind == "cable").Points, [0, 0, 3.2], [1, 0, 6.4]), "the cable's top");
            Check(Same(all.Single(o => o.Kind == "tendon").Points, [0, 0, 3.2], [6, 2, 3.2]), "the tendon's J end");
            Check(SapOtherObjects.Kept(link.Model, "Tendon Layout Data 02 - Segments").Last()["YGlobal"] == "2", "its layout goes with it");
            Check(link.Model.Lines.Count == before, "no frame changed");
        });

        yield return ("developed elevation: the page unrolls the line, closed or bent, names the grid lines it crosses and finds the place back", () =>
        {
            var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            var from = page.IndexOf("function devParts(pts)", StringComparison.Ordinal);
            var js = "\"use strict\";" + page[from..page.IndexOf("let devReal = null;", from, StringComparison.Ordinal)] + """
                const L = [[0,0],[3,0],[6,0],[6,4],[0,4],[0,0]], w = devParts(L);
                const g = devGrids(w, {X: [{at:0,label:"A"},{at:3,label:"B"},{at:6,label:"C"}], Y: [{at:0,label:"1"},{at:4,label:"2"}], G: []}, 1e-6);
                console.log(JSON.stringify([w.length, devLength(w), devUnroll(w, [[6,1],[6,3]], 1e-6), devUnroll(w, [[5,0],[6,1]], 1e-6), devUnroll(w, [[0,0]], 1e-6), devUnroll(w, [[0,0]], 1e-6, true),
                  devBack(L, 11), g.map(x => x.at + x.label)]));
                """;
            var got = SpectrumFormCurveTests.Node(js);
            if (got is null) return; // no node here
            // A corner has both its grid lines, as ETABS's picture E1 (2026-12-31).
            Check(got == """[4,20,[7,9],null,[0],[20],[5,4],["0A/1","3B","6C/1","10C/2","13B","16A/2","20A/1"]]""", got);
            foreach (var part in new[] { "return inDevel(p, () => drawPaneNow(", "return inDevel(p, () => pickAtNow(", "return inDevel(p, () => visOfNow(", "finally { devPut(devReal); devReal = null; }", "if (drawKind() === \"reshape\") return reshapeClick(p, x, y);" })
                Check(page.Contains(part), "the page has " + part);
        });

        // CPM_ETABS_DEV: the folder of E0.EDB and E1.EDB (ETABS 23.2's own, pc-captures/towers-2-mesh-elevations/files, 2026-12-31).
        if (Environment.GetEnvironmentVariable("CPM_ETABS_DEV") is { Length: > 0 } dev)
            yield return ("developed elevation: ETABS's own Elev1 is read, renamed and deleted in its .EDB", () =>
            {
                var (source, output) = (Path.Combine(dev, "E1.EDB"), Path.Combine(Path.GetTempPath(), "cpm-dev.EDB"));
                foreach (var args in new object[] { new { name = "Elev1", rename = "Core walls" }, new { name = "Elev1", delete = true } })
                    try
                    {
                        var link = new OfflineEtabs(CsiProMax.ProgramFiles.EdbSave.Open(source));
                        var one = link.Model.DevelopedElevations!.Single();
                        Check(one.Name == "Elev1" && one.Points.Select(p => $"{p[0]:0.###},{p[1]:0.###}").SequenceEqual(["0,0", "6000,0", "6000,5000", "12000,5000"]), "Elev1: " + string.Join(" ", one.Points.Select(p => $"{p[0]},{p[1]}")));
                        EtabsObjectTools.All.Single(t => t.Name == "set_developed_elevation").Invoke(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, link);
                        var r = CsiProMax.ProgramFiles.EdbSave.Save(source, link.Model, output);
                        Check(r.Written, string.Join("; ", r.Refused.Take(4)));
                        var names = string.Join(",", (CsiProMax.ProgramFiles.EdbSave.Open(output).DevelopedElevations ?? []).Select(x => x.Name));
                        Check(names == (link.Model.DevelopedElevations is null ? "" : "Core walls"), "in the file: " + names);
                    }
                    finally { File.Delete(output); }
            });

        yield return ("interactive database: a wrong value is marked while it is typed, by what the column took when it was read, and Drop Down List has the column's values", () =>
        {
            var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            var from = page.IndexOf("function eteIdbRules(t, known)", StringComparison.Ordinal);
            var js = "\"use strict\";" + page[from..page.IndexOf("async function eteIdbKnown()", from, StringComparison.Ordinal)] + """
                const known = {story: ["1", "2"], section: ["C40"], material: ["C30"], pattern: ["Dead"], case: ["Dead"]};
                const F = ["Story", "Label", "Section", "Length", "Angle", "Is Active", "Shape", "UniqueName"], U = ["", "", "", "m", "", "", "", ""];
                const t = {name: "Frame Assignments", fields: F, units: U, base: [["1", "B1", "C40", "", "0", "Yes", "Rect", "7"], ["2", "B2", "None", "3.5", "90", "No", "Tee", "8"]]};
                const r = eteIdbRules(t, known), w = (i, v) => eteIdbWrong(r[i], F[i], v);
                console.log(JSON.stringify([w(0, "3"), w(0, "2"), w(2, "c40"), w(2, "C50"), w(3, "abc"), w(3, "1e-3"), w(4, "x"), w(5, "maybe"), w(5, "no"), w(6, "Other"), w(7, "A7"), w(3, ""), r[6].list, r[0].list, r[1].list]));
                const own = eteIdbRules({name: "Story Definitions", fields: ["Story"], units: [""], base: [["1"], ["2"]]}, known);
                console.log(own[0].strict ? "strict" : "free", eteIdbRules({name: "X", fields: ["Section"], units: [""], base: [["Auto Select 1"]]}, known)[0].strict ? "strict" : "free");
                """;
            var got = SpectrumFormCurveTests.Node(js);
            if (got is null) return; // no node here
            Check(got.Replace("\r", "") == """["Story: the model has no story \\"3\\".","","","Section: the model has no section \\"C50\\".","Length: \\"abc\\" is not a number.","","Angle: \\"x\\" is not a number.","Is Active: Yes or No, not \\"maybe\\".","","","","",["Rect","Tee"],["1","2"],[]]""".Replace("\\\\", "\\") + "\nfree free", got);
            Check(page.Contains("[\"Drop Down List\", cmd.drop,") && page.Contains("td.oninput = () => { const w = wrong("), "the form uses them");
        });
    }
}
