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

    /// <summary>A slab panel, with a quote in its name, and a support line.</summary>
    static void Panels(StructuralModel m)
    {
        PanelObjects.Set(m, PanelObjects.Of("slab_panel"), "SP \"1", "Story1", [[0, 0], [6.25, 0], [6.25, 4], [0, 4]], "", 0);
        PanelObjects.Set(m, PanelObjects.Of("support_line"), "SL1", "Story2", [[0, 0], [12, 0]], "", 0);
    }

    static string Kept(StructuralModel m) => string.Join("; ", new[] { "slab_panel", "support_line" }.SelectMany(k => PanelObjects.All(m, PanelObjects.Of(k)))
        .Select(o => $"{o.Name} {o.Story} " + string.Join(" ", o.Points.Select(p => $"{p[0]:0.###},{p[1]:0.###},{p[2]:0.###}"))));

    /// <summary>A copy of a small model with slab panel SP1 as SAFE 16's record in this list of section 4: a test file, never a user's model.</summary>
    static void TryFile(string from, string to, int list)
    {
        var file = ProgramModel.Open(from);
        var m = EdbSave.Open(from);
        new EdbEdits(file).TryPanel(m, "slab_panel", list, new PanelObjects.Item("SP1", m.Stories[1].Name, [[0, 0], [6000, 0], [6000, 4000], [0, 4000]], "", 0));
        file.Write(to);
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
        yield return ("panel objects: a slab panel's record as SAFE 16 kept it is read field by field", () =>
        {
            // The first of the 16 in a SAFE 16.02 file: panel 1, a square of 1 m, with one area and two joints of the mesh in it.
            var r = RecordLayouts.Shipped("ETABS").ReadRecord(Convert.FromHexString("010D535F50616E656C4F626A65637402000000013101000000010000000400000001040000000000000000000000000000000000F03F000000000000F03F0000000000000000010400000000000000000000000000000000000000000000000000F03F000000000000F03F0100000001010000000D00000002000000010200000008000000090000000101"));
            string Of(string name) => string.Join(",", r.Field(name)!.Items!.Select(v => v.Kind == Kind.Double ? v.Double : v.Number));
            Check(r.Class == "S_PanelObject" && r.Field("Name")!.Text == "1" && r.Field("Story")!.Number == 1 && r.Field("NumPoints")!.Number == 4, "its name, story and corners");
            Check(Of("X") == "0,1,1,0" && Of("Y") == "0,0,1,1" && Of("Areas") == "13" && Of("Joints") == "8,9" && r.Field("On2")!.Number == 1, Of("X") + " / " + Of("Y") + " / " + Of("Areas") + " / " + Of("Joints"));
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
        yield return ("panel objects: slab panels and support lines go to the .e2k as comments, and a model with none is written as before", () =>
        {
            static string Text(StructuralModel m) => string.Join("\n", E2kWriter.Write(m).Split('\n').Skip(1));
            var m = Templates.ConcreteFrame("Kept", [6, 6], [4], 2, 3);
            var without = Text(m);
            Panels(m);
            var with = Text(m);
            var lines = with.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
            Check(lines.Contains("$ CSI ProMax slab_panel \"SP \"\"1\" \"Story1\" 0 0 6.25 0 6.25 4 0 4") && lines.Contains("$ CSI ProMax support_line \"SL1\" \"Story2\" 0 0 12 0"), "the two lines: " + string.Join(" / ", lines.Where(l => l.Contains("CSI ProMax"))));
            var plain = without.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToList();
            Check(lines.Where(l => l.Length > 0 && !l.StartsWith("$ CSI ProMax ")).SequenceEqual(plain), "nothing else of the text changed");
            var back = E2kReader.Read("$ File x saved\n" + with);
            Check(Kept(back) == Kept(m) && Kept(m).Contains("6.25"), Kept(back) + " / " + Kept(m));
            Check(!back.Passthrough.Exists(p => p.Heading.Contains("CSI ProMax")) && Text(back) == with, "written once, the same again");
            PanelObjects.Delete(m, PanelObjects.Of("slab_panel"), "SP \"1"); PanelObjects.Delete(m, PanelObjects.Of("support_line"), "SL1");
            Check(Text(m) == without, "a model with none is written as before");
            Check(!PanelsKept.TakeLine(m, "CSI ProMax slab_panel \"A\" \"Nowhere\" 0 0 1 0 1 1") && !PanelsKept.TakeLine(m, "CSI ProMax slab_panel \"A\" \"Story1\" 0 0 x 0"), "a line that can't be read is left out");
        });
        yield return ("panel objects: slab panels and support lines are kept in a file beside the program's own, which goes with the last of them", () =>
        {
            var path = Temp();
            try
            {
                var m = Templates.ConcreteFrame("Kept", [6, 6], [4], 2, 3);
                Check(!PanelsKept.Changed(m, path) && PanelsKept.Said(m, path) == "", "a model with none has no file and no word at a save");
                PanelsKept.Write(m, path);
                Check(!File.Exists(PanelsKept.FileFor(path)), "a file for nothing");
                Panels(m);
                Check(PanelsKept.Changed(m, path), "drawn ones are a change");
                PanelsKept.Write(m, path);
                var back = Templates.ConcreteFrame("Kept", [6, 6], [4], 2, 3);
                Check(PanelsKept.Read(back, path) == "" && Kept(back) == Kept(m) && !PanelsKept.Changed(back, path), "read back: " + Kept(back));
                Check(PanelsKept.Said(m, path) is var said && said.Contains("slab panel SP \"1; support line SL1") && said.Contains("could stop it opening the whole model") && said.Contains(".panels.json"), said);
                Check(PanelsKept.Read(Templates.ConcreteFrame("Kept", [6, 6], [4], 1, 3), path).Contains("SL1"), "one whose story is gone is named");
                File.WriteAllText(PanelsKept.FileFor(path), "{");
                Check(PanelsKept.Read(back, path).Contains("could not be read"), "a broken file is said");
                PanelsKept.Write(new StructuralModel(), path);
                Check(!File.Exists(PanelsKept.FileFor(path)), "the file goes with the last of them");
            }
            finally { File.Delete(PanelsKept.FileFor(path)); }
        });
        yield return ("panel objects: a slab panel goes through ETABS's own table and is read back; refusals and support lines are named", () =>
        {
            var m = Templates.ConcreteFrame("Kept", [6, 6], [4], 2, 3);
            Panels(m);
            foreach (var (listed, takes, keeps) in new[] { (true, true, true), (true, true, false), (true, false, false), (false, false, false) })
            {
                var memory = new MemoryEtabs();
                if (listed) memory.ResultTables[PanelsKept.PanelTable] = new(PanelTables.Fields, []);
                var link = new SafeMemory(memory, new PanelTables(memory, takes, keeps), CsiProgram.Etabs);
                var (done, refused) = SlabTables.PutPanels(link, m);
                var said = string.Join(" / ", refused);
                Check(said.Contains("no table for support lines") && said.Contains("SL1"), "the support line: " + said);
                Check(done.SequenceEqual(keeps ? ["SP \"1"] : []) && refused.Count == (keeps ? 1 : 2), $"{listed} {takes} {keeps}: {string.Join(",", done)}; {said}");
                if (keeps) Check(memory.ResultTables[PanelsKept.PanelTable].Rows.Select(r => string.Join("|", r)).SequenceEqual(["SP \"1|Story1|1|0|0|4", "SP \"1|Story1|2|6.25|0|", "SP \"1|Story1|3|6.25|4|", "SP \"1|Story1|4|0|4|"]), "the rows");
                else Check(said.Contains(!listed ? "does not list" : takes ? "does not show it" : "did not take"), said);
            }
            Check(SlabTables.PutPanels(new SafeMemory(new MemoryEtabs(), new object(), CsiProgram.Etabs), new StructuralModel()) is { Done.Count: 0, Refused.Count: 0 }, "a model with none sends nothing");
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
                yield return ($"panel objects: {ga} opened as the Engine opens it holds its gauges, and a save back takes none out", () =>
                {
                    var own = CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(At($"{ga}.EDB"))!.Model;
                    Check(Said(own) == Said(EdbSave.Open(At($"{ga}.EDB"))), Said(own));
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
            yield return ("panel objects: slab panels and support lines saved with GA1.EDB leave its bytes alone, come back, and go to a Save As; its gauges stay", () =>
            {
                var folder = Directory.CreateTempSubdirectory("cpm-panels-").FullName;
                try
                {
                    var (path, other) = (Path.Combine(folder, "a.EDB"), Path.Combine(folder, "b.EDB"));
                    File.Copy(At("GA1.EDB"), path);
                    var bytes = File.ReadAllBytes(path);
                    OfflineEtabs Open(string from) { var e = new OfflineEtabs(); e.Replace((ProgramModelOpen.ReadItself(from) ?? throw new Exception("not read")).Model, ""); return e; }
                    var link = Open(path);
                    var gauges = Said(link.Model);
                    Check(gauges.Contains("QG1"), "the gauges are not in the model the Engine opens: " + gauges);
                    Check((link.SaveIntoOpenedFile() ?? "").EndsWith("nothing to save", StringComparison.Ordinal) && Directory.GetFiles(folder).Length == 1, "an untouched save: " + link.LastSave);
                    var story = link.Model.Stories[1].Name;
                    PanelObjects.Set(link.Model, PanelObjects.Of("slab_panel"), "SP1", story, [[0, 0], [6000, 0], [6000, 4000]], "", 0);
                    PanelObjects.Set(link.Model, PanelObjects.Of("support_line"), "SL1", story, [[0, 0], [6000, 0]], "", 0);
                    var said = link.SaveIntoOpenedFile() ?? "";
                    Check(said.Contains("slab panel SP1; support line SL1") && said.Contains("could stop it opening the whole model"), said);
                    Check(File.ReadAllBytes(path).SequenceEqual(bytes), "the .EDB itself changed");
                    Check(Kept(link.ForText()) == Kept(link.Model) && Kept(link.ForText()).Contains("SP1"), "the .e2k exported from it lost them: " + Kept(link.ForText()));
                    var back = Open(path);
                    Check(Kept(back.Model) == Kept(link.Model) && Kept(back.Model).Contains("SL1") && Said(back.Model) == gauges, Kept(back.Model));
                    Check((back.SaveIntoOpenedFile() ?? "").Contains("nothing to save", StringComparison.Ordinal), "a second save: " + back.LastSave);
                    back.SaveAsProgramFile(other);
                    Check(Directory.GetFiles(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal).SequenceEqual(["a.EDB", "a.EDB.panels.json", "b.EDB", "b.EDB.panels.json"]), string.Join(", ", Directory.GetFiles(folder).Select(Path.GetFileName)));
                    Check(Kept(Open(other).Model) == Kept(link.Model), "the Save As has them");
                    PanelObjects.Delete(link.Model, PanelObjects.Of("slab_panel"), "SP1"); PanelObjects.Delete(link.Model, PanelObjects.Of("support_line"), "SL1");
                    link.SaveIntoOpenedFile();
                    Check(!File.Exists(PanelsKept.FileFor(path)) && File.ReadAllBytes(path).SequenceEqual(bytes), "deleted, their file is gone and the .EDB is as it was");
                }
                finally { Directory.Delete(folder, true); }
            });
            yield return ("panel objects: in a file that holds a slab panel's own record, slab panels are read, drawn, changed and deleted in it; support lines stay beside it", () =>
            {
                var folder = Directory.CreateTempSubdirectory("cpm-panels-").FullName;
                try
                {
                    var path = Path.Combine(folder, "a.EDB");
                    TryFile(At("GA1.EDB"), path, 7);
                    OfflineEtabs Open() { var e = new OfflineEtabs(); e.Replace((ProgramModelOpen.ReadItself(path) ?? throw new Exception("not read")).Model, ""); return e; }
                    var link = Open();
                    var (panel, line) = (PanelObjects.Of("slab_panel"), PanelObjects.Of("support_line"));
                    var gauges = Said(link.Model);
                    Check(PanelObjects.All(link.Model, panel) is [{ Name: "SP1", Points.Count: 4 } first] && first.Story == link.Model.Stories[1].Name && first.Points[2] is [6000, 4000, 3000], "read from the file: " + Kept(link.Model));
                    Check((link.SaveIntoOpenedFile() ?? "").EndsWith("nothing to save", StringComparison.Ordinal) && Directory.GetFiles(folder).Length == 1, "an untouched save: " + link.LastSave);
                    PanelObjects.Set(link.Model, panel, "SP1", link.Model.Stories[1].Name, [[0, 0], [3000, 0], [3000, 4000]], "", 0);
                    PanelObjects.Set(link.Model, panel, "SP2", link.Model.Stories[2].Name, [[0, 0], [6000, 0], [6000, 2000], [0, 2000]], "", 0);
                    PanelObjects.Set(link.Model, line, "SL1", link.Model.Stories[1].Name, [[0, 0], [6000, 0]], "", 0);
                    var said = link.SaveIntoOpenedFile() ?? "";
                    Check(said.Contains("Not proven") && said.Contains("SP2") && said.Contains("Not in a.EDB itself: support line SL1."), said);
                    var beside = File.ReadAllText(PanelsKept.FileFor(path));
                    Check(beside.Contains("SL1") && !beside.Contains("SP2"), beside);
                    var back = Open();
                    Check(Kept(back.Model) == Kept(link.Model) && Said(back.Model) == gauges, Kept(back.Model) + " / " + Kept(link.Model));
                    var records = ProgramModel.Open(ProgramFile.Read(path)).Section(4).Items![7].Items!;
                    Check(records.Select(r => r.Field("Story")!.Number).SequenceEqual([2, 1]), "stories counted from the top");
                    // A story put in at the top, and one taken out with the panel on it.
                    Run(back, "define_stories", """{"stories":[{"name":"Story1","height":3000,"was":"Story1"},{"name":"Story2","height":3000,"was":"Story2"},{"name":"Story3","height":3000}]}""");
                    said = back.SaveIntoOpenedFile() ?? "";
                    Check(Kept(Open().Model) == Kept(link.Model), "a story added: " + said + " " + Kept(Open().Model));
                    PanelObjects.Delete(back.Model, panel, "SP1"); PanelObjects.Delete(back.Model, line, "SL1");
                    back.SaveIntoOpenedFile();
                    Check(Kept(Open().Model) == Kept(back.Model) && !Kept(back.Model).Contains("SP1") && !File.Exists(PanelsKept.FileFor(path)), "deleted: " + Kept(Open().Model));
                    var whole = RecordCoverage.Check(ProgramFile.Read(path), RecordLayouts.Shipped("ETABS")).Where(r => !r.Same).ToList();
                    Check(whole.Count == 0, "the file does not read back whole");
                }
                finally { Directory.Delete(folder, true); }
            });
            if (Environment.GetEnvironmentVariable("CPM_PANEL_TRY_OUT") is { Length: > 0 } tries)
                yield return ("panel objects: files to try a slab panel's record in ETABS with", () =>
                {
                    Directory.CreateDirectory(tries);
                    TryFile(At("GA1.EDB"), Path.Combine(tries, "GA6-list8.EDB"), 7);
                    TryFile(At("GA1.EDB"), Path.Combine(tries, "GA6-list9.EDB"), 8);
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

/// <summary>ETABS's table calls for Slab Panel Geometry: takes the rows or not, and shows them afterwards or not.</summary>
public sealed class PanelTables(MemoryEtabs memory, bool takes, bool keeps)
{
    public static readonly string[] Fields = ["SlabPanel", "Story", "PointNum", "GlobalX", "GlobalY", "NumPoints"];
    TableData? _staged;
    public PanelTables DatabaseTables => this;
    public int GetTableForEditingArray(string key, string group, ref int version, ref string[] fields, ref int records, ref string[] data) { fields = Fields; records = 0; data = []; return 0; }
    public int SetTableForEditingArray(string key, ref int version, ref string[] fields, int records, ref string[] data) { _staged = new(fields.ToArray(), data.Chunk(fields.Length).ToList()); return 0; }
    public int ApplyEditedTables(bool fill, ref int fatal, ref int errors, ref int warnings, ref int info, ref string log)
    {
        if (!takes) { log = ""; return 1; }
        if (keeps) memory.ResultTables[PanelsKept.PanelTable] = _staged!;
        return 0;
    }
    public int CancelTableEditing() => 0;
}
