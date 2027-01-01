using System.Globalization;
using CsiProMax.Assistant.Etabs;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// ETABS's four tables of what a cut through many members carries, made from the result files alone: "Pier Forces", "Spandrel Forces",
/// "Integrated Wall Reactions" and "Story Forces".
///
/// Why (Ahmed 2026-12-31: "for large models what I need is that it takes seconds to return with the results"): ETABS takes from half a minute
/// to several minutes for each of them on the large building. Each is a sum of the forces the elements put on their joints, which are worked
/// out from the displacements anyway (<see cref="SolvedResults"/>). They say "not proven yet", and ETABS's own table takes their place when it is read.
///
/// The rules, read from ETABS 23.2's own tables of two small models with walls, a beam as a spandrel, side loads and modes
/// (2026-12-31: 576 values of piers, 144 of wall reactions, 288 of stories, and every row of the spandrels, none different):
/// a pier's or spandrel's axis 1 goes along it (up; or from left to right), axis 2 along the wall in plan (or up), and 3 is 1 x 2. At its top (or right) end
/// P, V2, V3 and T are the sums along those axes, M2 is minus the moment about 2 and M3 the moment about 3; at the bottom (or left) all six are
/// the opposite. Moments are about the middle of the section there. The middle is that of the walls' edges, each by its length and thickness, and the
/// axis that of the longest wall (137 piers of the large building, 2026-12-31). A story's are about the origin, at the level it is cut.
/// </summary>
internal static class EarlyMembers
{
    /// <summary>The names of the tables, for the notes.</summary>
    internal static readonly string[] Names = ["Pier Forces", "Spandrel Forces", "Integrated Wall Reactions", "Story Forces"];

    private const int ModesListed = 12;

    /// <summary>A place where members are cut: whose joint forces are added up, about where, and how the six sums become the table's values.</summary>
    private sealed record Cut(string[] Who, string Location, string[] After, List<(int Element, int Corner, double X, double Y, double Z)> At, Func<double[], double[]> As);

    /// <summary>A vertical area of the model with its labels, in the units shown.</summary>
    private sealed record Wall(string Story, string Label, string Pier, double Thick, (double X, double Y) A, (double X, double Y) B, double Low, double High, IReadOnlyList<(double X, double Y, double Z)> Corners)
    {
        public double Long => Math.Sqrt((B.X - A.X) * (B.X - A.X) + (B.Y - A.Y) * (B.Y - A.Y));
        public List<int> Elements { get; } = [];
        public bool Whole { get; set; } = true;
    }

