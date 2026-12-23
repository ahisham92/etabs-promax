using System.Globalization;
using CsiProMax.E2k;

namespace CsiProMax.Model;

/// <summary>
/// SAFE's Nonlinear Staged Construction load case (Define > Load Cases; Ahmed 2026-12-23): the rows its Load Case Data form
/// gives, one an operation, as the case's own lines in the model, in the words the program's .e2k says them (ETABS 23.2,
/// pc-captures/etabs-tables-a, tables-a-SC-A to SC-C). So the case is one of the model's like any other: it is listed, put in
/// a combination, started from, and written into the .FDB. What those records do not show is refused by name.
/// </summary>
public static class StagedCases
{
    public const string Table = "Load Case Definitions - Nonlinear Staged Construction", Type = "Nonlinear Static Staged Construction";

    /// <summary>The operations a stage takes, with their numbers in the file: 1 and 4 as ETABS 23.2 saved them, 2 and 3 as
    /// SAP2000 26.3 did (SdbEdits.Stages.cs), whose 1 and 4 are the same two.</summary>
    public static readonly IReadOnlyDictionary<string, int> Operations = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    { ["Add Structure"] = 1, ["Remove Structure"] = 2, ["Load Objects If Added"] = 3, ["Load Objects"] = 4 };

    static readonly (string Form, string Text)[] Saved = [("End of Final Stage", "FinalStageEnd"), ("End of Each Stage", "EachStageEnd"), ("Start and End of Each Stage", "StartAndEndEachStage")];

    /// <summary>The form's other values, which are the program's own for a new case: another one has no known place in the file.</summary>
    static readonly Dictionary<string, (string Label, string[] Own)> Fixed = new(StringComparer.Ordinal)
    {
        ["MassSource"] = ("Mass Source", ["Previous"]), ["GeoNonlin"] = ("Geometric Nonlinearity Option", ["None"]), ["MatTimeDep"] = ("Material Properties Are Time Dependent", ["No"]),
        ["SolScheme"] = ("Solution Scheme", ["Iterative Only", "Iterative Event-to-Event", "Iterative Events"]), ["MinInstant"] = ("Minimum Number of Steps for Application of Instantaneous Load", ["1"]),
        ["MinTimeDep"] = ("Minimum Number of Steps for Analysis of Time Dependent Items", ["1"]), ["MaxCSIters"] = ("Maximum Constant-Stiffness Iterations per Step", ["10"]),
        ["MaxNRIters"] = ("Maximum Newton-Raphson Iterations per Step", ["40"]), ["IterTol"] = ("Iteration Convergence Tolerance", ["0.0001"]), ["EventTol"] = ("Event Lumping Tolerance", ["0.01"]),
        ["LineSearch"] = ("Use Line Search", ["No"]), ["StopAnalysis"] = ("Stop Analysis", ["Yes"]), ["MinEvStepSz"] = ("Minimum Event Step Size", ["0.000001"]), ["MaxNullEvStp"] = ("Maximum Null Events per Step", ["5"]),
        ["UseCorrStep"] = ("Use Correction Step", ["Last Step"]), ["DesignType"] = ("Design Load Type", ["Program Determined"]), ["MaxSearches"] = ("Maximum Line Searches per Iteration", ["20"]),
        ["SearchTol"] = ("Line Search Acceptance Tolerance", ["0.1"]), ["SearchFact"] = ("Line Search Step Factor", ["1.618"]),
    };

    static readonly HashSet<string> Read = ["Name", "InitialCond", "NonlinCase", "Stage", "StageName", "Duration", "Output", "Comments", "Operation", "ObjectType", "ObjectName", "AgeAtAdd", "ItemType", "ItemName", "LoadSF",
        "ResultsType", "MaxTotal", "MaxNull", "MaxEvents", "Notes"];

