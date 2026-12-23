using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The response spectrum, time history and buckling cases of ETABS's own file with every value the Engine's Load Case Data
/// has, new or changed (Ahmed 2026-12-23: every change to what the model already has is to be written). Learnt from ETABS
/// 23.2's own saves of the same day (tonight/results/GAPS): GP5 one spectrum case for each modal and directional
/// combination, GP3b a linear modal history at an angle, an arrival time and damping 0.03, the same as Nonlinear Modal
/// (FNA), and a linear and a nonlinear direct integration history.
/// </summary>
public sealed partial class EdbEdits
{
    internal const int NonlinearModalHistoryType = 10, NonlinearDirectHistoryType = 12;
    const int CaseDampingType = 21, ConstantDampingType = 4, ApplicationDirections = 7, ApplicationModes = 9;

    /// <summary>The time history types by the Engine's names.</summary>
    internal static readonly IReadOnlyDictionary<string, int> HistoryTypes = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["Linear Modal History"] = LinearModalHistoryType, ["Nonlinear Modal History (FNA)"] = NonlinearModalHistoryType,
        ["Linear Direct History"] = LinearDirectHistoryType, ["Nonlinear Direct History"] = NonlinearDirectHistoryType,
    };

    /// <summary>A new response spectrum or time history case with everything <paramref name="d"/> says: the record the writer
    /// makes for a plain one, then its loads, modal case, combinations, damping and nonlinearity.</summary>
    public void AddDynamicCase(string name, CaseDef d)
    {
        if (d.Loads.Count == 0) throw Refused($"{d.Type} case {name} with no loads");
        var function = d.Loads[0].Function ?? "";
        if (d.Type == "Response Spectrum") AddSpectrumCase(name, [("U1", function, 1)], d.Eccentricity, d.Damping);
        else
        {
            var type = HistoryTypes.TryGetValue(d.Type, out var t) ? t : throw Refused($"{d.Type} case {name}");
            if (type is LinearModalHistoryType or NonlinearModalHistoryType) AddModalHistoryCase(name, [("U1", function, 1)], d.Steps, d.StepSize);
            else AddDirectHistoryCase(name, [("U1", function, 1, 0)], d.Steps, d.StepSize);
            var (record, c) = KeptCase(name);
            record.Field("Type")!.Number = type;
            // A nonlinear history starts from zero with 0 there, a linear one with -1; a direct one names no modal case (GP3b).
            if (type is NonlinearModalHistoryType or NonlinearDirectHistoryType) c[CaseInitial].Number = 0;
            if (type == NonlinearDirectHistoryType) c[CaseModal].Number = 0;
        }
        SetDynamicCase(name, null, d);
    }

    /// <summary>Sets on a response spectrum or time history case what <paramref name="d"/> says otherwise than
    /// <paramref name="was"/> (null: all of it). What neither says stays as the program left it.</summary>
    public void SetDynamicCase(string name, CaseDef? was, CaseDef d)
    {
        var (record, c) = KeptCase(name);
        var spectrum = d.Type == "Response Spectrum";
        var onModes = spectrum || d.Type is "Linear Modal History" or "Nonlinear Modal History (FNA)";
        if (was is null || !was.Loads.SequenceEqual(d.Loads)) SetDynamicLoads(name, d.Loads, spectrum ? SpectrumType : TimeHistoryType);
        if (onModes && was?.ModalCase != d.ModalCase) c[CaseModal].Number = ModalCaseIndex(d.ModalCase);
        if (spectrum)
        {
            // How it is combined stands in the case's application block: the modes in field 9, the directions in field 7, from
            // 1 in the order of the program's own lists (GP5: SRSS 2, ABS 3, GMC 4, 10 Percent 5, Double Sum 6; ABS 2, CQC3 3).
            var applied = c[20].Items is [{ Class: "ControlDisplacement" } a, ..] ? a.Items! : throw NoTemplate($"load case {name}'s combinations");
            if (was?.ModalCombo != d.ModalCombo) applied[ApplicationModes].Number = Place(AnalysisDefs.ModalCombos, d.ModalCombo);
            if (was?.DirCombo != d.DirCombo) applied[ApplicationDirections].Number = Place(AnalysisDefs.DirCombos, d.DirCombo);
            if (was?.Eccentricity != d.Eccentricity) Across(c, CaseEccentricity, 4, Doubles(d.Eccentricity));
        }
        else
        {
            if (d.Steps < 1 || d.StepSize <= 0) throw Refused($"time history case {name} of no steps or no step size");
            var control = Control(c).Items!;
            control[8].Number = d.Steps;
            SetDouble(control[9], d.StepSize);
        }
        if (was?.Damping != d.Damping)
        {
            if (d.Damping is < 0 or >= 1) throw Refused($"a damping ratio of {d.Damping}");
            // A constant ratio for every mode is kind 4 with the ratio in field 25. A direct integration case has none of its
            // own (0 and 0, "None"); one given to it goes to the same two fields, which no save has shown yet.
            c[CaseDampingType].Number = onModes || d.Damping > 0 ? ConstantDampingType : 0;
            SetDouble(c[CaseConstantDamping], d.Damping);
            if (!onModes && d.Damping > 0) NotProvenInEtabs($"constant modal damping on {d.Type} case {name}");
        }
        if (d.Type == "Nonlinear Direct History" && (was?.Geometric ?? "None") != d.Geometric)
        {
            SetCaseGeometric(name, d.Geometric);
            NotProvenInEtabs($"{d.Geometric} on {d.Type} case {name}");
        }
        CaseChanged(record);

        long Place(string[] words, string word) => Array.IndexOf(words, word) is >= 0 and var k ? k + 1 : throw Refused($"load case {name} combined by {word}");
    }

    /// <summary>The loads of a spectrum or time history case, accelerations or load patterns, each on its function. One the
    /// case has already keeps its record. The angle is a double from byte 3 of field 13, the arrival time field 19.</summary>
    void SetDynamicLoads(string name, IReadOnlyList<CaseLoad> loads, int functions)
    {
        if (loads.Count == 0) throw Refused($"load case {name} with no loads");
        var (record, c) = KeptCase(name);
        var had = c[CaseLoads].Items is { Count: > 0 } items ? items : throw NoTemplate($"a load of load case {name}");
        var left = had.ToList();
        c[CaseLoads].Items = loads.Select(l =>
        {
            var accel = l.Kind == "accel";
            var (type, at, function) = (accel ? 2 : 1, accel ? Direction(l.Name) : PatternIndex(l.Name), FunctionIndex(l.Function ?? "", functions));
            var load = left.Find(o => o.Field("LoadType")!.Number == type && o.Field("LoadName")!.Number == at);
            if (load is not null) left.Remove(load);
            else
            {
                load = had[0].Clone();
                load.Field("LoadType")!.Number = type;
                load.Field("LoadName")!.Number = at;
            }
            load.Items![5].Number = function;
            SetDouble(load.Items[18], l.Factor);
            if (l.Arrival < 0) throw Refused("a time history load arriving before time 0");
            if (EdbModel.SpectrumAngle(load) != l.Angle) Across(load.Items, SpectrumAngle, 3, Doubles(l.Angle));
            SetDouble(load.Items[LoadArrival], l.Arrival);
            if (!accel) NotProvenInEtabs($"load pattern {l.Name} on a function in load case {name}");
            return load;
        }).ToList();
        record.Field("NLoads")!.Number = loads.Count;
        CaseChanged(record);
    }

    /// <summary>The number of modes of a buckling case, field 7 of its solution control (C02).</summary>
    public void SetBucklingModes(string name, int modes)
    {
        var (record, c) = KeptCase(name);
        if (record.Field("Type")!.Number != BucklingType || modes < 1) throw Refused($"{modes} buckling modes on load case {name}");
        Control(c).Items![7].Number = modes;
        CaseChanged(record);
    }
}
