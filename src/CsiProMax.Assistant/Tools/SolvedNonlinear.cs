using CsiProMax.ProgramFiles;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// Every step of a nonlinear static case and of a direct time history (Ahmed 2026-12-31: every result in seconds, every case, step and
/// combination). The program keeps each step's displacements, reactions and the forces at the two ends of every frame; what is between a
/// frame's ends, and the shells, come from the step's displacements and its loads, as in a linear case.
///
/// None of it is taken on trust: at every step each frame's ends are held against the ones the program kept, and a case with a frame that
/// differs (one that yields, a member of tension only, a stage of construction) has no frame or shell forces here. Its tables of piers,
/// stories and cuts use the kept ends. The rows a run reads of such a case stay the program's own: these are the steps beside them.
/// </summary>
internal sealed partial class SolvedResults
{
    /// <summary>A nonlinear case's steps: the factor of each load pattern at each, whether the axial forces bend the members (P-delta), and whether every frame's ends are the kept ones.</summary>
    /// <remarks>From: the displacements and the frames' axial forces where P-delta begins. What bends a member is what its axial force grew by since, times all that it moved: a
    /// pushover with P-delta that goes on from a gravity case without it starts with no such part (every frame of RS1P and RS2U, 2027-01-01). Null where nothing was there yet.</remarks>
    private sealed record Nonlinear(RunCase Case, double[][] Factors, bool Geometric, bool Elastic, (double[][] Moved, double[] Axial)? From);

    /// <summary>The cases the model has with P-delta.</summary>
    private readonly HashSet<string> _bends = new(StringComparer.Ordinal);

    private readonly Dictionary<string, Nonlinear?> _nonlinear = new(StringComparer.Ordinal);

    /// <summary>How far a frame's end may be from the kept one, of the largest in the step: the kept ones are whole numbers of 8 bytes, so this is only what adding them up loses.</summary>
    private const double EndsMost = 2e-6;

    private Nonlinear? NonlinearOf(string loadCase)
    {
        lock (_lock)
        {
            if (_nonlinear.TryGetValue(loadCase, out var had)) return had;
            return _nonlinear[loadCase] = Make();
        }

        Nonlinear? Make()
        {
            if (_y.Case(loadCase) is not { HasResults: true, Code: 502 or 509 } c || !_y.HasFrameForces(c)) return null;
            if (c.Code == 509 && (_steps.GetValueOrDefault(loadCase) is not { } t || t.Steps != c.Steps || t.Loads.Any(l => l.Way is { Length: 0 }))) return null; // a history with load patterns of its own
            if (_y.StepFactors(c) is not { } factors) return null;
            var n = new Nonlinear(c, factors, _bends.Contains(loadCase), false, _bends.Contains(loadCase) ? Before(c) : null);
            return n with { Elastic = Enumerable.Range(0, c.Steps).All(s => Apart(n, s) <= EndsMost) };
        }

        (double[][], double[])? Before(RunCase c)
        {
            for (var k = 0; k < 20 && c.After.Length > 0 && _y.Case(c.After) is { HasResults: true } first; k++, c = first)
                if (!_bends.Contains(_cases.FirstOrDefault(x => _y.Case(x) == first) ?? "")) return _y.GetDisplacements(first, first.Steps - 1) is { } u && _y.GetFrameEndForces(first, first.Steps - 1) is { } ends ? (u, Axial(ends)) : null;
            return null;
        }
    }

    /// <summary>The largest difference of a frame's ends from the kept ones at a step, as a part of the largest of its kind.</summary>
    private double Apart(Nonlinear n, int step)
    {
        if (_y.GetFrameEndForces(n.Case, step) is not { } kept || _y.GetDisplacements(n.Case, step) is not { } u) return double.MaxValue;
        var frames = FramesOf(n, kept);
        var most = new double[6];
        foreach (var (i, j) in kept) for (var k = 0; k < 6; k++) most[k] = Math.Max(most[k], Math.Max(Math.Abs(i[k]), Math.Abs(j[k])));
        // a force that is nothing beside the others is what adding them up leaves
        double force = Math.Max(most[0], Math.Max(most[1], most[2])), moment = Math.Max(most[3], Math.Max(most[4], most[5]));
        for (var k = 0; k < 6; k++) most[k] = Math.Max(Math.Max(most[k], 1e-4 * (k < 3 ? force : moment)), 1e-12);
        var worst = 0.0;
        double[] axes = new double[9], ends = new double[2], rows = new double[12];
        for (var f = 0; f < _m.Frames.Count; f++)
        {
            ends[1] = SolvedFrames.Axes(_m, _m.Frames[f].Frame, axes);
            if (_m.Frames[f].Index >= kept.Length || !frames(f, u, n.Factors[step], ends, rows, default)) return double.MaxValue;
            var (i, j) = kept[_m.Frames[f].Index];
            for (var k = 0; k < 6; k++) worst = Math.Max(worst, Math.Max(Math.Abs(rows[k] - i[k]), Math.Abs(rows[6 + k] - j[k])) / most[k]);
        }
        return worst;
    }

    private static double[] Axial((double[] I, double[] J)[] ends) => [.. ends.Select(e => (e.I[0] + e.J[0]) / 2)];

