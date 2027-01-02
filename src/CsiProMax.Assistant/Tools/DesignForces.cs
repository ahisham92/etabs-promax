using System.Globalization;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// The forces a large ETABS model's beams, columns and braces are designed for ("Design Forces - Beams" and the like), made from the
/// frame forces already read. ETABS works every combination out again for these tables, whatever is asked for, and did not come back
/// in 5 minutes (Ahmed 2027-01-01: "Find a way of the slow on beam and brace"). Its own rows of designed models show what they are:
/// for each frame that was designed and each strength combination of its design, the combination's forces at its stations, a set for
/// each of the combination's steps, named "ULS1-1", "ULS1-2" and on (<see cref="Sets"/>).
/// </summary>
internal static class DesignForces
{
    /// <summary>The preferences' way for load cases of several steps that the rules here were found with.</summary>
    private const string StepByStep = "Step-by-Step - All";
    /// <summary>The other ways seen (REF6, ETABS 23.2, 2027-01-01): Step-by-Step gave every row of Step-by-Step - All, and both Envelopes the eight sets of a
    /// largest and smallest. Last Step: a nonlinear case or a time history by its last step, one of wind or earthquake with several steps by nothing (RX6 and GB2, 2027-01-01).</summary>
    private static readonly string[] BySteps = [StepByStep, "Step-by-Step"], ByEnvelope = ["Envelopes", "Envelopes - All"];
    private const char ByFactor = '\u0001', AsLive = '\u0002', NotLive = '\u0003';
    private const string StateFile = "design forces.json", Call = "FrameForce";
    private static readonly string[] Forces = ["P", "V2", "V3", "T", "M2", "M3"];
    private static CultureInfo Inv => CultureInfo.InvariantCulture;

    /// <summary>A design whose frames are in these tables: its summary tables' first words, its word on a combination, and the start of the names of its own combinations.</summary>
    private sealed record Design(string Word, string[] Summaries, string Auto, string? Preferences);
    private static readonly Design[] Designs =
    [
        new("Concrete", ["Concrete Beam Design Summary", "Concrete Column Design Summary"], "DConS", "Concrete Frame Design Preferences"),
        new("Steel", ["Steel Frame Design Summary"], "DStlS", "Steel Frame Design Preferences"),
        new("Composite", ["Composite Beam Design Summary"], "DCmpS", null),
        new("Composite Column", ["Composite Column Filled Summary", "Composite Column Encased Summary", "Composite Column Design Summary"], "DCmcS", "Composite Column Design Preferences"),
    ];

    /// <summary>One design as the Run kept it: the live load's part by turns, how it takes several steps, its combinations and members.</summary>
    private sealed record Taken(string Word, double Pattern, string Method, HashSet<string> Crack, HashSet<string> Combos, List<Member> Members);

    private const string LastStep = "Last Step";

    /// <summary>The load cases under a combination.</summary>
    private static IEnumerable<string> Under(string name, IReadOnlyDictionary<string, Combos.Def> defs, int deep = 0) => deep < 20 && defs.TryGetValue(name, out var d) ? d.Parts.SelectMany(p => Under(p.Name, defs, deep + 1)) : [name];

    /// <summary>The same places with other forces: for each force, its name, the row and what it was.</summary>
    private static NumericResults.Read With(NumericResults.Read r, Func<string, int, double, double> to) => new() { Rows = r.Rows, Width = r.Width, Nonlinear = r.Nonlinear, Texts = r.Texts, Numbers = [.. r.Numbers.Select(n => Forces.Contains(n.Name) ? (n.Name, n.Values.Select((v, i) => to(n.Name, i, v)).ToArray()) : n)] };

    /// <summary>A nonlinear case's or a time history's forces at its last step, as its largest and as its smallest.</summary>
    private static NumericResults.Read AtEnd(string name, NumericResults.Read r, IReadOnlyList<NumericResults.Read> steps)
    {
        if (Text(r, "StepType")?.Contains("Min") != true) return r; // the run kept its last step only
        if (steps.Count < 2) throw new Combos.NotBuilt($"its design takes the last step of {name}, and the run did not keep the steps one by one");
        var (end, from) = (Places(steps[^1], ""), new int[r.Rows]); Array.Fill(from, -1);
        foreach (var type in new[] { "Max", "Min" }) foreach (var (frame, rows) in Places(r, type).Frames) if (end.Frames.TryGetValue(frame, out var at) && at.Length == rows.Length) for (var i = 0; i < rows.Length; i++) from[rows[i]] = at[i];
        var values = Forces.ToDictionary(f => f, f => Number(steps[^1], f));
        return With(r, (f, i, _) => from[i] < 0 ? throw new Combos.NotBuilt($"its design takes the last step of {name}, and the run did not keep it for every frame") : values[f][from[i]]);
    }

    private sealed record Member(string Story, string Label, string Name, double Length = 0);

    /// <summary>The member a table is of ("Beam" of "Design Forces - Beams").</summary>
    private static string Kind(string table) => table[(table.LastIndexOf(' ') + 1)..].TrimEnd('s');

