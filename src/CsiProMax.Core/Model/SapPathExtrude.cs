using CsiProMax.S2k;

namespace CsiProMax.Model;

/// <summary>
/// SAP2000 26.3's Edit > Extrude, Advanced tab: points to frames and lines to areas along an extrusion path. What SAP2000
/// did with path (0,0,0), (0,0,3), (2,0,5) on Ahmed's PC (2026-12-04, pc-captures/sap2000-objects/part3 05 and 06):
/// <list type="bullet">
/// <item>each path point after the first is an offset of the object from where it is (path point minus the first);</item>
/// <item>a joint at (0,0,3) became frames to (0,0,6) and on to (2,0,8), with the property chosen;</item>
/// <item>a frame became one area per step, on its I and J ends and their moved copies (J, then I);</item>
/// <item>the path itself is not written to the .$2k.</item>
/// </list>
/// Twist, skew and scale are those SAP2000 made on Ahmed's PC on 2027-01-01 (pc-captures/clicks-1620, EX1 to EX5): about the
/// middle of the box round everything selected, whatever the path's first point is.
/// The objects are added as SAP2000's tables and read back, so a step to any height comes in as SAP2000's file would.
/// </summary>
public static class SapPathExtrude
{
    /// <summary>The offsets of a path: each point after the first, less the first.</summary>
    public static List<double[]> Offsets(IReadOnlyList<double[]> path)
    {
        if (path.Count < 2) throw new ArgumentException("An extrusion path has two points or more.");
        if (path.Any(p => p.Length < 3 || p.Take(3).Any(v => !double.IsFinite(v)))) throw new ArgumentException("Each path point is [x, y, z].");
        if (path.Any(p => p.Length is not (3 or 8) || p.Any(v => !double.IsFinite(v)))) throw new ArgumentException("A path point is [x, y, z], or [x, y, z, twist about 1, skew about 2, skew about 3, scale 2, scale 3].");
        if (path.Any(p => p.Length == 8 && (p[6] <= 0 || p[7] <= 0))) throw new ArgumentException("A scale along the path is more than 0.");
        return path.Skip(1).Select(p => new[] { p[0] - path[0][0], p[1] - path[0][1], p[2] - path[0][2] }).ToList();
    }

