namespace CsiProMax.ProgramFiles;

public sealed partial class EdbEdits
{
    /// <summary>A plain or drop slab property made a wall property of one thickness, kept in its place in the list so
    /// the objects using it keep it: as ETABS 23.2 saved CPM-S2W (tonight's E1 -> E2, 2026-12-14: a 175 ShellThin slab
    /// made a ShellThick wall of 300): field 4 from 1 (slab) to 3 (wall), the modelling type at field 6, the membrane,
    /// bending and wall thicknesses (fields 8, 9 and 41) the wall's, the slab thickness (27) the one the model's walls
    /// keep (200 in E2 as in 00-base's Wall1), and a new GUID; material, modifiers and the rest stay. The 0.4.115
    /// every-option test refused define_shell_type kind=wall.</summary>
    public void SetSlabToWall(string name, string modeling, double thickness)
    {
        var p = SlabRecord(name);
        if (p.Items![4].Number != 1) throw NoTemplate($"the slab kind field of {name}");
        if (thickness <= 0) throw Refused($"a wall thickness of {N(thickness)}");
        var shells = Model.Section(PropertiesSection).Field("Shells")!.Items!;
        var wall = shells.FirstOrDefault(s => s != p && Is(s, "ShellProperty", 10) && s.Items![4].Number == 3)
            ?? throw Refused($"making {name} a wall in a model with no wall property to take the walls' slab thickness from");
        p.Items[4].Number = 3;
        p.Items[6].Number = modeling switch { "ShellThin" => 1, "ShellThick" => 2, _ => throw Refused($"a wall of modelling type {modeling}; the proven ones are ShellThin and ShellThick") };
        foreach (var k in new[] { 8, 9, WallThickness }) SetDouble(p.Items[k], thickness);
        SetDouble(p.Items[27], wall.Items![27].Double);
        SetText(p.Field("Guid")!, Guid.NewGuid().ToString("D"));
        Changed();
    }

    /// <summary>A wall property made a plain slab of one thickness, the other way round from <see cref="SetSlabToWall"/>:
    /// field 4 from 3 to 1, the modelling type at field 6, the membrane, bending and slab thicknesses (8, 9 and 27) the
    /// slab's, the wall thickness (41) the one the model's slabs keep (250 in 00-base and tonight's E1-E2, where a slab and
    /// a wall differ in these fields only), and a new GUID as ETABS gave the other way. The 0.4.115 every-option test on
    /// 00-base refused define_shell_type one_way and rib_spacing_2 after kind=wall had made SLAB200 a wall.</summary>
    public void SetWallToSlab(string name, string modeling, double thickness)
    {
        var p = SlabRecord(name);
        if (p.Items![4].Number != 3) throw NoTemplate($"the wall kind field of {name}");
        if (thickness <= 0) throw Refused($"a slab thickness of {N(thickness)}");
        var shells = Model.Section(PropertiesSection).Field("Shells")!.Items!;
        var slab = shells.FirstOrDefault(s => s != p && Is(s, "ShellProperty", 10) && s.Items![4].Number == 1)
            ?? throw Refused($"making {name} a slab in a model with no slab property to take the slabs' wall thickness from");
        p.Items[4].Number = 1;
        p.Items[6].Number = modeling switch { "ShellThin" => 1, "ShellThick" => 2, _ => throw Refused($"a slab of modelling type {modeling}; the proven ones are ShellThin and ShellThick") };
        foreach (var k in new[] { 8, 9, 27 }) SetDouble(p.Items[k], thickness);
        SetDouble(p.Items[WallThickness], slab.Items![WallThickness].Double);
        SetText(p.Field("Guid")!, Guid.NewGuid().ToString("D"));
        Changed();
    }
}
