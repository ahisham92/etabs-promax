using CsiProMax.Assistant.Tools;
using CsiProMax.ProgramFiles;

/// <summary>Merge Joints into the .EDB without the program (every-command test on 00-base: merge_joints wrote nothing
/// and the save said the file held the model; ETABS 23.2 took the merged joint and its plan point out, tonight's E2,
/// Ahmed 2026-12-14). Two joints are added and saved, merged, and saved again: the file must be the file with the one
/// joint added, record for record in the plan points and joints, and a third save changes nothing. Needs
/// CPM_EDB_SAMPLES (edits/00-base.EDB).</summary>
static class EdbMergeJointsTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is not { Length: > 0 } samples || !File.Exists(Path.Combine(samples, "edits", "00-base.EDB"))) yield break;
        yield return ("edb save: merge_joints takes the merged joint and its plan point out of the .EDB, as if it was never added (00-base)", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-mergejoints-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string Run(string name, params (string Tool, string Json)[] steps)
                {
                    var work = Path.Combine(folder, name + ".EDB");
                    File.Copy(Path.Combine(samples, "edits", "00-base.EDB"), work);
                    var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
                    engine.Replace(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work)!.Model, "");
                    var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, folder, engine);
                    ctx.Offer(HandModel.Tools.Values);
                    foreach (var (tool, json) in steps)
                    {
                        if (tool == "SAVE") { var s = engine.SaveIntoOpenedFile() ?? ""; if (!s.StartsWith("Saved", StringComparison.Ordinal)) throw new Exception($"{name} save: {s}"); continue; }
                        ctx.Call(tool, json);
                    }
                    var said = engine.SaveIntoOpenedFile() ?? "";
                    if (!said.StartsWith("Saved", StringComparison.Ordinal)) throw new Exception($"{name} save: {said}");
                    return work;
                }
                var one = Run("one", ("add_joints", """{"points":[[1090,1090]],"stories":["Story2"]}"""));
                var merged = Run("merged", ("add_joints", """{"points":[[1090,1090],[1090.001,1090]],"stories":["Story2"]}"""), ("SAVE", ""),
                    ("merge_joints", """{"joints":["10","11"],"tolerance":0.01}"""));
                var (a, b) = (ProgramModel.Open(ProgramFile.Read(one)), ProgramModel.Open(ProgramFile.Read(merged)));
                foreach (var (section, list, what) in new[] { (3, 0, "plan points"), (4, 0, "joints") })
                {
                    var (x, y) = (a.Section(section).Items![list].Items!, b.Section(section).Items![list].Items!);
                    if (x.Count != y.Count) throw new Exception($"{what}: {y.Count}, the file with one joint added {x.Count}");
                    for (var i = 0; i < x.Count; i++)
                        for (var k = 0; k < (x[i].Items?.Count ?? 0); k++)
                            if (x[i].Items![k].Name != "Guid" && !Same(x[i].Items![k], y[i].Items![k])) throw new Exception($"{what}: record {i + 1} field {k} ({x[i].Items![k].Name}) differs");
                }
                var again = EdbSave.Save(merged, EdbSave.Open(merged), merged + ".2.EDB");
                if (again.Refused.Count > 0 || again.Edits.Count > 0) throw new Exception("third save: " + string.Join(" | ", again.Refused.Concat(again.Edits)));
            }
            finally { Directory.Delete(folder, true); }
        });
    }

    static bool Same(Value a, Value b) =>
        a.Bytes.AsSpan().SequenceEqual(b.Bytes) && (a.Items?.Count ?? -1) == (b.Items?.Count ?? -1) && (a.Items is null || a.Items.Zip(b.Items!).All(p => p.First.Name == "Guid" || Same(p.First, p.Second)));
}
