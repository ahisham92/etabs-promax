using CsiProMax.ProgramFiles;

/// <summary>The base elevation (define_stories base_elevation) is refused by name, not dropped as a change with no step:
/// ETABS 23.2's FS18 moves only the base, the Engine every story (EdbEdits.BaseElevation.cs). Needs CPM_TONIGHT
/// (pc-captures/tonight/results) for E6.</summary>
static class EdbBaseElevationTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_TONIGHT") is not { Length: > 0 } tonight || !File.Exists(Path.Combine(tonight, "E6", "E6.EDB"))) yield break;
        yield return ("edb edits: the base elevation is refused by name, as FS18 moves only the base", () =>
        {
            var model = ProgramModel.Open(Path.Combine(tonight, "E6", "E6.EDB"));
            try { new EdbEdits(model).SetBaseElevation(-1000); }
            catch (InvalidDataException x) when (x.Message.Contains("FS18")) { return; }
            throw new Exception("not refused");
        });
    }
}
