using System.Globalization;
using System.IO.Compression;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;

/// <summary>
/// Spectra, time histories and nonlinear cases read from a run's own files, held against what the program itself gave through its API
/// (Ahmed 2026-12-31: every result in seconds, for every load case). Scratch models of our own: RS2U of SAP2000 26.3 and RS1P of ETABS 23.2.
/// </summary>
static class SolvedStepsTests
{
    private const double Near = 2e-6;
    private const string Histories = "solved-history.zip";

    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    private static LoadCase Case(string name, string type, params string[][] lines) => new() { Name = name, Lines = [["TYPE", $"\"{type}\"", "INITCOND", "\"PRESET\""], .. lines.Select(l => l.ToList())] };

    private static StructuralModel Model(double spectrum, double history)
    {
        var m = new StructuralModel();
        string[] Pattern(string p, string f) => ["LOADPAT", $"\"{p}\"", "SF", f];
        string F(double v) => v.ToString(CultureInfo.InvariantCulture);
        m.LoadCases.AddRange([
            Case("MODAL", "Modal - Eigen"), Case("RITZ", "Modal - Ritz"), Case("DEAD", "Linear Static", Pattern("DEAD", "1")),
            Case("SPX", "Response Spectrum", ["MODALCASE", "\"MODAL\"", "MODALCOMBO", "\"CQC\"", "DIRCOMBO", "\"SRSS\"", "DAMPING", "0.05", "ECCRATIO", "0"], ["ACCEL", "\"U1\"", "FUNC", "\"RSF\"", "SF", F(spectrum)]),
            Case("GRAV", "Nonlinear Static", Pattern("DEAD", "1"), Pattern("SDL", "1"), Pattern("LIV", "0.25")),
            Case("PUSHX", "Nonlinear Static", ["GEONONLIN", "\"PDELTA\""], Pattern("EX", "1")),
            Case("SDL", "Linear Static", Pattern("SDL", "1")),
            Case("LMH", "Linear Modal History", ["MODALCASE", "\"MODAL\"", "NUMSTEPS", "100", "STEPSIZE", "0.05", "DAMPING", "0.05"], ["ACCEL", "\"U1\"", "FUNC", "\"THF\"", "SF", F(history)]),
        ]);
        return m;
    }

