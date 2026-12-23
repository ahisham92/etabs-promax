using CsiProMax.E2k;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// What is written into SAFE 20.1's file without a save of SAFE's own to show it (Ahmed 2026-12-23: "try to find solutions
/// without saves as we're waiting too much"). Each comes from the nearest evidence, ETABS's own save of the same record or
/// the order of SAFE's own table, and is read back like every other change, but only SAFE opening the file proves it. The
/// writer names each here, and the save says so to the engineer. When a SAFE save shows one, its NotProven line goes.
/// </summary>
public sealed partial class EdbEdits
{
    readonly List<string> unproven = [];

    /// <summary>The changes of this save that no save of SAFE's own shows, each named once.</summary>
    public IReadOnlyList<string> Unproven => unproven;

    void NotProven(string what)
    {
        if ((IsSafe20 || IsSafe227) && !unproven.Contains(what)) unproven.Add(what);
    }

    /// <summary>The same on an ETABS file, for a change only the writer can tell apart from the proven one (Ahmed 2026-12-23).</summary>
    void NotProvenInEtabs(string what)
    {
        if (!unproven.Contains(what)) unproven.Add(what);
    }

    /// <summary>The same for a change SAFE 20.1 has read from our own file since (Ehab 2026-12-23, issue 784: 30 of the 33 changes
    /// of safe20-not-proven.FDB came back as they were made): said on a SAFE 22.7 file only, which nobody has opened yet.</summary>
    void NotProvenIn227(string what)
    {
        if (IsSafe227) NotProven(what);
    }

    /// <summary>A SAFE 22.7 file (format 23.01), which takes ETABS 23.2's steps (Safe227Records).</summary>
    internal bool IsSafe227 => Safe227Records.Is(Model.File.Program, Model.Version);

    /// <summary>New sections and slab properties whose notional size the Engine was given no value for keep the program's
    /// own (automatic), not the user value of the section they were copied from: every section of Ahmed's SAFE 22.7
    /// models has a user value of 1, and so has every section of ETABS's Example01 (2026-12-23: a new steel I there was refused
    /// for it). <paramref name="definitions"/> are their lines' first two words.</summary>
    internal void AutoNotional(IReadOnlyCollection<string> definitions, bool keepValue)
    {
        foreach (var (cls, word) in new[] { ("FrameSection", "FRAMESECTION "), ("ShellProperty", "SHELLPROP ") })
            foreach (var record in Model.Section(PropertiesSection).Items!.Where(l => l.Items is { Count: > 0 } i && i[0].Class == cls).SelectMany(l => l.Items!))
                if (record.Field("Name")?.Text is { } name && definitions.Contains(word + E2kText.Quote(name)) && record.Field("TimeDependent") is { Items: { Count: > 1 } time } && time[0].Number == 1)
                {
                    time[0].Number = 0;
                    // ETABS's own automatic value: a rectangle's area over half its way round, 1 on a steel section or a trapezoid.
                    if (!keepValue && cls == "FrameSection" && record.Format == 19 && record.Field("Shape")!.Number is not SdShape and var shape)
                        SetDouble(time[1], shape == RectangleShape && record.Field("T3")!.Double is var d && record.Field("T2")!.Double is var b ? d * b / (d + b) : 1);
                }
    }

