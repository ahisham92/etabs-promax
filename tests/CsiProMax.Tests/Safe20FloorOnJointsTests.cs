using CsiProMax.ProgramFiles;

/// <summary>
/// A floor drawn on corners that are joints of SAFE 20.1's file already (add_areas_between_lines, a template's flat slab)
/// is written as one on new corners is, and the save's read back proves it (every-option rerun on SAFE 20.1's RC-PN,
/// Ahmed 2026-12-17: "new area F18 at Story1: floor SLAB is not written into SAFE 20.1's own file by the Engine yet").
/// </summary>
static class Safe20FloorOnJointsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("SAFE 20.1 .FDB: a floor on joints the file has is a step written into its own file", () =>
        {
            Check(EdbSave.Safe20Derived("new area F18 at Story1: floor SLAB"), "a floor on existing joints");
            Check(EdbSave.Safe20Writes("new area F18 at Story1: floor SLAB (with its new corner joints)"), "a floor on new joints, as before");
            Check(!EdbSave.Safe20Derived("new area F18 at Story1 (a wall opening in no wall)") && !EdbSave.Safe20Writes("new area F18 at Story1 (a wall opening in no wall)"), "a refusal's own words");
            Check(!EdbSave.Safe20Derived("new area W3 at Story1: cladding"), "cladding, not SAFE's");
        });
    }
}
