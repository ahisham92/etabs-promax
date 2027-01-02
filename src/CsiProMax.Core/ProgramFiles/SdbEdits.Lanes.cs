using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>Cable sections and lanes, as SAP2000 26.3 saved them (sap-kinds-am, Ahmed's PC, 2026-12-06).</summary>
public sealed partial class SdbEdits
{
    /// <summary>The cable section PropCable.SetProp("CAB1", A992Fy50, 0.001) saved on the pile model (C01): no GUID or
    /// note, the material's place, the area, a 1, eight modifiers of 1, a 0, Red, a 1.</summary>
    static readonly byte[] CableSeed = Convert.FromHexString("01124341424C4550524F50455254594152524159010000000443414231000001000000FCA9F1D24D62503F010108000000000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F00FF00000001");

    /// <summary>The lane the Lane Definition Data table import saved on Model-B (L01: BTN LANE on frame 97, offset 1,
    /// width 2.5): its centre line points, colour Red, one frame, discretization 3 and 3, the span and lane factors 4
    /// and 10.</summary>
    static readonly byte[] LaneSeed = Convert.FromHexString("0106535F4C616E65040000000842544E204C414E45000100000000000200000001020000000111535F4C616E654C61796F7574506F696E74030000009A999999999925406666666666664240666666666666324000000000000004400000000000000000000000000000000000000000000000000000000000000000010A000000010101010101010101010111535F4C616E654C61796F7574506F696E74030000000000000000003B406666666666664240666666666666324000000000000004400000000000000000000000000000000000000000000000000000000000000000010A0000000101010101010101010101000000FF000000010A0000000000000000000000000000000000000000000100000001010000000104535F4C4F0100000041000000000000000000F03F0000000000000440000000000000084000000000000008400101000000000000104000000000000024400000000000000000000000000100000000000000");

    /// <summary>What every load case got when the model got its first lane (L01: all 46 cases): one S_RF (0, 1, 1.0).</summary>
    static readonly byte[] LaneFactorSeed = Convert.FromHexString("0104535F5246010000000000000001000000000000000000F03F");

    /// <summary>The colours SAP2000 26.3 gave the first six lanes: Red (L01), Magenta (P17a), Red (P17e), then Gray, Blue
    /// and Green (P23a, 2026-12-17: lanes 4 to 6 on frames 216 to 218).</summary>
    internal static readonly long[] LaneColors = [255, 16711935, 255, 8421504, 16711680, 65280];

    /// <summary>The middle number of a load case's k-th lane factor record (0, number, 1.0) as the saves show it for up to
    /// six lanes: 1 for the first, 2 after (L01, P17a, P17e, P23a); a moving load case's records, its MultiLane factors, are
    /// all 1 (P17c, P17e).</summary>
    static int LaneFactor(int k, bool moving) => moving || k == 1 ? 1 : 2;

    /// <summary>Whether every load case that keeps lane factors has the defaults <see cref="LaneFactor"/> gives for n lanes,
    /// each 1.0 (L01, P17a, P17c, P17e), or the lane's own number, as three lanes made in one table have it (X8a, 2026-12-22). A moving case
    /// may have factors of the engineer's own, numbered the same way (C1n, 2026-12-23).</summary>
    bool LaneFactorsAsSaved(int n) => List("LoadCases").All(c => c.Field("LaneFactors") is not { } f || f.Items is null
        || f.Items is { } items && items.Count == n && c.Field("NumLaneFactors")?.Number == n
            && items.Select((r, k) => r.Items![0].Number == 0 && (r.Items[1].Number == LaneFactor(k + 1, IsMovingCase(c)) || r.Items[1].Number == k + 1) && (r.Items[2].Double == 1 || IsMovingCase(c))).All(x => x));

    /// <summary>The places for lists the model may not have (a "present or not" each) after the record or list <paramref name="name"/>
    /// of the model and before the next one that is always there. They stand among the model's own items or in a version block,
    /// as the layout has them (the older versions' layout of 2026-12-30 took the blocks away).</summary>
    public static List<Value> PlacesAfter(Value model, string name)
    {
        var items = model.Items!.SelectMany(v => v.Kind == Kind.Group ? v.Items ?? [] : [v]).ToList();
        var at = items.FindIndex(v => v.Name == name);
        if (at < 0) return [];
        // The bridges' links come between the links and the cables.
        return [.. items.Skip(at + 1).SkipWhile(v => name == "LinkProperties" && v.Name == "FDLinkProperties").TakeWhile(v => v.Name is null or "").Where(v => v.Kind == Kind.Present)];
    }

    List<Value> PlacesAfter(string name) => PlacesAfter(root, name);

    /// <summary>The cable and tendon section lists sit, present or not, right after the link properties: the cables' first,
    /// the tendons' second (C01 and Model-B).</summary>
    Value SectionPlace(int which)
    {
        var present = PlacesAfter("LinkProperties");
        if (present.Count != 2) throw NoTemplate("the cable and tendon sections' places");
        return present[which];
    }

    /// <summary>Adds a cable section given by its area, as PropCable.SetProp(name, material, area) does (C01). The
    /// list is made when the model has none. Its modifiers, and a section given by its diameter in the form (field 5 is 0), are DB's
    /// DB-CB1 and DB-CB3 (2026-12-23).</summary>
    public void AddCableSection(string name, string material, double area, long color = 255, IReadOnlyList<double>? modifiers = null, bool byDiameter = false)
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
        var c = Model.Layouts.ReadRecord(CableSeed, ProvenVersion);
        SetText(c.Field("Name")!, name);
        c.Field("Material")!.Number = mat + 1;
        SetDouble(c.Field("Area")!, area);
        c.Items![5].Number = byDiameter ? 0 : 1;
        SetDoubles(c.Field("Modifiers")!, EightModifiers(modifiers));
        c.Field("Color")!.Number = color;
        list.Items.Add(c);
        Count(list);
    }

    /// <summary>Adds a lane along frames, as the Lane Definition Data table import does (L01 one frame, L02 two). The
    /// centre line is each frame's I and J joint, moved by the offset, with the lane's width; where one frame ends on the joint the next
    /// starts, SAP2000 put the two points 0.001 back and forward along the frames (L02). The first lane also gives
    /// every load case its lane factor record. Frames that do not join end to start are refused: not seen.</summary>
    public void AddLane(string name, IReadOnlyList<string> frames, double offset, double width) => AddLane(name, frames.Select(f => (f, offset, width)).ToList());

    /// <summary>Adds a lane whose frames have each their own offset and width.</summary>
    public void AddLane(string name, IReadOnlyList<(string Frame, double Offset, double Width)> frames)
    {
        Unlocked();
        var lanes = root.Field("BridgeMisc")?.Field("Lanes") ?? throw NoTemplate("the lanes' place");
        lanes.Items ??= [];
        if (lanes.Items.Any(l => l.Field("Name")?.Text == name)) throw new InvalidDataException($"The model already has a lane {name}.");
        var lane = LaneOn(name, frames);
        if (lanes.Items.Count == 0)
            foreach (var c in List("LoadCases"))
            {
                var factors = c.Field("LaneFactors");
                if (factors is null || factors.Items is { Count: > 0 }) continue;
                factors.Items = [Model.Layouts.ReadRecord(LaneFactorSeed, ProvenVersion)];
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
            // A seventh lane and on go round the six colours again; the colour is only how a lane is drawn (Ahmed 2026-12-23: try what
            // has no save).
            var moving = List("LoadCases").Where(IsMovingCase).ToList();
            if (n == 1 && moving.Count > 0) NotProven($"lane {name} as the second lane while moving load case {moving[0].Field("Name")?.Text} is in the model");
            if (!LaneFactorsAsSaved(n)) throw Refused($"lane {name}: a load case's lane factors are not the defaults the saves show");
            lane.Field("Color")!.Number = LaneColors[n % LaneColors.Length];
            // The lane's own number, from 1, sits two fields from its end (P17a: 2 for CPM-LANE2, 1 for CPM-LANE1; P17e 3; P23a 4 to 6).
            lane.Items![^2].Number = n + 1;
            foreach (var c in List("LoadCases"))
            {
                var factors = c.Field("LaneFactors");
                if (factors?.Items is null) continue;
                var f = Model.Layouts.ReadRecord(LaneFactorSeed, ProvenVersion);
                f.Items![1].Number = LaneFactor(n + 1, IsMovingCase(c));
                factors.Items.Add(f);
                Count(factors);
                c.Field("NumLaneFactors")!.Number = n + 1;
            }
        }
        lanes.Items.Add(lane);
        Count(lanes);
    }

    /// <summary>The record of a lane along frames (L01, L02). Frames of different offsets or widths, and frames that do not follow each other
    /// end to start, are not in the saves: each frame then keeps its own ends and is named as not proven.</summary>
    Value LaneOn(string name, IReadOnlyList<(string Frame, double Offset, double Width)> given)
    {
        if (given.Count == 0) throw new ArgumentException("A lane needs a frame.");
        var frames = given.Select(g => g.Frame).ToList();
        if (given.Select(g => (g.Offset, g.Width)).Distinct().Count() > 1) NotProven($"lane {name} with a width or offset that changes along it");
        var all = List("Frames");
        var points = List("Points");
        var places = frames.Select(f => all.FindIndex(x => x.Field("Name")?.Text == f) is var i and >= 0 ? i : throw new InvalidDataException($"The model has no frame {f}.")).ToList();
        (double X, double Y, double Z) P(long place) { var p = points[(int)place - 1]; return (p.Field("X")!.Double, p.Field("Y")!.Double, p.Field("Z")!.Double); }

        var lane = Model.Layouts.ReadRecord(LaneSeed, ProvenVersion);
        var seedPoint = lane.Field("Points")!.Items![0];
        var seedFrame = lane.Field("Frames")!.Items![0];
        SetText(lane.Field("Name")!, name);
        var line = new List<(double X, double Y, double Z, double Width)>();
        for (var k = 0; k < places.Count; k++)
        {
            var f = all[places[k]];
            var (i, j) = (f.Field("JointI")!.Number, f.Field("JointJ")!.Number);
            var (a, b) = (P(i), P(j));
            var length = Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Y - a.Y, 2) + Math.Pow(b.Z - a.Z, 2));
            if (length <= 0.002) throw Refused($"a lane on frame {frames[k]}, shorter than the 0.001 steps SAP2000 takes at a shared joint");
            var (ux, uy, uz) = ((b.X - a.X) / length, (b.Y - a.Y) / length, (b.Z - a.Z) / length);
            var joinsBefore = k > 0 && all[places[k - 1]].Field("JointJ")!.Number == i;
            var joinsAfter = k + 1 < places.Count && all[places[k + 1]].Field("JointI")!.Number == j;
            if (k + 1 < places.Count && !joinsAfter) NotProven($"lane {name}, whose frame {frames[k + 1]} does not start where {frames[k]} ends");
            var offset = given[k].Offset;
            // The offset moves the centre line across the frame in plan, to the right of its direction (u x Z: frame
            // 97 along +X at Y 37.8 with offset 1 gave Y 36.8, L01).
            var plan = Math.Sqrt(ux * ux + uy * uy);
            if (plan < 1e-9) throw Refused($"a lane on the vertical frame {frames[k]}");
            var (nx, ny) = (uy / plan * offset, -ux / plan * offset);
            line.Add(joinsBefore ? (a.X + 0.001 * ux + nx, a.Y + 0.001 * uy + ny, a.Z + 0.001 * uz, given[k].Width) : (a.X + nx, a.Y + ny, a.Z, given[k].Width));
            line.Add(joinsAfter ? (b.X - 0.001 * ux + nx, b.Y - 0.001 * uy + ny, b.Z - 0.001 * uz, given[k].Width) : (b.X + nx, b.Y + ny, b.Z, given[k].Width));
        }
        var pointList = lane.Field("Points")!;
        pointList.Items = line.Select(q =>
        {
            var p = Clone(seedPoint);
            SetDouble(p.Field("X")!, q.X); SetDouble(p.Field("Y")!, q.Y); SetDouble(p.Field("Z")!, q.Z); SetDouble(p.Field("Width")!, q.Width);
            return p;
        }).ToList();
        Count(pointList);
        lane.Field("NumPoints")!.Number = line.Count;
        var frameList = lane.Field("Frames")!;
        frameList.Items = places.Select((place, k) =>
        {
            var lo = Clone(seedFrame);
            lo.Field("Frame")!.Number = place + 1;
            SetDouble(lo.Field("Offset")!, given[k].Offset);
            SetDouble(lo.Field("Width")!, given[k].Width);
            return lo;
        }).ToList();
        Count(frameList);
        lane.Field("NumFrames")!.Number = places.Count;

        return lane;
    }

    /// <summary>Gives a lane the model has other frames, offset or width: its points and frames as <see cref="AddLane"/> works them out for a
    /// new lane, everything else of it as it was. No save shows a lane changed (Ahmed 2026-12-23: try what has no save).</summary>
    public void SetLaneFrames(string name, IReadOnlyList<(string Frame, double Offset, double Width)> frames)
    {
        Unlocked();
        var lanes = root.Field("BridgeMisc")?.Field("Lanes")?.Items ?? [];
        var at = lanes.FindIndex(l => l.Field("Name")?.Text == name);
        if (at < 0) throw new InvalidDataException($"The model has no lane {name}.");
        var made = LaneOn(name, frames);
        foreach (var field in new[] { "Points", "NumPoints", "Frames", "NumFrames" })
        {
            var (mine, its) = (lanes[at].Items!.FindIndex(x => x.Name == field), made.Items!.First(x => x.Name == field));
            if (mine < 0) throw NoTemplate("a lane of the shape SAP2000 26.3 saved");
            lanes[at].Items![mine] = its;
        }
    }

    /// <summary>The cable CableObj.AddByCoord drew on the pile model (C02: 139, CAB1, joint 2 to a new joint 5 m along
    /// X): a frame record with field 51 5, 16 equal pieces along its chord, the cable data and the undeformed length.</summary>
    static readonly byte[] CableObjectSeed = Convert.FromHexString("010D535F4C494E454F424A4543545304000000033133390000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000002463353739306261662D343836322D346664372D386263392D613338623031336136356366000000000102000000010000007D1C000001000000000000000000000000000000000000000000000000000000020000000300000000000000000000E03F0300000000000000000000000000000000000000000000000000000000000000000000000014400000000000001440000000000000000000000000000001000100000000000000000000000000000000000000000000000000000000000001060000000000000000000000000000000000000000000000000000000100010A00000001010101010101010101010A000000010101010101010101010000000000000000000C00000001155459566563746F7253706563696669636174696F6E01000000010000000100000003000000010000000000000000000000000000000000F03F00000000000000000000000000000000010300000003000000000000000000F03F0000000000000080000000000000000000000000000000000000000000000000000000000000F0BF0000000000000000000000000000F03F0000000000000000010300000003000000000000000000F03F0000000000000080000000000000000000000000000000000000000000000000000000000000F0BF0000000000000000000000000000F03F0000000000000000010A0000000000000000000000000000000000000000000200000011000000011100000001075459506F696E740100000000000000000044400000000000003E40000000000000344001075459506F696E740100000000000000002844400000000000003E40000000000000344001075459506F696E740100000000000000005044400000000000003E40000000000000344001075459506F696E740100000000000000007844400000000000003E40000000000000344001075459506F696E74010000000000000000A044400000000000003E40000000000000344001075459506F696E74010000000000000000C844400000000000003E40000000000000344001075459506F696E74010000000000000000F044400000000000003E40000000000000344001075459506F696E740100000000000000001845400000000000003E40000000000000344001075459506F696E740100000000000000004045400000000000003E40000000000000344001075459506F696E740100000000000000006845400000000000003E40000000000000344001075459506F696E740100000000000000009045400000000000003E40000000000000344001075459506F696E74010000000000000000B845400000000000003E40000000000000344001075459506F696E74010000000000000000E045400000000000003E40000000000000344001075459506F696E740100000000000000000846400000000000003E40000000000000344001075459506F696E740100000000000000003046400000000000003E40000000000000344001075459506F696E740100000000000000005846400000000000003E40000000000000344001075459506F696E740100000000000000008046400000000000003E4000000000000034400110000000000000000000D43F000000000000D43F000000000000D43F000000000000D43F000000000000D43F000000000000D43F000000000000D43F000000000000D43F000000000000D43F000000000000D43F000000000000D43F000000000000D43F000000000000D43F000000000000D43F000000000000D43F000000000000D43F000000000000000000000000010E535F505454656E646F6E44617461010000000000000000FCA9F1D24D62F83F0100000000000000000000000000010B535F4361626C654461746101000000010000000008000000A09A655A8580F13FA09A655A8580F13F52E8A8C9CC7FF13F10F82B2CE8F6963F10F82B2CE8F6963F0000000000000000000000000000000000000000000000000000000000000000000000000000001440000000000000F03F010B535F437572766544617461010000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000050000000900000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000");

    /// <summary>The cable types the saves showed, by the code SAP2000 keeps (C02: 8 Undeformed Length; C03: 6 Maximum
    /// Vertical Sag; F9 CB-1 to CB-7, 2026-12-22: the other seven, in the order of SAP2000's list).</summary>
    static readonly Dictionary<string, int> CableTypeCodes = new(StringComparer.OrdinalIgnoreCase) 
    {
        ["Minimum Tension At I-End"] = 1, ["Minimum Tension At J-End"] = 2, ["Tension At I-End"] = 3, ["Tension At J-End"] = 4, ["Horizontal Tension Component"] = 5,
        ["Maximum Vertical Sag"] = 6, ["Low-Point Vertical Sag"] = 7, ["Undeformed Length"] = 8, ["Undeformed Relative Length"] = 9,
    };

    /// <summary>A cable section's weight and axial stiffness per length: its material's unit weight and E times its area.</summary>
    (double W, double EA) CableWeight(Value sect)
    {
        var material = List("Materials")[(int)sect.Field("Material")!.Number - 1];
        var basic = material.Field("Temperatures")?.Items?.FirstOrDefault() ?? throw NoTemplate($"the unit weight of material {material.Field("Name")!.Text}");
        var area = sect.Field("Area")!.Double;
        return (basic.Field("UnitWeight")!.Double * area, (basic.Field("E")?.Items?.FirstOrDefault()?.Double ?? throw NoTemplate("a material's E")) * area);
    }

    /// <summary>Writes a cable's shape data (C02, C03, P15i, P22e, P22f): its segments, type code, end and horizontal
    /// tensions, sags, added weight and projected load (first 16 bytes of field 49), the undeformed length and its ratio
    /// to the chord at the end of field 49, all from the elastic catenary of its own weight plus the added weight; a
    /// projected load p acts as an added weight p * span / L0 spread along the cable (P22f CPM-CAB3, CPM-CAB4: H and T
    /// within 2e-8 of SAP2000's). Its 17 curve points and 16 piece lengths: the inextensible catenary of the undeformed
    /// length at 16 equal arc lengths, and their chords, the curve's length their sum (P22e: SAP2000's own catenary
    /// parameter is an iterate, so the points come within about 2.5e-7 of its, as its tensions do; SAP2000 works a cable's
    /// shape out again when it opens the file, cable-check X1, X2).
    /// Use Deformed Geometry (F3 CB-DEF and CB-SAGD, 2026-12-22): byte 32 of field 49 is 1 and the points are the stretched
    /// cable's, at equal undeformed lengths. Model Cable Using Straight Frame Objects (F3 CB-FRM): the second cable field is 1, the
    /// curve is the chord alone, each end carries half the weight, with no horizontal tension and no sag.</summary>
    void Shape(Value c, int code, double value, double chord, double w, double ea, int segments = 1, double added = 0, double projected = 0, bool curve = false, double rise = 0, bool deformed = false, bool frames = false)
    {
        if (Math.Abs(rise) > 1e-9 * chord) { SlopingShape(c, code, value, chord, rise, w, ea, segments, added, projected, curve, deformed, frames); return; }
        var (h, l0) = (0.0, chord);
        for (var k = 0; k < (projected != 0 ? 30 : 1); k++)
        {
            var all = w + added + projected * chord / l0;
            (h, l0) = code switch
            {
                1 or 2 => Catenary.ForLeastTension(chord, all, ea),
                3 or 4 => Catenary.ForTension(chord, all, ea, value, true),
                5 => Catenary.ForTension(chord, all, ea, value, false),
                8 => Catenary.ForLength(chord, all, ea, value),
                9 => Catenary.ForLength(chord, all, ea, value * chord),
                _ => Catenary.ForSag(chord, all, ea, value), // a level cable's low point is its middle, where its sag is the most
            };
        }
        var wt = w + added + projected * chord / l0;
        var v = wt * l0 / 2;
        var tension = Math.Sqrt(h * h + v * v);
        var sag = Catenary.Sag(h, l0, wt, ea);
        var data = c.Field("Cable")!.Items!;
        data[0].Number = segments;
        data[2].Number = code;
        SetDouble(data[3], code == 3 ? value : tension); SetDouble(data[4], code == 4 ? value : tension); SetDouble(data[5], code == 5 ? value : h);
        SetDouble(data[6], code == 6 ? value : sag); SetDouble(data[7], code is 6 or 7 ? value : sag);
        var f = c.Items!;
        var tail = (byte[])f[49].Bytes.Clone();
        BitConverter.TryWriteBytes(tail.AsSpan(0), added);
        BitConverter.TryWriteBytes(tail.AsSpan(8), projected);
        BitConverter.TryWriteBytes(tail.AsSpan(tail.Length - 16), l0);
        BitConverter.TryWriteBytes(tail.AsSpan(tail.Length - 8), l0 / chord);
        // A cable whose switches were on has points that are not the plain cable's: they are laid out again below.
        var switched = tail[^17] != 0 || data[1].Number != 0;
        tail[^17] = (byte)(deformed ? 1 : 0);
        data[1].Number = frames ? 1 : 0;
        f[49].Bytes = tail;
        // One piece hangs straight between its ends; more of them follow the cable's own curve, a point at each joint of theirs (T05 of 2026-12-31).
        if (frames && segments == 1)
        {
            var pull = Stretched(chord, l0, ea); // as for a sloping one, below
            var end = Math.Sqrt(pull * pull + wt * l0 / 2 * (wt * l0 / 2));
            SetDouble(data[3], end); SetDouble(data[4], end); SetDouble(data[5], pull); SetDouble(data[6], 0); SetDouble(data[7], 0);
            // The value its type is given by stays the one typed: the straight frames' zero there lost it (form check 2026-12-23).
            if (code is >= 3 and <= 7) SetDouble(data[code], value);
            ChordAlone(c, chord);
            return;
        }
        // A new cable (AddCable, C02, C03) keeps its 16 equal pieces along the chord, as those saves have them.
        if (!curve) return;
        var straight = !deformed && Math.Abs(l0 - chord) < 1e-12 * chord;
        if (straight && (code == 8 || switched) || frames && l0 <= chord) { StraightPieces(c, segments, frames); return; }
        // The curve: catenary parameter a with 2a sinh(span / 2a) = L0, from the I end along the chord, z down.
        var points = f[f.FindIndex(x => x.Name == "CurvePoints")].Items!;
        if (points.Count < 2 || l0 <= chord && !deformed) return;
        if (frames) { ChainPoints(c, segments, l0, chord, 0); return; }
        var pieces = Pieces(c, segments);
        var endPoint = points[^1];
        double lo = 1e-6 * chord, hi = 1e9 * chord;
        for (var k = 0; k < 300; k++) { var m = Math.Sqrt(lo * hi); if (2 * m * Math.Sinh(chord / (2 * m)) > l0) lo = m; else hi = m; }
        var a = Math.Sqrt(lo * hi);
        var (x0, y0, z0) = (points[0].Items![0].Double, points[0].Items![1].Double, points[0].Items![2].Double);
        var (x1, y1) = (endPoint.Items![0].Double, endPoint.Items![1].Double);
        var (ux, uy) = ((x1 - x0) / chord, (y1 - y0) / chord);
        var low = a * Math.Cosh(chord / (2 * a));
        var pts = new (double X, double Y, double Z)[pieces + 1];
        var shape = projected != 0 ? ProjectedCurve(l0, chord, w + added, projected, pieces) : null;
        for (var k = 0; k <= pieces; k++)
        {
            var t = l0 * k / pieces - l0 / 2;
            var along = k == 0 ? 0 : k == pieces ? chord : shape?[k].Along ?? chord / 2 + a * Math.Asinh(t / a);
            var down = k == 0 || k == pieces ? 0 : shape?[k].Down ?? low - a * Math.Sqrt(1 + t / a * (t / a));
            if (deformed && k > 0 && k < pieces)
            {
                // The elastic catenary at s along its undeformed length: H constant, V less the weight up to there.
                var s = l0 * k / pieces;
                along = h * s / ea + h / wt * (Math.Asinh(v / h) - Math.Asinh((v - wt * s) / h));
                down = (v * s - wt * s * s / 2) / ea + (Math.Sqrt(h * h + v * v) - Math.Sqrt(h * h + (v - wt * s) * (v - wt * s))) / wt;
            }
            pts[k] = (x0 + ux * along, y0 + uy * along, z0 - down);
            var q = points[k].Items!;
            SetDouble(q[0], pts[k].X); SetDouble(q[1], pts[k].Y); SetDouble(q[2], pts[k].Z);
        }
        PieceLengths(c);
    }

    /// <summary>The points of a cable by several straight frame objects: a chain of equal straight pieces as long as the cable together, with a weight at each joint
    /// (T05 of 2026-12-31, two pieces, where any such chain is the same; no save has more).</summary>
    void ChainPoints(Value cable, int n, double length, double span, double rise)
    {
        var f = cable.Items!;
        var points = f[f.FindIndex(x => x.Name == "CurvePoints")].Items!;
        if (points.Count < 2) return;
        Pieces(cable, n, true);
        var (piece, from, to) = (length / n, points[0].Items!.Select(x => x.Double).ToArray(), points[^1].Items!.Select(x => x.Double).ToArray());
        // Piece k pulls along (h, v + k): h the horizontal tension and 1 a joint's weight. v gives the rise, h the span.
        (double X, double Z) End(double h, double v, int k)
        {
            double x = 0, z = 0;
            for (var i = 0; i < k; i++) { var t = Math.Sqrt(h * h + (v + i) * (v + i)); if (t > 0) { x += piece * h / t; z += piece * (v + i) / t; } }
            return (x, z);
        }
        double V(double h)
        {
            double lo = -1e9, hi = 1e9;
            for (var i = 0; i < 200; i++) { var m = (lo + hi) / 2; if (End(h, m, n).Z < rise) lo = m; else hi = m; }
            return (lo + hi) / 2;
        }
        double a = 1e-9, b = 1e9;
        for (var i = 0; i < 200; i++) { var m = Math.Sqrt(a * b); if (End(m, V(m), n).X < span) a = m; else b = m; }
        var (pull, first) = (Math.Sqrt(a * b), V(Math.Sqrt(a * b)));
        for (var k = 1; k < n; k++)
        {
            var (x, z) = End(pull, first, k);
            SetDouble(points[k].Items![0], from[0] + (to[0] - from[0]) * x / span);
            SetDouble(points[k].Items![1], from[1] + (to[1] - from[1]) * x / span);
            SetDouble(points[k].Items![2], from[2] + z);
        }
        PieceLengths(cable);
    }

    /// <summary>The curve of a cable modelled by straight frame objects: its two ends and one piece (F3 CB-FRM, Y4f).</summary>
    void ChordAlone(Value cable, double chord)
    {
        var f = cable.Items!;
        var two = f[f.FindIndex(x => x.Name == "CurvePoints")];
        two.Items = [two.Items![0], two.Items[^1]];
        Count(two);
        f[43].Number = 2;
        f[45].Items = [f[45].Items![0]];
        Count(f[45]);
        SetDouble(f[45].Items![0], chord);
        SetDouble(f[FLength], chord);
    }

    /// <summary>As many pieces as 16 rounded up to a whole number per segment (P22e: 16 for 2, 4 and 8 segments, 18 for 3;
    /// X9c: 24 for 12), and one a segment for a cable by straight frame objects: the cable's curve points and piece lengths made that many, its two ends kept.</summary>
    int Pieces(Value cable, int segments, bool frames = false)
    {
        var f = cable.Items!;
        var curveList = f[f.FindIndex(x => x.Name == "CurvePoints")];
        var points = curveList.Items!;
        var pieces = frames ? segments : segments * (int)Math.Ceiling(16.0 / segments);
        while (points.Count - 1 > pieces) points.RemoveAt(points.Count - 2);
        while (points.Count - 1 < pieces) points.Insert(points.Count - 1, Clone(points[0]));
        Count(curveList);
        f[43].Number = pieces + 1;
        var lengthList = f[45];
        while (lengthList.Items!.Count > pieces) lengthList.Items.RemoveAt(lengthList.Items.Count - 1);
        while (lengthList.Items.Count < pieces) lengthList.Items.Add(Clone(lengthList.Items[0]));
        Count(lengthList);
        return pieces;
    }

    /// <summary>Works a cable's piece lengths and length out from its curve points.</summary>
    void PieceLengths(Value cable)
    {
        var f = cable.Items!;
        var points = f[f.FindIndex(x => x.Name == "CurvePoints")].Items!;
        var total = 0.0;
        for (var k = 0; k + 1 < points.Count && k < f[45].Items!.Count; k++)
        {
            var d = Math.Sqrt(Enumerable.Range(0, 3).Sum(n => Math.Pow(points[k + 1].Items![n].Double - points[k].Items![n].Double, 2)));
            SetDouble(f[45].Items![k], d);
            total += d;
        }
        SetDouble(f[FLength], total);
    }

    /// <summary>The curve of a cable as long as its chord: equal pieces on the straight line between its ends (X9a and X9c of
    /// P01, 2026-12-22).</summary>
    void StraightPieces(Value cable, int segments, bool frames = false)
    {
        var f = cable.Items!;
        var points = f[f.FindIndex(x => x.Name == "CurvePoints")].Items!;
        if (points.Count < 2) return;
        var pieces = Pieces(cable, segments, frames);
        var (a, b) = (points[0].Items!.Select(x => x.Double).ToArray(), points[^1].Items!.Select(x => x.Double).ToArray());
        for (var k = 1; k < pieces; k++)
            for (var n = 0; n < 3; n++) SetDouble(points[k].Items![n], a[n] + (b[n] - a[n]) * k / pieces);
        PieceLengths(cable);
    }

    /// <summary>The shape of a cable whose ends are at different heights, J above I by <paramref name="rise"/>, as SAP2000 26.3
    /// saved one 10 m long and 2 m up (X9a to X9c of P01, 2026-12-22): the same fields as a level cable's, the elastic
    /// catenary between the two ends, which comes within 1e-7 of its tensions and sag. The largest sag is measured straight
    /// down from the chord; the low point's from the lower end, 0 when the lower end is the low point (X9a). Y4a and Y4c to Y4g
    /// (2026-12-23) are the rest: a projected load, the types by low point and by tension, both switches, and a vertical cable.</summary>
    /// <summary>The tension a straight piece shorter than the chord it is put in takes; a longer one has none.</summary>
    static double Stretched(double chord, double l0, double ea) => l0 < chord * (1 - 1e-12) ? ea * (chord / l0 - 1) : 0;

    void SlopingShape(Value c, int code, double value, double chord, double rise, double w, double ea, int segments, double added, double projected, bool curve, bool deformed, bool frames)
    {
        var span = Math.Sqrt(Math.Max(0, chord * chord - rise * rise));
        var vertical = !(span > 1e-6 * chord);
        // Y4g's vertical cable is as long as the height between its ends. Another one starts from its straight line, its own length and type
        // kept: SAP2000 works a cable's tensions and sags out again when it opens the file (X1, X2, 2026-12-06).
        if (vertical && (code is not (8 or 9) || Math.Abs((code == 9 ? value * chord : value) - chord) > 1e-9 * chord || projected != 0 || deformed || frames))
            NotProven("a vertical cable not as long as the height between its ends");
        // A projected load p is spread along the cable as p x span / L0, as for a level one: Y4a's end forces add up to it.
        double L0(double all) => vertical ? code switch { 8 => value, 9 => value * chord, _ => chord } : code switch
        {
            8 => value,
            9 => value * chord,
            1 or 2 => Catenary.SlopingLeast(span, rise, all, ea, atJ: code == 2),
            3 or 4 or 5 => Catenary.SlopingTension(span, rise, all, ea, value, code - 3),
            7 => Catenary.SlopingLow(span, rise, all, ea, value),
            _ => Catenary.SlopingLength(span, rise, all, ea, value),
        };
        var l0 = chord;
        for (var k = 0; k < (projected != 0 ? 12 : 1); k++) l0 = L0(w + added + projected * span / l0);
        var wt = w + added + projected * span / l0;
        // Hung from its upper end alone, a vertical cable has no tension at its lower one (Y4g).
        var (h, v, sag, low) = vertical ? (0.0, rise > 0 ? 0.0 : -wt * l0, 0.0, 0.0) : Catenary.Sloping(span, rise, wt, ea, l0);
        // By straight frame objects (Y4f): no horizontal tension, half the weight at each end and the weight of half the rise more at the upper one.
        // One shorter than its chord is stretched straight as well (SAP2000 26.3's save of 2026-12-31): E A (chord / L0 - 1) along the chord.
        if (frames && !vertical && segments == 1)
        {
            var pull = Stretched(chord, l0, ea);
            (h, v, sag, low) = (pull * span / chord, pull * rise / chord - wt * l0 * (1 - rise / chord) / 2, 0, 0);
        }
        else if (frames && vertical) (h, v, sag, low) = (0, -wt * (l0 - rise) / 2, 0, 0);
        var data = c.Field("Cable")!.Items!;
        data[0].Number = segments;
        data[2].Number = code;
        SetDouble(data[3], code == 3 ? value : Math.Sqrt(h * h + v * v));
        SetDouble(data[4], code == 4 ? value : Math.Sqrt(h * h + (v + wt * l0) * (v + wt * l0)));
        SetDouble(data[5], code == 5 ? value : h);
        SetDouble(data[6], code == 6 ? value : sag);
        SetDouble(data[7], code == 7 ? value : low);
        data[1].Number = frames ? 1 : 0;
        var f = c.Items!;
        var tail = (byte[])f[49].Bytes.Clone();
        BitConverter.TryWriteBytes(tail.AsSpan(0), added);
        BitConverter.TryWriteBytes(tail.AsSpan(8), projected);
        BitConverter.TryWriteBytes(tail.AsSpan(tail.Length - 16), l0);
        BitConverter.TryWriteBytes(tail.AsSpan(tail.Length - 8), l0 / chord);
        tail[^17] = (byte)(deformed ? 1 : 0);
        f[49].Bytes = tail;
        if (frames && segments == 1) { ChordAlone(c, chord); return; }
        if (!curve) return;
        if (vertical || l0 <= chord * (1 + 1e-12) && !deformed) { StraightPieces(c, segments, frames); return; }
        if (frames) { ChainPoints(c, segments, l0, span, rise); return; }
        // As a level cable's: the inextensible catenary of the undeformed length at equal arc lengths.
        var points = f[f.FindIndex(x => x.Name == "CurvePoints")].Items!;
        if (points.Count < 2) return;
        var pieces = Pieces(c, segments);
        if (deformed || projected != 0)
        {
            var (first, last) = (points[0].Items!.Select(x => x.Double).ToArray(), points[^1].Items!.Select(x => x.Double).ToArray());
            var hung = deformed ? null : ProjectedCurve(l0, span, rise, w + added, projected, pieces);
            for (var k = 1; k < pieces; k++)
            {
                // Deformed (Y4e, Y4e2): the elastic catenary at equal undeformed lengths, as for a level cable.
                var (x, z) = hung?[k] ?? Catenary.SlopingPoint(h, v, wt, ea, l0 * k / pieces);
                SetDouble(points[k].Items![0], first[0] + (last[0] - first[0]) * x / span);
                SetDouble(points[k].Items![1], first[1] + (last[1] - first[1]) * x / span);
                SetDouble(points[k].Items![2], first[2] + z);
            }
            PieceLengths(c);
            return;
        }
        var flat = Math.Sqrt(l0 * l0 - rise * rise);
        double lo = 1e-6 * chord, hi = 1e9 * chord;
        for (var k = 0; k < 300; k++) { var m = Math.Sqrt(lo * hi); if (2 * m * Math.Sinh(span / (2 * m)) > flat) lo = m; else hi = m; }
        var a = Math.Sqrt(lo * hi);
        var left = Math.Atanh(rise / l0) - span / (2 * a); // the slope's own angle at I, so that J comes out at the rise
        var from = points[0].Items!.Select(x => x.Double).ToArray();
        var to = points[^1].Items!.Select(x => x.Double).ToArray();
        for (var k = 1; k < pieces; k++)
        {
            var s = Math.Sinh(left) + l0 * k / pieces / a;
            var along = a * (Math.Asinh(s) - left);
            SetDouble(points[k].Items![0], from[0] + (to[0] - from[0]) * along / span);
            SetDouble(points[k].Items![1], from[1] + (to[1] - from[1]) * along / span);
            SetDouble(points[k].Items![2], from[2] + a * (Math.Sqrt(1 + s * s) - Math.Cosh(left)));
        }
        PieceLengths(c);
    }

    /// <summary>Gives a cable another cable section: only the section's place in the cable's record changes, its shape kept
    /// until SAP2000 works it out again when it opens the file (X9b of X9a, 2026-12-22: CPM-CB1 to CPM-CB2).</summary>
    public void SetCableSection(string name, string section)
    {
        Unlocked();
        var c = Find(List("Frames"), FName, name, "cable", "S_LINEOBJECTS", 4);
        if (c.Items![FCurved].Number != 2) throw Refused($"{name} is not a cable");
        var sections = SectionPlace(0).Items?.FirstOrDefault(x => x.Name == "CableSections")?.Items ?? [];
        var place = sections.FindIndex(x => x.Field("Name")?.Text == section);
        if (place < 0) throw new InvalidDataException($"The model has no cable section {section}.");
        c.Items[FSection].Number = place + 1;
    }

    /// <summary>The added mass along a frame (Q3a, 2026-12-23: a TYFMass record a frame, by its place) or a cable, which is a
    /// frame in the file; null takes it off.</summary>
    public void SetFrameMass(string name, double? mass)
    {
        Unlocked();
        var place = FramePlace(name);
        var had = root.Field("FrameMasses")?.Items?.FirstOrDefault(x => Is(x, "TYFMass", 1) && x.Field("Frame")?.Number == place);
        if (mass is null)
        {
            if (had is null) return;
            root.Field("FrameMasses")!.Items!.Remove(had);
            Recount("FrameMasses");
            return;
        }
        if (had is not null) { SetDouble(had.Field("MassPerLen")!, mass.Value); return; }
        var r = Blank("TYFMass", 1);
        r.Items![0].Number = 1;
        r.Field("Frame")!.Number = place;
        SetDouble(r.Field("MassPerLen")!, mass.Value);
        Append("FrameMasses", r, "Frame", place, "a frame's added mass");
    }

    /// <summary>A cable's modifiers of area, mass and weight, in the eight a frame's record has: the first, seventh and
    /// eighth (x048), the others 1. No save shows a cable's.</summary>
    public void SetCableModifiers(string name, double area, double mass, double weight)
    {
        if (Find(List("Frames"), FName, name, "cable", "S_LINEOBJECTS", 4).Items![FCurved].Number != 2) throw Refused($"{name} is not a cable");
        SetFrameModifiers(name, [area, 1, 1, 1, 1, 1, mass, weight]);
    }

    /// <summary>A cable's material overwrite, at the place a frame's is (bytes 4 to 7 of the field after its section, where
    /// a file's own is read): the material's number, 0 for Default.</summary>
    public void SetCableMaterial(string name, string material)
    {
        Unlocked();
        var c = Find(List("Frames"), FName, name, "cable", "S_LINEOBJECTS", 4);
        if (c.Items![FCurved].Number != 2) throw Refused($"{name} is not a cable");
        var block = c.Items[11];
        if (block.Kind is not (Kind.Raw or Kind.Double) || block.Bytes.Length < 8) throw Refused($"cable {name}'s material overwrite is kept in a block not seen");
        var bytes = (byte[])block.Bytes.Clone();
        BitConverter.TryWriteBytes(bytes.AsSpan(4), material is "" or "Default" ? 0 : (int)MaterialPlace(material));
        block.Bytes = bytes;
    }

    /// <summary>The curve of a level cable with a projected load (P22f CPM-CAB3, CPM-CAB4): the inextensible cable of the
    /// undeformed length l0 between its ends, its own and added weight w per length along it and the projected load p per
    /// length along the chord, at equal lengths along it: H constant, V(s) = V0 - w s - p x(s), x' = H / T, z' = V / T,
    /// V0 = (w l0 + p chord) / 2, H such that it ends at the chord. Along and down from the I end at each piece end.</summary>
    /// <summary>The same for a sloping cable: H and V at the I end found together, so that it ends at the span and the rise. Along and up
    /// from the I end. By the level cable's rule; the one save of a sloping cable with a projected load (Y4a) is as long as its chord.</summary>
    static (double Along, double Up)[] ProjectedCurve(double l0, double span, double rise, double w, double p, int pieces)
    {
        const int Steps = 40;
        (double Along, double Up)[] Walk(double h, double v0)
        {
            var ds = l0 / pieces / Steps;
            var points = new (double, double)[pieces + 1];
            double x = 0, z = 0, s = 0;
            (double, double) F(double ss, double xx) { var v = v0 + w * ss + p * xx; var t = Math.Sqrt(h * h + v * v); return (h / t, v / t); }
            for (var k = 1; k <= pieces; k++)
            {
                for (var n = 0; n < Steps; n++, s += ds)
                {
                    var (ax, az) = F(s, x);
                    var (bx, bz) = F(s + ds / 2, x + ds / 2 * ax);
                    var (cx, cz) = F(s + ds / 2, x + ds / 2 * bx);
                    var (dx, dz) = F(s + ds, x + ds * cx);
                    x += ds / 6 * (ax + 2 * bx + 2 * cx + dx);
                    z += ds / 6 * (az + 2 * bz + 2 * cz + dz);
                }
                points[k] = (x, z);
            }
            return points;
        }
        double AtI(double h)
        {
            double a = -1e3 * (h + w * l0 + p * span), b = -a;
            for (var k = 0; k < 70; k++) { var m = (a + b) / 2; if (Walk(h, m)[pieces].Up < rise) a = m; else b = m; }
            return (a + b) / 2;
        }
        double lo = 1e-6 * (w * l0 + p * span), hi = 1e6 * (w * l0 + p * span);
        for (var k = 0; k < 60; k++) { var m = Math.Sqrt(lo * hi); if (Walk(m, AtI(m))[pieces].Along < span) lo = m; else hi = m; }
        var at = Math.Sqrt(lo * hi);
        return Walk(at, AtI(at));
    }

    static (double Along, double Down)[] ProjectedCurve(double l0, double chord, double w, double p, int pieces)
    {
        const int Steps = 400;
        (double Along, double Down)[] Walk(double h)
        {
            var v0 = (w * l0 + p * chord) / 2;
            var ds = l0 / pieces / Steps;
            var outp = new (double, double)[pieces + 1];
            double x = 0, z = 0, s = 0;
            (double, double) F(double ss, double xx) { var v = v0 - w * ss - p * xx; var t = Math.Sqrt(h * h + v * v); return (h / t, v / t); }
            for (var k = 0; k < pieces; k++)
            {
                for (var n = 0; n < Steps; n++)
                {
                    var (ax, az) = F(s, x);
                    var (bx, bz) = F(s + ds / 2, x + ds / 2 * ax);
                    var (cx, cz) = F(s + ds / 2, x + ds / 2 * bx);
                    var (dx, dz) = F(s + ds, x + ds * cx);
                    x += ds / 6 * (ax + 2 * bx + 2 * cx + dx);
                    z += ds / 6 * (az + 2 * bz + 2 * cz + dz);
                    s += ds;
                }
                outp[k + 1] = (x, z);
            }
            return outp;
        }
        double lo = 1e-9, hi = 1e9;
        for (var k = 0; k < 200 && hi - lo > 1e-15 * hi; k++) { var m = Math.Sqrt(lo * hi); if (Walk(m)[pieces].Along < chord) lo = m; else hi = m; }
        return Walk(Math.Sqrt(lo * hi));
    }

    /// <summary>Sets the shape of a cable already in the model, as CableObj.SetCableData does: the same record fields AddCable
    /// writes for a new one (C02, C03), with its segments, added weight and projected load (P15i, P22e, P22f).</summary>
    public void SetCableShape(string name, string cableType, double value, int segments = 1, double added = 0, double projected = 0, bool deformed = false, bool frames = false)
    {
        if (segments < 1) throw new ArgumentException("A cable has at least one segment.");
        // Projected load (P22f CPM-CAB3, CPM-CAB4): tensions within 2e-8 of SAP2000's; the curve points are the cable
        // under its weight per length plus the projected load per chord length (ProjectedCurve), within 2e-6 m of
        // SAP2000's (5e-7 at p 0.05, 1.9e-6 at p 0.3; the uniform catenary was 3e-5 off). SAP2000's exact rule for the
        // rest is not learnt yet.
        Unlocked();
        if (!CableTypeCodes.TryGetValue(cableType, out var code)) throw Refused($"a cable of type {cableType}: no save shows its code yet");
        var c = Find(List("Frames"), FName, name, "cable", "S_LINEOBJECTS", 4);
        if (c.Field("Cable") is not { Items: not null }) throw Refused($"{name} is not a cable");
        var f = c.Items!;
        var points = List("Points");
        var (i, j) = (Item(points, (int)f[FJointI].Number, "joint").Items!, Item(points, (int)f[FJointJ].Number, "joint").Items!);
        double dx = j[JX].Double - i[JX].Double, dy = j[JY].Double - i[JY].Double, dz = j[JZ].Double - i[JZ].Double;
        var chord = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        if (CableSwitches(cableType, segments, added, projected, deformed, frames, Math.Abs(dz) > 1e-9 * chord, cableType.Equals("Undeformed Length", StringComparison.OrdinalIgnoreCase) && value <= chord * (1 + 1e-9)) is { } why) NotProven($"cable {name} {why}");
        var sections = SectionPlace(0).Items?.FirstOrDefault(x => x.Name == "CableSections")?.Items ?? [];
        var (w, ea) = CableWeight(Item(sections, (int)f[FSection].Number, "cable section"));
        Shape(c, code, value, chord, w, ea, segments, added, projected, curve: true, rise: dz, deformed: deformed, frames: frames);
    }

    /// <summary>What of the two switches no save shows with the rest of a cable's shape (F3, 2026-12-22), or null.</summary>
    internal static string? CableSwitches(string cableType, int segments, double added, double projected, bool deformed, bool frames, bool slopes, bool taut) =>
        deformed && frames ? "both on its deformed geometry and by straight frame objects"
        : deformed && projected != 0 ? "on its deformed geometry with a projected load"
        : frames && (added != 0 || projected != 0) ? "modelled by straight frame objects with added loads"
        : frames && !taut && (slopes || segments != 2) ? "modelled by straight frame objects, longer than its chord, sloping or by another number of them than two"
        : null;

    /// <summary>Reverses a cable, as EditFrame.ChangeConnectivity(cable, J, I) does (P15i CPM-CAB4 from P15h, 2026-12-16):
    /// the joints swap and both axes tables are worked from J to I, as for a frame; its curve points, shape and
    /// tensions stay, a sloping cable's too (Y4b, 2026-12-23), until SAP2000 works them out again.</summary>
    public void ReverseCable(string name)
    {
        Unlocked();
        var f = Find(List("Frames"), FName, name, "cable", "S_LINEOBJECTS", 4).Items!;
        if (f.FindIndex(x => x.Name == "Cable") is var at and >= 0 && f[at].Items is null) throw Refused($"reversing {name} as a cable: it is not one");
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

        var c = Fresh(Model.Layouts.ReadRecord(CableObjectSeed, ProvenVersion));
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
        Shape(c, code, value, chord, w, ea, rise: dz);
        frames.Add(c);
        Recount("Frames");
        var hinge = NoHingesFrom(hinges);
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

    /// <summary>A cable of undeformed length l0 between two ends a horizontal span and a rise apart (J above I): its horizontal
    /// tension, its vertical force at I (downwards there when negative), its largest sag straight down from the chord, and how far
    /// its low point is below the lower end.</summary>
    public static (double H, double V, double Sag, double Low) Sloping(double span, double rise, double w, double ea, double l0)
    {
        double Up(double h, double v, double s) => (v * s + w * s * s / 2) / ea + (2 * v * s + w * s * s) / (Math.Sqrt(h * h + v * v) + Math.Sqrt(h * h + (v + w * s) * (v + w * s)));
        double Along(double h, double v, double s) => h * s / ea + h / w * (Math.Asinh((v + w * s) / h) - Math.Asinh(v / h));
        double AtI(double h)
        {
            double lo = -1 - w * l0, hi = 1;
            while (Up(h, lo, l0) > rise) lo *= 4;
            while (Up(h, hi, l0) < rise) hi *= 4;
            for (var k = 0; k < 200; k++) { var m = (lo + hi) / 2; if (Up(h, m, l0) < rise) lo = m; else hi = m; }
            return (lo + hi) / 2;
        }
        double a = 1e-9, b = 1e9;
        for (var k = 0; k < 200; k++) { var m = Math.Sqrt(a * b); if (Along(m, AtI(m), l0) < span) a = m; else b = m; }
        var h = Math.Sqrt(a * b);
        var v = AtI(h);
        // The largest sag is where the cable runs parallel to its chord; the low point where it runs level.
        var at = Math.Clamp((h * rise / span - v) / w, 0, l0);
        var level = Math.Clamp(-v / w, 0, l0);
        return (h, v, rise / span * Along(h, v, at) - Up(h, v, at), Math.Max(0, Math.Min(0, rise) - Up(h, v, level)));
    }

    /// <summary>The undeformed length that gives a sloping cable its largest sag.</summary>
    public static double SlopingLength(double span, double rise, double w, double ea, double sag)
    {
        var chord = Math.Sqrt(span * span + rise * rise);
        double lo = chord * 0.5, hi = chord * 2 + 4 * sag;
        for (var k = 0; k < 100; k++) { var m = (lo + hi) / 2; if (Sloping(span, rise, w, ea, m).Sag < sag) lo = m; else hi = m; }
        return (lo + hi) / 2;
    }

    /// <summary>How far along and up from the I end the stretched cable is, s along its undeformed length.</summary>
    public static (double Along, double Up) SlopingPoint(double h, double v, double w, double ea, double s) =>
        (h * s / ea + h / w * (Math.Asinh((v + w * s) / h) - Math.Asinh(v / h)),
         (v * s + w * s * s / 2) / ea + (2 * v * s + w * s * s) / (Math.Sqrt(h * h + v * v) + Math.Sqrt(h * h + (v + w * s) * (v + w * s))));

    /// <summary>The undeformed length that puts a sloping cable's low point this far below its lower end (Y4c, 2026-12-23).</summary>
    public static double SlopingLow(double span, double rise, double w, double ea, double low)
    {
        var chord = Math.Sqrt(span * span + rise * rise);
        double lo = chord * 0.5, hi = chord * 2 + 4 * low;
        for (var k = 0; k < 100; k++) { var m = (lo + hi) / 2; if (Sloping(span, rise, w, ea, m).Low < low) lo = m; else hi = m; }
        return (lo + hi) / 2;
    }

    /// <summary>A sloping cable's tension at its I end (0), its J end (1) or level (2).</summary>
    static double SlopingPull(double span, double rise, double w, double ea, double l0, int where)
    {
        var (h, v, _, _) = Sloping(span, rise, w, ea, l0);
        return where == 2 ? h : where == 0 ? Math.Sqrt(h * h + v * v) : Math.Sqrt(h * h + (v + w * l0) * (v + w * l0));
    }

    /// <summary>The undeformed length whose tension at one end is the least, as for a level cable (F9 CB-1, CB-2).</summary>
    public static double SlopingLeast(double span, double rise, double w, double ea, bool atJ)
    {
        var chord = Math.Sqrt(span * span + rise * rise);
        double a = chord, b = 3 * chord, g = (Math.Sqrt(5) - 1) / 2;
        for (var k = 0; k < 60; k++)
        {
            double p = b - g * (b - a), q = a + g * (b - a);
            if (SlopingPull(span, rise, w, ea, p, atJ ? 1 : 0) < SlopingPull(span, rise, w, ea, q, atJ ? 1 : 0)) b = q; else a = p;
        }
        return (a + b) / 2;
    }

    /// <summary>The taut sloping cable with this tension at its I end (0, Y4d of 2026-12-23), its J end (1) or level (2).</summary>
    public static double SlopingTension(double span, double rise, double w, double ea, double tension, int where)
    {
        var chord = Math.Sqrt(span * span + rise * rise);
        var longest = where == 2 ? 3 * chord : SlopingLeast(span, rise, w, ea, where == 1);
        var least = SlopingPull(span, rise, w, ea, longest, where);
        if (tension < least) throw new NotSupportedException($"No cable {chord:G6} long between its ends has a tension of {tension:G6}: the least is {least:G6}.");
        double lo = chord / (1 + tension / ea) * 0.99, hi = longest;
        for (var k = 0; k < 100; k++) { var m = (lo + hi) / 2; if (SlopingPull(span, rise, w, ea, m, where) > tension) lo = m; else hi = m; }
        return (lo + hi) / 2;
    }

    /// <summary>The undeformed length whose end tension is the least: shorter and the cable is taut, longer and it is heavy (F9 CB-1).</summary>
    public static (double H, double L0) ForLeastTension(double span, double w, double ea)
    {
        double T(double l0) => Math.Sqrt(Math.Pow(ForLength(span, w, ea, l0).H, 2) + Math.Pow(w * l0 / 2, 2));
        double a = span, b = 3 * span, g = (Math.Sqrt(5) - 1) / 2;
        for (var k = 0; k < 90; k++) { double p = b - g * (b - a), q = a + g * (b - a); if (T(p) < T(q)) b = q; else a = p; }
        return ForLength(span, w, ea, (a + b) / 2);
    }

    /// <summary>The taut cable whose end tension (or its horizontal part) is the one given (F9 CB-3, CB-5).</summary>
    public static (double H, double L0) ForTension(double span, double w, double ea, double tension, bool end)
    {
        double T(double l0) { var h = ForLength(span, w, ea, l0).H; return end ? Math.Sqrt(h * h + Math.Pow(w * l0 / 2, 2)) : h; }
        var longest = end ? ForLeastTension(span, w, ea).L0 : 3 * span;
        if (tension < T(longest)) throw new NotSupportedException($"No cable {span:G6} long between its ends has a tension of {tension:G6}: the least is {T(longest):G6}.");
        return ForLength(span, w, ea, Solve(l => T(l) - tension, span / (1 + tension / ea) * 0.99, longest));
    }

    public static (double H, double L0) ForSag(double span, double w, double ea, double sag)
    {
        double L0(double h) => Solve(l => Span(h, l, w, ea) - span, span * 0.5, span * 2);
        var h = Solve(x => Sag(x, L0(x), w, ea) - sag, 1e-9, 1e9);
        return (h, L0(h));
    }
}