    /// <summary>Makes the tables a Run does not ask the program for shown from the results folder. What was done, in words.</summary>
    internal static List<string> Make(ICsiLink link, JsonObject content, string folder, IReadOnlySet<string> calls, StructuralModel model, IReadOnlyDictionary<string, Combos.Def> defs, Func<string, TableData?>? early = null)
    {
        var said = new List<string>();
        if (link.Program.Key != CsiProgram.Etabs.Key || content["manifest"] is not JsonObject manifest || manifest["left_out_for_time"] is not JsonArray cut || content["tables"] is not JsonObject tables) return said;
        var names = cut.Select(n => n?.ToString() ?? "").Where(n => ResultsCheck.IsFrameDesignForces(n) && calls.Contains(Call) || WallForcesKept.Is(n)).Distinct(StringComparer.Ordinal).ToList();
        if (names.Count == 0 || NumericResults.Index(folder) is not { } index) return said;
        // The program's own word for each frame: a column that leans is a column in its tables, and a brace by its shape alone.
        var kinds = RowsOf(tables["Frame Assignments - Summary"] as JsonObject, "UniqueName", "Type").GroupBy(r => r[0], StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First()[1], StringComparer.Ordinal);
        var lengths = new Dictionary<string, double>(StringComparer.Ordinal);
        if (names.Exists(ResultsCheck.IsFrameDesignForces)) foreach (var f in link.Frames())
        {
            kinds.TryAdd(f.Name, f.Kind);
            lengths.TryAdd(f.Name, Math.Sqrt((f.X2 - f.X1) * (f.X2 - f.X1) + (f.Y2 - f.Y1) * (f.Y2 - f.Y1) + (f.Z2 - f.Z1) * (f.Z2 - f.Z1)));
        }
        var made = new JsonObject();
        foreach (var name in names) made[ResultTools.Norm(name)] = new JsonArray();
        foreach (var d in Designs)
        {
            var members = d.Summaries.SelectMany(s => tables.Where(t => t.Key.StartsWith(s, StringComparison.OrdinalIgnoreCase))).SelectMany(t => Members(t.Value as JsonObject)).DistinctBy(m => m.Name).ToList();
            if (members.Count == 0) continue;
            var picked = model.Combos.Where(c => DesignChoices.UsesOf(c, d.Word).Contains("Strength")).Select(c => c.Name).Where(defs.ContainsKey).ToList();
            // ETABS lists a concrete frame's crack width combinations here too (a designed model of 2026-12-31).
            var crack = d.Word == "Concrete" ? model.Combos.Where(c => DesignChoices.UsesOf(c, d.Word).Contains("Crack Width")).Select(c => c.Name).Where(defs.ContainsKey).Except(picked).ToList() : [];
            picked.AddRange(crack);
            // Without a pick of the engineer's the program makes its own when the design starts.
            picked.AddRange(defs.Keys.Where(c => c.StartsWith(d.Auto, StringComparison.Ordinal) && c[d.Auto.Length..].All(char.IsAsciiDigit) && !model.Combos.Any(m => m.Name == c)).ToList());
            if (picked.Count == 0) { said.Add($"Not read: the design forces of {d.Word} design, as the combinations it took are not known."); continue; }
            // A composite beam's is that of its own preferences: a code whose factor can be changed has it in the model's text, and of the others ETABS's form
            // shows 0.75, greyed (AISC 360-16; a beam with live load and fixed ends is equal with it, ETABS 23.2, 2027-01-02). It was 1 here, after a beam without live load.
            var pattern = (d.Preferences is null ? CsiProMax.CsiTables.EtabsDesignRows.CompositePattern(model)
                : tables.Where(t => t.Key.StartsWith(d.Preferences, StringComparison.OrdinalIgnoreCase)).Select(t => First(t.Value as JsonObject, "PatLLF")).FirstOrDefault(v => v is not null)) ?? 0.75;
            var method = d.Preferences is null ? null : tables.Where(t => t.Key.StartsWith(d.Preferences, StringComparison.OrdinalIgnoreCase)).Select(t => RowsOf(t.Value as JsonObject, "MultiMethod").FirstOrDefault()?[0]).FirstOrDefault(v => v is not null);
            foreach (var name in names.Where(ResultsCheck.IsFrameDesignForces))
            {
                var of = members.Where(m => string.Equals(kinds.GetValueOrDefault(m.Name), Kind(name), StringComparison.OrdinalIgnoreCase)).ToList();
                if (of.Count == 0) continue;
                ((JsonArray)made[ResultTools.Norm(name)]!).Add(new JsonObject
                {
                    ["word"] = d.Word, ["pattern"] = pattern, ["method"] = method ?? StepByStep, ["crack"] = new JsonArray(crack.Select(c => (JsonNode)c).ToArray()), ["combinations"] = new JsonArray(picked.Select(c => (JsonNode)c).ToArray()),
                    ["members"] = new JsonArray(of.Select(m => (JsonNode)new JsonArray(m.Story, m.Label, m.Name, lengths.GetValueOrDefault(m.Name))).ToArray()),
                });
            }
        }
        var walls = names.Where(WallForcesKept.Is).ToList();
        var lessened = walls.Count > 0 ? Walls(tables, model, defs, folder, index.Stamp, walls, made, said, early) : null;
        var ready = names.Where(n => made[ResultTools.Norm(n)]!.AsArray().Count > 0).ToList();
        if (ready.Count == 0) return said;
        File.WriteAllText(Path.Combine(folder, StateFile), new JsonObject { ["stamp"] = index.Stamp, ["tables"] = made, ["reduced"] = Reductions(tables, model), ["walls"] = lessened, ["columns"] = AllOfColumns(model), ["loads"] = new JsonObject(model.LoadCases.Select(c => KeyValuePair.Create(c.Name, (JsonNode?)LoadsOf(model, c)))), ["types"] = new JsonObject(model.LoadCases.Select(c => KeyValuePair.Create(c.Name, (JsonNode?)AnalysisDefs.CaseType(c)))) }.ToJsonString());
        for (var i = cut.Count - 1; i >= 0; i--) if (ready.Contains(cut[i]?.ToString() ?? "")) cut.RemoveAt(i);
        if (cut.Count == 0) manifest.Remove("left_out_for_time");
        if (manifest["deferred"] is not JsonArray later) manifest["deferred"] = later = [];
        foreach (var n in ready) if (!later.Any(x => x?.ToString() == n)) later.Add((JsonNode)n);
        if (ready.Where(ResultsCheck.IsFrameDesignForces).ToList() is { Count: > 0 } frames) said.Add($"{string.Join(", ", frames)}: made from the frame forces of the combinations each design took, without asking {link.Program.Name}, which takes many minutes for them.");
        if (ready.Where(WallForcesKept.Is).ToList() is { Count: > 0 } some) said.Add($"{string.Join(", ", some)}: made from the pier and spandrel forces of the combinations the wall design took, without asking {link.Program.Name}, which takes a minute for them.");
        return said;
    }

