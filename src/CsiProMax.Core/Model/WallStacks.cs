using CsiProMax.E2k;

namespace CsiProMax.Model;

/// <summary>
/// ETABS's Draw > Draw Wall Stacks and Draw > Auto Draw Cladding. Neither has a line of its own in the .e2k (captured on
/// ETABS 23.2, Ahmed's PC 2026-12-04): a wall stack is ordinary walls on each story plus a group named after the stack
/// ("Wallstack1"), and cladding is ordinary null areas (section None) round the outside. So both are made here as those
/// walls, and go to the program and back like any other wall.
/// </summary>
public static class WallStacks
{
    /// <summary>The shapes of the New Wall Stack form this makes, with the dimensions each takes in order.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Shapes = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["straight"] = ["L"], ["L"] = ["L2", "L3"], ["C"] = ["B", "D"], ["T"] = ["B", "D"], ["I"] = ["B", "D"], ["box"] = ["B", "D"],
    };

    /// <summary>The stack's wall centre lines in its own axes (2 along, 3 across), the shape's box centred on 0.</summary>
    public static List<((double X, double Y) A, (double X, double Y) B)> Lines(string shape, IReadOnlyList<double> d)
    {
        var key = Shapes.Keys.FirstOrDefault(k => k.Equals(shape, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException($"Wall stack shapes: {string.Join(", ", Shapes.Keys)}.");
        var need = Shapes[key];
        if (d.Count != need.Length || d.Any(v => !(v > 0))) throw new ArgumentException($"A {key} wall stack takes {string.Join(", ", need)}, each above 0.");
        var segs = new List<((double, double), (double, double))>();
        void S(double x1, double y1, double x2, double y2) => segs.Add(((x1, y1), (x2, y2)));
        switch (key)
        {
            case "straight": S(0, 0, d[0], 0); break;
            case "L": S(d[0], 0, 0, 0); S(0, 0, 0, d[1]); break;
            case "C": S(d[0], 0, 0, 0); S(0, 0, 0, d[1]); S(0, d[1], d[0], d[1]); break;
            case "T": S(0, d[1], d[0] / 2, d[1]); S(d[0] / 2, d[1], d[0], d[1]); S(d[0] / 2, 0, d[0] / 2, d[1]); break;
            case "I": S(0, 0, d[0] / 2, 0); S(d[0] / 2, 0, d[0], 0); S(0, d[1], d[0] / 2, d[1]); S(d[0] / 2, d[1], d[0], d[1]); S(d[0] / 2, 0, d[0] / 2, d[1]); break;
            default: S(0, 0, d[0], 0); S(d[0], 0, d[0], d[1]); S(d[0], d[1], 0, d[1]); S(0, d[1], 0, 0); break;
        }
        var xs = segs.SelectMany(s => new[] { s.Item1.Item1, s.Item2.Item1 }).ToList();
        var ys = segs.SelectMany(s => new[] { s.Item1.Item2, s.Item2.Item2 }).ToList();
        double cx = (xs.Min() + xs.Max()) / 2, cy = (ys.Min() + ys.Max()) / 2;
        return segs.Select(s => ((s.Item1.Item1 - cx, s.Item1.Item2 - cy), (s.Item2.Item1 - cx, s.Item2.Item2 - cy))).ToList();
    }

    /// <summary>A wall stack: the shape's walls at (x, y), turned by the angle (degrees), on each story named, in the
    /// group "WallstackN" as ETABS names it. The wall section is the one named, else a wall section of that thickness
    /// (made, of the first concrete, if there is none).</summary>
    public static (string Group, string Section, List<string> Walls) Add(StructuralModel m, string shape, double x, double y, double angle,
        IReadOnlyList<double> lengths, double thickness, IReadOnlyList<string> stories, bool mirror2, bool mirror3, string? section)
    {
        if (stories.Count == 0) throw new ArgumentException("Give the stories the stack goes up.");
        foreach (var s in stories)
        {
            var i = m.StoryIndex(s);
            if (i < 0) throw new ArgumentException($"There is no story named '{s}'.");
            if (i == 0) throw new ArgumentException($"'{s}' is the base level: a wall stands on the story below it.");
        }
        var lines = Lines(shape, lengths);
        section = WallSection(m, section, thickness);
        var (c, s2) = (Math.Cos(angle * Math.PI / 180), Math.Sin(angle * Math.PI / 180));
        (double, double) Put((double X, double Y) p)
        {
            var (px, py) = (mirror3 ? -p.X : p.X, mirror2 ? -p.Y : p.Y);
            return (x + px * c - py * s2, y + px * s2 + py * c);
        }
        var group = ModelEdit.NextName(GroupDefs.Groups(m).Select(g => g.Name), "Wallstack");
        var made = new List<string>();
        foreach (var story in stories)
            foreach (var (a, b) in lines)
            {
                var (p, q) = (Put(a), Put(b));
                var w = m.AddWall(p.Item1, p.Item2, q.Item1, q.Item2, story, section);
                made.Add(w.Label + "@" + story);
            }
        var raw = m.Passthrough.Find(r => r.Heading == GroupDefs.Heading);
        if (raw is null) m.Passthrough.Add(raw = new RawSection { Heading = GroupDefs.Heading, After = "AREA ASSIGNS" });
        // Colour lines first, then members, as the group tools keep them.
        raw.Lines.Insert(raw.Lines.FindLastIndex(l => E2kText.Tokenize(l) is { Count: >= 4 } t && t[2] == "COLOR") + 1, $"  GROUP {E2kText.Quote(group)} COLOR {E2kText.Quote("Red")}");
        foreach (var w in made.Distinct())
        {
            var at = w.LastIndexOf('@');
            raw.Lines.Add($"  GROUP {E2kText.Quote(group)} AREA {E2kText.Quote(w[..at])} {E2kText.Quote(w[(at + 1)..])}");
        }
        return (group, section, made);
    }

    private static string WallSection(StructuralModel m, string? section, double thickness)
    {
        if (section is not null)
        {
            if (section != "None" && !m.ShellSections.Any(s => s.Name == section)) throw new ArgumentException($"There is no wall section '{section}'.");
            return section;
        }
        if (!(thickness > 0)) throw new ArgumentException("Give the wall thickness T, or a wall section.");
        var same = m.ShellSections.Find(s => s.IsWall && s.Thickness is { } t && Math.Abs(t - thickness) <= ModelEdit.Tolerance);
        if (same is not null) return same.Name;
        var material = m.Materials.Find(x => x.IsConcrete)?.Name ?? m.Materials.FirstOrDefault()?.Name ?? throw new ArgumentException("Define a concrete material first.");
        var name = "Wall" + E2kText.Number(thickness);
        while (m.ShellSections.Any(s => s.Name == name)) name += "_1";
        m.AddWallSection(name, material, thickness);
        return name;
    }

    /// <summary>Auto Draw Cladding: null walls (section None) round the outside of each story, from the level below up
    /// to the story, along the outer edges of its floors ("floors"), along its outside beams ("beams"), or between its
    /// outside columns ("columns"). With <paramref name="selected"/> (labels, or label@story), only those objects count.
    /// A panel already there is not made twice.</summary>
    public static List<string> Cladding(StructuralModel m, string use, IReadOnlyCollection<string>? selected)
    {
        use = use.ToLowerInvariant();
        if (use is not ("floors" or "beams" or "columns")) throw new ArgumentException("Cladding uses 'floors', 'beams' or 'columns'.");
        bool Picked(string label, string story) => selected is null || selected.Contains(label) || selected.Contains(label + "@" + story);
        var made = new List<string>();
        for (var si = 1; si < m.Stories.Count; si++)
        {
            var story = m.Stories[si].Name;
            var edges = new List<((double X, double Y) A, (double X, double Y) B)>();
            if (use == "floors")
            {
                var floors = Physical.Areas(m).Where(a => a.Story == story && a.Kind == AreaKind.Floor && Picked(a.Label, story)).ToList();
                var count = new Dictionary<(long, long, long, long), (int N, (double, double) A, (double, double) B)>();
                foreach (var f in floors)
                    for (var i = 0; i < f.Corners.Count; i++)
                    {
                        var (a, b) = ((f.Corners[i].X, f.Corners[i].Y), (f.Corners[(i + 1) % f.Corners.Count].X, f.Corners[(i + 1) % f.Corners.Count].Y));
                        var k = Key(a, b);
                        count[k] = count.TryGetValue(k, out var v) ? (v.N + 1, v.A, v.B) : (1, a, b);
                    }
                edges.AddRange(count.Values.Where(v => v.N == 1).Select(v => (v.A, v.B)));
            }
            else
            {
                var kind = use == "beams" ? LineKind.Beam : LineKind.Column;
                var frames = Physical.Frames(m).Where(f => f.Story == story && f.Kind == kind && Picked(f.Label, story)).ToList();
                var pts = frames.SelectMany(f => new[] { (f.I.X, f.I.Y), (f.J.X, f.J.Y) }).Distinct().ToList();
                var hull = Hull(pts);
                if (hull.Count < 3) continue;
                if (use == "columns")
                    for (var i = 0; i < hull.Count; i++) edges.Add((hull[i], hull[(i + 1) % hull.Count]));
                else
                    edges.AddRange(frames.Select(f => ((f.I.X, f.I.Y), (f.J.X, f.J.Y))).Where(e => OnHull(hull, e.Item1, e.Item2)));
            }
            foreach (var (a, b) in edges)
            {
                if (Math.Abs(a.X - b.X) <= ModelEdit.Tolerance && Math.Abs(a.Y - b.Y) <= ModelEdit.Tolerance) continue;
                if (WallThere(m, a, b, story)) continue; // never turn a real wall into a null one
                var w = m.AddWall(a.X, a.Y, b.X, b.Y, story, "None");
                made.Add(w.Label + "@" + story);
            }
        }
        return made;
    }

    private static bool WallThere(StructuralModel m, (double X, double Y) a, (double X, double Y) b, string story)
    {
        var k = Key(a, b);
        return Physical.Areas(m).Any(w => w.Story == story && w.Kind == AreaKind.Wall && w.Corners.Count == 4 &&
            Key((w.Corners[0].X, w.Corners[0].Y), (w.Corners[1].X, w.Corners[1].Y)) == k);
    }

    private static (long, long, long, long) Key((double X, double Y) a, (double X, double Y) b)
    {
        long R(double v) => (long)Math.Round(v / Math.Max(ModelEdit.Tolerance, 1e-9));
        var (p, q) = ((R(a.X), R(a.Y)), (R(b.X), R(b.Y)));
        return p.CompareTo(q) <= 0 ? (p.Item1, p.Item2, q.Item1, q.Item2) : (q.Item1, q.Item2, p.Item1, p.Item2);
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

    /// <summary>Whether the segment lies along one of the hull's sides.</summary>
    private static bool OnHull(List<(double X, double Y)> hull, (double X, double Y) a, (double X, double Y) b)
    {
        for (var i = 0; i < hull.Count; i++)
        {
            var (p, q) = (hull[i], hull[(i + 1) % hull.Count]);
            var len = Math.Sqrt((q.X - p.X) * (q.X - p.X) + (q.Y - p.Y) * (q.Y - p.Y));
            if (len <= 0) continue;
            double Off((double X, double Y) v) => Math.Abs((q.X - p.X) * (v.Y - p.Y) - (q.Y - p.Y) * (v.X - p.X)) / len;
            if (Off(a) <= ModelEdit.Tolerance && Off(b) <= ModelEdit.Tolerance) return true;
        }
        return false;
    }
}
