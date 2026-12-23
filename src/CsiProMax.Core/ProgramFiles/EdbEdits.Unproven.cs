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
        if (IsSafe20 && !unproven.Contains(what)) unproven.Add(what);
    }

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
        if (!IsSafe20) throw Refused($"reversing floor {area}; no save of ETABS's own shows a floor reversed"); // ETABS itself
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
        NotProven($"floor {area} reversed");
    }
}
