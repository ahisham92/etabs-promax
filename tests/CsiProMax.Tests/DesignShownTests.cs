using System.Text.Json.Nodes;

/// <summary>
/// What the viewer shows of each design, from rows with ETABS 23.2's own field keys (its list of tables, Ahmed's PC). Until
/// 2026-12-24 a beam's minimum steel and moment stood as its reinforcing, a column's shear or joint ratio as its P-M-M ratio,
/// and a pier's reinforcing, slab strips and columns' shear steel were not shown at all.
/// </summary>
static class DesignShownTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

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
            const unit = "m", res = {mode: "design", dvalues: true, dnames: false, dfam: "", dshow: ""}, sectionMat = new Map(), stories = [{name: "Story1", elevation: 3}], slabLevel = () => 0, pointXyz = new Map();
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
    }
}
