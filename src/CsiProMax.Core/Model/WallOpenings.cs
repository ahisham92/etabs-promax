namespace CsiProMax.Model;

/// <summary>
/// Openings in walls, as ETABS 23.2 has them: Draw > Draw Floor/Wall Objects > Draw Wall Openings makes an area in the
/// wall's plane assigned OPENING "Yes" (no section), and Edit > Edit Shells > Divide Walls for Openings meshes the wall
/// round its openings: the wall becomes the pieces between the openings' edges, each keeping the wall's section,
/// assignments and loads, and the opening objects stay. Before this both items only showed a message (audit
/// 2026-12-04; Ahmed: every modelling command does the real work).
/// A corner on a story level is that level's point; one between levels sits below the wall's story level.
/// </summary>
public static class WallOpenings
{
    private const double Tol = 1e-6;

    /// <summary>A rectangle in a vertical plane: from plan point (x1, y1) to (x2, y2), from z bottom to z top.</summary>
    public sealed record Rect(double X1, double Y1, double X2, double Y2, double Bottom, double Top);

    /// <summary>The corners of an area in space, in order.</summary>
    public static List<(double X, double Y, double Z)> Corners(StructuralModel m, AreaObject area, string story)
    {
        var level = m.StoryIndex(story);
        if (level < 0) throw new ArgumentException($"There is no story '{story}'.");
        return area.PointNames.Select((pn, k) =>
        {
            var p = m.Point(pn) ?? throw new ArgumentException($"Area {area.Label} names point {pn}, which is not in the model.");
            var below = k < area.StoriesBelow.Count ? area.StoriesBelow[k] : 0;
            return (p.X, p.Y, m.Elevation(Math.Max(0, level - below)) - p.Below);
        }).ToList();
    }

    /// <summary>Draw Wall Openings: an opening on these corners (in order round it, in one vertical plane).</summary>
    public static string AddOpening(StructuralModel m, IReadOnlyList<(double X, double Y, double Z)> corners)
    {
        if (corners.Count < 3) throw new ArgumentException("A wall opening has 3 corners or more: [[x, y, z], ...].");
        if (corners.Any(c => !double.IsFinite(c.X) || !double.IsFinite(c.Y) || !double.IsFinite(c.Z))) throw new ArgumentException("Each corner is three numbers.");
        _ = Plane(corners) ?? throw new ArgumentException("A wall opening's corners lie in one upright plane and enclose an area.");
        // ETABS keeps a wall opening as a null area labelled A (AREA "A28" AREA 4 ..., OPENING "Yes": R35 on Ahmed's run
        // copy, 2026-12-06), so the Engine does too, and the label is free of the file's other openings as well.
        var label = ModelEdit.NextName(m.Areas.Select(a => a.Label).Concat(SlabDefs.Openings(m).Select(o => o.Name)), "A");
        var (story, names, below) = Place(m, corners);
        m.Areas.Add(new AreaObject { Label = label, Kind = AreaKind.Null, PointNames = names, StoriesBelow = below });
        m.AreaAssigns.Add(new AreaAssign { Label = label, Story = story, Extra = [["OPENING", "\"Yes\""]] });
        return label + "@" + story;
    }

    /// <summary>A rectangular opening in a wall: 'from' along the wall from its first corner, 'sill' up from its
    /// bottom, 'width' wide and 'height' high, as the window ETABS's Draw Wall Openings draws on the wall's face.</summary>
    public static string AddOpeningIn(StructuralModel m, string wall, string story, double from, double sill, double width, double height)
    {
        var (area, rect) = WallRect(m, wall, story);
        if (!(width > 0) || !(height > 0)) throw new ArgumentException("The opening's width and height must be above 0.");
        double len = Math.Sqrt(Sq(rect.X2 - rect.X1) + Sq(rect.Y2 - rect.Y1));
        if (from < -Tol || from + width > len + Tol || sill < -Tol || rect.Bottom + sill + height > rect.Top + Tol)
            throw new ArgumentException($"The opening does not fit in {area.Label} ({Fmt(len)} long, {Fmt(rect.Top - rect.Bottom)} high).");
        (double X, double Y) At(double u) => (rect.X1 + (rect.X2 - rect.X1) * u / len, rect.Y1 + (rect.Y2 - rect.Y1) * u / len);
        var (ax, ay) = At(from); var (bx, by) = At(from + width);
        double z0 = rect.Bottom + sill, z1 = z0 + height;
        return AddOpening(m, [(ax, ay, z0), (bx, by, z0), (bx, by, z1), (ax, ay, z1)]);
    }

