namespace CsiProMax.Assistant.Tools;

/// <summary>
/// ETABS's ties between elements that don't share their joints (its automatic edge constraints): a joint that lies on a shell element's edge between its two
/// ends is tied to the two, so what other elements put on it goes into the element's own ends. Each tied joint has a beam of its own for it, from the one
/// end by the joint to the other, as thick as the shell and as wide as the shell reaches from the edge (its area over the edge's length, without its
/// modifiers); a joint on several edges, or on an edge of several shells, has one for each, and every beam of an edge counts where the edge is cut, whichever shell it is of (SQ4 of RS9B). Within 10 mm and a tenth of the edge from an end the joint is
/// fixed to that end instead. Where the load case starts from a P-delta case the beams lean too, each drawn out or pressed as far as the P-delta case moved
/// its joints.
///
/// What a beam puts on its ends comes from how far the joint is moved from where the ends alone would carry it, as ETABS finds it: where joints hold each
/// other in long rows (the large building's basement walls) the solution's own rounding grows when it is added up from the elements' forces instead.
///
/// Found on ETABS 23.2's own displacements of the large building (2027-01-01): with these beams 130 thousand joints are in balance, and 1,621 of 1,621
/// joints near an end move as if fixed to it. First seen in RS3, ES1 and ES2, whose every value it gives.
/// Used where many members are cut: piers, spandrels and stories (<see cref="EarlyMembers"/>) and section cuts (<see cref="EarlyCuts"/>).
/// </summary>
/// <param name="near">A millimetre, in the units shown.</param>
internal sealed class Ties(SolvedResults solved, double near)
{
    /// <summary>A part of what arrives at a place: an element's forces at one of its corners (a frame's number past the last frame is a joint's mass or a tie's beam, <see cref="SolvedResults.TieBeam"/>), and how they arrive, 6 x 6, or null for as they are.</summary>
    internal readonly record struct Part(bool Frame, int Element, int Corner, double[]? Way);

    /// <summary>A beam by its number among the frames, with the edge's ends: its corners are the first end, the joint it holds and the last end.</summary>
    private readonly record struct TiedBeam(int From, int To, int Number);

    private readonly double _unit = solved.LengthScale, _beside = near / 10, _fixed = 10 * near;
    private readonly Dictionary<int, (List<TiedBeam> Beams, int Fixed)?> _ties = [];
    private ILookup<(long, long, long), int>? _plan;
    private Dictionary<(long, long, long), List<(int From, int To, int Shell)>>? _edges;
    private ILookup<int, (bool Frame, int Element, int Corner)>? _meeting;

    private double X(int joint) => solved.Members.Xyz[3 * joint] * _unit;
    private double Y(int joint) => solved.Members.Xyz[3 * joint + 1] * _unit;
    private double Z(int joint) => solved.Members.Xyz[3 * joint + 2] * _unit;
    private double[] Arm(int from, int to) => [X(to) - X(from), Y(to) - Y(from), Z(to) - Z(from)];
    private long Cell(double v) => (long)Math.Floor(v / (1000 * near));
    private static double Size(double[] v) => Math.Sqrt(v.Sum(x => x * x));
    private static double[] Cross(double[] a, double[] b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];

    private IEnumerable<(long, long, long)> Cells(int from, int to)
    {
        (long, long) Range(double a, double b) => (Cell(Math.Min(a, b) - near), Cell(Math.Max(a, b) + near));
        var (x0, x1) = Range(X(from), X(to)); var (y0, y1) = Range(Y(from), Y(to)); var (z0, z1) = Range(Z(from), Z(to));
        for (var i = x0; i <= x1; i++) for (var k = y0; k <= y1; k++) for (var n = z0; n <= z1; n++) yield return (i, k, n);
    }

