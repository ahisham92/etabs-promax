using System.Globalization;
using CsiProMax.Assistant.Etabs;
using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// The table "Section Cut Forces - Analysis" from the program's result files, for the cuts by a group (Ahmed 2026-12-31: every result of a large
/// model in seconds). A cut's forces are the sum of what the group's members put on the group's joints, in the building's axes, with the moments
/// about the middle of all the group's joints or the place the user gave (ETABS 23.2's and SAP2000 26.3's own runs with cuts through columns,
/// 2026-12-31). A cut is left to the program when it is turned, is by a drawn area, has an area cut by the mesh, or holds a link, solid, cable or tendon:
/// none of those has been held against the program's own values yet.
/// </summary>
internal static class EarlyCuts
{
    internal const string Name = "Section Cut Forces - Analysis";

    internal sealed record Def(string Name, string Group, (double X, double Y, double Z)? At);

    /// <summary>The cuts that can be made, and how many of the model's cannot.</summary>
    internal static (List<Def> Cuts, int Left) Defs(StructuralModel m)
    {
        static double N(string? v) => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : 0;
        var cuts = new List<Def>(); var left = 0;
        foreach (var t in m.Passthrough.Where(r => r.Heading == "SECTION CUTS").SelectMany(r => r.Lines).Select(E2kText.Tokenize).Where(t => t.Count > 3 && t[0] == "SECTIONCUT" && t[2] == "DEFINEDBY"))
        {
            string? V(string key) => t.IndexOf(key) is >= 2 and var i && i + 1 < t.Count ? E2kText.Unquote(t[i + 1]) : null;
            if (V("CUTFOR") is not "Analysis") continue; // the design cuts have a table of their own
            if (V("DEFINEDBY") != "Group" || V("GROUP") is not { } g || N(V("ROTABOUTZ")) != 0 || N(V("ROTABOUTYY")) != 0 || N(V("ROTABOUTXXX")) != 0) { left++; continue; }
            cuts.Add(new(E2kText.Unquote(t[1]), g, V("X") is null ? null : (N(V("X")), N(V("Y")), N(V("Z")))));
        }
        // a SAP2000 model's: its group is on the line, the rest in the table // SAP2000 itself
        var groups = StructureExtras.Cuts(m).GroupBy(c => c.Name).ToDictionary(g => g.Key, g => g.First().Group, StringComparer.Ordinal);
        foreach (var r in m.DefinitionTables?.GetValueOrDefault(StructureExtras.CutTable) ?? [])
        {
            string? V(string key) => r.GetValueOrDefault(key);
            if (V("ResultType") != "Analysis") continue;
            if (V("Name") is not { } name || cuts.Any(c => c.Name == name)) continue;
            // anything it says beyond a plain cut by a group (a drawn area, axes of its own) is left to the program
            string[] plain = ["Name", "ResultType", "ResultLoc", "LocX", "LocY", "LocZ", "RotAboutZ", "RotAboutY", "RotAboutX"];
            if (r.Keys.Except(plain).Any(k => V(k) is { Length: > 0 }) || groups.GetValueOrDefault(name) is not { Length: > 0 } g || N(V("RotAboutZ")) != 0 || N(V("RotAboutY")) != 0 || N(V("RotAboutX")) != 0) { left++; continue; }
            cuts.Add(new(name, g, V("ResultLoc") is "Default" or null ? null : (N(V("LocX")), N(V("LocY")), N(V("LocZ")))));
        }
        return (cuts, left);
    }

