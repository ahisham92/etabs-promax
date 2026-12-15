using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>A new object under the label of an object deleted in the same save (EdbEdits.FreedLabels). The every-command
/// rerun on 00-base (2026-12-15) refused define_rebar_size's save over "new area F1 at Story2: ... label F1, which another
/// bay has": the field steps had put the model back, so F1 was the old floor again while the file's F1 was a floor the
/// steps had drawn on CPM-Roof, deleted in the same save. Needs CPM_EDB_SAMPLES (edits/00-base.EDB).</summary>
static class EdbFreedLabelTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is not { Length: > 0 } samples || !File.Exists(Path.Combine(samples, "edits", "00-base.EDB"))) yield break;
        var baseFile = Path.Combine(samples, "edits", "00-base.EDB");
        // 00-base's one floor F1 (Story2) deleted and another drawn on Story1: the Engine gives it F1, the label the delete
        // freed, as ETABS gives the lowest free label.
        yield return ("edb save: a floor deleted and another drawn under its freed label F1, in one save, is written (00-base)", () =>
        {
            var file = EdbRerun1Tests.Run(baseFile, "freed", ("delete_objects", """{"areas":["F1@Story2"]}"""),
                ("add_slabs", """{"outlines":[[[6000,6000],[12000,6000],[12000,12000],[6000,12000]]],"stories":["Story1"],"section":"SLAB200"}"""));
            var back = EdbSave.Open(file);
            if (back.Areas.Find(a => a.Label == "F1") is not { } f1 || !f1.PointNames.Select(n => back.Point(n)!).All(p => p.X >= 6000 && p.Y >= 6000))
                throw new Exception("F1 is not the new floor: " + string.Join(", ", back.Areas.Select(a => a.Label + " " + string.Join(" ", a.PointNames))));
            if (back.Areas.Count(a => a.Kind != AreaKind.Wall) != 1 || back.AreaAssigns.Find(a => a.Label == "F1")?.Story != "Story1") throw new Exception("one floor F1 on Story1 was expected");
            var again = EdbSave.Save(file, back, file + ".2.EDB");
            if (again.Refused.Count > 0 || again.Edits.Count > 0) throw new Exception("a save after: " + string.Join(" | ", again.Refused.Concat(again.Edits)));
        });
    }
}
