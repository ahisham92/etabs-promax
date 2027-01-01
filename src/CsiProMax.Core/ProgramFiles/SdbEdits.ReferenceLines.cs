using System.Globalization;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>General reference lines, as SAP2000 26.3 saved them (sap-kinds-am R01/R02 on the pile model and sap-kind-abcm
/// S00-C1 on Model-B, Ahmed's PC, 2026-12-06: the General Reference Line 01 to 03 tables imported with BTN REF, GLOBAL,
/// DiscLength 3, DiscAngle 5, Magenta, Visible, plan points (1, 28.755) and (6, 28.755), elevation points S 0 and 5 at Z 0).</summary>
public sealed partial class SdbEdits
{
    /// <summary>The developed elevation SAP2000 made with the line (R01: the 7th of the pile model's, S00-C1: the 4th of
    /// Model-B's, the same bytes): type 5, its two plan points, axis 4.</summary>
    static readonly byte[] ReferenceElevationSeed = Convert.FromHexString("010C444556454C4556415252415901000000010742544E205245460500000001000000000102000000000000000000F03F00000000000018400102000000E17A14AE47C13C40E17A14AE47C13C4002000000010000000400000000000000000000000103000000000000000000F03F0000000000000000000000000000F03F010A00000001010101010101010101010C444953504C4159415252415902000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000103000000000000000000000000000000000000000000000000000000010300000000000000000000000000000000000000000000000000000001030000000000000000000000000000000000000000000000000000000103000000000000000000000000000000000000000000000000000000010300000000000000000000000000000000000000000000000000000000000000000000000103000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000011D535F4C6F61645061747465726E4F626A65637441737369676E446174610200000000000000FEFFFFFF0100000001000000000001000000000100000000010000000001000000000000010000000000010000000100000000010000000000000100000000010000000000000100010000000A00000000010000000A00000003000000000001000000FEFFFFFF0001000000000100000000010000000001000000000001000000010000000000010000000100000000010000000001000000000100000000");

    /// <summary>The line itself (R01): its name, GLOBAL, its developed elevation's place, two plan points, two elevation
    /// points, the two points SAP2000 worked out along it in plan and in elevation, the two points it draws, DiscLength 3,
    /// DiscAngle 5, its length 5, Magenta, Visible.</summary>
    static readonly byte[] ReferenceLineSeed = Convert.FromHexString("010C535F47656E5265664C696E6501000000010742544E2052454601000000070000000200000001020000000117535F47656E5265664C696E65446566696E65506F696E7401000000000000000000F03FE17A14AE47C13C40000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000010A000000000000000000000000000117535F47656E5265664C696E65446566696E65506F696E74010000000000000000001840E17A14AE47C13C40000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000010A000000000000000000000000000200000001020000000117535F47656E5265664C696E65446566696E65506F696E740100000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000010A000000000000000000000000000117535F47656E5265664C696E65446566696E65506F696E740100000000000000000000000000000000000000000000000000000000000000000014400000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000010A000000000000000000000000000200000001020000000115535F47656E5265664C696E6544697363506F696E7401000000000000000000F03FE17A14AE47C13C40000000000000000000000000000000000115535F47656E5265664C696E6544697363506F696E74010000000000000000001840E17A14AE47C13C40000000000000000000000000000014400200000001020000000115535F47656E5265664C696E6544697363506F696E740100000000000000000000000000000000000000000000000000000000000000000000000115535F47656E5265664C696E6544697363506F696E740100000000000000000000000000000000000000000000000000000000000000000014400200000001020000000118535F47656E5265664C696E6544726177696E67506F696E7401000000000000000000F03FE17A14AE47C13C40000000000000000000000000000000000000000000000000010A000000000000000000000000000118535F47656E5265664C696E6544726177696E67506F696E74010000000000000000001840E17A14AE47C13C40000000000000000000000000000014400000000000000000010A0000000000000000000000000000000000000008400000000000001440000000000000144000FF00FF0001");

    /// <summary>Adds a straight general reference line between two plan points at elevation 0, as the General Reference
    /// Line tables import did (R01, S00-C1): the line goes last in its list and a developed elevation of the same name,
    /// with its two points, goes last in the developed elevations, the line keeping that elevation's place. The saves
    /// showed two points, GLOBAL, curve type None, Z 0, DiscAngle 5, Magenta and Visible only; other lines are refused.
    /// The saves had the line's length and DiscAngle both 5: the length is put in the field after DiscAngle, the
    /// table's own order (DiscLength, DiscAngle).</summary>
    public void AddReferenceLine(string name, double x1, double y1, double x2, double y2, double discLength) =>
        AddReferenceLine(name, [(x1, y1), (x2, y2)], [0, 0], discLength);

    /// <summary>Adds a straight general reference line through two or more plan points, with an elevation point (its Z)
    /// at each plan point, as the table import did (sap-kind-cd R03: three plan points; R04: Z 2 at the second; Ahmed's
    /// PC 2026-12-06). Each point keeps its length along the plan line, summed segment by segment as SAP2000 sums it (R03:
    /// 5 + 5.000000000000004 = 10.000000000000004, though the table gave 10): the plan points with S 0, the elevation
    /// points with X and Y 0, the discretized points (plan X, Y, S; elevation Z, S) and the drawing points (X, Y, Z, S)
    /// one per plan point; the line's length is the plan length (R04 kept 5 with Z 2). The developed elevation goes
    /// through the plan points.</summary>
    /// <param name="discAngle">DiscAngle: the line's own double before its length (P2 of 2026-12-14 changed CPM-GRL-B's 5 to
    /// 1 there and nothing else).</param>
    /// <param name="color">SAP2000's colour number, or null for Magenta (P2 changed CPM-GRL-C's to Green in its Color alone).</param>
    public void AddReferenceLine(string name, IReadOnlyList<(double X, double Y)> plan, IReadOnlyList<double> z, double discLength, double discAngle = 5, long? color = null)
    {
        Unlocked();
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A general reference line has a name.");
        if (!(discLength > 0)) throw new ArgumentException("A general reference line's DiscLength is more than 0.");
        if (plan.Count < 2 || z.Count != plan.Count) throw new ArgumentException("A general reference line has two plan points or more, with a Z for each.");
        var holder = root.Field("GeneralReferenceLines") ?? throw NoTemplate("the general reference lines' place");
        if ((holder.Items ?? []).Any(l => l.Field("Name")?.Text == name)) throw new InvalidDataException($"The model already has a general reference line {name}.");
        var elevations = List("DevelopedElevations", create: true);
        if (elevations.Any(e => e.Field("Name")?.Text == name)) throw Refused($"a general reference line named as the developed elevation {name}");
        var along = new double[plan.Count];
        for (var i = 1; i < plan.Count; i++)
        {
            var step = Math.Sqrt(Math.Pow(plan[i].X - plan[i - 1].X, 2) + Math.Pow(plan[i].Y - plan[i - 1].Y, 2));
            if (step <= 0) throw new ArgumentException("A general reference line's points are apart.");
            along[i] = along[i - 1] + step;
        }

        var e = Model.Layouts.ReadRecord(ReferenceElevationSeed, Model.Version);
        SetText(e.Field("Name")!, name);
        SetDoubles(e.Field("X")!, plan.Select(p => p.X).ToList());
        SetDoubles(e.Field("Y")!, plan.Select(p => p.Y).ToList());
        // The number after the points is their count (R03: 3).
        if (e.Items![7].Number != 2) throw NoTemplate("the developed elevation's point count");
        e.Items[7].Number = plan.Count;
        elevations.Add(e);
        Recount("DevelopedElevations");

        var l = Model.Layouts.ReadRecord(ReferenceLineSeed, Model.Version);
        SetText(l.Field("Name")!, name);
        l.Items![3].Number = elevations.Count;
        void Put(string list, string count, Func<int, (double X, double Y, double Z, double S)> at)
        {
            var field = l.Field(list)!;
            var seed = field.Items![0];
            field.Items = Enumerable.Range(0, plan.Count).Select(k =>
            {
                var p = Clone(seed);
                var (x, y, zz, s) = at(k);
                SetDouble(p.Field("X")!, x); SetDouble(p.Field("Y")!, y); SetDouble(p.Field("Z")!, zz); SetDouble(p.Field("S")!, s);
                return p;
            }).ToList();
            Count(field);
            l.Field(count)!.Number = plan.Count;
        }
        Put("PlanPoints", "NumPlan", k => (plan[k].X, plan[k].Y, 0, 0));
        Put("ElevationPoints", "NumElevation", k => (0, 0, z[k], along[k]));
        Put("PlanDisc", "NumPlanDisc", k => (plan[k].X, plan[k].Y, 0, along[k]));
        Put("ElevationDisc", "NumElevationDisc", k => (0, 0, z[k], along[k]));
        Put("DrawingPoints", "NumDrawing", k => (plan[k].X, plan[k].Y, z[k], along[k]));
        SetDouble(l.Field("DiscLength")!, discLength);
        if (!(discAngle > 0)) throw new ArgumentException("A general reference line's DiscAngle is more than 0.");
        SetDouble(l.Field("DiscAngle")!, discAngle);
        if (color is { } c) l.Field("Color")!.Number = c;
        SetDouble(l.Field("Length")!, along[^1]);
        holder.Items ??= [];
        holder.Items.Add(l);
        // The elevation keeps the line's place among the reference lines and the way its first piece runs (DD2: GR1 to GR30 have 1 to 29,
        // and GR13 0.707, 0.707); the seed is a first line, along X.
        e.Items[3].Number = holder.Items.Count;
        if (e.Items[11].Items is { Count: 3 } way) { SetDouble(way[0], (plan[1].X - plan[0].X) / along[1]); SetDouble(way[1], (plan[1].Y - plan[0].Y) / along[1]); }
        Count(holder);
    }

    /// <summary>The curve at a point of a general reference line, by SAP2000's number for its kind (MD's learn-curve files, 2026-12-31: one line of each kind),
    /// and the values that kind has; the others are 0.</summary>
    public sealed record ReferenceCurve(int Kind, double Length = 0, double Radius = 0, double AngleSym = 0, double SlopeRate = 0, int ControlPoints = 0, int DiscretizedPoints = 0, int Order = 0)
    {
        public static readonly ReferenceCurve None = new(0);
        internal void Put(Value point)
        {
            if (Kind == 0) return;
            point.Field("CurveType")!.Number = Kind;
            foreach (var (field, v) in new[] { ("CurveLength", Length), ("Radius", Radius), ("AngleSym", AngleSym), ("SlopeRate", SlopeRate) }) SetDouble(point.Field(field)!, v);
            foreach (var (field, v) in new[] { ("NumContPts", ControlPoints), ("NumDiscPts", DiscretizedPoints), ("CurveOrder", Order) }) point.Field(field)!.Number = v;
        }
    }

    /// <summary>The kinds with their words and fields, in the order SAP2000 exports them. A Bezier or a BSpline Child has a number no save shows.</summary>
    public static readonly (int Kind, string Word, string[] Fields)[] ReferenceCurves =
    [
        (1, "Circular Curve", ["Radius"]), (2, "Highway Curve", ["Radius", "CurveLength"]), (3, "Parabolic Curve", ["AngleSym", "SlopeRate"]),
        (4, "Bezier Curve", ["NumContPts", "NumDiscPts"]), (5, "BSpline Curve", ["NumContPts", "NumDiscPts", "CurveOrder"]),
    ];

    /// <summary>A plan point of a general reference line: where it is in the line's own system, and the curve at the corner there.</summary>
    public sealed record ReferencePlanPoint(double X, double Y, ReferenceCurve? Curve = null)
    {
        /// <summary>The radius the line turns with there. SAP2000's own points stay on the straight sides for the kinds after the Highway Curve.</summary>
        internal double Radius => Curve is { Kind: 1 or 2 } c ? c.Radius : 0;
    }

    /// <summary>The angle a plan line turns at its middle point of three, in radians.</summary>
    internal static double Turn(double ax, double ay, double bx, double by, double cx, double cy)
    {
        var (ux, uy, vx, vy) = (bx - ax, by - ay, cx - bx, cy - by);
        return Math.Atan2(Math.Abs(ux * vy - uy * vx), ux * vx + uy * vy);
    }

    /// <summary>How many steps SAP2000 draws a reference line's arc with: none longer than DiscLength and none wider than DiscAngle. A Circular Curve's are counted over the angle BETWEEN
    /// its two sides, not over the angle the line turns with, as SAP2000 26.3 does in every line seen: radius 41 turning 18.4 degrees has 39 and turning 5.7 degrees 42 (DiscLength 3),
    /// radius 4 at a right angle 18 (DiscAngle 5). A Highway Curve's are counted over its own length: 11 at 3 is 4 (learn-curve-circular, B-sets-5, GR6; read 2027-01-01).</summary>
    public static int ArcSteps(double turn, double radius, double discLength, double discAngle, bool highway)
    {
        var over = highway ? turn : Math.PI - turn;
        return Math.Max(1, (int)Math.Ceiling(Math.Max(over * radius / discLength, over * 180 / Math.PI / discAngle) - 1e-9));
    }

    /// <summary>A Highway Curve's points in plan as SAP2000 26.3 saves them: the point before the curve once more, then the arc from there on, along the side that leads to the corner
    /// (learn-curve-highway: a corner at 30, 0 whose arc runs from 0, 0 to 10.811, 1.754).</summary>
    public static IEnumerable<(double X, double Y, double S)> HighwayPoints((double X, double Y, double S) from, double ux, double uy, int side, double radius, double turn, int steps)
    {
        yield return from;
        for (var n = 1; n <= steps; n++)
        {
            var (along, off) = (radius * Math.Sin(turn * n / steps), side * radius * (1 - Math.Cos(turn * n / steps)));
            yield return (from.X + along * ux - off * uy, from.Y + along * uy + off * ux, from.S + radius * turn * n / steps);
        }
    }

    /// <summary>An elevation point of a general reference line: its length along the plan line and its Z, and the curve there.</summary>
    public sealed record ReferenceElevationPoint(double S, double Z, ReferenceCurve? Curve = null);

    /// <summary>Adds a general reference line, or gives one the file has other points, as SAP2000 26.3's General Reference Line
    /// tables did on S09b (DD2 and DD3, Ahmed's PC 2026-12-23):
    /// <list type="bullet">
    /// <item>GR1, in another system: the system's place in field 2 and in field 8 of its developed elevation; the points stay
    /// in the system's own axes.</item>
    /// <item>GR2, elevation points that are not at the plan points: the drawing points are every length either list has, X and
    /// Y found along the plan line and Z along the elevation one, and the developed elevation goes through them.</item>
    /// <item>GR6, a Circular Curve of radius 4 at a corner: the plan line leaves the corner's two sides at the tangent points
    /// and turns between them in steps of DiscAngle (90 degrees at 5: 18 steps); the point keeps kind 1 and the radius.</item>
    /// <item>GR1 and GR6, a plan line shorter than the last elevation point's length: a plan point is added straight on, to
    /// that length. GR2 and GR3, a plan line longer: the last elevation point is given twice.</item>
    /// <item>GR2 changed in DD3 (its second plan point from 10, 0 to 10, 4): the line keeps its place and its developed
    /// elevation's, and both are built again.</item>
    /// </list>
    /// A curve's points are SAP2000's to 1e-12, not to the last bit. A Highway Curve in plan turns with the radius SAP2000 works out for it, its length over the
    /// angle (learn-curve-highway, 2026-12-31: 11 at 18.4 degrees is 34.19). SAP2000 starts it at the point before, off the corner, and the Engine keeps those very points: Ahmed wants
    /// no difference left by choice (2027-01-01); the form says so. In elevation SAP2000 rounds a Circular Curve alone (B-sets-5, 2026-12-31). SAP2000 opened a hidden line and saved it hidden (NP4 C11).</summary>
    public void SetReferenceLine(string name, string system, IReadOnlyList<ReferencePlanPoint> plan, IReadOnlyList<ReferenceElevationPoint> elevation,
        double discLength, double discAngle, long? color, bool visible)
    {
        Unlocked();
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A general reference line has a name.");
        if (!(discLength > 0) || !(discAngle > 0)) throw new ArgumentException("A general reference line's DiscLength and DiscAngle are more than 0.");
        if (plan.Count < 2 || elevation.Count < 2) throw new ArgumentException("A general reference line has two plan points and two elevation points or more.");
        if (elevation.Zip(elevation.Skip(1)).Any(e => e.Second.S < e.First.S)) throw new ArgumentException("A general reference line's elevation points are in order along it.");
        var systems = List("CoordSystems");
        var place = systems.FindIndex(c => c.Field("Name")?.Text.Equals(system.Length == 0 ? "GLOBAL" : system, StringComparison.OrdinalIgnoreCase) == true);
        if (place < 0) throw new InvalidDataException($"The model has no coordinate system {system}.");
        if (place > 0) CompletePlanLines(systems[place], name);
        var holder = root.Field("GeneralReferenceLines") ?? throw NoTemplate("the general reference lines' place");
        var elevations = List("DevelopedElevations", create: true);
        var at = (holder.Items ?? []).FindIndex(x => x.Field("Name")?.Text == name);
        if (at < 0 && elevations.Any(x => x.Field("Name")?.Text == name)) throw Refused($"a general reference line named as the developed elevation {name}");

        // The plan line: the points, each rounded corner as its arc.
        if (plan.Skip(2).Any(p => p.Curve is { Kind: 2 })) NotProven($"general reference line {name}'s Highway Curve after its second point: where SAP2000 starts it");
        var planPoints = plan.ToList();
        var elevationPoints = elevation.ToList();
        List<(double X, double Y, double S)> Walk()
        {
            var walk = new List<(double X, double Y, double S)> { (planPoints[0].X, planPoints[0].Y, 0) };
            void To(double x, double y)
            {
                var step = Math.Sqrt(Math.Pow(x - walk[^1].X, 2) + Math.Pow(y - walk[^1].Y, 2));
                if (step > 0) walk.Add((x, y, walk[^1].S + step));
            }
            for (var k = 1; k < planPoints.Count; k++)
            {
                var p = planPoints[k];
                if (!(p.Radius > 0) || k == planPoints.Count - 1) { To(p.X, p.Y); continue; }
                var (a, b) = (planPoints[k - 1], planPoints[k + 1]);
                var (l1, l2) = (Math.Sqrt(Math.Pow(p.X - a.X, 2) + Math.Pow(p.Y - a.Y, 2)), Math.Sqrt(Math.Pow(b.X - p.X, 2) + Math.Pow(b.Y - p.Y, 2)));
                if (l1 <= 0 || l2 <= 0) throw new ArgumentException("A general reference line's points are apart.");
                var (ux, uy, vx, vy) = ((p.X - a.X) / l1, (p.Y - a.Y) / l1, (b.X - p.X) / l2, (b.Y - p.Y) / l2);
                var cross = ux * vy - uy * vx;
                var turn = Math.Atan2(Math.Abs(cross), ux * vx + uy * vy);
                if (turn < 1e-12) { To(p.X, p.Y); continue; }
                if (p.Curve!.Kind == 2)
                {
                    // SAP2000's own points for a Highway Curve, wrong as they are: it starts at the point before, not ahead of the corner, and the line goes from its end to the next point.
                    walk.AddRange(HighwayPoints(walk[^1], ux, uy, cross > 0 ? 1 : -1, p.Radius, turn, ArcSteps(turn, p.Radius, discLength, discAngle, highway: true)));
                    continue;
                }
                // The tangent length, as SAP2000 has it (GR6: 4 / tan 45 = 4.000000000000001, the curve starting at 5.999999999999999).
                var tangent = p.Radius / Math.Tan((Math.PI - turn) / 2);
                if (tangent > l1 * (1 + 1e-9) || tangent > l2 * (1 + 1e-9)) throw new InvalidDataException($"General reference line {name}'s curve of radius {N(p.Radius)} does not fit between its points.");
                var side = cross > 0 ? 1 : -1;
                var (sx, sy) = (p.X - tangent * ux, p.Y - tangent * uy);
                var (cx, cy) = (Math.Round(sx - side * uy * p.Radius, 12), Math.Round(sy + side * ux * p.Radius, 12));
                var (rx, ry) = (side * uy, -side * ux); // from the centre to the curve's start
                To(sx, sy);
                var start = walk[^1].S;
                var steps = ArcSteps(turn, p.Radius, discLength, discAngle, highway: false);
                for (var n = 1; n <= steps; n++)
                {
                    var angle = turn * n / steps;
                    var (x, y) = n == steps ? (p.X + tangent * vx, p.Y + tangent * vy) : (cx + p.Radius * (rx * Math.Cos(angle) + ux * Math.Sin(angle)), cy + p.Radius * (ry * Math.Cos(angle) + uy * Math.Sin(angle)));
                    walk.Add((x, y, start + p.Radius * angle));
                }
            }
            return walk;
        }
        var line = Walk();
        if (line.Count < 2) throw new ArgumentException("A general reference line's points are apart.");
        var (length, last) = (line[^1].S, elevationPoints[^1]);
        if (last.S > length * (1 + 1e-9))
        {
            // A plan line that stops short goes straight on to the last elevation point's length (GR1, GR6).
            var (p, q) = (line[^2], line[^1]);
            var more = last.S - length;
            planPoints.Add(new(q.X + more * (q.X - p.X) / (q.S - p.S), q.Y + more * (q.Y - p.Y) / (q.S - p.S)));
            line = Walk();
            line[^1] = (line[^1].X, line[^1].Y, last.S);
        }
        else if (last.S < length * (1 - 1e-9) && elevationPoints[^2].S != last.S)
            elevationPoints.Add(new(last.S, last.Z == 0 ? 0 : -(length - last.S) / last.S * last.Z)); // GR2, GR3 (height 0) and three lines of height 1: the last length once more, its height turned over by what is left of the plan line
        var falls = last.S < length * (1 - 1e-9);
        length = line[^1].S;

        // The elevation line: the points, with the arc of a Circular Curve between the two grades (B-sets-5, 2026-12-31: radius 41 at S 30, from its tangent point 27.955 on). SAP2000's own
        // points stay on the straight grades for every other kind.
        var profile = new List<(double S, double Z)> { (elevationPoints[0].S, elevationPoints[0].Z) };
        for (var k = 1; k < elevationPoints.Count; k++)
        {
            var e = elevationPoints[k];
            if (e.Curve is { Kind: 2, Radius: > 0 }) NotProven($"general reference line {name}'s Highway Curve at {N(e.S)}: its radius in elevation");
            if (e.Curve is not { Kind: 1, Radius: > 0 } round || k == elevationPoints.Count - 1) { profile.Add((e.S, e.Z)); continue; }
            var (a, b) = (elevationPoints[k - 1], elevationPoints[k + 1]);
            var (l1, l2) = (Math.Sqrt(Math.Pow(e.S - a.S, 2) + Math.Pow(e.Z - a.Z, 2)), Math.Sqrt(Math.Pow(b.S - e.S, 2) + Math.Pow(b.Z - e.Z, 2)));
            if (l1 <= 0 || l2 <= 0) throw new ArgumentException("A general reference line's elevation points are apart.");
            var (us, uz, vs, vz) = ((e.S - a.S) / l1, (e.Z - a.Z) / l1, (b.S - e.S) / l2, (b.Z - e.Z) / l2);
            var cross = us * vz - uz * vs;
            var turn = Math.Atan2(Math.Abs(cross), us * vs + uz * vz);
            if (turn < 1e-12) { profile.Add((e.S, e.Z)); continue; }
            var tangent = round.Radius * Math.Tan(turn / 2);
            if (tangent > l1 * (1 + 1e-9) || tangent > l2 * (1 + 1e-9)) throw new InvalidDataException($"General reference line {name}'s curve of radius {N(round.Radius)} in elevation does not fit between its points.");
            var side = cross > 0 ? 1 : -1;
            var (s0, z0) = (e.S - tangent * us, e.Z - tangent * uz);
            var steps = ArcSteps(turn, round.Radius, discLength, discAngle, highway: false);
            for (var n = 0; n <= steps; n++)
            {
                var angle = turn * n / steps;
                var (along2, up) = (round.Radius * Math.Sin(angle), side * round.Radius * (1 - Math.Cos(angle)));
                profile.Add((s0 + along2 * us - up * uz, z0 + along2 * uz + up * us));
            }
        }
        double X(double s, bool y)
        {
            for (var k = 1; k < line.Count; k++)
                if (s <= line[k].S || k == line.Count - 1)
                {
                    var (p, q) = (line[k - 1], line[k]);
                    if (s == p.S) return y ? p.Y : p.X;
                    if (s >= q.S) return y ? q.Y : q.X;
                    return y ? p.Y + (s - p.S) / (q.S - p.S) * (q.Y - p.Y) : p.X + (s - p.S) / (q.S - p.S) * (q.X - p.X);
                }
            return 0;
        }
        double Z(double s)
        {
            if (s <= profile[0].S) return profile[0].Z;
            for (var k = 1; k < profile.Count; k++)
                if (s <= profile[k].S)
                {
                    var (p, q) = (profile[k - 1], profile[k]);
                    return s == q.S || q.S == p.S ? q.Z : p.Z + (s - p.S) / (q.S - p.S) * (q.Z - p.Z);
                }
            return profile[^1].Z;
        }
        // The drawing points: every length either line has a point at, once.
        var lengths = new List<double>();
        foreach (var v in line.Select(p => p.S).Concat(profile.Select(p => p.S).Where(v => v < length)).OrderBy(v => v))
            if (lengths.Count == 0 || v - lengths[^1] > 1e-9 * Math.Max(1, length)) lengths.Add(v);
        lengths[^1] = length;
        var drawing = lengths.Select(v => (X: X(v, false), Y: X(v, true), Z: Z(v), S: v)).ToList();
        // A line that starts with a Highway Curve has its first point twice, and SAP2000 divides by the length between them: its first drawing point is not a number.
        // Where the plan line runs on past the last elevation, SAP2000 draws its end at height 0 (the same three lines; Ahmed 2027-01-01: no difference left by choice).
        if (falls) drawing[^1] = (drawing[^1].X, drawing[^1].Y, 0, drawing[^1].S);
        if (line[0].S == line[1].S) drawing[0] = (double.NaN, double.NaN, double.NaN, drawing[0].S);

        var fresh = at < 0;
        Value e2;
        if (fresh)
        {
            e2 = Model.Layouts.ReadRecord(ReferenceElevationSeed, Model.Version);
            SetText(e2.Field("Name")!, name);
            elevations.Add(e2);
            Recount("DevelopedElevations");
        }
        else
        {
            var was = (int)holder.Items![at].Items![3].Number;
            if (was < 1 || was > elevations.Count || elevations[was - 1].Field("Name")?.Text != name) throw Refused($"general reference line {name}, whose developed elevation is not at its place");
            e2 = elevations[was - 1];
        }
        SetDoubles(e2.Field("X")!, drawing.Select(p => p.X).ToList());
        SetDoubles(e2.Field("Y")!, drawing.Select(p => p.Y).ToList());
        e2.Items![7].Number = drawing.Count;
        e2.Items[8].Number = place + 1;
        var first = Math.Sqrt(Math.Pow(drawing[1].X - drawing[0].X, 2) + Math.Pow(drawing[1].Y - drawing[0].Y, 2));
        if (e2.Items[11].Items is { Count: 3 } along && first > 0) { SetDouble(along[0], (drawing[1].X - drawing[0].X) / first); SetDouble(along[1], (drawing[1].Y - drawing[0].Y) / first); }

        var l = Model.Layouts.ReadRecord(ReferenceLineSeed, Model.Version);
        SetText(l.Field("Name")!, name);
        l.Items![2].Number = place + 1;
        l.Items[3].Number = fresh ? elevations.Count : holder.Items![at].Items![3].Number;
        void Put<T>(string list, string count, IReadOnlyList<T> points, Action<Value, T> set)
        {
            var field = l.Field(list)!;
            var seed = field.Items![0];
            field.Items = points.Select(pt => { var v = Clone(seed); set(v, pt); return v; }).ToList();
            Count(field);
            l.Field(count)!.Number = points.Count;
        }
        void Four(Value v, double x, double y, double z, double s) { SetDouble(v.Field("X")!, x); SetDouble(v.Field("Y")!, y); SetDouble(v.Field("Z")!, z); SetDouble(v.Field("S")!, s); }
        Put("PlanPoints", "NumPlan", planPoints, (v, p) => { Four(v, p.X, p.Y, 0, 0); p.Curve?.Put(v); });
        Put("ElevationPoints", "NumElevation", elevationPoints, (v, p) => { Four(v, 0, 0, p.Z, p.S); p.Curve?.Put(v); });
        Put("PlanDisc", "NumPlanDisc", line, (v, p) => Four(v, p.X, p.Y, 0, p.S));
        Put("ElevationDisc", "NumElevationDisc", profile, (v, p) => Four(v, 0, 0, p.Z, p.S));
        // The points it is drawn through stand in the global system, the others in the line's own (CK3-ref, a system at 3, 4, 5 turned by 20 degrees, 2026-12-31).
        var cs = systems[place];
        var turned = cs.Items![29].Items!;
        double Global(int row, double x, double y, double z, string origin) => cs.Field(origin)!.Double + turned[3 * row].Double * x + turned[3 * row + 1].Double * y + turned[3 * row + 2].Double * z;
        Put("DrawingPoints", "NumDrawing", drawing, (v, p) => Four(v, Global(0, p.X, p.Y, p.Z, "X"), Global(1, p.X, p.Y, p.Z, "Y"), Global(2, p.X, p.Y, p.Z, "Z"), p.S));
        SetDouble(l.Field("DiscLength")!, discLength);
        SetDouble(l.Field("DiscAngle")!, discAngle);
        if (color is { } c) l.Field("Color")!.Number = c;
        l.Field("Visible")!.Number = visible ? 1 : 0;
        SetDouble(l.Field("Length")!, length);
        holder.Items ??= [];
        if (fresh) { holder.Items.Add(l); e2.Items[3].Number = holder.Items.Count; } else holder.Items[at] = l;
        Count(holder);
    }

    /// <summary>Gives a system the Engine added the plan lines SAP2000 gives it when it opens the file (NP4 C12 and C13, 2026-12-23), before a
    /// reference line goes into it: the lines SAP2000 saved in another system were all in one that had them (DD2), and SAP2000 did not open the
    /// file of a line in a system without (NP4 C14). SAP2000 opened the line written this way and kept it (C14 again, 2026-12-23). An axis with no line
    /// gets one at 0 without a name, and a cylindrical system a piece of each circle between two angles beside each other and a line out to
    /// the last circle at each angle, as SAP2000 26.3 made them (CK3-ref-none, -cyl and -cyl-none, 2026-12-31).</summary>
    void CompletePlanLines(Value cs, string line)
    {
        var general = cs.Field("GeneralGrids") ?? throw NoTemplate("a system's plan lines");
        if (general.Items is { Count: > 0 }) return;
        var system = cs.Field("Name")!.Text;
        if (cs.Items![1].Number is not (1 or 2)) throw Refused($"general reference line {line} in {system}, which is no Cartesian and no cylindrical system");
        var like = Model.Layouts.ReadRecord(Convert.FromHexString(GridLineSf1), Model.Version);
        for (var axis = 0; axis < 3; axis++)
        {
            if (GridLines(cs, axis).Count > 0) continue;
            var g = Clone(like);
            SetText(g.Field("GridID")!, "");
            SetDouble(g.Field("Coordinate")!, 0);
            SetDouble(g.Items![14], cs.Field("BubbleSize")!.Double);
            g.Items[17].Number = 2;
            var holder = cs.Field(axis switch { 0 => "XGrids", 1 => "YGrids", _ => "ZGrids" })!;
            holder.Items = [g];
            Count(holder);
            cs.Items[2 + axis].Number = 1;
            cs.Items[33].Number = 1;
        }
        var (xs, ys, zs) = (GridLines(cs, 0), GridLines(cs, 1), GridLines(cs, 2));
        var plan = new List<Value>();
        void Plan(string name, Value own, int number, int axis, double x1, double y1, double x2, double y2)
        {
            var p = Clone(like);
            SetText(p.Field("GridID")!, name);
            foreach (var (at, v) in new[] { (3, 0.0), (4, x1), (5, y1), (6, x2), (7, y2), (8, 0), (9, 0) }) SetDouble(p.Items![at], v);
            p.Field("Color")!.Number = own.Field("Color")!.Number;
            SetDouble(p.Items![14], own.Items![14].Double);
            foreach (var at in new[] { 10, 11, 13, 15, 16, 18, 19, 20, 21 }) p.Items[at].Number = own.Items![at].Number;
            (p.Items[1].Number, p.Items[2].Number, p.Items[17].Number) = (number, axis, zs.Count);
            plan.Add(p);
        }
        double Place(Value l) => l.Field("Coordinate")!.Double;
        if (cs.Items[1].Number == 2)
        {
            static (double X, double Y) Round(double r, double degrees) { var (sin, cos) = Math.SinCos(degrees * Math.PI / 180); return (r * cos, r * sin); }
            for (var i = 0; i < xs.Count; i++)
                for (var k = 1; k < ys.Count; k++)
                {
                    var (from, to) = (Round(Place(xs[i]), Place(ys[k - 1])), Round(Place(xs[i]), Place(ys[k])));
                    Plan($"R={Label(Place(xs[i]))} - {k.ToString(CultureInfo.InvariantCulture)}", xs[i], i + 1, 1, from.X, from.Y, to.X, to.Y);
                }
            for (var i = 0; i < ys.Count; i++)
            {
                var end = Round(xs.Max(Place), Place(ys[i]));
                Plan("T=" + Label(Place(ys[i])), ys[i], i + 1, 2, 0, 0, end.X, end.Y);
            }
        }
        else
        for (var k = 0; k < 2; k++)
        {
            var (own, across) = k == 0 ? (xs, ys) : (ys, xs);
            var (lo, hi) = (across.Min(l => l.Field("Coordinate")!.Double), across.Max(l => l.Field("Coordinate")!.Double));
            if (lo == hi) (lo, hi) = (lo - 0.125, hi + 0.125); // across a single line, as in RebuildPlanLines
            for (var i = 0; i < own.Count; i++)
            {
                var c = own[i].Field("Coordinate")!.Double;
                if (k == 0) Plan("X=" + Label(c), own[i], i + 1, 1, c, lo, c, hi); else Plan("Y=" + Label(c), own[i], i + 1, 2, lo, c, hi, c);
            }
        }
        general.Items = plan;
        Count(general);
        cs.Items[30].Number = plan.Count;
        foreach (var i in new[] { 18, 19, 20 }) SetDouble(cs.Items[i], 1);
    }

    /// <summary>Gives a general reference line another name, and its developed elevation, which has the line's own name.</summary>
    public void RenameReferenceLine(string old, string name)
    {
        Unlocked();
        var lines = root.Field("GeneralReferenceLines")?.Items ?? [];
        var line = lines.Find(l => l.Field("Name")?.Text == old) ?? throw new InvalidDataException($"The model has no general reference line {old}.");
        if (lines.Exists(l => l.Field("Name")?.Text.Equals(name, StringComparison.OrdinalIgnoreCase) == true)) throw new InvalidDataException($"The model already has a general reference line {name}.");
        var elevations = List("DevelopedElevations");
        var place = (int)line.Items![3].Number;
        if (place < 1 || place > elevations.Count || elevations[place - 1].Field("Name")?.Text != old)
            throw Refused($"renaming general reference line {old}, whose developed elevation is not at its place");
        SetText(line.Field("Name")!, name);
        SetText(elevations[place - 1].Field("Name")!, name);
    }

    /// <summary>Deletes a general reference line and its developed elevation (R02: the file went back to the bytes it had
    /// before the line, the list no longer there). A line that is not the last (DD4 of DD3, 2026-12-23: GR1, the first of 29,
    /// deleted by the tables): the lines after it keep one place less for their developed elevation, and those elevations
    /// one line number less.</summary>
    public void DeleteReferenceLine(string name)
    {
        Unlocked();
        var holder = root.Field("GeneralReferenceLines") ?? throw NoTemplate("the general reference lines' place");
        var lines = holder.Items ?? [];
        var at = lines.FindIndex(l => l.Field("Name")?.Text == name);
        if (at < 0) throw new InvalidDataException($"The model has no general reference line {name}.");
        var elevations = List("DevelopedElevations");
        var place = (int)lines[at].Items![3].Number;
        if (place < 1 || place > elevations.Count || elevations[place - 1].Field("Name")?.Text != name)
            throw Refused($"deleting general reference line {name}, whose developed elevation is not at its place");
        // SAP2000 puts the lines' elevations before the grid lines' when it opens a file (NP4 C10 and C11, 2026-12-23), so each is found by its number.
        elevations.RemoveAt(place - 1);
        foreach (var e in elevations) if (e.Items![9].Number == 4 && e.Items[3].Number > at + 1) e.Items[3].Number--;
        foreach (var l in lines) if (l.Items![3].Number > place) l.Items[3].Number--;
        // A model whose only developed elevation was the line's goes back to having none.
        if (elevations.Count == 0) { var holderE = root.Field("DevelopedElevations")!; holderE.Items = null; holderE.Rows = holderE.Columns = 0; }
        else Recount("DevelopedElevations");
        lines.RemoveAt(at);
        if (lines.Count == 0) { holder.Items = null; holder.Rows = 0; holder.Columns = 0; }
        else Count(holder);
    }
}
