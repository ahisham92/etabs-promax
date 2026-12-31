using CsiProMax.Model;
using System.Text.RegularExpressions;

/// <summary>
/// The view settings that were kept but changed nothing on the screen (Ahmed 2026-12-31: "colour and line thickness
/// settings"): Graphics Colors, Graphics Preferences and the Engine's own Line Thickness now reach the views, in the
/// three programs.
/// </summary>
static class ViewLookTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));

        yield return ("view look: the colours and lines set in the forms reach the views, for every program", () =>
        {
            Check(page.Contains("...look.ink, ...look.out}"), "the views do not take the colours set");
            Check(page.Contains("if (window.cpmLive) lookLoad();"), "the colours are not read when a model opens");
            Check(page.Contains("lookTables.test((args || {}).table"), "a colour form's OK does not draw the views again");
            Check(page.Contains(": look.minLine * dpr)"), "Minimum Screen Line Thickness changes nothing");
            Check(page.Contains("[\"Line Thickness...\", \"m:look:lines\"]") && page.Contains("if (a === \"look:lines\") return lookLines();"), "Line Thickness is not in Engine Commands");
        });

        yield return ("view look: Anti-Aliasing, Constant Line Thickness and Shading are taken by the program's form name", () =>
        {
            var m = new StructuralModel { Target = ProgramOptions.Etabs };
            ProgramForms.Set(m, "Preferences - Graphics", new Dictionary<string, string> { ["AntiAliasing"] = "No", ["ShrinkFactor"] = "60" });
            var row = m.DefinitionTables!["Preferences - Graphics"][0];
            Check(row.Count == 2 && row.Any(x => x.Key.StartsWith("AntiAliasing") && x.Value == "No"), "Anti-Aliasing was refused or misplaced");
        });

        yield return ("view look: the pointer shows an object's assignments, and a picked object blinks", () =>
        {
            Check(page.Contains("for (const it of asgItems[o.type])") && page.Contains("jointTip(at.j)"), "the tip says nothing of the assignments");
            Check(page.Contains("[\"Details on Hover...\", \"m:look:hover\"]"), "what the tip shows cannot be chosen");
            Check(page.Split("if ((vFlag & 16) != 0) c = vec3(1.0, 0.45, 0.0);").Length == 4, "the blink is not drawn on faces, lines and edges");
            Check(page.Contains("function zoomTo(p, ids) {\n  blinkObjs(ids);") || page.Contains("function zoomTo(p, ids) {\r\n  blinkObjs(ids);"), "Zoom to an object does not make it blink");
        });

        yield return ("view look: Show Rendered View draws the view ray traced, and credits where it came from", () =>
        {
            Check(page.Contains("[\"Show Rendered View (Ray Tracing)\", \"m:look:rays\"]"), "ETABS's Show Rendered View is greyed again");
            Check(page.Contains("\"Rendered View (Ray Tracing)...\", \"m:look:rays\""), "SAP2000 and SAFE models have no way to it");
            Check(page.Contains("From Cobalt, by Joey (cubicrootofi)"), "the author is not named");
            Check(page.Contains("function rayWorker()") && page.Contains("function rayCard(S)"), "it runs on only one of the graphics card and the processor");
            Check(!Regex.IsMatch(page, "WebGL(1|Renderer)|THREE\\."), "a drawing library came along with it");
        });

        yield return ("view look: a screen colour changed keeps the printers' colours", () =>
        {
            const string table = "Options - Colors - Display";
            var m = new StructuralModel { Target = ProgramOptions.Etabs, DefinitionTables = new() { [table] = [new() { ["DeviceType"] = "Screen", ["ColorBeams"] = "Blue" }, new() { ["DeviceType"] = "Printer", ["ColorBeams"] = "Black" }] } };
            ProgramForms.Set(m, table, new Dictionary<string, string> { ["ColorBeams"] = "255" });
            var rows = m.DefinitionTables![table];
            Check(rows.Count == 2 && rows[0]["ColorBeams"] == "255" && rows[1]["ColorBeams"] == "Black", "the printer's row was lost");
        });
    }
}
