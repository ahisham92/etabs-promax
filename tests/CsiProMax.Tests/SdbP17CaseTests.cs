using CsiProMax.ProgramFiles;

/// <summary>Cases SAP2000 26.3 saved in P17 (pc-captures/sap-forms/P17, Ahmed's PC 2026-12-16): P17a is P16b with a
/// modal case CPM-MOD, an RS case CPM-RSM on it and a hyperstatic case CPM-HYP on CPM-PT8; P17b deletes CPM-HYP.
/// P17a's vehicle (saved with its type blank) is not read yet, so the writer works on P16b and its record is found in
/// P17a's bytes. CPM_SAP_P17 = the P17 folder, CPM_SAP_P16 = the P16 folder.</summary>
static class SdbP17CaseTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_P17") is { Length: > 0 } p17 && File.Exists(Path.Combine(p17, "P17a", "P17a.sdb"))
            && Environment.GetEnvironmentVariable("CPM_SAP_P16") is { Length: > 0 } p16 && File.Exists(Path.Combine(p16, "P16b", "P16b.sdb")))
        {
            yield return ("sdb cases: a hyperstatic case on a linear static case is P17a's CPM-HYP (CPM_SAP_P17)", () => Hyperstatic(p16, p17));
            yield return ("sdb cases: a hyperstatic case added and deleted gives the file back (P17b, CPM_SAP_P17)", () => AddDelete(p16));
            yield return ("sdb cases: a modal case takes P17a's CPM-MOD limit state entries (CPM_SAP_P17)", () => ModalLimitStates(p16, p17));
        }
    }

    static byte[] Bytes(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return ms.ToArray(); }

    static void Hyperstatic(string p16, string p17)
    {
        var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(p16, "P16b", "P16b.sdb")));
        new SdbEdits(m).AddHyperstaticCase("CPM-HYP", "CPM-PT8");
        var mine = ProgramModel.Open(ProgramFile.Read(m.Write()));
        var ours = mine.Section(1).Field("LoadCases")!.Items![^1];
        ours.Field("Guid")!.Bytes = System.Text.Encoding.ASCII.GetBytes("de9802f7-4f8c-44cf-b858-09e100b0baec"); // CPM-HYP's own
        var hd = ours.Field("HystereticDamping")!.Items![0];
        if (hd.Bytes[104] != 16) throw new Exception($"place {hd.Bytes[104]}, not 16");
        hd.Bytes[104] = 18; // P17a's CPM-HYP comes after CPM-MOD and CPM-RSM
        var a = Bytes(ours);
        var sap = ProgramFile.Read(Path.Combine(p17, "P17a", "P17a.sdb")).Data;
        // P17a's cases each hold two lane factors, as P17a has two lanes (P16b none): the record is compared before
        // NumLaneFactors (field 20) and after the LaneFactors list, whose bytes are the lanes' own.
        var n = ours.Items!.IndexOf(ours.Field("NumLaneFactors")!); // by name: the moving assignments' fields come before it
        var head = a.AsSpan(0, a.Length - Bytes(ours.Items[n]).Length - Bytes(ours.Items[n + 1]).Length - ours.Items.Skip(n + 2).Sum(f => Bytes(f).Length));
        var tail = a.AsSpan(head.Length + Bytes(ours.Items[n]).Length + Bytes(ours.Items[n + 1]).Length);
        var at = sap.AsSpan().IndexOf(head);
        if (at < 0) throw new Exception("the writer's CPM-HYP record up to its lane factors is not in P17a: " + Convert.ToHexString(head));
        var after = sap.AsSpan(at + head.Length, 200 + tail.Length).IndexOf(tail);
        if (after < 0) throw new Exception($"the writer's CPM-HYP record after its lane factors ({head.Length}+{tail.Length} of {a.Length}) is not in P17a: " + Convert.ToHexString(tail));
        if (sap[at + head.Length] != 2) throw new Exception("P17a's CPM-HYP does not hold two lane factors");
        // Each design limit state's list takes an entry of 0 and 0 (P17a's entry 18 in both).
        foreach (var state in mine.Section(1).Field("ComboOptions")!.Items![0].Field("LimitStates")!.Items!)
            if (state.Field("CaseSelection")!.Items![^1] is not { Items: [{ Number: 0 }, { Number: 0 }] }) throw new Exception("limit state entry");
    }

    static void AddDelete(string p16)
    {
        var path = Path.Combine(p16, "P16b", "P16b.sdb");
        var m = ProgramModel.Open(ProgramFile.Read(path));
        var before = Bytes(m.Section(1));
        var e = new SdbEdits(m);
        e.AddHyperstaticCase("CPM-HYP", "CPM-PT8");
        e.DeleteLoadCase("CPM-HYP");
        var after = Bytes(ProgramModel.Open(ProgramFile.Read(m.Write())).Section(1));
        if (!before.AsSpan().SequenceEqual(after)) throw new Exception("adding and deleting CPM-HYP did not give P16b's section back");
        // Deleting the base case is refused while the hyperstatic case names it.
        e.AddHyperstaticCase("CPM-HYP", "CPM-PT8");
        try { e.DeleteLoadCase("CPM-PT8"); throw new Exception("deleting CPM-PT8 under CPM-HYP was not refused"); }
        catch (Exception x) when (x.Message.Contains("base case")) { }
    }

    /// <summary>P17a's CPM-MOD has an entry in each design limit state's case list, as every new case does (P17a's
    /// lists hold 18 entries for its 18 cases): the writer's modal case added to P16b gives each list its entries up to
    /// CPM-MOD as P17a's bytes hold them. P17a's vehicle is not read yet, so its bytes are searched.</summary>
    static void ModalLimitStates(string p16, string p17)
    {
        var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(p16, "P16b", "P16b.sdb")));
        new SdbEdits(m).AddModalCase("CPM-MOD", "MODAL", 12, 1);
        var mine = ProgramModel.Open(ProgramFile.Read(m.Write())).Section(1);
        var cases = mine.Field("LoadCases")!.Items!.Count;
        var sap = ProgramFile.Read(Path.Combine(p17, "P17a", "P17a.sdb")).Data;
        var states = mine.Field("ComboOptions")!.Items![0].Field("LimitStates")!.Items!;
        if (states.Count == 0) throw new Exception("P16b has no design limit states");
        foreach (var (state, i) in states.Select((x, i) => (x, i)))
        {
            var list = state.Field("CaseSelection")!.Items!;
            if (list.Count != cases || list[^1] is not { Items: [{ Number: 0 }, { Number: 0 }] }) throw new Exception($"limit state {i + 1}: {list.Count} entries for {cases} cases, last not 0 and 0");
            var run = list.SelectMany(Bytes).ToArray();
            if (sap.AsSpan().IndexOf(run) < 0) throw new Exception($"limit state {i + 1}'s entries up to CPM-MOD are not in P17a: {Convert.ToHexString(run)}");
        }
    }
}
