using System.Globalization;
using System.IO.Compression;
using System.Text;
using CsiProMax.CsiTables;

namespace CsiProMax.Model;

/// <summary>
/// SAP2000's cables, tendons, solids and links in a model opened from a .s2k: the Modeler holds them as SAP2000's own
/// tables, kept as the file had them (<see cref="StructuralModel.Kept"/>, "sap2000|CONNECTIVITY - CABLE" and so on), so
/// they go back into the .s2k unchanged. This class finds each object and where it is (its joints from the file's
/// JOINT COORDINATES), so the Engine draws them and SAP2000's Assign > Cable, Tendon, Solid and Link/Support forms can
/// set their rows; a changed kept row goes out through the .s2k like any other (SourceTables merges it in).
/// </summary>
public static class SapOtherObjects
{
    public static readonly string[] Kinds = ["cable", "tendon", "solid", "link"];

    /// <summary>The field that names the object in its tables.</summary>
    public static string Key(string kind) => kind switch { "cable" => "Cable", "tendon" => "Tendon", "solid" => "Solid", "link" => "Link", _ => throw new ArgumentException($"There is no SAP2000 object kind '{kind}'.") };

    public static string Connectivity(string kind) => "CONNECTIVITY - " + Key(kind).ToUpperInvariant();

    /// <summary>
    /// SAP2000 26.3's assignment tables of each kind (field/table-keys/sap2000-26.3-field-names.txt): the kind, whether an
    /// object has several rows (a face or edge each), and the fields after the object's name.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, (string Kind, bool Many, string[] Fields)> Tables = new Dictionary<string, (string, bool, string[])>(StringComparer.OrdinalIgnoreCase)
    {
        ["Cable Section Assignments"] = ("cable", false, ["CableSect", "MatProp"]),
        // SAP2000's cable and tendon tables that share the frame tables' shape: Frame names the object, Cable and Tendon say which it is.
        ["Cable Property Modifiers"] = ("cable", false, ["AMod", "AS2Mod", "AS3Mod", "JMod", "I22Mod", "I33Mod", "MassMod", "WeightMod", "EAModifier", "EIModifier"]),
        ["Cable Output Station Assignments"] = ("cable", false, ["StationType", "MinNumSta", "MaxStaSpcg", "AddAtElmInt", "AddAtPtLoad"]),
        ["Cable Added Mass Assignments"] = ("cable", false, ["MassPerLen"]),
        ["Cable Material Temperatures"] = ("cable", false, ["Temp", "JtPattern"]),
        ["Tendon Section Assignments"] = ("tendon", false, ["TendonSect"]),
        ["Tendon Local Axes Assignments 1 - Typical"] = ("tendon", false, ["Angle", "AdvanceAxes"]),
        ["Tendon Tension And Compression Limits"] = ("tendon", false, ["TensLimit", "CompLimit", "Tension", "Compression"]),
        ["Tendon Material Temperatures"] = ("tendon", false, ["Temp", "JtPattern"]),
        ["Solid Property Assignments"] = ("solid", false, ["SolidProp"]),
        ["Solid Local Axes Assignments 1 - Typical"] = ("solid", false, ["AngleA", "AngleB", "AngleC", "AdvanceAxes"]),
        ["Solid Local Axes Assignments 2 - Advanced"] = ("solid", false, ["LocalPlane", "AxOption1", "AxCoordSys", "AxCoordDir", "AxVecJt1", "AxVecJt2", "PlOption1", "PlCoordSys", "CoordDir1", "CoordDir2", "PlVecJt1", "PlVecJt2", "AxVecX", "AxVecY", "AxVecZ", "PlVecX", "PlVecY", "PlVecZ"]),
        ["Solid Spring Assignments"] = ("solid", true, ["Type", "Stiffness", "SimpleType", "LinkProp", "Face", "Dir1Type", "Dir", "NormalDir", "CoordSys", "VecX", "VecY", "VecZ", "Axis2Angle"]),
        ["Solid Material Temperatures"] = ("solid", false, ["JtPattern", "Temp"]),
        ["Solid Auto Mesh Assignments"] = ("solid", false, ["AutoMesh", "MeshType", "Number1", "Number2", "Number3", "Max1", "Max2", "Max3", "AddSupport", "AddSuppSurf"]),
        ["Solid Edge Constraint Assignments"] = ("solid", true, ["Edge", "Constrained"]),
        ["Link Property Assignments"] = ("link", false, ["LinkType", "LinkJoints", "LinkProp", "LinkFDProp", "PropMod"]),
        ["Link Local Axes Assignments 1 - Typical"] = ("link", false, ["Angle", "AdvanceAxes"]),
        ["Link Local Axes Assignments 2 - Advanced"] = ("link", false, ["LocalPlane", "AxOption1", "AxCoordSys", "AxCoordDir", "AxVecJt1", "AxVecJt2", "PlOption1", "PlCoordSys", "CoordDir1", "CoordDir2", "PlVecJt1", "PlVecJt2", "AxVecX", "AxVecY", "AxVecZ", "PlVecX", "PlVecY", "PlVecZ"]),
        // SAP2000's Assign > Cable, Tendon, Solid and Link/Support Loads forms' tables (one row per load pattern, more with Add to Existing Loads).
        ["Cable Loads - Gravity"] = ("cable", true, ["LoadPat", "CoordSys", "MultiplierX", "MultiplierY", "MultiplierZ"]),
        ["Cable Loads - Distributed"] = ("cable", true, ["LoadPat", "CoordSys", "Type", "Dir", "FOverL", "MOverL"]),
        ["Cable Loads - Temperature"] = ("cable", true, ["LoadPat", "Type", "Temp", "TempGrad2", "TempGrad3", "JtPattern", "AutoBridge", "BridgeObj"]),
        ["Cable Loads - Strain"] = ("cable", true, ["LoadPat", "Component", "Strain", "Curvature", "JtPattern"]),
        ["Cable Loads - Deformation"] = ("cable", true, ["LoadPat", "IncludeU1", "IncludeU2", "IncludeU3", "IncludeR1", "IncludeR2", "IncludeR3", "U1", "U2", "U3", "R1", "R2", "R3"]),
        ["Cable Loads - Target Force"] = ("cable", true, ["LoadPat", "IncludeP", "IncludeV2", "IncludeV3", "IncludeT", "IncludeM2", "IncludeM3", "P", "V2", "V3", "T", "M2", "M3", "RelLocP", "RelLocV2", "RelLocV3", "RelLocT", "RelLocM2", "RelLocM3"]),
        ["Tendon Loads - Gravity"] = ("tendon", true, ["LoadPat", "CoordSys", "MultiplierX", "MultiplierY", "MultiplierZ"]),
        ["Tendon Loads - Tension Force Or Stress"] = ("tendon", true, ["LoadPat", "LoadType", "Force", "Stress", "JackFrom", "Curvature", "Wobble", "LossAnchor", "LossEShort", "LossCreep", "LossShrink", "LossSRelax", "AutoBridge", "BridgeObj"]),
        ["Tendon Loads - Temperature"] = ("tendon", true, ["LoadPat", "Type", "Temp", "TempGrad2", "TempGrad3", "JtPattern", "AutoBridge", "BridgeObj"]),
        ["Tendon Loads - Strain"] = ("tendon", true, ["LoadPat", "Component", "Strain", "Curvature", "JtPattern"]),
        ["Tendon Loads - Deformation"] = ("tendon", true, ["LoadPat", "IncludeU1", "IncludeU2", "IncludeU3", "IncludeR1", "IncludeR2", "IncludeR3", "U1", "U2", "U3", "R1", "R2", "R3"]),
        ["Solid Loads - Gravity"] = ("solid", true, ["LoadPat", "CoordSys", "MultiplierX", "MultiplierY", "MultiplierZ"]),
        ["Solid Loads - Surface Pressure"] = ("solid", true, ["LoadPat", "Face", "JtPattern", "Pressure"]),
        ["Solid Loads - Pore Pressure"] = ("solid", true, ["LoadPat", "JtPattern", "Pressure"]),
        ["Solid Loads - Temperature"] = ("solid", true, ["LoadPat", "JtPattern", "Temp"]),
        ["Solid Loads - Strain"] = ("solid", true, ["LoadPat", "Component", "Strain", "JtPattern"]),
        ["Link Loads - Gravity"] = ("link", true, ["LoadPat", "CoordSys", "MultiplierX", "MultiplierY", "MultiplierZ"]),
        ["Link Loads - Deformation"] = ("link", true, ["LoadPat", "IncludeU1", "IncludeU2", "IncludeU3", "IncludeR1", "IncludeR2", "IncludeR3", "U1", "U2", "U3", "R1", "R2", "R3"]),
        ["Link Loads - Target Force"] = ("link", true, ["LoadPat", "IncludeP", "IncludeV2", "IncludeV3", "IncludeT", "IncludeM2", "IncludeM3", "P", "V2", "V3", "T", "M2", "M3", "RelLocP", "RelLocV2", "RelLocV3", "RelLocT", "RelLocM2", "RelLocM3"]),
    };

