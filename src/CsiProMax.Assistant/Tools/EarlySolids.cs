using System.Globalization;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// SAP2000's tables of its solids, "Element Stresses - Solids", "Element Strains - Solids" and "Element Joint Forces - Solids", from the program's result
/// files (<see cref="SolvedSolids"/>; Ahmed 2026-12-31: every result of a large model in seconds, in SAP2000 as in ETABS). In a spectrum and an
/// envelope each value is the largest (and smallest) of its own, and the program leaves the principal ones at 0 there. A model with a solid of a kind not
/// worked out (turned, collapsed to a wedge, without the bending modes) is left to the program whole, and so is a load case with a load on a solid
/// that is not read yet. Nothing is made past <see cref="Most"/> rows a table.
/// </summary>
internal static class EarlySolids
{
    internal const string Stresses = "Element Stresses - Solids", Strains = "Element Strains - Solids", Forces = "Element Joint Forces - Solids";

    /// <summary>The most rows of load cases in one of the tables, as in the others (<see cref="StepRows.Few"/>).</summary>
    internal static int Most { get; set; } = 500_000;

    private static readonly string[] Named = ["Solid", "SolidElem", "Joint", "OutputCase", "CaseType", "StepType", "StepNum"];
    private static string[] Ways => [.. new[] { "Max", "Mid", "Min" }.SelectMany(p => new[] { 1, 2, 3 }.Select(k => $"DirCos{p}{k}"))];
    private static readonly string[] StressFields = [.. Named, "S11", "S22", "S33", "S12", "S13", "S23", "SMax", "SMid", "SMin", "SVM", .. Ways];
    private static readonly string[] StrainFields = [.. Named, "E11", "E22", "E33", "G12", "G13", "G23", "EMax", "EMid", "EMin", "EVM", .. Ways];
    private static readonly string[] ForceFields = [.. Named, "F1", "F2", "F3", "M1", "M2", "M3"];

    /// <summary>SAP2000 calls its modes by Ritz vectors as the others.</summary>
    internal static readonly HashSet<string> Ritz = [];

    /// <summary>Whether the model has solids, or an area section that can be a plane's (the Engine shows those as membranes).</summary>
    internal static bool Any(StructuralModel m) => SapOtherObjects.Kept(m, SapOtherObjects.Connectivity("solid")).Count > 0 || m.ShellSections.Any(s => s.Get("MODELINGTYPE") == "Membrane");

