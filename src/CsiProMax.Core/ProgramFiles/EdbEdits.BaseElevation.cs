using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

public sealed partial class EdbEdits
{
    /// <summary>
    /// Define > Story Data's base elevation, as ETABS 23.2 saved FS18 of 2026-12-16 (E6 with Base from 0 to -1000 mm by
    /// Story.SetElevation). Only the base moves: its story record's elevation, every joint on the base (Z), the ends of the
    /// frames on them (curve Z, and the length of each frame that stretched), the edges of the areas on them, and each
    /// wall's tributary areas, area, perimeter, centre and polar moment worked again in its own plane. The other stories
    /// keep their records: ETABS's own text of FS18 still says Story1 HEIGHT 3000, and its joints stay where they were.
    /// The story guides (section 1, field 8) keep the base at its old level in FS18 too. A base raised to or above the story
    /// over it, and a link or tendon on a base joint, are refused: no save shows them.
    /// </summary>
    public void SetBaseElevation(double elevation)
    {
        var stories = Stories();
        if (stories.Count < 2) throw Refused("a base elevation in a model with no story over the base");
        if (!stories.All(s => Is(s, "Story", 3))) throw Refused("stories not of format 3, the one FS18 had");
        var number = stories.Count;
        var record = stories[^1];
        var delta = elevation - record.Field("Elevation")!.Double;
        if (delta == 0) return;
        if (elevation >= stories[^2].Field("Elevation")!.Double)
            throw Refused($"the base raised to {N(elevation)}, at or above story {stories[^2].Field("Name")?.Text}; FS18 lowered it");
        var joints = List(ObjectsSection, JointList, "joints");
        var onBase = Enumerable.Range(1, joints.Count).Where(i => joints[i - 1].Items![JStory].Number == number).ToHashSet();
        if (LinkJoints().FirstOrDefault(v => onBase.Contains((int)v.Number)) is { } link)
            throw Refused($"moving the base with a link on joint {joints[(int)link.Number - 1].Items![JName].Text}");
        if (Model.Section(ObjectsSection).Items is { Count: > EdbModel.TendonList } s4 && s4[EdbModel.TendonList].Items is { } tendons
            && tendons.FirstOrDefault(t => (t.Field("Joints")?.Items ?? []).Any(v => onBase.Contains((int)v.Number))) is { } tendon)
            throw Refused($"moving the base with tendon {tendon.Field("Name")?.Text} on it");
        MoveStories(stories, number, number, delta);
        Changed();
    }
}
