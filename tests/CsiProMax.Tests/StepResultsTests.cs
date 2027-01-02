/// <summary>
/// Results by step in the viewer (Ahmed 2026-12-31: what the Cobalt results window shows, for all three programs): the step buttons,
/// the forces of a drawn section cut, Plot Functions and Quick Hysteresis. The page's own functions run in node; without node they pass.
/// </summary>
static class StepResultsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static string Cut(string html, string from, string to)
    {
        int a = html.IndexOf(from, StringComparison.Ordinal), b = a < 0 ? -1 : html.IndexOf(to, a, StringComparison.Ordinal);
        Check(a >= 0 && b > a, "the viewer has no longer \"" + from + "\" before \"" + to + "\"");
        return html[a..b];
    }

    static void Same(string js, string expected)
    {
        expected = expected.Replace("\r", "");
        var got = SpectrumFormCurveTests.Node(js);
        got = got?.Replace("\r", "");
        if (got != null) Check(got == expected, "expected\n" + expected + "\ngot\n" + got);
    }

    static string Line(string html, string start) => Cut(html, start, "\n") + "\n";
    static string CasePart(string html) => Line(html, "const envOf =") + Line(html, "const casePart =");
    static string Columns(string html) => Line(html, "function rowsWhere(") + Line(html, "const isNum = v =>") + Line(html, "function col(fields, ...names)") + Line(html, "const caseCol = f =>") + Line(html, "const stepCol = f =>") + Line(html, "const stepNumCol = f =>") + Cut(html, "function numericCols(", "\n}\n") + "\n}\n";

    public static IEnumerable<(string, Action)> All(string root)
    {
        var html = File.ReadAllText(Path.Combine(root, "src/CsiProMax.Viewer/viewer.html")).Replace("\r\n", "\n");

        yield return ("step buttons: cases go to cases, combinations to combinations, modes to modes, and round at the ends", () => Same("""
            const $ = () => ({}), syncTools = () => {}, panes = [], res = {case: ""}, syncResults = () => {}, draw = () => {};
            const resCases = () => ["Dead", "Live", "Modal · Mode 1", "Modal · Mode 2", "Modal · Mode 12", "ADD", "ENV", "SPX", "FNA", "FNA · Step 0", "FNA · Step 1", "FNA · Step 2", "PUSHX", "PUSHX · Step 0", "PUSHX · Step 1", "PUSHX · Step 2"], etrSplit = () => ({case: ["Dead", "Live", "SPX", "FNA", "PUSHX"], combo: ["ADD", "ENV"], mode: ["Modal"]});
            const program = "etabs", envSep = " \u00B7 ", envHas = (m, k) => k === "ENV", sapCaseKind = k => ({SPX: "LinRespSpec", FNA: "NonModHist", PUSHX: "NonStatic"})[k] || "LinStatic";
            """ + "\n" + CasePart(html) + Cut(html, "const stepList = () =>", "$(\"animB\").addEventListener") + """
            const go = (c, way) => { res.case = c; stepCase(way); return res.case; };
            console.log([go("Dead", 1), go("Live", 1), go("ENV", 1), go("Modal · Mode 2", 1), go("Modal · Mode 1", -1), go("Dead", -1)].join("|"));
            // ETABS 23.2 on RS1N and RS1P (2027-01-01): a spectrum and a history passed over, a pushover step by step without step 0, a history inside itself, an envelope as the first of its form's list
            res.mode = "forces"; const e = go("ADD", 1); res.mode = "deformed";
            console.log([go("PUSHX · Step 2", 1), go("PUSHX · Step 1", -1), go("PUSHX · Step 0", 1), go("PUSHX · Step 0", -1), go("FNA · Step 2", 1), go("FNA · Step 0", -1), go("ADD", 1), e, go("ENV · Absolute Max", 1)].join("|"));
            """, "Live|PUSHX · Step 1|ADD|Modal · Mode 12|Modal · Mode 12|PUSHX · Step 2\nDead|Live|PUSHX · Step 1|Live|FNA · Step 0|FNA · Step 2|ENV · Absolute Max|ENV · Max and Min|ADD"));

        yield return ("step buttons: the kind of a case comes from the model where the results name none, as after an Engine Run", () => Same(Cut(html, "const caseWord = ", "const sapStatic = ") + """
            console.log(["Linear Static", "Nonlinear Static", "Response Spectrum", "Linear Modal History", "Nonlinear Modal History (FNA)", "Nonlinear Direct History", "Modal - Eigen", ""].map(caseWord).join());
            """, "LinStatic,NonStatic,LinRespSpec,LinModHist,NonModHist,NonDirHist,LinModal,"));

        yield return ("step buttons: SAP2000's history after an Engine Run, whose tables have no CaseType, has its times in Display Deformed Shape (RS2U's LMH, 2027-01-01)", () => Same("""
            const later = {at: new Map()}, program = "sap2000", caseCol = f => f.indexOf("OutputCase"), col = (f, n) => f.indexOf(n), dispSteps = new Map([["LMH", new Map([[0.1, 1], [0, 1], [0.05, 1]])], ["PUSHX", new Map([[0, 1], [1, 1]])]]);
            const P = {tables: {"Joint Displacements": {fields: ["Joint", "OutputCase", "StepType", "StepNum", "U1"], rows: [["1", "LMH", "Time", "0", "0"]]}}, model: {combinations: ["ENV"], case_types: {LMH: "Linear Modal History", PUSHX: "Nonlinear Static"}}};
            """ + Cut(html, "const sapKinds = ", "const sapStatic = ") + Cut(html, "const sapTimes = ", "function sapTimePut") + """
            console.log([sapCaseKind("LMH"), sapCaseKind("PUSHX"), sapCaseKind("ENV"), sapTimes("LMH").map(x => x.n).join("/"), sapTimes("PUSHX").length].join());
            """, "LinModHist,NonStatic,Combination,0/0.05/0.1,0"));

        yield return ("step buttons: after a small model's Run a pushover has its steps and a history its times, each read when it is picked (RS2U's PUSHX and LMH, 2027-01-02)", () => Same("""
            const window = {cpmLive: true}, program = "sap2000", sapCaseKind = n => ({LMH: "LinModHist", PUSHX: "NonStatic", F: "LinModHist"})[n] || "LinStatic", dispSteps = new Map(), caseSteps = new Set(), norm = s => String(s).toLowerCase().replace(/[^a-z0-9]/g, ""), isShellTable = () => false, layerShown = null, res = {comp: ""}, allCombos = () => ["ENV"];
            const disp = new Map([["DEAD", 1], ["PUSHX", 1], ["LMH", 1], ["ENV", 1]]), resCasesRead = () => [...disp.keys()];
            const P = {tables: {}, model: {load_cases: ["DEAD", "PUSHX", "LMH", "NOTRUN"]}, manifest: {steps: {tables: ["Joint Displacements"], cases: {PUSHX: {by: "Step", counted: false, at: [0, 1, 2]}, LMH: {by: "Time", counted: false, at: [0, 0.05, 0.1]}, F: {by: "Step", counted: true, at: [0, 0.05]}}}}};
            """ + "\n" + CasePart(html) + Line(html, "const resCases = mode =>") + Line(html, "const later = {") + Cut(html, "// The steps of a load case, each a case of its own", "// The modes a modal case has beyond") + Line(html, "const laterCases =") + Cut(html, "const laterLike =", "// A kind of result that can be shown")
            + Line(html, "const laterHave =") + Cut(html, "function caseKey(", "// The Engine names its objects label@story") + Line(html, "const sapTimes = ") + """
            laterReset(); const key = (c, t, n) => caseKey(null, [c, t, n], 0, 1, 2), n = "Joint Displacements";
            console.log(resCases("deformed").map(k => k.replace(" \u00B7 ", "/")).join());
            console.log([key("PUSHX", "Step", "0"), key("PUSHX", "Max", ""), key("LMH", "Time", "0.05"), key("F", "Step By Step", "0.05"), key("DEAD", "", "")].map(k => k.replace(" \u00B7 ", "/")).join());
            console.log([laterHave(n, "PUSHX"), laterHave(n, "ENV"), laterHave(n, "PUSHX \u00B7 Step 2"), laterHave(n, "LMH \u00B7 Time 0.1"), sapTimes("LMH").map(x => x.n).join("/"), sapTimes("PUSHX").length].join());
            window.cpmLive = false; laterReset(); console.log(resCases("deformed").join());
            """, "DEAD,PUSHX,LMH,ENV,PUSHX/Step 0,PUSHX/Step 1,PUSHX/Step 2,LMH/Time 0,LMH/Time 0.05,LMH/Time 0.1\nPUSHX/Step 0,PUSHX,LMH/Time 0.05,F/Step 1,DEAD\ntrue,true,false,false,0/0.05/0.1,0\nDEAD,PUSHX,LMH,ENV"));

        yield return ("step buttons: a Run's steps go with its results onto the open model (RS2V on the PC kept Step and Time grey, 2027-01-02)", () => Same("""
            const P = null, engine = {res: {manifest: {units: 1, deferred: ["A"], steps: {cases: {PUSHX: {at: [0, 1]}}}}, tables: {}}, from: "x"}, engineAskSaved = () => {}, convertTables = t => t, engineKinds = () => true;
            """ + "\n" + Cut(html, "function engineWith(", "// The results kept with the model") + """
            const m = engineWith({manifest: {units: 1}, tables: {}}).manifest; console.log([m.analysis_run, m.deferred.join(), Object.keys(m.steps.cases).join()].join());
            """, "true,A,PUSHX"));

        yield return ("step buttons: Multiple Steps starts as SAP2000 offers it, a history 0 to 1 s by 0.1 s, a pushover 1 to 1, and what was typed for a case stays (RS2W, 2027-01-02)", () => Same("""
            const f = {}, q = (d, s) => f[s] ||= {value: ""}, sapR = {}, grey = () => {}, d = {querySelectorAll: () => []}, show = () => ["#sr1", "#sr2", "#sr3"].map(i => f[i].value).join("/");
            const LMH = [...Array(101)].map((_, i) => ({base: "LMH", by: "Time", n: String(+(i * 0.05).toFixed(2))})), PUSH = [...Array(41)].map((_, i) => ({base: "PUSHX", by: "Step", n: String(i)}));
            """ + Line(html, "  d.cased = st =>") + """
            const out = []; for (const i of ["#sr1", "#sr2", "#sr3"]) q(d, i).value = "1"; d.stepsOf = "";
            d.cased(PUSH); out.push(show()); d.cased(LMH); out.push(show()); f["#sr3"].value = "0.2"; d.cased(LMH); out.push(show()); d.cased([]); out.push(show()); d.cased(LMH); out.push(show());
            console.log(out.join());
            """, "1/1/1,0/1/0.1,0/1/0.2,//,0/1/0.1"));

        // The third value of a button keeps its form open: for an OK that closes it by itself once the answer is in. Define Groups and 16 more had it
        // and never closed it, so the change was made and the form stood there until Cancel (the PC, 2027-01-02).
        yield return ("forms: an OK that keeps its form open closes it itself, hands it on or says what is wrong", () =>
        {
            var stuck = new List<string>();
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(html, @"\}, true\], \[""Cancel"""))
            {
                int at = m.Index, depth = 0;
                for (; at >= 0; at--) { if (html[at] == '}') depth++; else if (html[at] == '{' && --depth == 0) break; }
                var head = html[Math.Max(0, at - 40)..Math.Max(0, at)]; if (!head.EndsWith("=> ", StringComparison.Ordinal) || !head.Contains("[\"OK\"", StringComparison.Ordinal)) continue;
                var body = html[at..(m.Index + 1)];
                if (!System.Text.RegularExpressions.Regex.IsMatch(body, @"close\(\)|submit\(|[sS]ave\(|return false;\s*\}$")) stuck.Add($"line {html[..m.Index].Count(c => c == '\n') + 1}");
            }
            Check(stuck.Count == 0, "never closed: " + string.Join(", ", stuck));
        });

        yield return ("model alive: the run waits until the form is closed, and another model opened turns it off (2027-01-02)", () => Same("""
            let due = null, open = true; const runs = [], hm = {busy: false}, window = {cpmLive: true}, etn = {alive: true}, document = {querySelector: s => s === ".veil" && open, querySelectorAll: () => []}, clearTimeout = () => { due = null; }, setTimeout = f => { due = f; return 1; }, engineStart = () => runs.push(1);
            const go = () => { const f = due; due = null; if (f) f(); };
            """ + Line(html, "const etnChanges =") + Cut(html, "function etnChanged(", "// ETABS 23.2's Check Model form") + """
            etnChanged("define_group", {}); go(); const held = runs.length; open = false; hm.busy = true; go(); const busy = runs.length; hm.busy = false; go(); const ran = runs.length;
            etnChanged("define_group", {}); etn.alive = false; go(); console.log([held, busy, ran, runs.length].join());
            """, "0,0,1,1"));

        yield return ("sap2000's run: the interaction surfaces its design gave are the open model's, so the Interaction button works (RS2V, 2027-01-02)", () =>
            Check(Cut(html, "function engineWith(", "let engineAsking").Contains("out.surfaces = engine.res.surfaces", StringComparison.Ordinal), "the surfaces of the Run reach the page"));

        // ETABS's form on RS1P (pictures of 2026-12-31): the shell values along the line on a plan; none of it on an elevation.
        yield return ("section cut: the shell contour's values along the line, and the form of an elevation without the diagram", () =>
        {
            Same("""
                const pointXyz = new Map([["1", [0, 0, 7]], ["2", [4, 0, 7]], ["3", [4, 4, 7]], ["4", [0, 4, 7]]]), meshPts = new Map(), points = [["1"], ["2"], ["3"], ["4"]];
                const res = {mode: "shell"}, v = {1: 0, 2: 4, 3: 8, 4: 4}, contour = {at: n => v[n]}, meshOf = new Map(), areas = [{name: "F1", idx: [0, 1, 2, 3]}];
                """ + "\n" + Cut(html, "function etsCutLine(", "async function etsCutForces") + """
                console.log(etsCutLine([-1, 1, 7], [3, 1, 7], 4).map(q => q[1] === undefined ? "-" : +q[1].toFixed(6)).join() + " " + etsCutLine([-1, 1, 3], [3, 1, 3], 4).length);
                """, "-,1,2,3,4 0");
            Check(html.Contains("<fieldset${onPlan ? \"\" : \" hidden\"}><canvas id=\"scV\"") && html.Contains("onPlan && i === fixed)"), "an elevation's form has no diagram and lets all three coordinates be typed");
        });

        yield return ("deformed shape: a member bends through its joints and the mesh joints on it, and an end released for a moment turns freely (Cubic Curve)", () => Same("""
            const dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2], cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]], J = (u, turn) => Object.assign(u, {turn});
            """ + "\n" + Cut(html, "function bentCurve(", "// The lines of every member in pieces") + """
            const ax = {a: [1, 0, 0], e2: [0, 0, 1], e3: [0, -1, 0]}, z = l => l.map(([s, u]) => s + " " + +u[2].toFixed(6)).join("|");
            console.log(z(bentCurve(ax, [[0, J([0, 0, 0], [0, .002, 0])], [6, J([0, 0, 0], [0, -.002, 0])]], ["", ""], 2)));
            console.log(z(bentCurve(ax, [[0, J([0, 0, 0], [0, .002, 0])], [6, J([0, 0, 0], [0, -.002, 0])]], ["M3", "M2 M3"], 2)));
            console.log(z(bentCurve(ax, [[0, J([0, 0, 0], [0, .002, 0])], [6, J([0, 0, 0], [0, 0, 0])]], ["", "M3"], 2)));
            console.log(z(bentCurve(ax, [[0, J([0, 0, 0], [0, 0, 0])], [3, J([0, 0, -.01], [0, 0, 0])], [6, J([0, 0, 0], [0, 0, 0])]], ["", ""], 2)));
            """, "0 0|3 -0.003|6 0\n0 0|3 0|6 0\n0 0|3 -0.00225|6 0\n0 0|1.5 -0.005|3 -0.01|4.5 -0.005|6 0"));

        // The Engine's names are label@story, a run's rows hold the program's own: known by place, also where the units differ (2026-12-31).
        yield return ("results of a run: its joints, frames and areas are found on the Engine's model by their place", () => Same("""
            const chunk = a => { const o = []; for (let i = 0; i < a.length; i += 3) o.push(a.slice(i, i + 3)); return o; };
            const P = {engine: true, manifest: {units: {length: "mm"}}}, points = [["1@Base", 0, 0, 0], ["1@S1", 0, 0, 3000], ["2@S1", 4000, 0, 3000], ["3@S1", 4000, 4000, 3000]];
            const frames = [{name: "C1@S1", a: [0, 0, 0], b: [0, 0, 3000]}, {name: "B1@S1", a: [0, 0, 3000], b: [4000, 0, 3000]}, {name: "B2@S1", a: [0, 0, 3000], b: [4000, 0, 3000]}];
            const areas = [{name: "F1@S1", pts: [[0, 0, 3000], [4000, 0, 3000], [4000, 4000, 3000]]}];
            const engine = {res: {manifest: {units: {length: "m"}}, model: {points: [["J0", 0, 0, 0], ["J1", 0, 0, 3], ["J2", 4, 0, 3], ["J9", 9, 9, 9]],
              frames: [["B2", "beam", "", "", 0, 0, 3, 4, 0, 3], ["C1", "column", "", "", 0, 0, 3, 0, 0, 0], ["B1", "beam", "", "", 0, 0, 3, 4, 0, 3]], areas: [{n: "77", c: [4, 0, 3, 4, 4, 3, 0, 0, 3]}]}}};
            """ + "\n" + Cut(html, "let runNames =", "// A joint row's name on this model") + """
            readRunNames(); const f = n => runName("f", n);
            console.log([runName("p", "J0"), runName("p", "J2"), runName("p", "J9"), f("C1"), f("B1"), f("B2"), runName("a", "77")].join());
            """, "1@Base,2@S1,J9,C1@S1,B1@S1,B2@S1,F1@S1"));

        // ETABS's own form (its picture of 2026-12-24): only the element cut all the way through counts, left is left of start to end.
        yield return ("section cut: the elements cut through, each side with its own joints, moments about the place given, 1 and 2 turned", () => Same(
            "const dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2], sub = (a, b) => a.map((x, i) => x - b[i]), mul = (a, k) => a.map(x => x * k), len = a => Math.hypot(...a), cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];\n" +
            Cut(html, "function etsCutFrame(", "// The objects the quadrilateral") + Cut(html, "function etsCutSums(", "\nasync function etsCutForces") + "\n" + """
            const el = (x, f) => ({at: [[x, 0, 3], [x + 1, 0, 3], [x + 1, 1, 3], [x, 1, 3]], f});
            const f = z => [[0, 0, -z, 0, 0, 0], [0, 0, -z, 0, 0, 0], [0, 0, z, 0, 0, 0], [0, 0, z, 0, 0, 0]];
            const els = [el(0, f(5)), el(1, f(7))], n = a => a.map(v => +v.toFixed(6) + 0).join(","), all = () => true;
            const one = etsCutSums(els, [-0.2, 0.5, 3], [1.5, 0.5, 3], .1, all, [0.5, 0.5, 3], 0);
            const both = etsCutSums(els, [-0.2, 0.5, 3], [2.5, 0.5, 3], .1, all, [1, 0.5, 3], 90), back = etsCutSums(els, [2.5, 0.5, 3], [-0.2, 0.5, 3], .1, all, [1, 0.5, 3], 0);
            // A column on an elevation seen towards +Y, cut at mid height from left to right: its top joint is on the left, that is above.
            const wall = etsCutSums([{at: [[2, 5, 0], [2, 5, 3]], f: [[-4, 0, 100, 0, -12, 0], [4, 0, -100, 0, 0, 0]]}], [1, 5, 1.5], [3, 5, 1.5], .1, all, [2, 5, 1.5], 0, [0, -1, 0]);
            console.log([one.count, n(one.Left), n(one.Right), both.count, n(both.Left), n(back.Left), etsCutSums(els, [-1, 1, 3], [3, 1, 3], .1, all, [0, 0, 3], 0).along, etsCutSums(els, [-1, .5, 0], [3, .5, 0], .1, all, [0, 0, 0], 0).count, wall.count, n(wall.Left), n(wall.Right)].join("\n"));
            """, "1\n0,0,10,5,0,0\n0,0,-10,5,0,0\n2\n0,0,24,-2,-12,0\n0,0,-24,12,2,0\ntrue\n0\n1\n4,0,-100,0,6,0\n-4,0,100,0,-6,0"));

        // A case of several steps: each step is of one moment, so it adds up; the largest and smallest of them do not, nor do a spectrum's (2027-01-01).
        yield return ("section cut: one step of a case adds up, its largest and smallest do not", () => Same("""
            const norm = s => String(s).toLowerCase().replace(/[^a-z0-9]/g, ""), window = {}, program = "sap2000", laterLike = () => [], laterHave = () => true, runName = (k, n) => n, meshPts = new Map(), pointXyz = new Map([["1", [0, 0, 0]], ["2", [0, 0, 3]]]);
            let caseSteps = new Set(["EQ \u00B7 Step 1", "EQ \u00B7 Step 2"]); const later = {modes: new Set(), at: new Map()};
            """ + "\n" + Columns(html) + Cut(html, "function caseKey(", "// The Engine names its objects") + Cut(html, "function etsCutElements(", "// ETABS's Integrated Forces") + """
            const F = "UniqueName|FrameElm|Joint|OutputCase|CaseType|StepType|StepNumber|F1|F2|F3|M1|M2|M3".split("|");
            const t = {name: "Element Joint Forces - Frame", fields: F, rows: ["9|9|1|EQ|LinStatic|Step By Step|1|1|0|0|0|0|0", "9|9|2|EQ|LinStatic|Step By Step|1|-1|0|0|0|0|0", "9|9|1|EQ|LinStatic|Step By Step|2|7|0|0|0|0|0", "9|9|2|EQ|LinStatic|Step By Step|2|-7|0|0|0|0|0",
              "9|9|1|EQ|LinStatic|Max||9|0|0|0|0|0", "9|9|1|SPX|LinRespSpec|Max||3|0|0|0|0|0", "9|9|1|Dead|LinStatic|||5|0|0|0|0|0", "9|9|1|DL|LinStatic|Single Value|0|6|0|0|0|0|0"].map(r => r.split("|"))};
            const P = {tables: {[t.name]: t}}, tablesLike = () => [t], show = k => { const r = etsCutElements(k); return r.why ? "no" : r.els.map(e => e.f.map(f => f[0]).join("/")).join(); };
            console.log(["EQ \u00B7 Step 2", "EQ \u00B7 Step 1", "Dead", "DL", "EQ", "SPX"].map(show).join());
            """, "7/-7,1/-1,5,6,no,no"));

        // SAP2000's Load Functions and the output location inside a shell (its forms of RS4 and RS2N, 2027-01-01): numbers worked by hand.
        yield return ("plot functions: SAP2000's load functions and a place inside a shell", () => Same("""
            const R = {"Case - Modal History 1 - General": [{Case: "LMH", OutSteps: "4", StepSize: "0.5"}, {Case: "FNC", OutSteps: "2", StepSize: "1"}], "Case - Modal History 2 - Load Assignments": [{Case: "LMH", LoadType: "Accel", LoadName: "Accel U1", Function: "R", TransAccSF: "3", TimeFactor: "1", ArrivalTime: "0.5"}, {Case: "FNC", LoadType: "Load pattern", LoadName: "EX", Function: "R", LoadSF: "2", TimeFactor: "2"}]};
            const P = {tables: {T: {fields: ["Area", "AreaElem", "Joint", "C", "S", "M11", "M22", "M12"], rows: [["1", "1", "a", "L", 0, 0, 0, 3], ["1", "1", "b", "L", 0, 8, 0, 3], ["1", "1", "c", "L", 0, 8, 0, 3], ["1", "1", "d", "L", 0, 0, 0, 3]]}}}, col = (f, n) => f.indexOf(n), sapFnTableRw = () => "T", caseCol = () => 3, stepCol = () => 4, fnIsStep = () => true, rwStepOf = () => r => r[4], lenM = () => 1, hmU = () => ({}), modelU = () => ({}), assign = {a: {}}, areas = [{name: "1"}], shellAxes = () => [[1, 0, 0], [0, 1, 0], [0, 0, 1]], meshPts = new Map(), pointXyz = new Map(Object.entries({a: [0, 0, 0], b: [4, 0, 0], c: [4, 2, 0], d: [0, 2, 0]}));
            """ + "\n" + Cut(html, "let sapFnLoads = new Map();", "\n// A function's [step, value] in a case;") + """
            sapFnLoads = sapFnLoadsOf(n => R[n] || [], {R: [[0, 0], [1, 1], [4, 1]]});
            const at = (o, near, c) => sapFnShellPts({re: "T", cols: [c || "M11"], where: {Area: "1", Joint: "a"}, off: {o, near}}, "L").map(p => +p[1].toFixed(6)).join("/") || "out";
            console.log([[...sapFnLoads.keys()].join("+"), sapFnLoadPts("acc dir 1", "LMH").map(p => p.join(":")).join("/"), sapFnLoadPts("EX", "FNC").map(p => p.join(":")).join("/"), at([1, 1, 0]), at([3, 1, 0], true), at([5, 1, 0]), at([2, 1, 0], false, "MMAX")].join());
            """, "acc dir 1+EX,0:0/0.5:0/1:1.5/1.5:3/2:3,0:0/1:1/2:2,2,8,out,5.605551"));

        // An area's virtual work (2027-01-01): shell forces times the other case's strains over the volume; worked by hand.
        yield return ("virtual work of areas: shell forces times strains over the volume, none for a case of steps", () => Same("""
            const col = (f, n) => f.indexOf(n), caseCol = f => f.indexOf("C"), row = (a, j, c, n, m) => [a, a, j, c, n, 0, 0, m, 0, 0, 0, 0];
            """ + "\n" + Cut(html, "function sapVwAreas(", "\nconst sapVwTables") + """
            const t = {fields: ["Area", "AreaElem", "Joint", "C", "F11", "F22", "F12", "M11", "M22", "M12", "V13", "V23"], rows: [..."abcd"].flatMap(j => [row("7", j, "D", 2, 1), row("7", j, "L", 3, 2), row("8", j, "D", j === "a" || j === "d" ? 0 : 3, 0), row("9", j, "D", 1, 0)]).concat([row("7", "a", "S", 1, 0), row("7", "a", "S", 2, 0)])};
            const say = (f, d) => [...sapVwAreas(t, f, d, n => n === "9" ? null : {E: 100, nu: 0.2, t: 0.5, tb: 1}, () => 4)].map(x => x[0] + ":" + +x[1].toFixed(6)).join("/") || "none"; console.log([say("D", "L"), say("D", "D"), say("S", "L")].join());
            """, "7:0.72,7:0.4/8:0.12,none"));

        // A loaded beam's virtual work: the bending its own load gives between the joints is left out, as SAP2000 does (RS2U's B31 and its picture, 2027-01-01: 0.05, 49962.91 in N, mm).
        yield return ("virtual work of a loaded beam: only what the joints' movements give, an end let go without its moment", () => Same(
            Cut(html, "function sapVwEnds(", "\n// An area's work per volume") + """
            const q = {P: 2e8 * .00950352, T: 1, V2: 2e8 / 2.6 * .00423, V3: 1, M2: 1, M3: 2e8 * .0003214043879744}, at = (M0, V0, P) => [0, 2, 4, 6].map(s => ({s, P, T: 0, V2: V0 + 12 * s, V3: 0, M2: 0, M3: M0 - V0 * s - 6 * s * s}));
            const b = at(-26.3274, -33.8373, -12.6656), say = (i, j) => { const e = sapVwEnds(b, q, i, j); return (sapVwWork(e, e, q) / 6 / .00950352).toFixed(4) + " " + e.M3.map(x => x.toFixed(2)).join("/"); };
            console.log([say("", ""), sapVwEnds(at(0, -36, 0), q, "M2 M3", "M3").M3.join("/"), sapVwEnds(at(0, -27, 0), q, "M3", "").M3.map(x => Math.abs(x).toFixed(1)).join("/")].join());
            """, "0.0500 9.67/-3.30,0/0,0.0/0.9"));

        // A combination's largest and smallest at a cut: each case's own sum first, then the combination (Ahmed 2027-01-01; what ETABS's form shows is not proven yet).
        yield return ("section cut: a combination's largest and smallest are put together from each case's own forces at the cut", () => Same("""
            const E = {Dead: 10, Live: 4, "EQ \u00B7 Step 1": 3, "EQ \u00B7 Step 2": -5}, etsCutElements = k => k === "SPX" ? {why: "no"} : k === "Wind" ? {ask: ["T"]} : {els: E[k]}, sumsOf = v => ({count: 1, along: false, Left: [v, 0, 0, 0, 0, 0], Right: [-v, 0, 0, 0, 0, 0]});
            """ + "\n" + Cut(html, "function etsCutRange(", "\n// The shell contour's values along") + """
            const C = new Map(Object.entries({U1: ["Linear Add", [["Dead", 1.2], ["EQ", -1]]], ENV: ["Envelope", [["U1", 1], ["Live", 1]]], ABS: ["Absolute Add", [["Live", 1], ["EQ", 1]]], SR: ["SRSS", [["Live", 1], ["Dead", 0.3]]], RA: ["Range Add", [["Dead", 1], ["EQ", 1]]], W: ["Linear Add", [["Dead", 1], ["Wind", 1]]], S: ["Envelope", [["SPX", 1]]], ME: ["Envelope", [["ME", 1]]]}).map(([k, [type, parts]]) => [k, {type, parts}]));
            const say = k => { const r = etsCutRange(k, sumsOf, C, ["EQ \u00B7 Step 1", "EQ \u00B7 Step 2", "EQ2 \u00B7 Step 1"], [], own); return r.why ? "why" : r.ask ? "ask " + r.key : r.Left[0].join("/") + " " + r.Right[0].join("/"); };
            let own; const first = ["EQ", "U1", "ENV", "ABS", "SR", "RA", "W", "S", "ME"].map(say).join();
            // a spectrum's own forces at the cut, from the run's files (gaps.md, line 86)
            own = k => k === "SPX" ? {Left: [2, 0, 0, 0, 0, 0], Right: [3, 0, 0, 0, 0, 0]} : null; console.log(first + "|" + ["SPX", "S", "EQ"].map(say).join());
            """, "3/-5 5/-3,17/9 -9/-17,17/4 -4/-17,9/-9 9/-9,5/-5 5/-5,13/-5 5/-13,ask Wind,why,why|2/-2 3/-3,2/-2 3/-3,3/-5 5/-3"));

        yield return ("envelopes: Min and Absolute Max are the program's own rows, by station, and Absolute Max keeps the sign", () => Same("""
            const norm = s => String(s).toLowerCase().replace(/[^a-z0-9]/g, "");
            """ + "\n" + Columns(html) + Line(html, "function rowsWhere(") + Cut(html, "const envWords = [", "// Makes the shown part") + """
            const t = {name: "Element Forces - Beams", fields: "UniqueName|OutputCase|CaseType|StepType|StepNumber|Station|P|M3".split("|"), rows: ["1|ENV|C|Max||0|5|10", "1|ENV|C|Max||3|1|4", "1|ENV|C|Min||0|-2|-30", "1|ENV|C|Min||3|-1|2", "1|Dead|L|||0|7|7"].map(r => r.split("|"))};
            const P = {tables: {}}, show = k => envRows(t, k).rows.map(r => r.join("|")).join(";");
            console.log([[...envCases(t)].join(), show("ENV · Min"), show("ENV · Absolute Max"), envOf("ENV · Absolute Max").base, envOf("Modal · Mode 2").part].join("\n"));
            """, "ENV\n1|ENV · Min|C|||0|-2|-30;1|ENV · Min|C|||3|-1|2\n1|ENV · Absolute Max|C|||0|5|-30;1|ENV · Absolute Max|C|||3|1|4\nENV\nMax"));

        yield return ("plot functions: every table with steps gives functions, and a link's force stands against its deformation of the same step", () => Same("""
            const norm = s => String(s).toLowerCase().replace(/[^a-z0-9]/g, ""), laterLike = () => [], etrUnits = () => ({f: "kN", l: "m"});
            """ + "\n" + Columns(html) + Cut(html, "const fnIsStep = v =>", "let fnState = null;") + """
            const T = (name, fields, ...rows) => ({name, fields: fields.split("|"), rows: rows.map(r => r.split("|"))});
            const t = [
              T("Element Forces - Links", "Story|UniqueName|LinkElm|OutputCase|CaseType|StepType|StepNumber|Location|P|V2", "S1|K1|K1|FNA|H|Step By Step|0|I-End|0|1", "S1|K1|K1|FNA|H|Step By Step|0|J-End|0|2", "S1|K1|K1|FNA|H|Step By Step|0.1|I-End|5|3", "S1|K1|K1|FNA|H|Step By Step|0.2|I-End|-4|4", "S1|K1|K1|FNA|H|Max||I-End|5|9"),
              T("Element Deformations - Links", "Story|UniqueName|LinkElm|OutputCase|CaseType|StepType|StepNumber|U1|U2", "S1|K1|K1|FNA|H|Step By Step|0|0|0", "S1|K1|K1|FNA|H|Step By Step|0.1|0.002|0"),
              T("Story Drifts", "Story|OutputCase|CaseType|StepType|StepNumber|Direction|Drift|Label|X", "S2|PUSH|N|Step By Step|1|X|0.001|4|0", "S2|PUSH|N|Step By Step|2|X|0.002|9|6"),
              T("Base Reactions", "OutputCase|CaseType|StepType|StepNumber|FX", "SPX|R|Max||7", "MOD|M|Mode|1|3")];
            const P = {tables: Object.fromEntries(t.map(x => [x.name, x]))}, L = fnLinkTables();
            const f = fnValues({table: L.f.name, id: "S1 · K1 · I-End", comp: "P"}, "FNA"), u = fnValues({table: L.u.name, id: "S1 · K1", comp: "U1"}, "FNA");
            console.log([fnTables().join(";"), JSON.stringify(f), JSON.stringify(fnPairs(u, f)), JSON.stringify(fnValues({table: "Story Drifts", id: "S2 · X", comp: "Drift"}, "PUSH")), fnSteps(P.tables["Story Drifts"]).comps.map(c => c.name).join(), fnUnit("Element Forces - Links", "M2"), fnUnit("Element Deformations - Links", "U1")].join("\n"));
            """, "Element Deformations - Links;Element Forces - Links;Story Drifts\n[[0,0],[0.1,5],[0.2,-4]]\n[[0,0,0],[0.002,5,0.1]]\n[[1,0.001],[2,0.002]]\nDrift\nkN-m\nm"));

        // ETABS's own Plot Functions (pictures of RS1N, 2027-01-01): each kind reads the program's table of its kind, its choices are that table's own.
        yield return ("plot functions: ETABS's kinds of function read the table of their kind, with its objects, places and scale factor", () => Same("""
            const norm = s => String(s).toLowerCase().replace(/[^a-z0-9]/g, ""), laterLike = () => [], etrUnits = () => ({f: "kN", l: "m"}), frames = [], runName = (k, n) => n;
            """ + "\n" + Columns(html) + Cut(html, "const fnIsStep = v =>", "let fnState = null;") + Cut(html, "const etfForces = ", "const etfKept = ") + """
            const T = (name, fields, ...rows) => ({name, fields: fields.split("|"), rows: rows.map(r => r.split("|"))}), N = "OutputCase|CaseType|StepType|StepNumber|", S = "FNA|H|Step By Step|";
            const t = [
              T("Joint Velocities - Relative", "Story|Label|UniqueName|" + N + "UX|UY", `S2|1|19|${S}0|0|0`, `S2|1|19|${S}0.1|3|4`, `S1|7|8|${S}0.1|5|6`), T("Joint Velocities - Absolute", "Story|Label|UniqueName|" + N + "UX|UY", `S2|1|19|${S}0.1|30|40`),
              T("Element Forces - Beams", "Story|Beam|UniqueName|" + N + "Station|P|V2|Element|ElemStation|Location", `S2|B1|3|${S}0.1|0|1|2|3|0|`, `S2|B1|3|${S}0.1|6|9|9|3|6|`, `S2|B1|3|${S}0.1|6|7|8|4|0|`, `S2|B1|3|${S}0.1|10|7|5|4|4|`), T("Story Forces", "Story|" + N + "Location|P|VX", `S2|${S}0.1|Top|1|2`, `S2|${S}0.1|Bottom|3|4`),
              T("Element Nonlinear Energy By Group", "Group|" + N + "InternalDamp|InternalHyst|SupportDamp|SupportHyst", `All|${S}0.1|1|2|3|4`)];
            const P = {tables: Object.fromEntries(t.map(x => [x.name, x]))}, R = f => { const r = etfRead(f, "FNA"); return JSON.stringify(r.pts) + r.unit; };
            console.log([etfKinds.filter(k => k && etfHas(k)).map(k => k[0]).join(), R({type: "Joint Velocity", id: {}, way: "Relative Velocity", comp: "Uy", sf: "2"}), R({type: "Joint Velocity", id: {Story: "S1"}, way: "Relative Velocity", comp: "Ux", sf: "1"}), R({type: "Joint Velocity", id: {}, way: "Absolute Velocity", comp: "Ux", sf: "1"}),
              R({type: "Beam Force", id: {lt: "Absolute Distance", st: "6"}, comp: "Shear 2-2", sf: "1"}), R({type: "Beam Force", id: {}, comp: "Shear 2-2", sf: "1"}), R({type: "Beam Force", id: {st: "1"}, comp: "Shear 2-2", sf: "1"}), R({type: "Beam Force", id: {st: "0.25"}, comp: "Shear 2-2", sf: "1"}), R({type: "Beam Force", id: {st: "0.7"}, comp: "Shear 2-2", sf: "1"}), R({type: "Story Force", id: {Location: "Bottom"}, comp: "Shear X", sf: "-1"}), R({type: "Nonlinear Energy by Group", id: {}, way: "Internal", comp: "Nonlinear Hysteretic Damping", sf: "1"})].join("\n"));
            """, "Joint Velocity,Beam Force,Story Force,Nonlinear Energy by Group\n[[0,0],[0.1,8]]m/sec\n[[0.1,5]]m/sec\n[[0.1,30]]m/sec\n[[0.1,8]]kN\n[[0.1,2]]kN\n[[0.1,5]]kN\n[[0.1,2]]kN\n[[0.1,8]]kN\n[[0.1,-4]]kN\n[[0.1,2]]kN-m"));

        yield return ("plot functions: ETABS's Input Load is the case's function by its scale, time factor and arrival time, every load of the same name added", () => Same("""
            const norm = s => String(s).toLowerCase().replace(/[^a-z0-9]/g, ""), laterLike = () => [], etrUnits = () => ({f: "kN", l: "m"}), P = {tables: {}};
            """ + "\n" + Columns(html) + Cut(html, "const fnIsStep = v =>", "let fnState = null;") + Cut(html, "const etfForces = ", "const etfKept = ") + Cut(html, "let sapFnLoads = new Map();", "async function sapFnLoadsRead()") + """
            etfLoads = etfLoadsOf({"Load Case Definitions - Time History - Linear Modal": {rows: [{Name: "TH", LoadType: "Acceleration", LoadName: "U1", Function: "R", TransAccSF: "2", TimeFactor: "1", ArrivalTime: "0", NumSteps: "3", StepSize: "0.5"}, {Name: "TH", LoadType: "Load Pattern", LoadName: "Live", Function: "R", LoadSF: "1", TimeFactor: "2", ArrivalTime: "0.5"}]}, "Load Case Definitions - Linear Static": {rows: [{Name: "Dead"}]}}, {R: [[0, 0], [1, 10]]});
            const R = (comp, sf) => { const f = {type: "Input Load", id: {}, comp, sf}; return f.comp + JSON.stringify(etfRead(f, "TH").pts); };
            console.log([etfKinds.filter(k => k && etfHas(k)).map(k => k[0]).join(), [...etfLoads.keys()].join(), R("Acceleration U1", "1"), R("Live", "-1"), JSON.stringify(etfRead({type: "Input Load", id: {}, comp: "Live", sf: "1"}, "Other").pts)].join("\n"));
            """, "Input Load\nAcceleration U1,Live\nAcceleration U1[[0,0],[0.5,10],[1,20],[1.5,20]]\nLive[[0,0],[0.5,0],[1,-2.5],[1.5,-5]]\n[]"));

        yield return ("views: ETABS's words for assignments on the model are those of its own plan (LABELS, 2027-01-01)", () => Same(
            "const isNum = v => String(v).trim() !== '' && isFinite(+v), modelU = () => ({force: 'kN', length: 'm'}), lenM = () => 1, uForce = {kN: 1, N: 1000};\n" + Cut(html, "const asgEtabsIns = ", "function asgText(") + """
            const t = (k, x, s = {}, o = {}) => asgEtabs(k, o, x, s);
            console.log([t("fMods", {}, {mod: {AMOD: 0.9}}), t("aMods", {}), t("fPF", {}, {pf: {M3I: 1}}), t("fTC", {TCLIMIT: "Yes", TENSIONLIMIT: "22", COMPLIMIT: "-11"}), t("fMat", {MATERIALOVERWRITE: "S355"}), t("fIns", {CARDINALPT: "8"}), t("fIns", {CARDINALPT: "2", OFFSETXI: "0.01", OFFSETYI: "0.02", OFFSETZI: "0.03", OFFSETXJ: "0.04", OFFSETYJ: "0.05", OFFSETZJ: "0.06"}),
              t("aMesh", {OBJMESHTYPE: "DEFAULT"}), t("aMesh", {OBJMESHTYPE: "AUTOMESH", MESHAT: "BEAMS"}), t("aEdge", {}), t("aMass", {MASSPERAREA: "0.4"}), t("fSta", {})].join("|"));
            """, "PM*||FIX|22.0000  -11.0000|S355|8|2  2 Offsets <3>|Default|Cookie Cut|EC|400|"));

        // Its plan and 3-D view of one member or slab with each (views-last 1a to 1h, 2027-01-01): what is written, and where (a metre is 100 dots here, Y up the page).
        yield return ("views: ETABS's marks of stations, hinges, end offsets, splices, thicknesses and edge releases stand where its pictures have them", () => Same(
            "const isNum = v => String(v).trim() !== '' && isFinite(+v), len = a => Math.hypot(...a), sub = (a, b) => a.map((x, i) => x - b[i]), add = (a, b) => a.map((x, i) => x + b[i]), mul = (a, k) => a.map(x => x * k), css = x => x, shortName = n => n.split('@')[0], displUnit = () => ({show: v => v * 1000}), opt = {};\n" + Cut(html, "const asgStations = ", "function asgText(") + """
            const out = [], at = {x: 0, y: 0, r: 0}, f = v => Math.round(v), g = {save() {}, restore() { at.x = at.y = at.r = 0; }, translate(x, y) { at.x = x; at.y = y; }, rotate(r) { at.r = r; }, strokeText() {}, fillText(t) { out.push(`${t} ${f(at.x)},${f(at.y)}${at.r ? " " + f(at.r * 180 / Math.PI) : ""}`); }, measureText: t => ({width: t.length * 5}), beginPath() {}, moveTo(x, y) { this.m = `${f(x)},${f(y)}`; }, lineTo(x, y) { this.m += `-${f(x)},${f(y)}`; }, stroke() { out.push(this.m); }, arc(x, y) { this.m = `o${f(x)},${f(y)}`; }, fill() { out.push(this.m); }};
            const to = p => [p[0] * 100, -(p[1] + p[2]) * 100, 0, 1], go = (box, o, s) => { opt[box] = true; out.length = 0; asgEtabsMarks(o, s, g, to, {}, true); opt[box] = false; return out.join(" "); };
            const X = {type: "f", name: "B1@Story2", a: [0, 0, 0], b: [7, 0, 0]}, Y = {type: "f", name: "B9@Story2", a: [0, 0, 0], b: [0, 6, 0]}, C = {type: "f", name: "C1@Story2", a: [0, 0, 0], b: [0, 0, 3]}, S = {type: "a", pts: [[0, 0, 0], [7, 0, 0], [7, 6, 0], [0, 6, 0]]};
            console.log([go("fSta", X, {x: {MAXSTASPC: "0.5"}}), go("fSta", X, {x: {MINNUMSTA: "7"}}), go("fSta", Y, {x: {MAXSTASPC: "0.5"}}), go("fOffsets", X, {off: [0.6, 0.5]}), go("fHinges", Y, {hin: [0, 1], hinW: ["M3", "M3"]}), go("fSplice", C, {w: {"~splice": "1.2"}}),
              go("fNP", X, {np: 1}), go("fNP", X, {}),
              go("aThick", S, {w: {"~thick": "1 0.25"}}), go("aRel", S, {w: {"~edges": "1 Bending"}}), go("aRel", S, {})].join("|"));
            """, "500 350,-7|(7) 350,-7|500 -7,-300 -90|0,0-60,0 700,0-650,0|o0,0 B9H1(Auto M3) -7,-44 -90 o0,-600 B9H2(Auto M3) 7,-555 -90|-6,-115-6,-125|Default 350,-7||At 1 point 350,-300 250 20,-30|At 1 edge 350,-300 M 350,-8|"));

        // The large building's pack (57 MB, 2027-01-01): opened in the page, the reactions, pier forces and mesh had no columns and the Display menu did not open.
        yield return ("views: a long table that stands in a pack in parts is whole again when the page opens the pack", () => Same("""
            const P = null, j = x => new TextEncoder().encode(JSON.stringify(x)), unzip = async () => ({"model.json": j({}), "tables/001-p2.json": j({name: "A", part: 2, rows: [[3], [4]]}), "tables/001-p10.json": j({name: "A", part: 10, rows: [[9]]}), "tables/001.json": j({name: "A", fields: ["x"], parts: 3, rows: [[1], [2]]}), "tables/001-p3.json": j({name: "A", part: 3, rows: [[5]]}), "tables/002.json": j({name: "B", fields: ["y"], rows: [[7]]})});
            """ + Cut(html, "async function readPack(", "function mergeComments(") + """
            readPack({arrayBuffer: async () => new ArrayBuffer(4)}).then(p => console.log(JSON.stringify(p.tables)));
            """, """{"A":{"name":"A","fields":["x"],"rows":[[1],[2],[3],[4],[5],[9]]},"B":{"name":"B","fields":["y"],"rows":[[7]]}}"""));

        // The page opens a .cpmx file of each program as a reviewer does (Ahmed's coordinator, 2027-01-01, after SAP2000's did not open): its results are read,
        // a long table is whole and its Display menu opens. Without a browser on the PC it is not checked.
        yield return ("views: the Viewer page opens a pack file of ETABS, SAP2000 and SAFE", () =>
        {
            if (CsiProMax.Assistant.ViewerCheck.FindBrowser() is not { } browser) return;
            foreach (var program in new[] { "ETABS", "SAP2000", "SAFE" })
            {
                using var bytes = new MemoryStream();
                using (var zip = new System.IO.Compression.ZipArchive(bytes, System.IO.Compression.ZipArchiveMode.Create, true))
                    foreach (var (name, text) in new[] {
                        ("manifest.json", $$"""{"format":"cpmx","version":1,"model":"m","program":"{{program}}","units":{"force":"kN","length":"m"},"analysis_run":true}"""),
                        ("model.json", """{"stories":[{"name":"Base","elevation":0,"height":0},{"name":"S1","elevation":3,"height":3}],"frames":[["C1","column","C500","S1",0,0,0,0,0,3]],"areas":[],"points":[["1",0,0,0],["2",0,0,3]],"supports":[[0,0,0,"fixed"]]}"""),
                        ("comments.json", "[]"),
                        ("tables/001.json", """{"name":"Joint Displacements","fields":["Joint","OutputCase","CaseType","StepType","StepNum","U1","U2","U3"],"parts":2,"rows":[["1","Dead","LinStatic","","","0","0","0"]]}"""),
                        ("tables/001-p2.json", """{"name":"Joint Displacements","part":2,"rows":[["2","Dead","LinStatic","","","0.01","0","0"]]}""") })
                        using (var w = new StreamWriter(zip.CreateEntry(name).Open())) w.Write(text);
                var folder = Path.Combine(Path.GetTempPath(), "cpm-pack-open-" + Guid.NewGuid().ToString("N")[..6]); Directory.CreateDirectory(folder);
                try
                {
                    var page = Path.Combine(folder, "page.html");
                    File.WriteAllText(page, html.Insert(html.LastIndexOf("</body>", StringComparison.Ordinal), $$"""
                        <script>(async () => { await openFile(new File([Uint8Array.from(atob("{{Convert.ToBase64String(bytes.ToArray())}}"), c => c.charCodeAt(0))], "m.cpmx"));
                        let said; try { said = [program, getComputedStyle($("drop")).display === "none" ? "open" : $("drop").textContent, disp.size && disp.get("Dead").size, menus().Display.length > 5 ? "menu" : "no menu"].join(" "); } catch (x) { said = x.message; }
                        const b = document.createElement("i"); b.id = "packOpened"; b.textContent = said; document.body.appendChild(b); })();</script>
                        """));
                    var (dom, error) = CsiProMax.Assistant.ViewerCheck.Browse(browser, Path.Combine(folder, "profile"), 120, "--dump-dom", "--virtual-time-budget=10000", new Uri(page).AbsoluteUri);
                    Check(dom is not null, "the browser ran: " + error);
                    var said = System.Text.RegularExpressions.Regex.Match(dom!, "id=\"packOpened\">([^<]*)<").Groups[1].Value;
                    Check(said == program.ToLowerInvariant() + " open 2 menu", program + ": " + said);
                }
                finally { try { Directory.Delete(folder, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }
            }
        });

        // No SAP2000 pack opened in the page from v0.4.127 to 0.5.1 ("That file could not be opened"): the Display tab looked through the menu before the items of other
        // programs were taken out. And a strip force without a level of its own (no GlobalZ) stopped the drawing of the view.
        yield return ("views: the Display tab reads the menu of its own program, and every name a strip's drawing uses is there", () =>
        {
            Same(Cut(html, "function forProgram(", "\n}\n") + "\n}\n" + Line(html, "const only = (programs, item)") + """
                let program = "sap2000"; const viewerMenus = () => ({Display: [["Undeformed Shape", "r:model"], only(["etabs"], ["Story Response Plots...", "dlg:storyPlot"]), 0, ["More", [only(["sap2000"], ["Mode Shapes...", "dlg:modes"])]]]});
                """ + Line(html, "  const flat = list => list.flatMap(") + Line(html, "  const items = flat(") + """
                console.log(items.map(i => i[0]).join("|"));
                """, "Undeformed Shape|Mode Shapes...");
            var tree = Cut(html, "  const items = flat(", "// SAP2000's Display tab"); Check(!tree.Contains("viewerMenus().Display)", StringComparison.Ordinal) || tree.Contains("forProgram(viewerMenus()).Display", StringComparison.Ordinal) && tree.Split("viewerMenus()").Length == 2, "the tab reads the menu of all programs");
            var strip = Cut(html, "function etrStripForcesView() {", "\n}\n"); Check(!strip.Contains("elevOf(", StringComparison.Ordinal) && strip.Contains("elevationOf(", StringComparison.Ordinal), "a strip's level");
        });

        // The Reactions form drew nothing from v0.4.127 on: a list of six values has an "at" of its own in newer browsers, which was taken for the joint's
        // place. And Show Contours and Extrude of Member Force stood behind a comment, so the ticks did nothing. Both found 2027-01-01.
        yield return ("views: ETABS's reactions are drawn at their joints and walls, and a frame's contours and extrusion follow their ticks", () =>
        {
            Same("""
            const size = 10, T = {posEdge: "b", negEdge: "r"}, res = {case: "Dead", etrR: {type: "point", plot: "arrows", comps: [2], f: [0, 0], m: [0, 0]}}, bandSet = () => ["x"], css = x => x, fmt = v => v.toFixed(2), lookFont = () => "", etrRange = () => null, sub = (a, b) => a.map((x, i) => x - b[i]), mul = (a, k) => a.map(x => x * k);
            const wall = [0, 0, 7, 0, 0, 0]; wall.at = [5, 0, 1]; const pointXyz = new Map([["1", [0, 0, 0]], ["2", [3, 0, 0]]]), reacts = new Map([["Dead", new Map([["1", [0, 0, 30, 0, 0, 0]], ["2", [0, 0, -3, 0, 0, 0]]])]]), wallReacts = new Map([["Dead", new Map([["W1", wall]])]]);
            const out = [], arrow = (g, a, b) => out.push(Math.round(a[0]) + (b[1] < a[1] ? " up" : " down")), g = {save() {}, restore() {}, translate() {}, rotate() {}, strokeText() {}, fillText(t) { out.push(t); }};
            """ + Cut(html, "function etrDrawReactions(", "// Display > Force/Stress Diagrams > Frame/Pier") + """
            const to = q => [q[0] * 100, -q[2] * 100, 0, true]; etrDrawReactions({mode: "3d"}, g, to, T); res.etrR.type = "wall"; etrDrawReactions({mode: "3d"}, g, to, T); console.log(out.join(" | "));
            """, "0 up | 30.00 | 300 down | -3.00 | 500 up | 7.00");
            var apply = Cut(html, "function etrApplyForces(d) {", "\n}\n").Split('\n');
            foreach (var set in new[] { "res.fContour = q(d, \"#fCont\").checked", "res.fExtrude = q(d, \"#fExt\").checked" }) Check(apply.Any(l => l.IndexOf(set, StringComparison.Ordinal) is >= 0 and var at && (l.IndexOf("//", StringComparison.Ordinal) is var c && (c < 0 || c > at))), "the form no longer keeps " + set);
        });
        // ETABS's own words over a view and at the left of its status line (RS1N, RS1P, one-check/results, 2027-01-01).
        yield return ("views: ETABS's results have its own titles and status line", () => Same(
            """
            let res = {}; const P = {tables: {m: {name: "Modal Periods And Frequencies", fields: ["Case", "Mode", "Period"], rows: [["Modal", "2", "0.43178681138747343"]]}}}, norm = s => String(s).toLowerCase().replace(/[^a-z0-9]/g, "");
            const etrOn = () => true, etrUnits = () => ({f: "kN", l: "m"}), displUnit = () => ({label: "mm", show: v => v * 1000}), envHas = (m, b) => b === "ENV", L = v => v, bandSet = () => Array(15), resCases = () => [0, 1, 20, 100].map(n => "FNA \u00B7 Step " + n), etrEnergy = {f: "Dead", u: "Dead"};
            const pointXyz = new Map([["1", [20, 0, 10.5]], ["2", [0, 0, 0]]]), meshPts = new Map([["~3", [8.4, 2.5, 10.5]]]), disp = new Map([["Dead", new Map([["1", [0, 0.0023920, -0.001]], ["2", [0, 0, 0]], ["~3", [0, 0, -0.0021523]], ["gone", [9, 9, 9]]])]]);
            """ + CasePart(html) + Columns(html) + Line(html, "const etrFComps = ") + Cut(html, "function etrTitle()", "// Display > Force/Stress Diagrams > Support/Spring") + """
            const t = (mode, c, comp, more) => { res = {mode, case: c, comp, ...more}; return etrTitle(); };
            console.log([t("deformed", "Dead"), t("deformed", "FNA \u00B7 Step 20"), t("deformed", "ENV \u00B7 Absolute Max"), t("deformed", "Modal \u00B7 Mode 2"), t("reactions", "Modal \u00B7 Mode 2"), t("forces", "Dead", "M3"), t("forces", "ENV", "P"), t("forces", "Dead", "V2", {etrComp: "IV"}),
              t("shell", "FNA \u00B7 Step 0", "F11"), t("shell", "Dead", "M11"), t("reactions", "ENV \u00B7 Absolute Max"), t("energy", "Dead")].join("\n"));
            const h = (mode, more) => { res = {mode, case: "Dead", ...more}; return etrHint(); }; console.log([h("deformed", {saidMax: "Dead"}), h("deformed"), h("reactions"), h("forces"), h("shell"), h("energy")].join("\n"));
            """, """
            - Displacements (Dead) [mm]
            - Displacements (FNA) Step 20/100 [mm]
            - Displacements (ENV) Abs Max [mm]
            Mode Shape (Modal) - Mode 2 - Period 0.43178681138747343
            Mode Shape (Modal) - Mode 2 - Period 0.43178681138747343
            Moment 3-3 Diagram (Dead) [kN-m]
            Axial Force Diagram (ENV) Max [kN]
            Inplane Shear Diagram (Dead) [kN]
            Resultant F11 Diagram (FNA) Step 0/100 [kN/m]
            Resultant M11 Diagram (Dead) [kN-m/m]
            Restraint Reactions (ENV) Abs Max [kN, kN-m]
            Relative Virtual Work/Volume (Dead/Dead)
            Max = 2.392 at [20, 0, 10.5]; Min = -2.152 at [8.4, 2.5, 10.5]
            Right Click on any Point for displacement values
            Right Click on any Point for reaction values
            Right Click on any Line for detailed diagram
            Right Click on any Shell Element for detailed diagram
            """));

        // The Reactions form drew nothing from v0.4.127 on: a list of six values has an "at" of its own in newer browsers, which was taken for the joint's place.
        yield return ("views: ETABS's reactions are arrows of one length with the number along them, also of a wall's reaction at its own place", () => Same(
            """
            const size = 10, res = {case: "Dead", etrR: {type: "point", plot: "arrows", comps: [2], f: [0, 0], m: [0, 0]}}, bandSet = () => ["x"], css = x => x, fmt = v => v.toFixed(2), lookFont = () => "", etrRange = () => null, sub = (a, b) => a.map((x, i) => x - b[i]), mul = (a, k) => a.map(x => x * k);
            const wall = [0, 0, 7, 0, 0, 0]; wall.at = [5, 0, 1]; const pointXyz = new Map([["1", [0, 0, 0]], ["2", [3, 0, 0]]]), reacts = new Map([["Dead", new Map([["1", [0, 0, 30, 0, 0, 0]], ["2", [0, 0, -3, 0, 0, 0]]])]]), wallReacts = new Map([["Dead", new Map([["W1", wall]])]]);
            const out = [], f = v => Math.round(v), arrow = (g, a, b) => out.push([a[0], a[1], b[0], b[1]].map(f).join()), g = {save() {}, restore() {}, translate() {}, rotate(r) { out.push(f(r * 180 / Math.PI)); }, strokeText() {}, fillText(t) { out.push(t); }};
            """ + Cut(html, "function etrDrawReactions(", "// Display > Force/Stress Diagrams > Frame/Pier") + """
            const to = q => [q[0] * 100, -q[2] * 100, 0, true]; etrDrawReactions({mode: "3d"}, g, to, {}); res.etrR.type = "wall"; etrDrawReactions({mode: "3d"}, g, to, {}); console.log(out.join(" "));
            """, "0,60,0,0 -90 30.00 300,-60,300,0 -90 -3.00 500,-40,500,-100 -90 7.00"));

        // ETABS 23.2's pictures of RS1P (displays-0102, 2027-01-02): a typed range of -1 to 1 writes -1 to 1 on the scale's inner edges; a pier is one line up its wall, with its axis 2 along it;
        // and an element's arrows are the two principal values of the mean of its corners.
        yield return ("views: ETABS's typed contour range, its pier diagrams and its shell arrows are as its own pictures", () => Same(
            """
            const program = "etabs", stories = [], res = {fInc: {piers: true}, case: "Dead", comp: "MMax"}, sub = (a, b) => a.map((x, i) => x - b[i]), add = (a, b) => a.map((x, i) => x + b[i]), mul = (a, k) => a.map(x => x * k), len = a => Math.hypot(...a), unitv = a => mul(a, 1 / len(a)), cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
            const wall = {id: 3, type: "a", name: "W1", pts: [[24, 0, 0], [20, 0, 0], [20, 0, 3.5], [24, 0, 3.5]]}, areas = [wall], rowPlacer = () => r => ({key: r[0], objs: [wall]}), caseKey = (t, r, c) => r[c], envOf = k => ({base: k, part: ""}), envRows = t => t, geoGen = 1, runName = (k, n) => n, meshPts = new Map(), assign = {a: {}}, shellAxes = () => [[1, 0, 0], [0, 1, 0]];
            const etrWallForceTables = () => [{fields: ["Pier", "OutputCase", "Location", "M3"], rows: [["P1", "Dead", "Top", "-5.5"], ["P1", "Dead", "Bottom", "2419.46"]]}], pointXyz = new Map([["1", [0, 0, 0]], ["2", [2, 0, 0]], ["3", [2, 1, 0]], ["4", [0, 1, 0]]]), f = ["UniqueName", "Element", "Joint", "OutputCase", "M11", "M22", "M12", "MMax", "MMin", "MAngle"];
            const P = {tables: {s: {fields: f, rows: [["W1", "E", "1", "Dead", 4, 0, 0, 4, 0, 0], ["W1", "E", "2", "Dead", 2, 0, 2, 0, 0, 0], ["W1", "E", "3", "Dead", 2, 0, 0, 2, 0, 0], ["W1", "E", "4", "Dead", 4, 0, 2, 0, 0, 0]].map(r => r.map(String))}}}, shellFields = [{name: "MMax", f: "MMax", t: "s"}];
            """ + Line(html, "const norm = s =>") + Columns(html) + Cut(html, "const rangeSteps = ", "\n// The numbers of a scale as the programs write them") + "\n" + Cut(html, "function etrWallLines(", "function etrDrawWallForces(") + Cut(html, "function shellArrowFields(", "function shellDrawArrows(") + """
            const [a, b] = contourEnds(-1, 1, 15, true), st = (b - a) / 15, w = etrWallLines({mode: "3d", vis: {3: true}}, "M3", "Dead")[0], g = shellArrows().list;
            console.log([(a + st).toFixed(2), (a + 2 * st).toFixed(2), (b - st).toFixed(2)].join(" "), "|", w.a.join(), w.b.join(), w.wallAx.e2.join(), w.wallRows.map(r => r.s + ":" + r.M3).join(), "|", g.map(x => x.v.toFixed(3) + "@" + x.at.join() + " " + x.side).join(" "));
            """, "-1.00 -0.85 1.00 | 22,0,0 22,0,3.5 1,0,0 0:2419.46,3.5:-5.5 | 3.303@1,0.5,0 1 -0.303@1,0.5,0 1"));

        yield return ("plot functions: the Display menus open them when the results hold steps", () =>
        {
            foreach (var words in new[] { "[\"Plot Functions...\", \"xy:history\", \"F12\", !fnTables().length", "[\"Links...\", \"fn:links\", \"\", !fnLinkTables()]", "[\"Show Plot Functions...\", \"xy:history\", \"F12\", !fnTables().length", "name === \"xy:history\" && fnTables().length", "return fnWindow(name.slice(3))" })
                Check(html.Contains(words), "the viewer has no longer " + words);
        });
    }
}
