using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>Unique names typed, and joints made special or not, in the Information forms, given last, when every object has its label and story in the file.</summary>
public static partial class EdbSave
{
    static void UniqueNameSteps(StructuralModel target, EdbModel.ObjectNames names, Action<string, Action<EdbEdits>> Do)
    {
        var given = new Dictionary<EdbObjectIds.Key, string>();
        void Take(EdbObjectIds.Kind kind, string label, Assign a, Dictionary<(string, string), string> file)
        {
            if (a.UniqueName is { Length: > 0 } name && file.GetValueOrDefault((label, a.Story)) != name) given[new(kind, label, a.Story)] = name;
        }
        foreach (var a in target.PointAssigns) Take(EdbObjectIds.Kind.Joint, a.Point, a, names.Joints);
        foreach (var a in target.LineAssigns) Take(EdbObjectIds.Kind.Frame, a.Label, a, names.Frames);
        foreach (var a in target.AreaAssigns) Take(EdbObjectIds.Kind.Shell, a.Label, a, names.Areas);
        // Before the names: a joint is found by the name the file has.
        foreach (var a in target.PointAssigns)
            if (a.Special is { } special && names.Joints.TryGetValue((a.Point, a.Story), out var joint))
                Do($"joint {a.Point} at {a.Story}: {(special ? "" : "not ")}a special joint{NotProvenMark}", e => e.SetSpecialJoint(joint, special));
        if (given.Count > 0) // no save of the program's own shows a name typed over
            Do($"unique name of {string.Join(", ", given.Take(6).Select(g => $"{g.Key.Label} at {g.Key.Story}: {g.Value}"))}{(given.Count > 6 ? $" and {given.Count - 6} more" : "")}{NotProvenMark}", e => e.NameObjects(given));
    }
}
