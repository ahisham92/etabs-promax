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
/// left to the program as before. Load cases of several steps (their rows are a largest and a smallest, whose difference
/// is not a drift) are read from the program and kept, then as many of the others as fit in the time; the rest are made and
/// say "not proven". Only for tables the run's time limit ended. Their combinations (Ahmed 2026-12-24, results go on):
/// ETABS's own rows of the small model show that a linear combination's drift is that of its combined displacements, and an
/// envelope's largest and smallest are of its parts' drifts with their sign, written without it (so a row "Max" can hold
/// less than the row "Min"); the design reactions add up as the reactions do.
/// </summary>
internal static class JointTables
{
    private const string StateFile = "joint tables.json", OwnFolder = "joint tables";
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

    private static JsonObject? One(ICsiLink link, JsonObject content, string folder, List<string> cases, SolvedResults solved, string name, List<string> said, IReadOnlyDictionary<string, Combos.Def>? defs)
    {
        var call = Call(name)!;
        // the load case that moves the joints most sideways, of the first few: a table shows a drift of 1E-06 to one digit
        var (check, most, numbers) = (-1, 0.0, (NumericResults.Read?)null);
        foreach (var i in Enumerable.Range(0, cases.Count).Where(i => solved.OneStep(cases[i]) && NumericResults.Have(folder, call, i)).Take(12))
        {
            var read = NumericResults.Load(folder, call, i);
            var size = read.Numbers.Where(n => IsDrift(name) ? n.Name is "U1" or "U2" : n.Name is "F1" or "F2" or "F3").Max(n => n.Values.Length == 0 ? 0 : n.Values.Max(Math.Abs));
            if (size > most) (check, most, numbers) = (i, size, read);
        }
        if (numbers is null) return null;
        TableData theirs;
        List<List<Place>> ways;
        try
        {
            theirs = link.ReadTable(name, [cases[check]], []);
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
        foreach (var kind in (defs?.Values.Select(d => d.Type).Distinct() ?? []).Order(StringComparer.Ordinal))
        {
            var made = defs!.Values.Where(d => d.Type == kind).Take(50).Select(d =>
            {
                try { return (d.Name, Rows: Combination(folder, cases, solved, name, d.Name, defs, places)); }
                catch (Combos.NotBuilt) { return (d.Name, Rows: null); }
            }).FirstOrDefault(d => d.Rows is { Count: > 0 });
            if (made.Rows is null || silent is not null) continue;
            try
            {
                var off = Differs(name, link.ReadTable(name, [], [made.Name]), made.Rows);
                kinds[kind] = off is null;
                said.Add(off is null ? $"{name} of the combinations ({kind}) is {link.Program.Name}'s own, checked on {made.Name}." : $"{name} of the combinations ({kind}) is not given: {made.Name} is not the same as {link.Program.Name}'s ({off}).");
            }
            catch (EtabsException ex) { silent = ex.Message; }
        }
        foreach (var i in Enumerable.Range(0, cases.Count).Where(i => i != check && !solved.IsModes(cases[i])).OrderBy(i => solved.OneStep(cases[i])))
        {
            if (silent is null && watch.Elapsed > ResultsCheck.SlowMost) silent = "no time left";
            var one = solved.OneStep(cases[i]);
            if (silent is null)
                try
                {
                    var rows = link.ReadTable(name, [cases[i]], []);
                    Keep(i, rows);
                    if (one && differs is null && NumericResults.Have(folder, call, i) && Differs(name, rows, Rows(name, NumericResults.Load(folder, call, i), cases[i], places)) is { } off)
                        differs = $"{cases[i]}, {off}";
                    continue;
                }
                catch (EtabsException ex) { silent = ex.Message; }
            if (one) left++; else missing.Add(cases[i]);
        }
        if (differs is not null) said.Add($"{name} is given only for the load cases read from {link.Program.Name}: what the joint results give is not the same for {differs}.");
        else if (left > 0) said.Add($"{name} of {left} more load cases is made the same way and says \"not proven\" beside it.");
        if (missing.Count > 0) said.Add($"Not read: {name} for {string.Join(", ", missing.Take(8))}{(missing.Count > 8 ? $" and {missing.Count - 8} more" : "")} ({silent}).");
        if (differs is not null && left > 0) said.Add($"Not read: {name} for {left} load cases ({silent}).");
        return new JsonObject
        {
            ["checked"] = cases[check], ["own"] = own, ["differs"] = differs is not null, ["combinations"] = kinds,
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
    /// with that label, over the difference of the joints' levels or the stories'. The program's own rows pick one.
    /// </summary>
    private static List<List<Place>> Below(ICsiLink link, JsonObject content, TableData theirs)
    {
        var held = content["tables"]?[Places] as JsonObject;
        var all = held?["rows"] is JsonArray rows && held["left_out"] is null
            ? new TableData(held["fields"]!.AsArray().Select(f => f!.ToString()).ToArray(), rows.Select(r => r!.AsArray().Select(x => x?.ToString() ?? "").ToArray()).ToList())
            : link.ReadTable(Places, [], []);
        var at = Listed(all).Where(p => p.Label.Length > 0).GroupBy(p => (p.Story, p.Label)).ToDictionary(g => g.Key, g => g.First().Name);
        var levels = link.Points().GroupBy(p => p.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Z, StringComparer.Ordinal);
        // the base is not always in the program's list of stories: it is a story of joints below the lowest
        var stories = link.Stories().Select(s => (s.Name, Z: s.Elevation)).ToList();
        foreach (var other in at.Keys.Select(k => k.Story).Distinct().Where(s => stories.All(x => x.Name != s)).ToList())
            stories.Add((other, link.Stories().Min(s => s.Elevation - s.Height)));
        stories = stories.OrderByDescending(s => s.Z).ToList();
        var ways = new List<List<Place>>();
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
    /// A combination's rows. Throws <see cref="Combos.NotBuilt"/> for one that cannot be made: a drift with a load case of
    /// several steps in it, or of a kind other than a linear sum of load cases or an envelope.
    /// </summary>
    private static List<(string[] Key, double[] Values)> Combination(string folder, List<string> cases, SolvedResults? solved, string name, string combo, IReadOnlyDictionary<string, Combos.Def> defs, IReadOnlyList<Place> places)
    {
        var call = Call(name)!;
        NumericResults.Read Read(string c) => cases.IndexOf(c) is var i && i >= 0 && NumericResults.Have(folder, call, i) ? NumericResults.Load(folder, call, i) : throw new KeyNotFoundException("not read in the run");
        if (!IsDrift(name)) return Rows(name, Combos.Build(call, combo, defs, Read), combo, places);

        bool Sum(string c, int deep) => deep < 20 && defs.TryGetValue(c, out var d) && d.Type == "linear" && d.Parts.Count > 0 && d.Parts.All(p => p.IsCombo ? Sum(p.Name, deep + 1) : solved?.OneStep(p.Name) == true);
        List<(string[] Key, double[] Values)> Of(string c, int deep)
        {
            if (Sum(c, 0)) return Rows(name, Combos.Build(call, c, defs, Read), combo, places, signed: true);
            if (deep > 20 || !defs.TryGetValue(c, out var d) || d.Type != "envelope" || d.Parts.Count == 0) throw new Combos.NotBuilt("a drift is made only for linear sums of load cases of one step, and envelopes of them");
            var most = new Dictionary<string, (string[] Key, double[] Max, double[] Min)>(StringComparer.Ordinal);
            var order = new List<string>();
            foreach (var p in d.Parts)
            {
                if (!p.IsCombo && solved?.OneStep(p.Name) != true) throw new Combos.NotBuilt($"{p.Name} has several steps, whose drifts only the program has");
                foreach (var (key, v) in p.IsCombo ? Of(p.Name, deep + 1) : Rows(name, Read(p.Name), combo, places, signed: true))
                {
                    var x = v.Select(n => n * p.Factor).ToArray();
                    if (!most.TryGetValue(key[2], out var had)) { most[key[2]] = (key, x, (double[])x.Clone()); order.Add(key[2]); continue; }
                    for (var k = 0; k < x.Length; k++) { had.Max[k] = Math.Max(had.Max[k], x[k]); had.Min[k] = Math.Min(had.Min[k], x[k]); }
                }
            }
            return order.Select(j => most[j]).SelectMany(m => new[] { ("Max", m.Max), ("Min", m.Min) }.Select(s => (new[] { m.Key[0], m.Key[1], m.Key[2], m.Key[3], s.Item1, "" }, s.Item2))).ToList();
        }
        try { return Of(combo, 0).Select(r => (r.Key, r.Values.Select((v, k) => k < 2 ? v : Math.Abs(v)).ToArray())).ToList(); }
        catch (Exception ex) when (ex is KeyNotFoundException or IOException) { throw new Combos.NotBuilt(ex.Message); }
    }

    /// <summary>A table's rows for one load case, in the fields <see cref="Keys"/> and the table's own values; <paramref name="signed"/> keeps a drift's sign.</summary>
    internal static List<(string[] Key, double[] Values)> Rows(string name, NumericResults.Read read, string loadCase, IReadOnlyList<Place> places, bool signed = false)
    {
        var obj = read.Texts.First(t => t.Name == "Obj").Values;
        var type = read.Texts.FirstOrDefault(t => t.Name == "StepType").Values;
        var step = read.Numbers.FirstOrDefault(n => n.Name == "StepNum").Values;
        var at = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        for (var i = 0; i < read.Rows; i++) if (obj[i].Length > 0) { if (!at.TryGetValue(obj[i], out var l)) at[obj[i]] = l = []; l.Add(i); }
        double[] N(string n) => read.Numbers.First(x => x.Name == n).Values;
        var columns = (IsDrift(name) ? new[] { "U1", "U2" } : ["F1", "F2", "F3", "M1", "M2", "M3"]).Select(N).ToArray();
        var rows = new List<(string[], double[])>();
        foreach (var p in places)
        {
            if (!at.TryGetValue(p.Name, out var mine)) continue;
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
        var rows = mine.ToDictionary(m => m.Key[2] + "\u0001" + m.Key[4] + "\u0001" + m.Key[5], m => m.Values);
        foreach (var r in theirs.Rows)
        {
            if (!rows.TryGetValue(r[joint] + "\u0001" + (kind < 0 ? "" : r[kind]) + "\u0001" + (step < 0 ? "" : r[step]), out var v)) return $"joint {r[joint]} was not made";
            for (var k = 0; k < at.Length; k++)
                if (!AsWritten(v[k], r[at[k]])) return $"joint {r[joint]}: {fields[k]} {r[at[k]]}, made {v[k].ToString("G6", CultureInfo.InvariantCulture)}";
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
        var places = made["places"]!.AsArray().Select(p => p!.AsArray()).Select(p => new Place(p[0]!.ToString(), p[1]!.ToString(), p[2]!.ToString(), p[3]!.ToString(), p[4]!.GetValue<double>())).ToList();
        string[] fields = [.. Keys, .. IsDrift(name) ? Drifts : Reactions];
        var rows = new List<string[]>();
        var solved = SolvedResults.Of(folder);
        foreach (var c in cases)
        {
            var i = all.IndexOf(c);
            if (i < 0)
            {
                if (defs is null || !defs.TryGetValue(c, out var def)) { notes.Add($"{name} for {c} was not read from the program in the run."); continue; }
                var same = made["combinations"]?[def.Type]?.GetValue<bool>();
                if (made["differs"]!.GetValue<bool>() || same == false) { notes.Add($"{name} for {c} is not given: what the joint results give is not the same as the program's own (the run's check)."); continue; }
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
                var modes = solved?.IsModes(c) == true;
                if (made["differs"]!.GetValue<bool>() || !modes && solved?.OneStep(c) != true || !NumericResults.Have(folder, Call(name)!, i)) { notes.Add($"{name} for {c} was not read from the program in the run."); continue; }
                rows.AddRange(Rows(name, NumericResults.Load(folder, Call(name)!, i), c, places).Select(Written));
                notes.Add($"{name} for {c}: not proven (made from the joint results, as {made["checked"]} is, which the run found the same as the program's own).");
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
