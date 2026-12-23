using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Interacting hinge definitions in the .EDB (K02 of batch K, 2026-12-05): written from the form's rows
/// (EdbEdits.AddInteractingHinge) and proven by reading the written record back as rows. Only the options K02 showed
/// are taken; any other value is refused by name. ETABS keeps neither LengthType, SSRelLen nor SSAbsLen in the record
/// (K-*-B = K-*-A with SSRelLen x1.1 saved the same bytes), nor the scale factors of an ASCE 41-13 surface (K02's
/// records hold 1, its read-back leaves them blank), so those are not compared.
/// </summary>
public static partial class EdbSave
{
    static readonly string[] InteractingPoints = ["A", "B", "C", "D", "E"];
    static readonly HashSet<string> InteractingNotKept = new(StringComparer.OrdinalIgnoreCase) { "Name", "GUID", "LengthType", "SSRelLen", "SSAbsLen" };
    // The options K02 sent for each table (its spec); a value in another word that ETABS's read-back uses is the same.
    static readonly Dictionary<string, string[]> InteractingCommon = new(StringComparer.OrdinalIgnoreCase)
    {
        ["FDType"] = ["Moment-Rotation"], ["AddBC"] = ["No"], ["AddCD"] = ["No"], ["BeyondE"] = ["Drops To Zero"], ["SFType"] = ["Yield Rotation", "Yield"],
        ["NumAngles"] = ["1"], ["MRAngle"] = ["0"], ["CurveAngle"] = ["0"],
    };
    static readonly Dictionary<int, Dictionary<string, string[]>> InteractingFixed = new()
    {
        [9] = new(StringComparer.OrdinalIgnoreCase) { ["IntSurfType"] = ["ASCE 41-13"], ["MRSymType"] = ["Circular"], ["AxialForce"] = ["0"], ["SymType"] = ["Doubly Symmetric", "Double"] },
        [7] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["IntSurfType"] = ["ASCE 41-13"], ["IsMRSym"] = ["Yes"], ["AxLoadDisp"] = ["Elastic-Perfectly Plastic", "EPP"], ["IsSymmetric"] = ["Yes"], ["NumPoints"] = ["11"],
            ["POvSFFirst"] = ["-1"], ["POvSFLast"] = ["1"], ["M2OvSFFirst"] = ["0"], ["M2OvSFLast"] = ["0"], ["NumForces"] = ["3"],
        },
        [10] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["IntSurfType"] = ["User Definition", "User"], ["MRSymType"] = ["Circular"], ["AxLoadDisp"] = ["Elastic-Perfectly Plastic", "EPP"], ["SymType"] = ["Doubly Symmetric", "Double"],
            ["NumCurves"] = ["5"], ["NumPoints"] = ["11"], ["POvSFFirst"] = ["-1"], ["POvSFLast"] = ["1"], ["M2OvSFFirst"] = ["0"], ["M2OvSFLast"] = ["0"],
            ["M3OvSFFirst"] = ["0"], ["M3OvSFLast"] = ["0"], ["NumForces"] = ["1"], ["MRForce"] = ["0"], ["CurveForce"] = ["0"],
        },
    };
    // Written from the rows (or, on an ASCE 41-13 surface, not kept by ETABS).
    static readonly Dictionary<int, string[]> InteractingWritten = new()
    {
        [9] = ["MRCurveNum", "MRPoint", "Moment", "Rotation", "IO", "LS", "CP", "M2SF", "M3SF"],
        [7] = ["MRCurveNum", "MRPoint", "Moment", "Rotation", "IO", "LS", "CP", "MRForce", "CurveForce", "PSF", "M2SF"],
        [10] = ["MRCurveNum", "MRPoint", "Moment", "Rotation", "IO", "LS", "CP", "PSF", "M2SF", "M3SF", "Point", "Curve", "POverSF", "M2OverSF", "M3OverSF"],
    };
    static readonly Dictionary<int, int> InteractingCurves = new() { [9] = 1, [7] = 3, [10] = 1 };

    static bool SameWord(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase) || E2kText.TryNumber(a, out var x) && E2kText.TryNumber(b, out var y) && Math.Abs(x - y) <= 1e-9 * Math.Max(1, Math.Abs(y));

    /// <summary>An interacting hinge the Engine holds as rows: what AddInteractingHinge takes, or why not.</summary>
    public static EdbEdits.InteractingHinge? InteractingHingeFromRows(StructuralModel m, string name, out string? why)
    {
        why = null;
        var found = EdbEdits.InteractingHingeTables.Select(t => (t.Key, Type: t.Value, Rows: m.DefinitionTables?.GetValueOrDefault(t.Key)?.Where(r => r.GetValueOrDefault("Name") == name).ToList() ?? []))
            .Where(t => t.Rows.Count > 0).ToList();
        if (found.Count != 1) { why = found.Count == 0 ? "no rows of an interacting hinge table" : "rows in more than one hinge table"; return null; }
        var (_, type, rows) = found[0];
        var fixedKeys = InteractingFixed[type];
        foreach (var r in rows)
            foreach (var (k, v) in r)
            {
                if (v.Length == 0 || InteractingNotKept.Contains(k) || InteractingWritten[type].Contains(k, StringComparer.OrdinalIgnoreCase)) continue;
                var allowed = fixedKeys.GetValueOrDefault(k) ?? InteractingCommon.GetValueOrDefault(k);
                if (allowed is null) { why = $"a value the writer does not know yet ({k})"; return null; }
                if (!allowed.Any(a => SameWord(a, v))) { why = $"{k} {v} (K02 showed only {allowed[0]})"; return null; }
            }
        double? Num(Dictionary<string, string> r, string k) => E2kText.TryNumber(r.GetValueOrDefault(k) ?? "", out var x) ? x : null;
        // The curves: points A to E of each MRCurveNum, IO, LS, CP on A.
        var count = InteractingCurves[type];
        var curves = new List<(double F, double D)[]>(); var accept = new List<double[]>();
        for (var c = 1; c <= count; c++)
        {
            var pts = rows.Where(r => Num(r, "MRCurveNum") == c && (r.GetValueOrDefault("MRPoint") ?? "").Length > 0).ToList();
            var by = new Dictionary<string, (double F, double D)>();
            foreach (var r in pts)
            {
                var p = r["MRPoint"];
                if (!InteractingPoints.Contains(p) || by.ContainsKey(p) || Num(r, "Moment") is not { } f || Num(r, "Rotation") is not { } d) { why = $"curve {c}: point {p} twice, unnamed or without its moment and rotation"; return null; }
                by[p] = (f, d);
            }
            if (by.Count != 5 || by["A"] != (0, 0)) { why = $"curve {c}: points A to E, with A at 0"; return null; }
            var a = pts.First(r => r["MRPoint"] == "A");
            if (Num(a, "IO") is not { } io || Num(a, "LS") is not { } ls || Num(a, "CP") is not { } cp) { why = $"curve {c}: IO, LS, CP"; return null; }
            if (pts.Any(r => r["MRPoint"] != "A" && (r.GetValueOrDefault("IO") ?? r.GetValueOrDefault("LS") ?? r.GetValueOrDefault("CP") ?? "").Length > 0)) { why = $"curve {c}: acceptance on a point other than A"; return null; }
            curves.Add([by["B"], by["C"], by["D"], by["E"]]);
            accept.Add([io, ls, cp]);
        }
        if (rows.Any(r => Num(r, "MRCurveNum") is { } c && (c < 1 || c > count))) { why = $"more than the {count} curve(s) K02 showed"; return null; }
        double[] forces = [];
        if (type == 7)
        {
            forces = rows.Select(r => Num(r, "MRForce")).Where(x => x is not null).Select(x => x!.Value).ToArray();
            if (forces.Length != 3) { why = "three axial forces (MRForce)"; return null; }
            foreach (var r in rows)
                if (Num(r, "CurveForce") is { } cf && Num(r, "MRCurveNum") is { } c && cf != forces[(int)c - 1]) { why = $"curve {c}'s CurveForce is not its MRForce"; return null; }
        }
        if (type != 10) return new EdbEdits.InteractingHinge(type, curves, accept, forces);
        // The user surface: 5 curves of 11 points, stored point by point with the curves inside.
        double[] sp = new double[55], m2 = new double[55], m3 = new double[55];
        var seen = new bool[55];
        foreach (var r in rows.Where(r => (r.GetValueOrDefault("Point") ?? "").Length > 0))
        {
            if (Num(r, "Point") is not { } pt || Num(r, "Curve") is not { } cu || pt < 1 || pt > 11 || cu < 1 || cu > 5 || pt % 1 != 0 || cu % 1 != 0
                || Num(r, "POverSF") is not { } pv || Num(r, "M2OverSF") is not { } a2 || Num(r, "M3OverSF") is not { } a3) { why = "a surface point without its point, curve and P, M2, M3 over scale factor"; return null; }
            var i = ((int)pt - 1) * 5 + (int)cu - 1;
            if (seen[i]) { why = $"surface point {pt} of curve {cu} twice"; return null; }
            (seen[i], sp[i], m2[i], m3[i]) = (true, pv, a2, a3);
        }
        if (seen.Any(s => !s)) { why = "all 11 points of the 5 surface curves"; return null; }
        var first = rows[0];
        if (Num(first, "PSF") is not { } psf || Num(first, "M2SF") is not { } sf2 || Num(first, "M3SF") is not { } sf3) { why = "PSF, M2SF, M3SF"; return null; }
        return new EdbEdits.InteractingHinge(type, curves, accept, [0], sp, m2, m3, [psf, sf2, sf3]);
    }

    static HashSet<string> RowInteractingHinges(StructuralModel before, StructuralModel target)
    {
        IEnumerable<string> Names(StructuralModel m) => EdbEdits.InteractingHingeTables.Keys.SelectMany(t => m.DefinitionTables?.GetValueOrDefault(t) ?? []).Select(r => r.GetValueOrDefault("Name") ?? "").Where(n => n.Length > 0);
        var had = Names(before).ToHashSet(StringComparer.Ordinal);
        return Names(target).Where(n => !had.Contains(n) || HingeChanged(before, target, EdbEdits.InteractingHingeTables.Keys, n)).Distinct().Where(n => InteractingHingeFromRows(target, n, out _) is not null).ToHashSet(StringComparer.Ordinal);
    }

    static void InteractingHingePlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do)
    {
        foreach (var name in RowInteractingHinges(was, now).Order(StringComparer.Ordinal))
        {
            var h = InteractingHingeFromRows(now, name, out _)!;
            HingeStep(was, EdbEdits.InteractingHingeTables.Keys, name, "hinge definition", Do, (e, name) => e.AddInteractingHinge(name, h));
        }
    }

    /// <summary>The written interacting hinge read back as the form's values (the record's own), against the Engine's rows.</summary>
    static IEnumerable<string> InteractingRowDifferences(StructuralModel target, ICollection<string> hinges, Lazy<ProgramModel> opened)
    {
        if (hinges.Count == 0) yield break;
        var file = opened.Value;
        var list = file.Section(6).Items?.ElementAtOrDefault(11)?.Items ?? [];
        static string N(double x) => E2kText.Number(x);
        foreach (var name in hinges.Order(StringComparer.Ordinal))
        {
            var rec = list.FirstOrDefault(h => h.Field("Name")?.Text == name);
            var table = EdbEdits.InteractingHingeTables.First(t => target.DefinitionTables?.GetValueOrDefault(t.Key)?.Exists(r => r.GetValueOrDefault("Name") == name) == true);
            if (rec is null || rec.Items![2].Number != table.Value) { yield return $"hinge definition {name} is not in the file as {table.Key[20..]}"; continue; }
            var n = rec.Field("Nonlinear")!;
            var back = new Dictionary<string, string>();
            var curves = n.Field("Curves")!.Items!;
            for (var c = 0; c < curves.Count; c++)
            {
                var d = curves[c].Field("Displacement")!.Items!; var fo = curves[c].Field("Force")!.Items!; var ap = curves[c].Field("PositiveAcceptance")!.Items!;
                var at = new[] { 6, 7, 9, 11, 12 };
                for (var j = 0; j < 5; j++) { back[$"{c + 1}{InteractingPoints[j]}Moment"] = N(fo[at[j]].Double); back[$"{c + 1}{InteractingPoints[j]}Rotation"] = N(d[at[j]].Double); }
                (back[$"{c + 1}IO"], back[$"{c + 1}LS"], back[$"{c + 1}CP"]) = (N(ap[0].Double), N(ap[1].Double), N(ap[2].Double));
            }
            var forces = table.Value == 7 ? n.Field("Hysteresis")!.Items![2].Items![2].Items!.Select(x => N(x.Double)).ToList() : [];
            var s = rec.Field("Interaction1")!.Items!;
            var rows = target.DefinitionTables![table.Key].Where(r => r.GetValueOrDefault("Name") == name).ToList();
            var f = 0;
            foreach (var r in rows)
            {
                var wrong = new List<string>();
                void Is(string key, string? got) { if ((r.GetValueOrDefault(key) ?? "") is { Length: > 0 } want && !(got is not null && SameWord(got, want))) wrong.Add($"{key}={want} (file {got ?? "none"})"); }
                if (r.GetValueOrDefault("MRCurveNum") is { Length: > 0 } cn && r.GetValueOrDefault("MRPoint") is { Length: > 0 } pt)
                {
                    Is("Moment", back.GetValueOrDefault(cn + pt + "Moment")); Is("Rotation", back.GetValueOrDefault(cn + pt + "Rotation"));
                    foreach (var k in new[] { "IO", "LS", "CP" }) Is(k, back.GetValueOrDefault(cn + k));
                }
                if (r.GetValueOrDefault("MRForce") is { Length: > 0 } && table.Value == 7) Is("MRForce", f < forces.Count ? forces[f++] : null);
                if (table.Value == 10)
                {
                    if (E2kText.TryNumber(r.GetValueOrDefault("Point") ?? "", out var pt2) && E2kText.TryNumber(r.GetValueOrDefault("Curve") ?? "", out var cu))
                    {
                        var i = ((int)pt2 - 1) * 5 + (int)cu - 1;
                        Is("POverSF", N(s[6].Items![i].Double)); Is("M2OverSF", N(s[7].Items![i].Double)); Is("M3OverSF", N(s[8].Items![i].Double));
                    }
                    Is("PSF", N(s[15].Double)); Is("M2SF", N(s[16].Double)); Is("M3SF", N(s[17].Double));
                }
                if (wrong.Count > 0) yield return $"hinge definition {name}: {string.Join(", ", wrong)} is not in the file";
            }
        }
    }
}
