using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

public sealed partial class EdbEdits
{
    /// <summary>A floor made an opening where it stands (assign_shell_data opening on a floor whose corners other objects
    /// share), as ETABS 23.2's AreaObj.SetOpening saved FS17 (FINALSAVES, 2026-12-16: F1 at Story2, corners on beams B1 B9 B3
    /// B7). The shell keeps its record, joints, loads and slab design; it goes from the floor bays to the opening bays
    /// (bay list 2 to 4), its opening flag 1 and its property (Section) 0, field 29 kept. Its bay leaves the floor bays, the
    /// floors after it moving up one, and is the last opening bay with a new GUID and the label given (ETABS's own rule gave
    /// A1 there and is not learnt). A floor whose bay other stories use is refused.
    /// A wall goes the same way, from the wall bays (AS1b's W7, 2026-12-23), and so does a floor with a material and a mass of its own (F15),
    /// which stay in its record.</summary>
    public void FloorToOpeningInPlace(string area, string label)
    {
        var shells = List(ObjectsSection, ShellList, "areas");
        var shell = Find(shells, SName, area, "area", "Shell", ShellFormat);
        var f = shell.Items!;
        var wall = f[SBayList].Number == WallBayKind && f[SKind].Number == WallKind;
        if (!wall && (f[SKind].Number != FloorKind || f[SBayList].Number != FloorBayKind) || f[SOpening].Number != 0) throw Refused($"making area {area} an opening: it is not a floor or a wall");
        var kind = wall ? WallBayKind : FloorBayKind;
        var floors = wall ? Model.Section(BaysSection).Items![IsSafe20 ? WallBayList - 1 : WallBayList].Items ?? throw NoTemplate("the wall bays") : FloorBays();
        var n = f[SBay].Number;
        // SAFE, a wall of a stack: the other stories keep the bay, and the opening gets one of its own on the same points (not proven, 2027-01-01).
        var shared = shells.Any(o => o != shell && o.Items![SBayList].Number == kind && o.Items[SBay].Number == n);
        if (shared && !IsSafeFile)
            throw Refused($"making area {area} an opening: its bay is used by other stories; FS17's floor was on one");
        var bay = shared ? Fresh(floors[(int)n - 1]) : floors[(int)n - 1];
        var list = Model.Section(BaysSection).Items![IsSafe20 ? OpeningBayList - 1 : OpeningBayList];
        list.Items ??= [];
        var openings = list.Items;
        if (openings.Any(b => b.Items![1].Text == label)) throw Refused($"making area {area} an opening labelled {label}, which another opening has");
        if (!shared) floors.RemoveAt((int)n - 1);
        if (!shared) foreach (var o in shells) if (o.Items![SBayList].Number == kind && o.Items[SBay].Number > n) o.Items[SBay].Number--;
        // SAFE 20.1 writes a bay list it emptied as no list (its own save of a wall deleted, safe20-edits3/12), as DeleteArea does.
        if (IsSafe20 && floors.Count == 0) Model.Section(BaysSection).Items![(wall ? WallBayList : FloorBayList) - 1].Items = null;
        SetText(bay.Items![0], Guid.NewGuid().ToString("D"));
        SetText(bay.Items[1], label);
        openings.Add(bay);
        f[SBay].Number = openings.Count;
        f[SBayList].Number = OpeningBayKind;
        f[SOpening].Number = 1;
        f[SProperty].Number = 0;
        if (wall) NotProven($"wall {area} made an opening");
        else NotProvenIn227($"floor {area} made an opening");
        Changed();
    }

    /// <summary>An area just drawn with no section made an opening, as the program's Draw and SetOpening left O01 to O06 of refused-5
    /// (2027-01-01): of any corners, on joints the file has or not, either way round, level or upright. Both kinds share one
    /// list of bays, so only the area's own record says it is an opening.</summary>
    public void NullAreaToOpening(string area)
    {
        var shell = Find(List(ObjectsSection, ShellList, "areas"), SName, area, "area", "Shell", ShellFormat);
        var f = shell.Items!;
        if (f[SBayList].Number != NullAreaBayKind) throw Refused($"making area {area} an opening: it has a section");
        f[SOpening].Number = 1;
        if (shell.Field("InsertionTop") is { } top) top.Number = 0;
        Changed();
    }

    /// <summary>An opening made a floor or wall again: NullAreaToOpening undone, which leaves an area with no section in the same
    /// list of bays (2027-01-02, asked of every opening the full test of 0.5.3 made; no save of ETABS or SAFE shows it).</summary>
    public void OpeningToNullArea(string area)
    {
        var shell = Find(List(ObjectsSection, ShellList, "areas"), SName, area, "area", "Shell", ShellFormat);
        var f = shell.Items!;
        if (f[SBayList].Number != NullAreaBayKind || f[SOpening].Number != 1) throw Refused($"area {area} closed: it is not an opening");
        f[SOpening].Number = 0;
        // What the file hid while it was an opening (the floor's spring and insertion point) does not come back.
        f[32].Number = 0;
        if (shell.Field("InsertionTop") is { } top) top.Number = 0;
        NotProvenInEtabs($"opening {area} made an area again");
        Changed();
    }

    const int FloorBayKind = 2;
}
