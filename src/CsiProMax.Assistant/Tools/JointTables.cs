using System.Globalization;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// Two joint tables a large model's program is slow to give, made from the joint results already read as numbers. ETABS took
/// 16 minutes for "Joint Drifts" and 9 for "Joint Design Reactions" of Ahmed's large model (timed runs of 2026-12-24). On our
/// small model both are the numbers it had given: the design reactions are the joint reactions, and a drift is the
/// difference of a joint's displacement and that of the joint with its label a story below, over the height, without sign.
/// The run reads one load case of each table from the program and compares every value; a table with one that differs is
/// left to the program as before. Load cases only the program has (spectra) are read and kept, then as many of the others as
/// fit in the time, one of several steps first (its drifts are the largest and smallest of each step's own); the rest are
/// made and say "not proven". Only for tables the run's time limit ended. Their combinations (Ahmed 2026-12-24, results go on):
/// ETABS's own rows of the small model show that a linear combination's drift is that of its combined displacements, and an
/// envelope's largest and smallest are of its parts' drifts with their sign, written without it (so a row "Max" can hold
/// less than the row "Min"); the design reactions add up as the reactions do.
/// </summary>
internal static class JointTables
{
    private const string StateFile = "joint tables.json", OwnFolder = "joint tables";

    /// <summary>What was made of the run before of the same analysis is made again: a combination the program is asked for whole may have changed since.</summary>
    internal static void Forget(string folder) => File.Delete(Path.Combine(folder, StateFile));
    private const string Places = "Joint Assignments - Summary";
    private static readonly string[] Drifts = ["DispX", "DispY", "DriftX", "DriftY"], Reactions = ["FX", "FY", "FZ", "MX", "MY", "MZ"];
    private static readonly string[] Keys = ["Story", "Label", "UniqueName", "OutputCase", "StepType", "StepNumber"];

    /// <summary>The joint a row is of, the one below it ("" for a table that needs none) and the height between them.</summary>
    internal sealed record Place(string Story, string Label, string Name, string Below, double Height);

    /// <summary>The numbers a table is made from; null for a table that is not made here.</summary>
    internal static string? Call(string table) => ResultTools.Norm(table) switch { "jointdrifts" => "JointDispl", "jointdesignreactions" => "JointReact", _ => null };

    private static bool IsDrift(string table) => Call(table) == "JointDispl";

    /// <summary>
    /// Makes the tables the time limit ended (<see cref="ResultsCheck.ReadCutForCases"/> would read them) shown from the
    /// results folder, when the program's own rows of one load case are the same. What was found, in words.
    /// </summary>
    internal static List<string> Make(ICsiLink link, JsonObject content, string folder, IReadOnlySet<string> calls, Action<string>? say = null, IReadOnlyDictionary<string, Combos.Def>? defs = null)
    {
        var said = new List<string>();
        if (content["manifest"] is not JsonObject manifest || manifest["left_out_for_time"] is not JsonArray cut) return said;
        if (NumericResults.Index(folder) is not { } index || SolvedResults.Of(folder) is not { } solved) return said;
        var state = State(folder, index.Stamp) ?? new JsonObject { ["stamp"] = index.Stamp, ["tables"] = new JsonObject() };
        foreach (var name in cut.Select(n => n?.ToString() ?? "").Where(n => Call(n) is { } c && calls.Contains(c)).Distinct(StringComparer.Ordinal).ToList())
        {
            if (!Serves(folder, index.Stamp, name))
            {
                say?.Invoke($"Checking {name}, made from the joint results, against {link.Program.Name}");
                if (One(link, content, folder, index.Cases, solved, name, said, defs) is not { } made) continue;
                ((JsonObject)state["tables"]!)[ResultTools.Norm(name)] = made;
                File.WriteAllText(Path.Combine(folder, StateFile), state.ToJsonString());
            }
            for (var i = cut.Count - 1; i >= 0; i--) if (cut[i]?.ToString() == name) cut.RemoveAt(i);
            if (manifest["deferred"] is not JsonArray later) manifest["deferred"] = later = [];
            if (!later.Any(n => n?.ToString() == name)) later.Add((JsonNode)name);
        }
        if (cut.Count == 0) manifest.Remove("left_out_for_time");
        return said;
    }

