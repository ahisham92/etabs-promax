using System.Diagnostics;

/// <summary>Number boxes that take a formula and units, and the Tables panel's find, links, pages and formats (Ahmed 2026-12-31).</summary>
static class NumberBoxTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));

        yield return ("number box: formulas and units give the number in the unit the form shows, and nothing is guessed", () =>
        {
            int a = page.IndexOf("const boxUnits = (", StringComparison.Ordinal), b = page.IndexOf("// The unit beside the box", StringComparison.Ordinal);
            Check(a > 0 && b > a, "the formula reader is gone");
            var file = Path.Combine(Path.GetTempPath(), "cpm-box-" + Guid.NewGuid().ToString("N")[..8] + ".js");
            File.WriteAllText(file, "let csiCalcRad = false;\n" + page[a..b] + """

                const near = (t, v) => { const r = boxFormula(t); if (!r || Math.abs(r.v - v) > Math.abs(v) * 1e-9) throw new Error(t + " gives " + JSON.stringify(r)); };
                const T = {"3*2.4": 7.2, "=1+2": 3, "12 ft 6 in": 3.81, "12' 6\"": 3.81, "250 mm": 0.25, "3*250 mm": 0.75, "5 kN/m^2": 5000, "5 kN/m2": 5000, "5 kN/m\u00b2": 5000, "(1+2)*3^2": 27, "-2^2": -4, "2e3/4": 500, "sqrt(9)": 3, "sin(30)": 0.5, "6 m - 300 mm": 5.7, "1 ksi": 6894757.2931683, "1 pcf": 157.08746384634, "100 kgf": 980.665};
                for (const t in T) near(t, T[t]);
                for (const t of ["250 mm + 3", "2 3", "C1", "1-", "4*Tower", "constructor", "1 m + 1 kN", "alert(1)", "1.2.3", "", "1/0"]) if (boxFormula(t)) throw new Error(t + " was read as a number");
                for (const u of ["m", "(mm)", "kN-m/m", "kN/m\u00b2", "1/m"]) if (!boxUnit(u)) throw new Error(u + " is not known as a unit");
                for (const u of ["Name", "per", "Dead", "%", "of 12", "sec"]) if (boxUnit(u)) throw new Error(u + " was taken for a unit");
                """);
            try
            {
                Process? node;
                try { node = Process.Start(new ProcessStartInfo("node", $"\"{file}\"") { RedirectStandardError = true, UseShellExecute = false }); }
                catch (System.ComponentModel.Win32Exception) { return; } // no node here
                var error = node!.StandardError.ReadToEnd(); node.WaitForExit();
                Check(node.ExitCode == 0, error);
            }
            finally { File.Delete(file); }
        });
        yield return ("what the program gives in no table is shown with its title and no number: slab bars on finite elements, crack widths, a tendon's calculated loads (Ahmed 2027-01-01)", () =>
        {
            int a = page.IndexOf("function tendonCalculated(", StringComparison.Ordinal), b = page.IndexOf("async function openTendonLoads(", StringComparison.Ordinal); Check(a > 0 && b > a, "the tendons' calculated loads are gone");
            int c = page.IndexOf("function etgNoneView()", StringComparison.Ordinal), e = page.IndexOf("\n}", c, StringComparison.Ordinal); Check(c > 0, "the view without values is gone");
            var file = Path.Combine(Path.GetTempPath(), "cpm-none-" + Guid.NewGuid().ToString("N")[..8] + ".js");
            File.WriteAllText(file, """
                const norm = s => String(s).toLowerCase().replace(/[^a-z0-9]/g, ''), col = (f, ...n) => { for (const x of n) if (f.includes(x)) return f.indexOf(x); return -1; }, caseCol = f => f.indexOf("OutputCase"), isNum = v => v !== '' && !isNaN(v), infoNum = v => String(v), disp = new Map(), forces = new Map(), laterFor = () => [], tendons = [{name: "T1"}];
                let tables = [], dview, res = {none: {title: "Crack Width", unit: "mm", why: "none", range: [0, 0]}}; const tablesLike = f => tables.filter(t => f(norm(t.name)));
                """ + "\n" + page[a..b] + page[c..(e + 2)] + """

                if (!/run the analysis first/.test(tendonCalculated("PT"))) throw new Error("before a run");
                disp.set("PT", 1); if (!/give no calculated loads/.test(tendonCalculated("PT"))) throw new Error("after a run");
                tables = [{name: "Tendon Forces", fields: ["Tendon", "Station", "OutputCase", "P"], rows: [["T1", "0", "PT", "1000"], ["T1", "6", "PT", "900"], ["T1", "0", "DEAD", "5"]]}];
                const got = tendonCalculated("PT"); if (JSON.stringify([...got.at]) !== '[["T1",[[0,"1000"],[6,"900"]]]]') throw new Error(JSON.stringify([...got.at]));
                etgNoneView(); if (dview.title !== "Crack Width [mm]" || dview.labels.length || dview.byObj.size || dview.hi !== dview.lo) throw new Error("numbers where there are none");
                """);
            try
            {
                Process? node;
                try { node = Process.Start(new ProcessStartInfo("node", $"\"{file}\"") { RedirectStandardError = true, UseShellExecute = false }); }
                catch (System.ComponentModel.Win32Exception) { return; } // no node here
                var said = node!.StandardError.ReadToEnd(); node.WaitForExit(); Check(node.ExitCode == 0, said);
            }
            finally { File.Delete(file); }
        });
        yield return ("SAP2000's layered shells: one layer and one point is shown, never the mean of all layers (2027-01-01)", () =>
        {
            string Line(string start) { int i = page.IndexOf(start, StringComparison.Ordinal); Check(i > 0, start + " is gone"); return page[i..page.IndexOf('\n', i)]; }
            int a = page.IndexOf("function sapLayerTable(", StringComparison.Ordinal), b = page.IndexOf("function sapLayer(type", StringComparison.Ordinal); Check(a > 0 && b > a, "the layers' table is gone");
            var file = Path.Combine(Path.GetTempPath(), "cpm-layer-" + Guid.NewGuid().ToString("N")[..8] + ".js");
            File.WriteAllText(file, "const norm = s => String(s).toLowerCase().replace(/[^a-z0-9]/g, ''), col = (f, n) => f.indexOf(n), stepCol = f => f.indexOf('StepType'), isNum = v => v !== '' && !isNaN(v), geoGen = 1, areas = [{name: '1', section: 'L3'}, {name: '2', section: 'L2'}], runName = (k, n) => n;\n" + Line("const sapVal = ") + "\n" + Line("const isShellTable = ") + "\n" + page[a..b] + """

                const t = {name: "Element Stresses - Area Shell Layers", fields: ["Area", "LayerName", "IntPtNum", "IntPtLoc", "Joint", "OutputCase", "S11", "S22", "S12", "SMax", "SVM"], rows: [["1", "A", "1", "-0.5", "5", "DEAD", "-10", "0", "0", "0", "10"], ["1", "A", "2", "0.5", "5", "DEAD", "10", "0", "0", "10", "10"], ["1", "B", "1", "0", "5", "DEAD", "9", "0", "0", "9", "9"], ["2", "A", "1", "-0.5", "6", "DEAD", "4", "0", "0", "4", "4"]]};
                if (isShellTable(norm(t.name)) || !isShellTable(norm("Element Stresses - Area Shells"))) throw new Error("the layers are read as plain shells");
                const own = sapLayerTable(t, {section: "L3", layer: "A", at: "0.5"}); if (JSON.stringify(own.rows) !== '[["1","5","DEAD","10","0","0","10","10"]]' || own.name !== "Element Stresses - Area Shells, Layer L3, A, 0.5" || !isShellTable(norm(own.name))) throw new Error(JSON.stringify(own));
                const top = sapLayerTable(t, {section: "", layer: "A", at: "1"}); if (JSON.stringify(top.rows) !== '[["1","5","DEAD","20","0","0","20","20"],["2","6","DEAD","4","0","0","4","4"]]' || !top.name.endsWith(", Layer A, 1.")) throw new Error(JSON.stringify(top));
                if (JSON.stringify([...sapLayers(t, "L3")]) !== '[["A",[1,0.5,0,-0.5,-1]],["B",[1,0,-1]]]') throw new Error("layers");
                if (sapPlaces(sapLayers(t, "L3").get("A")).map(p => p[1]).join("|") !== "1.0000   Top|0.5000   IP2|0.0000   Mid|-0.5000   IP1|-1.0000   Bot") throw new Error("places");
                """);
            try
            {
                Process? node;
                try { node = Process.Start(new ProcessStartInfo("node", $"\"{file}\"") { RedirectStandardError = true, UseShellExecute = false }); }
                catch (System.ComponentModel.Win32Exception) { return; } // no node here
                var error = node!.StandardError.ReadToEnd(); node.WaitForExit();
                Check(node.ExitCode == 0, error);
            }
            finally { File.Delete(file); }
        });
        yield return ("number box: the CSI Calculator has ETABS 23.2's functions, and each works out its own example (pictures P4, 2027-01-01)", () =>
        {
            int a = page.IndexOf("let csiCalcRad = false; const csiCalcMem", StringComparison.Ordinal), b = page.IndexOf("function csiCalculator(box)", StringComparison.Ordinal);
            Check(a > 0 && b > a, "the calculator is gone");
            var file = Path.Combine(Path.GetTempPath(), "cpm-calc-" + Guid.NewGuid().ToString("N")[..8] + ".js");
            File.WriteAllText(file, page[a..b] + """

                const names = csiCalcTypes["Basic Math"].map(x => x[0].replace(/[( )]/g, "")).join(" ");
                if (names !== "ABS EVEN EXP FACT LOG10 LN M1 M2 MOD ODD PI RNDDN RNDUP SQR TRUNC") throw new Error(names);
                for (const g in csiCalcTypes) for (const [, , t] of csiCalcTypes[g]) { const x = typeof t === "function" ? t() : t, m = /^(?:In degrees, )?(.*) = ([-\d.eE+]+)/.exec(x); if (!m && !/^M[12]\(\)$/.test(x)) throw new Error("no example: " + x); if (m && !(Math.abs(csiCalcValue(m[1]) - m[2]) <= 1e-4 + 6e-3 * Math.abs(m[2]))) throw new Error(x + ", not " + csiCalcValue(m[1])); }
                // The other types' lists, in ETABS's order (104-*, 2027-01-01).
                const listed = g => csiCalcTypes[g].map(x => x[0].replace(/[( )]/g, "")).join(" ");
                if (listed("Trigonometry") !== "SIN COS TAN SEC CSC COT ASIN ACOS ATAN ASEC ACSC ACOT" || listed("Hyperbolic Trigonometry") !== "HSIN HCOS HTAN HSEC HCSC HCOT AHSIN AHCOS AHTAN AHSEC AHCSC AHCOT") throw new Error("trigonometry");
                if (!listed("Length Conversions").startsWith("IN2FT IN2MM IN2CM IN2M FT2IN") || csiCalcTypes["Length Conversions"].length !== 20 || !listed("Force Conversions").startsWith("LB2K LB2N LB2KN LB2KGF LB2MT K2LB") || csiCalcTypes["Force Conversions"].length !== 30) throw new Error("conversions");
                const shown = ["Trigonometry", "Length Conversions", "Force Conversions", "Hyperbolic Trigonometry"].map(g => csiCalcTypes[g][0][2]()).join("; "); if (shown !== "In degrees, SIN(90) = 1; IN2FT(12) = 1; LB2K(1000) = 1; HSIN(0.5) = 0.521") throw new Error(shown);
                if (csiCalcValue("2e2+IN2MM(1)*1.5E1") !== 581 || !Number.isNaN(csiCalcValue("2IN2MM(1)"))) throw new Error("powers of ten");
                csiCalcMem[0] = "7"; if (csiCalcValue("M1()*2^3") !== 56) throw new Error("memory");
                for (const t of ["alert(1)", "constructor", "3.4e", "", "1/0"]) if (!Number.isNaN(csiCalcValue(t))) throw new Error(t + " was read as a number");
                const f = csiCalcText(4321.5, "Scientific", "2") + " " + csiCalcText(4321.5, "Number", "1", true) + " " + csiCalcText(0.0689, "Percentage", "2"); if (f !== "4.32E+03 4,321.5 6.89%") throw new Error(f);
                """);
            try
            {
                Process? node;
                try { node = Process.Start(new ProcessStartInfo("node", $"\"{file}\"") { RedirectStandardError = true, UseShellExecute = false }); }
                catch (System.ComponentModel.Win32Exception) { return; } // no node here
                var error = node!.StandardError.ReadToEnd(); node.WaitForExit();
                Check(node.ExitCode == 0, error);
            }
            finally { File.Delete(file); }
        });
        yield return ("number box: a name's box is left alone, and a unit the form does not show is refused", () =>
        {
            Check(page.Contains("!boxNotNumber.test(boxLabel(b)", StringComparison.Ordinal), "a box for a name may be read as a formula");
            Check(page.Contains("The form does not say this box's unit", StringComparison.Ordinal), "a unit may be guessed");
        });
        yield return ("tables panel: find, links between tables, pages and column formats, with the exported values as they were read", () =>
        {
            foreach (var part in new[] { "id=\"tgo\"", "function tLinks(", "const TPAGE = ", "\"Decimal Places\"", "\"Hide Column\"", "id=\"tback\"" }) Check(page.Contains(part, StringComparison.Ordinal), part + " is gone");
            Check(page.Contains("function shownRows() { const t = tables[tCur]; return [t.fields].concat(tRows.map(i => t.rows[i])); }", StringComparison.Ordinal), "a copy or export takes the rounded values");
        });
    }
}
