using System.Buffers.Binary;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Functions of a code or a shape, and the load cases the Engine's Define > Load Cases makes beyond linear static
/// (Ahmed 2026-12-05, every Engine button writes the .EDB): each learnt from ETABS 23.2's own one-change saves on
/// Ahmed's run copy (request 10, big-test/etabs-saves/run-copy F01-F08 and C01-C05, README-10.txt).
/// </summary>
public sealed partial class EdbEdits
{
    // ---- functions of a code or a shape ----

    /// <summary>The bytes ETABS 23.2 keeps in field 7 of a response spectrum it made (CPM-URS of F01), and fields 5 to 7
    /// and 10 of a time history it made (every new one of F02, F05-F08; 174 of series 3).</summary>
    static readonly byte[] SpectrumField7 = BitConverter.GetBytes(0x4_0000_0000L);

    /// <summary>The function's code (field 4) as ETABS 23.2 saved each (F03b-F08): spectra 44 ASCE 7-16 and 3 UBC 97;
    /// histories 2 sine, 4 ramp, 6 triangular and 7 user periodic.</summary>
    public const int Asce716 = 44, Ubc97 = 3, Sine = 2, Ramp = 4, Triangular = 6, UserPeriodic = 7;

    /// <summary>Adds an ASCE 7-16 response spectrum function, as ETABS 23.2 saved CPM-ERS-ASCE716 (F03b): the model's user
    /// spectrum record with code 44, Ss, S1, TL, the site class (A 1 to F 6), Fa and Fv, its damping, and no points.
    /// ETABS works Fa and Fv out from the site class (B gave 0.9 and 0.8); they are written as the Engine has them.</summary>
    public void AddAsce716Spectrum(string name, double ss, double s1, double tl, string siteClass, double fa, double fv, double damping)
    {
        var site = Array.IndexOf(["", "A", "B", "C", "D", "E", "F"], siteClass.Trim().ToUpperInvariant());
        if (site <= 0) throw Refused($"site class {siteClass}; ASCE 7-16 has A to F");
        var f = NewCodeFunction(name, SpectrumType, Asce716, damping);
        SetDouble(f.Field("Ss")!, ss); SetDouble(f.Field("S1")!, s1); SetDouble(f.Field("TL")!, tl);
        f.Field("SiteClass")!.Number = site;
        SetDouble(f.Field("Fa")!, fa); SetDouble(f.Field("Fv")!, fv);
        Changed();
    }

    /// <summary>Adds a UBC 97 response spectrum function, as ETABS 23.2 saved CPM-ERS-UBC97 (F04): code 3, Ca from byte 2 of
    /// field 12 and Cv eight bytes on (the fields there do not fall on the record's own boundaries).</summary>
    public void AddUbc97Spectrum(string name, double ca, double cv, double damping)
    {
        var f = NewCodeFunction(name, SpectrumType, Ubc97, damping);
        Across(f.Items!, 12, 2, Doubles(ca, cv));
        Changed();
    }

    /// <summary>Adds a sine time history function, as ETABS 23.2 saved CPM-ETH-SINE (F05): code 2; from byte 1 of field
    /// 143 the period, the steps per cycle and the number of cycles as whole numbers, and the amplitude. ETABS takes 8
    /// steps per cycle at least ("Value cannot be less than 8").</summary>
    public void AddSineHistory(string name, double period, int steps, int cycles, double amplitude)
    {
        if (steps < 8) throw Refused($"a sine of {steps} steps per cycle; ETABS takes 8 at least");
        if (period <= 0 || cycles < 1) throw Refused("a sine of no period or no cycle");
        var f = NewCodeFunction(name, TimeHistoryType, Sine, null);
        Across(f.Items!, 143, 1, [.. Doubles(period), .. Ints(steps, cycles), .. Doubles(amplitude)]);
        Changed();
    }

    /// <summary>Adds a ramp time history function, as ETABS 23.2 saved CPM-ETH-RAMP (F06): code 4; from byte 1 of field 149
    /// the ramp time, the amplitude and the maximum time.</summary>
    public void AddRampHistory(string name, double rampTime, double amplitude, double maxTime)
    {
        if (rampTime <= 0 || maxTime < rampTime) throw Refused("a ramp of no ramp time or a maximum time before its end");
        var f = NewCodeFunction(name, TimeHistoryType, Ramp, null);
        Across(f.Items!, 149, 1, Doubles(rampTime, amplitude, maxTime));
        Changed();
    }

    /// <summary>Adds a triangular time history function, as ETABS 23.2 saved CPM-ETH-TRI (F07): code 6; from byte 5 of
    /// field 155 the period, the number of cycles as a whole number, and the amplitude.</summary>
    public void AddTriangularHistory(string name, double period, int cycles, double amplitude)
    {
        if (period <= 0 || cycles < 1) throw Refused("a triangular history of no period or no cycle");
        var f = NewCodeFunction(name, TimeHistoryType, Triangular, null);
        Across(f.Items!, 155, 5, [.. Doubles(period), .. Ints(cycles), .. Doubles(amplitude)]);
        Changed();
    }

    /// <summary>Adds a user periodic time history function, as ETABS 23.2 saved CPM-ETH-PER (F08): code 7, the number of
    /// cycles as a whole number from byte 1 of field 158, and the points of one cycle.</summary>
    public void AddUserPeriodicHistory(string name, int cycles, IReadOnlyList<(double Time, double Value)> pairs)
    {
        if (cycles < 1) throw Refused("a periodic history of no cycle");
        Rising(pairs.Select(p => p.Time).ToList(), "times");
        var f = NewCodeFunction(name, TimeHistoryType, UserPeriodic, null);
        var template = Model.Section(LoadsSection).Items![FunctionList].Items!.Last(t => t != f && Is(t, "Function", 13) && t.Items![FPairs].Items is { Count: > 0 });
        Pairs(f, template, pairs);
        Across(f.Items!, 158, 1, Ints(cycles));
        Changed();
    }

