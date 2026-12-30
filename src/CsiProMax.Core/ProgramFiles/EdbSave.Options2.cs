using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// set_program_form's Active Degrees of Freedom and Tolerance rows (0.4.113 every-command test, bug 22, Ehab 2026-12-07):
/// each row is put into the .e2k line ETABS writes for it (ACTIVEDOF, PREFERENCE MERGETOL), written into the record
/// edits3 101, 102 and 111 show (EdbEdits.SetActiveDof, SetMergeTolerance), and proven by the read-back of that line.
/// </summary>
public static partial class EdbSave
{
    const string DofTable = "Analysis Options - Active Degrees of Freedom", ToleranceTable = "Preferences - Tolerance";
    static readonly string[] DofNames = ["UX", "UY", "UZ", "RX", "RY", "RZ"];

    /// <summary>Every list of lines a model keeps under a heading (its own lines, kept and unread ones).</summary>
    static IEnumerable<List<string>> LinesUnder(StructuralModel m, string heading)
    {
        if (heading == E2kSections.Controls) yield return m.Controls;
        foreach (var x in m.Passthrough.Where(x => x.Heading.Trim().Equals(heading, StringComparison.OrdinalIgnoreCase))) yield return x.Lines;
        foreach (var (h, lines) in m.UnparsedLines) if (h.Trim().Equals(heading, StringComparison.OrdinalIgnoreCase)) yield return lines;
    }

    static string? LineValue(StructuralModel m, string heading, params string[] words)
    {
        foreach (var lines in LinesUnder(m, heading))
            foreach (var l in lines)
                if (E2kText.Tokenize(l) is var t && t.Count == words.Length + 1 && words.Select((w, i) => t[i] == w).All(x => x)) return E2kText.Unquote(t[^1]);
        return null;
    }

    static bool PutLineValue(StructuralModel m, string heading, string value, params string[] words)
    {
        foreach (var lines in LinesUnder(m, heading))
            for (var i = 0; i < lines.Count; i++)
                if (E2kText.Tokenize(lines[i]) is var t && t.Count == words.Length + 1 && words.Select((w, k) => t[k] == w).All(x => x))
                {
                    lines[i] = "  " + E2kText.Line([.. words, value]);
                    return true;
                }
        return false;
    }

    /// <summary>The rows in ETABS's words: the line takes the row's values; the row is then said by the text.</summary>
    static void OptionWords(StructuralModel target)
    {
        if (EdbSafeValues.DofWords(target, LineValue(target, "ANALYSIS OPTIONS", "ACTIVEDOF")) is { } plate) PutLineValue(target, "ANALYSIS OPTIONS", E2kText.Quote(plate), "ACTIVEDOF");
        // The form sends only the one that changed; the others are the model's own (2026-12-30: one unticked alone was refused).
        if (target.DefinitionTables?.GetValueOrDefault(DofTable) is [var given] && LineValue(target, "ANALYSIS OPTIONS", "ACTIVEDOF") is { } had)
            foreach (var k in DofNames) if (!given.ContainsKey(k)) given[k] = had.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(k) ? "Yes" : "No";
        if (target.DefinitionTables?.GetValueOrDefault(DofTable) is [var dof] && DofNames.All(k => dof.GetValueOrDefault(k) is "Yes" or "No") && DofNames.Any(k => dof[k] == "Yes"))
            PutLineValue(target, "ANALYSIS OPTIONS", E2kText.Quote(string.Join(' ', DofNames.Where(k => dof[k] == "Yes"))), "ACTIVEDOF");
        if (target.DefinitionTables?.GetValueOrDefault(ToleranceTable) is [var tol] && E2kText.TryNumber(tol.GetValueOrDefault("MergeTol"), out var merge) && merge > 0)
            PutLineValue(target, E2kSections.Controls, E2kText.Number(merge), "PREFERENCE", "MERGETOL");
    }

    /// <summary>A changed ACTIVEDOF or MERGETOL line, written; its line differences are taken.</summary>
    static void OptionPlan(StructuralModel was, StructuralModel now, List<string> lineDiffs, HashSet<string> taken, Action<string, Action<EdbEdits>> Do)
    {
        if (LineValue(was, "ANALYSIS OPTIONS", "ACTIVEDOF") is { } a && LineValue(now, "ANALYSIS OPTIONS", "ACTIVEDOF") is { } b && a != b)
        {
            var on = DofNames.Select(k => b.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(k)).ToList();
            Do($"active degrees of freedom {b}", e => e.SetActiveDof(on));
            taken.UnionWith(lineDiffs.Where(d => d.Contains(": ACTIVEDOF ", StringComparison.Ordinal)));
        }
        if (E2kText.TryNumber(LineValue(was, E2kSections.Controls, "PREFERENCE", "MERGETOL"), out var t0) && E2kText.TryNumber(LineValue(now, E2kSections.Controls, "PREFERENCE", "MERGETOL"), out var t1) && t0 != t1)
        {
            Do($"merge tolerance {E2kText.Number(t1)}", e => e.SetMergeTolerance(t1));
            taken.UnionWith(lineDiffs.Where(d => d.Contains(": PREFERENCE MERGETOL ", StringComparison.Ordinal)));
        }
    }
}
