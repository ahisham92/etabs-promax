using System.Globalization;
using CsiProMax.Assistant.Etabs;
using CsiProMax.ProgramFiles;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// ETABS's tables of its analysis mesh, "Objects and Elements - Areas", "- Frames" and "- Joints", made from the analysis model the Run
/// wrote (<see cref="SolvedMembers"/>), which the results are worked out from already. On the large building (120,365 shells, 99,228
/// frames, 129,816 joints) ETABS took 111 s for the three at best; on 2027-01-02 it did not come back from the first in 466 s, and every
/// table asked for meanwhile came back empty, the design preferences among them (fault F105).
/// </summary>
internal static class MeshTables
{
    internal const string Areas = "Objects and Elements - Areas", Frames = "Objects and Elements - Frames", Joints = "Objects and Elements - Joints";
    private static readonly string[] Objects = ["Story", "ElmName", "ObjType", "ObjLabel", "ObjName"];

    /// <summary>The object of each element, as the program's own assignment tables name it: unique name, story and label.</summary>
    private static Dictionary<string, (string Story, string Label)>? Named(TableData? t)
    {
        if (t is null) return null;
        var f = t.Fields.ToList();
        int story = f.IndexOf("Story"), label = f.IndexOf("Label"), name = f.IndexOf("UniqueName");
        if (story < 0 || label < 0 || name < 0) return null;
        var o = new Dictionary<string, (string, string)>(StringComparer.Ordinal);
        foreach (var r in t.Rows) o.TryAdd(r[name].Trim(), (r[story], r[label]));
        return o;
    }

