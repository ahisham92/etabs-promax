using System.Buffers.Binary;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>SAP2000's own vehicles other than P1's HL-93K, and a vehicle changed from one kind to another (Ahmed 2026-12-23: "No way for
/// things you can't do"). SAP2000 26.3 itself keeps such a vehicle as a general one: it turned the HL-93K of P1 and the permit load P5 of P17a, both
/// from its Vehicles 1 table, into general vehicles with their loads when it opened those files (P2, P17b). The Engine writes the
/// others that way from the start, with the loads of the code, so no number of a vehicle type is guessed. SAP2000 opened HL-93M, HL-93S, P7, P9, P13,
/// HS20-44, H15-44 and HL-93K at two scales so written and kept every load (NP4 A01 to A05, 2026-12-23). The loads are those SAP2000 works out itself, and the record
/// the one it saves after opening such a file again (Q01 and V05 of 2026-12-31: HL-93M, HL-93S, P5 to P13 and H15-44, and the allowance on the axle loads alone).
/// SAP2000 uses a scale for the H and HS trucks only (a P5 at 1.7 has the loads of one at 1); the Engine's is on the loads, as asked.</summary>
public sealed partial class SdbEdits
{
    /// <summary>A standard vehicle: its loads in kip and feet (uniform in kip/ft), front to back. It is for every response: the Engine wrote
    /// HL-93S for negative moments at supports and interior reactions alone, and SAP2000 ticked the other responses too (NP4 A01, 2026-12-23).</summary>
    sealed record StandardVehicle(string Type, VehicleLoad[] Loads);

    // AASHTO LRFD 3.6.1.2 (design truck 8, 32, 32 kip at 14 ft and 14 to 30 ft; tandem 25, 25 kip at 4 ft; lane load 0.64 kip/ft; 3.6.1.3.1: 90% of
    // two trucks 50 ft apart or more with 14 ft between the 32 kip axles, and of the lane load), AASHTO Standard Specifications 3.7.4 and 3.7.6 (H15, H20,
    // HS15, HS20) and Caltrans's permit loads (26 kip, then 48 kip at 18 ft each; P17a's P5 has two of them).
    static readonly StandardVehicle[] StandardVehicles =
    [
        new("HL-93K", [Lead(8, 0.64), Fixed(32, 14, 0.64), Between(32, 14, 30, 0.64), Trail(0.64)]),
        new("HL-93M", [Lead(25, 0.64), Fixed(25, 4, 0.64), Trail(0.64)]),
        new("HL-93S", [Lead(7.2, 0.576), Fixed(28.8, 14, 0.576), Fixed(28.8, 14, 0.576), Between(7.2, 50, 0, 0.576), Fixed(28.8, 14, 0.576), Fixed(28.8, 14, 0.576), Trail(0.576)]),
        new("P5", Permit(2)), new("P7", Permit(3)), new("P9", Permit(4)), new("P11", Permit(5)), new("P13", Permit(6)),
        new("HS20-44", [Lead(8), Fixed(32, 14), Between(32, 14, 30)]), new("HS15-44", [Lead(6), Fixed(24, 14), Between(24, 14, 30)]),
        new("H20-44", [Lead(8), Fixed(32, 14)]), new("H15-44", [Lead(6), Fixed(24, 14)]),
    ];

    static VehicleLoad Lead(double axle, double uniform = 0) => new("Leading Load", uniform, axle, 0, 0);
    static VehicleLoad Fixed(double axle, double at, double uniform = 0) => new("Fixed Length", uniform, axle, at, at);
    static VehicleLoad Between(double axle, double min, double max, double uniform = 0) => new("Variable Length", uniform, axle, min, max);
    static VehicleLoad Trail(double uniform) => new("Trailing Load", uniform, 0, 0, 0);
    static VehicleLoad[] Permit(int groups) => [Lead(26), .. Enumerable.Repeat(Fixed(48, 18), groups)];

    /// <summary>The loads of a standard vehicle in the model's units (SdbModel.Units), times its
    /// scale; null when it is none of SAP2000's the Engine knows.</summary>
    internal static List<VehicleLoad>? StandardVehicleLoads(string type, double scale, long units)
    {
        var (kip, foot) = KipFoot(units);
        // SAP2000's own table names the H and HS trucks HSn-44 and Hn-44 with n as the scale factor: "a scale factor of 20 for a HSn-44 type
        // vehicle means a HS20-44 vehicle" (its description of Vehicles 1's ScaleFactor).
        if (type.ToUpperInvariant() is "HSN-44" or "HN-44") (type, scale) = (type.StartsWith("HS", StringComparison.OrdinalIgnoreCase) ? "HS20-44" : "H20-44", scale / 20);
        if (StandardVehicles.FirstOrDefault(x => x.Type.Equals(type, StringComparison.OrdinalIgnoreCase)) is not { } s) return null;
        return s.Loads.Select(l => new VehicleLoad(l.Type, l.Uniform * scale * kip / foot, l.Axle * scale * kip, l.Min * foot, l.Max * foot)).ToList();
    }

    /// <summary>A kip and a foot in the file's units. The saves with vehicles are all in Tonf and m (P1 and P17a: 8 kip is 3.6287392 there); a vehicle's
    /// numbers follow the model's units as every other of the file does, so another unit has the same loads in it (2027-01-01, the 0.5.2 test on a
    /// model in kip and inches).</summary>
    static (double Kip, double Foot) KipFoot(long units)
    {
        var words = (SdbModel.Units.GetValueOrDefault(units) ?? throw new InvalidDataException("The file's units are not ones SAP2000 has.")).Split(',');
        return (words[0].Trim().ToUpperInvariant() switch { "LB" => 1000, "KIP" => 1, "KN" => 4.448222, "N" => 4448.222, "KGF" => 453.5924, _ => 0.4535924 },
            words[1].Trim() switch { "in" => 12, "ft" => 1, "mm" => 304.8, "cm" => 30.48, _ => 0.3048 });
    }

    long UnitsNow => root.Field("StartUp")?.Items?[0].Number ?? VehicleUnits;

    /// <summary>What no save shows yet: a vehicle in a model that is not in Tonf and m.</summary>
    void VehicleInUnits(string name) { if (UnitsNow != VehicleUnits) NotProven($"vehicle {name} in {SdbModel.Units.GetValueOrDefault(UnitsNow)}"); }

    /// <summary>P1's HL-93K in the model's units.</summary>
    Value OwnHl93K()
    {
        var v = Model.Layouts.ReadRecord(VehicleSeed, Model.Version);
        if (UnitsNow == VehicleUnits) return v;
        var foot = KipFoot(UnitsNow).Foot;
        foreach (var (axle, l) in v.Field("Axles")!.Items!.Zip(StandardVehicleLoads("HL-93K", 1, UnitsNow)!))
        {
            SetDouble(axle.Field("Uniform")!, l.Uniform); SetDouble(axle.Field("Axle")!, l.Axle);
            foreach (var (field, at) in new[] { ("MinDistance", l.Min), ("MaxDistance", l.Max) }) if (axle.Field(field)!.Double != 0) SetDouble(axle.Field(field)!, at);
            if (axle.Items![5].Double != 0) SetDouble(axle.Items[5], 10 * foot);
            if (axle.Items[6].Double != 0) SetDouble(axle.Items[6], 6 * foot);
        }
        LaneEdges(v, foot);
        return v;
    }

    /// <summary>What SAP2000's own vehicles have beside their loads: 1, and 1 ft and 2 ft between a wheel and the edge of its lane (Q01).</summary>
    static void LaneEdges(Value v, double foot)
    {
        if (v.Items![5] is not { Kind: Kind.Raw, Bytes.Length: 73 } edges) return;
        edges.Bytes = (byte[])edges.Bytes.Clone();
        foreach (var (at, x) in new[] { (49, 1.0), (57, foot), (65, 2 * foot) }) BinaryPrimitives.WriteDoubleLittleEndian(edges.Bytes.AsSpan(at), x);
    }

    /// <summary>Whether the file can keep a vehicle as SAP2000's own: P1's HL-93K at scale 1.</summary>
    internal static bool KeptAsStandard(string type, double scale) => type == "HL-93K" && Math.Abs(scale - 1) < 1e-12 || OwnVehicle(type, scale) is not null;

    /// <summary>AASHTO's alternate military load and the lane loads of the H and HS trucks, with their number in the record, which SAP2000 26.3 saves as its own
    /// (V1-veh-3, 4 and 9 of 2026-12-31): two axles of 24 kip 4 ft apart (Standard Specifications 3.7.4), and 0.64 kip/ft with 18 kip for moment and 26 kip for
    /// shear, times n / 20 (3.7.6). Null for another type, or a scale the record has no place for.</summary>
    static (int Number, int Scale, VehicleLoad[] Loads)? OwnVehicle(string type, double scale, long units = VehicleUnits)
    {
        var (kip, foot) = KipFoot(units);
        if (type == "AML") return Math.Abs(scale - 1) < 1e-12 ? (2, 0, [new("Leading Load", 0, 24 * kip, 0, 0), new("Fixed Length", 0, 24 * kip, 4 * foot, 4 * foot)]) : null;
        if (type is not ("HSn-44L" or "Hn-44L") || scale != Math.Round(scale) || scale is < 1 or > 1000) return null;
        return (type == "HSn-44L" ? 4 : 6, (int)scale, [new("Trailing Load", 0.64 * scale / 20 * kip / foot, 0, 0, 0)]);
    }

    /// <summary>One of those vehicles, new or in place of one the model has.</summary>
    public void SetOwnVehicle(string name, string type, double scale)
    {
        var (kip, foot) = KipFoot(UnitsNow);
        if (OwnVehicle(type, scale, UnitsNow) is not { } own) throw Refused($"vehicle {name}: {type} at scale {scale}");
        SetConvertedVehicle(name, type, scale, own.Loads);
        var v = root.Field("BridgeMisc")!.Field("Vehicles")!.Items!.First(x => x.Field("Name")?.Text == name);
        SetText(v.Field("Type")!, type);
        var head = v.Items![2].Bytes;
        BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(1), own.Number);
        BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(5), own.Scale);
        if (type == "AML") return;
        // Its two single loads are 10 ft wide, as the lane load is.
        BinaryPrimitives.WriteDoubleLittleEndian(head.AsSpan(20), 18 * kip * scale / 20);
        BinaryPrimitives.WriteDoubleLittleEndian(head.AsSpan(28), 26 * kip * scale / 20);
        foreach (var at in new[] { 36, 40 }) BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(at), 5);
        foreach (var at in new[] { 44, 52 }) BinaryPrimitives.WriteDoubleLittleEndian(head.AsSpan(at), 10 * foot);
        head[60] = 1;
        foreach (var axle in v.Field("Axles")!.Items!) { axle.Items![4].Number = 5; SetDouble(axle.Items[6], 10 * foot); }
    }

    /// <summary>Turns a vehicle the model has into P1's HL-93K, its name, its place and the classes that hold it staying.</summary>
    public void MakeStandardVehicle(string name)
    {
        Unlocked();
        var vehicles = root.Field("BridgeMisc")?.Field("Vehicles")?.Items;
        var at = vehicles?.FindIndex(x => x.Field("Name")?.Text == name) ?? -1;
        if (at < 0) throw new InvalidDataException($"The file has no vehicle {name}.");
        var v = OwnHl93K();
        VehicleInUnits(name);
        SetText(v.Field("Name")!, name);
        vehicles![at] = v;
        NotProven($"vehicle {name} changed to SAP2000's HL-93K");
    }

    /// <summary>One of SAP2000's own vehicles, new or in place of one the model has, as the general vehicle SAP2000 makes of one (P2, P17b).</summary>
    public void SetConvertedVehicle(string name, string type, double scale, IReadOnlyList<VehicleLoad> loads, double allowance = 0)
    {
        SetGeneralVehicle(name, loads, false, true);
        var v = root.Field("BridgeMisc")!.Field("Vehicles")!.Items!.First(x => x.Field("Name")?.Text == name);
        LaneEdges(v, KipFoot(UnitsNow).Foot);
        VehicleInUnits(name);
        if (v.Field("Source") is { } source) SetText(source, "Program Default");
    }

    /// <summary>The widths SAP2000's own vehicles have (P1 and P17a: 3, 2, 3.048 and 1.8288): a lane load of 10 ft and wheels 6 ft apart.</summary>
    void OwnWidths(Value axle)
    {
        axle.Items![3].Number = 3; axle.Items[4].Number = 2;
        if (axle.Field("LoadType")!.Number == 3) SetDouble(axle.Field("MaxDistance")!, axle.Field("MinDistance")!.Double); // a fixed length is there twice (P1, P17a)
        var foot = KipFoot(UnitsNow).Foot;
        SetDouble(axle.Items[5], 10 * foot); SetDouble(axle.Items[6], 6 * foot);
    }

    /// <summary>What SAP2000 keeps of one of its own vehicles beside its loads: the H and HS trucks' scale (bytes 5 to 8, 15 of an H15-44; no other kind has one) and the
    /// dynamic allowance in percent (bytes 9 to 16), which the axle loads have in them already (V05, 2026-12-31).</summary>
    internal static (double Scale, double Allowance) StandardVehicleHead(Value v) => v.Items![2] is { Kind: Kind.Raw, Bytes.Length: 63 } head
        ? (BinaryPrimitives.ReadInt32LittleEndian(head.Bytes.AsSpan(5)) is > 0 and var n ? n : 1, BinaryPrimitives.ReadDoubleLittleEndian(head.Bytes.AsSpan(9))) : (1, 0);

    /// <summary>A general vehicle's number (1, bytes 1 to 4 after its type: P2, where P1's HL-93K has 8) and its three uses (bytes 17 to 19): negative
    /// moments at supports, interior reactions, other responses, in the order of SAP2000's form.</summary>
    static void VehicleHead(Value v, bool other)
    {
        if (v.Items![2] is not { Kind: Kind.Raw, Bytes.Length: 63 } head || head.Bytes[17] > 1 || head.Bytes[18] > 1 || head.Bytes[19] > 1) throw NoTemplate("a vehicle record of the shape SAP2000 26.3 saved");
        head.Bytes = (byte[])head.Bytes.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(head.Bytes.AsSpan(1), 1);
        head.Bytes[17] = head.Bytes[18] = 1; head.Bytes[19] = (byte)(other ? 1 : 0);
    }

    /// <summary>A vehicle of SAP2000's own made general before its loads change, as SAP2000 did with P1's HL-93K (P2): its type and number.</summary>
    static void MakeGeneral(Value v)
    {
        SetText(v.Field("Type")!, "GEN");
        VehicleHead(v, true);
    }
}
