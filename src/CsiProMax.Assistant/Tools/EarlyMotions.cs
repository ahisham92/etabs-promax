using System.Globalization;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// SAP2000's smaller result tables, made from its result files as it lays them out (Ahmed 2027-01-01: no result of ours is left to be read from the program):
/// the joints' absolute displacements, velocities and accelerations, the modes' participation factors and how much of a load they take, what a
/// response spectrum takes of each mode, and the soil pressure under areas. Every row of RS2N (SAP2000 26.3, its tables read in RS12) is its own.
/// </summary>
internal static class EarlyMotions
{
    internal const string Soil = "Element Soil Pressure - Area Shells", Factors = "Modal Participation Factors", Taken = "Modal Load Participation Ratios", Spectra = "Response Spectrum Modal Information";

    /// <summary>The joints' five tables, in the order of <see cref="SolvedResults.MotionRows"/>.</summary>
    internal static readonly string[] Joints = ["Joint Displacements - Absolute", "Joint Velocities - Relative", "Joint Velocities - Absolute", "Joint Accelerations - Relative", "Joint Accelerations - Absolute"];

    /// <summary>The most rows the joints' tables are made with, each: they are five of the same size, and are left to the program in a larger model.</summary>
    internal static int Most { get; set; } = 150_000;

    private static string N(double v) => v.ToString("G15", CultureInfo.InvariantCulture);

    /// <summary>The tables with their combinations. One that is not worked out for the model is not there.</summary>
    internal static List<(string Name, TableData Data)> Make(SolvedResults solved, StructuralModel model, IReadOnlyList<string> cases, IReadOnlyDictionary<string, Combos.Def> defs, Func<bool>? stop = null)
    {
        var made = new List<(string, TableData)>();
        TableData With(string name, TableData data) => defs.Count > 0 ? Combos.WithCombos(data, defs, [.. defs.Keys], [], name) : data;
        made.AddRange(Modes(solved, cases));
        if (stop?.Invoke() == true) return made;
        if (Pressures(solved, model, cases, stop) is { } soil) made.Add((Soil, With(Soil, soil)));
        if (Moving(solved, cases, stop) is { } rows)
            for (var t = 0; t < Joints.Length; t++) made.Add((Joints[t], With(Joints[t], new(["Joint", "OutputCase", "CaseType", "StepType", "StepNum", "U1", "U2", "U3", "R1", "R2", "R3"], rows[t]))));
        return made;
    }

    private static List<string[]>[]? Moving(SolvedResults solved, IReadOnlyList<string> cases, Func<bool>? stop)
    {
        var rows = Joints.Select(_ => new List<string[]>()).ToArray();
        var joints = Enumerable.Range(0, solved.Members.JointNames.Count).Select(solved.JointName).ToArray();
        if (cases.Sum(c => (long)solved.RowsOfMotion(c)) * joints.Length > Most) return null;
        foreach (var name in cases)
        {
            if (stop?.Invoke() == true) return null;
            if (solved.MotionRows(name) is not { } each) continue;
            var type = solved.TypeOf(name, EarlySolids.Ritz);
            foreach (var (step, number, five) in each)
                for (var t = 0; t < five.Length; t++)
                    for (var j = 0; j < joints.Length; j++) rows[t].Add([joints[j], name, type, step, number, .. five[t][j].Select(N)]);
        }
        return rows[0].Count == 0 ? null : rows;
    }