    static string N(double v) => v.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>The case the form's rows say, put in the model under its name (its place kept when the model has it, as <paramref name="was"/>
    /// when it is given another name), or refused by name. No rows: the case goes.</summary>
    public static void Set(StructuralModel m, string name, IReadOnlyList<Dictionary<string, string>> rows, string? was = null)
    {
        if (rows.Count == 0)
        {
            if (m.LoadCases.Find(c => c.Name == name) is not { } gone || AnalysisDefs.CaseType(gone) != Type) return;
            if (m.Combos.Find(c => c.Lines.Any(l => l.Count >= 2 && l[0] == "LOADCASE" && E2kText.Unquote(l[1]) == name)) is { } combo) throw new ArgumentException($"The case '{name}' is in the combination {combo.Name}; take it out first.");
            if (m.LoadCases.Find(c => AnalysisDefs.ReadCase(c).InitialCase == name) is { } next) throw new ArgumentException($"The case {next.Name} starts from '{name}'; change it first.");
            m.LoadCases.Remove(gone);
            return;
        }
        var lines = Lines(m, name, rows);
        if (was is { Length: > 0 } && was != name && m.LoadCases.Find(c => c.Name == was) is { } renamed)
        {
            if (m.LoadCases.Any(c => c.Name == name)) throw new ArgumentException($"There is a load case '{name}' already.");
            renamed.Name = name;
            foreach (var l in m.Combos.SelectMany(c => c.Lines)) if (l.Count >= 2 && l[0] == "LOADCASE" && E2kText.Unquote(l[1]) == was) l[1] = E2kText.Quote(name);
            foreach (var l in m.LoadCases.SelectMany(c => c.Lines)) for (var i = 0; i + 1 < l.Count; i++) if (l[i] == "INITCOND" && E2kText.Unquote(l[i + 1]) == was) l[i + 1] = E2kText.Quote(name);
        }
        if (m.LoadCases.Find(c => c.Name == name) is { } had) had.Lines = lines;
        else m.LoadCases.Add(new LoadCase { Name = name, Lines = lines });
    }

