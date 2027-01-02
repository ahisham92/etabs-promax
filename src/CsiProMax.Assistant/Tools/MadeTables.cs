using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// The tables a Run has made from the program's result files, shown from the end of the analysis until the program's own come
/// (Ahmed 2026-12-31: "for large models what I need is that it takes seconds to return with the results"; ETABS 23.2 took 68 s for the piers
/// of the large model and 25 s for its stories). Each pack the Run shows after them takes along those it has not itself yet, so nothing
/// that was on the model goes away while the program is still read. The program's own table always wins.
/// </summary>
internal sealed class MadeTables
{
    private readonly object _lock = new();
    private readonly Dictionary<string, (Kept Data, string Said)> _made = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Kept> _own = new(StringComparer.Ordinal); // the program's own, read before the pack they belong to
    private HashSet<string>? _shown;      // the tables of the pack shown last; null before one is
    private Thread? _cuts;
    private volatile bool _stop;

    /// <summary>What a table made from the files says of itself.</summary>
    internal static string Said(CsiProgram program) => $"not proven yet (made from {program.Name}'s result files; its own table comes next)";

    /// <summary>A table kept: its rows as <see cref="PackRows"/> holds them, which each pack it goes into stands on too, so it is in the memory once.</summary>
    private sealed record Kept(IReadOnlyList<string> Fields, System.Text.Json.JsonElement Rows)
    {
        public static Kept Of(TableData t) => new(t.Fields, PackRows.Held(t.Rows, int.MaxValue));
    }

    private static JsonObject Json(string name, Kept data, string? said) => new()
    {
        ["name"] = name, ["said"] = said, ["fields"] = new JsonArray(data.Fields.Select(f => (JsonNode)f).ToArray()), ["rows"] = JsonArray.Create(data.Rows),
    };

    /// <summary>A table as a pack holds it.</summary>
    internal static JsonObject Json(string name, TableData data, string? said) => new()
    {
        ["name"] = name, ["said"] = said,
        ["fields"] = new JsonArray(data.Fields.Select(f => (JsonNode)f).ToArray()), ["rows"] = PackRows.Of(data.Rows),
    };

    /// <summary>The pack about to be shown, with the tables made so far that it does not have.</summary>
    internal JsonObject Into(JsonObject pack)
    {
        lock (_lock)
        {
            if (pack["tables"] is not JsonObject tables) return pack;
            // one it names to be read when it is opened is not put beside that
            var later = (pack["manifest"]?["deferred"] as JsonArray ?? []).Select(n => n?.ToString() ?? "").ToHashSet(StringComparer.Ordinal);
            foreach (var (name, t) in _made) if (!tables.ContainsKey(name) && !later.Contains(name)) tables[name] = Json(name, t.Data, t.Said);
            foreach (var (name, t) in _own) if (!tables.ContainsKey(name) && !later.Contains(name)) tables[name] = Json(name, t, null);
            _shown = [.. tables.Select(t => t.Key), .. later];
            return pack;
        }
    }

    /// <summary>Keeps tables just made; what the pack on the model lacks of them, to be put with it. Null when there is nothing to put, or no pack yet.</summary>
    internal JsonObject? Add(IEnumerable<(string Name, TableData Data)> tables, string said)
    {
        lock (_lock)
        {
            var more = new JsonObject();
            foreach (var (name, data) in tables)
            {
                _made[name] = (Kept.Of(data), said);
                if (_shown?.Add(name) == true) more[name] = Json(name, _made[name].Data, said);
            }
            return more.Count > 0 ? more : null;
        }
    }

    /// <summary>Keeps tables of the program's own that were read before the others, its design's; what is to be put with the pack on the model, as <see cref="Add"/>.</summary>
    internal JsonObject? Own(IEnumerable<(string Name, TableData Data)> tables)
    {
        lock (_lock)
        {
            var more = new JsonObject();
            foreach (var (name, data) in tables)
            {
                _own[name] = Kept.Of(data);
                if (_shown?.Add(name) == true) more[name] = Json(name, _own[name], null);
            }
            return more.Count > 0 ? more : null;
        }
    }

