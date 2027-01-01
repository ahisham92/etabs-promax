namespace CsiProMax.Model;

/// <summary>
/// ETABS 23.2's Edit > Add/Edit Design Strips, Slab Panels, Support Lines and Tendons from the grid lines or from the support lines
/// selected (pictures Edit/Add Design Strips, Add Slab Panels, Add Support Lines and Edit Tendons submenu, 2026-12-30; Ahmed 2026-12-31).
/// The strips are as ETABS made them in ULT4-rebar-strips: grid direction X with Create Middle Design Strips on two grid lines 6 m apart gave
/// CSA1, MSA1 and CSA2 from the first cross grid line to the last, each half a span wide, the outer sides of the first and last too. What no save shows (strips at unequal spans,
/// a fixed width beside middle strips, panels and tendons) follows the same rule and is in docs/NOT-PROVEN.md.
/// </summary>
public static class SlabLayout
{
    /// <summary>A line to lay out along: its points in plan.</summary>
    public sealed record Run(string Name, List<double[]> Points);

    /// <summary>The model's grid systems by name.</summary>
    public static List<string> Systems(StructuralModel m) => [m.GridSystem, .. m.MoreGridSystems.Select(g => g.Name)];

    /// <summary>The grid lines that run along X or Y in a grid system, each from its first cross grid line to its last, in plan.</summary>
    public static List<Run> GridRuns(StructuralModel m, string system, string direction)
    {
        if (direction is not ("X" or "Y")) throw new ArgumentException("The grid direction is X or Y.");
        if (system.Length == 0) system = m.GridSystem;
        var extra = system == m.GridSystem ? m.GridSystemExtra : m.MoreGridSystems.Find(g => g.Name == system)?.Extra ?? throw new ArgumentException($"There is no grid system '{system}'.");
        if (Word(extra, "TYPE").Trim('"') is { Length: > 0 } type && !type.Equals("CARTESIAN", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException($"Grid system {system} is not Cartesian: pick one with straight grid lines.");
        double Num(string k) => E2k.E2kText.TryNumber(Word(extra, k), out var v) ? v : 0;
        var (sin, cos) = Math.SinCos(Num("RZ") * Math.PI / 180); double ox = Num("UX"), oy = Num("UY");
        var own = m.Grids.Where(g => (g.System ?? m.GridSystem) == system).ToList();
        // A grid line of direction "Y" is at y = its ordinate, so it runs along X.
        var (along, across) = (own.Where(g => g.Direction != direction).OrderBy(g => g.Coordinate).ToList(), own.Where(g => g.Direction == direction).Select(g => g.Coordinate).ToList());
        if (along.Count == 0 || across.Count < 2) throw new ArgumentException($"Grid system {system} has {(along.Count == 0 ? $"no grid line along {direction}" : $"fewer than two grid lines across {direction}")}.");
        double[] At(double x, double y) => [ox + x * cos - y * sin, oy + x * sin + y * cos];
        return [.. along.Where((g, i) => i == 0 || g.Coordinate - along[i - 1].Coordinate > ModelEdit.Tolerance * 10)
            .Select(g => new Run(g.Label, direction == "X" ? [At(across.Min(), g.Coordinate), At(across.Max(), g.Coordinate)] : [At(g.Coordinate, across.Min()), At(g.Coordinate, across.Max())]))];
    }

    static string Word(List<string> extra, string key) => extra.FindIndex(t => t.Equals(key, StringComparison.OrdinalIgnoreCase)) is >= 0 and var i && i + 1 < extra.Count ? extra[i + 1] : "";

    /// <summary>The support lines named, with the story they are on.</summary>
    public static (string Story, List<PanelObjects.Item> Lines) SupportLines(StructuralModel m, IReadOnlyList<string> names)
    {
        if (names.Count == 0) throw new ArgumentException("Select the support lines first.");
        var all = PanelObjects.All(m, PanelObjects.Of("support_line"));
        var list = names.Distinct().Select(n => all.Find(x => x.Name == n) ?? throw new ArgumentException($"There is no support line '{n}'.")).ToList();
        if (list.Select(l => l.Story).Distinct().Count() > 1) throw new ArgumentException("The support lines are on different stories: work on one story at a time.");
        return (list[0].Story, list);
    }

    static double[] Mid(List<double[]> p)
    {
        double whole = 0; for (var i = 1; i < p.Count; i++) whole += Len(p[i - 1], p[i]);
        double at = 0;
        for (var i = 1; i < p.Count; i++)
        {
            var l = Len(p[i - 1], p[i]);
            if (at + l >= whole / 2 && l > 0) { var t = (whole / 2 - at) / l; return [p[i - 1][0] + t * (p[i][0] - p[i - 1][0]), p[i - 1][1] + t * (p[i][1] - p[i - 1][1])]; }
            at += l;
        }
        return p[0];
    }

    static double Len(double[] a, double[] b) => Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]));

    /// <summary>The distance from the middle of a line to its nearest neighbour on its left and on its right, square to it; null with none there.</summary>
    static (double? Left, int LeftOf, double? Right, int RightOf) Gaps(IReadOnlyList<Run> runs, int at)
    {
        var p = runs[at].Points; var c = Mid(p); double dx = p[^1][0] - p[0][0], dy = p[^1][1] - p[0][1], l = Math.Sqrt(dx * dx + dy * dy);
        if (l <= 0) return (null, -1, null, -1);
        double nx = -dy / l, ny = dx / l; double? left = null, right = null; int lo = -1, ro = -1;
        for (var k = 0; k < runs.Count; k++)
        {
            if (k == at) continue;
            var o = runs[k].Points; double ox = o[^1][0] - o[0][0], oy = o[^1][1] - o[0][1], ol = Math.Sqrt(ox * ox + oy * oy);
            if (ol <= 0 || Math.Abs(ox * dx + oy * dy) < 0.7 * ol * l) continue; // a line that crosses this one bounds nothing
            for (var i = 1; i < o.Count; i++)
            {
                // c + s n meets the piece of the other line; past its ends its own line goes on.
                double ex = o[i][0] - o[i - 1][0], ey = o[i][1] - o[i - 1][1], den = nx * ey - ny * ex;
                if (Math.Abs(den) < 1e-12) continue;
                double wx = o[i - 1][0] - c[0], wy = o[i - 1][1] - c[1], s = (wx * ey - wy * ex) / den, t = (wx * ny - wy * nx) / den;
                if ((t < -1e-9 && i > 1) || (t > 1 + 1e-9 && i < o.Count - 1) || Math.Abs(s) <= ModelEdit.Tolerance * 10) continue;
                if (s > 0 && (left is null || s < left)) (left, lo) = (s, k);
                if (s < 0 && (right is null || -s < right)) (right, ro) = (-s, k);
            }
        }
        return (left, lo, right, ro);
    }

    /// <summary>A line's tributary width on its left and right: half way to the lines beside it, an outer side as the inner one, 0 for a line alone.</summary>
    public static (double Left, double Right) Sides(IReadOnlyList<Run> runs, int at)
    {
        var (left, _, right, _) = Gaps(runs, at);
        return ((left ?? right ?? 0) / 2, (right ?? left ?? 0) / 2);
    }

    /// <summary>Strips along the lines, as Add Design Strips Along Grid Lines makes them: column strips on the lines and, when asked, middle
    /// strips between them. <paramref name="width"/> is a column strip's whole width; null is Auto, by the spans at its sides.</summary>
    public static List<SlabDefs.Strip> AddStrips(StructuralModel m, string story, IReadOnlyList<Run> runs, string layer, bool middle, double? width)
    {
        if (width is { } w && !(w > 0 && double.IsFinite(w))) throw new ArgumentException("The strip width is more than 0.");
        layer = layer.Trim().ToUpperInvariant(); var letter = layer is "A" or "B" ? layer : "";
        var names = SlabDefs.Strips(m).Select(s => s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string Next(string head) { for (var n = 1; ; n++) if (names.Add(head + n)) return head + n; }
        var made = new List<SlabDefs.Strip>();
        for (var i = 0; i < runs.Count; i++)
        {
            var (left, leftOf, right, rightOf) = Gaps(runs, i);
            if (width is null && left is null && right is null) throw new ArgumentException($"Line {runs[i].Name} has no other line beside it, so there is no span to take its width from: give a fixed width.");
            var share = middle ? 0.25 : 0.5;
            // An outer side is as wide as the inner one, as ETABS's CSA1 and CSA2 are.
            double wl = width / 2 ?? (left ?? right)!.Value * share, wr = width / 2 ?? (right ?? left)!.Value * share;
            made.Add(SlabDefs.SetStrip(m, Next("CS" + letter), story, layer, runs[i].Points, wl, wr));
            if (!middle) continue;
            foreach (var (gap, other) in new[] { (left, leftOf), (right, rightOf) })
            {
                if (gap is not { } g || other < i) continue; // each pair once
                var half = width is { } all ? (g - all) / 2 : g / 4;
                if (half <= ModelEdit.Tolerance * 10) continue; // the column strips meet
                made.Add(SlabDefs.SetStrip(m, Next("MS" + letter), story, layer, Between(runs[i].Points, runs[other].Points), half, half, "Middle"));
            }
        }
        return made;
    }

    /// <summary>The line half way between two: point by point when they have as many, else between their ends.</summary>
    static List<double[]> Between(List<double[]> a, List<double[]> b)
    {
        if (a.Count != b.Count) (a, b) = ([a[0], a[^1]], [b[0], b[^1]]);
        if ((a[^1][0] - a[0][0]) * (b[^1][0] - b[0][0]) + (a[^1][1] - a[0][1]) * (b[^1][1] - b[0][1]) < 0) b = [.. Enumerable.Reverse(b)];
        return [.. a.Select((p, i) => new[] { (p[0] + b[i][0]) / 2, (p[1] + b[i][1]) / 2 })];
    }

    /// <summary>Support lines along the grid lines of a direction. One that is already on the same line and layer is not made again.</summary>
    public static List<PanelObjects.Item> AddSupportLines(StructuralModel m, string story, IReadOnlyList<Run> runs, string layer)
    {
        var kind = PanelObjects.Of("support_line"); var made = new List<PanelObjects.Item>();
        foreach (var r in runs)
        {
            if (PanelObjects.All(m, kind).Exists(o => o.Story == story && o.Layer.Equals(layer, StringComparison.OrdinalIgnoreCase) && o.Points.Count == r.Points.Count && o.Points.Select((p, i) => Len(p, r.Points[i])).All(d => d <= ModelEdit.Tolerance * 10))) continue;
            made.Add(PanelObjects.Set(m, kind, "", story, r.Points, "", 0, layer));
        }
        return made;
    }

    /// <summary>A slab panel in each bay between the lines one way and the lines the other way that has a slab in it.</summary>
    public static List<PanelObjects.Item> AddPanels(StructuralModel m, string story, IReadOnlyList<Run> one, IReadOnlyList<Run> other)
    {
        if (one.Count < 2 || other.Count < 2) throw new ArgumentException("Slab panels lie between lines both ways: two at least along each direction.");
        var kind = PanelObjects.Of("slab_panel");
        var floors = Physical.Areas(m).Where(a => a.Kind == AreaKind.Floor && a.Story == story).Select(a => a.Corners.Select(c => new[] { c.X, c.Y }).ToList()).ToList();
        var have = PanelObjects.All(m, kind).Where(o => o.Story == story).Select(o => Centre(o.Points)).ToList();
        var made = new List<PanelObjects.Item>();
        var (rows, columns) = (Sorted(one), Sorted(other));
        for (var j = 1; j < rows.Count; j++)
            for (var i = 1; i < columns.Count; i++)
            {
                double[]?[] c = [Cross(rows[j - 1], columns[i - 1]), Cross(rows[j - 1], columns[i]), Cross(rows[j], columns[i]), Cross(rows[j], columns[i - 1])];
                if (c.Any(p => p is null)) continue;
                var corners = c.Select(p => p!).ToList(); var mid = Centre(corners);
                if (!floors.Exists(f => Inside(f, mid)) || have.Exists(h => Len(h, mid) <= ModelEdit.Tolerance * 10)) continue;
                made.Add(PanelObjects.Set(m, kind, "", story, corners, "", 0));
            }
        return made;
    }

    static double[] Centre(IReadOnlyList<double[]> p) => [p.Average(x => x[0]), p.Average(x => x[1])];

    /// <summary>The lines in order across their own direction.</summary>
    static List<Run> Sorted(IReadOnlyList<Run> runs)
    {
        var p = runs[0].Points; double nx = -(p[^1][1] - p[0][1]), ny = p[^1][0] - p[0][0];
        if (nx + ny < 0) (nx, ny) = (-nx, -ny); // from the left and from below, whichever way a line was drawn
        return [.. runs.OrderBy(r => Mid(r.Points) is var c ? c[0] * nx + c[1] * ny : 0)];
    }

    /// <summary>The cosine between two lines' ways from end to end.</summary>
    static double Along(IReadOnlyList<double[]> a, IReadOnlyList<double[]> b)
    {
        double ax = a[^1][0] - a[0][0], ay = a[^1][1] - a[0][1], bx = b[^1][0] - b[0][0], by = b[^1][1] - b[0][1], l = Math.Sqrt((ax * ax + ay * ay) * (bx * bx + by * by));
        return l > 0 ? (ax * bx + ay * by) / l : 1;
    }

    static double[]? Cross(Run a, Run b)
    {
        for (var i = 1; i < a.Points.Count; i++)
            for (var k = 1; k < b.Points.Count; k++)
            {
                var (p, q, r, s) = (a.Points[i - 1], a.Points[i], b.Points[k - 1], b.Points[k]);
                double ux = q[0] - p[0], uy = q[1] - p[1], vx = s[0] - r[0], vy = s[1] - r[1], den = ux * vy - uy * vx;
                if (Math.Abs(den) < 1e-12) continue;
                double t = ((r[0] - p[0]) * vy - (r[1] - p[1]) * vx) / den, w = ((r[0] - p[0]) * uy - (r[1] - p[1]) * ux) / den;
                if (t >= -1e-6 && t <= 1 + 1e-6 && w >= -1e-6 && w <= 1 + 1e-6) return [p[0] + t * ux, p[1] + t * uy];
            }
        return null;
    }

    static bool Inside(List<double[]> poly, double[] c)
    {
        var inside = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            if (poly[i][1] > c[1] != poly[j][1] > c[1] && c[0] < (poly[j][0] - poly[i][0]) * (c[1] - poly[i][1]) / (poly[j][1] - poly[i][1]) + poly[i][0]) inside = !inside;
        return inside;
    }

    /// <summary>The support lines selected in two sets: those that run as the first does, and those that cross them.</summary>
    public static (List<Run> One, List<Run> Other) TwoWays(IReadOnlyList<PanelObjects.Item> lines)
    {
        static (double X, double Y) Way(PanelObjects.Item l) { double dx = l.Points[^1][0] - l.Points[0][0], dy = l.Points[^1][1] - l.Points[0][1], n = Math.Sqrt(dx * dx + dy * dy); return n > 0 ? (dx / n, dy / n) : (1, 0); }
        var a = Way(lines[0]); List<Run> one = [], other = [];
        foreach (var l in lines) (Math.Abs(Way(l) is var w ? w.X * a.X + w.Y * a.Y : 0) > 0.7 ? one : other).Add(Of(l));
        return (one, other);
    }

    public static Run Of(PanelObjects.Item l) => new(l.Name, [.. l.Points.Select(p => new[] { p[0], p[1] })]);

    // ---- tendons along strips or support lines ----

    /// <summary>What Add Tendons asks for: how many tendons in a line's width, side by side in a band or spread over the width, and what each is.</summary>
    /// <param name="Band">The width the tendons of a line are spread over; null is the line's whole width (distributed).</param>
    /// <param name="Top">The tendon's depth under the slab top over a support, <paramref name="Bottom"/> its distance above the slab's underside at a low point.</param>
    public sealed record TendonPlan(int Number, double? Band, double Top, double Bottom, string Profile, string Section, int Strands, bool Bonded, SlabDefs.TendonJack? Jack, SlabDefs.TendonLoss? Loss, string Layer);

    /// <summary>Tendons along each line, evenly over the band or the line's width, each with the program's kind of profile: high over
    /// the columns and walls it passes, low between them and at mid depth at its ends.</summary>
    public static List<SlabDefs.Tendon> AddTendons(StructuralModel m, string story, IReadOnlyList<(Run Line, double Left, double Right)> lines, TendonPlan plan)
    {
        if (plan.Number is < 1 or > 200) throw new ArgumentException("The number of tendons along a line is from 1 to 200.");
        if (plan.Band is { } b && !(b >= 0 && double.IsFinite(b))) throw new ArgumentException("The band width is 0 or more.");
        var names = SlabDefs.Tendons(m).Select(t => t.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string Next() { for (var n = 1; ; n++) if (names.Add("T" + n)) return "T" + n; }
        var made = new List<SlabDefs.Tendon>();
        foreach (var (line, left, right) in lines)
        {
            var (from, to) = plan.Band is { } band ? (-band / 2, band / 2) : (-right, left);
            // A line on the slab's edge has its tendons on the slab's side only: the width that is over a slab is what they are spread over.
            bool Slab(double o) => SlabDefs.SlabThicknessAt(m, story, Offset(line.Points, o)) is not null;
            var over = Enumerable.Range(0, 81).Select(i => from + (i + 0.5) * (to - from) / 81).Where(Slab).ToList();
            if (over.Count == 0) throw new ArgumentException($"There is no slab along {line.Name} on {story}.");
            double Edge(double on, double off) { for (var i = 0; i < 40; i++) { var c = (on + off) / 2; if (Slab(c)) on = c; else off = c; } return Math.Abs(on - off) < 1e-9 ? off : on; }
            var cell = (to - from) / 81;
            (from, to) = (over[0] - from < cell ? from : Edge(over[0], over[0] - cell), to - over[^1] < cell ? to : Edge(over[^1], over[^1] + cell));
            var step = (to - from) / plan.Number;
            for (var k = 0; k < plan.Number; k++)
            {
                var points = Offset(line.Points, from + (k + 0.5) * step);
                made.Add(SlabDefs.SetTendon(m, Next(), story, points, Spans(m, story, points, Math.Max(left, right), plan.Top, plan.Bottom, plan.Profile), plan.Section, plan.Strands, plan.Bonded, plan.Jack, plan.Loss, plan.Layer));
            }
        }
        return made;
    }

    /// <summary>What ETABS 23.2's Quick Tendon Layout asks for (Edit > Add/Edit Tendons > Add Tendons Using Selected Strips, pictured 2026-12-31).</summary>
    /// <param name="Size">Banded: the band's width. Distributed: the tendons' spacing.</param>
    public sealed record QuickPlan(bool Banded, double Size, string Section, string Profile, double MaxStress, double MinStress, double MaxBalance, double MinBalance, string Layer);

    /// <summary>
    /// ETABS's Quick Tendon Layout along each strip. As ETABS 23.2 laid them (its save QT1-banded, 2026-12-31, three strips of 3 m): five tendons a
    /// fifth of the band apart, the middle one first and on the strip's own line, also where the band goes past the slab's edge; unbonded; jacked at
    /// the end to 1488 N/mm2 with losses of 186 and 93; one straight span at mid depth where no column strip or support line crosses.
    /// Not proven: the strands (the tendons share the force that balances the largest ratio of the slab's weight, within the precompression levels;
    /// ETABS's 2 a tendon there), the spans over crossing strips, and a distributed layout.
    /// </summary>
    public static List<SlabDefs.Tendon> QuickTendons(StructuralModel m, string story, IReadOnlyList<(Run Line, double Left, double Right)> lines, QuickPlan q)
    {
        static void Positive(double v, string what) { if (!(v > 0 && double.IsFinite(v))) throw new ArgumentException($"{what} is more than zero."); }
        Positive(q.Size, q.Banded ? "The band width" : "The tendon spacing"); Positive(q.MaxStress, "The maximum precompression level"); Positive(q.MaxBalance, "The maximum self load balancing ratio");
        if (!(q.MinStress >= 0 && q.MinStress <= q.MaxStress && q.MinBalance >= 0 && q.MinBalance <= q.MaxBalance)) throw new ArgumentException("A minimum is from 0 to its maximum.");
        var section = SlabDefs.TendonSectionList(m).FirstOrDefault(s => s.Name == q.Section) ?? throw new ArgumentException($"There is no tendon section '{q.Section}'.");
        double fu = 1 / (ModelUnits.ForceKn(m.Units.Force) ?? 1), lu = 1 / (ModelUnits.LengthM(m.Units.Length) ?? 1), su = fu / (lu * lu);
        double jacked = 1488000 * su, first = 186000 * su, later = 93000 * su, cover = 0.0254 * lu;
        // everything is looked at before anything is added
        var plans = new List<(List<double[]> Points, List<SlabDefs.SpanInput> Spans, int Strands)>();
        foreach (var (line, left, right) in lines)
        {
            double width = left + right, whole = 0;
            for (var i = 1; i < line.Points.Count; i++) whole += Len(line.Points[i - 1], line.Points[i]);
            var thick = Thick(line, left, right) ?? throw new ArgumentException($"There is no slab along {line.Name} on {story}.");
            if (thick <= 2 * cover) throw new ArgumentException($"The slab along {line.Name} is too thin for tendons.");
            List<double> at;
            if (q.Banded) at = [.. new[] { 0, 1, 2, -1, -2 }.Select(k => k * q.Size / 5)];
            else
            {
                var n = Math.Max(1, (int)Math.Ceiling(width / q.Size - 1e-9)); if (n > 500) throw new ArgumentException("The tendon spacing gives more than 500 tendons a strip.");
                at = [.. Enumerable.Range(0, n).Select(k => -right + (k + 0.5) * width / n)];
            }
            foreach (var o in at)
            {
                var points = Offset(line.Points, o); var spans = Crossed(points, thick, whole);
                double force = 0, weight = m.ConcreteUnitWeight() * thick;
                foreach (var s in spans) { var hang = s.DepthLow - (s.DepthLeft + s.DepthRight) / 2; var l = s.Length; force = Math.Max(force, hang > 1e-9 ? q.MaxBalance * weight * l * l / (8 * hang) : q.MaxStress * thick); }
                force = Math.Clamp(force, q.MinStress * thick, q.MaxStress * thick);
                plans.Add((points, spans, Math.Max(1, (int)Math.Ceiling(force * width / at.Count / (section.StrandArea * (jacked - first - later)) - 1e-9))));
            }
        }
        string Pattern(string type, string name) { if (m.LoadPatterns.FirstOrDefault(p => p.Type.Equals(type, StringComparison.OrdinalIgnoreCase)) is { } had) return had.Name; m.AddLoadPattern(name, type); return name; }
        var final = Pattern("Prestress-Final", "PT-FINAL"); var transfer = Pattern("Prestress-Transfer", "PT-TRANSFER");
        var jack = new SlabDefs.TendonJack(transfer, final, jacked, "J"); var loss = new SlabDefs.TendonLoss("Fixed", first, later);
        var names = SlabDefs.Tendons(m).Select(t => t.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string Next() { for (var n = 1; ; n++) if (names.Add("T" + n)) return "T" + n; }
        return [.. plans.Select(p => SlabDefs.SetTendon(m, Next(), story, p.Points, p.Spans, q.Section, p.Strands, false, jack, loss, q.Layer))];

        // the slab under the strip: on its line first, then beside it
        double? Thick(Run line, double left, double right)
        {
            foreach (var o in new[] { 0, left / 2, -right / 2 })
            {
                var p = Offset(line.Points, o);
                for (var i = 1; i < p.Count; i++) for (var k = 0; k < 20; k++)
                    if (SlabDefs.SlabThicknessAt(m, story, [[p[i - 1][0] + (p[i][0] - p[i - 1][0]) * (k + 0.5) / 20, p[i - 1][1] + (p[i][1] - p[i - 1][1]) * (k + 0.5) / 20]]) is { } t) return t;
            }
            return null;
        }
        // ETABS's supports are the lines of the column strips and support lines across the tendon; with none it is one straight piece at mid depth
        List<SlabDefs.SpanInput> Crossed(List<double[]> points, double thick, double whole)
        {
            var own = new Run("", points); var stops = new List<double>();
            foreach (var r in SlabDefs.Strips(m).Where(x => x.Story == story && x.DesignType == "Column").Select(x => new Run(x.Name, x.Plan)).Concat(PanelObjects.All(m, PanelObjects.Of("support_line")).Where(l => l.Story == story).Select(Of)))
                if (Math.Abs(Along(own.Points, r.Points)) < 0.7 && Cross(own, r) is { } c)
                {
                    double from = 0;
                    for (var i = 1; i < points.Count; i++)
                    {
                        var l = Len(points[i - 1], points[i]); var s = ((c[0] - points[i - 1][0]) * (points[i][0] - points[i - 1][0]) + (c[1] - points[i - 1][1]) * (points[i][1] - points[i - 1][1])) / l;
                        if (s >= -1e-9 * whole && s <= l + 1e-9 * whole) { stops.Add(from + s); break; }
                        from += l;
                    }
                }
            var at = new List<double> { 0 };
            foreach (var s in stops.Order()) if (s - at[^1] > thick && whole - s > thick) at.Add(s);
            at.Add(whole);
            bool atStart = stops.Exists(s => s <= thick), atEnd = stops.Exists(s => s >= whole - thick);
            double mid = thick / 2, low = thick - cover;
            return [.. Enumerable.Range(1, at.Count - 1).Select(i =>
            {
                double l = i == 1 ? mid : cover, r = i == at.Count - 1 ? mid : cover;
                var free = i == 1 && !atStart || i == at.Count - 1 && !atEnd;
                return new SlabDefs.SpanInput(at[i] - at[i - 1], l, free ? (l + r) / 2 : low, r, 0.1, 0.1, 0.5, free ? "Linear" : q.Profile);
            })];
        }
    }

    /// <summary>The line moved sideways, its corners kept where the moved pieces meet.</summary>
    static List<double[]> Offset(List<double[]> p, double by)
    {
        if (Math.Abs(by) < 1e-12) return [.. p.Select(x => new[] { x[0], x[1] })];
        (double X, double Y) N(int i) { double dx = p[i + 1][0] - p[i][0], dy = p[i + 1][1] - p[i][1], l = Math.Sqrt(dx * dx + dy * dy); return (-dy / l, dx / l); }
        return [.. p.Select((x, i) =>
        {
            var (a, b) = (N(Math.Max(0, i - 1)), N(Math.Min(p.Count - 2, i)));
            var k = by / Math.Max(0.2, 1 + a.X * b.X + a.Y * b.Y);
            return new[] { x[0] + (a.X + b.X) * k, x[1] + (a.Y + b.Y) * k };
        })];
    }

    /// <summary>A tendon's spans by default: from support to support, a support being a column or a wall under the slab within
    /// <paramref name="reach"/> of the line. Used for new tendons and by Reset Supports and Spans to Default.</summary>
    public static List<SlabDefs.SpanInput> Spans(StructuralModel m, string story, IReadOnlyList<double[]> plan, double reach, double top, double bottom, string profile)
    {
        var thick = SlabDefs.SlabThicknessAt(m, story, plan) ?? throw new ArgumentException($"There is no slab under the tendon on {story}.");
        if (!(top > 0 && bottom > 0 && top < thick - bottom)) throw new ArgumentException($"The slab is {E2k.E2kText.Number(thick)} thick: the tendon's distances from its top and bottom do not fit in it.");
        double whole = 0; for (var i = 1; i < plan.Count; i++) whole += Len(plan[i - 1], plan[i]);
        var stops = new List<double>();
        void Stop(double x, double y, double within) { var (off, s) = Nearest(x, y); if (off <= within + ModelEdit.Tolerance * 10) stops.Add(s); }
        double Off(double x, double y) => Nearest(x, y).Off;
        (double Off, double At) Nearest(double x, double y)
        {
            double at = 0, best = double.MaxValue, s = 0;
            for (var i = 1; i < plan.Count; i++)
            {
                var (p, q) = (plan[i - 1], plan[i]); var l = Len(p, q);
                var t = Math.Clamp(((x - p[0]) * (q[0] - p[0]) + (y - p[1]) * (q[1] - p[1])) / (l * l), 0, 1);
                var d = Len([x, y], [p[0] + t * (q[0] - p[0]), p[1] + t * (q[1] - p[1])]);
                if (d < best) (best, s) = (d, at + t * l);
                at += l;
            }
            return (best, s);
        }
        // ETABS's own support is a column strip's centre line across the tendon (its ColumnStripSpine, ETABS's W01); support lines across it serve too.
        var own = new Run("", [.. plan]);
        foreach (var r in SlabDefs.Strips(m).Where(x => x.Story == story && x.DesignType == "Column").Select(x => new Run(x.Name, x.Plan)).Concat(PanelObjects.All(m, PanelObjects.Of("support_line")).Where(l => l.Story == story).Select(Of)))
            if (Cross(own, r) is { } c && Math.Abs(Along(own.Points, r.Points)) < 0.7) Stop(c[0], c[1], 0);
        var posts = Physical.Frames(m).Where(f => f.Kind == LineKind.Column && f.Story == story).Select(f => (f.J.X, f.J.Y)).ToList();
        foreach (var a in Physical.Areas(m))
        {
            if (a.Kind != AreaKind.Wall || a.Story != story) continue;
            var z = a.Corners.Max(c => c.Z); var head = a.Corners.Where(c => Math.Abs(c.Z - z) <= ModelEdit.Tolerance * 10).ToList();
            if (head.Count > 0) posts.Add((head.Average(c => c.X), head.Average(c => c.Y)));
        }
        foreach (var (x, y) in posts) Stop(x, y, reach);
        // Between two rows of columns, as in a middle strip, the nearest rows at its sides hold it up.
        if (stops.Count == 0 && posts.Count > 0) { var near = posts.Min(p => Off(p.X, p.Y)); foreach (var (x, y) in posts) Stop(x, y, near * 1.1); }
        // Supports less than a slab's depth apart are one; one that near to an end is the end.
        var at2 = new List<double> { 0 };
        foreach (var s in stops.Order()) if (s - at2[^1] > thick && whole - s > thick) at2.Add(s);
        at2.Add(whole);
        var spans = new List<SlabDefs.SpanInput>(); var bare = profile == "Parabola";
        for (var i = 1; i < at2.Count; i++)
        {
            double l = i == 1 ? thick / 2 : top, r = i == at2.Count - 1 ? thick / 2 : top;
            // A cantilever has no low point: it goes from its end up to its support.
            var hangs = at2.Count > 2 && (i == 1 && !stops.Exists(s => s <= thick) || i == at2.Count - 1 && !stops.Exists(s => s >= whole - thick));
            spans.Add(new(at2[i] - at2[i - 1], l, hangs ? (l + r) / 2 : thick - bottom, r, bare || hangs ? 0 : 0.1, bare || hangs ? 0 : 0.1, 0.5, hangs ? "Parabola" : profile));
        }
        return spans;
    }

    /// <summary>Edit > Edit Strip Widths: each strip's widths given, or Auto: half way to the strips beside it on its story and layer.</summary>
    public static int StripWidths(StructuralModel m, IReadOnlyList<string> names, double[]? widths)
    {
        if (names.Count == 0) throw new ArgumentException("Select the strips first.");
        if (widths is not (null or { Length: 4 })) throw new ArgumentException("Give the four widths: start left and right, end left and right.");
        var all = SlabDefs.Strips(m); var done = 0;
        foreach (var n in names.Distinct())
        {
            var s = all.Find(x => x.Name == n) ?? throw new ArgumentException($"There is no strip '{n}'.");
            var w = widths;
            if (w is null)
            {
                var beside = all.Where(x => x.Story == s.Story && x.Layer.Equals(s.Layer, StringComparison.OrdinalIgnoreCase)).ToList();
                var (left, _, right, _) = Gaps([.. beside.Select(x => new Run(x.Name, x.Plan))], beside.IndexOf(s));
                if (left is null && right is null) throw new ArgumentException($"Strip {n} has no strip beside it on layer {s.Layer}, so Auto has nothing to go by: give its widths.");
                double l = (left ?? right)!.Value / 2, r = (right ?? left)!.Value / 2; w = [l, r, l, r];
            }
            SlabDefs.SetStrip(m, s.Name, s.Story, s.Layer, s.Plan, w[0], w[1], s.DesignType, s.Design, s.IgnorePT, s.RebarMaterial, s.Llrf, w[2], w[3], s.Covers);
            done++;
        }
        return done;
    }

    /// <summary>The spans Reset Supports and Spans to Default gives a tendon; one that is a parabola stays parabolas.</summary>
    public static List<SlabDefs.SpanInput> DefaultSpans(StructuralModel m, string name, double top, double bottom)
    {
        var t = SlabDefs.Tendons(m).Find(x => x.Name == name) ?? throw new ArgumentException($"There is no tendon '{name}'.");
        return Spans(m, t.Story, t.Plan, SlabDefs.SlabThicknessAt(m, t.Story, t.Plan) ?? 0, top, bottom, t.Spans.FirstOrDefault()?.Type == "Parabola" ? "Parabola" : "Reverse Parabola");
    }

    /// <summary>Edit > Reset Supports and Spans to Default (no <paramref name="from"/>) and Paste Vertical Profile: the profile of another tendon,
    /// its spans in proportion to the new length.</summary>
    public static int Profile(StructuralModel m, IReadOnlyList<string> names, string? from, double top, double bottom)
    {
        if (names.Count == 0) throw new ArgumentException("Select the tendons first.");
        var all = SlabDefs.Tendons(m); SlabDefs.Tendon Of(string n) => all.Find(x => x.Name == n) ?? throw new ArgumentException($"There is no tendon '{n}'.");
        var source = from is null ? null : Of(from);
        foreach (var n in names.Distinct())
        {
            var t = Of(n); if (t == source) continue;
            var spans = source is null
                ? DefaultSpans(m, n, top, bottom)
                : [.. source.Spans.Select(s => new SlabDefs.SpanInput(s.Length * t.Length / source.Length, source.Datum - s.ZL, source.Datum - s.ZC, source.Datum - s.ZR, s.A, s.B, s.C, s.Type, s.D, s.ZD is { } zd ? source.Datum - zd : null))];
            SlabDefs.SetTendon(m, t.Name, t.Story, t.Plan, spans, t.Section, t.Strands, t.Bonded, t.Jack, t.Loss, t.Layer, t.MinRadius, steps: true);
        }
        return names.Distinct().Count();
    }
}
