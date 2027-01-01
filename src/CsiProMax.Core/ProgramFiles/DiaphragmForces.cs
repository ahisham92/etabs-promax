namespace CsiProMax.ProgramFiles;

/// <summary>
/// ETABS's table "Diaphragm Forces", worked out from the forces its elements take from the joints of each floor, for a large
/// model whose program is slow to give it (Ahmed 2026-12-31: "for large models what I need is that it takes seconds to
/// return with the results including diaphragm forces"; ETABS took 15 minutes and more).
///
/// ETABS's rule, found in its own tables (2026-12-31):
/// a floor's joint has a row when a column, brace or wall ends there, or when a load stands on it. "Reactive" is what the columns,
/// braces and walls below give it. "Applied" is the load on the joint itself and what those above bring down. "Diaphragm" is the
/// two together: what the floor has to carry to the other joints. Beams and slabs are in none of them. A column's last piece that lies
/// flat in the floor goes with the column (<see cref="Flats"/>).
/// Set against ETABS 23.2: two models with columns and braces, 6,480 rows of load cases and modes, every value the same to its
/// last digit; 18 rows of walls without a mesh; and which joints have a row on a building of 107,082 floor joints, every one.
/// </summary>
public sealed class DiaphragmForces
{
    /// <summary>What ends at a floor's joint: a frame or shell element, which of its joints, and whether it goes up from there.</summary>
    private readonly record struct End(int Row, bool Wall, int Element, int Corner, bool Above);

    /// <summary>The joints of the floors, by their place in the analysis model, in its order.</summary>
    public IReadOnlyList<int> Joints { get; }
    /// <summary>For each of <see cref="Joints"/>, whether a column, brace or wall ends there.</summary>
    public IReadOnlyList<bool> Held { get; }
    /// <summary>The frame elements and shell elements whose forces are needed, by name.</summary>
    public IReadOnlyList<string> FrameNames { get; }
    public IReadOnlyList<string> WallNames { get; }

    /// <summary>
    /// The first slab or wall element at a slope where it is not known whether ETABS takes it for a wall
    /// (<see cref="SolvedShells.Tied"/>); null when there is none. A model with one has this table read from the program.
    /// </summary>
    public string? Sloping { get; }

    private readonly SolvedMembers _m;
    private readonly List<End> _ends = [];
    private readonly List<(int Row, SolvedMembers.JointLoad Load)> _loads = [];
    /// <summary>The patterns with a load on a joint of a kind not met; -1 for a joint's record that could not be read.</summary>
    private readonly HashSet<int> _unmet = [];

