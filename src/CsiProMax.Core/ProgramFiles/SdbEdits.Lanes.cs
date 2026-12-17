using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>Cable sections and lanes, as SAP2000 26.3 saved them (sap-kinds-am, Ahmed's PC, 2026-12-06).</summary>
public sealed partial class SdbEdits
{
    /// <summary>The cable section PropCable.SetProp("CAB1", A992Fy50, 0.001) saved on the pile model (C01): no GUID or
    /// note, the material's place, the area, a 1, eight modifiers of 1, a 0, Red, a 1.</summary>
    static readonly byte[] CableSeed = Convert.FromHexString("01124341424C4550524F50455254594152524159010000000443414231000001000000FCA9F1D24D62503F010108000000000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F00FF00000001");

    /// <summary>The lane the Lane Definition Data table import saved on D19011 (L01: BTN LANE on frame 97, offset 1,
    /// width 2.5): its centre line points, colour Red, one frame, discretization 3 and 3, the span and lane factors 4
    /// and 10.</summary>
    static readonly byte[] LaneSeed = Convert.FromHexString("0106535F4C616E65040000000842544E204C414E45000100000000000200000001020000000111535F4C616E654C61796F7574506F696E74030000009A999999999925406666666666664240666666666666324000000000000004400000000000000000000000000000000000000000000000000000000000000000010A000000010101010101010101010111535F4C616E654C61796F7574506F696E74030000000000000000003B406666666666664240666666666666324000000000000004400000000000000000000000000000000000000000000000000000000000000000010A0000000101010101010101010101000000FF000000010A0000000000000000000000000000000000000000000100000001010000000104535F4C4F0100000041000000000000000000F03F0000000000000440000000000000084000000000000008400101000000000000104000000000000024400000000000000000000000000100000000000000");

    /// <summary>What every load case got when the model got its first lane (L01: all 46 cases): one S_RF (0, 1, 1.0).</summary>
    static readonly byte[] LaneFactorSeed = Convert.FromHexString("0104535F5246010000000000000001000000000000000000F03F");

    /// <summary>The colours SAP2000 26.3 gave the first six lanes: Red (L01), Magenta (P17a), Red (P17e), then Gray, Blue
    /// and Green (P23a, 2026-12-17: lanes 4 to 6 on frames 216 to 218).</summary>
    static readonly long[] LaneColors = [255, 16711935, 255, 8421504, 16711680, 65280];

    /// <summary>The middle number of a load case's k-th lane factor record (0, number, 1.0) as the saves show it for up to
    /// six lanes: 1 for the first, 2 after (L01, P17a, P17e, P23a); a moving load case's records, its MultiLane factors, are
    /// all 1 (P17c, P17e).</summary>
    static int LaneFactor(int k, bool moving) => moving || k == 1 ? 1 : 2;

    /// <summary>Whether every load case that keeps lane factors has the defaults <see cref="LaneFactor"/> gives for n lanes,
    /// each 1.0 (L01, P17a, P17c, P17e).</summary>
    bool LaneFactorsAsSaved(int n) => List("LoadCases").All(c => c.Field("LaneFactors") is not { } f || f.Items is null
        || f.Items is { } items && items.Count == n && c.Field("NumLaneFactors")?.Number == n
            && items.Select((r, k) => r.Items![0].Number == 0 && r.Items[1].Number == LaneFactor(k + 1, IsMovingCase(c)) && r.Items[2].Double == 1).All(x => x));

    /// <summary>The cable and tendon section lists sit, present or not, in the version block that holds the link
    /// properties: the cables' first, the tendons' second (C01 and D19011).</summary>
    Value SectionPlace(int which)
    {
        var block = root.Items!.FirstOrDefault(v => v.Kind == Kind.Group && v.Items?.Any(x => x.Name == "LinkProperties") == true)
            ?? throw NoTemplate("the block that holds cable and tendon sections");
        var present = block.Items!.Where(x => x.Kind == Kind.Present).ToList();
        if (present.Count != 2) throw NoTemplate("the cable and tendon sections' places");
        return present[which];
    }

    /// <summary>Adds a cable section given by its area, as PropCable.SetProp(name, material, area) does (C01). The
    /// list is made when the model has none.</summary>
    public void AddCableSection(string name, string material, double area, long color = 255)
    {
        Unlocked();
        if (area <= 0) throw new ArgumentException("A cable's area is more than 0.");
        var mat = List("Materials").FindIndex(m => m.Field("Name")?.Text == material);
        if (mat < 0) throw new InvalidDataException($"The model has no material {material}.");
        var present = SectionPlace(0);
        var list = present.Items?.FirstOrDefault(x => x.Name == "CableSections");
        if (list is null)
        {
            list = new Value { Kind = Kind.ListNoFlag, Name = "CableSections", Items = [] };
            present.Items = [list];
        }
        list.Items ??= [];
        if (list.Items.Any(c => c.Field("Name")?.Text == name)) throw new InvalidDataException($"The model already has a cable section {name}.");
        var c = Model.Layouts.ReadRecord(CableSeed, Model.Version);
        SetText(c.Field("Name")!, name);
        c.Field("Material")!.Number = mat + 1;
        SetDouble(c.Field("Area")!, area);
        c.Field("Color")!.Number = color;
        list.Items.Add(c);
        Count(list);
    }

    /// <summary>Adds a lane along frames, as the Lane Definition Data table import does (L01 one frame, L02 two). The
    /// centre line is each frame's I and J joint, moved by the offset, with the lane's width; where one frame ends on the joint the next
    /// starts, SAP2000 put the two points 0.001 back and forward along the frames (L02). The first lane also gives
    /// every load case its lane factor record. Frames that do not join end to start are refused: not seen.</summary>
    public void AddLane(string name, IReadOnlyList<string> frames, double offset, double width)
    {
        Unlocked();
        if (frames.Count == 0) throw new ArgumentException("A lane needs a frame.");
        var lanes = root.Field("BridgeMisc")?.Field("Lanes") ?? throw NoTemplate("the lanes' place");
        lanes.Items ??= [];
        if (lanes.Items.Any(l => l.Field("Name")?.Text == name)) throw new InvalidDataException($"The model already has a lane {name}.");
        var all = List("Frames");
        var points = List("Points");
        var places = frames.Select(f => all.FindIndex(x => x.Field("Name")?.Text == f) is var i and >= 0 ? i : throw new InvalidDataException($"The model has no frame {f}.")).ToList();
        (double X, double Y, double Z) P(long place) { var p = points[(int)place - 1]; return (p.Field("X")!.Double, p.Field("Y")!.Double, p.Field("Z")!.Double); }

        var lane = Model.Layouts.ReadRecord(LaneSeed, Model.Version);
        var seedPoint = lane.Field("Points")!.Items![0];
        var seedFrame = lane.Field("Frames")!.Items![0];
        SetText(lane.Field("Name")!, name);
        var line = new List<(double X, double Y, double Z)>();
        for (var k = 0; k < places.Count; k++)
        {
            var f = all[places[k]];
            var (i, j) = (f.Field("JointI")!.Number, f.Field("JointJ")!.Number);
            var (a, b) = (P(i), P(j));
            var length = Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Y - a.Y, 2) + Math.Pow(b.Z - a.Z, 2));
            if (length <= 0.002) throw Refused($"a lane on frame {frames[k]}, shorter than the 0.001 steps SAP2000 takes at a shared joint");
            var (ux, uy, uz) = ((b.X - a.X) / length, (b.Y - a.Y) / length, (b.Z - a.Z) / length);
            var joinsBefore = k > 0;
            var joinsAfter = k + 1 < places.Count;
            if (joinsAfter && all[places[k + 1]].Field("JointI")!.Number != j) throw Refused($"a lane whose frame {frames[k + 1]} does not start where {frames[k]} ends");
            // The offset moves the centre line across the frame in plan, to the right of its direction (u x Z: frame
            // 97 along +X at Y 37.8 with offset 1 gave Y 36.8, L01).
            var plan = Math.Sqrt(ux * ux + uy * uy);
            if (plan < 1e-9) throw Refused($"a lane on the vertical frame {frames[k]}");
            var (nx, ny) = (uy / plan * offset, -ux / plan * offset);
            line.Add(joinsBefore ? (a.X + 0.001 * ux + nx, a.Y + 0.001 * uy + ny, a.Z + 0.001 * uz) : (a.X + nx, a.Y + ny, a.Z));
            line.Add(joinsAfter ? (b.X - 0.001 * ux + nx, b.Y - 0.001 * uy + ny, b.Z - 0.001 * uz) : (b.X + nx, b.Y + ny, b.Z));
        }
        var pointList = lane.Field("Points")!;
        pointList.Items = line.Select(q =>
        {
            var p = Clone(seedPoint);
            SetDouble(p.Field("X")!, q.X); SetDouble(p.Field("Y")!, q.Y); SetDouble(p.Field("Z")!, q.Z); SetDouble(p.Field("Width")!, width);
            return p;
        }).ToList();
        Count(pointList);
        lane.Field("NumPoints")!.Number = line.Count;
        var frameList = lane.Field("Frames")!;
        frameList.Items = places.Select(place =>
        {
            var lo = Clone(seedFrame);
            lo.Field("Frame")!.Number = place + 1;
            SetDouble(lo.Field("Offset")!, offset);
            SetDouble(lo.Field("Width")!, width);
            return lo;
        }).ToList();
        Count(frameList);
        lane.Field("NumFrames")!.Number = places.Count;

        if (lanes.Items.Count == 0)
            foreach (var c in List("LoadCases"))
            {
                var factors = c.Field("LaneFactors");
                if (factors is null || factors.Items is { Count: > 0 }) continue;
                factors.Items = [Model.Layouts.ReadRecord(LaneFactorSeed, Model.Version)];
                Count(factors);
                c.Field("NumLaneFactors")!.Number = 1;
            }
        else
        {
            // The second lane (P17a, 2026-12-16: CPM-LANE2 on frame 214 after CPM-LANE1) was Magenta, and every load case got a
            // second lane factor record (0, 2, 1.0). The third (P17e from P17c, 2026-12-16: CPM-LANE3 on frame 215) was Red
            // again, and every case but a moving one got a third record (0, 2, 1.0); moving case CPM-MOVE got (0, 1, 1.0),
            // its MultiLane factor 1 for three lanes loaded. Lanes 4 to 6 (P23a from P17e) went the same way: Gray, Blue,
            // Green, each case but a moving one a record (0, 2, 1.0), moving ones (0, 1, 1.0). A seventh was in no save.
            var n = lanes.Items.Count;
            if (n >= LaneColors.Length) throw Refused($"lane {name} as the model's lane number {n + 1} (the saves show the first {LaneColors.Length} lanes only, L01, P17a, P17e, P23a)");
            if (Enumerable.Range(0, n).Any(k => LaneColors[k] != lanes.Items[k].Field("Color")?.Number))
                throw Refused($"lane {name} after lanes of colours other than SAP2000's own (the saves show Red, Magenta, Red, Gray, Blue, Green)");
            var moving = List("LoadCases").Where(IsMovingCase).ToList();
            if (n == 1 && moving.Count > 0) throw Refused($"lane {name} as the second lane while moving load case {moving[0].Field("Name")?.Text} is in the model (no save shows it)");
            if (!LaneFactorsAsSaved(n)) throw Refused($"lane {name}: a load case's lane factors are not the defaults the saves show");
            lane.Field("Color")!.Number = LaneColors[n];
            // The lane's own number, from 1, sits two fields from its end (P17a: 2 for CPM-LANE2, 1 for CPM-LANE1; P17e 3; P23a 4 to 6).
            lane.Items![^2].Number = n + 1;
            foreach (var c in List("LoadCases"))
            {
                var factors = c.Field("LaneFactors");
                if (factors?.Items is null) continue;
                var f = Model.Layouts.ReadRecord(LaneFactorSeed, Model.Version);
                f.Items![1].Number = LaneFactor(n + 1, IsMovingCase(c));
                factors.Items.Add(f);
                Count(factors);
                c.Field("NumLaneFactors")!.Number = n + 1;
            }
        }
        lanes.Items.Add(lane);
        Count(lanes);
    }

    /// <summary>The cable CableObj.AddByCoord drew on the pile model (C02: 139, CAB1, joint 2 to a new joint 5 m along
    /// X): a frame record with field 51 5, 16 equal pieces along its chord, the cable data and the undeformed length.</summary>
    static readonly byte[] CableObjectSeed = Convert.FromHexString("010D535F4C494E454F424A4543545304000000033133390000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000002463353739306261662D343836322D346664372D386263392D613338623031336136356366000000000102000000010000007D1C000001000000000000000000000000000000000000000000000000000000020000000300000000000000000000E03F0300000000000000000000000000000000000000000000000000000000000000000000000014400000000000001440000000000000000000000000000001000100000000000000000000000000000000000000000000000000000000000001060000000000000000000000000000000000000000000000000000000100010A00000001010101010101010101010A000000010101010101010101010000000000000000000C00000001155459566563746F7253706563696669636174696F6E01000000010000000100000003000000010000000000000000000000000000000000F03F00000000000000000000000000000000010300000003000000000000000000F03F0000000000000080000000000000000000000000000000000000000000000000000000000000F0BF0000000000000000000000000000F03F0000000000000000010300000003000000000000000000F03F0000000000000080000000000000000000000000000000000000000000000000000000000000F0BF0000000000000000000000000000F03F0000000000000000010A0000000000000000000000000000000000000000000200000011000000011100000001075459506F696E740100000000000000000044400000000000003E40000000000000344001075459506F696E740100000000000000002844400000000000003E40000000000000344001075459506F696E740100000000000000005044400000000000003E40000000000000344001075459506F696E740100000000000000007844400000000000003E40000000000000344001075459506F696E74010000000000000000A044400000000000003E40000000000000344001075459506F696E74010000000000000000C844400000000000003E40000000000000344001075459506F696E74010000000000000000F044400000000000003E40000000000000344001075459506F696E740100000000000000001845400000000000003E40000000000000344001075459506F696E740100000000000000004045400000000000003E40000000000000344001075459506F696E740100000000000000006845400000000000003E40000000000000344001075459506F696E740100000000000000009045400000000000003E40000000000000344001075459506F696E74010000000000000000B845400000000000003E40000000000000344001075459506F696E74010000000000000000E045400000000000003E40000000000000344001075459506F696E740100000000000000000846400000000000003E40000000000000344001075459506F696E740100000000000000003046400000000000003E40000000000000344001075459506F696E740100000000000000005846400000000000003E40000000000000344001075459506F696E740100000000000000008046400000000000003E4000000000000034400110000000000000000000D43F000000000000D43F000000000000D43F000000000000D43F000000000000D43F000000000000D43F000000000000D43F000000000000D43F000000000000D43F000000000000D43F000000000000D43F000000000000D43F000000000000D43F000000000000D43F000000000000D43F000000000000D43F000000000000000000000000010E535F505454656E646F6E44617461010000000000000000FCA9F1D24D62F83F0100000000000000000000000000010B535F4361626C654461746101000000010000000008000000A09A655A8580F13FA09A655A8580F13F52E8A8C9CC7FF13F10F82B2CE8F6963F10F82B2CE8F6963F0000000000000000000000000000000000000000000000000000000000000000000000000000001440000000000000F03F010B535F437572766544617461010000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000050000000900000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000");

    /// <summary>The cable types the saves showed, by the code SAP2000 keeps (C02: 8 Undeformed Length; C03: 6 Maximum
    /// Vertical Sag). Each other type is refused until a save shows its code.</summary>
    static readonly Dictionary<string, int> CableTypeCodes = new(StringComparer.OrdinalIgnoreCase) { ["Undeformed Length"] = 8, ["Maximum Vertical Sag"] = 6 };

    /// <summary>A cable section's weight and axial stiffness per length: its material's unit weight and E times its area.</summary>
    (double W, double EA) CableWeight(Value sect)
    {
        var material = List("Materials")[(int)sect.Field("Material")!.Number - 1];
        var basic = material.Field("Temperatures")?.Items?.FirstOrDefault() ?? throw NoTemplate($"the unit weight of material {material.Field("Name")!.Text}");
        var area = sect.Field("Area")!.Double;
        return (basic.Field("UnitWeight")!.Double * area, (basic.Field("E")?.Items?.FirstOrDefault()?.Double ?? throw NoTemplate("a material's E")) * area);
    }

    /// <summary>Writes a cable's shape data (C02, C03): its type code, end and horizontal tensions, sags, and the undeformed
    /// length and its ratio to the chord at the end of field 49, all from the elastic catenary of its own weight.</summary>
    static void Shape(Value c, int code, double value, double chord, double w, double ea)
    {
        var (h, l0) = code == 8 ? Catenary.ForLength(chord, w, ea, value) : Catenary.ForSag(chord, w, ea, value);
        var v = w * l0 / 2;
        var tension = Math.Sqrt(h * h + v * v);
        var sag = Catenary.Sag(h, l0, w, ea);
        var data = c.Field("Cable")!.Items!;
        data[2].Number = code;
        SetDouble(data[3], tension); SetDouble(data[4], tension); SetDouble(data[5], h);
        SetDouble(data[6], code == 6 ? value : sag); SetDouble(data[7], code == 6 ? value : sag);
        var f = c.Items!;
        var tail = (byte[])f[49].Bytes.Clone();
        BitConverter.TryWriteBytes(tail.AsSpan(tail.Length - 16), l0);
        BitConverter.TryWriteBytes(tail.AsSpan(tail.Length - 8), l0 / chord);
        f[49].Bytes = tail;
    }

    /// <summary>Sets the shape of a cable already in the model, as CableObj.SetCableData does: the same record fields AddCable
    /// writes for a new one (C02, C03), with one segment, no added weight and no projected load (the only ones the saves showed).</summary>
    public void SetCableShape(string name, string cableType, double value)
    {
        Unlocked();
        if (!CableTypeCodes.TryGetValue(cableType, out var code)) throw Refused($"a cable of type {cableType}: no save shows its code yet");
        var c = Find(List("Frames"), FName, name, "cable", "S_LINEOBJECTS", 4);
        if (c.Field("Cable") is not { Items: { } data } || data[0].Number != 1) throw Refused($"cable {name}: a cable of more than one segment");
        var f = c.Items!;
        var points = List("Points");
        var (i, j) = (Item(points, (int)f[FJointI].Number, "joint").Items!, Item(points, (int)f[FJointJ].Number, "joint").Items!);
        double dx = j[JX].Double - i[JX].Double, dy = j[JY].Double - i[JY].Double, dz = j[JZ].Double - i[JZ].Double;
        var chord = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        if (Math.Abs(dz) > 1e-9 * chord) throw Refused("a sloping cable: the saves showed level ones only");
        var sections = SectionPlace(0).Items?.FirstOrDefault(x => x.Name == "CableSections")?.Items ?? [];
        var (w, ea) = CableWeight(Item(sections, (int)f[FSection].Number, "cable section"));
        Shape(c, code, value, chord, w, ea);
    }

    /// <summary>Reverses a cable, as EditFrame.ChangeConnectivity(cable, J, I) does (P15i CPM-CAB4 from P15h, 2026-12-16):
    /// the joints swap and both axes tables are worked from J to I, as for a frame; its curve points, shape and
    /// tensions stay. Only a level cable was seen: a sloping one is refused.</summary>
    public void ReverseCable(string name)
    {
        Unlocked();
        var f = Find(List("Frames"), FName, name, "cable", "S_LINEOBJECTS", 4).Items!;
        if (f.FindIndex(x => x.Name == "Cable") is var at and >= 0 && f[at].Items is null) throw Refused($"reversing {name} as a cable: it is not one");
        var points = List("Points");
        var (i, j) = (Item(points, (int)f[FJointI].Number, "joint").Items!, Item(points, (int)f[FJointJ].Number, "joint").Items!);
        if (Math.Abs(j[JZ].Double - i[JZ].Double) > 0) throw Refused($"reversing sloping cable {name}: the save showed a level one only");
        ReverseFrame(name);
    }

    /// <summary>Adds a cable between two joints, as CableObj.AddByCoord does (C02), with its shape set as
    /// CableObj.SetCableData does (C03). SAP2000 works a cable's tensions, sags and undeformed length out again when it
    /// opens the file: it put its own back over changed ones (cable-check X1, X2, 2026-12-06). The Engine keeps the
    /// elastic catenary of the cable's own weight there, which came within 1e-7 of SAP2000's on C02 and C03. Like
    /// C02, the cable keeps 16 equal pieces along its chord.</summary>
    public string AddCable(string name, string jointI, string jointJ, string section, string cableType, double value, long minStations = 3)
    {
        Unlocked();
        if (!CableTypeCodes.TryGetValue(cableType, out var code)) throw Refused($"a cable of type {cableType}: no save shows its code yet");
        var points = List("Points");
        var frames = List("Frames");
        var i = Find(points, JName, jointI, "joint", "S_POINTOBJECTS", 3);
        var j = Find(points, JName, jointJ, "joint", "S_POINTOBJECTS", 3);
        if (i == j) throw Refused("a cable from a joint to itself");
        Unique(frames, FName, name, "frame or cable");
        var sections = SectionPlace(0).Items?.FirstOrDefault(x => x.Name == "CableSections")?.Items ?? [];
        var place = sections.FindIndex(c => c.Field("Name")?.Text == section);
        if (place < 0) throw new InvalidDataException($"The model has no cable section {section}.");
        var (w, ea) = CableWeight(sections[place]);
        var hinges = HingeList();
        if (hinges.Count != frames.Count) throw NoTemplate("a hinge assignment for every frame");

        var (fi, fj) = (i.Items!, j.Items!);
        double xi = fi[JX].Double, yi = fi[JY].Double, zi = fi[JZ].Double, xj = fj[JX].Double, yj = fj[JY].Double, zj = fj[JZ].Double;
        double dx = xj - xi, dy = yj - yi, dz = zj - zi;
        var chord = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        if (Math.Abs(dz) > 1e-9 * chord) throw Refused("a sloping cable: the saves showed level ones only");

        var c = Fresh(Model.Layouts.ReadRecord(CableObjectSeed, Model.Version));
        var f = c.Items!;
        SetText(f[FName], name);
        f[FJointI].Number = points.IndexOf(i) + 1;
        f[FJointJ].Number = points.IndexOf(j) + 1;
        f[FSection].Number = place + 1;
        f[FMinStations].Number = minStations;
        f[FStations].Number = minStations;
        SetDouble(f[FLength], chord);
        SetDouble(f[FLength2], chord);
        var axes = FrameAxes(dx, dy, dz);
        SetAxes(f[FAxes], axes);
        SetAxes(f[FAxes2], axes);
        var curve = f[f.FindIndex(x => x.Name == "CurvePoints")];
        var pieces = curve.Items!.Count - 1;
        for (var k = 0; k <= pieces; k++)
        {
            var q = curve.Items[k].Items!;
            SetDouble(q[0], xi + dx * k / pieces); SetDouble(q[1], yi + dy * k / pieces); SetDouble(q[2], zi + dz * k / pieces);
        }
        foreach (var piece in f[45].Items!) SetDouble(piece, chord / pieces);
        Shape(c, code, value, chord, w, ea);
        frames.Add(c);
        Recount("Frames");
        var hinge = Clone(hinges[^1]);
        if (AnalysedBefore) ZeroRaw(hinge);
        hinges.Add(hinge);
        Count(Hinges());
        Connect(i, FrameObject, frames.Count);
        Connect(j, FrameObject, frames.Count);
        NewObject(i, JFlags, JFlags2);
        NewObject(j, JFlags, JFlags2);
        return name;
    }
}

