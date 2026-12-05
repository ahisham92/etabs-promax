using static CsiProMax.ProgramFiles.RecordLayouts;
namespace CsiProMax.ProgramFiles;

/// <summary>
/// Deleting an object anywhere in its list, as ETABS 23.2 did on Ahmed's run copy (R10 of 2026-12-05: beam B612, frame
/// 711 of 1721, deleted through the API and saved; compared with the unchanged save R00 record by record, by GUID):
/// - the frame leaves the list and every later frame moves up one; groups list it no more and their later frame numbers
///   go down one;
/// - an end joint nothing else uses goes too (its own loads with it, as joint 2347 of R10), with the same renumbering of joint numbers in frames, areas, groups, the
///   diaphragm constraint joints (its own entry removed), the story's joint list (field 9) and each story diaphragm's
///   joint list (field 2, where the joint becomes 0); the joints' connected-object lists and analysis numbers are left as
///   they were, as ETABS left them;
/// - its bay goes when no other frame uses it, the later bays' frames move up one, and a plan point no joint or bay
///   uses any more goes, with the point numbers in joints and bays.
/// </summary>
public sealed partial class EdbEdits
{
    void DeleteFrameAnywhere(string name)
    {
        var joints = List(ObjectsSection, JointList, "joints");
        var frames = List(ObjectsSection, FrameList, "frames");
        var shells = List(ObjectsSection, ShellList, "areas");
        var frame = Find(frames, FName, name, "frame", "Frame", 17);
        var number = frames.IndexOf(frame) + 1;
        var f = frame.Items!;
        if (f[FKind].Number != BeamKind) throw Refused($"deleting frame {name}, which is not a beam; only a beam's delete is proven (R10)");
        foreach (var o in frames) if (!Is(o, "Frame", 17)) throw Refused($"frame {o.Items![FName].Text} of format {o.Format}");
        foreach (var j in joints) if (!Is(j, "Joint", 8)) throw Refused($"joint {j.Items![JName].Text} of format {j.Format}");
        var groups = Model.Section(GroupsSection).All("Group").Where(g => g.Field("IsAll")?.Number == 0).ToList();
        foreach (var g in groups) if (!Is(g, "Group", 7)) throw Refused($"group {g.Field("Name")?.Text} of format {g.Format}");

        // Its ends that nothing else uses (another frame or an area) go with it, when they carry nothing of their own.
        var ends = f[FJoints].Items!.Select(e => (int)e.Number).Distinct().ToList();
        var used = frames.Where(o => o != frame).SelectMany(o => o.Items![FJoints].Items ?? []).Concat(shells.SelectMany(a => a.Items![SJoints].Items ?? []))
            .Select(v => (int)v.Number).ToHashSet();
        var orphans = new List<int>();
        foreach (var end in ends.Where(e => !used.Contains(e)))
        {
            var j = joints[end - 1].Items!;
            if (j[JRestraint].Class is not null)
                throw Refused($"deleting frame {name}, whose end joint {j[JName].Text} would be left alone with a restraint; ETABS's own delete of such a joint is not proven");
            orphans.Add(end);
        }

        // The frame and its bay.
        var bays = Bays();
        var bay = (int)f[FBay].Number;
        var shared = frames.Any(o => o != frame && o.Items![FKind].Number == BeamKind && o.Items[FBay].Number == bay);
        frames.RemoveAt(number - 1);
        RenumberInGroups(groups, "NLines", number);
        if (!shared)
        {
            bays.RemoveAt(bay - 1);
            foreach (var o in frames) if (o.Items![FKind].Number == BeamKind && o.Items[FBay].Number > bay) o.Items[FBay].Number--;
        }

        // The joints nothing uses any more, last first so the numbers below stay right.
        foreach (var joint in orphans.OrderByDescending(n => n)) RemoveJoint(joint, joints, frames, shells, groups);

        // Plan points no joint or bay uses any more.
        var points = List(BaysSection, PointNameList, "plan points");
        var bayLists = Model.Section(BaysSection).Items!.Where(l => l.Items is not null).SelectMany(l => l.Items!).ToList();
        var bayRefs = bayLists.Where(b => Is(b, "LineBay", 1)).SelectMany(b => new[] { b.Field("PointI")!, b.Field("PointJ")! })
            .Concat(bayLists.Where(b => Is(b, "AreaBay", 1)).SelectMany(b => (b.Items![5].Items ?? []).Concat([b.Field("PanelPointI")!, b.Field("PanelPointJ")!]))).ToList();
        var pointsUsed = joints.Select(j => (int)j.Items![JNumber].Number).Concat(bayRefs.Select(r => (int)r.Number)).ToHashSet();
        foreach (var p in Enumerable.Range(1, points.Count).Where(p => !pointsUsed.Contains(p)).OrderByDescending(p => p).ToList())
        {
            // Only the points the deleted frame stood on are taken away: other unused points were there before.
            if (!orphanPoints.Contains(p)) continue;
            points.RemoveAt(p - 1);
            foreach (var j in joints) if (j.Items![JNumber].Number > p) j.Items[JNumber].Number--;
            foreach (var r in bayRefs) if (r.Number > p) r.Number--;
        }
        orphanPoints.Clear();
        Changed();
    }

