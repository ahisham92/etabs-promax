using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Draw > Auto Draw Cladding: an upright null area of section None between two plan points, from the level below up to
/// the story, as ETABS 23.2 saved eighteen of them in E1 of pc-captures/tonight (2026-12-14, Use Floors on 00-base:
/// AREA "A1" AREA 4 "9" "9" "6" "6" 1 0 0 1). The bay goes into the null-area bay list labelled A, with the points
/// p p q q and stories below 1 0 0 1 and no panel points; the shell is a wall's (Kind 1) with BayList 4, no opening, no
/// section in either place, the new-area flag 7, no slab design record, and its joints bottom p, top p, top q, bottom q
/// with an edge from each to the next. Its local axes are those of a wall drawn from q to p (shell "2" of E1, p at x 12000
/// and q at 6000: axis 1 +X, 2 up, 3 = 1 x 2 = -Y), its centre the bottom edge's middle, its area,
/// perimeter, polar moment and corner shares in its own plane. The corner joints only get the area in their lists of
/// connected objects (E1's joints 12, 18, 24 and 27 changed nothing else).
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>Whether an area's points and stories below are a cladding panel's: p p q q, 1 0 0 1.</summary>
    public static bool IsCladding(IReadOnlyList<string> points, IReadOnlyList<int> below) =>
        points.Count == 4 && below.Count == 4 && points[0] == points[1] && points[2] == points[3] && points[0] != points[2]
        && below[0] == 1 && below[1] == 0 && below[2] == 0 && below[3] == 1;

    /// <summary>Adds a cladding panel on four joints: bottom p, top p, top q, bottom q.</summary>
    /// <returns>The area's name.</returns>
    public string AddCladding(IReadOnlyList<string> jointNames, string? name = null)
    {
        if (jointNames.Count != 4) throw Refused($"a cladding panel of {jointNames.Count} joints");
        if (IsSafe20) throw Refused("a cladding panel in a SAFE file");
        var joints = List(ObjectsSection, JointList, "joints");
        var shells = List(ObjectsSection, ShellList, "areas");
        var corners = jointNames.Select(n => Find(joints, JName, n, "joint", "Joint", 8)).ToList();
        if (corners.Distinct().Count() != 4) throw Refused("a cladding panel with a joint twice");
        var c = corners.Select(j => (Point: j.Items![JNumber].Number, Story: j.Items[JStory].Number, X: j.Items[JX].Double, Y: j.Items[JY].Double, Z: j.Items[JZ].Double)).ToArray();
        bool Level(int a, int b) => Math.Abs(c[a].Z - c[b].Z) <= 1e-9 * Math.Max(1, Math.Abs(c[a].Z));
        if (c[0].Point != c[1].Point || c[2].Point != c[3].Point || c[0].Point == c[2].Point || c[1].Story != c[2].Story || c[0].Story != c[3].Story
            || c[0].Story != c[1].Story + 1 || !Level(0, 3) || !Level(1, 2) || c[1].Z <= c[0].Z)
            throw Refused("a cladding panel whose joints are not bottom p, top p, top q, bottom q from one level to the next");
        foreach (var j in corners)
            if (Connections(j).Types.Items is null)
            {
                var like = joints.Concat(ShapesList(ObjectsSection, JointList)).Select(Connections).FirstOrDefault(x => x.Types.Items is { Count: > 0 } && x.Numbers.Items is { Count: > 0 });
                if (like.Types is null) throw NoTemplate("a joint with something connected");
                var (types, numbers) = Connections(j);
                types.Items = []; numbers.Items = [];
                lonely.Add((j, like.Types.Items![0], like.Numbers.Items![0]));
                j.Items![JUserJoint].Number = 0;
            }
        name ??= FirstFreeNumber(shells, SName);
        Unique(shells, SName, name, "area");
        bool Floor(Value s) => Is(s, "Shell", 30) && s.Items![SKind].Number == FloorKind && s.Items[SNumPoints].Number == 4;
        var template = shells.LastOrDefault(Floor) ?? ShapesList(ObjectsSection, ShellList).LastOrDefault(Floor) ?? throw NoTemplate("a four-joint floor"); // its slab design record is not kept

        var bays = Model.Section(BaysSection).Items![NullAreaBayList];
        bays.Items ??= [];
        // A panel on the same edge a story up or down stands on the same bay and keeps its label (E1: 11 bays, A1 to
        // A11, for 18 panels; A1 on Story1 and Story2).
        var shared = bays.Items.FindIndex(x => Is(x, "AreaBay", 1) && x.Items![5].Items is [var p0, var p1, var p2, var p3] && x.Items[6].Items is [var d0, var d1, var d2, var d3]
            && p0.Number == c[0].Point && p1.Number == c[0].Point && p2.Number == c[2].Point && p3.Number == c[2].Point
            && d0.Number == 1 && d1.Number == 0 && d2.Number == 0 && d3.Number == 1);
        if (shared >= 0)
        {
            var label = bays.Items[shared].Items![1].Text;
            if (NewLabel is { Length: > 0 } asked && asked != label) throw Refused($"label {asked} on null-area bay {label}");
            NewLabel = null;
        }
        else
        {
            var bay = Blank("AreaBay", 1);
            var b = bay.Items!;
            SetText(b[0], Guid.NewGuid().ToString("D"));
            SetText(b[1], BayLabel(bays.Items, "A"));
            b[2].Number = 1;
            bay.Field("Selected")!.Number = 1;
            bay.Field("NumPoints")!.Number = 4;
            b[5].Items = new[] { c[0].Point, c[0].Point, c[2].Point, c[2].Point }.Select(n => new Value { Kind = Kind.Int32, Number = n }).ToList();
            b[6].Items = new long[] { 1, 0, 0, 1 }.Select(n => new Value { Kind = Kind.Int32, Number = n }).ToList();
            bay.Field("PanelPointI")!.Number = 0;
            bay.Field("PanelPointJ")!.Number = 0;
            bays.Items.Add(bay);
        }

        var shell = Fresh(template);
        var f = shell.Items!;
        SetText(f[SName], name);
        f[SBay].Number = shared >= 0 ? shared + 1 : bays.Items.Count;
        f[SStory].Number = c[1].Story;
        f[SKind].Number = WallKind;
        f[SBayList].Number = NullAreaBayKind;
        shell.Field("Opening")!.Number = 0;
        shell.Field("InsertionTop")!.Number = 0; // CARDINALPOINT "MIDDLE" in E1's .e2k
        f[SNewAreaFlag].Number = 7;
        SetInts(f[SJoints], corners.Select(j => (long)(joints.IndexOf(j) + 1)).ToArray());
        var edges = f[SCurves].Items ?? throw NoTemplate("the edges of a floor");
        for (var e = 0; e < 4; e++) StraightCurve(edges[e], c[e].X, c[e].Y, c[e].Z, c[(e + 1) % 4].X, c[(e + 1) % 4].Y, c[(e + 1) % 4].Z);
        // Axis 1 along the panel from q to p, 2 up, 3 = 1 x 2 (E1: p at x 12000, q at 6000, axis 1 +X, axis 3 -Y).
        var length = Math.Sqrt((c[0].X - c[3].X) * (c[0].X - c[3].X) + (c[0].Y - c[3].Y) * (c[0].Y - c[3].Y));
        double cx = (c[0].X - c[3].X) / length, cy = (c[0].Y - c[3].Y) / length;
        var plane = c.Select(p => (X: (p.X - c[3].X) * cx + (p.Y - c[3].Y) * cy, Y: p.Z - c[3].Z)).ToArray();
        var shape = Polygon(plane);
        var tributary = Tributary(plane);
        for (var e = 0; e < 4; e++) SetDouble(f[STributary].Items![e], tributary[e]);
        SetDouble(f[SArea], shape.Area);
        SetDouble(f[SPerimeter], shape.Perimeter);
        SetDouble(f[SCentreX], (c[0].X + c[3].X) / 2);
        SetDouble(f[SCentreY], (c[0].Y + c[3].Y) / 2);
        SetDouble(f[SPolar], Math.Abs(shape.Polar));
        if (f[SAxes].Kind != Kind.Table || f[SAxes].Items?.Count != 9) throw NoTemplate("an area's local axes");
        double[] axes = [cx, 0, cy, cy, 0, -cx, -0.0, 1, 0];
        for (var k = 0; k < 9; k++) SetDouble(f[SAxes].Items![k], axes[k]);
        f[SProperty].Number = 0;
        f[SProperty2].Number = 0;
        f[SFloorMesh].Number = 0;
        f[66].Number = 0; f[67].Number = 0;
        SetDouble(shell.Field("Angle")!, 0);
        shell.Field("Diaphragm")!.Number = 0;
        shell.Field("LoadSet")!.Number = 0;
        if (f[57].Items is { Count: 4 }) f[57].Items = null;
        foreach (var (field, index) in new[] { ("WallReinforcement", 3), ("Legs", 2) })
            if (shell.Field(field)?.Items is { } w && w.Count > index + 1 && w[index].Number == 3 && w[index + 1].Number == 3) { w[index].Number = 1; w[index + 1].Number = 5; }
        var modifiers = shell.Field("Modifiers")!;
        f[f.IndexOf(modifiers)] = new Value { Kind = modifiers.Kind, Name = modifiers.Name };
        foreach (var k in new[] { SUniformLoads, SNonUniformLoads, STemperatureLoads }) f[ShellField(shell, k)].Items = null;
        var design = shell.Field("SlabDesign")!;
        f[f.IndexOf(design)] = new Value { Kind = design.Kind, Name = design.Name, Class = RecordReader.NothingObject };
        NoEdgeReleases(shell);
        shells.Add(shell);
        foreach (var j in corners) Connect(j, AreaObject, shells.Count);
        Changed();
        return name;
    }
}
