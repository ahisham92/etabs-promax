using System.Buffers.Binary;
using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A straight frame made a SAP2000 curved frame of the type "Circular Arc - 3rd Point Coords", as SAP2000 26.3 saved it
/// (sap-kinds-am V01 on the pile model P01, Ahmed's PC, 2026-12-06: Edit > Edit Lines > Edit Curved Frame Geometry on frame
/// 1002, third point (26.25, 28.805, 20), 10 segments, Keep as Single Object). Only the frame's own record changed:
/// <list type="bullet">
/// <item>field 18, its length: the sum of the segments (0.5 to 0.5130951463294289); field 19, the chord, stays;</item>
/// <item>field 42: 1 (0 on a straight frame; a tendon's is 3);</item>
/// <item>field 43 and CurvePoints: the segments + 1 points along the arc, equally spaced in angle (<see cref="SapCurve.Points"/>);</item>
/// <item>field 46: its first byte 1;</item>
/// <item>the curve data (S_CurveData): 2 as a whole number in its first 8 bytes, then the third point's X, Y and Z.</item>
/// </list>
/// No joint, group, load, design or display record changed (the design procedure and load transfer rows of the frame
/// are no longer in the export: the reader leaves them out for a curved frame). P1 (2026-12-12) has the two other types: 1002, code 3 with its radius
/// after the point, and 1003, code 5; the rest of their records is V01's.
/// A frame made straight again keeps its curve's points and data, only marked straight (F1b beside F1a, 2026-12-22:
/// <see cref="SetFrameStraight"/>); a new curve takes their place.
/// </summary>
public sealed partial class SdbEdits
{
    const int FCurved = 42, FCurveCount = 43, FCurveFlags = 46;

    /// <summary>Makes a straight frame a curved frame of one of SAP2000's types through or by (x, y, z) with
    /// <paramref name="segments"/> straight segments, as V01 saved it.</summary>
    public void SetFrameCurve(string frame, double x, double y, double z, int segments, string type = SapCurve.CircularArc3rdPoint, double radius = 0)
    {
        Unlocked();
        if (segments < 1) throw new ArgumentException("A curved frame has one segment or more.");
        var again = false;
        var points = List("Points");
        var record = Find(List("Frames"), FName, frame, "frame", "S_LINEOBJECTS", 4);
        var f = record.Items!;
        if (record.Field("PTTendon") is { Items: not null } pt && pt.Field("Segments")?.Items is { Count: > 0 } || f[FCurved].Number is 2 or 3 || f[FCurved].Number == 0 && f[FOrientation].Number == 5) throw Refused($"a curve on tendon or cable {frame}");
        var curvePoints = record.Field("CurvePoints") ?? throw NoTemplate("a frame's curve points");
        var data = record.Field("Curve");
        // A frame curved already is written again from the straight one's record: SAP2000 keeps nothing of the old curve but
        // field 51 and, for a type with no radius, the number in the radius's place (X2a, X2b of P1, 2026-12-22: 1002's
        // radius 0.5 to 0.6, 1003 from 10 to 12 segments).
        if (f[FCurved].Number == 1 && data is { Class: "S_CurveData", Items.Count: 7 })
        {
            curvePoints.Items = null;
            curvePoints.Rows = curvePoints.Columns = 0;
            foreach (var d in data.Items.Where((_, n) => n is not (4 or 5 or 6))) d.Bytes = new byte[d.Bytes.Length];
            (f[FCurved].Number, f[FCurveCount].Number) = (0, 0);
            f[FCurveFlags].Bytes = (byte[])f[FCurveFlags].Bytes.Clone();
            f[FCurveFlags].Bytes[0] = 0;
            again = true;
        }
        // A frame made straight again (F1b) still holds the curve it had, which the new one replaces.
        else if (data is { Class: "S_CurveData", Items.Count: 7 } && data.Items[0].Bytes.Any(b => b != 0) && f[FCurved].Number == 0)
        {
            foreach (var d in data.Items) d.Bytes = new byte[d.Bytes.Length];
            curvePoints.Items = null;
            f[FCurveCount].Number = 0;
            if (f[45].Items is not null) f[45].Items = null;
            if (f[FCurveFlags] is { Kind: Kind.Raw, Bytes.Length: 12 } flags) { flags.Bytes = (byte[])flags.Bytes.Clone(); flags.Bytes[0] = 0; }
        }
        if (data is not { Class: "S_CurveData", Items.Count: 7 } || !again && data.Items.Any(d => d.Bytes.Any(b => b != 0)) || f[FCurved].Number != 0 || f[FCurveCount].Number != 0 || curvePoints.Items is not null)
            throw Refused($"frame {frame}, which is curved already or whose curve record is not a straight frame's as V01 had it");
        if (f[FCurveFlags].Kind != Kind.Raw || f[FCurveFlags].Bytes.Length != 12 || !again && f[FCurveFlags].Bytes.Any(b => b != 0)) throw Refused($"frame {frame}'s field {FCurveFlags}, not V01's");
        var (i, j) = (Item(points, (int)f[FJointI].Number, "joint").Items!, Item(points, (int)f[FJointJ].Number, "joint").Items!);
        var arc = SapCurve.Points(type, [i[JX].Double, i[JY].Double, i[JZ].Double], [x, y, z], [j[JX].Double, j[JY].Double, j[JZ].Double], segments, radius);

        // The point records are a copy of the one SAP2000 wrote in a tendon's curve points (T01: TYPoint@1, three doubles).
        var seed = Model.Layouts.ReadRecord(TendonSeed, Model.Version).Field("CurvePoints")?.Items?.FirstOrDefault() ?? throw NoTemplate("a curve point");
        curvePoints.Items = arc.Select(p => { var c = Fresh(seed); SetDouble(c.Items![0], p[0]); SetDouble(c.Items[1], p[1]); SetDouble(c.Items[2], p[2]); return c; }).ToList();
        f[FCurveCount].Number = arc.Count;
        // Once SAP2000 has saved a curved frame again, field 45 has the length of each segment.
        if (again && f[45] is { Items.Count: > 0 } pieces)
        {
            pieces.Items = Enumerable.Range(1, arc.Count - 1).Select(k => { var d = new Value { Kind = Kind.Double, Bytes = new byte[8] }; SetDouble(d, SapCurve.Length([arc[k - 1], arc[k]])); return d; }).ToList();
            Count(pieces);
        }
        f[FCurved].Number = 1;
        SetDouble(f[FLength], SapCurve.Length(arc));
        f[FCurveFlags].Bytes[0] = 1;
        var code = new byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(code, SapCurve.Types.Single(t => t.Name == type).Code);
        data.Items[0].Bytes = code;
        SetDouble(data.Items[1], x);
        SetDouble(data.Items[2], y);
        SetDouble(data.Items[3], z);
        if (type == SapCurve.PlanarRadius) SetDouble(data.Items[4], radius);
    }

