using System.Globalization;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>Standard vehicles (Define > Bridge Loads > Vehicles), from SAP2000 26.3's own save P1 (pc-captures/tonight,
/// 2026-12-14: P1b added HL-93K "CPM-HL93", scale 1, through the "Vehicles 1 - Standard" table on P01). SAP2000 kept the
/// vehicle (S_Vehicle, its axles in the model's units) and made a vehicle class of the same name with it at scale 1.</summary>
public sealed partial class SdbEdits
{
    static readonly byte[] VehicleSeed = Convert.FromHexString("0109535F56656869636C65050000000843504D2D484C393306484C2D39334B0008000000000000000000000000000000010101000000000000000000000000000000000100000001000000000000000000F03F000000000000F03F0000010400000001040000000104535F57440100000001000000A6E850F7437AEE3FA3B4ED6AA8070D400300000002000000FCA9F1D24D620840FCCBEEC9C342FD3F000000000000000000000000000000000104535F57440100000003000000A6E850F7437AEE3FA3B4ED6AA8072D400300000002000000FCA9F1D24D620840FCCBEEC9C342FD3FFDF675E09C111140FDF675E09C1111400104535F57440100000004000000A6E850F7437AEE3FA3B4ED6AA8072D400300000002000000FCA9F1D24D620840FCCBEEC9C342FD3FFDF675E09C1111407D3F355EBA4922400104535F57440100000002000000A6E850F7437AEE3F00000000000000000300000002000000FCA9F1D24D620840FCCBEEC9C342FD3F0000000000000000000000000000000000000000000000000108535F43757276654D010000000000000000000108535F43757276654D0100000000000000000000000000000000F03FFD87F4DBD781D33FFD87F4DBD781E33F0000000000000F50726F6772616D2044656661756C74000000000000F03F000000000000F03F000000000000F03F01000000010000000000000000000000000000000000000000000000F03F00000000000000000000000000003440000000000000F03F000000000000000001000000010000000101000000000000000000D03F01010000000000000000000000000000000000D03F000000000000D03F000000000000000009000000");
    static readonly byte[] VehicleClassSeed = Convert.FromHexString("0108535F56436C617373010000000843504D2D484C393300010100000001010000000104535F56430100000001000000000000000000F03F");

    /// <summary>P1's units (StartUp field 0): 12 is Tonf, m, C. The axle loads and spacings are kept in the model's units,
    /// and no save shows them in another unit, so a model in other units is refused.</summary>
    const long VehicleUnits = 12;

    /// <summary>Whether a vehicle record's bytes after its name are P1's HL-93K at scale 1 (the seed's header and name
    /// take its first 24 bytes).</summary>
    internal static bool IsSeedVehicle(Value v)
    {
        if (v.Field("Type")?.Text != "HL-93K" || v.Field("Name")?.Text is not { } name) return false;
        using var ms = new MemoryStream();
        RecordReader.Write(v, ms);
        var b = ms.ToArray();
        var at = 15 + 1 + System.Text.Encoding.UTF8.GetByteCount(name);
        return b.Length > at && b.AsSpan(at).SequenceEqual(VehicleSeed.AsSpan(24));
    }

    /// <summary>Adds standard vehicle HL-93K at scale 1 and SAP2000's class of the same name holding it (P1).</summary>
    public void AddStandardVehicle(string name, string type, double scale)
    {
        Unlocked();
        if (type != "HL-93K" || Math.Abs(scale - 1) > 1e-12) throw Refused($"vehicle {name}: {type} at scale {scale}; only HL-93K at scale 1 is in the saves (P1)");
        if (root.Field("StartUp")?.Items?[0].Number != VehicleUnits) throw Refused($"vehicle {name} in a model whose units are not Tonf, m (the save's), since its axle loads are kept in the model's units");
        var misc = root.Field("BridgeMisc");
        var vehicles = misc?.Field("Vehicles") ?? throw NoTemplate("the vehicles' place");
        var classes = misc.Field("VehicleClasses") ?? throw NoTemplate("the vehicle classes' place");
        vehicles.Items ??= [];
        classes.Items ??= [];
        if (vehicles.Items.Any(v => v.Field("Name")?.Text == name) || classes.Items.Any(c => c.Field("Name")?.Text == name))
            throw new InvalidDataException($"The model already has a vehicle or vehicle class {name}.");
        var v = Model.Layouts.ReadRecord(VehicleSeed, Model.Version);
        SetText(v.Field("Name")!, name);
        vehicles.Items.Add(v);
        Count(vehicles);
        var c = Model.Layouts.ReadRecord(VehicleClassSeed, Model.Version);
        SetText(c.Field("Name")!, name);
        c.Field("Vehicles")!.Items![0].Field("Vehicle")!.Number = vehicles.Items.Count;
        classes.Items.Add(c);
        Count(classes);
    }

    /// <summary>Adds a vehicle class of one vehicle at scale 1, as the Vehicles 4 - Vehicle Classes import does (P17a,
    /// 2026-12-16: CPM-CLASS holding CPM-HL, after the class SAP2000 made of the vehicle's own name): P1's class record
    /// with the class's name and the vehicle's place. A class of more vehicles or another scale was not in the saves.</summary>
    public void AddVehicleClass(string name, string vehicle, double scale)
    {
        Unlocked();
        SetVehicleClass(name, [(vehicle, scale)]);
    }

