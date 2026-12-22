using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Design > Live Load Reduction Factors, learnt from ETABS 23.2's own saves of tonight (2026-12-14,
/// pc-captures/tonight/results E1-E5, each saved from the one before): the record is section 1's item 31
/// (LLRFPreferences@1). Field 1 is the method (E1 None 0, E5 Code 1, E2 User 2, E3 Curves 3, E4 Stories 4); field 2 the
/// code of the Code method (3 ASCE7-10 in the run copy and E1-E4, 6 Eurocode 1991:2002 in E5, 12 UBC97; 0 in a new model,
/// which the program takes as ASCE7-10); 3 the user rate and 4 the least tributary area, both in the model's length unit
/// (E2: 7.5E-07 per mm² and 15000000 mm²); 5 and 6 the least factors; 11 "use default minimum" (1 yes); 12 the number of
/// curves and 14 the curves (points, areas, factors, DL/LL); 15 the number of rows by stories supported and the Z block
/// after it their counts and factors (E4: 1 2 3 / 1 0.9 0.8). A method keeps the other methods' values as they were
/// (E4 and E5 still hold E3's curve), so only the chosen method's fields are set.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>The Code method's code numbers the saves show (field 2).</summary>
    public static readonly IReadOnlyDictionary<string, int> LlrfCodeNumbers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    {
        // ASCE7-05 2: W07 of FINALSAVES2 (ETABS Plus 23.2, 2026-12-17), the code's field 0 -> 2 with field 10 at 1.
        ["ASCE7-05"] = 2, ["ASCE7-10"] = 3, ["Eurocode 1991:2002"] = 6, ["UBC97"] = 12,
    };

    /// <summary>One method of the form with its values, in the model's length unit.</summary>
    public sealed record LlrfSpec(int Method, int Code, double Rate, double MinArea, bool DefaultMin, double Single, double Multiple,
        IReadOnlyList<(double DlLl, IReadOnlyList<(double Area, double Factor)> Points)> Curves, IReadOnlyList<(int Stories, double Factor)> Stories, bool AllForces = false);

    /// <summary>Writes the live load reduction method and its values.</summary>
    public void SetLlrf(LlrfSpec s)
    {
        var llrf = Model.Section(1).Items is { Count: > 31 } s1 ? s1[31] : null;
        if (llrf is null || !Is(llrf, "LLRFPreferences", 1) || llrf.Items is not { Count: >= 18 } f) throw NoTemplate("the live load reduction preferences");
        if (s.Method is < 0 or > 4) throw Refused($"live load reduction method {s.Method}");
        f[1].Number = s.Method;
        // Application to Columns: field 10, 1 for "Apply to All Forces/Components" (F1, ETABS 23.2 Ultimate 2026-12-14:
        // ASCE7-10 code with All Forces, 1; E1-E5 Axial Load Only, 0; W07 of FINALSAVES2 the same with ASCE7-05). Shown
        // with stories too (X05 of FINALSAVES3, ETABS Plus 23.2 2026-12-22: User Defined By Stories Supported, 1); None's is not seen.
        if (s.AllForces && s.Method is not (1 or 2 or 3 or 4)) throw Refused($"live load reduction method {s.Method} applied to all column forces; no save shows it with no reduction method");
        f[10].Number = s.AllForces ? 1 : 0;
        // A new model's code is 0 until the form's OK, which puts the program's default there (00-base 0, E1 3).
        if (f[2].Number == 0) f[2].Number = 3;
        if (s.Method is 1 or 2 or 3)
        {
            f[11].Number = s.DefaultMin ? 1 : 0;
            if (!s.DefaultMin) { SetDouble(f[5], s.Single); SetDouble(f[6], s.Multiple); }
        }
        else f[11].Number = 0; // None and Stories have no minimums: E1 took 00-base's 1 to 0, X05 VD02's
        // The form's OK tidies what the other methods keep, as E1 shows after 00-base: a curve with no points is not
        // counted and has no DL/LL (00-base 1 curve [0, -, -, 1], E1 0 curves [0, -, -, 0]), and the stories block is
        // there with no rows (0 / 0) where the model had none.
        var all = f[14].Items ?? [];
        foreach (var c in all.Where(c => Is(c, "LLRFCurve", 1) && c.Items![0].Number == 0)) SetDouble(c.Items![3], 0);
        if (s.Method != 3) f[12].Number = all.TakeWhile(c => Is(c, "LLRFCurve", 1) && c.Items![0].Number > 0).Count();
        if (f[16].Items is null)
        {
            f[15].Number = 0;
            f[16].Items = [new Value { Kind = Kind.ListNoFlag, Name = "Stories", Items = [I32(0)] }, new Value { Kind = Kind.List, Name = "Factors", Items = [Dbl(0)] }];
            f[17].Items = null;
        }
        if (s.Method == 1) f[2].Number = s.Code;
        if (s.Method == 2) { SetDouble(f[3], s.Rate); SetDouble(f[4], s.MinArea); }
        if (s.Method == 3)
        {
            var curves = f[14].Items ?? [];
            if (s.Curves.Count == 0 || s.Curves.Count > curves.Count || curves.Take(s.Curves.Count).Any(c => !Is(c, "LLRFCurve", 1)))
                throw Refused($"{s.Curves.Count} live load reduction curves (the file holds room for {curves.Count})");
            for (var i = 0; i < s.Curves.Count; i++)
            {
                var c = curves[i].Items!;
                var (dl, points) = s.Curves[i];
                c[0].Number = points.Count;
                c[1].Items = points.Select(p => Dbl(p.Area)).ToList();
                c[2].Items = points.Select(p => Dbl(p.Factor)).ToList();
                SetDouble(c[3], dl);
            }
            f[12].Number = s.Curves.Count;
        }
        if (s.Method == 4)
        {
            if (s.Stories.Count == 0) throw Refused("live load reduction by stories supported with no rows");
            f[15].Number = s.Stories.Count;
            // E1-E5 hold the block even with no rows (0 / 0); a model that never had the form's OK holds its "absent" byte
            // and the one byte after it (00-base, the run copy): the block is put in its place, as ETABS's E4 has it.
            f[16].Items =
            [
                new Value { Kind = Kind.ListNoFlag, Name = "Stories", Items = s.Stories.Select(r => I32(r.Stories)).ToList() },
                new Value { Kind = Kind.List, Name = "Factors", Items = s.Stories.Select(r => Dbl(r.Factor)).ToList() },
            ];
            f[17].Items = null;
        }
        Changed();
    }

    /// <summary>Design > Steel Connection Design > Preferences, Beam-Beam Partial Depth "Bolt Spacing, S", as ETABS 23.2
    /// Ultimate saved U2 from U1 (2026-12-14, 75 -> 80 mm): item 851 of section 10's AutoDeskModel@13, in the model's length
    /// unit. The form's OK also stores the lengths it shows rounded to 0.1 (31.25 -> 31.3, 9.375 -> 9.4 at the items
    /// below in U2); the same is done here. No other preference is in a save yet.</summary>
    public void SetBeamBeamBoltSpacing(double value)
    {
        var model = Model.Section(10).Field("AutoDB")?.Field("Model");
        if (model is null || !Is(model, "AutoDeskModel", 13) || model.Items is not { Count: > 878 } f || f[851].Kind != Kind.Double) throw NoTemplate("the steel connection preferences (AutoDeskModel 13)");
        if (!(value > 0)) throw Refused($"a bolt spacing of {N(value)}");
        foreach (var k in RoundedOnOk)
            if (f[k].Kind == Kind.Double) SetDouble(f[k], Math.Round(f[k].Double, 1, MidpointRounding.AwayFromZero));
        SetDouble(f[851], value);
        Changed();
    }

    static readonly int[] RoundedOnOk = [457, 501, 544, 587, 709, 724, 751, 766, 793, 808, 835, 850];
}
