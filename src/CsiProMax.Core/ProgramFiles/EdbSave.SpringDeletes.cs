using CsiProMax.E2k;
using CsiProMax.Model;
using System.Text.RegularExpressions;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A point spring property the Engine deleted (define_spring delete): the file's POINTSPRING line with no Engine line of
/// that name is written as EdbEdits.DeletePointSpring, before the other steps as every definition delete is, and the
/// read-back proves it (every-option rerun 2026-12-15 on 00-base and the run copy). In SAFE's file a line spring property
/// is deleted the same way, and renamed with the frames it is assigned to (EdbEdits.LineSprings.cs, Ahmed 2026-12-23).
/// An area spring, and a line spring in ETABS's file, the same day (ETABS's own save RN9 is of a point and an area spring).
/// </summary>
public static partial class EdbSave
{
    static void SpringDeletePlan(StructuralModel now, List<string> lineDiffs, HashSet<string> takenLines, Action<int, string, Action<EdbEdits>> delete)
    {
        const string fileOnly = "only in the file: ";
        foreach (var word in new[] { "POINTSPRING ", "LINESPRING ", "AREASPRING " })
        {
            var engine = Lines(now).Keys.Where(l => l.StartsWith(word, StringComparison.Ordinal))
                .Select(l => E2kText.Tokenize(l) is { Count: > 1 } t ? t[1] : "").ToHashSet(StringComparer.Ordinal);
            var done = new HashSet<string>(StringComparer.Ordinal);
            foreach (var d in lineDiffs.Where(d => d.StartsWith(fileOnly + word, StringComparison.Ordinal)))
            {
                if (E2kText.Tokenize(d[fileOnly.Length..]) is not { Count: > 1 } w || engine.Contains(w[1])) continue;
                takenLines.Add(d);
                if (!done.Add(w[1])) continue;
                var name = E2kText.Unquote(w[1]);
                if (word == "LINESPRING ") delete(0, $"delete line spring {name}", e => e.DeleteLineSpring(name));
                else if (word == "AREASPRING ") delete(0, $"delete area spring {name}", e => e.DeleteAreaSpring(name));
                else delete(0, $"delete point spring {name}", e => e.DeletePointSpring(name));
            }
        }
    }

    /// <summary>
    /// Line springs the Engine renamed (define_spring was; the frames they are assigned to follow), the file's name to the
    /// new one: a name gone and a new name with the same frames on it, or, where neither has any, the same stiffnesses.
    /// What is left over is a spring deleted and another added.
    /// </summary>
    static Dictionary<string, string> LineSpringRenames(StructuralModel was, StructuralModel now)
    {
        static Dictionary<string, (string Users, string Values)> Of(StructuralModel m) => PropertyDefs.Springs(m).Where(s => s.Kind == "line").ToDictionary(s => s.Name, s =>
            (string.Join("\n", PropertyDefs.SpringUsers(m, "line", s.Name).Order(StringComparer.Ordinal)), string.Join(" ", s.Values.Where(v => v.Value != 0).OrderBy(v => v.Key, StringComparer.Ordinal).Select(v => v.Key + N(v.Value)))), StringComparer.Ordinal);
        var (a, b) = (Of(was), Of(now));
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, x) in a.Where(x => !b.ContainsKey(x.Key)))
        {
            var like = b.Where(y => !a.ContainsKey(y.Key) && !found.ContainsValue(y.Key) && y.Value.Users == x.Users && (x.Users.Length > 0 || y.Value.Values == x.Values)).Select(y => y.Key).ToList();
            if (like.Count > 0) found[name] = like[0];
        }
        return found;
    }

    /// <summary>The model's text with each line spring under its new name: its own line and every frame it is assigned to.</summary>
    static string WithLineSprings(string text, Dictionary<string, string> renames) =>
        Regex.Replace(text, @"^(\s*LINESPRING\s+|\s*LINEASSIGN\s.*?\bSPRINGPROP\s+)(""[^""]*"")", m => m.Groups[1].Value + (renames.GetValueOrDefault(E2kText.Unquote(m.Groups[2].Value)) is { } to ? E2kText.Quote(to) : m.Groups[2].Value), RegexOptions.Multiline);
}
