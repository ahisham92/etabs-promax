using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.ProgramFiles;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// Every step of a nonlinear static case and of a direct time history (Ahmed 2026-12-31: every result in seconds, every case, step and
/// combination). The program keeps each step's displacements, reactions and the forces at the two ends of every frame; what is between a
/// frame's ends, and the shells, come from the step's displacements and its loads, as in a linear case.
///
/// None of it is taken on trust: at every step each frame's ends are held against the ones the program kept. A frame that differs (beside a
/// hinge, a member of tension only) has the kept ones, which is what the program lists there, and no stations between them; a case of which
/// most frames differ (a stage of construction, large displacements) has no frame or shell forces here. Its tables of piers, stories and cuts use the kept ends. The rows a run reads of such a case stay the program's own: these are the steps beside them.
/// </summary>
internal sealed partial class SolvedResults
{
    /// <summary>A nonlinear case's steps: the factor of each load pattern at each, whether the axial forces bend the members (P-delta), and whether every frame's ends are the kept ones.</summary>
    /// <remarks>From: the displacements and the frames' axial forces where P-delta begins. What bends a member is what its axial force grew by since, times all that it moved: a
    /// pushover with P-delta that goes on from a gravity case without it starts with no such part (every frame of RS1P and RS2U, 2027-01-01). Null where nothing was there yet.</remarks>
    private sealed record Nonlinear(RunCase Case, double[][] Factors, bool Geometric, (double[][] Moved, double[] Axial, double[]? Factors)? From)
    {
        /// <summary>The frames whose ends are not the kept ones at some step, by their place in the model's list.</summary>
        public HashSet<int> Differ { get; init; } = [];
        /// <summary>The elements without all their rows, left out of the steps shown.</summary>
        public System.Collections.Concurrent.ConcurrentDictionary<string, bool> Left { get; } = new(StringComparer.Ordinal);
    }