    /// <summary>Where the corner <paramref name="p"/> of an object stands at path point <paramref name="k"/>: moved by that point less the first, and,
    /// where the point has them, twisted about 1 (degrees, right hand), then scaled along 2 and 3, then skewed about 2 and 3 (slid along 1 by the sine of the angle), about
    /// <paramref name="middle"/>, the selection's. Axis 1 at a point runs half way between the steps into and out of it, at the last point as at the one before; 2 and 3 stand to it
    /// as a frame's local axes do (2 upwards, or along X for an upright path). The object keeps its place in the axes of the first point made, so it follows a path that bends
    /// more than once, also at a point without a twist, skew or scale; round one bend it keeps its direction (part 3 07). SAP2000 26.3, EX1 to EX5 and EX20 to EX23, every joint, 2027-01-02.</summary>
    public static double[] Turned(double[] p, IReadOnlyList<double[]> path, int k, double[] middle)
    {
        var (o, at) = (path[0], path[k]);
        double[] by = [at[0] - o[0], at[1] - o[1], at[2] - o[2]];
        var (twist, skew2, skew3, scale2, scale3) = at.Length == 8 ? (at[3], at[4], at[5], at[6], at[7]) : (0, 0, 0, 1, 1);
        // The same axes as at the first point, and nothing to turn: moved as it is, to the last digit.
        if (twist == 0 && skew2 == 0 && skew3 == 0 && scale2 == 1 && scale3 == 1 && (k == 1 || path.Count <= 3)) return Move(p, by);
        double[] Way(int s)
        {
            double[] d = [path[s + 1][0] - path[s][0], path[s + 1][1] - path[s][1], path[s + 1][2] - path[s][2]];
            var l = Math.Sqrt(Dot(d, d));
            return l < 1e-9 ? throw new ArgumentException("Two points of the path are one place, so it has no direction to turn about.") : [d[0] / l, d[1] / l, d[2] / l];
        }
        double[][] Axes(int point)
        {
            var s = Math.Max(1, Math.Min(point, path.Count - 2)); // the last point has the axes of the one before
            var e1 = Way(0);
            if (path.Count > 2)
            {
                var (into, next) = (Way(s - 1), Way(s));
                e1 = [into[0] + next[0], into[1] + next[1], into[2] + next[2]];
                var l = Math.Sqrt(Dot(e1, e1));
                if (l < 1e-9) throw new ArgumentException("The path turns straight back, so it has no direction to turn about.");
                e1 = [e1[0] / l, e1[1] / l, e1[2] / l];
            }
            double[] e2 = [1, 0, 0];
            if (Math.Sqrt(e1[0] * e1[0] + e1[1] * e1[1]) > 1e-3) { e2 = [-e1[2] * e1[0], -e1[2] * e1[1], 1 - e1[2] * e1[2]]; var n = Math.Sqrt(Dot(e2, e2)); e2 = [e2[0] / n, e2[1] / n, e2[2] / n]; }
            return [e1, e2, [e1[1] * e2[2] - e1[2] * e2[1], e1[2] * e2[0] - e1[0] * e2[2], e1[0] * e2[1] - e1[1] * e2[0]]];
        }
        var (own, to) = (Axes(1), Axes(k));
        double[] d = [p[0] - middle[0], p[1] - middle[1], p[2] - middle[2]];
        var (a, b, c) = (Dot(d, own[0]), Dot(d, own[1]), Dot(d, own[2]));
        (b, c) = Turn(b, c, twist);
        (b, c) = (b * scale2, c * scale3);
        a += c * Math.Sin(skew2 * Math.PI / 180) - b * Math.Sin(skew3 * Math.PI / 180);
        return [.. Enumerable.Range(0, 3).Select(i => middle[i] + by[i] + a * to[0][i] + b * to[1][i] + c * to[2][i])];
    }

    /// <summary>What a selection turns about: the middle of the box round all of it, not the mean of its corners (EX13, two beams at once).</summary>
    public static double[] Middle(IEnumerable<double[]> corners)
    {
        var all = corners.ToList();
        return [.. Enumerable.Range(0, 3).Select(k => (all.Min(c => c[k]) + all.Max(c => c[k])) / 2)];
    }

