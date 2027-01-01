using CsiProMax.ProgramFiles;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// What SAP2000's element joint forces of a time history have besides what bends the elements: each element's own mass, pushed along with the
/// ground. Half of a frame's is at each of its ends and a shell's is shared as its weight is; the joints' own movement adds nothing (all of LMH, LMB and LMP
/// of RS8, SAP2000 26.3, 2027-01-01; Ahmed that day: "How 0 left and yet you are telling me still read in sap").
/// </summary>
internal sealed partial class SolvedResults
{
    private (double[][] Frames, double[][] Shells)? _own; private bool _ownRead;

    /// <summary>
    /// Each frame's and shell's own mass at its joints, in the files' units. Null when they are not all of the mass at the joints that only frames and
    /// shells hold: then the model's mass is from loads too, or some was added, and how much of it SAP2000 counts as the elements' is not known.
    /// </summary>
    private (double[][] Frames, double[][] Shells)? OwnMasses()
    {
        lock (_lock)
        {
            if (_ownRead) return _own;
            _ownRead = true;
            if (Massed is null || _masses is not { } all || _m.Frames.Any(f => f.Frame.Why is not null) || _m.Shells.Any(s => s.Why is not null)) return null;
            var shells = new SolvedShells(_m, _way.Ties, _way.Thick);
            var at = new double[_m.JointNames.Count];
            var frames = new double[_m.Frames.Count][]; var plates = new double[_m.Shells.Count][];
            for (var k = 0; k < frames.Length; k++)
            {
                var f = _m.Frames[k].Frame;
                double Side(int a) => _m.Xyz[3 * f.J + a] - _m.Xyz[3 * f.I + a];
                var s = _m.Sections[f.Section];
                var half = s.MassPerLength * (f.Modifiers?[6] ?? 1) * Math.Sqrt(Side(0) * Side(0) + Side(1) * Side(1) + Side(2) * Side(2)) / 2;
                frames[k] = [half * f.MassShare(s, 0), half * f.MassShare(s, 1)]; at[f.I] += frames[k][0]; at[f.J] += frames[k][1];
            }
            for (var k = 0; k < plates.Length; k++)
            {
                if (shells.Shares(k) is not { } share) return null;
                plates[k] = [.. share.Select(a => a * _m.ShellSections[_m.Shells[k].Section].MassPerArea * _m.Shells[k].Mass)];
                for (var i = 0; i < share.Length; i++) at[_m.Shells[k].Joints[i]] += plates[k][i];
            }
            var others = _m.Planes.SelectMany(p => p.Joints).Concat(_m.Solids.SelectMany(s => s.Joints)).Concat((_y.Links ?? []).SelectMany(l => new[] { l.I, l.J })).ToHashSet();
            var most = at.DefaultIfEmpty(0).Max();
            for (var j = 0; j < at.Length; j++) if (at[j] > 0 && !others.Contains(j) && Math.Abs(at[j] - all[6 * j]) > 1e-6 * most) return null;
            return _own = (frames, plates);
        }
    }

    private double[][]? _solidMass; private bool _solidRead;

    /// <summary>
    /// Each solid's own mass at its joints, in the files' units. Null when they are not all of the mass at the joints that only solids
    /// hold, as for the frames and shells.
    /// </summary>
    internal double[][]? SolidMasses()
    {
        lock (_lock)
        {
            if (_solidRead) return _solidMass;
            _solidRead = true;
            var work = new SolvedSolids(_m);
            if (Massed is null || _masses is not { } all || work.Why is not null) return null;
            var at = new double[_m.JointNames.Count];
            var made = new double[_m.Solids.Count][];
            for (var k = 0; k < made.Length; k++)
            {
                made[k] = [.. work.Volumes(k).Select(v => v * _m.Materials[_m.Solids[k].Material].Mass)];
                for (var c = 0; c < 8; c++) at[_m.Solids[k].Joints[c]] += made[k][c];
            }
            var others = _m.Frames.SelectMany(f => new[] { f.Frame.I, f.Frame.J }).Concat(_m.Shells.SelectMany(s => s.Joints)).Concat(_m.Planes.SelectMany(p => p.Joints)).Concat((_y.Links ?? []).SelectMany(l => new[] { l.I, l.J })).ToHashSet();
            var most = at.DefaultIfEmpty(0).Max();
            for (var j = 0; j < at.Length; j++) if (at[j] > 0 && !others.Contains(j) && Math.Abs(at[j] - all[6 * j]) > 1e-6 * most) return null;
            return _solidMass = made;
        }
    }

