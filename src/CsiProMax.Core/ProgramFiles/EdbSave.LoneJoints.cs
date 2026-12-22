using CsiProMax.Model;
namespace CsiProMax.ProgramFiles;

public static partial class EdbSave
{
    /// <summary>The file's joints whose plan point the Engine no longer has, and that no deleted frame or area took with
    /// it: a joint merged into another (merge_joints) or deleted alone. Each goes with its plan point, as ETABS 23.2 took
    /// CPM-P2 out when it merged it into CPM-P1 (tonight's E2, Ahmed 2026-12-14). Such a joint, with nothing on it but
    /// USERJOINT, has no line in the text file, so the read-back could not see it go: the save wrote nothing and said the
    /// file held the model (every-command test on 00-base, a silent drop). Only a plan point the file's own model has: a
    /// joint the text file never shows (the 16 lone user joints of Ahmed's run copy) is not the Engine's to take out.</summary>
    static void LoneJointRemovals(StructuralModel was, StructuralModel now, EdbModel.ObjectNames names, Action<string, Action<EdbEdits>> step)
    {
        var ends = DeletedEnds(was, now);
        // A link's end moved in plan takes its joint along (G08a, EdbEdits.MoveLinkEnd): not a lone joint to take out.
        var kept = (now.Links ?? []).Select(k => k.Label).ToHashSet();
        ends.UnionWith((was.Links ?? []).Where(k => kept.Contains(k.Label)).SelectMany(k => new[] { k.PointI, k.PointJ }));
        foreach (var ((point, story), unique) in names.Joints.Where(j => was.Point(j.Key.Point) is not null && now.Point(j.Key.Point) is null && !ends.Contains(j.Key.Point)).OrderBy(j => j.Key.Point, StringComparer.Ordinal).ThenBy(j => j.Key.Story, StringComparer.Ordinal).ToList())
        {
            var (x, y, below) = (was.Point(point)!.X, was.Point(point)!.Y, was.Point(point)!.Below);
            var again = now.Points.Any(p => p.X == x && p.Y == y && p.Below == below && was.Point(p.Name) is null);
            step($"joint {point} at {story}: taken out (nothing stands on it)", e => e.RemoveLoneJoint(unique, again));
        }
    }
}
