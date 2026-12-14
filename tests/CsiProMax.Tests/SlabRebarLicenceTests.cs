using CsiProMax.Assistant;

/// <summary>
/// ETABS Ultimate C 20.0.0 refuses slab rebar objects through its tables just as ETABS Plus 23.2 did (Ehab's PC,
/// 2026-12-14), so the field test names the licence only for a Plus licence, and the tool's note says both.
/// </summary>
static class SlabRebarLicenceTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("field test: refused slab rebar objects are put down to the licence only on a Plus licence", () =>
        {
            Check(ScratchProgram.SlabRebarLicenceReason("ETABS", "Ultimate C", 2) is null, "an Ultimate licence is not the reason"); // ETABS itself
            Check(ScratchProgram.SlabRebarLicenceReason("ETABS", "", 2) is null, "an unknown level is not the reason"); // ETABS itself
            var plus = ScratchProgram.SlabRebarLicenceReason("ETABS", "Plus", 2); // ETABS itself
            Check(plus is not null && SkipAudit.Of(plus) == SkipAudit.Why.Licence && plus.Contains("not proven"), "a Plus licence is named, and said not proven: " + plus);
            Check(CsiProMax.Assistant.Tools.SlabTables.RebarRefused.Contains("Ultimate C 20.0.0") && !CsiProMax.Assistant.Tools.SlabTables.RebarRefused.Contains("ETABS Ultimate and SAFE take them"),
                "the note no longer says ETABS Ultimate takes them");
        });
    }
}