    /// <summary>The cases the model has with P-delta.</summary>
    private readonly HashSet<string> _bends = new(StringComparer.Ordinal);
    /// <summary>Whether <see cref="_bends"/> was told at all: a case it does not name is without P-delta only then.</summary>
    private bool _bendsKnown;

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
            if (_y.Case(loadCase) is not { HasResults: true, Code: 502 or 509 } c || (_m.Frames.Count == 0 ? _bends.Contains(loadCase + Far) : !_y.HasFrameForces(c))) return null;
            if (c.Code == 509 && (_steps.GetValueOrDefault(loadCase) is not { } t || t.Steps != c.Steps || t.Loads.Any(l => l.Way is { Length: 0 }))) return null; // a history with load patterns of its own
            if (_y.StepFactors(c) is not { } factors) return null;
            var n = new Nonlinear(c, factors, _bends.Contains(loadCase), _bends.Contains(loadCase) ? Before(c) : null);
            for (var s = 0; s < c.Steps; s++) Apart(n, s);
            return n;
        }

        (double[][], double[], double[]?)? Before(RunCase c)
        {
            for (var k = 0; k < 20 && c.After.Length > 0 && _y.Case(c.After) is { HasResults: true } first; k++, c = first)
                if (!_bends.Contains(_cases.FirstOrDefault(x => _y.Case(x) == first) ?? "")) return _y.GetDisplacements(first, first.Steps - 1) is { } u && (_m.Frames.Count == 0 ? [] : _y.GetFrameEndForces(first, first.Steps - 1)) is { } ends && (_y.StepFactors(first) is { } on ? on[first.Steps - 1] : null) is var given ? (u, SolvedFrames.Pulls(_m, ends, given), given) : null;
            return null;
        }
    }

    /// <summary>Finds the frames whose ends are not the kept ones at a step; every one when the files do not have it whole.</summary>
    private void Apart(Nonlinear n, int step)
    {
        if (_y.GetFrameEndForces(n.Case, step) is not { } kept || _y.GetDisplacements(n.Case, step) is not { } u) { n.Differ.UnionWith(Enumerable.Range(0, _m.Frames.Count)); return; }
        var frames = FramesOf(n, kept, n.Factors[step]);
        // what they put on their joints is held against it: over a rigid end the shear in a frame with P-delta is not the one at its joint (RS17, 2027-01-01)
        var on = new double[]?[_m.Frames.Count];
        Span<double> r = stackalloc double[9];
        for (var f = 0; f < on.Length; f++)
            if (_m.Frames[f].Frame.Why is null && _m.Frames[f].Index < kept.Length) { SolvedFrames.Axes(_m, _m.Frames[f].Frame, r); on[f] = OnJoints(kept[_m.Frames[f].Index], r, _m.Frames[f].Frame.Away); }
        double force = 0, moment = 0;
        foreach (var o in on) if (o is not null) for (var k = 0; k < 12; k++) if (k % 6 < 3) force = Math.Max(force, Math.Abs(o[k])); else moment = Math.Max(moment, Math.Abs(o[k]));
        var most = new double[6];
        foreach (var o in on) if (o is not null) for (var k = 0; k < 12; k++) most[k % 6] = Math.Max(most[k % 6], Math.Abs(o[k]));
        // a force that is nothing beside the others is what adding them up leaves
        for (var k = 0; k < 6; k++) most[k] = Math.Max(Math.Max(most[k], 1e-4 * (k < 3 ? force : moment)), 1e-12);
        var rows = new double[12];
        for (var f = 0; f < _m.Frames.Count; f++)
        {
            if (n.Differ.Contains(f)) continue;
            if (on[f] is not { } its || !frames(f, u, n.Factors[step], default, default, rows)) { n.Differ.Add(f); continue; }
            for (var k = 0; k < 12; k++) if (!(Math.Abs(rows[k] - its[k]) <= EndsMost * most[k % 6])) { n.Differ.Add(f); break; }
        }
    }

    /// <summary>Whether a frame has a target force, whose axial force is then the kept one.</summary>
    private bool Drawn => _drawn ??= _m.Frames.Exists(f => Array.Exists(f.Frame.Loads, l => l.Kind == SolvedMembers.LoadKind.Target));
    private bool? _drawn;

    private delegate bool FrameWork(int at, double[][] u, double[] factors, ReadOnlySpan<double> stations, Span<double> rows, Span<double> joints);
    private delegate bool ShellWork(int at, double[][] u, double[] factors, Span<double> joints);

    /// <summary>The frames of a nonlinear case at a step, with what their kept axial forces grew by since P-delta began.</summary>
    private FrameWork FramesOf(Nonlinear n, (double[] I, double[] J)[] kept, double[] factors)
    {
        if (!n.Geometric) return new SolvedFrames(_m) { Nonlinear = true, Kept = kept }.Work;
        var axial = SolvedFrames.Pulls(_m, kept, factors);
        if (n.From is { } before) for (var k = 0; k < axial.Length; k++) axial[k] -= before.Axial[k];
        return new SolvedFrames(_m, axial) { Nonlinear = true, Kept = kept }.Work;
    }

    /// <summary>
    /// The shells' forces on their joints, bent by the step's own forces in their plane. Unlike a frame's, those are taken whole, and what the ones where P-delta began
    /// made of what had moved by then is taken off (the piers of RS1P at 37 steps, all seven of their values; neither way alone gives all of them).
    /// </summary>
    private ShellWork ShellsOf(Nonlinear n, double[][] now, double[] on)
    {
        var shells = new SolvedShells(_m, _way.Ties, _way.Thick) { Nonlinear = true };
        if (!n.Geometric) return (at, u, factors, rows) => shells.Joints(at, u, null, factors, rows);
        if (n.From is not { } before) return (at, u, factors, rows) => shells.Joints(at, u, now, factors, rows, on);
        var none = new double[_m.Patterns.Count];
        return (at, u, factors, rows) =>
        {
            Span<double> bent = stackalloc double[24], straight = stackalloc double[24];
            if (!shells.Joints(at, u, now, factors, rows, on) || !shells.Joints(at, before.Moved, before.Moved, none, bent, before.Factors) || !shells.Joints(at, before.Moved, null, none, straight)) return false;
            for (var k = 0; k < Math.Min(24, rows.Length); k++) rows[k] -= bent[k] - straight[k];
            return true;
        };
    }

    private (FrameWork Frames, ShellWork Shells) StateOf(Nonlinear n, int step)
    {
        lock (_lock) return (FramesOf(n, _m.Frames.Count > 0 && (n.Geometric || Drawn) ? _y.GetFrameEndForces(n.Case, step)! : [], n.Factors[step]), ShellsOf(n, _y.GetDisplacements(n.Case, step)!, n.Factors[step]));
    }

    /// <summary>A step of a nonlinear case for the solids and planes, and whether their stresses pull them sideways there (P-delta).</summary>
    internal sealed record NonlinearState(double[][] U, double[] Factors, bool Bent);

    /// <summary>
    /// Each step of a nonlinear case, for the solids and planes (SAP2000 26.3: RS14's five cases, two of them with P-delta, 2027-01-01). With <paramref name="only"/> the one
    /// step. Null when it is no such case, when it is not known which rows the program's tables have of it, or when its frames say that it is one that is not worked out. A model
    /// without frames can't say so: only its cases with large displacements are left to the program (RS24, SAP2000 26.3, 2027-01-01).
    /// </summary>
    internal List<NonlinearState>? NonlinearStates(string loadCase, int only = 0)
    {
        if (_y.Case(loadCase) is not { HasResults: true, Code: 502 or 509 } c || NonlinearOf(loadCase) is not { } n || !MostAre(n)) return null;
        // without a step: the last one, or all of them for the largest and smallest, as the model's tables show such a case
        var rows = RowsOfNonlinear(c);
        if (only == 0 && rows is not (1 or 3) || only > c.Steps) return null;
        if (only == 0 && rows == 3) only = c.Steps;
        // where a case with P-delta goes on from one without it, its start is as that one ended: without the pull (RS14's NQ)
        var late = n.Geometric && Late(c);
        try { return [.. Enumerable.Range(only > 0 ? only - 1 : 0, only > 0 ? 1 : c.Steps).Select(s => new NonlinearState(Joints("JointDispl", c, s), n.Factors[s], n.Geometric && !(late && s == 0)))]; }
        finally { lock (_lock) _y.Dispose(); }
    }

    /// <summary>Whether a nonlinear case goes on from one without P-delta.</summary>
    private bool Late(RunCase c) => _y.Case(c.After) is { } first && !_bends.Contains(_cases.FirstOrDefault(x => _y.Case(x) == first) ?? "");

    /// <summary>
    /// How the joints stand, and how much of each load pattern there is, at the end of the nonlinear case with P-delta that a linear case or modes start from (also
    /// those of a time history or a spectrum); null for another. What that case's stresses pull sideways with is in the joint forces of solids and planes.
    /// </summary>
    internal (double[][] Moved, double[] Factors)? LeansFrom(string loadCase)
    {
        var c = HistoryOf(loadCase)?.Modal ?? Parts(loadCase)?.Modal ?? _y.Case(loadCase);
        return c is { Code: not (502 or 509), From.Length: > 0 } && StartOf(c) is { Start: { } u } start ? (u, start.On ?? new double[_m.Patterns.Count]) : null;
    }

    /// <summary>How many steps of a load case can be shown one by one for a call: of a load case of several, a time history, a nonlinear case. 0 for another.</summary>
    internal int StepsShown(string call, string loadCase)
    {
        if (!Shows(call)) return 0;
        if (StepsOfCase(loadCase) is > 0 and var n) return Has(call, loadCase) ? n : 0;
        if (_y.Case(loadCase) is not { HasResults: true, Code: 502 or 509 } c) return 0;
        // the program's own numbers, kept at every step; but with P-delta a support under an area spring gives a sideways part too, which was found for SAP2000 (Joints) and has not been held against another program's own
        if (IsJoint(call)) return IsReaction(call) && !_sap && _bends.Contains(loadCase) && (_grounds ??= Grounds()).Count > 0 ? 0 : c.Steps;
        // an element that is not worked out in a linear case is not in these either, and its steps are not read from the program
        lock (_lock) if (!_calls.ContainsKey(call)) return 0;
        if (IsShell(call) && Cracked(loadCase)) return 0; // SAFE's own: a cracked slab is softer than its section says
        if (NonlinearOf(loadCase) is not { } n1) return 0;
        return MostAre(n1) ? c.Steps : 0;
    }

    /// <summary>Whether most of a nonlinear case's frames are as the program kept them, of those that could be held against it at all: a frame with a hinge inside (SAP2000's way) is not worked out.</summary>
    private bool MostAre(Nonlinear n)
    {
        if (_m.Frames.Count == 0) return true;
        var known = Enumerable.Range(0, _m.Frames.Count).Where(f => _m.Frames[f].Frame is { Why: null, Hinged: false }).ToList();
        return known.Count > 0 && 2 * known.Count(n.Differ.Contains) < known.Count;
    }

    /// <summary>
    /// Whether the largest and smallest of every row of a nonlinear case can be taken from its steps (Ahmed 2027-01-01: nothing that is shown is left to be
    /// read from the program): every step is shown, and no frame is without stations.
    /// </summary>
    private bool HasEverySteps(string call, string loadCase)
    {
        if (_y.Case(loadCase) is not { } c || RowsOfNonlinear(c) is not (1 or 3)) return false;
        if (IsJoint(call)) return !IsReaction(call) || _sap && LeansAsKnown(loadCase) || !_bends.Contains(loadCase) || (_grounds ??= Grounds()).Count == 0;
        if (NonlinearOf(loadCase) is not { } n || !MostAre(n)) return false;
        if (call != "FrameForce" || n.Differ.Count == 0) return true;
        // those that the kept ends don't give every station of are found in the last step, whose loads are all there
        try { Work(call, loadCase, c, c.Steps - 1, LayoutOf(call), Fields[call].Worked, Fields[call].Names.Length, kept: n); } catch (IOException) { return false; }
        return n.Left.IsEmpty;
    }

    private (int Static, int Direct) _nonlinearRows;

    /// <summary>
    /// What the program gives of a nonlinear case, as its model is set: 1 the largest and smallest of its steps, 2 every step, 3 the last; 0 while it is not known.
    /// SAP2000 26.3 had 3 for our model RS2U and 1 for RS11 (2027-01-01), so it is asked and never taken for granted.
    /// </summary>
    internal int RowsOfNonlinear(RunCase c) => c.Code == 509 ? _nonlinearRows.Direct : _nonlinearRows.Static;

    internal int RowsOfNonlinear(string loadCase) => _y.Case(loadCase) is { Code: 502 or 509 } c ? RowsOfNonlinear(c) : 0;

    internal void GiveNonlinearRows(int ofStatic, int ofDirect) => _nonlinearRows = (ofStatic, ofDirect);

    private void AskNonlinear(ICsiLink link)
    {
        if (!_cases.Any(c => _y.Case(c) is { HasResults: true, Code: 502 or 509 })) return;
        _nonlinearRows = RowsAsked(link);
    }

    /// <summary>Which rows the model's tables have of its nonlinear static cases and direct time histories: 1 the largest and smallest, 2 every step, 3 the last step; 0 when it does not say.</summary>
    internal static (int Static, int Direct) RowsAsked(ICsiLink link)
    {
        int Ask(string call) { try { return CsiTools.Try(link, "read how a nonlinear case's results are given", call) is { } got && (got["values"] as JsonObject)?.Select(v => ApiCall.Number(v.Value)).FirstOrDefault(double.IsFinite) is >= 1 and <= 3 and var v ? (int)v : 0; } catch (Exception ex) when (ex is InvalidOperationException or System.Reflection.TargetInvocationException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { return 0; } }
        return (Ask("Results.Setup.GetOptionNLStatic"), Ask("Results.Setup.GetOptionDirectHist"));
    }

    /// <summary>The frames left out of a nonlinear case's steps (<see cref="OfEnds"/>); null for any other.</summary>
    private ICollection<string>? NonlinearAt(string call, string loadCase) => call == "FrameForce" && _y.Case(loadCase)?.Code is 502 or 509 ? NonlinearOf(loadCase)?.Left.Keys : null;

    /// <summary>The steps of a nonlinear case in the tables that are summed from members' joint forces; 0 when it is not one that can be.</summary>
    internal int NonlinearSteps(string loadCase) => NonlinearOf(loadCase) is { } n ? n.Case.Steps : 0;

    /// <summary>The forces a nonlinear case's members put on their joints at a step, as <see cref="EndForces(string, int, IReadOnlyList{int}, IReadOnlyList{int})"/>: a frame that is not elastic has the ends the program kept.</summary>
    internal double[]?[] NonlinearForces(string loadCase, int step, IReadOnlyList<int> frames, IReadOnlyList<int> shells, bool inside = false)
    {
        var n = NonlinearOf(loadCase) ?? throw new IOException($"{loadCase} could not be worked out from its steps");
        try
        {
            var u = Joints("JointDispl", n.Case, step);
            if (inside) return ShellForces(u, n.Factors[step], shells);
            Func<List<double[]>>? leant = null;
            if (n.Geometric) leant = () => { double[][] now; lock (_lock) now = _y.GetDisplacements(n.Case, step)!; return Leaning(u, now, n.From?.Moved); };
            var made = EndForces(n.Case, u, n.Factors[step], frames, shells, StateOf(n, step), leant: leant);
            if (n.Differ.Count == 0) return made;
            (double[] I, double[] J)[] kept;
            lock (_lock) kept = _y.GetFrameEndForces(n.Case, step) ?? throw new IOException($"{loadCase} is not whole in the program's result files");
            Span<double> r = stackalloc double[9];
            for (var f = 0; f < frames.Count; f++)
            {
                if (!n.Differ.Contains(frames[f])) continue;
                var (index, frame) = _m.Frames[frames[f]];
                SolvedFrames.Axes(_m, frame, r);
                var on = OnJoints(kept[index], r, frame.Away);
                for (var k = 0; k < 12; k++) on[k] *= k % 6 < 3 ? _force : _force * _length;
                made[f] = on;
            }
            return made;
        }
        finally { lock (_lock) _y.Dispose(); }
    }

    /// <summary>A frame's forces at its two ends as the ones it takes from its joints, in the building's axes.</summary>
    private static double[] OnJoints((double[] I, double[] J) ends, ReadOnlySpan<double> r, double[]? away)
    {
        var (i, j) = ends;
        double[] local = [-i[0], -i[1], -i[2], -i[3], i[4], -i[5], j[0], j[1], j[2], j[3], -j[4], j[5]], on = new double[12];
        for (var part = 0; part < 4; part++)
            for (var a = 0; a < 3; a++)
                on[3 * part + a] = r[a] * local[3 * part] + r[3 + a] * local[3 * part + 1] + r[6 + a] * local[3 * part + 2];
        if (away is not null) { SolvedMembers.OnJoint(on.AsSpan(0, 6), away.AsSpan(0, 3)); SolvedMembers.OnJoint(on.AsSpan(6, 6), away.AsSpan(3, 3)); }
        return on;
    }

    /// <summary>A frame that differs, from what the program kept of its ends. False when it lists more stations than those: then the element is left out.</summary>
    private bool OfEnds(Nonlinear n, (double[] I, double[] J) ends, int at, ReadOnlySpan<double> stations, Span<double> rows, bool joints)
    {
        Span<double> r = stackalloc double[9];
        var l = SolvedFrames.Axes(_m, _m.Frames[at].Frame, r);
        if (joints) { OnJoints(ends, r, _m.Frames[at].Frame.Away).CopyTo(rows); return true; }
        if (stations.Length != 2 || Math.Abs(stations[0]) > 1e-6 * l || Math.Abs(stations[1] - l) > 1e-6 * l) { n.Left[_m.Frames[at].Frame.Name] = true; return false; }
        ends.I.CopyTo(rows); ends.J.CopyTo(rows[6..]);
        return true;
    }
}