    /// <summary>The tables of the load cases; the combinations are built from them as every sum table's are.</summary>
    /// <param name="levels">Each story's name and level from the top down, with the base last, in the units shown.</param>
    /// <param name="stop">No more is wanted.</param>
    /// <param name="shears">Filled with each story's six forces at its top and its bottom, step by step, for "Story Stiffness".</param>
    /// <param name="steps">Given the rows of each step of the load cases of several (<see cref="StepRows"/>), by table; they are not among the
    /// tables' own rows, as a combination is built from a load case's largest and smallest.</param>
    internal static List<(string Name, TableData Data)> Make(SolvedResults solved, OfflineEtabs model, IReadOnlyList<string> cases, IReadOnlyList<(string Name, double Z)> levels, IReadOnlySet<string> ritz, Func<bool>? stop = null, Dictionary<(string Case, int Step), double[]?[]>? shears = null, Dictionary<string, List<string[]>>? steps = null)
    {
        List<(string, TableData)> tables = [];
        if (levels.Count < 2) return tables;
        var unit = solved.LengthScale;
        var near = 1e-3 * Math.Max(1, unit < 0.1 ? 1 : unit); // a millimetre, or a unit's thousandth
        double X(int joint) => solved.Members.Xyz[3 * joint] * unit;
        double Y(int joint) => solved.Members.Xyz[3 * joint + 1] * unit;
        double Z(int joint) => solved.Members.Xyz[3 * joint + 2] * unit;
        near = Math.Max(near, 2e-6 * levels.Max(l => Math.Abs(l.Z)));

        // The walls of the model, and the shell elements that stand in each.
        var walls = Walls(model, near);
        var shells = solved.Members.Shells;
        var standing = new List<int>();
        for (var k = 0; k < shells.Count; k++) if (Upright(shells[k].Joints)) standing.Add(k);
        bool Upright(int[] j)
        {
            // across: the normal of a wall lies in plan
            double ax = X(j[2]) - X(j[0]), ay = Y(j[2]) - Y(j[0]), az = Z(j[2]) - Z(j[0]), bx = X(j[^1]) - X(j[1]), by = Y(j[^1]) - Y(j[1]), bz = Z(j[^1]) - Z(j[1]);
            if (j.Length == 3) (bx, by, bz) = (X(j[1]) - X(j[0]), Y(j[1]) - Y(j[0]), Z(j[1]) - Z(j[0]));
            double nx = ay * bz - az * by, ny = az * bx - ax * bz, nz = ax * by - ay * bx;
            return Math.Abs(nz) <= 1e-3 * Math.Sqrt(nx * nx + ny * ny + nz * nz);
        }
        foreach (var k in standing)
        {
            var j = shells[k].Joints;
            double x = j.Average(X), y = j.Average(Y), z = j.Average(Z);
            var at = walls.Where(w => z > w.Low && z < w.High && Off(w, x, y) <= near).Take(2).ToList();
            foreach (var w in at) { w.Elements.Add(k); if (at.Count > 1) w.Whole = false; } // two walls in one place: whose it is cannot be told
        }

        // The elements whose joint forces are wanted, each once: the frames, then the shells.
        List<int> frameList = [], shellList = [];
        Dictionary<int, int> frameAt = [], shellAt = [];
        int F(int k) { if (!frameAt.TryGetValue(k, out var at)) { frameAt[k] = at = frameList.Count; frameList.Add(k); } return at; }
        int S(int k) { if (!shellAt.TryGetValue(k, out var at)) { shellAt[k] = at = shellList.Count; shellList.Add(k); } return ~at; }

        var piers = Piers(); var spandrels = Spandrels(); var reactions = Reactions(); var stories = Stories();
        if (piers.Count + spandrels.Count + reactions.Count + stories.Count == 0) return tables;

        var sets = new[] { piers, spandrels, reactions, stories };
        var values = new Dictionary<(int Case, string Type, string Number), double[]?[][]>();
        var order = new List<(int Case, string Type, string Number)>();
        for (var c = 0; c < cases.Count; c++)
        {
            if (stop?.Invoke() == true) return [];
            if (solved.IsSpectrum(cases[c]) && solved.HasEndForcesOfModes(cases[c]))
            {
                // each sum of one part of the spectrum, six columns to a cut; an empty column for a cut that is not worked out
                var sums = solved.SpectrumSums(cases[c], frameList, shellList, forces => [.. sets.SelectMany(set => set.AsParallel().AsOrdered().Select(cut => Sum(cut, forces, frameList.Count) ?? []))]);
                var at = 0;
                values[(c, "Max", "")] = [.. sets.Select(set => { var own = sums[at..(at + set.Count)].Select(v => v.Length == 0 ? null : v).ToArray(); at += set.Count; return own; })];
                order.Add((c, "Max", ""));
                continue;
            }
            if (solved.HistoryOf(cases[c]) is { } history && solved.HasEndForcesOfModes(cases[c]))
            {
                double[]?[][]? most = null, least = null;
                var listed = steps is not null && StepRows.Few(history.Steps, sets.Sum(set => set.Count));
                var step = 0;
                foreach (var sums in solved.HistorySums(cases[c], frameList, shellList, forces => [.. sets.SelectMany(set => set.AsParallel().AsOrdered().Select(cut => Sum(cut, forces, frameList.Count) ?? []))]))
                {
                    if (stop?.Invoke() == true) return [];
                    var at = 0;
                    double[]?[][] of = [.. sets.Select(set => { var own = sums[at..(at + set.Count)].Select(v => v.Length == 0 ? null : v).ToArray(); at += set.Count; return own; })];
                    if (listed) { var key = (c, StepRows.Type, solved.StepName(cases[c], step).ToString("G10", CultureInfo.InvariantCulture)); order.Add(key); values[key] = of; }
                    most = most is null ? of : Both(most, of, Math.Max); least = least is null ? of : Both(least, of, Math.Min);
                    step++;
                }
                foreach (var (type, v) in new[] { ("Max", most!), ("Min", least!) }) { order.Add((c, type, "")); values[(c, type, "")] = v; }
                continue;
            }
            if (solved.NonlinearSteps(cases[c]) is > 0 and var kept)
            {
                // what ETABS lists of it by itself (its largest and smallest, or its last step) is the model's own choice: only the steps are made
                if (steps is null || !StepRows.Few(kept, sets.Sum(set => set.Count))) continue;
                for (var s = 0; s < kept; s++)
                {
                    if (stop?.Invoke() == true) return [];
                    var forces = solved.NonlinearForces(cases[c], s, frameList, shellList);
                    var key = (c, StepRows.Type, solved.StepName(cases[c], s).ToString("G10", CultureInfo.InvariantCulture));
                    order.Add(key); values[key] = [.. sets.Select(set => set.AsParallel().AsOrdered().Select(cut => Sum(cut, forces, frameList.Count)).ToArray())];
                }
                continue;
            }
            if (!solved.HasEndForces(cases[c])) continue; // nonlinear cases come with ETABS's own table
            var modes = solved.IsModes(cases[c]);
            var count = modes ? Math.Min(ModesListed, solved.ModesOfCase(cases[c])) : Math.Max(1, solved.StepsOfCase(cases[c]));
            double[]?[][]? max = null, min = null;
            for (var s = 0; s < count; s++)
            {
                var forces = solved.EndForces(cases[c], s, frameList, shellList);
                var of = sets.Select(set => set.AsParallel().AsOrdered().Select(cut => Sum(cut, forces, frameList.Count)).ToArray()).ToArray();
                if (!modes && shears is not null) shears[(cases[c], s)] = of[3];
                if (modes || count == 1) { var key = (c, modes ? "Mode" : "", modes ? (s + 1).ToString(CultureInfo.InvariantCulture) : ""); order.Add(key); values[key] = of; continue; }
                if (steps is not null) { var key = (c, StepRows.Type, (s + 1).ToString(CultureInfo.InvariantCulture)); order.Add(key); values[key] = of; }
                max = max is null ? of : Both(max, of, Math.Max); min = min is null ? of : Both(min, of, Math.Min);
            }
            if (max is not null) foreach (var (type, v) in new[] { ("Max", max), ("Min", min!) }) { order.Add((c, type, "")); values[(c, type, "")] = v; }
        }

        string[] when = ["OutputCase", "CaseType", "StepType", "StepNumber"], six = ["P", "V2", "V3", "T", "M2", "M3"];
        Add(0, ["Story", "Pier", .. when, "Location", .. six]);
        Add(1, ["Story", "Spandrel", .. when, "Location", .. six]);
        Add(2, ["Story", "WallBay", "UniqueName", .. when, "FX", "FY", "FZ", "MX", "MY", "MZ", "globalX", "globalY", "globalZ"]);
        Add(3, ["Story", .. when, "Location", "P", "VX", "VY", "T", "MX", "MY"]);
        return tables;

        void Add(int set, string[] fields)
        {
            var cuts = sets[set];
            // a member that is not worked out in one load case is left out in all, so a combination never lacks a part of it
            var missing = Enumerable.Range(0, cuts.Count).Where(i => order.Any(k => values[k][set][i] is null)).Select(i => string.Join("\t", cuts[i].Who)).ToHashSet();
            if (set == 3 && missing.Count > 0) return; // a story's sum needs all its members, and the building all its stories
            List<string[]> rows = [], each = [];
            for (var i = 0; i < cuts.Count;)
            {
                var to = i + 1;
                while (to < cuts.Count && cuts[to].Who.SequenceEqual(cuts[i].Who)) to++;
                if (!missing.Contains(string.Join("\t", cuts[i].Who)))
                    foreach (var key in order)
                        for (var k = i; k < to; k++)
                            (key.Type == StepRows.Type ? each : rows).Add([.. cuts[k].Who, cases[key.Case], solved.TypeOf(cases[key.Case], ritz), key.Type, key.Number,
                                .. cuts[k].Location.Length > 0 ? new[] { cuts[k].Location } : [], .. values[key][set][k]!.Select(Shown), .. cuts[k].After]);
                i = to;
            }
            if (rows.Count > 0) tables.Add((Names[set], new(fields, rows)));
            if (each.Count > 0) steps![Names[set]] = each;
        }

        // Walls with a pier label: cut at the levels of the story's top and bottom.
        List<Cut> Piers()
        {
            var cuts = new List<Cut>();
            var withFrames = model.WallLabels().Where(l => l.Type == "f" && l.Pier.Length > 0).Select(l => l.Pier).ToHashSet(StringComparer.Ordinal); // columns in a pier: not seen in ETABS yet
            for (var i = 0; i + 1 < levels.Count; i++)
                foreach (var pier in walls.Where(w => w.Pier.Length > 0 && w.Story == levels[i].Name && !withFrames.Contains(w.Pier)).GroupBy(w => w.Pier).OrderBy(g => g.Key, StringComparer.Ordinal))
                {
                    var most = pier.MaxBy(w => w.Long)!;
                    if (most.Long <= near || pier.Any(w => !w.Whole || w.Elements.Count == 0 || w.Thick <= 0)) continue;
                    double ex = (most.B.X - most.A.X) / most.Long, ey = (most.B.Y - most.A.Y) / most.Long;
                    if (ex < -1e-9 || Math.Abs(ex) <= 1e-9 && ey < 0) (ex, ey) = (-ex, -ey); // ETABS's angle goes from -90 to 90
                    var axes = new[] { new[] { 0, 0, 1.0 }, [ex, ey, 0], [-ey, ex, 0] };
                    var pair = new List<Cut>();
                    foreach (var (where, z, sign) in new[] { ("Top", levels[i].Z, 1), ("Bottom", levels[i + 1].Z, -1) })
                    {
                        double all = 0, mx = 0, my = 0;
                        foreach (var w in pier)
                        {
                            var edge = w.Corners.Where(c => Math.Abs(c.Z - z) <= near).ToList();
                            if (edge.Count < 2) continue;
                            var (a, b) = Ends(edge);
                            var by = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y)) * w.Thick;
                            all += by; mx += by * (a.X + b.X) / 2; my += by * (a.Y + b.Y) / 2;
                        }
                        if (all <= 0) break;
                        pair.Add(new([levels[i].Name, pier.Key], where, [], Joints(pier.SelectMany(w => w.Elements), z, mx / all, my / all), v => Along(v, axes, sign)));
                    }
                    if (pair.Count == 2) cuts.AddRange(pair);
                }
            return cuts;
        }

        // Beams with a spandrel label, cut at their two ends. Walls with one have not been seen in ETABS yet, nor beams with a length off at an end.
        List<Cut> Spandrels()
        {
            var labels = model.WallLabels().Where(l => l.Spandrel.Length > 0).ToList();
            if (labels.Count == 0) return [];
            var names = labels.Where(l => l.Type == "f").ToDictionary(l => l.Name, l => l.Spandrel, StringComparer.Ordinal);
            var areas = labels.Where(l => l.Type == "a").Select(l => l.Spandrel).ToHashSet(StringComparer.Ordinal);
            var frames = solved.Members.Frames;
            var cuts = new List<Cut>();
            foreach (var group in model.Frames().Where(f => names.ContainsKey(f.Name)).GroupBy(f => (f.Story, Label: names[f.Name])).OrderBy(g => levels.ToList().FindIndex(l => l.Name == g.Key.Story)).ThenBy(g => g.Key.Label, StringComparer.Ordinal))
            {
                if (group.Count() != 1 || areas.Contains(group.Key.Label)) continue;
                var f = group.First();
                var (a, b) = ((X: f.X1, Y: f.Y1, Z: f.Z1), (X: f.X2, Y: f.Y2, Z: f.Z2));
                double dx = b.X - a.X, dy = b.Y - a.Y, length = Math.Sqrt(dx * dx + dy * dy);
                if (length <= near || Math.Abs(a.Z - b.Z) > near) continue;
                if (dx < -1e-9 * length || Math.Abs(dx) <= 1e-9 * length && dy < 0) (a, b, dx, dy) = (b, a, -dx, -dy);
                double ex = dx / length, ey = dy / length;
                bool On(int j) => Math.Abs(Z(j) - a.Z) <= near && (X(j) - a.X) * ex + (Y(j) - a.Y) * ey is var t && t >= -near && t <= length + near && Math.Abs((X(j) - a.X) * ey - (Y(j) - a.Y) * ex) <= near;
                var mine = Enumerable.Range(0, frames.Count).Where(k => On(frames[k].Frame.I) && On(frames[k].Frame.J)).ToList();
                if (mine.Count == 0 || mine.Any(k => frames[k].Frame.OffsetI != 0 || frames[k].Frame.OffsetJ != 0)) continue;
                var axes = new[] { new[] { ex, ey, 0 }, [0, 0, 1.0], [ey, -ex, 0] };
                var pair = new List<Cut>();
                foreach (var (where, end, sign) in new[] { ("Left", a, -1), ("Right", b, 1) })
                {
                    var at = new List<(int, int, double, double, double)>();
                    foreach (var k in mine) foreach (var (j, corner) in new[] { (frames[k].Frame.I, 0), (frames[k].Frame.J, 1) })
                        if (Math.Abs(X(j) - end.X) <= near && Math.Abs(Y(j) - end.Y) <= near) at.Add((F(k), corner, 0, 0, 0));
                    if (at.Count == 1) pair.Add(new([group.Key.Story, group.Key.Label], where, [], at, v => Along(v, axes, sign)));
                }
                if (pair.Count == 2) cuts.AddRange(pair);
            }
            return cuts;
        }

        // The walls that stand at the base, about the middle of their lower edge: the forces themselves, in the building's axes.
        List<Cut> Reactions()
        {
            var cuts = new List<Cut>();
            var z = levels[^1].Z;
            var names = SolvedResults.ObjectsOf(shells.Select(s => s.Name).ToList(), always: false);
            foreach (var w in walls.Where(w => w.Whole && w.Elements.Count > 0 && Math.Abs(w.Low - z) <= near))
            {
                var edge = w.Corners.Where(c => Math.Abs(c.Z - z) <= near).ToList();
                if (edge.Count < 2) continue;
                var (a, b) = Ends(edge);
                double x = (a.X + b.X) / 2, y = (a.Y + b.Y) / 2;
                cuts.Add(new([w.Story, w.Label, names[w.Elements[0]].Trim()], "", [Shown(x), Shown(y), Shown(z)], Joints(w.Elements, z, x, y), v => v));
            }
            return [.. cuts.OrderBy(c => c.Who[2].Length).ThenBy(c => c.Who[2], StringComparer.Ordinal)];
        }

        // Every column, brace, wall and ramp of a story, cut at its top and its bottom. None when one of them passes a level without a joint there, or a
        // link or a leaning beam stands between two levels: how ETABS counts those has not been seen.
        List<Cut> Stories()
        {
            if (levels.Select(l => l.Name).Distinct().Count() < levels.Count || Enumerable.Range(1, levels.Count - 1).Any(i => levels[i - 1].Z - levels[i].Z <= 2 * near)) return [];
            if (model.Frames().Any(f => f.Kind == "beam" && Math.Abs(f.Z1 - f.Z2) > near)) return [];
            if (solved.Links is { } links && links.Any(l => !l.Name.StartsWith('~') && Math.Abs(Z(l.I) - Z(l.J)) > near)) return [];
            int Of(double low, double high) { for (var i = 0; i + 1 < levels.Count; i++) if (high <= levels[i].Z + near && low >= levels[i + 1].Z - near) return i; return -1; }
            var frames = solved.Members.Frames;
            var by = Enumerable.Range(0, levels.Count - 1).Select(_ => (Frames: new List<int>(), Shells: new List<int>())).ToArray();
            for (var k = 0; k < frames.Count; k++)
            {
                double p = Z(frames[k].Frame.I), q = Z(frames[k].Frame.J);
                if (Math.Abs(p - q) <= near) continue;
                if (Of(Math.Min(p, q), Math.Max(p, q)) is >= 0 and var i) by[i].Frames.Add(k); else return [];
            }
            // a ramp counts as a wall does (DIA, 2026-12-31: a slab from one story to the next, 1,080 values)
            for (var k = 0; k < shells.Count; k++)
            {
                double p = shells[k].Joints.Min(Z), q = shells[k].Joints.Max(Z);
                if (q - p <= near) continue;
                if (Of(p, q) is >= 0 and var i) by[i].Shells.Add(k); else return [];
            }
            var cuts = new List<Cut>();
            for (var i = 0; i < by.Length; i++)
                foreach (var (where, z, sign) in new[] { ("Top", levels[i].Z, -1), ("Bottom", levels[i + 1].Z, 1) })
                {
                    var at = Joints(by[i].Shells, z, 0, 0);
                    foreach (var k in by[i].Frames) foreach (var (j, corner) in new[] { (frames[k].Frame.I, 0), (frames[k].Frame.J, 1) })
                        if (Math.Abs(Z(j) - z) <= near) at.Add((F(k), corner, X(j), Y(j), 0));
                    cuts.Add(new([levels[i].Name], where, [], at, v => [sign * v[2], sign * v[0], sign * v[1], sign * v[5], sign * v[3], sign * v[4]]));
                }
            return cuts;
        }

        List<(int, int, double, double, double)> Joints(IEnumerable<int> elements, double z, double x, double y)
        {
            var at = new List<(int, int, double, double, double)>();
            foreach (var k in elements)
                for (var c = 0; c < shells[k].Joints.Length; c++)
                    if (shells[k].Joints[c] is var j && Math.Abs(Z(j) - z) <= near) at.Add((S(k), c, X(j) - x, Y(j) - y, Z(j) - z));
            return at;
        }
    }

    /// <summary>The six sums of a cut: forces, and moments about its middle. Null when one of its elements is not worked out.</summary>
    private static double[]? Sum(Cut cut, double[]?[] forces, int frames)
    {
        var v = new double[6];
        foreach (var (element, corner, x, y, z) in cut.At)
        {
            if (forces[element >= 0 ? element : frames + ~element] is not { } f) return null;
            double fx = f[6 * corner], fy = f[6 * corner + 1], fz = f[6 * corner + 2];
            v[0] += fx; v[1] += fy; v[2] += fz;
            v[3] += f[6 * corner + 3] + y * fz - z * fy; v[4] += f[6 * corner + 4] + z * fx - x * fz; v[5] += f[6 * corner + 5] + x * fy - y * fx;
        }
        return cut.As(v);
    }

    /// <summary>P, V2, V3, T, M2 and M3 from the sums, by the member's own axes.</summary>
    private static double[] Along(double[] v, double[][] axes, int sign)
    {
        double On(int from, double[] e) => sign * (v[from] * e[0] + v[from + 1] * e[1] + v[from + 2] * e[2]);
        return [On(0, axes[0]), On(0, axes[1]), On(0, axes[2]), On(3, axes[0]), -On(3, axes[1]), On(3, axes[2])];
    }

    private static double[]?[][] Both(double[]?[][] a, double[]?[][] b, Func<double, double, double> pick) =>
        a.Select((set, i) => set.Select((v, k) => v is null || b[i][k] is not { } w ? null : v.Zip(w, pick).ToArray()).ToArray()).ToArray();

    private static string Shown(double v) => (Math.Abs(v) < 5e-5 ? 0 : Math.Round(v, 4)).ToString("G12", CultureInfo.InvariantCulture);

    /// <summary>How far a place in plan is from a wall's line.</summary>
    private static double Off(Wall w, double x, double y)
    {
        double ex = (w.B.X - w.A.X) / w.Long, ey = (w.B.Y - w.A.Y) / w.Long, t = (x - w.A.X) * ex + (y - w.A.Y) * ey;
        return t < 0 || t > w.Long ? double.MaxValue : Math.Abs((x - w.A.X) * ey - (y - w.A.Y) * ex);
    }

    /// <summary>The two corners farthest apart in plan.</summary>
    private static ((double X, double Y) A, (double X, double Y) B) Ends(IReadOnlyList<(double X, double Y, double Z)> of)
    {
        var (a, b, most) = (of[0], of[0], -1.0);
        for (var i = 0; i < of.Count; i++) for (var k = i + 1; k < of.Count; k++)
            if ((of[i].X - of[k].X) * (of[i].X - of[k].X) + (of[i].Y - of[k].Y) * (of[i].Y - of[k].Y) is var d && d > most) (a, b, most) = (of[i], of[k], d);
        return ((a.X, a.Y), (b.X, b.Y));
    }

    private static List<Wall> Walls(OfflineEtabs model, double near)
    {
        var thick = model.Model.ShellSections.GroupBy(s => s.Name).ToDictionary(g => g.Key, g => g.First().Thickness ?? 0, StringComparer.Ordinal);
        var labels = model.WallLabels().Where(l => l.Type == "a").GroupBy(l => l.Name).ToDictionary(g => g.Key, g => g.First().Pier, StringComparer.Ordinal);
        var walls = new List<Wall>();
        foreach (var (name, label, story, section, corners) in model.StandingAreas())
        {
            if (corners.Count < 3) continue;
            var (a, b) = Ends(corners);
            var wall = new Wall(story, label, labels.GetValueOrDefault(name, ""), thick.GetValueOrDefault(section), a, b, corners.Min(c => c.Z), corners.Max(c => c.Z), corners);
            if (wall.Long > near) walls.Add(wall);
        }
        return walls;
    }
}
