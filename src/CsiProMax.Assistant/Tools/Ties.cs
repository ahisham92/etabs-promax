namespace CsiProMax.Assistant.Tools;

/// <summary>
/// ETABS's ties between elements that don't share their joints (its automatic edge constraints): a joint that lies on an element's edge between its two
/// ends is tied to the two, so what other elements put on it goes into the element's own ends by how near they are, as a beam between the two would carry
/// it. Every value of two walls with a panel between them, whose lower corners stand on the walls' edges (RS3, ETABS 23.2, 2027-01-01).
/// Used where many members are cut: piers, spandrels and stories (<see cref="EarlyMembers"/>) and section cuts (<see cref="EarlyCuts"/>).
/// </summary>
internal sealed class Ties(SolvedResults solved, double near)
{
    private const int Most = 40; // joints that are worked out together
    private readonly double _unit = solved.LengthScale;
    private readonly Dictionary<int, List<(int Joint, double[]? Way)>?> _reaching = [];
    private ILookup<(long, long, long), int>? _plan;
    private ILookup<int, (bool Frame, int Element, int Corner)>? _meeting;

    private double X(int joint) => solved.Members.Xyz[3 * joint] * _unit;
    private double Y(int joint) => solved.Members.Xyz[3 * joint + 1] * _unit;
    private double Z(int joint) => solved.Members.Xyz[3 * joint + 2] * _unit;

    /// <summary>The joints on the edge between two, with the share of the second.</summary>
    internal IEnumerable<(int Joint, double Share)> Held(int from, int to)
    {
        long Cell(double v) => (long)Math.Floor(v / (1000 * near));
        _plan ??= Enumerable.Range(0, solved.Members.Xyz.Length / 3).ToLookup(j => (Cell(X(j)), Cell(Y(j)), Cell(Z(j))));
        double[] a = [X(from), Y(from), Z(from)], d = [X(to) - a[0], Y(to) - a[1], Z(to) - a[2]];
        var length = Math.Sqrt(d.Sum(v => v * v));
        (long, long) Range(int k) => (Cell(Math.Min(a[k], a[k] + d[k]) - near), Cell(Math.Max(a[k], a[k] + d[k]) + near));
        var (x0, x1) = Range(0); var (y0, y1) = Range(1); var (z0, z1) = Range(2);
        for (var i = x0; i <= x1; i++) for (var k = y0; k <= y1; k++) for (var n = z0; n <= z1; n++)
            foreach (var j in _plan[(i, k, n)])
            {
                double px = X(j) - a[0], py = Y(j) - a[1], pz = Z(j) - a[2], t = (px * d[0] + py * d[1] + pz * d[2]) / length;
                if (t > near && t < length - near && px * px + py * py + pz * pz - t * t <= near * near) yield return (j, t / length);
            }
    }

    /// <summary>The two corners next to one of a shell element.</summary>
    internal int[] Beside(int shell, int corner) { var js = solved.Members.Shells[shell].Joints; return [js[(corner + 1) % js.Length], js[(corner + js.Length - 1) % js.Length]]; }

    /// <summary>Every element's end at each joint.</summary>
    internal ILookup<int, (bool Frame, int Element, int Corner)> Meeting => _meeting ??= Enumerable.Range(0, solved.Members.Frames.Count).SelectMany(k => new[] { (J: solved.Members.Frames[k].Frame.I, Of: (true, k, 0)), (J: solved.Members.Frames[k].Frame.J, Of: (true, k, 1)) })
        .Concat(Enumerable.Range(0, solved.Members.Shells.Count).SelectMany(k => solved.Members.Shells[k].Joints.Select((j, c) => (J: j, Of: (false, k, c))))).ToLookup(x => x.J, x => x.Of);

    /// <summary>
    /// The joints whose forces come through a joint that lies on an edge: its own, and where other joints lie on edges that end at it, theirs, and theirs in
    /// turn. Two walls side by side can hold each other (one stops at a roof, the other goes through, each with a joint on the other's side): then what comes
    /// back counts too, so the joints are worked out together, as ETABS's ties do (ES1 and ES2, ETABS 23.2, 2027-01-01; first seen on the large building).
    /// Each joint with how its forces arrive, 6 x 6, or null for as they are. Null when it can't be told.
    /// </summary>
    internal List<(int Joint, double[]? Way)>? Reaching(int on)
    {
        if (_reaching.TryGetValue(on, out var had)) return had;
        List<(int, double[]?)> alone = [(on, null)];
        List<int> all = [on]; var at = new Dictionary<int, int> { [on] = 0 };
        var gives = new List<(int From, int To, double[] Way)>(); var edges = new Dictionary<int, (int, int)>(); var twice = false;
        for (var i = 0; i < all.Count && all.Count <= Most; i++)
            foreach (var next in Meeting[all[i]].Where(m => !m.Frame).SelectMany(m => Beside(m.Element, m.Corner)).Distinct())
                foreach (var (q, share) in Held(next, all[i]))
                {
                    if (!at.TryGetValue(q, out var n)) { at[q] = n = all.Count; all.Add(q); }
                    var edge = (Math.Min(next, all[i]), Math.Max(next, all[i]));
                    if (edges.TryGetValue(q, out var other) && other != edge) twice = true; else edges[q] = edge;
                    gives.Add((n, i, Carried([X(all[i]) - X(next), Y(all[i]) - Y(next), Z(all[i]) - Z(next)], share)));
                }
        if (gives.Count == 0) return _reaching[on] = alone;
        if (all.Count > Most) return _reaching[on] = null;
        // do they come round to a joint again?
        var round = false; var seen = new int[all.Count];
        void Walk(int to) { seen[to] = 1; foreach (var g in gives) if (g.To == to) { if (seen[g.From] == 1) round = true; else if (seen[g.From] == 0) Walk(g.From); } seen[to] = 2; }
        Walk(0);
        // a joint on two edges: which of them carries it is not known. Without a round, what stands at the joint itself is all that was ever seen to count.
        if (twice) return _reaching[on] = round ? null : alone;
        return _reaching[on] = Together(all.Count, gives) is { } ways ? [.. all.Select((q, n) => (q, (double[]?)ways[n]))] : null;
    }

