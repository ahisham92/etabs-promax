using CsiProMax.E2k;

namespace CsiProMax.ProgramFiles;

/// <summary>What SAP2000 26.3's Section Designer keeps of a drawn section (S_SDProperties), learnt from its own save of 30 sections (SDS, 2026-12-24).</summary>
public sealed partial class SdShapes
{
    /// <summary>The section's values: the ones about its own upright axes, then the ones about its principal axes, <paramref name="Angle"/> turned from them.</summary>
    /// <param name="BetaMajor">Half the integral of y (x² + y²) over I33, about the principal axes; <paramref name="BetaMinor"/> the same of x, with its sign the other way round.</param>
    /// <param name="Across">Where half the strength lies, from the middle: along x (its sign the other way round) and along y; the principal ones each with its own sign.</param>
    public sealed record SapValues(Values Upright, Values Principal, double Angle, double Across, double Up, double PrincipalAcross, double PrincipalUp, double BetaMajor, double BetaMinor,
        double Left, double Right, double Bottom, double Top, double Perimeter);

    /// <summary>Both from the shapes with an area; bars and reference shapes count for nothing, not even in the size (SD29).</summary>
    public static SapValues ForSap2000(IReadOnlyList<Shape> all, Func<Shape, double> ratio, Func<Shape, double> strength)
    {
        // A pipe is whole here, without the narrow seam ETABS draws it with (SD38).
        static Shape Whole(Shape s, (double X, double Y)[] round) => s with { Outline = round, Worked = round };
        var shapes = all.Where(s => s.Solid).Select(s => s.Kind != Kind.Pipe ? s : Whole(s, [.. Facets(s.Size[0] / 2, 0, 360).Select(p => (p.X + s.X, p.Y + s.Y)), .. Facets(s.Size[0] / 2 - s.Size[1], 0, 360).Reverse().Select(p => (p.X + s.X, p.Y + s.Y))])).ToList();
        // A shear area is never more than the whole area: two rectangles with a gap between them (Q-TWO, NPQ5 U04, 2026-12-31).
        static Values Within(Values v) => v with { As2 = Math.Min(v.As2, v.Area), As3 = Math.Min(v.As3, v.Area) };
        var upright = Within(Work(shapes, ratio, strength));
        // The principal axes, between 0 and 90 degrees (SD16: 60.2).
        var angle = Math.Abs(upright.I23) < 1e-9 * (upright.I33 + upright.I22) ? 0 : Math.Atan2(2 * upright.I23, upright.I33 - upright.I22) / 2;
        if (angle < -1e-12) angle += Math.PI / 2;
        var turned = angle == 0 ? shapes : [.. shapes.Select(s => Turned(s, angle))];
        var principal = angle == 0 ? upright : Within(Work(turned, ratio, strength));
        var (across, up) = Halves(shapes, strength);
        var (principalAcross, principalUp) = angle == 0 ? (across, up) : Halves(turned, strength);
        var (alongX, alongY) = Thirds(turned, ratio, principal);
        double Most(Func<(double X, double Y), double> side) => shapes.Max(s => s.Worked.Max(side));
        return new(upright, principal, angle, upright.X - across, up - upright.Y, principalAcross - principal.X, principalUp - principal.Y, alongY / 2 / principal.I33, -alongX / 2 / principal.I22,
            -Most(p => -p.X), Most(p => p.X), -Most(p => -p.Y), Most(p => p.Y), Perimeter([.. shapes.Where(s => !s.Steel).Select(s => s.Worked)]));
    }

    static Shape Turned(Shape s, double angle)
    {
        double c = Math.Cos(angle), n = Math.Sin(angle);
        (double X, double Y) At((double X, double Y) p) => (p.X * c + p.Y * n, p.Y * c - p.X * n);
        var (x, y) = At((s.X, s.Y));
        return s with { X = x, Y = y, Outline = [.. s.Outline.Select(At)], Worked = [.. s.Worked.Select(At)] };
    }

