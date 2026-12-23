using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.CsiTables;
using CsiProMax.E2k;
using CsiProMax.F2k;
using CsiProMax.Model;

/// <summary>
/// The last SAFE forms, built without a SAFE save or picture of what they write (Ahmed 2026-12-23): the footing, mat and P/T
/// templates of File > New Model, and the values the Engine keeps itself (Core SafeKept), which go into the .f2k and into a
/// file beside the .FDB, are read back, and are said at each save. docs/NOT-PROVEN.md lists them.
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
            Check(all.Count(t => t.Layer == "A") == 6 && all.Count(t => t.Layer == "B") == 12, $"the tendons are not two a band and one a spacing: {all.Count(t => t.Layer == "A")}, {all.Count(t => t.Layer == "B")}");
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
        yield return ("safe kept 12-23: every form's OK works, none says it needs a save", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var w in new[] { "async function safeSectionAfter(", "function safeQuickTendons(", "function safeCrackRow(", "safeKeptSet(\"Slab Property Definitions\", name, orthRow)", "safeKeptSet(\"Spring Property Definitions - Line Springs\", nm, epRow)",
                "safeLine ? [[\"U2\", \"Vertical\", lu], [\"R1\", \"Rotational\", ru]]", "gradient: +((top - bot) / t)", "table: safeKeptT(t), name: \"\", rows: [v]", "layer: S.tLayer, strands: 1" })
                Check(html.Contains(w, StringComparison.Ordinal), "the form lacks: " + w);
            foreach (var w in new[] { "safeTemplateRefusal", "are not captured from a SAFE save", "Tendon Layer B is not written", "is not saved yet: no SAFE 20.1 save" })
                Check(!html.Contains(w, StringComparison.Ordinal), "a form still refuses: " + w);
        });
        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is not { Length: > 0 } folder || !File.Exists(Path.Combine(folder, "safe20-RC-PN-asis.FDB"))) yield break;
        yield return ("safe20 kept 12-23: a .FDB saved with only such rows is not refused, says them, and opens with them again", () =>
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
                Check(said.Contains(slab + "'s orthotropic thicknesses", StringComparison.Ordinal), "the save does not say it: " + said);
                Check(SafeKept.Of(ProgramModelOpen.ReadItself(work)!.Model).Single().Row["Effective Thickness 2"] == "8", "the thickness is not there after opening again");
                // What the other forms write goes into the .FDB itself: the line spring's Vertical and Rotational, a frame's gradient.
                Run(engine, "define_spring", new { kind = "line", name = "LK", values = new { U2 = 1.0, R1 = 1.0 }, extras = new { NonlinOpt2 = "Compression Only", NonlinOpt3 = "None", Color = "Cyan" } });
                said = engine.SaveIntoOpenedFile() ?? "";
                Check(PropertyDefs.Springs(ProgramModelOpen.ReadItself(work)!.Model).Exists(s => s.Name == "LK" && Near(s.Values["R1"], 1)), "the line spring is not in the .FDB: " + said);
                Check(said.Contains("spring LK's nonlinear option", StringComparison.Ordinal) && ProgramModelOpen.ReadItself(work)!.Model.DefinitionTables![StructureExtras.SpringTable("line")].Single()["NonlinOpt2"] == "Compression Only", "its nonlinear option is not kept: " + said);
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
