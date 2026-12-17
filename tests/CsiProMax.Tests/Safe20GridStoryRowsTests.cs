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
    }
}
