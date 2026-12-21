/// <summary>
/// SAFE 20.1's Display menu and its Show Frame Loads and Choose Tables for Display forms in the Engine (pictures
/// field/reference-forms/safe/Display, Ehab's PC 2026-12-15).
/// </summary>
static class SafeDisplayMenuTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("safe display: SAFE models get ETABS's Display menu without what SAFE has not; Show Frame Loads and Choose Tables for Display as SAFE 20.1 shows them", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            Check(html.Contains("if (program === \"safe\" && window.cpmLive) return safeDisplayMenu(has);", StringComparison.Ordinal), "SAFE models do not get SAFE's Display menu");
            Check(html.Contains("const drop = /Performance Check|Energy|Story Response|Response Spectrum|Quick Hysteresis|Pushover|Hinge Results|Floor Vibration|Diaphragm Forces/;", StringComparison.Ordinal), "SAFE's Display menu keeps what SAFE has not");
            var at = html.IndexOf("safeFrame: [", StringComparison.Ordinal);
            Check(at > 0, "Show Frame Loads has no SAFE list");
            var list = html[at..html.IndexOf("shell:", at, StringComparison.Ordinal)];
            Check(list.Contains("\"Temperature Values at Top\"", StringComparison.Ordinal) && list.Contains("\"Temperature Values at Bottom\"", StringComparison.Ordinal) && !list.Contains("Gradient", StringComparison.Ordinal) && !list.Contains("Wind", StringComparison.Ordinal), "Show Frame Loads is not SAFE 20.1's");
            Check(html.Contains("}[program === \"safe\" && kind === \"frame\" ? \"safeFrame\" : kind];", StringComparison.Ordinal), "SAFE models do not get SAFE's Show Frame Loads");
            Check(html.Contains("${sapT || safeT ? `<input type=\"checkbox\" id=\"ctUsed\" checked hidden>`", StringComparison.Ordinal), "SAFE's Choose Tables for Display still offers Show if Used in Model");
            Check(html.Contains("tables selected)` : \"\";", StringComparison.Ordinal), "SAFE's Choose Tables for Display lacks the branch counts");
        });
    }
}
