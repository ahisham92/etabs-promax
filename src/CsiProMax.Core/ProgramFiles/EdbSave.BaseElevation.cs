using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

public static partial class EdbSave
{
    /// <summary>The base's elevation (define_stories base_elevation, STORY "Base" ELEV) goes to EdbEdits.SetBaseElevation,
    /// which moves the base and every story with it as ETABS 23.2's form did (W12). Only when
    /// the base is the same story in both; the other stories' heights are their own steps.</summary>
    static void BaseElevationPlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do)
    {
        // Each tower has a base of its own.
        for (var i = 0; i < now.Stories.Count; i++)
        {
            if (!now.IsBase(i) || was.StoryIndex(now.Stories[i].Name) is not (>= 0 and var at) || !was.IsBase(at) || was.Stories[at].Elevation == now.Stories[i].Elevation) continue;
            var elevation = now.Stories[i].Elevation;
            Do($"base {now.Stories[i].Name} elevation {N(elevation)}", e => e.SetBaseElevation(elevation));
        }
    }
}
