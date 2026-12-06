using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>Draw/Edit General Reference Line, as SAP2000 26.3 saved it through the General Reference Line tables
/// (sap-kinds-am R01: BTN REF from (1, 28.755) to (6, 28.755); sap-kind-cd R03 a third plan point (6, 33.755), R04 an
/// elevation point at Z 2; Ahmed's PC, 2026-12-06).</summary>
public sealed partial class SdbEdits
{
    /// <summary>The developed elevation SAP2000 made beside R01's line: its type 5, the plan points, their count.</summary>
    static readonly byte[] ReferenceElevationSeed = Convert.FromHexString("010C444556454C4556415252415901000000010742544E205245460500000001000000000102000000000000000000F03F00000000000018400102000000E17A14AE47C13C40E17A14AE47C13C4002000000010000000400000000000000000000000103000000000000000000F03F0000000000000000000000000000F03F010A00000001010101010101010101010C444953504C4159415252415902000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000103000000000000000000000000000000000000000000000000000000010300000000000000000000000000000000000000000000000000000001030000000000000000000000000000000000000000000000000000000103000000000000000000000000000000000000000000000000000000010300000000000000000000000000000000000000000000000000000000000000000000000103000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000011D535F4C6F61645061747465726E4F626A65637441737369676E446174610200000000000000FEFFFFFF0100000001000000000001000000000100000000010000000001000000000000010000000000010000000100000000010000000000000100000000010000000000000100010000000A00000000010000000A00000003000000000001000000FEFFFFFF0001000000000100000000010000000001000000000001000000010000000000010000000100000000010000000001000000000100000000");

    /// <summary>R01's line: two plan points, two elevation points, their discretized and drawing points, 3 and 5,
    /// its length, Magenta, visible.</summary>
    static readonly byte[] ReferenceLineSeed = Convert.FromHexString("010C535F47656E5265664C696E6501000000010742544E2052454601000000070000000200000001020000000117535F47656E5265664C696E65446566696E65506F696E7401000000000000000000F03FE17A14AE47C13C40000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000010A000000000000000000000000000117535F47656E5265664C696E65446566696E65506F696E74010000000000000000001840E17A14AE47C13C40000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000010A000000000000000000000000000200000001020000000117535F47656E5265664C696E65446566696E65506F696E740100000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000010A000000000000000000000000000117535F47656E5265664C696E65446566696E65506F696E740100000000000000000000000000000000000000000000000000000000000000000014400000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000010A000000000000000000000000000200000001020000000115535F47656E5265664C696E6544697363506F696E7401000000000000000000F03FE17A14AE47C13C40000000000000000000000000000000000115535F47656E5265664C696E6544697363506F696E74010000000000000000001840E17A14AE47C13C40000000000000000000000000000014400200000001020000000115535F47656E5265664C696E6544697363506F696E740100000000000000000000000000000000000000000000000000000000000000000000000115535F47656E5265664C696E6544697363506F696E740100000000000000000000000000000000000000000000000000000000000000000014400200000001020000000118535F47656E5265664C696E6544726177696E67506F696E7401000000000000000000F03FE17A14AE47C13C40000000000000000000000000000000000000000000000000010A000000000000000000000000000118535F47656E5265664C696E6544726177696E67506F696E74010000000000000000001840E17A14AE47C13C40000000000000000000000000000014400000000000000000010A0000000000000000000000000000000000000008400000000000001440000000000000144000FF00FF0001");

