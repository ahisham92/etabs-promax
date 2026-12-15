using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>A beam reversed and one of its ends moved in one save (reverse_frames, then align_joints on the end it then
/// had: every-command rerun on the run copy 2026-12-15, the file's B667 on 20951-20949 was the Engine's 20953-20951, and
/// "the Engine's line POINT 20953 ... has no step").</summary>
public static partial class EdbSave
{
    /// <summary>Level beams whose one end stays and is now the other end, the other end on another plan point: the end that
    /// moved, in the file's own order, and where it went. The file's model is read with that end moved, so the beam is then
    /// a reverse (ETABS 23.2's saves X01, X02), and the end move (joint-moves M03) is made on the reversed beam.</summary>
    static IEnumerable<(string Label, int End, string Point, List<string> Stories)> ReversedEndMoves(StructuralModel was, StructuralModel now, EdbModel.ObjectNames names, HashSet<string> relabelled, IEnumerable<string> moved)
    {
        var done = moved.ToHashSet(StringComparer.Ordinal);
        foreach (var n in now.Lines.Where(l => l.Kind == LineKind.Beam && l.StoriesBelowI == 0 && l.PointI != l.PointJ && !relabelled.Contains(l.Label) && !done.Contains(l.Label)))
        {
            if (was.Line(n.Label) is not { Kind: LineKind.Beam, StoriesBelowI: 0 } w || w.PointI == n.PointI || w.PointJ == n.PointJ) continue;
            if ((w.PointI == n.PointJ) == (w.PointJ == n.PointI)) continue;
            var stories = names.Frames.Keys.Where(k => k.Label == n.Label).Select(k => k.Story).ToList();
            if (stories.Count == 0 || !stories.All(st => now.LineAssigns.Any(x => x.Label == n.Label && x.Story == st))) continue;
            // The I end stayed (now the J end): J went to the Engine's I; else the J end stayed and I went to the Engine's J.
            yield return w.PointI == n.PointJ ? (n.Label, 1, n.PointI, stories) : (n.Label, 0, n.PointJ, stories);
        }
    }
}
