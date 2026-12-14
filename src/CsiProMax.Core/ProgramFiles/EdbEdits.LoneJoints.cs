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
    const int LinkList = 3;

    /// <summary>The joint numbers the link objects stand on (list 3 of section 4).</summary>
    List<Value> LinkJoints() =>
        Model.Section(ObjectsSection).Items is { Count: > LinkList } lists && lists[LinkList].Items is { } links
            ? links.Where(l => l.Class == "Link").SelectMany(l => l.Field("Joints")?.Items ?? []).ToList()
            : [];

    /// <summary>Takes out the joint of this unique name, which no frame, area, link or strip may use, and its plan point
    /// when no other joint or bay uses it.</summary>
    public void RemoveLoneJoint(string unique)
    {
        var joints = List(ObjectsSection, JointList, "joints");
        var frames = List(ObjectsSection, FrameList, "frames");
        var shells = List(ObjectsSection, ShellList, "areas");
        var joint = Find(joints, JName, unique, "joint", "Joint", 8);
        foreach (var j in joints) if (!Is(j, "Joint", 8)) throw Refused($"joint {j.Items![JName].Text} of format {j.Format}");
        var number = joints.IndexOf(joint) + 1;
        if (frames.SelectMany(f => f.Items![FJoints].Items ?? []).Concat(shells.SelectMany(a => a.Items![SJoints].Items ?? [])).Concat(LinkJoints()).Any(v => v.Number == number))
            throw Refused($"removing joint {unique}, which an object still stands on");
        var groups = Model.Section(GroupsSection).All("Group").Where(g => g.Field("IsAll")?.Number == 0).ToList();
        foreach (var g in groups) if (!Is(g, "Group", GroupFormat)) throw Refused($"group {g.Field("Name")?.Text} of format {g.Format}");
        RemoveJoint(number, joints, frames, shells, groups);
        DropOrphanPoints(joints);
        Changed();
    }
}
