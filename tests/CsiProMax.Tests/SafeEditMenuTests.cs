/// <summary>
/// SAFE 20.1's Edit menu and its forms in the Engine (pictures field/reference-forms/safe/Edit, Ehab's PC 2026-12-15):
/// Edit Grid System Data (grid systems only), Replicate without a Story tab, no Edit Links.
/// </summary>
static class SafeEditMenuTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("safe edit: SAFE models get the Edit menu with Edit Grid Systems... (grid systems only), Replicate without Story and no Edit Links", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            Check(html.Contains("if (program === \"safe\") m.Edit = safeEditMenu();", StringComparison.Ordinal), "SAFE models do not get SAFE's Edit menu");
            Check(html.Contains("eteEditMenu().filter(x => !x || x[0] !== \"Edit Links\").map(x => x && x[1] === \"m:storyGrid\" ? [\"Edit Grid Systems...\", \"m:storyGrid\"] : x)", StringComparison.Ordinal), "SAFE's Edit menu is not ETABS's less Edit Links, with Edit Grid Systems");
            Check(html.Contains("dialog(\"Edit Story and Grid System Data\", `<fieldset ${safe ? \"hidden\" : \"\"}><legend>Story Data</legend>", StringComparison.Ordinal) && html.Contains("if (safe) d.querySelector(\".dt b\").textContent = \"Edit Grid System Data\";", StringComparison.Ordinal), "SAFE's Edit Grid System Data still shows stories");
            Check(html.Contains("${program === \"safe\" ? \"\" : `<button data-page=\"story\">Story</button>`}", StringComparison.Ordinal), "SAFE's Replicate still has a Story tab");
        });
    }
}
