using CsiProMax.Model;
using System.Text.RegularExpressions;

/// <summary>
/// The Engine's window and forms look like the CSI programs' own (Ahmed 2026-12-23: "the forms shape, the cursor, the
/// colours are way far"). What was measured on the pictures of ETABS 23.2, SAP2000 26.3 and SAFE 20.1 stays as measured.
/// </summary>
static class EngineLookTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));

        yield return ("engine look: Windows's arrow everywhere, never a hand; the upright arrow while drawing", () =>
        {
            var hands = Regex.Matches(page, @"cursor:\s*(pointer|help)\b").Count;
            Check(hands == 0, hands + " places show a hand or a question mark, which no CSI program does");
            Check(page.Contains(".pane.drawing canvas{cursor:url("), "Draw mode does not change the pointer");
        });

        yield return ("engine look: the stress-strain plot has ETABS 23.2's own points for concrete, rebar, steel, round columns and tied ones", () =>
        {
            // Read point by point off ETABS's plot on Ahmed's PC, 2027-01-01 (strain to 6 decimals, stress in lb/in2 to 2).
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            int from = html.IndexOf("function matCurvePoints(", StringComparison.Ordinal), to = html.IndexOf("function hmCurvePlot(", StringComparison.Ordinal);
            Check(from > 0 && to > from, "the plot's curves are not in viewer.html");
            var js = html[from..to] + """
                const conc = {E: 3604996.5, FC: 4000}, cv = {STRAINATFC: 0.002219, STRAINATULTIMATE: 0.005, FINALSLOPE: -0.1, SSTYPE: "Mander"}, bar = {E: 29e6, FY: 60000, FU: 90000, FYE: 66000, FUE: 99000}, bv = {STRAINATHARDENING: 0.01, STRAINATULTIMATE: 0.09, FINALSLOPE: -0.1, SSTYPE: "Simple"};
                const steel = {E: 29e6, FY: 50000, FU: 65000, FYE: 55000, FUE: 71500}, sv = {STRAINATHARDENING: 0.015, STRAINATMAXSTRESS: 0.11, STRAINATRUPTURE: 0.17, FINALSLOPE: -0.1, SSTYPE: "Simple"}, of = o => k => o[k] ?? "", bad = [];
                delete cv.STRAINATFC; // the form shows 0.002219, the program works with 2f'c/E
                const same = (what, pts, want, sg) => { const w = want.trim().split(/\s+/).map(x => x.split(",").map(Number)); if (!pts || pts.length !== w.length) return bad.push(`${what}: ${pts && pts.length} points, not ${w.length}`);
                  pts.forEach((p, i) => { if (Math.abs(p[0] * sg - w[i][0]) > 1.01e-6 || Math.abs(p[1] * sg - w[i][1]) > 0.06) bad.push(`${what} ${i}: ${p[0] * sg}, ${p[1] * sg}, not ${w[i]}`); }); };
                same("concrete", matCurvePoints("Concrete", conc, of(cv), [], 1), "0.006,2605.81 0.005,2966.31 0.00361,3569.27 0.002219,4000 0.001553,3758.39 0.000888,2758.62 0.000222,800 0,0 -0.000132,-474.34 -0.001447,0", -1);
                const ties = matCurvePoints("Rebar", bar, of(bv), [], 1);
                same("rebar", ties, "-0.108,-46800 -0.09,-99000 -0.045556,-88000 -0.018889,-77000 -0.002276,-66000 0,0 0.002276,66000 0.018889,77000 0.045556,88000 0.09,99000 0.108,46800", 1);
                same("steel", matCurvePoints("Steel", steel, of(sv), [], 1), "-0.193902,0 -0.17,-69315.31 -0.11,-71500 -0.03875,-63732.63 -0.001897,-55000 0,0 0.001897,55000 0.03875,63732.63 0.11,71500 0.17,69315.31 0.193902,0", 1);
                same("C24", matConfined(conc, of(cv), {D: 24, cover: 1.5, bars: 8, barArea: 1, spiral: true, tieArea: 0.2, spacing: 3}, {fy: 60000, pts: ties}, 1), "0.025452,4017.42 0.02121,5546.66 0.016103,5784.82 0.008051,6102.53 0.005368,5957.67 0.002684,5001.14 0.001342,3483.89 0,0 -0.000132,-474.34 -0.001447,0", -1);
                same("R24", matConfined(conc, of(cv), {D: 24, B: 24, cover: 1.5, n3: 2, n2: 2, tieArea: 0.2, spacing: 6}, {fy: 60000, pts: ties}, 1), "0.02728,376.61 0.022733,2015.66 0.022018,2050.44 0.018873,2239.22 0.015727,2478.58 0.012582,2792.38 0.009436,3218.8 0.006291,3802.72 0.003145,4333.94 0.002097,4111.74 0.001048,2969.06 0.000524,1735.57 0,0 -0.000132,-474.34 -0.001447,0", -1);
                // Peak, ultimate and end of R24 with one thing changed: [change, tie steel], and of C24 with ties.
                const g40 = {fy: 40000, pts: matCurvePoints("Rebar", {E: 29e6, FY: 40000, FU: 60000, FYE: 44000, FUE: 66000}, of({...bv, STRAINATHARDENING: 0.02, STRAINATULTIMATE: 0.12}), [], 1)}, g60 = {fy: 60000, pts: ties};
                for (const [what, ch, want, steel2] of [["ties at 3", {spacing: 3}, "0.004629,4868.79 0.030242,3087.3 0.036291,906.84"], ["ties #5", {tieArea: 0.31}, "0.003897,4604.95 0.027502,2574.22 0.033003,591.31"], ["3 and 3 legs", {n3: 3, n2: 3}, "0.004924,4975.27 0.021817,3698.06 0.02618,2125.05"],
                  ["3 and 2 legs", {n2: 3}, "0.004105,4679.93 0.021145,3080.86 0.025375,1556.28"], ["cover 2.5", {cover: 2.5}, "0.003293,4387.07 0.023671,2137.11 0.028405,430.45"], ["depth 36", {D: 36}, "0.002771,4198.96 0.022773,1545.13 0.027328,0"], ["grade 40", {}, "0.002706,4175.66 0.026343,1313.47 0.031611,0", g40],
                  ["C24 with ties", {bars: 8, barArea: 1, spacing: 3}, "0.007758,5996.83 0.021587,5380.95 0.025905,3824.53"]]) {
                  const p = matConfined(conc, of(cv), {D: 24, B: 24, cover: 1.5, n3: 2, n2: 2, tieArea: 0.2, spacing: 6, ...ch}, steel2 || g60, 1); same(what, Array.isArray(p) && [p.reduce((a, b) => b[1] < a[1] ? b : a), p[1], p[0]], want, -1);
                }
                // 32 more columns of 4000Psi, peaks read in ETABS 23.2 (gap 84, 2027-01-02): [D, B, tie area, spacing, legs in 2, legs in 3, strain, stress].
                for (const [D, B, tieArea, spacing, n2, n3, e, f] of [[20, 20, .11, 5.5, 2, 6, .004398, 4785.5], [18, 18, .11, 6, 2, 11, .005109, 5041.77], [36, 36, .11, 4.25, 6, 6, .005622, 5226.57], [18, 18, .11, 5, 4, 7, .006976, 5714.75], [36, 36, .31, 6.25, 3, 8, .00703, 5734.46],
                  [30, 30, .2, 4.5, 3, 10, .008004, 6085.46], [30, 30, .2, 3, 2, 9, .007935, 6060.56], [24, 24, .31, 6, 4, 4, .008166, 6143.78], [18, 18, .11, 5.25, 7, 9, .009124, 6489.3], [36, 36, .11, 1.75, 4, 7, .009675, 6687.8], [36, 36, .44, 6.25, 4, 9, .01033, 6924],
                  [30, 30, .2, 3.5, 5, 5, .009576, 6652.33], [36, 36, .31, 6.25, 7, 10, .010817, 7099.38], [18, 18, .2, 5, 5, 8, .011599, 7381.34], [24, 24, .2, 5.75, 9, 9, .0116, 7381.62], [18, 18, .2, 5.5, 7, 9, .012646, 7758.77], [36, 36, .31, 4, 7, 7, .011185, 7232.17],
                  [18, 18, .31, 7.25, 3, 3, .005875, 5317.88], [30, 30, .31, 5, 4, 5, .009214, 6521.73], [24, 24, .11, 3, 6, 8, .010771, 7082.89], [36, 24, .2, 4, 3, 5, .007255, 5815.26], [36, 24, .2, 4, 5, 3, .00672, 5622.44], [36, 36, .31, 3.75, 7, 7, .005116, 5044.23], [24, 24, .2, 4.5, 6, 7, .011248, 7254.94], [30, 30, .2, 3.5, 4, 8, .010369, 6938.01], [36, 36, .31, 3.5, 7, 7, .005679, 5247.33], [36, 36, .31, 3.25, 7, 7, .014094, 8280.74], [36, 36, .31, 3, 7, 7, .015894, 8929.89], [36, 36, .31, 2.5, 7, 7, .015867, 8920], [36, 36, .31, 3.75, 6, 7, .010635, 7034.03], [36, 36, .31, 3.25, 4, 7, .012118, 7568.65], [36, 36, .31, 3.25, 2, 7, .008106, 6122.05]]) {
                  const p = matConfined(conc, of(cv), {D, B, cover: 1.5, n3, n2, tieArea, spacing}, g60, 1), t = Array.isArray(p) ? p.reduce((a, b) => b[1] < a[1] ? b : a) : [0, 0];
                  if (Math.abs(-t[0] - e) > 1.5e-6 || Math.abs(-t[1] - f) > 0.02) bad.push(`${D} x ${B}, ${tieArea} at ${spacing}, ${n2} and ${n3}: ${-t[0]}, ${-t[1]}, ETABS has ${e}, ${f}`);
                }
                // Heavily tied columns where no peak was read: Mander's own surface, equal to ETABS's 0.1324, 0.2533 and 0.565 of f'c where both sides are held alike (2, 4 and 10 hundredths).
                if ([0.02, 0.04, 0.1].map(x => matMander(x, x)).join() !== "13,25,57") bad.push("Mander's surface: " + [0.02, 0.04, 0.1].map(x => matMander(x, x)));
                const held = matConfined(conc, of(cv), {D: 36, B: 36, cover: 1.5, n3: 4, n2: 7, tieArea: 0.31, spacing: 2}, g60, 1);
                if (!Array.isArray(held) || !(Math.min(...held.map(p => p[1])) < -4875)) bad.push("a heavily tied column has no curve: " + JSON.stringify(held));
                // The same column in kip and in metres gives the same curve: the one psi of the formulas follows the units.
                const k = 6.894757293168361, m = 0.0254, si = matConfined({E: conc.E * k, FC: conc.FC * k}, of(cv), {D: 24 * m, cover: 1.5 * m, bars: 8, barArea: m * m, spiral: true, tieArea: 0.2 * m * m, spacing: 3 * m}, {fy: 60000 * k, pts: ties.map(p => [p[0], p[1] * k])}, k);
                same("C24 in kN, m", si.map(p => [p[0], p[1] / k]), "0.025452,4017.42 0.02121,5546.66 0.016103,5784.82 0.008051,6102.53 0.005368,5957.67 0.002684,5001.14 0.001342,3483.89 0,0 -0.000132,-474.34 -0.001447,0", -1);
                for (const [lo, hi, want] of [[-0.001447, 0.025452, "-0.003,0.027"], [-474.34, 6102.53, "-800,7200"], [-0.108, 0.108, "-0.125,0.125"], [-99000, 99000, "-100000,100000"]]) { const a = matAxis(lo, hi), t = [a.lo, a.hi].map(x => +x.toPrecision(6)).join(); if (t !== want) bad.push(`axis ${t}, not ${want}`); }
                console.log(bad.join("\n") || "same");
                """;
            if (SpectrumFormCurveTests.Node(js) is not { } said) return; // a PC without node; GitHub's runners have it
            Check(said == "same", said);
        });
        yield return ("engine look: forms that stay open have a red close button, SAP2000's Assign forms their grey buttons", () =>
        {
            var tool = new Regex(Regex.Match(page, @"const toolForm = /(.+)/i;").Groups[1].Value.Replace("\\/", "/"), RegexOptions.IgnoreCase);
            foreach (var title in new[] { "Frame Assignment - Insertion Point", "Joint Assignment - Restraints", "Replicate", "Set View Options" })
                Check(tool.IsMatch(title), title + " is pictured with square corners and a red close button");
            foreach (var title in new[] { "Define Materials", "Material Property Data", "Load Cases", "Frame Properties" })
                Check(!tool.IsMatch(title), title + " is pictured as a common form");
            Check(page.Contains(".dlg.tool .dt .x{") && page.Contains("#c75050"), "the red close button is gone");
            Check(page.Contains(".dlg.wpf"), "SAP2000's Assign forms have no look of their own");
        });

        // Ahmed 2026-12-26, on 0.4.127: "the forms are still not the same". SAP2000's own load forms were built, but the menu
        // still opened the general ones; and its grey forms were drawn with the pictures' widths but not their rows.
        yield return ("engine look: a SAP2000 model gets SAP2000's own Assign menu", () =>
            Check(page.Contains("if (program === \"sap2000\") m.Assign = hmSapAssignMenu();"), "the Assign menu opens the general load forms, not SAP2000's"));

        yield return ("engine look: SAP2000's grey forms are drawn in the pictures' own proportions", () =>
        {
            var grey = new Regex(Regex.Match(page, @"program === ""sap2000"" \? \(/(.+?)/i\.test\(title\) \? "" wpf""").Groups[1].Value, RegexOptions.IgnoreCase);
            foreach (var title in new[] { "Assign Frame Distributed Loads", "Move Selected Objects", "Divide Selected Frames", "Set 3D View", "Set 2D View", "Select by Groups", "Select Supported Joints", "Display Options", "Display Load Assigns - Joint Objects" })
                Check(grey.IsMatch(title), title + " is pictured with grey square buttons");
            foreach (var title in new[] { "Replicate", "Define Group Names", "Assign Display Colors", "Choose Tables for Display" })
                Check(!grey.IsMatch(title), title + " is pictured with white round buttons");
            Check(page.Contains(".dlg.wpf>:is(.db,.df){zoom:.8"), "the pictures were taken at 125%, so their measures are drawn at 4/5");
            Check(page.Contains("const sapFormWidth = {"), "the widths measured on the pictures are gone");
        });

        yield return ("engine look: Close is never greyed with OK and Apply in Display Load Assigns", () =>
            // The buttons of a form carry data-b as the boxes did, so greying every [data-b] greyed Close too.
            Check(!Regex.IsMatch(page, @"querySelectorAll\(""\[data-b\]""\)\.forEach\(\w+ => \{? ?\w+\.disabled"), "greying [data-b] greys the form's own buttons"));

        yield return ("engine look: each program's own colours in the model windows", () =>
        {
            Check(Regex.IsMatch(page, "column: \"#4254a0\""), "ETABS draws its frames in #4254a0");
            Check(page.Contains("const sapInk = {column: \"#0000ff\""), "SAP2000 draws its frames in blue");
        });

        yield return ("engine look: SAP2000's Model Explorer has its own names", () =>
        {
            foreach (var name in new[] { "Coordinate Systems", "Foundations", "Other Definitions" })
                Check(page.Contains("\"" + name + "\""), "the explorer has no " + name);
        });

        // Ahmed 2026-12-31: "use his please all front end use Yousef". tools/icons/bring.py writes the sheet and both tables.
        yield return ("engine look: every toolbar button and menu command named in the icon tables has its icon on the page", () =>
        {
            var sheet = Regex.Matches(page, @"<symbol id=""i-([^""]+)""").Select(m => m.Groups[1].Value).ToList();
            Check(sheet.Count > 500 && sheet.Count == sheet.Distinct().Count(), sheet.Count + " icons on the page, or two of one name");
            var bars = System.Text.Json.JsonDocument.Parse(Regex.Match(page, @"const iconBars = (\{.*?\});").Groups[1].Value).RootElement;
            var menus = System.Text.Json.JsonDocument.Parse(Regex.Match(page, @"const iconMenus = (\{[\s\S]*?\n\});").Groups[1].Value).RootElement;
            foreach (var name in bars.EnumerateObject().Select(b => b.Value.GetString()!).Concat(menus.EnumerateObject().Select(m => m.Name)))
                Check(sheet.Contains(name), "no icon " + name + " on the page");
            foreach (var used in Regex.Matches(page[..page.IndexOf("<!-- icons end")], @"url\(#(ci-[\w-]+)\)").Select(m => m.Groups[1].Value).Distinct())
                Check(page.Contains("id=\"" + used + "\""), "an icon is filled with " + used + ", which the page lacks");
            foreach (var command in new[] { "new model", "save", "load combinations", "moving loads", "joint constraints" })
                Check(menus.EnumerateObject().Any(m => m.Value.GetString()!.Split('|').Any(k => k == command || k.EndsWith(">" + command))), command + " has no icon");
            Check(page.Contains("The icons are Cobalt's own drawings, by Joey (cubicrootofi)"), "the credit for the icons is gone");
        });

        yield return ("engine look: SAP2000's toolbars are in SAP2000's own order", () =>
        {
            var bar = Regex.Match(page, @"const sapBar = !sap[\s\S]*?""grow""\);").Value;
            var order = new[] { "at(\"new\")", "at(\"save\")", "[\"print\"", "at(\"refreshw\")", "at(\"lock\")", "at(\"run\")", "Merge Analysis Results", "at(\"zoom\")", "[\"hand\"", "[\"walk\"", "at(\"txy\")", "at(\"shrink\")", "named(\"dispopt\"", "Assign to Group...", "at(\"undef\")", "\"dsteel\"", "Display Concrete Shell Design Info..." };
            var last = -1;
            foreach (var item in order)
            {
                var here = bar.IndexOf(item, StringComparison.Ordinal);
                Check(here > last, item + " is missing from SAP2000's toolbar or out of its place");
                last = here;
            }
        });

        yield return ("engine look: Properties of Object is a sheet in ETABS and a ruled grid in SAP2000, which has no stories", () =>
        {
            Check(page.Contains("#pobj .g2{gap:0") && page.Contains(":root[data-program=sap2000] #pobj .g2{"), "the box has lost its own look");
            Check(!Regex.IsMatch(page, "type=\"number\"[^>]*sapPobjShow"), "a number box shows SAP2000's \"0.\" as nothing");
            Check(page.Contains("${program === \"sap2000\" ? \"\" : `<span>Stories</span>"), "SAP2000's box asks for stories");
        });

        yield return ("engine look: ETABS's pan and zoom pointers, its draw modes on the tabs, and Properties of Object under the explorer", () =>
        {
            Check(page.Contains(".pane.panning canvas{cursor:url(") && page.Contains(".pane.zooming canvas{cursor:url("), "Pan or the rubber band zoom has no pointer of its own");
            foreach (var pointer in new[] { "panning", "zooming", "turning" })
                Check(page.Contains(":root[data-program=sap2000] .pane." + pointer + " canvas{cursor:url("), "SAP2000's own pointer is missing: " + pointer);
            Check(page.Contains("Line Draw Mode\" : tool === \"d:floor\"") && page.Contains("Area Draw Mode"), "the view's tab does not name the draw mode");
            Check(page.Contains("program === \"etabs\" && !hm.pobjFloat"), "Properties of Object is not docked under the Model Explorer in ETABS");
        });

        yield return ("engine look: SAP2000's drawing boxes, Model Explorer and Options > Colors are row for row as pictured", () =>
        {
            Check(page.Contains("qsec: [\"sec\", \"rel\", \"ang\", \"spacing\", \"n\", \"dir\", \"first\", \"last\"]"), "Quick Draw Secondary Beams' rows are not SAP2000's");
            var tree = Regex.Match(page, @"const sapModel = [\s\S]*?, true\);").Value;
            var last = -1;
            foreach (var name in new[] { "Project Information", "Design Preferences", "Tendon Sections", "Cable Sections", "Solid Properties", "Reinforcement Bar Sizes", "Link/Support Properties", "Frequency-Dependent Link Properties", "Hinge Properties", "Foundation Assemblies", "Joint Restraints", "Joint Patterns", "Named Property Sets", "Load Combos", "Floor Vibration Excitation Sets", "Generalized Displacements", "Pushover Parameter Sets", "Named Sets" })
            {
                var here = tree.IndexOf("\"" + name + "\"", StringComparison.Ordinal);
                Check(here > last, name + " is missing from SAP2000's Model Explorer or out of its place");
                last = here;
            }
            foreach (var name in new[] { "Area Fill Face 5", "Springs/NLLinks", "Quick Color Scheme", "Interaction Ratios", "Design/Rating Status", "Diagram Fill" })
                Check(page.Contains(name), "SAP2000's colour forms lack " + name);
        });

        // Found 2026-12-23: only "names" was read, so Pinned, the angle and the offsets never reached a quick brace.
        yield return ("engine look: what the Properties of Object box sets reaches what each drawing tool drew", () =>
        {
            var read = Regex.Match(page, @"function newNames\(r\) \{.*").Value;
            foreach (var key in new[] { "names", "frames", "braces", "areas", "joints" })
                Check(read.Contains("r." + key), "newNames does not read " + key);
            Check(page.Contains("await pobjAfter(newNames(") && page.Contains("await sapPobjAfter(newNames("), "a program's box does not take the new objects from newNames");
        });

        // SAP2000 26.3's form and save PI1 (Ahmed's PC, 2026-12-23): thirteen items, the record's first thirteen texts.
        yield return ("sap2000 project information: the form's thirteen items go into the .SDB and read back in SAP2000's order; an emptied one keeps its row", () =>
        {
            // SAP2000's blank file is not in the repository: where a PC or a test folder has it (CPM_BLANK_FILES), the file is checked too.
            if (CsiProMax.ProgramFiles.BlankFiles.For("sap2000") is { } file)
            {
                var edits = new CsiProMax.ProgramFiles.SdbEdits(CsiProMax.ProgramFiles.ProgramModel.Open(CsiProMax.ProgramFiles.ProgramFile.Read(file)));
                foreach (var item in ProjectInformation.SapItems) edits.SetProjectInfo(item, "w" + item);
                var record = typeof(CsiProMax.ProgramFiles.SdbEdits).GetField("root", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(edits);
                var texts = ((CsiProMax.ProgramFiles.Value)record!).Field("ProjectInfo")!.Items!.Select(x => x.Text).ToList();
                Check(texts.Take(13).SequenceEqual(ProjectInformation.SapItems.Select(x => "w" + x)) && texts.Count == 14, string.Join("|", texts));
            }

            var m = new StructuralModel { Target = "sap2000" };
            ProjectInformation.SetSap(m, new Dictionary<string, string> { ["Client Name*"] = "Dar", ["Design Code"] = "ACI" });
            ProjectInformation.SetSap(m, new Dictionary<string, string> { ["Client Name"] = "" });
            var rows = m.Kept!["sap2000|PROJECT INFORMATION"];
            Check(rows.Count == 13 && !rows[1].ContainsKey("Data") && rows[12]["Data"] == "ACI" && ProjectInformation.ReadSap(m)["Client Name"] == "", "the rows are not SAP2000's");
            ProjectInformation.SetSap(m, new Dictionary<string, string>(), [("My item", "x")]);
            ProjectInformation.SetSap(m, new Dictionary<string, string> { ["Checker"] = "c" });
            Check(rows != m.Kept["sap2000|PROJECT INFORMATION"] && m.Kept["sap2000|PROJECT INFORMATION"].Count == 14 && ProjectInformation.SapOwn(m).Single() == ("My item", "x"), "a row of the user's own is not kept after the thirteen");
            Check(page.Contains("sapProjectInfo(j.result.fields, j.result.rows)"), "SAP2000's form is not opened");
        });

        // Pictures of ETABS Ultimate 23.2 and SAP2000 26.3 (Ahmed's PC, 2026-12-30), each form drawn and laid beside its picture.
        yield return ("information forms: every object of ETABS and SAP2000 opens the program's own form, and each design's overwrites its item and value grid", () =>
        {
            foreach (var title in new[] { "Object Model - Line Information", "Object Model - Area Information", "Object Model - Point Information", "Slab Rebar Object Information", "Link Object Information", "Joint Object Information", "Lateral Bracing" })
                Check(page.Contains(title), title + " is not there");
            foreach (var kind in new[] { "slab_rebar", "slab_panel", "support_line", "line_gauge", "quad_gauge" }) Check(page.Contains(kind), kind);
            foreach (var f in new[] { "function etgOverGrid(", "async function overObjectInfo(", "function sapInfoForm(", "async function sapJointInfo(", "const openingInfo = " }) Check(page.Contains(f), f + " is not there");
        });
        // ETABS's Deck tab (WF, WG and WI, 2026-12-31): b-eff is typed, and Deck Width stays grey whatever else is picked.
        yield return ("composite beam overwrites: b-eff each side is typed in the form, and Deck Width is grey as in ETABS", () =>
        {
            Check(page.Contains("add(3, `BEff${side}`, `b-eff ${w}`, {start: \"0\", off: g => user(g(`BEff${side}Cond`))});"), "b-eff is not typed");
            Check(page.Contains("add(3, `DeckWidth${side}`, `Deck Width ${w}`, {start: \"0\", off: () => true});"), "Deck Width can be typed");
            var fields = AssignTables.Tables["Composite Beam Design Overwrites - AISC 360-22"].Fields.Select(f => f.Key).ToList();
            foreach (var key in new[] { "BEffLeftCond", "BEffLeft", "BEffRightCond", "BEffRight" }) Check(fields.Contains(key), key + " is not among the table's items");
        });
        // 4 ft became 13.12 m: the length was divided where it is multiplied (found 2026-12-31, in every SAP2000 form that changes units).
        yield return ("sap2000 forms: a length and a stress change units the right way round", () =>
            Check(page.Contains("toModel(b, v / Math.pow(uForce[a.f] || 1, fp) / Math.pow(uLen[a.l] || 1, lp), fp, -lp)"), "sapConv is not as proven"));

        // Checklist 3.11 (Ahmed 2026-12-31, "everything Yousef has"): Customize in the three programs.
        yield return ("engine look: Customize gives a key to one command only, and every toolbar in its list shows something", () =>
        {
            int a = page.IndexOf("const kbSame = ", StringComparison.Ordinal), b = page.IndexOf("const kbPage = ", StringComparison.Ordinal);
            Check(a > 0 && b > a, "the shortcut rules are not where this test reads them");
            var js = "let program = 'etabs', store = {}; const kbStore = () => store; const press = o => kbName({ctrlKey: false, shiftKey: false, altKey: false, metaKey: false, code: '', ...o});" + page[a..b] + """
                const bad = [], is = (x, y, what) => { if (x !== y) bad.push(what + ": " + x + ", not " + y); };
                is(press({key: "%", code: "Digit5", ctrlKey: true, shiftKey: true}), "Shift+Ctrl+5", "a digit with Shift"); is(press({key: "Control", ctrlKey: true}), "", "Ctrl alone");
                program = "sap2000"; is(press({key: "s", ctrlKey: true, shiftKey: true}), "Ctrl+Shift+S", "SAP2000's order"); is(kbSame("Shift+Ctrl+Esc"), kbSame("Ctrl+Shift+Escape"), "the order of the words");
                for (const [k, may] of [["A", false], ["Shift+A", false], ["Ctrl+A", true], ["F5", true], ["Shift+F5", true], ["Alt+F4", false], ["Escape", false], ["Ctrl+Enter", false], ["Delete", true]]) is(kbMay(k), may, k);
                store = {run: "", make: "F5"}; is(kbShown(["Run", "run", "F5"]), "", "a key taken away"); is(kbShown(["New", "make", "Ctrl+N"]), "F5", "a key given"); is(kbShown(["Open", "open", "Ctrl+O"]), "Ctrl+O", "a key left alone");
                console.log(bad.join("; ") || "ok");
                """;
            if (SpectrumFormCurveTests.Node(js, "") is { } output) Check(output == "ok", output);
            foreach (var bar in Regex.Matches(Regex.Match(page, @"const etoBarNames = \[(.*?)\];").Groups[1].Value, "\"(.*?)\"").Select(m => m.Groups[1].Value))
                Check(Regex.IsMatch(page, $@"shown\.{bar}\b|const etoMenuBars = \{{.*""?{bar}""?: \["), "ticking " + bar + " shows nothing");
            // The buttons read off ETABS's own toolbars: each stands for a command that is in a menu.
            var own = page[page.IndexOf("const etoBarButtons = {", StringComparison.Ordinal)..page.IndexOf("// SAP2000's own six that start off", StringComparison.Ordinal)];
            var all = Regex.Matches(own, @"\[""([^""]+:[^""]+|showAll)"", ""[^""]+""\]").Select(m => m.Groups[1].Value).ToList(); var acts = all.Where(x => !x.StartsWith("vis:", StringComparison.Ordinal) && !x.StartsWith("off:", StringComparison.Ordinal)).ToList();
            Check(all.Count == 90 && all.Distinct().Count() == 90, all.Count + " buttons, not ETABS's 8, 22, 10, 14, 21 and 15");
            foreach (var act in acts) Check(page.Replace(own, "").Contains($"\"{act}\"", StringComparison.Ordinal) || page.Replace(own, "").Contains($"\"{act[(act.LastIndexOf(':') + 1)..]}\"", StringComparison.Ordinal), act + " is in no menu");
            // SAP2000's six (Ahmed 2027-01-01), the same way: 11, 11, 11, 6, 10 and 7 buttons.
            var sap = page[page.IndexOf("const sapBarButtons = {", StringComparison.Ordinal)..page.IndexOf("// The View toolbar's switches: which", StringComparison.Ordinal)]; var rest = page.Replace(sap, "");
            var sapActs = Regex.Matches(sap, @"\[""([^""]+)"", ""[^""]+""\]").Select(m => m.Groups[1].Value).ToList();
            Check(sapActs.Count == 56, sapActs.Count + " buttons on SAP2000's toolbars that start off");
            foreach (var act in sapActs.Where(x => !x.StartsWith("vis:", StringComparison.Ordinal))) Check(rest.Contains($"\"{act}\"", StringComparison.Ordinal) || rest.Contains($"\"{act[(act.LastIndexOf(':') + 1)..]}\"", StringComparison.Ordinal), act + " is in no menu of SAP2000");
        });

        // Checklist 3.16 (2026-12-31): the words of a form are drawn by the browser at any scale; its plots and pictures are canvases.
        yield return ("engine look: every plot and picture drawn in a form has the screen's own pixels at 125 % and 150 %", () =>
        {
            int a = page.IndexOf("const canvasInk = ", StringComparison.Ordinal), b = page.IndexOf("function dialog(title, body, buttons, opts) {", StringComparison.Ordinal);
            Check(a > 0 && b > a, "the rule is not where this test reads it");
            var js = """
                "use strict";
                class HTMLCanvasElement { constructor(w, h, form, shown) { this.w = w; this.h = h; this.form = form; this.shown = shown; this.style = {}; this.offsetWidth = shown || 0; this.clientWidth = shown || 0; this.g = new CanvasRenderingContext2D(); }
                  get width() { return this.w; } set width(v) { this.w = v; this.g.t = [1, 0, 0, 1, 0, 0]; } get height() { return this.h; } set height(v) { this.h = v; } getContext() { return this.g; } closest() { return this.form; } matches() { return false; } }
                class CanvasRenderingContext2D { constructor() { this.t = [1, 0, 0, 1, 0, 0]; } setTransform(...t) { this.t = t; } }
                const window = {devicePixelRatio: 1};
                """ + page[a..b] + """
                const bad = [], real = c => canvasSize.width.get.call(c), is = (x, y, what) => { if (x !== y) bad.push(what + ": " + x + ", not " + y); };
                for (const d of [1, 1.25, 1.5, 2]) {
                  window.devicePixelRatio = d;
                  const c = new HTMLCanvasElement(180, 150, true), g = c.getContext("2d"); is(real(c), Math.round(180 * d), "pixels at " + d); is(c.width, 180, "what the form reads at " + d); is(g.t[0], d, "the scale at " + d); is(c.style.width, "180px", "its size on the form");
                  c.width = 200; is(real(c), 200 * d, "a new size at " + d); is(g.t[0], d, "the scale after a new size"); g.setTransform(2, 0, 0, 2, 10, 0); is(g.t[0], 2 * d, "a form's own scale"); is(g.t[4], 10 * d, "a form's own shift"); g.resetTransform(); is(g.t[0], d, "back to the plain scale");
                  const wide = new HTMLCanvasElement(230, 230, true, 374); wide.getContext("2d"); is(real(wide), Math.round(374 * d), "one drawn wider than written"); is(wide.style.width, undefined, "a size the page gives");
                  const view = new HTMLCanvasElement(500, 400, null); view.getContext("2d"); is(real(view), 500, "a model view, which sees to it itself");
                }
                console.log(bad.join("; ") || "ok");
                """;
            if (SpectrumFormCurveTests.Node(js, "") is { } output) Check(output == "ok", output);
            Check(!Regex.IsMatch(page, @"url\([""']?data:image/(png|jpe?g|gif)"), "a picture of the page is made of pixels, so it blurs at 125 %");
        });

        // Each background is a whole set of colours in ETABS 23.2's own form, read off it on the PC (Ahmed 2027-01-01).
        yield return ("engine look: a background chosen in Set Display Colors brings ETABS's own colours and darkness", () =>
        {
            int a = page.IndexOf("const etoDisp = {"), b = page.IndexOf("const etoOut = {");
            var js = """
                const etoRgb = (r, g, b) => [r, g, b], hmColorHex = c => "#" + c.map(v => v.toString(16).padStart(2, "0")).join("");
                """ + page[a..b] + """
                const s = ["White background", "Black Background", "Blue Scale", "Gray Scale", "Ocean", "Forest", "Desert"].map(n => { const x = etoSetOf(n); return [x.colours.ColorColumns, x.colours.ColorBeams, x.colours.ColorWalls, x.colours.ColorBackground, x.dark].join(" "); });
                const bad = Object.values(etoSets).flatMap(x => x[1].split("; ").flatMap(l => l.split(" ").slice(1))).filter(k => !etoDisp[k]);
                console.log(s.join("|") + bad.join());
                """;
            if (SpectrumFormCurveTests.Node(js, "") is { } output)
                Check(output == "#4050a0 #4050a0 #ff0000 #ffffff 0.3|#00ff00 #ffff00 #ff0000 #000000 0.5|#5b77a0 #5b77a0 #ccd6e0 #ffffff 0.3|#000000 #000000 #c0c0c0 #ffffff 0.5|#2a7ed4 #609dd0 #ff6260 #ffffff 0.3|#446050 #539e37 #ff6260 #ffffff 0.3|#928952 #ca9900 #75ff74 #ffffff 0.3", output);
            Check(page.Contains("drawPicked(p, g, M, T);") && page.Contains("pick: program === \"sap2000\" ? \"#e6007a\" : \"#000000\""), "a selected floor is not dashed black as ETABS draws it");
            Check(page.Contains("column: \"#00ff00\", beam: \"#ffff00\", brace: \"#ffff00\""), "the black view does not have ETABS's colours");
        });

        // Ahmed 2027-01-01: Joey's layouts for every form, "but for fields ... proceed with fields as we have". tools/forms/bring.py writes the table.
        yield return ("engine look: a form takes Joey's places and sizes and keeps every box of ours", () =>
        {
            int a = page.IndexOf("function jlUnits("), b = page.IndexOf("// forms: start"), c = page.IndexOf("// forms: end");
            Check(a > 0 && a < b && b < c, "the layouts or what reads them are not in the page");
            Check(page.Contains("  jlDress(d, title);\n  return d;") || page.Contains("  jlDress(d, title);\r\n  return d;"), "the forms are not given the layouts when they open");
            Check(Regex.Matches(page[b..c], @"^""[^""]+"": \[""\d+\|\d+\\n", RegexOptions.Multiline).Count > 300, "layouts are missing from the table");
            Check(!Regex.IsMatch(page[a..b], @"innerHTML|\.remove\(\)|\.append|insertBefore|\.value\s*=[^=]|\.checked\s*="), "giving a form its layout moves, removes or changes a box of it");
            // The matching: a word by its words, a box by the words before it, and a button in the footer.
            var js = Regex.Match(page, @"^const jlNorm = .*$", RegexOptions.Multiline).Value + "\n" + page[page.IndexOf("function jlMatch(")..page.IndexOf("function jlFit(")] + """
                const r = (left, top, w, h) => ({left, top, width: w, height: h, right: left + w, bottom: top + h});
                const ours = [{k: "L", t: jlNorm("&Name:"), r: r(0, 0, 50, 15)}, {k: "T", t: "", r: r(60, 0, 80, 20)}, {k: "L", t: jlNorm("Type"), r: r(0, 30, 50, 15)}, {k: "S", t: "", r: r(60, 30, 80, 20)}, {k: "B", t: jlNorm("OK"), r: r(0, 60, 60, 20)}];
                const his = [["B", "ok", 200, 90], ["S", "", 120, 50], ["L", "type", 10, 52], ["T", "", 120, 20], ["L", "name", 10, 22]].map(([k, n, x, y]) => ({k, n, x, y, w: 60, h: 20}));
                const m = jlMatch(ours, his); console.log(ours.map(u => m.has(u) ? m.get(u).x + "," + m.get(u).y : "-").join(" "));
                """;
            if (SpectrumFormCurveTests.Node(js, "") is { } output) Check(output == "10,22 120,20 10,52 120,50 200,90", output);
        });

        yield return ("engine look: the status bar has a Cancel while a run goes, which asks and ends only the run's own program", () =>
        {
            Check(page.Contains("<button id=\"sbCancel\" hidden") && page.Contains("b.hidden = !v; b.disabled = false; }};"), "the button does not come and go with the run");
            Check(page.Contains("$(\"sbCancel\").onclick = () => etnAskCancel();") && page.Contains("if (c) c.onclick = () => st.waiting ? enginePost({cancel: true}).catch(() => {}) : etnAskCancel(mon.model_file || run.file);"), "the status bar and the run window do not cancel the same way");
            var run = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Assistant", "Tools", "EngineRun.cs"));
            Check(run.Contains("window is ScratchProgram sp ? sp.Kill()"), "Cancel ends something else than the window the run opened");
        });
    }
}
