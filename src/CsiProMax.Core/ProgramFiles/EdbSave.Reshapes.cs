using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

public static partial class EdbSave
{
    /// <summary>
    /// A floor or wall the file has that the Engine kept under its label with other corners: reshaped (reshape_object on a
    /// floor's corner or a wall's end) or reversed (its corners the other way round). No save of the program's own shows
    /// either (the joint-moves saves M00-M03 and edits 06 move a beam's end and a lone joint, not an area's corner), so
    /// each is said by name instead of being called "nothing to save" (0.4.113 every-option test on 00-base, bugs 18 and
    /// 19, Ehab 2026-12-07).
    /// </summary>
    static List<string> AreaReshapes(StructuralModel was, StructuralModel now, EdbModel.ObjectNames names)
    {
        var said = new List<string>();
        foreach (var a in now.Areas)
        {
            if (was.Areas.Find(x => x.Label == a.Label) is not { } w || w.Kind != a.Kind) continue;
            var stories = now.AreaAssigns.Where(x => x.Label == a.Label && names.Areas.ContainsKey((a.Label, x.Story))).Select(x => x.Story).ToList();
            if (stories.Count == 0 || w.PointNames.SequenceEqual(a.PointNames) && w.StoriesBelow.SequenceEqual(a.StoriesBelow)) continue;
            var on = string.Join(", ", stories);
            var reversed = w.PointNames.Count == a.PointNames.Count && w.PointNames.Order(StringComparer.Ordinal).SequenceEqual(a.PointNames.Order(StringComparer.Ordinal));
            said.Add(reversed
                ? $"reversing {(a.Kind == AreaKind.Wall ? "wall" : "area")} {a.Label} at {on} (its corners the other way round) is not written into the .EDB by the Engine yet: no save of the program's own shows an area reversed"
                : $"reshaping {(a.Kind == AreaKind.Wall ? "wall" : "area")} {a.Label} at {on} (its corners {string.Join(" ", w.PointNames)} now {string.Join(" ", a.PointNames)}) is not written into the .EDB by the Engine yet: no save of the program's own shows an area's corner or a wall's end moved");
        }
        return said;
    }
}