    /// <summary>
    /// The combinations of a table the program gave in the run, which was asked for the load cases only: a small model's Joint Drifts and Joint Design
    /// Reactions had none, and nothing said so (0.5.3's test, 2027-01-02, fault F20). Each is made from the joint results where the program's own of its
    /// kind is the same, and is read from the program where not, in the time there is. What was found, in words; one not had begins "Not read: ".
    /// </summary>
    internal static List<string> Combine(ICsiLink link, JsonObject content, string folder, IReadOnlyDictionary<string, Combos.Def> defs, Action<string>? say = null)
    {
        var said = new List<string>();
        if (defs.Count == 0 || content["tables"] is not JsonObject tables) return said;
        var index = NumericResults.Index(folder);
        var solved = SolvedResults.Of(folder);
        foreach (var name in tables.Select(t => t.Key).Where(n => Call(n) is not null).ToList())
        {
            if (tables[name] is not JsonObject table || table["rows"] is not JsonArray rows || table["fields"] is not JsonArray titles) continue;
            var given = new TableData([.. titles.Select(f => f!.ToString())], PackRows.Texts(rows));
            var all = given.Rows.ToList(); // as texts: half a million rows as JSON objects took over 3 GB (F133, 2027-01-02)
            int of = Field(given.Fields, "OutputCase"), kind = Field(given.Fields, "CaseType");
            if (of < 0 || given.Rows.Count == 0) continue;
            var there = given.Rows.Select(r => r[of]).ToHashSet(StringComparer.Ordinal);
            var wanted = defs.Keys.Where(c => !there.Contains(c)).ToList();
            if (wanted.Count == 0) continue;
            if (table["left_out"] is not null) { said.Add($"Not read: {name} for {wanted.Count} combinations (the table is not whole)."); continue; }
            say?.Invoke($"Making the combinations of {name}");
            var made = index is null || solved is null ? null : One(link, content, folder, index.Value.Cases, solved, name, said, defs, given);
            var places = made is null ? [] : PlacesOf(made);
            int[] keys = [.. Keys.Select(f => Field(given.Fields, f))], values = [.. (IsDrift(name) ? Drifts : Reactions).Select(f => Field(given.Fields, f))];
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var missing = new List<string>();
            var (asked, built) = (0, 0);
            string? silent = null;
            TableData? whole = null;
            var least = Least(given.Rows, of);
            foreach (var c in wanted)
            {
                SpareMemory.Between();
                if (all.Count > Combos.MostBuilt) { silent = $"over {Combos.MostBuilt:N0} rows"; missing.Add(c); continue; }
                if (made is not null && made["combinations"]?[KindOf(solved, defs[c], defs)]?.GetValue<bool>() == true && Kept(made, solved, c, defs))
                    try
                    {
                        foreach (var (key, value) in Combination(folder, index!.Value.Cases, solved, name, c, defs, places))
                        {
                            var row = new string[given.Fields.Count];
                            Array.Fill(row, "");
                            for (var k = 0; k < keys.Length; k++) if (keys[k] >= 0) row[keys[k]] = key[k];
                            for (var k = 0; k < values.Length; k++) if (values[k] >= 0) row[values[k]] = value[k].ToString("G10", CultureInfo.InvariantCulture);
                            if (kind >= 0) row[kind] = "Combination";
                            all.Add(row);
                        }
                        built++;
                        continue;
                    }
                    catch (Combos.NotBuilt) { } // the program has it
                if (silent is null && watch.Elapsed > ResultsCheck.SlowMost) silent = "no time left";
                if (silent is null)
                    try
                    {
                        var own = Only(link.ReadTable(name, [], [c]), [c]);
                        // all of them at once beside a load case, as the program's own form asks: read once for the rest
                        if (own.Rows.Count == 0) own = Only(whole ??= link.ReadTable(name, [least], wanted), [c]);
                        if (own.Rows.Count > 0)
                        {
                            int[] from = [.. given.Fields.Select(f => Field(own.Fields, f))]; // a combination alone may come without the columns of the steps
                            foreach (var r in own.Rows) all.Add([.. from.Select(i => i < 0 ? "" : r[i])]);
                            asked++;
                            continue;
                        }
                    }
                    catch (EtabsException ex) { silent = ex.Message; }
                missing.Add(c);
            }
            if (all.Count > given.Rows.Count) table["rows"] = PackRows.Of(all);
            if (built + asked > 0) said.Add($"{name}: {built} combinations made from the joint results and {asked} read from {link.Program.Name}.");
            if (missing.Count > 0) said.Add($"Not read: {name} for {string.Join(", ", missing.Take(8))}{(missing.Count > 8 ? $" and {missing.Count - 8} more" : "")} ({silent ?? "it gave no rows"}).");
        }
        Others(link, tables, defs, said, say);
        Centroids(link, content, tables, defs, said, say);
        return said;
    }

    /// <summary>
    /// The rows of these combinations alone. ETABS 23.2 asked for one combination and no load case answered "Joint Design Reactions" with the 192 rows of the
    /// modal case chosen before it, which were then put in a second time as the combination's (design-engine, 0.5.4's test, 2027-01-02, fault F20).
    /// </summary>
    internal static TableData Only(TableData read, IReadOnlyCollection<string> combos)
    {
        var at = Field(read.Fields, "OutputCase");
        return at < 0 ? new(read.Fields, []) : read.Rows.All(r => combos.Contains(r[at])) ? read : new(read.Fields, [.. read.Rows.Where(r => combos.Contains(r[at]))]);
    }

    /// <summary>The load case with the fewest rows: asked for beside the combinations, so that the program's choice of load cases is never an empty one.</summary>
    private static string Least(IEnumerable<string[]> rows, int of) => rows.GroupBy(r => r[of]).MinBy(g => g.Count())!.Key;