    /// <summary>The tables with their combinations; none for a model without solids, or with one that is not worked out.</summary>
    internal static List<(string Name, TableData Data)> Make(SolvedResults solved, IReadOnlyList<string> cases, IReadOnlyDictionary<string, Combos.Def> defs, Func<bool>? stop = null)
    {
        var m = solved.Members;
        var work = new SolvedSolids(m);
        if (m.Solids.Count == 0 || work.Why is not null) return [];
        var objects = SolvedResults.ObjectsOf(m.Solids.Select(s => s.Name).ToList(), always: false);
        double force = solved.ForceScale, stress = force / (solved.LengthScale * solved.LengthScale);
        var rows = new[] { new List<string[]>(), new List<string[]>(), new List<string[]>() };
        foreach (var name in cases)
        {
            if (stop?.Invoke() == true) return [];
            if (Of(name) is not { } all) continue;
            foreach (var (step, number, values) in all)
            {
                if (rows[0].Count + 8L * m.Solids.Count > Most) return [];
                var type = solved.TypeOf(name, Ritz);
                var made = new string[3][][];
                for (var t = 0; t < 3; t++) made[t] = new string[8 * m.Solids.Count][];
                Parallel.For(0, m.Solids.Count, i =>
                {
                    for (var c = 0; c < 8; c++)
                    {
                        string[] who = [objects[i], m.Solids[i].Name, solved.JointName(m.Solids[i].Joints[c]), name, type, step, number];
                        var v = values[i].AsSpan(c * SolvedSolids.PerJoint, SolvedSolids.PerJoint);
                        made[0][8 * i + c] = [.. who, .. Six(v.Slice(6, 6))];
                        made[1][8 * i + c] = [.. who, .. Six(v[..6])];
                        made[2][8 * i + c] = [.. who, Text(v[12]), Text(v[13]), Text(v[14]), "0", "0", "0"];
                    }
                });
                // the elements' own masses, pushed along with the ground, are in the forces at their joints: when those are not known, a time history's are the program's own
                for (var t = 0; t < (solved.HistoryOf(name) is not null && !Pushed(name) ? 2 : 3); t++) rows[t].AddRange(made[t]);
            }
        }
        if (rows[0].Count == 0) return [];
        var names = new[] { (Stresses, StressFields), (Strains, StrainFields), (Forces, ForceFields) };
        return [.. names.Select((n, t) =>
        {
            var data = new TableData([.. n.Item2.Take(13)], rows[t]);
            if (defs.Count > 0) data = Combos.WithCombos(data, defs, [.. defs.Keys], [], n.Item1);
            if (t == 2) return (n.Item1, data);
            // a combination that only adds has principal values of its own, as a load case has; one of largest and smallest has none
            var whole = new string[data.Rows.Count][];
            Parallel.For(0, whole.Length, i => whole[i] = [.. data.Rows[i], .. Principals(data.Rows[i], t == 0 ? 1 : 0.5)]);
            return (n.Item1, new TableData(n.Item2, [.. whole]));
        })];

        List<(string Step, string Number, double[][] Values)>? Of(string name) => Worked(solved, name, m.Solids.Count, SolvedSolids.Values, (i, u, f, v) => work.Work(i, u, f, v),
            k => k % SolvedSolids.PerJoint < 6 ? 1 : k % SolvedSolids.PerJoint < 12 ? stress : force, Pushed(name) ? Push : null, pull: (i, u, f, from, v) => work.Pull(i, u, f, v, from?.Moved, from?.Factors), turn: (i, v) => Turn(m, m.Solids[i].Joints, v, SolvedSolids.PerJoint, 12));

        // each joint's share of a solid's own mass pushed along with the ground, as a frame's and a shell's is (RS8; of solids RS10)
        bool Pushed(string name) => solved.HistoryOf(name)?.Ground is { } ground && (ground.Count == 0 || solved.SolidMasses() is not null);
        void Push(int i, double[] way, double[] v)
        {
            var mass = solved.SolidMasses()![i];
            for (var c = 0; c < 8; c++) for (var k = 0; k < 3; k++) v[c * SolvedSolids.PerJoint + 12 + k] = mass[c] * way[k] * force;
        }
    }

    /// <summary>Three joint forces at each corner, along the joint's own axes where it has some, as the program lists them (<see cref="SolvedMembers.Shown"/>).</summary>
    internal static void Turn(SolvedMembers m, int[] joints, double[] v, int each, int first)
    {
        if (m.JointAxes.Count == 0) return;
        for (var c = 0; c < joints.Length; c++)
            if (m.JointAxes.ContainsKey(joints[c])) m.Shown(joints[c], [.. v.AsSpan(c * each + first, 3), 0, 0, 0]).AsSpan(0, 3).CopyTo(v.AsSpan(c * each + first));
    }

    /// <summary>Works out an element's values for the joints' movements and how much of each load pattern there is; false when it can't.</summary>
    internal delegate bool Worker(int element, double[][] moved, double[] factors, double[] values);

    /// <summary>
    /// Adds to an element's joint forces what its stresses pull it with under P-delta: its own, or in a linear case or modes that start from a P-delta case
    /// those of that case's end (<paramref name="from"/>), for what the joints move now.
    /// </summary>
    internal delegate bool Puller(int element, double[][] moved, double[] factors, (double[][] Moved, double[] Factors)? from, double[] values);

