using System.Globalization;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// SAP2000's three tables of its drawn links, made from the result files as it lays them out (Ahmed 2027-01-01: "0 left and yet you are telling me still read in sap"):
/// linear cases, modes, time histories and nonlinear cases, with their combinations. Every row of RS12 (SAP2000 26.3, five links of RS2N) is its own.
/// </summary>
internal static class EarlyLinks
{
    internal const string Forces = "Element Forces - Links", Joints = "Element Joint Forces - Links", Moved = "Element Deformations - Links";

    private static readonly string[] When = ["OutputCase", "CaseType", "StepType", "StepNum"];

    /// <summary>Whether the model has links.</summary>
    internal static bool Any(StructuralModel m) => m.Links is { Count: > 0 } || SapOtherObjects.Kept(m, SapOtherObjects.Connectivity("link")).Count > 0;

    /// <summary>The tables; none for a model without links. A load case that is not worked out has no rows.</summary>
    internal static List<(string Name, TableData Data)> Make(SolvedResults solved, IReadOnlyList<string> cases, IReadOnlyDictionary<string, Combos.Def> defs, Func<bool>? stop = null)
    {
        if (solved.DrawnLinks is not { Count: > 0 } drawn) return [];
        List<(int Link, int Case, string[] Row)> forces = [], joints = [], moved = [];
        for (var n = 0; n < cases.Count; n++)
        {
            if (stop?.Invoke() == true) return [];
            if (solved.LinkRows(cases[n]) is not { } rows) continue;
            if (forces.Count + 2L * rows.Count * drawn.Count > EarlySolids.Most) return [];
            var type = solved.TypeOf(cases[n], EarlySolids.Ritz);
            foreach (var (step, number, values) in rows)
                for (var k = 0; k < drawn.Count; k++)
                {
                    var (name, i, j, at) = drawn[k];
                    var v = values[at];
                    string[] when = [cases[n], type, step, number];
                    IEnumerable<string> Six(int from) => Enumerable.Range(from, 6).Select(q => EarlySolids.Text(v[q]));
                    joints.Add((k, n, [name, name, i, .. when, .. Six(0)])); joints.Add((k, n, [name, name, j, .. when, .. Six(6)]));
                    forces.Add((k, n, [name, name, "I-End", .. when, .. Six(12)])); forces.Add((k, n, [name, name, "J-End", .. when, .. Six(18)]));
                    moved.Add((k, n, [name, name, .. when, .. Six(24)]));
                }
        }
        if (forces.Count == 0) return [];
        (string, TableData) Table(string name, string[] who, string[] what, List<(int Link, int Case, string[] Row)> rows)
        {
            var data = new TableData([.. who, .. When, .. what], [.. rows.OrderBy(r => r.Link).ThenBy(r => r.Case).Select(r => r.Row)]);
            return (name, defs.Count > 0 ? Combos.WithCombos(data, defs, [.. defs.Keys], [], name) : data);
        }
        string[] six = ["F1", "F2", "F3", "M1", "M2", "M3"];
        return
        [
            Table(Forces, ["Link", "LinkElem", "Station"], ["P", "V2", "V3", "T", "M2", "M3"], forces),
            Table(Joints, ["Link", "LinkElem", "Joint"], six, joints),
            Table(Moved, ["Link", "LinkElem"], ["U1", "U2", "U3", "R1", "R2", "R3"], moved),
        ];
    }
}

internal sealed partial class SolvedResults
{
    /// <summary>The links that were drawn, by name, with the names of their joints and their place among the model's: the program's own ones (a spring, a hinge) start with "~".</summary>
    internal List<(string Name, string I, string J, int At)>? DrawnLinks => _y.Links is not { } all ? null
        : [.. all.Select((l, k) => (Link: l, At: k)).Where(l => !l.Link.Name.StartsWith('~') && l.Link.Axes.Length == 9).OrderBy(l => l.Link.Name, StringComparer.OrdinalIgnoreCase).Select(l => (l.Link.Name, JointName(l.Link.I), JointName(l.Link.J), l.At))];

