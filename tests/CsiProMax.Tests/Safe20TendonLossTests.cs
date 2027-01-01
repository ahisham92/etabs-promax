using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// A SAFE 20.1 tendon's strands, jacking stress and losses, from Ehab's saves (issue 784, 2026-12-21): tendon-new.FDB (RC-PN
/// with one drawn tendon: 2 strands, 216000 psi, Fixed losses), tendon-2.FDB (4 strands, 200000 psi) and tendon-loss.FDB
/// (Detailed losses with SAFE's defaults). The Engine reads each, and the change put on tendon-new and saved gives his
/// file. Needs CPM_SAFE20_OWN = the saves folder.
/// </summary>
static class Safe20TendonLossTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is not { Length: > 0 } folder) yield break;
        var start = Path.Combine(folder, "tendon-new.FDB");
        if (!File.Exists(start)) yield break;
        foreach (var save in new[] { "tendon-2", "tendon-loss" })
        {
            var theirs = Path.Combine(folder, save + ".FDB");
            if (!File.Exists(theirs)) continue;
            yield return ($"safe20 tendon: {save}'s strands, jacking and losses written into tendon-new as SAFE 20.1 saved them", () =>
            {
                var was = SlabDefs.Tendons(EdbSave.Open(start)).Single();
                Check(was.Strands == 2 && was.Jack?.Stress == 216000 && was.Jack.End == "J" && was.Loss?.Method == "Fixed" && was.Loss.Stressing == 27000 && was.Loss.LongTerm == 13500,
                    $"tendon-new reads {was.Strands} strands, {was.Jack}, {was.Loss}");
                var his = SlabDefs.Tendons(EdbSave.Open(theirs)).Single();
                if (save == "tendon-2") Check(his.Strands == 4 && his.Jack?.Stress == 200000 && his.Loss?.Method == "Fixed", $"tendon-2 reads {his.Strands}, {his.Jack}, {his.Loss}");
                else Check(his.Loss is { Method: "Detailed", Curvature: 0.15, Wobble: 0.001, AnchorSlip: 0.25, Creep: 5400, Shrinkage: 5400, Relaxation: 2700 }, $"tendon-loss reads {his.Loss}");
                // His tendon's lines in place of tendon-new's: strands and jacking (TENDONASSIGN, TENDONLOAD "Loads") and losses.
                var text = CsiProMax.E2k.E2kWriter.Write(EdbSave.Open(start));
                var hisText = CsiProMax.E2k.E2kWriter.Write(EdbSave.Open(theirs));
                foreach (var head in new[] { "TENDONASSIGN ", "TENDONLOAD " })
                {
                    var mine = text.Split('\n').Where(l => l.TrimStart().StartsWith(head, StringComparison.Ordinal)).ToList();
                    var theirsLines = hisText.Split('\n').Where(l => l.TrimStart().StartsWith(head, StringComparison.Ordinal)).ToList();
                    Check(mine.Count == theirsLines.Count && mine.Count > 0, head + "lines");
                    for (var i = 0; i < mine.Count; i++) text = text.Replace(mine[i], theirsLines[i]);
                }
                var model = CsiProMax.E2k.E2kReader.Read(text);
                Safe20TendonDrawTests.AreaTables(EdbSave.Open(start), model);
                model.Target = ProgramOptions.Safe;
                Check(SlabDefs.Tendons(model).Single() is var t && t.Strands == his.Strands && t.Loss == his.Loss, "the Engine's tendon takes his values");
                var output = Path.Combine(Path.GetTempPath(), $"cpm-safe20-{save}.FDB");
                try
                {
                    var r = EdbSave.Save(start, model, output);
                    Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                    var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(theirs), new HashSet<int> { 1, 3, 6, 8, 9, 10, 11 });
                    Check(diffs.Count == 0, string.Join(" | ", diffs.Take(6).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}")));
                }
                finally { File.Delete(output); }
            });
        }
    }
}