    /// <param name="floor">Whether a shell element (by name) is of a floor.</param>
    /// <param name="wall">Whether it is of a wall.</param>
    /// <param name="upright">Whether a frame element (by name) is of a column or a brace; a beam is part of the floor.</param>
    /// <param name="level">Whether a joint (by name) stands at its story's own level: a slab between two of them has no rows (ETABS 23.2, 2026-12-31). All do when left out.</param>
    public DiaphragmForces(SolvedMembers members, Func<string, bool> floor, Func<string, bool> wall, Func<string, bool> upright, Func<string, bool>? level = null)
    {
        _m = members;
        var on = new SortedSet<int>();
        foreach (var s in members.Shells) if (floor(s.Name) && Flat(s.Joints)) foreach (var j in s.Joints) if (level?.Invoke(members.JointNames[j]) != false) on.Add(j);
        Joints = [.. on];
        var row = new Dictionary<int, int>(Joints.Count);
        for (var i = 0; i < Joints.Count; i++) row[Joints[i]] = i;
        double Z(int joint) => members.Xyz[3 * joint + 2];
        // ends less than this apart, of the element's own size, are at one level
        static bool Level(double dz, double size) => Math.Abs(dz) <= 1e-6 * size;
        var upwards = Flats([.. Enumerable.Range(0, members.Frames.Count).Where(k => upright(members.Frames[k].Frame.Name)).Select(k => (k, members.Frames[k].Frame.Name, members.Frames[k].Frame.I, members.Frames[k].Frame.J))], Z, (i, j) => Level(Z(j) - Z(i), Far(i, j)));
        HashSet<string> frames = new(StringComparer.Ordinal), walls = new(StringComparer.Ordinal);
        for (var k = 0; k < members.Frames.Count; k++)
        {
            var f = members.Frames[k].Frame;
            if (!upright(f.Name)) continue;
            var flat = upwards.TryGetValue(k, out var up);
            if (!flat && Level(Z(f.J) - Z(f.I), Far(f.I, f.J))) continue;
            foreach (var (joint, other, corner) in new[] { (f.I, f.J, 0), (f.J, f.I, 1) })
                if (row.TryGetValue(joint, out var r)) { _ends.Add(new(r, false, k, corner, flat ? up : Z(other) > Z(joint))); frames.Add(f.Name); }
        }
        for (var k = 0; k < members.Shells.Count; k++)
        {
            var s = members.Shells[k];
            if (s.Joints.Length == 0 || !s.Joints.Any(row.ContainsKey) || !(wall(s.Name) || floor(s.Name) && !Flat(s.Joints)) || s.Joints.Length > 2 && SolvedShells.Tied(Upright(s.Joints)) == false) continue;
            double low = s.Joints.Min(Z), high = s.Joints.Max(Z), size = s.Joints.Max(j => Far(s.Joints[0], j));
            for (var c = 0; c < s.Joints.Length; c++)
                if (row.TryGetValue(s.Joints[c], out var r)) { _ends.Add(new(r, true, k, c, Level(Z(s.Joints[c]) - low, size) && !Level(high - low, size))); walls.Add(s.Name); }
        }
        Sloping = members.Shells.FirstOrDefault(s => s.Joints.Length > 2 && (floor(s.Name) || wall(s.Name)) && SolvedShells.Tied(Upright(s.Joints)) is null)?.Name.Trim();
        var held = new bool[Joints.Count];
        foreach (var e in _ends) held[e.Row] = true;
        Held = held; FrameNames = [.. frames]; WallNames = [.. walls];
        foreach (var l in members.JointLoads)
            if (l.Axis < 0 || l.Joint < 0) { if (l.Joint < 0 || row.ContainsKey(l.Joint)) _unmet.Add(l.Pattern); }
            else if (l.Axis < 2 && l.Value != 0 && row.TryGetValue(l.Joint, out var r)) _loads.Add((r, l));

        // a slab that slopes is no floor of its own to ETABS: a steep one carries from one floor to the next, as a wall does, and a gentle one
        // is part of the floors it joins, as a beam is (its own ramps of 0.6 to 60 degrees, ETABS 23.2, 2026-12-31)
        bool Flat(int[] joints) => joints.Length == 0 || Level(joints.Max(Z) - joints.Min(Z), joints.Max(j => Far(joints[0], j)));

        // how far up its normal points: 1 for a level slab, 0 for an upright wall
        double Upright(int[] j)
        {
            Span<double> a = stackalloc double[3], b = stackalloc double[3];
            for (var k = 0; k < 3; k++) { a[k] = members.Xyz[3 * j[2] + k] - members.Xyz[3 * j[0] + k]; b[k] = members.Xyz[3 * j[^1] + k] - members.Xyz[3 * j[1] + k]; }
            double x = a[1] * b[2] - a[2] * b[1], y = a[2] * b[0] - a[0] * b[2], z = a[0] * b[1] - a[1] * b[0];
            return Math.Abs(z) / Math.Sqrt(x * x + y * y + z * z);
        }

        double Far(int a, int b)
        {
            double d = 0;
            for (var k = 0; k < 3; k++) d += (members.Xyz[3 * a + k] - members.Xyz[3 * b + k]) * (members.Xyz[3 * a + k] - members.Xyz[3 * b + k]);
            return Math.Sqrt(d);
        }
    }

