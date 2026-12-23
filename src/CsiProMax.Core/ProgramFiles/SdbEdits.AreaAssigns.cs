using static CsiProMax.ProgramFiles.RecordLayouts;
using System.Buffers.Binary;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Assign > Area's small kinds written into the .SDB as SAP2000 26.3 saved them on P01, each by its own table (Q1h to Q1o,
/// 2026-12-23; the every-command run had them all refused):
/// <list type="bullet">
/// <item>Q1h added mass, Q1i material temperature and Q1m2 automatic mesh: a record each in lists of their own, naming the area by place.</item>
/// <item>Q1n edge constraint, Q1k thickness and Q1j joint offset overwrites: in the area's own record.</item>
/// <item>Q1o rebar ratio for creep: a record inside the area's, which an area without one has not got.</item>
/// </list>
/// Not proven, no save shows them: overwrites by joint pattern, and a mesh by points on edges, cookie cut or general divide
/// (their places follow the record's own shape and the API's order).
/// </summary>
public sealed partial class SdbEdits
{
    public const string AreaMassTable = "AREA ADDED MASS ASSIGNMENTS", AreaTemperatureTable = "AREA MATERIAL TEMPERATURES", AreaMeshTable = "AREA AUTO MESH ASSIGNMENTS",
        AreaEdgeTable = "AREA EDGE CONSTRAINT ASSIGNMENTS", AreaCreepTable = "AREA REBAR RATIO FOR CREEP ANALYSIS ASSIGNMENTS",
        AreaThickTable = "AREA OVERWRITES - THICKNESS", AreaOffsetTable = "AREA OVERWRITES - JOINT OFFSETS";

    public static readonly (string Table, string What)[] AreaAssignTables =
    [
        (AreaMassTable, "added mass"), (AreaTemperatureTable, "material temperature"), (AreaThickTable, "thickness overwrites"), (AreaOffsetTable, "joint offset overwrites"),
        (AreaMeshTable, "automatic mesh"), (AreaEdgeTable, "edge constraint"), (AreaCreepTable, "rebar ratio for creep"),
    ];

    // The frame's two of the same kinds (Q3e, Q3f, 2026-12-23): the same list of material temperatures, and a creep record of its own.
    public const string FrameTemperatureTable = "FRAME MATERIAL TEMPERATURES", FrameCreepTable = "FRAME REBAR RATIO FOR CREEP ANALYSIS ASSIGNMENTS";
    public static readonly (string Table, string What)[] FrameAssignTables = [(FrameTemperatureTable, "material temperature"), (FrameCreepTable, "rebar ratio for creep")];

    /// <summary>MeshType's words as SAP2000's field list gives them, in the API's order from 1.</summary>
    public static readonly string[] MeshTypes = ["Number of Elements", "Maximum Size", "Points On Edges", "Cookie Cut Lines", "Cookie Cut Points", "General"];

    /// <summary>The kind a frame and an area have in the material temperatures' list (Q3e, Q1i).</summary>
    public const long TemperatureFrame = 2, TemperatureArea = 3;

    /// <summary>The lists whose records name an area by place in a field Area.</summary>
    static readonly string[] AreaLists = ["AreaUniformLoads", "AreaPressureLoads", "AreaModifiers", "AreaMasses", "AreaMeshes"];

    // S_AREAOBJECTS: how the thickness and the joint offsets are overwritten, each with its joint pattern (4) and factor (8), then the corners' values.
    const int AEdgeThick = 22, AThick = 23, AOffsetHow = 24, AOffsets = 25;