    /// <summary>
    /// Every link's values in a load case, a set for each mode, or the largest and smallest: the forces on its two joints, its own forces at its two ends and its six
    /// deformations, 30 numbers in the units shown. Null when they are not in the files.
    /// </summary>
    internal List<(string Step, string Number, double[][] Values)>? LinkRows(string loadCase)
    {
        lock (_lock)
            try
            {
                // a spectrum's are its modes', put together as everything else of it, with the links' dampers in each mode's damping (RS12)
                if (Parts(loadCase) is { } spectrum)
                    return Modes(spectrum.Modal) is not { } each ? null : [("Max", "", Together(spectrum, part => [.. each[0].Select((v, k) => v.Select((_, q) => { var sum = 0.0; for (var m = 0; m < part.Length; m++) sum += part[m] * each[m][k][q]; return sum; }).ToArray())]))];
                // a time history's are kept at every step: its forces have the links' dampers, which the modes do not
                if (_y.Case(loadCase) is { Code: 505 or 506 } history) return Enumerable.Range(0, StepsOfCase(loadCase)).Select(s => State(history, s)).ToList() is { Count: > 1 } kept && !kept.Contains(null) ? Ends(kept!) : null;
                if (_y.Case(loadCase) is not { HasResults: true } c) return null;
                if (c.Kind == RunCaseKind.Modal) return Modes(c)?.Select((v, m) => ("Mode", (m + 1).ToString(CultureInfo.InvariantCulture), v)).ToList();
                if (c.Code is 502 or 509)
                {
                    var rows = RowsOfNonlinear(c);
                    if (rows is not (1 or 3)) return null;
                    var steps = Enumerable.Range(rows == 3 ? c.Steps - 1 : 0, rows == 3 ? 1 : c.Steps).Select(s => State(c, s)).ToList();
                    if (steps.Contains(null)) return null;
                    return rows == 3 ? [("Last Step", "", steps[0]!)] : Ends(steps!);
                }
                if (c.Kind is not (RunCaseKind.LinearStatic or RunCaseKind.LinearMultiStep)) return null;
                var all = Enumerable.Range(0, c.Steps).Select(s => At(c, s)).ToList();
                return all.Contains(null) ? null : all.Count == 1 ? [("", "", all[0]!)] : Ends(all!);
            }
            finally { _y.Dispose(); }

        static List<(string, string, double[][])> Ends(IEnumerable<double[][]> steps)
        {
            double[][]? high = null, low = null;
            foreach (var v in steps)
            {
                high = high is null ? v : [.. high.Zip(v, (a, b) => a.Zip(b, Math.Max).ToArray())]; low = low is null ? v : [.. low.Zip(v, (a, b) => a.Zip(b, Math.Min).ToArray())];
            }
            return high is null ? [] : [("Max", "", high), ("Min", "", low!)];
        }
        List<double[][]>? Modes(RunCase modal) { var all = Enumerable.Range(0, modal.Steps).Select(m => At(modal, m)).ToList(); return all.Count == 0 || all.Contains(null) ? null : all!; }
        double[] Shown(IEnumerable<double> v) => [.. v.Select((x, q) => x * (q < 24 ? q % 6 < 3 ? ForceScale : ForceScale * LengthScale : q < 27 ? LengthScale : 1))];
        double[][]? At(RunCase of, int step)
        {
            if (_y.GetLinkJointForces(of, step) is not { } on || _y.GetLinkForces(of, step) is not { } own || _y.GetLinkDeformations(of, step) is not { } far) return null;
            return [.. on.Select((v, k) => own[k].I.Length == 0 ? [] : Shown([.. v, .. own[k].I, .. own[k].J, .. far[k]]))];
        }
        double[][]? State(RunCase of, int step)
        {
            if (_y.GetLinkStates(of, step) is not { } far || _y.GetLinkStateForces(of, step) is not { } own) return null;
            return [.. own.Select((v, k) => _y.Links![k].Axes is not { Length: 9 } axes ? [] : Shown([.. Put(axes, v.I, -1), .. Put(axes, v.J, 1), .. v.I, .. v.J, .. far[k].Moved]))];
        }
        // a link's own forces at an end, on the joint there along the building's axes
        static IEnumerable<double> Put(double[] axes, double[] f, double sign)
        {
            for (var k = 0; k < 3; k++) yield return sign * (axes[k] * f[0] + axes[3 + k] * f[1] + axes[6 + k] * f[2]);
            for (var k = 0; k < 3; k++) yield return sign * (axes[k] * f[3] - axes[3 + k] * f[4] + axes[6 + k] * f[5]);
        }
    }
}
