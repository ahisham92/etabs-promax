using CsiProMax.ProgramFiles;

/// <summary>Renames and deletes as SAP2000 26.3 saved them in P16b from P16a (pc-captures/sap-forms/P16, 2026-12-16):
/// Func.ChangeName CPM-RSW1 to CPM-RSW2, FrameObj.DeleteLoadTemperature on frame 213 in DEAD, lane CPM-LANE deleted
/// through the Lane Definition Data table, LoadCases.ChangeName CPM-RSY to CPM-RSZ. And P16a's lane CPM-LANE on frame 213
/// (width 3, offset 0) added to P15f. SdbEdits must give SAP2000's lists byte for byte. CPM_SAP_P16 = the P16 folder,
/// CPM_SAP_P15 the P15 folder.</summary>
static class SdbP16bTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_P16") is { Length: > 0 } p16 && File.Exists(Path.Combine(p16, "P16b", "P16b.sdb")))
        {
            yield return ("sdb renames: a function and a load case renamed, a frame temperature load and the last lane deleted are P16b's lists byte for byte (CPM_SAP_P16)", () => Renames(p16));
            if (Environment.GetEnvironmentVariable("CPM_SAP_P15") is { Length: > 0 } p15 && File.Exists(Path.Combine(p15, "P15f", "P15f.sdb")))
                yield return ("sdb lane: lane CPM-LANE on frame 213 added to P15f is P16a's lane and lane factors byte for byte (CPM_SAP_P16, CPM_SAP_P15)", () => Lane(p15, p16));
        }
    }

    static byte[] Bytes(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return ms.ToArray(); }

    static void Same(string what, Value mine, Value sap)
    {
        var a = Bytes(mine); var b = Bytes(sap);
        var diff = Enumerable.Range(0, Math.Min(a.Length, b.Length)).Where(i => a[i] != b[i]).Take(8).ToList();
        if (!a.AsSpan().SequenceEqual(b)) throw new Exception($"{what}: writer {a.Length} bytes, SAP2000 {b.Length}; first differences at {string.Join(",", diff)}");
    }

    /// <summary>A copy of the load cases with each case's run state (bytes 70 to 79 of its run record) cleared: SAP2000
    /// stamps the cases P16a added when it opens the file again, which is not one of the edits.</summary>
    static Value Cases(ProgramModel m)
    {
        var cases = m.Section(1).Field("LoadCases")!.Clone();
        foreach (var c in cases.Items!) Array.Clear(c.Field("HystereticDamping")!.Items![0].Bytes, 70, 10);
        return cases;
    }

    static void Renames(string p16)
    {
        var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(p16, "P16a", "P16a.sdb")));
        var e = new SdbEdits(m);
        e.RenameFunction("CPM-RSW1", "CPM-RSW2");
        e.DeleteFrameTemperature("213", "DEAD");
        e.DeleteLane("CPM-LANE");
        e.RenameLoadCase("CPM-RSY", "CPM-RSZ");
        var mine = ProgramModel.Open(ProgramFile.Read(m.Write()));
        var sap = ProgramModel.Open(ProgramFile.Read(Path.Combine(p16, "P16b", "P16b.sdb")));
        foreach (var list in new[] { "Functions", "TimeVaryings", "FrameTemperatureLoads", "BridgeMisc" })
            Same(list, mine.Section(1).Field(list)!, sap.Section(1).Field(list)!);
        Same("LoadCases", Cases(mine), Cases(sap));
    }

    static void Lane(string p15, string p16)
    {
        var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(p15, "P15f", "P15f.sdb")));
        new SdbEdits(m).AddLane("CPM-LANE", ["213"], 0, 3);
        var mine = ProgramModel.Open(ProgramFile.Read(m.Write()));
        var sap = ProgramModel.Open(ProgramFile.Read(Path.Combine(p16, "P16a", "P16a.sdb")));
        Same("Lanes", mine.Section(1).Field("BridgeMisc")!.Field("Lanes")!, sap.Section(1).Field("BridgeMisc")!.Field("Lanes")!);
        // P16a added four cases after P15f's: each case P15f had got the same lane factor record.
        var a = mine.Section(1).Field("LoadCases")!.Items!; var b = sap.Section(1).Field("LoadCases")!.Items!;
        for (var i = 0; i < a.Count; i++)
        {
            if (a[i].Field("Name")!.Text != b[i].Field("Name")!.Text) throw new Exception($"case {i}: {a[i].Field("Name")!.Text} against {b[i].Field("Name")!.Text}");
            Same($"case {a[i].Field("Name")!.Text} NumLaneFactors", a[i].Field("NumLaneFactors")!, b[i].Field("NumLaneFactors")!);
            Same($"case {a[i].Field("Name")!.Text} LaneFactors", a[i].Field("LaneFactors")!, b[i].Field("LaneFactors")!);
        }
    }
}
