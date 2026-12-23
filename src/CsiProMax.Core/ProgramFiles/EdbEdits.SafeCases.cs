using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The two load case types of SAFE's Define > Load Cases its .FDB was still refused (Ahmed 2026-12-23: "try to find
/// solutions without saves"): Modal - Ritz and Nonlinear Staged Construction. SAFE's cases are the same record as ETABS
/// 23.2's (LoadCase, format 13), and ETABS's own saves show both: a Ritz case on Dead (edits3/178-modal-Ritz-Dead), staged
/// cases of two stages saved at each stage's end, at the final one's and at both, with other step limits, and one that starts
/// from a nonlinear case (etabs-tables-a/tables-a-SC-A to SC-C, etabs-tables-b/b5-staged-initcase). No SAFE save shows one, so
/// each is said to be not proven.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>One operation of a stage: its number, object kind (0 group, 9 story), object's name, age, and what it loads.</summary>
    public sealed record StagedOperation(int Operation, bool Story, string Object, double Age, string? Pattern, double Factor);
    public sealed record StagedStage(string Name, double Duration, bool Output, string Comment, IReadOnlyList<StagedOperation> Operations);

    /// <summary>A Modal - Ritz case: the Modal - Eigen case the writer makes, of type 7 with a load each for its patterns and
    /// accelerations, a target ratio of 99 % and no limit on cycles, the program's own.</summary>
    public void AddModalRitzCase(string name, IReadOnlyList<(bool Accel, string Name)> loads, int maxModes, int minModes)
    {
        AddModalEigenCase(name, maxModes, minModes);
        var (record, c) = KeptCase(name);
        record.Field("Type")!.Number = RitzType;
        c[6].Number = 1;
        c[7].Number = 0;
        SetText(record.Field("DesignName")!, "");
        SetRitzLoads(name, loads);
    }

    /// <summary>The loads of a Modal - Ritz case: one it has already keeps its record (its target ratio and cycles).</summary>
    public void SetRitzLoads(string name, IReadOnlyList<(bool Accel, string Name)> loads)
    {
        if (loads.Count == 0) throw Refused($"Modal - Ritz case {name} with no loads");
        var (record, c) = KeptCase(name);
        var left = (c[CaseLoads].Items ?? []).ToList();
        c[CaseLoads].Items = loads.Select(l =>
        {
            var (type, at) = l.Accel ? (2, l.Name[^1] switch { '1' or 'X' => 1, '2' or 'Y' => 2, '3' or 'Z' => 3, _ => throw Refused($"Modal - Ritz case {name} on acceleration {l.Name}") }) : (1, PatternIndex(l.Name));
            var load = left.Find(o => o.Field("LoadType")!.Number == type && o.Field("LoadName")!.Number == at);
            if (load is not null) { left.Remove(load); return load; }
            load = Blank("LoadAssignment", 2);
            load.Field("LoadType")!.Number = type;
            load.Field("LoadName")!.Number = at;
            SetDouble(load.Field("ScaleFactor")!, 1);
            load.Items![12].Number = 1;
            SetDouble(load.Items[18], 1);
            SetDouble(load.Field("TargetMassRatio")!, 99);
            return load;
        }).ToList();
        record.Field("NLoads")!.Number = loads.Count;
        CaseChanged(record);
    }

    /// <summary>A Nonlinear Staged Construction case at the end of the list, as ETABS 23.2 saved SC-A: a linear static case's
    /// record of type 3 with no load, its stages in its displacement control record, and how its results are saved
    /// (<paramref name="saved"/>: 0 end of the final stage, 1 of each, 2 start and end of each) and its step limits in its solution control.</summary>
    public void AddStagedCase(string name, string? start, IReadOnlyList<StagedStage> stages, int saved, int maxTotal, int maxNull, int maxEvents)
    {
        if (stages.Count == 0 || stages.Any(s => s.Operations.Count == 0)) throw Refused($"staged construction case {name} with {(stages.Count == 0 ? "no stage" : "a stage of no operation")}");
        var cases = List(LoadsSection, LoadCaseList, "load cases");
        Unique(cases, 0, name, "load case");
        var template = cases.FirstOrDefault(c => Is(c, "LoadCase", 13) && c.Field("Type")!.Number == LinearStaticType && !c.Items![0].Text.StartsWith('~') && c.Items[20].Items is [{ Class: "ControlDisplacement" }]
            && c.Items[29] is { Class: "SolutionControl", Items.Count: > 48 }) ?? throw NoTemplate("a linear static case");
        var record = Fresh(template);
        var f = record.Items!;
        SetText(f[0], name);
        SetText(record.Field("DesignName")!, "");
        record.Field("Type")!.Number = StagedConstructionType;
        f[7].Number = 0;
        f[CaseInitial].Number = -1;
        record.Field("NLoads")!.Number = 0;
        f[CaseLoads].Items = null;
        var control = f[20].Items![0];
        control.Field("NStages")!.Number = stages.Count;
        control.Items![5].Items = stages.Select(s => StageRecord(name, s)).ToList();
        var solution = f[29].Items!;
        // The whole number in the low bytes; what the file keeps above it stays.
        solution[44].Bytes = [.. Ints(saved), .. (solution[44].Bytes ?? new byte[8])[4..]];
        solution[13].Number = maxTotal;
        solution[12].Number = maxNull;
        solution[47].Number = maxEvents;
        record.Field("RunState")!.Number = 0;
        f[53].Number = 0; f[54].Number = 0; f[61].Number = 0;
        record.Field("CaseIndex")!.Number = cases.Count;
        cases.Add(record);
        Changed();
        if (start is not null) SetCaseStart(name, start);
    }

    /// <summary>A staged case made anew takes only stages the reader shows in full: one with an operation or an object kind it leaves out is refused.</summary>
    public void StagesKnown(string name)
    {
        var (record, c) = KeptCase(name);
        if (record.Field("Type")!.Number != StagedConstructionType) return;
        foreach (var s in c[20].Items![0].Items![5].Items ?? [])
            if (s.Items![5].Items!.Any(o => o.Number is < 1 or > 4) || s.Items[6].Items!.Any(k => k.Number is not (0 or 9)))
                throw Refused($"staged construction case {name} with other stages: its stage {s.Field("Name")!.Text} has an operation or objects the Engine cannot read");
    }

    Value StageRecord(string name, StagedStage stage)
    {
        var record = Blank("Stage", 1);
        var s = record.Items!;
        SetDouble(record.Field("Duration")!, stage.Duration);
        SetText(record.Field("Comment")!, stage.Comment);
        record.Field("Output")!.Number = stage.Output ? 1 : 0;
        SetText(record.Field("Name")!, stage.Name);
        record.Field("NOperations")!.Number = stage.Operations.Count;
        void Column(int at, Func<StagedOperation, Value> value) { s[at].Items = [.. stage.Operations.Select(value)]; s[at].Rows = stage.Operations.Count; s[at].Columns = 1; }
        static Value Long(long n) => new() { Kind = Kind.Int32, Number = n };
        int Place(List<Value> records, string kind, string named) => records.FindIndex(r => r.Field("Name")!.Text == named) is >= 0 and var at ? at + 1 : throw new InvalidDataException($"The model has no {kind} {named}, which stage {stage.Name} of {name} names.");
        var groups = Model.Section(GroupsSection).All("Group").ToList();
        Column(5, o => Long(o.Operation));
        Column(6, o => Long(o.Story ? 9 : 0));
        Column(7, o => Long(o.Story ? 10000 + Place(Stories(), "story", o.Object)
            : o.Object.Equals("All", StringComparison.OrdinalIgnoreCase) && groups.FindIndex(g => g.Field("IsAll")?.Number == 1) is >= 0 and var all ? all + 1 : Place(groups, "group", o.Object)));
        Column(8, o => DoubleValue(o.Age));
        Column(9, o => Long(o.Pattern is null ? 0 : 1));
        Column(10, o => Long(o.Pattern is null ? 0 : PatternIndex(o.Pattern)));
        Column(11, o => DoubleValue(o.Factor));
        return record;
    }
}
