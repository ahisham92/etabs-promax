using System.Text.Json;
using System.Text.Json.Nodes;
using ACadSharp;
using ACadSharp.Entities;
using CsiProMax.Assistant.Etabs;
using CSMath;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// An architectural plan (.dxf or .dwg) as a background to model on (Ahmed 2026-12-31), for ETABS, SAP2000 and SAFE models: every line,
/// polyline, arc, circle, ellipse and spline of the drawing as plain paths in the drawing's own units, with what its blocks hold
/// drawn out where each block stands, and its text. The Engine draws them under a story; nothing of it goes into the model or its
/// file, so the program's own file stays as the program writes it.
/// </summary>
public static class ArchPlan
{
    /// <summary>The most paths a plan is drawn with; past it the rest is left out and the answer says how many.</summary>
    internal const int Most = 150_000;
    /// <summary>Blocks in blocks are drawn out to this depth, so a drawing whose blocks hold each other still ends.</summary>
    const int Deep = 12;

    public static IReadOnlyList<Tool> All { get; } =
    [
        new("read_plan_drawing",
            "Reads an architectural plan (.dxf or .dwg) on this PC for the background of the CSI ProMax Engine's plan and 3-D views: its layers, and its lines, polylines, arcs, circles and text as paths [x, y, ...] in the drawing's own units, with its blocks drawn out. Changes nothing. To read a drawing as data for modelling use read_cad_drawing.",
            """{"type":"object","required":["path"],"properties":{"path":{"type":"string","description":"The drawing's full path."}}}""",
            Ask.Never, (a, _) => Read(a.Text("path"))),
    ];

    static JsonNode Read(string path)
    {
        path = path.Trim().Trim('"');
        if (!Path.GetExtension(path).Equals(".dxf", StringComparison.OrdinalIgnoreCase) && !Path.GetExtension(path).Equals(".dwg", StringComparison.OrdinalIgnoreCase))
            throw new ToolInputException("An architectural plan is a .dxf or a .dwg file.");
        if (!File.Exists(path)) throw new ToolInputException($"There is no file {path}.");
        CadDocument doc;
        try { doc = CsiProMax.Tools.ReadCadDrawingTool.Open(path); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new ToolInputException($"{Path.GetFileName(path)} could not be read ({ex.Message}). Save it in AutoCAD as DXF, or as a 2018 or 2013 DWG, and import that.");
        }
        return Paths(doc, Path.GetFileName(path));
    }

    sealed class Out
    {
        public readonly List<string> Layers = [];
        public readonly Dictionary<string, int> At = new(StringComparer.OrdinalIgnoreCase);
        public readonly List<(int Layer, double[] Points)> Paths = [];
        public readonly List<(int Layer, double X, double Y, double Height, double Turn, string Text)> Texts = [];
        public int Skipped, Unread;
        public int Layer(string name)
        {
            if (At.TryGetValue(name, out var i)) return i;
            Layers.Add(name);
            return At[name] = Layers.Count - 1;
        }
        public void Path(int layer, double[] points)
        {
            if (points.Length < 4 || points.Any(v => double.IsNaN(v) || double.IsInfinity(v))) return;
            if (Paths.Count >= Most) { Skipped++; return; }
            Paths.Add((layer, points));
        }
    }

    /// <summary>A plan transform: x' = A x + C y + E, y' = B x + D y + F.</summary>
    readonly record struct Move(double A, double B, double C, double D, double E, double F)
    {
        public static readonly Move None = new(1, 0, 0, 1, 0, 0);
        public (double X, double Y) On(double x, double y) => (A * x + C * y + E, B * x + D * y + F);
        /// <summary>This one after <paramref name="first"/>.</summary>
        public Move After(Move first)
        {
            var (e, f) = On(first.E, first.F);
            return new(A * first.A + C * first.B, B * first.A + D * first.B, A * first.C + C * first.D, B * first.C + D * first.D, e, f);
        }
    }

