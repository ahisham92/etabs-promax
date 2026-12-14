using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>General reference lines, as SAP2000 26.3 saved them (sap-kinds-am R01/R02 on the pile model and sap-kind-abcm
/// S00-C1 on D19011, Ahmed's PC, 2026-12-06: the General Reference Line 01 to 03 tables imported with BTN REF, GLOBAL,
/// DiscLength 3, DiscAngle 5, Magenta, Visible, plan points (1, 28.755) and (6, 28.755), elevation points S 0 and 5 at Z 0).</summary>
public sealed partial class SdbEdits
{
    /// <summary>The developed elevation SAP2000 made with the line (R01: the 7th of the pile model's, S00-C1: the 4th of
    /// D19011's, the same bytes): type 5, its two plan points, axis 4.</summary>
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
        Count(holder);
    }

    /// <summary>Deletes a general reference line and its developed elevation (R02: the file went back to the bytes it had
    /// before the line, the list no longer there). Only the last line, whose elevation is the last, is taken off: the
    /// places the other lines keep were not seen changing.</summary>
    public void DeleteReferenceLine(string name)
    {
        Unlocked();
        var holder = root.Field("GeneralReferenceLines") ?? throw NoTemplate("the general reference lines' place");
        var lines = holder.Items ?? [];
        var at = lines.FindIndex(l => l.Field("Name")?.Text == name);
        if (at < 0) throw new InvalidDataException($"The model has no general reference line {name}.");
        var elevations = List("DevelopedElevations");
        var place = (int)lines[at].Items![3].Number;
        if (at != lines.Count - 1 || place != elevations.Count || elevations[^1].Field("Name")?.Text != name)
            throw Refused($"deleting general reference line {name}, which is not the last line with the last developed elevation");
        elevations.RemoveAt(elevations.Count - 1);
        // A model whose only developed elevation was the line's goes back to having none.
        if (elevations.Count == 0) { var holderE = root.Field("DevelopedElevations")!; holderE.Items = null; holderE.Rows = holderE.Columns = 0; }
        else Recount("DevelopedElevations");
        lines.RemoveAt(at);
        if (lines.Count == 0) { holder.Items = null; holder.Rows = 0; holder.Columns = 0; }
        else Count(holder);
    }
}
