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
    public void AddReferenceLine(string name, double x1, double y1, double x2, double y2, double discLength)
    {
        Unlocked();
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A general reference line has a name.");
        if (!(discLength > 0)) throw new ArgumentException("A general reference line's DiscLength is more than 0.");
        var holder = root.Field("GeneralReferenceLines") ?? throw NoTemplate("the general reference lines' place");
        if ((holder.Items ?? []).Any(l => l.Field("Name")?.Text == name)) throw new InvalidDataException($"The model already has a general reference line {name}.");
        var elevations = List("DevelopedElevations", create: true);
        if (elevations.Any(e => e.Field("Name")?.Text == name)) throw Refused($"a general reference line named as the developed elevation {name}");
        var length = Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1));
        if (length <= 0) throw new ArgumentException("A general reference line's two points are apart.");

        var e = Model.Layouts.ReadRecord(ReferenceElevationSeed, Model.Version);
        SetText(e.Field("Name")!, name);
        SetDoubles(e.Field("X")!, [x1, x2]);
        SetDoubles(e.Field("Y")!, [y1, y2]);
        elevations.Add(e);
        Recount("DevelopedElevations");

        var l = Model.Layouts.ReadRecord(ReferenceLineSeed, Model.Version);
        SetText(l.Field("Name")!, name);
        l.Items![3].Number = elevations.Count;
        void Put(string list, int k, double x, double y, double s)
        {
            var p = l.Field(list)!.Items![k];
            SetDouble(p.Field("X")!, x); SetDouble(p.Field("Y")!, y); SetDouble(p.Field("S")!, s);
        }
        foreach (var list in new[] { "PlanPoints", "PlanDisc", "DrawingPoints" }) { Put(list, 0, x1, y1, 0); Put(list, 1, x2, y2, list == "PlanPoints" ? 0 : length); }
        foreach (var list in new[] { "ElevationPoints", "ElevationDisc" }) { Put(list, 0, 0, 0, 0); Put(list, 1, 0, 0, length); }
        SetDouble(l.Field("DiscLength")!, discLength);
        SetDouble(l.Field("Length")!, length);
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
