using CsiProMax.ProgramFiles;

/// <summary>A second tendon section as SAP2000 26.3 saved it in P19f from P15f (pc-captures/sap-forms/P19, 2026-12-16):
/// PropTendon.SetProp CPM-T17, CPM-TEND, option 1, area 0.00015, colour Cyan (SAP2000's choice). SdbEdits.AddTendonSection on P15f must give P19f's tendon
/// section list byte for byte. P15f held no tendon object, so P19f shows no TendonObj.SetProperty re-assignment: that
/// change stays refused by name (SdbSave). CPM_SAP_P19 = the P19 folder, CPM_SAP_P15 = the P15 folder.</summary>
static class SdbP19fTendonSectionTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_P19") is { Length: > 0 } p19 && File.Exists(Path.Combine(p19, "P19f", "P19f.sdb"))
            && Environment.GetEnvironmentVariable("CPM_SAP_P15") is { Length: > 0 } p15 && File.Exists(Path.Combine(p15, "P15f", "P15f.sdb")))
            yield return ("sdb tendon section: CPM-T17 added to P15f is P19f's list byte for byte (CPM_SAP_P19, CPM_SAP_P15)", () => Added(p15, p19));
    }

    static byte[] Bytes(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return ms.ToArray(); }

    static void Added(string p15, string p19)
    {
        var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(p15, "P15f", "P15f.sdb")));
        new SdbEdits(m).AddTendonSection("CPM-T17", "CPM-TEND", 0.00015, 16776960); // Cyan, the colour SAP2000 gave it
        var mine = ProgramModel.Open(ProgramFile.Read(m.Write()));
        var sap = ProgramModel.Open(ProgramFile.Read(Path.Combine(p19, "P19f", "P19f.sdb")));
        // The places of the cable and tendon sections, wherever the layout has them (2026-12-30).
        static Value Tendons(ProgramModel x) => new() { Kind = RecordLayouts.Kind.Group, Items = SdbEdits.PlacesAfter(x.Section(1), "LinkProperties") };
        var a = Bytes(Tendons(mine));
        var b = Bytes(Tendons(sap));
        var diff = Enumerable.Range(0, Math.Min(a.Length, b.Length)).Where(i => a[i] != b[i]).Take(8).ToList();
        if (!a.AsSpan().SequenceEqual(b)) throw new Exception($"TendonSections: writer {a.Length} bytes, SAP2000 {b.Length}; first differences at {string.Join(",", diff)}");
    }
}
