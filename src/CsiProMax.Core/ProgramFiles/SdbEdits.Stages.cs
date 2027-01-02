using System.Buffers.Binary;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

// Staged construction, steady state and power spectral density load cases (types 16, 11 and 12), learnt from SAP2000 26.3's own
// saves of the pile P01 on Ahmed's PC, 2026-12-22: S08 (the three at SAP2000's defaults), V5 (stages, frequencies, damping
// and loads changed) and W7 (the last two solved by modes).
public sealed partial class SdbEdits
{
    /// <summary>One operation of a stage, in SAP2000's words: Add Structure (with an age), Remove Structure or Load Objects (a load
    /// pattern with its factor), on a group, a frame or an area (X5e of S08, 2026-12-22: area 62 removed).</summary>
    public sealed record StageOperation(string Operation, string ObjType, string ObjName, double Age = 0, string LoadName = "", double Factor = 0);

    /// <summary>The number of an area among a stage's object types (0 a group, 1 a frame).</summary>
    internal const int StagedArea = 4;

    /// <summary>A stage's object types by their number: a group, a frame and an area from the saves (0, 1, 4); the others in the order CSI's
    /// own API lists them, which those three fit (Ahmed 2026-12-23: try what has no save).</summary>
    internal static readonly (int Number, string Word, string List)[] StagedTypes = [(0, "Group", "Groups"), (1, "Frame", "Frames"), (2, "Cable", "Frames"), (3, "Tendon", "Frames"), (StagedArea, "Area", "Areas"), (5, "Solid", "Solids"), (6, "Link", "Links")];

    /// <summary>Operation 3, between Remove Structure (2) and Load Objects (4) in the saves and in CSI's API.</summary>
    internal const string LoadIfAdded = "Load Objects If Added";
    const string LoadIfAddedKey = "LOAD OBJECTS IF ADDED";

    /// <summary>One stage of a staged construction case.</summary>
    public sealed record Stage(double Duration, IReadOnlyList<StageOperation> Operations, bool Output = false, string OutputName = "", string Comment = "");

    /// <summary>One load of a steady state or power spectral density case.</summary>
    public sealed record PhasedLoad(bool Accel, string Name, string Function, double Factor, double Phase = 0, double Angle = 0);

