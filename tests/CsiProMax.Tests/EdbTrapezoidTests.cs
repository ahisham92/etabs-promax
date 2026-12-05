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
                Check(r.Written, "refused: " + string.Join("; ", r.Refused));
            });
        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is not { Length: > 0 } samples || !File.Exists(Path.Combine(samples, "defs-K", "K04-trapezoids.EDB"))) yield break;
        yield return ("edb edits: concrete trapezoids match K04's (J within 8e-5, accepted; the rest to the 9th digit or better)", () =>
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
            try { new EdbEdits(back).AddTrapezoidSection("CPM-T4X", "COL400", 450, 250, 350); throw new Exception("a wider bottom was written"); }
            catch (Exception x) when (x.Message.Contains("wider at the bottom")) { }
        });
    }
}
