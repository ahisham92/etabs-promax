namespace CsiProMax.Model;

/// <summary>
/// Edit > Align Joints/Frames/Edges, Trim and Extend Frame/Tendon/Strip Objects, and SAP2000's Trim/Extend Frames (Ahmed 2026-12-31): an
/// end goes along its own line to the nearest of the other lines selected, inwards to trim and outwards to extend. A frame's end goes only
/// where its joint is selected; the other frames, and the edges of the shells, are what it may stop at. A strip or a tendon has no joints
/// of its own: an end goes when a selected joint is at its place, and both go when there is none at either.
/// The method (which end goes, and that only the nearer one goes when both would meet) is from Cobalt, by Joey (cubicrootofi).
/// </summary>
public static class TrimExtend
{
    /// <summary>What changed, by kind, and the frames left because their new end is not on a level of the model.</summary>
    public sealed record Outcome(int Frames, int Strips, int Tendons, List<string> OffLevel);

    /// <param name="objects">The frames and shells selected: each is a line to stop at, and a frame with a selected end joint is cut or lengthened there.</param>
    /// <param name="joints">The joints selected, in space.</param>
    public static Outcome Run(StructuralModel m, IReadOnlyList<ModelOps.Obj> objects, IReadOnlyList<double[]> joints, IReadOnlyList<string> strips, IReadOnlyList<string> tendons, bool extend)
    {
        var near = ModelEdit.Tolerance * 10;
        var (frames, areas) = (Physical.Frames(m).ToDictionary(f => (f.Label, f.Story)), Physical.Areas(m).ToDictionary(a => (a.Label, a.Story)));
        var lines = new List<(ModelOps.Obj Of, bool Level, double[] A, double[] B)>();
        foreach (var o in objects.Distinct())
        {
            if (o.Line)
            {
                if (!frames.TryGetValue((o.Label, o.Story), out var f)) continue;
                List<double[]> run = (m.Curves ?? []).Find(c => c.Label == o.Label && c.Story == o.Story) is { } curve ? EtabsObjects.Polyline(curve) : [[f.I.X, f.I.Y, f.I.Z], [f.J.X, f.J.Y, f.J.Z]];
                for (var i = 1; i < run.Count; i++) lines.Add((o, f.Kind == LineKind.Beam, run[i - 1], run[i]));
            }
            else if (areas.TryGetValue((o.Label, o.Story), out var a))
                for (var i = 0; i < a.Corners.Count; i++)
                {
                    var (p, q) = (a.Corners[i], a.Corners[(i + 1) % a.Corners.Count]);
                    lines.Add((o, a.Kind == AreaKind.Floor, [p.X, p.Y, p.Z], [q.X, q.Y, q.Z]));
                }
        }
        bool Picked(double[] p) => joints.Any(j => Far(j, p) <= near);

        // Strips and tendons lie in their story's floor: beams and floors stop them. Only their first and last pieces change.
        (double[]? Start, double[]? End) InPlan(List<double[]> plan, double z)
        {
            double[] At(int i) => [plan[i][0], plan[i][1], z];
            var stops = lines.Where(l => l.Level).ToList();
            bool a = Picked(At(0)), b = Picked(At(plan.Count - 1)), none = !a && !b, one = plan.Count == 2;
            var first = Ends(At(0), At(1), stops, a || none, one && (b || none), extend, near).Start;
            var last = Ends(At(plan.Count - 2), At(plan.Count - 1), stops, one && (a || none), b || none, extend, near).End;
            return (first, last);
        }
        static List<double[]> Moved(List<double[]> plan, double[]? start, double[]? end)
        {
            var now = plan.Select(p => new[] { p[0], p[1] }).ToList();
            if (start is not null) now[0] = [start[0], start[1]];
            if (end is not null) now[^1] = [end[0], end[1]];
            return now;
        }
        int nStrips = 0, nTendons = 0, nFrames = 0;
        foreach (var name in strips.Distinct())
        {
            var s = SlabDefs.Strips(m).Find(x => x.Name == name) ?? throw new ArgumentException($"There is no strip '{name}'.");
            if (s.Plan.Count < 2 || m.StoryIndex(s.Story) is not (>= 0 and var si)) continue;
            var (start, end) = InPlan(s.Plan, m.Elevation(si));
            if (start is null && end is null) continue;
            SlabDefs.SetStrip(m, s.Name, s.Story, s.Layer, Moved(s.Plan, start, end), s.WidthLeft, s.WidthRight, s.DesignType, s.Design, s.IgnorePT, s.RebarMaterial, s.Llrf, s.EndLeft, s.EndRight, s.Covers);
            nStrips++;
        }
        foreach (var name in tendons.Distinct())
        {
            var t = SlabDefs.Tendons(m).Find(x => x.Name == name) ?? throw new ArgumentException($"There is no tendon '{name}'.");
            if (t.Plan.Count < 2 || t.Spans.Count == 0) continue;
            var (start, end) = InPlan(t.Plan, t.Datum);
            if (start is null && end is null) continue;
            var plan = Moved(t.Plan, start, end);
            SlabDefs.SetTendon(m, t.Name, t.Story, plan, Shifted(t, start, end), t.Section, t.Strands, t.Bonded, t.Jack, t.Loss, t.Layer, t.MinRadius, steps: true);
            nTendons++;
        }

        var off = new List<string>();
        foreach (var o in objects.Where(o => o.Line).Distinct())
        {
            if (!frames.TryGetValue((o.Label, o.Story), out var f)) continue;
            if ((m.Curves ?? []).Exists(c => c.Label == o.Label && c.Story == o.Story)) continue; // nothing says how a curve goes on past its ends
            double[] i = [f.I.X, f.I.Y, f.I.Z], j = [f.J.X, f.J.Y, f.J.Z];
            var (start, end) = Ends(i, j, lines.Where(l => l.Of != o).ToList(), Picked(i), Picked(j), extend, near);
            var done = false;
            foreach (var (was, now) in new[] { (i, start), (j, end) })
            {
                if (now is null) continue;
                // The model's joints stand on its levels: an end whose height would change cannot go there.
                if (m.Target == ProgramOptions.Sap2000 && m.LineAssigns.Count(x => x.Label == o.Label) == 1)
                {
                    // SAP2000's joints stand at any height, and only the end that was picked goes, a column's too.
                    var l = m.Line(o.Label)!;
                    var level = m.Elevation(m.StoryIndex(o.Story) - (was == i ? l.StoriesBelowI : 0));
                    var joint = m.PointAt(now[0], now[1], level - now[2]).Name;
                    if (was == i) l.PointI = joint; else l.PointJ = joint;
                    done = true;
                    continue;
                }
                if (Math.Abs(now[2] - was[2]) > near) { off.Add(o.ToString()); continue; }
                ModelOps.Reshape(m, o, was[0], was[1], now[0], now[1]);
                done = true;
            }
            if (done) nFrames++;
        }
        return new Outcome(nFrames, nStrips, nTendons, [.. off.Distinct()]);
    }

