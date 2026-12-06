using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Reverse Frame Connectivity written straight into the .EDB (every-button test 2026-12-06: reverse_frames refused on
/// Ahmed's run copy). ETABS 23.2's own saves X01 (beam B612 alone on its bay) and X02 (B1 at LVL 02-TOC, its bay shared
/// with two other stories), both from V01-steel-angle. Needs the big-test folder (CPM_BIG_TEST).
/// </summary>
static class EdbSaveReverseTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        var folder = Environment.GetEnvironmentVariable("CPM_BIG_TEST");
        if (string.IsNullOrEmpty(folder)) yield break;
        var saves = Path.Combine(folder, "etabs-saves", "run-copy");
        var v01 = Path.Combine(saves, "V01-steel-angle.EDB");

        foreach (var (file, frame) in new[] { ("X01-reverse-beam", "711"), ("X02-reverse-shared", "1381") })
            yield return ($"edb save reverse: frame {frame} reversed record for record as ETABS saved {file}", () =>
            {
                if (!File.Exists(v01)) return;
                var model = ProgramModel.Open(v01);
                new EdbEdits(model).ReverseFrame(frame);
                var output = Path.Combine(Path.GetTempPath(), "cpm-" + file + ".EDB");
                model.Write(output);
                // Sections 3 (bays) and 4 (objects); ETABS's table save also gave a frame section a concrete record (section 2).
                var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(Path.Combine(saves, file + ".EDB")), new HashSet<int> { 9, 10, 11 })
                    .Where(d => d.Section is 3 or 4).ToList();
                File.Delete(output);
                Check(diffs.Count == 0, diffs.Count + ": " + string.Join(" | ", diffs.Take(8).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}")));
            });

        yield return ("edb save reverse: reverse_frames on a beam alone on its label and on one whose label other stories share", () =>
        {
            if (!File.Exists(v01)) return;
            var model = EdbSave.Open(v01);
            var (b612, b1) = (model.Line("B612")!, model.Line("B1")!);
            var (i612, j612, i1, j1) = (b612.PointI, b612.PointJ, b1.PointI, b1.PointJ);
            var one = ModelOps.Reverse(model, new ModelOps.Obj(true, "B612", "LVL 02-TOC"));
            var two = ModelOps.Reverse(model, new ModelOps.Obj(true, "B1", "LVL 02-TOC"));
            var output = Path.Combine(Path.GetTempPath(), "cpm-reverse-save.EDB");
            var r = EdbSave.Save(v01, model, output);
            Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
            var back = EdbSave.Open(output);
            File.Delete(output);
            Check(back.Line(one.Label) is { } l1 && l1.PointI == j612 && l1.PointJ == i612, "B612 not reversed");
            Check(two.Label != "B1" && back.Line(two.Label) is { } l2 && l2.PointI == j1 && l2.PointJ == i1 && back.LineAssigns.Count(a => a.Label == two.Label) == 1, "B1 at LVL 02-TOC not reversed under " + two.Label);
            Check(back.Line("B1") is { } k && k.PointI == i1 && back.LineAssigns.Count(a => a.Label == "B1") == 2, "B1's other stories changed");
        });
    }
}
