using System.Globalization;
using CsiProMax.Assistant.Etabs;
using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// The table "Section Cut Forces - Analysis" from the program's result files, for the cuts by a group (Ahmed 2026-12-31: every result of a large
/// model in seconds). A cut's forces are the sum of what the group's members put on the group's joints, in the building's axes, with the moments
/// about the middle of all the group's joints or the place the user gave (ETABS 23.2's and SAP2000 26.3's own runs with cuts through columns,
/// 2026-12-31). Since 2027-01-01 also a cut that is turned, by drawn areas, and through walls cut by the mesh (RS8 of SAP2000 26.3 and RS9B of ETABS 23.2;
/// Ahmed: "How 0 left and yet you are telling me still read in sap"): a drawn area counts each element it cuts all the way through, and of it the joints on the
/// side its third axis points to, or the others; a joint on the area itself is not on that side. A cut is left to the program when it goes through a link, a
/// solid or a plane area, or passes so near to an element's edge that the two could see it differently.
/// </summary>
internal static class EarlyCuts
{
    internal const string Name = "Section Cut Forces - Analysis", Design = "Section Cut Forces - Design";

    internal sealed record Def(string Name, string Group, (double X, double Y, double Z)? At)
    {
        /// <summary>A cut for design: the three axes its P, V2 and V3 are along, a row each.</summary>
        public double[][]? Design { get; init; }
        /// <summary>The turns of its axes about Z, then its own second, then its own first, in degrees.</summary>
        public double[] Turn { get; init; } = [0, 0, 0];
        /// <summary>The drawn areas, four corners each; null for a cut by its group alone.</summary>
        public double[][][]? Quads { get; init; }
        /// <summary>A drawn area's forces are of the joints on its negative side.</summary>
        public bool Negative { get; init; }
        /// <summary>The kinds of objects that count, for a cut drawn on a view with some of them not ticked: Columns, Beams, Braces, Floors, Walls.</summary>
        public IReadOnlySet<string>? Kinds { get; init; }
    }

    /// <summary>
    /// One side of a cut drawn on a view (Draw > Draw Section Cut) as a cut by a drawn area: from <paramref name="a"/> to <paramref name="b"/>, as high each way as
    /// <paramref name="up"/>, the left side being that of its third axis; forces about <paramref name="at"/>, turned by <paramref name="degrees"/>.
    /// </summary>
    internal static Def Line(double[] a, double[] b, double[] up, double[] at, double degrees, bool left, IReadOnlySet<string>? kinds)
    {
        double[] By(double[] p, double s) => [p[0] + s * up[0], p[1] + s * up[1], p[2] + s * up[2]];
        return new(left ? "Left" : "Right", kinds is null ? "All" : " drawn", (at[0], at[1], at[2])) { Turn = [degrees, 0, 0], Quads = [[By(b, -1), By(a, -1), By(a, 1), By(b, 1)]], Negative = !left, Kinds = kinds };
    }

