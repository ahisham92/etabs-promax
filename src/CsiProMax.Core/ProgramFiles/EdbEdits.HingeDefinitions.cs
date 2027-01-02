using System.Buffers.Binary;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// User hinge definitions of one degree of freedom (Define > Hinge Properties: Axial P, Shear V2/V3, Torsion T, Moment
/// M2/M3), written from the form's rows as ETABS 23.2 saved batch J (J01-hinges, 2026-12-05, one option changed per hinge):
/// a copy of J01's base hinge of that degree of freedom (Seeds/records-etabs.txt) with, in its nonlinear record,
/// AddBC/AddCD in fields 0/1 (the point given stands where the half-way point stood: GP9a, 2026-12-23), UseYldForce 4,
/// UseYldDispl 5, scale factors 6-9 (force, displacement; positive then negative), the hinge length 10 with 11 (1 relative,
/// 0 absolute, GP9a), CurveType 12 (2 by curvature or strain), the 13 curve points (E to B on
/// the negative side with the half-way points, A, then B to E), acceptance, and in the hysteresis group field 5
/// BeyondE (1 extrapolated), field 11 the hysteresis (0 isotropic, 1 kinematic, 2 Takeda, 3 pivot, 4 concrete, 5 BRB
/// hardening, 6 degrading in the high four bytes), 12-16 pivot alphas, betas and eta, 19 the concrete factor, 20-23 the
/// degrading values (K01-hinges, 2026-12-05), 17 and 18 the BRB hardening ones (K01 showed only ETABS's defaults, so others
/// are said to be not proven). GP9a, where every field had a value of its own, has no mark for a symmetric hinge: ETABS
/// takes one whose two sides mirror as symmetric.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>A hinge's values: curve points B, C, D, E on each side as (force, displacement), negative side as E-, D-,
    /// C-, B-; acceptance IO, LS, CP each side; scale factors used when the yield values are not.</summary>
    public sealed record UserHinge(int Dof, int CurveType, bool UseYieldForce, bool UseYieldDispl, double ForceSF, double DisplSF, double NegForceSF, double NegDisplSF,
        IReadOnlyList<(double F, double D)> Positive, IReadOnlyList<(double F, double D)> Negative, double[] AcceptPositive, double[] AcceptNegative, int Hysteresis, bool Extrapolated)
    {
        /// <summary>Pivot alpha 1, alpha 2, beta 1, beta 2, eta (hysteresis group fields 12-16; K01's K-M3-PIVOT).</summary>
        public double[] Pivot { get; init; } = [10, 10, 0.7, 0.7, 0];
        /// <summary>The concrete hysteresis's energy factor (field 19; K01's K-M3-CONC).</summary>
        public double ConcreteFactor { get; init; }
        /// <summary>Degrading f0, f1, f2, x1, x2, accumulation in tension then compression (field 20), symmetric (21),
        /// stiffness weighting (22), larger/smaller weighting (23); K01's K-M3-DEG and K-P-DEG.</summary>
        public double[] Degrading { get; init; } = [1, 1, 1, 5, 10, 0, 1, 1, 1, 5, 10, 0];
        public bool DegradingSymmetric { get; init; } = true;
        public double DegradingStiffness { get; init; }
        public double DegradingLargerSmaller { get; init; }
        /// <summary>The points between B and C and between C and D, positive side then negative; null leaves the half-way point.</summary>
        public bool AddBC { get; init; }
        public bool AddCD { get; init; }
        public ((double F, double D) Positive, (double F, double D) Negative)? BC { get; init; }
        public ((double F, double D) Positive, (double F, double D) Negative)? CD { get; init; }
        /// <summary>The hinge length of a hinge by curvature or strain: part of the frame's length, or a length of its own.</summary>
        public double Length { get; init; } = 0.1;
        public bool LengthAbsolute { get; init; }
        /// <summary>BRB hardening factor, largest and accumulated plastic deformation, proportion, tension then compression.</summary>
        public double[] Brb { get; init; } = [1, 25, 50, 0, 1, 25, 50, 0];
        public bool BrbSymmetric { get; init; } = true;
    }

    /// <summary>The hysteresis types by the number ETABS 23.2 keeps in the high four bytes of field 11 (J01, K01).</summary>
    public static readonly string[] HingeHysteresisTypes = ["Isotropic", "Kinematic", "Takeda", "Pivot", "Concrete", "BRB Hardening", "Degrading"];

    /// <summary>The hinge just made under its passing name, put in the place of the one it changes.</summary>
    internal void PutHingeInPlaceOf(string name) => PutInPlaceOf(Model.Section(LoadsSection).Items![HingePropertyList].Items!, name, "hinge property");

    /// <summary>The single-degree-of-freedom hinge tables and the degree of freedom J01 shows for each.</summary>
    public static readonly IReadOnlyDictionary<string, int> HingeDofTables = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    {
        ["Hinge Definitions - Axial P"] = 1, ["Hinge Definitions - Shear V2"] = 2, ["Hinge Definitions - Shear V3"] = 3,
        ["Hinge Definitions - Torsion T"] = 4, ["Hinge Definitions - Moment M2"] = 5, ["Hinge Definitions - Moment M3"] = 6,
    };

    public void AddUserHinge(string name, UserHinge h)
    {
        if (h.Positive.Count != 4 || h.Negative.Count != 4 || h.AcceptPositive.Length != 3 || h.AcceptNegative.Length != 3) throw Refused("a hinge without points B to E on both sides and IO, LS, CP");
        if (h.Hysteresis < 0 || h.Hysteresis >= HingeHysteresisTypes.Length) throw Refused("a hysteresis ETABS 23.2 did not show in J01 or K01");
        if (h.Pivot.Length != 5 || h.Degrading.Length != 12) throw Refused("pivot or degrading values not all given");
        var section = Model.Section(LoadsSection).Items;
        if (section is null || section.Count <= HingePropertyList || section[HingePropertyList].Kind != Kind.List) throw NoTemplate("the hinge property list");
        var list = section[HingePropertyList];
        if (list.Items?.Any(x => x.Field("Name")?.Text == name) == true) throw Refused($"a second hinge property named {name}");
        var hinge = Fresh(SeedRecord("HingeProperty@3", h.Dof.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        SetText(hinge.Field("Name")!, name);
        FillHingeCurve(hinge.Field("Nonlinear")!, name, h);
        (list.Items ??= []).Add(hinge);
        Changed();
    }

    /// <summary>Gives a HingeNonlinearProperty these values: a hinge's, and one direction of a panel zone's user data (EdbEdits.PanelZones).</summary>
    void FillHingeCurve(Value n, string name, UserHinge h)
    {
        var f = n.Items!;
        var curve = n.Field("Curves")?.Items?.FirstOrDefault() ?? throw NoTemplate("a hinge's curve");
        f[4].Number = h.UseYieldForce ? 1 : 0;
        f[5].Number = h.UseYieldDispl ? 1 : 0;
        SetDouble(f[6], h.ForceSF); SetDouble(f[7], h.DisplSF); SetDouble(f[8], h.NegForceSF); SetDouble(f[9], h.NegDisplSF);
        n.Field("CurveType")!.Number = h.CurveType;
        f[0].Number = h.AddBC ? 1 : 0;
        f[1].Number = h.AddCD ? 1 : 0;
        SetDouble(f[10], h.Length);
        f[11].Number = h.LengthAbsolute ? 0 : 1;
        if (h.CurveType == 2 && h.Dof is >= 1 and <= 3 && !h.UseYieldForce) NotProvenInEtabs($"the stress scale factor of hinge {name}");
        (double F, double D) Half((double F, double D) p, (double F, double D) q) => ((p.F + q.F) / 2, (p.D + q.D) / 2);
        var (b, c, d, e) = (h.Positive[0], h.Positive[1], h.Positive[2], h.Positive[3]);
        var (ne, nd, nc, nb) = (h.Negative[0], h.Negative[1], h.Negative[2], h.Negative[3]);
        var bc = h.BC ?? (Half(b, c), Half(nb, nc));
        var cd = h.CD ?? (Half(c, d), Half(nc, nd));
        var all = new[] { ne, nd, cd.Negative, nc, bc.Negative, nb, (0.0, 0.0), b, bc.Positive, c, cd.Positive, d, e };
        Doubles(curve.Field("Displacement")!, all.Select(p => p.Item2));
        Doubles(curve.Field("Force")!, all.Select(p => p.Item1));
        Doubles(curve.Field("PositiveAcceptance")!, h.AcceptPositive);
        Doubles(curve.Field("NegativeAcceptance")!, h.AcceptNegative);
        var hyst = n.Field("Hysteresis")?.Items ?? throw NoTemplate("a hinge's hysteresis");
        hyst[5].Number = h.Extrapolated ? 1 : 0;
        var raw = new byte[8];
        BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(4), h.Hysteresis);
        hyst[11].Bytes = raw;
        for (var i = 0; i < 5; i++) SetDouble(hyst[12 + i], h.Pivot[i]);
        SetDouble(hyst[19], h.ConcreteFactor);
        if (!h.Brb.SequenceEqual([1, 25, 50, 0, 1, 25, 50, 0]) || !h.BrbSymmetric)
        {
            var brb = hyst[17].Items ?? throw NoTemplate("a hinge's BRB hardening values");
            for (var i = 0; i < 8; i++) SetDouble(brb[i], h.Brb[i]);
            hyst[18].Number = h.BrbSymmetric ? 1 : 0;
            NotProvenInEtabs($"the BRB hardening values of hinge {name}");
        }
        var deg = hyst[20].Items ?? throw NoTemplate("a hinge's degrading values");
        for (var i = 0; i < 12; i++) SetDouble(deg[i], h.Degrading[i]);
        hyst[21].Number = h.DegradingSymmetric ? 1 : 0;
        SetDouble(hyst[22], h.DegradingStiffness);
        SetDouble(hyst[23], h.DegradingLargerSmaller);
    }

    /// <summary>A record ETABS saved, from Seeds/records-etabs.txt, read with the model's layouts.</summary>
    Value SeedRecord(string record, string key)
    {
        var line = SeedRecords.Value.FirstOrDefault(l => l.Record == record && l.Key == key);
        if (line.Hex is null) throw NoTemplate($"a saved {record} ({key})");
        return Model.Layouts.ReadRecord(Convert.FromHexString(line.Hex), IsSafe227 && key != "SAFE20" ? 2305 : Model.Version);
    }

    /// <summary>The records of one key, in the order ETABS has them.</summary>
    List<Value> SeedList(string key) => [.. SeedRecords.Value.Where(l => l.Key == key).Select(l => Model.Layouts.ReadRecord(Convert.FromHexString(l.Hex), Model.Version))];

    static readonly Lazy<List<(string Record, string Key, string Hex)>> SeedRecords = new(() =>
    {
        using var stream = typeof(EdbEdits).Assembly.GetManifestResourceStream("records-etabs.txt") ?? throw new InvalidOperationException("The record list records-etabs.txt is missing.");
        using var reader = new StreamReader(stream);
        var list = new List<(string, string, string)>();
        while (reader.ReadLine() is { } l)
        {
            if (l.Length == 0 || l[0] == '#') continue;
            var p = l.Split(' ', 3);
            list.Add((p[0], p[1], p[2].Trim()));
        }
        return list;
    });
}