    /// <summary>
    /// The piers' and spandrels' part: their forces kept for when the table is opened, and the combinations their design took. Returns what each pier's live load
    /// is reduced by, all six forces of it, from the program's own table (a spandrel's isn't: W78t of ETABS 23.2, 2027-01-02); null when that is not known.
    /// </summary>
    private static JsonObject? Walls(JsonObject tables, StructuralModel model, IReadOnlyDictionary<string, Combos.Def> defs, string folder, string stamp, List<string> names, JsonObject made, List<string> said, Func<string, TableData?>? early)
    {
        TableData? Table(string n) => tables[n] is JsonObject t && t["rows"] is JsonArray rows && t["left_out"] is null ? new TableData([.. (t["fields"] as JsonArray ?? []).Select(f => f?.ToString() ?? "")], PackRows.Texts(rows)) : early?.Invoke(n);
        var picked = model.Combos.Where(c => DesignChoices.UsesOf(c, "Wall").Contains("Strength")).Select(c => c.Name).Where(defs.ContainsKey).ToList();
        picked.AddRange(defs.Keys.Where(c => c.StartsWith("DWalS", StringComparison.Ordinal) && c.Length > 5 && c[5..].All(char.IsAsciiDigit) && !picked.Contains(c)).ToList());
        if (picked.Count == 0) { said.Add($"{string.Join(", ", names)}: read from the program, as the combinations the wall design took are not known."); return null; }
        var kept = WallForcesKept.Keep(folder, stamp, names.Select(Kind), Table);
        foreach (var name in names.Where(n => kept.Contains(Kind(n))))
        {
            var kind = Kind(name);
            foreach (var t in tables.Where(t => t.Key.StartsWith($"Shear Wall {kind} Design Summary - ", StringComparison.OrdinalIgnoreCase)).ToList())
            {
                var of = RowsOf(t.Value as JsonObject, "Story", kind).Select(r => (Story: r[0], Label: r[1])).Distinct().ToList();
                if (of.Count == 0) continue;
                var method = RowsOf(tables.FirstOrDefault(p => p.Key.Equals("Shear Wall Design Preferences - " + t.Key[(t.Key.IndexOf(" - ", StringComparison.Ordinal) + 3)..], StringComparison.OrdinalIgnoreCase)).Value as JsonObject, "MultiMethod").FirstOrDefault()?[0];
                if (method is null) { said.Add($"{name}: how the wall design takes load cases of several steps is not known, as its preferences were not read; it is taken as {StepByStep}."); method = StepByStep; }
                ((JsonArray)made[ResultTools.Norm(name)]!).Add(new JsonObject
                {
                    ["word"] = "Wall", ["pattern"] = 1.0, ["method"] = method, ["crack"] = new JsonArray(), ["combinations"] = new JsonArray(picked.Select(c => (JsonNode)c).ToArray()),
                    ["members"] = new JsonArray(of.Select(m => (JsonNode)new JsonArray(m.Story, m.Label, m.Story + WallForcesKept.Of + m.Label, 1.0)).ToArray()),
                });
            }
        }
        if (tables["Tributary Area and LLRF"] is not JsonObject table) return null;
        var by = new JsonObject();
        foreach (var r in RowsOf(table, "Type", "Story", "Label", "LLRF")) if (r[0] == "Pier" && double.TryParse(r[3], NumberStyles.Float, Inv, out var f)) by[r[1] + WallForcesKept.Of + r[2]] = f;
        foreach (var t in tables) if (t.Key.StartsWith("Shear Wall Pier Design Overwrites", StringComparison.OrdinalIgnoreCase))
            foreach (var r in RowsOf(t.Value as JsonObject, "Story", "Pier", "LLRF")) if (double.TryParse(r[2], NumberStyles.Float, Inv, out var own) && own > 0) by[r[0] + WallForcesKept.Of + r[1]] = own;
        return by;
    }

    private static IEnumerable<string[]> RowsOf(JsonObject? table, params string[] names)
    {
        var fields = (table?["fields"] as JsonArray ?? []).Select(f => f?.ToString() ?? "").ToList();
        var at = names.Select(n => fields.IndexOf(n)).ToArray();
        return at.Any(a => a < 0) ? [] : PackRows.Each(table!["rows"] as JsonArray).Select(r => at.Select(a => r[a]).ToArray());
    }

    private static IEnumerable<Member> Members(JsonObject? table) => RowsOf(table, "Story", "Label", "UniqueName").Select(r => new Member(r[0], r[1], r[2]));

    private static double? First(JsonObject? table, string field) => RowsOf(table, field).FirstOrDefault() is { } r && double.TryParse(r[0], NumberStyles.Float, Inv, out var v) ? v : null;

    /// <summary>
    /// The factor each beam's and column's live load is reduced by, from the program's own table of them (its braces are not in it, and are not reduced: DF1, 2027-01-01), or the
    /// one the engineer gave the frame in its design overwrites. Null when the table was not read, or when a factor of the engineer's is for a frame that is not known here.
    /// </summary>
    private static JsonObject? Reductions(JsonObject tables, StructuralModel model)
    {
        if (tables["Tributary Area and LLRF"] is not JsonObject table) return null;
        static double? Own(string? v) => double.TryParse(v, NumberStyles.Float, Inv, out var n) && n is not (0 or 1) ? n : null;
        static bool Frames(string name) => name.Contains("Overwrites", StringComparison.Ordinal) && !name.Contains("Slab", StringComparison.Ordinal) && !name.Contains("Wall", StringComparison.Ordinal);
        var made = new JsonObject();
        var at = new Dictionary<(string, string), string>();
        foreach (var r in RowsOf(table, "Type", "UniqueName", "LLRF", "Story", "Label"))
            if (r[0] is "Beam" or "Column" or "Brace" && double.TryParse(r[2], NumberStyles.Float, Inv, out var f)) { made[r[1]] = f; at[(r[3], r[4])] = r[1]; }
        foreach (var a in model.LineAssigns)
            foreach (var t in a.Tables ?? [])
                if (Frames(t.Key)) foreach (var row in t.Value)
                    if ((Own(row.GetValueOrDefault("LLRF")) ?? Own(row.GetValueOrDefault("RLLF"))) is { } own) { if (!at.TryGetValue((a.Story, a.Label), out var name)) return null; made[name] = own; }
        foreach (var t in tables)
            if (Frames(t.Key)) foreach (var field in new[] { "LLRF", "RLLF" }) foreach (var r in RowsOf(t.Value as JsonObject, field, "UniqueName"))
                if (Own(r[0]) is { } own) { if (!made.ContainsKey(r[1])) return null; made[r[1]] = own; }
        return made;
    }

