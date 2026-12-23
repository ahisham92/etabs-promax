using CsiProMax.ProgramFiles;

/// <summary>
/// A link property changed in place, as SAP2000 26.3 saved it in P15b from P15a (pc-captures/sap-forms/P15, 2026-12-15):
/// CPM-SLLIN U1 stiffness 1000 to 2000 and mass 0.5 to 0.7, CPM-SLRUB U1 100000 to 150000, CPM-SLDMP U1 damping 300 to
/// 400. SdbEdits.ChangeLinkProperty on P15a must give P15b's records byte for byte. CPM_SAP_P15 = the P15 folder.
/// </summary>
static class SdbLinkChangeTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_P15") is { Length: > 0 } p15 && File.Exists(Path.Combine(p15, "P15b", "P15b.sdb")))
        {
            yield return ("sdb links: a linear, rubber and damper link changed in place are P15b's records byte for byte (CPM_SAP_P15)", () => Changes(p15));
        }
    }

    static readonly bool[] U1R3 = [true, false, false, false, false, true], U1U2 = [true, true, false, false, false, false], U1 = [true, false, false, false, false, false];
    static readonly bool[] None = new bool[6];

    static void Linear(SdbEdits e, string n, double k1, double mass) => e.AddLinearLink(n, U1R3, None, [k1, 0, 0, 0, 0, 200], [5, 0, 0, 0, 0, 0], 0, 1, mass, 4.9, pDelta: [0, 0, 0, 0]);
    static void Rubber(SdbEdits e, string n, double k1) => e.AddLinearLink(n, U1U2, None, [k1, 1200, 0, 0, 0, 0], new double[6], 0, 6, 0, 0, [(1, 12000, 150, 0.1)], pDelta: [0, 0, 0, 0]);
    static void Damper(SdbEdits e, string n, double c) => e.AddLinearLink(n, U1, None, new double[6], new double[6], 0, 2, 0, 0, damperNonlinear: [(0, 50000, c, 0.5)], fluidDamper: true, pDelta: [0.5, 0.5, 0.5, 0.5]);

    static byte[] Bytes(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return ms.ToArray(); }

    static void Changes(string p15)
    {
        var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(p15, "P15a", "P15a.sdb")));
        var e = new SdbEdits(m);
        e.ChangeLinkProperty("CPM-SLLIN", (x, n) => Linear(x, n, 1000, 0.5), (x, n) => Linear(x, n, 2000, 0.7));
        e.ChangeLinkProperty("CPM-SLRUB", (x, n) => Rubber(x, n, 100000), (x, n) => Rubber(x, n, 150000));
        e.ChangeLinkProperty("CPM-SLDMP", (x, n) => Damper(x, n, 300), (x, n) => Damper(x, n, 400));
        var mine = ProgramModel.Open(ProgramFile.Read(m.Write()));
        var sap = ProgramModel.Open(ProgramFile.Read(Path.Combine(p15, "P15b", "P15b.sdb")));
        List<Value> Links(ProgramModel x) => x.Section(1).Field("LinkProperties")!.Items!;
        Check(string.Join(",", Links(mine).Select(l => l.Field("Name")!.Text)) == string.Join(",", Links(sap).Select(l => l.Field("Name")!.Text)), "link order");
        foreach (var name in new[] { "CPM-SLLIN", "CPM-SLRUB", "CPM-SLDMP" })
        {
            var a = Bytes(Links(mine).Single(l => l.Field("Name")!.Text == name));
            var b = Bytes(Links(sap).Single(l => l.Field("Name")!.Text == name));
            var diff = Enumerable.Range(0, Math.Min(a.Length, b.Length)).Where(i => a[i] != b[i]).Take(8).ToList();
            Check(a.AsSpan().SequenceEqual(b), $"{name}: writer {a.Length} bytes, SAP2000 {b.Length}; first differences at {string.Join(",", diff)}");
        }
    }
}
