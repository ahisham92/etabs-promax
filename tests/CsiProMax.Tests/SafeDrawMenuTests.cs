/// <summary>
/// SAFE 20.1's Draw menu and Snap Options in the Engine (pictures field/reference-forms/safe/Draw, Ehab's PC 2026-12-15):
/// ETABS's Draw menu without what SAFE has not, and Snap Options with SAFE's own defaults.
/// </summary>
static class SafeDrawMenuTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("safe draw: SAFE models get ETABS's Draw menu without links, work planes, developed elevations, wall stacks, cladding and strain gauges; Snap Options has SAFE 20.1's defaults", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            Check(html.Contains("if (program === \"safe\") m.Draw = safeDrawMenu();", StringComparison.Ordinal), "SAFE models do not get SAFE's Draw menu");
            Check(html.Contains("new Set([\"d:link\", \"m:edx:devel\", \"m:edx:stack\", \"m:edx:clad\", \"m:etn:lineGauge\", \"m:etn:quadGauge\", \"m:etwp\"])", StringComparison.Ordinal), "SAFE's Draw menu keeps what SAFE has not");
            Check(html.Contains("const snapDefSafe = {...snapDef, smart: true, arch: true, fineM: 1.2192, nudgeM: 1.2192, selTol: 3, snapTol: 12};", StringComparison.Ordinal), "Snap Options lacks SAFE 20.1's defaults");
            Check(html.Contains("const snapKey = () => program === \"safe\" ? \"cpm-snap-safe\" : \"cpm-snap\";", StringComparison.Ordinal) && !html.Contains("localStorage.setItem(\"cpm-snap\"", StringComparison.Ordinal), "SAFE's Snap Options are not kept apart from ETABS's");
            Check(html.Contains("x[1].filter(y => !y || y[1] !== \"d:qbrace\")", StringComparison.Ordinal), "SAFE's Draw menu shows braces (the Modeler check keeps them off)");
            Check(html.Contains("try { snapLoad(); } catch (e) {}", StringComparison.Ordinal), "the model's program does not pick its Snap Options");
        });
    }
}
