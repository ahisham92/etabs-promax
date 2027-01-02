using System.Globalization;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// The frame stresses of a large SAP2000 model, made from the frame forces already read as numbers. SAP2000 took 14 s a load
/// case for them, 3.8 million rows for the 46 of a large model, and the Run's time ended after 12 (Ahmed 2026-12-31: "Find a way
/// ... don't push to me your gaps"). SAP2000's own rows show what they are: at each stress point of a section, S11, S12 and S13
/// are a fixed sum of the six forces there. Those sums are learnt from the rows SAP2000 gives for a load case or two and are the
/// same for every other: on that model all 81,652 rows of a load case they were not learnt from, to 3E-11 of the largest. The largest and
/// smallest principal stress, the von Mises stress and which point has the largest follow from the three as in its own rows.
///
/// Every run learns them afresh and sets a load case they were not learnt from against the program, every value of it, or of a large model
/// every value of the members with the largest forces of each section and others among the rest (2027-01-02); one that differs, and the table is read from the program as before. Forces the learnt load cases had none of (a section never
/// twisted) are not guessed: a load case that has them is named instead. A load case with a largest and a smallest value only (a
/// spectrum) is no sum of forces and is read from the program. A combination is built from its load cases' S11, S12 and S13 as every
/// other result's is (<see cref="Combos"/>), and one of each kind is set against the program's own; where it has a largest and a
/// smallest, the program writes no principal and no von Mises stress (0 in its rows of a P-Delta case, 2026-12-31).
/// </summary>
internal static class FrameStresses
{
    private const string StateFile = "frame stresses.json", OwnFolder = "frame stresses", Call = "FrameForce";

    /// <summary>What was made of the run before of the same analysis is made again: a combination the program is asked for whole may have changed since.</summary>
    internal static void Forget(string folder) => File.Delete(Path.Combine(folder, StateFile));
    private static readonly string[] Forces = ["P", "V2", "V3", "T", "M2", "M3"], Stress = ["S11", "S12", "S13"], Worked = ["SMax", "SMin", "SVM"];
    private static readonly string[] Needed = ["Frame", "Station", "OutputCase", "CaseType", "Point", "X2", "X3", .. Stress, .. Worked, "FrameElem", "ElemStation"];
    private static readonly string[] All = [.. Stress, .. Worked];
    /// <summary>How small a part of the forces counts as none.</summary>
    private const double None = 1e-8;
    /// <summary>The most load cases it is learnt from.</summary>
    private const int MostLearnt = 6;
    /// <summary>Up to this many stations in a load case it is asked for whole, and how many members of a section are added to those with the largest forces.</summary>
    internal static int WholeTo { get; set; } = 3000;
    private const int Spread = 20;

    internal static bool Is(string table) => table.Equals(Pack.Stresses, StringComparison.OrdinalIgnoreCase);

    private static CultureInfo Inv => CultureInfo.InvariantCulture;

    /// <summary>A stress point as the program writes it, and whether it gives S12 and S13 there (for a general section it does not).</summary>
    private sealed record Point(string Name, string X2, string X3, bool Shear);

    /// <summary>The frames of one section: its points, the sums (point, stress, force) and the forces they were learnt for.</summary>
    private sealed class Section
    {
        public List<Point> Points = [];
        public double[][][] Sums = [];
        /// <summary>What the forces and the moments are divided by, and the directions among the six that had any.</summary>
        public double Force = 1, Moment = 1;
        public double[][] Known = [];
        /// <summary>The largest stress it was learnt from, and, where the program's table is rounded, the most there was of each
        /// direction and how much a stress may be off for one of it (three times what rounding alone gives).</summary>
        public double Largest;
        public double[] Learnt = [], Doubt = [];

        public double[] Scaled(double[] f) => [f[0] / Force, f[1] / Force, f[2] / Force, f[3] / Moment, f[4] / Moment, f[5] / Moment];

        /// <summary>Whether these forces are of the kinds it was learnt from.</summary>
        public bool Knows(double[] forces)
        {
            var f = Scaled(forces);
            var size = f.Sum(x => x * x);
            if (size == 0) return true;
            // As much of it as it was learnt with is right within the table's digits; more only while that is under half of a stress's fourth digit.
            for (var d = 0; d < Learnt.Length; d++)
                if (Math.Abs(Dot(Known[d], f)) is var on && on > Learnt[d] && on * Doubt[d] > 5e-4 * At(forces).Max(p => p.Max(Math.Abs))) return false;
            if (Known.Length == 6) return true;
            var rest = (double[])f.Clone();
            foreach (var d in Known) { var on = Dot(d, f); for (var k = 0; k < 6; k++) rest[k] -= on * d[k]; }
            return rest.Sum(x => x * x) <= None * None * size;
        }

        /// <summary>The six stresses of each point.</summary>
        public double[][] At(double[] forces)
        {
            var f = Scaled(forces);
            var all = new double[Points.Count][];
            for (var p = 0; p < all.Length; p++)
            {
                double s = Dot(Sums[p][0], f), a = Dot(Sums[p][1], f), b = Dot(Sums[p][2], f);
                // A tendon has one point and no other stress than its own; a general section only S11.
                all[p] = Points.Count == 1 || !Points[p].Shear ? [s, a, b, 0, 0, 0] : Principal(s, a, b);
            }
            return all;
        }
    }

    private static double Dot(double[] a, double[] b) { var s = 0.0; for (var k = 0; k < 6; k++) s += a[k] * b[k]; return s; }

    /// <summary>A place forces are given at: the frame, its element, the stations as numbers, which of the rows there, the step and the forces.</summary>
    private sealed record Row(string Frame, string Element, double Station, double ElementStation, int Nth, string Step, double StepNumber, double[] Forces);

    private static string Key(string element, double station, int nth) => element + "\u0001" + Math.Round(station, 5).ToString("R", Inv) + "\u0001" + nth.ToString(Inv);

    /// <summary>The forces at a station of the program's table: one written a hair apart can be rounded the other way.</summary>
    private static Row? Find(Dictionary<string, Row> of, string key)
    {
        if (of.TryGetValue(key, out var row)) return row;
        var k = key.Split('\u0001');
        foreach (var by in new[] { -1e-5, 1e-5 }) if (of.TryGetValue(Key(k[0], double.Parse(k[1], Inv) + by, int.Parse(k[2], Inv)), out row)) return row;
        return null;
    }

    /// <summary>The frame forces of a load case or combination, a row a station.</summary>
    private static List<Row> Rows(NumericResults.Read read)
    {
        string[]? T(string n) => read.Texts.FirstOrDefault(x => x.Name == n).Values;
        double[]? N(string n) => read.Numbers.FirstOrDefault(x => x.Name == n).Values;
        var (obj, elm, step) = (T("Obj")!, T("Elm")!, T("StepType"));
        var (at, there, number) = (N("ObjSta")!, N("ElmSta")!, N("StepNum"));
        var f = Forces.Select(n => N(n)!).ToArray();
        var nth = new Dictionary<string, int>(StringComparer.Ordinal);
        var rows = new List<Row>(read.Rows);
        for (var i = 0; i < read.Rows; i++)
        {
            var kind = step?[i] is "Mode" or "Max" or "Min" ? step[i] : "";
            var num = kind == "Mode" ? number?[i] ?? 0 : 0;
            var key = kind + num.ToString(Inv) + Key(elm[i], there[i], 0);
            var n = nth[key] = nth.GetValueOrDefault(key) + 1;
            rows.Add(new Row(obj[i], elm[i], at[i], there[i], n, kind, num, f.Select(x => x[i]).ToArray()));
        }
        return rows;
    }

