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
    public void SetGeneralVehicle(string name, IReadOnlyList<VehicleLoad> loads, bool stayInLane, bool ownWidths = false)
    {
        Unlocked();
        if (loads.Count == 0) throw new ArgumentException("A general vehicle has at least one load.");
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
        // One of SAP2000's own becomes a general vehicle, as its Convert To General Vehicle does (P2).
        else if (v.Field("Type")?.Text != "GEN") { MakeGeneral(v); ownWidths = true; }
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
            if (ownWidths) OwnWidths(x);
            return x;
        }).ToList();
        Count(list);
        v.Field("NumAxles")!.Number = loads.Count;
        v.Field("StayInLane")!.Number = stayInLane ? 1 : 0;
    }

    /// <summary>A lane's discretization and colour (S02, P23b: DiscSpan is the switch before DiscLane, its factor 4 when never used).
    /// W4: the length along the lane is first; its load group by place, 0 for Default; its edges a byte each, 1 when exterior (W12 the right one).</summary>
    public void SetLaneData(string name, double along, double across, bool span, double spanFactor, bool lane, double laneFactor, long color, string group = "Default", bool leftExterior = false, bool rightExterior = false)
    {
        Unlocked();
        var l = root.Field("BridgeMisc")?.Field("Lanes")?.Items?.Find(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no lane {name}.");
        if (along <= 0 || across <= 0 || spanFactor <= 0 || laneFactor <= 0) throw new ArgumentException("A lane's discretization lengths and factors are above 0.");
        var place = group.Equals("Default", StringComparison.OrdinalIgnoreCase) ? 0 : List("Groups").FindIndex(x => x.Field("Name")?.Text == group) + 1;
        if (place == 0 && !group.Equals("Default", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException($"The model has no group {group}.");
        l.Field("LoadGroup")!.Number = place;
        l.Field("LeftEdge")!.Number = leftExterior ? 1 : 0;
        l.Field("RightEdge")!.Number = rightExterior ? 1 : 0;
        SetDouble(l.Field("DiscAlong")!, along);
        SetDouble(l.Field("DiscAcross")!, across);
        l.Field("DiscSpan")!.Number = span ? 1 : 0;
        l.Field("DiscLane")!.Number = lane ? 1 : 0;
        SetDouble(l.Field("DiscSpanFac")!, spanFactor);
        SetDouble(l.Field("DiscLaneFac")!, laneFactor);
        l.Field("Color")!.Number = color;
    }

    /// <summary>Adds or changes a floor vibration excitation set (S02's exset): Walking, its joints, function and modal case by
    /// name, the last frequency a whole number. No function: a set that is not Active, whose number no save has (0, not proven).</summary>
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
        x.Field("Active")!.Number = function.Length > 0 ? 1 : 0;
        if (function.Length == 0) NotProven($"floor vibration set {name} that is not Active");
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

    /// <summary>Where BR's field 1 keeps the group of a kind of result: the reactions' at byte 0 (X10a), the frame forces' at 4 (X10b, 2026-12-22),
    /// then the shell resultants', shell stresses', plane and asolid, solid and link ones' (Y7a to Y7e, 2026-12-23).</summary>
    internal static readonly (string Field, int At)[] MovingResultPlaces = [("Reactions", 0), ("Frames", 4), ("ShellRes", 8), ("ShellStr", 12), ("PlnAsoStr", 16), ("SolidStr", 20), ("LinkFD", 24)];

    /// <summary>Where the corresponding values of each kind but the frame forces are (the block of BR and the byte), not proven: the frame
    /// forces' switch (W8) has one of two kinds before it and five after it, in the order of the groups.</summary>
    internal static readonly (string Field, int Block, int At)[] MovingResultCorrespondence = [("DisplsC", 1, 29), ("ReactionsC", 1, 30), ("ShellResC", 3, 0), ("ShellStrC", 3, 1), ("PlnAsoStrC", 3, 2), ("SolidStrC", 3, 3), ("LinkFDC", 3, 4)];

    /// <summary>Moving Load Case Results Saved: whether section cuts are saved and the refinement level, 0 Exact (S02); the group
    /// displacements, reactions and frame forces are kept for (W8, X10a, X10b), corresponding values of frame forces, and loads allowed to reduce the response (W8).</summary>
    public void SetMovingResultsSaved(bool sectionCuts, int refinement, string displacements = "ALL", bool frameCorrespondence = false, bool reduce = false, IReadOnlyDictionary<string, string>? groups = null)
    {
        Unlocked();
        var br = root.Field("BR") ?? throw NoTemplate("Moving Load Case Results Saved's place");
        br.Field("SectionCuts")!.Number = sectionCuts ? 1 : 0;
        br.Field("RefinementLevel")!.Number = refinement;
        int Group(string name) => name.Equals("ALL", StringComparison.OrdinalIgnoreCase) ? 1 : name.Equals("None", StringComparison.OrdinalIgnoreCase) ? NoGroup() : List("Groups").FindIndex(x => x.Field("Name")?.Text == name) is var at and >= 0 ? at + 1
            : throw new InvalidDataException($"The model has no group {name}.");
        // A result that is not saved: no group, 0, as SAP2000 numbers what is not there.
        int NoGroup() { NotProven("Moving Load Case Results Saved with a kind of result not saved"); return 0; }
        var group = Group(displacements);
        if (br.Items![1].Bytes.Length != 31 || br.Items[3].Bytes.Length != 5) throw NoTemplate("Moving Load Case Results Saved's own places");
        foreach (var (field, block, at) in MovingResultCorrespondence)
        {
            var on = groups?.GetValueOrDefault(field) == "Yes";
            if (on) NotProven("Moving Load Case Results Saved with corresponding values of anything but frame forces");
            if (on || br.Items[block].Bytes[at] != 0) SetBytes(br.Items[block], at, [(byte)(on ? 1 : 0)]);
        }
        foreach (var (field, at) in MovingResultPlaces) SetBytes(br.Items![1], at, BitConverter.GetBytes(Group(groups?.GetValueOrDefault(field) is { Length: > 0 } g ? g : "ALL")));
        (br.Field("DisplacementGroup") ?? throw NoTemplate("Moving Load Case Results Saved's displacement group")).Number = group;
        br.Field("FrameCorrespondence")!.Number = frameCorrespondence ? 1 : 0;
        br.Field("Reduce")!.Number = reduce ? 1 : 0;
    }
}
