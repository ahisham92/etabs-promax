using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

public sealed partial class EdbEdits
{
    /// <summary>
    /// Define > Story Data's base elevation (define_stories base_elevation, STORY "Base" ELEV). ETABS's API save FS18 of
    /// 2026-12-16 (Story.SetElevation on E6) moved only the base, so its stories then read lower than their joints; the
    /// Engine moves every story with the base. ETABS 23.2's own save W12 (FINALSAVES2, 2026-12-17: 00-base, Story Data form,
    /// base 0 to -1000 mm) does what the Engine does: every story's elevation, every joint's Z and the ends of the frames
    /// and the edges of the areas on them, and each tower's story guides go down by 1000, the heights stay. That is SetStoryHeight's move with the base
    /// included and no height changed (EdbEdits.MoveStories), so it is written that way.
    /// </summary>
    public void SetBaseElevation(double elevation)
    {
        var stories = Stories();
        if (stories.Count == 0) throw NoTemplate("a story");
        var bottom = stories[^1];
        var delta = elevation - bottom.Field("Elevation")!.Double;
        if (delta == 0) return;
        var old = stories.ToDictionary(st => st.Field("Name")!.Text, st => st.Field("Elevation")!.Double);
        MoveStories(bottom.Field("Name")!.Text, 0, delta);
        // Each tower's story guides (field 8: a Guide per story, its elevation a double in bytes 8 to 15 of field 2) went
        // down with their stories in W12.
        foreach (var tower in Model.Section(1).All("Tower"))
            foreach (var guide in tower.Items is { Count: > 8 } t && t[8].Items is { } guides ? guides : [])
                if (guide.Class == "Guide" && guide.Items is { Count: > 2 } g && g[0].Kind == Kind.Text && old.TryGetValue(g[0].Text, out var was)
                    && g[2].Bytes is { Length: >= 16 } b && BitConverter.ToDouble(b, 8) == was)
                    BitConverter.TryWriteBytes(b.AsSpan(8), was + delta);
        Changed();
    }
}
