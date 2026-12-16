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
        if (Environment.GetEnvironmentVariable("CPM_SAP_P20") is { Length: > 0 } p20 && File.Exists(Path.Combine(p20, "P20g", "P20g.sdb"))
            && Environment.GetEnvironmentVariable("CPM_SAP_P16") is { Length: > 0 } p16b && File.Exists(Path.Combine(p16b, "P16b", "P16b.sdb")))
        {
            yield return ("sdb seismic: an ASCE 7-22 auto seismic load with every value changed on a new Quake pattern of P16b is P20g's record byte for byte (CPM_SAP_P20, CPM_SAP_P16)", () => Asce722Changed(p16b, Path.Combine(p20, "P20g", "P20g.sdb"), P20g));
            if (Environment.GetEnvironmentVariable("CPM_SAP_P21") is { Length: > 0 } p21 && File.Exists(Path.Combine(p21, "P21c", "P21c.sdb")))
                yield return ("sdb seismic: ASCE 7-22 Dir X with a User period on a new Quake pattern of P16b is P21c's record byte for byte (CPM_SAP_P21, CPM_SAP_P16)",
                    () => Asce722Changed(p16b, Path.Combine(p21, "P21c", "P21c.sdb"), P20g with { Dir = "X" }));
            yield return ("sdb seismic: ASCE 7-22 period Approx, direction Z and site class C are refused by name (no save shows them)", () =>
            {
                var e = new SdbEdits(ProgramModel.Open(ProgramFile.Read(Path.Combine(p16b, "P16b", "P16b.sdb"))));
                e.AddLoadPattern("CPM-EQ22", "Live", 5);
                foreach (var (v, words) in new[] { (P20g with { PeriodCalc = "Approx", UserT = null }, "period Approx"), (P20g with { Dir = "Z" }, "direction Z"), (P20g with { SiteClass = "C" }, "site class C") })
                {
                    try { e.SetAutoSeismic722("CPM-EQ22", v); throw new Exception($"{words}: went through"); }
                    catch (Exception ex) when (ex.Message.Contains(words, StringComparison.Ordinal)) { }
                }
            });
        }
    }

    /// <summary>P20g's values (its log.txt: the row given to "Auto Seismic - ASCE 7-22", 2026-12-16).</summary>
    static readonly SdbAsce722 P20g = new("Y", 0.07, "User", 0.77, 6, 2.5, 5, 1.25, 1, 0.6, 0.45, 6, "D");

    /// <summary>P20g (pc-captures/sap-forms/P20): P16b with CPM-EQ22 given Dir Y, PercentEcc 0.07, User Specified 0.77,
    /// UserZ No (MaxZ 10, MinZ 0), R 6, Omega 2.5, Cd 5, I 1.25, Sds 1, Sd1 0.6, S1 0.45, TL 6, SiteClass D.</summary>
    /// P21c (pc-captures/sap-forms/P21, 2026-12-16) is P20g's row with only Dir Y changed to X: it moved field 2 byte 6 alone.
    static void Asce722Changed(string p16, string save, SdbAsce722 values)
    {
        var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(p16, "P16b", "P16b.sdb")));
        var e = new SdbEdits(m);
        e.AddLoadPattern("CPM-EQ22", "Live", 5);
        e.SetAutoSeismic722("CPM-EQ22", values);
        var mine = ProgramModel.Open(ProgramFile.Read(m.Write()));
        var sap = ProgramModel.Open(ProgramFile.Read(save));
        var mineLoads = mine.Section(1).Field("AutoSeismicLoads")!; var sapLoads = sap.Section(1).Field("AutoSeismicLoads")!;
        if (mineLoads.Items!.Count != 1 || sapLoads.Items!.Count != 1) throw new Exception($"auto seismic records: writer {mineLoads.Items.Count}, SAP2000 {sapLoads.Items!.Count}");
        // The record's number, as in Asce722 (P20g's table import gave 8, the form 2).
        Array.Copy(sapLoads.Items[0].Items![2].Bytes, 2, mineLoads.Items[0].Items![2].Bytes, 2, 4);
        Same("AutoSeismicLoads", mineLoads, sapLoads);
        Value Pattern(ProgramModel x) => x.Section(1).Field("LoadPatterns")!.Items!.First(p => p.Field("Name")?.Text == "CPM-EQ22");
        Same("CPM-EQ22's auto load field", Pattern(mine).Items![5], Pattern(sap).Items![5]);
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
