using CsiProMax.E2k;
using System.Globalization;
using System.Text.Json.Nodes;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// Response spectrum load cases. The program's result files hold no numbers of such a case, but all it is made of: each mode's
/// shape, period and participation factors, and the points of the spectrum's function. The program lets each mode answer with the
/// spectrum at its period and puts the modes together by its own rule (CSI's Analysis Reference, "Response-Spectrum Analysis"), for
/// a displacement, a force and a stress alike. So does this, and every such load case is set against the program's own before
/// it is taken as proven. Learnt from the runs RS1P (ETABS 23.2) and RS2N (SAP2000 26.3) of 2026-12-31: 2,550 of 2,568 joint movements to the last digits shown.
/// </summary>
internal sealed partial class SolvedResults
{
    internal const string Spectral = "response spectrum";

    /// <summary>What a response spectrum case asks for: its modes, how they and its directions are put together, and each direction's (0 to 2) function, factor (its length in metres) and angle.</summary>
    internal sealed record Spectrum(string Modal, double Damping, string Modes, string Ways, IReadOnlyList<(int Direction, string Function, double Factor, double Angle)> Loads)
    {
        /// <summary>Links of the model have dampers, which add to each mode's damping (<see cref="RunResults.AddedDamping"/>).</summary>
        public bool Damped { get; init; }
        /// <summary>The damping each load's function is made for.</summary>
        public IReadOnlyList<double> Made { get; init; } = [];
    }

    private readonly Dictionary<string, Spectrum> _spectra = new(StringComparer.Ordinal);

    /// <summary>
    /// The response spectrum cases of a model that can be worked out from their modes. Left to the program: an eccentricity of the
    /// diaphragms, and the ways of putting modes or directions together that are not here.
    /// </summary>
    internal static Dictionary<string, Spectrum> SpectraOf(StructuralModel model)
    {
        var made = new Dictionary<string, Spectrum>(StringComparer.Ordinal);
        var damped = DampsModes(model);
        Dictionary<string, FunctionDef>? functions = null;
        if (Size(new CsiProMax.Assistant.Etabs.OfflineEtabs(model).Info().Length, Lengths) is not { } metres) return made;
        foreach (var c in model.LoadCases.Where(c => c.Name.Length > 0 && AnalysisDefs.CaseType(c).Equals("Response Spectrum", StringComparison.OrdinalIgnoreCase)))
        {
            var d = AnalysisDefs.ReadCase(c);
            functions ??= AnalysisDefs.ListFunctions(model).DistinctBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(f => f.Name, StringComparer.OrdinalIgnoreCase);
            if (d.Eccentricity != 0 || d.Damping < 0 || d.ModalCombo is not ("CQC" or "SRSS" or "ABS") || d.DirCombo is not ("SRSS" or "ABS") || d.Loads.Count == 0) continue;
            var loads = d.Loads.Select(l => (Direction: l.Kind == "accel" ? Array.IndexOf(["U1", "U2", "U3"], l.Name.ToUpperInvariant()) : -1, Function: l.Function is { } f ? E2kText.Unquote(f) : "", Factor: l.Factor * metres, l.Angle)).ToList();
            if (loads.Any(l => l.Direction < 0 || l.Function.Length == 0) || loads.DistinctBy(l => l.Direction).Count() < loads.Count) continue;
            made[c.Name] = new(E2kText.Unquote(d.ModalCase), d.Damping, d.ModalCombo, d.DirCombo, loads) { Damped = damped, Made = [.. loads.Select(l => functions.TryGetValue(l.Function, out var f) && f.Damping > 0 ? f.Damping : d.Damping)] };
        }
        return made;
    }

    /// <summary>Whether a material of the model has modal damping of its own.</summary>
    private static bool MaterialDamps(StructuralModel model) => model.Materials.Any(m => m.Number("MODALRATIO") is { } ratio && ratio != 0 || m.Tables?.Any(t => t.Value.Any(r => Some(r, "ModalRatio"))) == true) || TablesOf(model, "MATERIAL PROPERTIES").Any(r => Some(r, "ModalRatio"));

    private static bool Some(Dictionary<string, string> row, params string[] names) => names.Any(n => row.TryGetValue(n, out var v) && E2kText.TryNumber(v, out var d) && d != 0);

    private static IEnumerable<Dictionary<string, string>> TablesOf(StructuralModel model, string start) => new[] { model.DefinitionTables, model.Kept }.Where(t => t is not null)
        .SelectMany(t => t!).Where(t => t.Key[(t.Key.IndexOf('|', StringComparison.Ordinal) + 1)..].StartsWith(start, StringComparison.OrdinalIgnoreCase)).SelectMany(t => t.Value);

