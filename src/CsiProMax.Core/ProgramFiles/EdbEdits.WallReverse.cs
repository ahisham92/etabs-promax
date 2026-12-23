using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>Edit > Edit Shells > Reverse Wall Local 3 Axis in ETABS 23.2's own file (G03 and E6 of pc-captures/tonight,
/// Ahmed 2026-12-14).</summary>
public sealed partial class EdbEdits
{
    /// <summary>Reverses an upright wall, as ETABS 23.2 Ultimate saved it twice: G03 (W1, the only wall bay, on G02a) and
    /// E6 (CPM-W1 on bay W2 of eight). The wall keeps its place in the list, its section, loads and the rest; only these
    /// change: its two bottom joints swap and so do its two top ones (3 6 6 3 to 6 3 3 6 in the .e2k), its local axes
    /// are worked from the new first corner (axis 1 turns round, 2 stays up, 3 = 1 x 2: [-1 0 0 0 0 1 0 1 -0] in both
    /// saves), its edges, tributary areas and centre stay as they were (ETABS left them), and it moves to a new wall bay
    /// at the end of the list, a copy of its old one with the corners swapped the same way, a new GUID, left selected,
    /// under the lowest free W label counted with the old bay still there (W2 in G03, W9 in E6) or
    /// <see cref="NewLabel"/>. The old bay goes (E6: the walls on the bays after it moved down one). A bay another wall
    /// stands on, a sloping wall or one not bottom, bottom, top, top is refused: no save shows them. Returns the label.</summary>
    public string ReverseWall(string area)
    {
        if (IsSafe20) throw Refused($"reversing wall {area} in SAFE 20.1's file; only ETABS 23.2's own saves of a reverse are known");
        var shells = List(ObjectsSection, ShellList, "areas");
        var joints = List(ObjectsSection, JointList, "joints");
        var shell = Find(shells, SName, area, "area", "Shell", ShellFormat);
        var f = shell.Items!;
        if (f[SKind].Number != WallKind || f[SBayList].Number != WallBayKind || shell.Field("Opening")?.Number is not (null or 0) || f[SNumPoints].Number != 4)
            throw Refused($"reversing area {area}, which is not a wall of four corners; ETABS's own saves (G03, E6) reversed walls");
        if (shell.Field("Kind")?.Number is not (null or 1)) throw Refused($"reversing wall {area}, which slopes; ETABS's own saves (G03, E6) reversed upright walls");
        var slots = f[SJoints].Items!;
        if (slots.Count < 4) throw NoTemplate("a wall's four joints");
        var c = slots.Take(4).Select(s => Item(joints, (int)s.Number, "joint").Items!).Select(j => (X: j[JX].Double, Y: j[JY].Double, Z: j[JZ].Double)).ToArray();
        bool Near(double a, double b) => Math.Abs(a - b) <= 1e-9 * Math.Max(1, Math.Abs(a));
        if (!Near(c[0].Z, c[1].Z) || !Near(c[2].Z, c[3].Z) || c[2].Z <= c[0].Z || !Near(c[1].X, c[2].X) || !Near(c[1].Y, c[2].Y) || !Near(c[0].X, c[3].X) || !Near(c[0].Y, c[3].Y))
            throw Refused($"reversing wall {area}, whose joints are not bottom, bottom, top, top in one upright rectangle");
        if (f[SAxes].Items is not { Count: 9 } axes || axes[7].Double != 1) throw Refused($"reversing wall {area}, whose axis 2 is not up");

        var bays = Model.Section(BaysSection).Items![WallBayList].Items ?? throw NoTemplate("the wall bays");
        var bay = (int)f[SBay].Number;
        if (bay < 1 || bay > bays.Count || !Is(bays[bay - 1], "AreaBay", 1) || bays[bay - 1].Items![5].Items is not { Count: 4 } || bays[bay - 1].Items![6].Items is not { Count: 4 })
            throw NoTemplate($"wall {area}'s bay");
        bool OnBay(Value s) => Is(s, "Shell", ShellFormat) && s.Items![SBayList].Number == WallBayKind && s.Items[SBay].Number == bay;
        if (shells.Any(s => s != shell && OnBay(s)))
            throw Refused($"reversing wall {area}, whose bay {bays[bay - 1].Items![1].Text} another wall stands on too; ETABS's own saves (G03, E6) reversed a wall alone on its bay");
        var old = bays[bay - 1];
        var label = BayLabel(bays, "W");

        // The corners: 1 and 2 swap, 3 and 4 swap (G03: joints 6 12 24 21 to 12 6 21 24; E6: 4 10 23 20 to 10 4 20 23).
        var order = new[] { 1, 0, 3, 2 };
        var swapped = order.Select(k => slots[k].Number).ToArray();
        for (var k = 0; k < 4; k++) slots[k].Number = swapped[k];
        var (x0, y0, x1, y1) = (c[1].X, c[1].Y, c[0].X, c[0].Y);
        var length = Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
        double cx = (x1 - x0) / length, cy = (y1 - y0) / length;
        // Axis 1 along the wall from the new first corner, 2 up, 3 = 1 x 2, as AddWall works them (to the zeros' signs).
        double[] turned = [cx, 0, cy * 1 - 0 * 0, cy, 0, 0 * 0 - cx * 1, 0, 1, cx * 0 - cy * 0];
        for (var k = 0; k < 9; k++) SetDouble(axes[k], turned[k]);

        bays.RemoveAt(bay - 1);
        foreach (var s in shells) if (s.Items?[SBayList].Number == WallBayKind && Is(s, "Shell", ShellFormat) && s.Items[SBay].Number > bay) s.Items[SBay].Number--;
        var fresh = Fresh(old);
        var b = fresh.Items!;
        SetText(b[1], label);
        foreach (var list in new[] { b[5].Items!, b[6].Items! })
        {
            var was = list.Select(v => v.Number).ToArray();
            for (var k = 0; k < 4; k++) list[k].Number = was[order[k]];
        }
        if (fresh.Field("PanelPointI") is { } pi && fresh.Field("PanelPointJ") is { } pj) (pi.Number, pj.Number) = (pj.Number, pi.Number);
        if (fresh.Field("Selected") is { } selected) selected.Number = 1;
        bays.Add(fresh);
        f[SBay].Number = bays.Count;
        Changed();
        return label;
    }
}
