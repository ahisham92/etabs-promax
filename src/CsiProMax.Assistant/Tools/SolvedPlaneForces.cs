using System.Globalization;
using CsiProMax.ProgramFiles;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// The plane areas' rows of SAP2000's "Element Joint Forces - Areas", beside the shells': its API gives the two apart, and the results folder has the
/// shells' (Ahmed 2027-01-01: nothing that is shown is left to be read from SAP2000). Equal to SAP2000 26.3's own of RS6 and RS10.
/// </summary>
internal sealed partial class SolvedResults
{
    private double[][]? _planeMass; private bool _planeRead;

    /// <summary>Each plane's own mass at its joints, in the files' units; null when they are not all of the mass at the joints that only planes hold, as for the solids.</summary>
    internal double[][]? PlaneMasses()
    {
        lock (_lock)
        {
            if (_planeRead) return _planeMass;
            _planeRead = true;
            var work = new SolvedPlanes(_m);
            if (Massed is null || _masses is not { } all || work.Why is not null) return null;
            var at = new double[_m.JointNames.Count];
            var made = new double[_m.Planes.Count][];
            for (var k = 0; k < made.Length; k++)
            {
                made[k] = [.. work.Volumes(k).Select(v => v * _m.Materials[_m.Planes[k].Material].Mass)];
                for (var c = 0; c < made[k].Length; c++) at[_m.Planes[k].Joints[c]] += made[k][c];
            }
            var others = _m.Frames.SelectMany(f => new[] { f.Frame.I, f.Frame.J }).Concat(_m.Shells.SelectMany(s => s.Joints)).Concat(_m.Solids.SelectMany(s => s.Joints)).Concat((_y.Links ?? []).SelectMany(l => new[] { l.I, l.J })).ToHashSet();
            var most = at.DefaultIfEmpty(0).Max();
            for (var j = 0; j < at.Length; j++) if (at[j] > 0 && !others.Contains(j) && Math.Abs(at[j] - all[6 * j]) > 1e-6 * most) return null;
            return _planeMass = made;
        }
    }

    /// <summary>Whether the model has plane areas.</summary>
    internal bool HasPlanes => _sap && _m.Planes.Count > 0;

    /// <summary>
    /// The planes' joint forces of a load case, laid out as the shells' rows are: each element's rows of one step, then of the next. With
    /// <paramref name="only"/> the one mode or step asked for. Null when they can't be worked out.
    /// </summary>
    internal NumericResults.Read? PlaneForces(string loadCase, int only = 0)
    {
        var work = new SolvedPlanes(_m);
        var history = HistoryOf(loadCase);
        if (work.Why is not null || history is not null && (history.Ground is null || history.Ground.Count > 0 && PlaneMasses() is null)) return null;
        const int Each = SolvedPlanes.PerJoint;
        var steps = EarlySolids.Worked(this, loadCase, _m.Planes.Count, 4 * Each, (i, u, f, v) => work.Work(i, u, f, v), k => k % Each < 4 ? 1 : ForceScale, history is null ? null : (i, way, v) =>
        {
            var mass = PlaneMasses()![i];
            for (var c = 0; c < mass.Length; c++) for (var k = 0; k < 3; k++) v[c * Each + 4 + k] = mass[c] * way[k] * ForceScale;
        }, only, (i, u, f, from, v) => work.Pull(i, u, f, v, from?.Moved, from?.Factors), (i, v) => EarlySolids.Turn(_m, _m.Planes[i].Joints, v, Each, 4));
        if (steps is null) return null;
        var objects = ObjectsOf(_m.Planes.Select(p => p.Name).ToList(), always: false);
        List<string> obj = [], elm = [], point = [], type = []; List<double> number = [];
        var f = new[] { new List<double>(), [], [] };
        for (var i = 0; i < _m.Planes.Count; i++)
            foreach (var (step, which, values) in steps)
                for (var c = 0; c < _m.Planes[i].Joints.Length; c++)
                {
                    obj.Add(objects[i]); elm.Add(_m.Planes[i].Name); point.Add(_m.JointNames[_m.Planes[i].Joints[NamedBy(c, _m.Planes[i].Joints.Length)]]);
                    type.Add(step.Length > 0 ? step : "Single Value"); number.Add(which.Length > 0 ? double.Parse(which, CultureInfo.InvariantCulture) : 0);
                    for (var k = 0; k < 3; k++) f[k].Add(values[i][c * Each + 4 + k]);
                }
        var read = new NumericResults.Read { Rows = obj.Count };
        read.Texts.AddRange([("Obj", obj.ToArray()), ("Elm", elm.ToArray()), ("PointElm", point.ToArray()), ("LoadCase", Enumerable.Repeat(loadCase, obj.Count).ToArray()), ("StepType", type.ToArray())]);
        read.Numbers.AddRange([("StepNum", number.ToArray()), ("F1", f[0].ToArray()), ("F2", f[1].ToArray()), ("F3", f[2].ToArray()), ("M1", new double[obj.Count]), ("M2", new double[obj.Count]), ("M3", new double[obj.Count])]);
        return read;
    }

