using CsiProMax.E2k;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The shapes of a drawn section designer section, from its SDSECTION lines, and the section values that follow from them
/// (Ahmed 2026-12-23: no modelling item closed as "can't do"). Only the shapes whose record an ETABS 23.2 file showed are
/// taken: E9 (concrete rectangle, arc, steel I, reference point, line and circle), V03 and V03b (angle, pipe), SD2 (rectangle
/// of bars) and a real model's CORE1 (polygon, single bars). EdbEdits.SdShapes.cs writes them.
/// </summary>
public sealed class SdShapes
{
    public enum Kind { SteelI = 1, Angle = 4, Pipe = 7, Rectangle = 9, Arc = 11, Polygon = 24, Bar = 30, BarRectangle = 32, RefPoint = 40, RefLine = 41, RefCircle = 42 }

    /// <summary>One shape: its sizes as its line gives them (Size), its outline about the section's origin (none for bars and
    /// reference shapes) and the box it takes (which reference shapes count in, E9).</summary>
    public sealed record Shape(Kind Kind, string Material, double[] Size, double X, double Y, (double X, double Y)[] Outline, (double Left, double Right, double Bottom, double Top) Box)
    {
        public bool Solid => Outline.Length > 0;
        public string Bar { get; init; } = "";
        public string[] EdgeBars { get; init; } = [];
        public int[] EdgeCounts { get; init; } = [];
        public string[] CornerBars { get; init; } = [];
        public string TieBar { get; init; } = "";
    }

    static readonly Dictionary<string, Kind> Words = new(StringComparer.OrdinalIgnoreCase)
    {
        ["CONCRETE RECTANGULAR"] = Kind.Rectangle, ["STEEL I/WIDE FLANGE"] = Kind.SteelI, ["STEEL ANGLE"] = Kind.Angle, ["STEEL PIPE"] = Kind.Pipe,
        ["ARC"] = Kind.Arc, ["POLYGON"] = Kind.Polygon, ["REBAR"] = Kind.Bar, ["RECT REBAR"] = Kind.BarRectangle,
        ["REF POINT"] = Kind.RefPoint, ["REF LINE"] = Kind.RefLine, ["REF CIRCLE"] = Kind.RefCircle,
    };

    // The words each kind's first line may have besides SHAPE, MATERIAL and SHAPETYPE: any other (ROT, REBARMATERIAL) is not
    // in a record we have seen.
    static readonly Dictionary<Kind, string[]> Keys = new()
    {
        [Kind.Rectangle] = ["D", "B", "XC", "YC"], [Kind.SteelI] = ["D", "B", "TF", "TW", "XC", "YC"], [Kind.Angle] = ["D", "B", "TF", "TW", "XC", "YC"], [Kind.Pipe] = ["D", "T", "XC", "YC"],
        [Kind.Arc] = ["R", "T", "SA", "ROTN", "XC", "YC"], [Kind.Polygon] = ["NUMCORNERPTS"], [Kind.Bar] = ["BARSIZE", "XC", "YC"], [Kind.BarRectangle] = ["D", "B", "XC", "YC"],
        [Kind.RefPoint] = ["XC", "YC"], [Kind.RefLine] = ["X1", "Y1", "X2", "Y2"], [Kind.RefCircle] = ["D", "XC", "YC"],
    };

