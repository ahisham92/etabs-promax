using System.Text.RegularExpressions;
using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

// A floor drawn with section None (quick_area_around_point "turned, no section"; ETABS 23.2's own W13 of FINALSAVES2,
// Ahmed 2026-12-17): ETABS keeps it as a null area (bay list 4, no section), which its .e2k and the reader write as
// AREA "A1" AREA ... with no OBJMESHTYPE or ADDRESTRAINT. The Engine says FLOOR with the default mesh: the same area.
public static partial class EdbSave
{
    /// <summary>The quoted labels of areas whose every assignment has section None and none is an opening.</summary>
    static HashSet<string> NoSectionAreas(StructuralModel m, HashSet<string> openings) =>
        m.AreaAssigns.GroupBy(x => x.Label)
            .Where(g => g.All(a => string.Equals(a.Section, "None", StringComparison.OrdinalIgnoreCase) && !SlabDefs.IsOpening(a)))
            .Select(g => E2kText.Quote(g.Key)).Where(q => !openings.Contains(q)).ToHashSet(StringComparer.Ordinal);

    /// <summary>A no-section floor's lines as the file reads them: AREA kind AREA, no default mesh word, no Add Restraints.</summary>
    static string NoSectionNormal(string line, HashSet<string> labels)
    {
        if (labels.Count == 0) return line;
        if (line.StartsWith("AREA ", StringComparison.Ordinal) && E2kText.Tokenize(line) is { Count: > 3 } at && at[2] == "FLOOR" && labels.Contains(at[1]))
            return "AREA " + at[1] + " AREA " + string.Join(" ", at.Skip(3));
        if (line.StartsWith("AREAASSIGN ", StringComparison.Ordinal) && E2kText.Tokenize(line) is { Count: > 2 } aa && labels.Contains(aa[1]))
            return Regex.Replace(Regex.Replace(line, " OBJMESHTYPE \"DEFAULT\"(?= |$)", ""), " ADDRESTRAINT \"(Yes|No)\"(?= |$)", "");
        return line;
    }
}
