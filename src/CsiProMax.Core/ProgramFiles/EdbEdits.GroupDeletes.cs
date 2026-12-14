namespace CsiProMax.ProgramFiles;

/// <summary>A group deleted from SAFE 20.1's own file, as SAFE 20.1 deleted PunchingCheck from its RC-PN example
/// (GroupDef.Delete, Ehab's group-delete.FDB, branch ehab/safe20-own-saves, 2026-12-14; he handed group deletes to us on
/// issue 784).</summary>
public sealed partial class EdbEdits
{
    /// <summary>
    /// Deletes a group, its objects kept: SAFE 20.1 took the group's record out of section 7's list and set field 45 of
    /// every group left to the number of groups (2 to 1); nothing else in the file changed. That save deleted the last
    /// group, so a group with groups after it (whose places would move) is refused by name, as are the group of
    /// everything and any file other than SAFE 20.1's.
    /// </summary>
    public void DeleteGroup(string name)
    {
        if (!IsSafe20) throw Refused($"deleting group {name}: group deletes are written only into SAFE 20.1's own file yet");
        var groups = List(GroupsSection, 0, "groups");
        var group = groups.FirstOrDefault(g => g.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no group {name}.");
        if (groups.Any(g => !Is(g, "Group", 5) || g.Items!.Count <= 45)) throw Refused($"deleting group {name} from groups of another format than SAFE 20.1's 5");
        if (group.Field("IsAll")?.Number == 1) throw Refused($"deleting group {name}, the group of everything");
        if (groups.IndexOf(group) != groups.Count - 1) throw Refused($"deleting group {name}, which has groups after it (SAFE 20.1's own save deleted the last group)");
        groups.Remove(group);
        foreach (var g in groups) g.Items![45].Number = groups.Count;
        Changed();
    }
}
