using System.IO.Compression;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;

/// <summary>
/// "Diaphragm Forces" made from the element forces (Ahmed 2026-12-31: "it takes seconds to return with the results including
/// diaphragm forces") against ETABS 23.2's own table of our small model, and of models a PC sent (CPM_DIAPHRAGM).
/// </summary>
static class DiaphragmTableTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    /// <summary>A program that gives these tables, a load case at a time.</summary>
    sealed class Given(ICsiLink inner, Dictionary<string, TableData> tables, string[] combos) : TesterBugTests.Forward(inner)
    {
        public readonly List<string> Asked = [];
        public Func<string, string[], string[]> Changed = (_, r) => r;
        public override IReadOnlyList<string> Combos() => combos;
        /// <summary>The stories by the highest joint of each.</summary>
        public override IReadOnlyList<StoryRow> Stories() => [.. LevelsOf(tables["Objects and Elements - Joints"]).Select(l => new StoryRow(l.Key, l.Value, 0))];
        public override TableData ReadTable(string key, IReadOnlyList<string>? cases, IReadOnlyList<string>? asked)
        {
            if (!tables.TryGetValue(key, out var t)) return base.ReadTable(key, cases, asked);
            Asked.Add($"{key}: {string.Join(", ", cases ?? [])}");
            var at = t.Fields.ToList().IndexOf("OutputCase");
            return at < 0 ? t : new(t.Fields, t.Rows.Where(r => cases!.Concat(asked ?? []).Contains(r[at])).Select(r => Changed(r[at], [.. r])).ToList());
        }
    }

    static Dictionary<string, double> LevelsOf(TableData joints)
    {
        var f = joints.Fields.ToList();
        return joints.Rows.GroupBy(r => r[f.IndexOf("Story")]).ToDictionary(g => g.Key, g => g.Max(r => double.Parse(r[f.IndexOf("GlobalZ")], System.Globalization.CultureInfo.InvariantCulture)));
    }

    static Dictionary<string, TableData> Sample() => File.ReadAllText(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples/diaphragm-forces-m5.txt")).Replace("\r", "").Split("== ", StringSplitOptions.RemoveEmptyEntries)
        .Select(p => p.TrimEnd('\n').Split('\n')).ToDictionary(l => l[0], l => new TableData(l[1].Split('\t'), l.Skip(2).Select(r => r.Split('\t')).ToList()));

    static JsonObject Cut() => new() { ["manifest"] = new JsonObject { ["left_out_for_time"] = new JsonArray("Another Table", DiaphragmTable.Name) }, ["tables"] = new JsonObject() };

    static List<string[]> Made(JsonObject content) => content["tables"]![DiaphragmTable.Name]!["rows"]!.AsArray().Select(r => r!.AsArray().Select(v => v!.ToString()).ToArray()).ToList();

    /// <summary>Every row of the program's is there with the same words and places, and its values the same as written, or one in the last digit.</summary>
    static int Same(TableData theirs, JsonObject content, Func<string, bool> which, int digits)
    {
        var fields = content["tables"]![DiaphragmTable.Name]!["fields"]!.AsArray().Select(f => f!.ToString()).ToList();
        string Of(string[] r, IReadOnlyList<string> f, string n) => r[f.ToList().IndexOf(n)];
        string[] keys = ["UniqueName", "OutputCase", "StepType", "StepNumber"], words = ["Story", "Label", "X-Coor", "Y-Coor", "Z-Coor", "CaseType"], values = ["FXA", "FYA", "FXR", "FYR", "FXDia", "FYDia"];
        var mine = Made(content).ToDictionary(r => string.Join("|", keys.Select(k => Of(r, fields, k))));
        var n = 0;
        foreach (var r in theirs.Rows.Where(r => which(Of(r, theirs.Fields, "OutputCase"))))
        {
            var key = string.Join("|", keys.Select(k => Of(r, theirs.Fields, k)));
            if (!mine.TryGetValue(key, out var m)) { Check(values.All(v => Of(r, theirs.Fields, v) == "0"), "no row " + key); continue; }
            n++;
            foreach (var w in words) Check(Of(m, fields, w) == Of(r, theirs.Fields, w), $"{key} {w}: {Of(m, fields, w)}, ETABS gave {Of(r, theirs.Fields, w)}");
            foreach (var v in values)
                Check(Math.Abs(ETABSv1.SolvedFake.Number(Of(m, fields, v)) - ETABSv1.SolvedFake.Number(Of(r, theirs.Fields, v))) <= 1.001 * Math.Pow(10, -digits), $"{key} {v}: {Of(m, fields, v)}, ETABS gave {Of(r, theirs.Fields, v)}");
        }
        return n;
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("Diaphragm Forces made from the element forces are ETABS's own rows: load cases, modes and combinations, after one load case of each kind was checked (Ahmed 2026-12-31)", () => SolvedResultsTests.With((folder, _, plain) =>
        {
            var w = SolvedResultsTests.Writer(folder);
            w.Fast(plain, SolvedResultsTests.Calls); w.Prove(plain, true); w.Prove(plain, false); w.Probe(plain, SolvedResultsTests.Calls); w.Finish(plain, []);
            var results = Path.Combine(folder, "results");
            var tables = Sample();
            var theirs = tables[DiaphragmTable.Name];
            var defs = Combos.Of(SolvedResultsTests.Combinations);
            var link = new Given(plain, tables, ["LIN", "ENV"]);
            var content = Cut();
            var lines = DiaphragmTable.Make(link, content, results, defs);
            var said = string.Join(" / ", lines);
            Check(lines.Count(l => l.Contains("is ETABS's own")) == 2 && lines.Count == 2, said);
            Check(content["manifest"]!["left_out_for_time"]!.AsArray().Select(n => n!.ToString()).SequenceEqual(["Another Table"]), "it is no longer left out: " + content["manifest"]);
            // one plain load case and the modes to check, and the nonlinear one, which only the program has
            Check(link.Asked.Count(a => a.StartsWith(DiaphragmTable.Name)) == 3 && link.Asked.Contains(DiaphragmTable.Name + ": P-DELTA"), string.Join(" / ", link.Asked));
            // the modes' and load cases' last digit is ETABS's; a combination is the sum of values already rounded
            Check(Same(theirs, content, c => c is not ("LIN" or "ENV"), 4) == 8 * (3 + 12 + 2), "every row of the load cases and modes");
            Check(Same(theirs, content, c => c is "LIN" or "ENV", 3) == 8 * 3, "every row of the combinations");
            Check(Made(content).Count == theirs.Rows.Count, $"{Made(content).Count} rows, ETABS gave {theirs.Rows.Count}");

            // a value that differs in the load case checked: its kind stays with the program, the modes are still made
            link = new Given(plain, tables, []) { Changed = (c, r) => { if (c is "Dead" or "Live" or "PX") r[12] = "7"; return r; } };
            content = Cut();
            lines = DiaphragmTable.Make(link, content, results, Combos.Of([]));
            Check(lines.Any(l => l.Contains("of load cases of one step is read from ETABS") && l.Contains("FXR")) && lines.Any(l => l.Contains("of the modes of Modal, made")) && Made(content).Count(r => r[12] == "7") == 24, string.Join(" / ", lines));
            // both kinds differ, or a joint more than those made: nothing of it is ours and it is read as before
            link = new Given(plain, tables, []) { Changed = (_, r) => { r[2] = "99"; return r; } };
            content = Cut();
            lines = DiaphragmTable.Make(link, content, results, Combos.Of([]));
            Check(lines.Count == 2 && lines.All(l => l.Contains("joint 99")) && content["manifest"]!["left_out_for_time"]!.AsArray().Count == 2 && content["tables"]!.AsObject().Count == 0, string.Join(" / ", lines));

            // a floor between 19.9 and 20.1 degrees, where it is not known whether ETABS takes it for a wall: its rows are asked for outright, before any comparison (2026-12-31)
            var solved = SolvedResults.Of(results)!;
            var m = (CsiProMax.ProgramFiles.SolvedMembers)typeof(SolvedResults).GetField("_m", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(solved)!;
            Check(DiaphragmTable.Floors(new Given(plain, tables, []), Cut(), solved) is { Sloping: null } level && level.Joints.Count > 0, "a level floor and upright walls are no slope");
            var corner = m.Shells.First(e => e.Joints.Length > 2 && e.Joints.All(j => Math.Abs(m.Xyz[3 * j + 2] - m.Xyz[3 * e.Joints[0] + 2]) < 1e-9)).Joints[0];
            var z = m.Xyz[3 * corner + 2];
            {
                for (var up = 0.0; DiaphragmTable.Floors(new Given(plain, tables, []), Cut(), solved).Sloping is null && up < 3; up += 0.0004) m.Xyz[3 * corner + 2] = z + up * Math.Abs(z);
                link = new Given(plain, tables, []);
                content = Cut();
                lines = DiaphragmTable.Make(link, content, results, Combos.Of([]));
                Check(lines.Count == 1 && lines[0].Contains("is read from ETABS") && lines[0].Contains("slopes") && !link.Asked.Any(a => a.StartsWith(DiaphragmTable.Name))
                    && content["manifest"]!["left_out_for_time"]!.AsArray().Count == 2 && content["tables"]!.AsObject().Count == 0, string.Join(" / ", lines) + " asked " + string.Join(" / ", link.Asked));
            }
            m.Xyz[3 * corner + 2] = z;
        }));

        yield return ("a ramp's ties are ETABS's own at its foot and its head, and the slopes it takes for a wall (its 56 ramps and walls, 2026-12-31)", () =>
        {
            // a ramp 4 m wide drawn up from its foot, one 2 m wide, and one 4 m wide at its foot and 6 m at its head: ETABS's own stiffness over E t at the corners, from its joint forces
            foreach (var (sides, own) in new (double[], double[])[] {
                ([6946.2220, 4000, 6946.2220, 4000], [1280834, 2618400, 2618400, 1280834]), ([6946.2220, 2000, 6946.2220, 2000], [1398457, 5236800, 5236800, 1398457]),
                ([6946.2220, 6000, 7228.4161, 4000], [1280834, 1854149, 1854149, 1382469]), ([4000, 6946.2220, 4000, 6946.2220], [2618400, 2618400, 2618400, 2618400]) })
                for (var c = 0; c < 4; c++)
                {
                    // along the level side: the last or the second, and of the one drawn along its foot the first or the third
                    var got = CsiProMax.ProgramFiles.SolvedShells.TieOver(sides, c, sides[0] == 4000 ? c is 1 or 3 : c is 0 or 2);
                    Check(Math.Abs(got / own[c] - 1) < 1e-6, $"sides {string.Join(" ", sides)}, corner {c}: {got}, ETABS {own[c]}");
                }
            static bool? Wall(double rise, double run) => CsiProMax.ProgramFiles.SolvedShells.Tied(run / Math.Sqrt(rise * rise + run * run));
            Check(Wall(3.5, 6) == true && Wall(3.5, 1.5) == true && Wall(3.5, 0) == true && Wall(3.5, 12) == false && Wall(1.5, 6) == false && Wall(0, 6) == false && Wall(3.5, 8) == true, "the slopes known");
            // ETABS's own ramps at 19.9 and 20.1 degrees, and which sides its ties run along at 29.95 and 30.05: the slope itself, then the level sides
            Check(CsiProMax.ProgramFiles.SolvedShells.Tied(0.9403) == false && CsiProMax.ProgramFiles.SolvedShells.Tied(0.9391) == true, "20 degrees");
            Check(CsiProMax.ProgramFiles.SolvedShells.AlongFirst(3500 / 7010.5995) && !CsiProMax.ProgramFiles.SolvedShells.AlongFirst(3500 / 6989.4382) && !CsiProMax.ProgramFiles.SolvedShells.AlongFirst(1) && CsiProMax.ProgramFiles.SolvedShells.AlongFirst(0), "30 degrees");
            // tapered, 20.1 to 30 degrees, drawn up from its foot: along the slope
            Check(Math.Abs(CsiProMax.ProgramFiles.SolvedShells.TieOver([7228.4161, 6000, 6946.2220, 4000], 0, false) / 540401.9 - 1) < 1e-6 && Math.Abs(CsiProMax.ProgramFiles.SolvedShells.TieOver([7228.4161, 6000, 6946.2220, 4000], 3, true) / 562356.1 - 1) < 1e-6, "along the slope");
        });

        yield return ("Diaphragm Forces: the last piece of a column that lies flat in the floor goes with the column (the large building's joint 304, 2027-01-01)", () =>
        {
            // C1 rises to a joint of the mesh 6 mm beside its end; C2 starts with such a piece; C3 goes through the floor with one; B1 is level all along
            double[] z = [0, 16.2, 16.2, 21, 16.2];
            (int, string, int, int)[] pieces = [(4, "C1-1", 0, 1), (5, "C1-2", 1, 2), (6, "C2-1", 2, 1), (7, "C2-2", 1, 3), (8, "C3-1", 0, 1), (9, "C3-2", 1, 2), (10, "C3-3", 2, 3), (11, "B1", 1, 4)];
            var flats = CsiProMax.ProgramFiles.DiaphragmForces.Flats(pieces, j => z[j], (i, j) => z[i] == z[j]);
            Check(flats.Count == 2 && !flats[5] && flats[6], string.Join(", ", flats));
        });

        yield return ("Diaphragm Forces: a value is written as ETABS writes it, in kN and in N", () =>
        {
            foreach (var (v, d, text) in new[] { (-21.92171, 4, "-21.9217"), (0.34, 4, "0.34"), (1e-9, 4, "0"), (-4.9994e-5, 4, "-4.999E-05"), (9875.02, 2, "9875.02"), (-0.0001021, 2, "-0.0001021"), (-0.000129, 2, "-0.000129"), (7.0, 4, "7"), (0.00012, 4, "0.0001") })
                Check(DiaphragmTable.Text(v, d) == text, $"{v}: {DiaphragmTable.Text(v, d)}, ETABS writes {text}");
        });

        // Folders a Run on the PC left (run, results, .cpmx beside them), one after the other with |.
        if (Environment.GetEnvironmentVariable("CPM_DIAPHRAGM") is { Length: > 0 } sent)
            foreach (var at in sent.Split('|'))
                yield return ($"Diaphragm Forces made from the element forces are ETABS's own rows on the model a PC sent (CPM_DIAPHRAGM): {Path.GetFileName(at)}", () =>
                {
                    var run = Path.Combine(at, "run");
                    var results = Path.Combine(run, "results");
                    if (!Directory.Exists(results)) { Directory.CreateDirectory(results); foreach (var f in Directory.GetFiles(Path.Combine(at, "results"))) File.Copy(f, Path.Combine(results, Path.GetFileName(f))); }
                    using var zip = ZipFile.OpenRead(Directory.GetFiles(at, "*.cpmx").Single());
                    var parts = zip.Entries.Where(e => e.FullName.StartsWith("tables/")).Select(e => { using var s = e.Open(); return JsonNode.Parse(s)!; }).GroupBy(t => t["name"]!.ToString());
                    var tables = parts.ToDictionary(g => g.Key, g => new TableData(g.Select(t => t["fields"]).First(f => f is not null)!.AsArray().Select(f => f!.ToString()).ToArray(),
                        g.OrderBy(t => t["part"]?.GetValue<int>() ?? 1).SelectMany(t => t["rows"]!.AsArray()).Select(r => r!.AsArray().Select(v => v!.ToString()).ToArray()).ToList()));
                    var link = new Given(new MemoryEtabs(), tables, []);
                    var content = Cut();
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    var lines = DiaphragmTable.Make(link, content, results, Combos.Of([]));
                    Console.WriteLine($"  {string.Join(Environment.NewLine + "  ", lines)}{Environment.NewLine}  {Made(content).Count} rows in {watch.Elapsed.TotalSeconds:0.0} s");
                    var theirs = tables[DiaphragmTable.Name];
                    var type = theirs.Fields.ToList().IndexOf("CaseType");
                    var own = new TableData(theirs.Fields, theirs.Rows.Where(r => r[type] != "Combination").ToList());
                    // the working out alone, for a feel of a large model: a hundred times
                    var solved = SolvedResults.Of(results)!; var floors = DiaphragmTable.Floors(link, Cut(), solved); watch.Restart();
                    for (var i = 0; i < 100; i++) DiaphragmTable.Rows(solved, floors, "Dead", out _);
                    Console.WriteLine($"  {floors.Joints.Count} joints on floors, {floors.FrameNames.Count} columns and braces, {floors.WallNames.Count} wall elements: {watch.Elapsed.TotalMilliseconds / 100:0.00} ms a step");
                    Check(lines.All(l => l.Contains("is ETABS's own")) && Same(own, content, _ => true, DiaphragmTable.Digits(own)) > 0, string.Join(" / ", lines));
                });

        // A script's folder (tables, run-files): each load case with ETABS's rows, the ones that differ named (seismic, wind, notional, walls).
        if (Environment.GetEnvironmentVariable("CPM_DIAPHRAGM_RUN") is { Length: > 0 } ran)
            yield return ("Diaphragm Forces of every load case a script ran are ETABS's own rows (CPM_DIAPHRAGM_RUN)", () =>
            {
                var tables = Directory.GetFiles(Path.Combine(ran, "tables"), "*.txt").ToDictionary(f => Path.GetFileNameWithoutExtension(f), f => { var l = File.ReadAllLines(f); return new TableData(l[0].Split('\t'), l.Skip(1).Where(x => x.Length > 0).Select(x => x.Split('\t')).ToList()); });
                var theirs = tables[DiaphragmTable.Name];
                var tf = theirs.Fields.ToList();
                int oc = tf.IndexOf("OutputCase"), ct = tf.IndexOf("CaseType"), sn = tf.IndexOf("StepNumber"), un = tf.IndexOf("UniqueName"), xa = tf.IndexOf("FXA");
                var cases = theirs.Rows.Where(r => r[ct] != "Combination").Select(r => r[oc]).Distinct().ToList();
                var edb = Directory.GetFiles(Path.Combine(ran, "run-files"), "*.EDB").Single();
                // loads.txt beside them has the patterns and factors of each load case, when a case is not the pattern of its name
                var given = File.Exists(Path.Combine(ran, "loads.txt")) ? File.ReadLines(Path.Combine(ran, "loads.txt")).Select(l => l.Split('\t')).ToLookup(l => l[0], l => (l[1], double.Parse(l[2], System.Globalization.CultureInfo.InvariantCulture))) : null;
                var s = SolvedResults.Open(edb, ran, cases, cases.ToDictionary(c => c, c => c == "Modal" ? null : given?[c].ToList() ?? (List<(string, double)>?)[(c, 1.0)]), "kN", "m", out var why) ?? throw new Exception(why);
                foreach (var call in new[] { "FrameJointForce", "AreaJointForceShell" }) Console.WriteLine($"  {call}: {s.Take(call) ?? "worked out"}");
                var link = new Given(new MemoryEtabs(), tables, []);
                var floors = DiaphragmTable.Floors(link, Cut(), s);
                Console.WriteLine($"  {floors.Joints.Count} joints on floors, {floors.FrameNames.Count} columns and braces, {floors.WallNames.Count} wall elements");
                Check(floors.Sloping is null, $"a run leaves this model's table to ETABS for {floors.Sloping}");
                var off = 0;
                foreach (var c in cases)
                {
                    // step by step, as the script asked for the table; a run asks for the envelope, which the other tests check
                    var own = theirs.Rows.Where(r => r[oc] == c && r[ct] != "Combination").ToLookup(r => r[sn] == "" ? 0 : int.Parse(r[sn]) - 1);
                    int rows = 0, bad = 0; string? first = null;
                    var near = 0.000051 + 1e-6 * own.SelectMany(g => g).Max(r => Enumerable.Range(xa, 4).Max(k => Math.Abs(double.Parse(r[k], System.Globalization.CultureInfo.InvariantCulture)))); // what a run holds them to
                    var not = s.FloorForces(floors, c, int.MaxValue, (step, v) =>
                    {
                        foreach (var r in own[step])
                        {
                            var i = Enumerable.Range(0, floors.Joints.Count).FirstOrDefault(i => s.JointName(floors.Joints[i]) == r[un], -1);
                            rows++;
                            for (var k = 0; k < 4; k++)
                                if (i < 0 || Math.Abs(v[4 * i + k] - double.Parse(r[xa + k], System.Globalization.CultureInfo.InvariantCulture)) > near) { bad++; first ??= $"step {step + 1} joint {r[un]} {tf[xa + k]}: {(i < 0 ? "none" : v[4 * i + k]):0.####}, ETABS {r[xa + k]}"; }
                        }
                    });
                    if (not is not null || bad > 0 || rows != own.Sum(g => g.Count())) off++;
                    Console.WriteLine($"  {c}: {rows} rows, {(not is not null ? "NOT MADE: " + not : bad == 0 ? "all the same" : $"{bad} values differ: {first}")}");
                }
                Check(off == 0, $"{off} load cases differ");
            });
        if (Environment.GetEnvironmentVariable("CPM_DIAPHRAGM_RULE") is { Length: > 0 } rule)
            yield return ("Diaphragm Forces worked out from ETABS's own element joint forces are its own rows (CPM_DIAPHRAGM_RULE)", () =>
            {
                // The table's rule by itself: ETABS's exported element forces in, its own table out, with nothing of ours between.
                static string[][] Lines(string f) => [.. File.ReadLines(f).Select(l => l.Split('\t'))];
                static double N(string x) => double.TryParse(x, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0;
                var m = CsiProMax.ProgramFiles.SolvedMembers.Open(Directory.GetFiles(Path.Combine(rule, "run-files"), "*.Y_").Single());
                var forces = new Dictionary<(string, string, string, string), (double X, double Y)>();
                foreach (var name in new[] { "FrameJointForce", "AreaJointForceShell" })
                {
                    var l = Lines(Path.Combine(rule, "numbers", name + ".txt"));
                    int e = Array.IndexOf(l[0], "Elm"), j = Array.IndexOf(l[0], "PointElm"), c = Array.IndexOf(l[0], "LoadCase"), n = Array.IndexOf(l[0], "StepNum"), x = Array.IndexOf(l[0], "F1");
                    foreach (var r in l.Skip(1)) if (r.Length > x + 1) forces[(r[e], r[j], r[c], r[n])] = (N(r[x]), N(r[x + 1]));
                }
                var t = Lines(Path.Combine(rule, "tables", DiaphragmTable.Name + ".txt"));
                int un = Array.IndexOf(t[0], "UniqueName"), oc = Array.IndexOf(t[0], "OutputCase"), ct = Array.IndexOf(t[0], "CaseType"), sn = Array.IndexOf(t[0], "StepNumber"), xa = Array.IndexOf(t[0], "FXA");
                static HashSet<string> Of(string[][] t, Func<string[], bool> take) => [.. t.Skip(1).Where(r => r.Length > 3 && take(r)).Select(r => r[Array.IndexOf(t[0], "UniqueName")])];
                string[][] at = Lines(Path.Combine(rule, "tables", "Area Assignments - Summary.txt")), ft = Lines(Path.Combine(rule, "tables", "Frame Assignments - Summary.txt"));
                int pt = Array.IndexOf(at[0], "PropType"), ty = Array.IndexOf(ft[0], "Type");
                static string Object(HashSet<string> of, string e) => of.Contains(e) ? e : e.LastIndexOf('-') is > 0 and var d ? e[..d] : e;
                HashSet<string> slabs = Of(at, r => r[0] != "Base" && r[pt] != "Wall"), walls = Of(at, r => r[pt] == "Wall"), ups = Of(ft, r => r[ty] is "Column" or "Brace");
                var jt = Lines(Path.Combine(rule, "tables", "Objects and Elements - Joints.txt"));
                var joints = new TableData(jt[0], [.. jt.Skip(1).Where(r => r.Length == jt[0].Length)]);
                var levels = LevelsOf(joints);
                int js = Array.IndexOf(jt[0], "Story"), je = Array.IndexOf(jt[0], "ElmName"), jz = Array.IndexOf(jt[0], "GlobalZ");
                var between = joints.Rows.Where(r => Math.Abs(N(r[jz]) - levels[r[js]]) > 1e-3).Select(r => r[je]).ToHashSet();
                var floors = new CsiProMax.ProgramFiles.DiaphragmForces(m, e => slabs.Contains(Object(slabs, e)), e => walls.Contains(Object(walls, e)), e => ups.Contains(Object(ups, e)), j => !between.Contains(j));
                Console.WriteLine($"  patterns: {string.Join(" ", m.Patterns)}; {floors.WallNames.Count} wall elements");
                var off = 0;
                foreach (var g in t.Skip(1).Where(r => r.Length > xa && r[ct] != "Combination").GroupBy(r => (r[oc], r[sn])))
                {
                    var (lc, step) = g.Key;
                    var f = m.Patterns.Select(p => p.Trim() == lc || step != "" && p.Trim().StartsWith($"{lc}({step}/", StringComparison.Ordinal) ? 1.0 : 0).ToArray();
                    bool Take(string e, int[] js, Span<double> o)
                    {
                        for (var k = 0; k < js.Length; k++)
                        {
                            if (!forces.TryGetValue((e, m.JointNames[js[k]], lc, step == "" ? "0" : step), out var v)) return false;
                            o[6 * k] = 1000 * v.X; o[6 * k + 1] = 1000 * v.Y;
                        }
                        return true;
                    }
                    var made = floors.Work(f, (e, o) => Take(m.Frames[e].Frame.Name, [m.Frames[e].Frame.I, m.Frames[e].Frame.J], o), (e, o) => Take(m.Shells[e].Name, m.Shells[e].Joints, o), out var lost);
                    if (made is null) { off++; Console.WriteLine($"  {lc} {step}: no forces of {lost}"); continue; }
                    var bad = new List<string>(); var had = new HashSet<string>();
                    foreach (var r in g)
                    {
                        had.Add(r[un]);
                        var i = Enumerable.Range(0, floors.Joints.Count).FirstOrDefault(i => m.JointNames[floors.Joints[i]] == r[un], -1);
                        for (var k = 0; k < 4; k++)
                            if (i < 0 || Math.Abs(made[4 * i + k] / 1000 - N(r[xa + k])) > 0.000051) { bad.Add($"{r[un]} {t[0][xa + k]} {(i < 0 ? "none" : made[4 * i + k] / 1000):0.####} ETABS {r[xa + k]}"); }
                    }
                    var extra = Enumerable.Range(0, floors.Joints.Count).Where(i => made.AsSpan(4 * i, 4).ToArray().Any(v => Math.Abs(v) > 0.06) && !had.Contains(m.JointNames[floors.Joints[i]])).ToList();
                    if (bad.Count + extra.Count > 0) off++;
                    Console.WriteLine($"  {lc} {step}: {g.Count()} rows, {bad.Count} values differ, {extra.Count} rows more; {string.Join("; ", bad.Take(3))}; more: {string.Join(" ", extra.Select(i => m.JointNames[floors.Joints[i]] + " z" + m.Xyz[3 * floors.Joints[i] + 2]))}");
                }
                Check(off == 0, $"{off} steps differ");
            });
    }
}
