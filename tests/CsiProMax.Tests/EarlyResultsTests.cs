using System.Text;
using System.Text.Json.Nodes;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;

/// <summary>
/// The results shown while the program is still busy after its analysis (EarlyResults), and the elements that are not worked
/// out read from the program on their own (Ahmed 2026-12-30: "check things for remaining results"), on the
/// same small models as the other worked out results.
/// </summary>
static partial class SolvedResultsTests
{
    /// <summary>The program with the objects selected in it, so that a call for the selection gives theirs.</summary>
    sealed class Picking(ICsiLink inner, ETABSv1.SolvedFake fake) : TesterBugTests.Forward(inner)
    {
        public int Picks;
        public override ModelInfo Info() => new("m5.EDB", "23.2.0", "kN", "m", "C", true);
        public override void ClearSelection() => fake.Picked.Clear();
        public override void Select(string kind, string name) { Picks++; fake.Picked.Add(name); }
    }

    /// <summary>The small model's load cases as the Engine's model has them.</summary>
    static CsiProMax.Model.StructuralModel OwnModel(string[] cases)
    {
        var m = new CsiProMax.Model.StructuralModel();
        m.Units.Force = "KN"; m.Units.Length = "M";
        foreach (var c in cases)
            m.LoadCases.Add(new() { Name = c, Lines = c.ToUpperInvariant() switch
            {
                "MODAL" => [["TYPE", "\"Modal - Eigen\""]],
                "P-DELTA" => [["TYPE", "\"Nonlinear Static\""], ["LOADPAT", "\"Dead\"", "SF", "1"]],
                _ => [["TYPE", "\"Linear Static\""], ["LOADPAT", $"\"{c}\"", "SF", "1"]],
            } });
        return m;
    }

    /// <summary>Gives elements an end release (a frame) or an edge release (a shell) in the analysis model's own file.</summary>
    static void Release(string y, params string[] names)
    {
        var b = File.ReadAllBytes(y);
        byte[] body = [0xE1, 0xAB, 0, 0, 1, 0, 0, 0];
        foreach (var name in names)
        {
            var record = Encoding.Unicode.GetBytes(name);
            var of = BitConverter.GetBytes(name.Length).Concat(record).ToArray();
            var done = false;
            for (var at = 0; !done && (at = b.AsSpan(at).IndexOf(of) is var i && i >= 0 ? at + i : -1) >= 0; at++)
            {
                var q = at + of.Length;
                var r = b.AsSpan(q, Math.Min(400, b.Length - q)).IndexOf(body);
                if (at < 24 || BitConverter.ToInt32(b, at - 24) is not (0x1B59 or 0x1B60) || r < 0 || BitConverter.ToInt32(b, q + r + 8) is not (6 or 16) || BitConverter.ToInt32(b, q + r + 12) != 333) continue;
                BitConverter.GetBytes(334).CopyTo(b, q + r + 12);
                done = true;
            }
            Check(done, "the record of " + name + " is in the file");
        }
        File.WriteAllBytes(y, b);
    }

