using System.Globalization;
using System.Text.Json.Nodes;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// SAP2000's multi-step static load cases (Ahmed 2026-12-31: every result in seconds, every case, step and combination). One says at which of its
/// steps each load pattern starts and whether it stays on after its own last step; SAP2000 26.3's run RS7 (2027-01-01) has one of four steps and
/// one of two, and every joint, frame, shell, base reaction and section cut made this way is its own.
///
/// The Modeler has no form for such a load case, so it is not among the model's load cases: its rows are kept in the model's definition tables
/// as the file has them, and are read from there.
/// </summary>
internal sealed partial class SolvedResults
{
    private readonly Dictionary<string, List<SdbEdits.StepLoad>> _stepLoads = new(StringComparer.Ordinal);

    /// <summary>The loads of each linear multi-step static case the model's kept tables have, with the steps each acts at.</summary>
    internal static Dictionary<string, List<SdbEdits.StepLoad>> StepLoadsOf(StructuralModel m)
    {
        var made = new Dictionary<string, List<SdbEdits.StepLoad>>(StringComparer.Ordinal);
        if (m.DefinitionTables is not { } tables) return made;
        List<Dictionary<string, string>> Rows(string name) => tables.FirstOrDefault(t => t.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Value ?? [];
        foreach (var r in Rows("Load Case Definitions")) if (r.GetValueOrDefault("Type") == "LinMSStat" && r.GetValueOrDefault("Case") is { Length: > 0 } name) made[name] = [];
        if (made.Count == 0) return made;
        var other = new HashSet<string>(StringComparer.Ordinal);
        foreach (var r in Rows("Case - Multistep Static 1 - Load Assignments"))
        {
            if (!made.TryGetValue(r.GetValueOrDefault("Case") ?? "", out var loads)) continue;
            string S(string field, string without) => r.GetValueOrDefault(field) is { Length: > 0 } v ? v : without;
            if (!S("LoadType", "Load pattern").StartsWith("Load", StringComparison.OrdinalIgnoreCase) || !double.TryParse(S("LoadSF", "1"), NumberStyles.Float, CultureInfo.InvariantCulture, out var factor)
                || !int.TryParse(S("FirstStep", "1"), out var first) || !int.TryParse(S("LastStep", "1"), out var last) || !int.TryParse(S("StartStep", "1"), out var start)) { other.Add(r["Case"]); continue; }
            loads.Add(new(S("LoadName", ""), factor, S("StepRange", "All") != "All", first, last, start, S("Extrapolate", "Last Step")));
        }
        foreach (var name in other) made[name] = []; // a load not known: the case is there, and what it is loaded by is not said
        return made;
    }

    /// <summary>The names of every load case the results can have: the model's, and the multi-step static ones it only keeps.</summary>
    internal static List<string> CasesOf(StructuralModel m) => [.. m.LoadCases.Select(c => c.Name).Concat(StepLoadsOf(m).Keys).Where(n => n.Length > 0).Distinct(StringComparer.Ordinal)];

    /// <summary>
    /// How much of each load pattern acts at a step (counted from 0). A pattern of one step acts at the step it starts at, and after it when its last step
    /// stays on or its steps repeat. A range of its steps that starts past its only one is empty: such a load never acts, but one that stays on or repeats acts from its
    /// start all the same (MR1 to MR8 of RS10, SAP2000 26.3, 2027-01-01: every step of eight load cases). Null for a word not known.
    /// </summary>
    internal static List<(string Pattern, double Factor)>? LoadsAt(IReadOnlyList<SdbEdits.StepLoad> loads, int step)
    {
        if (loads.Count == 0 || loads.Any(l => l.Extrapolate is not ("None" or "Last Step" or "Repeat Range"))) return null;
        return [.. loads.Where(l => l.Extrapolate == "None" ? step + 1 == l.Start && !(l.User && l.First > 1) : step + 1 >= l.Start).Select(l => (l.Pattern, l.Factor))];
    }

    private JsonObject StepLoadsJson() => new(_stepLoads.Select(c => KeyValuePair.Create(c.Key, (JsonNode?)new JsonArray(c.Value.Select(l => (JsonNode)new JsonArray(l.Pattern, l.Factor, l.User, l.First, l.Last, l.Start, l.Extrapolate)).ToArray()))));

    private static Dictionary<string, List<SdbEdits.StepLoad>> StepLoadsFrom(JsonObject? o) => (o ?? []).ToDictionary(c => c.Key, c => c.Value!.AsArray().Select(l =>
        new SdbEdits.StepLoad(l![0]!.GetValue<string>(), l[1]!.GetValue<double>(), l[2]!.GetValue<bool>(), l[3]!.GetValue<int>(), l[4]!.GetValue<int>(), l[5]!.GetValue<int>(), l[6]!.GetValue<string>())).ToList(), StringComparer.Ordinal);
}
