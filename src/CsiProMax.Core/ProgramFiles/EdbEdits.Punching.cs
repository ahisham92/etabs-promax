using Kind = CsiProMax.ProgramFiles.RecordLayouts.Kind;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A point's punching shear overwrites (Design > Concrete Slab Design > Punching Shear Overwrites), written as ETABS 23.2
/// Ultimate saved them: the punching-ultimate saves P0-P8 of pc-captures/tonight (2026-12-14, point 5 at Story1 of a flat
/// slab, P1-P6 through ETABS's table, P7 and P8 through its form), FS26 of FINALSAVES (Edge 2, Corner 1 and Interior on
/// VD02) and U1 against F1 (PR 846). All of it is in the joint's record:
/// - check: joint field 49, Program Determined 0 and No 1 (P3). No save shows Yes, so it is refused by name.
/// - location: PunchResult@3 (PunchResults field 34) byte 270, by the form's order Auto 0, Interior 1 (FS26), Edge 1-4
///   2-5 (P1 Edge 1, FS26 Edge 2) and Corner 1-4 6-9 (FS26 Corner 1, U1 Corner 2, P2 Corner 3).
/// - user perimeter: byte 274 at 1 and the PunchPerimeter (field 278) holding the corners: its count, then the x and
///   y lists, and five more lists of zeros for corners of radius 0 (P8, four corners at +-400). No save shows a rounded
///   corner, so a radius other than 0 is refused by name.
/// - reinforcement: PunchOpenings (field 279) field 8 (None 0, Rebar Ties 1, Stud Rails 2), field 9 the pattern
///   (Orthogonal 0, Radial 1), fields 19 and 20 the yield stress and bar diameter, and the spacing in PunchResults field
///   42 (P5 Stud Rails Radial, P6 Rebar Ties Orthogonal, both 420, 12 and 100), in the file's own units.
/// ETABS's table also set joint field 50 and PunchResults' Index on every joint (P1-P7, FS26); the form's save P8 did
/// not, so they are left as they are.
/// ETABS 20.0 (file version 19.14) keeps the same overwrite in a PunchResult@1, whose byte block is 73 bytes shorter
/// before the location: location byte 197, perimeter type byte 201, PunchPerimeter field 205, PunchOpenings field 206,
/// learnt from Ehab's ETABS 20.0 Ultimate saves of 00-base (branch ehab/ultimate-saves, etabs/saves/ultimate, issue 802,
/// 2026-12-14), each one change through ETABS's table at point 5 on Story2 against the others: U2a Edge 1 (byte 197 at
/// 2), U2b a user perimeter of four corners of radius 0 (byte 201 at 1, the corners' x and y in lists 1 and 2, zeros in
/// lists 5 and 6, lists 3, 4 and 7 left empty, unlike 23.2's P8), U2c Stud Rails Orthogonal 345, 10, 100 (PunchOpenings
/// byte 11 at 2, fields 19 and 20 at 345 and 10, PunchResults field 42 from 75 to 100). Only what those saves show is
/// written on ETABS 20.0's file: Program Determined, Auto and Edge 1, ETABS's own or a user perimeter of radius-0 corners,
/// None or Stud Rails Orthogonal. No, Interior, Edge 2-4, Corner 1-4, Rebar Ties and Radial stay refused by name there.
/// </summary>
public sealed partial class EdbEdits
{
    const int JPunchCheck = 49, PunchOverwrites = 34, PunchSpacing = 42, PunchLocation = 270, PunchPerimeterType = 274, PunchPerimeterField = 278, PunchOpeningsField = 279;

    /// <summary>ETABS 20.0's PunchResult@1 holds the same fields 73 places earlier (U2a, U2b, U2c of Ehab's Ultimate saves).</summary>
    internal const int Punch20Shift = 73;

    /// <summary>The places of the overwrite in a PunchResult: format 3 as ETABS 23.2 saves it, format 1 as ETABS 20.0 does.</summary>
    internal static (int Location, int PerimeterType, int Perimeter, int Openings) PunchPlaces(int format) => format == 1
        ? (PunchLocation - Punch20Shift, PunchPerimeterType - Punch20Shift, PunchPerimeterField - Punch20Shift, PunchOpeningsField - Punch20Shift)
        : (PunchLocation, PunchPerimeterType, PunchPerimeterField, PunchOpeningsField);

