/// <summary>
/// SAFE 20.1's Define menu and its forms in the Engine (pictures field/reference-forms/safe/Define, Ehab's PC 2026-12-15):
/// ETABS's Define menu less what SAFE has not, ETABS's forms with SAFE's lists, and SAFE's own frame, tendon, spring,
/// mass source, slab and load case differences.
/// </summary>
static class SafeDefineMenuTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("safe define: SAFE models get SAFE's Define menu (no braces, hinges or piers) and ETABS's list forms with SAFE's titles", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            Check(html.Contains("if (program === \"safe\") return safeDefineMenu();", StringComparison.Ordinal), "SAFE models do not get SAFE's Define menu");
            var at = html.IndexOf("function safeDefineMenu() {", StringComparison.Ordinal);
            Check(at > 0, "safeDefineMenu is gone");
            var menu = html[at..html.IndexOf("\n}\n", at, StringComparison.Ordinal)];
            Check(!System.Text.RegularExpressions.Regex.IsMatch(menu, "Brace|Hinge|Pier"), "SAFE's Define menu shows a brace, hinge or pier item (the Modeler check keeps them off)");
            foreach (var w in new[] { "[\"Material Properties...\", \"m:materials\"]", "[\"Tendon Sections...\", \"m:ex:tendonsections\"]", "[\"Area Springs...\", \"m:spr:area\"]",
                "[\"Shell Uniform Load Sets...\", \"m:dt:Shell Uniform Load Sets\"]", "[\"Table Named Sets...\", \"m:etdTableSets\"]" })
                Check(menu.Contains(w, StringComparison.Ordinal), "SAFE's Define menu lacks " + w);
            foreach (var w in new[] { "if (program === \"safe\") return hmEtabsPatterns();", "if (program === \"safe\") return hmEtabsCases();", "if (program === \"safe\") return hmEtabsCombos();",
                "if (program === \"safe\") return hmEtabsSprings(kind);", "if (program === \"safe\") return hmEtabsRebarSizes(dd.rebar_sizes || []);", "\n  dfInto(d, \"#lfR\");\n  const list = q(d, \"#hmList\");",
                "if (program === \"safe\") return hmSapMass(a, again);", "if (program === \"etabs\" || program === \"safe\") {", "if (program === \"safe\") rows.filter(r => r.fixed).forEach(r => r.name = r.was = \"ALL\");" })
                Check(html.Contains(w, StringComparison.Ordinal), "a SAFE Define list form is not ETABS's: " + w);
        });
        yield return ("safe define: frame sections have SAFE's shape list, Section Type, drop panel and beam design forms; tendon, slab, spring, mass source and load case forms as pictured", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var w in new[] { "const safeShapes = [\"Steel I/Wide Flange\", \"Steel Channel\", \"Steel Castellated\", \"Steel Cellular\", \"Concrete Rectangular\", \"Concrete Trapezoid\", \"Concrete Circle\", \"Concrete Tee\", \"Concrete L\", \"General\", \"Auto Select\"];",
                "if (program === \"safe\") return safeFrameShapeType(after, imp);", "if (program === \"safe\") acts.splice(acts.findIndex(x => x && x[0] === \"Convert to SD Section\"), 3);",
                "<legend>Section Type</legend>", "dialog(\"Drop Panel and Column Capital Dimensions\"", "dialog(\"Beam Design Property and Rebar Data\"",
                "if (what === \"tendonsections\" && program === \"safe\") return safeTendonProps(xd, again);", "dialog(\"Tendon Property Data\"",
                "id=\"aOrB\"", "safeArea ? \"Subgrade Modulus\" : \"Local 3 Direction\"", "q(d, \"#mLump\").closest(\"label\").style.display = \"none\";",
                "const safeCaseTypes = [\"Linear Static\", \"Nonlinear Static\", \"Nonlinear Staged Construction\", \"Modal\", \"Hyperstatic\"];", "if (program === \"safe\") spec = safeCaseSpec(spec);",
                "if (program === \"safe\") { q(d, \"#lpA\").parentElement.style.display = \"none\"; q(d, \"#pLat\").style.display = \"none\"; }",
                "if (program === \"safe\") { q(d, \"#mNl\").parentElement.style.display = \"none\"; d.classList.add(\"sfNum\"); }" })
                Check(html.Contains(w, StringComparison.Ordinal), "a SAFE Define form is not as pictured: " + w);
        });
    }
}
