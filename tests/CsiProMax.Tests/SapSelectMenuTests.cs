/// <summary>
/// SAP2000 26.3's Select menu and its forms in the Engine, as pictured on Ahmed's PC 2026-12-17
/// (field/reference-forms/sap2000/Select). Select changes nothing in the model, so there is no .SDB save to check: the
/// page is checked item for item and form by form.
/// </summary>
static class SapSelectMenuTests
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
        yield return ("sap select: Deselect's pointer, line and 3D Box take objects off, a measurement stays readable, and the other faults of the full test of 0.5.3, File to Options (2027-01-02)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html")).Replace("\r", "");
            foreach (var part in new[] { "[\"Deselect\", pickOffs(etsSub(true))]", "[\"Deselect\", pickOffs(sapSelSub(true)), \"\", none]", "act(de ? \"t:select:off\" : \"t:select\")" })
                Check(html.Contains(part, StringComparison.Ordinal), "the Deselect menu still selects: " + part);
            foreach (var fn in new[] { "function boxSelectNow(", "function lineSelectNow(" })
                Check(Fn(html, fn).Contains("pickOff ? sel.delete(id) : sel.add(id)", StringComparison.Ordinal) && Fn(html, fn).Contains("pickLeft();", StringComparison.Ordinal), fn + " does not take objects off");
            Check(Fn(html, "function scheduleHover(").Contains("measureSays() ? etv.said", StringComparison.Ordinal), "moving the mouse wipes the measured length");
            Check(html.Contains("case \"card\": return etoForm(\"video\");", StringComparison.Ordinal), "SAP2000's Graphics Card(s) Information opens nothing");
            Check(!Fn(html, "async function etoAct(a)").Contains(": k}: ${v", StringComparison.Ordinal), "a tick of ETABS's Options is said by its name in the file");
            // Forms as high and wide as the program's (F28 to F39 of that test).
            foreach (var part in new[] { "const jlAlike = {\"select by slab property\"", "const jlWordSmall = ", "\"Open Model File\"", "SAP2000 Model Files (*.sdb)", "StruCAD*3D model file (*.*)", "SACS model file (*.*)" })
                Check(html.Contains(part, StringComparison.Ordinal), "missing: " + part);
        });
        yield return ("sap select: the Select menu and its Select/Deselect submenu are SAP2000 26.3's item for item (Select menu.jpg, Select submenu.jpg, Properties, Assignments and Coordinate Specification submenus)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            InOrder(Fn(html, "function sapSelectMenu()"), "Select menu", "[\"Select\", sapSelSub(false)]", "[\"Deselect\", pickOffs(sapSelSub(true)), \"\", none]", "[\"Select Using Tables\"", "[\"Invert Selection\", \"selInvert\", \"Ctrl+K\", none]",
                "[\"Get Previous Selection\", \"selPrev\", \"Ctrl+J\"", "[\"Clear Selection\", \"selNone\", \"Ctrl+Q\", none]");
            InOrder(Fn(html, "function sapSelSub(de)"), "Select submenu", "[\"Pointer/Window\"", "[\"Poly\", t(\"poly\"), \"Ctrl+Shift+O\"]", "[\"Intersecting Poly\", t(\"ipoly\"), \"Ctrl+Shift+P\"]", "[\"Intersecting Line\", \"t:iline\", \"Ctrl+Shift+L\"]",
                "[\"Coordinate Specification\", [[\"3D Box\"", "[\"Specified Coordinate Range...\"", "[\"Click Joint in XY Plane\"", "[\"Click Joint in XZ Plane\"", "[\"Click Joint in YZ Plane\"", "[\"Select Lines Parallel To\"",
                "[\"Properties\", [[\"Material Properties...\"", "[\"Frame Sections...\"", "[\"Cable Properties...\"", "[\"Tendon Properties...\"", "[\"Area Sections...\"", "[\"Solid Properties...\"", "[\"Link Properties...\"", "[\"Frequency Dependent Link Properties...\"",
                "[\"Assignments\", [[\"Joint Supports...\"", "[\"Joint Constraints...\"", "[\"Groups...\", f(\"groups\"), \"Ctrl+G\"]", "[\"Labels...\", f(\"labels\"), \"Ctrl+B\"]", "[\"All\"");
            Check(!Fn(html, "function sapSelSub(de)").Contains("Object Type", StringComparison.Ordinal), "SAP2000 26.3 Plus has no Select > Object Type");
            Check(html.Contains("if (program === \"sap2000\") m.Select = sapSelectMenu();", StringComparison.Ordinal), "the SAP2000 Select menu is not used on SAP2000 models");
            Check(html.Contains("if (a.startsWith(\"sps:\")) return sapSelForm(a.slice(4));", StringComparison.Ordinal), "the Select forms are not wired");
            Check(html.Contains("{k: \"selInvert\", j: \"selPrev\", q: \"selNone\", g: \"m:sps:s:groups\", b: \"m:sps:s:labels\"}", StringComparison.Ordinal), "Ctrl+K/J/Q/G/B do not work on SAP2000 models");
        });
        yield return ("sap select: the Select forms are SAP2000 26.3's (Frame Section Properties, Groups, Labels, Specified Coordinate Range, Supported Joints pictures) with Select, Deselect and Close", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            var list = Fn(html, "function sapSelList(");
            InOrder(list, "list form", "<legend>Filter</legend>", "Clear Filter", "<legend>${esc(legend)}</legend>", "[\"Select\",", "[\"Deselect\",", "[\"Close\"]");
            var form = Fn(html, "async function sapSelForm(a)");
            foreach (var part in new[] { "sapSelList(\"Select by Frame Section Properties\", \"Frame Section Properties\"", "sapSelList(\"Select by Groups\", \"Groups\"", "list.unshift(\"ALL\")", "\"Link Frequency Dependent Properties 01 - General\"" })
                Check(form.Contains(part, StringComparison.Ordinal), "the Select forms lack " + part);
            InOrder(Fn(html, "function sapSelLabels()"), "Select by Labels", "dialog(\"Select by Labels\"", "<legend>Select This Type of Object</legend>", "Object Type", "<legend>Select Options</legend>", "Select a Single Object",
                "Select Multiple Objects by Specifying Increment", "Select Multiple Objects from List", "Select This Object", "Reset Form to Default Values");
            InOrder(Fn(html, "function sapSelRange()"), "Select by Specified Coordinate Range", "[\"Point\", \"Frame\", \"Cable\", \"Tendon\", \"Area\", \"Solid\", \"Link\"]", "\"Not Limited\"", "\"Between Two Values\"", "\"Outside of Two Values\"", "\"At a Single Value\"",
                "dialog(\"Select by Specified Coordinate Range\"", "<legend>Coordinate System</legend>", "<legend>Select All Objects That Are</legend>", "Entirely Inside the Specified Selection Volume", "Entirely or Partially Inside the Specified Selection Volume",
                "<legend>Select These Types of Objects</legend>", "[\"X\", \"Y\", \"Z\"].map(axis)", "Reset Form to Default Values");
            InOrder(Fn(html, "async function sapSelSupports()"), "Select Supported Joints", "[\"U1\", \"R1\", \"U2\", \"R2\", \"U3\", \"R3\"]", "\"Restraints\"", "\"Joint Springs\"", "\"Line Spring Support Joints\"", "\"Area Spring Support Joints\"", "\"Solid Spring Support Joints\"", "\"One-Joint Links\"",
                "dialog(\"Select Supported Joints\"", "\"Joint Local\"", "<legend>Supported DOFs</legend>", "<legend>Include in Selection</legend>", "Reset Form to Default Values");
        });
    }
}
