using CsiProMax.ProgramFiles;

/// <summary>A frequency dependent link property with the window's defaults, as SAP2000 26.3 saved CPM-FD1 in P1
/// (pc-captures/tonight/results/P1, 2026-12-14; colour magenta). SdbEdits.AddFdLink on P15a (pc-captures/sap-forms/P15,
/// no such link) must write P1's record byte for byte, with its list header; deleting it gives P15a back. The P1 record is
/// taken from the decoded file, as P1 as a whole does not open yet (a constraint record past it is not learnt).
/// CPM_SAP_P15 = the P15 folder, CPM_SAP_P1 = P1's .sdb.</summary>
static class SdbFdLinkTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_P15") is { Length: > 0 } p15 && File.Exists(Path.Combine(p15, "P15a", "P15a.sdb"))
            && Environment.GetEnvironmentVariable("CPM_SAP_P1") is { Length: > 0 } p1 && File.Exists(p1))
            yield return ("sdb fd link: a default frequency dependent link is P1's CPM-FD1 byte for byte, and deleting it gives the file back (CPM_SAP_P15, CPM_SAP_P1)", () => AddDelete(p15, p1));
    }

    static byte[] Bytes(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return ms.ToArray(); }

    static void AddDelete(string p15, string p1)
    {
        var data = ProgramFile.Read(p1).Data;
        var start = data.AsSpan().IndexOf("\u0001\u0011NLLINKFDPROPARRAY"u8);
        if (start < 5) throw new Exception("P1 has no frequency dependent link record");
        var path = Path.Combine(p15, "P15a", "P15a.sdb");
        var m = ProgramModel.Open(ProgramFile.Read(path));
        var e = new SdbEdits(m);
        e.AddFdLink("CPM-FD1", 0xFF00FF, "2cc9c7e6-e591-4ca3-93f8-bb24fab299d3", "Added 12/14/2026 6:07:07 PM");
        var mine = ProgramModel.Open(ProgramFile.Read(m.Write()));
        var list = Bytes(mine.Section(1).Field("FDLinkProperties")!);
        var sap = data.AsSpan(start - 5, list.Length).ToArray();
        var diff = Enumerable.Range(0, list.Length).Where(i => list[i] != sap[i]).Take(8).ToList();
        if (diff.Count > 0) throw new Exception($"the list differs from P1's at {string.Join(",", diff)} of {list.Length}");
        // P1 goes on with no cable section (0) and one tendon section: the record ends where P1's does.
        if (data[start - 5 + list.Length] != 0 || data[start - 5 + list.Length + 1] != 1) throw new Exception("P1's record is longer than the writer's");
        if (!SdbEdits.IsDefaultFdLink(mine.Section(1).Field("FDLinkProperties")!.Items![0])) throw new Exception("the record read back is not the default link");
        var e2 = new SdbEdits(mine);
        e2.DeleteFdLink("CPM-FD1");
        var back = ProgramFile.Read(mine.Write()).Data;
        if (!back.AsSpan().SequenceEqual(ProgramFile.Read(path).Data)) throw new Exception("deleting the link did not give P15a back");
    }
}
