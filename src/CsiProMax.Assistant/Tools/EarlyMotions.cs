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

    /// <summary>The most rows the joints' tables are made with, each: five of the same size, of some 300 bytes a row, may take a third of the PC's memory; beyond it they are left to the program.</summary>
    internal static long Most { get; set; } = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 3 / (5 * 300);

    private static string N(double v) => v == 0 ? "0" : v.ToString("G15", CultureInfo.InvariantCulture);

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
            Parallel.For(0, Joints.Length, t =>
            {
                foreach (var (step, number, five) in each)
                    for (var j = 0; five[t].Length > 0 && j < joints.Length; j++) { var v = five[t][j]; rows[t].Add([joints[j], name, type, step, number, N(v[0]), N(v[1]), N(v[2]), N(v[3]), N(v[4]), N(v[5])]); }
            });
        }
        return rows[0].Count == 0 ? null : rows;
    }

    /// <summary>The three tables of the modes. Two hold masses' roots, whose unit is seen only where the files' units are the ones shown, so they are left to the program in others.</summary>
    private static List<(string, TableData)> Modes(SolvedResults solved, IReadOnlyList<string> cases)
    {
        List<string[]> factors = [], taken = [], spectra = [];
        bool own = solved.ForceScale == 1 && solved.LengthScale == 1, whole = true;
        foreach (var name in cases)
        {
            if (solved.ParticipationOf(name) is { } p)
            {
                for (var m = 0; own && m < p.Eigenvalues.Length; m++)
                    factors.Add([name, "Mode", N(m + 1), N(2 * Math.PI / Math.Sqrt(p.Eigenvalues[m])), .. p.Factor.Select(f => N(f[m])), "1", N(p.Eigenvalues[m])]);
                // (the links a case of Ritz vectors starts from stand in the program's table under one link's name, RS15: left to it)
                if (p.Taken.Exists(t => t.Mark is not (101 or 102) || t.Mark == 101 && t.Of > solved.Members.Patterns.Count)) { whole = false; continue; }
                foreach (var (_, way, still, moving) in p.Taken.Where(t => t.Mark == 102 && t.Of <= 3).OrderBy(t => t.Of)) taken.Add([name, "Acceleration", new[] { "UX", "UY", "UZ" }[way - 1], N(100 * still), N(100 * moving)]);
                foreach (var (_, pattern, still, moving) in p.Taken.Where(t => t.Mark == 101).OrderBy(t => t.Of)) taken.Add([name, "Load Pattern", solved.Members.Patterns[pattern - 1].Trim(), N(100 * still), N(100 * moving)]);
            }
            if (own && solved.AnswersOf(name) is { } s)
                for (var m = 0; m < s.Periods.Length; m++) spectra.Add([name, s.Modal, "Mode", N(m + 1), N(s.Periods[m]), N(s.Damping[m]), .. s.Acc.Select(a => N(a[m])), .. s.Amp.Select(a => N(a[m]))]);
        }
        var made = new List<(string, TableData)>();
        if (factors.Count > 0) made.Add((Factors, new(["OutputCase", "StepType", "StepNum", "Period", "UX", "UY", "UZ", "RX", "RY", "RZ", "ModalMass", "ModalStiff"], factors)));
        if (whole && taken.Count > 0) made.Add((Taken, new(["OutputCase", "ItemType", "Item", "Static", "Dynamic"], taken)));
        if (spectra.Count > 0) made.Add((Spectra, new(["OutputCase", "ModalCase", "StepType", "StepNum", "Period", "DampRatio", "U1Acc", "U2Acc", "U3Acc", "U1Amp", "U2Amp", "U3Amp"], spectra)));
        return made;
    }

    /// <summary>
    /// The pressure an area's springs give back at its corners: the stiffness of those that stand square to it, added up, times how far the corner goes along its third axis. Which face they
    /// are on and which way they are said to point change nothing, and springs along the face do not count (RS2N and RS15: both faces, level and leaning areas, each
    /// way to give the direction). In a nonlinear case one that only takes compression lets go where the corner goes the way the spring points, which is out of its face
    /// or into it, and one that only takes tension where it goes the other way. Null when an area has springs of a kind not met yet: by a link property, or on a slant to it.
    /// </summary>
    internal static TableData? Pressures(SolvedResults solved, StructuralModel model, IReadOnlyList<string> cases, Func<bool>? stop = null)
    {
        static double Number(Dictionary<string, string> r, string field) => double.TryParse(r.GetValueOrDefault(field), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
        // whether a spring is square to the area or along it; null for one that is not known
        static bool? Square(Dictionary<string, string> s) => s.GetValueOrDefault("Type") != "Simple" ? null : s.GetValueOrDefault("Dir1Type") switch
        {
            "Normal To Face" => true,
            "Object Axes" => s.GetValueOrDefault("Dir") switch { "3" => true, "1" or "2" => false, _ => null },
            "User Vector" when s.GetValueOrDefault("CoordSys") == "Object Local" => Number(s, "VecZ") == 0 ? false : Number(s, "VecX") == 0 && Number(s, "VecY") == 0 ? true : null,
            _ => null,
        };
        // the way along the third axis a corner must go for the spring to hold it: 1 or -1, 0 for both; null where that is not known
        static int? Way(Dictionary<string, string> s)
        {
            if (s.GetValueOrDefault("SimpleType") is "Tension and Compression") return 0;
            if (s.GetValueOrDefault("Dir1Type") != "Normal To Face" || s.GetValueOrDefault("Face") is not ("Top" or "Bottom") || s.GetValueOrDefault("NormalDir") is not ("Inward" or "Outward")) return null;
            var points = (s["Face"] == "Top") == (s["NormalDir"] == "Outward") ? 1 : -1;
            return s.GetValueOrDefault("SimpleType") switch { "Compression Only" => -points, "Tension Only" => points, _ => null };
        }
        var on = new Dictionary<string, (double Stiffness, string Type, List<(double Stiffness, int Way)>? Held)>(StringComparer.Ordinal);
        foreach (var a in model.AreaAssigns)
        {
            if (a.Tables?.GetValueOrDefault("Area Spring Assignments") is not { Count: > 0 } springs) continue;
            var type = model.ShellSections.FirstOrDefault(s => s.Name == a.Section)?.Get("MODELINGTYPE") switch { "ShellThin" => "Shell-Thin", "ShellThick" => "Shell-Thick", _ => null };
            if (type is null || springs.Exists(s => Square(s) is null)) return null;
            var square = springs.Where(s => Square(s) == true).ToList();
            if (!on.TryAdd(a.UniqueName ?? a.Label, (square.Sum(s => Number(s, "Stiffness")), type, square.TrueForAll(s => Way(s) is not null) ? square.ConvertAll(s => (Number(s, "Stiffness"), Way(s)!.Value)) : null))) return null;
        }
        if (on.Count == 0) return null;
        var m = solved.Members;
        var objects = SolvedResults.ObjectsOf(m.Shells.Select(s => s.Name).ToList(), always: false);
        var at = Enumerable.Range(0, m.Shells.Count).Where(k => on.ContainsKey(objects[k].Trim())).ToList();
        if (at.Select(k => objects[k].Trim()).Distinct().Count() != on.Count || at.Exists(k => m.Shells[k].Joints.Length is not (3 or 4))) return null;
        // each one's third axis: square to its two diagonals, up as its joints go round
        var third = at.Select(k =>
        {
            var j = m.Shells[k].Joints;
            double X(int c, int a) => m.Xyz[3 * j[c] + a];
            int from = j.Length == 4 ? 1 : 0, to = j.Length == 4 ? 3 : 2, end = j.Length == 4 ? 2 : 1;
            double[] p = [.. Enumerable.Range(0, 3).Select(a => X(end, a) - X(0, a))], q = [.. Enumerable.Range(0, 3).Select(a => X(to, a) - X(from, a))];
            double[] n = [p[1] * q[2] - p[2] * q[1], p[2] * q[0] - p[0] * q[2], p[0] * q[1] - p[1] * q[0]];
            var size = Math.Sqrt(n.Sum(v => v * v));
            return n.Select(v => v / size).ToArray();
        }).ToList();
        var rows = new List<string[]>();
        foreach (var name in cases)
        {
            if (stop?.Invoke() == true) return null;
            var bent = solved.TypeOf(name, EarlySolids.Ritz) == "NonStatic";
            if (bent && at.Exists(k => on[objects[k].Trim()].Held is null)) continue; // left to the program
            var all = bent ? solved.StepsMoved(name) is { } moved ? Ends(moved) : null : EarlySolids.Worked(solved, name, at.Count, 4, (i, u, _, v) => Work(i, u, v, false), _ => solved.LengthScale);
            if (all is null) continue;
            if (rows.Count + 4L * at.Count * all.Count > EarlySolids.Most) return null;
            var type = solved.TypeOf(name, EarlySolids.Ritz);
            foreach (var (step, number, values) in all)
                for (var i = 0; i < at.Count; i++)
                    for (var c = 0; c < m.Shells[at[i]].Joints.Length; c++)
                        rows.Add([objects[at[i]], m.Shells[at[i]].Name, on[objects[at[i]].Trim()].Type, solved.JointName(m.Shells[at[i]].Joints[c]), name, type, step, number, N(values[i][c])]);
        }
        bool Work(int i, double[][] u, double[] v, bool bent)
        {
            var (joints, n, spring) = (m.Shells[at[i]].Joints, third[i], on[objects[at[i]].Trim()]);
            for (var c = 0; c < joints.Length; c++)
            {
                var far = n[0] * u[joints[c]][0] + n[1] * u[joints[c]][1] + n[2] * u[joints[c]][2];
                v[c] = far * (bent ? spring.Held!.Where(s => s.Way == 0 || s.Way * far > 0).Sum(s => s.Stiffness) : spring.Stiffness);
            }
            return true;
        }
        List<(string Step, string Number, double[][] Values)> Ends((bool Last, IEnumerable<double[][]> Steps) of)
        {
            double[][]? high = null, low = null;
            foreach (var u in of.Steps)
            {
                double[][] v = [.. Enumerable.Range(0, at.Count).Select(double[] (i) => { var one = new double[4]; Work(i, u, one, true); return [.. one.Select(x => x * solved.LengthScale)]; })];
                high = high is null ? v : [.. high.Zip(v, (a, b) => a.Zip(b, Math.Max).ToArray())]; low = low is null ? v : [.. low.Zip(v, (a, b) => a.Zip(b, Math.Min).ToArray())];
            }
            return of.Last ? [("Last Step", "", high!)] : [("Max", "", high!), ("Min", "", low!)];
        }
        return rows.Count == 0 ? null : new(["Area", "AreaElem", "ShellType", "Joint", "OutputCase", "CaseType", "StepType", "StepNum", "Pressure"], rows);
    }
}

