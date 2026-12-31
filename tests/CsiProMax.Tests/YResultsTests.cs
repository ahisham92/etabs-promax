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
                var made = CsiProMax.Assistant.Tools.EarlyTables.Make(Path.Combine(folder, "links.EDB"), CsiProMax.Assistant.Etabs.CsiProgram.Etabs, cases, 1e-3, 1e-3, [("Story3", 10.5), ("Story2", 7), ("Story1", 3.5), ("Base", 0)], ritz: new HashSet<string> { "RITZ" });
                foreach (var name in new[] { "Element Forces - Links", "Element Joint Forces - Links", "Element Deformations - Links" })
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
                    Check(values > 20, name + " compared only " + values + " values other than 0");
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
