using System.Diagnostics;
using CsiProMax.ProgramFiles;

/// <summary>
/// The curves of the viewer's Response Spectrum forms against the points of ETABS's own functions (tests/fixtures/etabs-spectrum-points.txt,
/// saved on Ahmed's PC 2026-12-23). A function made in the Engine's form of a code is kept with these points, so a wrong curve goes into the
/// model: 22 of the 45 codes had one until that day, IS 1893:2016 soil III past 4 s among them.
/// </summary>
static class SpectrumFormCurveTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("spectrum forms: every code's curve is the one ETABS's own functions have", () =>
        {
            var root = SourceText.Root();
            var html = File.ReadAllText(Path.Combine(root, "src/CsiProMax.Viewer/viewer.html"));
            var fixture = Path.Combine(root, "tests/fixtures/etabs-spectrum-points.txt");
            Check(File.ReadLines(fixture).Count(l => !l.StartsWith('#')) > 200, "the points of ETABS's functions are there");
            // Costa Rica is worked by ETABS from ductility factors of three decimals, so its small values are held to one unit of the third.
            var js = Forms(html) + """
                const lines = require("fs").readFileSync(process.argv[2], "utf8").split(/\r?\n/).filter(l => l && l[0] !== "#");
                const bad = [];
                for (const l of lines) {
                  const [table, name, vals, pts] = l.split("|"), code = Object.keys(ET_RS).find(k => ET_RS[k].table.toLowerCase() === table.toLowerCase());
                  if (!code) { bad.push(name + ": no form of " + table); continue; }
                  let r = Object.fromEntries(vals.split(";").map(x => x.split("=")));
                  if (ET_RS[code].load) r = ET_RS[code].load(r);
                  const v = {}; for (const i of etRsItems(code)) if (i.k) v[i.k] = String(i.def ?? "");
                  Object.assign(v, r);
                  const ours = new Map(); for (const [t, y] of etRsCalc(code, v).pts) { const k = t.toFixed(4); ours.set(k, [...(ours.get(k) || []), y]); }
                  let held = 0;
                  for (const p of pts.split(" ")) {
                    const [t, y] = p.split(",").map(Number), mine = ours.get(t.toFixed(4)); if (!mine) continue;
                    held++;
                    const least = /Costa Rica/.test(table) ? 0.0006 * 0.44 * 1.25 : 2e-6;
                    if (!mine.some(m => Math.abs(m - y) <= 1.5e-3 * y + least)) { bad.push(name + " " + table + " at " + t + " s: " + mine.join(" or ") + ", ETABS " + y); break; }
                  }
                  if (held < 2) bad.push(name + " " + table + ": only " + held + " periods to compare");
                }
                console.log(bad.length ? bad.length + " of " + lines.length + ": " + bad.slice(0, 8).join("; ") : "ok");
                """;
            if (Node(js, fixture) is { } output) Check(output == "ok", output);
        });

        yield return ("spectrum forms: what each list's choice gives goes into ETABS's file as its code's function, but for the ones named here", () =>
        {
            // Every form as it opens, then with each other choice of each of its lists, as the form's OK gives its values.
            var js = Forms(File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"))) + """
                for (const code of Object.keys(ET_RS)) {
                  const S = ET_RS[code], items = etRsItems(code);
                  const say = (what, change) => {
                    const v = {}; for (const i of items) if (i.k) v[i.k] = String(i.nf && i.choices ? [i.choices[0]].flat()[0] : i.def ?? ""); Object.assign(v, change);
                    let last = {}; try { last = etRsCalc(code, v).set || {}; } catch (e) { }
                    const out = []; for (const i of items) if (i.k && !i.nf) { const off = i.en ? !i.en(v) : !!i.out; out.push(i.k + "=" + (off && i.k in last ? (typeof last[i.k] === "number" ? +last[i.k].toPrecision(10) : last[i.k]) : v[i.k])); }
                    console.log(S.table + "|" + what + "|" + out.join("~"));
                  };
                  say("as it opens", {});
                  for (const i of items) if (i.k && i.choices && !i.hidden) for (const c of i.choices) { const x = String([c].flat()[0]); if (x !== String(i.def)) say(i.k + " " + x, {[i.k]: x}); }
                }
                """;
            if (Node(js) is not { } output) return;
            var points = new List<string>();
            var forms = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            Check(forms.Length > 300, forms.Length + " forms");
            foreach (var one in forms.Select(l => l.Split('|', 3)))
            {
                var shape = EtabsFunctionRecords.Of(one[0]) ?? throw new Exception("no place in the file for " + one[0]);
                var row = one[2].Split('~').Select(x => x.Split('=', 2)).ToDictionary(x => x[0], x => x[1]);
                // A value the table has no column for makes the form's OK refuse the function: IS 1893:2016's Z did until 2026-12-23.
                Check(row.Keys.All(k => CsiProMax.Model.EtabsFunctions.Tables[shape.Table].Contains(k)), one[0] + " has no " + string.Join(", ", row.Keys.Where(k => !CsiProMax.Model.EtabsFunctions.Tables[shape.Table].Contains(k))));
                if (EtabsFunctionRecords.Completed(shape, row) is null) points.Add(one[0]["Functions - Response Spectrum - ".Length..] + ": " + one[1]);
            }
            // No save shows how ETABS keeps these, so such a function stays the User Defined points of its curve (docs/NOT-PROVEN.md). TSC-2018's form has R, D and I,
            // which its table takes as nought. A site class F needs coefficients of its own, which the form has empty here. Peru's irregular structure, NBCC 2015, SNiP's vertical and TSC-2018: ETABS's own curve of them is another (EF1).
            string[] kept =
            [
                "ASCE7-10: SsAndS1From Lat/Long", "ASCE7-10: SsAndS1From Zip Code", "ASCE7-10: SiteClass F", "ASCE7-16: SiteClass F", "ASCE7-22: Direction Vertical",
                .. new[] { "Bulgaria", "Denmark", "Finland", "Greece", "Ireland", "Italy", "Romania", "Singapore", "Slovenia", "Sweden", "United Kingdom" }.Select(c => "Eurocode8-2004: Country " + c),
                "Italian NTC2008: Source By Lat/Long", "Italian NTC2008: Source By Island", "Italian NTC2018: Source By Lat/Long", "Italian NTC2018: Source By Island",
                .. new[] { "H/Building", "V/Building", "H/Bridge", "V/Bridge" }.Select(x => "Italian 3274: LevDirStr SLD/" + x),
                "KDS 41 17 00-2019: Zone User", "KDS 41 17 00-2024: Zone User", "Mexico CFE-2008: I 0.9", "Mexico CFE-2008: I 0.7",
                "NBCC2005: SiteClass F", "NBCC2010: SiteClass F", "NBCC2015: as it opens", .. new[] { "A", "B", "D", "E", "F" }.Select(x => "NBCC2015: SiteClass " + x), "Peru Norma E030: Config Irregular", "SNIP KR 20-02:2018: Direction Vertical", "Peru NTE E030 2014: OccCat A1", "Peru NTE E030 2014: OccCat A2",
                "SNIP KR 20-02:2018: SoilType IB", "TSC-2018: as it opens", .. new[] { "ZA", "ZC", "ZD", "ZE", "ZF" }.Select(x => "TSC-2018: SiteClass " + x), "TSC-2018: Direction Vertical",
                "Venezuela COVENIN 1756-2 2001: CorrFactor 0.65", "Venezuela COVENIN 1756-2 2001: CorrFactor 0.85",
            ];
            Check(!points.Except(kept).Any(), "kept as points: " + string.Join("; ", points.Except(kept)));
            Check(!kept.Except(points).Any(), "now in the code's form, take it off the list: " + string.Join("; ", kept.Except(points)));
        });
    }

    /// <summary>The viewer's code of the forms, to run with node.</summary>
    static string Forms(string html)
    {
        int a0 = html.IndexOf("const RS = {", StringComparison.Ordinal), a1 = html.IndexOf("async function hmEtabsCode(", StringComparison.Ordinal);
        Check(a0 > 0 && a1 > a0, "the forms' codes are where this test reads them");
        return html[a0..a1] + "\nconst sapNoCurve = {set: {}, pts: [], own: true};\n";
    }

    /// <summary>What a script prints, or null on a PC without node; GitHub's runners have it.</summary>
    internal static string? Node(string js, params string[] more)
    {
        var file = Path.Combine(Path.GetTempPath(), "cpm-spectra-" + Guid.NewGuid().ToString("N")[..8] + ".js");
        File.WriteAllText(file, js);
        try
        {
            Process? node;
            var start = new ProcessStartInfo("node") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, StandardOutputEncoding = System.Text.Encoding.UTF8 };
            foreach (var x in more.Prepend(file)) start.ArgumentList.Add(x);
            try { node = Process.Start(start); }
            catch (System.ComponentModel.Win32Exception) { return null; }
            if (node == null) return null;
            var errors = node.StandardError.ReadToEndAsync();
            var output = node.StandardOutput.ReadToEnd().Trim();
            node.WaitForExit();
            Check(node.ExitCode == 0, "node: " + errors.Result);
            return output;
        }
        finally { File.Delete(file); }
    }
}