internal sealed partial class SolvedResults
{
    /// <summary>A modal case's participation (<see cref="RunResults.GetParticipation"/>); null for another.</summary>
    internal (double[] Eigenvalues, double[][] Factor, List<(int Mark, int Of, double Static, double Dynamic)> Taken)? ParticipationOf(string loadCase)
    {
        lock (_lock)
            try { return _y.Case(loadCase) is { } c ? _y.GetParticipation(c) : null; }
            finally { _y.Dispose(); }
    }

    /// <summary>The joints' movements at every step of a nonlinear static case, in the file's units, or at its last alone where the model's tables show that; null for another case, or when its rows are not known.</summary>
    internal (bool Last, IEnumerable<double[][]> Steps)? StepsMoved(string loadCase)
    {
        if (_y.Case(loadCase) is not { HasResults: true, Code: 502, Steps: > 0 } c || RowsOfNonlinear(c) is not (1 or 3)) return null;
        var last = RowsOfNonlinear(c) == 3;
        lock (_lock)
            try { return (last, Enumerable.Range(last ? c.Steps - 1 : 0, last ? 1 : c.Steps).Select(s => Joints("JointDispl", c, s)).ToList()); }
            finally { _y.Dispose(); }
    }

    /// <summary>What a response spectrum takes of each mode: the function's value and the mode's amount, each of the three ways; null for another load case.</summary>
    internal (string Modal, double[] Periods, double[] Damping, double[][] Acc, double[][] Amp)? AnswersOf(string loadCase)
    {
        lock (_lock)
            try
            {
                if (Parts(loadCase) is not { } s || !_spectra.TryGetValue(loadCase, out var of)) return null;
                var none = new double[s.Modal.Steps];
                double[][] Of(List<double[]> v) => [.. Enumerable.Range(0, 3).Select(d => Enumerable.Range(0, of.Loads.Count).FirstOrDefault(l => of.Loads[l].Direction == d, -1) is >= 0 and var l ? v[l] : none)];
                return (of.Modal, [.. s.Eigenvalues.Select(e => 2 * Math.PI / Math.Sqrt(e))], s.Damping, Of(s.Answers), Of(s.Ways));
            }
            finally { _y.Dispose(); }
    }

