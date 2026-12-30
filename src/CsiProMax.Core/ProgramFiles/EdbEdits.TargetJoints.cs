namespace CsiProMax.ProgramFiles;

/// <summary>
/// A joint taken out of a model with design optimization targets (Design > Set Lateral Displacement Targets, J04). A target names
/// its joint by its place in the joint list, as everything else in the file does, so a later joint's target moves down one and the
/// joint's own target goes with it. It was refused until 2026-12-30; no save of ETABS's own shows it, so the save says not proven.
/// </summary>
public sealed partial class EdbEdits
{
    void TargetsLeaveJoint(string what, int number) => TargetsFollow(true, n => n == number ? 0 : n > number ? n - 1 : n, what);
}
