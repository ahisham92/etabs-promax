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
        yield return ("edb save read-back: a value back from other display units to the last of 17 digits is the same (0.4.113 bug 1)", () =>
        {
            static string Text(string w) => "$ MATERIAL PROPERTIES\n  MATERIAL  \"4000Psi\"    TYPE \"Concrete\"    GRADE \"f'c 4000 psi\"    WEIGHTPERVOLUME " + w + "\n";
            var same = EdbSave.Differences(CsiProMax.E2k.E2kReader.Read(Text("2.356312161618545E-05")), CsiProMax.E2k.E2kReader.Read(Text("2.3563121616185453E-05")));
            if (same.Count != 0) throw new Exception("a last-digit difference counted: " + string.Join("; ", same));
            var real = EdbSave.Differences(CsiProMax.E2k.E2kReader.Read(Text("2.356312161618545E-05")), CsiProMax.E2k.E2kReader.Read(Text("2.35631216162E-05")));
            if (real.Count == 0) throw new Exception("a real difference in the 12th digit did not count");
        });
        yield return ("units: a tendon's plan points, heights, span lengths, datum offset and radius are lengths (draw_tendon in m on a model in mm, 2026-12-15)", () =>
        {
            // The every-option test draws in m on the 00-base model in mm; the tendon kept GLOBALZ 6 on a story at 6000 and
            // the save refused it as "off its story's level".
            var m = CsiProMax.E2k.E2kReader.Read("$ CONTROLS\n  UNITS  \"KN\"  \"M\"  \"C\"\n" + Tendon("\"Span 1\"", " DATUMOFFSET 0.02 MINCRADIUS 1", -0.1));
            var mm = ModelUnits.Convert(m, new Units { Force = "kN", Length = "mm", Temperature = "C" });
            var t = SlabDefs.Tendons(mm).Single();
            Check(t.Datum == 3000 && mm.Elevation(mm.StoryIndex("L1")) == 3000, $"datum {t.Datum} on a story at {mm.Elevation(mm.StoryIndex("L1"))}");
            Check(t.Plan[1][0] == 12000 && t.Spans[0].Length == 12000 && t.Spans[0].A == 0.1 && t.Spans[0].C == 0.5, $"plan {t.Plan[1][0]}, span {t.Spans[0].Length} A {t.Spans[0].A} C {t.Spans[0].C}");
            var line = mm.Passthrough.Single(r => r.Heading == SlabDefs.TendonConnect).Lines.Single();
            Check(line.Contains("DATUMOFFSET 20") && line.Contains("MINCRADIUS 1000"), line);
            var back = ModelUnits.Convert(mm, m.Units);
            Check(CsiProMax.E2k.E2kWriter.Write(back) == CsiProMax.E2k.E2kWriter.Write(m), "m -> mm -> m not the same");
        });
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

        yield return ("edb tendons: with no jacking in a model in N, mm with no prestress patterns, written, named not proven and read back (needs 00-base)", () =>
        {
            // Tendons from a .dxf floor plan were refused here (2026-12-23).
            var file = new[] { "/mnt/project-files/pc-captures/tonight/bases/00-base.EDB", "/tmp/models/etabs-small-00-base.EDB" }.FirstOrDefault(File.Exists);
            if (file is null) return;
            var m = EdbSave.Open(file);
            Check(m.Units.Length.Equals("mm", StringComparison.OrdinalIgnoreCase) && !m.LoadPatterns.Any(p => p.Type.StartsWith("Prestress", StringComparison.OrdinalIgnoreCase)), $"00-base is in {m.Units.Force}, {m.Units.Length} with {string.Join(", ", m.LoadPatterns.Select(p => p.Type))}");
            SlabDefs.SetTendon(m, "T1", m.Stories[^1].Name, [[0, 1000], [6000, 1000]], [new SlabDefs.SpanInput(0, 50, 100, 50)], SlabDefs.TendonSectionList(m)[0].Name, 2, false, null, null);
            var output = Path.Combine(Path.GetTempPath(), "cpm-tendon-no-jack.EDB");
            try
            {
                var r = EdbSave.Save(file, m, output);
                Check(r.Written && r.Refused.Count == 0, "refused: " + string.Join("; ", r.Refused));
                Check(EdbSave.NotProven(r.Edits).Count(e => e.Contains("T1")) == 1, "not named not proven: " + string.Join("; ", r.Edits));
                // What the tendon's own record holds.
                var load = ProgramModel.ReadOnly(ProgramFile.Read(output)).Section(4).Items![6].Items!.Single().Field("Load")!;
                var (tr, fi) = (load.Field("Transfer")!.Number, load.Field("Final")!.Number);
                Check(tr == 0 && fi == 0, $"patterns {tr}, {fi}");
                var (stress, st, lt) = (load.Field("Stress")!.Double, load.Field("Fixed")!.Field("Stressing")!.Double, load.Field("Fixed")!.Field("LongTerm")!.Double);
                Check(Math.Abs(stress - 1488) < 1e-6 && Math.Abs(st - 186) < 1e-6 && Math.Abs(lt - 93) < 1e-6, $"{stress}, {st}, {lt} N/mm2");
                var back = EdbSave.Open(output);
                Check(SlabDefs.Tendons(back).Single() is { Name: "T1", Strands: 2, Jack: null }, "read back");
                var again = EdbSave.Save(output, back, output + "2");
                Check(again.Edits.Count == 0 && again.Refused.Count == 0, "saved again unchanged: " + string.Join("; ", again.Edits.Concat(again.Refused)));
            }
            finally { File.Delete(output); File.Delete(output + "2"); }
        });

        yield return ("edb tendons: the jacking ETABS gives a tendon with none is the same stress in every unit", () =>
        {
            // W07 (kN, m) and ETABS's own example in lb and in (216000, 27000 and 13500 psi).
            Check(EdbSave.DefaultJacking(new() { Force = "N", Length = "MM", Temperature = "C" }) == (1488, 186, 93), "N, mm");
            Check(EdbSave.DefaultJacking(new() { Force = "KN", Length = "M", Temperature = "C" }) == (1488000, 186000, 93000), "kN, m");
            Check(EdbSave.DefaultJacking(new() { Force = "LB", Length = "IN", Temperature = "F" }) == (216000, 27000, 13500), "lb, in");
            Check(EdbSave.DefaultJacking(new() { Force = "KIP", Length = "IN", Temperature = "F" }) == (216, 27, 13.5), "kip, in");
        });

        yield return ("edb tendons: Linear is type 5 in the .EDB, as ETABS 23.2 saved one, and the harped types have their own numbers", () =>
        {
            Check(Array.IndexOf(EdbModel.TendonSpanTypes, "Linear") == 5 && Array.IndexOf(EdbModel.TendonSpanTypes, "Parabola") == 1 && Array.IndexOf(EdbModel.TendonSpanTypes, "Reverse Parabola") == 2, "the numbers ETABS gives the types");
            Check(EdbModel.TendonSpanTypes[0].Length == 0 && EdbModel.TendonSpanTypes[3] == "Harped One Point" && EdbModel.TendonSpanTypes[4] == "Harped Two Points", "0 is no type; 3 and 4 are the harped ones");
            // CPM_ETABS_SPANS: ETABS's own saves of one tendon with each type; A01 is the Linear one.
            if (Environment.GetEnvironmentVariable("CPM_ETABS_SPANS") is { Length: > 0 } own && Directory.GetFiles(own, "A01*.EDB") is [var linear, ..])
                Check(SlabDefs.Tendons(EdbSave.Open(linear)).Single().Spans.All(s => s.Type == "Linear"), "ETABS's own Linear tendon reads as Linear");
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
            // Numbers to the last digit or two (ETABS's own rounding of the drawing points, which Ahmed counts as the
            // same, 2026-12-04).
            var diffs = ProgramFileDiff.Of(written, theirs, new HashSet<int> { 1, 2, 5, 6, 7, 8, 9, 10, 11 })
                .Where(d => !(d.Ours is { } o && d.Theirs is { } t && double.TryParse(o, System.Globalization.CultureInfo.InvariantCulture, out var a) && double.TryParse(t, System.Globalization.CultureInfo.InvariantCulture, out var b) && Math.Abs(a - b) <= 1e-12 * Math.Max(1, Math.Abs(b)))).ToList();
            Check(diffs.Count == 0, string.Join("; ", diffs.Take(6).Select(d => $"{d.Section} {d.Path}: {d.Ours} | {d.Theirs}")));
        });

        // Request W2 (W04-W10, 2026-12-06): each kind written into W00 with EdbEdits is the record ETABS saved, joints and
        // plan points too (W11's change of strands and stress is the same record written in place).
        var fixedLoss = new SlabDefs.TendonLoss("Fixed", 100000, 150000);
        var both = new SlabDefs.TendonJack("CPM-PTT", "CPM-PTF", 1400000, "Both");
        var reverse = new SlabDefs.TendonSpan(12, 0.1, 0.1, 0.5, 11.35, 11.3, 11.35, "", "Reverse Parabola");
        foreach (var (file, story, z, points, spans, bonded, jack, loss) in new (string, string, double, (string, double, double)[], SlabDefs.TendonSpan[], bool, SlabDefs.TendonJack?, SlabDefs.TendonLoss?)[]
        {
            ("W04-bonded", "LVL 02-TOC", 11.4, [("830", 0, 2.5), ("1027", 12, 2.5)], [reverse], true, both, fixedLoss),
            ("W05-jack-j", "LVL 02-TOC", 11.4, [("830", 0, 2.5), ("1027", 12, 2.5)], [reverse], false, both with { End = "J" }, fixedLoss),
            ("W06-percent", "LVL 02-TOC", 11.4, [("830", 0, 2.5), ("1027", 12, 2.5)], [reverse], false, both, new SlabDefs.TendonLoss("Percent", 5, 10)),
            ("W07-nojack", "LVL 02-TOC", 11.4, [("830", 0, 2.5), ("1027", 12, 2.5)], [reverse], false, null, null),
            ("W08-twospan", "LVL 02-TOC", 11.4, [("830", 0, 2.5), ("1027", 24, 2.5)], [reverse, new SlabDefs.TendonSpan(12, 0, 0, 0.5, 11.35, 11.28, 11.35, "", "Parabola")], false, both, fixedLoss),
            ("W09-threepts", "LVL 02-TOC", 11.4, [("830", 0, 2.5), ("1027", 6, 2.5), ("1046", 6, 8.5)], [reverse], false, both, fixedLoss),
            ("W10-bonded-other-story", "LVL 03-TOC", 16.2, [("830", 0, 2.5), ("1027", 12, 2.5)], [reverse with { ZL = 16.15, ZC = 16.1, ZR = 16.15 }], true, both, fixedLoss),
        })
            yield return ($"edb tendons: {file} written into W00 is the record ETABS 23.2 saved", () =>
            {
                if (!File.Exists(W("W00-pt-defs")) || !File.Exists(W(file))) return;
                var ours = ProgramModel.Open(W("W00-pt-defs"));
                var e = new EdbEdits(ours);
                var joints = points.Select(p => { e.NewPointName = p.Item1; return e.AddJoint(p.Item2, p.Item3, z); }).ToList();
                e.SetTendon("CPM-TEN", story, joints, z, spans, "CPM-T15", 4, bonded, jack, loss, both);
                var written = ProgramModel.Open(ProgramFile.Read(ours.Write()));
                var theirs = ProgramModel.Open(W(file));
                // The tendon list only: the rest of W00 against ETABS's resave differs by its save noise (selection flags,
                // frame meshes), not by the tendon.
                var diffs = ProgramFileDiff.Of(written, theirs, new HashSet<int> { 1, 2, 3, 5, 6, 7, 8, 9, 10, 11 })
                    .Where(d => d.Path.StartsWith("/6/", StringComparison.Ordinal))
                    .Where(d => !(d.Ours is { } o && d.Theirs is { } t && double.TryParse(o, System.Globalization.CultureInfo.InvariantCulture, out var a) && double.TryParse(t, System.Globalization.CultureInfo.InvariantCulture, out var b) && Math.Abs(a - b) <= 1e-12 * Math.Max(1, Math.Abs(b)))).ToList();
                Check(diffs.Count == 0, diffs.Count + ": " + string.Join("; ", diffs.Take(6).Select(d => $"{d.Section} {d.Path}: {d.Ours} | {d.Theirs}")));
            });

        yield return ("edb tendons: a Linear span the Engine draws is saved as type 5 and read back", () =>
        {
            if (!File.Exists(W("W00-pt-defs"))) return;
            var m = EdbSave.Open(W("W00-pt-defs"));
            SlabDefs.SetTendon(m, "CPM-LIN", "LVL 02-TOC", [[0, 2.5], [12, 2.5]], [new SlabDefs.SpanInput(6, 0.05, 0.1, 0.1, 0.1, 0.1, 0.5, "Linear"), new SlabDefs.SpanInput(0, 0.1, 0.12, 0.05, 0, 0, 0.5, "Parabola")], "CPM-T15", 4, false, null, null);
            var output = Path.Combine(Path.GetTempPath(), "cpm-linear-tendon.EDB");
            try
            {
                var r = EdbSave.Save(W("W00-pt-defs"), m, output);
                Check(r.Written && r.Refused.Count == 0, "refused: " + string.Join("; ", r.Refused));
                var spans = ProgramModel.ReadOnly(ProgramFile.Read(output)).Section(4).Items![6].Items!.Single().Field("Spans")!.Items!;
                Check(string.Join(" ", spans.Select(s => s.Items![0].Number)) == "5 1", "types in the file: " + string.Join(" ", spans.Select(s => s.Items![0].Number)));
                Check(SlabDefs.Tendons(EdbSave.Open(output)).Single().Spans[0].Type == "Linear", "read back as Linear");
            }
            finally { File.Delete(output); }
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
                // Every kind of W2 through the Engine: three points over two spans, bonded, J end, percentage losses, and
                // one with no jacking (ETABS's own, W07).
                SlabDefs.SetTendon(m, "CPM-TEN3", "LVL 02-TOC", [[0, 4.5], [6, 4.5], [12, 4.5]], [new SlabDefs.SpanInput(6, 0.05, 0.1, 0.05), new SlabDefs.SpanInput(0, 0.05, 0.12, 0.05, 0, 0)], "CPM-T15", 2, true,
                    new SlabDefs.TendonJack("CPM-PTT", "CPM-PTF", 1400000, "J"), new SlabDefs.TendonLoss("Percent", 5, 10));
                SlabDefs.SetTendon(m, "CPM-TEN4", "LVL 02-TOC", [[0, 5.5], [12, 5.5]], [new SlabDefs.SpanInput(0, 0.05, 0.1, 0.05)], "CPM-T15", 2, false, null, null);
                var more = EdbSave.Save(output, m, output + "3");
                Check(more.Written && more.Refused.Count == 0, "refused: " + string.Join("; ", more.Refused));
                var all = SlabDefs.Tendons(EdbSave.Open(output + "3"));
                var t3 = all.Find(t => t.Name == "CPM-TEN3");
                Check(all.Count == 4 && t3 is { Bonded: true, Spans.Count: 2, Points.Count: 3 } && t3.Jack?.End == "J" && t3.Loss?.Method == "Percent", "read back " + all.Count);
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