    static List<((double X, double Y)[] Outline, double Ratio)> Layered(IReadOnlyList<Shape> shapes, Func<Shape, double> by, bool across = false) =>
        [.. shapes.Where(s => !s.Steel).Concat(shapes.Where(s => s.Steel)).Select(s => (across ? s.Worked.Select(p => (p.Y, p.X)).ToArray() : s.Worked, by(s)))];

    // Where half the strength lies, along x and along y.
    static (double X, double Y) Halves(IReadOnlyList<Shape> shapes, Func<Shape, double> strength)
    {
        static double Half(List<Strip> strips)
        {
            double half = strips.Sum(s => s.A) / 2, below = 0;
            for (var i = 0; i < strips.Count; i++)
            {
                var s = strips[i];
                // Half on each side of a gap: the middle of the gap (SD36, a double angle).
                if (Math.Abs(below + s.A - half) < 1e-9 * half && strips.Skip(i + 1).FirstOrDefault(n => n.A > 0) is { A: > 0 } next) return (s.High + next.Low) / 2;
                if (below + s.A < half) { below += s.A; continue; }
                return s.A == 0 ? s.Low : s.Low + (s.High - s.Low) * (half - below) / s.A;
            }
            return 0;
        }
        return (Half(Strips(Layered(shapes, strength, true))), Half(Strips(Layered(shapes, strength))));
    }

    // The integrals of x (x² + y²) and y (x² + y²) about the middle.
    static (double X, double Y) Thirds(IReadOnlyList<Shape> shapes, Func<Shape, double> ratio, Values about)
    {
        var layers = Layered([.. shapes.Select(s => s with { Worked = [.. s.Worked.Select(p => (p.X - about.X, p.Y - about.Y))] })], ratio);
        var heights = Heights(layers);
        double alongX = 0, alongY = 0;
        for (var h = 0; h + 1 < heights.Count; h++)
        {
            var length = heights[h + 1] - heights[h];
            if (length < 1e-10 * (heights[^1] - heights[0])) continue;
            foreach (var (at, weight) in new[] { (-Math.Sqrt(0.6), 5.0 / 18), (0.0, 8.0 / 18), (Math.Sqrt(0.6), 5.0 / 18) })
            {
                var y = (heights[h] + heights[h + 1]) / 2 + at * length / 2;
                foreach (var (from, to, k) in Widths(layers, y))
                {
                    var w = weight * length * k;
                    alongX += w * ((Math.Pow(to, 4) - Math.Pow(from, 4)) / 4 + y * y * (to * to - from * from) / 2);
                    alongY += w * (y * (Math.Pow(to, 3) - Math.Pow(from, 3)) / 3 + y * y * y * (to - from));
                }
            }
        }
        return (alongX, alongY);
    }

    // The way round the outlines together: what of each side has nothing just outside it (SD03: two rectangles that touch).
    static double Perimeter(List<(double X, double Y)[]> outlines)
    {
        var round = 0.0;
        for (var i = 0; i < outlines.Count; i++)
        {
            var o = outlines[i];
            var clockwise = Clockwise(o) ? 1 : -1;
            for (var k = 0; k < o.Length; k++)
            {
                var (a, b) = (o[k], o[(k + 1) % o.Length]);
                double dx = b.X - a.X, dy = b.Y - a.Y, length = Math.Sqrt(dx * dx + dy * dy);
                if (length == 0) continue;
                // Cut where a corner or a side of another outline meets it.
                var marks = new List<double> { 0, 1 };
                foreach (var other in outlines.Where((_, n) => n != i))
                    for (var m = 0; m < other.Length; m++)
                    {
                        var (c, d) = (other[m], other[(m + 1) % other.Length]);
                        if (Cut(a, b, c, d) is { } at) marks.Add(((at.X - a.X) * dx + (at.Y - a.Y) * dy) / (length * length));
                        var along = ((c.X - a.X) * dx + (c.Y - a.Y) * dy) / (length * length);
                        if (along is > 0 and < 1 && Math.Abs((c.X - a.X) * dy - (c.Y - a.Y) * dx) < 1e-9 * length * length) marks.Add(along);
                    }
                marks.Sort();
                for (var m = 0; m + 1 < marks.Count; m++)
                {
                    var middle = (marks[m] + marks[m + 1]) / 2;
                    var outside = (a.X + dx * middle - clockwise * dy * 1e-6, a.Y + dy * middle + clockwise * dx * 1e-6);
                    if (!outlines.Where((_, n) => n != i).Any(other => Inside(other, outside))) round += (marks[m + 1] - marks[m]) * length;
                }
            }
        }
        return round;
    }

