using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// Spandrel and Slab design section cuts, as ETABS 23.2 saved them in W02 (CPM-SCSP, Design, Spandrel) and W03
/// (CPM-SCSL, Design, Slab) of 2026-12-17 on VD02, both by All at the default place: ResultType 3 and 4, the axes
/// 1 0 0 / 0 0 -1 / 0 1 0. The plain tests run on the test model; the W02/W03 comparisons need the captures.
/// </summary>
static class EdbSectionCutDesignTypeTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    const string Saves = "/mnt/project-files/pc-captures/tonight/results/FINALSAVES2";
    const string Base = "/mnt/project-files/pc-captures/tonight/verify/demcbl/VD02-spandrel.EDB";
    static readonly EdbSectionCuts.Cut Spandrel = new("CPM-SCSP", "All", true, Axes: "Spandrel");
    static readonly EdbSectionCuts.Cut Slab = new("CPM-SCSL", "All", true, Axes: "Slab");
    static string D(Value v) => v.Name is "Guid" || v.Kind == Kind.Text && Guid.TryParse(v.Text, out _) ? "" : $"{v.Kind}:{v.Number}:{Convert.ToHexString(v.Bytes ?? [])}[{string.Join(",", (v.Items ?? []).Select(D))}]";

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edb edits: Spandrel and Slab design cuts are written as W02 and W03 hold them and read back", () =>
        {
            var m = ProgramModel.Open(ProgramFile.Read(EdbEditsTests.Model()));
            var e = new EdbEdits(m);
            e.AddSectionCut(Spandrel);
            e.AddSectionCut(Slab);
            var cuts = ProgramModel.Open(ProgramFile.Read(m.Write())).Section(7).Field("SectionCuts")!.Items!;
            Check(cuts[0].Items![6].Number == 3 && cuts[1].Items![6].Number == 4, "ResultType is not 3 and 4");
            Check(cuts.All(c => c.Items![21].Items!.Select(x => x.Double).SequenceEqual(new double[] { 1, 0, 0, 0, 0, -1, 0, 1, 0 })), "not W02's axes");
            var read = cuts.Select(c => EdbSectionCuts.Read(c, ["All"])).ToList();
            Check(read[0] == Spandrel && read[1] == Slab, "the cuts do not read back");
            var line = EdbSectionCuts.Lines(Spandrel).Single();
            Check(line == "SECTIONCUT \"CPM-SCSP\" DEFINEDBY \"Group\" GROUP \"All\" CUTFOR \"Spandrel Design\" DESIGNANGLE 0 CUTSIDE \"Right\"", line);
            Check(EdbSectionCuts.Parse("CPM-SCSL", EdbSectionCuts.Lines(Slab)) == Slab, "the Slab line does not parse back");
            // At an angle or at a user place as GP10a has them; only the left side is in no save (2026-12-23).
            Check(EdbSectionCuts.Parse("C", ["SECTIONCUT \"C\" DEFINEDBY \"Group\" GROUP \"All\" CUTFOR \"Slab Design\" DESIGNANGLE 30 CUTSIDE \"Right\""]) is { Angle: 30, Axes: "Slab" }, "an angle was not taken");
            Check(EdbSectionCuts.Parse("C", ["SECTIONCUT \"C\" DEFINEDBY \"Group\" GROUP \"All\" CUTFOR \"Spandrel Design\" X 1 Y 2 Z 3 DESIGNANGLE 0 CUTSIDE \"Right\""]) is { At: (1, 2, 3), Axes: "Spandrel" }, "a user place was not taken");
            var turned = new EdbEdits(m);
            turned.AddSectionCut(Spandrel with { Name = "C2", Angle = 30, At = (1, 2, 3) });
            Check(turned.Unproven.Count == 0 && EdbSectionCuts.Read(m.Section(7).Field("SectionCuts")!.Items![2], ["All"]) == Spandrel with { Name = "C2", Angle = 30, At = (1, 2, 3) }, "a Spandrel cut at an angle does not read back, or is not said to be not proven");
            turned.AddSectionCut(Slab with { Name = "C3", Negative = true });
            Check(turned.Unproven.Count == 1 && EdbSectionCuts.Read(m.Section(7).Field("SectionCuts")!.Items![3], ["All"]) == Slab with { Name = "C3", Negative = true }, "a Slab cut on the left side");
            new EdbEdits(ProgramModel.Open(ProgramFile.Read(m.Write()))).RemoveSectionCut("CPM-SCSL");
        });

        yield return ("edb save: the Engine's Spandrel and Slab design cut rows are W02's and W03's words, at a user place and an angle too", () =>
        {
            static StructuralModel With(Dictionary<string, string> row)
            {
                var m = new StructuralModel();
                m.Passthrough.Add(new RawSection { Heading = EdbSectionCuts.Heading, Lines = ["  SECTIONCUT \"C\" GROUP \"G\""] });
                m.DefinitionTables = new(StringComparer.OrdinalIgnoreCase) { [StructureExtras.CutTable] = [new(row) { ["Name"] = "C" }] };
                return m;
            }
            static string Said(StructuralModel m) => string.Join("\n", m.Passthrough[0].Lines.Select(l => l.Trim()));
            var cutWords = typeof(EdbSave).GetMethod("CutWords", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
            foreach (var type in new[] { "Spandrel", "Slab" })
            {
                var m = With(new() { ["ResultType"] = "Design", ["ResultLoc"] = "Default", ["LocX"] = "0", ["LocY"] = "0", ["LocZ"] = "0", ["RotAboutZ"] = "0", ["RotAboutY"] = "0", ["RotAboutX"] = "0", ["DesignType"] = type });
                cutWords.Invoke(null, [m]);
                Check(Said(m) == $"SECTIONCUT \"C\" DEFINEDBY \"Group\" GROUP \"G\" CUTFOR \"{type} Design\" DESIGNANGLE 0 CUTSIDE \"Right\"", type + ": " + Said(m));
            }
            foreach (var (row, words) in new[]
            {
                (With(new() { ["ResultType"] = "Design", ["DesignType"] = "Spandrel", ["ResultLoc"] = "User", ["LocX"] = "1" }), "CUTFOR \"Spandrel Design\" X 1 Y 0 Z 0 DESIGNANGLE 0"),
                (With(new() { ["ResultType"] = "Design", ["DesignType"] = "Slab", ["DesignAngle"] = "30" }), "CUTFOR \"Slab Design\" DESIGNANGLE 30"),
            })
            {
                cutWords.Invoke(null, [row]);
                Check(Said(row) == $"SECTIONCUT \"C\" DEFINEDBY \"Group\" GROUP \"G\" {words} CUTSIDE \"Right\"", Said(row));
            }
        });

        foreach (var (save, cut) in new[] { ("W02", Spandrel), ("W03", Slab) })
        {
            var path = Path.Combine(Saves, save, save + ".EDB");
            if (!File.Exists(path) || !File.Exists(Base)) continue;
            yield return ($"edb edits: {cut.Name} written on VD02 is ETABS's own {save} record and reads back as it (2026-12-17)", () =>
            {
                var f = ProgramFile.Read(File.ReadAllBytes(path));
                var s7 = new RecordReader(f.Data, RecordLayouts.Shipped("ETABS"), RecordCoverage.FormatVersion(f)).ReadSection(7, (int)f.Sections![6], (int)f.Sections[7]);
                var groups = s7.Items![0].Items!.Select(g => g.Field("Name")!.Text).ToList();
                var theirs = s7.Field("SectionCuts")!.Items!.Single(c => c.Items![1].Text == cut.Name);
                Check(EdbSectionCuts.Read(theirs, groups) == cut, $"{save}'s {cut.Name} does not read as this test says");
                var m = ProgramModel.Open(ProgramFile.Read(File.ReadAllBytes(Base)));
                new EdbEdits(m).AddSectionCut(cut);
                var ours = ProgramModel.Open(ProgramFile.Read(m.Write())).Section(7).Field("SectionCuts")!.Items!.Single(c => c.Items![1].Text == cut.Name);
                Check(D(ours) == D(theirs), $"{cut.Name} differs from ETABS's {save}");
            });
        }
    }
}
