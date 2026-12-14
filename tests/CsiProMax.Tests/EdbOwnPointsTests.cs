/// <summary>A joint on one of ETABS's own points (byte 11 of its point record) has no POINTASSIGN line, as ETABS 23.2's own
/// text of Ahmed's run copy has none for its 16 diaphragm joints (41, 396, 399...). Needs CPM_BIG_TEST (the big-test
/// folder: models/run-copy.EDB and etabs-saves/run-copy/R00-resave-unchanged.$et).</summary>
static class EdbOwnPointsTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_BIG_TEST") is not { Length: > 0 } big || !File.Exists(Path.Combine(big, "etabs-saves", "run-copy", "R00-resave-unchanged.$et"))) yield break;
        yield return ("edb read: the run copy's joint assignments are ETABS's own lines, without its diaphragm joints (0.4.115 every-command test)", () =>
        {
            var text = CsiProMax.E2k.E2kWriter.Write(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(Path.Combine(big, "models", "run-copy.EDB"))!.Model);
            static List<string> Assigns(string t) => t.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("POINTASSIGN ", StringComparison.Ordinal)).ToList();
            var ours = Assigns(text);
            var theirs = Assigns(File.ReadAllText(Path.Combine(big, "etabs-saves", "run-copy", "R00-resave-unchanged.$et")));
            if (ours.Count != theirs.Count) throw new Exception($"{ours.Count} joint assignment lines, ETABS's own text has {theirs.Count}");
            if (ours.Any(l => l.StartsWith("POINTASSIGN  \"41\"", StringComparison.Ordinal))) throw new Exception("diaphragm joint 41 read in");
        });
    }
}
