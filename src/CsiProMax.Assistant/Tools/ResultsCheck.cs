using System.Globalization;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// What an Engine run brought back, against what the program holds, made at the end of the run while the program is
/// still open (Ahmed 2026-12-02: "we need to find a way for the results to return as a whole without missing anything").
/// It reads nothing large again: it takes the program's table list and the rows the program said it gave, and the load
/// cases the numeric reads could not bring, and names every gap in "results check.txt" beside the run copy.
/// </summary>
internal static class ResultsCheck
{
    /// <summary>The file beside the run copy that the check is written to.</summary>
    public const string FileName = "results check.txt";

    public sealed record Result(bool Whole, int Gaps, List<string> Lines);

    /// <summary>
    /// The check. <paramref name="numericMissing"/>: the load cases the numeric reads did not bring ("call for case: why");
    /// <paramref name="numericFailed"/>: the calls that did not work at all (their tables were read as tables);
    /// <paramref name="numericCalls"/>: the calls whose tables are in the results folder, not the pack;
    /// <paramref name="known"/>: the program's table list when it was read before (the program may not answer any more).
    /// </summary>
    public static Result Run(ICsiLink e, JsonObject content, IReadOnlyList<string> numericMissing, IReadOnlyList<string> numericFailed, IReadOnlySet<string> numericCalls, IReadOnlyList<TableName>? known = null)
    {
        var tables = content["tables"] as JsonObject ?? [];
        var manifest = content["manifest"] as JsonObject ?? [];
        var given = manifest["read_rows"] as JsonObject ?? [];
        var notes = (manifest["notes"] as JsonArray ?? []).Select(n => n?.ToString() ?? "").ToList();
        var cut = Names(manifest["left_out_for_time"]);
        var full = Names(manifest["left_out_tables"]);
        var deferred = Names(manifest["deferred"]);
        var gaps = new List<string>();
        var counted = 0;
        foreach (var t in (known ?? e.Tables()).DistinctBy(t => t.Key))
        {
            if (t.Empty || PackTables.Kind(t) != "result" && !DesignResults.IsDesignTable(t.Name) && !DesignResults.IsWallTable(t.Name)) continue;
            counted++;
            // Joint and member results kept in the results folder: their load cases are checked below.
            if (Pack.Later(t) && NumericResults.CallFor(t.Name) is { } call && numericCalls.Contains(call)) continue;
            var held = tables[t.Name] as JsonObject;
            var said = notes.FirstOrDefault(n => (n.Contains($"'{t.Key}'", StringComparison.Ordinal) || n.Contains($"'{t.Name}'", StringComparison.Ordinal))
                && (n.Contains("left out", StringComparison.Ordinal) || n.Contains("stopped at", StringComparison.Ordinal) || n.Contains("' is without ", StringComparison.Ordinal) || n.Contains("could not be read", StringComparison.Ordinal)));
            if (held is null)
            {
                // Read and empty for these load cases and combinations: nothing to bring.
                if (given[t.Name] is not null) continue;
                // Read when it is shown, from the analysed copy (a large model with the numeric reads off).
                if (deferred.Contains(t.Name)) continue;
                gaps.Add($"'{t.Name}': not in the results" + (cut.Contains(t.Name) ? ", ended by the results time limit" : full.Contains(t.Name) ? ", over the pack's rows" : said is not null ? ": " + said : "."));
                continue;
            }
            if (held["left_out"] is { } lost) { gaps.Add($"'{t.Name}': {lost} rows left out"); continue; }
            if (said is not null) { gaps.Add($"'{t.Name}': {said}"); continue; }
            var have = (held["rows"] as JsonArray)?.Count ?? 0;
            if (given[t.Name]?.GetValue<int>() is int rows && have < rows) gaps.Add($"'{t.Name}': {have:N0} of {rows:N0} rows kept");
        }
        // An analysed model has result tables with rows, its base reactions at the least. SAP2000 had stopped answering its tables
        // after a text import that failed: it listed them all as empty, and three Runs said that every result came back (2026-12-31).
        if (counted == 0) gaps.Add(NoAnswer(e.Program.Name));
        foreach (var f in numericFailed) gaps.Add("Not read by numbers, read as a table instead: " + f);
        foreach (var m in numericMissing) gaps.Add("Not read: " + m);
        var lines = new List<string>
        {
            $"Results check, {DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}, {e.Program.Name}: {counted} result and design tables with data" +
            (numericCalls.Count > 0 ? $", joint and member results by numbers ({string.Join(", ", numericCalls)})" : "") + ".",
        };
        lines.AddRange(gaps.Count == 0 ? ["Every result the program holds came back."] : gaps);
        return new Result(gaps.Count == 0, gaps.Count, lines);
    }

    /// <summary>What is said when the program gives no result table of a model it analysed.</summary>
    internal static string NoAnswer(string program) =>
        $"{program} gave no result table at all, though it analysed the model: it does not answer its tables any more. Close {program}, start it again and run the model again.";

