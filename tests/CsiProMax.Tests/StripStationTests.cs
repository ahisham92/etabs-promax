using CsiProMax.ProgramFiles;
/// <summary>The design stations of a strip whose end stands where no column does (Ahmed 2026-12-06: the every-button
/// test's CPM-STRIP was refused). The rule is read from SAFE 23.01's own saves, whose strips end at slab edges as well
/// as at columns, with the same station records as ETABS 23.2: set CPM_SAFE23_FDB to the folder of those .FDB files
/// (pc-captures/safe-samples/fdb-v23.01; client files, read where they are and never copied into the repo).</summary>
static class StripStationTests
{
    public static IEnumerable<(string, Action)> All()
    {
        // ETABS 23.2's strips, columns at both ends (501: a column half way; 121: none between).
        yield return ("strip stations: a strip between two columns, with one more half way, numbers its supports and spans as ETABS saves them", () =>
        {
            Check(Text(EdbEdits.StripStationNumbers([6, 0, 0, 6, 0, 0, 6])) == "1 -1 1|0 1 1|0 1 1|2 1 2|0 2 2|0 2 2|3 2 3", "between columns");
            Check(Text(EdbEdits.StripStationNumbers([6, 0, 2, 0, 6])) == "1 -1 1|0 1 1|0 1 1|0 1 1|2 1 2", "two columns");
            // SAFE 23.01: a column at the start and a free end (CSA2), a column part way (CSA4), none at all (SA6).
            Check(Text(EdbEdits.StripStationNumbers([6, 0, 0, 3])) == "1 -1 -1|0 -1 -1|0 -1 -1|0 -1 -1", "a free end");
            Check(Text(EdbEdits.StripStationNumbers([6, 2, 0, 6, 2, 0, 3])) == "1 -1 1|0 1 1|0 1 1|2 1 -1|0 -1 -1|0 -1 -1|0 -1 -1", "a column part way");
            Check(Text(EdbEdits.StripStationNumbers([3, 2, 0, 3])) == "0 -1 -1|0 -1 -1|0 -1 -1|0 -1 -1", "no column");
        });

        if (Environment.GetEnvironmentVariable("CPM_SAFE23_FDB") is not { Length: > 0 } folder || !Directory.Exists(folder)) yield break;
        yield return ("strip stations: SAFE 23.01's strips with free ends follow the rule the .EDB writer uses", () =>
        {
            var seen = 0;
            foreach (var path in Directory.GetFiles(folder, "*.FDB").OrderBy(p => p))
            {
                var model = ProgramModel.Open(path);
                foreach (var strip in model.Section(4).Items![5].Items ?? [])
                {
                    var f = strip.Items!;
                    var name = Path.GetFileName(path) + " " + f[0].Text;
                    var segments = f[5].Items ?? [];
                    if (segments.Count != 1) continue;
                    var g = segments[0].Items!;
                    var stations = g[11].Items ?? [];
                    var marks = stations.Select(s => (int)s.Items![7].Number).ToList();
                    // Skip what the writer refuses: another kind of support (mark 7) and a free end a column stands close
                    // to (span 0: B1 060001 CSA1, B1 061530 SA5).
                    if (marks.Contains(7) || stations.Any(s => s.Items![5].Number == 0 || s.Items[6].Number == 0)) continue;
                    seen++;
                    var length = g[4].Double;
                    var spacing = f[13].Double;
                    Check(marks[0] is 3 or 6 && marks[^1] is 3 or 6, name + ": an end neither free nor at a column");
                    var read = string.Join("|", stations.Select(s => $"{s.Items![4].Number} {s.Items[5].Number} {s.Items[6].Number}"));
                    Check(Text(EdbEdits.StripStationNumbers(marks)) == read, $"{name}: {read} read, {Text(EdbEdits.StripStationNumbers(marks))} by the rule");
                    // Between break points (all marks but 0), equal parts no longer than the spacing; each station cut
                    // at the same distance before and after it, free ends too.
                    var d = stations.Select(s => s.Items![0].Double).ToList();
                    Check(Math.Abs(d[0]) < 1e-9 && Math.Abs(d[^1] - length) < 1e-9, name + ": the ends are not at 0 and the length");
                    var breaks = Enumerable.Range(0, marks.Count).Where(k => marks[k] != 0).ToList();
                    for (var k = 1; k < breaks.Count; k++)
                    {
                        var gap = d[breaks[k]] - d[breaks[k - 1]];
                        var parts = (int)Math.Ceiling(gap / spacing - 1e-9);
                        Check(breaks[k] - breaks[k - 1] == parts, $"{name}: {breaks[k] - breaks[k - 1]} parts from {d[breaks[k - 1]]}, {parts} by the rule");
                        for (var p = breaks[k - 1] + 1; p < breaks[k]; p++)
                            Check(Math.Abs(d[p] - d[p - 1] - gap / parts) < 1e-6, $"{name}: unequal parts at {d[p]}");
                    }
                    var offset = d[0] - stations[0].Items![8].Items![0].Double;
                    for (var k = 0; k < stations.Count; k++)
                        Check(Math.Abs(d[k] - stations[k].Items![8].Items![0].Double - offset) < 1e-9 && Math.Abs(stations[k].Items![9].Items![0].Double - d[k] - offset) < 1e-9,
                            $"{name}: the cuts at {d[k]} are not {offset} either side");
                }
            }
            // OF00-B1 061530's CSA1-CSA5, SA3, SA4, SA6 and the two MX00 files' CSA1.
            Check(seen >= 10, $"only {seen} SAFE strips with one segment read");
        });
    }

    static string Text(List<(long Support, long Left, long Right)> numbers) => string.Join("|", numbers.Select(n => $"{n.Support} {n.Left} {n.Right}"));

    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }
}
