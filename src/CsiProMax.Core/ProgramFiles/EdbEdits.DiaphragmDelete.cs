using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A diaphragm deleted (define_diaphragm delete: D1 of the seventeen on Ahmed's run copy, 2026-12-23): the
/// opposite of <see cref="AddDiaphragm"/> (24 of series 2), its record and its entry in each story's per-diaphragm lists
/// taken out, but not in the base's, which ETABS leaves as they were (RN3). Floors, joints and user loads name a diaphragm by its place, so a later one moves down one wherever it is
/// named, as ETABS 23.2 did when it deleted RN-DA before RN-DB, which a floor is on (RN3, 2026-12-23). What is on the deleted one
/// is left with none, as an engineer frees the floors first (Ahmed 2026-12-24); its user loads are written anew by the pattern's own step.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>An automatic seismic load can list eccentricities of its own per story and diaphragm (Overwrite Eccentricities).
    /// Which number of the list is which is not proven yet, so an edit that renumbers stories or diaphragms is refused where one
    /// is there, rather than leaving it on the wrong one (F4, 2027-01-02).</summary>
    static void NoEccentricityList(Value seismic)
    {
        if (seismic.Field("EccOverrides")?.Items is { Count: > 0 }) throw Refused("an automatic seismic load with eccentricities of its own per diaphragm");
    }

    public void DeleteDiaphragm(string name)
    {
        foreach (var a in Model.Section(LoadsSection).All("AutoSeismicLoad")) NoEccentricityList(a);
        var diaphragms = Model.Section(1).Items![DiaphragmList].Items ?? throw NoTemplate("the diaphragm list");
        var at = DefinitionAt(diaphragms, d => d.Field("Name")?.Text, name, "diaphragm");
        var stories = Stories();
        foreach (var story in stories.SkipLast(1))
            for (var k = StoryDiaphragmFirst; k <= StoryDiaphragms; k++)
                if (!Is(story, "Story", 3) || story.Items![k].Items?.Count != diaphragms.Count) throw NoTemplate($"story {story.Field("Name")?.Text}'s list {k} with one entry per diaphragm");
        var areas = ItemsAt(ObjectsSection, ShellList).Select(a => a.Field("Diaphragm")).OfType<Value>().ToList();
        var joints = ItemsAt(ObjectsSection, JointList).Where(j => j.Items is { Count: > JDiaphragm } && j.Items[JDiaphragm].Kind == Kind.Double).Select(j => j.Items![JDiaphragm]).ToList();
        var loads = Model.Section(LoadsSection).All("UserLateralLoadSet").Where(r => r.Items is { Count: > 3 } && r.Items[3].Kind == Kind.List).SelectMany(r => r.Items![3].Items ?? []).ToList();
        static int Place(Value joint) => BitConverter.ToInt32(joint.Bytes, 0);

        // IU2 (2026-12-24) had a floor on the deleted one: left with none.
        if (loads.Exists(d => d.Number == at) || joints.Exists(j => Place(j) == at)) NotProvenInEtabs($"diaphragm {name} deleted while joints or user loads have it");
        // The last one stays as a new model's D1, with its one entry in each story (LeftAsNew).
        var only = LeftAsNew(diaphragms, "diaphragm", name, "D1");
        if (!only) diaphragms.RemoveAt(at - 1);
        foreach (var story in stories)
        {
            if (!only && story != stories[^1]) for (var k = StoryDiaphragmFirst; k <= StoryDiaphragms; k++) story.Items![k].Items!.RemoveAt(at - 1);
            foreach (var d in story.Items![StoryDiaphragms].Items ?? []) if (Is(d, "StoryDiaphragm", 1)) { d.Items![0].Number = 0; d.Items[1].Number = 1; d.Items[2].Items = null; }
        }
        foreach (var d in areas) if (d.Number == at) d.Number = 0; else if (d.Number > at) d.Number--;
        foreach (var d in loads) if (d.Number == at) d.Number = 0; else if (d.Number > at) d.Number--;
        // The low four bytes hold the place; the high four stay as they are.
        foreach (var j in joints) if (Place(j) == at) j.Bytes = [0, 0, 0, 0, .. j.Bytes[4..]]; else if (Place(j) > at) j.Bytes = [.. BitConverter.GetBytes(Place(j) - 1), .. j.Bytes[4..]];
        Changed();
    }
}
