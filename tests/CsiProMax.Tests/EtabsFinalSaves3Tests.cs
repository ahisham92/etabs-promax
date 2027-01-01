using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// ETABS 23.2 Plus's own saves of 2026-12-22 (FINALSAVES3, X01 to X06, on Ahmed's run copy and VD02) built into the .EDB
/// writer: a composite wall in a file with no wall at the program's defaults (X01), one end of a wall reshaped (X04), live
/// load reduction by stories applied to all column forces (X05) and a beam with an even load reversed (X06).
/// </summary>
static class EtabsFinalSaves3Tests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static ProgramModel Open(string path) => ProgramModel.Open(ProgramFile.Read(File.ReadAllBytes(path)));
    const string Saves = "/mnt/project-files/pc-captures/tonight/results/FINALSAVES3";
    static string At(string save, string? sub = null) => Path.Combine(Saves, sub ?? save, save + ".EDB");

    static List<string> Diffs(ProgramModel ours, ProgramModel theirs, params int[] sections) =>
        ProgramFileDiff.Of(ours, theirs, Enumerable.Range(1, 40).Except(sections).ToHashSet())
            .Where(d => !d.Path.EndsWith("/Selected", StringComparison.Ordinal)).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}").ToList();
    static void None(List<string> diffs) => Check(diffs.Count == 0, diffs.Count + ": " + string.Join(" | ", diffs.Take(12)));

    static StructuralModel BeamWith(string load)
    {
        var m = new StructuralModel();
        m.Lines.Add(new LineObject { Label = "B1", Kind = LineKind.Beam, PointI = "1", PointJ = "2" });
        m.LineAssigns.Add(new LineAssign { Label = "B1", Story = "Story2", Section = "BM300x500" });
        m.LineLoads.Add(new LineLoad { Object = "B1", Story = "Story2", Tokens = E2kText.Tokenize($"TYPE \"TRAPF\" DIR \"GRAV\" LC \"Dead\" {load}") });
        return m;
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("finalsaves3: a line load, even or uneven, stays as it was when its beam is reversed", () =>
        {
            var beam = new ModelOps.Obj(true, "B1", "Story2");
            var m = BeamWith("FSTART 12 FEND 12 RDSTART 0 RDEND 1");
            var tokens = string.Join(" ", m.LineLoads[0].Tokens);
            ModelOps.Reverse(m, beam, pointForcesStay: true);
            Check(m.Line("B1") is { PointI: "2", PointJ: "1" } && string.Join(" ", m.LineLoads.Single().Tokens) == tokens, "the load changed: " + string.Join(" ", m.LineLoads[0].Tokens));
            foreach (var load in new[] { "FSTART 12 FEND 10 RDSTART 0 RDEND 1", "FSTART 12 FEND 12 RDSTART 0 RDEND 0.5" })
            {
                // It stays too since REV1 of refused-5 (2027-01-01, EdbDrawnProofTests); SAFE follows ETABS until a save of its own says otherwise.
                foreach (var program in new[] { "", ProgramOptions.Safe })
                {
                    var uneven = BeamWith(load); uneven.Target = program; var was = string.Join(" ", uneven.LineLoads[0].Tokens);
                    ModelOps.Reverse(uneven, beam, pointForcesStay: true);
                    Check(uneven.Line("B1") is { PointI: "2", PointJ: "1" } && string.Join(" ", uneven.LineLoads.Single().Tokens) == was, $"{program} {load} changed");
                }
            }
        });

        yield return ("finalsaves3: live load reduction by stories keeps All Forces in its line", () =>
        {
            var m = Templates.ConcreteFrame("Llrf", [6], [4], 2, 3);
            m.Kept = new(StringComparer.OrdinalIgnoreCase)
            {
                ["model|LIVE LOAD REDUCTION"] = [new() { ["Row"] = "Form", ["Method"] = "Stories", ["DefaultMin"] = "Yes", ["Columns"] = "Apply to All Forces/Components" },
                    new() { ["Row"] = "Stories", ["Number"] = "1", ["Reduction"] = "1" }, new() { ["Row"] = "Stories", ["Number"] = "2", ["Reduction"] = "0.8" }],
            };
            typeof(EdbSave).GetMethod("LlrfWords", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.Invoke(null, [m]);
            var lines = m.Controls.Select(l => string.Join(" ", E2kText.Tokenize(l))).Where(l => l.StartsWith("RLLF", StringComparison.Ordinal)).ToList();
            Check(lines.SequenceEqual(["RLLF METHOD \"USERSTORIES\" COLUMNALLFORCES \"YES\"", "RLLF NUMSTORY 1 REDFACTOR 1", "RLLF NUMSTORY 2 REDFACTOR 0.8"]), string.Join(" | ", lines));
        });

        if (!File.Exists(At("X01")) || !File.Exists(At("X02"))) yield break;
        yield return ("finalsaves3: composite wall CPM-CW1 on the run copy, with no wall at the defaults, is ETABS's X01", () =>
        {
            var m = Open(At("X02"));
            new EdbEdits(m).AddCompositeWall("CPM-CW1", new("C 50MPa", "A992Fy50", 1.2, 0.3, 0.012, 0.012, 0.016, 0.3, 1, 1, false));
            None(Diffs(ProgramModel.Open(ProgramFile.Read(m.Write())), Open(At("X01")), 2).Where(d => !d.Contains("/Color")).ToList());
        });

        yield return ("finalsaves3: wall 272's end reshaped on the run copy is ETABS's X04 record for record", () =>
        {
            var m = Open(At("X02"));
            var edits = new EdbEdits(m);
            Check(edits.ReshapeWallEnd("272", 0, -24.922040939331055, 154.03575134277344, null) == "W226", "the new bay's label");
            // X02 differs from the run copy by area 244's modifiers only.
            // X02 still holds the run's meshes and pier design results, which ETABS's reshape cleared; the last digit of
            // the pier's own numbers is ETABS's rounding (thickness 0.6 as 0.6000000000000015).
            static bool Run(string d) => System.Text.RegularExpressions.Regex.IsMatch(d, @"Shell@30/(96|98|100|NumMeshPoints|NumMeshElements|64/0):|WallSection@3/(3/[01]|2[678]):");
            static bool Close(string d) => d.Split(": ")[^1].Split(" / ") is [var a, var b] && double.TryParse(a, System.Globalization.CultureInfo.InvariantCulture, out var x) && double.TryParse(b, System.Globalization.CultureInfo.InvariantCulture, out var y) && Math.Abs(x - y) < 1e-12 * Math.Max(1, Math.Abs(x));
            None(Diffs(ProgramModel.Open(ProgramFile.Read(m.Write())), Open(At("X04")), 3, 4, 8).Where(d => !d.Contains("/Modifiers") && !Run(d) && !Close(d)).ToList());
        });

        yield return ("finalsaves3: live load reduction by stories with All Forces is ETABS's X05", () =>
        {
            var from = Path.Combine("/mnt/project-files/pc-captures/tonight/verify/demcbl", "VD02-spandrel.EDB");
            var output = Path.Combine(Path.GetTempPath(), "cpm-x05-llrf.EDB");
            var model = EdbSave.Open(from);
            model.Kept ??= new(StringComparer.OrdinalIgnoreCase);
            model.Kept["model|LIVE LOAD REDUCTION"] = [new() { ["Row"] = "Form", ["Method"] = "Stories", ["Columns"] = "Apply to All Forces/Components" },
                new() { ["Row"] = "Stories", ["Number"] = "1", ["Reduction"] = "1" }, new() { ["Row"] = "Stories", ["Number"] = "2", ["Reduction"] = "0.8" }];
            var r = EdbSave.Save(from, model, output);
            Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
            None(Diffs(Open(output), Open(At("X05")), 1).Where(d => d.Contains("/LLRFPreferences")).ToList());
            File.Delete(output);
        });

        yield return ("finalsaves3: B1@Story2 with its even load reversed is ETABS's X06", () =>
        {
            var from = At("X06a", "X06");
            var output = Path.Combine(Path.GetTempPath(), "cpm-x06-reverse.EDB");
            var model = EdbSave.Open(from);
            ModelOps.Reverse(model, new ModelOps.Obj(true, "B1", "Story2"), pointForcesStay: true);
            var r = EdbSave.Save(from, model, output);
            Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
            static bool Zero(string v) => double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x) && x == 0;
            var diffs = ProgramFileDiff.Of(Open(output), Open(At("X06")), Enumerable.Range(1, 40).Except([3, 4]).ToHashSet())
                .Where(d => !d.Path.EndsWith("/Selected", StringComparison.Ordinal) && !d.Path.Contains("/Curve/", StringComparison.Ordinal) && !(Zero(d.Ours) && Zero(d.Theirs)))
                .Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}").ToList();
            File.Delete(output);
            None(diffs);
        });
    }
}
