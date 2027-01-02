using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>An area's own weight, temperature and uniform-to-frame loads and its springs, each a list of records that name the area by its
/// place, as SAP2000 26.3 saved them on P01 by its tables (pc-captures/tonight/results/SAPSAVES26, Q1e, Q1f, Q1g and Q1l, 2026-12-23).</summary>
public sealed partial class SdbEdits
{
    /// <summary>The lists that name an area by place, with the field that does.</summary>
    static readonly (string List, string Area)[] AreaLists =
        [("AreaUniformLoads", "Area"), ("AreaPressureLoads", "Area"), ("AreaModifiers", "Area"), ("AreaMasses", "Area"), ("AreaMeshes", "Area"), ("AreaGravityLoads", "Frame"), ("AreaTemperatureLoads", "Frame"), ("AreaUniformToFrameLoads", "Area"),
         ("AreaPorePressureLoads", "Object"), ("AreaStrainLoads", "Frame"), ("AreaRotateLoads", "Area"), ("AreaWindLoads", "Area"), ("AreaSprings", "Solid")];

    /// <summary>An area temperature load's type by its number, and the column that holds its value: 1 is the uniform one (Q1f), 3 the gradient
    /// along local axis 3, the number AreaObj.SetLoadTemperature gives it (not in a save).</summary>
    internal static (string Type, string Field)? AreaTemperature(long kind) => kind switch { 1 => ("Temperature", "Temp"), 3 => ("Gradient", "TempGrad3"), _ => null };

    /// <summary>How an area's uniform load goes to its frames, by its number from 1 (Q1g).</summary>
    internal static readonly string[] ToFrameWays = ["One way", "Two way"];

    /// <summary>An area spring's directions of resistance by their number from 1.</summary>
    internal static readonly string[] SpringTypes = ["Tension and Compression", "Compression Only", "Tension Only"];

    /// <summary>An area's strains by their number from 1, and the column that holds the value: CK2-loads showed the first three, the bending ones have
    /// the numbers AreaObj.SetLoadStrain gives them.</summary>
    internal static readonly (string Word, string Field)[] AreaStrains = [("Strain11", "Strain"), ("Strain22", "Strain"), ("Strain12", "Strain"), ("Curvature11", "Curvature"), ("Curvature22", "Curvature"), ("Curvature12", "Curvature")];

    /// <summary>The faces of an area a surface pressure is on by their number, the ones AreaObj.SetLoadSurfacePressure gives them: its bottom, its top and its
    /// edges (RSK2, saved by SAP2000 26.3, 2027-01-01; until then only the bottom was read, and none was written: four of the Underground Concrete templates
    /// could not be saved).</summary>
    internal static readonly (long Number, string Word)[] PressureFaces = [(-1, "Bottom"), (-2, "Top"), (1, "1"), (2, "2"), (3, "3"), (4, "4")];

    /// <summary>An area's surface pressure, strain, rotate, wind pressure coefficient or pore pressure load, as SAP2000 26.3 saved one of each (CK2-loads, 2026-12-31): the last
    /// of its list. A wind load that goes to the joints is the only one seen; another way, or a direction of its own, is refused.</summary>
    public void AddAreaOther(string area, string list, IReadOnlyDictionary<string, string> row)
    {
        Unlocked();
        string S(string k) => row.GetValueOrDefault(k) ?? "";
        double D(string k) => E2k.E2kText.TryNumber(S(k), out var v) ? v : S(k).Length == 0 ? 0 : throw Refused($"area {area}: {k} {S(k)}, which is not a number");
        var areas = List("Areas");
        var place = areas.IndexOf(Find(areas, AName, area, "area", "S_AREAOBJECTS", 8)) + 1;
        var (record, version, field, what) = list switch
        {
            "AreaStrainLoads" => ("TYFSLoad", 1, "Frame", "strain load"), "AreaRotateLoads" => ("TYRtLoad", 1, "Area", "rotate load"),
            "AreaWindLoads" => ("TYShWPLoad", 2, "Area", "wind pressure coefficient"), "AreaPorePressureLoads" => ("TYPPLoad", 1, "Object", "pore pressure"), "AreaPressureLoads" => ("TYSPLoad", 1, "Area", "surface pressure"), _ => throw Refused($"area {area}: a load of {list}"),
        };
        var r = Blank(record, version);
        r.Items![0].Number = 1;
        r.Field(field)!.Number = place;
        r.Field(list == "AreaStrainLoads" ? "Pattern" : "LoadPattern")!.Number = PatternPlace1(S("LoadPat"));
        switch (list)
        {
            case "AreaStrainLoads":
                var which = Array.FindIndex(AreaStrains, x => x.Word == S("Component"));
                if (which < 0) throw Refused($"area {area}: a strain load of component {S("Component")}");
                r.Field("Component")!.Number = which + 1;
                SetDouble(r.Field("Value")!, D(AreaStrains[which].Field));
                r.Field("JtPattern")!.Number = JointPatternPlace(S("JtPattern"));
                break;
            case "AreaRotateLoads": SetDouble(r.Field("AngularVel")!, D("AngularVel")); break;
            case "AreaPorePressureLoads" or "AreaPressureLoads":
                if (list == "AreaPressureLoads") r.Field("Face")!.Number = Array.Find(PressureFaces, f => f.Word.Equals(S("Face"), StringComparison.OrdinalIgnoreCase)) is { Word: not null } face ? face.Number : throw Refused($"area {area}: a pressure on face {S("Face")}");
                SetDouble(r.Field("Pressure")!, D("Pressure"));
                r.Field("JointPattern")!.Number = JointPatternPlace(S("JtPattern"));
                break;
            default:
                if (S("DistType") is not ("" or "To Joints") || D("XComponent") != 0 || D("YComponent") != 0 || D("ZComponent") != 0) throw Refused($"area {area}: a wind pressure coefficient that does not go to the joints");
                SetDouble(r.Field("Cp")!, D("Cp"));
                r.Field("Windward")!.Number = S("Windward").Equals("No", StringComparison.OrdinalIgnoreCase) ? 2 : 1;
                r.Field("DistType")!.Number = 1;
                if (r.Items[9].Items is not { Count: 4 }) Fill(r.Items[9], [.. Enumerable.Range(0, 4).Select(_ => new Value { Kind = Kind.Double, Bytes = new byte[8] })]);
                break;
        }
        Append(list, r, field, place, "an area's " + what, atEnd: true);
    }

