using System.Globalization;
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
            foreach (var g in of.GroupBy(r => r[step]))
            {
                if (steps && times.IndexOf(g.Key) % each != 0) continue;
                var mine = steps ? solved.Step(call, of.Key, times.IndexOf(g.Key) + 1) : solved.Rows(call, of.Key);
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
        foreach (var t in More()) yield return t;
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

    static void Each(Action<string, string, OfflineEtabs, SolvedResults> use)
    {
        var here = Path.Combine(Path.GetTempPath(), "cpm-sap-runs-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            Directory.CreateDirectory(here);
            var root = Environment.GetEnvironmentVariable("CPM_SAP_RUNS");
            if (root is not { Length: > 0 }) System.IO.Compression.ZipFile.ExtractToDirectory(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples/solved-sap-rest.zip"), Path.Combine(root = Path.Combine(here, "runs"), "RS8"));
            foreach (var folder in Directory.GetDirectories(root).Order(StringComparer.Ordinal))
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
