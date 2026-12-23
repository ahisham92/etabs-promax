using CsiProMax.ProgramFiles;

/// <summary>Nonlinear static cases as SAP2000 26.3 saved them in P15f (pc-captures/sap-forms/P15, 2026-12-15): CPM-NL0 with
/// no geometric nonlinearity, CPM-NLG2 with P-Delta plus large displacements, CPM-NLI starting from CPM-NL0. A case
/// SdbEdits.AddNonlinearStaticCase adds to P15f must carry SAP2000's own bytes for each, and SdbModel must read P15f's
/// cases back as SAP2000's export does. CPM_SAP_P15 = the P15 folder.</summary>
static class SdbP15fCaseTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_P15") is { Length: > 0 } p15 && File.Exists(Path.Combine(p15, "P15f", "P15f.sdb")))
            yield return ("sdb cases: nonlinear static geometric none, large displacements and an initial case are P15f's bytes (CPM_SAP_P15)", () => Cases(p15));
    }

    static byte[] Bytes(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return ms.ToArray(); }

    static Value Case(ProgramModel m, string name) => m.Section(1).Field("LoadCases")!.Items!.First(c => c.Field("Name")?.Text == name);

    static void Same(string what, Value a, Value b)
    {
        var x = Bytes(a); var y = Bytes(b);
        if (!x.AsSpan().SequenceEqual(y)) throw new Exception($"{what}: writer {Convert.ToHexString(x)}, SAP2000 {Convert.ToHexString(y)}");
    }

    static void Cases(string p15)
    {
        var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(p15, "P15f", "P15f.sdb")));
        var e = new SdbEdits(m);
        e.AddNonlinearStaticCase("CPM-X0", [("DEAD", 1)], "None");
        e.AddNonlinearStaticCase("CPM-XG2", [("DEAD", 1)], "P-Delta and Large Displacements");
        e.AddNonlinearStaticCase("CPM-XI", [("DEAD", 1)], "None", "CPM-NL0");
        try { e.AddNonlinearStaticCase("CPM-XR", [("DEAD", 1)], "None", "CPM-RSU2"); throw new Exception("a start from a response spectrum case was not refused"); }
        catch (InvalidDataException x) when (x.Message.Contains("not a nonlinear static case")) { }
        var mine = ProgramModel.Open(ProgramFile.Read(m.Write()));
        foreach (var (ours, sap) in new[] { ("CPM-X0", "CPM-NL0"), ("CPM-XG2", "CPM-NLG2"), ("CPM-XI", "CPM-NLI") })
        {
            Same($"{ours} geometric nonlinearity", Case(mine, ours).Field("Nonlinearity")!, Case(m, sap).Field("Nonlinearity")!);
            Same($"{ours} initial case", Case(mine, ours).Items![6], Case(m, sap).Items![6]);
        }
        var text = SdbModel.S2k(mine.Section(1), mine.File.Program, mine.File.Version).Text;
        foreach (var line in new[] { "Case=CPM-NLG2   GeoNonLin=\"Large Displ\"", "Case=CPM-XG2   GeoNonLin=\"Large Displ\"", "Case=CPM-NL0   GeoNonLin=None", "Case=CPM-NLI   Type=NonStatic   InitialCond=CPM-NL0", "Case=CPM-XI   Type=NonStatic   InitialCond=CPM-NL0" })
            // Every field of the line on one row, in whatever order the row has them.
            if (!text.Split('\n').Any(row => line.Split("   ").All(field => ("   " + row.Trim() + "   ").Contains("   " + field + "   ", StringComparison.Ordinal)))) throw new Exception($"read back without: {line}");
    }
}
