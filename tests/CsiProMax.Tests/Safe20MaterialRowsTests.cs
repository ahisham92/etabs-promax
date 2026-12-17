using CsiProMax.ProgramFiles;

/// <summary>
/// A material's modal damping and notes are steps written into SAFE 20.1's own file: its MaterialProperty@3 holds the same
/// Damping record (MaterialDamping@1) and Notes text as ETABS's (SAFE command test on Ehab's RC-PN, Ahmed 2026-12-17:
/// "material CPM-S355: modal damping 0.02 is not written into SAFE 20.1's own file by the Engine yet").
/// </summary>
static class Safe20MaterialRowsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("SAFE 20.1 .FDB: a material's modal damping and notes are written into its own file", () =>
        {
            Check(EdbSave.Safe20Derived("material CPM-S355: modal damping 0.02"), "modal damping");
            Check(EdbSave.Safe20Derived("material CPM-S355: notes \"CPM field test steel\""), "notes");
            Check(!EdbSave.Safe20Derived("frame section CPM-S355: notes \"x\""), "a frame section's notes are another step");
        });
    }
}
