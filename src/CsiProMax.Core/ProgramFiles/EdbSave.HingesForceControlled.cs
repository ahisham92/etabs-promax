using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Force-controlled hinge definitions in the .EDB (batch K, K02-hinges-interacting, 2026-12-05). A new one is written
/// from the form's single row (EdbEdits.AddForceControlledHinge) only when every value but RatioPos (Moment M3) or
/// CapFactor (Interacting P-M2-M3) is the one K02 was made with, since K02 moved only those; any other value is refused
/// by name. A value may be given as K02's spec sent it or as ETABS's own table save reads it back (blank where the
/// save leaves it out, EPP); the interaction-surface scale factors of the P-M2-M3 hinge also in the N-mm of the file.
/// The written record must equal the seed with that one value, field for field (GUIDs aside).
/// </summary>
public static partial class EdbSave
{
    static readonly IReadOnlyDictionary<string, Dictionary<string, string[]>> ForceControlledValues = new Dictionary<string, Dictionary<string, string[]>>(StringComparer.OrdinalIgnoreCase)
    {
        ["Hinge Definitions - Force Controlled - Moment M3"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["IsSymmetric"] = ["Yes"], ["MaxType"] = ["Proportion"], ["RatioNeg"] = ["-1", ""], ["ForcePos"] = ["0", ""], ["ForceNeg"] = ["0", ""], ["DropLoad"] = ["No"],
            ["IOPos"] = ["1"], ["LSPos"] = ["1"], ["CPPos"] = ["1"], ["IONeg"] = ["-1", ""], ["LSNeg"] = ["-1", ""], ["CPNeg"] = ["-1", ""],
        },
        ["Hinge Definitions - Force Controlled - Interacting PM2M3"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["DropLoad"] = ["No"], ["IO"] = ["1"], ["LS"] = ["1"], ["CP"] = ["1"], ["IntSurfType"] = ["ASCE 41-13"], ["AxLoadDisp"] = ["Elastic-Perfectly Plastic", "EPP"],
            ["SymType"] = ["Doubly Symmetric", ""], ["NumCurves"] = ["5", ""], ["NumPoints"] = ["11", ""], ["PSF"] = ["0.001", "1", ""], ["M2SF"] = ["0.0001", "100", ""],
            ["M3SF"] = ["0.0001", "100", ""], ["POvSFFirst"] = ["-1", ""], ["POvSFLast"] = ["1", ""], ["M2OvSFFirst"] = ["0", ""], ["M2OvSFLast"] = ["0", ""],
            ["M3OvSFFirst"] = ["0", ""], ["M3OvSFLast"] = ["0", ""], ["Curve"] = [""], ["Point"] = [""], ["POverSF"] = [""], ["M2OverSF"] = [""], ["M3OverSF"] = [""],
        },
    };

    static string ForceControlledKey(string table) => table.EndsWith("Moment M3", StringComparison.OrdinalIgnoreCase) ? "RatioPos" : "CapFactor";

    /// <summary>A force-controlled hinge the Engine holds as rows: its table and RatioPos or CapFactor, or why not.</summary>
    public static (string Table, double Value)? ForceControlledFromRows(StructuralModel m, string name, out string? why)
    {
        why = null;
        var found = EdbEdits.ForceControlledTables.Keys.Select(t => (Table: t, Rows: m.DefinitionTables?.GetValueOrDefault(t)?.Where(r => r.GetValueOrDefault("Name") == name).ToList() ?? []))
            .Where(t => t.Rows.Count > 0).ToList();
        if (found.Count != 1) { why = found.Count == 0 ? "no rows of a force-controlled hinge table" : "rows in more than one force-controlled hinge table"; return null; }
        var (table, rows) = found[0];
        if (rows.Count != 1) { why = "more than one row (an interaction surface of its own; K02 showed only ASCE 41-13's)"; return null; }
        var allowed = ForceControlledValues[table];
        var key = ForceControlledKey(table);
        foreach (var (k, v) in rows[0])
        {
            if (k is "Name" || k.Equals("GUID", StringComparison.OrdinalIgnoreCase) || k.Equals(key, StringComparison.OrdinalIgnoreCase)) continue;
            if (!allowed.TryGetValue(k, out var ok)) { if (v.Length > 0) { why = $"a value the writer does not know yet ({k})"; return null; } continue; }
            if (!ok.Any(a => Same(a, v))) { why = $"{k} {v} (K02 showed only {string.Join(" or ", ok.Where(a => a.Length > 0))})"; return null; }
        }
        foreach (var (k, ok) in allowed)
            if (!ok.Contains("") && (rows[0].GetValueOrDefault(k) ?? "").Length == 0) { why = $"{k} not given"; return null; }
        if (!E2kText.TryNumber(rows[0].GetValueOrDefault(key) ?? "", out var value) || !(value > 0)) { why = $"{key} not given as a number above 0"; return null; }
        return (table, value);

        static bool Same(string a, string b) => a.Equals(b.Trim(), StringComparison.OrdinalIgnoreCase) || a.Length > 0 && E2kText.TryNumber(a, out var x) && E2kText.TryNumber(b, out var y) && x == y;
    }

