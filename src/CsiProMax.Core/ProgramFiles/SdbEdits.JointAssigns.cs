using System.Buffers.Binary;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Assign > Joint: added mass by weight, local axes by angles, merge number and joint patterns (Ahmed 2026-12-23). Each is as SAP2000
/// 26.3 saved it on joint 52 of the pile model: Q1p the weights, Q1q the angles, Q1r the merge number, Q1s the values of two joint patterns.
/// A mass and a joint pattern value are records of their own that name the joint by its place; the angles and the merge number are in the joint.
/// </summary>
public sealed partial class SdbEdits
{
    /// <summary>SAP2000's word for a joint mass in the joint's own axes; its springs say Local (its export of 2026-12-31).</summary>
    internal const string MassLocal = "Joint Local";
    internal const string MassTable = "JOINT ADDED MASS ASSIGNMENTS", MassByWeightTable = "JOINT ADDED MASS BY WEIGHT ASSIGNMENTS",
        JointAxesTable = "JOINT LOCAL AXES ASSIGNMENTS 1 - TYPICAL", MergeTable = "JOINT MERGE NUMBER ASSIGNMENTS", PatternValueTable = "JOINT PATTERN ASSIGNMENTS",
        PanelZoneTable = "JOINT PANEL ZONE ASSIGNMENTS";

    /// <summary>A joint's angles A, B and C and how they are given (field 22), its two axes tables, and the block whose last four bytes are its merge number.</summary>
    const int JAngles = 22, JAxes = 26, JAxes2 = 27, JTail = 33, MergeAt = 33;

    /// <summary>The lists whose records name a joint in Point and are its own assignments.</summary>
    static readonly string[] JointAssignLists = ["JointMasses", "JointSprings", "JointPatternValues", "JointPanelZones"];

    internal static string[] MassFields(bool byWeight) => byWeight ? ["Weight1", "Weight2", "Weight3", "WMI1", "WMI2", "WMI3"] : ["Mass1", "Mass2", "Mass3", "MMI1", "MMI2", "MMI3"];

    internal static bool IsJoint(Value v) => Is(v, "S_POINTOBJECTS", 3) && v.Items![JAngles].Bytes is { Length: 28 } && v.Items[JTail].Bytes is { Length: 37 };

    /// <summary>A joint's angles about its axes 3, 2 and 1, in degrees, and whether its axes are given another way (the advanced form).</summary>
    internal static (double A, double B, double C, bool Advanced) JointAngles(Value joint)
    {
        var b = joint.Items![JAngles].Bytes;
        return (BitConverter.ToDouble(b, 0), BitConverter.ToDouble(b, 8), BitConverter.ToDouble(b, 16), BitConverter.ToInt32(b, 24) != 0);
    }

    internal static int MergeNumber(Value joint) => BitConverter.ToInt32(joint.Items![JTail].Bytes, MergeAt);

    /// <summary>A mass record's coordinate system (its place, -1 the joint's own) and kind: 0 mass (x053), 1 weight (Q1p).</summary>
    internal static (int System, int Kind) MassKind(Value mass) => (BitConverter.ToInt32(mass.Items![3].Bytes, 0), BitConverter.ToInt32(mass.Items[3].Bytes, 4));

    Value JointRecord(string joint)
    {
        var p = Find(List("Points"), JName, joint, "joint", "S_POINTOBJECTS", 3);
        return IsJoint(p) ? p : throw NoTemplate("a joint's own assignments");
    }

    /// <summary>A joint's axes by rows X, Y, Z and columns axis 1, 2, 3: turned by A about axis 3, then by B about the new axis 2, then by C about
    /// the new axis 1 (Q1q: 17, 18 and 19 degrees).</summary>
    internal static double[] JointAxes(double a, double b, double c)
    {
        static (double S, double C) Turn(double degrees) => degrees == 0 ? (0, 1) : Math.SinCos(degrees * Math.PI / 180);
        var ((sa, ca), (sb, cb), (sc, cc)) = (Turn(a), Turn(b), Turn(c));
        return [ca * cb, ca * sb * sc - sa * cc, ca * sb * cc + sa * sc,
            sa * cb, sa * sb * sc + ca * cc, sa * sb * cc - ca * sc,
            -sb + 0.0, cb * sc, cb * cc];
    }

