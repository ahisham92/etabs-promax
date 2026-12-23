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
static class SolvedResultsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static readonly string[] Cases = ["Dead", "Live", "PX", "Modal", "P-DELTA"];
    static readonly string[] Worked = ["Dead", "Live", "PX"];
    static readonly string[] Members = ["FrameForce", "FrameJointForce", "AreaForceShell", "AreaStressShell", "AreaStrainShell", "AreaJointForceShell"];
    static readonly string[] Calls = ["JointDispl", "JointReact", .. Members];

    /// <summary>The model's own two combinations, as its .e2k has them.</summary>
    static readonly CsiProMax.Model.LoadCombo[] Combinations =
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
    static void With(Action<string, ETABSv1.SolvedFake, ICsiLink> work, string sample = "m5")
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

    static NumericResults.Writer Writer(string folder) => new(Path.Combine(folder, "results"), "S", Cases, _ => { }) { YModel = Path.Combine(folder, "m5.EDB") };

    /// <summary>The largest difference of a load case's rows from ETABS's, each column against its largest value; angles left out.</summary>
    static double Worst(string folder, ETABSv1.SolvedFake fake, string call, string loadCase, out bool worked, string[]? cases = null)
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

    /// <summary>A load case's joint movements and reactions set to nothing in the program's own files.</summary>
    static void Quiet(string folder, string loadCase)
    {
        List<(string File, long From, long Length)> blocks;
        using (var y = EtabsY.EtabsResults.Open(Path.Combine(folder, "m5.EDB")))
            blocks = y.Case(loadCase).Segments.SelectMany(s => s.Value.Select(x => (y.BasePath + "." + s.Key.TrimStart('.'), x.Start, x.Length))).Where(x => File.Exists(x.Item1)).ToList();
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
            notes.Clear();
            var lin = NumericResults.Tables(results, "S", ["Element Forces - Area Shells"], ["LIN"], notes, null, Combos.Of(Combinations));
            Check(notes.Count == 1 && notes[0].Contains("not proven yet"), "the combination says it: " + string.Join("; ", notes));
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

        yield return ("results worked out at once: what cannot be worked out is still read from the program, and nothing else is (Ahmed 2026-12-23)", () => With((folder, fake, link) =>
        {
            var w = Writer(folder);
            w.Fast(link, Calls); w.Prove(link, true); w.Prove(link, false);
            fake.Asked.Clear();
            Check(w.Probe(link, Calls).SetEquals(Calls), "every call is by numbers");
            w.Finish(link, []);
            var asked = fake.Asked.SelectMany(a => a.Cases.Select(c => (a.Call, c))).ToHashSet();
            Check(asked.All(a => a.c is "P-DELTA" or "Modal"), "only the P-delta case and the modes are asked: " + string.Join(", ", asked));
            Check(asked.Contains(("FrameForce", "Modal")) && asked.Contains(("FrameForce", "P-DELTA")) && asked.Contains(("JointDispl", "P-DELTA")) && !asked.Contains(("JointDispl", "Modal")), string.Join(", ", asked));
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
                const run=new Function('replies',`let P={manifest:{deferred:['F']},tables:{}};const window={cpmLive:1};const norm=x=>x;const isShellTable=()=>false;let seen=[];
                const readDisplacements=()=>{},readForces=()=>{},readReactions=()=>{},readShells=()=>{},syncResults=()=>{},draw=()=>{},panes=[];let pointsDirty,colourDirty;const res={};
                const enginePost=()=>new Promise(r=>replies.push(r));${src}
                return {ask:laterAsk,reset:p=>{P=p;laterReset();},P:()=>P,later};`)(replies);
                (async()=>{
                 const wait=()=>new Promise(r=>setTimeout(r,5));
                 const pack=()=>({manifest:{deferred:['F']},tables:{}});
                 run.reset(pack());run.ask(['F'],'Dead');
                 replies.shift()({ok:true,tables:{F:{fields:['Elm','OutputCase','StepNum','P'],text:'B1\tDead\t0\t5'}},cases:['Dead'],notes:[],seconds:0});await wait();
                 run.ask(['F'],'C');
                 replies.shift()({ok:true,tables:{F:{fields:['Elm','OutputCase','P'],text:'B1\tC\t7'}},cases:['C'],notes:[],seconds:0});await wait();
                 console.log(JSON.stringify(run.P().tables.F.rows));
                 run.reset(pack());run.ask(['F'],'Dead');run.reset(pack());
                 replies.shift()({ok:true,tables:{F:{fields:['Elm','OutputCase','P'],text:'B1\tDead\t5'}},cases:['Dead'],notes:['not proven yet'],seconds:0});await wait();
                 console.log(JSON.stringify(run.P().tables));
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
                Check(said.Length == 2 && said[0].Trim() == """[["B1","Dead","0","5"],["B1","C","","7"]]""", "the combination's P is under P: " + said[0]);
                Check(said[1].Trim() == "{}", "an answer of before the newer results is left out: " + said[1]);
            }
            finally { File.Delete(file); }
        });

        yield return ("results worked out at once: the run shows them first, and the Engine says when they are not proven yet", () =>
        {
            var root = SourceText.Root();
            var run = File.ReadAllText(Path.Combine(root, "src/CsiProMax.Assistant/Tools/EngineRun.cs"));
            int fast = run.IndexOf("numeric.Fast(", StringComparison.Ordinal), story = run.IndexOf("Reading the story, modal and design results first", StringComparison.Ordinal), rest = run.IndexOf("numeric.Prove(window.Link, first: false)", StringComparison.Ordinal);
            Check(fast > 0 && fast < story && story < rest, "shown before the story tables are read, and all proven after them");
            var viewer = File.ReadAllText(Path.Combine(root, "src/CsiProMax.Viewer/viewer.html"));
            Check(viewer.Contains("laterUnproven(") && viewer.Contains("not proven yet"), "the view says it");
        });
    }
}

namespace ETABSv1
{
    public interface cSolvedSapModel { cSolvedResults Results { get; } cSolvedLoadCases LoadCases { get; } }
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
    public sealed class SolvedFake : cSolvedSapModel, cSolvedLoadCases, cSolvedStatic, cNumResultsSetup
    {
        private readonly Dictionary<string, (string[] Fields, List<string[]> Rows)> _tables = new(StringComparer.Ordinal);
        private readonly List<string> _selected = [];
        /// <summary>Each call made, with the load cases it was asked for and the object ("All", or one element).</summary>
        public List<(string Call, string[] Cases, string Name)> Asked = [];
        /// <summary>What an element's values are multiplied by, for a program that works it out otherwise.</summary>
        public Func<string, string, double> Changed = (_, _) => 1;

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
            Results = DispatchProxy.Create<cSolvedResults, Answers>();
            ((Answers)(object)Results).Of = this;
        }

        public cSolvedSapModel Model => this;
        public cSolvedResults Results { get; }
        public cSolvedLoadCases LoadCases => this;
        public cSolvedStatic StaticLinear => this;

        public static double Number(string s) => double.Parse(s, System.Globalization.CultureInfo.InvariantCulture);

        public int GetLoads(string Name, ref int NumberLoads, ref string[] LoadType, ref string[] LoadName, ref double[] SF)
        {
            if (Name is "Modal" or "MODAL" or "P-DELTA") return 1;
            NumberLoads = 1; LoadType = ["Load"]; LoadName = [Name]; SF = [Factor(Name, "")];
            return 0;
        }

        public int DeselectAllCasesAndCombosForOutput() { _selected.Clear(); return 0; }
        public int SetCaseSelectedForOutput(string name, bool selected) { _selected.Add(name); return 0; }
        public int SetComboSelectedForOutput(string name, bool selected) { _selected.Add(name); return 0; }
        public int SetOptionMultiStepStatic(int value) => 0;

        /// <summary>The rows of some load cases (changed as asked), with their fields' names.</summary>
        public (string[] Fields, List<string[]> Rows) Rows(string call, IReadOnlyList<string> cases, string element = "All")
        {
            var (fields, rows) = _tables[call];
            int lc = Array.IndexOf(fields, "LoadCase"), elm = Array.IndexOf(fields, "Elm"), values = Array.IndexOf(fields, "StepNum") + 1;
            return (fields, rows.Where(r => cases.Contains(r[lc]) && (element == "All" || r[elm] == element || r[0] == element)).Select(r =>
            {
                var by = Changed(call, r[elm]);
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
                var (fields, rows) = Of.Rows(method.Name, Of._selected, (string)args[0]!);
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
