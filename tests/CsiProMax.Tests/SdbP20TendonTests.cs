using CsiProMax.ProgramFiles;

/// <summary>A tendon given another tendon section, as SAP2000 26.3 saved it in P20d from P20c (pc-captures/sap-forms/P20,
/// Ahmed's PC, 2026-12-16): TendonObj.SetProperty CPM-TN CPM-TS -> CPM-T17. SdbEdits.SetTendonSection on P20c must give
/// P20d's tendon record byte for byte, but for the first item of field 33, which SAP2000 put back to 0 on every object at
/// that save (P20c's other frames and joints too), a state of the save and not of the change. CPM_SAP_P20 = the P20 folder.</summary>
static class SdbP20TendonTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_P20") is { Length: > 0 } p20 && File.Exists(Path.Combine(p20, "P20d", "P20d.sdb")))
            yield return ("sdb tendon: CPM-TN given section CPM-T17 is P20d's tendon record byte for byte (CPM_SAP_P20)", () => Section(p20));
    }

    static byte[] Bytes(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return ms.ToArray(); }

    static Value Tendon(ProgramModel x) => x.Section(1).Field("Frames")!.Items!.Single(f => f.Items![0].Text == "CPM-TN");

    static void Section(string p20)
    {
        var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(p20, "P20c", "P20c.sdb")));
        new SdbEdits(m).SetTendonSection("CPM-TN", "CPM-T17");
        var mine = Tendon(ProgramModel.Open(ProgramFile.Read(m.Write())));
        var sap = Tendon(ProgramModel.Open(ProgramFile.Read(Path.Combine(p20, "P20d", "P20d.sdb"))));
        if (mine.Items![8].Number != 2) throw new Exception($"section place {mine.Items[8].Number}, CPM-T17 is the second");
        mine.Items[33].Items![0].Number = sap.Items![33].Items![0].Number; // the save's state, as the summary says
        var (a, b) = (Bytes(mine), Bytes(sap));
        var diff = Enumerable.Range(0, Math.Min(a.Length, b.Length)).Where(i => a[i] != b[i]).Take(8).ToList();
        if (!a.AsSpan().SequenceEqual(b)) throw new Exception($"CPM-TN: writer {a.Length} bytes, SAP2000 {b.Length}; first differences at {string.Join(",", diff)}");
        // Refused before: the save plan now writes it (SdbSave, TENDON SECTION ASSIGNMENTS).
        var source = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Core", "ProgramFiles", "SdbSave.cs"));
        if (!source.Contains("e => e.SetTendonSection(name, to)", StringComparison.Ordinal)) throw new Exception("the save plan does not write a tendon's new section");
    }
}
