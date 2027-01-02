using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

public sealed partial class EdbEdits
{
    /// <summary>One story's joint moved in plan with what meets there, as ETABS 23.2 Ultimate saved G02b (2026-12-14: wall
    /// W1's top corner at 6000,12000 on Story2 moved +500 X, where beams B5, B6, B10 and column C6 met). The joint keeps its
    /// record and goes onto a new plan point; each beam on it moves onto a new beam bay (a copy of its own with the plan
    /// point changed, the lowest free B label or the one given, not selected), its old bay kept for the other stories; a
    /// column whose top it is becomes a brace on a new brace bay from the old point to the new one (lowest free D, the
    /// column bay kept); each frame's curve end, length and local axes follow, with the curve's flags 8 and 9 at 0; a wall
    /// whose top corner it is keeps its shell and its bay, which takes the new point, a new GUID and the label given (ETABS
    /// gave the next free W), unselected; the wall's edges, tributary areas, area, perimeter, centre and polar moment follow.
    /// Anything else on the joint (a floor, a link, a column above, a brace, a sloping beam) is refused, and so is a bay that
    /// no other story uses (G02b's bays were all shared but the wall's).</summary>
    public void MoveStoryJoint(string joint, double x, double y, string? pointName, IReadOnlyDictionary<string, string>? newLabels = null, string? wallLabel = null)
    {
        if (IsSafe20) throw Refused($"moving joint {joint} with its objects in SAFE 20.1's file; ETABS 23.2's own save (G02b) is the one known");
        var joints = List(ObjectsSection, JointList, "joints");
        var frames = List(ObjectsSection, FrameList, "frames");
        var shells = List(ObjectsSection, ShellList, "areas");
        var points = List(BaysSection, PointNameList, "plan points");
        var moving = Find(joints, JName, joint, "joint", "Joint", 8);
        var id = joints.IndexOf(moving) + 1;
        var t = moving.Items!;
        var oldPoint = (int)t[JNumber].Number;
        if (PointAt(points, x, y) is not null) throw Refused($"moving joint {joint} onto a plan point used already; G02b shows a new one");
        var (types, _) = Connections(moving);
        if (types.Items?.Any(v => v.Number is not (FrameObject or AreaObject)) == true) throw Refused($"moving joint {joint}, which has a link or other object on it");

        var mineFrames = frames.Where(f => f.Items![FJoints].Items?.Any(v => v.Number == id) == true).ToList();
        var mineShells = shells.Where(s => s.Items![SJoints].Items?.Any(v => v.Number == id) == true).ToList();
        var beamBays = Bays();
        var columnBays = List(BaysSection, ColumnBayList, "column bays");
        foreach (var f in mineFrames)
        {
            var g = f.Items!;
            var name = g[FName].Text;
            var ends = g[FJoints].Items!;
            var at = ends[1].Number == id ? 1 : 0;
            var others = frames.Where(o => o != f && o.Items![FKind].Number == g[FKind].Number && o.Field("Kind2")?.Number == f.Field("Kind2")?.Number && o.Items[FBay].Number == g[FBay].Number);
            if (g[FKind].Number == BeamKind)
            {
                if (!SamePlace(joints[(int)ends[1 - at].Number - 1].Items![JZ].Double, t[JZ].Double)) throw Refused($"moving joint {joint}, the end of sloping beam {name}");
            }
            else if (g[FKind].Number == ColumnKind)
            {
                if (at != 1 || f.Field("Kind2")?.Number is not (null or ColumnBayList)) throw Refused($"moving joint {joint}, the foot of column {name}; G02b moved a column's top");
            }
            else throw Refused($"moving joint {joint}, which frame {name} (neither beam nor column) uses");
            if (!others.Any()) throw Refused($"moving joint {joint}: frame {name}'s bay is used by no other story; G02b shows only shared bays");
        }
        foreach (var s in mineShells)
        {
            var f = s.Items!;
            if (f[SKind].Number != WallKind || f[SBayList].Number != WallBayKind || f[SNumPoints].Number != 4) throw Refused($"moving joint {joint}, a corner of area {f[SName].Text} that is not a wall");
            var bay = Model.Section(BaysSection).Items![WallBayList].Items![(int)f[SBay].Number - 1];
            var slot = f[SJoints].Items!.FindIndex(v => v.Number == id);
            if (bay.Items![6].Items is not { Count: 4 } offsets || offsets[slot].Number != 0) throw Refused($"moving joint {joint}, a bottom corner of wall {f[SName].Text}; G02b moved a top one");
            if (shells.Any(o => o != s && o.Items![SBayList].Number == WallBayKind && o.Items[SBay].Number == f[SBay].Number)) throw Refused($"moving joint {joint}, a corner of wall {f[SName].Text} whose bay other stories use");
        }

        var point = AppendPoint(points, x, y, pointName is { Length: > 0 } ? pointName : PointName(points));
        t[JNumber].Number = point;
        foreach (var (i, v) in new[] { (JX, x), (JY, y), (JX2, x), (JY2, y) }) SetDouble(t[i], v);

        foreach (var f in mineFrames)
        {
            var g = f.Items!;
            var name = g[FName].Text;
            var at = g[FJoints].Items![1].Number == id ? 1 : 0;
            var curve = g[FCurve].Items!;
            SetDouble(curve[4].Items![at], x);
            SetDouble(curve[5].Items![at], y);
            if (curve[8].Items is { Count: >= 1 } c8) SetDouble(c8[0], 0);
            if (curve[9].Items is { Count: >= 2 } c9) SetDouble(c9[1], 0);
            double xi = curve[4].Items![0].Double, yi = curve[5].Items![0].Double, zi = curve[6].Items![0].Double;
            double xj = curve[4].Items![1].Double, yj = curve[5].Items![1].Double, zj = curve[6].Items![1].Double;
            var length = Math.Sqrt((xj - xi) * (xj - xi) + (yj - yi) * (yj - yi) + (zj - zi) * (zj - zi));
            SetDouble(g[FLength], length);
            if (g[FKind].Number == BeamKind)
            {
                var bay = Fresh(beamBays[(int)g[FBay].Number - 1]);
                SetText(bay.Items![1], newLabels?.GetValueOrDefault(name) is { Length: > 0 } l ? l : BayLabel(beamBays, "B"));
                bay.Items[4 + at].Number = point;
                if (bay.Field("Selected") is { } sel) sel.Number = 0;
                beamBays.Add(bay);
                g[FBay].Number = beamBays.Count;
                BeamAxes(g[FAxes], (xj - xi) / length, (yj - yi) / length);
                continue;
            }
            // The column's top moved off its plan place: a brace (G02b: C6 -> D1, its column bay kept for Story1).
            var bayList = Model.Section(BaysSection).Items![BraceBayList];
            if (bayList.Kind is Kind.List or Kind.ListNoFlag && bayList.Items is null) bayList.Items = [];
            var braceBays = List(BaysSection, BraceBayList, "brace bays");
            var brace = Fresh(columnBays[(int)g[FBay].Number - 1]);
            SetText(brace.Items![1], newLabels?.GetValueOrDefault(name) is { Length: > 0 } bl ? bl : BayLabel(braceBays, "D"));
            brace.Items[5].Number = point;
            if (brace.Field("Selected") is { } bs) bs.Number = 0;
            braceBays.Add(brace);
            g[FBay].Number = braceBays.Count;
            g[FKind].Number = BraceKind;
            if (f.Field("Kind2") is { } kind2) kind2.Number = BraceBayList;
            if (g[FAxes].Items is not { Count: 9 } ax) throw NoTemplate("a column's local axes");
            var a = new[] { (xj - xi) / length, (yj - yi) / length, (zj - zi) / length };
            var hn = Math.Sqrt(a[0] * a[0] + a[1] * a[1]);
            var h = Math.Sqrt((xj - xi) * (xj - xi) + (yj - yi) * (yj - yi));
            var b = new[] { -((xj - xi) / h) * a[2], -((yj - yi) / h) * a[2], hn };
            var c = new[] { a[1] / hn, -(a[0] / hn), 0.0 };
            for (var r = 0; r < 3; r++) { SetDouble(ax[3 * r], a[r] + 0.0); SetDouble(ax[3 * r + 1], b[r] + 0.0); SetDouble(ax[3 * r + 2], c[r] + 0.0); }
            if (g[FMadeByCoordinates].Items is { Count: > 0 } flags) flags[0].Number = 0;
        }

        foreach (var s in mineShells)
        {
            var f = s.Items!;
            var walls = Model.Section(BaysSection).Items![WallBayList].Items!;
            var bay = walls[(int)f[SBay].Number - 1];
            var slots = f[SJoints].Items!;
            var slot = slots.FindIndex(v => v.Number == id);
            bay.Items![5].Items![slot].Number = point;
            SetText(bay.Items[0], Guid.NewGuid().ToString("D"));
            SetText(bay.Items[1], wallLabel is { Length: > 0 } wl ? wl : BayLabel(walls, "W"));
            if (bay.Field("Selected") is { } sel) sel.Number = 0;
            var edges = f[SCurves].Items ?? throw NoTemplate("the edges of a wall");
            SetDouble(edges[slot].Items![4].Items![0], x); SetDouble(edges[slot].Items![5].Items![0], y);
            var before = (slot + 3) % 4;
            SetDouble(edges[before].Items![4].Items![1], x); SetDouble(edges[before].Items![5].Items![1], y);
            // The wall's own plane: along its bottom edge from the first corner, and up.
            var c = slots.Take(4).Select(v => joints[(int)v.Number - 1].Items!).Select(j => (X: j[JX].Double, Y: j[JY].Double, Z: j[JZ].Double)).ToArray();
            var length = Math.Sqrt((c[1].X - c[0].X) * (c[1].X - c[0].X) + (c[1].Y - c[0].Y) * (c[1].Y - c[0].Y));
            double cx = (c[1].X - c[0].X) / length, cy = (c[1].Y - c[0].Y) / length;
            if (c.Any(p => Math.Abs(-(p.X - c[0].X) * cy + (p.Y - c[0].Y) * cx) > 1e-9 * Math.Max(1, length))) throw Refused($"moving joint {joint} out of wall {f[SName].Text}'s plane");
            var plane = c.Select(p => (X: (p.X - c[0].X) * cx + (p.Y - c[0].Y) * cy, Y: p.Z - c[0].Z)).ToArray();
            var shape = Polygon(plane);
            var tributary = Tributary(plane);
            for (var e = 0; e < 4; e++) SetDouble(f[STributary].Items![e], tributary[e]);
            SetDouble(f[SArea], shape.Area);
            SetDouble(f[SPerimeter], shape.Perimeter);
            // The centre: the area's centroid in plan (G02b: 3126.67 on the trapezoid; a rectangle's is its bottom's middle).
            SetDouble(f[SCentreX], c[0].X + shape.X * cx);
            SetDouble(f[SCentreY], c[0].Y + shape.X * cy);
            SetDouble(f[SPolar], shape.Polar);
        }
        Changed();
    }
}