    static List<List<string>> Lines(StructuralModel m, string name, IReadOnlyList<Dictionary<string, string>> rows)
    {
        string? V(Dictionary<string, string> r, string key) => r.GetValueOrDefault(key) is { } v && v.Trim() is { Length: > 0 } t && t != "None" ? t : null;
        string? First(string key) => rows.Select(r => V(r, key)).FirstOrDefault(v => v is not null);
        double Number(Dictionary<string, string> r, string key, string label, double fallback) =>
            V(r, key) is not { } v ? fallback : E2kText.TryNumber(v, out var x) ? x : throw new ArgumentException($"{label} {v} is not a number.");
        foreach (var (key, value) in rows.SelectMany(r => r))
        {
            if (Read.Contains(key) || value.Trim().Length == 0) continue;
            var (label, own) = Fixed.GetValueOrDefault(key, (key, []));
            if (value == "None" && own.Length == 0 || own.Any(o => o.Equals(value, StringComparison.OrdinalIgnoreCase) || E2kText.TryNumber(o, out var a) && E2kText.TryNumber(value, out var b) && a == b)) continue;
            throw new ArgumentException($"{label} {value} of a staged construction case has no known place in the program's file. Put it back, or set it in {StructuralModel.TargetName(m.Target)}.");
        }

        var start = First("InitialCond") is { } init && !init.StartsWith("Continue", StringComparison.OrdinalIgnoreCase) && !init.StartsWith("Nonlinear", StringComparison.OrdinalIgnoreCase) ? null : First("NonlinCase");
        if (start is null && First("InitialCond")?.StartsWith("Continue", StringComparison.OrdinalIgnoreCase) == true) throw new ArgumentException("Pick the nonlinear case to continue from.");
        if (start is not null)
        {
            if (m.LoadCases.Find(c => c.Name == start) is not { } from || start == name || !AnalysisDefs.CaseType(from).StartsWith("Nonlinear Static", StringComparison.Ordinal)) throw new ArgumentException($"The initial conditions come from a nonlinear case: '{start}' is not one.");
            for (var c = from; AnalysisDefs.ReadCase(c).InitialCase is { } before && m.LoadCases.Find(x => x.Name == before) is { } next; c = next)
                if (before == name) throw new ArgumentException($"{start} starts from {name} itself.");
        }
        var lines = new List<List<string>> { new() { "TYPE", E2kText.Quote(Type), "INITCOND", E2kText.Quote(start ?? "NONE"), "MASSSOURCE", E2kText.Quote("Previous") } };

        var stages = rows.Where(r => V(r, "Stage") is not null).GroupBy(r => V(r, "Stage")!).ToList();
        if (stages.Count == 0) throw new ArgumentException($"The staged construction case {name} needs a stage at least.");
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var stage in stages)
        {
            var head = stage.First();
            var called = stage.Select(r => V(r, "StageName")).FirstOrDefault(v => v is not null) ?? "Stage" + stage.Key;
            if (!names.Add(called)) throw new ArgumentException($"Two stages of {name} are named {called}.");
            var duration = Number(head, "Duration", "Duration", 0);
            if (duration < 0) throw new ArgumentException($"{called}: the duration is 0 days or more.");
            var words = new List<string> { "STAGE", E2kText.Quote(called) };
            if (duration != 0) words.AddRange(["DURATION", N(duration)]);
            words.AddRange(["PROVIDEOUTPUT", E2kText.Quote(V(head, "Output") is { } o && o.Equals("No", StringComparison.OrdinalIgnoreCase) ? "No" : "Yes")]);
            if (V(head, "Comments") is { } comment) words.AddRange(["USERCOMMENT", E2kText.Quote(comment)]);
            lines.Add(words);
            var operations = stage.Where(r => V(r, "Operation") is not null).ToList();
            if (operations.Count == 0) throw new ArgumentException($"{called} of {name} has no operation: give it one (Stage Operations).");
            foreach (var r in operations)
            {
                var operation = Operations.Keys.FirstOrDefault(k => k.Equals(V(r, "Operation"), StringComparison.OrdinalIgnoreCase))
                    ?? throw new ArgumentException($"{called}: there is no operation '{V(r, "Operation")}'. Operations: {string.Join(", ", Operations.Keys)}.");
                var (kind, target) = (V(r, "ObjectType") ?? "Group", r.GetValueOrDefault("ObjectName")?.Trim() is { Length: > 0 } on ? on : "All");
                if (kind.Equals("Group", StringComparison.OrdinalIgnoreCase)) { kind = "Group"; if (!target.Equals("All", StringComparison.OrdinalIgnoreCase) && GroupDefs.Groups(m).All(g => g.Name != target)) throw new ArgumentException($"There is no group '{target}'."); }
                else if (kind.Equals("Story", StringComparison.OrdinalIgnoreCase)) { kind = "Story"; if (m.Stories.All(s => s.Name != target)) throw new ArgumentException($"There is no story '{target}'."); }
                else throw new ArgumentException($"{called}: objects are taken by Group or Story, not by {kind}.");
                var line = new List<string> { "STAGE", E2kText.Quote(called), "OPERATION", E2kText.Quote(operation), "OBJECTTYPE", E2kText.Quote(kind), "OBJECTNAME", E2kText.Quote(target) };
                if (operation == "Add Structure") line.AddRange(["AGE", N(Number(r, "AgeAtAdd", "Age at Add", 0))]);
                else if (operation.StartsWith("Load", StringComparison.Ordinal))
                {
                    if (V(r, "ItemType") is { } what && !what.Equals("Load Pattern", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException($"{called}: a stage loads load patterns, not {what}.");
                    if (V(r, "ItemName") is not { } pattern || m.LoadPatterns.All(p => p.Name != pattern)) throw new ArgumentException($"{called}: there is no load pattern '{V(r, "ItemName")}' to load.");
                    line.AddRange(["LOADTYPE", E2kText.Quote("Load Pattern"), "LOADNAME", E2kText.Quote(pattern), "SF", N(Number(r, "LoadSF", "Scale Factor", 1))]);
                }
                lines.Add(line);
            }
        }
        var saved = First("ResultsType") ?? Saved[0].Form;
        lines.Add(["RESULTSSAVEDSTAGED", E2kText.Quote(Saved.FirstOrDefault(s => s.Form.Equals(saved, StringComparison.OrdinalIgnoreCase)).Text
            ?? throw new ArgumentException($"Results Saved \"{saved}\" of a staged construction case has no known place in the program's file."))]);
        int Whole(string key, string label, int own) { var v = rows.Where(r => V(r, key) is not null).Select(r => Number(r, key, label, own)).DefaultIfEmpty(own).First(); return v >= 1 && v == Math.Floor(v) && v < 1e9 ? (int)v : throw new ArgumentException($"{label} is a whole number, 1 at least."); }
        lines.Add(["SOLUTIONSCHEME", E2kText.Quote("Iterative Events"), "MAXTOTALSTEPS", N(Whole("MaxTotal", "Maximum Total Steps", 200)), "MAXNULLSTEPS", N(Whole("MaxNull", "Maximum Null Steps", 50)), "MAXEVENTSPERSTEP", N(Whole("MaxEvents", "Maximum Events per Step", 24))]);
        return lines;
    }

    /// <summary>The form's rows of every staged construction case of the model, from the cases' own lines.</summary>
    public static List<Dictionary<string, string>> Rows(StructuralModel m)
    {
        var rows = new List<Dictionary<string, string>>();
        foreach (var c in m.LoadCases.Where(c => AnalysisDefs.CaseType(c) == Type))
        {
            string? Of(string key) => c.Lines.Select(l => E2kText.Value(l, key)).FirstOrDefault(v => v is not null) is { } v ? E2kText.Unquote(v) : null;
            var start = AnalysisDefs.ReadCase(c).InitialCase;
            var all = new Dictionary<string, string>
            {
                ["Name"] = c.Name, ["MassSource"] = Of("MASSSOURCE") ?? "Previous", ["InitialCond"] = start is null ? "Zero" : "Continue from State", ["NonlinCase"] = start ?? "", ["GeoNonlin"] = "None",
                ["ResultsType"] = Saved.FirstOrDefault(s => s.Text == Of("RESULTSSAVEDSTAGED")).Form ?? Saved[0].Form,
            };
            foreach (var (key, word) in new[] { ("MaxTotal", "MAXTOTALSTEPS"), ("MaxNull", "MAXNULLSTEPS"), ("MaxEvents", "MAXEVENTSPERSTEP") }) if (Of(word) is { } v) all[key] = v;
            var at = 0;
            foreach (var stage in c.Lines.Where(l => l.Count >= 2 && l[0] == "STAGE").GroupBy(l => E2kText.Unquote(l[1])))
            {
                at++;
                string? Head(string key) => stage.Select(l => E2kText.Value(l, key)).FirstOrDefault(v => v is not null) is { } v ? E2kText.Unquote(v) : null;
                var head = new Dictionary<string, string>(all)
                { ["Stage"] = at.ToString(CultureInfo.InvariantCulture), ["StageName"] = stage.Key, ["Duration"] = Head("DURATION") ?? "0", ["Output"] = Head("PROVIDEOUTPUT") ?? "Yes", ["Comments"] = Head("USERCOMMENT") ?? "" };
                var operations = stage.Where(l => E2kText.Value(l, "OPERATION") is not null).ToList();
                foreach (var l in operations)
                {
                    var r = new Dictionary<string, string>(head);
                    foreach (var (key, word) in new[] { ("Operation", "OPERATION"), ("ObjectType", "OBJECTTYPE"), ("ObjectName", "OBJECTNAME"), ("AgeAtAdd", "AGE"), ("ItemType", "LOADTYPE"), ("ItemName", "LOADNAME"), ("LoadSF", "SF") })
                        if (E2kText.Value(l, word) is { } v) r[key] = E2kText.Unquote(v);
                    rows.Add(r);
                }
                if (operations.Count == 0) rows.Add(head);
            }
            if (at == 0) rows.Add(all);
        }
        return rows;
    }
}
