using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// A circular concrete column given its rebar, as SAP2000 26.3 saved it in P21b from P21a (pc-captures/sap-forms/P21,
/// 2026-12-16): P21a's CPM-CC (circle 35/45, d 1.3, no rebar call) given PropFrame.SetRebarColumn(A615Gr60, A615Gr60,
/// circular, ties, cover 0.05, 16 bars of #9, #4 ties at 0.2, to be checked). SdbEdits.SetColumnRebar on P21a must give
/// P21b's records byte for byte. CPM_SAP_P21 = the P21 folder; CPM_P21_DUMP = a folder for the two CPM-CC records as text.
/// </summary>
static class SdbCircularColumnRebarTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_P21") is { Length: > 0 } p21 && File.Exists(Path.Combine(p21, "P21b", "P21b.sdb")))
        {
            yield return ("sdb column rebar: a circular concrete column given its rebar is P21b's record byte for byte (CPM_SAP_P21)", () => Adds(p21));
        }
    }

    static byte[] Bytes(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return ms.ToArray(); }

    static List<Value> Sections(ProgramModel x) => x.Section(1).Field("FrameSections")!.Items!;

    static void Dump(Value v, TextWriter w, string pad)
    {
        w.WriteLine($"{pad}{v.Name} {v.Kind} {v.Class}@{v.Format} n={v.Number} b={Convert.ToHexString(v.Bytes)} d={(v.Kind is Kind.Double or Kind.Single ? v.Double : 0)} t={(v.Kind == Kind.Text ? v.Text : "")} items={v.Items?.Count} r={v.Rows} c={v.Columns}");
        if (v.Items is not null) foreach (var i in v.Items) Dump(i, w, pad + "  ");
    }

    static void Adds(string p21)
    {
        var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(p21, "P21a", "P21a.sdb")));
        var sap = ProgramModel.Open(ProgramFile.Read(Path.Combine(p21, "P21b", "P21b.sdb")));
        if (Environment.GetEnvironmentVariable("CPM_P21_DUMP") is { Length: > 0 } dump)
        {
            using (var w = File.CreateText(Path.Combine(dump, "a.txt"))) Dump(Sections(m).Single(s => s.Field("Name")!.Text == "CPM-CC"), w, "");
            using (var w = File.CreateText(Path.Combine(dump, "b.txt"))) Dump(Sections(sap).Single(s => s.Field("Name")!.Text == "CPM-CC"), w, "");
        }
        var e = new SdbEdits(m);
        e.SetCircularColumnRebar("CPM-CC", "A615Gr60", "A615Gr60", 0.05, 16, "#9", "#4", 0.2, false);
        var mine = ProgramModel.Open(ProgramFile.Read(m.Write()));
        Check(string.Join(",", Sections(mine).Select(l => l.Field("Name")!.Text)) == string.Join(",", Sections(sap).Select(l => l.Field("Name")!.Text)), "section order");
        foreach (var name in Sections(sap).Select(l => l.Field("Name")!.Text))
        {
            var a = Bytes(Sections(mine).Single(l => l.Field("Name")!.Text == name));
            var b = Bytes(Sections(sap).Single(l => l.Field("Name")!.Text == name));
            var diff = Enumerable.Range(0, Math.Min(a.Length, b.Length)).Where(i => a[i] != b[i]).Take(8).ToList();
            Check(a.AsSpan().SequenceEqual(b), $"{name}: writer {a.Length} bytes, SAP2000 {b.Length}; first differences at {string.Join(",", diff)}");
        }
    }
}
