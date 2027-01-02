using CsiProMax.E2k;
using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Define > Performance Checks in the .EDB and the .e2k, as ETABS 23.2 saved PERF1 (2026-12-23, checks PC1 and PC2 made by its own
/// table Performance Check Definitions). Section 9 keeps them in a list just before the developed elevations: name, GUID, the group's
/// place, the demand sets (each its load cases by place, their steps, and 1 Maximum, 2 Mean, 3 SRSS), then 1 Mean Plus or 2 Maximum,
/// the multiplier and what is included. Of the included items the first is the frame hinges and the fifth the links; the fourth and the
/// sixth (pier and spandrel forces, panel zones) follow from the order of the form and of the table, which differ on the second and
/// third (strain gauges and wall hinges), so one of those two alone is refused by name until a save shows it.
/// </summary>
public static class EdbPerformanceChecks
{
    public const string Heading = "PERFORMANCE CHECKS NEW", Key = "PERFORMANCECHECKNEW", SetKey = "PERFORMANCECHECKNEWDEMANDSET", LoadKey = "PERFORMANCECHECKNEWDEMANDSETLOAD";

    /// <summary>ETABS writes only the frame hinges' word into its .e2k (PERF1.e2k lost PC2's Links "No"); the others are the Engine's
    /// own, in the order of the record, and are left out of a text file. ETABS 24.0.0 writes the strain gauges', the wall hinges' and the piers and
    /// spandrels' words too (its own texts in Yousef's Cobalt, 2026-12-31), so a text for 24 keeps those.</summary>
    public static readonly string[] Includes = ["INCLUDEFRAMEHINGES", "INCLUDESTRAINGAUGES", "INCLUDEWALLHINGES", "INCLUDEPIERSPANDRELFORCES", "INCLUDELINKS", "INCLUDEPANELZONES"];

    /// <summary>The words of a demand set's combination, from 1 in the file. The fourth is the form's fourth; no save shows it.</summary>
    public static readonly string[] SetMethods = ["Maximum", "Mean", "SRSS", "Absolute Add"];

    public sealed record DemandSet(string Name, string Method, List<(string Case, int? Step)> Loads);
    public sealed record Check(string Name, string Group, double? Multiplier, bool[] Include, List<DemandSet> Sets);

    /// <summary>The checks of a model's kept lines, in their order.</summary>
    public static List<Check> Of(StructuralModel m)
    {
        var checks = new List<Check>();
        foreach (var t in m.Passthrough.Where(x => x.Heading == Heading).SelectMany(x => x.Lines).Select(E2kText.Tokenize).Where(t => t.Count > 2))
        {
            var name = E2kText.Unquote(t[1]);
            if (t[0] == Key)
            {
                double? k = E2kText.Value(t, "DEMANDCOMBOMETHOD") == "Mean" ? E2kText.TryNumber(E2kText.Value(t, "STDDEV") ?? "0", out var v) ? v : 0 : null;
                checks.Add(new(name, E2kText.Value(t, "GROUP") ?? "All", k, Includes.Select(w => E2kText.Value(t, w) != "No").ToArray(), []));
            }
            else if (checks.Find(c => c.Name == name) is { } check)
            {
                var set = E2kText.Unquote(t[2]);
                if (t[0] == SetKey) check.Sets.Add(new(set, t.Count > 3 ? E2kText.Unquote(t[3]) : "Maximum", []));
                else if (t[0] == LoadKey && t.Count > 3) check.Sets.Find(s => s.Name == set)?.Loads.Add((E2kText.Unquote(t[3]), t.Count > 4 && int.TryParse(t[4], out var step) ? step : null));
            }
        }
        return checks;
    }

    /// <summary>A load case renamed: the checks' lines that take it follow.</summary>
    public static void RenameCase(StructuralModel m, string was, string name)
    {
        foreach (var section in m.Passthrough.Where(x => x.Heading == Heading))
            section.Lines = section.Lines.Select(line =>
            {
                var t = E2kText.Tokenize(line);
                if (t.Count < 4 || t[0] != LoadKey || E2kText.Unquote(t[3]) != was) return line;
                t[3] = E2kText.Quote(name);
                return "  " + string.Join("  ", t);
            }).ToList();
    }

    /// <summary>A kept line as ETABS of this version writes it into a .e2k.</summary>
    public static string ForEtabs(string line, string? version = null)
    {
        var t = E2kText.Tokenize(line);
        if (t.Count == 0 || t[0] != Key) return line;
        foreach (var w in Includes.Skip(int.TryParse((version ?? "").Split('.')[0], out var major) && major >= 24 ? 4 : 1))
            if (t.IndexOf(w) is > 0 and var at) t.RemoveRange(at, Math.Min(2, t.Count - at));
        return "  " + string.Join("  ", t);
    }

    /// <summary>Everything a check says, to compare two.</summary>
    public static string Text(Check c) => string.Join("|", [c.Name, c.Group, c.Multiplier?.ToString("R", System.Globalization.CultureInfo.InvariantCulture) ?? "", string.Concat(c.Include.Select(i => i ? 1 : 0)),
        .. c.Sets.Select(s => $"{s.Name};{s.Method};{string.Join(";", s.Loads)}")]);
}

public sealed partial class EdbEdits
{
    const int WindowsSection = 9;

    List<Value> PerformanceChecks() => Model.SectionCount < WindowsSection ? [] : Model.Section(WindowsSection).Field("PerformanceChecks")?.Items ?? [];

    IEnumerable<(string Check, Value Case)> PerformanceCheckCases() =>
        PerformanceChecks().SelectMany(c => c.Field("Sets")!.Items!.SelectMany(s => s.Field("Cases")!.Items!.Select(v => (c.Field("Name")!.Text, v))));

    /// <summary>Puts a performance check in the file, in place of the one named <paramref name="was"/> when there is one.</summary>
    public void SetPerformanceCheck(EdbPerformanceChecks.Check check, string? was = null)
    {
        var list = Model.Section(WindowsSection).Field("PerformanceChecks") ?? throw NoTemplate("the performance check list");
        var items = list.Items ?? [];
        var at = was is null ? -1 : items.FindIndex(c => c.Field("Name")?.Text == was);
        if (was is not null && at < 0) throw new InvalidDataException($"The model has no performance check {was}.");
        if (items.Where((_, i) => i != at).Any(c => c.Field("Name")?.Text == check.Name)) throw Refused($"a second performance check named {check.Name}");
        // The form takes a check with its demand sets still to be added: the count 0 and the list empty.
        if (check.Sets.Count == 0) NotProvenInEtabs($"performance check {check.Name} with no demand set");
        if (check.Include[1] != check.Include[2]) throw Refused($"performance check {check.Name} with only one of Strain Gauges and Wall Hinges included (no save shows which is which in the file)");
        var group = List(GroupsSection, 0, "groups").FindIndex(g => g.Field("Name")?.Text == check.Group) + 1;
        if (group == 0) throw new InvalidDataException($"The model has no group {check.Group}.");
        var x = Blank("PerformanceCheckNew", 5);
        SetText(x.Field("Name")!, check.Name);
        SetText(x.Field("Guid")!, at >= 0 ? items[at].Field("Guid")!.Text : Guid.NewGuid().ToString("D"));
        x.Field("Group")!.Number = group;
        x.Field("SetCount")!.Number = check.Sets.Count;
        x.Field("Method")!.Number = check.Multiplier is null ? 2 : 1;
        SetDoubles(x.Items!, (x.Items!.IndexOf(x.Field("Multiplier")!), check.Multiplier ?? 0));
        var first = x.Items!.IndexOf(x.Field("FrameHinges")!);
        for (var k = 0; k < 6; k++) x.Items[first + k].Number = check.Include[k] ? 1 : 0;
        x.Items[0].Number = x.Items[first + 6].Number = 1;
        x.Field("Sets")!.Items = check.Sets.Select(s =>
        {
            if (s.Loads.Count == 0) throw Refused($"demand set {s.Name} of performance check {check.Name} with no load case");
            var method = Array.IndexOf(EdbPerformanceChecks.SetMethods, s.Method) + 1;
            if (method == 0) throw Refused($"demand set {s.Name}'s combination {s.Method}");
            var r = Blank("PerformanceCheckDemandSet", 1);
            SetText(r.Field("Name")!, s.Name);
            r.Field("CaseCount")!.Number = s.Loads.Count;
            r.Field("Cases")!.Items = s.Loads.Select(l => new Value { Kind = Kind.Int32, Number = PlaceIn(3, l.Case, "load case") }).ToList();
            r.Field("Steps")!.Items = s.Loads.Select(l => new Value { Kind = Kind.Int32, Number = l.Step
                ?? throw Refused($"load case {l.Case} of demand set {s.Name} without a step (a time history case; no save shows its record)") }).ToList();
            r.Field("Method")!.Number = method;
            return r;
        }).ToList();
        if (at >= 0) items[at] = x; else items.Add(x);
        list.Items = items;
        Changed();
    }

    /// <summary>Lets a check go of its load cases and its group, so that they can be deleted in the same save: SetPerformanceCheck
    /// writes the check again, with what it takes now, in the same save.</summary>
    public void ReleasePerformanceCheck(string name)
    {
        var check = PerformanceChecks().Find(c => c.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no performance check {name}.");
        check.Field("Group")!.Number = 1;
        foreach (var (_, place) in PerformanceCheckCases().Where(x => x.Check == name).ToList()) place.Number = 0;
        Changed();
    }

    public void DeletePerformanceCheck(string name)
    {
        var list = Model.Section(WindowsSection).Field("PerformanceChecks");
        if ((list?.Items?.RemoveAll(c => c.Field("Name")?.Text == name) ?? 0) == 0) throw new InvalidDataException($"The model has no performance check {name}.");
        if (list!.Items!.Count == 0) list.Items = null;
        Changed();
    }
}

public static partial class EdbSave
{
    /// <summary>The checks' steps. A check deleted, or one that no longer takes a load case or group this save deletes, goes before
    /// those deletes (<paramref name="First"/>); what is added or changed comes with the other steps, after the new cases.</summary>
    static void PerformanceCheckPlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> First, Action<string, Action<EdbEdits>> Do)
    {
        var (a, b) = (EdbPerformanceChecks.Of(was), EdbPerformanceChecks.Of(now));
        foreach (var c in a.Where(c => b.All(x => x.Name != c.Name))) First($"delete performance check {c.Name}", e => e.DeletePerformanceCheck(c.Name));
        foreach (var c in b)
        {
            var old = a.Find(x => x.Name == c.Name);
            if (old is null) Do($"add performance check {c.Name}", e => e.SetPerformanceCheck(c));
            else if (EdbPerformanceChecks.Text(old) != EdbPerformanceChecks.Text(c))
            {
                var let = old.Sets.SelectMany(s => s.Loads).Select(l => l.Case).Except(c.Sets.SelectMany(s => s.Loads).Select(l => l.Case)).Distinct().Concat(old.Group != c.Group ? [old.Group] : []).ToList();
                if (let.Count > 0) First($"performance check {c.Name}: {string.Join(", ", let)} taken out", e => e.ReleasePerformanceCheck(c.Name));
                Do($"change performance check {c.Name}", e => e.SetPerformanceCheck(c, c.Name));
            }
        }
    }
}
