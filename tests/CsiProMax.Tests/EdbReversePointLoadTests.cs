using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Reverse Frame Connectivity on a beam with a point force along it (every-option rerun on the run copy: reverse_frames
/// refused "has a load at a place along it", now named by its type). ETABS 23.2 keeps the point force's record as it was (W16a and W16 of
/// FINALSAVES2, 2026-12-17: B1@Story2's Dead point force read back at relative 0.25 / 1.5 m after the reverse), so the
/// Engine keeps it too, in ETABS only; other loads along a beam stay refused, as no save shows them.
/// </summary>
static class EdbReversePointLoadTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static StructuralModel Beam(string type)
    {
        var m = new StructuralModel();
        m.Lines.Add(new LineObject { Label = "B1", Kind = LineKind.Beam, PointI = "1", PointJ = "2" });
        m.LineAssigns.Add(new LineAssign { Label = "B1", Story = "Story2", Section = "BM300x500" });
        m.LineLoads.Add(new LineLoad { Object = "B1", Story = "Story2", Tokens = CsiProMax.E2k.E2kText.Tokenize($"TYPE \"{type}\" DIR \"GRAV\" LC \"Dead\" FVAL 10 RDIST 0.25") });
        return m;
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edb reverse point load: a point force stays as it was when ETABS reverses, as do the other loads along it, in SAFE too; in SAP2000 they stay where they stand", () =>
        {
            var m = Beam("POINTF");
            var tokens = string.Join(" ", m.LineLoads[0].Tokens);
            ModelOps.Reverse(m, new ModelOps.Obj(true, "B1", "Story2"), pointForcesStay: true);
            Check(m.Line("B1") is { PointI: "2", PointJ: "1" }, "not reversed");
            Check(string.Join(" ", m.LineLoads.Single().Tokens) == tokens && m.LineLoads[0].Object == "B1", "the point force changed: " + string.Join(" ", m.LineLoads[0].Tokens));
            // Every load of an ETABS frame stays at its relative distance since REV1 of refused-5 (2027-01-01); SAFE follows that until its own save says otherwise.
            foreach (var program in new[] { "", ProgramOptions.Safe })
            foreach (var type in new[] { "POINTF", "POINTM", "TRAPF" })
            {
                var own = Beam(type); own.Target = program; var held = string.Join(" ", own.LineLoads.Single().Tokens);
                ModelOps.Reverse(own, new ModelOps.Obj(true, "B1", "Story2"));
                Check(string.Join(" ", own.LineLoads.Single().Tokens) == held && own.LineLoads[0].Object == own.Lines.Single().Label && own.Lines[0] is { PointI: "2", PointJ: "1" }, $"{program} {type} changed");
            }
            // SAP2000's own Reverse Connectivity counts the distance from the new I end (R1, 2027-01-01).
            foreach (var type in new[] { "POINTF", "POINTM" })
            {
                var own = Beam(type); own.Target = ProgramOptions.Sap2000;
                ModelOps.Reverse(own, new ModelOps.Obj(true, "B1", "Story2"));
                Check(CsiProMax.E2k.E2kText.Value(own.LineLoads.Single().Tokens, "RDIST") == "0.75" && own.Lines[0] is { PointI: "2", PointJ: "1" }, $"SAP2000 {type}: " + string.Join(" ", own.LineLoads[0].Tokens));
            }
        });

        var folder = "/mnt/project-files/pc-captures/tonight/results/FINALSAVES2";
        var (before, after) = (Path.Combine(folder, "W16a", "W16a.EDB"), Path.Combine(folder, "W16", "W16.EDB"));
        yield return ("edb reverse point load: B1@Story2 with its point force reversed record for record as ETABS saved W16", () =>
        {
            if (!File.Exists(before) || !File.Exists(after)) return;
            var model = EdbSave.Open(before);
            var made = ModelOps.Reverse(model, new ModelOps.Obj(true, "B1", "Story2"), pointForcesStay: true);
            var output = Path.Combine(Path.GetTempPath(), "cpm-w16-reverse.EDB");
            var r = EdbSave.Save(before, model, output);
            Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
            var back = EdbSave.Open(output);
            Check(back.LineLoads.Single(l => l.Object == made.Label && l.Story == "Story2") is { } load && CsiProMax.E2k.E2kText.Value(load.Tokens, "RDIST") == "0.25", "the point force not at 0.25 on " + made.Label);
            // Sections 3 (bays) and 4 (objects), the selection aside (ETABS's save had cleared it), and what ETABS's form
            // does to the frame's own records beyond the API's reverse the writer follows (X01, X02): its curve record's
            // end stations and flags, and the signs of zeros in its axes. The load records are the same.
            static bool Zero(string v) => double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x) && x == 0;
            var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(after), new HashSet<int> { 9, 10, 11 })
                .Where(d => d.Section is 3 or 4 && !d.Path.EndsWith("/Selected", StringComparison.Ordinal) && !d.Path.Contains("/Curve/", StringComparison.Ordinal)
                    && !(Zero(d.Ours) && Zero(d.Theirs))).ToList();
            File.Delete(output);
            Check(diffs.Count == 0, diffs.Count + ": " + string.Join(" | ", diffs.Take(8).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}")));
        });
    }
}
