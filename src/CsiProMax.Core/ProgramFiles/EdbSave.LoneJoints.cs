using CsiProMax.Model;
namespace CsiProMax.ProgramFiles;

public static partial class EdbSave
{
    /// <summary>The file's lone joints whose plan point's name the Engine gave to another place: joints merged and a new
    /// object drawn elsewhere before one save, the merged point's name being the next free one again. They are not that
    /// object's: they go out first, and the rest of the plan sees the file's model without them, so the new point can take
    /// the name (every-command test on Ahmed's run copy, 2026-12-22: merge_joints freed point 20957, a flat slab's corner
    /// took it, and the save was refused because the file had put that corner on a point 830 of its own).</summary>
    static List<(string What, Action<EdbEdits> Step)> TakenPointNames(StructuralModel before, StructuralModel now, EdbModel.ObjectNames names)
    {
        static bool Stands(StructuralModel m, string point) => m.Lines.Any(l => l.PointI == point || l.PointJ == point) || m.Areas.Any(a => a.PointNames.Contains(point))
            || (m.Links ?? []).Any(k => k.PointI == point || k.PointJ == point);
        var steps = new List<(string, Action<EdbEdits>)>();
        foreach (var old in before.Points.ToList())
        {
            if (now.Point(old.Name) is not { } p || EdbEdits.SamePlace(p.X, old.X) && EdbEdits.SamePlace(p.Y, old.Y) && EdbEdits.SamePlace(p.Below, old.Below)
                || Stands(before, old.Name) || !Stands(now, old.Name) || before.Passthrough.Any(r => r.Lines.Any(l => l.Contains(CsiProMax.E2k.E2kText.Quote(old.Name), StringComparison.Ordinal)))) continue;
            foreach (var key in names.Joints.Keys.Where(k => k.Point == old.Name).OrderBy(k => k.Story, StringComparer.Ordinal).ToList())
            {
                var unique = names.Joints[key];
                names.Joints.Remove(key);
                steps.Add(($"joint {key.Point} at {key.Story}: taken out (nothing stands on it)", e => e.RemoveLoneJoint(unique)));
            }
            before.Points.Remove(old);
            before.PointAssigns.RemoveAll(a => a.Point == old.Name);
            before.PointLoads.RemoveAll(l => l.Object == old.Name);
        }
        return steps;
    }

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
        var kept = (now.Links ?? []).Select(k => InFile(k, was)).ToHashSet();
        ends.UnionWith((was.Links ?? []).Where(k => kept.Contains(k.Label)).SelectMany(k => new[] { k.PointI, k.PointJ }));
        // The joints of a deleted story go with it (EdbEdits.DeleteStory, S05).
        foreach (var ((point, story), unique) in names.Joints.Where(j => was.Point(j.Key.Point) is not null && now.Point(j.Key.Point) is null && !ends.Contains(j.Key.Point) && now.Stories.Exists(s => s.Name == j.Key.Story)).OrderBy(j => j.Key.Point, StringComparer.Ordinal).ThenBy(j => j.Key.Story, StringComparer.Ordinal).ToList())
        {
            var (x, y, below) = (was.Point(point)!.X, was.Point(point)!.Y, was.Point(point)!.Below);
            var again = now.Points.Any(p => p.X == x && p.Y == y && p.Below == below && was.Point(p.Name) is null);
            step($"joint {point} at {story}: taken out (nothing stands on it)", e => e.RemoveLoneJoint(unique, again));
        }
    }

    /// <summary>A support of one tower that only another tower's object stood on (EdbEdits.TowerAssign, U3 of 2026-12-31) has no plan point in
    /// the text file but its own POINTASSIGN: once the Engine's model has the support no more, the joint nothing stands on goes too.</summary>
    static void SupportsLeftAlone(StructuralModel was, StructuralModel now, EdbModel.ObjectNames names, Action<string, Action<EdbEdits>> step)
    {
        if (!Towers.Several(was)) return;
        foreach (var a in was.PointAssigns.Where(a => a.Restraint is { Length: > 0 } && !now.PointAssigns.Exists(p => p.Point == a.Point && p.Story == a.Story)))
            if (names.Joints.TryGetValue((a.Point, a.Story), out var unique)) step($"joint {a.Point} at {a.Story}: taken out when nothing stands on it", e => e.RemoveIfAlone(unique));
    }

    /// <summary>The joints a strip this save took off stood on, in SAFE's own file: a joint SAFE made for the strip goes with
    /// it, as one it made for a beam does (its save 16; both ends of a strip SAFE drew are such joints, strip-new.FDB), so a
    /// strip added, saved, deleted and saved again leaves the file as before it (real-file fault hunt, 2026-12-23). Done after
    /// every other step, so an end something new stands on stays. One the Engine keeps anything on stays too.</summary>
    static void StripEndsAlone(StructuralModel before, StructuralModel now, EdbModel.ObjectNames names, EdbEdits e)
    {
        static IEnumerable<(string Strip, string Point, string Story)> Ends(StructuralModel m) => m.Passthrough.SelectMany(r => r.Lines)
            .Where(l => l.TrimStart().StartsWith("STRIP ", StringComparison.Ordinal)).Select(CsiProMax.E2k.E2kText.Tokenize)
            .Where(t => t.Count > 2 && CsiProMax.E2k.E2kText.Value(t, "POINT") is not null && CsiProMax.E2k.E2kText.Value(t, "STORY") is not null)
            .Select(t => (t[1], CsiProMax.E2k.E2kText.Value(t, "POINT")!, CsiProMax.E2k.E2kText.Value(t, "STORY")!));
        var kept = Ends(now).ToList();
        foreach (var (point, story) in Ends(before).Where(x => !kept.Exists(k => k.Strip == x.Strip)).Select(x => (x.Point, x.Story)).Distinct())
        {
            if (!names.Joints.TryGetValue((point, story), out var unique) || now.PointLoads.Exists(l => l.Object == point && l.Story == story)
                || now.PointAssigns.Exists(a => a.Point == point && a.Story == story && (a.Restraint is { Length: > 0 } || a.Extra.Count > 0))
                || now.Passthrough.Exists(r => r.Lines.Exists(l => l.Contains(" POINT " + CsiProMax.E2k.E2kText.Quote(point) + " ", StringComparison.Ordinal)))) continue;
            e.RemoveStripEnd(unique);
        }
    }
}
