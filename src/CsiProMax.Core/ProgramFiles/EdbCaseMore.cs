using CsiProMax.E2k;
using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The fields of SAFE's Load Case Data that were refused at OK until 2027-01-01 (Ahmed: build what is not built, so that it only needs a check):
/// results saved, the nonlinear parameters, the mass source of a nonlinear case, the frequency shifting of a modal case and the share of the mass its
/// loads reach for. SAFE's case is ETABS 23.2's own record, and its solution control follows SAP2000's (SdbEdits.CaseSettings.cs) field by field.
/// Each field here holds its form's default in every ETABS and SAFE file looked at (200, 50, 10, 40, 1E-4, 20, 0.1, 1.618, 10, 100), and no other
/// field holds the same one; results saved with 40 to 200 states were seen in an ETABS pushover. No SAFE save with one changed was seen, so all are not
/// proven. What has no such place (the design load type, a static correction, the most cycles of a Ritz load) stays beside the file (SafeKept).
/// </summary>
public static class EdbCaseMore
{
    /// <summary>A field of the form: the case types that have it, its place in the solution control, its default, and the words of a choice.
    /// Place 44 holds two whole numbers: the kind of results saved of a staged case, then the least steps of an instantaneous load.</summary>
    public sealed record CaseField(string Field, int[] Types, int At, double Own, params string[] Words);

    const int Static = 2, Staged = 3, Eigen = 6, Ritz = 7, SavedAt = 44, MassAt = 2, TargetAt = 20;
    public const string Mass = "Mass Source", Results = "Results Type", Instant = "Min Instantaneous", Often = "Two or More Times In Each Stage", Geometric = "Geometric Nonlinearity";
    /// <summary>A staged case's geometric nonlinearity, in the numbers of a nonlinear static case's (its own lines say that one's).</summary>
    internal static readonly (string Word, int Number)[] Geometrics = [("None", 0), ("P-Delta", 256), ("P-Delta plus Large Displacements", 512)];
    internal static Value? Nonlinearity(Value c) => c.Items![30] is { Class: "Nonlinearity" } n ? n.Field("Type") : null;

    public static readonly CaseField[] Fields =
    [
        new(Results, [Static], 25, 0, "Final State Only", "Multiple States"), new("Min States", [Static], 26, 10), new("Max States", [Static], 27, 100),
        new("Max Total Steps", [Static], 13, 200), new("Max Null Steps", [Static], 12, 50), new("Max CS Iterations", [Static, Staged], 18, 10), new("Max NR Iterations", [Static, Staged], 19, 40),
        new("Iteration Tolerance", [Static, Staged], 14, 0.0001), new("Line Search?", [Static, Staged], 49, 0, "No", "Yes"), new("Max Searches", [Static, Staged], 21, 20), new("Search Tolerance", [Static, Staged], 22, 0.1),
        new("Search Factor", [Static, Staged], 23, 1.618), new(Instant, [Staged], SavedAt, 1), new("Min Time Dependent", [Staged], 45, 1), new("Auto Shift?", [Eigen], 6, 1, "No", "Yes"),
    ];

    internal static int TypeOf(Value c) => (int)c.Field("Type")!.Number;
    internal static List<Value>? Control(Value c) => c.Items!.FirstOrDefault(v => v.Class == "SolutionControl") is { Items: { Count: > 49 } s } && s[SavedAt].Kind == Kind.Double ? s : null;
    internal static IEnumerable<CaseField> Of(int type) => Fields.Where(f => f.Types.Contains(type));
    static (int Low, int High) Two(Value v) { var b = BitConverter.DoubleToInt64Bits(v.Double); return ((int)b, (int)(b >> 32)); }
    internal static double Get(List<Value> s, CaseField f) => f.At == SavedAt ? Two(s[SavedAt]).High : s[f.At].Kind == Kind.Double ? s[f.At].Double : s[f.At].Number;
    internal static bool Often4(List<Value> s) => Two(s[SavedAt]).Low == 3;
    static string Said(CaseField f, double v) => f.Words.Length == 0 ? E2kText.Number(v) : f.Words[v == 0 ? 0 : 1];
    internal static double Read(CaseField f, string? said, string what) => said is not { Length: > 0 } ? f.Own
        : f.Words.Length > 0 ? Array.FindIndex(f.Words, w => w.Equals(said, StringComparison.OrdinalIgnoreCase)) is >= 0 and var at ? at : throw new InvalidDataException($"{f.Field} {said} of load case {what} is not one of {string.Join(", ", f.Words)}.")
        : E2kText.TryNumber(said, out var v) && v >= 0 ? v : throw new InvalidDataException($"{f.Field} {said} of load case {what} is not a number, 0 or more.");

    static List<Value> Sources(ProgramModel file)
    {
        var s1 = file.Section(1); var item = s1.Items![5];
        var all = item.Absent ? s1.Items[4].Field("MassSources")?.Items ?? [] : item.Kind is Kind.List or Kind.ListNoFlag ? item.Items ?? [] : item.Class is not null ? [item] : [];
        return [.. all.Where(m => m.Class is not null)];
    }
    internal static Value? Source(ProgramModel file, string name) => Sources(file).Find(s => s.Field("Name")?.Text == name);

