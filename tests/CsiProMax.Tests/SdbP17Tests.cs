using CsiProMax.ProgramFiles;

/// <summary>Lanes and vehicle classes as SAP2000 26.3 saved them in P17 (pc-captures/sap-forms/P17, 2026-12-16): P17a is
/// P16b with lanes CPM-LANE1 (frame 213) and CPM-LANE2 (frame 214), width 3, offset 0, and class CPM-CLASS holding
/// CPM-HL at scale 1 after SAP2000's own class CPM-HL; P17b is P17a with CPM-LANE1 deleted. SdbEdits must give SAP2000's
/// lists byte for byte. CPM_SAP_P17 = the P17 folder, CPM_SAP_P16 the P16 folder.</summary>
static class SdbP17Tests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_P17") is not { Length: > 0 } p17 || !File.Exists(Path.Combine(p17, "P17b", "P17b.sdb"))) yield break;
        yield return ("sdb lanes: lane CPM-LANE1 deleted while CPM-LANE2 stays is P17b's lanes and lane factors byte for byte (CPM_SAP_P17)", () => LaneDelete(p17));
        if (File.Exists(Path.Combine(p17, "P17f", "P17f.sdb")))
            yield return ("sdb lanes: P17c, P17e and P17f open with their moving load cases' lane assignments as SAP2000 26.3 saved them (CPM_SAP_P17)", () => MovingCasesOpen(p17));
        if (File.Exists(Path.Combine(p17, "P17f", "P17f.sdb")))
            yield return ("sdb lanes: a moving load case taken off P17c, P17e or P17f and added again by SdbEdits.AddMovingCase is SAP2000's model data byte for byte (CPM_SAP_P17)", () => MovingCaseAdded(p17));
        if (Environment.GetEnvironmentVariable("CPM_SAP_P16") is { Length: > 0 } p16 && File.Exists(Path.Combine(p16, "P16b", "P16b.sdb")))
            yield return ("sdb lanes: two lanes and vehicle class CPM-CLASS added to P16b are P17a's lanes, lane factors and classes byte for byte (CPM_SAP_P17, CPM_SAP_P16)", () => LanesAndClass(p16, p17));
    }

    static byte[] Bytes(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return ms.ToArray(); }

    static void Same(string what, Value mine, Value sap)
    {
        var a = Bytes(mine); var b = Bytes(sap);
        var diff = Enumerable.Range(0, Math.Min(a.Length, b.Length)).Where(i => a[i] != b[i]).Take(8).ToList();
        if (!a.AsSpan().SequenceEqual(b)) throw new Exception($"{what}: writer {a.Length} bytes, SAP2000 {b.Length}; first differences at {string.Join(",", diff)}");
    }

    static Value Misc(ProgramModel m, string list) => m.Section(1).Field("BridgeMisc")!.Field(list)!;

    /// <summary>Every case both files have: the same lane factors.</summary>
    static void Factors(ProgramModel mine, ProgramModel sap)
    {
        var b = sap.Section(1).Field("LoadCases")!.Items!.ToDictionary(c => c.Field("Name")!.Text);
        var n = 0;
        foreach (var c in mine.Section(1).Field("LoadCases")!.Items!)
        {
            if (!b.TryGetValue(c.Field("Name")!.Text, out var s)) continue;
            Same($"case {c.Field("Name")!.Text} NumLaneFactors", c.Field("NumLaneFactors")!, s.Field("NumLaneFactors")!);
            Same($"case {c.Field("Name")!.Text} LaneFactors", c.Field("LaneFactors")!, s.Field("LaneFactors")!);
            n++;
        }
        if (n < 10) throw new Exception($"only {n} cases compared");
    }

    /// <summary>P17c, P17e and P17f (2026-12-16) hold moving load cases made by LoadCases.Moving.SetCase and the Lane
    /// Assignments and Lanes Loaded imports (their log.txt): each opens, writes its model data back byte for byte, and its assignments
    /// read as the logs' rows (class CPM-CLASS is the second class; lanes by place from 1).</summary>
    static void MovingCasesOpen(string p17)
    {
        var want = new Dictionary<string, (string Case, long Class, double Scale, long Min, long Max, long[] Lanes)[]>
        {
            ["P17c"] = [("CPM-MOVE", 2, 1.2, 1, 2, [1, 2])],
            ["P17e"] = [("CPM-MOVE", 2, 1.2, 1, 2, [1, 2]), ("CPM-MV3", 2, 1.5, 2, 3, [1, 2, 3])],
            ["P17f"] = [("CPM-MOVE", 2, 1.2, 1, 2, [1, 2]), ("CPM-MV1", 2, 1, 1, 1, [2])],
        };
        foreach (var (stage, cases) in want)
        {
            var file = ProgramFile.Read(Path.Combine(p17, stage, stage + ".sdb"));
            var m = ProgramModel.Open(file);
            var all = m.Section(1).Field("LoadCases")!.Items!;
            var moving = all.Where(c => c.Field("Type")!.Number == 9).ToList();
            if (moving.Count != cases.Length) throw new Exception($"{stage}: {moving.Count} moving cases, the log has {cases.Length}");
            if (all.Where(c => c.Field("Type")!.Number != 9).Any(c => c.Field("NumMovingAssignments")!.Number != 0 || c.Field("MovingAssignments")!.Items is not null))
                throw new Exception($"{stage}: a case that is not a moving case has lane assignments");
            foreach (var (c, w) in moving.Zip(cases))
            {
                var a = c.Field("MovingAssignments")!.Items!;
                if (c.Field("Name")!.Text != w.Case || c.Field("NumMovingAssignments")!.Number != 1 || a.Count != 1) throw new Exception($"{stage}: case {c.Field("Name")!.Text}");
                var r = a[0];
                var lanes = r.Field("Lanes")!.Items!.Select(x => x.Number).ToArray();
                if (r.Items![0].Number != 0 || r.Field("Class")!.Number != w.Class || r.Field("Scale")!.Double != w.Scale || r.Field("MinLoaded")!.Number != w.Min
                    || r.Field("MaxLoaded")!.Number != w.Max || r.Field("NumLanes")!.Number != w.Lanes.Length || !lanes.SequenceEqual(w.Lanes) || r.Items[7].Number != 1)
                    throw new Exception($"{stage}: case {w.Case}'s assignment reads class {r.Field("Class")!.Number}, scale {r.Field("Scale")!.Double}, lanes {string.Join(",", lanes)}");
                if (c.Field("LaneFactors")!.Items!.Any(f => f.Items![0].Number != 0 || f.Items[1].Number != 1 || f.Items[2].Double != 1)) throw new Exception($"{stage}: case {w.Case}'s lane factors");
            }
            if (!ProgramFile.Read(m.Write()).Data.AsSpan().SequenceEqual(file.Data)) throw new Exception($"{stage}: written back, the model data is not SAP2000's byte for byte");
        }
    }

    /// <summary>Each save's last case is the moving case LoadCases.Moving.SetCase made there (P17c CPM-MOVE, P17e CPM-MV3,
    /// P17f CPM-MV1, their log.txt). With that case and its entries in the design limit states taken off, AddMovingCase
    /// with the log's assignment must give the save's model data back byte for byte (its GUID set to SAP2000's).</summary>
    static void MovingCaseAdded(string p17)
    {
        foreach (var (stage, name, lanes, scale, min, max) in new[] { ("P17c", "CPM-MOVE", new[] { "CPM-LANE1", "CPM-LANE2" }, 1.2, 1, 2),
            ("P17e", "CPM-MV3", ["CPM-LANE1", "CPM-LANE2", "CPM-LANE3"], 1.5, 2, 3), ("P17f", "CPM-MV1", ["CPM-LANE2"], 1.0, 1, 1) })
        {
            var file = ProgramFile.Read(Path.Combine(p17, stage, stage + ".sdb"));
            var m = ProgramModel.Open(file);
            var cases = m.Section(1).Field("LoadCases")!;
            var sap = cases.Items![^1];
            if (sap.Field("Name")!.Text != name) throw new Exception($"{stage}: the last case is {sap.Field("Name")!.Text}");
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
            new SdbEdits(m).AddMovingCase(name, "CPM-CLASS", scale, min, max, lanes);
            var mine = cases.Items[^1];
            mine.Field("Guid")!.Bytes = (byte[])sap.Field("Guid")!.Bytes.Clone();
            Same($"{stage} case {name}", mine, sap);
            if (!ProgramFile.Read(m.Write()).Data.AsSpan().SequenceEqual(file.Data)) throw new Exception($"{stage}: with {name} added, the model data is not SAP2000's byte for byte");
        }
    }

    static void LaneDelete(string p17)
    {
        var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(p17, "P17a", "P17a.sdb")));
        new SdbEdits(m).DeleteLane("CPM-LANE1");
        // The PC script deleted the lane by sending CPM-LANE2's row back with only its frame, width and offset, so SAP2000
        // read its blank DiscSpan as No (P17b's $2k: DiscSpan=No). That is the row sent again, not the delete: it is
        // set here as the import set it.
        m.Section(1).Field("BridgeMisc")!.Field("Lanes")!.Items![0].Field("DiscSpan")!.Number = 0;
        var mine = ProgramModel.Open(ProgramFile.Read(m.Write()));
        var sap = ProgramModel.Open(ProgramFile.Read(Path.Combine(p17, "P17b", "P17b.sdb")));
        Same("Lanes", Misc(mine, "Lanes"), Misc(sap, "Lanes"));
        Factors(mine, sap);
    }

    /// <summary>P17a's vehicle CPM-HL came from a Vehicles 1 row with Type blank (SAP2000 kept a three-axle vehicle), so
    /// the vehicle is the Engine's HL-93K here and only the classes, which name it by place, are compared.</summary>
    static void LanesAndClass(string p16, string p17)
    {
        var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(p16, "P16b", "P16b.sdb")));
        var e = new SdbEdits(m);
        e.AddLane("CPM-LANE1", ["213"], 0, 3);
        e.AddLane("CPM-LANE2", ["214"], 0, 3);
        e.AddStandardVehicle("CPM-HL", "HL-93K", 1);
        e.AddVehicleClass("CPM-CLASS", "CPM-HL", 1);
        var mine = ProgramModel.Open(ProgramFile.Read(m.Write()));
        var sap = ProgramModel.Open(ProgramFile.Read(Path.Combine(p17, "P17a", "P17a.sdb")));
        Same("Lanes", Misc(mine, "Lanes"), Misc(sap, "Lanes"));
        Same("VehicleClasses", Misc(mine, "VehicleClasses"), Misc(sap, "VehicleClasses"));
        Factors(mine, sap);
    }
}