    /// <summary>A load case's values of each element, a set for each mode, or the largest and smallest; null when it is not worked out.</summary>
    /// <param name="turn">What is done to an element's values once all its forces are in them, as turning them to the joints' own axes.</param>
    /// <param name="pull">What the stresses pull with (<see cref="Puller"/>); none for values that are not joint forces.</param>
    internal static List<(string Step, string Number, double[][] Values)>? Worked(SolvedResults solved, string name, int count, int values, Worker work, Func<int, double> scale, Action<int, double[], double[]>? push = null, int only = 0, Puller? pull = null, Action<int, double[]>? turn = null)
    {
        var from = pull is null ? null : solved.LeansFrom(name);
        double[][]? At(double[][] u, double[] factors, bool bent = false)
        {
            var made = new double[count][];
            var well = true;
            Parallel.For(0, made.Length, i =>
            {
                var v = made[i] = new double[values];
                if (!work(i, u, factors, v)) { well = false; return; }
                if ((bent || from is not null) && pull?.Invoke(i, u, factors, from, v) == false) { well = false; return; }
                turn?.Invoke(i, v);
                for (var k = 0; k < v.Length; k++) v[k] *= scale(k);
            });
            return well ? made : null;
        }
        var none = new double[solved.Members.Patterns.Count];
        if (solved.IsSpectrum(name)) return [("Max", "", solved.SpectrumOf(name, u => At(u, none)!))];
        if (solved.HistoryOf(name) is { } history)
        {
            // a load of the history on the elements themselves is not in the modes: its own part, as much as there is of it at every step
            if (history.Loads is null) return null;
            var own = solved.LoadsOn(history).ConvertAll(l => (Rows: At(solved.MovedBy(l.Factors), l.Factors), l.Of));
            if (own.Exists(l => l.Rows is null)) return null;
            foreach (var (way, of) in push is null ? [] : history.Ground ?? [])
                own.Add((Enumerable.Range(0, count).Select(i => { var v = new double[values]; push!(i, way, v); turn?.Invoke(i, v); return v; }).ToArray(), of));
            own.RemoveAll(l => l.Rows!.All(r => r.All(x => x == 0)));
            var at = 0;
            double[][]? high = null, low = null;
            foreach (var modes in solved.HistoryOf(name, u => At(u, none)!))
            {
                var v = modes;
                if (own.Count > 0) v = [.. modes.Select((row, i) => row.Select((x, k) => x + own.Sum(l => l.Rows![i][k] * l.Of[at])).ToArray())];
                at++;
                if (only > 0 && at < only) continue;
                if (only > 0) return [("", "", v)];
                high = high is null ? v : [.. high.Zip(v, (a, b) => a.Zip(b, Math.Max).ToArray())]; low = low is null ? v : [.. low.Zip(v, (a, b) => a.Zip(b, Math.Min).ToArray())];
            }
            return high is null ? null : [("Max", "", high), ("Min", "", low!)];
        }
        if (solved.NonlinearStates(name, only) is { } states)
        {
            // the model says whether its tables show such a case's largest and smallest or its last step (RS14, 26.3, both, 2027-01-01)
            double[][]? big = null, little = null;
            foreach (var (u, factors, bent) in states)
            {
                if (At(u, factors, bent) is not { } v) return null;
                if (only > 0) return [("", "", v)];
                big = big is null ? v : [.. big.Zip(v, (a, b) => a.Zip(b, Math.Max).ToArray())]; little = little is null ? v : [.. little.Zip(v, (a, b) => a.Zip(b, Math.Min).ToArray())];
            }
            return states.Count == 1 && solved.RowsOfNonlinear(name) == 3 ? [("Last Step", "", big!)] : [("Max", "", big!), ("Min", "", little!)];
        }
        if (!solved.HasShellForces(name)) return null;
        if (only > 0) return solved.Moved(name, only - 1) is { } that && At(that.U, solved.IsModes(name) ? none : that.Factors) is { } picked ? [solved.IsModes(name) ? ("Mode", only.ToString(CultureInfo.InvariantCulture), picked) : ("", "", picked)] : null;
        if (!solved.IsModes(name) && Math.Max(1, solved.StepsOfCase(name)) is > 1 and var steps)
        {
            // a static case of several steps: the largest and the smallest of each value, as a history's (RS10, 26.3, 2027-01-01)
            double[][]? most = null, least = null;
            for (var s = 0; s < steps; s++)
            {
                if (solved.Moved(name, s) is not { } then || At(then.U, then.Factors) is not { } v) return null;
                most = most is null ? v : [.. most.Zip(v, (a, b) => a.Zip(b, Math.Max).ToArray())]; least = least is null ? v : [.. least.Zip(v, (a, b) => a.Zip(b, Math.Min).ToArray())];
            }
            return [("Max", "", most!), ("Min", "", least!)];
        }
        if (!solved.IsModes(name)) return solved.Moved(name, 0) is { } one && At(one.U, one.Factors) is { } still ? [("", "", still)] : null;
        return [.. Enumerable.Range(0, solved.ModesOfCase(name)).Select(s => ("Mode", (s + 1).ToString(CultureInfo.InvariantCulture), At(solved.Moved(name, s)!.Value.U, none)!))];
    }

