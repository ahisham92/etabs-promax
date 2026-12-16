using CsiProMax.ProgramFiles;

/// <summary>Cable changes as SAP2000 26.3 saved them in P15i from P15h (pc-captures/sap-forms/P15, 2026-12-16). CPM-CAB4
/// reversed by EditFrame.ChangeConnectivity: SdbEdits.ReverseCable on P15h must give P15i's record byte for byte.
/// CPM-CAB1..3 (more segments, added weight, projected load) got curve points along SAP2000's deformed shape, which
/// the Engine does not give byte for byte: refused in SdbSave. CPM_SAP_P15 = the P15 folder.</summary>
static class SdbP15iCableTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_P15") is { Length: > 0 } p15 && File.Exists(Path.Combine(p15, "P15i", "P15i.sdb")))
            yield return ("sdb cable reverse: CPM-CAB4 reversed is P15i's record byte for byte (CPM_SAP_P15)", () => Reverse(p15));
    }

    static byte[] Bytes(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return ms.ToArray(); }

    static void Reverse(string p15)
    {
        var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(p15, "P15h", "P15h.sdb")));
        new SdbEdits(m).ReverseCable("CPM-CAB4");
        var mine = ProgramModel.Open(ProgramFile.Read(m.Write()));
        var sap = ProgramModel.Open(ProgramFile.Read(Path.Combine(p15, "P15i", "P15i.sdb")));
        static Value Cab(ProgramModel x) => x.Section(1).Field("Frames")!.Items!.First(v => v.Items![0].Text == "CPM-CAB4");
        var (a, b) = (Bytes(Cab(mine)), Bytes(Cab(sap)));
        var diff = Enumerable.Range(0, Math.Min(a.Length, b.Length)).Where(i => a[i] != b[i]).Take(8).ToList();
        if (!a.AsSpan().SequenceEqual(b)) throw new Exception($"CPM-CAB4: writer {a.Length} bytes, SAP2000 {b.Length}; first differences at {string.Join(",", diff)}");
    }
}
