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
}