    /// <summary>
    /// Whether the model has damping of its own beside a spectrum case's: the effective damping of a link type it uses, or a material's modal damping. The program adds
    /// it to each mode's, which takes the answer down: SAP2000 26.3 gave 61.8 kN at the base of model RS2N where 87.7 was made without it
    /// (2027-01-01). What both add to each mode is in the files (<see cref="RunResults.AddedDamping"/>).
    /// </summary>
    internal static bool DampsModes(StructuralModel model)
    {
        if (MaterialDamps(model)) return true;
        var damped = PropertyDefs.Links(model).Where(l => l.Dofs.Values.Any(d => d.Damp != 0)).Select(l => l.Name)
            .Concat(TablesOf(model, "LINK PROPERTY DEFINITIONS").Where(r => Some(r, "TransCE", "RotCE")).Select(r => r.GetValueOrDefault("Link") ?? r.GetValueOrDefault("Name") ?? "")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // one that no link, spring or panel zone has adds nothing (RS10 and RS3 have such ones, and their spectra are the programs' own)
        return damped.Count > 0 && (model.Links?.Any(l => l.Property is { } of && damped.Contains(of)) == true
            || TablesOf(model, "").Any(r => r.Any(v => v.Key.Replace(" ", "", StringComparison.Ordinal).Contains("LinkProp", StringComparison.OrdinalIgnoreCase) && damped.Contains(v.Value)))
            || model.Passthrough.SelectMany(s => s.Lines).Select(E2kText.Tokenize).Any(t => t.IndexOf("LINKPROP") is > 0 and var at && at + 1 < t.Count && damped.Contains(E2kText.Unquote(t[at + 1]))));
    }

    /// <summary>The response spectrum and time history cases of the model that was analysed; before <see cref="Take"/>.</summary>
    internal void Give(StructuralModel model)
    {
        Give(SpectraOf(model), TimesOf(model), StepLoadsOf(model), BendsOf(model));
    }

    /// <summary>The nonlinear load cases of a model in which the axial forces bend the members (P-delta).</summary>
    internal static List<string> BendsOf(StructuralModel model) => [.. model.LoadCases.Where(c => AnalysisDefs.CaseType(c).Contains("Nonlinear", StringComparison.OrdinalIgnoreCase)
        && !AnalysisDefs.ReadCase(c).Geometric.Equals("None", StringComparison.OrdinalIgnoreCase)).SelectMany(c => AnalysisDefs.ReadCase(c).Geometric.Contains("Large", StringComparison.OrdinalIgnoreCase) ? new[] { c.Name, c.Name + Far } : [c.Name]), .. model.ShellSections.Where(p => p.Get("SLABTYPE") is "Ribbed" or "Waffle").Select(p => p.Name + Ribs + RibTops(p)),
        .. CracksOf(model).Select(n => n + Cracks)];

    /// <summary>SAFE's load cases with a floor cracking analysis, short or long term.</summary>
    private static IEnumerable<string> CracksOf(StructuralModel model) => (model.DefinitionTables?.GetValueOrDefault(SafeKept.Prefix + SafeKept.CrackedCase) ?? [])
        .Where(r => r.GetValueOrDefault("Cracking Analysis")?.StartsWith("Cracked", StringComparison.OrdinalIgnoreCase) == true).Select(r => r.GetValueOrDefault("Name") ?? "").Where(n => n.Length > 0);

    /// <summary>After the name of a SAFE case whose slabs crack, in the same list.</summary>
    internal const string Cracks = "\u0001cracks";

    /// <summary>
    /// Whether the slabs of a load case have SAFE's cracked stiffness: its own, or that of the case it starts from. SAFE finds it element by element as the load grows and no
    /// file says where it keeps it, so forces from the movements and the whole section would be wrong: the slabs of such a case are read from SAFE, and its
    /// joints and frames, whose stiffness stays, come as in any nonlinear case.
    /// </summary>
    private bool Cracked(string loadCase)
    {
        if (!_bends.Any(b => b.EndsWith(Cracks, StringComparison.Ordinal))) return false;
        var c = HistoryOf(loadCase)?.Modal ?? Parts(loadCase)?.Modal ?? _y.Case(loadCase);
        for (var k = 0; k < 20 && c is not null; k++)
        {
            if (_cases.FirstOrDefault(x => _y.Case(x) == c) is { } name && _bends.Contains(name + Cracks)) return true;
            var before = c.From.Length > 0 ? c.From : c.After;
            c = before.Length > 0 ? _y.Case(before) : null;
        }
        return false;
    }

    /// <summary>After the name of a case with large displacements, in the list of those with P-delta: a model without frames has nothing else that tells it.</summary>
    internal const string Far = "\u0001far";

    /// <summary>After the name of a ribbed or waffle slab's section in that list, and after it how far down its bending axes are
    /// (<see cref="RibTops"/>): the files keep it as a plain shell with modifiers, and do not tell the axes.</summary>
    internal const string Ribs = "\u0001ribs";

    /// <summary>
    /// How far below the top of a ribbed or waffle slab ETABS has the axis of its bending along 1 and along 2, as shares of its depth, for its
    /// stresses and strains; half where no rib runs. ETABS 23.2's own rows say it (RX11, 20 slabs of every size, turned and with modifiers,
    /// 2027-01-01, to the last digit): the bottom is as far from the axis as a rib alone must be deep, turned about its top, to be as stiff as
    /// slab and rib together, w y^3 / 3 = I, with the rib's width w a quarter of its depth up. I is that of one rib and its slab. Empty when a size is missing.
    /// </summary>
    internal static string RibTops(ShellSection p)
    {
        double N(string key) => double.TryParse(p.Get(key), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
        double deep = N("OVERALLDEPTH"), slab = N("SLABTHICKNESS"), top = N("SLABRIBWIDTHTOP"), bottom = N("SLABRIBWIDTHBOTTOM");
        double Top(double spacing)
        {
            var d = deep - slab;
            if (!(slab > 0 && d > 0 && top > 0 && bottom > 0 && spacing > 0)) return double.NaN;
            double rib = (top + bottom) / 2 * d, at = slab + d * (top + 2 * bottom) / (3 * (top + bottom)), axis = (spacing * slab * slab / 2 + rib * at) / (spacing * slab + rib);
            var inertia = spacing * slab * slab * slab / 12 + spacing * slab * (axis - slab / 2) * (axis - slab / 2)
                + d * d * d * (top * top + 4 * top * bottom + bottom * bottom) / (36 * (top + bottom)) + rib * (at - axis) * (at - axis);
            return 1 - Math.Cbrt(3 * inertia / (0.25 * top + 0.75 * bottom)) / deep;
        }
        var ribbed = p.Get("SLABTYPE") == "Ribbed";
        double one = ribbed ? Top(N("SLABRIBSPACING")) : Top(N("SLABRIBSPACING1")), two = ribbed ? 0.5 : Top(N("SLABRIBSPACING2"));
        if (ribbed && p.Get("SLABRIBPARALLELTOAXIS") == "2") (one, two) = (two, one);
        return double.IsNaN(one + two) ? "" : string.Create(CultureInfo.InvariantCulture, $"\u0001{one:R}\u0001{two:R}");
    }

    /// <summary>The axes of the ribbed and waffle slabs by their section's name; null for one whose sizes were not told.</summary>
    private readonly Dictionary<string, (double One, double Two)?> _ribs = new(StringComparer.Ordinal);

    private void TakeRibs(IEnumerable<string> bends)
    {
        _ribs.Clear();
        foreach (var b in bends)
            if (b.IndexOf(Ribs, StringComparison.Ordinal) is var i && i >= 0)
                _ribs[b[..i]] = b[(i + Ribs.Length)..].Split('\u0001', StringSplitOptions.RemoveEmptyEntries) is { Length: 2 } t ? (double.Parse(t[0], CultureInfo.InvariantCulture), double.Parse(t[1], CultureInfo.InvariantCulture)) : null;
    }

    internal void Give(IReadOnlyDictionary<string, Spectrum> spectra, IReadOnlyDictionary<string, Timed> times, IReadOnlyDictionary<string, List<SdbEdits.StepLoad>>? stepped = null, IReadOnlyList<string>? bends = null)
    {
        lock (_lock)
        {
            _spectra.Clear(); _shares.Clear(); _histories.Clear(); _steps.Clear(); _nonlinear.Clear(); _odd.Clear(); _stepLoads.Clear(); _bends.Clear(); _bends.UnionWith(bends ?? []); TakeRibs(_bends); _bendsKnown = bends is not null; _starts.Clear();
            foreach (var (name, s) in spectra) _spectra[name] = s;
            foreach (var (name, t) in times) _steps[name] = t;
            foreach (var (name, l) in stepped ?? new Dictionary<string, List<SdbEdits.StepLoad>>()) _stepLoads[name] = l;
        }
    }

    // ---- time histories from modes ----

    private JsonObject TimesJson() => new(_steps.Select(s => KeyValuePair.Create(s.Key, (JsonNode?)new JsonArray(s.Value.Steps, s.Value.Size,
        new JsonArray(s.Value.Loads.Select(l => (JsonNode)new JsonArray(l.Way is null ? null : new JsonArray(l.Way.Select(w => (JsonNode)w).ToArray()), l.Function, l.Factor, l.Arrival, l.Pattern, l.Slower)).ToArray())))));

    private static Dictionary<string, Timed> TimesFrom(JsonObject? o) => (o ?? []).ToDictionary(h => h.Key, h => new Timed(h.Value![0]!.GetValue<int>(), h.Value[1]!.GetValue<double>(),
        [.. h.Value[2]!.AsArray().Select(l => new TimedLoad(l![0]?.AsArray().Select(w => w!.GetValue<double>()).ToArray(), l[1]!.GetValue<string>(), l[2]!.GetValue<double>(), l[3]!.GetValue<double>(), l.AsArray().Count > 4 ? l[4]!.GetValue<string>() : "", l.AsArray().Count > 5 ? l[5]!.GetValue<double>() : 1))]), StringComparer.Ordinal);

    internal const string Historic = "time history";

    /// <summary>
    /// A time history from modes: each mode's share at every step, and the time between two of them. <see cref="Ground"/>: how the ground is
    /// accelerated, each way with its amount at every step; null when the files do not say, and then its reactions are left to the program.
    /// </summary>
    internal sealed record History(RunCase Modal, double[][] Of, double Size, List<(double[] Way, double[] Of)>? Ground)
    {
        public int Steps => Of[0].Length;
        /// <summary>The load patterns on it and how much of each at every step; null when it has some and the files do not say how much.</summary>
        public List<(string Pattern, double[] Of)>? Loads { get; init; } = [];
    }

    /// <summary>A time history as the model has it: its steps, its start included, the time of one, and its loads in the model's order (<see cref="TimedLoad"/>).</summary>
    internal sealed record Timed(int Steps, double Size, IReadOnlyList<TimedLoad> Loads);

    /// <summary>One load of a time history. Way: where the ground moves; none for a load pattern, null for the ground turning or a load not known.
    /// Slower: what the function's times are multiplied by, SAP2000's time factor.</summary>
    internal sealed record TimedLoad(double[]? Way, string Function, double Factor, double Arrival, string Pattern = "", double Slower = 1);

    private readonly Dictionary<string, Timed> _steps = new(StringComparer.Ordinal);
    private readonly Dictionary<string, History?> _histories = new(StringComparer.Ordinal);

    /// <summary>The time histories of a model: those from modes, and the direct ones, whose steps are kept whole (SolvedNonlinear.cs).</summary>
    internal static Dictionary<string, Timed> TimesOf(StructuralModel model)
    {
        var made = new Dictionary<string, Timed>(StringComparer.Ordinal);
        foreach (var c in model.LoadCases.Where(c => c.Name.Length > 0 && AnalysisDefs.CaseType(c) is var type && type.Contains("History", StringComparison.OrdinalIgnoreCase)))
            if (AnalysisDefs.ReadCase(c) is { Steps: > 0 and < 1_000_000, StepSize: > 0 } d)
                made[c.Name] = new(d.Steps + 1, d.StepSize, [.. d.Loads.Select(l => new TimedLoad(WayOf(l), l.Function is { } f ? E2kText.Unquote(f) : "", l.Factor, l.Arrival, l.Kind == "accel" ? "" : E2kText.Unquote(l.Name)))]);
        // SAP2000's time factor is in its own tables alone, a row for each load in the case's order
        foreach (var of in TablesOf(model, "CASE - MODAL HISTORY 2").GroupBy(r => r.GetValueOrDefault("Case") ?? ""))
            if (made.TryGetValue(of.Key, out var t) && of.ToList() is var rows && rows.Count == t.Loads.Count)
                made[of.Key] = t with { Loads = [.. t.Loads.Zip(rows, (l, r) => E2kText.TryNumber(r.GetValueOrDefault("TimeFactor") ?? "", out var by) && by > 0 ? l with { Slower = by } : l)] };
        return made;

        static double[]? WayOf(CaseLoad l)
        {
            var (s, c) = Math.SinCos(l.Angle * Math.PI / 180);
            return l.Kind != "accel" ? [] : l.Name.ToUpperInvariant() switch { "U1" => [c, s, 0], "U2" => [-s, c, 0], "U3" => [0, 0, 1], _ => null };
        }
    }

    /// <summary>
    /// How the ground is accelerated in a history (<see cref="History.Ground"/>). The case keeps its loads' own amounts at every step; where it has
    /// several, each is held against the function the model gives it, so none is taken for another.
    /// </summary>
    private static (List<(double[] Way, double[] Of)>? Ground, List<(string Pattern, double[] Of)>? Loads) GroundOf(RunResults y, Timed t, double[][] given)
    {
        if (given.Length == 0 || t.Loads.Any(l => l.Way is null)) return default;
        var lines = new List<(double[] Way, string Pattern, double[] Of)>(); var on = IsSap(y.BasePath + ".LOG");
        foreach (var l in t.Loads)
        {
            if (y.FunctionPoints(l.Function) is { Times.Length: > 1 } f) lines.Add((l.Way!, l.Pattern, [.. Enumerable.Range(0, t.Steps).Select(s => l.Factor * ValueAt(f.Times, f.Values, (s * t.Size - l.Arrival) / l.Slower, on))]));
            else if (given.Length == 1 && t.Loads.Count == 1 && l.Way is not [not 0, not 0, _]) return Split([(l.Way!, l.Pattern, given[0])], [0]); // one load is the one line there is
            else return default;
        }
        if (given.Length == lines.Count && Fits(lines, [.. Enumerable.Range(0, lines.Count)])) return Split(lines, [.. Enumerable.Range(0, lines.Count)]);
        // SAP2000 adds up what moves the ground along each of X, Y and Z, and then has the load patterns in an order of its own, each once (LMB of RS8 and HG3 and HGL
        // of RS10, 26.3, 2027-01-01)
        var added = new List<(double[] Way, string Pattern, double[] Of)>();
        for (var a = 0; a < 3; a++)
            if (lines.Where(l => l.Way.Length > 0 && Math.Abs(l.Way[a]) > 1e-12).ToList() is { Count: > 0 } along)
                added.Add(([a == 0 ? 1 : 0, a == 1 ? 1 : 0, a == 2 ? 1 : 0], "", [.. Enumerable.Range(0, t.Steps).Select(s => along.Sum(l => l.Way[a] * l.Of[s]))]));
        var ground = added.Count;
        foreach (var g in lines.Where(l => l.Way.Length == 0).GroupBy(l => l.Pattern)) added.Add(([], g.Key, [.. Enumerable.Range(0, t.Steps).Select(s => g.Sum(l => l.Of[s]))]));
        if (given.Length != added.Count) return default;
        // with one load pattern at the most there is no other order, whatever they make of its functions (a time factor, a start between two steps: LH3 of RS15)
        if (added.Count - ground <= 1 && on) return Split(added, [.. Enumerable.Range(0, added.Count)]);
        var order = Enumerable.Range(0, ground).ToList(); var free = Enumerable.Range(ground, added.Count - ground).ToList();
        foreach (var l in added.Skip(ground))
        {
            var k = free.FindIndex(n => l.Of.Zip(given[n], (a, b) => Math.Abs(a - b)).Max() <= 1e-4 * l.Of.Max(Math.Abs));
            if (k < 0) return default;
            order.Add(free[k]); free.RemoveAt(k);
        }
        return Fits(added, order) ? Split(added, order) : default;

        (List<(double[], double[])>?, List<(string, double[])>?) Split(List<(double[] Way, string Pattern, double[] Of)> loads, List<int> at) =>
            ([.. loads.Select((l, k) => (l.Way, given[at[k]])).Where(g => g.Way.Length > 0)], [.. loads.Select((l, k) => (l.Way, l.Pattern, given[at[k]])).Where(g => g.Way.Length == 0).Select(g => (g.Pattern, g.Item3))]);

        bool Fits(List<(double[] Way, string Pattern, double[] Of)> loads, List<int> at)
        {
            double? scale = null;
            for (var k = 0; k < loads.Count && loads.Count > 1; k++)
            {
                double[] own = loads[k].Of, there = given[at[k]];
                double most = own.Max(Math.Abs), had = there.Max(Math.Abs);
                if (most == 0 || had == 0) { if (most != had) return false; continue; }
                var by = had / most;
                if (own.Zip(there, (a, b) => Math.Abs(a * by - b)).Max() > 1e-4 * had && own.Zip(there, (a, b) => Math.Abs(a * -by - b)).Max() > 1e-4 * had) return false;
                // a load pattern's amount has no length in it, so it is there as it is, and only the ground's are of one scale: two loads by one function are told apart by how much there is
                // of each (EX and GT of RS26's HGT, which SAP2000 26.3 has in the other order, 2027-01-01)
                if (loads[k].Way.Length == 0 && Math.Abs(by - 1) > 1e-4) return false;
                if (loads[k].Way.Length > 0) { if (scale is { } was && Math.Abs(was - by) > 1e-4 * was) return false; scale = by; }
            }
            return true;
        }

    }

    /// <summary>A function's value at a time. (SAP2000 goes on with its last value after its end: LH3 of RS15, 2027-01-01)</summary>
    private static double ValueAt(double[] times, double[] values, double at, bool on)
    {
        if (at > times[^1] && on) return values[^1];
        if (at < times[0] || at > times[^1]) return 0;
        var i = Array.BinarySearch(times, at);
        if (i >= 0) return values[i];
        i = ~i;
        return values[i - 1] + (values[i] - values[i - 1]) * (at - times[i - 1]) / (times[i] - times[i - 1]);
    }

    /// <summary>A history as the files have it (<see cref="History"/>); null when it is not from modes or is not whole.</summary>
    internal static History? HistoryIn(RunResults y, string loadCase, Timed t) =>
        y.Case(loadCase) is { } c && y.GetHistory(c, t.Steps) is { } h
            ? GroundOf(y, t, h.Given) is var (ground, loads) ? new(h.Modal, h.Of, t.Size, ground) { Loads = loads ?? (h.Given.Length > 0 && t.Loads.Any(l => l.Way is { Length: 0 }) ? null : []) } : null : null;

    /// <summary>What a history's reactions have besides its modes': the supports' own masses, pushed along with the ground. One shape a way, and its amount at every step. Null when the files do not say.</summary>
    internal static List<(double[][] Shape, double[] Of)>? Pushed(RunResults y, History h)
    {
        if (h.Ground is not { } ground) return null;
        if (ground.Count == 0) return [];
        return y.SupportMasses() is not { } mass ? null : [.. ground.Select(g => (mass.Select(m => new[] { m[0] * g.Way[0], m[1] * g.Way[1], m[2] * g.Way[2], 0, 0, 0 }).ToArray(), g.Of))];
    }

    /// <summary>What a history's values of a result are put together from, and how much of each at every step: its modes, and for the reactions what the ground pushes.</summary>
    private (double[][][] Shapes, double[][] Of) Made(string call, History h)
    {
        var shapes = Enumerable.Range(0, h.Of.Length).Select(m => Joints(call, h.Modal, m)).ToList();
        var of = h.Of.ToList();
        if (IsReaction(call))
        {
            List<(double[][] Shape, double[] Of)> pushed;
            lock (_lock) pushed = Pushed(_y, h) ?? throw new IOException("the supports' masses are not in the program's result files");
            foreach (var (shape, amount) in pushed) { shapes.Add(shape); of.Add(amount); }
            foreach (var (shape, amount) in OnSupports(h) ?? throw new IOException("what its loads put on the supports is not known")) { shapes.Add(shape); of.Add(amount); }
        }
        else foreach (var (shape, amount, _) in Moving(h)) { shapes.Add(shape); of.Add(amount); }
        return ([.. shapes], [.. of]);
    }

    /// <summary>A step's displacements or reactions of a history.</summary>
    private double[][] AtStep(string call, History h, int step)
    {
        var (shapes, of) = Made(call, h);
        return Shape(m => shapes[m], [.. of.Select(o => o[step])]);
    }

    /// <summary>A load case as a time history that is worked out here; null for any other. The nonlinear one's members are elastic all the same: only its links are not.</summary>
    internal History? HistoryOf(string loadCase)
    {
        lock (_lock)
        {
            if (!_steps.TryGetValue(loadCase, out var t)) return null;
            if (!_histories.TryGetValue(loadCase, out var had))
                _histories[loadCase] = had = HistoryIn(_y, loadCase, t);
            return had;
        }
    }

    /// <summary>The program's word for a load case's kind in its tables.</summary>
    internal string TypeOf(string loadCase, IReadOnlySet<string> ritz) => IsModes(loadCase) ? _sap ? "LinModal" : ritz.Contains(loadCase) ? "LinModRitz" : "LinModEigen" : IsSpectrum(loadCase) ? "LinRespSpec"
        : _y.Case(loadCase)?.Code switch { 502 => "NonStatic", 505 => "LinModHist", 506 => "NonModHist", 509 => "NonDirHist", 518 when _sap => "LinMSStat", _ => "LinStatic" };

    /// <summary>What a step is called: its number, or a time history's time.</summary>
    internal double StepName(string loadCase, int step) => StepName(_y.Case(loadCase), _steps.GetValueOrDefault(loadCase), step);

    /// <summary>The steps of a load case as the page names them (<see cref="NumericResults.StepsIn"/>). SAP2000 calls a history's by their time, the others by their place.</summary>
    internal System.Text.Json.Nodes.JsonObject StepsNamed(string loadCase, int count)
    {
        var history = _y.Case(loadCase) is { Code: 505 or 506 or 509 };
        return new()
        {
            ["by"] = history && _sap ? "Time" : "Step", ["counted"] = history && !_sap,
            ["at"] = new System.Text.Json.Nodes.JsonArray(Enumerable.Range(0, count).Select(s => (System.Text.Json.Nodes.JsonNode)StepName(loadCase, s)).ToArray()),
        };
    }

    /// <summary>Which step of a load case the page's name is, 1 for the first; 0 when it has no such step.</summary>
    internal int StepAt(string loadCase, double number)
    {
        if (_y.Case(loadCase) is not { } c) return 0;
        var count = HistoryOf(loadCase)?.Steps ?? c.Steps;
        if (c.Code is 505 or 506 or 509 && !_sap) return number >= 0 && number < count ? (int)number + 1 : 0;
        for (var s = 0; s < count; s++) if (Math.Abs(StepName(loadCase, s) - number) <= 1e-9 * Math.Max(1, Math.Abs(number))) return s + 1;
        return 0;
    }

    /// <summary>Whether the program's result files hold a load case whose steps can be shown one by one: a pushover, a history, a load case of several.</summary>
    internal static bool Several(string modelFile, IEnumerable<string> cases)
    {
        using var y = YJointResults.Open(modelFile, out _);
        return y is not null && cases.Any(n => y.Case(n) is { HasResults: true } c && (c.Code is 502 or 505 or 506 or 509 || c.Steps > 1 && c.Kind != RunCaseKind.Modal));
    }

    internal static double StepName(RunCase? c, Timed? timed, int step) => c switch
    {
        { Code: 505 or 506 or 509 } when timed is { } t => Math.Round(step * t.Size, 9),
        { Code: 502, Steps: > 1 } => step, // the first is where the case starts; one that keeps its final state only calls it 1
        _ => step + 1,
    };

    /// <summary>A time history's largest and smallest values: each mode's are worked out once, and put together at every step.</summary>
    private (double[][] Max, double[][] Min) HistoryRows(string call, History h, Layout l, int worked, int fields)
    {
        var (shapes, amounts) = Made(call, h);
        int rows = l.Elm.Length, modes = shapes.Length, steps = h.Steps;
        double[][] max = [.. Enumerable.Range(0, fields).Select(_ => new double[rows])], min = [.. Enumerable.Range(0, fields).Select(_ => new double[rows])];
        // a part of the rows at a time, so every mode's values of it fit in memory
        var most = Math.Max(1, 24_000_000 / (modes * worked));
        for (var p = 0; p < l.Parts.Count;)
        {
            int first = l.Parts[p].From, to = p;
            while (to < l.Parts.Count && (to == p || l.Parts[to].From + l.Parts[to].Count - first <= most)) to++;
            var last = l.Parts[to - 1].From + l.Parts[to - 1].Count;
            var part = new Layout { Elm = l.Elm[first..last], ElmSta = l.ElmSta.Length > 0 ? l.ElmSta[first..last] : [], Parts = [.. l.Parts.GetRange(p, to - p).Select(x => (x.At, x.From - first, x.Count))] };
            var of = shapes.Select((u, m) => Work(call, h.Modal.Name, h.Modal, Math.Min(m, h.Of.Length - 1), part, worked, worked, u)).ToArray();
            var ground = Besides(call, h, part, worked);
            Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(0, last - first), range =>
            {
                var line = new double[steps];
                for (var i = range.Item1; i < range.Item2; i++)
                    for (var k = 0; k < worked; k++)
                    {
                        Array.Clear(line);
                        for (var m = 0; m < modes; m++)
                        {
                            var x = of[m][k][i];
                            if (x == 0) continue;
                            var q = amounts[m];
                            var v = System.Runtime.InteropServices.MemoryMarshal.Cast<double, System.Numerics.Vector<double>>(line.AsSpan());
                            var by = System.Runtime.InteropServices.MemoryMarshal.Cast<double, System.Numerics.Vector<double>>(q.AsSpan());
                            for (var s = 0; s < v.Length; s++) v[s] += by[s] * x;
                            for (var s = v.Length * System.Numerics.Vector<double>.Count; s < steps; s++) line[s] += q[s] * x;
                        }
                        foreach (var (pushed, amount) in ground) if (pushed[k][i] is var x and not 0) for (var s = 0; s < steps; s++) line[s] += amount[s] * x;
                        double a = line[0], b = a;
                        foreach (var x in line) { if (x > a) a = x; if (x < b) b = x; }
                        max[k][first + i] = a; min[k][first + i] = b;
                    }
            });
            p = to;
        }
        return (max, min);
    }

    /// <summary>What is summed from the forces some elements put on their joints, at every step of a time history: each mode's is worked out once. A column at a time, empty where a mode has none.</summary>
    internal IEnumerable<double[][]> HistorySums(string loadCase, IReadOnlyList<int> frames, IReadOnlyList<int> shells, Func<double[]?[], double[][]> of, bool inside = false)
    {
        var h = HistoryOf(loadCase) ?? throw new IOException($"{loadCase} could not be worked out from its modes");
        var amounts = h.Of.ToList();
        var made = Enumerable.Range(0, h.Of.Length).Select(m => of(EndForces(h.Modal, Joints("JointDispl", h.Modal, m), new double[_m.Patterns.Count], frames, shells, inside: inside, pushed: Pushed(h.Modal, frames, only: m)))).ToList();
        foreach (var (pattern, amount) in LoadsOn(h)) { made.Add(of(EndForces(h.Modal, MovedBy(pattern), pattern, frames, shells, inside: inside))); amounts.Add(amount); }
        if (_sap && !inside)
            foreach (var (way, amount) in h.Ground ?? throw new IOException($"how the ground moves in {loadCase} is not in the program's result files")) { made.Add(of(GroundOn(way, frames, shells))); amounts.Add(amount); }
        var modes = made.ToArray();
        return Enumerable.Range(0, h.Steps).Select(s => modes[0].Select((c, k) =>
        {
            var sum = new double[modes.Any(m => m[k].Length == 0) ? 0 : c.Length];
            for (var m = 0; m < modes.Length && sum.Length > 0; m++) { var f = amounts[m][s]; for (var i = 0; i < sum.Length; i++) sum[i] += f * modes[m][k][i]; }
            return sum;
        }).ToArray());
    }

    private JsonObject SpectraJson() => new(_spectra.Select(s => KeyValuePair.Create(s.Key, (JsonNode?)new JsonObject
    {
        ["modal"] = s.Value.Modal, ["damping"] = s.Value.Damping, ["modes"] = s.Value.Modes, ["ways"] = s.Value.Ways, ["damped"] = s.Value.Damped, ["made"] = new JsonArray(s.Value.Made.Select(z => (JsonNode)z).ToArray()),
        ["loads"] = new JsonArray(s.Value.Loads.Select(l => (JsonNode)new JsonArray(l.Direction, l.Function, l.Factor, l.Angle)).ToArray()),
    })));

    private static Dictionary<string, Spectrum> SpectraFrom(JsonObject? o) => (o ?? []).ToDictionary(s => s.Key, s => new Spectrum(s.Value!["modal"]!.GetValue<string>(), s.Value["damping"]!.GetValue<double>(),
        s.Value["modes"]!.GetValue<string>(), s.Value["ways"]!.GetValue<string>(),
        ((JsonArray)s.Value["loads"]!).Select(l => (l![0]!.GetValue<int>(), l[1]!.GetValue<string>(), l[2]!.GetValue<double>(), l[3]!.GetValue<double>())).ToList()) { Damped = s.Value["damped"]?.GetValue<bool>() == true, Made = [.. (s.Value["made"] as JsonArray ?? []).Select(z => z!.GetValue<double>())] }, StringComparer.Ordinal);

    /// <summary>Whether a load case is a response spectrum that is worked out here.</summary>
    internal bool IsSpectrum(string loadCase) => Parts(loadCase) is not null;

    /// <summary>Whether the member forces of a response spectrum's modes can be worked out.</summary>
    internal bool HasEndForcesOfModes(string loadCase) => (Parts(loadCase)?.Modal ?? HistoryOf(loadCase)?.Modal) is { } modal && StartOf(modal) is not null && (!_hinged || modal.From.Length == 0) && (HistoryOf(loadCase) is not { } h || OwnMassKnown(h) && LoadsKnown(ShellCorners, h));

    /// <summary>
    /// A response spectrum as sums of its modes: each part has a factor for every mode, and a result is found from the same result of
    /// each part. The parts of one group are put together by the root of the sum of their squares (or, with <paramref name="Add"/>, by
    /// adding their sizes), and so are the groups, one to a direction (with <paramref name="AddWays"/>, their sizes are added).
    /// </summary>
    internal sealed record Shares(RunCase Modal, bool Add, bool AddWays, List<List<double[]>> Groups, List<double[]> Ways)
    {
        /// <summary>Each mode's damping, and the function's value at each mode for each of the case's loads, in the file's units of length.</summary>
        public double[] Damping { get; init; } = [];
        public double[] Eigenvalues { get; init; } = [];
        public List<double[]> Answers { get; init; } = [];
    }

    private readonly Dictionary<string, Shares?> _shares = new(StringComparer.Ordinal);

    private Shares? Parts(string loadCase)
    {
        lock (_lock)
        {
            if (!_spectra.TryGetValue(loadCase, out var s)) return null;
            if (!_shares.TryGetValue(loadCase, out var had)) _shares[loadCase] = had = SharesOf(_y, s);
            return had;
        }
    }

    internal static Shares? SharesOf(RunResults y, Spectrum s)
    {
        if (y.Case(s.Modal) is not { HasResults: true, Kind: RunCaseKind.Modal } modal) return null;
        // Ritz vectors have been held against SAP2000's own numbers only // SAP2000 itself
        var sap = IsSap(y.BasePath + ".LOG");
        List<(double Eigenvalue, double[] Factor)> modes;
        if (y.GetModal(modal) is { FromProgram: true } own) modes = [.. own.Modes.Select(m => (m.Eigenvalue, m.Factor))];
        else if (sap && y.GetParticipation(modal) is { } p) modes = [.. p.Eigenvalues.Select((e, k) => (e, p.Factor.Select(f => f[k]).ToArray()))];
        else return null;
        if (Size(y.Units.Length, Lengths) is not { } metres) return null;
        if (modes.Count != modal.Steps || modes.Any(m => !(m.Eigenvalue > 0))) return null;
        var n = modes.Count;
        // each mode's damping: the case's own and what the links' dampers add (RS2N, 2027-01-01)
        double[] damping = [.. Enumerable.Repeat(s.Damping, n)];
        if (s.Damped)
        {
            if (y.AddedDamping(modal) is not { } added || added.All(z => z == 0)) return null;
            for (var m = 0; m < n; m++) damping[m] += added[m];
        }
        // a mode with more damping than the function is made for is given less of it, by Newmark and Hall's rule as the program has it; one without any, or with next to
        // none, takes the function as it is (RS22 and RS24, SAP2000 26.3, each of 24 modes: so up to 1.9E-5, and by the rule from 5.0E-5 on; ETABS 23.2 has the same, RX8 of 2027-01-01: cases of 0, 0.02, 0.05 and 0.08 on functions of 0.02 and 0.05)
        double Less(int m, double of) => damping[m] < 3e-5 || Math.Abs(damping[m] - of) < 1e-12 ? 1 : (2.31 - 0.41 * Math.Log(100 * damping[m])) / (2.31 - 0.41 * Math.Log(100 * of));
        var answers = new List<double[]>();
        // how much each mode answers with in each direction
        var ways = new List<double[]>();
        foreach (var (direction, function, factor, angle) in s.Loads)
        {
            if (y.FunctionPoints(function) is not { Times.Length: > 0 } points) return null;
            double cos = Math.Cos(angle * Math.PI / 180), sin = Math.Sin(angle * Math.PI / 180);
            answers.Add([.. modes.Select((m, k) => At(points.Times, points.Values, 2 * Math.PI / Math.Sqrt(m.Eigenvalue)) * factor / metres * Less(k, ways.Count < s.Made.Count ? s.Made[ways.Count] : s.Damping))]);
            ways.Add([.. modes.Select((m, k) =>
            {
                var part = direction switch { 0 => cos * m.Factor[0] + sin * m.Factor[1], 1 => cos * m.Factor[1] - sin * m.Factor[0], _ => m.Factor[2] };
                return answers[^1][k] * part / m.Eigenvalue;
            })]);
        }
        List<List<double[]>> groups;
        if (s.Modes != "CQC") groups = [.. ways.Select(a => a.Select((x, k) => { var one = new double[n]; one[k] = x; return one; }).Where(p => p.Any(x => x != 0)).ToList())];
        else
        {
            var w = modes.Select(m => Math.Sqrt(m.Eigenvalue)).ToArray();
            double Tie(int i, int j) { double r = w[j] / w[i], a = damping[i], b = damping[j], u = 1 - r * r; return i == j || a * b == 0 && u == 0 ? 1 : 8 * Math.Sqrt(a * b) * (a + r * b) * r * Math.Sqrt(r) / (u * u + 4 * a * b * r * (1 + r * r) + 4 * (a * a + b * b) * r * r); }
            // the directions put together by their squares too are one sum
            var sums = s.Ways == "SRSS" ? [ways] : ways.Select(a => new List<double[]> { a }).ToList();
            groups = [.. sums.Select(of => Roots(n, (i, j) => of.Sum(a => a[i] * a[j]) * Tie(i, j)))];
        }
        return new(modal, s.Modes == "ABS", s.Ways == "ABS", groups, ways) { Damping = damping, Answers = answers, Eigenvalues = [.. modes.Select(m => m.Eigenvalue)] };
    }

    /// <summary>A sum of products of the modes as a sum of squares (Cholesky): each square's factor of every mode.</summary>
    private static List<double[]> Roots(int n, Func<int, int, double> of)
    {
        var made = new List<double[]>();
        var whole = new double[n];
        for (var i = 0; i < n; i++) whole[i] = of(i, i);
        for (var k = 0; k < n; k++)
        {
            var left = whole[k] - made.Sum(p => p[k] * p[k]);
            if (left <= 1e-14 * whole[k]) continue; // a mode like one before it adds nothing of its own
            var root = Math.Sqrt(left);
            var part = new double[n];
            part[k] = root;
            for (var i = k + 1; i < n; i++) part[i] = (of(k, i) - made.Sum(p => p[k] * p[i])) / root;
            made.Add(part);
        }
        return made;
    }

    /// <summary>A function's value: in a straight line between its points, and that of the last (or first) one beyond them.</summary>
    private static double At(double[] times, double[] values, double t)
    {
        if (t <= times[0]) return values[0];
        for (var i = 1; i < times.Length; i++) if (t <= times[i]) return values[i - 1] + (values[i] - values[i - 1]) * (t - times[i - 1]) / (times[i] - times[i - 1]);
        return values[^1];
    }

    /// <summary>The joints' movements (or reactions) of one part: those of the modes, each with its factor.</summary>
    private double[][] Shape(string call, RunCase modal, double[] of) => Shape(m => Joints(call, modal, m), of);

    internal static double[][] Shape(Func<int, double[][]> mode, double[] of)
    {
        double[][]? sum = null;
        for (var m = 0; m < of.Length; m++)
        {
            if (of[m] == 0) continue;
            var one = mode(m);
            var f = of[m];
            if (sum is null) { sum = one; foreach (var j in sum) for (var k = 0; k < j.Length; k++) j[k] *= f; continue; }
            var into = sum;
            Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(0, into.Length), r => { for (var j = r.Item1; j < r.Item2; j++) { var a = into[j]; var b = one[j]; for (var k = 0; k < a.Length; k++) a[k] += f * b[k]; } });
        }
        return sum ?? mode(0).Select(j => new double[j.Length]).ToArray();
    }