    /// <summary>The building's tables made from a model's files, set against ETABS's own; how many values were compared.</summary>
    static string StoryTables(string edb, string[] cases, (string, double)[] stories, Dictionary<string, string[]> own, char between, bool masses, params (string Case, double By)[] sums)
    {
        static double N(string v) => v.Length == 0 ? 0 : double.Parse(v, System.Globalization.CultureInfo.InvariantCulture);
        var made = EarlyTables.Make(edb, CsiProgram.Etabs, cases, 0.001, 0.001, stories, null, new Dictionary<string, Combos.Def> { ["LIN"] = new("LIN", "Linear Add", sums.Select(x => (x.Case, false, x.By)).ToList()) }).ToDictionary(t => t.Name, t => t.Data);
        var said = new List<string>();
        foreach (var name in new[] { "Base Reactions", "Modal Periods And Frequencies", "Modal Participating Mass Ratios", "Story Drifts", "Story Max Over Avg Drifts" })
        {
            if (name == "Modal Participating Mass Ratios" && !masses) continue;
            var fields = own[name][0].Split(between).Select(f => f is "Max Drift" or "Avg Drift" ? f : f.Replace(" ", "")).ToArray();
            var rows = own[name].Skip(1).Select(l => l.Split(between)).Where(r => r[Array.FindIndex(fields, f => f is "OutputCase" or "Case")] is var c && (cases.Contains(c) || c == "LIN" && name.StartsWith("Story", StringComparison.Ordinal))).ToList();
            if (!made.TryGetValue(name, out var t)) { Check(rows.Count == 0, $"{name} was not made"); continue; }
            var mine = t.Fields.ToList();
            string Key(IReadOnlyList<string> f, string[] r) => string.Join("|", new[] { "Story", "OutputCase", "Case", "StepType", "StepNumber", "Mode", "Direction" }.Select(k => f.ToList().IndexOf(k) is var i && i >= 0 ? r[i] : ""));
            var by = t.Rows.ToDictionary(r => Key(mine, r));
            var values = 0;
            foreach (var r in rows)
            {
                var key = Key(fields, r);
                if (!by.Remove(key, out var m))
                {
                    // a drift of nothing but rounding: ETABS lists some of them as 0
                    Check(name.StartsWith("Story", StringComparison.Ordinal) && N(r[Array.FindIndex(fields, f => f is "Drift" or "Max Drift")]) == 0, $"{name}: {key} was not made; there are {string.Join(" ", by.Keys.Take(6))}");
                    continue;
                }
                for (var i = 0; i < fields.Length; i++)
                {
                    var at = mine.IndexOf(fields[i]);
                    if (at < 0 || fields[i] is "Label" || Key(fields, r).Split('|').Contains(r[i]) || fields[i] is "CaseType") { if (fields[i] == "CaseType") Check(m[at] == r[i], $"{name} {key}: {m[at]}, ETABS gave {r[i]}"); continue; }
                    // the joint of the largest drift is one of several alike in a model like these
                    if (name == "Story Drifts" && fields[i] is "X" or "Y" && name == "Story Drifts") continue;
                    // over an average of nothing but rounding the ratio is a number of no meaning (2E+13), left empty here
                    if (fields[i] == "Ratio" && m[at].Length == 0) { Check(N(r[i]) > 1e6, $"{name} {key}: no ratio, ETABS gave {r[i]}"); continue; }
                    var most = fields[i] is "Max Drift" or "Avg Drift" ? 1.01e-6 : fields[i] == "Ratio" ? 2e-3 * N(r[i]) : fields[i] == "Eigenvalue" ? 1e-6 * N(r[i]) : fields[i] == "Drift" ? 1.01e-6 : 1.01e-4;
                    Check(Math.Abs(N(m[at]) - N(r[i])) <= most || Math.Abs(N(m[at]) - N(r[i])) <= 1.1e-3 && fields[i] is "Period" or "Frequency", $"{name} {key}: {fields[i]} {m[at]}, ETABS gave {r[i]}");
                    values++;
                }
            }
            Check(by.Count == 0, $"{name}: {by.Count} rows ETABS does not list: {string.Join("\n", by.Take(60).Select(r => r.Key + " " + string.Join(" ", r.Value)))}");
            said.Add($"{name} {rows.Count} rows, {values} values" + (by.Count > 0 ? $" ({by.Count} more of 1e-6)" : ""));
        }
        return string.Join("; ", said);
    }