    /// <summary>What a new frame in a SAFE 22.7 file keeps of its own instead of the frame it was copied from, as the program
    /// gives one: automatic end offsets, the insertion point of its kind (top centre for a beam, centroid for the rest) with the
    /// stiffness not transformed, and a beam's output stations every 0.5 m (24 in). Every frame of Ahmed's SAFE 22.7 models
    /// has offsets of 0 typed in, a transformed stiffness and three stations.</summary>
    void Safe227NewFrame(Value frame)
    {
        var f = frame.Items!;
        var auto = frame.Field("AutoOffset")!;
        auto.Number = 1;
        for (var k = 1; k <= 24; k++) Zero(f[f.IndexOf(auto) + k]);
        var cardinal = frame.Field("CardinalPoint")!;
        var beam = f[FKind].Number == BeamKind;
        cardinal.Number = beam ? 8 : 10;
        f[f.IndexOf(cardinal) + 1].Number = 0;
        frame.Field("StationBySpacing")!.Number = beam ? 1 : 0;
        frame.Field("MinNumSta")!.Number = 3;
        // Length units by their place in EdbModel.LengthUnits: IN 1, FT 2, MICRON 3, MM 4, CM 5, M 6.
        if (beam) SetDouble(frame.Field("MaxStaSpacing")!, Model.Section(1).Items![1].Items![1].Number switch { 1 => 24, 2 => 2, 3 => 500000, 4 => 500, 5 => 50, _ => 0.5 });
    }

    /// <summary>A new frame in SAFE 20.1's file has nothing assigned, whatever the column it was copied from has: no added mass,
    /// partial fixity, joint offsets or line spring, automatic end offsets, and the insertion point and stations of RC-PN's own
    /// columns, which have nothing assigned (cardinal point 10, not mirrored, three stations).</summary>
    void Safe20NewFrame(Value frame)
    {
        var f = frame.Items!;
        foreach (var record in new[] { frame.Field("Mass"), frame.Field("Fixity"), f[FAt(FOffset)] })
            if (record is { Class: not null }) f[f.IndexOf(record)] = new Value { Kind = record.Kind, Name = record.Name };
        f[FLineSpring].Number = 0;
        frame.Field("AutoOffset")!.Number = 1;
        for (var k = 31; k <= 47; k++) Zero(f[k]);
        var cardinal = frame.Field("CardinalPoint")!;
        cardinal.Number = 10;
        f[f.IndexOf(cardinal) + 1].Number = 0;
        f[MirrorAt(frame)].Number = 0;
        f[FStations].Number = f[FMinStations].Number = 3;
        f[FStationsByLength].Number = 0;
    }

    /// <summary>A new frame that copies one of SAFE 22.7's own: its end offsets typed, its insertion point as the file words it
    /// (0 in a column that has none) and the stiffness transform; its stations are Safe227Stations.</summary>
    internal void Safe227CopiedFrame(string frame, (double I, double J, double Rigid) offsets, double? cardinal, bool transform)
    {
        SetEndOffsets(frame, offsets.I, offsets.J, offsets.Rigid);
        var record = FindFrame(frame);
        var point = record.Field("CardinalPoint")!;
        point.Number = (long)(cardinal ?? 10);
        record.Items![record.Items.IndexOf(point) + 1].Number = transform ? 1 : 0;
        Changed();
    }

    /// <summary>A new frame's output stations as the frame it copies has them: at a maximum spacing (a column too), or at a
    /// least number (3 in every frame of Ahmed's models, which a new frame starts with).</summary>
    internal void Safe227Stations(string frame, double? spacing, double? least)
    {
        var record = FindFrame(frame);
        var now = record.Field("MinNumSta")!.Number;
        if (spacing is { } s) SetNewFrameStationSpacing(frame, s);
        else if (least is { } n && n != now)
        {
            if (n != Math.Floor(n)) throw Refused($"{N(n)} output stations");
            SetMinimumStations(frame, (int)n);
        }
        else record.Field("StationBySpacing")!.Number = 0;
        Changed();
    }

    /// <summary>A step no save of ETABS shows, found only as it is written: said by the save in any program's file.</summary>
    void NoSaveShows(string what) { if (!unproven.Contains(what)) unproven.Add(what); }

    internal void SayNotProven(string what) => NotProven(what);

    /// <summary>A frame field by ETABS 23.2's place in Frame@17, from its curve end flags (127) on: SAFE 20.1's Frame@14
    /// has the same fields there 8 places earlier (its AutoMesh 142 for 150, Hinge 136 for 144, point loads 137 for 145).</summary>
    int FAt(int place) => IsSafe20 && place >= FMadeByCoordinates ? place - 8 : place;

