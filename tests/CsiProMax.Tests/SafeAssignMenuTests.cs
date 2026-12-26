using System;
using System.Collections.Generic;
using System.IO;

/// <summary>
/// SAFE 20.1's Assign menu forms in the Engine (pictures field/reference-forms/safe/Assign, Ehab's PC 2026-12-15): ETABS's
/// Assign forms without what SAFE has not, and SAFE's own temperature, insertion point, release and wall mesh details.
/// </summary>
static class SafeAssignMenuTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("safe assign: SAFE models get SAFE's Assign menu and forms as pictured", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            Check(html.Contains("if (program === \"safe\") m.Assign = safeAssignMenu();", StringComparison.Ordinal), "SAFE models do not get SAFE's Assign menu");
            Check(html.Contains("const safeAssignOff = new Set([\"jDiaphragms\", \"jPanelZone\", \"fTCLimits\", \"fHinges\", \"fHingeOw\", \"fPier\", \"fSpandrel\"", StringComparison.Ordinal) && html.Contains("x[0] !== \"Link\"", StringComparison.Ordinal), "SAFE's Assign menu keeps links, hinges, piers or spandrels");
            Check(html.Contains("if (program === \"safe\") return safeTemperature(shell, defs, u);", StringComparison.Ordinal) && html.Contains("<legend>Object Temperature Change</legend>", StringComparison.Ordinal), "SAFE's temperature forms are not SAFE's");
            Check(html.Contains("<label${program === \"safe\" ? \" hidden\" : \"\"}><input type=\"checkbox\" id=\"iT\"", StringComparison.Ordinal) && html.Contains("<label${program === \"safe\" ? \" hidden\" : \"\"}><input type=\"checkbox\" id=\"ipT\"", StringComparison.Ordinal), "SAFE's insertion point forms show the stiffness transform box");
            Check(html.Contains("${program === \"safe\" ? \"None\" : \"Default\"}: No Meshing for Straight Walls", StringComparison.Ordinal), "SAFE's wall mesh form is not SAFE's");
            // ETABS's own picture shows them live too (Frame Releases Partial Fixity 1 none), so the form greys them in neither (2026-12-26).
            Check(html.Contains("d.querySelectorAll(\"[data-i],[data-j]\").forEach(x => { if (none) x.checked = false; });", StringComparison.Ordinal) && !html.Contains("x.disabled = none", StringComparison.Ordinal), "SAFE's release boxes are not live");
        });
    }
}