    internal static JsonObject Paths(CadDocument doc, string file)
    {
        var o = new Out();
        // Layers switched off or frozen in the drawing stay off here, until they are ticked in the plan's options.
        foreach (var e in doc.Entities) Draw(e, Move.None, null, 0, o);
        if (o.Paths.Count == 0) throw new ToolInputException($"{file} has no lines, polylines, arcs or circles to show.");
        var hidden = doc.Layers.Where(l => !l.IsOn || l.Flags.HasFlag(ACadSharp.Tables.LayerFlags.Frozen)).Select(l => l.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // A drawing far from its origin (survey coordinates) keeps its place: the numbers are written to a hundred-millionth of the plan's size.
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (var (_, p) in o.Paths)
            for (var i = 0; i + 1 < p.Length; i += 2) { minX = Math.Min(minX, p[i]); maxX = Math.Max(maxX, p[i]); minY = Math.Min(minY, p[i + 1]); maxY = Math.Max(maxY, p[i + 1]); }
        var size = Math.Max(Math.Max(maxX - minX, maxY - minY), 1e-9);
        var digits = Math.Clamp(8 - (int)Math.Ceiling(Math.Log10(size)), 0, 9);
        double R(double v) => Math.Round(v, digits);
        var counts = o.Paths.GroupBy(p => p.Layer).ToDictionary(g => g.Key, g => g.Count());
        return new JsonObject
        {
            ["file"] = file,
            // The drawing's own unit where it says one ($INSUNITS), for the form's list to open at.
            ["units"] = doc.Header.InsUnits switch { ACadSharp.Types.Units.UnitsType.Inches => "in", ACadSharp.Types.Units.UnitsType.Feet => "ft", ACadSharp.Types.Units.UnitsType.Millimeters => "mm", ACadSharp.Types.Units.UnitsType.Centimeters => "cm", ACadSharp.Types.Units.UnitsType.Meters => "m", _ => null },
            ["extents"] = new JsonArray(R(minX), R(minY), R(maxX), R(maxY)),
            ["layers"] = new JsonArray(o.Layers.Select((l, i) => (JsonNode)new JsonObject { ["name"] = l, ["count"] = counts.GetValueOrDefault(i), ["off"] = hidden.Contains(l), ["color"] = Colour(doc, l) }).ToArray()),
            ["paths"] = new JsonArray(o.Paths.Select(p => (JsonNode)new JsonArray([JsonValue.Create(p.Layer), .. p.Points.Select(v => (JsonNode)JsonValue.Create(R(v)))])).ToArray()),
            ["texts"] = new JsonArray(o.Texts.Select(t => (JsonNode)new JsonArray(t.Layer, R(t.X), R(t.Y), R(t.Height), Math.Round(t.Turn, 6), t.Text)).ToArray()),
            ["left_out"] = o.Skipped,
            ["not_drawn"] = o.Unread,
        };
    }

    /// <summary>The layer's colour as #rrggbb; null for the drawing's black/white (7), which each program draws to suit its ground.</summary>
    static string? Colour(CadDocument doc, string layer)
    {
        if (!doc.Layers.TryGetValue(layer, out var l) || l.Color.Index == 7 || l.Color.IsByLayer || l.Color.IsByBlock) return null;
        return $"#{l.Color.R:x2}{l.Color.G:x2}{l.Color.B:x2}";
    }

    static void Draw(Entity e, Move m, string? blockLayer, int depth, Out o)
    {
        if (e.IsInvisible) return;
        // What stands on layer 0 in a block is on the layer the block is inserted on, as AutoCAD has it.
        var name = e.Layer?.Name ?? "0";
        if (blockLayer is not null && name == "0") name = blockLayer;
        double[] Line(IEnumerable<(double X, double Y)> points) => [.. points.Select(p => m.On(p.X, p.Y)).SelectMany(p => new[] { p.X, p.Y })];
        switch (e)
        {
            case Line l: o.Path(o.Layer(name), Line([(l.StartPoint.X, l.StartPoint.Y), (l.EndPoint.X, l.EndPoint.Y)])); break;
            case LwPolyline p: o.Path(o.Layer(name), Line(Bulged([.. p.Vertices.Select(v => (v.Location.X, v.Location.Y, v.Bulge))], p.IsClosed))); break;
            // A mesh's corners are no line to follow.
            case Polyline2D p: o.Path(o.Layer(name), Line(Bulged([.. p.Vertices.Select(v => (v.Location.X, v.Location.Y, v.Bulge))], p.IsClosed))); break;
            case Polyline3D p: o.Path(o.Layer(name), Line(Bulged([.. p.Vertices.Select(v => (v.Location.X, v.Location.Y, 0.0))], p.IsClosed))); break;
            case Arc a:
            {
                var sweep = a.EndAngle - a.StartAngle;
                while (sweep <= 1e-12) sweep += 2 * Math.PI;
                o.Path(o.Layer(name), Line(Round(a.Center.X, a.Center.Y, a.Radius, a.StartAngle, sweep, a.Normal.Z < 0)));
                break;
            }
            case Circle c: o.Path(o.Layer(name), Line(Round(c.Center.X, c.Center.Y, c.Radius, 0, 2 * Math.PI, c.Normal.Z < 0))); break;
            case Ellipse el:
            {
                var (ux, uy) = (el.EndPoint.X, el.EndPoint.Y);
                var (vx, vy) = (-uy * el.RadiusRatio, ux * el.RadiusRatio);
                var sweep = el.EndParameter - el.StartParameter;
                while (sweep <= 1e-12) sweep += 2 * Math.PI;
                var n = Math.Max(8, (int)Math.Ceiling(sweep / (Math.PI / 24)));
                o.Path(o.Layer(name), Line(Enumerable.Range(0, n + 1).Select(i => { var t = el.StartParameter + sweep * i / n; return (el.Center.X + ux * Math.Cos(t) + vx * Math.Sin(t), el.Center.Y + uy * Math.Cos(t) + vy * Math.Sin(t)); })));
                break;
            }
            case Spline s:
            {
                o.Path(o.Layer(name), Line(Curve(s)));
                break;
            }
            case MText t: Text(t.InsertPoint, t.Height, 0, CsiProMax.Tools.ReadCadDrawingTool.Plain(t.Value)); break;
            case TextEntity t: Text(t.InsertPoint, t.Height, t.Rotation, t.Value); break;
            case Insert i when i.Block is { } block:
            {
                if (depth >= Deep) { o.Unread++; break; }
                var (sin, cos) = Math.SinCos(i.Rotation);
                var (bx, by) = (block.BlockEntity?.BasePoint.X ?? 0, block.BlockEntity?.BasePoint.Y ?? 0);
                var into = new Move(cos * i.XScale, sin * i.XScale, -sin * i.YScale, cos * i.YScale, i.InsertPoint.X, i.InsertPoint.Y).After(new(1, 0, 0, 1, -bx, -by));
                foreach (var inner in block.Entities) Draw(inner, m.After(into), name, depth + 1, o);
                break;
            }
            default: o.Unread++; break;
        }

        void Text(XYZ at, double height, double turn, string? text)
        {
            if (string.IsNullOrWhiteSpace(text) || o.Texts.Count >= 20_000) return;
            var (x, y) = m.On(at.X, at.Y);
            var scale = Math.Sqrt(m.C * m.C + m.D * m.D);
            o.Texts.Add((o.Layer(name), x, y, height * scale, turn + Math.Atan2(m.B, m.A), text.Length > 120 ? text[..120] : text));
        }
    }

    static IEnumerable<(double X, double Y)> Round(double x, double y, double r, double start, double sweep, bool mirrored)
    {
        var n = Math.Max(6, (int)Math.Ceiling(sweep / (Math.PI / 24)));
        // Drawn from below (its normal down), a circle's X runs the other way.
        for (var i = 0; i <= n; i++) { var t = start + sweep * i / n; yield return ((mirrored ? -1 : 1) * (x + r * Math.Cos(t)), y + r * Math.Sin(t)); }
    }

    /// <summary>A spline as short lines: its own curve from the control points (de Boor), or through its fit points without them.</summary>
    static List<(double X, double Y)> Curve(Spline s)
    {
        int d = s.Degree, n = s.ControlPoints.Count;
        if (d < 1 || n <= d || s.Knots.Count < n + d + 1) return [.. (s.FitPoints.Count > 1 ? s.FitPoints : s.ControlPoints).Select(p => (p.X, p.Y))];
        var w = s.Weights.Count == n ? s.Weights : null;
        var list = new List<(double, double)>();
        for (var span = d; span < n; span++)
        {
            var (from, to) = (s.Knots[span], s.Knots[span + 1]);
            if (to - from < 1e-12) continue;
            for (var step = list.Count == 0 ? 0 : 1; step <= 8; step++)
            {
                var t = from + (to - from) * step / 8;
                var p = Enumerable.Range(span - d, d + 1).Select(i => { var k = w?[i] ?? 1; return (X: s.ControlPoints[i].X * k, Y: s.ControlPoints[i].Y * k, W: k); }).ToArray();
                for (var r = 1; r <= d; r++)
                    for (var j = d; j >= r; j--)
                    {
                        var i = span - d + j;
                        var gap = s.Knots[i + d - r + 1] - s.Knots[i];
                        var a = gap < 1e-12 ? 0 : (t - s.Knots[i]) / gap;
                        p[j] = (p[j - 1].X * (1 - a) + p[j].X * a, p[j - 1].Y * (1 - a) + p[j].Y * a, p[j - 1].W * (1 - a) + p[j].W * a);
                    }
                if (Math.Abs(p[d].W) > 1e-12) list.Add((p[d].X / p[d].W, p[d].Y / p[d].W));
            }
        }
        return list;
    }

    /// <summary>A polyline's corners with its arcs drawn out: a bulge is the tangent of a quarter of the arc's angle.</summary>
    static IEnumerable<(double X, double Y)> Bulged(List<(double X, double Y, double Bulge)> v, bool closed)
    {
        for (var i = 0; i < v.Count; i++)
        {
            yield return (v[i].X, v[i].Y);
            if (i == v.Count - 1 && !closed) yield break;
            var (a, b) = (v[i], v[(i + 1) % v.Count]);
            if (Math.Abs(a.Bulge) < 1e-9) continue;
            var angle = 4 * Math.Atan(a.Bulge);
            var (dx, dy) = (b.X - a.X, b.Y - a.Y);
            var h = (1 - a.Bulge * a.Bulge) / (4 * a.Bulge);
            var (cx, cy) = ((a.X + b.X) / 2 - dy * h, (a.Y + b.Y) / 2 + dx * h);
            var n = Math.Max(2, (int)Math.Ceiling(Math.Abs(angle) / (Math.PI / 24)));
            for (var k = 1; k < n; k++)
            {
                var (s, c) = Math.SinCos(angle * k / n);
                yield return (cx + (a.X - cx) * c - (a.Y - cy) * s, cy + (a.X - cx) * s + (a.Y - cy) * c);
            }
        }
        if (closed && v.Count > 0) yield return (v[0].X, v[0].Y);
    }
}
