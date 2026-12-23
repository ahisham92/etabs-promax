namespace CsiProMax.ProgramFiles;

/// <summary>
/// A joint taken out of a model with design optimization targets (Design > Set Lateral Displacement Targets and Set Time
/// Period Targets, J03 and J04). A displacement target names its joint by its place in the joint list; a time period
/// target names a modal case and a mode, no joint. No save of ETABS's own shows a joint taken out before a target's
/// joint, so that stays refused; a joint after every target's joint leaves every target record as it was, and goes
/// (every-command rerun on 00-base, 2026-12-15: delete_objects of column C12 refused, its joints after target joint 28).
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>Refuses taking out joint <paramref name="number"/> (its place counted from 1) when a displacement target
    /// names it or a joint after it: their places would change, and how ETABS renumbers them is not captured.</summary>
    void RefuseWithTargetJoints(string what, int number)
    {
        var (displacements, _) = TargetLists(Model);
        var places = displacements.Select(d => d.Field("Joint")?.Number).ToList();
        if (places.Any(p => p is null)) throw Refused($"{what} in a model with displacement targets of a layout not known");
        if (places.Any(p => p >= number))
            throw Refused($"{what} at or before the joint of a lateral displacement target (place {string.Join(", ", places.Where(p => p >= number))}); how ETABS renumbers the targets is not captured by any save of its own");
    }
}
