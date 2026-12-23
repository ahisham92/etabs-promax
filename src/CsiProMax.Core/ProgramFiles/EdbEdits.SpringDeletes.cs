using static CsiProMax.ProgramFiles.RecordLayouts;
namespace CsiProMax.ProgramFiles;

/// <summary>
/// Deleting a point spring property in the .EDB without the program (every-option rerun 2026-12-15: define_spring delete
/// on 00-base and the run copy, "the file's line POINTSPRING "CPM-PSD" NONLINEARSPECOPTION "QUICK" ... is not written").
/// A joint names its point spring by its place in the list, counted from 1 (the low four bytes of its field 13, as
/// AddPointSpring and the reader keep it), so taking the last one out, with no joint on it, changes no other record: the
/// file is then the file before AddPointSpring added it. One before the end, or one a joint uses, is refused by name, as
/// the other definition deletes are (EdbEdits.DefinitionDeletes.cs).
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>Deletes the last point spring property, which no joint uses.</summary>
    public void DeletePointSpring(string name)
    {
        var list = Model.Section(PropertiesSection).Field("PointSprings")?.Items ?? throw NoTemplate("the point spring list");
        var at = DefinitionAt(list, d => d.Field("Name")?.Text, name, "point spring");
        foreach (var j in List(ObjectsSection, JointList, "joints"))
            if (j.Items is { Count: > 13 } ji && ji[13].Kind == Kind.Double && ji[13].Bytes is { Length: >= 4 } b && BitConverter.ToInt32(b, 0) == at)
                throw Refused($"deleting point spring {name}, which a joint uses");
        RemoveLast(list, at, name, "point spring");
        // The first point spring made the list (AddFirstPointSpring, on a model with none): with the last one gone the
        // list is none again, as the file had it.
        if (list.Count == 0) Model.Section(PropertiesSection).Field("PointSprings")!.Items = null;
    }
}