    public static IEnumerable<(string, Action)> Early()
    {
        foreach (var (sample, program, cases) in new[] { ("m5", CsiProgram.Etabs, new[] { "Dead", "Live", "PX", "Modal" }), ("s5", CsiProgram.Sap2000, new[] { "DEAD", "LIVE", "PX", "MODAL" }) })
            yield return ($"results before the program answers: every joint, frame and shell row made from the files alone is {program.Name}'s own, name by name and station by station (Ahmed 2026-12-30)", () => With((folder, fake, _) =>
            {
                var early = Path.Combine(folder, "early");
                var calls = EarlyResults.Make(Path.Combine(folder, sample + ".EDB"), early, program, OwnModel(cases), "S", out var why);
                Check(calls is not null && calls.Order().SequenceEqual(Calls.Order()), $"every call is ready: {string.Join(", ", calls ?? [])} {why}");
                var results = EarlyResults.Results(early);
                foreach (var call in Calls.Where(fake.Has))
                    foreach (var c in cases)
                    {
                        if (c.Equals("Modal", StringComparison.OrdinalIgnoreCase)) continue; // the program's API gives the first mode only
                        var mine = NumericResults.Load(results, call, Array.IndexOf(cases, c));
                        var (fields, rows) = fake.Rows(call, [c]);
                        Check(mine.Rows == rows.Count && rows.Count > 0, $"{call} {c}: {mine.Rows} rows, {program.Name} gave {rows.Count}");
                        foreach (var (name, v) in mine.Texts.Where(t => t.Name is "Obj" or "Elm" or "PointElm"))
                            for (var i = 0; i < rows.Count; i++) Check(v[i] == rows[i][Array.IndexOf(fields, name)].Trim(), $"{call} {c} row {i + 1}: {name} {v[i]}, {program.Name} gave {rows[i][Array.IndexOf(fields, name)]}");
                        foreach (var (name, v) in mine.Numbers.Where(n => !n.Name.Contains("Angle")))
                        {
                            var k = Array.IndexOf(fields, name);
                            var theirs = rows.Select(r => ETABSv1.SolvedFake.Number(r[k]) / (call == "AreaStrainShell" ? 1000 : 1)).ToArray();
                            var big = Math.Max(theirs.Max(Math.Abs), 1e-3);
                            for (var i = 0; i < v.Length; i++) Check(Math.Abs(v[i] - theirs[i]) <= 1e-6 * big, $"{call} {c} row {i + 1}: {name} {v[i]}, {program.Name} gave {theirs[i]}");
                        }
                    }
                var notes = new List<string>();
                var table = NumericResults.Tables(results, "S", ["Joint Displacements"], [cases[0], cases[3]], notes, text: true, reading: true);
                Check(table?["Joint Displacements"] is not null && notes.Count == 2 && notes.All(n => n.Contains("not proven yet")), "shown, and said to be not proven yet: " + string.Join("; ", notes));
            }, sample));

        yield return ("results before the program answers: the base reactions, periods and story drifts made from the files are ETABS's own tables' (Ahmed 2026-12-30)", () => With((folder, fake, _) =>
        {
            var tables = File.ReadAllText(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples/story-tables-m5.txt")).Replace("\r", "").Split("== ", StringSplitOptions.RemoveEmptyEntries).Select(p => p.TrimEnd('\n').Split('\n')).ToDictionary(l => l[0], l => l[1..]);
            StoryTables(Path.Combine(folder, "m5.EDB"), ["Dead", "Live", "PX", "Modal"], [("Story2", 6), ("Story1", 3), ("Base", 0)], tables, '\t', masses: false, ("Dead", 1.2), ("Live", 1.6), ("PX", 1));
            // The large building's leaning braces (2026-12-31): no joint straight below in the next story, so the drift is against the brace's
            // own lower end, and the movement is that over one story's height. A joint no column, brace or wall comes up to has none, nor a wall's that passes a story.
            using (var y = YJointResults.Open(Path.Combine(folder, "m5.EDB"), out string? _)!)
            {
                var real = y.Joints.Where(j => !j.Name.StartsWith('~')).ToList();
                var top = real.First(j => Math.Abs(j.Z - 6000) < 1); var low = real.First(j => Math.Abs(j.Z) < 1 && Math.Abs(j.X - top.X) + Math.Abs(j.Y - top.Y) > 1000); var wall = real.Last(j => Math.Abs(j.Z - 6000) < 1);
                Check(top.Name != wall.Name, "two joints");
                (double, double, double) M(CsiProMax.ProgramFiles.RunJoint j) => (j.X / 1000, j.Y / 1000, j.Z / 1000);
                (string, double)[] levels = [("Top", 6), ("Between", 4.5), ("Base", 0)];
                var leans = EarlyTables.Make(Path.Combine(folder, "m5.EDB"), CsiProgram.Etabs, ["PX"], 0.001, 0.001, levels, uprights: [new(M(top), M(low)), new(M(wall), null)]);
                var u = y.GetDisplacements(y.Case("PX")!, 0)!;
                double Num(string v) => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture);
                var drift = leans.First(t => t.Name == "Story Drifts").Data.Rows.Single(r => r[5] == "X");
                var most = leans.First(t => t.Name == "Story Max Over Avg Drifts").Data.Rows.Single(r => r[5] == "X");
                var of = Math.Abs(u[top.Index][0] - u[low.Index][0]) / 6000;
                Check(drift[0] == "Top" && Math.Abs(Num(drift[6]) - of) < 1.1e-6 && Math.Abs(Num(most[6]) - of * 1.5) < 1.1e-6 && of > 1e-5, $"{string.Join(" ", drift)} / {string.Join(" ", most)} for {of}");
                Check(leans.All(t => !t.Name.StartsWith("Story") || t.Data.Rows.All(r => r[0] == "Top")), "nothing at the level without joints");
                // A wall's top whose base joint stands 0.4 mm aside has another label there, and ETABS lists no drift of it (the large building's Run, 2026-12-31).
                var over = real.First(j => Math.Abs(j.Z - 6000) < 1 && j.X > 1 && j.Y > 1);
                (string, double)[] whole = [("Top", 6), ("Base", 0)];
                int Of(string folder) => EarlyTables.Make(Path.Combine(folder, "m5.EDB"), CsiProgram.Etabs, ["PX"], 0.001, 0.001, whole, uprights: [new(M(over), null)]).Count(t => t.Name == "Story Drifts");
                Check(Of(folder) == 1, "a wall's top with the joint straight below");
                var aside = Path.Combine(folder, "aside"); Directory.CreateDirectory(aside);
                foreach (var f in Directory.GetFiles(folder, "m5.*")) File.Copy(f, Path.Combine(aside, Path.GetFileName(f)));
                var under = real.First(j => Math.Abs(j.Z) < 1 && Math.Abs(j.X - over.X) + Math.Abs(j.Y - over.Y) < 1e-6);
                var moved = 0;
                foreach (var f in Directory.GetFiles(aside, "m5.*"))
                {
                    var bytes = File.ReadAllBytes(f);
                    byte[] was = [.. BitConverter.GetBytes(under.X), .. BitConverter.GetBytes(under.Y), .. BitConverter.GetBytes(under.Z)];
                    for (var i = bytes.AsSpan().IndexOf(was); i >= 0; i = -1) { BitConverter.GetBytes(under.X + 0.4).CopyTo(bytes, i); moved++; File.WriteAllBytes(f, bytes); }
                }
                Check(moved > 0, "the joint is in the files");
                Check(Of(aside) == 0, "and none with one 0.4 mm aside");
            }
            // A base that is not at 0 (the large building's is at -10.35): ETABS takes the moments about it, and says its level.
            IReadOnlyList<string[]> Base(double z) => EarlyTables.Make(Path.Combine(folder, "m5.EDB"), CsiProgram.Etabs, ["PX", "Modal"], 0.001, 0.001, [("Base", z)], ritz: new HashSet<string> { "Modal" }).First(t => t.Name == "Base Reactions").Data.Rows;
            static double V(string v) => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture);
            foreach (var (at, low) in Base(0).Zip(Base(-10)))
                Check(Math.Abs(V(low[7]) - (V(at[7]) - 10 * V(at[5]))) < 2e-3 && Math.Abs(V(low[8]) - (V(at[8]) + 10 * V(at[4]))) < 2e-3 && low[9] == at[9] && low[12] == "-10" && low[1] == (low[0] == "Modal" ? "LinModRitz" : "LinStatic"), string.Join(" ", at) + " / " + string.Join(" ", low));
        }));