    /// <summary>Makes a curved frame straight again, as SAP2000 26.3 saved it (F1b beside F1a, Ahmed's PC, 2026-12-22: IsCurved No
    /// and the curve's row gone, on CV-PAR): field 42 is 0 and the length is the chord again; the curve's points and data stay.
    /// A curve made by a table has type 5 and No Design (fields 51 and 52): they go back to a straight frame's own.</summary>
    public void SetFrameStraight(string frame)
    {
        Unlocked();
        var frames = List("Frames");
        var f = Find(frames, FName, frame, "frame", "S_LINEOBJECTS", 4).Items!;
        if (f[FCurved].Number != 1) throw Refused($"frame {frame} made straight: it is not a curved frame");
        f[FCurved].Number = 0;
        SetDouble(f[FLength], f[FLength2].Double);
        if (f[FOrientation].Number != 5) return;
        var points = List("Points");
        var (i, j) = (Item(points, (int)f[FJointI].Number, "joint").Items!, Item(points, (int)f[FJointJ].Number, "joint").Items!);
        double dx = j[JX].Double - i[JX].Double, dy = j[JY].Double - i[JY].Double, dz = j[JZ].Double - i[JZ].Double, chord = f[FLength2].Double, across = Math.Sqrt(dx * dx + dy * dy);
        // Column, level beam or brace, as AddFrame has them from SAP2000's own frames.
        f[FOrientation].Number = OrientationOf(dx, dy, dz);
        // The design procedure is the section's material's own (F1b: 1, a steel section); else that of a straight frame of the section.
        var section = f[FSection].Number;
        var material = section > 0 ? Item(List("FrameSections"), (int)section, "frame section").Field("Material")!.Number : 0;
        var type = material > 0 ? Item(List("Materials"), (int)material, "material").Field("Type")!.Number : 0;
        f[FOverwrite].Number = type is 1 or 2 ? type : type is 4 ? 7 : type is 5 ? 8 // aluminum and cold formed: DS03 and DS15, 2026-12-24
            : frames.FirstOrDefault(x => x.Items![FSection].Number == section && x.Items[FCurved].Number == 0 && x.Items[FOrientation].Number is 1 or 2 or 3)?.Items![FOverwrite].Number ?? 9;
    }
}
