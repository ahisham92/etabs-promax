using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// A multistory spandrel label written into the .EDB as ETABS 23.2 saved CPM-SP2 in E1 of 2026-12-14 (every-option test,
/// define_pier_spandrel multistory spandrel): field 3 of its WallSpandrel@3 record -1, read back as its Spandrel Label
/// Definitions row. The plain test runs on the test model; the E1 comparison needs the capture.
/// </summary>
static class EdbSpandrelTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    const string Tonight = "/mnt/project-files/pc-captures/tonight";

    // The record's bytes after its GUID: the name, then the flag byte and field 3.
    static byte[] After(byte[] data, string name)
    {
        var key = new byte[] { (byte)name.Length }.Concat(System.Text.Encoding.ASCII.GetBytes(name)).ToArray();
        var at = data.AsSpan().IndexOf(key);
        return at < 0 ? [] : data.AsSpan(at + key.Length, 5).ToArray();
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edb edits: a spandrel label made multistory is field 3 = -1 (E1's CPM-SP2), and back to 0", () =>
        {
            var m = ProgramModel.Open(ProgramFile.Read(EdbEditsTests.Model()));
            var e = new EdbEdits(m);
            e.AddSpandrelLabel("CPM-SP2");
            e.SetSpandrelMultistory("CPM-SP2", true);
            var back = ProgramModel.Open(ProgramFile.Read(m.Write()));
            Check(EdbEdits.MultistorySpandrels(back.Section(8)).SequenceEqual(["CPM-SP2"]), "CPM-SP2 does not read back multistory");
            new EdbEdits(back).SetSpandrelMultistory("CPM-SP2", false);
            Check(!EdbEdits.MultistorySpandrels(ProgramModel.Open(ProgramFile.Read(back.Write())).Section(8)).Any(), "CPM-SP2 stays multistory");
        });

        yield return ("edb edits: a spandrel label deleted leaves its beam with none and moves the next one up a place; a group's colour is changed", () =>
        {
            var m = ProgramModel.Open(ProgramFile.Read(EdbEditsTests.Model()));
            var e = new EdbEdits(m);
            foreach (var name in new[] { "SA", "SB", "SC" }) e.AddSpandrelLabel(name);
            var frames = m.Section(4).Items![1].Items!.Take(2).Select(f => f.Items![1].Text!).ToList();
            e.SetFrameSpandrel(frames[0], "SB");
            e.SetFrameSpandrel(frames[1], "SC");
            e.AddGroup("G", [], []);
            e.SetGroupColour("G", 255);
            Check(e.Unproven.Count == 0, "said to be not proven: " + string.Join(" | ", e.Unproven));
            e.DeleteSpandrelLabel("SB");
            Check(e.Unproven.Count == 1, "the delete is not said to be not proven");
            var back = ProgramModel.Open(ProgramFile.Read(m.Write()));
            Check(EdbEdits.GroupColourOf(back, "G") == 255, "the group's colour does not read back");
            var labels = back.Section(8).All("WallSpandrel").Select(l => l.Field("Name")!.Text!).ToList();
            // A frame's label place is the upper half of a number in its list of six.
            long PlaceOf(string frame) => back.Section(4).Items![1].Items!.First(f => f.Items![1].Text == frame).Items!.Where(v => v.Items is { Count: 6 }).SelectMany(v => v.Items!)
                .Where(v => v.Kind == Kind.Double && v.Bytes is { Length: 8 }).Select(v => BitConverter.ToInt64(v.Bytes) >> 32).Where(at => at is > 0 and < 100).FirstOrDefault();
            Check(labels.SequenceEqual(["SA", "SC"]), string.Join(", ", labels));
            Check(PlaceOf(frames[0]) == 0 && PlaceOf(frames[1]) == 2, $"places {PlaceOf(frames[0])} and {PlaceOf(frames[1])}");
        });

        yield return ("edb save: the groups of a file take their colours from its records, a mixed one as its number", () =>
        {
            var m = ProgramModel.Open(ProgramFile.Read(EdbEditsTests.Model()));
            var e = new EdbEdits(m);
            e.AddGroup("CUTA", [], []); e.SetGroupColour("CUTA", 16711680); e.AddGroup("Mixed", [], []); e.SetGroupColour("Mixed", 1234567);
            var model = new StructuralModel();
            model.Passthrough.Add(new RawSection { Heading = GroupDefs.Heading, Lines = ["  GROUP \"CUTA\"", "  GROUP \"CUTA\" LINE \"B1\" \"Story1\"", "  GROUP \"Mixed\"", "  GROUP \"New\""] });
            EdbSave.TakeGroupColours(model, m);
            var got = string.Join(" ", GroupDefs.Groups(model).Select(g => $"{g.Name}={g.Color}/{g.Members.Count}"));
            Check(got == "CUTA=Blue/1 Mixed=1234567/0 New=Red/0", got);
        });

        const string small = "/mnt/project-files/pc-captures/big-test/models/etabs-small-00-base.EDB"; // not in the public repository
        if (File.Exists(small)) yield return ("edb save: a group's colour is read from the file, kept by a save that changes something else, and changed when it is (W78u, 2027-01-02)", () =>
        {
            var m = ProgramModel.Open(small);
            var e = new EdbEdits(m);
            foreach (var (name, k) in new[] { ("CUTA", 16711680), ("Group1", 65535), ("Mixed", 1234567) }) { e.AddGroup(name, [], []); e.SetGroupColour(name, k); }
            string first = Path.Combine(Path.GetTempPath(), $"cpm-groups-{Guid.NewGuid():N}.EDB"), second = first + "2.EDB";
            string Colours(StructuralModel s) => string.Join(" ", GroupDefs.Groups(s).Where(g => g.Name is "CUTA" or "Group1" or "Mixed").Select(g => g.Name + "=" + g.Color));
            try
            {
                File.WriteAllBytes(first, m.Write());
                var model = EdbSave.Open(first);
                Check(Colours(model) == "CUTA=Blue Group1=Yellow Mixed=1234567", Colours(model));
                var lines = model.Passthrough.First(r => r.Heading == GroupDefs.Heading).Lines;
                lines[lines.FindIndex(l => l.Contains("Group1", StringComparison.Ordinal))] = "  GROUP \"Group1\" COLOR \"Green\"";
                var saved = EdbSave.Save(first, model, second);
                Check(saved.Refused.Count == 0 && saved.Edits.Count == 1, string.Join("; ", saved.Refused.Concat(saved.Edits)));
                Check(Colours(EdbSave.Open(second)) == "CUTA=Blue Group1=Green Mixed=1234567", Colours(EdbSave.Open(second)));
                Check(!CsiProMax.E2k.E2kWriter.Write(model).Contains("COLOR  \"Blue\"", StringComparison.Ordinal), "ETABS's text has no colour of a group");
            }
            finally { File.Delete(first); File.Delete(second); }
        });

        if (File.Exists(Path.Combine(Tonight, "results", "E1", "E1.EDB")) && File.Exists(Path.Combine(Tonight, "bases", "00-base.EDB")))
            yield return ("edb edits: CPM-SP2 added multistory on 00-base is ETABS's own E1 record, and reads back as its row (2026-12-14)", () =>
            {
                var m = ProgramModel.Open(ProgramFile.Read(File.ReadAllBytes(Path.Combine(Tonight, "bases", "00-base.EDB"))));
                var e = new EdbEdits(m);
                e.AddSpandrelLabel("CPM-SP2");
                e.SetSpandrelMultistory("CPM-SP2", true);
                var ours = ProgramFile.Read(m.Write());
                var theirs = ProgramFile.Read(File.ReadAllBytes(Path.Combine(Tonight, "results", "E1", "E1.EDB")));
                Check(After(theirs.Data, "CPM-SP2").SequenceEqual(new byte[] { 1, 0xFF, 0xFF, 0xFF, 0xFF }), "E1's CPM-SP2 is not what this test learnt");
                Check(After(ours.Data, "CPM-SP2").SequenceEqual(After(theirs.Data, "CPM-SP2")), "CPM-SP2 differs from ETABS's E1");
                var read = EdbModel.Read(ours);
                Check(StructureExtras.Yes(StructureExtras.Get(read, StructureExtras.SpandrelTable, "CPM-SP2"), "MultiStory", false), "CPM-SP2 is not read back multistory");
                Check(!StructureExtras.Get(read, StructureExtras.SpandrelTable, "S1").Any(), "S1 has a row");
            });
    }
}