/// <summary>A level elastic catenary under its own weight w per length, axial stiffness EA, over a span: the horizontal
/// tension H and the undeformed length L0 (Irvine's equations; checked against SAP2000 26.3's C02 and C03).</summary>
static class Catenary
{
    static double Span(double h, double l0, double w, double ea)
    {
        var v = w * l0 / 2;
        return h * l0 / ea + h / w * (Math.Asinh(v / h) - Math.Asinh((v - w * l0) / h));
    }

    /// <summary>The sag at mid length below the chord.</summary>
    public static double Sag(double h, double l0, double w, double ea)
    {
        var (v, s) = (w * l0 / 2, l0 / 2);
        return h / w * (Math.Sqrt(1 + v / h * (v / h)) - Math.Sqrt(1 + (v - w * s) / h * ((v - w * s) / h))) + (v * s - w * s * s / 2) / ea;
    }

    static double Solve(Func<double, double> f, double a, double b)
    {
        for (var k = 0; k < 200; k++) { var m = (a + b) / 2; if (f(a) * f(m) <= 0) b = m; else a = m; }
        return (a + b) / 2;
    }

    public static (double H, double L0) ForLength(double span, double w, double ea, double l0) =>
        (Solve(h => Span(h, l0, w, ea) - span, 1e-9, 1e9), l0);

    public static (double H, double L0) ForSag(double span, double w, double ea, double sag)
    {
        double L0(double h) => Solve(l => Span(h, l, w, ea) - span, span * 0.5, span * 2);
        var h = Solve(x => Sag(x, L0(x), w, ea) - sag, 1e-9, 1e9);
        return (h, L0(h));
    }
}
