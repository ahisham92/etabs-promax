using CsiProMax.ProgramFiles;

/// <summary>
/// The objects, stories and grids the Engine writes into SAFE's own file (Ahmed 2026-12-17, "fix SAFE 20"): SAFE 20.1
/// takes new floors drawn between lines, story heights, base elevation, grid deletes and the merge tolerance; SAFE 22.7
/// takes grid lines and stories. New beams, columns and walls stay refused by name until a SAFE save shows their record.
/// </summary>
static class SafeObjectStepsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("fdb save: SAFE 20.1 takes new floors, story heights and grid deletes, and still refuses new beams", () =>
        {
            foreach (var s in new[] { "new area F18 at Story1: floor SLAB", "story Story1 height 3.2", "base Base elevation -1.5",
                "delete grid line A X 0 in G1", "merge tolerance 0.001" })
                Check(EdbSave.Safe20Derived(s), "SAFE 20.1 refuses " + s);
            foreach (var s in new[] { "new beam B9 at Story1: B300x600", "new column C9 at Story1: C500", "story Story1: a master story",
                "story Story1: a splice story, splice height 1.2" })
                Check(!EdbSave.Safe20Derived(s), "SAFE 20.1 takes " + s);
        });
        yield return ("fdb save: SAFE 22.7 takes grid lines and stories, and still refuses new objects", () =>
        {
            foreach (var s in new[] { "add grid line Z X 9 in G1", "delete grid line A X 0 in G1", "grid system G1: bubble size 1.5",
                "story Story1 height 3.2", "base Base elevation -1.5", "rename story Story1 to L1", "merge tolerance 0.001" })
                Check(EdbSave.SafeWrites(s), "SAFE 22.7 refuses " + s);
            foreach (var s in new[] { "new beam B9 at Story1: B300x600", "new area F18 at Story1: floor SLAB", "delete frame B1", "new frame B9", "story Story1: a splice story, splice height 1.2" })
                Check(!EdbSave.SafeWrites(s), "SAFE 22.7 takes " + s);
        });
    }
}