    private static bool Whole(NumericResults.Read r) => r.Texts.Any(t => t.Name == "Obj") && r.Texts.Any(t => t.Name == "Elm") && ((string[])["ObjSta", "ElmSta", .. Forces]).All(n => r.Numbers.Any(x => x.Name == n));

    /// <summary>Whether a load case has one value a station: no mode, and no largest and smallest.</summary>
    private static bool Single(NumericResults.Read r) => r.Texts.FirstOrDefault(t => t.Name == "StepType").Values?.Any(v => v is "Mode" or "Max" or "Min" or "Step By Step") != true;

    private static int Field(IReadOnlyList<string> fields, string name)
    {
        for (var i = 0; i < fields.Count; i++) if (fields[i].Replace(" ", "", StringComparison.Ordinal).Equals(name, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    /// <summary>
    /// How finely the program writes its stresses. SAP2000 gives every digit of some models' and rounds others': on S1 to two decimals, and
    /// those under 0.1 to four digits (-80.7 where the forces give -80.697964), so none of its 879,030 rows was taken as the same (Ahmed's
    /// PC, 2027-01-01). The digits are seen in the table itself: the most decimals among its values of each size.
    /// </summary>
    internal sealed class Digits
    {
        private const int Enough = 50, Most = 8;
        private readonly Dictionary<int, (int Count, int Decimals)> _of = [];
        private int _digits;

        /// <summary>Whether no value has more than eight digits, which a table written in full never keeps to.</summary>
        public bool Rounded => _digits <= Most && _of.Values.Any(v => v.Count >= Enough);

        public void See(TableData table)
        {
            foreach (var s in Stress)
            {
                var at = Field(table.Fields, s);
                foreach (var r in table.Rows) See(r[at]);
            }
        }

        private void See(string text)
        {
            if (Number(text) is var v && v == 0) return;
            var e = text.IndexOfAny(['E', 'e']);
            var head = e < 0 ? text : text[..e];
            var dot = head.IndexOf('.', StringComparison.Ordinal);
            var figures = new string(head.Where(char.IsAsciiDigit).ToArray()).TrimStart('0');
            _digits = Math.Max(_digits, (dot < 0 ? figures.TrimEnd('0') : figures).Length);
            var decimals = (dot < 0 ? 0 : head.Length - dot - 1) - (e < 0 ? 0 : int.Parse(text.AsSpan(e + 1), NumberStyles.Integer, Inv));
            var had = _of.GetValueOrDefault(Size(v), (0, int.MinValue));
            _of[Size(v)] = (had.Item1 + 1, Math.Max(had.Item2, decimals));
        }

        private static int Size(double v) => (int)Math.Floor(Math.Log10(Math.Abs(v)));

        /// <summary>One of the last digit of a value of this size; by the next smaller size where the table has too few of its own.</summary>
        public double Unit(double v)
        {
            if (v == 0) return 0;
            var at = _of.Where(x => x.Key <= Size(v) && x.Value.Count >= Enough).OrderByDescending(x => x.Key).Select(x => (int?)x.Value.Decimals).FirstOrDefault();
            return at is { } d ? Math.Pow(10, -d) : 0;
        }

        /// <summary>How far a value made from the forces may be from the one written: half of its last digit, and 1E-4 of the largest stress, as the sums are learnt from rounded values too.</summary>
        public double Slack(double written, double largest) => Rounded ? Unit(written) / 2 + 1e-4 * largest : 0;
    }

    private static double Number(string v) => double.TryParse(v, NumberStyles.Float, Inv, out var d) ? d : 0;

    /// <summary>
    /// Learns the stresses from the program and checks them, for a run that kept the table for later. When they are the program's own
    /// they are shown from the results folder; if not, the table goes back to those the program is still to be asked for. What was found, in words.
    /// </summary>
    internal static List<string> Make(ICsiLink link, JsonObject content, string folder, IReadOnlySet<string> calls, Action<string>? say = null, IReadOnlyDictionary<string, Combos.Def>? defs = null)
    {
        var said = new List<string>();
        if (content["manifest"] is not JsonObject manifest || manifest["deferred"] is not JsonArray later || later.FirstOrDefault(n => Is(n?.ToString() ?? "")) is not { } held) return said;
        var name = held.ToString();
        string? why = null;
        try
        {
            if (!calls.Contains(Call) || NumericResults.Index(folder) is not { } index) why = "the frame forces were not read by numbers";
            else if (!Serves(folder, index.Stamp, name)) why = Learn(link, content, folder, index.Stamp, index.Cases, name, said, say, defs);
        }
        // Whatever goes wrong here, the table is then read from the program, and the checks after it are made.
        catch (Exception ex) when (ex is not OutOfMemoryException) { why = ex.Message; }
        if (why is null) return said;
        said.Add($"{name} is read from {link.Program.Name} a load case at a time: {why}.");
        later.Remove(held);
        if (manifest["left_out_for_time"] is not JsonArray cut) manifest["left_out_for_time"] = cut = [];
        cut.Add((JsonNode)name);
        return said;
    }

    private static string? Learn(ICsiLink link, JsonObject content, string folder, string stamp, List<string> cases, string name, List<string> said, Action<string>? say, IReadOnlyDictionary<string, Combos.Def>? defs)
    {
        var key = link.Tables().FirstOrDefault(t => Is(t.Name))?.Key ?? name;
        // The forces of every load case of one value a station, held together only as long as they are looked through.
        var single = new List<int>();
        var others = new List<int>();
        for (var i = 0; i < cases.Count; i++)
        {
            if (!NumericResults.Have(folder, Call, i)) continue;
            var read = NumericResults.Load(folder, Call, i);
            if (!Whole(read)) return "the frame forces are not in the form known";
            if (read.Rows == 0) continue;
            if (Single(read)) single.Add(i); else if (read.Texts.First(t => t.Name == "StepType").Values.Any(v => v is "Max" or "Min")) others.Add(i);
        }
        if (single.Count < 2) return "no two load cases to learn it from and check it on";
        List<Row> Of(int i) => Rows(NumericResults.Load(folder, Call, i));
        // Its section's name by the frame's; a tendon is no frame of the model's list, and is learnt on its own.
        var sections = link.Frames().GroupBy(f => f.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Section, StringComparer.Ordinal);
        string SectionOf(string frame) => sections.TryGetValue(frame, out var s) ? "s\u0001" + s : "f\u0001" + frame;

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var learnt = new List<int>();
        var fields = new List<string>();
        var points = new Dictionary<string, List<Point>>(StringComparer.Ordinal);
        var samples = new Dictionary<string, List<(double[] Forces, double[][] Stresses)>>(StringComparer.Ordinal);
        var made = new Dictionary<string, Section>(StringComparer.Ordinal);
        var digits = new Digits();
        double Largest(string frame) => made.GetValueOrDefault(SectionOf(frame))?.Largest ?? 0;
        // The load case with the most kinds of force first: the largest smallest of its six, each against the largest of them all.
        var sizes = single.Select(i => (Case: i, Size: Forces.Select(f => NumericResults.Load(folder, Call, i).Numbers.First(n => n.Name == f).Values.Max(Math.Abs)).ToArray())).ToList();
        var top = Enumerable.Range(0, 6).Select(k => sizes.Max(s => s.Size[k])).ToArray();
        var next = sizes.OrderByDescending(s => Enumerable.Range(0, 6).Where(k => top[k] > 0).Select(k => s.Size[k] / top[k]).DefaultIfEmpty(0).Min()).First().Case;
        var combinations = defs is null ? [] : Combos.Whole(defs); // kept beside the load cases, and asked for as what they are
        single.RemoveAll(i => combinations.Contains(cases[i]));
        if (single.Count < 2) return "no two load cases to learn it from and check it on";
        // Of a large model a fair part of the members is asked for: whole load cases took 97 of the 215 s after S1's analysis (2027-01-02).
        var partly = NumericResults.Load(folder, Call, next).Rows > WholeTo && Of(next).All(r => sections.ContainsKey(r.Frame));
        var asked = new Dictionary<int, HashSet<string>>();
        (TableData Table, HashSet<string>? Of) Ask(string loadCase, bool combo, HashSet<string>? some = null)
        {
            say?.Invoke($"Reading {name} for {loadCase}, to work out the others from the frame forces");
            List<string> c = combo ? [] : [loadCase], k = combo ? [loadCase] : [];
            if (partly && some is { Count: > 0 })
            {
                // Rows of a frame that was not asked for: the program gave them all, and all are used.
                if (link.ReadTableOf(key, c, k, some) is { Rows.Count: > 0 } part) return (part, Field(part.Fields, "Frame") is >= 0 and var f && part.Rows.All(r => some.Contains(r[f])) ? some : null);
                partly = false;
            }
            return (link.ReadTable(key, c, k), null);
        }
        // The members to ask for: of each section those with the most of each force in these load cases, and others spread evenly among the rest.
        HashSet<string>? Some(IEnumerable<int> of, HashSet<string>? not = null)
        {
            if (!partly) return null;
            var rows = of.SelectMany(Of).Where(r => not?.Contains(r.Frame) != true).GroupBy(r => SectionOf(r.Frame), StringComparer.Ordinal);
            var some = new HashSet<string>(StringComparer.Ordinal);
            foreach (var s in rows)
            {
                var frames = s.GroupBy(r => r.Frame, StringComparer.Ordinal).Select(g => (Frame: g.Key, Most: Enumerable.Range(0, 6).Select(k => g.Max(r => Math.Abs(r.Forces[k]))).ToArray())).ToList();
                for (var k = 0; k < 6; k++) some.UnionWith(frames.OrderByDescending(f => f.Most[k]).Take(5).Select(f => f.Frame));
                for (var n = 0; n < Spread; n++) some.Add(frames[(int)((n + 0.5) * frames.Count / Spread)].Frame);
            }
            return some;
        }
        // Those of a load case already learnt from that have a force none of the members asked for had: five of each section.
        HashSet<string> Strange(int i) => Of(i).Where(r => made.TryGetValue(SectionOf(r.Frame), out var s) && !s.Knows(r.Forces)).Select(r => r.Frame).Distinct(StringComparer.Ordinal)
            .GroupBy(SectionOf, StringComparer.Ordinal).SelectMany(g => g.Take(5)).ToHashSet(StringComparer.Ordinal);
        TableData? last = null;
        HashSet<string>? lastOf = null;
        for (var times = 1; ; times++)
        {
            var (theirs, part) = Ask(cases[next], false, learnt.Contains(next) ? Strange(next) : Some([next]));
            (last, lastOf) = (theirs, part);
            if (part is null) asked.Remove(next); else if (!asked.TryGetValue(next, out var had)) asked[next] = part; else had.UnionWith(part);
            if (theirs.Rows.Count == 0) return $"it gave no rows for {cases[next]}";
            if (Needed.FirstOrDefault(f => Field(theirs.Fields, f) < 0) is { } missing) return $"its fields are not the ones known (no {missing})";
            if (fields.Count == 0) fields.AddRange(theirs.Fields);
            if (Take(theirs, Of(next), SectionOf, points, samples) is { } not) return not;
            digits.See(theirs);
            if (!learnt.Contains(next)) learnt.Add(next);
            made.Clear();
            foreach (var (s, rows) in samples) made[s] = Fit(points[s], rows, digits);
            // The load case with the most stations of a force not learnt yet, while there is one and time for it.
            var (most, best) = (0, -1);
            foreach (var i in single.Where(i => !learnt.Contains(i) || asked.TryGetValue(i, out var had) && !Strange(i).IsSubsetOf(had))) if (Of(i).Count(r => made.TryGetValue(SectionOf(r.Frame), out var s) && !s.Knows(r.Forces)) is var n && n > most) (most, best) = (n, i);
            if (best < 0 || (learnt.Contains(best) ? times >= 2 * MostLearnt : learnt.Count >= MostLearnt) || watch.Elapsed > ResultsCheck.SlowMost) break;
            next = best;
        }
        // One it was not learnt from, every value of it: the one with the largest forces of those it can be made for.
        var check = sizes.Where(s => !learnt.Contains(s.Case)).OrderByDescending(s => Enumerable.Range(0, 6).Sum(k => top[k] > 0 ? s.Size[k] / top[k] : 0))
            .Select(s => s.Case).Cast<int?>().FirstOrDefault(i => Of(i!.Value).All(r => !made.TryGetValue(SectionOf(r.Frame), out var s) || s.Knows(r.Forces)));
        // Every load case was needed to learn it (five load cases on a real model, each with a force of its own, 2027-01-01): all of them were
        // then read, and reading them once more gives nothing new. What was learnt is set against every station of each instead, far more of
        // them than the forces of a section, so a section that is no fixed sum still shows; the last load case is compared whole.
        var every = check is null;
        if (every && single.Except(learnt).Any()) return "no load case is left to check it on";
        var proof = check ?? learnt[^1];
        if (every && Alike(made, samples, digits) is { } apartAt) return $"what the frame forces give is not the same for the load cases it was learnt from ({apartAt})";
        // Learnt from every load case, but not from every member: then other members of the last one.
        var rest = every && asked.TryGetValue(proof, out var hadOf) ? Some([proof], hadOf) : null;
        var (own, ownOf) = every && rest is not { Count: > 0 } ? (last!, lastOf) : Ask(cases[proof], false, rest ?? Some([proof]));
        if (Differs(own, Only(Stresses(Of(proof), f => made.GetValueOrDefault(SectionOf(f))), ownOf), digits, Largest) is { } off) return $"what the frame forces give is not the same for {cases[proof]} ({off})";
        if (every) said.Add($"{name}, made from the frame forces, is {link.Program.Name}'s own: learnt from every load case ({string.Join(", ", learnt.Select(i => cases[i]))}) and the same at each of their stations{(ownOf is null ? "" : $", and on {Checked(ownOf)}")}.");
        else said.Add($"{name}, made from the frame forces, is {link.Program.Name}'s own: learnt from {string.Join(", ", learnt.Select(i => cases[i]))}, checked on {Checked(ownOf)} of {cases[proof]} ({own.Rows.Count:N0} rows).");

        // Those that are no sum: the program's own rows, as many as there is time for.
        var kept = new JsonArray();
        var left = new List<string>();
        var (silent, stopped) = ("no time left", false);
        watch.Restart();
        foreach (var i in others)
        {
            if (stopped || watch.Elapsed > ResultsCheck.SlowMost) { left.Add(cases[i]); continue; }
            try
            {
                var rows = Ask(cases[i], combinations.Contains(cases[i])).Table; // shown as they are, so all of them
                Directory.CreateDirectory(Path.Combine(folder, OwnFolder));
                File.WriteAllLines(OwnFile(folder, i), rows.Rows.Prepend(rows.Fields.ToArray()).Select(r => string.Join('\t', r)));
                kept.Add(i);
            }
            catch (EtabsException ex) { (silent, stopped) = (ex.Message, true); left.Add(cases[i]); }
        }
        if (left.Count > 0) said.Add($"Not read: {name} for {string.Join(", ", left.Take(8))}{(left.Count > 8 ? $" and {left.Count - 8} more" : "")} ({silent}).");

        // A combination of each kind the model has, once: the one with the fewest load cases in it that has more than one.
        var kinds = new JsonObject();
        foreach (var kind in (defs?.Values.Select(d => d.Type).Distinct() ?? []).Order(StringComparer.Ordinal).ToList())
        {
            if (stopped) { said.Add($"{name} of the combinations ({kind}) is not proven: {link.Program.Name} stopped answering."); continue; }
            var could = defs!.Values.Where(d => d.Type == kind).Select(d => (Def: d, Parts: Leaves(d.Name, defs))).Where(d => d.Parts.Count > 0).OrderBy(d => d.Parts.Count > 1 ? d.Parts.Count : int.MaxValue).Take(20);
            string? why = null;
            var done = false;
            foreach (var (def, leaves) in could)
            {
                List<Stressed> rows;
                try { rows = Combination(def.Name, defs, c => Stresses(folder, cases, kept.Select(k => k!.GetValue<int>()).ToHashSet(), c, f => made.GetValueOrDefault(SectionOf(f)))); }
                catch (Combos.NotBuilt ex) { why = ex.Message; continue; }
                TableData given; HashSet<string>? of;
                try { (given, of) = Ask(def.Name, true, Some(leaves.Select(l => cases.IndexOf(l)).Where(single.Contains).Take(3))); }
                catch (EtabsException ex) { why = ex.Message; stopped = true; break; }
                if (given.Rows.Count == 0) { why = $"it gave no rows for {def.Name}"; continue; }
                var apart = Differs(given, Only(rows, of), digits, Largest, Factors(def.Name, defs));
                kinds[kind] = apart is null;
                done = true;
                said.Add(apart is null ? $"{name} of the combinations ({kind}) is {link.Program.Name}'s own, checked on {Checked(of)} of {def.Name} ({given.Rows.Count:N0} rows)." : $"{name} of the combinations ({kind}) is not given: {def.Name} is not the same as {link.Program.Name}'s ({apart}).");
                break;
            }
            if (!done) said.Add($"{name} of the combinations ({kind}) is not proven: {why ?? "none could be built"}.");
        }

        static List<Stressed> Only(List<Stressed> rows, HashSet<string>? of) => of is null ? rows : rows.Where(r => of.Contains(r.Frame)).ToList();
        static string Checked(HashSet<string>? of) => of is null ? "every value" : $"every value of {of.Count} members (those with the largest forces of each section and others among the rest)";
        var numbers = made.Keys.Select((s, i) => (s, i)).ToDictionary(x => x.s, x => x.i, StringComparer.Ordinal);
        static JsonArray Of1(IEnumerable<double> v) => new(v.Select(x => (JsonNode)x).ToArray());
        var state = new JsonObject
        {
            ["stamp"] = stamp, ["fields"] = new JsonArray(fields.Select(f => (JsonNode)f).ToArray()), ["checked"] = cases[proof], ["combinations"] = kinds, ["own"] = kept,
            ["case_types"] = new JsonObject(CaseTypes(link, content, cases).Select(t => KeyValuePair.Create(t.Key, (JsonNode?)t.Value))),
            ["sections"] = new JsonArray(made.Values.Select(s => (JsonNode)new JsonObject
            {
                ["force"] = s.Force, ["moment"] = s.Moment, ["learnt"] = Of1(s.Learnt), ["doubt"] = Of1(s.Doubt), ["known"] = new JsonArray(s.Known.Select(k => (JsonNode)Of1(k)).ToArray()),
                ["points"] = new JsonArray(s.Points.Select(p => (JsonNode)new JsonArray(p.Name, p.X2, p.X3, p.Shear)).ToArray()),
                ["sums"] = new JsonArray(s.Sums.Select(p => (JsonNode)new JsonArray(p.Select(c => (JsonNode)Of1(c)).ToArray())).ToArray()),
            }).ToArray()),
            ["frames"] = new JsonObject(Of(proof).Select(r => r.Frame).Distinct(StringComparer.Ordinal).Where(f => numbers.ContainsKey(SectionOf(f))).Select(f => KeyValuePair.Create(f, (JsonNode?)numbers[SectionOf(f)]))),
        };
        File.WriteAllText(Path.Combine(folder, StateFile), state.ToJsonString());
        return null;
    }

    /// <summary>What the program calls each load case's kind in its tables ("LinStatic"), from a table of the run that has it.</summary>
    private static Dictionary<string, string> CaseTypes(ICsiLink link, JsonObject content, List<string> cases)
    {
        var types = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var table in (content["tables"] as JsonObject ?? []).Select(t => t.Value).OfType<JsonObject>())
        {
            var fields = (table["fields"] as JsonArray ?? []).Select(f => f?.ToString() ?? "").ToList();
            int c = Field(fields, "OutputCase"), t = Field(fields, "CaseType");
            if (c < 0 || t < 0) continue;
            foreach (var r in (table["rows"] as JsonArray ?? []).OfType<JsonArray>()) if (r.Count > Math.Max(c, t)) types.TryAdd(r[c]?.ToString() ?? "", r[t]?.ToString() ?? "");
            if (cases.All(types.ContainsKey)) break;
        }
        return types;
    }

    /// <summary>Puts the program's rows of one load case with the forces at the same stations. Null, or why it cannot be.</summary>
    private static string? Take(TableData theirs, List<Row> forces, Func<string, string> sectionOf, Dictionary<string, List<Point>> points, Dictionary<string, List<(double[] Forces, double[][] Stresses)>> samples)
    {
        var at = Needed.ToDictionary(f => f, f => Field(theirs.Fields, f));
        var of = forces.ToDictionary(r => Key(r.Element, r.ElementStation, r.Nth));
        foreach (var g in Stations(theirs, at))
        {
            if (Find(of, g.Key) is not { } row) return $"it has a station of frame {g.Rows[0][at["Frame"]]} the forces do not";
            var section = sectionOf(row.Frame);
            var mine = g.Rows.Select(r => new Point(r[at["Point"]], r[at["X2"]], r[at["X3"]], r[at["S12"]].Length > 0)).ToList();
            if (!points.TryGetValue(section, out var had)) points[section] = mine;
            else if (!had.SequenceEqual(mine)) return $"the stress points of frame {row.Frame} are not those of the others of its section";
            if (!samples.TryGetValue(section, out var list)) samples[section] = list = [];
            list.Add((row.Forces, g.Rows.Select(r => Stress.Select(s => Number(r[at[s]])).ToArray()).ToArray()));
        }
        return null;
    }

    /// <summary>The program's rows by station: a run of rows with points of their own; a second set of the same points at a station is the other side of it.</summary>
    private static IEnumerable<(string Key, List<string[]> Rows)> Stations(TableData t, Dictionary<string, int> at)
    {
        var nth = new Dictionary<string, int>(StringComparer.Ordinal);
        var now = new List<string[]>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var key = "";
        foreach (var r in t.Rows)
        {
            var here = Key(r[at["FrameElem"]], Number(r[at["ElemStation"]]), 0);
            if (now.Count > 0 && (here != key || seen.Contains(r[at["Point"]]))) { yield return (Named(), now); now = []; seen.Clear(); }
            key = here;
            now.Add(r);
            seen.Add(r[at["Point"]]);
        }
        if (now.Count > 0) yield return (Named(), now);
        string Named() { var n = nth[key] = nth.GetValueOrDefault(key) + 1; return key[..^1] + n.ToString(Inv); }
    }

    /// <summary>The sums that give the stresses from the forces, by least squares over every station (the singular values say which forces there were).</summary>
    private static Section Fit(List<Point> points, List<(double[] Forces, double[][] Stresses)> rows, Digits digits)
    {
        var s = new Section { Points = points, Largest = rows.Max(r => r.Stresses.Max(p => p.Max(Math.Abs))) };
        s.Force = rows.Max(r => Math.Max(Math.Abs(r.Forces[0]), Math.Max(Math.Abs(r.Forces[1]), Math.Abs(r.Forces[2])))) is var f && f > 0 ? f : 1;
        s.Moment = rows.Max(r => Math.Max(Math.Abs(r.Forces[3]), Math.Max(Math.Abs(r.Forces[4]), Math.Abs(r.Forces[5])))) is var m && m > 0 ? m : 1;
        // One-sided Jacobi: the columns of the forces are turned until each is square to the others.
        var u = new double[6][];
        var v = new double[6][];
        var scaled = rows.Select(r => s.Scaled(r.Forces)).ToArray();
        for (var k = 0; k < 6; k++) { u[k] = scaled.Select(r => r[k]).ToArray(); v[k] = new double[6]; v[k][k] = 1; }
        for (var round = 0; round < 60; round++)
        {
            var turned = false;
            for (var p = 0; p < 5; p++)
                for (var q = p + 1; q < 6; q++)
                {
                    double a = 0, b = 0, c = 0;
                    for (var i = 0; i < rows.Count; i++) { a += u[p][i] * u[p][i]; b += u[q][i] * u[q][i]; c += u[p][i] * u[q][i]; }
                    if (c == 0 || Math.Abs(c) <= 1e-15 * Math.Sqrt(a * b)) continue;
                    turned = true;
                    var z = (b - a) / (2 * c);
                    var t = (z >= 0 ? 1 : -1) / (Math.Abs(z) + Math.Sqrt(1 + z * z));
                    var cos = 1 / Math.Sqrt(1 + t * t);
                    var sin = cos * t;
                    for (var i = 0; i < rows.Count; i++) (u[p][i], u[q][i]) = (cos * u[p][i] - sin * u[q][i], sin * u[p][i] + cos * u[q][i]);
                    for (var i = 0; i < 6; i++) (v[p][i], v[q][i]) = (cos * v[p][i] - sin * v[q][i], sin * v[p][i] + cos * v[q][i]);
                }
            if (!turned) break;
        }
        var size = u.Select(c => Math.Sqrt(c.Sum(x => x * x))).ToArray();
        var most = size.Max();
        var known = Enumerable.Range(0, 6).Where(k => size[k] > None * most && size[k] > 0).ToList();
        s.Known = known.Select(k => v[k]).ToArray();
        if (digits.Rounded)
        {
            // Rounded stresses tell little of a force that is small in all of them, and yet each is part of theirs: on S1 a cross beam's -0.0296
            // was the axial force alone (the PC's second try, 2027-01-02). So every force counts, and how sure its part is is kept with it.
            s.Learnt = known.Select(k => u[k].Max(Math.Abs) * (1 + 1e-9)).ToArray();
            s.Doubt = known.Select(k => 1.5 * digits.Unit(s.Largest) / size[k]).ToArray();
        }
        s.Sums = points.Select((_, p) => Enumerable.Range(0, 3).Select(k =>
        {
            var sum = new double[6];
            foreach (var d in known)
            {
                var on = 0.0;
                for (var i = 0; i < rows.Count; i++) on += u[d][i] * rows[i].Stresses[p][k];
                on /= size[d] * size[d];
                for (var j = 0; j < 6; j++) sum[j] += on * v[d][j];
            }
            return sum;
        }).ToArray()).ToArray();
        return s;
    }

    /// <summary>
    /// Null when the sums give back every stress they were learnt from (to 1E-7 of the largest in the section, or to the digits of a rounded table), each from more stations
    /// than it has kinds of force; else what does not.
    /// </summary>
    private static string? Alike(Dictionary<string, Section> made, Dictionary<string, List<(double[] Forces, double[][] Stresses)>> samples, Digits digits)
    {
        foreach (var (key, rows) in samples)
        {
            var s = made[key];
            var frames = key[2..];
            if (rows.Count(r => r.Forces.Any(f => f != 0)) is var loaded && loaded > 0 && loaded <= s.Known.Length) return $"{frames} has too few stations to tell";
            var near = Math.Max(1e-9, 1e-7 * s.Largest);
            var most = 0.0;
            foreach (var (forces, stresses) in rows)
            {
                var at = s.At(forces);
                for (var p = 0; p < at.Length; p++)
                    for (var k = 0; k < 3; k++)
                        if (Math.Abs(at[p][k] - stresses[p][k]) is var by && by <= near + digits.Slack(stresses[p][k], s.Largest)) most = Math.Max(most, by);
                        else return $"{frames}, point {s.Points[p].Name}: {Stress[k]} {stresses[p][k].ToString("G8", Inv)}, made {at[p][k].ToString("G8", Inv)}";
            }
            // A kind of force there was only a trace of (the last digits of a twist no load case has) gives a sum of chance, which a mode
            // that does twist would show as a stress: what is left over, against how much of it there was, says how well it is known.
            if (digits.Rounded) continue; // what is left over is the table's rounding: Fit has looked at it
            var largest = s.Sums.Max(p => p.Max(k => k.Max(Math.Abs)));
            foreach (var d in s.Known)
                if (rows.Max(r => Math.Abs(Dot(d, s.Scaled(r.Forces)))) is var had && most > 1e-5 * largest * had) return $"{frames} has too little of one kind of force to tell";
        }
        return null;
    }

    /// <summary>One stress point's row: where it is, its step, and the six stresses.</summary>
    private sealed record Stressed(string Frame, string Element, double Station, double ElementStation, string Step, double StepNumber, Point Point, double[] Values);

    /// <summary>The rows of a load case or mode from its forces; a frame without a section here has none.</summary>
    private static List<Stressed> Stresses(IEnumerable<Row> forces, Func<string, Section?> sectionOf)
    {
        var rows = new List<Stressed>();
        foreach (var r in forces)
        {
            if (sectionOf(r.Frame) is not { } s) continue;
            if (!s.Knows(r.Forces)) throw new Combos.NotBuilt($"frame {r.Frame} has a kind of force that no load case the run learnt its section from had");
            var made = s.At(r.Forces);
            for (var p = 0; p < made.Length; p++) rows.Add(new Stressed(r.Frame, r.Element, r.Station, r.ElementStation, r.Step, r.StepNumber, s.Points[p], made[p]));
        }
        return rows;
    }

    /// <summary>The rows of a load case: made from its forces, or the program's own where the run read them.</summary>
    private static List<Stressed> Stresses(string folder, List<string> cases, IReadOnlySet<int> own, string loadCase, Func<string, Section?> sectionOf)
    {
        var i = cases.IndexOf(loadCase);
        if (own.Contains(i))
        {
            var lines = File.ReadLines(OwnFile(folder, i)).Select(l => l.Split('\t')).ToList();
            var at = Needed.ToDictionary(f => f, f => Field(lines[0], f));
            int step = Field(lines[0], "StepType"), number = Field(lines[0], "StepNum");
            return lines.Skip(1).Select(r => new Stressed(r[at["Frame"]], r[at["FrameElem"]], Number(r[at["Station"]]), Number(r[at["ElemStation"]]), step < 0 ? "" : r[step], number < 0 ? 0 : Number(r[number]),
                new Point(r[at["Point"]], r[at["X2"]], r[at["X3"]], r[at["S12"]].Length > 0), All.Select(f => Number(r[at[f]])).ToArray())).ToList();
        }
        if (i < 0 || !NumericResults.Have(folder, Call, i)) throw new Combos.NotBuilt($"the frame forces of {loadCase} were not read in the run");
        var forces = Rows(NumericResults.Load(folder, Call, i));
        if (forces.Any(r => r.Step is "Max" or "Min")) throw new Combos.NotBuilt($"{loadCase} has a largest and a smallest value only, and was not read from the program in the run");
        return Stresses(forces, sectionOf);
    }

    /// <summary>The load cases a combination comes down to.</summary>
    private static HashSet<string> Leaves(string combo, IReadOnlyDictionary<string, Combos.Def> defs, int deep = 0)
    {
        var all = new HashSet<string>(StringComparer.Ordinal);
        if (deep < 20 && defs.TryGetValue(combo, out var d)) foreach (var p in d.Parts) if (p.IsCombo) all.UnionWith(Leaves(p.Name, defs, deep + 1)); else all.Add(p.Name);
        return all;
    }

    /// <summary>A combination's factors on its load cases, added without their signs, those of the combinations in it times their own.</summary>
    private static double Factors(string combo, IReadOnlyDictionary<string, Combos.Def> defs, int deep = 0) =>
        deep < 20 && defs.TryGetValue(combo, out var d) ? d.Parts.Sum(p => Math.Abs(p.Factor) * (p.IsCombo ? Factors(p.Name, defs, deep + 1) : 1)) : 0;

    /// <summary>The kinds of combination in a combination, its own and those within it.</summary>
    private static HashSet<string> Kinds(string combo, IReadOnlyDictionary<string, Combos.Def> defs, int deep = 0)
    {
        var all = new HashSet<string>(StringComparer.Ordinal);
        if (deep < 20 && defs.TryGetValue(combo, out var d)) { all.Add(d.Type); foreach (var p in d.Parts) if (p.IsCombo) all.UnionWith(Kinds(p.Name, defs, deep + 1)); }
        return all;
    }

    /// <summary>
    /// The stations of each element as they were first given: the same place written a hair apart is one place. Rounded to five
    /// digits instead, 0.085715 m went one way in a combination and the other in SAP2000's row, and a Run found "not made" (2026-12-31).
    /// </summary>
    private sealed class Spots
    {
        private readonly Dictionary<string, List<double>> _at = new(StringComparer.Ordinal);
        public double Of(string element, double station)
        {
            if (!_at.TryGetValue(element, out var all)) _at[element] = all = [];
            foreach (var s in all) if (Math.Abs(s - station) < 5e-6) return s;
            all.Add(station);
            return station;
        }
    }

    /// <summary>What the stresses are called where the combinations are built: not one of the program's own calls.</summary>
    private const string StressCall = "FrameStress";

    /// <summary>A combination's rows, from the S11, S12 and S13 of its load cases.</summary>
    private static List<Stressed> Combination(string combo, IReadOnlyDictionary<string, Combos.Def> defs, Func<string, List<Stressed>> of)
    {
        var shear = new Dictionary<string, Point>(StringComparer.Ordinal);
        var points = new Dictionary<string, int>(StringComparer.Ordinal);
        var (along, within) = (new Spots(), new Spots());
        string Id(Stressed r) => r.Element + "\u0001" + r.Point.Name;
        var built = Combos.Build(StressCall, combo, defs, c =>
        {
            var rows = of(c);
            if (rows.Any(r => r.Step == "Mode")) throw new Combos.NotBuilt($"{c} is a modal case");
            foreach (var r in rows) { shear.TryAdd(Id(r), r.Point); points[r.Element] = Math.Max(points.GetValueOrDefault(r.Element), int.TryParse(r.Point.Name, out var n) ? n + 1 : 1); }
            var read = new NumericResults.Read { Rows = rows.Count };
            read.Texts.Add(("Obj", rows.Select(r => r.Frame).ToArray()));
            read.Texts.Add(("Elm", rows.Select(r => r.Element).ToArray()));
            read.Texts.Add(("Point", rows.Select(r => r.Point.Name).ToArray()));
            read.Texts.Add(("LoadCase", Enumerable.Repeat(c, rows.Count).ToArray()));
            read.Texts.Add(("StepType", rows.Select(r => r.Step).ToArray()));
            // so that a load case read from the program meets those made here
            read.Numbers.Add(("ObjSta", rows.Select(r => along.Of(r.Element, r.Station)).ToArray()));
            read.Numbers.Add(("ElmSta", rows.Select(r => within.Of(r.Element, r.ElementStation)).ToArray()));
            for (var k = 0; k < 3; k++) { var f = k; read.Numbers.Add((Stress[f], rows.Select(r => r.Values[f]).ToArray())); }
            return read;
        });
        string[] T(string n) => built.Texts.First(t => t.Name == n).Values;
        double[] N(string n) => built.Numbers.First(t => t.Name == n).Values;
        var (obj, elm, point, step, at, there) = (T("Obj"), T("Elm"), T("Point"), built.Texts.FirstOrDefault(t => t.Name == "StepType").Values, N("ObjSta"), N("ElmSta"));
        var v = Stress.Select(N).ToArray();
        // Each point's largest is followed by its smallest: put as the program does, a station's points with their largest and then with their smallest.
        var order = new List<int>(built.Rows);
        if (step?.Any(x => x == "Min") != true) order.AddRange(Enumerable.Range(0, built.Rows));
        else
            for (var i = 0; i < built.Rows;)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                var j = i;
                while (j < built.Rows && elm[j] == elm[i] && there[j] == there[i] && seen.Add(point[j])) j += 2;
                for (var k = i; k < j; k += 2) order.Add(k);
                for (var k = i + 1; k < j; k += 2) order.Add(k);
                i = j;
            }
        return order.Select(i =>
        {
            var p = shear[elm[i] + "\u0001" + point[i]];
            var kind = step?[i] is "Max" or "Min" ? step[i] : "";
            double s = v[0][i], a = v[1][i], b = v[2][i];
            return new Stressed(obj[i], elm[i], at[i], there[i], kind, 0, p, kind.Length > 0 || !p.Shear || points[elm[i]] == 1 ? [s, a, b, 0, 0, 0] : Principal(s, a, b));
        }).ToList();
    }

    private static double[] Principal(double s, double a, double b)
    {
        double t = a * a + b * b, q = Math.Sqrt(s * s / 4 + t);
        return [s, a, b, s / 2 + q, s / 2 - q, Math.Sqrt(s * s + 3 * t)];
    }

    /// <summary>Null when every row of the program's is made, none more, and each value is the same (to 1E-7 of the largest stress in that frame, or to the digits of a rounded table).</summary>
    /// <param name="parts">For a combination, its factors added without their signs: SAP2000 adds the rounded stresses of its load cases (S1's ULT, 1.2 and 1.7 of two
    /// cases: -7.01 and -2.8 gave 22.81 where the stresses in full give 22.80, 2027-01-02), so each part's own rounding is in the sum.</param>
    private static string? Differs(TableData theirs, List<Stressed> mine, Digits digits, Func<string, double> learnt, double parts = 0)
    {
        if (theirs.Rows.Count == 0) return "it gave no rows";
        if (Needed.FirstOrDefault(f => Field(theirs.Fields, f) < 0) is { } missing) return $"no field {missing}";
        if (theirs.Rows.Count != mine.Count) return $"it has {theirs.Rows.Count:N0} rows, {mine.Count:N0} were made";
        var at = Needed.ToDictionary(f => f, f => Field(theirs.Fields, f));
        int step = Field(theirs.Fields, "StepType"), number = Field(theirs.Fields, "StepNum");
        // The first row of a place with the first, the second (the other side of a point load) with the second.
        static Dictionary<string, int> Places(int count, Func<int, string> key)
        {
            var nth = new Dictionary<string, int>(StringComparer.Ordinal);
            var of = new Dictionary<string, int>(count, StringComparer.Ordinal);
            for (var i = 0; i < count; i++) { var k = key(i); of[k + "\u0001" + (nth[k] = nth.GetValueOrDefault(k) + 1)] = i; }
            return of;
        }
        var spots = new Spots();
        string Where(string element, double station, string point, string step, double number) =>
            element + "\u0001" + spots.Of(element, station).ToString("R", Inv) + "\u0001" + point + "\u0001" + (step is "Max" or "Min" or "Mode" ? step : "") + "\u0001" + (step == "Mode" ? number.ToString("G", Inv) : "");
        var a = Places(theirs.Rows.Count, i => theirs.Rows[i] is var r ? Where(r[at["FrameElem"]], Number(r[at["ElemStation"]]), r[at["Point"]], step < 0 ? "" : r[step], number < 0 ? 0 : Number(r[number])) : "");
        var b = Places(mine.Count, i => Where(mine[i].Element, mine[i].ElementStation, mine[i].Point.Name, mine[i].Step, mine[i].StepNumber));
        var largest = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var r in theirs.Rows) largest[r[at["Frame"]]] = Math.Max(largest.GetValueOrDefault(r[at["Frame"]]), Stress.Max(s => Math.Abs(Number(r[at[s]]))));
        foreach (var (k, i) in a)
        {
            var r = theirs.Rows[i];
            var frame = r[at["Frame"]];
            if (!b.TryGetValue(k, out var j) || mine[j].Frame != frame) return $"frame {frame} at {r[at["Station"]]} was not made";
            var (p, v) = (mine[j].Point, mine[j].Values);
            if (Math.Abs(Number(r[at["X2"]]) - Number(p.X2)) > 1e-9 || Math.Abs(Number(r[at["X3"]]) - Number(p.X3)) > 1e-9) return $"frame {frame}: point {p.Name} is not where it was";
            var near = Math.Max(1e-9, 1e-7 * largest[frame]);
            var most = digits.Rounded ? Math.Max(largest[frame], learnt(frame)) : 0;
            // what the three worked out of S11, S12 and S13 can be off by: SVM counts a shear 1.732 times. A load case's too: SAP2000's own are up
            // to 0.009 from what the stresses in full give (frame 1067 of S1: 13.04, in full 13.031), and one such was refused (2027-01-02).
            var added = digits.Rounded ? parts * digits.Slack(most, most) : 0;
            var worked = digits.Rounded ? Math.Max(added, digits.Unit(most) / 2) * Math.Sqrt(3) : 0;
            for (var f = 0; f < 6; f++)
                if (!(Math.Abs(Number(r[at[All[f]]]) - v[f]) <= near + digits.Slack(Number(r[at[All[f]]]), most) + (f < 3 ? added : worked))) return $"frame {frame} at {r[at["Station"]]}, point {p.Name}{(mine[j].Step.Length > 0 ? ", " + mine[j].Step : "")}: {All[f]} {r[at[All[f]]]}, made {v[f].ToString("G8", Inv)}";
        }
        return null;
    }

