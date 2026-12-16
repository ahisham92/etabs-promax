using CsiProMax.ProgramFiles;

/// <summary>A link drawn between two joints as SAP2000 26.3 saved it in P19a (pc-captures/sap-forms/P19, 2026-12-16): P15b
/// with LinkObj.AddByPoint CPM-L1 from joint 52 to joint 932 (frame 213's two joints), property CPM-SLLIN. SdbEdits.AddLink
/// on P15b must give P19a's link list and two joints byte for byte (the link's GUID set to SAP2000's), every other record
/// the same, and SdbModel must read the link back as SAP2000's .$2k gives it. CPM_SAP_P15 = the P15 folder,
/// CPM_SAP_P19 = the P19 folder.</summary>
static class SdbP19aLinkTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_P15") is { Length: > 0 } p15 && File.Exists(Path.Combine(p15, "P15b", "P15b.sdb"))
            && Environment.GetEnvironmentVariable("CPM_SAP_P19") is { Length: > 0 } p19 && File.Exists(Path.Combine(p19, "P19a", "P19a.sdb")))
            yield return ("sdb new link: CPM-L1 between two joints is P19a's records byte for byte and reads back (CPM_SAP_P15, CPM_SAP_P19)", () => NewLink(p15, p19));
    }

    static byte[] Bytes(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return ms.ToArray(); }

    static void NewLink(string p15, string p19)
    {
        var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(p15, "P15b", "P15b.sdb")));
        new SdbEdits(m).AddLink("CPM-L1", "52", "932", "CPM-SLLIN");
        var sap = ProgramModel.Open(ProgramFile.Read(Path.Combine(p19, "P19a", "P19a.sdb")));
        // The GUID is new on every link; SAP2000's is put in so the bytes can be compared.
        var guid = sap.Section(1).Field("Links")!.Items![0].Field("Guid")!;
        var mineLink = m.Section(1).Field("Links")!.Items![0].Field("Guid")!;
        mineLink.Bytes = guid.Bytes;
        var mine = ProgramModel.Open(ProgramFile.Read(m.Write()));
        Value Point(ProgramModel x, int i) => x.Section(1).Field("Points")!.Items![i];
        var pairs = new List<(string, Value, Value)> { ("Links", mine.Section(1).Field("Links")!, sap.Section(1).Field("Links")!) };
        foreach (var i in new[] { 20, 900 }) pairs.Add(($"joint at {i}", Point(mine, i), Point(sap, i)));
        foreach (var (what, x, y) in pairs)
        {
            var (a, b) = (Bytes(x), Bytes(y));
            var diff = Enumerable.Range(0, Math.Min(a.Length, b.Length)).Where(i => a[i] != b[i]).Take(8).ToList();
            if (!a.AsSpan().SequenceEqual(b)) throw new Exception($"{what}: writer {a.Length} bytes, SAP2000 {b.Length}; first differences at {string.Join(",", diff)}");
        }
        // Everything else the same, the window state and save log aside.
        var others = ProgramFileDiff.Of(mine, sap).Where(d => !d.Path.StartsWith("/Windows/", StringComparison.Ordinal) && !d.Path.StartsWith("/SaveLog", StringComparison.Ordinal)).ToList();
        if (others.Count > 0) throw new Exception($"{others.Count} other difference(s): " + string.Join("; ", others.Take(5).Select(d => $"{d.Path}: {d.Ours} | {d.Theirs}")));
        // Read back: the rows SAP2000's own .$2k gives for CPM-L1.
        var t = SdbModel.S2k(sap.Section(1), "SAP2000", "26.3.0").Text;
        foreach (var want in new[] { "Link=CPM-L1   JointI=52   JointJ=932", "Link=CPM-L1   LinkProp=CPM-SLLIN   LinkFDProp=None   PropMod=1" })
            if (!t.Contains(want, StringComparison.Ordinal)) throw new Exception($"read back: no '{want}'");
    }
}
