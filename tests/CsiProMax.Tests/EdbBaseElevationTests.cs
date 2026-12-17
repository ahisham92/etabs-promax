using CsiProMax.ProgramFiles;

/// <summary>The base elevation (define_stories base_elevation) moves every story with the base, as ETABS 23.2's Story Data
/// form saved W12 (EdbEdits.BaseElevation.cs; FS18, the API's save, moved only the base and was refused before). Needs
/// CPM_TONIGHT (pc-captures/tonight/results) for E6.</summary>
static class EdbBaseElevationTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_TONIGHT") is not { Length: > 0 } tonight || !File.Exists(Path.Combine(tonight, "E6", "E6.EDB"))) yield break;
        yield return ("edb edits: the base elevation moves every story with it on E6, as W12 shows, or is refused by name", () =>
        {
            var model = ProgramModel.Open(Path.Combine(tonight, "E6", "E6.EDB"));
            static List<double> Levels(ProgramModel m) => m.Section(1).All("Story").Select(s => s.Field("Elevation")!.Double).ToList();
            var before = Levels(model);
            try { new EdbEdits(model).SetBaseElevation(before[^1] - 1000); }
            catch (InvalidDataException x) when (!x.Message.Contains("FS18")) { return; }
            var after = Levels(ProgramModel.Open(ProgramFile.Read(model.Write())));
            if (after.Count != before.Count || !after.Zip(before).All(p => Math.Abs(p.First - p.Second + 1000) < 1e-9)) throw new Exception(string.Join(" ", after));
        });
    }
}
