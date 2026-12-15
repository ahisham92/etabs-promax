using CsiProMax.ProgramFiles;

/// <summary>
/// Define > Section Cuts written into a SAP2000 .SDB as SAP2000 26.3 saved them in P15f (pc-captures/sap-forms/P15,
/// 2026-12-15: P01 with group CPM-SCG and cuts by it, imported through Section Cuts 1 - General): a user location, one
/// angle about each axis, analysis at the default place, wall/spandrel/slab design and a wall at a 30 degree design angle.
/// Each is made again by the writer on P15f itself and its block and axes compared byte for byte; P15g is P15f less CPM-SC13.
/// CPM_SAP_P15 = the P15 folder.
/// </summary>
static class SdbSectionCutTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_P15") is { Length: > 0 } p15 && File.Exists(Path.Combine(p15, "P15f", "P15f.sdb")))
        {
            yield return ("sdb section cuts: each kind P15f shows is its cut byte for byte, and reads back as its row (CPM_SAP_P15)", () => Kinds(p15));
            yield return ("sdb section cuts: deleting CPM-SC13 from P15f leaves P15g's cuts (CPM_SAP_P15)", () => Delete(p15));
        }
    }

    static readonly SdbEdits.SdbCut[] Cuts =
    [
        new("CPM-SC4", "CPM-SCG", DefaultLoc: false, X: 1, Y: 2, Z: 3),
        new("CPM-SC8", "CPM-SCG", DefaultLoc: false, A: 10),
        new("CPM-SC9", "CPM-SCG", DefaultLoc: false, B: 10),
        new("CPM-SC10", "CPM-SCG", DefaultLoc: false, C: 10),
        new("CPM-SC15", "CPM-SCG"),
        new("CPM-SC17", "CPM-SCG", Type: 2),
        new("CPM-SC18", "CPM-SCG", Type: 3),
        new("CPM-SC19", "CPM-SCG", Type: 4),
        new("CPM-SC20", "CPM-SCG", Type: 2, DesignAngle: 30),
    ];

    static List<Value> List(ProgramModel m) => m.Section(1).Field("SectionCuts")!.Items!;

    static void Kinds(string p15)
    {
        var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(p15, "P15f", "P15f.sdb")));
        var e = new SdbEdits(m);
        foreach (var c in Cuts) e.AddSectionCut(c with { Name = "X" + c.Name });
        var back = ProgramModel.Open(ProgramFile.Read(m.Write()));
        var cuts = List(back);
        foreach (var c in Cuts)
        {
            var sap = cuts.Single(x => x.Field("Name")!.Text == c.Name);
            var mine = cuts.Single(x => x.Field("Name")!.Text == "X" + c.Name);
            Check(sap.Items![1].Bytes.AsSpan().SequenceEqual(mine.Items![1].Bytes), $"{c.Name}: block SAP2000 {Convert.ToHexString(sap.Items[1].Bytes)}, writer {Convert.ToHexString(mine.Items[1].Bytes)}");
            // A plain analysis cut at the default place keeps x062's zero axes (CutTail); every other one has P15f's axes.
            if (c.Name != "CPM-SC15")
                Check(sap.Items[^1].Bytes.AsSpan().SequenceEqual(mine.Items[^1].Bytes), $"{c.Name}: axes SAP2000 {Convert.ToHexString(sap.Items[^1].Bytes)}, writer {Convert.ToHexString(mine.Items[^1].Bytes)}");
        }
        var rows = CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(back.Section(1), back.File.Program, back.File.Version).Text).GetValueOrDefault("SECTION CUTS 1 - GENERAL") ?? [];
        foreach (var c in Cuts)
        {
            static string Row(Dictionary<string, string> r) => string.Join(" ", r.Where(kv => kv.Key != "CutName").OrderBy(kv => kv.Key).Select(kv => kv.Key + "=" + kv.Value));
            var sap = rows.Single(r => r["CutName"] == c.Name);
            var mine = rows.Single(r => r["CutName"] == "X" + c.Name);
            Check(Row(sap) == Row(mine), $"{c.Name}: rows [{Row(sap)}] and [{Row(mine)}]");
        }
        var s20 = rows.Single(r => r["CutName"] == "CPM-SC20");
        Check(s20["DesignType"] == "Wall" && s20["DesignAngle"] == "30" && s20["ElemSide"] == "Positive", "CPM-SC20 row: " + string.Join(" ", s20));
        var s4 = rows.Single(r => r["CutName"] == "CPM-SC4");
        Check(s4["DefaultLoc"] == "No" && s4["GlobalX"] == "1" && s4["GlobalZ"] == "3", "CPM-SC4 row: " + string.Join(" ", s4));
        try { e.AddSectionCut(new("CPM-SCX", "CPM-SCG", DefaultLoc: false, A: 10, B: 10)); throw new Exception("two angles taken"); }
        catch (Exception x) when (x.Message.Contains("two axes")) { }
    }

    static void Delete(string p15)
    {
        var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(p15, "P15f", "P15f.sdb")));
        new SdbEdits(m).DeleteSectionCut("CPM-SC13");
        var mine = ProgramModel.Open(ProgramFile.Read(m.Write()));
        var sap = ProgramModel.Open(ProgramFile.Read(Path.Combine(p15, "P15g", "P15g.sdb")));
        string Names(ProgramModel x) => string.Join(",", List(x).Select(c => c.Field("Name")!.Text));
        Check(Names(mine) == Names(sap), $"cuts: writer {Names(mine)}, SAP2000 {Names(sap)}");
        foreach (var c in List(sap))
        {
            var w = List(mine).Single(x => x.Field("Name")!.Text == c.Field("Name")!.Text);
            Check(c.Items![1].Bytes.AsSpan().SequenceEqual(w.Items![1].Bytes) && c.Items[^1].Bytes.AsSpan().SequenceEqual(w.Items[^1].Bytes), c.Field("Name")!.Text + " changed");
        }
    }
}
