using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

public sealed partial class EdbEdits
{
    /// <summary>
    /// A tendon names its joints by number (field Joints), as a frame does. When a joint before them goes, theirs go down
    /// one, as ETABS 23.2 saved FS23 of 2026-12-16 (W01-tendon, column C5 deleted: CPM-TEN's joints 4788 and 4789 became
    /// 4787 and 4788). The tendon's other changes in FS23 (the first two flags of field 6 and a -0 in its detailed losses)
    /// come with any save of that file (FS22, a save with nothing changed, shows them too), so they are not the delete's.
    /// A joint a tendon stands on is not taken out: no save shows ETABS doing that.
    /// </summary>
    void RenumberTendonJoints(List<Value> joints, int number)
    {
        if (Model.Section(ObjectsSection).Items is not { Count: > EdbModel.TendonList } s4 || s4[EdbModel.TendonList].Items is not { } tendons) return;
        var lists = tendons.Select(t => (Tendon: t, Joints: t.Field("Joints")?.Items ?? [])).ToList();
        if (lists.FirstOrDefault(t => t.Joints.Any(v => v.Number == number)) is { Tendon: { } on })
            throw Refused($"removing joint {joints[number - 1].Items![JName].Text}, which tendon {on.Field("Name")?.Text} stands on");
        foreach (var v in lists.SelectMany(t => t.Joints)) if (v.Number > number) v.Number--;
    }
}
