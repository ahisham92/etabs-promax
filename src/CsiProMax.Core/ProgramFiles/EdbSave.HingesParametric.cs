using CsiProMax.E2k;
using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Parametric hinge definitions in the .EDB (batch K, 2026-12-05). The Engine keeps one only as the form's rows; a new
/// one is written (EdbEdits.AddParametricHinge) when its rows are the ones K02 sent, as ETABS 23.2 kept them. No field of
/// the record is mapped yet (K02's A and B differ only in SSRelLen, which ETABS does not keep), so any other value is
/// refused by its key. Keys ETABS's read-back of K02 shows are needed; the others K02 sent may be left out or must be
/// K02's. LengthType, SSRelLen and SSAbsLen are not kept by ETABS for these hinges (K02's read-back) and are not compared.
/// </summary>
public static partial class EdbSave
{
    static readonly string[] ParametricShared =
    [
        "FDType=Moment-Rotation", "UseYldForce=Yes", "AlphaT2=2", "AlphaC2=2", "AlphaT3=2", "AlphaC3=2", "Beta=1.1", "Gamma=1.4",
        "ShapeType=Elastic Perfectly Plastic", "FUOverB=1.5", "DUTens=1.2", "DUComp=1.2", "DUBend2=1.2", "DUBend3=1.2", "DETens=9", "DEComp=9", "DEBend2=9",
        "DEBend3=9", "DegOption=None", "DegBEnergy=1", "Deg1Bend2=3", "Deg1Bend3=3", "DegU1Energy=1", "Deg2Bend2=5", "Deg2Bend3=5", "DegC2Energy=1",
        "Deg3Bend2=7", "Deg3Bend3=7", "DegD3Energy=1", "DegEEnergy=1", "DefOption=Independent", "PU=50", "PL=10", "IO=2", "LS=4", "CP=6", "CapRatio=1",
    ];

    // K02-hinges-interacting.spec's K-PC-A and K-PS-A (the every-button test's CPM-FH-PC and CPM-FH-PS), and the keys
    // ETABS's read-back of them shows (K02 README), which a row must give.
    static readonly Dictionary<int, (Dictionary<string, string> Sent, string[] Needed)> ParametricRows = new()
    {
        [13] = (Rows([.. ParametricShared, "MRDSFTens=1", "MRDSFComp=1", "MRDSFBend2=1", "MRDSFBend3=1", "IsStrLoss=No", "AxFBal=0.25", "FDOverBAx=0.6",
            "FDOverBBend=0.2", "DCBend2=1.5", "DCBend3=1.5", "DOverCBend=1.5", "VU=50", "VL=10", "IOAtPUVU=2", "LSAtPUVU=4", "CPAtPUVU=6", "IOAtPUVL=2", "LSAtPUVL=4",
            "CPAtPUVL=6", "IOAtPLVU=2", "LSAtPLVU=4", "CPAtPLVU=6", "IOAtPLVL=2", "LSAtPLVL=4", "CPAtPLVL=6"]),
            ["FDType", "UseYldForce", "MRDSFTens", "MRDSFComp", "MRDSFBend2", "MRDSFBend3", "AlphaT2", "AlphaC2", "AlphaT3", "AlphaC3", "Beta", "Gamma", "ShapeType",
             "IsStrLoss", "AxFBal", "DETens", "DEComp", "DEBend2", "DEBend3", "DegOption", "DefOption", "IO", "LS", "CP", "CapRatio"]),
        [14] = (Rows([.. ParametricShared, "UseYldDef=Yes", "StrLossType=None", "PUOverSF=0.5", "PLOverSF=0.2", "FDOverBAxPU=0.6", "FDOvBBendPU=0.2",
            "FDOverBAxPL=0.6", "FDOvBBendPL=0.2", "DCBend2PU=1.5", "DCBend3PU=1.5", "DCBend2PL=1.6", "DCBend3PL=1.6", "DOvCBendPU=1.5", "DOvCBendPL=1.6",
            "IOAtPU=2", "LSAtPU=4", "CPAtPU=6", "IOAtPL=2", "LSAtPL=4", "CPAtPL=6"]),
            ["FDType", "UseYldForce", "UseYldDef", "AlphaT2", "AlphaC2", "AlphaT3", "AlphaC3", "Beta", "Gamma", "ShapeType", "StrLossType", "DETens", "DEComp",
             "DEBend2", "DEBend3", "DegOption", "DefOption", "IO", "LS", "CP", "CapRatio"]),
    };

    static Dictionary<string, string> Rows(string[] pairs) => pairs.ToDictionary(p => p.Split('=', 2)[0], p => p.Split('=', 2)[1], StringComparer.OrdinalIgnoreCase);

    static readonly HashSet<string> ParametricNotKept = new(StringComparer.OrdinalIgnoreCase) { "Name", "GUID", "LengthType", "SSRelLen", "SSAbsLen" };

