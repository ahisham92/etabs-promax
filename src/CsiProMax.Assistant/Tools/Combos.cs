using System.Globalization;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// The load combinations of a large model's joint and member results, built in the Engine from the load case results
/// the run read (NumericResults), with the program's own combination definitions (the model's COMBO lines). Ahmed
/// 2026-11-29 14:12: "let us follow load cases and do mathematics in our model ... but we need to make sure results would
/// be 100% the same": the program took 387 s for the shell forces of one combination of his model (497 of them), against
/// 10.5 s for a load case. Every run checks one combination of each kind against the program (<see cref="Compare"/>).
///
/// How each kind is built, as the CSI analysis reference gives it: a load case with a maximum and a minimum (a response
/// spectrum, an envelope of a multi-step case) takes part with both; a spectrum, which gives only a maximum, is plus or
/// minus that. Linear add: the scaled results added, the maximum from each part's larger, the minimum from its smaller.
/// Envelope: the largest maximum and the smallest minimum. Absolute add: the scaled absolute values added, plus or minus.
/// SRSS: the square root of the sum of the squares, plus or minus. Range add: the positive maxima added, and the negative
/// minima. Shell principal values (FMax, FMin, the angle, von Mises; the same for moments, stresses) are worked out from
/// the combined components, as the program does; the maximum and minimum rows have none (zeros), as ETABS 23.2 and SAP2000
/// 26.3 give them. A combination with a modal or step-by-step case is not built.
/// </summary>
public static class Combos
{
    /// <summary>One combination as the model defines it.</summary>
    public sealed record Def(string Name, string Type, List<(string Name, bool IsCombo, double Factor)> Parts)
    {
        /// <summary>The model's nonlinear static load cases that may keep several steps (<see cref="Mark"/>); the same set for all its combinations.</summary>
        internal IReadOnlySet<string> Nonlinear { get; init; } = NoCases;

        /// <summary>
        /// Whether the program is known to make an absolute, SRSS or range combination of such cases from each one's largest and smallest, and only a linear one step by
        /// step: SAP2000 does (RS17, 26.3, 2027-01-01). Of the others it has not been seen, and they are asked.
        /// </summary>
        internal bool OnlyLinear { get; init; }

        /// <summary>Whether two cases of several steps in it are added step by step, or may be.</summary>
        internal bool ByStep => Type == "linear" || Type != "envelope" && !OnlyLinear;
    }

    private static readonly IReadOnlySet<string> NoCases = new HashSet<string>(StringComparer.Ordinal);

    private static IReadOnlySet<string> NonlinearOf(IReadOnlyDictionary<string, Def> defs) => defs.Values.FirstOrDefault()?.Nonlinear ?? NoCases;

    /// <summary>
    /// The combinations with the model's nonlinear static load cases named on them. The program adds two of those up step by step and then
    /// takes the largest and smallest, which the largest and smallest of each do not give: ours was too wide (Ahmed 2027-01-01). A case that
    /// keeps its final state only has one value and is added as any other, so with <paramref name="link"/> the program is asked which those are.
    /// </summary>
    internal static Dictionary<string, Def> Mark(IReadOnlyDictionary<string, Def> defs, StructuralModel model, ICsiLink? link = null)
    {
        var sap = model.Target == ProgramOptions.Sap2000;
        // time histories are added up the same way (SAP2000 26.3, our model RS17, 2027-01-01): two in one combination gave the sum of each one's largest until 0.5.1
        var histories = model.LoadCases.Where(c => AnalysisDefs.CaseType(c).Contains("History", StringComparison.OrdinalIgnoreCase)).Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        // ETABS adds only time histories step by step; of nonlinear cases it adds each one's largest and each one's smallest, beside each other and beside a history
        // (ETABS 23.2, our model RX1, 2027-01-01: 10 combinations, base and joint reactions and piers, 16,080 values, all the same; two histories beside a nonlinear case as well, RX7M, 4.3 million values); SAP2000 adds those step by step too // ETABS itself
        var all = model.LoadCases.Where(c => sap && AnalysisDefs.CaseType(c).StartsWith("Nonlinear Static", StringComparison.OrdinalIgnoreCase)).Select(c => c.Name).Concat(histories).ToHashSet(StringComparer.Ordinal);
        var marked = defs.ToDictionary(d => d.Key, d => d.Value with { Nonlinear = all, OnlyLinear = sap }, StringComparer.Ordinal);
        if (link is null || all.Count < 2 || Whole(marked).Count == 0) return marked;
        var many = all.Where(c => histories.Contains(c) || !(CsiTools.Try(link, "read which steps a nonlinear case keeps", "LoadCases.StaticNonlinear.GetResultsSaved", CsiTools.D(("Name", c))) is { } saved
            && ApiCall.Value(saved, "SaveMultipleSteps")?.ToString().Equals("false", StringComparison.OrdinalIgnoreCase) == true)).ToHashSet(StringComparer.Ordinal);
        return defs.ToDictionary(d => d.Key, d => d.Value with { Nonlinear = many, OnlyLinear = sap }, StringComparer.Ordinal);
    }

    /// <summary>
    /// The combinations that are read from the program whole, as they are not built here: those that add two or more nonlinear static load cases
    /// of several steps, themselves or through other combinations (<see cref="Mark"/>). One that only envelopes them is built from them.
    /// </summary>
    internal static List<string> Whole(IReadOnlyDictionary<string, Def> defs)
    {
        var nonlinear = NonlinearOf(defs);
        if (nonlinear.Count < 2) return [];
        var stepped = new Dictionary<string, bool>(StringComparer.Ordinal);
        bool Stepped(string name, int deep)
        {
            if (!defs.TryGetValue(name, out var d)) return nonlinear.Contains(name);
            if (stepped.TryGetValue(name, out var had)) return had;
            return stepped[name] = deep < 20 && d.Parts.Any(p => Stepped(p.Name, deep + 1));
        }
        return defs.Values.Where(d => d.ByStep && !nonlinear.Contains(d.Name) && d.Parts.Count(p => Stepped(p.Name, 0)) > 1).Select(d => d.Name).ToList();
    }

    /// <summary>Whether a combination is one of <paramref name="whole"/> or has one of them in it.</summary>
    private static bool Has(string combo, IReadOnlyDictionary<string, Def> defs, ICollection<string> whole, int deep = 0) =>
        whole.Count > 0 && deep < 20 && (whole.Contains(combo) || defs.TryGetValue(combo, out var d) && d.Parts.Any(p => Has(p.Name, defs, whole, deep + 1)));

