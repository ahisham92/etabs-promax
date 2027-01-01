using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// ETABS 23.2 Plus's own saves of 2026-12-22 (FINALSAVES4, Y01 to Y03, on Ahmed's run copy) built into the .EDB writer: a
/// composite wall with two different stiffness modifiers (Y01), the same wall as a spandrel (Y02) and a beam with a
/// uniform moment reversed (Y03a before, Y03b after).
/// </summary>
static class EtabsFinalSaves4Tests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static ProgramModel Open(string path) => ProgramModel.Open(ProgramFile.Read(File.ReadAllBytes(path)));
    static string At(string save) => Path.Combine("/mnt/project-files/pc-captures/tonight/results/FINALSAVES4", save, save + ".EDB");

    static List<string> Diffs(ProgramModel ours, ProgramModel theirs, params int[] only) =>
        ProgramFileDiff.Of(ours, theirs, Enumerable.Range(1, 40).Except(only).ToHashSet())
            .Where(d => !d.Path.EndsWith("/Selected", StringComparison.Ordinal)).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}").ToList();
    static void None(List<string> diffs) => Check(diffs.Count == 0, diffs.Count + ": " + string.Join(" | ", diffs.Take(12)));

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("finalsaves4: a uniform moment stays when its beam is reversed, in SAFE as in ETABS", () =>
        {
            static StructuralModel Beam()
            {
                var m = new StructuralModel();
                m.Lines.Add(new LineObject { Label = "B1", Kind = LineKind.Beam, PointI = "1", PointJ = "2" });
                m.LineAssigns.Add(new LineAssign { Label = "B1", Story = "Story2", Section = "BM300x500" });
                m.LineLoads.Add(new LineLoad { Object = "B1", Story = "Story2", Tokens = E2kText.Tokenize("TYPE \"UNIFM\" DIR \"1\" LC \"Facade\" MVAL 43") });
                return m;
            }
            var beam = new ModelOps.Obj(true, "B1", "Story2");
            var m = Beam();
            var tokens = string.Join(" ", m.LineLoads[0].Tokens);
            ModelOps.Reverse(m, beam, pointForcesStay: true);
            Check(m.Line("B1") is { PointI: "2", PointJ: "1" } && string.Join(" ", m.LineLoads.Single().Tokens) == tokens, "the load changed: " + string.Join(" ", m.LineLoads[0].Tokens));
            var other = Beam(); other.Target = ProgramOptions.Safe; // SAFE follows what every load of REV1 of refused-5 does in ETABS, until a save of its own says otherwise
            ModelOps.Reverse(other, beam);
            Check(other.Line("B1") is { PointI: "2", PointJ: "1" } && string.Join(" ", other.LineLoads.Single().Tokens) == tokens, "changed in SAFE: " + string.Join(" ", other.LineLoads[0].Tokens));
        });

        yield return ("finalsaves4: a composite spandrel given no length keeps the wall's, or ETABS's 1200 mm", () =>
        {
            var m = Templates.ConcreteFrame("Spandrel", [6], [4], 1, 3);
            var concrete = m.Materials[0].Name;
            PropertyDefs.CompositeWall Data(double? length, bool spandrel) => new(concrete, concrete, length, 0.3, 0.012, 0.012, 0.016, 0.3, 1, 1, spandrel);
            double? Length(string name, string? was, PropertyDefs.CompositeWall c) => PropertyDefs.SetShellType(m, name, was, true, "", "Composite", 0.3, concrete, false, null, c).Number("WALLLENGTH");
            var metres = m.FromMetres(1.2);
            Check(Length("W1", null, Data(null, true)) is { } made && Math.Abs(made - metres) < 1e-9, "a new spandrel");
            Check(Length("W2", null, Data(2, false)) == 2 && Length("W2", "W2", Data(null, true)) == 2, "a wall changed to a spandrel");
            Check(Length("W3", null, Data(null, false)) is null, "a wall with no length is not given one");
        });

        if (!File.Exists(At("Y01")) || !File.Exists(At("Y03b"))) yield break;
        foreach (var (save, inPlane, outOfPlane, spandrel) in new[] { ("Y01", 0.7, 0.5, false), ("Y02", 1.0, 1.0, true) })
            yield return ($"finalsaves4: composite wall Wall1 ({(spandrel ? "spandrel" : "modifiers 0.7 / 0.5")}) is ETABS's {save}", () =>
            {
                var m = Open(At("Y03a"));
                new EdbEdits(m).AddCompositeWall("Wall1", new("C 50MPa", "A992Fy50", 1.2, 0.3, 0.012, 0.012, 0.016, 0.3, inPlane, outOfPlane, spandrel));
                None(Diffs(ProgramModel.Open(ProgramFile.Read(m.Write())), Open(At(save)), 2).Where(d => !d.Contains("/Color")).ToList());
                var line = E2kWriter.Write(EdbModel.Read(ProgramFile.Read(File.ReadAllBytes(At(save))))).Split('\n').Select(l => string.Join(" ", E2kText.Tokenize(l.Trim())))
                    .Single(l => l.StartsWith("SHELLPROP \"Wall1\" CONCMATERIALCOMP", StringComparison.Ordinal));
                Check(line.EndsWith(spandrel ? "CSTIFFNESSMODIFIER1 1 CSTIFFNESSMODIFIER2 1 ISPANDREL \"Yes\"" : "CSTIFFNESSMODIFIER1 0.7 CSTIFFNESSMODIFIER2 0.5 ISPANDREL \"No\"", StringComparison.Ordinal), line);
            });

        yield return ("finalsaves4: B412@LVL 04-TOC with its uniform moment reversed is ETABS's Y03b", () =>
        {
            var output = Path.Combine(Path.GetTempPath(), "cpm-y03-reverse.EDB");
            var model = EdbSave.Open(At("Y03a"));
            ModelOps.Reverse(model, new ModelOps.Obj(true, "B412", "LVL 04-TOC"), pointForcesStay: true);
            var r = EdbSave.Save(At("Y03a"), model, output);
            Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
            // Apart from these the two files are the same, B412's moment too: the label (the Engine keeps B412 when the bay is
            // the beam's alone, ETABS's window gave it the free B172), the cached line of the curve record (the API's own
            // reverse leaves it, the window works it out again), and what the save clears and ETABS left of the last run
            // (each frame's design flag 95, each shell's mesh).
            static bool Known(string d) => System.Text.RegularExpressions.Regex.IsMatch(d, @"/LineBay@1/Name: ""B412"" / ""B172""|/1/1074/Frame@17/Curve/CurveData@1/[4589]/|Frame@17/AutoMesh/.*/95: 0 / 1$|Shell@30/(96|98|100|NumMeshPoints|NumMeshElements|64/0):");
            var diffs = Diffs(Open(output), Open(At("Y03b")), 3, 4).Where(d => !Known(d)).ToList();
            File.Delete(output);
            None(diffs);
        });
    }
}
