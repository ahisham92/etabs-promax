using System.Buffers.Binary;
using System.Text;

namespace CsiProMax.ProgramFiles;

/// <summary>One designed steel connection as the program keeps it in its model file.</summary>
/// <param name="Name">The program's own name: the beam's label and its end ("B8-CI"), or the column's and "BP" for its base plate ("C26-BP").</param>
/// <param name="Between">"Beam-Beam", "Beam-Column" or, for a base plate, "Column-Footing".</param>
/// <param name="Type">The preference block it was designed by ("Vertical Plate (Partial Depth)").</param>
/// <param name="Ratio">The number the program keeps for the whole connection: the largest demand over capacity of its checks.</param>
public sealed record ConnectionResult(string Name, string Story, string Between, string DesignType, string Fastener, string Type, string BoltSize, double Ratio)
{
    /// <summary>The beam's label ("B8"), and the end the connection is at ("I" or "J"; empty for a name of another kind).</summary>
    public string Member => End.Length > 0 ? Name[..^3] : BasePlate ? Name[..^3] : Name;
    public bool BasePlate => Name.Length > 3 && Name.EndsWith("-BP", StringComparison.Ordinal);
    public string End => Name.Length > 3 && Name[^3..] is "-CI" or "-CJ" ? Name[^1..] : "";
}

/// <summary>
/// The results of Design > Steel Connection Design. ETABS 23.2 gives them in no table, no API call and no .e2k: the only
/// place they were found is its own saved model, in section 10 after the connection preferences (a model saved before and
/// after the design, ETABS 23.2, 2026-12-31; Ahmed: "complete everything with proving"). One record follows another, each
/// starting with its class name; an empty place is the class name "cConnectionBase" or "cConnectionGeneral" alone. After the last one the program
/// can leave a piece of the same list once more, byte for byte, so a connection already read is not taken twice.
/// The number is the largest D/C ratio of the connection's checks: in CSI's own AISC 360-22 examples 001 to 004, designed by ETABS 23.2, it is
/// 0.6803, 0.8704, 0.8479 and 1.0139 where CSI's report of each gives 0.680, 0.870, 0.848 and 1.014 as the largest; so it is in the four
/// AISC 360-10 and 360-16 examples CSI saved with their results (0.762, 0.870, 0.870, 1.014). A column's base plate is another matter: example 005
/// holds 0.9049, for the plate of 21.7 x 21.2 in that its record has, and CSI's report 0.860 for the same plate rounded up to 22 x 22.
/// Only what the record says in words, and its one number, are read; nothing is worked out here.
/// </summary>
public static class ConnectionResults
{
    const string Space = "CSI.SteelConnectionDesigner.";
    static readonly byte[] Start = Encoding.ASCII.GetBytes(Space + "c");

    /// <summary>The connections in a saved model, also one the program has open.</summary>
    public static List<ConnectionResult> Read(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        return Read(ProgramFile.Read(bytes));
    }

    public static List<ConnectionResult> Read(ProgramFile file)
    {
        if (!file.Program.StartsWith("ETABS", StringComparison.Ordinal) || file.Sections is not { Length: > 9 }) return []; // ETABS itself
        return ReadSection(file.Section(9).Span);
    }

    /// <summary>The connections in the bytes of section 10 (counted from 0 in the file's own list: 9).</summary>
    public static List<ConnectionResult> ReadSection(ReadOnlySpan<byte> data)
    {
        var found = new List<ConnectionResult>();
        var seen = new HashSet<(string, string)>();
        for (var at = 0; ;)
        {
            var next = data[at..].IndexOf(Start);
            if (next < 0) return found;
            at += next;
            if (at > 0 && One(data, at - 1) is { } one && seen.Add((one.Name, one.Story))) found.Add(one);
            at += Start.Length;
        }
    }

    static ConnectionResult? One(ReadOnlySpan<byte> data, int at)
    {
        if (Text(data, ref at) is not { } type) return null;
        type = type[Space.Length..];
        if (!type.EndsWith("Connection", StringComparison.Ordinal) && type != "cColumnFootingBasePlate") return null;
        var between = type.StartsWith("cBeamBeam", StringComparison.Ordinal) ? "Beam-Beam" : type.StartsWith("cBeamColumn", StringComparison.Ordinal) ? "Beam-Column"
            : type == "cColumnFootingBasePlate" ? "Column-Footing" : type[1..^"Connection".Length];
        // The record's version and two or three whole numbers, then the name: the first place a name and its three words fit.
        for (var numbers = 2; numbers <= 5; numbers++)
        {
            var p = at + 4 * numbers;
            if (Text(data, ref p) is not { Length: > 0 } name || Text(data, ref p) is not { Length: > 0 } story || Text(data, ref p) is not { Length: > 3 } design || Text(data, ref p) is not { Length: > 3 } fastener) continue;
            var q = p + 2;                                      // two yes/no bytes
            if (Text(data, ref q) is not { Length: > 3 }) continue; // the schedule's mode ("AutoDepth")
            q += 8 + 8 + 4;                             // the schedule's two depths, and a whole number
            if (q + 16 > data.Length) return null;
            var ratio = BinaryPrimitives.ReadDoubleLittleEndian(data[q..]);
            q += 16;
            if (!double.IsFinite(ratio) || Text(data, ref q)?.StartsWith(Space, StringComparison.Ordinal) != true) continue;
            var (block, bolt) = Preferences(data, q);
            return new(name, story, between, design, fastener, block, bolt, ratio);
        }
        return null;
    }

    /// <summary>The preference block's own name and bolt size: its version and two or three numbers, a template's name, the block's name, a number, the bolt.</summary>
    static (string Block, string Bolt) Preferences(ReadOnlySpan<byte> data, int at)
    {
        for (var numbers = 2; numbers <= 5; numbers++)
        {
            var p = at + 4 * numbers;
            if (Text(data, ref p) is not { Length: > 3 } || Text(data, ref p) is not { Length: > 3 } block) continue;
            p += 4;
            return (block, Text(data, ref p) ?? "");
        }
        return ("", "");
    }

    /// <summary>A text as the program writes it: its length in one byte, then its letters. Null where the bytes are no text.</summary>
    static string? Text(ReadOnlySpan<byte> data, ref int at)
    {
        if (at < 0 || at >= data.Length || data[at] is 0 or > 127 || at + 1 + data[at] > data.Length) return null;
        var letters = data.Slice(at + 1, data[at]);
        foreach (var b in letters) if (b < 32) return null;
        at += 1 + letters.Length;
        return Encoding.UTF8.GetString(letters);
    }
}