    public static bool Has(string table) => Tables.ContainsKey(table);

    /// <summary>The tables of SAP2000 26.3 that name a cable or tendon in Frame (the frame tables' shape), with flags.</summary>
    private static readonly HashSet<string> ByFrame = new(StringComparer.OrdinalIgnoreCase)
    {
        "Cable Property Modifiers", "Cable Output Station Assignments", "Cable Added Mass Assignments", "Cable Material Temperatures",
        "Tendon Local Axes Assignments 1 - Typical", "Tendon Tension And Compression Limits", "Tendon Material Temperatures",
        "Cable Loads - Gravity", "Cable Loads - Temperature", "Cable Loads - Strain", "Cable Loads - Deformation", "Cable Loads - Target Force",
        "Tendon Loads - Gravity", "Tendon Loads - Temperature", "Tendon Loads - Strain", "Tendon Loads - Deformation",
    };

    /// <summary>The Frame-named tables that carry both the Cable and the Tendon Yes/No fields.</summary>
    private static bool BothFlags(string table) => table.EndsWith("Material Temperatures", StringComparison.OrdinalIgnoreCase) || table.Contains(" Loads - ", StringComparison.OrdinalIgnoreCase);

    /// <summary>A load table (Assign > ... Loads): its rows are set by load pattern (<see cref="SapObjectLoads"/>).</summary>
    public static bool IsLoad(string table) => Tables.ContainsKey(table) && table.Contains(" Loads - ", StringComparison.OrdinalIgnoreCase);