    /// <summary>The shapes of a section's lines after its header, or null with why one is not written.</summary>
    public static List<Shape>? Read(IReadOnlyList<List<string>> lines, double lengthM, out string why)
    {
        why = "";
        var shapes = new List<Shape>();
        foreach (var group in lines.GroupBy(l => Word(l, "SHAPE")))
        {
            var rows = group.ToList();
            if (group.Key != (shapes.Count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)) { why = $"shape {group.Key}, out of order"; return null; }
            var first = rows[0];
            var type = Word(first, "SHAPETYPE");
            if (!Words.TryGetValue(type, out var kind)) { why = $"shape {group.Key}, a {type}"; return null; }
            if (KeysOf(first).Except([.. Keys[kind], "SHAPE", "MATERIAL", "SHAPETYPE"]).FirstOrDefault(k => !(k == "ROT" && Number(first, k) == 0)) is { } other) { why = $"shape {group.Key}, a {type} with {other}"; return null; }
            double N(string key) => Number(first, key) ?? 0;
            var (x, y, material) = (N("XC"), N("YC"), Word(first, "MATERIAL"));
            Shape? shape = null;
            switch (kind)
            {
                case Kind.Rectangle when rows.Count == 1 && N("D") > 0 && N("B") > 0:
                    shape = Drawn(kind, material, [N("D"), N("B")], x, y, Centred(N("B"), N("D")));
                    break;
                case Kind.SteelI when rows.Count == 1 && N("D") > 2 * N("TF") && N("B") > N("TW") && N("TF") > 0 && N("TW") > 0:
                    var (d, b, tf, tw) = (N("D"), N("B"), N("TF"), N("TW"));
                    shape = Drawn(kind, material, [d, b, tf, tw], x, y, [(-b / 2, d / 2), (b / 2, d / 2), (b / 2, d / 2 - tf), (tw / 2, d / 2 - tf), (tw / 2, tf - d / 2), (b / 2, tf - d / 2),
                        (b / 2, -d / 2), (-b / 2, -d / 2), (-b / 2, tf - d / 2), (-tw / 2, tf - d / 2), (-tw / 2, d / 2 - tf), (-b / 2, d / 2 - tf)]);
                    break;
                case Kind.Angle when rows.Count == 1 && N("D") > N("TF") && N("B") > N("TW") && N("TF") > 0 && N("TW") > 0:
                    shape = Drawn(kind, material, [N("D"), N("B"), N("TF"), N("TW")], x, y, [.. EdbEdits.AngleOutline(N("D"), N("B"), N("TF"), N("TW")).Select(p => (p.X - N("B") / 2, p.Y - N("D") / 2))]);
                    break;
                case Kind.Pipe when rows.Count == 1 && N("T") > 0 && N("D") > 2 * N("T"):
                    // One outline: round the outside, in along the seam, and round the inside the other way.
                    shape = Drawn(kind, material, [N("D"), N("T")], x, y, [.. Facets(N("D") / 2, 0, 360, lengthM), .. Facets(N("D") / 2 - N("T"), 0, 360, lengthM).Reverse()]);
                    break;
                case Kind.Arc when rows.Count == 1 && N("R") > 0 && N("T") > 0 && N("SA") is > 0 and < 360:
                    // R is the inside; SA about ROTN; corners on a full circle's own (E9: every 11.25 degrees) and at the two ends.
                    var (from, to) = (N("ROTN") - N("SA") / 2, N("ROTN") + N("SA") / 2);
                    shape = Drawn(kind, material, [N("R"), N("T"), N("SA"), N("ROTN")], x, y, [.. Facets(N("R") + N("T"), from, to, lengthM).Reverse(), .. Facets(N("R"), from, to, lengthM)]);
                    break;
                case Kind.Polygon when N("NUMCORNERPTS") is >= 3 and var count && rows.Count == count + 1:
                    var points = rows.Skip(1).Select(r => (X: Number(r, "X"), Y: Number(r, "Y"), At: Number(r, "POLYCORNER"))).ToList();
                    if (points.Select((p, i) => p.X is null || p.Y is null || p.At != i + 1).Any(bad => bad)) break;
                    var outline = points.Select(p => (p.X!.Value, p.Y!.Value)).ToArray();
                    if (Crosses(outline)) { why = $"shape {group.Key}, a polygon whose sides cross"; return null; }
                    var (area, cx, cy) = Middle(outline);
                    if (area != 0) shape = Drawn(kind, material, [], 0, 0, outline) with { X = cx, Y = cy };
                    break;
                case Kind.Bar when rows.Count == 1 && Word(first, "BARSIZE") is { Length: > 0 } size:
                    shape = new Shape(kind, material, [], x, y, [], (x, x, y, y)) { Bar = size };
                    break;
                case Kind.BarRectangle when rows.Count == 10 && N("D") > 0 && N("B") > 0:
                    string Part(string part, int at, string key) => rows.Find(r => Number(r, part) == at) is { } r ? Word(r, key) : "";
                    var edges = Enumerable.Range(1, 4).Select(i => Part("EDGE", i, "EDGEBARSIZE")).ToArray();
                    var counts = Enumerable.Range(1, 4).Select(i => int.TryParse(Part("EDGE", i, "EDGEBARNUMBER"), out var n) ? n : -1).ToArray();
                    var corners = Enumerable.Range(1, 4).Select(i => Part("CORNER", i, "CORNERBARSIZE")).ToArray();
                    if (counts.Any(c => c < 0)) { why = $"shape {group.Key}, a rectangle of bars by their spacing"; return null; }
                    if (edges.Concat(corners).Append(Word(rows[^1], "TIEBARSIZE")).Any(s => s.Length == 0)) break;
                    shape = new Shape(kind, material, [N("D"), N("B")], x, y, [], (x - N("B") / 2, x + N("B") / 2, y - N("D") / 2, y + N("D") / 2))
                        { EdgeBars = edges, EdgeCounts = counts, CornerBars = corners, TieBar = Word(rows[^1], "TIEBARSIZE") };
                    break;
                case Kind.RefPoint when rows.Count == 1: shape = new Shape(kind, "", [], x, y, [], (x, x, y, y)); break;
                case Kind.RefLine when rows.Count == 1:
                    var (x1, y1, x2, y2) = (N("X1"), N("Y1"), N("X2"), N("Y2"));
                    shape = new Shape(kind, "", [x1, y1, x2, y2], (x1 + x2) / 2, (y1 + y2) / 2, [], (Math.Min(x1, x2), Math.Max(x1, x2), Math.Min(y1, y2), Math.Max(y1, y2)));
                    break;
                case Kind.RefCircle when rows.Count == 1 && N("D") > 0:
                    shape = new Shape(kind, "", [N("D")], x, y, [], (x - N("D") / 2, x + N("D") / 2, y - N("D") / 2, y + N("D") / 2));
                    break;
            }
            if (shape is null) { why = $"shape {group.Key}, a {type} of these sizes"; return null; }
            shapes.Add(shape);
        }
        if (!shapes.Any(s => s.Solid)) { why = "no shape with an area"; return null; }
        return shapes;
    }