    private static void With(string sample, string file, StructuralModel model, Action<SolvedResults, string> check)
    {
        var folder = Path.Combine(Path.GetTempPath(), "cpm-steps-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            ZipFile.ExtractToDirectory(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples", sample), folder);
            // the pushover sample has its modes blanked, which a spectrum needs; the other one brings that run's own
            if (sample == "solved-pushover.zip") using (var zip = ZipFile.OpenRead(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples", Histories))) foreach (var e in zip.Entries.Where(e => e.Name.StartsWith("etabs.", StringComparison.Ordinal))) e.ExtractToFile(Path.Combine(folder, e.Name), true);
            // a sample without its run's log: these models of ETABS were run in N and mm
            var log = Path.ChangeExtension(Path.Combine(folder, file), ".LOG");
            if (!File.Exists(log)) File.WriteAllText(log, " UNITS (FORCE, LENGTH, TEMPERATURE, TIME)  = N, mm, C, sec\n");
            var results = Directory.CreateDirectory(Path.Combine(folder, "results")).FullName;
            var solved = SolvedResults.Early(Path.Combine(folder, file), results, model.LoadCases.Select(c => c.Name).ToList(), model.LoadCases.ToDictionary(c => c.Name, EarlyResults.LoadsOf), "kN", "m", out var why)
                ?? throw new Exception(why);
            solved.Give(model);
            check(solved, folder);
        }
        finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("results from the run's files: a spectrum, a time history and a pushover's steps are SAP2000's own numbers, joints and shells (RS2U, 2026-12-31)", () =>
            With(Histories, "sap2000.sdb", Model(4, 3), (solved, folder) =>
            {
                var heads = new Dictionary<string, string[]>(); var compared = new SortedDictionary<string, int>(StringComparer.Ordinal); var wrong = new List<string>();
                var made = new Dictionary<(string, string, double), Dictionary<string, Dictionary<string, double>>>();
                string[] id = ["Obj", "Elm", "PointElm"];
                foreach (var row in File.ReadLines(Path.Combine(folder, "sap2000 numbers.txt")).Select(l => l.Split('\t')))
                {
                    var (call, cells) = (row[0], row[1..]);
                    if (heads.TryAdd(call, cells)) { Check(solved.Take(call) is null, call + " is worked out"); continue; }
                    string At(string field) => cells[Array.IndexOf(heads[call], field)];
                    double Of(string field) => double.Parse(At(field), CultureInfo.InvariantCulture);
                    var (name, number) = (At("LoadCase"), Of("StepNum"));
                    var key = (call, name, Math.Round(number, 6));
                    if (!made.TryGetValue(key, out var rows))
                    {
                        rows = made[key] = [];
                        var many = solved.StepsShown(call, name);
                        var step = Enumerable.Range(0, Math.Max(many, 1)).First(s => many == 0 || Math.Abs(solved.StepName(name, s) - number) < 1e-6);
                        var r = many == 0 ? solved.Rows(call, name) : solved.Step(call, name, step + 1);
                        var texts = r.Texts.Where(t => id.Contains(t.Name)).OrderBy(t => Array.IndexOf(id, t.Name)).ToList();
                        for (var i = 0; i < texts[0].Values.Length; i++) rows.TryAdd(string.Join("|", texts.Select(t => t.Values[i])), r.Numbers.ToDictionary(n => n.Name, n => n.Values[i]));
                    }
                    var own = rows.GetValueOrDefault(string.Join("|", id.Where(heads[call].Contains).Select(At))) ?? throw new Exception($"{key}: no row for {string.Join(" ", cells.Take(3))}");
                    // an angle of two near equal values turns with their last digits, so the forces themselves are what is held against it
                    foreach (var field in heads[call].Where(f => f.Length is 2 or 3 && !id.Contains(f)))
                    {
                        compared[$"{call} {name}"] = compared.GetValueOrDefault($"{call} {name}") + 1;
                        if (Math.Abs(own[field] - Of(field)) > Near * Math.Max(Math.Abs(Of(field)), call == "JointDispl" ? 1e-3 : 1)) wrong.Add($"{key} {string.Join(" ", cells.Take(3))} {field}: {own[field]:G9}, SAP2000 {Of(field):G9}");
                    }
                }
                Check(wrong.Count == 0, $"{wrong.Count} differ: " + string.Join("; ", wrong.Take(5)));
                Check(compared.Count == 14 && compared.Values.All(c => c >= 100), "compared: " + string.Join(", ", compared.Select(c => $"{c.Key} {c.Value}")));
                Check(solved.KindOf("AreaJointForceShell", "LMH") is not null && solved.KindOf("JointReact", "LMH") is not null, "a history's joint forces of shells are made, their own masses' with them (RS8)");
                // springs under P-delta push sideways too, by the lean of what they hold: the last step's own numbers of SAP2000 26.3 (RS13, 2027-01-01; it was left to SAP2000 before)
                var ends = solved.StepsShown("JointReact", "PUSHX");
                Check(ends > 0, "a pushover's reactions with springs under P-delta are worked out");
                var last = solved.Step("JointReact", "PUSHX", ends); var joints = last.Texts.First(t => t.Name == "Elm").Values;
                foreach (var (joint, listed) in new[]
                {
                    ("J00", new[] { -3086.9227414603947, 0, -2921.181574931863, 0, -1281.700107819227, 0 }),
                    ("M11", [0.03351199680525738, 0.03351199680525738, 170.21700831917497, 0, 0, 0]),
                    ("M12", [0.04046345476317494, 0.027513184083852997, 134.66598144162472, 0, 0, 0]),
                    ("M22", [0.042143561063271086, 0.04214356106327104, 110.14257532123342, 0, 0, 0]),
                })
                    for (var k = 0; k < 6; k++)
                    {
                        var ours = last.Numbers.First(n => n.Name == (k < 3 ? "F" : "M") + (k % 3 + 1)).Values[Array.IndexOf(joints, joint)];
                        Check(Math.Abs(ours - listed[k]) < 1e-6 * Math.Max(1e-3, Math.Abs(listed[k])), $"{joint} {(k < 3 ? "F" : "M")}{k % 3 + 1} at the last step: {ours}, SAP2000 {listed[k]}");
                    }
            }));

        yield return ("results from the run's files: a pushover's and a history's step is the one that is picked, by SAP2000's own number for it (RS2U, 2027-01-02)", () =>
            With(Histories, "sap2000.sdb", Model(4, 3), (solved, folder) =>
            {
                var results = Path.Combine(folder, "results");
                System.Text.Json.Nodes.JsonArray Words(IEnumerable<string> of) => new(of.Select(c => (System.Text.Json.Nodes.JsonNode)c).ToArray());
                var names = Model(4, 3).LoadCases.Select(c => c.Name).ToList();
                foreach (var call in new[] { "JointDispl", "JointReact", "AreaForceShell" }) Check(solved.Take(call) is null, call + " is worked out");
                File.WriteAllText(Path.Combine(results, "index.json"), new System.Text.Json.Nodes.JsonObject { ["stamp"] = "S", ["cases"] = Words(names), ["calls"] = Words(solved.Calls), ["complete"] = true }.ToJsonString());
                solved.Save();
                foreach (var table in new[] { "Joint Displacements", "Joint Reactions", "Element Forces - Area Shells" })
                {
                    var steps = NumericResults.StepsIn(results, names, [table]);
                    Check(steps.Select(s => s.Key).Order().SequenceEqual(["LMH", "PUSHX"]), $"{table}: {steps.ToJsonString()[..Math.Min(200, steps.ToJsonString().Length)]}");
                    Check(steps["PUSHX"]!["by"]!.ToString() == "Step" && steps["PUSHX"]!["at"]![0]!.GetValue<double>() == 0 && steps["LMH"]!["by"]!.ToString() == "Time", $"{table}: what the steps are called");
                    foreach (var (c, by, at) in new[] { ("PUSHX", "Step", steps["PUSHX"]!["at"]!.AsArray().Select(v => v!.GetValue<double>()).ToList()), ("LMH", "Time", steps["LMH"]!["at"]!.AsArray().Select(v => v!.GetValue<double>()).ToList()) })
                        foreach (var n in new[] { at[0], at[1], at[^1] })
                        {
                            List<string> served = [], notes = [];
                            var name = $"{c} \u00B7 {by} {n.ToString("R", CultureInfo.InvariantCulture)}";
                            var t = NumericResults.Tables(results, "S", [table], [name], notes, served)![table]!;
                            var f = t["fields"]!.AsArray().Select(x => x!.ToString()).ToList(); var rows = t["rows"]!.AsArray();
                            Check(rows.Count > 0 && served.SequenceEqual([name]), $"{table} {name}: {rows.Count} rows, {string.Join(" ", notes)}");
                            Check(rows.All(r => double.Parse(r![f.IndexOf("StepNum")]!.ToString(), CultureInfo.InvariantCulture) == n && r[f.IndexOf("OutputCase")]!.ToString() == c), $"{table} {name}: {rows[0]!.ToJsonString()}");
                            Check(rows.Count == rows.Select(r => r!.ToJsonString()).Distinct().Count(), $"{table} {name}: each row once");
                        }
                }
                Check(NumericResults.OneMode("PUSHX \u00B7 Step 4000", names, results).Mode == 0, "a step there is none of is not another");
            }));

        yield return ("results from the run's files: the soil under the mesh's joints gives ETABS's own design reactions (RS1N, 2026-12-31)", () =>
            With("solved-states.zip", "states.EDB", Model(4, 3), (solved, _) =>
            {
                var r = solved.Rows(SolvedResults.Soil, "SDL");
                var whose = r.Texts.First(t => t.Name == "Elm").Values; var z = r.Numbers.First(n => n.Name == "F3").Values;
                Check(whose.Length == 44, $"{whose.Length} joints of the mesh stand on an area spring, ETABS lists 44");
                foreach (var (joint, own) in new[] { ("~277", 12.8829), ("~278", 25.8687), ("~279", 8.1068), ("~280", 14.2048), ("~281", 28.0609), ("~304", 14.9003), ("~320", 12.8829) })
                    Check(Math.Abs(z[Array.IndexOf(whose, joint)] - own) < 6e-5, $"{joint} FZ: {z[Array.IndexOf(whose, joint)]}, ETABS {own}");
            }));

        yield return ("results from the run's files: a mode's period stands in full, as ETABS writes it over the mode's view (RS1N, 2027-01-01)", () =>
            With("solved-pushover.zip", "etabs.EDB", Model(4, 3), (_, folder) =>
            {
                var own = CsiProMax.Assistant.Tools.EarlyTables.Periods(Path.Combine(folder, "etabs.EDB"), ["Dead", "Modal"])["Modal"]?.AsArray().Select(v => v!.GetValue<double>()).ToList() ?? [];
                Check(own.Count == 12 && Math.Abs(own[0] - 0.529349647881319) < 1e-10 && Math.Abs(own[1] - 0.43178681138747343) < 1e-10, $"{own.Count} modes, {string.Join(", ", own.Take(2))}");
            }));

        yield return ("results from the run's files: a spectrum's movements and reactions are ETABS's own numbers (RS1P, 2026-12-31)", () =>
            With("solved-pushover.zip", "etabs.EDB", Model(4, 3), (solved, _) =>
            {
                foreach (var (call, joint, own) in new[]
                {
                    ("JointDispl", "2", new[] { ("U1", 0.0022082900530587418), ("U2", 0.0027195985348007043), ("R3", 0.00045252436168997516) }),
                    ("JointReact", "1", new[] { ("F1", 107.63582509253571), ("F2", 15.017291125973284), ("F3", 111.5366363119248), ("M1", 30.75800081735223), ("M2", 43.04862960210811) }),
                })
                {
                    Check(solved.Take(call) is null, call + " is worked out");
                    var r = solved.Rows(call, "SPX"); var at = Array.IndexOf(r.Texts.First(t => t.Name == "Elm").Values, joint);
                    foreach (var (field, value) in own) Check(Math.Abs(r.Numbers.First(n => n.Name == field).Values[at] - value) < Near * value, $"{call} {joint} {field}: {r.Numbers.First(n => n.Name == field).Values[at]}, ETABS {value}");
                }
            }));
    }
}
