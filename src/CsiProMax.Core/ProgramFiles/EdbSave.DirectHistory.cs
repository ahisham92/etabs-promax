using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>A new Linear Direct History case (define_load_case loads[].arrival, every-option rerun 2026-12-16), written as
/// ETABS 23.2 saved CPM-THC (W05, EdbEdits.DirectHistory.cs): accelerations on functions, each with its arrival time,
/// from zero, 5 % damping. Load patterns, angles, another start or damping are not in W05 and stay refused by name.</summary>
public static partial class EdbSave
{
    static void DirectHistoryPlan(StructuralModel now, CaseDef d, int patterns, Action<string, Action<EdbEdits>> Do, Action<string> No)
    {
        var name = d.Name;
        var what = $"{d.Type} case {name}";
        var accels = d.Loads.Where(l => l.Kind == "accel").ToList();
        if (patterns > 0 || accels.Count == 0 || accels.Any(l => l.Angle != 0 || l.Arrival < 0)) { No($"{what} (load patterns or angles)"); return; }
        if (Math.Abs((RowDamping(now, name) ?? d.Damping) - 0.05) > 1e-12) { No($"{what} with damping {RowDamping(now, name) ?? d.Damping}"); return; }
        var loads = accels.Select(l => (l.Name, l.Function ?? "", l.Factor, l.Arrival)).ToList();
        var (steps, size) = (d.Steps, d.StepSize);
        Do($"add linear direct history case {name} ({steps} x {N(size)})", e => e.AddDirectHistoryCase(name, loads, steps, size));
    }
}
