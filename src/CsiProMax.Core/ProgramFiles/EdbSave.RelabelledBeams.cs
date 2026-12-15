using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>Beams the Engine relabelled (relabel_objects, Edit > Auto Relabel All) told from beams whose end it moved.</summary>
public static partial class EdbSave
{
    /// <summary>The Engine's labels of level beams that are relabelled, not moved: the file's beam under that label stands
    /// whole (its ends and stories) on another of the Engine's beams, and the Engine's beam under it stands whole on another
    /// of the file's. An end moved keeps neither: the file's beam is no longer there, nor was the Engine's.</summary>
    static HashSet<string> RelabelledBeams(StructuralModel was, StructuralModel now)
    {
        var (wasKeys, nowKeys) = (was.Lines.ToLookup(l => LineKey(was, l), l => l.Label, StringComparer.Ordinal), now.Lines.ToLookup(l => LineKey(now, l), l => l.Label, StringComparer.Ordinal));
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var n in now.Lines.Where(l => l.Kind == LineKind.Beam && l.StoriesBelowI == 0))
        {
            if (was.Line(n.Label) is not { } w) continue;
            if (wasKeys[LineKey(now, n)].Any(x => x != n.Label) || nowKeys[LineKey(was, w)].Any(x => x != n.Label)) found.Add(n.Label);
        }
        return found;
    }
}
