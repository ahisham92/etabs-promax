using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

public sealed partial class EdbEdits
{
    /// <summary>An area's spandrel label, its place in the list of labels from 1 (X03: 0 to 2 with CPM-SP1 the second).</summary>
    const int WallSpandrelLabel = 36;

    /// <summary>Draw > Reshape Object on a wall's end: its bottom and top corners dragged together to a place of their own,
    /// as ETABS 23.2 saved X04 of FINALSAVES3 (2026-12-22: wall 272, W54 on ROOF-TOC of Ahmed's run copy, end
    /// -20.33,156.79 to -24.92,154.04). A new plan point (not selected) and two new joints on it, the bottom one first
    /// (names 4788 and 4789 after 4787; the top one with a joint's flags 1 1 0 ..., the bottom one 0 1 0 ...); the wall
    /// moves to a new wall bay at the end of the list, not selected, under the lowest free W label or
    /// <see cref="NewLabel"/>; its corners, edges, local axes, tributary areas, area, perimeter, centre and polar moment
    /// follow and the rest of its record stays. An old corner joint something else uses stays with one connection fewer
    /// (X04's bottom one), one nothing uses goes (X04's top one), and so do a bay and a plan point left with nothing
    /// (G03, R11). A pier of this wall alone takes its section with it (WallSection: centre, extent, turn, length and
    /// thickness; X04's W5); one of several walls and a wall with a spandrel label are refused, as their sections are not
    /// seen. End 0 is the wall's first bottom corner, 1 its second. A sloping wall, one standing on the base, a
    /// place another plan point holds, and a corner that goes with a restraint on it are refused: no save shows them.
    /// Returns the bay's label.</summary>
    public string ReshapeWallEnd(string area, int end, double x, double y, string? pointName)
    {
        if (IsSafe20) throw Refused($"reshaping wall {area} in SAFE 20.1's file; ETABS 23.2's own save (X04) is the one known");
        var joints = List(ObjectsSection, JointList, "joints");
        var frames = List(ObjectsSection, FrameList, "frames");
        var shells = List(ObjectsSection, ShellList, "areas");
        var points = List(BaysSection, PointNameList, "plan points");
        var shell = Find(shells, SName, area, "area", "Shell", ShellFormat);
        var f = shell.Items!;
        if (f[SKind].Number != WallKind || f[SBayList].Number != WallBayKind || f[SNumPoints].Number != 4 || f[SOpening].Number != 0) throw Refused($"reshaping area {area}, which is not a wall of four corners");
        var slots = f[SJoints].Items!;
        var c = slots.Take(4).Select(s => joints[(int)s.Number - 1]).ToArray();
        double X(int k) => c[k].Items![JX].Double; double Y(int k) => c[k].Items![JY].Double; double Z(int k) => c[k].Items![JZ].Double; long Story(int k) => c[k].Items![JStory].Number;
        if (c[0].Items![JNumber].Number != c[3].Items![JNumber].Number || c[1].Items![JNumber].Number != c[2].Items![JNumber].Number || Story(0) != Story(1) || Story(2) != Story(3) || Story(2) != Story(0) - 1
            || f[SAxes].Items is not { Count: 9 } axes || axes[7].Double != 1)
            throw Refused($"reshaping wall {area}, whose corners are not bottom, bottom, top, top in one upright rectangle of one story");
        if (Story(0) == Stories().Count) throw Refused($"reshaping wall {area}, which stands on the base; X04's wall stood on a story, and what ETABS puts under a new base corner is not seen");
        if (PointAt(points, x, y) is not null) throw Refused($"reshaping wall {area}'s end onto plan point at ({N(x)}, {N(y)}), which is there already; X04 shows a new one");
        var number = shells.IndexOf(shell) + 1;
        var moving = end == 0 ? new[] { 0, 3 } : [1, 2];
        var used = shells.Where(o => o != shell).SelectMany(o => o.Items![SJoints].Items ?? []).Concat(frames.SelectMany(o => o.Items![FJoints].Items ?? [])).Concat(StripJoints()).Concat(LinkJoints()).Select(v => (int)v.Number).ToHashSet();
        var leaving = moving.Select(k => c[k]).ToList();
        foreach (var j in leaving.Where(j => !used.Contains(joints.IndexOf(j) + 1)))
            if (j.Items![JRestraint].Class is not null || j.Items[JForces].Items is not null) throw Refused($"reshaping wall {area}, whose corner {j.Items[JName].Text} holds a restraint or a load and nothing else stands on it");

        if (f[WallSpandrelLabel].Number != 0) throw Refused($"reshaping wall {area}, which has a spandrel label; X04's wall had a pier label only");
        var piers = Enumerable.Range(1, Model.SectionCount).SelectMany(n => Model.Section(n).All("WallSection")).Where(w => w.Items?.ElementAtOrDefault(10)?.Items?.Any(v => v.Number == number) == true).ToList();
        if (piers.Count > 1 || piers.Any(w => w.Format != 3 || w.Items![10].Items!.Count != 1 || w.Items[21].Items is not { Count: 9 } || Enumerable.Range(12, 6).Concat([22, 23]).Any(k => w.Items[k].Items is not { Count: 2 })))
            throw Refused($"reshaping wall {area}, whose pier has other walls too; X04's pier was that wall alone");

        NewPointName = pointName;
        var (bottom, top) = (AddJoint(x, y, Z(moving[0])), AddJoint(x, y, Z(moving[1])));
        NewPointName = null;
        var fresh = new[] { bottom, top }.Select(n => Find(joints, JName, n, "joint", "Joint", 8)).ToArray();
        var point = fresh[0].Items![JNumber].Number;
        points[(int)point - 1].Field("Selected")!.Number = 0;
        for (var k = 0; k < 2; k++)
        {
            var like = joints.Except(fresh).Select(Connections).First(l => l.Types.Items is { Count: > 0 } && l.Numbers.Items is { Count: > 0 });
            var (types, numbers) = Connections(fresh[k]);
            var (type, id) = (Fresh(like.Types.Items![0]), Fresh(like.Numbers.Items![0]));
            (type.Number, id.Number) = (AreaObject, number);
            (types.Items, numbers.Items) = ([type], [id]);
            var j = fresh[k].Items!;
            j[JConnected].Number = 1;
            j[JUserJoint].Number = 0;
            if (j[20].Items is not { Count: 10 } flags) throw NoTemplate("a joint's flags");
            for (var n = 0; n < 10; n++) flags[n].Number = n == 1 || n == 0 && k == 1 ? 1 : 0;
            c[moving[k]] = fresh[k];
            slots[moving[k]].Number = joints.IndexOf(fresh[k]) + 1;
        }

        // Its other end's joints turn field 20's flags 2 to 9 to 1, as under a new wall (AddWall).
        foreach (var k in Enumerable.Range(0, 4).Except(moving))
            if (c[k].Items![20].Items is { Count: 10 } kept) for (var n = 2; n < 10; n++) kept[n].Number = 1;

        // The wall's bay: a new one at the end, its old one gone when no other wall stands on it.
        var bays = Model.Section(BaysSection).Items![WallBayList].Items ?? throw NoTemplate("the wall bays");
        var bay = (int)f[SBay].Number;
        var old = bays[bay - 1];
        if (!Is(old, "AreaBay", 1) || old.Items![5].Items is not { Count: 4 }) throw NoTemplate($"wall {area}'s bay");
        var made = Fresh(old);
        bool Wall(Value s) => s.Items![SBayList].Number == WallBayKind && s.Items[SKind].Number is WallKind or 2;
        var alone = !shells.Any(o => o != shell && Wall(o) && o.Items![SBay].Number == bay);
        // A wall alone on its bay may keep its label (the Engine's): the old bay goes.
        var label = alone && NewLabel == old.Items[1].Text ? old.Items[1].Text : BayLabel(bays, "W");
        NewLabel = null;
        SetText(made.Items![1], label);
        foreach (var k in moving) made.Items[5].Items![k].Number = point;
        made.Field(end == 0 ? "PanelPointI" : "PanelPointJ")!.Number = point;
        made.Field("Selected")!.Number = 0;
        bays.Add(made);
        if (alone)
        {
            bays.RemoveAt(bay - 1);
            foreach (var o in shells) if (o != shell && Wall(o) && o.Items![SBay].Number > bay) o.Items[SBay].Number--;
        }
        f[SBay].Number = bays.Count;

        var edges = f[SCurves].Items ?? throw NoTemplate("the edges of a wall");
        for (var e = 0; e < 4; e++) StraightCurve(edges[e], X(e), Y(e), Z(e), X((e + 1) % 4), Y((e + 1) % 4), Z((e + 1) % 4));
        var length = Math.Sqrt((X(1) - X(0)) * (X(1) - X(0)) + (Y(1) - Y(0)) * (Y(1) - Y(0)));
        double cx = (X(1) - X(0)) / length, cy = (Y(1) - Y(0)) / length;
        double[] turned = [cx, 0, cy, cy, 0, 0 - cx, 0, 1, cx * 0 - cy * 0];
        for (var k = 0; k < 9; k++) SetDouble(axes[k], turned[k]);
        var plane = Enumerable.Range(0, 4).Select(k => (X: (X(k) - X(0)) * cx + (Y(k) - Y(0)) * cy, Y: Z(k) - Z(0))).ToArray();
        var shape = Polygon(plane);
        var tributary = Tributary(plane);
        for (var e = 0; e < 4; e++) SetDouble(f[STributary].Items![e], tributary[e]);
        SetDouble(f[SArea], shape.Area);
        SetDouble(f[SPerimeter], shape.Perimeter);
        SetDouble(f[SCentreX], (X(0) + X(1)) / 2);
        SetDouble(f[SCentreY], (Y(0) + Y(1)) / 2);
        SetDouble(f[SPolar], shape.Polar);

        foreach (var w in piers)
        {
            var p = w.Items!;
            SetText(p[0], Guid.NewGuid().ToString("D"));
            void Both(int k, double v) { SetDouble(p[k].Items![0], v); SetDouble(p[k].Items![1], v); }
            Both(12, (X(0) + X(1)) / 2); Both(13, (Y(0) + Y(1)) / 2);
            Both(14, Math.Max(X(0), X(1))); Both(15, Math.Min(X(0), X(1)));
            Both(16, Math.Max(Y(0), Y(1))); Both(17, Math.Min(Y(0), Y(1)));
            var turn = Math.Atan2(Y(1) - Y(0), X(1) - X(0)) * 180 / Math.PI;
            if (turn > 90) turn -= 180; else if (turn <= -90) turn += 180;
            SetDouble(p[20], turn);
            var (cos, sin) = turn == 90 ? (0.0, 1.0) : (Math.Abs(cx), cx < 0 ? -cy : cy);
            double[] frame = [0, cos, -sin, 0, sin, cos, 1, 0, 0];
            for (var k = 0; k < 9; k++) SetDouble(p[21].Items![k], frame[k]);
            Both(22, length);
        }

        // The corners it left: one still used stays, one connection fewer; one nothing uses goes, with its plan point.
        var groups = Model.Section(GroupsSection).All("Group").Where(g => g.Field("IsAll")?.Number == 0).ToList();
        foreach (var j in leaving.Where(j => used.Contains(joints.IndexOf(j) + 1))) DisconnectIfListed(j, AreaObject, number);
        foreach (var at in leaving.Select(j => joints.IndexOf(j) + 1).Where(n => !used.Contains(n)).OrderByDescending(n => n)) RemoveJoint(at, joints, frames, shells, groups);
        DropOrphanPoints(joints);
        Changed();
        return label;
    }
}