    internal static string Text(double v) => v.ToString("G7", CultureInfo.InvariantCulture);

    private static string[] Six(ReadOnlySpan<double> v) { var made = new string[6]; for (var k = 0; k < 6; k++) made[k] = v[k].ToString("G10", CultureInfo.InvariantCulture); return made; }

    /// <summary>A row's principal values, its von Mises value and the directions; <paramref name="shear"/> is how much of a shear the tensor has (half of a strain's).</summary>
    private static string[] Principals(string[] row, double shear)
    {
        var made = new string[13];
        Array.Fill(made, "0");
        if (row[5] is "Max" or "Min") return made;
        var v = row[7..13].Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToArray();
        var (size, way) = Principal3(v[0], v[1], v[2], v[3] * shear, v[4] * shear, v[5] * shear);
        for (var k = 0; k < 3; k++) made[k] = Text(size[k]);
        double a = size[0] - size[1], b = size[1] - size[2], c = size[2] - size[0];
        made[3] = Text(Math.Sqrt((a * a + b * b + c * c) / 2) * (shear == 1 ? 1 : 2.0 / 3));
        for (var k = 0; k < 9; k++) made[4 + k] = Text(way[k]);
        return made;
    }

    /// <summary>
    /// The three principal values from the largest down, and their directions: the largest's with its first part positive, the middle's with its second, and the
    /// smallest's square to both by the right hand (all of RS4's, 2027-01-01). By Jacobi's turns, which keep the last digits of small values.
    /// </summary>
    internal static (double[] Values, double[] Ways) Principal3(double xx, double yy, double zz, double xy, double xz, double yz)
    {
        double[,] a = { { xx, xy, xz }, { xy, yy, yz }, { xz, yz, zz } }, v = { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
        var size = Math.Max(Math.Max(Math.Abs(xx), Math.Abs(yy)), Math.Max(Math.Abs(zz), Math.Max(Math.Abs(xy), Math.Max(Math.Abs(xz), Math.Abs(yz)))));
        for (var turn = 0; turn < 50 && Math.Max(Math.Abs(a[0, 1]), Math.Max(Math.Abs(a[0, 2]), Math.Abs(a[1, 2]))) > 1e-16 * size; turn++)
            foreach (var (p, q) in ((int, int)[])[(0, 1), (0, 2), (1, 2)])
            {
                if (a[p, q] == 0) continue;
                var z = (a[q, q] - a[p, p]) / (2 * a[p, q]);
                var t = (z >= 0 ? 1 : -1) / (Math.Abs(z) + Math.Sqrt(z * z + 1));
                double c = 1 / Math.Sqrt(t * t + 1), s = t * c;
                for (var k = 0; k < 3; k++) { double x = a[k, p], y = a[k, q]; a[k, p] = c * x - s * y; a[k, q] = s * x + c * y; }
                for (var k = 0; k < 3; k++) { double x = a[p, k], y = a[q, k]; a[p, k] = c * x - s * y; a[q, k] = s * x + c * y; }
                for (var k = 0; k < 3; k++) { double x = v[k, p], y = v[k, q]; v[k, p] = c * x - s * y; v[k, q] = s * x + c * y; }
            }
        int[] order = [0, 1, 2];
        Array.Sort(order, (i, j) => a[j, j].CompareTo(a[i, i]));
        double[] first = [v[0, order[0]], v[1, order[0]], v[2, order[0]]], second = [v[0, order[1]], v[1, order[1]], v[2, order[1]]];
        if (first[0] < 0) for (var k = 0; k < 3; k++) first[k] = -first[k];
        if (second[1] < 0) for (var k = 0; k < 3; k++) second[k] = -second[k];
        return ([a[order[0], order[0]], a[order[1], order[1]], a[order[2], order[2]]],
            [.. first, .. second, first[1] * second[2] - first[2] * second[1], first[2] * second[0] - first[0] * second[2], first[0] * second[1] - first[1] * second[0]]);
    }
}
