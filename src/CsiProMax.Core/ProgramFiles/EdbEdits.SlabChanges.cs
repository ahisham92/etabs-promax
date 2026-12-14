namespace CsiProMax.ProgramFiles;

public sealed partial class EdbEdits
{
    /// <summary>A plain or drop slab property's modelling type: field 6 of its record, 1 ShellThin and 2 ShellThick, as
    /// ETABS 23.2 saved a plate (H13 of batch H: a ShellThick slab from a ShellThin one differs there only).</summary>
    public void SetSlabModeling(string name, string modeling)
    {
        var p = SlabRecord(name);
        p.Items![6].Number = modeling switch { "ShellThin" => 1, "ShellThick" => 2, _ => throw Refused($"modelling type {modeling}; the proven ones are ShellThin and ShellThick") };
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
        p.Field("Deck")!.Items![19].Number = slabType switch { "Slab" => 0, "Drop" => 1, _ => throw Refused($"slab type {slabType}; Slab and Drop are proven here") };
        Changed();
    }

    Value SlabRecord(string name)
    {
        var shells = Model.Section(PropertiesSection).Field("Shells")?.Items ?? throw NoTemplate("the slab and wall property list");
        var p = shells.FirstOrDefault(s => s.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no slab or wall property {name}.");
        if (!Is(p, "ShellProperty", 10)) throw Refused($"property {name}, which is not of the proven format");
        if (p.Field("Deck")?.Items is not { Count: > 19 } d || d[19].Number is not (0 or 1)) throw Refused($"property {name}, which is not a plain slab or a drop panel");
        return p;
    }
}
