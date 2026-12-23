using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A load case the file already has, SAFE's .FDB or (since 2026-12-23 in the evening) ETABS's .EDB, changed in place (Define > Load Cases > Modify/Show Case; Ahmed 2026-12-23: "try to
/// find solutions without saves"). Every value goes into the field the writer gives a new case (EdbEdits.Cases.cs,
/// EdbEdits.CaseStart.cs) and the reader reads: 8 the start, 10 to 12 a hyperstatic case's base, support and scale, 17 and
/// 18 the loads, 29 the modes, 30 the geometric nonlinearity. What the change does not name stays as the program left it.
/// A linear case's start is ETABS 23.2's own (tonight/results/SWEEP17: Dead, Live and PX on the nonlinear case P-DELTA hold
/// its place, 5, in field 8 and differ in nothing else from one that starts from zero), a staged case's too
/// (etabs-tables-b/b5-staged-initcase). No SAFE save shows a case changed, so each is said to be not proven.
/// </summary>
public sealed partial class EdbEdits
{
    const int LinearStaticType = 1, CaseLoads = 18, CaseNonlinearity = 30, CaseHyperBase = 10, CaseHyperScale = 12, CaseHyperSupport = 11;

    (Value Record, List<Value> Items) KeptCase(string name)
    {
        var record = List(LoadsSection, LoadCaseList, "load cases").Find(c => c.Items?[0].Text == name) ?? throw new InvalidDataException($"The model has no load case {name}.");
        return Is(record, "LoadCase", 13) ? (record, record.Items!) : throw NoTemplate($"load case {name}'s record of format 13");
    }

    /// <summary>The loads of a case, all of them load patterns: a pattern it loads already keeps its record, a new one is a copy of another.</summary>
    public void SetCaseLoads(string name, IReadOnlyList<(string Pattern, double Scale)> loads)
    {
        if (loads.Count == 0) throw Refused($"load case {name} with no loads");
        var (record, c) = KeptCase(name);
        var had = c[CaseLoads].Items ?? [];
        if (had.Any(l => l.Field("LoadType")?.Number != 1)) throw Refused($"changing the loads of load case {name}, which loads more than load patterns");
        var cases = List(LoadsSection, LoadCaseList, "load cases");
        var like = had.Concat(cases.Where(o => o.Field("Type")!.Number == LinearStaticType).SelectMany(o => o.Items![CaseLoads].Items ?? []))
            .FirstOrDefault(l => Is(l, "LoadAssignment", 2) && l.Field("LoadType")?.Number == 1) ?? throw NoTemplate("a load of a load case");
        // The case's kind is its first pattern's type (SetCaseKind) unless the engineer gave it a design type of its own.
        var patterns = List(LoadsSection, LoadPatternList, "load patterns");
        var kind = c[46].Field("CaseKind");
        var followed = had.Count == 0 || kind is not null && had[0].Field("LoadName")!.Number is > 0 and var first && first <= patterns.Count && patterns[(int)first - 1].Field("Type")!.Number == kind.Number;
        var left = had.ToList();
        c[CaseLoads].Items = loads.Select(l =>
        {
            var at = PatternIndex(l.Pattern);
            var load = left.Find(o => o.Field("LoadName")!.Number == at);
            if (load is not null) left.Remove(load);
            else { load = like.Clone(); load.Field("LoadName")!.Number = at; load.Items![5].Number = 0; }
            SetDouble(load.Items![18], l.Scale);
            return load;
        }).ToList();
        record.Field("NLoads")!.Number = loads.Count;
        if (followed && kind is not null) SetCaseKind(c, loads[0].Pattern);
        CaseChanged(record);
    }

    /// <summary>The case a case starts from (null: zero initial conditions): its place from 1 in field 8.</summary>
    public void SetCaseStart(string name, string? start)
    {
        var (record, c) = KeptCase(name);
        var cases = List(LoadsSection, LoadCaseList, "load cases");
        if (start is null)
        {
            // A linear or modal case from zero holds what the file's others of its kind do: -1 in SAFE 20.1's own, 0 in SAFE 22.7's.
            var type = record.Field("Type")!.Number;
            if (c[CaseInitial].Number > 0)
                c[CaseInitial].Number = type is NonlinearStaticType or StagedConstructionType or NonlinearModalHistoryType or NonlinearDirectHistoryType ? 0
                    : cases.FirstOrDefault(o => o != record && o.Field("Type")!.Number == type && !o.Items![0].Text.StartsWith('~') && o.Items[CaseInitial].Number <= 0)?.Items![CaseInitial].Number ?? (IsSafe20 ? -1 : 0);
        }
        else
        {
            var at = cases.FindIndex(o => o.Items?[0].Text == start) + 1;
            if (at == 0) throw new InvalidDataException($"The model has no load case {start}.");
            for (var (k, seen) = (at, 0); k > 0; k = (int)cases[k - 1].Items![CaseInitial].Number)
                if (cases[k - 1] == record || ++seen > cases.Count) throw Refused($"load case {name} starting from {start}, which starts from {name} itself");
            // ETABS starts a case from a nonlinear time history of its own kind too, and any but an FNA case from a direct one.
            var (from, own) = (cases[at - 1].Field("Type")!.Number, record.Field("Type")!.Number);
            if (from is NonlinearDirectHistoryType && own != NonlinearModalHistoryType || from == NonlinearModalHistoryType && own == from) NotProvenInEtabs($"load case {name} starting from time history case {start}");
            else if (from is not (NonlinearStaticType or StagedConstructionType)) throw Refused($"load case {name} starting from {start}, which is not a nonlinear static or staged construction case");
            c[CaseInitial].Number = at;
            // SWEEP17 shows a linear static case started so, CPM-NLC a nonlinear one; another kind has the same field, not seen yet.
            if (IsEtabsFile && own is not (LinearStaticType or NonlinearStaticType or StagedConstructionType)) NotProvenInEtabs($"load case {name} starting from {start}");
        }
        CaseChanged(record);
    }

    /// <summary>A nonlinear static case's geometric nonlinearity: 0 None, 256 P-Delta, 512 P-Delta and Large Displacements (CPM-NLS2, CPM-NLS, FS06).</summary>
    public void SetCaseGeometric(string name, string geometric)
    {
        var (record, c) = KeptCase(name);
        if (record.Field("Type")!.Number is not (NonlinearStaticType or NonlinearDirectHistoryType) || c[CaseNonlinearity].Class != "Nonlinearity") throw Refused($"the geometric nonlinearity of load case {name}, which is not a nonlinear static case");
        c[CaseNonlinearity].Field("Type")!.Number = geometric switch { "None" => 0, "P-Delta" => PDeltaNonlinearity, "P-Delta and Large Displacements" => LargeDisplacementNonlinearity, _ => throw Refused($"load case {name} with geometric nonlinearity {geometric}") };
        CaseChanged(record);
    }

    /// <summary>A modal case's own numbers by the .e2k's words, at the places in its solution control the reader takes them from (capture b7).</summary>
    public void SetCaseModes(string name, IReadOnlyDictionary<string, double> values)
    {
        var (record, c) = KeptCase(name);
        var control = c.First(v => v.Class == "SolutionControl").Items!;
        foreach (var (word, value) in values)
        {
            var field = control[Array.IndexOf(ModalWords, word) is >= 0 and var k ? ModalFields[k] : throw Refused($"{word} of load case {name}")];
            if (field.Kind == Kind.Double) SetDouble(field, value); else field.Number = (long)value;
        }
        CaseChanged(record);
    }

    internal static readonly string[] ModalWords = ["MAXMODES", "MINMODES", "EIGENTOL", "EIGENCUTOFF", "EIGENSHIFTFREQ"];
    static readonly int[] ModalFields = [0, 1, 3, 4, 5];

    /// <summary>A hyperstatic case's base case, scale and support. Springs is 0 and Restraints 1, as SAFE 20.1's own saves of both.</summary>
    public void SetHyperstaticCase(string name, string baseCase, double scale, string support)
    {
        var (record, c) = KeptCase(name);
        if (record.Field("Type")!.Number != HyperstaticType) throw Refused($"load case {name}, which is not a hyperstatic case");
        var cases = List(LoadsSection, LoadCaseList, "load cases");
        var at = cases.FindIndex(o => o.Items![0].Text == baseCase) + 1;
        if (at == 0) throw new InvalidDataException($"The model has no load case {baseCase}.");
        if (cases[at - 1].Field("Type")!.Number != LinearStaticType) throw Refused($"hyperstatic case {name} of {baseCase}, which is not a linear static case");
        c[CaseHyperBase].Number = at;
        SetDouble(c[CaseHyperScale], scale);
        c[CaseHyperSupport].Number = support switch { "Springs" => 0, "Restraints" => 1, _ => throw Refused($"hyperstatic case {name} on {support}") };
        if (!IsSafe20 && !IsSafe227) NotProvenInEtabs($"hyperstatic case {name} of {baseCase} changed");
        CaseChanged(cases[at - 1]);
        CaseChanged(record);
    }

    /// <summary>
    /// A case of the file made another type: the record the writer makes for a new case of that type, <paramref name="made"/>, put in
    /// the old one's place under its name and GUID, so every combination and case that names it by its place still does.
    /// </summary>
    public void ReplaceLoadCase(string name, string made)
    {
        var (old, was) = KeptCase(name);
        var (record, c) = KeptCase(made);
        var cases = List(LoadsSection, LoadCaseList, "load cases");
        if (cases[^1] != record) throw NoTemplate($"load case {name}'s new type as the last case");
        SetText(c[0], name);
        SetText(c[1], was[1].Text);
        if (was[2].Kind == Kind.Text && c[2].Kind == Kind.Text) SetText(c[2], was[2].Text);
        record.Field("CaseIndex")!.Number = old.Field("CaseIndex")!.Number;
        cases.RemoveAt(cases.Count - 1);
        cases[cases.IndexOf(old)] = record;
        // A nonlinear case names the model's modal case: one that is modal no more is no longer it.
        if (old.Field("Type")!.Number is EigenType or RitzType && record.Field("Type")!.Number is not (EigenType or RitzType))
        {
            var modal = cases.FindIndex(x => x.Field("Type")!.Number is EigenType or RitzType) + 1;
            foreach (var x in cases.Where(x => x.Items![CaseModal].Number == cases.IndexOf(record) + 1)) x.Items![CaseModal].Number = modal;
        }
        Changed();
    }

    /// <summary>Before the deletes of the same save: takes off a case the loads of patterns, and the start from a case, that go.</summary>
    public void FreeLoadCase(string name, IReadOnlyCollection<string> patterns, bool start)
    {
        var (record, c) = KeptCase(name);
        if (start) SetCaseStart(name, null);
        if (patterns.Count == 0 || c[CaseLoads].Items is not { } loads) return;
        var gone = patterns.Select(p => (long)PatternIndex(p)).ToHashSet();
        loads.RemoveAll(l => l.Field("LoadType")?.Number == 1 && gone.Contains(l.Field("LoadName")!.Number));
        record.Field("NLoads")!.Number = loads.Count;
        Changed();
    }

    /// <summary>A case changed is marked to run where it was not (RunState 0 to 10002), as ETABS marked the case whose pattern changed (J02c).</summary>
    void CaseChanged(Value record)
    {
        if (record.Field("RunState") is { Number: 0 } state) state.Number = ChangedCase;
        Changed();
    }
}