    /// <summary>A point's punching overwrite as the writer can set it: check 0 Program Determined or 1 No, location 0-9,
    /// the user perimeter's corners (x, y) or null for ETABS's own, reinforcement 0-2 with its pattern (1 Radial) and
    /// size. A reinforcement of 0 leaves the pattern and size as the joint has them, as the .e2k does not say them.</summary>
    public sealed record Punching(int Check, int Location, IReadOnlyList<PunchCorner>? Perimeter, int Reinforcement, int Pattern, double Fy, double Diameter, double Spacing, double? Depth = null, (double X, double Y, double Angle)? Size = null, IReadOnlyList<PunchOpening>? Openings = null);

    /// <summary>A corner of the user perimeter: its radius in list 6 and whether the segment that starts at it is null in list 5
    /// (F6-radius of 2026-12-23: 55 at the first corner, 65 and null at the third).</summary>
    public readonly record struct PunchCorner(double X, double Y, double Radius = 0, bool Null = false);

    /// <summary>An opening of the punching check's own, about the point: shape 0 a rectangle (width, height, angle) or 1 a
    /// circle (diameter), as F6-opening of 2026-12-23 holds them in the PunchOpenings' seven lists.</summary>
    public readonly record struct PunchOpening(int Shape, double X, double Y, double Width, double Height, double Angle, double Diameter);

    /// <summary>The specified support size's angle, in degrees: the PunchPerimeter's field 10 and bytes 11 to 14 are the eight
    /// bytes of one number (P7: 15).</summary>
    internal static double PunchAngle(List<Value> p) =>
        BitConverter.Int64BitsToDouble((long)(((ulong)PunchWord(p, 11) << 32) | (uint)p[10].Number));

    /// <summary>The user effective depth in the PunchPerimeter's bytes 16 to 23 (U1: 180, and byte 15 at 1; 250 when it is Auto).</summary>
    internal static double PunchDepth(List<Value> p) => BitConverter.Int64BitsToDouble((long)(((ulong)PunchWord(p, 20) << 32) | PunchWord(p, 16)));

    static uint PunchWord(List<Value> p, int at) => (uint)(byte)p[at].Number | (uint)(byte)p[at + 1].Number << 8 | (uint)(byte)p[at + 2].Number << 16 | (uint)(byte)p[at + 3].Number << 24;

    static void SetPunchBytes(List<Value> p, int at, uint word)
    {
        for (var k = 0; k < 4; k++) p[at + k].Number = (byte)(word >> 8 * k);
    }

    /// <summary>The joint's punching records as ETABS 23.2 (PunchResult@3) or ETABS 20.0 (PunchResult@1) keeps them, or
    /// refused by name.</summary>
    static (Value Joint, Value Results, Value Result, Value Perimeter, Value Openings) PunchingOf(List<Value> joints, string joint)
    {
        var record = Find(joints, JName, joint, "joint", "Joint", 8);
        var f = record.Items!;
        if (f[JPunch] is not { Class: "PunchResults", Format: 2 } results || results.Items![PunchOverwrites] is not { Class: "PunchResult", Format: 1 or 3 } result
            || PunchPlaces(result.Format) is var at && (result.Items![at.Perimeter] is not { Class: "PunchPerimeter", Format: 1 } perimeter || result.Items[at.Openings] is not { Class: "PunchOpenings", Format: 1 } openings)
            || f[JPunchCheck].Kind != Kind.Byte)
            throw Refused($"the punching overwrite of joint {joint}, whose punching record is neither ETABS 23.2's PunchResult@3 nor ETABS 20.0's PunchResult@1");
        return (record, results, result, perimeter, openings);
    }

