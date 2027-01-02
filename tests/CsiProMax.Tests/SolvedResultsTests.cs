using System.IO.Compression;
using System.Reflection;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;

/// <summary>
/// A run's joint and member results worked out from the program's own displacements (SolvedResults; Ahmed 2026-12-23:
/// "you click run then it returns the results in no time"), against ETABS 23.2's own numbers of a small model we made:
/// one floor, a wall and frames, 76 joints, with a P-delta start case (samples/solved-m5.zip: the analysis files and
/// what ETABS's API gave for them, to 12 digits).
/// </summary>
static partial class SolvedResultsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static readonly string[] Cases = ["Dead", "Live", "PX", "Modal", "P-DELTA"];
    static readonly string[] Worked = ["Dead", "Live", "PX"];
    static readonly string[] Members = ["FrameForce", "FrameJointForce", "AreaForceShell", "AreaStressShell", "AreaStrainShell", "AreaJointForceShell"];
    internal static readonly string[] Calls = ["JointDispl", "JointReact", .. Members];

    /// <summary>The model's own two combinations, as its .e2k has them.</summary>
    internal static readonly CsiProMax.Model.LoadCombo[] Combinations =
    [
        new() { Name = "LIN", Lines = [["TYPE", "\"Linear Add\""], ["LOADCASE", "\"Dead\"", "SF", "1.2"], ["LOADCASE", "\"Live\"", "SF", "1.6"], ["LOADCASE", "\"PX\"", "SF", "1"]] },
        new() { Name = "ENV", Lines = [["TYPE", "\"Envelope\""], ["LOADCASE", "\"Dead\"", "SF", "1"], ["LOADCASE", "\"PX\"", "SF", "1"]] },
    ];

    /// <summary>The same two of the SAP2000 model, whose load cases are named in capitals.</summary>
    static readonly CsiProMax.Model.LoadCombo[] SapCombinations =
    [
        new() { Name = "LIN", Lines = [["TYPE", "\"Linear Add\""], ["LOADCASE", "\"DEAD\"", "SF", "1.2"], ["LOADCASE", "\"LIVE\"", "SF", "1.6"], ["LOADCASE", "\"PX\"", "SF", "1"]] },
        new() { Name = "ENV", Lines = [["TYPE", "\"Envelope\""], ["LOADCASE", "\"DEAD\"", "SF", "1"], ["LOADCASE", "\"PX\"", "SF", "1"]] },
    ];

    /// <summary>The combinations, linear and envelope, built from the load cases are the program's own, row by row.</summary>
    static void Same(ETABSv1.SolvedFake fake, string results, Dictionary<string, Combos.Def> defs, string[] cases)
    {
        foreach (var call in new[] { "JointDispl", "JointReact", "FrameForce", "AreaForceShell" })
            foreach (var combo in new[] { "LIN", "ENV" })
            {
                var built = Combos.Build(call, combo, defs, c => NumericResults.Load(results, call, Array.IndexOf(cases, c)));
                var (fields, rows) = fake.Rows(call, [combo]);
                // Each row by its element, joint, station and Max or Min: the program lists an envelope's in its own order.
                var keys = new[] { "Elm", "PointElm", "ElmSta", "StepType" }.Where(f => fields.Contains(f)).ToArray();
                string Said(string f, string v) => f == "ElmSta" ? ETABSv1.SolvedFake.Number(v).ToString("F6", System.Globalization.CultureInfo.InvariantCulture) : f == "StepType" && v == "Single Value" ? "" : v;
                var seen = new Dictionary<string, int>();
                string Nth(string key) => key + "#" + (seen[key] = seen.GetValueOrDefault(key) + 1);
                var theirs = rows.ToDictionary(r => Nth(string.Join("|", keys.Select(k => Said(k, r[Array.IndexOf(fields, k)])))));
                seen.Clear();
                Check(built.Rows == rows.Count, $"{call} {combo}: {built.Rows} rows, the program gave {rows.Count}");
                foreach (var name in SolvedResults.Fields[call].Names.Take(SolvedResults.Fields[call].Worked))
                {
                    var mine = built.Numbers.First(n => n.Name == name).Values;
                    var k = Array.IndexOf(fields, name);
                    var big = rows.Max(r => Math.Abs(ETABSv1.SolvedFake.Number(r[k])));
                    seen.Clear();
                    for (var i = 0; i < built.Rows; i++)
                    {
                        var key = Nth(string.Join("|", keys.Select(f => f == "ElmSta" ? built.Numbers.First(n => n.Name == f).Values[i].ToString("F6", System.Globalization.CultureInfo.InvariantCulture) : built.Texts.First(t => t.Name == f).Values[i])));
                        Check(theirs.TryGetValue(key, out var r), $"{call} {combo}: the program has no row {key}");
                        Check(Math.Abs(mine[i] - ETABSv1.SolvedFake.Number(r![k])) <= 1e-9 * Math.Max(big, 1e-6), $"{call} {combo} {key} {name}: {mine[i]}, the program gave {r[k]}");
                    }
                }
            }
    }

    /// <summary>The model's files in a folder of their own, with the program that answers from what ETABS gave.</summary>
    internal static void With(Action<string, ETABSv1.SolvedFake, ICsiLink> work, string sample = "m5")
    {
        var folder = Path.Combine(Path.GetTempPath(), "cpm-solved-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            ZipFile.ExtractToDirectory(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples", $"solved-{sample}.zip"), folder);
            File.WriteAllBytes(Path.Combine(folder, sample + ".EDB"), new byte[16]);
            var fake = new ETABSv1.SolvedFake(File.ReadLines(Path.Combine(folder, "program.txt")));
            work(folder, fake, new KiloNewtons(new WrappedApi(new MemoryEtabs(), new EtabsApi(fake.Model, typeof(ETABSv1.cSolvedSapModel)))));
        }
        finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
    }

    sealed class KiloNewtons(ICsiLink inner) : TesterBugTests.Forward(inner)
    {
        public override ModelInfo Info() => new("m5.EDB", "23.2.0", "kN", "m", "C", true);
    }

    /// <summary>The small model's own joint tables, as ETABS 23.2 wrote them in N and mm, given in kN and m with the same digits.</summary>
    sealed class JointTablesLink(ICsiLink inner) : TesterBugTests.Forward(inner)
    {
        private readonly Dictionary<string, TableData> _tables = Read();
        public List<string> Asked { get; } = [];
        /// <summary>Changes a value of the program's table.</summary>
        public Func<string, string, string, string, string> Changed = (_, _, _, v) => v;
        /// <summary>A load case it does not come back from, once it has given a table's first.</summary>
        public Func<string, bool> Silent = _ => false;

        private static Dictionary<string, TableData> Read()
        {
            var all = new Dictionary<string, TableData>();
            foreach (var part in File.ReadAllText(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples/joint-tables-m5.txt")).Replace("\r", "").Split("== ", StringSplitOptions.RemoveEmptyEntries))
            {
                var lines = part.TrimEnd('\n').Split('\n');
                var fields = lines[1].Split('\t');
                // the combinations' rows are of the same model's capture in kN and m (2026-12-04)
                if (lines[0].Split(" (combinations")[0] is var of && of != lines[0]) { all[of] = new(all[of].Fields, [.. all[of].Rows, .. lines.Skip(2).Select(l => l.Split('\t'))]); continue; }
                all[lines[0]] = new(fields, lines.Skip(2).Select(l => l.Split('\t').Select((v, i) => v.Length == 0 ? v : fields[i] switch
                {
                    "DispX" or "DispY" or "FX" or "FY" or "FZ" => Power(v, -3), "MX" or "MY" or "MZ" => Power(v, -6), _ => v,
                }).ToArray()).ToList());
            }
            return all;
        }

        private static string Power(string v, int by) => v.Split('E') is var p && p.Length == 2 ? $"{p[0]}E{int.Parse(p[1]) + by}" : $"{v}E{by}";

        public TableData All(string name) => _tables[name];
        public override IReadOnlyList<StoryRow> Stories() => [new("Story2", 6, 3), new("Story1", 3, 3)];
        public override IReadOnlyList<PointRow> Points() => _tables["Joint Assignments - Summary"].Rows.Select(r => new PointRow(r[2], 0, 0, r[0] switch { "Story2" => 6, "Story1" => 3, _ => 0 })).ToList();
        public override TableData ReadTable(string key, IReadOnlyList<string>? cases, IReadOnlyList<string>? combos)
        {
            if (!_tables.TryGetValue(key, out var t)) return base.ReadTable(key, cases, combos);
            if (combos is { Count: > 0 }) cases = combos;
            else if (cases is { Count: > 0 })
            {
                var again = Asked.Any(a => a.StartsWith(key + ":", StringComparison.Ordinal));
                Asked.Add($"{key}: {string.Join(", ", cases)}");
                if (again && Silent(cases[0])) throw new EtabsException("it did not come back");
            }
            var at = t.Fields.ToList().IndexOf("OutputCase");
            return at < 0 ? t : new(t.Fields, t.Rows.Where(r => cases!.Contains(r[at])).Select(r => r.Select((v, i) => Changed(key, t.Fields[i], r[at], v)).ToArray()).ToList());
        }
    }

    internal static NumericResults.Writer Writer(string folder) => new(Path.Combine(folder, "results"), "S", Cases, _ => { }) { YModel = Path.Combine(folder, "m5.EDB") };

    /// <summary>The same for a model said to be SAFE's.</summary>
    static NumericResults.Writer Safe(string folder, string[] cases, string name = "m5", bool write = true)
    {
        if (write) File.WriteAllBytes(Path.Combine(folder, name + ".FDB"), new byte[16]);
        return new(Path.Combine(folder, "results"), "S", cases, _ => { }) { YModel = Path.Combine(folder, name + ".FDB") };
    }

    /// <summary>The largest difference of a load case's rows from ETABS's, each column against its largest value; angles left out.</summary>
    internal static double Worst(string folder, ETABSv1.SolvedFake fake, string call, string loadCase, out bool worked, string[]? cases = null)
    {
        var results = Path.Combine(folder, "results");
        var at = Array.IndexOf(cases ?? Cases, loadCase);
        var here = worked = !NumericResults.InFolder(results, call, at);
        var mine = NumericResults.Load(results, call, at);
        var (fields, rows) = fake.Rows(call, [loadCase]);
        Check(mine.Rows == rows.Count && rows.Count > 0, $"{call} {loadCase}: {mine.Rows} rows, ETABS gave {rows.Count}");
        var worst = 0.0; var all = 0.0; List<(double Big, double Off)> columns = [];
        foreach (var name in mine.Texts.Where(t => t.Name is "Elm" or "PointElm"))
        {
            var k = Array.IndexOf(fields, name.Name);
            for (var i = 0; i < rows.Count; i++) Check(name.Values[i] == rows[i][k], $"{call} {loadCase} row {i + 1}: {name.Name} {name.Values[i]}, ETABS gave {rows[i][k]}");
        }
        foreach (var (name, v) in mine.Numbers)
        {
            if (name.Contains("Angle") || name == "StepNum") continue;
            var k = Array.IndexOf(fields, name);
            // ETABS's API gives the shell strains a thousand times its own table's
            var theirs = rows.Select(r => ETABSv1.SolvedFake.Number(r[k]) / (call == "AreaStrainShell" && here ? 1000 : 1)).ToArray();
            columns.Add((theirs.Max(Math.Abs), theirs.Zip(v).Max(p => Math.Abs(p.First - p.Second))));
        }
        all = columns.Max(c => c.Big);
        foreach (var (big, off) in columns) worst = Math.Max(worst, off / Math.Max(big, 1e-6 * all));
        return worst;
    }

    /// <summary>The load tables taken from a sent model's file, against the ones SAFE exported, value by value.</summary>
    static void SafeLoads(string folder)
    {
        var file = Directory.GetFiles(folder, "*.FDB").Single();
        var m = CsiProMax.ProgramFiles.EdbModel.Read(CsiProMax.ProgramFiles.ProgramFile.Read(file));
        // beside the model, or with every other table in "tables" (scripts/check-safe-results.ps1)
        var tables = Path.Combine(folder, "tables");
        var csv = Directory.GetFiles(Directory.Exists(tables) ? tables : folder, "* Load* Assignments*.csv").ToDictionary(f => Path.GetFileNameWithoutExtension(f), f => File.ReadAllLines(f).Where(l => l.Length > 0).Skip(1).Select(l => l.Split(',')).ToList());
        // the objects SAFE lists: every one of the file
        var ids = CsiProMax.ProgramFiles.EdbObjectIds.OfFile(file).Where(x => x.Value.Name.Length > 0);
        TableData Names(string t) => new(["UniqueName"], ids.Where(x => x.Key.Kind == (t.StartsWith("Frame") ? CsiProMax.ProgramFiles.EdbObjectIds.Kind.Frame : t.StartsWith("Area") ? CsiProMax.ProgramFiles.EdbObjectIds.Kind.Shell : CsiProMax.ProgramFiles.EdbObjectIds.Kind.Joint)).Select(x => new[] { x.Value.Name }).ToList());
        var made = OwnLoads.Of(m, CsiProgram.Safe, m.Units.Force, m.Units.Length, Names, file);
        // and the same in the units SAFE exported them in: its own numbers, every one (2027-01-01)
        var shown = OwnLoads.Of(m, CsiProgram.Safe, "kN", "m", Names, file);
        foreach (var (name, theirs) in csv.Where(x => made.ContainsKey(x.Key)))
        {
            List<string[]> rows = [.. theirs.Select(r => r[..^1]).OrderBy(r => r[0])], ours = [.. shown[name].Rows.OrderBy(r => r[0])];
            Check(rows.Count == ours.Count && rows.Zip(ours).All(p => p.First.Zip(p.Second).All(v => v.First == v.Second || double.TryParse(v.First, System.Globalization.CultureInfo.InvariantCulture, out var a) && double.TryParse(v.Second, System.Globalization.CultureInfo.InvariantCulture, out var b) && Math.Abs(a - b) <= 1e-9 * Math.Abs(a))),
                $"{name} in kN and m: {string.Join(" / ", ours.Select(r => string.Join(",", r)))}, SAFE has {string.Join(" / ", rows.Select(r => string.Join(",", r)))}");
        }
        foreach (var (name, theirs) in csv)
        {
            // a table CSI ProMax takes from SAFE itself is named, not a fault; the five it makes must be there
            if (!made.TryGetValue(name, out var mine)) { Check(name is not ("Joint Loads Assignments - Force" or "Area Load Assignments - Uniform" or "Area Load Assignments - Temperature" or "Frame Loads Assignments - Distributed" or "Frame Loads Assignments - Temperature"), name + " is not made"); Console.WriteLine($"      {name}: read from SAFE"); continue; }
            var rows = theirs.Select(r => r[..^1]).OrderBy(r => r[0]).ToList(); // without the GUID
            var ours = mine!.Rows.OrderBy(r => r[0]).ToList();
            Check(rows.Count == ours.Count && mine.Fields.Count == rows[0].Length, $"{name}: {ours.Count} rows of {mine.Fields.Count}, SAFE has {rows.Count} of {rows[0].Length}");
            // SAFE exported in kN and m, the file is in N and mm: the numbers by their size only
            for (var i = 0; i < rows.Count; i++)
                for (var k = 0; k < rows[i].Length; k++)
                    if (!double.TryParse(rows[i][k], System.Globalization.CultureInfo.InvariantCulture, out var a) || k == 0) Check(rows[i][k] == ours[i][k], $"{name} {mine.Fields[k]}: {ours[i][k]}, SAFE has {rows[i][k]}");
                    else
                    {
                        var b = double.Parse(ours[i][k], System.Globalization.CultureInfo.InvariantCulture);
                        Check(a == 0 ? b == 0 : Math.Log10(b / a) is var p && Math.Abs(p - Math.Round(p)) < 1e-9 && Math.Round(p) is 0 or 3 or -3, $"{name} {mine.Fields[k]}: {b}, SAFE has {a}");
                    }
        }
        Console.WriteLine($"      {string.Join(", ", csv.Select(x => $"{x.Key} ({x.Value.Count})"))}");
    }

    /// <summary>What SAFE's API gave for a sent model, as the solver captures of ETABS and SAP2000 have it.</summary>
    const string ProgramRows = "numeric results.txt";

    /// <summary>
    /// A sent SAFE model's results worked out from its files and set against SAFE's own, every load case of every call;
    /// what is not the same, or stays with SAFE, is named with why.
    /// </summary>
    static void Sent(string folder, bool say = false)
    {
        var name = Path.GetFileNameWithoutExtension(Directory.GetFiles(folder, "*.Y").Single());
        if (Directory.Exists(Path.Combine(folder, "results"))) Directory.Delete(Path.Combine(folder, "results"), true); // of an earlier try
        var fake = new ETABSv1.SolvedFake(File.ReadLines(Path.Combine(folder, ProgramRows)));
        var copy = Path.Combine(folder, name + ".FDB");
        if (!File.Exists(copy)) File.WriteAllBytes(copy, new byte[16]); // only its name is used
        var w = Safe(folder, fake.CasesOf("JointDispl"), name, write: false);
        var link = new KiloNewtons(new WrappedApi(new MemoryEtabs(), new EtabsApi(fake.Model, typeof(ETABSv1.cSolvedSapModel))));
        var calls = Calls.Where(fake.Has).ToArray();
        w.Fast(link, calls); w.Prove(link, true); w.Prove(link, false);
        if (say) foreach (var n in w.SolvedNotes) Console.WriteLine("      " + n);
        Check(w.Solved is not null, string.Join("; ", w.SolvedNotes));
        var left = calls.Where(c => !w.Solved!.Calls.Contains(c) && !w.SolvedNotes.Any(n => n.StartsWith(c + " is read from") && n.Contains("nothing but zeros"))).ToList();
        Check(calls.Length > 0 && left.Count == 0, $"{left.Count} of {calls.Length} calls are not SAFE's: " + string.Join("; ", w.SolvedNotes.Where(n => n.Contains("is read from"))));
        // the run checks one load case of each kind where SAFE's version is proven; here it is every one, the modes too
        var wrong = new List<string>();
        foreach (var call in calls.Where(w.Solved!.Calls.Contains))
            foreach (var c in fake.CasesOf(call).Where(c => c == "Modal" || fake.Loaded(c))) // a nonlinear case and a combination are not worked out
            {
                if (w.Solved.KindOf(call, c) is not { } kind) { if (!w.Solved.EachCase || c != "Modal") wrong.Add($"{call} {c} is not worked out"); continue; }
                if (w.Solved.Prove(call, kind, c, NumericResults.Call(link, call, c)) is { } why) wrong.Add($"{call} {c}: {why}");
                else if (w.Solved.Rest(call) is { Count: > 0 } rest) wrong.Add($"{call} {c}: {string.Join(", ", rest)}");
            }
        Check(wrong.Count == 0, "not SAFE's own: " + string.Join("; ", wrong));
    }

    /// <summary>A load case's joint movements and reactions set to nothing in the program's own files.</summary>
    static void Quiet(string folder, string loadCase, bool reactions = false)
    {
        List<(string File, long From, long Length)> blocks;
        using (var y = CsiProMax.ProgramFiles.RunResults.Open(Path.Combine(folder, "m5.EDB")))
            blocks = y.Case(loadCase).Results.Where(s => !reactions || s.Key == "React").SelectMany(s => s.Value.Select(x => (y.BasePath + y.Families[s.Key], x.Start, x.End - x.Start))).Where(x => File.Exists(x.Item1)).ToList();
        Check(blocks.Count > 0, "the load case has results in the files");
        foreach (var (file, from, length) in blocks)
        {
            using var f = File.OpenWrite(file);
            f.Position = from;
            f.Write(new byte[Math.Min(length, f.Length - from)]);
        }
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("combinations of several nonlinear cases are added from each one's largest and smallest in ETABS, step by step in SAP2000; two time histories step by step in both (RX1 of ETABS 23.2, RS17 of SAP2000 26.3, 2027-01-01)", () =>
        {
            foreach (var target in new[] { "etabs", "sap2000" })
            {
                var m = new CsiProMax.Model.StructuralModel { Target = target };
                foreach (var (n, type) in new[] { ("NLS", "Nonlinear Static"), ("PDG", "Nonlinear Static"), ("H1", "Linear Modal History"), ("H2", "Linear Modal History") }) m.LoadCases.Add(new CsiProMax.Model.LoadCase { Name = n, Lines = [["TYPE", $"\"{type}\""]] });
                var defs = new Dictionary<string, Combos.Def>(StringComparer.Ordinal);
                foreach (var (n, a, b) in new[] { ("SNN", "NLS", "PDG"), ("HH", "H1", "H2"), ("HN", "H1", "NLS") }) defs[n] = new Combos.Def(n, "linear", [(a, false, 1.0), (b, false, 1.0)]);
                defs["HHN"] = new Combos.Def("HHN", "linear", [("H1", false, 1.0), ("H2", false, 1.0), ("NLS", false, 1.0)]); // RX7M
                var whole = string.Join(" ", Combos.Whole(Combos.Mark(defs, m)).Order(StringComparer.Ordinal));
                Check(whole == (target == "etabs" ? "HH HHN" : "HH HHN HN SNN"), $"{target}: added step by step: {whole}");
            }
        });
        yield return ("results worked out at once: a combination the program is asked for whole is read, kept and shown beside the load cases, and read again by a next run (Ahmed 2027-01-01)", () => With((folder, fake, link) =>
        {
            var results = Path.Combine(folder, "results"); string[] with = [.. Cases, "LIN"]; var by = 1.0;
            fake.ChangedCase = (_, c) => c == "LIN" ? by : 1;
            NumericResults.Writer Run()
            {
                var w = new NumericResults.Writer(results, "S", with, _ => { }) { YModel = Path.Combine(folder, "m5.EDB"), Combinations = new HashSet<string> { "LIN" } };
                w.Fast(link, Calls); w.Prove(link, first: true); w.Prove(link, first: false); w.Probe(link, Calls); w.Finish(link, []);
                return w;
            }
            double Most(string c) => NumericResults.Load(results, "FrameForce", Array.IndexOf(with, c)).Numbers.First(n => n.Name == "M3").Values.Max(Math.Abs);
            void All(string when)
            {
                foreach (var call in Calls.Where(c => fake.CasesOf(c).Contains("LIN"))) // the sample has not every call of its combinations
                {
                    Check(NumericResults.InFolder(results, call, with.Length - 1), $"{when}: {call} of LIN is not kept");
                    Check(Worst(folder, fake, call, "LIN", out _, with) < 1e-9, $"{when}: {call} of LIN is not ETABS's");
                    foreach (var c in Worked) Check(Worst(folder, fake, call, c, out _, with) < 1e-9, $"{when}: {call} of {c}");
                }
            }
            var first = Run();
            Check(first.Missing.Count == 0 && first.Solved!.Calls.Count == Calls.Length, string.Join("; ", first.Missing) + string.Join("; ", first.SolvedNotes));
            All("first run");
            var (notes, served) = (new List<string>(), new List<string>());
            // no combination of that name can be built from what the model says here: the rows are the program's
            var rows = NumericResults.Tables(results, "S", ["Element Forces - Frames"], ["LIN"], notes, served, new Dictionary<string, Combos.Def> { ["LIN"] = new("LIN", "linear", []) })!["Element Forces - Frames"]!["rows"]!.AsArray();
            Check(rows.Count > 0 && served.SequenceEqual(["LIN"]) && notes.Count == 0, string.Join("; ", notes));
            var was = Most("LIN");
            by = 2; // its factors were changed, and the analysis is the same
            Run();
            Check(Math.Abs(Most("LIN") - 2 * was) < 1e-9 * was, $"{Most("LIN")} after {was}: kept from the run before");
        }));

        yield return ("results worked out at once: every joint, frame and shell result of a small model is ETABS's own, and is said to be not proven until the run has checked it (Ahmed 2026-12-23)", () => With((folder, fake, link) =>
        {
            var results = Path.Combine(folder, "results");
            var w = Writer(folder);
            var served = w.Fast(link, Calls);
            Check(served.Order().SequenceEqual(Calls.Order()), "every call is ready: " + string.Join(", ", served) + "; " + string.Join("; ", w.SolvedNotes));
            Check(fake.Asked.All(a => !a.Call.StartsWith("Area")), "no shell result is read before the model is shown: " + string.Join(", ", fake.Asked.Select(a => a.Call)));
            var notes = new List<string>();
            var t = NumericResults.Tables(results, "S", ["Element Forces - Area Shells"], ["Dead"], notes);
            Check(t?["Element Forces - Area Shells"]?["rows"] is JsonArray { Count: 200 }, "the shell forces are shown before they are proven");
            Check(notes.Count == 1 && notes[0].Contains("not proven yet"), "and say so: " + string.Join("; ", notes));
            // The Engine's page gets the same rows as text, a line a row; a combination of unproven load cases says so too.
            var text = NumericResults.Tables(results, "S", ["Element Forces - Area Shells"], ["Dead"], [], text: true)!["Element Forces - Area Shells"]!["text"]!.GetValue<string>();
            Check(text == string.Join("\n", t["Element Forces - Area Shells"]!["rows"]!.AsArray().Select(r => string.Join("\t", r!.AsArray().Select(x => x!.GetValue<string>())))), "the text is the rows");
            // A load case of very many rows comes as its columns of numbers behind the answer's text (Ahmed 2027-01-01): the same rows again.
            var least = NumericResults.Columns.Least;
            try
            {
                NumericResults.Columns.Least = 100;
                var columns = new NumericResults.Columns();
                var whole = columns.With(new JsonObject { ["tables"] = NumericResults.Tables(results, "S", ["Element Forces - Area Shells"], ["Dead"], [], text: true, columns: columns) })!;
                var size = (int)BitConverter.ToInt64(whole);
                var from = 8 + (size + 7) / 8 * 8;
                var sent = JsonNode.Parse(whole.AsSpan(8, size))!["tables"]!["Element Forces - Area Shells"]!;
                string Cell(JsonNode c, int i) => c["one"] is { } one ? one.GetValue<string>() : c["names"] is JsonArray names ? names[BitConverter.ToInt32(whole, from + c["at"]!.GetValue<int>() + 4 * i)]!.GetValue<string>()
                    : BitConverter.ToDouble(whole, from + c["at"]!.GetValue<int>() + 8 * i).ToString("G" + (c["digits"]!.GetValue<int>() is > 0 and var d ? d : ""), System.Globalization.CultureInfo.InvariantCulture);
                Check(sent["text"] is null && text == string.Join("\n", Enumerable.Range(0, sent["count"]!.GetValue<int>()).Select(i => string.Join("\t", sent["columns"]!.AsArray().Select(c => Cell(c!, i))))), "the columns are the rows");
                Check(new NumericResults.Columns().With(new JsonObject()) is null, "an answer without columns stays text");
            }
            finally { NumericResults.Columns.Least = least; }
            notes.Clear();
            var lin = NumericResults.Tables(results, "S", ["Element Forces - Area Shells"], ["LIN"], notes, null, Combos.Of(Combinations));
            Check(notes.Count == 2 && notes.Any(n => n.Contains("not proven yet")) && notes.Any(n => n.Contains(NumericResults.ComboNotProven)), "the combination says it: " + string.Join("; ", notes));
            Check(lin?["Element Forces - Area Shells"]?["rows"] is JsonArray { Count: 200 }, "a combination of load cases ETABS calls \"Single Value\" is built");
            w.Prove(link, first: true);
            w.Prove(link, first: false);
            Check(w.SolvedNotes.All(n => n.Contains("checked on Dead") || n.Contains("checked on Modal")), string.Join("; ", w.SolvedNotes));
            notes.Clear();
            NumericResults.Tables(results, "S", ["Element Forces - Area Shells"], ["Live"], notes);
            Check(notes.Count == 0, "once proven nothing is said: " + string.Join("; ", notes));
            foreach (var call in Calls)
                foreach (var c in Worked)
                {
                    var off = Worst(folder, fake, call, c, out var worked);
                    Check(worked == (c != "Dead" || call == "AreaStrainShell"), $"{call} {c}: worked out, but for the case it was checked on");
                    Check(off < 1e-9, $"{call} {c}: off by {off:0.0e0} of the largest");
                }
            // ETABS's API gave the first of the 12 modes: that one is ETABS's, and all of them are shown.
            foreach (var call in new[] { "JointDispl", "JointReact" })
            {
                var modes = NumericResults.Load(results, call, Array.IndexOf(Cases, "Modal"));
                Check(modes.Rows == 12 * 76, $"{call}: every mode is shown, {modes.Rows} rows");
                var (fields, rows) = fake.Rows(call, ["Modal"]);
                foreach (var (name, v) in modes.Numbers.Where(n => n.Name != "StepNum"))
                    for (var i = 0; i < rows.Count; i++) Check(Math.Abs(v[12 * i] - ETABSv1.SolvedFake.Number(rows[i][Array.IndexOf(fields, name)])) < 1e-9, $"{call} of mode 1, row {i + 1}: {name}");
            }
        }));

        yield return ("results worked out at once: SAP2000 26.3's own joint, frame and shell results of a small model are the ones worked out from its files (Ahmed 2026-12-23: ETABS, then SAP2000)", () => With((folder, fake, link) =>
        {
            string[] cases = ["DEAD", "LIVE", "PX", "TEMP", "MODAL", "P-DELTA"];
            var w = new NumericResults.Writer(Path.Combine(folder, "results"), "S", cases, _ => { }) { YModel = Path.Combine(folder, "s5.sdb") };
            var calls = Calls.Where(c => c != "AreaStrainShell").ToArray(); // SAP2000's capture has no strains
            var served = w.Fast(link, calls);
            Check(served.Order().SequenceEqual(calls.Order()), "every call is ready: " + string.Join(", ", served) + "; " + string.Join("; ", w.SolvedNotes));
            w.Prove(link, true); w.Prove(link, false);
            Check(w.SolvedNotes.All(n => n.Contains("row by row")), string.Join("; ", w.SolvedNotes));
            foreach (var call in calls)
                foreach (var c in cases.Take(4))
                {
                    var off = Worst(folder, fake, call, c, out _, cases);
                    Check(off < 1e-9, $"{call} {c}: off by {off:0.0e0} of the largest");
                }
            Same(fake, Path.Combine(folder, "results"), Combos.Of(SapCombinations), cases);
            var lines = Combos.Check(link, Path.Combine(folder, "results"), Combos.Of(SapCombinations), calls.ToHashSet(), "1");
            Check(lines.Count == 2 && lines.All(l => l.Contains("is the same as") && l.Contains("AreaForceShell")), string.Join(" / ", lines));
        }, "s5"));

        foreach (var (name, cases, calls) in new[] { ("m5", Cases, Calls.ToArray()), ("s5", new[] { "DEAD", "LIVE", "PX", "TEMP", "MODAL", "P-DELTA" }, Calls.Where(c => c != "AreaStrainShell").ToArray()) })
            yield return ($"results worked out at once: the frames' and shells' modes of {name} are the program's own, asked last, and kept when it does not come back from them (large timed run, 2026-12-23)", () => With((folder, fake, link) =>
            {
                string results = Path.Combine(folder, "results"), modal = cases.First(c => c.Equals("Modal", StringComparison.OrdinalIgnoreCase));
                NumericResults.Writer Start()
                {
                    var w = new NumericResults.Writer(results, "S", cases, _ => { }) { YModel = Path.Combine(folder, name == "m5" ? "m5.EDB" : "s5.sdb") };
                    w.Fast(link, calls); w.Prove(link, true); w.Prove(link, false); w.Probe(link, calls); w.Finish(link, []);
                    return w;
                }
                var members = calls.Where(c => !c.StartsWith("Joint")).ToList();
                // the capture of m5 has the modes of its frames' forces only; SAP2000's has every mode of every call
                var given = members.Where(c => fake.Rows(c, [modal]).Rows.Count > 0).ToList();
                Check(given.Contains("FrameForce") && (name == "m5" || given.Count == members.Count), string.Join(", ", given));
                var w = Start();
                Check(!fake.Asked.Any(a => members.Contains(a.Call) && a.Cases.Contains(modal)), "the modes are not asked before the end");
                Check(w.Missing.Count == 0, string.Join("; ", w.Missing));
                Check(members.All(c => SolvedResults.Of(results)!.Unproven(c, modal)!.StartsWith("not proven")), "they are shown, and say they are not proven");
                fake.Asked.Clear();
                fake.Silent = modal;
                var silent = w.ProveModes(link);
                Check(fake.Asked.Count == 1 && silent.Count == members.Count && silent.All(l => l.Contains("not proven")), "a program that does not come back is asked once: " + fake.Asked.Count + "; " + string.Join("; ", silent));
                Check(members.All(c => NumericResults.Load(results, c, Array.IndexOf(cases, modal)).Rows > 0), "and the results stay");
                fake.Silent = null;
                var said = w.ProveModes(link);
                Check(said.Count == members.Count && said.Where(l => given.Contains(l.Split(' ')[0])).All(l => l.Contains("row by row")), string.Join("; ", said));
                foreach (var call in given)
                {
                    Check(SolvedResults.Of(results)!.Unproven(call, modal) is null, call + " is proven");
                    var all = NumericResults.Load(results, call, Array.IndexOf(cases, modal));
                    var step = all.Numbers.First(n => n.Name == "StepNum").Values;
                    var (fields, rows) = fake.Rows(call, [modal]);
                    var first = Enumerable.Range(0, all.Rows).Where(i => name != "m5" || step[i] == 1).ToList();
                    Check(name == "m5" ? first.Count == rows.Count && all.Rows == 12 * rows.Count : all.Rows == rows.Count, $"{call}: {all.Rows} rows of every mode, {rows.Count} of the first");
                    foreach (var (field, v) in all.Numbers.Where(n => n.Name != "StepNum" && !n.Name.Contains("Angle") && call != "AreaStrainShell"))
                    {
                        var own = rows.Select(r => ETABSv1.SolvedFake.Number(r[Array.IndexOf(fields, field)])).ToList();
                        var big = Math.Max(own.Max(Math.Abs), 1e-9);
                        for (var i = 0; i < own.Count; i++) Check(Math.Abs(v[first[i]] - own[i]) <= 1e-6 * big, $"{call} of mode 1, row {i + 1}: {field} {v[first[i]]} for {own[i]}");
                    }
                }
                // a call that stays with the program has every mode in the end, not its first one only (an ETABS 21.2 example, 2026-12-31)
                if (name == "s5")
                {
                    results = Path.Combine(folder, "read");
                    fake.FirstMode = true;
                    w = new NumericResults.Writer(results, "S", cases, _ => { }) { YModel = Path.Combine(folder, "s5.sdb") };
                    w.Fast(link, calls.Where(c => c != "FrameForce")); w.Prove(link, true); w.Prove(link, false); w.Probe(link, calls); w.Finish(link, []);
                    int Rows() => NumericResults.Load(results, "FrameForce", Array.IndexOf(cases, modal)).Rows;
                    var before = Rows();
                    var told = w.ProveModes(link);
                    var every = fake.Rows("FrameForce", [modal]).Rows.Count;
                    Check(before < every && Rows() == every && told.Any(l => l == $"FrameForce for {modal} is read from {link.Program.Name}, every mode.") && !fake.AllModes, $"{before} rows, then {Rows()} of {every}: " + string.Join("; ", told));
                    (fake.FirstMode, results) = (false, Path.Combine(folder, "results"));
                }
                // a large model's are set against the program for a few elements, asked one at a time (large timed run, 2026-12-24)
                var from = SolvedResults.SampleFrom;
                var many = SolvedResults.MostModeRows;
                try
                {
                    SolvedResults.SampleFrom = 1;
                    // the program gives every mode, and as many are given here, or only the first (the large building's shells, 2026-12-31: 30 against 8)
                    foreach (var (wrong, first) in new[] { (false, false), (true, false), (false, true), (true, true) })
                    {
                        SolvedResults.MostModeRows = first ? 1 : many;
                        results = Path.Combine(folder, "few" + (wrong ? " wrong" : "") + (first ? " first" : ""));
                        fake.Changed = (_, _) => 1;
                        fake.Asked.Clear();
                        w = Start();
                        // the joints' modes wait too: after a design ETABS did not give them, and the run lost what was asked next (large-5 and large-6, 2026-12-31)
                        Check(!fake.Asked.Any(a => a.Cases.Contains(modal)), "no mode is asked of a large model before the end");
                        Check(SolvedResults.Of(results)!.Unproven("JointDispl", modal)!.StartsWith("not proven"), "the joints' say so");
                        fake.Asked.Clear();
                        if (wrong) fake.Changed = (call, _) => call == "FrameForce" ? 1.001 : 1;
                        var few = w.ProveModes(link);
                        Check(fake.Asked.Count > 10 && fake.Asked.All(a => a.Name != "All"), "one element at a time: " + string.Join(", ", fake.Asked.Select(a => a.Name).Distinct()));
                        foreach (var call in given)
                            Check(few.Single(l => l.StartsWith(call + " ", StringComparison.Ordinal)) is var l && (wrong && call == "FrameForce" ? l.Contains("is not shown") : l.Contains("elements spread over the model"))
                                && SolvedResults.Of(results)!.Has(call, modal) == !(wrong && call == "FrameForce"), string.Join("; ", few));
                        foreach (var call in calls.Where(c => c.StartsWith("Joint")))
                            Check(few.Single(l => l.StartsWith(call + " ", StringComparison.Ordinal)).Contains("elements spread over the model") && SolvedResults.Of(results)!.Unproven(call, modal) is null, call + ": " + string.Join("; ", few));
                    }
                    SolvedResults.MostModeRows = many;
                    // the shells of a large model: a few elements before the story results, every element at the very end (2026-12-31)
                    foreach (var wrong in new[] { false, true })
                    {
                        results = Path.Combine(folder, "whole" + (wrong ? " wrong" : ""));
                        fake.Changed = (_, _) => 1;
                        w = Start();
                        fake.Asked.Clear();
                        w = new NumericResults.Writer(results = results + " 2", "S", cases, _ => { }) { YModel = Path.Combine(folder, name == "m5" ? "m5.EDB" : "s5.sdb") };
                        w.Fast(link, calls); w.Prove(link, true); w.Prove(link, false); w.Probe(link, calls); w.Finish(link, []);
                        var full = fake.Asked.Where(a => a.Call.StartsWith("Area") && a.Name == "All").SelectMany(a => a.Cases.Select(c => (a.Call, c))).Where(a => w.Solved!.Has(a.Call, a.c)).ToList();
                        Check(full.Count == 0, "no shell call is asked for every element of a load case worked out before the end: " + string.Join(", ", full));
                        Check(calls.Where(c => c.StartsWith("Area")).All(c => w.SolvedNotes.Any(n => n.StartsWith(c + " (plain", StringComparison.Ordinal) && n.Contains("elements spread over the model"))), string.Join("; ", w.SolvedNotes));
                        if (wrong) fake.Changed = (call, _) => call == "AreaForceShell" ? 1.001 : 1;
                        var whole = w.ProveWhole(link);
                        // so few elements that differ are read from the program (the SAP2000 model has eight), more take the call off
                        Check(whole.Count == 2 && (wrong ? whole[0].Contains("is not shown") || w.Solved!.Rest("AreaForceShell").Count > 0 : whole[0].Contains("checked on every element")) && whole[1].Contains("checked on every element"), string.Join("; ", whole));
                    }
                    // a very large model's: a few other elements at the end instead of all (fault F105, 2027-01-02)
                    var (wide, size) = (SolvedResults.WideFrom, NumericResults.Writer.WiderSample);
                    try
                    {
                        (SolvedResults.WideFrom, NumericResults.Writer.WiderSample) = (1, 4);
                        foreach (var wrong in name == "m5" ? new[] { false, true } : []) // the SAP2000 model has eight shells
                        {
                            fake.Changed = (_, _) => 1;
                            w = new NumericResults.Writer(results = Path.Combine(folder, "wider" + wrong), "S", cases, _ => { }) { YModel = Path.Combine(folder, name == "m5" ? "m5.EDB" : "s5.sdb") };
                            w.Fast(link, calls); w.Prove(link, true); w.Prove(link, false); w.Probe(link, calls); w.Finish(link, []);
                            if (wrong) fake.Changed = (call, _) => call == "AreaForceShell" ? 1.001 : 1;
                            fake.Asked.Clear();
                            var wider = w.ProveWhole(link);
                            Check(wider.Count == 2 && wider[1].Contains("checked on 4 more elements") && (wrong ? wider[0].Contains("is not ") || w.Solved!.Rest("AreaForceShell").Count > 0 : wider[0].Contains("checked on 4 more elements")), string.Join("; ", wider));
                            Check(wrong || fake.Asked.Count == 8 && fake.Asked.All(a => a.Name != "All"), "four elements a call, one at a time: " + fake.Asked.Count);
                        }
                    }
                    finally { (SolvedResults.WideFrom, NumericResults.Writer.WiderSample) = (wide, size); }
                    fake.Changed = (_, _) => 1;
                    // a program that stops answering at the first check takes nothing off the model that was shown
                    results = Path.Combine(folder, "silent");
                    fake.Silent = cases.First(c => c != modal && fake.Rows("JointDispl", [c]).Rows.Count > 0);
                    w = new NumericResults.Writer(results, "S", cases, _ => { }) { YModel = Path.Combine(folder, name == "m5" ? "m5.EDB" : "s5.sdb") };
                    var shown = w.Fast(link, calls);
                    w.Prove(link, true); w.Prove(link, false);
                    Check(shown.Count > 0 && shown.All(c => SolvedResults.Of(results)!.Has(c, fake.Silent)) && w.SolvedNotes.Any(n => n.Contains("JointDispl is worked out from the displacements and not proven")), string.Join("; ", w.SolvedNotes));
                    fake.Silent = null;
                }
                finally { SolvedResults.SampleFrom = from; SolvedResults.MostModeRows = many; fake.Changed = (_, _) => 1; results = Path.Combine(folder, "results"); }
                // a large model's shells: as many of the first modes as fit, said beside them
                var most = SolvedResults.MostModeRows;
                try
                {
                    SolvedResults.MostModeRows = 1;
                    Check(NumericResults.Load(results, "FrameForce", Array.IndexOf(cases, modal)).Numbers.First(n => n.Name == "StepNum").Values.All(x => x == 1), "the first mode only");
                    Check(SolvedResults.Of(results)!.Unproven("FrameForce", modal)!.Contains("the first 1 of"), "and it is said");
                    // the others by name, each the same rows as in the whole (coordinator 2026-12-24: every result comes back)
                    SolvedResults.MostModeRows = most;
                    foreach (var (call, table) in new[] { given.Contains("AreaForceShell") ? ("AreaForceShell", "Element Forces - Area Shells") : ("FrameForce", "Element Forces - Beams"), ("JointDispl", "Joint Displacements") })
                    {
                        List<string[]> Of(string c, List<string> n, List<string> s) => NumericResults.Tables(results, "S", [table], [c], n, s)![table]!["rows"]!.AsArray().Select(r => r!.AsArray().Select(v => v!.ToString()).ToArray()).ToList();
                        SolvedResults.MostModeRows = most;
                        var whole = Of(modal, [], []);
                        SolvedResults.MostModeRows = 1;
                        var notes = new List<string>(); var served = new List<string>();
                        var third = Of(modal + " \u00B7 Mode 3", notes, served);
                        var fields = NumericResults.Tables(results, "S", [table], [modal + " \u00B7 Mode 3"], [], [])![table]!["fields"]!.AsArray().Select(f => f!.ToString()).ToList();
                        int step = fields.IndexOf("StepNumber") is var a && a >= 0 ? a : fields.IndexOf("StepNum");
                        Check(served.SequenceEqual([modal + " \u00B7 Mode 3"]) && third.Count > 0 && third.All(r => r[step] == "3" && r[fields.IndexOf("OutputCase")] == modal), $"{call}: {string.Join(" / ", notes)}");
                        Check(third.Select(r => string.Join("|", r)).SequenceEqual(whole.Where(r => r[step] == "3").Select(r => string.Join("|", r))), $"{call}: mode 3 alone is mode 3 of all of them");
                        Check(!notes.Any(n => n.Contains("the first")), string.Join(" / ", notes));
                        Check(NumericResults.Tables(results, "S", [table], [modal + " \u00B7 Mode 99"], [], served = [])![table]!["rows"]!.AsArray().Count == 0 && served.Count == 0, "a mode it does not have");
                    }
                    Check(NumericResults.ModesIn(results, cases)[modal]!.GetValue<int>() == 12, "and how many there are is told");
                }
                finally { SolvedResults.MostModeRows = most; }
            }, name));

        yield return ("results worked out at once: ETABS's own combinations of the small model, linear and envelope, are built the same from them (Ahmed 2026-11-29: 'must be 100% identical')", () => With((folder, fake, link) =>
        {
            var w = Writer(folder);
            w.Fast(link, Calls); w.Prove(link, true); w.Prove(link, false);
            var results = Path.Combine(folder, "results");
            var defs = Combos.Of(Combinations);
            Same(fake, results, defs, Cases);
            // the run's own check of them, with ETABS's names as its API gives them: null for a mesh joint's object, "Single Value" for no step
            var lines = Combos.Check(link, results, defs, Calls.ToHashSet(), "1");
            Check(lines.Count == 2 && lines.All(l => l.Contains("is the same as") && l.Contains("JointDispl") && l.Contains("FrameForce") && l.Contains("AreaForceShell") && !l.Contains("no rows")), string.Join(" / ", lines));
        }));

        yield return ("a joint of the mesh that is held itself has its row in Joint Design Reactions, named by its label as ETABS writes it (large building, 2027-01-01)", () =>
        {
            var read = new NumericResults.Read { Rows = 2 };
            read.Texts.Add(("Obj", ["5", ""]));
            read.Texts.Add(("Elm", ["5", "~12"]));
            read.Texts.Add(("StepType", ["", ""]));
            foreach (var (n, k) in new[] { "F1", "F2", "F3", "M1", "M2", "M3" }.Select((n, k) => (n, k))) read.Numbers.Add((n, [k, 10 + k]));
            var rows = JointTables.Rows("Joint Design Reactions", read, "D", [new("Base", "1", "5", "", 0), new("Base", "~12", "", "", 0)]);
            Check(rows.Count == 2 && rows[1].Key[1] == "~12" && rows[1].Values[2] == 12, "the mesh's joint has no row");
            var theirs = new TableData(["Story", "Label", "UniqueName", "OutputCase", "StepType", "StepNumber", "FX", "FY", "FZ", "MX", "MY", "MZ"],
                [["Base", "1", "5", "D", "", "", "0", "1", "2", "3", "4", "5"], ["Base", "~12", "", "D", "", "", "10", "11", "12", "13", "14", "15"]]);
            Check(JointTables.Differs("Joint Design Reactions", theirs, rows) is null, JointTables.Differs("Joint Design Reactions", theirs, rows) ?? "");
            theirs.Rows[1][8] = "99";
            Check(JointTables.Differs("Joint Design Reactions", theirs, rows) is { } off && off.Contains("~12") && off.Contains("99"), "a wrong value of the mesh's joint was not seen");
        });

        yield return ("Joint Drifts and Joint Design Reactions made from the joint results are ETABS's own rows, every mode too, after one load case was checked (large model, 2026-12-24)", () => With((folder, fake, plain) =>
        {
            var w = Writer(folder);
            w.Fast(plain, Calls); w.Prove(plain, true); w.Prove(plain, false); w.Probe(plain, Calls); w.Finish(plain, []);
            var results = Path.Combine(folder, "results");
            string[] names = ["Joint Drifts", "Joint Design Reactions"];
            JsonObject Cut() => new() { ["manifest"] = new JsonObject { ["left_out_for_time"] = new JsonArray("Joint Drifts", "Joint Design Reactions", "Another Table") }, ["tables"] = new JsonObject() };

            // one value that differs in the first load case: the table stays with the program, and nothing of it is shown
            var link = new JointTablesLink(plain) { Changed = (t, f, _, v) => t == "Joint Drifts" && f == "DispX" ? "7" : v };
            var content = Cut();
            var lines = JointTables.Make(link, content, results, Calls.ToHashSet());
            Check(lines.Any(l => l.StartsWith("Joint Drifts is read from ETABS")) && !JointTables.Serves(results, "S", "Joint Drifts"), string.Join(" / ", lines));
            Check(content["manifest"]!["left_out_for_time"]!.AsArray().Select(n => n!.ToString()).SequenceEqual(["Joint Drifts", "Another Table"]), "it is still to be read: " + content);

            // one that differs in a later load case: only what the program gave is shown
            link = new JointTablesLink(plain) { Changed = (t, f, c, v) => t == "Joint Design Reactions" && c == "Live" && f == "FZ" ? "7" : v, Silent = c => c == "PX" };
            File.Delete(Path.Combine(results, "joint tables.json"));
            lines = JointTables.Make(link, Cut(), results, Calls.ToHashSet());
            var some = new List<string>(); var shown = new List<string>();
            NumericResults.Tables(results, "S", ["Joint Design Reactions"], Cases, some, shown);
            Check(lines.Any(l => l.Contains("is given only for the load cases read from ETABS")) && shown.Order().SequenceEqual(["Dead", "Live", "P-DELTA"]) && some.Count == 2, string.Join(" / ", [.. lines, .. shown, .. some]));

            // the program stops answering after the first load case and the one of several steps
            link = new JointTablesLink(plain) { Silent = c => c != "P-DELTA" };
            File.Delete(Path.Combine(results, "joint tables.json"));
            content = Cut();
            lines = JointTables.Make(link, content, results, Calls.ToHashSet());
            var most = string.Join(" / ", lines);
            Check(content["manifest"]!["left_out_for_time"]!.AsArray().Count == 1 && content["manifest"]!["deferred"]!.AsArray().Count == 2, most + content);
            Check(link.Asked.Count(a => a.StartsWith("Joint Drifts")) == 3 && link.Asked.Contains("Joint Drifts: P-DELTA"), "one load case is checked and the one of several steps is read: " + string.Join(" / ", link.Asked));
            foreach (var name in names)
                foreach (var c in Cases)
                {
                    var notes = new List<string>(); var served = new List<string>();
                    var t = NumericResults.Tables(results, "S", [name], [c], notes, served)![name]!;
                    var fields = t["fields"]!.AsArray().Select(f => f!.ToString()).ToList();
                    var mine = t["rows"]!.AsArray().Select(r => r!.AsArray().Select(v => v!.ToString()).ToArray()).ToList();
                    var all = link.All(name);
                    var own = all.Rows.Where(r => r[all.Fields.ToList().IndexOf("OutputCase")] == c).ToList();
                    Check(served.SequenceEqual([c]) && mine.Count == own.Count && own.Count >= 4, $"{name} {c}: {mine.Count} rows, ETABS gave {own.Count}");
                    Check((notes.Any(n => n.Contains("not proven"))) == (c != "P-DELTA" && !lines.Any(l => l.StartsWith(name + ", made") && l.Contains($"every value of {c} "))), $"{name} {c}: {string.Join(" / ", notes)}");
                    string Of(IReadOnlyList<string> f, string[] r, string field) => r[f.ToList().IndexOf(field)];
                    foreach (var r in own)
                    {
                        var m = mine.Single(x => new[] { "Story", "Label", "UniqueName", "StepType", "StepNumber" }.All(f => Of(fields, x, f) == Of(all.Fields, r, f)));
                        foreach (var f in fields.Skip(6))
                            Check(JointTables.AsWritten(double.Parse(Of(fields, m, f), System.Globalization.CultureInfo.InvariantCulture), Of(all.Fields, r, f)), $"{name} {c} joint {r[2]} step {Of(all.Fields, r, "StepNumber")}: {f} {Of(fields, m, f)}, ETABS gave {Of(all.Fields, r, f)}");
                    }
                }
            // together with another table, and a combination, which is not made
            var said = new List<string>(); var given = new List<string>();
            var both = NumericResults.Tables(results, "S", ["Joint Displacements", "Joint Drifts"], ["Dead", "LIN"], said, given, Combos.Of(Combinations))!;
            Check(both.Count == 2 && given.SequenceEqual(["Dead", "LIN"]) && said.Count(s => s.Contains(NumericResults.ComboNotProven)) == 2, string.Join(" / ", said) + string.Join(",", given));

            // the combinations, against ETABS's own rows: said to be not proven until the run has set one of the kind against them
            var defs = Combos.Of([.. Combinations, new() { Name = "ABS", Lines = [["TYPE", "\"Absolute Add\""], ["LOADCASE", "\"Dead\"", "SF", "1"]] }, new() { Name = "STEPS", Lines = [["TYPE", "\"Linear Add\""], ["LOADCASE", "\"P-DELTA\"", "SF", "1"]] }]);
            foreach (var proven in new[] { false, true })
            {
                if (proven)
                {
                    File.Delete(Path.Combine(results, "joint tables.json"));
                    lines = JointTables.Make(new JointTablesLink(plain), Cut(), results, Calls.ToHashSet(), null, defs);
                    Check(lines.Count(l => l.Contains("of the combinations (") && l.Contains("is ETABS's own")) >= 4, string.Join(" / ", lines));
                }
                foreach (var name in names)
                    foreach (var c in new[] { "LIN", "ENV" })
                    {
                        var notes = new List<string>(); var served = new List<string>();
                        var t = NumericResults.Tables(results, "S", [name], [c], notes, served, defs)![name]!;
                        var rows = t["rows"]!.AsArray().Select(r => r!.AsArray().Select(v => v!.ToString()).ToArray()).Select(r => (r[..6], r[6..].Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray())).ToList();
                        var off = JointTables.Differs(name, new JointTablesLink(plain).ReadTable(name, [], [c]), rows);
                        Check(off is null && served.SequenceEqual([c]) && notes.Count == (proven ? 0 : 1), $"{name} {c}: {off} {string.Join(" / ", notes)}");
                    }
            }
            said.Clear(); given.Clear();
            NumericResults.Tables(results, "S", ["Joint Drifts"], ["ABS", "STEPS"], said, given, defs);
            Check(given.SequenceEqual(["ABS"]) && said.Count == 2 && said[0].Contains("ABS") && said[0].Contains(NumericResults.ComboNotProven) && said[1].Contains("is not made"), string.Join(" / ", said));
            // a kind that differs is not given
            File.Delete(Path.Combine(results, "joint tables.json"));
            JointTables.Make(new JointTablesLink(plain) { Changed = (_, f, c, v) => c == "ENV" && f is "DriftX" or "FX" && c == "ENV" ? "7" : v }, Cut(), results, Calls.ToHashSet(), null, defs);
            said.Clear(); given.Clear();
            NumericResults.Tables(results, "S", ["Joint Drifts"], ["LIN", "ENV"], said, given, defs);
            Check(given.SequenceEqual(["LIN"]) && said.Any(s => s.Contains("ENV is not given")), string.Join(" / ", said));
            Check(NumericResults.Tables(results, "OTHER", ["Joint Drifts"], ["Dead"], []) is null, "another model's are not shown");

            // a small model's tables came whole for the load cases: the combinations are added to them, made or read from the program (F20, 2027-01-02)
            foreach (var wrong in new[] { false, true })
            {
                var program = new JointTablesLink(plain);
                // read from the program when what is made of the kind is not the same
                if (wrong) program.Changed = (_, f, c, v) => c == "ENV" && f is "DriftX" or "FX" && c == "ENV" ? "7" : v;
                var tables = new JsonObject();
                foreach (var name in names)
                {
                    var all = program.All(name);
                    tables[name] = Pack.TableJson(name, all with { Rows = [.. all.Rows.Where(r => r[all.Fields.ToList().IndexOf("CaseType")] != "Combination")] }, int.MaxValue, [], null);
                }
                var two = defs.Where(d => d.Key is "LIN" or "ENV").ToDictionary(d => d.Key, d => d.Value);
                var small = new JsonObject { ["tables"] = tables };
                lines = JointTables.Combine(program, small, results, two);
                Check(lines.Count(l => l.Contains(wrong ? "1 combinations made from the joint results and 1 read" : "2 combinations made from the joint results and 0 read")) == names.Length && !lines.Any(l => l.StartsWith("Not read")), string.Join(" / ", lines));
                foreach (var name in names)
                    foreach (var c in two.Keys)
                    {
                        var fields = tables[name]!["fields"]!.AsArray().Select(f => f!.ToString()).ToList();
                        string At(string[] r, string f) => r[fields.IndexOf(f)];
                        var made = tables[name]!["rows"]!.AsArray().Select(r => r!.AsArray().Select(v => v!.ToString()).ToArray()).Where(r => At(r, "OutputCase") == c).ToList();
                        Check(made.All(r => At(r, "CaseType") == "Combination"), "the rows say what they are");
                        var own = program.ReadTable(name, [], [c]);
                        var off = JointTables.Differs(name, own, made.Select(r => (new[] { At(r, "Story"), At(r, "Label"), At(r, "UniqueName"), c, At(r, "StepType"), At(r, "StepNumber") },
                            fields.Skip(7).Select(f => double.Parse(At(r, f), System.Globalization.CultureInfo.InvariantCulture)).ToArray())).ToList());
                        Check(off is null, $"{name} {c}: {off}");
                    }
                // nothing more to add, and one the program does not give is said
                Check(JointTables.Combine(program, new JsonObject { ["tables"] = tables.DeepClone() }, results, two).Count == 0, "the combinations are there");
                lines = JointTables.Combine(program, new JsonObject { ["tables"] = tables.DeepClone() }, results, defs);
                Check(lines.Count(l => l.StartsWith("Not read: ") && l.Contains("ABS")) == names.Length && lines.Any(l => l.StartsWith("Not read: Joint Drifts") && l.Contains("STEPS")), string.Join(" / ", lines));
            }
        }));

        yield return ("a combination of a kind the run did not set against the program says not proven, and one it did says nothing (large model, 2026-12-24)", () => With((folder, fake, link) =>
        {
            var w = Writer(folder);
            w.Fast(link, Calls); w.Prove(link, true); w.Prove(link, false);
            var results = Path.Combine(folder, "results");
            var defs = Combos.Of(Combinations);
            List<string> Notes() { var n = new List<string>(); NumericResults.Tables(results, "S", ["Joint Displacements"], ["LIN", "ENV", "Dead"], n, [], defs); return n.Where(x => x.Contains(NumericResults.ComboNotProven)).ToList(); }
            Check(Notes().Count == 2, "before the check: " + string.Join(" / ", Notes()));
            fake.Silent = "ENV";
            var lines = Combos.Check(link, results, defs, Calls.ToHashSet(), "1");
            Check(lines.Any(l => l.StartsWith("Combinations (envelope): not proven")), string.Join(" / ", lines));
            Check(Notes().Count == 1 && Notes()[0].Contains(" for ENV:"), "after it: " + string.Join(" / ", Notes()));
        }));

        yield return ("results worked out at once: what cannot be worked out is still read from the program, and nothing else is (Ahmed 2026-12-23)", () => With((folder, fake, link) =>
        {
            var w = Writer(folder);
            w.Fast(link, Calls); w.Prove(link, true); w.Prove(link, false);
            fake.Asked.Clear();
            Check(w.Probe(link, Calls).SetEquals(Calls), "every call is by numbers");
            w.Finish(link, []);
            var asked = fake.Asked.SelectMany(a => a.Cases.Select(c => (a.Call, c))).ToHashSet();
            Check(asked.All(a => a.c is "P-DELTA"), "only the P-delta case is asked: " + string.Join(", ", asked));
            Check(asked.Contains(("FrameForce", "P-DELTA")) && asked.Contains(("JointDispl", "P-DELTA")) && !asked.Contains(("JointDispl", "Modal")), string.Join(", ", asked));
            Check(w.Missing.Count == 0, "nothing is missing: " + string.Join("; ", w.Missing));
            // the Engine opened again later, with the program closed: another folder object, the same results
            var moved = folder + "-moved";
            Directory.Move(folder, moved);
            try
            {
                Check(Worst(moved, fake, "FrameForce", "PX", out var worked) < 1e-9 && worked, "worked out again from the saved folder");
                Check(SolvedResults.Of(Path.Combine(moved, "results"))!.Unproven("AreaForceShell", "Live") is null, "what was proven stays proven");
            }
            finally { Directory.Move(moved, folder); }
        }));

        yield return ("results worked out at once: an element that differs is read from ETABS for every load case, and a call that differs is given up whole", () => With((folder, fake, link) =>
        {
            // One wall element ETABS works out some other way, and frame forces that are all different.
            fake.Changed = (call, element) => call == "AreaForceShell" && element == "2-3" ? 1.01 : call == "FrameForce" ? 1.02 : 1;
            var w = Writer(folder);
            w.Fast(link, Calls);
            Check(!w.Solved!.Calls.Contains("FrameForce"), "the frame forces are given up before they are ever shown");
            w.Prove(link, true); w.Prove(link, false);
            Check(w.Solved.Rest("AreaForceShell").SequenceEqual(["2-3"]), "the element is named: " + string.Join(", ", w.Solved.Rest("AreaForceShell")));
            Check(w.SolvedNotes.Any(n => n.Contains("2-3") && n.Contains("read from")), string.Join("; ", w.SolvedNotes));
            Check(fake.Asked.Count(q => q.Name == "2-3") == 1, "it is asked once, for every load case together");
            w.Probe(link, Calls);
            w.Finish(link, []);
            foreach (var c in Worked)
            {
                Check(Worst(folder, fake, "AreaForceShell", c, out _) < 1e-9, "the shell forces are ETABS's, that element's too: " + c);
                Check(Worst(folder, fake, "FrameForce", c, out var worked) < 1e-9 && !worked, "the frame forces are read from ETABS: " + c);
            }
        }));

        yield return ("results worked out at once: a load case with nothing in it proves nothing, so another of its class is checked", () => With((folder, fake, link) =>
        {
            // Dead gives nothing (its pattern at a factor of 0, no movement), and the program's own values are not the ones worked out.
            Quiet(folder, "Dead");
            fake.Factor = (c, _) => c == "Dead" ? 0 : 1;
            fake.Changed = (call, _) => call is "FrameForce" or "AreaForceShell" ? 0 : 1;
            var w = Writer(folder);
            w.Fast(link, Calls); w.Prove(link, true); w.Prove(link, false);
            foreach (var call in new[] { "FrameForce", "AreaForceShell" })
                Check(!w.Solved!.Has(call, "Live"), $"{call} differs in every load case that has a value, and is not taken as proven: " + string.Join("; ", w.SolvedNotes.Where(n => n.StartsWith(call))));
        }));

        yield return ("results worked out at once: the shells' joint forces of a load case that presses on them other than along Z are read from the program", () => With((folder, fake, link) =>
        {
            var file = Path.Combine(folder, "m5.Y_");
            var b = File.ReadAllBytes(file);
            var turned = 0;
            for (var i = 0; i + 36 < b.Length; i++)
                if (BitConverter.ToInt32(b, i) == 6011 && BitConverter.ToInt32(b, i + 4) == 28 && BitConverter.ToInt32(b, i + 20) == 23) { b[i + 20] = 13; turned++; }
            Check(turned > 0, "the model has loads on its shells");
            File.WriteAllBytes(file, b);
            var w = Writer(folder);
            w.Fast(link, Calls); w.Prove(link, true); w.Prove(link, false);
            w.Probe(link, Calls); w.Finish(link, []);
            foreach (var c in Worked) Check(Worst(folder, fake, "AreaJointForceShell", c, out _) < 1e-9, c + ": the program's own");
            Check(w.Solved!.Has("AreaJointForceShell", "PX"), "the load cases without such a load are still worked out");
        }));

        yield return ("results worked out at once: load cases can be shown while the run is checking others", () => With((folder, fake, link) =>
        {
            var w = Writer(folder);
            w.Fast(link, Calls); w.Prove(link, true); w.Prove(link, false);
            var results = Path.Combine(folder, "results");
            var failed = new System.Collections.Concurrent.ConcurrentQueue<string>();
            var threads = Enumerable.Range(0, 4).Select(t => new Thread(() =>
            {
                for (var i = 0; i < 300; i++)
                    try { NumericResults.Load(results, t % 2 == 0 ? "JointDispl" : "FrameForce", t < 2 ? 1 : 2); }
                    catch (Exception ex) { failed.Enqueue(ex.GetType().Name + ": " + ex.Message); }
            })).ToList();
            threads.ForEach(t => t.Start()); threads.ForEach(t => t.Join());
            Check(failed.IsEmpty, $"{failed.Count} of 1200 reads failed: " + string.Join("; ", failed.Distinct().Take(3)));
        }));

        yield return ("results worked out at once: shell strains read from ETABS are its table's too, not a thousand times them", () => With((folder, fake, link) =>
        {
            fake.Copy("AreaStrainShell", "Dead", "P-DELTA");
            var w = Writer(folder);
            w.Fast(link, Calls); w.Prove(link, true); w.Prove(link, false);
            w.Probe(link, Calls); w.Finish(link, []);
            var results = Path.Combine(folder, "results");
            double Top(string c) => NumericResults.Load(results, "AreaStrainShell", Array.IndexOf(Cases, c)).Numbers.First(n => n.Name == "E11Top").Values.Max(Math.Abs);
            Check(Math.Abs(Top("P-DELTA") / Top("Dead") - 1) < 1e-6, $"the same strains, {Top("P-DELTA")} read from ETABS and {Top("Dead")} worked out");
        }));

        yield return ("results worked out at once: one kind of load case that differs does not change the size of the strains read from ETABS for the others", () => With((folder, fake, link) =>
        {
            var w = Writer(folder);
            w.Fast(link, Calls); w.Prove(link, true); w.Prove(link, false);
            var results = Path.Combine(folder, "results");
            var mine = NumericResults.Load(results, "AreaStrainShell", 1).Numbers.First(n => n.Name == "E11Top").Values[0];
            // a class whose check fails before its values are looked at
            Check(w.Solved!.Prove("AreaStrainShell", SolvedResults.Steps, "PX", new NumericResults.Read()) is not null, "it fails");
            var element = w.Solved.Rows("AreaStrainShell", "Live").Texts.First(t => t.Name == "Elm").Values[0];
            w.Solved.Rest("AreaStrainShell");
            var api = NumericResults.Call(link, "AreaStrainShell", ["Live"], [], element, 1);
            w.Solved.KeepRest("AreaStrainShell", 1, [(element, api)]);
            var kept = NumericResults.Load(results, "AreaStrainShell from the program", 1).Numbers.First(n => n.Name == "E11Top").Values[0];
            Check(Math.Abs(kept / mine - 1) < 1e-6, $"{kept} read from ETABS, {mine} worked out");
        }));

        yield return ("results worked out at once: a combination keeps both rows of a member at one station (each side of a point load)", () =>
        {
            static NumericResults.Read Frame(string[] steps, double[] v2) => new()
            {
                Rows = v2.Length, Texts = [("Elm", v2.Select(_ => "B1").ToArray()), ("StepType", steps)],
                Numbers = [("ElmSta", v2.Select((_, i) => i % 3 == 0 ? 0.0 : 2).ToArray()), ("V2", v2)],
            };
            var cases = new Dictionary<string, NumericResults.Read>
            {
                ["P"] = Frame(["Single Value", "Single Value", "Single Value"], [-5, -5, 5]),
                ["W"] = Frame(["Max", "Max", "Max", "Min", "Min", "Min"], [1, 1, 2, -1, -1, -2]),
            };
            var defs = Combos.Of([new() { Name = "C", Lines = [["LOADCASE", "\"P\"", "SF", "2"], ["LOADCASE", "\"W\"", "SF", "1"]] }, new() { Name = "D", Lines = [["LOADCASE", "\"P\"", "SF", "2"]] }]);
            double[] V2(string combo) => Combos.Build("FrameForce", combo, defs, c => cases[c]).Numbers.First(n => n.Name == "V2").Values;
            Check(V2("D").SequenceEqual([-10.0, -10, 10]), "one load case: " + string.Join(", ", V2("D")));
            // a combination of half a million rows is looked along, not matched by name (2026-12-31): the same rows in another order give the same
            var names = Enumerable.Range(0, 40).ToArray();
            NumericResults.Read Shell(int[] order, bool two) => new()
            {
                Rows = order.Length * (two ? 2 : 1), Texts = [("Elm", All(order, two, i => "A" + i / 4)), ("PointElm", All(order, two, i => "~" + i)), ("StepType", two ? [.. order.Select(_ => "Max"), .. order.Select(_ => "Min")] : order.Select(_ => "Single Value").ToArray())],
                Numbers = [.. new[] { "F11", "F22", "F12", "FMax", "FMin", "FAngle", "FVM" }.Select((f, k) => (f, order.Select(i => Math.Sin(i + 1.0) * (k + 1) + (two ? 9 : 0)).Concat(two ? order.Select(i => Math.Cos(i + 1.0) * (k + 1) - 9) : []).ToArray()))],
            };
            static string[] All(int[] order, bool two, Func<int, string> of) => [.. order.Select(of), .. two ? order.Select(of) : []];
            var reads = new Dictionary<string, NumericResults.Read> { ["P"] = Shell(names, false), ["Q"] = Shell(names, false), ["W"] = Shell(names, true), ["Q turned"] = Shell([.. Enumerable.Reverse(names)], false), ["W turned"] = Shell([.. Enumerable.Reverse(names)], true) };
            foreach (var type in new[] { "Linear Add", "Envelope", "SRSS", "Absolute Add", "Range Add" })
                foreach (var with in new[] { "Q", "W" })
                {
                    var add = Combos.Of([new() { Name = "C", Lines = [["TYPE", $"\"{type}\""], ["LOADCASE", "\"P\"", "SF", "1.2"], ["LOADCASE", $"\"{with}\"", "SF", "-1.6"]] }]);
                    var (one, other) = (Combos.Build("AreaForceShell", "C", add, c => reads[c]), Combos.Build("AreaForceShell", "C", add, c => reads[c == "P" ? c : c + " turned"]));
                    Check(one.Rows == other.Rows && one.Numbers.Zip(other.Numbers).All(p => p.First.Values.SequenceEqual(p.Second.Values)) && one.Texts.Zip(other.Texts).All(p => p.First.Values.SequenceEqual(p.Second.Values)), $"{type} with {with}: rows in another order");
                    Check(one.Numbers.First(n => n.Name == "F11").Values.Any(v => v != 0), "it has values");
                }
            Check(reads["P"].Numbers.First(n => n.Name == "FMax").Values[1] == Math.Sin(2) * 4, "a load case's own rows are left as they were");
            Check(V2("C").SequenceEqual([-9.0, -11, -9, -11, 12, 8]), "with one that has a largest and a smallest: " + string.Join(", ", V2("C")));
        });

        yield return ("results worked out at once: the view puts a combination's rows under the load case's own fields, and leaves out an answer from before the run's newer results", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            int from = html.IndexOf("const later = {names", StringComparison.Ordinal), to = html.IndexOf("// Whether what a view shows for a load case", StringComparison.Ordinal);
            Check(from > 0 && to > from, "the later results are where they were");
            // The viewer's own functions, run when node is on the PATH (GitHub's runners have it).
            var js = "const src = " + System.Text.Json.JsonSerializer.Serialize(html[from..to]) + ";\n" + """
                const replies=[];
                const run=new Function('replies',`let P={manifest:{deferred:['F']},tables:{}};const window={cpmLive:1};const norm=x=>/^[A-Z]$/.test(x)?x:x.toLowerCase();const isShellTable=()=>false,etgShellCase='-';let engine={res:null};let seen=[];const forceK2=f=>({kN:1,N:0.001})[f],lenM=l=>({m:1,mm:0.001})[l],convertTables=(t,a,b)=>Object.fromEntries(Object.entries(t).map(([n,x])=>[n,{...x,rows:x.rows.map(r=>r.map((v,i)=>x.fields[i]==='P'?v*forceK2(a.force)/forceK2(b.force):v))}]));
                const readDisplacements=()=>{},readForces=()=>{},readReactions=()=>{},readShells=()=>{},syncResults=()=>{},draw=()=>{},panes=[];let pointsDirty,colourDirty;const res={};
                const enginePost=()=>new Promise(r=>replies.push(r));${src}
                return {ran:u=>{engine={res:{manifest:{units:u}}};},ask:laterAsk,reset:p=>{P=p;laterReset();},P:()=>P,later};`)(replies);
                (async()=>{
                 const wait=()=>new Promise(r=>setTimeout(r,5));
                 const pack=()=>({manifest:{deferred:['F']},tables:{}});
                 run.reset(pack());run.ask(['F'],'Dead');
                 replies.shift()({ok:true,tables:{F:{fields:['Elm','OutputCase','StepNum','P'],text:'B1\tDead\t0\t5'}},cases:['Dead'],notes:[],seconds:0});await wait();
                 run.ask(['F'],'C');
                 replies.shift()({ok:true,tables:{F:{fields:['Elm','OutputCase','P'],text:'B1\tC\t7'}},cases:['C'],notes:[],seconds:0});await wait();
                 console.log(JSON.stringify(run.P().tables.F.rows));
                 run.reset(pack());run.ask(['F'],'M');
                 replies.shift()({ok:true,tables:{F:{fields:['Elm','OutputCase','StepType','StepNum','P'],text:'B1\tM\tMode\t1\t5\nB1\tM\tMode\t2\t6'}},cases:['M'],modes:{M:3},notes:['F for M: not proven (x).'],seconds:0});await wait();
                 const k=n=>'M \u00b7 Mode '+n;
                 console.log(JSON.stringify([run.ask(['F'],k(2)),run.ask(['F'],k(3)),run.later.unproven.has('F\u0001'+k(2)),run.later.unproven.has('F\u0001'+k(3)),[...run.later.modes].length]));replies.length=0;
                 run.reset(pack());run.ask(['F'],'Dead');run.reset(pack());
                 replies.shift()({ok:true,tables:{F:{fields:['Elm','OutputCase','P'],text:'B1\tDead\t5'}},cases:['Dead'],notes:['not proven yet'],seconds:0});await wait();
                 console.log(JSON.stringify(run.P().tables));
                 run.ran({force:'kN',length:'m'});run.reset({manifest:{deferred:['F'],units:{force:'N',length:'m'}},tables:{}});run.ask(['F'],'Dead');
                 replies.shift()({ok:true,tables:{F:{fields:['Elm','OutputCase','P'],text:'B1\tDead\t5'}},cases:['Dead'],notes:[],seconds:0});await wait();
                 console.log(JSON.stringify(run.P().tables.F.rows));
                })();
                """;
            var file = Path.Combine(Path.GetTempPath(), "cpm-later-" + Guid.NewGuid().ToString("N")[..8] + ".js");
            File.WriteAllText(file, js);
            try
            {
                System.Diagnostics.Process? node;
                try { node = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("node", $"\"{file}\"") { RedirectStandardOutput = true, UseShellExecute = false }); }
                catch (System.ComponentModel.Win32Exception) { return; } // no node here
                var said = node!.StandardOutput.ReadToEnd().Trim().Split('\n');
                node.WaitForExit();
                Check(said.Length == 4 && said[0].Trim() == """[["B1","Dead","0","5"],["B1","C","","7"]]""", "the combination's P is under P: " + said[0]);
                Check(said[1].Trim() == "[false,true,true,false,3]", "a mode that came is not asked again and stays not proven, a later one is asked: " + said[1]);
                Check(said[2].Trim() == "{}", "an answer of before the newer results is left out: " + said[2]);
                Check(said[3].Trim() == """[["B1","Dead",5000]]""", "a run in kN on a model shown in N: " + said[3]);
            }
            finally { File.Delete(file); }
        });

        // SAFE: no analysed model of it is there, so ETABS's and SAP2000's small models stand in for its files and its answers.
        yield return ("results worked out at once: on a SAFE model nothing is shown before a load case of it was checked, and every load case is (not proven on SAFE itself, Ahmed 2026-12-23)", () => With((folder, fake, link) =>
        {
            var w = Safe(folder, Cases);
            var results = Path.Combine(folder, "results");
            var served = w.Fast(link, Calls);
            Check(served.Order().SequenceEqual(Calls.Order()), "every call is ready: " + string.Join(", ", served) + "; " + string.Join("; ", w.SolvedNotes));
            foreach (var call in Calls) Check(fake.Asked.Any(a => a.Call == call && a.Cases.SequenceEqual(["Dead"])), call + " was checked on a load case before it is shown");
            Check(w.Solved!.Unproven("AreaForceShell", "Dead") is null && w.Solved.Unproven("AreaForceShell", "Live")!.Contains("not proven yet"), "the load cases not checked yet say so");
            w.Prove(link, true); w.Prove(link, false);
            foreach (var call in Calls)
                foreach (var c in Worked)
                {
                    Check(fake.Asked.Any(a => a.Call == call && a.Cases.Contains(c)), $"{call} {c} was checked");
                    Check(w.Solved.Has(call, c) && w.Solved.Unproven(call, c) is null, $"{call} {c} is found the same");
                    Check(Worst(folder, fake, call, c, out _) < 1e-9, $"{call} {c} is the program's");
                }
            foreach (var call in Calls) Check(w.Solved.Has(call, "Modal") && (call.StartsWith("Joint") ? w.Solved.Unproven(call, "Modal") is null : w.Solved.Unproven(call, "Modal")!.Contains("not proven")), $"the modes of {call} are given, and say they are not proven until the first is found the same");
            fake.Asked.Clear();
            Check(w.Probe(link, Calls).SetEquals(Calls), "every call is by numbers");
            w.Finish(link, []);
            Check(fake.Asked.All(a => a.Cases.All(c => c is "Modal" or "P-DELTA")), "what was checked is not read twice: " + string.Join(", ", fake.Asked.Select(a => a.Call + " " + string.Join("/", a.Cases))));
        }));

        yield return ("results worked out at once: on a SAFE model a load case with nothing in it does not have the others shown", () => With((folder, fake, link) =>
        {
            // Dead comes first and gives nothing; every other load case of the shell and frame forces is not what is worked out.
            Quiet(folder, "Dead");
            fake.Factor = (c, _) => c == "Dead" ? 0 : 1;
            fake.ChangedCase = (call, c) => c == "Dead" ? 0 : call is "FrameForce" or "AreaForceShell" ? 1.001 : 1;
            var w = Safe(folder, Cases);
            var results = Path.Combine(folder, "results");
            var served = w.Fast(link, Calls);
            Check(served.Order().SequenceEqual(Calls.Except(["FrameForce", "AreaForceShell"]).Order()), "what is not SAFE's own is not shown: " + string.Join(", ", served) + "; " + string.Join("; ", w.SolvedNotes));
            Check(fake.Asked.All(a => !a.Cases.Contains("Dead")), "Dead proves nothing, so another was asked for first");
            Check(!NumericResults.Have(results, "AreaForceShell", Array.IndexOf(Cases, "PX")), "nor given when asked for");
            w.Prove(link, true); w.Prove(link, false); w.Probe(link, Calls); w.Finish(link, []);
            foreach (var call in Calls)
                foreach (var c in Worked.Where(c => c != "Dead")) Check(Worst(folder, fake, call, c, out _) < 1e-9, $"{call} {c} is the program's");
        }));

        yield return ("results worked out at once: on a SAFE model a call that gives nothing but zeros is not shown as proven by them", () => With((folder, fake, link) =>
        {
            // as the reactions of a mat on soil: the model moves, and three load cases have no reaction
            var w = Safe(folder, Cases);
            fake.ChangedCase = (call, _) => call == "JointReact" ? 0 : 1;
            foreach (var c in Cases.Where(c => c != "Modal")) Quiet(folder, c, reactions: true);
            Check(!w.Fast(link, Calls).Contains("JointReact") && w.SolvedNotes.Any(n => n.StartsWith("JointReact") && n.Contains("nothing but zeros")), string.Join("; ", w.SolvedNotes));
            w.Prove(link, true); w.Prove(link, false);
            Check(w.Probe(link, Calls).Contains("JointReact"), "SAFE's own reactions are read");
            w.Finish(link, []);
            foreach (var c in Worked) Check(NumericResults.InFolder(Path.Combine(folder, "results"), "JointReact", Array.IndexOf(Cases, c)), c + " is SAFE's own");
        }));

        yield return ("results worked out at once: on a SAFE model one load case that differs sends the whole call back to SAFE", () => With((folder, fake, link) =>
        {
            fake.ChangedCase = (call, c) => c == "Live" && call is "AreaForceShell" or "JointDispl" && c == "Live" ? 1.001 : 1;
            var w = Safe(folder, Cases);
            Check(w.Fast(link, Calls).Count == Calls.Length, "the first load case is the same");
            w.Prove(link, true); w.Prove(link, false);
            Check(!w.Solved!.Calls.Contains("AreaForceShell") && !w.Solved.Calls.Contains("JointDispl"), "both calls are given up: " + string.Join(", ", w.Solved.Calls));
            Check(!w.Solved.Has("AreaForceShell", "PX"), "for every load case");
            w.Probe(link, Calls); w.Finish(link, []);
            foreach (var call in new[] { "AreaForceShell", "JointDispl" })
                foreach (var c in Worked) Check(Worst(folder, fake, call, c, out var worked) < 1e-12 && !worked, $"{call} {c} is SAFE's own");
            Check(w.YNote is null, "and its joints are not taken from the .Y files on one load case: " + w.YNote);
        }));

        yield return ("results worked out at once: SAFE's own numbers choose whether a wall's corner is tied to the frame that ends at it", () => With((folder, fake, link) =>
        {
            string[] cases = ["DEAD", "LIVE", "PX", "TEMP", "MODAL", "P-DELTA"];
            // SAP2000's files, with no such ties, said to be SAFE's: ETABS's way is tried first
            var log = Path.Combine(folder, "s5.LOG");
            File.WriteAllText(log, File.ReadAllText(log).Replace("SAP2000", "SAFE"));
            var w = Safe(folder, cases, "s5");
            var calls = Calls.Where(c => c != "AreaStrainShell").ToArray();
            Check(w.Fast(link, calls).Count == calls.Length, string.Join("; ", w.SolvedNotes));
            w.Prove(link, true); w.Prove(link, false);
            foreach (var c in cases.Take(4)) Check(w.Solved!.Has("AreaJointForceShell", c) && w.Solved.Unproven("AreaJointForceShell", c) is null, "the joint forces are found the same: " + c + "; " + string.Join("; ", w.SolvedNotes));
        }, "s5"));

        // Two of Ehab's three analysed models of 2026-12-24 (his folders thick and soil; the third, thin, passes with CPM_SAFE_SOLVED).
        foreach (var (sample, about) in new[] { ("thick", "a thick slab with skew elements on beams, columns and a wall"), ("soil", "a slab on an area spring") })
            yield return ($"results worked out at once: SAFE 20.1's own numbers of {about}, every joint, frame and shell result of every load case and the first mode (Ehab 2026-12-24)", () =>
            {
                var folder = Path.Combine(Path.GetTempPath(), "cpm-solved-" + Guid.NewGuid().ToString("N")[..8]);
                try
                {
                    ZipFile.ExtractToDirectory(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples", $"solved-safe-{sample}.zip"), folder);
                    Sent(folder);
                }
                finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
            });

        // What is shown before SAFE's own tables are in (gaps line 32, built 2027-01-01), against SAFE 20.1's own numbers.
        yield return ("results worked out at once: SAFE's first results, made from the files alone, are SAFE 20.1's own numbers (2027-01-01)", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-solved-" + Guid.NewGuid().ToString("N")[..8]);
            try
            {
                ZipFile.ExtractToDirectory(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples", "solved-safe-thick.zip"), folder);
                File.WriteAllBytes(Path.Combine(folder, "thick.FDB"), new byte[16]);
                var fake = new ETABSv1.SolvedFake(File.ReadLines(Path.Combine(folder, ProgramRows)));
                var cases = fake.CasesOf("JointDispl").Where(fake.Loaded).ToArray();
                var model = OwnModel(cases); var early = Path.Combine(folder, "early");
                var calls = EarlyResults.Make(Path.Combine(folder, "thick.FDB"), early, CsiProgram.Safe, model, "S", out var why);
                Check(cases.Length > 1 && calls is { Count: > 3 }, $"{cases.Length} cases; ready: {string.Join(", ", calls ?? [])} {why}");
                var compared = 0;
                foreach (var call in calls!.Where(fake.Has))
                    for (var n = 0; n < cases.Length; n++)
                    {
                        var mine = NumericResults.Load(EarlyResults.Results(early), call, n); var (fields, rows) = fake.Rows(call, [cases[n]]);
                        Check(mine.Rows == rows.Count, $"{call} {cases[n]}: {mine.Rows} rows, SAFE gave {rows.Count}");
                        foreach (var (name, v) in mine.Numbers.Where(x => !x.Name.Contains("Angle") && Array.IndexOf(fields, x.Name) >= 0))
                        {
                            var k = Array.IndexOf(fields, name); var theirs = rows.Select(r => ETABSv1.SolvedFake.Number(r[k])).ToArray(); var big = Math.Max(theirs.Max(Math.Abs), 1e-3);
                            for (var i = 0; i < v.Length; i++) Check(Math.Abs(v[i] - theirs[i]) <= 1e-5 * big, $"{call} {cases[n]} row {i + 1}: {name} {v[i]}, SAFE gave {theirs[i]}");
                            compared += v.Length;
                        }
                    }
                Check(compared > 1000, compared + " values");
                var notes = new List<string>();
                Check(NumericResults.Tables(EarlyResults.Results(early), "S", ["Joint Displacements"], [cases[0]], notes, text: true, reading: true)?["Joint Displacements"] is not null && notes.Any(x => x.Contains("not proven yet")), "said to be not proven yet: " + string.Join("; ", notes));
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });

        yield return ("results worked out at once: SAFE 20.1 is checked on one load case of each kind, any other SAFE on every one", () => With((folder, fake, link) =>
        {
            var log = Path.Combine(folder, "m5.LOG");
            var said = File.ReadAllLines(log, System.Text.Encoding.Latin1);
            var first = Array.FindIndex(said, l => l.Trim().Length > 0);
            foreach (var (version, each) in new[] { (" SAFE Post Tensioning 64-bit 20.1.0 Build 1877 (Analysis Build 9888/64)", false), (" SAFE Post Tensioning 64-bit 22.7.0 Build 1 (Analysis Build 1/64)", true) })
            {
                said[first] = version;
                File.WriteAllLines(log, said, System.Text.Encoding.Latin1);
                if (Directory.Exists(Path.Combine(folder, "results"))) Directory.Delete(Path.Combine(folder, "results"), true);
                var w = Safe(folder, Cases);
                w.Fast(link, Calls);
                Check(w.Solved is { } s && s.EachCase == each, version + ": " + string.Join("; ", w.SolvedNotes));
            }
        }));

        // An analysed SAFE model, when somebody has sent one: a folder a model, with the files docs/NOT-PROVEN.md lists.
        if (Environment.GetEnvironmentVariable("CPM_SAFE_SOLVED") is { Length: > 0 } sent)
            foreach (var model in Directory.GetDirectories(sent).Append(sent).Where(d => Directory.GetFiles(d, "*.Y").Length == 1 && File.Exists(Path.Combine(d, ProgramRows))).Order())
            {
                yield return ($"SAFE's own analysed model {Path.GetFileName(model)}: its load tables from the model file are SAFE's", () => SafeLoads(model));
                yield return ($"SAFE's own analysed model {Path.GetFileName(model)}: every joint, frame and shell result worked out from its files is SAFE's", () => Sent(model, say: true));
            }

        // A script's folder (RX.cs: run-files, and numbers with a file a call): each static load case of one pattern, and the modes, against ETABS's own numbers.
        if (Environment.GetEnvironmentVariable("CPM_ETABS_NUMBERS") is { Length: > 0 } ran)
            yield return ($"ETABS's own numbers of {Path.GetFileName(ran)}: every frame and shell joint force worked out from its files is ETABS's (CPM_ETABS_NUMBERS)", () =>
            {
                static IEnumerable<string> Lines(string f) => File.ReadLines(f).Where(l => !l.StartsWith('#')).Select((l, i) => i == 0 ? $"== {Path.GetFileNameWithoutExtension(f)} ({l.Replace('\t', ' ')})" : l);
                var edb = Directory.GetFiles(Path.Combine(ran, "run-files"), "*.EDB").Single();
                var patterns = CsiProMax.ProgramFiles.SolvedMembers.Open(Path.ChangeExtension(edb, ".Y_")).Patterns.Select(p => p.Trim()).ToList();
                var fake = new ETABSv1.SolvedFake(Directory.GetFiles(Path.Combine(ran, "numbers"), "*.txt").SelectMany(Lines).Append("== CaseLoads (Case Pattern Factor)").Concat(patterns.Select(p => $"{p}\t{p}\t1")));
                var calls = new[] { "JointDispl", "FrameJointForce", "FrameForce", "AreaJointForceShell", "AreaForceShell" }.Where(fake.Has).ToArray();
                var cases = fake.CasesOf("JointDispl").Where(c => c == "Modal" || patterns.Contains(c)).ToArray();
                // CPM_ETABS_CASES=H1,H2: these too, with the reactions (the histories of RX7N, whose supports have frames that change along their length, 2027-01-01).
                if (Environment.GetEnvironmentVariable("CPM_ETABS_CASES") is { Length: > 0 } wanted) (cases, calls) = ([.. cases, .. wanted.Split(',')], [.. calls, "JointReact"]);
                var results = Path.Combine(ran, "results");
                if (Directory.Exists(results)) Directory.Delete(results, true);
                var w = new NumericResults.Writer(results, "S", cases, _ => { }) { YModel = edb };
                var link = new KiloNewtons(new WrappedApi(new MemoryEtabs(), new EtabsApi(fake.Model, typeof(ETABSv1.cSolvedSapModel))));
                w.Fast(link, calls); w.Prove(link, true); w.Prove(link, false);
                foreach (var l in w.SolvedNotes) Console.WriteLine("  " + l);
                var away = CsiProMax.ProgramFiles.SolvedMembers.Open(Path.ChangeExtension(edb, ".Y_")).Frames.Where(f => f.Frame.Away is not null).ToList();
                Console.WriteLine($"  {away.Count} frames away from their joints, not worked out: {string.Join(", ", away.Where(f => f.Frame.Why is not null).Select(f => f.Frame.Name + " " + f.Frame.Why))}");
                var s = w.Solved ?? throw new Exception("nothing worked out");
                // frames with hinges or tendons are ETABS's to give, which this file of numbers cannot select: the others are compared all the same
                var wrong = calls.Count(c => !s.Calls.Contains(c) && !w.SolvedNotes.Any(n => n.StartsWith(c + " is read from", StringComparison.Ordinal) && n.Contains("refused to select", StringComparison.Ordinal)));
                foreach (var call in calls)
                {
                    Console.WriteLine($"  {call}; left to ETABS: {string.Join(", ", s.Rest(call) ?? [])}");
                    foreach (var c in cases)
                        if (s.KindOf(call, c) is { } kind) { var why = s.Prove(call, kind, c, NumericResults.Call(link, call, c)); if (why is not null) wrong++; Console.WriteLine($"    {c}: {why ?? "the same"}"); }
                        else Console.WriteLine($"    {c}: not worked out");
                }
                Check(wrong == 0, $"{wrong} load cases differ");
            });

        yield return ("results worked out at once: SAFE's sent files are set against SAFE's own rows, with the loads of each case as the file says (CPM_SAFE_SOLVED)", () => With((folder, fake, _) =>
        {
            // ETABS's small model in the layout asked of SAFE: a case loaded otherwise than its name says is only right by its loads
            File.Delete(Path.Combine(folder, "m5.EDB"));
            var rows = Path.Combine(folder, "program.txt");
            File.Move(rows, Path.Combine(folder, ProgramRows));
            string[] loads = ["", "== CaseLoads (Case Pattern Factor)", "Dead\tDead\t1", "Live\tLive\t1", "PX\tPX\t1"];
            File.AppendAllLines(Path.Combine(folder, ProgramRows), loads);
            Sent(folder);
            var text = File.ReadAllText(Path.Combine(folder, ProgramRows));
            File.WriteAllText(Path.Combine(folder, ProgramRows), text.Replace("Live\tLive\t1", "Live\tLive\t2"));
            Directory.Delete(Path.Combine(folder, "results"), true);
            try { Sent(folder); }
            catch (Exception ex) when (ex.Message.Contains("is read from")) { return; }
            throw new Exception("a load case with twice its load is found the same");
        }));

        yield return ("SAFE 23.1's own result index reads as ETABS's: its load cases, their steps and where the displacements are", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-safe-y-" + Guid.NewGuid().ToString("N")[..8]);
            try
            {
                // samples/safe231-result-index.zip: the index of a run on a tester's PC (2026-11-27), 882 joints and no equations
                ZipFile.ExtractToDirectory(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples/safe231-result-index.zip"), folder);
                var (version, families) = CsiProMax.ProgramFiles.RunResults.ReadList(File.ReadAllText(Path.Combine(folder, "large.Y$$")));
                var read = CsiProMax.ProgramFiles.RunResults.ReadIndex(File.ReadAllBytes(Path.Combine(folder, "large.Y")), families);
                Check(version == 83, $"version {version}");
                Check(read.Select(c => c.Name).SequenceEqual(["DEAD", "LIVE", "~LLRF"]), "its load cases");
                Check(read.All(c => c.Kind == CsiProMax.ProgramFiles.RunCaseKind.LinearStatic && c.Steps == 1 && c.Results["Displ"].Single() is var (from, to) && to - from == 882 * 6 * 8), "six doubles a joint in each");
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });

        // Ahmed's large model, timed run of 2026-12-23: 5,318 of 120,000 elements' joint forces were not ETABS's until these two were known.
        yield return ("a tie ETABS makes along mesh edges holds a wall's corner as a frame does", () => With((folder, _, _) =>
        {
            var file = Path.Combine(folder, "m5.Y_");
            var m = CsiProMax.ProgramFiles.SolvedMembers.Open(file);
            Check(m.Shells.Any(s => s.Joints.Any(j => m.Framed[j])) && m.Framed.Any(f => !f), "the model has corners with a frame and without");
            // every frame named as ETABS names its own ties
            var b = File.ReadAllBytes(file);
            foreach (var name in m.Frames.Select(f => f.Frame.Name).Distinct())
            {
                byte[] had = [.. BitConverter.GetBytes(name.Length), .. System.Text.Encoding.Unicode.GetBytes(name)];
                for (int at = 0, i; (i = b.AsSpan(at).IndexOf(had)) >= 0; at += i + 1) if (at + i >= 16 && BitConverter.ToInt32(b, at + i - 24) == 0x1B59) b[at + i + 4] = (byte)'@';
            }
            File.WriteAllBytes(file, b);
            var tied = CsiProMax.ProgramFiles.SolvedMembers.Open(file);
            Check(tied.Frames.Count == 0, $"{tied.Frames.Count} frames still have results of their own");
            Check(tied.Framed.SequenceEqual(m.Framed), "the same corners are held");
        }));

        // ES3, 2027-01-01: concretes set to a Poisson's ratio of 0, 0.3 and 0.4 kept 0.2 in the other two, and their walls were left to ETABS.
        yield return ("an isotropic material is worked with its first E and Poisson's ratio, whatever older values stand beside them", () => With((folder, _, _) =>
        {
            var file = Path.Combine(folder, "m5.Y_");
            var of = CsiProMax.ProgramFiles.SolvedMembers.Open(file).Materials.First(m => m.Why is null && Math.Abs(m.Nu - 0.2) < 1e-12);
            var b = File.ReadAllBytes(file);
            byte[] had = [.. BitConverter.GetBytes(of.Name.Length), .. System.Text.Encoding.Unicode.GetBytes(of.Name)];
            var changed = new List<int>();
            for (int at = 0, i; (i = b.AsSpan(at).IndexOf(had)) >= 0; at += i + 1)
                if (at + i + had.Length is var q && q + 142 <= b.Length && BitConverter.ToDouble(b, q + 78) == of.E && BitConverter.ToDouble(b, q + 134) == of.Nu) { BitConverter.GetBytes(0.3).CopyTo(b, q + 134); changed.Add(q); }
            Check(changed.Count > 0, "its record");
            File.WriteAllBytes(file, b);
            var now = CsiProMax.ProgramFiles.SolvedMembers.Open(file).Materials.First(m => m.Name == of.Name);
            Check(now.Why is null && now.Nu == 0.3 && now.E == of.E && Math.Abs(now.G - of.E / 2.6) < 1e-9 * of.E, $"{now}");
            foreach (var q in changed) b[q + 1] = 1; // of another kind than isotropic
            File.WriteAllBytes(file, b);
            Check(CsiProMax.ProgramFiles.SolvedMembers.Open(file).Materials.First(m => m.Name == of.Name).Why is not null, "one that is not isotropic is left out");
        }));

        // ES3, 2027-01-01: the shares of a case of two or three patterns were read from where a case of four has them.
        yield return ("a nonlinear case's load factors at each step stand where its number of patterns puts them", () =>
        {
            foreach (var n in new[] { 1, 2, 3, 4 })
            {
                var b = new byte[156 + 4 * n + 4 * (152 + 8 * n)];
                BitConverter.GetBytes(n).CopyTo(b, 0);
                for (var k = 0; k < n; k++)
                {
                    BitConverter.GetBytes(k + 5).CopyTo(b, 4 + 4 * k);
                    for (var s = 0; s < 4; s++) BitConverter.GetBytes(10.0 * s + k).CopyTo(b, 156 + 4 * n + s * (152 + 8 * n) + 8 * k);
                }
                var read = CsiProMax.ProgramFiles.RunResults.Factors(b, 3) ?? throw new Exception($"{n} patterns are not read");
                Check(read.Patterns.SequenceEqual(Enumerable.Range(5, n)) && read.Start.SequenceEqual(Enumerable.Range(0, n).Select(k => (double)k)), $"the start with {n}");
                for (var s = 0; s < 3; s++) Check(read.Steps[s].SequenceEqual(Enumerable.Range(0, n).Select(k => 10.0 * (s + 1) + k)), $"step {s} with {n}");
                Check(CsiProMax.ProgramFiles.RunResults.Factors(b, 4) is null, "a record without all its steps");
            }
        });

        yield return ("a triangle takes three quarters of the membrane force of the P-delta case it starts from", () => With((folder, _, _) =>
        {
            var m = CsiProMax.ProgramFiles.SolvedMembers.Open(Path.Combine(folder, "m5.Y_"));
            using var y = CsiProMax.ProgramFiles.RunResults.Open(Path.Combine(folder, "m5.EDB"));
            var u = y.GetDisplacements(y.Case("PX"))!;
            var start = y.GetDisplacements(y.Case("Dead"))!.Select(d => d.Select(v => 1e4 * v).ToArray()).ToArray(); // made large: a floor carries little
            var none = new double[m.Patterns.Count];
            double Z(int j) => m.Xyz[3 * j + 2];
            var at = Enumerable.Range(0, m.Shells.Count).First(k => m.Shells[k].Joints.All(j => Math.Abs(Z(j) - Z(m.Shells[k].Joints[0])) < 1e-9)); // of the floor
            m.Shells[at] = m.Shells[at] with { Joints = m.Shells[at].Joints[..3], Axes = null, Loads = [] };
            var s = new CsiProMax.ProgramFiles.SolvedShells(m);
            double[] with = new double[24], without = new double[24], force = new double[32];
            Check(s.Joints(at, u, start, none, with) && s.Joints(at, u, null, none, without) && s.Work(at, start, none, force), "the triangle");
            double Mean(int c) => (force[c] + force[8 + c] + force[16 + c]) / 3; // F11, F22 and F12 along X and Y
            var j3 = m.Shells[at].Joints;
            double X(int k) => m.Xyz[3 * j3[k % 3]];
            double Y(int k) => m.Xyz[3 * j3[k % 3] + 1];
            var twice = (X(1) - X(0)) * (Y(2) - Y(0)) - (Y(1) - Y(0)) * (X(2) - X(0));
            var dx = Enumerable.Range(0, 3).Select(k => (Y(k + 1) - Y(k + 2)) / twice).ToArray();
            var dy = Enumerable.Range(0, 3).Select(k => (X(k + 2) - X(k + 1)) / twice).ToArray();
            var most = 0.0;
            for (var a = 0; a < 3; a++)
            {
                double gx = 0, gy = 0;
                for (var k = 0; k < 3; k++) { gx += dx[k] * u[j3[k]][a]; gy += dy[k] * u[j3[k]][a]; }
                for (var k = 0; k < 3; k++)
                {
                    var due = 0.75 * Math.Abs(twice) / 2 * (dx[k] * (Mean(0) * gx + Mean(2) * gy) + dy[k] * (Mean(2) * gx + Mean(1) * gy));
                    var got = with[6 * k + a] - without[6 * k + a];
                    most = Math.Max(most, Math.Abs(due));
                    Check(Math.Abs(got - due) <= 1e-9 * with.Max(Math.Abs) + 1e-6 * Math.Abs(due), $"joint {k + 1}, axis {a + 1}: {got}, {due} due");
                }
            }
            Check(most > 1e-6 * with.Max(Math.Abs), "the membrane force counts for something");
        }));

        yield return ("thick slabs and walls: SAP2000 26.3's own forces, strains and joint forces are the ones worked out from its files (Ahmed 2026-12-23)", () => With((folder, fake, _) =>
        {
            string[] cases = ["DEAD", "LIVE", "PX", "TEMP"], calls = ["AreaForceShell", "AreaStrainShell", "AreaJointForceShell"];
            var loads = cases.ToDictionary(c => c, c => (List<(string, double)>?)[(c, 1.0)]);
            var results = Path.Combine(folder, "results");
            Directory.CreateDirectory(results);
            var s = SolvedResults.Open(Path.Combine(folder, "s5-thick.sdb"), results, cases, loads, "kN", "m", out var why);
            Check(s is not null, why ?? "");
            foreach (var call in calls)
            {
                Check(s!.Take(call) is null, call + " is worked out");
                foreach (var c in cases)
                {
                    var mine = s.Rows(call, c);
                    var (fields, rows) = fake.Rows(call, [c]);
                    Check(mine.Rows == rows.Count && rows.Count == 24, $"{call} {c}: {mine.Rows} rows");
                    foreach (var (name, v) in mine.Numbers.Where(n => !n.Name.Contains("Angle") && n.Name != "StepNum"))
                    {
                        var theirs = rows.Select(r => ETABSv1.SolvedFake.Number(r[Array.IndexOf(fields, name)])).ToArray();
                        var off = theirs.Zip(v).Max(p => Math.Abs(p.First - p.Second)) / theirs.Max(Math.Abs);
                        Check(off < 1e-10, $"{call} {c} {name}: off by {off:0.0e0} of the largest");
                    }
                }
            }
        }, "s5-thick"));

        yield return ("a shell whose own axes lie a little out of its plane, as a warped one's do, gives the same forces as with them in it (SAP2000 26.3's sloping slabs, 2026-12-24)", () => With((folder, _, _) =>
        {
            var m = CsiProMax.ProgramFiles.SolvedMembers.Open(Path.Combine(folder, "s5-thick.Y_"));
            using var y = CsiProMax.ProgramFiles.RunResults.Open(Path.Combine(folder, "s5-thick.EDB"));
            var u = y.GetDisplacements(y.Case("PX"))!;
            double[] Of() { var o = new double[32]; Check(new CsiProMax.ProgramFiles.SolvedShells(m, false).Work(0, u, new double[m.Patterns.Count], o), "the element"); return o; }
            var flat = Of();
            var a = m.Shells[0].Axes ?? [1, 0, 0, 0, 1, 0, 0, 0, 1];
            foreach (var kept in new[] { 0, 1 }) // tilted about axis 1, then about axis 2
            {
                double c = Math.Cos(0.01), s = Math.Sin(0.01);
                var t = (double[])a.Clone();
                var other = 1 - kept;
                for (var k = 0; k < 3; k++) { t[3 * other + k] = c * a[3 * other + k] + s * a[6 + k]; t[6 + k] = c * a[6 + k] - s * a[3 * other + k]; }
                m.Shells[0] = m.Shells[0] with { Axes = t };
                Check(Of().Zip(flat).All(p => Math.Abs(p.First - p.Second) <= 1e-10 * flat.Max(Math.Abs)), $"tilted about axis {kept + 1}");
            }
        }, "s5-thick"));

        // 22 loose elements held at every corner; load pattern JjDc moves corner j of each one 0.01 in direction c, and nothing else.
        yield return ("thick shells of every shape: square, long, skew, warped and with three corners, other concretes, thicknesses, stiffness modifiers and turned axes, are SAP2000 26.3's own (TS1, 2026-12-24)", () => With((folder, _, _) =>
        {
            var m = CsiProMax.ProgramFiles.SolvedMembers.Open(Path.Combine(folder, "ts1.Y_"));
            var left = string.Join("; ", m.Shells.Where(x => x.Why is not null).Select(x => x.Name + ": " + x.Why));
            Check(left.Length == 0, "left to the program: " + left);
            Check(m.Shells.Count == 22 && m.Shells.Count(x => x.Joints.Length == 3) == 5, "22 elements, 5 with three corners");
            var shells = new CsiProMax.ProgramFiles.SolvedShells(m, false);
            // what the program lists: each element's corner in each pattern
            var theirs = new Dictionary<(string Kind, string Shell, string Joint, string Pattern), double[]>();
            foreach (var p in File.ReadLines(Path.Combine(folder, "program.txt")).Select(l => l.Split('\t')).Where(p => p[0] is "SHELL" or "JOINT"))
                theirs[(p[0], p[2], p[3], p[4])] = p.Skip(5).Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            var u = Enumerable.Range(0, m.JointNames.Count).Select(_ => new double[6]).ToArray();
            var none = new double[m.Patterns.Count];
            var wrong = new List<string>();
            for (var at = 0; at < m.Shells.Count; at++)
            {
                var e = m.Shells[at];
                int n = e.Joints.Length;
                double[] most = new double[14], off = new double[14], forces = new double[32], joints = new double[24];
                for (var j = 0; j < n; j++) for (var c = 0; c < 6; c++)
                {
                    u[e.Joints[j]][c] = 0.01;
                    Check(shells.Work(at, u, none, forces) && shells.Joints(at, u, null, none, joints), e.Name + " is worked out");
                    u[e.Joints[j]][c] = 0;
                    for (var k = 0; k < n; k++)
                    {
                        var joint = m.JointNames[e.Joints[k]];
                        double[] f = theirs[("SHELL", e.Name, joint, $"J{j}D{c + 1}")], r = theirs[("JOINT", e.Name, joint, $"J{j}D{c + 1}")];
                        for (var i = 0; i < 14; i++)
                        {
                            double their = i < 8 ? f[i] : r[i - 8], mine = i < 8 ? forces[8 * k + i] : joints[6 * k + i - 8];
                            most[i] = Math.Max(most[i], Math.Abs(their)); off[i] = Math.Max(off[i], Math.Abs(their - mine));
                        }
                    }
                }
                // forces, moments and shears each against the largest of their kind; then a corner's forces and its moments
                foreach (var (what, from, to) in new[] { ("membrane", 0, 3), ("moments", 3, 6), ("shears", 6, 8), ("joint forces", 8, 11), ("joint moments", 11, 14) })
                    if (off[from..to].Max() is var o && !(o < 1e-10 * most[from..to].Max())) wrong.Add($"{e.Name} {what} {o / most[from..to].Max():0.0e0}");
            }
            Check(wrong.Count == 0, "off from the program's own: " + string.Join("; ", wrong));
        }, "ts1"));

        yield return ("thick shells of every shape: the strains and stresses are SAP2000 26.3's own too (TS2, 2026-12-24)", () => With((folder, _, _) =>
        {
            var cases = Enumerable.Range(0, 24).Select(i => $"J{i / 6}D{i % 6 + 1}").ToArray();
            var results = Path.Combine(folder, "results");
            Directory.CreateDirectory(results);
            var s = SolvedResults.Open(Path.Combine(folder, "ts1.sdb"), results, cases, cases.ToDictionary(c => c, c => (List<(string, double)>?)[(c, 1.0)]), "kN", "m", out var why);
            Check(s is not null, why ?? "");
            var lines = File.ReadLines(Path.Combine(folder, "strains.txt")).Select(l => l.Split('\t')).ToList();
            foreach (var (call, kind, names) in new[] { ("AreaStrainShell", "STRAIN", new[] { "E11Top", "E22Top", "G12Top", "E11Bot", "E22Bot", "G12Bot", "G13Avg", "G23Avg" }), ("AreaStressShell", "STRESS", ["S11Top", "S22Top", "S12Top", "S11Bot", "S22Bot", "S12Bot", "S13Avg", "S23Avg"]) })
            {
                Check(s!.Take(call) is null, call + " is worked out");
                var wrong = new SortedSet<string>();
                foreach (var c in cases)
                {
                    var mine = s.Rows(call, c);
                    var theirs = lines.Where(l => l[0] == kind && l[4] == c).ToList();
                    Check(mine.Rows == theirs.Count && theirs.Count == 83, $"{call} {c}: {mine.Rows} rows of {theirs.Count}");
                    var ours = names.Select(n => mine.Numbers.First(x => x.Name == n).Values).ToArray();
                    foreach (var shell in Enumerable.Range(0, theirs.Count).GroupBy(r => theirs[r][2]))
                    {
                        // a face's six numbers against the largest of them, the two shears against theirs
                        foreach (var (from, to) in new[] { (0, 6), (6, 8) })
                        {
                            double most = 0, off = 0;
                            foreach (var r in shell) for (var k = from; k < to; k++)
                            {
                                var their = double.Parse(theirs[r][5 + k], System.Globalization.CultureInfo.InvariantCulture);
                                most = Math.Max(most, Math.Abs(their)); off = Math.Max(off, Math.Abs(their - ours[k][r]));
                            }
                            if (!(off <= 1e-9 * most)) if (most > 1e-9 * (kind == "STRAIN" ? 0.01 : 1e5)) wrong.Add($"{shell.Key} {names[from]}");
                        }
                    }
                }
                Check(wrong.Count == 0, call + " off from the program's own: " + string.Join("; ", wrong));
            }
        }, "ts1"));

        yield return ("a thick shell gives a deep cantilever strip its bending and its shear, and holds a plain curve exactly", () =>
        {
            const double E = 30e6, L = 4, B = 0.5, T = 1; const int N = 8;
            var mat = new CsiProMax.ProgramFiles.SolvedMembers.Material("C", E, E / 2, 0, 0, 0, null);
            var sec = new CsiProMax.ProgramFiles.SolvedMembers.ShellSection("S", 0, T, T, [1, 1, 1, 1, 1, 1], 0, null, true);
            foreach (var way in CsiProMax.ProgramFiles.ThickPlate.Ways)
            {
                double[] skew = [0, 0, 1, 0.1, 1.2, 1.1, -0.1, 0.9]; var d = new double[12]; var five = new double[20];
                for (var k = 0; k < 4; k++) { d[3 * k] = skew[2 * k] * skew[2 * k] / 2; d[3 * k + 1] = skew[2 * k]; }
                Check(CsiProMax.ProgramFiles.ThickPlate.Forces(4, skew, d, sec, mat, way, five), "the element");
                for (var g = 0; g < 4; g++) Check(Math.Abs(five[5 * g] / (E / 12) - 1) < 1e-9 && Enumerable.Range(1, 4).All(a => Math.Abs(five[5 * g + a]) < 1e-9 * E), $"{way}: a curvature of 1 is E t3/12 at every point");
                // the strip, held at one end and pushed by 1 at the other: joints 2i and 2i+1 across it
                double h = L / N; double[] xy = [-h / 2, -B / 2, h / 2, -B / 2, h / 2, B / 2, -h / 2, B / 2];
                var ke = new double[12, 12]; var row = new double[12];
                for (var i = 0; i < 12; i++) { var one = new double[12]; one[i] = 1; CsiProMax.ProgramFiles.ThickPlate.Joints(4, xy, one, sec, mat, way, row); for (var j = 0; j < 12; j++) ke[j, i] = row[j]; }
                for (var i = 0; i < 12; i++) for (var j = 0; j < i; j++) Check(Math.Abs(ke[i, j] - ke[j, i]) < 1e-9 * E, $"{way}: the stiffness is the same both ways");
                int n = 6 * N; var k2 = new double[n, n + 1];
                for (var e = 0; e < N; e++)
                {
                    int[] joint = [2 * e, 2 * e + 2, 2 * e + 3, 2 * e + 1];
                    for (var i = 0; i < 12; i++) for (var j = 0; j < 12; j++)
                    {
                        int a = 3 * joint[i / 3] + i % 3 - 6, b = 3 * joint[j / 3] + j % 3 - 6;
                        if (a >= 0 && b >= 0) k2[a, b] += ke[i, j];
                    }
                }
                k2[n - 6, n] = k2[n - 3, n] = 0.5;
                for (var c = 0; c < n; c++) for (var r = 0; r < n; r++) if (r != c) { var by = k2[r, c] / k2[c, c]; for (var j = c; j <= n; j++) k2[r, j] -= by * k2[c, j]; }
                var tip = k2[n - 3, n] / k2[n - 3, n - 3];
                double bend = L * L * L / (3 * E * B * T * T * T / 12), shear = L / (5.0 / 6 * E / 2 * B * T);
                Check(Math.Abs(tip / (bend + shear) - 1) < 0.01, $"{way}: the end moves {tip}, bending gives {bend} and shear {shear}");
            }
        });

        yield return ("results worked out at once: the run shows them first, and the Engine says when they are not proven yet", () =>
        {
            var root = SourceText.Root();
            var run = File.ReadAllText(Path.Combine(root, "src/CsiProMax.Assistant/Tools/EngineRun.cs"));
            int fast = run.IndexOf("numeric.Fast(", StringComparison.Ordinal), story = run.IndexOf("Reading the story, modal and design results first", StringComparison.Ordinal), rest = run.IndexOf("numeric.Prove(window.Link, first: false)", StringComparison.Ordinal);
            Check(fast > 0 && fast < story && story < rest, "shown before the story tables are read, and all proven after them");
            var viewer = File.ReadAllText(Path.Combine(root, "src/CsiProMax.Viewer/viewer.html"));
            Check(viewer.Contains("laterUnproven(") && viewer.Contains("(not proven)"), "the view says it");
        });
    }
}

namespace ETABSv1
{
    public interface cSolvedSapModel { cSolvedResults Results { get; } cSolvedLoadCases LoadCases { get; } cSolvedFrames FrameObj { get; } }
    public interface cSolvedFrames { int GetReleases(string Name, ref bool[] II, ref bool[] JJ, ref double[] StartValue, ref double[] EndValue); }
    public interface cSolvedLoadCases { cSolvedStatic StaticLinear { get; } }
    public interface cSolvedStatic { int GetLoads(string Name, ref int NumberLoads, ref string[] LoadType, ref string[] LoadName, ref double[] SF); }
    /// <summary>The results calls of ETABS's API, with their fields in its order.</summary>
    public interface cSolvedResults
    {
        cNumResultsSetup Setup { get; }
        // as an API may write them: this call's arguments with small first letters
        int AreaStrainShell(string Name, eNumItemTypeElm ItemTypeElm, ref int NumberResults, ref string[] obj, ref string[] elm, ref string[] pointElm, ref string[] loadCase, ref string[] stepType, ref double[] stepNum, ref double[] e11Top, ref double[] e22Top, ref double[] g12Top, ref double[] eMaxTop, ref double[] eMinTop, ref double[] eAngleTop, ref double[] eVMTop, ref double[] e11Bot, ref double[] e22Bot, ref double[] g12Bot, ref double[] eMaxBot, ref double[] eMinBot, ref double[] eAngleBot, ref double[] eVMBot, ref double[] g13Avg, ref double[] g23Avg, ref double[] gMaxAvg, ref double[] gAngleAvg);
        int AreaJointForceShell(string Name, eNumItemTypeElm ItemTypeElm, ref int NumberResults, ref string[] Obj, ref string[] Elm, ref string[] PointElm, ref string[] LoadCase, ref string[] StepType, ref double[] StepNum, ref double[] F1, ref double[] F2, ref double[] F3, ref double[] M1, ref double[] M2, ref double[] M3);
        int AreaStressShell(string Name, eNumItemTypeElm ItemTypeElm, ref int NumberResults, ref string[] Obj, ref string[] Elm, ref string[] PointElm, ref string[] LoadCase, ref string[] StepType, ref double[] StepNum, ref double[] S11Top, ref double[] S22Top, ref double[] S12Top, ref double[] SMaxTop, ref double[] SMinTop, ref double[] SAngleTop, ref double[] SVMTop, ref double[] S11Bot, ref double[] S22Bot, ref double[] S12Bot, ref double[] SMaxBot, ref double[] SMinBot, ref double[] SAngleBot, ref double[] SVMBot, ref double[] S13Avg, ref double[] S23Avg, ref double[] SMaxAvg, ref double[] SAngleAvg);
        int FrameJointForce(string Name, eNumItemTypeElm ItemTypeElm, ref int NumberResults, ref string[] Obj, ref string[] Elm, ref string[] PointElm, ref string[] LoadCase, ref string[] StepType, ref double[] StepNum, ref double[] F1, ref double[] F2, ref double[] F3, ref double[] M1, ref double[] M2, ref double[] M3);
        int JointDispl(string Name, eNumItemTypeElm ItemTypeElm, ref int NumberResults, ref string[] Obj, ref string[] Elm, ref string[] LoadCase, ref string[] StepType, ref double[] StepNum, ref double[] U1, ref double[] U2, ref double[] U3, ref double[] R1, ref double[] R2, ref double[] R3);
        int JointReact(string Name, eNumItemTypeElm ItemTypeElm, ref int NumberResults, ref string[] Obj, ref string[] Elm, ref string[] LoadCase, ref string[] StepType, ref double[] StepNum, ref double[] F1, ref double[] F2, ref double[] F3, ref double[] M1, ref double[] M2, ref double[] M3);
        int FrameForce(string Name, eNumItemTypeElm ItemTypeElm, ref int NumberResults, ref string[] Obj, ref double[] ObjSta, ref string[] Elm, ref double[] ElmSta, ref string[] LoadCase, ref string[] StepType, ref double[] StepNum, ref double[] P, ref double[] V2, ref double[] V3, ref double[] T, ref double[] M2, ref double[] M3);
        int AreaForceShell(string Name, eNumItemTypeElm ItemTypeElm, ref int NumberResults, ref string[] Obj, ref string[] Elm, ref string[] PointElm, ref string[] LoadCase, ref string[] StepType, ref double[] StepNum, ref double[] F11, ref double[] F22, ref double[] F12, ref double[] FMax, ref double[] FMin, ref double[] FAngle, ref double[] FVM, ref double[] M11, ref double[] M22, ref double[] M12, ref double[] MMax, ref double[] MMin, ref double[] MAngle, ref double[] V13, ref double[] V23, ref double[] VMax, ref double[] VAngle);
    }

    /// <summary>A program that answers each results call with the rows ETABS gave for the capture model.</summary>
    public sealed class SolvedFake : cSolvedSapModel, cSolvedFrames, cSolvedLoadCases, cSolvedStatic, cNumResultsSetup
    {
        private readonly Dictionary<string, (string[] Fields, List<string[]> Rows)> _tables = new(StringComparer.Ordinal);
        private readonly List<string> _selected = [];
        /// <summary>Each call made, with the load cases it was asked for and the object ("All", or one element).</summary>
        public List<(string Call, string[] Cases, string Name)> Asked = [];
        /// <summary>What an element's values are multiplied by, for a program that works it out otherwise.</summary>
        public Func<string, string, double> Changed = (_, _) => 1;
        /// <summary>And what a load case's are, by the call and the case.</summary>
        public Func<string, string, double> ChangedCase = (_, _) => 1;
        /// <summary>A load case the program does not come back from.</summary>
        public string? Silent;
        /// <summary>The objects selected in the program, whose rows are given when no name is asked for (SelectionElm).</summary>
        public HashSet<string> Picked = [];

        /// <summary>The load cases a call has rows for, in the file's order.</summary>
        public string[] CasesOf(string call) => _tables[call] is var (fields, rows) ? rows.Select(r => r[Array.IndexOf(fields, "LoadCase")]).Distinct().ToArray() : [];

        /// <summary>Whether the file has a call's rows.</summary>
        public bool Has(string call) => _tables.TryGetValue(call, out var t) && t.Rows.Count > 0;

        /// <summary>Whether the file gives a load case's loads: a linear static one.</summary>
        public bool Loaded(string loadCase) => _tables.TryGetValue("CaseLoads", out var t) && t.Rows.Any(r => r[0] == loadCase);

        /// <summary>The factor of a load case's pattern.</summary>
        public Func<string, string, double> Factor = (_, _) => 1;
        /// <summary>Gives a load case the rows another has.</summary>
        public void Copy(string call, string from, string to)
        {
            var (fields, rows) = _tables[call];
            var lc = Array.IndexOf(fields, "LoadCase");
            rows.AddRange(rows.Where(r => r[lc] == from).Select(r => r.Select((x, i) => i == lc ? to : x).ToArray()).ToList());
        }

        public SolvedFake(IEnumerable<string> lines)
        {
            List<string[]> rows = [];
            foreach (var line in lines)
                if (line.StartsWith("== ", StringComparison.Ordinal))
                    _tables[line.Split(' ')[1]] = (line[(line.IndexOf('(') + 1)..line.IndexOf(')')].Split(' '), rows = []);
                else if (line.Length > 0) rows.Add(line.Split('\t'));
            // what SAFE said of each frame's ends (scripts/check-safe-results.ps1): let go or not, then the spring that holds it
            if (_tables.TryGetValue("Releases", out var ends))
            {
                var of = ends.Rows.Where(x => x.Length == 25).ToDictionary(x => x[0], x => Enumerable.Range(1, 12).Select(i => x[i] == "True" ? Number(x[i + 12]) : double.PositiveInfinity).ToArray());
                Ends = n => of.GetValueOrDefault(n);
            }
            Results = DispatchProxy.Create<cSolvedResults, Answers>();
            ((Answers)(object)Results).Of = this;
        }

        public cSolvedSapModel Model => this;
        public cSolvedResults Results { get; }
        public cSolvedLoadCases LoadCases => this;
        public cSolvedStatic StaticLinear => this;
        public cSolvedFrames FrameObj => this;
        /// <summary>What holds the ends of a frame let go, six for each (null: it has no releases, or is not known).</summary>
        public Func<string, double[]?> Ends = _ => null;

        public int GetReleases(string Name, ref bool[] II, ref bool[] JJ, ref double[] StartValue, ref double[] EndValue)
        {
            if (Ends(Name) is not { } s) return 1;
            II = s[..6].Select(double.IsFinite).ToArray(); JJ = s[6..].Select(double.IsFinite).ToArray();
            StartValue = s[..6].Select(v => double.IsFinite(v) ? v : 0).ToArray(); EndValue = s[6..].Select(v => double.IsFinite(v) ? v : 0).ToArray();
            return 0;
        }

        public static double Number(string s) => double.Parse(s, System.Globalization.CultureInfo.InvariantCulture);

        public int GetLoads(string Name, ref int NumberLoads, ref string[] LoadType, ref string[] LoadName, ref double[] SF)
        {
            if (_tables.TryGetValue("CaseLoads", out var loads))
            {
                var mine = loads.Rows.Where(r => r[0] == Name).ToList();
                if (mine.Count == 0) return 1;
                NumberLoads = mine.Count; LoadType = mine.Select(_ => "Load").ToArray(); LoadName = mine.Select(r => r[1]).ToArray(); SF = mine.Select(r => Number(r[2])).ToArray();
                return 0;
            }
            if (Name is "Modal" or "MODAL" or "P-DELTA") return 1;
            NumberLoads = 1; LoadType = ["Load"]; LoadName = [Name]; SF = [Factor(Name, "")];
            return 0;
        }

        public int DeselectAllCasesAndCombosForOutput() { _selected.Clear(); return 0; }
        public int SetCaseSelectedForOutput(string name, bool selected) { _selected.Add(name); return 0; }
        public int SetComboSelectedForOutput(string name, bool selected) { _selected.Add(name); return 0; }
        public int SetOptionMultiStepStatic(int value) => 0;
        /// <summary>Gives the first mode only until every one is asked for, as the programs do.</summary>
        public bool FirstMode;
        public bool AllModes { get; private set; }
        public int GetOptionModeShape(ref int first, ref int last, ref bool all) { (first, last, all) = (1, 1, AllModes); return 0; }
        public int SetOptionModeShape(int first, int last, bool all) { AllModes = all; return 0; }

        /// <summary>The rows of some load cases (changed as asked), with their fields' names.</summary>
        public (string[] Fields, List<string[]> Rows) Rows(string call, IReadOnlyList<string> cases, string element = "All")
        {
            var (fields, rows) = _tables[call];
            int Of(string name) => Array.FindIndex(fields, f => f.Equals(name, StringComparison.OrdinalIgnoreCase)); // SAFE's API writes the strains' names small
            int lc = Of("LoadCase"), elm = Of("Elm"), values = Of("StepNum") + 1;
            return (fields, rows.Where(r => cases.Contains(r[lc]) && (element == "All" || element == "" && Picked.Contains(r[0]) || r[elm] == element || r[0] == element)).Select(r =>
            {
                var by = Changed(call, r[elm]) * ChangedCase(call, r[lc]);
                return by == 1 ? r : r.Select((x, i) => i < values ? x : (Number(x) * by).ToString("R", System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            }).ToList());
        }

        public class Answers : DispatchProxy
        {
            internal SolvedFake Of = null!;

            protected override object? Invoke(MethodInfo? method, object?[]? args)
            {
                if (method!.Name == "get_Setup") return Of;
                Of.Asked.Add((method.Name, [.. Of._selected], (string)args![0]!));
                if (Of.Silent is { } silent && Of._selected.Contains(silent)) throw new System.Runtime.InteropServices.COMException("it did not come back from the call");
                var (fields, rows) = Of.Rows(method.Name, Of._selected, (string)args[0]!);
                if (Of.FirstMode && !Of.AllModes) rows = rows.Where(r => r[Array.IndexOf(fields, "StepType")] != "Mode" || Number(r[Array.IndexOf(fields, "StepNum")]) == 1).ToList();
                var ps = method.GetParameters();
                args[2] = rows.Count;
                for (var i = 3; i < ps.Length; i++)
                {
                    var k = Array.FindIndex(fields, f => f.Equals(ps[i].Name, StringComparison.OrdinalIgnoreCase));
                    args[i] = ps[i].ParameterType.GetElementType() == typeof(string[]) ? rows.Select(r => r[k].Length == 0 ? null : r[k]).ToArray() /* ETABS gives a name it does not have as null */ : rows.Select(r => Number(r[k])).ToArray();
                }
                return 0;
            }
        }
    }
}
