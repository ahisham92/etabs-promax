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
        if (IsSafe20) throw Refused("an area with no section in a SAFE 20 model; only an ETABS 23.2 save of one has been read");
        return true;
    }

    /// <summary>The null-area bays (labelled A), where W13 keeps a floor of section None.</summary>
    List<Value> NullAreaBays()
    {
        var list = Model.Section(BaysSection).Items![NullAreaBayList];
        list.Items ??= [];
        return list.Items;
    }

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
        f[SNewAreaFlag].Number = 7; // W13 and F6, where ETABS's own first slab has 20
        f[SProperty].Number = 0;
        f[SProperty2].Number = 0;
        var design = shell.Field("SlabDesign") ?? throw NoTemplate("a floor's slab design record");
        f[f.IndexOf(design)] = new Value { Kind = design.Kind, Name = design.Name, Class = RecordReader.NothingObject };
    }

    /// <summary>A slab given no section (Shell Assignment - Slab Section > None), as ETABS 23.2 saved N3 of refused-4 (2027-01-01): its
    /// bay goes from the floor bays to the end of the null-area bays, its property is 0 in both places, and the rest of
    /// its record stays, its slab design too.</summary>
    void TurnToNoSection(Value shell)
    {
        var f = shell.Items!;
        if (!IsEtabsFile || f[SKind].Number != FloorKind || f[SBayList].Number != FloorBayKind || f[SOpening].Number != 0) throw Refused($"no section on area {f[SName].Text}, which is no slab");
        if (Model.Section(PropertiesSection).Field("Shells")?.Items?.ElementAtOrDefault((int)f[SProperty].Number - 1) is not { } p || FloorType(p).Type != 1) throw Refused($"no section on area {f[SName].Text}, which is no slab");
        MoveBay(shell, FloorBayList, NullAreaBayList, NullAreaBayKind);
        f[SProperty].Number = 0;
        f[SProperty2].Number = 0;
        Changed();
    }

    /// <summary>A slab section given to an area that has none, as N4 and N5 of refused-4: the way back, and the slab design record
    /// of ETABS's own first slab, its covers 25.4 mm, where the area was drawn without one.</summary>
    void TurnToSlab(Value shell, int property)
    {
        var f = shell.Items!;
        if (!IsEtabsFile || f[SKind].Number != FloorKind || f[SOpening].Number != 0 || FloorType(Model.Section(PropertiesSection).Field("Shells")!.Items![property - 1]).Type != 1)
            throw Refused($"another section than a slab's on area {f[SName].Text}, which has none");
        MoveBay(shell, NullAreaBayList, FloorBayList, FloorBayKind);
        f[SProperty].Number = property;
        f[SProperty2].Number = property;
        if (shell.Field("SlabDesign") is { Class: RecordReader.NothingObject } design)
        {
            f[SNewAreaFlag].Number = 20;
            var made = SavedFloor("Shell@30", "slab")?.Field("SlabDesign") ?? throw NoTemplate("a floor's slab design record");
            if (made.Items?.ElementAtOrDefault(3)?.Items is not { Count: > 8 } cover) throw NoTemplate("a floor's slab design record");
            for (var k = 5; k <= 8; k++) SetDouble(cover[k], 25.4 / MillimetresPerUnit());
            f[f.IndexOf(design)] = made;
        }
        Changed();
    }

    /// <summary>An area's bay taken from one bay list to the end of another; a list left empty is written as none (N3, N5). Areas on
    /// other stories that stand on the same bay have to go with it, each in its turn: the first takes the bay, the rest find it there.</summary>
    void MoveBay(Value shell, int from, int to, int kind)
    {
        var lists = Model.Section(BaysSection).Items!;
        var (f, was) = (shell.Items!, shell.Items![SBayList].Number);
        if (lists[from].Items is not { } bays || bays.ElementAtOrDefault((int)f[SBay].Number - 1) is not { } bay) throw NoTemplate($"the bay of area {f[SName].Text}");
        var shells = List(ObjectsSection, ShellList, "areas");
        var number = f[SBay].Number;
        lists[to].Items ??= [];
        var there = lists[to].Items!.FindIndex(b => b.Items![1].Text == bay.Items![1].Text && b.Items[5].Items!.Select(v => v.Number).SequenceEqual(bay.Items[5].Items!.Select(v => v.Number)));
        var shared = shells.Any(s => s != shell && s.Items![SBayList].Number == was && s.Items[SBay].Number == number);
        if (there < 0) { lists[to].Items!.Add(shared ? Fresh(bay) : bay); there = lists[to].Items!.Count - 1; }
        f[SBay].Number = there + 1;
        f[SBayList].Number = kind;
        if (shared) return;
        bays.RemoveAt((int)number - 1);
        foreach (var s in shells) if (s.Items![SBayList].Number == was && s.Items[SBay].Number > number) s.Items[SBay].Number--;
        if (bays.Count == 0) lists[from].Items = null;
    }
}
