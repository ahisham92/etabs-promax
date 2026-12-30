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
/// takes the rows' list in their place, every-button test 2026-12-06). A target switched off (Ignore Specified Targets) is
/// written with 0 at the same place, not proven. A model's own targets are read when it is opened: until 2026-12-30 the forms
/// opened empty on a model that had some, and OK took those off. The written records must equal the ones the rows make.
/// </summary>
public static partial class EdbSave
{
    static readonly string[] TargetTables = [DefineTables.DisplacementTargets, DefineTables.PeriodTargets];

    /// <summary>A displacement target as the save writes it: the static case, the joint (unique name, or label and story),
    /// the displacement in mm.</summary>
    public sealed record DisplacementTarget(string Case, string? UniqueName, string? Label, string? Story, double Millimetres, bool Active = true);

    /// <summary>A time period target as the save writes it.</summary>
    public sealed record PeriodTarget(string Case, int Mode, double Seconds, bool Active = true);

    /// <summary>The targets of the Engine's rows, or why they are not written.</summary>
    public static (List<DisplacementTarget> Displacements, List<PeriodTarget> Periods)? TargetsFromRows(StructuralModel m, out string? why)
    {
        why = null;
        var (disp, period) = (new List<DisplacementTarget>(), new List<PeriodTarget>());
        var mm = LengthInMm(m.Units.Length);
        foreach (var r in m.DefinitionTables?.GetValueOrDefault(DefineTables.DisplacementTargets) ?? [])
        {
            var c = r.GetValueOrDefault("StaticCase") ?? "";
            var (unique, label, story) = (Given(r, "UniqueName"), Given(r, "Label"), Given(r, "Story"));
            if (c.Length == 0) { why = "a displacement target without its load case"; return null; }
            if (unique is null && (label is null || story is null)) { why = $"a displacement target of {c} without its joint"; return null; }
            if (!E2kText.TryNumber(r.GetValueOrDefault("MaxDispl") ?? "", out var d) || !(d > 0)) { why = $"a displacement target of {c} without a displacement above 0"; return null; }
            if (mm is null) { why = $"a displacement target in length unit {m.Units.Length}"; return null; }
            disp.Add(new(c, unique, label, story, d * mm.Value, Active(r)));
        }
        foreach (var r in m.DefinitionTables?.GetValueOrDefault(DefineTables.PeriodTargets) ?? [])
        {
            var c = r.GetValueOrDefault("ModalCase") ?? "";
            if (c.Length == 0) { why = "a time period target without its modal case"; return null; }
            if (!int.TryParse(r.GetValueOrDefault("ModeNum"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var mode) || mode < 1) { why = $"a time period target of {c} without a mode number"; return null; }
            if (!E2kText.TryNumber(r.GetValueOrDefault("TargetPeriod") ?? "", out var t) || !(t > 0)) { why = $"a time period target of {c} without a period above 0"; return null; }
            period.Add(new(c, mode, t, Active(r)));
        }
        return (disp, period);

        static string? Given(Dictionary<string, string> r, string key) => r.GetValueOrDefault(key) is { Length: > 0 } v ? v : null;
        static bool Active(Dictionary<string, string> r) => !(r.GetValueOrDefault("Active") ?? "").Equals("No", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Puts the file's own targets into the model read from it, by the fields of ETABS's two tables.</summary>
    public static void TakeTargets(StructuralModel model, ProgramModel records)
    {
        if (LengthInMm(model.Units.Length) is not { } mm) return;
        var (rows, periods) = EdbEdits.TargetRows(records, mm);
        if (rows.Count > 0) (model.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))[DefineTables.DisplacementTargets] = rows;
        if (periods.Count > 0) (model.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))[DefineTables.PeriodTargets] = periods;
    }

    /// <summary>A target whose load case or joint was deleted goes with it.</summary>
    static void DropLostTargets(StructuralModel was, StructuralModel now)
    {
        var (cases, joints) = (was.LoadCases.Select(c => c.Name).Except(now.LoadCases.Select(c => c.Name)).ToHashSet(), was.PointAssigns.Select(p => (p.Point, p.Story)).Except(now.PointAssigns.Select(p => (p.Point, p.Story))).ToHashSet());
        var points = now.Points.Select(p => p.Name).ToHashSet();
        foreach (var (table, field) in new[] { (DefineTables.DisplacementTargets, "StaticCase"), (DefineTables.PeriodTargets, "ModalCase") })
            now.DefinitionTables?.GetValueOrDefault(table)?.RemoveAll(r => cases.Contains(r.GetValueOrDefault(field) ?? "")
                || r.GetValueOrDefault("Label") is { Length: > 0 } label && (joints.Contains((label, r.GetValueOrDefault("Story") ?? "")) || !points.Contains(label)));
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
        DropLostTargets(was, now);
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

    /// <summary>The targets of a file as rows of ETABS's two tables.</summary>
    internal static (List<Dictionary<string, string>> Displacements, List<Dictionary<string, string>> Periods) TargetRows(ProgramModel file, double millimetres)
    {
        var (d, p) = TargetLists(file);
        if (d.Count + p.Count == 0) return ([], []);
        var cases = file.Section(LoadsSection).Items?[LoadCaseList].Items ?? [];
        var joints = file.Section(ObjectsSection).Items?[JointList].Items ?? [];
        var at = d.Count == 0 ? [] : EdbModel.E2kWithNames(ProgramFile.Read(file.Write())).Names.Joints.GroupBy(n => n.Value).ToDictionary(g => g.Key, g => g.First().Key);
        string Case(Value v) => cases.ElementAtOrDefault((int)v.Number - 1)?.Items?[0].Text ?? "";
        static string YesNo(Value v) => v.Number != 0 ? "Yes" : "No";
        return ([.. from t in d
                    let f = t.Items!
                    let unique = joints.ElementAtOrDefault((int)f[3].Number - 1)?.Items?[JName].Text ?? ""
                    let place = at.GetValueOrDefault(unique)
                    select new Dictionary<string, string> { ["StaticCase"] = Case(f[2]), ["Story"] = place.Story ?? "", ["Label"] = place.Point ?? "", ["UniqueName"] = unique, ["MaxDispl"] = E2kText.Number(ModelUnits.Round(f[4].Double / millimetres)), ["Active"] = YesNo(f[5]) }],
                [.. p.Select(t => t.Items!).Select(f => new Dictionary<string, string> { ["ModalCase"] = Case(f[1]), ["ModeNum"] = f[2].Number.ToString(CultureInfo.InvariantCulture), ["TargetPeriod"] = E2kText.Number(f[3].Double), ["Active"] = YesNo(f[4]) })]);
    }

    /// <summary>The targets name load cases and joints by their place, as combinations do: a place that moves takes them along, and one
    /// that goes (<paramref name="place"/> gives 0) takes its targets with it. No save of ETABS's own shows one, so it is not proven.</summary>
    void TargetsFollow(bool joints, Func<long, long> place, string what)
    {
        var moved = false;
        var (d, p) = TargetLists(Model);
        foreach (var (list, field) in joints ? [(d, "Joint")] : new[] { (d, "LoadCase"), (p, "ModalCase") })
            foreach (var t in list.ToList())
            {
                var v = t.Field(field) ?? throw Refused($"{what} in a model with design targets of a layout not known");
                var to = place(v.Number);
                if (to == v.Number) continue;
                moved = true;
                if (to == 0) list.Remove(t); else v.Number = to;
            }
        if (moved) NotProvenInEtabs($"{what}: the design optimization targets follow it");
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
            (f[1].Number, f[2].Number, f[3].Number, f[5].Number) = (0, CaseAt(t.Case, "displacement"), at + 1, t.Active ? 1 : 0);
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
            (f[1].Number, f[2].Number, f[4].Number) = (at, t.Mode, t.Active ? 1 : 0);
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
        if (disp.Any(t => !t.Active) || period.Any(t => !t.Active)) NotProvenInEtabs("design optimization targets that are ignored");
        if (d.Count > 0 || dl.Items is { Count: > 0 }) dl.Items = d;
        if (p.Count > 0 || pl.Items is { Count: > 0 }) pl.Items = p;
        Changed();
    }

}
