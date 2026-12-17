using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// Section cuts of the shapes ETABS 23.2 saved in E1 (CPM-SC2: Wall Design at 1000, 2000, 3000 mm, angle 30) and E2
/// (CPM-SC by one quadrilateral) of 2026-12-14: the record written and read back in ETABS's words, and the save plan's
/// reading of the Engine's rows. The plain tests run on the test model; the E1/E2 comparisons need the captures.
/// </summary>
static class EdbSectionCutTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    const string Tonight = "/mnt/project-files/pc-captures/tonight";
    static readonly EdbSectionCuts.Cut Design = new("CPM-SC2", "All", true, 30, (1000, 2000, 3000));
    static readonly EdbSectionCuts.Cut Quad = new("CPM-SC", "All", Quad: [[0, -500, 1000], [0, 500, 1000], [0, 500, 2000], [0, -500, 2000]]);
    static string D(Value v) => v.Name is "Guid" || v.Kind == Kind.Text && Guid.TryParse(v.Text, out _) ? "" : $"{v.Kind}:{v.Number}:{Convert.ToHexString(v.Bytes)}[{string.Join(",", (v.Items ?? []).Select(D))}]";
    static string Words(string l) => string.Join(" ", l.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edb edits: a Wall Design cut at a user place and a cut by one quadrilateral are written and read back as ETABS's E1 and E2 lines", () =>
        {
            var m = ProgramModel.Open(ProgramFile.Read(EdbEditsTests.Model()));
            var e = new EdbEdits(m);
            e.AddSectionCut(Design);
            e.AddSectionCut(Quad);
            var back = ProgramModel.Open(ProgramFile.Read(m.Write()));
            var cuts = back.Section(7).Field("SectionCuts")!.Items!;
            var read = cuts.Select(c => EdbSectionCuts.Read(c, ["All"])).ToList();
            Check(read[0] is { Design: true, Angle: 30, At: (1000, 2000, 3000) }, "the design cut does not read back");
            Check(read[1]?.Quad is { Length: 4 } q && q[1][1] == 500 && q[3][2] == 2000, "the quadrilateral does not read back");
            Check(string.Join(" ", cuts[0].Items![21].Items!.Select(x => x.Double.ToString("R", System.Globalization.CultureInfo.InvariantCulture))) == "0 0.8660254037844387 -0.49999999999999994 0 0.49999999999999994 0.8660254037844387 1 0 0", "E1's axes");
            Check(EdbSectionCuts.Lines(read[0]!).Single() == "SECTIONCUT \"CPM-SC2\" DEFINEDBY \"Group\" GROUP \"All\" CUTFOR \"Wall Design\" X 1000 Y 2000 Z 3000 DESIGNANGLE 30 CUTSIDE \"Top\"", "E1's words");
            Check(EdbSectionCuts.Parse("CPM-SC", EdbSectionCuts.Lines(Quad)) is { Quad.Length: 4 }, "the quadrilateral's own lines do not parse back");
            new EdbEdits(back).RemoveSectionCut("CPM-SC2");
        });

        yield return ("edb save: the Engine's Design cut row (rot_z as its angle) and quadrilateral row are ETABS's words; a Spandrel design cut at a user place and two quadrilaterals are not", () =>
        {
            static StructuralModel With(Dictionary<string, string> row)
            {
                var m = new StructuralModel();
                m.Passthrough.Add(new RawSection { Heading = EdbSectionCuts.Heading, Lines = ["  SECTIONCUT \"C\" GROUP \"G\""] });
                m.DefinitionTables = new(StringComparer.OrdinalIgnoreCase) { [StructureExtras.CutTable] = [new(row) { ["Name"] = "C" }] };
                return m;
            }
            static string Said(StructuralModel m) => string.Join("\n", m.Passthrough[0].Lines.Select(l => l.Trim()));
            var design = With(new() { ["ResultType"] = "Design", ["ResultLoc"] = "User", ["LocX"] = "1000", ["LocY"] = "2000", ["LocZ"] = "3000", ["RotAboutZ"] = "30", ["RotAboutY"] = "0", ["RotAboutX"] = "0" });
            var cutWords = typeof(EdbSave).GetMethod("CutWords", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
            cutWords.Invoke(null, [design]);
            Check(Said(design) == "SECTIONCUT \"C\" DEFINEDBY \"Group\" GROUP \"G\" CUTFOR \"Wall Design\" X 1000 Y 2000 Z 3000 DESIGNANGLE 30 CUTSIDE \"Top\"", "design: " + Said(design));
            var quad = With(new() { ["ResultType"] = "Analysis", ["ResultLoc"] = "Default", ["LocX"] = "0", ["LocY"] = "0", ["LocZ"] = "0", ["RotAboutZ"] = "0", ["RotAboutY"] = "0", ["RotAboutX"] = "0", ["DefinedBy"] = "Quadrilateral", ["Quads"] = "0,0,0;1000,0,0;1000,0,1000;0,0,1000" });
            cutWords.Invoke(null, [quad]);
            Check(Said(quad).Split('\n').Length == 5 && Said(quad).EndsWith("QUADPOINT 4 QUADX 0 QUADY 0 QUADZ 1000", StringComparison.Ordinal), "quad: " + Said(quad));
            foreach (var other in new[] { With(new() { ["ResultType"] = "Design", ["DesignType"] = "Spandrel", ["ResultLoc"] = "User", ["LocX"] = "1000" }), With(new() { ["DefinedBy"] = "Quadrilateral", ["Quads"] = "0,0,0;1,0,0;1,0,1;0,0,1|0,0,0;1,0,0;1,0,1;0,0,1" }) })
            {
                cutWords.Invoke(null, [other]);
                Check(Said(other) == "SECTIONCUT \"C\" GROUP \"G\"", "not proven, put in ETABS's words: " + Said(other));
            }
            // A 1 m quadrilateral in a model in metres is 1000 in mm.
            var metres = With(new() { ["DefinedBy"] = "Quadrilateral", ["Quads"] = "0,0,0;1,0,0;1,0,1;0,0,1" });
            metres.Units = new Units { Force = "KN", Length = "m", Temperature = "C" };
            var mm = ModelUnits.Convert(metres, new Units { Force = "N", Length = "mm", Temperature = "C" });
            Check(mm.DefinitionTables![StructureExtras.CutTable][0]["Quads"] == "0,0,0;1000,0,0;1000,0,1000;0,0,1000", "quads in mm: " + mm.DefinitionTables[StructureExtras.CutTable][0]["Quads"]);
        });

        foreach (var (save, name, cut) in new[] { ("E1", "CPM-SC2", Design with { Group = "CPM-SCG2" }), ("E2", "CPM-SC", Quad with { Group = "CPM-G" }) })
        {
            var path = Path.Combine(Tonight, "results", save, save + ".EDB");
            if (!File.Exists(path)) continue;
            yield return ($"edb edits: {name} written on 00-base by group All is ETABS's own {save} record and reads as {save}.e2k says it (2026-12-14)", () =>
            {
                var f = ProgramFile.Read(File.ReadAllBytes(path));
                var s7 = new RecordReader(f.Data, RecordLayouts.Shipped("ETABS"), RecordCoverage.FormatVersion(f)).ReadSection(7, (int)f.Sections![6], (int)f.Sections[7]);
                var groups = s7.Items![0].Items!.Select(g => g.Field("Name")!.Text).ToList();
                var theirs = s7.Field("SectionCuts")!.Items!.Single(c => c.Items![1].Text == name);
                Check(EdbSectionCuts.Read(theirs, groups) is { } got && EdbSectionCuts.Lines(got).SequenceEqual(EdbSectionCuts.Lines(cut)), $"{save}'s {name} does not read as this test says");
                var want = File.ReadAllLines(Path.ChangeExtension(path, ".e2k")).Where(l => l.TrimStart().StartsWith($"SECTIONCUT \"{name}\"", StringComparison.Ordinal)).Select(Words);
                Check(EdbSectionCuts.Lines(cut).Select(Words).SequenceEqual(want), $"not {save}.e2k's lines");
                // Written on 00-base (the save itself does not open whole yet: other threads' sections 4 and 8) by group All:
                // the same record field for field, its GUID and the group's place aside.
                var m = ProgramModel.Open(ProgramFile.Read(File.ReadAllBytes(Path.Combine(Tonight, "bases", "00-base.EDB"))));
                new EdbEdits(m).AddSectionCut(cut with { Group = "All" });
                var ours = ProgramModel.Open(ProgramFile.Read(m.Write())).Section(7).Field("SectionCuts")!.Items!.Single();
                ours.Items![5].Number = theirs.Items![5].Number;
                Check(D(ours) == D(theirs), $"{name} differs from ETABS's {save}");
            });
        }
    }
}