    /// <summary>The output stations of a new frame that has one per maximum spacing: SAFE 20.1 counts whole spacings only (AddFrame).</summary>
    long NewStations(double length, List<Value> f)
    {
        var spacings = length / f[FMaxStation].Double;
        return Math.Max((long)(IsSafe20 ? Math.Floor(spacings + 1e-9) : Math.Ceiling(spacings)) + 2, f[FMinStations].Number);
    }

    /// <summary>
    /// A flat floor's corners put the other way round (Edit > Edit Shells > Reverse Local 3 Axis) in SAFE 20.1's file. The
    /// evidence is ETABS 23.2's: a wall reversed (G03, E6) keeps its record and takes its joints in the new order, and a
    /// floor drawn clockwise (E5, R13) has axes 1 and 3 turned over with its area, polar moment and corner areas positive.
    /// The bay's plan points follow. What the floor keeps for each corner or edge moves with that corner or edge.
    /// </summary>
    /// <param name="order">For each new corner, the old corner (from 0) it was.</param>
    public void ReverseFloor(string area, IReadOnlyList<int> order)
    {
        if (!IsSafe20 && !IsSafe227) throw Refused($"reversing floor {area}; no save of ETABS's own shows a floor reversed"); // ETABS itself
        var shells = List(ObjectsSection, ShellList, "areas");
        var joints = List(ObjectsSection, JointList, "joints");
        var shell = FindArea(area);
        var f = shell.Items!;
        var n = order.Count;
        if (f[SKind].Number != FloorKind || f[SNumPoints].Number != n || n != 4 || f[SJoints].Items is not { Count: 4 } slots) throw Refused($"reversing area {area}, which is not a floor of four corners");
        if (f[SAxes].Items is not { Count: 9 } axes) throw NoTemplate($"area {area}'s local axes");
        var list = f[SBayList].Number;
        if (list != FloorBayKind) throw Refused($"reversing area {area}, which stands on no floor bay");
        var bays = FloorBays();
        var at = f[SBay].Number;
        if (shells.Any(o => o != shell && o.Items![SBayList].Number == list && o.Items[SBay].Number == at)) throw Refused($"reversing floor {area}, whose bay another floor stands on too");
        var bay = bays[(int)at - 1].Items!;
        if (bay[5].Items is not { Count: 4 } || bay[6].Items is not { Count: 4 }) throw NoTemplate($"floor {area}'s bay");

        // The edge from new corner k to k + 1 is the old edge between the same two corners.
        var edges = Enumerable.Range(0, n).Select(k => (A: order[k], B: order[(k + 1) % n])).Select(e => (e.A + 1) % n == e.B ? e.A : e.B).ToArray();
        void Turn(List<Value>? items, IReadOnlyList<int> by)
        {
            if (items is not { Count: 4 }) return;
            var was = items.ToArray();
            for (var k = 0; k < 4; k++) items[k] = was[by[k]];
        }
        Turn(slots, order);
        Turn(bay[5].Items, order);
        Turn(bay[6].Items, order);
        // Fields 57 and 62 hold the same number at every corner of SAFE's own floors, so which of the two they follow is not seen.
        foreach (var k in new[] { 57, 62, 112 })
            if (f[k].Items is { Count: 4 } same && same.Any(v => v.Kind != same[0].Kind || v.Number != same[0].Number)) throw Refused($"reversing floor {area}, which holds values of its own at its corners (field {k})");
        Turn(shell.Field("JointOffsets")?.Items ?? f[115].Items, order);
        Turn(EdgeReleases(shell), edges);
        FloorShape(f, joints);
        foreach (var k in new[] { 0, 2, 3, 5, 6, 8 }) SetDouble(axes[k], 0 - axes[k].Double);
        Changed();
        NotProvenIn227($"floor {area} reversed");
    }
}