    /// <summary>Turns a joint's local axes by its angles A, B and C (0, 0, 0 puts them back).</summary>
    public void SetJointAxes(string joint, double a, double b, double c)
    {
        Unlocked();
        var p = JointRecord(joint);
        if (JointAngles(p).Advanced) throw Refused($"joint {joint}'s local axes, which are given by the advanced form");
        var bytes = new byte[24];
        BinaryPrimitives.WriteDoubleLittleEndian(bytes, a);
        BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(8), b);
        BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(16), c);
        SetBytes(p.Items![JAngles], 0, bytes);
        var axes = JointAxes(a, b, c);
        SetAxes(p.Items[JAxes], axes);
        SetAxes(p.Items[JAxes2], axes);
    }

    /// <summary>Gives a joint its merge number: joints of different numbers are never merged (0 is every joint's own).</summary>
    public void SetMergeNumber(string joint, int number)
    {
        Unlocked();
        SetBytes(JointRecord(joint).Items![JTail], MergeAt, BitConverter.GetBytes(number));
    }

    /// <summary>A new joint is a copy of another one: it has neither that one's turned axes nor its merge number.</summary>
    static void NoJointAssigns(Value joint)
    {
        if (!IsJoint(joint)) return;
        if (MergeNumber(joint) != 0) SetBytes(joint.Items![JTail], MergeAt, new byte[4]);
        if (JointAngles(joint) is (0, 0, 0, false)) return;
        if (JointAngles(joint).Advanced) throw Refused("a new joint in a model whose last joint has advanced local axes");
        SetBytes(joint.Items![JAngles], 0, new byte[24]);
        SetAxes(joint.Items[JAxes], JointAxes(0, 0, 0));
        SetAxes(joint.Items[JAxes2], JointAxes(0, 0, 0));
    }

    internal const string SpringTable = "JOINT SPRING ASSIGNMENTS 1 - UNCOUPLED", CoupledSpringTable = "JOINT SPRING ASSIGNMENTS 2 - COUPLED";

    /// <summary>The columns of the coupled table, which are the record's 21 numbers in their order, and the places of the uncoupled six.</summary>
    internal static readonly string[] SpringFields = ["U1", "U1U2", "U2", "U1U3", "U2U3", "U3", "U1R1", "U2R1", "U3R1", "R1", "U1R2", "U2R2", "U3R2", "R1R2", "R2", "U1R3", "U2R3", "U3R3", "R1R3", "R2R3", "R3"];
    internal static readonly int[] SpringDiagonal = [0, 2, 5, 9, 14, 20];

    /// <summary>Gives a joint its springs, the 21 numbers of SpringFields, in GLOBAL or its own axes; null takes them off. A joint has one record.</summary>
    public void SetJointSprings(string joint, bool local, double[]? all)
    {
        Unlocked();
        var place = PointPlace(joint);
        var had = root.Field("JointSprings")?.Items?.Find(s => s.Field("Point")?.Number == place);
        if (all is null)
        {
            TakeOut("JointSprings", had ?? throw new InvalidDataException($"Joint {joint} has no springs."));
            return;
        }
        if (had is null) { AddJointSprings(joint, [.. SpringDiagonal.Select(k => all[k])]); had = root.Field("JointSprings")!.Items!.Find(s => s.Field("Point")?.Number == place)!; }
        SetDoubles(had.Field("Springs")!, all);
        had.Items![3].Number = local ? -1 : 1;
        if (local) NotProven($"joint {joint}'s springs in its own axes");
        if (Enumerable.Range(0, 21).Any(k => !SpringDiagonal.Contains(k) && all[k] != 0)) NotProven($"joint {joint}'s coupled springs");
    }

    /// <summary>Gives a joint its added mass, by mass or by weight, in GLOBAL or its own axes; null takes it off. A joint has one record.</summary>
    public void SetJointMass(string joint, bool byWeight, bool local, double[]? six)
    {
        Unlocked();
        var place = PointPlace(joint);
        var list = root.Field("JointMasses") ?? throw NoTemplate("joint masses");
        var had = list.Items?.Find(m => m.Field("Point")?.Number == place);
        if (had is not null && (!Is(had, "TYMass", 1) || MassKind(had).Kind != (byWeight ? 1 : 0)))
            throw Refused($"joint {joint}'s added mass {(byWeight ? "by weight" : "by mass")}, which it already has in another way");
        if (six is null)
        {
            if (had is null) throw new InvalidDataException($"Joint {joint} has no added mass.");
            TakeOut("JointMasses", had);
            return;
        }
        if (had is null) { AddJointMass(joint, six); had = list.Items!.Find(m => m.Field("Point")?.Number == place)!; }
        else SetDoubles(had.Field("Mass")!, six);
        SetBytes(had.Items![3], 0, BitConverter.GetBytes(local ? -1 : 1));
        SetBytes(had.Items[3], 4, BitConverter.GetBytes(byWeight ? 1 : 0));
        if (local) NotProven($"joint {joint}'s added mass in its own axes");
    }

    /// <summary>Gives a joint its value of a joint pattern; null takes it off.</summary>
    public void SetPatternValue(string joint, string pattern, double? value)
    {
        Unlocked();
        var place = PointPlace(joint);
        var by = List("JointPatterns").FindIndex(p => p.Field("Name")?.Text.Equals(pattern, StringComparison.OrdinalIgnoreCase) == true) + 1;
        if (by == 0) throw Refused($"joint {joint}'s value of joint pattern {pattern}, which the model has not");
        var list = List("JointPatternValues", create: true);
        var had = list.Find(v => v.Field("Point")?.Number == place && v.Field("Pattern")?.Number == by);
        if (value is not { } given)
        {
            if (had is null) throw new InvalidDataException($"Joint {joint} has no value of joint pattern {pattern}.");
            TakeOut("JointPatternValues", had);
            return;
        }
        if (had is null)
        {
            had = Blank("TYPJoint", 1);
            had.Items![0].Number = 1;
            had.Field("Point")!.Number = place;
            had.Field("Pattern")!.Number = by;
            list.Add(had);
            Recount("JointPatternValues");
        }
        SetDouble(had.Field("Value")!, given);
    }

    /// <summary>A panel zone's own fields as SAP2000 exports them (Q3c, Q3c2 and Q4p, joints 52 to 61): elastic from the column, with a doubler plate or
    /// without, by its two stiffnesses, or from a link property. Null for a kind no save shows.</summary>
    internal static List<(string Field, string Value)>? PanelZoneRow(Value zone, Func<long, string?> link)
    {
        if (!Is(zone, "TYPanelZone", 1) || zone.Items![5].Bytes.Any(b => b != 0)) return null;
        var (source, connect, axes) = (zone.Field("Source")!.Number, zone.Field("Connect")!.Number, zone.Field("AxesFrom")!.Number);
        if (source is not (1 or 2 or 3 or 4) || connect is not (1 or 2) || axes is not (1 or 2)) return null;
        List<(string, string)> row = [("PZFrom", source switch { 3 => "User", 4 => "Link", _ => "Elastic" })];
        if (source == 2) row.Add(("DoublerPl", N(zone.Field("Doubler")!.Double)));
        if (source == 3) row.AddRange([("MajorStiff", N(zone.Field("Major")!.Double)), ("MinorStiff", N(zone.Field("Minor")!.Double))]);
        if (source == 4) row.Add(("PZLink", link(zone.Field("LinkProperty")!.Number) ?? ""));
        row.AddRange([("PZConnect", connect == 2 ? "Braces to Other Objects" : "Beams to Other Objects"), ("AxesFrom", axes == 2 ? "User" : "Column")]);
        if (axes == 2) row.Add(("PZAxesAngle", N(zone.Field("Angle")!.Double)));
        return row;
    }

    /// <summary>A panel zone as its form gives it: a link property, or two stiffnesses, or else the column with a doubler plate (0 none); what it connects;
    /// the angle of its own axes, null for the column's.</summary>
    public sealed record PanelZone(string? Link, (double Major, double Minor)? Springs, double Doubler, bool Braces, double? Angle);

    /// <summary>Gives a joint its panel zone.</summary>
    public void SetPanelZone(string joint, PanelZone zone)
    {
        Unlocked();
        var place = PointPlace(joint);
        var property = zone.Link is null ? 0 : List("LinkProperties").FindIndex(l => l.Field("Name")?.Text.Equals(zone.Link, StringComparison.OrdinalIgnoreCase) == true) + 1;
        if (zone.Link is not null && property == 0) throw Refused($"joint {joint}'s panel zone from link property {zone.Link}, which the model has not");
        var had = List("JointPanelZones", create: true).Find(z => z.Field("Point")?.Number == place);
        if (had is null)
        {
            had = Blank("TYPanelZone", 1);
            (had.Items![0].Number, had.Field("Point")!.Number) = (1, place);
            Append("JointPanelZones", had, "Point", place, "a panel zone");
        }
        had.Field("Connect")!.Number = zone.Braces ? 2 : 1;
        had.Field("AxesFrom")!.Number = zone.Angle is null ? 1 : 2;
        SetDouble(had.Field("Angle")!, zone.Angle ?? 0);
        had.Field("Source")!.Number = property > 0 ? 4 : zone.Springs is not null ? 3 : zone.Doubler == 0 ? 1 : 2;
        SetDouble(had.Field("Doubler")!, property > 0 || zone.Springs is not null ? 0 : zone.Doubler);
        SetDouble(had.Field("Major")!, property > 0 ? 0 : zone.Springs?.Major ?? 0);
        SetDouble(had.Field("Minor")!, property > 0 ? 0 : zone.Springs?.Minor ?? 0);
        had.Field("LinkProperty")!.Number = property;
        if (zone.Angle is not null && property == 0) NotProven($"joint {joint}'s panel zone with axes of its own and no link property");
    }

    /// <summary>After a link property went: panel zones name later ones one place down. One a panel zone uses is refused.</summary>
    void PanelZonesAfterLink(int place, string what)
    {
        var zones = (root.Field("JointPanelZones")?.Items ?? []).Where(z => z.Field("LinkProperty")?.Number >= place).ToList();
        if (zones.Find(z => z.Field("LinkProperty")!.Number == place) is { } used) throw Refused($"deleting {what}, which joint {PointName(used.Field("Point")!.Number)}'s panel zone uses");
        if (zones.Count > 0) NotProven($"{what} deleted before one that a panel zone uses");
        foreach (var z in zones) z.Field("LinkProperty")!.Number--;
    }

    /// <summary>Takes a joint's panel zone off.</summary>
    public void DeletePanelZone(string joint)
    {
        Unlocked();
        var place = PointPlace(joint);
        TakeOut("JointPanelZones", List("JointPanelZones").Find(z => z.Field("Point")?.Number == place) ?? throw new InvalidDataException($"Joint {joint} has no panel zone."));
    }

    /// <summary>Takes one record out of a list; an empty list is as in a file that never had one (Q1p's mass taken off is Q1o, Q1s's values Q1r).</summary>
    void TakeOut(string listName, Value record)
    {
        var list = root.Field(listName)!;
        list.Items!.Remove(record);
        if (list.Items.Count == 0) { list.Items = null; list.Rows = list.Columns = 0; } else Count(list);
    }

    /// <summary>After a joint went: its masses, springs and joint pattern values with it, and later joints' one place down.</summary>
    void JointAssignsAfter(int place)
    {
        foreach (var name in JointAssignLists)
        {
            if (root.Field(name) is not { Items: { } items } list) continue;
            if (items.Exists(r => r.Field("Point")?.Number >= place)) NotProven("a joint deleted at or before one with an added mass, springs, a panel zone or a joint pattern value");
            items.RemoveAll(r => r.Field("Point")?.Number == place);
            foreach (var r in items) if (r.Field("Point") is { } p && p.Number > place) p.Number--;
            if (items.Count == 0) { list.Items = null; list.Rows = list.Columns = 0; } else Count(list);
        }
    }

    /// <summary>After a joint pattern went: the values of later ones name it one place down. One with values of its own is refused.</summary>
    void PatternValuesAfter(string pattern, int place)
    {
        var values = root.Field("JointPatternValues")?.Items ?? [];
        if (values.Exists(v => v.Field("Pattern")?.Number == place)) throw Refused($"deleting joint pattern {pattern}, which joints have values of");
        if (values.Exists(v => v.Field("Pattern")?.Number > place)) NotProven($"joint pattern {pattern} deleted before one that joints have values of");
        foreach (var v in values) if (v.Field("Pattern") is { } by && by.Number > place) by.Number--;
    }
}
