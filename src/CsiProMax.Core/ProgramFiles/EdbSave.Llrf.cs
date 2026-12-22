using System.Globalization;
using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Design > Live Load Reduction Factors (set_live_load_reduction, every-option test of 0.4.115: None, Code, User, Curves,
/// Stories refused on the run copy and 00-base). The Engine keeps the form's rows with the model; here they become the
/// RLLF lines ETABS 23.2 writes for each method (tonight's E1-E5 .e2k, 2026-12-14), the lines are written into the
/// record (EdbEdits.SetLlrf) and proven by the read-back of the same lines. The form's rate is per m² and its areas in
/// m²; the file holds them in the model's length unit (E2: 7.5E-07 per mm², 15000000 mm²).
/// </summary>
public static partial class EdbSave
{
    const string LlrfKept = "model|LIVE LOAD REDUCTION";

    static bool IsRllf(string line) => E2kText.Tokenize(line) is { Count: > 0 } t && t[0].Equals("RLLF", StringComparison.OrdinalIgnoreCase);

    /// <summary>The kept form rows as ETABS's RLLF lines, in place of the model's own RLLF lines.</summary>
    static void LlrfWords(StructuralModel target)
    {
        if (target.Kept?.GetValueOrDefault(LlrfKept) is not { } rows || rows.FirstOrDefault(r => r.GetValueOrDefault("Row") == "Form") is not { } form) return;
        if (ModelUnits.LengthM(target.Units.Length) is not { } m || !(m > 0)) return;
        static string N(double v) => E2kText.Number(v);
        static string I(int v) => v.ToString(CultureInfo.InvariantCulture);
        double Num(Dictionary<string, string> r, string key, double or) => E2kText.TryNumber(r.GetValueOrDefault(key), out var v) ? v : or;
        var defaultMin = form.GetValueOrDefault("DefaultMin") == "Yes";
        string[] mins = defaultMin ? ["USEDEFAULTMIN", E2kText.Quote("YES")] : ["USEDEFAULTMIN", E2kText.Quote("NO"), "MINSINGLE", N(Num(form, "Single", 0.5)), "MINMULTI", N(Num(form, "Multiple", 0.4))];
        // Application to Columns "Apply to All Forces/Components": COLUMNALLFORCES "YES" after the minimums (F1, 2026-12-14).
        if (form.GetValueOrDefault("Columns") is { Length: > 0 } cols && cols != "Axial Load Only") mins = [.. mins, "COLUMNALLFORCES", E2kText.Quote("YES")];
        var lines = new List<string[]>();
        switch (form.GetValueOrDefault("Method"))
        {
            case "None": lines.Add(["RLLF", "METHOD", E2kText.Quote("NONE")]); break;
            case "Code": lines.Add(["RLLF", "METHOD", E2kText.Quote(form.GetValueOrDefault("Code") is { Length: > 0 } c ? c : "ASCE7-10"), .. mins]); break;
            case "User": lines.Add(["RLLF", "METHOD", E2kText.Quote("USERUBC97"), "USERR", N(Num(form, "Rate", 0.08) * m * m), "USERAMIN", N(Num(form, "MinArea", 0) / (m * m)), .. mins]); break;
            case "Curves":
                lines.Add(["RLLF", "METHOD", E2kText.Quote("USERCURVES"), .. mins]);
                foreach (var g in rows.Where(r => r.GetValueOrDefault("Row") == "Curve").GroupBy(r => r.GetValueOrDefault("Curve") ?? "1"))
                {
                    var p = 0;
                    foreach (var r in g)
                    {
                        p++;
                        string[] w = ["RLLF", "CURVE", g.Key, "CURVEPOINT", I(p), "TRIBAREA", N(Num(r, "Area", 0) / (m * m)), "REDFACTOR", N(Num(r, "Factor", 1))];
                        lines.Add(p == 1 ? [.. w, "DLOVERLL", N(Num(r, "DLLL", 1))] : w);
                    }
                }
                break;
            case "Stories":
                // X05 (2026-12-22): RLLF METHOD "USERSTORIES" COLUMNALLFORCES "YES", with no minimums between.
                lines.Add(["RLLF", "METHOD", E2kText.Quote("USERSTORIES"), .. mins.SkipWhile(w => w != "COLUMNALLFORCES")]);
                foreach (var r in rows.Where(r => r.GetValueOrDefault("Row") == "Stories"))
                    lines.Add(["RLLF", "NUMSTORY", I((int)Math.Round(Num(r, "Number", 1))), "REDFACTOR", N(Num(r, "Reduction", 1))]);
                break;
            default: return;
        }
        foreach (var list in LinesUnder(target, E2kSections.Controls)) list.RemoveAll(IsRllf);
        // Spaced as ETABS writes its .e2k: RLLF  METHOD "ASCE7-10"  USEDEFAULTMIN "YES" (the Engine's form check reads it so).
        static string Spaced(string[] w) => "  " + w[0] + "  " + string.Concat(Enumerable.Range(0, (w.Length - 1) / 2).Select(i => w[1 + 2 * i] + " " + w[2 + 2 * i] + "  "));
        target.Controls.AddRange(lines.Select(Spaced));
    }

    /// <summary>Changed RLLF lines, written; their line differences are taken. What the saves do not show is named.</summary>
    static void LlrfPlan(StructuralModel was, StructuralModel now, List<string> lineDiffs, HashSet<string> taken, Action<string, Action<EdbEdits>> Do, Action<string> No)
    {
        static List<List<string>> Lines(StructuralModel m) => LinesUnder(m, E2kSections.Controls).SelectMany(l => l).Where(IsRllf).Select(l => E2kText.Tokenize(l)).ToList();
        var b = Lines(now);
        var diffs = lineDiffs.Where(d => d.StartsWith("only in the file: RLLF ", StringComparison.Ordinal) || d.StartsWith("only in the Engine: RLLF ", StringComparison.Ordinal)).ToList();
        // The form set to what the file already says (00-base's ASCE7-10 with default minimums) is still the form's OK,
        // which ETABS saves (E1 after 00-base: the code 0 made 3, the stories block put in): written, not left unsaid.
        var formSet = now.Kept?.GetValueOrDefault(LlrfKept)?.Any(r => r.GetValueOrDefault("Row") == "Form") == true
            && was.Kept?.GetValueOrDefault(LlrfKept)?.Any(r => r.GetValueOrDefault("Row") == "Form") != true;
        if (diffs.Count == 0 && !formSet) return;
        taken.UnionWith(diffs);
        static double Num(List<string> w, string key, double or) => w.IndexOf(key) is var i && i >= 0 && i + 1 < w.Count && E2kText.TryNumber(w[i + 1], out var v) ? v : or;
        static string? Word(List<string> w, string key) => w.IndexOf(key) is var i && i >= 0 && i + 1 < w.Count ? E2kText.Unquote(w[i + 1]) : null;
        var head = b.FirstOrDefault(w => w.Contains("METHOD"));
        if (head is null) { No("removing the live load reduction method (Design > Live Load Reduction Factors): the file always holds one"); return; }
        var methodWord = Word(head, "METHOD") ?? "";
        var method = methodWord.ToUpperInvariant() switch { "NONE" => 0, "USERUBC97" => 2, "USERCURVES" => 3, "USERSTORIES" => 4, _ => 1 };
        var code = 0;
        if (method == 1 && !EdbEdits.LlrfCodeNumbers.TryGetValue(methodWord, out code))
        {
            No($"live load reduction by the code {methodWord} (Design > Live Load Reduction Factors): the saves show the code's number only for {string.Join(", ", EdbEdits.LlrfCodeNumbers.Keys)}");
            return;
        }
        var defaultMin = !string.Equals(Word(head, "USEDEFAULTMIN"), "NO", StringComparison.OrdinalIgnoreCase);
        var curves = b.Where(w => w.Contains("CURVE")).GroupBy(w => (int)Num(w, "CURVE", 1)).OrderBy(g => g.Key)
            .Select(g => (DlLl: g.Select(w => Num(w, "DLOVERLL", double.NaN)).FirstOrDefault(d => !double.IsNaN(d), 1),
                Points: (IReadOnlyList<(double, double)>)g.OrderBy(w => Num(w, "CURVEPOINT", 0)).Select(w => (Num(w, "TRIBAREA", 0), Num(w, "REDFACTOR", 1))).ToList())).ToList();
        var stories = b.Where(w => w.Contains("NUMSTORY")).Select(w => ((int)Num(w, "NUMSTORY", 1), Num(w, "REDFACTOR", 1))).ToList();
        var spec = new EdbEdits.LlrfSpec(method, code, Num(head, "USERR", 0), Num(head, "USERAMIN", 0), defaultMin, Num(head, "MINSINGLE", 0.5), Num(head, "MINMULTI", 0.4),
            [.. curves.Select(c => (c.DlLl, c.Points))], stories, string.Equals(Word(head, "COLUMNALLFORCES"), "YES", StringComparison.OrdinalIgnoreCase));
        Do($"live load reduction {methodWord}", e => e.SetLlrf(spec));
    }

    const string ConnectionKept = "model|STEEL CONNECTION PREFERENCES";
    const string BoltSpacingGroup = "Beam-Beam|Partial Depth", BoltSpacingItem = "Bolt Spacing, S";

    /// <summary>The kept connection preference rows changed only in Beam-Beam Partial Depth's bolt spacing (inches, as the
    /// Engine's form keeps them): the spacing in the model's length unit, the one change a save of ETABS's own shows (U2).</summary>
    static double? BoltSpacingOnly(StructuralModel was, StructuralModel now)
    {
        static Dictionary<string, string> Map(StructuralModel m) => (m.Kept?.GetValueOrDefault(ConnectionKept) ?? []).GroupBy(r => r.GetValueOrDefault("Group") + "|" + r.GetValueOrDefault("Item"))
            .ToDictionary(g => g.Key, g => g.Last().GetValueOrDefault("Value") ?? "", StringComparer.Ordinal);
        var (a, b) = (Map(was), Map(now));
        var changed = a.Keys.Union(b.Keys).Where(k => a.GetValueOrDefault(k) != b.GetValueOrDefault(k)).ToList();
        if (changed is not [var only] || only != BoltSpacingGroup + "|" + BoltSpacingItem) return null;
        if (!E2kText.TryNumber(b.GetValueOrDefault(only), out var inches) || !(inches > 0) || ModelUnits.LengthM(now.Units.Length) is not { } m || !(m > 0)) return null;
        return Math.Round(inches * 0.0254 / m, 9); // 80 mm typed as 3.1496... in comes back as 80, not 79.99999999999999
    }

    static void ConnectionPlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do)
    {
        if (BoltSpacingOnly(was, now) is { } spacing)
            Do($"steel connection preferences: {BoltSpacingGroup} {BoltSpacingItem} {E2kText.Number(spacing)}", e => e.SetBeamBeamBoltSpacing(spacing));
    }
}
