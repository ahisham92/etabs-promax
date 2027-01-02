using System.Globalization;
using CsiProMax.E2k;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Compares two program text files section by section: which lines one has and the other has not. Lines are compared
/// word by word, numbers by value as single-precision numbers (the program's own text file writes singles, the model
/// file keeps doubles), so a difference is one of meaning, never of spacing. Used to prove the model read from an
/// .edb is the one the program's own export of the same file gives (Ahmed 2026-12-04).
/// </summary>
public static class E2kSectionDiff
{
    public sealed record Result(string Heading, int Expected, int Matched, List<string> Missing, List<string> Extra)
    {
        public bool Same => Missing.Count == 0 && Extra.Count == 0;
    }

    /// <summary>Each section of <paramref name="expected"/> whose heading is in <paramref name="headings"/> (all when
    /// null), compared with the same section of <paramref name="actual"/>. Lines of <paramref name="expected"/> for which
    /// <paramref name="compared"/> (given the heading and the line) says no are left out of the comparison.</summary>
    public static List<Result> Compare(string expected, string actual, IEnumerable<string>? headings = null, Func<string, string, bool>? compared = null)
    {
        var want = Sections(expected);
        var got = Sections(actual);
        var results = new List<Result>();
        foreach (var heading in headings ?? want.Keys)
        {
            var e = Words(want.GetValueOrDefault(heading) ?? []).Where(line => compared?.Invoke(heading, line) ?? true).ToList();
            var a = Words(got.GetValueOrDefault(heading) ?? []).ToList();
            var left = a.Select(Normal).GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
            var missing = new List<string>();
            var matched = 0;
            foreach (var line in e)
            {
                var key = Normal(line);
                if (left.TryGetValue(key, out var n) && n > 0) { left[key] = n - 1; matched++; }
                else missing.Add(line.Trim());
            }
            var extra = new List<string>();
            foreach (var line in a)
            {
                var key = Normal(line);
                if (left.TryGetValue(key, out var n) && n > 0) { left[key] = n - 1; extra.Add(line.Trim()); }
            }
            results.Add(new Result(heading, e.Count, matched, missing, extra));
        }
        return results;
    }

    /// <summary>Design preference lines one word and value each: how many stand on a line is the writer's choice, not the model's (2027-01-02).</summary>
    static IEnumerable<string> Words(List<string> lines)
    {
        foreach (var line in lines)
        {
            var t = E2kText.Tokenize(line);
            if (t.Count < 3 || !t[0].EndsWith("PREFERENCE", StringComparison.Ordinal) || t.Count % 2 == 0) { yield return line; continue; }
            for (var i = 1; i < t.Count; i += 2) yield return $"{t[0]} {t[i]} {t[i + 1]}";
        }
    }

    /// <summary>The lines under each heading (headings trimmed; a heading met twice adds to the first).</summary>
    public static Dictionary<string, List<string>> Sections(string text)
    {
        var result = new Dictionary<string, List<string>>();
        List<string>? current = null;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.TrimStart().StartsWith('$'))
            {
                var heading = line.TrimStart()[1..].Trim();
                if (heading.StartsWith("File ", StringComparison.Ordinal)) { current = null; continue; }
                if (!result.TryGetValue(heading, out current)) result[heading] = current = [];
                continue;
            }
            if (current is not null && line.Trim().Length > 0) current.Add(line);
        }
        return result;
    }

    /// <summary>A line's words with each number as the nearest single-precision number: the program writes the numbers
    /// of its text file as singles (214.0245 for 214.02451264977879), so two numbers are the same when their singles are.</summary>
    public static string Normal(string line) => string.Join(" ", E2kText.Tokenize(line).Select(t =>
        !E2kText.IsQuoted(t) && double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
            ? (v == 0 ? "0" : ((float)v).ToString("R", CultureInfo.InvariantCulture)) : t));
}
