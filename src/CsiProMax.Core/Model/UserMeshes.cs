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

    /// <summary>Edit > Edit Shells > Convert Current Mesh to User Mesh: the elements the last analysis divided the floor into (each of three
    /// or four corners) become its user mesh. A mesh of an older shape of the floor is refused (from Yousef's list, Ahmed 2026-12-31).</summary>
    public static int Convert(StructuralModel m, string label, string story, IReadOnlyList<IReadOnlyList<Xyz>> elements)
    {
        var floor = Physical.Areas(m).FirstOrDefault(a => a.Label == label && a.Story == story) ?? throw new ArgumentException($"There is no floor {label}@{story}.");
        if (floor.Kind != AreaKind.Floor) throw new ArgumentException("Only a floor has a user mesh.");
        if (elements.Count == 0) throw new ArgumentException($"{label}@{story} has no analysis mesh: run the analysis first.");
        if (elements.Any(e => e.Count is < 3 or > 4)) throw new ArgumentException("A mesh element has three or four corners.");
        var (tol, pts, at) = (ModelEdit.Tolerance, new List<double[]>(), new Dictionary<(long, long, long), int>());
        // A rounded place and its neighbours, so a large mesh is quick and two joints a hair apart are one.
        (long, long, long) Cell(double x, double y, double z) => ((long)Math.Floor(x / tol / 4), (long)Math.Floor(y / tol / 4), (long)Math.Floor(z / tol / 4));
        int Index(Xyz c)
        {
            var (i, j, k) = Cell(c.X, c.Y, c.Z);
            for (var a = -1; a <= 1; a++) for (var b = -1; b <= 1; b++) for (var d = -1; d <= 1; d++)
                if (at.TryGetValue((i + a, j + b, k + d), out var n) && Math.Abs(pts[n][0] - c.X) <= tol && Math.Abs(pts[n][1] - c.Y) <= tol && Math.Abs(pts[n][2] - c.Z) <= tol) return n + 1;
            at.TryAdd((i, j, k), pts.Count);
            pts.Add([c.X, c.Y, c.Z]);
            return pts.Count;
        }
        var quads = elements.Select(e => { var q = e.Select(Index).ToList(); if (q.Count == 3) q.Add(q[2]); return q.ToArray(); }).ToList();
        // The mesh is this floor's as it stands: every corner is one of its joints, and it covers no more than the floor.
        static double Size(IEnumerable<(double X, double Y)> p) { var l = p.ToList(); return Math.Abs(l.Select((a, i) => { var b = l[(i + 1) % l.Count]; return a.X * b.Y - b.X * a.Y; }).Sum()) / 2; }
        var (whole, covered) = (Size(floor.Corners.Select(c => (c.X, c.Y))), elements.Sum(e => Size(e.Select(c => (c.X, c.Y)))));
        if (floor.Corners.Any(c => { var had = pts.Count; var n = Index(c); if (pts.Count == had) return false; pts.RemoveAt(had); return n > had; }) || covered > whole * 1.001)
            throw new ArgumentException($"The analysis mesh of {label}@{story} is of an older shape of the floor: run the analysis again.");
        m.UserMeshes?.RemoveAll(u => u.Label == label && u.Story == story);
        (m.UserMeshes ??= []).Add(new UserMesh { Label = label, Story = story, Points = pts, Quads = quads });
        // The floor's own mesh option goes, as ETABS's file has it after the command (M0 and M1, ETABS 23.2, 2026-12-31).
        foreach (var l in m.AreaAssigns.Where(a => a.Label == label && a.Story == story).SelectMany(a => a.Extra))
            if (l.IndexOf("OBJMESHTYPE") is var word and >= 0 && word + 1 < l.Count) l.RemoveRange(word, 2);
        return quads.Count;
    }

    /// <summary>Takes the user mesh off a floor; ETABS meshes it by itself again.</summary>
    public static bool Remove(StructuralModel m, string label, string story)
    {
        var n = m.UserMeshes?.RemoveAll(u => u.Label == label && u.Story == story) ?? 0;
        if (m.UserMeshes is { Count: 0 }) m.UserMeshes = null;
        return n > 0;
    }
}