    /// <summary>The three tables of the modes. Two hold masses' roots, whose unit is seen only where the files' units are the ones shown, so they are left to the program in others.</summary>
    private static List<(string, TableData)> Modes(SolvedResults solved, IReadOnlyList<string> cases)
    {
        List<string[]> factors = [], taken = [], spectra = [];
        var own = solved.ForceScale == 1 && solved.LengthScale == 1;
        foreach (var name in cases)
        {
            if (solved.ParticipationOf(name) is { } p)
            {
                for (var m = 0; own && m < p.Eigenvalues.Length; m++)
                    factors.Add([name, "Mode", N(m + 1), N(2 * Math.PI / Math.Sqrt(p.Eigenvalues[m])), .. p.Factor.Select(f => N(f[m])), "1", N(p.Eigenvalues[m])]);
                foreach (var (way, still, moving) in p.Taken.Where(t => t.Way <= 3).OrderBy(t => t.Way)) taken.Add([name, "Acceleration", new[] { "UX", "UY", "UZ" }[way - 1], N(100 * still), N(100 * moving)]);
            }
            if (own && solved.AnswersOf(name) is { } s)
                for (var m = 0; m < s.Periods.Length; m++) spectra.Add([name, s.Modal, "Mode", N(m + 1), N(s.Periods[m]), N(s.Damping[m]), .. s.Acc.Select(a => N(a[m])), .. s.Amp.Select(a => N(a[m]))]);
        }
        var made = new List<(string, TableData)>();
        if (factors.Count > 0) made.Add((Factors, new(["OutputCase", "StepType", "StepNum", "Period", "UX", "UY", "UZ", "RX", "RY", "RZ", "ModalMass", "ModalStiff"], factors)));
        if (taken.Count > 0) made.Add((Taken, new(["OutputCase", "ItemType", "Item", "Static", "Dynamic"], taken)));
        if (spectra.Count > 0) made.Add((Spectra, new(["OutputCase", "ModalCase", "StepType", "StepNum", "Period", "DampRatio", "U1Acc", "U2Acc", "U3Acc", "U1Amp", "U2Amp", "U3Amp"], spectra)));
        return made;
    }

    /// <summary>
    /// The pressure an area's springs give back at its corners: the stiffness of the one that stands square to the face, times how far the corner goes that way. Springs along
    /// the face do not count (RS2N). Null when an area has springs of a kind not met yet: on the top face, by a link property, on an area that is not level, several square to it.
    /// </summary>
    internal static TableData? Pressures(SolvedResults solved, StructuralModel model, IReadOnlyList<string> cases, Func<bool>? stop = null)
    {
        static double Number(Dictionary<string, string> r, string field) => double.TryParse(r.GetValueOrDefault(field), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
        var on = new Dictionary<string, (double Stiffness, string Type)>(StringComparer.Ordinal);
        foreach (var a in model.AreaAssigns)
        {
            if (a.Tables?.GetValueOrDefault("Area Spring Assignments") is not { Count: > 0 } springs) continue;
            if (springs.Any(s => s.GetValueOrDefault("Type") != "Simple" || s.GetValueOrDefault("Face") != "Bottom")) return null;
            var square = springs.Where(s => s.GetValueOrDefault("Dir1Type") == "Normal To Face").ToList();
            var along = springs.Except(square).All(s => s.GetValueOrDefault("Dir1Type") == "User Vector" && s.GetValueOrDefault("CoordSys") == "Object Local" && Number(s, "VecZ") == 0);
            var type = model.ShellSections.FirstOrDefault(s => s.Name == a.Section)?.Get("MODELINGTYPE") switch { "ShellThin" => "Shell-Thin", "ShellThick" => "Shell-Thick", _ => null };
            if (square.Count != 1 || square[0].GetValueOrDefault("SimpleType") != "Compression Only" || !along || type is null || !on.TryAdd(a.UniqueName ?? a.Label, (Number(square[0], "Stiffness"), type))) return null;
        }
        if (on.Count == 0) return null;
        var m = solved.Members;
        var objects = SolvedResults.ObjectsOf(m.Shells.Select(s => s.Name).ToList(), always: false);
        var at = Enumerable.Range(0, m.Shells.Count).Where(k => on.ContainsKey(objects[k].Trim())).ToList();
        if (at.Select(k => objects[k].Trim()).Distinct().Count() != on.Count) return null;
        foreach (var k in at)
        {
            // level, its third axis up
            double X(int c, int a) => m.Xyz[3 * m.Shells[k].Joints[c % m.Shells[k].Joints.Length] + a];
            int n = m.Shells[k].Joints.Length; var area = 0.0;
            if (n < 3) return null;
            for (var c = 0; c < n; c++) area += X(c, 0) * X(c + 1, 1) - X(c + 1, 0) * X(c, 1);
            var size = Math.Sqrt(Math.Abs(area));
            if (!(area > 0) || Enumerable.Range(0, n).Any(c => Math.Abs(X(c, 2) - X(0, 2)) > 1e-6 * size)) return null;
        }
        var rows = new List<string[]>();
        foreach (var name in cases)
        {
            if (stop?.Invoke() == true) return null;
            var all = EarlySolids.Worked(solved, name, at.Count, 4, (i, u, _, v) =>
            {
                var (joints, k) = (m.Shells[at[i]].Joints, on[objects[at[i]].Trim()].Stiffness);
                for (var c = 0; c < joints.Length; c++) v[c] = k * u[joints[c]][2];
                return true;
            }, _ => solved.LengthScale);
            if (all is null) continue;
            // a spring that lets go in a nonlinear case has not been seen: such a case is left to the program
            if (solved.TypeOf(name, EarlySolids.Ritz).StartsWith("Non", StringComparison.Ordinal) && all.Any(s => s.Values.Any(v => v.Any(p => p > 0)))) continue;
            if (rows.Count + 4L * at.Count * all.Count > EarlySolids.Most) return null;
            var type = solved.TypeOf(name, EarlySolids.Ritz);
            foreach (var (step, number, values) in all)
                for (var i = 0; i < at.Count; i++)
                    for (var c = 0; c < m.Shells[at[i]].Joints.Length; c++)
                        rows.Add([objects[at[i]], m.Shells[at[i]].Name, on[objects[at[i]].Trim()].Type, solved.JointName(m.Shells[at[i]].Joints[c]), name, type, step, number, N(values[i][c])]);
        }
        return rows.Count == 0 ? null : new(["Area", "AreaElem", "ShellType", "Joint", "OutputCase", "CaseType", "StepType", "StepNum", "Pressure"], rows);
    }
}

internal sealed partial class SolvedResults
{
    /// <summary>A modal case's participation (<see cref="RunResults.GetParticipation"/>); null for another.</summary>
    internal (double[] Eigenvalues, double[][] Factor, List<(int Way, double Static, double Dynamic)> Taken)? ParticipationOf(string loadCase)
    {
        lock (_lock)
            try { return _y.Case(loadCase) is { } c ? _y.GetParticipation(c) : null; }
            finally { _y.Dispose(); }
    }