    static Shape Drawn(Kind kind, string material, double[] size, double x, double y, (double X, double Y)[] about)
    {
        var o = about.Select(p => (X: p.X + x, Y: p.Y + y)).ToArray();
        return new(kind, material, size, x, y, o, (o.Min(p => p.X), o.Max(p => p.X), o.Min(p => p.Y), o.Max(p => p.Y)));
    }

    // Top left first, clockwise (E9's rectangle).
    static (double, double)[] Centred(double b, double d) => [(-b / 2, d / 2), (b / 2, d / 2), (b / 2, -d / 2), (-b / 2, -d / 2)];

    static IEnumerable<(double X, double Y)> Facets(double radius, double from, double to, double lengthM)
    {
        var step = 360.0 / EdbEdits.PipeSides(radius * lengthM, lengthM);
        (double, double) At(double a) => (radius * Math.Cos(a * Math.PI / 180), radius * Math.Sin(a * Math.PI / 180));
        yield return At(from);
        for (var k = Math.Floor(from / step) + 1; k * step < to - 1e-9; k++) if (k * step > from + 1e-9) yield return At(k * step);
        yield return At(to);
    }

    static string Word(List<string> line, string key) => E2kText.Value(line, key) is { } v ? E2kText.Unquote(v) : "";
    static double? Number(List<string> line, string key) => E2kText.TryNumber(E2kText.Value(line, key), out var v) ? v : null;
    static IEnumerable<string> KeysOf(List<string> line) => line.Where((_, i) => i % 2 == 0);

