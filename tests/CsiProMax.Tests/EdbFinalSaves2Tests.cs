using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>W05, W06 and W12 of FINALSAVES2 (ETABS 23.2, 2026-12-17): a Linear Direct Integration History case with an
/// arrival time, a tendon deleted, and the base elevation moved with every story by the Story Data form. Each writer's
/// result is compared field by field with ETABS's own save where the share is mounted; the reader's words run everywhere.</summary>
static class EdbFinalSaves2Tests
{
    const string Saves = "/mnt/project-files/pc-captures/tonight/results/FINALSAVES2";
    const string SmallBase = "/mnt/project-files/pc-captures/tonight/bases/00-base.EDB";
    const string TendonBase = "/mnt/project-files/pc-captures/big-test/etabs-saves/run-copy/W01-tendon.EDB";

    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static List<(string Path, string Text)> Fields(Value v, string path = "")
    {
        var list = new List<(string, string)>();
        if (v.Items is null) { list.Add((path, v.Kind is RecordLayouts.Kind.Double or RecordLayouts.Kind.Text or RecordLayouts.Kind.Raw ? Convert.ToHexString(v.Bytes ?? []) : v.Number.ToString())); return list; }
        list.Add((path + "#", v.Items.Count.ToString()));
        for (var i = 0; i < v.Items.Count; i++) list.AddRange(Fields(v.Items[i], path + "/" + (v.Items[i].Name ?? i.ToString())));
        return list;
    }

    static List<string> Differ(Value a, Value b, params string[] skip)
    {
        var (x, y) = (Fields(a).Where(f => !skip.Contains(f.Path)).ToList(), Fields(b).Where(f => !skip.Contains(f.Path)).ToList());
        if (x.Count != y.Count) return [$"{x.Count} and {y.Count} fields"];
        return x.Zip(y).Where(p => p.First != p.Second).Select(p => $"{p.First.Path}: {p.First.Text} | {p.Second.Text}").ToList();
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edb cases: a Linear Direct History case as the reader writes it reads back with its arrival time, steps and damping (W05)", () =>
        {
            var c = new LoadCase
            {
                Name = "CPM-THC",
                Lines =
                [
                    ["TYPE", "\"Linear Direct History\"", "INITCOND", "\"PRESET\""],
                    ["ACCEL", "\"U1\"", "FUNC", "\"RampTH\"", "SF", "1", "ARRIVALTIME", "0.5"],
                    ["NUMBEROUTPUTSTEPS", "20", "OUTPUTSTEPSIZE", "0.01"],
                    ["CONSTDAMP", "0.05"],
                ],
            };
            var d = AnalysisDefs.ReadCase(c);
            Check(d.Type == "Linear Direct History" && d.InitialCase is null, d.Type);
            Check(d.Loads is [{ Kind: "accel", Name: "U1", Function: "RampTH", Factor: 1, Arrival: 0.5 }], "loads");
            Check(d.Steps == 20 && d.StepSize == 0.01 && d.Damping == 0.05, "steps or damping");
        });

        if (File.Exists(SmallBase) && File.Exists($"{Saves}/W05/W05.EDB"))
            yield return ("edb cases: a Linear Direct History case with an arrival time is written as ETABS 23.2 saved CPM-THC (W05)", () =>
            {
                var model = ProgramModel.Open(SmallBase);
                new EdbEdits(model).AddDirectHistoryCase("CPM-THC", [("U1", "RampTH", 1, 0.5)], 20, 0.01);
                model = ProgramModel.Open(ProgramFile.Read(model.Write()));
                var mine = model.Section(6).Items![3].Items!;
                var theirs = ProgramModel.Open($"{Saves}/W05/W05.EDB").Section(6).Items![3].Items!;
                Check(mine.Count == theirs.Count, $"{mine.Count} and {theirs.Count} cases");
                // Every field but the GUID and the run state (W05's save marks every case 10002, its old ones too).
                var differ = Differ(mine[^1], theirs[^1], "/Guid", "/RunState");
                Check(differ.Count == 0, string.Join("; ", differ.Take(8)));
            });

        if (File.Exists(TendonBase) && File.Exists($"{Saves}/W06/W06.EDB"))
            yield return ("edb tendons: deleting the one tendon is written as ETABS 23.2 saved W06 (no tendon list, its joints kept with nothing connected)", () =>
            {
                var model = ProgramModel.Open(TendonBase);
                new EdbEdits(model).DeleteTendon("CPM-TEN", "");
                model = ProgramModel.Open(ProgramFile.Read(model.Write()));
                var theirs = ProgramModel.Open($"{Saves}/W06/W06.EDB");
                Check(model.Section(4).Items![6].Items is null, "the tendon list is not empty");
                var (a, b) = (model.Section(4).Items![0].Items!, theirs.Section(4).Items![0].Items!);
                Check(a.Count == b.Count, "joint count");
                foreach (var k in new[] { 4787, 4788 })
                {
                    var differ = Differ(a[k], b[k], "/Guid");
                    Check(differ.Count == 0, $"joint {k + 1}: " + string.Join("; ", differ.Take(6)));
                }
            });

        if (File.Exists(SmallBase) && File.Exists($"{Saves}/W12/W12.EDB"))
            yield return ("edb stories: the base elevation moves every story, joint, frame, area and story guide with it, as ETABS 23.2's form saved W12", () =>
            {
                var model = ProgramModel.Open(SmallBase);
                new EdbEdits(model).SetBaseElevation(-1000);
                model = ProgramModel.Open(ProgramFile.Read(model.Write()));
                var theirs = ProgramModel.Open($"{Saves}/W12/W12.EDB");
                // The objects (joints, frames, areas) to the last digit, the "Selected" flags of the save aside.
                for (var i = 0; i < 3; i++)
                {
                    var differ = Differ(model.Section(4).Items![i], theirs.Section(4).Items![i]);
                    Check(differ.Count == 0, $"objects list {i}: " + string.Join("; ", differ.Take(6)));
                }
                static Value Tower(ProgramModel v) => v.Section(1).All("Tower").First();
                var t = Differ(Tower(model), Tower(theirs), "/Guid");
                Check(t.Count == 0, "tower: " + string.Join("; ", t.Take(6)));
            });
    }
}
