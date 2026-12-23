using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Define > Performance Checks into the .EDB and the .e2k (ETABS 23.2's save PERF1, 2026-12-23, checks added to PERF0 through
/// its own table). CPM_EDB_PERF = the folder with PERF0 and PERF1 (.EDB and .e2k).
/// </summary>
static class EdbPerformanceCheckTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static readonly string[] Lines =
    [
        "  PERFORMANCECHECKNEW  \"PC1\"  GROUP \"All\"  DEMANDCOMBOMETHOD \"Maximum\"",
        "  PERFORMANCECHECKNEWDEMANDSET  \"PC1\"  \"DSet1\"  \"Maximum\"",
        "  PERFORMANCECHECKNEWDEMANDSETLOAD  \"PC1\"  \"DSet1\"  \"NLS1\"  1",
        "  PERFORMANCECHECKNEW  \"PC2\"  GROUP \"All\"  DEMANDCOMBOMETHOD \"Mean\"  STDDEV 1.5  INCLUDEFRAMEHINGES \"No\"  INCLUDELINKS \"No\"",
        "  PERFORMANCECHECKNEWDEMANDSET  \"PC2\"  \"DSet1\"  \"SRSS\"",
        "  PERFORMANCECHECKNEWDEMANDSET  \"PC2\"  \"DSet2\"  \"Mean\"",
        "  PERFORMANCECHECKNEWDEMANDSETLOAD  \"PC2\"  \"DSet1\"  \"NLS1\"  1",
        "  PERFORMANCECHECKNEWDEMANDSETLOAD  \"PC2\"  \"DSet1\"  \"NLS2\"  2",
        "  PERFORMANCECHECKNEWDEMANDSETLOAD  \"PC2\"  \"DSet2\"  \"NLS2\"  1",
    ];

    static string Said(StructuralModel m) => string.Join("\n", EdbPerformanceChecks.Of(m).Select(EdbPerformanceChecks.Text));

    static StructuralModel With(StructuralModel m, IEnumerable<string> lines)
    {
        m.Passthrough.RemoveAll(r => r.Heading == EdbPerformanceChecks.Heading);
        m.Passthrough.Add(new RawSection { Heading = EdbPerformanceChecks.Heading, After = "LOAD CASES", Lines = lines.ToList() });
        return m;
    }

    /// <summary>The performance check list's bytes, each check's GUID emptied.</summary>
    static byte[] Bytes(string file)
    {
        var list = ProgramModel.Open(file).Section(9).Field("PerformanceChecks")!;
        foreach (var c in list.Items ?? []) c.Field("Guid")!.Bytes = [];
        using var ms = new MemoryStream();
        RecordReader.Write(list, ms);
        return ms.ToArray();
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("performance checks: ETABS's own .e2k lines are read, and only the word ETABS writes goes back into a .e2k", () =>
        {
            var m = With(new StructuralModel(), Lines);
            var checks = EdbPerformanceChecks.Of(m);
            Check(checks.Count == 2 && checks[1].Multiplier == 1.5 && checks[1].Sets.Count == 2 && checks[1].Sets[0].Loads.Count == 2, Said(m));
            Check(!checks[1].Include[0] && !checks[1].Include[4] && checks[1].Include.Count(i => i) == 4, "the included items");
            var text = E2kWriter.Write(m);
            Check(text.Contains("INCLUDEFRAMEHINGES \"No\"") || text.Contains("INCLUDEFRAMEHINGES  \"No\""), "the frame hinges' word");
            Check(!text.Contains("INCLUDELINKS"), "a word ETABS does not write went into the .e2k");
        });

        yield return ("performance checks: a load case renamed keeps its place in the checks", () =>
        {
            var m = With(new StructuralModel(), Lines);
            AnalysisDefs.SetCase(m, new CaseDef("NLS1", "Modal - Eigen", []));
            AnalysisDefs.SetCase(m, new CaseDef("Push X", "Modal - Eigen", []), "NLS1");
            Check(Said(m) == Said(With(new StructuralModel(), Lines.Select(l => l.Replace("\"NLS1\"", "\"Push X\"")))), Said(m));
        });

        var folder = Environment.GetEnvironmentVariable("CPM_EDB_PERF") ?? "";
        if (!File.Exists(Path.Combine(folder, "PERF1.EDB"))) yield break;
        string P(string name) => Path.Combine(folder, name);
        yield return ("performance checks: added to PERF0, their records are PERF1's; changed, a case deleted, and deleted again (CPM_EDB_PERF)", () =>
        {
            var output = Path.Combine(Path.GetTempPath(), $"cpm-perf-{Guid.NewGuid():N}.EDB");
            try
            {
                Check(Said(EdbModel.Read(ProgramFile.Read(P("PERF1.EDB")))) == Said(With(new StructuralModel(), Lines)), "PERF1 reads as\n" + Said(EdbModel.Read(ProgramFile.Read(P("PERF1.EDB")))));
                void Save(string from, StructuralModel m)
                {
                    var r = EdbSave.Save(from, m, output + ".new");
                    Check(r.Written && r.Refused.Count == 0, string.Join("; ", r.Refused));
                    File.Move(output + ".new", output, true);
                }
                Save(P("PERF0.EDB"), With(EdbModel.Read(ProgramFile.Read(P("PERF0.EDB"))), Lines));
                Check(Bytes(output).AsSpan().SequenceEqual(Bytes(P("PERF1.EDB"))), "not PERF1's records");

                // PC1 goes, PC2 takes NLS2 only: then NLS1 can be deleted, and NLS2's place moves with it.
                var fewer = Lines.Skip(3).Where(l => !l.Contains("NLS1")).ToList();
                Save(output, With(EdbModel.Read(ProgramFile.Read(output)), fewer));
                var m = EdbModel.Read(ProgramFile.Read(output));
                m.LoadCases.RemoveAll(c => c.Name == "NLS1");
                Save(output, m);
                Check(Said(EdbModel.Read(ProgramFile.Read(output))) == Said(With(new StructuralModel(), fewer)), "after the deletes:\n" + Said(EdbModel.Read(ProgramFile.Read(output))));

                Save(output, With(EdbModel.Read(ProgramFile.Read(output)), []));
                Check(Bytes(output).AsSpan().SequenceEqual(Bytes(P("PERF0.EDB"))), "the empty list is not PERF0's");

                var used = EdbModel.Read(ProgramFile.Read(P("PERF1.EDB")));
                used.LoadCases.RemoveAll(c => c.Name == "NLS1");
                Check(EdbSave.Save(P("PERF1.EDB"), used, output + ".new").Refused.Any(x => x.Contains("performance check PC1")), "a case a check takes was deleted");
            }
            finally { File.Delete(output); File.Delete(output + ".new"); }
        });
        yield return ("performance checks: a load case goes in the same save as the checks that took it (CPM_EDB_PERF)", () =>
        {
            var output = Path.Combine(Path.GetTempPath(), $"cpm-perf-{Guid.NewGuid():N}.EDB");
            try
            {
                foreach (var left in new[] { [], Lines.Skip(3).Where(l => !l.Contains("NLS1")).ToList() })
                {
                    var m = With(EdbModel.Read(ProgramFile.Read(P("PERF1.EDB"))), left);
                    m.LoadCases.RemoveAll(c => c.Name == "NLS1");
                    var r = EdbSave.Save(P("PERF1.EDB"), m, output);
                    Check(r.Written && r.Refused.Count == 0, string.Join("; ", r.Refused));
                    Check(Said(EdbModel.Read(ProgramFile.Read(output))) == Said(With(new StructuralModel(), left)), Said(EdbModel.Read(ProgramFile.Read(output))));
                }
            }
            finally { File.Delete(output); }
        });
        if (File.Exists(P("E7.EDB"))) yield return ("grids: a general grid line (E7's GG1) taken out and added again is ETABS's own guide; copied, renamed and deleted with its system (CPM_EDB_PERF)", () =>
        {
            var output = Path.Combine(Path.GetTempPath(), $"cpm-gengrid-{Guid.NewGuid():N}.EDB");
            static Value System(string file, string name) => ProgramModel.Open(file).Section(1).All("GridSystem").First(g => g.Field("Name")!.Text == name);
            static byte[] Guides(string file, string name)
            {
                var list = System(file, name).Field("GeneralGuides")!;
                foreach (var g in list.Items ?? []) g.Items![1].Bytes = []; // each line's own GUID
                using var ms = new MemoryStream(); RecordReader.Write(list, ms); return ms.ToArray();
            }
            static string Said(StructuralModel m) => string.Join("\n", (m.GeneralGrids ?? []).Select(g => $"{g.System} {g.Label} {g.X1},{g.Y1} {g.X2},{g.Y2} {g.Visible} {g.BubbleAtEnd}"));
            void Save(string from, StructuralModel m)
            {
                var r = EdbSave.Save(from, m, output + ".new");
                Check(r.Written && r.Refused.Count == 0, string.Join("; ", r.Refused));
                File.Move(output + ".new", output, true);
            }
            try
            {
                var m = EdbModel.Read(ProgramFile.Read(P("E7.EDB")));
                Check(Said(m) == "G2 GG1 0,0 12000,12000 True True", Said(m));
                var text = E2kWriter.Write(m);
                var words = string.Join(" ", (text.Split('\n').FirstOrDefault(l => l.Contains("GENGRID")) ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)).Trim();
                Check(words == "GENGRID \"G2\" LABEL \"GG1\" X1 0 Y1 0 X2 12000 Y2 12000 VISIBLE \"Yes\" BUBBLELOC \"End\"", "the .e2k has " + words);
                Check(Said(E2kReader.Read(text)) == Said(m), "the .e2k read back");
                var line = m.GeneralGrids![0];
                m.GeneralGrids = null;
                Save(P("E7.EDB"), m);
                Check(System(output, "G2").Field("GeneralCount")!.Number == 0 && Said(EdbModel.Read(ProgramFile.Read(output))) == "", "GG1 is still there");
                m = EdbModel.Read(ProgramFile.Read(output));
                m.GeneralGrids = [line];
                Save(output, m);
                Check(Guides(output, "G2").AsSpan().SequenceEqual(Guides(P("E7.EDB"), "G2")), "not ETABS's guide");

                // Another in the first system, hidden with its bubble at the start, and that system renamed.
                m = EdbModel.Read(ProgramFile.Read(output));
                m.GeneralGrids!.Add(new GeneralGridLine { System = "G1", Label = "D1", X1 = 0, Y1 = 6000, X2 = 6000, Y2 = 0, Visible = false, BubbleAtEnd = false });
                Save(output, m);
                m = EdbModel.Read(ProgramFile.Read(output));
                Check(Said(m) == "G1 D1 0,6000 6000,0 False False\nG2 GG1 0,0 12000,12000 True True", Said(m));
                // G2 deleted takes its line with it.
                m.MoreGridSystems.RemoveAll(g => g.Name == "G2"); m.Grids.RemoveAll(g => g.System == "G2"); m.GeneralGrids!.RemoveAll(g => g.System == "G2");
                Save(output, m);
                Check(Said(EdbModel.Read(ProgramFile.Read(output))) == "G1 D1 0,6000 6000,0 False False", Said(EdbModel.Read(ProgramFile.Read(output))));
            }
            finally { File.Delete(output); File.Delete(output + ".new"); }
        });
        if (File.Exists(P("SC1.EDB"))) yield return ("section cuts: Draw Section Cut's left and right side cuts (SC1) are read as its .e2k, and taken out and added again are its records (CPM_EDB_PERF)", () =>
        {
            var output = Path.Combine(Path.GetTempPath(), $"cpm-cut-{Guid.NewGuid():N}.EDB");
            static List<Value> Cuts(string file) => ProgramModel.Open(file).Section(7).Field("SectionCuts")!.Items ?? [];
            static byte[] Raw(Value cut) { cut.Items![0].Bytes = []; using var ms = new MemoryStream(); RecordReader.Write(cut, ms); return ms.ToArray(); }
            static byte[] One(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return ms.ToArray(); }
            static List<string> Lines(StructuralModel m) => m.Passthrough.Where(r => r.Heading == EdbSectionCuts.Heading).SelectMany(r => r.Lines).ToList();
            try
            {
                var m = EdbModel.Read(ProgramFile.Read(P("SC1.EDB")));
                var kept = Lines(m);
                Check(kept.Count == 10 && kept[0].Contains("Negative 3 Axis") && kept[5].Contains("Positive 3 Axis") && kept[0].Contains("ROTABOUTZ 0.1576"), string.Join("\n", kept));
                m.Passthrough.RemoveAll(r => r.Heading == EdbSectionCuts.Heading);
                var r = EdbSave.Save(P("SC1.EDB"), m, output);
                Check(r.Written && r.Refused.Count == 0 && Cuts(output).Count == 0, string.Join("; ", r.Refused));
                m = EdbModel.Read(ProgramFile.Read(output));
                m.Passthrough.Add(new RawSection { Heading = EdbSectionCuts.Heading, After = "GROUPS", Lines = kept });
                r = EdbSave.Save(output, m, output + ".new");
                Check(r.Written && r.Refused.Count == 0, string.Join("; ", r.Refused));
                var (ours, theirs) = (Cuts(output + ".new"), Cuts(P("SC1.EDB")));
                Check(ours.Count == 2, $"{ours.Count} cuts");
                for (var i = 0; i < 2; i++)
                {
                    // The place, the angle and its axes went through the lines' own figures: they agree to the sixth decimal.
                    foreach (var c in new[] { ours[i], theirs[i] }) foreach (var v in c.Items![21].Items!.Concat(c.Items.GetRange(12, 4))) v.Bytes = BitConverter.GetBytes(Math.Round(v.Double, 6) + 0.0);
                    Check(Raw(ours[i]).AsSpan().SequenceEqual(Raw(theirs[i])), $"cut {i + 1} is not SC1's record: " + string.Join(", ", Enumerable.Range(0, 31).Where(k => Convert.ToHexString(One(ours[i].Items![k])) != Convert.ToHexString(One(theirs[i].Items![k]))).Select(k => $"{k} {Convert.ToHexString(One(ours[i].Items![k]))} / {Convert.ToHexString(One(theirs[i].Items![k]))}")));
                }
            }
            finally { File.Delete(output); File.Delete(output + ".new"); }
        });
    }
}
