using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

// A flat area drawn with section None (Quick Draw Floor with Property None), as ETABS 23.2 Plus saved W13 of
// FINALSAVES2 (Ahmed 2026-12-17: bay B-C/2-3 on Story2 of 00-base -> A1@Story2): the shell is a new floor's in every
// field but these: BayList 4 (its bay is in the null-area list, labelled A), no section (fields 27 and 29 both 0) and
// no slab design record. Its bay is a floor bay's in the null-area list.
public sealed partial class EdbEdits
{
    /// <summary>True when a new area's property is None and the model has no slab or wall property of that name.</summary>
    bool IsNoSectionFloor(string property)
    {
        if (!string.Equals(property, "None", StringComparison.OrdinalIgnoreCase)) return false;
        var shells = Model.Section(PropertiesSection).Field("Shells")?.Items ?? throw NoTemplate("the slab and wall property list");
        if (shells.Any(s => s.Field("Name")?.Text == property)) return false;
        // SAFE keeps its openings in the same null-area bays; an area with no section is taken to be one without the opening's mark (not
        // proven in SAFE, Ahmed 2027-01-01: "for safe assume and we will check later").
        NotProven("an area with no section, kept as ETABS keeps it");
        return true;
    }

    /// <summary>The null-area bays (labelled A), where W13 keeps a floor of section None.</summary>
    List<Value> NullAreaBays()
    {
        var list = Model.Section(BaysSection).Items![AreaList(NullAreaBayList)];
        list.Items ??= [];
        return list.Items;
    }

    /// <summary>Where a list of area bays stands in this file: SAFE 20.1 has one list fewer before them.</summary>
    int AreaList(int etabs) => IsSafe20 ? etabs - 1 : etabs;

    /// <summary>A four-joint floor with a section to copy: AddArea then sets what W13 shows for section None.</summary>
    Value? NoSectionFloorTemplate(List<Value> shells)
    {
        var like = shells.LastOrDefault(s => Is(s, "Shell", ShellFormat) && s.Items![SKind].Number == FloorKind && s.Items[SNumPoints].Number == 4
            && s.Items[SOpening].Number == 0 && s.Items[SProperty].Number > 0 && s.Items[SBayList].Number != NullAreaBayKind)
            ?? ShapesList(ObjectsSection, ShellList).LastOrDefault(s => Is(s, "Shell", ShellFormat) && s.Items![SKind].Number == FloorKind
                && s.Items[SNumPoints].Number == 4 && s.Items[SOpening].Number == 0);
        return like is null ? null : Fresh(like);
    }

    /// <summary>W13's changes from a new floor: null-area bay list, no section, no slab design record, and the wall hinge
    /// reinforcement and leg materials of the floor it is copied from (W13: 3 and 3, A615Gr60 of 00-base, as its floor F1
    /// holds them, where a new floor with a section is given 1 and 5).</summary>
    void NoSectionFloor(Value shell, Value floor)
    {
        var f = shell.Items!;
        foreach (var (field, index) in new[] { ("WallReinforcement", 3), ("Legs", 2) })
            if (shell.Field(field)?.Items is { } w && w.Count > index + 1 && floor.Field(field)?.Items is { } t && t.Count > index + 1)
            { w[index].Number = t[index].Number; w[index + 1].Number = t[index + 1].Number; }
        f[SBayList].Number = NullAreaBayKind;
        f[SNewAreaFlag].Number = IsSafe20 ? 0 : 7; // SAFE 20.1 as its openings (safe20-edits3/04); W13 and F6, where ETABS's own first slab has 20
        f[SProperty].Number = 0;
        f[SProperty2].Number = 0;
        if (shell.Field("SlabDesign") is not { } design) { if (IsSafeFile) return; throw NoTemplate("a floor's slab design record"); }
        f[f.IndexOf(design)] = new Value { Kind = design.Kind, Name = design.Name, Class = RecordReader.NothingObject };
    }

    /// <summary>A wall, slab or deck given no section (Shell Assignment - Slab, Deck or Wall Section > None), as ETABS 23.2 saved N3, M1,
    /// M4, M7 and M9 to M12 of refused-4 (2027-01-01): its bay goes from its own bays to the end of the null-area bays and its property is 0
    /// in both places. All else in its record stays: its loads, pier, diaphragm, mesh and slab design.</summary>
    void TurnToNoSection(Value shell)
    {
        var f = shell.Items!;
        if (!IsEtabsFile && !IsSafeFile || f[SOpening].Number != 0 || f[SBayList].Number is not (WallBayKind or FloorBayKind)) throw Refused($"no section on area {f[SName].Text}, which is no wall, slab or deck");
        MoveBay(shell, f[SBayList].Number == WallBayKind ? WallBayList : FloorBayList, NullAreaBayList, NullAreaBayKind);
        f[SProperty].Number = 0;
        f[SProperty2].Number = 0;
        Changed();
    }

