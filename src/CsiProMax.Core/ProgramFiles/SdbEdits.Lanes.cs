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
        lanes.Items.Add(lane);
        Count(lanes);
    }
}