    /// <summary>Sets the stages of a staged construction case in place of those it has (S08, V5).</summary>
    public void SetStages(string name, IReadOnlyList<Stage> stages)
    {
        Unlocked();
        var c = List("LoadCases").Find(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no load case {name}.");
        if (c.Field("Type")!.Number != 16) throw Refused($"stages in load case {name}, which is no staged construction case");
        PutStages(c, name, stages);
    }

    void PutStages(Value c, string name, IReadOnlyList<Stage> stages)
    {
        if (stages.Count == 0) throw Refused($"staged case {name} with no stage");
        if (c.Field("NonlinearDisp")?.Items is not [{ } disp] || disp.Field("Stages") is not { } list || disp.Field("NumStages") is not { } count)
            throw NoTemplate("a load case record of the shape SAP2000 26.3 saved");
        List<Value> frames = List("Frames"), patterns = List("LoadPatterns");
        static Value Text(string field, string s) => new() { Kind = Kind.Text, Name = field, Bytes = System.Text.Encoding.UTF8.GetBytes(s) };
        static Value Real(string? field, double d) => new() { Kind = Kind.Double, Name = field, Bytes = BitConverter.GetBytes(d) };
        static Value All(string? field, IEnumerable<Value> items) { var v = new Value { Kind = Kind.List, Name = field, Items = [.. items], Rows = 1 }; v.Columns = v.Items!.Count; if (v.Columns == 0) (v.Items, v.Rows) = (null, 0); return v; }
        static Value Whole(string? field, long n) => new() { Kind = Kind.Int32, Name = field, Number = n };
        var records = new List<Value>();
        foreach (var s in stages)
        {
            var what = $"staged case {name}, stage {records.Count + 1}";
            // Time passes and nothing else, or its objects were deleted since (2027-01-02).
            if (s.Operations.Count == 0) NotProven($"{what}, which has no operation");
            var rows = s.Operations.Select(o =>
            {
                var code = o.Operation.ToUpperInvariant() switch { "ADD STRUCTURE" => 1, "REMOVE STRUCTURE" => 2, LoadIfAddedKey => 3, "LOAD OBJECTS" => 4, _ => throw Refused($"{what} with the operation {o.Operation} (Add Structure, Remove Structure and Load Objects are in SAP2000's saves)") };
                var staged = StagedTypes.FirstOrDefault(t => t.Word.Equals(o.ObjType, StringComparison.OrdinalIgnoreCase));
                if (staged.Word is null) throw Refused($"{what} on the {o.ObjType} {o.ObjName}");
                var kind = staged.Number;
                if (kind == 3) NotProven($"{what}: {o.Operation} on {o.ObjType.ToLowerInvariant()} {o.ObjName}");
                var place = (staged.List == "Frames" ? frames.FindIndex(x => x.Items![FName].Text == o.ObjName) : (root.Field(staged.List)?.Items ?? []).FindIndex(x => (x.Field("Name")?.Text ?? x.Items![0].Text) == o.ObjName)) + 1;
                if (place == 0) throw new InvalidDataException($"The model has no {o.ObjType.ToLowerInvariant()} {o.ObjName} for {what}.");
                var pattern = code >= 3 ? patterns.FindIndex(x => x.Field("Name")?.Text == o.LoadName) + 1 : 0;
                if (code >= 3 && pattern == 0) throw new InvalidDataException($"The model has no load pattern {o.LoadName} for {what}.");
                return (Code: code, Kind: kind, Place: place, Age: code == 1 ? o.Age : 0, Load: code >= 3 ? 1 : 0, Pattern: pattern, Factor: code >= 3 ? o.Factor : 0);
            }).ToList();
            records.Add(new Value
            {
                Kind = Kind.Record, Class = "TYNLStage", Format = 3,
                Items =
                [
                    Real("Duration", s.Duration), Text("Comment", s.Comment), new Value { Kind = Kind.Byte, Name = "Output", Number = s.Output ? 1 : 0 },
                    Text("Name", s.OutputName.Length == 0 ? " " : s.OutputName), Whole("NOperations", rows.Count),
                    All("Operations", rows.Select(r => Whole(null, r.Code))), All("ObjTypes", rows.Select(r => Whole(null, r.Kind))), All("Objects", rows.Select(r => Whole(null, r.Place))),
                    All("Ages", rows.Select(r => Real(null, r.Age))), All(null, rows.Select(r => Whole(null, r.Load))), All(null, rows.Select(r => Whole(null, r.Pattern))),
                    All("Factors", rows.Select(r => Real(null, r.Factor))),
                    All("Auto", rows.Select(_ => new Value { Kind = Kind.Record, Class = "TYNLStageAutoParameter", Format = 3, Items = [new Value { Kind = Kind.Raw, Bytes = new byte[25] }] })),
                ],
            });
        }
        list.Items = records; Count(list);
        count.Number = records.Count;
    }

    /// <summary>A new case of no load patterns: the linear static case's record with the type's number, no second name, field 5 0,
    /// design type Other (8) and the action given, as S08 has its three.</summary>
    Value AddLoadlessCase(string name, int type, int action)
    {
        Unlocked();
        var states = LimitStateLists();
        var c = CopyStaticCase(name);
        AddLimitStateEntries(states);
        if (c.Items![5].Kind is not (Kind.Int32 or Kind.Int16 or Kind.Byte) || c.Items[6] is not { Kind: Kind.Raw, Bytes.Length: >= 8 }) throw NoTemplate("a load case record of the shape SAP2000 26.3 saved");
        SetText(c.Field("Name2")!, "");
        c.Field("Type")!.Number = type;
        c.Items[5].Number = 0;
        var loads = c.Field("Loads")!;
        loads.Items = null; loads.Rows = loads.Columns = 0;
        c.Field("NumLoads")!.Number = 0;
        BinaryPrimitives.WriteInt32LittleEndian(CaseBytes(c).AsSpan(CaseType), 8);
        BinaryPrimitives.WriteInt32LittleEndian(CaseBytes(c).AsSpan(CaseType2), action);
        return c;
    }

    void SetModalOf(Value c, int modal)
    {
        var six = c.Items![6];
        six.Bytes = (byte[])six.Bytes.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(six.Bytes.AsSpan(4), modal);
    }

    int FirstModal() => List("LoadCases").FindIndex(x => x.Field("Type")?.Number == 3) + 1;

    /// <summary>Adds a staged construction case with its stages, every other setting SAP2000's default (S08 CPM-STG).</summary>
    public void AddStagedCase(string name, IReadOnlyList<Stage> stages)
    {
        var modal = FirstModal();
        var c = AddLoadlessCase(name, 16, 4);
        SetModalOf(c, modal);
        PutStages(c, name, stages);
    }

    /// <summary>Adds a steady state (11) or power spectral density (12) case at SAP2000's defaults (S08 CPM-SS, CPM-PSD); its
    /// settings and loads: <see cref="SetFrequencyCase"/>.</summary>
    public void AddFrequencyCase(string name, int type)
    {
        if (type is not (11 or 12)) throw Refused($"load case {name} of type {type}");
        AddLoadlessCase(name, type, 5);
    }

    /// <summary>Sets a steady state or power spectral density case: solved by modes (on a modal case) or directly, its first and last
    /// frequency and number of steps, hysteretic damping, and its loads (V5, W7; by frequency CK3-damping, 2026-12-31).</summary>
    public void SetFrequencyCase(string name, bool modes, string? modalCase, double first, double last, int steps, HystereticDamping hysteretic, IReadOnlyList<PhasedLoad> loads)
    {
        Unlocked();
        List<Value> cases = List("LoadCases"), functions = List("Functions"), patterns = List("LoadPatterns");
        var c = cases.Find(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no load case {name}.");
        if (c.Field("Type")!.Number is not (11 or 12)) throw Refused($"frequency steps in load case {name}, which is no steady state or power spectral density case");
        if (steps < 1 || !(last > first) || first < 0) throw Refused($"load case {name} from {first} to {last} in {steps} steps");
        // V5's cases, solved directly, name the modal case too; S08's, never changed in the form, name none.
        var modal = modalCase is { Length: > 0 } ? cases.FindIndex(x => x.Field("Name")?.Text == modalCase && x.Field("Type")?.Number == 3) + 1 : 0;
        if (modal == 0 && (modes || modalCase is { Length: > 0 })) throw new InvalidDataException($"The model has no modal case {modalCase} for load case {name}.");
        if (CaseBlock(c, "NonlinearDisp") is not { Bytes.Length: >= 74 } solve || c.Items![24] is not { Kind: Kind.Raw, Bytes.Length: >= 20 } range || c.Field("HystereticDamping")?.Items is not [{ Kind: Kind.Raw, Bytes.Length: >= 20 } damping])
            throw NoTemplate("a load case record of the shape SAP2000 26.3 saved");
        var items = new List<Value>();
        foreach (var l in loads)
        {
            var place = l.Accel ? l.Name.ToUpperInvariant() switch { "U1" => 1, "U2" => 2, "U3" => 3, _ => throw Refused($"load case {name} with an acceleration {l.Name}") } : patterns.FindIndex(x => x.Field("Name")?.Text == l.Name) + 1;
            if (place == 0) throw new InvalidDataException($"The model has no load pattern {l.Name}.");
            var function = functions.FindIndex(x => x.Field("Name")?.Text == l.Function) + 1;
            if (function == 0) throw new InvalidDataException($"The model has no function {l.Function}.");
            var e = Clone(cases.SelectMany(x => x.Field("Loads")?.Items ?? []).FirstOrDefault(x => Is(x, "LAARRAY", 2) && x.Items is { Count: 9 } i && i[8] is { Kind: Kind.Raw, Bytes.Length: 49 } && i[3].Bytes.Length == 8) ?? throw NoTemplate("a load of a load case"));
            e.Field("LoadType")!.Number = l.Accel ? 2 : 1;
            e.Field("LoadPattern")!.Number = place;
            SetDouble(e.Field("ScaleFactor")!, l.Factor);
            SetDouble(e.Items![6], l.Accel ? l.Angle : 0);
            var eight = new byte[8];
            BinaryPrimitives.WriteInt32LittleEndian(eight, function);
            e.Items[3].Bytes = eight;
            e.Items[4].Number = 0;
            var rest = new byte[49];
            BinaryPrimitives.WriteDoubleLittleEndian(rest.AsSpan(21), l.Phase);
            foreach (var one in new[] { 33, 37, 41, 45 }) rest[one] = 1;
            e.Items[8].Bytes = rest;
            items.Add(e);
        }
        SetModalOf(c, modal);
        solve.Bytes = (byte[])solve.Bytes.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(solve.Bytes.AsSpan(70), modes ? 1 : 2);
        range.Bytes = (byte[])range.Bytes.Clone();
        BinaryPrimitives.WriteDoubleLittleEndian(range.Bytes, first);
        BinaryPrimitives.WriteDoubleLittleEndian(range.Bytes.AsSpan(8), last);
        BinaryPrimitives.WriteInt32LittleEndian(range.Bytes.AsSpan(16), steps);
        SetHysteretic(c, hysteretic);
        // The design action is the program's own choice: Other with no load, Non-Composite once V5 gave the loads (DEAD first).
        BinaryPrimitives.WriteInt32LittleEndian(damping.Bytes.AsSpan(CaseType2), items.Count == 0 ? 5 : 1);
        var list = c.Field("Loads")!;
        list.Items = items.Count == 0 ? null : items;
        if (items.Count == 0) list.Rows = list.Columns = 0; else Count(list);
        c.Field("NumLoads")!.Number = items.Count;
    }

    /// <summary>The numbers in the staged cases that name an object of one kind (0 group, 1 frame) by place, and in a history's objects to
    /// remove; cables and tendons are in the frames' list, so they are named by a frame's place too.</summary>
    IEnumerable<(Value Place, string Case)> StagedObjects(int kind) => (root.Field("LoadCases")?.Items ?? []).Where(c => c.Field("Type")?.Number == 16)
        .SelectMany(c => (c.Field("NonlinearDisp")?.Items is [{ } d] ? d.Field("Stages")?.Items ?? [] : [])
            .SelectMany(s => (s.Field("Objects")?.Items ?? []).Where((_, i) => s.Field("ObjTypes")!.Items![i].Number is var type && (type == kind || kind == 1 && type is 2 or 3))).Select(v => (v, c.Field("Name")!.Text)))
        .Concat(CollapseObjects(kind));

    /// <summary>The numbers in the staged cases that name a load pattern by place.</summary>
    IEnumerable<Value> StagedPatterns() => (root.Field("LoadCases")?.Items ?? []).Where(c => c.Field("Type")?.Number == 16)
        .SelectMany(c => (c.Field("NonlinearDisp")?.Items is [{ } d] ? d.Field("Stages")?.Items ?? [] : [])
            .SelectMany(s => s.Items is { Count: 13 } i && i[9].Items is { } types && i[10].Items is { } names ? names.Where((_, k) => types[k].Number == 1) : []));

    /// <summary>The operations of the staged cases on an object that goes are taken out with it: a stage can't add, take away or load what is not there
    /// (Edit > Delete of everything was refused for them; line 910 of the 0.5.3 test, Ahmed 2027-01-02: no refused saves).</summary>
    void StagesForget(int kind, int place, string what)
    {
        foreach (var c in (root.Field("LoadCases")?.Items ?? []).Where(c => c.Field("Type")?.Number == 16))
            foreach (var s in c.Field("NonlinearDisp")?.Items is [{ } d] ? d.Field("Stages")?.Items ?? [] : [])
            {
                if (s.Field("Objects")?.Items is not { } objects || s.Field("ObjTypes")?.Items is not { } types || s.Field("NOperations") is not { } count) continue;
                var lists = s.Items!.Where(v => v.Kind == Kind.List && v.Items?.Count == objects.Count).ToList();
                for (var i = objects.Count - 1; i >= 0; i--)
                {
                    if (objects[i].Number != place || !(types[i].Number == kind || kind == 1 && types[i].Number is 2 or 3)) continue;
                    if (lists.Count != 8) throw NoTemplate("a stage's operations, each with its eight values");
                    foreach (var l in lists) l.Items!.RemoveAt(i);
                    NotProven($"{what}: its operation in load case {c.Field("Name")!.Text} goes with it");
                }
                if (lists.Count != 8) continue;
                count.Number = objects.Count;
                foreach (var l in lists) if (l.Items!.Count == 0) (l.Items, l.Rows, l.Columns) = (null, 0, 0); else Count(l);
            }
    }

    /// <summary>Before a group, frame, area, solid or link goes: a staged case's operations on it go too, one named by another kind of case is refused, and
    /// the later ones point one lower.</summary>
    void StagedObjectGoes(int kind, int place, string what)
    {
        StagesForget(kind, place, what);
        var all = StagedObjects(kind).ToList();
        if (all.Find(x => x.Place.Number == place) is { Place: not null } used) throw Refused($"deleting {what}, which load case {used.Case} names");
        foreach (var (v, _) in all) if (v.Number > place) v.Number--;
    }
}
