using CsiProMax.Model;

/// <summary>
/// SAFE 20.1's Concrete Design Preferences for ACI 318-19 and its Design Load Combinations Selection in the Engine
/// (pictures field/reference-forms/safe/Design, Ehab's PC 2026-12-15).
/// </summary>
static class SafeDesignFormsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static void InOrder(string body, string what, params string[] parts)
    {
        var last = -1;
        foreach (var o in parts)
        {
            var i = body.IndexOf(o, last + 1, StringComparison.Ordinal);
            Check(i > last, what + ": " + o + (i < 0 ? " is missing" : " is out of SAFE's order"));
            last = i;
        }
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("safe design: only the slab codes the model's SAFE version has are offered, a later one is stopped before the model changes, and ribs go to slabs alone", () =>
        {
            // SAFE 20.1 has neither CSA A23.3-19 nor the three codes of SAFE 23; SAFE 22.7's file says 23.01, its format (Ahmed 2026-12-24).
            string[] late = ["ACI 318-25", "Eurocode 2-2023", "KDS 14 20 00:2022"];
            StructuralModel Of(string version, bool opened = true) => new() { Target = ProgramOptions.Safe, ProgramVersion = version, OpenedFrom = opened ? new OpenedFromFile { Path = "a.FDB" } : null };
            foreach (var (m, missing) in new[] { (Of("20.1.0"), (string[])[.. late, "CSA A233-19"]), (Of("23.0.0", false), [.. late, "CSA A233-19"]), (Of("23.01"), late), (Of("22.7.0"), late), (Of("23.0.0"), late[1..]), (Of("23.3.0", false), []) })
            {
                var gone = ProgramForms.Codes(m.Target, "slab").Except(ProgramForms.CodesFor(m, "slab")).Order().ToList();
                Check(gone.SequenceEqual(missing.Order()), $"SAFE {m.ProgramVersion} is not offered {string.Join(", ", gone)}");
                ProgramForms.NeedsCode(m, "slab", "ACI 318-19");
                if (missing.Length == 0) continue;
                var said = "";
                try { ProgramForms.NeedsCode(m, "slab", missing[^1]); } catch (ArgumentException ex) { said = ex.Message; }
                Check(said.Contains($"has no {missing[^1]} for slabs", StringComparison.Ordinal), $"SAFE {m.ProgramVersion} takes {missing[^1]}: {said}");
            }
            // A code the model has already is always in its list; the other programs' lists are whole.
            var own = Of("20.1.0");
            ProgramForms.SetCode(own, "slab", "ACI 318-25");
            Check(ProgramForms.CodesFor(own, "slab").Contains("ACI 318-25"), "the model's own code is not in its list");
            var etabs = new StructuralModel { Target = ProgramOptions.Etabs };
            Check(ProgramForms.Codes(etabs.Target, "slab").Except(ProgramForms.CodesFor(etabs, "slab")).SequenceEqual(["Chinese 2010", "Eurocode 2-2023"], StringComparer.Ordinal), "ETABS 23.2's own list lacks these two only"); // ETABS itself
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            // File > New Model offers the same codes, whatever sign the name is written with there.
            static string Word(string c) => new(c.Where(char.IsAsciiLetterOrDigit).ToArray());
            string[] Quoted(string start) { var at = html.IndexOf(start, StringComparison.Ordinal); return html[at..html.IndexOf("];", at, StringComparison.Ordinal)].Split('"').Where((_, i) => i % 2 == 1).ToArray(); }
            var all = html.IndexOf("  conc: [\"ACI 318-25\"", StringComparison.Ordinal);
            var offered = html[all..html.IndexOf(']', all)].Split('"').Where((_, i) => i % 2 == 1).Except(Quoted("const nmSafeLate = [")).Concat(["Italian NTC 2008", "Chinese 2010"]).Select(Word).Order().ToList();
            Check(offered.SequenceEqual(ProgramForms.CodesFor(Of("23.0.0", false), "slab").Select(Word).Order()), "a new SAFE model is offered " + string.Join(", ", offered));
            Check(html.Contains("it(\"Rib Locations...\", \"aRibs\", hmSelected(\"a\").length > 0 && !etaFloors().length)", StringComparison.Ordinal) && html.Contains("}, etaFloors), {width: 390});", StringComparison.Ordinal), "Rib Locations goes to walls");
        });
        yield return ("safe design: Concrete Design Preferences for ACI 318-19 has SAFE 20.1's four tabs, rows and defaults, and its combinations form is SAFE's", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            var at = html.IndexOf("etgSpecs[\"slab|ACI 318-19\"] = {tabs: [", StringComparison.Ordinal);
            Check(at > 0, "no SAFE slab preferences");
            var spec = html[at..html.IndexOf("]]]]};", at, StringComparison.Ordinal)];
            InOrder(spec, "Concrete Design Preferences", "[\"Factors\"", "etgHead(\"Resistance Factors:\")", "[\"Phi Tension Controlled\", \"PhiTen\", \"\", 0.9]", "[\"Phi Compression Controlled\", \"PhiComp\", \"\", 0.65]", "[\"Phi Shear\", \"PhiShear\", \"\", 0.75]",
                "\"Increase Flexural Rebar For Enhanced Concrete Shear Capacity?\"", "\"Ignore Beneficial Pu In Slab Design?\", \"~\", \"\", \"Yes\"",
                "[\"Min. Cover for Slabs\"", "[\"Clear Cover Top\", \"CoverTop\", \"\", 0.75", "[\"Clear Cover Bottom\", \"CoverBot\", \"\", 0.75", "[\"Preferred Bar Size\", \"BarSize\", \"\", \"#6\"", "[\"Inner Slab Rebar Layer\", \"InnerLayer\", \"\", \"Layer B\"",
                "etgHead(\"Post Tensioning\")", "\"PTCGSTop\", \"\", 1,", "\"PTCGSBotExt\", \"\", 1.75,", "\"PTCGSBotInt\", \"\", 1,", "etgHead(\"Minimum Reinforcement\")", "\"SlabType\", \"\", \"Two Way\"",
                "[\"Min. Cover for Beams\"", "\"~\", \"\", 1.5,", "\"Preferred Bar Size (Flexure)\", \"~\", \"\", \"#9\"", "\"Preferred Bar Size (Shear)\", \"~\", \"\", \"#4\"", "[\"CGS of Tendon Bottom\", \"~\", \"\", 2,",
                "[\"P/T Stress Check\"", "[\"User Defined Allowable PT Stresses?\", \"UserStress\", \"\", \"No\", YN]", "\"InitConcRat\", \"\", 0.8]", "\"~\", \"\", 3, null, etgPtOff]", "\"~\", \"\", 0.6, null, etgPtOff]", "\"~\", \"\", 6, null, etgPtOff]",
                "0.45, null, {...etgPtOff", "[\"Fraction of Live Load Considered\", \"LLFraction\", \"\", 0.5");
            Check(html.Contains("const etgSafeSlabCodes = [\"ACI 318-19\", \"ACI 318-14\", \"ACI 318-11\", \"ACI 318-08\", \"AS 3600-2018\", \"AS 3600-09\", \"BS 8110-97\"];", StringComparison.Ordinal), "SAFE's Design Code list does not start as pictured");
            Check(html.Contains("`${safeSlab ? \"Concrete Design\" : d.name} Preferences for", StringComparison.Ordinal), "the SAFE title is not Concrete Design Preferences for <code>");
            Check(html.Contains("if (program === \"safe\" && a === \"pref:slab\") return etgPrefs(\"slab\");", StringComparison.Ordinal), "SAFE's preferences item does not open SAFE's form");
            Check(html.Contains("dialog(\"Design Load Combinations Selection - Concrete Slab/Beam Design\"", StringComparison.Ordinal) && html.Contains("\"Combo Type\": \"Strength\"", StringComparison.Ordinal), "the combinations form is not SAFE's, or does not write SAFE's table");
            Check(html.Contains("[\"Select Design Combinations...\", \"m:safeCombos\"]", StringComparison.Ordinal), "SAFE's Design menu has no Select Design Combinations");
        });
    }
}