    /// <summary>
    /// The three tables, or null with why when an element's object or a joint's story is not known, so that they are read from the program as before.
    /// </summary>
    /// <param name="length">What one of the file's units of length is in the unit the tables are shown in.</param>
    /// <param name="unit">That unit ("mm").</param>
    /// <param name="levels">The stories and the base with their heights, in the unit shown.</param>
    internal static Dictionary<string, TableData>? Of(SolvedMembers m, double length, string? unit, IReadOnlyList<(string Name, double Elevation)> levels, TableData? areas, TableData? frames, TableData? joints, out string? why)
    {
        why = null;
        if (Named(areas) is not { } area || Named(frames) is not { } frame || Named(joints) is not { } joint) { why = "the objects' own tables are not as expected"; return null; }
        // One tower only: with more, two stories stand at one height and a mesh joint's is not told by it.
        var up = levels.OrderBy(l => l.Elevation).ToList();
        if (up.Count == 0 || up.Zip(up.Skip(1)).Any(p => p.First.Elevation == p.Second.Elevation)) { why = "two stories are at one height"; return null; }
        var turn = up.Select((l, i) => (l.Name, At: up.Count - i)).ToDictionary(x => x.Name, x => x.At, StringComparer.Ordinal);
        string Joint(int j) => m.JointNames[j].Trim();
        var decimals = Decimals(unit);
        double Z(int j) => m.Xyz[3 * j + 2] * length;
        var near = 2e-5 * Math.Max(1e-9, up.Max(l => Math.Abs(l.Elevation)));

        // the shells: in the file's order, which is the table's
        var shellOf = SolvedResults.ObjectsOf([.. m.Shells.Select(s => s.Name.Trim())], always: false);
        var owner = new (string Story, string Label, string Name)[m.JointNames.Count];
        List<string[]> a = new(m.Shells.Count), f = new(m.Frames.Count + m.Ties.Count), p = new(m.JointNames.Count);
        for (var k = 0; k < m.Shells.Count; k++)
        {
            var (s, name) = (m.Shells[k], shellOf[k]);
            if (!area.TryGetValue(name, out var o)) { why = $"area {name} is in none of the objects' tables"; return null; }
            if (s.Joints.Length < 3) { why = $"shell element {s.Name.Trim()} is not laid out as expected"; return null; }
            a.Add([o.Story, s.Name.Trim(), Kind(o.Label, s.Joints), o.Label, name, Joint(s.Joints[0]), Joint(s.Joints[1]), Joint(s.Joints[2]), s.Joints.Length > 3 ? Joint(s.Joints[3]) : ""]);
            foreach (var j in s.Joints) if (owner[j].Name is null) owner[j] = (o.Story, o.Label, name);
        }
        // ETABS labels its floors F1, F2... and its walls W1, W2...; one named otherwise is told by whether it lies flat
        string Kind(string label, int[] at) => label.Length > 1 && label.AsSpan(1).IndexOfAnyExceptInRange('0', '9') < 0 && label[0] is 'F' or 'W' ? label[0] == 'F' ? "Floor" : "Wall" : at.All(j => Math.Abs(Z(j) - Z(at[0])) <= near) ? "Floor" : "Wall";

        // the frames and, in their place in the file, the ties along the shells' edges
        var frameOf = SolvedResults.ObjectsOf([.. m.Frames.Select(x => x.Frame.Name.Trim())], always: false);
        var rows = new List<(int At, string[] Row)>(f.Capacity);
        for (var k = 0; k < m.Frames.Count; k++)
        {
            var (at, one) = m.Frames[k];
            if (!frame.TryGetValue(frameOf[k], out var o)) { why = $"frame {frameOf[k]} is in none of the objects' tables"; return null; }
            rows.Add((at, [o.Story, one.Name.Trim(), "Frame", o.Label, frameOf[k], Joint(one.I), Joint(one.J)]));
            foreach (var j in (ReadOnlySpan<int>)[one.I, one.J]) if (owner[j].Name is null) owner[j] = (o.Story, o.Label, frameOf[k] + "\u0001");
        }
        foreach (var (at, name, i, j) in m.Ties)
        {
            var n = name.Split('-');
            if (n.Length < 2 || !int.TryParse(n[1], NumberStyles.None, CultureInfo.InvariantCulture, out var shell) || shell < 1 || shell > a.Count) { why = $"what {name} belongs to is not known"; return null; }
            rows.Add((at, [a[shell - 1][0], name, "Shell", a[shell - 1][3], a[shell - 1][4], Joint(i), Joint(j)]));
        }
        f.AddRange(rows.OrderBy(r => r.At).Select(r => r.Row));

        // the joints: the model's own, then the mesh's, under the story they stand in
        string At(int j, int axis) => Round(m.Xyz[3 * j + axis] * length, decimals);
        for (var j = 0; j < m.JointNames.Count; j++)
        {
            var name = Joint(j);
            if (joint.TryGetValue(name, out var o)) { p.Add([o.Story, name, "Joint", o.Label, name, At(j, 0), At(j, 1), At(j, 2)]); continue; }
            if (owner[j].Name is not { } of) { why = $"what joint {name} belongs to is not known"; return null; }
            var story = up.FirstOrDefault(l => l.Elevation >= Z(j) - near).Name ?? up[^1].Name;
            p.Add([story, name, of.EndsWith('\u0001') ? "Frame" : "Shell", owner[j].Label, of.TrimEnd('\u0001'), At(j, 0), At(j, 1), At(j, 2)]);
        }
        List<string[]> Down(List<string[]> r) => [.. r.OrderBy(x => turn.GetValueOrDefault(x[0], int.MaxValue))];
        return new(StringComparer.Ordinal)
        {
            [Areas] = new([.. Objects, "ElmJt1", "ElmJt2", "ElmJt3", "ElmJt4"], Down(a)),
            [Frames] = new([.. Objects, "ElmJtI", "ElmJtJ"], Down(f)),
            [Joints] = new([.. Objects, "GlobalX", "GlobalY", "GlobalZ"], Down(p)),
        };
    }

    /// <summary>A place as the table writes it: 9333.3 in millimetres (W78t), 6.36398 in metres (DIA). The other units by guess, between the two by their size.</summary>
    private static string Round(double v, int decimals) => (Math.Round(v, decimals, MidpointRounding.AwayFromZero) + 0.0).ToString("0.######", CultureInfo.InvariantCulture) is var s && s == "-0" ? "0" : s;

    internal static int Decimals(string? unit) => unit?.ToLowerInvariant() switch { "mm" => 1, "cm" => 3, "in" or "inch" => 3, "ft" => 4, _ => 5 };}