    private delegate bool FrameWork(int at, double[][] u, double[] factors, ReadOnlySpan<double> stations, Span<double> rows, Span<double> joints);
    private delegate bool ShellWork(int at, double[][] u, double[] factors, Span<double> joints);

    /// <summary>The frames of a nonlinear case at a step, with what their kept axial forces grew by since P-delta began.</summary>
    private FrameWork FramesOf(Nonlinear n, (double[] I, double[] J)[] kept)
    {
        if (!n.Geometric) return new SolvedFrames(_m).Work;
        var axial = Axial(kept);
        if (n.From is { } before) for (var k = 0; k < axial.Length; k++) axial[k] -= before.Axial[k];
        return new SolvedFrames(_m, axial).Work;
    }

    /// <summary>
    /// The shells' forces on their joints, bent by the step's own forces in their plane. Unlike a frame's, those are taken whole, and what the ones where P-delta began
    /// made of what had moved by then is taken off (the piers of RS1P at 37 steps, all seven of their values; neither way alone gives all of them).
    /// </summary>
    private ShellWork ShellsOf(Nonlinear n, double[][] now)
    {
        var shells = new SolvedShells(_m, _way.Ties, _way.Thick);
        if (!n.Geometric) return (at, u, factors, rows) => shells.Joints(at, u, null, factors, rows);
        if (n.From is not { } before) return (at, u, factors, rows) => shells.Joints(at, u, now, factors, rows);
        var none = new double[_m.Patterns.Count];
        return (at, u, factors, rows) =>
        {
            Span<double> bent = stackalloc double[24], straight = stackalloc double[24];
            if (!shells.Joints(at, u, now, factors, rows) || !shells.Joints(at, before.Moved, before.Moved, none, bent) || !shells.Joints(at, before.Moved, null, none, straight)) return false;
            for (var k = 0; k < Math.Min(24, rows.Length); k++) rows[k] -= bent[k] - straight[k];
            return true;
        };
    }

    private (FrameWork Frames, ShellWork Shells) StateOf(Nonlinear n, int step)
    {
        lock (_lock) return (FramesOf(n, n.Geometric ? _y.GetFrameEndForces(n.Case, step)! : []), ShellsOf(n, _y.GetDisplacements(n.Case, step)!));
    }

    /// <summary>How many steps of a load case can be shown one by one for a call: of a load case of several, a time history, a nonlinear case. 0 for another.</summary>
    internal int StepsShown(string call, string loadCase)
    {
        if (!Shows(call)) return 0;
        if (StepsOfCase(loadCase) is > 0 and var n) return Has(call, loadCase) ? n : 0;
        if (_y.Case(loadCase) is not { HasResults: true, Code: 502 or 509 } c) return 0;
        if (IsJoint(call)) return c.Steps; // the program's own numbers, kept at every step
        // an element that is not worked out in a linear case is not in these either, and its steps are not read from the program
        lock (_lock) if (!_calls.ContainsKey(call)) return 0;
        return NonlinearOf(loadCase) is { Elastic: true } ? c.Steps : 0;
    }

    /// <summary>The steps of a nonlinear case in the tables that are summed from members' joint forces; 0 when it is not one that can be.</summary>
    internal int NonlinearSteps(string loadCase) => NonlinearOf(loadCase) is { } n ? n.Case.Steps : 0;

    /// <summary>The forces a nonlinear case's members put on their joints at a step, as <see cref="EndForces(string, int, IReadOnlyList{int}, IReadOnlyList{int})"/>: a frame that is not elastic has the ends the program kept.</summary>
    internal double[]?[] NonlinearForces(string loadCase, int step, IReadOnlyList<int> frames, IReadOnlyList<int> shells)
    {
        var n = NonlinearOf(loadCase) ?? throw new IOException($"{loadCase} could not be worked out from its steps");
        try
        {
            var u = Joints("JointDispl", n.Case, step);
            var made = EndForces(n.Case, u, n.Factors[step], frames, shells, StateOf(n, step));
            if (n.Elastic) return made;
            (double[] I, double[] J)[] kept;
            lock (_lock) kept = _y.GetFrameEndForces(n.Case, step) ?? throw new IOException($"{loadCase} is not whole in the program's result files");
            Span<double> r = stackalloc double[9];
            for (var f = 0; f < frames.Count; f++)
            {
                var (index, frame) = _m.Frames[frames[f]];
                SolvedFrames.Axes(_m, frame, r);
                made[f] = OnJoints(kept[index], r);
            }
            return made;
        }
        finally { lock (_lock) _y.Dispose(); }
    }

    /// <summary>A frame's forces at its two ends as the ones it takes from its joints, in the building's axes.</summary>
    private double[] OnJoints((double[] I, double[] J) ends, ReadOnlySpan<double> r)
    {
        var (i, j) = ends;
        double[] local = [-i[0], -i[1], -i[2], -i[3], i[4], -i[5], j[0], j[1], j[2], j[3], -j[4], j[5]], on = new double[12];
        for (var part = 0; part < 4; part++)
            for (var a = 0; a < 3; a++)
                on[3 * part + a] = (r[a] * local[3 * part] + r[3 + a] * local[3 * part + 1] + r[6 + a] * local[3 * part + 2]) * (part % 2 == 0 ? _force : _force * _length);
        return on;
    }
}