    /// <summary>Adds a vehicle class, or gives one the model has other vehicles: one record of <see cref="VehicleClassSeed"/> for each vehicle, with
    /// its place and scale. The saves show one vehicle at scale 1 (P17a); more, other scales and a changed class are not proven.</summary>
    public void SetVehicleClass(string name, IReadOnlyList<(string Vehicle, double Scale)> held)
    {
        Unlocked();
        if (held.Count == 0) throw new ArgumentException("A vehicle class holds a vehicle.");
        var misc = root.Field("BridgeMisc");
        var vehicles = misc?.Field("Vehicles")?.Items ?? [];
        var classes = misc?.Field("VehicleClasses") ?? throw NoTemplate("the vehicle classes' place");
        classes.Items ??= [];
        var c = classes.Items.Find(x => x.Field("Name")?.Text == name);
        if (c is not null || held.Count > 1 || Math.Abs(held[0].Scale - 1) > 1e-12) NotProven($"vehicle class {name} {(c is null ? "of" : "changed to")} {string.Join(", ", held.Select(h => $"{h.Vehicle} x {h.Scale.ToString(CultureInfo.InvariantCulture)}"))}");
        if (c is null)
        {
            c = Model.Layouts.ReadRecord(VehicleClassSeed, Model.Version);
            SetText(c.Field("Name")!, name);
            classes.Items.Add(c);
            Count(classes);
        }
        var list = c.Field("Vehicles")!;
        var seed = Model.Layouts.ReadRecord(VehicleClassSeed, Model.Version).Field("Vehicles")!.Items![0];
        list.Items = held.Select(h =>
        {
            var place = vehicles.FindIndex(v => v.Field("Name")?.Text == h.Vehicle);
            if (place < 0) throw new InvalidDataException($"The model has no vehicle {h.Vehicle}.");
            var x = Clone(seed);
            x.Field("Vehicle")!.Number = place + 1;
            SetDouble(x.Items!.First(i => i.Kind == Kind.Double), h.Scale);
            return x;
        }).ToList();
        Count(list);
        if (c.Items!.FirstOrDefault(x => x.Name?.StartsWith("Num", StringComparison.Ordinal) == true) is { } count) count.Number = held.Count;
    }

    /// <summary>Deletes a vehicle class no moving load case uses; the cases' places after it move down one, as <see cref="DeleteVehicle"/>
    /// moves them. No save shows a class deleted on its own.</summary>
    public void DeleteVehicleClass(string name)
    {
        Unlocked();
        var holder = root.Field("BridgeMisc")?.Field("VehicleClasses");
        var at = holder?.Items?.FindIndex(x => x.Field("Name")?.Text == name) ?? -1;
        if (at < 0) throw new InvalidDataException($"The model has no vehicle class {name}.");
        var assigned = (root.Field("LoadCases")?.Items ?? []).SelectMany(x => x.Field("MovingAssignments")?.Items ?? []).Select(a => a.Field("Class")).OfType<Value>().ToList();
        if (assigned.Exists(a => a.Number == at + 1)) throw Refused($"deleting vehicle class {name}, which a moving load case uses");
        foreach (var a in assigned) if (a.Number > at + 1) a.Number--;
        holder!.Items!.RemoveAt(at);
        if (holder.Items.Count == 0) { holder.Items = null; holder.Rows = holder.Columns = 0; } else Count(holder);
        NotProven($"vehicle class {name} deleted");
    }

    /// <summary>Deletes a vehicle with the class of its name that holds only it (as AddStandardVehicle made them). Classes name
    /// vehicles by place and moving cases classes: the later places move down one (X8e2 of X8e1, 2026-12-22: the second of three;
    /// the cases' places by analogy, as every other place in the file). One another class or a moving case uses is refused.</summary>
    public void DeleteVehicle(string name)
    {
        Unlocked();
        var misc = root.Field("BridgeMisc");
        var vehicles = misc?.Field("Vehicles")?.Items ?? throw new InvalidDataException($"The file has no vehicle {name}.");
        var classes = misc!.Field("VehicleClasses")?.Items ?? [];
        var v = vehicles.FindIndex(x => x.Field("Name")?.Text == name) + 1;
        if (v == 0) throw new InvalidDataException($"The file has no vehicle {name}.");
        var c = classes.FindIndex(x => x.Field("Name")?.Text == name) + 1;
        IEnumerable<Value> Held(Value cls) => (cls.Field("Vehicles")?.Items ?? []).Select(x => x.Field("Vehicle")).OfType<Value>();
        if (c == 0 || Held(classes[c - 1]).Count() != 1 || Held(classes[c - 1]).First().Number != v || classes.Where((_, i) => i != c - 1).Any(x => Held(x).Any(n => n.Number == v)))
            throw Refused($"deleting vehicle {name}, which another vehicle class holds");
        var assigned = (root.Field("LoadCases")?.Items ?? []).SelectMany(x => x.Field("MovingAssignments")?.Items ?? []).Select(a => a.Field("Class")).OfType<Value>().ToList();
        if (assigned.Exists(a => a.Number == c)) throw Refused($"deleting vehicle {name}, whose class a moving load case uses");
        foreach (var a in assigned) if (a.Number > c) a.Number--;
        vehicles.RemoveAt(v - 1);
        Count(misc.Field("Vehicles")!);
        classes.RemoveAt(c - 1);
        Count(misc.Field("VehicleClasses")!);
        foreach (var n in classes.SelectMany(Held)) if (n.Number > v) n.Number--;
    }
}
