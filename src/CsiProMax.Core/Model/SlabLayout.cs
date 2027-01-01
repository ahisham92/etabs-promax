namespace CsiProMax.Model;

/// <summary>
/// ETABS 23.2's Edit > Add/Edit Design Strips, Slab Panels, Support Lines and Tendons from the grid lines or from the support lines
/// selected (pictures Edit/Add Design Strips, Add Slab Panels, Add Support Lines and Edit Tendons submenu, 2026-12-30; Ahmed 2026-12-31).
/// The strips are as ETABS made them in ULT4-rebar-strips: grid direction X with Create Middle Design Strips on two grid lines 6 m apart gave
/// CSA1, MSA1 and CSA2 from the first cross grid line to the last, each half a span wide, the outer sides of the first and last too. Strips at unequal spans and of a fixed width, support lines, panels and quick
/// tendons are as ETABS 23.2 laid them on grids of 6, 6, 8, 9 and 9 m (its saves LAYOUT B1 to E5, 2026-12-31); what is left is in docs/NOT-PROVEN.md.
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
                // A fixed width is the middle strips' too, not what is left between the column strips (ETABS's E2, 2026-12-31).
                var half = width is { } all ? all / 2 : g / 4;
                made.Add(SlabDefs.SetStrip(m, Next("MS" + letter), story, layer, Between(runs[i].Points, runs[other].Points), half, half, "Middle"));
            }
        }
        return made;
    }

    /// <summary>Strips along support lines (ETABS's E4, 2026-12-31): at each point half way to what is beside it, another line or a point of a line that
    /// crosses there, and where nothing is, half the mean of the line's own spans at that point. Each strip is on its line's own layer.</summary>
    public static List<SlabDefs.Strip> AlongLines(StructuralModel m, string story, IReadOnlyList<PanelObjects.Item> lines, string? given)
    {
        var runs = lines.Select(Of).ToList(); var made = new List<SlabDefs.Strip>();
        var names = SlabDefs.Strips(m).Select(s => s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (r, own) in runs.Zip(lines))
        {
            var layer = (given ?? own.Layer).Trim().ToUpperInvariant(); var letter = layer is "A" or "B" ? layer : ""; var n = 1; while (!names.Add("CS" + letter + n)) n++;
            var w = Beside(runs, r); var last = w.Count - 1;
            made.Add(SlabDefs.SetStrip(m, "CS" + letter + n, story, layer, r.Points, w[0].Left, w[0].Right, endLeft: w[last].Left, endRight: w[last].Right,
                segments: [.. Enumerable.Range(1, last).Select(k => (w[k - 1].Left, w[k - 1].Right, w[k].Left, w[k].Right))]));
        }
        return made;
    }

    /// <summary>The widths a support line has on its left and right at each of its points.</summary>
    public static List<(double Left, double Right)> Beside(IReadOnlyList<Run> runs, Run r)
    {
        var p = r.Points; double dx = p[^1][0] - p[0][0], dy = p[^1][1] - p[0][1], l = Math.Sqrt(dx * dx + dy * dy), near = ModelEdit.Tolerance * 10;
        double Side(int i, double nx, double ny)
        {
            double? best = null; void To(double d) { if (d > near && (best is null || d < best)) best = d; }
            foreach (var o in runs)
            {
                if (ReferenceEquals(o, r)) continue;
                foreach (var q in o.Points) if (Math.Abs((q[0] - p[i][0]) * ny - (q[1] - p[i][1]) * nx) <= near) To((q[0] - p[i][0]) * nx + (q[1] - p[i][1]) * ny);
                for (var k = 1; k < o.Points.Count; k++)
                {
                    double[] a = o.Points[k - 1], b = o.Points[k]; double ex = b[0] - a[0], ey = b[1] - a[1], den = nx * ey - ny * ex;
                    if (Math.Abs(den) < 1e-9 * Len(a, b)) continue;
                    double wx = a[0] - p[i][0], wy = a[1] - p[i][1], t = (wx * ny - wy * nx) / den;
                    if (t >= -1e-9 && t <= 1 + 1e-9) To((wx * ey - wy * ex) / den);
                }
            }
            if (best is { } gap) return gap / 2;
            double before = i > 0 ? Len(p[i - 1], p[i]) : 0, after = i < p.Count - 1 ? Len(p[i], p[i + 1]) : 0;
            return (before + after) / (i > 0 && i < p.Count - 1 ? 4 : 2);
        }
        return [.. p.Select((_, i) => (Side(i, -dy / l, dx / l), Side(i, dy / l, -dx / l)))];
    }

    /// <summary>The line half way between two: point by point when they have as many, else between their ends.</summary>
    static List<double[]> Between(List<double[]> a, List<double[]> b)
    {
        if (a.Count != b.Count) (a, b) = ([a[0], a[^1]], [b[0], b[^1]]);
        if ((a[^1][0] - a[0][0]) * (b[^1][0] - b[0][0]) + (a[^1][1] - a[0][1]) * (b[^1][1] - b[0][1]) < 0) b = [.. Enumerable.Reverse(b)];
        return [.. a.Select((p, i) => new[] { (p[0] + b[i][0]) / 2, (p[1] + b[i][1]) / 2 })];
    }

    /// <summary>Support lines along the grid lines of a direction, through every joint of the floor's objects on them, named with the next
    /// free numbers (ETABS's C1 and C2, 2026-12-31). One that is already on the same line and layer is not made again.</summary>
    public static List<PanelObjects.Item> AddSupportLines(StructuralModel m, string story, IReadOnlyList<Run> runs, string layer)
    {
        var kind = PanelObjects.Of("support_line"); var made = new List<PanelObjects.Item>(); var joints = Joints(m, story);
        bool Same(double[] p, double[] q) => Len(p, q) <= ModelEdit.Tolerance * 10;
        foreach (var r in runs)
        {
            if (PanelObjects.All(m, kind).Exists(o => o.Story == story && o.Layer.Equals(layer, StringComparison.OrdinalIgnoreCase)
                && (Same(o.Points[0], r.Points[0]) && Same(o.Points[^1], r.Points[^1]) || Same(o.Points[0], r.Points[^1]) && Same(o.Points[^1], r.Points[0])))) continue;
            made.Add(PanelObjects.Set(m, kind, "", story, Through(r.Points, joints), "", 0, layer));
        }
        return made;
    }

    /// <summary>Where the frames and areas of a story meet its level, in plan.</summary>
    static List<double[]> Joints(StructuralModel m, string story)
    {
        var z = m.Elevation(m.StoryIndex(story));
        return [.. Physical.Frames(m).Where(f => f.Story == story).SelectMany(f => new[] { f.I, f.J }).Concat(Physical.Areas(m).Where(a => a.Story == story).SelectMany(a => a.Corners))
            .Where(p => Math.Abs(p.Z - z) <= ModelEdit.Tolerance * 10).Select(p => (p.X, p.Y)).Distinct().Select(p => new[] { p.X, p.Y })];
    }

    /// <summary>A line with the joints that lie on it as points of its own.</summary>
    static List<double[]> Through(List<double[]> line, List<double[]> joints)
    {
        var near = ModelEdit.Tolerance * 10; var through = new List<double[]> { line[0] };
        for (var i = 1; i < line.Count; i++)
        {
            double[] p = line[i - 1], q = line[i]; double l = Len(p, q), ux = (q[0] - p[0]) / l, uy = (q[1] - p[1]) / l;
            foreach (var (at, j) in joints.Select(j => ((j[0] - p[0]) * ux + (j[1] - p[1]) * uy, j)).Where(x => x.Item1 > near && x.Item1 < l - near && Math.Abs((x.j[0] - p[0]) * uy - (x.j[1] - p[1]) * ux) <= near).OrderBy(x => x.Item1))
                if (Len(through[^1], j) > near) through.Add(j);
            through.Add(q);
        }
        return through;
    }

    /// <summary>A slab panel in each bay between the lines one way and the lines the other way, whether it has a slab or not. ETABS counts the
    /// names on over a bay that has a panel already: beside panel 1 on the first of five bays it made 3 to 6 (its D1 and D2, 2026-12-31).</summary>
    public static List<PanelObjects.Item> AddPanels(StructuralModel m, string story, IReadOnlyList<Run> one, IReadOnlyList<Run> other)
    {
        if (one.Count < 2 || other.Count < 2) throw new ArgumentException("Slab panels lie between lines both ways: two at least along each direction.");
        var kind = PanelObjects.Of("slab_panel"); var all = PanelObjects.All(m, kind); var taken = all.Select(o => o.Name).ToHashSet(StringComparer.Ordinal);
        var have = all.Where(o => o.Story == story).Select(o => Middle(o.Points)).ToList();
        var made = new List<PanelObjects.Item>(); var number = 1; while (taken.Contains(Plain(number))) number++;
        // A line that lies on a longer one bounds nothing of its own.
        List<Run> Whole(IReadOnlyList<Run> runs) => Sorted([.. runs.Where(r => !runs.Any(o => !ReferenceEquals(o, r) && Length(o) > Length(r) && r.Points.All(p => Through([o.Points[0], o.Points[^1]], [p]).Count > 2 || Len(p, o.Points[0]) <= ModelEdit.Tolerance * 10 || Len(p, o.Points[^1]) <= ModelEdit.Tolerance * 10)))]);
        static double Length(Run r) => Len(r.Points[0], r.Points[^1]);
        var (rows, columns) = (Whole(one), Whole(other)); var points = one.Concat(other).SelectMany(r => r.Points).ToList();
        for (var j = 1; j < rows.Count; j++)
            for (var i = 1; i < columns.Count; i++)
            {
                double[]?[] c = [Cross(rows[j - 1], columns[i - 1]), Cross(rows[j - 1], columns[i]), Cross(rows[j], columns[i]), Cross(rows[j], columns[i - 1])];
                if (c.Any(p => p is null)) continue;
                var corners = c.Select(p => p!).ToList(); var name = number++;
                var mid = Centre(corners);
                if (have.Exists(h => Len(h, mid) <= ModelEdit.Tolerance * 10)) continue;
                while (taken.Contains(Plain(name))) name = number++;
                // The points of the support lines along its sides are corners of the panel too.
                var around = Through([.. corners, corners[0]], points); around.RemoveAt(around.Count - 1);
                made.Add(PanelObjects.Set(m, kind, Plain(name), story, around, "", 0)); have.Add(mid);
            }
        return made;
        static string Plain(int n) => n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        // A panel's points between its corners do not move its middle.
        static double[] Middle(IReadOnlyList<double[]> p)
        {
            var turns = p.Where((x, i) => { double[] a = p[(i + p.Count - 1) % p.Count], b = p[(i + 1) % p.Count]; return Math.Abs((x[0] - a[0]) * (b[1] - x[1]) - (x[1] - a[1]) * (b[0] - x[0])) > 1e-9 * Len(a, x) * Len(x, b); }).ToList();
            return Centre(turns.Count >= 3 ? turns : p);
        }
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
    public sealed record TendonPlan(int Number, double? Band, double Top, double Bottom, string Profile, string Section, int Strands, bool Bonded, SlabDefs.TendonJack? Jack, SlabDefs.TendonLoss? Loss);

    /// <summary>Tendons along each line, evenly over the band or the line's width, each with the program's kind of profile: high over
    /// the columns and walls it passes, low between them and at mid depth at its ends.</summary>
    public static List<SlabDefs.Tendon> AddTendons(StructuralModel m, string story, IReadOnlyList<(Run Line, double Left, double Right, string Layer)> lines, TendonPlan plan)
    {
        if (plan.Number is < 1 or > 200) throw new ArgumentException("The number of tendons along a line is from 1 to 200.");
        if (plan.Band is { } b && !(b >= 0 && double.IsFinite(b))) throw new ArgumentException("The band width is 0 or more.");
        var names = SlabDefs.Tendons(m).Select(t => t.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string Next() => NextNumber(names);
        var made = new List<SlabDefs.Tendon>();
        foreach (var (line, left, right, layer) in lines)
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
                made.Add(SlabDefs.SetTendon(m, Next(), story, points, Spans(m, story, points, Math.Max(left, right), plan.Top, plan.Bottom, plan.Profile), plan.Section, plan.Strands, plan.Bonded, plan.Jack, plan.Loss, layer));
            }
        }
        return made;
    }

    static string NextNumber(HashSet<string> taken) { for (var n = 1; ; n++) if (n.ToString(System.Globalization.CultureInfo.InvariantCulture) is var name && taken.Add(name)) return name; }

    /// <summary>What ETABS 23.2's Quick Tendon Layout asks for (Edit > Add/Edit Tendons > Add Tendons Using Selected Strips or Support Lines, pictured 2026-12-31).</summary>
    /// <param name="Size">Banded: the band's width. Distributed: the tendons' spacing.</param>
    public sealed record QuickPlan(bool Banded, double Size, string Section, string Profile, double MaxStress, double MinStress, double MaxBalance, double MinBalance);

    /// <summary>
    /// ETABS's Quick Tendon Layout along each strip or support line, as ETABS 23.2 laid them (its saves QT1-banded, B1, B1-distributed and B2, 2026-12-31):
    /// unbonded, jacked at the end to 1488 N/mm2 with losses of 186 and 93, the first tendon on the line itself, then those on its left and
    /// those on its right, also past the slab's edge. Banded: five, a fifth of the band apart. Distributed: each side's are evenly in that side's width.
    /// The force is the one that balances the largest self load ratio of the slab's weight in the longest span, within the precompression levels
    /// on the slab's section, in whole strands; the tendons share them. With these the tendons and strands of all 31 lines are ETABS's.
    /// </summary>
    public static List<SlabDefs.Tendon> QuickTendons(StructuralModel m, string story, IReadOnlyList<(Run Line, double Left, double Right, string Layer)> lines, QuickPlan q)
    {
        static void Positive(double v, string what) { if (!(v > 0 && double.IsFinite(v))) throw new ArgumentException($"{what} is more than zero."); }
        Positive(q.Size, q.Banded ? "The band width" : "The tendon spacing"); Positive(q.MaxStress, "The maximum precompression level"); Positive(q.MaxBalance, "The maximum self load balancing ratio");
        if (!(q.MinStress >= 0 && q.MinStress <= q.MaxStress && q.MinBalance >= 0 && q.MinBalance <= q.MaxBalance)) throw new ArgumentException("A minimum is from 0 to its maximum.");
        var strand = Strand(m, q.Section);
        // everything is looked at before anything is added
        var plans = new List<(List<double[]> Points, List<SlabDefs.SpanInput> Spans, List<string> Supports, int Strands, string Layer)>();
        foreach (var (line, left, right, layer) in lines)
        {
            var width = left + right; if (!(width > 0)) throw new ArgumentException($"{line.Name} has no width.");
            var thick = Thick(m, story, line.Points, left, right); var (spans, supports) = Supported(m, story, line.Points, q.Profile, true);
            var s = spans.MaxBy(x => x.Length)!; var hang = s.DepthLow - (s.DepthLeft + s.DepthRight) / 2;
            double force = s.Type != "Linear" && hang > 1e-9 ? q.MaxBalance * Weight(m, story) * thick * width * s.Length * s.Length / (8 * hang) : double.MaxValue;
            force = Math.Clamp(force, q.MinStress * thick * width, q.MaxStress * thick * width);
            double need = Math.Round(force / strand), room = q.Banded ? 5 : width / q.Size; var strands = Math.Max(1, (int)Math.Round(need / room));
            var number = q.Banded ? 5 : (int)Math.Clamp(Math.Round(need / strands), 1, 1000); if (number > 500) throw new ArgumentException("That is more than 500 tendons a strip.");
            var onLeft = q.Banded ? 2 : (int)Math.Round((number - 1) * left / width); var onRight = number - 1 - onLeft;
            double Step(double side, int n) => q.Banded ? q.Size / 5 : side / (n + 0.5);
            foreach (var o in Enumerable.Range(0, onLeft + 1).Select(k => k * Step(left, onLeft)).Concat(Enumerable.Range(1, onRight).Select(k => -k * Step(right, onRight))))
                plans.Add((Offset(line.Points, o), spans, supports, strands, layer));
        }
        var (jack, loss) = Jacked(m); var names = SlabDefs.Tendons(m).Select(t => t.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. plans.Select(p => SlabDefs.SetTendon(m, NextNumber(names), story, p.Points, p.Spans, q.Section, p.Strands, false, jack, loss, p.Layer, steps: true, supports: p.Supports))];
    }

    /// <summary>
    /// ETABS's Add Tendon to Selected Beams, which asks for nothing (its save B3, 2026-12-31): one tendon of one strand along each concrete beam, or run of
    /// beams end to end, on layer Other; straight at mid depth, or where column strips or support lines cross it a Reverse Parabola between them.
    /// </summary>
    public static List<SlabDefs.Tendon> BeamTendons(StructuralModel m, IReadOnlyList<PhysicalFrame> beams, string section)
    {
        Strand(m, section); var near = ModelEdit.Tolerance * 10;
        var left = beams.Where(b => m.FrameSections.Find(s => s.Name == b.Section) is { } s && m.Materials.Find(x => x.Name == s.Material)?.Type.Equals("Concrete", StringComparison.OrdinalIgnoreCase) == true).ToList();
        if (left.Count == 0) throw new ArgumentException("Select concrete beams: a tendon is not put in a steel beam.");
        var names = SlabDefs.Tendons(m).Select(t => t.Name).ToHashSet(StringComparer.OrdinalIgnoreCase); var plans = new List<(string Story, List<double[]> Points, (List<SlabDefs.SpanInput> Spans, List<string> Supports) Profile)>();
        static double[] P(Xyz p) => [p.X, p.Y];
        while (left.Count > 0)
        {
            var first = left[0]; left.RemoveAt(0); List<double[]> run = [P(first.I), P(first.J)];
            for (var more = true; more;)
            {
                more = false;
                foreach (var b in left.Where(b => b.Story == first.Story && Along(run, [P(b.I), P(b.J)]) is var c && Math.Abs(c) > 1 - 1e-9).ToList())
                {
                    var (i, j) = Along(run, [P(b.I), P(b.J)]) > 0 ? (P(b.I), P(b.J)) : (P(b.J), P(b.I));
                    if (Len(run[^1], i) <= near) run.Add(j); else if (Len(run[0], j) <= near) run.Insert(0, i); else continue;
                    left.Remove(b); more = true;
                }
            }
            plans.Add((first.Story, run, Supported(m, first.Story, run, "Reverse Parabola", true, beam: true)));
        }
        var (jack, loss) = Jacked(m);
        return [.. plans.Select(p => SlabDefs.SetTendon(m, NextNumber(names), p.Story, p.Points, p.Profile.Spans, section, 1, false, jack, loss, "Other", steps: true, supports: p.Profile.Supports))];
    }

    // ETABS jacks a tendon it lays out itself to 1488 N/mm2, with fixed losses of 186 and 93; here in the model's units.
    static (double Jacked, double Stressing, double LongTerm) Stresses(StructuralModel m)
    {
        double fu = 1 / (ModelUnits.ForceKn(m.Units.Force) ?? 1), lu = 1 / (ModelUnits.LengthM(m.Units.Length) ?? 1), su = fu / (lu * lu);
        return (1488000 * su, 186000 * su, 93000 * su);
    }

    /// <summary>The force in one strand after the losses.</summary>
    static double Strand(StructuralModel m, string section) => (SlabDefs.TendonSectionList(m).FirstOrDefault(s => s.Name == section) ?? throw new ArgumentException($"There is no tendon section '{section}'.")).StrandArea
        * (Stresses(m) is var s ? s.Jacked - s.Stressing - s.LongTerm : 0);

    /// <summary>The jacking and losses of such a tendon, its two load patterns made where the model has none.</summary>
    static (SlabDefs.TendonJack, SlabDefs.TendonLoss) Jacked(StructuralModel m)
    {
        string Pattern(string type, string name) { if (m.LoadPatterns.FirstOrDefault(p => p.Type.Equals(type, StringComparison.OrdinalIgnoreCase)) is { } had) return had.Name; m.AddLoadPattern(name, type); return name; }
        var s = Stresses(m); var final = Pattern("Prestress-Final", "PT-FINAL"); var transfer = Pattern("Prestress-Transfer", "PT-TRANSFER");
        return (new(transfer, final, s.Jacked, "J"), new("Fixed", s.Stressing, s.LongTerm));
    }

    /// <summary>The slab's thickness along a line: on it first, then beside it; 200 mm, as ETABS took it, where there is a deck or nothing.</summary>
    static double Thick(StructuralModel m, string story, List<double[]> line, double left = 0, double right = 0)
    {
        foreach (var o in left + right > 0 ? new[] { 0, left / 2, -right / 2 } : [0])
        {
            var p = Offset(line, o);
            for (var i = 1; i < p.Count; i++) for (var k = 0; k < 20; k++) if (SlabDefs.SlabThicknessAt(m, story, [Part(p[i - 1], p[i], (k + 0.5) / 20)], decks: false) is { } t) return t;
        }
        return Metric(m, 200, 8);
    }

    /// <summary>The unit weight of the story's slabs by their own concrete.</summary>
    static double Weight(StructuralModel m, string story)
    {
        foreach (var name in m.AreaAssigns.Where(a => a.Story == story).Select(a => a.Section).Concat(m.ShellSections.Select(s => s.Name)).Distinct())
            if (m.ShellSections.Find(s => s.Name == name) is { IsWall: false, IsDeck: false } s && m.Materials.Find(x => x.Name == s.Material)?.Number("WEIGHTPERVOLUME") is > 0 and var w) return w;
        return m.ConcreteUnitWeight();
    }

    /// <summary>A length ETABS gives in round millimetres in a metric model and in round inches in a U.S. one.</summary>
    static double Metric(StructuralModel m, double mm, double inches) => (m.Units.Length.ToLowerInvariant() is "in" or "ft" or "inch" or "feet" ? inches * 0.0254 : mm / 1000) / (ModelUnits.LengthM(m.Units.Length) ?? 1);

    /// <summary>How far along a line the column strips and support lines of its story cross it, in order.</summary>
    static List<double> Stops(StructuralModel m, string story, IReadOnlyList<double[]> points)
    {
        var own = new Run("", [.. points]); var stops = new List<double>();
        foreach (var r in SlabDefs.Strips(m).Where(x => x.Story == story && x.DesignType == "Column").Select(x => new Run(x.Name, x.Plan)).Concat(PanelObjects.All(m, PanelObjects.Of("support_line")).Where(l => l.Story == story).Select(Of)))
            if (Math.Abs(Along(own.Points, r.Points)) < 0.7 && Cross(own, r) is { } c)
            {
                double from = 0;
                for (var i = 1; i < points.Count; i++)
                {
                    var l = Len(points[i - 1], points[i]); var s = ((c[0] - points[i - 1][0]) * (points[i][0] - points[i - 1][0]) + (c[1] - points[i - 1][1]) * (points[i][1] - points[i - 1][1])) / l;
                    if (s >= -1e-6 * l && s <= (1 + 1e-6) * l && Len(c, [points[i - 1][0] + (points[i][0] - points[i - 1][0]) * s / l, points[i - 1][1] + (points[i][1] - points[i - 1][1]) * s / l]) <= ModelEdit.Tolerance * 10) { stops.Add(from + s); break; }
                    from += l;
                }
            }
        return [.. stops.Order()];
    }

    /// <summary>
    /// The spans ETABS gives a tendon between the column strips and support lines that cross it; with none, one straight piece at mid depth.
    /// Each span goes by its own depth: a beam under it at mid span (50 mm from its top and bottom), else the slab (25 mm, and 40 mm above
    /// its bottom in a first or last span). The tendon ends at mid depth.
    /// </summary>
    static (List<SlabDefs.SpanInput> Spans, List<string> Supports) Supported(StructuralModel m, string story, List<double[]> points, string profile, bool beams, bool beam = false)
    {
        double whole = 0; for (var i = 1; i < points.Count; i++) whole += Len(points[i - 1], points[i]);
        var stops = Stops(m, story, points); var least = Math.Min(Metric(m, 200, 8), whole / 100); var at = new List<double> { 0 };
        foreach (var s in stops) if (s - at[^1] > least && whole - s > least) at.Add(s);
        at.Add(whole);
        bool atStart = stops.Exists(s => s <= least), atEnd = stops.Exists(s => s >= whole - least);
        var over = beams ? Physical.Frames(m).Where(f => f.Story == story && f.Kind == LineKind.Beam).ToList() : [];
        List<SlabDefs.SpanInput> spans = [.. Enumerable.Range(1, at.Count - 1).Select(i =>
        {
            bool first = i == 1, last = i == at.Count - 1; var mid = On((at[i - 1] + at[i]) / 2);
            double near = ModelEdit.Tolerance * 10, top, low, thick;
            var depth = over.Where(f => Len([f.I.X, f.I.Y], mid) + Len(mid, [f.J.X, f.J.Y]) - Len([f.I.X, f.I.Y], [f.J.X, f.J.Y]) <= near && Math.Abs(Along(points, [[f.I.X, f.I.Y], [f.J.X, f.J.Y]])) > 0.99)
                .Select(f => Depth(m, f.Section)).FirstOrDefault(d => d > 0);
            if (depth is { } d) { thick = d; top = Metric(m, 50, 2); low = d - top; }
            else
            {
                thick = SlabDefs.SlabThicknessAt(m, story, [mid], decks: false) ?? Thick(m, story, points);
                top = Metric(m, 25, 1); low = thick - (first || last ? Metric(m, 40, 1.5) : top);
            }
            if (low <= thick / 2) throw new ArgumentException("The slab is too thin for tendons.");
            if (first && !atStart && last && !atEnd) return new(at[i] - at[i - 1], thick / 2, thick / 2, thick / 2, beam ? 0 : 0.1, beam ? 0 : 0.1, 0.5, "Linear");
            double l = first ? thick / 2 : top, r = last && !beam ? thick / 2 : top; var free = first && !atStart || last && !atEnd;
            return new SlabDefs.SpanInput(at[i] - at[i - 1], l, free ? (l + r) / 2 : low, r, beam && first ? 0 : 0.1, 0.1, 0.5, free ? "Linear" : profile);
        })];
        return (spans, [.. at.Select((_, i) => i == 0 && !atStart || i == at.Count - 1 && !atEnd ? "None" : "ColumnStripSpine")]);
        double[] On(double s)
        {
            for (var i = 1; ; i++) { var l = Len(points[i - 1], points[i]); if (s <= l || i == points.Count - 1) return Part(points[i - 1], points[i], s / l); s -= l; }
        }
    }

    static double[] Part(double[] a, double[] b, double t) => [a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t];

    /// <summary>A beam section's depth: typed in the model, or the program's own library's.</summary>
    static double? Depth(StructuralModel m, string? section) => m.FrameSections.Find(s => s.Name == section) is { } s ? s.Number("D") ?? AlongWith.LibraryShape(m, s.Shape)?.Dims.GetValueOrDefault("D") : null;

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

    /// <param name="segment">The segment whose widths they are, from 1; 0 is the whole strip.</param>
    /// <summary>Edit > Edit Strip Widths: each strip's widths given, or Auto: half way to the strips beside it on its story and layer.</summary>
    public static int StripWidths(StructuralModel m, IReadOnlyList<string> names, double[]? widths, int segment = 0)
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
            if (segment != 0 && widths is not null)
            {
                var parts = s.Parts(); if (segment < 1 || segment > parts.Count) throw new ArgumentException($"Strip {n} has {parts.Count} segment{(parts.Count == 1 ? "" : "s")}.");
                parts[segment - 1] = (w[0], w[1], w[2], w[3]);
                SlabDefs.SetStrip(m, s.Name, s.Story, s.Layer, s.Plan, parts[0].Left, parts[0].Right, s.DesignType, s.Design, s.IgnorePT, s.RebarMaterial, s.Llrf, parts[^1].EndLeft, parts[^1].EndRight, s.Covers, parts);
                done++; continue;
            }
            SlabDefs.SetStrip(m, s.Name, s.Story, s.Layer, s.Plan, w[0], w[1], s.DesignType, s.Design, s.IgnorePT, s.RebarMaterial, s.Llrf, w[2], w[3], s.Covers);
            done++;
        }
        return done;
    }

    /// <summary>The spans Reset Supports and Spans to Default gives a tendon. Where column strips or support lines cross it, they are its supports, as in
    /// ETABS's save B1-distributed-then-reset (2026-12-31): Reverse Parabolas by the slab's thickness. With none, the columns and walls it passes.</summary>
    public static List<SlabDefs.SpanInput> DefaultSpans(StructuralModel m, string name, double top, double bottom)
    {
        var t = SlabDefs.Tendons(m).Find(x => x.Name == name) ?? throw new ArgumentException($"There is no tendon '{name}'.");
        if (Stops(m, t.Story, t.Plan).Count > 0) return Supported(m, t.Story, t.Plan, "Reverse Parabola", false).Spans;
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
            var supports = source is null && Stops(m, t.Story, t.Plan).Count > 0 ? Supported(m, t.Story, t.Plan, "Reverse Parabola", false).Supports : null;
            SlabDefs.SetTendon(m, t.Name, t.Story, t.Plan, spans, t.Section, t.Strands, t.Bonded, t.Jack, t.Loss, t.Layer, t.MinRadius, steps: true, supports: supports);
        }
        return names.Distinct().Count();
    }
}