    /// <summary>
    /// A response spectrum's largest values, from the same values of each of its parts: <paramref name="each"/> gives a part's from the
    /// joints' movements, a column at a time.
    /// </summary>
    internal static double[][] Together(Shares s, Func<double[], double[][]> each)
    {
        double[][]? all = null;
        foreach (var group in s.Groups)
        {
            double[][]? sum = null;
            foreach (var part in group)
            {
                var v = each(part);
                sum ??= [.. v.Select(c => new double[c.Length])];
                var into = sum;
                Parallel.For(0, v.Length, k => { double[] a = into[k], b = v[k]; for (var i = 0; i < b.Length; i++) a[i] += s.Add ? Math.Abs(b[i]) : b[i] * b[i]; });
            }
            if (sum is null) continue;
            if (s.Groups.Count == 1) { all = sum; if (!s.Add) Each(all, Math.Sqrt); return all; }
            // the group's own value, or its square for the root over the directions
            if (s.AddWays) { if (!s.Add) Each(sum, Math.Sqrt); } else if (s.Add) Each(sum, x => x * x);
            if (all is null) all = sum; else for (var k = 0; k < all.Length; k++) for (var i = 0; i < all[k].Length; i++) all[k][i] += sum[k][i];
        }
        all ??= each(new double[s.Modal.Steps]);
        if (!s.AddWays) Each(all, Math.Sqrt);
        return all;

        static void Each(double[][] v, Func<double, double> f) => Parallel.For(0, v.Length, k => { for (var i = 0; i < v[k].Length; i++) v[k][i] = f(v[k][i]); });
    }

