using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// A splice story written into the .EDB as ETABS 23.2 saved Story1 splice Yes at 1.5 m in E1 of 2026-12-14 (every-option
/// test, define_stories splice): the height in fields 5-7 (9 bytes, the last the master flag), the flag in byte 1 of
/// field 22, read back as E1.e2k says it. The plain tests run on the test model; the E1 comparison needs the capture.
/// </summary>
static class EdbSpliceTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    const string Tonight = "/mnt/project-files/pc-captures/tonight";

    static Value Story(ProgramModel m, string name) =>
        m.Section(1).All("Tower").First().Items!.First(v => v.Items is { Count: > 0 } l && l.All(s => s.Class == "Story")).Items!.First(s => s.Field("Name")?.Text == name);

    static List<string> Lines(byte[] file) => EdbModel.E2k(ProgramFile.Read(file)).Split('\n').Select(l => string.Join(" ", l.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))).ToList();

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edb edits: a splice story is E1's fields (height 1500 in fields 5-7, flag in field 22) read back by the reader", () =>
        {
            var m = ProgramModel.Open(ProgramFile.Read(EdbEditsTests.Model()));
            var e = new EdbEdits(m);
            e.SetStoryMaster("Story2", true);
            e.SetStorySplice("Story1", true, 1500);
            var back = m.Write();
            var s1 = Story(ProgramModel.Open(ProgramFile.Read(back)), "Story1");
            // E1.EDB's Story1: fields 5, 6, 7 = 0, 0, 4233072 and field 22 starts 00 01.
            Check(s1.Items![5].Number == 0 && s1.Items[6].Number == 0 && s1.Items[7].Number == 4233072, "the splice height is not E1's bytes");
            Check(s1.Items[22].Bytes[1] == 1, "the splice flag is not byte 1 of field 22");
            Check(EdbEdits.StorySplice(s1) == (true, 1500), "the splice does not read back");
            // The master flag shares the ninth byte: a splice on a master story keeps both.
            e.SetStorySplice("Story2", true, 750);
            var s2 = Story(ProgramModel.Open(ProgramFile.Read(m.Write())), "Story2");
            Check(EdbEdits.StorySplice(s2) == (true, 750) && (s2.Items![7].Number & 0x01000000) != 0, "master flag or splice lost on Story2");
            e.SetStorySplice("Story1", false, 0);
            var none = Story(ProgramModel.Open(ProgramFile.Read(m.Write())), "Story1");
            Check(none.Items![7].Number == 0 && none.Items[22].Bytes[1] == 0, "a story no longer spliced keeps bytes");
        });

        yield return ("edb save: a splice row is written as the story's splice and put in ETABS's words; 1.5 m is 1500 in a model in mm", () =>
        {
            var was = E2kReader.Read("$ PROGRAM INFORMATION\r\n  PROGRAM  \"ETABS\"  VERSION \"23.2.0\"\r\n$ CONTROLS\r\n  UNITS  \"KN\"  \"M\"  \"C\"\r\n$ STORIES - IN SEQUENCE FROM TOP\r\n  STORY \"Story2\"  HEIGHT 3  MASTERSTORY \"Yes\"\r\n  STORY \"Story1\"  HEIGHT 3  SIMILARTO \"Story2\"\r\n  STORY \"Base\"  ELEV 0\r\n");
            var now = E2kReader.Read(E2kWriter.Write(was));
            StoryGridOptions.SetSplices(now, [("Story2", false, 0, null), ("Story1", true, 1.5, null)]);
            var mm = ModelUnits.Convert(now, new CsiProMax.Model.Units { Force = "N", Length = "mm", Temperature = "C" });
            Check(StoryGridOptions.Splice(mm, "Story1") is (true, 1500, null), "1.5 m is not 1500 mm");
            var s1 = mm.Stories.First(s => s.Name == "Story1");
            StoryGridOptions.SpliceToLine(mm, s1);
            Check(string.Join(" ", s1.Extra) == "SIMILARTO \"Story2\" SPLICE \"Yes\" SPLICEHEIGHT 1500", "not in E1.e2k's words: " + string.Join(" ", s1.Extra));
            // A story read with its line's words keeps them as its splice; a row then says it instead.
            var read = E2kReader.Read(E2kWriter.Write(mm));
            Check(StoryGridOptions.Splice(read, "Story1") is (true, 1500, _), "a story's own SPLICE words are not its splice");
            StoryGridOptions.SetSplices(read, [("Story2", false, 0, null), ("Story1", false, 0, null)]);
            Check(StoryGridOptions.Splice(read, "Story1").Splice == false && E2kText.Value(read.Stories.First(s => s.Name == "Story1").Extra, "SPLICE") is null, "a splice taken off stays on the line");
        });

        if (File.Exists(Path.Combine(Tonight, "results", "E1", "E1.EDB")) && File.Exists(Path.Combine(Tonight, "bases", "00-base.EDB")))
            yield return ("edb edits: Story1 spliced at 1500 on 00-base is ETABS's own E1 story record (2026-12-14)", () =>
            {
                var m = ProgramModel.Open(ProgramFile.Read(File.ReadAllBytes(Path.Combine(Tonight, "bases", "00-base.EDB"))));
                new EdbEdits(m).SetStorySplice("Story1", true, 1500);
                var ours = Story(ProgramModel.Open(ProgramFile.Read(m.Write())), "Story1");
                var f1 = ProgramFile.Read(File.ReadAllBytes(Path.Combine(Tonight, "results", "E1", "E1.EDB")));
                var theirs = new RecordReader(f1.Data, RecordLayouts.Shipped("ETABS"), RecordCoverage.FormatVersion(f1)).ReadSection(1, (int)f1.Sections![0], (int)f1.Sections[1])
                    .All("Tower").First().Items!.First(v => v.Items is { Count: > 0 } l && l.All(s => s.Class == "Story")).Items!.First(s => s.Field("Name")?.Text == "Story1");
                static string D(Value v) => v.Name is "Guid" ? "" : $"{v.Kind}:{v.Number}:{Convert.ToHexString(v.Bytes)}[{string.Join(",", (v.Items ?? []).Select(D))}]";
                // Field 21 holds the story's diaphragms, which E1's other changes (floors on Story1) gave an entry.
                for (var i = 0; i < theirs.Items!.Count; i++)
                    if (i != 21) Check(D(ours.Items![i]) == D(theirs.Items[i]), $"Story1 field {i} differs from ETABS's E1");
                var line = File.ReadAllLines(Path.Combine(Tonight, "results", "E1", "E1.e2k")).First(l => l.TrimStart().StartsWith("STORY \"Story1\"", StringComparison.Ordinal));
                Check(Lines(m.Write()).Contains(string.Join(" ", line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))), "not read back as E1.e2k: " + line.Trim());
            });
    }
}
