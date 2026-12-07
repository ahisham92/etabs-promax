using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Curved beams, walls and floor edges (set_curve: LINECURVEDATA, AREACURVEDATA) and user meshes (user_mesh merge,
/// explode, remove: AREAUSERMESH). None of the program's own saves has either (every .$et and .e2k text copy of the
/// ETABS saves was searched, Ehab 2026-12-07; the mesh saves edits3 104, 105, 123 and 125 are auto mesh only), so the
/// record of a curve (a frame's CurveData) or of a user mesh is not known. Each is named object by object with why,
/// never left as a list of lines (0.4.113 every-option test, bugs 5 and 6).
/// </summary>
public static partial class EdbSave
{
    /// <summary>The words a curve or user mesh line starts with: the plan's line comparison leaves them to
    /// GeometryRefusals.</summary>
    static readonly string[] GeometryWords = ["LINECURVEDATA", "AREACURVEDATA", "AREAUSERMESH"];

    public static List<string> GeometryRefusals(StructuralModel was, StructuralModel now)
    {
        var said = new List<string>();
        string Kind(string kind, string label)
        {
            if (kind == "line") return now.Lines.Find(l => l.Label == label)?.Kind switch { LineKind.Column => "column", LineKind.Brace => "brace", _ => "beam" };
            return now.Areas.Find(a => a.Label == label) is { Kind: AreaKind.Wall } ? "wall" : "floor";
        }
        static string Key(CurveData c) => $"{c.Kind}|{c.Label}|{c.Story}|{c.Edge}";
        static string Text(CurveData c) => c.Type + "|" + string.Join(";", c.Points.Select(p => string.Join(",", p.Select(E2kText.Number)))) + "|" + string.Join(" ", c.Extra);
        var (a, b) = ((was.Curves ?? []).GroupBy(Key).ToDictionary(g => g.Key, g => g.Last()), (now.Curves ?? []).GroupBy(Key).ToDictionary(g => g.Key, g => g.Last()));
        const string noCurve = "no save of the program's own has a curved object, so the record of a curve is not known";
        foreach (var (key, c) in b)
        {
            if (a.TryGetValue(key, out var old) && Text(old) == Text(c)) continue;
            var what = c.Kind == "line" ? $"{Kind("line", c.Label)} {c.Label} at {c.Story}" : $"edge {c.Edge} of {Kind("area", c.Label)} {c.Label} at {c.Story}";
            said.Add($"{(a.ContainsKey(key) ? "changing the curve of" : "curving")} {what} ({c.Type} through {c.Points.Count} points) is not written into the .EDB by the Engine yet: {noCurve}");
        }
        foreach (var (key, c) in a.Where(x => !b.ContainsKey(x.Key)))
            said.Add($"straightening {(c.Kind == "line" ? $"{c.Label} at {c.Story}" : $"edge {c.Edge} of {c.Label} at {c.Story}")} is not written into the .EDB by the Engine yet: {noCurve}");

        static string MeshKey(UserMesh u) => u.Label + "|" + u.Story;
        static string MeshText(UserMesh u) => string.Join(";", u.Points.Select(p => string.Join(",", p.Select(E2kText.Number)))) + "|" + string.Join(";", u.Quads.Select(q => string.Join(",", q)));
        var (ma, mb) = ((was.UserMeshes ?? []).GroupBy(MeshKey).ToDictionary(g => g.Key, g => g.Last()), (now.UserMeshes ?? []).GroupBy(MeshKey).ToDictionary(g => g.Key, g => g.Last()));
        const string noMesh = "no save of the program's own has a user mesh (edits3 104, 105, 123 and 125 show the automatic mesh only), so its record is not known";
        foreach (var (key, u) in mb)
        {
            if (ma.TryGetValue(key, out var old) && MeshText(old) == MeshText(u)) continue;
            said.Add($"a user mesh on {Kind("area", u.Label)} {u.Label} at {u.Story} ({u.Points.Count} points, {u.Quads.Count} quads; Merge Shells to Create User Mesh) is not written into the .EDB by the Engine yet: {noMesh}");
        }
        foreach (var (key, u) in ma.Where(x => !mb.ContainsKey(x.Key)))
            said.Add($"taking the user mesh off {u.Label} at {u.Story} (explode or remove) is not written into the .EDB by the Engine yet: {noMesh}");
        return said;
    }
}
