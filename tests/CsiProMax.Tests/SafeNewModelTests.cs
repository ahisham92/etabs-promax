using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;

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
                "if (program === \"safe\") { const no = safeTemplateRefusal(f, plan.kind); if (no) return formError(f, no); }", "if (plan.safe) Object.assign(quick, plan.safe, {diaphragm: \"none\"});",
                "return `SAFE's ${name} template is not built yet: where SAFE puts its slab, drop panels and columns needs a SAFE 20.1 save of this template." })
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
    }
}
