/// <summary>
/// SAFE 20.1's Select forms in the Engine, as pictured on Ehab's PC 2026-12-15 (field/reference-forms/safe/Select):
/// Select by Object Type (SAFE's own list, strips, tendons, support lines and slab rebar by layer), Select by Slab
/// Property (Slabs, None first, no filter) and Select by Groups (ALL). Select changes no model, so the page is checked.
/// </summary>
static class SafeSelectMenuTests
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
            Check(i > last, what + ": " + o + (i < 0 ? " is missing" : " is out of SAFE's order"));
            last = i;
        }
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("safe select: SAFE models get the Select menu, with SAFE 20.1's Object Type, Slab Property and Groups forms (Select pictures)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            Check(html.Contains("if (program === \"safe\") m.Select = etsSelectMenu();", StringComparison.Ordinal), "SAFE models do not get the Select menu");
            InOrder(html[html.IndexOf("const etsKindsSafe", StringComparison.Ordinal)..], "Select by Object Type", "\"Joints\"", "\"Columns\"", "\"Beams\"", "\"Braces\"", "\"Null Lines\"", "\"Walls\"", "\"Floors\"", "\"Null Areas\"", "\"Openings\"",
                "\"Strips Layer A\"", "\"Strips Layer B\"", "\"Strips Layer Other\"", "\"Tendons Layer A\"", "\"Tendons Layer B\"", "\"Tendons Layer Other\"", "\"Slab Panels\"",
                "\"Support Lines Layer A\"", "\"Support Lines Layer B\"", "\"Support Lines Layer Other\"", "\"Slab Rebars Layer A\"", "\"Slab Rebars Layer B\"", "\"Slab Rebars Layer Other\", \"rebarO\"]];");
            var form = Fn(html, "async function etsForm(what)");
            Check(form.Contains("program === \"safe\" ? etsKindsSafe : etsKinds", StringComparison.Ordinal), "SAFE's object types are not used on SAFE models");
            Check(form.Contains("etsList(\"Select by Slab Property\", \"Slabs\", [\"None\", ...list]", StringComparison.Ordinal), "Select by Slab Property is not SAFE's");
            Check(form.Contains("all = program === \"safe\" ? \"ALL\" : \"All\"", StringComparison.Ordinal), "SAFE's ALL group is not spelt as SAFE has it");
            var sub = Fn(html, "function etsSub(de)");
            Check(sub.Contains("...(safe ? [] : [0, [\"Link/Support Properties...\"", StringComparison.Ordinal) && sub.Contains("...(safe ? [] : [[\"Pier Labels...\"", StringComparison.Ordinal), "SAFE models still offer links, piers or spandrels in Select");
            Check(html.Contains("select[multiple],select[size]:not([size=\"1\"]){height:auto}", StringComparison.Ordinal), "list boxes show one row only");
        });
    }
}
