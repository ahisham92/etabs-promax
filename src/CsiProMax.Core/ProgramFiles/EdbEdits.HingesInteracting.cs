using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Interacting hinge definitions (Define > Hinge Properties: Interacting M2M3, PM2, PM2M3), written from the form's rows
/// as ETABS 23.2 saved K02-hinges-interacting (batch K, 2026-12-05): a copy of K02's own hinge of that type
/// (Seeds/records-etabs.txt, keys interacting-9, -7, -10; the type is field 2: 9 M2M3, 7 PM2, 10 PM2M3) with its name,
/// the moment-rotation curves (one per axial force; points as the one-degree-of-freedom hinges keep them, negative side
/// the mirror), each curve's IO, LS, CP, the PM2 axial forces (hysteresis group 2's force list, K-PM2-A's -100, 0, 100 kN),
/// and for a user surface the P, M2, M3 over scale factor of every point (Interaction1's three lists, point by point,
/// curves inside) and the three scale factors (Interaction1 fields 15-17). K02's K-*-B differ from K-*-A only in
/// SSRelLen, which the record does not hold, so every other option stays at K02's value and other values are refused.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>An interacting hinge's values: per curve points B, C, D, E as (moment, rotation) and IO, LS, CP; the PM2
    /// axial forces; for a user surface P, M2, M3 over scale factor by point then curve, and the three scale factors.</summary>
    public sealed record InteractingHinge(int Type, IReadOnlyList<(double F, double D)[]> Curves, IReadOnlyList<double[]> Acceptance, double[] Forces,
        double[]? SurfaceP = null, double[]? SurfaceM2 = null, double[]? SurfaceM3 = null, double[]? ScaleFactors = null);

    /// <summary>The interacting hinge tables and the type number K02 shows for each.</summary>
    public static readonly IReadOnlyDictionary<string, int> InteractingHingeTables = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    {
        ["Hinge Definitions - Interacting M2M3"] = 9, ["Hinge Definitions - Interacting PM2"] = 7, ["Hinge Definitions - Interacting PM2M3"] = 10,
    };

    public void AddInteractingHinge(string name, InteractingHinge h)
    {
        if (!InteractingHingeTables.Values.Contains(h.Type)) throw Refused("an interacting hinge type K02 did not show");
        var section = Model.Section(LoadsSection).Items;
        if (section is null || section.Count <= HingePropertyList || section[HingePropertyList].Kind != Kind.List) throw NoTemplate("the hinge property list");
        var list = section[HingePropertyList];
        if (list.Items?.Any(x => x.Field("Name")?.Text == name) == true) throw Refused($"a second hinge property named {name}");
        var hinge = Fresh(SeedRecord("HingeProperty@3", "interacting-" + h.Type.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        SetText(hinge.Field("Name")!, name);
        var n = hinge.Field("Nonlinear")!;
        var curves = n.Field("Curves")?.Items ?? throw NoTemplate("a hinge's curves");
        if (curves.Count != h.Curves.Count || h.Acceptance.Count != h.Curves.Count) throw Refused($"{h.Curves.Count} curves where K02 showed {curves.Count}");
        (double F, double D) Half((double F, double D) p, (double F, double D) q) => ((p.F + q.F) / 2, (p.D + q.D) / 2);
        for (var k = 0; k < curves.Count; k++)
        {
            if (h.Curves[k].Length != 4 || h.Acceptance[k].Length != 3) throw Refused("a curve without points B to E and IO, LS, CP");
            var (b, c, d, e) = (h.Curves[k][0], h.Curves[k][1], h.Curves[k][2], h.Curves[k][3]);
            (double F, double D) M((double F, double D) p) => (-p.F, -p.D);
            var all = new[] { M(e), M(d), M(Half(c, d)), M(c), M(Half(b, c)), M(b), (0.0, 0.0), b, Half(b, c), c, Half(c, d), d, e };
            Doubles(curves[k].Field("Displacement")!, all.Select(p => p.Item2));
            Doubles(curves[k].Field("Force")!, all.Select(p => p.Item1));
            Doubles(curves[k].Field("PositiveAcceptance")!, h.Acceptance[k]);
            Doubles(curves[k].Field("NegativeAcceptance")!, h.Acceptance[k].Select(x => -x));
        }
        if (h.Type == 7)
        {
            var forces = n.Items![^1].Items?.FirstOrDefault()?.Items?[2].Items?[2] ?? throw NoTemplate("a PM2 hinge's axial forces");
            Doubles(forces, h.Forces);
        }
        if (h.SurfaceP is not null)
        {
            if (h.Type != 10 || h.SurfaceM2 is null || h.SurfaceM3 is null || h.ScaleFactors is not { Length: 3 }) throw Refused("a user surface K02 did not show");
            var s = hinge.Field("Interaction1")!.Items!;
            Doubles(s[6], h.SurfaceP); Doubles(s[7], h.SurfaceM2); Doubles(s[8], h.SurfaceM3);
            for (var i = 0; i < 3; i++) SetDouble(s[15 + i], h.ScaleFactors[i]);
        }
        (list.Items ??= []).Add(hinge);
        Changed();
    }
}