    private static string OwnFile(string folder, int at) => Path.Combine(folder, OwnFolder, $"{at.ToString(Inv)}.tsv");

    private static JsonObject? State(string folder, string stamp)
    {
        try
        {
            var f = Path.Combine(folder, StateFile);
            return File.Exists(f) && JsonNode.Parse(File.ReadAllText(f)) is JsonObject o && o["stamp"]?.GetValue<string>() == stamp ? o : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException) { return null; }
    }

    /// <summary>Whether the frame stresses of this analysis are shown from the results folder this way.</summary>
    internal static bool Serves(string folder, string stamp, string name) => Is(name) && State(folder, stamp) is not null;

    /// <summary>The frame stresses for the load cases, modes and linear combinations asked, in the shape the Viewer reads; those given are added to <paramref name="served"/>.</summary>
    internal static JsonObject Table(string folder, string stamp, List<string> all, string name, IReadOnlyList<string> cases, List<string> notes, List<string> served, bool text, IReadOnlyDictionary<string, Combos.Def>? defs = null)
    {
        var state = State(folder, stamp)!;
        var fields = state["fields"]!.AsArray().Select(f => f!.ToString()).ToList();
        foreach (var f in new[] { "StepType", "StepNum" }) if (Field(fields, f) < 0) fields.Add(f);
        var own = state["own"]!.AsArray().Select(i => i!.GetValue<int>()).ToHashSet();
        static double[] V(JsonNode? n) => n!.AsArray().Select(x => x!.GetValue<double>()).ToArray();
        var sections = state["sections"]!.AsArray().Select(s => new Section
        {
            Force = s!["force"]!.GetValue<double>(), Moment = s["moment"]!.GetValue<double>(), Learnt = s["learnt"] is JsonArray l ? V(l) : [], Doubt = s["doubt"] is JsonArray u ? V(u) : [], Known = s["known"]!.AsArray().Select(V).ToArray(),
            Points = s["points"]!.AsArray().Select(p => new Point(p![0]!.ToString(), p[1]!.ToString(), p[2]!.ToString(), p[3]!.GetValue<bool>())).ToList(),
            Sums = s["sums"]!.AsArray().Select(p => p!.AsArray().Select(V).ToArray()).ToArray(),
        }).ToList();
        var frames = state["frames"]!.AsObject().ToDictionary(f => f.Key, f => sections[f.Value!.GetValue<int>()], StringComparer.Ordinal);
        var at = Needed.ToDictionary(f => f, f => Field(fields, f));
        int type = Field(fields, "StepType"), number = Field(fields, "StepNum");
        var flags = All.Select(s => (Max: Field(fields, $"Is{s}Max"), Min: Field(fields, $"Is{s}Min"))).ToArray();
        var rows = new List<string[]>();
        foreach (var c in cases)
        {
            var i = all.IndexOf(c);
            if (own.Contains(i))
            {
                var lines = File.ReadAllLines(OwnFile(folder, i)).Select(l => l.Split('\t')).ToList();
                var from = fields.Select(f => Field(lines[0], f)).ToArray();
                rows.AddRange(lines.Skip(1).Select(r => from.Select(a => a < 0 || a >= r.Length ? "" : r[a]).ToArray()));
                served.Add(c);
                continue;
            }
            List<Stressed> made;
            var (of, kind) = (c, state["case_types"]?[c]?.ToString() ?? "");
            try
            {
                if (i >= 0) made = Stresses(folder, all, own, c, frames.GetValueOrDefault);
                else if (NumericResults.OneMode(c, all, folder) is var (modal, mode) && mode > 0)
                {
                    if (NumericResults.OfMode(folder, Call, all.IndexOf(modal), c, modal, mode) is not { Rows: > 0 } one) { notes.Add($"{name} for {c} is not in the results the run read."); continue; }
                    made = Stresses(Rows(one), frames.GetValueOrDefault);
                    (of, kind) = (modal, state["case_types"]?[modal]?.ToString() ?? "");
                }
                else if (defs is not null && defs.TryGetValue(c, out var def))
                {
                    // what is within it is built as its own kind is
                    var kinds = Kinds(c, defs);
                    if (kinds.FirstOrDefault(k => state["combinations"]?[k]?.GetValue<bool>() == false) is { } bad) { notes.Add($"{name} for {c} is not given: a combination of this kind ({bad}) was not the same as the program's own (the run's check)."); continue; }
                    made = Combination(c, defs, p => Stresses(folder, all, own, p, frames.GetValueOrDefault));
                    kind = "Combination";
                    if (kinds.Any(k => state["combinations"]?[k] is null)) notes.Add($"{name} for {c}: {NumericResults.ComboNotProven}");
                }
                else { notes.Add($"{c} is neither a load case nor a combination of this model's results."); continue; }
            }
            catch (Combos.NotBuilt ex) { notes.Add($"{name} for {c} is not given: {ex.Message}."); continue; }
            for (var first = 0; first < made.Count;)
            {
                // the points of one station and step: its rows follow each other
                var r = made[first];
                var seen = new HashSet<string>(StringComparer.Ordinal);
                var last = first;
                while (last < made.Count && made[last] is var x && x.Element == r.Element && x.ElementStation == r.ElementStation && x.Step == r.Step && x.StepNumber == r.StepNumber && seen.Add(x.Point.Name)) last++;
                var here = made.GetRange(first, last - first);
                var start = rows.Count;
                foreach (var x in here)
                {
                    var cells = new string[fields.Count];
                    Array.Fill(cells, "");
                    cells[at["Frame"]] = x.Frame; cells[at["Station"]] = x.Station.ToString("G10", Inv); cells[at["OutputCase"]] = of; cells[at["CaseType"]] = kind;
                    cells[at["Point"]] = x.Point.Name; cells[at["X2"]] = x.Point.X2; cells[at["X3"]] = x.Point.X3;
                    cells[at["FrameElem"]] = x.Element; cells[at["ElemStation"]] = x.ElementStation.ToString("G10", Inv);
                    for (var v = 0; v < 6; v++)
                    {
                        if (v > 0 && !x.Point.Shear) continue;
                        cells[at[All[v]]] = x.Values[v].ToString("G10", Inv);
                        if (flags[v].Max >= 0) cells[flags[v].Max] = "No";
                        if (flags[v].Min >= 0) cells[flags[v].Min] = "No";
                    }
                    if (x.Step.Length > 0) cells[type] = x.Step;
                    if (x.Step == "Mode") cells[number] = x.StepNumber.ToString("G", Inv);
                    rows.Add(cells);
                }
                // The first point of the largest and of the smallest, those alike but for the rounding taken as alike.
                for (var v = 0; v < 6; v++)
                {
                    if (v > 0 && !here[0].Point.Shear) continue;
                    var near = 1e-10 * here.Max(x => Math.Abs(x.Values[v]));
                    var (high, low) = (here.Max(x => x.Values[v]), here.Min(x => x.Values[v]));
                    if (flags[v].Max >= 0) rows[start + here.FindIndex(x => x.Values[v] >= high - near)][flags[v].Max] = "Yes";
                    if (flags[v].Min >= 0) rows[start + here.FindIndex(x => x.Values[v] <= low + near)][flags[v].Min] = "Yes";
                }
                first = last;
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