    static (double Area, double X, double Y) Middle((double X, double Y)[] p)
    {
        double a = 0, x = 0, y = 0;
        for (var i = 0; i < p.Length; i++)
        {
            var (s, t) = (p[i], p[(i + 1) % p.Length]);
            var c = s.X * t.Y - t.X * s.Y;
            a += c / 2; x += (s.X + t.X) * c / 6; y += (s.Y + t.Y) * c / 6;
        }
        return a == 0 ? (0, 0, 0) : (Math.Abs(a), x / a, y / a);
    }

    static bool Crosses((double X, double Y)[] p)
    {
        for (var i = 0; i < p.Length; i++)
            for (var k = i + 2; k < p.Length; k++)
                if ((k + 1) % p.Length != i && Cut(p[i], p[i + 1], p[k], p[(k + 1) % p.Length]) is not null) return true;
        return false;
    }

    // Where two sides cross between their ends, or null.
    static (double X, double Y)? Cut((double X, double Y) a, (double X, double Y) b, (double X, double Y) c, (double X, double Y) d)
    {
        double ux = b.X - a.X, uy = b.Y - a.Y, vx = d.X - c.X, vy = d.Y - c.Y, cross = ux * vy - uy * vx;
        if (Math.Abs(cross) < 1e-12 * (Math.Abs(ux) + Math.Abs(uy)) * (Math.Abs(vx) + Math.Abs(vy))) return null;
        double s = ((c.X - a.X) * vy - (c.Y - a.Y) * vx) / cross, t = ((c.X - a.X) * uy - (c.Y - a.Y) * ux) / cross;
        return s is > 1e-9 and < 1 - 1e-9 && t is > 1e-9 and < 1 - 1e-9 ? (a.X + s * ux, a.Y + s * uy) : null;
    }

    /// <summary>What the frame record holds of the section, about its own middle; 3 is across (x), 2 is up (y); I23 has ETABS's sign (E9).</summary>
    public sealed record Values(double Area, double X, double Y, double I33, double I22, double I23, double As2, double As3, double Z33, double Z22);

    /// <summary>
    /// The section values of the shapes, each counted by <paramref name="ratio"/> times its area (E9: the shape's E over the
    /// section material's; every value but the shear areas, 0.5% and 3% low, agrees to 1e-6 there). Where two shapes lie on each other the later one
    /// counts, and a steel one before a concrete one: E9 has no such place, so that is not proven. Bars are not counted (E2).
    /// The shear areas are I^2 over the integral of Q^2 / width, by the same strips.
    /// </summary>
    /// <param name="strength">What each counts by in the plastic moduli: its yield stress or f'c over the section material's (E9: 344.74 / 27.58).</param>
    public static Values Work(IReadOnlyList<Shape> shapes, Func<Shape, double> ratio, Func<Shape, double>? strength = null)
    {
        if (strength is not null)
        {
            var strong = Work(shapes, strength);
            return Work(shapes, ratio) with { Z33 = strong.Z33, Z22 = strong.Z22 };
        }
        var solids = shapes.Where(s => s.Solid).Select(s => (s.Outline, Ratio: ratio(s), Steel: s.Kind is Kind.SteelI or Kind.Angle or Kind.Pipe)).ToList();
        solids = [.. solids.Where(s => !s.Steel), .. solids.Where(s => s.Steel)];
        var up = Strips([.. solids.Select(s => (s.Outline, s.Ratio))]);
        var across = Strips([.. solids.Select(s => (s.Outline.Select(p => (p.Y, p.X)).ToArray(), s.Ratio))]);
        double area = up.Sum(s => s.A), x = up.Sum(s => s.Ax) / area, y = up.Sum(s => s.Ay) / area;
        double i33 = up.Sum(s => s.Ayy) - area * y * y, i22 = up.Sum(s => s.Axx) - area * x * x, i23 = up.Sum(s => s.Axy) - area * x * y;
        return new(area, x, y, i33, i22, Math.Abs(i23) < 1e-9 * (i33 + i22) ? 0 : -i23, ShearArea(up, y, i33), ShearArea(across, x, i22), Plastic(up, area), Plastic(across, area));
    }

