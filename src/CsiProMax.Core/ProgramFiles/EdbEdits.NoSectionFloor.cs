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
}