    /// <summary>
    /// The level pieces of columns and braces that are no beams, each with whether its member goes up from there. The last piece of a column
    /// can lie flat in the floor, where the mesh has a joint beside the column's end (6 mm beside it on the large building): ETABS counts both
    /// its ends with the piece it goes on from (its own rows of 19 load cases, 2027-01-01).
    /// </summary>
    public static Dictionary<int, bool> Flats(IReadOnlyList<(int At, string Name, int I, int J)> pieces, Func<int, double> z, Func<int, int, bool> level)
    {
        static string Member(string name) => name.LastIndexOf('-') is > 0 and var cut ? name[..cut] : name;
        var ways = new Dictionary<(string Member, int Joint), int>(); // 1: the member goes down from the joint, 2: up, 3: both
        foreach (var p in pieces)
            if (!level(p.I, p.J))
                foreach (var (joint, other) in new[] { (p.I, p.J), (p.J, p.I) }) ways[(Member(p.Name), joint)] = ways.GetValueOrDefault((Member(p.Name), joint)) | (z(other) > z(joint) ? 2 : 1);
        var flats = new Dictionary<int, bool>();
        foreach (var p in pieces)
            if (level(p.I, p.J) && (ways.GetValueOrDefault((Member(p.Name), p.I)) | ways.GetValueOrDefault((Member(p.Name), p.J))) is var way and (1 or 2)) flats[p.At] = way == 2;
        return flats;
    }

    /// <summary>Whether every load on the floors' joints is known for the patterns with a factor other than 0.</summary>
    public bool Knows(double[] factors) => !_unmet.Contains(-1) && !_unmet.Any(p => p < factors.Length && factors[p] != 0);

    /// <summary>
    /// Each floor joint's applied X, applied Y, reactive X and reactive Y, four for each of <see cref="Joints"/>, in the files' units;
    /// null, with the element's name, when one's forces could not be worked out.
    /// </summary>
    /// <param name="frame">A frame element's twelve joint forces (its place in <see cref="SolvedMembers.Frames"/>): I's six in global axes, then J's; false when they cannot be told.</param>
    /// <param name="shell">A shell element's joint forces (its place in <see cref="SolvedMembers.Shells"/>), six for each corner.</param>
    public double[]? Work(double[] factors, Forces frame, Forces shell, out string? failed)
    {
        var o = new double[4 * Joints.Count];
        // each end's two forces are worked out side by side and added in the same order every time, so the sums never change
        var ends = new double[2 * _ends.Count];
        string? lost = null;
        Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(0, _ends.Count), range =>
        {
            Span<double> f = stackalloc double[24];
            for (int i = range.Item1, had = int.MinValue; i < range.Item2; i++)
            {
                var e = _ends[i];
                var key = e.Wall ? ~e.Element : e.Element;
                if (key != had)
                {
                    if (!(e.Wall ? shell : frame)(e.Element, f)) { lost = e.Wall ? _m.Shells[e.Element].Name : _m.Frames[e.Element].Frame.Name; return; }
                    had = key;
                }
                ends[2 * i] = f[6 * e.Corner]; ends[2 * i + 1] = f[6 * e.Corner + 1];
            }
        });
        if ((failed = lost) is not null) return null;
        for (var i = 0; i < _ends.Count; i++)
        {
            var at = 4 * _ends[i].Row + (_ends[i].Above ? 0 : 2);
            // the program gives what an element takes from its joint: the joint gets it the other way
            o[at] -= ends[2 * i]; o[at + 1] -= ends[2 * i + 1];
        }
        foreach (var (row, l) in _loads) o[4 * row + l.Axis] += factors[l.Pattern] * l.Value;
        return o;
    }

    public delegate bool Forces(int element, Span<double> rows);
}