    /// <summary>The shapes in SAP2000's own kinds: its Section Designer draws a wall as a rectangle, and a concrete box, pipe and round bar as its tube, pipe and circle of
    /// that material; a concrete tee, L or cross and an arc as polygons; an arc of bars as single bars (what its user does, Ahmed 2026-12-24). A shape already SAP2000's stays.</summary>
    public static List<Shape> InSap2000(IReadOnlyList<Shape> shapes)
    {
        var o = new List<Shape>();
        foreach (var s in shapes)
        {
            static Shape Polygon(Shape s) => Middle(s.Outline) is var m ? s with { Kind = Kind.Polygon, Size = [], Turn = 0, X = m.X, Y = m.Y, Worked = s.Outline } : s;
            switch (s.Kind)
            {
                case Kind.Wall: o.Add(s with { Kind = Kind.Rectangle, Corners = s.Corners.Length > 0 || s.Bars.Length == 0 ? s.Corners : [.. s.Bars] }); break;
                case Kind.Box: o.Add(s with { Kind = Kind.Tube, BarMaterial = "", Tie = "" }); break;
                case Kind.ConcretePipe when s.Bars.Length == 0: o.Add(s with { Kind = Kind.Pipe, BarMaterial = "" }); break;
                case Kind.Rod: o.Add(s with { Kind = Kind.Circle }); break;
                case Kind.Tee or Kind.Ell or Kind.Cross: o.Add(Polygon(s) with { BarMaterial = "", Tie = "" }); break;
                case Kind.Arc: o.Add(Polygon(s)); break;
                case Kind.BarArc:
                    var (count, radius, sweep, middle) = (s.Counts[0], s.Size[0], s.Size[1], s.Size[2]);
                    for (var k = 0; k < count; k++)
                    {
                        // Evenly between the ends, on them too when they have bars.
                        var part = s.EndBars ? count == 1 ? 0.5 : (double)k / (count - 1) : (k + 1.0) / (count + 1);
                        var a = (middle + sweep * (part - 0.5)) * Math.PI / 180;
                        double x = s.X + radius * Math.Cos(a), y = s.Y + radius * Math.Sin(a);
                        o.Add(new Shape(Kind.Bar, s.Material, [], x, y, [], (x, x, y, y)) { Bars = s.Bars, Counts = [1] });
                    }
                    break;
                // SAP2000 has no reference point: it says nothing about the section.
                case Kind.RefPoint: break;
                default: o.Add(s); break;
            }
        }
        return [.. o.Select(Spaced)];
    }

    // SAP2000 spaces the bars of a side; a number of them is the spacing that gives it, between the covers at the side's ends.
    static Shape Spaced(Shape s)
    {
        if (s.Counts.Length < 3) return s;
        var p = s.Kind == Kind.BarRectangle ? null : s.Outline;
        double Side(int k) => p is null || s.Size.Length > 1 ? s.Size[k % 2 == 0 ? 1 : 0] : Math.Sqrt(Math.Pow(p[(k + 1) % p.Length].X - p[k].X, 2) + Math.Pow(p[(k + 1) % p.Length].Y - p[k].Y, 2));
        double Cover(int k) => s.Covers.Length == 0 ? 0 : s.Covers[(k + s.Covers.Length) % s.Covers.Length];
        return s with { Counts = [], Spacings = [.. s.Counts.Select((n, k) => Math.Max(Side(k) / 100, (Side(k) - Cover(k - 1) - Cover(k + 1)) / (n + 1)))] };
    }

