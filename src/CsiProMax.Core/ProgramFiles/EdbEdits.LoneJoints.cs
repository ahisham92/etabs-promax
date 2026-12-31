namespace CsiProMax.ProgramFiles;

/// <summary>
/// A joint nothing stands on, taken out with its plan point, as ETABS 23.2 did when Edit > Merge Joints merged CPM-P2
/// (3000.01, 9000 at Story2) into CPM-P1 (tonight's E1 and E2, Ahmed 2026-12-14): the joint left the list and every later
/// joint moved up one, the link objects' joint numbers with them (CPM-K1's 32 and 33 became 31 and 32), and its plan
/// point "13" left the plan point list, the later points keeping their names. The Engine's merge_joints took the joint
/// out of its model and the save wrote nothing (every-command test on 00-base, a silent drop).
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>Takes out the joint of this unique name, which no frame, area, link or strip may use, and its plan point
    /// when no other joint or bay uses it. <paramref name="drawnAgain"/>: an object of this save was drawn at its place,
    /// so a joint that object now stands on stays, as its own.</summary>
    public void RemoveLoneJoint(string unique, bool drawnAgain = false)
    {
        var joints = List(ObjectsSection, JointList, "joints");
        var frames = List(ObjectsSection, FrameList, "frames");
        var shells = List(ObjectsSection, ShellList, "areas");
        // Taken already by a delete before this step, with the object that stood on it (template undone after a save on a SAFE 22.7
        // model, command test, 2026-12-23): the read-back still checks the whole model.
        if (!joints.Exists(j => j.Items![JName].Text == unique)) return;
        var joint = Find(joints, JName, unique, "joint", "Joint", 8);
        foreach (var j in joints) if (!Is(j, "Joint", 8)) throw Refused($"joint {j.Items![JName].Text} of format {j.Format}");
        var number = joints.IndexOf(joint) + 1;
        if (frames.SelectMany(f => f.Items![FJoints].Items ?? []).Concat(shells.SelectMany(a => a.Items![SJoints].Items ?? [])).Concat(LinkJoints()).Any(v => v.Number == number))
        {
            if (drawnAgain) return;
            var on = frames.Where(f => (f.Items![FJoints].Items ?? []).Any(v => v.Number == number)).Select(f => "frame " + f.Items![FName].Text)
                .Concat(shells.Where(a => (a.Items![SJoints].Items ?? []).Any(v => v.Number == number)).Select(a => "area " + a.Items![SName].Text)).Take(3);
            throw Refused($"removing joint {unique}, which an object still stands on ({string.Join(", ", on)})");
        }
        var groups = Model.Section(GroupsSection).All("Group").Where(g => g.Field("IsAll")?.Number == 0).ToList();
        foreach (var g in groups) if (!Is(g, "Group", GroupFormat)) throw Refused($"group {g.Field("Name")?.Text} of format {g.Format}");
        RemoveJoint(number, joints, frames, shells, groups);
        DropOrphanPoints(joints);
        Changed();
    }

    /// <summary>Takes out a joint that is still there with nothing standing on it.</summary>
    internal void RemoveIfAlone(string unique)
    {
        var at = List(ObjectsSection, JointList, "joints").FindIndex(j => j.Items![JName].Text == unique) + 1;
        if (at == 0 || List(ObjectsSection, FrameList, "frames").Exists(f => f.Items![FJoints].Items!.Exists(v => v.Number == at)) || List(ObjectsSection, ShellList, "areas").Exists(s => (s.Items![SJoints].Items ?? []).Exists(v => v.Number == at))
            || LinkJoints().Any(v => v.Number == at)) return;
        RemoveLoneJoint(unique, drawnAgain: true);
    }

    /// <summary>Plan points a step of its own left without a joint or a bay.</summary>
    internal void DropPointsAlone(IEnumerable<int> points)
    {
        orphanPoints.UnionWith(points);
        DropOrphanPoints(List(ObjectsSection, JointList, "joints"));
    }

    /// <summary>The joints that keep a support in the Engine's model with nothing on them: a delete leaves these (a tower's joint
    /// another tower's object stood on, 2026-12-31).</summary>
    internal readonly HashSet<string> SupportsKept = new(StringComparer.Ordinal);

    /// <summary>Takes out a joint SAFE made for a strip that is gone, with its plan point, when nothing is connected to it any
    /// more. A joint the user drew (field 15 = 1) stays, as SAFE 20.1 keeps one (its save 16).</summary>
    internal void RemoveStripEnd(string unique)
    {
        var joints = List(ObjectsSection, JointList, "joints");
        if (joints.Find(j => j.Items![JName].Text == unique) is not { } joint || !Is(joint, "Joint", 8) || joint.Items![JUserJoint].Number != 0
            || joint.Items[JConnected].Number != 0 || joint.Items[JForces].Items is { Count: > 0 }) return;
        RemoveLoneJoint(unique, drawnAgain: true);
    }
}
