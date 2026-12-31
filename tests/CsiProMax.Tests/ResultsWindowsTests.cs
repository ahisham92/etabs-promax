using System.Text.RegularExpressions;
using CsiProMax.Assistant.Tools;

/// <summary>
/// The results windows of the Viewer and the Engine (Ahmed 2026-12-31): pushover target points, response spectrum curves of joints,
/// combined story response, hinges, energy, walking vibration, usage ratios, cracks, soil pressure, diaphragm forces, strip deflections.
/// </summary>
static class ResultsWindowsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("results windows: the numbers by hand, and ETABS 23.2's own pushover target points (ASCE 41-13, EC 8, NTC 2008)", () =>
        {
            var root = SourceText.Root(); var html = File.ReadAllText(Path.Combine(root, "src/CsiProMax.Viewer/viewer.html"));
            int a = html.IndexOf("// ---- Results windows (Ahmed 2026-12-31", StringComparison.Ordinal), b = html.IndexOf("// ---- the results windows' numbers end here ----", StringComparison.Ordinal);
            Check(a > 0 && b > a, "the numbers are where this test reads them");
            if (SpectrumFormCurveTests.Node(html[a..b] + "\nconst periods = " + Regex.Match(html, @"const rwSpecFreq = (\[[^\]]*\])").Groups[1].Value + ";\n" + File.ReadAllText(Path.Combine(root, "tests/fixtures/results-windows-check.js")), Path.Combine(root, "tests/fixtures/pushover-etabs-rs1p.txt"), Path.Combine(root, "tests/fixtures/pushover-etabs-rs1p-history.txt")) is { } said) Check(said == "ok", said);
        });

        yield return ("results windows: every menu item opens a window that is there, and hinges and energy come step by step", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            int a = html.IndexOf("return ({story: rwCombined", StringComparison.Ordinal), b = html.IndexOf("})[k]();", a, StringComparison.Ordinal); Check(a > 0 && b > a, "rwAct's list");
            var known = Regex.Matches(html[a..b], @"(\w+): (rw\w+)").ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value); known["file"] = "rwFromFile";
            var asked = Regex.Matches(html, "\"rw:(\\w+)\"").Select(m => m.Groups[1].Value).Distinct().ToList(); Check(asked.Count >= 11, "items: " + string.Join(", ", asked));
            foreach (var k in asked) Check(known.TryGetValue(k, out var f) && Regex.IsMatch(html, $@"(function {f}\(|const {f} =)"), "no window for rw:" + k);
            foreach (var t in new[] { "Hinge States", "Total Energy Components" }) Check(PackTables.HistoryTables.Contains(t), t);
        });
    }
}