    /// <summary>
    /// How the six forces at a place on an edge arrive at the edge's end, <paramref name="s"/> of the way to it: as a beam bends, and evenly along the edge and
    /// about it. <paramref name="along"/> is the edge, to that end. Six rows of six.
    /// </summary>
    internal static double[] Carried(double[] along, double s)
    {
        var length = Math.Sqrt(along[0] * along[0] + along[1] * along[1] + along[2] * along[2]);
        double ex = along[0] / length, ey = along[1] / length, ez = along[2] / length;
        double move = s * s * (3 - 2 * s), turn = 6 * s * (1 - s) / length, lean = length * s * s * (s - 1), bend = s * (3 * s - 2);
        var way = new double[36];
        for (var c = 0; c < 6; c++)
        {
            double fx = c == 0 ? 1 : 0, fy = c == 1 ? 1 : 0, fz = c == 2 ? 1 : 0, mx = c == 3 ? 1 : 0, my = c == 4 ? 1 : 0, mz = c == 5 ? 1 : 0, pull = fx * ex + fy * ey + fz * ez, twist = mx * ex + my * ey + mz * ez;
            way[c] = move * fx + (s - move) * pull * ex + turn * (my * ez - mz * ey);
            way[6 + c] = move * fy + (s - move) * pull * ey + turn * (mz * ex - mx * ez);
            way[12 + c] = move * fz + (s - move) * pull * ez + turn * (mx * ey - my * ex);
            way[18 + c] = bend * mx + (s - bend) * twist * ex + lean * (ey * fz - ez * fy);
            way[24 + c] = bend * my + (s - bend) * twist * ey + lean * (ez * fx - ex * fz);
            way[30 + c] = bend * mz + (s - bend) * twist * ez + lean * (ex * fy - ey * fx);
        }
        return way;
    }

    internal static double[] Times(double[] a, double[] b)
    {
        var c = new double[36];
        for (var i = 0; i < 6; i++) for (var j = 0; j < 6; j++) for (var k = 0; k < 6; k++) c[6 * i + j] += a[6 * i + k] * b[6 * k + j];
        return c;
    }

    /// <summary>
    /// Joints that give their forces to each other: how those of each arrive at the first, with all that comes round. What is at a joint is its own and what
    /// the others give it, so the first row of (1 - gives) inverted, by elimination. Null when it has no answer.
    /// </summary>
    internal static double[][]? Together(int joints, IReadOnlyList<(int From, int To, double[] Way)> gives)
    {
        // row x (1 - A) = the first joint's six unit rows, solved by its columns
        var n = 6 * joints; var m = new double[n, n + 6];
        for (var i = 0; i < n; i++) m[i, i] = 1;
        foreach (var (from, to, way) in gives) for (var r = 0; r < 6; r++) for (var c = 0; c < 6; c++) m[6 * from + c, 6 * to + r] -= way[6 * r + c];
        for (var i = 0; i < 6; i++) m[i, n + i] = 1;
        for (var p = 0; p < n; p++)
        {
            var best = p;
            for (var r = p + 1; r < n; r++) if (Math.Abs(m[r, p]) > Math.Abs(m[best, p])) best = r;
            if (Math.Abs(m[best, p]) < 1e-9) return null;
            if (best != p) for (var c = 0; c < n + 6; c++) (m[p, c], m[best, c]) = (m[best, c], m[p, c]);
            for (var r = 0; r < n; r++)
                if (r != p && m[r, p] / m[p, p] is var k && k != 0) for (var c = p; c < n + 6; c++) m[r, c] -= k * m[p, c];
        }
        return [.. Enumerable.Range(0, joints).Select(q => { var w = new double[36]; for (var r = 0; r < 6; r++) for (var c = 0; c < 6; c++) w[6 * r + c] = m[6 * q + c, n + r] / m[6 * q + c, 6 * q + c]; return w; })];
    }
}