    /// <summary>
    /// A response spectrum's largest values of what is summed from the forces some elements put on their joints (<see cref="EndForces"/>): a pier's,
    /// a story's, a section cut's. <paramref name="of"/> gives the sums of one part of it, a column at a time.
    /// </summary>
    internal double[][] SpectrumSums(string loadCase, IReadOnlyList<int> frames, IReadOnlyList<int> shells, Func<double[]?[], double[][]> of, bool inside = false)
    {
        var s = Parts(loadCase) ?? throw new IOException($"{loadCase} could not be worked out from its modes");
        return Together(s, part => of(EndForces(s.Modal, Shape("JointDispl", s.Modal, part), new double[_m.Patterns.Count], frames, shells, inside: inside, pushed: Pushed(s.Modal, frames, part))));
    }

    /// <summary>A response spectrum's largest values of what is worked out from the joints' movements alone (a solid's stresses).</summary>
    internal double[][] SpectrumOf(string loadCase, Func<double[][], double[][]> of)
    {
        var s = Parts(loadCase) ?? throw new IOException($"{loadCase} could not be worked out from its modes");
        return Together(s, part => of(Shape("JointDispl", s.Modal, part)));
    }

    /// <summary>The same of a time history, at every step: each mode's is worked out once.</summary>
    internal IEnumerable<double[][]> HistoryOf(string loadCase, Func<double[][], double[][]> of)
    {
        var h = HistoryOf(loadCase) ?? throw new IOException($"{loadCase} could not be worked out from its modes");
        var modes = Enumerable.Range(0, h.Of.Length).Select(m => of(Joints("JointDispl", h.Modal, m))).ToArray();
        return Enumerable.Range(0, h.Steps).Select(s => modes[0].Select((c, k) =>
        {
            var sum = new double[c.Length];
            for (var m = 0; m < modes.Length; m++) { var f = h.Of[m][s]; for (var i = 0; i < sum.Length; i++) sum[i] += f * modes[m][k][i]; }
            return sum;
        }).ToArray());
    }