    /// <summary>Keeps the tables a pack was shown with that were made here (they say so).</summary>
    internal void Keep(JsonObject pack)
    {
        static List<string> Texts(JsonNode? row) => (row as JsonArray ?? []).Select(v => v?.ToString() ?? "").ToList();
        lock (_lock)
        {
            foreach (var (name, t) in pack["tables"] as JsonObject ?? [])
                if (t?["said"]?.ToString() is { } said && t["rows"] is JsonArray rows) _made.TryAdd(name, (new(Texts(t["fields"]), System.Text.Json.JsonSerializer.SerializeToElement(rows)), said));
        }
        Into(pack);
    }

    /// <summary>Which rows the model's tables have of its nonlinear cases (<see cref="SolvedResults.RowsAsked"/>), asked before the analysis.</summary>
    internal (int Static, int Direct) NonlinearRows { get; set; }

    /// <summary>
    /// Makes the pier, spandrel, wall and story forces beside whatever the Run does next, once: <paramref name="files"/> is the model file the result
    /// files stand beside. Only ETABS has the four; a section cut's forces are made in each program that has cuts. Any trouble only means they come with the program's own.
    /// </summary>
    internal void Cuts(string files, OfflineEtabs model, CsiProgram program, bool designing, Action<List<(string Name, TableData Data)>, TimeSpan> ready, Action<string> say)
    {
        if (_cuts is not null || _stop) return;
        var etabs = program.Key == CsiProgram.Etabs.Key; // ETABS itself
        if (!etabs && program.Key != CsiProgram.Sap2000.Key && program.Key != CsiProgram.Safe.Key) return;
        var what = etabs ? "pier, wall and story forces" : program.Key == CsiProgram.Safe.Key ? "strips' forces and section cuts" : EarlyLinks.Any(model.Model) ? "section cuts', solids', planes', links' and joints' results" : EarlySolids.Any(model.Model) ? "section cuts', solids', planes' and joints' results" : "section cuts' and joints' results";
        _cuts = new Thread(() =>
        {
            try
            {
                var watch = Stopwatch.StartNew();
                var info = new OfflineEtabs(model.Model).Info();
                var cases = SolvedResults.CasesOf(model.Model);
                var loads = model.Model.LoadCases.Where(c => c.Name.Length > 0).DistinctBy(c => c.Name).ToDictionary(c => c.Name, EarlyResults.LoadsOf, StringComparer.Ordinal);
                if (SolvedResults.Early(files, Path.GetDirectoryName(files)!, cases, loads, info.Force, info.Length, out var why) is not { } solved) { say($"The {what} come with {program.Name}'s own tables ({why})."); return; }
                solved.GiveNonlinearRows(NonlinearRows.Static, NonlinearRows.Direct);
                var made = EarlyResults.Cuts(solved, model, program, designing ? EarlyResults.Automatic(model.Model) : [], () => _stop);
                if (_stop || made.Count == 0) return;
                ready(made, watch.Elapsed);
                if (etabs && made.FirstOrDefault(t => t.Name == "Story Forces").Data is { } sums && model.Stories().Select(s => s.Name).Except(sums.Rows.Select(r => r[0])).ToList() is { Count: > 0 } without)
                    say($"Story Forces of {string.Join(", ", without)} come with {program.Name}'s own table: walls there are joined on each other's edges.");
                if (made.Exists(t => t.Name == EarlyPlanes.Stresses) && EarlyPlanes.Without(solved, program) is { Length: > 0 } three) say(three);
                // a combination of a spectrum or a nonlinear load case, or one there is no room for: the program's own table has it
                var combos = model.Model.Combos.Count;
                // (the steps one by one and the stiffness have load cases only, in the program's own too)
                foreach (var g in made.Where(t => t.Name != "Story Stiffness" && !t.Name.EndsWith("(Step by Step)", StringComparison.Ordinal)).GroupBy(t => t.Data.Fields.ToList().IndexOf("CaseType") is var ct and >= 0 && t.Data.Fields.ToList().IndexOf("OutputCase") is var oc ? combos - t.Data.Rows.Where(r => r[ct] == "Combination").Select(r => r[oc]).Distinct().Count() : 0).Where(g => g.Key > 0))
                    say($"{string.Join(", ", g.Select(t => t.Name))}: {g.Key} of {combos} combinations come with {program.Name}'s own table.");
            }
            catch (OutOfMemoryException) { CsiProMax.Assistant.OutOfMemory.Free(); say($"The {what} come with {program.Name}'s own tables (not enough memory)."); }
            catch (Exception ex) { say($"The {what} come with {program.Name}'s own tables ({(ex is AggregateException a ? a.InnerException ?? ex : ex).Message})."); }
        }) { IsBackground = true, Name = "CSI ProMax pier and story forces" };
        _cuts.Start();
    }