    /// <summary>Adds a general reference line in the global system through straight plan points, with an elevation point
    /// at each plan point (S its length along, Z its height), as the table import does (R01, R03, R04). SAP2000 keeps the
    /// plan points with Z and S 0, the elevation points with X and Y 0, the discretized points (plan: X, Y, S; elevation:
    /// Z, S), the drawing points (X, Y, Z, S), the plan length, and a developed elevation of the same name through the
    /// plan points. An elevation point at a plan point's length takes that length as SAP2000 works it out (R03: 10 became
    /// 10.000000000000004). Curves, another system, or elevation points elsewhere were not in a save and are refused.</summary>
    public void AddReferenceLine(string name, string coordSys, double discLength, double discAngle, long color, bool visible,
        IReadOnlyList<(double X, double Y)> plan, IReadOnlyList<(double S, double Z)> elevation)
    {
        Unlocked();
        if (!coordSys.Equals("GLOBAL", StringComparison.OrdinalIgnoreCase)) throw Refused($"reference line {name} in coordinate system {coordSys}; only GLOBAL was in a save");
        if (plan.Count < 2) throw new ArgumentException("A general reference line has two plan points or more.");
        var lines = List("GeneralReferenceLines", create: true);
        if (lines.Any(l => l.Field("Name")?.Text == name)) throw new InvalidDataException($"The model already has a general reference line {name}.");
        var elevations = List("DevelopedElevations", create: true);
        if (elevations.Any(l => l.Field("Name")?.Text == name)) throw Refused($"reference line {name}, which a developed elevation is named already");
        // The length along each plan point, summed as SAP2000 does (R03: 5 + 5.000000000000004).
        var along = new double[plan.Count];
        for (var i = 1; i < plan.Count; i++) along[i] = along[i - 1] + Math.Sqrt(Math.Pow(plan[i].X - plan[i - 1].X, 2) + Math.Pow(plan[i].Y - plan[i - 1].Y, 2));
        if (elevation.Count != plan.Count) throw Refused($"reference line {name} with {elevation.Count} elevation points for {plan.Count} plan points; the saves had one at each");
        var z = new double[plan.Count];
        for (var i = 0; i < plan.Count; i++)
        {
            if (Math.Abs(elevation[i].S - along[i]) > 1e-6) throw Refused($"reference line {name}'s elevation point at S {elevation[i].S}, not at a plan point (length {along[i]})");
            z[i] = elevation[i].Z;
        }

        var line = Fresh(Model.Layouts.ReadRecord(ReferenceLineSeed, Model.Version));
        SetText(line.Field("Name")!, name);
        Value Point(string list, double x, double y, double zz, double s)
        {
            var p = Clone(line.Field(list)!.Items![0]);
            SetDouble(p.Field("X")!, x); SetDouble(p.Field("Y")!, y); SetDouble(p.Field("Z")!, zz); SetDouble(p.Field("S")!, s);
            return p;
        }
        void Set(string list, string count, IEnumerable<Value> items)
        {
            var l = line.Field(list)!;
            l.Items = items.ToList();
            Count(l);
            line.Field(count)!.Number = l.Items.Count;
        }
        var n = Enumerable.Range(0, plan.Count).ToList();
        Set("Plan", "NumPlan", n.Select(i => Point("Plan", plan[i].X, plan[i].Y, 0, 0)).ToList());
        Set("Elevation", "NumElevation", n.Select(i => Point("Elevation", 0, 0, z[i], along[i])).ToList());
        Set("PlanDisc", "NumPlanDisc", n.Select(i => Point("PlanDisc", plan[i].X, plan[i].Y, 0, along[i])).ToList());
        Set("ElevationDisc", "NumElevationDisc", n.Select(i => Point("ElevationDisc", 0, 0, z[i], along[i])).ToList());
        Set("Drawing", "NumDrawing", n.Select(i => Point("Drawing", plan[i].X, plan[i].Y, z[i], along[i])).ToList());
        SetDouble(line.Field("DiscLength")!, discLength);
        SetDouble(line.Field("DiscAngle")!, discAngle);
        SetDouble(line.Field("Length")!, along[^1]);
        line.Field("Color")!.Number = color;
        line.Field("Visible")!.Number = visible ? 1 : 0;

        var dev = Fresh(Model.Layouts.ReadRecord(ReferenceElevationSeed, Model.Version));
        SetText(dev.Field("Name")!, name);
        SetDoubles(dev.Field("X")!, plan.Select(p => p.X).ToList());
        SetDoubles(dev.Field("Y")!, plan.Select(p => p.Y).ToList());
        dev.Items![7].Number = plan.Count;

        elevations.Add(dev);
        Recount("DevelopedElevations");
        lines.Add(line);
        Recount("GeneralReferenceLines");
    }
}
