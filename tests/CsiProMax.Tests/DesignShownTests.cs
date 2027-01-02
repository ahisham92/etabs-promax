using System.Globalization;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;

/// <summary>
/// What the viewer shows of each design, from rows with ETABS 23.2's own field keys (its list of tables, Ahmed's PC). Until
/// 2026-12-24 a beam's minimum steel and moment stood as its reinforcing, a column's shear or joint ratio as its P-M-M ratio,
/// and a pier's reinforcing, slab strips and columns' shear steel were not shown at all.
/// </summary>
static class DesignShownTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static void Equal(string want, string got, string what) => Check(want == got, $"{what}: {got}, not {want}");

    /// <summary>The viewer's own functions, with a small model: beam B1, column C1, a pier P1 of one wall, all on Story1.</summary>
    static string Viewer(string html)
    {
        string Cut(string from, string to)
        {
            int a = html.IndexOf(from, StringComparison.Ordinal), b = a < 0 ? -1 : html.IndexOf(to, a, StringComparison.Ordinal);
            Check(a >= 0 && b > a, "the viewer has no longer \"" + from + "\" before \"" + to + "\"");
            return html[a..b];
        }
        return """
            const norm = s => String(s).toLowerCase().replace(/[^a-z0-9]/g, ""), $ = () => ({querySelector: () => ({}), value: "kind"}), fmt = x => String(+x.toFixed(6));
            const sub = (a, b) => a.map((x, i) => x - b[i]), add = (a, b) => a.map((x, i) => x + b[i]), mul = (a, k) => a.map(x => x * k), len = a => Math.hypot(...a);
            const program = "etabs", unit = "m", res = {mode: "design", dvalues: true, dnames: false, dfam: "", dshow: ""}, sectionMat = new Map(), stories = [{name: "Story1", elevation: 3}], slabLevel = () => 0, pointXyz = new Map();
            const frames = [{id: 1, type: "f", kind: "beam", name: "1", label: "B1", story: "Story1", a: [0, 0, 3], b: [6, 0, 3]}, {id: 2, type: "f", kind: "column", name: "2", label: "C1", story: "Story1", a: [0, 0, 0], b: [0, 0, 3]}];
            const areas = [{id: 3, type: "a", kind: "wall", name: "7", story: "Story1", pts: [[9, 0, 0], [12, 0, 0], [12, 0, 3], [9, 0, 3]]}];
            let ratio = new Map();
            const P = {model: {wall_labels: [["a", "7", "P1", ""]]}, tables: JSON.parse(require("fs").readFileSync(process.argv[2], "utf8"))};
            """ + "\n" + Cut("function col(fields, ...names)", "\n") + "\n" + Cut("const famInfo = {", "// A Design Input shown on the members") + Cut("const frameFam = k =>", "// Its Design Input list") + "\n";
    }

    static JsonObject Table(string name, string fields, params string[] rows) => new()
    {
        ["name"] = name, ["fields"] = new JsonArray(fields.Split('|').Select(f => (JsonNode)f).ToArray()),
        ["rows"] = new JsonArray(rows.Select(r => (JsonNode)new JsonArray(r.Split('|').Select(v => (JsonNode)v).ToArray())).ToArray()),
    };

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("design shown: every design's own fields, with ETABS's field keys, on the member, pier, strip or point they belong to", () =>
        {
            var tables = new JsonObject();
            foreach (var t in new[]
            {
                Table("Concrete Beam Design Summary - ACI 318-19", "Story|Label|UniqueName|DesignSect|Station|Status|AsTopCombo|AsMinTop|AsTop|AsBotCombo|AsMinBot|AsBot|VCombo|VRebar|TLngCombo|TLngRebar|TTrnCombo|TTrnRebar|WarnMsg|ErrMsg",
                    "Story1|B1|1|B300|0.25|No Message|U1|0.0009|0.0011|U1|0.0008|0.0005|U1|0.00071|U1|0.0002|U1|0.0001|No Message|No Message",
                    "Story1|B1|1|B300|3|No Message|U1|0.0009|0.0002|U1|0.0008|0.0007|U1|0.0003|U1|0|U1|0|No Message|No Message"),
                // a beam with no tendon: ETABS lists the stress checks as 0 with no combination, so B1 has no ratio; B2 has one
                Table("Concrete Beam Design - Flexural Stress Check - Normal", "Story|Label|UniqueName|DesignSect|Station|CmbTensTop|DCTensTop|CmbCompTop|DCCompTop",
                    "Story1|B1|1|B300|3||0||0", "Story1|B2|9|B300|3|U1|0.44||0"),
                Table("Concrete Beam Flexure Envelope - ACI 318-19", "Story|Label|UniqueName|DesignSect|Location|AsTopCombo|MomentTop|AsTop|AsBotCombo|MomentBot|AsBot|Status",
                    "Story1|B1|1|B300|End-I|U1|-250|0.0011|U1|90|0.0005|No Message"),
                Table("Concrete Column Design Summary - ACI 318-19", "Story|Label|UniqueName|DesignSect|Station|DesignOpt|Status|PMMRatio|PMMCombo|AsMin|As|BarAs|CornerBarAs|VMajCombo|VMajRebar|VMinCombo|VMinRebar|WarnMsg|ErrMsg",
                    "Story1|C1|2|C500|0|Check|No Message|0.62|U1|0.0025|0.0041|0|0|U1|0.0004|U1|0.0006|No Message|No Message"),
                Table("Concrete Joint Design Summary - ACI 318-19", "Story|Label|UniqueName|DesignSect|Status|BCMajCombo|BCMajRatio|BCMinCombo|BCMinRatio|JSMajCombo|JSMajRatio|JSMinCombo|JSMinRatio|WarnMsg|ErrMsg",
                    "Story1|C1|2|C500|No Message|U1|0.91|U1|0.44|U1|1.31|U1|0.2|No Message|No Message"),
                Table("Shear Wall Pier Design Summary - ACI 318-19", "Story|Pier|Station|DesignType|ReinfPcent|CurrPcent|DCRatio|PierLeg|Length|AsLeft|AsRight|ShearAv|BZoneLength|WarnMsg|ErrMsg",
                    "Story1|P1|Top|Uniform|0.25|0.4|0.55|Top Leg 1|3|0.001|0.002|0.00075|Not Required|No Message|No Message", "Story1|P1|Bottom|Uniform|0.31|0.4|0.71|Bottom Leg 1|3|0.001|0.003|0.0008|0.6|No Message|No Message"),
                Table("Shear Wall Spandrel Design Summary - ACI 318-19", "Story|Spandrel|Station|TopRebar|BotRebar|AVert|AHorz|WarnMsg|ErrMsg", "Story1|S1|Left|0.0005|0.0006|0.0004|0.0003|No Message|No Message"),
                // a spandrel made of a beam: ETABS keeps its label in a field of its own name (SpandLabel; Ahmed's PC, 2026-12-24)
                Table("Frame Assignments - Spandrel Labels", "Story|Label|UniqueName|SpandLabel", "Story1|B1|1|S1"),
                // a column ETABS designs, not checks, has no ratio at all: nothing to show it by
                Table("Composite Column Design Summary - AISC 360-16", "Story|Label|UniqueName|DesignSect|PMMRatio|VMajRatio", "Story1|C1|2|C500||0.31"),
                Table("Concrete Slab Design - Flexure and Shear Data", "Story|StripObject|Station|ConcWidth|FTopCombo|FTopMoment|FTopArea|FTopAMin|FBotCombo|FBotMoment|FBotArea|FBotAMin|VCombo|VForce|VArea|Status|GlobalX|GlobalY|Layer",
                    "Story1|CSA1|0|3|U1|-80|0.0012|0.0004|U1|10|0.0001|0.0004|U1|50|0|No Message|0|2|A", "Story1|CSA1|4|3|U1|-20|0.0003|0.0004|U1|60|0.0009|0.0004|U1|50|0|No Message|4|2|A"),
                Table("Concrete Slab Design - Punching Shear Data", "Story|Point|GlobalX|GlobalY|ReinfType|Status|Ratio|Combo|Depth|Perimeter|Location", "Story1|1|0|0|None|OK|0.83|U1|0.2|2.8|Interior"),
                Table("Steel Frame Design Summary - AISC 360-22", "Story|Label|UniqueName|DesignType|DesignSect|Status|PMMCombo|PMMRatio|PRatio|MMajRatio|MMinRatio|VMajCombo|VMajRatio|VMinCombo|VMinRatio|SigmaECombo|SigmaERatio|Message",
                    "Story1|B1|1|Beam|W18|No Message|U1|0.483|0.1|0.38|0|U1|0.77|U1|0.02|||No Message"),
                Table("Composite Beam Design Summary - AISC 360-22", "Story|Label|UniqueName|DesignSect|StudLayout|OverallRatio|PassFail|PCC|StudRatio|ConShrRat|StrPMRat", "Story1|B1|1|W18|30|0.66|Pass|50|1.8|0.2|0.66"),
            }) tables[t["name"]!.GetValue<string>()] = t;
            var file = Path.Combine(Path.GetTempPath(), "cpm-design-" + Guid.NewGuid().ToString("N")[..8] + ".json");
            File.WriteAllText(file, tables.ToJsonString());
            try
            {
                var js = Viewer(File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"))) + """
                    readRatios();
                    for (const fam of design) for (const s of designShows(fam)) {
                      res.mode = "design"; res.dfam = fam.key; res.dshow = s.id; buildDesignView();
                      console.log(`${fam.key} ${s.id}: ` + dview.labels.map(l => `${l.text}@${l.at.map(x => +x.toFixed(2))}`).join(" "));
                    }
                    console.log("largest: " + design.map(f => f.key + " " + f.list.map(i => i.label + "=" + i.ratio).join(",")).join("; "));
                    """;
                if (SpectrumFormCurveTests.Node(js, file) is not { } said) return; // a PC without node; GitHub's runners have it
                foreach (var want in new[]
                {
                    // top and bottom steel at the stations (not the minimum, not the moment, not the envelope's place), the column's own steel with them
                    "concrete long: 1100@0.25,0,3 500@0.25,0,3 200@3,0,3 700@3,0,3 4100@0,0,0.12",
                    "concrete dc: 0.62@0,0,0.12", "concrete js: 1.31@0,0,1.5", "concrete bc: 0.91@0,0,1.5",
                    "concrete shear: 710@0.25,0,3 300@3,0,3 400@0,0,0.12 600@0,0,0.12", "concrete tor: 100@0.25,0,3 200@0.25,0,3 0@3,0,3 0@3,0,3",
                    "steel dc: 0.483@3,0,3", "steel vr: 0.77@3,0,3", "composite dc: 0.66@3,0,3",
                    "pier dc: 0.55@10.5,0,2.46 0.71@10.5,0,0.54", "pier edge: 1000@10.5,0,2.46 2000@10.5,0,2.46 1000@10.5,0,0.54 3000@10.5,0,0.54",
                    "compcol vr: 0.31@0,0,1.5", "pier pct: 0.25@10.5,0,2.46 0.31@10.5,0,0.54", "pier cur: 0.4@10.5,0,2.46 0.4@10.5,0,0.54", "pier shear: 750@10.5,0,2.46 800@10.5,0,0.54",
                    // strips and punching at the points ETABS gives, on their story; the largest first
                    "slab long: 1200@0,2,3 900@4,2,3 300@4,2,3 100@0,2,3", "punching dc: 0.83@0,0,3",
                    "largest: steel B1=0.77; concrete B1=undefined,B2=0.44,C1=1.31; composite B1=0.66; compcol C1=0.31; pier P1=0.71; spandrel S1=undefined; slab CSA1=undefined; punching 1=0.83",
                    "spandrel long: 500@0.24,0,3 600@0.24,0,3", "spandrel shear: 400@0.24,0,3 300@0.24,0,3",
                })
                    Check(said.Split('\n').Any(l => l.Trim() == want), "not shown as ETABS has it: " + want + "\nshown:\n" + said);
                Check(!said.Contains("compcol dc", StringComparison.Ordinal), "an output with no value in any row is not offered");
            }
            finally { File.Delete(file); }
        });

        yield return ("design shown: composite and masonry walls, encased columns, a strip's stresses and a punching check with no number, by ETABS 23.2's own field keys", () =>
        {
            var tables = new JsonObject();
            foreach (var t in new[]
            {
                Table("Shear Wall Pier Design Summary - AISC 360-22 Composite", "Story|Pier|Station|Pucombo|Pu|Pn|Pratio|Vucombo|Vleg|Vu|Vn|Vratio|PMMcombo|PMMpu|PMMru|PMMrn|PMMratio|AreaOfSteel|Slenderness|TieBars",
                    "Story1|P1|Top|U1|-900|3000|0.3|U2|Leg 1|400|500|0.8|U1|-900|1|2|0.45|0.02|OK|OK", "Story1|P1|Bottom|U1|-950|3000|0.32|U2|Leg 1|400|500|0.82|U1|-950|1|2|0.65|0.02|OK|OK"),
                Table("Shear Wall Spandrel Design Summary - AISC 360-22 Composite", "Story|Spandrel|Station|Vucombo|Vu|Vn|Vratio|Mucombo|Mu|Mn|Mratio|AreaOfSteel|Slenderness", "Story1|S1|Left|U1|10|20|0.5|U1|7|10|0.7|0.004|OK"),
                Table("Frame Assignments - Spandrel Labels", "Story|Label|UniqueName|SpandLabel", "Story1|B1|1|S1"),
                Table("Composite Column Encased Summary - Chinese 2010", "Story|Label|UniqueName|DesignSect|Station|DesignOpt|Status|CompRatio|PMMCombo|AsMin|As|PMMRatio|VMajCombo|LambdaMajor|rhoVMajor|VMajRebar|VMinCombo|LambdaMinor|rhoVMinor|VMinRebar|WarnMsg|ErrMsg|CompMsg",
                    "Story1|C1|2|SRC|0|Check|No Message|0.95|U1|0.002|0.003|0.6|U1|2|0.01|0.0005|U1|2|0.01|0.0004|No Message|No Message|No Message"),
                Table("Concrete Slab Design - Flexural Stress Check - Normal", "Story|StripObject|Station|ConcWidth|CmbTensTop|DCTensTop|CmbCompTop|DCCompTop|CmbTensBot|DCTensBot|CmbCompBot|DCCompBot|GlobalX|GlobalY|Layer",
                    "Story1|CSA1|0|3|U1|0.4|U1|0.2||0||0|0|2|A"),
                Table("Concrete Slab Design - Punching Shear Data", "Story|Point|GlobalX|GlobalY|ReinfType|Status|Ratio|Combo|Depth|Perimeter|Location", "Story1|1|0|0|None|OK|0.83|U1|0.2|2.8|Interior", "Story1|2|6|0|None|Not calculated|N/C|||||"),
            }) tables[t["name"]!.GetValue<string>()] = t;
            var file = Path.Combine(Path.GetTempPath(), "cpm-design-" + Guid.NewGuid().ToString("N")[..8] + ".json");
            File.WriteAllText(file, tables.ToJsonString());
            try
            {
                var js = Viewer(File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"))) + """
                    readRatios();
                    for (const fam of design) for (const s of designShows(fam)) {
                      res.mode = "design"; res.dfam = fam.key; res.dshow = s.id; buildDesignView();
                      console.log(`${fam.key} ${s.id}: ` + dview.labels.map(l => `${l.text}@${l.at.map(x => +x.toFixed(2))}`).join(" "));
                    }
                    console.log("largest: " + design.map(f => f.key + " " + f.list.map(i => i.label + "=" + i.ratio).join(",")).join("; "));
                    """;
                if (SpectrumFormCurveTests.Node(js, file) is not { } said) return; // a PC without node; GitHub's runners have it
                foreach (var want in new[]
                {
                    "pier dc: 0.45@10.5,0,2.46 0.65@10.5,0,0.54", "pier pr: 0.3@10.5,0,2.46 0.32@10.5,0,0.54", "pier vr: 0.8@10.5,0,2.46 0.82@10.5,0,0.54", "pier ws: 20000@10.5,0,2.46 20000@10.5,0,0.54",
                    "spandrel dc: 0.7@0.24,0,3", "spandrel mr: 0.7@0.24,0,3", "spandrel vr: 0.5@0.24,0,3", "spandrel ws: 4000@0.24,0,3",
                    "compcol dc: 0.6@0,0,0.12", "compcol long: 3000@0,0,0.12", "slab st: 0.4@0,2,3", "punching dc: 0.83@0,0,3 N/C@6,0,3",
                    // the compression ratio of a Chinese column is no demand over capacity
                    "largest: compcol C1=0.6; pier P1=0.82; spandrel S1=0.7; slab CSA1=0.4; punching 1=0.83,2=undefined",
                })
                    Check(said.Split('\n').Any(l => l.Trim() == want), "not shown as ETABS has it: " + want + "\nshown:\n" + said);
            }
            finally { File.Delete(file); }
        });

        // ETABS 23.2's own row of a joint whose punching was not calculated has no ratio at all: the joints' X was drawn as the result of the check (F54, 2027-01-02). ETABS writes N/C there (Design/Slab-punching-view).
        yield return ("design shown: punching that was not calculated says N/C at the joint and never draws where the joint stands (F54, 2027-01-02)", () =>
        {
            const string name = "Concrete Slab Design - Punching Shear Data";
            var file = Path.Combine(Path.GetTempPath(), "cpm-design-" + Guid.NewGuid().ToString("N")[..8] + ".json");
            File.WriteAllText(file, new JsonObject { [name] = Table(name, "Story|Point|GlobalX|GlobalY|ReinfType|Status|Ratio|Combo|Depth|Perimeter|Location", "Story1|1|0|0|None|Not Calculated|||||", "Story1|2|6|0|None|Not Calculated|||||") }.ToJsonString());
            try
            {
                var js = Viewer(File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"))) + """
                    readRatios();
                    const fam = design[0], shows = designShows(fam); res.mode = "design"; res.dfam = fam.key; res.dshow = shows[0].id; buildDesignView();
                    console.log(`${fam.key} ${shows.map(s => s.id)} ${fam.fields.map(f => f.name)}: ` + dview.labels.map(l => `${l.text}@${l.at}`).join(" "));
                    """;
                if (SpectrumFormCurveTests.Node(js, file) is not { } said) return; // a PC without node; GitHub's runners have it
                Equal("punching dc : N/C@0,0,3 N/C@6,0,3", said.Trim(), "shown");
            }
            finally { File.Delete(file); }
        });

        // ETABS 23.2's Display Concrete Frame Design Results (c2 pictures, 2027-01-01): a beam's zones are a quarter of its clear length at each end, and a display ETABS
        // keeps out of its tables shows N/A, never a number of ours.
        yield return ("design shown: ETABS's own list of frame results, a beam in its three zones and the numbers as its window writes them (F52, F53, 2027-01-02)", () =>
        {
            var tables = new JsonObject();
            foreach (var t in new[]
            {
                Table("Concrete Beam Design Summary - ACI 318-19", "Story|Label|UniqueName|DesignSect|Station|Status|AsTop|AsMinTop|AsBot|AsMinBot|VRebar|TLngRebar|TTrnRebar|totTopRebar|totBotRebar|WarnMsg|ErrMsg",
                    "Story1|B1|1|B300|0|No Message|0.0005|0|0.0006|0|0.0004|0|0.0001|0.0005|0.0006|No Message|No Message", "Story1|B1|1|B300|1.5|No Message|0.0002|0|0.0003|0|0.0003|0|0|0.0002|0.0003|No Message|No Message",
                    "Story1|B1|1|B300|3|No Message|0.0001|0|0.0007|0|0.0001|0|0|0.0001|0.0007|No Message|No Message", "Story1|B1|1|B300|4.5|No Message|0.0003|0|0.0002|0|0.0003|0|0|0.0003|0.0002|No Message|No Message",
                    "Story1|B1|1|B300|6|No Message|0.0009|0|0.0004|0|0.0006|0|0.0002|0.0009|0.0004|No Message|No Message"),
                Table("Concrete Column Design Summary - ACI 318-19", "Story|Label|UniqueName|DesignSect|Station|DesignOpt|Status|PMMRatio|As|VMajRebar|VMinRebar|WarnMsg|ErrMsg", "Story1|C1|2|C500|0|Check|No Message|0.62|0.0041|0.0004|0.0006|No Message|No Message"),
            }) tables[t["name"]!.GetValue<string>()] = t;
            var file = Path.Combine(Path.GetTempPath(), "cpm-design-" + Guid.NewGuid().ToString("N")[..8] + ".json");
            File.WriteAllText(file, tables.ToJsonString());
            try
            {
                var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
                int a = html.IndexOf("const etgFrameOut = {", StringComparison.Ordinal), b = html.IndexOf("const etgNone = t =>", StringComparison.Ordinal);
                Check(a > 0 && b > a, "the viewer's frame displays");
                var js = Viewer(html) + "\nconst hmSay = t => console.log(\"said: \" + t), etgAreaU = () => [1e6, \"mm²/m\", 1e6, \"mm²\"], etgPeaks = v => [v.indexOf(Math.max(...v))];\n" + html[a..b] + """
                    readRatios(); const fam = design.find(f => f.key === "concrete"); res.dfam = "concrete";
                    const show = name => { etgFrameView(fam, "fo" + etgFrameOut.concrete.findIndex(x => x[0] === name)); console.log(name + ": " + dview.labels.map(l => l.text + "@" + l.at.map(x => +x.toFixed(2)) + (l.dy < 0 ? "^" : "")).join(" ")); };
                    ["Total Longitudinal Reinforcing", "Shear Plus Torsion Reinforcing", "Joint Shear Capacity Ratios", "Column P-M-M Interaction Ratios"].forEach(show);
                    res.etgB = {type: "l", bars: "tot", vals: true}; etgBeamView(fam); console.log("beam: " + dview.labels.map(l => l.text).join(" ") + " " + dview.title);
                    """;
                if (SpectrumFormCurveTests.Node(js, file) is not { } said) return; // a PC without node; GitHub's runners have it
                Equal("""
                    Total Longitudinal Reinforcing: 500@1,0,3^ 600@1,0,3 300@3,0,3^ 700@3,0,3 900@5,0,3^ 400@5,0,3 4100@0,0,1.5^
                    Shear Plus Torsion Reinforcing: 600@1,0,3^ 300@3,0,3^ 1000@5,0,3^ 400@0,0,1.5^ 600@0,0,1.5
                    Joint Shear Capacity Ratios: N/A@0,0,2.4^ N/A@0,0,2.4
                    Column P-M-M Interaction Ratios: 0.620@0,0,1.5
                    beam: 900 700 Beam Total Longitudinal Rebar  [mm²]
                    """.ReplaceLineEndings("\n").Trim(), said.ReplaceLineEndings("\n").Trim(), "shown");
            }
            finally { File.Delete(file); }
        });

        // The pier P1 and the spandrel S1 of ETABS 23.2's own tables of design-engine, and what its pictures 1872 to 1874 show for them (2027-01-02).
        yield return ("design shown: ETABS's wall displays: a uniform pier's 0.25% of 3000 x 250 is the picture's 1875 mm², and a spandrel's bars stand above and below it", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            string Cut(string from, string to) { int a = html.IndexOf(from, StringComparison.Ordinal), b = a < 0 ? -1 : html.IndexOf(to, a, StringComparison.Ordinal); Check(a >= 0 && b > a, from); return html[a..b]; }
            var file = Path.Combine(Path.GetTempPath(), "cpm-design-" + Guid.NewGuid().ToString("N")[..8] + ".json");
            File.WriteAllText(file, "{}");
            try
            {
                var js = "const norm = s => String(s).toLowerCase().replace(/[^a-z0-9]/g, \"\"), isNum = v => v !== \"\" && v !== null && isFinite(v), etgAreaU = () => [1e3, \"mm²/m\", 1, \"mm²\"];\n" + Cut("const csiField = ", "\n") + "\n" + Cut("function etgWallVals(", "function etgWallView(") + """
                    const row = (st, o) => ({st, fields: Object.keys(o), raw: Object.values(o)}), it = rows => ({list: [{objs: [1], rows}]});
                    const pier = it([row("Top", {ReinfPcent: "0.25", PierLeg: "Top Leg 1", Length: "3000", Thickness: "250", ShearAv: "0.63"}), row("Bottom", {ReinfPcent: "0.25", PierLeg: "Bottom Leg 1", Length: "3000", Thickness: "250", ShearAv: "0.63"})]);
                    const span = it([row("Left", {TopRebar: "101", BotRebar: "60", AVert: "0.75", AHorz: "0.75", ADiag: ""}), row("Right", {TopRebar: "101", BotRebar: "60", AVert: "0.75", AHorz: "0.75", ADiag: ""})]);
                    for (const [f, i] of [[pier, 0], [pier, 1], [pier, 3], [span, 5], [span, 6], [span, 7]]) console.log(etgWallVals(f, i).map(x => x.slice(1).join("/")).join(" "));
                    """;
                if (SpectrumFormCurveTests.Node(js, file) is not { } said) return; // a PC without node; GitHub's runners have it
                Equal("""
                    Top/1875/ Bottom/1875/
                    Top/0.0025/ Bottom/0.0025/
                    Top/630.00/ Bottom/630.00/
                    Left/101/60 Right/101/60
                    Left/750.00/750.00 Right/750.00/750.00
                    Left/0/
                    """.ReplaceLineEndings("\n").Trim(), said.ReplaceLineEndings("\n").Trim(), "shown");
            }
            finally { File.Delete(file); }
        });

        // Numbers of ETABS 23.2's own tables of the model design-engine; the form of the beam B9 was pictured with them (c7-steel-beam, F89 to F91, 2027-01-02).
        yield return ("design shown: ETABS's interactive steel and composite forms and the composite design data have its tables' values, and a dash where no table has one (F89 to F92)", () =>
        {
            var tables = new JsonObject();
            foreach (var t in new[]
            {
                Table("Steel Frame Design Summary - AISC 360-16", "Story|Label|UniqueName|DesignType|DesignSect|Status|PMMCombo|PMMRatio|PRatio|MMajRatio|MMinRatio|VMajCombo|VMajRatio|VMinCombo|VMinRatio",
                    "Story1|B1|1|Beam|W18X50|No Message|DStlS2(C)|0.562|0|0.562|0|DStlS2|0.387||0"),
                Table("Steel Beam Envelope - AISC 360-16", "Story|Label|UniqueName|DesignSect|PMMRatio|PMMCombo|VMajRatio|VMinRatio|SectClass|VIEnd|VJEnd", "Story1|B1|1|W18X50|0.562 = 0 + 0.562 + 0|DStlS2|0.387|0|Slender|310426.98|329757.55"),
                Table("Steel Beam Deflection Envelope - AISC 360-16", "Story|Label|UniqueName|ElemType|DesignSect|LLRF|Length|DeflType|Combo|Station|DefValue|DefLimit|DefRatio|Status", "Story1|B1|1|Special Moment Frame|W18X50|0.689941|6000|Dead Load|DStlD1|3000|3.9|50|0.078355|OK"),
                Table("Composite Beam Design Envelope - AISC 360-16", "Story|Label|UniqueName|DesignSect|StudLayout|BeamCamber|OverallRatio|PCC|StrShr|StrShrCapacity|StrShrRat|ConstrPM|ConstrPMCapacity|ConstPMRat|StrPM|StrPMCapacity|StrPMRat|PCDLDf|PCDLDfLimit|PCDLDfRat|TotCamDf|TotCamDfLimit|TotCamDfRat|WalkAcclRat",
                    "Story1|B1|1|W16X31|10|44.45|0.112|0|2752.35|583495.52|0.005|5967225.85|53304325.58|0.112|5967225.85|274553158.28|0.022|1.067|0|-1|1.067|37.5|0.028|"),
            }) tables[t["name"]!.GetValue<string>()] = t;
            var file = Path.Combine(Path.GetTempPath(), "cpm-design-" + Guid.NewGuid().ToString("N")[..8] + ".json");
            File.WriteAllText(file, tables.ToJsonString());
            try
            {
                var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
                string Part(string from, string to) { int a = html.IndexOf(from, StringComparison.Ordinal), b = a < 0 ? -1 : html.IndexOf(to, a, StringComparison.Ordinal); Check(a > 0 && b > a, "the viewer has " + from); return html[a..b]; }
                var js = Viewer(html) + "\nconst esc = String, forces = new Map(), lu = () => \"mm\"; P.manifest = {units: {force: \"N\", length: \"mm\"}}; P.details = {a: {name: \"Concrete Column Design Summary - ACI 318-19\", fields: [\"UniqueName\", \"Station\", \"PMMCombo\"], rows: [[\"2\", \"0\", \"DConS1\"], [\"3\", \"0\", \"DConS1\"], [\"2\", \"0\", \"DConS2\"]]}};\n"
                    + Part("const lenM = ", "\n") + "\n" + Part("const uForce = ", "\n") + "\n" + Part("const etgCompData = ", "// \"Display Steel Frame Design Results\"") + """

                    function csiReview(it, o, w) { console.log(w.now.join(" ")); for (const r of [...w.strength, ...w.second]) console.log((r.bold ? "* " : "") + r.cells.join(" | ")); return true; }
                    readRatios(); const of = k => design.find(f => f.key === k).list[0];
                    csiSteelReview(of("steel"), frames[0]); csiCompositeReview(of("composite"), frames[0]);
                    etgCompDataView(design.find(f => f.key === "composite")); console.log(dview.title + ": " + dview.labels.map(l => l.text).join(", "));
                    console.log(csiEachCombo({fam: "concrete"}, frames[1]).map(r => csiField(r)("pmmcombo")).join(" "));
                    """;
                if (SpectrumFormCurveTests.Node(js, file) is not { } said) return; // a PC without node; GitHub's runners have it
                Equal("""
                    W18X50 0.562
                    Major Shear (kN) | DStlS2 | - | 329.7575 | - | 0.387
                    Major Axis Bending (kN-m) | DStlS2 | - | - | - | 0.562
                    * Eqn. (Interaction) | DStlS2 | - | - | - | 0.562
                    * Dead Load | DStlD1 | 3 m | 3.9 | 50 | 0.078
                    W16X31 10 44.5 0.112
                    Shear at Ends (kN) | 2.7523 | 583.4955 | 0.005
                    * Construction Bending (kN-m) | 5.9672 | 53.3043 | 0.112
                    Positive Bending (kN-m) | 5.9672 | 274.5532 | 0.022
                    Constr. Dead Defl. (mm) | 1.067 | No Limit | N/A
                    * Total Defl. - Camber (mm) | 1.067 | 37.5 | 0.028
                    Composite Design - Design Data (Sections, Stud, Camber): W16X31 (10), C=44.5
                    DConS1 DConS2
                    """.ReplaceLineEndings("\n").Trim(), said.ReplaceLineEndings("\n").Trim(), "shown");
            }
            finally { File.Delete(file); }
        });

        // SAP2000 26.3's own tables of the model DM designed for each combination alone, and the numbers of its form's Tabular Data of columns 2 and 12 (error 39, 2027-01-02).
        yield return ("design shown: every combination of a concrete column, designed one at a time, is the list SAP2000's own form has (error 39, 2027-01-02)", () =>
        {
            var lines = File.ReadAllLines(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples/sap-column-each-combination.txt")).Select(l => l.Split('|')).ToList();
            var sap = new ColumnSap(lines);
            var said = new List<string>();
            var key = new TableName("k", "Concrete Design 1 - Column Summary Data - ACI 318-19", false);
            JsonObject? Read(bool restore = false) { said.Clear(); return CsiProMax.Assistant.Sap2000.SapColumnCombos.Read(sap, key, TimeSpan.FromMinutes(5), restore, () => false, said); }
            var got = Read();
            Check(got is not null, string.Join(" ", said));
            var t = got!["Concrete Details 1 - Column Summary Data - ACI 318-19"]!;
            var f = t["fields"]!.AsArray().Select(x => x!.ToString()).ToList();
            var rows = t["rows"]!.AsArray().Select(r => r!.AsArray().Select(v => v!.ToString()).ToArray()).ToList();
            string V(string[] r, string n) => r[f.IndexOf(n)];
            string Mm(string v) => (double.Parse(v, CultureInfo.InvariantCulture) * 1e6).ToString("0", CultureInfo.InvariantCulture);
            string Form(string frame) => string.Join(" ", rows.Where(r => V(r, "Frame") == frame).Select(r => $"{V(r, "PMMCombo")[4..]}:{Mm(V(r, "PMMArea"))}/{Mm(V(r, "VMajRebar"))}/{Mm(V(r, "VMinRebar"))}"));
            Equal("1:1600/333/333 1:1600/333/333 1:1600/333/333 2:1600/333/333 2:1600/333/333 2:1600/333/333 3:1600/1533/1384 3:1600/608/459 3:2421/1533/1384 4:1600/1533/1384 4:1600/588/439 4:2896/1533/1384 5:1600/1355/1302 5:1600/494/442 5:2554/1355/1302 6:1600/1355/1302 6:1600/474/421 6:2665/1355/1302", Form("2"), "column 2");
            Equal("1:1600/333/333 1:1600/333/333 1:1600/333/333 2:1600/333/333 2:1600/333/333 2:1600/333/333 3:1600/1533/1385 3:1600/607/459 3:2390/1533/1385 4:1600/1533/1385 4:1600/589/441 4:2766/1533/1385 5:1600/1355/1302 5:1600/493/441 5:2525/1355/1302 6:1600/1355/1302 6:1600/475/423 6:2569/1355/1302", Form("12"), "column 12");
            Check(rows.Any(r => V(r, "VMajCombo") == "DCON3 (Sp)") && !rows.Any(r => r.Any(v => v.Contains('~'))) && said.Count == 0, "the combinations keep their own names");
            // Rows of the design for all combinations, answered again for one of them, are never taken (the PC's Run of DM, 2027-01-02), and the kept reads are forgotten.
            sap = new ColumnSap(lines) { Stale = true };
            try { Read(); Check(false, "the governing rows were taken for each combination"); } catch (EtabsException ex) { Check(ex.Message.Contains("alone", StringComparison.Ordinal), ex.Message); }
            var source = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Sap2000/SapColumnCombos.cs"));
            Check(source.IndexOf("PackSession.Forget(link);", StringComparison.Ordinal) is var forgot and > 0 && forgot < source.IndexOf("var one = link.ReadTable(", StringComparison.Ordinal), "a table read before in the Run is read anew");
            // Left open after the Run: as it was before.
            sap = new ColumnSap(lines); Read(restore: true);
            Check(sap.Api.Auto && sap.Api.Made.Count == 0 && sap.Api.On.Count == 6 && sap.Api.Designed == 7, $"SAP2000 is left with its own combinations: {sap.Api.Auto} {sap.Api.Made.Count} {sap.Api.On.Count} {sap.Api.Designed}");
            // A column whose largest rows are not the governing ones is not listed, and it is said.
            sap = new ColumnSap([.. lines.Select(l => l[0] == "DCON4" && l[1] == "2" && l[6] == "3" ? [.. l[..8], "0.0027", .. l[9..]] : l)]); got = Read();

            // ETABS's table of the same has its own field names and keeps its own name (F92); the numbers here are the ones above.
            List<string[]> etabs = [[.. lines[0].Select(f => f switch { "Frame" => "UniqueName", "Location" => "Station", "PMMArea" => "As", _ => f })], .. lines.Skip(1)];
            sap = new ColumnSap(etabs); key = new TableName("k", "Concrete Column Design Summary - ACI 318-19", false);
            var each = Read();
            Check(each is not null && each["Concrete Column Design Summary - ACI 318-19"]!["rows"]!.AsArray().Count == rows.Count, "ETABS's columns: " + string.Join(" ", said));
            sap = new ColumnSap([.. lines.Select(l => l[0] == "DCON4" && l[1] == "2" && l[6] == "3" ? [.. l[..8], "0.0027", .. l[9..]] : l)]); key = new TableName("k", "Concrete Design 1 - Column Summary Data - ACI 318-19", false); got = Read();
            Check(got!.First().Value!["rows"]!.AsArray().All(r => r![0]!.ToString() == "12") && said is [var left] && left.Contains("1 concrete column (2)"), string.Join(" ", said));
        });

        // Rows made up on SAP2000 26.3's own field names (its list of tables): no model of ours has had a designed beam, joint or shell in SAP2000.
        yield return ("design shown: SAP2000's beams, columns, joints, aluminum, cold formed frames, shells and deflection checks, by its own field keys (2026-12-30)", () =>
        {
            var tables = new JsonObject();
            foreach (var t in new[]
            {
                Table("Concrete Design 1 - Column Summary Data - ACI 318-19", "Frame|DesignSect|DesignType|DesignOpt|Status|Location|PMMCombo|PMMArea|PMMRatio|VMajCombo|VMajRebar|VMinCombo|VMinRebar|ErrMsg|WarnMsg",
                    "2|C500|Column|Design|No Messages|0|U1|0.0041||U1|0.0004|U1|0.0006|No Messages|No Messages"),
                Table("Concrete Design 2 - Beam Summary Data - ACI 318-19", "Frame|DesignSect|DesignType|Status|Location|FTopCombo|FTopArea|FBotCombo|FBotArea|VCombo|VRebar|TLngCombo|TLngArea|TTrnCombo|TTrnRebar|ErrMsg|WarnMsg",
                    "1|B300|Beam|See ErrMsg|0.25|U1|0.0011|U1|0.0005|U1|0.00071|U1|0.0002|U1|0.0001|Shear stress exceeds maximum allowed|No Messages"),
                Table("Concrete Design 3 - Joint Summary Data - ACI 318-19", "Frame|Status|JSMajCombo|JSMajRatio|JSMinCombo|JSMinRatio|CBMajCombo|CBMajRatio|CBMinCombo|CBMinRatio|ErrMsg|WarnMsg",
                    "2|No Messages|U1|0.8|U1|0.2|U1|1.9|U1|1.4|No Messages|No Messages"),
                Table("Aluminum Design 1 - Summary Data - EN 1999:2007", "Frame|DesignSect|DesignType|Status|Combo|Location|SRLimit|CombinedEq|TotalRatio|NRatio|MyRatio|MzRatio|V2Ratio|V3Ratio|NEd|NRdten|NRdcom|MyRd",
                    "1|AL|Beam|No Messages|U1|3|0.95|6.41|0.61|0.1|0.5|0.01|0.2|0.02|-20|400|310|25"),
                Table("Cold Formed Design 1 - Summary Data - AISI-16", "Frame|DesignSect|DesignType|Status|Combo|Location|SRLimit|CombinedEq|TotalRatio|PRatio|MMajRatio|MMinRatio|VMajRatio|VMinRatio|LhRatioMajor",
                    "1|CF|Beam|No Messages|U1|3|1|H1.2|0.72|0.02|0.7|0|0.1|0|1"),
                Table("Steel Design 1 - Summary Data - AISC 360-16", "Frame|DesignSect|DesignType|Status|Ratio|RatioType|Combo|Location|ErrMsg|WarnMsg", "1|W18|Beam|No Messages|0.48|PMM|U1|3|No Messages|No Messages"),
                Table("Steel Design 10 - Deflection Checks - AISC 360-16", "Frame|DesignSect|DesignType|Status|DeflectionType|Combo|Location|Deflection|Limit|Ratio", "1|W18|Beam|No Messages|Live|D1|3|0.004|0.016|0.25"),
                Table("Concrete Shell Design 1 - Summary Data - Eurocode 2-2004", "Area|ShellType|AreaElem|Joint|OutputCase|As1Top|As2Top|As1Bot|As2Bot|Asw/s|VRdc|VRdmax|VEd/VRdc|VEd/VRdmax|ErrMsg|WarnMsg",
                    "7|Shell-Thin|7|1|U1|0.0008|0.0006|0.0005|0.0004|0|150|900|0.6|0.1|No Messages|No Messages"),
            }) tables[t["name"]!.GetValue<string>()] = t;
            var file = Path.Combine(Path.GetTempPath(), "cpm-design-" + Guid.NewGuid().ToString("N")[..8] + ".json");
            File.WriteAllText(file, tables.ToJsonString());
            try
            {
                var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
                int link = page.IndexOf("const sapLinkRows", StringComparison.Ordinal), form = page.IndexOf("function sapLinkForm", StringComparison.Ordinal);
                Check(link > 0 && form > link, "the viewer's link forces are not where they were");
                var js = Viewer(page) + """
                    const sapR = {what: "f"}, geoGen = 1, forces = new Map(), sapForceWords = {P: 1, T: 1, V2: 1, V3: 1, M2: 1, M3: 1}, envOf = k => ({base: k}), tablesLike = f => Object.values(P.tables).filter(t => f(norm(t.name)));
                    const caseCol = f => f.indexOf("OutputCase"), stepCol = f => f.indexOf("StepType"), stepNumCol = f => f.indexOf("StepNum"), caseKey = (t, r, c) => r[c];
                    """ + page[link..form] + """
                    readRatios();
                    for (const fam of design) for (const s of designShows(fam)) {
                      res.mode = "design"; res.dfam = fam.key; res.dshow = s.id; buildDesignView();
                      console.log(`${fam.key} ${s.id}: ` + dview.labels.map(l => l.text).join(" "));
                    }
                    for (const k of ["aluminum", "coldformed"]) console.log(k + " lists: " + sapDesignOut[k].map(x => x[1]).join("; ") + " | " + sapDesignIn[k].map(x => x[0]).join("; "));
                    // A link's forces stand on the link, not on the frame of the same name: the I end's first (2027-01-02).
                    frames.push({id: 901, type: "f", name: "1", kind: "link", other: "link", a: [0, 0, 0], b: [3, 0, 4]}); sapR.what = "k"; res.case = "DEAD";
                    P.tables["Element Forces - Links"] = {name: "Element Forces - Links", fields: ["Link", "LinkElem", "Station", "OutputCase", "CaseType", "StepType", "P", "V2", "V3", "T", "M2", "M3"], rows: [["1", "1", "J-End", "DEAD", "LinStatic", "", "-2", "0", "0", "0", "0", "7"], ["1", "1", "I-End", "DEAD", "LinStatic", "", "-2", "0", "0", "0", "0", "4"], ["1", "1", "I-End", "LIVE", "LinStatic", "", "9", "0", "0", "0", "0", "9"]]};
                    console.log("link: " + [...sapLinkMaps()[0]].map(([n, r]) => n + " " + r.map(o => o.s + "," + o.P + "," + o.M3).join(" ")).join() + " " + sapDiagOf({other: "link"}) + " " + sapDiagOf({}));
                    console.log("largest: " + design.map(f => f.key + " " + f.list.map(i => i.label + "=" + i.ratio).join(",")).join("; "));
                    console.log("status: " + design.find(f => f.key === "concrete").list.map(i => i.label + "=" + i.status).join(","));
                    """;
                if (SpectrumFormCurveTests.Node(js, file) is not { } said) return; // a PC without node; GitHub's runners have it
                foreach (var want in new[]
                {
                    // the column's own steel beside the beam's, and the joint's column/beam ratio shown without counting as a ratio to fail by
                    "concrete long: 4100 1100 500", "concrete js: 0.8", "concrete cb: 1.9 1.4",
                    // the lists of SAP2000 26.3 (1834 and 1835 of the full test, 2027-01-02)
                    "aluminum lists: P-M Ratio Colors & Values; P-M Colors/Shear Ratio Values; P-M Ratio Colors/no Values | Design Sections; Design Type; Live Load Red Factors; Unbraced Length Ratios; Effective Length Factors; Cm Factors; Cb Factor; k1 Factors; k2 Factors; kt Factor; C1 & C2 Factors; Yield Stress, Fy; Axial Allowables; Bending Allowables; Shear Allowables",
                    "coldformed lists: P-M Ratio Colors & Values; P-M Colors/Shear Ratio Values; P-M Ratio Colors/no Values | Design Sections; Design Type; Live Load Red Factors; Unbraced Length Ratios; Effective Length Factors; Cm Factors; Ctf Factors; Cb Factor; Alpha Factors; Through Fastener; Hole Diameters; Yield Stress, Fy; Axial Capacities; Bending Capacities, Yield; Bending Capacities, LTB; Shear Capacities",
                    "link: 1 0,-2,4 5,-2,7 true false",
                    "aluminum dc: 0.61", "coldformed dc: 0.72", "steel dc: 0.48", "steel def: 0.25", "shell l2: 600 400", "shell vc: 0.6",
                })
                    Check(said.Split('\n').Any(l => l.Trim() == want), "not shown as SAP2000 has it: " + want + "\nshown:\n" + said);
                Check(said.Contains("aluminum 1=0.61", StringComparison.Ordinal) && said.Contains("concrete 2=0.8,", StringComparison.Ordinal), "NRdcom (310 kN) or a column/beam ratio taken as the largest ratio: " + said);
                Check(said.Contains(",1=Shear stress exceeds maximum allowed", StringComparison.Ordinal), "the reason behind See ErrMsg: " + said);
                Check(!said.Contains("aluminum long", StringComparison.Ordinal) && !said.Contains("coldformed long", StringComparison.Ordinal), "reinforcing shown for a design that has none: " + said);
            }
            finally { File.Delete(file); }
        });
    }

    sealed class ColumnSap(List<string[]> lines) : TesterBugTests.Forward(new MemoryEtabs())
    {
        public ColumnSapApi Api { get; } = new();
        public bool Stale { get; init; }
        public override object? Raw(string what, Func<dynamic, object?> work) => work(new ColumnSapApi.Model(Api));
        public override TableData ReadTable(string key, IReadOnlyList<string>? cases, IReadOnlyList<string>? combos) =>
            new(lines[0][1..], [.. lines.Where(l => l[0] == (Stale ? "all" : Api.Shown)).Select(l => l[1..].Select(v => !Stale && Api.Shown != "all" && v.StartsWith("DCON", StringComparison.Ordinal) ? "CPM~" + v : v).ToArray())]);
    }
}

/// <summary>SAP2000 with its column table for the combinations it is told to design for, as the PC saw it: steel of an earlier design is kept unless its results are deleted.</summary>
public sealed class ColumnSapApi
{
    public bool Auto { get; set; } = true;
    public int Designed { get; set; }
    public Dictionary<string, List<string>> Made { get; } = [];
    public HashSet<string> On { get; } = ["DCON1", "DCON2", "DCON3", "DCON4", "DCON5", "DCON6"];
    public string Shown { get; private set; } = "all"; bool _clean;
    static string[] Own => ["DCON1", "DCON2", "DCON3", "DCON4", "DCON5", "DCON6"];
    public sealed class Model(ColumnSapApi sap) { public Design DesignConcrete { get; } = new(sap); public Combo RespCombo { get; } = new(sap); }
    public sealed class Combo(ColumnSapApi sap)
    {
        public int Add(string name, int type) { sap.Made[name] = []; return 0; }
        public int Delete(string name) { sap.On.Remove(name); return sap.Made.Remove(name) ? 0 : 1; }
        public int SetCaseList(string name, ref int kind, string item, double factor) { sap.Made[name].Add(item); return 0; }
        public int GetTypeOAPI(string Name, ref int ComboType) { ComboType = 0; return 0; }
        public int GetCaseList(string Name, ref int NumberItems, ref int[] CNameType, ref string[] CName, ref double[] SF) { NumberItems = 1; CNameType = [0]; CName = ["DEAD"]; SF = [1.4]; return 0; }
    }
    public sealed class Design(ColumnSapApi sap)
    {
        public int GetComboStrength(ref int n, ref string[] names) { names = [.. sap.On]; n = names.Length; return 0; }
        public int GetComboAutoGenerate(ref bool on) { on = sap.Auto; return 0; }
        public int SetComboAutoGenerate(bool on) { sap.Auto = on; return 0; }
        public int SetComboStrength(string name, bool on) { if (!sap.Made.ContainsKey(name) && !(sap.Auto && Own.Contains(name))) { sap.On.Remove(name); return 1; } if (on) sap.On.Add(name); else sap.On.Remove(name); return 0; }
        public int DeleteResults() { sap._clean = true; return 0; }
        public int StartDesign() { sap.Designed++; if (sap._clean) sap.Shown = sap.On.Count == 1 ? sap.On.First()[4..] : "all"; sap._clean = false; return 0; }
    }
}