    /// <summary>Gives an area what its rows of one of <see cref="AreaAssignTables"/> say; no rows takes it off.</summary>
    public void SetAreaAssign(string table, string area, IReadOnlyList<Dictionary<string, string>> rows)
    {
        Unlocked();
        var place = AreaPlace(area);
        var a = List("Areas")[place - 1];
        var r = rows.Count > 0 ? rows[0] : null;
        string S(string key) => r is not null && r.TryGetValue(key, out var v) ? v.Trim() : "";
        double D(string key, double otherwise = 0) => S(key).Length > 0 ? Parsed(S(key)) : otherwise;
        bool Yes(string key) => S(key).Equals("Yes", StringComparison.OrdinalIgnoreCase);
        switch (table)
        {
            case AreaMassTable:
                PutOne("AreaMasses", x => x.Field("Area")!.Number == place, D("MassPerArea") != 0 ? Mass() : null);
                break;
            case AreaTemperatureTable:
                SetMaterialTemperature($"area {area}", TemperatureArea, place, r is null ? null : D("Temp"), S("JtPattern"));
                break;
            case AreaMeshTable:
                PutOne("AreaMeshes", x => x.Field("Area")!.Number == place, S("MeshType") is "" or "None" ? null : Mesh());
                break;
            case AreaEdgeTable:
                SetInt(a.Items![AEdgeThick], 0, Yes("Constrained") ? -1 : 0);
                break;
            case AreaThickTable: Overwrite("Thick", AEdgeThick, 4, AThick); break;
            case AreaOffsetTable: Overwrite("Offset", AOffsetHow, 0, AOffsets); break;
            case AreaCreepTable:
                var ratio = D("UserRatio");
                if (r is not null && ratio is <= 0 or >= 1) throw Refused($"a rebar ratio of {N(ratio)}");
                if (r is null) { SetCreepRatio(a, null); break; }
                var ratios = Blank("ShellRebarRatio", 1);
                SetBytes(ratios.Items![0], 0, [1, 0, 0, 0, 0, 1]);
                SetDoubles(ratios.Items[1], [ratio, 0, 0, 0, 0]);
                SetDoubles(ratios.Items[2], [0.0025, 0, 0, 0, 0]);
                SetCreepRatio(a, ratios);
                break;
            default: throw Refused(table);
        }

        Value Mass()
        {
            var v = Blank("TYSMass", 1);
            v.Items![0].Number = 1;
            v.Field("Area")!.Number = place;
            SetDouble(v.Field("MassPerArea")!, D("MassPerArea"));
            return v;
        }
        Value Mesh()
        {
            var type = Array.FindIndex(MeshTypes, t => t.Equals(S("MeshType"), StringComparison.OrdinalIgnoreCase)) + 1;
            if (type == 0) throw Refused($"area {area}'s automatic mesh of type {S("MeshType")}");
            if (type > 2) NotProven($"area {area}'s automatic mesh by {S("MeshType")}");
            var v = Blank("TYShMesh", 1);
            v.Items![0].Number = 1;
            v.Field("Area")!.Number = place;
            v.Field("Type")!.Number = type;
            v.Field("Number1")!.Number = (long)D("Number1", 2);
            v.Field("Number2")!.Number = (long)D("Number2", 2);
            // What a type does not use keeps SAP2000's own: 4 ft for the sizes, 1 ft for the submesh, both kinds of points, group ALL.
            var (size, sub) = (48 * Inch(), 12 * Inch());
            SetDouble(v.Field("Max1")!, D("Max1", size));
            SetDouble(v.Field("Max2")!, D("Max2", size));
            v.Field("PtsFromLine")!.Number = S("PtsFromLine").Length == 0 || Yes("PtsFromLine") ? 1 : 0;
            v.Field("PtsFromPt")!.Number = S("PtsFromPt").Length == 0 || Yes("PtsFromPt") ? 1 : 0;
            SetDouble(v.Field("RotAngle")!, D("RotAngle"));
            SetDouble(v.Field("GenMaxSize")!, D("GenMaxSize", size));
            var group = S("MeshGroup") is { Length: > 0 } g ? List("Groups").FindIndex(x => x.Field("Name")?.Text is { } name && name.Equals(g, StringComparison.OrdinalIgnoreCase)) + 1 : 1;
            if (group == 0) throw new InvalidDataException($"The model has no group {S("MeshGroup")}.");
            v.Field("MeshGroup")!.Number = group;
            v.Field("SubMesh")!.Number = Yes("SubMesh") ? 1 : 0;
            SetDouble(v.Field("SubMeshSize")!, D("SubMeshSize", sub));
            foreach (var k in new[] { "LocalEdge", "LocalFace", "SuppEdge", "SuppFace" }) v.Field(k)!.Number = Yes(k) ? 1 : 0;
            return v;
        }
        void Overwrite(string field, int how, int at, int values)
        {
            var word = S(field + "Over");
            var block = a.Items![how];
            var corners = (int)a.Items[ANumJoints].Number;
            var numbers = new double[corners];
            var (kind, by, factor) = (0, 0L, 0.0);
            if (word.Equals("Object", StringComparison.OrdinalIgnoreCase))
            {
                kind = 2;
                // Four corners a row.
                for (var k = 0; k < corners; k++)
                    if (k / 4 < rows.Count && rows[k / 4].TryGetValue(field + (k % 4 + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), out var v) && v.Length > 0) numbers[k] = Parsed(v);
            }
            else if (word.Equals("Pattern", StringComparison.OrdinalIgnoreCase))
            {
                (kind, by, factor) = (1, JointPatternPlace(S(field + "Pat")), D(field + "PatSF"));
                if (by == 0) throw new ArgumentException($"area {area}: {field}Over Pattern needs a joint pattern.");
                NotProven($"area {area}'s {(field == "Thick" ? "thickness" : "joint offsets")} by joint pattern {S(field + "Pat")}");
            }
            else if (word is not ("" or "None")) throw Refused($"area {area}: {field}Over {word}");
            SetInt(block, at, kind);
            SetInt(block, at + 4, (int)by);
            var f = new byte[8];
            BinaryPrimitives.WriteDoubleLittleEndian(f, factor);
            SetBytes(block, at + 8, f);
            SetDoubles(a.Items[values], numbers);
        }
    }