    /// <summary>A tendon's spans on its new length: what is cut off or added comes off or onto its first and last spans; a span cut off whole
    /// goes, and the tendon keeps the height it had where it is cut.</summary>
    private static List<SlabDefs.SpanInput> Shifted(SlabDefs.Tendon t, double[]? start, double[]? end)
    {
        double Along(double[]? to, int at, int next, bool first)
        {
            if (to is null) return 0;
            var (p, q) = (t.Plan[at], t.Plan[next]);
            var l = Math.Sqrt((q[0] - p[0]) * (q[0] - p[0]) + (q[1] - p[1]) * (q[1] - p[1]));
            return ((to[0] - p[0]) * (q[0] - p[0]) + (to[1] - p[1]) * (q[1] - p[1])) / l * (first ? 1 : -1);
        }
        double s0 = Along(start, 0, 1, true), s1 = t.Length + Along(end, t.Plan.Count - 1, t.Plan.Count - 2, false), at = 0;
        var made = new List<SlabDefs.SpanInput>();
        for (var k = 0; k < t.Spans.Count; k++)
        {
            var sp = t.Spans[k];
            double a = k == 0 ? s0 : Math.Max(at, s0), b = k == t.Spans.Count - 1 ? s1 : Math.Min(at + sp.Length, s1);
            var from = at; at += sp.Length;
            if (b - a <= ModelEdit.Tolerance * 10) continue;
            double Depth(double s) => t.Datum - SlabDefs.SpanZ(sp, Math.Clamp(s - from, 0, sp.Length));
            var low = from + sp.C * sp.Length;
            if (sp.Type is not ("Linear" or "Parabola" or "Reverse Parabola"))
            {
                // The other types keep their own level ends and the points that are inside what is left; a span that loses one of its points is straight from there on.
                double L = b - a, left = Math.Max(0, sp.A * sp.Length - (a - from)) / L, right = Math.Max(0, sp.B * sp.Length - (from + sp.Length - b)) / L, second = from + sp.D * sp.Length;
                bool Inside(double s) => s > a + 1e-9 && s < b - 1e-9;
                var (one, two) = (sp.Type.StartsWith("Harped", StringComparison.Ordinal) && Inside(low), sp.Type == "Harped Two Points" && Inside(second));
                var type = !sp.Type.StartsWith("Harped", StringComparison.Ordinal) ? sp.Type : one && two ? sp.Type : one || two ? "Harped One Point" : "Linear";
                var at1 = one ? low : two ? second : (a + b) / 2;
                made.Add(new(L, Depth(a), Depth(at1), Depth(b), Math.Min(1, left), Math.Min(1, right), (at1 - a) / L, type, one && two ? (second - a) / L : 0.7, one && two ? Depth(second) : null));
                continue;
            }
            // The low point stays where it is while it is inside what is left; else the span has it in its middle, at the tendon's height there.
            if (low > a + 1e-9 && low < b - 1e-9)
            {
                var c = (low - a) / (b - a);
                made.Add(new(b - a, Depth(a), t.Datum - sp.ZC, Depth(b), Math.Min(sp.A, c), Math.Min(sp.B, 1 - c), c, sp.Type));
            }
            else made.Add(new(b - a, Depth(a), Depth((a + b) / 2), Depth(b), 0, 0, 0.5, sp.Type));
        }
        return made;
    }

