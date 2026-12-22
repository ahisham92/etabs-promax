using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>General vehicles, a lane's other data, the floor vibration excitation sets and Moving Load Case Results Saved, from
/// SAP2000 26.3's own save S02 (SAPSAVES26, Ahmed's PC, 2026-12-22), and P2 and P17b for the four load length types.</summary>
public sealed partial class SdbEdits
{
    /// <summary>S02's VEH1 as its Vehicles 2 and 3 rows saved it: two Fixed Length loads of 10, 5 apart, User Defined.</summary>
    static readonly byte[] GeneralVehicleSeed = Convert.FromHexString("0109535F56656869636C650500000004564548310347454E0001000000000000000000000000000000010101000000000000000000000000000000000100000001000000000000000000F03F000000000000F03F0000010200000001020000000104535F57440100000003000000000000000000000000000000000024400100000001000000000000000000F03F000000000000F03F0000000000001440000000000000F03F0104535F57440100000003000000000000000000000000000000000024400100000001000000000000000000F03F000000000000F03F0000000000001440000000000000F03F00000000000000000108535F43757276654D010000000000000000000108535F43757276654D01000000000000000000000000000000000000000000000000000000000000000000000000000000000C5573657220446566696E6564000000000000F03F000000000000F03F000000000000F03F01000000010000000000000000000000000000000000000000000000F03F00000000000000000000000000003440000000000000F03F000000000000000001000000010000000101000000000000000000D03F01010000000000000000000000000000000000D03F000000000000D03F000000000000000009000000");

    /// <summary>One load of a general vehicle: its Load Length Type, uniform load, axle load, minimum and maximum distance.</summary>
    public sealed record VehicleLoad(string Type, double Uniform, double Axle, double Min, double Max);

    /// <summary>The Load Length Types by the number SAP2000 keeps (P2 against its Vehicles 3 rows).</summary>
    internal static readonly (long Code, string Word)[] LoadTypes = [(1, "Leading Load"), (2, "Trailing Load"), (3, "Fixed Length"), (4, "Variable Length")];

    /// <summary>Adds a general vehicle by its loads, with the class of its name SAP2000 makes for each vehicle, or gives a user
    /// defined one other loads (S02). Its loads are in the model's units.</summary>
    public void SetGeneralVehicle(string name, IReadOnlyList<VehicleLoad> loads, bool stayInLane)
    {
        Unlocked();
        if (loads.Count == 0) throw new ArgumentException("A general vehicle has at least one load.");
        if (stayInLane) throw Refused($"vehicle {name}: Vehicle Remains Fully in Path (in every save it is No)");
        var misc = root.Field("BridgeMisc");
        var vehicles = misc?.Field("Vehicles") ?? throw NoTemplate("the vehicles' place");
        var classes = misc.Field("VehicleClasses") ?? throw NoTemplate("the vehicle classes' place");
        vehicles.Items ??= [];
        classes.Items ??= [];
        var v = vehicles.Items.Find(x => x.Field("Name")?.Text == name);
        if (v is null)
        {
            if (classes.Items.Any(c => c.Field("Name")?.Text == name)) throw new InvalidDataException($"The model already has a vehicle class {name}.");
            v = Model.Layouts.ReadRecord(GeneralVehicleSeed, Model.Version);
            SetText(v.Field("Name")!, name);
            vehicles.Items.Add(v);
            Count(vehicles);
            var c = Model.Layouts.ReadRecord(VehicleClassSeed, Model.Version);
            SetText(c.Field("Name")!, name);
            c.Field("Vehicles")!.Items![0].Field("Vehicle")!.Number = vehicles.Items.Count;
            classes.Items.Add(c);
            Count(classes);
        }
        else if (v.Field("Type")?.Text != "GEN" || v.Field("Source")?.Text != "User Defined") throw Refused($"changing vehicle {name}, one of SAP2000's own (only a user defined general vehicle's loads are in the saves)");
        var list = v.Field("Axles")!;
        var seed = Model.Layouts.ReadRecord(GeneralVehicleSeed, Model.Version).Field("Axles")!.Items![0];
        list.Items = loads.Select(l =>
        {
            var x = Clone(seed);
            var code = LoadTypes.FirstOrDefault(t => t.Word.Equals(l.Type, StringComparison.OrdinalIgnoreCase)).Code;
            if (code == 0) throw new ArgumentException($"{l.Type} is not one of SAP2000's load length types.");
            x.Field("LoadType")!.Number = code;
            SetDouble(x.Field("Uniform")!, l.Uniform);
            SetDouble(x.Field("Axle")!, code == 2 ? 0 : l.Axle);
            // P2: a leading and a trailing load have no distance. S02: a fixed length keeps the maximum 1 it was made with.
            SetDouble(x.Field("MinDistance")!, code >= 3 ? l.Min : 0);
            SetDouble(x.Field("MaxDistance")!, code == 4 ? l.Max : code == 3 ? 1 : 0);
            return x;
        }).ToList();
        Count(list);
        v.Field("NumAxles")!.Number = loads.Count;
    }

