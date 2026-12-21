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
