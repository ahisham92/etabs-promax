using CsiProMax.E2k;

namespace CsiProMax.Model;

/// <summary>
/// Draw > Auto Draw Cladding, as ETABS 23.2 does it (captured on Ahmed's PC 2026-12-04, pc-captures/etabs-objects/cladding):
/// null areas (AREA, section None, no stiffness or mass) round the outermost perimeter of each story, one per edge, from
/// the level below up to the story: AREA "A1" AREA 4 "5" "5" "4" "4" 1 0 0 1, assigned SECTION "None" CARDINALPOINT
/// "MIDDLE" TRANSFORMSTIFFNESSFOROFFSETS "No". Use Floors and Use Beams follow the outline of the floors or beams, and
/// put each panel in a group of its own ("Cladding -A1"); Use Columns goes round the outer columns (their hull, the
/// middle ones skipped) and makes no groups. The panels run anticlockwise; Floors and Beams start with the edge that
/// ends at the outline's top-left corner, Columns at that corner, as ETABS numbered them in the capture.
/// </summary>
public static class Cladding
{
    public static List<string> Draw(StructuralModel m, string use, IReadOnlyCollection<string>? selected)
    {
        use = use.ToLowerInvariant();
        if (use is not ("floors" or "beams" or "columns")) throw new ArgumentException("Cladding uses 'floors', 'beams' or 'columns'.");
        bool Picked(string label, string story) => selected is null || selected.Contains(label) || selected.Contains(label + "@" + story);
        var made = new List<(string Label, string Story)>();
        // Top story first, as ETABS lists the assignments; an edge on several stories is one object assigned to each.
        for (var si = m.Stories.Count - 1; si >= 1; si--)
        {
            if (m.IsBase(si)) continue;
            var story = m.Stories[si].Name;
            List<((double X, double Y) A, (double X, double Y) B)> edges;
            if (use == "columns")
            {
                var pts = Physical.Frames(m).Where(f => f.Story == story && f.Kind == LineKind.Column && Picked(f.Label, story))
                    .Select(f => (f.J.X, f.J.Y)).Distinct().ToList();
                var hull = Hull(pts);
                if (hull.Count < 3) continue;
                var at = TopLeft(hull);
                hull = [.. hull.Skip(at), .. hull.Take(at)];
                edges = hull.Select((p, i) => (p, hull[(i + 1) % hull.Count])).ToList();
            }
            else
            {
                var segs = use == "floors"
                    ? Physical.Areas(m).Where(a => a.Story == story && a.Kind == AreaKind.Floor && Picked(a.Label, story))
                        .SelectMany(a => a.Corners.Select((c, i) => ((c.X, c.Y), (a.Corners[(i + 1) % a.Corners.Count].X, a.Corners[(i + 1) % a.Corners.Count].Y)))).ToList()
                    : Physical.Frames(m).Where(f => f.Story == story && f.Kind == LineKind.Beam && Picked(f.Label, story))
                        .Select(f => ((f.I.X, f.I.Y), (f.J.X, f.J.Y))).ToList();
                var loop = Outline(segs);
                if (loop.Count < 3) continue;
                var corner = TopLeft(loop);
                var start = (corner - 1 + loop.Count) % loop.Count; // the edge that ends at the top-left corner
                loop = [.. loop.Skip(start), .. loop.Take(start)];
                edges = loop.Select((p, i) => (p, loop[(i + 1) % loop.Count])).ToList();
            }
            foreach (var (a, b) in edges)
            {
                if (Same(a, b) || Taken(m, a, b, story)) continue;
                var p = m.PointAt(a.X, a.Y).Name; var q = m.PointAt(b.X, b.Y).Name;
                var names = new List<string> { p, p, q, q }; var below = new List<int> { 1, 0, 0, 1 };
                var area = m.Areas.Find(x => x.Kind == AreaKind.Null && x.PointNames.SequenceEqual(names) && x.StoriesBelow.SequenceEqual(below));
                // A new label is free of every area's, the openings the model keeps as assignments only included (A3 and A4
                // of Ahmed's run copy: the panels took their labels, every-option test 2026-12-14).
                if (area is null) m.Areas.Add(area = new AreaObject { Label = ModelEdit.NextName(m.Areas.Select(x => x.Label).Concat(m.AreaAssigns.Select(x => x.Label)), "A"), Kind = AreaKind.Null, PointNames = names, StoriesBelow = below });
                m.AreaAssigns.Add(new AreaAssign { Label = area.Label, Story = story, Section = "None", Extra = [["CARDINALPOINT", "\"MIDDLE\"", "TRANSFORMSTIFFNESSFOROFFSETS", "\"No\""]] });
                made.Add((area.Label, story));
            }
        }
        if (use != "columns" && made.Count > 0)
        {
            var raw = m.Passthrough.Find(r => r.Heading == GroupDefs.Heading);
            // Where ETABS 23.2 writes $ GROUPS: after the objects, before their assignments.
            if (raw is null) m.Passthrough.Add(raw = new RawSection { Heading = GroupDefs.Heading, After = "LINK CONNECTIVITIES" });
            var used = GroupDefs.Groups(m).Select(g => g.Name).ToHashSet();
            // ETABS lists the newest panel's group first, each with its stories from the bottom up.
            foreach (var label in made.Select(x => x.Label).Distinct().Reverse())
            {
                var group = "Cladding -" + label;
                if (used.Contains(group)) continue;
                raw.Lines.Add($"  GROUP {E2kText.Quote(group)} COLOR {E2kText.Quote("Red")}");
                foreach (var (_, story) in made.Where(x => x.Label == label).Reverse())
                    raw.Lines.Add($"  GROUP {E2kText.Quote(group)} AREA {E2kText.Quote(label)} {E2kText.Quote(story)}");
            }
        }
        return made.Select(x => x.Label + "@" + x.Story).ToList();
    }

