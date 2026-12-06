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
        var frame = Find(frames, FName, name, "frame", "Frame", FrameFormat);
        var number = frames.IndexOf(frame) + 1;
        var f = frame.Items!;
        // A column's or brace's bay is in its own list of section 3, by field 8 (1 columns, 2 beams, 3 braces), as a beam's
        // is in list 2: S04 (the top story deleted with what stood on it) deleted columns and braces as R10 did a beam.
        int ListOf(Value o) => o.Items![FKind].Number == BeamKind ? BeamBayList : (int)o.Items[8].Number;
        var bayList = ListOf(frame);
        if (bayList is < 1 or > 3) throw Refused($"deleting frame {name}, whose bay list {bayList} is not a column's, beam's or brace's");
        foreach (var o in frames) if (!Is(o, "Frame", FrameFormat)) throw Refused($"frame {o.Items![FName].Text} of format {o.Format}");
        foreach (var j in joints) if (!Is(j, "Joint", 8)) throw Refused($"joint {j.Items![JName].Text} of format {j.Format}");
        var groups = Model.Section(GroupsSection).All("Group").Where(g => g.Field("IsAll")?.Number == 0).ToList();
        foreach (var g in groups) if (!Is(g, "Group", GroupFormat)) throw Refused($"group {g.Field("Name")?.Text} of format {g.Format}");

        // Its ends that nothing else uses (another frame or an area) go with it, when they carry nothing of their own.
        var ends = f[FJoints].Items!.Select(e => (int)e.Number).Distinct().ToList();
        var used = frames.Where(o => o != frame).SelectMany(o => o.Items![FJoints].Items ?? []).Concat(shells.SelectMany(a => a.Items![SJoints].Items ?? []))
            .Select(v => (int)v.Number).ToHashSet();
        var orphans = new List<int>();
        foreach (var end in ends.Where(e => !used.Contains(e)))
        {
            var j = joints[end - 1].Items!;
            // SAFE 20.1 keeps a point the user drew, with nothing connected (its own save 16: joint 37, restrained, stayed).
            if (IsSafe20 && j[JUserJoint].Number == 1) { keptAlone.Add(joints[end - 1]); continue; }
            // A restrained end goes with its restraint, as a free one does (R39, 2026-12-06: column C350 deleted, its base
            // joint 442 with restraint 111111 gone too).
            orphans.Add(end);
        }

        // The frame and its bay.
        var bays = List(BaysSection, bayList, "line bays");
        var bay = (int)f[FBay].Number;
        var shared = frames.Any(o => o != frame && ListOf(o) == bayList && o.Items![FBay].Number == bay);
        // Its ends that stay list it no more (as the last-frame delete of the series, and the area delete of R11).
        foreach (var end in ends.Where(e => !orphans.Contains(e))) DisconnectIfListed(joints[end - 1], FrameObject, number);
        LeaveAlone();
        frames.RemoveAt(number - 1);
        RenumberInGroups(groups, "NLines", number);
        if (!shared)
        {
            bays.RemoveAt(bay - 1);
            foreach (var o in frames) if (ListOf(o) == bayList && o.Items![FBay].Number > bay) o.Items[FBay].Number--;
            // SAFE 20.1 writes a bay list left empty as no list (its own save 16).
            if (IsSafe20 && bays.Count == 0) Model.Section(BaysSection).Items![bayList].Items = null;
        }

        // The joints nothing uses any more, last first so the numbers below stay right.
        foreach (var joint in orphans.OrderByDescending(n => n)) RemoveJoint(joint, joints, frames, shells, groups);

        // Plan points no joint or bay uses any more (only those the frame stood on).
        DropOrphanPoints(joints);
        Changed();
    }

    /// <summary>Deletes a floor, wall or opening anywhere in the area list, as ETABS 23.2 did with F57 (area 1 of 1380,
    /// in groups All and Drop, R11) and F664 (R12): later areas move up one, groups drop it, its bay goes when no other
    /// area of the same bay list uses it, and corners nothing else uses go as the beam's ends did.</summary>
    void DeleteAreaAnywhere(string name)
    {
        var joints = List(ObjectsSection, JointList, "joints");
        var frames = List(ObjectsSection, FrameList, "frames");
        var shells = List(ObjectsSection, ShellList, "areas");
        var shell = Find(shells, SName, name, "area", "Shell", ShellFormat);
        var number = shells.IndexOf(shell) + 1;
        var a = shell.Items!;
        foreach (var o in shells) if (!Is(o, "Shell", ShellFormat)) throw Refused($"area {o.Items![SName].Text} of format {o.Format}");
        foreach (var j in joints) if (!Is(j, "Joint", 8)) throw Refused($"joint {j.Items![JName].Text} of format {j.Format}");
        var groups = Model.Section(GroupsSection).All("Group").Where(g => g.Field("IsAll")?.Number == 0).ToList();
        foreach (var g in groups) if (!Is(g, "Group", GroupFormat)) throw Refused($"group {g.Field("Name")?.Text} of format {g.Format}");

        var corners = (a[SJoints].Items ?? []).Select(e => (int)e.Number).Distinct().ToList();
        var used = shells.Where(o => o != shell).SelectMany(o => o.Items![SJoints].Items ?? []).Concat(frames.SelectMany(f => f.Items![FJoints].Items ?? []))
            .Select(v => (int)v.Number).ToHashSet();
        var orphans = new List<int>();
        foreach (var c in corners.Where(c => !used.Contains(c)))
        {
            var j = joints[c - 1].Items!;
            if (IsSafe20 && j[JUserJoint].Number == 1) { keptAlone.Add(joints[c - 1]); continue; }
            // SAFE 20.1 deletes a wall's pinned base corners with it (its own save of the wall deleted, safe20-edits3/12, Ehab
            // 2026-12-06: the four joints and two plan points gone).
            if (j[JRestraint].Class is not null && !IsSafe20)
                throw Refused($"deleting area {name}, whose corner joint {j[JName].Text} would be left alone with a restraint; ETABS's own delete of such a joint is not proven");
            orphans.Add(c);
        }

        // Its bay list: an opening's (8), a wall's (6) or a floor's (7).
        // SAFE 20.1 keeps its floor bays in list 6 (its own saves 03 and 17); only its floors are proven there.
        var safe20 = IsSafe20;
        // SAFE 20.1 keeps them one list earlier: openings 7, walls 5, floors 6 (its saves 03, 04 and 12 of safe20-edits3).
        int ListOf(List<Value> f) => (f[SOpening].Number != 0 ? OpeningBayList : f[SKind].Number == WallKind ? WallBayList : FloorBayList) - (safe20 ? 1 : 0);
        var bayList = ListOf(a);
        if (safe20 && a[SOpening].Number == 0 && a[SKind].Number is not (FloorKind or WallKind)) throw Refused($"deleting area {name} of kind {a[SKind].Number} in {Model.File.Program.Trim()} 20.1's own file; its floors, walls and openings are proven");
        if (bayList == FloorBayList && a[SKind].Number != FloorKind) throw Refused($"deleting area {name} of kind {a[SKind].Number}; floors, walls and openings are proven");
        var bays = Model.Section(BaysSection).Items![bayList].Items
            ?? throw Refused($"deleting area {name}, whose bay list {bayList} is empty");
        var bay = (int)a[SBay].Number;
        var shared = shells.Any(o => o != shell && ListOf(o.Items!) == bayList && o.Items![SBay].Number == bay);
        // Unlike a beam's delete, ETABS takes the area out of its other corners' connection lists (R11: joints 920-924),
        // leaving the later area numbers there as they were.
        foreach (var c in corners.Where(c => !orphans.Contains(c))) DisconnectIfListed(joints[c - 1], AreaObject, number);
        LeaveAlone();
        shells.RemoveAt(number - 1);
        RenumberInGroups(groups, "NAreas", number);
        // Each wall section's list of the areas that use it (field 10) is renumbered (R11).
        foreach (var w in Enumerable.Range(1, Model.SectionCount).SelectMany(n => Model.Section(n).All("WallSection")))
            if (w.Format == 3 && w.Items!.Count > 10 && w.Items[10].Items is { } users)
            {
                users.RemoveAll(u => u.Number == number);
                foreach (var u in users) if (u.Number > number) u.Number--;
            }
        if (!shared)
        {
            bays.RemoveAt(bay - 1);
            foreach (var o in shells) if (ListOf(o.Items!) == bayList && o.Items![SBay].Number > bay) o.Items[SBay].Number--;
            // SAFE 20.1 writes a bay list it emptied as no list (its own save of the wall deleted, safe20-edits3/12).
            if (safe20 && bays.Count == 0) Model.Section(BaysSection).Items![bayList].Items = null;
        }
        foreach (var joint in orphans.OrderByDescending(n => n)) RemoveJoint(joint, joints, frames, shells, groups);
        DropOrphanPoints(joints);
        Changed();
    }

    void DropOrphanPoints(List<Value> joints)
    {
        var points = List(BaysSection, PointNameList, "plan points");
        var bayLists = Model.Section(BaysSection).Items!.Where(l => l.Items is not null).SelectMany(l => l.Items!).ToList();
        var bayRefs = bayLists.Where(b => Is(b, "LineBay", 1)).SelectMany(b => new[] { b.Field("PointI")!, b.Field("PointJ")! })
            .Concat(bayLists.Where(b => Is(b, "AreaBay", 1)).SelectMany(b => (b.Items![5].Items ?? []).Concat([b.Field("PanelPointI")!, b.Field("PanelPointJ")!]))).ToList();
        var pointsUsed = joints.Select(j => (int)j.Items![JNumber].Number).Concat(bayRefs.Select(r => (int)r.Number)).ToHashSet();
        foreach (var p in orphanPoints.Where(p => !pointsUsed.Contains(p)).OrderByDescending(p => p).ToList())
        {
            points.RemoveAt(p - 1);
            foreach (var j in joints) if (j.Items![JNumber].Number > p) j.Items[JNumber].Number--;
            foreach (var r in bayRefs) if (r.Number > p) r.Number--;
        }
        orphanPoints.Clear();
    }

    readonly HashSet<int> orphanPoints = [];

    /// <summary>SAFE 20.1's user points left with nothing connected by a delete: no connected objects at all (its save 16).</summary>
    readonly List<Value> keptAlone = [];

    void LeaveAlone()
    {
        foreach (var joint in keptAlone)
        {
            var (types, numbers) = Connections(joint);
            types.Items = null;
            numbers.Items = null;
            joint.Items![JConnected].Number = 0;
        }
        keptAlone.Clear();
    }

    /// <summary>A real model's joints do not always list every object at them (run copy 2026-12-05: joint 899 and frame
    /// 705): what is not listed has nothing to take away.</summary>
    static void DisconnectIfListed(Value joint, int type, int number)
    {
        var (types, numbers) = Connections(joint);
        if (types.Items is null || numbers.Items is null) return;
        for (var k = 0; k < types.Items.Count; k++)
            if (types.Items[k].Number == type && numbers.Items[k].Number == number)
            {
                if (types.Items.Count == 1) return;
                Disconnect(joint, type, number);
                return;
            }
    }

    /// <summary>Takes joint <paramref name="number"/> out and renumbers every joint number after it, as R10 shows.</summary>
    void RemoveJoint(int number, List<Value> joints, List<Value> frames, List<Value> shells, List<Value> groups)
    {
        RefuseWithTargets("removing a joint");
        // A load case's monitored joint (field 20) keeps pointing at the same joint: later numbers go down one (R39,
        // 2026-12-06: two joints of column C350 removed, the cases' monitored joint 527 became 525).
        var monitors = List(LoadsSection, LoadCaseList, "load cases").Where(c => c.Class == "LoadCase" && c.Items!.Count > 20)
            .SelectMany(c => c.Items![20].Items ?? []).Where(v => v.Class == "ControlDisplacement").Select(v => v.Field("Point")!).ToList();
        if (monitors.Any(p => p.Number == number))
            throw Refused($"removing joint {joints[number - 1].Items![JName].Text}, which a load case monitors; ETABS's own delete of such a joint is not proven");
        foreach (var p in monitors) if (p.Number > number) p.Number--;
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
