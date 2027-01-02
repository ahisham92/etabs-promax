using System.Text.Json;
using System.Text.Json.Nodes;
using ACadSharp;
using ACadSharp.Entities;
using ACadSharp.Tables;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CSMath;

/// <summary>
/// The architectural plan behind the Engine's views (Ahmed 2026-12-31: for ETABS, SAP2000 and SAFE models): a drawing read as
/// lines with its blocks drawn out, from DXF and from DWG, and the window's own part of it.
/// </summary>
static class ArchPlanTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static bool Near(double a, double b) => Math.Abs(a - b) < 1e-6 * Math.Max(1, Math.Abs(b));
    static double Length(double x, double y) => Math.Sqrt(x * x + y * y);

    /// <summary>The points of the paths on one layer.</summary>
    static List<double[]> On(JsonNode answer, string layer)
    {
        var plan = JsonNode.Parse(answer.ToJsonString())!; // as the window gets it
        var at = plan["layers"]!.AsArray().Select(l => l!["name"]!.GetValue<string>()).ToList().IndexOf(layer);
        return [.. plan["paths"]!.AsArray().Where(p => (int)p![0]!.GetValue<double>() == at).Select(p => p!.AsArray().Skip(1).Select(v => v!.GetValue<double>()).ToArray())];
    }

    static CadDocument Drawing()
    {
        var doc = new CadDocument();
        var walls = new Layer("A-WALL") { Color = new ACadSharp.Color(1) }; var doors = new Layer("A-DOOR"); var round = new Layer("A-ROUND");
        doc.Layers.Add(walls); doc.Layers.Add(doors); doc.Layers.Add(round);
        doc.Entities.Add(new Line { StartPoint = new XYZ(0, 0, 0), EndPoint = new XYZ(6000, 0, 0), Layer = walls });
        doc.Entities.Add(new Circle { Center = new XYZ(1000, 2000, 0), Radius = 300, Layer = round });
        // A door in a block of its own, its line on layer 0: put in at (2000, 0), turned a quarter, twice the size.
        var block = new BlockRecord("DOOR"); doc.BlockRecords.Add(block);
        block.Entities.Add(new Line { StartPoint = new XYZ(0, 0, 0), EndPoint = new XYZ(900, 0, 0) });
        doc.Entities.Add(new Insert(block) { InsertPoint = new XYZ(2000, 0, 0), Rotation = Math.PI / 2, XScale = 2, YScale = 2, Layer = doors });
        return doc;
    }

    static JsonNode Tool(string path) => ArchPlan.All.Single(t => t.Name == "read_plan_drawing").Run(JsonDocument.Parse(JsonSerializer.Serialize(new { path })).RootElement, new OfflineEtabs());

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("architectural plan: lines, circles and blocks come out as paths on their layers", () =>
        {
            var plan = ArchPlan.Paths(Drawing(), "a.dxf");
            Check(On(plan, "A-WALL") is [[0, 0, 6000, 0]], "the wall: " + plan["paths"]!.ToJsonString());
            var circle = On(plan, "A-ROUND").Single();
            for (var i = 0; i < circle.Length; i += 2) Check(Math.Abs(Length(circle[i] - 1000, circle[i + 1] - 2000) - 300) < 0.01, "the circle's corners are off it");
            Check(Near(circle[0], circle[^2]) && Near(circle[1], circle[^1]), "the circle is not closed");
            // The block's line is on layer 0, so it takes the layer the block was put in on.
            var door = On(plan, "A-DOOR").Single();
            Check(Near(door[0], 2000) && Math.Abs(door[1]) < 1e-6 && Near(door[2], 2000) && Near(door[3], 1800), "the door: " + string.Join(", ", door));
        });
        yield return ("architectural plan: an arc in a polyline, a half ellipse and a spline follow their curves", () =>
        {
            var doc = new CadDocument();
            var poly = new LwPolyline(); // a half circle of radius 1 from (0, 0) to (2, 0): a bulge of 1, below the line
            poly.Vertices.Add(new LwPolyline.Vertex(new XY(0, 0)) { Bulge = 1 }); poly.Vertices.Add(new LwPolyline.Vertex(new XY(2, 0)));
            doc.Entities.Add(poly);
            var half = On(ArchPlan.Paths(doc, "a"), "0").Single();
            for (var i = 0; i < half.Length; i += 2) Check(Math.Abs(Length(half[i] - 1, half[i + 1]) - 1) < 1e-5 && half[i + 1] < 1e-6, $"the arc's point {half[i]}, {half[i + 1]}");

            doc = new CadDocument();
            var curve = new Spline { Degree = 2 }; // one span of degree 2: the parabola through (0, 0), (1, 1), (2, 0)
            curve.ControlPoints.AddRange([new XYZ(0, 0, 0), new XYZ(1, 2, 0), new XYZ(2, 0, 0)]); curve.Knots.AddRange([0, 0, 0, 1, 1, 1]);
            doc.Entities.Add(curve);
            var on = On(ArchPlan.Paths(doc, "a"), "0").Single();
            Check(on.Length == 18 && Near(on[8], 1) && Near(on[9], 1), "the spline's middle: " + string.Join(", ", on));
            for (var i = 0; i < on.Length; i += 2) Check(Math.Abs(on[i + 1] - on[i] * (2 - on[i])) < 1e-6, "the spline leaves its parabola");

            doc = new CadDocument();
            doc.Entities.Add(new Ellipse { Center = new XYZ(5, 5, 0), EndPoint = new XYZ(0, 4, 0), RadiusRatio = 0.5, StartParameter = 0, EndParameter = Math.PI });
            var oval = On(ArchPlan.Paths(doc, "a"), "0").Single();
            for (var i = 0; i < oval.Length; i += 2) Check(Math.Abs(Math.Pow((oval[i] - 5) / 2, 2) + Math.Pow((oval[i + 1] - 5) / 4, 2) - 1) < 1e-5, "a point is off the ellipse");
        });
        yield return ("architectural plan: the same drawing from a DXF and a DWG file, and a file that cannot be read says so", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-plan-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
            try
            {
                foreach (var ending in new[] { ".dxf", ".dwg" })
                {
                    var file = Path.Combine(folder, "plan" + ending);
                    if (ending == ".dxf") { using var w = new ACadSharp.IO.DxfWriter(file, Drawing(), false); w.Write(); }
                    else { using var w = new ACadSharp.IO.DwgWriter(file, Drawing()); w.Write(); }
                    var plan = Tool(file);
                    Check(On(plan, "A-WALL").Count == 1 && On(plan, "A-DOOR").Count == 1 && On(plan, "A-ROUND").Count == 1, ending + ": " + plan["layers"]!.ToJsonString());
                    Check(plan["layers"]!.AsArray().Any(l => l!["name"]!.GetValue<string>() == "A-WALL" && l["color"]?.GetValue<string>() == "#ff0000") && plan["layers"]!.AsArray().Any(l => l!["name"]!.GetValue<string>() == "A-DOOR" && l["color"] is null), ending + ": the layers' colours");
                    Check(On(plan, "A-WALL")[0].SequenceEqual([0d, 0, 6000, 0]), ending + ": the wall moved");
                }
                var bad = Path.Combine(folder, "bad.dwg"); File.WriteAllText(bad, "not a drawing");
                foreach (var (path, say) in new[] { (bad, "could not be read"), (Path.Combine(folder, "gone.dxf"), "There is no file"), (Path.Combine(folder, "a.pdf"), ".dxf or a .dwg") })
                    try { Tool(path); Check(false, path + " was taken"); } catch (ToolInputException ex) { Check(ex.Message.Contains(say), ex.Message); }
            }
            finally { Directory.Delete(folder, true); }
        });
        yield return ("a .dwg is given to the .dxf imports as the text of the same drawing", () =>
        {
            var file = Path.Combine(Path.GetTempPath(), "cpm-dwg-" + Guid.NewGuid().ToString("N") + ".dwg");
            try
            {
                using (var w = new ACadSharp.IO.DwgWriter(file, Drawing())) w.Write();
                var asked = JsonDocument.Parse(JsonSerializer.Serialize(new { path = file })).RootElement;
                var text = FileMenuTools.All.Single(t => t.Name == "read_text_file").Run(asked, null!)["text"]!.GetValue<string>().Replace("\r", "");
                Check(text.Contains("SECTION") && text.Contains("\nLINE\n") && text.Contains("A-WALL") && text.Contains("6000"), text[..Math.Min(400, text.Length)]);
            }
            finally { File.Delete(file); }
        });
        yield return ("architectural plan: the views draw it, Snap Options' Arch. Layer snaps to it, and SAP2000 and SAFE have it in Engine Commands", () =>
        {
            var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            foreach (var text in new[] { "if (opt.arch) archDraw(p, M);", "if (opt.arch) archDraw2D(p, g, M);", "snapOpt.arch && opt.arch ? archNear(", "[\"Architectural Plan Options...\", \"m:arch:options\", \"\", !archHere().length]",
                         "[\"Architectural Plan Background (.dxf/.dwg)...\", \"m:arch:import\"]", "if (a === \"arch:options\") return archLayers();", "<th style=\"width:27%\">Visibility</th>", ">Deselect All</button>", " Delete All</label>", "tool === \"open_model_file\")) { archForget();" })
                Check(page.Contains(text, StringComparison.Ordinal), "the page lacks " + text);
        });
    }
}
