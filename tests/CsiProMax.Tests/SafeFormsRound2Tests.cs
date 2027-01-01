/// <summary>
/// SAFE 20.1's forms compared on 2026-12-21 against Ehab's pictures (field/reference-forms/safe): the nonlinear Load Case
/// Data rows (Floor Cracking Analysis, Nonlinear Parameters), the Define sub-forms, Beam Design Overwrites, the results
/// Choose Tables and the Properties of Object of Draw Tendons, Draw Slab Rebar and Draw Design Strips.
/// </summary>
static class SafeFormsRound2Tests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static string Html() => File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("safe forms 12-21: nonlinear Load Case Data has SAFE's Floor Cracking Analysis row and form, Iterative Only parameters, and keeps a cracked analysis", () =>
        {
            var html = Html();
            foreach (var w in new[] { "{out: \"_FloorCrack\", l: \"Floor Cracking Analysis\", v: \"No Cracked Analysis\"}, {btn: \"Modify/Show...\", sub: \"safe-floor-cracking\"}",
                "\"safe-floor-cracking\": {title: \"Floor Cracking Analysis Parameters\"", "{g: \"Long Term Cracking Options\", on: \"_FloorCrack=Cracked (Long Term)\"",
                "{num: \"_CrackTol\", nofield: true, l: \"Relative Displacement Convergence Tolerance\", blankOff: \"_FloorCrack!=No Cracked Analysis\"}", "v: \"Default - Iterative Only\"}", "x.sel === \"SolScheme\" ? {...x, o: [\"Iterative Only\"], grey: true}",
                "/^(MatTimeDep|PosOnly)$/.test(y.chk || \"\") ? []", "const crack = program === \"safe\" ? safeCrackRow(st) : null; if (typeof crack === \"string\") return formError(d, crack);" })
                Check(html.Contains(w, StringComparison.Ordinal), "SAFE's nonlinear Load Case Data is not as pictured: " + w);
        });
        yield return ("safe forms 12-21: Define sub-forms (default design combos, section properties, import data, notional size, time dependence) are SAFE's", () =>
        {
            var html = Html();
            foreach (var w in new[] { "if (program === \"safe\") kinds.splice(0, kinds.length, [\"slb\", \"Concrete Slab/Beam Design\", kinds[4][2]], kinds[1]);",
                "if (safeProps) rows.splice(0, rows.length, ...fsPropRows.filter(r => ![\"I23\", \"Cw\", \"SCOffset3\", \"SCOffset2\"].includes(r[0])));",
                "if (program === \"safe\") { q(d, \"#imF\").value = \"AISC14\"; fillMats(); load(\"AISC14\"); return d; }",
                "extras.NotAuto = shape === \"Concrete Rectangular\" && m.D > 0 && m.B > 0 ? String(m.D * m.B / (m.D + m.B))",
                "if (program !== \"sap2000\") t.querySelectorAll(\"#tEf, #tCf, #tSf, #tCn\")" })
                Check(html.Contains(w, StringComparison.Ordinal), "a SAFE Define sub-form is not as pictured: " + w);
        });
        yield return ("safe forms 12-21: Beam Design Overwrites and the results Choose Tables are SAFE's", () =>
        {
            var html = Html();
            foreach (var w in new[] { "if (all.length && all.every(o => o.type === \"f\")) { const beams = all.filter(o => o.kind === \"beam\");", "dialog(\"Beam Design Overwrites\"", " Specified to Center of Steel</label>",
                "<legend>Live Load Reduction</legend>", " Ignore PT When Designing This Beam</label>", "if (y && y[1] === \"m:over:slab\") y[3] = !hmSelected(\"a\").length && !hmSelected(\"f\").length;",
                "q(d, \".dt b\").textContent = \"Choose Tables\";", "<button id=\"ctK\">Select Combos...</button>", "<button id=\"ctO\">Modify/Show Options...</button>", "<legend>Output Type</legend>" })
                Check(html.Contains(w, StringComparison.Ordinal), "a SAFE design or table form is not as pictured: " + w);
        });
        yield return ("safe forms 12-21: Draw Tendons, Draw Slab Rebar and Draw Design Strips draw by clicks with SAFE's Properties of Object rows", () =>
        {
            var html = Html();
            var at = html.IndexOf("function safeDrawMenu() {", StringComparison.Ordinal);
            Check(at > 0, "safeDrawMenu is gone");
            var menu = html[at..html.IndexOf("\n}\n", at, StringComparison.Ordinal)];
            Check(menu.Contains("return drawByClicks(out)", StringComparison.Ordinal) && html.Contains("m.Draw = drawByClicks(etnDrawMenu())", StringComparison.Ordinal) && html.Contains("{\"m:ex:tendons\": \"d:stendon\", \"m:ex:slabrebar\": \"d:srebar\", \"m:ex:strips\": \"d:sstrip\"}", StringComparison.Ordinal), "SAFE's Draw menu does not draw tendons, slab rebar and strips by clicks");
            foreach (var w in new[] { "const edxKinds = [\"link\", \"dim\", \"cut\", \"grid\", \"wopen\", \"refpt\", \"refpl\", \"devel\", \"stack\", \"qarea\", \"stendon\", \"srebar\", \"sstrip\", \"lgauge\", \"qgauge\", \"spanel\", \"suppline\"];",
                "ro(\"Type of Object\", \"Tendon\") + sel(\"Property\", \"sdP\"", "sel(\"Tendon Layer\", \"sdTL\", [\"A\", \"B\"], S.tLayer)", "len(\"Vert. Offset from Datum\", \"sdVO\", S.rOff)",
                "sel(\"Specification Type\", \"sdST\", [\"Total Number Bars\", \"Maximum Spacing\"], S.rSpec)", "len(\"End With Left\", \"sdEWL\", S.sEWL)",
                "hmRun(\"draw_slab_rebar\", args)", "hmRun(\"define_strip\", {name: safeNextName(", "return hmExtras(\"tendons\", {seed: {",
                "if (direct && direct.seed) return k.form(direct.seed, direct.after || again);" })
                Check(html.Contains(w, StringComparison.Ordinal), "SAFE's click drawing is not as pictured: " + w);
        });
        yield return ("safe forms 12-21: staged Results Saved reads End of Final Stage Only and a greyed Design Load Type is empty, as SAFE shows them", () =>
        {
            var html = Html();
            foreach (var w in new[] { ": x.out === \"ResultsType\" ? {...x, shown: {\"End of Final Stage\": \"End of Final Stage Only\"}}",
                ": x.sel === \"UserDesType\" ? {...x, blankOff: \"DesignType=User Defined\"}",
                "if (it.shown && it.shown[x.value]) x.value = it.shown[x.value];", "if (it.blankOff && !rule(it.blankOff)) x.value = \"\";" })
                Check(html.Contains(w, StringComparison.Ordinal), "a SAFE Load Case Data text is not as pictured: " + w);
        });
    }
}
