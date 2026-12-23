using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>Tendons drawn between two joints, as SAP2000 26.3 saved them (sap-kinds-am T01 on D19011 and sap-kind-abcm
/// P01-B2 on the pile model, Ahmed's PC, 2026-12-06: the four tendon tables imported with TX1, 2 m level along X,
/// segments Start of Tendon and Linear, MaxDiscLen 1.524, load group ALL).</summary>
public sealed partial class SdbEdits
{
    /// <summary>The tendon T01 saved (TX1, joint 8240 to a new joint 2 m along X, section 6T22(BEAM), the first): a frame
    /// record with field 42 3 and 51 5, its tendon data holding the two segments, 2 pieces of 1 m along its chord and its
    /// tendon's cable data. P01-B2 saved the same bytes but for its joints and coordinates. Its GUID is empty, as SAP2000
    /// left it.</summary>
    static readonly byte[] TendonSeed = Convert.FromHexString("010D535F4C494E454F424A45435453040000000354583100000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000102000000A60F0000231D000001000000000000000000000000000000000000000000000000000000020000000600000001000000000000E03F0900000000000000000000000000000000000000000000000000000000000000000000000000400000000000000040000000000000000000000000000001000100000000000000000000000000000000000000000000000000000000000001060000000000000000000000000000000000000000000000000000000100010A00000001010101010101010101010A000000010101010101010101010000000000000000000C00000001155459566563746F7253706563696669636174696F6E01000000010000000100000003000000010000000000000000000000000000000000F03F00000000000000000000000000000000010300000003000000000000000000F03F0000000000000080000000000000000000000000000000000000000000000000000000000000F0BF0000000000000000000000000000F03F0000000000000000010300000003000000000000000000F03F0000000000000080000000000000000000000000000000000000000000000000000000000000F0BF0000000000000000000000000000F03F0000000000000000010A0000000000000000000000000000000000000000000300000003000000010300000001075459506F696E74010000009A999999999925409A99999999992540666666666666324001075459506F696E74010000009A999999999927409A99999999992540666666666666324001075459506F696E74010000009A999999999929409A9999999999254066666666666632400102000000000000000000F03F000000000000F03F000000000000000000000000010E535F505454656E646F6E44617461010000000200000001020000000113535F54656E646F6E5365676D656E744461746102000000010000009A999999999925409A999999999925406666666666663240000000000113535F54656E646F6E5365676D656E744461746102000000030000009A999999999929409A99999999992540666666666666324000000000FCA9F1D24D62F83F0100000000000000000000000000010B535F4361626C65446174610100000001000000000800000067226C787A597C4067226C787A597C4067226C787A597C40A60A462575029A3FA60A462575029A3F00000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000010B535F437572766544617461010000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000050000000900000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000");

    /// <summary>The hinge assignment SAP2000 gave the new tendon (T01 and P01-B2, the same bytes), not a blank one as
    /// for a frame drawn in a model analysed before.</summary>
    static readonly byte[] TendonHingeSeed = Convert.FromHexString("0112535F4672616D6548696E676541737369676E02000000010000000000000000000111535F48696E67654F76657277726974657303000000009A9999999999C93F01009A9999999999B93F0107535F48696E676508000000000000000000000000000000000000000000000000000000000000000000000001000000010000009A9999999999B93F000000000000F03F010D48696E6765415343453431313701000000030000000200000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000059C000000000000059400000000000005940000000009A9999999999B93F00000000000000000001000000000000007B14AE47E17A843F00000000000000000000000000000000000000000000000000000000000059C000000000000000000000594000000000000059409A9999999999C93F9A9999999999C93F00000000000000000000E03F010000000100000001000000009A9999999999B93F000000000000000000001040010D48696E6765415343453431313301000000030000000200000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000059C000000000000059400000000000005940000000009A9999999999B93F00000000000000000002000000000000007B14AE47E17A843F010000000100000001000000009A9999999999B93F000000000000000000001040010E535F48696E676546454D413335360100000003000000000000000200000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000059C000000000000059400000000000005940000000009A9999999999B93F00100000000B0000000000000000000000010F535F48696E676543616C7472616E730200000000000000000000000000F03F01000000000000000000000000000000000000000000000000000000000000000000000000000000100000000B00000001000000000000000000000000000000000000000000000000000001333333333333D33F9A9999999999B93F000100000001000000333333333333F33F0500000000");

    /// <summary>The tendon segment types SAP2000 keeps by code (T01 1 Start of Tendon, 3 Linear; sap-tendon-shapes P1 7
    /// Parabola Intermediate Point and 6 Parabola End Point).</summary>
    public const long TendonStart = 1, TendonLinear = 3, TendonParabolaEnd = 6, TendonParabolaMid = 7, TendonCircleEnd = 8, TendonCircleMid = 9;

    static double Dist((double X, double Y, double Z) a, (double X, double Y, double Z) b) => Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y) + (b.Z - a.Z) * (b.Z - a.Z));

    /// <summary>The tendon sections' list, where the model keeps it, or null when it has none.</summary>
    List<Value>? TendonSectionList()
    {
        var block = root.Items!.FirstOrDefault(v => v.Kind == Kind.Group && v.Items?.Any(x => x.Name == "LinkProperties") == true);
        return block?.Items!.Where(x => x.Kind == Kind.Present).SelectMany(p => p.Items ?? []).FirstOrDefault(x => x.Name == "TendonSections")?.Items;
    }

    /// <summary>Adds a tendon from joint I to joint J along its segments, as the four tendon tables imported saved it (T01,
    /// P01-B2 straight and level; sap-tendon-shapes P1/S1 a parabola, P2/S2 sloping, P3 three linear segments; Ahmed's PC
    /// 2026-12-06, written by Ehab 2026-12-07): a copy of T01's record with its joints, its section's place, its chord, its
    /// axes (FrameAxes of the chord, as a frame's), its segments and its discretization length. SAP2000 cuts the tendon into
    /// N equal steps along its chord, N the chord over the discretization length rounded up, each point on the tendon's own
    /// path at that place along the chord (a parabola through its three points, Lagrange in the chord parameter), keeps the
    /// pieces' lengths, their sum in field 18 and the chord in 19. A level tendon's output stations are a beam's (chord at
    /// the spacing, rounded, plus two); a sloping one's a brace's (minimum 3, no spacing), as P2 and S2 saved them. A path
    /// whose own length gives another N is refused: no save shows which length SAP2000 cuts by.</summary>
    public string AddTendon(string name, string jointI, string jointJ, string section, double maxDiscLength) =>
        AddTendon(name, jointI, jointJ, section, maxDiscLength, null);

    /// <param name="start">Where the tendon starts when that is not joint I: SAP2000's Quick Start puts a tendon's ends above
    /// its joints (S4a, 2026-12-22: 0.3048 m above both). An end stays square to its joint across the chord.</param>
    public string AddTendon(string name, string jointI, string jointJ, string section, double maxDiscLength, IReadOnlyList<(long Type, double X, double Y, double Z)>? path, (double X, double Y, double Z)? start = null)
    {
        Unlocked();
        if (!(maxDiscLength > 0)) throw new ArgumentException("A tendon's discretization length is more than 0.");
        var points0 = List("Points");
        var frames = List("Frames");
        var i = Find(points0, JName, jointI, "joint", "S_POINTOBJECTS", 3);
        var j = Find(points0, JName, jointJ, "joint", "S_POINTOBJECTS", 3);
        if (i == j) throw Refused("a tendon from a joint to itself");
        Unique(frames, FName, name, "frame or tendon");
        var sections = TendonSectionList() ?? [];
        var place = sections.FindIndex(t => t.Field("Name")?.Text == section);
        if (place < 0) throw new InvalidDataException($"The model has no tendon section {section}.");
        var hinges = HingeList();
        if (hinges.Count != frames.Count) throw NoTemplate("a hinge assignment for every frame");

        var (fi, fj) = (i.Items!, j.Items!);
        double xi = fi[JX].Double, yi = fi[JY].Double, zi = fi[JZ].Double, xj = fj[JX].Double, yj = fj[JY].Double, zj = fj[JZ].Double;
        path ??= [(TendonLinear, xj, yj, zj)];
        var t = Model.Layouts.ReadRecord(TendonSeed, Model.Version);
        var f = t.Items!;
        SetText(f[FName], name);
        f[FJointI].Number = points0.IndexOf(i) + 1;
        f[FJointJ].Number = points0.IndexOf(j) + 1;
        f[FSection].Number = place + 1;
        ShapeTendon(t, name, (xi, yi, zi), (xj, yj, zj), start ?? (xi, yi, zi), path, maxDiscLength);
        var (dx, dy, dz) = (xj - xi, yj - yi, zj - zi);
        var chord = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        if (Math.Abs(dz) > 1e-9 * chord)
        {
            // A sloping tendon's stations as a brace's: no spacing, at least 3 (P2, S2).
            f[14].Number = 0;
            f[16].Number = 3;
            f[FStations].Number = 3;
        }
        // A level one's as a beam's: the chord at the spacing, rounded, plus two (T01 6, P1 14, P3 20).
        else f[FStations].Number = (long)Math.Round(chord / f[FMaxSpacing].Double) + 2;
        frames.Add(t);
        Recount("Frames");
        hinges.Add(Model.Layouts.ReadRecord(TendonHingeSeed, Model.Version));
        Count(Hinges());
        Connect(i, FrameObject, frames.Count);
        Connect(j, FrameObject, frames.Count);
        NewObject(i, JFlags, JFlags2);
        NewObject(j, JFlags, JFlags2);
        return name;
    }

    /// <summary>Gives a tendon the file has another shape, as Tendon Data's OK does (Quick Start's Parabolic Tendon 1 over two
    /// spans saved as S4a, SAP2000 26.3 on Ahmed's PC, 2026-12-22): its segments, its points along them and its lengths, cut as a tendon that comes in by its tables is
    /// (Tendon Data itself cuts each half parabola in two). Its joints, section, stations and loads stay.</summary>
    public void SetTendonShape(string tendon, double maxDiscLength, (double X, double Y, double Z) start, IReadOnlyList<(long Type, double X, double Y, double Z)> path)
    {
        Unlocked();
        if (!(maxDiscLength > 0)) throw new ArgumentException("A tendon's discretization length is more than 0.");
        var record = Find(List("Frames"), FName, tendon, "tendon", "S_LINEOBJECTS", 4);
        if (record.Field("PTTendon")?.Field("Segments")?.Items is not { Count: > 0 }) throw new InvalidDataException($"The model has no tendon {tendon}.");
        var points = List("Points");
        (double, double, double) Joint(int field) { var p = points[(int)record.Items![field].Number - 1].Items!; return (p[JX].Double, p[JY].Double, p[JZ].Double); }
        ShapeTendon(record, tendon, Joint(FJointI), Joint(FJointJ), start, path, maxDiscLength);
    }

    /// <summary>Writes a tendon record's shape: the points SAP2000 puts on it, their lengths, its axes and its segments.</summary>
    void ShapeTendon(Value t, string name, (double X, double Y, double Z) endI, (double X, double Y, double Z) endJ, (double X, double Y, double Z) start, IReadOnlyList<(long Type, double X, double Y, double Z)> path, double maxDiscLength)
    {
        var seed = Model.Layouts.ReadRecord(TendonSeed, Model.Version);
        var ((xi, yi, zi), (xj, yj, zj)) = (endI, endJ);
        double dx = xj - xi, dy = yj - yi, dz = zj - zi;
        var chord = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        if (path.Count == 0) throw new ArgumentException($"Tendon {name} has no segment.");
        // The path's places along its own line, from its start (0) to its end (1), and its corners, for the points SAP2000 puts on it. SAP2000
        // cuts that line, not the one between the joints: an end moved off them, up or past, is cut by where it is (SC2b to SC2e, 2026-12-23).
        double ex = path[^1].X - start.X, ey = path[^1].Y - start.Y, ez = path[^1].Z - start.Z;
        var own = Math.Sqrt(ex * ex + ey * ey + ez * ez);
        if (!(own > 1e-9 * chord)) throw new ArgumentException($"Tendon {name} ends where it starts.");
        var corners = new List<(double T, double X, double Y, double Z, long Type)> { (0, start.X, start.Y, start.Z, TendonStart) };
        foreach (var (type, x, y, z) in path)
            corners.Add((((x - start.X) * ex + (y - start.Y) * ey + (z - start.Z) * ez) / (own * own), x, y, z, type));
        // Only a straight tendon was saved with its ends off its joints; one of several segments only with both moved alike (S4a).
        if (path.Count > 1 && Dist((ex, ey, ez), (dx, dy, dz)) > 1e-6 * chord) NotProven($"tendon {name}: several segments with an end off its joints");
        for (var k = 1; k < corners.Count; k++)
            if (!(corners[k].T > corners[k - 1].T)) throw Refused($"tendon {name}: a segment point that does not go on from its start to its end");
        (double X, double Y, double Z) At(double u)
        {
            var k = 1;
            while (k < corners.Count - 1 && corners[k].T < u) k++;
            var (a, b) = (corners[k - 1], corners[k]);
            if (b.Type == TendonParabolaMid || b.Type == TendonParabolaEnd)
            {
                // The parabola through its start, middle and end points, in the chord parameter.
                var (p0, pm, p2) = b.Type == TendonParabolaMid ? (a, b, corners[k + 1]) : (corners[k - 2], a, b);
                double L0(double v) => (v - pm.T) * (v - p2.T) / ((p0.T - pm.T) * (p0.T - p2.T));
                double L1(double v) => (v - p0.T) * (v - p2.T) / ((pm.T - p0.T) * (pm.T - p2.T));
                double L2(double v) => (v - p0.T) * (v - pm.T) / ((p2.T - p0.T) * (p2.T - pm.T));
                return (p0.X * L0(u) + pm.X * L1(u) + p2.X * L2(u), p0.Y * L0(u) + pm.Y * L1(u) + p2.Y * L2(u), p0.Z * L0(u) + pm.Z * L1(u) + p2.Z * L2(u));
            }
            var w = (u - a.T) / (b.T - a.T);
            return (a.X + (b.X - a.X) * w, a.Y + (b.Y - a.Y) * w, a.Z + (b.Z - a.Z) * w);
        }
        // A tendon with a circle in it is cut segment by segment (Z5 TC1 and TC2, SAPSAVES26, 2026-12-23): each segment into the pieces its
        // own chord needs, in equal steps; a circle's points are the arc's, square to the line from its start to its end.
        if (path.Any(x => x.Type is TendonCircleMid or TendonCircleEnd))
        {
            var cut = new List<(double, double, double)> { (start.X, start.Y, start.Z) };
            for (var k = 1; k < corners.Count; k++)
            {
                var (a, b) = (corners[k - 1], corners[k]);
                var n = Math.Max(1, (int)Math.Ceiling(Dist((a.X, a.Y, a.Z), (b.X, b.Y, b.Z)) / maxDiscLength - 1e-12));
                for (var i = 1; i < n; i++)
                    cut.Add(b.Type is TendonCircleMid or TendonCircleEnd
                        ? OnCircle(name, b.Type == TendonCircleMid ? a : corners[k - 2], b.Type == TendonCircleMid ? b : a, b.Type == TendonCircleMid ? corners[k + 1] : b, a, b, (double)i / n)
                        : At(a.T + (b.T - a.T) * i / n));
                cut.Add((b.X, b.Y, b.Z));
            }
            Shaped(cut);
            return;
        }
        var pieces = Math.Max(1, (int)Math.Ceiling(own / maxDiscLength - 1e-12));
        var points = Enumerable.Range(0, pieces + 1).Select(k => k == 0 ? (start.X, start.Y, start.Z) : k == pieces ? (path[^1].X, path[^1].Y, path[^1].Z) : At((double)k / pieces)).ToList();
        var lengths = Enumerable.Range(0, pieces).Select(k => Dist(points[k], points[k + 1])).ToList();
        if ((int)Math.Ceiling(lengths.Sum() / maxDiscLength - 1e-12) != pieces) throw Refused($"tendon {name}, whose length along its curve is cut into another number of pieces than the line from its start to its end: no save shows which SAP2000 takes");
        Shaped(points);

        void Shaped(List<(double, double, double)> points)
        {
        var lengths = Enumerable.Range(0, points.Count - 1).Select(k => Dist(points[k], points[k + 1])).ToList();
        var f = t.Items!;
        SetDouble(f[FLength], lengths.Sum());
        SetDouble(f[FLength2], chord);
        var axes = FrameAxes(dx, dy, dz);
        SetAxes(f[FAxes], axes);
        SetAxes(f[FAxes2], axes);
        var curve = f[f.FindIndex(x => x.Name == "CurvePoints")];
        var pointSeed = seed.Items![f.IndexOf(curve)].Items![0];
        curve.Items = points.Select(q => { var c = Fresh(pointSeed); var v = c.Items!; SetDouble(v[0], q.Item1); SetDouble(v[1], q.Item2); SetDouble(v[2], q.Item3); return c; }).ToList();
        f[f.IndexOf(curve) - 1].Number = points.Count;
        var pieceSeed = seed.Items![45].Items![0];
        f[45].Items = lengths.Select(l => { var c = Fresh(pieceSeed); SetDouble(c, l); return c; }).ToList();
        var pt = t.Field("PTTendon")!;
        var segField = pt.Field("Segments")!;
        var segSeed = seed.Field("PTTendon")!.Field("Segments")!.Items![1];
        var first = segField.Items![0];
        first.Field("Type")!.Number = TendonStart;
        SetDouble(first.Field("X")!, start.X); SetDouble(first.Field("Y")!, start.Y); SetDouble(first.Field("Z")!, start.Z);
        segField.Items = [first, .. path.Select(sg => { var c = Fresh(segSeed); c.Field("Type")!.Number = sg.Type; SetDouble(c.Field("X")!, sg.X); SetDouble(c.Field("Y")!, sg.Y); SetDouble(c.Field("Z")!, sg.Z); return c; })];
        pt.Items![0].Number = segField.Items.Count;
        SetDouble(pt.Field("MaxDiscLength")!, maxDiscLength);
        // The Parabolic Calculator's own points have no table, so a shape given here is one typed in the layout grid.
        foreach (var x in new[] { "CalcPlane", "NumCalcPoints", "CalcSegments" }) pt.Field(x)!.Number = 0;
        pt.Field("CalcPoints")!.Items = null;
        }
    }

    /// <summary>A point of the circle through <paramref name="p0"/>, <paramref name="pm"/> and <paramref name="p2"/>: its foot on the line from
    /// p0 to p2 is <paramref name="part"/> of the way from <paramref name="a"/>'s foot to <paramref name="b"/>'s (Z5, to the last digits).</summary>
    static (double, double, double) OnCircle(string name, (double T, double X, double Y, double Z, long Type) p0, (double T, double X, double Y, double Z, long Type) pm, (double T, double X, double Y, double Z, long Type) p2,
        (double T, double X, double Y, double Z, long Type) a, (double T, double X, double Y, double Z, long Type) b, double part)
    {
        double[] V((double T, double X, double Y, double Z, long Type) p) => [p.X - p0.X, p.Y - p0.Y, p.Z - p0.Z];
        static double Dot(double[] u, double[] v) => u[0] * v[0] + u[1] * v[1] + u[2] * v[2];
        double[] end = V(p2), mid = V(pm);
        var length = Math.Sqrt(Dot(end, end));
        double[] e = [end[0] / length, end[1] / length, end[2] / length];
        // In the circle's plane: along e, and square to it toward the middle point.
        var m1 = Dot(mid, e);
        double[] up = [mid[0] - m1 * e[0], mid[1] - m1 * e[1], mid[2] - m1 * e[2]];
        var m2 = Math.Sqrt(Dot(up, up));
        if (m2 < 1e-9 * length) throw new ArgumentException($"Tendon {name}: a circle's three points are on one line.");
        up = [up[0] / m2, up[1] / m2, up[2] / m2];
        var c1 = length / 2;
        var c2 = (m1 * m1 + m2 * m2 - length * m1) / (2 * m2);
        var radius2 = c1 * c1 + c2 * c2;
        var s = Dot(V(a), e) + (Dot(V(b), e) - Dot(V(a), e)) * part;
        // The arc on the middle point's side.
        var h = c2 + Math.Sqrt(Math.Max(0, radius2 - (s - c1) * (s - c1)));
        return (p0.X + s * e[0] + h * up[0], p0.Y + s * e[1] + h * up[1], p0.Z + s * e[2] + h * up[2]);
    }

    /// <summary>Gives a tendon another tendon section, as TendonObj.SetProperty does (P20d from P20c, SAP2000 26.3 on
    /// Ahmed's PC, 2026-12-16: CPM-TN from CPM-TS to CPM-T17): the one field SAP2000 changed is the section's place (field 8).
    /// The cable data the tendon record holds stayed as it was. Field 33's first item, which SAP2000 put back to 0 on
    /// every object of the file at that save, is a state of the save, not of the change, and is left as it is.</summary>
    public void SetTendonSection(string tendon, string section)
    {
        Unlocked();
        var record = Find(List("Frames"), FName, tendon, "tendon", "S_LINEOBJECTS", 4);
        if (record.Field("PTTendon")?.Field("Segments")?.Items is not { Count: > 0 }) throw new InvalidDataException($"The model has no tendon {tendon}.");
        var place = (TendonSectionList() ?? []).FindIndex(t => t.Field("Name")?.Text == section);
        if (place < 0) throw new InvalidDataException($"The model has no tendon section {section}.");
        record.Items![FSection].Number = place + 1;
    }

    /// <summary>Changes a tendon or cable section the file has: its material, area, how the size is given, colour and eight
    /// modifiers, and a tendon's model option and prestress type. The places are the ones a new section is written to and a
    /// file's own is read from (DB-T1 to DB-T4, DB-CB1 to DB-CB3, 2026-12-23).</summary>
    public void ChangeRodSection(bool tendon, string name, string material, double area, bool byDiameter, long color, IReadOnlyList<double> modifiers, bool elements = false, bool postTension = true)
    {
        Unlocked();
        if (!(area > 0)) throw new ArgumentException("A section's area is more than 0.");
        var list = SectionPlace(tendon ? 1 : 0).Items?.FirstOrDefault(x => x.Name == (tendon ? "TendonSections" : "CableSections"))?.Items ?? [];
        var s = list.Find(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no {(tendon ? "tendon" : "cable")} section {name}.");
        s.Field("Material")!.Number = MaterialPlace(material);
        SetDouble(s.Field("Area")!, area);
        s.Items![5].Number = byDiameter ? 0 : 1;
        SetDoubles(s.Field("Modifiers")!, [.. modifiers]);
        s.Field("Color")!.Number = color;
        if (!tendon) return;
        s.Items[6].Number = elements ? 2 : 1;
        s.Items[7].Number = postTension ? 2 : 1;
    }
}