    static void Emptied(Value holder)
    {
        if (holder.Items is { Count: > 0 }) Count(holder); else { holder.Items = null; holder.Rows = holder.Columns = 0; }
    }

    /// <summary>After an area went from its place: its records go, and those of later areas name a place one lower.</summary>
    void AreaListsAfter(long place)
    {
        foreach (var (list, field) in AreaLists)
        {
            if (root.Field(list) is not { Items: { } records } holder) continue;
            records.RemoveAll(r => r.Field(field)?.Number == place);
            foreach (var r in records) if (r.Field(field) is { } at && at.Number > place) at.Number--;
            Emptied(holder);
        }
    }

    /// <summary>Takes an area's records of one list out.</summary>
    public void ClearAreaList(string area, string list)
    {
        Unlocked();
        var field = AreaLists.First(x => x.List == list).Area;
        var place = AreaPlace(area);
        if (root.Field(list) is not { Items: { } records } holder || records.RemoveAll(r => r.Field(field)?.Number == place) == 0) return;
        Emptied(holder);
    }

    /// <summary>An area gravity load (Q1e: area 63 in the pattern Q-P, 0.1, 0.2 and -1.3; Q6g the same in another system): a frame's gravity record with the area's place.</summary>
    public void AddAreaGravity(string area, string pattern, double x, double y, double z, string system = "GLOBAL")
    {
        Unlocked();
        var r = Blank("TYGLoad", 1);
        r.Items![0].Number = 1;
        var place = AreaPlace(area);
        r.Field("Frame")!.Number = place;
        r.Field("Pattern")!.Number = PatternPlace1(pattern);
        r.Field("CoordSys")!.Number = LoadSystem(4, system);
        SetDouble(r.Field("X")!, x);
        SetDouble(r.Field("Y")!, y);
        SetDouble(r.Field("Z")!, z);
        Append("AreaGravityLoads", r, "Frame", place, "an area gravity load", atEnd: true);
    }

    /// <summary>An area temperature load, uniform or a gradient through the thickness, by a joint pattern or by none (Q1f: 15 on area 63 in
    /// Q-P, by none; Q6e: gradients of 3 by none and 4 by a pattern, 16 by another).</summary>
    public void AddAreaTemperature(string area, string pattern, double value, string type, string? jointPattern)
    {
        Unlocked();
        var kind = type.Equals("Temperature", StringComparison.OrdinalIgnoreCase) ? 1 : type.Equals("Gradient", StringComparison.OrdinalIgnoreCase) ? 3 : throw Refused($"a temperature load of type {type} on area {area}");
        var r = Blank("TYTLoad", 1);
        var f = r.Items!;
        f[0].Number = 1;
        var place = AreaPlace(area);
        r.Field("Frame")!.Number = place;
        f[2].Number = PatternPlace1(pattern);
        f[4].Number = kind;
        SetDouble(f[5], value);
        var by = JointPatternPlace(jointPattern);
        SetBytes(f[6], 0, BitConverter.GetBytes(by));
        Append("AreaTemperatureLoads", r, "Frame", place, "an area temperature load", atEnd: true);
    }

