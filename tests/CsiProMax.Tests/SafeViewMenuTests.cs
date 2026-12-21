using System;
using System.Collections.Generic;
using System.IO;

/// <summary>
/// SAFE 20.1's View menu forms in the Engine (pictures field/reference-forms/safe/View, Ehab's PC 2026-12-15): Set View
/// Options with SAFE's three tabs, Set View Limits without a story range, and the Grid System Data form SAFE titles
/// Set View Options.
/// </summary>
static class SafeViewMenuTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("safe view: SAFE models get SAFE's View menu, Set View Options tabs, Set View Limits and grid data form", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            Check(html.Contains("if (program === \"safe\") m.View = safeViewMenu();", StringComparison.Ordinal), "SAFE models do not get SAFE's View menu");
            Check(html.Contains("[\"Set View Limits...\", \"m:etv:limits\"]", StringComparison.Ordinal), "SAFE's View menu lacks Set View Limits");
            Check(html.Contains("kb(\"tendon\", \"Tendon\"), kb(\"strip\", \"Design Strips\"), kb(\"rebar\", \"Slab Rebar\"), kb(\"supportline\", \"Support Lines\"), kb(\"slabpanel\", \"Slab Panels\")", StringComparison.Ordinal), "General lacks SAFE's objects");
            Check(html.Contains("<legend>Layers to Show for Tendons/Strips/Slab Rebars/Support Lines</legend>", StringComparison.Ordinal), "General lacks the layers to show");
            Check(html.Contains("box(\"Tendon Objects\", items(asgItems.safeT))", StringComparison.Ordinal) && html.Contains("[\"tElong\", \"Elongation\"]", StringComparison.Ordinal), "Other Assignments lacks SAFE's tendon objects");
            Check(html.Contains("const safeViewOff = [\"supportline\", \"slabpanel\", \"layerO\"];", StringComparison.Ordinal), "SAFE's opening view options are not SAFE's");
            Check(html.Contains("dialog(safe ? \"Set View Limits\" : \"Set Building View Limits\"", StringComparison.Ordinal), "Set View Limits is not SAFE's");
            Check(html.Contains("dialog(safe ? \"Set View Options\" : \"Grid System Data\"", StringComparison.Ordinal) && html.Contains("<legend>Model Datum, Story Heights, Reference Points</legend>", StringComparison.Ordinal), "SAFE's grid data form is not SAFE's");
            Check(html.Contains("if (program === \"safe\" && !cyl) return etGridData(", StringComparison.Ordinal), "SAFE's grids do not open the grid data form");
        });
    }
}
