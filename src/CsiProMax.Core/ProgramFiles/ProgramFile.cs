using System.IO.Compression;
using System.Text;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A CSI program's own model file (ETABS .edb, SAP2000 .sdb, SAFE .fdb), read and written without the program.
/// Ahmed 2026-12-04: an engineer with an older ETABS must be able to open a newer .EDB, and the Engine must be able to
/// change a program's file without the program or a licence. Everything here was learnt from the files themselves
/// (ETABS 16 to 23.2, SAP2000 20 and 26 on Ahmed's PC), never from CSI's program code.
///
/// The wrapper, as every file read so far has it:
/// <list type="number">
/// <item>48 bytes of text, three of 16 characters padded with spaces: the program and two versions ("ETABS", "23.05",
/// "23.2.0"; SAP2000 20 writes "SAP2000", "20.1.0", "20.01").</item>
/// <item>A PNG picture of the model, after its length as a 4-byte whole number. ETABS 23.2 leaves it out.</item>
/// <item>From ETABS 20 on: the number of model sections (8 bytes), then where each starts in the unpacked data and
/// where the log of saves after them starts (8 bytes each). ETABS 16 and SAP2000 20 have no such table.</item>
/// <item>One gzip stream to the end of the file: the model itself, as the program's records.</item>
/// </list>
/// The model data is kept as read, byte for byte, so a file written back holds exactly what the program wrote.
/// </summary>
public sealed class ProgramFile
{
    public const int HeaderLength = 48;
    static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>"ETABS", "SAP2000" or "SAFE", as the file's first 16 characters say.</summary>
    public string Program { get; set; } = "";
    /// <summary>The header's second text. ETABS: the file's format version ("23.05"); SAP2000 20: the program version
    /// that saved it ("20.1.0").</summary>
    public string Version { get; set; } = "";
    /// <summary>The header's third text. ETABS: the program version that saved the file ("23.2.0"); SAP2000 20: the
    /// format version ("20.01").</summary>
    public string Version2 { get; set; } = "";
    /// <summary>The format version whose records this file is read by, when it is not its own (<see cref="SafeVersions.Settle(ProgramFile)"/>); null for the file's own.</summary>
    public int? ReadAs { get; set; }
    /// <summary>The version on the other side, some of whose records this file has too, and the layouts put together from both
    /// (<see cref="SafeVersions.Settle(ProgramFile)"/>); null when one version's records are enough.</summary>
    public int? ReadAlsoAs { get; set; }
    public RecordLayouts? Layouts { get; internal set; }
    /// <summary>The model's picture (a PNG), or null when the file has none.</summary>
    public byte[]? Picture { get; set; }
    /// <summary>Where each section starts in <see cref="Data"/>; null when the file has no section table (ETABS 16,
    /// SAP2000 20). The file stores the number of model sections (10) and then one more start than that: the last
    /// section is the program's log of saves ("ETABS Ultimate 20.2.0 File saved as ..."), which runs to the end.</summary>
    public long[]? Sections { get; set; }
    /// <summary>The gzip stream's own 10-byte header as the program wrote it (its "made on" byte differs from .NET's),
    /// so that a file written back unchanged is the same file, byte for byte.</summary>
    public byte[]? GzipHeader { get; set; }
    /// <summary>The model's records, unpacked, exactly as the program wrote them.</summary>
    public byte[] Data { get; set; } = [];

    public static bool Takes(string path) =>
        Path.GetExtension(path).ToLowerInvariant() is ".edb" or ".sdb" or ".fdb";

    public static ProgramFile Read(string path) => Read(File.ReadAllBytes(path));

