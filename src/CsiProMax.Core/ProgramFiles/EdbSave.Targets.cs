using System.Globalization;
using CsiProMax.E2k;
using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Design > Set Lateral Displacement Targets and Set Time Period Targets in the .EDB (batch J, J03-period-target and
/// J04-disp-target, ETABS 23.2, 2026-12-05). Both are lists at the end of section 8's steel preferences record:
/// DisplacementOptimization@2 (J04: GUID "~NothingString~", 0, the static case's place in the case list counted from 1,
/// the joint's place in the joint list counted from 1, the displacement in mm, 1 for active) and TimeOptimization@2
/// (J03: GUID "~NothingString~", the modal case's place counted from 1, the mode, the period in seconds, 1 for active).
/// Only what J03 and J04 showed is written: active targets, the rows being the whole list (a model with targets already
/// takes the rows' list in their place, every-button test 2026-12-06). A target switched off is named; the written
/// records must equal the ones the rows make, field for field.
/// </summary>
public static partial class EdbSave
{
    static readonly string[] TargetTables = [DefineTables.DisplacementTargets, DefineTables.PeriodTargets];

    /// <summary>A displacement target as the save writes it: the static case, the joint (unique name, or label and story),
    /// the displacement in mm.</summary>
    public sealed record DisplacementTarget(string Case, string? UniqueName, string? Label, string? Story, double Millimetres);

    /// <summary>A time period target as the save writes it.</summary>
    public sealed record PeriodTarget(string Case, int Mode, double Seconds);

    /// <summary>The targets of the Engine's rows, or why they are not written.</summary>
    public static (List<DisplacementTarget> Displacements, List<PeriodTarget> Periods)? TargetsFromRows(StructuralModel m, out string? why)
    {
        why = null;
        var (disp, period) = (new List<DisplacementTarget>(), new List<PeriodTarget>());
        var mm = LengthInMm(m.Units.Length);
        foreach (var r in m.DefinitionTables?.GetValueOrDefault(DefineTables.DisplacementTargets) ?? [])
        {
            if (!Active(r, out why)) return null;
            var c = r.GetValueOrDefault("StaticCase") ?? "";
            var (unique, label, story) = (Given(r, "UniqueName"), Given(r, "Label"), Given(r, "Story"));
            if (c.Length == 0) { why = "a displacement target without its load case"; return null; }
            if (unique is null && (label is null || story is null)) { why = $"a displacement target of {c} without its joint"; return null; }
            if (!E2kText.TryNumber(r.GetValueOrDefault("MaxDispl") ?? "", out var d) || !(d > 0)) { why = $"a displacement target of {c} without a displacement above 0"; return null; }
            if (mm is null) { why = $"a displacement target in length unit {m.Units.Length}"; return null; }
            disp.Add(new(c, unique, label, story, d * mm.Value));
        }
        foreach (var r in m.DefinitionTables?.GetValueOrDefault(DefineTables.PeriodTargets) ?? [])
        {
            if (!Active(r, out why)) return null;
            var c = r.GetValueOrDefault("ModalCase") ?? "";
            if (c.Length == 0) { why = "a time period target without its modal case"; return null; }
            if (!int.TryParse(r.GetValueOrDefault("ModeNum"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var mode) || mode < 1) { why = $"a time period target of {c} without a mode number"; return null; }
            if (!E2kText.TryNumber(r.GetValueOrDefault("TargetPeriod") ?? "", out var t) || !(t > 0)) { why = $"a time period target of {c} without a period above 0"; return null; }
            period.Add(new(c, mode, t));
        }
        return (disp, period);

        static string? Given(Dictionary<string, string> r, string key) => r.GetValueOrDefault(key) is { Length: > 0 } v ? v : null;
        static bool Active(Dictionary<string, string> r, out string? why)
        {
            why = null;
            var a = r.GetValueOrDefault("Active") ?? "";
            if (a.Length == 0 || a.Equals("Yes", StringComparison.OrdinalIgnoreCase)) return true;
            why = $"a target with Active {a} (J03 and J04 showed active targets only)";
            return false;
        }
    }

    static double? LengthInMm(string unit) => unit.ToUpperInvariant() switch
    {
        "MM" => 1, "CM" => 10, "M" => 1000, "IN" or "INCH" => 25.4, "FT" or "FEET" => 304.8, _ => null,
    };

    static string TargetRowsKey(StructuralModel m) => string.Join("\n", TargetTables.SelectMany(t => (m.DefinitionTables?.GetValueOrDefault(t) ?? []).Select(r => t + ":" + string.Join("\u0001", r.Where(kv => kv.Value.Length > 0).OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value)))));

    /// <summary>The targets changed and their rows parse: the save writes them.</summary>
    static bool RowTargets(StructuralModel before, StructuralModel target) =>
        TargetRowsKey(before) != TargetRowsKey(target) && TargetsFromRows(target, out _) is not null;

    /// <summary>The rows of a target table the save does not write, with why, for TableRowRefusals.</summary>
    static string? TargetRefusal(string table, StructuralModel before, StructuralModel target)
    {
        if (!TargetTables.Contains(table, StringComparer.OrdinalIgnoreCase)) return null;
        if (RowTargets(before, target)) return "";
        TargetsFromRows(target, out var why);
        return $"a change to the {table} rows is not written into the .EDB by the Engine yet: {why}";
    }

    static void TargetPlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do)
    {
        if (!RowTargets(was, now)) return;
        var (disp, period) = TargetsFromRows(now, out _)!.Value;
        if (disp.Count + period.Count == 0 && TargetTables.All(t => (was.DefinitionTables?.GetValueOrDefault(t) ?? []).Count == 0)) return;
        Do($"set {disp.Count} lateral displacement and {period.Count} time period target(s)", e => e.SetDesignTargets(disp, period));
    }

    /// <summary>The written targets against the records the rows make: the same, field for field.</summary>
    static IEnumerable<string> TargetRowDifferences(StructuralModel before, StructuralModel target, byte[] written)
    {
        if (!RowTargets(before, target)) yield break;
        var (disp, period) = TargetsFromRows(target, out _)!.Value;
        var file = ProgramModel.Open(ProgramFile.Read(written));
        var edits = new EdbEdits(file);
        var (wantD, wantP) = edits.TargetRecords(disp, period);
        var (gotD, gotP) = EdbEdits.TargetLists(file);
        if (!Same(gotD, wantD)) yield return "the lateral displacement targets are not in the file as the rows make them";
        if (!Same(gotP, wantP)) yield return "the time period targets are not in the file as the rows make them";

        static bool Same(List<Value> a, List<Value> b) => a.Count == b.Count && a.Zip(b).All(p => SameValue(p.First, p.Second));
        static bool SameValue(Value a, Value b)
        {
            if (a.Kind != b.Kind || a.Name != b.Name || a.Class != b.Class || a.Format != b.Format) return false;
            if (a.Items is null || b.Items is null) return a.Items is null && b.Items is null && a.Number == b.Number && a.Bytes.AsSpan().SequenceEqual(b.Bytes);
            return a.Items.Count == b.Items.Count && a.Items.Zip(b.Items).All(p => SameValue(p.First, p.Second));
        }
    }
}

