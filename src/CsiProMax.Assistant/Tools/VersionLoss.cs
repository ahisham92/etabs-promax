namespace CsiProMax.Assistant.Tools;

/// <summary>
/// What an older version of a program did not keep of the model the Engine gave it (Ahmed 2026-12-04: no silent loss; a
/// run in an older version than the model's lists what that version would leave out and asks before it runs). The
/// model's text file as the Engine wrote it is compared with the text the program exports after opening it: each line
/// is named by its section, its keyword and the names that follow it ("$ LOAD PATTERNS | LOADPATTERN "W1""), and its
/// own keywords (TYPE, SELFWEIGHT...) are the settings it carries. A line or a setting the Engine's file has and the
/// program's export does not is lost. Values and number formats are not compared: each version writes its own, and a
/// version adds lines of its own defaults, which lose nothing.
/// </summary>
internal static class VersionLoss
{
    /// <summary>The sections every version writes its own way: the program and file it names.</summary>
    private static readonly HashSet<string> NotCompared = new(StringComparer.OrdinalIgnoreCase) { "PROGRAM INFORMATION", "LOG" };

    /// <summary>
    /// The lines and settings of <paramref name="ours"/> that <paramref name="theirs"/> does not have, as
    /// "LOAD PATTERNS: LOADPATTERN "W1" is gone" or "...: LOADPATTERN "W1" lost NOTIONALLOAD".
    /// </summary>
    public static List<string> Lost(string ours, string theirs)
    {
        var mine = Items(ours);
        var kept = Items(theirs);
        var lost = new List<string>();
        foreach (var (id, words) in mine)
        {
            var (section, line) = Split(id);
            if (!kept.TryGetValue(id, out var have)) { lost.Add($"{section}: {line} is gone"); continue; }
            var gone = words.Where(w => !have.Contains(w)).ToList();
            if (gone.Count > 0) lost.Add($"{section}: {line} lost {string.Join(", ", gone)}");
        }
        return lost;
    }

    private static (string Section, string Line) Split(string id)
    {
        var at = id.IndexOf('\u0001');
        return at < 0 ? ("", id) : (id[..at], id[(at + 1)..]);
    }

    /// <summary>Each line's name (section, keyword, the names after it) and the settings it carries, over all its lines.</summary>
    private static Dictionary<string, HashSet<string>> Items(string text)
    {
        var items = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        var section = "";
        foreach (var raw in (text ?? "").Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith('$'))
            {
                section = line.TrimStart('$').Trim();
                continue;
            }
            if (NotCompared.Contains(section)) continue;
            var tokens = Tokens(line);
            if (tokens.Count == 0 || tokens[0].StartsWith('"')) continue;
            var n = 1;
            while (n < tokens.Count && tokens[n].StartsWith('"')) n++;
            var id = section + "\u0001" + string.Join(" ", tokens.Take(n));
            if (!items.TryGetValue(id, out var words)) items[id] = words = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var t in tokens.Skip(n))
                if (!t.StartsWith('"') && IsWord(t)) words.Add(t);
        }
        return items;
    }

    /// <summary>A setting's keyword (TYPE, SELFWEIGHT), not a number or a sign.</summary>
    private static bool IsWord(string t) => t.Length > 0 && char.IsLetter(t[0]) && t.All(c => char.IsLetterOrDigit(c) || c == '_');

    /// <summary>The line's words, a quoted name kept whole with its quotes.</summary>
    private static List<string> Tokens(string line)
    {
        var tokens = new List<string>();
        var i = 0;
        while (i < line.Length)
        {
            if (char.IsWhiteSpace(line[i])) { i++; continue; }
            if (line[i] == '"')
            {
                var end = line.IndexOf('"', i + 1);
                if (end < 0) end = line.Length - 1;
                tokens.Add(line[i..(end + 1)]);
                i = end + 1;
                continue;
            }
            var start = i;
            while (i < line.Length && !char.IsWhiteSpace(line[i]) && line[i] != '"') i++;
            tokens.Add(line[start..i]);
        }
        return tokens;
    }
}
