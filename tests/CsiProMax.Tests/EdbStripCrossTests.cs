using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>A strip that beams cross is saved into the .EDB, each crossing a station of mark 4 numbered as a support,
/// as ETABS 23.2 saved N06 on the run copy (beams B591, B606, B36, B10 and B73 of its level crossing it). The 0.4.115
/// every-command test refused define_strip on 00-base "a strip that a beam crosses". Needs CPM_EDB_SAMPLES.</summary>
static class EdbStripCrossTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is not { Length: > 0 } samples || !File.Exists(Path.Combine(samples, "edits", "00-base.EDB"))) yield break;
        yield return ("edb save strip: a strip that a beam crosses breaks there with mark 4, as N06", () =>
        {
            var copy = Path.Combine(Path.GetTempPath(), "cpm-stripcross-" + Guid.NewGuid().ToString("N") + ".EDB");
            var output = copy + ".out.EDB";
            File.Copy(Path.Combine(samples, "edits", "00-base.EDB"), copy);
            try
            {
                var model = EdbSave.Open(copy);
                // Along y = 3 m on Story2: the beam on grid x = 6 m crosses it half way.
                SlabDefs.SetStrip(model, "CPM-XS", "Story2", "A", [new double[] { 0, 3000 }, new double[] { 12000, 3000 }], 1000, 1000);
                var r = EdbSave.Save(copy, model, output);
                if (!r.Written) throw new Exception("not written: " + string.Join(" | ", r.Refused));
                var strip = ProgramModel.Open(output).Section(4).Items![5].Items!.Single(x => x.Field("Name")?.Text == "CPM-XS");
                var stations = strip.Items![5].Items![0].Items![11].Items!.Select(s => s.Items!).ToList();
                var cross = stations.FirstOrDefault(s => Math.Abs(s[0].Double - 6000) < 1e-6) ?? throw new Exception("no station at the crossing beam");
                if (cross[7].Number != 4) throw new Exception("crossing mark " + cross[7].Number);
                if (cross[4].Number < 1 || cross[6].Number != cross[4].Number) throw new Exception($"crossing not numbered as a support: {cross[4].Number} {cross[5].Number} {cross[6].Number}");
                var again = EdbSave.Save(output, EdbSave.Open(output), output + ".2.EDB");
                if (again.Refused.Count != 0 || again.Edits.Count != 0) throw new Exception("second save: " + string.Join(" | ", again.Refused.Concat(again.Edits)));
            }
            finally { foreach (var f in new[] { copy, output, output + ".2.EDB" }) File.Delete(f); }
        });
    }
}
