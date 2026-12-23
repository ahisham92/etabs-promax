using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Assignments of an object drawn in the same save. The step that draws a frame, an area or a joint gives it the values a new
/// one usually has; a mesh, a column splice, a creep ratio, a wall's modifiers or an insertion point given before the first save
/// was refused by the read-back (every start of the single changes in one save, 00-base and the run copy, 2026-12-23). Such an
/// object is in the file once it is drawn, so the rest is written as a change to an object the file has. The proof is the
/// same: nothing is kept unless the last file, read back, is the Engine's model.
/// </summary>
public static partial class EdbSave
{
    /// <summary>Every difference left is an assignment line of an object the file did not have before this save.</summary>
    static bool OnlyDrawnAssigns(List<string> differ, StructuralModel before)
    {
        var had = before.LineAssigns.Select(a => ("LINEASSIGN", a.Label, a.Story)).Concat(before.AreaAssigns.Select(a => ("AREAASSIGN", a.Label, a.Story)))
            .Concat(before.PointAssigns.Select(a => ("POINTASSIGN", a.Point, a.Story))).ToHashSet();
        return differ.All(d => d.IndexOf(": ", StringComparison.Ordinal) is > 0 and var at && E2kText.Tokenize(d[(at + 2)..]) is [("LINEASSIGN" or "AREAASSIGN" or "POINTASSIGN") and var word, var name, var story, ..]
            && !had.Contains((word, E2kText.Unquote(name), E2kText.Unquote(story))));
    }

    /// <summary>The second half of the save, from the file that has the objects drawn; its steps and notes follow the first half's.
    /// <paramref name="settled"/>: lines only one side has that the first half knew for the program's own (a new material's default curve).</summary>
    static Result SaveDrawnAssigns(byte[] drawn, IReadOnlySet<string> settled, StructuralModel target, string output, byte[]? shapes, List<string> edits, IReadOnlyList<string> unproven, List<string> dropped)
    {
        var half = output + ".drawn";
        try
        {
            File.WriteAllBytes(half, drawn);
            var rest = Save(ProgramFile.Read(half), target, output, shapes, [], source: half, settled: settled);
            return rest with { Edits = [.. edits, .. rest.Edits], Dropped = [.. dropped, .. rest.Dropped ?? []], Unproven = [.. unproven.Union(rest.Unproven ?? [])] };
        }
        finally { File.Delete(half); }
    }
}
