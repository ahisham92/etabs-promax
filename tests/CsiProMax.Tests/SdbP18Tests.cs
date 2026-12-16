using CsiProMax.ProgramFiles;

/// <summary>An ASCE 7-22 auto seismic load as SAP2000 26.3 saved it in P18b from P16b (pc-captures/sap-forms/P18,
/// 2026-12-16): Quake pattern CPM-EQ22 added with AutoLoad "ASCE 7-22" and every field of "Auto Seismic - ASCE 7-22" left
/// blank, so SAP2000 kept its own defaults (Dir X, PercentEcc 0.05, Prog Calc, "0.028ft, 0.8", Method 2, R 8, Omega 3,
/// Cd 5.5, I 1, Sds 1.93, Sd1 1.45, S1 0.869, TL 1, SiteClass DEFAULT). SdbEdits.SetAutoSeismicSaved must give SAP2000's
/// auto seismic list and the pattern's auto load field byte for byte. CPM_SAP_P18 = the P18 folder, CPM_SAP_P16 the P16 folder.</summary>
static class SdbP18Tests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_P18") is { Length: > 0 } p18 && File.Exists(Path.Combine(p18, "P18b", "P18b.sdb"))
            && Environment.GetEnvironmentVariable("CPM_SAP_P16") is { Length: > 0 } p16 && File.Exists(Path.Combine(p16, "P16b", "P16b.sdb")))
            yield return ("sdb seismic: an ASCE 7-22 auto seismic load at SAP2000's defaults on a new Quake pattern of P16b is P18b's record byte for byte (CPM_SAP_P18, CPM_SAP_P16)", () => Asce722(p16, p18));
    }

    static byte[] Bytes(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return ms.ToArray(); }

    static void Same(string what, Value mine, Value sap)
    {
        var a = Bytes(mine); var b = Bytes(sap);
        var diff = Enumerable.Range(0, Math.Min(a.Length, b.Length)).Where(i => a[i] != b[i]).Take(8).ToList();
        if (!a.AsSpan().SequenceEqual(b)) throw new Exception($"{what}: writer {a.Length} bytes, SAP2000 {b.Length}; first differences at {string.Join(",", diff)}");
    }

    static void Asce722(string p16, string p18)
    {
        var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(p16, "P16b", "P16b.sdb")));
        var e = new SdbEdits(m);
        e.AddLoadPattern("CPM-EQ22", "Live", 5);
        e.SetAutoSeismicSaved("CPM-EQ22", "ASCE 7-22", 0.05);
        var mine = ProgramModel.Open(ProgramFile.Read(m.Write()));
        var sap = ProgramModel.Open(ProgramFile.Read(Path.Combine(p18, "P18b", "P18b.sdb")));
        // The record's number (field 2 bytes 2 to 5) is SAP2000's running count of auto loads, not a value of the load:
        // the Load Patterns form gave 2 in a model with none (sap-cmd2 D04, what SdbEdits writes), P18b's table import of
        // seven pattern rows gave 8. Every other byte is checked.
        var mineLoads = mine.Section(1).Field("AutoSeismicLoads")!; var sapLoads = sap.Section(1).Field("AutoSeismicLoads")!;
        if (mineLoads.Items!.Count != 1 || sapLoads.Items!.Count != 1) throw new Exception($"auto seismic records: writer {mineLoads.Items.Count}, SAP2000 {sapLoads.Items!.Count}");
        var number = BitConverter.ToInt32(mineLoads.Items[0].Items![2].Bytes, 2);
        if (number != 2) throw new Exception($"the record's number is {number}, not 2 as the Load Patterns form gives in a model with no auto load");
        Array.Copy(sapLoads.Items[0].Items![2].Bytes, 2, mineLoads.Items[0].Items![2].Bytes, 2, 4);
        Same("AutoSeismicLoads", mineLoads, sapLoads);
        Value Pattern(ProgramModel x) => x.Section(1).Field("LoadPatterns")!.Items!.First(p => p.Field("Name")?.Text == "CPM-EQ22");
        Same("CPM-EQ22's auto load field", Pattern(mine).Items![5], Pattern(sap).Items![5]);
    }
}
