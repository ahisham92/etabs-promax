using CsiProMax.ProgramFiles;

/// <summary>A SAP2000 steel I with a fillet radius (P22g, 2026-12-17): the outline values the writer learnt are SAP2000
/// 26.3's own on all 14 sections; the shear areas are the shear-flow integral, within the gap named.</summary>
static class SdbFilletITests
{
    // d, b, tf, tw, r, then SAP2000's Area, J, I33, I22, S33, S22, Z33, Z22, R33, R22, Cw (P22g.$2k, CPM-FF1, FF2, FR1-9, FW1-3).
    static readonly double[][] P22g =
    [
        [0.4, 0.2, 0.01, 0.01, 0.015, 0.008025000000000006, 2.633333333333334E-07, 0.000205674856860503, 1.3384169152323963E-05, 0.0010283742843025154, 0.00013384169152323963, 0.0011829264428414863, 0.0002114485571585154, 0.16009142904102988, 0.04083882025922123, 5.070000000000002E-07],
        [0.4, 0.2, 0.025, 0.01, 0.015, 0.013725000000000011, 2.208333333333334E-06, 0.00039442018857525874, 3.338166915232388E-05, 0.001972100942876294, 0.0003338166915232387, 0.002219801442841486, 0.0005106985571585148, 0.1695209555153966, 0.0493171359854631, 1.1718750000000003E-06],
        [0.4, 0.2, 0.016, 0.01, 0.002, 0.010084000000000008, 6.741333333333334E-07, 0.00027773086729191495, 2.136412119912854E-05, 0.0013886543364595746, 0.0002136412119912854, 0.0015680940478645141, 0.0003292219521354869, 0.165957031021794, 0.04602842325816448, 7.864320000000002E-07],
        [0.4, 0.2, 0.016, 0.01, 0.005, 0.01010500000000001, 6.741333333333334E-07, 0.00027843140075898464, 2.136499555920374E-05, 0.0013921570037949238, 0.00021364995559203747, 0.0015719294978830186, 0.0003293555021169822, 0.16599344840775584, 0.0459815116334097, 7.864320000000002E-07],
        [0.4, 0.2, 0.016, 0.01, 0.008, 0.010144000000000005, 6.741333333333334E-07, 0.0002797173968150724, 2.136727887676993E-05, 0.0013985869840753625, 0.0002136727887676992, 0.0015790110633288434, 0.00032964493667115874, 0.1660562088948403, 0.045895487668452875, 7.864320000000002E-07],
        [0.4, 0.2, 0.016, 0.01, 0.01, 0.010180000000000007, 6.741333333333334E-07, 0.0002808930103761461, 2.1369988777899556E-05, 0.0014044650518807312, 0.0002136998877789955, 0.0015855159830641438, 0.0003299440169358567, 0.16611030561718432, 0.04581716974034594, 7.864320000000002E-07],
        [0.4, 0.2, 0.016, 0.01, 0.012, 0.010224000000000006, 6.741333333333334E-07, 0.0002823184270490922, 2.1373991007322198E-05, 0.001411592135245461, 0.00021373991007322198, 0.0015934343387348415, 0.00033034166126516036, 0.16617251481540357, 0.045722755007133055, 7.864320000000002E-07],
        [0.4, 0.2, 0.016, 0.01, 0.015, 0.010305000000000007, 6.741333333333334E-07, 0.0002849159995464057, 2.138316915232395E-05, 0.0014245799977320288, 0.00021383169152323954, 0.0016079364428414867, 0.00033114855715851515, 0.16627785785033444, 0.04555248121256887, 7.864320000000002E-07],
        [0.4, 0.2, 0.016, 0.01, 0.02, 0.010455413016431719, 6.741333333333334E-07, 0.0002896697437338399, 2.1405649516705017E-05, 0.0014483487186691998, 0.00021405649516705017, 0.0016346670438547417, 0.0003328460162508535, 0.1664489159117825, 0.04524739787589071, 7.864320000000002E-07],
        [0.4, 0.2, 0.016, 0.01, 0.025, 0.010666582838174557, 6.741333333333334E-07, 0.0002962196576306237, 2.144879711235277E-05, 0.0014810982881531185, 0.0002144879711235277, 0.0016718362594727622, 0.0003355878969422292, 0.1666457654772112, 0.04484239659429714, 7.864320000000002E-07],
        [0.4, 0.2, 0.016, 0.01, 0.03, 0.010898847050625477, 6.741333333333334E-07, 0.00030329572886123827, 2.1509868382493233E-05, 0.001516478644306193, 0.00021509868382493233, 0.0017123434285030118, 0.00033897866406520444, 0.16681798393053526, 0.04442511876583354, 7.864320000000002E-07],
        [0.4, 0.2, 0.016, 0.006, 0.015, 0.00883300000000001, 5.737813333333335E-07, 0.0002683039888797389, 2.1352232257023274E-05, 0.0013415199443986942, 0.00021352232257023285, 0.001472512442841486, 0.0003248105571585153, 0.1742847747517303, 0.04916630004618326, 7.864320000000002E-07],
        [0.4, 0.2, 0.016, 0.014, 0.015, 0.011777000000000011, 8.973653333333334E-07, 0.00030152801021307254, 2.1445346047624673E-05, 0.0015076400510653629, 0.00021445346047624673, 0.0017433604428414861, 0.00034043055715851525, 0.16000976720768392, 0.04267260854119418, 7.864320000000002E-07],
        [0.4, 0.2, 0.016, 0.02, 0.015, 0.013985000000000004, 1.5701333333333336E-06, 0.00032644602621307206, 2.162294639057591E-05, 0.0016322301310653605, 0.0002162294639057592, 0.0019464964428414855, 0.0003598735571585151, 0.15278279749866305, 0.03932114905494872, 7.864320000000002E-07],
    ];

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("sdb fillet I: area, I, S, Z, r, J and Cw are SAP2000 26.3's own on the 14 sections of P22g", () =>
        {
            string[] keys = ["Area", "J", "I33", "I22", "S33Top", "S22Left", "Z33", "Z22", "R33", "R22", "Cw"];
            foreach (var p in P22g)
            {
                var f = SdbSave.SapFilletIValues(p[0], p[1], p[2], p[3], p[4]) ?? throw new Exception($"r {p[4]}: no values");
                for (var k = 0; k < keys.Length; k++)
                    if (Math.Abs(f[keys[k]] / p[5 + k] - 1) > 1e-12) throw new Exception($"tf {p[2]} tw {p[3]} r {p[4]}: {keys[k]} {f[keys[k]]:R}, SAP2000 {p[5 + k]:R}");
            }
            if (SdbSave.SapFilletChords(0.02) != 4 || SdbSave.SapFilletChords(0.03) != 5 || SdbSave.SapFilletChords(0.002) != 3 || SdbSave.SapFilletChords(0.05) != 6) throw new Exception("chord count");
            // Every step of SAP2000 26.3's own in a foot and an inch model (NPQ14 K2 and K3, 2026-12-31): the last fillet of each count and the first of the next, in mm.
            foreach (var unit in new[] { 1 / 0.3048, 1 / 0.0254 })
            {
                using var units = new SdbSave.FilletUnits(unit);
                foreach (var (mm, n) in new[] { (5.0, 3), (23, 3), (23.5, 4), (31, 4), (31.5, 5), (38.5, 5), (39, 6), (45, 6) })
                    if (SdbSave.SapFilletChords(mm / 1000 * unit) is var had && had != n) throw new Exception($"{mm} mm, {unit:G4} units in a metre: {had} chords, SAP2000 {n}");
            }
        });
        yield return ("sdb fillet I: its shear areas are SAP2000's within 0.07%, and within 1.2% where it is named not proven, on all 14 of P22g", () =>
        {
            // SAP2000's AS2 and AS3 (P22g.$2k), in the order of P22g above.
            double[][] shear =
            [
                [0.0038696018058323157, 0.0040452660485121], [0.0040806933344189064, 0.009630046487980366], [0.003938994045003794, 0.006105868666735587],
                [0.003952093644428754, 0.006112780338014002], [0.003955507387983417, 0.006143484106337779], [0.0039553068647707156, 0.006176915326033736],
                [0.003923538862603605, 0.006222272797679716], [0.003988034164682307, 0.006308168903118571], [0.004038170182773882, 0.006473113367446217],
                [0.0040626331650111605, 0.006705604989884399], [0.004048784546588609, 0.006963483143880515], [0.002436926719199759, 0.005969598713789942],
                [0.005504393952787989, 0.006506777890405338], [0.007795414711149466, 0.007096745860187983],
            ];
            for (var i = 0; i < P22g.Length; i++)
            {
                var p = P22g[i];
                var row = new Dictionary<string, string> { ["t3"] = $"{p[0]:R}", ["t2"] = $"{p[1]:R}", ["tf"] = $"{p[2]:R}", ["tw"] = $"{p[3]:R}", ["FilletRadius"] = $"{p[4]:R}" };
                var f = SdbSave.ShapedFields(1, row) ?? throw new Exception($"r {p[4]}: a fillet I was refused");
                if (f["18"] != p[4] || f["Area"] != SdbSave.SapFilletIValues(p[0], p[1], p[2], p[3], p[4])!["Area"]) throw new Exception($"r {p[4]}: fillet field 18 or area");
                var near = SdbSave.ShapeUnproven("I/Wide Flange", row) is null ? 0.0007 : 0.012;
                if (Math.Abs(f["As2"] / shear[i][0] - 1) > near || Math.Abs(f["As3"] / shear[i][1] - 1) > 0.0007)
                    throw new Exception($"tf {p[2]} tw {p[3]} r {p[4]}: As2 {f["As2"]:R} (SAP2000 {shear[i][0]:R}), As3 {f["As3"]:R} (SAP2000 {shear[i][1]:R}) past the named gap");
            }
            // Fillets that do not fit between the flanges are refused.
            if (SdbSave.ShapedFields(1, new() { ["t3"] = "0.1", ["t2"] = "0.2", ["tf"] = "0.016", ["tw"] = "0.01", ["FilletRadius"] = "0.04" }) is not null) throw new Exception("a fillet that does not fit was given fields");
        });
        if (Environment.GetEnvironmentVariable("CPM_SAP_P22") is { Length: > 0 } p22 && File.Exists(Path.Combine(p22, "P22g", "P22g.sdb")))
            yield return ("sdb fillet I: CPM-FR6 written on P22g is SAP2000's record but the GUID and the shear areas (CPM_SAP_P22)", () => Record(p22));
        yield return ("viewer: SAP2000's Section Designer I has no Fillet Radius (P22h), ETABS's keeps it", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            if (!html.Contains("program === \"sap2000\" ? [] : [num(\"Fillet Radius\", \"FR\")]")) throw new Exception("the SD I's Fillet Radius row is shown on SAP2000");
        });
    }

    static void Record(string p22)
    {
        var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(p22, "P22g", "P22g.sdb")));
        var list = m.Section(1).Field("FrameSections")!;
        var sap = list.Items!.First(s => s.Field("Name")!.Text == "CPM-FR6");
        list.Items!.Remove(sap);
        var f = SdbSave.ShapedFields(1, new() { ["t3"] = "0.4", ["t2"] = "0.2", ["tf"] = "0.016", ["tw"] = "0.01", ["FilletRadius"] = "0.015" })!;
        new SdbEdits(m).AddShapedSection("CPM-FR6", "CPM-FR5", 1, f);
        var mine = list.Items!.First(s => s.Field("Name")!.Text == "CPM-FR6");
        var (a, b) = (mine.Items!, sap.Items!);
        for (var i = 11; i < Math.Min(a.Count, b.Count); i++)
        {
            if (a[i].Kind != RecordLayouts.Kind.Double || i is 22 or 23 or 31 or 32 or 47 or 54) continue; // SAP2000's rounding noise (22, 23, 47, 54) 
            if (a[i].Double != b[i].Double && Math.Abs(a[i].Double / b[i].Double - 1) > 1e-12) throw new Exception($"field {i}: writer {a[i].Double:R}, SAP2000 {b[i].Double:R}");
        }
    }
}