    /// <summary>The model's combinations by name, from their COMBO lines (TYPE; LOADCASE or LOADCOMBO with SF).</summary>
    internal static Dictionary<string, Def> Of(IEnumerable<LoadCombo> combos)
    {
        var defs = new Dictionary<string, Def>(StringComparer.Ordinal);
        foreach (var c in combos)
        {
            var type = "Linear Add";
            var parts = new List<(string, bool, double)>();
            foreach (var l in c.Lines)
            {
                if (l.Count == 0) continue;
                var t = l.FindIndex(x => string.Equals(x.Trim('"'), "TYPE", StringComparison.OrdinalIgnoreCase));
                if (t >= 0 && t + 1 < l.Count) type = l[t + 1].Trim('"');
                if (l[0] is "LOADCASE" or "LOADCOMBO" && l.Count >= 2)
                {
                    var sf = l.FindIndex(x => string.Equals(x, "SF", StringComparison.OrdinalIgnoreCase));
                    var f = sf >= 0 && sf + 1 < l.Count && double.TryParse(l[sf + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 1;
                    parts.Add((l[1].Trim('"'), l[0] == "LOADCOMBO", f));
                }
            }
            defs[c.Name] = new Def(c.Name, Kind(type), parts);
        }
        return defs;
    }

    /// <summary>
    /// The combinations of the model that ran. SAP2000 makes its design combinations again when a design starts, under new
    /// names (model RM, 2026-12-30: DCON1 and DCON2 became DCON3 and DCON4), so when it has one the model's file did not,
    /// they are all read from the program: an old name may stand for another combination now. After a design
    /// (<paramref name="designed"/>) they are read whatever their names: K1's DSTL1 kept its name and got other factors.
    /// </summary>
    internal static IReadOnlyDictionary<string, Def> AsRan(ICsiLink link, IReadOnlyDictionary<string, Def> defs, IReadOnlyList<string> combos, bool designed = false)
    {
        if (!designed && combos.All(defs.ContainsKey)) return defs;
        var read = new Dictionary<string, Def>(StringComparer.Ordinal);
        foreach (var name in combos)
        {
            var type = CsiTools.Try(link, "read a combination's type", "RespCombo.GetTypeOAPI", CsiTools.D(("Name", name))) is { } t ? ApiCall.Value(t, "ComboType")?.ToString() : null;
            var kind = type switch { "0" => "linear", "1" => "envelope", "2" => "absolute", "3" => "srss", "4" => "range", _ => null };
            if (kind is null || CsiTools.Try(link, "read a combination's cases", "RespCombo.GetCaseList", CsiTools.D(("Name", name))) is not { } list
                || ApiCall.Value(list, "SF") is not System.Text.Json.Nodes.JsonArray factors) continue;
            var names = CsiTools.Names(list, "CName");
            var kinds = ApiCall.Value(list, "CNameType") as System.Text.Json.Nodes.JsonArray;
            if (names.Count == 0 || factors.Count < names.Count) continue;
            // CNameType 1 is a combination, 0 a load case
            read[name] = new Def(name, kind, names.Select((n, i) => (n, kinds is not null && i < kinds.Count && kinds[i]?.ToString() is "1" or "Combo" or "LoadCombo", double.Parse(factors[i]!.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture))).ToList()) { Nonlinear = NonlinearOf(defs), OnlyLinear = defs.Values.FirstOrDefault()?.OnlyLinear == true };
        }
        if (read.Count == 0) return defs;
        // one the program would not tell of stays as the file has it
        foreach (var name in combos) if (!read.ContainsKey(name) && defs.TryGetValue(name, out var own)) read[name] = own;
        return read;
    }

    private static string KeptFile(string folder, string copyName) => System.IO.Path.Combine(folder, copyName + " combinations.json");

    /// <summary>Keeps the combinations of the model that ran beside its copy, for the results built when they are shown (<see cref="Kept"/>).</summary>
    internal static void Keep(string folder, string copyName, string stamp, IReadOnlyDictionary<string, Def> defs)
    {
        try
        {
            System.IO.File.WriteAllText(KeptFile(folder, copyName), new System.Text.Json.Nodes.JsonObject
            {
                ["stamp"] = stamp, ["onlyLinear"] = defs.Values.FirstOrDefault()?.OnlyLinear == true,
                ["nonlinear"] = new System.Text.Json.Nodes.JsonArray(NonlinearOf(defs).Select(c => (System.Text.Json.Nodes.JsonNode)c).ToArray()),
                ["combinations"] = new System.Text.Json.Nodes.JsonArray(defs.Values.Select(d => (System.Text.Json.Nodes.JsonNode)new System.Text.Json.Nodes.JsonObject
                {
                    ["name"] = d.Name, ["type"] = d.Type,
                    ["parts"] = new System.Text.Json.Nodes.JsonArray(d.Parts.Select(p => (System.Text.Json.Nodes.JsonNode)new System.Text.Json.Nodes.JsonArray(p.Name, p.IsCombo, p.Factor)).ToArray()),
                }).ToArray()),
            }.ToJsonString());
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The combinations <see cref="Keep"/> kept for the run with this stamp; null when there are none of it. A run before 0.5.2 kept no word of its nonlinear cases: they are the <paramref name="model"/>'s.</summary>
    internal static Dictionary<string, Def>? Kept(string folder, string copyName, string stamp, StructuralModel? model = null)
    {
        try
        {
            if (!System.IO.File.Exists(KeptFile(folder, copyName)) || System.Text.Json.Nodes.JsonNode.Parse(System.IO.File.ReadAllText(KeptFile(folder, copyName))) is not { } o || o["stamp"]?.ToString() != stamp) return null;
            var nonlinear = (o["nonlinear"] as System.Text.Json.Nodes.JsonArray)?.Select(c => c!.ToString()).ToHashSet(StringComparer.Ordinal);
            var kept = o["combinations"]!.AsArray().Select(d => new Def(d!["name"]!.ToString(), d["type"]!.ToString(),
                d["parts"]!.AsArray().Select(p => (p![0]!.ToString(), p[1]!.GetValue<bool>(), p[2]!.GetValue<double>())).ToList()) { Nonlinear = nonlinear ?? NoCases, OnlyLinear = o["onlyLinear"]?.GetValue<bool>() == true }).ToDictionary(d => d.Name, StringComparer.Ordinal);
            return nonlinear is null && model is not null ? Mark(kept, model) : kept;
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException or NullReferenceException or ArgumentException or FormatException) { return null; }
    }

    /// <summary>The kind of a combination by its TYPE: linear, envelope, absolute, srss or range.</summary>
    internal static string Kind(string type) => ResultTools.Norm(type) switch
    {
        "envelope" => "envelope",
        "absoluteadd" or "absadd" or "absolute" => "absolute",
        "srss" => "srss",
        "rangeadd" or "range" => "range",
        _ => "linear",
    };

    /// <summary>A combination that cannot be built from the load cases read (a modal or step-by-step case, a missing case).</summary>
    internal sealed class NotBuilt(string why) : Exception(why);

    /// <summary>The fields that name a row (and so are not added): texts and the stations along a member.</summary>
    private static bool IsKeyNumber(string name) => name is "ObjSta" or "ElmSta" or "StepNum";

    /// <summary>A part's results on the combination's rows: the maximum and minimum of each value field, and whether they differ.</summary>
    /// <remarks>
    /// A load case with one value a row gives its own columns, as its largest and its smallest alike: a large model's shell
    /// combination made two new sets of them for each load case in it, and took 11 s for half a million rows (Ahmed
    /// 2026-12-31). They are only read. A field worked out afterwards (<see cref="Principal.Fields"/>) is null.
    /// </remarks>
    private sealed class Part(int fields)
    {
        public readonly double[]?[] Max = new double[]?[fields];
        public readonly double[]?[] Min = new double[]?[fields];
        public bool Multi;
        /// <summary>Whether its columns are the load case's own, which others read too.</summary>
        public bool Shared;
        /// <summary>Whether its largest and smallest are of a nonlinear case's steps, which the program adds up step by step.</summary>
        public bool Stepped;
    }

    /// <summary>Does something for all of so many rows, on every processor when there are many of them.</summary>
    internal static void Each(int rows, Action<int, int> range)
    {
        if (rows < 20_000) { range(0, rows); return; }
        Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(0, rows), r => range(r.Item1, r.Item2));
    }

    /// <summary>A column's values at the rows given.</summary>
    private static T[] Pick<T>(T[] values, int rows, Func<int, int> from)
    {
        var o = new T[rows];
        Each(rows, (a, b) => { for (var i = a; i < b; i++) o[i] = values[from(i)]; });
        return o;
    }

    /// <summary>
    /// A combination's results for one call, in the shape a load case's are read in (names, then numbers; a combination
    /// with a maximum and a minimum gives two rows for each object, StepType "Max" then "Min"). <paramref name="load"/>
    /// gives a load case's results by its name (NumericResults.Load).
    /// </summary>
    /// <param name="steps">Gives the steps of a load case of several by its name, for the combinations that add two of them (<see cref="ByStep"/>); null when it has none here.</param>
    internal static NumericResults.Read Build(string call, string combo, IReadOnlyDictionary<string, Def> defs, Func<string, NumericResults.Read> load, Func<string, Steps?>? steps = null)
    {
        var shape = new Shape(call, load) { StepsOf = steps };
        shape.Nonlinear = NonlinearOf(defs);
        var part = Eval(combo, defs, shape, 1.0, []);
        return shape.Write(part, combo);
    }

    /// <summary>The load cases a combination is built from, those of the combinations in it too.</summary>
    internal static IReadOnlyCollection<string> Cases(string combo, IReadOnlyDictionary<string, Def> defs)
    {
        var cases = new HashSet<string>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        void Take(string name)
        {
            if (!defs.TryGetValue(name, out var d)) { cases.Add(name); return; }
            if (seen.Add(name)) foreach (var (part, _, _) in d.Parts) Take(part);
        }
        Take(combo);
        return cases;
    }

    /// <summary>A load case's steps for one call: how many, and the rows of one of them (0 for the first).</summary>
    internal sealed record Steps(int Count, Func<int, NumericResults.Read> At);

    /// <summary>The most rows of all steps together that are added up for one combination when it is shown; above it, it is left to the program's own.</summary>
    private const long MostStepRows = 20_000_000;

    /// <summary>
    /// A linear combination of two or more load cases of several steps, added up step by step. The rule is SAP2000 26.3's (our model RS17, 2027-01-01: nonlinear cases of
    /// 6, 3 and 9 steps, time histories of 8 and 12, combinations in combinations): the first step of each with the first of the others, and so on, as far as the longest
    /// goes; one that has ended adds nothing any more, a load case without steps is in all of them. Null when its steps are not here or it is not of that kind.
    /// </summary>
    private static Part? ByStep(string name, IReadOnlyDictionary<string, Def> defs, Shape shape)
    {
        if (shape.StepsOf is not { } stepsOf) return null;
        var cases = new Dictionary<string, double>(StringComparer.Ordinal);
        var rest = new List<(double Factor, Part Part)>();
        bool Take(string of, double factor, int deep)
        {
            if (deep > 20) return false;
            foreach (var (part, _, f) in defs[of].Parts)
            {
                if (defs.TryGetValue(part, out var inner) && inner.Type == "linear") { if (!Take(part, factor * f, deep + 1)) return false; continue; }
                var p = inner is null ? shape.Of(part) : Eval(part, defs, shape, 1, []);
                if (!p.Stepped) rest.Add((factor * f, p));
                else if (inner is null) cases[part] = cases.GetValueOrDefault(part) + factor * f;
                else return false; // an envelope of stepped cases beside another: how the program adds it has not been seen
            }
            return true;
        }
        if (defs[name].Type != "linear" || !Take(name, 1, 0)) return null;
        var all = new List<(double Factor, Steps Steps)>();
        foreach (var (c, f) in cases) { if (stepsOf(c) is not { Count: > 1 } s) return null; all.Add((f, s)); }
        if (all.Count == 0 || all.Sum(s => (long)s.Steps.Count) * shape.Rows > MostStepRows) return null;
        int rows = shape.Rows, fields = shape.Fields.Length;
        var o = new Part(fields) { Multi = true, Stepped = true };
        var here = new double[fields][];
        for (var f = 0; f < fields; f++) if (!shape.After.Contains(shape.Fields[f])) (o.Max[f], o.Min[f], here[f]) = (new double[rows], new double[rows], new double[rows]);
        for (var s = 0; s < all.Max(x => x.Steps.Count); s++)
        {
            foreach (var h in here) if (h is not null) Array.Clear(h);
            foreach (var (factor, steps) in all)
            {
                if (s >= steps.Count) continue;
                if (shape.Values(steps.At(s)) is not { } v) return null;
                Parallel.For(0, fields, f => { if (here[f] is { } sum && v[f] is { } its) for (var j = 0; j < rows; j++) sum[j] += factor * its[j]; });
            }
            var first = s == 0;
            Parallel.For(0, fields, f =>
            {
                if (here[f] is not { } sum) return;
                double[] max = o.Max[f]!, min = o.Min[f]!;
                for (var j = 0; j < rows; j++) { if (first || sum[j] > max[j]) max[j] = sum[j]; if (first || sum[j] < min[j]) min[j] = sum[j]; }
            });
        }
        foreach (var (factor, p) in rest)
            for (var f = 0; f < fields; f++)
                if (o.Max[f] is { } max && o.Min[f] is { } min && p.Max[f] is { } most && p.Min[f] is { } least)
                    for (var j = 0; j < rows; j++) { max[j] += Math.Max(factor * most[j], factor * least[j]); min[j] += Math.Min(factor * most[j], factor * least[j]); }
        return o;
    }

    /// <summary>The rows a combination is built on: the names and stations of a load case with one value a row.</summary>
    private sealed class Shape(string call, Func<string, NumericResults.Read> load)
    {
        private readonly Dictionary<string, NumericResults.Read> _cases = new(StringComparer.Ordinal);
        public List<(string Name, string[] Values)>? Texts;
        public List<(string Name, double[] Values)>? Stations;
        public string[] Fields = [];
        /// <summary>The fields that are not added up: they are worked out from the others at the end.</summary>
        public HashSet<string> After = [];
        public Dictionary<string, int> Row = new(StringComparer.Ordinal);
        public int Rows;
        /// <summary>The load cases that are nonlinear, as the combinations say (<see cref="Def.Nonlinear"/>).</summary>
        public IReadOnlySet<string> Nonlinear = NoCases;
        /// <summary>Columns of parts already added up, used again for the next: the large building's envelope has 5,273 parts within parts, each
        /// with columns of its own before (F133, 2027-01-02).</summary>
        public readonly Stack<double[]> Spare = new();
        /// <summary>A column of zeros.</summary>
        public double[] Column()
        {
            double[]? c;
            lock (Spare) if (!Spare.TryPop(out c)) return new double[Rows];
            Array.Clear(c);
            return c;
        }
        /// <summary>Gives a load case's steps, when they can be had here.</summary>
        public Func<string, Steps?>? StepsOf;

        /// <summary>One step's values on the combination's rows, by field; null when it has not got every row.</summary>
        public double[]?[]? Values(NumericResults.Read r)
        {
            var (tk, sk) = KeyFields(r);
            var to = Places(r, tk, sk);
            var seen = new bool[Rows];
            foreach (var j in to) if (j >= 0) seen[j] = true;
            if (Array.IndexOf(seen, false) >= 0) return null;
            var made = new double[]?[Fields.Length];
            for (var f = 0; f < made.Length; f++)
            {
                if (After.Contains(Fields[f]) || r.Numbers.FindIndex(n => n.Name == Fields[f]) is not (>= 0 and var at)) continue;
                double[] from = r.Numbers[at].Values, o = made[f] = new double[Rows];
                for (var i = 0; i < to.Length; i++) if (to[i] >= 0) o[to[i]] = from[i];
            }
            return made;
        }

        public NumericResults.Read Case(string name)
        {
            if (_cases.TryGetValue(name, out var r)) return r;
            try { r = load(name); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EndOfStreamException or KeyNotFoundException) { throw new NotBuilt($"the load case {name} was not read ({ex.Message})"); }
            _cases[name] = r;
            return r;
        }

        private static string Key(NumericResults.Read r, int i, List<int> texts, List<int> stations) =>
            string.Join("\u0001", texts.Select(k => r.Texts[k].Values[i])) + "\u0002" + string.Join("\u0001", stations.Select(k => r.Numbers[k].Values[i].ToString("R", CultureInfo.InvariantCulture)));

        private static (List<int> Texts, List<int> Stations) KeyFields(NumericResults.Read r) =>
            (r.Texts.Select((t, k) => (t.Name, k)).Where(x => x.Name is not ("LoadCase" or "StepType")).Select(x => x.k).ToList(),
             r.Numbers.Select((n, k) => (n.Name, k)).Where(x => x.Name is "ObjSta" or "ElmSta").Select(x => x.k).ToList());

        private (NumericResults.Read Read, List<int> Take, List<int> Texts, List<int> Stations) _first;
        private readonly List<(string[][] Texts, double[][] Stations, int[] To)> _places = [];

        /// <summary>
        /// The combination's row of each row of a load case, -1 for none. Load cases laid out alike (most are) share it: matching
        /// half a million shell rows by name takes longer than adding them up (Ahmed 2026-12-23).
        /// </summary>
        private int[] Places(NumericResults.Read r, List<int> texts, List<int> stations)
        {
            if (InOrder(r, texts, stations) is { } order) return order;
            var t = texts.Select(k => r.Texts[k].Values).ToArray();
            var s = stations.Select(k => r.Numbers[k].Values).ToArray();
            // A member can have two rows at one station (each side of a point load): the first goes with the first, and so on,
            // for the largest and the smallest apart.
            var st = stations.Count > 0 ? r.Texts.FindIndex(x => x.Name == "StepType") : -1;
            if (st >= 0) t = [.. t, r.Texts[st].Values];
            var nth = new Dictionary<string, int>(StringComparer.Ordinal);
            string Nth(string key, string step)
            {
                if (stations.Count == 0) return key;
                var n = nth[step + key] = nth.GetValueOrDefault(step + key) + 1;
                return n == 1 ? key : key + "\u0003" + n.ToString(CultureInfo.InvariantCulture);
            }
            static bool Same<T>(T[][] a, T[][] b) => a.Length == b.Length && a.Zip(b).All(p => ReferenceEquals(p.First, p.Second) || p.First.AsSpan().SequenceEqual(p.Second));
            foreach (var had in _places) if (had.To.Length == r.Rows && Same(had.Texts, t) && Same(had.Stations, s)) return had.To;
            if (Row.Count == 0) for (var j = 0; j < _first.Take.Count; j++) Row.TryAdd(Nth(Key(_first.Read, _first.Take[j], _first.Texts, _first.Stations), ""), j);
            nth.Clear();
            var to = new int[r.Rows];
            for (var i = 0; i < to.Length; i++) to[i] = Row.TryGetValue(Nth(Key(r, i, texts, stations), st < 0 ? "" : r.Texts[st].Values[i]), out var j) ? j : -1;
            _places.Add((t, s, to));
            return to;
        }

        private readonly List<(string[] Step, int[] To)> _orders = [];

        /// <summary>
        /// The places of a load case whose rows are the combination's in the same order, once, or once for the largest and once for
        /// the smallest (an envelope of a wind's directions); null when they are not. It is how the program and
        /// <see cref="SolvedResults"/> lay them out, and looking along them takes no time next to matching each row by its name.
        /// </summary>
        private int[]? InOrder(NumericResults.Read r, List<int> texts, List<int> stations)
        {
            if (Texts!.Count != texts.Count || Stations!.Count != stations.Count || Rows == 0) return null;
            var st = r.Texts.FindIndex(x => x.Name == "StepType");
            var step = st < 0 ? null : r.Texts[st].Values;
            int[]? to = null;
            foreach (var had in _orders) if (had.To.Length == r.Rows && (step is null || ReferenceEquals(step, had.Step) || step.AsSpan(0, r.Rows).SequenceEqual(had.Step.AsSpan(0, r.Rows)))) { to = had.To; break; }
            if (to is null)
            {
                to = new int[r.Rows];
                int max = 0, min = 0;
                for (var i = 0; i < to.Length; i++) to[i] = step is not null && step[i].Trim().Equals("Min", StringComparison.OrdinalIgnoreCase) ? min++ : max++;
                if (max != Rows || min != 0 && min != Rows) return null;
                _orders.Add((step ?? Enumerable.Repeat("", r.Rows).ToArray(), to));
            }
            for (var t = 0; t < texts.Count; t++) if (r.Texts[texts[t]].Name != Texts[t].Name) return null;
            for (var t = 0; t < stations.Count; t++) if (r.Numbers[stations[t]].Name != Stations[t].Name) return null;
            var same = 1;
            Each(to.Length, (a, b) =>
            {
                for (var t = 0; t < texts.Count; t++)
                {
                    string[] mine = r.Texts[texts[t]].Values, its = Texts[t].Values;
                    if (ReferenceEquals(mine, its) && r.Rows == Rows) continue;
                    for (var i = a; i < b; i++) if (!string.Equals(mine[i], its[to[i]], StringComparison.Ordinal)) { Volatile.Write(ref same, 0); return; }
                }
                for (var t = 0; t < stations.Count; t++)
                {
                    double[] mine = r.Numbers[stations[t]].Values, its = Stations[t].Values;
                    for (var i = a; i < b; i++) if (!mine[i].Equals(its[to[i]])) { Volatile.Write(ref same, 0); return; }
                }
            });
            return same == 1 ? to : null;
        }

        /// <summary>A load case's results on the combination's rows (the rows set by the first load case met).</summary>
        public Part Of(string name)
        {
            var r = Case(name);
            var st = r.Texts.FindIndex(t => t.Name == "StepType");
            var steps = st < 0 ? [] : r.Texts[st].Values.Select(Step).Where(v => v.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (steps.Any(s => !s.Equals("Max", StringComparison.OrdinalIgnoreCase) && !s.Equals("Min", StringComparison.OrdinalIgnoreCase)))
                throw new NotBuilt($"the load case {name} has {string.Join(", ", steps)} steps, which a combination of it is not built from");
            var (tk, sk) = KeyFields(r);
            var values = r.Numbers.Select((n, k) => (n.Name, k)).Where(x => !IsKeyNumber(x.Name)).ToList();
            if (Texts is null)
            {
                // The combination's rows: this case's, each object once (its maximum row when it has a maximum and a minimum).
                var take = Enumerable.Range(0, r.Rows).Where(i => st < 0 || !r.Texts[st].Values[i].Trim().Equals("Min", StringComparison.OrdinalIgnoreCase)).ToList();
                var whole = take.Count == r.Rows;
                Texts = tk.Select(k => (r.Texts[k].Name, whole && r.Texts[k].Values.Length == r.Rows ? r.Texts[k].Values : take.Select(i => r.Texts[k].Values[i]).ToArray())).ToList();
                Stations = sk.Select(k => (r.Numbers[k].Name, whole && r.Numbers[k].Values.Length == r.Rows ? r.Numbers[k].Values : take.Select(i => r.Numbers[k].Values[i]).ToArray())).ToList();
                Fields = values.Select(v => v.Name).ToArray();
                After = Principal.Fields(call, Fields);
                Rows = take.Count;
                _first = (r, take, tk, sk);
            }
            var to = Places(r, tk, sk);
            var part = new Part(Fields.Length) { Multi = steps.Count > 0 };
            var at = Fields.Select(f => After.Contains(f) ? -1 : values.FindIndex(v => v.Name == f)).ToArray();
            // one value a row, in the combination's own order: the load case's own columns
            var own = steps.Count == 0 && to.Length == Rows;
            for (var i = 0; own && i < to.Length; i++) own = to[i] == i;
            part.Shared = own;
            var isMin = new bool[r.Rows];
            var both = new bool[r.Rows];
            var seenMax = new bool[Rows];
            var seenMin = new bool[Rows];
            if (!own)
                for (var i = 0; i < r.Rows; i++)
                {
                    var step = st < 0 ? "" : Step(r.Texts[st].Values[i]);
                    isMin[i] = step.Equals("Min", StringComparison.OrdinalIgnoreCase);
                    both[i] = step.Length == 0;
                    if (to[i] is var j && j < 0) continue;
                    if (!isMin[i]) seenMax[j] = true;
                    if (isMin[i] || both[i]) seenMin[j] = true;
                }
            Parallel.For(0, Fields.Length, f =>
            {
                if (After.Contains(Fields[f])) return;
                if (own && at[f] >= 0 && r.Numbers[values[at[f]].k].Values is var column && column.Length == Rows) { part.Max[f] = part.Min[f] = column; return; }
                double[] max = part.Max[f] = Column(), min = part.Min[f] = steps.Count == 0 ? max : Column(); // one value a row: the largest and the smallest alike
                if (at[f] < 0) return;
                var v = r.Numbers[values[at[f]].k].Values;
                if (own) { Array.Copy(v, max, Rows); if (min != max) Array.Copy(v, min, Rows); return; }
                for (var i = 0; i < r.Rows; i++)
                {
                    var j = to[i];
                    if (j < 0) continue;
                    if (!isMin[i]) max[j] = v[i];
                    if (isMin[i] || both[i]) min[j] = v[i];
                }
                // A spectrum gives its maximum only: it is plus or minus that.
                for (var j = 0; j < Rows; j++) if (seenMax[j] && !seenMin[j]) min[j] = -max[j];
            });
            // one whose largest and smallest are the same everywhere kept one state, and is added as a linear one
            part.Stepped = steps.Count > 0 && (r.Nonlinear || Nonlinear.Contains(name)) && part.Max.Zip(part.Min).Any(p => p.First is not null && !p.First.AsSpan().SequenceEqual(p.Second));
            return part;
        }

        /// <summary>The combination's rows with its values (and the shell principal values worked out from them).</summary>
        public NumericResults.Read Write(Part p, string combo)
        {
            var rows = p.Multi ? Rows * 2 : Rows;
            var read = new NumericResults.Read { Rows = rows };
            T[] Of<T>(T[] values) => p.Multi ? Pick(values, rows, i => i / 2) : values;
            foreach (var (name, values) in Texts ?? []) read.Texts.Add((name, Of(values)));
            read.Texts.Add(("LoadCase", Enumerable.Repeat(combo, rows).ToArray()));
            read.Texts.Add(("StepType", Enumerable.Range(0, rows).Select(i => p.Multi ? i % 2 == 0 ? "Max" : "Min" : "").ToArray()));
            foreach (var (name, values) in Stations ?? []) read.Numbers.Add((name, Of(values)));
            for (var f = 0; f < Fields.Length; f++)
            {
                var o = new double[rows];
                if (p.Max[f] is { } max && p.Min[f] is { } min)
                    Each(rows, (a, b) => { if (!p.Multi) Array.Copy(max, a, o, a, b - a); else for (var i = a; i < b; i++) o[i] = i % 2 == 1 ? min[i / 2] : max[i / 2]; });
                read.Numbers.Add((Fields[f], o));
            }
            if (p.Multi) Principal.None(call, read); else Principal.Work(call, read);
            return read;
        }
    }

    private static Part Eval(string name, IReadOnlyDictionary<string, Def> defs, Shape shape, double scale, HashSet<string> inside)
    {
        if (!defs.TryGetValue(name, out var def)) return shape.Of(name);
        if (!inside.Add(name)) throw new NotBuilt($"the combination {name} holds itself");
        if (def.Parts.Count == 0) throw new NotBuilt($"the combination {name} has no load case");
        if (!def.ByStep) return OneByOne(def, defs, shape, scale, inside);
        var parts = def.Parts.Select(p => (p.Factor, Part: p.IsCombo || defs.ContainsKey(p.Name) ? Eval(p.Name, defs, shape, 1.0, inside) : shape.Of(p.Name))).ToList();
        inside.Remove(name);
        var rows = shape.Rows;
        var fields = shape.Fields.Length;
        // Two nonlinear cases are added step by step: the largest of the sums at the steps, not the sum of each one's largest (SAP2000 26.3: 1.2 NS1 + 0.5 NP + EX of RS14,
        // stresses, strains and joint forces, 2027-01-01). Their largest and smallest alone do not give that, so the program's own rows are taken, which the run reads beside the load cases' (Whole).
        if (def.ByStep && parts.Count(p => p.Part.Stepped) > 1)
        {
            Part own;
            try { own = shape.Of(name); }
            catch (NotBuilt) { own = ByStep(name, defs, shape) ?? throw new NotBuilt($"the program adds the nonlinear load cases of {name} step by step, and its own values are not in these results"); }
            own.Stepped = true;
            for (var f = 0; scale != 1 && f < fields; f++) if (own.Max[f] is { } most && own.Min[f] is { } least) (own.Max[f], own.Min[f]) = ([.. most.Select(v => scale * v)], [.. least.Select(v => scale * v)]);
            return own;
        }
        var o = new Part(fields) { Multi = def.Type != "linear" || parts.Any(p => p.Part.Multi), Stepped = parts.Any(p => p.Part.Stepped) };
        for (var f = 0; f < fields; f++)
        {
            if (shape.After.Contains(shape.Fields[f])) continue;
            var of = parts.Select(p => (p.Factor, Max: p.Part.Max[f]!, Min: p.Part.Min[f]!)).ToArray();
            double[] outMax = new double[rows], outMin = o.Multi ? new double[rows] : outMax;
            (o.Max[f], o.Min[f]) = (outMax, outMin);
            Each(rows, (from, till) => {
            for (var j = from; j < till; j++)
            {
                double max = 0, min = 0;
                var first = true;
                foreach (var (factor, most, least) in of)
                {
                    var a = factor * most[j];
                    var b = factor * least[j];
                    var hi = Math.Max(a, b);
                    var lo = Math.Min(a, b);
                    switch (def.Type)
                    {
                        case "envelope":
                            if (first) { max = hi; min = lo; } else { max = Math.Max(max, hi); min = Math.Min(min, lo); }
                            break;
                        case "absolute":
                            max += Math.Max(Math.Abs(hi), Math.Abs(lo));
                            break;
                        case "srss":
                            var m = Math.Max(Math.Abs(hi), Math.Abs(lo));
                            max += m * m;
                            break;
                        case "range":
                            max += Math.Max(0, hi);
                            min += Math.Min(0, lo);
                            break;
                        default:
                            max += hi;
                            min += lo;
                            break;
                    }
                    first = false;
                }
                if (def.Type == "srss") max = Math.Sqrt(max);
                if (def.Type is "absolute" or "srss") min = -max;
                outMax[j] = scale * max;
                if (o.Multi) outMin[j] = scale * min;
            }
            });
        }
        return o;
    }

    /// <summary>
    /// The same, a part at a time: each is added and let go before the next is made. The large building's envelope of 400 combinations held them all at once, 5 GB
    /// (F133, 2027-01-02). In the same order, so to the same last digit.
    /// </summary>
    private static Part OneByOne(Def def, IReadOnlyDictionary<string, Def> defs, Shape shape, double scale, HashSet<string> inside)
    {
        Part? o = null;
        bool several = def.Type != "linear", stepped = false, first = true;
        foreach (var p in def.Parts)
        {
            var part = p.IsCombo || defs.ContainsKey(p.Name) ? Eval(p.Name, defs, shape, 1.0, inside) : shape.Of(p.Name);
            (several, stepped) = (several || part.Multi, stepped || part.Stepped);
            o ??= new Part(shape.Fields.Length);
            for (var f = 0; f < shape.Fields.Length; f++)
            {
                if (shape.After.Contains(shape.Fields[f])) continue;
                double[] max = o.Max[f] ??= shape.Column(), min = o.Min[f] ??= shape.Column(), most = part.Max[f]!, least = part.Min[f]!;
                var (factor, start) = (p.Factor, first);
                Each(shape.Rows, (from, till) =>
                {
                    for (var j = from; j < till; j++)
                    {
                        double a = factor * most[j], b = factor * least[j], hi = Math.Max(a, b), lo = Math.Min(a, b);
                        switch (def.Type)
                        {
                            case "envelope": if (start) { max[j] = hi; min[j] = lo; } else { max[j] = Math.Max(max[j], hi); min[j] = Math.Min(min[j], lo); } break;
                            case "absolute": max[j] += Math.Max(Math.Abs(hi), Math.Abs(lo)); break;
                            case "srss": var m = Math.Max(Math.Abs(hi), Math.Abs(lo)); max[j] += m * m; break;
                            case "range": max[j] += Math.Max(0, hi); min[j] += Math.Min(0, lo); break;
                            default: max[j] += hi; min[j] += lo; break;
                        }
                    }
                });
            }
            first = false;
            if (!part.Shared)
                for (var f = 0; f < shape.Fields.Length; f++)
                {
                    if (part.Max[f] is { } max) shape.Spare.Push(max);
                    if (part.Min[f] is { } min && min != part.Max[f]) shape.Spare.Push(min);
                }
        }
        inside.Remove(def.Name);
        (o!.Multi, o.Stepped) = (several, stepped);
        for (var f = 0; f < shape.Fields.Length; f++)
        {
            if (o.Max[f] is not { } max || o.Min[f] is not { } min) continue;
            Each(shape.Rows, (from, till) =>
            {
                for (var j = from; j < till; j++)
                {
                    if (def.Type == "srss") max[j] = Math.Sqrt(max[j]);
                    if (def.Type is "absolute" or "srss") min[j] = -max[j];
                    max[j] = scale * max[j];
                    min[j] = scale * min[j];
                }
            });
            if (!several) { o.Min[f] = max; shape.Spare.Push(min); }
        }
        return o;
    }

    /// <summary>
    /// A row's step, empty for a load case or combination with none: ETABS 23.2's results calls name it "Single Value"
    /// (every capture and Ahmed's run copy, 2026-12-23), which was taken for a step, so no combination of theirs was built.
    /// </summary>
    private static string Step(string s) => s.Trim() is var t && t.Equals("Single Value", StringComparison.OrdinalIgnoreCase) ? "" : t;

    /// <summary>
    /// The largest difference of a combination as the Engine built it against the program's own, field by field over
    /// the rows both have (matched by their names, stations and step type): the field, the difference and the largest
    /// value of that field, so the difference is read against the size of the results.
    /// </summary>
    internal static List<(string Field, double Diff, double Scale, int Rows)> Compare(NumericResults.Read built, NumericResults.Read program)
    {
        static Dictionary<string, int> Index(NumericResults.Read r)
        {
            var keys = r.Texts.Select((t, k) => (t.Name, k)).Where(x => x.Name != "LoadCase").Select(x => x.k).ToList();
            var st = r.Numbers.Select((n, k) => (n.Name, k)).Where(x => x.Name is "ObjSta" or "ElmSta").Select(x => x.k).ToList();
            var d = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var i = 0; i < r.Rows; i++)
                d.TryAdd(string.Join("\u0001", keys.Select(k => r.Texts[k].Name == "StepType" ? Step(r.Texts[k].Values[i]) : r.Texts[k].Values[i].Trim())) + "\u0002" + string.Join("\u0001", st.Select(k => r.Numbers[k].Values[i].ToString("R", CultureInfo.InvariantCulture))), i);
            return d;
        }
        var a = Index(built);
        var b = Index(program);
        var common = a.Keys.Where(b.ContainsKey).ToList();
        var result = new List<(string, double, double, int)>();
        foreach (var (name, values) in built.Numbers)
        {
            if (IsKeyNumber(name)) continue;
            var other = program.Numbers.FirstOrDefault(n => n.Name == name).Values;
            if (other is null) continue;
            double diff = 0, scale = 0;
            // The direction of the largest value says nothing where the largest and smallest are the same but for rounding (a
            // composite wall's slab, 2026-12-30: 88.8 degrees apart, every force the same): there it is not held against the Engine. Nor
            // where these forces are nothing but rounding beside the rest (a slab's in its own plane, 1E-12 kN/m, 2026-12-31).
            double[]? ends = null, others = null;
            var least = 0.0;
            if (name.Contains("Angle", StringComparison.Ordinal))
            {
                ends = program.Numbers.FirstOrDefault(n => n.Name == name.Replace("Angle", "Max", StringComparison.Ordinal)).Values;
                others = program.Numbers.FirstOrDefault(n => n.Name == name.Replace("Angle", "Min", StringComparison.Ordinal)).Values;
                if (ends is not null) least = 1e-6 * common.Select(k => Math.Max(Math.Abs(ends[b[k]]), others is null ? 0 : Math.Abs(others[b[k]]))).DefaultIfEmpty(0).Max();
                least = Math.Max(least, 1e-9 * program.Numbers.Where(n => !IsKeyNumber(n.Name) && !n.Name.Contains("Angle", StringComparison.Ordinal)).SelectMany(n => n.Values).Select(Math.Abs).DefaultIfEmpty(0).Max());
            }
            foreach (var k in common)
            {
                var x = values[a[k]];
                var y = other[b[k]];
                // An angle of a principal direction is the same direction 180 degrees on.
                var d = name.Contains("Angle", StringComparison.Ordinal) ? Math.Min(Math.Abs(x - y), Math.Abs(Math.Abs(x - y) - 180)) : Math.Abs(x - y);
                if (ends is not null && Math.Abs(ends[b[k]] - (others?[b[k]] ?? 0)) * Math.Sin(Math.Min(d, 90) * Math.PI / 180) <= least) d = 0;
                diff = Math.Max(diff, d);
                scale = Math.Max(scale, Math.Abs(y));
            }
            // A force that is only the rounding of the others of its kind: a twist of 0.0004 N-mm beside bending of 3E8, in beams that
            // are not twisted, was said to differ by 2E-08 (an ETABS 21.2 example, 2026-12-31).
            if (!name.Contains("Angle", StringComparison.Ordinal) && diff > 0 && diff <= 1e-11 * program.Numbers.Where(n => !IsKeyNumber(n.Name) && KindOf(n.Name) == KindOf(name)).SelectMany(n => n.Values).Select(Math.Abs).DefaultIfEmpty(0).Max()) diff = 0;
            result.Add((name, diff, scale, common.Count));
        }
        return result;
    }

    /// <summary>What kind of result a field is, so that it is held only against others in the same unit: the axial force is a force as the shears are, the twist a moment.</summary>
    private static char KindOf(string field) => field switch { "P" => 'V', "T" => 'M', _ => field.Length == 0 ? ' ' : field[0] };

    /// <summary>
    /// The run's check of the built combinations against the program, while it is still open: for each kind of
    /// combination the model has, one combination is built from the load cases in the results folder and read from the
    /// program (joints and frames for every object, shells for one shell object, which the program gives fast), and
    /// compared value by value. Written to the folder (NumericResults.ComboCheckFile), so the Engine says so beside a
    /// combination of a kind that differed; the lines for the results check.
    /// </summary>
    internal static List<string> Check(ICsiLink link, string folder, IReadOnlyDictionary<string, Def> defs, IReadOnlySet<string> calls, string? shellObject)
    {
        var lines = new List<string>();
        if (defs.Count == 0 || NumericResults.Index(folder) is not { } index) return lines;
        NumericResults.Read Loader(string call, string lc)
        {
            if (index.Cases.IndexOf(lc) is not (var i and >= 0) || !NumericResults.Have(folder, call, i)) throw new KeyNotFoundException("not read in the run");
            var all = NumericResults.Load(folder, call, i);
            // One shell object is asked of the program, so the others are not added up either: the 481,000 rows of the large building took
            // 2 GB for this check, the most the Engine held in its whole run (2027-01-02).
            if (call != "AreaForceShell" || all.Texts.FirstOrDefault(t => t.Name == "Obj").Values is not { } of) return all;
            var rows = Enumerable.Range(0, all.Rows).Where(r => of[r] == shellObject).ToList();
            return rows.Count > 0 ? NumericResults.Pick(all, rows) : all;
        }
        var file = new System.Text.Json.Nodes.JsonObject();
        var whole = Whole(defs); // the program's own already
        foreach (var kind in new[] { "linear", "envelope", "absolute", "srss", "range" })
        {
            var (tried, compared) = (0, false);
            foreach (var def in defs.Values.Where(d => d.Type == kind && !whole.Contains(d.Name)))
            {
                if (++tried > 3) break;
                var parts = new List<string>();
                var worst = "";
                double worstRatio = -1;
                var built = 0;
                foreach (var call in new[] { "JointDispl", "FrameForce", "AreaForceShell" }.Where(calls.Contains))
                {
                    if (call == "AreaForceShell" && shellObject is null) continue;
                    NumericResults.Read mine, theirs;
                    try { mine = Build(call, def.Name, defs, lc => Loader(call, lc)); }
                    catch (NotBuilt ex) { parts.Add($"{call} not built: {ex.Message}"); continue; }
                    try { theirs = call == "AreaForceShell" ? NumericResults.Call(link, call, [], [def.Name], shellObject!, 0) : NumericResults.Call(link, call, [], [def.Name], "All", 2); }
                    catch (Exception ex) when (ex is EtabsException or InvalidOperationException or System.Reflection.TargetInvocationException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
                    { parts.Add($"{call}: {link.Program.Name} did not give it ({(ex as System.Reflection.TargetInvocationException)?.InnerException?.Message ?? ex.Message})"); continue; }
                    var cmp = Compare(mine, theirs);
                    if (cmp.Count == 0 || cmp[0].Rows == 0) { parts.Add($"{call}: no rows in common ({mine.Rows} built, {theirs.Rows} from {link.Program.Name})"); worstRatio = double.MaxValue; worst = $"{call} had no rows in common"; continue; }
                    built++;
                    foreach (var (field, diff, scale, _) in cmp)
                    {
                        var ratio = scale > 0 ? diff / scale : diff;
                        if (!Same(diff, scale) && ratio > worstRatio) { worstRatio = ratio; worst = $"{call} {field} by {diff.ToString("G4", CultureInfo.InvariantCulture)} of {scale.ToString("G4", CultureInfo.InvariantCulture)}"; }
                    }
                    parts.Add($"{call} {cmp[0].Rows:N0} rows");
                }
                if (built == 0 && worstRatio < 0) continue; // nothing could be compared: the next combination of this kind
                compared = true;
                var same = worstRatio < 0;
                var said = same ? "" : $"differed from {link.Program.Name}'s own in the run's check ({def.Name}: {worst})";
                file[kind] = new System.Text.Json.Nodes.JsonObject { ["combination"] = def.Name, ["same"] = same, ["said"] = said, ["compared"] = string.Join("; ", parts) };
                lines.Add(same ? $"Combinations ({kind}): {def.Name} built in the Engine is the same as {link.Program.Name}'s ({string.Join("; ", parts)})."
                               : $"Combinations ({kind}): {def.Name} built in the Engine differs from {link.Program.Name}'s: {worst} ({string.Join("; ", parts)}).");
                break;
            }
            // said, not passed over: the Engine then says "not proven" beside each combination of the kind (2026-12-24)
            if (tried > 0 && !compared) lines.Add($"Combinations ({kind}): not proven, none could be set against {link.Program.Name}'s own.");
        }
        try { File.WriteAllText(Path.Combine(folder, NumericResults.ComboCheckFile), file.ToJsonString()); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { lines.Add("The combinations check could not be written: " + ex.Message); }
        return lines;
    }

    // ---- Tables of sums of the load cases (story, base, diaphragm, pier and spandrel forces): read for the load cases,
    // their combinations built here. Ahmed's model, 2026-11-29: "Diaphragm Forces" with its 497 combinations ran 2 h 27 min
    // and failed, "Story Forces" took 111 s and "Base Reactions" 54 s; the program's time goes into the combinations. ----

    // SAFE's and the slab tables (strip forces, soil pressures) and section cuts are sums too, and are read the same way in
    // ETABS, SAP2000 and SAFE (gap list 2026-12-02: SAFE's strip and slab forces were still read with the program working
    // out every combination, which stalls as Diaphragm Forces did).
    private static readonly HashSet<string> SumTables = new(StringComparer.Ordinal)
    {
        "storyforces", "basereactions", "diaphragmforces", "pierforces", "spandrelforces",
        "stripforces", "soilpressures", "sectioncutforcesanalysis", "sectioncutforcesdesign",
        // A wall bay's reactions at its own point: 1.2 DL + 1.6 LL of the two is ETABS's combination (model CW2). 608 cases and
        // combinations were asked for one by one on the large model, and 31 read in the time there was (2026-12-31).
        "integratedwallreactions",
        // SAP2000's solids, each value a sum of its own; the principal ones are worked out from those (EarlySolids).
        "elementstressessolids", "elementstrainssolids", "elementjointforcessolids", "elementstressesareaplanes",
    };

    /// <summary>
    /// Whether a combination only adds, and so do those in it. The forces of a design strip in any other kind are not made from the strip's own in the
    /// load cases: ETABS 23.2 takes the envelope of the floor's forces at each corner and adds those up along the strip's line (RS3, 2027-01-01).
    /// </summary>
    internal static bool Linear(string combo, IReadOnlyDictionary<string, Def> defs, int deep = 0) =>
        !defs.TryGetValue(combo, out var d) || deep < 20 && d.Type == "linear" && d.Parts.All(p => Linear(p.Name, defs, deep + 1));

    /// <summary>A results table whose values are sums over the load cases' results, so its combinations add up as the joints' do.</summary>
    internal static bool IsSumTable(string name) => SumTables.Contains(ResultTools.Norm(name));

    /// <summary>The fields that name a row of such a table, or say where it is (the same in every load case).</summary>
    private static readonly HashSet<string> KeyFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "Story", "Pier", "Spandrel", "Diaphragm", "Location", "Label", "Name", "X", "Y", "Z", "GlobalX", "GlobalY", "GlobalZ",
        // Strip forces: the strip, the station along it and the width of its cut; soil pressures: the shell joint it is at;
        // section cuts: the cut and its axes (SAP2000's DirCos fields, the same in every load case).
        "StripObject", "Strip", "Station", "CutWidth", "SpanID", "SectionCut", "AreaObject", "UniqueName", "ShellElm", "Joint", "Point",
        // Diaphragm forces: where the joint is (added up as forces until the timed run of 2026-12-23 told them apart).
        "X-Coor", "Y-Coor", "Z-Coor", "Unique Name",
        // Integrated wall reactions: a wall bay may be named by a number.
        "WallBay", "Wall Bay",
        // A solid and its element, named by a number as a rule.
        "Solid", "SolidElem",
    };

    /// <summary>A field the same in every load case, named by its start (SAP2000's section cut axes "DirCos1X" ...).</summary>
    private static bool IsKeyField(string f) => KeyFields.Contains(f) || f.StartsWith("DirCos", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A field that is not a sum of the load cases' values: where a resultant acts (SAP2000's Base Reactions
    /// "XCentroidFX" ...). A combination built here leaves it blank, said in the notes, and the check does not compare it.
    /// </summary>
    internal static bool NotASum(string f) => f.Contains("Centroid", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// ETABS 23.2's Diaphragm Forces give a combination's maximum row the smallest value and its minimum row the largest, in
    /// every column (the m5 capture of 2026-12-04 and the timed run of 2026-12-23): the forces are what the columns give, turned
    /// round after the envelope. The rows built here are ETABS's.
    /// </summary>
    private static bool TurnedRound(string table) => ResultTools.Norm(table) == "diaphragmforces";

    /// <summary>The most rows of combinations built into one table of the results.</summary>
    internal static int MostBuilt { get; set; } = 500_000;
    /// <summary>The most rows of combinations of a table of sums that are added up at once, for the memory they take meanwhile; one with more is added up by itself.</summary>
    private const int AtOnce = 250_000;

    private static readonly HashSet<string> CaseFields = new(StringComparer.OrdinalIgnoreCase) { "OutputCase", "Output Case", "CaseType", "Case Type", "StepType", "Step Type", "StepNum", "Step Num", "StepNumber", "StepLabel", "Step Label" };

    /// <summary>
    /// A sum table read for the load cases, with the combinations asked built from them and added as the program would
    /// give them (OutputCase the combination, CaseType "Combination", StepType Max and Min where it has both). A
    /// combination that cannot be built is said in the notes.
    /// </summary>
    /// <param name="none">The load cases that ran and that the program lists no row for: ETABS leaves those without a load out of "Diaphragm Forces" (77 of the large model's 109 have rows). They add nothing.</param>
    /// <remarks>
    /// At most <see cref="MostBuilt"/> rows are built: two notional load cases of the large model have 214,164 rows each in "Diaphragm Forces" (2026-12-31).
    /// A combination has the rows of all its load cases, not of its first one only: the same table lists 1,440 joints for one load case and 1,451 for another.
    /// </remarks>
    internal static TableData WithCombos(TableData cases, IReadOnlyDictionary<string, Def> defs, IReadOnlyList<string> combos, List<string> notes, string table, IReadOnlyCollection<string>? none = null)
    {
        var f = cases.Fields;
        int Col(params string[] names) => names.Select(n => f.ToList().FindIndex(x => string.Equals(x, n, StringComparison.OrdinalIgnoreCase))).FirstOrDefault(i => i >= 0, -1);
        var oc = Col("OutputCase", "Output Case");
        var ct = Col("CaseType", "Case Type");
        var st = Col("StepType", "Step Type");
        if (oc < 0 || combos.Count == 0) return cases;
        static bool Num(string v) => v.Length == 0 || double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out _);
        var values = Enumerable.Range(0, f.Count).Where(i => !CaseFields.Contains(f[i]) && !IsKeyField(f[i]) && !NotASum(f[i]) && cases.Rows.All(r => i >= r.Length || Num(r[i]))).ToList();
        var keys = Enumerable.Range(0, f.Count).Where(i => !CaseFields.Contains(f[i]) && !NotASum(f[i]) && !values.Contains(i)).ToList();
        var byCase = cases.Rows.GroupBy(r => r[oc]).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        // The rows each load case has, by their names; load cases with the same ones share one set.
        string NameOf(string[] x) => string.Join("\u0001", keys.Select(k => k < x.Length ? x[k] : ""));
        var sets = new List<Dictionary<string, string[]>>();
        var setOf = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (c, rows) in byCase)
        {
            var own = new Dictionary<string, string[]>(StringComparer.Ordinal);
            foreach (var x in rows) own.TryAdd(NameOf(x), x);
            var at = sets.FindIndex(s => s.Count == own.Count && own.Keys.All(s.ContainsKey));
            if (at < 0) { at = sets.Count; sets.Add(own); }
            setOf[c] = at;
        }
        var together = new Dictionary<string, Dictionary<string, string[]>>(StringComparer.Ordinal);
        // the rows of the combination being built, when its load cases do not all have the same
        (string Id, Dictionary<string, string[]>? Rows) Ready(string combo)
        {
            var parts = new HashSet<string>(StringComparer.Ordinal);
            void Add(string c, int deep) { if (deep < 20 && defs.TryGetValue(c, out var d)) foreach (var p in d.Parts) Add(p.Name, deep + 1); else parts.Add(c); }
            Add(combo, 0);
            var which = parts.Where(setOf.ContainsKey).Select(c => setOf[c]).Distinct().Order().ToList();
            if (which.Count == 0 || which.Count == 1 && parts.All(setOf.ContainsKey)) return ("", null);
            var id = string.Join(",", which);
            if (together.TryGetValue(id, out var union)) return (id, union);
            union = new Dictionary<string, string[]>(StringComparer.Ordinal);
            foreach (var w in which) foreach (var (k, x) in sets[w]) union.TryAdd(k, x);
            together[id] = union;
            return (id, union);
        }
        var turned = TurnedRound(table);
        // A load case is in most combinations of a building (109 load cases, 497 combinations): its rows are made into numbers once.
        var loaded = new System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<NumericResults.Read>>(StringComparer.Ordinal);
        // The first load case of a combination gives it its rows, so it is made with those of all of them; the others have only their own, and nothing in the rest.
        // Each of them had all before: some 30 load cases of 1,451 rows made 214,164 each for one combination (F133, 2027-01-02).
        Func<string, NumericResults.Read> Load(Dictionary<string, string[]>? union)
        {
            var first = true;
            return c =>
            {
                if (first && union is not null) { first = false; return Loaded(c, union, whole: true); }
                first = false;
                return !byCase.ContainsKey(c) ? Loaded(c, union, whole: false) : loaded.GetOrAdd(c, _ => new(() => Loaded(c, null, whole: false))).Value;
            };
        }
        NumericResults.Read Loaded(string c, Dictionary<string, string[]>? union, bool whole)
        {
            if (!byCase.TryGetValue(c, out var rows))
            {
                if (union is null || none?.Contains(c) != true) throw new KeyNotFoundException($"{table} has no rows for it");
                rows = [];
            }
            if (whole && union is not null && (rows.Count == 0 || sets[setOf[c]].Count < union.Count))
            {
                var own = rows.Count == 0 ? null : sets[setOf[c]];
                // No value and no step: nothing to the largest and nothing to the smallest.
                rows = [.. rows, .. union.Where(w => own?.ContainsKey(w.Key) != true).Select(w => { var x = new string[f.Count]; Array.Fill(x, ""); foreach (var k in keys) x[k] = k < w.Value.Length ? w.Value[k] : ""; return x; })];
            }
            var r = new NumericResults.Read { Rows = rows.Count, Nonlinear = ct >= 0 && rows.Exists(x => ct < x.Length && x[ct] is "NonStatic" or "Nonlinear Static") };
            // ETABS's own rows of a combination read whole, which has its largest and smallest the other way round here
            var round = turned && defs.ContainsKey(c);
            foreach (var k in keys) r.Texts.Add((f[k], rows.Select(x => k < x.Length ? x[k] : "").ToArray()));
            r.Texts.Add(("LoadCase", rows.Select(_ => c).ToArray()));
            r.Texts.Add(("StepType", rows.Select(x => st >= 0 && st < x.Length ? round ? x[st] switch { "Max" => "Min", "Min" => "Max", var step => step } : x[st] : "").ToArray()));
            foreach (var v in values) r.Numbers.Add((f[v], rows.Select(x => v < x.Length && double.TryParse(x[v], NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0).ToArray()));
            return r;
        }
        var all = cases.Rows.ToList();
        var read = Whole(defs);
        var strips = ResultTools.Norm(table) == "stripforces";
        var notBuilt = new List<string>();
        var noRoom = new List<string>();
        // Several combinations at once, a few at a time so the memory holds them, and put in their own order (Ahmed 2027-01-01:
        // what comes after the program's analysis must not be felt; the piers' 294,002 rows of the large building took most of 10 s).
        var most = Math.Max(4, 2 * Environment.ProcessorCount);
        var toBuild = combos.Where(c => !(byCase.ContainsKey(c) && read.Contains(c))).ToList(); // of the others the program's own rows are in the table
        // An envelope of 400 combinations held them all to be left out at the end: whatever isn't added up alone, or holds such a one, has a largest and a smallest row.
        bool Two(string combo, int deep = 0) => deep < 20 && defs.TryGetValue(combo, out var d) && (d.Type != "linear" || d.Parts.Any(p => Two(p.Name, deep + 1)));
        // The rows a combination has at the least: those of its largest load case, twice for a largest and a smallest. Null when one of its load cases has none to add, which is for the building to say.
        int? Least(string combo)
        {
            var parts = Cases(combo, defs);
            return parts.Count == 0 || strips && !Linear(combo, defs) || !parts.Any(setOf.ContainsKey) || parts.Any(c => !setOf.ContainsKey(c) && none?.Contains(c) != true) ? null : parts.Where(setOf.ContainsKey).Max(c => sets[setOf[c]].Count) * (Two(combo) ? 2 : 1);
        }
        for (var from = 0; from < toBuild.Count;)
        {
            // The large building's combinations with a notional load case have over 214,164 rows each, and 64 of them at once held 17.6 GB, nearly all to be left out at the
            // end for their size (F133, Ahmed 2027-01-02). What has no room is not built, and no more at once than have AtOnce rows together.
            var few = new List<(string Name, (string Id, Dictionary<string, string[]>? Rows) Whole)>();
            var (held, room) = (0L, MostBuilt - (all.Count - cases.Rows.Count));
            for (; from < toBuild.Count && few.Count < most; from++)
            {
                var c = toBuild[from];
                if (Least(c) is { } least)
                {
                    if (least > room) { noRoom.Add(c); continue; }
                    if (few.Count > 0 && held + least > AtOnce) break;
                    held += least;
                }
                few.Add((c, strips && !Linear(c, defs) ? default : Ready(c)));
            }
            var some = few.ToArray();
            SpareMemory.Between();
            var built = new NumericResults.Read?[some.Length];
            var why = new string?[some.Length];
            Parallel.For(0, some.Length, c =>
            {
                try
                {
                    if (strips && !Linear(some[c].Name, defs)) throw new NotBuilt("the program makes a strip's envelope from the floor's own, not from the strip's forces");
                    built[c] = Build(table, some[c].Name, defs, Load(some[c].Whole.Rows));
                }
                catch (NotBuilt ex) { why[c] = ex.Message; }
            });
            var made = new string[some.Length][][];
            var count = all.Count - cases.Rows.Count;
            for (var c = 0; c < some.Length; c++)
            {
                if (built[c] is not { } b) { notBuilt.Add($"{some[c].Name} ({why[c]})"); continue; }
                if (count + b.Rows > MostBuilt) { noRoom.Add(some[c].Name); built[c] = null; continue; } // a smaller one after it may still go in
                count += b.Rows;
            }
            Parallel.For(0, some.Length, c =>
            {
                if (built[c] is not { } b) return;
                var steps = b.Texts.First(t => t.Name == "StepType").Values;
                var names = keys.Select(k => (k, b.Texts.First(t => t.Name == f[k]).Values)).ToArray();
                var numbers = values.Select(v => (v, b.Numbers.First(n => n.Name == f[v]).Values)).ToArray();
                var rows = new string[b.Rows][];
                for (var i = 0; i < rows.Length; i++)
                {
                    var row = rows[i] = new string[f.Count];
                    Array.Fill(row, "");
                    row[oc] = some[c].Name;
                    if (ct >= 0) row[ct] = "Combination";
                    if (st >= 0) row[st] = !turned ? steps[i] : steps[i] switch { "Max" => "Min", "Min" => "Max", var step => step };
                    foreach (var (k, of) in names) row[k] = of[i];
                    foreach (var (v, of) in numbers) row[v] = of[i].ToString("G10", CultureInfo.InvariantCulture);
                }
                made[c] = rows;
            });
            foreach (var rows in made) if (rows is not null) all.AddRange(rows);
            // The rows made into numbers are kept for the combinations after, a large load case's only for these.
            foreach (var k in loaded.Keys.Where(k => sets[setOf[k]].Count > AtOnce / 10)) loaded.TryRemove(k, out _);
        }
        if (noRoom.Count > 0) notes.Add($"'{table}': {noRoom.Count} combinations left out, for the results to stay small enough to open: {string.Join(", ", noRoom.Take(4))}{(noRoom.Count > 4 ? ", ..." : "")}. Their load cases are there.");
        if (notBuilt.Count > 0) notes.Add($"'{table}': {notBuilt.Count} combinations not built from the load cases: {string.Join("; ", notBuilt.Take(4))}{(notBuilt.Count > 4 ? "; ..." : "")}.");
        if (f.Where(NotASum).ToList() is { Count: > 0 } blank && combos.Count > notBuilt.Count)
            notes.Add($"'{table}': {string.Join(", ", blank)} are where a resultant acts, not sums of the load cases, so they are left blank in the combinations built here; the load cases have them as the program gives them.");
        return new TableData(f, all);
    }

    /// <summary>
    /// The run's check of the sum tables' built combinations: one combination of each kind read from the program for
    /// each such table in the pack (one combination is fast; all 497 of Ahmed's model were not), compared value by value.
    /// </summary>
    internal static List<string> CheckTables(ICsiLink link, System.Text.Json.Nodes.JsonObject content, IReadOnlyDictionary<string, Def> defs, IReadOnlyList<TableName>? known = null)
    {
        var lines = new List<string>();
        var tables = content["tables"] as System.Text.Json.Nodes.JsonObject ?? [];
        known ??= link.Tables();
        var whole = Whole(defs);
        foreach (var t in known.Where(t => !t.Empty && IsSumTable(t.Name) && tables.ContainsKey(t.Name)).DistinctBy(t => t.Key))
            foreach (var kind in new[] { "linear", "envelope", "absolute", "srss", "range" })
            {
                if (defs.Values.FirstOrDefault(d => d.Type == kind && !Has(d.Name, defs, whole)) is not { } def) continue;
                var held = tables[t.Name]!;
                var fields = (held["fields"] as System.Text.Json.Nodes.JsonArray ?? []).Select(x => x?.ToString() ?? "").ToList();
                var mine = PackRows.Texts(held["rows"] as System.Text.Json.Nodes.JsonArray);
                TableData theirs;
                try { theirs = Pack.ReadTableFor(link, t, [], [def.Name]); }
                catch (EtabsException ex) { lines.Add($"Combinations in '{t.Name}' ({kind}): {link.Program.Name} did not give {def.Name} ({ex.Message})."); continue; }
                List<string[]> Of(IEnumerable<string[]> all) => all.Where(r => fields.IndexOf("OutputCase") is var oc && oc >= 0 && r[oc] == def.Name).ToList();
                var built = Of(mine);
                // Left out of the table for its size: built for this check, from the same load cases.
                if (built.Count == 0 && fields.IndexOf("CaseType") is var type && type >= 0)
                    built = Of(WithCombos(new TableData(fields, mine.Where(r => r[type] != "Combination").ToList()), defs, [def.Name], [], t.Name, (held["no_rows"] as System.Text.Json.Nodes.JsonArray ?? []).Select(x => x?.ToString() ?? "").ToHashSet(StringComparer.Ordinal)).Rows);
                var (diff, scale, field, rows, only) = CompareRows(fields, built, theirs, Weight(def.Name, defs));
                // Not among those built (its load cases were not all read, or there was no room for it): that is said by its table's own note.
                if (built.Count == 0)
                {
                    lines.Add($"Combinations in '{t.Name}' ({kind}): not proven, {def.Name} is not among those built.");
                    continue;
                }
                lines.Add(rows == 0 ? $"Combinations in '{t.Name}' ({kind}): {def.Name} had no rows in common with {link.Program.Name}'s."
                    : only > 0 ? $"Combinations in '{t.Name}' ({kind}): {def.Name} built in the Engine differs from {link.Program.Name}'s: {only} of its {rows + only} rows are not in ours."
                    : Same(diff, scale) ? $"Combinations in '{t.Name}' ({kind}): {def.Name} built in the Engine is the same as {link.Program.Name}'s ({rows} rows)."
                    : $"Combinations in '{t.Name}' ({kind}): {def.Name} built in the Engine differs from {link.Program.Name}'s: {field} by {diff.ToString("G4", CultureInfo.InvariantCulture)} of {scale.ToString("G4", CultureInfo.InvariantCulture)}.");
            }
        return lines;
    }

    /// <summary>The factors of a combination's load cases without their signs, added up: how many times a written value's own rounding comes into it.</summary>
    private static double Weight(string combo, IReadOnlyDictionary<string, Def> defs, int deep = 0) => deep > 20 || !defs.TryGetValue(combo, out var d) ? 1
        : d.Parts.Sum(p => Math.Abs(p.Factor) * (p.IsCombo ? Weight(p.Name, defs, deep + 1) : 1));

    /// <summary>
    /// The largest difference of the value fields between rows built and the program's, matched by their other fields. A table is written
    /// to a few decimals (two for a model in kip and inch, 2026-12-31: 1.4 times two of them was 0.016 off of 5,645): what that alone
    /// can make, <paramref name="weight"/> times half the last decimal and the sum's own half, is no difference. The program's rows with a value
    /// that are not among those built are counted too: 11 joints of a combination were missing and it was called the same (2026-12-31).
    /// </summary>
    internal static (double Diff, double Scale, string Field, int Rows, int Only) CompareRows(IReadOnlyList<string> fields, List<string[]> mine, TableData theirs, double weight = 0)
    {
        static bool Num(string v) => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out _);
        var tf = theirs.Fields;
        var values = tf.Where(x => !CaseFields.Contains(x) && !IsKeyField(x) && !NotASum(x) && theirs.Rows.All(r => tf.ToList().IndexOf(x) is var i && (i >= r.Length || r[i].Length == 0 || Num(r[i])))).ToList();
        var keys = tf.Where(x => !values.Contains(x) && !NotASum(x) && !string.Equals(x, "CaseType", StringComparison.OrdinalIgnoreCase) && !x.StartsWith("StepNum", StringComparison.OrdinalIgnoreCase) && !x.StartsWith("StepLabel", StringComparison.OrdinalIgnoreCase)).ToList();
        string Key(IReadOnlyList<string> fs, string[] r) => string.Join("\u0001", keys.Select(k => fs.ToList().IndexOf(k) is var i && i >= 0 && i < r.Length ? r[i].Trim() : ""));
        var map = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var r in mine) map.TryAdd(Key(fields, r), r);
        double diff = 0, scale = 0; var worst = ""; int n = 0, only = 0;
        static int Decimals(string v) => v.Contains('E', StringComparison.OrdinalIgnoreCase) || v.IndexOf('.') is var p && p < 0 ? 0 : v.Length - p - 1;
        var written = values.ToDictionary(v => v, v => tf.ToList().IndexOf(v) is var i && theirs.Rows.Where(r => i < r.Length).Select(r => Decimals(r[i])).DefaultIfEmpty(0).Max() is var d && d > 0 ? 0.5 * Math.Pow(10, -d) * (1 + weight) * 1.001 : 0, StringComparer.Ordinal);
        foreach (var r in theirs.Rows)
        {
            if (!map.TryGetValue(Key(tf, r), out var m))
            {
                if (values.Exists(v => tf.ToList().IndexOf(v) is var i && i < r.Length && double.TryParse(r[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var y) && y != 0)) only++;
                continue;
            }
            n++;
            foreach (var v in values)
            {
                var i = tf.ToList().IndexOf(v); var j = fields.ToList().IndexOf(v);
                if (i < 0 || j < 0 || i >= r.Length || j >= m.Length) continue;
                if (!double.TryParse(r[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var y) || !double.TryParse(m[j], NumberStyles.Float, CultureInfo.InvariantCulture, out var x)) continue;
                scale = Math.Max(scale, Math.Abs(y));
                if (Math.Abs(x - y) > diff && !(weight > 0 && Math.Abs(x - y) <= written[v])) { diff = Math.Abs(x - y); worst = v; }
            }
        }
        return (diff, scale, worst, n, only);
    }

    /// <summary>Whether a difference is beyond what the program's double holds for results of that size (a millionth of the largest).</summary>
    internal static bool Same(double diff, double scale) => diff <= Math.Max(1e-9, scale * 1e-6);
}

/// <summary>
/// The principal values of a shell's forces, moments, stresses and strains, worked out from their components as the CSI
/// programs give them: the maximum and minimum (centre plus or minus the radius of Mohr's circle), the angle of the
/// maximum from axis 1 in degrees, von Mises, and the largest transverse shear with its angle.
/// </summary>
internal static class Principal
{
    /// <summary>The principal sets of each shell call: (component 11, 22, 12) to (max, min, angle, von Mises).</summary>
    private static readonly Dictionary<string, (string A, string B, string C, string Max, string Min, string Angle, string? Vm)[]> Sets = new(StringComparer.Ordinal)
    {
        ["AreaForceShell"] = [("F11", "F22", "F12", "FMax", "FMin", "FAngle", "FVM"), ("M11", "M22", "M12", "MMax", "MMin", "MAngle", null)],
        ["AreaStressShell"] = [("S11Top", "S22Top", "S12Top", "SMaxTop", "SMinTop", "SAngleTop", "SVMTop"), ("S11Bot", "S22Bot", "S12Bot", "SMaxBot", "SMinBot", "SAngleBot", "SVMBot")],
        ["AreaStrainShell"] = [("E11Top", "E22Top", "G12Top", "EMaxTop", "EMinTop", "EAngleTop", "EVMTop"), ("E11Bot", "E22Bot", "G12Bot", "EMaxBot", "EMinBot", "EAngleBot", "EVMBot")],
    };

    private static readonly Dictionary<string, (string A, string B, string Max, string Angle)[]> Shears = new(StringComparer.Ordinal)
    {
        ["AreaForceShell"] = [("V13", "V23", "VMax", "VAngle")],
        ["AreaStressShell"] = [("S13Avg", "S23Avg", "SMaxAvg", "SAngleAvg")],
        ["AreaStrainShell"] = [("G13Avg", "G23Avg", "GMaxAvg", "GAngleAvg")],
    };

    /// <summary>
    /// Rows of a maximum and a minimum have no principal values: the largest components do not act together. ETABS 23.2 and
    /// SAP2000 26.3 give zeros there, in the results calls and in the tables (captures m5 and s5, 2026-12-23).
    /// </summary>
    public static void None(string call, NumericResults.Read r)
    {
        var names = Sets.GetValueOrDefault(call, []).SelectMany(s => new[] { s.Max, s.Min, s.Angle, s.Vm }).Concat(Shears.GetValueOrDefault(call, []).SelectMany(s => new[] { s.Max, s.Angle })).ToHashSet();
        foreach (var (name, values) in r.Numbers) if (names.Contains(name)) Array.Clear(values);
    }

    /// <summary>The fields of a call that <see cref="Work"/> or <see cref="None"/> gives every value of, when the ones they are made from are there.</summary>
    public static HashSet<string> Fields(string call, IReadOnlyCollection<string> has)
    {
        var o = new HashSet<string>(StringComparer.Ordinal);
        foreach (var s in Sets.GetValueOrDefault(call, [])) if (has.Contains(s.A) && has.Contains(s.B) && has.Contains(s.C)) { o.Add(s.Max); o.Add(s.Min); o.Add(s.Angle); if (s.Vm is not null) o.Add(s.Vm); }
        foreach (var s in Shears.GetValueOrDefault(call, [])) if (has.Contains(s.A) && has.Contains(s.B)) { o.Add(s.Max); o.Add(s.Angle); }
        return o;
    }

    public static void Work(string call, NumericResults.Read r)
    {
        double[]? F(string name) => r.Numbers.FirstOrDefault(n => n.Name == name).Values;
        foreach (var s in Sets.GetValueOrDefault(call, []))
        {
            if (F(s.A) is not { } a || F(s.B) is not { } b || F(s.C) is not { } c) continue;
            var max = F(s.Max); var min = F(s.Min); var angle = F(s.Angle); var vm = s.Vm is null ? null : F(s.Vm);
            // A strain's shear is the whole angle, twice the shear of its circle; its von Mises value is the one ETABS gives,
            // for a material that keeps its volume (ETABS 23.2, capture model m5, 2026-12-23).
            var strain = call == "AreaStrainShell";
            Combos.Each(r.Rows, (from, till) => { for (var i = from; i < till; i++)
            {
                var shear = strain ? c[i] / 2 : c[i];
                var centre = (a[i] + b[i]) / 2;
                var radius = Math.Sqrt((a[i] - b[i]) / 2 * ((a[i] - b[i]) / 2) + shear * shear);
                if (max is not null) max[i] = centre + radius;
                if (min is not null) min[i] = centre - radius;
                if (angle is not null) angle[i] = 0.5 * Math.Atan2(2 * shear, a[i] - b[i]) * 180 / Math.PI;
                if (vm is not null) vm[i] = strain ? Math.Sqrt((a[i] * a[i] + a[i] * b[i] + b[i] * b[i] + shear * shear) * 4 / 3) : Math.Sqrt(a[i] * a[i] - a[i] * b[i] + b[i] * b[i] + 3 * c[i] * c[i]);
            } });
        }
        foreach (var s in Shears.GetValueOrDefault(call, []))
        {
            if (F(s.A) is not { } a || F(s.B) is not { } b) continue;
            var max = F(s.Max); var angle = F(s.Angle);
            Combos.Each(r.Rows, (from, till) => { for (var i = from; i < till; i++)
            {
                if (max is not null) max[i] = Math.Sqrt(a[i] * a[i] + b[i] * b[i]);
                if (angle is not null) angle[i] = Math.Atan2(b[i], a[i]) * 180 / Math.PI;
            } });
        }
    }
}
