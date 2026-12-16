using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

public sealed partial class EdbEdits
{
    /// <summary>A flat floor's corner that nothing else uses moved to a place of its own, as ETABS 23.2 saved FS14
    /// (FINALSAVES, 2026-12-16: a new floor's corner at 26000,0 moved +1000 X with Edit > Move). The corner's joint keeps
    /// its record and goes onto a new plan point (appended, the Engine's name), its X and Y with it; the floor's bay takes the
    /// new point; the old plan point goes when nothing holds it any more (FS14: point 11 left the list, the points after it
    /// moved up one). The floor's edges, tributary areas, area, perimeter, centre and polar moment follow, as for G01r's
    /// reshape. A corner joint with anything else on it, a bay other stories use, or a place another plan point holds is refused.</summary>
    public void MoveLoneFloorCorner(string area, int corner, double x, double y, string? pointName)
    {
        if (IsSafe20) throw Refused($"moving floor {area}'s corner in SAFE 20.1's file; ETABS 23.2's own save (FS14) is the one known");
        var joints = List(ObjectsSection, JointList, "joints");
        var shells = List(ObjectsSection, ShellList, "areas");
        var points = List(BaysSection, PointNameList, "plan points");
        var shell = Find(shells, SName, area, "area", "Shell", ShellFormat);
        var f = shell.Items!;
        if (f[SKind].Number != FloorKind || f[SNumPoints].Number != 4 || f[SOpening].Number != 0) throw Refused($"moving a corner of area {area}, which is not a floor of four corners");
        var slots = f[SJoints].Items!;
        var joint = joints[(int)slots[corner].Number - 1];
        var t = joint.Items!;
        var (types, numbers) = Connections(joint);
        var number = shells.IndexOf(shell) + 1;
        if (t[JConnected].Number != 1 || types.Items is not [{ Number: AreaObject }] || numbers.Items is not [var only] || only.Number != number)
            throw Refused($"moving floor {area}'s corner {t[JName].Text}, which other objects use too; FS14 moved a corner of the floor's own");
        if (PointAt(points, x, y) is not null) throw Refused($"moving floor {area}'s corner onto plan point at ({N(x)}, {N(y)}), which is there already; FS14 shows a new one");
        var bays = FloorBays();
        var bayNumber = f[SBay].Number;
        if (!Is(bays[(int)bayNumber - 1], "AreaBay", 1) || bays[(int)bayNumber - 1].Items![5].Items is not { Count: 4 } bayPoints) throw NoTemplate("a four-point floor bay");
        if (shells.Any(o => o != shell && o.Items![SBayList].Number == f[SBayList].Number && o.Items[SBay].Number == bayNumber))
            throw Refused($"moving floor {area}'s corner: its bay is used by other stories; FS14's floor was on one");

        var old = (int)t[JNumber].Number;
        NewPointName = pointName;
        var point = AppendPoint(points, x, y, PointName(points));
        NewPointName = null;
        t[JNumber].Number = point;
        foreach (var (i, v) in new[] { (JX, x), (JY, y), (JX2, x), (JY2, y) }) SetDouble(t[i], v);
        bayPoints[corner].Number = point;
        FloorShape(f, joints);
        orphanPoints.Add(old);
        DropOrphanPoints(joints);
        Changed();
    }

    /// <summary>A flat four-corner floor's edges, tributary areas, area, perimeter, centre and polar moment from its
    /// corner joints (G01r and FS14).</summary>
    void FloorShape(List<Value> f, List<Value> joints)
    {
        var slots = f[SJoints].Items!;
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
    }
}
