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
        // A cable's shape (Cable Data: one of SAP2000's 9 CableType words, CableTypes) and a tendon's profile (Tendon Data:
        // its points, SegType words TendonSegments), as SAP2000 26.3 writes them in the .s2k (captured on Ahmed's PC
        // 2026-12-04; the display table's NumSegs of Layout 01 is not in the file).
        ["Cable Shape Data"] = ("cable", false, ["CableType", "NumSegs", "TensionI", "TensionJ", "TensionHorz", "SagMax", "SagLow", "UnDefLength", "UnDefRelLen", "AddedWt", "ProjLoad", "UseDefGeom", "UseFrames"]),
        ["Tendon Layout Data 01 - General"] = ("tendon", false, ["MaxDiscLen", "LoadGroup"]),
        ["Tendon Layout Data 02 - Segments"] = ("tendon", true, ["SegType", "XGlobal", "YGlobal", "ZGlobal"]),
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

    /// <summary>SAP2000 26.3's CableType words, by the number its API's SetCableData takes (1 to 9; captured on Ahmed's PC 2026-12-04).</summary>
    public static readonly string[] CableTypes =
    [
        "Minimum Tension At I-End", "Minimum Tension At J-End", "Tension At I-End", "Tension At J-End", "Horizontal Tension Component",
        "Maximum Vertical Sag", "Low-Point Vertical Sag", "Undeformed Length", "Undeformed Relative Length",
    ];

    /// <summary>SAP2000 26.3's tendon SegType words by the MyType number of TendonObj.SetTendonData (captured on Ahmed's PC
    /// 2026-12-04: 2, 4 and 5 leave SegType blank, so they are not offered).</summary>
    public static readonly IReadOnlyDictionary<int, string> TendonSegments = new Dictionary<int, string>
    {
        [1] = "Start of Tendon", [3] = "Linear", [6] = "Parabola End Point", [7] = "Parabola Intermediate Point", [8] = "Circle End Point", [9] = "Circle Intermediate Point",
    };

    /// <summary>
    /// Sets a tendon's profile, as SAP2000's Tendon Data form and TendonObj.SetTendonData do: its points from I to J, the
    /// first "Start of Tendon", each after it Linear, a parabola (its intermediate point then its end point) or a circle (the
    /// same). The ends may stand off joints I and J: SAP2000's Quick Start puts both 0.3048 m above them (save S4a, 2026-12-22),
    /// and it took an end 1.6 m past its joint (SC2c and SC2d, 2026-12-23). Keeps MaxDiscLen and LoadGroup (SAP2000's defaults when
    /// the tendon has none: 1.524 m, ALL).
    /// </summary>
    public static void SetTendonProfile(StructuralModel m, string name, IReadOnlyList<(string SegType, double[] Point)> points, double? maxDiscLength = null, string? loadGroup = null)
    {
        var tendon = List(m).FirstOrDefault(o => o.Kind == "tendon" && o.Name == name);
        if (tendon.Name is null) throw new ArgumentException($"There is no tendon '{name}'.");
        if (points.Count < 2) throw new ArgumentException("A tendon's profile has at least its start and one more point.");
        var words = TendonSegments.Values.ToHashSet(StringComparer.Ordinal);
        for (var i = 0; i < points.Count; i++)
        {
            var w = points[i].SegType;
            if (!words.Contains(w)) throw new ArgumentException($"'{w}' is not one of SAP2000's tendon segment types: {string.Join(", ", TendonSegments.Values)}.");
            if ((i == 0) != (w == "Start of Tendon")) throw new ArgumentException("The first point, and only the first, is the Start of Tendon.");
            // An intermediate point is followed by its end point (SAP2000 refuses {Start, Parabola Intermediate, Parabola Intermediate}).
            if (w.EndsWith("Intermediate Point", StringComparison.Ordinal) && (i + 1 >= points.Count || points[i + 1].SegType != w.Replace("Intermediate", "End", StringComparison.Ordinal)))
                throw new ArgumentException($"Point {i + 1}, a {w}, is followed by its {w.Replace("Intermediate", "End", StringComparison.Ordinal)}.");
            if (w.EndsWith("End Point", StringComparison.Ordinal) && w != "Linear" && (i == 0 || points[i - 1].SegType != w.Replace("End", "Intermediate", StringComparison.Ordinal)))
                throw new ArgumentException($"Point {i + 1}, a {w}, follows its {w.Replace("End", "Intermediate", StringComparison.Ordinal)}.");
        }
        double[] pi = tendon.Points[0], pj = tendon.Points[^1];
        double[] first = points[0].Point, last = points[^1].Point;
        if (tendon.Points.Count == 2 && Enumerable.Range(0, 3).Sum(k => (last[k] - first[k]) * (pj[k] - pi[k])) <= 0)
            throw new ArgumentException($"The profile runs from the tendon's joint I ({string.Join(", ", tendon.Points[0])}) toward its joint J ({string.Join(", ", tendon.Points[1])}).");
        var general = Rows(m, "tendon", name, "Tendon Layout Data 01 - General").FirstOrDefault() ?? [];
        var g = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["MaxDiscLen"] = maxDiscLength is { } d ? Num(d) : general.GetValueOrDefault("MaxDiscLen") ?? Num(1.524 / (ModelUnits.LengthM(m.Units.Length) ?? 1)),
            ["LoadGroup"] = loadGroup ?? general.GetValueOrDefault("LoadGroup") ?? "ALL",
        };
        Set(m, "tendon", [name], new Dictionary<string, List<Dictionary<string, string>>>
        {
            ["Tendon Layout Data 01 - General"] = [g],
            ["Tendon Layout Data 02 - Segments"] = points.Select(p => new Dictionary<string, string>(StringComparer.Ordinal)
                { ["SegType"] = p.SegType, ["XGlobal"] = Num(p.Point[0]), ["YGlobal"] = Num(p.Point[1]), ["ZGlobal"] = Num(p.Point[2]) }).ToList(),
        });
    }

    /// <summary>
    /// Sets a cable's shape, as SAP2000's Cable Data form and CableObj.SetCableData do: one of the 9 CableType words
    /// (<see cref="CableTypes"/>) and the value that type takes (a tension, a sag or a length), with the number of segments,
    /// added weight and projected load. SAP2000 works the other values out itself when it opens the file; the Engine
    /// writes the one given and leaves the rest as the row had them.
    /// </summary>
    public static void SetCableShape(StructuralModel m, string name, string cableType, double value, int? segments = null, double? addedWeight = null, double? projectedLoad = null, bool? deformedGeometry = null, bool? straightFrames = null)
    {
        if (!List(m).Any(o => o.Kind == "cable" && o.Name == name)) throw new ArgumentException($"There is no cable '{name}'.");
        var t = Array.FindIndex(CableTypes, c => c.Equals(cableType, StringComparison.OrdinalIgnoreCase));
        if (t < 0 && int.TryParse(cableType, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is >= 1 and <= 9) t = n - 1;
        if (t < 0) throw new ArgumentException($"'{cableType}' is not one of SAP2000's cable types: {string.Join(", ", CableTypes)}.");
        if (!double.IsFinite(value) || value <= 0 && t is not (5 or 6)) throw new ArgumentException($"The {CableTypes[t]} is a number above 0.");
        var field = new[] { "TensionI", "TensionJ", "TensionI", "TensionJ", "TensionHorz", "SagMax", "SagLow", "UnDefLength", "UnDefRelLen" }[t];
        var row = Rows(m, "cable", name, "Cable Shape Data").FirstOrDefault() ?? new Dictionary<string, string>(StringComparer.Ordinal)
            { ["NumSegs"] = "1", ["AddedWt"] = "0", ["ProjLoad"] = "0", ["UseDefGeom"] = "No", ["UseFrames"] = "No" };
        row["CableType"] = CableTypes[t];
        row[field] = Num(value);
        if (segments is { } s) row["NumSegs"] = s < 1 ? throw new ArgumentException("A cable has 1 segment or more.") : s.ToString(CultureInfo.InvariantCulture);
        if (addedWeight is { } w) row["AddedWt"] = Num(w);
        if (projectedLoad is { } pl) row["ProjLoad"] = Num(pl);
        if (deformedGeometry is { } dg) row["UseDefGeom"] = dg ? "Yes" : "No";
        if (straightFrames is { } sf) row["UseFrames"] = sf ? "Yes" : "No";
        Set(m, "cable", [name], new Dictionary<string, List<Dictionary<string, string>>> { ["Cable Shape Data"] = [row] });
    }

    private static string Num(double v) => v.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>The tables that name a cable or tendon in Frame, with Cable and Tendon Yes/No fields, in files the Engine wrote before
    /// 2026-12-23. SAP2000 26.3's own files name it in Cable or Tendon as every other table does (TQ1 to TQ5), and so do we now.</summary>
    private static readonly HashSet<string> ByFrame = new(StringComparer.OrdinalIgnoreCase)
    {
        "Cable Property Modifiers", "Cable Added Mass Assignments", // Cable Output Station Assignments is keyed Cable= (sap-kinds-am C04, 2026-12-06), Tendon Local Axes Tendon= (S11, 2026-12-22)
        "Cable Material Temperatures",
        "Tendon Tension And Compression Limits", "Tendon Material Temperatures",
        "Cable Loads - Gravity", "Cable Loads - Temperature", "Cable Loads - Strain", "Cable Loads - Deformation", "Cable Loads - Target Force",
        "Tendon Loads - Gravity", "Tendon Loads - Temperature", "Tendon Loads - Strain", "Tendon Loads - Deformation",
    };

    /// <summary>A load table (Assign > ... Loads): its rows are set by load pattern (<see cref="SapObjectLoads"/>).</summary>
    public static bool IsLoad(string table) => Tables.ContainsKey(table) && table.Contains(" Loads - ", StringComparison.OrdinalIgnoreCase);

    /// <summary>The object of this kind that a table's row is about (nothing when it is another kind's), in SAP2000's shape or the older one.</summary>
    private static string NameIn(IReadOnlyDictionary<string, string> r, string table, string kind)
    {
        var own = r.GetValueOrDefault(Key(kind)) ?? "";
        if (!ByFrame.Contains(table) || r.GetValueOrDefault("Frame") is not { Length: > 0 } frame) return own;
        return own.Length == 0 || own.Equals("Yes", StringComparison.OrdinalIgnoreCase) ? frame : "";
    }

    /// <summary>The fields of a row that say which object it is about.</summary>
    private static bool Names(string field, string table, string kind) => field == Key(kind) || (field is "Frame" or "Cable" or "Tendon") && ByFrame.Contains(table);

    internal static string KeptKey(string table) => "sap2000|" + table.ToUpperInvariant();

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

    /// <summary>SAP2000's own names of the joints of its file, asked by their place: the Engine numbers joints by their place in plan (2026-12-31).
    /// "" where the file has no joint, and for the other programs.</summary>
    public static Func<double, double, double, string> OwnJointNames(StructuralModel m)
    {
        if (m.Target != ProgramOptions.Sap2000) return (_, _, _) => "";
        static (long, long, long) Key(double x, double y, double z) => ((long)Math.Round(x / 1e-3), (long)Math.Round(y / 1e-3), (long)Math.Round(z / 1e-3));
        var names = new Dictionary<(long, long, long), string>();
        foreach (var (name, p) in Joints(m).OrderBy(kv => kv.Key, StringComparer.Ordinal)) names.TryAdd(Key(p[0], p[1], p[2]), name);
        return (x, y, z) => names.GetValueOrDefault(Key(x, y, z)) ?? "";
    }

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
        // A tendon section made by define_tendon_section is the model's own (the .s2k writes it as SAP2000's Tendon Section
        // Definitions row), not a kept table row: a tendon drawn with one was refused as having no tendon section
        // (every-command test on P01 and Model-B, 2026-12-06).
        // A link property made by define_link is the model's own too (the .s2k writes it as SAP2000's Link Property
        // Definitions rows): draw_sap_object said "no link/support property yet" right after define_link on P01 and Model-B
        // (0.4.113 SAP2000 report bug 12, Ehab 2026-12-07).
        var own = kind switch
        {
            "tendon" => SlabDefs.TendonSectionList(m).Select(t => t.Name),
            "link" => PropertyDefs.Links(m).Select(l => l.Name),
            _ => [],
        };
        return (m.DefinitionTables?.GetValueOrDefault(defined) ?? []).Select(r => r.GetValueOrDefault(key) ?? "").Concat(own).Where(n => n.Length > 0).Distinct(StringComparer.Ordinal).ToList();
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
        // A cable and a tendon have different names in SAP2000: SAP2000 24 opened our cable 1 and tendon 1 with no cable, its log
        // saying "Tendon 1 already exists in database; earlier version has been overwritten", and with the cable renamed it had
        // both (Ehab, issue 802, 2026-12-22). A number given here also keeps clear of the frames', which the .SDB has in the
        // same list as cables and tendons.
        var others = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (kind is "cable" or "tendon")
        {
            foreach (var l in m.Lines) others.TryAdd(l.Label, "frame");
            var other = kind == "cable" ? "tendon" : "cable";
            foreach (var r in Kept(m, Connectivity(other))) if (r.GetValueOrDefault(Key(other)) is { Length: > 0 } n) others.TryAdd(n, other);
        }
        if (name is { Length: > 0 })
        {
            if (have.Contains(name)) throw new ArgumentException($"There is a {kind} '{name}' already.");
            if (others.TryGetValue(name, out var taken) && taken != "frame") throw new ArgumentException($"There is a {taken} '{name}' already: SAP2000's cables and tendons have different names.");
        }
        else
        {
            // SAP2000 numbers a new object by how many of its kind there are (an extrude beside solid S1 made solids 2 and 3,
            // Ahmed's PC 2026-12-04), past any number taken.
            var n = Math.Max(have.Count, have.Select(h => int.TryParse(h, NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : 0).DefaultIfEmpty(0).Max()) + 1;
            while (n.ToString(CultureInfo.InvariantCulture) is var next && (have.Contains(next) || others.ContainsKey(next))) n++;
            name = n.ToString(CultureInfo.InvariantCulture);
        }

        var at = Joints(m);
        var joints = points.Select(p => FileJointAt(at, p) ?? Placeholder(p)).ToList();
        var row = new Dictionary<string, string>(StringComparer.Ordinal) { [Key(kind)] = name };
        if (kind == "solid") for (var i = 0; i < 8; i++) row["Joint" + (i + 1).ToString(CultureInfo.InvariantCulture)] = joints[i];
        // A 1 Joint Link has its joint as both I and J, as SAP2000 26.3 writes it (Connectivity - Link: Link=L2 JointI=7 JointJ=7).
        else { row["JointI"] = joints[0]; row["JointJ"] = joints.Count > 1 ? joints[1] : joints[0]; }
        m.Kept ??= new(StringComparer.OrdinalIgnoreCase);
        var key = KeptKey(Connectivity(kind));
        if (!m.Kept.TryGetValue(key, out var list)) m.Kept[key] = list = [];
        list.Add(row);

        var assign = new Dictionary<string, string>(StringComparer.Ordinal) { [field] = property };
        if (kind == "cable") assign["MatProp"] = "Default";
        // SAP2000 26.3's .s2k (captured on Ahmed's PC 2026-12-04): LINK PROPERTY ASSIGNMENTS has Link, LinkProp, LinkFDProp,
        // PropMod; LinkType and LinkJoints are in its display table only, not in the file.
        if (kind == "link") { assign["LinkFDProp"] = "None"; assign["PropMod"] = "1"; }
        Set(m, kind, [name], new Dictionary<string, List<Dictionary<string, string>>> { [table] = [assign] });
        // A tendon drawn by its two ends is straight: SAP2000 writes its layout as Start of Tendon at I and Linear at J,
        // MaxDiscLen 1.524 m and LoadGroup ALL (TendonObj.AddByCoord, captured on Ahmed's PC 2026-12-04).
        if (kind == "tendon") SetTendonProfile(m, name, [("Start of Tendon", points[0]), ("Linear", points[1])]);
        return name;
    }

    /// <summary>Many solids at once, numbered on from the model's own (a template's hundreds: one Draw each reads them all again).
    /// Each is its 8 corners in SAP2000's order.</summary>
    internal static void AddSolids(StructuralModel m, IReadOnlyList<double[][]> solids, string property)
    {
        var n = Kept(m, Connectivity("solid")).Select(r => int.TryParse(r.GetValueOrDefault("Solid"), NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : 0).DefaultIfEmpty(0).Max();
        m.Kept ??= new(StringComparer.OrdinalIgnoreCase);
        List<Dictionary<string, string>> Of(string table) => m.Kept!.TryGetValue(KeptKey(table), out var rows) ? rows : m.Kept[KeptKey(table)] = [];
        var (join, assign) = (Of(Connectivity("solid")), Of("SOLID PROPERTY ASSIGNMENTS"));
        foreach (var s in solids)
        {
            var name = (++n).ToString(CultureInfo.InvariantCulture);
            var row = new Dictionary<string, string>(StringComparer.Ordinal) { ["Solid"] = name };
            for (var i = 0; i < 8; i++) row["Joint" + (i + 1).ToString(CultureInfo.InvariantCulture)] = Placeholder(s[i]);
            join.Add(row);
            assign.Add(new(StringComparer.Ordinal) { ["Solid"] = name, ["SolidProp"] = property });
        }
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

    /// <summary>
    /// Draw > Draw/Edit General Reference Line: a named line through plan points, kept in SAP2000 26.3's own tables
    /// (captured on Ahmed's PC 2026-12-04): GENERAL REFERENCE LINE 01 - GENERAL (GRLName, CoordSys, DiscLength, DiscAngle,
    /// Color, Visible), 02 - PLAN POINTS (X, Y, CurveType) and 03 - ELEVATION POINTS (S along the line, Z, CurveType).
    /// Drawn in plan, each point's elevation is 0 and its S the length along the line so far, as SAP2000 wrote them.
    /// Setting a name again replaces that line; no points takes it off.
    /// </summary>
    public static void SetReferenceLine(StructuralModel m, string name, IReadOnlyList<double[]> plan, string coordSys = "GLOBAL", double? discLength = null, double discAngle = 5, string color = "Magenta", bool visible = true,
        IReadOnlyList<Dictionary<string, string>>? planCurves = null, IReadOnlyList<Dictionary<string, string>>? elevation = null)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A general reference line has a name.");
        var curves = (planCurves ?? []).Select((r, i) => Curve(r, i, planCurves!, "plan")).ToList();
        var levels = (elevation ?? []).Select((r, i) => Curve(r, i, elevation!, "elevation")).ToList();
        if (plan.Count > 0 && curves.Count > 0 && curves.Count != plan.Count) throw new ArgumentException($"Give a curve for each of the {plan.Count} plan points (None for a plain one), not {curves.Count}.");
        if (levels.Count == 1) throw new ArgumentException("A general reference line has two elevation points or more.");
        for (var i = 0; i < levels.Count; i++)
        {
            foreach (var k in new[] { "S", "Z" }) if (!double.TryParse(levels[i].GetValueOrDefault(k), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || !double.IsFinite(v)) throw new ArgumentException($"Each elevation point has S, its distance along the line in plan, and Z: point {i + 1} has no {k}.");
            if (i > 0 && double.Parse(levels[i]["S"], CultureInfo.InvariantCulture) <= double.Parse(levels[i - 1]["S"], CultureInfo.InvariantCulture)) throw new ArgumentException("The elevation points go in order along the line, each S more than the one before.");
        }
        if (plan.Count == 1) throw new ArgumentException("A general reference line has two points or more.");
        if (plan.Any(p => p.Length < 2 || !double.IsFinite(p[0]) || !double.IsFinite(p[1]))) throw new ArgumentException("Each point is [x, y].");
        // SAP2000's own colour words and the model's own coordinate systems only (its General Reference Line form offers no other).
        if (plan.Count > 0 && !CsiProMax.ProgramFiles.SdbModel.Colors.Values.Any(c => c.Equals(color, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException($"'{color}' is not one of SAP2000's colours ({string.Join(", ", CsiProMax.ProgramFiles.SdbModel.Colors.Values.Distinct())}).");
        if (plan.Count > 0 && !coordSys.Equals("GLOBAL", StringComparison.OrdinalIgnoreCase)
            && !(m.DefinitionTables?.GetValueOrDefault("Coordinate Systems") ?? []).Exists(r => r.GetValueOrDefault("Name")?.Equals(coordSys, StringComparison.OrdinalIgnoreCase) == true)
            && !(m.Kept?.TryGetValue(KeptKey("COORDINATE SYSTEMS"), out var systems) == true && systems.Any(r => r.GetValueOrDefault("Name")?.Equals(coordSys, StringComparison.OrdinalIgnoreCase) == true)))
            throw new ArgumentException($"The model has no coordinate system '{coordSys}': GLOBAL or one defined in the model.");
        m.Kept ??= new(StringComparer.OrdinalIgnoreCase);
        foreach (var t in ReferenceLineTables)
            if (m.Kept.TryGetValue(KeptKey(t), out var rows)) { rows.RemoveAll(r => r.GetValueOrDefault("GRLName") == name); if (rows.Count == 0) m.Kept.Remove(KeptKey(t)); }
        if (plan.Count == 0) return;
        List<Dictionary<string, string>> Table(string t) => m.Kept.TryGetValue(KeptKey(t), out var l) ? l : m.Kept[KeptKey(t)] = [];
        Table(ReferenceLineTables[0]).Add(new(StringComparer.Ordinal)
        {
            ["GRLName"] = name, ["CoordSys"] = coordSys, ["DiscLength"] = Num(discLength ?? 3 / (ModelUnits.LengthM(m.Units.Length) ?? 1)),
            ["DiscAngle"] = Num(discAngle), ["Color"] = color, ["Visible"] = visible ? "Yes" : "No",
        });
        var along = 0.0;
        for (var i = 0; i < plan.Count; i++)
        {
            if (i > 0) along += Math.Sqrt(Math.Pow(plan[i][0] - plan[i - 1][0], 2) + Math.Pow(plan[i][1] - plan[i - 1][1], 2));
            Table(ReferenceLineTables[1]).Add(new(StringComparer.Ordinal) { ["GRLName"] = name, ["X"] = Num(plan[i][0]), ["Y"] = Num(plan[i][1]), ["CurveType"] = "None" });
            if (curves.Count > 0) foreach (var (k, v) in curves[i]) Table(ReferenceLineTables[1])[^1][k] = v;
            if (levels.Count == 0) Table(ReferenceLineTables[2]).Add(new(StringComparer.Ordinal) { ["GRLName"] = name, ["S"] = Num(Math.Round(along, 9)), ["Z"] = "0", ["CurveType"] = "None" });
        }
        foreach (var r in levels)
        {
            var row = new Dictionary<string, string>(StringComparer.Ordinal) { ["GRLName"] = name, ["S"] = r["S"], ["Z"] = r["Z"], ["CurveType"] = "None" };
            foreach (var (k, v) in r) row[k] = v;
            Table(ReferenceLineTables[2]).Add(row);
        }
    }

    /// <summary>The curves a reference line's point can have, in SAP2000 26.3's own words, each with the fields it takes (its field list, 2026-12-30).
    /// A child is a control point of the Bezier or BSpline curve that starts at an earlier point, whose number it gives.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> ReferenceCurves = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["None"] = [], ["Circular Curve"] = ["Radius"], ["Highway Curve"] = ["Radius", "CurveLength"], ["Parabolic Curve"] = ["AngleSym", "SlopeRate"],
        ["Bezier Curve"] = ["NumContPts", "NumDiscPts"], ["BSpline Curve"] = ["NumContPts", "NumDiscPts", "CurveOrder"], ["Bezier Child"] = ["BezierPar"], ["BSpline Child"] = ["BSplinePar"],
    };

    /// <summary>A point's curve and its values, checked; its S and Z when it is an elevation point.</summary>
    private static Dictionary<string, string> Curve(Dictionary<string, string> given, int at, IReadOnlyList<Dictionary<string, string>> all, string where)
    {
        static string Of(Dictionary<string, string> r, string k) => (r.FirstOrDefault(kv => kv.Key.Equals(k, StringComparison.OrdinalIgnoreCase)).Value ?? "").Trim();
        var word = Of(given, "CurveType") is { Length: > 0 } w ? w : "None";
        var type = ReferenceCurves.Keys.FirstOrDefault(k => k.Equals(word, StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException($"'{word}' is not a curve of SAP2000's reference lines: {string.Join(", ", ReferenceCurves.Keys)}.");
        var row = new Dictionary<string, string>(StringComparer.Ordinal) { ["CurveType"] = type };
        foreach (var k in given.Keys.Where(k => !k.Equals("CurveType", StringComparison.OrdinalIgnoreCase) && Of(given, k).Length > 0))
            if (ReferenceCurves[type].FirstOrDefault(f => f.Equals(k, StringComparison.OrdinalIgnoreCase)) is null && !(where == "elevation" && k.ToUpperInvariant() is "S" or "Z")) throw new ArgumentException($"A {type} at a point in {where} has no '{k}'. It takes: {(ReferenceCurves[type].Length == 0 ? "nothing more" : string.Join(", ", ReferenceCurves[type]))}.");
        if (where == "elevation") foreach (var k in new[] { "S", "Z" }) if (Of(given, k).Length > 0) row[k] = Of(given, k);
        foreach (var k in ReferenceCurves[type])
        {
            // In plan SAP2000 works the radius out of the length, and in elevation it keeps 0 (its imports of 2026-12-31, given without one).
            if (k == "Radius" && type == "Highway Curve" && (Of(given, k) is "" or "0")) continue;
            var count = k.StartsWith("Num", StringComparison.Ordinal) || k is "CurveOrder" or "BezierPar" or "BSplinePar";
            if (!double.TryParse(Of(given, k), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || !double.IsFinite(v) || k is "Radius" or "CurveLength" && v <= 0 || count && (v < 1 || v != Math.Floor(v)))
                throw new ArgumentException($"A {type} (point {at + 1} in {where}) needs {k}{(count ? ", a whole number above 0" : k is "Radius" or "CurveLength" ? ", a number above 0" : ", a number")}.");
            if (k is "BezierPar" or "BSplinePar" && !(v <= at && Of(all[(int)v - 1], "CurveType").Equals(k == "BezierPar" ? "Bezier Curve" : "BSpline Curve", StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException($"{k} of point {at + 1} in {where} is the number of an earlier point that starts a {(k == "BezierPar" ? "Bezier" : "BSpline")} Curve, not {(int)v}.");
            row[k] = Num(v);
        }
        return row;
    }

    /// <summary>Gives a general reference line another name; its points, curves, colour and lengths stay.</summary>
    public static void RenameReferenceLine(StructuralModel m, string old, string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A general reference line has a name.");
        var names = ReferenceLines(m).Select(l => l.Name).ToList();
        if (!names.Contains(old)) throw new ArgumentException($"There is no general reference line '{old}'.");
        if (names.Exists(n => n.Equals(name, StringComparison.OrdinalIgnoreCase))) throw new ArgumentException($"There is a general reference line '{name}' already.");
        foreach (var t in ReferenceLineTables)
            foreach (var r in Kept(m, t).Where(r => r.GetValueOrDefault("GRLName") == old)) r["GRLName"] = name;
    }

    /// <summary>A line's own rows of one of <see cref="ReferenceLineTables"/>.</summary>
    public static List<Dictionary<string, string>> ReferenceRows(StructuralModel m, string table, string name) => Kept(m, table).Where(r => r.GetValueOrDefault("GRLName") == name).ToList();

    /// <summary>The general reference lines the model has, by name, with their plan points.</summary>
    public static List<(string Name, List<double[]> Plan)> ReferenceLines(StructuralModel m) =>
        Kept(m, ReferenceLineTables[0]).Select(r => r.GetValueOrDefault("GRLName") ?? "").Where(n => n.Length > 0).Distinct(StringComparer.Ordinal)
            .Select(n => (n, Kept(m, ReferenceLineTables[1]).Where(r => r.GetValueOrDefault("GRLName") == n)
                .Select(r => new[] { double.Parse(r.GetValueOrDefault("X") ?? "0", CultureInfo.InvariantCulture), double.Parse(r.GetValueOrDefault("Y") ?? "0", CultureInfo.InvariantCulture) }).ToList())).ToList();

    public static readonly string[] ReferenceLineTables = ["GENERAL REFERENCE LINE 01 - GENERAL", "GENERAL REFERENCE LINE 02 - PLAN POINTS", "GENERAL REFERENCE LINE 03 - ELEVATION POINTS"];

    /// <summary>The unit normal of a four-sided area (its local 3 axis): corners 1 to 2 crossed with 1 to 3, as SAP2000 orients it.</summary>
    public static double[] Normal(IReadOnlyList<double[]> area)
    {
        if (area.Count < 3) throw new ArgumentException("An area has 3 corners or more.");
        double[] a = [area[1][0] - area[0][0], area[1][1] - area[0][1], area[1][2] - area[0][2]], b = [area[2][0] - area[0][0], area[2][1] - area[0][1], area[2][2] - area[0][2]];
        double[] n = [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
        var l = Math.Sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]);
        if (l < 1e-12) throw new ArgumentException("The area's corners are in a line: it has no plane.");
        return [n[0] / l, n[1] / l, n[2] / l];
    }

    /// <summary>
    /// Extrude Areas to Solids, Linear tab, Direction of Extrusion "Normal to Area Surface": <paramref name="plusNumber"/>
    /// solids of <paramref name="plusThickness"/> each along the area's local +3 axis and <paramref name="minusNumber"/>
    /// of <paramref name="minusThickness"/> along -3 (SAP2000 26.3's defaults 0.125 and 1 each way), the -3 ones first,
    /// from the farthest in, each with its corners in SAP2000's order about +3.
    /// </summary>
    public static List<double[][]> ExtrudeNormal(IReadOnlyList<double[]> area, double plusThickness, int plusNumber, double minusThickness, int minusNumber)
    {
        if (plusNumber < 0 || minusNumber < 0 || plusNumber + minusNumber < 1) throw new ArgumentException("Give at least one solid, on the +3 side or the -3 side.");
        if (plusNumber > 0 && !(plusThickness > 0) || minusNumber > 0 && !(minusThickness > 0)) throw new ArgumentException("A thickness is a number above 0.");
        var n = Normal(area);
        double[] Move(double[] p, double d) => [p[0] + n[0] * d, p[1] + n[1] * d, p[2] + n[2] * d];
        var solids = new List<double[][]>();
        if (minusNumber > 0) solids.AddRange(ExtrudeLinear(area.Select(p => Move(p, -minusThickness * minusNumber)).ToList(), n[0] * minusThickness, n[1] * minusThickness, n[2] * minusThickness, minusNumber));
        if (plusNumber > 0) solids.AddRange(ExtrudeLinear(area, n[0] * plusThickness, n[1] * plusThickness, n[2] * plusThickness, plusNumber));
        return solids;
    }

    /// <summary>
    /// Edit > Extrude > Convert Areas To Solids (no form in SAP2000 26.3): the area becomes two solids through its
    /// thickness, split at its mid-surface (-3 half first), as SAP2000 did on Ahmed's PC 2026-12-04 (a 0.2 thick area at
    /// z 3 gave solids z 2.9 to 3.0 and 3.0 to 3.1).
    /// </summary>
    public static List<double[][]> ConvertToSolids(IReadOnlyList<double[]> area, double thickness)
    {
        if (!(thickness > 0)) throw new ArgumentException("The area's section has no thickness to make solids of.");
        return ExtrudeNormal(area, thickness / 2, 1, thickness / 2, 1);
    }

    /// <summary>
    /// Edit > Extrude > Add Solids between Areas (SAP2000's Area to Area Extrusion form): solids filling the space between
    /// two four-sided areas, <paramref name="n1"/> by <paramref name="n2"/> along the first area's edges 1-2 and 1-4 and
    /// <paramref name="n3"/> from the first area to the second, corner for corner (SAP2000 26.3's defaults 2, 2, 2 gave 8
    /// solids, the first edge fastest, then the second, then across).
    /// </summary>
    public static List<double[][]> BetweenAreas(IReadOnlyList<double[]> first, IReadOnlyList<double[]> second, int n1, int n2, int n3)
    {
        if (first.Count != 4 || second.Count != 4) throw new ArgumentException("Solids go between two four-sided areas.");
        if (n1 < 1 || n2 < 1 || n3 < 1 || (long)n1 * n2 * n3 > 100000) throw new ArgumentException("Each number of subdivisions is 1 or more.");
        double[] Bi(IReadOnlyList<double[]> a, double u, double v) => Enumerable.Range(0, 3).Select(k =>
            a[0][k] * (1 - u) * (1 - v) + a[1][k] * u * (1 - v) + a[2][k] * u * v + a[3][k] * (1 - u) * v).ToArray();
        double[] At(int i, int j, int k)
        {
            double u = (double)i / n1, v = (double)j / n2, w = (double)k / n3;
            var p = Bi(first, u, v); var q = Bi(second, u, v);
            return [p[0] + (q[0] - p[0]) * w, p[1] + (q[1] - p[1]) * w, p[2] + (q[2] - p[2]) * w];
        }
        var solids = new List<double[][]>();
        for (var k = 0; k < n3; k++)
            for (var j = 0; j < n2; j++)
                for (var i = 0; i < n1; i++)
                    solids.Add(RightHanded(Enumerable.Range(0, 8).Select(c => At(i + (c & 1), j + ((c >> 1) & 1), k + ((c >> 2) & 1))).ToArray()));
        return solids;
    }

    /// <summary>
    /// Make Best Shape of that form: the second area's corners paired with the first's so that the solids between them are twisted the least
    /// (of the four starting corners and two ways round, the pairing with the shortest edges across; the corners' own order when it is as good).
    /// As SAP2000 makes it of a straight pair and of one with a corner moved (Ahmed's PC, 2027-01-01, EX6 and EX8), and of one turned 90 degrees (EX26, 2027-01-02).
    /// </summary>
    public static List<double[]> BestPairing(IReadOnlyList<double[]> first, IReadOnlyList<double[]> second)
    {
        if (first.Count != 4 || second.Count != 4) throw new ArgumentException("Solids go between two four-sided areas.");
        double Far(int[] o) => Enumerable.Range(0, 4).Sum(c => Enumerable.Range(0, 3).Sum(k => Math.Pow(second[o[c]][k] - first[c][k], 2)));
        int[][] ways = [.. Enumerable.Range(0, 4).SelectMany(t => new[] { 1, -1 }.Select(w => Enumerable.Range(0, 4).Select(c => ((t + w * c) % 4 + 4) % 4).ToArray())).OrderBy(o => o.SequenceEqual(new[] { 0, 1, 2, 3 }) ? 0 : 1)];
        var best = ways[0];
        foreach (var o in ways) if (Far(o) < Far(best) * (1 - 1e-9) - 1e-12) best = o;
        return [.. best.Select(c => second[c])];
    }

    /// <summary>
    /// Regular Shape (Block) of that form: the two opposite faces of the upright block that holds both areas, the first on the first area's side.
    /// <paramref name="normal"/> is the axis the faces look along: 2 for the form's XY, 1 for its XZ, 0 for its last one (labelled XZ too, taken as YZ).
    /// Of areas that are not two faces of a block SAP2000 makes nothing, without a message (EX9 to EX11, 2027-01-01). Of two that are it makes the solids Make Best Shape does (EX12, its first direction),
    /// and nothing, again without a word, when the direction is another than the one the areas face: two floors with the second or third direction (EX24, EX25, 2027-01-02).
    /// </summary>
    public static (List<double[]> First, List<double[]> Second) Block(IReadOnlyList<double[]> first, IReadOnlyList<double[]> second, int normal)
    {
        if (first.Count != 4 || second.Count != 4) throw new ArgumentException("Solids go between two four-sided areas.");
        if (normal is < 0 or > 2) throw new ArgumentException("The block's normal is X, Y or Z.");
        var all = first.Concat(second).ToList();
        double[] lo = [.. Enumerable.Range(0, 3).Select(k => all.Min(p => p[k]))], hi = [.. Enumerable.Range(0, 3).Select(k => all.Max(p => p[k]))];
        if (Enumerable.Range(0, 3).Any(k => hi[k] - lo[k] < 1e-9)) throw new ArgumentException("The two areas lie in one plane, so there is no block between them.");
        if (all.Any(p => Enumerable.Range(0, 3).Any(k => p[k] - lo[k] > 1e-6 && hi[k] - p[k] > 1e-6))) throw new ArgumentException("The two areas are not two faces of an upright block, and then SAP2000 makes no solids with Regular Shape (Block). Untick it to fill the space corner for corner.");
        if (new[] { first, second }.Any(a => a.Max(p => p[normal]) - a.Min(p => p[normal]) > 1e-6)) throw new ArgumentException("The two areas do not face along this Normal Direction, and then SAP2000 makes no solids with Regular Shape (Block). Pick the direction across the areas: for two floors the first, XY.");
        var (u, v) = normal == 2 ? (0, 1) : normal == 1 ? (0, 2) : (1, 2);
        List<double[]> Face(double at) => [.. new[] { (lo[u], lo[v]), (hi[u], lo[v]), (hi[u], hi[v]), (lo[u], hi[v]) }.Select(c => { var p = new double[3]; p[normal] = at; p[u] = c.Item1; p[v] = c.Item2; return p; })];
        var up = first.Average(p => p[normal]) <= second.Average(p => p[normal]);
        return (Face(up ? lo[normal] : hi[normal]), Face(up ? hi[normal] : lo[normal]));
    }

    private static List<double[][]> Extrude(IReadOnlyList<double[]> area, int number, Func<double[], int, double[]> at, string? zero)
    {
        if (area.Count != 4) throw new ArgumentException($"SAP2000's solid has 8 corners, so only a four-sided area extrudes to solids; this one has {area.Count}.");
        if (number < 1 || number > 1000) throw new ArgumentException("The number of solids is 1 to 1000.");
        if (zero is not null) throw new ArgumentException(zero);
        var order = new[] { area[0], area[1], area[3], area[2] };
        var solids = new List<double[][]>();
        for (var i = 0; i < number; i++)
            solids.Add(RightHanded([.. order.Select(p => at(p, i)), .. order.Select(p => at(p, i + 1))]));
        if (solids.Exists(Flat)) throw new ArgumentException("The area is extruded in its own plane, so the solids have no volume. Give a distance out of the area's plane.");
        return solids;
    }

    /// <summary>True for a solid whose eight corners lie in one plane (full test of 0.5.3, 2027-01-02).</summary>
    static bool Flat(double[][] solid)
    {
        double[] D(int a, int b) => [solid[b][0] - solid[a][0], solid[b][1] - solid[a][1], solid[b][2] - solid[a][2]];
        static double Long(double[] v) => Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
        static double[] Cross(double[] a, double[] b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
        // Across the first face, between its two diagonals.
        var n = Cross(D(0, 3), D(1, 2));
        var size = Long(n);
        return size < 1e-12 || Enumerable.Range(1, 7).All(k => D(0, k) is var d && Math.Abs(d[0] * n[0] + d[1] * n[1] + d[2] * n[2]) / size <= 1e-6 * Math.Max(1e-3, Long(d)));
    }

    /// <summary>
    /// A solid's eight corners with a volume above 0 in SAP2000's corner order (1-2-3-4 one face, the first edge fastest,
    /// then 5-8 the face across from it): when corners 1 to 2, 1 to 3 and 1 to 5 turn the wrong way, the two faces change
    /// places, so the solid is the same box. SAP2000 24 refused a solid extruded 0.3 down from a floor, its far face
    /// second ("Invalid solid element - error adding solid element; record skipped"), and then lost the floor's two
    /// corner joints that were not special joints, with every frame, area, cable, tendon, solid and assignment on them
    /// (Ehab's SAP2000 24 field test, issue 802, 2026-12-15: 52 joints written, 37 in SAP2000). SAP2000 26.3's own
    /// Convert Areas To Solids gave the lower face first (z 2.9 then 3.0), which is the order kept here.
    /// </summary>
    public static double[][] RightHanded(double[][] solid)
    {
        if (solid.Length != 8) return solid;
        double[] D(int a) => [solid[a][0] - solid[0][0], solid[a][1] - solid[0][1], solid[a][2] - solid[0][2]];
        double[] a = D(1), b = D(2), c = D(4);
        var volume = a[0] * (b[1] * c[2] - b[2] * c[1]) - a[1] * (b[0] * c[2] - b[2] * c[0]) + a[2] * (b[0] * c[1] - b[1] * c[0]);
        return volume >= 0 ? solid : [.. solid.Skip(4), .. solid.Take(4)];
    }

    /// <summary>Draw > Set Reshape Element Mode on a cable, tendon, link or solid: its joint at a place ([x, y, z], or [x, y] where only
    /// one of its joints stands there) goes to another at the same height. A tendon's layout point there goes with it; the rest of its profile stays.</summary>
    public static void MoveJoint(StructuralModel m, string kind, string name, double[] from, double[] to)
    {
        var o = List(m).FirstOrDefault(x => x.Kind == kind && x.Name == name);
        if (o.Name is null) throw new ArgumentException($"There is no {kind} '{name}'.");
        bool Close(double a, double b) => Math.Abs(a - b) <= ModelEdit.Tolerance * 10;
        var hit = Enumerable.Range(0, o.Points.Count).Where(i => Close(o.Points[i][0], from[0]) && Close(o.Points[i][1], from[1]) && (from.Length < 3 || Close(o.Points[i][2], from[2]))).ToList();
        if (hit.Count == 0) throw new ArgumentException($"The {kind} {name} has no joint at ({Num(from[0])}, {Num(from[1])}).");
        if (hit.Select(i => o.Joints[i]).Distinct().Count() > 1) throw new ArgumentException($"The {kind} {name} has more than one joint at that place in plan: give the height too.");
        double[] put = [to[0], to[1], o.Points[hit[0]][2]];
        if (Enumerable.Range(0, o.Points.Count).Any(i => !hit.Contains(i) && Close(o.Points[i][0], put[0]) && Close(o.Points[i][1], put[1]) && Close(o.Points[i][2], put[2])))
            throw new ArgumentException($"The {kind} {name} would have two of its joints at one place.");
        var joint = FileJointAt(Joints(m), put) ?? Placeholder(put);
        var row = Kept(m, Connectivity(kind)).First(r => r.GetValueOrDefault(Key(kind)) == name);
        var old = o.Joints[hit[0]];
        foreach (var k in row.Keys.Where(k => k.StartsWith("Joint", StringComparison.Ordinal) && row[k] == old).ToList()) row[k] = joint;
        if (kind == "tendon")
        {
            double V(Dictionary<string, string> r, string k) => double.TryParse(r.GetValueOrDefault(k), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
            foreach (var r in Kept(m, "Tendon Layout Data 02 - Segments").Where(r => r.GetValueOrDefault("Tendon") == name))
                if (Close(V(r, "XGlobal"), o.Points[hit[0]][0]) && Close(V(r, "YGlobal"), o.Points[hit[0]][1]) && Close(V(r, "ZGlobal"), put[2])) (r["XGlobal"], r["YGlobal"]) = (Num(put[0]), Num(put[1]));
        }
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
            list.RemoveAll(r => names.Contains(NameIn(r, table, kind)));
            if (list.Count == 0) m.Kept!.Remove(KeptKey(table));
        }
        if (m.Kept?.GetValueOrDefault(KeptKey(Connectivity(kind))) is { Count: 0 }) m.Kept.Remove(KeptKey(Connectivity(kind)));
        // Its groups no longer hold it, as with a frame.
        foreach (var raw in m.Passthrough.Where(r => r.Heading == GroupDefs.Heading))
            raw.Lines.RemoveAll(l => GroupDefs.IsOther(l) && E2k.E2kText.Tokenize(l) is var t && t[2] == key.ToUpperInvariant() && names.Contains(E2k.E2kText.Unquote(t[3])));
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

    /// <summary>A connectivity row's joints: I and J of a cable, tendon or link (a 1 Joint Link has one: SAP2000 writes it
    /// as both I and J), the 8 corners of a solid.</summary>
    public static List<string> JointsOf(string kind, IReadOnlyDictionary<string, string> r) => kind == "solid"
        ? Enumerable.Range(1, 8).Select(i => r.GetValueOrDefault("Joint" + i.ToString(CultureInfo.InvariantCulture)) ?? "").Where(j => j.Length > 0).ToList()
        : new[] { r.GetValueOrDefault("JointI") ?? "", r.GetValueOrDefault("JointJ") ?? "" }.Where(j => j.Length > 0).Distinct(StringComparer.Ordinal).ToList();

    private static string? jointsFor;
    private static Dictionary<string, double[]> jointsCache = [];
    private static double? jointsLength; // the file's own length unit, in metres

    /// <summary>Where each joint of the file is: the file's own JOINT COORDINATES (global X, Y, Z), kept with the model.</summary>
    public static Dictionary<string, double[]> Joints(StructuralModel m)
    {
        var at = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
        var kept = Kept(m, "JOINT COORDINATES");
        if (kept.Count == 0 && m.Source is { Program: "sap2000", Original.Length: > 0 } src)
        {
            ReadSource(src.Original);
            // The file's text stays in the file's units while the window shows others: a link's end or a solid's corner of a file in millimetres shown in
            // metres was looked for at a thousand times its place (2027-01-02).
            var k = jointsLength is { } own && ModelUnits.LengthM(m.Units.Length) is { } shown && Math.Abs(own / shown - 1) > 1e-9 ? own / shown : 1;
            return k == 1 ? new(jointsCache, StringComparer.OrdinalIgnoreCase) : jointsCache.ToDictionary(j => j.Key, j => Array.ConvertAll(j.Value, v => ModelUnits.Round(v * k)), StringComparer.OrdinalIgnoreCase);
        }
        return kept.Count > 0 ? Read(kept) : at;
    }

    private static List<string> sprungCache = [];

    /// <summary>The areas ("a|name") and frames ("f|name") that stand on springs, whose joints SAP2000 marks beside results (gap 102, 2027-01-02).</summary>
    public static List<string> OnSprings(StructuralModel m)
    {
        var kept = Sprung(t => Kept(m, t));
        if (kept.Count > 0 || m.Source is not { Program: "sap2000", Original.Length: > 0 } src) return kept;
        ReadSource(src.Original);
        return [.. sprungCache];
    }

    /// <summary>The joints and what stands on springs of the file as it was read, looked up once for a file.</summary>
    private static void ReadSource(string original)
    {
        if (jointsFor == original) return;
        var tables = CsiTableText.Parse(Unpack(original));
        List<Dictionary<string, string>> Of(string table) => tables.FirstOrDefault(t => t.Key.Equals(table, StringComparison.OrdinalIgnoreCase)).Value ?? [];
        jointsCache = Read(Of("JOINT COORDINATES"));
        sprungCache = Sprung(Of);
        jointsLength = Of("PROGRAM CONTROL").FirstOrDefault()?.GetValueOrDefault("CurrUnits")?.Split(',') is [_, var length, ..] ? ModelUnits.LengthM(length) : null;
        jointsFor = original;
    }

    private static List<string> Sprung(Func<string, List<Dictionary<string, string>>> rows) =>
        new[] { ("AREA SPRING ASSIGNMENTS", "Area", "a|"), ("FRAME SPRING ASSIGNMENTS", "Frame", "f|") }.SelectMany(t => rows(t.Item1).Select(r => t.Item3 + r.GetValueOrDefault(t.Item2))).Distinct().ToList();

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
    public static List<Dictionary<string, string>> Rows(StructuralModel m, string kind, string name, string table) =>
        Kept(m, table).Where(r => NameIn(r, table, kind) == name)
            .Select(r => r.Where(kv => !Names(kv.Key, table, kind) && kv.Value.Length > 0).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal)).ToList();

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
            var key = Key(kind);
            var fields = Tables[table].Fields;
            var given = rows.Where(r => r.Values.Any(v => v.Length > 0)).ToList();
            m.Kept ??= new(StringComparer.OrdinalIgnoreCase);
            var list = m.Kept.TryGetValue(KeptKey(table), out var had) ? had : [];
            foreach (var n in names)
            {
                // The file's rows stay where they are and keep their other fields (GUID, Frame, ...): the form's
                // fields are set on them in order; rows beyond the form's go, rows beyond the file's go after the last.
                var mine = list.Where(r => NameIn(r, table, kind) == n).ToList();
                var at = mine.Count > 0 ? list.IndexOf(mine[^1]) + 1 : list.Count;
                for (var i = 0; i < Math.Max(mine.Count, given.Count); i++)
                {
                    if (i >= given.Count) { list.Remove(mine[i]); continue; }
                    var row = i < mine.Count ? mine[i] : new Dictionary<string, string>(StringComparer.Ordinal) { [key] = n };
                    if (ByFrame.Contains(table) && row.ContainsKey("Frame")) // a row of the older shape takes SAP2000's own
                    {
                        var others = row.Where(kv => !Names(kv.Key, table, kind)).ToList();
                        row.Clear();
                        row[key] = n;
                        foreach (var (k, v) in others) row[k] = v;
                    }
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

    /// <summary>The corners of each face of a solid, as SAP2000 26.3 numbers them: faces 1 to 4 around (corners 1 2 5 6,
    /// 2 4 6 8, 3 4 7 8, 1 3 5 7), 5 the bottom (1 2 3 4) and 6 the top (5 6 7 8). Worked back from the 15 face switches of
    /// P24b (pc-captures/sap-forms/P24, 2026-12-17): the only numbering, up to a mirror that gives the same switches, under
    /// which each switch of faces a and b takes a's corners to b and b's to a.</summary>
    public static readonly int[][] Faces = [[1, 2, 5, 6], [2, 4, 6, 8], [3, 4, 7, 8], [1, 3, 5, 7], [1, 2, 3, 4], [5, 6, 7, 8]];

    /// <summary>Assign > Solid > Switch Faces as SAP2000 26.3 does it, for each pair of faces: the old corner each new corner
    /// takes (P24a to P24b, 2026-12-17: 15 one-metre cubes, one per pair, the form's defaults; faces 1 and 3 as P22c).</summary>
    public static readonly IReadOnlyDictionary<(int, int), int[]> SwitchedCorners = new Dictionary<(int, int), int[]>
    {
        [(1, 2)] = [8, 6, 7, 5, 4, 2, 3, 1], [(1, 3)] = [4, 3, 2, 1, 8, 7, 6, 5], [(1, 4)] = [5, 7, 6, 8, 1, 3, 2, 4],
        [(1, 5)] = [2, 1, 6, 5, 4, 3, 8, 7], [(1, 6)] = [8, 7, 4, 3, 6, 5, 2, 1], [(2, 3)] = [5, 7, 6, 8, 1, 3, 2, 4],
        [(2, 4)] = [4, 3, 2, 1, 8, 7, 6, 5], [(2, 5)] = [8, 4, 6, 2, 7, 3, 5, 1], [(2, 6)] = [3, 7, 1, 5, 4, 8, 2, 6],
        [(3, 4)] = [8, 6, 7, 5, 4, 2, 3, 1], [(3, 5)] = [8, 7, 4, 3, 6, 5, 2, 1], [(3, 6)] = [2, 1, 6, 5, 4, 3, 8, 7],
        [(4, 5)] = [3, 7, 1, 5, 4, 8, 2, 6], [(4, 6)] = [8, 4, 6, 2, 7, 3, 5, 1], [(5, 6)] = [7, 8, 5, 6, 3, 4, 1, 2],
    };

    /// <summary>Assign > Solid > Switch Faces as SAP2000 26.3 does it (P22c, P22d, P24b, pc-captures/sap-forms, 2026-12-17):
    /// the corners take the order <see cref="SwitchedCorners"/> gives for the pair. With move (the form's default, P22c)
    /// the surface springs keep their face numbers; without it (P22d) they stay on the same corners, so each takes the
    /// number of the face those corners now make (<see cref="Faces"/>; faces 1 and 3: 1 to 3, 2 to 4).</summary>
    public static void SwitchFaces(StructuralModel m, IReadOnlyCollection<string> names, int a, int b, bool move)
    {
        if (a is < 1 or > 6 || b is < 1 or > 6) throw new ArgumentException("A solid has faces 1 to 6.");
        if (a == b) return;
        var to = SwitchedCorners[(Math.Min(a, b), Math.Max(a, b))];
        int[] from = [0, .. to];
        foreach (var r in Kept(m, Connectivity("solid")).Where(r => names.Contains(r.GetValueOrDefault("Solid") ?? "")))
        {
            var old = Enumerable.Range(1, 8).Select(i => r.GetValueOrDefault("Joint" + i.ToString(CultureInfo.InvariantCulture)) ?? "").ToArray();
            for (var c = 1; c <= 8; c++) r["Joint" + c.ToString(CultureInfo.InvariantCulture)] = old[from[c] - 1];
        }
        if (move) return;
        string Turned(string f)
        {
            if (!int.TryParse(f, NumberStyles.Integer, CultureInfo.InvariantCulture, out var face) || face is < 1 or > 6) return f;
            var corners = Faces[face - 1].Select(c => Array.IndexOf(to, c) + 1).Order().ToArray();
            return (Array.FindIndex(Faces, x => x.Order().SequenceEqual(corners)) + 1).ToString(CultureInfo.InvariantCulture);
        }
        foreach (var r in Kept(m, "Solid Spring Assignments").Where(r => names.Contains(r.GetValueOrDefault("Solid") ?? "")))
            if (r.TryGetValue("Face", out var f)) r["Face"] = Turned(f);
    }

    /// <summary>Edit > Edit Solids > Divide Solids: each solid becomes n1 pieces between its faces 2 and 4, n2 between 1 and 3 and n3 between 5 and 6, cut along
    /// its own edges. Every piece keeps the property, the assignments, the loads and the groups of the solid; a spring or a pressure on a face goes to the pieces on
    /// that face alone. How SAP2000 numbers the pieces is not seen in a save: they get the next free numbers, as a drawn solid does (full test, 2027-01-02).</summary>
    /// <returns>The names of the pieces.</returns>
    public static List<string> Divide(StructuralModel m, IReadOnlyCollection<string> names, int n1, int n2, int n3)
    {
        if (n1 < 1 || n2 < 1 || n3 < 1) throw new ArgumentException("The numbers of solids are whole numbers from 1.");
        var have = List(m).Where(o => o.Kind == "solid").ToDictionary(o => o.Name, o => o.Points, StringComparer.Ordinal);
        if (names.FirstOrDefault(n => !have.ContainsKey(n)) is { } missing) throw new ArgumentException($"There is no solid '{missing}'.");
        var made = new List<string>();
        if (n1 * n2 * n3 == 1) return made;
        foreach (var name in names)
        {
            var c = have[name];
            if (c.Count != 8) throw new ArgumentException($"Solid '{name}' has no eight corners.");
            double[] At(double r, double s, double t) => Enumerable.Range(0, 3).Select(k => Enumerable.Range(0, 8).Sum(i =>
                c[i][k] * ((i & 1) == 1 ? r : 1 - r) * ((i & 2) == 2 ? s : 1 - s) * ((i & 4) == 4 ? t : 1 - t))).ToArray();
            var rows = RowsOf(m, "solid", name);
            var property = rows.First(x => x.Key.Equals("Solid Property Assignments", StringComparison.OrdinalIgnoreCase)).Value[0]["SolidProp"];
            for (var k = 0; k < n3; k++)
                for (var j = 0; j < n2; j++)
                    for (var i = 0; i < n1; i++)
                    {
                        var piece = Draw(m, "solid", Enumerable.Range(0, 8).Select(q => At((i + (q & 1)) / (double)n1, (j + (q >> 1 & 1)) / (double)n2, (k + (q >> 2)) / (double)n3)).ToList(), property);
                        made.Add(piece);
                        // Which faces of the solid (Faces) this piece has a part of.
                        bool On(string? face) => face switch { "1" => j == 0, "2" => i == n1 - 1, "3" => j == n2 - 1, "4" => i == 0, "5" => k == 0, "6" => k == n3 - 1, _ => true };
                        var own = rows.Select(t => (t.Key, Rows: t.Value.Where(r => On(r.GetValueOrDefault("Face"))).Select(r => r.Where(f => f.Key != "Solid").ToDictionary(StringComparer.OrdinalIgnoreCase)).ToList()))
                            .Where(t => t.Rows.Count > 0 && !t.Key.Equals("Solid Property Assignments", StringComparison.OrdinalIgnoreCase)).ToDictionary(t => t.Key, t => t.Rows, StringComparer.OrdinalIgnoreCase);
                        if (own.Count > 0) Set(m, "solid", [piece], own);
                        foreach (var raw in m.Passthrough.Where(r => r.Heading == GroupDefs.Heading))
                            foreach (var l in raw.Lines.Where(l => GroupDefs.IsOther(l) && E2k.E2kText.Tokenize(l) is var t && t[2] == "SOLID" && E2k.E2kText.Unquote(t[3]) == name).ToList())
                                raw.Lines.Insert(raw.Lines.IndexOf(l) + 1, l[..l.LastIndexOf(E2k.E2kText.Quote(name), StringComparison.Ordinal)] + E2k.E2kText.Quote(piece));
                    }
        }
        Delete(m, "solid", names);
        return made;
    }
}
