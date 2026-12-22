using CsiProMax.ProgramFiles;

/// <summary>The two SAP2000 26.3 saves of 2026-12-22 (Ahmed's PC, pc-captures/tonight/results/SAPSAVES26), each made in the
/// window with one change: S12a is P01 with linear static case LS-NEW (Bollard 1); S12b is P22a with its only foundation
/// property CPM-FOOT3 deleted. The Engine's edit of the model before must give the whole model after, byte for byte (the
/// file's own save log, and the new case's GUID, its empty load tail and run state, aside). CPM_SAP_SAVES26 = a folder with P01.sdb,
/// S12a.sdb, P22a.sdb and S12b.sdb.</summary>
static class SdbSaves26Tests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_SAVES26") is not { Length: > 0 } folder) yield break;
        yield return ("sdb saves26: a new linear static case where the limit states list every case is S12a byte for byte (CPM_SAP_SAVES26)", () =>
            Same(folder, "P01", "S12a", e => e.AddOwnStaticCase("LS-NEW", [("Bollard", 1)]), Case));
        yield return ("sdb saves26: the model's last foundation property deleted is S12b byte for byte (CPM_SAP_SAVES26)", () =>
            Same(folder, "P22a", "S12b", e => e.DeleteFoundationProperty("CPM-FOOT3"), null));
    }

    static void Same(string folder, string before, string after, Action<SdbEdits> edit, Func<Value, bool, string>? guid)
    {
        var mine = ProgramModel.Open(Path.Combine(folder, before + ".sdb"));
        var sap = ProgramModel.Open(Path.Combine(folder, after + ".sdb")).Section(1);
        edit(new SdbEdits(mine));
        string? mineGuid = guid?.Invoke(mine.Section(1), false), sapGuid = guid?.Invoke(sap, true);
        string a = Text(mine.Section(1)), b = Text(sap);
        if (guid is not null) a = a.Replace(mineGuid!, sapGuid!);
        if (a == b) return;
        var at = Enumerable.Range(0, Math.Min(a.Length, b.Length)).FirstOrDefault(i => a[i] != b[i]);
        throw new Exception($"{after}: the Engine wrote {a.Length} bytes, SAP2000 {b.Length}; first difference at {at}");
    }

    /// <summary>The new case's GUID. In SAP2000's save the two things its window writes and its API does not (v063) are
    /// emptied first: the load entry's last 49 bytes, and the run state "not run".</summary>
    static string Case(Value root, bool sap)
    {
        var c = root.Field("LoadCases")!.Items!.First(c => c.Field("Name")!.Text == "LS-NEW");
        if (sap)
        {
            Array.Clear(c.Field("Loads")!.Items![0].Items![8].Bytes);
            Array.Clear(c.Field("HystereticDamping")!.Items![0].Bytes, 71, 2);
        }
        return c.Items![1].Text;
    }

    static string Text(Value root)
    {
        root.Field("SaveLog")!.Bytes = [];
        using var ms = new MemoryStream();
        RecordReader.Write(root, ms);
        return System.Text.Encoding.Latin1.GetString(ms.ToArray());
    }
}
