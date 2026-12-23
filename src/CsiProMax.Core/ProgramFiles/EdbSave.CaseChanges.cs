using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Load cases the file already has (SAFE's .FDB, and ETABS's .EDB since 2026-12-23) that the Engine changed (define_load_case, define_hyperstatic_case, Load Case Data):
/// loads, start, geometric nonlinearity, modes, and a hyperstatic case's base, scale and support. The form writes a case's
/// lines anew without the words it does not know (results saved, monitored joint, solution scheme), so a case is compared by
/// what its lines mean, as a new one is, and the file's own values of the rest stay (EdbEdits.CaseChanges.cs).
/// </summary>
public static partial class EdbSave
{
    static readonly string[] ChangedCaseTypes = ["Linear Static", "Nonlinear Static", "Nonlinear Static Staged Construction", "Modal - Eigen", "Modal - Ritz", "Hyperstatic"];

    /// <summary>The types ETABS's own file has beyond those (Ahmed 2026-12-23, every change to a case the model has); its staged cases are not among them.</summary>
    static readonly string[] EtabsCaseTypes = [.. ChangedCaseTypes.Where(t => t != StagedCases.Type), "Buckling", "Response Spectrum", .. EdbEdits.HistoryTypes.Keys];

    static readonly string[] DynamicWords = ["LOADPAT", "ACCEL", "FUNC", "ANGLE", "ARRIVALTIME", "MODALCASE", "MODALCOMBO", "MODECOMBO", "DIRCOMBO", "DAMPING", "CONSTDAMP", "MODALDAMPTYPE", "ECCRATIO", "ECCENRATIOTYPICAL",
        "NUMSTEPS", "STEPSIZE", "NUMBEROUTPUTSTEPS", "OUTPUTSTEPSIZE", "NUMBUCKLINGMODES"];

    static bool Dynamic(string type) => type == "Response Spectrum" || EdbEdits.HistoryTypes.ContainsKey(type);
    static string[] CaseTypesOf(StructuralModel m) => m.Target == ProgramOptions.Safe ? ChangedCaseTypes : EtabsCaseTypes;

    /// <summary>The words of a case's lines the steps write; another word must say what the file says.</summary>
    static readonly string[] ChangedCaseWords = ["TYPE", "INITCOND", "GEONONLIN", "NLGEOMTYPE", "SF", "HYPERSTATICCASE", "HYPERSTATICSF", "HYPERSTATICSUPPORT", .. EdbEdits.ModalWords];

    /// <summary>The cases both models have whose lines differ in words the writer knows. Any other change is left to the read-back, which names its line.</summary>
    static List<(LoadCase Was, LoadCase Now)> ChangedCases(StructuralModel was, StructuralModel now) =>
        [.. now.LoadCases.Select(c => (Was: was.LoadCases.Find(w => w.Name == c.Name)!, Now: c)).Where(x => x.Was is not null && Text(x.Was) != Text(x.Now) && Known(x.Was, x.Now, CaseTypesOf(now)))];

    /// <summary>The cases of the file given another type (SAFE's Load Case Type), and staged ones given other stages, which are made anew too.</summary>
    static List<(LoadCase Was, LoadCase Now)> RetypedCases(StructuralModel was, StructuralModel now) =>
        [.. now.LoadCases.Select(c => (Was: was.LoadCases.Find(w => w.Name == c.Name)!, Now: c)).Where(x => x.Was is not null && AnalysisDefs.CaseType(x.Was) is var a && AnalysisDefs.CaseType(x.Now) is var b
            && (a != b || b == StagedCases.Type && Meaning(x.Was) != Meaning(x.Now) && !Known(x.Was, x.Now, CaseTypesOf(now))) && CaseTypesOf(now).Contains(a) && CaseTypesOf(now).Contains(b))];

