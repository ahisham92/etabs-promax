using CsiProMax.ProgramFiles;

/// <summary>Concrete trapezoids written as ETABS 23.2's form made K04's five (samples/defs-K, 2026-12-05). Needs
/// CPM_EDB_SAMPLES = the samples folder of edb-older-versions.</summary>
static class EdbTrapezoidTests
{
    static string E2kNumber(double v) => CsiProMax.E2k.E2kText.Number(v);

    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    // The 0.6 x 0.4 / 0.3 m trapezoid as ETABS made it in a model in metres (SWEEP10 MZ01, 2026-12-22), by record field.
    static void IsEtabsOwnMetreTrapezoid(string file, string name)
    {
        var s = ProgramModel.Open(file).Section(2).Field("FrameSections")!.Items!.Single(x => x.Field("Name")!.Text == name).Items!;
        foreach (var (field, theirs) in new[] { (12, 0.6), (13, 0.4), (14, 0.15), (15, 0.2), (16, 0.2), (17, 0.3), (18, 0.15), (19, 0.02), (28, 0.014285714285714235), (30, 0.02133306296623083), (33, 0.21), (35, 0.005444689158149861),
            (36, 0.00625714285714286), (37, 0.0021874999999999985), (39, 0.17494446744493586), (40, 0.17849649901973924), (45, 0.031339828277377864), (46, 0.0185) })
            Check(Math.Abs(s[field].Double - theirs) <= 1e-10 * Math.Abs(theirs), $"{name} field {field}: {s[field].Double:R}, ETABS {theirs:R}");
    }

