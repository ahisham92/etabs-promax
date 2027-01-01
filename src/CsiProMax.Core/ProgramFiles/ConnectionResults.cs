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
    /// <summary>A base plate's own size, in the model's units: along the column's width, along its depth, and its thickness; then the width of the column's section it stands beside. 0 for other connections.</summary>
    public double PlateWidth { get; init; }
    public double PlateDepth { get; init; }
    public double PlateThickness { get; init; }
    public double ColumnWidth { get; init; }
    /// <summary>Its bolts: "x y from to" from the column's foot (x along its width, y along its depth, then the two heights), with "; " between them.</summary>
    public string Bolts { get; init; } = "";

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
/// AISC 360-10 and 360-16 examples CSI saved with their results (0.762, 0.870, 0.870, 1.014). A column's base plate too: example 005
/// holds 0.9049 and ETABS 23.2's own form for it says 0.905, for a plate of 21.2 x 21.7 in (CSI's older report has a plate of 22 x 22 in and 0.860).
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

    /// <summary>
    /// The connections of a model the program was told to save just now. ETABS answers the save before its file can be read: on the PC
    /// (four runs, 2026-12-31) the file was written up to 0.1 s after the answer, and read at once it gave nothing, though the finished
    /// file holds every connection. So the file is read again until two readings in a row give the same connections (a file half written can hold some of them); when it was written after <paramref name="before"/>, reads whole and
    /// still holds none for <paramref name="settle"/>, it has none. Throws what the last try said when it can't be read by the end of <paramref name="most"/>.
    /// </summary>
    /// <param name="unwritten">How long a file that is not written again is waited for; by its size when not given. ETABS does not write a model in
    /// which nothing changed since the last save, and a small one with no connection was waited for 3 minutes (the PC's test of 0.5.2, 2027-01-01).</param>
    public static List<ConnectionResult> ReadSaved(string path, DateTime before, TimeSpan settle, TimeSpan most, Func<bool>? cancelled = null, Func<string, List<ConnectionResult>>? read = null, TimeSpan? unwritten = null)
    {
        var still = unwritten ?? TimeSpan.FromSeconds(15 + (File.Exists(path) ? new FileInfo(path).Length : 0) / 200_000d); // 80 KB: 15 s; 30 MB and more: as long as before
        var clock = System.Diagnostics.Stopwatch.StartNew();
        TimeSpan? empty = null;
        List<ConnectionResult>? last = null;
        for (var written = DateTime.MinValue; ;)
        {
            Exception? wrong = null;
            try
            {
                var now = File.GetLastWriteTimeUtc(path);
                if (now != written) empty = null;
                written = now;
                // The file as it was before this save can hold an older design's connections: only the new one is read.
                if (now > before)
                {
                    var found = (read ?? Read)(path);
                    if (found.Count > 0 && last is not null && found.SequenceEqual(last)) return found;
                    last = found;
                    if (found.Count > 0) empty = null;
                    else if (clock.Elapsed - (empty ??= clock.Elapsed) >= settle) return [];
                }
                // Not written again, and no connection in it: there is none. One that holds some may hold an older design's, so that is waited for.
                else if (clock.Elapsed >= still && (read ?? Read)(path).Count == 0) return [];
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { wrong = ex; empty = null; last = null; }
            if (cancelled?.Invoke() == true) return [];
            if (clock.Elapsed >= most) throw wrong ?? new IOException($"{Path.GetFileName(path)} was not written again within {most.TotalSeconds:0} s of the save.");
            Thread.Sleep(200);
        }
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
            var one = new ConnectionResult(name, story, between, design, fastener, block, bolt, ratio);
            return one.BasePlate ? Plate(data, q, one) : one;
        }
        return null;
    }

    /// <summary>
    /// The plate ETABS designed, as its record gives it after the column's section (example 005: 21.7 x 21.2 x 2 in, the size of ETABS 23.2's own form for it,
    /// with four bolts at 7.85 and 7.6 in from 18.75 in below to 1.25 in above; read 2027-01-01 for the picture of a base plate). Left without where anything is not as known.
    /// </summary>
    static ConnectionResult Plate(ReadOnlySpan<byte> data, int at, ConnectionResult one)
    {
        var end = data[at..].IndexOf(Encoding.ASCII.GetBytes(Space + "cConnection"));
        var rest = end < 0 ? data[at..] : data.Slice(at, end);
        static ReadOnlySpan<byte> After(ReadOnlySpan<byte> all, string word)
        {
            var i = all.IndexOf(Encoding.ASCII.GetBytes(Space + word + "\u0001"));
            return i < 0 ? default : all[(i + Space.Length + word.Length)..];
        }
        static double Value(ReadOnlySpan<byte> all, string word)
        {
            var i = all.IndexOf(Encoding.ASCII.GetBytes((char)word.Length + word + "\0"));
            return i >= 0 && i < 200 && i + word.Length + 10 <= all.Length && BinaryPrimitives.ReadDoubleLittleEndian(all[(i + word.Length + 2)..]) is > 0 and < 1e5 and var v ? v : 0;
        }
        var section = After(rest, "cSectionIShape");
        var plate = After(rest, "cBasePlate");
        var (wide, width, depth, thick) = (Value(section, "Width"), Value(plate, "Width"), Value(plate, "Height"), Value(plate, "Thickness"));
        if (wide == 0 || width == 0 || depth == 0 || thick == 0) return one;
        var bolts = new List<string>();
        for (var b = After(plate, "cBolt"); b.Length > 0; b = After(b, "cBolt"))
        {
            // Its version and two or three numbers, its name, four empty bytes, a text that says nothing, its size, then the two ends.
            var p = 12;
            if (Text(b, ref p) is null || (p += 4) > b.Length || Text(b, ref p) is null || Text(b, ref p) is null || p + 48 > b.Length) return one;
            var n = new double[6];
            for (var k = 0; k < 6; k++) n[k] = BinaryPrimitives.ReadDoubleLittleEndian(b[(p + 8 * k)..]);
            if (n.Any(v => !double.IsFinite(v) || Math.Abs(v) > 1e5) || n[0] != n[3] || n[1] != n[4]) return one;
            bolts.Add(string.Join(" ", new[] { n[0], n[1], n[2], n[5] }.Select(v => v.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture))));
        }
        return one with { PlateWidth = width, PlateDepth = depth, PlateThickness = thick, ColumnWidth = wide, Bolts = string.Join("; ", bolts) };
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
