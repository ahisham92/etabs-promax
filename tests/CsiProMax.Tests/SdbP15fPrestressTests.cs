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
        if (Environment.GetEnvironmentVariable("CPM_SAP_P15") is { Length: > 0 } p15b && File.Exists(Path.Combine(p15b, "P15f", "P15f.sdb"))
            && Environment.GetEnvironmentVariable("CPM_SAP_P16") is { Length: > 0 } p16 && File.Exists(Path.Combine(p16, "P16a", "P16a.sdb")))
            yield return ("sdb prestress pattern with its case: CPM-PT8 is P16a's pattern, case and limit-state entries byte for byte (CPM_SAP_P15, CPM_SAP_P16)", () => WithCase(p15b, p16));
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

    /// <summary>P16a (pc-captures/sap-forms/P16, 2026-12-16) is P15f with LoadPatterns.Add("CPM-PT8", Prestress, 0, add
    /// case) by SAP2000 26.3's API, then other cases and a lane (not compared here: the lane gave every old case a lane
    /// factor, and the RS and history cases come after CPM-PT8's). SdbEdits.AddLoadPattern from Live with design type 34
    /// must give P16a's patterns, CPM-PT8's case, every old case's loads, the frame and area loads and each limit state's
    /// first 13 entries byte for byte, the GUIDs aside.</summary>
    static void WithCase(string p15, string p16)
    {
        var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(p15, "P15f", "P15f.sdb")));
        new SdbEdits(m).AddLoadPattern("CPM-PT8", "Live", 34);
        var mine = ProgramModel.Open(ProgramFile.Read(m.Write())).Section(1);
        var sap = ProgramModel.Open(ProgramFile.Read(Path.Combine(p16, "P16a", "P16a.sdb"))).Section(1);
        var mp = mine.Field("LoadPatterns")!.Items!; var sp = sap.Field("LoadPatterns")!.Items!;
        mp[1].Field("Guid")!.Bytes = sp[1].Field("Guid")!.Bytes;
        var mc = mine.Field("LoadCases")!.Items!; var sc = sap.Field("LoadCases")!.Items!;
        if (mc.Count != 13 || sc[12].Field("Name")!.Text != "CPM-PT8") throw new Exception($"writer {mc.Count} cases, SAP2000's 13th {sc[12].Field("Name")!.Text}");
        mc[12].Field("Guid")!.Bytes = sc[12].Field("Guid")!.Bytes;
        // The lane P16a added after the pattern gave every case one lane factor: taken from P16a.
        foreach (var f in new[] { "NumLaneFactors", "LaneFactors" }) mc[12].Items![mc[12].Items!.FindIndex(x => x.Name == f)] = sc[12].Field(f)!;
        void Same(string what, Value a, Value b)
        {
            var x = Bytes(a); var y = Bytes(b);
            var diff = Enumerable.Range(0, Math.Min(x.Length, y.Length)).Where(i => x[i] != y[i]).Take(8).ToList();
            if (!x.AsSpan().SequenceEqual(y)) throw new Exception($"{what}: writer {x.Length} bytes, SAP2000 {y.Length}; first differences at {string.Join(",", diff)}");
        }
        Same("LoadPatterns", mine.Field("LoadPatterns")!, sap.Field("LoadPatterns")!);
        Same("case CPM-PT8", mc[12], sc[12]);
        for (var k = 0; k < 12; k++) Same($"case {mc[k].Field("Name")!.Text}'s loads", mc[k].Field("Loads")!, sc[k].Field("Loads")!);
        foreach (var list in new[] { "FrameDistributedLoads", "AreaUniformLoads" }) Same(list, mine.Field(list)!, sap.Field(list)!);
        var ms = mine.Field("ComboOptions")!.Items!.SelectMany(o => o.Field("LimitStates")!.Items!).ToList();
        var ss = sap.Field("ComboOptions")!.Items!.SelectMany(o => o.Field("LimitStates")!.Items!).ToList();
        if (ms.Count != ss.Count) throw new Exception("limit states");
        for (var k = 0; k < ms.Count; k++)
            for (var j = 0; j < 13; j++) Same($"limit state {k} entry {j}", ms[k].Field("CaseSelection")!.Items![j], ss[k].Field("CaseSelection")!.Items![j]);
    }
}