    /// <summary>A Modal - Ritz case's loads by what they are: the file says UX and no factor where the Engine says U1 and 1.</summary>
    static List<(bool Accel, string Name)> RitzLoads(CaseDef d) => [.. d.Loads.Select(l => (l.Kind == "accel", l.Kind == "accel" ? l.Name.Replace('X', '1').Replace('Y', '2').Replace('Z', '3') : l.Name))];

    /// <summary>The step a new case of the two types only SAFE's file takes here (EdbEdits.SafeCases.cs) is, or null with why in <paramref name="No"/>.</summary>
    static (string What, Action<EdbEdits> Add)? SafeCaseStep(LoadCase c, string name, Action<string> No)
    {
        var d = AnalysisDefs.ReadCase(c);
        if (d.Type == "Modal - Ritz")
        {
            if (d.Loads.Count == 0 || d.Loads.Any(l => l.Factor != 1)) { No($"Modal - Ritz case {c.Name} {(d.Loads.Count == 0 ? "with no loads" : "with a scale factor on a load, which SAFE's form has not,")}"); return null; }
            var (ritz, max, min) = (RitzLoads(d), d.MaxModes, d.MinModes);
            return ($"modal Ritz case {c.Name} on {string.Join(", ", ritz.Select(l => l.Name))} ({max} to {min} modes)", e => e.AddModalRitzCase(name, ritz, max, min));
        }
        string? Of(IEnumerable<List<string>> lines, string key) => lines.Select(l => E2kText.Value(l, key)).FirstOrDefault(v => v is not null) is { } v ? E2kText.Unquote(v) : null;
        double Num(IEnumerable<List<string>> lines, string key, double own) => E2kText.TryNumber(Of(lines, key), out var v) ? v : own;
        var stages = c.Lines.Where(l => l.Count >= 2 && l[0] == "STAGE").GroupBy(l => E2kText.Unquote(l[1])).Select(g => new EdbEdits.StagedStage(g.Key, Num(g, "DURATION", 0), Of(g, "PROVIDEOUTPUT") != "No", Of(g, "USERCOMMENT") ?? "",
            [.. g.Where(l => E2kText.Value(l, "OPERATION") is not null).Select(l => (List<string>[])[l]).Select(l => new EdbEdits.StagedOperation(StagedCases.Operations.GetValueOrDefault(Of(l, "OPERATION")!), Of(l, "OBJECTTYPE") == "Story", Of(l, "OBJECTNAME") ?? "All",
                Num(l, "AGE", 0), Of(l, "LOADNAME"), Num(l, "SF", 1)))])).ToList();
        var saved = Array.IndexOf(["FinalStageEnd", "EachStageEnd", "StartAndEndEachStage"], Of(c.Lines, "RESULTSSAVEDSTAGED") ?? "FinalStageEnd");
        if (saved < 0 || stages.Any(s => s.Operations.Any(o => o.Operation == 0))) { No($"staged construction case {c.Name} with {(saved < 0 ? "its results saved so" : "an operation no save shows")}"); return null; }
        var (total, nulls, events, start) = ((int)Num(c.Lines, "MAXTOTALSTEPS", 200), (int)Num(c.Lines, "MAXNULLSTEPS", 50), (int)Num(c.Lines, "MAXEVENTSPERSTEP", 24), d.InitialCase);
        return ($"staged construction case {c.Name} ({stages.Count} stage{(stages.Count == 1 ? "" : "s")}: {string.Join(", ", stages.Select(s => s.Name))})", e => e.AddStagedCase(name, start, stages, saved, total, nulls, events));
    }

    static string Text(LoadCase c) => string.Join("\n", c.Lines.Select(l => string.Join(" ", l.Select(Norm))));

    static bool Known(LoadCase was, LoadCase now, string[] types)
    {
        var type = AnalysisDefs.CaseType(now);
        if (!types.Contains(type) || AnalysisDefs.CaseType(was) != type) return false;
        static IEnumerable<(string Word, string Value)> Pairs(IEnumerable<List<string>> lines) =>
            lines.SelectMany(l => Enumerable.Range(0, (l.Count + 1) / 2).Select(k => (l[2 * k], 2 * k + 1 < l.Count ? Norm(l[2 * k + 1]) : "")));
        // A spectrum, time history or buckling case is written whole: every word the Engine or the reader says of one is known.
        if (Dynamic(type) || type == "Buckling") return Pairs(now.Lines) is var said && said.All(p => ChangedCaseWords.Contains(p.Word) || DynamicWords.Contains(p.Word));
        // Only a case of load patterns has its loads written: a modal case's accelerations, a stage's operations stay as they are.
        var patterns = type is "Linear Static" or "Nonlinear Static";
        static string Loads(LoadCase c, bool all) => string.Join("\n", c.Lines.Where(l => l.Count > 0 && (l[0] == "ACCEL" || l[0] == "STAGE" || all && l[0] == "LOADPAT")).Select(l => string.Join(" ", l.Select(Norm))));
        if (type == "Modal - Ritz") { if (AnalysisDefs.ReadCase(now).Loads is not { Count: > 0 } ritz || ritz.Any(l => l.Factor != 1)) return false; }
        else if (type.StartsWith("Modal", StringComparison.Ordinal) ? !AnalysisDefs.ReadCase(was).Loads.SequenceEqual(AnalysisDefs.ReadCase(now).Loads) : Loads(was, !patterns) != Loads(now, !patterns)) return false;
        var had = Pairs(was.Lines).ToHashSet();
        return Pairs(now.Lines).All(p => ChangedCaseWords.Contains(p.Word) || (patterns || type == "Modal - Ritz") && p.Word == "LOADPAT" || had.Contains(p) || p.Word == "ACCEL");
    }

    static void CaseChangePlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do, Action<int, string, Action<EdbEdits>> Delete, Action<string, Action<EdbEdits>> Late, Action<string> No)
    {
        // A staged case names groups, which are written after the cases: it comes after them, and what starts from it after it.
        var stagedNow = now.LoadCases.Where(c => AnalysisDefs.CaseType(c) == StagedCases.Type && (was.LoadCases.Find(w => w.Name == c.Name) is not { } w || AnalysisDefs.CaseType(w) != StagedCases.Type)).Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        Action<string, Action<EdbEdits>> After(string? start) => start is not null && stagedNow.Contains(start) ? Late : Do;
        foreach (var (w, c) in RetypedCases(was, now))
        {
            var (name, type, d) = (c.Name, AnalysisDefs.CaseType(c), AnalysisDefs.ReadCase(c));
            // What names it must still be able to: a start is a nonlinear case, a hyperstatic case's base a linear static one.
            if (type is not ("Nonlinear Static" or StagedCases.Type) && now.LoadCases.Find(x => AnalysisDefs.ReadCase(x).InitialCase == name) is { } starts) { No($"load case {name} made {type}: load case {starts.Name} starts from it"); continue; }
            if (type != "Linear Static" && now.LoadCases.Find(x => AnalysisDefs.CaseType(x) == "Hyperstatic" && Hyperstatic(x).Base == name) is { } hyper) { No($"load case {name} made {type}: hyperstatic case {hyper.Name} is of it"); continue; }
            // Made as a new case of that type at the end of the list, then put in the old one's place.
            var made = new LoadCase { Name = "CPM~" + name, Lines = c.Lines };
            void Made(Action<EdbEdits> add) => (type == StagedCases.Type ? Late : After(d.InitialCase))($"load case {name}: made {(AnalysisDefs.CaseType(w) == type ? "anew with other stages" : $"{type}, from {AnalysisDefs.CaseType(w)}")}", e =>
            {
                if (type == StagedCases.Type) e.StagesKnown(name);
                add(e);
                if (type != "Nonlinear Static" && type != StagedCases.Type && d.InitialCase is { } from) e.SetCaseStart(made.Name, from);
                e.ReplaceLoadCase(name, made.Name);
            });
            if (type is "Modal - Ritz" or StagedCases.Type) { if (SafeCaseStep(c, made.Name, No) is { } step) Made(step.Add); }
            else if (type != "Linear Static") CasePlan(was, now, made, (_, add) => Made(add), No);
            else if (d.Loads.Count == 0 || d.Loads.Any(l => l.Kind != "pattern")) No($"load case {name} made linear static without load patterns");
            else { var loads = d.Loads.Select(l => (l.Name, l.Factor)).ToList(); Made(e => e.AddLinearStaticCase(made.Name, loads)); }
        }
        foreach (var (w, c) in ChangedCases(was, now))
        {
            var (a, b, name) = (AnalysisDefs.ReadCase(w), AnalysisDefs.ReadCase(c), c.Name);
            var (said, steps) = (new List<string>(), new List<Action<EdbEdits>>());
            void Step(string what, Action<EdbEdits> step) { said.Add(what); steps.Add(step); }
            if (a.Type is "Linear Static" or "Nonlinear Static" && !a.Loads.SequenceEqual(b.Loads))
            {
                var loads = b.Loads.Select(l => (l.Name, l.Factor)).ToList();
                Step("loads " + (loads.Count == 0 ? "none" : string.Join(" + ", loads.Select(l => $"{N(l.Factor)} {l.Name}"))), e => e.SetCaseLoads(name, loads));
            }
            if (a.Type == "Modal - Ritz" && RitzLoads(b) is var ritz && !RitzLoads(a).SequenceEqual(ritz)) Step("loads " + string.Join(" + ", ritz.Select(l => l.Name)), e => e.SetRitzLoads(name, ritz));
            if (a.Type == "Buckling")
            {
                var loads = b.Loads.Select(l => (l.Name, l.Factor)).ToList();
                if (!a.Loads.SequenceEqual(b.Loads)) Step("loads " + string.Join(" + ", loads.Select(l => $"{N(l.Factor)} {l.Name}")), e => e.SetCaseLoads(name, loads));
                if (a.MaxModes != b.MaxModes) Step($"{b.MaxModes} buckling modes", e => e.SetBucklingModes(name, b.MaxModes));
            }
            if (Dynamic(a.Type) && Meaning(w) != Meaning(c)) Step(CaseSaid(b), e => e.SetDynamicCase(name, a, b));
            if (a.InitialCase != b.InitialCase) Step(b.InitialCase is { } from ? $"starts from {from}" : "starts from zero", e => e.SetCaseStart(name, b.InitialCase));
            if (a.Geometric != b.Geometric && a.Type == "Nonlinear Static") Step($"geometric nonlinearity {b.Geometric}", e => e.SetCaseGeometric(name, b.Geometric));
            if (a.Type.StartsWith("Modal", StringComparison.Ordinal) && ModesChanged(w, c) is { Count: > 0 } modes) Step(string.Join(", ", modes.Select(m => $"{m.Key} {N(m.Value)}")), e => e.SetCaseModes(name, modes));
            if (a.Type == "Hyperstatic" && Hyperstatic(c) is var (baseCase, scale, support) && Hyperstatic(w) != (baseCase, scale, support) && baseCase is not null)
                Step($"hyperstatic of {baseCase} x {N(scale)} on {support ?? "Springs"}", e => e.SetHyperstaticCase(name, baseCase, scale, support ?? "Springs"));
            // Before a pattern or case that this save deletes goes, no case may load it or start from it any more.
            var goes = a.Type is "Linear Static" or "Nonlinear Static" or "Buckling" || Dynamic(a.Type) ? a.Loads.Where(l => l.Kind == "pattern" && now.LoadPatterns.All(p => p.Name != l.Name)).Select(l => l.Name).Distinct().ToList() : [];
            var startGoes = a.InitialCase is { } start && now.LoadCases.All(x => x.Name != start);
            if (goes.Count > 0 || startGoes) Delete(1, $"load case {name}: taken off {string.Join(", ", startGoes ? goes.Append(a.InitialCase) : goes)}, deleted in this save", e => e.FreeLoadCase(name, goes, startGoes));
            if (steps.Count > 0) After(a.InitialCase != b.InitialCase ? b.InitialCase : null)($"load case {name}: {string.Join("; ", said)}", e => { foreach (var s in steps) s(e); });
        }
        // A new linear or modal case that starts from a nonlinear one: added from zero above, then started.
        foreach (var c in now.LoadCases.Where(c => was.LoadCases.All(w => w.Name != c.Name) && AnalysisDefs.CaseType(c) is not ("Nonlinear Static" or "Hyperstatic" or StagedCases.Type)))
            if (AnalysisDefs.ReadCase(c).InitialCase is { } from) { var name = c.Name; After(from)($"load case {name}: starts from {from}", e => e.SetCaseStart(name, from)); }
    }

    /// <summary>A spectrum or time history case's loads and options in words, for the step's own line.</summary>
    static string CaseSaid(CaseDef d) => string.Join(" + ", d.Loads.Select(l => $"{N(l.Factor)} {l.Name} on {l.Function}")) + (d.Type == "Response Spectrum" ? $", {d.ModalCombo} and {d.DirCombo}" : $", {d.Steps} steps of {N(d.StepSize)}") + $", damping {N(d.Damping)}";

    /// <summary>A modal case's numbers that <paramref name="now"/> gives and <paramref name="other"/> has otherwise.</summary>
    static Dictionary<string, double> ModesChanged(LoadCase other, LoadCase now)
    {
        static double? Of(LoadCase c, string word) => c.Lines.Select(l => E2kText.Value(l, word)).FirstOrDefault(v => v is not null) is { } v && E2kText.TryNumber(v, out var x) ? x : null;
        return EdbEdits.ModalWords.Select(k => (Key: k, Now: Of(now, k), Other: Of(other, k))).Where(x => x.Now is { } n && x.Other is { } o && Math.Abs(n - o) > 1e-12 * Math.Max(1, Math.Abs(n)) + 1e-15)
            .ToDictionary(x => x.Key, x => x.Now!.Value, StringComparer.Ordinal);
    }

    /// <summary>What a changed case written does not say as the Engine does, or null.</summary>
    static string? CaseNotWritten(LoadCase got, LoadCase meant) =>
        Meaning(got) != Meaning(meant) ? $"read back: case {meant.Name} is {Meaning(got)}, the Engine's {Meaning(meant)}"
        : ModesChanged(got, meant) is { Count: > 0 } modes && AnalysisDefs.CaseType(meant).StartsWith("Modal", StringComparison.Ordinal) ? $"read back: case {meant.Name} has another {string.Join(", ", modes.Keys)}" : null;

    /// <summary>The joint a load case watches (LOADCONTROL ... JOINT "1" "Story2") left out when its story or its point is gone from the
    /// model: the case then watches none (single changes, 2026-12-23). ETABS itself gives the case another joint without a word (GP10e:
    /// the column's top at Story1 gone, joint 1 of Story2 watched), which would control a run by a joint nobody picked.</summary>
    static void WatchedJointsGone(StructuralModel m)
    {
        foreach (var c in m.LoadCases)
            c.Lines.RemoveAll(l => l.Contains("LOADCONTROL") && l.IndexOf("JOINT") is var at && at > 0 && at + 2 < l.Count
                && (m.Point(E2kText.Unquote(l[at + 1])) is null || !m.Stories.Exists(x => x.Name == E2kText.Unquote(l[at + 2])) || Gone(E2kText.Unquote(l[at + 1]), E2kText.Unquote(l[at + 2]))));

        // The plan point can still stand on another story, as the foot of a column whose top was watched (GP10e).
        bool Gone(string point, string story) => !StandsAt(m, point, story) && !m.PointAssigns.Exists(p => p.Point == point && p.Story == story);
    }
}