    /// <summary>Whether the columns' moments and shears are reduced with their axial force (Design > Live Load Reduction Factors, Application to Columns: All Forces/Components).</summary>
    private static bool AllOfColumns(StructuralModel model) =>
        model.Kept?.GetValueOrDefault(EtabsDesignTools.LlrfKept)?.Exists(r => r.GetValueOrDefault("Columns")?.StartsWith("All", StringComparison.Ordinal) == true) == true
        || model.Controls.Concat(model.UnparsedLines.GetValueOrDefault("CONTROLS") ?? []).Concat(model.Passthrough.SelectMany(r => r.Lines)).Select(l => E2kText.Tokenize(l))
            .Any(w => w.Count > 1 && w[0] == "RLLF" && w.IndexOf("COLUMNALLFORCES") is > 0 and var at && at + 1 < w.Count && E2kText.Unquote(w[at + 1]).Equals("YES", StringComparison.OrdinalIgnoreCase));

    private const string Live = "live", Roof = "roof live", Reduced = "reduced", Other = "other", Lateral = "lateral", Mixed = "dead and live", Unknown = "unknown";

    /// <summary>
    /// What a load case is of, for the second set of a combination with live load (<see cref="Sets"/>). The roof's live load counts as
    /// live. A wind load leaves the second set out (a design of 2026-12-31); that an earthquake's does is taken from it. What a load of
    /// snow does the same, and one of temperature does not (RX2, 2027-01-01). What a load of another kind does is not known, and is said. A case of a dead or other load first, with live loads beside
    /// it, gives no second set of its own (the large model, 2027-01-01: its frames of steel, every row of two combinations the same).
    /// </summary>
    private static string LoadsOf(StructuralModel model, LoadCase c)
    {
        if (EarlyResults.LoadsOf(c) is not { Count: > 0 } loads) return Other;
        var kinds = loads.Select(l => model.LoadPatterns.FirstOrDefault(p => p.Name == l.Item1)?.Type switch
        {
            "Live" => Live, "Roof Live" => Roof, "Reducible Live" => Reduced, "Dead" or "Super Dead" or "Other" => Other, "Wind" or "Seismic" or "Snow" => Lateral, "Temperature" => Other, _ => Unknown,
        }).Distinct().ToList();
        if (kinds.Count > 1 && kinds.Remove(Roof) && !kinds.Contains(Live)) kinds.Add(Live);
        return kinds.Count == 1 ? kinds[0] : kinds.Contains(Lateral) ? Lateral : kinds.Count == 2 && kinds[0] == Other && kinds[1] == Live ? Mixed : kinds.Contains(Live) || kinds.Contains(Reduced) ? Unknown : kinds.Contains(Unknown) ? Unknown : Other;
    }

    /// <summary>The rows of the frame forces of one load case: each frame's places there, and the six forces.</summary>
    private sealed class At(Dictionary<string, int[]> frames, double[] stations)
    {
        public readonly Dictionary<string, int[]> Frames = frames;
        public readonly double[] Stations = stations;
    }

    private static string[]? Text(NumericResults.Read r, string n) => r.Texts.FirstOrDefault(x => x.Name == n).Values;
    private static double[] Number(NumericResults.Read r, string n) => r.Numbers.FirstOrDefault(x => x.Name == n).Values ?? throw new Combos.NotBuilt("the frame forces are not in the form known");

    /// <summary>The rows of one step type ("" for all), by frame, in the order they came.</summary>
    private static At Places(NumericResults.Read r, string type)
    {
        var (obj, step) = (Text(r, "Obj") ?? throw new Combos.NotBuilt("the frame forces are not in the form known"), Text(r, "StepType"));
        var of = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        for (var i = 0; i < r.Rows; i++)
        {
            if (type.Length > 0 && step?[i] != type) continue;
            if (!of.TryGetValue(obj[i], out var l)) of[obj[i]] = l = [];
            l.Add(i);
        }
        return new At(of.ToDictionary(x => x.Key, x => x.Value.ToArray(), StringComparer.Ordinal), Number(r, "ObjSta"));
    }

    /// <summary>
    /// The station the eight sets of an envelope turn at: the one nearest to the middle of the whole member, from joint to joint. Its
    /// stations leave the stiff ends out, so on a column with a deep slab or a wall at its top it is not the middle one (the large model of
    /// 2027-01-01: 7.2 m high, clear 6.3 m with stations at 3.15 and 3.6 turns at 3.6; clear 0.93 of 2.5 m turns at its last one).
    /// </summary>
    internal static int Turn(IReadOnlyList<double> stations, double length)
    {
        var at = 0;
        // of two as near the later one
        for (var i = 1; i < stations.Count; i++)
            if (stations[i] > stations[at] && Math.Abs(stations[i] - length / 2) <= Math.Abs(stations[at] - length / 2) + 1e-6 * length) at = i;
        return at;
    }

    /// <summary>One set of a member: its number in the combination, and the forces of each station.</summary>
    private sealed record Set(int Number, double[][] Forces);

