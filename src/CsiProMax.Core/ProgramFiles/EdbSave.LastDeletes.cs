using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

public static partial class EdbSave
{
    /// <summary>A definition the file has and the Engine no longer has (a rebar size, tendon section, link property or
    /// function): deleted when nothing in the Engine's model names it any more (EdbEdits.LastDeletes, which takes only the
    /// last of its list), else named with what still names it (every-option run 2026-12-15, options item 9).</summary>
    static void LastDelete(StructuralModel now, string kind, string name, string[] ownWords, Action<EdbEdits> edit, Action<string, Action<EdbEdits>> Do, Action<string> No)
    {
        if (NamedBy(now, name, ownWords) is { } line) { No($"deleting {kind} {name}, which the model still names ({line})"); return; }
        Do($"delete {kind} {name}", edit);
    }

    /// <summary>The first line of the model's text, other than the definition's own (its first word one of
    /// <paramref name="ownWords"/> and its second the name), that names <paramref name="name"/>, or null.</summary>
    static string? NamedBy(StructuralModel m, string name, string[] ownWords)
    {
        var quoted = E2kText.Quote(name);
        foreach (var raw in E2kWriter.Write(m).Split('\n'))
        {
            var t = E2kText.Tokenize(raw.Trim());
            if (t.Count < 2 || !t.Contains(quoted)) continue;
            if (ownWords.Contains(t[0]) && t[1] == quoted) continue;
            return raw.Trim();
        }
        return null;
    }

    /// <summary>The names of the definitions whose lines start with <paramref name="word"/>.</summary>
    static HashSet<string> NamesOf(IEnumerable<string> lines, string word) =>
        lines.Select(l => E2kText.Tokenize(l)).Where(t => t.Count > 1 && t[0] == word).Select(t => E2kText.Unquote(t[1])).ToHashSet(StringComparer.Ordinal);
}
