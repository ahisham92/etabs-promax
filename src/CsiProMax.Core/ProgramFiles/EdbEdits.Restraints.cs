namespace CsiProMax.ProgramFiles;

/// <summary>Joint restraints other than fixed and pinned, as ETABS 23.2 Ultimate saved them (G07, 2026-12-14: a new
/// column C10 at new plan point 10, its base joint restrained with UZ only, G07b). The joint's JointRestraint record holds
/// the six flags (UX UY UZ RX RY RZ) and a code beside them: 32 fixed, 33 pinned (series 2), 35 UZ only (G07b). A set
/// whose code no save showed stays refused by name.</summary>
public sealed partial class EdbEdits
{
    static readonly string[] RestraintDofs = ["UX", "UY", "UZ", "RX", "RY", "RZ"];

    /// <summary>The code the program keeps beside the flags for this set of restrained directions, or null when no save of
    /// the program's own showed it.</summary>
    public static int? RestraintCode(IReadOnlySet<string> dofs)
    {
        var set = dofs.Select(d => d.ToUpperInvariant()).ToHashSet();
        if (set.SetEquals(RestraintDofs)) return 32;
        if (set.SetEquals(["UX", "UY", "UZ"])) return 33;
        if (set.SetEquals(["UZ"])) return 35;
        return null;
    }

    /// <summary>Restrains a joint in these directions (UX UY UZ RX RY RZ), or frees it when there are none.</summary>
    public void SetRestraint(string joint, IReadOnlySet<string> dofs)
    {
        var set = dofs.Select(d => d.ToUpperInvariant()).ToHashSet();
        if (set.Count == 0) { RemoveRestraint(joint); return; }
        var code = RestraintCode(set);
        if (code is 32 or 33) { SetRestraint(joint, code == 33); return; }
        // Only ETABS's own save showed the other codes; SAFE 20.1's file keeps its restraint otherwise (EdbEdits.Safe20).
        if (code is null || IsSafe20) throw Refused($"restraint {string.Join(" ", RestraintDofs.Where(set.Contains))} at joint {joint}; no save of the program's own shows its code yet");
        // Fixed first gives the record (copied from another restrained joint when the joint has none), then the flags.
        SetRestraint(joint, false);
        var restraint = Find(List(ObjectsSection, JointList, "joints"), JName, joint, "joint", "Joint", 8).Items![JRestraint];
        var flags = restraint.Items![2].Items!;
        for (var k = 0; k < 6; k++) flags[k].Number = set.Contains(RestraintDofs[k]) ? 1 : 0;
        restraint.Items[3].Number = code.Value;
        Changed();
    }
}
