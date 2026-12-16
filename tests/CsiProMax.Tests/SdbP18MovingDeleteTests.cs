using CsiProMax.ProgramFiles;

/// <summary>Deleting moving load case CPM-MOVE as SAP2000 26.3 saved it in P17d from P17c (pc-captures/sap-forms/P17,
/// 2026-12-16). P17d also has a per-frame flag (the second list of booleans after the releases) at 0 on 1936 frames, but
/// P18a, P17c opened and saved with no change (P18, 2026-12-16), has the very same flags: SAP2000 sets them on open and
/// save, not for the delete. So SdbEdits on P18a must give P17d's whole first section byte for byte but the save log (SaveLog),
/// and on P17c P17d's load cases and limit states. CPM_SAP_P17 = the P17 folder, CPM_SAP_P18 = the P18 folder.</summary>
static class SdbP18MovingDeleteTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_P17") is { Length: > 0 } p17 && File.Exists(Path.Combine(p17, "P17d", "P17d.sdb"))
            && Environment.GetEnvironmentVariable("CPM_SAP_P18") is { Length: > 0 } p18 && File.Exists(Path.Combine(p18, "P18a", "P18a.sdb")))
        {
            yield return ("sdb cases: moving load case CPM-MOVE deleted from P18a is P17d byte for byte (CPM_SAP_P17, CPM_SAP_P18)", () => FromResave(p17, p18));
            yield return ("sdb cases: moving load case CPM-MOVE deleted from P17c is P17d's load cases and limit states (CPM_SAP_P17)", () => FromSession(p17));
        }
    }

    static byte[] Bytes(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return ms.ToArray(); }

    static ProgramModel Deleted(string path)
    {
        var m = ProgramModel.Open(ProgramFile.Read(path));
        new SdbEdits(m).DeleteLoadCase("CPM-MOVE");
        return ProgramModel.Open(ProgramFile.Read(m.Write()));
    }

    static void FromResave(string p17, string p18)
    {
        var mine = Deleted(Path.Combine(p18, "P18a", "P18a.sdb")).Section(1).Items!;
        var sap = ProgramModel.Open(ProgramFile.Read(Path.Combine(p17, "P17d", "P17d.sdb"))).Section(1).Items!;
        if (mine.Count != sap.Count) throw new Exception($"writer {mine.Count} items, SAP2000 {sap.Count}");
        // The save log names the file and the time it was saved.
        var differ = Enumerable.Range(0, mine.Count).Where(i => mine[i].Name != "SaveLog" && !Bytes(mine[i]).AsSpan().SequenceEqual(Bytes(sap[i]))).ToList();
        if (differ.Count > 0) throw new Exception($"items not P17d's: {string.Join(", ", differ.Select(i => $"{i} {mine[i].Name}"))}");
    }

    static void FromSession(string p17)
    {
        var mine = Deleted(Path.Combine(p17, "P17c", "P17c.sdb"));
        var sap = ProgramModel.Open(ProgramFile.Read(Path.Combine(p17, "P17d", "P17d.sdb")));
        foreach (var list in new[] { "LoadCases", "ComboOptions" })
            if (!Bytes(mine.Section(1).Field(list)!).AsSpan().SequenceEqual(Bytes(sap.Section(1).Field(list)!))) throw new Exception($"{list} is not P17d's");
    }
}