    /// <summary>A modal case's load as the form names it: UX, UY, UZ or the pattern.</summary>
    static string? LoadName(Value l, List<string> patterns) => (l.Field("LoadType")!.Number, l.Field("LoadName")!.Number) switch { (2, >= 1 and <= 3 and var d) => "U" + "XYZ"[(int)d - 1], (1, var p) when p >= 1 && p <= patterns.Count => patterns[(int)p - 1], _ => null };
    static List<string> Patterns(ProgramModel file) => [.. (file.Section(6).Items![0].Items ?? []).Where(v => v.Class is not null).Select(p => p.Field("Name")!.Text)];
    internal static IEnumerable<(string Name, Value Load)> Loads(ProgramModel file, Value c) => Patterns(file) is var names ? c.All("LoadAssignment").Select(l => (LoadName(l, names)!, l)).Where(x => x.Item1 is not null) : [];

    /// <summary>What the file says of each case beyond the case itself, the forms' defaults left out.</summary>
    public static IEnumerable<EdbSafeValues.Row> Rows(ProgramModel file)
    {
        List<Value>? sources = null;
        foreach (var c in file.Section(6).All("LoadCase"))
        {
            if (c.Field("Name")?.Text is not { Length: > 0 } name || name[0] == '~' || Control(c) is not { } s) continue;
            var type = TypeOf(c);
            if (type is not (Static or Staged or Eigen or Ritz)) continue;
            var row = new Dictionary<string, string>(StringComparer.Ordinal);
            if (type is Static or Staged && (sources ??= Sources(file)).Find(m => m.Field("Guid")?.Text == c.Items![MassAt].Text)?.Field("Name")?.Text is { Length: > 0 } source) row[Mass] = source;
            if (type == Staged && Often4(s)) row[Results] = Often;
            if (type == Staged && Nonlinearity(c) is { } kind && kind.Number is 256 or 512) row[Geometric] = Geometrics[kind.Number == 256 ? 1 : 2].Word;
            foreach (var f in Of(type))
                // A staged case's least steps say nothing until results are saved more often: a case ETABS makes has 0 there.
                if (Get(s, f) is var v && !Near(v, f.Own) && !(type == Staged && v == 0)) row[f.Field] = Said(f, v);
            if (type is Eigen or Ritz && Loads(file, c).Where(l => !Near(l.Load.Items![TargetAt].Double, 99)).Select(l => $"{l.Name}={E2kText.Number(l.Load.Items![TargetAt].Double)}").ToList() is { Count: > 0 } targets) row[SafeKept.Targets] = string.Join("; ", targets);
            if (row.Count == 0) continue;
            row["Name"] = name;
            yield return new(SafeKept.Prefix + SafeKept.CaseMore, name, row);
        }
    }

    internal static bool Near(double a, double b) => Math.Abs(a - b) <= 1e-9 * Math.Max(Math.Abs(a), Math.Abs(b));

    /// <summary>The fields of a case's row that have a place in the file, by the case's type in the model.</summary>
    internal static Dictionary<string, string> Placed(StructuralModel m, string name, IReadOnlyDictionary<string, string> row)
    {
        var type = m.LoadCases.Find(c => c.Name == name) is { } lc ? AnalysisDefs.CaseType(lc) switch { "Nonlinear Static" => Static, StagedCases.Type => Staged, "Modal - Eigen" => Eigen, "Modal - Ritz" => Ritz, _ => 0 } : 0;
        var placed = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (k, v) in row)
            if (v.Length > 0 && k switch
                {
                    "Name" => false,
                    Mass => type is Static or Staged && v != "Previous",
                    Results when type == Staged => v == Often,
                    Geometric => type == Staged && v != "None",
                    SafeKept.Targets => type is Eigen or Ritz,
                    _ => Of(type).FirstOrDefault(f => f.Field == k) is { } f && !(E2kText.TryNumber(v, out var n) ? Near(n, f.Own) : f.Words.Length > 0 && f.Words[(int)f.Own].Equals(v, StringComparison.OrdinalIgnoreCase)),
                }) placed[k] = v;
        return placed;
    }

    /// <summary>A field of a row that says no more than the form's default.</summary>
    internal static bool Idle(string field, string value) => field != Results && Fields.FirstOrDefault(f => f.Field == field) is { } f && (E2kText.TryNumber(value, out var n) ? Near(n, f.Own) : f.Words.Length > 0 && f.Words[(int)f.Own].Equals(value, StringComparison.OrdinalIgnoreCase))
        || field == Geometric && value == "None" || field == Results && value is "Final State Only" or "" || field == "Design Type" && value == "Program Determined";

    /// <summary>The same values, whatever the way they are written; the mass source the model says nothing of is the file's own.</summary>
    internal static bool Same(IReadOnlyDictionary<string, string>? file, IReadOnlyDictionary<string, string>? model)
    {
        foreach (var k in (file?.Keys ?? []).Union(model?.Keys ?? []))
        {
            var (a, b) = (file?.GetValueOrDefault(k), model?.GetValueOrDefault(k));
            if (k == "Name" || k == Mass && b is null || EdbSafeValues.Equal(a, b)) continue;
            if (k == SafeKept.Targets && SafeKept.ByLoad(a) is var x && SafeKept.ByLoad(b) is var y && Said(x).SequenceEqual(Said(y))) continue;
            return false;
        }
        return true;
        static IEnumerable<string> Said(List<(string Load, string Value)> l) => l.Where(p => !(E2kText.TryNumber(p.Value, out var v) && Near(v, 99))).Select(p => p.Load + "=" + (E2kText.TryNumber(p.Value, out var v) ? E2kText.Number(v) : p.Value)).Order(StringComparer.Ordinal);
    }
}