    /// <summary>
    /// The sets of a combination for one member, as ETABS 23.2 lists them (a model of 29 combinations designed in concrete and steel,
    /// 2027-01-01: 81,130 rows, all the same):
    /// <list type="bullet">
    /// <item>load cases with one value only: the sum. With live load and no wind there is a second set, its live load by turns on the
    /// spans: a beam whose two ends it bends upwards gets the preferences' part (0.75) of V2 and M3 of the live load on the member
    /// alone, simply supported; a column or brace so bent gets none of the two;</item>
    /// <item>one load case of several steps, added straight to others of one value: a set for each step;</item>
    /// <item>any other with a largest and a smallest (an envelope, a spectrum, several steps twice or through another combination): eight
    /// sets. P and T are the largest in the first four; V3 and M3 in every first two of four, V2 and M2 in every other one, and these
    /// four change places from the middle on (<see cref="Turn"/>).</item>
    /// </list>
    /// </summary>
    private sealed class Sets
    {
        private readonly List<(NumericResults.Read Read, double Factor)> _sum = [], _live = [];
        private readonly List<NumericResults.Read> _steps = [];
        private readonly double _stepFactor;
        private readonly NumericResults.Read? _built;
        private readonly At _at, _low;
        private readonly Dictionary<NumericResults.Read, double[][]> _forces = new(ReferenceEqualityComparer.Instance);
        /// <summary>Whether the combination has a load case of several steps, and whether it has live load of its own.</summary>
        public bool Stepped { get; private set; }
        /// <summary>Whether it has the eight sets of a largest and a smallest.</summary>
        public bool Eight => _built is not null;
        public bool HasLive => _live.Count > 0;
        /// <summary>Whether it has a live load that is reduced.</summary>
        public bool Reduces { get; }
        /// <summary>Whether it is not known that the program has the same number of sets.</summary>
        public bool Unsure { get; }

        /// <param name="reduce">A load case's forces with each member's own factor on what its live load reduction takes; null when the factors are not known.</param>
        /// <param name="envelope">Whether the preferences take a load case of several steps by its largest and smallest (Envelopes, Envelopes - All).</param>
        public Sets(string combo, IReadOnlyDictionary<string, Combos.Def> defs, Func<string, NumericResults.Read> load, Func<string, IReadOnlyList<NumericResults.Read>> steps, Func<string, string> loads, Func<NumericResults.Read, NumericResults.Read>? reduce = null, bool envelope = false)
        {
            // ETABS reduces what stands in the combination itself (REF6, 2027-01-01, 18 members of concrete and steel): a load case that is a
            // reducible live load, or the whole of a combination that holds one, its dead load too. All of it is live load in the second set as well. So those go by a name of their own here.
            // Only what stands in the part itself counts (RX2, 2027-01-01): a combination that holds a live load is live load as a whole, also where that is a plain
            // one beside a dead load, and one that holds it only through another combination is neither reduced nor live load.
            static bool IsLive(string of) => of is Live or Roof or Reduced;
            bool Deep(string name, int deep) => deep > 20 ? throw new Combos.NotBuilt($"the combination {name} holds itself") : defs.TryGetValue(name, out var d) ? d.Parts.Any(p => Deep(p.Name, deep + 1)) : IsLive(loads(name));
            char? Mark(string name)
            {
                if (!defs.TryGetValue(name, out var d)) return loads(name) == Reduced ? ByFactor : null;
                var own = d.Parts.Where(p => !defs.ContainsKey(p.Name)).Select(p => loads(p.Name)).ToList();
                return own.Contains(Reduced) ? ByFactor : own.Exists(IsLive) ? AsLive : Deep(name, 0) ? NotLive : null;
            }
            var parts = defs.TryGetValue(combo, out var own) ? own.Parts : [];
            Reduces = parts.Any(p => Mark(p.Name) == ByFactor);
            if (parts.Any(p => Mark(p.Name) is not null) && (!Reduces || reduce is not null))
            {
                var (all, plain, plainSteps, plainLoads) = (new Dictionary<string, Combos.Def>(defs, StringComparer.Ordinal), load, steps, loads);
                string With(string name, char mark)
                {
                    var to = name + mark;
                    if (defs.TryGetValue(name, out var d)) all.TryAdd(to, d with { Name = to, Parts = [.. d.Parts.Select(p => (With(p.Name, mark), p.IsCombo, p.Factor))] });
                    return to;
                }
                all[combo] = own! with { Parts = [.. parts.Select(p => (Mark(p.Name) is { } mark ? With(p.Name, mark) : p.Name, p.IsCombo, p.Factor))] };
                foreach (var (n, d) in all.ToList()) all[n] = d with { Nonlinear = d.Nonlinear.Concat(new[] { ByFactor, AsLive, NotLive }.SelectMany(m => d.Nonlinear.Select(x => x + m))).ToHashSet(StringComparer.Ordinal) };
                static string Bare(string n) => n.TrimEnd(ByFactor, AsLive, NotLive);
                defs = all;
                load = n => n.EndsWith(ByFactor) ? reduce!(plain(Bare(n))) : plain(Bare(n));
                steps = n => n.EndsWith(ByFactor) ? [.. plainSteps(Bare(n)).Select(reduce!)] : plainSteps(Bare(n));
                loads = n => n.EndsWith(AsLive) ? plainLoads(Bare(n)) is Lateral ? Lateral : Live : n.EndsWith(NotLive) && IsLive(plainLoads(Bare(n))) ? Other : plainLoads(Bare(n));
            }
            var leaves = new Dictionary<string, double>(StringComparer.Ordinal);
            var linear = true;
            void Down(string name, double by, int deep)
            {
                if (deep > 20) throw new Combos.NotBuilt($"the combination {name} holds itself");
                if (!defs.TryGetValue(name, out var d)) { leaves[name] = leaves.GetValueOrDefault(name) + by; return; }
                linear &= d.Type == "linear";
                foreach (var p in d.Parts) Down(p.Name, by * p.Factor, deep + 1);
            }
            Down(combo, 1, 0);
            if (leaves.Count == 0) throw new Combos.NotBuilt($"the combination {combo} has no load case");
            var reads = leaves.Keys.ToDictionary(c => c, load, StringComparer.Ordinal);
            var several = reads.Where(r => Text(r.Value, "StepType")?.Any(t => t is not ("" or "Single Value")) == true).Select(r => r.Key).ToList();
            Stepped = several.Any(c => Text(reads[c], "StepType")!.Any(t => t is not ("" or "Single Value" or "Max")));
            var direct = !envelope && several.Count == 1 && linear && defs[combo].Parts.All(p => !defs.ContainsKey(p.Name));
            var stepped = direct ? steps(several[0]) : [];
            if (direct && Stepped && stepped.Count < 2) throw new Combos.NotBuilt($"its design has a set for each step of {several[0]}, and the run did not keep the steps one by one");
            if (linear && several.Count == 0 || stepped.Count > 1)
            {
                foreach (var (c, by) in leaves) if (!several.Contains(c)) (stepped.Count == 0 && (IsLive(loads(c)) || c.EndsWith(ByFactor)) ? _live : _sum).Add((reads[c], by));
                if (stepped.Count > 0) (_steps, _stepFactor) = ([.. stepped], leaves[several[0]]);
                else if (_live.Count > 0 && leaves.Keys.Any(c => loads(c) == Lateral)) { _sum.AddRange(_live); _live.Clear(); }
                Unsure = stepped.Count == 0 && leaves.Keys.Any(c => loads(c) == Unknown || _live.Count > 0 && loads(c) == Mixed); // a mixed case beside a live one was not in them
                _at = _low = Places(reads.First(r => !several.Contains(r.Key) || reads.Count == 1).Value, several.Count == reads.Count ? "Max" : "");
                if (several.Count == reads.Count) _at = _low = Places(_steps[0], "");
                return;
            }
            _built = Combos.Build(Call, combo, defs, load);
            (_at, _low) = (Places(_built, "Max"), Places(_built, "Min"));
        }