    /// <summary>The same value as K02's, by its words in the form or in ETABS's read-back (EPP, "Independent of P and V").</summary>
    static bool ParametricSame(string key, string given, string sent)
    {
        if (given.Equals(sent, StringComparison.OrdinalIgnoreCase)) return true;
        if (E2kText.TryNumber(given, out var x) && E2kText.TryNumber(sent, out var y)) return Math.Abs(x - y) <= 1e-9 * Math.Max(1, Math.Abs(y));
        return key.Equals("ShapeType", StringComparison.OrdinalIgnoreCase) && sent == "Elastic Perfectly Plastic" && given.Equals("EPP", StringComparison.OrdinalIgnoreCase)
            || key.Equals("DefOption", StringComparison.OrdinalIgnoreCase) && sent == "Independent" && given.StartsWith("Independent of P", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A parametric hinge the Engine holds as rows: its degree of freedom for AddParametricHinge, or why not.</summary>
    public static int? ParametricHingeFromRows(StructuralModel m, string name, out string? why)
    {
        why = null;
        var found = EdbEdits.ParametricHingeTables.Select(t => (t.Key, Dof: t.Value, Rows: m.DefinitionTables?.GetValueOrDefault(t.Key)?.Where(r => r.GetValueOrDefault("Name") == name).ToList() ?? []))
            .Where(t => t.Rows.Count > 0).ToList();
        if (found.Count != 1) { why = found.Count == 0 ? "no rows of a parametric hinge table" : "rows in more than one parametric hinge table"; return null; }
        var (_, dof, rows) = found[0];
        if (rows.Count != 1) { why = "more than one row (the form has one)"; return null; }
        var (sent, needed) = ParametricRows[dof];
        foreach (var (key, value) in rows[0])
        {
            if (value.Length == 0 || ParametricNotKept.Contains(key)) continue;
            if (!sent.TryGetValue(key, out var k02)) { why = $"{key} (K02 did not set it; its place in the record is not proven)"; return null; }
            if (!ParametricSame(key, value, k02)) { why = $"{key} {value} (only K02's {k02} is proven; its place in the record is not)"; return null; }
        }
        if (needed.FirstOrDefault(k => (rows[0].GetValueOrDefault(k) ?? "").Length == 0) is { } missing) { why = $"{missing} not given"; return null; }
        return dof;
    }

    static IEnumerable<string> ParametricNames(StructuralModel m) =>
        EdbEdits.ParametricHingeTables.Keys.SelectMany(t => m.DefinitionTables?.GetValueOrDefault(t) ?? []).Select(r => r.GetValueOrDefault("Name") ?? "").Where(n => n.Length > 0);

    /// <summary>The parametric hinges a save writes from their rows: names only the Engine's model has rows of, that are K02's.</summary>
    static HashSet<string> RowParametricHinges(StructuralModel before, StructuralModel target)
    {
        var had = ParametricNames(before).ToHashSet(StringComparer.Ordinal);
        return ParametricNames(target).Where(n => !had.Contains(n) || HingeChanged(before, target, EdbEdits.ParametricHingeTables.Keys, n)).Distinct().Where(n => ParametricHingeFromRows(target, n, out _) is not null).ToHashSet(StringComparer.Ordinal);
    }

    static void ParametricHingePlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do)
    {
        foreach (var name in RowParametricHinges(was, now).Order(StringComparer.Ordinal))
        {
            var dof = ParametricHingeFromRows(now, name, out _)!.Value;
            HingeStep(was, EdbEdits.ParametricHingeTables.Keys, name, "hinge definition", Do, (e, name) => e.AddParametricHinge(name, dof));
        }
    }

    /// <summary>The written parametric hinge against K02's own record, field by field (GUID and name aside): the same
    /// record reads back as K02's rows, which the Engine's rows were matched to.</summary>
    static IEnumerable<string> ParametricRowDifferences(StructuralModel target, ICollection<string> hinges, Lazy<ProgramModel> opened)
    {
        if (hinges.Count == 0) yield break;
        var file = opened.Value;
        var list = file.Section(6).Items?.ElementAtOrDefault(11)?.Items ?? [];
        var edits = new EdbEdits(file);
        static void Flat(Value v, List<string> o) { if (v.Items is not null) foreach (var x in v.Items) Flat(x, o); else if (v.Name is not ("Guid" or "Name")) o.Add(Convert.ToHexString(v.Bytes)); }
        foreach (var name in hinges.Order(StringComparer.Ordinal))
        {
            var dof = ParametricHingeFromRows(target, name, out _);
            var rec = list.FirstOrDefault(h => h.Field("Name")?.Text == name);
            if (dof is null || rec is null || rec.Items![2].Number != dof) { yield return $"hinge definition {name} is not in the file as a parametric hinge"; continue; }
            List<string> got = [], want = [];
            Flat(rec, got); Flat(edits.ParametricHingeSeed(dof.Value), want);
            if (!got.SequenceEqual(want)) yield return $"hinge definition {name}: the record is not K02's";
        }
    }
}
