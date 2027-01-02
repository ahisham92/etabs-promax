using System.Buffers.Binary;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The design preferences and overwrites of SAP2000 files older than 26.3. Each version's list of values is the newest one with pieces missing, as
/// every version added the values of its new codes: 75 saved files of 20.0 to 25.1, laid on one another, differ by whole pieces only, and each piece is
/// the values of a code that came with the next version (2027-01-02). So SapDesign's places, learnt on 26.3, hold for the older files too, once the
/// missing pieces are counted. What an older version has no place for is not shown, and not written into its file.
/// </summary>
public static class SdbOlderDesign
{
    /// <summary>A piece the older version has not: where it starts in the newest list, and its length.</summary>
    public readonly record struct Gap(int At, int Length);

    // The pieces by the format that brought them, newest first: a file's format lacks those of every later one.
    static readonly Dictionary<string, (int Since, Gap[] New)[]> Preferences = new()
    {
        ["SteelPreferences"] = [(10, [new(186, 4)]), (9, [new(1200, 4)]), (8, [new(702, 32)]), (6, [new(128, 8)]), (5, [new(834, 16)])],
        ["ConcretePreferences"] = [(17, [new(461, 28)]), (16, [new(1087, 4)]), (15, [new(44, 4), new(1071, 16)]), (13, [new(1043, 28)]), (12, [new(40, 4)]), (11, [new(737, 28)]), (10, [new(445, 16), new(721, 16), new(765, 32)])],
        ["AluminumPreferences"] = [(5, [new(448, 12)]), (4, [new(440, 8)]), (3, [new(56, 116)])],
        ["ColdFormedPreferences"] = [(4, [new(476, 4)]), (3, [new(400, 76)]), (2, [new(284, 116)])],
    };

    /// <summary>The pieces this format of a preferences record lacks, in order; null when the record is not as long as that leaves it.</summary>
    public static Gap[]? Missing(string record, int format, int length, int newest)
    {
        if (!Preferences.TryGetValue(record, out var steps)) return null;
        var gaps = steps.Where(s => s.Since > format).SelectMany(s => s.New).OrderBy(g => g.At).ToArray();
        return gaps.Length > 0 && newest - gaps.Sum(g => g.Length) == length ? gaps : null;
    }

    /// <summary>The older values at the newest places, 0 where the version has none.</summary>
    public static byte[] Widened(byte[] own, Gap[] gaps)
    {
        var all = new byte[own.Length + gaps.Sum(g => g.Length)];
        int from = 0, to = 0;
        foreach (var g in gaps)
        {
            own.AsSpan(from, g.At - to).CopyTo(all.AsSpan(to));
            (from, to) = (from + g.At - to, g.At + g.Length);
        }
        own.AsSpan(from).CopyTo(all.AsSpan(to));
        return all;
    }

    /// <summary>Where a newest place is in the older list; -1 when the version has none.</summary>
    public static int OwnPlace(int at, Gap[] gaps) =>
        gaps.Any(g => at >= g.At && at < g.At + g.Length) ? -1 : at - gaps.Where(g => g.At <= at).Sum(g => g.Length);

    /// <summary>A stretch of an overwrite record: the newest block and place it stands for, its length, the record's item and the place in it.</summary>
    public readonly record struct Stretch(int Block, int At, int Length, int Item, int Own);

    // The newest stretches, one for each run of values between an older record's lists: the steel ones are the block before the braces (264), the one after
    // them (640, after the 27 bytes the places count for the braces) and the one after the two lists (28); the others have two.
    static (int Block, int At, int Length, Gap[] Gaps)[] Runs(string kind, int format) => kind switch
    {
        "Steel" => [(0, 0, 264, []), (1, 27, 640, format >= 10 ? [] : format >= 7 ? [new(416, 4)]
            : format >= 5 ? [new(88, 16), new(208, 4), new(416, 4), new(552, 20)] : [new(88, 16), new(208, 4), new(236, 80), new(416, 4), new(552, 20)]), (1, 837, 28, [])],
        "Concrete" => [(0, 4, 320, format < 8 ? [new(112, 8)] : []), (0, 494, 336, [])],
        "Aluminum" => [(0, 0, 436, []), (0, 456, 172, [])],
        _ => [(0, 0, 456, []), (0, 476, 196, [])],
    };

    /// <summary>What an older overwrite record's values stand for in the newest one; null when it is longer somewhere than the newest allows.</summary>
    public static List<Stretch>? Stretches(string kind, Value record)
    {
        var runs = Runs(kind, record.Format);
        var found = new List<Stretch>();
        int run = 0, at = 0;
        for (var i = 1; i < record.Items!.Count; i++)
        {
            var v = record.Items[i];
            if (v.Kind is Kind.List or Kind.ListNoFlag || kind != "Concrete" && v.Kind != Kind.Raw)
            {
                if (at > 0) (run, at) = (run + 1, 0);
                continue;
            }
            var size = v.Kind == Kind.Raw ? v.Bytes.Length - v.Pad : v.Kind == Kind.Double ? 8 : v.Kind == Kind.Int32 ? 4 : 0;
            if (size == 0 || run >= runs.Length) return null;
            for (var own = 0; own < size;)
            {
                var here = runs[run].Gaps.FirstOrDefault(g => g.At == at);
                if (here.Length > 0) { at += here.Length; continue; }
                var next = runs[run].Gaps.Where(g => g.At > at).Select(g => g.At).DefaultIfEmpty(runs[run].Length).Min();
                var length = Math.Min(next - at, size - own);
                if (length <= 0) return null;
                found.Add(new(runs[run].Block, runs[run].At + at, length, i, own));
                (at, own) = (at + length, own + length);
            }
        }
        return found;
    }

    static byte[] BytesOf(Value v)
    {
        if (v.Kind != Kind.Int32) return v.Bytes;
        var b = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(b, (int)v.Number);
        return b;
    }

    /// <summary>An older record's values in the newest blocks, over <paramref name="fresh"/>: the blocks of a frame with nothing of the user's.</summary>
    public static byte[][]? Blocks(string kind, Value record, byte[][] fresh)
    {
        if (Stretches(kind, record) is not { } stretches) return null;
        var blocks = fresh.Select(x => (byte[])x.Clone()).ToArray();
        foreach (var s in stretches) BytesOf(record.Items![s.Item]).AsSpan(s.Own, s.Length).CopyTo(blocks[s.Block].AsSpan(s.At));
        return blocks;
    }

    /// <summary>The older record's item and place of a newest place; null when the version has none.</summary>
    public static (int Item, int Own)? OwnPlace(List<Stretch> stretches, int block, int at, int length)
    {
        foreach (var s in stretches)
            if (s.Block == block && at >= s.At && at + length <= s.At + s.Length) return (s.Item, s.Own + at - s.At);
        return null;
    }

    /// <summary>Writes these bytes of a newest place into the older record; false when the version has no such place.</summary>
    public static bool Write(string kind, Value record, int block, int at, byte[] bytes)
    {
        if (Stretches(kind, record) is not { } stretches || OwnPlace(stretches, block, at, bytes.Length) is not var (item, own)) return false;
        var v = record.Items![item];
        if (v.Kind == Kind.Int32) v.Number = BinaryPrimitives.ReadInt32LittleEndian(bytes);
        else { v.Bytes = (byte[])v.Bytes.Clone(); bytes.CopyTo(v.Bytes, own); }
        return true;
    }
}
