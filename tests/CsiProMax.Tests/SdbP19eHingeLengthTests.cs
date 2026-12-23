using CsiProMax.ProgramFiles;

/// <summary>Assign > Frame > Hinges' Hinge Distribution Type as SAP2000 26.3 saved it in P19e from P15b
/// (pc-captures/sap-forms/P19, 2026-12-16): frame 213 Nonlinear Beam Column, IsHgeLenRel No, absolute length 0.085.
/// SdbEdits on P15b must give P19e's bridge block (which holds the frame hinge records) byte for byte, and the file must read
/// back with the row. P19e's Auto FEMA 356 concrete beam row was refused by SAP2000 itself, so nothing of it is compared.
/// CPM_SAP_P15 = the P15 folder, CPM_SAP_P19 = the P19 folder.</summary>
static class SdbP19eHingeLengthTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_P15") is { Length: > 0 } p15 && File.Exists(Path.Combine(p15, "P15b", "P15b.sdb"))
            && Environment.GetEnvironmentVariable("CPM_SAP_P19") is { Length: > 0 } p19 && File.Exists(Path.Combine(p19, "P19e", "P19e.sdb")))
            yield return ("sdb hinges: a Nonlinear Beam Column hinge length 0.085 on frame 213 is P19e's hinge records byte for byte (CPM_SAP_P15, CPM_SAP_P19)", () => Length(p15, p19));
    }

    static byte[] Bytes(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return ms.ToArray(); }

    static void Length(string p15, string p19)
    {
        var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(p15, "P15b", "P15b.sdb")));
        new SdbEdits(m).SetHingeLengthAbsolute("213", 0.085);
        var written = m.Write();
        var mine = ProgramModel.Open(ProgramFile.Read(written));
        var sap = ProgramModel.Open(ProgramFile.Read(Path.Combine(p19, "P19e", "P19e.sdb")));
        var (a, b) = (Bytes(mine.Section(1).Field("BR")!), Bytes(sap.Section(1).Field("BR")!));
        var diff = Enumerable.Range(0, Math.Min(a.Length, b.Length)).Where(i => a[i] != b[i]).Take(8).ToList();
        if (!a.AsSpan().SequenceEqual(b)) throw new Exception($"BR: writer {a.Length} bytes, SAP2000 {b.Length}; first differences at {string.Join(",", diff)}");
        var back = CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(written)).Text);
        var row = back.GetValueOrDefault("FRAME HINGE ASSIGNS 00 - HINGE DISTRIBUTION TYPE")?.SingleOrDefault();
        if (row is null || row["Frame"] != "213" || row["HgeDistrTyp"] != "Nonlinear Beam Column" || row["HgeLenAbs"] != "0.085")
            throw new Exception("read back: " + (row is null ? "no single row" : string.Join(", ", row)));
    }
}
