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

    /// <summary>A plan point of a general reference line: where it is in the line's own system, and the radius of the Circular
    /// Curve that rounds the corner there (0 for none).</summary>
    public sealed record ReferencePlanPoint(double X, double Y, double Radius = 0);

    /// <summary>An elevation point of a general reference line: its length along the plan line and its Z, and the Highway Curve
    /// there (its length and radius; 0 for none).</summary>
    public sealed record ReferenceElevationPoint(double S, double Z, double CurveLength = 0, double Radius = 0);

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
    /// A curve's points are SAP2000's to 1e-12, not to the last bit. A Highway Curve in elevation is written as the parabola
    /// between its two grades, of the curve's length; the one SAP2000 saved for the table's row (GR30) has points that are not on
    /// the line, so the save says not proven. SAP2000 opened a hidden line and saved it hidden (NP4 C11).</summary>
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
                // The tangent length, as SAP2000 has it (GR6: 4 / tan 45 = 4.000000000000001, the curve starting at 5.999999999999999).
                var tangent = p.Radius / Math.Tan((Math.PI - turn) / 2);
                if (tangent > l1 * (1 + 1e-9) || tangent > l2 * (1 + 1e-9)) throw new InvalidDataException($"General reference line {name}'s curve of radius {N(p.Radius)} does not fit between its points.");
                var side = cross > 0 ? 1 : -1;
                var (sx, sy) = (p.X - tangent * ux, p.Y - tangent * uy);
                var (cx, cy) = (Math.Round(sx - side * uy * p.Radius, 12), Math.Round(sy + side * ux * p.Radius, 12));
                var (rx, ry) = (side * uy, -side * ux); // from the centre to the curve's start
                To(sx, sy);
                var start = walk[^1].S;
                var steps = Math.Max(1, (int)Math.Ceiling(turn * 180 / Math.PI / discAngle - 1e-9));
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
        else if (last.S < length * (1 - 1e-9) && !(elevationPoints[^2].S == last.S && elevationPoints[^2].Z == last.Z))
            elevationPoints.Add(new(last.S, last.Z)); // GR2, GR3: the last point twice
        length = line[^1].S;

        // The elevation line: the points, each Highway Curve as its parabola.
        var profile = new List<(double S, double Z)> { (elevationPoints[0].S, elevationPoints[0].Z) };
        for (var k = 1; k < elevationPoints.Count; k++)
        {
            var e = elevationPoints[k];
            if (!(e.CurveLength > 0) || k == elevationPoints.Count - 1) { profile.Add((e.S, e.Z)); continue; }
            NotProven($"general reference line {name}'s Highway Curve at {N(e.S)}: written as the parabola between its two grades");
            var (a, b) = (elevationPoints[k - 1], elevationPoints[k + 1]);
            if (e.S - e.CurveLength / 2 < a.S - 1e-9 || e.S + e.CurveLength / 2 > b.S + 1e-9 || !(e.S > a.S) || !(b.S > e.S)) throw new InvalidDataException($"General reference line {name}'s curve of length {N(e.CurveLength)} does not fit between its points.");
            var (g1, g2) = ((e.Z - a.Z) / (e.S - a.S), (b.Z - e.Z) / (b.S - e.S));
            var steps = Math.Max(2, (int)Math.Ceiling(e.CurveLength / discLength - 1e-9));
            var (s0, z0) = (e.S - e.CurveLength / 2, e.Z - g1 * e.CurveLength / 2);
            for (var n = 0; n <= steps; n++)
            {
                var x = e.CurveLength * n / steps;
                profile.Add((s0 + x, z0 + g1 * x + (g2 - g1) * x * x / (2 * e.CurveLength)));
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
        Put("PlanPoints", "NumPlan", planPoints, (v, p) => { Four(v, p.X, p.Y, 0, 0); if (p.Radius > 0) { v.Field("CurveType")!.Number = 1; SetDouble(v.Field("Radius")!, p.Radius); } });
        Put("ElevationPoints", "NumElevation", elevationPoints, (v, p) => { Four(v, 0, 0, p.Z, p.S); if (p.CurveLength > 0) { v.Field("CurveType")!.Number = 2; SetDouble(v.Field("CurveLength")!, p.CurveLength); SetDouble(v.Field("Radius")!, p.Radius); } });
        Put("PlanDisc", "NumPlanDisc", line, (v, p) => Four(v, p.X, p.Y, 0, p.S));
        Put("ElevationDisc", "NumElevationDisc", profile, (v, p) => Four(v, 0, 0, p.Z, p.S));
        Put("DrawingPoints", "NumDrawing", drawing, (v, p) => Four(v, p.X, p.Y, p.Z, p.S));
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
    /// file of a line in a system without (NP4 C14). A Cartesian system with an X, a Y and a Z line is made whole here. Any other one is
    /// refused, as SAP2000 fills it with lines of its own that the model does not have. SAP2000 opened the line written this way and kept it (C14 again, 2026-12-23).</summary>
    void CompletePlanLines(Value cs, string line)
    {
        var general = cs.Field("GeneralGrids") ?? throw NoTemplate("a system's plan lines");
        if (general.Items is { Count: > 0 }) return;
        var system = cs.Field("Name")!.Text;
        var (xs, ys, zs) = (GridLines(cs, 0), GridLines(cs, 1), GridLines(cs, 2));
        if (cs.Items![1].Number != 1 || xs.Count == 0 || ys.Count == 0 || zs.Count == 0)
            throw Refused($"general reference line {line} in {system}, which SAP2000 has not opened yet: SAP2000 may not open the file. Give {system} an X, a Y and a Z grid line (Cartesian), or open and save the file in SAP2000 first, then add the line");
        var like = List("CoordSystems").SelectMany(s => s.Field("GeneralGrids")?.Items ?? []).FirstOrDefault(g => g.Class is not null) ?? throw NoTemplate("a plan grid line to copy");
        var plan = new List<Value>();
        for (var k = 0; k < 2; k++)
        {
            var (own, across) = k == 0 ? (xs, ys) : (ys, xs);
            var (lo, hi) = (across.Min(l => l.Field("Coordinate")!.Double), across.Max(l => l.Field("Coordinate")!.Double));
            if (lo == hi) (lo, hi) = (lo - 0.125, hi + 0.125); // across a single line, as in RebuildPlanLines
            for (var i = 0; i < own.Count; i++)
            {
                var c = own[i].Field("Coordinate")!.Double;
                var p = Clone(like);
                SetText(p.Field("GridID")!, (k == 0 ? "X=" : "Y=") + Label(c));
                foreach (var (at, v) in k == 0 ? new[] { (3, 0.0), (4, c), (5, lo), (6, c), (7, hi), (8, 0), (9, 0) } : [(3, 0.0), (4, lo), (5, c), (6, hi), (7, c), (8, 0), (9, 0)]) SetDouble(p.Items![at], v);
                p.Field("Color")!.Number = own[i].Field("Color")!.Number;
                SetDouble(p.Items![14], own[i].Items![14].Double);
                foreach (var at in new[] { 10, 11, 13, 15, 16, 18, 19, 20, 21 }) p.Items[at].Number = own[i].Items![at].Number;
                (p.Items[1].Number, p.Items[2].Number, p.Items[17].Number) = (i + 1, k + 1, zs.Count);
                plan.Add(p);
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
