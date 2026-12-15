using System.Text.Json;

namespace CsiProMax.Model;

/// <summary>
/// ETABS's user mesh of floors (Edit > Edit Shells): Merge Shells to Create User Mesh, Explode User Mesh to Shells and
/// Remove User Mesh From Shell Object, on the model's <see cref="UserMesh"/> (AREAUSERMESH in the .e2k). Pure, so the tests run it.
/// </summary>
public static class UserMeshes
{
    private static T Clone<T>(T x) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(x))!;

    public static UserMesh? Of(StructuralModel m, string label, string story) => m.UserMeshes?.Find(u => u.Label == label && u.Story == story);

    /// <summary>The floors named (one story, sharing edges, one outline round them all) become one floor with their own
    /// shapes as its user mesh. It keeps the first floor's section and assignments; the floors' loads must be the same.</summary>
    public static string Merge(StructuralModel m, IReadOnlyList<(string Label, string Story)> floors, bool one = false)
    {
        // Draw > Import User Mesh as Shell Object makes a user mesh of one quad too (UM1, ETABS 23.2 Ultimate 2026-12-14).
        if (floors.Count < (one ? 1 : 2)) throw new ArgumentException("Select two floors or more to merge into one with a user mesh.");
        var story = floors[0].Story;
        if (floors.Any(f => f.Story != story)) throw new ArgumentException("The floors to merge are on one story.");
        var shapes = Physical.Areas(m).Where(a => a.Story == story).ToList();
        var parts = floors.Select(f => shapes.Find(a => a.Label == f.Label) ?? throw new ArgumentException($"There is no floor {f.Label}@{f.Story}.")).ToList();
        if (parts.Any(p => p.Kind != AreaKind.Floor)) throw new ArgumentException("Only floors are merged into a user mesh.");
        if (parts.Any(p => p.Corners.Count is < 3 or > 4)) throw new ArgumentException("A user mesh is of three- and four-cornered shells: divide the others first.");
        if (parts.Any(p => Of(m, p.Label, story) is not null)) throw new ArgumentException("A floor that has a user mesh already is exploded first.");
        // The mesh's points, each once.
        var pts = new List<double[]>();
        int Index(Xyz c)
        {
            var i = pts.FindIndex(p => Math.Abs(p[0] - c.X) <= ModelEdit.Tolerance && Math.Abs(p[1] - c.Y) <= ModelEdit.Tolerance && Math.Abs(p[2] - c.Z) <= ModelEdit.Tolerance);
            if (i >= 0) return i + 1;
            pts.Add([c.X, c.Y, c.Z]);
            return pts.Count;
        }
        var quads = parts.Select(p => { var q = p.Corners.Select(Index).ToList(); if (q.Count == 3) q.Add(q[2]); return q.ToArray(); }).ToList();
        // The outline: the edges only one shell has, joined end to end.
        var edges = new Dictionary<(int, int), int>();
        foreach (var q in quads)
        {
            var c = q.Distinct().ToList();
            for (var i = 0; i < c.Count; i++)
            {
                var (a, b) = (c[i], c[(i + 1) % c.Count]);
                var k = a < b ? (a, b) : (b, a);
                edges[k] = edges.GetValueOrDefault(k) + 1;
            }
        }
        var outer = edges.Where(x => x.Value == 1).Select(x => x.Key).ToList();
        var next = new Dictionary<int, List<int>>();
        foreach (var (a, b) in outer) { (next.TryGetValue(a, out var la) ? la : next[a] = []).Add(b); (next.TryGetValue(b, out var lb) ? lb : next[b] = []).Add(a); }
        if (next.Values.Any(l => l.Count != 2)) throw new ArgumentException("The floors do not make one shape with one outline: they must share whole edges and have no hole.");
        var loop = new List<int> { outer[0].Item1 };
        var prev = -1;
        while (true)
        {
            var cur = loop[^1];
            var nx = next[cur].First(n => n != prev);
            if (nx == loop[0]) break;
            if (loop.Contains(nx)) throw new ArgumentException("The floors' outline crosses itself.");
            prev = cur; loop.Add(nx);
        }
        if (loop.Count != outer.Count) throw new ArgumentException("The floors do not make one shape with one outline: they must share whole edges and have no hole.");
        // The loads of every floor, the same.
        string Loads(string label) => string.Join("|", m.AreaLoads.Where(l => l.Object == label && l.Story == story).Select(l => string.Join(" ", l.Tokens)).OrderBy(x => x));
        if (parts.Select(p => Loads(p.Label)).Distinct().Count() > 1) throw new ArgumentException("The floors carry different loads: give them the same loads before merging them.");
        var first = m.AreaAssigns.First(a => a.Label == parts[0].Label && a.Story == story);
        var names = loop.Select(i => m.PointAt(pts[i - 1][0], pts[i - 1][1]).Name).ToList();
        var area = new AreaObject { Label = ModelEdit.NextName(m.Areas.Select(a => a.Label), "F"), Kind = AreaKind.Floor, PointNames = names, StoriesBelow = names.Select(_ => 0).ToList() };
        m.Areas.Add(area);
        var assign = Clone(first); assign.Label = area.Label;
        // The merged floor is a new object at the top insertion point, whatever its pieces had (G04, ETABS 23.2 Ultimate
        // 2026-12-14: four MIDDLE pieces merged into a TOP floor).
        // In its place among the words, as ETABS writes them (CARDINALPOINT before TRANSFORMSTIFFNESSFOROFFSETS): moved to
        // the end, the save after the merge took the floor's words for a change (every-option run 2026-12-15).
        foreach (var l in assign.Extra)
            for (var i = 0; i + 1 < l.Count; i += 2)
                if (l[i] == "CARDINALPOINT") l[i + 1] = "\"TOP\"";
        m.AreaAssigns.Add(assign);
        foreach (var l in m.AreaLoads.Where(l => l.Object == parts[0].Label && l.Story == story).ToList()) { var c = Clone(l); c.Object = area.Label; m.AreaLoads.Add(c); }
        foreach (var p in parts) ModelOps.Remove(m, new ModelOps.Obj(false, p.Label, story));
        (m.UserMeshes ??= []).Add(new UserMesh { Label = area.Label, Story = story, Points = pts, Quads = quads });
        return area.Label + "@" + story;
    }

    /// <summary>Each element of a floor's user mesh becomes a floor of its own, with the floor's section, assignments and loads.</summary>
    public static List<string> Explode(StructuralModel m, string label, string story)
    {
        var u = Of(m, label, story) ?? throw new ArgumentException($"{label}@{story} has no user mesh.");
        var assign = m.AreaAssigns.Find(a => a.Label == label && a.Story == story) ?? throw new ArgumentException($"There is no floor {label}@{story}.");
        var area = m.Area(label)!;
        var made = new List<string>();
        foreach (var q in u.Quads)
        {
            var corners = q.Distinct().Select(i => u.Points[i - 1]).ToList();
            if (corners.Count < 3) continue;
            var names = corners.Select(c => m.PointAt(c[0], c[1]).Name).ToList();
            var a = new AreaObject { Label = ModelEdit.NextName(m.Areas.Select(x => x.Label), "F"), Kind = area.Kind, PointNames = names, StoriesBelow = names.Select(_ => 0).ToList() };
            m.Areas.Add(a);
            var c2 = Clone(assign); c2.Label = a.Label; m.AreaAssigns.Add(c2);
            foreach (var l in m.AreaLoads.Where(l => l.Object == label && l.Story == story).ToList()) { var c = Clone(l); c.Object = a.Label; m.AreaLoads.Add(c); }
            made.Add(a.Label + "@" + story);
        }
        ModelOps.Remove(m, new ModelOps.Obj(false, label, story));
        return made;
    }

    /// <summary>Takes the user mesh off a floor; ETABS meshes it by itself again.</summary>
    public static bool Remove(StructuralModel m, string label, string story)
    {
        var n = m.UserMeshes?.RemoveAll(u => u.Label == label && u.Story == story) ?? 0;
        if (m.UserMeshes is { Count: 0 }) m.UserMeshes = null;
        return n > 0;
    }
}
