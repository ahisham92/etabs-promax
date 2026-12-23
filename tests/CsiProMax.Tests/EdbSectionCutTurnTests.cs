using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// Analysis section cuts at a user place turned about Y or X, as ETABS 23.2 saved them in FS10 (CPM-SCY, 10 about Y) and
/// FS11 (CPM-SCX, 10 about X) of 2026-12-16 on VD02: the turns in the doubles after Z, the axes 0, no CUTSIDE. The plain
/// tests run on the test model; the FS10/FS11 comparisons need the captures.
/// </summary>
static class EdbSectionCutTurnTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    const string Saves = "/mnt/project-files/pc-captures/tonight/results/FINALSAVES";
    const string Base = "/mnt/project-files/pc-captures/tonight/verify/demcbl/VD02-spandrel.EDB";
    static readonly EdbSectionCuts.Cut TurnY = new("CPM-SCY", "All", At: (1000, 2000, 3000), TurnY: 10);
    static readonly EdbSectionCuts.Cut TurnX = new("CPM-SCX", "All", At: (1000, 2000, 3000), TurnX: 10);
    static string D(Value v) => v.Name is "Guid" || v.Kind == Kind.Text && Guid.TryParse(v.Text, out _) ? "" : $"{v.Kind}:{v.Number}:{Convert.ToHexString(v.Bytes ?? [])}[{string.Join(",", (v.Items ?? []).Select(D))}]";
    static string Words(string l) => string.Join(" ", l.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edb edits: an analysis cut at a user place turned about Y or X is written and read back in ETABS's FS10 and FS11 words", () =>
        {
            var m = ProgramModel.Open(ProgramFile.Read(EdbEditsTests.Model()));
            var e = new EdbEdits(m);
            e.AddSectionCut(TurnY);
            e.AddSectionCut(TurnX);
            var cuts = ProgramModel.Open(ProgramFile.Read(m.Write())).Section(7).Field("SectionCuts")!.Items!;
            var read = cuts.Select(c => EdbSectionCuts.Read(c, ["All"])).ToList();
            Check(read[0] is { TurnY: 10, TurnX: 0, At: (1000, 2000, 3000), Design: false } && cuts[0].Items![16].Double == 10, "the turn about Y does not read back");
            Check(read[1] is { TurnY: 0, TurnX: 10 } && cuts[1].Items![17].Double == 10, "the turn about X does not read back");
            Check(EdbSectionCuts.Lines(read[0]!).Single() == "SECTIONCUT \"CPM-SCY\" DEFINEDBY \"Group\" GROUP \"All\" CUTFOR \"Analysis\" X 1000 Y 2000 Z 3000 ROTABOUTZ 0 ROTABOUTYY 10 ROTABOUTXXX 0", "FS10's words");
            Check(EdbSectionCuts.Parse("CPM-SCX", EdbSectionCuts.Lines(TurnX)) == TurnX, "FS11's own line does not parse back");
            // A turn at the default place, or about Z, is not in any save: the first is named, the second refused here and
            // written, not proven, into SAFE 20.1's file only (Ahmed 2026-12-23).
            static bool Throws(Action a) { try { a(); return false; } catch (Exception) { return true; } }
            Check(EdbSectionCuts.Parse("C", ["SECTIONCUT \"C\" DEFINEDBY \"Group\" GROUP \"All\" CUTFOR \"Analysis\" ROTABOUTZ 0 ROTABOUTYY 10 ROTABOUTXXX 0"]) is null, "a turn at the default place was taken");
            Check(EdbSectionCuts.Parse("C", ["SECTIONCUT \"C\" DEFINEDBY \"Group\" GROUP \"All\" CUTFOR \"Analysis\" X 1 Y 2 Z 3 ROTABOUTZ 10 ROTABOUTYY 0 ROTABOUTXXX 0"]) is { TurnZ: 10 } z && Throws(() => e.AddSectionCut(z)), "a turn about Z was taken into ETABS's file");
            new EdbEdits(ProgramModel.Open(ProgramFile.Read(m.Write()))).RemoveSectionCut("CPM-SCY");
        });

        yield return ("edb save: the Engine's analysis cut row at a user place turned about Y is FS10's words; a turn at the default place is not", () =>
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
            var y = With(new() { ["ResultType"] = "Analysis", ["ResultLoc"] = "User", ["LocX"] = "1000", ["LocY"] = "2000", ["LocZ"] = "3000", ["RotAboutZ"] = "0", ["RotAboutY"] = "10", ["RotAboutX"] = "0" });
            cutWords.Invoke(null, [y]);
            Check(Said(y) == "SECTIONCUT \"C\" DEFINEDBY \"Group\" GROUP \"G\" CUTFOR \"Analysis\" X 1000 Y 2000 Z 3000 ROTABOUTZ 0 ROTABOUTYY 10 ROTABOUTXXX 0", "turn about Y: " + Said(y));
            foreach (var other in new[] { With(new() { ["RotAboutZ"] = "10" }), With(new() { ["RotAboutY"] = "10" }) })
            {
                cutWords.Invoke(null, [other]);
                Check(Said(other) == "SECTIONCUT \"C\" GROUP \"G\"", "not proven, put in ETABS's words: " + Said(other));
            }
        });

        foreach (var (save, cut) in new[] { ("FS10", TurnY), ("FS11", TurnX) })
        {
            var path = Path.Combine(Saves, save, save + ".EDB");
            if (!File.Exists(path) || !File.Exists(Base)) continue;
            yield return ($"edb edits: {cut.Name} written on VD02 is ETABS's own {save} record and reads as {save}.$et says it (2026-12-16)", () =>
            {
                var f = ProgramFile.Read(File.ReadAllBytes(path));
                var s7 = new RecordReader(f.Data, RecordLayouts.Shipped("ETABS"), RecordCoverage.FormatVersion(f)).ReadSection(7, (int)f.Sections![6], (int)f.Sections[7]);
                var groups = s7.Items![0].Items!.Select(g => g.Field("Name")!.Text).ToList();
                var theirs = s7.Field("SectionCuts")!.Items!.Single(c => c.Items![1].Text == cut.Name);
                Check(EdbSectionCuts.Read(theirs, groups) == cut, $"{save}'s {cut.Name} does not read as this test says");
                var want = File.ReadAllLines(Path.ChangeExtension(path, ".$et")).Where(l => l.TrimStart().StartsWith($"SECTIONCUT \"{cut.Name}\"", StringComparison.Ordinal)).Select(Words);
                Check(EdbSectionCuts.Lines(cut).Select(Words).SequenceEqual(want), $"not {save}.$et's lines");
                var m = ProgramModel.Open(ProgramFile.Read(File.ReadAllBytes(Base)));
                new EdbEdits(m).AddSectionCut(cut);
                var ours = ProgramModel.Open(ProgramFile.Read(m.Write())).Section(7).Field("SectionCuts")!.Items!.Single(c => c.Items![1].Text == cut.Name);
                Check(D(ours) == D(theirs), $"{cut.Name} differs from ETABS's {save}");
            });
        }
    }
}
