using CsiProMax.ProgramFiles;

/// <summary>
/// Grid and story changes SAFE 20.1's own file takes, each a record of its own kind changed in place or the exact undoing
/// of one put in, proven by the save's full read back (SAFE command test and option cases on SAFE 20.1's RC-PN, Ahmed
/// 2026-12-17): a grid line deleted, the grid system renamed or its bubble size, the story's colour.
/// </summary>
static class Safe20GridStoryRowsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("SAFE 20.1 .FDB: grid line deletes, grid system name and bubble, story colour are written into its own file", () =>
        {
            foreach (var step in new[] { "delete grid line CPM-G (X)", "rename grid system G1 to CPM-SYS", "grid system G1: bubble size 1.5", "story Story1: colour #ff8000", "add grid line CPM-G (X)" })
                Check(EdbSave.Safe20Writes(step) || EdbSave.Safe20Derived(step), step);
            // ETABS's own story kinds stay refused on SAFE 20.1's file.
            foreach (var step in new[] { "story Story1: a master story", "story Story1: similar to Story1" })
                Check(!EdbSave.Safe20Writes(step) && !EdbSave.Safe20Derived(step), step);
        });
        yield return ("SAFE 20.1 .FDB: a story's height and the base's elevation are written into its own file", () =>
        {
            // The SAFE command test on Ehab's RC-PN: define_stories (Story1 to 144.1) was refused for "frame 1 of format 14";
            // SAFE's frame (14) and shell (28) records keep the joints, curve and length where ETABS's 17 and 30 do.
            foreach (var step in new[] { "story Story1 height 144.1", "base Base elevation -1" })
                Check(EdbSave.Safe20Derived(step), step);
        });
    }
}