    /// <summary>What a response spectrum takes of each mode: the function's value and the mode's amount, each of the three ways; null for another load case.</summary>
    internal (string Modal, double[] Periods, double[] Damping, double[][] Acc, double[][] Amp)? AnswersOf(string loadCase)
    {
        lock (_lock)
            try
            {
                if (Parts(loadCase) is not { } s || !_spectra.TryGetValue(loadCase, out var of) || _y.GetModal(s.Modal) is not { } modes) return null;
                var none = new double[s.Modal.Steps];
                double[][] Of(List<double[]> v) => [.. Enumerable.Range(0, 3).Select(d => Enumerable.Range(0, of.Loads.Count).FirstOrDefault(l => of.Loads[l].Direction == d, -1) is >= 0 and var l ? v[l] : none)];
                return (of.Modal, [.. modes.Modes.Select(m => 2 * Math.PI / Math.Sqrt(m.Eigenvalue))], s.Damping, Of(s.Answers), Of(s.Ways));
            }
            finally { _y.Dispose(); }
    }

    /// <summary>How many rows a joint has of a load case in <see cref="MotionRows"/>, at the most.</summary>
    internal int RowsOfMotion(string loadCase) => _y.Case(loadCase) is not { HasResults: true } c ? IsSpectrum(loadCase) ? 1 : HistoryOf(loadCase) is null ? 0 : 2 : c.Kind == RunCaseKind.Modal ? c.Steps : 2;

