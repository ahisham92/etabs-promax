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
                frames[k] = [half, half]; at[f.I] += half; at[f.J] += half;
            }
            for (var k = 0; k < plates.Length; k++)
            {
                if (shells.Shares(k) is not { } share) return null;
                plates[k] = [.. share.Select(a => a * _m.ShellSections[_m.Shells[k].Section].MassPerArea)];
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
    private bool LoadsKnown(string call, History h) => h.Loads is { } loads && loads.TrueForAll(l => _m.Patterns.IndexOf(l.Pattern) is >= 0 and var at && !(call == ShellCorners && _pressedPatterns.Contains(at)));

    internal double[][] Still() => [.. Enumerable.Range(0, _m.JointNames.Count).Select(_ => new double[6])];

    /// <summary>What is in a call's rows of a history besides its modes, for some of its rows: its loads' own, and the masses pushed each way the ground moves; each with its amount at every step.</summary>
    private List<(double[][] Rows, double[] Of)> Besides(string call, History h, Layout l, int worked)
    {
        var made = new List<(double[][], double[])>();
        if (IsJoint(call)) return made;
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