public sealed partial class EdbEdits
{
    /// <summary>The steel preferences' two target lists (J03, J04): displacement, then time period.</summary>
    public static (List<Value> Displacements, List<Value> Periods) TargetLists(ProgramModel m)
    {
        var p = m.Section(DesignSection).All("SteelPreferences").FirstOrDefault();
        return (p?.Field("DisplacementTargets")?.Items ?? [], p?.Field("TimePeriodTargets")?.Items ?? []);
    }

    /// <summary>Refuses an edit that moves joints or load cases in their lists while targets name them by place.</summary>
    void RefuseWithTargets(string what)
    {
        var (d, p) = TargetLists(Model);
        if (d.Count + p.Count > 0) throw Refused($"{what} in a model with design optimization targets, which name joints and load cases by their place (not captured yet)");
    }

    /// <summary>The records ETABS 23.2 saved for these targets (J03, J04).</summary>
    public (List<Value> Displacements, List<Value> Periods) TargetRecords(IReadOnlyList<EdbSave.DisplacementTarget> disp, IReadOnlyList<EdbSave.PeriodTarget> period)
    {
        var cases = List(LoadsSection, LoadCaseList, "load cases");
        int CaseAt(string name, string what)
        {
            var i = cases.FindIndex(c => c.Items?[0].Text == name);
            return i >= 0 ? i + 1 : throw new InvalidDataException($"The model has no load case {name} for a {what} target.");
        }
        var joints = List(ObjectsSection, JointList, "joints");
        var names = disp.Any(t => t.UniqueName is null) ? EdbModel.E2kWithNames(ProgramFile.Read(Model.Write())).Names.Joints : null;
        var d = new List<Value>();
        foreach (var t in disp)
        {
            var unique = t.UniqueName ?? names!.GetValueOrDefault((t.Label!, t.Story!)) ?? throw new InvalidDataException($"The model has no joint {t.Label} at {t.Story} for a displacement target.");
            var at = joints.FindIndex(j => j.Items![JName].Text == unique);
            if (at < 0) throw new InvalidDataException($"The model has no joint {unique} for a displacement target.");
            var r = Blank("DisplacementOptimization", 2);
            var f = r.Items!;
            SetText(f[0], "~NothingString~");
            (f[1].Number, f[2].Number, f[3].Number, f[5].Number) = (0, CaseAt(t.Case, "displacement"), at + 1, 1);
            SetDouble(f[4], t.Millimetres);
            d.Add(r);
        }
        var p = new List<Value>();
        foreach (var t in period)
        {
            var at = CaseAt(t.Case, "time period");
            if (cases[at - 1].Field("Type")!.Number is not (EigenType or RitzType)) throw Refused($"a time period target on case {t.Case}, which is not modal");
            var r = Blank("TimeOptimization", 2);
            var f = r.Items!;
            SetText(f[0], "~NothingString~");
            (f[1].Number, f[2].Number, f[4].Number) = (at, t.Mode, 1);
            SetDouble(f[3], t.Seconds);
            p.Add(r);
        }
        return (d, p);
    }

    /// <summary>Sets the lateral displacement and time period target lists to the given targets (J03, J04 of batch J).</summary>
    public void SetDesignTargets(IReadOnlyList<EdbSave.DisplacementTarget> disp, IReadOnlyList<EdbSave.PeriodTarget> period)
    {
        var prefs = Model.Section(DesignSection).All("SteelPreferences").ToList();
        if (prefs.Count != 1 || prefs[0].Format != 15) throw NoTemplate("one steel preferences record of format 15 (J03, J04)");
        var (dl, pl) = (prefs[0].Field("DisplacementTargets") ?? throw NoTemplate("the displacement target list"), prefs[0].Field("TimePeriodTargets") ?? throw NoTemplate("the time period target list"));
        // The rows are the whole of each table, as ETABS takes a table: each list becomes the records the rows make, so a
        // model with targets already takes the new list in place of its own (every-button test 2026-12-06: the second
        // Set Lateral Displacement / Time Period Targets refused on the run copy). Each record is J03's or J04's.
        var (d, p) = TargetRecords(disp, period);
        if (d.Count > 0 || dl.Items is { Count: > 0 }) dl.Items = d;
        if (p.Count > 0 || pl.Items is { Count: > 0 }) pl.Items = p;
        Changed();
    }

}
