using CsiProMax.CsiTables;
using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

public static partial class SdbSave
{
    static readonly (string Field, string Record, string Prefix)[] DesignCodeFields =
    [
        ("SteelCode", "SteelPreferences", "PREFERENCES - STEEL DESIGN - "), ("ConcCode", "ConcretePreferences", "PREFERENCES - CONCRETE DESIGN - "),
        ("AlumCode", "AluminumPreferences", "PREFERENCES - ALUMINUM DESIGN - "), ("ColdCode", "ColdFormedPreferences", "PREFERENCES - COLD FORMED DESIGN - "),
        ("ConcSCode", "ConcreteShellPreferences", "PREFERENCES - CONCRETE SHELL DESIGN - "),
    ];

    /// <summary>A design code the Engine changed. The rest of the save goes on from the file with that code in it: the old code's
    /// preferences are gone from both sides, and the new code's are what the record then holds, with the Engine's own values
    /// over them (D19011, AISC 360-10 to 360-16 with PatLLF 0.7, was refused as a row not written, 2026-12-23).</summary>
    static List<(string What, Action<SdbEdits> Step)> DesignCodes(ProgramFile file, Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now, List<string> refused)
    {
        var steps = new List<(string, Action<SdbEdits>)>();
        const string control = "PROGRAM CONTROL";
        if (now.GetValueOrDefault(control)?.FirstOrDefault() is not { } want || was.GetValueOrDefault(control)?.FirstOrDefault() is not { } have) return steps;
        foreach (var (field, record, prefix) in DesignCodeFields)
        {
            var (from, to) = (S(have, field), S(want, field));
            if (to.Length == 0 || from.Length == 0 || from == to) continue;
            var what = $"design code {from} -> {to}";
            Action<SdbEdits> step = e => e.SetDesignCode(record, to);
            Dictionary<string, List<Dictionary<string, string>>> changed;
            try
            {
                var trial = ProgramModel.Open(file);
                step(new SdbEdits(trial));
                changed = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(trial.Write())).Text);
            }
            catch (Exception e) when (e is InvalidDataException or InvalidOperationException or NotSupportedException) { refused.Add($"{what}: {e.Message}"); continue; }
            have[field] = to;
            var table = prefix + to.ToUpperInvariant();
            foreach (var side in new[] { was, now })
                foreach (var old in side.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && !k.Equals(table, StringComparison.OrdinalIgnoreCase)).ToList()) side.Remove(old);
            if (changed.GetValueOrDefault(table)?.FirstOrDefault() is { } filed)
            {
                was[table] = [new(filed, StringComparer.OrdinalIgnoreCase)];
                var row = new Dictionary<string, string>(filed, StringComparer.OrdinalIgnoreCase);
                foreach (var (key, value) in now.GetValueOrDefault(table)?.FirstOrDefault() ?? []) if (value.Length > 0) row[key] = value;
                now[table] = [row];
            }
            steps.Add((what, step));
        }
        return steps;
    }
}
