using System.Buffers.Binary;
using System.Text;

namespace EtabsY;

/// <summary>Little-endian helpers over a byte array, shared by the .Y and .Y_ parsers.</summary>
internal static class Bin
{
    public static int I32(byte[] b, long o) => BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan((int)o, 4));
    public static long I64(byte[] b, long o) => BinaryPrimitives.ReadInt64LittleEndian(b.AsSpan((int)o, 8));
    public static double F64(byte[] b, long o) => BitConverter.Int64BitsToDouble(I64(b, o));
    public static bool Has(byte[] b, long o, int n) => o >= 0 && o + n <= b.Length;

    /// <summary>A length-prefixed UTF-16 string (int32 char count, then the chars) if one starts at o.</summary>
    public static bool TryUtf16(byte[] b, long o, long limit, out string s, out long next)
    {
        s = null; next = o;
        if (!Has(b, o, 4)) return false;
        int n = I32(b, o);
        if (n < 1 || n > 256 || o + 4 + 2L * n > limit) return false;
        var sb = new StringBuilder(n);
        for (int k = 0; k < n; k++)
        {
            int c = b[o + 4 + 2 * k] | (b[o + 5 + 2 * k] << 8);
            if (c < 32 || c == 127 || (c > 126 && c < 160) || c > 0xFFFD) return false;
            sb.Append((char)c);
        }
        s = sb.ToString();
        next = o + 4 + 2L * n;
        return true;
    }

    public static string Ascii(byte[] b, long o, int n) => Encoding.Latin1.GetString(b, (int)o, n);
}

/// <summary>
/// Random access to one result data file (.Y00, .Y03, .Y08...). Reads only the bytes asked for.
/// SAPFire leaves the tail of some files unwritten (sparse), so reads past the end come back as zeros.
/// </summary>
public sealed class YDataFile : IDisposable
{
    readonly FileStream fs;
    public string Path { get; }
    public long Length => fs.Length;

    public YDataFile(string path)
    {
        Path = path;
        fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.RandomAccess);
    }

    public byte[] ReadBytes(long offset, int count)
    {
        var buf = new byte[count];
        if (offset < fs.Length)
        {
            fs.Position = offset;
            int got = 0;
            while (got < count)
            {
                int r = fs.Read(buf, got, count - got);
                if (r <= 0) break;
                got += r;
            }
        }
        return buf;
    }

    public double[] ReadDoubles(long offset, int count)
    {
        var bytes = ReadBytes(offset, count * 8);
        var d = new double[count];
        Buffer.BlockCopy(bytes, 0, d, 0, bytes.Length);
        return d;
    }

    public void Dispose() => fs.Dispose();
}
