using CsiProMax.ProgramFiles;

/// <summary>Lanes past three and moving load cases of more than one assignment as SAP2000 26.3 saved them in P23
/// (pc-captures/sap-forms/P23, 2026-12-17, script pc-captures/tonight/sap2000/P23.cs): P23a is P17e with lanes CPM-LANE4..6
/// on frames 216..218 (width 3, offset 0); P23b is P23a with moving case CPM-MV6 (CPM-CLASS x 1 on the six lanes, 1 to 6
/// loaded); P23c is P17c with a second assignment on CPM-MOVE (CPM-CLASS x 0.8 on CPM-LANE2, 1 to 1); P23d is P23c with a
/// third (x 0.5 on CPM-LANE1 and CPM-LANE2, 0 to 2). CPM_SAP_P23 = the P23 folder, CPM_SAP_P17 the P17 folder.</summary>
static class SdbP23Tests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_P23") is not { Length: > 0 } p23 || !File.Exists(Path.Combine(p23, "P23d", "P23d.sdb"))) yield break;
        var p17 = Environment.GetEnvironmentVariable("CPM_SAP_P17") ?? "";
        if (File.Exists(Path.Combine(p17, "P17e", "P17e.sdb")))
            yield return ("sdb lanes: lanes 4 to 6 added to P17e are P23a's lanes and lane factors byte for byte, and a seventh is refused (CPM_SAP_P23, CPM_SAP_P17)", () => SixLanes(p17, p23));
        yield return ("sdb lanes: moving case CPM-MV6 on six lanes taken off P23b and added again is P23b byte for byte (CPM_SAP_P23)", () => SixLaneCase(p23));
        if (File.Exists(Path.Combine(p17, "P17c", "P17c.sdb")))
            yield return ("sdb lanes: CPM-MOVE given two and three lane assignments is P23c's and P23d's case byte for byte (CPM_SAP_P23, CPM_SAP_P17)", () => MoreAssignments(p17, p23));
    }

    static byte[] Bytes(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return ms.ToArray(); }

    static void Same(string what, Value mine, Value sap)
    {
        var a = Bytes(mine); var b = Bytes(sap);
        var diff = Enumerable.Range(0, Math.Min(a.Length, b.Length)).Where(i => a[i] != b[i]).Take(8).ToList();
        if (!a.AsSpan().SequenceEqual(b)) throw new Exception($"{what}: writer {a.Length} bytes, SAP2000 {b.Length}; first differences at {string.Join(",", diff)}");
    }

    static ProgramModel Open(string folder, string stage) => ProgramModel.Open(ProgramFile.Read(Path.Combine(folder, stage, stage + ".sdb")));

    static Value Case(ProgramModel m, string name) => m.Section(1).Field("LoadCases")!.Items!.First(c => c.Field("Name")!.Text == name);

    static void SixLanes(string p17, string p23)
    {
        var m = Open(p17, "P17e");
        var e = new SdbEdits(m);
        e.AddLane("CPM-LANE4", ["216"], 0, 3);
        e.AddLane("CPM-LANE5", ["217"], 0, 3);
        e.AddLane("CPM-LANE6", ["218"], 0, 3);
        // The PC script sent CPM-LANE3's row back with the new ones, with only its frame, width and offset, so SAP2000 read
        // its blank DiscSpan as No (as in P17b): that is the row sent again, not the new lanes; set here as the import set it.
        m.Section(1).Field("BridgeMisc")!.Field("Lanes")!.Items![2].Field("DiscSpan")!.Number = 0;
        var mine = ProgramModel.Open(ProgramFile.Read(m.Write()));
        var sap = Open(p23, "P23a");
        Same("Lanes", mine.Section(1).Field("BridgeMisc")!.Field("Lanes")!, sap.Section(1).Field("BridgeMisc")!.Field("Lanes")!);
        var b = sap.Section(1).Field("LoadCases")!.Items!.ToDictionary(c => c.Field("Name")!.Text);
        var n = 0;
        foreach (var c in mine.Section(1).Field("LoadCases")!.Items!)
        {
            var s = b[c.Field("Name")!.Text];
            Same($"case {c.Field("Name")!.Text} NumLaneFactors", c.Field("NumLaneFactors")!, s.Field("NumLaneFactors")!);
            Same($"case {c.Field("Name")!.Text} LaneFactors", c.Field("LaneFactors")!, s.Field("LaneFactors")!);
            n++;
        }
        if (n < 10) throw new Exception($"only {n} cases compared");
        try { new SdbEdits(mine).AddLane("CPM-LANE7", ["219"], 0, 3); throw new Exception("a seventh lane was not refused"); }
        catch (Exception x) when (x.Message.Contains("lane number 7")) { }
    }

    static void SixLaneCase(string p23)
    {
        var file = ProgramFile.Read(Path.Combine(p23, "P23b", "P23b.sdb"));
        var m = ProgramModel.Open(file);
        var cases = m.Section(1).Field("LoadCases")!;
        var sap = cases.Items![^1];
        if (sap.Field("Name")!.Text != "CPM-MV6") throw new Exception($"the last case is {sap.Field("Name")!.Text}");
        cases.Items.RemoveAt(cases.Items.Count - 1);
        cases.Columns = cases.Items.Count;
        foreach (var options in m.Section(1).Field("ComboOptions")?.Items ?? [])
            foreach (var state in options.Field("LimitStates")?.Items ?? [])
                if (state.Field("CaseSelection") is { Items: { Count: > 0 } list } selection)
                {
                    list.RemoveAt(list.Count - 1);
                    selection.Columns = list.Count;
                    state.Items![2].Number = list.Count;
                }
        new SdbEdits(m).AddMovingCase("CPM-MV6", [new SdbEdits.MovingAssignment("CPM-CLASS", 1, 1, 6, ["CPM-LANE1", "CPM-LANE2", "CPM-LANE3", "CPM-LANE4", "CPM-LANE5", "CPM-LANE6"])]);
        var mine = cases.Items[^1];
        mine.Field("Guid")!.Bytes = (byte[])sap.Field("Guid")!.Bytes.Clone();
        Same("case CPM-MV6", mine, sap);
        if (!ProgramFile.Read(m.Write()).Data.AsSpan().SequenceEqual(file.Data)) throw new Exception("with CPM-MV6 added, the model data is not P23b's byte for byte");
    }

    static readonly SdbEdits.MovingAssignment First = new("CPM-CLASS", 1.2, 1, 2, ["CPM-LANE1", "CPM-LANE2"]);
    static readonly SdbEdits.MovingAssignment Second = new("CPM-CLASS", 0.8, 1, 1, ["CPM-LANE2"]);
    static readonly SdbEdits.MovingAssignment Third = new("CPM-CLASS", 0.5, 0, 2, ["CPM-LANE1", "CPM-LANE2"]);

    static void MoreAssignments(string p17, string p23)
    {
        foreach (var (from, folder, to, list) in new[] { ("P17c", p17, "P23c", new[] { First, Second }), ("P23c", p23, "P23d", new[] { First, Second, Third }) })
        {
            var m = Open(folder, from);
            new SdbEdits(m).SetMovingAssignments("CPM-MOVE", list);
            var mine = Case(ProgramModel.Open(ProgramFile.Read(m.Write())), "CPM-MOVE");
            var sap = Case(Open(p23, to), "CPM-MOVE");
            // The run record keeps the run state SAP2000's unlock sets on opening (P17e, SdbP17Tests.ThirdLane): not the assignments.
            mine.Field("HystereticDamping")!.Items![0].Bytes = (byte[])sap.Field("HystereticDamping")!.Items![0].Bytes.Clone();
            Same($"{from} to {to}: case CPM-MOVE", mine, sap);
        }
        var d = ProgramFile.Read(Path.Combine(p23, "P23d", "P23d.sdb"));
        var again = ProgramModel.Open(d);
        new SdbEdits(again).SetMovingAssignments("CPM-MOVE", [First, Second, Third]);
        if (!ProgramFile.Read(again.Write()).Data.AsSpan().SequenceEqual(d.Data)) throw new Exception("P23d with its own three assignments set again is not P23d byte for byte");
    }
}
