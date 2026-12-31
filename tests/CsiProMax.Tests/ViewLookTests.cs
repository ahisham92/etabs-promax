using CsiProMax.Model;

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
