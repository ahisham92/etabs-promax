using System.Collections.Concurrent;
using System.Globalization;
using CsiProMax.Assistant.Etabs;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// The tables of a large ETABS Run that were already made from its own files when the program's turn comes (<see cref="MadeTables"/>). Every value of them was
/// ETABS's own, but each was read once more in full only to say so: about 130 s of the 18 minutes after the design of the large building (fault F105; Ahmed
/// 2027-01-02: "these 18 minutes should be reduced much find a way for that"). So the program is asked only for what was not made, and for a load case of each
/// kind and two combinations as the proof. One value that differs there, or one row, and the table is read in full as before.
/// </summary>
internal sealed class WorkedTables(Func<string, TableData?> made, CsiProgram program, IReadOnlyDictionary<string, Combos.Def>? defs = null)
{
    /// <summary>The tables that are made whole for a load case or not at all. Not "Story Drifts", as ETABS's has a column more (1 over the drift).</summary>
    internal static readonly string[] Names =
    [
        "Base Reactions", "Story Max Over Avg Drifts", "Story Max Over Avg Displacements", "Diaphragm Max Over Avg Drifts",
        "Story Forces", "Story Stiffness", "Pier Forces", "Spandrel Forces", "Integrated Wall Reactions",
    ];

    /// <summary>What each was held against, by table, for the lines of the Run.</summary>
    public ConcurrentDictionary<string, string> Said { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Those of which only the proof was read.</summary>
    public HashSet<string> Proven { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The whole table for these load cases and combinations; null to read it in full.</summary>
    /// <param name="read">Reads the program's own table for some of them.</param>
    public TableData? Take(string name, IReadOnlyList<string>? cases, IReadOnlyList<string>? combos, Func<IReadOnlyList<string>, IReadOnlyList<string>, TableData> read)
    {
        if (cases is null || combos is null || cases.Count + combos.Count < 8 || !Names.Contains(name, StringComparer.OrdinalIgnoreCase) || made(name) is not { Rows.Count: > 0 } mine) return null;
        int oc = mine.Fields.ToList().IndexOf("OutputCase"), ct = mine.Fields.ToList().IndexOf("CaseType");
        var st = mine.Fields.ToList().IndexOf("StepType");
        if (oc < 0 || ct < 0 || st < 0) return null;
        var asked = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var n in cases.Concat(combos)) asked.TryAdd(n, asked.Count);
        var kinds = new Dictionary<string, (string Kind, int Rows)>(StringComparer.Ordinal);
        foreach (var r in mine.Rows) kinds[r[oc]] = (r[ct], kinds.GetValueOrDefault(r[oc]).Rows + 1);
        // One with fewer rows than most of its kind was not made whole (a wall whose cut is not known in one load case).
        var most = kinds.Values.GroupBy(k => k.Kind).ToDictionary(g => g.Key, g => g.Max(k => k.Rows), StringComparer.Ordinal);
        // A story that hardly moves one way has no row for it, so the drifts' and displacements' count is no sign (they come from the joints, all there or none).
        var moves = mine.Fields.Any(f => f is "Drift" or "Max Drift" or "Maximum");
        bool Whole(string n) => kinds.TryGetValue(n, out var k) && (moves || k.Rows == most[k.Kind] || k.Rows * 2 == most[k.Kind]);
        // A combination with a history or a nonlinear case of several steps is always the program's own (W78t's Z06: two histories were not added as ETABS adds them),
        // so is the drift of two winds or earthquakes of several directions together (Y08), and of the others one is read of each make: how it adds up, and of what kinds of load case.
        var several = mine.Rows.Where(r => r[st] == "Min").Select(r => r[oc]).ToHashSet(StringComparer.Ordinal);
        string Make(string n)
        {
            if (kinds[n].Kind != "Combination") return kinds[n].Kind + (several.Contains(n) ? " of several" : "");
            if (defs is null) return "";
            var parts = new SortedSet<string>(StringComparer.Ordinal);
            var stepped = new HashSet<string>(StringComparer.Ordinal);
            void Down(string of, int deep)
            {
                if (defs.TryGetValue(of, out var d) && deep < 20) { parts.Add(d.Type); foreach (var p in d.Parts) Down(p.Name, deep + 1); }
                else { if (several.Contains(of)) stepped.Add(of); parts.Add(!kinds.TryGetValue(of, out var k) ? "?" : k.Kind + (several.Contains(of) ? k.Kind.StartsWith("Non", StringComparison.Ordinal) || k.Kind.Contains("Hist", StringComparison.Ordinal) ? "?" : " of several" : "")); }
            }
            Down(n, 0);
            return parts.Any(x => x.EndsWith('?')) || moves && stepped.Count > 1 ? "?" : string.Join(' ', parts);
        }
        var makes = kinds.Keys.ToDictionary(n => n, Make, StringComparer.Ordinal);
        var proof = kinds.Where(k => asked.ContainsKey(k.Key) && Whole(k.Key) && makes[k.Key] != "?").GroupBy(k => makes[k.Key]).Select(g => g.Last().Key).ToHashSet(StringComparer.Ordinal);
        bool Ask(string n) => proof.Contains(n) || !Whole(n) || makes.GetValueOrDefault(n) == "?";
        var (someCases, someCombos) = (cases.Where(Ask).ToList(), combos.Where(Ask).ToList());
        if (proof.Count == 0 || (someCases.Count + someCombos.Count) * 2 > cases.Count + combos.Count) return null;
        var own = read(someCases, someCombos);
        var at = own.Fields.ToList();
        int oo = at.IndexOf("OutputCase");
        // ETABS leaves the step columns out when no load case asked for has any: the rows here have them all the same.
        var fields = mine.Fields.ToList();
        if (oo < 0 || at.Exists(f => !fields.Contains(f))) return null;
        var from = fields.Select(f => at.IndexOf(f)).ToArray();
        if (Enumerable.Range(0, from.Length).Any(i => from[i] < 0 && !fields[i].StartsWith("Step", StringComparison.Ordinal))) return null;
        var theirs = own.Rows.Select(r => from.Select(i => i < 0 ? "" : r[i]).ToArray()).ToList();
        var (same, values, line) = MadeTables.Proof(name, new TableData(mine.Fields, [.. mine.Rows.Where(r => proof.Contains(r[oc]))]), new TableData(own.Fields, [.. own.Rows.Where(r => proof.Contains(r[oo]))]), program);
        if (!same) { Said[name] = line + "; so it was read in full"; return null; }
        // The program's rows come story by story (pier by pier), each with its load cases in their order: a block for what stands before the load case.
        var blocks = new Dictionary<string, List<string[]>>(StringComparer.Ordinal);
        var order = new List<string>();
        void Put(string[] row)
        {
            var key = string.Join('\u0001', row.Take(oc));
            if (!blocks.TryGetValue(key, out var b)) { blocks[key] = b = []; order.Add(key); }
            b.Add(row);
        }
        // as many digits as the program shows: two decimals (values under a hundredth it gives with more, and so they stay)
        if (fields.Exists(f => f is "P" or "FX"))
        {
            var numbers = Enumerable.Range(st + 1, fields.Count - st - 1).Where(i => !fields[i].StartsWith("Step", StringComparison.Ordinal)).ToArray();
            foreach (var r in mine.Rows)
                foreach (var i in numbers)
                    if (r[i].Length > 4 && !r[i].Contains('E') && double.TryParse(r[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && Math.Abs(v) >= 0.01)
                        r[i] = Math.Round(v, 2, MidpointRounding.AwayFromZero).ToString(CultureInfo.InvariantCulture);
        }
        foreach (var r in mine.Rows) if (asked.ContainsKey(r[oc]) && !Ask(r[oc])) Put(r);
        foreach (var r in theirs) Put(r);
        var rows = new List<string[]>(mine.Rows.Count);
        foreach (var key in order) rows.AddRange(blocks[key].OrderBy(r => asked.GetValueOrDefault(r[oc], int.MaxValue)));
        lock (Proven) Proven.Add(name);
        Said[name] = $"{line}: {string.Join(", ", proof)}. The others are made from the Run's own files";
        var bare = Enumerable.Range(0, fields.Count).Where(i => from[i] >= 0 || rows.Exists(r => r[i].Length > 0)).ToArray(); // a model without steps has no columns for them
        return bare.Length == fields.Count ? new TableData(mine.Fields, rows) : new TableData([.. bare.Select(i => fields[i])], [.. rows.Select(r => bare.Select(i => r[i]).ToArray())]);
    }
}
