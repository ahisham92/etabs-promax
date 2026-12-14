using CsiProMax.Model;
using CsiProMax.ProgramFiles;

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
