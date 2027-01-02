using System.Buffers.Binary;
using System.Globalization;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Advanced local axes of frames, areas and links (Assign > ... > Local Axes, Advanced; Ahmed 2026-12-23). Each record keeps
/// after its angle a byte that says they are used, the local plane, and a vector record (TYVectorSpecification) of the kind S11's section cut SC-ADV
/// showed: the choice (1 Coord Dir, 2 Two Joints, 3 User Vector), the coordinate system's place, two directions, the places of two joints
/// (two whole numbers; AX1, 2026-12-23: the directions stay beside them), and the user vector. Objects never given any keep SAP2000's defaults there: plane 12 to Z then X for a frame or link, 32 to Z then Y for an
/// area, and those give back exactly the axes SAP2000 saved for them. C2c to C2e (2026-12-23) show directions and a user vector.
/// </summary>
public sealed partial class SdbEdits
{
    /// <summary>A vector of an object's advanced axes: its choice, its two directions (1 X, 2 Y, 3 Z, negative the other way), its own
    /// X, Y, Z, and the places of its two joints (0 the object's centre).</summary>
    public sealed record AxisVector(int Choice, long One, long Two, double[] Xyz, int FirstJoint = 0, int SecondJoint = 0);

    /// <summary>An object's advanced axes: its plane, the vector its plane follows and, for a link, the one axis 1 follows when it has no length.</summary>
    public sealed record AdvancedAxes(int Plane, AxisVector InPlane, AxisVector? Axis);

    /// <summary>Where each kind of object keeps its angle, plane, vectors and two axes tables.</summary>
    static (int Angle, int Plane, int? Axis, int InPlane, int Axes, int Axes2) AxesAt(string kind) => kind switch
    {
        "Frame" => (FAngle, FAngle + 1, null, FAngle + 2, FAxes, FAxes2),
        "Area" => (AAngle, AAngle + 1, null, AAngle + 2, AAxes, AAxes2),
        "Link" => (11, 12, 13, 14, 15, 16),
        "Solid" => (7, 8, 9, 10, 11, 12), // three angles and a whole number, -1 when the axes are advanced (SR01, SR02, 2027-01-02)
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    static AdvancedAxes DefaultAxes(string kind) => kind == "Area"
        ? new(32, new(1, 3, 2, [1, 0, 0]), null)
        : kind == "Solid" ? new(31, new(1, 1, 2, [1, 0, 0]), new(1, 3, 1, [0, 0, 1]))
        : new(12, new(1, 3, 1, [1, 0, 0]), kind == "Link" ? new(1, 3, 1, [0, 0, 1]) : null);

    static double[] UnitOf(long way) => Math.Abs(way) switch { 1 => [Math.Sign(way), 0, 0], 2 => [0, Math.Sign(way), 0], _ => [0, 0, Math.Sign(way)] };
    static double[] CrossOf(double[] a, double[] b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
    static double LengthOf(double[] v) => Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
    static double[] Unit(double[] v) { var r = 1 / LengthOf(v); return [v[0] * r, v[1] * r, v[2] * r]; }

    static AxisVector ReadVector(Value v) => new((int)v.Items![0].Number, v.Items[2].Number, v.Items[3].Number, [v.Items[5].Double, v.Items[6].Double, v.Items[7].Double], VectorJoints(v).First, VectorJoints(v).Second);

    /// <summary>The places of the two joints a vector record names, 0 for none.</summary>
    static (int First, int Second) VectorJoints(Value v) => v.Items![4].Bytes is { Length: 8 } b ? (BinaryPrimitives.ReadInt32LittleEndian(b), BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(4))) : (0, 0);

    static void PutVectorJoints(Value v, int first, int second)
    {
        var b = new byte[8];
        BinaryPrimitives.WriteInt32LittleEndian(b, first);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(4), second);
        v.Items![4].Bytes = b;
    }