    /// <summary>Divide Walls for Openings: each wall named becomes the pieces round the openings in its plane. The
    /// answer is the pieces, label@story; a wall with no opening in it is left as it is.</summary>
    public static List<string> Divide(StructuralModel m, IEnumerable<(string Label, string Story)> walls)
    {
        var made = new List<string>();
        var openings = m.AreaAssigns.Where(SlabDefs.IsOpening).Select(a => (a, area: m.Areas.Find(x => x.Label == a.Label)))
            .Where(x => x.area is not null).Select(x => Corners(m, x.area!, x.a.Story))
            // and those read from a file, kept as ETABS's own AREA lines (an opening is a null area there: R35).
            .Concat(SlabDefs.OpeningAreas(m).Where(o => o.Area.PointNames.All(n => m.Point(n) is not null)).Select(o => Corners(m, o.Area, o.Story))).ToList();
        foreach (var (label, story) in walls.ToList())
        {
            var (area, rect) = WallRect(m, label, story);
            var assign = m.AreaAssigns.First(a => a.Label == label && a.Story == story);
            double len = Math.Sqrt(Sq(rect.X2 - rect.X1) + Sq(rect.Y2 - rect.Y1)), cx = (rect.X2 - rect.X1) / len, cy = (rect.Y2 - rect.Y1) / len;
            double U(double x, double y) => (x - rect.X1) * cx + (y - rect.Y1) * cy;
            double Off(double x, double y) => -(x - rect.X1) * cy + (y - rect.Y1) * cx;
            // The openings in the wall's plane that overlap it, as (u0, u1, z0, z1) on its face.
            var holes = new List<(double U0, double U1, double Z0, double Z1)>();
            foreach (var o in openings)
            {
                if (o.Any(c => Math.Abs(Off(c.X, c.Y)) > 1e-4)) continue;
                double u0 = o.Min(c => U(c.X, c.Y)), u1 = o.Max(c => U(c.X, c.Y)), z0 = o.Min(c => c.Z), z1 = o.Max(c => c.Z);
                if (o.Count != 4 || o.Any(c => !(Near(U(c.X, c.Y), u0) || Near(U(c.X, c.Y), u1)) || !(Near(c.Z, z0) || Near(c.Z, z1))))
                    throw new ArgumentException($"An opening in {label} is not a rectangle on its face; the Engine divides walls round rectangular openings.");
                u0 = Math.Max(u0, 0); u1 = Math.Min(u1, len); z0 = Math.Max(z0, rect.Bottom); z1 = Math.Min(z1, rect.Top);
                if (u1 - u0 > Tol && z1 - z0 > Tol) holes.Add((u0, u1, z0, z1));
            }
            if (holes.Count == 0) continue;
            var us = holes.SelectMany(h => new[] { h.U0, h.U1 }).Append(0).Append(len).Distinct().OrderBy(v => v).ToList();
            var zs = holes.SelectMany(h => new[] { h.Z0, h.Z1 }).Append(rect.Bottom).Append(rect.Top).Distinct().OrderBy(v => v).ToList();
            us = Merge(us); zs = Merge(zs);
            var loads = m.AreaLoads.Where(l => l.Object == label && l.Story == story).ToList();
            // Which side of the wall each of its edges is, as a piece numbers its own: 1 bottom, 2 end, 3 top, 4 start.
            var ring = Corners(m, area, story);
            var sides = ring.Select((c, i) => (A: c, B: ring[(i + 1) % ring.Count])).Select(e => Near(e.A.Z, e.B.Z) ? Near(e.A.Z, rect.Bottom) ? 1 : 3 : Near(U(e.A.X, e.A.Y), 0) ? 4 : 2).ToList();
            m.AreaAssigns.Remove(assign);
            m.AreaLoads.RemoveAll(l => l.Object == label && l.Story == story);
            if (!m.AreaAssigns.Exists(a => a.Label == label)) m.Areas.Remove(area);
            for (var i = 0; i + 1 < us.Count; i++)
                for (var k = 0; k + 1 < zs.Count; k++)
                {
                    double um = (us[i] + us[i + 1]) / 2, zm = (zs[k] + zs[k + 1]) / 2;
                    if (holes.Any(h => um > h.U0 && um < h.U1 && zm > h.Z0 && zm < h.Z1)) continue;
                    (double, double) P(double u) => (rect.X1 + cx * u, rect.Y1 + cy * u);
                    var (ax, ay) = P(us[i]); var (bx, by) = P(us[i + 1]);
                    var (top, names, below) = Place(m, [(ax, ay, zs[k]), (bx, by, zs[k]), (bx, by, zs[k + 1]), (ax, ay, zs[k + 1])], story);
                    var piece = ModelEdit.NextName(m.Areas.Select(a => a.Label).Append(label), "W"); // never the divided wall's own label
                    m.Areas.Add(new AreaObject { Label = piece, Kind = AreaKind.Wall, PointNames = names, StoriesBelow = below });
                    m.AreaAssigns.Add(new AreaAssign
                    {
                        Label = piece, Story = top, Section = assign.Section, Diaphragm = assign.Diaphragm,
                        Extra = assign.Extra.Select(e => e.ToList()).ToList(),
                        Tables = assign.Tables?.ToDictionary(t => t.Key, t => t.Value.Select(r => new Dictionary<string, string>(r)).ToList()),
                    });
                    // A piece has the release of the wall's edges it lies on, none on the edges the division made.
                    AssignTables.RenumberEdges(m.AreaAssigns[^1], e => e >= 1 && e <= sides.Count && (sides[e - 1] switch { 1 => k == 0, 2 => i + 2 == us.Count, 3 => k + 2 == zs.Count, _ => i == 0 }) ? sides[e - 1] : null);
                    foreach (var l in loads) m.AreaLoads.Add(new AreaLoad { Object = piece, Story = top, Tokens = [.. l.Tokens] });
                    made.Add(piece + "@" + top);
                }
        }
        return made;
    }

