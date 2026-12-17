using CsiProMax.ProgramFiles;

/// <summary>Cable segments, added weight and projected load as SAP2000 26.3 saved them (pc-captures/sap-forms/P22, 2026-12-17,
/// script pc-captures/tonight/sap2000/P22.cs): P22e is P15h with CPM-CAB1..4 given 2, 3, 8 and 4 segments (sag 0.1, CAB4 0.3),
/// P22f is P15h with added weight 0.05 / 0.3 (CAB1, CAB2) and projected load 0.05 / 0.3 (CAB3, CAB4), all maximum sag 0.1.
/// SAP2000's own catenary is an iterate (P22e's CAB2 differs from CAB1 by 1e-10 for the same shape), so the writer's
/// tensions, lengths and curve points are checked within 1e-7 relative and 1e-6 m; the segments, type, sag, added weight
/// and projected load exactly. CPM_SAP_P22 = the P22 folder, CPM_SAP_P15 the P15 folder.</summary>
static class SdbP22CableTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_P22") is not { Length: > 0 } p22 || !File.Exists(Path.Combine(p22, "P22f", "P22f.sdb"))) yield break;
        if (Environment.GetEnvironmentVariable("CPM_SAP_P15") is not { Length: > 0 } p15 || !File.Exists(Path.Combine(p15, "P15h", "P15h.sdb"))) yield break;
        yield return ("sdb cables: segments (P22e) and added weight (P22f) set on P15h's cables are SAP2000's shape (CPM_SAP_P22, CPM_SAP_P15)", () => Cables(p15, p22));
    }

    static Value Cable(ProgramModel m, string name) => m.Section(1).Field("Frames")!.Items!.First(f => f.Field("Name")?.Text == name);

    static void Cables(string p15, string p22)
    {
        var sets = new (string Stage, (string Cable, int Segs, double Sag, double Added, double Proj)[] Changes)[]
        {
            ("P22e", [("CPM-CAB1", 2, 0.1, 0, 0), ("CPM-CAB2", 3, 0.1, 0, 0), ("CPM-CAB3", 8, 0.1, 0, 0), ("CPM-CAB4", 4, 0.3, 0, 0)]),
            ("P22f", [("CPM-CAB1", 1, 0.1, 0.05, 0), ("CPM-CAB2", 1, 0.1, 0.3, 0)]),
        };
        foreach (var (stage, changes) in sets)
        {
            var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(p15, "P15h", "P15h.sdb")));
            var e = new SdbEdits(m);
            foreach (var (cable, segs, sag, added, proj) in changes) e.SetCableShape(cable, "Maximum Vertical Sag", sag, segs, added, proj);
            if (stage == "P22f")
                try { e.SetCableShape("CPM-CAB3", "Maximum Vertical Sag", 0.1, 1, 0, 0.05); throw new Exception("a projected load was not refused"); }
                catch (Exception x) when (x.Message.Contains("projected load: SAP2000")) { }
            var mine = ProgramModel.Open(ProgramFile.Read(m.Write()));
            var sap = ProgramModel.Open(ProgramFile.Read(Path.Combine(p22, stage, stage + ".sdb")));
            foreach (var (cable, _, _, _, proj) in changes)
            {
                var (a, b) = (Cable(mine, cable).Items!, Cable(sap, cable).Items!);
                var (da, db) = (a[48].Items!, b[48].Items!);
                if (da[0].Number != db[0].Number || da[2].Number != db[2].Number || da[6].Double != db[6].Double) throw new Exception($"{stage} {cable}: segments/type/sag {da[0].Number}/{da[2].Number}/{da[6].Double}, SAP2000 {db[0].Number}/{db[2].Number}/{db[6].Double}");
                for (var k = 3; k <= 7; k++) Near($"{stage} {cable} cable data {k}", da[k].Double, db[k].Double, 1e-7);
                var (ta, tb) = (a[49].Bytes, b[49].Bytes);
                if (!ta.AsSpan(0, 16).SequenceEqual(tb.AsSpan(0, 16))) throw new Exception($"{stage} {cable}: added weight / projected load bytes differ");
                Near($"{stage} {cable} L0", BitConverter.ToDouble(ta, ta.Length - 16), BitConverter.ToDouble(tb, tb.Length - 16), 1e-7);
                Near($"{stage} {cable} curve length", a[18].Double, b[18].Double, 1e-7);
                var (ca, cb) = (a[44].Items!, b[44].Items!);
                for (var k = 0; k < ca.Count; k++)
                    for (var d = 0; d < 3; d++)
                        if (Math.Abs(ca[k].Items![d].Double - cb[k].Items![d].Double) > 1e-6) throw new Exception($"{stage} {cable} curve point {k}: {ca[k].Items![d].Double}, SAP2000 {cb[k].Items![d].Double}");
                for (var k = 0; k < a[45].Items!.Count; k++) Near($"{stage} {cable} piece {k}", a[45].Items![k].Double, b[45].Items![k].Double, 1e-7);
            }
        }
    }

    static void Near(string what, double a, double b, double rel)
    {
        if (Math.Abs(a - b) > rel * Math.Max(1e-12, Math.Abs(b))) throw new Exception($"{what}: {a:R}, SAP2000 {b:R}");
    }
}
