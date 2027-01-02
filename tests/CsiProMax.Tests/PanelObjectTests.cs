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

    static StructuralModel Framed() => Templates.ConcreteFrame("Kept", [6, 6], [4], 2, 3);

    /// <summary>A slab panel, with a quote in its name, and a support line.</summary>
    static void Panels(StructuralModel m)
    {
        PanelObjects.Set(m, PanelObjects.Of("slab_panel"), "SP \"1", "Story1", [[0, 0], [6.25, 0], [6.25, 4], [0, 4]], "", 0);
        PanelObjects.Set(m, PanelObjects.Of("support_line"), "SL1", "Story2", [[0, 0], [12, 0]], "", 0);
    }

    static string Kept(StructuralModel m) => string.Join("; ", new[] { "slab_panel", "support_line" }.SelectMany(k => PanelObjects.All(m, PanelObjects.Of(k)))
        .Select(o => $"{o.Name} {o.Story} " + string.Join(" ", o.Points.Select(p => $"{p[0]:0.###},{p[1]:0.###},{p[2]:0.###}"))));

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
            Check(PanelObjects.All(link.Model, PanelObjects.Of("slab_panel")) is [{ Name: "1" } sp] && sp.Points.Count == 4 && sp.Points.All(p => p[2] == z), "the slab panel lies on its story");
            Check(Refusal(link, "draw_panel_object", $$"""{"kind":"quad_gauge","story":"{{story}}","points":[[0,0,0],[0,0,3]]}""")!.Contains("has 4 points"), "a quad gauge has four joints");
            Check(Run(link, "extra_definitions", "{}").GetProperty("panel_objects").GetArrayLength() == 3, "all three listed");
            Run(link, "draw_panel_object", """{"kind":"slab_panel","name":"1","delete":true}""");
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
        yield return ("panel objects: a support line's layer is A, B or Other, stays when the line is moved, and is kept in the .e2k comment and beside a file", () =>
        {
            var m = Framed(); Panels(m); var kind = PanelObjects.Of("support_line");
            Check(PanelObjects.All(m, kind)[0].Layer == "A" && !PanelsKept.Lines(m).Any(l => l.Contains("LAYER")), "a new one is on A");
            PanelObjects.Set(m, kind, "SL1", "Story2", [[0, 0], [12, 0]], "", 0, "b");
            PanelObjects.Set(m, kind, "SL1", "Story2", [[0, 0], [9, 0]], "", 0);
            Check(PanelObjects.All(m, kind)[0].Layer == "B", "moved, on B still");
            var line = PanelsKept.Lines(m).First(l => l.Contains("support_line"));
            var back = Framed(); Panels(back); PanelObjects.Delete(back, kind, "SL1");
            Check(line.EndsWith(" 0 0 9 0 LAYER B", StringComparison.Ordinal) && PanelsKept.TakeLine(back, line[2..]) && PanelObjects.All(back, kind)[0].Layer == "B", line);
            var path = Path.Combine(Path.GetTempPath(), $"cpm-layer-{Guid.NewGuid():N}.FDB");
            try
            {
                PanelsKept.Write(m, path);
                back = Framed(); Panels(back); // as SAFE's file gives it: the line, no layer
                PanelsKept.Read(back, path, new HashSet<string> { "slab_panel", "support_line" });
                Check(PanelObjects.All(back, kind)[0].Layer == "B", "beside SAFE's file");
            }
            finally { File.Delete(PanelsKept.FileFor(path)); }
            try { PanelObjects.Set(m, kind, "SL1", "Story2", [[0, 0], [9, 0]], "", 0, "C"); Check(false, "layer C taken"); } catch (ArgumentException) { }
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
        yield return ("panel objects: an exported .e2k has ETABS's own SLABPANEL and SUPPORTLINE lines, once, and a comparison's text has not", () =>
        {
            var m = Templates.ConcreteFrame("Kept", [6, 6], [4], 2, 3);
            PanelObjects.Set(m, PanelObjects.Of("slab_panel"), "1", "Story1", [[0, 0], [6, 0], [6, 4], [0, 4]], "", 0);
            PanelObjects.Set(m, PanelObjects.Of("support_line"), "1", "Story2", [[0, 0], [6, 0], [12, 0]], "", 0);
            var left = new List<string>();
            var text = E2kWriter.Write(m, null, left);
            string Point(double x, double y) => m.Points.First(p => p.X == x && p.Y == y).Name;
            var panel = $"  SLABPANEL \"1\"  \"Story1\"  \"{Point(0, 0)}\"  \"{Point(6, 0)}\"  \"{Point(6, 4)}\"  \"{Point(0, 4)}\"";
            Check(text.Contains("$ SLAB PANEL CONNECTIVITIES\r\n" + panel) && text.Contains("$ SUPPORT LINE CONNECTIVITIES\r\n  SUPPORTLINE \"1\"  \"Story2\""), text);
            Check(text.IndexOf("SLAB PANEL CONN", StringComparison.Ordinal) > text.IndexOf("$ AREA CONN", StringComparison.Ordinal) && text.IndexOf("SUPPORT LINE CONN", StringComparison.Ordinal) < text.IndexOf("$ POINT ASSIGNS", StringComparison.Ordinal), "not where ETABS writes them");
            Check(left.Any(l => l.StartsWith("support line 1 on Story2", StringComparison.Ordinal)), string.Join("; ", left));
            var back = E2kReader.Read(text);
            Check(Kept(back) == Kept(m) && !back.Passthrough.Exists(p => p.Heading.Contains("PANEL CONN") || p.Heading.Contains("SUPPORT LINE")), "read back twice");
            Check(E2kWriter.Write(back, null, []).Split("SLABPANEL").Length == 2 && !E2kWriter.Write(m).Contains("SLABPANEL"), "twice in the text, or in a comparison's");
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
                Check(PanelsKept.Said(m, path) is var said && said.Contains("Not in") && said.Contains("slab panel SP \"1; support line SL1") && said.Contains(".panels.json"), said);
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
        // F13-0.EDB, ETABS 23.2's save of 2026-12-31, holds a line gauge drawn with no property.
        if (Environment.GetEnvironmentVariable("CPM_STORY_KEEP") is { Length: > 0 } forms && File.Exists(Path.Combine(forms, "F13-0.EDB")))
            yield return ("panel objects: a line gauge with no property drawn in the Engine gives ETABS's own record", () =>
            {
                var (own, none, again) = (Path.Combine(forms, "F13-0.EDB"), Temp(), Temp());
                try
                {
                    var m = EdbSave.Open(own);
                    var kind = PanelObjects.Of("line_gauge");
                    var g = PanelObjects.All(m, kind).Single();
                    Check(g.Property == "", g.Property);
                    PanelObjects.Delete(m, kind, g.Name);
                    Check(EdbSave.Save(own, m, none) is { Written: true, Refused.Count: 0 }, "taken off");
                    var back = EdbSave.Open(none);
                    Check(PanelObjects.All(back, kind).Count == 0, "still there");
                    PanelObjects.Set(back, kind, g.Name, g.Story, g.Points, "", g.Angle);
                    var r = EdbSave.Save(none, back, again);
                    Check(r.Written && !r.Edits.Any(e => e.EndsWith(EdbSave.NotProvenMark, StringComparison.Ordinal)), string.Join("; ", r.Refused.Concat(r.Edits)));
                    var (a, b) = (Records(again), Records(own));
                    Check(a == b, a + "\n / \n" + b);
                }
                finally { File.Delete(none); File.Delete(again); }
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
            yield return ("panel objects: slab panels and support lines go into the .EDB itself as ETABS keeps them, with no file beside it", () =>
            {
                var folder = Directory.CreateTempSubdirectory("cpm-panels-").FullName;
                try
                {
                    var (path, other) = (Path.Combine(folder, "a.EDB"), Path.Combine(folder, "b.EDB"));
                    File.Copy(At("GA1.EDB"), path);
                    var bytes = File.ReadAllBytes(path);
                    var plain = ProgramFile.Read(path).Data;
                    OfflineEtabs Open(string from) { var e = new OfflineEtabs(); e.Replace((ProgramModelOpen.ReadItself(from) ?? throw new Exception("not read")).Model, ""); return e; }
                    string Files() => string.Join(", ", Directory.GetFiles(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal));
                    List<Value> List(string from, int at) => ProgramModel.Open(from).Section(4).Items![at].Items ?? [];
                    var (panel, line) = (PanelObjects.Of("slab_panel"), PanelObjects.Of("support_line"));
                    var link = Open(path);
                    var gauges = Said(link.Model);
                    Check(gauges.Contains("QG1"), "the gauges are not in the model the Engine opens: " + gauges);
                    Check((link.SaveIntoOpenedFile() ?? "").EndsWith("nothing to save", StringComparison.Ordinal) && Files() == "a.EDB" && File.ReadAllBytes(path).SequenceEqual(bytes), "an untouched save: " + link.LastSave);
                    PanelObjects.Set(link.Model, panel, "SP1", link.Model.Stories[1].Name, [[0, 0], [3000, 0], [3000, 4000]], "", 0);
                    PanelObjects.Set(link.Model, panel, "SP2", link.Model.Stories[2].Name, [[0, 0], [6000, 0], [6000, 2000], [0, 2000]], "", 0);
                    PanelObjects.Set(link.Model, line, "SL1", link.Model.Stories[1].Name, [[0, 0], [6000, 0]], "", 0);
                    var said = link.SaveIntoOpenedFile() ?? "";
                    Check(!said.Contains("Not proven") && !said.Contains("guess"), said);
                    Check(Files() == "a.EDB", Files());
                    Check(List(path, 7).Select(r => $"{r.Class}@{r.Format} {r.Field("Name")!.Text} {r.Field("NumPoints")!.Number}").SequenceEqual(["Slab Panel@3 SP1 3", "Slab Panel@3 SP2 4"])
                        && List(path, 8) is [{ Class: "Support Line", Format: 4 } sl] && sl.Field("Corners")!.Items!.Count == 2, "ETABS's own records, on joints of the model");
                    Check(Kept(link.ForText()) == Kept(link.Model), "the .e2k exported from it lost them: " + Kept(link.ForText()));
                    var back = Open(path);
                    Check(Kept(back.Model) == Kept(link.Model) && Said(back.Model) == gauges, Kept(back.Model));
                    Check((back.SaveIntoOpenedFile() ?? "").Contains("nothing to save", StringComparison.Ordinal), "a second save: " + back.LastSave);
                    back.SaveAsProgramFile(other);
                    Check(Files() == "a.EDB, b.EDB", Files());
                    Check(Kept(Open(other).Model) == Kept(link.Model), "the Save As has them");
                    // A run's copy has them, as ETABS's own file would, changed since it was saved or not.
                    var run = Path.Combine(folder, "run.EDB");
                    Check(EngineRun.SeedCopy(other, run) == run && Kept(EdbSave.Open(run)) == Kept(link.Model), "the run's copy of an unchanged model");
                    var again = Open(other);
                    PanelObjects.Set(again.Model, line, "SL2", again.Model.Stories[1].Name, [[0, 4000], [6000, 4000]], "", 0);
                    Check(EngineRun.EditIntoCopy(CsiProgram.Etabs, other, again.Model, run).Path == run && Kept(EdbSave.Open(run)) == Kept(again.Model) && Said(EdbSave.Open(run)) == gauges, "the run's copy of a changed one");
                    File.Delete(run);
                    // A story put in at the top.
                    Run(again, "define_stories", """{"stories":[{"name":"Story1","height":3000,"was":"Story1"},{"name":"Story2","height":3000,"was":"Story2"},{"name":"Story3","height":3000}]}""");
                    said = again.SaveIntoOpenedFile() ?? "";
                    Check(Kept(Open(other).Model) == Kept(again.Model) && Kept(again.Model).Contains("SL2"), "a story added: " + said);
                    var whole = RecordCoverage.Check(ProgramFile.Read(other), RecordLayouts.Shipped("ETABS")).Where(r => !r.Same).ToList();
                    Check(whole.Count == 0, "the file does not read back whole");
                    foreach (var name in new[] { "SP1", "SP2" }) PanelObjects.Delete(link.Model, panel, name);
                    PanelObjects.Delete(link.Model, line, "SL1");
                    said = link.SaveIntoOpenedFile() ?? "";
                    Check(Files() == "a.EDB, b.EDB" && List(path, 7).Count + List(path, 8).Count == 0 && ProgramFile.Read(path).Data.Length == plain.Length && !said.Contains("guess"), "all deleted: " + said + " " + Files());
                }
                finally { Directory.Delete(folder, true); }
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
        yield return ("steel connections: read from the records the program keeps in its saved model, each once, empty places left out", () =>
        {
            var bytes = new List<byte>();
            void T(string t) { bytes.Add((byte)t.Length); bytes.AddRange(System.Text.Encoding.ASCII.GetBytes(t)); }
            void I(params int[] n) { foreach (var v in n) bytes.AddRange(BitConverter.GetBytes(v)); }
            void D(params double[] n) { foreach (var v in n) bytes.AddRange(BitConverter.GetBytes(v)); }
            void One(string kind, int[] numbers, string name, string design, double ratio, string prefs, string block)
            {
                T("CSI.SteelConnectionDesigner." + kind); I(numbers); T(name); T("L2"); T(design); T("Bolted"); bytes.AddRange([1, 1]); T("AutoDepth"); D(250, 750); I(1); D(ratio, 0);
                T("CSI.SteelConnectionDesigner." + prefs); I(4, 3, 4); T("pBeamBeamSubGE8LE10"); T(block); I(1); T("M32"); I(0);
                T("CSI.SteelConnectionDesigner.cBoltProperty"); I(1, 1);
            }
            bytes.AddRange([0, 0, 1]);
            One("cBeamBeamGeneralConnection", [3, 1, 6], "B11-CI", "Shear", 0.527811, "cBeamBeamPreferences", "Vertical Plate (Partial Depth)");
            T("CSI.SteelConnectionDesigner.cConnectionBase");
            One("cBeamColumnMomentConnection", [2, 1, 1, 6], "B8-CJ", "Moment", 1.25, "cBeamColumnMomentWeakPrefs", "Beam Column Moment Minor Axis");
            One("cBeamBeamGeneralConnection", [3, 1, 6], "B11-CI", "Shear", 0.527811, "cBeamBeamPreferences", "Vertical Plate (Partial Depth)");
            var read = ConnectionResults.ReadSection(bytes.ToArray());
            Check(read.SequenceEqual([new("B11-CI", "L2", "Beam-Beam", "Shear", "Bolted", "Vertical Plate (Partial Depth)", "M32", 0.527811), new("B8-CJ", "L2", "Beam-Column", "Moment", "Bolted", "Beam Column Moment Minor Axis", "M32", 1.25)]), string.Join("; ", read));
            Check(read[1] is { Member: "B8", End: "J" }, "the beam and its end");
        });
        yield return ("steel connections: a model saved just now is waited for while the program still writes it, and the file of before is not taken", () =>
        {
            // ETABS 23.2 answers the save before its file can be read (four runs on the PC, 2026-12-31): the run read no connection of files that held them all.
            byte[] Model(params string[] names)
            {
                var part = new List<byte> { 0, 0, 1 };
                void T(string t) { part.Add((byte)t.Length); part.AddRange(System.Text.Encoding.ASCII.GetBytes(t)); }
                void I(params int[] n) { foreach (var v in n) part.AddRange(BitConverter.GetBytes(v)); }
                foreach (var name in names)
                {
                    T("CSI.SteelConnectionDesigner.cBeamBeamGeneralConnection"); I(1, 1, 4); T(name); T("L2"); T("Shear"); T("Bolted"); part.AddRange([1, 1]); T("AutoDepth");
                    part.AddRange(BitConverter.GetBytes(250d)); part.AddRange(BitConverter.GetBytes(750d)); I(1); part.AddRange(BitConverter.GetBytes(0.5)); part.AddRange(BitConverter.GetBytes(0d));
                    T("CSI.SteelConnectionDesigner.cPreferences"); I(4, 3, 4); T("Template"); T("Block"); I(1); T("M32");
                }
                return part.ToArray();
            }
            List<ConnectionResult> Own(string p) { using var f = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); var b = new byte[f.Length]; f.ReadExactly(b); return b.Length < 3 ? throw new InvalidDataException("half a file") : ConnectionResults.ReadSection(b); }
            var path = Temp();
            File.WriteAllBytes(path, Model("B1-CI"));
            var before = File.GetLastWriteTimeUtc(path);
            var writes = Task.Run(() =>
            {
                Thread.Sleep(400);
                using (var f = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None)) { Thread.Sleep(500); f.Write(Model("B2-CI", "B3-CJ")); }
            });
            var read = ConnectionResults.ReadSaved(path, before, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(20), read: Own);
            writes.Wait();
            Check(read.Select(r => r.Name).SequenceEqual(["B2-CI", "B3-CJ"]), string.Join(", ", read.Select(r => r.Name)));
            File.WriteAllBytes(path, Model());
            Check(ConnectionResults.ReadSaved(path, before, TimeSpan.FromMilliseconds(300), TimeSpan.FromSeconds(20), read: Own).Count == 0, "a finished file with none has none");
            var said = "";
            try { ConnectionResults.ReadSaved(path, File.GetLastWriteTimeUtc(path), TimeSpan.Zero, TimeSpan.FromMilliseconds(300), read: Own); } catch (IOException ex) { said = ex.Message; }
            Check(said.Contains("was not written again", StringComparison.Ordinal), "a save that never came is said: " + said);
        });
        // The saves of ETABS Ultimate 23.2 of 2026-12-30 (one-check/results: ULT with a slab panel, a support line, slab rebar and strips, DSL with
        // the design settings), not in the public repo. CPM_ETABS_ULT is that results folder.
        if (Environment.GetEnvironmentVariable("CPM_ETABS_ULT") is { Length: > 0 } ultimate && Directory.Exists(Path.Combine(ultimate, "ULT")))
        {
            yield return ("panel objects: ETABS Ultimate's own files are read whole and written back byte for byte", () =>
            {
                foreach (var f in new[] { "ULT", "DSL/DL1", "DSL/DL2", "SCREEN" }.Select(d => Path.Combine(ultimate, d)).Where(Directory.Exists).SelectMany(d => Directory.GetFiles(d, "*.EDB")))
                {
                    var whole = RecordCoverage.Check(ProgramFile.Read(f), RecordLayouts.Shipped("ETABS")).Where(r => !r.Same).ToList();
                    Check(whole.Count == 0, $"{Path.GetFileName(f)} does not read back whole");
                    var own = CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(f)!.Model;
                    var r = EdbSave.Save(f, own, Temp());
                    // What an earlier version kept in the log (concrete shell overwrites, combinations' design types, bracing) goes into its own place at the next save.
                    var moved = r.Edits.Any(e => e.Contains("concrete shell design overwrites", StringComparison.Ordinal));
                    Check(r.Refused.Count == 0 && r.Edits.All(e => moved && (e.Contains("concrete shell design overwrites", StringComparison.Ordinal) || e.StartsWith("comments and log", StringComparison.Ordinal) || e.StartsWith("combination CPM-U", StringComparison.Ordinal) || e.Contains("Steel Frame Lateral Bracing", StringComparison.Ordinal) || e.StartsWith("results cleared", StringComparison.Ordinal))), $"{Path.GetFileName(f)} untouched: {string.Join("; ", r.Refused.Concat(r.Edits))}");
                }
            });
            // One model saved before and after its steel connection design (ETABS 23.2, 2026-12-31): a model saved after its steel design did not open before.
            var designed = Path.Combine(ultimate, "CONN", "saves", "conn-after.EDB");
            if (File.Exists(designed))
                yield return ("steel connections: ETABS's own model saved after the design is read whole, written back, and its 48 connections go into the results", () =>
                {
                    foreach (var f in new[] { designed, designed.Replace("after", "before") })
                    {
                        var whole = RecordCoverage.Check(ProgramFile.Read(f), RecordLayouts.Shipped("ETABS")).Where(r => !r.Same).ToList();
                        Check(whole.Count == 0, $"{Path.GetFileName(f)} does not read back whole");
                        var r = EdbSave.Save(f, CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(f)!.Model, Temp());
                        Check(r.Refused.Count == 0, string.Join("; ", r.Refused));
                    }
                    Check(ConnectionResults.Read(designed.Replace("after", "before")).Count == 0, "none before the design");
                    var steel = new System.Text.Json.Nodes.JsonObject { ["Steel Frame Design Summary - AISC 360-16"] = System.Text.Json.Nodes.JsonNode.Parse("""{"fields":["Story","Label","UniqueName"],"rows":[["L2","B8","77"]]}"""), ["Frame Assignments - Summary"] = System.Text.Json.Nodes.JsonNode.Parse("""{"fields":["Story","Label","UniqueName"],"rows":[["L2","B10","43"]]}""") };
                    var content = new System.Text.Json.Nodes.JsonObject { ["tables"] = steel, ["manifest"] = new System.Text.Json.Nodes.JsonObject() };
                    var name = CsiProMax.Assistant.Tools.Pack.AddConnectionsAfterRun(CsiProgram.Etabs, designed, content).Single();
                    var rows = steel[name]!["rows"]!.AsArray();
                    Check(rows.Count == 48 && rows.Any(x => x![3]!.ToString() == "B8-CI" && x[2]!.ToString() == "77" && x[10]!.ToString().StartsWith("19.93", StringComparison.Ordinal)), rows.Count + " " + rows[0]!.ToJsonString());
                    Check(rows.Any(x => x![3]!.ToString() == "B10-CI" && x[2]!.ToString() == "43"), "a beam that is in no steel design table has its own name too");
                    Check(content["manifest"]!["design"]!["connection"] is not null && content["manifest"]!["design"]!["not_proven"] is null, content["manifest"]!.ToJsonString());
                    // CSI's own AISC 360-22 examples designed by ETABS 23.2: the number kept is the largest D/C ratio in CSI's report of each.
                    foreach (var (n, connection, largest) in new[] { (1, "B4-CI", 0.680), (2, "B5-CI", 0.870), (3, "B3-CI", 0.848), (4, "B2-CI", 1.014) })
                        if (Path.Combine(ultimate, "CONN", "saves", $"ex22-{n}.EDB") is var example && File.Exists(example))
                            Check(ConnectionResults.Read(example).Where(c => !c.BasePlate).ToList() is [{ } one] && one.Name == connection && Math.Abs(one.Ratio - largest) < 0.0006, $"example {n}");
                    if (Path.Combine(ultimate, "CONN", "saves", "ex22-5.EDB") is var plate && File.Exists(plate))
                    {
                        Check(ConnectionResults.Read(plate) is [{ Name: "C26-BP", Member: "C26", BasePlate: true, Between: "Column-Footing", Ratio: > 0.9048 and < 0.905, PlateWidth: 21.7, PlateDepth: 21.2, PlateThickness: 2, ColumnWidth: 12.2, Bolts: "7.85 7.6 -18.75 1.25; -7.85 7.6 -18.75 1.25; 7.85 -7.6 -18.75 1.25; -7.85 -7.6 -18.75 1.25" }], "example 5's base plate: " + ConnectionResults.Read(plate).FirstOrDefault()?.Bolts);
                        content = new() { ["tables"] = new System.Text.Json.Nodes.JsonObject { ["Steel Frame Design Summary - AISC 360-22"] = new System.Text.Json.Nodes.JsonObject() }, ["manifest"] = new System.Text.Json.Nodes.JsonObject() };
                        CsiProMax.Assistant.Tools.Pack.AddConnectionsAfterRun(CsiProgram.Etabs, plate, content);
                        Check(content["manifest"]!["design"]!["not_proven"] is null && ((System.Text.Json.Nodes.JsonObject)content["tables"]!).Any(t => t.Key.Contains("Column Base Plates", StringComparison.Ordinal)), content["manifest"]!.ToJsonString());
                    }
                });
            if (File.Exists(Path.Combine(ultimate, "ul3", "V1-support-B.EDB")))
                yield return ("panel objects: ETABS's own two support lines of one name, on layers A and B, are both read, saved, moved and deleted", () =>
                {
                    var f = Path.Combine(ultimate, "ul3", "V1-support-B.EDB");
                    var kind = PanelObjects.Of("support_line");
                    StructuralModel Own(string path) => CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(path)!.Model;
                    string Names(StructuralModel m) => string.Join(",", PanelObjects.All(m, kind).Select(o => o.Name));
                    Check(Names(Own(f)) == "1,1 (2)", Names(Own(f)));
                    var ids = EdbObjectIds.OthersOfFile(f);
                    Check(ids["Support Line|1|layer"] == "Layer A" && ids["Support Line|1 (2)|layer"] == "Layer B" && ids["Support Line|1"] != ids["Support Line|1 (2)"], string.Join("; ", ids));
                    var same = EdbSave.Save(f, Own(f), Temp());
                    Check(same.Written && same.Refused.Count == 0, "unchanged: " + string.Join("; ", same.Refused));
                    foreach (var gone in new[] { "1", "1 (2)" })
                    {
                        var m = Own(f); var output = Temp();
                        PanelObjects.Delete(m, kind, gone);
                        var r = EdbSave.Save(f, m, output);
                        Check(r.Written && r.Refused.Count == 0 && Names(Own(output)) == (gone == "1" ? "1 (2)" : "1"), $"{gone} deleted: {string.Join("; ", r.Refused)} {Names(Own(output))}");
                        Check(EdbObjectIds.OthersOfFile(output).Values.Contains(gone == "1" ? "Layer B" : "Layer A"), "the other layer's went");
                    }
                    var moved = Own(f); var to = Temp(); var was = PanelObjects.All(moved, kind)[1];
                    PanelObjects.Set(moved, kind, was.Name, was.Story, [.. was.Points.Take(2)], "", 0);
                    var s2 = EdbSave.Save(f, moved, to);
                    Check(s2.Written && s2.Refused.Count == 0 && EdbObjectIds.OthersOfFile(to)["Support Line|1 (2)|layer"] == "Layer B", "moved: " + string.Join("; ", s2.Refused));
                });
            if (File.Exists(Path.Combine(ultimate, "ul3", "V1-support-A-only.EDB")))
                yield return ("panel objects: a support line drawn on layer B in the Engine is the record ETABS wrote for its own on B, and is moved to another layer and back", () =>
                {
                    var (start, drawn) = (Path.Combine(ultimate, "ul3", "V1-support-A-only.EDB"), Path.Combine(ultimate, "ul3", "V1-support-B.EDB"));
                    var kind = PanelObjects.Of("support_line");
                    var (m, own) = (EdbSave.Open(start), EdbSave.Open(drawn));
                    var theirs = PanelObjects.All(own, kind);
                    Check(theirs.Select(o => o.Layer).SequenceEqual(["A", "B"]), "read: " + string.Join(",", theirs.Select(o => o.Layer)));
                    PanelObjects.Set(m, kind, theirs[1].Name, theirs[1].Story, theirs[1].Points, "", 0, "B");
                    var output = Temp();
                    var r = EdbSave.Save(start, m, output);
                    Check(r.Written && r.Refused.Count == 0, string.Join("; ", r.Refused));
                    // Everything but the GUID and the name (ETABS calls both "1").
                    string Said(Value v) => v.Class + v.Text + (v.Items is null ? v.Number.ToString() : "[" + string.Join(" ", v.Items.Select(Said)) + "]");
                    string All(string f) => string.Join("\n", ProgramModel.Open(f).Section(4).Items![8].Items!.Select(o => string.Join(" ", o.Items!.Skip(2).Select(Said))));
                    Check(All(output) == All(drawn), All(output) + "\n/\n" + All(drawn));
                    foreach (var layer in new[] { "Other", "A", "B" })
                    {
                        m = EdbSave.Open(output);
                        PanelObjects.Set(m, kind, theirs[1].Name, theirs[1].Story, theirs[1].Points, "", 0, layer);
                        r = EdbSave.Save(output, m, output);
                        Check(r.Written && r.Refused.Count == 0 && PanelObjects.All(EdbSave.Open(output), kind)[1].Layer == layer, layer + ": " + string.Join("; ", r.Refused));
                    }
                    Check(All(output) == All(drawn), "back on B");
                });
            // Design settings of other codes set through ETABS's own API and named against its own tables (2026-12-31): three the Engine
            // had at a wrong place or by a wrong name.
            if (File.Exists(Path.Combine(ultimate, "PREFSOV.zip")))
                yield return ("panel objects: the design settings ETABS set for other codes are read as its own tables show them", () =>
                {
                    StructuralModel Read(string name)
                    {
                        var file = Temp();
                        using (var zip = System.IO.Compression.ZipFile.OpenRead(Path.Combine(ultimate, "PREFSOV.zip")))
                        using (var from = zip.GetEntry(name)!.Open())
                        using (var to = File.Create(file)) from.CopyTo(to);
                        try { return EdbSave.Open(file); } finally { File.Delete(file); }
                    }
                    string Preference(StructuralModel m, string table, string key) => ProgramForms.Values(m, table).First(v => v.Field.Key == key).Value;
                    var method = Preference(Read("API/EN1993_1_1_2022/EN1993_1_1_2022.EDB"), "Steel Frame Design Preferences - EN 1993-1-1-2022", "AnalysisMethod");
                    Check(method == "M0", "EN 1993-1-1:2022 analysis method " + method);
                    var least = Preference(Read("NEAR/N64/N64.EDB"), "Shear Wall Design Preferences - Eurocode 2-2004", "MinEcc");
                    Check(least == "No", "Eurocode 2-2004 walls' minimum eccentricity " + least);
                    var ntc = Read("API/Italian_NTC_2008/Italian_NTC_2008.EDB").LineAssigns.Where(a => a.Tables is not null).SelectMany(a => a.Tables!).Where(t => t.Key.Contains("Italian NTC")).SelectMany(t => t.Value).ToList();
                    Check(ntc.Any(r => r.GetValueOrDefault("SectClass") == "Class 2"), "Italian NTC section class");
                });
            if (File.Exists(Path.Combine(ultimate, "SCREEN", "design-engine-8.EDB")))
                yield return ("panel objects: a combination deleted goes out of ETABS's own concrete shell design request, and the later one follows", () =>
                {
                    var (source, output) = (Path.Combine(ultimate, "SCREEN", "design-engine-8.EDB"), Temp());
                    try
                    {
                        List<long> Places(string f) => ProgramModel.Open(f).Section(8).All("ConcreteShellDesignRequestData").SelectMany(d => d.Field("Combos")!.Items!).Select(c => c.Field("Combo")!.Number).ToList();
                        Check(Places(source).SequenceEqual([1L, 2L]), "ETABS's own");
                        var m = EdbSave.Open(source);
                        m.Combos.RemoveAll(c => c.Name == "CPM-U1");
                        var r = EdbSave.Save(source, m, output);
                        Check(r.Written && Places(output).SequenceEqual([1L]), string.Join("; ", r.Refused.Concat(r.Edits)) + " places " + string.Join(",", Places(output)));
                    }
                    finally { File.Delete(output); }
                });
            var strips = Path.Combine(ultimate, "..", "design-more", "strips.EDB");
            if (File.Exists(strips))
                yield return ("panel objects: a column copied in a file with design overwrites and no analysis is written, with none of its own", () =>
                {
                    var output = Temp();
                    try
                    {
                        var link = new OfflineEtabs();
                        link.Replace(ProgramModelOpen.ReadItself(strips)!.Model, "");
                        var column = link.Model.LineAssigns.First(a => a.Story == "L1" && link.Model.Line(a.Label)?.Kind == LineKind.Column && a.Section == "COL400");
                        var count = link.Model.LineAssigns.Count;
                        Run(link, "replicate_objects", $$"""{"objects":["{{column.Label}}@L1"],"mode":"linear","dx":0,"dy":20000,"number":1}""");
                        var r = EdbSave.Save(strips, link.Model, output);
                        Check(r.Written, string.Join("; ", r.Refused));
                        Check(EdbSave.Open(output).LineAssigns.Count == count + 1, "the column is not there");
                    }
                    finally { File.Delete(output); }
                });
            var made = Path.Combine(ultimate, "cg");
            if (File.Exists(Path.Combine(made, "CG-composite.EDB")))
                yield return ("panel objects: composite design groups, group All's too, are ETABS's own numbers in the file and its own words in the text", () =>
                {
                    string At(string name) => Path.Combine(made, "CG-" + name + ".EDB");
                    static string Uses(string f) => string.Join("; ", ProgramModel.Open(f).Section(7).All("Group").Select(g => $"{g.Field("Name")!.Text} {Math.Abs(g.Field("SteelDesign")!.Number)} {Math.Abs(g.Field("ConcreteDesign")!.Number)} {g.Field("CompositeDesign")!.Number}"));
                    static void Pick(StructuralModel m, string kind, string groups) => ProgramForms.SetPreferenceItems(m, kind, new Dictionary<string, string> { ["kept:Design Groups"] = groups });
                    foreach (var (from, to, steel, concrete, composite) in new[] { ("back", "composite", "", "", "CPM-G"), ("composite", "back", "", "", ""), ("back", "three", "CPM-G", "CPM-G", "CPM-G"), ("none", "form", "CPM-G", "CPM-G", "CPM-G"), ("back", "group-all", "", "", "All"), ("group-all", "back", "", "", "") })
                    {
                        var output = Temp();
                        try
                        {
                            var m = EdbSave.Open(At(from));
                            Pick(m, "steel", steel); Pick(m, "concrete", concrete); Pick(m, "composite", composite);
                            var r = EdbSave.Save(At(from), m, output);
                            Check(r is { Written: true, Refused.Count: 0 }, $"{from} to {to}: {string.Join("; ", r.Refused.Concat(r.Edits))}");
                            Check(Uses(output) == Uses(At(to)), $"{from} to {to}: {Uses(output)} / {Uses(At(to))}");
                            Check(DesignKept.Rows(EdbSave.Open(output)).Count == 0 && ProgramForms.PreferenceExtras(EdbSave.Open(output), "composite").GetValueOrDefault("Design Groups", "") == composite, $"{to}: read back");
                        }
                        finally { File.Delete(output); }
                    }
                    static List<string> Words(IEnumerable<string> lines) => [.. lines.Select(E2kText.Tokenize).Where(t => t.Count == 3 && t[0] == "GROUP").Select(t => string.Join(" ", t)).Order()];
                    foreach (var file in new[] { "back", "composite", "three", "form", "none" })
                        Check(Words(E2kWriter.Write(EdbSave.Open(At(file))).Split('\n')).SequenceEqual(Words(File.ReadLines(Path.ChangeExtension(At(file), ".e2k")))), "the text of " + file);
                    // A group an older version kept in the log alone is written into its record by the next save.
                    var (old, now) = (Temp(), Temp());
                    try
                    {
                        var file = ProgramModel.Open(At("back"));
                        new EdbEdits(file).SetLog([ProjectInformation.KeptLine + "[m]: Group Definitions | CPM-G | Composite = Yes"]);
                        file.Write(old);
                        var m = EdbSave.Open(old);
                        DesignKept.Read(m, old);
                        Check(ProgramForms.PreferenceExtras(m, "composite").GetValueOrDefault("Design Groups") == "CPM-G", "the log's group is not shown");
                        var r = EdbSave.Save(old, m, now);
                        Check(r.Written && Uses(now) == Uses(At("composite")) && !ProjectInformation.LogLines(EdbSave.Open(now)).Exists(l => l.StartsWith(ProjectInformation.KeptLine, StringComparison.Ordinal)), "from the log: " + Uses(now) + " " + string.Join("; ", r.Refused.Concat(r.Edits)));
                    }
                    finally { File.Delete(old); File.Delete(now); }
                });
            var screen = Path.Combine(ultimate, "SCREEN");
            if (File.Exists(Path.Combine(screen, "S5-two-requests.EDB")))
                yield return ("panel objects: concrete shell overwrites, multi-response design, design requests and slab design stories written by the Engine are ETABS's own records", () =>
                {
                    // Every value but the GUIDs each file has of its own.
                    static string Said(Value v) => v.Name == "Guid" ? "" : v.Class + v.Text + (v.Items is null ? v.Double.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "/" + v.Number : "[" + string.Join(" ", v.Items.Select(Said)) + "]");
                    static string Shells(string f) => string.Join("\n", ProgramModel.Open(f).Section(4).Items![2].Items!.Select(s => Said(s.Items![^1])));
                    static string Section8(string f, string record) => string.Join("\n", ProgramModel.Open(f).Section(8).All(record).Select(Said));
                    static string Kept(StructuralModel m, string kind, string item) => ProgramForms.PreferenceExtras(m, kind).GetValueOrDefault(item) ?? "";
                    static void Give(StructuralModel m, string kind, string item, string value) => ProgramForms.SetPreferenceItems(m, kind, new Dictionary<string, string> { ["kept:" + item] = value });
                    string File_(string name) => Path.Combine(screen, name + ".EDB");
                    void Same(string from, string to, Action<StructuralModel, StructuralModel> give, Func<string, string> said)
                    {
                        var output = Temp();
                        try
                        {
                            var (m, theirs) = (EdbSave.Open(File_(from)), EdbSave.Open(File_(to)));
                            give(m, theirs);
                            var r = EdbSave.Save(File_(from), m, output);
                            Check(r is { Written: true, Refused.Count: 0 }, $"{to}: {string.Join("; ", r.Refused.Concat(r.Edits))}");
                            Check(said(output) == said(File_(to)), $"{to}: {said(output)}\n/\n{said(File_(to))}");
                            Check(DesignKept.Rows(EdbSave.Open(output)).Count == 0, $"{to}: nothing is left for the log");
                        }
                        finally { File.Delete(output); }
                    }
                    var table = AssignTables.ShellOverwrites + "Eurocode 2-2004";
                    // Where the user set nothing the form shows what the program took: 2 layers and covers of 20 mm in ETABS 23.2's own (Shell-Overwrites picture of S2; F58, 2027-01-02).
                    {
                        var m = EdbSave.Open(File_("S2-multi-last-step")); var f = m.AreaAssigns.First(x => x.Label == "F1" && x.Story == "L1");
                        var its = EdbModel.DesignedValues(EdbObjectIds.OfFile(File_("S2-multi-last-step"))[new(EdbObjectIds.Kind.Shell, "F1", "L1")].Guid, f.Section, table);
                        Check(string.Join(" ", its.Select(x => x.Key + " " + x.Value)) == "CoverTop1 20 CoverTop2 20 CoverBot1 20 CoverBot2 20 LongBarLayer 2", "the program's own: " + string.Join(" ", its.Select(x => x.Key + " " + x.Value)));
                    }
                    var own = EdbSave.Open(File_("S3-shell-overwrites"));
                    var row = own.AreaAssigns.Where(a => a.Tables?.ContainsKey(table) == true).Select(a => a.Label + "@" + a.Story + " " + string.Join(" ", a.Tables![table][0].Select(v => v.Key + " " + v.Value))).ToList();
                    Check(row.SequenceEqual(["F1@L1 CoverTop1 41 CoverTop2 42 CoverBot1 43 CoverBot2 44 CShrDes No", "W1@L1 CoverTop1 41 CoverTop2 42 CoverBot1 43 CoverBot2 44 CShrDes No"]), string.Join("; ", row));
                    void Overwrites(StructuralModel m, StructuralModel theirs) { foreach (var a in theirs.AreaAssigns) AssignTables.Set(m.AreaAssigns.First(b => b.Label == a.Label && b.Story == a.Story), new Dictionary<string, List<Dictionary<string, string>>> { [table] = a.Tables?.GetValueOrDefault(table) ?? [] }); }
                    Same("S2-multi-last-step", "S3-shell-overwrites", Overwrites, Shells);
                    Same("S3-shell-overwrites", "S2-multi-last-step", Overwrites, f => Shells(f).Replace("CShrDes2/2", ""));
                    // The design section and number of layers, and the last two multi-response choices, by ETABS Ultimate's own forms (2026-12-31).
                    if (File.Exists(File_("../ul3/UL3-section-layers")))
                    {
                        Check(EdbSave.Open(File_("../ul3/UL3-section-layers")).AreaAssigns.First(a => a.Label == "F1" && a.Story == "L1").Tables![table][0] is var f1 && string.Join(" ", f1.Select(v => v.Key + " " + v.Value)) == "CoverTop1 41 CoverTop2 42 CoverBot1 43 CoverBot2 44 CShrDes No DesignSect Slab1 LongBarLayer 1", "F1: " + string.Join(" ", f1.Select(v => v.Key + " " + v.Value)));
                        // Two layers the user gave is -2, not the program's own 2 (UL3-two-layers).
                        foreach (var file in new[] { "UL3-layers", "UL3-section-layers" }.Concat(File.Exists(File_("../cg/UL3-two-layers")) ? ["../cg/UL3-two-layers"] : []))
                        {
                            Same("S3-shell-overwrites", (file.StartsWith("..", StringComparison.Ordinal) ? "" : "../ul3/") + file, Overwrites, Shells);
                            Same((file.StartsWith("..", StringComparison.Ordinal) ? "" : "../ul3/") + file, "S3-shell-overwrites", Overwrites, Shells);
                        }
                        foreach (var (file, method) in new[] { ("UL3-envelopes-all", "Envelopes - All"), ("UL3-every-all", "Step-by-Step - All") })
                            Same("S3-shell-overwrites", "../ul3/" + file, (m, _) => ProgramForms.Set(m, "Concrete Shell Preferences - Eurocode 2-2004", new Dictionary<string, string> { ["MultiMethod"] = method }), f => Section8(f, "S_ConcreteShellPreferences"));
                        var left = new List<string>();
                        var text = E2kWriter.Write(EdbSave.Open(File_("../ul3/UL3-section-layers")), leftOut: left).Split('\n').Where(l => l.Contains("CONCRETESHELLDATA")).Select(l => string.Join(" ", E2kText.Tokenize(l))).ToList();
                        var ours = File.ReadLines(Path.ChangeExtension(File_("../ul3/UL3-section-layers"), ".e2k")).Where(l => l.Contains("CONCRETESHELLDATA")).Select(l => string.Join(" ", E2kText.Tokenize(l))).ToList();
                        // ETABS's text names the frame of the area's number (C1 for floor F1, C3 at L2 for wall W1 at L1), so the names are left out.
                        static string Words(string line) => string.Join(" ", line.Split(' ').Skip(3));
                        Check(text.Count == 5 && text.Select(Words).Order().SequenceEqual(ours.Select(Words).Order()) && !left.Exists(l => l.Contains("Shell", StringComparison.Ordinal)), string.Join("\n", text.Concat(ours).Concat(left)));
                        // A property before the design section deleted: it is still the same one; the design section itself is not deleted.
                        var file8 = ProgramModel.Open(File_("../ul3/UL3-section-layers"));
                        var refused = "";
                        try { new EdbEdits(file8).DeleteShellProperty("Slab1"); } catch (Exception ex) when (ex is not NullReferenceException) { refused = ex.Message; }
                        Check(refused.Contains("design section", StringComparison.Ordinal), "a design section deleted: " + refused);
                        new EdbEdits(file8).DeleteShellProperty("Plank1");
                        // Every area's own design section is its property, by its place, before and after.
                        var places = file8.Section(4).Items![2].Items!.Where(s => s.Items![^1].Items?[^1].Field("Area")?.Number > 0).ToList();
                        Check(places.Count == 8 && places[0].Items![^1].Items![^1].Field("DesignSect")!.Number == -1 && places.Skip(1).All(s => s.Items![^1].Items![^1].Field("DesignSect")!.Number == s.Items[27].Number), "the design sections after a delete: " + string.Join(" ", places.Select(s => s.Items![^1].Items![^1].Field("DesignSect")!.Number + "/" + s.Items[27].Number)));
                    }
                    foreach (var (file, method) in new[] { ("S1-multi-step-by-step", "Step-by-Step"), ("S2-multi-last-step", "Last Step"), ("S0", "Envelopes") })
                        Same(file == "S0" ? "S1-multi-step-by-step" : "S0", file, (m, _) => ProgramForms.Set(m, "Concrete Shell Preferences - Eurocode 2-2004", new Dictionary<string, string> { ["MultiMethod"] = method }), f => Section8(f, "S_ConcreteShellPreferences"));
                    Check(Kept(EdbSave.Open(File_("S5-two-requests")), "shell", DesignChoices.RequestsItem).Split(" || ") is [var one, var two] && one.StartsWith("DR1 | Added 12/30/2026 11:36:48 PM | All | ", StringComparison.Ordinal) && two.StartsWith("DR2 | note | All | ", StringComparison.Ordinal), "the requests");
                    void Requests(StructuralModel m, StructuralModel theirs) => Give(m, "shell", DesignChoices.RequestsItem, Kept(theirs, "shell", DesignChoices.RequestsItem));
                    Same("S4-shell-request", "S5-two-requests", (m, t) => { m.Combos.Clear(); m.Combos.AddRange(t.Combos); Requests(m, t); }, f => Section8(f, "S_ConcreteShellPreferences"));
                    void Stories(StructuralModel m, StructuralModel theirs) => Give(m, "slab", DesignChoices.StoriesItem, Kept(theirs, "slab", DesignChoices.StoriesItem));
                    Check(Kept(EdbSave.Open(File_("SL2-overwrites-story-L1")), "slab", DesignChoices.StoriesItem) == "L1" && Kept(EdbSave.Open(File_("SL3-story-L2")), "slab", DesignChoices.StoriesItem) == "L2", "the stories");
                    Same("SL3-story-L2", "SL4-stories-all", Stories, f => Section8(f, "SelectedStoryList"));
                    Same("SL4-stories-all", "SL3-story-L2", Stories, f => Section8(f, "SelectedStoryList"));
                });
            yield return ("panel objects: a slab panel and a support line drawn in the Engine are ETABS's own records", () =>
            {
                var output = Temp();
                try
                {
                    var (source, drawn) = (Path.Combine(ultimate, "DSL", "DL2", "DL2.EDB"), Path.Combine(ultimate, "ULT", "ULT3-line.EDB"));
                    var (m, own) = (EdbSave.Open(source), EdbSave.Open(drawn));
                    foreach (var kind in new[] { PanelObjects.Of("slab_panel"), PanelObjects.Of("support_line") })
                        foreach (var o in PanelObjects.All(own, kind)) PanelObjects.Set(m, kind, o.Name, o.Story, o.Points, "", 0);
                    var r = EdbSave.Save(source, m, output);
                    Check(r.Written && r.Refused.Count == 0, string.Join("; ", r.Refused));
                    // Everything but the first item, the object's own GUID.
                    string Said(Value v) => v.Class + v.Text + (v.Items is null ? v.Double.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "/" + v.Number : "[" + string.Join(" ", v.Items.Select(Said)) + "]");
                    string All(string f) => string.Join("\n", new[] { 7, 8 }.SelectMany(i => ProgramModel.Open(f).Section(4).Items![i].Items!).Select(o => string.Join(" ", o.Items!.Skip(1).Select(Said))));
                    Check(All(output) == All(drawn), All(output) + "\n/\n" + All(drawn));
                }
                finally { File.Delete(output); }
            });
        }
        if (Environment.GetEnvironmentVariable("CPM_SAFE20_PANELS") is { Length: > 0 } safe && File.Exists(safe))
            yield return ("panel objects: a slab panel and a support line go into SAFE 20.1's .FDB, not proven, and come back", () =>
            {
                var output = Path.ChangeExtension(Temp(), ".FDB");
                try
                {
                    var m = EdbSave.Open(safe);
                    PanelObjects.Set(m, PanelObjects.Of("slab_panel"), "SP1", m.Stories[1].Name, [[0, 0], [240, 0], [250, 120], [0, 130]], "", 0);
                    PanelObjects.Set(m, PanelObjects.Of("support_line"), "SL1", m.Stories[1].Name, [[0, 0], [240, 10]], "", 0);
                    var r = EdbSave.Save(safe, m, output);
                    var said = EdbSave.NotProvenSaid(r.Edits, "SAFE", r.Unproven);
                    Check(r.Written && said.Contains("SP1") && said.Contains("SL1"), string.Join("; ", r.Refused) + said);
                    Check(Kept(EdbSave.Open(output)) == Kept(m), Kept(EdbSave.Open(output)));
                    Check(EdbSave.WithoutPanels(output, output) && Kept(EdbSave.Open(output)) == "" && ProgramFile.Read(output).Data.Length > 0, "taken out again");
                }
                finally { File.Delete(output); }
            });
        if (Environment.GetEnvironmentVariable("CPM_EDB_PERF") is not { Length: > 0 } folder || !File.Exists(Path.Combine(folder, "E6.EDB"))) yield break;
        yield return ("panel objects: slab rebar drawn on ETABS's own E6.EDB is saved and reads back", () =>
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
                Check(r.Edits.Any(e => e.Contains("slab rebar SR1") && !e.EndsWith(EdbSave.NotProvenMark, StringComparison.Ordinal)), "said as not proven: " + string.Join("; ", r.Edits));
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