    readonly HashSet<int> orphanPoints = [];

    /// <summary>Takes joint <paramref name="number"/> out and renumbers every joint number after it, as R10 shows.</summary>
    void RemoveJoint(int number, List<Value> joints, List<Value> frames, List<Value> shells, List<Value> groups)
    {
        orphanPoints.Add((int)joints[number - 1].Items![JNumber].Number);
        joints.RemoveAt(number - 1);
        foreach (var r in frames.SelectMany(o => o.Items![FJoints].Items ?? []).Concat(shells.SelectMany(a => a.Items![SJoints].Items ?? [])))
            if (r.Number > number) r.Number--;
        RenumberInGroups(groups, "NPoints", number);

        // The diaphragm constraint joints: its own entry is emptied, the later ones move down.
        if (Model.SectionCount >= 5 && Model.Section(5).Items is { Count: > 1 } s5 && s5[1].Items is { } constraints)
        {
            // ETABS leaves the joint's place in the list, as "no record" (R10: 1814 and 1815).
            for (var i = 0; i < constraints.Count; i++)
                if (constraints[i].Class == "ConstraintJoint" && constraints[i].Field("Point")?.Number == number)
                    constraints[i] = new Value { Kind = constraints[i].Kind, Name = constraints[i].Name };
            foreach (var c in constraints) if (c.Field("Point") is { } p && p.Number > number) p.Number--;
        }

        // The story records: the joint list (field 9) and each diaphragm's joint list (field 2, the joint made 0).
        foreach (var tower in Model.Section(1).All("Tower"))
            foreach (var story in tower.Items![10].Items ?? [])
            {
                if (story.Class != "Story" || story.Items is null) continue;
                if (story.Items.Count > 9 && story.Items[9].Items is { } list)
                    foreach (var v in list) if (v.Kind is Kind.Int32 or Kind.Int64 or Kind.Int16 && v.Number > number) v.Number--;
                if (story.Items.Count > 21 && story.Items[21].Items is { } diaphragms)
                    foreach (var d in diaphragms.Where(d => d.Class == "StoryDiaphragm"))
                        if (d.Items?[2].Items is { } members)
                            foreach (var v in members)
                                if (v.Number == number) v.Number = 0;
                                else if (v.Number > number) v.Number--;
            }
    }

    /// <summary>A group's list after its count field (NPoints, NLines, NAreas): the number leaves it, later ones go down one.</summary>
    static void RenumberInGroups(List<Value> groups, string countField, int number)
    {
        foreach (var group in groups)
        {
            var count = group.Field(countField);
            if (count is null) continue;
            var items = group.Items!;
            var list = items[items.IndexOf(count) + 1];
            if (list.Items is null) continue;
            list.Items.RemoveAll(i => i.Number == number);
            foreach (var i in list.Items) if (i.Number > number) i.Number--;
            count.Number = list.Items.Count;
            if (list.Items.Count == 0) list.Items = null;
        }
    }
}