    /// <summary>
    /// Where the base reactions of a combination act, which is no sum of its load cases': the program's own, put in the blank columns of the built rows
    /// when the combinations are few (0.5.3's test, 2027-01-02, fault F71). A large model's hundreds stay blank, with their note.
    /// </summary>
    private static void Centroids(ICsiLink link, JsonObject content, JsonObject tables, IReadOnlyDictionary<string, Combos.Def> defs, List<string> said, Action<string>? say)
    {
        if (defs.Count > 100) return;
        foreach (var name in tables.Select(t => t.Key).Where(n => ResultTools.Norm(n) == "basereactions").ToList())
        {
            if (tables[name] is not JsonObject table || table["rows"] is not JsonArray rows || table["fields"] is not JsonArray titles) continue;
            var fields = titles.Select(f => f!.ToString()).ToList();
            int[] where = [.. Enumerable.Range(0, fields.Count).Where(i => Combos.NotASum(fields[i]))], keys = [.. Enumerable.Range(0, fields.Count).Where(i => fields[i] is "OutputCase" or "StepType" or "StepNum" or "StepNumber")];
            string Key(Func<int, string> at) => string.Join("\u0001", keys.Select(at));
            var of = fields.IndexOf("OutputCase");
            if (where.Length == 0 || of < 0) continue;
            var blank = rows.Select(r => r!.AsArray()).Where(r => defs.ContainsKey(r[of]?.ToString() ?? "") && where.All(i => string.IsNullOrEmpty(r[i]?.ToString()))).ToList();
            if (blank.Count == 0 || link.Tables().FirstOrDefault(t => t.Name == name) is not { } listed) continue;
            TableData own;
            var loadCase = rows.Select(r => r!.AsArray().Select(x => x?.ToString() ?? "").ToArray()).Where(r => !defs.ContainsKey(r[of])).ToList();
            try
            {
                say?.Invoke($"Reading where the base reactions of the combinations act");
                own = Only(Pack.ReadTableFor(link, listed, [], [.. defs.Keys]), [.. defs.Keys]);
                // SAP2000 26.3 gave none of them after "Element Nonlinear Energy By Group", and nothing said so (RM, 0.5.4's test, 2027-01-02)
                if (own.Rows.Count == 0 && loadCase.Count > 0) own = Only(Pack.ReadTableFor(link, listed, [Least(loadCase, of)], [.. defs.Keys]), [.. defs.Keys]);
            }
            catch (EtabsException ex) { said.Add($"Not read: where the base reactions of the combinations act ({ex.Message})."); return; }
            int[] from = [.. fields.Select(f => Field(own.Fields, f))];
            // a column of the steps the program leaves out when no combination has one is blank in our rows too
            if (own.Rows.Count == 0 || where.Any(i => from[i] < 0)) { said.Add($"Not read: where the base reactions of the combinations act ({link.Program.Name} gave {(own.Rows.Count == 0 ? "no rows" : "no such columns")})."); continue; }
            var theirs = own.Rows.GroupBy(r => Key(i => from[i] < 0 ? "" : r[from[i]])).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.Single(), StringComparer.Ordinal);
            var filled = 0;
            foreach (var r in blank)
                if (theirs.TryGetValue(Key(i => r[i]?.ToString() ?? ""), out var its))
                {
                    foreach (var i in where) r[i] = its[from[i]];
                    filled++;
                }
            if (filled < blank.Count) said.Add($"Not read: where the base reactions of {string.Join(", ", blank.Where(r => where.All(i => string.IsNullOrEmpty(r[i]?.ToString()))).Select(r => r[of]!.ToString()).Distinct().Take(8))} act ({link.Program.Name} gave no such rows).");
            if (filled == blank.Count && content["manifest"]?["notes"] is JsonArray notes)
                for (var i = notes.Count - 1; i >= 0; i--)
                    if (notes[i]?.ToString() is { } n && n.StartsWith($"'{name}': ", StringComparison.Ordinal) && n.Contains("are where a resultant acts", StringComparison.Ordinal)) notes.RemoveAt(i);
        }
    }

    /// <summary>
    /// The combinations of every other joint, link and element table the run read for the load cases only (ETABS's links and panel zones, SAP2000's layer
    /// stresses, absolute motions and energy by group): nothing else makes them, so the program's own rows are read, all combinations of a table at once
    /// (0.5.3's test, 2027-01-02, faults F67 and F69). The frames' and shells' own tables have their combinations from the results folder.
    /// </summary>
    private static void Others(ICsiLink link, JsonObject tables, IReadOnlyDictionary<string, Combos.Def> defs, List<string> said, Action<string>? say)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        string? silent = null;
        IReadOnlyList<TableName>? known = null;
        foreach (var name in tables.Select(t => t.Key).Where(n => Pack.PerObject(n) && Call(n) is null && NumericResults.CallFor(n) is null && !FrameStresses.Is(n) && !Combos.IsSumTable(n)).ToList())
        {
            if (tables[name] is not JsonObject table || table["rows"] is not JsonArray { Count: > 0 } rows || table["fields"] is not JsonArray titles) continue;
            var fields = titles.Select(f => f!.ToString()).ToList();
            var of = fields.IndexOf("OutputCase");
            if (of < 0) continue;
            known ??= link.Tables();
            if (known.FirstOrDefault(t => t.Name == name) is not { } listed || !Pack.Later(listed)) continue;
            var there = PackRows.Each(rows).Select(r => r[of]).ToHashSet(StringComparer.Ordinal);
            var wanted = defs.Keys.Where(c => !there.Contains(c)).ToList();
            if (wanted.Count == 0) continue;
            string? why = table["left_out"] is not null ? "the table is not whole"
                : rows.Count + (long)rows.Count / there.Count * wanted.Count > Combos.MostBuilt ? $"over {Combos.MostBuilt:N0} rows"
                : silent ?? (watch.Elapsed > ResultsCheck.SlowMost ? "no time left" : null);
            if (why is null)
                try
                {
                    say?.Invoke($"Reading the combinations of {name}");
                    var own = Pack.ReadTableFor(link, listed, [], wanted);
                    var all = PackRows.Texts(rows);
                    // A column only the combinations have (their largest and smallest): blank for the load cases.
                    foreach (var f in own.Rows.Count == 0 ? [] : own.Fields.Where(f => !fields.Contains(f)).ToList())
                    {
                        fields.Add(f);
                        titles.Add((JsonNode)f);
                        for (var i = 0; i < all.Count; i++) all[i] = [.. all[i], ""];
                    }
                    int[] from = [.. fields.Select(f => Field(own.Fields, f))];
                    var case0 = Field(own.Fields, "OutputCase");
                    foreach (var r in own.Rows.Where(r => case0 >= 0 && wanted.Contains(r[case0])))
                        all.Add([.. from.Select(i => i < 0 ? "" : r[i])]);
                    table["rows"] = PackRows.Of(all);
                    // One it gives no rows for has none in the program either (an energy of a linear combination).
                    continue;
                }
                catch (EtabsException ex) { why = silent = ex.Message; }
            said.Add($"Not read: {name} for {string.Join(", ", wanted.Take(8))}{(wanted.Count > 8 ? $" and {wanted.Count - 8} more" : "")} ({why}).");
        }
    }

    /// <summary>Whether what the run found lets a combination of this table be made: no load case of it differs from the program's own.</summary>
    private static bool Kept(JsonObject made, SolvedResults? solved, string combo, IReadOnlyDictionary<string, Combos.Def> defs) =>
        !made["differs"]!.GetValue<bool>() && !(made["steps"]?.GetValue<bool>() == false && HasSteps(solved, combo, defs));

    private static List<Place> PlacesOf(JsonObject made) =>
        made["places"]!.AsArray().Select(p => p!.AsArray()).Select(p => new Place(p[0]!.ToString(), p[1]!.ToString(), p[2]!.ToString(), p[3]!.ToString(), p[4]!.GetValue<double>())).ToList();

    private static JsonObject? One(ICsiLink link, JsonObject content, string folder, List<string> cases, SolvedResults solved, string name, List<string> said, IReadOnlyDictionary<string, Combos.Def>? defs, TableData? given = null)
    {
        var call = Call(name)!;
        // the program's rows of its load cases are here already when it gave the table in the run
        var held = given is null ? [] : given.Rows.GroupBy(r => r[Field(given.Fields, "OutputCase")]).ToDictionary(g => g.Key, g => new TableData(given.Fields, [.. g]), StringComparer.Ordinal);
        // the load case that moves the joints most sideways, of the first few: a table shows a drift of 1E-06 to one digit
        var (check, most, numbers) = (-1, 0.0, (NumericResults.Read?)null);
        foreach (var i in Enumerable.Range(0, cases.Count).Where(i => solved.OneStep(cases[i]) && NumericResults.Have(folder, call, i)).Take(12))
        {
            var read = Loaded(folder, solved, name, i, cases[i]);
            var size = read.Numbers.Where(n => IsDrift(name) ? n.Name is "U1" or "U2" : n.Name is "F1" or "F2" or "F3").Max(n => n.Values.Length == 0 ? 0 : n.Values.Max(Math.Abs));
            if (size > most) (check, most, numbers) = (i, size, read);
        }
        if (numbers is null) return null;
        TableData theirs;
        List<List<Place>> ways;
        try
        {
            theirs = held.GetValueOrDefault(cases[check]) ?? link.ReadTable(name, [cases[check]], []);
            ways = IsDrift(name) ? Below(link, content, theirs) : [Listed(theirs).Select(p => new Place(p.Story, p.Label, p.Name, "", 1)).ToList()];
        }
        catch (EtabsException ex) { said.Add($"{name}: {link.Program.Name} did not give {cases[check]} to check it on ({ex.Message})."); return null; }
        string? why = "it gave no rows";
        List<Place>? places = null;
        foreach (var way in ways.Where(w => w.Count > 0)) if ((why = Differs(name, theirs, Rows(name, numbers, cases[check], way))) is null) { places = way; break; }
        if (places is null) { said.Add($"{name} is read from {link.Program.Name}: what the joint results give is not the same for {cases[check]} ({why})."); return null; }
        said.Add($"{name}, made from the joint results, is {link.Program.Name}'s own, checked on every value of {cases[check]} ({theirs.Rows.Count:N0} rows).");
        // In the time one such table may take, more of the program's own rows, which are then the ones shown: first the load
        // cases of several steps, which cannot be made, then the others, each a check more (a live load may be reduced).
        var own = new JsonArray();
        void Keep(int i, TableData t)
        {
            Directory.CreateDirectory(Path.Combine(folder, OwnFolder));
            File.WriteAllLines(OwnFile(folder, name, i), t.Rows.Prepend(t.Fields.ToArray()).Select(r => string.Join('\t', r)));
            own.Add(i);
        }
        Keep(check, theirs);
        var missing = new List<string>();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        string? silent = null, differs = null;
        var left = 0;
        // one combination of each kind the model has, set against the program's own as well
        var kinds = new JsonObject();
        foreach (var kind in (defs?.Values.Select(d => KindOf(solved, d, defs)).Distinct() ?? []).Order(StringComparer.Ordinal))
        {
            var made = defs!.Values.Where(d => KindOf(solved, d, defs) == kind).Take(50).Select(d =>
            {
                try { return (d.Name, Rows: Combination(folder, cases, solved, name, d.Name, defs, places)); }
                catch (Combos.NotBuilt) { return (d.Name, Rows: null); }
            }).FirstOrDefault(d => d.Rows is { Count: > 0 });
            if (made.Rows is null || silent is not null) continue;
            try
            {
                var asked = Only(link.ReadTable(name, [], [made.Name]), [made.Name]);
                if (asked.Rows.Count == 0) asked = Only(link.ReadTable(name, [cases[check]], [made.Name]), [made.Name]);
                if (asked.Rows.Count == 0) { said.Add($"{name} of the combinations ({kind}) is not proven: {link.Program.Name} gave no rows for {made.Name}."); continue; }
                var off = Differs(name, asked, made.Rows);
                kinds[kind] = off is null;
                said.Add(off is null ? $"{name} of the combinations ({kind}) is {link.Program.Name}'s own, checked on {made.Name}." : $"{name} of the combinations ({kind}) is not given: {made.Name} is not the same as {link.Program.Name}'s ({off}).");
            }
            catch (EtabsException ex) { silent = ex.Message; }
        }
        // first those only the program has (spectra, histories), then one of several steps, then the others
        bool? steps = null;
        var combinations = defs is null ? [] : Combos.Whole(defs); // kept beside the load cases, and asked for as what they are
        bool Many(int i) => solved.IsSteps(cases[i]) && NumericResults.Have(folder, call, i);
        foreach (var i in Enumerable.Range(0, cases.Count).Where(i => i != check && (!solved.IsModes(cases[i]) || held.ContainsKey(cases[i]))).OrderBy(i => solved.OneStep(cases[i]) ? 2 : Many(i) ? 1 : 0))
        {
            if (silent is null && watch.Elapsed > ResultsCheck.SlowMost) silent = "no time left";
            var one = solved.OneStep(cases[i]);
            if (silent is null || held.ContainsKey(cases[i]))
                try
                {
                    var rows = held.TryGetValue(cases[i], out var had) ? had : combinations.Contains(cases[i]) ? link.ReadTable(name, [], [cases[i]]) : link.ReadTable(name, [cases[i]], []);
                    Keep(i, rows);
                    if (Many(i) && steps != false && Differs(name, rows, Made(folder, solved, name, i, cases[i], places)) is var apart)
                    {
                        if (steps is null || apart is not null) said.Add(apart is null ? $"{name} of the load cases of several steps is {link.Program.Name}'s own, checked on {cases[i]}." : $"{name} of the load cases of several steps is given only for those read from {link.Program.Name}: what the joint results give is not the same for {cases[i]} ({apart}).");
                        steps = apart is null;
                    }
                    if (one && differs is null && NumericResults.Have(folder, call, i) && Differs(name, rows, Rows(name, Loaded(folder, solved, name, i, cases[i]), cases[i], places)) is { } off)
                        differs = $"{cases[i]}, {off}";
                    continue;
                }
                catch (EtabsException ex) { silent = ex.Message; }
            if (one || Many(i) && steps != false) left++; else missing.Add(cases[i]);
        }
        if (differs is not null) said.Add($"{name} is given only for the load cases read from {link.Program.Name}: what the joint results give is not the same for {differs}.");
        else if (left > 0) said.Add($"{name} of {left} more load cases is made the same way and says \"not proven\" beside it.");
        if (missing.Count > 0) said.Add($"Not read: {name} for {string.Join(", ", missing.Take(8))}{(missing.Count > 8 ? $" and {missing.Count - 8} more" : "")} ({silent}).");
        if (differs is not null && left > 0) said.Add($"Not read: {name} for {left} load cases ({silent}).");
        return new JsonObject
        {
            ["checked"] = cases[check], ["own"] = own, ["differs"] = differs is not null, ["steps"] = steps, ["combinations"] = kinds,
            ["places"] = new JsonArray(places.Select(p => (JsonNode)new JsonArray(p.Story, p.Label, p.Name, p.Below, p.Height)).ToArray()),
        };
    }

    private static string OwnFile(string folder, string name, int at) => Path.Combine(folder, OwnFolder, $"{ResultTools.Norm(name)} {at}.tsv");

    private static List<(string Story, string Label, string Name)> Listed(TableData t)
    {
        int s = Field(t.Fields, "Story"), l = Field(t.Fields, "Label"), n = Field(t.Fields, "UniqueName");
        return s < 0 || l < 0 || n < 0 ? [] : t.Rows.Select(r => (r[s], r[l], r[n])).Distinct().ToList();
    }

    private static int Field(IReadOnlyList<string> fields, string name) => fields.ToList().FindIndex(f => f.Replace(" ", "", StringComparison.Ordinal).Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The joint below each joint the table lists, the ways it could be meant: in the story just below or the nearest one
    /// with that label, or the lower end of its own column or brace, over the difference of the joints' levels or the stories'. The program's own rows pick one.
    /// </summary>
    private static List<List<Place>> Below(ICsiLink link, JsonObject content, TableData theirs)
    {
        var held = content["tables"]?[Places] as JsonObject;
        var all = held?["rows"] is JsonArray rows && held["left_out"] is null
            ? new TableData(held["fields"]!.AsArray().Select(f => f!.ToString()).ToArray(), PackRows.Texts(rows))
            : link.ReadTable(Places, [], []);
        var at = Listed(all).Where(p => p.Label.Length > 0).GroupBy(p => (p.Story, p.Label)).ToDictionary(g => g.Key, g => g.First().Name);
        var levels = link.Points().GroupBy(p => p.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Z, StringComparer.Ordinal);
        // the base is not always in the program's list of stories: it is a story of joints below the lowest
        var stories = link.Stories().Select(s => (s.Name, Z: s.Elevation)).ToList();
        foreach (var other in at.Keys.Select(k => k.Story).Distinct().Where(s => stories.All(x => x.Name != s)).ToList())
            stories.Add((other, link.Stories().Min(s => s.Elevation - s.Height)));
        stories = stories.OrderByDescending(s => s.Z).ToList();
        // The way of the large building (2026-12-31, every one of its 1,186 rows): the joint with its label in the next story, else the lower
        // end of the column or brace that comes up to it, which leans or passes a story.
        var spots = link.Points().GroupBy(p => Spot(p.X, p.Y, p.Z)).ToDictionary(g => g.Key, g => g.First().Name);
        static (long, long, long) Spot(double x, double y, double z) => ((long)Math.Round(x * 1000), (long)Math.Round(y * 1000), (long)Math.Round(z * 1000));
        var ends = EarlyTables.Uprights(link).Where(u => u.Low is not null).GroupBy(u => Spot(u.Top.X, u.Top.Y, u.Top.Z)).Where(g => spots.ContainsKey(g.Key))
            .ToDictionary(g => spots[g.Key], g => g.Select(u => u.Low!.Value).OrderBy(l => l.Z).First(), StringComparer.Ordinal);
        var ways = new List<List<Place>>();
        var leaning = new List<Place>();
        foreach (var (story, label, name) in Listed(theirs))
        {
            var i = stories.FindIndex(s => s.Name == story);
            var lower = i >= 0 && i + 1 < stories.Count && at.TryGetValue((stories[i + 1].Name, label), out var same) ? same
                : ends.TryGetValue(name, out var l) ? spots.GetValueOrDefault(Spot(l.X, l.Y, l.Z)) : null;
            if (lower is not null && levels.TryGetValue(name, out var up) && levels.TryGetValue(lower, out var low) && up > low) leaning.Add(new Place(story, label, name, lower, up - low));
        }
        ways.Add(leaning);
        foreach (var nearest in new[] { false, true })
            foreach (var byStory in new[] { false, true })
            {
                var way = new List<Place>();
                foreach (var (story, label, name) in Listed(theirs))
                {
                    var i = stories.FindIndex(s => s.Name == story);
                    var below = i < 0 ? [] : stories.Skip(i + 1).Take(nearest ? stories.Count : 1).Where(s => at.ContainsKey((s.Name, label))).Take(1).ToList();
                    if (below.Count == 0) continue;
                    var lower = at[(below[0].Name, label)];
                    var height = byStory ? stories[i].Z - below[0].Z : levels.TryGetValue(name, out var up) && levels.TryGetValue(lower, out var low) ? up - low : 0;
                    if (height > 0) way.Add(new Place(story, label, name, lower, height));
                }
                ways.Add(way);
            }
        return ways;
    }

    /// <summary>
    /// A combination's rows. A drift is taken as a result of its own, with its sign: every load case's drift is worked out
    /// first (a case of several steps has its largest and smallest over the steps, each step's drift from that step's own
    /// displacements) and the combination is then built from those as every other result's is (linear, envelope, absolute, SRSS,
    /// range), and written without the sign as ETABS writes it. Ahmed 2026-12-30: "check things for remaining results".
    /// Throws <see cref="Combos.NotBuilt"/> when a load case in it is not one that can be made and was not read.
    /// </summary>
    private static List<(string[] Key, double[] Values)> Combination(string folder, List<string> cases, SolvedResults? solved, string name, string combo, IReadOnlyDictionary<string, Combos.Def> defs, IReadOnlyList<Place> places)
    {
        var call = Call(name)!;
        NumericResults.Read Read(string c) => cases.IndexOf(c) is var i && i >= 0 && NumericResults.Have(folder, call, i) ? Loaded(folder, solved, name, i, c) : throw new KeyNotFoundException("not read in the run");
        if (!IsDrift(name)) return Rows(name, Combos.Build(call, combo, defs, Read), combo, places);
        var built = Combos.Build(DriftCall, combo, defs, c =>
        {
            if (solved?.IsSteps(c) == true) return Drifting(Steps(solved, c, places), c, places);
            if (solved?.OneStep(c) == true) return Drifting(Rows(name, Read(c), c, places, signed: true), c, places);
            // a spectrum's drifts are the program's own, plus or minus what is written; any other kind has lost its sign
            if (cases.IndexOf(c) is var i && i >= 0 && File.Exists(OwnFile(folder, name, i)) && Own(folder, name, i, c) is { } own && own.All(r => r.Key[4] == "Max")) return Drifting(own, c, places);
            throw new KeyNotFoundException("its drifts are only the program's, which were not read or are written without their sign");
        });
        var at = built.Texts.First(t => t.Name == "Obj").Values.Select(x => int.Parse(x, CultureInfo.InvariantCulture)).ToArray();
        var type = built.Texts.First(t => t.Name == "StepType").Values;
        var v = Drifts.Select(f => built.Numbers.First(n => n.Name == f).Values).ToArray();
        return Enumerable.Range(0, built.Rows).Select(r => (new[] { places[at[r]].Story, places[at[r]].Label, places[at[r]].Name, combo, type[r], "" },
            v.Select((x, k) => k < 2 ? x[r] : Math.Abs(x[r])).ToArray())).ToList();
    }

    /// <summary>What the drifts are called where the combinations are built: not one of the program's own calls.</summary>
    private const string DriftCall = "JointDrift";

    /// <summary>Drift rows as the combinations are built from: a row a place, named by its number.</summary>
    private static NumericResults.Read Drifting(List<(string[] Key, double[] Values)> rows, string loadCase, IReadOnlyList<Place> places)
    {
        var of = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < places.Count; i++) of.TryAdd(places[i].Name, i);
        var read = new NumericResults.Read { Rows = rows.Count };
        read.Texts.Add(("Obj", rows.Select(r => of[r.Key[2]].ToString(CultureInfo.InvariantCulture)).ToArray()));
        read.Texts.Add(("LoadCase", Enumerable.Repeat(loadCase, rows.Count).ToArray()));
        read.Texts.Add(("StepType", rows.Select(r => r.Key[4]).ToArray()));
        for (var k = 0; k < Drifts.Length; k++) { var f = k; read.Numbers.Add((Drifts[f], rows.Select(r => r.Values[f]).ToArray())); }
        return read;
    }

    /// <summary>The largest and smallest drifts, with their sign, of a load case of several steps: from each step's own displacements.</summary>
    private static List<(string[] Key, double[] Values)> Steps(SolvedResults solved, string loadCase, IReadOnlyList<Place> places)
    {
        var at = places.Select(p => (Up: solved.JointAt(p.Name), Low: solved.JointAt(p.Below))).ToArray();
        var max = new double[places.Count][]; var min = new double[places.Count][];
        solved.EachStep(loadCase, u => Parallel.For(0, places.Count, i =>
        {
            var (up, low) = at[i];
            if (up < 0 || low < 0) return;
            double[] v = [u[up][0], u[up][1], (u[up][0] - u[low][0]) / places[i].Height, (u[up][1] - u[low][1]) / places[i].Height];
            if (max[i] is null) { max[i] = v; min[i] = (double[])v.Clone(); return; }
            for (var k = 0; k < v.Length; k++) { max[i][k] = Math.Max(max[i][k], v[k]); min[i][k] = Math.Min(min[i][k], v[k]); }
        }));
        var rows = new List<(string[], double[])>();
        for (var i = 0; i < places.Count; i++)
            if (max[i] is not null)
                foreach (var (type, v) in new[] { ("Max", max[i]), ("Min", min[i]) }) rows.Add(([places[i].Story, places[i].Label, places[i].Name, loadCase, type, ""], v));
        return rows;
    }

    /// <summary>A load case's rows made from the joint results: of one step, of the modes, or the largest and smallest of several steps.</summary>
    private static List<(string[] Key, double[] Values)> Made(string folder, SolvedResults solved, string name, int at, string loadCase, IReadOnlyList<Place> places) =>
        IsDrift(name) && solved.IsSteps(loadCase) ? Steps(solved, loadCase, places).Select(r => (r.Key, r.Values.Select((v, k) => k < 2 ? v : Math.Abs(v)).ToArray())).ToList()
            : Rows(name, Loaded(folder, solved, name, at, loadCase), loadCase, places);

    /// <summary>A load case's joint numbers as the run kept them and, for the reactions, those of the mesh's joints on an area spring (<see cref="SolvedResults.Soil"/>), named by their label.</summary>
    private static NumericResults.Read Loaded(string folder, SolvedResults? solved, string name, int at, string loadCase)
    {
        var read = NumericResults.Load(folder, Call(name)!, at);
        if (IsDrift(name) || solved?.KindOf(SolvedResults.Soil, loadCase) is null || solved.Rows(SolvedResults.Soil, loadCase) is not { Rows: > 0 } soil) return read;
        return new NumericResults.Read
        {
            Rows = read.Rows + soil.Rows, Width = read.Width,
            Texts = [.. read.Texts.Select(t => (t.Name, (string[])[.. t.Values, .. soil.Texts.FirstOrDefault(s => s.Name == t.Name).Values ?? [.. Enumerable.Repeat("", soil.Rows)]]))],
            Numbers = [.. read.Numbers.Select(t => (t.Name, (double[])[.. t.Values, .. soil.Numbers.FirstOrDefault(s => s.Name == t.Name).Values ?? new double[soil.Rows]]))],
        };
    }

    /// <summary>The program's own rows of a table kept for a load case.</summary>
    private static List<(string[] Key, double[] Values)> Own(string folder, string name, int at, string loadCase)
    {
        var lines = File.ReadAllLines(OwnFile(folder, name, at)).Select(l => l.Split('\t')).ToList();
        var keys = Keys.Select(f => Field(lines[0], f)).ToArray();
        var values = (IsDrift(name) ? Drifts : Reactions).Select(f => Field(lines[0], f)).ToArray();
        return lines.Skip(1).Select(r => (keys.Select(k => k < 0 || k >= r.Length ? "" : r[k]).ToArray(), values.Select(k => k >= 0 && k < r.Length && double.TryParse(r[k], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0).ToArray())).ToList();
    }

    /// <summary>Whether a combination has a load case of several steps in it: those are checked apart from the others of its kind.</summary>
    private static bool HasSteps(SolvedResults? solved, string combo, IReadOnlyDictionary<string, Combos.Def> defs, int deep = 0) =>
        deep < 20 && defs.TryGetValue(combo, out var d) && d.Parts.Any(p => p.IsCombo ? HasSteps(solved, p.Name, defs, deep + 1) : solved?.IsSteps(p.Name) == true);

    private static string KindOf(SolvedResults? solved, Combos.Def d, IReadOnlyDictionary<string, Combos.Def> defs) => HasSteps(solved, d.Name, defs) ? d.Type + ", with load cases of several steps" : d.Type;

    /// <summary>A table's rows for one load case, in the fields <see cref="Keys"/> and the table's own values; <paramref name="signed"/> keeps a drift's sign.</summary>
    internal static List<(string[] Key, double[] Values)> Rows(string name, NumericResults.Read read, string loadCase, IReadOnlyList<Place> places, bool signed = false)
    {
        var obj = read.Texts.First(t => t.Name == "Obj").Values;
        var type = read.Texts.FirstOrDefault(t => t.Name == "StepType").Values;
        var step = read.Numbers.FirstOrDefault(n => n.Name == "StepNum").Values;
        var at = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        for (var i = 0; i < read.Rows; i++) if (obj[i].Length > 0) { if (!at.TryGetValue(obj[i], out var l)) at[obj[i]] = l = []; l.Add(i); }
        // a joint of the mesh that is held itself (a wall's foot between its corners) has no object, and the table names it by its element: 1,039 of the
        // large building's 1,508 (2027-01-01). One on an area spring is there already, with what the soil gives.
        if (!IsDrift(name) && read.Texts.FirstOrDefault(t => t.Name == "Elm").Values is { } elm)
        {
            var mesh = new Dictionary<string, List<int>>(StringComparer.Ordinal);
            for (var i = 0; i < read.Rows; i++) if (obj[i].Length == 0 && elm[i].Length > 0 && !at.ContainsKey(elm[i])) { if (!mesh.TryGetValue(elm[i], out var l)) mesh[elm[i]] = l = []; l.Add(i); }
            foreach (var (n, l) in mesh) at[n] = l;
        }
        double[] N(string n) => read.Numbers.First(x => x.Name == n).Values;
        var columns = (IsDrift(name) ? new[] { "U1", "U2" } : ["F1", "F2", "F3", "M1", "M2", "M3"]).Select(N).ToArray();
        var rows = new List<(string[], double[])>();
        foreach (var p in places)
        {
            if (!at.TryGetValue(p.Name.Length > 0 ? p.Name : p.Label, out var mine)) continue;
            List<int>? low = null;
            if (IsDrift(name) && (!at.TryGetValue(p.Below, out low) || low.Count != mine.Count)) continue;
            for (var k = 0; k < mine.Count; k++)
            {
                var i = mine[k];
                var mode = type is not null && type[i] == "Mode";
                string[] key = [p.Story, p.Label, p.Name, loadCase, mode ? "Mode" : type?[i] is "Max" or "Min" ? type[i] : "", mode ? step![i].ToString("G", CultureInfo.InvariantCulture) : ""];
                var v = columns.Select(c => c[i]).ToArray();
                double Drift(int d) => (v[d] - columns[d][low![k]]) / p.Height is var x && signed ? x : Math.Abs(x);
                rows.Add((key, low is null ? v : [v[0], v[1], Drift(0), Drift(1)]));
            }
        }
        return rows;
    }

    /// <summary>Null when every row of the program's table is there and each value is the same to the digits it is written in.</summary>
    internal static string? Differs(string name, TableData theirs, List<(string[] Key, double[] Values)> mine)
    {
        if (theirs.Rows.Count == 0) return "it gave no rows";
        if (theirs.Rows.Count != mine.Count) return $"it has {theirs.Rows.Count:N0} rows, {mine.Count:N0} were made";
        var fields = IsDrift(name) ? Drifts : Reactions;
        var at = fields.Select(f => Field(theirs.Fields, f)).ToArray();
        int joint = Field(theirs.Fields, "UniqueName"), step = Field(theirs.Fields, "StepNumber"), kind = Field(theirs.Fields, "StepType");
        if (joint < 0 || at.Any(a => a < 0)) return "its fields are not the ones known";
        // a joint of the mesh has a label and no name of its own (the large building, 2027-01-01)
        var label = Field(theirs.Fields, "Label");
        static string Who(string name, string label) => name.Length > 0 ? name : label;
        var rows = mine.ToDictionary(m => Who(m.Key[2], m.Key[1]) + "\u0001" + m.Key[4] + "\u0001" + m.Key[5], m => m.Values);
        foreach (var r in theirs.Rows)
        {
            if (!rows.TryGetValue(Who(r[joint], label < 0 ? "" : r[label]) + "\u0001" + (kind < 0 ? "" : r[kind]) + "\u0001" + (step < 0 ? "" : r[step]), out var v)) return $"joint {Who(r[joint], label < 0 ? "" : r[label])} was not made";
            for (var k = 0; k < at.Length; k++)
                if (!AsWritten(v[k], r[at[k]])) return $"joint {Who(r[joint], label < 0 ? "" : r[label])}: {fields[k]} {r[at[k]]}, made {v[k].ToString("G6", CultureInfo.InvariantCulture)}";
        }
        return null;
    }

    /// <summary>Whether a value is the one written, to half of the last digit written.</summary>
    internal static bool AsWritten(double value, string written)
    {
        if (!double.TryParse(written, NumberStyles.Float, CultureInfo.InvariantCulture, out var w)) return written.Length == 0 && value == 0;
        var e = written.IndexOfAny(['E', 'e']);
        var digits = e < 0 ? written : written[..e];
        var dot = digits.IndexOf('.');
        var last = (dot < 0 ? 0 : digits.Length - dot - 1) - (e < 0 ? 0 : int.Parse(written[(e + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture));
        return Math.Abs(value - w) <= 0.51 * Math.Pow(10, -last) + 1e-9 * Math.Abs(w);
    }

    private static JsonObject? State(string folder, string stamp)
    {
        try
        {
            var f = Path.Combine(folder, StateFile);
            return File.Exists(f) && JsonNode.Parse(File.ReadAllText(f)) is JsonObject o && o["stamp"]?.GetValue<string>() == stamp ? o : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException) { return null; }
    }

    private static string[] Written((string[] Key, double[] Values) r) => [.. r.Key, .. r.Values.Select(v => v.ToString("G10", CultureInfo.InvariantCulture))];

    /// <summary>Whether a table of this analysis is shown from the results folder this way.</summary>
    internal static bool Serves(string folder, string stamp, string name) => Call(name) is not null && State(folder, stamp)?["tables"]?[ResultTools.Norm(name)] is JsonObject;

    /// <summary>One such table for the load cases asked, in the shape the Viewer reads; the load cases given are added to <paramref name="served"/>.</summary>
    internal static JsonObject Table(string folder, string stamp, List<string> all, string name, IReadOnlyList<string> cases, List<string> notes, List<string> served, bool text, IReadOnlyDictionary<string, Combos.Def>? defs = null)
    {
        var made = (JsonObject)State(folder, stamp)!["tables"]![ResultTools.Norm(name)]!;
        var own = made["own"]!.AsArray().Select(i => i!.GetValue<int>()).ToHashSet();
        var places = PlacesOf(made);
        string[] fields = [.. Keys, .. IsDrift(name) ? Drifts : Reactions];
        var rows = new List<string[]>();
        var solved = SolvedResults.Of(folder);
        foreach (var c in cases)
        {
            var i = all.IndexOf(c);
            if (i < 0)
            {
                if (defs is null || !defs.TryGetValue(c, out var def)) { notes.Add($"{name} for {c} was not read from the program in the run."); continue; }
                var same = made["combinations"]?[KindOf(solved, def, defs)]?.GetValue<bool>();
                if (same == false || !Kept(made, solved, c, defs)) { notes.Add($"{name} for {c} is not given: what the joint results give is not the same as the program's own (the run's check)."); continue; }
                try { rows.AddRange(Combination(folder, all, solved, name, c, defs, places).Select(Written)); }
                catch (Combos.NotBuilt ex) { notes.Add($"{name} for {c} was not read from the program in the run, and is not made: {ex.Message}."); continue; }
                if (same is null) notes.Add($"{name} for {c}: {NumericResults.ComboNotProven}");
                served.Add(c);
                continue;
            }
            if (own.Contains(i))
            {
                var lines = File.ReadAllLines(OwnFile(folder, name, i)).Select(l => l.Split('\t')).ToList();
                var at = fields.Select(f => Field(lines[0], f)).ToArray();
                rows.AddRange(lines.Skip(1).Select(r => at.Select(a => a < 0 || a >= r.Length ? "" : r[a]).ToArray()));
            }
            else
            {
                var steps = solved?.IsSteps(c) == true;
                if (made["differs"]!.GetValue<bool>() || steps && made["steps"]?.GetValue<bool>() == false || solved?.IsModes(c) != true && !steps && solved?.OneStep(c) != true || !NumericResults.Have(folder, Call(name)!, i)) { notes.Add($"{name} for {c} was not read from the program in the run."); continue; }
                rows.AddRange(Made(folder, solved!, name, i, c, places).Select(Written));
                notes.Add($"{name} for {c}: not proven (made from the joint results, as {made["checked"]} is, which the run found the same as the program's own{(steps && made["steps"] is null ? "; a load case of several steps was not checked" : "")}).");
            }
            served.Add(c);
        }
        return new JsonObject
        {
            ["name"] = name, ["fields"] = new JsonArray(fields.Select(f => (JsonNode)f).ToArray()),
            [text ? "text" : "rows"] = text ? string.Join('\n', rows.Select(r => string.Join('\t', r))) : new JsonArray(rows.Select(r => (JsonNode)new JsonArray(r.Select(x => (JsonNode)x).ToArray())).ToArray()),
        };
    }
}
