using CsiProMax.ProgramFiles;

/// <summary>New shell sections of types the file has none of, as SAP2000 26.3 saved them in P15a from P01
/// (pc-captures/sap-forms/P15, 2026-12-15): CPM-PLATE Plate-Thick 0.25, CPM-STHK Shell-Thick 0.3, CPM-MEMB Membrane 0.2 and
/// CPM-STHK2 Shell-Thick 0.3 with bending 0.27, all of "steel sections", made beside P01's one Shell-Thin section. SdbEdits on
/// P15a's base P01 (P15a with its link properties and these four taken out) must give P15a's ShellSections byte for byte.
/// CPM_SAP_P15 = the P15 folder.</summary>
static class SdbP15ShellTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_P15") is { Length: > 0 } p15 && File.Exists(Path.Combine(p15, "P15a", "P15a.sdb")))
            yield return ("sdb shells: Plate-Thick, Shell-Thick and Membrane sections are P15a's byte for byte (CPM_SAP_P15)", () => Shells(p15));
    }

    static byte[] Bytes(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return ms.ToArray(); }

    static void Shells(string p15)
    {
        var sap = ProgramModel.Open(ProgramFile.Read(Path.Combine(p15, "P15a", "P15a.sdb")));
        // P01 is P15a with the four sections taken out: the one before them is the base's own.
        var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(p15, "P15a", "P15a.sdb")));
        var list = m.Section(1).Field("ShellSections")!;
        list.Items!.RemoveRange(1, list.Items.Count - 1);
        list.Rows = 1; list.Columns = 1;
        var e = new SdbEdits(m);
        var colours = sap.Section(1).Field("ShellSections")!.Items!.Select(x => x.Field("Color")!.Number).ToList();
        e.AddShellSection("CPM-PLATE", "SLAB 350 MM", "Plate-Thick", 0.25, 0.25, colours[1], "steel sections");
        e.AddShellSection("CPM-STHK", "SLAB 350 MM", "Shell-Thick", 0.3, 0.3, colours[2], "steel sections");
        e.AddShellSection("CPM-MEMB", "CPM-PLATE", "Membrane", 0.2, 0.2, colours[3], null);
        e.AddShellSection("CPM-STHK2", "CPM-STHK", null, 0.3, 0.27, colours[4], null);
        // A word SAP2000 has no shell type for is refused by name (Plate-Thin was, until DB showed it, 2026-12-23).
        try { e.AddShellSection("CPM-PT", "SLAB 350 MM", "Plate-Odd", 0.2, 0.2, 0, null); throw new Exception("a Plate-Odd section was not refused"); }
        catch (InvalidDataException x) when (x.Message.Contains("Plate-Odd")) { }
        var mine = ProgramModel.Open(ProgramFile.Read(m.Write()));
        var a = Bytes(mine.Section(1).Field("ShellSections")!);
        var b = Bytes(sap.Section(1).Field("ShellSections")!);
        var diff = Enumerable.Range(0, Math.Min(a.Length, b.Length)).Where(i => a[i] != b[i]).Take(8).ToList();
        if (!a.AsSpan().SequenceEqual(b)) throw new Exception($"ShellSections: writer {a.Length} bytes, SAP2000 {b.Length}; first differences at {string.Join(",", diff)}");
    }
}