    /// <summary>The field that names the object in this table's rows.</summary>
    public static string KeyOf(string table, string kind) => ByFrame.Contains(table) ? "Frame" : Key(kind);

    /// <summary>The Yes/No fields a Frame-named row carries to say it is a cable or a tendon (SAP2000's own shape).</summary>
    private static (string, string)[] Flags(string table, string kind) => !ByFrame.Contains(table) ? []
        : BothFlags(table) ? [("Cable", kind == "cable" ? "Yes" : "No"), ("Tendon", kind == "tendon" ? "Yes" : "No")]
        : [(Key(kind), "Yes")];

    private static string KeptKey(string table) => "sap2000|" + table.ToUpperInvariant();

    /// <summary>The rows of a kept table (an empty list when the file had none).</summary>
    public static List<Dictionary<string, string>> Kept(StructuralModel m, string table) =>
        m.Kept is not null && m.Kept.TryGetValue(KeptKey(table), out var rows) ? rows : [];

    /// <summary>Each object of the kinds the file has, with its joints and where they are.</summary>
    public static List<(string Kind, string Name, List<string> Joints, List<double[]> Points)> List(StructuralModel m)
    {
        var all = new List<(string, string, List<string>, List<double[]>)>();
        if (m.Kept is null) return all;
        Dictionary<string, double[]>? at = null;
        foreach (var kind in Kinds)
        {
            var rows = Kept(m, Connectivity(kind));
            if (rows.Count == 0) continue;
            at ??= Joints(m);
            foreach (var r in rows)
            {
                var name = r.GetValueOrDefault(Key(kind)) ?? "";
                if (name.Length == 0) continue;
                var joints = JointsOf(kind, r);
                var pts = joints.Select(j => PointOf(at, j)).ToList();
                if (pts.Count == 0 || pts.Exists(p => p is null)) continue;
                all.Add((kind, name, joints, pts.Select(p => p!).ToList()));
            }
        }
        return all;
    }

    /// <summary>Where each joint named by the objects is: the file's joints, and the points of joints drawn in the Engine
    /// that the file has not got yet (<see cref="Placeholder"/>).</summary>
    private static double[]? PointOf(Dictionary<string, double[]> at, string joint) =>
        at.TryGetValue(joint, out var p) ? p : PlaceholderAt(joint);

    // ---- drawing in the Engine (SAP2000 26.3's Draw menu: Draw Frame/Cable/Tendon, Draw 1 Joint Link, Draw 2 Joint Link;
    //      solids as SolidObj.AddByCoord makes them) ------------------------------------------------------------------

    /// <summary>
    /// A joint drawn in the Engine where the file has no joint: the row names it by its point ("@x,y,z") until the .s2k
    /// is written, when <see cref="S2k.S2kWriter"/> gives it a real joint (D1, D2, ...) that frames and areas ending there
    /// share. So a drawn object joins what is at its ends, in a new model and in one opened from a .s2k.
    /// </summary>
    public static string Placeholder(double[] p) => "@" + string.Join(",", p.Take(3).Select(v => Math.Round(v, 9).ToString("R", CultureInfo.InvariantCulture)));

    public static bool IsPlaceholder(string joint) => joint.StartsWith('@');