    /// <summary>
    /// The result tables the results time limit ended (manifest "left_out_for_time"), read again for the load cases only,
    /// which the program gives fast: the slow part of such a table is the program working out every combination (Ahmed's
    /// model, 2026-11-29: "Diaphragm Forces" 2 h 27 min with its 497 combinations, under 5 s for one load case). Put into
    /// the pack's tables, named in its manifest ("cases_only") and notes; the names of those read.
    /// </summary>
    /// <param name="slow">Only the tables a large model's program may not come back from (<see cref="SlowTurn"/>), or only the others; null for all.</param>
    public static List<string> ReadCutForCases(ICsiLink e, JsonObject content, Action<string>? say = null, bool? slow = null)
    {
        var manifest = content["manifest"] as JsonObject;
        if (manifest?["left_out_for_time"] is not JsonArray { Count: > 0 } cutList) return [];
        var tables = content["tables"] as JsonObject ?? [];
        var cases = e.LoadCases();
        if (cases.Count == 0) return [];
        var notes = new List<string>();
        var done = new List<string>();
        foreach (var name in cutList.Select(n => n?.ToString() ?? "").Where(n => n.Length > 0).Distinct(StringComparer.Ordinal)
            .Where(n => slow is null || slow == SlowTurn(n) > 0)
            .OrderBy(SlowTurn).ThenBy(n => Pack.ModalTurn(new TableName(n, n, false), tables)).ToList())
        {
            if (tables.ContainsKey(name)) continue;
            say?.Invoke($"Reading {name} for the load cases");
            JsonObject got;
            using var most = SlowTurn(name) > 0 ? Pack.Within(SlowMost) : null;
            using var longer = SlowTurn(name) == 2 ? Longer(e, DirectionMost) : null;
            try { got = Pack.ReadLater(e, [name], Pack.ModalOnly(new TableName(name, name, false), tables) ?? cases, [], notes, tables); }
            catch (EtabsException ex) { notes.Add($"'{name}' could not be read for the load cases ({ex.Message})."); continue; }
            if (got[name] is not JsonObject table) continue;
            got.Remove(name);
            tables[name] = table;
            done.Add(name);
        }
        notes.AddRange(ComEtabs.TakeCuts());
        if (done.Count > 0)
        {
            var left = cutList.Select(n => n?.ToString() ?? "").Where(n => !done.Contains(n)).ToList();
            manifest.Remove("left_out_for_time");
            if (left.Count > 0) manifest["left_out_for_time"] = new JsonArray(left.Select(n => (JsonNode)n).ToArray());
            manifest["cases_only"] = new JsonArray(done.Select(n => (JsonNode)n).ToArray());
            notes.Add($"Read for the load cases only, after the time limit ended them: {string.Join(", ", done)}. Their combinations are built from the load cases (Ahmed 2026-12-02).");
        }
        if (notes.Count > 0)
        {
            if (manifest["notes"] is not JsonArray all) manifest["notes"] = all = [];
            foreach (var n in notes) all.Add((JsonNode)n);
        }
        return done;
    }

    /// <summary>
    /// Where a table stands among those a large model's program is slow to give: 0 for one it gives fast. ETABS took
    /// 9 minutes for "Joint Design Reactions" of a large model, over 11 for "Joint Drifts" and over 2 for "Modal Direction
    /// Factors", and did not come back in 3 from "Joint Displacements (Including Internal Mesh Joints)" for one load case;
    /// after that no call was answered. So every table of the joints and members is read last, that one last of all
    /// (the large timed runs of 2026-12-24).
    /// </summary>
    internal static int SlowTurn(string name) =>
        name.Contains("Internal Mesh", StringComparison.OrdinalIgnoreCase) ? 3
        : name.Equals("Modal Direction Factors", StringComparison.OrdinalIgnoreCase) ? 2
        : Pack.Later(new TableName(name, name, false)) ? 1 : 0;

    /// <summary>
    /// How long one table of <see cref="SlowTurn"/> may take; the load cases it had no time for are named. The joint and
    /// member results themselves are in by then, and a run is not held for one more table of them (2026-12-24).
    /// </summary>
    internal static TimeSpan SlowMost { get; set; } = TimeSpan.FromMinutes(3);

    /// <summary>
    /// How long the program may take for "Modal Direction Factors", one call that can't be read in parts: ETABS came back with a
    /// large model's in 134, 266 and 268 seconds (timed runs of 2026-12-23 and 24), and an ordinary call is given up after 180,
    /// so the table was lost, and every table after it.
    /// </summary>
    internal static TimeSpan DirectionMost { get; set; } = TimeSpan.FromMinutes(7);

    /// <summary>A link that waits longer for one call, until disposed.</summary>
    internal static IDisposable? Longer(ICsiLink link, TimeSpan most)
    {
        if (link is not ComEtabs com || com.CallLimit >= most) return null;
        var was = com.CallLimit;
        com.CallLimit = most;
        return new Back(() => com.CallLimit = was);
    }

    private sealed class Back(Action work) : IDisposable { public void Dispose() => work(); }

    private static HashSet<string> Names(JsonNode? node) =>
        (node as JsonArray ?? []).Select(n => n?.ToString() ?? "").Where(n => n.Length > 0).ToHashSet(StringComparer.Ordinal);
}