    private static bool Same((double X, double Y) a, (double X, double Y) b) => Math.Abs(a.X - b.X) <= ModelEdit.Tolerance && Math.Abs(a.Y - b.Y) <= ModelEdit.Tolerance;

    /// <summary>Whether a wall or a null area already stands on that edge on that story.</summary>
    private static bool Taken(StructuralModel m, (double X, double Y) a, (double X, double Y) b, string story) =>
        Physical.Areas(m).Any(w => w.Story == story && w.Kind is AreaKind.Wall or AreaKind.Null && w.Corners.Select(c => (c.X, c.Y)).Distinct().Count() == 2 &&
            w.Corners.Any(c => Same((c.X, c.Y), a)) && w.Corners.Any(c => Same((c.X, c.Y), b)));

    /// <summary>The index of the point furthest left, the highest of those.</summary>
    private static int TopLeft(List<(double X, double Y)> p)
    {
        var best = 0;
        for (var i = 1; i < p.Count; i++)
            if (p[i].X < p[best].X - ModelEdit.Tolerance || Math.Abs(p[i].X - p[best].X) <= ModelEdit.Tolerance && p[i].Y > p[best].Y) best = i;
        return best;
    }

    /// <summary>The outer boundary of a set of segments joined at their ends, anticlockwise from the lowest of the
    /// leftmost points: at each point the walk takes the sharpest right turn, so it keeps to the outside.</summary>
    public static List<(double X, double Y)> Outline(List<((double X, double Y) A, (double X, double Y) B)> segs)
    {
        var pts = new List<(double X, double Y)>();
        int Id((double X, double Y) v) { var i = pts.FindIndex(p => Same(p, v)); if (i >= 0) return i; pts.Add(v); return pts.Count - 1; }
        var next = new Dictionary<int, HashSet<int>>();
        foreach (var (a, b) in segs)
        {
            int i = Id(a), j = Id(b);
            if (i == j) continue;
            (next.TryGetValue(i, out var si) ? si : next[i] = []).Add(j);
            (next.TryGetValue(j, out var sj) ? sj : next[j] = []).Add(i);
        }
        if (pts.Count < 3) return [];
        var v0 = Enumerable.Range(0, pts.Count).Where(next.ContainsKey).OrderBy(i => pts[i].X).ThenBy(i => pts[i].Y).First();
        double Ang(int from, int to) => Math.Atan2(pts[to].Y - pts[from].Y, pts[to].X - pts[from].X);
        int Pick(int at, double back)
        {
            // The smallest anticlockwise angle from the way back: the sharpest right turn.
            var best = -1; var bestTurn = double.MaxValue;
            foreach (var w in next[at])
            {
                var t = Ang(at, w) - back;
                while (t <= 1e-12) t += 2 * Math.PI;
                if (t < bestTurn) { bestTurn = t; best = w; }
            }
            return best;
        }
        var loop = new List<(double X, double Y)> { pts[v0] };
        var prev = v0; var cur = Pick(v0, -Math.PI / 2); // as if coming up from below
        var first = (v0, cur);
        for (var guard = 0; guard < 4 * segs.Count + 8; guard++)
        {
            if (cur == v0 && Pick(v0, Ang(v0, prev)) == first.cur) return loop;
            loop.Add(pts[cur]);
            var nx = Pick(cur, Ang(cur, prev));
            prev = cur; cur = nx;
        }
        return [];
    }

    /// <summary>The convex hull, anticlockwise, of the points (monotone chain).</summary>
    private static List<(double X, double Y)> Hull(List<(double X, double Y)> pts)
    {
        var p = pts.OrderBy(v => v.X).ThenBy(v => v.Y).ToList();
        if (p.Count < 3) return p;
        double Cross((double X, double Y) o, (double X, double Y) a, (double X, double Y) b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
        var h = new List<(double X, double Y)>();
        foreach (var v in p) { while (h.Count >= 2 && Cross(h[^2], h[^1], v) <= 1e-9) h.RemoveAt(h.Count - 1); h.Add(v); }
        var lower = h.Count + 1;
        for (var i = p.Count - 2; i >= 0; i--) { var v = p[i]; while (h.Count >= lower && Cross(h[^2], h[^1], v) <= 1e-9) h.RemoveAt(h.Count - 1); h.Add(v); }
        h.RemoveAt(h.Count - 1);
        return h;
    }
}