    /// <summary>A new function of a code: a copy of the model's user function of the same type (a spectrum's damping
    /// given), its code, no points, and the fields ETABS fills in a function it made; added at the end of the list.</summary>
    Value NewCodeFunction(string name, int type, int code, double? damping)
    {
        var functions = Model.Section(LoadsSection).Items![FunctionList].Items ?? throw NoTemplate("the function list");
        if (functions.Any(f => f.Field("Name")?.Text == name)) throw Refused($"a second function named {name}");
        if (damping is < 0 or >= 1) throw Refused($"a damping ratio of {damping}");
        var template = functions.LastOrDefault(f => Is(f, "Function", 13) && f.Field("FuncType")!.Number == type && f.Items![FSpectrumCode].Number == UserSpectrum
            && f.Items[FPairs].Items is { Count: > 0 } list && list.All(p => Is(p, "TimeValuePair", 2)))
            ?? throw NoTemplate($"a user {(type == SpectrumType ? "response spectrum" : "time history")} function of format 13 with its pairs");
        var function = Fresh(template);
        SetText(function.Field("Name")!, name);
        var g = function.Items!;
        g[FSpectrumCode].Number = code;
        function.Field("NPoints")!.Number = 0;
        g[FPairs].Items = null;
        if (type == SpectrumType)
        {
            SetDouble(function.Field("DampRatio")!, damping ?? 0.05);
            g[7].Bytes = (byte[])SpectrumField7.Clone();
        }
        else MadeHistory(g);
        functions.Add(function);
        return function;
    }

    /// <summary>Fields 5 to 7 and 10 of a time history ETABS made (174 of series 3, F05-F08 of request 10).</summary>
    static void MadeHistory(List<Value> g)
    {
        g[5].Bytes = BitConverter.GetBytes(2L);
        g[6].Bytes = BitConverter.GetBytes(1.999159027354973E+37);
        g[7].Bytes = BitConverter.GetBytes(2.649013339E-314);
        g[10].Number = 10;
    }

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
        if (loads.Count == 0) throw Refused("a nonlinear static case with no loads");
        var (_, c) = NewCase(name, NonlinearStaticType, loads.Select(l => (1, PatternIndex(l.Pattern), 0, l.Scale)).ToList());
        c[CaseInitial].Number = 0;
        c[CaseModal].Number = ModalCaseIndex();
        var joints = List(ObjectsSection, JointList, "joints");
        if (joints.Count == 0) throw NoTemplate("a joint to monitor");
        var highest = 0;
        for (var i = 1; i < joints.Count; i++) if (joints[i].Items![JZ].Double > joints[highest].Items![JZ].Double) highest = i;
        var control = c[20].Items is [{ Class: "ControlDisplacement" } d, ..] ? d : throw NoTemplate("a load case's monitored displacement");
        control.Field("Point")!.Number = highest + 1;
        var nonlinearity = c[30].Class == "Nonlinearity" ? c[30] : throw NoTemplate("a load case's geometric nonlinearity");
        nonlinearity.Field("Type")!.Number = pDelta ? PDeltaNonlinearity : 0;
        SetCaseKind(c, loads[0].Pattern);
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
    public void AddCombination(string name, IReadOnlyList<(string Name, bool Combo, double Scale)> loads, bool envelope)
    {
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
        f[36].Number = envelope ? 0 : 1;
        f[40].Number = envelope ? 1 : 0;
        f[42].Number = loads.Any(l => l.Combo) || envelope ? 0 : 1;
        Changed();
    }

    /// <summary>A combination's notes (Modify/Show Notes): field 2, as ETABS 23.2 saved CPM-CMBN's (request 13, K05).</summary>
    public void SetCombinationNotes(string name, string? notes)
    {
        var combo = Model.Section(LoadsSection).Items![ComboList].Items?.FirstOrDefault(c => c.Items![0].Text == name) ?? throw new InvalidDataException($"The model has no combination {name}.");
        SetText(combo.Items![2], notes ?? "");
        Changed();
    }

    /// <summary>A default design combination (Is Auto Yes): field 48 = 1, as ETABS 23.2 saved DConS99 (request 13, K06).</summary>
    public void SetCombinationAuto(string name, bool auto)
    {
        var combo = Model.Section(LoadsSection).Items![ComboList].Items?.FirstOrDefault(c => c.Items![0].Text == name) ?? throw new InvalidDataException($"The model has no combination {name}.");
        combo.Items![48].Number = auto ? 1 : 0;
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
    public void AddHyperstaticCase(string name, string baseCase)
    {
        var cases = List(LoadsSection, LoadCaseList, "load cases");
        var at = cases.FindIndex(c => c.Items![0].Text == baseCase);
        if (at < 0) throw new InvalidDataException($"The model has no load case {baseCase}.");
        var (_, c) = NewCase(name, HyperstaticType, []);
        // No loads (the list itself absent), the base case's place from 1 in field 10, scale 1 and "Springs" as ETABS's
        // defaults (fields 12 and 16 of the template), case kind 34; ETABS marks the base case's RunState 10002.
        c[18].Items = null;
        c[CaseInitial].Number = 0;
        c[10].Number = at + 1;
        c[46].Field("CaseKind")!.Number = HyperstaticCaseKind;
        cases[at].Field("RunState")!.Number = 10002;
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
    static double Damping(Value record) => record.Items![46].Field("DampingRatio")!.Double;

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
