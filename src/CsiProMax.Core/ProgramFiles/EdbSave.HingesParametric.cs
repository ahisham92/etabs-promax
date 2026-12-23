using CsiProMax.E2k;
using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Parametric hinge definitions in the .EDB. The Engine keeps one only as the form's row; it is written
/// (EdbEdits.AddParametricHinge) with each value where ETABS 23.2 keeps it (GP9b, 2026-12-23: 35 hinges, a value of its own
/// in every field) and read back value by value. What does not apply to the hinge's own options is not written, as ETABS
/// itself leaves it (its read-back of GP9b shows those blank).
/// </summary>
public static partial class EdbSave
{
    /// <summary>When a value applies: the options of the row that switch it on.</summary>
    sealed record ParametricOptions(bool Curvature, bool YieldForce, bool YieldDeformation, bool Trilinear, int Loss, int Degradation, bool Dependent);

    /// <summary>One value of the form: its place in the record, and when ETABS keeps it.</summary>
    sealed record ParametricValue(string Key, int At, Func<ParametricOptions, bool> Applies);

    static IEnumerable<ParametricValue> Run(int at, Func<ParametricOptions, bool> applies, params string[] keys) => keys.Select((k, i) => new ParametricValue(k, at + i, applies));

    static readonly string[] ParametricForceFactors = ["FSFTens", "FSFComp", "FSFBend2", "FSFBend3"], ParametricRotationFactors = ["MRDSFTens", "MRDSFComp", "MRDSFBend2", "MRDSFBend3"],
        ParametricCurvatureFactors = ["MCDSFTens", "MCDSFComp", "MCDSFBend2", "MCDSFBend3"], ParametricLevels = ["Deg1Bend2", "Deg2Bend2", "Deg3Bend2", "Deg1Bend3", "Deg2Bend3", "Deg3Bend3"],
        // GP9b shows only 1 in these five (ETABS took no value above 1), so their order is the form's.
        ParametricEnergies = ["DegBEnergy", "DegU1Energy", "DegC2Energy", "DegD3Energy", "DegEEnergy"];

    static readonly Dictionary<int, List<ParametricValue>> ParametricValues = new()
    {
        [13] =
        [
            .. Run(1, o => !o.YieldForce, ParametricForceFactors), .. Run(5, o => !o.Curvature, ParametricRotationFactors), .. Run(5, o => o.Curvature, ParametricCurvatureFactors),
            .. Run(9, _ => true, "AlphaT2", "AlphaC2", "AlphaT3", "AlphaC3", "Beta", "Gamma"), .. Run(17, o => o.Trilinear, "FUOverB"), .. Run(18, o => o.Loss > 0, "FDOverBAx", "FDOverBBend"),
            .. Run(20, _ => true, "AxFBal"), .. Run(21, o => o.Trilinear, "DUTens", "DUComp", "DUBend2", "DUBend3"), .. Run(25, o => o.Loss > 0, "DCBend2", "DCBend3"),
            .. Run(27, _ => true, "DETens", "DEComp", "DEBend2", "DEBend3"), .. Run(31, o => o.Loss > 0, "DOverCBend"), .. Run(33, o => o.Degradation == 2, ParametricLevels),
            .. Run(39, o => o.Degradation > 0, ParametricEnergies), .. Run(45, o => o.Dependent, "PU", "PL", "VU", "VL"),
            .. Run(49, o => !o.Dependent, "IO"), .. Run(49, o => o.Dependent, "IOAtPUVU", "IOAtPUVL", "IOAtPLVU", "IOAtPLVL"),
            .. Run(53, o => !o.Dependent, "LS"), .. Run(53, o => o.Dependent, "LSAtPUVU", "LSAtPUVL", "LSAtPLVU", "LSAtPLVL"),
            .. Run(57, o => !o.Dependent, "CP"), .. Run(57, o => o.Dependent, "CPAtPUVU", "CPAtPUVL", "CPAtPLVU", "CPAtPLVL"), .. Run(61, _ => true, "CapRatio"),
        ],
        [14] =
        [
            .. Run(1, o => !o.YieldForce, ParametricForceFactors), .. Run(6, o => !o.YieldDeformation && !o.Curvature, ParametricRotationFactors), .. Run(6, o => !o.YieldDeformation && o.Curvature, ParametricCurvatureFactors),
            .. Run(10, _ => true, "AlphaT2", "AlphaC2", "AlphaT3", "AlphaC3", "Beta", "Gamma"), .. Run(21, o => o.Loss == 2, "PUOverSF", "PLOverSF"), .. Run(23, o => o.Trilinear, "FUOverB"),
            .. Run(24, o => o.Loss > 0, "FDOverBAxPU", "FDOvBBendPU"), .. Run(26, o => o.Loss == 2, "FDOverBAxPL", "FDOvBBendPL"), .. Run(28, o => o.Trilinear, "DUTens", "DUComp", "DUBend2", "DUBend3"),
            .. Run(32, o => o.Loss > 0, "DCBend2PU", "DCBend3PU"), .. Run(34, o => o.Loss == 2, "DCBend2PL", "DCBend3PL"), .. Run(36, _ => true, "DETens", "DEComp", "DEBend2", "DEBend3"),
            .. Run(40, o => o.Loss > 0, "DOvCBendPU"), .. Run(41, o => o.Loss == 2, "DOvCBendPL"), .. Run(43, o => o.Degradation == 2, ParametricLevels), .. Run(49, o => o.Degradation > 0, ParametricEnergies),
            .. Run(55, o => o.Dependent, "PU", "PL"), .. Run(57, o => !o.Dependent, "IO"), .. Run(57, o => o.Dependent, "IOAtPU", "IOAtPL"), .. Run(59, o => !o.Dependent, "LS"), .. Run(59, o => o.Dependent, "LSAtPU", "LSAtPL"),
            .. Run(61, o => !o.Dependent, "CP"), .. Run(61, o => o.Dependent, "CPAtPU", "CPAtPL"), .. Run(63, _ => true, "CapRatio"),
        ],
    };

