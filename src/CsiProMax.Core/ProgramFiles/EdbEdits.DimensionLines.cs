using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Dimension lines in the .EDB (ETABS every-command bug 3, Ehab 2026-12-07). Section 4's fifth list holds DimensionLine@2
/// records; ETABS 23.2's small sample (and every save made from it) holds four: 0, GUID, 1, 0, ten 1 bytes, ten 1 bytes,
/// 1, 1, then the two points measured (X1 Y1 X2 Y2), the two points the line is drawn through, and Z, the top story's
/// level (6000, Story2's). The four differ only in GUID and the eight coordinates, so a drawn line is written as that
/// record with the Engine's points (DIMLINE GX1 .. GY1 .. GX2 .. GY2 .. PX1 .. PY1 .. PX2 .. PY2 ..), and the reader gives
/// each record back as that line: the round trip is the proof (EdbRefGeometryTests).
/// </summary>
public static class EdbDimensionLines
{
    public const int Section = 4, ListIndex = 4;

    /// <summary>The record has the shape of the small sample's four.</summary>
    public static bool Proven(Value d)
    {
        if (d is not { Class: "DimensionLine", Format: 2, Items: { Count: 17 } f }) return false;
        return f[0].Number == 0 && f[2].Number == 1 && f[3].Number == 0 && f[6].Number == 1 && f[7].Number == 1
            && f[4].Items is { Count: 10 } a && a.All(x => x.Number == 1) && f[5].Items is { Count: 10 } b && b.All(x => x.Number == 1);
    }

    /// <summary>The line's words after DIMLINE: GX1 .. GY1 .. GX2 .. GY2 .. PX1 .. PY1 .. PX2 .. PY2 ..</summary>
    public static string[] Words(Value d)
    {
        var f = d.Items!;
        string[] keys = ["GX1", "GY1", "GX2", "GY2", "PX1", "PY1", "PX2", "PY2"];
        return keys.SelectMany((k, i) => new[] { k, EdbModel.N(f[8 + i].Double) }).ToArray();
    }

    /// <summary>The eight coordinates of a record, for finding it again.</summary>
    public static double[] Coordinates(Value d) => d.Items!.Skip(8).Take(8).Select(x => x.Double).ToArray();
}

public sealed partial class EdbEdits
{
    Value DimensionList()
    {
        var s4 = Model.Section(EdbDimensionLines.Section).Items;
        if (s4 is not { Count: > EdbDimensionLines.ListIndex } || s4[EdbDimensionLines.ListIndex].Kind != Kind.List) throw NoTemplate("the dimension line list");
        return s4[EdbDimensionLines.ListIndex];
    }

    /// <summary>Adds a dimension line: the points measured and the points it is drawn through ([x1, y1, x2, y2] each), at
    /// the top story's level, as the small sample's four.</summary>
    public void AddDimensionLine(double[] measured, double[] drawn, double z)
    {
        if (measured.Length != 4 || drawn.Length != 4) throw Refused("a dimension line needs two points measured and two drawn");
        var d = Blank("DimensionLine", 2);
        var f = d.Items!;
        SetText(f[1], Guid.NewGuid().ToString("D"));
        (f[2].Number, f[6].Number, f[7].Number) = (1, 1, 1);
        f[4].Items = Enumerable.Range(0, 10).Select(_ => new Value { Kind = Kind.Byte, Number = 1 }).ToList();
        f[5].Items = Enumerable.Range(0, 10).Select(_ => new Value { Kind = Kind.Byte, Number = 1 }).ToList();
        for (var i = 0; i < 4; i++) { SetDouble(f[8 + i], measured[i]); SetDouble(f[12 + i], drawn[i]); }
        SetDouble(f[16], z);
        if (!EdbDimensionLines.Proven(d)) throw NoTemplate("a dimension line of the small sample's shape");
        var list = DimensionList();
        list.Items ??= [];
        list.Items.Add(d);
        Changed();
    }

    /// <summary>Deletes the dimension line with these eight coordinates (measured, then drawn); the list goes with the last.</summary>
    public void DeleteDimensionLine(double[] coordinates)
    {
        var list = DimensionList();
        var at = list.Items?.FindIndex(d => d.Class == "DimensionLine" && EdbDimensionLines.Coordinates(d).SequenceEqual(coordinates)) ?? -1;
        if (at < 0) throw new InvalidDataException("The model has no dimension line " + string.Join(" ", coordinates) + ".");
        list.Items!.RemoveAt(at);
        if (list.Items.Count == 0) list.Items = null;
        Changed();
    }
}
