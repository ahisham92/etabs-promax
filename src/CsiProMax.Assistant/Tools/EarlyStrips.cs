using System.Globalization;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// ETABS's table "Strip Forces" from its result files (Ahmed 2026-12-31: every result of a large model in seconds). A design strip's forces at a station
/// are the floor's own forces along a line across it, a hair before and a hair after the station (2 mm in a model of a 1 mm tolerance; the file keeps both
/// lines), added up with what each element has where the line meets its edges: the axial force and the moment of those along the strip, the shear out of
/// the floor, and twice the twisting moment. Where the strip's edge ends the line inside an element, the value there is the one between those two edges;
/// and when the station lies on an edge of the element's, it is that edge's own. All 3,264 values of four load cases are ETABS 23.2's to the last digit it
/// shows (strips.zip, a floor of an uneven mesh and an even one, 2026-12-31). The strips of that model have no axial force and run along X: the others
/// are made the same way, and are held against the program's own table after the Run as every made table is.
/// </summary>
internal static class EarlyStrips
{
    internal const string Name = "Strip Forces";

    /// <summary>The program adds a strip's forces up in single precision: a twist that is left of two large ones is no more exact than this share of them (27,008.04 beside 27,007.94 N-mm, left of 1,399,000 a side).</summary>
    internal const double Rough = 5e-8;

    private static readonly string[] Fields = ["Story", "StripObject", "Station", "Location", "OutputCase", "CaseType", "StepType", "StepNumber", "P", "V2", "T", "M3", "CutWidth", "GlobalX", "GlobalY", "GlobalZ"];

    /// <summary>A value at a place as so much of each corner's: an element's corner (its place among the shells asked), and how much.</summary>
    private sealed record Share(int Shell, int Corner, double Of);

    private sealed record Line(string Story, string Strip, EdbModel.StripCut Cut, double X, double Y, List<Share> Of);

    /// <summary>The table, of each load case whose shell forces the files give; null for a model without strips, or with none that can be made.</summary>
    /// <param name="each">Given the rows of each step of the load cases of several (<see cref="StepRows"/>).</param>
    internal static TableData? Make(SolvedResults solved, OfflineEtabs model, IReadOnlyList<string> cases, IReadOnlySet<string> ritz, Func<bool>? stop = null, Dictionary<string, List<string[]>>? each = null)
    {
        var drawn = SlabDefs.Strips(model.Model).GroupBy(s => s.Name).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.First().Story, StringComparer.Ordinal);
        if (drawn.Count == 0) return null;
        var shells = new List<int>();
        var axes = new List<double[]>();
        var lines = Lines(solved, EdbModel.StripCuts(solved.ModelFile), drawn, shells, axes);
        if (lines.Count == 0) return null;

        var rows = lines.Select(_ => new List<string[]>()).ToList();
        var whole = lines.Select(_ => true).ToArray();
        foreach (var name in cases)
        {
            if (stop?.Invoke() == true) return null;
            if (solved.IsSpectrum(name) && solved.HasEndForcesOfModes(name))
            {
                var most = solved.SpectrumSums(name, [], shells, All, inside: true);
                for (var i = 0; i < lines.Count; i++) Row(i, name, "Max", "", most[i]);
            }
            else if (solved.HistoryOf(name) is { } history && solved.HasEndForcesOfModes(name))
                Steps(name, history.Steps, solved.HistorySums(name, [], shells, All, inside: true), ends: true);
            else if (solved.NonlinearSteps(name) is > 0 and var kept)
            {
                if (each is not null && StepRows.Few(kept, lines.Count)) Steps(name, kept, Enumerable.Range(0, kept).Select(s => All(solved.NonlinearForces(name, s, [], shells, inside: true))), ends: false);
            }
            else if (solved.HasShellForces(name))
            {
                if (solved.IsModes(name))
                    for (var s = 0; s < solved.ModesOfCase(name); s++) { var of = All(solved.EndForces(name, s, [], shells, inside: true)); for (var i = 0; i < lines.Count; i++) Row(i, name, "Mode", (s + 1).ToString(CultureInfo.InvariantCulture), of[i]); }
                else if (Math.Max(1, solved.StepsOfCase(name)) is > 1 and var many) Steps(name, many, Enumerable.Range(0, many).Select(s => All(solved.EndForces(name, s, [], shells, inside: true))), ends: true);
                else { var of = All(solved.EndForces(name, 0, [], shells, inside: true)); for (var i = 0; i < lines.Count; i++) Row(i, name, "", "", of[i]); }
            }
        }
        // a strip with an element that is not worked out is the program's own
        var odd = lines.Where((_, i) => !whole[i]).Select(l => l.Strip).ToHashSet(StringComparer.Ordinal);
        var all = rows.Where((_, i) => !odd.Contains(lines[i].Strip)).SelectMany(r => r).ToList();
        if (each is not null && all.Where(r => r[6] == StepRows.Type).ToList() is { Count: > 0 } some) { each[Name] = some; all = all.Where(r => r[6] != StepRows.Type).ToList(); }
        return all.Count == 0 ? null : new(Fields, all);

