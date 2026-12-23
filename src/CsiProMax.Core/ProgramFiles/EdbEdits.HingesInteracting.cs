using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Interacting hinge definitions (Define > Hinge Properties: Interacting M2M3, PM2, PM2M3), written from the form's rows: a
/// copy of ETABS 23.2's own hinge of that type (K02-hinges-interacting, 2026-12-05; Seeds/records-etabs.txt, keys
/// interacting-9, -7, -10; the type is field 2) with each value where ETABS's save of 55 hinges kept it (GP9c and GP9d,
/// 2026-12-23; Ahmed 2026-12-23: every change to what the model has is written). One moment curve for each axial force and
/// angle, the forces outside; the negative side of each is its mirror. The forces and angles stand in the hysteresis group's
/// record of the type (1 PM2M3, 2 PM2, 4 M2M3), the interaction surface in the type's own Interaction record: its kind in 18,
/// proportional axial load in 0, a user surface's symmetry in 3 and 4, its lists point by point with the curves inside, its
/// ends in 9 and 12, its scale factors in 15 to 17, and an M2M3 hinge's axial force in 19. P-M3 (type 8, record 3, whose own
/// angle in the hysteresis group is 90) no ETABS save shows: it is written as P-M2 with its own moment, which is how SAP2000's
/// saves keep the two, and is named not proven.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>A moment curve: points B, C, D, E as (moment, rotation), the points between when given, and IO, LS, CP.</summary>
    public sealed record MomentCurve((double F, double D) B, (double F, double D) C, (double F, double D) D, (double F, double D) E, (double F, double D)? BC, (double F, double D)? CD, double[] Acceptance);

    /// <summary>A user interaction surface: how many curves and points, its symmetry (0 circular, 1 doubly symmetric, 2 none),
    /// P, M2 and M3 over scale factor by point then curve, and the three scale factors.</summary>
    public sealed record UserSurface(int Curves, int Points, int Symmetry, double[] P, double[] M2, double[] M3, double[] ScaleFactors);

    /// <summary>An interacting hinge's values. The surface kind is ETABS's own number: 0 the user's, 1 AISC-LRFD, 2 ASCE 41-13,
    /// 3 ACI 318-02, 4 from the material, 5 ASCE 41-17.</summary>
    public sealed record InteractingHinge(int Type, IReadOnlyList<MomentCurve> Curves, double[] Forces, double[] Angles, int Surface)
    {
        public int CurveType { get; init; } = 1;
        public double Length { get; init; } = 0.1;
        public bool LengthAbsolute { get; init; }
        public bool AddBC { get; init; }
        public bool AddCD { get; init; }
        public bool Extrapolated { get; init; }
        /// <summary>The user's scale factor for rotation or curvature; null for the yield one.</summary>
        public double? UserScale { get; init; }
        public int MomentSymmetry { get; init; }
        public bool Proportional { get; init; }
        public double AxialForce { get; init; }
        public UserSurface? User { get; init; }
        public IReadOnlyList<string> NotProven { get; init; } = [];
    }

    /// <summary>The interacting hinge tables and the type number K02 shows for each.</summary>
    public static readonly IReadOnlyDictionary<string, int> InteractingHingeTables = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    {
        ["Hinge Definitions - Interacting M2M3"] = 9, ["Hinge Definitions - Interacting PM2"] = 7,
        ["Hinge Definitions - Interacting PM3"] = 8, ["Hinge Definitions - Interacting PM2M3"] = 10,
    };

    public void AddInteractingHinge(string name, InteractingHinge h)
    {
        var section = Model.Section(LoadsSection).Items;
        if (section is null || section.Count <= HingePropertyList || section[HingePropertyList].Kind != Kind.List) throw NoTemplate("the hinge property list");
        var list = section[HingePropertyList];
        if (list.Items?.Any(x => x.Field("Name")?.Text == name) == true) throw Refused($"a second hinge property named {name}");
        (list.Items ??= []).Add(InteractingRecord(name, h));
        foreach (var what in h.NotProven) NotProvenInEtabs($"{what} of hinge {name}");
        Changed();
    }

    /// <summary>The hinge's record, as ETABS writes it.</summary>
    internal Value InteractingRecord(string name, InteractingHinge h)
    {
        if (!InteractingHingeTables.Values.Contains(h.Type)) throw Refused("an interacting hinge type K02 did not show");
        if (h.Curves.Count != Math.Max(1, h.Forces.Length) * h.Angles.Length) throw Refused($"{h.Curves.Count} moment curves for {h.Forces.Length} axial forces and {h.Angles.Length} angles");
        var hinge = Fresh(SeedRecord("HingeProperty@3", "interacting-" + (h.Type == 8 ? 7 : h.Type).ToString(System.Globalization.CultureInfo.InvariantCulture)));
        SetText(hinge.Field("Name")!, name);
        hinge.Items![2].Number = h.Type;
        var n = hinge.Field("Nonlinear")!;
        var f = n.Items!;
        (f[0].Number, f[1].Number, f[3].Number) = (h.AddBC ? 1 : 0, h.AddCD ? 1 : 0, h.Curves.Count);
        f[5].Number = h.UserScale is null ? 1 : 0;
        SetDouble(f[7], h.UserScale ?? 1); SetDouble(f[9], h.UserScale ?? 1);
        SetDouble(f[10], h.Length);
        f[11].Number = h.LengthAbsolute ? 0 : 1;
        n.Field("CurveType")!.Number = h.CurveType;
        var curves = n.Field("Curves") ?? throw NoTemplate("a hinge's curves");
        var like = curves.Items?.FirstOrDefault() ?? throw NoTemplate("a hinge's curve");
        curves.Items = h.Curves.Select(c =>
        {
            static (double F, double D) Half((double F, double D) p, (double F, double D) q) => ((p.F + q.F) / 2, (p.D + q.D) / 2);
            static (double F, double D) M((double F, double D) p) => (-p.F, -p.D);
            var curve = like.Clone();
            var (bc, cd) = (c.BC ?? Half(c.B, c.C), c.CD ?? Half(c.C, c.D));
            var all = new[] { M(c.E), M(c.D), M(cd), M(c.C), M(bc), M(c.B), (0.0, 0.0), c.B, bc, c.C, cd, c.D, c.E };
            Doubles(curve.Field("Displacement")!, all.Select(p => p.Item2));
            Doubles(curve.Field("Force")!, all.Select(p => p.Item1));
            Doubles(curve.Field("PositiveAcceptance")!, c.Acceptance);
            Doubles(curve.Field("NegativeAcceptance")!, c.Acceptance.Select(x => -x));
            return curve;
        }).ToList();

        var hyst = n.Field("Hysteresis")?.Items ?? throw NoTemplate("a hinge's hysteresis");
        hyst[0].Number = h.MomentSymmetry;
        hyst[5].Number = h.Extrapolated ? 1 : 0;
        var at = hyst[h.Type switch { 10 => 1, 7 => 2, 8 => 3, _ => 4 }].Items!;
        (at[0].Number, at[1].Number) = (Math.Max(1, h.Forces.Length), h.Angles.Length);
        Resize(at[2], h.Forces.Length == 0 ? [0] : h.Forces);
        Resize(at[3], h.Angles);

        InteractionSurface(hinge, h.Type, h.Surface, h.Proportional, h.AxialForce, h.User);
        return hinge;
    }

    /// <summary>The interaction surface of a hinge of this type, in the type's own record; the other three stay as they are.</summary>
    void InteractionSurface(Value hinge, int type, int surface, bool proportional, double axialForce, UserSurface? user)
    {
        var own = "Interaction" + (type switch { 10 => 1, 7 => 2, 8 => 3, _ => 4 }).ToString(System.Globalization.CultureInfo.InvariantCulture);
        // PM2M3's copy holds a user surface; ETABS's own first surface, which another surface keeps, stands in the M2M3 one.
        if (user is null) hinge.Field(own)!.Items = SeedRecord("HingeProperty@3", type == 9 ? "interacting-7" : "interacting-9").Field(type == 9 ? "Interaction4" : "Interaction" + own[^1])!.Clone().Items;
        var s = hinge.Field(own)!.Items!;
        s[0].Number = proportional ? 0 : -1;
        s[18].Number = surface;
        SetDouble(s[19], axialForce);
        if (user is not { } u) return;
        (s[1].Number, s[2].Number) = (u.Curves, u.Points);
        if (type is 7 or 8) s[5].Number = u.Symmetry == 1 ? 1 : 0;
        else (s[3].Number, s[4].Number) = (u.Symmetry == 1 ? 1 : 0, u.Symmetry == 0 ? 1 : 0);
        foreach (var (list, values) in new[] { (s[6], u.P), (s[7], u.M2), (s[8], u.M3) })
        {
            Resize(list, values);
            (list.Rows, list.Columns) = (u.Points, u.Curves);
        }
        var last = (u.Points - 1) * u.Curves;
        foreach (var (k, values) in new[] { (0, u.P), (1, u.M2), (2, u.M3) })
        {
            if (type != 9) { SetDouble(s[9 + k], values[0]); SetDouble(s[12 + k], values[last]); }
            SetDouble(s[15 + k], u.ScaleFactors[k]);
        }
    }

    /// <summary>A list of numbers with other numbers in it, however many.</summary>
    static void Resize(Value list, double[] values)
    {
        var like = list.Items?.FirstOrDefault() ?? throw NoTemplate($"the list {list.Name}");
        list.Items = values.Select(v => { var x = like.Clone(); SetDouble(x, v); return x; }).ToList();
        list.Columns = values.Length;
    }
}
