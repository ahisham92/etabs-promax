using System.Globalization;
using CsiProMax.CsiTables;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Compares two table text files (.s2k, .f2k) table by table: which rows one has and the other has not. A row is its
/// fields as key and value; numbers are compared by value to fifteen significant digits (the program writes each double
/// as its shortest text, the reader may round the last digit), text exactly, so a difference is one of meaning, never
/// of spacing or order. Used to prove the model read from an .sdb is the one SAP2000's own export of the same file
/// gives (Ahmed 2026-12-04), as <see cref="E2kSectionDiff"/> does for an .edb.
/// </summary>
public static class S2kTableDiff
{
    /// <summary>One table compared. <see cref="NotRead"/> are the export's fields the reader does not write in this
    /// table at all; rows are compared on the other fields, and <see cref="Same"/> is true only when none is left out.</summary>
    public sealed record Result(string Table, int Expected, int Matched, List<string> NotRead, List<string> Missing, List<string> Extra)
    {
        public bool SameOnRead => Missing.Count == 0 && Extra.Count == 0;
        public bool Same => SameOnRead && NotRead.Count == 0;
    }

    /// <summary>Each table of <paramref name="actual"/> (the one read from the program's file) compared with the same
    /// table of <paramref name="expected"/> (the program's export).</summary>
    public static List<Result> Compare(string expected, string actual)
    {
        var want = CsiTableText.Parse(expected);
        var got = CsiTableText.Parse(actual);
        var results = new List<Result>();
        foreach (var name in CsiTableText.Names(actual).Distinct())
        {
            var e = want.GetValueOrDefault(name) ?? [];
            var a = got.GetValueOrDefault(name) ?? [];
            var written = new HashSet<string>(a.SelectMany(r => r.Keys), StringComparer.OrdinalIgnoreCase);
            var notRead = e.SelectMany(r => r.Keys).Distinct(StringComparer.OrdinalIgnoreCase).Where(k => !written.Contains(k)).ToList();
            var left = a.Select(Normal).GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
            var missing = new List<string>();
            var matched = 0;
            foreach (var row in e)
            {
                var key = Normal(Without(row, notRead));
                if (left.TryGetValue(key, out var n) && n > 0) { left[key] = n - 1; matched++; }
                else missing.Add(Line(row));
            }
            var extra = new List<string>();
            foreach (var row in a)
            {
                var key = Normal(row);
                if (left.TryGetValue(key, out var n) && n > 0) { left[key] = n - 1; extra.Add(Line(row)); }
            }
            results.Add(new Result(name, e.Count, matched, notRead, missing, extra));
        }
        return results;
    }

    static Dictionary<string, string> Without(Dictionary<string, string> row, List<string> keys) =>
        row.Where(kv => !keys.Contains(kv.Key, StringComparer.OrdinalIgnoreCase)).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);

    /// <summary>A row as one line, as the table text writes it.</summary>
    public static string Line(Dictionary<string, string> row) =>
        string.Join("   ", row.Select(kv => CsiTableText.Key(kv.Key) + "=" + CsiTableText.Value(kv.Value)));

    /// <summary>A row's fields in key order, each number to fifteen significant digits.</summary>
    public static string Normal(Dictionary<string, string> row) => string.Join("\u0001", row
        .OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
        .Select(kv => kv.Key.ToUpperInvariant() + "=" + (double.TryParse(kv.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
            ? (v == 0 ? "0" : v.ToString("G15", CultureInfo.InvariantCulture)) : kv.Value)));
}