    static readonly HashSet<string> ParametricOptionKeys = new(StringComparer.OrdinalIgnoreCase)
        { "Name", "GUID", "FDType", "LengthType", "SSRelLen", "SSAbsLen", "UseYldForce", "UseYldDef", "ShapeType", "IsStrLoss", "StrLossType", "DegOption", "DefOption" };

    /// <summary>A parametric hinge the Engine holds as a row: what AddParametricHinge takes, or why not.</summary>
    public static EdbEdits.ParametricHinge? ParametricHingeFromRows(StructuralModel m, string name, out string? why)
    {
        why = null;
        var found = EdbEdits.ParametricHingeTables.Select(t => (t.Key, Dof: t.Value, Rows: m.DefinitionTables?.GetValueOrDefault(t.Key)?.Where(r => r.GetValueOrDefault("Name") == name).ToList() ?? []))
            .Where(t => t.Rows.Count > 0).ToList();
        if (found.Count != 1) { why = found.Count == 0 ? "no rows of a parametric hinge table" : "rows in more than one parametric hinge table"; return null; }
        var (_, dof, rows) = found[0];
        if (rows.Count != 1) { why = "more than one row (the form has one)"; return null; }
        var row = rows[0];
        var values = ParametricValues[dof];
        if (row.FirstOrDefault(kv => kv.Value.Length > 0 && !ParametricOptionKeys.Contains(kv.Key) && !values.Exists(v => v.Key.Equals(kv.Key, StringComparison.OrdinalIgnoreCase))) is { Key: { } extra })
        { why = $"a value the form does not have ({extra})"; return null; }
        string V(string k) => row.GetValueOrDefault(k) ?? "";
        // An option by its words, the first of the list where the row gives none; -1 for words the program does not have.
        int Option(string key, params string[][] words) => V(key).Length == 0 ? 0 : Array.FindIndex(words, w => w.Any(x => x.EndsWith('*') ? V(key).StartsWith(x[..^1], StringComparison.OrdinalIgnoreCase) : V(key).Equals(x, StringComparison.OrdinalIgnoreCase)));
        string[] yes = ["Yes", "True"], no = ["No", "False"];
        var concrete = dof == 13;
        var curve = Option("FDType", ["Moment-Rotation"], ["Moment-Curvature"]);
        var force = Option("UseYldForce", yes, no);
        var deformation = Option("UseYldDef", yes, no);
        var shape = Option("ShapeType", ["EPP", "Elastic Perfectly Plastic"], ["Trilinear"]);
        var loss = concrete ? Option("IsStrLoss", no, yes) : Option("StrLossType", ["None"], ["Independent*"], ["Dependent*"]);
        var degradation = Option("DegOption", ["None"], ["BUCDE", "Based on BUCDE*"], ["User", "User Defined"]);
        var dependent = Option("DefOption", ["Independent*"], ["Dependent*"]);
        foreach (var (key, given) in new[] { ("FDType", curve), ("UseYldForce", force), ("UseYldDef", deformation), ("ShapeType", shape), (concrete ? "IsStrLoss" : "StrLossType", loss), ("DegOption", degradation), ("DefOption", dependent) })
            if (given < 0) { why = $"{key} {V(key)}"; return null; }
        // ETABS's own words on the option: "The BUCDE option is only applicable when strength loss is included". Its table took it all the same (GP9b's DEG1).
        var options = new ParametricOptions(curve == 1, force == 0, deformation == 0, shape == 1, loss, degradation, dependent == 1);
        double length = 0.1;
        var absolute = options.Curvature && V("LengthType").Equals("Absolute", StringComparison.OrdinalIgnoreCase);
        if (options.Curvature)
        {
            var key = absolute ? "SSAbsLen" : "SSRelLen";
            if (V(key).Length > 0 || absolute)
            {
                if (!E2kText.TryNumber(V(key), out length) || length <= 0) { why = $"the hinge length {key} {V(key)}, which must be a number above 0"; return null; }
            }
        }
        var numbers = new Dictionary<int, double>();
        var notProven = new List<string>();
        foreach (var v in values.Where(v => V(v.Key).Length > 0))
        {
            if (!E2kText.TryNumber(V(v.Key), out var x)) { why = $"{v.Key} {V(v.Key)}, which is not a number"; return null; }
            if (!v.Applies(options)) continue;
            if (ParametricEnergies.Contains(v.Key))
            {
                // GP9b: ETABS did not take a factor above 1 and kept its own.
                if (!(x >= 0 && x <= 1)) { why = $"{v.Key} {V(v.Key)}: ETABS takes an energy degradation factor from 0 to 1"; return null; }
                if (x != 1) notProven.Add($"the energy degradation factor {v.Key}");
            }
            numbers[v.At] = x;
        }
        // The copied record holds K02's factors of 1 m; ETABS's own, where the row gives none that apply, are 1 (GP9b's CURV).
        for (var i = concrete ? 5 : 6; i < (concrete ? 9 : 10); i++) numbers.TryAdd(i, 1);
        var kept = new Dictionary<int, int> { [0] = options.YieldForce ? 1 : 0 };
        if (concrete) (kept[15], kept[16], kept[32], kept[44]) = (options.Trilinear ? 3 : 1, loss, degradation, options.Dependent ? 3 : 1);
        else (kept[5], kept[16], kept[17], kept[42], kept[54]) = (options.YieldDeformation ? 1 : 0, options.Trilinear ? 3 : 1, loss, degradation, options.Dependent ? 2 : 1);
        return new EdbEdits.ParametricHinge(dof, options.Curvature ? 2 : 1, length, absolute, numbers, kept, notProven);
    }

