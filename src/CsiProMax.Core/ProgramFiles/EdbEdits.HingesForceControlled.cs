using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Force controlled hinge definitions (Define > Hinge Properties, Force Controlled), written from the form's rows: a copy of
/// ETABS 23.2's own (K02-hinges-interacting, 2026-12-05; Seeds/records-etabs.txt) with each value where its save of 18 more
/// kept it (GP9e, 2026-12-23; Ahmed 2026-12-23: every change to what the model has is written). In the hysteresis group of the
/// nonlinear record: 6 the kind of the maximum (1 a proportion of yield, 2 the user's force), 7 and 8 the proportions (7 the
/// capacity factor of an interacting hinge), 9 and 10 the user's forces, 11 a whole number, 1 when the hinge drops its load. The acceptance
/// values are the curve's fields 6 and 7, and the interaction surface is the one of any interacting hinge. ETABS showed
/// moment M3, torsion and P-M2-M3; the other seven types are written the same with their own type number, not proven.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>The force controlled tables and the type number of each, the same as of the hinges that are not.</summary>
    public static readonly IReadOnlyDictionary<string, int> ForceControlledTables = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    {
        ["Hinge Definitions - Force Controlled - Axial P"] = 1, ["Hinge Definitions - Force Controlled - Shear V2"] = 2, ["Hinge Definitions - Force Controlled - Shear V3"] = 3,
        ["Hinge Definitions - Force Controlled - Torsion T"] = 4, ["Hinge Definitions - Force Controlled - Moment M2"] = 5, ["Hinge Definitions - Force Controlled - Moment M3"] = 6,
        ["Hinge Definitions - Force Controlled - Interacting PM2"] = 7, ["Hinge Definitions - Force Controlled - Interacting PM3"] = 8,
        ["Hinge Definitions - Force Controlled - Interacting M2M3"] = 9, ["Hinge Definitions - Force Controlled - Interacting PM2M3"] = 10,
    };

    /// <summary>A force controlled hinge: proportions or the user's forces of its two sides (an interacting one has only its
    /// capacity factor, in Positive), whether it drops its load, IO, LS and CP, and an interacting one's surface.</summary>
    public sealed record ForceControlledHinge(int Type, bool Symmetric, bool UserForce, double Positive, double Negative, bool DropsLoad, double[] AcceptPositive, double[] AcceptNegative)
    {
        public int Surface { get; init; } = 4;
        public bool Proportional { get; init; }
        public double AxialForce { get; init; }
        public UserSurface? User { get; init; }
        public IReadOnlyList<string> NotProven { get; init; } = [];
    }

    /// <summary>The record a force controlled hinge is written as (not yet in the model).</summary>
    internal Value ForceControlledRecord(string name, ForceControlledHinge h)
    {
        var interacting = h.Type >= 7;
        var hinge = Fresh(SeedRecord("HingeProperty@3", interacting ? "FC-PMM" : "FC-M3"));
        SetText(hinge.Field("Name")!, name);
        hinge.Items![2].Number = h.Type;
        var n = hinge.Field("Nonlinear")!;
        var hyst = n.Field("Hysteresis")?.Items ?? throw NoTemplate("a hinge's hysteresis");
        // Whether the drop is 0 or 1 is a whole number, which stands in the first four of the eight bytes read as one number here.
        SetDouble(hyst[11], h.DropsLoad ? BitConverter.Int64BitsToDouble(1) : 0);
        var curve = n.Field("Curves")?.Items?.FirstOrDefault()?.Items ?? throw NoTemplate("a hinge's curve");
        Doubles(curve[6], h.AcceptPositive);
        if (interacting)
        {
            SetDouble(hyst[7], h.Positive);
            if (h.Type != 10) hinge.Field("Interaction1")!.Items![18].Number = 4; // the material's, as ETABS leaves a surface of another type
            InteractionSurface(hinge, h.Type, h.Surface, h.Proportional, h.AxialForce, h.User);
            return hinge;
        }
        Doubles(curve[7], h.AcceptNegative);
        n.Items![14].Number = h.Symmetric ? 1 : 0;
        hyst[6].Number = h.UserForce ? 2 : 1;
        if (h.UserForce) { SetDouble(hyst[9], h.Positive); SetDouble(hyst[10], h.Negative); }
        else { SetDouble(hyst[7], h.Positive); SetDouble(hyst[8], h.Negative); }
        return hinge;
    }

    public void AddForceControlledHinge(string name, ForceControlledHinge h)
    {
        var section = Model.Section(LoadsSection).Items;
        if (section is null || section.Count <= HingePropertyList || section[HingePropertyList].Kind != Kind.List) throw NoTemplate("the hinge property list");
        var list = section[HingePropertyList];
        if (list.Items?.Any(x => x.Field("Name")?.Text == name) == true) throw Refused($"a second hinge property named {name}");
        (list.Items ??= []).Add(ForceControlledRecord(name, h));
        foreach (var what in h.NotProven) NotProvenInEtabs($"{what} of hinge {name}");
        Changed();
    }
}