    static IEnumerable<string> ForceControlledNames(StructuralModel m) =>
        EdbEdits.ForceControlledTables.Keys.SelectMany(t => m.DefinitionTables?.GetValueOrDefault(t) ?? []).Select(r => r.GetValueOrDefault("Name") ?? "").Where(n => n.Length > 0);

    /// <summary>The force-controlled hinges a save writes from their rows: names only the Engine's model has rows of, that parse.</summary>
    static HashSet<string> RowForceControlled(StructuralModel before, StructuralModel target)
    {
        var had = ForceControlledNames(before).ToHashSet(StringComparer.Ordinal);
        return ForceControlledNames(target).Where(n => !had.Contains(n) || HingeChanged(before, target, EdbEdits.ForceControlledTables.Keys, n)).Distinct().Where(n => ForceControlledFromRows(target, n, out _) is not null).ToHashSet(StringComparer.Ordinal);
    }

    static void ForceControlledPlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do)
    {
        foreach (var name in RowForceControlled(was, now).Order(StringComparer.Ordinal))
        {
            var (table, value) = ForceControlledFromRows(now, name, out _)!.Value;
            HingeStep(was, EdbEdits.ForceControlledTables.Keys, name, "force-controlled hinge definition", Do, (e, name) => e.AddForceControlledHinge(table, name, value));
        }
    }

    /// <summary>Each written force-controlled hinge against the record its rows make: the same, field for field, GUIDs aside.</summary>
    static IEnumerable<string> ForceControlledRowDifferences(StructuralModel target, ICollection<string> hinges, Lazy<ProgramModel> opened)
    {
        if (hinges.Count == 0) yield break;
        var file = opened.Value;
        var list = file.Section(6).Items?.ElementAtOrDefault(11)?.Items ?? [];
        var edits = new EdbEdits(file);
        foreach (var name in hinges.Order(StringComparer.Ordinal))
        {
            if (ForceControlledFromRows(target, name, out var why) is not var (table, value)) { yield return $"force-controlled hinge definition {name}: {why}"; continue; }
            var rec = list.FirstOrDefault(h => h.Field("Name")?.Text == name);
            if (rec is null) { yield return $"force-controlled hinge definition {name} is not in the file"; continue; }
            if (!SameRecord(rec, edits.ForceControlledRecord(table, name, value)))
                yield return $"force-controlled hinge definition {name} is not in the file as its {ForceControlledKey(table)} {E2kText.Number(value)} makes it";
        }

        static bool SameRecord(Value a, Value b)
        {
            if (a.Name == "Guid" && b.Name == "Guid") return true;
            if (a.Kind != b.Kind || a.Name != b.Name || a.Class != b.Class || a.Format != b.Format) return false;
            if (a.Items is null || b.Items is null) return a.Items is null && b.Items is null && a.Bytes.AsSpan().SequenceEqual(b.Bytes);
            return a.Items.Count == b.Items.Count && a.Items.Zip(b.Items).All(p => SameRecord(p.First, p.Second));
        }
    }
}