    /// <summary>Why ETABS 20.0's file cannot take the overwrite, or null: only what Ehab's saves U2a-U2c show.</summary>
    static string? Punching20Refusal(Punching p)
    {
        if (p.Check != 0) return "CHECK \"No\" (ETABS 20.0's saves show Program Determined only)";
        if (p.Location is not (0 or 2)) return $"LOCTYPE \"{EdbModel.PunchingLocations[p.Location]}\" (ETABS 20.0's saves show Auto and Edge 1 only, U2a)";
        if (p.Reinforcement == 1) return "REINFTYPE \"Rebar Ties\" (ETABS 20.0's saves show None and Stud Rails only, U2c)";
        if (p.Reinforcement == 2 && p.Pattern != 0) return "REINFPAT \"Radial\" (ETABS 20.0's saves show Orthogonal only, U2c)";
        return null;
    }

    /// <summary>Sets a point's punching shear overwrite (or, with all at their defaults, takes it away) on joint
    /// <paramref name="joint"/> (its unique name).</summary>
    public void SetPunching(string joint, Punching p)
    {
        if (p.Check is not (0 or 1)) throw Refused($"the punching check {p.Check} of joint {joint}; ETABS 23.2's saves show Program Determined and No");
        if (p.Location is < 0 or > 9 || p.Reinforcement is < 0 or > 2 || p.Pattern is not (0 or 1)) throw Refused($"the punching overwrite of joint {joint} (location {p.Location}, reinforcement {p.Reinforcement}, pattern {p.Pattern})");
        if (IsSafe20 || IsSafe227) { SetSafe20Punching(joint, p); return; }
        var (record, results, result, perimeter, openings) = PunchingOf(List(ObjectsSection, JointList, "joints"), joint);
        var etabs20 = result.Format == 1;
        if (etabs20 && Punching20Refusal(p) is { } why) throw Refused($"the punching overwrite of joint {joint}: {why}");
        var at = PunchPlaces(result.Format);
        var r = result.Items!;
        // A user depth and a specified support size as ETABS 23.2's U1 (180) and P7 (600 x 500 at 15 degrees) hold them (2026-12-23).
        // No save of ETABS 20.0 shows either.
        if (etabs20 && (perimeter.Items![15].Number != 0 || r[at.PerimeterType].Number > 1 || p.Depth is not null || p.Size is not null))
            throw Refused($"the punching overwrite of joint {joint}, which has a user effective depth or support size");
        record.Items![JPunchCheck].Number = p.Check;
        r[at.Location].Number = p.Location;
        r[at.PerimeterType].Number = p.Perimeter is not null ? 1 : p.Size is not null ? 2 : 0;
        SetPunchCorners(perimeter.Items!, p.Perimeter, etabs20);
        SetPunchOpenings(perimeter.Items!, openings.Items!, p.Openings);
        if (etabs20 && PunchNew(p)) NotProvenInEtabs("a punching opening, rounded corner or null segment in an ETABS 20 file"); // ETABS itself
        SetPunchSize(perimeter.Items!, p, etabs20);
        SetPunchReinforcement(openings.Items!, results.Items![PunchSpacing], p);
        Changed();
    }

    /// <summary>The specified support size and the user effective depth in a PunchPerimeter (ETABS 23.2's P7 and U1).</summary>
    static void SetPunchSize(List<Value> own, Punching p, bool etabs20)
    {
        if (p.Size is { } size)
        {
            SetDouble(own[8], size.X);
            SetDouble(own[9], size.Y);
            var bits = (ulong)BitConverter.DoubleToInt64Bits(size.Angle);
            own[10].Number = (int)(uint)bits;
            SetPunchBytes(own, 11, (uint)(bits >> 32));
        }
        if (!etabs20) own[15].Number = p.Depth is null ? 0 : 1;
        if (p.Depth is { } depth)
        {
            var bits = (ulong)BitConverter.DoubleToInt64Bits(depth);
            SetPunchBytes(own, 16, (uint)bits);
            SetPunchBytes(own, 20, (uint)(bits >> 32));
        }
    }

