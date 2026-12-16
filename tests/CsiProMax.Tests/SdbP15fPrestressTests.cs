using CsiProMax.ProgramFiles;

/// <summary>A Prestress load pattern as SAP2000 26.3's table import added it in P15f (pc-captures/sap-forms/P15,
/// 2026-12-15: CPM-PT1, Prestress, self weight 0, on the pile model): SdbEdits.AddPrestressPattern on P15d (the same five
/// patterns) must give P15f's LoadPatterns list byte for byte, its GUID aside, and add no load case. CPM_SAP_P15 = the P15 folder.</summary>
static class SdbP15fPrestressTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_P15") is { Length: > 0 } p15 && File.Exists(Path.Combine(p15, "P15f", "P15f.sdb")))
            yield return ("sdb prestress pattern: CPM-PT1 is P15f's LoadPatterns list byte for byte (CPM_SAP_P15)", () => Prestress(p15));
    }

    static byte[] Bytes(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return ms.ToArray(); }

    static void Prestress(string p15)
    {
        var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(p15, "P15d", "P15d.sdb")));
        var casesBefore = m.Section(1).Field("LoadCases")!.Items!.Count;
        new SdbEdits(m).AddPrestressPattern("CPM-PT1", 0);
        var mine = ProgramModel.Open(ProgramFile.Read(m.Write()));
        var sap = ProgramModel.Open(ProgramFile.Read(Path.Combine(p15, "P15f", "P15f.sdb")));
        var guid = sap.Section(1).Field("LoadPatterns")!.Items!.Last().Field("Guid")!;
        mine.Section(1).Field("LoadPatterns")!.Items!.Last().Field("Guid")!.Bytes = guid.Bytes;
        if (mine.Section(1).Field("LoadCases")!.Items!.Count != casesBefore) throw new Exception("a load case was added with the Prestress pattern");
        var a = Bytes(mine.Section(1).Field("LoadPatterns")!);
        var b = Bytes(sap.Section(1).Field("LoadPatterns")!);
        var diff = Enumerable.Range(0, Math.Min(a.Length, b.Length)).Where(i => a[i] != b[i]).Take(8).ToList();
        if (!a.AsSpan().SequenceEqual(b)) throw new Exception($"LoadPatterns: writer {a.Length} bytes, SAP2000 {b.Length}; first differences at {string.Join(",", diff)}");
    }
}