    /// <summary>The joints' movements of a load case's step or mode, in the file's units, and how much of each load pattern it has; null when its loads are not known.</summary>
    internal (double[][] U, double[] Factors)? Moved(string loadCase, int step)
    {
        if (_y.Case(loadCase) is not { } c) return null;
        try { return (c.Kind == RunCaseKind.Modal ? new double[_m.Patterns.Count] : Factors(loadCase, c, step)) is { } f ? (Joints("JointDispl", c, step), f) : null; }
        finally { lock (_lock) _y.Dispose(); }
    }

    /// <summary>
    /// The largest of each value field when no mode takes from another. Modes of one period take each other away, so what is left
    /// of large ones is no more exact than they are (RS2N: seven modes of 0.1948 s, whose shells' forces all but vanish).
    /// </summary>
    private Dictionary<string, double> Sizes(string call, string loadCase)
    {
        var s = Parts(loadCase)!;
        var l = LayoutOf(call);
        var (worked, names) = Fields[call];
        var sum = new double[worked][];
        for (var m = 0; m < s.Modal.Steps; m++)
        {
            var size = s.Ways.Sum(w => Math.Abs(w[m]));
            if (size == 0) continue;
            var v = Work(call, loadCase, s.Modal, m, l, worked, worked);
            for (var k = 0; k < worked; k++) { sum[k] ??= new double[v[k].Length]; for (var i = 0; i < v[k].Length; i++) sum[k][i] += size * Math.Abs(v[k][i]); }
        }
        return Enumerable.Range(0, worked).ToDictionary(k => names[k], k => sum[k] is { Length: > 0 } a ? a.Max() : 0, StringComparer.Ordinal);
    }

    private double[][] SpectrumOf(string call, string loadCase, Layout l, int worked, int fields)
    {
        var s = Parts(loadCase) ?? throw new IOException($"{loadCase} could not be worked out from its modes");
        return Together(s, part => Work(call, loadCase, s.Modal, 0, l, worked, fields, Shape(call, s.Modal, part)));
    }
}