    private static double Far(double[] a, double[] b) => Math.Sqrt(Enumerable.Range(0, 3).Sum(k => (a[k] - b[k]) * (a[k] - b[k])));

    /// <summary>Where the ends of the line from p to q go: the first crossing inwards to trim, outwards to extend; null is an end that stays.</summary>
    private static (double[]? Start, double[]? End) Ends(double[] p, double[] q, List<(ModelOps.Obj Of, bool Level, double[] A, double[] B)> stops, bool startFree, bool endFree, bool extend, double near)
    {
        if (!startFree && !endFree) return (null, null);
        var length = Far(p, q);
        if (length <= near) return (null, null);
        double[] u = [(q[0] - p[0]) / length, (q[1] - p[1]) / length, (q[2] - p[2]) / length];
        double[] At(double s) => [p[0] + s * u[0], p[1] + s * u[1], p[2] + s * u[2]];
        static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
        var places = new List<double>();
        foreach (var (_, _, a, b) in stops)
        {
            // The two lines are nearest at s on this one and t on the other; they cross when that is one point, on the other between its ends.
            double[] v = [b[0] - a[0], b[1] - a[1], b[2] - a[2]], w = [a[0] - p[0], a[1] - p[1], a[2] - p[2]];
            double vv = Dot(v, v), uv = Dot(u, v), d = vv - uv * uv;
            if (!(d > 1e-12 * vv)) continue; // parallel
            double wu = Dot(w, u), wv = Dot(w, v), s = (wu * vv - wv * uv) / d, t = Math.Clamp((wu * uv - wv) / d, 0, 1);
            if (Far(At(s), [a[0] + t * v[0], a[1] + t * v[1], a[2] + t * v[2]]) <= near) places.Add(s);
        }
        double? start = null, end = null;
        if (startFree) start = (extend ? places.Where(s => s < -near).OrderDescending() : places.Where(s => s > -near && s < length - near).Order()).Cast<double?>().FirstOrDefault();
        if (endFree) end = (extend ? places.Where(s => s > length + near).Order() : places.Where(s => s > near && s < length + near).OrderDescending()).Cast<double?>().FirstOrDefault();
        // An end that lies on a line has nothing to trim.
        if (start is { } s0 && Math.Abs(s0) <= near) start = null;
        if (end is { } e0 && Math.Abs(e0 - length) <= near) end = null;
        // Both ends cannot go to one place: the shorter part is what is cut off.
        if (start is { } from && end is { } to && to - from <= near) { if (from < length - to) end = null; else start = null; }
        return (start is { } x ? At(x) : null, end is { } y ? At(y) : null);
    }
}
