using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Parametric hinge definitions (Define > Hinge Properties, Parametric - Concrete PM2M3 and Parametric - Steel PM2M3),
/// written as ETABS 23.2 saved batch K (K02-hinges-interacting, 2026-12-05): a copy of K02's K-PC-A or K-PS-A
/// (Seeds/records-etabs.txt, degree of freedom 13 and 14) with a new name and GUID. K02's B hinges changed only
/// SSRelLen, which ETABS does not keep, so no field of the parametric records is mapped yet: only the rows K02 sent
/// (the every-button test's CPM-FH-PC and CPM-FH-PS) are written, and EdbSave refuses any other value by name.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>The parametric hinge tables and the degree of freedom K02 shows for each.</summary>
    public static readonly IReadOnlyDictionary<string, int> ParametricHingeTables = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    {
        ["Hinge Definitions - Parametric - Concrete PM2M3"] = 13, ["Hinge Definitions - Parametric - Steel PM2M3"] = 14,
    };

    public void AddParametricHinge(string name, int dof)
    {
        if (!ParametricHingeTables.Values.Contains(dof)) throw Refused("a parametric hinge other than concrete or steel PM2M3");
        var section = Model.Section(LoadsSection).Items;
        if (section is null || section.Count <= HingePropertyList || section[HingePropertyList].Kind != Kind.List) throw NoTemplate("the hinge property list");
        var list = section[HingePropertyList];
        if (list.Items?.Any(x => x.Field("Name")?.Text == name) == true) throw Refused($"a second hinge property named {name}");
        var hinge = Fresh(SeedRecord("HingeProperty@3", dof.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        SetText(hinge.Field("Name")!, name);
        (list.Items ??= []).Add(hinge);
        Changed();
    }

    /// <summary>The seed a parametric hinge of this degree of freedom is copied from (for the read-back proof).</summary>
    internal Value ParametricHingeSeed(int dof) => SeedRecord("HingeProperty@3", dof.ToString(System.Globalization.CultureInfo.InvariantCulture));
}
