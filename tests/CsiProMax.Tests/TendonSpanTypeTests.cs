using System.Globalization;
using System.Text.Json;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// The eleven profiles of ETABS 23.2's Tendon Vertical Profile form. ETABS saved one tendon of 12 m with each (A 1.1 m, B 1.3 m, C 5.7 m, D 7.9 m; 60, 140,
/// 130 and 80 mm under the slab top, 2026-12-31): the heights below are its own drawing points, and CPM_ETABS_SPANS is the folder with the saves.
/// </summary>
static class TendonSpanTypeTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static SlabDefs.TendonSpan Span(string type) => new(12000, 1100 / 12000.0, 1300 / 12000.0, 0.475, -60, SlabDefs.SpanColumns(type).Contains('C') ? -140 : -70, -80, "", type, 7900 / 12000.0, type == "Harped Two Points" ? -130 : null);

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("tendon span types: the page draws each of the eleven as the Core does", () =>
        {
            var js = SapTableFormatTests.Node(HistorySpectraTests.Const("tvCalc") + "\nconsole.log(JSON.stringify(" + JsonSerializer.Serialize(SlabDefs.SpanTypes) + ".map(type => [0, 400, 1100, 3000, 5700, 7000, 7900, 9000, 10700, 11500, 12000].map(x => tvCalc.depth({type, length: 12000, a: 1100 / 12000, b: 1300 / 12000, c: 0.475, d: 7900 / 12000, depth_left: 60, depth_low: 140, depth_d: 130, depth_right: 80}, x)))));");
            if (js.Length == 0) return;
            var rows = JsonDocument.Parse(js).RootElement;
            for (var i = 0; i < SlabDefs.SpanTypes.Length; i++)
            {
                var at = 0;
                foreach (var x in new[] { 0, 400, 1100, 3000, 5700, 7000, 7900, 9000, 10700, 11500, 12000 })
                {
                    var (page, core) = (rows[i][at++].GetDouble(), -SlabDefs.SpanZ(Span(SlabDefs.SpanTypes[i]), x));
                    Check(Math.Abs(page - core) < 1e-9, $"{SlabDefs.SpanTypes[i]} at {x}: the page {page}, the Core {core}");
                }
            }
        });

        yield return ("tendon span types: each goes through the text and the tool's checks with its own columns", () =>
        {
            foreach (var type in SlabDefs.SpanTypes)
            {
                var words = SlabDefs.SpanWords(Span(type), v => v.ToString("R", CultureInfo.InvariantCulture)).ToList();
                var want = "L " + string.Concat(SlabDefs.SpanColumns(type).Select(c => c + " ")) + "ZL " + (SlabDefs.SpanColumns(type).Contains('C') ? "ZC " : "") + (type == "Harped Two Points" ? "ZD " : "") + "ZR";
                Check(string.Join(" ", words.Where((_, i) => i % 2 == 0)) == want, $"{type}: {string.Join(" ", words)}");
                Check(EdbModel.TendonSpanTypes.Contains(type), type + " has no number");
            }
            Check(Array.IndexOf(EdbModel.TendonSpanTypes, "Linear") == 5, "Linear is 5 in ETABS 23.2's file");
        });

        var folder = Environment.GetEnvironmentVariable("CPM_ETABS_SPANS") ?? "";
        if (!Directory.Exists(folder)) yield break;
        yield return ("tendon span types: ETABS 23.2's saves read as its own text, and the Engine draws each where ETABS did (CPM_ETABS_SPANS)", () =>
        {
            var seen = new HashSet<string>();
            foreach (var file in Directory.GetFiles(folder, "*.EDB").Order(StringComparer.Ordinal))
            {
                static List<string> Lines(string text) => [.. text.Split('\n').Select(l => string.Join(" ", CsiProMax.E2k.E2kText.Tokenize(l).Select(w => CsiProMax.E2k.E2kText.TryNumber(w, out var v) ? v.ToString("G6", CultureInfo.InvariantCulture) : w))).Where(l => l.StartsWith("TENDON", StringComparison.Ordinal)).Select(l => l.Replace("DATUMOFFSET -0", "DATUMOFFSET 0"))];
                var (ours, theirs) = (Lines(EdbModel.E2k(ProgramFile.Read(file))), Lines(File.ReadAllText(Path.ChangeExtension(file, ".e2k"))));
                Check(theirs.Count > 3 && !theirs.Except(ours).Any() && !ours.Except(theirs).Any(), $"{Path.GetFileName(file)}: ETABS {string.Join(" | ", theirs.Except(ours))}; the Engine {string.Join(" | ", ours.Except(theirs))}");
                foreach (var record in ProgramModel.ReadOnly(ProgramFile.Read(file)).Section(4).Items![6].Items!)
                {
                    var at = 0;
                    var (spans, drawn) = (record.Field("Spans")!.Items!, record.Field("Drawing")!.Items!);
                    var curves = record.Field("Curves")!.Items!;
                    double Run(Value c) => Math.Sqrt(Math.Pow(c.Items![4].Items![1].Double - c.Items[4].Items![0].Double, 2) + Math.Pow(c.Items[5].Items![1].Double - c.Items[5].Items![0].Double, 2));
                    var turns = Enumerable.Range(1, curves.Count - 1).Select(i => curves.Take(i).Sum(Run)).ToList();
                    var from = 0.0;
                    for (var k = 0; k < spans.Count; k++)
                    {
                        var s = spans[k].Items!;
                        var type = EdbModel.TendonSpanTypes[(int)s[0].Number];
                        seen.Add(type);
                        var span = new SlabDefs.TendonSpan(s[1].Double, s[2].Double, s[3].Double, s[4].Double, s[6].Double, s[7].Double, s[9].Double, "", type, s[5].Double, s[8].Double);
                        // The point over a support is the end of the span before it.
                        foreach (var x in SlabDefs.SpanSteps(span, 609.6, turns.Select(v => v - from)).Skip(k == 0 ? 0 : 1))
                            Check(at < drawn.Count && Math.Abs(from + x - drawn[at].Field("RD")!.Double * record.Field("Length")!.Double) < 1e-3 && Math.Abs(SlabDefs.SpanZ(span, x) - drawn[at++].Field("Z")!.Double) < 2e-3, $"{Path.GetFileName(file)} {type} at {x}: {SlabDefs.SpanZ(span, x)}, ETABS {drawn[Math.Min(at, drawn.Count) - 1].Field("Z")!.Double}");
                        from += span.Length;
                    }
                    Check(at == drawn.Count, $"{Path.GetFileName(file)}: {at} drawing points, ETABS {drawn.Count}");
                }
            }
            Check(seen.Count == 11, $"{seen.Count} types in the folder");
        });

        yield return ("tendon span types: each of ETABS's saves, made by the Engine from the one before it, is ETABS's own record (CPM_ETABS_SPANS)", () =>
        {
            // F1 is A11 with a support added at mid span.
            var files = Directory.GetFiles(folder, "A*.EDB").Concat(Directory.GetFiles(folder, "F1.EDB")).Order(StringComparer.Ordinal).ToList();
            var to = Path.Combine(Path.GetTempPath(), "cpm-span-" + Guid.NewGuid().ToString("N")[..8] + ".EDB");
            static List<string> Values(string file)
            {
                var all = new List<string>();
                void Walk(Value v, string at)
                {
                    if (v.Items is { } items) for (var i = 0; i < items.Count; i++) Walk(items[i], at + "/" + i);
                    else all.Add(at + " " + (v.Kind == RecordLayouts.Kind.Double ? (v.Double + 0.0).ToString("G6", CultureInfo.InvariantCulture) : v.Kind == RecordLayouts.Kind.Text ? v.Text : v.Number));
                }
                Walk(ProgramModel.ReadOnly(ProgramFile.Read(file)).Section(4).Items![6].Items!.Single(), "");
                return all;
            }
            var wrong = new List<string>();
            try
            {
                for (var i = 1; i < files.Count; i++)
                {
                    var r = EdbSave.Save(files[i - 1], EdbSave.Open(files[i]), to);
                    Check(r.Written && r.Refused.Count == 0, Path.GetFileName(files[i]) + " refused: " + string.Join("; ", r.Refused));
                    var (ours, theirs) = (Values(to), Values(files[i]));
                    // The last two lists hold the beams and the slab under each span for the form's picture, which ETABS finds again once the spans are others.
                    if (Path.GetFileName(files[i])[0] != 'A') foreach (var list in new[] { ours, theirs }) list.RemoveAll(x => x.StartsWith("/25/", StringComparison.Ordinal) || x.StartsWith("/26/", StringComparison.Ordinal));
                    if (!ours.SequenceEqual(theirs)) wrong.Add($"{Path.GetFileName(files[i])}: ETABS {string.Join(" | ", theirs.Except(ours).Take(5))}; the Engine {string.Join(" | ", ours.Except(theirs).Take(5))}");
                }
            }
            finally { File.Delete(to); }
            Check(wrong.Count == 0, string.Join("\n", wrong));
        });
    }
}
