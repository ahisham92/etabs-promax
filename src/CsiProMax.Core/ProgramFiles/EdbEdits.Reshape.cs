using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

public sealed partial class EdbEdits
{
    /// <summary>Draw > Reshape Object on a flat floor: one corner dragged to a place of its own, as ETABS 23.2 Ultimate saved
    /// G01r (2026-12-14: F1's corner at 6000,0 to 7000,0). A new plan point and a new joint (the old corner joint's copy:
    /// one object connected, flags 1 1 0..., its object list the floor alone); the old joint keeps its place for the objects still on
    /// it, one connection fewer (its lists keep their numbers, as ETABS leaves them); the floor's corner, bay corner,
    /// edges, tributary areas, area, perimeter, centre and polar moment follow. A corner left with nothing on it is refused.</summary>
    public void ReshapeFloorCorner(string area, int corner, double x, double y, string? pointName)
    {
        var joints = List(ObjectsSection, JointList, "joints");
        var shells = List(ObjectsSection, ShellList, "areas");
        var points = List(BaysSection, PointNameList, "plan points");
        var shell = Find(shells, SName, area, "area", "Shell", ShellFormat);
        var f = shell.Items!;
        if (f[SKind].Number != FloorKind || f[SNumPoints].Number != 4) throw Refused($"reshaping area {area}, which is not a floor of four corners");
        var slots = f[SJoints].Items!;
        var old = joints[(int)slots[corner].Number - 1];
        if (old.Items![JConnected].Number < 2) throw Refused($"reshaping floor {area}'s corner {old.Items[JName].Text}, which nothing else uses; ETABS's own reshape of such a corner is not seen");
        if (PointAt(points, x, y) is not null) throw Refused($"reshaping floor {area}'s corner onto plan point at ({N(x)}, {N(y)}), which is there already; G01r shows a new one");
        var bays = FloorBays();
        var bay = bays[(int)f[SBay].Number - 1];
        if (!Is(bay, "AreaBay", 1) || bay.Items![5].Items is not { Count: 4 } bayPoints) throw NoTemplate("a four-point floor bay");

        NewPointName = pointName;
        var point = AppendPoint(points, x, y, PointName(points));
        NewPointName = null;
        var joint = Fresh(old);
        var j = joint.Items!;
        SetText(j[JName], FirstFreeNumber(joints, JName));
        j[JNumber].Number = point;
        foreach (var (i, v) in new[] { (JX, x), (JY, y), (JX2, x), (JY2, y) }) SetDouble(j[i], v);
        j[JConnected].Number = 1;
        if (j[20].Items is { Count: 10 } flags) for (var k = 0; k < 10; k++) flags[k].Number = k < 2 ? 1 : 0;
        // The joints' object lists (Connections): the floor leaves the old corner's and is the new one's only object.
        var number = shells.IndexOf(shell) + 1;
        var (oldTypes, oldNumbers) = Connections(old);
        var at = Enumerable.Range(0, oldTypes.Items!.Count).FirstOrDefault(i => oldTypes.Items[i].Number == AreaObject && oldNumbers.Items![i].Number == number, -1);
        if (at < 0) throw Refused($"reshaping floor {area}: its corner joint {old.Items[JName].Text} does not list it");
        var (types, numbers) = Connections(joint);
        types.Items = [types.Items![at]];
        numbers.Items = [numbers.Items![at]];
        oldTypes.Items.RemoveAt(at);
        oldNumbers.Items!.RemoveAt(at);
        joints.Add(joint);
        old.Items[JConnected].Number--;
        slots[corner].Number = joints.Count;
        bayPoints[corner].Number = point;

        var pts = slots.Take(4).Select(s => joints[(int)s.Number - 1].Items!).Select(c => (X: c[JX].Double, Y: c[JY].Double)).ToArray();
        var z = joints[(int)slots[0].Number - 1].Items![JZ].Double;
        var edges = f[SCurves].Items ?? throw NoTemplate("the edges of a floor");
        for (var e = 0; e < 4; e++) StraightCurve(edges[e], pts[e].X, pts[e].Y, z, pts[(e + 1) % 4].X, pts[(e + 1) % 4].Y, z);
        var (ox, oy) = pts[0];
        var local = pts.Select(p => (X: p.X - ox, Y: p.Y - oy)).ToArray();
        var shape = Polygon(local);
        var tributary = Tributary(local).Select(Math.Abs).ToArray();
        for (var e = 0; e < 4; e++) SetDouble(f[STributary].Items![e], tributary[e]);
        SetDouble(f[SArea], Math.Abs(shape.Area));
        SetDouble(f[SPerimeter], shape.Perimeter);
        SetDouble(f[SCentreX], shape.X + ox);
        SetDouble(f[SCentreY], shape.Y + oy);
        SetDouble(f[SPolar], Math.Abs(shape.Polar));
        Changed();
    }
}