    /// <summary>The cuts that can be made, and how many of the model's cannot.</summary>
    /// <param name="design">The cuts for design instead, of SAP2000, a
    /// wall's, a spandrel's and a slab's (SGD of RS8 and six of RS15, 2027-01-01).</param>
    internal static (List<Def> Cuts, int Left) Defs(StructuralModel m, bool design = false)
    {
        static double N(string? v) => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : 0;
        var cuts = new List<Def>(); var left = 0;
        var all = m.Passthrough.Where(r => r.Heading == "SECTION CUTS").SelectMany(r => r.Lines).Select(E2kText.Tokenize).Where(t => t.Count > 3 && t[0] == "SECTIONCUT").ToList();
        foreach (var t in design ? [] : all.Where(t => t[2] == "DEFINEDBY"))
        {
            string? V(string key) => t.IndexOf(key) is >= 2 and var i && i + 1 < t.Count ? E2kText.Unquote(t[i + 1]) : null;
            if (V("CUTFOR") is not "Analysis") continue; // the design cuts have a table of their own
            double[][][]? quads = null;
            if (V("DEFINEDBY") == "Quads")
            {
                double Of(List<string> w, string key) => w.IndexOf(key) is > 0 and var i && i + 1 < w.Count && double.TryParse(w[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : double.NaN;
                quads = [.. all.Where(w => w[1] == t[1] && w[2] == "QUADPOINT").Select(w => new[] { Of(w, "QUADX"), Of(w, "QUADY"), Of(w, "QUADZ") }).Chunk(4)];
            }
            if (V("GROUP") is not { } g || V("DEFINEDBY") is not ("Group" or "Quads") || quads is not null && !Whole(quads)) { left++; continue; }
            cuts.Add(new(E2kText.Unquote(t[1]), g, V("X") is null ? null : (N(V("X")), N(V("Y")), N(V("Z")))) { Turn = [N(V("ROTABOUTZ")), N(V("ROTABOUTYY")), N(V("ROTABOUTXXX"))], Quads = quads, Negative = V("CUTSIDE")?.StartsWith("Neg", StringComparison.Ordinal) == true });
        }
        // a SAP2000 model's: its group is on the line, the rest in the table // SAP2000 itself
        var groups = StructureExtras.Cuts(m).GroupBy(c => c.Name).ToDictionary(g => g.Key, g => g.First().Group, StringComparer.Ordinal);
        foreach (var r in m.DefinitionTables?.GetValueOrDefault(StructureExtras.CutTable) ?? [])
        {
            string? V(string key) => r.GetValueOrDefault(key);
            if (V("ResultType") != (design ? "Design" : "Analysis")) continue;
            if (V("Name") is not { } name || cuts.Any(c => c.Name == name)) continue;
            // anything it says beyond these (axes of its own) is left to the program
            string[] plain = ["Name", "ResultType", "ResultLoc", "LocX", "LocY", "LocZ", "RotAboutZ", "RotAboutY", "RotAboutX", "DefinedBy", "Quads", "ElemSide", .. design ? new[] { "DesignType", "DesignAngle" } : []];
            if (design && (V("DesignType") is not ("Wall" or "Spandrel" or "Slab") || N(V("RotAboutZ")) != 0 || N(V("RotAboutY")) != 0 || N(V("RotAboutX")) != 0)) { left++; continue; }
            // a wall's P is upright and V2 along it, a spandrel's and a slab's P along it and V2 upright (RS15, both angles)
            var (sin, cos) = Math.SinCos(N(V("DesignAngle")) * Math.PI / 180);
            double[][]? axes = !design ? null : V("DesignType") == "Wall" ? [[0, 0, 1], [cos, sin, 0], [-sin, cos, 0]] : [[cos, sin, 0], [0, 0, 1], [sin, -cos, 0]];
            bool Said(string k) => V(k) is { Length: > 0 } v && !(k == "AdvanceAxes" && v == "No");
            var drawn = V("DefinedBy") is { } by && by.StartsWith("Quad", StringComparison.Ordinal);
            double[][][]? quads = drawn ? [.. (V("Quads") ?? "").Split('|').Select(q => q.Split(';').Select(p => p.Split(',').Select(x => double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : double.NaN).ToArray()).ToArray())] : null;
            if (r.Keys.Except(plain).Any(Said) || groups.GetValueOrDefault(name) is not { Length: > 0 } g || V("DefinedBy") is { Length: > 0 } and not "Group" && !drawn || quads is not null && !Whole(quads)) { left++; continue; }
            cuts.Add(new(name, g, V("ResultLoc") is "Default" or null ? null : (N(V("LocX")), N(V("LocY")), N(V("LocZ")))) { Turn = [N(V("RotAboutZ")), N(V("RotAboutY")), N(V("RotAboutX"))], Quads = quads, Negative = V("ElemSide")?.StartsWith("Neg", StringComparison.Ordinal) == true, Design = axes });
        }
        static bool Whole(double[][][] quads) => quads.Length > 0 && quads.All(q => q.Length == 4 && q.All(p => p.Length == 3 && p.All(double.IsFinite)));
        return (cuts, left);
    }

    /// <summary>The table, of each load case whose member forces the files give (<see cref="SolvedResults.HasEndForces"/>); null when no cut can be made.</summary>
    /// <param name="each">Given the rows of each step of the load cases of several (<see cref="StepRows"/>), of an ETABS model.</param>
    /// <param name="drawn">Only this cut, drawn on a view and not kept in the model: its group is All, or the kinds of objects ticked on the form (<see cref="Line"/>).</param>
    internal static TableData? Make(SolvedResults solved, OfflineEtabs model, CsiProgram program, IReadOnlyList<string> cases, IReadOnlySet<string> ritz, Func<bool>? stop = null, Dictionary<string, List<string[]>>? each = null, bool design = false, Def? drawn = null)
    {
        var m = model.Model;
        var defs = drawn is null ? Defs(m, design).Cuts : [drawn];
        if (defs.Count == 0) return null;
        var (unit, xyz) = (solved.LengthScale, solved.Members.Xyz);
        var near = Math.Max(1e-3 * Math.Max(1, unit < 0.1 ? 1 : unit), 2e-6 * Enumerable.Range(0, xyz.Length / 3).Max(i => Math.Abs(xyz[3 * i + 2] * unit)));
        double[] P(int joint) => [xyz[3 * joint] * unit, xyz[3 * joint + 1] * unit, xyz[3 * joint + 2] * unit];
        var groups = drawn is null ? GroupDefs.Groups(m).GroupBy(g => g.Name).ToDictionary(g => g.Key, g => g.First().Members, StringComparer.Ordinal) : [];
        var levels = new StoryLevels(m);
        var points = m.Points.GroupBy(p => p.Name).ToDictionary(g => g.Key, g => g.First());
        var lines = Physical.Frames(m).GroupBy(f => (f.Label, f.Story)).ToDictionary(g => g.Key, g => g.First());
        var areas = Physical.Areas(m).GroupBy(a => (a.Label, a.Story)).ToDictionary(g => g.Key, g => g.First());
        var places = new Dictionary<(long, long, long), List<int>>();
        static long Cell(double v) => (long)Math.Floor(v);
        for (var i = 0; i < xyz.Length / 3; i++)
        {
            var p = P(i);
            var at = (Cell(p[0]), Cell(p[1]), Cell(p[2]));
            if (!places.TryGetValue(at, out var list)) places[at] = list = [];
            list.Add(i);
        }
        IEnumerable<int> JointsAt(double x, double y, double z)
        {
            for (var i = Cell(x - near); i <= Cell(x + near); i++) for (var j = Cell(y - near); j <= Cell(y + near); j++) for (var k = Cell(z - near); k <= Cell(z + near); k++)
                foreach (var n in places.GetValueOrDefault((i, j, k), []))
                    if (P(n) is var p && Math.Abs(p[0] - x) <= near && Math.Abs(p[1] - y) <= near && Math.Abs(p[2] - z) <= near) yield return n;
        }
        // a panel zone or a hinge puts a joint of the program's own (~382) on the model's: the group holds the model's
        int? Own(double x, double y, double z)
        {
            var at = JointsAt(x, y, z).ToList();
            if (at.Count > 1) at = at.Where(j => !solved.JointName(j).StartsWith('~')).ToList();
            return at.Count == 1 ? at[0] : null;
        }
        var framesOf = Enumerable.Range(0, solved.Members.Frames.Count).SelectMany(k => new[] { (J: solved.Members.Frames[k].Frame.I, k), (solved.Members.Frames[k].Frame.J, k) }).ToLookup(x => x.J, x => x.k);
        var shellsOf = Enumerable.Range(0, solved.Members.Shells.Count).SelectMany(k => solved.Members.Shells[k].Joints.Distinct().Select(j => (j, k))).ToLookup(x => x.j, x => x.k);

        List<int> frames = [], shells = [];
        Dictionary<int, int> frameAt = [], shellAt = [];
        static int Place(Dictionary<int, int> at, List<int> list, int k) { if (!at.TryGetValue(k, out var i)) { at[k] = i = list.Count; list.Add(k); } return i; }
        var made = new List<(Def Def, double[] Middle, List<(bool Shell, int Element, int Corner, double[] Arm, double[]? Way)> At)>();
        var etabs = program.Key == CsiProgram.Etabs.Key; // ETABS itself
        var ties = etabs ? new Ties(solved, near) : null; // what other elements tie to an element's edges, in ETABS only
        foreach (var d in defs)
        {
            var everything = d.Group.Equals("All", StringComparison.OrdinalIgnoreCase);
            if (d.Kinds is { } kinds) groups[d.Group] = [.. lines.Values.Where(f => kinds.Contains(f.Kind + "s")).Select(f => ("LINE", f.Label, f.Story)), .. areas.Values.Where(a => kinds.Contains(a.Kind == AreaKind.Wall ? "Walls" : "Floors")).Select(a => ("AREA", a.Label, a.Story))];
            if (!groups.TryGetValue(d.Group, out var members)) { if (d.Quads is null || !everything) continue; members = []; }
            if (d.Quads is not null) { if (Drawn(d, everything ? null : members) is { } cut) made.Add(cut); continue; }
            var joints = new List<int>(); var known = true;
            foreach (var (type, label, story) in members.Where(x => x.Type == "POINT"))
            {
                if (!points.TryGetValue(label, out var p) || levels.Index(story) is < 0) { known = false; break; }
                var q = levels.At(p, levels.Index(story));
                if (Own(q.X, q.Y, q.Z) is not { } own) { known = false; break; }
                joints.Add(own);
            }
            if (!known || joints.Count == 0) continue;
            double[] middle = d.At is { } at ? [at.X, at.Y, at.Z] : [joints.Average(j => P(j)[0]), joints.Average(j => P(j)[1]), joints.Average(j => P(j)[2])];
            var here = joints.ToHashSet();
            var sum = new List<(bool, int, int, double[], double[]?)>();
            var sides = new HashSet<(int From, int To)>();
            double[] Arm(int j) => P(j).Zip(middle, (a, b) => a - b).ToArray();
            foreach (var (type, label, story) in members.Where(x => x.Type != "POINT"))
            {
                if (type == "LINE" && lines.TryGetValue((label, story), out var f))
                {
                    // the pieces the program cut it into lie on it: those that end at a joint of the group count
                    double[] a = [f.I.X, f.I.Y, f.I.Z], b = [f.J.X, f.J.Y, f.J.Z];
                    var length = Math.Sqrt(a.Zip(b, (p, q) => (p - q) * (p - q)).Sum());
                    bool On(int joint) => P(joint) is var p && Math.Abs(Dist(p, a) + Dist(p, b) - length) <= near;
                    foreach (var k in joints.SelectMany(j => framesOf[j]).Distinct().Where(k => solved.Members.Frames[k].Frame is var e && On(e.I) && On(e.J)))
                    {
                        var e = solved.Members.Frames[k].Frame;
                        foreach (var (j, corner) in new[] { (e.I, 0), (e.J, 1) }) if (here.Contains(j)) sum.Add((false, Place(frameAt, frames, k), corner, Arm(j), null));
                    }
                    // both ends in the group and cut in between: whether the joints between count has not been seen
                    if (joints.SelectMany(j => framesOf[j]).Distinct().Count(k => solved.Members.Frames[k].Frame is var e && On(e.I) && On(e.J)) > 1 && here.Overlaps(JointsAt(a[0], a[1], a[2])) && here.Overlaps(JointsAt(b[0], b[1], b[2]))) known = false;
                    // ends at the group's joints that no piece reaches: the member is not what the files hold
                    if (JointsAt(a[0], a[1], a[2]).Concat(JointsAt(b[0], b[1], b[2])).Any(j => here.Contains(j) && !framesOf[j].Any(k => On(solved.Members.Frames[k].Frame.I) && On(solved.Members.Frames[k].Frame.J)))) known = false;
                }
                else if (type == "AREA" && areas.TryGetValue((label, story), out var area))
                {
                    var corners = area.Corners.Select(c => Own(c.X, c.Y, c.Z)).ToList();
                    if (corners.Any(c => c is null)) { known = false; break; }
                    var set = corners.Select(c => c!.Value).ToHashSet();
                    if (!set.Overlaps(here) && !joints.Exists(j => OnArea(area, P(j)))) continue;
                    if (ShellsIn(area) is not { Count: > 0 } pieces) { known = false; break; }
                    // the mesh's joints along an edge whose two ends are in the group count as well (CUA of ETABS 23.2's W78t, a wall cut in three by four, 2027-01-02:
                    // without them its F1 was -2,896 N, not -15,795). Of an area with three corners or more in the group, or in SAP2000, that has not been seen.
                    double[] Corner(int i) => area.Corners[i % area.Corners.Count] is var q ? [q.X, q.Y, q.Z] : [];
                    var edges = Enumerable.Range(0, corners.Count).Where(i => here.Contains(corners[i]!.Value) && here.Contains(corners[(i + 1) % corners.Count]!.Value)).ToList();
                    var between = pieces.SelectMany(k => solved.Members.Shells[k].Joints).Distinct().Where(j => !here.Contains(j) && edges.Exists(i => Away(P(j), Corner(i), Corner(i + 1)) <= near)).ToHashSet();
                    if (pieces.Count > 1 && corners.Count(c => here.Contains(c!.Value)) > 2 || between.Count > 0 && !etabs) { known = false; break; }
                    between.UnionWith(here);
                    foreach (var k in pieces)
                    {
                        var js = solved.Members.Shells[k].Joints;
                        for (var c = 0; c < js.Length; c++) if (between.Contains(js[c])) sum.Add((true, Place(shellAt, shells, k), c, Arm(js[c]), null));
                        for (var c = 0; c < js.Length; c++) if (between.Contains(js[c]) != between.Contains(js[(c + 1) % js.Length])) sides.Add(between.Contains(js[c]) ? (js[(c + 1) % js.Length], js[c]) : (js[c], js[(c + 1) % js.Length]));
                    }
                }
                else { known = false; break; }
            }
            // what other elements tie to their sides comes along (SGW of RS9). A tied joint that is in the group itself has not been seen.
            if (known && ties is not null) known = sides.All(x => ties.Held(x.From, x.To).All(on => !here.Contains(on) && Put(sum, ties.Arriving(on, x.From, x.To), Arm(x.To))));
            if (known && sum.Count > 0) made.Add((d, middle, sum));
        }
        if (made.Count == 0) return null;

        bool OnArea(PhysicalArea area, double[] p) => Enumerable.Range(0, 3).All(a => p[a] >= area.Corners.Min(c => a == 0 ? c.X : a == 1 ? c.Y : c.Z) - near && p[a] <= area.Corners.Max(c => a == 0 ? c.X : a == 1 ? c.Y : c.Z) + near);

        // the pieces the program cut an area into: those whose joints all lie on it. Null when they do not cover it
        List<int>? ShellsIn(PhysicalArea area)
        {
            var own = area.Corners.Select(x => Own(x.X, x.Y, x.Z)).ToList();
            if (!own.Contains(null) && shellsOf[own[0]!.Value].Where(k => own.ToHashSet().SetEquals(solved.Members.Shells[k].Joints.Select(j => (int?)j))).Take(2).ToList() is { Count: 1 } one) return one;
            double[][] c = [.. area.Corners.Select(x => new[] { x.X, x.Y, x.Z })];
            var normal = new double[3];
            for (var k = 0; k < c.Length; k++) { var n = Cross(Less(c[k], c[0]), Less(c[(k + 1) % c.Length], c[0])); for (var a = 0; a < 3; a++) normal[a] += n[a]; }
            var size = Math.Sqrt(Dot(normal, normal));
            if (!(size > 0)) return null;
            for (var a = 0; a < 3; a++) normal[a] /= size;
            bool On(double[] p) => Math.Abs(Dot(Less(p, c[0]), normal)) <= near && Inside(p, c, normal) is not false;
            double[] low = [.. Enumerable.Range(0, 3).Select(a => c.Min(x => x[a]) - near)], high = [.. Enumerable.Range(0, 3).Select(a => c.Max(x => x[a]) + near)];
            var found = new List<int>(); var covered = 0.0;
            for (var k = 0; k < solved.Members.Shells.Count; k++)
            {
                var first = solved.Members.Shells[k].Joints is { Length: > 0 } of ? 3 * of[0] : -1;
                if (first < 0 || Enumerable.Range(0, 3).Any(a => xyz[first + a] * unit < low[a] || xyz[first + a] * unit > high[a])) continue;
                double[][] q = [.. solved.Members.Shells[k].Joints.Select(P)];
                if (q.Length == 0 || !q.All(On) || !On([.. Enumerable.Range(0, 3).Select(a => q.Average(p => p[a]))])) continue;
                found.Add(k);
                for (var i = 1; i + 1 < q.Length; i++) { var n = Cross(Less(q[i], q[0]), Less(q[i + 1], q[0])); covered += Math.Abs(Dot(n, normal)); }
            }
            return Math.Abs(covered - size) <= 1e-3 * size ? found : null;
        }

        // adds what a tie puts on a place; false when that can't be told
        bool Put(List<(bool, int, int, double[], double[]?)> sum, List<Ties.Part>? parts, double[] arm)
        {
            foreach (var (frame, element, corner, way) in parts ?? []) sum.Add((!frame, frame ? Place(frameAt, frames, element) : Place(shellAt, shells, element), corner, arm, way));
            return parts is not null;
        }

        // a cut by drawn areas; null when it is left to the program
        (Def, double[], List<(bool, int, int, double[], double[]?)>)? Drawn(Def d, IReadOnlyList<(string Type, string Label, string Story)>? only)
        {
            HashSet<int>? framed = null, shelled = null;
            if (only is not null)
            {
                framed = []; shelled = [];
                foreach (var (type, label, story) in only)
                    if (type == "POINT") continue;
                    else if (type == "LINE" && lines.TryGetValue((label, story), out var f))
                    {
                        double[] a = [f.I.X, f.I.Y, f.I.Z], b = [f.J.X, f.J.Y, f.J.Z];
                        var length = Dist(a, b);
                        bool On(int joint) => P(joint) is var p && Math.Abs(Dist(p, a) + Dist(p, b) - length) <= near;
                        framed.UnionWith(Enumerable.Range(0, solved.Members.Frames.Count).Where(k => On(solved.Members.Frames[k].Frame.I) && On(solved.Members.Frames[k].Frame.J)));
                    }
                    else if (type == "AREA" && areas.TryGetValue((label, story), out var area) && ShellsIn(area) is { } pieces) shelled.UnionWith(pieces);
                    else return null;
            }
            var used = new List<(bool Shell, int Element, int Corner, int Joint)>();
            var sides = new HashSet<(int From, int To, bool Joint, int On)>();
            foreach (var q in d.Quads!)
            {
                var normal = Cross(Less(q[1], q[0]), Less(q[2], q[0]));
                var size = Math.Sqrt(Dot(normal, normal));
                if (!(size > 0)) return null;
                for (var a = 0; a < 3; a++) normal[a] /= size;
                if (Math.Abs(Dot(Less(q[3], q[0]), normal)) > near) return null; // not flat
                double Off(int joint) => Dot(Less(P(joint), q[0]), normal);
                // all the way through: every edge that goes from one side to the other does so inside the area. Null when that is too near to say
                bool? Cuts(IReadOnlyList<int> joints, bool ring)
                {
                    var side = joints.Select(Off).ToArray();
                    if (!side.Any(x => x > near) || side.All(x => x > near)) return false;
                    bool? all = true;
                    for (var i = 0; i < (ring ? joints.Count : joints.Count - 1); i++)
                    {
                        int k = (i + 1) % joints.Count; double a = side[i], b = side[k];
                        if (a > near == b > near) continue;
                        double[] from = P(joints[i]), to = P(joints[k]);
                        var t = a > near ? b >= -near ? 1 : a / (a - b) : a >= -near ? 0 : a / (a - b);
                        var hit = Inside([.. from.Zip(to, (x, y) => x + (y - x) * t)], q, normal);
                        if (hit is null) all = null; else if (hit is false) return false;
                    }
                    return all;
                }
                for (var k = 0; k < solved.Members.Frames.Count; k++)
                {
                    if (framed is not null && !framed.Contains(k)) continue;
                    var e = solved.Members.Frames[k].Frame;
                    if (Cuts([e.I, e.J], false) is not { } cut) return null;
                    if (!cut) continue;
                    if (Off(e.I) > near != d.Negative) used.Add((false, k, 0, e.I));
                    if (Off(e.J) > near != d.Negative) used.Add((false, k, 1, e.J));
                }
                for (var k = 0; k < solved.Members.Shells.Count; k++)
                {
                    if (shelled is not null && !shelled.Contains(k)) continue;
                    var js = solved.Members.Shells[k].Joints;
                    if (js.Length == 0 || Cuts(js, true) is not { } cut) return null;
                    if (cut) for (var c = 0; c < js.Length; c++) if (Off(js[c]) > near != d.Negative) used.Add((true, k, c, js[c]));
                    // joints tied to an edge that is cut: their forces go to its ends, and come off the joint itself where that is on the side taken (SQ1, SQ4, SQ5 of RS9)
                    for (var c = 0; cut && ties is not null && c < js.Length; c++)
                    {
                        var (to, other) = (js[c], js[(c + 1) % js.Length]);
                        if (Off(to) > near == Off(other) > near) continue;
                        if (Off(to) > near == d.Negative) (to, other) = (other, to);
                        foreach (var on in ties.Held(other, to)) sides.Add((other, to, Off(on) > near != d.Negative, on));
                    }
                }
                // what is not worked out here must not be cut
                if (solved.Members.Solids.Any(s => Cuts(s.Joints, true) is not false) || solved.Members.Planes.Any(p => Cuts(p.Joints, true) is not false) || (solved.Links ?? []).Any(l => l.I >= 0 && Cuts([l.I, l.J], false) is not false)) return null;
            }
            if (used.Count == 0) return null;
            var joints = used.Select(x => x.Joint).Concat(sides.Where(x => x.Joint).Select(x => x.On)).Distinct().Select(P).ToList();
            double[] middle = d.At is { } at ? [at.X, at.Y, at.Z] : [joints.Average(p => p[0]), joints.Average(p => p[1]), joints.Average(p => p[2])];
            List<(bool, int, int, double[], double[]?)> sum = [.. used.Select(x => (x.Shell, x.Shell ? Place(shellAt, shells, x.Element) : Place(frameAt, frames, x.Element), x.Corner, Less(P(x.Joint), middle), (double[]?)null))];
            foreach (var (from, to, joint, on) in sides)
            {
                if (joint && ties!.FixedTo(on) == to) continue; // what it gives the end is what comes off it
                if (!Put(sum, ties!.Arriving(on, from, to), Less(P(to), middle)) || joint && !Put(sum, ties.Leaving(on, from, to), Less(P(on), middle))) return null;
            }
            return (d, middle, sum);
        }

        // whether a point of an area's plane is inside it: null on its edge, as near as that is known
        bool? Inside(double[] p, double[][] q, double[] normal)
        {
            var turns = 0.0;
            for (var k = 0; k < q.Length; k++)
            {
                double[] a = Less(q[k], p), b = Less(q[(k + 1) % q.Length], p);
                if (Away(p, q[k], q[(k + 1) % q.Length]) <= near) return null;
                turns += Math.Atan2(Dot(Cross(a, b), normal), Dot(a, b));
            }
            return Math.Abs(turns) > Math.PI;
        }

        var rows = made.Select(_ => new List<string[]>()).ToList();
        var whole2 = made.Select(_ => true).ToArray();
        static string Shown(double v) => (Math.Abs(v) < 5e-5 ? 0 : Math.Round(v, 4)).ToString("G12", CultureInfo.InvariantCulture);
        foreach (var name in cases)
        {
            if (stop?.Invoke() == true) return null;
            if (solved.IsSpectrum(name) && solved.HasEndForcesOfModes(name))
            {
                var sums = solved.SpectrumSums(name, frames, shells, forces => [.. Enumerable.Range(0, made.Count).Select(i => Sum(i, forces))]);
                for (var i = 0; i < made.Count; i++) rows[i].Add([made[i].Def.Name, name, "LinRespSpec", "Max", "", .. sums[i].Select(Shown), .. made[i].Middle.Select(Shown)]);
                continue;
            }
            if (solved.HistoryOf(name) is { } history && solved.HasEndForcesOfModes(name))
            {
                double[][]? high = null, low = null;
                var listed = each is not null && etabs && StepRows.Few(history.Steps, made.Count);
                var at = 0;
                foreach (var of in solved.HistorySums(name, frames, shells, forces => [.. Enumerable.Range(0, made.Count).Select(i => Sum(i, forces))]))
                {
                    if (listed) for (var i = 0; i < made.Count; i++) Row(i, StepRows.Type, solved.StepName(name, at).ToString("G10", CultureInfo.InvariantCulture), of[i]);
                    high = high is null ? of : [.. high.Zip(of, (a, b) => a.Zip(b, Math.Max).ToArray())]; low = low is null ? of : [.. low.Zip(of, (a, b) => a.Zip(b, Math.Min).ToArray())];
                    at++;
                }
                for (var i = 0; i < made.Count; i++) { Row(i, "Max", "", high![i]); Row(i, "Min", "", low![i]); }
                continue;
            }
            if (solved.NonlinearSteps(name) is > 0 and var kept)
            {
                if (each is null || !etabs || !StepRows.Few(kept, made.Count)) continue;
                for (var s = 0; s < kept; s++) { var on = solved.NonlinearForces(name, s, frames, shells); for (var i = 0; i < made.Count; i++) Row(i, StepRows.Type, solved.StepName(name, s).ToString("G10", CultureInfo.InvariantCulture), Sum(i, on)); }
                continue;
            }
            if (!solved.HasEndForces(name)) continue;
            var modes = solved.IsModes(name);
            var steps = modes ? solved.ModesOfCase(name) : Math.Max(1, solved.StepsOfCase(name));
            var most = made.Select(_ => (double[]?)null).ToArray(); var least = made.Select(_ => (double[]?)null).ToArray();
            for (var s = 0; s < steps; s++)
            {
                var forces = solved.EndForces(name, s, frames, shells);
                for (var i = 0; i < made.Count; i++)
                {
                    var v = Sum(i, forces);
                    if (modes || steps == 1) Row(i, modes ? "Mode" : "", modes ? (s + 1).ToString(CultureInfo.InvariantCulture) : "", v);
                    else
                    {
                        if (each is not null) Row(i, StepRows.Type, (s + 1).ToString(CultureInfo.InvariantCulture), v);
                        most[i] = most[i] is { } a ? a.Zip(v, Math.Max).ToArray() : v; least[i] = least[i] is { } b ? b.Zip(v, Math.Min).ToArray() : v;
                    }
                }
            }
            for (var i = 0; i < made.Count; i++) if (most[i] is { } a) { Row(i, "Max", "", a); Row(i, "Min", "", least[i]!); }

            void Row(int i, string step, string number, double[] v) => rows[i].Add([made[i].Def.Name, name, solved.TypeOf(name, ritz), step, number, .. v.Select(Shown), .. made[i].Middle.Select(Shown)]);
        }

        double[] Sum(int i, double[]?[] forces)
        {
            var v = new double[6];
            foreach (var (shell, element, corner, arm, way) in made[i].At)
            {
                if (forces[shell ? frames.Count + element : element] is not { } f) { whole2[i] = false; break; }
                double fx = f[6 * corner], fy = f[6 * corner + 1], fz = f[6 * corner + 2], mx = f[6 * corner + 3], my = f[6 * corner + 4], mz = f[6 * corner + 5];
                if (way is not null)
                {
                    double On(int r) => way[r] * fx + way[r + 1] * fy + way[r + 2] * fz + way[r + 3] * mx + way[r + 4] * my + way[r + 5] * mz;
                    (fx, fy, fz, mx, my, mz) = (On(0), On(6), On(12), On(18), On(24), On(30));
                }
                v[0] += fx; v[1] += fy; v[2] += fz;
                v[3] += mx + arm[1] * fz - arm[2] * fy; v[4] += my + arm[2] * fx - arm[0] * fz; v[5] += mz + arm[0] * fy - arm[1] * fx;
            }
            if (made[i].Def.Design is { } d) return [Dot(d[0], v), Dot(d[1], v), Dot(d[2], v), Dot(d[0], v[3..]), -Dot(d[1], v[3..]), Dot(d[2], v[3..])];
            return made[i].Def.Turn is [0, 0, 0] ? v : Turned(v, made[i].Def.Turn);
        }
        var all = rows.Where((_, i) => whole2[i]).SelectMany(r => r).ToList();
        if (each is not null && all.Where(r => r[3] == StepRows.Type).ToList() is { Count: > 0 } some) { each[Name] = some; all = all.Where(r => r[3] != StepRows.Type).ToList(); }
        return all.Count == 0 ? null : new(["SectionCut", "OutputCase", "CaseType", "StepType", etabs ? "StepNumber" : "StepNum", .. design ? new[] { "P", "V2", "V3", "T", "M2", "M3" } : ["F1", "F2", "F3", "M1", "M2", "M3"], .. etabs ? new[] { "X", "Y", "Z" } : ["GlobalX", "GlobalY", "GlobalZ"]], all);
    }

    /// <summary>The results a run's own files hold, in the units the model is shown in.</summary>
    internal static SolvedResults? Open(string file, OfflineEtabs model, out string? why)
    {
        var units = model.Info();
        var loads = model.Model.LoadCases.Where(c => c.Name.Length > 0).DistinctBy(c => c.Name).ToDictionary(c => c.Name, EarlyResults.LoadsOf, StringComparer.Ordinal);
        var solved = SolvedResults.Early(file, Path.GetDirectoryName(file)!, SolvedResults.CasesOf(model.Model), loads, units.Force, units.Length, out why);
        solved?.Give(model.Model);
        return solved;
    }

    /// <summary>Both sides of a cut drawn on a view for a response spectrum: {ok, Left: [6], Right: [6]}; {ok, other: true} for a load case of another kind.</summary>
    internal static System.Text.Json.Nodes.JsonObject Spectrum(SolvedResults solved, OfflineEtabs model, CsiProgram program, string name, double[] a, double[] b, double[] up, double[] at, double degrees, IReadOnlySet<string>? kinds)
    {
        if (!solved.IsSpectrum(name)) return new() { ["ok"] = true, ["other"] = true };
        var answer = new System.Text.Json.Nodes.JsonObject { ["ok"] = true };
        foreach (var left in new[] { true, false })
        {
            var made = solved.HasEndForcesOfModes(name) ? Make(solved, model, program, [name], new HashSet<string>(), drawn: Line(a, b, up, at, degrees, left, kinds)) : null;
            if (made?.Rows is not [var row]) return new() { ["ok"] = false, ["error"] = $"The forces of {name} at this line can't be told from the run's files: the line cuts nothing, a link, or runs along the edge of an element. Move it a little, or define the cut (Define > Section Cuts) and run." };
            answer[left ? "Left" : "Right"] = new System.Text.Json.Nodes.JsonArray([.. row[5..11].Select(v => (System.Text.Json.Nodes.JsonNode)double.Parse(v, CultureInfo.InvariantCulture))]);
        }
        return answer;
    }

    /// <summary>
    /// Forces and moments in a cut's own axes: turned about Z, then about the second axis as it then is, then about the first (SAP2000's own direction
    /// cosines of SGT, SQ6 and SQ7 in RS8 at 30, 20 and 10 degrees, and ETABS's forces of SGT and SQ6 in RS9B).
    /// </summary>
    internal static double[] Turned(double[] v, double[] turn)
    {
        var (sa, ca) = Math.SinCos(turn[0] * Math.PI / 180); var (sb, cb) = Math.SinCos(turn[1] * Math.PI / 180); var (sc, cc) = Math.SinCos(turn[2] * Math.PI / 180);
        double[] one = [cb * ca, cb * sa, -sb], two = [ca * sb * sc - sa * cc, sa * sb * sc + ca * cc, cb * sc], three = Cross(one, two);
        return [Dot(one, v), Dot(two, v), Dot(three, v), Dot(one, v[3..]), Dot(two, v[3..]), Dot(three, v[3..])];
    }

    private static double[] Less(double[] a, double[] b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];
    private static double[] Cross(double[] a, double[] b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
    private static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];

    /// <summary>How far a point is from the line between two others.</summary>
    private static double Away(double[] p, double[] a, double[] b)
    {
        double[] along = Less(b, a), at = Less(p, a);
        var size = Dot(along, along);
        var t = size > 0 ? Math.Clamp(Dot(along, at) / size, 0, 1) : 0;
        return Dist(p, [a[0] + t * along[0], a[1] + t * along[1], a[2] + t * along[2]]);
    }

    private static double Dist(double[] a, double[] b) => Math.Sqrt(a.Zip(b, (p, q) => (p - q) * (p - q)).Sum());
}