    /// <summary>The user perimeter's corners in a PunchPerimeter's lists, or none (the program's own perimeter).</summary>
    static void SetPunchCorners(List<Value> pf, IReadOnlyList<PunchCorner>? perimeter, bool etabs20)
    {
        if (perimeter is { } corners)
        {
            pf[0].Number = corners.Count;
            pf[1].Items = corners.Select(c => DoubleValue(c.X)).ToList();
            pf[2].Items = corners.Select(c => DoubleValue(c.Y)).ToList();
            // ETABS 23.2 (P8) fills lists 3, 4, 6 and 7 with zeros; ETABS 20.0 (U2b) only list 6, and leaves 3, 4 and 7 empty.
            foreach (var k in new[] { 3, 4, 6, 7 }) pf[k].Items = etabs20 && k != 6 ? null : corners.Select(c => DoubleValue(k == 6 ? c.Radius : 0)).ToList();
            pf[5].Items = corners.Select(c => new Value { Kind = Kind.Byte, Number = c.Null ? 1 : 0 }).ToList();
        }
        else
        {
            pf[0].Number = 0;
            for (var k = 1; k <= 7; k++) pf[k].Items = null;
        }
    }

    static bool PunchNew(Punching p) => p.Openings is { Count: > 0 } || p.Perimeter?.Any(c => c.Radius != 0 || c.Null) == true;

    /// <summary>The openings the engineer gives for the check (Openings Specified: the PunchPerimeter's byte 24), or none.</summary>
    static void SetPunchOpenings(List<Value> pf, List<Value> o, IReadOnlyList<PunchOpening>? openings)
    {
        var list = openings ?? [];
        pf[PunchOpeningsGiven].Number = list.Count > 0 ? 1 : 0;
        o[0].Number = list.Count;
        o[1].Items = list.Count == 0 ? null : list.Select(x => new Value { Kind = Kind.Int32, Number = x.Shape }).ToList();
        Func<PunchOpening, double>[] of = [x => x.X, x => x.Y, x => x.Width, x => x.Height, x => x.Angle, x => x.Diameter];
        for (var k = 0; k < of.Length; k++) o[2 + k].Items = list.Count == 0 ? null : list.Select(x => DoubleValue(of[k](x))).ToList();
    }

    internal const int PunchOpeningsGiven = 24, PunchReinforcement = 8, PunchPattern = 9, PunchFy = 10, PunchDiameter = 11;

    /// <summary>The shear reinforcement in a PunchOpenings, with its spacing's own field.</summary>
    static void SetPunchReinforcement(List<Value> o, Value spacing, Punching p)
    {
        o[PunchReinforcement].Number = p.Reinforcement;
        if (p.Reinforcement == 0) return;
        o[PunchPattern].Number = p.Pattern;
        SetDouble(o[PunchFy], p.Fy);
        SetDouble(o[PunchDiameter], p.Diameter);
        SetDouble(spacing, p.Spacing);
    }

