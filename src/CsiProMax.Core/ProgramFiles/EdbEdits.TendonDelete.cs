using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A tendon deleted (the every-option rerun of 2026-12-16: draw_tendon delete was refused, "deleting tendon CPM-TN6 is not
/// written into the .EDB by the Engine yet"). Learnt from ETABS 23.2's own save W06 (FINALSAVES2, 2026-12-17): W01-tendon
/// with CPM-TEN selected and Edit > Delete. The tendon record goes from the list (none left: the list is empty, no items,
/// as a model that never had a tendon keeps it); its joints stay where they are, each joint's list of connected objects
/// loses the tendon (object kind 12, its place from 1) and its count goes down; a joint left with nothing connected has
/// empty lists and count 0, as W06's 4788 and 4789. Tendons after it go down one place in the joints' lists, as frames do
/// when a frame before them goes.
/// </summary>
public sealed partial class EdbEdits
{
    public void DeleteTendon(string name, string story)
    {
        var storyPlace = Stories().FindIndex(s => s.Field("Name")!.Text == story) + 1;
        var holder = Model.Section(ObjectsSection).Items is { Count: > EdbModel.TendonList } s4 && s4[EdbModel.TendonList].Kind == Kind.List
            ? s4[EdbModel.TendonList] : throw new InvalidDataException($"Section {ObjectsSection} has no list of tendons where the program keeps it.");
        var tendons = holder.Items ?? [];
        var at = tendons.FindIndex(t => t.Field("Name")?.Text == name && (storyPlace == 0 || t.Field("Story")?.Number == storyPlace));
        if (at < 0) throw new InvalidDataException($"The model has no tendon {name} at {story}.");
        var number = at + 1;
        foreach (var joint in List(ObjectsSection, JointList, "joints"))
        {
            var (types, numbers) = Connections(joint);
            if (types.Items is not { } ty || numbers.Items is not { } nu || ty.Count != nu.Count) continue;
            var removed = false;
            for (var k = ty.Count - 1; k >= 0; k--)
            {
                if (ty[k].Number != TendonObject) continue;
                if (nu[k].Number > number) { nu[k].Number--; continue; }
                if (nu[k].Number != number) continue;
                ty.RemoveAt(k);
                nu.RemoveAt(k);
                removed = true;
                joint.Items![JConnected].Number = ty.Count;
            }
            if (removed && ty.Count == 0) { types.Items = null; numbers.Items = null; }
        }
        tendons.RemoveAt(at);
        if (tendons.Count == 0) holder.Items = null;
        Changed();
    }
}
