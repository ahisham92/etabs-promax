using CsiProMax.ProgramFiles;

/// <summary>A linear direct integration history case as SAP2000 26.3 saved it in P16a (pc-captures/sap-forms/P16, Ahmed's PC
/// 2026-12-16): CPM-THL, 20 steps of 0.01, Accel U1 with RAMPTH, 9.80665, arrival 0.5. SdbEdits.AddLinearHistoryCase on
/// P16a must give CPM-THL's record byte for byte but its name, GUID and own place. CPM_SAP_P16 = the P16 folder.</summary>
static class SdbP16aCaseTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_P16") is { Length: > 0 } p16 && File.Exists(Path.Combine(p16, "P16a", "P16a.sdb")))
            yield return ("sdb cases: a linear direct history case with an arrival time is P16a's CPM-THL (CPM_SAP_P16)", () => History(p16));
    }

    static byte[] Bytes(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return ms.ToArray(); }

    static void History(string p16)
    {
        var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(p16, "P16a", "P16a.sdb")));
        var e = new SdbEdits(m);
        e.AddLinearHistoryCase("CPM-THX", 20, 0.01, [("U1", "RAMPTH", 9.80665, 0.5)]);
        var mine = ProgramModel.Open(ProgramFile.Read(m.Write()));
        var cases = mine.Section(1).Field("LoadCases")!.Items!;
        var ours = cases[^1];
        var sap = cases.First(c => c.Field("Name")?.Text == "CPM-THL");
        for (var i = 0; i < ours.Items!.Count; i++)
        {
            if (ours.Items[i].Name is "Name" or "Guid") continue;
            var a = Bytes(ours.Items[i]); var b = Bytes(sap.Items![i]);
            if (ours.Items[i].Name == "HystereticDamping") { a[^38] = b[^38]; } // the case's own place (byte 104 of 142)
            if (!a.AsSpan().SequenceEqual(b)) throw new Exception($"field {i} {ours.Items[i].Name}: writer {Convert.ToHexString(a)}, SAP2000 {Convert.ToHexString(b)}");
        }
    }
}