        // each step, where there is room for them, and the largest and smallest
        void Steps(string name, int count, IEnumerable<double[][]> of, bool ends)
        {
            double[][]? high = null, low = null;
            var listed = each is not null && StepRows.Few(count, lines.Count);
            var at = 0;
            foreach (var v in of)
            {
                if (listed) for (var i = 0; i < lines.Count; i++) Row(i, name, StepRows.Type, solved.StepName(name, at).ToString("G10", CultureInfo.InvariantCulture), v[i]);
                high = high is null ? v : [.. high.Zip(v, (a, b) => a.Zip(b, Math.Max).ToArray())]; low = low is null ? v : [.. low.Zip(v, (a, b) => a.Zip(b, Math.Min).ToArray())];
                at++;
            }
            if (ends && high is not null) for (var i = 0; i < lines.Count; i++) { Row(i, name, "Max", "", high[i]); Row(i, name, "Min", "", low![i]); }
        }

        void Row(int i, string name, string step, string number, double[] v)
        {
            var l = lines[i];
            double unit = solved.LengthScale, width = Math.Sqrt(l.Cut.Left.Zip(l.Cut.Right, (a, b) => (a - b) * (a - b)).Sum());
            rows[i].Add([l.Story, l.Strip, Place(l.Cut.Station * unit), l.Cut.After ? "After" : "Before", name, solved.TypeOf(name, ritz), step, number, .. v.Select(Shown), Place(width * unit), .. l.Cut.At.Select(x => Place(x * unit))]);
        }

        double[][] All(double[]?[] forces) => [.. Enumerable.Range(0, lines.Count).Select(i => Sum(i, forces))];

