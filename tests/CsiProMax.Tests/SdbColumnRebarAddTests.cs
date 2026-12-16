using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// A concrete column given its first rebar, as SAP2000 26.3 saved it in P20i from P20h (pc-captures/sap-forms/P20,
/// 2026-12-16): P20h's CPM-RC (rectangle 0.6 x 0.4, no rebar call) given PropFrame.SetRebarColumn(A615Gr60, A615Gr60,
/// rectangular, ties, cover 0.04, 3 bars along 3 and 3 along 2, #9, #4 ties at 0.15, 2 and 2 legs, to be checked).
/// SdbEdits.SetColumnRebar on P20h must give P20i's record byte for byte. CPM_SAP_P20 = the P20 folder. A section made
/// with no rebar already has its concrete block (S_CP, rectangular, ties, 3 x 3 bars of #9, #4 ties at 0.15 with 3 and 3
/// legs, to be designed): SetRebarColumn only changes it, here the tie legs to 2 and 2 and the switch to be checked.
/// CPM_P20_DUMP = a folder for the two CPM-RC records as text.
/// </summary>
static class SdbColumnRebarAddTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_P20") is { Length: > 0 } p20 && File.Exists(Path.Combine(p20, "P20i", "P20i.sdb")))
        {
            yield return ("sdb column rebar: a concrete section without rebar given its column rebar is P20i's record byte for byte (CPM_SAP_P20)", () => Adds(p20));
        }
    }

    static byte[] Bytes(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return ms.ToArray(); }

    static List<Value> Sections(ProgramModel x) => x.Section(1).Field("FrameSections")!.Items!;

    static void Dump(Value v, TextWriter w, string pad)
    {
        w.WriteLine($"{pad}{v.Name} {v.Kind} {v.Class}@{v.Format} n={v.Number} b={Convert.ToHexString(v.Bytes)} d={(v.Kind is Kind.Double or Kind.Single ? v.Double : 0)} t={(v.Kind == Kind.Text ? v.Text : "")} items={v.Items?.Count} r={v.Rows} c={v.Columns}");
        if (v.Items is not null) foreach (var i in v.Items) Dump(i, w, pad + "  ");
    }

    static void Adds(string p20)
    {
        var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(p20, "P20h", "P20h.sdb")));
        var sap = ProgramModel.Open(ProgramFile.Read(Path.Combine(p20, "P20i", "P20i.sdb")));
        if (Environment.GetEnvironmentVariable("CPM_P20_DUMP") is { Length: > 0 } dump)
        {
            using (var w = File.CreateText(Path.Combine(dump, "h.txt"))) Dump(Sections(m).Single(s => s.Field("Name")!.Text == "CPM-RC"), w, "");
            using (var w = File.CreateText(Path.Combine(dump, "i.txt"))) Dump(Sections(sap).Single(s => s.Field("Name")!.Text == "CPM-RC"), w, "");
        }
        var e = new SdbEdits(m);
        e.SetColumnRebar("CPM-RC", "A615Gr60", "A615Gr60", 0.04, 3, 3, "#9", "#4", 0.15, 2, 2, false);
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
