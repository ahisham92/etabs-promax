using CsiProMax.ProgramFiles;

/// <summary>A linear direct integration history case as SAP2000 26.3 saved it in P16a (pc-captures/sap-forms/P16, Ahmed's PC
/// 2026-12-16): CPM-THL, 20 steps of 0.01, Accel U1 with RAMPTH, 9.80665, arrival 0.5. SdbEdits.AddLinearHistoryCase on
/// P16a must give CPM-THL's record byte for byte but its name, GUID and own place. CPM_SAP_P16 = the P16 folder.</summary>
static class SdbP16aCaseTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_P16") is { Length: > 0 } p16 && File.Exists(Path.Combine(p16, "P16a", "P16a.sdb")))
        {
            yield return ("sdb cases: a linear direct history case with an arrival time is P16a's CPM-THL (CPM_SAP_P16)", () => History(p16));
            // CPM-RSY: U1 1.5 and U2 0.3 at 15 degrees, SRSS, damping 0.05; CPM-RSX: U3 2.5, ABS 0, damping 0.03, eccentricity 0.07.
            yield return ("sdb cases: a response spectrum case is P16a's CPM-RSY (CPM_SAP_P16)", () => Spectrum(p16, "CPM-RSY", "SRSS", 0, 0.05, 0, [("U1", "CPM-RSW1", 1.5, 15), ("U2", "CPM-RSW1", 0.3, 15)]));
            yield return ("sdb cases: a response spectrum case with ABS and eccentricity is P16a's CPM-RSX (CPM_SAP_P16)", () => Spectrum(p16, "CPM-RSX", "ABS", 0, 0.03, 0.07, [("U3", "CPM-RSW1", 2.5, 0)]));
            yield return ("sdb cases: a response spectrum case at an angle is P16a's CPM-RSA (CPM_SAP_P16)", () => Spectrum(p16, "CPM-RSA", "SRSS", 0, 0.05, 0, [("U1", "CPM-RSW1", 9.80665, 30)]));
        }
    }

    static byte[] Bytes(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return ms.ToArray(); }

    static void Spectrum(string p16, string like, string dir, double abs, double damping, double ecc, (string, string, double, double)[] loads)
    {
        var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(p16, "P16a", "P16a.sdb")));
        var e = new SdbEdits(m);
        e.AddResponseSpectrumCase("CPM-RSQ", "MODAL", dir, abs, damping, ecc, loads);
        var mine = ProgramModel.Open(ProgramFile.Read(m.Write()));
        var cases = mine.Section(1).Field("LoadCases")!.Items!;
        var ours = cases[^1];
        var sap = cases.First(c => c.Field("Name")?.Text == like);
        for (var i = 0; i < ours.Items!.Count; i++)
        {
            if (ours.Items[i].Name is "Name" or "Guid") continue;
            var a = Bytes(ours.Items[i]); var b = Bytes(sap.Items![i]);
            // The case's own place, and its run state (bytes 70-79 of 142: CPM-RSA had been run and cleared, 12 27).
            if (ours.Items[i].Name == "HystereticDamping") { a[^38] = b[^38]; for (var k = 70; k < 80; k++) a[a.Length - 142 + k] = b[b.Length - 142 + k]; }
            if (!a.AsSpan().SequenceEqual(b)) throw new Exception($"field {i} {ours.Items[i].Name}: writer {Convert.ToHexString(a)}, SAP2000 {Convert.ToHexString(b)}");
        }
        var place = cases.IndexOf(sap);
        foreach (var state in mine.Section(1).Field("ComboOptions")!.Items![0].Field("LimitStates")!.Items!)
        {
            var list = state.Field("CaseSelection")!.Items!;
            if (Bytes(list[^1]).AsSpan().SequenceEqual(Bytes(list[place])) is false) throw new Exception($"limit state entry {Convert.ToHexString(Bytes(list[^1]))}, SAP2000 {Convert.ToHexString(Bytes(list[place]))}");
        }
    }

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