    /// <summary>How far along an edge a joint lies on it, or null where it does not.</summary>
    private double? Along(int from, int to, int joint)
    {
        double[] d = Arm(from, to), p = Arm(from, joint);
        double length = Size(d), t = (p[0] * d[0] + p[1] * d[1] + p[2] * d[2]) / length;
        return t > _beside && t < length - _beside && p[0] * p[0] + p[1] * p[1] + p[2] * p[2] - t * t <= _beside * _beside ? t : null;
    }

    /// <summary>The joints on the edge between two.</summary>
    internal IEnumerable<int> Held(int from, int to)
    {
        _plan ??= Enumerable.Range(0, solved.Members.Xyz.Length / 3).ToLookup(j => (Cell(X(j)), Cell(Y(j)), Cell(Z(j))));
        return Cells(from, to).SelectMany(c => _plan[c]).Where(j => j != from && j != to && Along(from, to, j) is not null);
    }

    /// <summary>The two corners next to one of a shell element.</summary>
    internal int[] Beside(int shell, int corner) { var js = solved.Members.Shells[shell].Joints; return [js[(corner + 1) % js.Length], js[(corner + js.Length - 1) % js.Length]]; }

    /// <summary>Every element's end at each joint.</summary>
    internal ILookup<int, (bool Frame, int Element, int Corner)> Meeting => _meeting ??= Enumerable.Range(0, solved.Members.Frames.Count).SelectMany(k => new[] { (J: solved.Members.Frames[k].Frame.I, Of: (true, k, 0)), (J: solved.Members.Frames[k].Frame.J, Of: (true, k, 1)) })
        .Concat(Enumerable.Range(0, solved.Members.Shells.Count).SelectMany(k => solved.Members.Shells[k].Joints.Select((j, c) => (J: j, Of: (false, k, c))))).ToLookup(x => x.J, x => x.Of);

    /// <summary>
    /// What a joint on the edge between <paramref name="from"/> and <paramref name="to"/> puts on <paramref name="to"/>: what its beams put there, or all that is at it when it is
    /// fixed to that end. Nothing when it is fixed to the other. Null when it can't be told.
    /// </summary>
    internal List<Part>? Arriving(int on, int from, int to)
    {
        if (Of(on) is not { } tie) return null;
        var parts = tie.Beams.Where(b => b.From == from && b.To == to || b.From == to && b.To == from).Select(b => new Part(true, b.Number, b.To == to ? 2 : 0, null)).ToList();
        return tie.Fixed == to ? At(on, Moved(Arm(to, on)), []) is { } all ? [.. parts, .. all] : null : parts;
    }

    /// <summary>What the beams between two ends put on the joint itself, which takes what is at it off; null when it is fixed to one of them, or it can't be told.</summary>
    internal List<Part>? Leaving(int on, int from, int to) =>
        Of(on) is not { } tie || tie.Fixed == from || tie.Fixed == to ? null : [.. tie.Beams.Where(b => b.From == from && b.To == to || b.From == to && b.To == from).Select(b => new Part(true, b.Number, 1, null))];

    /// <summary>The end a joint is fixed to; -1 for none.</summary>
    internal int FixedTo(int on) => Of(on)?.Fixed ?? -1;

    /// <summary>All that is at a joint: the elements there, its own mass, its own beams, those that end at it, and the joints fixed to it with all that is at them.</summary>
    private List<Part>? At(int joint, double[] way, HashSet<int> done)
    {
        if (!done.Add(joint)) return null; // fixed to each other in a round: not seen
        var parts = Meeting[joint].Select(m => new Part(m.Frame, m.Element, m.Corner, way)).ToList();
        if (solved.Massed?[joint] != false) parts.Add(new(true, solved.Members.Frames.Count + joint, 0, way));
        foreach (var b in Of(joint)!.Value.Beams) parts.Add(new(true, b.Number, 1, way));
        foreach (var next in Meeting[joint].Where(m => !m.Frame).SelectMany(m => Beside(m.Element, m.Corner)).Distinct())
            foreach (var q in Held(next, joint))
            {
                if (Of(q) is not { } tie) return null;
                foreach (var b in tie.Beams.Where(b => b.From == next && b.To == joint || b.From == joint && b.To == next)) parts.Add(new(true, b.Number, b.To == joint ? 2 : 0, way));
                if (tie.Fixed == joint && !done.Contains(q)) { if (At(q, Times(way, Moved(Arm(joint, q))), done) is not { } all) return null; parts.AddRange(all); }
            }
        return parts;
    }