    public static double[]? PlaceholderAt(string joint)
    {
        if (!IsPlaceholder(joint)) return null;
        var parts = joint[1..].Split(',');
        if (parts.Length != 3) return null;
        var p = new double[3];
        for (var i = 0; i < 3; i++) if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out p[i])) return null;
        return p;
    }

    /// <summary>The joints drawn in the Engine that have no joint in the file yet, in the order they were drawn.</summary>
    public static List<string> Placeholders(StructuralModel m) =>
        Kinds.SelectMany(k => Kept(m, Connectivity(k)).SelectMany(r => JointsOf(k, r))).Where(IsPlaceholder).Distinct(StringComparer.Ordinal).ToList();

    /// <summary>The file's joint at a point, if it has one there.</summary>
    public static string? FileJointAt(Dictionary<string, double[]> at, double[] p, double tolerance = 1e-6) =>
        at.Where(kv => Math.Abs(kv.Value[0] - p[0]) <= tolerance && Math.Abs(kv.Value[1] - p[1]) <= tolerance && Math.Abs(kv.Value[2] - p[2]) <= tolerance)
            .Select(kv => kv.Key).OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault();

    /// <summary>Each kind's assignment of its property (the table and field SAP2000 26.3 writes), and where the properties are defined.</summary>
    public static (string Table, string Field, string Defined, string DefinedKey) Property(string kind) => kind switch
    {
        "cable" => ("Cable Section Assignments", "CableSect", "Cable Section Definitions", "CableSect"),
        "tendon" => ("Tendon Section Assignments", "TendonSect", "Tendon Section Definitions", "TendonSect"),
        "solid" => ("Solid Property Assignments", "SolidProp", "Solid Property Definitions", "SolidProp"),
        "link" => ("Link Property Assignments", "LinkProp", DefineTables.SapLinkGeneral, "Link"),
        _ => throw new ArgumentException($"There is no SAP2000 object kind '{kind}'."),
    };

    /// <summary>The properties of a kind the model has (Define > Section Properties > Cable/Tendon Sections, Solid
    /// Properties, Link/Support Properties).</summary>
    public static List<string> Properties(StructuralModel m, string kind)
    {
        var (_, _, defined, key) = Property(kind);
        return (m.DefinitionTables?.GetValueOrDefault(defined) ?? []).Select(r => r.GetValueOrDefault(key) ?? "").Where(n => n.Length > 0).Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// Draws a cable or tendon (two points), a link (one point: a 1 Joint Link; two: a 2 Joint Link) or a solid (its 8
    /// corners, in SAP2000's order: corner = 1 + x + 2y + 4z, see <see cref="Faces"/>) with its property, as SAP2000's
    /// own rows: the connectivity row and the property assignment row. An end on a joint the file has takes that joint;
    /// another becomes a new joint when the .s2k is written. Answers the object's name (the next free number when none
    /// is given, as SAP2000 names a drawn object).
    /// </summary>
    public static string Draw(StructuralModel m, string kind, IReadOnlyList<double[]> points, string property, string? name = null)
    {
        if (!Kinds.Contains(kind)) throw new ArgumentException($"There is no SAP2000 object kind '{kind}': it is cable, tendon, link or solid.");
        if (points.Any(p => p.Length < 3 || p.Take(3).Any(v => !double.IsFinite(v)))) throw new ArgumentException("Each point is [x, y, z].");
        var need = kind switch { "solid" => "8 corners", "link" => "1 point (a 1 Joint Link) or 2 (a 2 Joint Link)", _ => "2 points, its I and J ends" };
        if (kind == "solid" ? points.Count != 8 : kind == "link" ? points.Count is < 1 or > 2 : points.Count != 2) throw new ArgumentException($"A {kind} is drawn by {need}.");
        for (var i = 0; i < points.Count; i++)
            for (var j = i + 1; j < points.Count; j++)
                if (Math.Abs(points[i][0] - points[j][0]) < 1e-9 && Math.Abs(points[i][1] - points[j][1]) < 1e-9 && Math.Abs(points[i][2] - points[j][2]) < 1e-9)
                    throw new ArgumentException(kind == "link" ? "A 2 Joint Link's ends are two different points; a link at one point is a 1 Joint Link." : $"Points {i + 1} and {j + 1} of the {kind} are the same.");
        var (table, field, defined, _) = Property(kind);
        var props = Properties(m, kind);
        if (props.Count == 0) throw new ArgumentException($"The model has no {What(kind)} yet: define one first ({DefineForm(kind)}).");
        if (!props.Contains(property, StringComparer.Ordinal)) throw new ArgumentException($"There is no {What(kind)} '{property}'. The model has: {string.Join(", ", props)}.");

        var have = List(m).Where(o => o.Kind == kind).Select(o => o.Name).Concat(Kept(m, Connectivity(kind)).Select(r => r.GetValueOrDefault(Key(kind)) ?? "")).ToHashSet(StringComparer.Ordinal);
        if (name is { Length: > 0 })
        {
            if (have.Contains(name)) throw new ArgumentException($"There is a {kind} '{name}' already.");
        }
        else
        {
            var n = have.Select(h => int.TryParse(h, NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : 0).DefaultIfEmpty(0).Max() + 1;
            name = n.ToString(CultureInfo.InvariantCulture);
        }

        var at = Joints(m);
        var joints = points.Select(p => FileJointAt(at, p) ?? Placeholder(p)).ToList();
        var row = new Dictionary<string, string>(StringComparer.Ordinal) { [Key(kind)] = name };
        if (kind == "solid") for (var i = 0; i < 8; i++) row["Joint" + (i + 1).ToString(CultureInfo.InvariantCulture)] = joints[i];
        else { row["JointI"] = joints[0]; if (joints.Count > 1) row["JointJ"] = joints[1]; }
        m.Kept ??= new(StringComparer.OrdinalIgnoreCase);
        var key = KeptKey(Connectivity(kind));
        if (!m.Kept.TryGetValue(key, out var list)) m.Kept[key] = list = [];
        list.Add(row);

        var assign = new Dictionary<string, string>(StringComparer.Ordinal) { [field] = property };
        if (kind == "cable") assign["MatProp"] = "Default";
        if (kind == "link")
        {
            // SAP2000 writes the property's type and the link's joints beside the property (UNVERIFIED value words
            // TwoJoint/SingleJoint, from SAP2000's .s2k as remembered: the field test's SAP2000 read-back confirms them).
            var type = (m.DefinitionTables?.GetValueOrDefault(defined) ?? []).FirstOrDefault(r => r.GetValueOrDefault("Link") == property)?.GetValueOrDefault("LinkType");
            assign = new Dictionary<string, string>(StringComparer.Ordinal);
            if (type is { Length: > 0 }) assign["LinkType"] = type;
            assign["LinkJoints"] = joints.Count == 1 ? "SingleJoint" : "TwoJoint";
            assign["LinkProp"] = property;
        }
        Set(m, kind, [name], new Dictionary<string, List<Dictionary<string, string>>> { [table] = [assign] });
        return name;
    }

    /// <summary>
    /// SAP2000's Edit > Extrude > Extrude Areas to Solids, its Linear tab: a four-sided area's corners moved by (dx, dy, dz)
    /// <paramref name="number"/> times, one solid per step. Answers each solid's 8 corners in SAP2000's order (corner =
    /// 1 + x + 2y + 4z: the area's corners 1, 2, 4, 3 below, the same moved above).
    /// </summary>
    public static List<double[][]> ExtrudeLinear(IReadOnlyList<double[]> area, double dx, double dy, double dz, int number) =>
        Extrude(area, number, (p, i) => [p[0] + dx * i, p[1] + dy * i, p[2] + dz * i], Math.Abs(dx) + Math.Abs(dy) + Math.Abs(dz) < 1e-9 ? "dx, dy and dz are all 0: give the solids a size." : null);

    /// <summary>
    /// The Radial tab: each step turns the corners <paramref name="angle"/> degrees about a line parallel to the global
    /// <paramref name="axis"/> (X, Y or Z) through (cx, cy, cz), and lifts them along it by total_rise / number.
    /// Angles run counterclockwise looking down the axis (from above for Z), as SAP2000 measures them.
    /// </summary>
    public static List<double[][]> ExtrudeRadial(IReadOnlyList<double[]> area, string axis, double cx, double cy, double cz, double angle, int number, double totalRise)
    {
        var a = (axis ?? "Z").Trim().ToUpperInvariant();
        if (a is not ("X" or "Y" or "Z")) throw new ArgumentException("The axis is X, Y or Z.");
        if (Math.Abs(angle) < 1e-9 && Math.Abs(totalRise) < 1e-12) throw new ArgumentException("The angle and the rise are both 0: give the solids a size.");
        var rise = number > 0 ? totalRise / number : 0;
        return Extrude(area, number, (p, i) =>
        {
            var t = angle * i * Math.PI / 180; double c = Math.Cos(t), s = Math.Sin(t);
            double u, v; // the two coordinates across the axis, turned (X: y z; Y: z x; Z: x y)
            switch (a)
            {
                case "X": u = p[1] - cy; v = p[2] - cz; return [p[0] + rise * i, cy + u * c - v * s, cz + u * s + v * c];
                case "Y": u = p[2] - cz; v = p[0] - cx; return [cx + u * s + v * c, p[1] + rise * i, cz + u * c - v * s];
                default: u = p[0] - cx; v = p[1] - cy; return [cx + u * c - v * s, cy + u * s + v * c, p[2] + rise * i];
            }
        }, null);
    }

    private static List<double[][]> Extrude(IReadOnlyList<double[]> area, int number, Func<double[], int, double[]> at, string? zero)
    {
        if (area.Count != 4) throw new ArgumentException($"SAP2000's solid has 8 corners, so only a four-sided area extrudes to solids; this one has {area.Count}.");
        if (number < 1 || number > 1000) throw new ArgumentException("The number of solids is 1 to 1000.");
        if (zero is not null) throw new ArgumentException(zero);
        var order = new[] { area[0], area[1], area[3], area[2] };
        var solids = new List<double[][]>();
        for (var i = 0; i < number; i++)
            solids.Add([.. order.Select(p => at(p, i)), .. order.Select(p => at(p, i + 1))]);
        return solids;
    }

    /// <summary>Edit > Delete of cables, tendons, links and solids: the object's connectivity row and every row of its
    /// assignments and loads go.</summary>
    public static int Delete(StructuralModel m, string kind, IReadOnlyCollection<string> names)
    {
        var key = Key(kind);
        var gone = 0;
        if (m.Kept?.GetValueOrDefault(KeptKey(Connectivity(kind))) is { } rows) gone = rows.RemoveAll(r => names.Contains(r.GetValueOrDefault(key) ?? ""));
        foreach (var (table, t) in Tables.Where(t => t.Value.Kind == kind))
        {
            if (m.Kept?.GetValueOrDefault(KeptKey(table)) is not { } list) continue;
            var by = KeyOf(table, kind);
            var flags = Flags(table, kind);
            list.RemoveAll(r => names.Contains(r.GetValueOrDefault(by) ?? "") && flags.All(f => f.Item2 == "No" || (r.GetValueOrDefault(f.Item1) ?? "Yes").Equals("Yes", StringComparison.OrdinalIgnoreCase)));
            if (list.Count == 0) m.Kept!.Remove(KeptKey(table));
        }
        if (m.Kept?.GetValueOrDefault(KeptKey(Connectivity(kind))) is { Count: 0 }) m.Kept.Remove(KeptKey(Connectivity(kind)));
        return gone;
    }

    private static string What(string kind) => kind switch { "cable" => "cable section", "tendon" => "tendon section", "solid" => "solid property", _ => "link/support property" };

    private static string DefineForm(string kind) => kind switch
    {
        "cable" => "Define > Section Properties > Cable Sections",
        "tendon" => "Define > Section Properties > Tendon Sections",
        "solid" => "Define > Section Properties > Solid Properties",
        _ => "Define > Section Properties > Link/Support Properties",
    };

    /// <summary>A connectivity row's joints: I and J of a cable, tendon or link (a one-joint link has I only), the 8 corners of a solid.</summary>
    public static List<string> JointsOf(string kind, IReadOnlyDictionary<string, string> r) => kind == "solid"
        ? Enumerable.Range(1, 8).Select(i => r.GetValueOrDefault("Joint" + i.ToString(CultureInfo.InvariantCulture)) ?? "").Where(j => j.Length > 0).ToList()
        : new[] { r.GetValueOrDefault("JointI") ?? "", r.GetValueOrDefault("JointJ") ?? "" }.Where(j => j.Length > 0).ToList();

    private static string? jointsFor;
    private static Dictionary<string, double[]> jointsCache = [];

    /// <summary>Where each joint of the file is: the file's own JOINT COORDINATES (global X, Y, Z), kept with the model.</summary>
    public static Dictionary<string, double[]> Joints(StructuralModel m)
    {
        var at = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
        var kept = Kept(m, "JOINT COORDINATES");
        if (kept.Count == 0 && m.Source is { Program: "sap2000", Original.Length: > 0 } src)
        {
            if (jointsFor != src.Original)
            {
                var tables = CsiTableText.Parse(Unpack(src.Original));
                jointsCache = Read(tables.FirstOrDefault(t => t.Key.Equals("JOINT COORDINATES", StringComparison.OrdinalIgnoreCase)).Value ?? []);
                jointsFor = src.Original;
            }
            return new Dictionary<string, double[]>(jointsCache, StringComparer.OrdinalIgnoreCase);
        }
        return kept.Count > 0 ? Read(kept) : at;
    }

    private static Dictionary<string, double[]> Read(List<Dictionary<string, string>> rows)
    {
        var at = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
        double N(Dictionary<string, string> r, string a, string b) =>
            double.TryParse(r.GetValueOrDefault(a) ?? r.GetValueOrDefault(b), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
        foreach (var r in rows)
            if (r.GetValueOrDefault("Joint") is { Length: > 0 } j)
                at[j] = [N(r, "GlobalX", "XorR"), N(r, "GlobalY", "Y"), N(r, "GlobalZ", "Z")];
        return at;
    }

    private static string Unpack(string packed)
    {
        try
        {
            using var gz = new GZipStream(new MemoryStream(Convert.FromBase64String(packed)), CompressionMode.Decompress);
            using var reader = new StreamReader(gz, Encoding.UTF8);
            return reader.ReadToEnd();
        }
        catch (Exception ex) when (ex is FormatException or InvalidDataException) { return ""; }
    }

    /// <summary>The object's rows of a table, without its name.</summary>
    public static List<Dictionary<string, string>> Rows(StructuralModel m, string kind, string name, string table)
    {
        var key = KeyOf(table, kind);
        var flags = Flags(table, kind);
        return Kept(m, table).Where(r => r.GetValueOrDefault(key) == name && flags.All(f => f.Item2 == "No" || (r.GetValueOrDefault(f.Item1) ?? "Yes").Equals("Yes", StringComparison.OrdinalIgnoreCase)))
            .Select(r => r.Where(kv => kv.Key != key && !flags.Any(f => f.Item1 == kv.Key) && kv.Value.Length > 0).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal)).ToList();
    }

    /// <summary>Every table's rows of one object (for the forms).</summary>
    public static Dictionary<string, List<Dictionary<string, string>>> RowsOf(StructuralModel m, string kind, string name) =>
        Tables.Where(t => t.Value.Kind == kind).Select(t => (t.Key, Rows: Rows(m, kind, name, t.Key))).Where(t => t.Rows.Count > 0)
            .ToDictionary(t => t.Key, t => t.Rows, StringComparer.OrdinalIgnoreCase);

    /// <summary>Checks rows for a kind's tables: each table must be the kind's, each field one of the table's.</summary>
    public static void Check(string kind, IReadOnlyDictionary<string, List<Dictionary<string, string>>> tables)
    {
        foreach (var (table, rows) in tables)
        {
            if (!Tables.TryGetValue(table, out var t) || t.Kind != kind) throw new ArgumentException($"'{table}' is not one of SAP2000's {kind} assignment tables.");
            if (!t.Many && rows.Count > 1) throw new ArgumentException($"'{table}' has one row per {kind}.");
            foreach (var r in rows)
                foreach (var f in r.Keys)
                    if (!t.Fields.Contains(f, StringComparer.OrdinalIgnoreCase)) throw new ArgumentException($"'{table}' has no field '{f}'.");
        }
    }

    /// <summary>Sets the objects' rows of each table given (no rows takes the table off them), in SAP2000's field order.</summary>
    public static void Set(StructuralModel m, string kind, IReadOnlyCollection<string> names, IReadOnlyDictionary<string, List<Dictionary<string, string>>> tables)
    {
        Check(kind, tables);
        var have = List(m).Where(o => o.Kind == kind).Select(o => o.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var n in names) if (!have.Contains(n)) throw new ArgumentException($"There is no {kind} '{n}'.");
        foreach (var (table0, rows) in tables)
        {
            var table = Tables.Keys.First(k => k.Equals(table0, StringComparison.OrdinalIgnoreCase));
            var key = KeyOf(table, kind);
            var flags = Flags(table, kind);
            var fields = Tables[table].Fields;
            var given = rows.Where(r => r.Values.Any(v => v.Length > 0)).ToList();
            m.Kept ??= new(StringComparer.OrdinalIgnoreCase);
            var list = m.Kept.TryGetValue(KeptKey(table), out var had) ? had : [];
            foreach (var n in names)
            {
                // The file's rows stay where they are and keep their other fields (GUID, Frame, ...): the form's
                // fields are set on them in order; rows beyond the form's go, rows beyond the file's go after the last.
                var mine = list.Where(r => r.GetValueOrDefault(key) == n && flags.All(f => f.Item2 == "No" || (r.GetValueOrDefault(f.Item1) ?? "Yes").Equals("Yes", StringComparison.OrdinalIgnoreCase))).ToList();
                var at = mine.Count > 0 ? list.IndexOf(mine[^1]) + 1 : list.Count;
                for (var i = 0; i < Math.Max(mine.Count, given.Count); i++)
                {
                    if (i >= given.Count) { list.Remove(mine[i]); continue; }
                    var row = i < mine.Count ? mine[i] : new Dictionary<string, string>(StringComparer.Ordinal) { [key] = n };
                    foreach (var (flag, yes) in flags) row[flag] = yes;
                    foreach (var f in fields)
                    {
                        var v = given[i].FirstOrDefault(kv => kv.Key.Equals(f, StringComparison.OrdinalIgnoreCase)).Value;
                        if (v is { Length: > 0 }) row[f] = v;
                        else if (i >= mine.Count || given[i].Keys.Any(k => k.Equals(f, StringComparison.OrdinalIgnoreCase))) row.Remove(f);
                    }
                    if (i >= mine.Count) { list.Insert(Math.Min(at, list.Count), row); at = list.IndexOf(row) + 1; }
                }
            }
            if (list.Count == 0) m.Kept.Remove(KeptKey(table)); else m.Kept[KeptKey(table)] = list;
        }
    }

    /// <summary>
    /// Reverse Connectivity of cables and links (and the tendon's ends): joint I and J change places. A solid's Switch
    /// Faces swaps two faces' corners instead (<see cref="SwitchFaces"/>).
    /// </summary>
    public static void Reverse(StructuralModel m, string kind, IReadOnlyCollection<string> names)
    {
        if (kind == "solid") throw new ArgumentException("A solid has no I and J end: use Switch Faces.");
        var key = Key(kind);
        foreach (var r in Kept(m, Connectivity(kind)).Where(r => names.Contains(r.GetValueOrDefault(key) ?? "")))
        {
            if (!r.TryGetValue("JointJ", out var j) || j.Length == 0) continue;
            (r["JointI"], r["JointJ"]) = (j, r["JointI"]);
        }
    }

    /// <summary>The corners of each face of a solid, as SAP2000 numbers them (face 1: corners 1 3 5 7 ... see SAP2000's solid object).</summary>
    public static readonly int[][] Faces = [[1, 3, 5, 7], [2, 4, 6, 8], [1, 2, 5, 6], [3, 4, 7, 8], [1, 2, 3, 4], [5, 6, 7, 8]];

    /// <summary>Assign > Solid > Switch Faces: the solid's corners renumbered so face <paramref name="a"/> and face
    /// <paramref name="b"/> change places (the opposite faces swap with them). With move, the face-based rows (springs)
    /// follow their face.</summary>
    public static void SwitchFaces(StructuralModel m, IReadOnlyCollection<string> names, int a, int b, bool move)
    {
        if (a is < 1 or > 6 || b is < 1 or > 6) throw new ArgumentException("A solid has faces 1 to 6.");
        if (a == b) return;
        // The corner permutation that takes face a onto face b: faces come in opposite pairs (1-2, 3-4, 5-6) along the
        // solid's three directions; switching two faces swaps their directions (and flips where the pair differs).
        int Axis(int f) => (f - 1) / 2;
        bool Neg(int f) => (f - 1) % 2 == 1;
        var axisA = Axis(a); var axisB = Axis(b);
        int[] Bits(int corner) { var c = corner - 1; return [c & 1, (c >> 1) & 1, (c >> 2) & 1]; }
        // SAP2000's corner order: corner = 1 + x + 2y + 4z with faces 1/2 = x 0/1 ... the face lists above are by these bits.
        int Corner(int[] bits) => 1 + bits[0] + 2 * bits[1] + 4 * bits[2];
        var map = new int[9];
        for (var c = 1; c <= 8; c++)
        {
            var bits = Bits(c);
            var nb = (int[])bits.Clone();
            if (axisA == axisB) { nb[axisA] = 1 - bits[axisA]; }
            else
            {
                nb[axisA] = Neg(a) == Neg(b) ? bits[axisB] : 1 - bits[axisB];
                nb[axisB] = Neg(a) == Neg(b) ? bits[axisA] : 1 - bits[axisA];
            }
            map[c] = Corner(nb);
        }
        foreach (var r in Kept(m, Connectivity("solid")).Where(r => names.Contains(r.GetValueOrDefault("Solid") ?? "")))
        {
            var old = Enumerable.Range(1, 8).Select(i => r.GetValueOrDefault("Joint" + i.ToString(CultureInfo.InvariantCulture)) ?? "").ToArray();
            for (var c = 1; c <= 8; c++) r["Joint" + map[c].ToString(CultureInfo.InvariantCulture)] = old[c - 1];
        }
        if (!move) return;
        string Swap(string f) => f == a.ToString(CultureInfo.InvariantCulture) ? b.ToString(CultureInfo.InvariantCulture) : f == b.ToString(CultureInfo.InvariantCulture) ? a.ToString(CultureInfo.InvariantCulture) : f;
        foreach (var r in Kept(m, "Solid Spring Assignments").Where(r => names.Contains(r.GetValueOrDefault("Solid") ?? "")))
            if (r.TryGetValue("Face", out var f)) r["Face"] = Swap(f);
    }
}
