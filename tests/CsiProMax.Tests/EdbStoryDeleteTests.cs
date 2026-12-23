using System.Text.Json;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// A story deleted by the Engine's own Story Data (define_stories) and saved into the .EDB, top, middle and lowest, on Ahmed's
/// run copy and on 00-base (Ahmed 2026-12-23): written with nothing refused, and the file read back is the model the Engine
/// has. S04 and S05 (EdbSaveObjects2Tests) hold the top and a middle one against ETABS's own saves; no save of ETABS's shows
/// the lowest, and the save says so. Needs the big-test folder (CPM_BIG_TEST; CPM_00_BASE names 00-base when it is elsewhere).
/// </summary>
static class EdbStoryDeleteTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_BIG_TEST") is not { Length: > 0 } folder) yield break;
        var small = Environment.GetEnvironmentVariable("CPM_00_BASE") is { Length: > 0 } named ? named : Path.Combine(folder, "models", "etabs-small-00-base.EDB");
        foreach (var (file, of) in new[] { (small, "00-base"), (Path.Combine(folder, "models", "run-copy.EDB"), "the run copy") })
            foreach (var which in new[] { "top", "middle", "lowest" })
                if (File.Exists(file))
                    yield return ($"edb story delete: the {which} story of {of}, by Story Data", () => Delete(file, which));
    }

    static void Delete(string file, string which)
    {
        var work = Path.Combine(Path.GetTempPath(), $"cpm-story-delete-{Guid.NewGuid():N}.EDB");
        var dir = Directory.CreateTempSubdirectory("cpm-story-delete-").FullName;
        File.Copy(file, work);
        try
        {
            var engine = new OfflineEtabs((ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model);
            var stories = engine.Model.Stories.Skip(1).ToList();
            var gone = which == "top" ? stories[^1] : which == "lowest" ? stories[0] : stories[stories.Count / 2];
            var ctx = new FieldContext(CsiProgram.Etabs, dir, engine);
            ctx.Offer(HandTools.All);
            ctx.Tool("define_stories", JsonSerializer.Serialize(new { stories = stories.Where(s => s != gone).Select(s => new { name = s.Name, was = s.Name, height = s.Height }) }));
            Check(ctx.Steps.All(s => s.Ok), string.Join("; ", ctx.Steps.Where(s => !s.Ok).Select(s => s.Name + ": " + s.Detail)));
            // The save takes out of the model what the file lost with the deleted objects, so what must stay is counted first.
            var supports = engine.Model.PointAssigns.Where(p => p.Restraint is { Length: > 0 } && EdbSave.StandsAt(engine.Model, p.Point, p.Story)).Select(p => $"{p.Point}@{p.Story} {p.Restraint}").Order().ToList();
            var output = work + ".out.EDB";
            var r = EdbSave.Save(work, engine.Model, output);
            Check(r.Written, $"{gone.Name} not written: " + string.Join(" | ", r.Refused.Take(60)));
            Check(r.Refused.Count == 0, $"{gone.Name} refused: " + string.Join(" | ", r.Refused.Take(60)));
            var back = EdbSave.Open(output);
            Check(back.Stories.All(s => s.Name != gone.Name) && back.Stories.Count == stories.Count, "stories: " + string.Join(", ", back.Stories.Select(s => s.Name)));
            var left = EdbSave.Differences(back, engine.Model).Where(d => !d.Contains("File saved as")).ToList();
            Check(left.Count == 0, $"{left.Count} differences: " + string.Join(" | ", left.Take(8)));
            var lost = supports.Except(back.PointAssigns.Where(p => p.Restraint is { Length: > 0 }).Select(p => $"{p.Point}@{p.Story} {p.Restraint}")).ToList();
            Check(supports.Count > 0 && lost.Count == 0, $"{lost.Count} of {supports.Count} supports lost: " + string.Join(", ", lost.Take(5)));
            if (which == "lowest") Check(r.Unproven?.Any(u => u.Contains("lowest story")) == true, "the lowest story is not said to be not proven");
        }
        finally
        {
            foreach (var f in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(work) + "*")) File.Delete(f);
            Directory.Delete(dir, true);
        }
    }
}
