using CsiProMax.ProgramFiles;

/// <summary>
/// A level beam reversed in SAFE 20.1's own file, as ETABS 23.2's reverse saves (X01, X02) did it: SAFE 20.1's Frame@14
/// keeps the hinge and auto mesh records at 136 and 142, so the reverse changes those (SAFE every-option test on Ehab's
/// RC-PN, Ahmed 2026-12-17: reverse_frames had "no step").
/// </summary>
static class Safe20ReverseBeamTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("SAFE 20.1 .FDB: a beam reversed is a step written into its own file", () =>
        {
            Check(EdbSave.Safe20Derived("reverse beam B1 at Story1 (joint 102 to 101)"), "reverse beam");
            Check(!EdbSave.Safe20Derived("reversing area F1 at Story1 (its corners the other way round)"), "an area reverse has no save");
            var text = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Core/ProgramFiles/EdbEdits.Reverse.cs"));
            Check(text.Contains("Safe20FHinge = 136, Safe20FAutoMesh = 142", StringComparison.Ordinal), "SAFE 20.1's hinge and auto mesh fields");
        });
    }
}
