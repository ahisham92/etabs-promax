using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Where a line of the model's text names a plan point or a frame. Point 10, bar size 10 and a section called 10 are written
/// alike, so a name is changed only where the line means the object: SAFE's save after a beam's end was moved turned bar size 10 into
/// 11 with point 10, and was then refused as a bar size deleted (the full test of 0.5.3, 2027-01-02).
/// </summary>
public static partial class EdbSave
{
    static bool Quoted(List<string> t, int k) => k > 0 && k < t.Count && t[k].StartsWith('"');

    /// <summary>The word before a name in the lines that say what kind of object it is (GROUP "G" POINT "10" "Story1").</summary>
    static bool After(List<string> t, int k, string word) => !t[k - 1].StartsWith('"') && t[k - 1].EndsWith(word, StringComparison.Ordinal) && t[k - 1] != "CARDINALPOINT" && t[k - 1] != "USERJOINT";

    /// <summary>Word <paramref name="k"/> of the line is a plan point's name.</summary>
    static bool IsPointName(List<string> t, int k) => Quoted(t, k) && t[0] switch
    {
        "LINE" => k is 3 or 4,
        "AREA" => k >= 4,
        "TENDON" => k >= 5 && t[k - 1] != "LAYER",
        "LINK" => k is 4 or 7,
        "POINT" or "POINTASSIGN" or "POINTLOAD" => k == 1,
        var w when w.StartsWith("PUNCHINGSHEAR", StringComparison.Ordinal) => k == 1,
        _ => k >= 2 && (After(t, k, "POINT") || After(t, k, "JOINT")),
    };

    /// <summary>Word <paramref name="k"/> of the line is a beam's, column's or brace's label.</summary>
    static bool IsFrameLabel(List<string> t, int k, IReadOnlySet<string> stories) => Quoted(t, k) && (k == 1
        ? t[0] == "LINE" || Quoted(t, 2) && stories.Contains(E2kText.Unquote(t[2])) && !new[] { "AREA", "POINT", "PUNCHING", "TENDON", "STRIP", "SLABSTRIP", "PIER", "SPANDREL" }.Any(w => t[0].StartsWith(w, StringComparison.Ordinal))
        : After(t, k, "LINE") || After(t, k, "FRAME"));

    /// <summary>Word <paramref name="k"/> of the line can be a story: not a line's own name, a point, or a frame or area in a group (a story called 3 where a point is 3).</summary>
    static bool MaybeStory(List<string> t, int k) => (k != 1 || t[0] == "STORY") && !IsPointName(t, k) && !After(t, k, "LINE") && !After(t, k, "FRAME") && !After(t, k, "AREA");

    /// <summary>The text with each word <paramref name="change"/> gives another word for; the other lines are kept as they are.</summary>
    static string ChangeWords(string text, string name, Func<List<string>, int, string?> change)
    {
        var quoted = E2kText.Quote(name);
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (!lines[i].Contains(quoted, StringComparison.Ordinal)) continue;
            var t = E2kText.Tokenize(lines[i].Trim());
            var n = Enumerable.Range(0, t.Count).Select(k => t[k] == quoted && change(t, k) is { } to ? E2kText.Quote(to) : t[k]).ToList();
            if (!n.SequenceEqual(t)) lines[i] = lines[i][..(lines[i].Length - lines[i].TrimStart().Length)] + string.Join("  ", n) + (lines[i].EndsWith('\r') ? "\r" : "");
        }
        return string.Join('\n', lines);
    }

    /// <summary>The text with plan point <paramref name="from"/> called <paramref name="to"/>, in one story alone when one is given.</summary>
    static string RenamePointInText(string text, string from, string to, string? story = null) =>
        ChangeWords(text, from, (t, k) => IsPointName(t, k) && (story is null || (t[0] == "LINK" ? k - 1 : k + 1) is var s && Quoted(t, s) && t[s] == E2kText.Quote(story) && t[0] is not ("LINE" or "AREA" or "TENDON")) ? to : null);

    /// <summary>The text with the frame <paramref name="from"/> called <paramref name="to"/>.</summary>
    static string RenameFrameInText(string text, string from, string to, IReadOnlySet<string> stories) =>
        from == to ? text : ChangeWords(text, from, (t, k) => IsFrameLabel(t, k, stories) ? to : null);
}
