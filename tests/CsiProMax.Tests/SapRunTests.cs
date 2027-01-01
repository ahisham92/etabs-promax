using System.Globalization;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.ProgramFiles;

/// <summary>
/// The results that SAP2000 was still asked for, made from its own solver files and held against the numbers its API and its tables gave for the
/// same run: tendons, element joint forces of a time history, section cuts that are turned or drawn (Ahmed 2027-01-01: "How 0 left and yet you are
/// telling me still read in sap"). RS8 is our own small model, solved by SAP2000 26.3 on 2027-01-01; CPM_SAP_RUNS = a folder of such runs.
/// </summary>
static class SapRunTests
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }

    /// <summary>A run's file as it came from the PC, one row a line.</summary>
    internal static (string[] Fields, List<string[]> Rows) Table(string folder, string name)
    {
        var lines = File.ReadAllLines(Path.Combine(folder, name + ".txt")).Where(l => !l.StartsWith('#')).Select(l => l.Split('\t')).ToList();
        return (lines[0], [.. lines.Skip(1)]);
    }

    /// <summary>Every row of a call against ours, by element, joint or station, load case and step; what differs, and how many values were compared by load case.</summary>
    static List<string> Compare(string folder, string call, SolvedResults solved, Func<string, bool> element, Func<string, bool> wanted, out Dictionary<string, int> compared, int each = 1)
    {
        var (f, rows) = Table(folder, call);
        int At(string n) => Array.IndexOf(f, n);
        int elm = At("Elm"), at = At("LoadCase"), type = At("StepType"), step = At("StepNum"), point = At("PointElm"), sta = At("ElmSta");
        var odd = new List<string>(); compared = [];
        foreach (var of in rows.Where(r => element(r[elm]) && wanted(r[at]) && solved.KindOf(call, r[at]) is not null).GroupBy(r => r[at]))
        {
            var steps = solved.StepsOfCase(of.Key) > 1;
            var most = new Dictionary<int, double>();
            var times = of.Select(r => r[step]).Distinct().ToList();
            // a history's step by its time, as the sample keeps only each tenth
            var when = solved.HistoryOf(of.Key) is { } h ? Enumerable.Range(0, h.Steps).ToList().ConvertAll(k => solved.StepName(of.Key, k)) : null;
            foreach (var g in of.GroupBy(r => r[step]))
            {
                var index = when is null ? times.IndexOf(g.Key) : when.FindIndex(t => Math.Abs(t - Num(g.Key)) < 1e-6);
                if (steps && index % each != 0) continue;
                var mine = steps ? solved.Step(call, of.Key, index + 1) : solved.Rows(call, of.Key);
                string N(double v) => Math.Round(v, 6).ToString(CultureInfo.InvariantCulture);
                var e = mine.Texts.First(t => t.Name == "Elm").Values; var p = mine.Texts.FirstOrDefault(t => t.Name == "PointElm").Values; var s = mine.Numbers.FirstOrDefault(t => t.Name == "ElmSta").Values;
                var ty = mine.Texts.First(t => t.Name == "StepType").Values; var nu = mine.Numbers.First(t => t.Name == "StepNum").Values;
                var plain = !steps && !solved.IsModes(of.Key);
                var by = Enumerable.Range(0, mine.Rows).ToLookup(i => $"{e[i].Trim()}|{p?[i].Trim()}|{(s is null ? "" : N(s[i]))}|{(plain ? ty[i].Replace("Single Value", "", StringComparison.Ordinal) : steps ? "" : N(nu[i]))}");
                foreach (var key in g.GroupBy(r => $"{r[elm].Trim()}|{(point < 0 ? "" : r[point].Trim())}|{(sta < 0 ? "" : N(Num(r[sta])))}|{(plain ? r[type] : steps ? "" : N(Num(r[step])))}"))
                {
                    var ours = by[key.Key].ToList(); var k = 0;
                    foreach (var r in key)
                    {
                        if (k >= ours.Count) { odd.Add($"{call} {of.Key}: only SAP2000's {key.Key}; ours {string.Join(" ", by.Select(x => x.Key).Where(x => x.StartsWith(key.Key.Split('|')[0], StringComparison.Ordinal)).Take(3))}"); break; }
                        var i = ours[k++];
                        foreach (var (name, values) in mine.Numbers.Where(n => At(n.Name) >= 0 && n.Name is not ("ElmSta" or "ObjSta" or "StepNum")))
                        {
                            compared[of.Key] = compared.GetValueOrDefault(of.Key) + 1;
                            var c = At(name);
                            if (!most.TryGetValue(c, out var big)) most[c] = big = of.Max(x => Math.Abs(Num(x[c])));
                            var theirs = Num(r[c]);
                            if (!(Math.Abs(values[i] - theirs) <= 5e-9 + 2e-6 * big)) odd.Add($"{call} {of.Key} {g.Key} {key.Key} {name}: {values[i]:R}, SAP2000 gave {theirs:R}");
                        }
                    }
                }
            }
        }
        return odd;
    }

    internal static double Num(string s) => s.Length == 0 ? 0 : double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);

    static string Few(List<string> odd) => string.Concat(odd.Take(10).Select(o => "\n          " + o)) + (odd.Count > 10 ? $"\n          ... {odd.Count:N0}" : "");

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("sap2000's own runs: tendons, every force and joint force in every load case, step and mode is SAP2000's own (RS8, 2027-01-01)", () => Each((run, folder, model, solved) =>
        {
            Check(solved.Members.Frames.Count(f => solved.Members.Sections[f.Frame.Section].Tendon && f.Frame.Why is null) > 0, "the tendon's pieces are read: " + string.Join("; ", solved.Members.Frames.Where(f => f.Frame.Why is not null).Select(f => f.Frame.Name + " " + f.Frame.Why)));
            foreach (var call in new[] { "FrameForce", "FrameJointForce" })
            {
                if (solved.Take(call) is { } not) throw new Exception($"{run} {call}: {not}");
                var odd = Compare(folder, call, solved, e => e.StartsWith("TND", StringComparison.Ordinal), _ => true, out var n);
                Console.WriteLine($"      {run} {call}: {string.Join(", ", n.Select(x => $"{x.Key} {x.Value}"))}, {odd.Count} differ");
                Check(odd.Count == 0 && n.Count > 3, $"{run}: {odd.Count} differ{Few(odd)}");
            }
        }));
        foreach (var t in More().Concat(Cuts()).Concat(Etabs()).Concat(Solids())) yield return t;
    }

    static IEnumerable<(string, Action)> More()
    {
        yield return ("sap2000's own runs: time histories, every element joint force of every frame, tendon and shell at every step is SAP2000's own, and the modes' and spectra's (RS8, 2027-01-01)", () => Each((run, folder, model, solved) =>
        {
            foreach (var call in new[] { "FrameForce", "FrameJointForce", "AreaJointForceShell" })
            {
                if (solved.Take(call) is { } not) throw new Exception($"{run} {call}: {not}");
                // a few steps of each history: all of them are a minute. The wave's piles have a station of their own at the water's surface, which comes with the program's rows
                var odd = Compare(folder, call, solved, e => call != "FrameForce" || !e.StartsWith("WP", StringComparison.Ordinal), c => solved.HistoryOf(c) is not null || solved.IsModes(c) || solved.IsSpectrum(c), out var n, Environment.GetEnvironmentVariable("CPM_SAP_ALL") is not null ? 1 : 10);
                Console.WriteLine($"      {run} {call}: {string.Join(", ", n.Select(x => $"{x.Key} {x.Value}"))}, {odd.Count} differ");
                Check(odd.Count == 0 && (run != "RS8" || n.ContainsKey("LMH")), $"{run}: {odd.Count} differ{Few(odd)}");
            }
        }));
    }

    static IEnumerable<(string, Action)> Cuts()
    {
        yield return ("sap2000's own runs: section cuts, turned and by drawn areas, every force in every load case is SAP2000's own (RS8, 2027-01-01)", () => Each((run, folder, model, solved) =>
        {
            var (made, same, odd) = CutsAgainst(Path.Combine(folder, "../tables"), model, CsiProgram.Sap2000, solved);
            Console.WriteLine($"      {run}: {string.Join(" ", made)}: {same:N0} values, {odd.Count} differ; left to the program: {EarlyCuts.Defs(model.Model).Left}");
            Check(odd.Count == 0 && (run != "RS8" || made.Count >= 17), $"{run}: {odd.Count} differ{Few(odd)}");
        }, r => File.Exists(Path.Combine(r, "tables", EarlyCuts.Name + ".txt"))));
    }

    /// <summary>The same of ETABS: RS9B, whose cuts go through walls cut by the mesh, in part and whole, leaning, turned and through the whole building.</summary>
    static IEnumerable<(string, Action)> Etabs()
    {
        yield return ("etabs's own run: section cuts, turned, by drawn areas and through meshed walls, every force in every load case is ETABS's own (RS9B, ETABS 23.2, 2027-01-01)", () =>
        {
            var here = Path.Combine(Path.GetTempPath(), "cpm-etabs-cuts-" + Guid.NewGuid().ToString("N")[..8]);
            try
            {
                Directory.CreateDirectory(here);
                var root = Environment.GetEnvironmentVariable("CPM_ETABS_CUTS");
                if (root is not { Length: > 0 }) System.IO.Compression.ZipFile.ExtractToDirectory(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples/solved-cuts.zip"), root = Path.Combine(here, "run"));
                var file = Directory.GetFiles(root, "*.EDB").Single();
                var model = new OfflineEtabs(EdbModel.Read(ProgramFile.Read(File.ReadAllBytes(file))));
                model.ShowIn(new() { Force = "kN", Length = "m" });
                var solved = SolvedResults.Early(file, Directory.CreateDirectory(Path.Combine(here, "results")).FullName, SolvedResults.CasesOf(model.Model), model.Model.LoadCases.DistinctBy(c => c.Name).ToDictionary(c => c.Name, EarlyResults.LoadsOf), "kN", "m", out var why) ?? throw new Exception(why);
                solved.Give(model.Model);
                var (made, same, odd) = CutsAgainst(Path.Combine(root, "tables"), model, CsiProgram.Etabs, solved);
                Console.WriteLine($"      {string.Join(" ", made)}: {same:N0} values, {odd.Count} differ; left to the program: {EarlyCuts.Defs(model.Model).Left}");
                Check(odd.Count == 0 && made.Count == 10, $"{odd.Count} differ: {string.Join(", ", odd.GroupBy(o => o.Split((char)124)[0]).Select(g => $"{g.Key} {g.Count()}"))}{Few(odd)}");
            }
            finally { try { Directory.Delete(here, true); } catch (IOException) { } }
        });
    }

    /// <summary>Solids that are shaken and loaded in time histories, and load cases whose loads have a range of steps or repeat: RS10.</summary>
    static IEnumerable<(string, Action)> Solids()
    {
        yield return ("sap2000's own run: solids' joint forces, stresses and strains and planes' stresses in time histories of the ground and of loads on them and in load cases of several steps, largest and smallest, are SAP2000's own (RS10, 26.3, 2027-01-01)", () => Each10((folder, model, solved) =>
        {
            var tables = EarlySolids.Make(solved, SolvedResults.CasesOf(model.Model), new Dictionary<string, Combos.Def>());
            if (EarlyPlanes.Make(solved, SolvedResults.CasesOf(model.Model), new Dictionary<string, Combos.Def>()) is { } planes) tables.Add((EarlyPlanes.Stresses, planes));
            foreach (var (call, name, fields) in new[] { ("SolidJointForce", EarlySolids.Forces, new[] { "F1", "F2", "F3" }), ("SolidStress", EarlySolids.Stresses, ["S11", "S22", "S33", "S12", "S13", "S23"]), ("SolidStrain", EarlySolids.Strains, ["E11", "E22", "E33", "G12", "G13", "G23"]), ("AreaStressPlane", EarlyPlanes.Stresses, ["S11", "S22", "S33", "S12"]) })
            {
                var (f, rows) = Table(folder, call);
                int elm = Array.FindIndex(f, x => x.Equals("Elm", StringComparison.OrdinalIgnoreCase)), point = Array.IndexOf(f, "PointElm"), at = Array.IndexOf(f, "LoadCase");
                var made = tables.First(t => t.Name == name).Data;
                Check(made.Rows.All(r => !r[3].StartsWith("MR", StringComparison.Ordinal) || r[4] == "LinMSStat"), $"{name}: the kind of a case of several steps");
                var mine = made.Fields.ToList();
                var by = made.Rows.ToDictionary(r => $"{r[1]}|{r[2]}|{r[3]}|{r[5]}|{r[6]}");
                int same = 0; var odd = new List<string>(); var cases = new HashSet<string>();
                foreach (var g in rows.Where(r => solved.HistoryOf(r[at]) is not null || r[at].StartsWith("MR", StringComparison.Ordinal)).GroupBy(r => r[at]))
                    foreach (var field in fields)
                    {
                        int c = Array.IndexOf(f, field), m = mine.IndexOf(field);
                        var most = g.Max(r => Math.Abs(Num(r[c])));
                        foreach (var who in g.GroupBy(r => $"{r[elm].Trim()}|{r[point].Trim()}"))
                            foreach (var (word, v) in new[] { ("Max", who.Max(r => Num(r[c]))), ("Min", who.Min(r => Num(r[c]))) })
                            {
                                if (!by.TryGetValue($"{who.Key}|{g.Key}|{word}|", out var ours)) { odd.Add($"{g.Key} {who.Key}: no row"); continue; }
                                cases.Add(g.Key);
                                if (Math.Abs(Num(ours[m]) - v) <= 1e-9 + 2e-6 * most) same++; else odd.Add($"{call} {g.Key} {who.Key} {field} {word}: {ours[m]}, SAP2000 gave {v:R}");
                            }
                    }
                Console.WriteLine($"      RS10 {call}: {string.Join(" ", cases)}, {same:N0} values, {odd.Count} differ");
                Check(odd.Count == 0 && cases.Count == 14, $"{odd.Count} differ{Few(odd)}");
            }
        }));
        yield return ("sap2000's own run: load cases whose loads have a range of their steps, or repeat, every step of every frame is SAP2000's own (RS10, 26.3, 2027-01-01)", () => Each10((folder, model, solved) =>
        {
            foreach (var call in new[] { "FrameForce", "FrameJointForce" })
            {
                var odd = Compare(folder, call, solved, _ => true, c => c.StartsWith("MR", StringComparison.Ordinal), out var n);
                Console.WriteLine($"      RS10 {call}: {string.Join(", ", n.Select(x => $"{x.Key} {x.Value}"))}, {odd.Count} differ");
                Check(odd.Count == 0 && n.Count == 8, $"{odd.Count} differ{Few(odd)}");
            }
        }));
        yield return ("sap2000's own run: plane areas' joint forces stand in the table of the shells', each load case, mode, step and combination as in SAP2000's own (RS10, 26.3, 2027-01-01)", () => Each10((folder, model, solved) =>
        {
            const string name = EarlyPlanes.Forces;
            var (f, rows) = Table(folder, name);
            int At(string n) => Array.IndexOf(f, n);
            int oc = At("OutputCase"), st = At("StepType"), f1 = At("F1");
            // as a run leaves it: the results folder beside the analysed copy
            var results = Path.Combine(folder, "../results");
            (model, solved) = Open(Directory.GetFiles(Path.Combine(folder, ".."), "*.sdb").Single(), results);
            if (solved.Take("AreaJointForceShell") is { } not) throw new Exception(not);
            var names = SolvedResults.CasesOf(model.Model).ToList();
            File.WriteAllText(Path.Combine(results, "index.json"), new JsonObject { ["stamp"] = "S", ["cases"] = new JsonArray(names.Select(c => (JsonNode)c).ToArray()), ["calls"] = new JsonArray("AreaJointForceShell") }.ToJsonString());
            solved.Save();
            var odd = new List<string>(); var same = 0; var seen = new HashSet<string>();
            foreach (var g in rows.Where(r => r.Length > f1 + 5).GroupBy(r => r[oc]))
            {
                // a load case of several steps is asked for a step at a time, as the Engine's page does, and for its largest and smallest
                var many = g.Any(r => r[st] is "Step" or "Time"); var order = g.Select(r => r[st + 1]).Distinct().OrderBy(Num).ToList();
                var asked = many ? order.Select((x, i) => (Name: $"{g.Key} \u00B7 Step {i + 1}", Rows: g.Where(r => r[st + 1] == x).ToList())).ToList() : [(g.Key, g.ToList())];
                foreach (var (ask, own) in asked)
                {
                    var notes = new List<string>(); var served = new List<string>();
                    var t = NumericResults.Tables(results, "S", [name], [ask], notes, served, Combos.Of(model.Model.Combos))![name]!;
                    var m = t["fields"]!.AsArray().Select(x => x!.ToString()).ToList(); var mine = t["rows"]!.AsArray().Select(r => r!.AsArray().Select(x => x!.ToString()).ToArray()).ToList();
                    Check(served.Count == 1 && notes.Any(n => n.Contains("third and fourth", StringComparison.Ordinal)), $"{ask}: {string.Join("; ", notes)}");
                    string Mine(string[] r) => $"{r[m.IndexOf("Element")].Trim()}|{r[m.IndexOf("Joint")].Trim()}|{(many || r[m.IndexOf("StepType")] == "Single Value" ? "" : r[m.IndexOf("StepType")] + (r[m.IndexOf("StepType")] == "Mode" ? r[m.IndexOf("StepNum")] : ""))}";
                    var by = mine.ToDictionary(Mine);
                    var most = own.Max(r => Enumerable.Range(0, 3).Max(k => Math.Abs(Num(r[f1 + k]))));
                    foreach (var r in own)
                    {
                        if (!by.Remove($"{r[1]}|{r[2]}|{(many ? "" : r[st] + (r[st] == "Mode" ? r[st + 1] : ""))}", out var o)) { odd.Add($"{ask} {r[1]} {r[2]} {r[st]}: no row"); continue; }
                        for (var k = 0; k < 6; k++) if (Math.Abs(Num(r[f1 + k]) - Num(o[m.IndexOf(f[f1 + k])])) <= 1e-7 + 2e-6 * most) same++; else odd.Add($"{ask} {r[1]} {r[2]} {r[st]} {f[f1 + k]}: {o[m.IndexOf(f[f1 + k])]}, SAP2000 gave {r[f1 + k]}");
                    }
                    odd.AddRange(by.Keys.Select(x => $"{ask}: {x} is not in SAP2000's"));
                }
                seen.Add(g.Key);
            }
            // and as a table of their own, which a model without shells has: the largest and smallest of a load case of several steps
            var own1 = EarlyPlanes.JointForces(solved, names, Combos.Of(model.Model.Combos), alone: true) ?? throw new Exception("no table of the planes alone");
            var g1 = own1.Fields.ToList();
            foreach (var r in rows.Where(r => r.Length > f1 + 5 && r[0].StartsWith("PL", StringComparison.Ordinal) && r[st] is not ("Step" or "Time")))
            {
                var o = own1.Rows.Where(x => x[1] == r[1] && x[2] == r[2] && x[3] == r[oc] && x[5] == r[st] && x[6] == r[st + 1]).ToList();
                if (o.Count != 1) { odd.Add($"alone: {o.Count} rows of {string.Join(" ", r.Take(f1))}"); continue; }
                for (var k = 0; k < 3; k++) if (Math.Abs(Num(r[f1 + k]) - Num(o[0][g1.IndexOf("F1") + k])) <= 1e-6 + 2e-6 * Math.Abs(Num(r[f1 + k]))) same++; else odd.Add($"alone: {string.Join(" ", r.Take(f1))} {f[f1 + k]}: {o[0][g1.IndexOf("F1") + k]}, SAP2000 gave {r[f1 + k]}");
            }
            Console.WriteLine($"      RS10 {name}: {string.Join(" ", seen)}, {same:N0} values, {odd.Count} differ");
            Check(odd.Count == 0 && seen.Count >= 20, $"{odd.Count} differ{Few(odd)}");
        }));
    }

    static void Each10(Action<string, OfflineEtabs, SolvedResults> use)
    {
        var here = Path.Combine(Path.GetTempPath(), "cpm-rs10-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            Directory.CreateDirectory(here);
            var root = Environment.GetEnvironmentVariable("CPM_SAP_RS10");
            if (root is not { Length: > 0 }) System.IO.Compression.ZipFile.ExtractToDirectory(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples/solved-sap-solids.zip"), root = Path.Combine(here, "run"));
            var (model, solved) = Open(Directory.GetFiles(root, "*.sdb").Single(), Path.Combine(here, "results"));
            use(Path.Combine(root, "numbers"), model, solved);
        }
        finally { try { Directory.Delete(here, true); } catch (IOException) { } }
    }

    static (OfflineEtabs, SolvedResults) Open(string file, string results)
    {
        var model = new OfflineEtabs(SdbModel.Read(ProgramFile.Read(File.ReadAllBytes(file))));
        model.ShowIn(new() { Force = "kN", Length = "m" });
        var solved = SolvedResults.Early(file, Directory.CreateDirectory(results).FullName, SolvedResults.CasesOf(model.Model), model.Model.LoadCases.DistinctBy(c => c.Name).ToDictionary(c => c.Name, EarlyResults.LoadsOf), "kN", "m", out var why) ?? throw new Exception(why);
        solved.Give(model.Model);
        return (model, solved);
    }

    /// <summary>The section cuts made from a run's files against the program's own table of it, a case of many steps by its largest and smallest.</summary>
    internal static (List<string> Cuts, int Same, List<string> Odd) CutsAgainst(string tables, OfflineEtabs model, CsiProgram program, SolvedResults solved)
    {
        var mine = EarlyCuts.Make(solved, model, program, SolvedResults.CasesOf(model.Model), new HashSet<string>()) ?? throw new Exception("no cut was made");
        var (f, rows) = Table(tables, EarlyCuts.Name);
        int type = Array.IndexOf(f, "StepType"), first = Array.IndexOf(f, "F1"), to = first + 9;
        rows = [.. rows.Select(r => r.Length < to ? [.. r, .. Enumerable.Repeat("", to - r.Length)] : r)];
        var theirs = new Dictionary<string, double[]>();
        foreach (var g in rows.GroupBy(r => $"{r[0]}|{r[1]}|{(r[type] is "Step" or "Time" or "Step By Step" ? "steps" : r[type] == "Mode" ? "Mode" + Num(r[type + 1]) : r[type])}"))
        {
            var v = g.Select(r => r[first..to].Select(Num).ToArray()).ToList();
            if (!g.Key.EndsWith("steps", StringComparison.Ordinal)) { theirs[g.Key] = v[0]; continue; }
            var key = g.Key[..^5];
            theirs[key + "Max"] = [.. Enumerable.Range(0, 9).Select(k => v.Max(x => x[k]))]; theirs[key + "Min"] = [.. Enumerable.Range(0, 9).Select(k => v.Min(x => x[k]))];
        }
        var odd = new List<string>(); var same = 0;
        foreach (var r in mine.Rows)
        {
            var key = $"{r[0]}|{r[1]}|{(r[3] == "Mode" ? "Mode" + Num(r[4]) : r[3])}";
            if (!theirs.TryGetValue(key, out var v)) { if (r[3] != "Mode" && rows.Exists(x => x[1] == r[1])) odd.Add("only ours: " + key); continue; }
            var most = v[..6].Max(Math.Abs);
            for (var k = 0; k < 9; k++) if (Math.Abs(Num(r[5 + k]) - v[k]) <= 1.01e-4 + 2e-6 * most) same++; else odd.Add($"{key} {"F1 F2 F3 M1 M2 M3 X Y Z".Split(' ')[k]}: {r[5 + k]}, the program gave {v[k]:G8}");
        }
        return ([.. mine.Rows.Select(r => r[0]).Distinct()], same, odd);
    }

    static void Each(Action<string, string, OfflineEtabs, SolvedResults> use, Func<string, bool>? when = null)
    {
        var here = Path.Combine(Path.GetTempPath(), "cpm-sap-runs-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            Directory.CreateDirectory(here);
            var root = Environment.GetEnvironmentVariable("CPM_SAP_RUNS");
            if (root is not { Length: > 0 }) System.IO.Compression.ZipFile.ExtractToDirectory(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples/solved-sap-rest.zip"), Path.Combine(root = Path.Combine(here, "runs"), "RS8"));
            foreach (var folder in Directory.GetDirectories(root).Order(StringComparer.Ordinal).Where(f => when?.Invoke(f) != false))
            {
                var file = Directory.GetFiles(folder, "*.sdb").Single();
                var model = new OfflineEtabs(SdbModel.Read(ProgramFile.Read(File.ReadAllBytes(file))));
                model.ShowIn(new() { Force = "kN", Length = "m" });
                var name = Path.GetFileName(folder);
                var solved = SolvedResults.Early(file, Directory.CreateDirectory(Path.Combine(here, "results-" + name)).FullName, SolvedResults.CasesOf(model.Model), model.Model.LoadCases.DistinctBy(c => c.Name).ToDictionary(c => c.Name, EarlyResults.LoadsOf), "kN", "m", out var why) ?? throw new Exception(why);
                solved.Give(model.Model);
                use(name, Path.Combine(folder, "numbers"), model, solved);
            }
        }
        finally { try { Directory.Delete(here, true); } catch (IOException) { } }
    }
}
