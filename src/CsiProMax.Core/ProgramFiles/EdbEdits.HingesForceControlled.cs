using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Force-controlled hinge definitions (Define > Hinge Properties, Force Controlled: Moment M3 and Interacting P-M2-M3),
/// written as ETABS 23.2 saved batch K (K02-hinges-interacting, 2026-12-05): a copy of K02's K-FC-M3-A or K-FC-PMM-A
/// (Seeds/records-etabs.txt) with its name, a GUID of its own and the one value K02's A/B pair moved. In the hysteresis
/// group of the nonlinear record, RatioPos of the moment hinge is fields 7 and 8 (both moved from 1 to 1.1 in K-FC-M3-B),
/// CapFactor of the P-M2-M3 hinge is field 7 (K-FC-PMM-B). Every other value stays at the seed's.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>The force-controlled tables, their seed key and the hysteresis-group fields of their one mapped value.</summary>
    public static readonly IReadOnlyDictionary<string, (string Seed, int Dof, int[] Fields)> ForceControlledTables = new Dictionary<string, (string, int, int[])>(StringComparer.OrdinalIgnoreCase)
    {
        ["Hinge Definitions - Force Controlled - Moment M3"] = ("FC-M3", 6, [7, 8]),
        ["Hinge Definitions - Force Controlled - Interacting PM2M3"] = ("FC-PMM", 10, [7]),
    };

    /// <summary>The record a force-controlled hinge of this table is written as (not yet in the model).</summary>
    internal Value ForceControlledRecord(string table, string name, double value)
    {
        if (!ForceControlledTables.TryGetValue(table, out var t)) throw Refused($"a force-controlled hinge of the table {table}");
        if (!(value > 0) || double.IsInfinity(value)) throw Refused("a force-controlled ratio or capacity factor that is not above 0");
        var hinge = Fresh(SeedRecord("HingeProperty@3", t.Seed));
        SetText(hinge.Field("Name")!, name);
        var hyst = hinge.Field("Nonlinear")!.Items![^1].Items?.FirstOrDefault()?.Items ?? throw NoTemplate("a hinge's hysteresis");
        foreach (var i in t.Fields) SetDouble(hyst[i], value);
        return hinge;
    }

    public void AddForceControlledHinge(string table, string name, double value)
    {
        var section = Model.Section(LoadsSection).Items;
        if (section is null || section.Count <= HingePropertyList || section[HingePropertyList].Kind != Kind.List) throw NoTemplate("the hinge property list");
        var list = section[HingePropertyList];
        if (list.Items?.Any(x => x.Field("Name")?.Text == name) == true) throw Refused($"a second hinge property named {name}");
        (list.Items ??= []).Add(ForceControlledRecord(table, name, value));
        Changed();
    }
}
