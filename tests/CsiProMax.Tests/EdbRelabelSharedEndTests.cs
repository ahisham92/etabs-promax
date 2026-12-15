using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>Auto Relabel All that gives a beam the label of another beam on the same end (every-command rerun on the run
/// copy 2026-12-15: the file's B38 on 1-5 became B82, and the file's B82 on 7-5 became B45). The writer read B82 as a
/// beam whose I end moved from 7 to 1 and refused "frame label B38 on two bays after the relabel". A relabelled beam is no
/// end move. Needs ETABS 23.2's 00-base (tonight's bases, or the samples' edits/00-base.EDB).</summary>
static class EdbRelabelSharedEndTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static string? Base() => new[] { "/mnt/project-files/pc-captures/tonight/bases/00-base.EDB", "/tmp/models/etabs-small-00-base.EDB",
        Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is { Length: > 0 } s ? Path.Combine(s, "edits", "00-base.EDB") : "" }.FirstOrDefault(File.Exists);

    public static IEnumerable<(string, Action)> All()
    {
        if (Base() is not { } source) yield break;
        yield return ("edb save: two beams on one end that swap labels (Auto Relabel All) are relabelled, not an end moved (00-base)", () =>
        {
            var file = EdbSave.Open(source);
            var beams = file.Lines.Where(l => l.Kind == LineKind.Beam && l.StoriesBelowI == 0).ToList();
            string Stories(LineObject l) => string.Join("|", file.LineAssigns.Where(a => a.Label == l.Label).Select(a => a.Story).Order(StringComparer.Ordinal));
            var (a, b) = beams.SelectMany(x => beams.Where(y => y.Label != x.Label && y.PointJ == x.PointJ && y.PointI != x.PointI && Stories(x) == Stories(y)).Select(y => (x, y))).First();
            var target = E2kReader.Read(E2kWriter.Write(file));
            ModelOps.RenameLabels(target, new Dictionary<string, string> { [a.Label] = b.Label, [b.Label] = a.Label }, new Dictionary<string, string>());
            Check(target.Line(b.Label)!.PointI == a.PointI && target.Line(a.Label)!.PointI == b.PointI, "the labels did not swap");
            var output = Path.Combine(Path.GetTempPath(), "cpm-relabel-shared-end-" + Guid.NewGuid().ToString("N")[..8] + ".EDB");
            try
            {
                var r = EdbSave.Save(source, target, output);
                Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                Check(!r.Edits.Any(e => e.StartsWith("move end", StringComparison.Ordinal)), "an end move: " + string.Join(" | ", r.Edits));
                var back = EdbSave.Open(output);
                Check(back.Line(b.Label)!.PointI == a.PointI && back.Line(a.Label)!.PointI == b.PointI, $"{a.Label} and {b.Label} are not swapped in the file");
                var left = EdbSave.Differences(back, target).Where(d => !d.Contains("File saved as")).ToList();
                Check(left.Count == 0, "differs: " + string.Join(" | ", left.Take(6)));
            }
            finally { File.Delete(output); }
        });
    }
}