    /// <summary>No more is made; waits for the load case being worked out, so the files are let go.</summary>
    /// <summary>
    /// Does something once nothing is made from the first results' files any more: the copies of a large building's files (about 5 GB) stayed on the disk
    /// until the Run's end, over 22 minutes (the PC's large Run, 2027-01-02). A while is left for a result just being read from them.
    /// </summary>
    internal void Afterwards(Action done) => new Thread(() =>
    {
        try { _cuts?.Join(); Thread.Sleep(Grace); done(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { } // the Run's end takes them away
    }) { IsBackground = true, Name = "CSI ProMax first results' files" }.Start();

    internal static TimeSpan Grace { get; set; } = TimeSpan.FromSeconds(10);

    internal void Stop()
    {
        _stop = true;
        if (_cuts is { } t && t != Thread.CurrentThread) t.Join(TimeSpan.FromMinutes(1));
    }

    /// <summary>
    /// The made tables held against the program's own once those are read, a line for each: how many values are the same. A value is the same within
    /// what the table shows (two decimals; a combination's parts are each rounded before they are added). <paramref name="but"/>: those held against it already.
    /// </summary>
    internal List<string> Against(JsonObject own, CsiProgram program, IReadOnlySet<string>? but = null)
    {
        var said = new List<string>();
        lock (_lock)
            foreach (var (name, t) in _made)
                if (own[name] is JsonObject table && table["said"] is null && table["rows"] is JsonArray rows && !(but?.Contains(name) == true) && Compare(name, t.Data, table, rows, program) is { } got) said.Add(got.Line);
        return said;
    }

    /// <summary>A table made so far, its rows as the program's own come; null when it was not made.</summary>
    internal TableData? Made(string name)
    {
        Kept t;
        lock (_lock) { if (!_made.TryGetValue(name, out var held)) return null; t = held.Data; }
        return new TableData(t.Fields, PackRows.Texts(JsonArray.Create(t.Rows)));
    }

    /// <summary>Some rows made here held against the program's own of the same load cases: whether every value is the same and no row is missing on either side.</summary>
    internal static (bool Same, int Values, string Line) Proof(string name, TableData mine, TableData own, CsiProgram program) =>
        Json(name, own, null) is var table && Compare(name, Kept.Of(mine), table, table["rows"]!.AsArray(), program) is { } got ? got : (false, 0, $"{name}: not known how to compare it");

    private static (bool Same, int Values, string Line)? Compare(string name, Kept data, JsonObject table, JsonArray rows, CsiProgram program)
    {
        var fields = (table["fields"] as JsonArray ?? []).Select(f => f?.ToString() ?? "").ToList();
        var mine = data.Fields.ToList();
        var first = mine.FindIndex(f => f is "P" or "FX" or "GlobalFX" or "F1" or "S11" or "E11" or "Period" or "Drift" or "Max Drift" or "Maximum" or "ShearX" or "U1" or "UX" or "Static" or "DampRatio" or "Pressure");
        var forces = first >= 0 && mine[first] is "P" or "FX" or "GlobalFX" or "F1";
        // a model without steps has no columns for them in the program's table
        var at = mine.Select(f => fields.IndexOf(f)).ToList();
        int oc = mine.IndexOf("CaseType");
        if (first < 0) return null;
        if (at.Skip(first).Any(i => i < 0)) return (false, 0, $"{name}: other columns ({string.Join(" ", fields)})");
        string Key(Func<int, string> v) => string.Join("\u0001", Enumerable.Range(0, first).Where(i => i != oc).Select(i => mine[i] == "Station" ? StepRows.Place(v(i)) : v(i)));
        var by = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var r in PackRows.Each(JsonArray.Create(data.Rows))) by.TryAdd(Key(i => r[i]), r);
        int values = 0, same = 0, absent = 0; string? odd = null; var others = 0;
        foreach (var r in PackRows.Each(rows))
        {
            string Own(int i) => i < 0 || at[i] < 0 || at[i] >= r.Length ? "" : r[at[i]];
            if (!by.Remove(Key(Own), out var m)) { absent++; continue; }
            static double N(string v) => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : 0;
            var most = Enumerable.Range(first, mine.Count - first).Max(i => Math.Abs(N(Own(i))));
            var close = (Own(oc) == "Combination" ? 0.02 : 0.0051) + (name == EarlyStrips.Name ? EarlyStrips.Rough : 1e-9) * most;
            for (var i = first; i < mine.Count; i++)
            {
                if (Own(i).Length == 0) continue;
                double a = N(m[i]), b = N(Own(i));
                if (!forces && (mine[i] is "Label" or "X" or "Y" or "Z" || mine[i].StartsWith("Max Loc", StringComparison.Ordinal))) continue; // which of several joints alike is named
                if (mine[i].StartsWith("DirCos", StringComparison.Ordinal)) continue; // a solid's directions: either way along a line, and any way where two values are one
                if (mine[i] == "Ratio" && (m[i].Length == 0 || b > 1e6)) continue; // over nothing
                values++;
                if (name == EarlyStrips.Name && mine[i] is "CutWidth" or "GlobalX" or "GlobalY" or "GlobalZ" && Math.Abs(a - b) <= 1e-5 * Math.Abs(b) + StepRows.LastDigit(Own(i))) { same++; continue; } // a place, not a force
                // the others are shown to digits of their own, a stiffness and a ratio over values that are
                var near = mine[i] == "SAngle" ? 1e-4 : name is EarlySolids.Strains or EarlySolids.Stresses or EarlyPlanes.Stresses ? (name == EarlySolids.Strains ? 1e-12 : 1e-6) + (b == 0 ? 0 : StepRows.LastDigit(Own(i))) + 1e-6 * Enumerable.Range(first, name == EarlyPlanes.Stresses ? 4 : 6).Max(k => Math.Abs(N(Own(k)))) : forces ? close + 2e-6 * Math.Abs(b) : mine[i] == "Ratio" ? 2e-3 * Math.Abs(b) + 1.1e-3 : 1e-5 * Math.Abs(b) + 1.1 * Digit(Own(i));
                if (name == "Story Stiffness" && mine[i].StartsWith("Shear", StringComparison.Ordinal)) near += 1e-3; // a shear of nothing: 0 here, 4.166E-05 in ETABS's own table // ETABS itself
                    if (Math.Abs(a - b) <= near) same++; else if (others++ < 6) odd += (odd is null ? "" : "; ") + $"{string.Join(" ", m.Take(first).Where(x => x.Length > 0))} {mine[i]}: {m[i]}, {program.Name} {Own(i)}";
            }
        }
        return (same == values && absent == 0 && by.Count == 0, values, $"{name}: {same:N0} of {values:N0} values made from the files are {program.Name}'s own; {absent:N0} rows only in {program.Name}'s table, {by.Count:N0} only in the made one{(odd is null ? "" : $"; first other value: {odd}")}");
        // one of the last digit shown; the program gives small ones in powers of ten
        static double Digit(string v) => v.IndexOf('E') is > 0 and var e && int.TryParse(v[(e + 1)..], out var p) ? Math.Pow(10, Math.Min(p - Math.Max(0, e - v.IndexOf('.') - 1) * (v.Contains('.') ? 1 : 0), -6)) is var d ? Math.Max(d, 1e-6) : 1 : v.IndexOf('.') is >= 0 and var dot ? Math.Pow(10, -Math.Max(3, v.Length - dot - 1)) : 1e-3;
    }
}
