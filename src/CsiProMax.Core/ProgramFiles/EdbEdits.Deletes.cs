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
        // A null line's (Kind2 4) is in list 4: R26 drew L1 there on R00, and deleting it gives R00 back (0.4.115
        // every-option test, set_slab_line_release delete).
        int ListOf(Value o) => o.Field("Kind2")?.Number == NullLineKind2 ? NullLineBayList : o.Items![FKind].Number == BeamKind ? BeamBayList : (int)o.Items[8].Number;
        var bayList = ListOf(frame);
        if (bayList is < 1 or > 4) throw Refused($"deleting frame {name}, whose bay list {bayList} is not a column's, beam's, brace's or null line's");
        foreach (var o in frames) if (!Is(o, "Frame", FrameFormat)) throw Refused($"frame {o.Items![FName].Text} of format {o.Format}");
        foreach (var j in joints) if (!Is(j, "Joint", 8)) throw Refused($"joint {j.Items![JName].Text} of format {j.Format}");
        var groups = Model.Section(GroupsSection).All("Group").Where(g => g.Field("IsAll")?.Number == 0).ToList();
        foreach (var g in groups) if (!Is(g, "Group", GroupFormat)) throw Refused($"group {g.Field("Name")?.Text} of format {g.Format}");

        // Its ends that nothing else uses (another frame or an area) go with it, when they carry nothing of their own.
        var ends = f[FJoints].Items!.Select(e => (int)e.Number).Distinct().ToList();
        var used = frames.Where(o => o != frame).SelectMany(o => o.Items![FJoints].Items ?? []).Concat(shells.SelectMany(a => a.Items![SJoints].Items ?? [])).Concat(StripJoints()).Concat(LinkJoints())
            .Select(v => (int)v.Number).ToHashSet();
        var orphans = new List<int>();
        foreach (var end in ends.Where(e => !used.Contains(e)))
        {
            var j = joints[end - 1].Items!;
            // SAFE 20.1 keeps a point the user drew, with nothing connected (its own save 16: joint 37, restrained, stayed).
            if (IsSafe20 && j[JUserJoint].Number == 1 || SupportsKept.Contains(j[JName].Text)) { keptAlone.Add(joints[end - 1]); continue; }
            // A restrained end goes with its restraint, as a free one does (R39, 2026-12-06: column C350 deleted, its base
            // joint 442 with restraint 111111 gone too).
            orphans.Add(end);
        }

        // The frame and its bay.
        var bays = List(BaysSection, bayList, "line bays");
        var bay = (int)f[FBay].Number;
        var shared = frames.Any(o => o != frame && ListOf(o) == bayList && o.Items![FBay].Number == bay);
        // Its ends that stay list it no more (as the last-frame delete of the series, and the area delete of R11).
        foreach (var end in ends.Where(e => !orphans.Contains(e))) DisconnectIfListed(joints[end - 1], FrameObject, ListedNumber(frame, number));
        LeaveAlone();
        KeepListedNumbers(frames, number);
        frames.RemoveAt(number - 1);
        RenumberInGroups(groups, "NLines", number);
        RenumberLoadOwners(frames, number);
        if (!shared)
        {
            bays.RemoveAt(bay - 1);
            foreach (var o in frames) if (ListOf(o) == bayList && o.Items![FBay].Number > bay) o.Items[FBay].Number--;
            // SAFE 20.1 writes a bay list left empty as no list (its own save 16).
            // ETABS 23.2 keeps no null line list either when it has none (R00, against R26 with L1 deleted).
            if ((IsSafe20 || bayList == NullLineBayList) && bays.Count == 0) Model.Section(BaysSection).Items![bayList].Items = null;
        }

        // The joints nothing uses any more, last first so the numbers below stay right.
        foreach (var joint in orphans.OrderByDescending(n => n)) RemoveJoint(joint, joints, frames, shells, groups);

        // Plan points no joint or bay uses any more (only those the frame stood on).
        DropOrphanPoints(joints);
        Changed();
    }

    List<Value>? wallSections; // DeleteAreaAnywhere's, of the model as it was after this many changes
    int changes, wallSectionsAt;

    /// <summary>Deletes a floor, wall or opening anywhere in the area list, as ETABS 23.2 did with F57 (area 1 of 1380,
    /// in groups All and Drop, R11) and F664 (R12): later areas move up one, groups drop it, its bay goes when no other
    /// area of the same bay list uses it, and corners nothing else uses go as the beam's ends did.</summary>
    void DeleteAreaAnywhere(string name)
    {
        var joints = List(ObjectsSection, JointList, "joints");
        var shells = List(ObjectsSection, ShellList, "areas");
        var shell = Find(shells, SName, name, "area", "Shell", ShellFormat);
        var number = shells.IndexOf(shell) + 1;
        // The hinges ETABS made for walls name their wall by its place among the areas.
        if (WallsWithHinges(number).FirstOrDefault() is { } hinged) throw Refused($"deleting area {name} while wall {hinged} has hinges: no save shows what ETABS does with the hinges it made");
        var frames = List(ObjectsSection, FrameList, "frames");
        var a = shell.Items!;
        foreach (var o in shells) if (!Is(o, "Shell", ShellFormat)) throw Refused($"area {o.Items![SName].Text} of format {o.Format}");
        foreach (var j in joints) if (!Is(j, "Joint", 8)) throw Refused($"joint {j.Items![JName].Text} of format {j.Format}");
        var groups = Model.Section(GroupsSection).All("Group").Where(g => g.Field("IsAll")?.Number == 0).ToList();
        foreach (var g in groups) if (!Is(g, "Group", GroupFormat)) throw Refused($"group {g.Field("Name")?.Text} of format {g.Format}");

        var corners = (a[SJoints].Items ?? []).Select(e => (int)e.Number).Distinct().ToList();
        var used = shells.Where(o => o != shell).SelectMany(o => o.Items![SJoints].Items ?? []).Concat(frames.SelectMany(f => f.Items![FJoints].Items ?? [])).Concat(StripJoints()).Concat(LinkJoints())
            .Select(v => (int)v.Number).ToHashSet();
        var orphans = new List<int>();
        foreach (var c in corners.Where(c => !used.Contains(c)))
        {
            var j = joints[c - 1].Items!;
            if (IsSafe20 && j[JUserJoint].Number == 1 || SupportsKept.Contains(j[JName].Text)) { keptAlone.Add(joints[c - 1]); continue; }
            // SAFE 20.1 deletes a wall's pinned base corners with it (its own save of the wall deleted, safe20-edits3/12, Ehab
            // 2026-12-06: the four joints and two plan points gone).
            // A restrained corner goes with its restraint, as a free one does: ETABS's delete takes an object's lone joints
            // (R38: AreaObj.Delete of F57 took its lone points 923-926), a restrained one too (R39: column C350 deleted, its
            // base joint 442 with restraint 111111 gone). The area's was refused as not proven (Engine command test on
            // 00-base, rerun 2026-12-15: wall W1's corner joint 35).
            orphans.Add(c);
        }

        // Its bay list: an opening's (8), a wall's (6) or a floor's (7).
        // SAFE 20.1 keeps its floor bays in list 6 (its own saves 03 and 17); only its floors are proven there.
        var safe20 = IsSafe20;
        // SAFE 20.1 keeps them one list earlier: openings 7, walls 5, floors 6 (its saves 03, 04 and 12 of safe20-edits3).
        // A sloping wall (Kind 2, R41) is in the wall bay list too: its bay number moves up with the other walls'.
        // ETABS's own word for the list is field 12: a floor of no section (W13) and a cladding panel stand on a null-area bay,
        // though their kind is a floor's and a wall's. Taken for a floor's, the bay of quick area F12 moved onto cladding A13 when
        // a floor was deleted (00-base, every option in a row, 2026-12-23).
        int ListOf(List<Value> f) => !safe20 && f[SBayList].Number == NullAreaBayKind ? NullAreaBayList : (f[SOpening].Number != 0 ? OpeningBayList : f[SKind].Number == WallKind || f[SKind].Number == 2 && f[SBayList].Number == WallBayKind ? WallBayList : FloorBayList) - (safe20 ? 1 : 0);
        var bayList = ListOf(a);
        // A sloping wall (kind 2 on a wall's bay) goes as ETABS's own does (R41), not proven in SAFE (Ahmed 2026-12-23).
        var sloping = safe20 && a[SOpening].Number == 0 && a[SKind].Number == 2 && a[SBayList].Number == WallBayKind;
        if (sloping) NotProven($"sloping wall {name} deleted");
        if (safe20 && !sloping && a[SOpening].Number == 0 && a[SKind].Number is not (FloorKind or WallKind)) throw Refused($"deleting area {name} of kind {a[SKind].Number} in {Model.File.Program.Trim()} 20.1's own file; its floors, walls and openings are proven");
        if (bayList == FloorBayList - (safe20 ? 1 : 0) && a[SOpening].Number == 0 && a[SKind].Number != FloorKind && !(a[SKind].Number == 2 && a[SBayList].Number == FloorBayKind)) throw Refused($"deleting area {name} of kind {a[SKind].Number}; floors, walls and openings are proven");
        var bays = Model.Section(BaysSection).Items![bayList].Items
            ?? throw Refused($"deleting area {name}, whose bay list {bayList} is empty");
        var bay = (int)a[SBay].Number;
        var shared = shells.Any(o => o != shell && ListOf(o.Items!) == bayList && o.Items![SBay].Number == bay);
        // Unlike a beam's delete, ETABS takes the area out of its other corners' connection lists (R11: joints 920-924),
        // leaving the later area numbers there as they were.
        foreach (var c in corners.Where(c => !orphans.Contains(c))) { DisconnectIfListed(joints[c - 1], AreaObject, ListedNumber(shell, number)); cornersOfDeletedAreas.Add(joints[c - 1]); }
        LeaveAlone();
        KeepListedNumbers(shells, number);
        shells.RemoveAt(number - 1);
        deletedAreas++;
        RenumberLoadOwners(shells, number);
        RenumberInGroups(groups, "NAreas", number);
        // Each wall section's list of the areas that use it (field 10) is renumbered (R11).
        // They are looked for once for a run of area deletes: the whole model read through for each of a story's 480 areas was minutes
        // of a story delete on the run copy (2026-12-23). Any other edit in between (Changed) has them looked for again.
        if (wallSections is null || wallSectionsAt != changes) wallSections = Enumerable.Range(1, Model.SectionCount).SelectMany(n => Model.Section(n).All("WallSection")).ToList();
        foreach (var w in wallSections)
            if (w.Format == 3 && w.Items!.Count > 10 && w.Items[10].Items is { } users)
            {
                users.RemoveAll(u => u.Number == number);
                foreach (var u in users) if (u.Number > number) u.Number--;
            }
        if (!shared)
        {
            // Kept for an area drawn again over the same plan points in this save (R38), with its plan points as records,
            // since their numbers move while it is out of the list.
            if (bayList == FloorBayList && !safe20)
            {
                var planPoints = List(BaysSection, PointNameList, "plan points");
                droppedBays[bays[bay - 1]] = (bay < bays.Count ? bays[bay] : null, (bays[bay - 1].Items![5].Items ?? []).Select(v => planPoints[(int)v.Number - 1]).ToList());
            }
            bays.RemoveAt(bay - 1);
            foreach (var o in shells) if (ListOf(o.Items!) == bayList && o.Items![SBay].Number > bay) o.Items[SBay].Number--;
            // SAFE 20.1 writes a bay list it emptied as no list (its own save of the wall deleted, safe20-edits3/12).
            // ETABS 23.2 keeps no floor bay list either once its last floor is gone (its own STS2, 2026-12-23).
            if ((safe20 || bayList == FloorBayList) && bays.Count == 0) Model.Section(BaysSection).Items![bayList].Items = null;
        }
        foreach (var joint in orphans.OrderByDescending(n => n)) RemoveJoint(joint, joints, frames, shells, groups);
        DropOrphanPoints(joints);
        Changed();
        wallSectionsAt = changes;
    }

    void DropOrphanPoints(List<Value> joints)
    {
        var points = List(BaysSection, PointNameList, "plan points");
        // A link's bay neither holds a plan point nor follows one that goes (tonight's E2 and E3, 2026-12-14: point 13
        // and CPM-K4's I end went, links CPM-K1's and CPM-K3's bays kept their numbers).
        var bayLists = Model.Section(BaysSection).Items!.Where((l, i) => l.Items is not null && i != LinkBaysAt).SelectMany(l => l.Items!).ToList();
        var bayRefs = bayLists.Where(b => Is(b, "LineBay", 1)).SelectMany(b => new[] { b.Field("PointI")!, b.Field("PointJ")! })
            .Concat(bayLists.Where(b => Is(b, "AreaBay", 1)).SelectMany(b => (b.Items![5].Items ?? []).Concat([b.Field("PanelPointI")!, b.Field("PanelPointJ")!]))).ToList();
        var pointsUsed = joints.Select(j => (int)j.Items![JNumber].Number).Concat(bayRefs.Select(r => (int)r.Number)).ToHashSet();
        var drop = orphanPoints.Where(p => !pointsUsed.Contains(p)).OrderByDescending(p => p).ToList();
        // Each with the point that followed it in the list as it was, so that points put back in any order find their place.
        if (!IsSafe20) foreach (var p in drop) droppedPoints[points[p - 1]] = p < points.Count ? points[p] : null;
        foreach (var p in drop)
        {
            points.RemoveAt(p - 1);
            foreach (var j in joints) if (j.Items![JNumber].Number > p) j.Items[JNumber].Number--;
            foreach (var r in bayRefs) if (r.Number > p) r.Number--;
        }
        orphanPoints.Clear();
    }

    readonly HashSet<int> orphanPoints = [];

    /// <summary>Areas this save deleted, and the corners they left in use by other objects (R38).</summary>
    int deletedAreas;
    readonly HashSet<Value> cornersOfDeletedAreas = [];

    /// <summary>The plan points a delete of this save took out, each with the point that followed it then. ETABS takes a
    /// plan point out only when it saves: a joint drawn in the same session at the place of one its delete left alone
    /// gets that plan point back, with its name, in its place (R38, 2026-12-06: floor F57 deleted and drawn again, its
    /// four lone corners' plan points 723-726 were back before 727 with nothing changed).</summary>
    readonly Dictionary<Value, Value?> droppedPoints = [];

    /// <summary>The floor bays a delete of this save took out, each with the bay that followed it then and its plan points.
    /// ETABS takes a bay out only when it saves: a floor drawn again over the same plan points in the same session takes
    /// that bay back, label and all, in its place (R38, 2026-12-06: F57's bay 1 was back as bay 1).</summary>
    readonly Dictionary<Value, (Value? Next, List<Value> Points)> droppedBays = [];

    /// <summary>The floor bay this save's deletes took out over these plan points, put back in its place with the floors'
    /// bay numbers after it moved up one and its plan point numbers as they are now; its number, or null.</summary>
    int? RestoreDroppedFloorBay(List<Value> bays, List<Value> shells, IReadOnlyCollection<long> planPoints)
    {
        var points = List(BaysSection, PointNameList, "plan points");
        var found = droppedBays.FirstOrDefault(d => d.Value.Points.All(points.Contains)
            && d.Value.Points.Select(p => (long)points.IndexOf(p) + 1).ToHashSet().SetEquals(planPoints));
        if (found.Key is not { } bay) return null;
        var next = found.Value.Next;
        while (next is not null && !bays.Contains(next)) next = droppedBays.TryGetValue(next, out var d) ? d.Next : null;
        var index = next is null ? bays.Count : bays.IndexOf(next);
        var number = index + 1;
        foreach (var o in shells)
            if (o.Items![SOpening].Number == 0 && o.Items[SKind].Number != WallKind && o.Items[SBay].Number >= number) o.Items[SBay].Number++;
        var refs = bay.Items![5].Items!;
        for (var k = 0; k < refs.Count; k++) refs[k].Number = points.IndexOf(found.Value.Points[k]) + 1;
        bays.Insert(index, bay);
        droppedBays.Remove(bay);
        return number;
    }

    /// <summary>A plan point this save's deletes took out at (x, y, dz), put back in its place (before the point that
    /// followed it, or the first of those still in the list), with every plan point number after it moved up one; its
    /// number, or null when none was taken out there.</summary>
    int? RestoreDroppedPoint(List<Value> points, List<Value> joints, double x, double y, double dz)
    {
        if (PointAt(droppedPoints.Keys.ToList(), x, y, dz) is not { } point) return null;
        var next = droppedPoints[point];
        while (next is not null && !points.Contains(next)) next = droppedPoints.GetValueOrDefault(next);
        var index = next is null ? points.Count : points.IndexOf(next);
        var number = index + 1;
        var bayLists = Model.Section(BaysSection).Items!.Where((l, i) => l.Items is not null && i != LinkBaysAt).SelectMany(l => l.Items!).ToList(); // as DropOrphanPoints
        var bayRefs = bayLists.Where(b => Is(b, "LineBay", 1)).SelectMany(b => new[] { b.Field("PointI")!, b.Field("PointJ")! })
            .Concat(bayLists.Where(b => Is(b, "AreaBay", 1)).SelectMany(b => (b.Items![5].Items ?? []).Concat([b.Field("PanelPointI")!, b.Field("PanelPointJ")!])));
        foreach (var j in joints) if (j.Items![JNumber].Number >= number) j.Items[JNumber].Number++;
        foreach (var r in bayRefs) if (r.Number >= number) r.Number++;
        points.Insert(index, point);
        droppedPoints.Remove(point);
        return number;
    }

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

    /// <summary>The number the joints list a frame or area under, where an earlier delete of this save moved it up its own
    /// list: the joints' lists keep the numbers from before (R10, R11). Looked for under its new number, the second column of
    /// a deleted story was not found, and the joints below went on listing it, where ETABS 23.2 takes every one out (its own
    /// save STS2 of a story deleted above a design strip, 2026-12-23).</summary>
    readonly Dictionary<Value, int> listedAs = [];

    int ListedNumber(Value o, int number) => listedAs.GetValueOrDefault(o, number);

    /// <summary>Called before object <paramref name="number"/> leaves its list: keeps the numbers the joints list the later ones under.</summary>
    void KeepListedNumbers(List<Value> objects, int number)
    {
        for (var k = number; k < objects.Count; k++) listedAs.TryAdd(objects[k], k + 1);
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

    /// <summary>
    /// The joint numbers the design strips stand on (field 6 of each strip: places in the joint list). A strip's joints
    /// are numbered like a frame's: when a joint before them goes, theirs go down one, and a joint a strip stands on is no
    /// orphan. Before this, deleting a beam or a slab of SAFE 20.1's RC-PN (or anything that took a joint out) left the
    /// strips on the old numbers, and strips CSA5 to CSA10 no longer read back (every-option test, Ehab 2026-12-14). With them, the joints of ETABS's slab panels and support lines (2026-12-30).
    /// </summary>
    List<Value> StripJoints() =>
        Model.Section(ObjectsSection).Items is { Count: > StripList } items && items[StripList].Items is { } strips
            ? [.. strips.Where(s => s.Items is { Count: > 6 }).SelectMany(s => s.Items![6].Items ?? []), .. PanelJoints()]
            : [.. PanelJoints()];

    /// <summary>Takes joint <paramref name="number"/> out and renumbers every joint number after it, as R10 shows.</summary>
    void RemoveJoint(int number, List<Value> joints, List<Value> frames, List<Value> shells, List<Value> groups)
    {
        if (StripJoints().Any(v => v.Number == number))
            throw Refused($"removing joint {joints[number - 1].Items![JName].Text}, which a design strip, slab panel or support line stands on");
        // A load case's monitored joint (field 20) keeps pointing at the same joint: later numbers go down one (R39,
        // 2026-12-06: two joints of column C350 removed, the cases' monitored joint 527 became 525).
        var monitors = List(LoadsSection, LoadCaseList, "load cases").Where(c => c.Class == "LoadCase" && c.Items!.Count > 20)
            .SelectMany(c => c.Items![20].Items ?? []).Where(v => v.Class == "ControlDisplacement").Select(v => v.Field("Point")!).ToList();
        // The watched joint itself gone: the case watches none, 0 as every case that never had one (single changes, 2026-12-23).
        foreach (var p in monitors.Where(p => p.Number == number))
        {
            p.Number = 0;
            NotProvenInEtabs($"joint {joints[number - 1].Items![JName].Text}, which a load case watches, removed: the case now watches no joint");
        }
        foreach (var p in monitors) if (p.Number > number) p.Number--;
        // A joint a link stands on does not go; the links' joints move up with the others below (tonight's E2: CPM-K1's
        // 32 and 33 became 31 and 32 when joint 31 went).
        if (LinkJoints().Any(v => v.Number == number)) throw Refused($"removing joint {joints[number - 1].Items![JName].Text}, which a link or a strain gauge stands on");
        RenumberTendonJoints(joints, number);
        orphanPoints.Add((int)joints[number - 1].Items![JNumber].Number);
        TargetsLeaveJoint($"joint {joints[number - 1].Items![JName].Text} removed", number);
        joints.RemoveAt(number - 1);
        RenumberLoadOwners(joints, number);
        // A link's joints are numbered as a frame's (tonight's E3, 2026-12-14: joints after CPM-K4's went down two, and
        // so did the strips' and the links').
        foreach (var r in frames.SelectMany(o => o.Items![FJoints].Items ?? []).Concat(shells.SelectMany(a => a.Items![SJoints].Items ?? [])).Concat(StripJoints()).Concat(LinkJoints()))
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

    /// <summary>Where a load record keeps the number of the object it is on (its place in the joint, frame or area list).</summary>
    static readonly Dictionary<string, int> LoadOwner = new(StringComparer.Ordinal)
        { ["JointForceLoad"] = 1, ["TemperatureLoad"] = 1, ["FrameDistributedLoad"] = 2, ["FrameConcentratedLoad"] = 2, ["ShellUniformLoad"] = 2 };

    /// <summary>SAFE's loads name the object they are on by its number, so an object after the one deleted has its loads'
    /// number go down one with its own. They kept the old number, that of the next object (floor F1 deleted from SAFE 20.1's
    /// RC-PN: the loads of the 16 other floors, real-file fault hunt 2026-12-23). A 0 (SAFE 22.7 has them) stays.</summary>
    void RenumberLoadOwners(List<Value> objects, int number)
    {
        if (!IsSafe20 && !IsSafe227) return;
        foreach (var load in objects.Skip(number - 1).SelectMany(o => o.Items ?? []).SelectMany(f => f.Items ?? []))
            if (load.Class is { } c && LoadOwner.TryGetValue(c, out var at) && load.Items is { } f && f.Count > at && f[at].Number > number) f[at].Number--;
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