    /// <summary>The shapes as the Engine's lines in one way of writing them, numbers to twelve digits, so two sections drawn alike read alike.</summary>
    public static List<List<string>> Lines(IReadOnlyList<Shape> shapes)
    {
        static string N(double v) => (Math.Abs(v) < 1e-12 ? 0 : v).ToString("G12", System.Globalization.CultureInfo.InvariantCulture);
        static string Q(string text) => E2kText.Quote(text);
        var o = new List<List<string>>();
        for (var i = 0; i < shapes.Count; i++)
        {
            var (s, n) = (shapes[i], (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
            var (type, word) = SapWords.Concat(Words).First(w => w.Value.Kind == s.Kind);
            var first = new List<string> { "SHAPE", n };
            if (s.Material.Length > 0) first.AddRange(["MATERIAL", Q(s.Material)]);
            if (s.BarMaterial.Length > 0 && s.Bars.Length > 0) first.AddRange(["REBARMATERIAL", Q(s.BarMaterial)]);
            first.AddRange(["SHAPETYPE", Q(type)]);
            if (s.Kind is not (Kind.BarLine or Kind.RefLine or Kind.Polygon)) for (var k = 0; k < word.Sizes.Length; k++) first.AddRange([word.Sizes[k], N(s.Size[k])]);
            if (s.Kind == Kind.SteelI && s.Size.Length > 5 && (s.Size[4] != s.Size[1] || s.Size[5] != s.Size[2])) first.AddRange(["BBOTTOM", N(s.Size[4]), "TFBOTTOM", N(s.Size[5])]);
            if (s.Kind is Kind.Sector or Kind.Segment) first.AddRange(["ROTN", N(s.Size[2])]);
            if (s.Kind == Kind.Bar) first.AddRange(["BARSIZE", Q(s.Bars[0])]);
            if (s.Kind == Kind.BarLine) first.AddRange(["SPACING", N(s.Spacings[0]), "BARSIZE", Q(s.Bars[0]), "ENDBAR", Q(s.EndBars ? "YES" : "NO")]);
            if (s.Kind is Kind.BarLine or Kind.RefLine) first.AddRange(["X1", N(s.Size[0]), "Y1", N(s.Size[1]), "X2", N(s.Size[2]), "Y2", N(s.Size[3])]);
            else if (s.Kind == Kind.Polygon) first.AddRange(["NUMCORNERPTS", N(s.Outline.Length)]);
            else first.AddRange(["XC", N(s.X), "YC", N(s.Y), .. s.Turn == 0 ? Array.Empty<string>() : ["ROT", N(s.Turn)]]);
            o.Add(first);
            if (s.Kind == Kind.Polygon) o.AddRange(s.Outline.Select((p, k) => new List<string> { "SHAPE", n, "POLYCORNER", N(k + 1), "X", N(p.X), "Y", N(p.Y) }));
            if (s.Bars.Length == 0 || s.Kind is Kind.Bar or Kind.BarLine) continue;
            for (var k = 0; k < s.Bars.Length; k++)
            {
                List<string> edge = ["SHAPE", n, "EDGE", N(k + 1), "EDGEBARSIZE", Q(s.Bars[k])];
                if (s.Spacings.Length > 0) edge.AddRange(["EDGEBARSPACING", N(s.Spacings[k])]);
                if (s.Covers.Length > 0) edge.AddRange(["EDGEBARCOVER", N(s.Covers[k])]);
                if (s.Counts.Length > 0) edge.AddRange(["NBARS", N(s.Counts[k]), "STARTANGLE", N(s.StartAngle)]);
                o.Add(edge);
            }
            for (var k = 0; k < s.Corners.Length; k++) o.Add(["SHAPE", n, "CORNER", N(k + 1), "CORNERBARSIZE", Q(s.Corners[k])]);
            // SAP2000 has no ties here; the reader of these lines wants one.
            o.Add(["SHAPE", n, "TIEBARSIZE", Q("#3")]);
        }
        return o;
    }
}
