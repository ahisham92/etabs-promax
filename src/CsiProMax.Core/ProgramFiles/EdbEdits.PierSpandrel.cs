using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Pier and spandrel labels renamed or deleted (Define > Pier Labels, Spandrel Labels; 0.4.113 every-option test, bug 10,
/// Ehab 2026-12-07). A label is a WallPier@3 or WallSpandrel@3 record (a GUID, the name, two flags) in section 8's lists 9
/// and 10, and every object that carries one keeps the label's 1-based place in that list, never its name (R08: wall 240
/// moved from C4 to BT-P by its Pier field alone; SP1 and R33: a beam's spandrel in the upper half of its label slot). So
/// a rename is the name field alone. A delete is the exact opposite of the add ETABS saved (163 of series 3, R33, SP1: a
/// record put after the last), so only the last label, held by no wall, frame or pier design overwrite, is taken away.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>Gives pier label <paramref name="from"/> the name <paramref name="to"/>; its objects keep its place.</summary>
    public void RenamePierLabel(string from, string to) => RenameLabel(PierList, "WallPier", "pier", from, to);

    /// <summary>Gives spandrel label <paramref name="from"/> the name <paramref name="to"/>; its objects keep its place.</summary>
    public void RenameSpandrelLabel(string from, string to) => RenameLabel(SpandrelList, "WallSpandrel", "spandrel", from, to);

    void RenameLabel(int at, string cls, string kind, string from, string to)
    {
        var list = LabelList(at, cls, kind);
        if (list.Any(p => p.Field("Name")?.Text == to)) throw Refused($"a second {kind} label named {to}");
        var record = list.Find(p => p.Field("Name")?.Text == from) ?? throw new InvalidDataException($"The model has no {kind} label {from}.");
        SetText(record.Field("Name")!, to);
        Changed();
    }

    /// <summary>Takes away the last pier label when nothing holds it: no wall's Pier field, no frame's pier half of its
    /// label slot and no pier design overwrite names its place. A label in use, or one before others (whose places would
    /// all move), is named: no save of the program's own shows that.</summary>
    public void DeletePierLabel(string name)
    {
        var list = LabelList(PierList, "WallPier", "pier");
        var place = list.FindIndex(p => p.Field("Name")?.Text == name) + 1;
        if (place == 0) throw new InvalidDataException($"The model has no pier label {name}.");
        if (place != list.Count) throw Refused($"deleting pier label {name}, which is not the last pier label (every pier label after it would move up one place; the program's saves only add a label at the end)");
        if (list.Count == 1) throw Refused($"deleting pier label {name}, the model's only pier label (no save shows the list left empty)");
        foreach (var area in List(ObjectsSection, ShellList, "areas"))
            if (area.Field("Pier")?.Number == place) throw Refused($"deleting pier label {name}, which area {area.Items![SName].Text} still has");
        foreach (var frame in List(ObjectsSection, FrameList, "frames"))
            if (frame.Items is { } f && f.Count > LabelsAt(frame) && f[LabelsAt(frame)].Items is { Count: 6 } slots && slots[FPierSlot].Kind == Kind.Double
                && (BitConverter.ToInt64(slots[FPierSlot].Bytes) & 0xFFFFFFFF) == place)
                throw Refused($"deleting pier label {name}, which frame {f[FName].Text} still has");
        if (PierOverwrites(Model).Any(w => w.Field("PierNumber")?.Number == place)) throw Refused($"deleting pier label {name}, which has pier design overwrites");
        list.RemoveAt(place - 1);
        Changed();
    }

    List<Value> LabelList(int at, string cls, string kind) =>
        Model.Section(DesignSection).Items is { Count: > SpandrelList } design && design[at].Items is { } list && list.All(p => Is(p, cls, 3))
            ? list : throw NoTemplate($"the {kind} label list of format 3");
}
