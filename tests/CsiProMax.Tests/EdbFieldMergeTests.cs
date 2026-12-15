using CsiProMax.ProgramFiles;

/// <summary>merge_joints as the field steps run it (every-command rerun on 00-base, 2026-12-15): two joints of their own on
/// a story (add_joints), saved, then merged and saved again. The old step merged two bare plan points, which the .EDB has
/// no place for, and the save wrote nothing (a silent drop of point 28 at 12040, 12040). Needs CPM_EDB_SAMPLES
/// (edits/00-base.EDB).</summary>
static class EdbFieldMergeTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is not { Length: > 0 } samples || !File.Exists(Path.Combine(samples, "edits", "00-base.EDB"))) yield break;
        var baseFile = Path.Combine(samples, "edits", "00-base.EDB");
        yield return ("edb save: merge_joints of two joints drawn on a story is written (00-base, the field step's place)", () =>
        {
            var file = EdbRerun1Tests.Run(baseFile, "merge", ("add_joints", """{"points":[[12040,12040],[12040.001,12040]],"stories":["Story2"]}"""), ("SAVE", ""),
                ("merge_joints", """{"joints":["10","11"],"tolerance":0.01}"""));
            var back = EdbSave.Open(file);
            var at = back.Points.Where(p => Math.Abs(p.Y - 12040) < 0.001 && Math.Abs(p.X - 12040) < 0.01).Select(p => p.Name).ToList();
            if (at is not ["10"]) throw new Exception("not one plan point at 12040, 12040: " + string.Join(", ", at));
            var again = EdbSave.Save(file, back, file + ".2.EDB");
            if (again.Refused.Count > 0 || again.Edits.Count > 0) throw new Exception("a save after: " + string.Join(" | ", again.Refused.Concat(again.Edits)));
        });
    }
}
