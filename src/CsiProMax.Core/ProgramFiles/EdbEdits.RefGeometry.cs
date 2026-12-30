using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Developed elevations in the .EDB (ETABS bug 4 of the 0.4.113 every-command report, Ehab 2026-12-07). Section 9's
/// fourth item is the list of DevelopedElevation@2 records. The only saves that hold any are Model-C and the saves ETABS 23.2
/// made from it (edits4 a36 420-424, edb-writer-last3 W2s and W2-run): three elevations, each of two points, and their
/// .$et says ELEVATION "G1 @ X=4.4 m"  PTCOORDS  "4.4  8.25    4.4  124.5". Each record is its GUID, 1, the name, 0, 3,
/// 0, the x list, the y list, 2, 1, 0, 0, 0.0, three 0.0 and ten 0 bytes; the three differ only in GUID, name and points.
/// So an elevation is written as that record. Field 8 is the one field that equals the length of the point lists (2), so
/// an elevation of more points has its count there, as the program counts its other lists (Ehab 2026-12-07, final push:
/// derived from the nearest save and proven by the round trip). A model with none has no list at all (the small sample
/// and the run copy), so the last one deleted takes the list away again.
/// </summary>
public static class EdbDevelopedElevations
{
    public const int Section = 9, ListIndex = 4;

    /// <summary>The fewest points of an elevation (a line in plan).</summary>
    public const int Points = 2;

    /// <summary>The record has the shape of Model-C's three: every field but GUID, name and points as ETABS 23.2 saved them.</summary>
    public static bool Proven(Value e)
    {
        if (e is not { Class: "DevelopedElevation", Format: 2, Items: { Count: 15 } f }) return false;
        if (f[1].Number != 1 || f[3].Number != 0 || f[4].Number != 3 || f[5].Number != 0) return false;
        if (f[6].Items is not { Count: >= Points } x || f[7].Items is not { } y || x.Count != y.Count) return false;
        if (f[8].Number != x.Count || f[9].Number != 1 || f[10].Number != 0 || f[11].Number != 0 || f[12].Double != 0) return false;
        return f[13].Items is { Count: 3 } v && v.All(d => d.Double == 0) && f[14].Items is { Count: 10 } b && b.All(d => d.Number == 0);
    }
}

public sealed partial class EdbEdits
{
    /// <summary>Section 9's list of developed elevations (null items when the model has none).</summary>
    Value ElevationList()
    {
        var s9 = Model.Section(EdbDevelopedElevations.Section).Items;
        if (s9 is not { Count: > EdbDevelopedElevations.ListIndex } || s9[EdbDevelopedElevations.ListIndex].Kind != Kind.List) throw NoTemplate("the developed elevation list");
        return s9[EdbDevelopedElevations.ListIndex];
    }

    /// <summary>Adds a developed elevation, as ETABS 23.2 saved Model-C's three (W2s).</summary>
    public void AddDevelopedElevation(string name, IReadOnlyList<double[]> points)
    {
        var list = ElevationList();
        if (list.Items?.Any(e => e.Field("Name")?.Text == name) == true) throw Refused($"a second developed elevation named {name}");
        var e = Blank("DevelopedElevation", 2);
        var f = e.Items!;
        SetText(f[0], Guid.NewGuid().ToString("D"));
        SetText(f[2], name);
        (f[1].Number, f[4].Number, f[9].Number) = (1, 3, 1);
        f[13].Items = [DoubleValue(0), DoubleValue(0), DoubleValue(0)];
        f[14].Items = Enumerable.Range(0, 10).Select(_ => new Value { Kind = Kind.Byte }).ToList();
        SetElevationPoints(e, points);
        list.Items ??= [];
        list.Items.Add(e);
        Changed();
    }

    /// <summary>Moves the points of a developed elevation (fields 6 and 7: the x and the y list).</summary>
    public void SetDevelopedElevationPoints(string name, IReadOnlyList<double[]> points)
    {
        var e = ElevationList().Items?.FirstOrDefault(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no developed elevation {name}.");
        SetElevationPoints(e, points);
        Changed();
    }

    /// <summary>Deletes a developed elevation; the list goes when it is empty, as a model with none has it.</summary>
    public void DeleteDevelopedElevation(string name)
    {
        var list = ElevationList();
        if (list.Items is null || list.Items.RemoveAll(x => x.Field("Name")?.Text == name) == 0) throw new InvalidDataException($"The model has no developed elevation {name}.");
        if (list.Items.Count == 0) list.Items = null;
        Changed();
    }

    static void SetElevationPoints(Value e, IReadOnlyList<double[]> points)
    {
        if (points.Count < EdbDevelopedElevations.Points || points.Any(p => p.Length != 2))
            throw Refused($"a developed elevation of {points.Count} points (it needs two or more, each x and y)");
        var f = e.Items!;
        f[8].Number = points.Count;
        f[6].Items = points.Select(p => DoubleValue(p[0])).ToList();
        f[7].Items = points.Select(p => DoubleValue(p[1])).ToList();
        if (!EdbDevelopedElevations.Proven(e)) throw NoTemplate("a developed elevation of Model-C's shape");
    }
}
