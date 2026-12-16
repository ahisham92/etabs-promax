using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

public static partial class EdbSave
{
    /// <summary>The base's elevation (define_stories base_elevation, STORY "Base" ELEV) goes to EdbEdits.SetBaseElevation,
    /// which refuses it by name (FS18 moves only the base); before, it was named only as a change with no step. Only when
    /// the base is the same story in both; the other stories' heights are their own steps.</summary>
    static void BaseElevationPlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do)
    {
        if (was.Stories.Count == 0 || now.Stories.Count == 0) return;
        var (a, b) = (was.Base, now.Base);
        if (a.Name != b.Name || a.Elevation == b.Elevation) return;
        var elevation = b.Elevation;
        Do($"base {b.Name} elevation {N(elevation)}", e => e.SetBaseElevation(elevation));
    }
}