    /// <summary>What an element's joints have when the ground is accelerated one way by 1: three forces and three moments of 0 each, in the files' units.</summary>
    private static double[] PushOn(double[] mass, double[] way)
    {
        var o = new double[6 * mass.Length];
        for (var i = 0; i < mass.Length; i++) for (var k = 0; k < 3; k++) o[6 * i + k] = mass[i] * way[k];
        return o;
    }

    private bool HasOwnMass(string call) => _sap && call is FrameEnds or ShellCorners;

    /// <summary>
    /// What a history's loads put in the elements they are on, whose joints' movements do not show it (a beam's own bending between its ends): each load pattern
    /// with its factor of 1, and how much of it there is at every step (LMP and LMB of RS8, 2027-01-01).
    /// </summary>
    internal List<(double[] Factors, double[] Of)> LoadsOn(History h)
    {
        var made = new List<(double[], double[])>();
        foreach (var (name, of) in h.Loads ?? throw new IOException("how much of its loads is on at each step is not in the program's result files"))
        {
            var at = _m.Patterns.IndexOf(name);
            if (at < 0) throw new IOException($"load pattern {name} is not in the program's result files");
            var factors = new double[_m.Patterns.Count]; factors[at] = 1;
            made.Add((factors, of));
        }
        return made;
    }

    /// <summary>Whether what its loads put in the elements can be made, for a call.</summary>
    private bool LoadsKnown(string call, History h) => h.Loads is { } loads && MovesKnown(h) && loads.TrueForAll(l => _m.Patterns.IndexOf(l.Pattern) is >= 0 and var at && !(call == ShellCorners && _pressedPatterns.Contains(at)));

    private readonly Dictionary<int, double[][]?> _onSupports = [];

    /// <summary>
    /// What a load pattern puts straight on the supports, as their reactions show it: a loaded member whose end is held gives that end's share to the support without
    /// moving anything, so no mode has it (RS17, SAP2000 26.3, 2027-01-01: the reactions of a history with a load pattern were too small by it). Null when a member or joint
    /// at a support is not worked out, whose loads are not read.
    /// </summary>
    internal double[][]? OnSupports(int pattern)
    {
        lock (_onSupports) if (_onSupports.TryGetValue(pattern, out var had)) return had;
        bool[][]? held;
        lock (_lock) held = _y.HeldWays();
        var made = held is null ? null : OnSupports(_m, _y.Links, held, pattern, _way.Ties, _way.Thick);
        lock (_onSupports) return _onSupports[pattern] = made;
    }

