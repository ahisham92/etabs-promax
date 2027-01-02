using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The punching check ETABS keeps with each joint of a model it has designed and saved (23's PunchResult@3, the same record as the overwrites of EdbEdits.Punching.cs).
/// ETABS's own table "Concrete Slab Design - Punching Shear Data" took it 3 minutes on the large building, while the saved file has every number of it (fault F105, Ahmed
/// 2027-01-02: "these 3 minutes should be reduced"). Found with W78t's run copy and A1's: the joints of the table are those whose second last byte before the record is 1, story
/// by story from the top and as they stand in the file. The file is read as it is unpacked, never held whole (low memory, Ahmed 2027-01-02). // ETABS itself
/// </summary>
public sealed class SavedPunching
{
    /// <summary>One joint of the table, in the file's units. <paramref name="Location"/> is the form's number (1 interior, 2 to 5 an edge, 6 to 9 a corner); 0 and no ratio: not calculated.</summary>
    public sealed record Joint(string Name, int Story, double X, double Y, bool Checked, double Depth, double Perimeter, double Shear, double Moment2, double Moment3, double Stress, double Capacity, double Gamma2, double Gamma3, double Ratio, int Location, string Combo);

    public List<Joint> Joints { get; } = [];
    /// <summary>A joint of the table has shear reinforcement, of which no saved file was seen.</summary>
    public bool Reinforced { get; private set; }

    static readonly byte[] JointWord = [5, .. "Joint"u8, 8, 0, 0, 0], ResultsWord = [12, .. "PunchResults"u8, 2, 0, 0, 0], ResultWord = [11, .. "PunchResult"u8, 3, 0, 0, 0, 1, 14, .. "PunchPerimeter"u8, 1, 0, 0, 0],
        OpeningsWord = [13, .. "PunchOpenings"u8, 1, 0, 0, 0], ComboWord = [1, 5, .. "Combo"u8, 10, 0, 0, 0];
    /// <summary>Most bytes one joint's first result can take after its name; that much stands in memory ahead of what is looked at.</summary>
    const int Ahead = 1 << 16;

    /// <summary>The punching of a saved ETABS 23 file; null when the file is another version's or not one this reads.</summary>
    public static SavedPunching? Read(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
        var head = new byte[ProgramFile.HeaderLength + 12];
        file.ReadExactly(head);
        if (!Encoding.ASCII.GetString(head, 0, 16).StartsWith("ETABS", StringComparison.Ordinal) || !Encoding.ASCII.GetString(head, 16, 16).StartsWith("23", StringComparison.Ordinal)) return null; // ETABS itself
        long at = ProgramFile.HeaderLength;
        if (head[ProgramFile.HeaderLength + 4] == 0x89 && head[ProgramFile.HeaderLength + 5] == 'P') at += 4 + BinaryPrimitives.ReadInt32LittleEndian(head.AsSpan(ProgramFile.HeaderLength)); // the model's picture
        file.Position = at;
        var two = new byte[8];
        file.ReadExactly(two);
        if (two[0] != 0x1F || two[1] != 0x8B)
        {
            var count = BinaryPrimitives.ReadInt64LittleEndian(two);
            if (count is <= 0 or > 1000) return null;
            at += 8 + (count + 1) * 8;
        }
        file.Position = at;
        using var unpacked = new GZipStream(file, CompressionMode.Decompress);
        return Read(unpacked);
    }

    /// <summary>The same from the file's unpacked records.</summary>
    public static SavedPunching? Read(Stream data)
    {
        var found = new SavedPunching();
        var joints = new List<(Joint Joint, int Combo)>();
        var combos = new List<(string Name, int Index)>();
        var buffer = new byte[4 << 20];
        int have = 0, from = 0;
        var end = false;
        (string Name, int Story, double X, double Y)? joint = null;
        while (true)
        {
            while (!end && have < buffer.Length) { var n = data.Read(buffer, have, buffer.Length - have); if (n == 0) end = true; have += n; }
            var until = end ? have : have - Ahead;
            var all = buffer.AsSpan(0, have);
            for (var i = from; i < until; i++)
            {
                var skip = all[i..until].IndexOfAny((byte)5, (byte)12, (byte)1);
                if (skip < 0) break;
                i += skip;
                var rest = all[i..];
                if (rest.StartsWith(JointWord))
                {
                    joint = null;
                    int n = rest[JointWord.Length], p = JointWord.Length + 1 + n;
                    if (n is > 0 and < 128 && p + 40 <= rest.Length)
                        joint = (Encoding.UTF8.GetString(rest.Slice(JointWord.Length + 1, n)), BinaryPrimitives.ReadInt32LittleEndian(rest[(p + 4)..]), BinaryPrimitives.ReadDoubleLittleEndian(rest[(p + 24)..]), BinaryPrimitives.ReadDoubleLittleEndian(rest[(p + 32)..]));
                }
                else if (rest.StartsWith(ResultsWord))
                {
                    if (joint is not { } of) continue;
                    joint = null; // the first results after its name are its own
                    if (i < 2 || all[i - 2] != 1) continue;
                    if (Result(rest, of, found) is not { } read) return null;
                    joints.Add(read);
                }
                else if (rest.StartsWith(ComboWord))
                {
                    int n = rest[ComboWord.Length];
                    if (n is 0 or > 127 || i < 10) return null;
                    // The number a combination goes by is the last but one in the record before it.
                    if (combos.Count > 0) combos[^1] = (combos[^1].Name, BinaryPrimitives.ReadInt32LittleEndian(all[(i - 10)..]));
                    combos.Add((Encoding.UTF8.GetString(rest.Slice(ComboWord.Length + 1, n)), -1));
                }
            }
            if (end) break;
            // 16 bytes before stay, for the bytes just before a word.
            var keep = until - 16;
            Buffer.BlockCopy(buffer, keep, buffer, 0, have - keep);
            have -= keep;
            from = 16;
        }
        var names = combos.Where(c => c.Index > 0).GroupBy(c => c.Index).ToDictionary(g => g.Key, g => g.Count() == 1 ? g.First().Name : null);
        foreach (var (j, combo) in joints)
        {
            var name = !j.Checked ? "" : names.TryGetValue(combo, out var known) ? known : combos.Count > 0 && combo == names.Keys.DefaultIfEmpty().Max() + 1 ? combos[^1].Name : null;
            if (name is null) return null;
            found.Joints.Add(j with { Combo = name });
        }
        // Story by story from the top, and as the file has them: OrderBy keeps their order.
        var order = found.Joints.OrderBy(j => j.Story).ToList();
        found.Joints.Clear();
        found.Joints.AddRange(order);
        return found;
    }

    /// <summary>The first result of a joint's record; null when it is not as the files seen.</summary>
    static (Joint Joint, int Combo)? Result(ReadOnlySpan<byte> results, (string Name, int Story, double X, double Y) of, SavedPunching into)
    {
        var at = results[..Math.Min(results.Length, 400)].IndexOf(ResultWord);
        if (at < 0) return null;
        var p = results[(at + ResultWord.Length)..];
        var q = 4;
        for (var list = 0; list < 7; list++)
        {
            if (q >= p.Length) return null;
            if (p[q] == 0) { q++; continue; }
            if (p[q] != 1 || q + 5 > p.Length) return null;
            var n = BinaryPrimitives.ReadInt32LittleEndian(p[(q + 1)..]);
            if (n is < 0 or > 5000) return null;
            q += 5 + n * (list == 4 ? 1 : 8);
        }
        if (q + 420 > p.Length) return null;
        var r = p[q..];
        static double D(ReadOnlySpan<byte> r, int at) => BinaryPrimitives.ReadDoubleLittleEndian(r[at..]);
        var openings = r[..Math.Min(r.Length, 500)].IndexOf(OpeningsWord);
        if (openings < 0) return null;
        var o = openings + OpeningsWord.Length + 4;
        for (var list = 0; list < 7; list++)
        {
            if (o + 5 > r.Length) return null;
            if (r[o] == 0) { o++; continue; }
            var n = BinaryPrimitives.ReadInt32LittleEndian(r[(o + 1)..]);
            if (r[o] != 1 || n is < 0 or > 5000) return null;
            o += 5 + n * (list == 0 ? 4 : 8);
        }
        if (o + 4 > r.Length) return null;
        if (BinaryPrimitives.ReadInt32LittleEndian(r[o..]) != 0) into.Reinforced = true;
        var ratio = D(r, 240);
        if (!double.IsFinite(ratio) || ratio < 0) return null;
        if (ratio == 0) return (new Joint(of.Name, of.Story, of.X, of.Y, false, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, ""), 0);
        var joint = new Joint(of.Name, of.Story, of.X, of.Y, true, D(r, 0), D(r, 28), D(r, 84), D(r, 92), D(r, 100), D(r, 108), D(r, 200), 1 - D(r, 136), 1 - D(r, 144), ratio, r[273], "");
        return new[] { joint.Depth, joint.Perimeter, joint.Shear, joint.Moment2, joint.Moment3, joint.Stress, joint.Capacity, joint.Gamma2, joint.Gamma3 }.All(double.IsFinite) && joint.Location is >= 1 and <= 9
            ? (joint, BinaryPrimitives.ReadInt32LittleEndian(r[116..])) : null;
    }
}
