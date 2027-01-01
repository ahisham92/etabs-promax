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
    /// largest and smallest. Last Step is not among them: there a wind load of several steps counted for nothing, and no case with a last step was in the model.</summary>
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

    private sealed record Member(string Story, string Label, string Name, double Length = 0);

    /// <summary>The member a table is of ("Beam" of "Design Forces - Beams").</summary>
    private static string Kind(string table) => table[(table.LastIndexOf(' ') + 1)..].TrimEnd('s');

    /// <summary>Makes the tables a Run does not ask the program for shown from the results folder. What was done, in words.</summary>
    internal static List<string> Make(ICsiLink link, JsonObject content, string folder, IReadOnlySet<string> calls, StructuralModel model, IReadOnlyDictionary<string, Combos.Def> defs)
    {
        var said = new List<string>();
        if (link.Program.Key != CsiProgram.Etabs.Key || content["manifest"] is not JsonObject manifest || manifest["left_out_for_time"] is not JsonArray cut || content["tables"] is not JsonObject tables) return said;
        var names = cut.Select(n => n?.ToString() ?? "").Where(ResultsCheck.IsFrameDesignForces).Distinct(StringComparer.Ordinal).ToList();
        if (names.Count == 0 || !calls.Contains(Call) || NumericResults.Index(folder) is not { } index) return said;
        // The program's own word for each frame: a column that leans is a column in its tables, and a brace by its shape alone.
        var kinds = RowsOf(tables["Frame Assignments - Summary"] as JsonObject, "UniqueName", "Type").GroupBy(r => r[0], StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First()[1], StringComparer.Ordinal);
        var lengths = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var f in link.Frames())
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
            var pattern = d.Preferences is null ? 1 : // a composite beam's has no such part (RX2, 2027-01-01)
                tables.Where(t => t.Key.StartsWith(d.Preferences, StringComparison.OrdinalIgnoreCase)).Select(t => First(t.Value as JsonObject, "PatLLF")).FirstOrDefault(v => v is not null) ?? 0.75;
            var method = d.Preferences is null ? null : tables.Where(t => t.Key.StartsWith(d.Preferences, StringComparison.OrdinalIgnoreCase)).Select(t => RowsOf(t.Value as JsonObject, "MultiMethod").FirstOrDefault()?[0]).FirstOrDefault(v => v is not null);
            foreach (var name in names)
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
        var ready = names.Where(n => made[ResultTools.Norm(n)]!.AsArray().Count > 0).ToList();
        if (ready.Count == 0) return said;
        File.WriteAllText(Path.Combine(folder, StateFile), new JsonObject { ["stamp"] = index.Stamp, ["tables"] = made, ["reduced"] = Reductions(tables, model), ["loads"] = new JsonObject(model.LoadCases.Select(c => KeyValuePair.Create(c.Name, (JsonNode?)LoadsOf(model, c)))) }.ToJsonString());
        for (var i = cut.Count - 1; i >= 0; i--) if (ready.Contains(cut[i]?.ToString() ?? "")) cut.RemoveAt(i);
        if (cut.Count == 0) manifest.Remove("left_out_for_time");
        if (manifest["deferred"] is not JsonArray later) manifest["deferred"] = later = [];
        foreach (var n in ready) if (!later.Any(x => x?.ToString() == n)) later.Add((JsonNode)n);
        said.Add($"{string.Join(", ", ready)}: made from the frame forces of the combinations each design took, without asking {link.Program.Name}, which takes many minutes for them.");
        return said;
    }

    private static IEnumerable<string[]> RowsOf(JsonObject? table, params string[] names)
    {
        var fields = (table?["fields"] as JsonArray ?? []).Select(f => f?.ToString() ?? "").ToList();
        var at = names.Select(n => fields.IndexOf(n)).ToArray();
        return at.Any(a => a < 0) ? [] : (table!["rows"] as JsonArray ?? []).OfType<JsonArray>().Select(r => at.Select(a => r[a]?.ToString() ?? "").ToArray());
    }

    private static IEnumerable<Member> Members(JsonObject? table) => RowsOf(table, "Story", "Label", "UniqueName").Select(r => new Member(r[0], r[1], r[2]));

    private static double? First(JsonObject? table, string field) => RowsOf(table, field).FirstOrDefault() is { } r && double.TryParse(r[0], NumberStyles.Float, Inv, out var v) ? v : null;

    /// <summary>
    /// The factor each beam's and column's live load is reduced by, from the program's own table of them (its braces are not in it, and are not reduced: DF1, 2027-01-01). Null when
    /// it was not read, when a frame was given a factor of its own, or when the columns' moments and shears are to be reduced too, which no designed model has shown.
    /// </summary>
    private static JsonObject? Reductions(JsonObject tables, StructuralModel model)
    {
        if (tables["Tributary Area and LLRF"] is not JsonObject table) return null;
        static bool Own(string? v) => v is { Length: > 0 } && !(double.TryParse(v, NumberStyles.Float, Inv, out var n) && n is 0 or 1);
        var lines = model.Controls.Concat(model.UnparsedLines.GetValueOrDefault("CONTROLS") ?? []).Concat(model.Passthrough.SelectMany(r => r.Lines)).Select(l => E2kText.Tokenize(l)).ToList();
        if (lines.Any(w => w.Count > 1 && w[0] == "RLLF" && w.IndexOf("COLUMNALLFORCES") is > 0 and var at && at + 1 < w.Count && E2kText.Unquote(w[at + 1]).Equals("YES", StringComparison.OrdinalIgnoreCase))) return null;
        if (model.Kept?.GetValueOrDefault(EtabsDesignTools.LlrfKept)?.Exists(r => r.GetValueOrDefault("Columns")?.StartsWith("All", StringComparison.Ordinal) == true) == true) return null;
        static bool Frames(string name) => name.Contains("Overwrites", StringComparison.Ordinal) && !name.Contains("Slab", StringComparison.Ordinal) && !name.Contains("Wall", StringComparison.Ordinal);
        if (model.DefinitionTables?.Any(t => Frames(t.Key) && t.Value.Exists(r => Own(r.GetValueOrDefault("LLRF")) || Own(r.GetValueOrDefault("RLLF")))) == true) return null;
        if (tables.Any(t => Frames(t.Key) && (RowsOf(t.Value as JsonObject, "LLRF").Any(r => Own(r[0])) || RowsOf(t.Value as JsonObject, "RLLF").Any(r => Own(r[0]))))) return null;
        if (lines.Any(w => w.Count > 2 && w[0] is not "RLLF" && !w[0].StartsWith("SLAB", StringComparison.Ordinal) && !w[0].StartsWith("PIER", StringComparison.Ordinal) && !w[0].StartsWith("SPANDREL", StringComparison.Ordinal)
            && Enumerable.Range(1, w.Count - 2).Any(i => w[i] is "RLLF" or "LLRF" && Own(E2kText.Unquote(w[i + 1]))))) return null;
        var made = new JsonObject();
        foreach (var r in RowsOf(table, "Type", "UniqueName", "LLRF")) if (r[0] is "Beam" or "Column" or "Brace" && double.TryParse(r[2], NumberStyles.Float, Inv, out var f)) made[r[1]] = f;
        return made;
    }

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

        /// <summary>The member's stations and its sets; null when they were not all kept.</summary>
        /// <summary>Whether the member last asked for has its live load parted between its ends, in a way not known here.</summary>
        public bool Parted { get; private set; }

        public (double[] Stations, List<Set> Of)? For(string frame, bool beam, double pattern, double whole)
        {
            Parted = false;
            if (!_at.Frames.TryGetValue(frame, out var rows)) return null;
            var s = rows.Select(i => _at.Stations[i]).ToArray();
            var sets = new List<Set>();
            if (_built is not null)
            {
                if (!_low.Frames.TryGetValue(frame, out var low) || low.Length != rows.Length || whole <= 0) return null;
                var f = ForcesOf(_built);
                var turn = s[Turn(s, whole)];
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
            sets.Add(new Set(1, sum.Zip(live, (a, b) => a.Zip(b, (x, y) => x + y).ToArray()).ToArray()));
            // Where the live load bends the beam up the most between its ends, as over a support, the program takes its parts on their own (3 of 27 beams of REF6
            // in two combinations, 49 of 70,328 rows); how it parts it is not known.
            var bent = live.Select(x => x[5]).ToArray(); // as it is before its turns
            var (first, last, length) = (live[0][5], live[^1][5], s[^1] - s[0]);
            var flat = 1e-9 * live.Max(x => Math.Abs(x[5]));
            if (first <= flat && last <= flat && length > 0)
                for (var i = 0; i < live.Length; i++)
                    (live[i][1], live[i][5]) = beam ? (pattern * (live[i][1] + (last - first) / length), pattern * (live[i][5] - first - (last - first) * (s[i] - s[0]) / length)) : (0, 0);
            // Where it bends the member up between its ends too, the program takes such a place for a support and the spans beside it by turns; also a loaded member it bends up at one
            // end only is not as above. How it picks the places is not known, so those members are named (RX2, 2027-01-01: 3 of 25 beams in most combinations, all 11 that a live load
            // lifts; of the columns only the 2 that carry load between their ends).
            bool up = first <= flat && last <= flat, one = !up && (first < -flat || last < -flat);
            if (length > 0 && live.Length > 2 && live.Any(x => Math.Abs(x[1] - live[0][1]) > 1e-6 * live.Max(y => Math.Abs(y[1])) || beam && one))
                Parted = Enumerable.Range(1, live.Length - 2).Any(i => bent[i] < -flat && (!up && s[i] - s[0] >= 0.25 * length && s[^1] - s[i] >= 0.25 * length || beam && bent[i] < bent[i - 1] - flat && bent[i + 1] > bent[i] + flat))
                    || beam && one && bent.Max() > Math.Max(first, last) + flat;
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

    /// <summary>Whether this table of this analysis is shown from the results folder this way.</summary>
    internal static bool Serves(string folder, string stamp, string name) => ResultsCheck.IsFrameDesignForces(name) && State(folder, stamp)?["tables"]?[ResultTools.Norm(name)] is JsonArray { Count: > 0 };

    /// <summary>One such table for the design combinations asked, in the shape the Viewer reads; those given are added to <paramref name="served"/>.</summary>
    internal static JsonObject Table(string folder, string stamp, List<string> all, string name, IReadOnlyList<string> cases, List<string> notes, List<string> served, bool text, IReadOnlyDictionary<string, Combos.Def>? defs = null, Func<string, IReadOnlyList<NumericResults.Read>>? steps = null)
    {
        var state = State(folder, stamp)!;
        var designs = state["tables"]![ResultTools.Norm(name)]!.AsArray().Select(d => (
            Word: d!["word"]?.ToString() ?? "", Pattern: d["pattern"]!.GetValue<double>(), Method: d["method"]!.ToString(), Crack: d["crack"]!.AsArray().Select(c => c!.ToString()).ToHashSet(StringComparer.Ordinal), Combos: d["combinations"]!.AsArray().Select(c => c!.ToString()).ToHashSet(StringComparer.Ordinal),
            Members: d["members"]!.AsArray().Select(m => new Member(m![0]!.ToString(), m[1]!.ToString(), m[2]!.ToString(), m.AsArray().Count > 3 ? m[3]!.GetValue<double>() : 0)).ToList())).ToList();
        var loads = state["loads"]!.AsObject().ToDictionary(l => l.Key, l => l.Value!.ToString(), StringComparer.Ordinal);
        var factors = (state["reduced"] as JsonObject)?.ToDictionary(f => f.Key, f => f.Value!.GetValue<double>(), StringComparer.Ordinal);
        string[] fields = ["Story", Kind(name), "UniqueName", "Combo", "Station", .. Forces];
        var rows = new List<string[]>();
        var solved = SolvedResults.Of(folder);
        var kept = new Dictionary<string, NumericResults.Read>(StringComparer.Ordinal);
        var lessened = new Dictionary<NumericResults.Read, NumericResults.Read>(ReferenceEqualityComparer.Instance);
        NumericResults.Read Load(string c)
        {
            if (kept.TryGetValue(c, out var r)) return r;
            var i = all.IndexOf(c);
            return i >= 0 && NumericResults.Have(folder, Call, i) ? kept[c] = NumericResults.Load(folder, Call, i) : throw new Combos.NotBuilt($"the frame forces of {c} were not read in the run");
        }
        IReadOnlyList<NumericResults.Read> Steps(string c) => solved?.StepsShown(Call, c) is > 1 and var n ? [.. Enumerable.Range(1, n).Select(k => solved.Step(Call, c, k))] : [];
        // A column has its axial force reduced and nothing else, a beam all six forces, a brace none.
        NumericResults.Read Reduce(NumericResults.Read r)
        {
            if (lessened.TryGetValue(r, out var made)) return made;
            var of = Text(r, "Obj") ?? throw new Combos.NotBuilt("the frame forces are not in the form known");
            var by = of.Select(f => factors!.GetValueOrDefault(f, 1)).ToArray();
            bool Takes(string field) => Kind(name) == "Beam" ? Forces.Contains(field) : Kind(name) == "Column" && field == "P";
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
                Sets By(bool envelope) => new(c, defs, Load, steps ?? Steps, x => loads.GetValueOrDefault(x, Other), factors is null ? null : Reduce, envelope);
                var one = By(ByEnvelope.Contains(of[0].Method));
                if (one.Stepped && of.FirstOrDefault(d => !BySteps.Contains(d.Method) && !ByEnvelope.Contains(d.Method)) is { Method: not null } way) throw new Combos.NotBuilt($"its design takes load cases of several steps by \"{way.Method}\", and how that is done is not known here");
                if (one.Reduces && factors is null) throw new Combos.NotBuilt("it has a live load that is reduced, by a factor for each member that is not known here");
                var without = new List<string>();
                var left = new List<string>();
                var parted = new List<string>(); var mixed = new List<string>();
                var made = new List<string[]>();
                var unsure = false;
                foreach (var d in of)
                {
                    var sets = ByEnvelope.Contains(d.Method) == ByEnvelope.Contains(of[0].Method) ? one : By(ByEnvelope.Contains(d.Method));
                    unsure |= sets.Unsure || sets.HasLive && d.Crack.Contains(c);
                    foreach (var m in d.Members)
                    {
                        if (sets.Reduces && Kind(name) != "Brace" && !factors!.ContainsKey(m.Name)) { left.Add(m.Name); continue; }
                        if (sets.For(m.Name, Kind(name) == "Beam", d.Pattern, m.Length) is not { } got) { without.Add(m.Name); continue; }
                        // a composite beam in the eight sets of a largest and smallest is not as another member there (CB1 of RX2 with a nonlinear case, 2027-01-01)
                        if (d.Word == "Composite" && got.Of.Count == 8 && got.Of.Exists(x => x.Forces.Zip(got.Of[0].Forces).Any(z => z.First.Zip(z.Second).Any(v => Math.Abs(v.First - v.Second) > 1e-6)))) { mixed.Add(m.Name); continue; }
                        if (sets.Parted) { parted.Add(m.Name); continue; }
                        foreach (var set in got.Of)
                            for (var i = 0; i < set.Forces.Length; i++) made.Add([m.Story, m.Label, m.Name, $"{c}-{set.Number.ToString(Inv)}", N(got.Stations[i]), .. set.Forces[i].Select(N)]);
                    }
                }
                rows.AddRange(made);
                if (without.Count > 0) notes.Add($"{name} for {c} is without frame {string.Join(", ", without.Take(8))}{(without.Count > 8 ? $" and {without.Count - 8} more" : "")}: the run did not keep the forces there in each of its load cases.");
                if (left.Count > 0) notes.Add($"{name} for {c} is without frame {string.Join(", ", left.Take(8))}{(left.Count > 8 ? $" and {left.Count - 8} more" : "")}: its live load is reduced there in a way that was not held against a design yet.");
                if (parted.Count > 0) notes.Add($"{name} for {c} is without frame {string.Join(", ", parted.Take(8))}{(parted.Count > 8 ? $" and {parted.Count - 8} more" : "")}: its live load bends it upwards the most between its ends, and how the program takes it by turns there is not known.");
                if (mixed.Count > 0) notes.Add($"{name} for {c} is without the composite beams {string.Join(", ", mixed.Take(8))}{(mixed.Count > 8 ? $" and {mixed.Count - 8} more" : "")}: how the program takes a largest and smallest there is not known.");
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