    /// <summary>
    /// How fast the ground goes and how far it is at every step of a history, along X, Y and Z, in the file's units: the functions' own straight lines added up exactly, also where
    /// one turns between two steps, starts late or is drawn out by its time factor, and its last value held after its end (LH3 of RS15, SAP2000 26.3, 2027-01-01, to the
    /// last digit shown). Null when the functions do not give what the files have at the steps.
    /// </summary>
    private (double[][] Speed, double[][] Way)? GroundGoes(History h, Timed t)
    {
        double[][] Three() => [new double[h.Steps], new double[h.Steps], new double[h.Steps]];
        double[][] push = Three(), speed = Three(), way = Three();
        foreach (var l in t.Loads.Where(l => l.Way is { Length: 3 }))
        {
            if (_y.FunctionPoints(l.Function) is not { Times.Length: > 1 } f) return null;
            double[] at = [.. f.Times.Select(x => x * l.Slower + l.Arrival)];
            // one that comes late and does not start at 0 climbs there in the last ten-thousandth of a step: the ground then has that much speed already (LH3's upward one)
            double v = at[0] > 0 ? f.Values[0] * t.Size * 1e-4 / 2 : 0, d = 0; var i = 0; // at the function's point i
            for (var s = 0; s < h.Steps; s++)
            {
                var now = s * t.Size;
                if (now < at[0] - 1e-9 * t.Size) continue;
                (double A, double V, double D) To(double time)
                {
                    double by = time - at[i], a = f.Values[i], rise = i + 1 < at.Length ? (f.Values[i + 1] - a) / (at[i + 1] - at[i]) : 0;
                    return (a + rise * by, v + by * (a + rise * by / 2), d + by * (v + by * (a / 2 + rise * by / 6)));
                }
                while (i + 1 < at.Length && at[i + 1] <= now + 1e-9 * t.Size) { if (at[i + 1] > at[i]) (_, v, d) = To(at[i + 1]); i++; }
                var here = To(now);
                for (var k = 0; k < 3; k++) { var by = l.Factor * l.Way![k]; push[k][s] += by * here.A; speed[k][s] += by * here.V; way[k][s] += by * here.D; }
            }
        }
        double[][] own = [.. Enumerable.Range(0, 3).Select(k => Enumerable.Range(0, h.Steps).Select(s => h.Ground!.Sum(g => g.Way[k] * g.Of[s])).ToArray())];
        double most = push.Max(v => v.Max(Math.Abs)), had = own.Max(v => v.Max(Math.Abs));
        if (most == 0) return had == 0 ? (speed, way) : null;
        // the files' unit of length is not the factors', so they are alike but for a scale
        var scale = had / most;
        if (!push.Zip(own).All(p => p.First.Zip(p.Second).All(x => Math.Abs(x.First * scale - x.Second) <= 1e-5 * had))) return null;
        foreach (var v in speed.Concat(way)) for (var s = 0; s < v.Length; s++) v[s] *= scale;
        return (speed, way);
    }