    /// <summary>How forces arrive at a place when they stand off from it by an arm.</summary>
    private static double[] Moved(double[] arm) => [1, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, -arm[2], arm[1], 1, 0, 0, arm[2], 0, -arm[0], 0, 1, 0, -arm[1], arm[0], 0, 0, 0, 1];

    /// <summary>What holds a joint: its beams, and the end it is fixed to (-1 for none).</summary>
    private (List<TiedBeam> Beams, int Fixed)? Of(int joint)
    {
        if (_ties.TryGetValue(joint, out var had)) return had;
        if (_edges is null)
        {
            _edges = [];
            for (var k = 0; k < solved.Members.Shells.Count; k++)
            {
                var js = solved.Members.Shells[k].Joints;
                for (var c = 0; c < js.Length; c++)
                {
                    var (a, b) = (Math.Min(js[c], js[(c + 1) % js.Length]), Math.Max(js[c], js[(c + 1) % js.Length]));
                    foreach (var cell in Cells(a, b)) (_edges.TryGetValue(cell, out var list) ? list : _edges[cell] = []).Add((a, b, k));
                }
            }
        }
        var beams = new List<TiedBeam>(); var end = -1;
        foreach (var (a, b, k) in _edges.GetValueOrDefault((Cell(X(joint)), Cell(Y(joint)), Cell(Z(joint)))) ?? [])
        {
            if (a == joint || b == joint || Along(a, b, joint) is not { } t) continue;
            var length = Size(Arm(a, b));
            bool Close(double at) => at < _fixed && at < 0.1 * length;
            if (Close(t) || Close(length - t)) { if (end < 0) end = Close(t) ? a : b; continue; } // of two such ends the first: they are a few millimetres apart
            var shell = solved.Members.Shells[k]; var section = solved.Members.ShellSections[shell.Section]; var js = shell.Joints;
            double[] across = [0, 0, 0];
            for (var c = 1; c + 1 < js.Length; c++) { var part = Cross(Arm(js[0], js[c]), Arm(js[0], js[c + 1])); for (var i = 0; i < 3; i++) across[i] += part[i] / 2; }
            double wide = Size(across) / length / _unit, thick = section.BendingThickness, e = solved.Members.Materials[section.Material].E;
            if (wide <= 0 || thick <= 0 || e <= 0) return _ties[joint] = null;
            double[] first = [.. Arm(a, joint).Select(v => v / _unit)], last = [.. Arm(joint, b).Select(v => v / _unit)];
            double[] whole = [.. first.Zip(last, (x, y) => x + y)];
            beams.Add(new(a, b, solved.TieBeam([a, joint, b], start =>
            {
                double Drawn(int from, int to, double[] d) => start is null ? 0 : Enumerable.Range(0, 3).Sum(i => (start[to][i] - start[from][i]) * d[i]) / (Size(d) * Size(d));
                return Pulls(first, last, across, e, thick, wide, (Drawn(a, joint, first), Drawn(joint, b, last), Drawn(a, b, whole)));
            })));
        }
        return _ties[joint] = (beams, end);
    }

