using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.CsiTables;
using CsiProMax.E2k;
using CsiProMax.F2k;
using CsiProMax.Model;

/// <summary>
/// The last SAFE forms, built without a SAFE save or picture of what they write (Ahmed 2026-12-23): the footing, mat and P/T
/// templates of File > New Model, and the values the Engine keeps itself (Core SafeKept), which go into the .f2k and into
/// the .FDB or, where it has no known place, a file beside it, are read back, and are said at each save. docs/NOT-PROVEN.md lists them.
/// </summary>
static class SafeKeptTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static bool Near(double a, double b) => Math.Abs(a - b) < 1e-6 * Math.Max(1, Math.Abs(b));
    static void Run(OfflineEtabs link, string tool, object args) => HandModel.Tools[tool].Run(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, link);
    static string Fails(Action a) { try { a(); } catch (Exception ex) { return ex.Message; } return ""; }

    static OfflineEtabs New(string template, object quick, string program = "safe")
    {
        object Grids(string first, int n) => Enumerable.Range(0, n).Select(i => new { label = first == "A" ? ((char)('A' + i)).ToString() : (i + 1).ToString(), at = i * 8.0 }).ToArray();
        var link = new OfflineEtabs();
        ModelerTools.All.Single(x => x.Name == "new_model").Run(JsonDocument.Parse(JsonSerializer.Serialize(new { title = "S", program, template, x_grids = Grids("A", 3), y_grids = Grids("1", 3),
            story_data = new[] { new { name = "Story1", height = 3.0 }, new { name = "Story2", height = 3.0 } }, quick })).RootElement, link);
        return link;
    }
    static object Edges(double e, object more)
    {
        var o = new Dictionary<string, object> { ["left_edge"] = e, ["right_edge"] = e, ["top_edge"] = e, ["bottom_edge"] = e, ["floor_story"] = "Story1", ["restraints"] = "fixed" };
        foreach (var p in more.GetType().GetProperties()) o[p.Name] = p.GetValue(more)!;
        return o;
    }
    static (double X0, double Y0, double X1, double Y1) Box(StructuralModel m)
    {
        var p = m.AreaAssigns.SelectMany(a => m.Area(a.Label)!.PointNames).Select(n => m.Points.Find(q => q.Name == n)!).ToList();
        return (p.Min(q => q.X), p.Min(q => q.Y), p.Max(q => q.X), p.Max(q => q.Y));
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("safe kept 12-23: a renamed load pattern is followed by every case that loads it, and a deleted frame section goes from the .f2k though a slab has its name", () =>
        {
            var link = new OfflineEtabs(OfflineEtabs.Load(Path.Combine(AppContext.BaseDirectory, "samples", "safe-RC-PN-v23.f2k")));
            link.Model.Target = "safe";
            void Do(string tool, string json) => HandModel.Tools[tool].Invoke(JsonDocument.Parse(json).RootElement, link);
            Do("define_load_pattern", """{"name":"LX","was":"LIVE","type":"Live","self_weight":0}""");
            Do("delete_definition", """{"kind":"frame_section","name":"COL"}""");
            var back = CsiProMax.F2k.F2kReader.Read(CsiProMax.F2k.F2kWriter.Write(link.Model).Text, "S").Model;
            if (AnalysisDefs.ReadCase(back.LoadCases.Single(c => c.Name == "Live")).Loads.Single().Name != "LX") throw new Exception("case Live does not load the renamed pattern");
            if (back.FrameSections.Exists(s => s.Name == "COL")) throw new Exception("the deleted frame section COL is back");
            if (!back.ShellSections.Exists(s => s.Name == "COL")) throw new Exception("the slab COL is gone");
        });
        yield return ("safe kept 12-23: the footing and mat templates make one slab on soil springs with their loads, and are SAFE's only", () =>
        {
            var soil = new { footing_thickness = 0.6, subgrade = 27000.0, load_size = 0.5, dead_p = 900.0, dead_mx = 20.0, live_p = 400.0 };
            var m = New("single_footing", Edges(1.8, soil)).Model;
            Check(m.AreaAssigns.Count == 1 && m.LineAssigns.Count == 0 && Box(m) is var b && Near(b.X0, -1.8) && Near(b.X1, 1.8) && Near(b.Y0, -1.8) && Near(b.Y1, 1.8), "a single footing is not one slab of the edge distances about its load");
            Check(m.PointLoads.Count == 2 && m.PointLoads.All(l => l.Story == "Story1"), "its dead and live loads are not one each");
            Check(PropertyDefs.Springs(m).Single() is { Kind: "area" } s && Near(s.Values["U3"], 27000) && string.Join(" ", m.AreaAssigns[0].Extra.Select(x => string.Join(" ", x))).Contains("SPRINGPROP"), "the subgrade modulus is not the slab's area spring");
            Check(string.Join(" ", m.PointLoads.SelectMany(l => l.Tokens)) is var t && t.Contains("-900", StringComparison.Ordinal) && t.Contains("20", StringComparison.Ordinal), "P is not down or Mx is lost: " + t);

            m = New("combined_footing", Edges(1.8, new { footing_thickness = 0.6, subgrade = 27000.0, load_size = 0.5, load_direction = "Y", load_spacing = 6.0, l1_dead_p = 900.0, l2_dead_p = 500.0 })).Model;
            Check(m.AreaAssigns.Count == 1 && Box(m) is var c && Near(c.X1 - c.X0, 3.6) && Near(c.Y1 - c.Y0, 9.6) && m.PointLoads.Count == 2, "a combined footing does not reach past its two loads along Y");

            m = New("base_mat", Edges(1, soil)).Model;
            Check(m.AreaAssigns.Count == 16 && Box(m) is var d && Near(d.X0, -1) && Near(d.X1, 17) && m.PointLoads.Count(l => l.Tokens.Any(x => x.Contains("Dead", StringComparison.Ordinal))) == 9, "a mat does not reach past the outer grid lines, or lacks its load at each crossing");
            Check(E2kReads(m), "the mat's .f2k does not read back");
            Check(Fails(() => New("base_mat", Edges(1, soil), "etabs")).Contains("own", StringComparison.Ordinal), "another program was given SAFE's template");
            Check(Fails(() => New("single_footing", Edges(1.8, new { footing_thickness = 0.6, dead_p = 1.0 }))).Contains("subgrade", StringComparison.Ordinal), "a footing with no soil was built");
        });
        yield return ("safe kept 12-23: Flat Slab's Add P/T lays banded and distributed tendons, draped over the inner grid lines", () =>
        {
            var m = New("flat_slab", Edges(0.5, new { slab_thickness = 0.25, column_size = 0.4, add_pt = true, pt_b_spacing = 1.5 })).Model;
            var all = SlabDefs.Tendons(m);
            Check(all.Count(t => t.Layer == "A") == 15 && all.Count(t => t.Layer == "B") == 12, $"the tendons are not five a band and one a spacing: {all.Count(t => t.Layer == "A")}, {all.Count(t => t.Layer == "B")}");
            Check(all.All(t => t.Story == "Story1" && t.Strands >= 1 && t.Spans.Count == 2), "a tendon has no strand, or its spans are not the grid's");
            Check(E2kReads(m), "the P/T slab's .f2k does not read back");
            Check(SlabDefs.Tendons(New("flat_slab", Edges(0.5, new { slab_thickness = 0.25, column_size = 0.4 })).Model).Count == 0, "tendons were made without Add P/T");
        });
        yield return ("safe kept 12-23: what the forms set goes into the .f2k by name, follows the units and leaves with its item", () =>
        {
            var link = Filled(); var m = link.Model;
            var tables = CsiTableText.Parse(F2kWriter.Write(m).Text);
            Dictionary<string, string> Row(string table, string key, string name) => tables.First(t => t.Key.Equals(table, StringComparison.OrdinalIgnoreCase)).Value.Find(r => r.Any(kv => kv.Key.Equals(key, StringComparison.OrdinalIgnoreCase) && kv.Value == name)) ?? throw new Exception($"{table} has no row of {name}");
            Check(Row("Slab Property Definitions", "Name", "SK")["Effective Thickness 1"] == "0.2", "the orthotropic slab's row");
            Check(Row(SafeKept.Sections + "Concrete Rectangular", "Name", "CK")["Automatic Drop Panel Column 2-Axis"] == "2.4", "the drop panel's row");
            Check(tables.First(t => t.Key.Equals(SafeKept.BeamOverwrites, StringComparison.OrdinalIgnoreCase)).Value.Single() is var o && o["LLRF"] == "0.8" && !o["Unique Name"].Contains('@'), "the beam's overwrites are not under its name in the .f2k");
            Check(tables.First(t => t.Key.Equals(SafeKept.Modeling, StringComparison.OrdinalIgnoreCase)).Value.Single()["Rigid Diaphragm At Top"] == "Yes", "the modeling options' row");
            var mm = ModelUnits.Convert(m, new CsiProMax.Model.Units { Force = "kN", Length = "mm", Temperature = "C" });
            Check(SafeKept.Of(mm).First(x => x.Name == "SK").Row["Effective Thickness 1"] == "200", "a kept size does not follow the units");
            Check(SafeKept.Said(m) is var said && said.Contains("SK's orthotropic thicknesses", StringComparison.Ordinal) && said.Contains("not proven", StringComparison.Ordinal), "the save does not name them");
            // A beam's line spring and temperatures with a gradient go into the .f2k and read back.
            var beam = m.LineAssigns.First(a => m.Line(a.Label)!.Kind == LineKind.Beam);
            Run(link, "define_spring", new { kind = "line", name = "LK", values = new { U2 = 900.0, R1 = 5.0 }, extras = new { NonlinOpt2 = "Compression Only" } });
            Run(link, "assign_frame_data", new { objects = new[] { beam.Label + "@" + beam.Story }, spring = "LK" });
            Run(link, "assign_object_loads", new { kind = "frame_temperature", pattern = "Dead", objects = new[] { beam.Label + "@" + beam.Story }, values = new { temperature = 15.0, gradient = 25.0 } });
            Run(link, "assign_object_loads", new { kind = "shell_temperature", pattern = "Dead", objects = new[] { m.AreaAssigns[0].Label + "@" + m.AreaAssigns[0].Story }, values = new { temperature = 10.0, gradient = 40.0 } });
            var back = F2kReader.Read(F2kWriter.Write(m).Text).Model;
            Check(PropertyDefs.Springs(back).Exists(s => s.Name == "LK" && s.Kind == "line" && Near(s.Values["U2"], 900) && Near(s.Values["R1"], 5)) && back.LineAssigns.Count(a => PropertyDefs.Value(a.Extra, "SPRINGPROP") is not null) == 1
                && back.DefinitionTables![StructureExtras.SpringTable("line")].Single()["NonlinOpt2"] == "Compression Only", "the line spring is lost in the .f2k");
            Check(back.LineLoads.Any(l => E2kText.Value(l.Tokens, "TEMPGRAD") == "25" && E2kText.Value(l.Tokens, "T") == "15") && back.AreaLoads.Any(l => E2kText.Value(l.Tokens, "TEMPGRAD") == "40"), "a temperature gradient is lost in the .f2k");
            Run(link, "define_table_rows", new { table = SafeKept.Prefix + SafeKept.Slabs, name = "SK", rows = Array.Empty<object>() });
            Check(!SafeKept.Of(m).Any(x => x.Table == SafeKept.Slabs), "an empty form leaves its row");
            Check(Fails(() => Run(link, "define_table_rows", new { table = SafeKept.Prefix + SafeKept.Slabs, name = "SK", rows = new[] { new Dictionary<string, string> { ["Thicknes"] = "1" } } })).Contains("no field", StringComparison.Ordinal), "an unknown field was taken");
            Check(Fails(() => Run(new OfflineEtabs(), "define_table_rows", new { table = SafeKept.Prefix + SafeKept.Slabs, name = "SK", rows = Array.Empty<object>() })).Length > 0, "an ETABS model took SAFE's rows");
        });
        yield return ("safe kept 12-23: the file beside the .FDB keeps them, and goes when there are none", () =>
        {
            var fdb = Path.Combine(Path.GetTempPath(), "cpm-kept-" + Guid.NewGuid().ToString("N")[..8] + ".FDB");
            try
            {
                var link = Filled();
                Check(SafeKept.Changed(link.Model, fdb), "new rows are not a change");
                SafeKept.Write(link.Model, fdb);
                Check(!SafeKept.Changed(link.Model, fdb), "the same rows are a change");
                var again = Filled(rows: false).Model;
                SafeKept.Read(again, fdb);
                Check(SafeKept.Of(again).Count() == SafeKept.Of(link.Model).Count(), "a row is lost");
                again.ShellSections.RemoveAll(s => s.Name == "SK"); SafeKept.Read(again, fdb);
                Check(!again.DefinitionTables!.ContainsKey(SafeKept.Prefix + SafeKept.Slabs), "the row of a slab that is gone came back");
                SafeKept.Write(new StructuralModel { Target = ProgramOptions.Safe }, fdb);
                Check(!File.Exists(SafeKept.FileFor(fdb)), "the file stays with nothing in it");
            }
            finally { File.Delete(SafeKept.FileFor(fdb)); }
        });
        yield return ("safe kept 12-23: a spring's own row and its elasto-plastic row both come back, the first files' names too", () =>
        {
            var fdb = Path.Combine(Path.GetTempPath(), "cpm-kept-" + Guid.NewGuid().ToString("N")[..8] + ".FDB");
            try
            {
                OfflineEtabs Spring() { var l = Filled(rows: false); Run(l, "define_spring", new { kind = "line", name = "LP", values = new { U2 = 900.0 } }); return l; }
                var link = Spring();
                Run(link, "define_spring", new { kind = "line", name = "LP", values = new { U2 = 900.0 }, extras = new { NonlinOpt3 = "Tension Only" } });
                Run(link, "define_table_rows", new { table = SafeKept.Prefix + SafeKept.LineSprings, name = "LP", rows = new[] { new Dictionary<string, string> { ["Nonlinear Option for U2"] = "Elasto-Plastic", ["Compression Stiffness"] = "2" } } });
                void Both(string file)
                {
                    File.WriteAllText(SafeKept.FileFor(fdb), file);
                    var m = Spring().Model; m.DefinitionTables?.Remove(StructureExtras.SpringTable("line"));
                    SafeKept.Read(m, fdb);
                    Check(m.DefinitionTables![StructureExtras.SpringTable("line")].Single()["NonlinOpt3"] == "Tension Only" && SafeKept.Of(m).Single().Row["Compression Stiffness"] == "2", "a row is lost or in the other's table: " + file);
                }
                SafeKept.Write(link.Model, fdb);
                Both(File.ReadAllText(SafeKept.FileFor(fdb)));
                Both(JsonSerializer.Serialize(SafeKept.All(link.Model).Select(x => new { Table = x.Table.Replace(SafeKept.Prefix, ""), x.Name, x.Row })));
            }
            finally { File.Delete(SafeKept.FileFor(fdb)); }
        });
        yield return ("safe kept 12-23: a temperature gradient and a point load's size follow the units", () =>
        {
            var m = Filled(rows: false).Model;
            var beam = m.LineAssigns[0]; var slab = m.AreaAssigns[0];
            m.LineLoads.Add(new() { Object = beam.Label, Story = beam.Story, Tokens = ["TYPE", "\"TEMP\"", "LC", "\"Dead\"", "T", "15", "TEMPGRAD", "25"] });
            m.AreaLoads.Add(new() { Object = slab.Label, Story = slab.Story, Tokens = ["TYPE", "\"TEMP\"", "LC", "\"Dead\"", "T", "10", "TEMPGRAD", "40"] });
            (m.PointAssigns[0].Tables ??= new(StringComparer.OrdinalIgnoreCase))[AssignTables.JointForceSize] = [new() { ["LoadPattern"] = "Dead", ["XDim"] = "0.5", ["YDim"] = "0.4" }];
            var mm = ModelUnits.Convert(m, new CsiProMax.Model.Units { Force = "kN", Length = "mm", Temperature = "F" });
            Check(E2kText.Value(mm.LineLoads[^1].Tokens, "TEMPGRAD") == "0.045" && E2kText.Value(mm.AreaLoads[^1].Tokens, "TEMPGRAD") == "0.072", "25 C/m is not 0.045 F/mm: " + string.Join(" ", mm.LineLoads[^1].Tokens));
            Check(mm.PointAssigns[0].Tables![AssignTables.JointForceSize][0] is var size && size["XDim"] == "500" && size["YDim"] == "400", "a point load's size does not follow the units");
        });
        yield return ("safe kept 12-23: a row goes with its item when that is deleted, renamed, relabelled or its story renamed", () =>
        {
            var link = Filled(); var m = link.Model;
            string[] Names() => SafeKept.Of(m).Select(x => x.Name).ToArray();
            // Two beams that change labels with each other, each with its own row.
            var beams = m.Lines.Where(l => l.Kind == LineKind.Beam && m.LineAssigns.Exists(a => a.Label == l.Label && a.Story == "Story1")).Take(2).Select(l => l.Label).ToArray();
            foreach (var (b, v) in new[] { (beams[0], "0.8"), (beams[1], "0.6") }) Run(link, "define_table_rows", new { table = SafeKept.Prefix + SafeKept.BeamOverwrites, name = b + "@Story1", rows = new[] { new Dictionary<string, string> { ["LLRF"] = v } } });
            Run(link, "relabel_objects", new { frames = new Dictionary<string, string> { [beams[0]] = beams[1], [beams[1]] = beams[0] } });
            string Llrf(string name) => SafeKept.Of(m).Single(x => x.Table == SafeKept.BeamOverwrites && x.Name == name).Row["LLRF"];
            Check(Llrf(beams[1] + "@Story1") == "0.8" && Llrf(beams[0] + "@Story1") == "0.6", "two beams that changed labels did not take their rows along");
            Run(link, "define_stories", new { stories = m.Stories.Skip(1).Select(s => new { was = s.Name, name = s.Name == "Story1" ? "Level A" : s.Name, height = s.Height }).ToArray() });
            Check(m.LineAssigns.Exists(a => a.Story == "Level A") && Llrf(beams[1] + "@Level A") == "0.8", "a beam's row stayed under the old story name: " + string.Join(", ", Names()));
            var concrete = m.Materials.First(x => x.Type == "Concrete").Name;
            Run(link, "define_shell_type", new { name = "SK2", was = "SK", kind = "slab", modeling = "ShellThick", slab_type = "Slab", thickness = 0.2, material = concrete });
            Check(SafeKept.Of(m).Single(x => x.Name == "SK2").Row["Effective Thickness 1"] == "0.2" && SafeKept.Of(m).Single(x => x.Name == "CK").Row["Column Drop Panel Slab Property"] == "SK2", "a renamed slab's row, or a drop panel of that slab, kept the old name");
            Run(link, "define_frame_section", new { name = "CK2", was = "CK", kind = "column", depth = 0.4, width = 0.4, material = concrete });
            Check(Names().Contains("CK2") && !Names().Contains("CK"), "a renamed section left its row");
            // Deleted and made again: the new one starts without the old one's row.
            link.Edit(x => x.ShellSections.RemoveAll(s => s.Name == "SK2")); link.Edit(x => x.AddSlabSection("SK2", concrete, 0.3));
            Check(!Names().Contains("SK2"), "a new slab got the row of a deleted one of its name");
            var gone = m.LineAssigns.Single(a => a.Label == beams[0] && a.Story == "Level A");
            link.Edit(x => x.LineAssigns.Remove(gone)); link.Edit(x => { x.LineAssigns.Add(gone); return 0; });
            Check(!Names().Contains(beams[0] + "@Level A") && Names().Contains(beams[1] + "@Level A"), "a new beam got the row of a deleted one, or another beam lost its own");
            Run(link, "define_spring", new { kind = "line", name = "LP", values = new { U2 = 1.0 } });
            Run(link, "define_table_rows", new { table = SafeKept.Prefix + SafeKept.LineSprings, name = "LP", rows = new[] { new Dictionary<string, string> { ["Nonlinear Option for U2"] = "Elasto-Plastic" } } });
            Run(link, "define_spring", new { kind = "line", name = "LP", delete = true }); Run(link, "define_spring", new { kind = "line", name = "LP", values = new { U2 = 1.0 } });
            Check(!Names().Contains("LP"), "a new spring got the row of a deleted one of its name");
        });
        yield return ("safe kept 12-23: rows kept for another .FDB of the same name are not put back, but kept aside and said", () =>
        {
            var fdb = Path.Combine(Path.GetTempPath(), "cpm-kept-" + Guid.NewGuid().ToString("N")[..8] + ".FDB");
            try
            {
                var link = Filled(); var all = SafeKept.Of(link.Model).Count();
                File.WriteAllText(fdb, "one"); SafeKept.Write(link.Model, fdb);
                var same = Filled(rows: false).Model;
                Check(SafeKept.Read(same, fdb).Length == 0 && SafeKept.Of(same).Count() == all, "the rows of the same .FDB are not put back");
                var other = Filled(rows: false).Model; File.WriteAllText(fdb, "two");
                var said = SafeKept.Read(other, fdb);
                Check(!SafeKept.Of(other).Any() && File.Exists(SafeKept.AsideFor(fdb)), "the rows were put into a .FDB changed since");
                Check(said.Contains("SK: Slab Property Definitions", StringComparison.Ordinal) && said.Contains(Path.GetFileName(SafeKept.AsideFor(fdb)), StringComparison.Ordinal), "it is not said: " + said);
                File.WriteAllText(SafeKept.FileFor(fdb), JsonSerializer.Serialize(SafeKept.Of(link.Model).Select(x => new { x.Table, x.Name, x.Row })));
                Check(SafeKept.Read(other, fdb).Length == 0 && SafeKept.Of(other).Count() == all, "the first files, without a stamp, are not put back");
            }
            finally { File.Delete(fdb); File.Delete(SafeKept.FileFor(fdb)); File.Delete(SafeKept.AsideFor(fdb)); }
        });
        yield return ("safe kept 12-23: viewer's Temperature form finds the depths before it takes a load off, and a point spring's option has its own name", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            var form = html[html.IndexOf("function safeTemperature(", StringComparison.Ordinal)..]; form = form[..form.IndexOf("async function etaOpenWind(", StringComparison.Ordinal)];
            Check(form.IndexOf("has no section depth", StringComparison.Ordinal) is > 0 and var refused && form.LastIndexOf("etaLoadCall(", StringComparison.Ordinal) > refused && form.Contains("gradients});", StringComparison.Ordinal), "the loads go before the depth is known");
            Check(html.Contains("point: [[\"NonlinOpt\", \"Nonlinear Option\"]]", StringComparison.Ordinal), "a point spring's option is named for U2");
        });
        yield return ("safe kept 12-23: every form's OK works, none says it needs a save", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var w in new[] { "async function safeSectionAfter(", "function safeQuickTendons(", "function safeCrackRow(", "safeKeptSet(\"Slab Property Definitions\", name, orthRow)", "safeKeptSet(\"Spring Property Definitions - Line Springs\", nm, epRow)",
                "safeLine ? [[\"U2\", \"Vertical\", lu], [\"R1\", \"Rotational\", ru]]", "gradients.push(+((top - bot) / t)", "table: safeKeptT(t), name: \"\", rows: [v]", "layer: S.tLayer, strands: 1" })
                Check(html.Contains(w, StringComparison.Ordinal), "the form lacks: " + w);
            foreach (var w in new[] { "safeTemplateRefusal", "are not captured from a SAFE save", "Tendon Layer B is not written", "is not saved yet: no SAFE 20.1 save" })
                Check(!html.Contains(w, StringComparison.Ordinal), "a form still refuses: " + w);
        });
        if (Environment.GetEnvironmentVariable("CPM_SAFE22_FDB") is { Length: > 0 } real && File.Exists(real))
            yield return ("safe22 kept 12-23: a real SAFE 22.7 file takes an area spring's option, notes and an orthotropic slab", () =>
            {
                var dir = Directory.CreateTempSubdirectory("cpm-kept-").FullName;
                try
                {
                    var work = Path.Combine(dir, "a.FDB");
                    File.Copy(real, work); File.SetAttributes(work, FileAttributes.Normal);
                    var engine = new OfflineEtabs(ProgramModelOpen.ReadItself(work)!.Model);
                    var had = SafeKept.All(engine.Model).Count(); var slab = engine.Model.ShellSections.First(s => !s.IsWall && !s.IsDeck).Name;
                    // A slab the model keeps orthotropic already has its row (Col_Stiff of the second Model-A file).
                    var more = SafeKept.All(engine.Model).Any(x => x.Table == SafeKept.Prefix + SafeKept.Slabs && x.Name == slab) ? 1 : 2;
                    Run(engine, "define_spring", new { kind = "area", name = "AT", values = new { U3 = 5000.0 }, extras = new { NonlinOpt3 = "Tension Only" } });
                    Run(engine, "define_table_rows", new { table = SafeKept.Prefix + SafeKept.Slabs, name = slab, rows = new[] { new Dictionary<string, string> { ["Orthotropic?"] = "Yes", ["Effective Thickness 1"] = "0.3", ["Effective Thickness 2"] = "0.31", ["Effective Thickness 12"] = "0.32" } } });
                    var said = engine.SaveIntoOpenedFile() ?? "";
                    var back = SafeKept.All(ProgramModelOpen.ReadItself(work)!.Model).ToList();
                    Check(!File.Exists(SafeKept.FileFor(work)) && back.Count == had + more && back.Any(x => x.Name == "AT" && x.Row["NonlinOpt3"] == "Tension Only") && back.Any(x => x.Name == slab && x.Row["Effective Thickness 12"] == "0.32"), $"{had} rows became {back.Count}: {said}");
                }
                finally { Directory.Delete(dir, true); }
            });
        if (Environment.GetEnvironmentVariable("CPM_SAFE22_FDB") is { Length: > 0 } raft && File.Exists(raft))
            yield return ("safe22 gap 55: a real SAFE 22.7 file's cracked cases are read, and it takes a floor cracking analysis and a slab's rib location itself", () =>
            {
                var dir = Directory.CreateTempSubdirectory("cpm-kept-").FullName;
                try
                {
                    var work = Path.Combine(dir, "a.FDB");
                    File.Copy(raft, work); File.SetAttributes(work, FileAttributes.Normal);
                    const string cracks = SafeKept.Prefix + SafeKept.CrackedCase;
                    var engine = new OfflineEtabs(ProgramModelOpen.ReadItself(work)!.Model);
                    string Cracked(StructuralModel m) => string.Join("\n", SafeKept.All(m).Where(x => x.Table == cracks && x.Name != "Cracked 55").Select(x => x.Name + "|" + string.Join(",", x.Row.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value))));
                    var was = Cracked(engine.Model);
                    Check(was.Contains("Cracked (Short Term)", StringComparison.Ordinal) && was.Contains("Cracked (Long Term)", StringComparison.Ordinal) && was.Contains("Maximum Iterations=30", StringComparison.Ordinal) && was.Contains("Aging Coefficient=0.8", StringComparison.Ordinal) && was.Contains("Shrinkage Strain=0.0005", StringComparison.Ordinal), "its own cracked cases: " + was);
                    Run(engine, "define_load_case", new { name = "Cracked 55", type = "Nonlinear Static", loads = new[] { new { pattern = engine.Model.LoadPatterns[0].Name, factor = 1.0 } } });
                    Dictionary<string, string> row = new() { ["Cracking Analysis"] = "Cracked (Long Term)", ["Creep and Shrinkage Option"] = "From Material Properties", ["Age"] = "3650", ["Creep Coefficient"] = "2.2", ["Shrinkage Strain"] = "0.0004", ["Aging Coefficient"] = "0.7", ["Relative Convergence Tolerance"] = "0.01", ["Maximum Iterations"] = "40" };
                    Run(engine, "define_table_rows", new { table = cracks, name = "Cracked 55", rows = new[] { row } });
                    var slab = engine.Model.AreaAssigns.First(a => engine.Model.Area(a.Label)?.Kind == AreaKind.Floor); var at = slab.Label + "@" + slab.Story;
                    Run(engine, "assign_shell_data", new { objects = new[] { at }, tables = new Dictionary<string, object> { [SafeKept.RibTable] = new[] { new { X = "1.25", Y = "-2.5" } } } });
                    var said = engine.SaveIntoOpenedFile() ?? "";
                    Check(said.StartsWith("Saved", StringComparison.Ordinal) && said.Contains("rib location", StringComparison.Ordinal) && said.Contains("floor cracking analysis", StringComparison.Ordinal) && said.Contains("ot proven", StringComparison.Ordinal) && !File.Exists(SafeKept.FileFor(work)), "the save: " + said);
                    var back = ProgramModelOpen.ReadItself(work)!.Model;
                    var got = SafeKept.All(back).Single(x => x.Table == cracks && x.Name == "Cracked 55").Row;
                    foreach (var (k, v) in row) Check(got.GetValueOrDefault(k) == v, $"{k} came back as {got.GetValueOrDefault(k)}, not {v}");
                    Check(Cracked(back) == was, "its own cracked cases changed:\n" + was + "\n" + Cracked(back));
                    Check(back.AreaAssigns.Where(a => a.Tables?.ContainsKey(SafeKept.RibTable) == true).ToList() is [var one] && one.Label == slab.Label && one.Tables![SafeKept.RibTable][0] is { } r && r["X"] == "1.25" && r["Y"] == "-2.5", "the rib location is not back on its slab alone");
                }
                finally { Directory.Delete(dir, true); }
            });
        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is not { Length: > 0 } folder || !File.Exists(Path.Combine(folder, "safe20-RC-PN-asis.FDB"))) yield break;
        foreach (var t in InTheFile(folder)) yield return t;
        yield return ("safe20 kept 12-23: a .FDB takes the orthotropic slab and the line spring's options, and opens with them again", () =>
        {
            var dir = Directory.CreateTempSubdirectory("cpm-kept-").FullName;
            try
            {
                var work = Path.Combine(dir, "a.FDB");
                File.Copy(Path.Combine(folder, "safe20-RC-PN-asis.FDB"), work); File.SetAttributes(work, FileAttributes.Normal);
                var engine = new OfflineEtabs(ProgramModelOpen.ReadItself(work)!.Model);
                var slab = engine.Model.ShellSections.First(s => !s.IsWall && !s.IsDeck).Name;
                Run(engine, "define_table_rows", new { table = SafeKept.Prefix + SafeKept.Slabs, name = slab, rows = new[] { new Dictionary<string, string> { ["Orthotropic?"] = "Yes", ["Effective Thickness 1"] = "7", ["Effective Thickness 2"] = "8", ["Effective Thickness 12"] = "7.5" } } });
                var said = engine.SaveIntoOpenedFile() ?? "";
                Check(said.Contains("Not proven", StringComparison.Ordinal) && said.Contains($"slab property {slab}: orthotropic thicknesses", StringComparison.Ordinal) && !File.Exists(SafeKept.FileFor(work)), "it is not in the .FDB, said as not proven: " + said);
                Check(SafeKept.Of(ProgramModelOpen.ReadItself(work)!.Model).Single().Row["Effective Thickness 2"] == "8", "the thickness is not there after opening again");
                // What the other forms write goes into the .FDB itself: the line spring's Vertical and Rotational, a frame's gradient.
                Run(engine, "define_spring", new { kind = "line", name = "LK", values = new { U2 = 1.0, R1 = 1.0 }, extras = new { NonlinOpt2 = "Compression Only", NonlinOpt3 = "None", Color = "Cyan" } });
                said = engine.SaveIntoOpenedFile() ?? "";
                Check(PropertyDefs.Springs(ProgramModelOpen.ReadItself(work)!.Model).Exists(s => s.Name == "LK" && Near(s.Values["R1"], 1)), "the line spring is not in the .FDB: " + said);
                Check(said.Contains("line spring LK: nonlinear option", StringComparison.Ordinal) && ProgramModelOpen.ReadItself(work)!.Model.DefinitionTables![StructureExtras.SpringTable("line")].Single()["NonlinOpt2"] == "Compression Only", "its nonlinear option is not in the .FDB: " + said);
                Run(engine, "add_beams", new { lines = new[] { new[] { 100.0, 100, 300, 100 } }, stories = new[] { engine.Model.AreaAssigns[0].Story }, section = "ConcBm" });
                engine.SaveIntoOpenedFile();
                var frame = engine.Model.LineAssigns.First(a => engine.Model.Line(a.Label)!.Kind == LineKind.Beam);
                Run(engine, "assign_object_loads", new { kind = "frame_temperature", pattern = engine.Model.LoadPatterns[0].Name, objects = new[] { frame.Label + "@" + frame.Story }, values = new { temperature = 15.0, gradient = 0.5 } });
                said = engine.SaveIntoOpenedFile() ?? "";
                Check(said.StartsWith("Saved", StringComparison.Ordinal), "a frame's temperature gradient: " + said);
            }
            finally { Directory.Delete(dir, true); }
        });
    }

    /// <summary>Every value of <see cref="CsiProMax.ProgramFiles.EdbSafeValues"/> into SAFE 20.1's own file and out of it, changed and taken off again; the rest stays beside the file.</summary>
    static IEnumerable<(string, Action)> InTheFile(string folder)
    {
        yield return ("safe20 kept 12-23: springs' options, notes and elasto-plastic values, floor cracking and 2D plate are in the .FDB itself", () =>
        {
            var dir = Directory.CreateTempSubdirectory("cpm-kept-").FullName;
            try
            {
                var work = Path.Combine(dir, "a.FDB");
                File.Copy(Path.Combine(folder, "safe20-RC-PN-asis.FDB"), work); File.SetAttributes(work, FileAttributes.Normal);
                var engine = new OfflineEtabs(ProgramModelOpen.ReadItself(work)!.Model);
                Check(!SafeKept.All(engine.Model).Any(), "SAFE's own file is read as having such values: " + string.Join("; ", SafeKept.All(engine.Model).Select(x => x.Table + " " + x.Name)));
                void Row(string table, string name, Dictionary<string, string>? row) => Run(engine, "define_table_rows", new { table = SafeKept.Prefix + table, name, rows = row is null ? [] : new[] { row } });
                void Spring(string kind, string name, object extras) => Run(engine, "define_spring", new { kind, name, values = kind == "area" ? (object)new { U3 = 0.1 } : new { U2 = 1.0, R1 = 1.0 }, extras });
                Spring("area", "AC", new { NonlinOpt3 = "Compression Only", Notes = "soil report 3" });
                Spring("area", "AP", new Dictionary<string, string> { ["NonlinOpt3"] = "Elasto-Plastic", ["Compression Stiffness"] = "0.2", ["Compression Strength"] = "0.03", ["Tension Stiffness"] = "0.1", ["Tension Strength"] = "0.01" });
                Spring("line", "LT", new { NonlinOpt2 = "Tension Only", NonlinOpt3 = "Compression Only", Notes = "wall below" });
                Spring("line", "LP", new { NonlinOpt2 = "None", NonlinOpt3 = "None" });
                Row(SafeKept.LineSprings, "LP", new() { ["Nonlinear Option for U2"] = "Elasto-Plastic", ["Compression Stiffness"] = "2", ["Compression Strength"] = "3", ["Tension Stiffness"] = "4", ["Tension Strength"] = "5" });
                Run(engine, "define_load_case", new { name = "Cracked", type = "Nonlinear Static", loads = new[] { new { pattern = engine.Model.LoadPatterns[0].Name, scale = 1.0 } } });
                Row(SafeKept.CrackedCase, "Cracked", new() { ["Cracking Analysis"] = "Cracked (Long Term)", ["Creep and Shrinkage Option"] = "User Specified", ["Creep Coefficient"] = "2.2", ["Shrinkage Strain"] = "0.0004", ["Aging Coefficient"] = "0.7", ["Relative Convergence Tolerance"] = "0.01", ["Maximum Iterations"] = "40" });
                Row(SafeKept.Modeling, "", new() { ["Two Dimensional Only"] = "Yes", ["Rigid Diaphragm At Top"] = "No", ["Ignore Vertical Offsets"] = "No" });
                var said = engine.SaveIntoOpenedFile() ?? "";
                Check(!File.Exists(SafeKept.FileFor(work)) && !said.Contains("Not in SAFE's own file", StringComparison.Ordinal), "a value the .FDB holds is kept beside it: " + said + (File.Exists(SafeKept.FileFor(work)) ? File.ReadAllText(SafeKept.FileFor(work)) : ""));
                foreach (var w in new[] { "area spring AC: nonlinear option and notes", "load case Cracked: floor cracking analysis" }) Check(said.Contains("Not proven", StringComparison.Ordinal), "not said as not proven: " + said);
                var back = ProgramModelOpen.ReadItself(work)!.Model;
                string? At(string table, string name, string field) => SafeKept.All(back).FirstOrDefault(x => x.Table == table && x.Name == name).Row?.GetValueOrDefault(field);
                var (area, line, plastic, crack, plate) = (StructureExtras.SpringTable("area"), StructureExtras.SpringTable("line"), SafeKept.Prefix + SafeKept.LineSprings, SafeKept.Prefix + SafeKept.CrackedCase, SafeKept.Prefix + SafeKept.Modeling);
                foreach (var (table, name, field, value) in new[] { (area, "AC", "NonlinOpt3", "Compression Only"), (area, "AC", "Notes", "soil report 3"), (area, "AP", "NonlinOpt3", "Elasto-Plastic"), (area, "AP", "Compression Strength", "0.03"), (area, "AP", "Tension Strength", "0.01"),
                    (line, "LT", "NonlinOpt2", "Tension Only"), (line, "LT", "NonlinOpt3", "Compression Only"), (line, "LT", "Notes", "wall below"), (plastic, "LP", "Tension Stiffness", "4"), (crack, "Cracked", "Maximum Iterations", "40"),
                    (crack, "Cracked", "Creep Coefficient", "2.2"), (crack, "Cracked", "Aging Coefficient", "0.7"), (crack, "Cracked", "Creep and Shrinkage Option", "User Specified"), (plate, "", "Two Dimensional Only", "Yes") })
                    Check(At(table, name, field) == value, $"{name} {field} came back as {At(table, name, field) ?? "nothing"}, not {value}");
                // Changed, and taken off; creep from the materials has its own place too, with the age.
                Spring("area", "AC", new { NonlinOpt3 = "None", Notes = "" });
                Row(SafeKept.LineSprings, "LP", null); Row(SafeKept.Modeling, "", null);
                Row(SafeKept.CrackedCase, "Cracked", new() { ["Cracking Analysis"] = "Cracked (Long Term)", ["Creep and Shrinkage Option"] = "From Material Properties", ["Age"] = "3650", ["Aging Coefficient"] = "0.7", ["Relative Convergence Tolerance"] = "0.01", ["Maximum Iterations"] = "40" });
                said = engine.SaveIntoOpenedFile() ?? "";
                Check(!File.Exists(SafeKept.FileFor(work)) && !said.Contains("Not in SAFE's own file", StringComparison.Ordinal) && !said.Contains("Cracked: floor cracking", StringComparison.Ordinal), "creep from the materials is kept beside the file, or said as not proven: " + said);
                back = ProgramModelOpen.ReadItself(work)!.Model;
                Check(At(area, "AC", "NonlinOpt3") is null && At(plastic, "LP", "Tension Stiffness") is null && At(plate, "", "Two Dimensional Only") is null, "a value taken off is still in the file");
                Check(At(crack, "Cracked", "Creep and Shrinkage Option") == "From Material Properties" && At(crack, "Cracked", "Age") == "3650" && At(crack, "Cracked", "Aging Coefficient") == "0.7", "creep from the materials and its age are not in the file");
            }
            finally { Directory.Delete(dir, true); }
        });

        yield return ("safe20 last values 12-23: every value of the two saves SAFE 20.1 made of its own forms is read", () =>
        {
            if (!File.Exists(Path.Combine(folder, "last-values-1.FDB"))) return;
            string All(string file) => string.Join("\n", SafeKept.All(ProgramModelOpen.ReadItself(Path.Combine(folder, file))!.Model).Select(x => $"{x.Table.Replace(SafeKept.Prefix, "")}|{x.Name}|" + string.Join(", ", x.Row.Where(kv => kv.Value != x.Name).OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value))).Order(StringComparer.Ordinal));
            const string one = """
                Concrete Slab Design Overwrites - Beam Based|B1@Story1|Cover Bottom=2.3, Cover Specification Type=User Specified, Cover Top=2.1, Ignore PT?=Yes, LLRF=0.83
                Frame Section Property Definitions - Concrete Rectangular|CAP|Column Capital 2-Axis=41, Column Capital 3-Axis=43, Column Capital Height=13, Include Column Capital?=Yes
                Frame Section Property Definitions - Concrete Rectangular|DROP|Automatic Drop Panel Column 2-Axis=101, Automatic Drop Panel Column 3-Axis=103, Column Drop Panel Slab Property=COL, Column Drop Panel?=Yes
                Frame Section Property Definitions - Concrete Tee|TEE1|Flange Dimension Option=User Specified, Flange Width=47, Slab Depth=7
                Frame Section Property Definitions - Concrete Tee|TEE2|Flange Dimension Option=Slab Property
                """;
            foreach (var line in one.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0)) Check(All("last-values-1.FDB").Contains(line, StringComparison.Ordinal), $"not read: {line}\nread:\n" + All("last-values-1.FDB"));
            foreach (var w in new[] { "Age=777", "Aging Coefficient=0.77", "Creep and Shrinkage Option=From Material Properties", "Cracking Analysis=Cracked (Long Term)", "Maximum Iterations=33" }) Check(All("last-values-1.FDB").Contains(w, StringComparison.Ordinal), "not read: " + w + " in " + All("last-values-1.FDB"));
            Check(All("last-values-2.FDB").Contains("Analysis Modeling Options||Ignore Vertical Offsets=Yes, Rigid Diaphragm At Top=Yes", StringComparison.Ordinal), "the modeling options are not read: " + All("last-values-2.FDB"));
        });
        yield return ("safe20 last values 12-23: written by the forms they are what SAFE 20.1 itself saved, field for field, and come off again", () =>
        {
            if (!File.Exists(Path.Combine(folder, "last-values-1.FDB"))) return;
            var dir = Directory.CreateTempSubdirectory("cpm-kept-").FullName;
            try
            {
                // His own file with every value taken off, saved, then put on again: the two records of each item are compared.
                var (work, his) = (Path.Combine(dir, "a.FDB"), Path.Combine(folder, "last-values-2.FDB"));
                File.Copy(his, work); File.SetAttributes(work, FileAttributes.Normal);
                var engine = new OfflineEtabs(ProgramModelOpen.ReadItself(work)!.Model);
                var rows = SafeKept.Of(engine.Model).ToList();
                foreach (var (table, name, _) in rows) Run(engine, "define_table_rows", new { table = SafeKept.Prefix + table, name, rows = Array.Empty<object>() });
                var said = engine.SaveIntoOpenedFile() ?? "";
                Check(!SafeKept.Of(ProgramModelOpen.ReadItself(work)!.Model).Any() && !File.Exists(SafeKept.FileFor(work)), "a value taken off is still there: " + said);
                foreach (var (table, name, row) in rows) Run(engine, "define_table_rows", new { table = SafeKept.Prefix + table, name, rows = new[] { row.Where(kv => kv.Key is not ("Name" or "Unique Name")).ToDictionary(kv => kv.Key, kv => kv.Value) } });
                said = engine.SaveIntoOpenedFile() ?? "";
                Check(!said.Contains("Not in SAFE's own file", StringComparison.Ordinal) && !said.Contains("Not proven", StringComparison.Ordinal) && !File.Exists(SafeKept.FileFor(work)), "a proven value is kept beside the file, or said as not proven: " + said);
                static string Fields(string path)
                {
                    var file = CsiProMax.ProgramFiles.ProgramModel.Open(path); var text = new System.Text.StringBuilder();
                    void Add(string at, CsiProMax.ProgramFiles.Value v)
                    {
                        if (v.Items is { } items) for (var i = 0; i < items.Count; i++) Add(at + "/" + i, items[i]);
                        else text.Append(at).Append('=').Append(v.Number).Append(' ').Append(Convert.ToHexString(v.Bytes)).Append('\n');
                    }
                    foreach (var s in file.Section(2).All("FrameSection").Where(s => s.Field("Name")!.Text is "DROP" or "CAP" or "TEE1" or "TEE2")) Add(s.Field("Name")!.Text, s.Field("TimeDependent")!);
                    foreach (var f in file.Section(4).All("Frame")) Add("frame " + f.Field("Name")!.Text, f);
                    foreach (var c in file.Section(6).All("CrackSec")) Add("crack", c);
                    Add("run", file.Section(1).All("RunArray").Single());
                    return text.ToString();
                }
                var (a, b) = (Fields(his).Split('\n'), Fields(work).Split('\n'));
                Check(a.Length == b.Length && a.SequenceEqual(b), "ours is not SAFE's: " + string.Join("; ", a.Zip(b).Where(x => x.First != x.Second).Take(12).Select(x => x.First + " / " + x.Second)));
            }
            finally { Directory.Delete(dir, true); }
        });

        yield return ("safe20 last values 12-23: a new section or beam takes none of them from the one it is made like, and a new beam's own are written", () =>
        {
            if (!File.Exists(Path.Combine(folder, "last-values-1.FDB"))) return;
            var dir = Directory.CreateTempSubdirectory("cpm-kept-").FullName;
            try
            {
                var work = Path.Combine(dir, "a.FDB");
                File.Copy(Path.Combine(folder, "last-values-1.FDB"), work); File.SetAttributes(work, FileAttributes.Normal);
                var engine = new OfflineEtabs(ProgramModelOpen.ReadItself(work)!.Model); var had = SafeKept.Of(engine.Model).Count();
                var m = engine.Model; var concrete = m.Materials.First(x => x.Type == "Concrete").Name; var story = m.AreaAssigns[0].Story;
                foreach (var (name, y) in new[] { ("NC", 0), ("NB", 0) }) Run(engine, "define_frame_section", new { name, kind = name == "NC" ? "column" : "beam", depth = 30, width = 20, material = concrete });
                var labels = m.LineAssigns.Select(a => a.Label).ToHashSet();
                Run(engine, "add_beams", new { lines = new[] { new[] { 100.0, 100, 300, 100 }, new[] { 100.0, 200, 300, 200 } }, stories = new[] { story }, section = "NB" });
                var beams = m.LineAssigns.Where(a => !labels.Contains(a.Label)).Select(a => a.Label + "@" + a.Story).ToArray();
                Check(beams.Length == 2, "two new beams are not two");
                Run(engine, "define_table_rows", new { table = SafeKept.Prefix + SafeKept.BeamOverwrites, name = beams[1], rows = new[] { new Dictionary<string, string> { ["LLRF"] = "0.7", ["Cover Specification Type"] = "From Preferences" } } });
                Run(engine, "define_table_rows", new { table = SafeKept.Prefix + SafeKept.Sections + "Concrete Rectangular", name = "NC", rows = new[] { new Dictionary<string, string> { ["Column Drop Panel?"] = "Yes", ["Automatic Drop Panel Column 2-Axis"] = "80", ["Automatic Drop Panel Column 3-Axis"] = "90", ["Column Drop Panel Slab Property"] = "COL", ["Include Column Capital?"] = "No", ["Column Capital Height"] = "5" } } });
                var said = engine.SaveIntoOpenedFile() ?? "";
                var back = SafeKept.Of(ProgramModelOpen.ReadItself(work)!.Model).ToList();
                Check(!File.Exists(SafeKept.FileFor(work)) && back.Count == had + 2 && back.Single(x => x.Name == beams[1]).Row["LLRF"] == "0.7" && back.Single(x => x.Name == "NC").Row["Automatic Drop Panel Column 3-Axis"] == "90", $"{had} rows became {back.Count}: {said}; " + string.Join(", ", back.Select(x => x.Name)));
                Check(said.Contains("cover from the preferences", StringComparison.Ordinal) && !said.Contains("NC: drop panel", StringComparison.Ordinal), "the one choice of the form SAFE was not seen to save is not said: " + said);
            }
            finally { Directory.Delete(dir, true); }
        });
        yield return ("safe20 kept 12-23: a kept change hides no other change, and a file beside that cannot be written is said", () =>
        {
            var dir = Directory.CreateTempSubdirectory("cpm-kept-").FullName;
            try
            {
                var work = Path.Combine(dir, "a.FDB");
                File.Copy(Path.Combine(folder, "safe20-RC-PN-asis.FDB"), work); File.SetAttributes(work, FileAttributes.Normal);
                var engine = new OfflineEtabs(ProgramModelOpen.ReadItself(work)!.Model);
                // A field of a line spring that the .FDB has no place for (its colour, used here before, is written since 2026-12-23).
                void Extra(string value)
                {
                    if (value == "A") Run(engine, "define_spring", new { kind = "line", name = "KC", values = new { U2 = 1.0, R1 = 1.0 }, extras = new { Color = "Cyan" } });
                    engine.Edit(m => m.DefinitionTables![StructureExtras.SpringTable("line")].Single(r => r["Name"] == "KC")["CPM test field"] = value);
                }
                // The file beside cannot be written (a folder has its name): the save goes on, says so, and can be done again.
                Extra("A");
                Directory.CreateDirectory(SafeKept.FileFor(work));
                Run(engine, "define_spring", new { kind = "line", name = "LK", values = new { U2 = 1.0, R1 = 1.0 } });
                var said = engine.SaveIntoOpenedFile() ?? "";
                Check(said.StartsWith("Saved", StringComparison.Ordinal) && said.Contains("was not written", StringComparison.Ordinal) && engine.Unsaved, "the file beside that was not written is not said: " + said);
                Directory.Delete(SafeKept.FileFor(work));
                said = engine.SaveIntoOpenedFile() ?? "";
                Check(said.Contains("the Engine's file beside it is saved", StringComparison.Ordinal) && File.Exists(SafeKept.FileFor(work)) && !engine.Unsaved, "it is not saved the second time: " + said);
                // A change of the .FDB alone gives the file beside its new stamp, so the rows still come back.
                Run(engine, "define_spring", new { kind = "line", name = "LK2", values = new { U2 = 1.0, R1 = 1.0 } });
                engine.SaveIntoOpenedFile();
                var again = ProgramModelOpen.ReadItself(work)!;
                Check(SafeKept.All(again.Model).Any(x => x.Name == "KC" && x.Row.GetValueOrDefault("CPM test field") == "A") && again.Notes.Count == 1, "the rows are not back after a save of something else: " + string.Join("; ", again.Notes));
                // A change that neither file takes, with a kept one: refused as it is alone.
                engine.Edit(m => (m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))["CPM test table"] = [new() { ["Name"] = "x" }]);
                var alone = Fails(() => engine.SaveIntoOpenedFile());
                Extra("B");
                var both = Fails(() => engine.SaveIntoOpenedFile());
                Check(alone.Length > 0 && both == alone, $"the kept change hid the other: '{alone}' / '{both}'");
                // Changed by another program since: said when it is opened.
                using (var f = new FileStream(work, FileMode.Append)) f.WriteByte(0);
                if (ProgramModelOpen.ReadItself(work) is { } changed) Check(changed.Notes.Count == 2 && !SafeKept.All(changed.Model).Any(), "the open does not say that the rows were kept aside");
            }
            finally { Directory.Delete(dir, true); }
        });

        // The forms check of 2026-12-23 on the real page (SAFE 20.1's Load Case Data, overwrites, temperature loads).
        yield return ("safe kept 12-23: a load case's floor cracking follows its new name, goes with it, and leaves with a changed type", () =>
        {
            var link = New("flat_slab", Edges(0.3, new { slab_thickness = 0.2, column_size = 0.3 }));
            var m = link.Model;
            void Case(string name, string type = "Nonlinear Static", string was = "") => Run(link, "define_load_case", new { name, was, type, loads = new[] { new { pattern = "Dead", factor = 1.0 } } });
            string Rows() => string.Join(", ", (link.Model.DefinitionTables?.GetValueOrDefault(SafeKept.Prefix + SafeKept.CrackedCase) ?? []).Select(r => r["Name"]));
            void Crack(string name) => Run(link, "define_table_rows", new { table = SafeKept.Prefix + SafeKept.CrackedCase, name, rows = new[] { new Dictionary<string, string> { ["Cracking Analysis"] = "Cracked (Short Term)", ["Maximum Iterations"] = "30" } } });
            Case("A"); Crack("A");
            Case("B", was: "A");
            Check(Rows() == "B", "a renamed case lost its floor cracking: " + Rows());
            Case("A");
            Check(Rows() == "B", "a new case took the old name's floor cracking: " + Rows());
            Case("B", "Linear Static");
            Check(Rows() == "", "a linear case keeps floor cracking: " + Rows());
            Crack("A"); Run(link, "delete_definition", new { kind = "load_case", name = "A" });
            Check(Rows() == "", "a deleted case leaves its floor cracking for the next of its name: " + Rows());
        });
        yield return ("safe kept 12-23: a case given nothing new keeps the file's own lines", () =>
        {
            var link = New("flat_slab", Edges(0.3, new { slab_thickness = 0.2, column_size = 0.3 }));
            void Case(string program, double factor)
            {
                link.Model.Target = program;
                Run(link, "define_load_case", new { name = "N", type = "Nonlinear Static", loads = new[] { new { pattern = "Dead", factor } } });
            }
            Case("safe", 1);
            var c = link.Model.LoadCases.Find(x => x.Name == "N")!;
            c.Lines.Add(["RESULTSSAVED", "\"Final\""]);
            Case("safe", 1);
            Check(link.Model.LoadCases.Find(x => x.Name == "N")!.Lines.Exists(l => l[0] == "RESULTSSAVED"), "an unchanged case lost the file's lines, so the .FDB refuses the save");
            Case("safe", 1.5);
            Check(AnalysisDefs.ReadCase(link.Model.LoadCases.Find(x => x.Name == "N")!).Loads.Single().Factor == 1.5, "a changed load is not taken");
        });
        yield return ("safe kept 12-23: beam overwrites are set on several beams in one step and go with a deleted beam", () =>
        {
            var link = New("flat_slab_perimeter_beams", Edges(0.3, new { slab_thickness = 0.2, column_size = 0.3 }));
            var beams = link.Model.LineAssigns.Where(a => link.Model.Line(a.Label)!.Kind == LineKind.Beam).Take(2).Select(a => a.Label + "@" + a.Story).ToArray();
            var before = link.Revision;
            Run(link, "define_table_rows", new { table = SafeKept.Prefix + SafeKept.BeamOverwrites, name = beams[0], names = beams, rows = new[] { new { LLRF = "0.8" } } });
            Check(link.Revision == before + 1 && SafeKept.Of(link.Model).Count(x => x.Row["LLRF"] == "0.8") == 2, "two beams are not set in one step");
            Run(link, "delete_objects", new { frames = new[] { beams[0] } });
            Check(link.Model.DefinitionTables![SafeKept.Prefix + SafeKept.BeamOverwrites].Single()["Unique Name"] == beams[1], "a deleted beam leaves its overwrites for the next beam of its name");
        });
        yield return ("safe kept 12-23: Add to Existing Temperature sums, each object has its own gradient, and a gradient changes with the units", () =>
        {
            var link = New("flat_slab_perimeter_beams", Edges(0.3, new { slab_thickness = 0.2, column_size = 0.3 }));
            var o = link.Model.LineAssigns.Where(a => link.Model.Line(a.Label)!.Kind == LineKind.Beam).Take(2).Select(a => a.Label + "@" + a.Story).ToArray();
            string Temp(int i) => string.Join(" + ", link.Model.LineLoads.Where(l => l.Object + "@" + l.Story == o[i] && E2kText.Value(l.Tokens, "TYPE") == "TEMP").Select(l => E2kText.Value(l.Tokens, "T") + "/" + (E2kText.Value(l.Tokens, "TEMPGRAD") ?? "0")));
            void Load(string how, double t, params double[] g) => Run(link, "assign_object_loads", g.Length > 0 ? new { kind = "frame_temperature", pattern = "Dead", objects = o, how, values = new { temperature = t }, gradients = g } : (object)new { kind = "frame_temperature", pattern = "Dead", objects = o, how, values = new { temperature = t } });
            Load("replace", 15, 10, 20);
            Check(Temp(0) == "15/10" && Temp(1) == "15/20", "each beam's own gradient: " + Temp(0) + ", " + Temp(1));
            Load("add", 4);
            Check(Temp(0) == "19/10" && Temp(1) == "19/20", "added to: " + Temp(0) + ", " + Temp(1));
            Check(Fails(() => Load("replace", 1, 5)).Contains("one number for each object", StringComparison.Ordinal), "a gradient short was taken");
            var inches = ModelUnits.Convert(link.Model, new CsiProMax.Model.Units { Force = "LB", Length = "IN", Temperature = "F" });
            var l0 = inches.LineLoads.First(l => l.Object + "@" + l.Story == o[0] && E2kText.Value(l.Tokens, "TYPE") == "TEMP").Tokens;
            Check(E2kText.TryNumber(E2kText.Value(l0, "TEMPGRAD"), out var g) && Near(g, 10 * 1.8 * 0.0254), "10 C/m is not 0.4572 F/in: " + string.Join(" ", l0));
            Load("add", -19, -10, -20);
            Check(Temp(0) == "" && Temp(1) == "", "loads that cancel are still there: " + Temp(0) + ", " + Temp(1));
        });
        yield return ("safe kept 12-23: Load Case Data, Floor Cracking and Temperature check before they change anything", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var w in new[] { "program === \"safe\" && args ? [] : Object.entries(etabsCaseRows(st))", "const more = safeCaseNotHeld(st); if (more.length) return formError(d,",
                "const bad = key === \"safe-floor-cracking\" ? safeCrackRow(st) : null; if (typeof bad === \"string\")", "return etaLoadCall({kind, pattern: pat, objects: n, how, values: {temperature: (top + bot) / 2}, gradients});",
                "(st.v._FloorCrack || hadCrack)" })
                Check(html.Contains(w, StringComparison.Ordinal), "a SAFE form changes the model before it is checked, or not at all: " + w);
        });
    }

    /// <summary>What the forms keep follows its item (checked on the Engine's page against SAFE 20.1's RC-PN, 2026-12-23).</summary>
    public static IEnumerable<(string, Action)> Follows()
    {
        yield return ("safe kept 12-23: a renamed, reshaped or deleted section, slab or line spring takes its form's values with it", () =>
        {
            var link = Filled(); var m = link.Model; var conc = m.Materials.First(x => x.Type == "Concrete").Name;
            Dictionary<string, string>? Row(string table, string name) => m.DefinitionTables?.GetValueOrDefault(SafeKept.Prefix + table)?.Find(r => r.GetValueOrDefault("Name") == name);
            const string rect = SafeKept.Sections + "Concrete Rectangular", circle = SafeKept.Sections + "Concrete Circle", tee = SafeKept.Sections + "Concrete Tee", ell = SafeKept.Sections + "Concrete L", panel = "Column Drop Panel Slab Property";
            Run(link, "define_shell_type", new { name = "SK2", was = "SK", kind = "slab", slab_type = "Slab", thickness = 0.2, material = conc });
            Check(Row(SafeKept.Slabs, "SK") is null && Row(SafeKept.Slabs, "SK2")?["Effective Thickness 12"] == "0.17" && Row(rect, "CK")![panel] == "SK2", "a renamed slab lost its thicknesses, or its drop panels");
            Check(Fails(() => Run(link, "delete_definition", new { kind = "shell_section", name = "SK2" })).Contains("drop panels", StringComparison.Ordinal), "a drop panel's slab was deleted");
            Run(link, "define_frame_section", new { name = "CK2", was = "CK", kind = "column", depth = 0.4, width = 0.4, material = conc });
            Check(Row(rect, "CK") is null && Row(rect, "CK2")?[panel] == "SK2", "a renamed column lost its drop panel");
            Run(link, "define_frame_shape", new { name = "CK3", was = "CK2", shape = "Concrete Circle", material = conc, dims = new { D = 0.5 } });
            Check(Row(rect, "CK2") is null && Row(circle, "CK3")?[panel] == "SK2", "a rectangle made a circle lost its drop panel");
            Run(link, "define_frame_shape", new { name = "CK3", was = "CK3", shape = "Concrete Tee", material = conc, dims = new { D = 0.6, B = 1.0, TF = 0.2, TW = 0.3 } });
            Check(Row(circle, "CK3") is null && Row(tee, "CK3") is null, "a tee kept a drop panel");
            Run(link, "define_table_rows", new { table = SafeKept.Prefix + tee, name = "CK3", rows = new[] { new Dictionary<string, string> { ["Flange Dimension Option"] = "User Specified", ["Flange Width"] = "1.2", ["Slab Depth"] = "0.2" } } });
            Run(link, "define_frame_shape", new { name = "CK3", was = "CK3", shape = "Concrete L", material = conc, dims = new { D = 0.6, B = 1.0, TF = 0.2, TW = 0.3 } });
            Check(Row(ell, "CK3")?["Flange Width"] == "1.2", "a tee made an L lost its design flange");
            Run(link, "delete_definition", new { kind = "frame_section", name = "CK3" }); Run(link, "delete_definition", new { kind = "shell_section", name = "SK2" });
            Check(Row(ell, "CK3") is null && Row(SafeKept.Slabs, "SK2") is null, "a deleted item left its row for the next one of its name");

            var beam = m.LineAssigns.First(a => m.Line(a.Label)!.Kind == LineKind.Beam);
            Run(link, "define_spring", new { kind = "line", name = "L1", values = new { U2 = 900.0, R1 = 5.0 }, extras = new { Color = "Cyan" } });
            Run(link, "define_table_rows", new { table = SafeKept.Prefix + SafeKept.LineSprings, name = "L1", rows = new[] { new Dictionary<string, string> { ["Nonlinear Option for U2"] = "Elasto-Plastic", ["Tension Strength"] = "5" } } });
            Run(link, "assign_frame_data", new { objects = new[] { beam.Label + "@" + beam.Story }, spring = "L1" });
            Run(link, "define_spring", new { kind = "line", name = "L2", was = "L1", values = new { U2 = 900.0, R1 = 5.0 } });
            Check(PropertyDefs.Springs(m).Where(s => s.Kind == "line").Select(s => s.Name).SequenceEqual(["L2"]) && PropertyDefs.Value(beam.Extra, "SPRINGPROP") == "L2" && Row(SafeKept.LineSprings, "L2")?["Tension Strength"] == "5"
                && m.DefinitionTables![StructureExtras.SpringTable("line")].Single()["Name"] == "L2", "a renamed line spring lost its beam or its values");
        });
        yield return ("safe forms 12-23: Section Type is no loss at the save when the rebar says it, and an unused column is a column in the .f2k", () =>
        {
            StructuralModel With(string? type)
            {
                var link = Filled(rows: false); var conc = link.Model.Materials.First(x => x.Type == "Concrete").Name;
                Run(link, "define_frame_shape", new { name = "CK", was = "CK", shape = "Concrete Rectangular", material = conc, dims = new { D = 0.4, B = 0.4 }, extras = new Dictionary<string, string> { ["DesignType"] = type ?? "" } });
                return link.Model;
            }
            Check(CsiProMax.ProgramFiles.EdbSave.ObjectTableRefusals(With(null), With("Column")).Count == 0, "OK in a column's form is refused at the save");
            Check(CsiProMax.ProgramFiles.EdbSave.ObjectTableRefusals(With(null), With("Beam")).Count == 1, "a type the rebar does not say is lost in silence");
            Check(CsiTableText.Parse(F2kWriter.Write(With("Column")).Text).First(t => t.Key.Equals(SafeKept.Sections + "Concrete Rectangular", StringComparison.OrdinalIgnoreCase)).Value.Find(r => r["Name"] == "CK")!["Design Type"] == "Column", "an unused column is a beam in the .f2k");
        });
        yield return ("safe forms 12-23: the property forms read the file's units, type and bars, and send no colour that was not picked", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var w in new[] { "lb: \"lb\"", "if (!extras.DesignType && safeRebar.TYPE)", "if (program === \"safe\" && !colorSet) delete ex.Color;", "if (!colorSet) delete e.Color;", "async function safeBeamDesignNow(cur)",
                "!safeDrop && safeDes, copy && cur)", "q(d, \"#dpOn\").checked) dps.selectedIndex = -1", "b.onclick = () => hmMaterials())", "return listForm(\"Define Materials\"", "{kind, name: nm, was, values, extras}" })
                Check(html.Contains(w, StringComparison.Ordinal), "the form lacks: " + w);
        });
    }

    static bool E2kReads(StructuralModel m) { var back = F2kReader.Read(F2kWriter.Write(m).Text).Model; return back.AreaAssigns.Count == m.AreaAssigns.Count && back.PointLoads.Count == m.PointLoads.Count && SlabDefs.Tendons(back).Count == SlabDefs.Tendons(m).Count; }

    /// <summary>A small SAFE model with one of each item, and what the forms set on it.</summary>
    static OfflineEtabs Filled(bool rows = true)
    {
        var link = New("flat_slab_perimeter_beams", Edges(0.3, new { slab_thickness = 0.2, column_size = 0.3 }));
        Run(link, "define_shell_type", new { name = "SK", kind = "slab", modeling = "ShellThick", slab_type = "Slab", thickness = 0.2, material = link.Model.Materials.First(x => x.Type == "Concrete").Name });
        Run(link, "define_frame_section", new { name = "CK", kind = "column", depth = 0.4, width = 0.4, material = link.Model.Materials.First(x => x.Type == "Concrete").Name });
        if (!rows) return link;
        var beam = link.Model.LineAssigns.First(a => link.Model.Line(a.Label)!.Kind == LineKind.Beam);
        void Row(string table, string name, Dictionary<string, string> row) => Run(link, "define_table_rows", new { table = SafeKept.Prefix + table, name, rows = new[] { row } });
        Row(SafeKept.Slabs, "SK", new() { ["Orthotropic?"] = "Yes", ["Effective Thickness 1"] = "0.2", ["Effective Thickness 2"] = "0.15", ["Effective Thickness 12"] = "0.17" });
        Row(SafeKept.Sections + "Concrete Rectangular", "CK", new() { ["Column Drop Panel?"] = "Yes", ["Automatic Drop Panel Column 2-Axis"] = "2.4", ["Automatic Drop Panel Column 3-Axis"] = "2.4", ["Column Drop Panel Slab Property"] = "SK" });
        Row(SafeKept.BeamOverwrites, beam.Label + "@" + beam.Story, new() { ["LLRF"] = "0.8" });
        Row(SafeKept.Modeling, "", new() { ["Two Dimensional Only"] = "No", ["Rigid Diaphragm At Top"] = "Yes", ["Ignore Vertical Offsets"] = "No" });
        return link;
    }
}