    /// <summary>
    /// SAFE 20.1's punching overwrite, from Ehab's saves of joint 1 of RC-PN (issue 784): the check in joint field 49 (No 1:
    /// punch-check-no), the location in byte 197 of PunchResult@1, its first result (Interior 1: punching-ow; Edge 1 2:
    /// punch-edge; Corner 1 6: punch-corner), the perimeter type in its byte 201 (Specified Perimeter 1: punch-perimeter), all
    /// at ETABS 20.0's places. The corners and the reinforcement are not in that result but in PunchResults itself: the
    /// PunchPerimeter in field 37, its lists filled as ETABS 23.2 fills them (punch-perimeter), the PunchOpenings in field 38
    /// (field 8 Rebar Ties 1, fields 10 and 11 the form's own 50000 and 0.5) and the spacing in field 44 (its 3:
    /// punch-reinf). Stud Rails (2) and the Radial pattern (field 9 at 1) are in no SAFE save: they are written as ETABS 23.2
    /// and 20.0 keep them in the same PunchOpenings@1 (P5, U2c), and the save says they are not proven in SAFE (Ahmed 2026-12-23).
    /// </summary>
    void SetSafe20Punching(string joint, Punching p)
    {
        if (p.Reinforcement == 2) NotProvenIn227("punching reinforcement Stud Rails");
        // His saves show Auto, Interior, Edge 1 and Corner 1; the other edges and corners are the places ETABS counts between them.
        // Edge 3 and Corner 3 are 4 and 8 in Ehab's file, which SAFE 20.1 read under those names.
        if (p.Location is not (0 or 1 or 2 or 6 or 4 or 8) || IsSafe227 && p.Location is 4 or 8) NotProven($"punching location {EdbModel.PunchingLocations[p.Location]}");
        if (p.Reinforcement != 0 && p.Pattern != 0) NotProvenIn227("punching reinforcement pattern Radial");
        var record = Find(List(ObjectsSection, JointList, "joints"), JName, joint, "joint", "Joint", 8);
        var f = record.Items!;
        if (f.Count <= 51 || f[JPunchCheck].Kind != Kind.Byte || f[JPunch] is not { Class: "PunchResults", Format: 2, Items.Count: > Safe20PunchSpacing } results
            || results.Items[PunchOverwrites] is not { Class: "PunchResult", Format: 1 or 3 } result
            || results.Items[Safe20PunchPerimeter] is not { Class: "PunchPerimeter", Format: 1 } perimeter || results.Items[Safe20PunchOpenings] is not { Class: "PunchOpenings", Format: 1 } openings)
            throw Refused($"the punching overwrite of joint {joint}, whose punching record is not SAFE's");
        // SAFE 22.7's PunchResult@3 has the location and perimeter type where ETABS 23.2's has them.
        var at = PunchPlaces(result.Format);
        // The same PunchPerimeter@1 as ETABS 23.2's, whose own saves show a specified support size (P7) and a user effective depth
        // (U1) in it. No save of SAFE has either, so they are said to be not proven (Ahmed 2026-12-23: build them, do not wait).
        if (p.Size is not null) NotProven("a punching check's specified support size");
        if (p.Depth is not null) NotProven("a punching check's user effective depth");
        f[JPunchCheck].Number = p.Check;
        result.Items![at.Location].Number = p.Location;
        result.Items![at.PerimeterType].Number = p.Perimeter is not null ? 1 : p.Size is not null ? 2 : 0;
        SetPunchCorners(perimeter.Items!, p.Perimeter, etabs20: false);
        SetPunchSize(perimeter.Items!, p, etabs20: false);
        SetPunchOpenings(perimeter.Items!, openings.Items!, p.Openings);
        if (PunchNew(p)) NotProven("a punching opening, rounded corner or null segment");
        SetPunchReinforcement(openings.Items!, results.Items[Safe20PunchSpacing], p);
        Changed();
    }

    /// <summary>A new joint in a SAFE file has no punching overwrite, whatever the joint it was copied from has: on Model-A
    /// 061520 (SAFE 22.7) every strip end and opening corner came in with rebar ties, and the save was refused
    /// (every-command test, 2026-12-23). An ETABS joint keeps its punching record elsewhere and is left as it is.</summary>
    static void NoSafePunching(Value joint)
    {
        var f = joint.Items!;
        if (f.Count <= 51 || f[JPunchCheck].Kind != Kind.Byte || f[JPunch] is not { Class: "PunchResults", Format: 2, Items.Count: > Safe20PunchSpacing } results
            || results.Items[PunchOverwrites] is not { Class: "PunchResult", Format: 1 or 3 } result
            || results.Items[Safe20PunchPerimeter] is not { Class: "PunchPerimeter", Format: 1 } perimeter || results.Items[Safe20PunchOpenings] is not { Class: "PunchOpenings", Format: 1 } openings) return;
        var at = PunchPlaces(result.Format);
        f[JPunchCheck].Number = 0;
        result.Items![at.Location].Number = 0;
        if (result.Items[at.PerimeterType].Number == 1) SetPunchCorners(perimeter.Items!, null, etabs20: false);
        result.Items[at.PerimeterType].Number = 0;
        perimeter.Items![15].Number = 0;
        SetPunchOpenings(perimeter.Items!, openings.Items!, null);
        openings.Items![PunchReinforcement].Number = 0;
    }

    internal const int Safe20PunchPerimeter = 37, Safe20PunchOpenings = 38, Safe20PunchSpacing = 44;
}