    private static double[][]? OnSupports(SolvedMembers m, IReadOnlyList<SolvedMembers.Link>? links, bool[][] held, int pattern, bool ties, ThickPlate.Way thick)
    {
        var moves = m.JointLoads.Where(l => l.Moves is not null && l.Pattern == pattern).Select(l => l.Joint).ToHashSet();
        bool On(IEnumerable<SolvedMembers.Load> loads, params int[] joints) => loads.Any(l => l.Pattern == pattern) || joints.Any(moves.Contains);
        if (MovedBy(m, links, held, pattern) is not { } still) return null;
        bool AtSupport(params int[] joints) => joints.Any(j => j >= 0 && j < held.Length && held[j].Contains(true));
        var on = new double[m.JointNames.Count][];
        for (var j = 0; j < on.Length; j++) on[j] = new double[6];
        var factors = new double[m.Patterns.Count]; factors[pattern] = 1;
        var plain = new SolvedFrames(m); var shells = new SolvedShells(m, ties, thick); var solids = new SolvedSolids(m); var planes = new SolvedPlanes(m);
        void Put(int joint, ReadOnlySpan<double> f) { for (var k = 0; k < f.Length; k++) if (held[joint][k]) on[joint][k] += f[k]; }
        for (var f = 0; f < m.Frames.Count; f++)
        {
            var el = m.Frames[f].Frame; var o = new double[12];
            if (!AtSupport(el.I, el.J) || el.Why is null && !On(el.Loads, el.I, el.J)) continue;
            if (!plain.Work(f, still, factors, default, default, o)) return null;
            Put(el.I, o.AsSpan(0, 6)); Put(el.J, o.AsSpan(6, 6));
        }
        for (var s = 0; s < m.Shells.Count; s++)
        {
            var el = m.Shells[s]; var o = new double[Math.Max(24, 6 * el.Joints.Length)];
            if (el.Why is null && !On(el.Loads, el.Joints) || el.Joints.Length > 0 && !AtSupport(el.Joints)) continue;
            if (!shells.Joints(s, still, null, factors, o)) return null;
            for (var k = 0; k < el.Joints.Length; k++) Put(el.Joints[k], o.AsSpan(6 * k, 6));
        }
        for (var s = 0; s < m.Solids.Count; s++)
        {
            var el = m.Solids[s]; var o = new double[SolvedSolids.Values];
            if (el.Why is null && !On(el.Loads, el.Joints) || el.Joints.Length > 0 && !AtSupport(el.Joints)) continue;
            if (!solids.Work(s, still, factors, o)) return null;
            for (var k = 0; k < el.Joints.Length; k++) Put(el.Joints[k], o.AsSpan(k * SolvedSolids.PerJoint + 12, 3));
        }
        for (var p = 0; p < m.Planes.Count; p++)
        {
            var el = m.Planes[p]; var o = new double[4 * SolvedPlanes.PerJoint];
            if (el.Why is null && !On(el.Loads, el.Joints) || el.Joints.Length > 0 && !AtSupport(el.Joints)) continue;
            if (!planes.Work(p, still, factors, o.AsSpan(0, el.Joints.Length * SolvedPlanes.PerJoint))) return null;
            for (var k = 0; k < el.Joints.Length; k++) Put(el.Joints[k], o.AsSpan(k * SolvedPlanes.PerJoint + 4, 3));
        }
        foreach (var l in m.JointLoads)
        {
            if (l.Pattern >= 0 && l.Pattern != pattern || !AtSupport(l.Joint)) continue;
            if (l.Moves is not null) continue; // in what its members put on it
            if (l.Axis < 0) return null;
            if (held[l.Joint][l.Axis]) on[l.Joint][l.Axis] -= l.Value;
        }
        return on;
    }

    /// <summary>The same for a history: each of its load patterns with how much of it there is at every step; null when it is not known.</summary>
    private List<(double[][] Shape, double[] Of)>? OnSupports(History h) => OnSupports(h, _m, OnSupports);

    /// <summary>The same from a run's files alone, for its base reactions.</summary>
    internal static List<(double[][] Shape, double[] Of)>? OnSupports(RunResults y, History h, bool ties)
    {
        if (h.Loads is { Count: 0 }) return [];
        if (y.HeldWays() is not { } held) return null;
        var m = y.Members;
        if (ties) m.LeaveAway(safe: SolvedResults.Wrote(y.BasePath + ".LOG", "SAFE"));
        return OnSupports(h, m, p => OnSupports(m, y.Links, held, p, ties, ThickPlate.Ways[0]));
    }

    private static List<(double[][] Shape, double[] Of)>? OnSupports(History h, SolvedMembers m, Func<int, double[][]?> supports)
    {
        var made = new List<(double[][], double[])>();
        foreach (var (pattern, of) in h.Loads ?? [("", [])])
        {
            if (m.Patterns.IndexOf(pattern) is not (>= 0 and var at) || supports(at) is not { } on) return null;
            made.Add((on, of));
        }
        return made;
    }

    internal double[][] Still() => [.. Enumerable.Range(0, _m.JointNames.Count).Select(_ => new double[6])];

    /// <summary>
    /// The supports a load pattern moves, and every other joint still: a history's modes have none of that, and SAP2000 adds it as it is at every step, to the joints, to what it
    /// does to the members on them and to the reactions (HDS, HDR and HDU of RS26, 26.3, 2027-01-01). Null for a joint that is moved where nothing holds it, or that a link or
    /// another joint is tied to, which were not seen.
    /// </summary>
    private static double[][]? MovedBy(SolvedMembers m, IReadOnlyList<SolvedMembers.Link>? links, bool[][]? held, int pattern)
    {
        var u = Enumerable.Range(0, m.JointNames.Count).Select(_ => new double[6]).ToArray();
        foreach (var l in m.JointLoads)
        {
            if (l.Moves is not var (way, by) || l.Pattern != pattern || by == 0) continue;
            if (held is null || l.Joint < 0 || !held[l.Joint][way] || links?.Any(k => k.I == l.Joint || k.J == l.Joint) == true) return null;
            u[l.Joint][way] += by;
        }
        return u;
    }