    /// <summary>A section given to an area that has none, as N4, N5, M2, M3, M5, M6, M8, M13 and M14 of refused-4: the way back. An upright one is a
    /// wall and a level one a floor, whatever section it is given (M13, M14). One drawn without a section gets the slab design record
    /// of ETABS's own first slab, its covers 25.4 mm, unless it is given a deck (M6).</summary>
    void TurnToSection(Value shell, int property)
    {
        var f = shell.Items!;
        if (!IsEtabsFile && !IsSafeFile || f[SOpening].Number != 0) throw Refused($"a section on area {f[SName].Text}");
        var floor = f[SKind].Number == FloorKind;
        MoveBay(shell, NullAreaBayList, floor ? FloorBayList : WallBayList, floor ? FloorBayKind : WallBayKind);
        f[SProperty].Number = property;
        f[SProperty2].Number = property;
        if (IsEtabsFile && shell.Field("SlabDesign") is { Class: RecordReader.NothingObject } design && FloorType(Model.Section(PropertiesSection).Field("Shells")!.Items![property - 1]).Type != 2)
        {
            f[SNewAreaFlag].Number = 20;
            var made = SavedFloor("Shell@30", "slab")?.Field("SlabDesign") ?? throw NoTemplate("a floor's slab design record");
            if (made.Items?.ElementAtOrDefault(3)?.Items is not { Count: > 8 } cover) throw NoTemplate("a floor's slab design record");
            for (var k = 5; k <= 8; k++) SetDouble(cover[k], 25.4 / MillimetresPerUnit());
            f[f.IndexOf(design)] = made;
        }
        Changed();
    }

    /// <summary>Gives areas that share a bay another label: the bay's own, or where others stand on it too a copy of it (M11: the upper of two
    /// walls W1 is A1, the lower keeps W1). The bay goes to its new list once the section is given.</summary>
    public void LabelAreas(IReadOnlyList<string> unique, string label)
    {
        var records = unique.Select(FindArea).ToList();
        var of = records.Select(r => (Kind: r.Items![SBayList].Number, Bay: r.Items[SBay].Number)).Distinct().ToList();
        if (of.Count != 1) throw Refused($"label {label} for areas of {of.Count} labels");
        var at = of[0].Kind switch { WallBayKind => WallBayList, FloorBayKind => FloorBayList, NullAreaBayKind => NullAreaBayList, _ => throw Refused($"another label on area {unique[0]}") };
        if (Model.Section(BaysSection).Items![AreaList(at)].Items is not { } bays || bays.ElementAtOrDefault((int)of[0].Bay - 1) is not { } bay) throw NoTemplate($"the bay of area {unique[0]}");
        if (List(ObjectsSection, ShellList, "areas").Any(s => !records.Contains(s) && s.Items![SBayList].Number == of[0].Kind && s.Items[SBay].Number == of[0].Bay))
        {
            bays.Add(bay = Fresh(bay));
            foreach (var r in records) r.Items![SBay].Number = bays.Count;
        }
        SetText(bay.Items![1], label);
        Changed();
    }

    /// <summary>An area's bay taken from one bay list to the end of another; a list left empty is written as none (N3, N5). Areas on
    /// other stories that stand on the same bay have to go with it, each in its turn: the first takes the bay, the rest find it there.</summary>
    void MoveBay(Value shell, int from, int to, int kind)
    {
        var lists = Model.Section(BaysSection).Items!;
        (from, to) = (AreaList(from), AreaList(to));
        var (f, was) = (shell.Items!, shell.Items![SBayList].Number);
        if (lists[from].Items is not { } bays || bays.ElementAtOrDefault((int)f[SBay].Number - 1) is not { } bay) throw NoTemplate($"the bay of area {f[SName].Text}");
        var shells = List(ObjectsSection, ShellList, "areas");
        var number = f[SBay].Number;
        lists[to].Items ??= [];
        var there = lists[to].Items!.FindIndex(b => b.Items![1].Text == bay.Items![1].Text && b.Items[5].Items!.Select(v => v.Number).SequenceEqual(bay.Items[5].Items!.Select(v => v.Number)));
        var shared = shells.Any(s => s != shell && s.Items![SBayList].Number == was && s.Items[SBay].Number == number);
        if (there < 0) { lists[to].Items!.Add(shared ? Fresh(bay) : bay); there = lists[to].Items!.Count - 1; }
        // A wall's bay names its two plan points once more, a null area's and a floor's 0 (M1, M2).
        var (here, ends) = (lists[to].Items![there], lists[to].Items![there].Items![5].Items!);
        here.Field("PanelPointI")!.Number = kind == WallBayKind ? ends[0].Number : 0;
        here.Field("PanelPointJ")!.Number = kind == WallBayKind ? ends[1].Number : 0;
        f[SBay].Number = there + 1;
        f[SBayList].Number = kind;
        if (shared) return;
        bays.RemoveAt((int)number - 1);
        foreach (var s in shells) if (s.Items![SBayList].Number == was && s.Items[SBay].Number > number) s.Items[SBay].Number--;
        if (bays.Count == 0) lists[from].Items = null;
    }
}