    /// <summary>The table, of each load case whose member forces the files give (<see cref="SolvedResults.HasEndForces"/>); null when no cut can be made.</summary>
    /// <param name="each">Given the rows of each step of the load cases of several (<see cref="StepRows"/>), of an ETABS model.</param>
    internal static TableData? Make(SolvedResults solved, OfflineEtabs model, CsiProgram program, IReadOnlyList<string> cases, IReadOnlySet<string> ritz, Func<bool>? stop = null, Dictionary<string, List<string[]>>? each = null)
    {
        var m = model.Model;
        var defs = Defs(m).Cuts;
        if (defs.Count == 0) return null;
        var (unit, xyz) = (solved.LengthScale, solved.Members.Xyz);
        var near = Math.Max(1e-3 * Math.Max(1, unit < 0.1 ? 1 : unit), 2e-6 * Enumerable.Range(0, xyz.Length / 3).Max(i => Math.Abs(xyz[3 * i + 2] * unit)));
        double[] P(int joint) => [xyz[3 * joint] * unit, xyz[3 * joint + 1] * unit, xyz[3 * joint + 2] * unit];
        var groups = GroupDefs.Groups(m).GroupBy(g => g.Name).ToDictionary(g => g.Key, g => g.First().Members, StringComparer.Ordinal);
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
        var made = new List<(Def Def, double[] Middle, List<(bool Shell, int Element, int Corner, double[] Arm)> At)>();
        foreach (var d in defs)
        {
            if (!groups.TryGetValue(d.Group, out var members)) continue;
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
            var sum = new List<(bool, int, int, double[])>();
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
                        foreach (var (j, corner) in new[] { (e.I, 0), (e.J, 1) }) if (here.Contains(j)) sum.Add((false, Place(frameAt, frames, k), corner, Arm(j)));
                    }
                    // ends at the group's joints that no piece reaches: the member is not what the files hold
                    if (JointsAt(a[0], a[1], a[2]).Concat(JointsAt(b[0], b[1], b[2])).Any(j => here.Contains(j) && !framesOf[j].Any(k => On(solved.Members.Frames[k].Frame.I) && On(solved.Members.Frames[k].Frame.J)))) known = false;
                }
                else if (type == "AREA" && areas.TryGetValue((label, story), out var area))
                {
                    var corners = area.Corners.Select(c => Own(c.X, c.Y, c.Z)).ToList();
                    if (corners.Any(c => c is null)) { known = false; break; }
                    var set = corners.Select(c => c!.Value).ToHashSet();
                    if (!set.Overlaps(here)) continue;
                    if (shellsOf[corners[0]!.Value].Where(k => set.SetEquals(solved.Members.Shells[k].Joints)).Take(2).ToList() is not { Count: 1 } whole) { known = false; break; }
                    var js = solved.Members.Shells[whole[0]].Joints;
                    for (var c = 0; c < js.Length; c++) if (here.Contains(js[c])) sum.Add((true, Place(shellAt, shells, whole[0]), c, Arm(js[c])));
                }
                else { known = false; break; }
            }
            if (known && sum.Count > 0) made.Add((d, middle, sum));
        }
        if (made.Count == 0) return null;

        var etabs = program.Key == CsiProgram.Etabs.Key; // ETABS itself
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
            if (etabs && solved.HistoryOf(name) is { } history && solved.HasEndForcesOfModes(name)) // SAP2000 puts the members' own masses in, which are not in the files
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
                        if (each is not null && etabs) Row(i, StepRows.Type, (s + 1).ToString(CultureInfo.InvariantCulture), v);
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
            foreach (var (shell, element, corner, arm) in made[i].At)
            {
                if (forces[shell ? frames.Count + element : element] is not { } f) { whole2[i] = false; break; }
                double fx = f[6 * corner], fy = f[6 * corner + 1], fz = f[6 * corner + 2];
                v[0] += fx; v[1] += fy; v[2] += fz;
                v[3] += f[6 * corner + 3] + arm[1] * fz - arm[2] * fy; v[4] += f[6 * corner + 4] + arm[2] * fx - arm[0] * fz; v[5] += f[6 * corner + 5] + arm[0] * fy - arm[1] * fx;
            }
            return v;
        }
        var all = rows.Where((_, i) => whole2[i]).SelectMany(r => r).ToList();
        if (each is not null && all.Where(r => r[3] == StepRows.Type).ToList() is { Count: > 0 } some) { each[Name] = some; all = all.Where(r => r[3] != StepRows.Type).ToList(); }
        return all.Count == 0 ? null : new(["SectionCut", "OutputCase", "CaseType", "StepType", etabs ? "StepNumber" : "StepNum", "F1", "F2", "F3", "M1", "M2", "M3", .. etabs ? new[] { "X", "Y", "Z" } : ["GlobalX", "GlobalY", "GlobalZ"]], all);
    }

    private static double Dist(double[] a, double[] b) => Math.Sqrt(a.Zip(b, (p, q) => (p - q) * (p - q)).Sum());
}