    // A strip between two heights: its area and moments about the origin.
    readonly record struct Strip(double Low, double High, double A, double Ax, double Ay, double Axx, double Ayy, double Axy);

    static List<Strip> Strips(List<((double X, double Y)[] Outline, double Ratio)> shapes)
    {
        var sides = shapes.SelectMany((s, i) => s.Outline.Select((p, k) => (Shape: i, A: p, B: s.Outline[(k + 1) % s.Outline.Length]))).ToList();
        var heights = new List<double>(sides.Select(s => s.A.Y));
        for (var i = 0; i < sides.Count; i++)
            for (var k = i + 1; k < sides.Count; k++)
                if (sides[i].Shape != sides[k].Shape && Cut(sides[i].A, sides[i].B, sides[k].A, sides[k].B) is { } cut) heights.Add(cut.Y);
        heights.Sort();
        var size = heights[^1] - heights[0];
        var strips = new List<Strip>();
        for (var h = 0; h < heights.Count - 1; h++)
        {
            if (heights[h + 1] - heights[h] < 1e-10 * size) continue;
            var parts = Math.Max(1, (int)Math.Ceiling((heights[h + 1] - heights[h]) / size * 400));
            for (var part = 0; part < parts; part++)
            {
                double low = heights[h] + (heights[h + 1] - heights[h]) * part / parts, high = heights[h] + (heights[h + 1] - heights[h]) * (part + 1) / parts;
                double a = 0, ax = 0, ay = 0, axx = 0, ayy = 0, axy = 0;
                // Widths change evenly in a strip, so three Gauss points give every moment exactly.
                foreach (var (at, weight) in new[] { (-Math.Sqrt(0.6), 5.0 / 18), (0.0, 8.0 / 18), (Math.Sqrt(0.6), 5.0 / 18) })
                {
                    var y = (low + high) / 2 + at * (high - low) / 2;
                    foreach (var (from, to, ratio) in Widths(shapes, y))
                    {
                        var w = weight * (high - low) * ratio;
                        double l = to - from, l2 = (to * to - from * from) / 2;
                        a += w * l; ax += w * l2; ay += w * l * y; axx += w * (to * to * to - from * from * from) / 3; ayy += w * l * y * y; axy += w * l2 * y;
                    }
                }
                strips.Add(new(low, high, a, ax, ay, axx, ayy, axy));
            }
        }
        return strips;
    }

    // What lies across one height, left to right: the last shape that covers each stretch, and its ratio.
    static List<(double From, double To, double Ratio)> Widths(List<((double X, double Y)[] Outline, double Ratio)> shapes, double y)
    {
        var cover = shapes.Select(s =>
        {
            var cuts = new List<double>();
            for (var i = 0; i < s.Outline.Length; i++)
            {
                var (a, b) = (s.Outline[i], s.Outline[(i + 1) % s.Outline.Length]);
                if (a.Y > y != b.Y > y) cuts.Add(a.X + (y - a.Y) / (b.Y - a.Y) * (b.X - a.X));
            }
            cuts.Sort();
            return cuts;
        }).ToList();
        var marks = cover.SelectMany(c => c).Distinct().Order().ToList();
        var widths = new List<(double, double, double)>();
        for (var i = 0; i < marks.Count - 1; i++)
        {
            var middle = (marks[i] + marks[i + 1]) / 2;
            for (var s = shapes.Count - 1; s >= 0; s--)
                if (cover[s].Count(c => c < middle) % 2 == 1) { widths.Add((marks[i], marks[i + 1], shapes[s].Ratio)); break; }
        }
        return widths;
    }

