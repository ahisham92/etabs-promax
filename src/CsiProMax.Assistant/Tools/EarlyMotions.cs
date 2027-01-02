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

    /// <summary>The most rows the joints' tables are made with, each: five of the same size, of some 300 bytes a row, may take a third of the PC's memory; beyond it each is made when it is opened (<see cref="One"/>).</summary>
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
            for (var t = 0; t < Joints.Length; t++) made.Add((Joints[t], With(Joints[t], new(Fields, rows[t]))));
        return made;
    }

    /// <summary>Whether a table is one of the joints' five of a SAP2000 run whose files are still there, so that it can be made when it is opened.</summary>
    internal static bool Serves(string folder, string name) => Joints.Contains(name) && SolvedResults.Of(folder) is { Sap: true };

    /// <summary>
    /// One of the joints' five tables for the load cases and combinations asked, made when it is opened: a large model's five are never held together, and no program
    /// is started for them (gap 76, Ahmed 2027-01-02). Null when one asked cannot be made: the program is then asked as before.
    /// </summary>
    internal static TableData? One(SolvedResults solved, string name, IReadOnlyList<string> every, IReadOnlyList<string> asked, IReadOnlyDictionary<string, Combos.Def> defs)
    {
        var combos = asked.Where(defs.ContainsKey).ToList();
        var needed = new HashSet<string>(asked.Except(combos), StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        void Parts(string combo) { if (seen.Add(combo)) foreach (var p in defs[combo].Parts) if (p.IsCombo && defs.ContainsKey(p.Name)) Parts(p.Name); else needed.Add(p.Name); }
        combos.ForEach(Parts);
        if (needed.Any(c => !every.Contains(c))) return null;
        var (t, rows, joints) = (Array.IndexOf(Joints, name), new List<string[]>(), Enumerable.Range(0, solved.Members.JointNames.Count).Select(solved.JointName).ToArray());
        if (needed.Sum(c => (long)solved.RowsOfMotion(c)) * joints.Length > 5 * Most) return null;
        foreach (var c in every.Where(needed.Contains))
        {
            if (solved.MotionRows(c) is not { } each) return null;
            if (each.Exists(e => e.Five[t].Length == 0))
            {
                if (solved.HasSpeed(c)) return null; // it has them, and they are not worked out here
                continue; // a static case has no velocity, and the program lists none
            }
            var type = solved.TypeOf(c, EarlySolids.Ritz);
            foreach (var (step, number, five) in each) for (var j = 0; j < joints.Length; j++) rows.Add(Row(joints[j], c, type, step, number, five[t][j]));
        }
        var data = new TableData(Fields, rows);
        if (combos.Count == 0) return data;
        var notes = new List<string>();
        data = Combos.WithCombos(data, defs, combos, notes, name);
        return notes.Count > 0 ? null : data with { Rows = data.Rows.Where(r => asked.Contains(r[1])).ToList() };
    }

    private static readonly string[] Fields = ["Joint", "OutputCase", "CaseType", "StepType", "StepNum", "U1", "U2", "U3", "R1", "R2", "R3"];

    private static string[] Row(string joint, string name, string type, string step, string number, double[] v) => [joint, name, type, step, number, N(v[0]), N(v[1]), N(v[2]), N(v[3]), N(v[4]), N(v[5])];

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
                    for (var j = 0; five[t].Length > 0 && j < joints.Length; j++) rows[t].Add(Row(joints[j], name, type, step, number, five[t][j]));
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
                var links = LinkRows(solved, p.Taken);
                if (links is null || p.Taken.Exists(t => t.Mark is not (101 or 102 or 110) || t.Mark == 101 && t.Of > solved.Members.Patterns.Count)) { whole = false; continue; }
                foreach (var (_, way, still, moving) in p.Taken.Where(t => t.Mark == 102 && t.Of <= 3).OrderBy(t => t.Of)) taken.Add([name, "Acceleration", new[] { "UX", "UY", "UZ" }[way - 1], N(100 * still), N(100 * moving)]);
                foreach (var (_, pattern, still, moving) in p.Taken.Where(t => t.Mark == 101).OrderBy(t => t.Of)) taken.Add([name, "Load Pattern", solved.Members.Patterns[pattern - 1].Trim(), N(100 * still), N(100 * moving)]);
                foreach (var (item, still, moving) in links) taken.Add([name, "Link", item, N(100 * still), N(100 * moving)]);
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
    /// The rows of the links a case of Ritz vectors starts from: six for every link of the analysis model from the first that holds one way along its axis, a gap or a hook,
    /// drawn or of an area's springs. The files have those only; the program's table gives every other link after it the numbers of the last of them before it, and the name of the last
    /// drawn one (RS15 and RS20, SAP2000 26.3, 2027-01-01: 33 and 91 links). Empty when the case starts from none; null when they do not fit.
    /// </summary>
    private static List<(string Item, double Static, double Dynamic)>? LinkRows(SolvedResults solved, List<(int Mark, int Of, double Static, double Dynamic)> taken)
    {
        var own = taken.Where(t => t.Mark == 110).OrderBy(t => t.Of).ToList();
        if (own.Count == 0) return [];
        if (solved.LinksOf() is not { } links || links.Count(l => l.OneWay) != own.Count || own.Where((t, k) => t.Of != k + 1).Any()) return null;
        var made = new List<(string, double, double)>();
        int first = links.FindIndex(l => l.OneWay), met = 0;
        var name = "";
        for (int k = first, named = 0; k < links.Count; k++)
        {
            for (; named <= k; named++) if (!links[named].Name.StartsWith('~')) name = links[named].Name.Trim();
            if (links[k].OneWay) met++;
            if (name.Length == 0) return null; // no drawn link: what the program writes then was not seen
            var (_, _, still, moving) = own[met - 1];
            foreach (var way in new[] { "U1", "U2", "U3", "R1", "R2", "R3" }) made.Add(($"{name} ({way})", still, moving));
        }
        return made;
    }

    /// <summary>A spring of an area at its corners: what a corner's movement gives of pressure along X, Y and Z, and the way along D it must go for the spring to hold (1 or -1, 0 for both; null where that is not known).</summary>
    private sealed record Held(double[] Gives, double[] D, int? Way)
    {
        /// <summary>
        /// What it gives more where a case bends the structure's own shape (P-delta), for each unit of its movement along D and of the corner's turn: half its force, turned with the
        /// corner, of a link the force along it alone. 0 for a spring square to the area (T1 to T3 and U4 of RS20, SAP2000 26.3, 2027-01-01).
        /// </summary>
        public double[] Turned { get; init; } = [0, 0, 0];
    }

    /// <summary>
    /// A spring of an area, whose own axes are the rows of <paramref name="axes"/>. A simple one is stiff along its own direction alone, and the pressure is the part of it square to the area.
    /// One by a link property has the link's stiffness along its three axes, for an area of the property's DefArea: the first along the spring, the second in the upright plane through it,
    /// upward, the third square to both, turned by the spring's angle. In a nonlinear case one that only takes compression lets go where the corner goes the way the spring points, which is
    /// out of its face or into it, or along its direction as given; one that only takes tension where it goes the other way; a gap as one that only takes compression. All fitted to SAP2000
    /// 26.3's own pressures to the last digit (RS2N, RS15, RS20 and RS26, 2027-01-01). Null for a spring of a kind not met yet.
    /// </summary>
    private static Held[]? SpringsOf(Dictionary<string, string> s, StructuralModel model, double[] axes, double[] n)
    {
        static double Number(Dictionary<string, string> r, string field) => double.TryParse(r.GetValueOrDefault(field), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
        static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
        static double[] Cross(double[] a, double[] b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
        static double[] One(double[] v) { var size = Math.Sqrt(Dot(v, v)); return [.. v.Select(x => x / size)]; }
        static double[] Times(double k, double[] v) => [.. v.Select(x => k * x)];
        static double[] Plus(double[] a, double[] b) => [.. a.Zip(b, (x, y) => x + y)];

        double[]? d = null;
        int? holds = null; // the way along D a spring that only takes compression holds
        switch (s.GetValueOrDefault("Dir1Type"))
        {
            case "Normal To Face":
                d = n;
                if (s.GetValueOrDefault("Face") is "Top" or "Bottom" && s.GetValueOrDefault("NormalDir") is "Inward" or "Outward") holds = (s["Face"] == "Top") == (s["NormalDir"] == "Outward") ? -1 : 1;
                break;
            case "Object Axes" when s.GetValueOrDefault("Dir") is "1" or "2" or "3":
                d = axes[((s["Dir"][0] - '1') * 3)..((s["Dir"][0] - '0') * 3)];
                holds = -1; // (along 1 or 2 it gives something square to the area only as it turns with the corner: G5 of RS26)
                break;
            case "User Vector" when s.GetValueOrDefault("CoordSys") is "Object Local" or "GLOBAL":
                double[] v = [Number(s, "VecX"), Number(s, "VecY"), Number(s, "VecZ")];
                if (Dot(v, v) == 0) return null;
                d = One(s["CoordSys"] == "GLOBAL" ? v : [.. Enumerable.Range(0, 3).Select(k => v[0] * axes[k] + v[1] * axes[3 + k] + v[2] * axes[6 + k])]);
                holds = -1;
                break;
        }
        if (d is null) return null;
        if (s.GetValueOrDefault("Type") == "Simple")
            return [new(Times(Number(s, "Stiffness") * Dot(d, n), d), d, s.GetValueOrDefault("SimpleType") switch { "Tension and Compression" => 0, "Compression Only" => holds, "Tension Only" => -holds, _ => null }) { Turned = Times(Number(s, "Stiffness") / 2, Cross(d, n)) }];
        if (s.GetValueOrDefault("Type") != "Link Property" || s.GetValueOrDefault("LinkProp") is not { Length: > 0 } link) return null;

        const string tables = "Link Property Definitions ";
        List<Dictionary<string, string>> Of(Func<string, bool> table) => [.. (model.DefinitionTables ?? []).Where(t => t.Key.StartsWith(tables, StringComparison.OrdinalIgnoreCase) && table(t.Key)).SelectMany(t => t.Value).Where(r => r.GetValueOrDefault("Link") == link)];
        static bool General(string table) => table.EndsWith("- General", StringComparison.OrdinalIgnoreCase);
        if (Of(General) is not [var of] || of.GetValueOrDefault("StiffLOpt") is { } from && from != "Effective from Zero" || Number(of, "DefArea") is not (> 0 and var area)) return null;
        var ways = Of(t => !General(t)).Where(r => r.GetValueOrDefault("DOF") is "U1" or "U2" or "U3").ToList();
        if (ways.Count == 0 || ways.Exists(r => r.GetValueOrDefault("Fixed") != "No") || ways.GroupBy(r => r["DOF"]).Any(g => g.Count() > 1)) return null;
        double K(string dof) => ways.Find(r => r["DOF"] == dof) is { } r ? Number(r, "TransKE") / area : 0;
        double k1 = K("U1"), k2 = K("U2"), k3 = K("U3");
        int? way = of.GetValueOrDefault("LinkType") switch
        {
            "Linear" => 0,
            "Gap" when ways.Find(r => r["DOF"] == "U1") is { } u1 && u1.GetValueOrDefault("NonLinear") == "Yes" && Number(u1, "TransK") == Number(u1, "TransKE") && Number(u1, "TransOpen") == 0 => holds,
            _ => null,
        };
        var gives = Times(k1 * Dot(n, d), d);
        if (Math.Abs(Dot(n, d)) > 1 - 1e-12) return [new(gives, d, way)]; // square to the area: turning with the corner takes nothing off
        // where the spring itself is upright its second axis lies along X, whether it points up or down
        var upright = Math.Abs(d[2]) > 1 - 1e-9;
        double[] third = One(Cross(d, upright ? [1, 0, 0] : [0, 0, 1])), second = Cross(third, d);
        third = Cross(d, second);
        var (sin, cos) = Math.SinCos(Number(s, "Axis2Angle") * Math.PI / 180);
        double[] d2 = Plus(Times(cos, second), Times(sin, third)), d3 = Cross(d, d2);
        // a gap lets go along itself only: what it is stiff across stays (RS26)
        return [new(gives, d, way) { Turned = Times(k1 / 2, Cross(d, n)) }, new(Plus(Times(k2 * Dot(n, d2), d2), Times(k3 * Dot(n, d3), d3)), d, 0)];
    }

    /// <summary>
    /// The pressure an area's springs give back at its corners: what each of them gives of the corner's movement (<see cref="SpringsOf"/>), added up; which face they are on changes nothing in a
    /// linear case. Null when an area has springs of a kind not met yet.
    /// </summary>
    internal static TableData? Pressures(SolvedResults solved, StructuralModel model, IReadOnlyList<string> cases, Func<bool>? stop = null)
    {
        var on = new Dictionary<string, (string Type, List<Dictionary<string, string>> Springs)>(StringComparer.Ordinal);
        var flat = solved.Members.Planes.Select(p => p.Name.Trim()).ToHashSet(StringComparer.Ordinal);
        foreach (var a in model.AreaAssigns)
        {
            if (a.Tables?.GetValueOrDefault("Area Spring Assignments") is not { Count: > 0 } springs) continue;
            var type = model.ShellSections.FirstOrDefault(s => s.Name == a.Section)?.Get("MODELINGTYPE") switch { "ShellThin" => "Shell-Thin", "ShellThick" => "Shell-Thick", _ => null };
            if (flat.Contains(a.UniqueName ?? a.Label)) continue; // (a plane on a spring has no row in this table: PK2 of RS26, SAP2000 26.3, 2027-01-01)
            if (type is null || !on.TryAdd(a.UniqueName ?? a.Label, (type, [.. springs]))) return null;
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
        var held = new List<Held[]>();
        for (var i = 0; i < at.Count; i++)
        {
            var own = on[objects[at[i]].Trim()].Springs.ConvertAll(s => SpringsOf(s, model, m.Shells[at[i]].Axes ?? [1, 0, 0, 0, 1, 0, 0, 0, 1], third[i]));
            if (own.Contains(null)) return null;
            held.Add([.. own.SelectMany(h => h!).Where(h => h.Gives.Any(v => Math.Abs(v) > 0))]);
        }
        var rows = new List<string[]>();
        foreach (var name in cases)
        {
            if (stop?.Invoke() == true) return null;
            var bent = solved.TypeOf(name, EarlySolids.Ritz) == "NonStatic";
            var (shape, late) = bent ? solved.BendsShape(name) : default;
            if (late && held.Exists(h => h.Any(s => s.Turned.Any(v => Math.Abs(v) > 1e-9 * s.Gives.Max(Math.Abs))))) continue; // what it had turned by before counts otherwise, not seen
            if (bent && held.Exists(h => h.Any(s => s.Way is null))) continue; // left to the program
            var all = bent ? solved.StepsMoved(name) is { } moved ? Ends(moved, shape) : null : EarlySolids.Worked(solved, name, at.Count, 4, (i, u, _, v) => Work(i, u, v, false, false), _ => solved.LengthScale);
            if (all is null) continue;
            if (rows.Count + 4L * at.Count * all.Count > EarlySolids.Most) return null;
            var type = solved.TypeOf(name, EarlySolids.Ritz);
            foreach (var (step, number, values) in all)
                for (var i = 0; i < at.Count; i++)
                    for (var c = 0; c < m.Shells[at[i]].Joints.Length; c++)
                        rows.Add([objects[at[i]], m.Shells[at[i]].Name, on[objects[at[i]].Trim()].Type, solved.JointName(m.Shells[at[i]].Joints[c]), name, type, step, number, N(values[i][c])]);
        }
        bool Work(int i, double[][] u, double[] v, bool bent, bool shape)
        {
            var joints = m.Shells[at[i]].Joints;
            for (var c = 0; c < joints.Length; c++)
            {
                v[c] = 0;
                var far = u[joints[c]];
                foreach (var s in held[i])
                {
                    var along = s.D[0] * far[0] + s.D[1] * far[1] + s.D[2] * far[2];
                    if (bent && s.Way != 0 && !(s.Way * along > 0)) continue;
                    v[c] += s.Gives[0] * far[0] + s.Gives[1] * far[1] + s.Gives[2] * far[2];
                    if (shape) v[c] += along * (s.Turned[0] * far[3] + s.Turned[1] * far[4] + s.Turned[2] * far[5]);
                }
            }
            return true;
        }
        List<(string Step, string Number, double[][] Values)> Ends((bool Last, IEnumerable<double[][]> Steps) of, bool shape)
        {
            double[][]? high = null, low = null;
            foreach (var u in of.Steps)
            {
                double[][] v = [.. Enumerable.Range(0, at.Count).Select(double[] (i) => { var one = new double[4]; Work(i, u, one, true, shape); return [.. one.Select(x => x * solved.LengthScale)]; })];
                high = high is null ? v : [.. high.Zip(v, (a, b) => a.Zip(b, Math.Max).ToArray())]; low = low is null ? v : [.. low.Zip(v, (a, b) => a.Zip(b, Math.Min).ToArray())];
            }
            return of.Last ? [("Last Step", "", high!)] : [("Max", "", high!), ("Min", "", low!)];
        }
        return rows.Count == 0 ? null : new(["Area", "AreaElem", "ShellType", "Joint", "OutputCase", "CaseType", "StepType", "StepNum", "Pressure"], rows);
    }
}

internal sealed partial class SolvedResults
{
    /// <summary>Whether a nonlinear case takes the structure's own movement into account (P-delta), and whether it began that after another case had moved it.</summary>
    internal (bool Shape, bool Late) BendsShape(string loadCase) => NonlinearOf(loadCase) is { Geometric: true } n ? (true, n.From is not null) : default;

    /// <summary>The links of the analysis model in the files' order; null when they are not read.</summary>
    internal List<SolvedMembers.Link>? LinksOf()
    {
        lock (_lock)
            try { return _y.Links?.ToList(); }
            finally { _y.Dispose(); }
    }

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

    /// <summary>Whether a load case has velocities and accelerations: the modes, a spectrum or a history.</summary>
    internal bool HasSpeed(string loadCase) => IsModes(loadCase) || IsSpectrum(loadCase) || HistoryOf(loadCase) is not null;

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
                double[][] Shown(double[][] u, double by = 1) => [.. u.Select((v, j) => _m.Shown(j, v).Select((x, k) => x * by * (k < 3 ? _length : 1)).ToArray())];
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
                    // along a joint's own axes where it has them
                    double Ground(double[][] of, int j, int k, int t) => _m.JointAxes.TryGetValue(j, out var r) ? r[3 * k] * of[0][t] + r[3 * k + 1] * of[1][t] + r[3 * k + 2] * of[2][t] : of[k][t];
                    // a support that is moved goes as its function does between the steps on either side of each
                    if (!MovesKnown(h)) return null;
                    var timed = _steps[loadCase];
                    double? Next(string pattern) // how much of it there is a step after the last
                    {
                        var sum = 0.0;
                        foreach (var l in timed.Loads.Where(l => l.Way is { Length: 0 } && l.Pattern == pattern))
                            if (_y.FunctionPoints(l.Function) is { Times.Length: > 1 } f) sum += l.Factor * ValueAt(f.Times, f.Values, (h.Steps * timed.Size - l.Arrival) / l.Slower, _sap); else return null;
                        return sum;
                    }
                    var carried = Moving(h).Select(l => (Shape: Shown(l.Shape), Of: (double?[])[0, .. l.Of.Select(x => (double?)x), Next(l.Pattern)])).ToList();
                    if (carried.Exists(l => l.Of[^1] is null)) return null;
                    double size = timed.Size;
                    double[][][] high = [.. Enumerable.Range(0, 5).Select(_ => Still())], low = [.. Enumerable.Range(0, 5).Select(_ => Still())];
                    Parallel.For(0, nothing.Length, j =>
                    {
                        for (var k = 0; k < 6; k++)
                            for (var t = 0; t < h.Steps; t++)
                            {
                                double u = 0, v = 0, a = 0;
                                for (var m = 0; m < shapes.Length; m++) { var x = shapes[m][j][k]; u += h.Of[m][t] * x; v += speed.Of[m][t] * x; a += push.Of[m][t] * x; }
                                foreach (var (shape, of) in carried)
                                {
                                    if (shape[j][k] is not (not 0 and var x)) continue;
                                    double was = of[t]!.Value, now = of[t + 1]!.Value, next = of[t + 2]!.Value;
                                    u += now * x; v += (next - was) / (2 * size) * x; a += (next - 2 * now + was) / (size * size) * x;
                                }
                                ReadOnlySpan<double> five = k < 3 ? [u + Ground(gd, j, k, t), v, v + Ground(gv, j, k, t), a, a + Ground(ga, j, k, t)] : [u, v, v, a, a];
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