    public static ProgramFile Read(byte[] bytes)
    {
        if (bytes.Length < HeaderLength + 2) throw new InvalidDataException("The file is too short to be a CSI model file.");
        var file = new ProgramFile
        {
            Program = Text(bytes, 0), Version = Text(bytes, 16), Version2 = Text(bytes, 32),
        };
        if (file.Program.Length == 0 || file.Program.Any(c => c < ' ' || c > '~'))
            throw new InvalidDataException("This is not a CSI model file: it does not start with the program's name.");
        var at = HeaderLength;
        if (at + 12 <= bytes.Length && bytes.AsSpan(at + 4, Png.Length).SequenceEqual(Png))
        {
            var length = BitConverter.ToInt32(bytes, at);
            if (length <= 0 || at + 4 + length > bytes.Length) throw new InvalidDataException("The model's picture runs past the end of the file.");
            file.Picture = bytes.AsSpan(at + 4, length).ToArray();
            at += 4 + length;
        }
        if (!IsGzip(bytes, at))
        {
            if (at + 8 > bytes.Length) throw new InvalidDataException("The file ends before its model data.");
            var count = BitConverter.ToInt64(bytes, at);
            if (count <= 0 || count > 1000 || at + 8 + (count + 1) * 8 > bytes.Length)
                throw new InvalidDataException($"The file's section table is not one this reader knows ({count} sections).");
            file.Sections = new long[count + 1];
            for (var i = 0; i <= count; i++) file.Sections[i] = BitConverter.ToInt64(bytes, at + 8 + i * 8);
            at += 8 + (int)(count + 1) * 8;
            if (!IsGzip(bytes, at)) throw new InvalidDataException("The model data is not where the section table says.");
        }
        if ((bytes[at + 3] & 0x1E) == 0) file.GzipHeader = bytes.AsSpan(at, 10).ToArray();
        try
        {
            using var input = new MemoryStream(bytes, at, bytes.Length - at);
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            gzip.CopyTo(output);
            file.Data = output.ToArray();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            throw new InvalidDataException("The model data is cut short or damaged: " + ex.Message);
        }
        // gzip ends with the data's CRC-32 and length: a file cut short or damaged is refused here, not half read.
        if (bytes.Length - at < 18 || BitConverter.ToUInt32(bytes, bytes.Length - 4) != (uint)file.Data.Length
            || BitConverter.ToUInt32(bytes, bytes.Length - 8) != Crc32(file.Data))
            throw new InvalidDataException("The model data is cut short or damaged (its gzip check does not match).");
        file.CheckData();
        SafeVersions.Settle(file);
        return file;
    }

    static uint[]? crcTable;

    static uint Crc32(byte[] data)
    {
        var table = crcTable ??= Enumerable.Range(0, 256).Select(n =>
        {
            var c = (uint)n;
            for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            return c;
        }).ToArray();
        var crc = 0xFFFFFFFF;
        foreach (var b in data) crc = table[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return crc ^ 0xFFFFFFFF;
    }

    /// <summary>The whole file as the program writes it: header, picture, section table, packed model data.</summary>
    public byte[] Write()
    {
        CheckData();
        using var output = new MemoryStream();
        output.Write(Field(Program));
        output.Write(Field(Version));
        output.Write(Field(Version2));
        if (Picture is { Length: > 0 })
        {
            output.Write(BitConverter.GetBytes(Picture.Length));
            output.Write(Picture);
        }
        if (Sections is not null)
        {
            output.Write(BitConverter.GetBytes((long)(Sections.Length - 1)));
            foreach (var s in Sections) output.Write(BitConverter.GetBytes(s));
        }
        var packedAt = (int)output.Length;
        using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true)) gzip.Write(Data);
        var all = output.ToArray();
        // .NET writes a plain 10-byte gzip header too (no name, no comment); the program's own goes in its place.
        if (GzipHeader is { Length: 10 } && (all[packedAt + 3] & 0x1E) == 0) GzipHeader.CopyTo(all, packedAt);
        return all;
    }

    public void Write(string path) => File.WriteAllBytes(path, Write());

    /// <summary>The model data starts with the same three header texts, each after its length, and the section table
    /// (when there is one) must lie inside it in order. A file that breaks either is refused, never guessed at.</summary>
    void CheckData()
    {
        var at = 0;
        foreach (var expected in new[] { Program, Version, Version2 })
        {
            if (at >= Data.Length || Data[at] != 16 || at + 17 > Data.Length || Text(Data, at + 1) != expected)
                throw new InvalidDataException("The model data does not start with the file's own header; this file layout is not known yet.");
            at += 17;
        }
        if (Sections is null) return;
        if (Sections[0] != at) throw new InvalidDataException($"The first section starts at {Sections[0]}, not just after the header ({at}).");
        for (var i = 1; i < Sections.Length; i++)
            if (Sections[i] < Sections[i - 1] || Sections[i] > Data.Length)
                throw new InvalidDataException($"Section {i} of the file's table is out of order or past the end of the model data.");
    }

    /// <summary>Section i of the model data, from its start to the next one's (the last runs to the end of the data).</summary>
    public ReadOnlyMemory<byte> Section(int i)
    {
        if (Sections is null) throw new InvalidOperationException("This file has no section table.");
        var end = i + 1 < Sections.Length ? Sections[i + 1] : Data.Length;
        return Data.AsMemory((int)Sections[i], (int)(end - Sections[i]));
    }

    static bool IsGzip(byte[] b, int at) => at + 3 <= b.Length && b[at] == 0x1F && b[at + 1] == 0x8B && b[at + 2] == 8;

    static string Text(byte[] b, int at) => Encoding.ASCII.GetString(b, at, 16).TrimEnd(' ', '\0');

    static byte[] Field(string text)
    {
        if (text.Length > 16) throw new InvalidDataException($"'{text}' is longer than the 16 characters the header holds.");
        return Encoding.ASCII.GetBytes(text.PadRight(16));
    }
}
