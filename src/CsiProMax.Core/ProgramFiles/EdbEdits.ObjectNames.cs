namespace CsiProMax.ProgramFiles;

/// <summary>An object's unique name changed in its Information form, where the program lets it be typed over (Ahmed 2026-12-26).</summary>
public sealed partial class EdbEdits
{
    /// <summary>Gives objects the names asked for, all at once, so two may swap. The name is the "Name" of the object's own
    /// record, and other records say which object they mean by its place, not its name. No two objects of a kind share one.</summary>
    public void NameObjects(IReadOnlyDictionary<EdbObjectIds.Key, string> names)
    {
        var all = EdbModel.ObjectRecords(Model);
        foreach (var (key, name) in names)
        {
            var record = all.FirstOrDefault(x => x.Key == key).Record ?? throw new InvalidDataException($"The model has no {key.Kind.ToString().ToLowerInvariant()} {key.Label} at {key.Story}.");
            SetText(record.Field("Name")!, name);
        }
        foreach (var kind in all.GroupBy(x => x.Key.Kind))
            if (kind.GroupBy(x => x.Record.Field("Name")!.Text, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } twice)
                throw Refused($"unique name {twice.Key} on two {kind.Key.ToString().ToLowerInvariant()}s");
        Changed();
    }

    /// <summary>Marks a joint special, kept with nothing connected to it, or takes the mark off (the joint's field 15, the
    /// .e2k's USERJOINT, as the program sets it for a joint drawn on its own).</summary>
    public void SetSpecialJoint(string joint, bool special)
    {
        Find(List(ObjectsSection, JointList, "joints"), JName, joint, "joint", "Joint", 8).Items![JUserJoint].Number = special ? 1 : 0;
        Changed();
    }
}
