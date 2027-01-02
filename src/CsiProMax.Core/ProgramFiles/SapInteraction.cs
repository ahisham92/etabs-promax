using System.Buffers.Binary;
using System.Text;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>One of a concrete column section's three interaction surfaces as SAP2000 keeps it after a concrete design: P (compression positive, kN), M3 and M2 (kN-m)
/// at 11 points of 24 curves (15 degrees apart) for each of its steel areas. A list goes point by curve by area.</summary>
public sealed record SapInteractionSet(double[] P, double[] M3, double[] M2);

/// <summary>A section's surfaces: with phi, without phi, and without phi with fy increased. <paramref name="Areas"/> are in m2: eight for a section whose bars the program works out.</summary>
public sealed record SapInteractionSurface(string Section, double[] Areas, IReadOnlyList<SapInteractionSet> Sets);

/// <summary>
/// The interaction surfaces SAP2000 shows from a column's design details (Interaction). No table and no API call gives them; its own saved model does, in the
/// section's record after a concrete design (SAP2000 26.3, a small model of ours saved after its design, 2027-01-01, every point of the first curve equal to
/// SAP2000's own window; Ahmed 2027-01-01: every result display as the programs have it). Only read, nothing is worked out here.
/// The records are found by their class names, so a model with other parts this reader does not know still gives them.
/// ETABS's saved model holds the same surfaces with its lists in another order and each list whole (Read by its own ProjectStartup record). Equal to all ten points of ETABS 23.2's window
/// that c7-concrete-column-interaction shows, from the run copy of the same Run (F104 of the full test of 0.5.3, 2027-01-02). // ETABS itself
/// The numbers are taken to be in the model file's own units, as all its other values are (the model read was in kN and m).
/// </summary>
public static class SapInteraction
{
    const int Points = 11, Curves = 24, Lists = 5;
    static readonly byte[] SectionName = Named("S_SDSection", 5), CurvesName = Named("S_SDInteractionCurves", 2), ListName = Named("S_TwoDArray", null), StartUp = Named("S_ProjectStartUp", null), EtabsStartUp = Named("ProjectStartup", 1);

    /// <summary>The surfaces in a model the program was told to save just now: it can answer before the file is whole, so an unfinished file is read again.</summary>
    public static List<SapInteractionSurface> ReadSaved(string path, DateTime before, TimeSpan most, Func<bool>? cancelled = null)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            Exception? wrong = null;
            try { if (File.GetLastWriteTimeUtc(path) > before) return Read(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { wrong = ex; }
            if (cancelled?.Invoke() == true) return [];
            if (clock.Elapsed >= most) throw wrong ?? new IOException($"{Path.GetFileName(path)} was not written again within {most.TotalSeconds:0} s of the save.");
            Thread.Sleep(200);
        }
    }

    public static List<SapInteractionSurface> Read(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        return ReadData(ProgramFile.Read(bytes).Data);
    }

    /// <summary>The surfaces in a model's unpacked data.</summary>
    public static List<SapInteractionSurface> ReadData(ReadOnlySpan<byte> data)
    {
        var found = new List<SapInteractionSurface>();
        var start = data.IndexOf(StartUp);
        if (start < 0)
        {
            // ETABS's own: the file's mark with its length, then the codes of its length and force. // ETABS itself
            start = data.IndexOf(EtabsStartUp);
            var codes = start < 0 || start + EtabsStartUp.Length >= data.Length ? -1 : start + EtabsStartUp.Length + 1 + data[start + EtabsStartUp.Length];
            if (codes < 0 || codes + 8 > data.Length) return found;
            int length = BinaryPrimitives.ReadInt32LittleEndian(data[codes..]), force = BinaryPrimitives.ReadInt32LittleEndian(data[(codes + 4)..]);
            if (length <= 0 || length >= EdbModel.LengthUnits.Length || force <= 0 || force >= EdbModel.ForceUnits.Length) return found;
            if (ModelUnits.ForceKn(EdbModel.ForceUnits[force]) is not { } f || ModelUnits.LengthM(EdbModel.LengthUnits[length]) is not { } l) return found;
            return Sections(data, f, l, true);
        }
        if (start < 0 || start + StartUp.Length + 8 > data.Length) return found;
        var units = SdbModel.Units.GetValueOrDefault(BinaryPrimitives.ReadInt32LittleEndian(data[(start + StartUp.Length + 4)..]), "").Split(',');
        if (units.Length < 2 || ModelUnits.ForceKn(units[0]) is not { } kn || ModelUnits.LengthM(units[1]) is not { } m) return found;
        return Sections(data, kn, m, false);
    }

