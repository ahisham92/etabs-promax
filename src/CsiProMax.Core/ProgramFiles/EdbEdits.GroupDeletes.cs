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
        if (!IsSafe20) { DeleteLastGroup(name); return; }
        var groups = List(GroupsSection, 0, "groups");
        var group = groups.FirstOrDefault(g => g.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no group {name}.");
        if (groups.Any(g => !Is(g, "Group", 5) || g.Items!.Count <= 45)) throw Refused($"deleting group {name} from groups of another format than SAFE 20.1's 5");
        if (group.Field("IsAll")?.Number == 1) throw Refused($"deleting group {name}, the group of everything");
        if (groups.IndexOf(group) != groups.Count - 1) throw Refused($"deleting group {name}, which has groups after it (SAFE 20.1's own save deleted the last group)");
        groups.Remove(group);
        foreach (var g in groups) g.Items![45].Number = groups.Count;
        Changed();
    }

    /// <summary>
    /// An ETABS group deleted (define_group with "was" renames by deleting and adding again; every-option run 2026-12-15):
    /// ETABS 23.2's groups hold their members' places and no count of the groups (00-base's All and E1's fourteen added
    /// groups, field 45 0 in each), and AddGroup appends one record and changes nothing else. So the last group, which no
    /// section cut takes by its place, is taken out and the file is the one before it was added. A group with groups after
    /// it is refused by name: their places would move, and no save shows that.
    /// </summary>
    void DeleteLastGroup(string name)
    {
        var groups = List(GroupsSection, 0, "groups");
        var group = groups.FirstOrDefault(g => g.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no group {name}.");
        if (group.Field("IsAll")?.Number == 1) throw Refused($"deleting group {name}, the group of everything");
        if (!Is(group, "Group", GroupFormat)) throw Refused($"deleting group {name} of another format than {GroupFormat}");
        var at = groups.IndexOf(group) + 1;
        if (at != groups.Count) throw Refused($"deleting group {name}, which has groups after it (their places would move, and no save shows that)");
        foreach (var cut in Model.Section(GroupsSection).Field("SectionCuts")?.Items ?? [])
            if (cut.Items is { Count: > 5 } c && c[5].Number == at) throw Refused($"deleting group {name}, which section cut {c[1].Text} is made of");
        groups.Remove(group);
        Changed();
    }
}
