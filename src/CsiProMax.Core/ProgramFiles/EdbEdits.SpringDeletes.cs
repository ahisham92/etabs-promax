using static CsiProMax.ProgramFiles.RecordLayouts;
namespace CsiProMax.ProgramFiles;

/// <summary>
/// Deleting a point spring property in the .EDB without the program (every-option rerun 2026-12-15: define_spring delete
/// on 00-base and the run copy, "the file's line POINTSPRING "CPM-PSD" NONLINEARSPECOPTION "QUICK" ... is not written").
/// A joint names its point spring by its place in the list, counted from 1 (the low four bytes of its field 13, as
/// AddPointSpring and the reader keep it), so taking the last one out, with no joint on it, changes no other record: the
/// file is then the file before AddPointSpring added it. One a joint uses is refused by name, as the other definition
/// deletes are (EdbEdits.DefinitionDeletes.cs). One before the end moves the later places down one: ETABS 23.2's own save
/// RN9 (2026-12-23) deleted RN-PA before RN-PB, which a joint has, and the joint's place went from 2 to 1.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>Deletes a point spring property no joint uses.</summary>
    public void DeletePointSpring(string name)
    {
        var list = Model.Section(PropertiesSection).Field("PointSprings")?.Items ?? throw NoTemplate("the point spring list");
        var at = DefinitionAt(list, d => d.Field("Name")?.Text, name, "point spring");
        var joints = List(ObjectsSection, JointList, "joints");
        foreach (var j in joints)
            if (j.Items is { Count: > 13 } ji && ji[13].Kind == Kind.Double && ji[13].Bytes is { Length: >= 4 } b && BitConverter.ToInt32(b, 0) == at)
                throw Refused($"deleting point spring {name}, which a joint uses");
        RemoveLast(list, at, name, "point spring", () =>
        {
            foreach (var place in joints.Where(j => j.Items is { Count: > 13 } ji && ji[13].Kind == Kind.Double && ji[13].Bytes is { Length: >= 4 }).Select(j => j.Items![13]))
                if (BitConverter.ToInt32(place.Bytes!, 0) is var was && was > at) place.Bytes = [.. BitConverter.GetBytes(was - 1), .. place.Bytes![4..]];
        });
        // The first point spring made the list (AddFirstPointSpring, on a model with none): with the last one gone the
        // list is none again, as the file had it.
        if (list.Count == 0) Model.Section(PropertiesSection).Field("PointSprings")!.Items = null;
    }

    /// <summary>Deletes an area spring property. An area names it by its place in the list (Shell@30's field 32, SetAreaSpring),
    /// and the later places come down one, as ETABS 23.2 saved RN9 (2026-12-23: RN-AA deleted before RN-AB, which a floor has).
    /// An area still on it is left with none: the Engine takes it off, or gives it another, later in the same save. Until then
    /// a deleted area spring was refused ("the file's line AREASPRING ... is not written").</summary>
    public void DeleteAreaSpring(string name)
    {
        var field = Model.Section(PropertiesSection).Field("AreaSprings");
        var list = field?.Items ?? throw NoTemplate("the area spring list");
        var at = DefinitionAt(list, d => d.Field("Name")?.Text, name, "area spring");
        var places = List(ObjectsSection, ShellList, "areas").Select(a => a.Format == Safe20Shell || a.Format == 30 && (IsEtabsFile || IsSafe227)
            ? a.Items![32] : throw Refused($"deleting area spring {name} in a file whose areas are of another format")).ToList();
        list.RemoveAt(at - 1);
        foreach (var place in places)
            if (place.Number == at) place.Number = 0;
            else if (place.Number > at) place.Number--;
        if (list.Count == 0) field.Items = null;
        Changed();
    }
}