        double[] Sum(int i, double[]?[] forces)
        {
            var v = new double[4];
            var l = lines[i];
            foreach (var (shell, corner, of) in l.Of)
            {
                if (forces[shell] is not { } f) { whole[i] = false; break; }
                // the strip's own direction and the one to its left, in the element's axes
                var a = axes[shell];
                double c = a[0] * l.X + a[1] * l.Y, d = a[3] * l.X + a[4] * l.Y, e = -a[0] * l.Y + a[1] * l.X, g = -a[3] * l.Y + a[4] * l.X;
                var o = 8 * corner;
                v[0] += of * (c * c * f[o] + d * d * f[o + 1] + 2 * c * d * f[o + 2]);
                v[1] += of * (c * f[o + 6] + d * f[o + 7]);
                v[2] += of * 2 * (c * e * f[o + 3] + d * g * f[o + 4] + (c * g + d * e) * f[o + 5]);
                v[3] += of * (c * c * f[o + 3] + d * d * f[o + 4] + 2 * c * d * f[o + 5]);
            }
            return v;
        }
    }

    // as the table shows them: a number of single precision, and places to six figures
    private static string Shown(double v) => (Math.Abs(v) < 5e-5 ? 0 : Math.Round((double)(float)v, 4)).ToString("G12", CultureInfo.InvariantCulture);
    private static string Place(double v) => (Math.Abs(v) < 5e-5 ? 0 : Math.Round(v, 4)).ToString("G6", CultureInfo.InvariantCulture);

    private static readonly double[] Global = [1, 0, 0, 0, 1, 0, 0, 0, 1];

    /// <summary>Each strip's lines, with what the corners of the elements under it give; <paramref name="shells"/> and <paramref name="axes"/> are given those elements.</summary>
    private static List<Line> Lines(SolvedResults solved, List<(string Strip, List<EdbModel.StripCut> Cuts)> strips, Dictionary<string, string> drawn, List<int> shells, List<double[]> axes)
    {
        var xyz = solved.Members.Xyz;
        double X(int j) => xyz[3 * j]; double Y(int j) => xyz[3 * j + 1]; double Z(int j) => xyz[3 * j + 2];
        // the level elements, by their level
        var near = 1e-6 * Math.Max(1, Enumerable.Range(0, xyz.Length / 3).Max(i => Math.Abs(Z(i))));
        var level = Enumerable.Range(0, solved.Members.Shells.Count).Where(k => solved.Members.Shells[k].Joints is var j && j.All(n => Math.Abs(Z(n) - Z(j[0])) <= near)).ToLookup(k => (long)Math.Round(Z(solved.Members.Shells[k].Joints[0]) / near / 10));
        Dictionary<int, int> places = [];
        var made = new List<Line>();
        foreach (var (strip, cuts) in strips)
        {
            if (!drawn.TryGetValue(strip, out var story) || cuts.Count == 0) continue;
            double[] a = cuts[0].At, b = cuts[^1].At;
            double length = Math.Sqrt((b[0] - a[0]) * (b[0] - a[0]) + (b[1] - a[1]) * (b[1] - a[1]));
            if (!(length > 0)) continue;
            double x = (b[0] - a[0]) / length, y = (b[1] - a[1]) / length;
            double Along(double px, double py) => (px - a[0]) * x + (py - a[1]) * y;
            double Across(double px, double py) => (py - a[1]) * x - (px - a[0]) * y;
            double right = cuts.Min(c => Across(c.Right[0], c.Right[1])), left = cuts.Max(c => Across(c.Left[0], c.Left[1]));
            var at = (long)Math.Round(a[2] / near / 10);
            var under = new List<(int Shell, double[] S, double[] T)>();
            var known = true;
            foreach (var k in new[] { at - 1, at, at + 1 }.SelectMany(n => level[n]).Where(k => Math.Abs(Z(solved.Members.Shells[k].Joints[0]) - a[2]) <= 2 * near))
            {
                var j = solved.Members.Shells[k].Joints;
                double[] s = [.. j.Select(n => Along(X(n), Y(n)))], t = [.. j.Select(n => Across(X(n), Y(n)))];
                if (s.Max() <= 0 || s.Min() >= length || t.Max() <= right || t.Min() >= left) continue;
                if ((solved.Members.Shells[k].Axes ?? Global)[8] < 0.999999) { known = false; break; } // an element upside down: none has been seen
                under.Add((k, s, t));
            }
            if (!known) continue;
            foreach (var cut in cuts)
            {
                var of = new List<Share>();
                double lo = Across(cut.Right[0], cut.Right[1]), hi = Across(cut.Left[0], cut.Left[1]), hair = Math.Abs(cut.Along - cut.Station), small = 1e-6 * (hi - lo);
                foreach (var (k, s, t) in under)
                {
                    if (s.Max() <= cut.Along || s.Min() >= cut.Along) continue;
                    var meets = Meets(s, t, cut.Along, cut.Along);
                    if (meets.Count != 2) continue;
                    double from = Math.Max(lo, meets[0].At), to = Math.Min(hi, meets[1].At), half = (to - from) / 2;
                    if (2 * half <= small) continue;
                    if (!places.TryGetValue(k, out var shell)) { places[k] = shell = shells.Count; shells.Add(k); axes.Add(solved.Members.Shells[k].Axes ?? Global); }
                    var n = s.Length;
                    // an edge of the element's on the station itself: the value at the strip's edge is that edge's own
                    var on = Enumerable.Range(0, n).Any(i => Math.Abs(s[i] - cut.Station) < hair / 2 && Math.Abs(s[(i + 1) % n] - cut.Station) < hair / 2) ? Meets(s, t, cut.Station, cut.Along) : meets;
                    foreach (var (place, edge) in new[] { (from, 0), (to, 1) })
                    {
                        if (Math.Abs(place - meets[edge].At) <= small) { foreach (var (corner, w) in meets[edge].Of) of.Add(new(shell, corner, half * w)); continue; }
                        var share = (place - on[0].At) / (on[1].At - on[0].At);
                        foreach (var (corner, w) in on[0].Of) of.Add(new(shell, corner, half * (1 - share) * w));
                        foreach (var (corner, w) in on[1].Of) of.Add(new(shell, corner, half * share * w));
                    }
                }
                made.Add(new(story, strip, cut, x, y, [.. of.GroupBy(o => (o.Shell, o.Corner)).Select(g => new Share(g.Key.Shell, g.Key.Corner, g.Sum(o => o.Of)))]));
            }
        }
        return made;
    }

    /// <summary>Where the edges that a line across the strip at <paramref name="near"/> meets are at <paramref name="along"/>, from right to left: how far across, and how much of each of the edge's two corners.</summary>
    private static List<(double At, (int Corner, double Of)[] Of)> Meets(double[] s, double[] t, double along, double near)
    {
        var made = new List<(double At, (int, double)[])>();
        for (var i = 0; i < s.Length; i++)
        {
            var j = (i + 1) % s.Length;
            if (s[i] < near == s[j] < near) continue;
            var w = (along - s[i]) / (s[j] - s[i]);
            made.Add((t[i] + w * (t[j] - t[i]), [(i, 1 - w), (j, w)]));
        }
        made.Sort((a, b) => a.At.CompareTo(b.At));
        return made;
    }
}
