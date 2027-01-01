namespace CsiProMax.Model;

public readonly record struct Xyz(double X, double Y, double Z);

/// <summary>One member where it really is in space: a line or area object on one story, with its section.</summary>
public sealed record PhysicalFrame(string Label, string Story, LineKind Kind, string? Section, Xyz I, Xyz J)
{
    public double Length => Math.Sqrt(Math.Pow(J.X - I.X, 2) + Math.Pow(J.Y - I.Y, 2) + Math.Pow(J.Z - I.Z, 2));
}

public sealed record PhysicalArea(string Label, string Story, AreaKind Kind, string? Section, IReadOnlyList<Xyz> Corners)
{
    /// <summary>The surface area of the (flat) polygon, by its vector area.</summary>
    public double Area
    {
        get
        {
            double x = 0, y = 0, z = 0;
            for (var i = 0; i < Corners.Count; i++)
            {
                var a = Corners[i]; var b = Corners[(i + 1) % Corners.Count];
                x += a.Y * b.Z - a.Z * b.Y;
                y += a.Z * b.X - a.X * b.Z;
                z += a.X * b.Y - a.Y * b.X;
            }
            return Math.Sqrt(x * x + y * y + z * z) / 2;
        }
    }
}

/// <summary>Turns the ETABS-style model (plan points, objects, per-story assignments) into members in 3D, for
/// drawing, checking and measuring. Assignments that point at something missing are skipped here; the checks report them.</summary>
public static class Physical
{
    public static IEnumerable<PhysicalFrame> Frames(StructuralModel m)
    {
        var points = PointMap(m);
        var lines = m.Lines.GroupBy(l => l.Label).ToDictionary(g => g.Key, g => g.First());
        var levels = new StoryLevels(m);
        foreach (var a in m.LineAssigns)
        {
            var story = levels.Index(a.Story);
            if (story < 0 || !lines.TryGetValue(a.Label, out var line)) continue;
            if (!points.TryGetValue(line.PointI, out var pi) || !points.TryGetValue(line.PointJ, out var pj)) continue;
            if (story - Math.Abs(line.StoriesBelowI) < 0) continue;
            yield return new PhysicalFrame(a.Label, a.Story, line.Kind, a.Section,
                levels.At(pi, story - line.BelowI), levels.At(pj, story - line.BelowJ));
        }
    }

    public static IEnumerable<PhysicalArea> Areas(StructuralModel m)
    {
        var points = PointMap(m);
        var areas = m.Areas.GroupBy(a => a.Label).ToDictionary(g => g.Key, g => g.First());
        var levels = new StoryLevels(m);
        foreach (var a in m.AreaAssigns)
        {
            var story = levels.Index(a.Story);
            if (story < 0 || !areas.TryGetValue(a.Label, out var area)) continue;
            var corners = new List<Xyz>();
            for (var i = 0; i < area.PointNames.Count; i++)
            {
                var below = i < area.StoriesBelow.Count ? area.StoriesBelow[i] : 0;
                if (!points.TryGetValue(area.PointNames[i], out var p) || story - below < 0) { corners.Clear(); break; }
                corners.Add(levels.At(p, story - below));
            }
            if (corners.Count >= 3) yield return new PhysicalArea(a.Label, a.Story, area.Kind, a.Section, corners);
        }
    }

    public static Xyz At(StructuralModel m, PlanPoint p, int storyIndex) => new(p.X, p.Y, m.Elevation(storyIndex) - p.Below);

    private static Dictionary<string, PlanPoint> PointMap(StructuralModel m) =>
        m.Points.GroupBy(p => p.Name).ToDictionary(g => g.Key, g => g.First());
}

/// <summary>The stories' places and elevations of a model that does not change meanwhile, worked out once: asked of the model
/// itself, each corner of each member added up the story heights again.</summary>
public sealed class StoryLevels
{
    private readonly Dictionary<string, int> _index = new(StringComparer.OrdinalIgnoreCase);
    private readonly double[] _z;

    public StoryLevels(StructuralModel m)
    {
        _z = new double[m.Stories.Count];
        for (var i = 0; i < _z.Length; i++)
        {
            _index.TryAdd(m.Stories[i].Name, i);
            _z[i] = m.IsBase(i) ? m.Stories[i].Elevation : _z[i - 1] + m.Stories[i].Height;
        }
    }

    public int Count => _z.Length;
    /// <summary>As <see cref="StructuralModel.StoryIndex"/>: -1 when there is no such story.</summary>
    public int Index(string story) => _index.GetValueOrDefault(story, -1);
    /// <summary>As <see cref="StructuralModel.Elevation"/>.</summary>
    public double Elevation(int story) => _z[story];
    public Xyz At(PlanPoint p, int story) => new(p.X, p.Y, _z[story] - p.Below);
}

/// <summary>The first plan point at a place in plan (within the tolerance both ways), found without going through them all.</summary>
public sealed class PlanPlaces
{
    // Cells of one unit: a place within the tolerance of a cell's edge looks in the next cell too.
    private readonly Dictionary<(long, long), List<int>> _cells = [];
    private readonly List<PlanPoint> _points;
    private readonly double _tolerance;

    public PlanPlaces(List<PlanPoint> points, double tolerance)
    {
        (_points, _tolerance) = (points, tolerance);
        for (var i = 0; i < points.Count; i++)
        {
            var cell = (Cell(points[i].X), Cell(points[i].Y));
            if (!_cells.TryGetValue(cell, out var at)) _cells[cell] = at = [];
            at.Add(i);
        }
    }

    private static long Cell(double v) => double.IsFinite(v) && Math.Abs(v) < 1e15 ? (long)Math.Floor(v) : long.MinValue;

    public PlanPoint? At(double x, double y)
    {
        var first = int.MaxValue;
        long x1 = Cell(x - _tolerance), x2 = Cell(x + _tolerance), y1 = Cell(y - _tolerance), y2 = Cell(y + _tolerance);
        for (var i = x1; ; i = x2)
        {
            for (var j = y1; ; j = y2)
            {
                if (_cells.TryGetValue((i, j), out var here))
                    foreach (var n in here)
                        if (n < first && Math.Abs(_points[n].X - x) <= _tolerance && Math.Abs(_points[n].Y - y) <= _tolerance) { first = n; break; }
                if (j == y2) break;
            }
            if (i == x2) break;
        }
        return first == int.MaxValue ? null : _points[first];
    }
}
