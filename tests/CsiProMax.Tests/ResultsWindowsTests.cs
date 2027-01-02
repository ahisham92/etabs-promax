using System.IO.Compression;
using System.Text.RegularExpressions;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.ProgramFiles;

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

        yield return ("results windows: SAP2000's own pushover tables, two of them with shear and displacement the other way round, in any units (RS2W, 2026-12-31)", () =>
        {
            var root = SourceText.Root(); var html = File.ReadAllText(Path.Combine(root, "src/CsiProMax.Viewer/viewer.html"));
            int a = html.IndexOf("const resultDims = ", StringComparison.Ordinal), b = html.IndexOf("function syncUnits()", StringComparison.Ordinal), k = html.IndexOf("const rwPushOwn = [", StringComparison.Ordinal);
            if (SpectrumFormCurveTests.Node(html[a..b] + "\nprocess.argv[3] = " + System.Text.Json.JsonSerializer.Serialize(html[k..html.IndexOf("];\n", k, StringComparison.Ordinal)]) + ";\n" + File.ReadAllText(Path.Combine(root, "tests/fixtures/pushover-tables-check.js")), Path.Combine(root, "tests/fixtures/pushover-sap2000-rs2w.txt")) is { } said) Check(said == "ok", said);
        });

        yield return ("results windows: a pushover's steps from the run files of ETABS and SAP2000, and ETABS's own FEMA 440 point while the frame is elastic (RS1P, RS2U, 2026-12-31)", () =>
        {
            var root = SourceText.Root(); var folder = Path.Combine(Path.GetTempPath(), "cpm-push-" + Guid.NewGuid().ToString("N")[..8]);
            try
            {
                ZipFile.ExtractToDirectory(Path.Combine(root, "tests/CsiProMax.Tests/samples/solved-pushover.zip"), folder);
                var lines = File.ReadAllLines(Path.Combine(folder, "etabs masses.txt")).Where(l => l.Length > 0).Select(l => l.Split('\t')).ToList();
                using (var run = RunResults.Open(Path.Combine(folder, "etabs.EDB")))
                {
                    var made = PushoverPack.From(run, "kN", "m", null, new TableData(lines[0], lines.Skip(1).ToList())) ?? throw new Exception("no pushover read");
                    var push = made["cases"]!["PUSHX"]!;
                    // The base shears of ETABS's own pushover curve table; the reactions' sum gives 271.9114 and 543.8293.
                    foreach (var (step, own) in new[] { (1, 271.8959), (2, 543.8331), (3, 815.7632), (4, 1087.8055) })
                        Check(Math.Abs(push["shear"]![step]![0]!.GetValue<double>() - own) < 6e-5, $"step {step}: {push["shear"]![step]![0]}, ETABS {own}");
                    Check(push["by_load"]![0]!.GetValue<bool>() && push["shear"]!.AsArray().Count == 37 && Math.Abs(push["mass"]![0]!.GetValue<double>() * 9.80665 - 1471.256) < 0.1, $"steps and mass: {push["by_load"]}, {push["shear"]!.AsArray().Count}, {push["mass"]}");
                    var html = File.ReadAllText(Path.Combine(root, "src/CsiProMax.Viewer/viewer.html"));
                    int a = html.IndexOf("// ---- Results windows (Ahmed 2026-12-31", StringComparison.Ordinal), b = html.IndexOf("// ---- the results windows' numbers end here ----", StringComparison.Ordinal);
                    var json = Path.Combine(folder, "steps.json"); File.WriteAllText(json, made.ToJsonString());
                    if (SpectrumFormCurveTests.Node(html[a..b] + "\n" + File.ReadAllText(Path.Combine(root, "tests/fixtures/pushover-steps-check.js")), json) is { } said) Check(said == "ok", said);
                }
                // SAP2000 26.3's model stands on springs too: its supports give 77% of the shear and the springs (the run's "Spring" file) the rest; a sum
                // that is not the program's own largest base reaction is not taken.
                using (var run = RunResults.Open(Path.Combine(folder, "sap2000.sdb")))
                {
                    TableData Bases(params string[][] rows) => new(["OutputCase", "GlobalFX", "GlobalFY"], rows);
                    var push = PushoverPack.From(run, "kN", "m", Bases(["EX", "-590", "0"], ["PUSHX", "-6254.177908980881", "0.1711"]), null)!["cases"]!["PUSHX"]!;
                    var shear = push["shear"]!.AsArray().Select(s => s![0]!.GetValue<double>()).ToList();
                    Check(shear.Count == 41 && Math.Abs(shear[40] - 590 * 10.600582154029473) < 1e-6 && Math.Abs(shear[1] - 590 * 0.2658202426407475) < 1e-6, $"SAP2000: {shear[1]}, {shear[^1]}");
                    // Its own curve counts from the unloaded model: joint J32 had moved 0.0814 mm under gravity before the push.
                    Check(Math.Abs(push["starts"]!["J32"]![0]!.GetValue<double>() - 8.14072666448374E-05) < 1e-15 && Math.Abs(push["joints"]!["J32"]![40]![0]!.GetValue<double>() - 0.35) < 1e-9, $"J32: {push["starts"]!["J32"]}, {push["joints"]!["J32"]![40]}");
                    // With the masses of its run its points come out as its own tables have them (RS2W, RS2X), whatever the table rounds away.
                    var weights = File.ReadAllLines(Path.Combine(folder, "sap2000 masses.txt")).Where(l => l.Length > 0).Select(l => l.Split('\t')).ToList();
                    var made = PushoverPack.From(run, "kN", "m", Bases(["EX", "-590", "0"], ["PUSHX", "-6254.177908980881", "0.1711"]), new TableData(weights[0], weights.Skip(1).ToList()))!;
                    Check(made["cases"]!["PUSHX"]!["mass_whole"]!.GetValue<bool>() && Math.Abs(made["cases"]!["PUSHX"]!["mass"]![0]!.GetValue<double>() * 9.80665 - 875.5172) < 1e-4, "SAP2000's masses to the last digit: " + made["cases"]!["PUSHX"]!["mass"]);
                    var html = File.ReadAllText(Path.Combine(root, "src/CsiProMax.Viewer/viewer.html"));
                    int a = html.IndexOf("// ---- Results windows (Ahmed 2026-12-31", StringComparison.Ordinal), b = html.IndexOf("// ---- the results windows' numbers end here ----", StringComparison.Ordinal);
                    var json = Path.Combine(folder, "sap steps.json"); File.WriteAllText(json, made.ToJsonString());
                    var with = "const table = " + System.Text.Json.JsonSerializer.Serialize(Path.Combine(root, "tests/fixtures/pushover-sap2000-rs2w.txt")) + ";\n";
                    if (SpectrumFormCurveTests.Node(html[a..b] + "\n" + with + File.ReadAllText(Path.Combine(root, "tests/fixtures/pushover-sap2000-points-check.js")), json) is { } told) Check(told == "ok", told);
                    Check(PushoverPack.From(run, "kN", "m", Bases(["PUSHX", "-9000", "0.1711"]), null) is null, "a shear nothing proves is not given");
                    // After gravity with P-delta the table's largest holds what stood there too (RS28: 451.765 against a push of 450.646).
                    double[] pushed = [0, 155.1, 450.64605];
                    Check(CsiProMax.ProgramFiles.PushoverSteps.FromStart(451.765, 451.765, pushed) == 450.64605 && CsiProMax.ProgramFiles.PushoverSteps.FromStart(9000, 451.765, pushed) == 9000, "the largest shear counted from the push's start");
                }
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });

        yield return ("results windows: ETABS's plot axes, energy, spectrum table and hinge backbone as in its own pictures", () =>
        {
            var root = SourceText.Root(); var html = File.ReadAllText(Path.Combine(root, "src/CsiProMax.Viewer/viewer.html"));
            int a = html.IndexOf("// ---- Results windows (Ahmed 2026-12-31", StringComparison.Ordinal), b = html.IndexOf("// ---- the results windows' numbers end here ----", StringComparison.Ordinal);
            if (SpectrumFormCurveTests.Node(html[a..b] + "\n" + File.ReadAllText(Path.Combine(root, "tests/fixtures/results-etabs-rs1n-check.js")), Path.Combine(root, "tests/fixtures/results-etabs-rs1n.json")) is { } told) Check(told == "ok", told);
            Check(html.Contains("hd ? hd[l] : push"), "a generated hinge's scale factors follow the units shown, as its response does");
            // The forms' own words (pictures of RS1N).
            foreach (var t in new[] { "Nonlinear Viscous Damping", "Nonlinear Hysteretic Damping", "Maximum Energy in Plot", "Fill Plot", "Hinge Identification", "Hinge Response Curve", "Backbone Curve", "Current Step Data", "Link Object Hysteresis", "Response Recovery", "Shear 2-2 vs. U2 deformation" }) Check(html.Contains(t), "ETABS's results windows lost " + t);
            foreach (var t in new[] { "Response Spectrum Generation", "Included Frequencies", "Spectrum Widening, %", "Show Grid Overlay", "Show Hinge Property Definition...", "Hinge Location and Behavior", "Scale for Full Backbone", "Plot Function Trace Display Definition", "Choose Plot Functions", "Display Plot Function Traces", "Joint Plot Function", "Nonlinear Energy by Group Plot Functions", "Print Tables to File...", "Location is at Output Station Nearest", "Form Including Title Bar", "Plot Function Trace Named Sets" }) Check(html.Contains(t), "SAP2000's results windows lost " + t);
        });

        yield return ("results windows: every menu item opens a window that is there, and hinges and energy come step by step", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            int a = html.IndexOf("return ({story: rwCombined", StringComparison.Ordinal), b = html.IndexOf("})[k]();", a, StringComparison.Ordinal); Check(a > 0 && b > a, "rwAct's list");
            var known = Regex.Matches(html[a..b], @"(\w+): (rw\w+)").ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value); known["file"] = "rwFromFile";
            var asked = Regex.Matches(html, "\"rw:(\\w+)\"").Select(m => m.Groups[1].Value).Distinct().ToList(); Check(asked.Count >= 11, "items: " + string.Join(", ", asked));
            foreach (var k in asked) Check(known.TryGetValue(k, out var f) && Regex.IsMatch(html, $@"(function {f}\(|const {f} =)"), "no window for rw:" + k);
            Check(Regex.Matches(html, "\"rw:push\", \"\", !rwHasPush\\(\\)\\]").Count == 3, "Static Pushover Curve goes by everything its window can read");
            // SAP2000's own window (pictures of RS2U, 2026-12-31): its plot types, buttons, File menu and boxes in its words.
            int w = html.IndexOf("const sapPcTypes", StringComparison.Ordinal), z = html.IndexOf("const rwPushover = ", StringComparison.Ordinal); Check(w > 0 && z > w && html.Contains("if (program === \"sap2000\") return sapPushWindow(own, D);"), "SAP2000's pushover window");
            foreach (var t in new[] { "Resultant Base Shear vs Monitored Displacement", "ATC-40 Capacity Spectrum", "FEMA 356 Coefficient Method", "FEMA 440 Equivalent Linearization", "ASCE 41-13 NSP", "Static Nonlinear Case", "Current Plot Parameters", "Add New Parameters...", "Add Copy of Parameters...", "Modify/Show Parameters...", "Mouse Pointer Location", "Show Calculated Values...", "Print Setup for Graphics", "Use Color Printer", "Print Graphics", "Display Tables", "Capture Picture", "Save Named Set", "Open Named Set", "Performance Point (Tsec, Ductility)", "Target Displacement (V, D)", "Calculated Items" })
                Check(html[w..z].Contains(t), "SAP2000's pushover window lost " + t);
            foreach (var t in new[] { "Hinge States", "Total Energy Components" }) Check(PackTables.HistoryTables.Contains(t), t);
        });
    }
}