    /// <summary>How many rows a joint has of a load case in <see cref="MotionRows"/>, at the most.</summary>
    internal int RowsOfMotion(string loadCase) => _y.Case(loadCase) is not { HasResults: true } c ? IsSpectrum(loadCase) ? 1 : HistoryOf(loadCase) is null ? 0 : 2 : c.Kind == RunCaseKind.Modal ? c.Steps : 2;

    /// <summary>
    /// How the joints move in a load case, in the units shown: the absolute displacements, the relative and absolute velocities, and the relative and absolute accelerations, six
    /// values a joint (none of a kind that is left to the program); a set for each mode, or the largest and smallest. Null when it is not worked out.
    ///
    /// A static case has displacements alone. A mode of circular frequency w moves at w times its shape and is accelerated by -w² times it, and a spectrum puts those
    /// together as the shapes. A history has both from its modes, and absolute is what the ground does added: its acceleration, and what its functions' straight
    /// lines add up to (<see cref="GroundGoes"/>; RS2N and RS10 of SAP2000 26.3, 2027-01-01, all to the last digits).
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
                    double[] w = [.. s.Eigenvalues.Select(Math.Sqrt)];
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
                    double[][] ga = [.. Enumerable.Range(0, 3).Select(k => Enumerable.Range(0, h.Steps).Select(t => _length * ground.Sum(g => g.Way[k] * g.Of[t])).ToArray())];
                    var goes = GroundGoes(h, _steps[loadCase]);
                    double[][] Met(double[][]? g) => g is null ? [.. ga.Select(_ => new double[h.Steps])] : [.. g.Select(v => v.Select(x => x * _length).ToArray())];
                    double[][] gv = Met(goes?.Speed), gd = Met(goes?.Way);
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
                    // where the functions are not the files', how far and how fast the ground goes is left to the program
                    if (goes is null) foreach (var q in new[] { 0, 2 }) high[q] = low[q] = [];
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
