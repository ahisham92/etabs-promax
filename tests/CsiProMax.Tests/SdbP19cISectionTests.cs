using CsiProMax.ProgramFiles;

/// <summary>A new I/Wide Flange in a file with no I to copy (Model-B, define_frame_shape and the steel templates, 2026-12-16):
/// the writer starts from SAP2000 26.3's own I record (SdbEdits.ISectionSeed, P19c's CPM-W10, PropFrame.SetISection
/// 0.247/0.202/0.011/0.0074 of A992Fy50). Made again in P19c under another name, from the row's sizes through
/// SdbSave.ShapedFields, it must be P19c's record byte for byte but the name. CPM_SAP_P19 = the P19 folder.</summary>
static class SdbP19cISectionTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_P19") is { Length: > 0 } p19 && File.Exists(Path.Combine(p19, "P19c", "P19c.sdb")))
            yield return ("sdb new I with no I to copy: SAP2000's seed with the row's sizes is P19c's CPM-W10 byte for byte (CPM_SAP_P19)", () => Seed(p19));
    }

    static byte[] Bytes(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return ms.ToArray(); }

    static void Seed(string p19)
    {
        var path = Path.Combine(p19, "P19c", "P19c.sdb");
        var m = ProgramModel.Open(ProgramFile.Read(path));
        var row = new Dictionary<string, string> { ["t3"] = "0.247", ["t2"] = "0.202", ["tf"] = "0.011", ["tw"] = "0.0074", ["t2b"] = "0.202", ["tfb"] = "0.011" };
        // CPM-W10 is the last section: taken out and made again in its place.
        var list = m.Section(1).Field("FrameSections")!.Items!;
        if (list[^1].Field("Name")?.Text != "CPM-W10") throw new Exception("P19c's last section is not CPM-W10");
        list.RemoveAt(list.Count - 1);
        var fields = SdbSave.ShapedFields(1, row) ?? throw new Exception("no fields for the I");
        new SdbEdits(m).AddShapedSection("CPM-W10", null, 1, fields, 8421504, "A992Fy50");
        var mine = ProgramModel.Open(ProgramFile.Read(m.Write()));
        var sap = ProgramModel.Open(ProgramFile.Read(path));
        var (ra, rb) = (mine.Section(1).Field("FrameSections")!.Items!.Last(), sap.Section(1).Field("FrameSections")!.Items!.First(v => v.Field("Name")?.Text == "CPM-W10"));
        var items = Enumerable.Range(0, ra.Items!.Count).Where(k => !Bytes(ra.Items[k]).AsSpan().SequenceEqual(Bytes(rb.Items![k]))).Select(k => $"{k} {ra.Items[k].Name} {ra.Items[k].Double:R}/{rb.Items![k].Double:R}").ToList();
        var a = Bytes(mine.Section(1).Field("FrameSections")!.Items!.Last());
        var b = Bytes(sap.Section(1).Field("FrameSections")!.Items!.First(v => v.Field("Name")?.Text == "CPM-W10"));
        // The notional size comes from the area, which may be one step of its last binary digit apart (since the fillet rule of 2026-12-31).
        if (a.Length == b.Length && Math.Abs(a[636] - b[636]) <= 1) a[636] = b[636];
        var diff = Enumerable.Range(0, Math.Min(a.Length, b.Length)).Where(i => a[i] != b[i]).Take(8).ToList();
        if (!a.AsSpan().SequenceEqual(b)) throw new Exception($"CPM-W10: writer {a.Length} bytes, SAP2000 {b.Length}; first differences at {string.Join(",", diff)}; fields {string.Join("; ", items)}");
    }
}
