using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.ProgramFiles;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// ETABS's "Diaphragm Forces" of a large model's Run, made from the element forces worked out from the program's own displacements
/// (<see cref="DiaphragmForces"/>), so that it comes back in seconds (Ahmed 2026-12-31: "what I need is that it takes seconds to
/// return with the results including diaphragm forces"; ETABS took over 15 minutes for the 111 load cases of the large building).
/// The program is asked for one load case of each kind, and every row and value of it is set against the ones made. A kind that
/// differs is left to the program, and so is a load case that is not worked out (a spectrum, a pressure on a wall).
/// </summary>
internal static class DiaphragmTable
{
    internal const string Name = "Diaphragm Forces";
    /// <summary>The modes ETABS lists in its tables, however many the case has.</summary>
    private const int ModesListed = 12;
    /// <summary>A joint's seismic load shared out by mass can give a row for every joint of the mesh: a load case with more joints than this one is asked of the program only when no smaller one of its kind can be.</summary>
    private const int ManyRows = 20_000;
    /// <summary>How long the program may take for the load cases that are not worked out.</summary>
    internal static TimeSpan OthersMost { get; set; } = TimeSpan.FromMinutes(3);

    private static readonly string[] Values = ["FXA", "FYA", "FXR", "FYR", "FXDia", "FYDia"];
    private static readonly string[] Fields = ["Story", "Label", "UniqueName", "X-Coor", "Y-Coor", "Z-Coor", "OutputCase", "CaseType", "StepType", "StepNumber", .. Values];

    internal static bool Is(string table) => ResultTools.Norm(table) == ResultTools.Norm(Name);

    /// <summary>Whether the table can be made here, so that it is not read with the others: ETABS's, with the frame and wall forces worked out.</summary>
    internal static bool Can(ICsiLink link, SolvedResults? solved) =>
        link.Program.Key == CsiProgram.Etabs.Key && solved is not null && solved.Calls.Contains("FrameJointForce");

    /// <summary>One row: the joint's place in <see cref="DiaphragmForces.Joints"/>, its step ("", "Max", "Min" or a mode's number) and its six values.</summary>
    internal readonly record struct Row(int At, string Step, double[] V);

    /// <summary>
    /// The rows of one load case. A row that is nothing at all is not listed. ETABS writes the largest values of a load case of several steps
    /// in the row it calls "Min", and the smallest in "Max", as it does for a combination (<see cref="Combos"/>): so they are here.
    /// </summary>
    internal static List<Row>? Rows(SolvedResults solved, DiaphragmForces floors, string loadCase, out string? why)
    {
        var rows = new List<Row>();
        var n = floors.Joints.Count;
        double[]? max = null, min = null;
        static bool Any(double[] v) => v.Any(x => x != 0);
        double[] Six(double[] v, int i) => [v[4 * i], v[4 * i + 1], v[4 * i + 2], v[4 * i + 3], v[4 * i] + v[4 * i + 2], v[4 * i + 1] + v[4 * i + 3]];
        var (modes, steps) = (solved.IsModes(loadCase), solved.IsSteps(loadCase));
        why = solved.FloorForces(floors, loadCase, modes ? ModesListed : int.MaxValue, (step, v) =>
        {
            if (!steps)
            {
                for (var i = 0; i < n; i++) if (Six(v, i) is var six && Any(six)) rows.Add(new(i, modes ? (step + 1).ToString(CultureInfo.InvariantCulture) : "", six));
                return;
            }
            var all = new double[6 * n];
            for (var i = 0; i < n; i++) Six(v, i).CopyTo(all, 6 * i);
            if (max is null) { max = all; min = (double[])all.Clone(); return; }
            for (var i = 0; i < all.Length; i++) { max[i] = Math.Max(max[i], all[i]); min![i] = Math.Min(min![i], all[i]); }
        });
        if (why is not null) return null;
        if (max is not null)
            for (var i = 0; i < n; i++)
                foreach (var (name, of) in new[] { ("Max", min!), ("Min", max) })
                    if (of.AsSpan(6 * i, 6).ToArray() is var six && Any(six)) rows.Add(new(i, name, six));
        return rows;
    }

