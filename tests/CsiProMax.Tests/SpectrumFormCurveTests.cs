using System.Diagnostics;

namespace CsiProMax.Tests;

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
            int a0 = html.IndexOf("const RS = {", StringComparison.Ordinal), a1 = html.IndexOf("async function hmEtabsCode(", StringComparison.Ordinal);
            Check(a0 > 0 && a1 > a0, "the forms' codes are where this test reads them");
            // Costa Rica is worked by ETABS from ductility factors of three decimals, so its small values are held to one unit of the third.
            var js = html[a0..a1] + "\nconst sapNoCurve = {set: {}, pts: [], own: true};\n" + """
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
            var file = Path.Combine(Path.GetTempPath(), "cpm-spectra-" + Guid.NewGuid().ToString("N")[..8] + ".js");
            File.WriteAllText(file, js);
            try
            {
                Process? node;
                try { node = Process.Start(new ProcessStartInfo("node", $"\"{file}\" \"{fixture}\"") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false }); }
                catch (System.ComponentModel.Win32Exception) { return; } // no node here; GitHub's runners have it
                if (node == null) return;
                var errors = node.StandardError.ReadToEndAsync();
                var output = node.StandardOutput.ReadToEnd().Trim();
                node.WaitForExit();
                Check(node.ExitCode == 0, "node: " + errors.Result);
                Check(output == "ok", output);
            }
            finally { File.Delete(file); }
        });
    }
}