    static double ShearArea(List<Strip> strips, double middle, double inertia)
    {
        double below = 0, sum = 0;
        foreach (var s in strips)
        {
            var q = s.Ay - middle * s.A;
            // A gap between two shapes carries nothing: ETABS gave E9's three apart shapes 68% of their area.
            if (s.A > 0) { var mean = below + q / 2; sum += mean * mean * (s.High - s.Low) * (s.High - s.Low) / s.A; }
            below += q;
        }
        return inertia * inertia / sum;
    }

    static double Plastic(List<Strip> strips, double area)
    {
        double below = 0, moment = 0, total = strips.Sum(s => s.Ay);
        foreach (var s in strips)
        {
            if (below + s.A < area / 2) { below += s.A; moment += s.Ay; continue; }
            // The strip the half area falls in, at an even width.
            var part = s.A == 0 ? 0 : (area / 2 - below) / s.A;
            moment += s.A * part * (s.Low + (s.High - s.Low) * part / 2);
            break;
        }
        return total - 2 * moment;
    }

    /// <summary>
    /// The torsion constant: solid concrete shapes together (one that stands alone by the rules ETABS's own rectangles follow, others
    /// by the warping function on a mesh of their own corners), and each thin shape its own, by <paramref name="ratio"/> (its G over
    /// the section material's), less the concrete it stands in. ETABS works E9's out by a mesh of the whole; ours is 0.02% off.
    /// </summary>
    public static double Torsion(IReadOnlyList<Shape> shapes, Func<Shape, double> ratio)
    {
        var solid = shapes.Where(s => s.Kind is Kind.Rectangle or Kind.Polygon).ToList();
        var j = solid is [{ Kind: Kind.Rectangle } only] ? ratio(only) * EdbEdits.RectangleTorsion(only.Size[0], only.Size[1]) : solid.Count == 0 ? 0 : SdTorsion.Of([.. solid.Select(s => (s.Outline, ratio(s)))]);
        foreach (var s in shapes.Where(s => s.Solid && !solid.Contains(s)))
        {
            var own = s.Kind switch
            {
                Kind.SteelI => EdbEdits.IShapeTorsion(s.Size[0], s.Size[1], s.Size[2], s.Size[3]),
                Kind.Pipe => EdbEdits.PipeTorsion(s.Size[0], s.Size[1]),
                Kind.Angle => EdbEdits.MeshTorsion([0, s.Size[3], s.Size[1]], [0, s.Size[2], s.Size[0]], EdbEdits.AngleOutline(s.Size[0], s.Size[1], s.Size[2], s.Size[3]), s.Size[0] * s.Size[3] + (s.Size[1] - s.Size[3]) * s.Size[2]),
                _ => Middle(s.Outline).Area * s.Size[1] * s.Size[1] / 3,
            };
            var under = solid.LastOrDefault(c => Inside(c.Outline, s.Kind == Kind.Arc ? s.Outline[0] : (s.X, s.Y)));
            j += (ratio(s) - (under is null ? 0 : ratio(under))) * own;
        }
        return j;
    }

    internal static bool Inside((double X, double Y)[] outline, (double X, double Y) p)
    {
        var inside = false;
        for (var i = 0; i < outline.Length; i++)
        {
            var (a, b) = (outline[i], outline[(i + 1) % outline.Length]);
            if (a.Y > p.Y != b.Y > p.Y && p.X < a.X + (p.Y - a.Y) / (b.Y - a.Y) * (b.X - a.X)) inside = !inside;
        }
        return inside;
    }
}

/// <summary>The torsion constant of solid shapes that may touch or lie on each other: the warping function on rectangles between
/// lines through every corner, a cell being the last shape its centre is in. Exact as the mesh is made finer.</summary>
static class SdTorsion
{
    const int Cells = 90;