    /// <summary>
    /// A value as ETABS writes it in this table: to the digits its unit is given in, four significant digits for one smaller than those,
    /// and 0 for one smaller than half of a hundredth of the last (its own tables in kN and in N, 2026-12-31).
    /// </summary>
    internal static string Text(double v, int digits)
    {
        var last = Math.Pow(10, -digits);
        return Math.Abs(v) < 0.005 * last ? "0" : Math.Abs(v) < 0.5 * last ? v.ToString("G4", CultureInfo.InvariantCulture) : Math.Round(v, digits).ToString("0." + new string('#', digits), CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Null when the program's rows of a load case are the ones made: the same joints and steps, and each value the same to the digits it is
    /// written in, or to a millionth of its column's largest, which is what the member results they come from are held to.
    /// </summary>
    internal static string? Differs(TableData theirs, IReadOnlyList<Row> mine, Func<int, string> joint, int digits)
    {
        var f = theirs.Fields.ToList();
        int Field(string name) => f.FindIndex(x => x.Replace(" ", "", StringComparison.Ordinal).Equals(name, StringComparison.OrdinalIgnoreCase));
        int un = Field("UniqueName"), type = Field("StepType"), num = Field("StepNumber");
        var at = Values.Select(Field).ToArray();
        if (un < 0 || at.Any(i => i < 0)) return "it does not have the columns known";
        static double N(string x) => double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
        var made = new Dictionary<(string, string), double[]>(mine.Count);
        foreach (var r in mine) made[(joint(r.At), r.Step)] = r.V;
        var largest = at.Select(i => theirs.Rows.Count == 0 ? 0 : theirs.Rows.Max(r => Math.Abs(N(r[i])))).ToArray();
        var last = 0.5 * Math.Pow(10, -digits);
        bool Nothing(IEnumerable<double> v) => v.All(x => Math.Abs(x) <= last);
        var seen = new HashSet<(string, string)>();
        foreach (var r in theirs.Rows)
        {
            string t = type < 0 ? "" : r[type], key = t == "Mode" ? r[num] : t;
            var v = at.Select(i => N(r[i])).ToArray();
            if (!made.TryGetValue((r[un], key), out var own)) { if (Nothing(v)) continue; return $"joint {r[un]} is not among those made"; }
            seen.Add((r[un], key));
            for (var k = 0; k < v.Length; k++)
                if (!(Math.Abs(own[k] - v[k]) <= last * 1.000001 + 1e-6 * largest[k])) return $"joint {r[un]}, {Values[k]}: {Text(own[k], digits)}, and it gives {r[at[k]]}";
        }
        foreach (var (key, v) in made) if (!seen.Contains(key) && !Nothing(v)) return $"it does not list joint {key.Item1}";
        return null;
    }

    /// <summary>The digits after the point the program writes its values in: the most of any value of 1 or more; 4 when none is.</summary>
    internal static int Digits(TableData theirs)
    {
        var most = 0;
        foreach (var name in Values)
            if (theirs.Fields.ToList().FindIndex(x => x.Replace(" ", "", StringComparison.Ordinal).Equals(name, StringComparison.OrdinalIgnoreCase)) is >= 0 and var i)
                foreach (var r in theirs.Rows)
                    if (r[i].IndexOf('.') is >= 0 and var dot && !r[i].Contains('E') && double.TryParse(r[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && Math.Abs(v) >= 1) most = Math.Max(most, r[i].Length - dot - 1);
        return most == 0 ? 4 : most;
    }

    /// <summary>A model table as rows, from the results read already, else from the program.</summary>
    private static TableData Held(ICsiLink link, JsonObject content, string name)
    {
        if (content["tables"]?[name] is JsonObject held && held["left_out"] is null && held["rows"] is JsonArray { Count: > 0 } rows && held["fields"] is JsonArray fields)
            return new TableData(fields.Select(f => f?.ToString() ?? "").ToArray(), rows.Select(r => (r as JsonArray ?? []).Select(v => v?.ToString() ?? "").ToArray()).ToList());
        return link.ReadTable(name, [], []);
    }

    /// <summary>The floors, walls and columns and braces by name, as the program has them. What stands on the base is on no floor, so a slab there gives no rows, and a sloping beam is no brace.</summary>
    internal static DiaphragmForces Floors(ICsiLink link, JsonObject content, SolvedResults solved)
    {
        static Dictionary<string, string> Kinds(TableData t, string field)
        {
            var f = t.Fields.ToList();
            int n = f.IndexOf("UniqueName"), k = f.IndexOf(field), story = f.IndexOf("Story");
            return n < 0 || k < 0 ? [] : t.Rows.Where(r => story < 0 || r[story] != "Base").GroupBy(r => r[n], StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First()[k], StringComparer.Ordinal);
        }
        var areas = Kinds(Held(link, content, "Area Assignments - Summary"), "PropType");
        var frames = Kinds(Held(link, content, "Frame Assignments - Summary"), "Type");
        static HashSet<string> Names(Dictionary<string, string> of, Func<string, bool> kind) => of.Where(x => kind(x.Value)).Select(x => x.Key).ToHashSet(StringComparer.Ordinal);
        var between = Between(link, Held(link, content, "Objects and Elements - Joints"));
        return solved.Floors(Names(areas, k => k is not ("Wall" or "Opening")), Names(areas, k => k == "Wall"), Names(frames, k => k is "Column" or "Brace"), j => !between.Contains(j));
    }

    /// <summary>The joints that do not stand at the level of their story: a slab there is none of the floors the table is about.</summary>
    private static HashSet<string> Between(ICsiLink link, TableData joints)
    {
        var f = joints.Fields.ToList();
        int name = f.IndexOf("ElmName"), story = f.IndexOf("Story"), z = f.IndexOf("GlobalZ");
        var between = new HashSet<string>(StringComparer.Ordinal);
        var levels = link.Stories().GroupBy(s => s.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Elevation, StringComparer.Ordinal);
        if (name < 0 || story < 0 || z < 0 || levels.Count == 0) return between;
        var near = 2e-5 * levels.Values.Max(Math.Abs); // the table's own rounding
        foreach (var r in joints.Rows)
            if (levels.TryGetValue(r[story], out var level) && double.TryParse(r[z], NumberStyles.Float, CultureInfo.InvariantCulture, out var at) && Math.Abs(at - level) > near) between.Add(r[name].Trim());
        return between;
    }

    /// <summary>
    /// Makes the table when a run left it out for this (manifest "left_out_for_time"), its combinations built from the load cases. What was
    /// found, in words. When it cannot be made it stays among those left out, and is read from the program as before.
    /// </summary>
    internal static List<string> Make(ICsiLink link, JsonObject content, string folder, IReadOnlyDictionary<string, Combos.Def> defs, Action<string>? say = null)
    {
        var said = new List<string>();
        if (content["manifest"] is not JsonObject manifest || content["tables"] is not JsonObject tables || manifest["left_out_for_time"] is not JsonArray cut || !cut.Any(n => Is(n?.ToString() ?? ""))) return said;
        if (SolvedResults.Of(folder) is not { } solved || !Can(link, solved) || NumericResults.Index(folder) is not { } index) return said;
        var name = cut.First(n => Is(n?.ToString() ?? ""))!.ToString();
        var program = link.Program.Name;
        say?.Invoke($"Making {name} from the forces of the columns, braces and walls");
        var floors = Floors(link, content, solved);
        if (floors.Joints.Count == 0) return said;
        // not left to the comparison below: the case it is made on could be one that hardly loads the ramp
        if (floors.Sloping is { } ramp) { said.Add($"{name} is read from {program}: a slab or wall slopes 20 degrees, give or take 0.1 (element {ramp}), and it is not known whether {program} takes it for a wall."); return said; }

        var places = Held(link, content, "Objects and Elements - Joints");
        var pf = places.Fields.ToList();
        int[] col = [.. new[] { "Story", "ObjLabel", "ElmName", "GlobalX", "GlobalY", "GlobalZ", "ObjType" }.Select(n => pf.IndexOf(n))];
        if (col.Any(i => i < 0)) { said.Add($"{name} is read from {program}: its list of joints does not have the columns known."); return said; }
        var place = places.Rows.GroupBy(r => r[col[2]].Trim(), StringComparer.Ordinal).ToDictionary(g => g.Key, g => (Row: g.First(), Order: 0), StringComparer.Ordinal);
        for (var i = 0; i < places.Rows.Count; i++) if (place.TryGetValue(places.Rows[i][col[2]].Trim(), out var p) && ReferenceEquals(p.Row, places.Rows[i])) place[places.Rows[i][col[2]].Trim()] = (p.Row, i);
        string Joint(int at) => solved.JointName(floors.Joints[at]);
        if (Enumerable.Range(0, floors.Joints.Count).FirstOrDefault(i => !place.ContainsKey(Joint(i)), -1) is >= 0 and var lost) { said.Add($"{name} is read from {program}: it does not list where joint {Joint(lost)} is."); return said; }

        var whole = Combos.Whole(defs);
        var cases = index.Cases.Where(c => !whole.Contains(c)).ToList(); // the combinations among them come with the others below
        var made = new ConcurrentDictionary<int, List<Row>>();
        var whys = new ConcurrentDictionary<int, string>();
        for (var i = 0; i < cases.Count; i++)
            if (Rows(solved, floors, cases[i], out var why) is { } rows) made[i] = rows; else whys[i] = why ?? "";

        // one load case of each kind against the program's own: the one with the largest forces that is not a load on every joint of the mesh
        // each set of modes by itself: one of Ritz vectors was not ETABS's beside eigen modes that were (RS1, 2026-12-31)
        string KindOf(int i) => solved.IsModes(cases[i]) ? $"the modes of {cases[i]}" : solved.IsSteps(cases[i]) ? "load cases of several steps" : solved.KindOf("FrameJointForce", cases[i]) == SolvedResults.Heat || solved.KindOf("AreaJointForceShell", cases[i]) == SolvedResults.Heat ? "load cases with a temperature" : "load cases of one step";
        var theirs = new Dictionary<int, TableData>();
        var types = new Dictionary<string, string>(StringComparer.Ordinal);
        var digits = 4;
        var bad = new HashSet<string>(StringComparer.Ordinal);
        using var session = PackSession.Start(link);
        foreach (var kind in made.Where(m => m.Value.Count > 0).GroupBy(m => KindOf(m.Key)).OrderBy(g => solved.IsModes(cases[g.First().Key]) ? 1 : 0))
        {
            var check = kind.OrderBy(m => m.Value.Count > ManyRows ? 1 : 0).ThenByDescending(m => m.Value.Max(r => r.V.Max(Math.Abs))).First().Key;
            say?.Invoke($"Checking {name} of {cases[check]} against {program}");
            TableData own;
            try { own = link.ReadTable(name, [cases[check]], []); }
            catch (EtabsException ex) { said.Add($"{name} of {kind.Key} is read from {program}: it did not give {cases[check]} to check it on ({ex.Message})."); bad.Add(kind.Key); continue; }
            var d = Digits(own);
            if (theirs.Count == 0) digits = d;
            var off = own.Rows.Count == 0 ? "it gave no rows" : Differs(own, made[check], Joint, d);
            theirs[check] = own;
            if (off is null)
            {
                said.Add($"{name} of {kind.Key}, made from the element forces, is {program}'s own, checked on every value of {cases[check]} ({own.Rows.Count:N0} rows).");
                if (own.Fields.ToList().IndexOf("CaseType") is >= 0 and var ct) types[kind.Key] = own.Rows[0][ct];
            }
            else { bad.Add(kind.Key); said.Add($"{name} of {kind.Key} is read from {program}: what the element forces give is not the same for {cases[check]} ({off})."); }
        }
        if (made.Where(m => m.Value.Count > 0).Select(m => KindOf(m.Key)).Distinct().All(bad.Contains)) return said; // nothing of it is ours: read as before

        var all = new TablePieces();
        var none = new List<string>();
        var order = Enumerable.Range(0, floors.Joints.Count).OrderBy(i => place[Joint(i)].Order).ToArray();
        var turn = new int[order.Length];
        for (var i = 0; i < order.Length; i++) turn[order[i]] = i;
        foreach (var (i, rows) in made.OrderBy(m => m.Key))
        {
            if (theirs.TryGetValue(i, out var own)) { all.Add(own); continue; }
            if (rows.Count == 0) { none.Add(cases[i]); continue; }
            if (bad.Contains(KindOf(i))) { whys[i] = "its kind differs"; continue; }
            var (modes, type) = (solved.IsModes(cases[i]), types.GetValueOrDefault(KindOf(i), "LinStatic"));
            all.Add(new TableData(Fields, rows.OrderBy(r => turn[r.At]).Select(r =>
            {
                var p = place[Joint(r.At)].Row;
                // a joint of the mesh has no label of its own: the program leaves it empty
                return (string[])[p[col[0]], p[col[6]] == "Joint" ? p[col[1]] : "", p[col[2]], p[col[3]], p[col[4]], p[col[5]], cases[i], type, modes ? "Mode" : r.Step, modes ? r.Step : "", .. r.V.Select(v => Text(v, digits))];
            }).ToList()));
        }

        // the load cases only the program has, some at a time
        var left = whys.Keys.Where(i => !theirs.ContainsKey(i)).OrderBy(i => i).ToList();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var read = 0;
        string? silent = null;
        for (; read < left.Count && silent is null; read += 10)
        {
            if (watch.Elapsed > OthersMost) { silent = "no time left"; break; }
            say?.Invoke($"Reading {name} for {left.Count - read} load cases that are not worked out");
            var some = left.Skip(read).Take(10).ToList();
            try
            {
                var got = link.ReadTable(name, some.Select(i => cases[i]).ToList(), []);
                if (got.Rows.Count > 0) all.Add(got);
                var oc = got.Fields.ToList().IndexOf("OutputCase");
                none.AddRange(some.Select(i => cases[i]).Where(c => oc < 0 || !got.Rows.Any(r => r[oc] == c)));
            }
            catch (EtabsException ex) { silent = ex.Message; break; }
        }
        if (silent is not null) said.Add($"Not read: {name} for {string.Join(", ", left.Skip(read).Take(8).Select(i => cases[i]))}{(left.Count - read > 8 ? $" and {left.Count - read - 8} more" : "")} ({silent}).");

        // A seismic load shared out over the joints of the mesh stands in no small load case: said, until one of them has been set against the program's.
        bool Shared(int i) => made.TryGetValue(i, out var rows) && rows.Count > ManyRows;
        if (made.Keys.Where(i => Shared(i) && !theirs.ContainsKey(i) && !bad.Contains(KindOf(i))).ToList() is { Count: > 0 } shared && !theirs.Keys.Any(Shared))
            said.Add($"{name} of {string.Join(", ", shared.Select(i => cases[i]))} was not set against {program}'s in this run: a load shared over {made[shared[0]].Count:N0} rows of joints.");

        var notes = new List<string>();
        tables[name] = ResultsCheck.WithCombos(link, name, Pack.TableJson(name, all.Whole(), int.MaxValue, notes, null), defs, manifest, notes, none);
        for (var i = cut.Count - 1; i >= 0; i--) if (cut[i]?.ToString() == name) cut.RemoveAt(i);
        if (cut.Count == 0) manifest.Remove("left_out_for_time");
        if (notes.Count > 0)
        {
            if (manifest["notes"] is not JsonArray told) manifest["notes"] = told = [];
            foreach (var n in notes) told.Add((JsonNode)n);
        }
        return said;
    }
}