    public static IEnumerable<(string, Action)> All()
    {
        // The torsion constant by ETABS's own mesh (2026-12-17): ETABS 23.2's K04 and K05 (mm) and SAP2000 26.3's sweep
        // (pc-captures/tonight/sweep2, m), as the programs saved them. No file needed, so CI runs it.
        yield return ("edb edits: a trapezoid's torsion constant is ETABS's and SAP2000's own (K04, K05, the SAP2000 sweep)", () =>
        {
            var bad = new List<string>();
            foreach (var (name, d, b, bb, theirs, cut) in new[]
            {
                ("K04 T1", 600.0, 400.0, 300.0, 5444689158.149874, 0), ("K04 T2", 500, 300, 200, 1785901378.5930595, 4), ("K04 T3", 800, 400, 250, 6849448343.623447, 4),
                ("K04 T4", 450, 250, 350, 2369056022.8502903, 4), ("K04 T5", 1000, 600, 300, 21846860948.573994, 0), ("K05 W1", 600, 300, 400, 5444689158.149842, 0),
                ("K05 W2", 500, 200, 300, 1785901378.5930593, 4), ("K05 W3", 800, 250, 400, 6849448343.623448, 4), ("K05 W4", 1000, 300, 600, 21846860948.574017, 0),
                ("K05 W5", 400, 300, 320, 2101310062.7293477, 0), ("K05 W6", 600, 100, 500, 3658139487.2573566, 18),
                ("SAP YT0", 0.4853, 0.3668, 0.3583, 0.004193327304124437, 0), ("SAP YT11", 0.5798, 1.1918, 0.9872, 0.04700719638261921, 0),
                ("SAP YT15", 0.5746, 0.856, 1.1438, 0.04012006093966035, 0), ("SAP YT18", 1.0757, 0.3472, 0.6402, 0.030745638236967705, 0),
                ("SAP YT2", 0.7954, 1.0837, 1.0895, 0.10063283107113731, 0), ("SAP YT22", 0.3374, 0.2011, 0.2961, 0.000940594775776045, 0),
                ("SAP YT27", 0.8218, 0.7592, 0.4803, 0.034752761399841375, 0), ("SAP YT30", 0.6101, 0.9909, 1.0434, 0.0482647965445961, 0),
                ("SAP YT36", 0.6, 0.3, 0.4, 0.005444689158149866, 0), ("SAP YT37", 0.6, 0.3, 0.5, 0.00743411843591297, 0),
                ("SAP YT38", 0.6, 0.3, 0.6000000000000001, 0.009604547080574614, 0), ("SAP YT7", 1.4932, 0.9266, 0.4716, 0.120082241232836, 0),
                // Sides flatter than the mesh's own cells, ETABS's own of 2026-12-31 (T3): their cut corners are split the other way round (found 2027-01-01).
                ("T3 XT9", 200, 1500, 900, 2667930344.1886353, 16), ("T3 XT10", 300, 2000, 1000, 10627825261.75275, 12), ("T3 XT11", 300, 1000, 2500, 11927829236.487595, 12),
                ("T3 XT18", 400, 1200, 200, 7378029925.073338, 30), ("T3 XT36", 300, 1425, 300, 4672399964.099151, 22), ("T3 XT44", 350, 1425, 475, 8858116717.828867, 24),
            })
            {
                var ours = EdbEdits.TrapezoidTorsion(d, b, bb, out var cells, out _);
                if (Math.Abs(ours / theirs - 1) > 1e-13 || cells != cut) bad.Add($"{name}: {ours:R} vs {theirs:R}, {cells} cut corners (expected {cut})");
            }
            Check(bad.Count == 0, string.Join("; ", bad));
        });
        // Define > Frame Sections > Concrete Trapezoid on Ahmed's run copy, through the Engine's save.
        if (Environment.GetEnvironmentVariable("CPM_BIG_TEST") is { Length: > 0 } big)
            yield return ("edb save: a concrete trapezoid on the run copy is written with ETABS's own values (Ahmed 2026-12-22)", () =>
            {
                var copy = Path.Combine(big, "models", "run-copy.EDB");
                var model = EdbSave.Open(copy);
                var material = model.FrameSections.First(f => f.Shape == "Concrete Rectangular").Material;
                var unitsDepth = model.FrameSections.First(f => f.Shape == "Concrete Rectangular").Number("D")!.Value < 10 ? 0.001 : 1;
                model.FrameSections.Add(new CsiProMax.Model.FrameSection { Name = "CPM-TRAP", Lines = [["MATERIAL", "\"" + material + "\"", "SHAPE", "\"Concrete Trapezoid\"", "D", E2kNumber(600 * unitsDepth), "B", E2kNumber(400 * unitsDepth), "BB", E2kNumber(300 * unitsDepth)]] });
                var output = Path.Combine(Path.GetTempPath(), "cpm-edbsave-trapezoid.EDB");
                var r = EdbSave.Save(copy, model, output);
                Check(r.Written, "refused: " + string.Join("; ", r.Refused));
                IsEtabsOwnMetreTrapezoid(output, "CPM-TRAP");
            });
        // define_frame_shape keeps a trapezoid by its table fields t3/t2/t2b (FrameTableShapes); the save turns them into
        // ETABS's own SHAPE "Concrete Trapezoid" D B BB (every-button test 2026-12-06 refused CPM-TRAP).
        if (Environment.GetEnvironmentVariable("CPM_BIG_TEST") is { Length: > 0 } big2)
            yield return ("edb save: a trapezoid by its table fields (define_frame_shape) on the run copy is written", () =>
            {
                var copy = Path.Combine(big2, "models", "run-copy.EDB");
                var model = EdbSave.Open(copy);
                var rect = model.FrameSections.First(f => f.Shape == "Concrete Rectangular");
                var k = rect.Number("D")!.Value < 10 ? 1 : 1000;
                CsiProMax.Model.FrameTableShapes.Set(model, "CPM-TRAP", null, "Concrete Trapezoid", rect.Material,
                    new Dictionary<string, string> { ["t3"] = E2kNumber(0.6 * k), ["t2"] = E2kNumber(0.4 * k), ["t2b"] = E2kNumber(0.3 * k) });
                var output = Path.Combine(Path.GetTempPath(), "cpm-edbsave-trapezoid-rows.EDB");
                var r = EdbSave.Save(copy, model, output);
                Check(r.Written, "refused: " + string.Join("; ", r.Refused));
                IsEtabsOwnMetreTrapezoid(output, "CPM-TRAP");
            });
        // A plan point with nothing on it (the Engine keeps one after join frames or replace floors) is no loss: the save
        // goes ahead and the Engine drops it, as the file has none (every-button test 2026-12-06, POINT 20948/20954).
        if (Environment.GetEnvironmentVariable("CPM_BIG_TEST") is { Length: > 0 } big3)
            yield return ("edb save: a plan point nothing stands on is no loss on the run copy", () =>
            {
                var copy = Path.Combine(big3, "models", "run-copy.EDB");
                var model = EdbSave.Open(copy);
                model.Points.Add(new CsiProMax.Model.PlanPoint { Name = "99991", X = 278.77042, Y = 312.2256 });
                var rect = model.FrameSections.First(f => f.Shape == "Concrete Rectangular");
                var k = rect.Number("D")!.Value < 10 ? 1 : 1000;
                CsiProMax.Model.FrameTableShapes.Set(model, "CPM-TRAP", null, "Concrete Trapezoid", rect.Material,
                    new Dictionary<string, string> { ["t3"] = E2kNumber(0.6 * k), ["t2"] = E2kNumber(0.4 * k), ["t2b"] = E2kNumber(0.3 * k) });
                var r = EdbSave.Save(copy, model, Path.Combine(Path.GetTempPath(), "cpm-edbsave-lone-point.EDB"));
                Check(r.Written, "refused: " + string.Join("; ", r.Refused));
                Check(model.Points.All(p => p.Name != "99991"), "the Engine still holds the lone plan point");
            });
        // A slab property the file has given another thickness (define_shell_section with "was", every-button test
        // 2026-12-06: CPM-S170 0.18 -> 0.19 read back as 0.18).
        if (Environment.GetEnvironmentVariable("CPM_BIG_TEST") is { Length: > 0 } big4)
            yield return ("edb save: a slab property's thickness changed on the run copy is written", () =>
            {
                var copy = Path.Combine(big4, "models", "run-copy.EDB");
                var model = EdbSave.Open(copy);
                var slab = model.ShellSections.First(x => x.Get("PROPTYPE") == "Slab" && x.Get("SLABTYPE") == "Slab" && x.Number("SLABTHICKNESS") is > 0);
                var t = slab.Number("SLABTHICKNESS")!.Value * 1.05;
                foreach (var l in slab.Lines) { var i = l.IndexOf("SLABTHICKNESS"); if (i >= 0) l[i + 1] = E2kNumber(t); }
                var r = EdbSave.Save(copy, model, Path.Combine(Path.GetTempPath(), "cpm-edbsave-slab-thickness.EDB"));
                Check(r.Written, "refused: " + string.Join("; ", r.Refused));
                var back = EdbSave.Open(Path.Combine(Path.GetTempPath(), "cpm-edbsave-slab-thickness.EDB"));
                Check(Math.Abs(back.ShellSections.First(x => x.Name == slab.Name).Number("SLABTHICKNESS")!.Value - t) < 1e-9 * t, "the thickness did not read back");
            });
        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is not { Length: > 0 } samples || !File.Exists(Path.Combine(samples, "defs-K", "K04-trapezoids.EDB"))) yield break;
        yield return ("edb edits: concrete trapezoids match K04's and K05's (every value ETABS's own to the 9th digit or better)", () =>
        {
            var file = Path.Combine(samples, "defs-K", "K04-trapezoids.EDB");
            var m = ProgramModel.Open(file);
            var e = new EdbEdits(m);
            var shapes = new[] { ("CPM-T1", 600.0, 400.0, 300.0), ("CPM-T2", 500.0, 300.0, 200.0), ("CPM-T3", 800.0, 400.0, 250.0), ("CPM-T5", 1000.0, 600.0, 300.0) };
            foreach (var (n, d, b, bb) in shapes) e.AddTrapezoidSection(n + "X", "COL400", d, b, bb, 0.001);
            var back = ProgramModel.Open(ProgramFile.Read(m.Write()));
            var secs = back.Section(2).Field("FrameSections")!.Items!;
            var bad = new List<string>();
            foreach (var (n, _, _, _) in shapes)
            {
                var theirs = secs.First(x => x.Field("Name")!.Text == n).Items!;
                var ours = secs.First(x => x.Field("Name")!.Text == n + "X").Items!;
                foreach (var (field, tol) in new[] { (8, 0.0), (12, 0), (13, 0), (14, 0), (15, 0), (16, 0), (17, 0), (18, 0), (19, 0), (28, 1e-9), (33, 1e-12), (35, 5e-14), (36, 1e-12), (37, 1e-12), (39, 1e-12), (40, 1e-12), (41, 1e-12), (42, 1e-12),
                    (43, 1e-12), (45, 1e-8), (46, 1e-12), (47, 1e-12), (48, 1e-12), (50, 1e-12), (51, 1e-12), (52, 1e-15), (62, 0), (88, 0), (90, 0), (93, 0) })
                {
                    var (a, x) = (ours[field], theirs[field]);
                    double va = a.Kind == RecordLayouts.Kind.Double ? a.Double : a.Number, vx = x.Kind == RecordLayouts.Kind.Double ? x.Double : x.Number;
                    if (Math.Abs(va - vx) > tol * Math.Max(1, Math.Abs(vx))) bad.Add($"{n} field {field}: {va:R} vs {vx:R}");
                }
                if (Math.Abs(ours[30].Double - theirs[30].Double) > 1e-9) bad.Add($"{n} PNA {ours[30].Double} vs {theirs[30].Double}");
                var (pb, tb) = (ours[91].Items!, theirs[91].Items!);
                if (pb.Count != tb.Count) bad.Add($"{n} bars {pb.Count} vs {tb.Count}");
                else for (var k = 0; k < pb.Count; k++)
                    foreach (var f in new[] { "X", "Y" })
                        if (Math.Abs(pb[k].Field(f)!.Double - tb[k].Field(f)!.Double) > 1e-9) bad.Add($"{n} bar {k} {f}: {pb[k].Field(f)!.Double:R} vs {tb[k].Field(f)!.Double:R}");
                var (pp, tp) = (ours[89].Items![0].Field("Points")!.Items!, theirs[89].Items![0].Field("Points")!.Items!);
                for (var k = 0; k < 4; k++)
                    foreach (var f in new[] { "X", "Y" })
                        if (pp[k].Field(f)!.Double != tp[k].Field(f)!.Double) bad.Add($"{n} corner {k} {f}");
            }
            Check(bad.Count == 0, string.Join("; ", bad.Take(12)));
            var text = EdbModel.Read(ProgramFile.Read(file));
            var t1 = text.FrameSections.First(f => f.Name == "CPM-T1");
            Check(t1.Shape == "Concrete Trapezoid" && t1.Number("BB") == 300 && t1.Number("B") == 400, "read: " + t1.Shape);
            // Wider at the bottom (K05, 2026-12-05): As3 too since 2026-12-22 (OutlineShearArea). W5 and W6 stay refused by name.
            var k05 = Path.Combine(samples, "defs-K", "K05-trapezoids-bottom.EDB");
            if (File.Exists(k05))
            {
                var mb = ProgramModel.Open(k05);
                var eb = new EdbEdits(mb);
                var wide = new[] { ("CPM-W1", 600.0, 300.0, 400.0), ("CPM-W2", 500.0, 200.0, 300.0), ("CPM-W3", 800.0, 250.0, 400.0), ("CPM-W4", 1000.0, 300.0, 600.0) };
                foreach (var (n, d, b, bb) in wide) eb.AddTrapezoidSection(n + "X", "COL400", d, b, bb, 0.001);
                var wb = ProgramModel.Open(ProgramFile.Read(mb.Write())).Section(2).Field("FrameSections")!.Items!;
                var off = new List<string>();
                foreach (var (n, _, _, _) in wide)
                {
                    var (theirs, ours) = (wb.First(x => x.Field("Name")!.Text == n).Items!, wb.First(x => x.Field("Name")!.Text == n + "X").Items!);
                    foreach (var (field, tol) in new[] { (17, 0.0), (28, 1e-9), (33, 1e-12), (35, 5e-14), (36, 1e-12), (37, 1e-12), (39, 1e-12), (30, 1e-9), (40, 1e-12), (41, 1e-12), (42, 1e-12), (45, 1e-8), (46, 1e-12) })
                        if (Math.Abs(ours[field].Double - theirs[field].Double) > tol * Math.Max(1, Math.Abs(theirs[field].Double))) off.Add($"{n} field {field}: {ours[field].Double:R} vs {theirs[field].Double:R}");
                    var (pb, tb) = (ours[91].Items!, theirs[91].Items!);
                    for (var k = 0; k < Math.Min(pb.Count, tb.Count); k++)
                        foreach (var f in new[] { "X", "Y" })
                            if (Math.Abs(pb[k].Field(f)!.Double - tb[k].Field(f)!.Double) > 1e-9) off.Add($"{n} bar {k} {f}");
                    if (pb.Count != tb.Count) off.Add($"{n} bars {pb.Count} vs {tb.Count}");
                }
                Check(off.Count == 0, string.Join("; ", off.Take(12)));
            }
        });
    }
}
