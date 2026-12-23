using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Design > Steel Connection Design > Preferences, written into section 10's AutoDeskModel (EdbEdits.Connection.cs says
/// where each row is kept and what shows it). Beam-Beam Partial Depth's bolt spacing is proven by a save (U2), and the
/// design code and the schedule's Horizontal depth by ETABS reading and keeping ours (NP02, 2026-12-23); the others
/// are found from the record's own names and the defaults of 135 files in inches, mm and m against the form's pictures, so
/// their steps say "not proven" (Ahmed 2026-12-23). A row whose place no file shows is named, never guessed.
/// </summary>
public static partial class EdbSave
{
    const string ConnectionKept = "model|STEEL CONNECTION PREFERENCES";

    /// <summary>The connection rows the Engine set or changed: group, item, value (inches, as the Engine's form keeps them).</summary>
    static List<(string Group, string Item, string Value)> ConnectionChanges(StructuralModel was, StructuralModel now)
    {
        static Dictionary<(string, string), string> Map(StructuralModel m) => (m.Kept?.GetValueOrDefault(ConnectionKept) ?? [])
            .GroupBy(r => (r.GetValueOrDefault("Group") ?? "", r.GetValueOrDefault("Item") ?? "")).ToDictionary(g => g.Key, g => g.Last().GetValueOrDefault("Value") ?? "");
        var (a, b) = (Map(was), Map(now));
        return [.. b.Where(kv => a.GetValueOrDefault(kv.Key) != kv.Value).Select(kv => (kv.Key.Item1, kv.Key.Item2, kv.Value))];
    }

    /// <summary>The rows the Engine keeps that the file holds already, as after a save: they are no change, so they are not
    /// written and named again at every later save.</summary>
    static void ConnectionHeld(ProgramFile file, StructuralModel before, StructuralModel target)
    {
        if (target.Kept?.GetValueOrDefault(ConnectionKept) is not { Count: > 0 } rows || file.Program.StartsWith("SAFE", StringComparison.Ordinal)
            || ModelUnits.LengthM(target.Units.Length) is not { } m || !(m > 0)) return;
        var opened = ProgramModel.Open(file);
        var held = rows.Where(r => EdbEdits.ConnectionHolds(opened, r.GetValueOrDefault("Group") ?? "", r.GetValueOrDefault("Item") ?? "", r.GetValueOrDefault("Value") ?? "", m)).ToList();
        if (held.Count > 0) (before.Kept ??= new(StringComparer.OrdinalIgnoreCase))[ConnectionKept] = held;
    }

    /// <summary>The changed rows the file has no known place for, as the form names them.</summary>
    static List<string> ConnectionUnwritten(StructuralModel was, StructuralModel now) =>
        [.. ConnectionChanges(was, now).Where(c => !EdbEdits.ConnectionKnown(c.Group, c.Item, c.Value)).Select(c => $"{c.Group} {c.Item} \"{c.Value}\"".Trim())];

    static void ConnectionPlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do)
    {
        if (ModelUnits.LengthM(now.Units.Length) is not { } m || !(m > 0)) return;
        foreach (var (group, item, value) in ConnectionChanges(was, now))
        {
            if (!EdbEdits.ConnectionKnown(group, item, value)) continue;
            var proven = group == "Beam-Beam|Partial Depth" && item == "Bolt Spacing, S" || group.Length == 0 || group == "Schedule" && item == "Horizontal"; // the last two: NP02
            Do($"steel connection preferences: {group} {item} {value}{(proven ? "" : NotProvenMark)}", e => e.SetConnectionPreference(group, item, value, m));
        }
    }
}