    /// <summary>The same for some of each pattern; still where a history's supports are not known to move, which is asked first (<see cref="MovesKnown"/>).</summary>
    internal double[][] MovedBy(double[] factors)
    {
        var u = Still();
        for (var p = 0; p < factors.Length; p++)
            if (factors[p] != 0 && _m.JointLoads.Exists(l => l.Moves is not null && l.Pattern == p) && MovedBy(_m, _y.Links, Supports, p) is { } of)
                for (var j = 0; j < u.Length; j++) for (var k = 0; k < 6; k++) u[j][k] += factors[p] * of[j][k];
        return u;
    }

    private bool[][]? Supports { get { lock (_lock) return _held ??= _y.HeldWays(); } }
    private bool[][]? _held;

    /// <summary>Whether what moves supports in a history is known, where anything does.</summary>
    private bool MovesKnown(History h) => !_m.JointLoads.Exists(l => l.Moves is not null) || h.Loads is { } loads && loads.TrueForAll(l => MovedBy(_m, _y.Links, Supports, _m.Patterns.IndexOf(l.Pattern)) is not null);

    /// <summary>The supports that move in a history, one set a load pattern that has some, and how much of each there is at every step.</summary>
    private IEnumerable<(double[][] Shape, double[] Of, string Pattern)> Moving(History h) => _m.JointLoads.Exists(l => l.Moves is not null)
        ? LoadsOn(h).Zip(h.Loads!, (l, p) => (MovedBy(l.Factors), l.Of, p.Pattern)).Where(l => l.Item1.Any(j => j.Any(x => x != 0))) : [];

    /// <summary>What is in a call's rows of a history besides its modes, for some of its rows: its loads' own, and the masses pushed each way the ground moves; each with its amount at every step.</summary>
    private List<(double[][] Rows, double[] Of)> Besides(string call, History h, Layout l, int worked)
    {
        var made = new List<(double[][], double[])>();
        if (IsJoint(call)) return made;
        // (where its loads move a support, that is in the displacements it is made from: Made)
        foreach (var (pattern, of) in LoadsOn(h)) made.Add((Work(call, h.Modal.Name, h.Modal, 0, l, worked, worked, Still(), loads: pattern), of));
        if (!HasOwnMass(call)) return made;
        if (h.Ground is not { } ground || ground.Count > 0 && OwnMasses() is null) throw new IOException("the elements' own masses are not in the program's result files");
        foreach (var (way, of) in ground)
        {
            var v = Enumerable.Range(0, worked).Select(_ => new double[l.Elm.Length]).ToArray();
            foreach (var (at, from, count) in l.Parts)
            {
                var o = PushOn(call == FrameEnds ? _own!.Value.Frames[at] : _own!.Value.Shells[at], way);
                for (var i = 0; i < count; i++) for (var k = 0; k < worked; k++) v[k][from + i] = o[6 * i + k] * Scale(call, k);
            }
            OnOwnAxes(call, l, v);
            made.Add((v, of));
        }
        return made;
    }

    /// <summary>The same for some frames and then some shells, as <see cref="EndForces(string, int, IReadOnlyList{int}, IReadOnlyList{int}, bool)"/> gives their forces; what is no frame has none.</summary>
    private double[]?[] GroundOn(double[] way, IReadOnlyList<int> frames, IReadOnlyList<int> shells)
    {
        var own = OwnMasses() ?? throw new IOException("the elements' own masses are not in the program's result files");
        double[] Scaled(double[] o) { for (var k = 0; k < o.Length; k++) o[k] *= _force; return o; }
        return [.. frames.Select(f => f < own.Frames.Length ? Scaled(PushOn(own.Frames[f], way)) : new double[6]), .. shells.Select(s => Scaled([.. PushOn(own.Shells[s], way), .. new double[Math.Max(0, 24 - 6 * own.Shells[s].Length)]]))];
    }

    /// <summary>Whether a history's element joint forces can be made: always for the others, for SAP2000 when the ground's movement and the elements' masses are known.</summary>
    private bool OwnMassKnown(History h) => !_sap || h.Ground is { } ground && (ground.Count == 0 || OwnMasses() is not null);
}
