using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Parametric hinge definitions (Define > Hinge Properties, Parametric - Concrete PM2M3 and Parametric - Steel PM2M3): a copy
/// of ETABS 23.2's own (K02-hinges-interacting, 2026-12-05; Seeds/records-etabs.txt, degree of freedom 13 and 14) with a new
/// name and GUID and each value put where ETABS's save of 35 hinges with a value of its own in every field kept it (GP9b,
/// 2026-12-23; Ahmed 2026-12-23: every change to what the model has is written). A value that does not apply (a length on a
/// hinge by rotation, a strength loss value without strength loss) stays at ETABS's own, as ETABS leaves it.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>The parametric hinge tables and the degree of freedom K02 shows for each.</summary>
    public static readonly IReadOnlyDictionary<string, int> ParametricHingeTables = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    {
        ["Hinge Definitions - Parametric - Concrete PM2M3"] = 13, ["Hinge Definitions - Parametric - Steel PM2M3"] = 14,
    };

    /// <summary>A parametric hinge's values: its curve type (1 rotation, 2 curvature), length, and the numbers and options of its
    /// concrete or steel record by their place in it.</summary>
    public sealed record ParametricHinge(int Dof, int CurveType, double Length, bool LengthAbsolute, IReadOnlyDictionary<int, double> Numbers, IReadOnlyDictionary<int, int> Options, IReadOnlyList<string> NotProven);

    /// <summary>The record inside the hinge property that holds a parametric hinge's own values.</summary>
    internal static string ParametricRecord(int dof) => dof == 13 ? "ParametricConcrete" : "ParametricSteel";

    public void AddParametricHinge(string name, ParametricHinge h)
    {
        var dof = h.Dof;
        if (!ParametricHingeTables.Values.Contains(dof)) throw Refused("a parametric hinge other than concrete or steel PM2M3");
        var section = Model.Section(LoadsSection).Items;
        if (section is null || section.Count <= HingePropertyList || section[HingePropertyList].Kind != Kind.List) throw NoTemplate("the hinge property list");
        var list = section[HingePropertyList];
        if (list.Items?.Any(x => x.Field("Name")?.Text == name) == true) throw Refused($"a second hinge property named {name}");
        var hinge = Fresh(SeedRecord("HingeProperty@3", dof.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        SetText(hinge.Field("Name")!, name);
        var curve = hinge.Field("Nonlinear")!;
        curve.Field("CurveType")!.Number = h.CurveType;
        SetDouble(curve.Items![10], h.Length);
        curve.Items[11].Number = h.LengthAbsolute ? 0 : 1;
        var own = hinge.Field(ParametricRecord(dof))?.Items ?? throw NoTemplate("a parametric hinge's own values");
        foreach (var (at, value) in h.Numbers) SetDouble(own[at], value);
        foreach (var (at, value) in h.Options) own[at].Number = value;
        foreach (var what in h.NotProven) NotProvenInEtabs($"{what} of hinge {name}");
        (list.Items ??= []).Add(hinge);
        Changed();
    }
}
