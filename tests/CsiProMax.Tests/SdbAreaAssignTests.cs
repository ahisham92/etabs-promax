using System.Globalization;
using CsiProMax.CsiTables;
using CsiProMax.ProgramFiles;

/// <summary>Assign > Area's small kinds against SAP2000 26.3's own saves of 2026-12-23, one kind a save (Q1h to Q1o, Q1m2 on P01:
/// SdbEdits.AreaAssigns). CPM_SAP_Q1 = a folder with those saves and their .$2k; no .sdb is in the repo, so without it nothing here runs.</summary>
static class SdbAreaAssignTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static string Bytes(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return Convert.ToHexString(ms.ToArray()); }

    static string Rows(Dictionary<string, List<Dictionary<string, string>>> t, string table) => string.Join("; ", t.GetValueOrDefault(table, []).Select(r => string.Join(" ",
        r.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + (double.TryParse(kv.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v.ToString("G12", CultureInfo.InvariantCulture) : kv.Value)))));

    public static IEnumerable<(string, Action)> All()
    {
        var folder = Environment.GetEnvironmentVariable("CPM_SAP_Q1") ?? "";
        if (!File.Exists(Path.Combine(folder, "Q1m2.sdb"))) yield break;
        string At(string f) => Path.Combine(folder, f);
        yield return ("sdb area assigns: the tables read as SAP2000 exported them (Q1m2, CPM_SAP_Q1)", () =>
        {
            var (mine, sap) = (CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(At("Q1m2.sdb"))).Text), CsiTableText.Parse(File.ReadAllText(At("Q1m2.$2k"))));
            foreach (var (table, _) in SdbEdits.AreaAssignTables) Check(Rows(sap, table).Length > 0 && Rows(mine, table) == Rows(sap, table), $"{table}: {Rows(mine, table)} not {Rows(sap, table)}");
        });
        yield return ("sdb area assigns: each kind is SAP2000's own record byte for byte, and taking it off puts the file back (Q1h to Q1o, CPM_SAP_Q1)", () =>
        {
            // The save before, the save with it, its table and the list it is kept in (none: the area's own record).
            foreach (var (before, after, table, list) in new[]
            {
                ("Q1g", "Q1h", SdbEdits.AreaMassTable, "AreaMasses"), ("Q1h", "Q1i", SdbEdits.AreaTemperatureTable, "MaterialTemperatures"), ("Q1i", "Q1j", SdbEdits.AreaOffsetTable, ""),
                ("Q1j", "Q1k", SdbEdits.AreaThickTable, ""), ("Q1k", "Q1m2", SdbEdits.AreaMeshTable, "AreaMeshes"), ("Q1m", "Q1n", SdbEdits.AreaEdgeTable, ""), ("Q1n", "Q1o", SdbEdits.AreaCreepTable, ""),
            })
            {
                var (was, sap) = (ProgramModel.Open(At(before + ".sdb")), ProgramModel.Open(At(after + ".sdb")));
                string Of(ProgramModel m) => list.Length > 0 ? Bytes(m.Section(1).Field(list)!) : Bytes(m.Section(1).Field("Areas")!.Items![0]);
                var (start, edits) = (Of(was), new SdbEdits(was));
                var rows = CsiTableText.Parse(File.ReadAllText(At(after + ".$2k")))[table].GroupBy(r => r["Area"]).ToList();
                foreach (var g in rows) edits.SetAreaAssign(table, g.Key, g.ToList());
                Check(Of(was) == Of(sap), $"{after}: {table} is not SAP2000's record");
                foreach (var g in rows) edits.SetAreaAssign(table, g.Key, []);
                Check(Of(was) == start, $"{after}: {table} taken off is not the file before");
            }
        });
        yield return ("sdb frame assigns: a frame's material temperature and creep rebar ratio are the bytes of SAP2000's own (Q3e, Q3f; on Q1o, CPM_SAP_Q1)", () =>
        {
            // Frames 214 and 215 (places 2 and 3): 23.5 and 24.5 degrees, the second by joint pattern Default; ratio 0.0137.
            const string Q3e = "010A5459454C454D54454D50010000000102000000020000000000000000803740000000000" + "10A5459454C454D54454D50010000000103000000020000000000000000803840" + "01000000",
                Q3f = "010F4672616D655265626172526174696F01000000010000000001000000000000000000000000000000000106000000E63FA4DFBE0E8C3F";
            var m = ProgramModel.Open(At("Q1o.sdb"));
            var (e, frame) = (new SdbEdits(m), m.Section(1).Field("Frames")!.Items![1]);
            var (list, was) = (m.Section(1).Field("MaterialTemperatures")!, Bytes(frame));
            var before = Bytes(list);
            e.SetFrameAssign(SdbEdits.FrameTemperatureTable, "214", new() { ["Temp"] = "23.5" });
            e.SetFrameAssign(SdbEdits.FrameTemperatureTable, "215", new() { ["Temp"] = "24.5", ["JtPattern"] = "Default" });
            Check(Bytes(list).EndsWith(Q3e, StringComparison.Ordinal), Bytes(list));
            e.SetFrameAssign(SdbEdits.FrameCreepTable, "214", new() { ["IsUser"] = "Yes", ["UserRatio"] = "0.0137" });
            Check(Bytes(frame).Contains(Q3f + new string('0', 80), StringComparison.Ordinal), "the creep record");
            foreach (var f in new[] { "214", "215" }) foreach (var (table, _) in SdbEdits.FrameAssignTables) e.SetFrameAssign(table, f, null);
            Check(Bytes(list) == before && Bytes(frame) == was, "taken off is not the file before");
        });
    }
}