    /// <summary>Gives a frame what its row of one of <see cref="FrameAssignTables"/> says; no row takes it off.</summary>
    public void SetFrameAssign(string table, string frame, Dictionary<string, string>? r)
    {
        Unlocked();
        var place = FramePlace(frame);
        string S(string key) => r is not null && r.TryGetValue(key, out var v) ? v.Trim() : "";
        if (table == FrameTemperatureTable) { SetMaterialTemperature($"frame {frame}", TemperatureFrame, place, r is null ? null : S("Temp").Length > 0 ? Parsed(S("Temp")) : 0, S("JtPattern")); return; }
        var record = List("Frames")[place - 1];
        // From design is a frame with no record of its own.
        if (r is null || S("IsUser").Equals("No", StringComparison.OrdinalIgnoreCase)) { SetCreepRatio(record, null); return; }
        var ratio = S("UserRatio").Length > 0 ? Parsed(S("UserRatio")) : 0;
        if (ratio is <= 0 or >= 1) throw Refused($"a rebar ratio of {N(ratio)}");
        var ratios = Blank("FrameRebarRatio", 1);
        SetBytes(ratios.Items![0], 0, [1, 0, 0, 0, 0, 1]);
        SetDoubles(ratios.Items[1], [ratio, 0, 0, 0, 0, 0]);
        SetCreepRatio(record, ratios);
    }

    void SetMaterialTemperature(string what, long kind, int place, double? temperature, string pattern)
    {
        Value? v = null;
        if (temperature is { } t)
        {
            v = Blank("TYELEMTEMP", 1);
            v.Items![0].Number = 1;
            v.Field("Object")!.Number = place;
            v.Field("Kind")!.Number = kind;
            SetDouble(v.Field("Temp")!, t);
            v.Field("JtPattern")!.Number = JointPatternPlace(pattern);
        }
        PutOne("MaterialTemperatures", x => x.Field("Object")!.Number == place && x.Field("Kind")!.Number == kind, v);
    }

    long JointPatternPlace(string name)
    {
        if (name is "" or "None") return 0;
        var at = List("JointPatterns").FindIndex(x => x.Field("Name")?.Text is { } n && n.Equals(name, StringComparison.OrdinalIgnoreCase)) + 1;
        return at > 0 ? at : throw new InvalidDataException($"The model has no joint pattern {name}.");
    }

    /// <summary>One record an object: a changed one stays in its place, a new one goes to the end, none takes it off.</summary>
    void PutOne(string listName, Func<Value, bool> its, Value? put)
    {
        if (put is null && root.Field(listName)?.Items is null) return;
        var list = List(listName, create: true);
        var at = list.FindIndex(x => its(x));
        if (at >= 0 && put is not null) { list[at] = put; return; }
        if (at >= 0) list.RemoveAt(at);
        if (put is not null) list.Add(put);
        Recounted(root.Field(listName)!);
    }

