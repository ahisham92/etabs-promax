using System.Buffers.Binary;
using System.Globalization;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Assign > Solid > Local Axes, Material Temperatures and Automatic Solid Mesh, and Assign > Frame > P-Delta Force, Auto Wave Loading Parameters and
/// Open Structure Wind Parameters: refused at the save until SAP2000 26.3's own files of 2027-01-02 showed each (SR01 to SR10, pc-captures/sap-refused-054).
/// </summary>
public sealed partial class SdbEdits
{
    public const string SolidAxesTable = "SOLID LOCAL AXES ASSIGNMENTS 1 - TYPICAL", SolidAxes2Table = "SOLID LOCAL AXES ASSIGNMENTS 2 - ADVANCED",
        SolidTemperatureTable = "SOLID MATERIAL TEMPERATURES", SolidMeshTable = "SOLID AUTO MESH ASSIGNMENTS",
        FramePDeltaTable = "FRAME P-DELTA FORCE ASSIGNMENTS", FrameWaveTable = "OVERWRITES - AUTO WAVE LOADS - FRAME", FrameWindTable = "OVERWRITES - AUTO WIND LOADS - FRAME";

    public static readonly (string Table, string What)[] SolidAssignTables = [(SolidTemperatureTable, "material temperature"), (SolidMeshTable, "automatic mesh")];

    /// <summary>The frame tables whose rows are records of lists of their own.</summary>
    internal static readonly string[] FrameRowTables = [FramePDeltaTable, FrameWaveTable, FrameWindTable];

    /// <summary>A P-delta force's directions by their number from 0 (SR07).</summary>
    public static readonly string[] PDeltaDirections = ["Local 1", "X Proj", "Y Proj", "Z Proj"];

    /// <summary>The fields of a wave or wind row in the record's order: whether it is a Yes or No, and the value SAP2000 gives a number left out.</summary>
    internal static (string Field, bool Word, string Otherwise)[] OverwriteFields(string table) => table == FrameWaveTable
        ? [("LoadByWave", true, ""), ("LoadDisc", false, "-1"), ("MarineGrow", false, "-1"), ("DimForce2", false, "-1"), ("DimForce3", false, "-1"), ("DragCoeff", false, "-1"), ("InerCoeff", false, "-1"),
            ("Flooded", true, ""), ("LoadByWind", true, ""), ("ShapeCoeff", false, "-1"), ("IceThick", false, "-1"), ("ShieldFact", false, "-1")]
        : [("LoadByWind", true, ""), ("IceThick", false, "0"), ("Cf", false, "-1")];