    /// <summary>
    /// Which joint SAP2000 writes beside a corner's forces: of a plane of four it names the third and fourth the other way round (26.3, every load case of RS6 and
    /// RS10: an element's forces are only in balance when the two change places). The rows are as its own table has them, and a note says so.
    /// </summary>
    private static int NamedBy(int corner, int corners) => corners == 4 && corner >= 2 ? 5 - corner : corner;

/// <summary>What is said beside such rows.</summary>
    internal const string PlanesNamed = "the program names the third and fourth joints of a plane area of four the other way round in this table, and the rows are as its own";

    /// <summary>A load case's (or one mode's or step's) shell rows with the planes' after them; the rows as they are for another call or a model without planes.</summary>
    internal static NumericResults.Read WithPlanes(SolvedResults? solved, string call, string loadCase, NumericResults.Read read, int only, List<string>? said)
    {
        if (call != ShellCorners || solved is not { HasPlanes: true }) return read;
        NumericResults.Read? more = null;
        try { more = solved.PlaneForces(loadCase, only); } catch (IOException) { /* said below */ }
        if (more is null) { said?.Add($"the plane areas' rows could not be worked out for {loadCase}"); return read; }
        said?.Add(PlanesNamed);
        string[]? type = read.Texts.FirstOrDefault(t => t.Name == "StepType").Values; double[]? number = read.Numbers.FirstOrDefault(n => n.Name == "StepNum").Values;
        string[] types = more.Texts.First(t => t.Name == "StepType").Values; double[] numbers = more.Numbers.First(n => n.Name == "StepNum").Values;
        // one step by the word and number the shells' rows have; of the modes only those the shells' rows list
        if (only > 0 && !solved.IsModes(loadCase)) { Array.Fill(types, type is { Length: > 0 } ? type[0] : "Step"); Array.Fill(numbers, only); }
        else if (only == 0 && solved.IsModes(loadCase) && number is { Length: > 0 }) { var last = number.Max(); more = NumericResults.Pick(more, Enumerable.Range(0, more.Rows).Where(i => numbers[i] <= last).ToList()); }
        if (read.Rows == 0) return more;
        var both = new NumericResults.Read { Rows = read.Rows + more.Rows, Width = read.Width };
        foreach (var (name, v) in read.Texts) both.Texts.Add((name, [.. v, .. more.Texts.FirstOrDefault(t => t.Name == name).Values ?? Enumerable.Repeat("", more.Rows)]));
        foreach (var (name, v) in read.Numbers) both.Numbers.Add((name, [.. v, .. more.Numbers.FirstOrDefault(t => t.Name == name).Values ?? new double[more.Rows]]));
        return both;
    }
}