    static IEnumerable<string> ParametricNames(StructuralModel m) =>
        EdbEdits.ParametricHingeTables.Keys.SelectMany(t => m.DefinitionTables?.GetValueOrDefault(t) ?? []).Select(r => r.GetValueOrDefault("Name") ?? "").Where(n => n.Length > 0);

    /// <summary>The parametric hinges a save writes from their rows: names only the Engine's model has rows of, that parse.</summary>
    static HashSet<string> RowParametricHinges(StructuralModel before, StructuralModel target)
    {
        var had = ParametricNames(before).ToHashSet(StringComparer.Ordinal);
        return ParametricNames(target).Where(n => !had.Contains(n) || HingeChanged(before, target, EdbEdits.ParametricHingeTables.Keys, n)).Distinct().Where(n => ParametricHingeFromRows(target, n, out _) is not null).ToHashSet(StringComparer.Ordinal);
    }

    static void ParametricHingePlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do)
    {
        foreach (var name in RowParametricHinges(was, now).Order(StringComparer.Ordinal))
        {
            var h = ParametricHingeFromRows(now, name, out _)!;
            HingeStep(was, EdbEdits.ParametricHingeTables.Keys, name, "hinge definition", Do, (e, name) => e.AddParametricHinge(name, h));
        }
    }

    /// <summary>The written parametric hinge read back, value by value, against the Engine's row.</summary>
    static IEnumerable<string> ParametricRowDifferences(StructuralModel target, ICollection<string> hinges, Lazy<ProgramModel> opened)
    {
        if (hinges.Count == 0) yield break;
        var list = opened.Value.Section(6).Items?.ElementAtOrDefault(11)?.Items ?? [];
        static bool Near(double a, double b) => Math.Abs(a - b) <= 1e-9 * Math.Max(1, Math.Abs(b));
        foreach (var name in hinges.Order(StringComparer.Ordinal))
        {
            var h = ParametricHingeFromRows(target, name, out _);
            var rec = list.FirstOrDefault(x => x.Field("Name")?.Text == name);
            if (h is null || rec is null || rec.Items![2].Number != h.Dof || rec.Field(EdbEdits.ParametricRecord(h.Dof))?.Items is not { } own) { yield return $"hinge definition {name} is not in the file as a parametric hinge"; continue; }
            var curve = rec.Field("Nonlinear")!;
            var wrong = new List<string>();
            if (curve.Field("CurveType")!.Number != h.CurveType) wrong.Add("FDType");
            if (h.CurveType == 2 && (!Near(curve.Items![10].Double, h.Length) || curve.Items[11].Number != (h.LengthAbsolute ? 0 : 1))) wrong.Add("the hinge length");
            wrong.AddRange(h.Options.Where(o => own[o.Key].Number != o.Value).Select(o => $"the option at {o.Key}"));
            wrong.AddRange(h.Numbers.Where(n => !Near(own[n.Key].Double, n.Value)).Select(n => $"{ParametricValues[h.Dof].First(v => v.At == n.Key).Key} {E2kText.Number(n.Value)} (file {E2kText.Number(own[n.Key].Double)})"));
            if (wrong.Count > 0) yield return $"hinge definition {name}: {string.Join(", ", wrong)} is not in the file";
        }
    }
}
