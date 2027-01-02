using System.Globalization;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// The forces beams, columns and braces are designed for, made from the frame forces (Ahmed 2027-01-01: "Find a way of the slow on beam
/// and brace"). samples/design-forces.tsv is a part of a small model made for this in ETABS 23.2: six members, seventeen combinations, the frame
/// forces of their load cases and ETABS's own rows. CPM_DESIGN_FORCES=file holds the whole model's 81,130 rows against it in the same way.
/// </summary>
static class DesignForcesTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static CultureInfo Inv => CultureInfo.InvariantCulture;
    static double D(string v) => double.Parse(v, Inv);
    static readonly string[] F6 = ["P", "V2", "V3", "T", "M2", "M3"];

    sealed class Link(ICsiLink inner, Dictionary<string, (string Kind, double Length)> kinds) : TesterBugTests.Forward(inner)
    {
        public override IReadOnlyList<FrameRow> Frames() => [.. kinds.Select(k => new FrameRow(k.Key, "", "", k.Value.Kind, 0, 0, 0, k.Value.Length, 0, 0))];
    }

    sealed class Sample
    {
        public readonly List<string[]> Members = [], Rows = [];
        public readonly Dictionary<string, Combos.Def> Defs = new(StringComparer.Ordinal);
        public readonly Dictionary<string, List<(string Type, string Step, List<string[]> Rows)>> Cases = new(StringComparer.Ordinal);
        public readonly List<string> Designed = [];
        /// <summary>The factors of the program's "Tributary Area and LLRF" table (model DIA, which DF1 was made from; BU0 was added in DF1 and carries no floor).</summary>
        public readonly List<string[]> Factors = [];
        /// <summary>The live load factors the engineer gave frames in their design overwrites.</summary>
        public readonly List<string[]> Own = [];

        public Sample(string file)
        {
            foreach (var l in File.ReadLines(file))
            {
                var p = l.Split('\t');
                if (p[0] == "M") Members.Add(p[1..]);
                else if (p[0] == "L") Factors.Add(p[1..]);
                else if (p[0] == "O") Own.Add(p[1..]);
                else if (p[0] == "C") { Defs[p[1]] = new(p[1], Combos.Kind(p[2]), p[3..].Select(x => x.Split('*')).Select(x => (x[0], false, D(x[1]))).ToList()); if (p[1][0] == 'U') Designed.Add(p[1]); }
                else if (p[0] == "R") Rows.Add(p[1..]);
                else if (p[0] == "F")
                {
                    if (!Cases.TryGetValue(p[1], out var of)) Cases[p[1]] = of = [];
                    if (of.Count == 0 || of[^1].Type != p[2] || of[^1].Step != p[3]) of.Add((p[2], p[3], []));
                    of[^1].Rows.Add(p[4..]);
                }
            }
            foreach (var (n, d) in Defs.ToList()) Defs[n] = new(n, d.Type, d.Parts.Select(x => (x.Name, Defs.ContainsKey(x.Name), x.Factor)).ToList());
        }

        public static NumericResults.Read Read(List<(string[] Row, string Type)> rows)
        {
            var r = new NumericResults.Read { Rows = rows.Count };
            r.Texts.Add(("Obj", rows.Select(x => x.Row[0]).ToArray()));
            r.Texts.Add(("Elm", rows.Select(x => x.Row[0]).ToArray()));
            r.Texts.Add(("StepType", rows.Select(x => x.Type).ToArray()));
            r.Numbers.Add(("ObjSta", rows.Select(x => D(x.Row[1])).ToArray()));
            r.Numbers.Add(("ElmSta", rows.Select(x => D(x.Row[1])).ToArray()));
            r.Numbers.Add(("StepNum", rows.Select(_ => 0.0).ToArray()));
            for (var k = 0; k < 6; k++) { var at = k; r.Numbers.Add((F6[k], rows.Select(x => D(x.Row[2 + at])).ToArray())); }
            return r;
        }

        /// <summary>A load case as the results folder keeps it: of several steps its largest and its smallest.</summary>
        public NumericResults.Read Kept(string c)
        {
            var of = Cases[c];
            if (of.Count == 1) return Read(of[0].Rows.Select(r => (r, of[0].Type == "Max" ? "Max" : "")).ToList());
            string[] End(int i, bool max) => [of[0].Rows[i][0], of[0].Rows[i][1], .. Enumerable.Range(2, 6).Select(k => of.Select(s => D(s.Rows[i][k])).ToList()).Select(v => (max ? v.Max() : v.Min()).ToString("R", Inv))];
            return Read([.. Enumerable.Range(0, of[0].Rows.Count).Select(i => (End(i, true), "Max")), .. Enumerable.Range(0, of[0].Rows.Count).Select(i => (End(i, false), "Min"))]);
        }

        public IReadOnlyList<NumericResults.Read> Steps(string c) => Cases[c].Count < 2 ? [] : [.. Cases[c].Select(s => Read(s.Rows.Select(r => (r, "")).ToList()))];

        /// <summary>The model's own load patterns, load cases and combinations, as its text has them.</summary>
        public StructuralModel Model(Func<string, string>? type = null)
        {
            var m = new StructuralModel();
            foreach (var c in Cases.Keys)
            {
                m.LoadPatterns.Add(new LoadPattern { Name = c, Type = type?.Invoke(c) ?? (c switch { "Dead" => "Dead", "SDL" => "Super Dead", "LIV" => "Live", "LRF" => "Roof Live", "LI2" => "Reducible Live", "EQ" => "Seismic", "WA" => "Wind", _ => "Other" }) });
                var lines = c.StartsWith("SP", StringComparison.Ordinal) ? new List<List<string>> { new() { "TYPE", "\"Response Spectrum\"" }, new() { "ACCEL", "\"U1\"", "FUNC", "\"F\"", "SF", "1" } }
                    : [["TYPE", c.StartsWith("NG", StringComparison.Ordinal) ? "\"Nonlinear Static\"" : c.StartsWith("TH", StringComparison.Ordinal) ? "\"Linear Modal History\"" : "\"Linear Static\""], ["LOADPAT", $"\"{c}\"", "SF", "1"]];
                m.LoadCases.Add(new LoadCase { Name = c, Lines = lines });
            }
            foreach (var (n, _) in Defs) m.Combos.Add(new LoadCombo { Name = n, Lines = n[0] == 'U' ? [["TYPE", "\"Linear Add\""], ["DESIGN", "\"Steel\"", "COMBOTYPE", "\"Strength\""], ["DESIGN", "\"Composite\"", "COMBOTYPE", "\"Strength\""], ["DESIGN", "\"Concrete\"", "COMBOTYPE", "\"Strength\""]] : [["TYPE", "\"Linear Add\""]] });
            return m;
        }
    }

    static string Small => Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples/design-forces.tsv");
    static readonly string[] Names = ["Design Forces - Beams", "Design Forces - Columns", "Design Forces - Braces"];

    static JsonObject Content(Sample s, string method = "Step-by-Step - All")
    {
        static JsonObject T(string[] fields, IEnumerable<string[]> rows) => new() { ["fields"] = new JsonArray(fields.Select(f => (JsonNode)f).ToArray()), ["rows"] = new JsonArray(rows.Select(r => (JsonNode)new JsonArray(r.Select(x => (JsonNode)x).ToArray())).ToArray()) };
        var composite = s.Members.Where(m => m[2].StartsWith("CB", StringComparison.Ordinal)).ToList();
        var steel = s.Members.Where(m => m[2][^1] % 2 == 0 && m[3] != "Columns" || m[3] == "Braces").ToList(); // the columns are concrete, as in the program
        return new()
        {
            ["manifest"] = new JsonObject { ["left_out_for_time"] = new JsonArray("Design Forces - Beams", "Design Forces - Columns", "Design Forces - Braces", "Pier Forces") },
            ["tables"] = new JsonObject
            {
                // a column that leans is a brace by its shape (Frames below) and a column to the program
                ["Frame Assignments - Summary"] = T(["Story", "Label", "UniqueName", "Type"], s.Members.Select(m => new[] { m[0], m[1], m[2], m[3].TrimEnd('s') })),
                // some of them one design, some the other: a design's table has a row for each station
                ["Steel Frame Design Summary - AISC 360-16"] = T(["Story", "Label", "UniqueName", "DesignSect"], steel.Select(m => new[] { m[0], m[1], m[2], "S" })),
                ["Composite Beam Design Summary - AISC 360-16"] = T(["Story", "Label", "UniqueName", "DesignSect"], composite.Select(m => new[] { m[0], m[1], m[2], "S" })),
                ["Concrete Beam Design Summary - ACI 318-19"] = T(["Story", "Label", "UniqueName", "Station"], s.Members.Except(steel).Except(composite).Where(m => m[3] == "Beams").SelectMany(m => new[] { new[] { m[0], m[1], m[2], "0" }, [m[0], m[1], m[2], "1"] })),
                ["Concrete Column Design Summary - ACI 318-19"] = T(["Story", "Label", "UniqueName", "Station"], s.Members.Except(steel).Except(composite).Where(m => m[3] == "Columns").Select(m => new[] { m[0], m[1], m[2], "0" })),
                ["Tributary Area and LLRF"] = T(["Story", "Label", "UniqueName", "Type", "TribArea", "LLRF"], s.Factors.Select(f => new[] { "", "", f[0], f[1], "0", f[2] })),
                ["Steel Frame Design Preferences - AISC 360-16"] = T(["MultiMethod", "PatLLF"], [[method, "0.75"]]),
                ["Concrete Frame Design Preferences - ACI 318-19"] = T(["MultiMethod", "PatLLF"], [[method, "0.75"]]),
            },
        };
    }

    static void With(string file, Action<Sample, string, List<string>> work)
    {
        var s = new Sample(file);
        var folder = Path.Combine(Path.GetTempPath(), "cpm-design-forces-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var cases = s.Cases.Keys.ToList();
            for (var c = 0; c < cases.Count; c++) NumericResults.Keep(folder, "FrameForce", c, s.Kept(cases[c]));
            File.WriteAllText(Path.Combine(folder, "index.json"), new JsonObject { ["stamp"] = "S", ["cases"] = new JsonArray(cases.Select(c => (JsonNode)c).ToArray()), ["calls"] = new JsonArray("FrameForce") }.ToJsonString());
            work(s, folder, cases);
        }
        finally { Directory.Delete(folder, true); }
    }

    static List<string> Make(Sample s, string folder, JsonObject content, StructuralModel? model = null) =>
        DesignForces.Make(new Link(new OfflineEtabs(), s.Members.ToDictionary(m => m[2], m => (m[3] == "Columns" ? "brace" : m[3].TrimEnd('s').ToLowerInvariant(), D(m[4])))), content, folder, new HashSet<string> { "FrameForce" }, model ?? s.Model(), s.Defs);

    /// <summary>Every row of the program's against ours: member, set, station and the six forces, to the table's four decimals.</summary>
    static int Same(Sample s, string folder, List<string> cases, double close = 1.01e-4)
    {
        var (rows, off) = (0, new List<string>());
        foreach (var name in Names.Where(n => s.Members.Exists(m => n.EndsWith(m[3], StringComparison.Ordinal))))
            foreach (var c in s.Designed)
            {
                var reduced = s.Defs[c].Parts.Any(p => p.Name is "LT"); // the program's table gives a factor to six decimals, its own axial force has all of it
                var (notes, served) = (new List<string>(), new List<string>());
                var t = DesignForces.Table(folder, "S", cases, name, [c], notes, served, false, s.Defs, s.Steps);
                Check(served.SequenceEqual([c]) && notes.Count == 0, $"{name} {c}: {string.Join(" / ", notes)}");
                Check(t["fields"]!.AsArray()[1]!.ToString() == name["Design Forces - ".Length..^1], "the second field is the member's");
                var mine = t["rows"]!.AsArray().Select(r => r!.AsArray().Select(v => v!.ToString()).ToArray()).GroupBy(r => r[2]).ToDictionary(g => g.Key, g => g.ToList());
                var theirs = s.Rows.Where(r => r[0] == name["Design Forces - ".Length..] && r[4][..r[4].LastIndexOf('-')] == c).Select(r => r[1..]).GroupBy(r => r[2]).ToDictionary(g => g.Key, g => g.ToList());
                Check(mine.Count == theirs.Count, $"{name} {c}: {mine.Count} members, not {theirs.Count}");
                foreach (var (m, want) in theirs)
                {
                    Check(mine[m].Count == want.Count, $"{name} {c} {m}: {mine[m].Count} rows, not {want.Count}");
                    for (var i = 0; i < want.Count; i++)
                    {
                        rows++;
                        var (a, b) = (mine[m][i], want[i]);
                        // the sample's numbers have nine figures, the table's four decimals
                        if (!a[..4].SequenceEqual(b[..4]) || Enumerable.Range(4, 7).Any(k => Math.Abs(D(a[k]) - D(b[k])) > close + (reduced && k == 5 ? 1e-6 : 2e-8) * Math.Abs(D(b[k])))) off.Add(string.Join(" ", a) + " not " + string.Join(" ", b));
                    }
                }
            }
        Check(off.Count == 0, $"{off.Count} of {rows} rows differ: {string.Join(" / ", off.Take(6))}");
        return rows;
    }

    /// <summary>
    /// Four of the 145 design combinations of our small model W78t (ETABS 23.2): live load that is reduced, a wind of 12 steps, a second wind and a spectrum. The file has the
    /// forces of their load cases and ETABS's own rows of both tables (fault F105, 2027-01-02).
    /// </summary>
    static void Walls()
    {
        var model = new StructuralModel(); var defs = new Dictionary<string, Combos.Def>(StringComparer.Ordinal); var tables = new JsonObject(); JsonArray? rows = null;
        foreach (var p in File.ReadLines(Path.Combine(Path.GetDirectoryName(Small)!, "wall-design-forces.tsv")).Select(l => l.Split('\t')))
            switch (p[0])
            {
                case "C": defs[p[1]] = new(p[1], p[2], [.. p[3..].Select(x => x.Split('*')).Select(x => (x[0], false, D(x[1])))]); break;
                case "L":
                    if (p[2].Length > 0) model.LoadPatterns.Add(new LoadPattern { Name = p[1], Type = p[2] });
                    model.LoadCases.Add(new LoadCase { Name = p[1], Lines = [["TYPE", $"\"{p[3]}\""], p[2].Length > 0 ? ["LOADPAT", $"\"{p[1]}\"", "SF", "1"] : ["ACCEL", "\"U1\"", "FUNC", "\"F\"", "SF", "1"]] });
                    break;
                case "T": tables[p[1]] = new JsonObject { ["fields"] = new JsonArray([.. p[2..].Select(f => (JsonNode)f)]), ["rows"] = rows = [] }; break;
                default: rows!.Add((JsonNode)new JsonArray([.. p[1..].Select(f => (JsonNode)f)])); break;
            }
        string[] names = ["Design Forces - Piers", "Design Forces - Spandrels"];
        var theirs = names.ToDictionary(n => n, n => tables[n]!.AsObject()["rows"]!.AsArray().Select(r => r!.AsArray().Select(v => v!.ToString()).ToArray()).ToList());
        var fields = names.ToDictionary(n => n, n => tables[n]!["fields"]!.ToJsonString());
        foreach (var n in names) tables.Remove(n);
        var content = new JsonObject { ["manifest"] = new JsonObject { ["left_out_for_time"] = new JsonArray([.. names.Select(n => (JsonNode)n)]) }, ["tables"] = tables };
        var folder = Path.Combine(Path.GetTempPath(), "cpm-wall-forces-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(Path.Combine(folder, "index.json"), new JsonObject { ["stamp"] = "S", ["cases"] = new JsonArray("Dead"), ["calls"] = new JsonArray("FrameForce") }.ToJsonString());
            var said = DesignForces.Make(new Link(new OfflineEtabs(), []), content, folder, new HashSet<string>(), model, defs);
            Check(content["manifest"]!["left_out_for_time"] is null && content["manifest"]!["deferred"]!.AsArray().Count == 2, string.Join(" / ", said));
            foreach (var n in names)
            {
                var notes = new List<string>();
                var t = NumericResults.Tables(folder, "S", [n], [.. defs.Keys], notes, [], defs)![n]!;
                Check(t["fields"]!.ToJsonString() == fields[n] && notes.Count == 0, $"{n}: {t["fields"]!.ToJsonString()} {string.Join(" / ", notes)}");
                var left = theirs[n].ToDictionary(r => string.Join(" ", r.Take(4)));
                foreach (var r in t["rows"]!.AsArray().Select(r => r!.AsArray().Select(v => v!.ToString()).ToArray()))
                {
                    Check(left.Remove(string.Join(" ", r.Take(4)), out var own), $"{n}: {string.Join(" ", r)} is no row of ETABS's");
                    // the load cases' forces have two decimals in the table they come from
                    var most = own![4..].Max(v => Math.Abs(D(v)));
                    for (var i = 4; i < 10; i++) Check(Math.Abs(D(r[i]) - D(own[i])) <= 0.06 + 2e-7 * most, $"{n}: {string.Join(" ", r)} not {string.Join(" ", own)}");
                }
                Check(left.Count == 0, $"{n}: {left.Count} rows missing");
            }
        }
        finally { Directory.Delete(folder, true); }
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("design forces of piers and spandrels are added up from the pier and spandrel forces as ETABS lists them (fault F105, 2027-01-02)", Walls);
        yield return ("tables worked out in a Run: only a proof is read of the program, and one other value there brings its whole table (fault F105, 2027-01-02)", () =>
        {
            string[] fields = ["OutputCase", "CaseType", "StepType", "StepNumber", "FX"];
            var cases = Enumerable.Range(1, 12).Select(i => $"P{i}").ToList(); var combos = Enumerable.Range(1, 12).Select(i => $"U{i}").ToList();
            var defs = combos.Select((c, i) => new Combos.Def(c, "linear", [($"P{i + 1}", false, 2)])).ToDictionary(d => d.Name);
            List<string[]> All(double more) => [.. cases.Select((c, i) => new[] { c, "LinStatic", "", "", (i + more).ToString(Inv) }), .. combos.Select((c, i) => new[] { c, "Combination", "", "", (2 * (i + more)).ToString(Inv) })];
            var mine = new TableData(fields, [.. All(1).Where(r => r[0] is not "P3")]);
            foreach (var wrong in new[] { false, true })
            {
                var asked = new List<string>();
                var w = new WorkedTables(_ => mine, CsiProgram.Etabs, defs);
                var t = w.Take("Base Reactions", cases, combos, (c, k) => { asked.AddRange(c.Concat(k)); return new(["OutputCase", "CaseType", "FX"], [.. All(wrong ? 1.5 : 1).Where(r => asked.Contains(r[0])).Select(r => new[] { r[0], r[1], r[4] })]); });
                Check(asked.Contains("P3") && asked.Count is > 2 and < 6, "what was not made and a proof of each kind: " + string.Join(" ", asked));
                if (wrong) Check(t is null && w.Proven.Count == 0 && w.Said["Base Reactions"].Contains("read in full", StringComparison.Ordinal), "a value that differs: the whole table is read");
                else Check(t!.Rows.Select(r => r[0] + " " + r[^1]).SequenceEqual(All(1).Select(r => r[0] + " " + r[4])) && w.Proven.Single() == "Base Reactions", "the program's rows in its order: " + string.Join("; ", t!.Rows.Select(r => string.Join(" ", r))));
            }
        });
        yield return ("design forces of beams, columns and braces are made from the frame forces as ETABS lists them: steps, live load by turns, spectra, envelopes", () => With(Small, (s, folder, cases) =>
        {
            var content = Content(s);
            var said = Make(s, folder, content);
            Check(said.Count == 1 && said[0].Contains("made from the frame forces", StringComparison.Ordinal), string.Join(" / ", said));
            Check(content["manifest"]!["left_out_for_time"]!.AsArray().Single()!.ToString() == "Pier Forces" && content["manifest"]!["deferred"]!.AsArray().Count == 3, content["manifest"]!.ToJsonString());
            Check(Names.All(n => DesignForces.Serves(folder, "S", n)) && !DesignForces.Serves(folder, "other", Names[0]) && !DesignForces.Serves(folder, "S", "Design Forces - Piers"), "the three tables of this analysis are shown from the folder");
            Check(Same(s, folder, cases) > 4000, "every row was compared");
            // steps that were not kept one by one: said, never the largest and smallest in their place
            var without = new List<string>();
            DesignForces.Table(folder, "S", cases, Names[0], ["U11"], without, [], false, s.Defs, _ => []);
            Check(without.Single().Contains("a set for each step of WA", StringComparison.Ordinal), string.Join(" / ", without));
            // the way the Viewer asks; a load case was not designed for
            var (notes, served) = (new List<string>(), new List<string>());
            var t = NumericResults.Tables(folder, "S", [Names[0]], ["U01", "Dead", "WA"], notes, served, s.Defs)![Names[0]]!;
            Check(t["rows"]!.AsArray().Count > 0 && served.Count == 3 && notes.Single().Contains("no rows for Dead, WA: no design of these members took them", StringComparison.Ordinal), string.Join(" / ", notes));
        }));

        // B9 of the model "design-engine" (ETABS 23.2, 2027-01-02): the only composite beam with live load of all the samples. ETABS takes 0.75 of the live load by
        // turns, in shear and moment; it was taken whole here, after a beam without live load. The forces it is made from have the table's four decimals only.
        yield return ("design forces of a composite beam take 0.75 of its live load by turns, as ETABS does (F19, 2027-01-02)", () => With(Path.Combine(Path.GetDirectoryName(Small)!, "design-forces-composite-live.tsv"), (s, folder, cases) =>
        {
            Make(s, folder, Content(s));
            Check(Same(s, folder, cases, 3e-4) == 45, "every row was compared");
            // a code whose factor can be changed has it in the model's text
            var m = s.Model();
            m.UnparsedLines["COMPOSITE DESIGN PREFERENCES"] = ["  COMPOSITEPREFERENCE  CODE \"AISC 360-05\"", "  COMPOSITEPREFERENCE  SHORED \"NO\"  %MIDDLERANGE 70  PATTERNLLF 0.6  SRLIMIT 1"];
            File.Delete(Path.Combine(folder, "design forces.json"));
            Make(s, folder, Content(s), m);
            Check(JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "design forces.json")))!["tables"]!.AsObject().SelectMany(t => t.Value!.AsArray()).Single()!["pattern"]!.GetValue<double>() == 0.6, "the factor of the model's text");
        }));

        yield return ("design forces of an envelope turn at the station nearest to the middle of the whole member, its stiff ends too (the large model, 2027-01-01)", () =>
        {
            void At(double length, double turn, params double[] stations) => Check(stations[DesignForces.Turn(stations, length)] == turn && (turn == stations[0] || stations[DesignForces.Turn(stations, length) - 1] < turn), $"{length}: {stations[DesignForces.Turn(stations, length)]}, not {turn}");
            At(5.4, 2.7, 0, 2.7, 5.4);
            At(7.2, 3.15, 0, 3.15, 6.3);
            At(2.5, 0.9331, 0, 0.4666, 0.9331);
            At(2.5, 0.002, 0, 0.002);
            At(7.2, 3.6, 0, 0.9, 0.9, 1.8, 1.8, 2.7, 2.7, 3.15, 3.6, 3.6, 4.5, 4.5, 5.4, 5.4, 6.3, 6.3, 6.3001);
            At(4.8, 1.95, 0, 0.96, 0.96, 1.92, 1.92, 1.95, 2.88, 2.88, 3.84, 3.84, 3.9001);
            At(9.75, 4.875, 0, 0.975, 0.975, 1.95, 1.95, 2.925, 2.925, 3.7256, 3.9, 3.9, 4.875, 4.875, 5.85, 5.85, 6.825, 6.825, 7.4511);
        });

        yield return ("design forces whose rule is not known are named and not given: a live load that is reduced, steps taken another way", () => With(Small, (s, folder, cases) =>
        {
            Make(s, folder, Content(s, "Another Way"), s.Model(c => c == "LRF" ? "Reducible Live" : c == "PU" ? "Snow" : null!));
            List<string> Notes(string c, int served, string? table = null) { var (n, g) = (new List<string>(), new List<string>()); DesignForces.Table(folder, "S", cases, table ?? Names[0], [c], n, g, false, s.Defs, s.Steps); Check(g.Count == served, c + ": " + string.Join(" / ", n)); return n; }
            Check(Notes("U03", 1).Count == 0, "beams whose factor is 1");
            Check(Notes("U03", 1, Names[1]).Count == 0, "live loads beside each other, one of them reduced, in no combination of their own (known since REF6, 2027-01-01)");
            Check(Notes("U10", 0).Single().Contains("\"Another Way\"", StringComparison.Ordinal), "steps");
            Check(Notes("U04", 1).Count == 0, "a snow load beside live load (known since RX2, 2027-01-01)");
            Check(Notes("U01", 1).Count == 0, "and the others are given");

            // the factors not read, or a factor of the engineer's own for a frame that is not known: said
            void Said(string why, Action<JsonObject, StructuralModel> change) { var (content, model) = (Content(s), s.Model()); change(content, model); Make(s, folder, content, model); Check(Notes("U02", 0).Single().Contains("a live load that is reduced, by a factor", StringComparison.Ordinal), why); }
            Said("no table", (c, _) => c["tables"]!.AsObject().Remove("Tributary Area and LLRF"));
            Said("an overwrite of a frame that is not in the table", (c, _) => c["tables"]!["Concrete Column Overwrites - ACI 318-19"] = new JsonObject { ["fields"] = new JsonArray("UniqueName", "LLRF"), ["rows"] = new JsonArray(new JsonArray("None", "0.8")) });

            // a load case of a dead load with live loads beside it (the large model's steel): nothing of its own, but beside a live load it was not seen
            var mixed = s.Model();
            mixed.LoadCases.Single(c => c.Name == "Dead").Lines.Add(["LOADPAT", "\"LIV\"", "SF", "1"]);
            Make(s, folder, Content(s), mixed);
            Check(Notes("U11", 1).Count == 0, "a case of dead and live loads without a live load beside it");
            Check(Notes("U01", 1).Single().Contains("not proven", StringComparison.Ordinal), "and with one");
        }));

        // REF6 of ETABS 23.2 (2027-01-01): what stands in the combination itself is reduced, a load case of a reducible live load or the whole of a
        // combination that holds one; a column's axial force only, all of a beam's. The load cases' forces in the sample are solved from the plain
        // combinations' rows of four decimals, so the rest is held to two thousandths.
        foreach (var (method, file) in new[] { ("Step-by-Step", "design-forces-reduced.tsv"), ("Envelopes", "design-forces-envelopes.tsv") })
            yield return ($"design forces with a live load that is reduced on columns and beams of concrete and steel, steps taken by {method}", () => With(Path.Combine(Path.GetDirectoryName(Small)!, file), (s, folder, cases) =>
            {
                Make(s, folder, Content(s, method));
                Check(Same(s, folder, cases, 2e-3) > 300, "every row was compared");
            }));
        // RX2 of ETABS 23.2 (2027-01-01): snow beside a live load leaves the turns out, temperature and other loads do not; a combination in the combination that holds a live
        // load is live load as a whole, and one two deep is neither that nor reduced. The load cases' forces are the program's own, to four decimals.
        yield return ("design forces with snow, temperature, other loads, combinations in combinations two deep, and beams and columns the live load bends up between their ends", () => With(Path.Combine(Path.GetDirectoryName(Small)!, "design-forces-kinds.tsv"), (s, folder, cases) =>
        {
            Make(s, folder, Content(s), s.Model(c => c switch { "SN" => "Snow", "TE" => "Temperature", "LUP" => "Live", _ => null! }));
            Check(Same(s, folder, cases, 2e-3) > 500, "every row was compared");
        }));
        // RX5 and RX6 of ETABS 23.2 (2027-01-01): a composite beam's eight sets leave a nonlinear case out, its sets for each step have it; by Last Step a nonlinear case counts
        // with its last step and a wind or earthquake of several steps with nothing.
        foreach (var (method, file) in new[] { ("Step-by-Step - All", "design-forces-nonlinear.tsv"), ("Last Step", "design-forces-last-step.tsv") })
            yield return ($"design forces with a nonlinear case of a concrete beam and a composite beam, steps taken by {method}", () => With(Path.Combine(Path.GetDirectoryName(Small)!, file), (s, folder, cases) =>
            {
                Make(s, folder, Content(s, method));
                Check(Same(s, folder, cases, 2e-3) > 300, "every row was compared");
            }));
        // GB2 of ETABS 23.2 (2027-01-01): by Last Step a time history counts by its last step beside dead, live, wind, earthquake, a nonlinear case or another history.
        // CPM_DESIGN_FORCES_TH=file holds all of its members against it in the same way.
        foreach (var file in new[] { Path.Combine(Path.GetDirectoryName(Small)!, "design-forces-history.tsv"), Environment.GetEnvironmentVariable("CPM_DESIGN_FORCES_TH") })
            if (file is { Length: > 0 })
                yield return ($"design forces with a time history, steps taken by Last Step ({Path.GetFileNameWithoutExtension(file)})", () => With(file, (s, folder, cases) =>
                {
                    Make(s, folder, Content(s, "Last Step"));
                    var rows = Same(s, folder, cases, 2e-3);
                    Check(rows > 500, "every row was compared");
                    Console.WriteLine($"  {rows} rows");
                }));
        // RX8 and RX9 of ETABS 23.2 (2027-01-01): a live load factor of the engineer's own, in a frame's design overwrites, stands in for the program's; with Application to
        // Columns: All Forces/Components a column's moments and shears are reduced with its axial force.
        foreach (var (every, file) in new[] { (false, "design-forces-own-factor.tsv"), (true, "design-forces-all-of-columns.tsv") })
            yield return ($"design forces with a live load factor of the engineer's own, on {(every ? "all of a column's forces" : "a column's axial force")}", () => With(Path.Combine(Path.GetDirectoryName(Small)!, file), (s, folder, cases) =>
            {
                var (content, model) = (Content(s), s.Model());
                content["tables"]!["Concrete Column Overwrites - ACI 318-19"] = new JsonObject { ["fields"] = new JsonArray("UniqueName", "LLRF"), ["rows"] = new JsonArray([.. s.Own.Select(o => (JsonNode)new JsonArray(o[0], o[1]))]) };
                if (every) model.Controls.Add("  RLLF  METHOD \"ASCE7-10\"  USEDEFAULTMIN \"YES\"  COLUMNALLFORCES \"YES\"  ");
                Make(s, folder, content, model);
                Check(Same(s, folder, cases, 2e-3) > 90, "every row was compared");
            }));
        // W78t of ETABS 23.2: the joints and combinations of its saved run copy, and ETABS's own table of it (fault F105, 2027-01-02).
        yield return ("punching: the whole table is made from the saved model as the program gives it, in its order, and not when one value of the proof differs", () =>
        {
            var samples = Path.GetDirectoryName(Small)!;
            SavedPunching saved;
            using (var packed = new System.IO.Compression.GZipStream(File.OpenRead(Path.Combine(samples, "punching-saved.bin.gz")), System.IO.Compression.CompressionMode.Decompress)) saved = SavedPunching.Read(packed)!;
            var tables = new List<TableData>();
            foreach (var line in File.ReadLines(Path.Combine(samples, "punching-saved.tsv")))
                if (line[0] == '#') tables.Add(new TableData(line[1..].Split('\t'), new List<string[]>())); else ((List<string[]>)tables[^1].Rows).Add(line.Split('\t'));
            var (own, labels) = (tables[0], tables[1]);
            var points = saved.Joints.Select(j => new PointRow(j.Name, j.X, j.Y, 0)).ToList();
            var ask = PunchingTable.Proof(saved.Joints).Select(j => j.Name).ToList();
            Check(ask.Count == 8, $"{ask.Count} joints are asked for");
            var made = PunchingTable.Make(saved, labels, points, own, ask, "mm", out var said);
            Check(made is not null, said);
            Check(made!.Rows.Count == 36 && made.Rows.Zip(own.Rows).All(p => p.First.SequenceEqual(p.Second)), "every row is the program's: " + string.Join(" | ", made.Rows.Zip(own.Rows).Where(p => !p.First.SequenceEqual(p.Second)).Take(2).Select(p => string.Join(",", p.First) + " for " + string.Join(",", p.Second))));
            // the same shown in kN and m
            var inMetres = own.Rows.Select(r => r.ToArray()).ToList();
            foreach (var r in inMetres)
                foreach (var (name, by, digits) in new[] { ("GlobalX", 1e-3, 5), ("GlobalY", 1e-3, 5), ("ShrStrMax", 0, 2), ("ShrStrCap", 0, 2), ("Mu2", 1e-6, 4), ("Mu3", 1e-6, 4), ("Vu", 1e-3, 4), ("UnbalMu2", 1e-6, 4), ("UnbalMu3", 1e-6, 4), ("Depth", 1e-3, 3), ("Perimeter", 1e-3, 4) })
                    if (own.Fields.ToList().IndexOf(name) is var c && r[c].Length > 0)
                        r[c] = name == "ShrStrMax" ? "1208.45" : name == "ShrStrCap" ? "1308.19" : Math.Round(double.Parse(r[c], System.Globalization.CultureInfo.InvariantCulture) * by, digits).ToString(System.Globalization.CultureInfo.InvariantCulture);
            var metres = PunchingTable.Make(saved, labels, [.. points.Select(p => new PointRow(p.Name, p.X / 1000, p.Y / 1000, 0))], new TableData(own.Fields, inMetres), ask, "m", out said);
            Check(metres is not null && metres.Rows.Zip(inMetres).All(p => p.First.SequenceEqual(p.Second)), "in kN and m: " + said);
            // one other value, and another combination
            foreach (var (column, other) in new[] { ("Ratio", "0.923758"), ("Mu3", "14698366.01"), ("Combo", "DSlbS2"), ("NumRails", "4") })
            {
                var changed = own.Rows.Select(r => r.ToArray()).ToList();
                changed.Last(r => r[own.Fields.ToList().IndexOf("Ratio")].Length > 0)[own.Fields.ToList().IndexOf(column)] = other;
                Check(PunchingTable.Make(saved, labels, points, new TableData(own.Fields, changed), ask, "mm", out said) is null, $"another {column} is seen");
            }
            // the program writes the list once for each combination shown
            Check(PunchingTable.Once(new TableData(own.Fields, [.. own.Rows, .. own.Rows, .. own.Rows])).Rows.Count == 36 && PunchingTable.Once(own).Rows.Count == 36, "the list is taken once");
        });
        if (Environment.GetEnvironmentVariable("CPM_DESIGN_FORCES6") is { Length: > 0 } whole)
            foreach (var (method, file) in new[] { ("Step-by-Step - All", "f1.tsv"), ("Envelopes - All", "f2.tsv") })
                yield return ($"design forces of the whole of REF6, {method}", () => With(Path.Combine(whole, file), (s, folder, cases) => { Make(s, folder, Content(s, method)); Console.WriteLine($"  {Same(s, folder, cases, 2e-3)} rows"); }));

        if (Environment.GetEnvironmentVariable("CPM_DESIGN_FORCES") is { Length: > 0 } real)
            yield return ("design forces of the whole model, row for row", () => With(real, (s, folder, cases) => { Make(s, folder, Content(s)); Console.WriteLine($"  {Same(s, folder, cases)} rows"); }));
    }
}