        private double[][] ForcesOf(NumericResults.Read r)
        {
            if (_forces.TryGetValue(r, out var f)) return f;
            return _forces[r] = Forces.Select(n => Number(r, n)).ToArray();
        }

        private readonly Dictionary<NumericResults.Read, At> _places = new(ReferenceEqualityComparer.Instance);

        /// <summary>Adds a load case's forces at the member's stations; false when it was kept without them.</summary>
        private bool Add(double[][] to, string frame, double[] stations, NumericResults.Read r, double by)
        {
            if (!_places.TryGetValue(r, out var at)) _places[r] = at = Places(r, "");
            if (!at.Frames.TryGetValue(frame, out var rows) || rows.Length != to.Length) return false;
            var f = ForcesOf(r);
            for (var i = 0; i < rows.Length; i++)
            {
                if (Math.Abs(at.Stations[rows[i]] - stations[i]) > 1e-6 * Math.Max(1, Math.Abs(stations[i]))) return false;
                for (var k = 0; k < 6; k++) to[i][k] += by * f[k][rows[i]];
            }
            return true;
        }

        private static double[][] Zero(int n) => Enumerable.Range(0, n).Select(_ => new double[6]).ToArray();

        /// <summary>
        /// The live load by turns. A member's supports are its ends where the live load bends it up, and each place between them where two stations stand on one another (a load, or a
        /// member that carries it) with the member bent up there no less than at the station before and the one after. Between two supports the live load is that of a span held at neither:
        /// less the line between the two, times the factor. From an end that is no support to the first one it is only multiplied. With less than two supports nothing is taken by turns
        /// (RX2 of ETABS 23.2, 2027-01-01).
        /// </summary>
        private static void Turns(double[] s, double[][] live, double factor)
        {
            int n = live.Length; if (n < 2) return;
            var m = live.Select(x => x[5]).ToArray(); var flat = 1e-6 * m.Max(Math.Abs); var none = 1e-9 * m.Max(Math.Abs);
            var at = new List<int>();
            if (m[0] <= none) at.Add(0);
            for (var i = 1; i < n - 1; i++) if (Math.Abs(s[i + 1] - s[i]) < 1e-6 && m[i] < -flat && m[i] <= m[i - 1] + flat && m[i] <= m[i + 1] + flat && s[i] - s[0] > 1e-6 && s[^1] - s[i] > 1e-6) at.Add(i);
            if (m[^1] <= none) at.Add(n - 1);
            if (at.Count < 2) return;
            for (var i = 0; i < n; i++)
            {
                var k = at.FindIndex(x => x >= i); // the support at or after this station
                if (k <= 0 && !(k == 0 && at[0] == 0)) { (live[i][1], live[i][5]) = k == 0 && i == at[0] ? (2 * factor * live[i][1], 0) : (factor * live[i][1], factor * live[i][5]); continue; }
                var (a, b) = k == 0 ? (at[0], at[1]) : (at[k - 1], at[k]);
                var rise = (m[b] - m[a]) / (s[b] - s[a]);
                (live[i][1], live[i][5]) = (factor * (live[i][1] + rise), factor * (m[i] - m[a] - rise * (s[i] - s[a])));
            }
        }

        public (double[] Stations, List<Set> Of)? For(string frame, bool beam, double pattern, double whole, string? wall = null)
        {
            if (!_at.Frames.TryGetValue(frame, out var rows)) return null;
            var s = rows.Select(i => _at.Stations[i]).ToArray();
            var sets = new List<Set>();
            if (_built is not null)
            {
                if (!_low.Frames.TryGetValue(frame, out var low) || low.Length != rows.Length || whole <= 0) return null;
                var f = ForcesOf(_built);
                var turn = wall == "Pier" ? double.MaxValue : s[Turn(s, whole)]; // a spandrel's right end is turned against its left, a pier's two are as one
                for (var n = 0; n < 8; n++)
                {
                    var set = Zero(rows.Length);
                    for (var i = 0; i < rows.Length; i++)
                    {
                        var second = s[i] >= turn - 1e-9 * Math.Max(1, Math.Abs(turn));
                        for (var k = 0; k < 6; k++)
                        {
                            var most = k is 0 or 3 ? n < 4 : (k is 2 or 5 ? n % 4 < 2 : n % 2 == 0) != second;
                            set[i][k] = f[k][most ? rows[i] : low[i]];
                        }
                    }
                    sets.Add(new Set(n + 1, set));
                }
                return (s, sets);
            }
            var sum = Zero(rows.Length);
            foreach (var (r, by) in _sum) if (!Add(sum, frame, s, r, by)) return null;
            if (_steps.Count > 0)
            {
                for (var n = 0; n < _steps.Count; n++) { var set = sum.Select(x => (double[])x.Clone()).ToArray(); if (!Add(set, frame, s, _steps[n], _stepFactor)) return null; sets.Add(new Set(n + 1, set)); }
                return (s, sets);
            }
            if (_live.Count == 0) return (s, [new Set(1, sum)]);
            var live = Zero(rows.Length);
            foreach (var (r, by) in _live) if (!Add(live, frame, s, r, by)) return null;
            if (wall is not null) return (s, [new Set(1, sum.Zip(live, (a, b) => a.Zip(b, (x, y) => x + y).ToArray()).ToArray())]); // no live load by turns
            sets.Add(new Set(1, sum.Zip(live, (a, b) => a.Zip(b, (x, y) => x + y).ToArray()).ToArray()));
            Turns(s, live, beam ? pattern : 0);
            sets.Add(new Set(2, sum.Zip(live, (a, b) => a.Zip(b, (x, y) => x + y).ToArray()).ToArray()));
            return (s, sets);
        }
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