    private static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];

    /// <summary>A turn of <paramref name="deg"/> from the first axis towards the second.</summary>
    private static (double, double) Turn(double x, double y, double deg)
    {
        var (s, c) = Math.SinCos(deg * Math.PI / 180);
        return (c * x - s * y, s * x + c * y);
    }

    private static double[] Move(double[] p, double[] by) => [p[0] + by[0], p[1] + by[1], p[2] + by[2]];

    /// <summary>Extrude Points to Frames/Cables along the path: frames from each point through its moved copies, with
    /// frame section <paramref name="section"/>. Answers the model and how many frames were made.</summary>
    public static (StructuralModel Model, int Made) Frames(StructuralModel m, IReadOnlyList<double[]> points, IReadOnlyList<double[]> path, string section)
    {
        Offsets(path);
        var middle = points.Count == 0 ? [0, 0, 0] : Middle(points);
        var written = S2kWriter.Write(m).Text;
        var s = new SapSheet(written);
        var tol = SapFoundations.Tolerance(m);
        string J(double[] p) => s.JointAt(p, tol) ?? s.Joint(p);
        var made = 0;
        foreach (var p in points)
        {
            var from = J(p);
            for (var k = 1; k < path.Count; k++)
            {
                var to = J(Turned(p, path, k, middle));
                Frame(s, from, to, section);
                from = to; made++;
            }
        }
        return (SapFoundations.Read(m, s.Text(written)), made);
    }

    /// <summary>Extrude Lines to Areas along the path: for each line [I, J], one area per step on I, J and their copies
    /// moved by the step (J's first), with area section <paramref name="section"/>. Answers the model and how many areas
    /// were made.</summary>
    public static (StructuralModel Model, int Made) Areas(StructuralModel m, IReadOnlyList<(double[] I, double[] J)> lines, IReadOnlyList<double[]> path, string section)
    {
        Offsets(path);
        var middle = lines.Count == 0 ? [0, 0, 0] : Middle(lines.SelectMany(l => new[] { l.I, l.J }));
        var written = S2kWriter.Write(m).Text;
        var s = new SapSheet(written);
        var tol = SapFoundations.Tolerance(m);
        string J(double[] p) => s.JointAt(p, tol) ?? s.Joint(p);
        var made = 0;
        foreach (var (i, j) in lines)
        {
            var (a, b) = (J(i), J(j));
            for (var k = 1; k < path.Count; k++)
            {
                var (a2, b2) = (J(Turned(i, path, k, middle)), J(Turned(j, path, k, middle)));
                var name = s.Next("area", "CONNECTIVITY - AREA", "Area");
                s.Add("CONNECTIVITY - AREA", ("Area", name), ("Joint1", a), ("Joint2", b), ("Joint3", b2), ("Joint4", a2));
                s.Add("AREA SECTION ASSIGNMENTS", ("Area", name), ("Section", section), ("MatProp", "Default"));
                s.Add("AREA DESIGN PROCEDURES", ("Area", name), ("DesignProc", "Concrete Shell Design"));
                (a, b) = (a2, b2); made++;
            }
        }
        return (SapFoundations.Read(m, s.Text(written)), made);
    }

    /// <summary>Extrude Areas to Solids along the path: each step's solid on the area's corners moved by the step before
    /// and by this one, about <paramref name="about"/>, the middle of all the areas selected (none: this one's), in SAP2000's corner order (the area's corners 1, 2, 4, 3, then the same moved; part 3 07).</summary>
    public static List<double[][]> Solids(IReadOnlyList<double[]> area, IReadOnlyList<double[]> path, double[]? about = null)
    {
        if (area.Count != 4) throw new ArgumentException("Only a four-sided area extrudes to solids.");
        Offsets(path);
        var middle = about ?? Middle(area);
        var order = new[] { 0, 1, 3, 2 };
        var solids = new List<double[][]>();
        double[] At(int c, int k) => k == 0 ? area[c] : Turned(area[c], path, k, middle);
        for (var k = 1; k < path.Count; k++)
            solids.Add([.. order.Select(c => At(c, k - 1)), .. order.Select(c => At(c, k))]);
        return solids;
    }

    private static void Frame(SapSheet s, string i, string j, string section)
    {
        // The rows SAP2000 wrote for each frame it made (part 3 05).
        var name = s.Next("frame", "CONNECTIVITY - FRAME", "Frame");
        s.Add("CONNECTIVITY - FRAME", ("Frame", name), ("JointI", i), ("JointJ", j), ("IsCurved", "No"));
        s.Add("FRAME SECTION ASSIGNMENTS", ("Frame", name), ("AutoSelect", "N.A."), ("AnalSect", section), ("MatProp", "Default"));
        s.Add("FRAME AUTO MESH ASSIGNMENTS", ("Frame", name), ("AutoMesh", "Yes"), ("AtJoints", "Yes"), ("AtFrames", "No"), ("NumSegments", "0"), ("MaxLength", "0"), ("MaxDegrees", "0"));
        s.Add("FRAME OUTPUT STATION ASSIGNMENTS", ("Frame", name), ("StationType", "MinNumSta"), ("MinNumSta", "9"), ("AddAtElmInt", "Yes"), ("AddAtPtLoad", "Yes"));
        s.Add("FRAME DESIGN PROCEDURES", ("Frame", name), ("DesignProc", "From Material"));
        s.Add("FRAME LOAD TRANSFER OPTIONS", ("Frame", name), ("Transfer", "Yes"));
    }
}
