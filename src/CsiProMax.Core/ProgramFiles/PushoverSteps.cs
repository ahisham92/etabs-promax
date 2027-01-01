namespace CsiProMax.ProgramFiles;

/// <summary>
/// The steps of a nonlinear static load case as the program's own Static Pushover Curve window takes them, read from the
/// result files of its run. ETABS 23.2 works its curve out from numbers its tables do not give (RS1P, 2026-12-31): the base
/// shear is the applied load's factor of each step times the load, not the sum of the reactions, and the joints'
/// movements have every digit. While a frame is elastic, FEMA 440's bilinear line depends on exactly those digits: from the
/// tables its performance point came out up to 7% away (Ahmed: a result shown must be the program's own).
/// </summary>
public static class PushoverSteps
{
    /// <summary>One load case, from its start (all 0) on. Forces and lengths are in the units asked for.</summary>
    /// <param name="Shear">FX and FY of the applied load at each step, without what the case started from.</param>
    /// <param name="FromLoad">For X and Y: true when the shear is the load's factor times the load, false when it is the reactions' sum.</param>
    /// <param name="X">For the masses in X, at each step: the sum of m q and of m q², q the length of a joint's movement in plan.</param>
    /// <param name="Y">The same for the masses in Y.</param>
    /// <param name="Joints">UX and UY of the joints kept, at each step, from the case's start.</param>
    /// <param name="Starts">Where those joints stood at the start: SAP2000's window counts from the unloaded model (RS2U, 2026-12-31).</param>
    public sealed record Steps(string Case, double[][] Shear, bool[] FromLoad, double[][] X, double[][] Y, IReadOnlyDictionary<string, double[][]> Joints, IReadOnlyDictionary<string, double[]> Starts);

    /// <summary>Joints times steps kept for a case: past it, only the joints of the highest levels are.</summary>
    public const int MostMoves = 60000;

