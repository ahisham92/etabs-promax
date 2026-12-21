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
/// - reinforcement: PunchOpenings (field 279) byte 11 (None 0, Rebar Ties 1, Stud Rails 2), byte 15 the pattern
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
    public sealed record Punching(int Check, int Location, IReadOnlyList<(double X, double Y)>? Perimeter, int Reinforcement, int Pattern, double Fy, double Diameter, double Spacing);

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
        if (IsSafe20) { SetSafe20Punching(joint, p); return; }
        var (record, results, result, perimeter, openings) = PunchingOf(List(ObjectsSection, JointList, "joints"), joint);
        var etabs20 = result.Format == 1;
        if (etabs20 && Punching20Refusal(p) is { } why) throw Refused($"the punching overwrite of joint {joint}: {why}");
        var at = PunchPlaces(result.Format);
        var r = result.Items!;
        // A user depth or a specified support size the Engine has no word for stays as the file has it only when the
        // Engine keeps the point's other overwrites; changing such a point is refused (EdbSave.Punching.cs names it).
        if (perimeter.Items![15].Number != 0 || r[at.PerimeterType].Number > 1)
            throw Refused($"the punching overwrite of joint {joint}, which has a user effective depth or support size");
        record.Items![JPunchCheck].Number = p.Check;
        r[at.Location].Number = p.Location;
        r[at.PerimeterType].Number = p.Perimeter is null ? 0 : 1;
        var pf = perimeter.Items!;
        if (p.Perimeter is { } corners)
        {
            pf[0].Number = corners.Count;
            pf[1].Items = corners.Select(c => DoubleValue(c.X)).ToList();
            pf[2].Items = corners.Select(c => DoubleValue(c.Y)).ToList();
            // ETABS 23.2 (P8) fills lists 3, 4, 6 and 7 with zeros; ETABS 20.0 (U2b) only list 6, and leaves 3, 4 and 7 empty.
            foreach (var k in new[] { 3, 4, 6, 7 }) pf[k].Items = etabs20 && k != 6 ? null : corners.Select(_ => DoubleValue(0)).ToList();
            pf[5].Items = corners.Select(_ => new Value { Kind = Kind.Byte }).ToList();
        }
        else
        {
            pf[0].Number = 0;
            for (var k = 1; k <= 7; k++) pf[k].Items = null;
        }
        var o = openings.Items!;
        o[11].Number = p.Reinforcement;
        if (p.Reinforcement != 0)
        {
            o[15].Number = p.Pattern;
            SetDouble(o[19], p.Fy);
            SetDouble(o[20], p.Diameter);
            SetDouble(results.Items![PunchSpacing], p.Spacing);
        }
        Changed();
    }

    /// <summary>SAFE 20.1's punching overwrite: the check in joint field 49 and the location in field 197 of PunchResult@1,
    /// its first result (Ehab's punching-ow.FDB: Interior 1 on joint 1, issue 784, 2026-12-17). SAFE 20.1's result keeps no
    /// perimeter or reinforcement record, so a user perimeter or reinforcement is refused by name.</summary>
    void SetSafe20Punching(string joint, Punching p)
    {
        if (p.Perimeter is not null || p.Reinforcement != 0)
            throw Refused($"a user perimeter or reinforcement in the punching overwrite of joint {joint}; SAFE 20.1's saves show only its location");
        var record = Find(List(ObjectsSection, JointList, "joints"), JName, joint, "joint", "Joint", 8);
        var f = record.Items!;
        if (f.Count <= 51 || f[JPunchCheck].Kind != Kind.Byte || f[JPunch] is not { Class: "PunchResults", Format: 2 } results
            || results.Items![PunchOverwrites] is not { Class: "PunchResult", Format: 1, Items.Count: > Safe20PunchLocation } result)
            throw Refused($"the punching overwrite of joint {joint}, whose punching record is not SAFE 20.1's PunchResult@1");
        f[JPunchCheck].Number = p.Check;
        result.Items[Safe20PunchLocation].Number = p.Location;
        Changed();
    }

    const int Safe20PunchLocation = 197;
}
