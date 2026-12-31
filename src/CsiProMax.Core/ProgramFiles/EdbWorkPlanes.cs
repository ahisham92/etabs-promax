using static CsiProMax.ProgramFiles.RecordLayouts;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// ETABS's working planes (Draw > Working Planes) in its own .EDB: a list at the very end of section 9, one WORKINGPLANE
/// record a plane, as ETABS 23.2 saved them (planes3.ps1, 2026-12-31: one plane, two, one changed, one deleted). A record
/// holds a Guid, the name, a yes, and the X, the Y and the Z of the three points, each a list of four with a 0 last. The
/// .e2k has no word for them. Kept beside the file until 0.4.130 (PanelsKept), which is still read.
/// </summary>
public static class EdbWorkPlanes
{
    internal const int Section = 9;
    internal const string List = "WorkingPlanes", Record = "WORKINGPLANE";
    static readonly string[] Axes = ["X", "Y", "Z"];

    /// <summary>The planes of a file. One that is there twice is given once: ETABS 23.2 itself wrote the second plane twice when the first was deleted.</summary>
    public static List<WorkPlane> Read(ProgramModel file)
    {
        var planes = new List<WorkPlane>();
        foreach (var r in file.Section(Section).Field(List)?.Items ?? [])
            if (r is { Class: Record } && r.Field("Name")?.Text is { Length: > 0 } name && !planes.Exists(p => p.Name == name)
                && Axes.Select(a => r.Field(a)?.Items).ToList() is var xyz && xyz.TrueForAll(l => l is { Count: >= 3 }))
                planes.Add(new WorkPlane { Name = name, Points = [.. Enumerable.Range(0, 3).Select(i => xyz.Select(l => l![i].Double).ToArray())] });
        return planes;
    }

    /// <summary>The file's planes put into the model just read from it.</summary>
    public static void Take(StructuralModel m, ProgramModel file)
    {
        if (m.Target == ProgramOptions.Etabs && Read(file) is { Count: > 0 } planes) m.WorkPlanes = planes;
    }

    static bool Same(List<WorkPlane> file, List<WorkPlane> model) => file.Count == model.Count && file.Zip(model).All(p => p.First.Name == p.Second.Name
        && p.First.Points.Count == p.Second.Points.Count && p.First.Points.Zip(p.Second.Points).All(q => q.First.Zip(q.Second).All(v => Math.Abs(v.First - v.Second) <= 1e-7 * Math.Max(1, Math.Abs(v.First)))));

    /// <summary>The one step that makes the file's planes those of the model.</summary>
    public static IEnumerable<(string What, Action<EdbEdits> Step)> Plan(StructuralModel target, ProgramModel file)
    {
        if (target.Target != ProgramOptions.Etabs || Same(Read(file), target.WorkPlanes ?? [])) yield break;
        var planes = target.WorkPlanes ?? [];
        yield return ("working planes " + (planes.Count == 0 ? "deleted" : string.Join(", ", planes.Select(p => p.Name))), e => e.SetWorkPlanes(planes));
    }

    /// <summary>What a file just written lacks of them.</summary>
    public static IEnumerable<string> ReadBack(StructuralModel target, ProgramModel back)
    {
        if (target.Target == ProgramOptions.Etabs && !Same(Read(back), target.WorkPlanes ?? [])) yield return "read back: the working planes are not in the file as the Engine has them";
    }

    internal static Value Of(WorkPlane p, string guid)
    {
        static Value Number(double x) => new() { Kind = Kind.Double, Bytes = BitConverter.GetBytes(x) };
        return new()
        {
            Kind = Kind.Record, Class = Record, Format = 1, Items =
            [
                EdbSoil.Text("Guid", guid), EdbSoil.Text("Name", p.Name), new Value { Kind = Kind.Byte, Number = 1 },
                .. Axes.Select((a, i) => new Value { Kind = Kind.List, Name = a, Items = [.. p.Points.Take(3).Select(q => Number(q[i])), Number(0)] }),
            ],
        };
    }
}

public sealed partial class EdbEdits
{
    /// <summary>Makes the file's working planes these, each keeping the Guid it had (<see cref="EdbWorkPlanes"/>).</summary>
    internal void SetWorkPlanes(List<WorkPlane> planes)
    {
        var list = Model.Section(EdbWorkPlanes.Section).Field(EdbWorkPlanes.List) ?? throw NoTemplate("the working plane list");
        if (planes.Find(p => p.Points.Count != 3 || p.Points.Exists(q => q.Length != 3)) is { } odd) throw Refused($"working plane {odd.Name}: it needs three points, each x, y and z");
        var records = planes.Select(p => EdbWorkPlanes.Of(p, list.Items?.Find(r => r.Field("Name")?.Text == p.Name)?.Field("Guid")?.Text is { Length: > 0 } g ? g : Guid.NewGuid().ToString("D"))).ToList();
        list.Items = records.Count > 0 ? records : null;
        Changed();
    }
}
