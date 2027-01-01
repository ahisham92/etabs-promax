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

    /// <summary>In place of an element, in a cut whose forces can't be told from the files: no row of it is made, and the program's own table has it.</summary>
    private const int NotKnown = int.MaxValue;

    /// <summary>A place where members are cut: whose joint forces are added up, about where, and how the six sums become the table's values.
    /// What comes through a tie has its way there, 6 x 6 (<see cref="Carried"/>).</summary>
    private sealed record Cut(string[] Who, string Location, string[] After, List<(int Element, int Corner, double X, double Y, double Z, double[]? Way)> At, Func<double[], double[]> As);

    /// <summary>A vertical area of the model with its labels, in the units shown.</summary>
    private sealed record Wall(string Name, string Story, string Label, string Pier, double Thick, (double X, double Y) A, (double X, double Y) B, double Low, double High, IReadOnlyList<(double X, double Y, double Z)> Corners)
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

        var through = new Dictionary<int, List<(int Joint, double[] Way)>?>();
        ILookup<(long, long, long), int>? plan = null; ILookup<int, (bool Frame, int Element, int Corner)>? meeting = null;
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
            // a member that is not worked out in one load case is left out in all, so a combination never lacks a part of it; modes are in no combination
            var missing = Enumerable.Range(0, cuts.Count).Where(i => order.Any(k => k.Type != "Mode" && values[k][set][i] is null)).Select(i => string.Join("\t", cuts[i].Who)).ToHashSet();
            if (set == 3 && order.Any(k => k.Type != "Mode" && values[k][set].Where((v, i) => v is null && !cuts[i].At.Any(a => a.Element == NotKnown)).Any())) return; // a story's sum needs all its members, and the building all its stories (a mode's row is left out by itself)
            List<string[]> rows = [], each = [];
            for (var i = 0; i < cuts.Count;)
            {
                var to = i + 1;
                while (to < cuts.Count && cuts[to].Who.SequenceEqual(cuts[i].Who)) to++;
                if (!missing.Contains(string.Join("\t", cuts[i].Who)))
                    foreach (var key in order)
                        for (var k = i; k < to; k++)
                            if (values[key][set][k] is not null) (key.Type == StepRows.Type ? each : rows).Add([.. cuts[k].Who, cases[key.Case], solved.TypeOf(cases[key.Case], ritz), key.Type, key.Number,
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
            var labelled = model.WallLabels().Where(l => l.Type == "f" && l.Pier.Length > 0).ToDictionary(l => l.Name, l => l.Pier, StringComparer.Ordinal);
            var standing = labelled.Count == 0 ? [] : model.Frames().Where(f => labelled.ContainsKey(f.Name)).ToList();
            var upright = standing.Count == 0 ? null : Enumerable.Range(0, solved.Members.Frames.Count).ToLookup(k => (long)Math.Floor(X(solved.Members.Frames[k].Frame.I) / near / 1000));
            // a column of a pier with its pieces, where it stands and its section's area; null for one that leans, whose piece is not in the files or that passes the story
            (double X, double Y, double Area, List<int> Pieces, double Angle)? Column(FrameRow f, double high, double low)
            {
                if (Math.Abs(f.X1 - f.X2) > near || Math.Abs(f.Y1 - f.Y2) > near || Math.Abs(Math.Max(f.Z1, f.Z2) - high) > near || Math.Abs(Math.Min(f.Z1, f.Z2) - low) > near) return null;
                var cell = (long)Math.Floor(f.X1 / near / 1000);
                var mine = new[] { cell - 1, cell, cell + 1 }.SelectMany(c => upright![c]).Where(k => solved.Members.Frames[k].Frame is var e && new[] { e.I, e.J }.All(j => Math.Abs(X(j) - f.X1) <= near && Math.Abs(Y(j) - f.Y1) <= near && Z(j) >= low - near && Z(j) <= high + near)).ToList();
                if (mine.Count == 0) return null;
                var first = solved.Members.Frames[mine[0]].Frame;
                return (f.X1, f.Y1, solved.Members.Sections[first.Section].A * unit * unit, mine, first.Angle);
            }
            for (var i = 0; i + 1 < levels.Count; i++)
                foreach (var key in walls.Where(w => w.Pier.Length > 0 && w.Story == levels[i].Name).Select(w => w.Pier).Concat(standing.Where(f => f.Story == levels[i].Name).Select(f => labelled[f.Name])).Distinct().Order(StringComparer.Ordinal))
                {
                    var pier = walls.Where(w => w.Pier == key && w.Story == levels[i].Name).ToList();
                    var columns = standing.Where(f => f.Story == levels[i].Name && labelled[f.Name] == key).Select(f => Column(f, levels[i].Z, levels[i + 1].Z)).ToList();
                    // columns alone go by the building's axes when they are not turned (RS3, 2027-01-01); how ETABS takes turned ones has not been seen
                    if (columns.Any(c => c is null || c.Value.Area <= 0) || pier.Count == 0 && columns.Any(c => c!.Value.Angle != 0)) continue;
                    var most = pier.MaxBy(w => w.Long);
                    if (most?.Long <= near || pier.Any(w => !w.Whole || w.Elements.Count == 0 || w.Thick <= 0)) continue;
                    double ex = most is null ? 1 : (most.B.X - most.A.X) / most.Long, ey = most is null ? 0 : (most.B.Y - most.A.Y) / most.Long;
                    if (ex < -1e-9 || Math.Abs(ex) <= 1e-9 && ey < 0) (ex, ey) = (-ex, -ey); // ETABS's angle goes from -90 to 90
                    var axes = new[] { new[] { 0, 0, 1.0 }, [ex, ey, 0], [-ey, ex, 0] };
                    var pair = new List<Cut>();
                    // one that goes through a level is a pier of its own story only, cut at its own foot (ES1, ES2); beside walls that don't, it has not been seen
                    var foot = levels[i + 1].Z;
                    if (pier.Any(w => w.Low < foot - near))
                    {
                        if (columns.Count > 0 || pier.Any(w => Math.Abs(w.Low - pier[0].Low) > near)) continue;
                        foot = pier[0].Low;
                    }
                    foreach (var (where, z, sign) in new[] { ("Top", levels[i].Z, 1), ("Bottom", foot, -1) })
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
                        // a column beside the walls counts with its section's own area
                        foreach (var c in columns) { all += c!.Value.Area; mx += c.Value.Area * c.Value.X; my += c.Value.Area * c.Value.Y; }
                        if (all <= 0) break;
                        var (x, y) = (mx / all, my / all);
                        var at = Joints(pier.SelectMany(w => w.Elements), z, x, y);
                        foreach (var k in columns.SelectMany(c => c!.Value.Pieces)) foreach (var (j, corner) in new[] { (solved.Members.Frames[k].Frame.I, 0), (solved.Members.Frames[k].Frame.J, 1) })
                            if (Math.Abs(Z(j) - z) <= near) at.Add((F(k), corner, X(j) - x, Y(j) - y, Z(j) - z, null));
                        pair.Add(new([levels[i].Name, key], where, [], at, v => Along(v, axes, sign)));
                    }
                    if (pair.Count == 2) cuts.AddRange(pair);
                }
            return cuts;
        }

        // Beams and panels with a spandrel label, cut at the two ends. A beam with lengths off at its ends is cut at its joints, not at the faces, and several
        // beams or panels in a row with one label are cut once, at the first one's left end and the last one's right (ES1, ETABS 23.2, 2027-01-01).
        List<Cut> Spandrels()
        {
            var labels = model.WallLabels().Where(l => l.Spandrel.Length > 0).ToList();
            if (labels.Count == 0) return [];
            var names = labels.Where(l => l.Type == "f").ToDictionary(l => l.Name, l => l.Spandrel, StringComparer.Ordinal);
            var areas = labels.Where(l => l.Type == "a").Select(l => l.Spandrel).ToHashSet(StringComparer.Ordinal);
            var frames = solved.Members.Frames;
            var cuts = new List<Cut>();
            // the level panels of a story, in one line: cut at the two outer upright edges, about the middle of each
            var piecesOf = labels.Where(l => l.Type == "a").ToDictionary(l => l.Name, l => l.Spandrel, StringComparer.Ordinal);
            foreach (var group in walls.Where(w => piecesOf.ContainsKey(w.Name)).GroupBy(w => (w.Story, Label: piecesOf[w.Name])))
            {
                // beams and panels together have not been seen in ETABS
                if (names.ContainsValue(group.Key.Label) || group.Any(w => !w.Whole || w.Elements.Count == 0 || w.Corners.Count != 4)) continue;
                if (InRow(group.Select(w => (w.A, w.B)).ToList(), touching: false, near) is not { } row) continue;
                var axes = new[] { new[] { row.Ex, row.Ey, 0 }, [0, 0, 1.0], [row.Ey, -row.Ex, 0] };
                var pair = new List<Cut>();
                foreach (var (where, end, sign, w) in new[] { ("Left", row.Left, -1, group.ElementAt(row.First)), ("Right", row.Right, 1, group.ElementAt(row.Last)) })
                {
                    var side = w.Corners.Where(c => Math.Abs(c.X - end.X) <= near && Math.Abs(c.Y - end.Y) <= near).ToList();
                    if (side.Count != 2) break;
                    pair.Add(new([group.Key.Story, group.Key.Label], where, [], JointsOf(w.Elements, j => Math.Abs(X(j) - end.X) <= near && Math.Abs(Y(j) - end.Y) <= near, end.X, end.Y, (side[0].Z + side[1].Z) / 2), v => Along(v, axes, sign)));
                }
                if (pair.Count == 2) cuts.AddRange(pair);
            }
            foreach (var group in model.Frames().Where(f => names.ContainsKey(f.Name)).GroupBy(f => (f.Story, Label: names[f.Name])).OrderBy(g => levels.ToList().FindIndex(l => l.Name == g.Key.Story)).ThenBy(g => g.Key.Label, StringComparer.Ordinal))
            {
                if (areas.Contains(group.Key.Label) || group.Any(f => Math.Abs(f.Z1 - f.Z2) > near || Math.Abs(f.Z1 - group.First().Z1) > near)) continue;
                if (InRow(group.Select(f => ((f.X1, f.Y1), (f.X2, f.Y2))).ToList(), touching: true, near) is not { } row) continue;
                var z = group.First().Z1;
                double ex = row.Ex, ey = row.Ey, length = (row.Right.X - row.Left.X) * ex + (row.Right.Y - row.Left.Y) * ey;
                bool On(int j) => Math.Abs(Z(j) - z) <= near && (X(j) - row.Left.X) * ex + (Y(j) - row.Left.Y) * ey is var t && t >= -near && t <= length + near && Math.Abs((X(j) - row.Left.X) * ey - (Y(j) - row.Left.Y) * ex) <= near;
                var mine = Enumerable.Range(0, frames.Count).Where(k => On(frames[k].Frame.I) && On(frames[k].Frame.J)).ToList();
                var axes = new[] { new[] { ex, ey, 0 }, [0, 0, 1.0], [ey, -ex, 0] };
                var pair = new List<Cut>();
                foreach (var (where, end, sign) in new[] { ("Left", row.Left, -1), ("Right", row.Right, 1) })
                {
                    var at = new List<(int, int, double, double, double, double[]?)>();
                    foreach (var k in mine) foreach (var (j, corner) in new[] { (frames[k].Frame.I, 0), (frames[k].Frame.J, 1) })
                        if (Math.Abs(X(j) - end.X) <= near && Math.Abs(Y(j) - end.Y) <= near) at.Add((F(k), corner, 0, 0, 0, null));
                    if (at.Count == 1) pair.Add(new([group.Key.Story, group.Key.Label], where, [], at, v => Along(v, axes, sign)));
                }
                if (pair.Count == 2) cuts.AddRange(pair);
            }
            return [.. cuts.OrderBy(c => levels.ToList().FindIndex(l => l.Name == c.Who[0])).ThenBy(c => c.Who[1], StringComparer.Ordinal)];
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
                // the wall's own corners only: what a panel's joint on the wall's side puts into the wall's end is in the pier's force, not here (RS3, ES1)
                cuts.Add(new([w.Story, w.Label, names[w.Elements[0]].Trim()], "", [Shown(x), Shown(y), Shown(z)], Joints(w.Elements, z, x, y).Where(p => p.Item6 is null && p.Item1 != NotKnown).ToList(), v => v));
            }
            return [.. cuts.OrderBy(c => c.Who[2].Length).ThenBy(c => c.Who[2], StringComparer.Ordinal)];
        }

        // Every column, brace, wall and ramp of a story, cut at its top and its bottom. One that passes a level is its own story's only, as ETABS has it: it
        // counts where it has a joint at that story's top or bottom, and in no other story (the large building, 2027-01-01: its tall columns beside a
        // tunnel's roof and its canopies' posts that end above a floor). None when a link or a leaning beam stands between two levels: not seen.
        List<Cut> Stories()
        {
            if (levels.Select(l => l.Name).Distinct().Count() < levels.Count || Enumerable.Range(1, levels.Count - 1).Any(i => levels[i - 1].Z - levels[i].Z <= 2 * near)) return [];
            if (model.Frames().Any(f => f.Kind == "beam" && Math.Abs(f.Z1 - f.Z2) > near)) return [];
            if (solved.Links is { } links && links.Any(l => !l.Name.StartsWith('~') && Math.Abs(Z(l.I) - Z(l.J)) > near)) return [];
            int Of(double low, double high) { for (var i = 0; i + 1 < levels.Count; i++) if (high <= levels[i].Z + near && low >= levels[i + 1].Z - near) return i; return -1; }
            var frames = solved.Members.Frames;
            var by = Enumerable.Range(0, levels.Count - 1).Select(_ => (Frames: new List<(int First, int Last)>(), Shells: new List<int>())).ToArray();
            int Story(string name) => Enumerable.Range(0, levels.Count - 1).FirstOrDefault(i => levels[i].Name == name, -1);
            // the story of the object an element is a piece of: its own, told by where it lies
            var rising = model.Frames().Where(f => Math.Abs(f.Z1 - f.Z2) > near).Select(f => (F: f, At: Story(f.Story))).ToList();
            int OfFrame(int i, int j)
            {
                bool On(double x1, double y1, double z1, double x2, double y2, double z2, int q)
                {
                    double dx = x2 - x1, dy = y2 - y1, dz = z2 - z1, px = X(q) - x1, py = Y(q) - y1, pz = Z(q) - z1, t = (px * dx + py * dy + pz * dz) / (dx * dx + dy * dy + dz * dz), lx = px - t * dx, ly = py - t * dy, lz = pz - t * dz;
                    return t >= -1e-6 && t <= 1 + 1e-6 && lx * lx + ly * ly + lz * lz <= 4 * near * near;
                }
                var at = rising.Where(r => On(r.F.X1, r.F.Y1, r.F.Z1, r.F.X2, r.F.Y2, r.F.Z2, i) && On(r.F.X1, r.F.Y1, r.F.Z1, r.F.X2, r.F.Y2, r.F.Z2, j)).Select(r => r.At).Distinct().Take(2).ToList();
                return at.Count == 1 ? at[0] : -1;
            }
            var ofWall = new Dictionary<int, int>();
            foreach (var w in walls) foreach (var k in w.Elements) ofWall[k] = ofWall.TryGetValue(k, out var was) && was != Story(w.Story) ? -1 : Story(w.Story);
            // A frame's pieces follow each other, and only the two ends of the whole count: the mesh can set the last joint but one of a leaning column into
            // the floor's own plane, 6 mm beside its top, and ETABS takes what the last piece puts on the top (the same building: 891 kN of one column).
            var objects = SolvedResults.ObjectsOf(frames.Select(f => f.Frame.Name).ToList(), always: false);
            for (int k = 0, last; k < frames.Count; k = last + 1)
            {
                for (last = k; last + 1 < frames.Count && objects[last + 1] == objects[k] && frames[last + 1].Frame.I == frames[last].Frame.J;) last++;
                double p = Z(frames[k].Frame.I), q = Z(frames[last].Frame.J);
                if (Math.Abs(p - q) <= near) continue;
                if ((OfFrame(frames[k].Frame.I, frames[last].Frame.J) is >= 0 and var own ? own : Of(Math.Min(p, q), Math.Max(p, q))) is >= 0 and var i) by[i].Frames.Add((k, last)); else return [];
            }
            // a ramp counts as a wall does (DIA, 2026-12-31: a slab from one story to the next, 1,080 values)
            for (var k = 0; k < shells.Count; k++)
            {
                double p = shells[k].Joints.Min(Z), q = shells[k].Joints.Max(Z);
                if (q - p <= near) continue;
                if ((ofWall.TryGetValue(k, out var own) && own >= 0 ? own : Of(p, q)) is >= 0 and var i) by[i].Shells.Add(k); else return [];
            }
            var cuts = new List<Cut>();
            for (var i = 0; i < by.Length; i++)
                foreach (var (where, z, sign) in new[] { ("Top", levels[i].Z, -1), ("Bottom", levels[i + 1].Z, 1) })
                {
                    var at = Joints(by[i].Shells, z, 0, 0);
                    foreach (var (first, last) in by[i].Frames) foreach (var (k, j, corner) in new[] { (first, frames[first].Frame.I, 0), (last, frames[last].Frame.J, 1) })
                        if (Math.Abs(Z(j) - z) <= near) at.Add((F(k), corner, X(j), Y(j), 0, null));
                    cuts.Add(new([levels[i].Name], where, [], at, v => [sign * v[2], sign * v[0], sign * v[1], sign * v[5], sign * v[3], sign * v[4]]));
                }
            return cuts;
        }

        // The joints that lie on an element's edge between its two ends: the program ties them to the two, so what other elements put on them goes into the
        // element's own ends by how near they are (as a beam between the two would carry it), and is no part of what is cut there. Every value of two walls with
        // a panel between them, whose lower corners stand on the walls' edges (RS3, 2027-01-01).
        IEnumerable<(int Joint, double Share)> Held(int from, int to)
        {
            long Cell(double v) => (long)Math.Floor(v / (1000 * near));
            plan ??= Enumerable.Range(0, solved.Members.Xyz.Length / 3).ToLookup(j => (Cell(X(j)), Cell(Y(j)), Cell(Z(j))));
            double[] a = [X(from), Y(from), Z(from)], d = [X(to) - a[0], Y(to) - a[1], Z(to) - a[2]];
            var length = Math.Sqrt(d.Sum(v => v * v));
            (long, long) Range(int k) => (Cell(Math.Min(a[k], a[k] + d[k]) - near), Cell(Math.Max(a[k], a[k] + d[k]) + near));
            var (x0, x1) = Range(0); var (y0, y1) = Range(1); var (z0, z1) = Range(2);
            for (var i = x0; i <= x1; i++) for (var k = y0; k <= y1; k++) for (var n = z0; n <= z1; n++)
                foreach (var j in plan[(i, k, n)])
                {
                    double px = X(j) - a[0], py = Y(j) - a[1], pz = Z(j) - a[2], t = (px * d[0] + py * d[1] + pz * d[2]) / length;
                    if (t > near && t < length - near && px * px + py * py + pz * pz - t * t <= near * near) yield return (j, t / length);
                }
        }

        int[] Beside(int shell, int corner) { var js = shells[shell].Joints; return [js[(corner + 1) % js.Length], js[(corner + js.Length - 1) % js.Length]]; }

        // every element's end at each joint
        ILookup<int, (bool Frame, int Element, int Corner)> Meeting() => meeting ??= Enumerable.Range(0, solved.Members.Frames.Count).SelectMany(k => new[] { (J: solved.Members.Frames[k].Frame.I, Of: (true, k, 0)), (J: solved.Members.Frames[k].Frame.J, Of: (true, k, 1)) })
            .Concat(Enumerable.Range(0, shells.Count).SelectMany(k => shells[k].Joints.Select((j, c) => (J: j, Of: (false, k, c))))).ToLookup(x => x.J, x => x.Of);

        // What comes through a joint that lies on an edge, where other joints lie on edges that end at it: their forces come along, and theirs in turn. Two walls
        // side by side can hold each other (one stops at a roof, the other goes through, each with a joint on the other's side): then what comes back counts too,
        // so the joints are worked out together, as the program's own ties do (ES1 and ES2, ETABS 23.2, 2027-01-01; first seen on the large building).
        // Each joint with how its forces arrive (6 x 6). Null when nothing else arrives at it; empty when it can't be told.
        List<(int Joint, double[] Way)>? Through(int on)
        {
            if (through.TryGetValue(on, out var had)) return had;
            List<int> all = [on]; var at = new Dictionary<int, int> { [on] = 0 };
            var gives = new List<(int From, int To, double[] Way)>(); var edges = new Dictionary<int, (int, int)>(); var twice = false;
            for (var i = 0; i < all.Count && all.Count <= 40; i++)
                foreach (var next in Meeting()[all[i]].Where(m => !m.Frame).SelectMany(m => Beside(m.Element, m.Corner)).Distinct())
                    foreach (var (q, share) in Held(next, all[i]))
                    {
                        if (!at.TryGetValue(q, out var n)) { at[q] = n = all.Count; all.Add(q); }
                        var edge = (Math.Min(next, all[i]), Math.Max(next, all[i]));
                        if (edges.TryGetValue(q, out var other) && other != edge) twice = true; else edges[q] = edge;
                        gives.Add((n, i, Carried([X(all[i]) - X(next), Y(all[i]) - Y(next), Z(all[i]) - Z(next)], share)));
                    }
            if (gives.Count == 0) return through[on] = null;
            // do they come round to a joint again?
            var round = false; var seen = new int[all.Count];
            void Walk(int to) { seen[to] = 1; foreach (var g in gives) if (g.To == to) { if (seen[g.From] == 1) round = true; else if (seen[g.From] == 0) Walk(g.From); } seen[to] = 2; }
            if (all.Count <= 40) Walk(0);
            // a joint on two edges: which of them carries it is not known. Without a round, what stands at the joint itself is all that was ever seen to count.
            if (twice || all.Count > 40) return through[on] = round || all.Count > 40 ? [] : null;
            return through[on] = Together(all.Count, gives) is { } ways ? [.. all.Select((q, n) => (q, ways[n]))] : [];
        }

        // The ends at a level, or at the end of a spandrel, of some shell elements, with their arms about a place.
        List<(int, int, double, double, double, double[]?)> Joints(IEnumerable<int> elements, double z, double x, double y) => JointsOf(elements, j => Math.Abs(Z(j) - z) <= near, x, y, z);
        List<(int, int, double, double, double, double[]?)> JointsOf(IEnumerable<int> elements, Func<int, bool> cut, double x, double y, double z)
        {
            var at = new List<(int, int, double, double, double, double[]?)>();
            var held = new HashSet<(int, int)>();
            foreach (var k in elements)
                for (var c = 0; c < shells[k].Joints.Length; c++)
                {
                    var js = shells[k].Joints; var j = js[c];
                    if (!cut(j)) continue;
                    at.Add((S(k), c, X(j) - x, Y(j) - y, Z(j) - z, null));
                    foreach (var other in Beside(k, c))
                        if (!cut(other) && held.Add((Math.Min(j, other), Math.Max(j, other))))
                            foreach (var (on, share) in Held(other, j))
                            {
                                var last = Carried([X(j) - X(other), Y(j) - Y(other), Z(j) - Z(other)], share);
                                if (Meeting()[on].Any(m => !m.Frame) && Through(on) is { } chain)
                                {
                                    if (chain.Count == 0) { at.Add((NotKnown, 0, 0, 0, 0, null)); continue; }
                                    foreach (var (q, way) in chain)
                                    {
                                        var whole = Times(last, way);
                                        foreach (var (frame, element, corner) in Meeting()[q]) at.Add((frame ? F(element) : S(element), corner, X(j) - x, Y(j) - y, Z(j) - z, whole));
                                        if (solved.Massed?[q] != false) at.Add((F(solved.Members.Frames.Count + q), 0, X(j) - x, Y(j) - y, Z(j) - z, whole));
                                    }
                                    continue;
                                }
                                foreach (var (frame, element, corner) in Meeting()[on]) at.Add((frame ? F(element) : S(element), corner, X(j) - x, Y(j) - y, Z(j) - z, last));
                                // what moves the joint's own mass in a mode does not go through the tie
                                if (solved.Massed?[on] != false) at.Add((F(solved.Members.Frames.Count + on), 0, X(j) - x, Y(j) - y, Z(j) - z, last));
                            }
                }
            return at;
        }
    }

    /// <summary>Members of one spandrel in plan: where the row starts and ends from left to right, and which of them stand there. Null when they are not in
    /// one line, lie over each other, or (beams) leave a gap.</summary>
    internal static ((double X, double Y) Left, (double X, double Y) Right, double Ex, double Ey, int First, int Last)? InRow(IReadOnlyList<((double X, double Y) A, (double X, double Y) B)> of, bool touching, double near)
    {
        var (a, b) = of[0];
        double dx = b.X - a.X, dy = b.Y - a.Y, length = Math.Sqrt(dx * dx + dy * dy);
        if (length <= near) return null;
        if (dx < -1e-9 * length || Math.Abs(dx) <= 1e-9 * length && dy < 0) (dx, dy) = (-dx, -dy);
        double ex = dx / length, ey = dy / length;
        double Along((double X, double Y) p) => (p.X - a.X) * ex + (p.Y - a.Y) * ey;
        if (of.Any(m => new[] { m.A, m.B }.Any(p => Math.Abs((p.X - a.X) * ey - (p.Y - a.Y) * ex) > near))) return null;
        var row = of.Select((m, i) => Along(m.A) <= Along(m.B) ? (Left: m.A, Right: m.B, At: i) : (Left: m.B, Right: m.A, At: i)).OrderBy(m => Along(m.Left)).ToList();
        for (var i = 1; i < row.Count; i++) if (Along(row[i].Left) - Along(row[i - 1].Right) is var gap && (gap < -near || touching && gap > near)) return null;
        return (row[0].Left, row[^1].Right, ex, ey, row[0].At, row[^1].At);
    }

    /// <summary>The six sums of a cut: forces, and moments about its middle. Null when one of its elements is not worked out.</summary>
    private static double[]? Sum(Cut cut, double[]?[] forces, int frames)
    {
        var v = new double[6];
        foreach (var (element, corner, x, y, z, way) in cut.At)
        {
            if (element == NotKnown) return null;
            if (forces[element >= 0 ? element : frames + ~element] is not { } f) return null;
            double fx = f[6 * corner], fy = f[6 * corner + 1], fz = f[6 * corner + 2], mx = f[6 * corner + 3], my = f[6 * corner + 4], mz = f[6 * corner + 5];
            if (way is not null) // through a tie
            {
                double On(int r) => way[r] * fx + way[r + 1] * fy + way[r + 2] * fz + way[r + 3] * mx + way[r + 4] * my + way[r + 5] * mz;
                (fx, fy, fz, mx, my, mz) = (On(0), On(6), On(12), On(18), On(24), On(30));
            }
            v[0] += fx; v[1] += fy; v[2] += fz;
            v[3] += mx + y * fz - z * fy; v[4] += my + z * fx - x * fz; v[5] += mz + x * fy - y * fx;
        }
        return cut.As(v);
    }

    /// <summary>
    /// How the six forces at a place on an edge arrive at the edge's end, <paramref name="s"/> of the way to it: as a beam bends, and evenly along the edge and
    /// about it. <paramref name="along"/> is the edge, to that end. Six rows of six.
    /// </summary>
    internal static double[] Carried(double[] along, double s)
    {
        var length = Math.Sqrt(along[0] * along[0] + along[1] * along[1] + along[2] * along[2]);
        double ex = along[0] / length, ey = along[1] / length, ez = along[2] / length;
        double move = s * s * (3 - 2 * s), turn = 6 * s * (1 - s) / length, lean = length * s * s * (s - 1), bend = s * (3 * s - 2);
        var way = new double[36];
        for (var c = 0; c < 6; c++)
        {
            double fx = c == 0 ? 1 : 0, fy = c == 1 ? 1 : 0, fz = c == 2 ? 1 : 0, mx = c == 3 ? 1 : 0, my = c == 4 ? 1 : 0, mz = c == 5 ? 1 : 0, pull = fx * ex + fy * ey + fz * ez, twist = mx * ex + my * ey + mz * ez;
            way[c] = move * fx + (s - move) * pull * ex + turn * (my * ez - mz * ey);
            way[6 + c] = move * fy + (s - move) * pull * ey + turn * (mz * ex - mx * ez);
            way[12 + c] = move * fz + (s - move) * pull * ez + turn * (mx * ey - my * ex);
            way[18 + c] = bend * mx + (s - bend) * twist * ex + lean * (ey * fz - ez * fy);
            way[24 + c] = bend * my + (s - bend) * twist * ey + lean * (ez * fx - ex * fz);
            way[30 + c] = bend * mz + (s - bend) * twist * ez + lean * (ex * fy - ey * fx);
        }
        return way;
    }

    private static double[] Times(double[] a, double[] b)
    {
        var c = new double[36];
        for (var i = 0; i < 6; i++) for (var j = 0; j < 6; j++) for (var k = 0; k < 6; k++) c[6 * i + j] += a[6 * i + k] * b[6 * k + j];
        return c;
    }

    /// <summary>
    /// Joints that give their forces to each other: how those of each arrive at the first, with all that comes round. What is at a joint is its own and what
    /// the others give it, so the first row of (1 - gives) inverted, by elimination. Null when it has no answer.
    /// </summary>
    internal static double[][]? Together(int joints, IReadOnlyList<(int From, int To, double[] Way)> gives)
    {
        // row x (1 - A) = the first joint's six unit rows, solved by its columns
        var n = 6 * joints; var m = new double[n, n + 6];
        for (var i = 0; i < n; i++) m[i, i] = 1;
        foreach (var (from, to, way) in gives) for (var r = 0; r < 6; r++) for (var c = 0; c < 6; c++) m[6 * from + c, 6 * to + r] -= way[6 * r + c];
        for (var i = 0; i < 6; i++) m[i, n + i] = 1;
        for (var p = 0; p < n; p++)
        {
            var best = p;
            for (var r = p + 1; r < n; r++) if (Math.Abs(m[r, p]) > Math.Abs(m[best, p])) best = r;
            if (Math.Abs(m[best, p]) < 1e-9) return null;
            if (best != p) for (var c = 0; c < n + 6; c++) (m[p, c], m[best, c]) = (m[best, c], m[p, c]);
            for (var r = 0; r < n; r++)
                if (r != p && m[r, p] / m[p, p] is var k && k != 0) for (var c = p; c < n + 6; c++) m[r, c] -= k * m[p, c];
        }
        return [.. Enumerable.Range(0, joints).Select(q => { var w = new double[36]; for (var r = 0; r < 6; r++) for (var c = 0; c < 6; c++) w[6 * r + c] = m[6 * q + c, n + r] / m[6 * q + c, 6 * q + c]; return w; })];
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
            var wall = new Wall(name, story, label, labels.GetValueOrDefault(name, ""), thick.GetValueOrDefault(section), a, b, corners.Min(c => c.Z), corners.Max(c => c.Z), corners);
            if (wall.Long > near) walls.Add(wall);
        }
        return walls;
    }
}
