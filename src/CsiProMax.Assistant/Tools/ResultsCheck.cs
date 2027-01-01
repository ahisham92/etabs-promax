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
                gaps.Add($"'{t.Name}': not in the results" + (cut.Contains(t.Name) && IsFrameDesignForces(t.Name) ? NotAsked(e.Program.Name) : cut.Contains(t.Name) ? ", ended by the results time limit" : full.Contains(t.Name) ? ", over the pack's rows" : said is not null ? ": " + said : "."));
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
    public static List<string> ReadCutForCases(ICsiLink e, JsonObject content, Action<string>? say = null, bool? slow = null, IReadOnlyDictionary<string, Combos.Def>? buildCombos = null)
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
            if (tables.ContainsKey(name) || IsFrameDesignForces(name)) continue; // those stay named as not read
            // The forces the walls are designed for are of the design's combinations: asked for the load cases, ETABS took 143 s for no row at all.
            var forces = IsDesignForces(name);
            say?.Invoke($"Reading {name} for the {(forces ? "combinations" : "load cases")}");
            JsonObject got;
            // The frame stresses had the whole results time before they were left to this turn (FrameStresses, 2026-12-31).
            using var most = SlowTurn(name) > 0 ? Pack.Within(FrameStresses.Is(name) ? Pack.LargeMostTime : SlowMost) : null;
            using var longer = SlowTurn(name) == 2 || forces ? Longer(e, DirectionMost) : null;
            try { got = forces ? Pack.ReadLater(e, [name], [], e.Combos(), notes, tables) : Pack.ReadLater(e, [name], Pack.ModalOnly(new TableName(name, name, false), tables) ?? cases, [], notes, tables); }
            catch (EtabsException ex) { notes.Add($"'{name}' could not be read for the load cases ({ex.Message})."); continue; }
            if (got[name] is not JsonObject table) continue;
            if (forces && table["rows"] is not JsonArray { Count: > 0 }) continue; // stays named as not read, never an empty table
            got.Remove(name);
            // Its combinations are built from the load cases, as those of the tables read in time are: the large model's "Pier Forces" was
            // read here and had no combination at all (2026-12-31).
            if (buildCombos is { Count: > 0 } && Combos.IsSumTable(name)) table = WithCombos(e, name, table, buildCombos, manifest, notes);
            tables[name] = table;
            done.Add(name);
        }
        notes.AddRange(ComEtabs.TakeCuts());
        if (done.Count > 0)
        {
            var left = cutList.Select(n => n?.ToString() ?? "").Where(n => !done.Contains(n)).ToList();
            manifest.Remove("left_out_for_time");
            if (left.Count > 0) manifest["left_out_for_time"] = new JsonArray(left.Select(n => (JsonNode)n).ToArray());
            var byCase = done.Where(n => !IsDesignForces(n)).ToList();
            if (byCase.Count > 0)
            {
                manifest["cases_only"] = new JsonArray(byCase.Select(n => (JsonNode)n).ToArray());
                notes.Add($"Read for the load cases only, after the time limit ended them: {string.Join(", ", byCase)}. Their combinations are built from the load cases (Ahmed 2026-12-02).");
            }
        }
        if (notes.Count > 0)
        {
            if (manifest["notes"] is not JsonArray all) manifest["notes"] = all = [];
            foreach (var n in notes) all.Add((JsonNode)n);
        }
        return done;
    }

    /// <summary>A sum table's rows for the load cases with every combination of the model built from them, named in the manifest as built.</summary>
    internal static JsonObject WithCombos(ICsiLink e, string name, JsonObject table, IReadOnlyDictionary<string, Combos.Def> defs, JsonObject manifest, List<string> notes, IReadOnlyCollection<string>? none = null)
    {
        static string[] Texts(JsonNode? row) => (row as JsonArray ?? []).Select(v => v?.ToString() ?? "").ToArray();
        var combos = e.Combos();
        var given = new TableData(Texts(table["fields"]), (table["rows"] as JsonArray ?? []).Select(Texts).ToList());
        // Those that add nonlinear load cases step by step are asked of the program, and go in beside the load cases (Combos.Whole).
        var oc = given.Fields.ToList().IndexOf("OutputCase");
        if (oc >= 0 && Combos.Whole(defs).Where(c => combos.Contains(c) && !given.Rows.Any(r => r[oc] == c)).ToList() is { Count: > 0 } asked)
            try
            {
                if (Pack.ReadLater(e, [name], [], asked, notes)[name] is JsonObject more && more["rows"] is JsonArray { Count: > 0 } rows)
                {
                    var all = new TablePieces();
                    all.Add(given);
                    all.Add(new TableData(Texts(more["fields"]), rows.Select(Texts).ToList()));
                    given = all.Whole();
                }
            }
            catch (EtabsException ex) { notes.Add($"'{name}' could not be read for {asked.Count} combinations ({ex.Message})."); }
        var data = Combos.WithCombos(given, defs, combos, notes, name, none);
        if (manifest["combinations_built"] is not JsonArray built) manifest["combinations_built"] = built = [];
        if (!Names(built).Contains(name)) built.Add((JsonNode)name);
        var whole = Pack.TableJson(name, data, int.MaxValue, notes, null);
        if (none is { Count: > 0 }) whole["no_rows"] = new JsonArray(none.Select(c => (JsonNode)c).ToArray());
        return whole;
    }

    /// <summary>
    /// The tables of sums the time for one table ended part way: the load cases left out are asked for once more, and the combinations
    /// built again from them all. Of the large model's 111 load cases "Diaphragm Forces" was read for 56 in its 3 minutes, and none
    /// of the combinations with one of the others could be built (2026-12-31). The names of those that got more.
    /// </summary>
    public static List<string> ReadLeftCases(ICsiLink e, JsonObject content, IReadOnlyDictionary<string, Combos.Def> defs, Action<string>? say = null)
    {
        if (content["manifest"] is not JsonObject manifest || content["tables"] is not JsonObject tables || manifest["notes"] is not JsonArray said) return [];
        var done = new List<string>();
        var ran = new HashSet<string>(StringComparer.Ordinal);
        var loaded = new HashSet<string>(StringComparer.Ordinal);
        var names = (tables["Base Reactions"]?["fields"] as JsonArray ?? []).Select(f => f?.ToString() ?? "").ToList();
        if (tables["Base Reactions"] is JsonObject bases && names.IndexOf("OutputCase") is var case0 && case0 >= 0)
            foreach (var r in (bases["rows"] as JsonArray ?? []).OfType<JsonArray>())
            {
                var c = r[case0]?.ToString() ?? "";
                ran.Add(c);
                // The case's own columns are words and step numbers; a force other than 0 follows them.
                if (Enumerable.Range(0, r.Count).Any(i => i < names.Count && names[i] is "FX" or "FY" or "FZ" or "MX" or "MY" or "MZ" or "GlobalFX" or "GlobalFY" or "GlobalFZ" && double.TryParse(r[i]?.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && Math.Abs(v) > 1e-9)) loaded.Add(c);
            }
        foreach (var name in tables.Select(t => t.Key).Where(Combos.IsSumTable).ToList())
        {
            var cut = said.Where(n => n?.ToString() is { } s && s.StartsWith($"'{name}' was read for ", StringComparison.Ordinal)).ToList();
            // Or its combinations were not all built: a load case the program lists nothing for looks like one not read until it is asked for.
            var unbuilt = said.Where(n => n?.ToString() is { } s && s.StartsWith($"'{name}': ", StringComparison.Ordinal) && (s.Contains(" combinations not built ", StringComparison.Ordinal) || s.Contains(" combinations left out,", StringComparison.Ordinal))).ToList();
            if (cut.Count + unbuilt.Count == 0 || tables[name] is not JsonObject table || table["left_out"] is not null) continue;
            var fields = (table["fields"] as JsonArray ?? []).Select(f => f?.ToString() ?? "").ToList();
            int oc = fields.IndexOf("OutputCase"), ct = fields.IndexOf("CaseType");
            if (oc < 0 || ct < 0) continue;
            var rows = (table["rows"] as JsonArray ?? []).Select(r => (r as JsonArray ?? []).Select(v => v?.ToString() ?? "").ToArray()).Where(r => r[ct] != "Combination").ToList();
            var have = rows.Select(r => r[oc]).ToHashSet(StringComparer.Ordinal);
            // Those with a reaction first: the others most often have no row at all. Not the ones the program makes for itself ("~P-Delta",
            // "~LLRF"), which it lists in none of its tables: the large model's were named as not read (2026-12-31).
            var left = NumericResults.Shown(e.LoadCases(), ran).Where(c => !have.Contains(c)).OrderBy(c => loaded.Contains(c) ? 0 : 1).ToList();
            if (left.Count == 0) continue;
            say?.Invoke($"Reading {name} for the {left.Count} load cases there was no time for");
            var notes = new List<string>();
            // Some at a time: in one call ETABS did not come back in 3 minutes from "Diaphragm Forces" for 91 load cases, and every check
            // after it was lost. The columns are put together by name: the load cases with steps have two more than the others (2026-12-31).
            var all = new TablePieces();
            all.Add(new TableData(fields, rows));
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var read = 0;
            var none = new List<string>();
            // The time limit left out the last 8 load cases of the large model, none with a load, and the table was named as not whole (2026-12-31):
            // when what is left fits in one call and has no load, it is asked for all the same.
            bool Last(int at) => left.Count - at <= LeftAtOnce && !left.Skip(at).Any(loaded.Contains);
            // One read session for them all: else the program is asked for its list of tables again before each of the calls.
            using var session = PackSession.Start(e);
            for (; read < left.Count && (watch.Elapsed < LeftMost || Last(read)); read += LeftAtOnce)
            {
                if (read > 0) say?.Invoke($"Reading {name}: {read} of the {left.Count} load cases left are in");
                JsonObject got;
                try { got = Pack.ReadLater(e, [name], left.Skip(read).Take(LeftAtOnce).ToList(), [], notes, tables); }
                catch (EtabsException ex) { notes.Add($"'{name}' could not be read for more load cases ({ex.Message})."); break; }
                if (got[name] is not JsonObject more) break; // why not is in the notes
                if (more["rows"] is JsonArray { Count: > 0 } some) all.Add(new TableData((more["fields"] as JsonArray ?? []).Select(f => f?.ToString() ?? "").ToList(), some.Select(r => (r as JsonArray ?? []).Select(v => v?.ToString() ?? "").ToArray()).ToList()));
                if (ComEtabs.TakeCuts() is { Count: > 0 } cuts) { notes.AddRange(cuts); break; }
                var came = all.Whole() is var now && now.Fields.ToList().IndexOf("OutputCase") is var col ? now.Rows.Select(r => r[col]).ToHashSet(StringComparer.Ordinal) : [];
                // One that ran (it has base reactions) and gives no row has no load.
                none.AddRange(left.Skip(read).Take(LeftAtOnce).Where(c => !came.Contains(c) && ran.Contains(c)));
            }
            if (read == 0) { foreach (var n in notes) said.Add((JsonNode)n); continue; }
            foreach (var n in cut.Concat(unbuilt)) said.Remove(n);
            if (left.Skip(read).ToList() is { Count: > 0 } not)
                notes.Add($"'{name}' was read for {have.Count + left.Count - not.Count} of {have.Count + left.Count} load cases; left out: {string.Join(", ", not.Take(12))}{(not.Count > 12 ? $" and {not.Count - 12} more" : "")}. Open it in {e.Program.Name} for those.");
            tables[name] = WithCombos(e, name, Pack.TableJson(name, all.Whole(), int.MaxValue, notes, null), defs, manifest, notes, none);
            foreach (var n in notes) said.Add((JsonNode)n);
            done.Add(name);
        }
        return done;
    }

    /// <summary>How long the load cases left out of one table may take: the large model's 110 of "Diaphragm Forces" took 6.4 minutes, and 80 of them 8.7 with other work on the PC (2026-12-31).</summary>
    internal static TimeSpan LeftMost { get; set; } = TimeSpan.FromMinutes(12);

    /// <summary>The load cases left out asked for in one call: at up to 3.5 s each, well within the 3 minutes a call is waited for.</summary>
    private const int LeftAtOnce = 20;

    /// <summary>
    /// The design tables the program has rows in that the results do not hold. ETABS listed the large model's pier design summary as
    /// empty just after its walls were designed from the menu, and gave its 704 rows later (2026-12-31): so the list is asked for
    /// once more when all else is read. The names of those read now.
    /// </summary>
    public static List<string> ReadLateDesigns(ICsiLink e, JsonObject content, IReadOnlyList<TableName> known, Action<string>? say = null)
    {
        if (content["tables"] is not JsonObject tables) return [];
        var late = known.Where(t => !t.Empty && DesignResults.IsDesignTable(t.Name) && !tables.ContainsKey(t.Name)).DistinctBy(t => t.Key).ToList();
        var done = new List<string>();
        var notes = new List<string>();
        var manifest = content["manifest"] as JsonObject;
        foreach (var t in late)
        {
            if (manifest?["read_rows"]?[t.Name] is not null) continue; // read already, and without rows
            say?.Invoke("Reading " + t.Name);
            try { if (Pack.ReadLater(e, [t.Name], e.LoadCases(), e.Combos(), notes, tables)[t.Name] is JsonObject { } got && got["rows"] is JsonArray { Count: > 0 }) { tables[t.Name] = got.DeepClone(); done.Add(t.Name); } }
            catch (EtabsException ex) { notes.Add($"'{t.Name}' could not be read ({ex.Message})."); }
        }
        if (manifest is null) return done;
        foreach (var family in done.Select(DesignResults.FamilyOf).OfType<DesignResults.Family>().DistinctBy(f => f.Key))
        {
            if (manifest["design"] is not JsonObject design) manifest["design"] = design = [];
            design[family.Key] ??= new JsonObject { ["name"] = family.Name, ["from"] = new JsonArray("the program's design tables") };
            if (design["not_run"] is JsonArray waiting)
            {
                foreach (var w in waiting.Where(n => n?.ToString() == family.Name).ToList()) waiting.Remove(w);
                if (waiting.Count == 0) design.Remove("not_run");
            }
            // What told the engineer to run that design is no longer so.
            if (manifest["notes"] is JsonArray told) foreach (var n in told.Where(n => n?.ToString() == Pack.HowToGet(family, e.Program)).ToList()) told.Remove(n);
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
        : IsDesignForces(name) || Pack.Later(new TableName(name, name, false)) ? 1 : 0;

    /// <summary>"Design Forces - Piers" and the like: rows of the design's combinations, none of a load case. A large model's are slow, so they are read last (2026-12-31).</summary>
    internal static bool IsDesignForces(string name) => name.StartsWith("Design Forces - ", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The forces the beams, columns and braces are designed for. A large model's are never asked for in a Run: ETABS did not come back
    /// from the beams' in over 5 minutes (2027-01-01), nor in 3 when asked for the load cases alone, for which it has no row (2026-12-31),
    /// so asking for fewer at a time does not help, and no table after it is answered until it is done. The design's own results are read.
    /// </summary>
    internal static bool IsFrameDesignForces(string name) => IsDesignForces(name) && name["Design Forces - ".Length..].Trim() is { } of &&
        (of.Equals("Beams", StringComparison.OrdinalIgnoreCase) || of.Equals("Columns", StringComparison.OrdinalIgnoreCase) || of.Equals("Braces", StringComparison.OrdinalIgnoreCase));

    /// <summary>What is said of them, with the way to see them.</summary>
    internal static string NotAsked(string program) => $", as {program} takes many minutes for it on a model of this size: open the run copy in {program} to see it";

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
