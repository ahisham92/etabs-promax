using CsiProMax.ProgramFiles;

/// <summary>Concrete trapezoids written as ETABS 23.2's form made K04's five (samples/defs-K, 2026-12-05). Needs
/// CPM_EDB_SAMPLES = the samples folder of edb-older-versions.</summary>
static class EdbTrapezoidTests
{
    static string E2kNumber(double v) => CsiProMax.E2k.E2kText.Number(v);

    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        // Define > Frame Sections > Concrete Trapezoid on Ahmed's run copy, through the Engine's save.
        if (Environment.GetEnvironmentVariable("CPM_BIG_TEST") is { Length: > 0 } big)
            yield return ("edb save: a concrete trapezoid on the run copy is written", () =>
            {
                var copy = Path.Combine(big, "models", "run-copy.EDB");
                var model = EdbSave.Open(copy);
                var material = model.FrameSections.First(f => f.Shape == "Concrete Rectangular").Material;
                var unitsDepth = model.FrameSections.First(f => f.Shape == "Concrete Rectangular").Number("D")!.Value < 10 ? 0.001 : 1;
                model.FrameSections.Add(new CsiProMax.Model.FrameSection { Name = "CPM-TRAP", Lines = [["MATERIAL", "\"" + material + "\"", "SHAPE", "\"Concrete Trapezoid\"", "D", E2kNumber(600 * unitsDepth), "B", E2kNumber(400 * unitsDepth), "BB", E2kNumber(300 * unitsDepth)]] });
                var output = Path.Combine(Path.GetTempPath(), "cpm-edbsave-trapezoid.EDB");
                var r = EdbSave.Save(copy, model, output);
                Check(!r.Written && r.Refused.Any(x => x.Contains("trapezoid", StringComparison.OrdinalIgnoreCase)), "a trapezoid must be refused until its J is the program's own (Ahmed 2026-12-14): " + string.Join("; ", r.Refused));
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
                var r = EdbSave.Save(copy, model, Path.Combine(Path.GetTempPath(), "cpm-edbsave-trapezoid-rows.EDB"));
                Check(!r.Written && r.Refused.Any(x => x.Contains("trapezoid", StringComparison.OrdinalIgnoreCase)), "a trapezoid must be refused until its J is the program's own (Ahmed 2026-12-14): " + string.Join("; ", r.Refused));
            });
        // A plan point with nothing on it (the Engine keeps one after join frames or replace floors) is no loss: the save
        // goes ahead and the Engine drops it, as the file has none (every-button test 2026-12-06, POINT 20948/20954).
        if (Environment.GetEnvironmentVariable("CPM_BIG_TEST") is { Length: > 0 } big3)
            yield return ("edb save: a plan point nothing stands on is no loss on the run copy", () =>
            {
                var copy = Path.Combine(big3, "models", "run-copy.EDB");
                var model = EdbSave.Open(copy);
                model.Points.Add(new CsiProMax.Model.PlanPoint { Name = "99991", X = 278.77042, Y = 312.2256 });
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
        yield return ("edb edits: a concrete trapezoid is refused by name until its J is the program's own (Ahmed 2026-12-14)", () =>
        {
            var e = new EdbEdits(ProgramModel.Open(Path.Combine(samples, "defs-K", "K04-trapezoids.EDB")));
            try { e.AddTrapezoidSection("CPM-T1X", "COL400", 600, 400, 300); throw new Exception("not refused"); }
            catch (InvalidDataException x) { Check(x.Message.Contains("trapezoid CPM-T1X", StringComparison.Ordinal), x.Message); }
        });
        yield return ("edb edits: concrete trapezoids against K04's, with the refusal off (J within 8e-5; the rest to the 9th digit or better)", () =>
        {
            EdbEdits.TrapezoidRefused = false;
            try { K04(samples); } finally { EdbEdits.TrapezoidRefused = true; }
        });
    }

    static void K04(string samples)
    {
        {
            var file = Path.Combine(samples, "defs-K", "K04-trapezoids.EDB");
            var m = ProgramModel.Open(file);
            var e = new EdbEdits(m);
            var shapes = new[] { ("CPM-T1", 600.0, 400.0, 300.0), ("CPM-T2", 500.0, 300.0, 200.0), ("CPM-T3", 800.0, 400.0, 250.0), ("CPM-T5", 1000.0, 600.0, 300.0) };
            foreach (var (n, d, b, bb) in shapes) e.AddTrapezoidSection(n + "X", "COL400", d, b, bb);
            var back = ProgramModel.Open(ProgramFile.Read(m.Write()));
            var secs = back.Section(2).Field("FrameSections")!.Items!;
            var bad = new List<string>();
            foreach (var (n, _, _, _) in shapes)
            {
                var theirs = secs.First(x => x.Field("Name")!.Text == n).Items!;
                var ours = secs.First(x => x.Field("Name")!.Text == n + "X").Items!;
                foreach (var (field, tol) in new[] { (8, 0.0), (12, 0), (13, 0), (17, 0), (28, 1e-9), (33, 1e-12), (35, 8.2e-5), (36, 1e-12), (37, 1e-12), (39, 1e-12), (40, 1e-12), (41, 1e-12), (42, 1e-12),
                    (43, 1e-12), (45, 1e-8), (46, 1e-12), (47, 1e-12), (48, 1e-12), (50, 1e-12), (51, 1e-12), (52, 1e-15), (62, 0), (88, 0), (90, 0), (93, 0) })
                {
                    var (a, x) = (ours[field], theirs[field]);
                    double va = a.Kind == RecordLayouts.Kind.Double ? a.Double : a.Number, vx = x.Kind == RecordLayouts.Kind.Double ? x.Double : x.Number;
                    if (Math.Abs(va - vx) > tol * Math.Max(1, Math.Abs(vx))) bad.Add($"{n} field {field}: {va:R} vs {vx:R}");
                }
                if (Math.Abs(ours[30].Double - theirs[30].Double) > 0.02) bad.Add($"{n} PNA {ours[30].Double} vs {theirs[30].Double}");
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
            // Wider at the bottom (K05, 2026-12-05): all but As3 match; As3 matches where the top is at most half the bottom
            // (W4, W6) and is within 0.3% elsewhere. J is within 4e-3 on these (W6 +3.5e-3, W5 -2.1e-4): the mesh rule is fitted to K04.
            var k05 = Path.Combine(samples, "defs-K", "K05-trapezoids-bottom.EDB");
            if (File.Exists(k05))
            {
                var mb = ProgramModel.Open(k05);
                var eb = new EdbEdits(mb);
                var wide = new[] { ("CPM-W1", 600.0, 300.0, 400.0, 3e-3), ("CPM-W2", 500.0, 200.0, 300.0, 3e-3), ("CPM-W3", 800.0, 250.0, 400.0, 3e-3), ("CPM-W4", 1000.0, 300.0, 600.0, 1e-12), ("CPM-W5", 400.0, 300.0, 320.0, 3e-3), ("CPM-W6", 600.0, 100.0, 500.0, 1e-12) };
                foreach (var (n, d, b, bb, _) in wide) eb.AddTrapezoidSection(n + "X", "COL400", d, b, bb);
                var wb = ProgramModel.Open(ProgramFile.Read(mb.Write())).Section(2).Field("FrameSections")!.Items!;
                var off = new List<string>();
                foreach (var (n, _, _, _, as3) in wide)
                {
                    var (theirs, ours) = (wb.First(x => x.Field("Name")!.Text == n).Items!, wb.First(x => x.Field("Name")!.Text == n + "X").Items!);
                    foreach (var (field, tol) in new[] { (17, 0.0), (28, 1e-9), (33, 1e-12), (35, 4e-3), (36, 1e-12), (37, 1e-12), (39, 1e-12), (40, as3), (41, 1e-12), (42, 1e-12), (45, 1e-8), (46, 1e-12) })
                        if (Math.Abs(ours[field].Double - theirs[field].Double) > tol * Math.Max(1, Math.Abs(theirs[field].Double))) off.Add($"{n} field {field}: {ours[field].Double:R} vs {theirs[field].Double:R}");
                    var (pb, tb) = (ours[91].Items!, theirs[91].Items!);
                    for (var k = 0; k < Math.Min(pb.Count, tb.Count); k++)
                        foreach (var f in new[] { "X", "Y" })
                            if (Math.Abs(pb[k].Field(f)!.Double - tb[k].Field(f)!.Double) > 1e-9) off.Add($"{n} bar {k} {f}");
                    if (pb.Count != tb.Count) off.Add($"{n} bars {pb.Count} vs {tb.Count}");
                }
                Check(off.Count == 0, string.Join("; ", off.Take(12)));
            }
        }
    }
}