    /// <summary>A wall that is a rectangle on its upright face: its bottom edge from (X1, Y1) to (X2, Y2), its bottom and top.</summary>
    private static (AreaObject Area, Rect Rect) WallRect(StructuralModel m, string label, string story)
    {
        var assign = m.AreaAssigns.Find(a => a.Label == label && string.Equals(a.Story, story, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException($"There is no wall {label} on {story}.");
        var area = m.Areas.Find(a => a.Label == label) ?? throw new ArgumentException($"There is no wall {label}.");
        if (area.Kind != AreaKind.Wall || SlabDefs.IsOpening(assign)) throw new ArgumentException($"{label}@{story} is not a wall.");
        var c = Corners(m, area, assign.Story);
        double bottom = c.Min(p => p.Z), top = c.Max(p => p.Z);
        var low = c.Where(p => Near(p.Z, bottom)).ToList();
        var ends = low.Count >= 2 ? (low[0], low.OrderByDescending(p => Sq(p.X - low[0].X) + Sq(p.Y - low[0].Y)).First()) : default;
        if (c.Count != 4 || low.Count != 2 || c.Any(p => !Near(p.Z, bottom) && !Near(p.Z, top)) || Sq(ends.Item1.X - ends.Item2.X) + Sq(ends.Item1.Y - ends.Item2.Y) < Tol
            || c.Any(p => !(Near(p.X, ends.Item1.X) && Near(p.Y, ends.Item1.Y) || Near(p.X, ends.Item2.X) && Near(p.Y, ends.Item2.Y))))
            throw new ArgumentException($"{label}@{story} is not a rectangle on its face; the Engine divides rectangular walls round their openings.");
        return (area, new Rect(ends.Item1.X, ends.Item1.Y, ends.Item2.X, ends.Item2.Y, bottom, top));
    }

    /// <summary>Where corners in space go: the story at or above the highest; a corner on a level is that level's
    /// point (stories below the story), one between levels sits below the story's level.</summary>
    private static (string Story, List<string> Names, List<int> Below) Place(StructuralModel m, IReadOnlyList<(double X, double Y, double Z)> corners, string? near = null)
    {
        var tower = m.Levels(near).GroupBy(i => m.Stories[i].Tower).FirstOrDefault(t => t.Any(i => m.Elevation(i) >= corners.Max(c => c.Z) - 1e-4) && m.Elevation(t.Min()) <= corners.Min(c => c.Z) + 1e-4) ?? m.Levels(near).GroupBy(i => m.Stories[i].Tower).First();
        var levels = tower.Select(m.Elevation).ToList();
        var high = corners.Max(c => c.Z);
        var story = levels.FindIndex(z => z >= high - 1e-4);
        if (story < 1) throw new ArgumentException(story < 0 ? "The opening reaches above the top story." : "The opening is below the first story.");
        var names = new List<string>(); var below = new List<int>();
        foreach (var (x, y, z) in corners)
        {
            var on = levels.FindIndex(l => Math.Abs(l - z) <= 1e-4);
            if (on >= 0 && on <= story) { names.Add(m.PointAt(x, y).Name); below.Add(story - on); continue; }
            var b = Math.Round(levels[story] - z, 9);
            var p = m.Points.Find(q => Math.Abs(q.Below - b) <= Tol && Math.Abs(q.X - x) <= Tol && Math.Abs(q.Y - y) <= Tol);
            if (p is null) { p = new PlanPoint { Name = ModelEdit.NextName(m.Points.Select(q => q.Name), ""), X = x, Y = y, Below = b }; m.Points.Add(p); }
            names.Add(p.Name); below.Add(0);
        }
        return (m.Stories[tower.First() + story].Name, names, below);
    }

    /// <summary>The plane's horizontal direction when the corners are in one upright plane with an area; else null.</summary>
    private static (double Ux, double Uy, double Len)? Plane(IReadOnlyList<(double X, double Y, double Z)> c)
    {
        double nx = 0, ny = 0, nz = 0;
        for (var i = 0; i < c.Count; i++) { var a = c[i]; var b = c[(i + 1) % c.Count]; nx += a.Y * b.Z - a.Z * b.Y; ny += a.Z * b.X - a.X * b.Z; nz += a.X * b.Y - a.Y * b.X; }
        var n = Math.Sqrt(nx * nx + ny * ny + nz * nz);
        if (n < 1e-9 || Math.Abs(nz) / n > 1e-3) return null;
        double ux = -ny / n, uy = nx / n;
        var o = c[0];
        if (c.Any(p => Math.Abs((p.X - o.X) * nx / n + (p.Y - o.Y) * ny / n) > 1e-4)) return null;
        return (ux, uy, n);
    }

    private static List<double> Merge(List<double> v)
    {
        var o = new List<double>();
        foreach (var x in v) if (o.Count == 0 || x - o[^1] > 1e-4) o.Add(x);
        o[^1] = v[^1];
        return o;
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) <= 1e-4;
    private static double Sq(double v) => v * v;
    private static string Fmt(double v) => Math.Round(v, 4).ToString(System.Globalization.CultureInfo.InvariantCulture);
}