    /// <summary>
    /// Every pushover of the run; empty when it has none. <paramref name="masses"/> are the rows of the program's Assembled
    /// Joint Masses table (joint, UX, UY); a joint the run does not have leaves the sums out (they would be too small).
    /// <paramref name="baseMost"/> is each load case's largest FX and FY in the program's Base Reactions table, in the units asked for.
    /// </summary>
    public static List<Steps> Read(RunResults run, IReadOnlyList<(string Joint, double X, double Y)> masses, double force = 1, double length = 1,
        IReadOnlyDictionary<string, double[]>? baseMost = null)
    {
        var made = new List<Steps>();
        var byName = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var j in run.Joints) byName.TryAdd(j.Name, j.Index);
        var heavy = masses.Where(m => m.X > 0 || m.Y > 0).ToList();
        var known = heavy.Count > 0 && heavy.All(m => byName.ContainsKey(m.Joint));
        var loads = run.Cases.Where(c => c.Kind == RunCaseKind.LinearStatic).Select(c => baseMost?.GetValueOrDefault(c.Name) ?? run.GetBaseReaction(c)?.Take(2).Select(v => Math.Abs(v) * force).ToArray()).OfType<double[]>().ToList();
        foreach (var c in run.Cases.Where(c => c.Kind == RunCaseKind.NonlinearStatic && c.Steps > 2))
        {
            var moves = Enumerable.Range(0, c.Steps).Select(s => run.JointValues("Displ", c, s)).ToList();
            var bases = Enumerable.Range(0, c.Steps).Select(s => run.GetBaseReaction(c, s)).ToList();
            if (moves.Any(m => m is null) || bases.Any(b => b is null)) continue;
            double Move(int step, int joint, int way) => (moves[step]![6 * joint + way] - moves[0]![6 * joint + way]) * length;
            var shear = Enumerable.Range(0, c.Steps).Select(_ => new double[2]).ToArray();
            var fromLoad = new bool[2];
            var factors = run.LoadFactors(c);
            var whole = true;
            for (var way = 0; way < 2; way++)
            {
                var sum = bases.Select(b => -(b![way] - bases[0]![way]) * force).ToArray();
                var most = FromStart(baseMost?.GetValueOrDefault(c.Name)?[way], bases.Max(b => Math.Abs(b![way])) * force, sum);
                var load = Shear(factors, sum, most, loads.Select(l => l[way]).ToList(), out fromLoad[way]);
                // Across the push there is next to nothing: what the joints give is enough.
                if (load is null && baseMost?.GetValueOrDefault(c.Name) is { } both && both[way] < 0.02 * both[1 - way]) load = sum;
                if (load is null) { whole = false; break; }
                for (var s = 0; s < c.Steps; s++) shear[s][way] = load[s];
            }
            if (!whole) continue;
            double[][] Sums(Func<(string Joint, double X, double Y), double> of) => !known ? [] : Enumerable.Range(0, c.Steps).Select(s =>
            {
                double a = 0, b = 0;
                foreach (var m in heavy)
                {
                    var j = byName[m.Joint];
                    var q = Math.Sqrt(Move(s, j, 0) * Move(s, j, 0) + Move(s, j, 1) * Move(s, j, 1));
                    a += of(m) * q; b += of(m) * q * q;
                }
                return new[] { a, b };
            }).ToArray();
            var named = run.Joints.Where(j => !j.Name.StartsWith('~')).OrderByDescending(j => j.Z).ToList();
            var kept = named.Take(Math.Max(1, MostMoves / c.Steps)).GroupBy(j => j.Name).ToList();
            made.Add(new Steps(c.Name, shear, fromLoad, Sums(m => m.X), Sums(m => m.Y),
                kept.ToDictionary(g => g.Key, g => Enumerable.Range(0, c.Steps).Select(s => new[] { Move(s, g.First().Index, 0), Move(s, g.First().Index, 1) }).ToArray()),
                kept.ToDictionary(g => g.Key, g => new[] { moves[0]![6 * g.First().Index] * length, moves[0]![6 * g.First().Index + 1] * length })));
        }
        return made;
    }

    /// <summary>
    /// The table's largest base reaction as the case's own push has it. The table counts from nothing, the sum from the case's start: after gravity with
    /// P-delta the two differ by what stood there (RS28, SAP2000 26.3, 2027-01-01), so where the table is the run's own largest, the sum's largest is the push's.
    /// </summary>
    public static double? FromStart(double? said, double stood, double[] sum) =>
        said is { } m && Math.Abs(m - stood) <= 2e-3 * Math.Max(m, stood) ? sum.Max(Math.Abs) : said;

    /// <summary>
    /// The shear of each step. By the load when it can be: the one factor that changes in the case, times the load it is
    /// for. The load is a linear load case's own base shear when one has it (so to the last digit), else what the reactions
    /// at the end give. Joints' reactions are only part of the shear where the model stands on springs: they are taken only when they
    /// are the program's own largest base reaction; null when nothing is.
    /// </summary>
    /// <param name="factors">The load factors at each step (<see cref="RunResults.LoadFactors"/>).</param>
    /// <param name="sum">The joints' reactions, from the case's start.</param>
    /// <param name="most">The case's largest base reaction in the program's Base Reactions table; null when not known.</param>
    /// <param name="loads">The base reactions of the linear static cases in this direction.</param>
    public static double[]? Shear(IReadOnlyList<double[]>? factors, double[] sum, double? most, IReadOnlyList<double> loads, out bool byLoad)
    {
        byLoad = false;
        var top = sum.Max(Math.Abs);
        var all = most is not { } m || Math.Abs(m - top) <= 2e-3 * Math.Max(m, top);
        double[]? f = null;
        if (factors is { Count: > 2 })
        {
            // The loads that change go up together (one shape of load), so any of them tells the factor.
            var changed = Enumerable.Range(0, factors.Min(w => w.Length)).Select(k => factors.Select(w => w[k] - factors[0][k]).ToArray()).Where(x => x.All(double.IsFinite) && x.Max(Math.Abs) > 1e-9).ToList();
            if (changed.Count > 0)
            {
                f = changed[0];
                var (one, at) = (f, Enumerable.Range(0, f.Length).MaxBy(s => Math.Abs(changed[0][s])));
                if (changed.Any(x => Enumerable.Range(0, one.Length).Any(s => Math.Abs(x[s] * one[at] - one[s] * x[at]) > 1e-6 * Math.Abs(one[at] * x[at])))) f = null;
            }
        }
        if (f is not null && (most ?? top) > 0)
        {
            var end = f.Max(Math.Abs);
            var ratios = Enumerable.Range(1, f.Length - 1).Where(s => Math.Abs(f[s]) > 0.02 * end).Select(s => sum[s] / f[s]).Order().ToList();
            var load = ratios.Count > 0 ? ratios[ratios.Count / 2] : 0;
            var follows = all && Enumerable.Range(0, f.Length).All(s => Math.Abs(f[s] * load - sum[s]) <= 1e-3 * top);
            if (!follows) load = (most ?? 0) / end * Math.Sign(load);
            var near = loads.Select(Math.Abs).Where(l => l > 0 && Math.Abs(l - Math.Abs(load)) <= 1e-3 * l).OrderBy(l => Math.Abs(l - Math.Abs(load))).FirstOrDefault();
            if (load != 0 && (follows || near > 0)) { byLoad = true; var by = near > 0 ? near * Math.Sign(load) : load; return f.Select(x => x * by).ToArray(); }
        }
        return all ? sum : null;
    }
}
