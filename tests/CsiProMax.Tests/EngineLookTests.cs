using System.Text.RegularExpressions;

/// <summary>
/// The Engine's window and forms look like the CSI programs' own (Ahmed 2026-12-23: "the forms shape, the cursor, the
/// colours are way far"). What was measured on the pictures of ETABS 23.2, SAP2000 26.3 and SAFE 20.1 stays as measured.
/// </summary>
static class EngineLookTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));

        yield return ("engine look: Windows's arrow everywhere, never a hand; the upright arrow while drawing", () =>
        {
            var hands = Regex.Matches(page, @"cursor:\s*(pointer|help)\b").Count;
            Check(hands == 0, hands + " places show a hand or a question mark, which no CSI program does");
            Check(page.Contains(".pane.drawing canvas{cursor:url("), "Draw mode does not change the pointer");
        });

        yield return ("engine look: forms that stay open have a red close button, SAP2000's Assign forms their grey buttons", () =>
        {
            var tool = new Regex(Regex.Match(page, @"const toolForm = /(.+)/i;").Groups[1].Value.Replace("\\/", "/"), RegexOptions.IgnoreCase);
            foreach (var title in new[] { "Frame Assignment - Insertion Point", "Joint Assignment - Restraints", "Replicate", "Set View Options" })
                Check(tool.IsMatch(title), title + " is pictured with square corners and a red close button");
            foreach (var title in new[] { "Define Materials", "Material Property Data", "Load Cases", "Frame Properties" })
                Check(!tool.IsMatch(title), title + " is pictured as a common form");
            Check(page.Contains(".dlg.tool .dt .x{") && page.Contains("#c75050"), "the red close button is gone");
            Check(page.Contains(".dlg.wpf"), "SAP2000's Assign forms have no look of their own");
        });

        yield return ("engine look: each program's own colours in the model windows", () =>
        {
            Check(Regex.IsMatch(page, "column: \"#4254a0\""), "ETABS draws its frames in #4254a0");
            Check(page.Contains("const sapInk = {column: \"#0000ff\""), "SAP2000 draws its frames in blue");
        });

        yield return ("engine look: SAP2000's Model Explorer has its own names", () =>
        {
            foreach (var name in new[] { "Coordinate Systems", "Foundations", "Other Definitions" })
                Check(page.Contains("\"" + name + "\""), "the explorer has no " + name);
        });

        yield return ("engine look: SAP2000's toolbars are in SAP2000's own order", () =>
        {
            var bar = Regex.Match(page, @"const at = k => [\s\S]*?""grow""\];").Value;
            var order = new[] { "at(\"new\")", "at(\"save\")", "[\"print\"", "at(\"lock\")", "at(\"run\")", "at(\"zoom\")", "[\"hand\"", "[\"walk\"", "at(\"txy\")", "at(\"dispopt\")", "at(\"loads\")", "at(\"undef\")", "\"dsteel\"" };
            var last = -1;
            foreach (var item in order)
            {
                var here = bar.IndexOf(item, StringComparison.Ordinal);
                Check(here > last, item + " is missing from SAP2000's toolbar or out of its place");
                last = here;
            }
        });

        yield return ("engine look: Properties of Object is a sheet in ETABS and a ruled grid in SAP2000, which has no stories", () =>
        {
            Check(page.Contains("#pobj .g2{gap:0") && page.Contains(":root[data-program=sap2000] #pobj .g2{"), "the box has lost its own look");
            Check(!Regex.IsMatch(page, "type=\"number\"[^>]*sapPobjShow"), "a number box shows SAP2000's \"0.\" as nothing");
            Check(page.Contains("${program === \"sap2000\" ? \"\" : `<span>Stories</span>"), "SAP2000's box asks for stories");
        });

        yield return ("engine look: ETABS's pan and zoom pointers, its draw modes on the tabs, and Properties of Object under the explorer", () =>
        {
            Check(page.Contains(".pane.panning canvas{cursor:url(") && page.Contains(".pane.zooming canvas{cursor:url("), "Pan or the rubber band zoom has no pointer of its own");
            Check(page.Contains("Line Draw Mode\" : tool === \"d:floor\"") && page.Contains("Area Draw Mode"), "the view's tab does not name the draw mode");
            Check(page.Contains("program === \"etabs\" && !hm.pobjFloat"), "Properties of Object is not docked under the Model Explorer in ETABS");
        });

        yield return ("engine look: SAP2000's drawing boxes, Model Explorer and Options > Colors are row for row as pictured", () =>
        {
            Check(page.Contains("qsec: [\"sec\", \"rel\", \"ang\", \"spacing\", \"n\", \"dir\", \"first\", \"last\"]"), "Quick Draw Secondary Beams' rows are not SAP2000's");
            var tree = Regex.Match(page, @"const sapModel = [\s\S]*?, true\);").Value;
            var last = -1;
            foreach (var name in new[] { "Project Information", "Design Preferences", "Tendon Sections", "Cable Sections", "Solid Properties", "Reinforcement Bar Sizes", "Link/Support Properties", "Frequency-Dependent Link Properties", "Hinge Properties", "Foundation Assemblies", "Joint Restraints", "Joint Patterns", "Named Property Sets", "Load Combos", "Floor Vibration Excitation Sets", "Generalized Displacements", "Pushover Parameter Sets", "Named Sets" })
            {
                var here = tree.IndexOf("\"" + name + "\"", StringComparison.Ordinal);
                Check(here > last, name + " is missing from SAP2000's Model Explorer or out of its place");
                last = here;
            }
            foreach (var name in new[] { "Area Fill Face 5", "Springs/NLLinks", "Quick Color Scheme", "Interaction Ratios", "Design/Rating Status", "Diagram Fill" })
                Check(page.Contains(name), "SAP2000's colour forms lack " + name);
        });

        // Found 2026-12-23: only "names" was read, so Pinned, the angle and the offsets never reached a quick brace.
        yield return ("engine look: what the Properties of Object box sets reaches what each drawing tool drew", () =>
        {
            var read = Regex.Match(page, @"function newNames\(r\) \{.*").Value;
            foreach (var key in new[] { "names", "frames", "braces", "areas", "joints" })
                Check(read.Contains("r." + key), "newNames does not read " + key);
            Check(page.Contains("await pobjAfter(newNames(") && page.Contains("await sapPobjAfter(newNames("), "a program's box does not take the new objects from newNames");
        });
    }
}
