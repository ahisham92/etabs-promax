using CsiProMax.ProgramFiles;

/// <summary>
/// The real SAFE 20.1 model on Ehab's PC (20140721_KT_Level B1M Zone A4, 2026-12-14) read 7 of 11 sections; these lines
/// make it 11 of 11, read and written back byte for byte, and each reads an empty case as the line before it did.
/// </summary>
static class Safe20RealModelLayoutTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("SAFE 20.1 real model: groups, grid guides, the AutoDesk drawing and the analysis messages", () =>
        {
            var etabs = RecordLayouts.Shipped("ETABS");
            var safe = RecordLayouts.Shipped("SAFE");
            var group = etabs.Of("Group", 5)!;
            Check(group[^20].Kind == RecordLayouts.Kind.Text && group[^21].Name == "Guid" && group.Skip(group.Count - 19).All(f => f.Kind == RecordLayouts.Kind.Byte),
                "a group's GUID, a text, then 19 bytes: the 20 bytes before when the text is empty");
            var s11 = etabs.OfSection(11)!;
            Check(s11.Count == 4 && s11.Skip(2).All(f => f.Kind == RecordLayouts.Kind.Text), "section 11: the log, the footer, the messages and their time (two bytes when empty, as the h before)");
            var grid = safe.Of("GridSystem", 2, 1916)!;
            Check(grid != etabs.Of("GridSystem", 2) && grid.Count(f => f.Kind == RecordLayouts.Kind.Table) == 1 && grid.Count(f => f.Kind == RecordLayouts.Kind.List) == 7, "SAFE 20.1's grid system: a count before each guide list");
            // #804 moved ETABS's mass source count out of the analysis model info; SAFE 20.1's section 1 still reads it there.
            Check(safe.Of("S_AnalysisModelInfo", 4, 1916)!.Count == 17 && safe.OfSection(1, 1916)!.Count(f => f.Kind == RecordLayouts.Kind.ListNoFlag) == 0, "SAFE 20.1's analysis model info keeps its last four bytes");
            var auto = safe.Of("AutoDeskModel", 12, 1916)!;
            Check(auto.Count(f => f.Kind == RecordLayouts.Kind.List) == 5, "the drawing's five lists (five bytes when there is no drawing)");
        });
    }
}
