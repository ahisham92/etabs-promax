using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// ETABS Ultimate's Draw tools built without a save (Ahmed 2026-12-23): strain gauges, slab panels and support lines kept
/// with the Engine's model (the gauges in the .EDB and the .e2k since GA1.EDB, the others named by the save), and slab rebar written into the .EDB as SAFE 20.1 keeps it. The .EDB
/// part needs CPM_EDB_PERF, the folder of E6.EDB, and the gauges' CPM_ETABS_GAUGES, the folder of GA1.EDB, GA1.e2k, GA3.EDB, GA3.e2k and
/// PERF0.EDB, the model they were made from.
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

    static string Temp() => Path.Combine(Path.GetTempPath(), $"cpm-ga-{Guid.NewGuid():N}.EDB");

    /// <summary>GA1's two gauges and their properties, in a model in metres.</summary>
    static void Draw(StructuralModel m)
    {
        static Dictionary<string, string> Property(string name, string direction, int from) => new()
        {
            ["Name"] = name, ["Direction"] = direction, ["Enable"] = "Yes", ["IOPos"] = $"0.0{from}1", ["LSPos"] = $"0.0{from}2", ["CPPos"] = $"0.0{from}3",
            ["IONeg"] = $"0.0{from + 1}1", ["LSNeg"] = $"0.0{from + 1}2", ["CPNeg"] = $"0.0{from + 1}3",
        };
        (m.DefinitionTables ??= [])[PanelObjects.LineGaugeProperties] = [Property("LG1", "U1", 1)];
        m.DefinitionTables[PanelObjects.QuadGaugeProperties] = [new(Property("QG1", "Pier", 3)) { ["Type"] = "Shear" }];
        PanelObjects.Set(m, PanelObjects.Of("line_gauge"), "1001", "Story1", [[0, 0, 0], [0, 0, 3]], "LG1", 30);
        PanelObjects.Set(m, PanelObjects.Of("quad_gauge"), "1002", "Story2", [[0, 0, 6], [6, 0, 6], [6, 4, 6], [0, 4, 6]], "QG1", 0);
    }

    /// <summary>The model's gauges and their properties, less the colours the .e2k does not hold.</summary>
    static string Said(StructuralModel m) => string.Join("; ", new[] { "line_gauge", "quad_gauge" }.SelectMany(k => PanelObjects.All(m, PanelObjects.Of(k)))
        .Select(g => $"{g.Name} {g.Story} {g.Property} {g.Angle} " + string.Join(" ", g.Points.Select(p => $"{p[0]:0.###},{p[1]:0.###},{p[2]:0.###}"))).Order(StringComparer.Ordinal))
        + " # " + string.Join("; ", PanelObjects.Tables.Keys.SelectMany(t => m.DefinitionTables?.GetValueOrDefault(t) ?? []).Select(r => string.Join(",", r.Where(v => v.Key != "Color").OrderBy(v => v.Key, StringComparer.Ordinal).Select(v => v.Key + "=" + v.Value))));

    /// <summary>The file's gauge and gauge property records field by field, less their GUIDs, and the objects each gauge's joints list.</summary>
    static string Records(string path)
    {
        var file = ProgramModel.Open(ProgramFile.Read(path));
        var text = new System.Text.StringBuilder();
        void Add(Value v)
        {
            if (v.Name == "Guid") return;
            if (v.Class is not null) text.Append('\n').Append(v.Class).Append('@').Append(v.Format).Append(' ');
            if (v.Items is { } items) { text.Append('['); foreach (var i in items) Add(i); text.Append(']'); }
            else text.Append(v.Kind == Kind.Double ? Math.Round(v.Double, 6) + 0.0 : v.Kind == Kind.Text ? v.Text ?? "" : (object)v.Number).Append(v.Bytes is { } b && v.Kind == Kind.Raw ? Convert.ToHexString(b) : "").Append(' ');
        }
        foreach (var list in new[] { file.Section(2).Field("LineGauges")!, file.Section(2).Field("QuadGauges")!, file.Section(4).Items![9], file.Section(4).Items![10] }) Add(list);
        foreach (var j in file.Section(4).Items![0].Items!)
            if (j.Items!.Find(v => v.Class == "PunchResults")?.Items is { Count: > 44 } p && p[44].Items is { Count: > 277 } last && last[276].Items is { } types && types.Exists(t => t.Number >= 90))
                text.Append($"\n{j.Field("Name")!.Text} {j.Field("NumConnected")!.Number}: {string.Join(",", types.Select((t, i) => $"{t.Number}/{last[277].Items![i].Number}"))}");
        return text.ToString();
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("panel objects: gauges, slab panels and support lines are drawn, changed, listed and deleted by name", () =>
        {
            var link = new OfflineEtabs(Templates.ConcreteFrame("Kept", [6, 5], [4], 2, 3.2));
            var story = link.Model.Stories[1].Name;
            Check(Refusal(link, "draw_panel_object", $$"""{"kind":"line_gauge","story":"{{story}}","points":[[0,0,0],[0,0,3]],"property":"LG"}""")!.Contains("define it first"), "a property that is not there");
            Run(link, "define_table_rows", """{"table":"Line Gauge Property Definitions","name":"LG","rows":[{"Direction":"U1","Enable":"Yes","IOPos":"0.001","LSPos":"0.002","CPPos":"0.003"}]}""");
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
        yield return ("panel objects: gauges and slab panels follow their stories: a height changed, a story renamed, a story gone", () =>
        {
            var link = new OfflineEtabs(Templates.ConcreteFrame("Kept", [6, 6], [4], 2, 3));
            Draw(link.Model);
            var (a, b) = (link.Model.Stories[1].Name, link.Model.Stories[2].Name);
            Run(link, "define_stories", $$"""{"stories":[{"name":"L1","height":3.5,"was":"{{a}}"},{"name":"{{b}}","height":3,"was":"{{b}}"}]}""");
            Check(PanelObjects.All(link.Model, PanelObjects.Of("line_gauge")) is [{ Story: "L1" } g] && g.Points[0][2] == 0 && g.Points[1][2] == 3.5, "the line gauge");
            Check(PanelObjects.All(link.Model, PanelObjects.Of("quad_gauge")) is [{ } q] && q.Points.All(p => p[2] == 6.5), "the quad gauge");
            Run(link, "define_stories", """{"stories":[{"name":"L1","height":3.5,"was":"L1"}]}""");
            Check(PanelObjects.All(link.Model, PanelObjects.Of("quad_gauge")).Count == 0 && PanelObjects.All(link.Model, PanelObjects.Of("line_gauge")).Count == 1, "the story's own gauge goes with it");
        });
        yield return ("panel objects: strain gauges go to the .e2k in ETABS's own words and come back", () =>
        {
            var m = Templates.ConcreteFrame("Kept", [6, 6], [4], 2, 3);
            Draw(m);
            var text = E2kWriter.Write(m);
            foreach (var line in new[] { """LINEGAUGEPROP  "LG1"  DIRECTION  "U1"  ENABLEACCEPTANCE  "Yes"  IOPOS  0.011  LSPOS  0.012  CPPOS  0.013  IONEG  0.021  LSNEG  0.022  CPNEG  0.023""",
                """AREAGAUGEPROP  "QG1"  TYPE  "Shear"  DIRECTION  "Pier"  ENABLEACCEPTANCE  "Yes"  IOPOS  0.031""", """LINEGAUGEASSIGN  "1001"  PROPERTY  "LG1"  ANGLEFROMDEFAULT 30""", """AREAGAUGEASSIGN  "1002"  PROPERTY  "QG1" """.Trim() })
                Check(text.Contains(line), "no " + line);
            Check(System.Text.RegularExpressions.Regex.IsMatch(text, "LINEGAUGEOBJECT \"1001\"  \"Story1\"  \"(\\d+)\"  \"1\"  \"\\1\"  \"0\""), "the line gauge's points");
            var back = E2kReader.Read(text);
            Check(Said(back) == Said(m), Said(back) + " / " + Said(m));
            Check(!back.Passthrough.Exists(p => p.Heading.Contains("GAUGE")), "nothing kept as text too");
            Check(E2kWriter.Write(back).Split('\n').Count(l => l.Contains("GAUGE")) == text.Split('\n').Count(l => l.Contains("GAUGE")), "written once");
        });
        if (Environment.GetEnvironmentVariable("CPM_ETABS_GAUGES") is { Length: > 0 } gauges && File.Exists(Path.Combine(gauges, "GA1.EDB")))
        {
            string At(string name) => Path.Combine(gauges, name);
            foreach (var ga in new[] { "GA1", "GA3" })
            {
                yield return ($"panel objects: {ga}'s strain gauges read from its .EDB as from its .e2k, and an untouched save changes nothing", () =>
                {
                    var (own, text) = (EdbSave.Open(At($"{ga}.EDB")), E2kReader.Read(File.ReadAllText(At($"{ga}.e2k"))));
                    Check(Said(own) == Said(text) && Said(own).Contains("QG1") || Said(own).Contains("QRS"), Said(own) + " / " + Said(text));
                    Check(EdbSave.Save(At($"{ga}.EDB"), own, Temp()) is { Edits.Count: 0, Refused.Count: 0 }, "an untouched save");
                });
                yield return ($"panel objects: {ga}'s gauges drawn in the Engine on the same model give ETABS's own records", () =>
                {
                    var output = Temp();
                    try
                    {
                        var m = EdbSave.Open(At("PERF0.EDB"));
                        var own = EdbSave.Open(At($"{ga}.EDB"));
                        foreach (var t in PanelObjects.Tables.Keys) (m.DefinitionTables ??= [])[t] = own.DefinitionTables![t];
                        foreach (var key in new[] { "line_gauge", "quad_gauge" })
                            foreach (var g in PanelObjects.All(own, PanelObjects.Of(key))) PanelObjects.Set(m, PanelObjects.Of(key), g.Name, g.Story, g.Points, g.Property, g.Angle);
                        var r = EdbSave.Save(At("PERF0.EDB"), m, output);
                        Check(r.Written && r.Edits.Count >= 4 && !r.Edits.Any(e => e.EndsWith(EdbSave.NotProvenMark, StringComparison.Ordinal)), string.Join("; ", r.Refused.Concat(r.Edits)));
                        var (a, b) = (Records(output), Records(At($"{ga}.EDB")));
                        Check(a == b, a + "\n / \n" + b);
                    }
                    finally { File.Delete(output); }
                });
            }
            yield return ("panel objects: GA1 with its first story higher, and with its top story gone, is saved with the gauges on it", () =>
            {
                var output = Temp();
                try
                {
                    var link = new OfflineEtabs(EdbSave.Open(At("GA1.EDB")));
                    Run(link, "define_stories", """{"stories":[{"name":"Story1","height":3500,"was":"Story1"},{"name":"Story2","height":3000,"was":"Story2"}]}""");
                    var r = EdbSave.Save(At("GA1.EDB"), link.Model, output);
                    Check(r.Written, "height: " + string.Join("; ", r.Refused));
                    Check(ProgramModel.Open(ProgramFile.Read(output)).Section(4).Items![9].Items![0].Field("Length")!.Double == 3500, "the gauge's length");
                    link = new OfflineEtabs(EdbSave.Open(At("GA1.EDB")));
                    Run(link, "define_stories", """{"stories":[{"name":"Story1","height":3000,"was":"Story1"}]}""");
                    r = EdbSave.Save(At("GA1.EDB"), link.Model, output);
                    Check(!r.Refused.Any(x => x.Contains("still used") || x.Contains("gauge")), "top story: " + string.Join("; ", r.Refused));
                }
                finally { File.Delete(output); }
            });
            yield return ("panel objects: gauges on new points, a property changed and deleted, a story put in between, all read back", () =>
            {
                var output = Temp();
                try
                {
                    var m = EdbSave.Open(At("GA1.EDB"));
                    var (x, y, z) = (m.Points.Max(p => p.X) + 1500, m.Points[0].Y, m.Elevation(1));
                    var (line, quad) = (PanelObjects.Of("line_gauge"), PanelObjects.Of("quad_gauge"));
                    m.DefinitionTables![PanelObjects.QuadGaugeProperties].Add(new() { ["Name"] = "QG2", ["Type"] = "Rotation", ["Direction"] = "Spandrel", ["Enable"] = "No", ["Color"] = "#00ff00", ["Notes"] = "second" });
                    PanelObjects.Set(m, quad, "Q2", m.Stories[1].Name, [[x, y, 0], [x + 2000, y, 0], [x + 2000, y, z], [x, y, z]], "QG2", 0);
                    PanelObjects.Set(m, line, "L2", m.Stories[1].Name, [[x, y, 0], [x + 2000, y, z]], "LG1", 0);
                    PanelObjects.Set(m, line, "L3", m.Stories[1].Name, [[x, y, z / 2], [x + 2000, y, z / 2]], "", 10);
                    var r = EdbSave.Save(At("GA1.EDB"), m, output);
                    Check(r.Written && r.Edits.Count(e => e.EndsWith(EdbSave.NotProvenMark, StringComparison.Ordinal)) == 1, string.Join("; ", r.Refused.Concat(r.Edits)));
                    var back = EdbSave.Open(output);
                    PanelObjects.Delete(back, line, "1001");
                    PanelObjects.Delete(back, quad, "1002");
                    back.DefinitionTables![PanelObjects.QuadGaugeProperties].RemoveAll(p => p["Name"] == "QG1");
                    back.DefinitionTables[PanelObjects.LineGaugeProperties][0]["IOPos"] = "0.005";
                    r = EdbSave.Save(output, back, output);
                    Check(r.Written, string.Join("; ", r.Refused));
                    var last = EdbSave.Open(output);
                    Check(Said(last) == Said(back) && PanelObjects.All(last, line).Count == 2 && last.DefinitionTables![PanelObjects.QuadGaugeProperties].Count == 1, Said(last) + " / " + Said(back));
                }
                finally { File.Delete(output); }
            });
        }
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
