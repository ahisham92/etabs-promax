namespace CsiProMax.ProgramFiles;

/// <summary>A group deleted from SAFE 20.1's own file, as SAFE 20.1 deleted PunchingCheck from its RC-PN example
/// (GroupDef.Delete, Ehab's group-delete.FDB, branch ehab/safe20-own-saves, 2026-12-14; he handed group deletes to us on
/// issue 784). A group renamed comes from his window save group-rename-form.FDB (Define > Group Definitions, 2026-12-15).</summary>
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
        if (groups.Any(g => !Is(g, "Group", 5) || g.Items!.Count <= 45)) throw Refused($"deleting group {name} from groups of another format than SAFE's");
        if (group.Field("IsAll")?.Number == 1) throw Refused($"deleting group {name}, the group of everything");
        if (groups.IndexOf(group) != groups.Count - 1) throw Refused($"deleting group {name}, which has groups after it (SAFE 20.1's own save deleted the last group)");
        groups.Remove(group);
        foreach (var g in groups) g.Items![45].Number = groups.Count;
        Changed();
    }

    /// <summary>
    /// Renames a group in place, as SAFE 20.1's own Define > Group Definitions did when Ehab renamed PunchingCheck CPM-GR
    /// (group-rename-form.FDB, 2026-12-15): the Name field of its section 7 record alone changed; its GUID, colour, design
    /// switches and 16 joints and 16 frames were kept. A group whose old name is also written anywhere else in the file
    /// (where something may call it by name) is refused by name, as are the group of everything, a name taken, and any
    /// file other than SAFE 20.1's.
    /// </summary>
    public void RenameGroup(string from, string to)
    {
        if (!IsSafe20 && !IsSafe227) throw Refused($"renaming group {from}: group renames are written only into SAFE 20.1's own file yet");
        var groups = List(GroupsSection, 0, "groups");
        var group = groups.FirstOrDefault(g => g.Field("Name")?.Text == from) ?? throw new InvalidDataException($"The model has no group {from}.");
        if (!Is(group, "Group", IsSafe227 ? 7 : 5)) throw Refused($"renaming group {from}, a group record of another format than SAFE's");
        if (group.Field("IsAll")?.Number == 1) throw Refused($"renaming group {from}, the group of everything");
        if (string.IsNullOrWhiteSpace(to) || groups.Any(g => string.Equals(g.Field("Name")?.Text, to, StringComparison.OrdinalIgnoreCase)))
            throw Refused($"renaming group {from} to {to}: that name is empty or another group has it");
        var name = group.Field("Name")!;
        for (var s = 1; s <= Model.SectionCount; s++)
            if (Texts(Model.Section(s)).Any(v => !ReferenceEquals(v, name) && v.Text == from))
                throw Refused($"renaming group {from}: its name is also written in section {s} of the file (no save shows what a rename does there)");
        SetText(name, to);
        Changed();
    }

    static IEnumerable<Value> Texts(Value v)
    {
        if (v.Items is { } items) { foreach (var i in items) foreach (var t in Texts(i)) yield return t; }
        else if (v.Text is not null) yield return v;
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
        if (PerformanceChecks().Find(c => c.Field("Group")?.Number == at) is { } check) throw Refused($"deleting group {name}, which performance check {check.Field("Name")!.Text} takes");
        groups.Remove(group);
        Changed();
    }
}