    /// <summary>Whether an object's axes are advanced: the byte after its angle, or a solid's whole number after its three.</summary>
    internal static bool IsAdvanced(string kind, Value record) => record.Items![AxesAt(kind).Angle].Bytes is var b && (kind == "Solid" ? b.Length == 28 && BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(24)) != 0 : b.Length == 9 && b[8] != 0);

    // S_SOLIDOBJECTS: the block after the joints' lists, with the automatic mesh at its end.
    const int SBlock = 17, SBlockLength = 356, SMeshType = 314, SMeshNumber = 318, SMeshSize = 330, SMeshEdge = 354, SMeshFace = 355;

    /// <summary>The row SAP2000's "Solid Auto Mesh Assignments" has for a solid, null when it is not meshed.</summary>
    internal static Dictionary<string, string>? SolidMeshRow(Value solid)
    {
        if (solid.Items![SBlock].Bytes is not { Length: SBlockLength } b) return null;
        var type = BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(SMeshType));
        if (type is not (1 or 2)) return null;
        var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Solid"] = solid.Items[0].Text, ["AutoMesh"] = "Yes", ["MeshType"] = MeshTypes[type - 1] };
        for (var k = 0; k < 3; k++)
            if (type == 1) row["Number" + (k + 1).ToString(CultureInfo.InvariantCulture)] = BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(SMeshNumber + 4 * k)).ToString(CultureInfo.InvariantCulture);
            else row["Max" + (k + 1).ToString(CultureInfo.InvariantCulture)] = N(BinaryPrimitives.ReadDoubleLittleEndian(b.AsSpan(SMeshSize + 8 * k)));
        row["AddSupport"] = b[SMeshEdge] != 0 ? "Yes" : "No";
        row["AddSuppSurf"] = b[SMeshFace] != 0 ? "Yes" : "No";
        return row;
    }

    /// <summary>Gives a solid what its row of one of <see cref="SolidAssignTables"/> says; no row takes it off.</summary>
    public void SetSolidAssign(string table, string solid, IReadOnlyDictionary<string, string>? r)
    {
        Unlocked();
        var solids = List("Solids");
        var record = Find(solids, 0, solid, "solid", "S_SOLIDOBJECTS", 3);
        string S(string key) => r is not null && r.TryGetValue(key, out var v) ? v.Trim() : "";
        if (table == SolidTemperatureTable)
        {
            SetMaterialTemperature($"solid {solid}", TemperatureSolid, solids.IndexOf(record) + 1, r is null ? null : S("Temp").Length > 0 ? Parsed(S("Temp")) : 0, S("JtPattern"));
            return;
        }
        if (table != SolidMeshTable) throw Refused(table);
        var block = record.Items![SBlock];
        if (block.Bytes.Length != SBlockLength) throw NoTemplate("a solid's automatic mesh");
        // None is all 0 with both ticks on, as in a solid never given one.
        var b = new byte[SBlockLength - SMeshType];
        b[SMeshEdge - SMeshType] = b[SMeshFace - SMeshType] = 1;
        if (r is not null)
        {
            var type = Array.FindIndex(MeshTypes, 0, 2, t => t.Equals(S("MeshType"), StringComparison.OrdinalIgnoreCase)) + 1;
            if (type == 0) throw Refused($"solid {solid}'s automatic mesh of type {S("MeshType")}");
            BinaryPrimitives.WriteInt32LittleEndian(b, type);
            for (var k = 0; k < 3; k++)
            {
                var given = S((type == 1 ? "Number" : "Max") + (k + 1).ToString(CultureInfo.InvariantCulture));
                var value = given.Length == 0 ? 0 : Parsed(given);
                if (!(value > 0)) throw Refused($"solid {solid}'s automatic mesh without a {(type == 1 ? "number" : "size")} along each of its three edges");
                if (type == 1) BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(SMeshNumber - SMeshType + 4 * k), (int)value);
                else BinaryPrimitives.WriteDoubleLittleEndian(b.AsSpan(SMeshSize - SMeshType + 8 * k), value);
            }
            foreach (var (key, at) in new[] { ("AddSupport", SMeshEdge), ("AddSuppSurf", SMeshFace) }) b[at - SMeshType] = (byte)(S(key).Equals("No", StringComparison.OrdinalIgnoreCase) ? 0 : 1);
        }
        SetBytes(block, SMeshType, b);
    }

    /// <summary>Gives a solid its three angles and its advanced axes (null for none), and works its two axes tables out again.</summary>
    public void SetSolidAxes(string solid, IReadOnlyList<double> angles, IReadOnlyDictionary<string, string>? advanced)
    {
        Unlocked();
        var record = Find(List("Solids"), 0, solid, "solid", "S_SOLIDOBJECTS", 3);
        var (at, f) = (AxesAt("Solid"), record.Items!);
        if (f[at.Angle].Bytes.Length != 28) throw NoTemplate("a solid's local axes");
        var axes = advanced is null ? DefaultAxes("Solid") : AxesOfRow("Solid", solid, advanced);
        var b = new byte[28];
        for (var k = 0; k < 3; k++) BinaryPrimitives.WriteDoubleLittleEndian(b.AsSpan(8 * k), angles[k]);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(24), advanced is null ? 0 : -1);
        f[at.Angle].Bytes = b;
        f[at.Plane].Number = axes.Plane;
        PutVector(f[at.InPlane], axes.InPlane);
        PutVector(f[at.Axis!.Value], axes.Axis!);
        var m = SolidAxesAt(record, PlacesOf("Solid", record));
        SetAxes(f[at.Axes], m);
        SetAxes(f[at.Axes2], m);
    }

    /// <summary>A solid's axes by rows X, Y, Z and columns axis 1, 2, 3. The plane's first number is the axis the first vector gives, its second the one the
    /// plane's vector is nearest to; then the angles turn them about axis 3, the new axis 2 and the new axis 1 (SR01, SR02).</summary>
    double[] SolidAxesAt(Value record, IReadOnlyList<double[]> joints)
    {
        var (at, f) = (AxesAt("Solid"), record.Items!);
        if (f[at.Angle].Bytes is not { Length: 28 } bytes) throw NoTemplate("a solid's local axes");
        var own = IsAdvanced("Solid", record) ? new AdvancedAxes((int)f[at.Plane].Number, ReadVector(f[at.InPlane]), ReadVector(f[at.Axis!.Value])) : DefaultAxes("Solid");
        double[] centre = [joints.Average(p => p[0]), joints.Average(p => p[1]), joints.Average(p => p[2])];
        var (first, second) = (own.Plane / 10 - 1, own.Plane % 10 - 1);
        if (first is < 0 or > 2 || second is < 0 or > 2 || first == second) throw Refused($"solid {f[0].Text}'s advanced axes by local plane {own.Plane.ToString(CultureInfo.InvariantCulture)}");
        var fallback = DefaultAxes("Solid");
        var axis = Unit(DirectionOf(own.Axis!, centre, null) ?? DirectionOf(fallback.Axis!, centre, null)!);
        var along = DirectionOf(own.InPlane, centre, axis) ?? DirectionOf(fallback.InPlane, centre, axis)!;
        var v = new double[3][];
        v[first] = axis;
        var third = 3 - first - second;
        var right = second == (first + 1) % 3; // axis, second, third run as 1, 2, 3 do
        v[third] = Unit(right ? CrossOf(axis, along) : CrossOf(along, axis));
        v[second] = Unit(right ? CrossOf(v[third], axis) : CrossOf(axis, v[third]));
        void Turn(int p, int q, double degrees)
        {
            if (degrees == 0) return;
            double c = Math.Cos(degrees * Math.PI / 180), s = Math.Sin(degrees * Math.PI / 180);
            var (a, b) = (v[p], v[q]);
            v[p] = [.. a.Zip(b, (x, y) => c * x + s * y)];
            v[q] = [.. a.Zip(b, (x, y) => c * y - s * x)];
        }
        Turn(0, 1, BinaryPrimitives.ReadDoubleLittleEndian(bytes));
        Turn(2, 0, BinaryPrimitives.ReadDoubleLittleEndian(bytes.AsSpan(8)));
        Turn(1, 2, BinaryPrimitives.ReadDoubleLittleEndian(bytes.AsSpan(16)));
        return [v[0][0], v[1][0], v[2][0], v[0][1], v[1][1], v[2][1], v[0][2], v[1][2], v[2][2]];
    }

    /// <summary>A frame's rows of one of <see cref="FrameRowTables"/>, all of them: its own are taken out and these go to the end of the list.</summary>
    public void SetFrameRows(string table, string frame, IReadOnlyList<Dictionary<string, string>> rows)
    {
        Unlocked();
        var place = FramePlace(frame);
        var (list, record) = table switch { FramePDeltaTable => ("FramePDeltaForces", "TYPDFORCE"), FrameWaveTable => ("FrameWaveOverwrites", "S_WaveOverwrite"), FrameWindTable => ("FrameWindOverwrites", "S_WindOverwrite"), _ => throw Refused(table) };
        if (root.Field(list) is null) throw NoTemplate(table);
        if (rows.Count == 0 && root.Field(list)!.Items is null) return;
        var items = List(list, create: true);
        // A frame that had one keeps its place, as SAP2000's lists do.
        var at = items.FindIndex(x => x.Field("Frame")!.Number == place);
        items.RemoveAll(x => x.Field("Frame")!.Number == place);
        if (at < 0) at = items.Count;
        foreach (var r in rows)
        {
            string S(string key) => r.TryGetValue(key, out var v) ? v.Trim() : "";
            var v = Blank(record, 1);
            v.Items![0].Number = 1;
            v.Field("Frame")!.Number = place;
            if (table == FramePDeltaTable)
            {
                v.Field("CoordSystem")!.Number = LoadSystem(4, S("CoordSys").Length > 0 ? S("CoordSys") : "GLOBAL");
                v.Field("Direction")!.Number = Math.Max(0, Array.FindIndex(PDeltaDirections, w => w.Equals(S("Direction"), StringComparison.OrdinalIgnoreCase)));
                SetDouble(v.Field("Force")!, S("Force").Length > 0 ? Parsed(S("Force")) : 0);
            }
            else
                foreach (var (field, word, otherwise) in OverwriteFields(table))
                    if (word) v.Field(field)!.Number = S(field).Equals("Yes", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
                    else SetDouble(v.Field(field)!, Parsed(S(field).Length > 0 ? S(field) : otherwise));
            items.Insert(at++, v);
        }
        Recounted(root.Field(list)!);
    }
}