    public static double Of(IReadOnlyList<((double X, double Y)[] Outline, double Ratio)> shapes)
    {
        var (xs, ys) = (Lines(shapes.SelectMany(s => s.Outline.Select(p => p.X))), Lines(shapes.SelectMany(s => s.Outline.Select(p => p.Y))));
        int nx = xs.Length, ny = ys.Length;
        var cells = new List<(int[] Nodes, double X, double Y, double W, double H, double G)>();
        for (var i = 0; i < nx - 1; i++)
            for (var k = 0; k < ny - 1; k++)
            {
                (double X, double Y) middle = ((xs[i] + xs[i + 1]) / 2, (ys[k] + ys[k + 1]) / 2);
                for (var s = shapes.Count - 1; s >= 0; s--)
                    if (SdShapes.Inside(shapes[s].Outline, middle))
                    {
                        cells.Add(([i * ny + k, (i + 1) * ny + k, (i + 1) * ny + k + 1, i * ny + k + 1], middle.X, middle.Y, xs[i + 1] - xs[i], ys[k + 1] - ys[k], shapes[s].Ratio));
                        break;
                    }
            }
        // About the middle, so the numbers stay small.
        double total = cells.Sum(c => c.G * c.W * c.H), cx = cells.Sum(c => c.G * c.W * c.H * c.X) / total, cy = cells.Sum(c => c.G * c.W * c.H * c.Y) / total;
        int[] sx = [-1, 1, 1, -1], sy = [-1, -1, 1, 1];
        var load = new double[nx * ny];
        var diagonal = new double[nx * ny];
        double polar = 0;
        static double Stiff(double w, double h, int same, int also) => h / w / 4 * same * (1 + also / 3.0) + w / h / 4 * also * (1 + same / 3.0);
        foreach (var c in cells)
        {
            double x = c.X - cx, y = c.Y - cy;
            polar += c.G * c.W * c.H * (x * x + y * y + (c.W * c.W + c.H * c.H) / 12);
            for (var a = 0; a < 4; a++)
            {
                // The load of the twist, y d/dx - x d/dy, over the cell.
                load[c.Nodes[a]] += c.G * (sx[a] * c.H / 2 * (y + sy[a] * c.H / 6) - sy[a] * c.W / 2 * (x + sx[a] * c.W / 6));
                diagonal[c.Nodes[a]] += c.G * Stiff(c.W, c.H, 1, 1);
            }
        }
        // Conjugate gradients; the constants left free in each part cancel out of the answer.
        var (u, r) = (new double[load.Length], (double[])load.Clone());
        var z = r.Select((v, i) => diagonal[i] > 0 ? v / diagonal[i] : 0).ToArray();
        var p = (double[])z.Clone();
        double rz = Dot(r, z), start = rz;
        for (var step = 0; step < 4000 && rz > 1e-18 * start; step++)
        {
            var q = new double[load.Length];
            foreach (var c in cells)
                for (var a = 0; a < 4; a++)
                    for (var b = 0; b < 4; b++) q[c.Nodes[a]] += c.G * Stiff(c.W, c.H, sx[a] * sx[b], sy[a] * sy[b]) * p[c.Nodes[b]];
            var alpha = rz / Dot(p, q);
            for (var i = 0; i < u.Length; i++) { u[i] += alpha * p[i]; r[i] -= alpha * q[i]; z[i] = diagonal[i] > 0 ? r[i] / diagonal[i] : 0; }
            var next = Dot(r, z);
            for (var i = 0; i < p.Length; i++) p[i] = z[i] + next / rz * p[i];
            rz = next;
        }
        return polar - Dot(load, u);
    }

    static double Dot(double[] a, double[] b) { var s = 0.0; for (var i = 0; i < a.Length; i++) s += a[i] * b[i]; return s; }

    static double[] Lines(IEnumerable<double> corners)
    {
        var at = corners.Order().ToList();
        var size = at[^1] - at[0];
        var lines = new List<double> { at[0] };
        foreach (var c in at.Skip(1))
        {
            var from = lines[^1];
            if (c - from < 1e-9 * size) continue;
            var n = Math.Max(1, (int)Math.Ceiling((c - from) / size * Cells));
            for (var i = 1; i <= n; i++) lines.Add(i == n ? c : from + (c - from) * i / n);
        }
        return [.. lines];
    }
}