    static void PutVector(Value v, AxisVector a)
    {
        if (!Is(v, "TYVectorSpecification", 1)) throw NoTemplate("an object's axis vector");
        // Written as 1 (GLOBAL), a vector in another system would turn the object with no word.
        if (v.Items![1].Number > 1) throw Refused("a change to advanced axes in a coordinate system other than GLOBAL");
        (v.Items![0].Number, v.Items[1].Number, v.Items[2].Number, v.Items[3].Number) = (a.Choice, 1, a.One, a.Two);
        PutVectorJoints(v, a.FirstJoint, a.SecondJoint);
        for (var k = 0; k < 3; k++) SetDouble(v.Items[5 + k], a.Xyz[k]);
    }

    /// <summary>The vectors a "Local Axes Assignments 2 - Advanced" row gives.</summary>
    AdvancedAxes AxesOfRow(string kind, string name, IReadOnlyDictionary<string, string> row)
    {
        string V(string k) => row.TryGetValue(k, out var v) ? v.Trim() : "";
        long Way(string w) => w.TrimStart('+', '-').ToUpperInvariant() switch { "X" => 1, "Y" => 2, "Z" => 3, _ => throw Refused($"{kind.ToLowerInvariant()} {name}'s advanced axes along {(w.Length == 0 ? "no direction" : w)}") } * (w.StartsWith('-') ? -1 : 1);
        double Num(string k) => double.TryParse(V(k), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0;
        int Joint(string k) => V(k) is "" or "None" or "0" ? 0 : (int)PointPlace(V(k));
        var had = DefaultAxes(kind);
        AxisVector One(string pre, string d1, string? d2, AxisVector d)
        {
            if (V(pre + "CoordSys") is { Length: > 0 } s && !s.Equals("GLOBAL", StringComparison.OrdinalIgnoreCase)) throw Refused($"{kind.ToLowerInvariant()} {name}'s advanced axes in coordinate system {s}");
            var choice = V(pre + "Option1") is { Length: > 0 } o ? Array.FindIndex(AxisChoices, c => c.Equals(o, StringComparison.OrdinalIgnoreCase)) + 1 : 1;
            // Beside two joints a link's plane has X and Y (T06 of 2026-12-31).
            if (choice == 2 && kind == "Link" && d2 is not null) d = d with { One = 1, Two = 2 };
            var first = V(d1).Length > 0 ? Way(V(d1)) : d.One;
            // A link's axis has one direction in the row; the record's second is X, or Y where the first is X (C2f LS).
            AxisVector Directions(int by) => new(by, first, d2 is null ? Math.Abs(first) == 1 ? 2 : 1 : V(d2).Length > 0 ? Way(V(d2)) : d.Two,
                [.. new[] { "VecX", "VecY", "VecZ" }.Select((k, i) => V(pre + k).Length > 0 ? Num(pre + k) : by == 3 ? 0 : d.Xyz[i])]);
            return choice switch
            {
                1 => Directions(1),
                2 => Directions(2) with { FirstJoint = Joint(pre + "VecJt1"), SecondJoint = Joint(pre + "VecJt2") }, // and beside two joints (AX1)
                3 => Directions(3), // the directions stay beside a vector of the user's own (C2c F-AY)
                _ => throw Refused($"{kind.ToLowerInvariant()} {name}'s advanced axes by {V(pre + "Option1")}"),
            };
        }
        var plane = int.TryParse(V("LocalPlane"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var p) ? p : had.Plane;
        if (!(kind == "Area" ? plane is 31 or 32 : kind == "Solid" ? plane is 12 or 13 or 21 or 23 or 31 or 32 : plane is 12 or 13)) throw Refused($"{kind.ToLowerInvariant()} {name}'s advanced axes by local plane {V("LocalPlane")}");
        return new(plane, One("Pl", "CoordDir1", "CoordDir2", had.InPlane), had.Axis is { } axis ? One("Ax", "AxCoordDir", null, axis) : null);
    }

    /// <summary>The row SAP2000's "Local Axes Assignments 2 - Advanced" has for an object, null when its axes are not advanced.</summary>
    public static Dictionary<string, string>? AdvancedRow(string kind, Value record, Func<long, string> joint, Func<long, string>? system = null)
    {
        var at = AxesAt(kind);
        if (!IsAdvanced(kind, record) || record.Items is null) return null;
        var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [kind] = record.Items[0].Text, ["LocalPlane"] = record.Items[at.Plane].Number.ToString(CultureInfo.InvariantCulture) };
        static string Way(long n) => (n < 0 ? "-" : "") + (Math.Abs(n) switch { 1 => "X", 2 => "Y", 3 => "Z", _ => "" });
        string Joint(long n) => n == 0 ? "None" : joint(n);
        void Put(string pre, AxisVector v, long own)
        {
            row[pre + "Option1"] = v.Choice is >= 1 and <= 3 ? AxisChoices[v.Choice - 1] : v.Choice.ToString(CultureInfo.InvariantCulture);
            // SAP2000's export has every field, whichever its choice uses (C2c, C2e, 2026-12-23).
            row[pre + "CoordSys"] = own > 1 && system is not null ? system(own) : "GLOBAL";
            if (pre == "Ax") row["AxCoordDir"] = Way(v.One);
            else (row["CoordDir1"], row["CoordDir2"]) = (Way(v.One), Way(v.Two));
            (row[pre + "VecJt1"], row[pre + "VecJt2"]) = v.Choice == 2 ? (Joint(v.FirstJoint), Joint(v.SecondJoint)) : ("None", "None");
            for (var k = 0; k < 3; k++) row[pre + "Vec" + "XYZ"[k]] = N(v.Xyz[k]);
        }
        if (at.Axis is { } axis) Put("Ax", ReadVector(record.Items[axis]), record.Items[axis].Items![1].Number);
        Put("Pl", ReadVector(record.Items[at.InPlane]), record.Items[at.InPlane].Items![1].Number);
        return row;
    }

    /// <summary>A row of advanced axes with only the fields its choices use, so that SAP2000's own export (every field), the Engine's row
    /// and the file's read the same.</summary>
    internal static Dictionary<string, string> PlainAxesRow(string kind, Dictionary<string, string> r)
    {
        var d = DefaultAxes(kind);
        string V(string k, string fallback) => r.TryGetValue(k, out var v) && v.Trim().Length > 0 ? v.Trim() : fallback;
        static string Num(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? N(x) : s;
        static string Way(string s) => s.TrimStart('+').ToUpperInvariant();
        var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [kind] = V(kind, ""), ["LocalPlane"] = V("LocalPlane", d.Plane.ToString(CultureInfo.InvariantCulture)) };
        foreach (var pre in kind is "Link" or "Solid" ? new[] { "Ax", "Pl" } : ["Pl"])
        {
            var option = V(pre + "Option1", AxisChoices[0]);
            row[pre + "Option1"] = AxisChoices.FirstOrDefault(c => c.Equals(option, StringComparison.OrdinalIgnoreCase)) ?? option;
            if (V(pre + "CoordSys", "GLOBAL") is var s && !s.Equals("GLOBAL", StringComparison.OrdinalIgnoreCase)) row[pre + "CoordSys"] = s;
            if (row[pre + "Option1"] == AxisChoices[1]) foreach (var k in new[] { "VecJt1", "VecJt2" }) row[pre + k] = V(pre + k, "None") is "0" ? "None" : V(pre + k, "None");
            else if (row[pre + "Option1"] == AxisChoices[2]) foreach (var k in new[] { "VecX", "VecY", "VecZ" }) row[pre + k] = Num(V(pre + k, "0"));
            else if (pre == "Ax") row["AxCoordDir"] = Way(V("AxCoordDir", "Z"));
            else (row["CoordDir1"], row["CoordDir2"]) = (Way(V("CoordDir1", kind == "Solid" ? "X" : "Z")), Way(V("CoordDir2", kind is "Area" or "Solid" ? "Y" : "X")));
        }
        return row;
    }

    /// <summary>The direction a vector gives at an object: its first direction, or the second when the first is along the axis already fixed.</summary>
    double[]? DirectionOf(AxisVector v, double[] centre, double[]? along)
    {
        bool Usable(double[] d) => LengthOf(d) > 0 && (along is null || LengthOf(CrossOf(Unit(d), along)) >= 1e-3);
        double[] At(long place) => place == 0 ? centre : Item(List("Points"), (int)place, "joint").Items is { } p ? [p[JX].Double, p[JY].Double, p[JZ].Double] : centre;
        if (v.Choice == 1) return new[] { v.One, v.Two }.Where(w => w != 0).Select(UnitOf).FirstOrDefault(Usable);
        if (v.Choice == 3) return Usable(v.Xyz) ? v.Xyz : null;
        var (a, b) = (At(v.FirstJoint), At(v.SecondJoint));
        double[] d = [b[0] - a[0], b[1] - a[1], b[2] - a[2]];
        return Usable(d) ? d : null;
    }

    /// <summary>An object's axes by rows X, Y, Z and columns axis 1, 2, 3: for a frame or link axis 1 is <paramref name="fixedAxis"/> and its plane 12 or 13
    /// holds the vector; for an area axis 3 is, and its plane 31 or 32 does. Then the angle turns the other two.</summary>
    double[] AxesFrom(string kind, string name, AdvancedAxes axes, double[] fixedAxis, double[] centre, double degrees)
    {
        var f = Unit(fixedAxis);
        var r = DirectionOf(axes.InPlane, centre, f) ?? DirectionOf(DefaultAxes(kind).InPlane, centre, f) ?? throw Refused($"{kind.ToLowerInvariant()} {name}'s advanced axes, whose vector is along its own axis");
        double[] a1, a2, a3;
        if (kind == "Area")
        {
            a3 = f;
            if (axes.Plane == 31) { a2 = Unit(CrossOf(a3, r)); a1 = Unit(CrossOf(a2, a3)); }
            else { a1 = Unit(CrossOf(r, a3)); a2 = Unit(CrossOf(a3, a1)); }
        }
        else
        {
            a1 = f;
            if (axes.Plane == 13) { a2 = Unit(CrossOf(r, a1)); a3 = Unit(CrossOf(a1, a2)); }
            else { a3 = Unit(CrossOf(a1, r)); a2 = Unit(CrossOf(a3, a1)); }
        }
        if (degrees != 0)
        {
            double c = Math.Cos(degrees * Math.PI / 180), s = Math.Sin(degrees * Math.PI / 180);
            var (p, q) = kind == "Area" ? (a1, a2) : (a2, a3);
            var (p2, q2) = (new double[3], new double[3]);
            for (var k = 0; k < 3; k++) (p2[k], q2[k]) = (c * p[k] + s * q[k], c * q[k] - s * p[k]);
            if (kind == "Area") (a1, a2) = (p2, q2); else (a2, a3) = (p2, q2);
        }
        return [a1[0], a2[0], a3[0], a1[1], a2[1], a3[1], a1[2], a2[2], a3[2]];
    }

    /// <summary>The axes a record with an angle or advanced axes has with its joints at the places given.</summary>
    double[] AxesAtPlaces(string kind, Value record, IReadOnlyList<double[]> joints)
    {
        if (kind == "Solid") return SolidAxesAt(record, joints);
        var at = AxesAt(kind);
        var f = record.Items!;
        var bytes = f[at.Angle].Bytes is { Length: 9 } nine ? nine : throw NoTemplate($"a {kind.ToLowerInvariant()}'s local axes");
        var own = bytes.Length > 8 && bytes[8] != 0
            ? new AdvancedAxes((int)f[at.Plane].Number, ReadVector(f[at.InPlane]), at.Axis is { } ax ? ReadVector(f[ax]) : null)
            : DefaultAxes(kind);
        double[] centre = [joints.Average(p => p[0]), joints.Average(p => p[1]), joints.Average(p => p[2])];
        double[] axis;
        if (kind == "Area")
        {
            var shape = AreaGeometry([.. joints]) ?? throw NoTemplate($"area {f[AName].Text}'s corners");
            // A level area's own shape gives no axes: its axis 3 is up or down as its corners run.
            axis = shape.Axes is { Length: 9 } m ? [m[2], m[5], m[8]]
                : CrossOf([joints[1][0] - joints[0][0], joints[1][1] - joints[0][1], joints[1][2] - joints[0][2]], [joints[2][0] - joints[0][0], joints[2][1] - joints[0][1], joints[2][2] - joints[0][2]]);
        }
        else
        {
            var (i, j) = (joints[0], joints[^1]);
            axis = [j[0] - i[0], j[1] - i[1], j[2] - i[2]];
            if (LengthOf(axis) == 0) axis = DirectionOf(own.Axis ?? DefaultAxes("Link").Axis!, centre, null) ?? [0, 0, 1]; // a one-joint link
        }
        return AxesFrom(kind, f[0].Text, own, axis, centre, BinaryPrimitives.ReadDoubleLittleEndian(bytes));
    }

    /// <summary>Where an object's joints are now.</summary>
    IReadOnlyList<double[]> PlacesOf(string kind, Value record)
    {
        var points = List("Points");
        var f = record.Items!;
        var joints = kind == "Frame" ? [f[FJointI].Number, f[FJointJ].Number] : (kind == "Area" ? f[AJoints] : f[2]).Items!.Select(j => j.Number).Where(j => j > 0).ToList();
        return [.. joints.Select(j => Item(points, (int)j, "joint").Items!).Select(p => new[] { p[JX].Double, p[JY].Double, p[JZ].Double })];
    }

    /// <summary>Gives a frame, area or link its local axis angle and its advanced axes (a "Local Axes Assignments 2 - Advanced" row, null for none), and works its
    /// axes tables out again.</summary>
    public void SetLocalAxes(string kind, string name, double degrees, IReadOnlyDictionary<string, string>? advanced)
    {
        Unlocked();
        var record = kind switch
        {
            "Frame" => Find(List("Frames"), FName, name, "frame", "S_LINEOBJECTS", 4),
            "Area" => Find(List("Areas"), AName, name, "area", "S_AREAOBJECTS", 8),
            _ => Find(List("Links"), 0, name, "link", "S_NLLINKOBJECTS", 3),
        };
        var (at, f) = (AxesAt(kind), record.Items!);
        if (f[at.Angle] is not { Kind: Kind.Raw, Bytes.Length: 9 }) throw NoTemplate($"a {kind.ToLowerInvariant()}'s local axes");
        var axes = advanced is null ? DefaultAxes(kind) : AxesOfRow(kind, name, advanced);
        var b = new byte[9];
        BinaryPrimitives.WriteDoubleLittleEndian(b, degrees);
        b[8] = (byte)(advanced is null ? 0 : 1);
        f[at.Angle].Bytes = b;
        f[at.Plane].Number = axes.Plane;
        PutVector(f[at.InPlane], axes.InPlane);
        if (at.Axis is { } axis && axes.Axis is { } first) PutVector(f[axis], first);
        var m = AxesAtPlaces(kind, record, PlacesOf(kind, record));
        SetAxes(f[at.Axes], m);
        SetAxes(f[at.Axes2], m);
        // All are as SAP2000 saved them: directions, a user's vector and an angle alone (C2c to C2e, 2026-12-23), a frame's or an area's plane by two joints (AX1),
        // a link's axis and plane by two joints and by one with the link's own centre (T06, 2026-12-31).
    }
}
