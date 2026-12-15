using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A point spring property the Engine deleted (define_spring delete): the file's POINTSPRING line with no Engine line of
/// that name is written as EdbEdits.DeletePointSpring, before the other steps as every definition delete is, and the
/// read-back proves it (every-option rerun 2026-12-15 on 00-base and the run copy).
/// </summary>
public static partial class EdbSave
{
    static void SpringDeletePlan(StructuralModel now, List<string> lineDiffs, HashSet<string> takenLines, Action<int, string, Action<EdbEdits>> delete)
    {
        const string fileOnly = "only in the file: ";
        var engine = Lines(now).Keys.Where(l => l.StartsWith("POINTSPRING ", StringComparison.Ordinal))
            .Select(l => E2kText.Tokenize(l) is { Count: > 1 } t ? t[1] : "").ToHashSet(StringComparer.Ordinal);
        var done = new HashSet<string>(StringComparer.Ordinal);
        foreach (var d in lineDiffs.Where(d => d.StartsWith(fileOnly + "POINTSPRING ", StringComparison.Ordinal)))
        {
            if (E2kText.Tokenize(d[fileOnly.Length..]) is not { Count: > 1 } w || engine.Contains(w[1])) continue;
            takenLines.Add(d);
            if (!done.Add(w[1])) continue;
            var name = E2kText.Unquote(w[1]);
            delete(0, $"delete point spring {name}", e => e.DeletePointSpring(name));
        }
    }
}