    /// <summary>A joint pattern's place from 1, 0 for none.</summary>
    int JointPatternPlace(string? name)
    {
        if (name is null or "" || name.Equals("None", StringComparison.OrdinalIgnoreCase)) return 0;
        var at = List("JointPatterns").FindIndex(x => x.Field("Name")?.Text is { } n && n.Equals(name, StringComparison.OrdinalIgnoreCase));
        return at < 0 ? throw new InvalidDataException($"The model has no joint pattern {name}.") : at + 1;
    }

    /// <summary>A uniform load of an area carried to the frames on its edges, one way or two way (Q1g: 2 along gravity on area 63 in Q-P, two
    /// way; 3 along X on area 64 in DEAD, one way; Q6g: Y of another system, projected X, projected gravity and the area's axis 3): a uniform load's record with the way after the value. Its directions are a uniform load's.</summary>
    public void AddAreaToFrame(string area, string pattern, double value, long direction, string distribution, string system = "GLOBAL")
    {
        Unlocked();
        var way = Array.FindIndex(ToFrameWays, w => w.Equals(distribution, StringComparison.OrdinalIgnoreCase)) + 1;
        if (way == 0) throw Refused($"a uniform to frame load on area {area} distributed {distribution}");
        var r = Blank("TYShUFLoad", 1);
        r.Items![0].Number = 1;
        r.Items[1].Number = LoadSystem(direction, system);
        var place = AreaPlace(area);
        r.Field("Area")!.Number = place;
        r.Field("Pattern")!.Number = PatternPlace1(pattern);
        r.Field("Direction")!.Number = direction;
        SetDouble(r.Field("Value")!, value);
        r.Field("DistType")!.Number = way;
        Append("AreaUniformToFrameLoads", r, "Area", place, "a uniform to frame load", atEnd: true);
    }

    /// <summary>The words for which way an area spring pulls, in the order its record numbers them: along an axis of the area,
    /// normal to its face, along a vector.</summary>
    internal static readonly string[] SpringDirections = ["Object Axes", "Normal To Face", "User Vector"];

    /// <summary>A spring on a face of an area: simple, or a link property's, along the face's normal, one of the area's axes or a vector
    /// (Q1l: compression only inward from the bottom of area 62, tension and compression outward from the top of 63;
    /// Q6b to Q6d, 2026-12-23: each of the others, by AreaObj.SetSpring).</summary>
    public void AddAreaSpring(string area, IReadOnlyDictionary<string, string> row)
    {
        Unlocked();
        var place = AreaPlace(area);
        var r = Spring($"area {area}", row, List("Areas")[place - 1].Items![AJoints].Items?.Count ?? 0, Blank("TYSSpring", 1));
        r.Field("Solid")!.Number = place;
        Append("AreaSprings", r, "Solid", place, "an area spring", atEnd: true);
    }

