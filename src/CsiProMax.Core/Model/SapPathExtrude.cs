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
/// Twist, skew and scale were left at 0 and 1 there; the Engine takes only those.
/// The objects are added as SAP2000's tables and read back, so a step to any height comes in as SAP2000's file would.
/// </summary>
public static class SapPathExtrude
{
    /// <summary>The offsets of a path: each point after the first, less the first.</summary>
    public static List<double[]> Offsets(IReadOnlyList<double[]> path)
    {
        if (path.Count < 2) throw new ArgumentException("An extrusion path has two points or more.");
        if (path.Any(p => p.Length < 3 || p.Take(3).Any(v => !double.IsFinite(v)))) throw new ArgumentException("Each path point is [x, y, z].");
        return path.Skip(1).Select(p => new[] { p[0] - path[0][0], p[1] - path[0][1], p[2] - path[0][2] }).ToList();
    }

    private static double[] Move(double[] p, double[] by) => [p[0] + by[0], p[1] + by[1], p[2] + by[2]];

    /// <summary>Extrude Points to Frames/Cables along the path: frames from each point through its moved copies, with
    /// frame section <paramref name="section"/>. Answers the model and how many frames were made.</summary>
    public static (StructuralModel Model, int Made) Frames(StructuralModel m, IReadOnlyList<double[]> points, IReadOnlyList<double[]> path, string section)
    {
        var steps = Offsets(path);
        var written = S2kWriter.Write(m).Text;
        var s = new SapSheet(written);
        var tol = SapFoundations.Tolerance(m);
        string J(double[] p) => s.JointAt(p, tol) ?? s.Joint(p);
        var made = 0;
        foreach (var p in points)
        {
            var from = J(p);
            foreach (var step in steps)
            {
                var to = J(Move(p, step));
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
        var steps = Offsets(path);
        var written = S2kWriter.Write(m).Text;
        var s = new SapSheet(written);
        var tol = SapFoundations.Tolerance(m);
        string J(double[] p) => s.JointAt(p, tol) ?? s.Joint(p);
        var made = 0;
        foreach (var (i, j) in lines)
        {
            var (a, b) = (J(i), J(j));
            foreach (var step in steps)
            {
                var (a2, b2) = (J(Move(i, step)), J(Move(j, step)));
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
    /// and by this one, in SAP2000's corner order (the area's corners 1, 2, 4, 3, then the same moved; part 3 07).</summary>
    public static List<double[][]> Solids(IReadOnlyList<double[]> area, IReadOnlyList<double[]> path)
    {
        if (area.Count != 4) throw new ArgumentException("Only a four-sided area extrudes to solids.");
        var steps = new List<double[]> { new double[3] };
        steps.AddRange(Offsets(path));
        var order = new[] { 0, 1, 3, 2 };
        var solids = new List<double[][]>();
        for (var k = 1; k < steps.Count; k++)
            solids.Add([.. order.Select(c => Move(area[c], steps[k - 1])), .. order.Select(c => Move(area[c], steps[k]))]);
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