    /// <summary>A lane's discretization and colour (S02, P23b: DiscSpan is the switch before DiscLane, its factor 4 when never used).
    /// Every save has the same length along and across, so two different ones are refused: which comes first is not seen.</summary>
    public void SetLaneData(string name, double along, double across, bool span, double spanFactor, bool lane, double laneFactor, long color)
    {
        Unlocked();
        var l = root.Field("BridgeMisc")?.Field("Lanes")?.Items?.Find(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no lane {name}.");
        if (along <= 0 || across <= 0 || spanFactor <= 0 || laneFactor <= 0) throw new ArgumentException("A lane's discretization lengths and factors are above 0.");
        if (Math.Abs(along - across) > 1e-9 * along) throw Refused($"lane {name} with another discretization length along than across");
        SetDouble(l.Field("DiscAlong")!, along);
        SetDouble(l.Field("DiscAcross")!, across);
        l.Field("DiscSpan")!.Number = span ? 1 : 0;
        l.Field("DiscLane")!.Number = lane ? 1 : 0;
        SetDouble(l.Field("DiscSpanFac")!, spanFactor);
        SetDouble(l.Field("DiscLaneFac")!, laneFactor);
        l.Field("Color")!.Number = color;
    }

    /// <summary>Adds or changes a floor vibration excitation set (S02's exset): Walking, its joints, function and modal case by
    /// name, the last frequency a whole number.</summary>
    public void SetFloorVibrationSet(string name, string excitation, string response, string function, string modal, double damping, double last)
    {
        Unlocked();
        if (last != Math.Floor(last) || last <= 0) throw Refused($"floor vibration set {name} with a last frequency of {last} (SAP2000 keeps a whole number)");
        foreach (var j in new[] { excitation, response })
            if (!List("Points").Any(p => p.Field("Name")?.Text == j)) throw new InvalidDataException($"The model has no joint {j}.");
        if (!List("LoadCases").Any(c => c.Field("Name")?.Text == modal)) throw new InvalidDataException($"The model has no load case {modal}.");
        var list = FloorVibrationList();
        var x = list.Items!.Find(r => r.Field("Name")?.Text == name);
        if (x is null) { x = Blank("FloorVibrationExcitationData", 1); list.Items.Add(x); Count(list); }
        SetText(x.Field("Name")!, name);
        SetText(x.Field("ExcitationJoint")!, excitation);
        SetText(x.Field("ResponseJoint")!, response);
        SetText(x.Field("Function")!, function);
        SetText(x.Field("ModalCase")!, modal);
        x.Field("Active")!.Number = 1;
        x.Field("Type")!.Number = 1;
        x.Field("LastFrequency")!.Number = (long)last;
        SetDouble(x.Field("Damping")!, damping);
    }

    /// <summary>Deletes a floor vibration excitation set; nothing refers to one.</summary>
    public void DeleteFloorVibrationSet(string name)
    {
        Unlocked();
        var list = FloorVibrationList();
        if (list.Items!.RemoveAll(r => r.Field("Name")?.Text == name) == 0) throw new InvalidDataException($"The model has no floor vibration excitation set {name}.");
        Count(list);
    }

    Value FloorVibrationList()
    {
        List("FloorVibrations", true);
        return root.Field("FloorVibrations")!;
    }

    /// <summary>The results a group is picked for in Moving Load Case Results Saved, by SAP2000's own field names.</summary>
    internal static readonly string[] MovingResultGroups = ["Displs", "Reactions", "Frames", "ShellRes", "ShellStr", "PlnAsoStr", "SolidStr", "LinkFD"];

    /// <summary>Moving Load Case Results Saved (S02): whether section cuts are saved, and the refinement level (0 Exact).</summary>
    public void SetMovingResultsSaved(bool sectionCuts, int refinement)
    {
        Unlocked();
        var br = root.Field("BR") ?? throw NoTemplate("Moving Load Case Results Saved's place");
        br.Field("SectionCuts")!.Number = sectionCuts ? 1 : 0;
        br.Field("RefinementLevel")!.Number = refinement;
    }
}
