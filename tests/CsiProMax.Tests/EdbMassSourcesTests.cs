using CsiProMax.Lateral;
using CsiProMax.ProgramFiles;

/// <summary>A second mass source with its mass centroid moved, written into 00-base's .EDB as ETABS 23.2 saved tonight's
/// E1 (2026-12-14: CPM-MS3, elements and added mass, moved 0.031 and 0.047), and the default changed then the source
/// deleted. Needs CPM_EDB_SAMPLES and CPM_TONIGHT.</summary>
static class EdbMassSourcesTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is not { Length: > 0 } samples || Environment.GetEnvironmentVariable("CPM_TONIGHT") is not { Length: > 0 } tonight
            || !File.Exists(Path.Combine(tonight, "E1", "E1.EDB"))) yield break;
        yield return ("edb save: a second mass source with its centroid moved, as ETABS saved tonight's E1", () =>
        {
            var copy = Path.Combine(Path.GetTempPath(), "cpm-ms-" + Guid.NewGuid().ToString("N") + ".EDB");
            File.Copy(Path.Combine(samples, "edits", "00-base.EDB"), copy);
            var output = copy + ".out.EDB";
            try
            {
                var model = EdbSave.Open(copy);
                var first = MassSource.All(model)[0];
                MassSource.WriteAll(model, [first, new MassSource("CPM-MS3", true, true, [], Move: true, MoveX: 0.031, MoveY: 0.047) { IsDefault = false }]);
                var r = EdbSave.Save(copy, model, output);
                if (!r.Written) throw new Exception("not written: " + string.Join(" | ", r.Refused));
                List<CsiProMax.ProgramFiles.Value> Sources(string f) => ProgramModel.ReadOnly(ProgramFile.Read(f)).Section(1).Items![5].Items!;
                var (ours, theirs) = (Sources(output), Sources(Path.Combine(tonight, "E1", "E1.EDB")));
                if (ours.Count != 2 || theirs.Count != 2) throw new Exception($"{ours.Count} / {theirs.Count} sources");
                for (var k = 0; k < 15; k++)
                {
                    var (a, b) = (ours[1].Items![k], theirs[1].Items![k]);
                    if (a.Kind == CsiProMax.ProgramFiles.RecordLayouts.Kind.Double ? a.Double != b.Double : !a.Bytes.AsSpan().SequenceEqual(b.Bytes) && (a.Items?.Count ?? 0) != (b.Items?.Count ?? 0))
                        throw new Exception($"CPM-MS3 field {k}: {a.Double} {a.Number} / {b.Double} {b.Number}");
                }
                // Made the default, then deleted: MsSrc1 the default again (E4, E5).
                var m2 = EdbSave.Open(output);
                var all = MassSource.All(m2);
                MassSource.WriteAll(m2, [all[0] with { IsDefault = false }, all[1] with { IsDefault = true }]);
                var r2 = EdbSave.Save(output, m2, output + ".2.EDB");
                if (!r2.Written) throw new Exception("default not written: " + string.Join(" | ", r2.Refused));
                var s2 = Sources(output + ".2.EDB");
                if (s2[0].Items![11].Number != 0 || s2[1].Items![11].Number != 1) throw new Exception("default flags " + s2[0].Items![11].Number + " " + s2[1].Items![11].Number);
                var m3 = EdbSave.Open(output + ".2.EDB");
                MassSource.WriteAll(m3, [MassSource.All(m3)[0] with { IsDefault = true }]);
                var r3 = EdbSave.Save(output + ".2.EDB", m3, output + ".3.EDB");
                if (!r3.Written) throw new Exception("delete not written: " + string.Join(" | ", r3.Refused));
                var s3 = Sources(output + ".3.EDB");
                if (s3.Count != 1 || s3[0].Items![11].Number != 1) throw new Exception("after delete: " + s3.Count);
            }
            finally { foreach (var f in new[] { copy, output, output + ".2.EDB", output + ".3.EDB" }) File.Delete(f); }
        });
    }
}
