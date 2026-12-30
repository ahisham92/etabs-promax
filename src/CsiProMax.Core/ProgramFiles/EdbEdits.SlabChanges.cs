namespace CsiProMax.ProgramFiles;

public sealed partial class EdbEdits
{
    /// <summary>A plain or drop slab property's modelling type: field 6 of its record, 1 ShellThin and 2 ShellThick, as
    /// ETABS 23.2 saved a plate (H13 of batch H: a ShellThick slab from a ShellThin one differs there only), and 3 Membrane, as 00-base's own Plank1 is (SetSlabOneWay; the staggered truss
    /// template's planks on the run copy, 2026-12-22).</summary>
    public void SetSlabModeling(string name, string modeling)
    {
        var p = SlabRecord(name);
        if (modeling == "Membrane") NotProven($"modelling type Membrane of {name}");
        p.Items![6].Number = modeling switch { "ShellThin" => 1, "ShellThick" => 2, "Membrane" => 3, _ => throw Refused($"modelling type {modeling}; the proven ones are ShellThin, ShellThick and Membrane") };
        Changed();
    }

    /// <summary>A slab property's one-way load distribution: field 5 of its record. 00-base's Plank1 (ONEWAYLOADDIST
    /// "Yes", Membrane) and Slab1 (none, ShellThin), both 4000Psi 200 slabs, differ in field 5 (1 and 0) and the modelling
    /// type at field 6 only, besides name, GUID and colour.</summary>
    public void SetSlabOneWay(string name, bool oneWay)
    {
        var p = SlabRecord(name);
        if (p.Items![5].Number is not (0 or 1)) throw NoTemplate($"the one-way flag of {name}");
        p.Items[5].Number = oneWay ? 1 : 0;
        Changed();
    }

    /// <summary>A slab property's slab type between a plain slab and a drop panel: field 19 of its deck record, 0 and 1, as
    /// ETABS 23.2 saved a drop panel made from a plain slab (H12 of batch H: that field, with the modelling type and colour).</summary>
    public void SetSlabType(string name, string slabType)
    {
        var p = SlabRecord(name);
        // A stiff slab, mat or footing (2, 5, 6) made a plain slab or drop panel: the same field, no save of SAFE's shows the change.
        if (p.Field("Deck")!.Items![19].Number > 1)
        {
            NotProven($"slab type of {name} changed to {slabType}");
            // SAFE 20.1 keeps a stiff slab's membrane and bending thickness at 0; a plain slab or drop panel has its thickness there.
            foreach (var field in new[] { "MembraneThickness", "BendingThickness" })
                if (p.Field(field)!.Double == 0) SetDouble(p.Field(field)!, p.Field("SlabThickness")!.Double);
        }
        p.Field("Deck")!.Items![19].Number = slabType switch { "Slab" => 0, "Drop" => 1, _ => throw Refused($"slab type {slabType}; Slab and Drop are proven here") };
        Changed();
    }

    /// <summary>A wall property's thickness changed in place: the same three thicknesses AddWallProperty gives a new wall (one
    /// saved from the program's tables keeps only the wall thickness, the other two 0). No save shows a wall changed, so it is
    /// said as not proven (Wall1 of Ahmed's Model-A 061520, SAFE every-option rerun 2026-12-23).</summary>
    public void SetWallThickness(string name, double thickness)
    {
        var p = SlabRecord(name);
        var safe20 = IsSafe20 && Is(p, "ShellProperty", 8);
        if (!Is(p, "ShellProperty", 10) && !safe20) throw Refused($"wall property {name}, which is not of the proven format");
        var wall = p.Items![safe20 ? 39 : WallThickness];
        var (membrane, bending) = (p.Field("MembraneThickness")!, p.Field("BendingThickness")!);
        var tableWall = membrane.Double == 0 && bending.Double == 0;
        if (wall.Double == 0 || !tableWall && (wall.Double != membrane.Double || wall.Double != bending.Double) || IsWallAutoSelect(p))
            throw Refused($"a new thickness for {name}, which is not a wall of one thickness");
        if (thickness <= 0) throw Refused($"a thickness of {N(thickness)}");
        SetDouble(wall, thickness);
        if (!tableWall) { SetDouble(membrane, thickness); SetDouble(bending, thickness); }
        NotProven($"thickness of wall property {name} changed");
        Changed();
    }

    Value SlabRecord(string name)
    {
        var shells = Model.Section(PropertiesSection).Field("Shells")?.Items ?? throw NoTemplate("the slab and wall property list");
        var p = shells.FirstOrDefault(s => s.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no slab or wall property {name}.");
        // SAFE 20.1's slab properties are of format 8 with fields 4 to 6 and the deck record where ETABS 23.2 keeps them: its
        // own RC-PN file's Plank1 differs from Slab1 in field 5 (one-way 1) and 6 (Membrane 3), COL from SLAB in its
        // m11-m12 modifiers (100), and its own drop panel save in the deck record's field 19 (Ahmed 2026-12-17).
        if (!Is(p, "ShellProperty", 10) && !(IsSafe20 && Is(p, "ShellProperty", 8))) throw Refused($"property {name}, which is not of the proven format");
        if (p.Field("Deck")?.Items is not { Count: > 19 } d || d[19].Number is < 0 or > 6) throw Refused($"property {name}, which is of a type no save shows");
        return p;
    }
}
