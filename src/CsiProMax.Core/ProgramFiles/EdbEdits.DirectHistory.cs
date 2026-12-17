using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A Linear Direct Integration History case of accelerations (the every-option rerun of 2026-12-16: define_load_case
/// loads[].arrival was refused, "Linear Direct History case CPM-THC is not written into the .EDB by the Engine yet").
/// Learnt from ETABS 23.2's own save W05 (FINALSAVES2, 2026-12-17): 00-base with Define > Load Cases > Add, Linear Direct
/// Integration History CPM-THC, Acceleration U1 on RampTH, scale 1, time factor 1, arrival 0.5, 20 steps of 0.01, the
/// default damping and HHT. Its record differs from the linear modal history case the writer makes (C04) only in the
/// type (9 to 11), the design name (the case's own name, as the form gives every case), field 10 (1), field 21 (0) and
/// each load's arrival time, a double in field 19 of its load entry.
/// </summary>
public sealed partial class EdbEdits
{
    const int LinearDirectHistoryType = 11, LoadArrival = 19;

    /// <summary>Adds a linear direct integration history case of accelerations on time history functions, each with its
    /// arrival time, as ETABS 23.2 saved CPM-THC (W05): the number of steps and the step size as a modal history keeps
    /// them, 5 % damping.</summary>
    public void AddDirectHistoryCase(string name, IReadOnlyList<(string Direction, string Function, double Scale, double Arrival)> loads, int steps, double stepSize)
    {
        if (loads.Any(l => l.Arrival < 0)) throw Refused("a time history load arriving before time 0");
        AddModalHistoryCase(name, loads.Select(l => (l.Direction, l.Function, l.Scale)).ToList(), steps, stepSize);
        var c = List(LoadsSection, LoadCaseList, "load cases")[^1].Items!;
        c[5].Number = LinearDirectHistoryType;
        SetText(c[4], name);
        c[10].Number = 1;
        c[21].Number = 0;
        var assigned = c[18].Items!;
        for (var i = 0; i < loads.Count; i++) SetDouble(assigned[i].Items![LoadArrival], loads[i].Arrival);
        Changed();
    }
}
