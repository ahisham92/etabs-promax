using CsiProMax.ProgramFiles;

/// <summary>
/// define_spring delete on an ETABS model (every-option rerun 2026-12-15 on 00-base and the run copy): the point spring
/// added and deleted again gives back the very file, to the byte, on the real models when they are here
/// (CPM_COMMANDS_MODEL or /tmp/models; CI runs the synthetic model's case in EdbEditsTests), but for what every save of
/// the Engine's changes as the program does (rebar GUIDs, the design wall byte).
/// </summary>
static class EdbSpringDeleteTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        var files = new[] { Environment.GetEnvironmentVariable("CPM_COMMANDS_MODEL"), "/tmp/models/etabs-small-00-base.EDB", "/tmp/models/etabs-run-copy.EDB" }
            .Where(p => p is { Length: > 0 } && File.Exists(p)).Select(p => p!).Distinct().ToList();
        foreach (var path in files)
            yield return ($"edb save: a point spring added and deleted gives back the same file ({Path.GetFileName(path)})", () =>
            {
                var before = ProgramModel.Open(ProgramFile.Read(path)).Write();
                var m = ProgramModel.Open(ProgramFile.Read(before));
                new EdbEdits(m).AddPointSpring("CPM-PSD", "first", [1000, 1000, 50000, 0, 0, 0]);
                var added = m.Write();
                Check(!added.AsSpan().SequenceEqual(before), "the add changed nothing");
                var back = ProgramModel.Open(ProgramFile.Read(added));
                new EdbEdits(back).DeletePointSpring("CPM-PSD");
                // Every save gives a rebar size with no GUID one of its own, as the program does (EdbEdits.Changed): those
                // are put back as the file had them, and the rest must be the file to the byte.
                var was = ProgramModel.Open(ProgramFile.Read(before)).Section(2).Field("Rebars")?.Items ?? [];
                var now = back.Section(2).Field("Rebars")?.Items ?? [];
                for (var i = 0; i < Math.Min(was.Count, now.Count); i++)
                    if (was[i].Field("Guid") is { } g0 && now[i].Field("Guid") is { } g1) g1.Bytes = (byte[])g0.Bytes.Clone();
                // and the design section's wall byte every edit clears (EdbEdits.Changed).
                if (ProgramModel.Open(ProgramFile.Read(before)).Section(8).Items is { Count: > 12 } d0 && d0[12].Items is { Count: 8 } w0 && back.Section(8).Items![12].Items is { Count: 8 } w1) w1[7].Number = w0[7].Number;
                Check(back.Write().AsSpan().SequenceEqual(before), "deleted, the file is not the one before the add");
            });
    }
}
