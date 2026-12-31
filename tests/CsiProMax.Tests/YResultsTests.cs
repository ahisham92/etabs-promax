using System.IO.Compression;
using CsiProMax.ProgramFiles;

/// <summary>
/// A run's results read straight from the files beside the model (RunResults, our own reader, which took the place of
/// Structa's: Ahmed 2026-12-31 "Replace it with our own reader").
/// </summary>
static class YResultsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("results reader: a model with no results says so plainly, and names the missing file", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-y-" + Guid.NewGuid().ToString("N")[..8]);
            Directory.CreateDirectory(folder);
            try
            {
                var edb = Path.Combine(folder, "Tower.EDB");
                File.WriteAllBytes(edb, new byte[16]);
                try { RunResults.Open(edb); throw new Exception("opened a model with no .Y file"); }
                catch (FileNotFoundException e) { Check(e.FileName!.EndsWith("Tower.Y", StringComparison.Ordinal) && e.Message.Contains("Run the analysis"), e.Message); }
                File.WriteAllBytes(Path.Combine(folder, "Tower.Y"), new byte[16]);
                try { RunResults.Open(edb); throw new Exception("opened a model with no .Y_ file"); }
                catch (FileNotFoundException e) { Check(e.FileName!.EndsWith("Tower.Y_", StringComparison.Ordinal), e.Message); }
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });

        yield return ("results reader: the links' forces, joint forces and deformations of the linear cases and modes are ETABS's own tables (run RS1, 2026-12-31)", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-links-" + Guid.NewGuid().ToString("N")[..8]);
            try
            {
                ZipFile.ExtractToDirectory(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples/solved-links.zip"), folder);
                using (var run = RunResults.Open(Path.Combine(folder, "links.EDB")))
                    Check(run.Case("PUSHX") is { After: "GRAV", Kind: RunCaseKind.NonlinearStatic } && run.Case("NDH")?.After == "GRAV" && run.Case("GRAV")?.After == "", "a case that goes on from another is found by its own name");
                string[] cases = ["Dead", "Live", "SDL", "LIV", "EX", "RITZ"];
                var made = CsiProMax.Assistant.Tools.EarlyTables.Make(Path.Combine(folder, "links.EDB"), CsiProMax.Assistant.Etabs.CsiProgram.Etabs, cases, 1e-3, 1e-3, [("Story3", 10.5), ("Story2", 7), ("Story1", 3.5), ("Base", 0)], (x, z) => Math.Abs(x - 6) > 0.01 ? null : z < 1 ? "3" : "4", ritz: new HashSet<string> { "RITZ" });
                foreach (var name in new[] { "Element Forces - Links", "Element Joint Forces - Links", "Element Deformations - Links", "Element Forces - Panel Zones", "Element Deformations - Panel Zones" })
                {
                    var own = File.ReadAllLines(Path.Combine(folder, name + ".txt")).Select(l => l.Split('\t')).ToList();
                    var ours = made.First(t => t.Name == name).Data;
                    Check(ours.Fields.SequenceEqual(own[0]), name + " fields: " + string.Join(",", ours.Fields));
                    var number = own[0].ToList().FindIndex(f => f is "P" or "F1" or "U1");
                    string Key(string[] r) => string.Join("|", r.Take(number));
                    var by = ours.Rows.ToDictionary(Key);
                    var values = 0;
                    foreach (var row in own.Skip(1))
                    {
                        Check(by.TryGetValue(Key(row), out var mine), name + " lacks " + Key(row));
                        for (var k = number; k < row.Length; k++)
                        {
                            double a = double.Parse(row[k], System.Globalization.CultureInfo.InvariantCulture), b = double.Parse(mine![k], System.Globalization.CultureInfo.InvariantCulture);
                            Check(Math.Abs(a - b) <= (name.Contains("Deform") ? 1.01e-6 : 1.01e-4), $"{name} {Key(row)} {own[0][k]}: ETABS {row[k]}, ours {mine[k]}");
                            if (a != 0) values++;
                        }
                    }
                    Check(values > (name.Contains("Panel") ? 7 : 20), name + " compared only " + values + " values other than 0");
                }
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });

        yield return ("results reader: the hinges' and panel zones' forces in a pushover, a direct history and a modal history are ETABS's own (run RS1P, 2026-12-31)", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-hinges-" + Guid.NewGuid().ToString("N")[..8]);
            try
            {
                ZipFile.ExtractToDirectory(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples/solved-hinges.zip"), folder);
                using var run = RunResults.Open(Path.Combine(folder, "hinges.EDB"));
                Check(run.Hinges.Count == 61 && run.Hinges.Distinct().Count() == 61 && run.Links!.Count(l => l.Hinge > 0) == 61, $"61 hinges, each a link: {run.Hinges.Count}");
                Check(run.LinkSteps(run.Case("PUSHX")!) == 37 && run.LinkSteps(run.Case("LMH")!) == 101 && run.GetLinkStates(run.Case("PUSHX")!, 37) is null, "the steps kept");
                static double N(string t) => double.Parse(t, System.Globalization.CultureInfo.InvariantCulture);
                var seen = new Dictionary<string, (double[] Moved, double[] Force)[]>();
                (double[] Moved, double[] Force)[] State(string name, string number)
                {
                    var step = name == "GRAV" ? 0 /* only its end is kept, ETABS's step 1 */ : (int)Math.Round(name == "PUSHX" ? N(number) : N(number) / 0.05);
                    return seen.TryGetValue(name + step, out var had) ? had : seen[name + step] = run.GetLinkStates(run.Case(name)!, step) ?? throw new Exception($"nothing read for {name} step {step}");
                }
                foreach (var (table, first, kinds) in new[] { ("Hinge States", "P", 3), ("Element Forces - Panel Zones", "P", 1), ("Element Deformations - Panel Zones", "U1", 1) })
                {
                    var own = File.ReadAllLines(Path.Combine(folder, table + ".txt")).Select(l => l.Split('\t')).ToList();
                    var head = own[0].ToList();
                    int At(string f) => head.IndexOf(f);
                    var values = 0;
                    foreach (var row in own.Skip(1))
                    {
                        var link = kinds == 3 ? run.Links!.ToList().FindIndex(l => l.Hinge == run.Hinges.ToList().IndexOf(row[At("GenHinge")]) + 1)
                            : run.Links!.ToList().FindIndex(l => l.I >= 0 && l.Hinge == 0 && run.Joints[l.I].Name == row[At("UniqueName")]);
                        Check(link >= 0, table + ": no link for " + string.Join("|", row.Take(9)));
                        var (moved, force) = State(row[At("OutputCase")], row[At("StepNumber")])[link];
                        for (var k = 0; k < 6; k++)
                        {
                            // ETABS's table has a hinge's own directions only, with 0 for the others
                            if (kinds == 3 && !(row[At("Hinge")] switch { "Auto P" => k == 0, "Auto M3" => k == 5, _ => k is 0 or 4 or 5 })) continue;
                            var etabs = N(row[At(first) + k]);
                            var ours = first == "P" ? force[k] / (k < 3 ? 1e3 : 1e6) : moved[k] / (k < 3 ? 1e3 : 1);
                            Check(Math.Abs(etabs - ours) <= (first == "P" ? 6e-5 : 6e-7), $"{table} {string.Join("|", row.Take(9))} direction {k + 1}: ETABS {etabs}, ours {ours}");
                            if (etabs != 0) values++;
                        }
                    }
                    Check(values > (kinds == 3 ? 500 : 8), table + " compared only " + values + " values other than 0");
                }
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });

        yield return ("results reader: links with a length in a nonlinear static case and a history, and reactions with the springs' part, are ETABS's own (run RS1N, 2026-12-31)", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-states-" + Guid.NewGuid().ToString("N")[..8]);
            try
            {
                ZipFile.ExtractToDirectory(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples/solved-states.zip"), folder);
                using var run = RunResults.Open(Path.Combine(folder, "states.EDB"));
                static double N(string t) => double.Parse(t, System.Globalization.CultureInfo.InvariantCulture);
                foreach (var (table, first) in new[] { ("Element Forces - Links", "P"), ("Element Deformations - Links", "U1"), ("Joint Reactions", "FX"), ("Base Reactions", "FX") })
                {
                    var own = File.ReadAllLines(Path.Combine(folder, table + ".txt")).Select(l => l.Split('\t')).ToList();
                    var head = own[0].ToList();
                    var values = 0;
                    foreach (var row in own.Skip(1))
                    {
                        string Of(string f) => row[head.IndexOf(f)];
                        var c = run.Case(Of("OutputCase"))!;
                        var step = Of("StepNumber") == "" ? 0 : (int)Math.Round(c.Name == "FNA" ? N(Of("StepNumber")) / 0.05 : N(Of("StepNumber")));
                        var link = first is "P" or "U1" ? run.Links!.ToList().FindIndex(l => l.Name == Of("UniqueName")) : -1;
                        var ours = first == "P" ? (Of("Location") == "I-End" ? run.GetLinkStateForces(c, step)![link].I : run.GetLinkStateForces(c, step)![link].J)
                            : first == "U1" ? run.GetLinkStates(c, step)![link].Moved
                            : table == "Base Reactions" ? run.GetBaseReaction(c, step)! : run.GetReactions(c, step)![run.Joints.First(j => j.Name == Of("UniqueName")).Index];
                        for (var k = 0; k < 6; k++)
                        {
                            double etabs = N(row[head.IndexOf(first) + k]), mine = ours[k] / (first == "U1" ? k < 3 ? 1e3 : 1 : k < 3 ? 1e3 : 1e6);
                            Check(Math.Abs(etabs - mine) <= (first == "U1" ? 6e-7 : 6e-5), $"{table} {string.Join("|", row.Take(head.IndexOf(first)))} number {k + 1}: ETABS {etabs}, ours {mine}");
                            if (etabs != 0) values++;
                        }
                    }
                    Check(values > (table == "Base Reactions" ? 9 : 30), table + " compared only " + values + " values other than 0");
                }
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });

        yield return ("results reader: SAP2000's links, and its reactions at joints on area springs and one-joint links, are its own (run RS2N, 2026-12-31)", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-sapsprings-" + Guid.NewGuid().ToString("N")[..8]);
            try
            {
                ZipFile.ExtractToDirectory(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples/sap-springs.zip"), folder);
                using var run = RunResults.Open(Path.Combine(folder, "springs.sdb"));
                static double N(string t) => double.Parse(t, System.Globalization.CultureInfo.InvariantCulture);
                foreach (var (table, first) in new[] { ("JointReact", 5), ("LinkForce", 6), ("LinkDeformation", 5) })
                {
                    var values = 0;
                    var seen = new Dictionary<string, int>();
                    foreach (var row in File.ReadAllLines(Path.Combine(folder, table + ".txt")).Skip(1).Select(l => l.Split('\t')))
                    {
                        var c = run.Case(row[first - 3])!;
                        // a mode or a pushover step is numbered from 1, a history's from 0; one value has the step 0
                        var step = c.Name == "LMH" ? -1 : Math.Max(0, (int)N(row[first - 1]) - 1);
                        var nth = seen[string.Join("|", row.Take(2)) + c.Name + row[first - 1]] = seen.GetValueOrDefault(string.Join("|", row.Take(2)) + c.Name + row[first - 1]) + 1;
                        if (step < 0) step = (int)Math.Round(N(row[first - 1]) / 0.05);
                        double[] ours;
                        if (table == "JointReact") ours = CsiProMax.Assistant.Tools.YJointResults.AtTheirJoints(run, run.GetReactions(c, step))![run.Joints.First(j => j.Name == row[1]).Index];
                        else
                        {
                            var link = run.Links!.ToList().FindIndex(l => l.Name == row[0]);
                            if (table == "LinkForce") { var both = (run.GetLinkStateForces(c, step) ?? run.GetLinkForces(c, step))![link]; ours = nth == 1 ? both.I : both.J; }
                            else ours = run.GetLinkStates(c, step)?[link].Moved ?? run.GetLinkDeformations(c, step)![link];
                        }
                        for (var k = 0; k < 6; k++)
                        {
                            var own = N(row[first + k]);
                            Check(Math.Abs(own - ours[k]) <= 1e-9 * Math.Max(1, Math.Abs(own)) + 1e-9, $"{table} {string.Join("|", row.Take(first))} number {k + 1}: SAP2000 {own}, ours {ours[k]}");
                            if (own != 0) values++;
                        }
                    }
                    Check(values > 300, table + " compared only " + values + " values other than 0");
                }
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });

        yield return ("results reader: Structa's is gone, its author is named for what follows its work, and cpm y-results and y-compare go by ours", () =>
        {
            var root = SourceText.Root();
            Check(!File.Exists(Path.Combine(root, "src/EtabsY.Reader/EtabsY.Reader.csproj")), "Structa's reader is not in the program");
            var credits = File.ReadAllText(Path.Combine(root, "docs/CREDITS.md"));
            Check(credits.Contains("cubicrootofi") && credits.Contains("permission") && credits.Contains("SolvedFrames.cs"), "CREDITS.md names the author, the permission and the formulas");
            var cli = File.ReadAllText(Path.Combine(root, "src/CsiProMax.Cli/Program.cs"));
            Check(cli.Contains("case \"y-results\":") && cli.Contains("RunResults.Open("), "cpm y-results opens the results with the reader");
            Check(cli.Contains("case \"y-compare\":") && cli.Contains("\"Max\" ? -1"), "cpm y-compare checks the reader against the API-read results, multi-step envelopes included");
        });

        yield return ("results reader: a nonlinear case's second step has its own frame forces, a file cut short gives none, and the modes of the last case are read", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-y-" + Guid.NewGuid().ToString("N")[..8]);
            try
            {
                ZipFile.ExtractToDirectory(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples/solved-m5.zip"), folder);
                var at = Directory.GetFiles(folder, "*.Y", SearchOption.AllDirectories)[0];
                (double[] I, double[] J)[] first;
                string file; long start, length; int joints;
                using (var r = RunResults.Open(at))
                {
                    var c = r.Cases.First(c => c.Kind == RunCaseKind.NonlinearStatic);
                    first = r.GetFrameEndForces(c)!;
                    (start, var end) = c.Results["Frame"][0]; length = end - start;
                    (file, joints) = (r.BasePath + r.Families["Frame"], r.Joints.Count);
                    Check(first.Length >= r.Members.Frames.Count && first.Any(e => e.I.Any(v => v != 0)), "every element's ends of the one step");
                    var modal = r.Cases.First(c => c.Kind == RunCaseKind.Modal);
                    var m = r.GetModal(modal)!;
                    Check(m.Modes.Count == modal.Steps && m.Modes.All(x => x.Period > 0), $"{m.Modes.Count} modes");
                    if (r.Families.TryGetValue("Case", out var own) && File.Exists(r.BasePath + own)) Check(m.FromProgram && m.Modes[^1].Sum.All(x => x is >= 0 and < 1.0001), "the program's own mass ratios");
                    // the modal case as the last of the index: it ends the file, 44 bytes and 20 a mode after its mark
                    var index = File.ReadAllBytes(at);
                    var from = (int)modal.RecordOffset;
                    var mark = Enumerable.Range(from, index.Length - from - 8).First(p => BitConverter.ToInt32(index, p) == 1001 && BitConverter.ToDouble(index, p + 56) == 1);
                    var ev = SolverResults.EigenvaluesAt(index[..(mark + 44 + 20 * modal.Steps)], from, modal.Steps);
                    Check(ev is not null && ev.SequenceEqual(m.Modes.Select(x => x.Eigenvalue)), "the same modes when nothing follows them");
                }
                // a second step written after the first, as SAP2000's pushover has them: its places are counted from the file's start
                var block = File.ReadAllBytes(file)[(int)start..(int)(start + length)];
                var second = (byte[])block.Clone();
                for (var k = 0; k < first.Length; k++) BitConverter.GetBytes(BitConverter.ToInt64(block, 8 * k) + length).CopyTo(second, 8 * k);
                BitConverter.GetBytes(12345.5).CopyTo(second, (int)(BitConverter.ToInt64(block, 0) - start));
                File.WriteAllBytes(file, [.. block, .. second]);
                using (var r = RunResults.Open(at))
                {
                    var c = r.Cases.First(c => c.Kind == RunCaseKind.NonlinearStatic);
                    c.Results["Frame"].Clear();
                    c.Results["Frame"].AddRange([(0, length), (length, 2 * length)]);
                    Check(r.GetFrameEndForces(c, 1) is { } e && e[0].I[0] == 12345.5 && e[^1].J.SequenceEqual(first[^1].J), "the second step's own");
                }
                var moves = Directory.GetFiles(folder, "*.Y00", SearchOption.AllDirectories)[0];
                using (var f = File.OpenWrite(moves)) f.SetLength(joints * 48 - 8);
                using (var r = RunResults.Open(at)) Check(r.Cases.All(c => r.GetDisplacements(c) is null), "a step that is not whole is not given");
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });

        yield return ("results reader: Run reads joint results from the .Y files only after one case matches the program's own", () =>
        {
            var root = SourceText.Root();
            var tools = Path.Combine(root, "src/CsiProMax.Assistant/Tools");
            var y = File.ReadAllText(Path.Combine(tools, "YJointResults.cs"));
            Check(y.Contains("\"Single Value\"") && y.Contains("\"Max\"") && y.Contains("\"Mode\""), "the .Y rows are laid out as the program's own (single, multi-step envelope, modes)");
            var numeric = File.ReadAllText(Path.Combine(tools, "NumericResults.cs"));
            Check(numeric.Contains("FromY(") && numeric.Contains("YJointResults.Differs("), "a check case is read through the API and compared before the .Y files are trusted");
            var run = File.ReadAllText(Path.Combine(tools, "EngineRun.cs"));
            Check(run.Contains("YFromFiles()") && run.Contains("numeric.YModel"), "Run uses the .Y files when the setting is on");
            var settings = File.ReadAllText(Path.Combine(root, "src/CsiProMax.Assistant/Panel/Settings/AgentSettings.cs"));
            Check(settings.Contains("ResultsFromProgramFiles { get; set; } = true"), "reading from the program's files is the default");
        });
    }
}