    static void SetInt(Value raw, int at, int value)
    {
        var b = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(b, value);
        SetBytes(raw, at, b);
    }

    static double Parsed(string text) => double.Parse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The rebar ratio record of an area or a frame, or none.</summary>
    static void SetCreepRatio(Value area, Value? ratio)
    {
        var at = area.Items!.FindIndex(x => x.Name == "RebarRatio");
        if (at < 0) throw NoTemplate("a rebar ratio for creep");
        area.Items[at] = new Value { Kind = Kind.Record, Name = "RebarRatio", Class = ratio?.Class, Format = ratio?.Format ?? 0, Items = ratio?.Items };
    }

    /// <summary>An inch in the model's length unit, by SAP2000's own numbers for its units.</summary>
    double Inch() => root.Field("StartUp")?.Items?[0].Number switch
    {
        1 or 3 => 1, 2 or 4 => 1 / 12.0, 5 or 7 or 9 or 11 => 25.4, 6 or 8 or 10 or 12 => 0.0254, 13 or 14 or 15 or 16 => 2.54,
        _ => throw Refused("an automatic mesh in a model whose units are not known"),
    };

    void Recounted(Value list)
    {
        if (list.Items is { Count: 0 }) { list.Items = null; list.Rows = list.Columns = 0; } else Count(list);
    }

    /// <summary>A new area copied from another has none of its assigns.</summary>
    static void WithoutAreaAssigns(Value area)
    {
        var f = area.Items!;
        foreach (var at in new[] { AEdgeThick, AOffsetHow }) f[at].Bytes = new byte[f[at].Bytes.Length];
        foreach (var at in new[] { AThick, AOffsets }) if (f[at].Items is { } old) SetDoubles(f[at], new double[(int)f[ANumJoints].Number]);
        if (area.Field("RebarRatio")?.Items is not null) SetCreepRatio(area, null);
    }

    /// <summary>After an area is removed: its records go from the lists that name areas by place, and later areas' places move down one.</summary>
    void AreaGone(long place)
    {
        foreach (var name in AreaLists) Drop(name, "Area", _ => true);
        TemperatureGone(TemperatureArea, place);
        void Drop(string name, string field, Func<Value, bool> of) => DropOf(name, field, place, of);
    }

    void TemperatureGone(long kind, long place) => DropOf("MaterialTemperatures", "Object", place, x => x.Field("Kind")!.Number == kind);

    void DropOf(string name, string field, long place, Func<Value, bool> of)
    {
        if (root.Field(name) is not { Items: { Count: > 0 } items } list) return;
        items.RemoveAll(x => of(x) && x.Field(field)?.Number == place);
        foreach (var x in items) if (of(x) && x.Field(field) is { } at && at.Number > place) at.Number--;
        Recounted(list);
    }

    /// <summary>What an area has of its own beside its record (loads, modifiers, mass, mesh, temperature) and in it (overwrites, edge
    /// constraint, rebar ratio), to be put back on it under another place, as when it is reversed.</summary>
    Action<Value, long> AreaKept(Value area, long place)
    {
        var lists = AreaLists.Select(n => (Name: n, Field: "Area", Its: (root.Field(n)?.Items ?? []).Where(x => x.Field("Area")?.Number == place).Select(Clone).ToList()))
            .Append((Name: "MaterialTemperatures", Field: "Object", Its: (root.Field("MaterialTemperatures")?.Items ?? []).Where(x => x.Field("Object")!.Number == place && x.Field("Kind")!.Number == TemperatureArea).Select(Clone).ToList())).ToList();
        var own = new[] { AEdgeThick, AThick, AOffsetHow, AOffsets, area.Items!.FindIndex(x => x.Name == "RebarRatio") }.Where(at => at >= 0).Select(at => (at, Clone(area.Items[at]))).ToList();
        return (put, to) =>
        {
            foreach (var (at, v) in own) put.Items![at] = v;
            foreach (var (name, field, its) in lists.Where(l => l.Its.Count > 0))
            {
                var list = List(name, create: true);
                foreach (var x in its) { x.Field(field)!.Number = to; list.Add(x); }
                Recounted(root.Field(name)!);
            }
        };
    }
}