        yield return ("results before the program answers: the same tables of every small model we have ETABS's files and tables of (CPM_STORY_CAPTURE)", () =>
        {
            if (Environment.GetEnvironmentVariable("CPM_STORY_CAPTURE") is not { Length: > 0 } root) return;
            foreach (var folder in Directory.GetDirectories(root).Where(d => Directory.Exists(Path.Combine(d, "tables"))))
            {
                var tables = Directory.GetFiles(Path.Combine(folder, "tables"), "*.csv").ToDictionary(f => Path.GetFileNameWithoutExtension(f), File.ReadAllLines);
                Console.WriteLine("      " + Path.GetFileName(folder) + ": " + StoryTables(Path.Combine(folder, Path.GetFileName(folder) + ".EDB"), ["Dead", "Live", "PX", "Modal"], [("Story2", 6), ("Story1", 3), ("Base", 0)], tables, ',', masses: true, File.ReadLines(Path.Combine(folder, Path.GetFileName(folder) + ".e2k"))
                    .Select(l => System.Text.RegularExpressions.Regex.Match(l, "COMBO \"LIN\"  LOADCASE \"([^\"]+)\"  SF ([-.0-9E]+)")).Where(m => m.Success).Select(m => (m.Groups[1].Value, double.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture))).ToArray()));
            }
        });

        yield return ("results before the program answers: a design's own combinations are left out until it has set them (RM2, 2026-12-31)", () =>
        {
            var m = OwnModel(["Dead", "Live"]);
            CsiProMax.Model.LoadCombo C(string name, params (string Kind, string Of)[] parts) => new() { Name = name, Lines = [["TYPE", "\"Linear Add\""], .. parts.Select(p => new List<string> { p.Kind, "\"" + p.Of + "\"", "SF", "1" })] };
            m.Combos.AddRange([C("DSTL1", ("LOADCASE", "Dead")), C("OWN", ("LOADCASE", "Live")), C("BOTH", ("LOADCOMBO", "DSTL1"), ("LOADCASE", "Live")), C("DCon2", ("LOADCASE", "Live"))]);
            m.Combos[^1].Auto = true;
            (m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))["Combination Definitions"] = [new() { ["ComboName"] = "DSTL1", ["AutoDesign"] = "Yes" }, new() { ["ComboName"] = "OWN", ["AutoDesign"] = "No" }];
            Check(EarlyResults.Automatic(m).Order().SequenceEqual(["BOTH", "DCon2", "DSTL1"]), string.Join(" ", EarlyResults.Automatic(m)));
            string Listed(bool designing) => string.Join(" ", EarlyResults.Pack(new OfflineEtabs(m), CsiProgram.Etabs, [], null, "M", null, designing)["model"]!["combinations"]!.AsArray().Select(c => c!.ToString()));
            Check(Listed(true) == "OWN" && Listed(false).Split(' ').Length == m.Combos.Count, $"with a design: {Listed(true)}; without: {Listed(false)}");
        });

        yield return ("results before the program answers: shown once its .LOG says the analysis is complete and its files are whole, with the program free to replace them (Ahmed 2026-12-30)", () => With((folder, fake, _) =>
        {
            const string copy = "m5";
            var was = EarlyResults.Every;
            EarlyResults.Every = TimeSpan.FromMilliseconds(20);
            var model = new OfflineEtabs(OwnModel(["Dead", "Live", "PX", "Modal"]));
            try
            {
                var started = DateTime.UtcNow.AddSeconds(-1);
                var complete = false;
                JsonObject? pack = null; string? said = null;
                using var ready = new ManualResetEventSlim();
                using (var early = new EarlyResults(() => Volatile.Read(ref complete), started, model, CsiProgram.Etabs, folder, copy, "S", "M", null, p => { pack = p; ready.Set(); }, w => said = w))
                {
                    Volatile.Write(ref complete, true);
                    Check(!ready.Wait(300), "the files of an earlier analysis are not shown");
                    foreach (var f in Directory.GetFiles(folder, "m5.*")) File.SetLastWriteTimeUtc(f, DateTime.UtcNow);
                    Check(ready.Wait(20_000), "shown once they are this analysis's: " + said);
                }
                Check(pack!["manifest"]!["deferred"]!.AsArray().Count == EarlyResults.Names[CsiProgram.Etabs.Key].Length, "every joint, frame and shell table is named: " + pack["manifest"]!["deferred"]!.ToJsonString());
                Check(pack["manifest"]!["program"]!.GetValue<string>() == "ETABS" && pack["manifest"]!["model_stamp"]!.GetValue<string>() == "M", "for the program and the model that ran");
                // the program writes its own small files again and the shown ones stay as they were
                File.WriteAllBytes(Path.Combine(folder, "m5.Y_"), [0]);
                Check(NumericResults.Load(EarlyResults.Results(EarlyResults.Folder(folder, copy)), "FrameForce", 0).Rows > 0, "still shown");
                EarlyResults.Remove(EarlyResults.Folder(folder, copy));
                Check(!Directory.Exists(EarlyResults.Folder(folder, copy)), "taken away");
                // nothing usable: said in words, and nothing is shown
                pack = null;
                File.SetLastWriteTimeUtc(Path.Combine(folder, "m5.Y_"), DateTime.UtcNow);
                using (var early = new EarlyResults(() => true, started, model, CsiProgram.Etabs, folder, copy, "S", "M", null, p => pack = p, w => said = w)) Thread.Sleep(300);
                Check(pack is null && said is { Length: > 0 }, "trouble is said, and the results come the usual way: " + said);
            }
            finally { EarlyResults.Every = was; }
        }));

        yield return ("elements that are not worked out: only they are read from the program, selected in one call, and every other one is worked out (Ahmed 2026-12-30)", () => With((folder, fake, _) =>
        {
            Release(Path.Combine(folder, "m5.Y_"), "9", "5-3", "2-1");
            // the program works those three out another way: its rows must be the ones shown
            fake.Changed = (call, e) => call.StartsWith("Frame") && e is "9" or "5-3" || call.StartsWith("Area") && e == "2-1" ? 1.5 : 1;
            var link = new Picking(new WrappedApi(new MemoryEtabs(), new EtabsApi(fake.Model, typeof(ETABSv1.cSolvedSapModel))), fake);
            var w = Writer(folder);
            var served = w.Fast(link, Calls);
            Check(served.Order().SequenceEqual(Calls.Order()), "every call is ready: " + string.Join("; ", w.SolvedNotes));
            var results = Path.Combine(folder, "results");
            var notes = new List<string>();
            var soon = NumericResults.Tables(results, "S", ["Element Forces - Area Shells"], ["Live"], notes)!["Element Forces - Area Shells"]!["rows"]!.AsArray();
            var one = fake.Rows("AreaForceShell", ["Live"], "2-1").Rows.Count;
            Check(soon.Count == 200 - one && notes.Any(n => n.Contains("1 elements are not in it")), $"left out and said until they are read: {soon.Count} rows; {string.Join("; ", notes)}");
            w.Prove(link, first: true); w.Prove(link, first: false);
            Check(w.Solved!.Calls.Order().SequenceEqual(Calls.Order()), "every call stays worked out: " + string.Join("; ", w.SolvedNotes));
            Check(link.Picks == 3, $"each object is selected once: {link.Picks}");
            Check(fake.Asked.Where(a => a.Name == "").All(a => a.Cases.Length == 3) && fake.Asked.Count(a => a.Name == "") == Members.Length, "one call for the selection a table, for every load case");
            foreach (var call in Members)
                foreach (var c in Worked)
                {
                    var off = Worst(folder, fake, call, c, out var worked);
                    Check(off <= 1e-6, $"{call} {c}: {off} ({(worked ? "worked out" : "read")})");
                }
            notes.Clear();
            NumericResults.Tables(results, "S", ["Element Forces - Area Shells"], ["Live"], notes);
            Check(notes.Count == 0, "nothing left to say: " + string.Join("; ", notes));
            // kept with the results: opened again they are the same
            Check(Worst(folder, fake, "FrameForce", "Live", out var again) <= 1e-6 && again, "worked out when it is opened again");
        }));

        // One-check models O1 and design-engine-8 (2026-12-31): the modes were shown without a joist's and a coupled section's rows.
        yield return ("elements that are not worked out: their modes are read from the program last, one element at a time, every mode", () => With((folder, fake, _) =>
        {
            Release(Path.Combine(folder, "s5.Y_"), "9-1");
            fake.Changed = (call, e) => call.StartsWith("Frame") && e == "9-1" ? 1.5 : 1;
            var link = new Picking(new WrappedApi(new MemoryEtabs(), new EtabsApi(fake.Model, typeof(ETABSv1.cSolvedSapModel))), fake);
            string[] cases = ["DEAD", "LIVE", "PX", "TEMP", "MODAL", "P-DELTA"];
            string[] calls = ["JointDispl", "FrameForce", "FrameJointForce"];
            var results = Path.Combine(folder, "results");
            var w = new NumericResults.Writer(results, "S", cases, _ => { }) { YModel = Path.Combine(folder, "s5.sdb") };
            w.Fast(link, calls); w.Prove(link, true); w.Prove(link, false); w.Probe(link, calls); w.Finish(link, []);
            var at = Array.IndexOf(cases, "MODAL");
            foreach (var call in calls[1..])
            {
                var before = NumericResults.Load(results, call, at);
                Check(before.Rows == fake.Rows(call, ["MODAL"]).Rows.Count - fake.Rows(call, ["MODAL"], "9-1").Rows.Count && w.Solved!.Unproven(call, "MODAL")!.Contains("1 elements are not in it"), $"{call}: left out and said: {before.Rows}");
            }
            var said = w.ProveModes(link);
            Check(said.Count(l => l.Contains("1 elements") && l.EndsWith("every mode.")) == 2, string.Join("; ", said));
            foreach (var call in calls[1..])
            {
                var all = NumericResults.Load(results, call, at);
                var (fields, rows) = fake.Rows(call, ["MODAL"]);
                Check(all.Rows == rows.Count && w.Solved!.Unproven(call, "MODAL") is null, $"{call}: {all.Rows} rows, {rows.Count} of the program's; {w.Solved!.Unproven(call, "MODAL")}");
                foreach (var (name, v) in all.Numbers) // the element's own are 1.5 times what would be worked out
                {
                    var own = rows.Select(r => ETABSv1.SolvedFake.Number(r[Array.IndexOf(fields, name)])).ToList();
                    var big = Math.Max(own.Max(Math.Abs), 1e-9);
                    for (var i = 0; i < own.Count; i++) Check(Math.Abs(v[i] - own[i]) <= 1e-6 * big, $"{call} row {i + 1}, {name}: {v[i]} for {own[i]}");
                }
                // one mode picked by its name has them too
                var second = w.Solved!.Mode(call, "MODAL", 2);
                var step = all.Numbers.First(n => n.Name == "StepNum").Values;
                var of = Enumerable.Range(0, all.Rows).Where(i => step[i] == 2).ToList();
                Check(second.Rows == of.Count && second.Numbers.All(n => of.Select((r, i) => Math.Abs(n.Values[i] - all.Numbers.First(x => x.Name == n.Name).Values[r])).Max() == 0), $"{call}: mode 2 alone, {second.Rows} rows for {of.Count}");
            }
        }, "s5"));

        yield return ("drifts of a load case of several steps, and of every kind of combination with one: each step's own, the largest and the smallest (Ahmed 2026-12-30)", () => With((folder, fake, plain) =>
        {
            // The modes taken as the steps of a static load case: ETABS's own drifts of each mode say what the largest must be.
            var y = Path.Combine(folder, "m5.Y");
            long at;
            using (var r = CsiProMax.ProgramFiles.RunResults.Open(Path.Combine(folder, "m5.EDB"))) at = r.Case("Modal").RecordOffset + 260;
            using (var f = File.OpenWrite(y)) { f.Position = at; f.Write(BitConverter.GetBytes(518)); }
            var w = Writer(folder);
            w.Fast(plain, Calls); w.Prove(plain, true); w.Prove(plain, false); w.Probe(plain, Calls); w.Finish(plain, []);
            var results = Path.Combine(folder, "results");
            static CsiProMax.Model.LoadCombo Of(string name, string type, params (string Case, string SF)[] parts) => new() { Name = name, Lines = [["TYPE", $"\"{type}\""], .. parts.Select(p => new List<string> { "LOADCASE", $"\"{p.Case}\"", "SF", p.SF })] };
            var defs = Combos.Of([Of("LIN", "Linear Add", ("Modal", "1")), Of("TWO", "Linear Add", ("Modal", "2"), ("Dead", "0")), Of("ENV", "Envelope", ("Modal", "1")), Of("ABS", "Absolute Add", ("Modal", "-1")), Of("SRSS", "SRSS", ("Modal", "1")), Of("RANGE", "Range Add", ("Modal", "1")), Of("DEAD", "Linear Add", ("Dead", "1"))]);
            var link = new JointTablesLink(plain) { Silent = c => c == "Modal" };
            var content = new JsonObject { ["manifest"] = new JsonObject { ["left_out_for_time"] = new JsonArray("Joint Drifts") }, ["tables"] = new JsonObject() };
            var lines = JointTables.Make(link, content, results, Calls.ToHashSet()); // no combination is set against the program here: it knows no steps
            var all = link.All("Joint Drifts");
            int F(string n) => all.Fields.ToList().IndexOf(n);
            double N(string v) => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture);
            var most = all.Rows.Where(r => r[F("OutputCase")] == "Modal").GroupBy(r => r[F("UniqueName")]).ToDictionary(g => g.Key, g => (X: g.Max(r => N(r[F("DriftX")])), Y: g.Max(r => N(r[F("DriftY")]))));
            Check(most.Count > 0, "the program's own drifts of the modes are there");
            foreach (var c in new[] { "Modal", "LIN", "TWO", "ENV", "ABS", "SRSS" })
            {
                var notes = new List<string>(); var served = new List<string>();
                var t = NumericResults.Tables(results, "S", ["Joint Drifts"], [c], notes, served, defs)!["Joint Drifts"]!;
                Check(served.SequenceEqual([c]) && notes.Count == 1 && notes[0].Contains("not proven"), $"{c}: {string.Join(" / ", notes)} {string.Join(" / ", lines)}");
                var rows = t["rows"]!.AsArray().Select(r => r!.AsArray().Select(v => v!.ToString()).ToArray()).GroupBy(r => r[2]).ToDictionary(g => g.Key, g => g.ToList());
                Check(rows.Count == most.Count && rows.Values.All(r => r.Count == 2 && r[0][4] == "Max" && r[1][4] == "Min"), $"{c}: a largest and a smallest for each of {most.Count} joints");
                foreach (var (joint, m) in most)
                {
                    var by = c == "TWO" ? 2 : 1;
                    var (x, z) = (rows[joint].Max(r => N(r[8])) / by, rows[joint].Max(r => N(r[9])) / by);
                    Check(Math.Abs(x - m.X) <= 0.51e-6 && Math.Abs(z - m.Y) <= 0.51e-6, $"{c} joint {joint}: {x} and {z}, ETABS's largest are {m.X} and {m.Y}");
                }
            }
        }));

        yield return ("elements that are not worked out: when the program does not give them, the whole table is read from it as before (Ahmed 2026-12-30)", () => With((folder, fake, link) =>
        {
            Release(Path.Combine(folder, "m5.Y_"), "9");
            var w = Writer(folder); // this program gives nothing for a selection
            w.Fast(link, Calls); w.Prove(link, first: true); w.Prove(link, first: false);
            Check(!w.Solved!.Calls.Contains("FrameForce") && !w.Solved.Calls.Contains("FrameJointForce") && w.Solved.Calls.Contains("AreaForceShell"), "the frames' come from the program: " + string.Join("; ", w.SolvedNotes));
            var calls = w.Probe(link, Calls);
            w.Finish(link, []);
            Check(calls.Contains("FrameForce") && Worst(folder, fake, "FrameForce", "PX", out var worked) == 0 && !worked, "and are there");
        }));
    }
}