    internal static bool Is(string name) => ResultsCheck.IsFrameDesignForces(name) || WallForcesKept.Is(name);

    /// <summary>Whether this table of this analysis is shown from the results folder this way.</summary>
    internal static bool Serves(string folder, string stamp, string name) => Is(name) && State(folder, stamp)?["tables"]?[ResultTools.Norm(name)] is JsonArray { Count: > 0 };

    /// <summary>One such table for the design combinations asked, in the shape the Viewer reads; those given are added to <paramref name="served"/>.</summary>
    internal static JsonObject Table(string folder, string stamp, List<string> all, string name, IReadOnlyList<string> cases, List<string> notes, List<string> served, bool text, IReadOnlyDictionary<string, Combos.Def>? defs = null, Func<string, IReadOnlyList<NumericResults.Read>>? steps = null)
    {
        var state = State(folder, stamp)!;
        var designs = state["tables"]![ResultTools.Norm(name)]!.AsArray().Select(d => new Taken(
            Word: d!["word"]?.ToString() ?? "", Pattern: d["pattern"]!.GetValue<double>(), Method: d["method"]!.ToString(), Crack: d["crack"]!.AsArray().Select(c => c!.ToString()).ToHashSet(StringComparer.Ordinal), Combos: d["combinations"]!.AsArray().Select(c => c!.ToString()).ToHashSet(StringComparer.Ordinal),
            Members: d["members"]!.AsArray().Select(m => new Member(m![0]!.ToString(), m[1]!.ToString(), m[2]!.ToString(), m.AsArray().Count > 3 ? m[3]!.GetValue<double>() : 0)).ToList())).ToList();
        var types = (state["types"] as JsonObject)?.ToDictionary(t => t.Key, t => t.Value!.ToString(), StringComparer.Ordinal);
        var loads = state["loads"]!.AsObject().ToDictionary(l => l.Key, l => l.Value!.ToString(), StringComparer.Ordinal);
        var whole = state["columns"]?.GetValue<bool>() == true;
        var wall = WallForcesKept.Is(name) ? WallForcesKept.Load(folder, stamp, Kind(name)) ?? ([], []) : default((Dictionary<string, NumericResults.Read> Cases, Dictionary<string, List<NumericResults.Read>> Steps)?);
        var factors = (state[wall is null ? "reduced" : "walls"] as JsonObject)?.ToDictionary(f => f.Key, f => f.Value!.GetValue<double>(), StringComparer.Ordinal);
        string[] fields = wall is null ? ["Story", Kind(name), "UniqueName", "Combo", "Station", .. Forces] : ["Story", Kind(name), "Combo", "Location", .. Forces];
        var places = WallForcesKept.Places(Kind(name));
        var rows = new List<string[]>();
        var solved = SolvedResults.Of(folder);
        var kept = new Dictionary<string, NumericResults.Read>(StringComparer.Ordinal);
        var lessened = new Dictionary<NumericResults.Read, NumericResults.Read>(ReferenceEqualityComparer.Instance);
        NumericResults.Read Load(string c)
        {
            if (wall is { } w) return w.Cases.GetValueOrDefault(c) ?? throw new Combos.NotBuilt($"the wall forces of {c} were not kept in the run");
            if (kept.TryGetValue(c, out var r)) return r;
            var i = all.IndexOf(c);
            return i >= 0 && NumericResults.Have(folder, Call, i) ? kept[c] = NumericResults.Load(folder, Call, i) : throw new Combos.NotBuilt($"the frame forces of {c} were not read in the run");
        }
        IReadOnlyList<NumericResults.Read> Steps(string c) => wall is { } w ? w.Steps.GetValueOrDefault(c) ?? [] : solved?.StepsShown(Call, c) is > 1 and var n ? [.. Enumerable.Range(1, n).Select(k => solved.Step(Call, c, k))] : [];
        // A column has its axial force reduced and nothing else, a beam all six forces, a brace none.
        NumericResults.Read Reduce(NumericResults.Read r)
        {
            if (lessened.TryGetValue(r, out var made)) return made;
            var of = Text(r, "Obj") ?? throw new Combos.NotBuilt("the frame forces are not in the form known");
            var by = of.Select(f => factors!.GetValueOrDefault(f, 1)).ToArray();
            bool Takes(string field) => Kind(name) is "Beam" or "Pier" ? Forces.Contains(field) : Kind(name) == "Column" && (field == "P" || whole && Forces.Contains(field));
            return lessened[r] = new NumericResults.Read { Rows = r.Rows, Width = r.Width, Nonlinear = r.Nonlinear, Texts = r.Texts, Numbers = [.. r.Numbers.Select(n => Takes(n.Name) ? (n.Name, n.Values.Zip(by, (v, f) => v * f).ToArray()) : n)] };
        }
        static string N(double v) => (Math.Abs(v) < 5e-5 ? 0 : Math.Round(v, 4)).ToString(Inv);
        var none = new List<string>();
        foreach (var c in cases)
        {
            var of = designs.Where(d => d.Combos.Contains(c)).ToList();
            if (of.Count == 0 || defs is null)
            {
                none.Add(c);
                served.Add(c);
                continue;
            }
            try
            {
                var every = steps ?? Steps;
                bool Nonlinear(string of) => types?.GetValueOrDefault(of)?.StartsWith("Nonlinear Static", StringComparison.OrdinalIgnoreCase) == true;
                Sets Plain(bool envelope, IReadOnlyDictionary<string, Combos.Def>? by = null, Func<string, NumericResults.Read>? read = null) => new(c, by ?? defs, read ?? Load, every, x => loads.GetValueOrDefault(x, Other), factors is null ? null : Reduce, envelope);
                // The combination with some load cases that count for nothing: no part of an envelope, and 0 in a sum.
                Sets Less(Func<string, bool> gone, Func<string, NumericResults.Read> read)
                {
                    bool All(string of, int deep) => deep < 20 && (defs.TryGetValue(of, out var d) ? d.Parts.TrueForAll(p => All(p.Name, deep + 1)) : gone(of));
                    var by = defs.ToDictionary(d => d.Key, d => d.Value.Type == "linear" || All(d.Key, 0) ? d.Value : d.Value with { Parts = [.. d.Value.Parts.Where(p => !All(p.Name, 0))] }, StringComparer.Ordinal);
                    return Plain(true, by, x => gone(x) ? With(read(x), (_, _, _) => 0) : read(x));
                }
                Sets By(Taken d)
                {
                    var made = Plain(ByEnvelope.Contains(d.Method));
                    if (!made.Stepped) return made;
                    if (!BySteps.Contains(d.Method) && !ByEnvelope.Contains(d.Method))
                    {
                        if (d.Method != LastStep || types is null) throw new Combos.NotBuilt($"its design takes load cases of several steps by \"{d.Method}\", and how that is done is not known here");
                        var ends = new Dictionary<string, NumericResults.Read>(StringComparer.Ordinal);
                        // A time history counts by its last step as a nonlinear case does, in a sum and in an envelope, beside a wind, an earthquake or another history (GB2, 2027-01-01).
                        bool Ends(string of) => Nonlinear(of) || types.GetValueOrDefault(of)?.Contains("History", StringComparison.OrdinalIgnoreCase) == true;
                        return Less(x => !Ends(x) && Text(Load(x), "StepType")?.Contains("Min") == true, x => !Ends(x) ? Load(x) : ends.TryGetValue(x, out var end) ? end : ends[x] = AtEnd(x, Load(x), every(x)));
                    }
                    // A composite beam's eight sets have nothing of a nonlinear case, whatever its first step; its sets for each step of one have all of it (RX2 and RX5, 2027-01-01).
                    return d.Word == "Composite" && made.Eight && Under(c, defs).Any(Nonlinear) ? Less(Nonlinear, Load) : made;
                }
                var one = By(of[0]);
                if (one.Reduces && factors is null && Kind(name) != "Spandrel") throw new Combos.NotBuilt("it has a live load that is reduced, by a factor for each member that is not known here");
                var without = new List<string>();
                var left = new List<string>();
                
                var made = new List<string[]>();
                var unsure = false;
                foreach (var d in of)
                {
                    var sets = d.Method == of[0].Method && d.Word == of[0].Word ? one : By(d);
                    unsure |= sets.Unsure; // crack width combinations are as the others (RX5, 2027-01-01)
                    foreach (var m in d.Members)
                    {
                        if (sets.Reduces && Kind(name) is not ("Brace" or "Spandrel") && !factors!.ContainsKey(m.Name)) { left.Add(m.Name); continue; }
                        if (sets.For(m.Name, Kind(name) == "Beam", d.Pattern, m.Length, wall is null ? null : Kind(name)) is not { } got) { without.Add(m.Name); continue; }
                        foreach (var set in got.Of)
                            for (var i = 0; i < set.Forces.Length; i++) made.Add(wall is null ? [m.Story, m.Label, m.Name, $"{c}-{set.Number.ToString(Inv)}", N(got.Stations[i]), .. set.Forces[i].Select(N)]
                                : [m.Story, m.Label, $"{c}-{set.Number.ToString(Inv)}", places[(int)got.Stations[i]], .. set.Forces[i].Select(N)]);
                    }
                }
                rows.AddRange(made);
                if (without.Count > 0) notes.Add($"{name} for {c} is without {(wall is null ? "frame" : "wall")} {string.Join(", ", without.Take(8).Select(n => n.Replace(WallForcesKept.Of, ' ')))}{(without.Count > 8 ? $" and {without.Count - 8} more" : "")}: the run did not keep the forces there in each of its load cases.");
                if (left.Count > 0) notes.Add($"{name} for {c} is without {(wall is null ? "frame" : "wall")} {string.Join(", ", left.Take(8).Select(n => n.Replace(WallForcesKept.Of, ' ')))}{(left.Count > 8 ? $" and {left.Count - 8} more" : "")}: its live load is reduced there in a way that was not held against a design yet.");
                if (unsure) notes.Add($"{name} for {c}: not proven (it has a load of a kind that was not in the designs this was held against).");
                served.Add(c);
            }
            catch (Exception ex) when (ex is Combos.NotBuilt or IOException) { notes.Add($"{name} for {c} is not given: {ex.Message.Replace(ByFactor.ToString(), "")}."); }
        }
        if (none.Count > 0)
        {
            var some = designs.SelectMany(d => d.Combos).Distinct().ToList();
            notes.Add($"{name} has no rows for {string.Join(", ", none.Take(3))}{(none.Count > 3 ? $" and {none.Count - 3} more" : "")}: no design of these members took {(none.Count > 1 ? "them" : "it")}. Choose one of the {some.Count} combinations they were designed for, such as {string.Join(", ", some.Take(3))}.");
        }
        return new JsonObject
        {
            ["name"] = name, ["fields"] = new JsonArray(fields.Select(f => (JsonNode)f).ToArray()),
            [text ? "text" : "rows"] = text ? string.Join('\n', rows.Select(r => string.Join('\t', r))) : new JsonArray(rows.Select(r => (JsonNode)new JsonArray(r.Select(x => (JsonNode)x).ToArray())).ToArray()),
        };
    }
}