    static List<SapInteractionSurface> Sections(ReadOnlySpan<byte> data, double kn, double m, bool etabs)
    {
        var found = new List<SapInteractionSurface>();
        for (var at = data.IndexOf(SectionName); at >= 0;)
        {
            var next = data[(at + SectionName.Length)..].IndexOf(SectionName);
            var end = next < 0 ? data.Length : at + SectionName.Length + next;
            if (One(data[(at + SectionName.Length)..end], kn, m, etabs) is { } one) found.Add(one);
            at = next < 0 ? -1 : end;
        }
        return found;
    }

    static SapInteractionSurface? One(ReadOnlySpan<byte> data, double kn, double m, bool etabs)
    {
        if (data.Length < 2 || data[0] == 0 || data[0] >= 128 || data.Length < 1 + data[0]) return null;
        var name = Encoding.Latin1.GetString(data.Slice(1, data[0]));
        var sets = new List<SapInteractionSet>();
        double[]? areas = null;
        for (var at = 0; data[at..].IndexOf(CurvesName) is >= 0 and var next;)
        {
            at += next + CurvesName.Length;
            if ((etabs ? EtabsSet(data, ref at, kn, m) : Set(data, ref at, kn, m)) is not { } set || areas is not null && !areas.SequenceEqual(set.Areas)) return null;
            areas = set.Areas;
            sets.Add(set.Set);
        }
        return sets.Count == 3 ? new(name, areas!, sets) : null;
    }

    // Four numbers, the list of steel areas, then five lists of a block of curves by areas for each point: the neutral axis's depth, P, M3, M2 and phi.
    static (double[] Areas, SapInteractionSet Set)? Set(ReadOnlySpan<byte> data, ref int at, double kn, double m)
    {
        at += 4 * 8;
        if (Count(data, ref at) is not (> 0 and <= 64 and var count) || Numbers(data, ref at, count, m * m) is not { } areas) return null;
        var lists = new double[Lists][];
        for (var list = 0; list < Lists; list++)
        {
            if (Count(data, ref at) != Points) return null;
            var all = lists[list] = new double[Points * Curves * count];
            for (var point = 0; point < Points; point++)
            {
                if (at + ListName.Length + 13 > data.Length || !data.Slice(at, ListName.Length).SequenceEqual(ListName)) return null;
                at += ListName.Length + 4; // the class's own version
                if (data[at] != 1 || BinaryPrimitives.ReadInt32LittleEndian(data[(at + 1)..]) != Curves || BinaryPrimitives.ReadInt32LittleEndian(data[(at + 5)..]) != count) return null;
                at += 9;
                if (Numbers(data, ref at, Curves * count, list == 1 ? kn : list is 2 or 3 ? kn * m : 1) is not { } block) return null;
                block.CopyTo(all, point * Curves * count);
            }
        }
        return (areas, new(lists[1], lists[2], lists[3]));
    }

    // ETABS's: four numbers, the steel areas, then five lists, each of points by curves by areas in one piece: a number of the strain's kind, the neutral axis's depth, P, M3 and M2. // ETABS itself
    static (double[] Areas, SapInteractionSet Set)? EtabsSet(ReadOnlySpan<byte> data, ref int at, double kn, double m)
    {
        at += 4 * 8;
        if (Count(data, ref at) is not (> 0 and <= 64 and var count) || Numbers(data, ref at, count, m * m) is not { } areas) return null;
        var lists = new double[Lists][];
        for (var list = 0; list < Lists; list++)
        {
            if (Count(data, ref at) != Points || at + 8 > data.Length || BinaryPrimitives.ReadInt32LittleEndian(data[at..]) != Curves || BinaryPrimitives.ReadInt32LittleEndian(data[(at + 4)..]) != count) return null;
            at += 8;
            if (Numbers(data, ref at, Points * Curves * count, list == 2 ? kn : list > 2 ? kn * m : 1) is not { } all) return null;
            lists[list] = all;
        }
        return (areas, new(lists[2], lists[3], lists[4]));
    }

    static int? Count(ReadOnlySpan<byte> data, ref int at)
    {
        if (at < 0 || at + 5 > data.Length || data[at] != 1) return null;
        at += 5;
        return BinaryPrimitives.ReadInt32LittleEndian(data[(at - 4)..]);
    }

    static double[]? Numbers(ReadOnlySpan<byte> data, ref int at, int count, double factor)
    {
        if (at + 8 * count > data.Length) return null;
        var all = new double[count];
        for (var i = 0; i < count; i++) if (!double.IsFinite(all[i] = BinaryPrimitives.ReadDoubleLittleEndian(data[(at + 8 * i)..]) * factor)) return null;
        at += 8 * count;
        return all;
    }

    // A record's start: 1, its class name with its length before it, and its version when one only is known.
    static byte[] Named(string name, int? version) => [1, (byte)name.Length, .. Encoding.ASCII.GetBytes(name), .. version is { } v ? BitConverter.GetBytes(v) : []];
}
