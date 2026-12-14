using CsiProMax.ProgramFiles;

/// <summary>Changes learnt from tonight's ETABS 23.2 saves (pc-captures/tonight/results E1-E5, 2026-12-14, Ahmed's PC):
/// each is made on the save before with the Engine's writer and compared with the program's own save, record by
/// record, in the sections it touches. Needs CPM_TONIGHT (the results folder).</summary>
static class EdbTonightAreasTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_TONIGHT") is not { Length: > 0 } root || !File.Exists(Path.Combine(root, "E2", "E2.EDB"))) yield break;
        ProgramModel Save(string e) => ProgramModel.ReadOnly(ProgramFile.Read(Path.Combine(root, e, e + ".EDB")));
        yield return ("edb tonight: a second temperature load in the same pattern is a second record after the first (E1 -> E2, B5)", () =>
        {
            var (e1, e2) = (Save("E1"), Save("E2"));
            var frame = e1.Section(4).Items![1].Items![34];
            var name = frame.Field("Name")!.Text;
            new EdbEdits(e1).AddFrameTemperatureLoad(name, "Dead", 7);
            var ours = frame.Field("TemperatureLoads")!.Items!;
            var theirs = e2.Section(4).Items![1].Items![34].Field("TemperatureLoads")!.Items!;
            if (ours.Count != 2 || theirs.Count != 2) throw new Exception($"loads {ours.Count} / {theirs.Count}");
            for (var i = 0; i < 2; i++)
                for (var k = 0; k < ours[i].Items!.Count; k++)
                    if (ours[i].Items![k].Name != "Guid" && !ours[i].Items![k].Bytes.AsSpan().SequenceEqual(theirs[i].Items![k].Bytes))
                        throw new Exception($"load {i} field {k}: {ours[i].Items![k].Double} / {theirs[i].Items![k].Double}");
        });

        yield return ("edb tonight: a slab property made a wall keeps its place, as ETABS saved CPM-S2W (E1 -> E2)", () =>
        {
            var (e1, e2) = (Save("E1"), Save("E2"));
            new EdbEdits(e1).SetSlabToWall("CPM-S2W", "ShellThick", 300);
            var ours = e1.Section(2).Field("Shells")!.Items!;
            var theirs = e2.Section(2).Field("Shells")!.Items!;
            var at = ours.FindIndex(s => s.Field("Name")?.Text == "CPM-S2W");
            if (at < 0 || theirs[at].Field("Name")?.Text != "CPM-S2W") throw new Exception("CPM-S2W not at the same place");
            var o = ours[at].Items!; var t = theirs[at].Items!;
            for (var k = 0; k < o.Count; k++)
            {
                if (o[k].Name is "Guid" or "Color") continue;
                if (!Same(o[k], t[k])) throw new Exception($"field {k} ({o[k].Name}) differs from ETABS's");
            }
        });
    }

    static bool Same(Value a, Value b) =>
        a.Bytes.AsSpan().SequenceEqual(b.Bytes) && (a.Items?.Count ?? -1) == (b.Items?.Count ?? -1) && (a.Items is null || a.Items.Zip(b.Items!).All(p => Same(p.First, p.Second)));

}