    /// <summary>
    /// How the joints move in a load case, in the units shown: the absolute displacements, the relative and absolute velocities, and the relative and absolute accelerations, six
    /// values a joint; a set for each mode, or the largest and smallest. Null when it is not worked out.
    ///
    /// A static case has displacements alone. A mode of circular frequency w moves at w times its shape and is accelerated by -w² times it, and a spectrum puts those
    /// together as the shapes. A history has both from its modes, and absolute is what the ground does added: its acceleration, the sum of that by trapezoids, and the sum of
    /// that as if the acceleration went straight from one step to the next (RS2N and RS10 of SAP2000 26.3, 2027-01-01, all to the last digits).
    /// </summary>
    internal List<(string Step, string Number, double[][][] Five)>? MotionRows(string loadCase)
    {
        lock (_lock)
            try
            {
                double[][] Shown(double[][] u, double by = 1) => [.. u.Select(v => v.Select((x, k) => x * by * (k < 3 ? _length : 1)).ToArray())];
                double[][] nothing = Still();
                if (Parts(loadCase) is { } s)
                {
                    if (_y.GetModal(s.Modal) is not { } modes) return null;
                    double[] w = [.. modes.Modes.Select(m => Math.Sqrt(m.Eigenvalue))];
                    double[][] By(Func<int, double> f) => Together(s, part => Shown(Shape("JointDispl", s.Modal, [.. part.Select((x, m) => x * f(m))])));
                    double[][] u = By(_ => 1), v = By(m => w[m]), a = By(m => w[m] * w[m]);
                    return [("Max", "", [u, v, v, a, a])];
                }
                if (_y.Case(loadCase) is not { } c || !c.HasResults && c.Code != 505) return null; // a history has no results of its own but its modes' amounts
                if (c.Kind == RunCaseKind.Modal)
                {
                    if (_y.GetParticipation(c)?.Eigenvalues is not { } ev) return null;
                    return [.. ev.Select((e, m) =>
                    {
                        var u = Joints("JointDispl", c, m);
                        double[][] v = Shown(u, Math.Sqrt(e)), a = Shown(u, -e);
                        return ("Mode", (m + 1).ToString(CultureInfo.InvariantCulture), new[] { Shown(u), v, v, a, a });
                    })];
                }
                if (c.Code == 505)
                {
                    if (HistoryOf(loadCase) is not { Ground: { } ground } h || _y.GetHistory(c, h.Steps, "VelocHist") is not { } speed || _y.GetHistory(c, h.Steps, "AccelHist") is not { } push) return null;
                    var shapes = Enumerable.Range(0, h.Of.Length).Select(m => Shown(Joints("JointDispl", h.Modal, m))).ToArray();
                    // the ground's own way: how it is accelerated, how fast it goes and how far it is, along X, Y and Z
                    double[][] ga = [.. Enumerable.Range(0, 3).Select(k => Enumerable.Range(0, h.Steps).Select(t => _length * ground.Sum(g => g.Way[k] * g.Of[t])).ToArray())], gv = [.. ga.Select(_ => new double[h.Steps])], gd = [.. ga.Select(_ => new double[h.Steps])];
                    for (var k = 0; k < 3; k++)
                        for (var t = 1; t < h.Steps; t++)
                        {
                            gv[k][t] = gv[k][t - 1] + h.Size * (ga[k][t - 1] + ga[k][t]) / 2;
                            gd[k][t] = gd[k][t - 1] + h.Size * gv[k][t - 1] + h.Size * h.Size * (2 * ga[k][t - 1] + ga[k][t]) / 6;
                        }
                    double[][][] high = [.. Enumerable.Range(0, 5).Select(_ => Still())], low = [.. Enumerable.Range(0, 5).Select(_ => Still())];
                    Parallel.For(0, nothing.Length, j =>
                    {
                        for (var k = 0; k < 6; k++)
                            for (var t = 0; t < h.Steps; t++)
                            {
                                double u = 0, v = 0, a = 0;
                                for (var m = 0; m < shapes.Length; m++) { var x = shapes[m][j][k]; u += h.Of[m][t] * x; v += speed.Of[m][t] * x; a += push.Of[m][t] * x; }
                                ReadOnlySpan<double> five = k < 3 ? [u + gd[k][t], v, v + gv[k][t], a, a + ga[k][t]] : [u, v, v, a, a];
                                for (var q = 0; q < 5; q++) { if (t == 0 || five[q] > high[q][j][k]) high[q][j][k] = five[q]; if (t == 0 || five[q] < low[q][j][k]) low[q][j][k] = five[q]; }
                            }
                    });
                    return [("Max", "", high), ("Min", "", low)];
                }
                double[][][] At(double[][] u) => [u, nothing, nothing, nothing, nothing];
                var last = c.Code == 502 && RowsOfNonlinear(c) == 3;
                if (c.Code == 502 && !last && RowsOfNonlinear(c) != 1 || c.Code != 502 && c.Kind is not (RunCaseKind.LinearStatic or RunCaseKind.LinearMultiStep)) return null;
                if (last) return [("Last Step", "", At(Shown(Joints("JointDispl", c, c.Steps - 1))))];
                var steps = Enumerable.Range(0, c.Steps).Select(t => Shown(Joints("JointDispl", c, t))).ToList();
                if (steps.Count == 0) return null;
                if (steps.Count == 1 && c.Code != 502) return [("", "", At(steps[0]))];
                double[][] Ends(Func<double, double, double> f) => steps.Aggregate((a, b) => [.. a.Zip(b, (x, y) => x.Zip(y, f).ToArray())]);
                return [("Max", "", At(Ends(Math.Max))), ("Min", "", At(Ends(Math.Min)))];
            }
            catch (IOException) { return null; }
            finally { _y.Dispose(); }
    }
}
