using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Tendons written straight into the .EDB (every-button test on Ahmed's run copy, 2026-12-06: TENDON "CPM-TEN" and the
/// rest refused as "not written into the .EDB yet"). ETABS 23.2's own saves W01 (CPM-TEN: reverse parabola, both ends,
/// fixed losses) and W02 (CPM-TEN2 added: parabola, I end, detailed losses) are read whole, read as ETABS's own export
/// says, and the writer's records are ETABS's. The saves are project files (CPM_BIG_TEST), not in the public repo; the
/// seeds are checked everywhere.
/// </summary>
static class EdbSaveTendonTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edb tendons: both seeds read with the shipped layouts as ETABS 23.2 saved them", () =>
        {
            var text = typeof(EdbEdits).Assembly.GetManifestResourceStream("records-etabs.txt")!;
            var lines = new StreamReader(text).ReadToEnd().Split('\n').Where(l => l.StartsWith("S_TendonObject@4 ", StringComparison.Ordinal)).ToList();
            Check(lines.Count == 2, $"{lines.Count} tendon seeds");
            var layouts = RecordLayouts.Shipped("ETABS");
            foreach (var (line, name, loss) in lines.Zip(new[] { ("CPM-TEN", 2L), ("CPM-TEN2", 3L) }, (l, x) => (l, x.Item1, x.Item2)))
            {
                var bytes = Convert.FromHexString(line.Split(' ', 3)[2].Trim());
                var t = layouts.ReadRecord(bytes);
                Check(t.Class == "S_TendonObject" && t.Field("Name")!.Text == name, "seed " + t.Field("Name")?.Text);
                Check(t.Field("Load")!.Field("LossType")!.Number == loss, name + " loss type " + t.Field("Load")!.Field("LossType")!.Number);
                Check(t.Field("Drawing")!.Items!.Count == 21 && t.Field("Supports")!.Items!.Count == 2 && t.Field("Spans")!.Items!.Count == 1, name + " lists");
                using var back = new MemoryStream();
                RecordReader.Write(t, back);
                Check(back.ToArray().AsSpan().SequenceEqual(bytes), name + " written back differently");
            }
        });

        yield return ("edb tendons: ETABS's span label and defaults are no difference, a span's heights are", () =>
        {
            var a = EdbSave.Differences(CsiProMax.E2k.E2kReader.Read(Tendon("\"Right Cantilever\"", " DATUMOFFSET 0 MINCRADIUS 1", -0.1)), CsiProMax.E2k.E2kReader.Read(Tendon("\"Span 1\"", "", -0.1)));
            Check(a.Count == 0, string.Join("; ", a));
            var b = EdbSave.Differences(CsiProMax.E2k.E2kReader.Read(Tendon("\"Span 1\"", "", -0.1)), CsiProMax.E2k.E2kReader.Read(Tendon("\"Span 1\"", "", -0.12)));
            Check(b.Any(d => d.Contains("TENDONVP", StringComparison.Ordinal)), "a lower low point not seen");
        });

        var folder = Environment.GetEnvironmentVariable("CPM_BIG_TEST");
        if (string.IsNullOrEmpty(folder)) yield break;
        var saves = Path.Combine(folder, "etabs-saves", "run-copy");
        string W(string name) => Path.Combine(saves, name + ".EDB");

        yield return ("edb tendons: W01 and W02 read whole and written back byte for byte", () =>
        {
            foreach (var name in new[] { "W01-tendon", "W02-tendon2" })
            {
                if (!File.Exists(W(name))) return;
                var results = RecordCoverage.Check(ProgramFile.Read(W(name)), RecordLayouts.Shipped("ETABS"));
                Check(results.All(r => r.Same), name + ": " + string.Join("; ", results.Where(r => !r.Same).Select(r => $"section {r.Section} {r.Stopped}")));
            }
        });

        yield return ("edb tendons: the tendon lines read from W02 are ETABS 23.2's own export of it", () =>
        {
            if (!File.Exists(W("W02-tendon2"))) return;
            var export = File.ReadAllText(Path.Combine(saves, "W02-tendon2.e2k"));
            var read = EdbModel.E2k(ProgramFile.Read(W("W02-tendon2")));
            var results = E2kSectionDiff.Compare(export, read, null, EdbModel.Reads);
            foreach (var heading in new[] { "TENDON CONNECTIVITIES", "TENDON HORIZONTAL LAYOUT", "TENDON SUPPORT POINTS", "TENDON VERTICAL PROFILE", "TENDON ASSIGNS", "TENDON OBJECT LOADS", "POINT ASSIGNS" })
            {
                var r = results.FirstOrDefault(x => x.Heading == heading) ?? throw new Exception("no " + heading);
                Check(r.Same && r.Expected > 0, $"{heading}: {r.Matched} of {r.Expected}; export {string.Join(" | ", r.Missing.Take(3))}; read {string.Join(" | ", r.Extra.Take(3))}");
            }
        });

        yield return ("edb tendons: CPM-TEN2 written into W01 is the record ETABS 23.2 saved in W02, joints and plan points too", () =>
        {
            if (!File.Exists(W("W01-tendon")) || !File.Exists(W("W02-tendon2"))) return;
            var ours = ProgramModel.Open(W("W01-tendon"));
            var e = new EdbEdits(ours);
            e.NewPointName = "1046"; var j1 = e.AddJoint(0, 3.5, 11.4);
            e.NewPointName = "1047"; var j2 = e.AddJoint(12, 3.5, 11.4);
            e.SetTendon("CPM-TEN2", "LVL 02-TOC", [j1, j2], 11.4, [new SlabDefs.TendonSpan(12, 0, 0, 0.5, 11.35, 11.3, 11.35, "", "Parabola")], "CPM-T15", 2, false,
                new SlabDefs.TendonJack("CPM-PTT", "CPM-PTF", 1400000, "I"), new SlabDefs.TendonLoss("Detailed", 0, 0, 0.07, 0.0003, 0.006, 7000, 48000, 41000, 21000));
            var written = ProgramModel.Open(ProgramFile.Read(ours.Write()));
            var theirs = ProgramModel.Open(W("W02-tendon2"));
            var diffs = ProgramFileDiff.Of(written, theirs, new HashSet<int> { 1, 2, 5, 6, 7, 8, 9, 10, 11 });
            Check(diffs.Count == 0, string.Join("; ", diffs.Take(6).Select(d => $"{d.Section} {d.Path}: {d.Ours} | {d.Theirs}")));
        });

        yield return ("edb tendons: the Engine's two tendons save into W00 with no refusal and read back as drawn", () =>
        {
            if (!File.Exists(W("W00-pt-defs"))) return;
            var m = EdbSave.Open(W("W00-pt-defs"));
            SlabDefs.SetTendon(m, "CPM-TEN", "LVL 02-TOC", [[0, 2.5], [12, 2.5]], [new SlabDefs.SpanInput(0, 0.05, 0.1, 0.05)], "CPM-T15", 4, false,
                new SlabDefs.TendonJack("CPM-PTT", "CPM-PTF", 1400000, "Both"), new SlabDefs.TendonLoss("Fixed", 100000, 150000));
            SlabDefs.SetTendon(m, "CPM-TEN2", "LVL 02-TOC", [[0, 3.5], [12, 3.5]], [new SlabDefs.SpanInput(0, 0.05, 0.1, 0.05, 0, 0)], "CPM-T15", 2, false,
                new SlabDefs.TendonJack("CPM-PTT", "CPM-PTF", 1400000, "I"), new SlabDefs.TendonLoss("Detailed", 0, 0, 0.07, 0.0003, 0.006, 7000, 48000, 41000, 21000));
            var output = Path.Combine(Path.GetTempPath(), "cpm-tendons.EDB");
            try
            {
                var r = EdbSave.Save(W("W00-pt-defs"), m, output);
                Check(r.Written && r.Refused.Count == 0, "refused: " + string.Join("; ", r.Refused));
                var back = SlabDefs.Tendons(EdbSave.Open(output));
                Check(back.Count == 2 && back[1].Loss?.Method == "Detailed" && back[0].Jack?.End == "Both" && back[0].Strands == 4, "read back " + back.Count);
                // Three points are not proven by an ETABS save yet: refused by name, nothing written.
                SlabDefs.SetTendon(m, "CPM-TEN3", "LVL 02-TOC", [[0, 4.5], [6, 4.5], [12, 4.5]], [new SlabDefs.SpanInput(0, 0.05, 0.1, 0.05)], "CPM-T15", 2, false,
                    new SlabDefs.TendonJack("CPM-PTT", "CPM-PTF", 1400000, "Both"), new SlabDefs.TendonLoss("Fixed", 100000, 150000));
                var three = EdbSave.Save(output, m, output + "3");
                Check(!three.Written && three.Refused.Any(x => x.Contains("through 3 points", StringComparison.Ordinal)), "three points: " + string.Join("; ", three.Refused));
            }
            finally { File.Delete(output); File.Delete(output + "3"); }
        });
    }

    static string Tendon(string label, string defaults, double zc) => $"""
        $ PROGRAM INFORMATION
          PROGRAM  "ETABS"  VERSION "23.2.0"
        $ STORIES - IN SEQUENCE FROM TOP
          STORY "L1"  HEIGHT 3
          STORY "Base"  ELEV 0
        $ POINT COORDINATES
          POINT "1"  0 0
          POINT "2"  12 0
        $ TENDON CONNECTIVITIES
          TENDON "T"  "L1"  NUMPTS 2  "1"  "2"  LAYER "OTHER"{defaults}
        $ TENDON HORIZONTAL LAYOUT
          TENDONHL "T"  "L1"  NUMSEGS 1
          TENDONHL "T"  "L1"  SEGMENTNUM 1  CURVETYPE "Straight"  NUMCURVEPTS 2
          TENDONHL "T"  "L1"  SEGMENTNUM 1  POINT 1  GLOBALX 0  GLOBALY 0  GLOBALZ 3
          TENDONHL "T"  "L1"  SEGMENTNUM 1  POINT 2  GLOBALX 12  GLOBALY 0  GLOBALZ 3
        $ TENDON VERTICAL PROFILE
          TENDONVP "T"  "L1"  SPANNUM 1  SPANLABEL {label}  SPANTYPE "Reverse Parabola"  L 12  A 0.1  B 0.1  C 0.5  ZL -0.05  ZC {zc}  ZR -0.05
        """;
}
