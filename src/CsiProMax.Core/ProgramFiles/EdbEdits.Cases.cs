using System.Buffers.Binary;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The load cases the Engine's Define > Load Cases makes beyond linear static
/// (Ahmed 2026-12-05, every Engine button writes the .EDB): each learnt from ETABS 23.2's own one-change saves on
/// Ahmed's run copy (request 10, big-test/etabs-saves/run-copy F01-F08 and C01-C05, README-10.txt).
/// </summary>
public sealed partial class EdbEdits
{
    // ---- byte helpers ----

    static byte[] Doubles(params double[] values)
    {
        var bytes = new byte[8 * values.Length];
        for (var i = 0; i < values.Length; i++) BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(8 * i), values[i]);
        return bytes;
    }

    static byte[] Ints(params int[] values)
    {
        var bytes = new byte[4 * values.Length];
        for (var i = 0; i < values.Length; i++) BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4 * i), values[i]);
        return bytes;
    }

    /// <summary>Writes <paramref name="data"/> into a run of fixed-size fields from byte <paramref name="offset"/> of field
    /// <paramref name="first"/>, across the fields' own boundaries: where the record's real fields do not fall on the
    /// layout's (a function's code parameters, a spectrum case's eccentricity).</summary>
    static void Across(List<Value> items, int first, int offset, byte[] data)
    {
        static int Size(Value v) => v.Kind switch { Kind.Double or Kind.Int64 => 8, Kind.Int32 or Kind.Single => 4, Kind.Int16 => 2, Kind.Byte => 1, _ => -1 };
        var run = new List<Value>();
        var length = 0;
        for (var i = first; length < offset + data.Length; i++)
        {
            if (i >= items.Count || Size(items[i]) < 0) throw new InvalidDataException("Not changed without the program: the record's fields there are not of fixed size.");
            run.Add(items[i]);
            length += Size(items[i]);
        }
        var bytes = new byte[length];
        var at = 0;
        foreach (var v in run)
        {
            var n = Size(v);
            if (v.Kind == Kind.Double) v.Bytes.AsSpan(0, n).CopyTo(bytes.AsSpan(at));
            else if (v.Kind is Kind.Int64) BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(at), v.Number);
            else if (v.Kind is Kind.Int32) BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(at), (int)v.Number);
            else if (v.Kind is Kind.Int16) BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(at), (short)v.Number);
            else if (v.Kind is Kind.Byte) bytes[at] = (byte)v.Number;
            else v.Bytes.AsSpan(0, n).CopyTo(bytes.AsSpan(at));
            at += n;
        }
        data.CopyTo(bytes.AsSpan(offset));
        at = 0;
        foreach (var v in run)
        {
            var n = Size(v);
            var part = bytes.AsSpan(at, n);
            if (v.Kind is Kind.Int64) v.Number = BinaryPrimitives.ReadInt64LittleEndian(part);
            else if (v.Kind is Kind.Int32) v.Number = BinaryPrimitives.ReadInt32LittleEndian(part);
            else if (v.Kind is Kind.Int16) v.Number = BinaryPrimitives.ReadInt16LittleEndian(part);
            else if (v.Kind is Kind.Byte) v.Number = part[0];
            else v.Bytes = part.ToArray();
            at += n;
        }
    }

    // ---- load cases beyond linear static ----

    const int LinearModalHistoryType = 9, BucklingType = 13, HyperstaticType = 5, HyperstaticCaseKind = 34; // NonlinearStaticType 2 is in EdbEdits.DefinitionDeletes
    const int CaseInitial = 8, CaseModal = 9, CaseEccentricity = 47, CaseKindPatternAccel = 5;
    const int PDeltaNonlinearity = 256;

    /// <summary>Adds a nonlinear static case of load patterns, as ETABS 23.2 saved CPM-NLS (C01, P-Delta) and CPM-NLS2 (C05,
    /// none) through its API: at the end of the case list, from zero ("NONE"), the model's first modal case, the
    /// displacement monitored at the highest joint (ETABS took joint 527 of the run copy, the highest), P-Delta (256) or
    /// none (0), and every other value ETABS's default.</summary>
    public void AddNonlinearStaticCase(string name, IReadOnlyList<(string Pattern, double Scale)> loads, bool pDelta)
    {
        // One without loads, which only keeps the state it starts from, is a case to ETABS too (2026-12-31).
        var (_, c) = NewCase(name, NonlinearStaticType, loads.Select(l => (1, PatternIndex(l.Pattern), 0, l.Scale)).ToList());
        c[CaseInitial].Number = 0;
        // SAFE's own nonlinear static cases on a model with no modal case hold 0 there (Case-1 to Case-3 of Ahmed's SAFE 22.7
        // project files, pc-captures/safe-samples/fdb-v23.01): a SAFE file takes the same (Ahmed 2026-12-17).
        c[CaseModal].Number = Model.File.Program.StartsWith("SAFE", StringComparison.Ordinal)
            ? List(LoadsSection, LoadCaseList, "load cases").FindIndex(x => x.Field("Type")!.Number is EigenType or RitzType) + 1
            : ModalCaseIndex();
        var joints = List(ObjectsSection, JointList, "joints");
        if (joints.Count == 0) throw NoTemplate("a joint to monitor");
        var highest = 0;
        for (var i = 1; i < joints.Count; i++) if (joints[i].Items![JZ].Double > joints[highest].Items![JZ].Double) highest = i;
        var control = c[20].Items is [{ Class: "ControlDisplacement" } d, ..] ? d : throw NoTemplate("a load case's monitored displacement");
        control.Field("Point")!.Number = highest + 1;
        var nonlinearity = c[30].Class == "Nonlinearity" ? c[30] : throw NoTemplate("a load case's geometric nonlinearity");
        nonlinearity.Field("Type")!.Number = pDelta ? PDeltaNonlinearity : 0;
        if (loads.Count > 0) SetCaseKind(c, loads[0].Pattern);
        else if (c.Count > 46 && c[46].Field("CaseKind") is { } kind) kind.Number = NoPatternCaseKind;
        Changed();
    }

    /// <summary>Adds a Prestress-Final load pattern (file type 32), as ETABS 23.2 saved CPM-PTF (request 12, H00): a pattern
    /// like any other, its own linear static case with field 7 set to 1.</summary>
    public void AddPrestressFinalPattern(string name, double selfWeight)
    {
        AddLoadPattern(name, PrestressFinalPattern, selfWeight);
        List(LoadsSection, LoadCaseList, "load cases")[^1].Items![7].Number = 1;
        Changed();
    }

    public const int PrestressFinalPattern = 32;

    /// <summary>Adds a combination of load cases and other combinations, linear add or envelope, as ETABS 23.2 saved them
    /// through its API on the run copy (request 13): K01/K02 cases only (fields 36 1, 37 3, 42 1), K03 an envelope of two
    /// combinations (type 1; 36 0, 40 1, 42 0), K04 a linear add of a combination and a case (42 0). A load is kind 0 (a
    /// case: 0, place, -1, 0, 0) or 1 (a combination: 1, place, -1, 1, -1), its place from 1 in its list, then its scale.</summary>
    public void AddCombination(string name, IReadOnlyList<(string Name, bool Combo, double Scale)> loads, bool envelope) =>
        AddCombination(name, loads, envelope ? EnvelopeCombo : LinearAddCombo);

    /// <summary>
    /// Adds a Modal - Eigen case to SAFE 20.1's own file, as SAFE 20.1 saved its own (LoadCases.ModalEigen.SetCase on
    /// safe20-RC-PN-asis, Ehab's PC, 2026-12-14): the record is the file's Modal - Eigen case (type 6) with a new name and
    /// GUID, field 8 (initial conditions) 0, field 16 0, its run state and fields 54 and 55 0, and its place as the case
    /// index; its solution control (modes) the same. Only the modes the file's case has are written; others are refused.
    /// </summary>
    public void AddModalEigenCase(string name, int maxModes, int minModes, bool preset = false)
    {
        // ETABS 23.2's own file: as its FS02 save (EdbEdits.CaseKinds.cs).
        if (!IsSafe20) { AddEtabsModalEigenCase(name, maxModes, minModes, preset); return; }
        if (maxModes < 1 || minModes < 1 || minModes > maxModes) throw Refused($"a Modal - Eigen case of {maxModes} to {minModes} modes");
        var cases = List(LoadsSection, LoadCaseList, "load cases");
        Unique(cases, 0, name, "load case");
        var template = cases.FirstOrDefault(c => Is(c, "LoadCase", 13) && c.Field("Type")!.Number == 6) ?? throw NoTemplate("a Modal - Eigen case");
        if (template.Items!.FirstOrDefault(v => v.Class == "SolutionControl")?.Items is not { Count: > 1 })
            throw NoTemplate("a Modal - Eigen case's number of modes");
        var loadCase = template.Clone();
        var c = loadCase.Items!;
        // The modes: the maximum and minimum number in the first two fields of its solution control, where SAFE 20.1's own
        // case keeps its 12 and 1 and the reader takes them (MAXMODES, MINMODES). Another number is written there, derived
        // from that record and proven by the read-back of the whole file (min_modes refused on Ehab's RC-PN, every-option
        // test, Ahmed 2026-12-17).
        var modes = c.First(v => v.Class == "SolutionControl").Items!;
        modes[0].Number = maxModes;
        modes[1].Number = minModes;
        SetText(c[0], name);
        SetText(c[1], Guid.NewGuid().ToString("D"));
        // Initial conditions: 0 (NONE) as SAFE 20.1's API case, -1 (PRESET) as the file's own Modal case keeps it.
        c[8].Number = preset ? -1 : 0;
        if (!preset) SetDouble(c[16], 0);
        loadCase.Field("RunState")!.Number = 0;
        c[54].Number = 0;
        c[55].Number = 0;
        loadCase.Field("CaseIndex")!.Number = cases.Count;
        cases.Add(loadCase);
        Changed();
    }

    /// <summary>The combination types as the file keeps them (Combo field 4): SAFE 20.1's own saves of one combination of
    /// each type through its API (RespCombo.Add 0 to 3, Ehab's PC, 2026-12-14) read 0 Linear Add, 1 Envelope, 2 Absolute
    /// Add, 3 SRSS, and differ from the linear add in that field only.</summary>
    public const int LinearAddCombo = 0, EnvelopeCombo = 1, AbsoluteAddCombo = 2, SrssCombo = 3, RangeAddCombo = 4;

    /// <summary>A combination of the given type (<see cref="LinearAddCombo"/> to <see cref="SrssCombo"/>). Absolute add and
    /// SRSS keep the type as SAFE 20.1 saved it, range add the next one (RespCombo.Add 0 to 4), as ETABS 23.2 saved
    /// one of each (GP1, 2026-12-23).</summary>
    public void AddCombination(string name, IReadOnlyList<(string Name, bool Combo, double Scale)> loads, int type)
    {
        var envelope = type == EnvelopeCombo;
        if (loads.Count == 0) throw Refused("a combination of nothing");
        var loadCases = List(LoadsSection, LoadCaseList, "load cases");
        var first = loads.FirstOrDefault(l => !l.Combo).Name;
        // The writer's own combination of cases (K01's record) is the start; its loads are then made again.
        AddCombination(name, [(first ?? loadCases.First(c => !c.Items![0].Text.StartsWith('~')).Items![0].Text, 1)]);
        var items = Model.Section(LoadsSection).Items!;
        var combos = items[ComboList].Items!;
        var f = combos[^1].Items!;
        var template = f[6].Items![0];
        f[4].Number = envelope ? 1 : 0;
        f[5].Number = loads.Count;
        f[6].Items = loads.Select(l =>
        {
            var load = template.Clone();
            var place = (l.Combo ? combos.FindIndex(c => c.Items![0].Text == l.Name) : loadCases.FindIndex(c => c.Items![0].Text == l.Name)) + 1;
            if (place <= 0) throw new InvalidDataException($"The model has no {(l.Combo ? "combination" : "load case")} {l.Name}.");
            load.Items![0].Number = l.Combo ? 1 : 0;
            load.Items[1].Number = place;
            load.Items[3].Number = l.Combo ? 1 : 0;
            load.Items[4].Number = l.Combo ? -1 : 0;
            SetDouble(load.Items[8], l.Scale);
            return load;
        }).ToList();
        if (combos[^1].Format == 8)
        {
            // SAFE 20.1's format 8: its own saves of each type (RespCombo.Add 0 to 3) differ from its linear add (CPM-C1,
            // 2026-12-06) in the type only. A combination in it is a load of kind 1 (1, place, -1, 1, -1) as both SAFE
            // 23.01's own files (TEMP, an envelope of 4 combinations, Model-A 061530) and ETABS 23.2's K03/K04 keep it;
            // no SAFE 20.1 save shows one, so it is derived (Ehab 2026-12-07) and the save reads the file back whole.
            // Range add is the next type, as ETABS keeps it (GP RANGE); no SAFE save shows one.
            if (type is < LinearAddCombo or > RangeAddCombo) throw Refused($"a combination of type {type}");
            f[4].Number = type;
            Changed();
            return;
        }
        if (type is < LinearAddCombo or > RangeAddCombo) throw Refused($"a combination of type {type}");
        // ETABS 23.2's own absolute add, SRSS and range add (GP ABS, GP SRSS, GP RANGE; tonight/results/GAPS/GP1, 2026-12-23):
        // types 2, 3 and 4, with 40 and 42 as an envelope has them and 36 as a linear add.
        f[4].Number = type;
        f[36].Number = envelope ? 0 : 1;
        f[40].Number = type != LinearAddCombo ? 1 : 0;
        f[42].Number = loads.Any(l => l.Combo) || type != LinearAddCombo ? 0 : 1;
        Changed();
    }

    /// <summary>A combination the file has given another type or other loads (Modify/Show Combo): one made anew, of which only the
    /// type, the loads and the flags that follow them go into the old record, so its place, GUID, notes and design choices stay
    /// (2026-12-23: every such change was refused).</summary>
    public void ChangeCombination(string name, IReadOnlyList<(string Name, bool Combo, double Scale)> loads, int type)
    {
        var combos = Model.Section(LoadsSection).Items![ComboList].Items ?? throw NoTemplate("the combination list");
        var old = combos.Find(c => c.Items![0].Text == name) ?? throw new InvalidDataException($"The model has no combination {name}.");
        // One that takes this one in, itself or through others, cannot be taken in by it.
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var look = new Queue<string>(loads.Where(l => l.Combo).Select(l => l.Name));
        while (look.TryDequeue(out var inner))
        {
            if (inner == name) throw Refused($"combination {name}, which would take itself in");
            if (seen.Add(inner) && combos.Find(c => c.Items![0].Text == inner)?.Items![6].Items is { } its)
                foreach (var l in its.Where(l => l.Items![0].Number == 1 && l.Items[1].Number > 0 && l.Items[1].Number <= combos.Count)) look.Enqueue(combos[(int)l.Items![1].Number - 1].Items![0].Text);
        }
        AddCombination(Passing(name), loads, type);
        var made = combos[^1];
        combos.RemoveAt(combos.Count - 1);
        // The flags after the loads follow the type and whether other combinations are among them; the same kind of combination with
        // other factors or cases keeps its own (Model-A's strength and service combinations differ in 36, 2026-12-23).
        bool Takes(Value c) => c.Items![6].Items?.Any(l => l.Items![0].Number == 1) == true;
        var flags = old.Format != 8 && (old.Items![4].Number != type || Takes(old) != Takes(made));
        foreach (var k in flags ? new[] { 4, 5, 6, 36, 40, 42 } : [4, 5, 6]) old.Items![k] = made.Items![k];
        Changed();
    }

    /// <summary>Before the deletes of the same save: takes the load cases and combinations that go out of a combination that stays and is changed after.</summary>
    public void FreeCombination(string name, IReadOnlyCollection<(string Name, bool Combo)> gone)
    {
        var items = Model.Section(LoadsSection).Items!;
        var (combos, cases) = (items[ComboList].Items!, List(LoadsSection, LoadCaseList, "load cases"));
        var record = combos.Find(c => c.Items![0].Text == name) ?? throw new InvalidDataException($"The model has no combination {name}.");
        record.Items![6].Items!.RemoveAll(l => (l.Items![0].Number == 1 ? combos : cases) is var of && l.Items[1].Number is > 0 and var at && at <= of.Count && gone.Contains((of[(int)at - 1].Items![0].Text, l.Items[0].Number == 1)));
        record.Items[5].Number = record.Items[6].Items!.Count;
        Changed();
    }

    /// <summary>A combination's notes (Modify/Show Notes): field 2, as ETABS 23.2 saved CPM-CMBN's (request 13, K05).</summary>
    public void SetCombinationNotes(string name, string? notes)
    {
        var combo = Model.Section(LoadsSection).Items![ComboList].Items?.FirstOrDefault(c => c.Items![0].Text == name) ?? throw new InvalidDataException($"The model has no combination {name}.");
        SetText(combo.Items![2], notes ?? "");
        Changed();
    }

    /// <summary>A default design combination (Is Auto Yes): field 48 = 1, as ETABS 23.2 saved DConS99 (request 13, K06). SAFE 20.1's
    /// record (format 8) has the same fields from its yes/no's on five places later.</summary>
    public void SetCombinationAuto(string name, bool auto)
    {
        var combo = Model.Section(LoadsSection).Items![ComboList].Items?.FirstOrDefault(c => c.Items![0].Text == name) ?? throw new InvalidDataException($"The model has no combination {name}.");
        combo.Items![EdbModel.ComboAuto(combo)].Number = auto ? 1 : 0;
        Changed();
    }

    /// <summary>Define > Load Combinations > Convert Combos to Nonlinear Cases, as ETABS 23.2 did it on CPM-CNV (request 12,
    /// N01): a nonlinear static case of the combination's patterns with P-Delta, from unstressed (-1) and on no modal
    /// case (0), at the end of the list; the combination then takes that case alone, scale 1 (field 37 then 1, not 3).</summary>
    public void ConvertComboToNonlinear(string combo, string name, IReadOnlyList<(string Pattern, double Scale)> loads)
    {
        var items = Model.Section(LoadsSection).Items!;
        var record = items.Count > ComboList ? items[ComboList].Items?.FirstOrDefault(c => c.Items?[0].Text == combo) : null;
        if (record is null) throw new InvalidDataException($"The model has no combination {combo}.");
        if (record.Items![6].Items is not [{ } first, ..]) throw NoTemplate($"a load of combination {combo}");
        AddNonlinearStaticCase(name, loads, pDelta: true);
        var cases = List(LoadsSection, LoadCaseList, "load cases");
        var c = cases[^1].Items!;
        c[CaseInitial].Number = -1;
        c[CaseModal].Number = 0;
        var load = first.Clone();
        load.Items![1].Number = cases.Count;
        SetDouble(load.Items[8], 1);
        record.Items[5].Number = 1;
        record.Items[6].Items = [load];
        record.Items[37].Number = 1;
        Changed();
    }

    /// <summary>Adds a hyperstatic case of a linear static case, as ETABS 23.2 saved CPM-PTF-HP on CPM-PTF (request 12, H01).</summary>
    public void AddHyperstaticCase(string name, string baseCase, double scale = 1, bool restraints = false)
    {
        var cases = List(LoadsSection, LoadCaseList, "load cases");
        var at = cases.FindIndex(c => c.Items![0].Text == baseCase);
        if (at < 0) throw new InvalidDataException($"The model has no load case {baseCase}.");
        var (_, c) = NewCase(name, HyperstaticType, []);
        // No loads (the list itself absent), the base case's place from 1 in field 10, scale 1 and "Springs" as ETABS's
        // defaults (fields 12 and 11 of the template), case kind 34; ETABS marks the base case's RunState 10002.
        c[18].Items = null;
        c[CaseInitial].Number = 0;
        c[10].Number = at + 1;
        // On Restraints: 1 in field 11 (SAFE 20.1's case-hyper-restraints.FDB).
        c[11].Number = restraints ? 1 : 0;
        if (restraints)
        {
            if (!IsSafe20 && !IsSafe227) throw Refused("a hyperstatic case on restraints; ETABS's saves show springs"); // ETABS itself
            NotProvenIn227($"hyperstatic case {name} on restraints");
        }
        // Field 12 holds 1 in every hyperstatic case saved, each of scale 1: taken as the scale, which no save shows changed.
        if (scale != 1)
        {
            if (!IsSafe20 && !IsSafe227) throw Refused($"a hyperstatic case of scale {N(scale)}; ETABS's saves show 1"); // ETABS itself
            SetDouble(c[12], scale);
            NotProvenIn227($"hyperstatic case {name} with scale {N(scale)}");
        }
        c[46].Field("CaseKind")!.Number = HyperstaticCaseKind;
        // SAFE 20.1 leaves field 16 at 0 on a case it has not saved before (its API save case-hyper.FDB) and turns it to 1 at
        // the next save (safe20-not-proven-saved.FDB, Ehab 2026-12-23).
        // SAFE 20.1 left its base case's RunState at 0 there.
        if (IsSafe20) c[16].Bytes = new byte[8];
        else cases[at].Field("RunState")!.Number = 10002;
        Changed();
    }

    /// <summary>Adds a buckling case of load patterns, as ETABS 23.2 saved CPM-BUCK (C02): the number of modes in field 7 of
    /// its solution control (6 by default), the rest ETABS's defaults (eigen tolerance 1E-09).</summary>
    public void AddBucklingCase(string name, IReadOnlyList<(string Pattern, double Scale)> loads, int modes)
    {
        if (loads.Count == 0) throw Refused("a buckling case with no loads");
        if (modes < 1) throw Refused($"{modes} buckling modes");
        var (_, c) = NewCase(name, BucklingType, loads.Select(l => (1, PatternIndex(l.Pattern), 0, l.Scale)).ToList());
        Control(c).Items![7].Number = modes;
        SetCaseKind(c, loads[0].Pattern);
        Changed();
    }

    /// <summary>Adds a response spectrum case of accelerations (U1, U2, U3) on spectrum functions, as ETABS 23.2 saved
    /// CPM-RSX (C03) through its API: the model's first modal case, the eccentricity ratio from byte 4 of field 47, and
    /// CQC, SRSS and 5 % damping as ETABS gives a new case; another damping goes where the series 3 save put it (177b).</summary>
    public void AddSpectrumCase(string name, IReadOnlyList<(string Direction, string Function, double Scale)> loads, double eccentricity, double damping)
    {
        if (loads.Count == 0) throw Refused("a response spectrum case with no loads");
        var (record, c) = NewCase(name, ResponseSpectrumType, loads.Select(l => (2, Direction(l.Direction), FunctionIndex(l.Function, SpectrumType), l.Scale)).ToList());
        c[CaseInitial].Number = 0;
        c[CaseModal].Number = ModalCaseIndex();
        c[46].Field("CaseKind")!.Number = CaseKindPatternAccel;
        // The case copied may be a model's own with another way of combining (CQC3 in an ETABS 22.0 verification model, 2027-01-02).
        if (c[20].Items is [{ Class: "ControlDisplacement", Items: { } applied }, ..]) applied[ApplicationModes].Number = applied[ApplicationDirections].Number = 1;
        var bytes = Doubles(eccentricity);
        Across(c, CaseEccentricity, 4, bytes);
        if (damping != Damping(record)) SetCaseModalDamping(name, damping);
        Changed();
    }

    /// <summary>Adds a linear modal time history case of accelerations on time history functions, as ETABS 23.2 saved
    /// CPM-THX (C04): the model's first modal case, the number of output steps in field 8 and the step size in field 9 of
    /// its solution control (100 and 0.1 by default), 5 % damping.</summary>
    public void AddModalHistoryCase(string name, IReadOnlyList<(string Direction, string Function, double Scale)> loads, int steps, double stepSize)
    {
        if (loads.Count == 0) throw Refused("a time history case with no loads");
        if (steps < 1 || stepSize <= 0) throw Refused("a time history of no steps or no step size");
        var (_, c) = NewCase(name, LinearModalHistoryType, loads.Select(l => (2, Direction(l.Direction), FunctionIndex(l.Function, TimeHistoryType), l.Scale)).ToList());
        c[CaseModal].Number = ModalCaseIndex();
        c[46].Field("CaseKind")!.Number = CaseKindPatternAccel;
        var control = Control(c);
        control.Items![8].Number = steps;
        SetDouble(control.Items[9], stepSize);
        Changed();
    }

    /// <summary>The damping ratio a new case has (field 2 of its hysteretic damping: 0.05 in every case ETABS 23.2 made).</summary>
    // A spectrum case's constant modal damping (field 25, what SetCaseModalDamping sets; RSX of edits3/179).
    static double Damping(Value record) => BitConverter.ToDouble(record.Items![25].Bytes);

    /// <summary>A new case at the end of the list, copied from a linear static case of one load as AddLinearStaticCase does,
    /// with its type and loads (load type 1 a pattern, 2 an acceleration with its function), not run, and the next index.</summary>
    (Value Record, List<Value> Items) NewCase(string name, int type, IReadOnlyList<(int Type, int Name, int Function, double Scale)> loads)
    {
        var cases = List(LoadsSection, LoadCaseList, "load cases");
        Unique(cases, 0, name, "load case");
        var template = cases.LastOrDefault(c => Is(c, "LoadCase", 13) && c.Field("Type")!.Number == 1 && c.Items![18].Items is [{ Class: "LoadAssignment", Format: 2 }]
                && c.Items[29].Class == "SolutionControl" && c.Items[46].Class == "HystereticDamping" && !c.Items[0].Text.StartsWith('~'))
            ?? throw NoTemplate("a linear static load case with one load");
        var record = Fresh(template);
        var c = record.Items!;
        SetText(c[0], name);
        SetText(c[4], "");
        c[5].Number = type;
        c[7].Number = 0;
        c[8].Number = -1;
        record.Field("NLoads")!.Number = loads.Count;
        var one = c[18].Items![0];
        c[18].Items = loads.Select(l =>
        {
            var load = one.Clone();
            load.Field("LoadType")!.Number = l.Type;
            load.Field("LoadName")!.Number = l.Name;
            load.Items![5].Number = l.Function;
            SetDouble(load.Items[18], l.Scale);
            return load;
        }).ToList();
        record.Field("RunState")!.Number = 0;
        c[53].Number = 0;
        c[54].Number = 0;
        record.Field("CaseIndex")!.Number = cases.Count;
        cases.Add(record);
        return (record, c);
    }

    static Value Control(List<Value> c) => c[29].Class == "SolutionControl" && c[29].Items is { Count: > 9 } ? c[29] : throw NoTemplate("a load case's solution control");

    /// <summary>A case's design kind as ETABS gave it: the type of its first load pattern (Dead 1 for CPM-NLS's Dead and
    /// Live, CPM-NLS2's and CPM-BUCK's Dead; a linear static Live case has 3).</summary>
    /// <summary>The load cases set not to run (Analyze > Set Load Cases to Run): field 58 of the case record is 1 for a case
    /// that runs and 0 for one that does not (ETABS 23.2's run-flags R00 to R02, 2026-12-06).</summary>
    public static HashSet<string> CasesNotRun(ProgramModel model) =>
        (model.Section(LoadsSection).Items?[LoadCaseList].Items ?? []).Where(c => c.Items is { Count: > 58 } f && f[58].Number == 0)
            .Select(c => c.Field("Name")?.Text ?? "").Where(n => n.Length > 0).ToHashSet(StringComparer.Ordinal);

    /// <summary>Sets whether a load case runs, as ETABS 23.2's SetRunCaseFlag saved it (run-flags R01, R02): field 58 is 1 or 0,
    /// and a case whose kind (46.8) the program had not filled yet gets its first load pattern's type (Dead 0 to 1 in R01,
    /// kept when it runs again in R02).</summary>
    public void SetRunCase(string name, bool run, string? firstPattern)
    {
        var c = List(LoadsSection, LoadCaseList, "load cases").Find(x => x.Field("Name")?.Text == name)?.Items
            ?? throw new InvalidDataException($"The model has no load case {name}.");
        if (c.Count <= 58 || c[58].Kind != Kind.Int32) throw Refused($"the run flag of load case {name}, whose record has no field 58");
        c[58].Number = run ? 1 : 0;
        if (c[46].Field("CaseKind") is { Number: 0 } && firstPattern is not null) SetCaseKind(c, firstPattern);
        Changed();
    }

    void SetCaseKind(List<Value> c, string firstPattern)
    {
        var pattern = List(LoadsSection, LoadPatternList, "load patterns")[PatternIndex(firstPattern) - 1];
        c[46].Field("CaseKind")!.Number = pattern.Field("Type")!.Number;
    }

    int ModalCaseIndex()
    {
        var index = List(LoadsSection, LoadCaseList, "load cases").FindIndex(c => c.Field("Type")!.Number is EigenType or RitzType) + 1;
        return index > 0 ? index : throw Refused("a case that needs a modal case, in a model with none");
    }

    int FunctionIndex(string function, int type)
    {
        var functions = Model.Section(LoadsSection).Items![FunctionList].Items ?? throw NoTemplate("the function list");
        var index = functions.FindIndex(f => f.Field("Name")?.Text == function);
        if (index < 0) throw new InvalidDataException($"The model has no function {function}.");
        if (functions[index].Field("FuncType")!.Number != type) throw Refused($"function {function} in a case that needs a {(type == SpectrumType ? "response spectrum" : "time history")}");
        return index + 1;
    }

    static int Direction(string direction) => direction.ToUpperInvariant() switch
    {
        "U1" or "UX" => 1, "U2" or "UY" => 2, "U3" or "UZ" => 3,
        _ => throw Refused($"an acceleration in {direction}"),
    };
}
