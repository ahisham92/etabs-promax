using CsiProMax.ProgramFiles;

/// <summary>
/// Auto Fiber hinges on walls (Ahmed's PC, ETABS 23.2, WALLHINGE of 2026-12-31): a wall with a uniform rebar ratio and one with
/// a specified rebar layout. Until then no such file opened in the Engine.
/// </summary>
static class EdbWallHingeTests
{
    const string File1 = "/mnt/project-files/pc-captures/one-check/results/WALLHINGE/WH.EDB";

    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static void Refused(Action a, string word)
    {
        try { a(); } catch (Exception e) when (e.Message.Contains(word, StringComparison.Ordinal)) { return; }
        throw new Exception($"not refused with '{word}'");
    }

    public static IEnumerable<(string, Action)> All()
    {
        if (!File.Exists(File1)) yield break;
        yield return ("edb wall hinges: a file with fiber hinges on walls opens and is written back byte for byte", () =>
        {
            var m = ProgramModel.Open(File1);
            for (var i = 1; i <= 11; i++) m.Section(i);
            Check(ProgramFile.Read(m.Write()).Data.AsSpan().SequenceEqual(ProgramFile.Read(File.ReadAllBytes(File1)).Data), "the file written back is not the same");
            var made = m.Section(6).Items![11].Items!.Select(h => (Name: h.Field("Name")!.Text, N: h.Field("FiberHinge")!.Field("Fibers")!.Items!.Count, L: h.Field("FiberHinge")!.Field("Length")!.Double)).ToList();
            Check(made.SequenceEqual([("W1H1", 17, 3000.0), ("W2H1", 19, 3000.0)]), "the hinges are " + string.Join("; ", made));
        });
        yield return ("edb wall hinges: the .e2k names the walls whose hinges it leaves out, not hinges of the user's", () =>
        {
            var h = EdbModel.Read(ProgramFile.Read(File.ReadAllBytes(File1))).HingesOfFile!;
            Check(h.Properties.Count == 0 && h.Frames.SequenceEqual(["wall W1 at Story1", "wall W2 at Story1"]), $"{h.Properties.Count} properties; {string.Join("; ", h.Frames)}");
        });
        yield return ("edb wall hinges: a delete that would leave ETABS's fibers with the wrong wall or material is refused", () =>
        {
            Refused(() => new EdbEdits(ProgramModel.Open(File1)).DeleteArea("1"), "has hinges");
            Refused(() => new EdbEdits(ProgramModel.Open(File1)).DeleteMaterial("A416Gr270"), "A416Gr270");
        });
    }
}