    /// <summary>
    /// What a tie's beam puts on its first end, the joint and its last end (18 rows), from how the three are moved (18 columns: first end, joint, last end), in the
    /// building's axes: the beam from end to joint to end, less one straight from end to end, so the ends are not held to each other by it. A joint a tenth of a millimetre
    /// beside the edge bends the beam, which counts: the large building's 127 thousand joints are then in balance to 0.001 kN but for 85, and those to 0.016.
    /// </summary>
    /// <param name="first">From the first end to the joint.</param>
    /// <param name="last">From the joint to the last end.</param>
    /// <param name="across">Square to the shell.</param>
    /// <param name="drawn">How far the P-delta case drew the first part, the last part and the whole edge out, each for its length.</param>
    internal static double[,] Pulls(double[] first, double[] last, double[] across, double e, double thick, double wide, (double First, double Last, double Whole) drawn = default)
    {
        var pulls = new double[18, 18];
        void Put(double[] d, double strain, int from, int to, int sign)
        {
            var k = Beam(d, across, e, thick, wide, strain);
            int At(int i) => i < 6 ? from + i : to + i - 6;
            for (var r = 0; r < 12; r++) for (var c = 0; c < 12; c++) pulls[At(r), At(c)] += sign * k[r, c];
        }
        Put(first, drawn.First, 0, 6, 1); Put(last, drawn.Last, 6, 12, 1);
        Put([.. first.Zip(last, (a, b) => a + b)], drawn.Whole, 0, 12, -1);
        return pulls;
    }

    /// <summary>The stiffness of a straight beam in the building's axes, 12 x 12: thick square to the shell and wide in it, with what its pull in the P-delta case does.</summary>
    private static double[,] Beam(double[] d, double[] across, double e, double thick, double wide, double drawn)
    {
        var l = Size(d); double[] x = [.. d.Select(v => v / l)];
        var lean = across[0] * x[0] + across[1] * x[1] + across[2] * x[2];
        double[] y = [.. across.Select((v, i) => v - lean * x[i])]; var size = Size(y); y = [.. y.Select(v => v / size)]; var z = Cross(x, y);
        double area = e * thick * wide, pull = area * drawn;
        var k = new double[12, 12]; double[][] axes = [x, y, z];
        void Add(int a, int b, double v) { k[a, b] += v; if (a != b) k[b, a] += v; }
        void Pull(int at, double v) { Add(at, at, v); Add(at + 6, at + 6, v); Add(at, at + 6, -v); }
        Pull(0, area / l);
        Pull(3, 50 * e * 0.333 * wide * thick * thick * thick / l); // about the edge ETABS makes it this stiff: 16.65 to six figures in 5,221 ties, each shell with Poisson's ratio 0.2
        // across the shell it turns about z, and in the shell about -y
        foreach (var (move, turn, sign, ei) in new[] { (1, 5, 1, area * thick * thick / 12), (2, 4, -1, area * wide * wide / 12) })
        {
            double a = 12 * ei / (l * l * l) + 1.2 * pull / l, b = sign * (6 * ei / (l * l) + pull / 10), c = 4 * ei / l + 2 * pull * l / 15, f = 2 * ei / l - pull * l / 30;
            Pull(move, a); Add(move, turn, b); Add(move, turn + 6, b); Add(move + 6, turn, -b); Add(move + 6, turn + 6, -b);
            Add(turn, turn, c); Add(turn + 6, turn + 6, c); Add(turn, turn + 6, f);
        }
        var g = new double[12, 12];
        for (var r = 0; r < 12; r++) for (var c = 0; c < 12; c++) for (var i = 0; i < 3; i++) for (var n = 0; n < 3; n++) g[r, c] += axes[i][r % 3] * k[r / 3 * 3 + i, c / 3 * 3 + n] * axes[n][c % 3];
        return g;
    }

    private static double[] Times(double[] a, double[] b)
    {
        var c = new double[36];
        for (var i = 0; i < 6; i++) for (var j = 0; j < 6; j++) for (var k = 0; k < 6; k++) c[6 * i + j] += a[6 * i + k] * b[6 * k + j];
        return c;
    }
}
