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
    /// over them (Model-B, AISC 360-10 to 360-16 with PatLLF 0.7, was refused as a row not written, 2026-12-23).</summary>
    static List<(string What, Action<SdbEdits> Step)> DesignCodes(ProgramFile file, Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now, List<string> refused)
    {
        var steps = new List<(string, Action<SdbEdits>)>();
        const string control = "PROGRAM CONTROL";
        if (now.GetValueOrDefault(control)?.FirstOrDefault() is not { } want || was.GetValueOrDefault(control)?.FirstOrDefault() is not { } have) return steps;
        foreach (var (field, record, prefix) in DesignCodeFields)
        {
            var (from, to) = (S(have, field), S(want, field));
            if (to.Length == 0 || from.Length == 0 || from == to) continue;
            var kind = SapDesign.Kinds.First(k => k.Record == record).Kind;
            if (SapDesign.TableCode(kind, from).Equals(SapDesign.TableCode(kind, to), StringComparison.OrdinalIgnoreCase)) { want[field] = from; continue; }
            var what = $"design code {from} -> {to}";
            Action<SdbEdits> step = e => e.SetDesignCode(record, to);
            Dictionary<string, List<Dictionary<string, string>>> changed;
            try
            {
                var trial = ProgramModel.Open(file);
                // An analysed model's results go first here too, as in the save itself: without it a new code was refused on every one (DR.sdb, 2026-12-30).
                var tried = new SdbEdits(trial);
                tried.ClearResults();
                step(tried);
                changed = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(trial.Write())).Text);
            }
            catch (Exception e) when (e is InvalidDataException or InvalidOperationException or NotSupportedException) { refused.Add($"{what}: {e.Message}"); continue; }
            have[field] = want[field] = SapDesign.FileCode(kind, to);
            var table = SapDesign.Table('P', kind, to);
            foreach (var side in new[] { was, now })
                foreach (var old in side.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && !k.Equals(table, StringComparison.OrdinalIgnoreCase)).ToList()) side.Remove(old);
            if (changed.GetValueOrDefault(table)?.FirstOrDefault() is { } filed)
            {
                was[table] = [new(filed, StringComparer.OrdinalIgnoreCase)];
                var row = new Dictionary<string, string>(filed, StringComparer.OrdinalIgnoreCase);
                foreach (var (key, value) in now.GetValueOrDefault(table)?.FirstOrDefault() ?? []) if (value.Length > 0) row[key] = value;
                now[table] = [row];
            }
            // The overwrites are the same records under the new code's table, so the old code's table goes from both sides.
            if (SapDesign.Of(prefix + to) is { } design)
            {
                string over = SapDesign.Table('O', design.Kind, design.Code), head = over[..(over.Length - design.Code.Length)];
                var oldNow = now.Where(kv => kv.Key.StartsWith(head, StringComparison.OrdinalIgnoreCase) && !kv.Key.Equals(over, StringComparison.OrdinalIgnoreCase)).Select(kv => kv.Key).ToList();
                // What the record holds under the new code stays, and only what was changed under the old one goes over it: the two codes can keep an
                // item of one name at two places (aluminum AA 2015's Za to EN 1999 was refused as not read back, DR.sdb, 2026-12-30).
                var filedRows = (changed.GetValueOrDefault(over) ?? []).Where(r => S(r, "Frame").Length > 0).GroupBy(r => S(r, "Frame")).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
                Dictionary<string, string> Moved(string old, Dictionary<string, string> r)
                {
                    if (!filedRows.TryGetValue(S(r, "Frame"), out var held)) return r;
                    var before = was.GetValueOrDefault(old)?.FirstOrDefault(x => S(x, "Frame") == S(r, "Frame"));
                    var row = new Dictionary<string, string>(held, StringComparer.OrdinalIgnoreCase);
                    foreach (var (key, value) in r) if (before is null || Value(S(before, key)) != Value(value)) row[key] = value;
                    return row;
                }
                var moved = now.GetValueOrDefault(over) ?? oldNow.SelectMany(k => now[k].Select(r => Moved(k, r))).ToList();
                foreach (var side in new[] { was, now })
                    foreach (var old in side.Keys.Where(k => k.StartsWith(head, StringComparison.OrdinalIgnoreCase)).ToList()) side.Remove(old);
                if (changed.GetValueOrDefault(over) is { Count: > 0 } had) was[over] = had;
                // Only the items the new code has: the others have no field in its table.
                var fields = SapDesign.Items(design.Kind, 'O', design.Code).Select(i => i.Name).Append("Frame").Append("GUID").ToHashSet(StringComparer.OrdinalIgnoreCase);
                var rows = moved.Select(r => r.Where(kv => fields.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase)).ToList();
                if (rows.Count > 0) now[over] = rows;
            }
            steps.Add((what, step));
        }
        return steps;
    }
}