    /// <summary>A spring's record as its row says, for an area or a solid (one record for both), into the blank one given.</summary>
    Value Spring(string what, IReadOnlyDictionary<string, string> row, int faces, Value r)
    {
        var solid = what.StartsWith("solid", StringComparison.Ordinal);
        string S(string k) => row.GetValueOrDefault(k) ?? "";
        double D(string k) => double.TryParse(S(k), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0;
        InvalidDataException Unknown(string said) => new($"A spring on {what} says {said}, which SAP2000 does not know ({string.Join(" ", row.Select(kv => kv.Key + "=" + kv.Value))}).");
        var linked = S("Type") == "Link Property";
        if (!linked && S("Type") != "Simple") throw Unknown($"Type {S("Type")}");
        var kind = linked ? 0 : Array.FindIndex(SpringTypes, t => t.Equals(S("SimpleType"), StringComparison.OrdinalIgnoreCase)) + 1;
        if (!linked && kind == 0) throw Unknown($"SimpleType {S("SimpleType")}");
        long face = S("Face") switch { "Bottom" => -1, "Top" => -2, var n => long.TryParse(n, out var edge) && edge >= 1 ? edge : 0 };
        if (face == 0) throw Unknown($"Face {S("Face")}");
        var way = Array.FindIndex(SpringDirections, t => t.Equals(S("Dir1Type"), StringComparison.OrdinalIgnoreCase)) + 1;
        if (way == 0) throw Unknown($"Dir1Type {S("Dir1Type")}");
        long axis = 0;
        if (way == 1 && (!long.TryParse(S("Dir"), out axis) || Math.Abs(axis) is < 1 or > 3)) throw Unknown($"Dir {S("Dir")}");
        if (face > faces || solid && face < 1) throw new InvalidDataException(solid ? $"A solid has faces 1 to 6, not {S("Face")} ({what})." : $"{char.ToUpperInvariant(what[0])}{what[1..]} has no edge {face}.");
        var link = 0;
        if (linked && (link = (root.Field("LinkProperties")?.Items ?? []).FindIndex(l => l.Field("Name")?.Text == S("LinkProp")) + 1) == 0) throw new InvalidDataException($"The model has no link property {S("LinkProp")}.");
        r.Items![0].Number = 1;
        r.Field("Type")!.Number = linked ? 2 : 1;
        r.Field("LocalOneType")!.Number = way;
        if (!solid || way == 1) r.Items![8].Number = axis;
        if (!solid || linked) r.Items![SpringLink].Number = link;
        // As Q1l's table import has them: the axis 2, the area's own axes and the vector along Y, which only the other directions use.
        if (way == 2 && !linked && !solid) { r.Items[8].Number = 2; r.Items[SpringSystem].Number = -1; SetDouble(r.Field("VecY")!, 1); }
        r.Items![3].Number = kind;
        SetDouble(r.Field("Stiffness")!, linked ? 0 : D("Stiffness"));
        r.Field("Face")!.Number = face;
        r.Field("Outward")!.Number = way == 2 && S("NormalDir").Equals("Outward", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        if (way == 3)
        {
            r.Items[SpringSystem].Number = S("CoordSys") is "" or "Local" or SpringLocal ? -1 : SystemPlace(S("CoordSys"));
            foreach (var v in new[] { "VecX", "VecY", "VecZ" }) SetDouble(r.Field(v)!, D(v));
            if (D("VecX") == 0 && D("VecY") == 0 && D("VecZ") == 0) throw new InvalidDataException($"The spring on {what} is along a vector of no length.");
        }
        if (linked) SetDouble(r.Field("Angle")!, D("Axis2Angle"));
        return r;
    }

    /// <summary>Where a spring's record keeps its link property's place (0 for none) and the place of the system its vector is in (-1 the
    /// area's own axes). Q6b and Q6d: the layout's name for the second, LinkProp, was a guess from springs that had neither.</summary>
    internal const int SpringLink = 5, SpringSystem = 10;

    /// <summary>SAP2000's word for a spring's vector in the area's own axes (Q6d).</summary>
    internal const string SpringLocal = "Object Local";

    /// <summary>True for a spring by the link property at a place: a simple one can keep a number there that means nothing (P22b's solid spring, 3).</summary>
    static bool ByLink(Value spring) => spring.Field("Type")!.Number == 2;

    const int AEdgeReleases = 6;

    /// <summary>What an area's edge can let go, in the order its record keeps them, and the column its spring is in: the in-plane shear and
    /// direct force, the bending moment, the out-of-plane shear and the twisting moment (Q3b, Q3b2, 2026-12-23).</summary>
    internal static readonly (string Name, string Spring)[] EdgeReleases = [("Direct", "StiffTrans"), ("In-plane", "StiffTrans"), ("Moment", "StiffRot"), ("Out-of-plane", "StiffTrans"), ("Twisting", "StiffRot")];

    /// <summary>Gives an area's edges their releases, all others let nothing go (Q3b on P01: the moment on edge 1 of area 62, with a spring of
    /// 1500 on edge 3 of area 63; Q3b2: the out-of-plane shear and the twisting moment of others). The area has a record an edge.</summary>
    public void SetEdgeReleases(string area, IReadOnlyList<(int Edge, string Released, double Spring)> releases)
    {
        Unlocked();
        var edges = Find(List("Areas"), AName, area, "area", "S_AREAOBJECTS", 8).Items![AEdgeReleases].Items ?? [];
        if (edges.Any(r => !Is(r, "ShellEdgeRelease", 1) || r.Items is not [_, { Items.Count: 5 }, { Items.Count: 5 }])) throw Refused($"the edge releases of area {area}, whose records no save shows");
        foreach (var r in edges)
        {
            r.Items![0].Number = 0;
            foreach (var on in r.Items[1].Items!) on.Number = 0;
            foreach (var spring in r.Items[2].Items!) SetDouble(spring, 0);
        }
        foreach (var (edge, released, spring) in releases)
        {
            var at = Array.FindIndex(EdgeReleases, x => x.Name.Equals(released, StringComparison.OrdinalIgnoreCase));
            if (at < 0) throw Refused($"a release of {released} on area {area}");
            if (edge < 1 || edge > edges.Count) throw new InvalidDataException($"Area {area} has no edge {edge}.");
            var r = edges[edge - 1].Items!;
            r[0].Number = 1;
            r[1].Items![at].Number = 1;
            SetDouble(r[2].Items![at], spring);
        }
    }
}
