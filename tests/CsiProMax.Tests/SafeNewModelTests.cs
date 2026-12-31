using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;

/// <summary>
/// SAFE 20.1's File > New Model (Ehab's pictures File/New Model Quick Templates and Structural Geometry and Properties
/// for ..., 2026-12-21): the Story Dimensions box, SAFE's ten tiles, its template forms, and the build with one floor at
/// the Model Datum story and columns below and above it.
/// </summary>
static class SafeNewModelTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static string Html() => File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("safe new model 12-21: Quick Templates and the Structural Geometry forms are SAFE's as pictured", () =>
        {
            var html = Html();
            foreach (var w in new[] { "[\"two_way_or_ribbed_slab\", \"Two Way or Ribbed Slab\"], [\"waffle_slab\", \"Waffle Slab\"], [\"single_footing\", \"Single Footing\"], [\"combined_footing\", \"Combined Footing\"], [\"base_mat\", \"Base Mat\"]];",
                "${(program === \"safe\" ? nmSafeTemplates : nmTemplates).map(", "<span>Model Datum</span>${num(\"qDat\", df.h)}<span>Story Height Above</span>${num(\"qHa\", df.h)}<span>Story Height Below</span>${num(\"qHbl\", df.hb)}",
                "<span>Model Datum Name</span>${txt(\"qDn\", \"Story1\")}<span>Name of Story Above</span>${txt(\"qAn\", \"Story2\")}<span>Name of Story Below</span>${txt(\"qBn\", \"Base\")}",
                "Uniform Grid Spacing${safeInfo(", "${program === \"safe\" ? \"<span></span>\" : '<span class=\"dis\">Specify Data for Grid Lines</span>'}",
                "const dia = program === \"safe\" ? \"\" : `<fieldset><legend>Floor Diaphragm Rigidity</legend>", "waffle_slab: {restraints: \"fixed\", drop_size: us ? 6.5 : 3},",
                "single_footing: {...pats, ...edges(6), ...soil, ...pm(\"\", 200, 100)},", "base_mat: {...pats, ...edges(3), ...soil, dead_p: F(200), live_p: F(100)},",
                "<span>Vertical Load, P (${w})</span>", "<span>Typical Point Load (Dead)</span>", "<legend>Load Spacing</legend>", "<legend>Load Values</legend>", "Slab Thickness</span>${num(\"footing_thickness\", u.S)}<span>Subgrade Modulus</span>",
                "if (q(f, \"#tSpec\")) q(f, \"#tSpec\").closest(\".nmrow\").remove();", "q(f, '[data-k=\"s_gravcol\"]').value = \"A-GravCol\"; q(f, '[data-k=\"s_gravbm\"]').value = \"A-GravBm\";",
                "if (plan.safe) Object.assign(quick, plan.safe, {diaphragm: \"none\"});",
                "if (quick.add_pt && f.safePt) Object.assign(quick, safePtQuick(", "dialog(\"Quick Tendon Layout\",", "<span>Tendon Property</span>${pick(\"pt_property\", [\"Tendon1\"])}",
                "program === \"safe\" ? [\"slab\", await safeSlabCode(init.conc)] : [\"concrete\", init.conc]", "|| nmSafeTemplates.find(t => t[0] === kind) || [kind,", "if (program === \"safe\" && /_edge$/.test(k) && n < 0)",
                "if ((o.value === \"Deck1\") !== (o.parentNode.dataset.k === \"s_deck\")) o.remove();" })
                Check(html.Contains(w, StringComparison.Ordinal), "SAFE's New Model is not as pictured: " + w);
        });
        yield return ("safe new model 12-21: a SAFE template builds one floor at the Model Datum story, columns below and above, the base named and placed as Story Dimensions say", () =>
        {
            object Grids(string first, int n, double step) => Enumerable.Range(0, n).Select(i => new { label = first == "A" ? ((char)('A' + i)).ToString() : (i + 1).ToString(), at = i * step }).ToArray();
            var link = new OfflineEtabs();
            var args = new { title = "S", program = "safe", template = "flat_slab", x_grids = Grids("A", 3, 8), y_grids = Grids("1", 3, 8),
                story_data = new[] { new { name = "Story1", height = 3.0 }, new { name = "Story2", height = 3.0 } },
                quick = new { slab_thickness = 0.2, column_size = 0.3, drop_panels = false, restraints = "fixed", diaphragm = "none", base_name = "Footing", base_elevation = 1.5, floor_story = "Story1" } };
            ModelerTools.All.Single(x => x.Name == "new_model").Run(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, link);
            var m = link.Model;
            Check(m.Stories.Select(s => s.Name).SequenceEqual(new[] { "Footing", "Story1", "Story2" }) && Math.Abs(m.Stories[0].Elevation - 1.5) < 1e-9, "the base is not Name of Story Below at Model Datum less Story Height Below");
            Check(m.AreaAssigns.Count > 0 && m.AreaAssigns.All(a => a.Story == "Story1"), "the floor is not on the Model Datum story only");
            Check(m.LineAssigns.Count(a => a.Story == "Story1") == 9 && m.LineAssigns.Count(a => a.Story == "Story2") == 9, "the columns are not below and above the floor");
            Check(m.Diaphragms.All(d => !m.AreaAssigns.Any(a => a.Diaphragm == d.Name)), "a SAFE floor got a diaphragm");
        });
        // Every template with values, bays and story names of its own (12-23, on the page in U.S. and metric units): each saved as
        // .FDB from the start file, whose one story is named Story1, and read back with its objects, loads, sizes and springs.
        const string edges = "\"left_edge\":0.4,\"right_edge\":0.5,\"top_edge\":0.6,\"bottom_edge\":0.7,\"floor_story\":\"Floor\",\"base_name\":\"Found\",\"base_elevation\":1,\"diaphragm\":\"none\",";
        const string soil = edges + "\"footing_thickness\":0.75,\"subgrade\":40000,\"load_size\":0.5,";
        const string slab = edges + "\"slab_thickness\":0.23,\"column_size\":0.41,\"dead_load\":1.7,\"live_load\":3.3,\"restraints\":\"fixed\",";
        StructuralModel Built(OfflineEtabs link, string template, string quick, string above = "Roof")
        {
            ModelerTools.All.Single(x => x.Name == "new_model").Run(JsonDocument.Parse("{\"title\":\"S\",\"program\":\"safe\",\"template\":\"" + template + "\",\"x_grids\":[{\"label\":\"A\",\"at\":0},{\"label\":\"B\",\"at\":6},{\"label\":\"C\",\"at\":13.5}],\"y_grids\":[{\"label\":\"1\",\"at\":0},{\"label\":\"2\",\"at\":5},{\"label\":\"3\",\"at\":12}],"
                + "\"story_data\":[{\"name\":\"Floor\",\"height\":4},{\"name\":\"" + above + "\",\"height\":3.5}],\"quick\":{" + quick.TrimEnd(',') + "}}").RootElement, link);
            return link.Model;
        }
        void Saved(string template, string quick, Action<StructuralModel> check, string above = "Roof")
        {
            var dir = Directory.CreateTempSubdirectory("cpm-safe-new-").FullName;
            try
            {
                var link = new OfflineEtabs();
                var m = Built(link, template, quick, above);
                check(m);
                link.SaveAsProgramFile(Path.Combine(dir, "new.FDB"));
                var back = ProgramModelOpen.Open(Path.Combine(dir, "new.FDB")).Model;
                Check(back.Stories.Select(x => x.Name).SequenceEqual(new[] { "Found", "Floor", above }), "the stories came back as " + string.Join(", ", back.Stories.Select(x => x.Name)));
                Check(back.Areas.Count == m.Areas.Count && back.Lines.Count == m.Lines.Count && back.PointLoads.Count == m.PointLoads.Count && back.AreaLoads.Count == m.AreaLoads.Count, "objects or loads lost");
                check(ModelUnits.Convert(back, m.Units));
                // A second template goes in after the first, over the file the first was saved into.
                Check(Built(link, "single_footing", soil + "\"dead_p\":210,").Areas.Count == 1, "the second template kept something of the first");
            }
            finally { Directory.Delete(dir, true); }
        }
        yield return ("safe new model 12-23: a footing with story names of its own saves as .FDB with its loads, their size and its spring", () =>
            Saved("combined_footing", soil + "\"load_direction\":\"Y\",\"load_spacing\":5.5,\"l1_dead_p\":210,\"l1_dead_mx\":11,\"l2_live_p\":120,\"l2_live_my\":24,", m =>
            {
                var a = m.Areas.Single().PointNames.Select(n => m.Point(n)!).ToList();
                Check(Math.Abs(a.Min(p => p.X) + 0.4) < 1e-6 && Math.Abs(a.Max(p => p.X) - 0.5) < 1e-6 && Math.Abs(a.Min(p => p.Y) + 0.7) < 1e-6 && Math.Abs(a.Max(p => p.Y) - 6.1) < 1e-6, "the footing does not reach the edge distances from its loads");
                double V(PointLoad l, string k) => CsiProMax.E2k.E2kText.TryNumber(CsiProMax.E2k.E2kText.Value(l.Tokens, k), out var v) ? v : 0;
                var (one, two) = (m.PointLoads.Single(l => l.Pattern == "Dead"), m.PointLoads.Single(l => l.Pattern == "Live"));
                Check(Math.Abs(V(one, "FZ") + 210) < 1e-6 && Math.Abs(V(one, "MX") - 11) < 1e-6 && Math.Abs(V(two, "FZ") + 120) < 1e-6 && Math.Abs(V(two, "MY") - 24) < 1e-6, "the loads are not as typed");
                Check(Math.Abs(m.Point(two.Object)!.Y - 5.5) < 1e-6, "the second load is not at the spacing");
                var size = m.PointAssigns.Single(p => p.Point == one.Object).Tables![AssignTables.JointForceSize].Single();
                Check(Math.Abs(double.Parse(size["XDim"], System.Globalization.CultureInfo.InvariantCulture) - 0.5) < 1e-6, "the load size is not as typed");
                Check(CsiProMax.Checks.ModelChecks.Run(m).TrueForAll(f => f.Check != "supports"), "a footing on springs is said to have no supports");
            }));
        yield return ("safe new model 12-23: a story above named as the start file's own (Story1) saves as .FDB", () => Saved("flat_slab", slab, m => Check(m.LineAssigns.Count == 18, "columns lost"), "Story1"));
        yield return ("safe new model 12-23: a metric slab with Add P/T saves as .FDB, its tendons in it, and its patterns are loaded", () =>
            Saved("flat_slab", slab + "\"add_pt\":true,\"pt_a_layout\":\"Banded\",\"pt_a_band\":1.5,\"pt_b_layout\":\"Distributed\",\"pt_b_spacing\":1,\"pt_cgs_top\":0.04,\"pt_cgs_bottom\":0.03,", m =>
            {
                var t = SlabDefs.Tendons(m);
                Check(t.Count(x => x.Layer == "A") == 15 && t.Count(x => x.Layer == "B") == 15, "the tendons are not five a band and one a metre");
                Check(CsiProMax.Checks.ModelChecks.Run(m).TrueForAll(f => !f.Message.Contains("PT-", StringComparison.Ordinal)), "a tendon's pattern is said to have no loads");
            }));
        yield return ("safe new model 12-23: a beam with no width and a part of a secondary beam are refused, not built", () =>
        {
            foreach (var (template, quick, said) in new[] { ("flat_slab_perimeter_beams", "\"beam_y_width\":0,", "beam width"), ("two_way_or_ribbed_slab", "\"beam_x_width\":0,", "beam width"), ("steel_deck", "\"secondary_number\":2.5,", "whole number") })
                try { Built(new OfflineEtabs(), template, slab + quick); Check(false, template + " was built with " + quick); }
                catch (Exception ex) when (ex.Message.Contains(said, StringComparison.Ordinal)) { }
        });
        yield return ("safe new model 12-23: a point load's size for punching goes into the .f2k and comes back", () =>
        {
            var m = Built(new OfflineEtabs(), "single_footing", soil + "\"dead_p\":210,\"live_p\":110,");
            var text = CsiProMax.F2k.F2kWriter.Write(m).Text;
            Check(text.Contains("\"X Dimension\"=0.5   \"Y Dimension\"=0.5", StringComparison.Ordinal), "the .f2k has no load size");
            var back = CsiProMax.F2k.F2kReader.Read(text).Model;
            Check(back.PointAssigns.Any(p => p.Tables?.GetValueOrDefault(AssignTables.JointForceSize) is { Count: 2 } rows && rows.All(r => r["XDim"] == "0.5" && r["YDim"] == "0.5")), "the load size did not come back from the .f2k");
        });
    }
}
