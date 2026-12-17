/// <summary>
/// SAP2000 26.3's Display menu, Show Object Load Assigns forms and Show Tables (Choose Tables) in the Engine, as
/// pictured on Ahmed's PC 2026-12-17 (field/reference-forms/sap2000/Display). Display changes nothing in the model, so
/// the page is checked item for item.
/// </summary>
static class SapDisplayMenuTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static string Fn(string html, string head)
    {
        var at = html.IndexOf(head, StringComparison.Ordinal);
        Check(at > 0, "no " + head);
        return html[at..html.IndexOf("\n}\n", at, StringComparison.Ordinal)];
    }
    static void InOrder(string body, string what, params string[] parts)
    {
        var last = -1;
        foreach (var o in parts)
        {
            var i = body.IndexOf(o, StringComparison.Ordinal);
            Check(i > last, what + ": " + o + (i < 0 ? " is missing" : " is out of SAP2000's order"));
            last = i;
        }
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("sap display: the Display menu and Show Object Load Assigns submenu are SAP2000 26.3's item for item", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            InOrder(Fn(html, "function sapDisplayMenu(has)"), "Display menu", "[\"Show Undeformed Shape\", \"r:model\", \"F4\"]", "[\"Show Misc Object Assigns\"", "[\"Show Misc Element Assigns\"",
                "[\"Show Object Load Assigns\", [[\"Joint...\"", "[\"Frame...\"", "[\"Cable...\"", "[\"Tendon...\"", "[\"Area...\"", "[\"Solid...\"", "[\"Link...\"", "[\"Load Pattern...\"", "[\"Load Case...\"",
                "[\"Show Element Load Assigns\"", "[\"Show Paths...\"", "[\"Show Load Case Tree...\"", "[\"Show Deformed Shape...\", \"dlg:deformed\", \"F6\"", "[\"Show Forces/Stresses\"",
                "[\"Show Virtual Work Diagram...\"", "[\"Show Influence Lines...\"", "[\"Show Response Spectrum Curves...\"", "[\"Show Plot Functions...\", \"xy:history\", \"F12\"",
                "[\"Show Static Pushover Curve...\"", "[\"Show Hinge Results...\"", "[\"Show Floor Vibration Results\"", "[\"Show Tables...\", \"tables\", \"Ctrl+T\"]",
                "[\"Save Named Display...\"", "[\"Show Named Display...\"", "[\"Show Named View...\"");
            Check(html.Contains("if (program === \"sap2000\" && window.cpmLive) return sapDisplayMenu(has);", StringComparison.Ordinal), "the SAP2000 Display menu is not used on SAP2000 models");
            Check(html.Contains("if (name.startsWith(\"sdl:\")) return sapDisplay(name.slice(4));", StringComparison.Ordinal), "the Display actions are not wired");
        });
        yield return ("sap display: Display Load Assigns forms and SAP2000's Choose Tables (Named Sets, Table Formats File, Options/Preferences Data)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            var loads = Fn(html, "function sapShowLoads(kind)");
            foreach (var part in new[] { "Display Load Assigns - ", "Load Pattern Name", "Resolve Forces in this Coordinate System", "Load Type" })
                Check(loads.Contains(part, StringComparison.Ordinal), "Display Load Assigns lacks " + part);
            var ct = Fn(html, "function etrChooseTables");
            foreach (var part in new[] { "sapT = !ed && program === \"sap2000\"", "<button disabled>Save Named Set...</button>", "<button disabled>Delete Named Set...</button>", "Table Formats File...", "Current Table Formats File:  ", "\"Program Default\"", "\"Options/Preferences Data\"" })
                Check(ct.Contains(part, StringComparison.Ordinal), "SAP2000 Choose Tables lacks " + part);
        });
    }
}
