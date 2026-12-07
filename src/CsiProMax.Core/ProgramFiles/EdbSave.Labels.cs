using System.Text.RegularExpressions;
using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Pier and spandrel labels renamed or deleted (define_pier_spandrel; 0.4.113 every-option test, bug 10, Ehab
/// 2026-12-07: "the file's line PIERNAME "CPM-P9" is not written"). A label renamed keeps its place in the list, so the
/// plan sees the Engine's model under the file's label names (as for a story renamed) and the rename goes first; a label
/// deleted is taken away after everything else (EdbEdits.DeletePierLabel names one still in use). A spandrel label's
/// MultiStory switch has no save of the program's own (SP1, R33 and 165 add labels with MultiStory false), and a wall's
/// spandrel is kept in a field no save shows, so a multistory spandrel and a spandrel deleted are named.
/// </summary>
public static partial class EdbSave
{
    /// <summary>The label lists in the order the .e2k gives them: pier names, spandrel names.</summary>
    static (List<string> Piers, List<string> Spandrels) LabelLists(StructuralModel m)
    {
        var lines = m.Passthrough.Where(r => r.Heading == WallStacks.PierHeading).SelectMany(r => r.Lines).Select(E2kText.Tokenize).Where(t => t.Count >= 2).ToList();
        return (lines.Where(t => t[0] == "PIERNAME").Select(t => E2kText.Unquote(t[1])).ToList(), lines.Where(t => t[0] == "SPANDRELNAME").Select(t => E2kText.Unquote(t[1])).ToList());
    }

    /// <summary>Labels the Engine renamed in place: the same number of labels, with another name at the same place, the
    /// new name not in the file and the old one not in the Engine. Kind is "pier" or "spandrel".</summary>
    static List<(string Kind, string From, string To)> PierSpandrelRenames(StructuralModel was, StructuralModel now)
    {
        var found = new List<(string, string, string)>();
        var (a, b) = (LabelLists(was), LabelLists(now));
        foreach (var (kind, x, y) in new[] { ("pier", a.Piers, b.Piers), ("spandrel", a.Spandrels, b.Spandrels) })
        {
            if (x.Count != y.Count) continue;
            for (var i = 0; i < x.Count; i++)
                if (x[i] != y[i] && !x.Contains(y[i]) && !y.Contains(x[i])) found.Add((kind, x[i], y[i]));
        }
        return found;
    }

    /// <summary>The Engine's model text with each renamed label under the file's name again (its PIERNAME or
    /// SPANDRELNAME line and every PIER or SPANDREL word on a wall or frame).</summary>
    static string WithFileLabels(string text, List<(string Kind, string From, string To)> renames)
    {
        foreach (var (kind, from, to) in renames)
        {
            var words = kind == "pier" ? "PIERNAME|PIER" : "SPANDRELNAME|SPANDREL";
            text = Regex.Replace(text, $"(?<![A-Z])({words})(\\s+){Regex.Escape(E2kText.Quote(to))}", m => m.Groups[1].Value + m.Groups[2].Value + E2kText.Quote(from));
        }
        return text;
    }

    /// <summary>The steps that rename labels, first in the plan.</summary>
    static IEnumerable<(string What, Action<EdbEdits> Step)> LabelRenameSteps(List<(string Kind, string From, string To)> renames) =>
        renames.Select(r => ($"rename {r.Kind} label {r.From} to {r.To}", (Action<EdbEdits>)(r.Kind == "pier" ? e => e.RenamePierLabel(r.From, r.To) : e => e.RenameSpandrelLabel(r.From, r.To))));

    /// <summary>Labels the file has and the Engine took away (the plan sees renames under the file's names already):
    /// a pier label is deleted at the end of the plan (DeletePierLabel names one in use or not last); a spandrel label is
    /// named. Each line handled goes into <paramref name="taken"/>.</summary>
    static void LabelDeletePlan(StructuralModel was, StructuralModel now, List<string> lineDiffs, HashSet<string> taken, List<(string What, Action<EdbEdits> Step)> late, Action<string> No)
    {
        var (a, b) = (LabelLists(was), LabelLists(now));
        foreach (var gone in a.Piers.Where(p => !b.Piers.Contains(p)))
        {
            var name = gone;
            late.Add(($"delete pier label {name}", e => e.DeletePierLabel(name)));
            taken.UnionWith(lineDiffs.Where(d => d.StartsWith("only in the file: PIERNAME ", StringComparison.Ordinal) && E2kText.Tokenize(d["only in the file: ".Length..]) is { Count: 2 } t && E2kText.Unquote(t[1]) == name));
        }
        foreach (var gone in a.Spandrels.Where(p => !b.Spandrels.Contains(p)))
        {
            No($"deleting spandrel label {gone} (a wall's spandrel label is kept in a field no save of the program's own shows, SP1 and R33 label beams only, so a wall could be left with no label)");
            taken.UnionWith(lineDiffs.Where(d => d.StartsWith("only in the file: SPANDRELNAME ", StringComparison.Ordinal) && E2kText.Tokenize(d["only in the file: ".Length..]) is { Count: 2 } t && E2kText.Unquote(t[1]) == gone));
        }
    }

    /// <summary>The Spandrel Label Definitions rows (MultiStory) that changed, named label by label; null for another
    /// table. A row that only followed its label's rename is no change.</summary>
    static List<string>? SpandrelRowRefusals(string table, StructuralModel before, StructuralModel target, List<Dictionary<string, string>> was, List<Dictionary<string, string>> now)
    {
        if (!table.Equals(StructureExtras.SpandrelTable, StringComparison.OrdinalIgnoreCase)) return null;
        var renames = PierSpandrelRenames(before, target).Where(r => r.Kind == "spandrel").ToDictionary(r => r.From, r => r.To);
        static bool Multi(Dictionary<string, string>? r) => r?.GetValueOrDefault("MultiStory") is { } v && (v.Equals("Yes", StringComparison.OrdinalIgnoreCase) || v == "1" || v.Equals("True", StringComparison.OrdinalIgnoreCase));
        var said = new List<string>();
        foreach (var name in LabelLists(target).Spandrels)
        {
            var old = renames.FirstOrDefault(r => r.Value == name).Key ?? name;
            var (a, b) = (Multi(was.Find(r => r.GetValueOrDefault("Name") == old)), Multi(now.Find(r => r.GetValueOrDefault("Name") == name)));
            if (a == b) continue;
            said.Add($"spandrel label {name} {(b ? "made multistory" : "no longer multistory")} is not written into the .EDB by the Engine yet: the program's own saves (SP1, R33, 165) add spandrel labels that are not multistory only, so the field that holds it is not known");
        }
        return said;
    }
}
