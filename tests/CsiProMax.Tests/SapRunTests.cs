using System.Globalization;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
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
                            // where a shell's largest and smallest are the same it has no direction, and 90 degrees one way is 90 the other
                            if (name is "FAngle" or "MAngle" && (Math.Abs(Num(r[At(name[0] + "Max")]) - Num(r[At(name[0] + "Min")])) <= 1e-9 * (1 + big) || Math.Abs(Math.Abs(values[i] - theirs) - 180) <= 1e-6)) continue;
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
        foreach (var t in More().Concat(Cuts()).Concat(Etabs()).Concat(Solids()).Concat(Nonlinear()).Concat(Stepped()).Concat(Links())) yield return t;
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
                // Draw > Draw Section Cut in a response spectrum (refused until 0.5.2): the same lines drawn on a view give ETABS's own forces of these cuts, either side. ETABS lists the place to four decimals, so moments about it may be that far out.
                var (f, rows) = Table(Path.Combine(root, "tables"), EarlyCuts.Name);
                int at = Array.IndexOf(f, "F1"), drawn = 0;
                foreach (var d in EarlyCuts.Defs(model.Model).Cuts.Where(d => d is { Quads: [var q], Group: "All" or "ALL", Turn: [_, 0, 0] } && Math.Abs(q[0][0] + q[2][0] - q[1][0] - q[3][0]) < 1e-6))
                {
                    var q = d.Quads![0]; double[] Mid(int i, int j, double s) => [.. Enumerable.Range(0, 3).Select(k => (q[i][k] + s * q[j][k]) / 2)];
                    foreach (var r in rows.Where(r => r[0] == d.Name && solved.IsSpectrum(r[1])))
                    {
                        var said = EarlyCuts.Spectrum(solved, model, CsiProgram.Etabs, r[1], Mid(1, 2, 1), Mid(0, 3, 1), Mid(3, 0, -1), [Num(r[at + 6]), Num(r[at + 7]), Num(r[at + 8])], d.Turn[0], null);
                        var ours = said[d.Negative ? "Right" : "Left"]!.AsArray().Select(v => v!.GetValue<double>()).ToArray(); var most = ours.Max();
                        Check(Enumerable.Range(0, 6).All(k => Math.Abs(ours[k] - Num(r[at + k])) <= 1.01e-4 + 2e-6 * most + (k > 2 ? 1e-4 * ours[..3].Max() : 0)), $"{d.Name} drawn, {r[1]}: {string.Join(" ", ours)}; ETABS {string.Join(" ", r[at..(at + 6)])}");
                        drawn++;
                    }
                }
                Console.WriteLine($"      drawn on a view, in a spectrum: {drawn} sides");
                Check(drawn > 0, "no cut of a spectrum was drawn");
                Check(EarlyCuts.Spectrum(solved, model, CsiProgram.Etabs, model.Model.LoadCases.First(c => !solved.IsSpectrum(c.Name)).Name, [0, 0, 0], [1, 0, 0], [0, 0, 1], [0, 0, 0], 0, null)["other"] is not null, "another kind of case is told apart");
            }
            finally { try { Directory.Delete(here, true); } catch (IOException) { } }
        });

        yield return ("etabs's own run: a section cut by a group through a wall cut by the mesh along the cut counts the mesh's joints between the group's (CUA and CUB of W78t, ETABS 23.2, 2027-01-02)", () =>
        {
            var here = Path.Combine(Path.GetTempPath(), "cpm-etabs-cut-wall-" + Guid.NewGuid().ToString("N")[..8]);
            try
            {
                System.IO.Compression.ZipFile.ExtractToDirectory(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples/solved-cut-wall.zip"), here);
                var model = new OfflineEtabs(OfflineEtabs.Load(Path.Combine(here, "W78.e2k")));
                model.ShowIn(new() { Force = "N", Length = "mm" });
                var solved = SolvedResults.Early(Path.Combine(here, "W78.EDB"), Directory.CreateDirectory(Path.Combine(here, "results")).FullName, SolvedResults.CasesOf(model.Model), model.Model.LoadCases.DistinctBy(c => c.Name).ToDictionary(c => c.Name, EarlyResults.LoadsOf), "N", "mm", out var why) ?? throw new Exception(why);
                solved.Give(model.Model);
                var theirs = File.ReadAllLines(Path.Combine(here, "cuts.txt")).Select(l => l.Split((char)9)).ToList();
                var made = EarlyCuts.Make(solved, model, CsiProgram.Etabs, theirs.Select(r => r[1]).Distinct().ToList(), new HashSet<string>())!.Rows.ToDictionary(r => $"{r[0]}|{r[1]}|{r[4]}");
                foreach (var r in theirs)
                {
                    var ours = made[$"{r[0]}|{r[1]}|{r[4]}"];
                    for (var i = 5; i < 14; i++)
                        Check(Math.Abs(Num(r[i]) - Num(ours[i])) <= (i is > 7 and < 11 ? 0.51 : 0.011) + 1e-8 * Math.Abs(Num(r[i])), $"{r[0]} {r[1]} {r[4]}, value {i - 4}: ETABS {r[i]}, made {ours[i]}");
                }
                Check(theirs.Count == 32, "32 rows compared, not " + theirs.Count);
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
                var asked = many ? order.Select(x => (Name: $"{g.Key} \u00B7 {g.First(r => r[st + 1] == x && r[st] is ("Step" or "Time"))[st]} {x}", Rows: g.Where(r => r[st + 1] == x).ToList())).ToList() : [(g.Key, g.ToList())];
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

    /// <summary>
    /// Combinations that add nonlinear cases and time histories, made step by step from the run's files, on a model whose members have offsets, turned axes,
    /// edge springs and a stiffness of none: RS17 (our own, SAP2000 26.3, 2027-01-01).
    /// </summary>
    static IEnumerable<(string, Action)> Stepped()
    {
        yield return ("sap2000's own run: combinations of nonlinear cases and histories are added step by step, offset members are SAP2000's own too (RS17, 26.3, 2027-01-01)", () => Each10((folder, model, solved) =>
        {
            var defs = Combos.Mark(Combos.Of(model.Model.Combos), model.Model); var odd = new List<string>(); int same = 0; var left = new HashSet<string>();
            // an angle and a frame that changes along its length, and a layered wall: SAP2000's own rows are taken of those
            var seen = new SortedSet<string>(StringComparer.Ordinal);
            Check(Combos.Whole(defs).Contains("SHH") && Combos.Whole(defs).Contains("SAB"), "two histories or two nonlinear cases are taken for plain ones");
            solved.GiveNonlinearRows(1, 1);
            foreach (var call in new[] { "JointDispl", "JointReact", "FrameForce", "FrameJointForce", "AreaForceShell", "AreaJointForceShell" })
            {
                if (solved.Take(call) is { } not) { odd.Add($"{call}: {not}"); continue; }
                var (f, rows) = Table(folder, call);
                NumericResults.Read Load(string c) => defs.ContainsKey(c) ? throw new KeyNotFoundException("not read") : solved.Rows(call, c);
                Combos.Steps? Steps(string c) => solved.StepsShown(call, c) is > 1 and var n ? new(n, s => solved.Step(call, c, s + 1)) : null;
                var names = new[] { "Elm", "PointElm", "StepType" }.Where(f.Contains).ToList();
                foreach (var g in rows.GroupBy(r => r[Array.IndexOf(f, "LoadCase")]))
                {
                    if (!defs.ContainsKey(g.Key) && solved.KindOf(call, g.Key) is null) { odd.Add($"{call} {g.Key} is not ours"); continue; }
                    NumericResults.Read read;
                    try { read = defs.ContainsKey(g.Key) ? Combos.Build(call, g.Key, defs, Load, Steps) : solved.Rows(call, g.Key); }
                    catch (Exception ex) when (ex is Combos.NotBuilt or IOException) { odd.Add($"{call} {g.Key}: {ex.Message}"); continue; }
                    seen.Add(g.Key);
                    string Plain(string s) => s.Trim() is var t && t == "Single Value" ? "" : t;
                    // a frame's by where they are too: before SAP2000 has answered, the places under a point load are not among ours
                    var place = Array.IndexOf(f, "ElmSta"); static string At(double x) => Math.Round(x, 6).ToString(System.Globalization.CultureInfo.InvariantCulture);
                    string Key(Func<string, string> of, double? at) => string.Join("|", names.Select(n => Plain(of(n)))) + (at is { } x ? "|" + At(x) : "");
                    var places = read.Numbers.FirstOrDefault(n => n.Name == "ElmSta").Values;
                    var by = Enumerable.Range(0, read.Rows).GroupBy(i => Key(n => read.Texts.First(t => t.Name == n).Values[i], places?[i])).ToDictionary(x => x.Key, x => x.ToList());
                    foreach (var (name, v) in read.Numbers.Where(n => f.Contains(n.Name) && n.Name != "StepNum"))
                    {
                        var c = Array.IndexOf(f, name); var most = g.Max(r => Math.Abs(Num(r[c])));
                        foreach (var who in g.GroupBy(r => Key(n => r[Array.IndexOf(f, n)], place < 0 ? null : Num(r[place]))))
                        {
                            if (!by.TryGetValue(who.Key, out var mine) || mine.Count != who.Count()) { if (place >= 0 && by.Keys.Any(k => k.StartsWith(who.Key[..who.Key.IndexOf('|')] + "|", StringComparison.Ordinal))) left.Add(who.Key); else odd.Add($"{call} {g.Key} {who.Key}: no row"); continue; }
                            foreach (var (r, i) in who.Zip(mine)) if (Math.Abs(Num(r[c]) - v[i]) <= 1e-9 + 2e-6 * most) same++; else odd.Add($"{call} {g.Key} {who.Key} {name}: {v[i]:R}, SAP2000 gave {r[c]}");
                        }
                    }
                }
            }
            // joint forces of solids and planes in a linear case and modes that start from a P-delta case: what that case's stresses pull is in them (Ahmed 2027-01-01)
            var leant = 0;
            void Forces(string what, List<string[]> own, Func<string, string, List<(string Elm, string Point, double[] F)>> ours)
            {
                foreach (var g in own.GroupBy(r => (Case: r[3], Step: r[5])))
                {
                    // by element and joint: a wedge's corners at one joint stand in the same order
                    var mine = ours(g.Key.Case, g.Key.Step).OrderBy(r => r.Elm + "|" + r.Point, StringComparer.Ordinal).ToList(); var all = g.OrderBy(r => r[1] + "|" + r[2], StringComparer.Ordinal).ToList(); var most = all.Max(r => r.Skip(6).Take(3).Max(x => Math.Abs(Num(x))));
                    if (!mine.Select(r => (r.Elm, r.Point)).SequenceEqual(all.Select(r => (r[1], r[2])))) { odd.Add($"{what} {g.Key}: {mine.Count} rows of {all.Count}"); continue; }
                    for (var i = 0; i < mine.Count; i++)
                        for (var k = 0; k < 3; k++)
                            if (Math.Abs(mine[i].F[k] - Num(all[i][6 + k])) <= 1e-9 + 2e-6 * most) leant++; else odd.Add($"{what} {g.Key} {all[i][1]} {all[i][2]} F{k + 1}: {mine[i].F[k]:R}, SAP2000 gave {all[i][6 + k]}");
                }
            }
            var solids = EarlySolids.Make(solved, ["LP", "MP"], new Dictionary<string, Combos.Def>()).FirstOrDefault(t => t.Name == "Element Joint Forces - Solids").Data?.Rows ?? [];
            Forces("solids", Table(folder, "SolidJointForce").Rows, (c, step) => [.. solids.Where(r => r[3] == c && (r[6].Length == 0 ? "0" : r[6]) == step).Select(r => (r[1], r[2], new[] { Num(r[7]), Num(r[8]), Num(r[9]) }))]);
            Forces("planes", Table(folder, "AreaJointForcePlane").Rows, (c, step) =>
            {
                if (solved.PlaneForces(c) is not { } read) return [];
                string[] elm = read.Texts.First(x => x.Name == "Elm").Values, point = read.Texts.First(x => x.Name == "PointElm").Values;
                double[] Of(string n) => read.Numbers.First(x => x.Name == n).Values; double[] at = Of("StepNum"), a = Of("F1"), b = Of("F2"), d = Of("F3");
                return [.. Enumerable.Range(0, read.Rows).Where(i => at[i] == Num(step)).Select(i => (elm[i], point[i], new[] { a[i], b[i], d[i] }))];
            });
            Console.WriteLine($"      RS17 solids and planes from a P-delta case: {leant:N0} values equal");
            Check(leant == 3 * 560 || odd.Count > 0, $"only {leant} of the solids' and planes' forces were compared");

            // in a run: the first of the combinations that add two nonlinear cases is read from SAP2000, the others are made here once that one is the same (NumericResults.Sums)
            foreach (var call in new[] { "JointDispl", "FrameJointForce", "AreaForceShell", "AreaJointForceShell" }) // the stations along a frame are not all known before SAP2000 has answered
            {
                var (f, rows) = Table(folder, call); string[] sums = ["SAB", "SBA", "SABC"]; var kept = new Dictionary<int, NumericResults.Read>(); var asked = new List<int>(); var off = 1.0;
                NumericResults.Read? Own(int i)
                {
                    asked.Add(i); var of = rows.Where(r => r[Array.IndexOf(f, "LoadCase")] == sums[i]).ToList(); var read = new NumericResults.Read { Rows = of.Count };
                    for (var c = 0; c < f.Length; c++)
                        if (f[c] is "Obj" or "Elm" or "PointElm" or "LoadCase" or "StepType") read.Texts.Add((f[c], [.. of.Select(r => r[c])]));
                        else read.Numbers.Add((f[c], [.. of.Select(r => Num(r[c]) * (f[c] is "ObjSta" or "ElmSta" or "StepNum" ? 1 : off))]));
                    return read;
                }
                var (made, said) = NumericResults.Sums(call, [0, 1, 2], i => sums[i], defs, solved, "SAP2000", _ => true, Own, (i, r) => kept[i] = r);
                Console.WriteLine($"      {call}: {made} made, {said}");
                Check(asked.SequenceEqual([0]) && kept.Count == 2 && made == 2, $"{call}: asked {asked.Count}, {made} made");
                off = 1.01; kept.Clear();
                (made, said) = NumericResults.Sums(call, [0, 1, 2], i => sums[i], defs, solved, "SAP2000", _ => true, Own, (i, r) => kept[i] = r);
                Check(made == 0 && kept.Count == 0, $"{call}: made although SAP2000's own is another");
            }
            Console.WriteLine($"      RS17: {string.Join(" ", seen)}, {same:N0} values, {odd.Count} differ, {left.Count} places along frames that are known once SAP2000 has answered");
            if (Environment.GetEnvironmentVariable("CPM_ODD") is { Length: > 0 } file) File.WriteAllLines(file, odd);
            Check(odd.Count == 0 && seen.Count >= 15, $"{odd.Count} differ{Few(odd)}");
        }, "solved-sap-sums"));

        // the rarer ones (our own model RS18, SAP2000 26.3): a frame that changes along its length with modifiers or an insertion point, angles with modifiers, releases and offsets,
        // layered walls with modifiers, off their joints, turned, with bars, and with layers that only stretch or only bend (Ahmed 2027-01-01: no results left to SAP2000)
        yield return ("sap2000's own run: the rarer frames and layered walls are SAP2000's own, and what is not worked out is named (RS18, 26.3, 2027-01-01)", () => Each10((folder, model, solved) => Rarer("RS18", folder, solved,
            ["FNMOD-1", "FNINS-1", "FNOFF-1", "FNOFF-3", "FNOF3-1", "FNOF3-5", "FASEC-1", "FAMOD-1", "FARE2-1", "WLMOD", "WLOFF", "WLTRN", "WREB", "WRTRN", "WMEM", "WPLA", "WONE", "WTWO", "WLTRI", "WLWRP-1", "WLWRP-2", "WLWRP-3", "WLWRP-4"], []), "solved-sap-special"));

        yield return ("sap2000's own run: a linear case and modes that start from a nonlinear case without P-delta are not pulled sideways by it (RS19, 26.3, 2027-01-01)", () => Each10((folder, model, solved) =>
        {
            var odd = new List<string>(); var all = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var call in new[] { "JointDispl", "FrameForce", "FrameJointForce", "AreaForceShell", "AreaJointForceShell" })
            {
                solved.Take(call); // it names the members of RS18's kinds that are not worked out
                var left = solved.Odd(call).Select(n => n.Trim()).ToHashSet();
                odd.AddRange(Compare(folder, call, solved, e => !left.Contains(e.Trim()), c => c is "LU" or "MU", out var compared).Where(o => !o.Contains(": only SAP2000's", StringComparison.Ordinal)));
                Check(compared.GetValueOrDefault("LU") > 50 && compared.GetValueOrDefault("MU") > 300, $"{call}: only {compared.GetValueOrDefault("LU")} and {compared.GetValueOrDefault("MU")} values were compared");
            }
            var solids = EarlySolids.Make(solved, ["LU", "MU"], new Dictionary<string, Combos.Def>()).First(t => t.Name == "Element Joint Forces - Solids").Data.Rows; var same = 0;
            foreach (var g in Table(folder, "SolidJointForce").Rows.GroupBy(r => (Case: r[3], Step: r[5])))
            {
                static string By(string[] r) => r[1] + "|" + r[2];
                var mine = solids.Where(r => r[3] == g.Key.Case && (r[6].Length == 0 ? "0" : r[6]) == g.Key.Step).OrderBy(By, StringComparer.Ordinal).ToList(); var own = g.OrderBy(By, StringComparer.Ordinal).ToList(); var most = own.Max(r => r.Skip(6).Take(3).Max(x => Math.Abs(Num(x))));
                if (!mine.Select(By).SequenceEqual(own.Select(By))) { odd.Add($"solids {g.Key}: {mine.Count} rows of {own.Count}"); continue; }
                for (var i = 0; i < own.Count; i++) for (var k = 0; k < 3; k++) if (Math.Abs(Num(mine[i][7 + k]) - Num(own[i][6 + k])) <= 1e-9 + 2e-6 * most) same++; else odd.Add($"solids {g.Key} {By(own[i])} F{k + 1}: {mine[i][7 + k]}, SAP2000 gave {own[i][6 + k]}");
            }
            Check(odd.Count == 0 && same == 1008, $"{same} of the solids' 1,008 values equal, {odd.Count} differ{Few(odd)}");
        }, "solved-sap-upright"));

        // bars at every angle, layers along a curve or idle, modifiers of a layered section and of plain shells themselves, layered triangles, frames of two materials (Ahmed 2027-01-01)
        yield return ("sap2000's own run: bars at any angle, curved and idle layers, shells' own modifiers and frames of two materials are SAP2000's own (RS19, 26.3, 2027-01-01)", () => Each10((folder, model, solved) => Rarer("RS19", folder, solved,
            ["WLB10", "WLB44", "WLB45", "WLB46", "WLB60", "WLB120", "WLBM30", "WLB180", "WLNON", "WLN11", "WLI22", "WLI12", "WLI11", "WLSM", "WLP", "WAM", "WTM", "F2A-1", "F2B-1", "F2D-1", "FL5-1", "FL5-3", "FR5-1", "FS5-3", "FL9-1", "FLJ-2", "F2O-1", "F2O-2", "F2O-3"], null), "solved-sap-angles"));
        // materials that are not the same all ways, orthotropic and anisotropic: thin, thick, membrane and layered walls, turned 0, 20 and 30 degrees, and frames; frames of two materials
        // whose ends are rigid over a short and a long way, turned round, at factors 0, 0.5 and 1, warmed; frames that change along their length, rigid at both ends (Ahmed 2027-01-01)
        yield return ("sap2000's own run: orthotropic and anisotropic materials and frames of two materials with rigid ends are SAP2000's own (RS23, 26.3, 2027-01-01)", () => Each10((folder, model, solved) => Rarer("RS23", folder, solved,
            ["WA1", "WA13", "WA2", "WA23", "WA5", "WLA", "WO2", "FA-1", "FO-1", "FNO-1", "F2O-1", "F2O-2", "F2O-3", "F2R-3", "F2S-1", "F2T-2", "F25-3", "F20-2", "FW0-3", "FW1-1", "FW3-3", "FW4-1", "FW5-3"], null, 2), "solved-sap-ways"));
        // a licence above Plus can bend those layers in a nonlinear case, which was not seen: they are left to it there
        yield return ("sap2000's own run: curved and idle layers are left to SAP2000 in the nonlinear cases of a licence above Plus (RS19's files, 2027-01-01)", () => Each10((_, _, solved) =>
            Check(solved.Odd("AreaForceShell").Select(n => n.Trim()).Order(StringComparer.Ordinal).SequenceEqual(["WLI11", "WLI12", "WLI22", "WLN11", "WLNON"]), string.Join(" ", solved.Odd("AreaForceShell"))), "solved-sap-angles",
            root => { var log = Directory.GetFiles(root, "*.LOG").Single(); File.WriteAllText(log, File.ReadAllText(log).Replace(" Plus 64-bit", " Ultimate 64-bit")); }));
    }

    /// <summary>Half of the last digit a number is written with, a little more for one that stood just between two.</summary>
    static double Half(string number)
    {
        var at = number.IndexOfAny(['e', 'E']); var digits = at < 0 ? number : number[..at]; var point = digits.IndexOf('.');
        return 0.502 * Math.Pow(10, (at < 0 ? 0 : int.Parse(number[(at + 1)..], System.Globalization.CultureInfo.InvariantCulture)) - (point < 0 ? 0 : digits.Length - point - 1));
    }

    /// <summary>A run's frames and shells against the program's own rows of every case: all equal but those left to it, which are named.</summary>
    /// <param name="rows">Which rows its nonlinear cases have: 1 the largest and smallest, 2 every step.</param>
    static void Rarer(string run, string folder, SolvedResults solved, string[] wanted, string[]? left, int rows = 1, bool rounded = false)
    {
        var odd = new List<string>(); int same = 0; var met = new HashSet<string>(); solved.GiveNonlinearRows(rows, rows);
        foreach (var call in new[] { "JointDispl", "FrameForce", "FrameJointForce", "AreaForceShell", "AreaJointForceShell", "AreaStressShell", "AreaStrainShell", "JointReact" })
        {
            if (call == "JointReact" && left is null) continue; // a history's need every frame at a support
            if (!File.Exists(Path.Combine(folder, call + ".txt"))) continue; // a model without frames
            if (solved.Take(call) is { } not) { odd.Add($"{call}: {not}"); continue; }
            var (f, given) = Table(folder, call); var away = solved.Odd(call).Select(n => n.Trim()).ToHashSet(); int elm = Array.IndexOf(f, "Elm"), place = Array.IndexOf(f, "ElmSta");
            var names = new[] { "Elm", "PointElm", "StepType" }.Where(f.Contains).ToList();
            static string Plain(string s) => s.Trim() is var t && t == "Single Value" ? "" : t;
            static string At(double? x) => x is { } v ? "|" + Math.Round(v, 6).ToString(System.Globalization.CultureInfo.InvariantCulture) : "";
            foreach (var g in given.Where(r => !away.Contains(r[elm].Trim())).GroupBy(r => r[Array.IndexOf(f, "LoadCase")]))
            {
                if (g.Key[0] == 'S' && g.Key != "SDL" && solved.KindOf(call, g.Key) is null) continue; // the models' combinations, which are added up from these elsewhere
                if (g.Key == "NZ" && (call == "JointReact" || solved.KindOf(call, g.Key) is null)) continue; // the last case's last bytes are not in the samples
                // SAP2000's own stresses there are not those of the forces, where a layered wall is warmed
                if (call is "AreaStressShell" or "AreaStrainShell" && g.Key[0] is 'H' or 'N' && solved.KindOf(call, g.Key) is null) continue;
                if (solved.KindOf(call, g.Key) is null) { odd.Add($"{call} {g.Key} is not ours"); continue; }
                var read = solved.Rows(call, g.Key); var places = read.Numbers.FirstOrDefault(n => n.Name == "ElmSta").Values;
                var by = Enumerable.Range(0, read.Rows).GroupBy(i => string.Join("|", names.Select(n => Plain(read.Texts.First(t => t.Name == n).Values[i]))) + At(places?[i])).ToDictionary(x => x.Key, x => x.ToList());
                // what comes out as nothing beside the case's other forces is rounding: a hundred millionth of the largest
                var none = call == "FrameJointForce" ? 1e-8 * g.Max(r => Enumerable.Range(0, 3).Max(k => Math.Abs(Num(r[Array.IndexOf(f, "F1") + k])))) : 0;
                foreach (var (name, v) in read.Numbers.Where(n => f.Contains(n.Name) && n.Name is not ("StepNum" or "SAngleTop" or "SAngleBot" or "SAngleAvg" or "FAngle" or "MAngle" or "VAngle" or "EAngleTop" or "EAngleBot" or "GAngleAvg")))
                {
                    var c = Array.IndexOf(f, name); var most = g.Max(r => Math.Abs(Num(r[c])));
                    foreach (var who in g.GroupBy(r => string.Join("|", names.Select(n => Plain(r[Array.IndexOf(f, n)]))) + At(place < 0 ? null : Num(r[place]))))
                    {
                        // the places under a point load are known once SAP2000 has answered
                        if (!by.TryGetValue(who.Key, out var mine) || mine.Count != who.Count()) { if (place < 0) odd.Add($"{call} {g.Key} {who.Key}: no row"); continue; }
                        foreach (var (r, i) in who.Zip(mine)) if (Math.Abs(Num(r[c]) - v[i]) <= 1e-9 + none + 2e-6 * most + (rounded ? Half(r[c]) : 0)) { same++; met.Add(r[elm].Trim()); } else odd.Add($"{call} {g.Key} {who.Key} {name}: {v[i]:R}, SAP2000 gave {r[c]}");
                    }
                }
            }
            Console.WriteLine($"      {run} {call}: left {string.Join(" ", away.Order(StringComparer.Ordinal))}");
        }
        Console.WriteLine($"      {run}: {same:N0} values, {odd.Count} differ");
        if (Environment.GetEnvironmentVariable("CPM_ODD") is { Length: > 0 } file) File.WriteAllLines(file, odd);
        Check(odd.Count == 0, $"{odd.Count} differ{Few(odd)}");
        var missing = wanted.Where(w => !met.Contains(w)).ToList();
        Check(missing.Count == 0, $"not compared: {string.Join(" ", missing)}");
        if (left is null) return;
        Check(solved.Odd("FrameJointForce").Select(n => n.Trim()).Order(StringComparer.Ordinal).SequenceEqual(left) && solved.Odd("AreaForceShell").Count == 0, $"left: {string.Join(" ", solved.Odd("FrameJointForce").Concat(solved.Odd("AreaForceShell")))}");
    }

    /// <summary>Nonlinear static cases, with and without P-delta, of a model with frames, shells, solids and planes: RS14.</summary>
    static IEnumerable<(string, Action)> Nonlinear()
    {
        yield return ("sap2000's own run: nonlinear cases' largest and smallest, or last step: joints, reactions, frames, shells, solids and planes are SAP2000's own, and two of them are not added up from those (RS14, 26.3, 2027-01-01)", () => Each10((folder, model, solved) =>
        {
            var cases = SolvedResults.CasesOf(model.Model); var defs = Combos.Of(model.Model.Combos);
            Check(solved.KindOf("JointDispl", "NS1") is null && solved.NonlinearStates("NS1") is null, "rows of a nonlinear case although it is not known which ones the program has");
            foreach (var (option, word) in new[] { (1, "Max"), (3, "Last Step") })
            {
                solved.GiveNonlinearRows(option, option);
                var dir = Path.Combine(folder, $"../rows {option}"); var odd = new List<string>(); int same = 0;
                foreach (var call in new[] { "JointDispl", "JointReact", "FrameForce", "FrameJointForce", "AreaForceShell", "AreaJointForceShell" })
                {
                    if (solved.Take(call) is { } not) throw new Exception($"{call}: {not}");
                    var (f, rows) = Table(dir, call);
                    var names = new[] { "Elm", "PointElm", "StepType" }.Where(f.Contains).ToList();
                    foreach (var g in rows.GroupBy(r => r[Array.IndexOf(f, "LoadCase")]))
                    {
                        // the run's files were copied before SAP2000 let go of them: the last case's reactions are not whole
                        if (defs.ContainsKey(g.Key) || call == "JointReact" && g.Key == "NQ") continue;
                        Check(solved.KindOf(call, g.Key) is not null, $"{call} {g.Key} is not ours");
                        Against($"{call} {g.Key}", f, g.ToList(), names, solved.Rows(call, g.Key));
                    }
                    if (option != 1) continue;
                    // an envelope is of each one's largest and smallest; two that are added are added step by step, which those do not give
                    NumericResults.Read Load(string c) => solved.Rows(call, c);
                    if (call != "JointReact") Against($"{call} ENV", f, rows.Where(r => r[Array.IndexOf(f, "LoadCase")] == "ENV").ToList(), names, Combos.Build(call, "ENV", defs, Load));
                    try { Combos.Build(call, "ADDC", defs, Load); odd.Add($"{call}: two nonlinear cases added"); } catch (Combos.NotBuilt) { }
                }
                void Against(string what, string[] f, List<string[]> rows, List<string> names, NumericResults.Read read)
                {
                    string Key(Func<string, string> of) => string.Join("|", names.Select(n => of(n).Trim()));
                    var by = Enumerable.Range(0, read.Rows).GroupBy(i => Key(n => read.Texts.First(t => t.Name == n).Values[i])).ToDictionary(x => x.Key, x => x.ToList());
                    if (read.Rows != rows.Count) odd.Add($"{what}: {read.Rows} rows, SAP2000 gave {rows.Count}");
                    foreach (var (name, v) in read.Numbers.Where(n => f.Contains(n.Name) && n.Name != "StepNum"))
                    {
                        var c = Array.IndexOf(f, name); var most = rows.Max(r => Math.Abs(Num(r[c])));
                        foreach (var who in rows.GroupBy(r => Key(n => r[Array.IndexOf(f, n)])))
                        {
                            if (!by.TryGetValue(who.Key, out var mine) || mine.Count != who.Count()) { odd.Add($"{what} {who.Key}: no row"); continue; }
                            foreach (var (r, i) in who.Zip(mine)) if (Math.Abs(Num(r[c]) - v[i]) <= 1e-9 + 2e-6 * most) same++; else odd.Add($"{what} {who.Key} {name}: {v[i]:R}, SAP2000 gave {r[c]}");
                        }
                    }
                }
                var tables = EarlySolids.Make(solved, cases, defs);
                tables.Add((EarlyPlanes.Stresses, EarlyPlanes.Make(solved, cases, defs)!)); tables.Add((EarlyPlanes.Forces, EarlyPlanes.JointForces(solved, cases, defs, alone: true)!));
                foreach (var (name, made) in tables)
                {
                    var (f, rows) = Table(dir, "table " + name); var mine = made.Fields.ToList();
                    var first = Array.FindIndex(f, x => x is "S11" or "E11" or "F1");
                    string Key(string[] r, IReadOnlyList<string> of) => string.Join("|", new[] { 1, 2, 3, 4, 5 }.Select(k => r[of.ToList().IndexOf(f[k])]));
                    var by = made.Rows.ToDictionary(r => Key(r, mine)  + "|" + r[mine.IndexOf("StepNum")]);
                    // a sum of nonlinear cases is made step by step: it is left to the program
                    var left = rows.Where(r => r[1] != "WALL" && (r[3] == "ADDC" || option == 3 && r[3] == "ENV")).ToHashSet();
                    foreach (var r in rows.Where(r => r[1] != "WALL" && !left.Contains(r)))
                    {
                        if (!by.TryGetValue(Key(r, f) + "|", out var o)) { odd.Add($"{name} {Key(r, f)}: no row"); continue; }
                        for (var k = first; k < f.Length; k++)
                        {
                            var e = r[k].IndexOfAny(['E', 'e']); var point = e >= 0 ? r[k][..e] : r[k]; var power = e >= 0 ? int.Parse(r[k][(e + 1)..], CultureInfo.InvariantCulture) : 0;
                            double theirs = Num(r[k]), own = Num(o[mine.IndexOf(f[k])]), digit = Math.Pow(10, power - (point.Contains('.') ? point.Length - point.IndexOf('.') - 1 : 0));
                            // a direction may point either way
                            if (f[k].StartsWith("DirCos", StringComparison.Ordinal) ? Math.Abs(Math.Abs(theirs) - Math.Abs(own)) <= 2e-3 : Math.Abs(theirs - own) <= 1e-12 + (f[first] == "F1" ? 1e-9 : 0) + 0.51 * digit + 3e-6 * Math.Abs(theirs)) same++;
                            else odd.Add($"{name} {Key(r, f)} {f[k]}: {o[mine.IndexOf(f[k])]}, SAP2000 gave {r[k]}");
                        }
                    }
                    odd.AddRange(left.Where(r => by.ContainsKey(Key(r, f) + "|")).Select(r => $"{name} {Key(r, f)}: shown, and not proven"));
                }
                Console.WriteLine($"      RS14, {word}: {same:N0} values, {odd.Count} differ");
                Check(odd.Count == 0 && same > 15_000, $"{odd.Count} differ{Few(odd)}");
            }
        }, "solved-sap-nonlinear"));

        // RMEC on the PC closed CSI ProMax (stack overflow): the rows' layout asked each case its kind, and a nonlinear case's kind asked for the layout.
        yield return ("sap2000's own run: a nonlinear case that comes before every plain one has its frame forces, with the layout taken from the program's own rows (RS17, 2027-01-01)", () => Each10((folder, model, early) =>
        {
            var file = Directory.GetFiles(Path.Combine(folder, ".."), "*.sdb").Single(); var results = Path.Combine(folder, "..", "..", "results in another order");
            var loads = model.Model.LoadCases.DistinctBy(c => c.Name).ToDictionary(c => c.Name, EarlyResults.LoadsOf);
            var all = SolvedResults.CasesOf(model.Model); early.GiveNonlinearRows(1, 1); var nonlinear = all.Where(c => early.RowsOfNonlinear(c) > 0).ToList(); var cases = nonlinear.Concat(all.Except(nonlinear)).ToList();
            if (early.Take("FrameForce") is { } no) throw new Exception(no);
            var plain = cases.FindIndex(early.OneStep); Check(plain >= nonlinear.Count && nonlinear.Count > 1, "the sample's cases");
            NumericResults.Keep(Directory.CreateDirectory(results).FullName, "FrameForce", plain, early.Rows("FrameForce", cases[plain]));
            var solved = SolvedResults.Open(file, results, cases, loads, "kN", "m", out var why) ?? throw new Exception(why);
            solved.Give(model.Model); solved.GiveNonlinearRows(1, 1);
            foreach (var c in nonlinear) Check(solved.KindOf("FrameForce", c) == early.KindOf("FrameForce", c), c);
        }, "solved-sap-sums"));

        yield return ("sap2000's own run: a combination that adds two nonlinear cases is never built from their largest and smallest, also when those were read from the program; its own values are taken where they were read, and it is named where not (RS14, Ahmed 2027-01-01)", () => Each10((folder, model, solved) =>
        {
            var defs = Combos.Mark(Combos.Of(model.Model.Combos), model.Model);
            Check(Combos.Whole(defs).SequenceEqual(["ADDC"]) && Combos.Whole(Combos.Of(model.Model.Combos)).Count == 0, "read whole: " + string.Join(", ", Combos.Whole(defs)));
            defs["TWICE"] = new("TWICE", "linear", [("ADDC", true, 2), ("EX", false, 1)]) { Nonlinear = defs["ADDC"].Nonlinear };
            defs["BOTH"] = new("BOTH", "envelope", [("ADDC", true, 1), ("ENV", true, 1)]) { Nonlinear = defs["ADDC"].Nonlinear };
            defs["DEEP"] = new("DEEP", "linear", [("TWICE", true, 1), ("NS2", false, 1)]) { Nonlinear = defs["ADDC"].Nonlinear };
            Check(Combos.Whole(defs).SequenceEqual(["ADDC", "DEEP"]), "read whole: " + string.Join(", ", Combos.Whole(defs)));
            var kept = Path.Combine(folder, "../kept"); Directory.CreateDirectory(kept);
            Combos.Keep(kept, "m", "S", defs);
            Check(Combos.Whole(Combos.Kept(kept, "m", "S")!).SequenceEqual(["ADDC", "DEEP"]), "kept with the run");
            var file = Directory.GetFiles(kept).Single(); var old = JsonNode.Parse(File.ReadAllText(file))!.AsObject(); old.Remove("nonlinear"); File.WriteAllText(file, old.ToJsonString());
            Check(Combos.Whole(Combos.Kept(kept, "m", "S", model.Model)!).SequenceEqual(["ADDC", "DEEP"]), "a run of an older version: its nonlinear cases are the model's");
            var dir = Path.Combine(folder, "../rows 1"); int same = 0, wide = 0;
            foreach (var call in new[] { "JointDispl", "FrameForce", "FrameJointForce", "AreaForceShell", "AreaJointForceShell" })
            {
                if (solved.Take(call) is { } not) throw new Exception($"{call}: {not}");
                var (f, rows) = Table(dir, call); int lc = Array.IndexOf(f, "LoadCase");
                // as the program's API gives them, without a word of what kind of case it is
                NumericResults.Read Given(string c)
                {
                    var of = rows.Where(r => r[lc] == c).ToList(); var read = new NumericResults.Read { Rows = of.Count };
                    if (of.Count == 0) return solved.Rows(call, c); // a linear one, which is ours
                    for (var k = 0; k < f.Length; k++) { var at = k; if (f[k] is "Obj" or "Elm" or "PointElm" or "LoadCase" or "StepType") read.Texts.Add((f[k], [.. of.Select(r => r[at])])); else read.Numbers.Add((f[k], [.. of.Select(r => Num(r[at]))])); }
                    return read;
                }
                NumericResults.Read Without(string c) => c == "ADDC" ? throw new KeyNotFoundException("not read") : Given(c);
                foreach (var c in new[] { "ADDC", "TWICE", "BOTH" })
                    try { Combos.Build(call, c, defs, Without); throw new Exception($"{call}: {c} is built"); } catch (Combos.NotBuilt ex) { Check(ex.Message.Contains("ADDC step by step", StringComparison.Ordinal), ex.Message); }
                NumericResults.Read own = Given("ADDC"), mine = Combos.Build(call, "ADDC", defs, Given), twice = Combos.Build(call, "TWICE", defs, Given), x = Given("EX"), env = Combos.Build(call, "ENV", defs, Without), both = Combos.Build(call, "BOTH", defs, Given);
                var was = Combos.Build(call, "ADDC", Combos.Of(model.Model.Combos), Given); // what was shown until 0.5.1
                // SAP2000 lists a frame's largest at every station and then its smallest: by joint, element, station and step
                foreach (var name in mine.Numbers.Select(n => n.Name).Where(n => n is not ("StepNum" or "ObjSta" or "ElmSta") && !Principal.Fields(call, [.. mine.Numbers.Select(x => x.Name)]).Contains(n)))
                {
                    Dictionary<string, double> Of(NumericResults.Read r)
                    {
                        var nth = new Dictionary<string, int>(); var made = new Dictionary<string, double>();
                        var t = r.Texts.Where(x => x.Name is "Elm" or "PointElm").Select(x => x.Values).ToList(); var st = r.Texts.FirstOrDefault(x => x.Name == "StepType").Values;
                        var at = r.Numbers.Where(x => x.Name == "ElmSta").Select(x => x.Values).ToList(); var v = r.Numbers.First(n => n.Name == name).Values;
                        for (var i = 0; i < r.Rows; i++)
                        {
                            var key = string.Join("|", t.Select(x => x[i].Trim()).Concat(at.Select(x => x[i].ToString("F4", CultureInfo.InvariantCulture)))) + "|" + (st?[i].Trim() is "Max" or "Min" ? st[i].Trim() : ""); var n = nth[key] = nth.GetValueOrDefault(key) + 1;
                            made[$"{n}|{key}"] = v[i];
                        }
                        return made;
                    }
                    Dictionary<string, double> o = Of(own), a = Of(mine), t = Of(twice), e = Of(x), b = Of(both), n = Of(env), w = Of(was); var most = o.Values.Max(Math.Abs);
                    Check(a.Count == o.Count && o.Count > 0, $"{call} {name}: {a.Count} rows, SAP2000 gave {o.Count}");
                    foreach (var (key, given) in o)
                    {
                        var up = key.EndsWith("Max", StringComparison.Ordinal); var one = key[..^3];
                        Check(a[key] == given, $"{call} ADDC {name} {key}: {a[key]}, SAP2000 gave {given}");
                        Check(Math.Abs(t[key] - (2 * given + e[one])) <= 1e-9 * (1 + most), $"{call} TWICE {name} {key}");
                        Check(b[key] == (up ? Math.Max(given, n[key]) : Math.Min(given, n[key])), $"{call} BOTH {name} {key}");
                        var over = up ? w[key] - given : given - w[key];
                        Check(over > -1e-5 * (most + 1e-6), $"{call} {name} {key}: what was shown is within SAP2000's");
                        same++;
                        if (over > 1e-5 * most) wide++;
                    }
                }
            }
            Console.WriteLine($"      RS14, ADDC: {same:N0} values, {wide:N0} were too wide before");
            Check(same > 1_000 && wide > 0, $"{same} values, {wide} too wide");
            // the tables of sums: the program's rows that came with the load cases stay as they are
            // (the sample's tables have the nonlinear cases only, so the combinations are left with those)
            foreach (var (name, parts) in new[] { ("ADDC", new[] { ("NS1", false, 1.2), ("NP", false, 0.5) }), ("ENV", [("NS2", false, 1), ("NP", false, 1)]), ("TWICE", [("ADDC", true, 2)]) }) defs[name] = defs[name] with { Parts = [.. parts] };
            foreach (var table in new[] { "Element Stresses - Solids", "Element Joint Forces - Areas" })
            {
                var (f, all) = Table(dir, "table " + table); int oc = Array.IndexOf(f, "OutputCase"); var notes = new List<string>();
                var cases = all.Where(r => !defs.ContainsKey(r[oc])).ToList(); var addc = all.Where(r => r[oc] == "ADDC").ToList();
                var without = Combos.WithCombos(new(f, cases), defs, ["ENV", "ADDC"], notes, table);
                Check(without.Rows.All(r => r[oc] != "ADDC") && without.Rows.Any(r => r[oc] == "ENV") && notes.Any(n => n.Contains("ADDC step by step", StringComparison.Ordinal)), $"{table}: {string.Join("; ", notes)}");
                notes.Clear();
                var with = Combos.WithCombos(new(f, [.. cases, .. addc]), defs, ["ENV", "ADDC", "TWICE"], notes, table);
                Check(addc.Count > 0 && with.Rows.Where(r => r[oc] == "ADDC").SequenceEqual(addc) && with.Rows.Count(r => r[oc] == "TWICE") == addc.Count && !notes.Any(n => n.Contains("not built", StringComparison.Ordinal)), $"{table}: {string.Join("; ", notes)}");
            }
        }, "solved-sap-nonlinear"));
    }

    /// <summary>SAP2000's three tables of its drawn links: RS2N's run, its tables read again in RS12.</summary>
    static IEnumerable<(string, Action)> Links()
    {
        yield return ("sap2000's own run: the links' forces, joint forces and deformations stand as in SAP2000's own tables, each linear case, mode, history, nonlinear case and combination (RS12, 26.3, 2027-01-01)", () => Each10((folder, model, solved) =>
        {
            solved.GiveNonlinearRows(1, 1);
            var made = EarlyLinks.Make(solved, SolvedResults.CasesOf(model.Model), Combos.Of(model.Model.Combos));
            Check(made.Count == 3 && EarlyLinks.Any(model.Model), $"{made.Count} tables");
            foreach (var (name, data) in made)
            {
                var (f, rows) = Table(Path.Combine(folder, "../tables"), name);
                Check(data.Fields.SequenceEqual(f), $"{name}: {string.Join(" ", data.Fields)}");
                int first = Array.FindIndex(f, x => x is "P" or "F1" or "U1"), same = 0, oc = Array.IndexOf(f, "OutputCase"); var odd = new List<string>();
                rows = [.. rows.Where(r => r.Length >= f.Length)];
                // (the load cases stand in the model's order, which SAP2000's tables do not keep)
                string Key(string[] r) => string.Join("|", r.Take(first));
                var ours = data.Rows.ToDictionary(Key);
                Check(rows.Count == ours.Count, $"{name}: {ours.Count} rows, SAP2000 gave {rows.Count}");
                foreach (var r in rows)
                {
                    if (!ours.TryGetValue(Key(r), out var o)) { odd.Add($"{Key(r)}: no row"); continue; }
                    for (var c = first; c < f.Length; c++) if (Math.Abs(Num(r[c]) - Num(o[c])) <= 1e-9 + 2e-6 * Math.Abs(Num(r[c]))) same++; else odd.Add($"{Key(r)} {f[c]}: {o[c]}, SAP2000 gave {r[c]}");
                }
                Console.WriteLine($"      RS12 {name}: {same:N0} values, {odd.Count} differ");
                Check(odd.Count == 0 && same > 1_500, $"{odd.Count} differ{Few(odd)}");
            }
        }, "solved-sap-links"));

        yield return ("sap2000's own run: joints' absolute displacements, velocities and accelerations, modal participation, a spectrum's modes and soil pressure stand as in its own tables (RS12, 2027-01-01)", () => Each10((folder, model, solved) =>
        {
            solved.GiveNonlinearRows(1, 1);
            var made = EarlyMotions.Make(solved, model.Model, SolvedResults.CasesOf(model.Model), Combos.Of(model.Model.Combos));
            Check(made.Count == 9, $"{made.Count} tables: {string.Join(", ", made.Select(t => t.Name))}");
            made.AddRange(EarlyEnergy.Make(solved, model.Model, SolvedResults.CasesOf(model.Model), Combos.Of(model.Model.Combos)));
            Check(made.Count == 11, $"{made.Count} tables with the energy");
            // One of the joints' five made when it is opened, for what is picked, has the same rows as when all are made (gap 76, 2027-01-02).
            var (every, defs) = (SolvedResults.CasesOf(model.Model), Combos.Of(model.Model.Combos));
            var opened = 0;
            foreach (var (name, data) in made.Where(t => EarlyMotions.Joints.Contains(t.Name)))
                foreach (var pick in every.Concat(defs.Keys))
                {
                    List<string> Rows(TableData? d) => d!.Rows.Where(r => r[1] == pick).Select(r => string.Join("|", r)).Order(StringComparer.Ordinal).ToList();
                    if (EarlyMotions.One(solved, name, every, [pick], defs) is not { } one) { Check(Rows(data).Count == 0 || defs.ContainsKey(pick), $"{name} of {pick} is not made"); continue; }
                    Check(one.Rows.All(r => r[1] == pick) && Rows(one).SequenceEqual(Rows(data)), $"{name} of {pick}: {one.Rows.Count} rows, {Rows(data).Count} when all are made, or other values");
                    opened += one.Rows.Count > 0 ? 1 : 0;
                }
            Check(opened > 10, $"only {opened} were made one at a time");
            foreach (var (name, data) in made) Same("RS12", Path.Combine(folder, "../tables"), name, data);
        }, "solved-sap-links"));

        yield return ("sap2000's own run: springs on both faces and on leaning areas, letting go too, wall, spandrel and slab cuts at an angle, spectra of Ritz vectors and of another damping, and a history of three directions stand as in its own tables (RS15, 2027-01-01)", () => Each10((folder, model, solved) =>
        {
            solved.GiveNonlinearRows(1, 1);
            var (cases, defs) = (SolvedResults.CasesOf(model.Model), Combos.Of(model.Model.Combos));
            var made = EarlyMotions.Make(solved, model.Model, cases, defs);
            Check(made.Count == 9, string.Join(", ", made.Select(t => t.Name)));
            var cut = EarlyCuts.Make(solved, model, CsiProgram.Sap2000, cases, new HashSet<string>(), design: true) ?? throw new Exception("no cut was made");
            made.Add((EarlyCuts.Design, cut));
            var energy = EarlyEnergy.Make(solved, model.Model, cases, defs);
            Check(energy.Count == 2, $"{energy.Count} tables of energy");
            made.AddRange(energy);
            var tables = Path.Combine(folder, "../tables");
            // left to SAP2000: the cuts in nonlinear cases of a model that is nearly all shells
            foreach (var (name, data) in made)
            {
                int oc = Array.IndexOf(Table(tables, name).Fields, "OutputCase"), type = Array.IndexOf(Table(tables, name).Fields, "CaseType");
                Same("RS15", tables, name, data, r => name != EarlyCuts.Design || r[type] is not ("NonStatic" or "Combination"));
            }
        }, "solved-sap-springs"));

        // (Ahmed 2027-01-01: no SAP2000 result is left to the program)
        yield return ("sap2000's own run: springs on a slant and by a link property, Ritz vectors from links of several names, and the energy of stepped cases stand as in its own tables (RS20, 26.3, 2027-01-01)", () => Each10((folder, model, solved) =>
        {
            solved.GiveNonlinearRows(1, 1);
            var (cases, defs) = (SolvedResults.CasesOf(model.Model), Combos.Of(model.Model.Combos));
            var made = EarlyMotions.Make(solved, model.Model, cases, defs).Where(t => t.Name is EarlyMotions.Taken or EarlyMotions.Soil).Concat(EarlyEnergy.Make(solved, model.Model, cases, defs)).ToList();
            Check(made.Count == 4, string.Join(", ", made.Select(t => t.Name)));
            foreach (var (name, data) in made) Same("RS20", Path.Combine(folder, "../tables"), name, data);
        }, "solved-sap-slant"));

        // (Ahmed 2027-01-01: 0.5.2 waits for every line that can be closed)
        yield return ("sap2000's own run: stiffness modifiers of 0 on frames and shells, and walls with released edges, are SAP2000's own (RS22, 26.3, 2027-01-01)", () => Each10((folder, model, solved) => Rarer("RS22", folder, solved, [], null), "solved-sap-zero"));
        yield return ("sap2000's own run: a model without frames, with turned solids and planes, springs on their faces and edges, materials unlike along their axes and damping of their own, is SAP2000's own (RS24, 26.3, 2027-01-01)", () => Each10((folder, model, solved) =>
        {
            Rarer("RS24", folder, solved, ["E1", "E7", "G1", "G5"], []);
            var tables = Path.Combine(folder, "../tables"); var none = new Dictionary<string, Combos.Def>();
            foreach (var (name, data) in EarlySolids.Make(solved, ["DEAD", "LIV", "EX", "SP1", "NE", "NP", "LU", "LP"], none))
            {
                var few = name == EarlySolids.Strains ? data.Rows.Where(r => r[3] is "DEAD" or "LIV" or "NE" or "LP") : data.Rows;
                Same("RS24", tables, name, new([.. data.Fields.Take(13)], [.. few.Select(r => r[..13])])); // (a principal direction is the same pointed either way)
            }
            if (EarlyPlanes.Make(solved, ["DEAD", "LIV", "EX", "SP1"], none) is not { } planes) throw new Exception("no planes");
            Same("RS24", tables, "Element Stresses - Area Planes", new([.. planes.Fields.Take(11)], [.. planes.Rows.Select(r => r[..11])]));
            foreach (var (name, data) in EarlyEnergy.Make(solved, model.Model, SolvedResults.CasesOf(model.Model), Combos.Of(model.Model.Combos))) Same("RS24", tables, name, data);
        }, "solved-sap-alone"));
        yield return ("sap2000's own run: warmth and strain by an uneven joint pattern on solids and plane areas, also with P-delta, and warmed planes of turned materials, are SAP2000's own (RS25, 26.3, 2027-01-01)", () => Each10((folder, model, solved) =>
        {
            Rarer("RS25", folder, solved, [], []);
            var tables = Path.Combine(folder, "../tables"); var none = new Dictionary<string, Combos.Def>();
            string[] cases = ["SDL", "TJ", "ES1", "ES2", "ES3", "ES4", "ES5", "ES6", "TT", "LH3", "NG", "NT", "NJ", "N3", "N4", "NP", "LP", "LJ"];
            // the wedge W1 warmed in a P-delta case is the program's own to say, and so are the solids' tables of such a case
            Check(!EarlySolids.Make(solved, ["NT"], none).Exists(t => t.Data.Rows.Count > 0), "a warmed wedge in a P-delta case is left to SAP2000");
            var wedge = solved.Members.Solids.FindIndex(x => x.Name == "W1");
            solved.Members.Solids[wedge] = solved.Members.Solids[wedge] with { Loads = [] };
            foreach (var (name, data) in EarlySolids.Make(solved, cases, none))
            {
                // (every solid but the wedge, whose warmth was taken off above)
                var twice = data.Rows.GroupBy(r => string.Join("|", r.Take(7))).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
                bool Once(string[] r) => r[0] != "W1" && !twice.Contains(string.Join("|", r.Take(7)));
                Same("RS25", tables, name, new([.. data.Fields.Take(13)], [.. data.Rows.Where(Once).Select(r => r[..Math.Min(13, r.Length)])]), Once);
            }
            if (EarlyPlanes.Make(solved, cases, none) is not { } planes) throw new Exception("no planes");
            Same("RS25", tables, "Element Stresses - Area Planes", new([.. planes.Fields.Take(11)], [.. planes.Rows.Select(r => r[..11])]));
            // SAP2000 lists the forces of a case with steps as its largest and smallest here
            var (f, own) = Table(tables, "Element Joint Forces - Areas"); int same = 0; var odd = new List<string>();
            foreach (var g in own.GroupBy(r => r[Array.IndexOf(f, "OutputCase")]).Where(g => cases.Contains(g.Key)))
            {
                if (solved.PlaneForces(g.Key) is not { } mine) { odd.Add(g.Key + " is not worked out"); continue; }
                string[] elm = mine.Texts.First(t => t.Name == "Elm").Values, point = mine.Texts.First(t => t.Name == "PointElm").Values; var rows = Enumerable.Range(0, mine.Rows).ToLookup(i => elm[i].Trim() + "|" + point[i].Trim());
                var most = g.Max(r => Math.Max(Math.Abs(Num(r[Array.IndexOf(f, "F1")])), Math.Abs(Num(r[Array.IndexOf(f, "F3")]))));
                foreach (var r in g)
                    foreach (var way in new[] { "F1", "F3" })
                    {
                        var at = rows[r[Array.IndexOf(f, "AreaElem")] + "|" + r[Array.IndexOf(f, "Joint")]].Select(i => mine.Numbers.First(t => t.Name == way).Values[i]);
                        var (ours, theirs) = (r[Array.IndexOf(f, "StepType")] == "Min" ? at.Min() : at.Max(), Num(r[Array.IndexOf(f, way)]));
                        if (Math.Abs(ours - theirs) > 1e-7 * most + 1e-9) odd.Add($"{g.Key} {r[0]} {r[Array.IndexOf(f, "Joint")]} {way}: {ours}, SAP2000 gave {theirs}"); else same++;
                    }
            }
            Console.WriteLine($"      RS25 joint forces of planes: {same:N0} same, {odd.Count} differ");
            Check(odd.Count == 0 && same > 0, $"planes' joint forces: {odd.Count} differ\n" + string.Join("\n", odd.Take(12)));
        }, "solved-sap-pattern"));
        yield return ("sap2000's own run: layered, thick and thin shells warmed, strained and bent by a joint pattern at one corner, in linear and nonlinear cases, are SAP2000's own (RS27, 26.3, 2027-01-01)", () =>
            Each10((folder, model, solved) => Rarer("RS27", folder, solved, ["W1", "W1H", "W2", "W3", "W3A", "W3H", "W3T", "W3TH", "WB", "WM", "WP", "WPT", "WS", "WST"], null, rounded: true), "solved-sap-bent"));
        yield return ("sap2000's own run: joints on area springs keep what a case with P-delta starts from, where it goes on from one without (RS27's NV, 26.3, 2027-01-02)", () =>
            Each10((folder, model, solved) =>
            {
                Check(solved.Take("JointReact") is null, "the reactions are not worked out"); solved.GiveNonlinearRows(1, 1);
                var (f, given) = Table(folder, "SpringReact"); int same = 0; var odd = new List<string>();
                foreach (var g in given.GroupBy(r => r[1]))
                {
                    var read = solved.Rows("JointReact", g.Key); string[] elm = read.Texts.First(t => t.Name == "Elm").Values, step = read.Texts.First(t => t.Name == "StepType").Values;
                    var at = Enumerable.Range(0, read.Rows).ToDictionary(i => elm[i].Trim() + step[i].Trim(), i => i);
                    for (var c = 3; c < 9; c++)
                    {
                        var v = read.Numbers.First(t => t.Name == f[c]).Values;
                        foreach (var r in g) if (Math.Abs(v[at[r[0] + r[2]]] - Num(r[c])) <= 1e-9 + 1.01 * Half(r[c])) same++; else odd.Add($"{g.Key} {r[0]} {r[2]} {f[c]}: {v[at[r[0] + r[2]]]:R}, SAP2000 gave {r[c]}");
                    }
                }
                Console.WriteLine($"      RS27 reactions: {same:N0} same, {odd.Count} differ");
                Check(odd.Count == 0 && same > 1_000, $"{odd.Count} differ{Few(odd)}");
            }, "solved-sap-bent"));
        yield return ("samples: no model file in them says whose PC it was saved on (Ahmed's repository is public, 2027-01-02)", () =>
        {
            foreach (var zip in Directory.GetFiles(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples"), "*.zip"))
            {
                using var all = System.IO.Compression.ZipFile.OpenRead(zip);
                foreach (var entry in all.Entries.Where(e => Path.GetExtension(e.Name).ToLowerInvariant() is ".sdb" or ".edb" or ".fdb"))
                {
                    using var from = entry.Open(); using var whole = new MemoryStream(); from.CopyTo(whole); var b = whole.ToArray();
                    var at = b.AsSpan().IndexOf(new byte[] { 0x1F, 0x8B, 8, 0, 0, 0, 0, 0 });
                    if (at < 0) continue;
                    using var open = new System.IO.Compression.GZipStream(new MemoryStream(b, at, b.Length - at), System.IO.Compression.CompressionMode.Decompress); using var plain = new MemoryStream(); open.CopyTo(plain);
                    var text = System.Text.Encoding.Latin1.GetString(plain.GetBuffer(), 0, (int)plain.Length);
                    for (var i = -1; (i = text.IndexOf(@"\Users\", i + 1, StringComparison.OrdinalIgnoreCase)) >= 0;)
                        Check(text.AsSpan(i + 7).StartsWith("engineer", StringComparison.Ordinal), $"{Path.GetFileName(zip)} {entry.Name} has a user's folder in it: put \"engineer\" in its place, of the same length");
                }
            }
        });
        yield return ("sap2000's own run: pressure on the edges of three-cornered planes, thick shells bent in nonlinear cases, warmed layered shells in time histories and frames that hardly change along their length are SAP2000's own (RS31, 26.3, 2027-01-02)", () =>
            Each10((folder, model, solved) =>
            {
                Rarer("RS31", folder, solved, ["X1-1", "X3-1", "X11-1", "X21-1", "S1", "S2", "L1", "L2"], null, rounded: true);
                var (f, given) = Table(folder, "AreaJointForcePlane"); int same = 0; var odd = new List<string>();
                foreach (var g in given.GroupBy(r => r[Array.IndexOf(f, "LoadCase")]))
                {
                    var read = solved.PlaneForces(g.Key) ?? throw new Exception($"{g.Key} is not worked out");
                    string[] elm = read.Texts.First(t => t.Name == "Elm").Values, point = read.Texts.First(t => t.Name == "PointElm").Values;
                    foreach (var way in new[] { "F1", "F2", "F3" })
                    {
                        var c = Array.IndexOf(f, way); var v = read.Numbers.First(t => t.Name == way).Values; var most = g.Max(r => Math.Abs(Num(r[c])));
                        foreach (var r in g)
                        {
                            var i = Enumerable.Range(0, read.Rows).Single(k => elm[k].Trim() == r[0] && point[k].Trim() == r[1]);
                            if (Math.Abs(Num(r[c]) - v[i]) <= 1e-9 + 2e-6 * most + Half(r[c])) same++; else odd.Add($"{g.Key} {r[0]} {r[1]} {way}: {v[i]:R}, SAP2000 gave {r[c]}");
                        }
                    }
                }
                Console.WriteLine($"      RS31 planes: {same:N0} same, {odd.Count} differ");
                Check(odd.Count == 0 && same > 500, $"{odd.Count} differ{Few(odd)}");
            }, "solved-sap-hard"));
        yield return ("etabs's own run: spectrum cases with another damping than their function's, in two directions and with none, are ETABS's own (RX8, 23.2, 2027-01-01)", () =>
        {
            var here = Path.Combine(Path.GetTempPath(), "cpm-rx8-" + Guid.NewGuid().ToString("N")[..8]);
            try
            {
                System.IO.Compression.ZipFile.ExtractToDirectory(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples/solved-damping.zip"), here);
                var file = Path.Combine(here, "RX8.EDB"); var model = new OfflineEtabs(EdbSave.Open(file)); model.ShowIn(new() { Force = "kN", Length = "m" });
                var solved = SolvedResults.Early(file, Directory.CreateDirectory(Path.Combine(here, "results")).FullName, SolvedResults.CasesOf(model.Model), model.Model.LoadCases.DistinctBy(c => c.Name).ToDictionary(c => c.Name, EarlyResults.LoadsOf), "kN", "m", out var why) ?? throw new Exception(why);
                solved.Give(model.Model);
                foreach (var call in new[] { "JointDispl", "JointReact", "FrameForce" })
                {
                    Check(solved.Take(call) is null, $"{call}: {solved.Take(call)}");
                    var odd = Compare(Path.Combine(here, "numbers"), call, solved, _ => true, _ => true, out var n).Where(o => !o.Contains(": only SAP2000's", StringComparison.Ordinal)).ToList(); // the stations under a point load come with ETABS's own rows
                    Console.WriteLine($"      RX8 {call}: {string.Join(" ", n.Keys)}, {n.Values.Sum():N0} values, {odd.Count} differ");
                    Check(odd.Count == 0 && n.Count == 7 && n.Values.All(v => v > 1_000), $"{call}: {odd.Count} differ{Few(odd)}");
                }
            }
            finally { try { Directory.Delete(here, true); } catch (IOException) { } }
        });

        // Any script's run (RSM1, RSK1 of pc-captures/one-check/rs): every element's numbers in every load case of one step, and what is left to the program.
        if (Environment.GetEnvironmentVariable("CPM_SAP_NUMBERS") is { Length: > 0 } ran)
            yield return ("sap2000's own numbers: every element of a small model of our own in every load case (CPM_SAP_NUMBERS)", () =>
            {
                var (all, _) = Numbers(ran);
                Check(all.Count == 0, $"{all.Count} differ");
            });
        yield return ("sap2000's own run: pressure on faces and edges, pressure in the pores, warmth and given strains on solids and planes, by a joint pattern or not, are SAP2000's own (RSK2, RSK3, 26.3, 2027-01-01)", () =>
        {
            var here = Path.Combine(Path.GetTempPath(), "cpm-sap-loads-" + Guid.NewGuid().ToString("N"));
            try
            {
                System.IO.Compression.ZipFile.ExtractToDirectory(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples/solved-sap-bodies.zip"), here);
                var many = 0;
                foreach (var folder in Directory.GetDirectories(here).Order(StringComparer.Ordinal))
                {
                    var (all, same) = Numbers(folder, c => c.StartsWith("Solid", StringComparison.Ordinal) || c.EndsWith("Plane", StringComparison.Ordinal));
                    Check(all.Count == 0, $"{Path.GetFileName(folder)}: {string.Join(", ", all)} differ");
                    many += same;
                }
                Console.WriteLine($"      {many} tables of a load case are the same");
                Check(many > 200, $"only {many} were worked out");
            }
            finally { try { Directory.Delete(here, true); } catch (IOException) { } }
        });
        if (Environment.GetEnvironmentVariable("CPM_SAP_SMALL") is { Length: > 0 } others)
            yield return ("sap2000's own runs: the smaller tables of other models (CPM_SAP_SMALL: folders of a run with its tables)", () =>
            {
                foreach (var folder in Directory.GetDirectories(others).Order(StringComparer.Ordinal))
                {
                    var (model, solved) = Open(Directory.GetFiles(folder, "*.sdb").Single(), Path.Combine(folder, "results"));
                    solved.GiveNonlinearRows(1, 1);
                    var made = EarlyMotions.Make(solved, model.Model, SolvedResults.CasesOf(model.Model), Combos.Of(model.Model.Combos));
                    if (EarlyCuts.Make(solved, model, CsiProgram.Sap2000, SolvedResults.CasesOf(model.Model), new HashSet<string>(), design: true) is { } cut) made.Add((EarlyCuts.Design, Combos.WithCombos(cut, Combos.Of(model.Model.Combos), [.. model.Model.Combos.Select(c => c.Name)], [], EarlyCuts.Design)));
                    foreach (var (name, data) in made)
                        if (!File.Exists(Path.Combine(folder, "tables", name + ".txt"))) Console.WriteLine($"      {Path.GetFileName(folder)}: {name} has nothing to be held against");
                        else try { Same(Path.GetFileName(folder), Path.Combine(folder, "tables"), name, data); } catch (Exception ex) { Console.WriteLine("ODD " + ex.Message); }
                }
            });

        // RS8's cut SGD, made for design as a wall: SAP2000's table of it, every load case's largest and smallest
        yield return ("sap2000's own run: a section cut for the design of a wall stands as in SAP2000's own table (RS8, 2027-01-01)", () => Each((run, folder, model, solved) =>
        {
            var defs = EarlyCuts.Defs(model.Model, design: true);
            Check(defs.Cuts.Count == 1 && defs.Left == 0, $"{defs.Cuts.Count} cuts, {defs.Left} left");
            var made = EarlyCuts.Make(solved, model, CsiProgram.Sap2000, SolvedResults.CasesOf(model.Model), new HashSet<string>(), design: true) ?? throw new Exception("no cut was made");
            var (f, rows) = Table(Path.Combine(folder, "../tables"), EarlyCuts.Design);
            int first = Array.IndexOf(f, "P"), same = 0; var odd = new List<string>();
            var ours = made.Rows.GroupBy(r => r[1]).ToDictionary(g => g.Key, g => g.ToList());
            foreach (var g in rows.GroupBy(r => r[1]).Where(g => g.First()[2] != "Combination"))
            {
                if (!ours.TryGetValue(g.Key, out var mine)) { odd.Add(g.Key + ": no row"); continue; }
                for (var k = 0; k < 6; k++)
                {
                    var theirs = g.Select(r => Num(r[first + k])).ToList(); var own = mine.Select(r => Num(r[5 + k])).ToList();
                    var near = 1.01e-4 + 2e-6 * theirs.Max(Math.Abs);
                    foreach (var (a, b) in g.First()[2] == "LinModal" ? theirs.Zip(own) : new[] { (theirs.Max(), own.Max()), (theirs.Min(), own.Min()) })
                        if (Math.Abs(a - b) <= near) same++; else odd.Add($"{g.Key} {f[first + k]}: {b}, SAP2000 gave {a}");
                }
            }
            Console.WriteLine($"      {run} {EarlyCuts.Design}: {same:N0} values, {odd.Count} differ");
            Check(odd.Count == 0 && same > 100, $"{odd.Count} differ{Few(odd)}");
        }, run => Path.GetFileName(run) == "RS8"));

        yield return ("sap2000's own run: every kind of load on a frame, a shell and a joint, by joint pattern too, and a joint with axes of its own (RSK2, 2027-01-01)", () => Each10((numbers, model, solved) =>
        {
            Check(solved.Members.Frames.All(f => f.Frame.Why is null) && solved.Members.Shells.All(s => s.Why is null), "an element is left to the program");
            Check(solved.Members.JointAxes.Count == 1 && solved.Members.JointLoads.Any(l => l.Axis < 0), "the joints' axes or loads");
            foreach (var call in new[] { "JointDispl", "JointReact", "FrameForce", "FrameJointForce", "AreaForceShell", "AreaStressShell", "AreaJointForceShell" })
            {
                if (solved.Take(call) is { } not) throw new Exception($"{call}: {not}");
                // the stations under a point load come with the program's own rows, and the angle of next to nothing is not compared
                var odd = Compare(numbers, call, solved, _ => true, _ => true, out var n).Where(o => !o.Contains("Angle", StringComparison.Ordinal) && (call != "FrameForce" || !o.Contains("only SAP2000's", StringComparison.Ordinal))).ToList();
                Check(odd.Count == 0 && n.Count == 164, $"{call}: {n.Count} load cases, {odd.Count} differ{Few(odd)}");
            }
        }, "solved-sap-loads"));

        // Each shell by itself: a layered one with a strain that changes from corner to corner leaves that load case's tables to SAP2000, and the rest of it is held here all the same.
        yield return ("sap2000's own run: every kind of load on a thin, a triangular, a warped, an offset and a layered shell (RSK4, 2027-01-01)", () => Each10((numbers, model, solved) =>
        {
            var m = solved.Members; var shells = new SolvedShells(m, false, ThickPlate.Way.Plain);
            Check(m.Shells.Count == 24 && m.Shells.All(s => s.Why is null), "a shell is left to the program");
            var (f, rows) = Table(numbers, "JointDispl"); int At(string n) => Array.IndexOf(f, n);
            int elm = At("Elm"), at = At("LoadCase"), first = At("U1");
            var moved = rows.GroupBy(r => r[at]).ToDictionary(g => g.Key, g => { var by = g.ToDictionary(r => r[elm].Trim()); return m.JointNames.Select(n => by.TryGetValue(n.Trim(), out var r) ? Enumerable.Range(0, 6).Select(k => Num(r[first + k])).ToArray() : new double[6]).ToArray(); });
            foreach (var (call, head, each, from) in new[] { ("AreaForceShell", "F11", 3, 0), ("AreaForceShell", "M11", 3, 3), ("AreaForceShell", "V13", 2, 6), ("AreaJointForceShell", "F1", 6, 0) })
            {
                (f, rows) = Table(numbers, call); elm = At("Elm"); at = At("LoadCase"); first = At(head);
                var odd = new List<string>(); int same = 0; var left = new HashSet<string>();
                foreach (var g in rows.Where(r => m.Patterns.Contains(r[at])).GroupBy(r => (Element: r[elm].Trim(), Case: r[at])))
                {
                    var i = m.Shells.FindIndex(s => s.Name.Trim() == g.Key.Element); var force = call == "AreaForceShell"; var ours = new double[32];
                    double[] on = [.. m.Patterns.Select(p => p == g.Key.Case ? 1.0 : 0)];
                    if (!(force ? shells.Work(i, moved[g.Key.Case], on, ours) : shells.Joints(i, moved[g.Key.Case], null, on, ours))) { left.Add(g.Key.Element); continue; }
                    var most = g.Max(r => Enumerable.Range(0, each).Max(k => Math.Abs(Num(r[first + k])))); var q = 0;
                    foreach (var r in g) { for (var k = 0; k < each; k++) if (Math.Abs(ours[(force ? 8 : 6) * q + from + k] - Num(r[first + k])) <= 1e-7 * Math.Max(1, most)) same++; else odd.Add($"{g.Key.Element} {g.Key.Case} {f[first + k]}: {ours[(force ? 8 : 6) * q + from + k]}, SAP2000 gave {r[first + k]}"); q++; }
                }
                Console.WriteLine($"      {call} {head}: {same:N0} values, {odd.Count} differ; left to SAP2000 in some load cases: {string.Join(" ", left)}");
                Check(odd.Count == 0 && same > 4000 && left.Count == 0, $"{call} {head}: {same} same, {odd.Count} differ{Few(odd)}");
            }
        }, "solved-sap-warped"));

        yield return ("sap2000's own run: a response spectrum has the damping the links' dampers add to each mode, and is left to the program with a material's (RS2N, Ahmed 2027-01-01)", () => Each10((folder, model, solved) =>
        {
            Check(SolvedResults.DampsModes(model.Model) && SolvedResults.SpectraOf(model.Model)["SPX"].Damped && solved.IsSpectrum("SPX"), "no spectrum is worked out");
            var link = solved.AnswersOf("SPX")!.Value;
            Check(Math.Abs(link.Damping[1] - 0.2883656473169876) < 1e-12 && link.Damping[0] == 0.05, "the second mode's damping: " + link.Damping[1]);
            foreach (var r in new[] { model.Model.DefinitionTables, model.Model.Kept }.Where(t => t is not null).SelectMany(t => t!.Values).SelectMany(t => t)) foreach (var k in new[] { "TransCE", "RotCE" }) if (r.ContainsKey(k)) r[k] = "0";
            foreach (var l in PropertyDefs.Links(model.Model)) PropertyDefs.SetLink(model.Model, l.Name, l.Type, l.Dofs.ToDictionary(d => d.Key, d => (d.Value.Stiff, 0.0)));
            Check(!SolvedResults.DampsModes(model.Model) && !SolvedResults.SpectraOf(model.Model)["SPX"].Damped, "damped without it");
            (model.Model.Materials[0].Tables ??= [])["Damping Parameters"] = [new() { ["ModalRatio"] = "0.02" }];
            Check(SolvedResults.DampsModes(model.Model) && SolvedResults.SpectraOf(model.Model)["SPX"].Damped, "a material's own modal damping");
        }, "solved-sap-links"));
    }

    /// <summary>A small model's run against the numbers SAP2000's API gave for it, call by call: the load cases that differ, and how many of solids and planes are the same.</summary>
    static (List<string> Odd, int Same) Numbers(string ran, Func<string, bool>? of = null)
    {
        var (model, solved) = Open(Directory.GetFiles(ran, "*.sdb").Single(), Path.Combine(ran, "results"));
        foreach (var (name, why) in solved.Members.Frames.Select(f => (f.Frame.Name, f.Frame.Why)).Concat(solved.Members.Shells.Select(s => (s.Name, s.Why))).Concat(solved.Members.Solids.Select(s => (s.Name, s.Why))).Concat(solved.Members.Planes.Select(s => (s.Name, s.Why))))
            if (why is not null) Console.WriteLine($"      {name}: {why}");
        var all = new List<string>(); var same = 0;
        foreach (var file in Directory.GetFiles(Path.Combine(ran, "numbers")).Order(StringComparer.Ordinal))
        {
            var call = Path.GetFileNameWithoutExtension(file);
        if (of?.Invoke(call) == false) continue;
            if (!call.StartsWith("Joint", StringComparison.Ordinal) && !call.StartsWith("Frame", StringComparison.Ordinal) && !call.StartsWith("Area", StringComparison.Ordinal) && !call.StartsWith("Solid", StringComparison.Ordinal)) continue;
            if (call == "AreaJointForcePlane")
            {
                var (pf, theirs) = Table(Path.Combine(ran, "numbers"), call);
                foreach (var g in theirs.GroupBy(r => r[Array.IndexOf(pf, "LoadCase")]))
                {
                    if (solved.PlaneForces(g.Key) is not { } mine) { Console.WriteLine($"      {call} {g.Key}: not worked out"); continue; }
                    var own = Enumerable.Range(0, mine.Rows).ToLookup(i => mine.Texts.First(t => t.Item1 == "Elm").Item2[i] + "|" + mine.Texts.First(t => t.Item1 == "PointElm").Item2[i]);
                    double most = g.Max(r => new[] { "F1", "F2", "F3" }.Max(q => Math.Abs(Num(r[Array.IndexOf(pf, q)])))), far = 0;
                    foreach (var r in g)
                        foreach (var q in new[] { "F1", "F2", "F3" })
                            far = Math.Max(far, Math.Abs(Num(r[Array.IndexOf(pf, q)]) - mine.Numbers.First(t => t.Item1 == q).Item2[own[r[Array.IndexOf(pf, "Elm")] + "|" + r[Array.IndexOf(pf, "PointElm")]].Single()]));
                    if (far > 2e-6 * most + 1e-9) { all.Add(g.Key); Console.WriteLine($"      {call} {g.Key}: {far:G4} away (the largest {most:G4})"); } else same++;
                }
                continue;
            }
            if (call is "SolidJointForce" or "SolidStress" or "SolidStrain" or "AreaStressPlane")
            {
                var fields = call == "SolidJointForce" ? new[] { "F1", "F2", "F3" } : call == "SolidStrain" ? ["E11", "E22", "E33", "G12", "G13", "G23"] : call == "SolidStress" ? ["S11", "S22", "S33", "S12", "S13", "S23"] : ["S11", "S22", "S33", "S12"];
                var name = call switch { "SolidJointForce" => EarlySolids.Forces, "SolidStress" => EarlySolids.Stresses, "SolidStrain" => EarlySolids.Strains, _ => EarlyPlanes.Stresses };
                var made = call == "AreaStressPlane" ? EarlyPlanes.Make(solved, SolvedResults.CasesOf(model.Model), new Dictionary<string, Combos.Def>()) : EarlySolids.Make(solved, SolvedResults.CasesOf(model.Model), new Dictionary<string, Combos.Def>()).FirstOrDefault(x => x.Name == name).Data;
                if (made is null) { Console.WriteLine($"      {call}: {new SolvedSolids(solved.Members).Why ?? new SolvedPlanes(solved.Members).Why ?? "nothing made"}"); continue; }
                var (tf, theirs) = Table(Path.Combine(ran, "numbers"), call);
                int el = Array.IndexOf(tf, "Elm"), jt = Array.IndexOf(tf, "PointElm"), lc = Array.IndexOf(tf, "LoadCase"), st = Array.IndexOf(tf, "StepType"), sn = Array.IndexOf(tf, "StepNum");
                var ours = made.Rows.ToLookup(r => $"{r[1]}|{r[2]}|{r[3]}|{r[5]}|{(r[5] == "Mode" ? r[6] : "")}");
                foreach (var g in theirs.GroupBy(r => r[lc]))
                {
                    double most = g.Max(r => fields.Max(q => Math.Abs(Num(r[Array.IndexOf(tf, q)])))), far = 0; string worst = ""; var none = 0;
                    foreach (var r in g)
                    {
                        if (ours[$"{r[el]}|{r[jt]}|{g.Key}|{r[st]}|{(r[st] == "Mode" ? r[sn] : "")}"].FirstOrDefault() is not { } own) { none++; continue; }
                        foreach (var q in fields)
                        {
                            var away = Math.Abs(Num(r[Array.IndexOf(tf, q)]) - Num(own[made.Fields.ToList().IndexOf(q)]));
                            if (away > far) (far, worst) = (away, $"{r[el]} {r[jt]} {q}: {own[made.Fields.ToList().IndexOf(q)]}, SAP2000 gave {r[Array.IndexOf(tf, q)]}");
                        }
                    }
                    if (none > 0) Console.WriteLine($"      {call} {g.Key}: {none} rows not worked out");
                    else if (far > 2e-6 * most + 1e-9) { all.Add(g.Key); Console.WriteLine($"      {call} {g.Key}: {worst} (the largest {most:G4})"); } else same++;
                }
                continue;
            }
            if (solved.Take(call) is { } not) { Console.WriteLine($"      {call}: {not}"); continue; }
            var cases = Table(Path.Combine(ran, "numbers"), call) is var (f, rows) ? rows.Select(r => r[Array.IndexOf(f, "LoadCase")]).Distinct().ToList() : [];
            var odd = Compare(Path.Combine(ran, "numbers"), call, solved, _ => true, _ => true, out var n).Where(o => call != "FrameForce" || !o.Contains("only SAP2000's", StringComparison.Ordinal)).Where(o => !o.Contains("Angle", StringComparison.Ordinal)).ToList(); // the stations under a point load come with the program's own rows
            var bad = odd.Select(o => o.Split(' ')[1].TrimEnd(':')).ToHashSet();
            Console.WriteLine($"      {call}: same {string.Join(" ", n.Keys.Where(k => !bad.Contains(k)))}; not worked out {string.Join(" ", cases.Except(n.Keys))}; differ {string.Join(" ", bad)}{string.Concat(odd.GroupBy(o => o.Split(' ')[1]).SelectMany(g => g.Take(4)).Select(o => "\n          " + o))}");
            all.AddRange(odd);
        }
        return (all, same);
    }

    /// <summary>Every row of a table made here against SAP2000's own, by the columns before its values: to 6 figures of the value, or of what the row is made of.</summary>
    static void Same(string run, string tables, string name, TableData data, Func<string[], bool>? of = null)
    {
        var (f, rows) = Table(tables, name);
        rows = [.. rows.Where(r => r.Length > 1).Select(r => (string[])[.. r, .. Enumerable.Repeat("", Math.Max(0, f.Length - r.Length))]).Where(r => of?.Invoke(r) != false)];
        var at = data.Fields.Select(x => Array.IndexOf(f, x)).ToArray();
        Check(!at.Contains(-1), $"{name}: {string.Join(" ", data.Fields)}, SAP2000 has {string.Join(" ", f)}");
        int first = data.Fields.ToList().FindIndex(x => x is "S11" or "E11" or "F1" or "U1" or "Period" or "Static" or "Pressure" or "P" or "Input" or "EnergyDamp"), same = 0; var odd = new List<string>();
        // SAP2000 names several links alike in its table of load ratios: the same rows in their order
        if (name == EarlyMotions.Taken)
        {
            var met = new Dictionary<string, int>();
            string[][] Apart(IEnumerable<string[]> of, int item) { met.Clear(); return [.. of.Select(r => { var k = string.Join("|", r.Take(first)); met[k] = met.GetValueOrDefault(k) + 1; return met[k] == 1 ? r : [.. r.Select((x, i) => i == item ? $"{x} #{met[k]}" : x)]; })]; }
            data = new(data.Fields, [.. Apart(data.Rows, data.Fields.ToList().IndexOf("Item"))]); rows = [.. Apart(rows, Array.IndexOf(f, "Item"))];
        }
        var ours = data.Rows.ToDictionary(r => string.Join("|", r.Take(first)));
        // a table read with every step: its largest and smallest
        if (Array.IndexOf(f, "StepType") is >= 0 and var st && rows.Exists(r => r[st] is "Step" or "Time"))
            rows = [.. rows.GroupBy(r => string.Join("|", at.Take(first).Where(i => i != st && f[i] != "StepNum" || r[st] is not ("Step" or "Time")).Select(i => r[i]))).SelectMany(g => g.First()[st] is not ("Step" or "Time") ? g.ToArray()
                : new[] { "Max", "Min" }.Select(end => f.Select((x, i) => i == st ? end : x is "StepNum" ? "" : at.Skip(first).Contains(i) ? (end == "Max" ? g.Max(r => Num(r[i])) : g.Min(r => Num(r[i]))).ToString("R", CultureInfo.InvariantCulture) : g.First()[i]).ToArray()).ToArray())];
        if (rows.Count != ours.Count) odd.Add($"{ours.Count} rows, SAP2000 gave {rows.Count}");
        foreach (var r in rows)
        {
            var key = string.Join("|", at.Take(first).Select(i => r[i]));
            if (!ours.TryGetValue(key, out var o)) { odd.Add($"{key}: no row"); continue; }
            var near = name == EarlyCuts.Design ? 2.02e-4 + 4e-6 * Enumerable.Range(first, 6).Max(c => Math.Abs(Num(r[at[c]]))) : 1e-9;
            for (var c = first; c < (name == EarlyCuts.Design ? first + 6 : at.Length); c++) { double a = Num(r[at[c]]), b = Num(o[c]); if (a == b || Math.Abs(a - b) <= near + 1e-6 * Math.Abs(a) + (r[at[c]].Length < 12 ? StepRows.LastDigit(r[at[c]]) : 0)) same++; else odd.Add($"{key} {data.Fields[c]}: {o[c]}, SAP2000 gave {r[at[c]]}"); }
        }
        Console.WriteLine($"      {run} {name}: {same:N0} values, {odd.Count} differ");
        if (Environment.GetEnvironmentVariable("CPM_ALL") is { Length: > 0 } file) File.AppendAllLines(file, odd.Select(o => name + "|" + o));
        Check(odd.Count == 0 && same > 0, $"{name}: {odd.Count} differ{Few(odd)}");
    }

    static void Each10(Action<string, OfflineEtabs, SolvedResults> use, string sample = "solved-sap-solids", Action<string>? first = null)
    {
        var here = Path.Combine(Path.GetTempPath(), "cpm-rs10-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            Directory.CreateDirectory(here);
            var root = sample == "solved-sap-solids" ? Environment.GetEnvironmentVariable("CPM_SAP_RS10") : null;
            if (root is not { Length: > 0 }) System.IO.Compression.ZipFile.ExtractToDirectory(Path.Combine(SourceText.Root(), $"tests/CsiProMax.Tests/samples/{sample}.zip"), root = Path.Combine(here, "run"));
            first?.Invoke(root);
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
        var each = new Dictionary<string, List<string[]>>();
        var mine = EarlyCuts.Make(solved, model, program, SolvedResults.CasesOf(model.Model), new HashSet<string>(), each: each) ?? throw new Exception("no cut was made");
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
        // and every step, by its number (Ahmed 2027-01-01: nothing stays that was not held against the program)
        if (each.GetValueOrDefault(EarlyCuts.Name) is { } steps)
        {
            var own = rows.Where(r => r[type] is "Step" or "Time" or "Step By Step").GroupBy(r => $"{r[0]}|{r[1]}|{Num(r[type + 1]):G6}").ToDictionary(g => g.Key, g => g.First()[first..to].Select(Num).ToArray());
            var met = 0;
            foreach (var r in steps)
            {
                if (!own.TryGetValue($"{r[0]}|{r[1]}|{Num(r[4]):G6}", out var v)) { if (rows.Exists(x => x[1] == r[1])) odd.Add($"only ours: {r[0]}|{r[1]}|step {r[4]}"); continue; }
                met++; var most = v[..6].Max(Math.Abs);
                for (var k = 0; k < 9; k++) if (Math.Abs(Num(r[5 + k]) - v[k]) <= 1.01e-4 + 2e-6 * most) same++; else odd.Add($"{r[0]}|{r[1]}|step {r[4]} {"F1 F2 F3 M1 M2 M3 X Y Z".Split(' ')[k]}: {r[5 + k]}, the program gave {v[k]:G8}");
            }
            Console.WriteLine($"      {met:N0} rows of steps in {string.Join(" ", steps.Select(r => r[1]).Distinct())}");
            Check(met > 0 && met == own.Count, $"{met} rows of steps of the program's {own.Count} were compared");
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