public sealed partial class EdbEdits
{
    /// <summary>Load Case Data's further fields on a case (<see cref="EdbCaseMore"/>): each one <paramref name="now"/> says otherwise than <paramref name="was"/>; one it no
    /// longer says takes the form's default. The rest of the record stays as the program left it.</summary>
    public void SetCaseMore(string name, IReadOnlyDictionary<string, string> was, IReadOnlyDictionary<string, string> now)
    {
        var (record, c) = KeptCase(name);
        var s = EdbCaseMore.Control(record) ?? throw NoTemplate($"load case {name}'s solution control");
        var type = EdbCaseMore.TypeOf(record);
        if (now.GetValueOrDefault(EdbCaseMore.Mass) is { } mass && mass != was.GetValueOrDefault(EdbCaseMore.Mass))
            SetText(record.Field("MassSourceGuid")!, EdbCaseMore.Source(Model, mass)?.Field("Guid")?.Text ?? throw new InvalidDataException($"The model has no mass source {mass}, which load case {name} names."));
        void Half(int at, bool high, int v)
        {
            var b = BitConverter.DoubleToInt64Bits(s[at].Double);
            SetDouble(s[at], BitConverter.Int64BitsToDouble(high ? (b & 0xFFFFFFFFL) | (long)v << 32 : (b & ~0xFFFFFFFFL) | (uint)v));
        }
        if (type == StagedConstructionType && now.GetValueOrDefault(EdbCaseMore.Results) == EdbCaseMore.Often) Half(44, false, 3);
        else if (type == StagedConstructionType && EdbCaseMore.Often4(s)) Half(44, false, 0); // another kind the case's own lines say is written with them
        if (type == StagedConstructionType && was.GetValueOrDefault(EdbCaseMore.Geometric) != now.GetValueOrDefault(EdbCaseMore.Geometric))
        {
            var word = now.GetValueOrDefault(EdbCaseMore.Geometric) ?? "None";
            var at = Array.FindIndex(EdbCaseMore.Geometrics, g => g.Word == word);
            (EdbCaseMore.Nonlinearity(record) ?? throw NoTemplate($"load case {name}'s nonlinearity")).Number = at >= 0 ? EdbCaseMore.Geometrics[at].Number : throw new InvalidDataException($"{EdbCaseMore.Geometric} {word} of load case {name} is not one of the form's.");
        }
        foreach (var f in EdbCaseMore.Of(type))
        {
            if (EdbSafeValues.Equal(was.GetValueOrDefault(f.Field), now.GetValueOrDefault(f.Field))) continue;
            var v = EdbCaseMore.Read(f, now.GetValueOrDefault(f.Field), name);
            if (f.At == 44) Half(44, true, (int)v);
            else if (s[f.At].Kind == Kind.Double) SetDouble(s[f.At], v);
            else s[f.At].Number = (long)Math.Round(v);
        }
        if (was.GetValueOrDefault(SafeKept.Targets) != now.GetValueOrDefault(SafeKept.Targets))
        {
            var wanted = SafeKept.ByLoad(now.GetValueOrDefault(SafeKept.Targets)).ToDictionary(x => x.Load, x => x.Value, StringComparer.Ordinal);
            var loads = EdbCaseMore.Loads(Model, record).ToList();
            if (wanted.Keys.FirstOrDefault(k => !loads.Exists(l => l.Name == k)) is { } none) throw new InvalidDataException($"Load case {name} has no load {none} to give a target ratio.");
            foreach (var (load, l) in loads) SetDouble(l.Items![20], E2kText.TryNumber(wanted.GetValueOrDefault(load), out var v) ? v : 99);
        }
        NotProven($"load case {name}'s {string.Join(", ", now.Keys.Union(was.Keys).Where(k => k != "Name" && !EdbSafeValues.Equal(was.GetValueOrDefault(k), now.GetValueOrDefault(k))).Select(k => k.ToLowerInvariant()))}");
        CaseChanged(record);
    }
}
